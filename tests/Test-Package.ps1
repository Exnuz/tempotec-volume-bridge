param([string]$Archive, [switch]$Preview)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$run=Join-Path $PSScriptRoot ("run-"+[Guid]::NewGuid().ToString("N").Substring(0,8))
New-Item -ItemType Directory -Path $run | Out-Null
if ($Archive) {
    $zip=(Resolve-Path -LiteralPath $Archive).Path
    $digest=(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
    if ((Get-Content -LiteralPath "$zip.sha256" -Raw).Trim() -ne "$digest  $(Split-Path $zip -Leaf)") { throw 'SHA-256 mismatch' }
    Expand-Archive -LiteralPath $zip -DestinationPath $run
    $exe=Join-Path $run 'TempoTecVolumeBridge.exe'
    if ((Get-FileHash $exe).Hash -ne (Get-FileHash "$root\payload\TempoTecVolumeBridge.exe").Hash) { throw 'Unexpected binary' }
    $expected='TempoTecVolumeBridge.exe','START-HERE.html','README.ru.txt','README.en.txt','LICENSE.txt','Tools'
    $commands='Manage.ps1',
        '01_Install.bat','02_Enable.bat','03_Disable.bat','04_Uninstall.bat','05_Status.bat','06_Open_APO_Config.bat','07_DAC_Report.bat'
    if (Compare-Object $expected (Get-ChildItem -LiteralPath $run -Force).Name) { throw 'Unexpected ZIP contents' }
    if (Compare-Object $commands (Get-ChildItem -LiteralPath "$run\Tools" -Force).Name) {throw 'Unexpected Tools contents'}
    foreach($command in $commands) {
        if ((Get-FileHash "$run\Tools\$command").Hash -ne (Get-FileHash "$root\$command").Hash) {throw "Unexpected $command"}
    }
    $guide=[IO.File]::ReadAllText("$run\START-HERE.html")
    if ($guide -match '(?i)<script|src="https?://|@@' -or
        $guide -notmatch 'id="ru"' -or $guide -notmatch 'id="en"' -or
        $guide -notmatch 'https://sourceforge.net/projects/equalizerapo/' -or
        [regex]::Matches($guide,'data:image/').Count -lt 10) {throw 'Incomplete offline guide'}
    if (Compare-Object (Get-Content "$run\LICENSE.txt") (Get-Content "$root\LICENSE") -SyncWindow 0) { throw 'License mismatch' }
    # Resolve the relocated launchers without starting any real setup action.
    $probe = Join-Path $run 'Tools\Manage.ps1'
    if ((& $probe -Action Locate) -ne $exe) { throw 'Incorrect launcher path' }
} else {
    & "$root\build.ps1" -Tests
    $exe=Join-Path $run 'Bridge.Tests.exe'
    Copy-Item -LiteralPath "$root\payload\Bridge.Tests.exe" -Destination $exe
}
$mode=if ($Preview) {'--preview'} else {'--self-test'}
$p=Start-Process -FilePath $exe -ArgumentList $mode -WorkingDirectory $run -WindowStyle Hidden -PassThru
if (!$p.WaitForExit(45000)) { $p.Kill(); throw "Timeout in $mode" }
if ($p.ExitCode -ne 0) {
    if (Test-Path "$run\self-test-error.txt") { Get-Content "$run\self-test-error.txt" }
    throw "Simulation failed with code $($p.ExitCode)"
}
$fixture=@(Get-ChildItem $run -Directory -Filter 'test-*')
if ($fixture.Count -ne 1) {throw 'Expected one fixture'}
$report=Get-Content (Join-Path $fixture[0].FullName 'result.txt') -Raw
if (!$report.StartsWith('PASS ')) {throw 'Missing success marker'}
Write-Host $report
if ($Preview) {
    foreach ($lang in '.','en-dark') {
        foreach ($page in 'preflight','fragment','checks','block','missing-apo','portable','install','confirm','dashboard','devices','wizard','switch','diagnostics','settings') {
            if (!(Test-Path (Join-Path $fixture[0].FullName "$lang\$page.png"))) { throw "Missing $lang/$page" }
        }
    }
}
Write-Host "Fixture $($fixture[0].FullName)"
