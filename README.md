# HundoBuddy

Play Subnautica multiplayer in VR, with motion controls. HundoBuddy is a BepInEx plugin that lets
[Nitrox](https://github.com/SubnauticaNitrox/Nitrox) and
[SubmersedVR](https://github.com/Okabintaro/SubmersedVR) run together.

> **Status:** 0.1.3 has been played for over an hour by two players in VR. What's new in 0.2.0 has passed its
> automated tests, but hasn't been tried in a headset yet. Back up your saves.

**Already have HundoBuddy?** Download
[HundoBuddy-Updater.zip](https://github.com/KarimElkashef8236/HundoBuddy/releases/latest/download/HundoBuddy-Updater.zip),
extract it and double-click `Update HundoBuddy.bat`. You only need to do that once; see [Updating](#updating).

## Changes in 0.2.0

- **New: see each other's fingers.** Point, grab or make a fist, and your friend sees it. It uses the finger
  positions SteamVR estimates from your controllers, and SubmersedVR's own finger poses. Everyone needs 0.2.0
  for this; with 0.1.3 you still see each other's hands. If it looks wrong, turn off `Hands.ShowOtherFingers`.
- **Fixed: a tool your friend draws right after picking it up now shows in their hand.** The message about it
  arrives before the tool has spawned in their inventory here, and Nitrox 1.8.1 gives up on it. HundoBuddy
  waits for the tool instead.
- **Fixed: names typed in VR now reach the other players.** That covers beacons, lockers and signs. SubmersedVR's
  keyboard skipped the step where Nitrox sends them, or changed the text just after it.
- **New: a note in the game when versions don't match.** It says who has the older or newer HundoBuddy, and
  tells you when someone's game doesn't answer at all.
- **New: updates itself.** Starting the game from the desktop shortcut gets the newest version first.

## Changes in 0.1.3

- **Fixed: other players darting back and forth.** Nitrox moves a remote player by trying to close the whole
  gap to its last known position in a single physics step. SteamVR forces the physics step to your headset's
  refresh rate (about 11 ms instead of Subnautica's 100 ms), so that correction is about 9 times too strong
  and overshoots back and forth. HundoBuddy now moves remote players at their real speed, plus a correction
  spread over 0.15 s, which stays smooth at any refresh rate.
- **New: see each other's real hand movements.** Each player's VR controller positions are sent about
  30 times a second and shown on their avatar with the game's own arm IK. It needs both players on 0.1.3 or later.
  Players without HundoBuddy are unaffected and never see errors from it.
- **Fixed: remote avatars had collapsed forearms and a hidden torso.** They are copies of your VR body, which
  SubmersedVR changes for first-person VR. HundoBuddy now saves your original arm bones and body meshes
  before SubmersedVR changes them, and restores them on the copy.
- Nitrox's own vehicle and chair hand placement now works on remote avatars too.
- Hands turn together with the avatar's torso, instead of running ahead of it on a turn.
- If an avatar's arms can't be put back in shape, they keep their normal animation and the log says why,
  rather than being posed into a mess. Your game then tells the others not to send it hand movements.
- If one vitals bar can't be copied, the others still update. Before, one missing bar froze all four.
- If building a remote avatar fails, HundoBuddy now makes a simpler copy instead of handing the VR body to
  Nitrox, whose own version can't cope with it and would leave everyone else invisible.

## Changes in 0.1.2

- **Fixed: joining players spawned inside each other and couldn't move.** SubmersedVR patches
  `ArmsController.Start` for every arms controller, not just yours. Nitrox's remote avatars are copies of
  your body, so when a friend's avatar spawned, SubmersedVR attached your VR hands to it and re-ran the VR
  camera setup. Your headset then drove your friend's avatar. 0.1.2 skips SubmersedVR's five player-body
  patches for remote avatars.
- Remote avatars are now copied while inactive, so copied VR scripts never start, and SubmersedVR's moved
  hand bones are put back, so held items attach to the hand again.

## Changes in 0.1.1

- **Fixed: 0.1.0 stopped Nitrox from starting.** It inspected Nitrox's patch code the moment
  `NitroxPatcher.dll` loaded, before Nitrox could find `NitroxClient.dll`. The game's runtime remembered
  that failed lookup, so Nitrox's own startup then failed with `Could not load file or assembly 'NitroxClient'`.
  0.1.1 waits until NitroxClient has loaded, and installs its hooks afterwards from the game's update loop.
- Hooks that aren't ready yet are retried instead of being given up on.

## What it fixes

| Problem | Cause | Fix |
|---|---|---|
| Game freezes at the warning screen | Nitrox's hotkeys are missing from `GameInput.AllActions`, so input setup throws and never finishes | Creates the missing input actions |
| Chat and Discord hotkeys | Keeping them requires the fix above, rather than deleting them | Both stay working, on the keyboard |
| SteamVR input fails under Nitrox | Nitrox's assembly resolver throws on any missing DLL | Makes the resolver return null, and ships the DLL SteamVR needs |
| Friend is invisible | Nitrox's body clone assumes a fixed path for the held-item attach point | Builds the clone with that path guaranteed, without VR components |
| Remote player vitals error out | SubmersedVR moves the HUD bars Nitrox looks for | Searches both places; a missing bar costs only that bar |
| Players control each other's avatars | SubmersedVR's VR setup also runs on remote avatars | Keeps SubmersedVR's player patches on your own body |
| Other players dart back and forth | Nitrox's position correction assumes a 100 ms physics step; SteamVR uses about 11 ms | Moves remote players at their real speed with a gentler correction |
| Other players' hands hang at their sides | Nitrox doesn't send VR hand positions | Shares hands and fingers through the unmodified Nitrox server |
| A friend's hand looks empty after they pick up a tool | The message arrives before the tool has spawned, and Nitrox drops it | Waits for the tool, then shows it |
| Beacon, locker and sign names typed in VR don't sync | SubmersedVR's keyboard bypasses the step where Nitrox sends them | Sends them when the keyboard closes |

If Nitrox isn't loaded, HundoBuddy patches nothing, so single-player VR is unaffected.

## What it doesn't do

- **No custom avatar.** Remote players use Nitrox's standard diver.
- **Vehicle entry is unchanged.** Nitrox's server-side lock decides who gets in. If entering a vehicle
  a friend used doesn't work, tell us, because that's the first thing to test.
- **Hotkeys need a keyboard.** Nitrox's chat key isn't bound to the VR controllers.
- **Fingers are estimates.** Touch controllers don't track fingers. SteamVR works them out from the buttons,
  triggers and grips you touch. Bare-hand tracking isn't supported.
- **Hand sharing trusts the other players,** just as Nitrox itself does. A modified client could fake them.
- **The Nitrox server log gets up to three warnings per player per server run** saying a player updated an object
  they don't own. That's the hand and finger stream; it's harmless.

## Requirements

Everyone playing needs:

- Subnautica (latest default branch on Steam or Epic)
- [BepInEx 5](https://github.com/BepInEx/BepInEx) for Subnautica
- SubmersedVR 0.2.x
- Nitrox 1.8.1, launched through the Nitrox launcher
- A Quest 3 or other headset connected through SteamVR

## Install

1. Back up your saves.
2. Remove `BepInEx/plugins/NitroxVrCompat` if you have it. Don't run both.
3. Extract `HundoBuddy-0.2.0.zip` from the
   [latest release](https://github.com/KarimElkashef8236/HundoBuddy/releases/latest) into the folder containing
   `Subnautica.exe`.
4. In the Nitrox launcher's options, replace the Subnautica launch arguments (`-vrmode none`) with
   `-vrmode openvr` and save. Don't keep both, or the game starts without VR.
5. Download [HundoBuddy-Updater.zip](https://github.com/KarimElkashef8236/HundoBuddy/releases/latest/download/HundoBuddy-Updater.zip),
   extract it and run `Update HundoBuddy.bat` once. It makes the **Nitrox (Subnautica VR)** desktop shortcut. If it
   can't find Nitrox, it asks for its folder.
6. Connect your headset to SteamVR, then start from that shortcut.

## Updating

`Update HundoBuddy.bat`, from
[HundoBuddy-Updater.zip](https://github.com/KarimElkashef8236/HundoBuddy/releases/latest/download/HundoBuddy-Updater.zip),
installs the newest version and points the **Nitrox (Subnautica VR)** desktop shortcut at its updater. Always start from that
shortcut. It checks for a new version, installs it, then opens Nitrox, so everyone ends up on the same one.

- Without internet, or if an update fails, it opens Nitrox anyway with the version you have.
- It only downloads releases from this repository, and compares each download with the checksum GitHub publishes.
  That catches damaged downloads. It also means you trust whoever controls this repository, as with any mod.
- It only changes `BepInEx/plugins/HundoBuddy` and `Subnautica_Data/Managed/Valve.Newtonsoft.Json.dll`. The version
  before is kept in `BepInEx/HundoBuddy-backup`.
- To stop updating, start `Nitrox.Launcher.exe` directly.
- The log of the last check is `%LOCALAPPDATA%\HundoBuddySetup\logs\update.log`.

## Testing checklist

Work through these in order. `BepInEx/LogOutput.log` has the details if one fails.

1. **Log:** lines starting `Hooked`, ending at `(26/26)`. Without SubmersedVR there are 16.
2. **Menu:** you get past the warning screen, and the controllers work in the main menu.
3. **Solo join:** you can join a server and move around.
4. **Friend visible:** your friend appears with a body and name, and animates.
5. **Vitals:** the bars above your friend update when they take damage.
6. **Hotkey:** the chat key opens chat on the keyboard.
7. **Vehicles:** each of you can enter a Seamoth the other just left, and a Cyclops chair.
8. **Smooth movement:** your friend swims and walks smoothly on your screen, with no darting. The log says
   `Smoothing remote players. Physics step here is ... ms`.
9. **Hands:** the log says `Player N has HundoBuddy` and `Showing player N's VR hand movements`, and their
   avatar's hands follow their controllers. Their arms and torso are visible.
10. **Fingers:** point, make a fist and give a thumbs up. Your friend sees the same. Holding a tool keeps the
    tool's own grip.
11. **Tools:** with an empty quick slot, your friend drops a tool and picks it up again. It shows in their hand.
12. **Names:** rename a beacon, a locker and a sign in VR. Your friend sees the new names without rejoining.
13. **Inside a base:** your friend stays put and faces the right way when they walk around a habitat.
14. **Single-player:** launching through Steam shows `nothing is patched` and plays normally.

## Config

`BepInEx/config/gg.hundobuddy.nitroxvr.cfg` is created on first run.

| Setting | Default | Meaning |
|---|---|---|
| `Input.KeepNitroxHotkeys` | `true` | Register Nitrox's hotkeys |
| `Diagnostics.VerboseLogging` | `false` | Extra log detail for bug reports |
| `Movement.SmoothRemotePlayers` | `true` | Smooth other players' movement. Turn off to compare with Nitrox's own |
| `Hands.ShareMyHands` | `true` | Send your VR hand and finger movements to other HundoBuddy players |
| `Hands.ShowOtherHands` | `true` | Show other players' VR hand movements |
| `Hands.ShowOtherFingers` | `true` | Also curl their fingers the way they do |
| `Hands.SendRate` | `30` | Hand updates sent per second (5 to 60) |
| `Hands.OffsetUp` / `Hands.OffsetForward` | `0` | Nudge other players' hands if they look too low or too close (metres) |
| `Messages.ShowInGame` | `true` | Show a short note in the game when versions don't match |

## Build

Requires the .NET SDK and a local copy of the game.

```bash
dotnet build -c Release -p:SubnauticaDir="C:\Program Files (x86)\Steam\steamapps\common\Subnautica"
```

`dist/` then holds the release zip and `HundoBuddy-Updater.zip`.

- [tests/](tests/README.md) has the automated tests and how to run them.
- `setup/build-setup.ps1` builds one zip that installs everything (Nitrox, BepInEx, SubmersedVR and HundoBuddy) on
  a friend's PC.

To release a version:

1. Change it in `HundoBuddy.csproj` and `src/Plugin.cs`, and run the tests, which also build it. The updater only
   compares version numbers, so never publish two different builds under one number.
2. If you share the everything-in-one zip, run `setup/build-setup.ps1` now, so it holds this same build.
3. Publish a GitHub release tagged `v<version>` with `HundoBuddy-<version>.zip` and `HundoBuddy-Updater.zip`
   attached. The updater picks it up from there.

## License

GPL-3.0-or-later. See `LICENSE` and `NOTICE.md`.
