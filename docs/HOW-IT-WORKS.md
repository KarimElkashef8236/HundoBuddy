# How HundoBuddy works

For developers and curious players. Every section names its source files, and those explain themselves in more detail.

## The whole picture

Source: [Plugin](../src/Plugin.cs), [Hooks](../src/Hooks.cs)

HundoBuddy is a BepInEx plugin. It runs inside each player's game, next to SubmersedVR and the Nitrox client, and changes
what they do by hooking into their methods. The Nitrox server in the middle is the ordinary one. Nothing is installed on it.

```mermaid
flowchart LR
    subgraph A["Your PC"]
        hundoA["HundoBuddy"]
        nitroxA["Nitrox client"]
        gameA["Subnautica"]
        vrA["SubmersedVR"]
    end
    server["Nitrox server,<br/>not modified"]
    subgraph B["Your friend's PC"]
        nitroxB["Nitrox client"]
        gameB["Subnautica"]
        vrB["SubmersedVR"]
        hundoB["HundoBuddy"]
    end
    hundoA ---|"hooks, and<br/>tagged packets"| nitroxA
    hundoA ---|hooks| gameA & vrA
    nitroxA <--> server <--> nitroxB
    nitroxB ---|"hooks, and<br/>tagged packets"| hundoB
    gameB & vrB ---|hooks| hundoB
```

## Why the two mods break each other

Source: [InputFixes](../src/InputFixes.cs), [RemoteArmsGuard](../src/RemoteArmsGuard.cs), [BodyFix](../src/BodyFix.cs),
[RemoteMotion](../src/RemoteMotion.cs), [LabelSync](../src/LabelSync.cs)

The two were never made to run together. These are the main collisions, and [FIXES.md](FIXES.md) has the full list.

| Without HundoBuddy | Why | What HundoBuddy does |
|---|---|---|
| The game freezes at the warning screen | The game builds its list of buttons once. If that happens before Nitrox has added its own, setting up the input throws and never finishes | Creates the missing actions, so Nitrox keeps its hotkeys |
| Your headset moves your friend's avatar | Nitrox builds each friend from a copy of your body, and SubmersedVR takes every such body for yours | Skips SubmersedVR's body patches for everybody but you |
| Your friend is invisible | The body that Nitrox copies has been rewired for VR, so the place for held items isn't where Nitrox looks for it | Makes a clean copy, with the arm bones as they were before VR |
| Friends dart back and forth | Nitrox closes the whole gap to a friend in one physics step. That suits the game's step of 0.1 s, but SteamVR sets it to about 0.011 s at 90 Hz | Moves friends at their real speed, and takes out what is left of the gap over 0.15 s |
| Names typed in VR don't reach your friend | SubmersedVR's keyboard bypasses the step in which Nitrox sends them | Sends them when the keyboard closes |

## Hands and events through a server that doesn't know them

Source: [HandSync](../src/HandSync.cs), [HandCodec](../src/HandCodec.cs), [FingerCodec](../src/FingerCodec.cs),
[PeerEvents](../src/PeerEvents.cs), [MailCodec](../src/MailCodec.cs), [NitroxBridge](../src/NitroxBridge.cs)

The server only passes on kinds of packet that it knows. So HundoBuddy uses three of Nitrox's own, with an id in them that
belongs to nothing in the world. The id starts with the letters `HB` and names the kind of message and the sender. A
checksum makes sure that it really is one of HundoBuddy's.

| What | Nitrox packet | How it travels |
|---|---|---|
| Hands, fingers, bats, cues, voices | `VehicleMovements` | May get lost and isn't sent again |
| Greetings and single events, such as a stroke | `ItemPosition`, which Nitrox itself never sends | Reliable, with room for one byte and seven numbers |
| Longer texts, pictures, the end of a pool shot | `PlayerCinematicControllerCall`, because it has a free text | Reliable, in pieces of 900 characters |

- **Hands** go out 30 times a second, or 5 to 60 if you change the setting, and only once somebody has asked for them. Each
  hand is a place and a rotation, measured from your eyes. Ten fingers fit into one more entry, with 8 bits each.
