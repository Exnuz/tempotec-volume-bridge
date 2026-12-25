# Using Peace alongside Bridge

[Setup](README.md) · [Enable APO](equalizer-apo.md) · [Block examples](../../config/README.md)

Peace is optional. Stop playback before any changes. Back up the APO configuration and your Peace profiles.

- Bridge looks for Peace.exe, peace.txt and Include lines in supported static configurations. Finding an Include does not prove which device the profile affects.
- Keep other device and 5.1 channel settings. Confirm device routing in Peace. Avoid applying the same EQ twice.
- If Peace replaces config.txt, stop the source. In Diagnostics, check APO and compare the expected block with the editor. Use Repair APO for a missing block. Resolve conflicting GUIDs or duplicate includes first.
- Never overwrite newer settings with a full older backup. Bridge updates tempotec-volume.txt automatically. Do not edit that file for EQ.
