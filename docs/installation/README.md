# First run

Beta · For a read-only DAC report, extract the beta into an empty folder and run Tools\07_DAC_Report.bat with exactly one compatible Sonata connected. No setup, playback or Equalizer APO is needed for this report. Use Ctrl+A and Ctrl+C to copy. Windows reports settings, not measured output. Hardware validation is pending.

**Equalizer APO is required. Peace is optional.** Bridge reads the Windows slider. Equalizer APO attenuates the signal for your Sonata BHD Pro. You do not need to import any filters.

**Stop playback, remove headphones and lower the physical volume first.** Even 2% in Windows may be loud. ASIO, WASAPI exclusive mode and disabled audio enhancements can bypass APO.

## 01 · Get both programs

Open [Bridge releases](https://github.com/Exnuz/tempotec-volume-bridge/releases/tag/v1.3.0-beta.1) and expand **Assets**. Download **TempoTecVolumeBridge-v1.3.0-beta.1-win-x64.zip**. The .sha256 file verifies the archive. Source code archives contain no EXE. Choose Extract All and keep the extracted files in a writable folder.

On Windows 11 x64 with .NET Framework 4.8 or later, download [Equalizer APO from the project page](https://sourceforge.net/projects/equalizerapo/). Run the installer and follow its prompts. If it is installed already, continue with the output selection.

## 02 · Enable processing on the Sonata

Connect the DAC. During APO setup or from the Start menu, open **Equalizer APO → Device Selector**. Older versions call it Configurator. Under playback devices, select the Sonata BHD Pro. Leave any existing selections for other devices unchanged.

![Example playback selection in Device Selector](../screenshots/selector.svg)

Apply changes. If offered, run the APO installation check with headphones off your ears. Complete the requested restart or reboot the PC if necessary. Allow audio enhancements in Windows for the selected output and use shared playback.

## 03 · Check readiness

Launch **TempoTecVolumeBridge.exe** from the extracted folder as your regular user. If Equalizer APO is missing, open its download page from the wizard. If already installed, check the configuration path and write access. Repeat the check after fixing any problems.

![Checking Equalizer APO in Bridge](../screenshots/preflight-en.png)

## 04 · Select the DAC and mode

Choose the Sonata. If names match, check the output GUID. If the list is empty, reconnect the DAC and refresh. If APO is missing on this output, return to Device Selector. Do not select another sound card to work around an error.

![Choose the output and mode](../screenshots/portable-en.png)

**Portable** keeps data in BridgeData beside the EXE. Choose **Install for this user** for LocalAppData. Startup is optional on the last page and in Settings.

## 05 · Review changes

Check that Device points to the selected GUID. Bridge adds its own block and includes tempotec-volume.txt automatically. Do not import an example or replace config.txt. Keep any existing Peace Include and routing for other outputs. Do not load another computer’s configuration.

![Preview of the selected output block](../screenshots/fragment-en.png)

Keep reconnect mute enabled. Set a ceiling if desired and confirm. Bridge will back up the configuration and start muted.

![Confirm Portable setup](../screenshots/confirm-en.png)

## 06 · Start muted

Initial silence is expected. Confirm Windows is playing through the selected Sonata and there are no warnings. Set the Windows slider to minimum. With playback stopped, choose **Resume sound**. Check from the lowest level with headphones off your ears. Stop the source immediately if sound is unexpectedly loud.

![Simulated dashboard after confirmation](../screenshots/dashboard-en.png)

On the normal curve without a ceiling, 10% gives −40 dB and 20% gives −27.96 dB. Zero and mute silence both stereo channels. These numbers represent calculated gain, not measured sound. This release was tested on simulated devices.

## Troubleshooting

**Too loud.** Stop playback. Check the output, shared mode, Windows enhancements and the installation in Device Selector. App mute cannot guarantee silence if processing is bypassed.

**Peace replaced the configuration.** In Diagnostics, check the block and backups. Repair the Bridge block if it is missing. For a GUID mismatch or duplicate Include, compare only the conflicting lines with the backup. Preserve other device settings.

**Upgrade and removal.** Exit Portable and replace the package in place. Keep BridgeData. Before moving or deleting, connect the DAC and choose Diagnostics → Detach Portable. For an installed copy, launch an update from a separate folder and use Windows Installed apps for removal. Lower the physical volume before unmuting after removal.

[Equalizer APO documentation](https://sourceforge.net/p/equalizerapo/wiki/Documentation/) · [Bridge troubleshooting](https://github.com/Exnuz/tempotec-volume-bridge/blob/main/docs/troubleshooting.md)
