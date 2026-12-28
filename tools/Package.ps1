param([string]$Tag)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$exe=Join-Path $root 'payload\TempoTecVolumeBridge.exe'
if (!(Test-Path -LiteralPath $exe)) { throw 'Run build.ps1 first' }
$info=(Get-Item -LiteralPath $exe).VersionInfo
$version="$($info.FileMajorPart).$($info.FileMinorPart).$($info.FileBuildPart)"
if ($info.ProductVersion -cne "$version-beta.1") { throw 'Unexpected beta version' }
$version=$info.ProductVersion
if ($Tag -and $Tag -cne "v$version") { throw "Tag $Tag and binary $version differ" }
$dist=Join-Path $root 'dist'
$stage=Join-Path $dist ("stage-"+[Guid]::NewGuid().ToString("N").Substring(0,8))
New-Item -ItemType Directory -Path $stage -Force | Out-Null
Copy-Item -LiteralPath $exe -Destination $stage
$tools=New-Item -ItemType Directory -Path (Join-Path $stage 'Tools')
Copy-Item -LiteralPath "$root\payload\START-HERE.html" -Destination $stage
foreach ($item in 'Manage.ps1','01_Install.bat','02_Enable.bat','03_Disable.bat','04_Uninstall.bat','05_Status.bat','06_Open_APO_Config.bat','07_DAC_Report.bat') {
    Copy-Item -LiteralPath (Join-Path $root $item) -Destination $tools.FullName
}
$utf8=[Text.UTF8Encoding]::new($true)
foreach ($pair in @{'README.txt'='README.ru.txt';'docs\Quickstart.en.txt'='README.en.txt';'LICENSE'='LICENSE.txt'}.GetEnumerator()) {
    $text=[IO.File]::ReadAllText((Join-Path $root $pair.Key))
    [IO.File]::WriteAllText((Join-Path $stage $pair.Value),($text -replace "\r?\n","`r`n"),$utf8)
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$name="TempoTecVolumeBridge-v$version-win-x64.zip"
$zip=Join-Path $dist $name
$tmp="$stage.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($stage,$tmp)
Copy-Item -LiteralPath $tmp -Destination $zip -Force
$hash=(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$zip.sha256","$hash  $name`n",[Text.Encoding]::ASCII)
Write-Host "SHA-256 $hash"
Write-Output $zip
