# Tasks

## 1. Installer

- [x] 1.1 Write the unit and autostart entry under `XDG_CONFIG_HOME` (else `~/.config`), with the resolved absolute daemon path, then reload systemd and enable the unit; verify with `LoginStartupInstallerShould`
- [x] 1.2 Refuse when the daemon is not published, and refuse to overwrite a file CloudSync did not write; verify with `LoginStartupInstallerShould`
- [x] 1.3 Turning off disables and deletes only CloudSync's own unit and entry; verify with `LoginStartupInstallerShould`

## 2. Desktop client

- [x] 2.1 Add the option to Settings > General and the onboarding review step, with en-GB and es-ES texts; verify with `LoginStartupViewModelShould`
- [x] 2.2 Start with the window hidden when run with `--tray`; verify with `TrayStartShould`
