$ErrorActionPreference = 'Stop'
$package = Split-Path $PSScriptRoot -Parent
$utf8 = [Text.UTF8Encoding]::new($false)
$run = Join-Path $PSScriptRoot ('run-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $run | Out-Null
function Assert($ok, $message) { if (-not $ok) { throw $message } }
function Fixture($name, $text) {
    $root = Join-Path $run $name
    New-Item -ItemType Directory -Path (Join-Path $root 'apo') -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $root 'apo\config.txt'), $text, $utf8)
    return $root
}
function Invoke-Action($root, $action, $expected=0) {
    $output = & powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File (Join-Path $package 'Manage.ps1') -Action $action -SandboxRoot $root 2>&1
    if ($LASTEXITCODE -ne $expected) { throw "$action returned $LASTEXITCODE, expected $expected`n$output" }
}
$original = "# Existing unrelated device`r`nDevice: Other device`r`nPreamp: -3 dB`r`n"
$root = Fixture 'lifecycle' $original
Invoke-Action $root Install
$cfg = Join-Path $root 'apo\config.txt'
$gain = Join-Path $root 'apo\tempotec-volume.txt'
$installed = Join-Path $root 'TempoTecVolumeBridge'
Assert (Test-Path (Join-Path $installed 'running.test')) 'Install did not start'
Assert (Test-Path (Join-Path $root 'startup.lnk')) 'Install did not enable startup'
$initial = [IO.File]::ReadAllText($cfg)
Assert ($initial.StartsWith($original)) 'Other device configuration changed'
$heldGain = "# Managed by TempoTecVolumeBridge`r`nPreamp: -34.15 dB`r`n"
[IO.File]::WriteAllText($gain, $heldGain, $utf8)
Invoke-Action $root Install
Assert ([IO.File]::ReadAllText($cfg) -eq $initial) 'Repeated install changed/duplicated block'
Assert ([IO.File]::ReadAllText($gain) -eq $heldGain) 'Repeated install changed existing gain'
Invoke-Action $root Disable
Assert (-not (Test-Path (Join-Path $installed 'running.test'))) 'Disable left running'
Assert (-not (Test-Path (Join-Path $root 'startup.lnk'))) 'Disable left startup'
Assert ([IO.File]::ReadAllText($gain) -eq $heldGain) 'Disable changed attenuation'
Invoke-Action $root Enable
Assert (Test-Path (Join-Path $installed 'running.test')) 'Enable did not start'
Invoke-Action $root Status
$extra = "# User edit after installation`r`n"
[IO.File]::WriteAllText($cfg, $initial + $extra, $utf8)
[IO.File]::WriteAllText((Join-Path $installed 'user-notes.txt'), 'keep me', $utf8)
Invoke-Action $root Remove
Assert ([IO.File]::ReadAllText($cfg) -eq ($original + $extra)) 'Remove lost unrelated settings'
Assert (-not (Test-Path $gain)) 'Remove left gain'
Assert (-not (Test-Path (Join-Path $installed 'TempoTecVolumeBridge.exe'))) 'Remove left executable'
Assert (Test-Path (Join-Path $installed 'user-notes.txt')) 'Remove deleted unknown file'
Assert (-not (Test-Path (Join-Path $root 'startup.lnk'))) 'Remove left startup'
Assert (@(Get-ChildItem (Join-Path $root 'backups') -Directory).Count -ge 4) 'Missing backups'
Invoke-Action $root Remove
Assert ([IO.File]::ReadAllText($cfg) -eq ($original + $extra)) 'Second remove changed configuration'
$collision = Fixture 'collision' $original
[IO.File]::WriteAllText((Join-Path $collision 'apo\tempotec-volume.txt'), '# User-owned config', $utf8)
Invoke-Action $collision Install 1
Assert ([IO.File]::ReadAllText((Join-Path $collision 'apo\config.txt')) -eq $original) 'Collision changed configuration'
$malformedText = $original + '# BEGIN TEMPOTEC VOLUME BRIDGE'
$malformed = Fixture 'malformed' $malformedText
Invoke-Action $malformed Install 1
Assert ([IO.File]::ReadAllText((Join-Path $malformed 'apo\config.txt')) -eq $malformedText) 'Malformed block changed'
$runtime = Join-Path $run 'runtime'
New-Item -ItemType Directory -Path $runtime | Out-Null
Copy-Item (Join-Path $package 'payload\TempoTecVolumeBridge.exe') $runtime
[IO.File]::WriteAllText((Join-Path $runtime 'settings.ini'), "Endpoint=test`r`nConfigDir=$runtime`r`n", $utf8)
$p = Start-Process (Join-Path $runtime 'TempoTecVolumeBridge.exe') -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
Assert ($p.ExitCode -eq 0) 'Runtime self-test failed'
Get-Content (Join-Path $runtime 'self-test.txt')
Write-Host 'PASS: install, reinstall, gain preservation, disable, enable, status, uninstall, repeated uninstall, unrelated config/files, backups, collisions and malformed markers.'
Write-Host "Fixtures: $run"
