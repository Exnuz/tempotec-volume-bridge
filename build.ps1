$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc -PathType Leaf)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $csc -PathType Leaf)) {
    throw '.NET Framework C# compiler not found.'
}
$src = Join-Path $root 'source\TempoTecVolumeBridge.cs'
$payload = Join-Path $root 'payload'
$exe = Join-Path $payload 'TempoTecVolumeBridge.exe'
New-Item -ItemType Directory -Force -Path $payload | Out-Null
& $csc /nologo /target:winexe /optimize+ /reference:System.Windows.Forms.dll "/out:$exe" $src
if ($LASTEXITCODE -ne 0) { throw "Compiler failed with exit code $LASTEXITCODE." }
Write-Output $exe
