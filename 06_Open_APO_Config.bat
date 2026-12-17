@echo off
powershell.exe -NoLogo -NoProfile -Command "$p = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\EqualizerAPO' -ErrorAction Stop).ConfigPath; if (Test-Path -LiteralPath $p) { Invoke-Item -LiteralPath $p } else { throw 'APO config folder not found' }"
if errorlevel 1 pause