# Recovery / Восстановление

[Check Equalizer APO](installation/equalizer-apo.md) · [Проверка Equalizer APO](installation/equalizer-apo.ru.md) · [Peace](installation/peace.md) · [Peace по-русски](installation/peace.ru.md)

**Stop playback and lower the physical volume first.** Do not remove the gain file or turn off effects while listening. The last confirmed configuration on another PC may point to different devices.

| Symptom | Action |
| --- | --- |
| No matching DAC | Reconnect the Sonata and refresh the list. Only active render endpoints with a matching USB identity or a compatible Sonata adapter label are offered. Check the GUID after driver or port changes. |
| Mute persists | Check the selected ID, APO attachment and level. The startup lock and hotkey require Resume in the app. A driver capability change also requires confirmation. |
| APO missing | Check Device Selector, audio enhancements, the registry ConfigPath and your normal account’s write access. Verify shared mode. Do not rely on an elevated setup to fix access after login. |
| Peace replaced config.txt | After stopping playback, check the selected DAC. Use Diagnostics → Repair APO if the Bridge block is absent. Keep Peace's own Include and device rules. Never apply the same EQ twice. |
| Mismatched GUID, edited block or duplicate Include | Automation refuses ambiguous changes. Compare the current file with the latest backup. Resolve only the conflicting lines with playback stopped. Preserve the routing and channel filters for other outputs. |
| Update or removal failed | Reconnect the selected DAC, close editors and check the backup before retrying. Failed setup may leave the controller stopped and output muted. Restart only after verifying the block. |

The manager expects UTF-8, a local APO folder, a single static Bridge block and a dedicated gain file. It checks literal nested includes, rejects ambiguous dynamic paths, remote shares and oversized files, and does not implement a full APO interpreter. The wizard never edits Peace profiles. A file check cannot detect every bypass, external race or fault. There can be a delay before a disconnect, unexpected edit or failed write is detected. If mute is unconfirmed, stop the source.

Portable stores its configuration and backups in BridgeData next to the executable. Detach it before moving the folder. Both modes use the selected output’s APO configuration. Only one binding should be active.

Installed mode per-user locations

- `%LOCALAPPDATA%\TempoTecVolumeBridge` contains the EXE, settings.ini, manifest.json, per-GUID state and a bounded events.log. A v2 installation may keep its previous location.
- `%APPDATA%\TempoTecVolumeBridgeLauncher` contains the locator and local backups. Backups and unknown user files survive removal.
- Equalizer APO owns config.txt. Bridge manages only the marked block and tempotec-volume.txt. Example files are illustrative.

## По-русски

Остановите источник звука и убавьте аппаратную громкость. Если заглушение не подтверждено, не рассчитывайте на программную защиту.

- **ЦАП отсутствует.** Подключите Sonata и обновите список. После смены порта или драйвера проверьте GUID. Выходы других моделей не подставляются.
- **Тишина после запуска.** Проверьте устройство, APO и уровень. После защитного заглушения нужно отдельно нажать «Включить звук».
- **APO не найден.** Проверьте Device Selector, улучшения Windows, общий режим и права записи обычной учётной записи. Запуск от администратора не устраняет проблему прав при следующем входе.
- **Peace заменил конфигурацию.** Проверьте выбранный выход, затем используйте «Диагностика → Восстановить APO», если блок исчез. Сохраните Include Peace и маршрутизацию других устройств. Избегайте двойного EQ.
- **Повреждение или конфликт.** Сравните только спорные строки с копией в папке backups. Не заменяйте весь config.txt. Для операций нужен локальный UTF-8 конфиг без неоднозначных динамических путей. Программа отказывается менять чужой блок и файл громкости.
- **Ошибка обновления или удаления.** Подключите выбранный ЦАП и закройте редакторы. Управление может остаться остановленным, а выход заглушённым. До перезапуска проверьте блок. Резервные копии могут содержать личные данные.
