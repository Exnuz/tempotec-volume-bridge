param(
    [Parameter(Mandatory=$true)]
    [ValidateSet('Install','Enable','Disable','Remove','Status')]
    [string]$Action,
    [string]$SandboxRoot
)
$ErrorActionPreference = 'Stop'
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$begin = '# BEGIN TEMPOTEC VOLUME BRIDGE'
$end = '# END TEMPOTEC VOLUME BRIDGE'
$nl = [Environment]::NewLine
$simulation = -not [string]::IsNullOrWhiteSpace($SandboxRoot)
$mutex = $null

function Write-Atomic([string]$Path, [string]$Text) {
    $tmp = $Path + '.launcher-pending'
    [IO.File]::WriteAllText($tmp, $Text, $utf8)
    if (Test-Path -LiteralPath $Path) { [IO.File]::Replace($tmp, $Path, [System.Management.Automation.Language.NullString]::Value) }
    else { [IO.File]::Move($tmp, $Path) }
}
function Assert-InstallPath([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path).TrimEnd('\')
    if ((Split-Path $full -Leaf) -ne 'TempoTecVolumeBridge' -or
        -not $full.StartsWith($allowedPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Отменено: неожиданная папка программы: $full"
    }
    if ((Test-Path -LiteralPath $full) -and
        ((Get-Item -LiteralPath $full -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Папка программы является ссылкой. Автоматические изменения отменены.'
    }
    return $full
}
function Get-BaseConfig([string]$Text) {
    $begins = [regex]::Matches($Text, '(?m)^# BEGIN TEMPOTEC VOLUME BRIDGE\r?$').Count
    $ends = [regex]::Matches($Text, '(?m)^# END TEMPOTEC VOLUME BRIDGE\r?$').Count
    if ($begins -ne $ends -or $begins -gt 1) { throw 'Повреждён или продублирован блок связки в config.txt. Файл не изменён.' }
    if ($begins -eq 0) { return $Text }
    $pattern = '(?ms)\r?\n# BEGIN TEMPOTEC VOLUME BRIDGE\r?\n.*?^# END TEMPOTEC VOLUME BRIDGE\r?\n?'
    if (-not [regex]::IsMatch($Text, $pattern)) { throw 'Не удалось однозначно выделить блок связки.' }
    return [regex]::Replace($Text, $pattern, '')
}
function Save-Backup {
    $script:backup = Join-Path $backupRoot ((Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $Action)
    New-Item -ItemType Directory -Path $backup -Force | Out-Null
    foreach ($p in @($configPath, $gainPath, (Join-Path $install 'settings.ini'), (Join-Path $install 'TempoTecVolumeBridge.exe'), (Join-Path $install 'manifest.json'), $shortcut)) {
        if (Test-Path -LiteralPath $p) { Copy-Item -LiteralPath $p -Destination (Join-Path $backup (Split-Path $p -Leaf)) }
    }
}
function Stop-Bridge {
    if ($simulation) {
        $flag = Join-Path $install 'running.test'
        if (Test-Path -LiteralPath $flag) { Remove-Item -LiteralPath $flag }
        return
    }
    # An event stops the known bridge gracefully; never kill other processes.
    try {
        $event = [Threading.EventWaitHandle]::OpenExisting('Local\TempoTecVolumeBridge.Stop')
        try { $event.Set() | Out-Null } finally { $event.Dispose() }
    } catch [Threading.WaitHandleCannotBeOpenedException] { }
    $deadline = (Get-Date).AddSeconds(5)
    do {
        $running = @(Get-Process -Name TempoTecVolumeBridge -ErrorAction SilentlyContinue)
        if ($running.Count -eq 0) { return }
        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $deadline)
    throw 'Связка не завершилась. Закройте её через значок в трее и повторите.'
}
function Add-Startup {
    if ($simulation) { [IO.File]::WriteAllText($shortcut, $exe); return }
    $shell = New-Object -ComObject WScript.Shell
    if (Test-Path -LiteralPath $shortcut) {
        $old = $shell.CreateShortcut($shortcut)
        if ((Split-Path $old.TargetPath -Leaf) -ne 'TempoTecVolumeBridge.exe') {
            throw 'Ярлык автозагрузки с таким именем принадлежит другой программе.'
        }
    }
    $s = $shell.CreateShortcut($shortcut)
    $s.TargetPath = $exe
    $s.WorkingDirectory = $install
    $s.Description = 'Громкость Sonata BHD Pro через Equalizer APO'
    $s.WindowStyle = 7
    $s.Save()
}
function Remove-Startup {
    if (Test-Path -LiteralPath $shortcut) {
        if (-not $simulation) {
            $shell = New-Object -ComObject WScript.Shell
            $s = $shell.CreateShortcut($shortcut)
            if ((Split-Path $s.TargetPath -Leaf) -ne 'TempoTecVolumeBridge.exe') {
                throw 'Чужой ярлык автозагрузки не удалён.'
            }
        }
        Remove-Item -LiteralPath $shortcut
    }
}
function Start-Bridge {
    if ($simulation) { [IO.File]::WriteAllText((Join-Path $install 'running.test'), 'running'); return }
    $p = Start-Process -FilePath $exe -WorkingDirectory $install -WindowStyle Hidden -PassThru
    Start-Sleep -Milliseconds 400
    if (@(Get-Process -Name TempoTecVolumeBridge -ErrorAction SilentlyContinue).Count -ne 1) {
        throw "Связка не запустилась. Смотрите error.txt в $install"
    }
}
function Resolve-Endpoint {
    if ($simulation) { return '{0.0.0.00000000}.{d5a7d0e2-095e-4eb7-8bbc-de5a0dffa8be}' }
    $devices = @(Get-PnpDevice -Class AudioEndpoint -PresentOnly |
        Where-Object { $_.InstanceId -like 'SWD\MMDEVAPI\{0.0.0.*' -and $_.FriendlyName -match 'TempoTec|Sonata BHD Pro' })
    if ($devices.Count -ne 1) { throw 'Подключите один ЦАП TempoTec и повторите. Нужно однозначно выбрать выход.' }
    return ($devices[0].InstanceId -replace '^SWD\\MMDEVAPI\\', '')
}
function Assert-ApoAttached([string]$Endpoint) {
    if ($simulation) { return }
    $guid = [regex]::Match($Endpoint, '\{[0-9a-fA-F-]{36}\}$').Value
    $fxPath = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\$guid\FxProperties"
    $fx = Get-ItemProperty -LiteralPath $fxPath -ErrorAction SilentlyContinue
    $found = $false
    if ($fx) {
        foreach ($property in $fx.PSObject.Properties) {
            if ($property.Value -is [string] -and $property.Value -match '^\{[0-9A-Fa-f-]{36}\}$') {
                $clsid = Get-ItemProperty -LiteralPath ("HKLM:\SOFTWARE\Classes\CLSID\" + $property.Value + '\InprocServer32') -ErrorAction SilentlyContinue
                if ($clsid -and $clsid.'(default)' -match 'EqualizerAPO\.dll$') { $found = $true }
            }
        }
    }
    if (-not $found) { throw 'В Device Selector программы Equalizer APO включите выход TempoTec, примените настройку и повторите запуск батника.' }
}

try {
    if ($simulation) {
        $sandbox = [IO.Path]::GetFullPath($SandboxRoot).TrimEnd('\')
        $testPrefix = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'tests')).TrimEnd('\') + '\'
        if (-not $sandbox.StartsWith($testPrefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Sandbox must be inside the package tests directory.' }
        $allowedPrefix = $sandbox + '\'
        $install = Join-Path $sandbox 'TempoTecVolumeBridge'
        $configDir = Join-Path $sandbox 'apo'
        $shortcut = Join-Path $sandbox 'startup.lnk'
        $locator = Join-Path $sandbox 'location.txt'
        $backupRoot = Join-Path $sandbox 'backups'
    } else {
        $created = $false
        $mutex = [Threading.Mutex]::new($true, 'Local\TempoTecVolumeBridge.Launcher', [ref]$created)
        if (-not $created) { throw 'Другой батник уже работает. Дождитесь завершения.' }
        $allowedPrefix = [IO.Path]::GetFullPath((Join-Path $env:USERPROFILE 'AppData\Local')).TrimEnd('\') + '\'
        $install = Join-Path $allowedPrefix 'TempoTecVolumeBridge'
        $shortcut = Join-Path ([Environment]::GetFolderPath('Startup')) 'TempoTec Volume Bridge.lnk'
        $locator = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'TempoTecVolumeBridgeLauncher\location.txt'
        $backupRoot = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'TempoTecVolumeBridgeLauncher\backups'
        if (Test-Path -LiteralPath $locator) { $install = [IO.File]::ReadAllText($locator).Trim() }
        elseif (Test-Path -LiteralPath $shortcut) {
            $shell = New-Object -ComObject WScript.Shell
            $old = $shell.CreateShortcut($shortcut)
            if ((Split-Path $old.TargetPath -Leaf) -eq 'TempoTecVolumeBridge.exe') { $install = Split-Path $old.TargetPath -Parent }
        }
        $apo = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\EqualizerAPO' -ErrorAction SilentlyContinue
        if (-not $apo -or -not $apo.ConfigPath) { throw 'Сначала установите Equalizer APO: https://sourceforge.net/projects/equalizerapo/' }
        $configDir = $apo.ConfigPath
    }
    $install = Assert-InstallPath $install
    $exe = Join-Path $install 'TempoTecVolumeBridge.exe'
    $configPath = Join-Path $configDir 'config.txt'
    $gainPath = Join-Path $configDir 'tempotec-volume.txt'
    if (-not (Test-Path -LiteralPath $configPath)) { throw "Не найден конфиг APO: $configPath" }
    $config = [IO.File]::ReadAllText($configPath, $utf8)
    $baseConfig = Get-BaseConfig $config
    $hasBlock = $config.Contains($begin)

    if ($Action -eq 'Status') {
        Write-Host "Программа: $install"
        Write-Host "Конфиг APO: $configPath"
        Write-Host "Файл программы существует: $(Test-Path -LiteralPath $exe)"
        Write-Host "Блок APO подключён: $hasBlock"
        Write-Host "Автозагрузка: $(Test-Path -LiteralPath $shortcut)"
        if (-not $simulation) {
            Write-Host "Процесс работает: $(@(Get-Process -Name TempoTecVolumeBridge -ErrorAction SilentlyContinue).Count -gt 0)"
            $statusPath = Join-Path $install 'status.txt'
            if (Test-Path -LiteralPath $statusPath) { Get-Content -LiteralPath $statusPath -Encoding UTF8 | Write-Host }
        }
    } elseif ($Action -eq 'Disable') {
        Stop-Bridge
        Remove-Startup
        Write-Host 'Выключено. Автозагрузка отключена. Последняя громкость сохранена, чтобы звук не стал резко громче.'
        Write-Host 'Ползунок Windows снова заработает после запуска 02_Enable.bat.'
    } elseif ($Action -eq 'Remove') {
        Save-Backup
        Stop-Bridge
        # Mute only the selected endpoint before removing attenuation.
        if ($hasBlock -and -not $simulation) {
            $ownBlock = [regex]::Match($config, '(?ms)^# BEGIN TEMPOTEC VOLUME BRIDGE\r?\n(.*?)^# END TEMPOTEC VOLUME BRIDGE\r?$').Groups[1].Value
            $endpoint = [regex]::Match($ownBlock, '(?m)^Device: (\{[0-9a-fA-F-]{36}\})\r?$').Groups[1].Value
            if (-not $endpoint) { throw 'Не удалось определить выход для безопасного удаления. Настройки сохранены.' }
            $endpointId = '{0.0.0.00000000}.' + $endpoint
            $present = @(Get-PnpDevice -Class AudioEndpoint -PresentOnly | Where-Object { $_.InstanceId -eq ('SWD\MMDEVAPI\' + $endpointId) })
            if ($present.Count -gt 0) {
                $helperDir = Join-Path $backup 'mute-helper'
                New-Item -ItemType Directory -Path $helperDir -Force | Out-Null
                $helper = Join-Path $helperDir 'TempoTecVolumeBridge.exe'
                Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'payload\TempoTecVolumeBridge.exe') -Destination $helper
                Write-Atomic (Join-Path $helperDir 'settings.ini') ("Endpoint=$endpointId" + $nl + "ConfigDir=$configDir" + $nl)
                $muter = Start-Process -FilePath $helper -ArgumentList '--mute' -WindowStyle Hidden -Wait -PassThru
                if ($muter.ExitCode -ne 0) { throw 'Не удалось заглушить ЦАП. Конфиг оставлен, чтобы не повысить громкость.' }
                Write-Host 'ЦАП заглушён. Перед включением звука уменьшите громкость кнопками на самом ЦАПе.'
            }
        }
        if ($hasBlock) { Write-Atomic $configPath $baseConfig }
        Remove-Startup
        if (Test-Path -LiteralPath $gainPath) {
            $gain = [IO.File]::ReadAllText($gainPath)
            if ($gain -match '^# (Managed by TempoTecVolumeBridge|TempoTec software master volume|Windows already uses software volume)') { Remove-Item -LiteralPath $gainPath }
        }
        # Fixed owned filenames only. Unknown user files and old backups are kept.
        foreach ($name in @('TempoTecVolumeBridge.exe','settings.ini','manifest.json','status.txt','probe.txt','self-test.txt','error.txt','README.md','Restore.ps1')) {
            $target = Join-Path $install $name
            if (Test-Path -LiteralPath $target -PathType Leaf) { Remove-Item -LiteralPath $target }
        }
        if ((Test-Path -LiteralPath $install) -and @(Get-ChildItem -LiteralPath $install -Force).Count -eq 0) { Remove-Item -LiteralPath $install }
        if (Test-Path -LiteralPath $locator) { Remove-Item -LiteralPath $locator }
        Write-Host 'Связка удалена. Equalizer APO, драйвер и настройки остальных устройств сохранены.'
        Write-Host "Резервная копия: $backup"
    } else {
        foreach ($required in @('payload\TempoTecVolumeBridge.exe','README.txt')) {
            if (-not (Test-Path -LiteralPath (Join-Path $PSScriptRoot $required) -PathType Leaf)) { throw "Неполный комплект: отсутствует $required. Распакуйте архив целиком." }
        }
        $endpoint = Resolve-Endpoint
        Assert-ApoAttached $endpoint
        if (Test-Path -LiteralPath $gainPath) {
            $existingGain = [IO.File]::ReadAllText($gainPath)
            if ($existingGain -notmatch '^# (Managed by TempoTecVolumeBridge|TempoTec software master volume|Windows already uses software volume)') {
                throw 'tempotec-volume.txt содержит неизвестную пользовательскую настройку. Перезапись отменена.'
            }
        }
        Save-Backup
        Stop-Bridge
        New-Item -ItemType Directory -Path $install -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'payload\TempoTecVolumeBridge.exe') -Destination $exe -Force
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.txt') -Destination (Join-Path $install 'README.md') -Force
        Write-Atomic (Join-Path $install 'settings.ini') ("Endpoint=$endpoint" + $nl + "ConfigDir=$configDir" + $nl)
        if (-not (Test-Path -LiteralPath $gainPath)) {
            Write-Atomic $gainPath ("# Managed by TempoTecVolumeBridge" + $nl + 'Preamp: -120 dB' + $nl + 'Copy: L=0.0 R=0.0' + $nl)
        }
        $guid = [regex]::Match($endpoint, '\{[0-9a-fA-F-]{36}\}$').Value
        $block = $nl + $begin + $nl + "Device: $guid" + $nl + 'Stage: post-mix' + $nl + 'Channel: all' + $nl + 'Include: tempotec-volume.txt' + $nl + $end + $nl
        Write-Atomic $configPath ($baseConfig + $block)
        Write-Atomic (Join-Path $install 'manifest.json') (@{ Version=2; Endpoint=$endpoint; ConfigDir=$configDir; Backup=$backup } | ConvertTo-Json)
        New-Item -ItemType Directory -Path (Split-Path $locator -Parent) -Force | Out-Null
        Write-Atomic $locator $install
        Start-Bridge
        Add-Startup
        Write-Host 'Готово. Связка включена и добавлена в автозагрузку.'
        Write-Host "Установлена в: $install"
        Write-Host "Конфиг: $gainPath"
        Write-Host "Резервная копия: $backup"
    }
} catch {
    Write-Host ('ОШИБКА: ' + $_.Exception.Message) -ForegroundColor Red
    if ($backup) { Write-Host "Резервная копия: $backup" }
    exit 1
} finally {
    if ($mutex) { if ($created) { $mutex.ReleaseMutex() }; $mutex.Dispose() }
}
