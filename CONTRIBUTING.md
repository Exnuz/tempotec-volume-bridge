# Development and verification

Run in Windows PowerShell 5.1 on Windows x64 with .NET Framework 4.8. No NuGet restore or audio software is required to build or simulate.

```powershell
.\build.ps1
.\tests\Test-Package.ps1
$zip = .\tools\Package.ps1
.\tests\Test-Package.ps1 -Archive $zip -Preview
```

The first test builds a separate TESTS executable restricted to simulation. It covers the controller, COM callback exposure, APO parser, legacy migration, collisions, rollback, third-party 5.1 routing, startup and removal. The second test extracts the actual ZIP, checks the allowlist, hash and binary identity, then runs the shipped EXE in preview mode. The UI renders offscreen with fake endpoints. Both create isolated test folders under tests/run-*. Only --self-test and --preview select simulation. No argument opens the real wizard or installed app.

Source layout

- Program.cs and AppModel.cs handle process coordination, startup readiness, settings, hotkey and diagnostics.
- Audio.cs and Controller.cs implement the Core Audio and gain logic.
- Setup.cs and Apo.cs manage installation, backups and the scoped configuration.
- UI*.cs implements the wizard, tray and two themes.
- Simulation.cs drives the package-level synthetic scenario. The tests directory contains additional test-only cases.
- Preflight.cs reads dependency and permission information. UIChecks.cs displays this snapshot and the planned device block.
- tools/New-Guide.ps1 generates the self-contained HTML and the compressed resource from both docs/installation READMEs. Use one paragraph per line, level-one and level-two headings, bold, HTTPS links and standalone images from docs/screenshots. Regenerate screenshots from the simulated preview, then rebuild before packaging.

Release from a clean checkout. Use the same version in Program.Version, app.manifest, CHANGELOG.md, the notes in docs and the tag. The Windows job tests the ZIP before the tag job stages a draft, downloads and compares both assets. Only v1.3.0-beta.1 publishes automatically as a prerelease. FileVersion and the manifest use the numeric base version. Other tags stay in draft.

### Hardware checks still required

With the owner present, stop playback, remove headphones, lower hardware volume and back up the actual APO config. Test the released wizard as a normal user, confirm only the chosen DAC is affected, then verify low levels, zero and mute in shared mode. Check unplug/return, sleep, logon, settings, non-default output and Peace. Compare unrelated 5.1 blocks before/after. Verify upgrade and removal last. Do not claim acoustic safety or support for an untested device.
