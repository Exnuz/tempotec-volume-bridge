param(
    [Parameter(Mandatory=$true)]
    [ValidateSet('Install','Enable','Disable','Remove','Status','Report','Locate')]
    [string]$Action,
    [string]$SandboxRoot
)
$ErrorActionPreference='Stop'
# Retain the five original launchers. Setup, validation, mute and rollback
# all use the same implementation as the WinForms wizard.
if ($SandboxRoot) { throw 'Use tests\Test-Package.ps1 for the isolated lifecycle instead.' }
$base=if ((Split-Path $PSScriptRoot -Leaf) -eq 'Tools' -and (Test-Path -LiteralPath (Join-Path $PSScriptRoot '..\TempoTecVolumeBridge.exe') -PathType Leaf)) {
    Split-Path $PSScriptRoot -Parent
} else { $PSScriptRoot }
$exe=Join-Path $base 'TempoTecVolumeBridge.exe'
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) {
    $exe=Join-Path $base 'payload\TempoTecVolumeBridge.exe'
}
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Extract the release ZIP or run build.ps1 first.' }
if ($Action -eq 'Locate') { Write-Output ([IO.Path]::GetFullPath($exe)); return }
if ($Action -eq 'Report' -and [version](Get-Item -LiteralPath $exe).VersionInfo.FileVersion -lt [version]'1.3.0.0') {
    throw 'Extract the complete diagnostics ZIP into an empty folder.'
}
$actions=@{Report='--dac-report'; Install='--install'; Enable='--enable'; Disable='--disable'; Remove='--uninstall'; Status='--status'}
$proc=Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -ArgumentList $actions[$Action] -PassThru
if ($Action -in 'Disable','Remove') { $proc.WaitForExit(); exit $proc.ExitCode }
if ($proc.WaitForExit(800)) { exit $proc.ExitCode }
exit 0
