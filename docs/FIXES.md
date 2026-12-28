# What HundoBuddy fixes

Nitrox and SubmersedVR were never made to run together. This is what goes wrong when they do, why, and what HundoBuddy does about it.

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
| A friend floats in the water while their vehicle drives off | A movement message that arrives late unseats their avatar for the rest of the ride | Ignores late messages just after they get in |
| You get stuck on small steps | Nitrox's setup for walking in a Cyclops overwrites the player's step height and slope limit | Puts the game's own values back |
| Creatures you kill live on for your friend | Only the game that moves a creature may finish its death | Asks the server for the creature first, with Nitrox's own request |
| Bulkhead doors differ between players | Nitrox doesn't send them | Shares each door that is used |
| Chat can't be read or written in VR | Nitrox's window sits at the edge of a monitor and needs a keyboard | Shows lines in the message corner; a Chat button on the PDA |
| Riding in a Cyclops judders | The ship moves in physics steps that don't match the headset's frames, and is placed where the last message said | Draws ships between those steps, on the server's clock |
| Walking aboard judders | Nitrox moves you in physics steps, some frames twice and some not at all | Moves you once per frame, by the frame's own time |
| Health, leaks and fires in a Cyclops differ | Nitrox sends them only along with something else, or not at all | Shares them, with Nitrox's own messages where it has them |
| The Cyclops explodes early for passengers | When the pilot stands up during the countdown, Nitrox reports the ship as destroyed | Holds that message back until the real end |
| You rejoin in open water | Nitrox puts you where you stood in the world, not in the ship | Puts you where you stood aboard |
| Joining takes long in VR | Nitrox divides its loading time by a frame limit that SteamVR sets to -1 | Gives loading a fixed slice of each frame |
| Lying down leaves a black screen | The server keeps the time, and never answers | Wakes you, and skips the night when everyone sleeps |
| The Cyclops is thrown away | The game that doesn't move the ship keeps the speed of every bump, and uses it when it takes over | Hands over the ship's real speed, and takes away what a bump adds |
| A swapped power cell or battery leaves an empty slot | Nitrox can apply taking out and putting in in the wrong order | Puts the right one in |
| The Seaglide's torch and map seem to switch together | A is also the button for taking things, the trigger switches the torch whatever you point at, and a new battery or a friend's game lights it too | In VR the trigger drives, a short press of A is the light and holding A the map. Only you switch your light |
| A friend stays invisible after being knocked out | A fish that nibbles at them eats their body in your game | Fish leave friends' bodies alone, and a lost one doesn't stop them from joining again |
| A thrown light stick or locker lies somewhere else for your friend | Nitrox reads its place wrongly, or never sends where it drifts to | Sends the right place, until it lies still |
| An opened crate or databox is closed again | Nitrox doesn't share or save that somebody opened it | Whoever opens it says so, and every game remembers it |
| A tank from a friend has no air in it | Nitrox shares the tank, but not what is in it | Shares and remembers how much is left when a tank comes off |
| Both of you take the same thing, and nobody has it | Each game believes the other one's message, so each shows it in the friend's bag until you join again. Any two moves that cross on the way do that | Waits two seconds until it is quiet, then says once more where the thing is, so both games agree. It works for every locker, bag and aquarium, also when only one of you has HundoBuddy |
| The game crashes after Discord closes | Nitrox calls into the connection it has already freed | Skips those calls until it has reconnected |

If Nitrox isn't loaded, HundoBuddy patches nothing, so single-player VR is unaffected.

## What it doesn't do

- **No custom avatar.** Remote players use Nitrox's standard diver.
- **Vehicle entry is unchanged.** Nitrox's server-side lock decides who gets in. If entering a vehicle
  a friend used doesn't work, tell us, because that's the first thing to test.
- **Hotkeys need a keyboard.** Nitrox's chat key isn't bound to the VR controllers. Use the PDA's Chat button.
- **Damage to a creature doesn't add up.** Each game counts only its own player's hits, so a creature dies once one of
  you has done enough damage. Kills by torpedoes, ramming or other creatures stay as Nitrox does them.
- **A lost Cyclops is gone.** Nitrox doesn't save its wreck, so what is left in the lockers is lost when the server
  restarts. Empty them first, or stop the server and restore a backup within about 20 minutes: it keeps the last ten
  saves, one every two minutes.
- **Fingers are estimates.** Touch controllers don't track fingers. SteamVR works them out from the buttons,
  triggers and grips you touch. Bare-hand tracking isn't supported.
- **Hand sharing trusts the other players,** just as Nitrox itself does. A modified client could fake them.
- **The Nitrox server log gets up to three warnings per player per server run** saying a player updated an object
  they don't own. That's the hand and finger stream; it's harmless.
