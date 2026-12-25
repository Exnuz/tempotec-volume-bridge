param([switch]$Tests)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) {throw 'Use 64-bit Windows with .NET Framework 4.8.'}
$payload=Join-Path $root 'payload'
New-Item -ItemType Directory -Force -Path $payload | Out-Null
$ico=Join-Path $payload 'Bridge.ico'
& "$root\tools\New-Icon.ps1" -Path $ico
& "$root\tools\New-Guide.ps1" -Destination $payload
$files=@((Get-ChildItem "$root\source" -Filter '*.cs' -File | Sort-Object Name).FullName)
$exe=Join-Path $payload 'TempoTecVolumeBridge.exe'
$flags=@('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001','/warn:4',
    '/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Management.dll',
    '/r:Microsoft.CSharp.dll','/r:System.Web.Extensions.dll',"/win32icon:$ico","/win32manifest:$root\source\app.manifest")
$flags+="/resource:$payload\Guide.gz,Guide.gz"
if ($Tests) {
    $flags+='/define:TESTS'
    $files+=@((Get-ChildItem "$root\tests" -Filter '*.cs' -File | Sort-Object Name).FullName)
    $exe=Join-Path $payload 'Bridge.Tests.exe'
}
& $csc @flags "/out:$exe" @files
if ($LASTEXITCODE -ne 0) {throw "Compiler failed with exit code $LASTEXITCODE"}
Write-Output $exe
