# Reference examples

**Do not import these files or replace config.txt.** The [wizard](../docs/installation/README.md) generates the block for the selected output. The example uses a fictitious GUID. Adding a block manually before setup can block installation because Bridge cannot establish ownership.

- [Device block](TempoTec-block.example.txt) scopes post-mix processing to the selected DAC and includes a dedicated gain file.
- [Initial mute](tempotec-volume.example.txt) shows the starting state. Bridge updates this file during operation.

Use Diagnostics to inspect the expected block and open the editor for comparison. Compare only the lines between BEGIN and END. [Device and Include reference](https://sourceforge.net/p/equalizerapo/wiki/Configuration%20reference/).
