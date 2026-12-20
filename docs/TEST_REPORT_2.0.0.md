# NanoFS25Updater 2.0.0 test report

**Version:** 2.0.0 development build  
**Baseline:** published 1.6.0

## Executed on this agent

- Release App build: succeeded, 0 warnings
- Release CLI build: succeeded, 0 warnings
- Unit tests: **188** passed
- Integration tests: **23** passed
- CLI `--help` reports version 2.0.0 and the new inspection commands

## Not executed

- Windows desktop GUI rendering, themes, tray, high-DPI, navigation clicks
- Clean install and upgrade visual matrix
- Authenticode signing

Wine cannot run the WPF window on this agent. A process start is not a GUI pass.
