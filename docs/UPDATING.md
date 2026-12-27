# Updating

`Update HundoBuddy.bat`, from
[HundoBuddy-Updater.zip](../../../releases/latest/download/HundoBuddy-Updater.zip),
installs the newest version and points the **Nitrox (Subnautica VR)** desktop shortcut at its updater. Always start from that
shortcut. It checks for a new version, installs it, then opens Nitrox, so everyone ends up on the same one.

- Without internet, or if an update fails, it opens Nitrox anyway with the version you have.
- It only downloads releases from this repository, and compares each download with the checksum GitHub publishes.
  That catches damaged downloads. It also means you trust whoever controls this repository, as with any mod.
- It only changes `BepInEx/plugins/HundoBuddy` and `Subnautica_Data/Managed/Valve.Newtonsoft.Json.dll`. The version
  before is kept in `BepInEx/HundoBuddy-backup`.
- To stop updating, start `Nitrox.Launcher.exe` directly.
- The log of the last check is `%LOCALAPPDATA%\HundoBuddySetup\logs\update.log`.