- **Receiving:** HundoBuddy sees these packets before Nitrox does and takes its own entries out. The rest stays in for Nitrox.
- **A game without HundoBuddy** looks for a vehicle, a thing or a ladder with that id, finds none and does nothing.
- **The server** logs a warning for each id that it doesn't know. So the ids of your hands always stay the same.
- **Trust:** the sender in a packet isn't verified. HundoBuddy trusts the other players, as Nitrox does.

## The same pool shot on two PCs

Source: [PoolSim](../src/Pool/PoolSim.cs), [PoolStrike](../src/Pool/PoolStrike.cs), [PoolMessages](../src/Pool/PoolMessages.cs),
[PoolRun](../src/Pool/PoolRun.cs), [PoolMatch](../src/Pool/PoolMatch.cs), [PoolMatch.Line](../src/Pool/PoolMatch.Line.cs)

Nobody sends where the balls are while they roll. The stroke is sent, and both PCs work out the whole shot from it. They
have to agree to the last bit, because one wrong bit in the first ball is another table ten contacts later.

- **Fixed steps.** The physics runs in steps of 1 ms, and of 5 millionths of a second where more than two things touch.
- **Only sums that come out the same everywhere:** `+ - * /` and the square root, always in the same order. Sine and cosine
  aren't the same on every PC, so the way of the cue travels as a slope and not as an angle.
- **The same start.** Balls at rest lie on whole steps of 1/32768 m, which is 0.03 mm.
- **Round first, then play.** The striker's own PC plays from the rounded stroke as well.

A stroke is 72 bits, or 9 bytes: 18 for the direction, 14 for the speed, 10 for how far the cue is raised, 20 for where the
tip meets the ball, 7 for worn chalk, 2 for the kind of cue, and 1 for whether a second touch counts. The event around it
adds the number of the shot, the place of the cue ball, the time, and a check number of the match before the stroke.

```mermaid
sequenceDiagram
    participant A as Striker's PC
    participant B as Friend's PC
    Note over A,B: Everything goes through the Nitrox server
    Note left of A: Rounds the stroke<br/>to 9 bytes
    A->>B: Stroke, cue ball, check number
    Note right of B: Looks whether the<br/>check number fits
    Note over A,B: Both work out the same shot
    A->>B: Result, 0.65 s after the stroke at the earliest
    Note right of B: Compares it with<br/>its own end of the shot
```

**If the two ever differ,** the PC of whoever is at the table is right. Its result usually arrives seconds before the balls
lie still, and the friend's balls are led to the true places in the last half second. If the check number doesn't even fit
before a stroke, the friend's PC holds the stroke back and asks for the whole match, about 330 bytes.

## Table tennis, and the delay between two players

Source: [Ball](../src/Tennis/Ball.cs), [Flight](../src/Tennis/Flight.cs), [FlightRun](../src/Tennis/FlightRun.cs),
[TennisMatch](../src/Tennis/TennisMatch.cs), [Slide](../src/Tennis/Slide.cs), [SlideFriend](../src/Tennis/SlideFriend.cs),
[Chain](../src/Tennis/Chain.cs), [TennisWire](../src/Tennis/TennisWire.cs)

The ball weighs 2.7 g. Its drag and lift come from measured numbers and change with speed and spin. It moves in steps of 4 ms,
or 250 a second. Near the net and the rim of the table a step is cut into up to 16, because a fast ball would go through them
in one. The rule for sums is the same as at the pool table. At each hit both PCs work out the whole way of the ball at once,
from the same rounded numbers. Your bat goes out 60 times a second in play, with a copy of your last message, so a stroke
whose own packet got lost is made good before the ball is there.

A message takes a moment to arrive, and in a rally nobody can wait for it. So the delay is hidden in one place only:

- **What you have to hit is real.** Your own bat is never late, and the ball that comes to you flies at its real speed.
  Whoever has to strike the ball also judges it.
- **The ball that flies away** leaves your bat at real speed, then flies a little slower, but never below 60 percent, until it
  is as far on its way in your picture as in your friend's. From then on it fits your friend's bat, whenever they strike.
