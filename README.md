# TempoTec Volume Bridge

Beta · For a read-only DAC report, extract the beta into an empty folder and run Tools\07_DAC_Report.bat with exactly one compatible Sonata connected. No setup, playback or Equalizer APO is needed for this report. Use Ctrl+A and Ctrl+C to copy. Windows reports settings, not measured output. Hardware validation is pending.

[Русская инструкция](README.ru.md) · [Download for Windows x64](https://github.com/Exnuz/tempotec-volume-bridge/releases/tag/v1.3.0-beta.1) · [Changes](CHANGELOG.md)

> **Equalizer APO is required in both modes. Peace is optional.** [Get Equalizer APO](https://sourceforge.net/projects/equalizerapo/) and enable it for the Sonata in Device Selector. Bridge generates its own configuration. No manual import is needed.
>
> [Illustrated setup guide](docs/installation/README.md) · [Peace and existing filters](docs/installation/peace.md) · [Configuration examples](config/README.md)

Volume Bridge translates the Windows master slider for a **TempoTec Sonata BHD Pro** into software attenuation in Equalizer APO. It was built for a DAC that went from silence at 0% to full perceived loudness at 2%, while application volume still worked.

**Stop playback, remove headphones and lower hardware volume before setup or switching outputs.** APO can be bypassed by ASIO, WASAPI exclusive mode or disabled audio enhancements. File and registry checks cannot prove the signal is being attenuated. The 1.3.0-beta.1 tests used simulated endpoints. Physical validation of this build is pending.

![English dark theme with simulated device](docs/screenshots/dashboard-en.png)

### First run

1. Use Windows 11 x64 with .NET Framework 4.8 or later. Enable [Equalizer APO](https://sourceforge.net/projects/equalizerapo/) for the intended Sonata in Device Selector. Peace is optional.
2. Extract **TempoTecVolumeBridge-v1.3.0-beta.1-win-x64.zip** from the release. Run **TempoTecVolumeBridge.exe** from a new folder. Your regular account needs write access to the APO configuration directory. Bridge does not change permissions.
3. Check the detected APO installation and permissions. Pick the DAC by name and GUID. Keep **Portable** or choose **Install for this user**. Preview the device block, check the ceiling and optional **Start with Windows**, then confirm. Both modes mute the selected DAC, back up the configuration and add a scoped APO post-mix block.
4. Check the Windows level and the detected output before choosing **Resume sound**. Start low with headphones off. An indicated percentage is not a measure of acoustic level.

Open **START-HERE.html** in the ZIP after extraction or choose **Setup guide** in Bridge. Both versions work offline. The **Tools** folder contains the optional BAT launchers and PowerShell manager.

![First launch with APO detected on a simulated system](docs/screenshots/preflight-en.png)

**Portable (default)** runs from the extracted writable folder. Keep the original EXE name. Settings, logs and backups stay in `BridgeData` beside the program. No Installed apps registration. Startup is off by default and can be toggled in Settings. For updates, exit first and replace the package files in place. Keep BridgeData. Before moving or deleting the folder, connect the DAC and choose **Diagnostics → Detach Portable** to remove the APO binding and startup shortcut. The EXE and backups remain.

**Install for this user** copies the app to LocalAppData and adds it to Installed apps. Run a newer EXE from a separate folder to upgrade. Existing setups retain their mode. To switch modes, remove the old setup first and launch a fresh extraction. Use only one copy per APO configuration. The EXE is unsigned.

MIT License © 2026 [Exnuz](https://github.com/Exnuz). Keep the copyright and permission notice in redistributed copies or substantial portions.

### Everyday use

- **Mute** latches until you confirm Resume. The optional Ctrl+Alt+M hotkey only mutes. The Windows mute switch behaves normally during active tracking.
- **Reconnect** defaults to mute at launch and on USB return. Optional automatic resume requires the saved ID, unchanged capability flags, no prior mute, and no increase in slider or computed gain. A new assignment always starts muted.
- **Select DAC** remembers several outputs and controls one at a time. There is no default-device fallback. The old output loses Bridge attenuation when you switch, even if it is unplugged.
- **Settings** includes three curves, an optional ceiling and a five-step fade-in. The ceiling applies to the Bridge calculation only. It never moves the Windows slider.
- **Exit** keeps the last attenuation. **Disable** also removes per-user startup. In both cases the APO file stops following the slider. Re-enable from the running window or use 02_Enable.bat.
- **Diagnostics** shows the expected device block and checks permissions, attachment and Peace includes. It offers shortcuts to Device Selector, Configuration Editor and backups. You can copy a report without paths or IDs. Downloads and updates open in your browser only on request.

### Implementation

Core Audio notifications are consumed on a 100 ms UI timer with a polling fallback. The default gain is `max(-120, 40 × log10(min(scalar, ceiling)))` dB. The optional gentle and steep curves use factors 30 and 50. At 20% the default gives −27.96 dB. Zero and mute also zero the stereo channels. The bridge never writes the Windows volume scalar and never updates DAC firmware.

| Operation | Entry point |
| --- | --- |
| Setup or update | EXE or 01_Install.bat |
| Enable / disable | Tray or 02_Enable.bat / 03_Disable.bat |
| Remove | Windows Installed apps, Diagnostics or 04_Uninstall.bat |
| Status | Tray or 05_Status.bat |
| Open APO directory | 06_Open_APO_Config.bat |

Keep the selected DAC connected for removal. Check [recovery and limitations](docs/troubleshooting.md) before repairing any configuration. See [build and verification](CONTRIBUTING.md) and [ownership](LICENSE).
