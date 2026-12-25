param(
    [Parameter(Mandatory=$true)]
    [ValidateSet('Install','Enable','Disable','Remove','Status')]
    [string]$Action,
    [string]$SandboxRoot
)
$ErrorActionPreference='Stop'
# Retain the five original launchers. Setup, validation, mute and rollback
# all use the same implementation as the WinForms wizard.
if ($SandboxRoot) { throw 'Use tests\Test-Package.ps1 for the isolated lifecycle instead.' }
$exe=Join-Path $PSScriptRoot 'TempoTecVolumeBridge.exe'
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) {
    $exe=Join-Path $PSScriptRoot 'payload\TempoTecVolumeBridge.exe'
}
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Extract the release ZIP or run build.ps1 first.' }
$actions=@{Install='--install'; Enable='--enable'; Disable='--disable'; Remove='--uninstall'; Status='--status'}
$proc=Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -ArgumentList $actions[$Action] -PassThru
if ($Action -in 'Disable','Remove') { $proc.WaitForExit(); exit $proc.ExitCode }
if ($proc.WaitForExit(800)) { exit $proc.ExitCode }
exit 0
