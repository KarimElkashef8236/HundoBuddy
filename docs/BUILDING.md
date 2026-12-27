# Building

Requires the .NET SDK and a local copy of the game.

```bash
dotnet build -c Release -p:SubnauticaDir="C:\Program Files (x86)\Steam\steamapps\common\Subnautica"
```

`dist/` then holds the release zip and `HundoBuddy-Updater.zip`.

- [tests/](../tests/README.md) has the automated tests and how to run them.
- `setup/build-setup.ps1` builds one zip that installs everything (Nitrox, BepInEx, SubmersedVR and HundoBuddy) on
  a friend's PC.

To release a version:

1. Change it in `HundoBuddy.csproj` and `src/Plugin.cs`, and run the tests, which also build it. The updater only
   compares version numbers, so never publish two different builds under one number.
2. If you share the everything-in-one zip, run `setup/build-setup.ps1` now, so it holds this same build.
3. Publish a GitHub release tagged `v<version>` with `HundoBuddy-<version>.zip` and `HundoBuddy-Updater.zip`
   attached. The updater picks it up from there.