- **Small gaps slide.** If your friend's ball starts a little beside where you saw the old one, the picture glides over in
  70 ms, while your bat meets the true ball. A gap of more than 0.6 m stays a jump.
- **No clock is shared.** Each PC works out from the last packets where the other one's time lies in its own.
- **The score** is a chain of numbered messages. Only one PC at a time may add the next one, and the other compares a
  checksum of the match. Nobody loses a point while the line is dead.

## Lockers that two people use

Source: [StoreNet](../src/StoreNet.cs), [StoreWorker](../src/StoreWorker.cs), [Crossings](../src/Crossings.cs),
[ItemCrossing](../src/ItemCrossing.cs)

All lockers of the Cyclops count as one store, except those turned into machines and those whose label begins with
"Private" or "Mail". Things move one by one, about 15 a second. Whatever stops that in the middle, everything is in the bag
or in a locker.

Nitrox shares each move but asks nobody first. If both of you take the last battery, each game puts it into its own bag,
hears that the other one has it, and believes that. Then nobody has it. HundoBuddy notices that two moves have crossed, waits
until nobody has moved the thing for two seconds, and says once more where it is in its own game. Who was right doesn't
matter, as long as all games agree. This also holds for things you move by hand.

It works when only one of you has HundoBuddy, too, unless that player leaves or takes a locker apart within the two seconds.
To make crossings rare, the two of you take from different ends of the list.

## The rooms

Source: [HallRoom](../src/Hall/HallRoom.cs), [RoomSwap](../src/Hall/RoomSwap.cs)

At both tables you choose what you see around you: a calm dark hall, your Cyclops, or a games room at the sea floor. It is only
for you, and nothing of it is ever sent. The dark hall is the door between the others. Once it hides the ship completely, the
games room takes its place, still black, and its lamps go up. In an alarm all of it is gone at once.

## How it is tested

Source: [tests/README.md](../tests/README.md), [HookTests](../tests/HookTests.cs), [WireTests](../tests/WireTests.cs),
[PoolPhysicsTests](../tests/Pool/PoolPhysicsTests.cs), [PoolTwoPlayers](../tests/Pool/PoolTwoPlayers.cs),
[BallTests](../tests/Tennis/BallTests.cs), [TwoPlayers](../tests/Tennis/TwoPlayers.cs), [StoreNetTests](../tests/StoreNetTests.cs)

The automatic tests need no headset and don't start the game. They read the real DLLs of Subnautica, Nitrox and SubmersedVR
on your PC, so they notice when an update changes something.

- **Hooks and packets:** every hook has to find its method and fit it, with and without SubmersedVR. HundoBuddy's packets go
  through Nitrox's own serializer.
- **Known results:** 29 recorded pool shots have to come out the same bit for bit. So do 300 paths of the table tennis ball,
  300 strokes of a bat, and 600 touches of the net and the edge. The tennis numbers come from the model it was designed with.
- **Two players on a bad line:** two simulated PCs play whole matches while messages get lost or come late. In one pool test
  the friend's PC gets a slightly different stroke on purpose, and both still have to end up with the same match.
- **Lockers:** two or three simulated games move things at once. In the end each has to be in one place, the same for everyone.
- **The real game:** 1.1.0 was tried in two running copies of it. One had a simulated Quest 3: a SteamVR driver that moves the
  head and both controllers and presses their buttons. [TESTING.md](TESTING.md) is a checklist.

## What happens when something doesn't fit

Source: [Hooks](../src/Hooks.cs), [HookGuard in HelmControls](../src/HelmControls.cs)

HundoBuddy looks up Nitrox's types and methods by name, and only after Nitrox has loaded. Version 0.1.0 did it earlier, and
that stopped Nitrox from starting. With SubmersedVR there are 371 hooks, without it 234. The log counts them.

- **A method is missing,** perhaps after an update: that one fix stays off, the log names it, and the others go in.
- **A type never turns up:** 90 seconds after Nitrox has loaded, HundoBuddy stops looking and logs a warning.
- **A feature keeps failing:** many of them count their errors. After more than five, the feature leaves things alone.
- **There is no Nitrox:** none of these hooks go in. One small one at the start of the game's input finds nothing to do.
