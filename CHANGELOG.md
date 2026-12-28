# Changelog

## Unreleased

## 1.3.0-beta.1 · 2026-12-28

- Read Windows volume capabilities, dB range, step index, mute, master and channel levels without starting audio processing via Tools/07_DAC_Report.bat.
- Include the selected output's readings in Diagnostics. Copy the displayed snapshot without a second query.
- Simulated verification only. The audio path is unchanged.

## 1.2.0 · 2026-12-25

- Added a bilingual four-step wizard with Equalizer APO discovery, permissions, attachment checks and a preview of the device-specific configuration.
- Added diagnostics for Peace files, nested includes and missing Bridge configuration. Open Device Selector, the legacy Configurator, Editor or existing backups from the checks page.
- Added an illustrated offline guide in the ZIP and EXE. Moved optional BAT and PowerShell launchers to Tools in packaged builds.
- Added simulated checks for missing APO, missing DAC, denied access, existing filters, preview accuracy and recovery. No physical audio test was performed.

## 1.1.0 · 2026-12-25

- Added Portable as the first-run default with local BridgeData, optional Windows startup and a detach command that preserves the EXE and backups.
- Kept the per-user installation path and existing installations. Added simulated coverage for both modes, startup and portable replacement.
- Published the source under the MIT License with attribution to Exnuz.

## 1.0.0 · 2026-12-25

First packaged Windows x64 release based on the existing C# bridge and v2 manager.

- Moved setup operations into the EXE. The original BAT launchers now use the same code as the bilingual WinForms wizard.
- Added explicit selection, saved endpoints, verified mute, conservative reconnect handling and recovery after a missing APO block.
- Fixed gain reuse on rebind, automatic 0 dB on driver changes and unsafe removal when endpoint identifiers disagree.
- Added Core Audio callbacks with polling fallback, optional ceiling, fade, three curves, Ctrl+Alt+M, dark mode and a manual link to releases.
- Added startup preferences, per-user uninstall registration, event log, sanitized diagnostics, package verification and CI.
- Kept the default 40 × log10 curve, gain retention on exit, APO hardware independence and existing v2 migration path.

The automated suite uses fixtures. There was no physical validation of this build.
