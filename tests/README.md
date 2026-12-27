# Tests

They need no headset and don't start the game. They read the real DLLs of your Subnautica, Nitrox and SubmersedVR
installs, so they also notice when an update of one of those changes something HundoBuddy relies on.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests\run.ps1
```

It builds HundoBuddy, then runs every part at the same time. It takes under a minute.

| Part | What it checks |
|---|---|
| `HundoBuddyTests all` | The hand, finger and handshake formats, talking to 0.1.3, the waiting line for held tools, the version notes, chat text, high fives, markers, warnings, doors, leaning, who gets a killed creature, and real packets through Nitrox's own serializer |
| `HundoBuddyTests pool` | The pool table and the hall only; also in `all` |
| `HundoBuddyTests hooks-vr` / `hooks-flat` | Every hook finds its target and fits it, with and without SubmersedVR |
| `setup.tests.ps1` | The installer and uninstaller with small stand-in packages: clean installs, installing twice, a setup that stops halfway, shortcuts. Your own game, Nitrox and shortcuts aren't touched |
| `updater.tests.ps1` | The updater against a fake game folder and a fake release server on this PC: normal updates, bad downloads, no internet, files in use, shortcuts |

If your folders aren't the usual ones, set `SUBNAUTICA_DIR` and `NITROX_DIR` first.

What they can't check is anything that needs the game running: how fingers look on an avatar, or whether a tool
appears in a hand. The [checklist](../docs/TESTING.md) covers that.
