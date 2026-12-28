# Settings

Most settings are on the HundoBuddy page of the game's options and work at once. All of them are in
`BepInEx/config/gg.hundobuddy.nitroxvr.cfg`, which is created on first run.

[Controls](#controls) | [Performance](#performance) | [Input](#input) | [Diagnostics](#diagnostics) | [Movement](#movement) | [Cyclops](#cyclops) | [Seaglide](#seaglide) | [Vehicles](#vehicles) | [Tools](#tools) | [World](#world) | [Hands](#hands) | [Together](#together) | [Creatures](#creatures) | [Prayer](#prayer) | [Messages](#messages) | [Sky](#sky) | [Games](#games) | [TableTennis](#tabletennis) | [Pool](#pool) | [Voice](#voice)

## Controls

| Setting | Default | Meaning |
|---|---|---|
| `Controls.SwimUpAndDown` | `RightStick` | VR: what swims you up and down. RightStick: push the right stick up or down, and the grips only take hold of things. Grips: right grip up, left grip down, as SubmersedVR has it. Reaching for something and missing it then swims you away from it |
| `Controls.HintsAtYourHand` | `true` | VR: a few words at your hand say what a grip does there, a few times each. Turn it off and your hand only ticks |

## Performance

| Setting | Default | Meaning |
|---|---|---|
| `Performance.Quest3Profile` | `Auto` | Auto: with a Quest 3 the game draws a slightly smaller picture, shorter shadows and simpler water, so that it runs smoothly. The picture's size follows your graphics card. What you change yourself in the game's options stays as you want it. Off gives everything back |
| `Performance.Quest3ProfileLeaves` | | Written by HundoBuddy: what you have changed yourself in the game's options, so that Quest3Profile leaves it alone. Switch Quest3Profile off and on to start over |
| `Performance.RateHints` | `true` | Says once in an evening when your headset asks for more pictures than your PC can make, and which rate would be smoother |

## Input

| Setting | Default | Meaning |
|---|---|---|
| `Input.KeepNitroxHotkeys` | `true` | Register Nitrox's hotkeys |

## Diagnostics

| Setting | Default | Meaning |
|---|---|---|
| `Diagnostics.VerboseLogging` | `false` | Extra log detail for bug reports |

## Movement

| Setting | Default | Meaning |
|---|---|---|
| `Movement.SmoothRemotePlayers` | `true` | Smooth other players' movement. Turn off to compare with Nitrox's own |
| `Movement.ShareLeaning` | `true` | Let others see you lean and step around your room, up to 40 cm |
| `Movement.SmoothRides` | `true` | Show a Cyclops, Seamoth or Prawn Suit another player drives as smoothly as they see it themselves. Turn off to compare with Nitrox's own movement |
| `Movement.SmoothWalking` | `true` | Walk through a Cyclops as smoothly as through a seabase. Turn off to compare with Nitrox's own movement |
| `Movement.NormalHeightAfterSitting` | `true` | VR: when you sat while the view was recentred, as at the helm, and then stand up, your view goes back to its normal height in a blink. Otherwise you are half a metre too tall, and the hatch and the ladders are out of reach |

## Cyclops

| Setting | Default | Meaning |
|---|---|---|
| `Cyclops.GrabWheel` | `true` | VR: at the Cyclops's helm, close your grip near the wheel to hold it, with one hand or both, and turn it to steer. The thumbstick still drives forward and back, and steers while nobody holds the wheel |
| `Cyclops.WheelPushPull` | `true` | VR: while you hold the Cyclops's wheel, pull it towards you to rise and push it away to dive |
| `Cyclops.PushHorn` | `true` | VR: hit the middle of the Cyclops's wheel with your hand to sound the horn |
| `Cyclops.HelmPad` | `true` | In VR, show small copies of the helm's buttons beside the Cyclops's wheel, which you press with a fingertip. The big ones keep working |
| `Cyclops.SeatForward` | `0` | In VR, moves you forward (metres) in the Cyclops's pilot seat, or back below 0. At the helm you can also hold X and push the right stick right or left |
| `Cyclops.SeatHeight` | `0` | In VR, moves you up (metres) in the Cyclops's pilot seat, or down below 0. At the helm you can also hold X and push the right stick up or down |
| `Cyclops.CruiseControl` | `true` | At the helm, push the stick forward and click it (keyboard: hold W and press X, gamepad: stick and jump) to keep the Cyclops sailing while you walk around. It stops before it hits something. Flank speed overheats the engine, so it only works with the speed lever, while somebody sits at the helm |
| `Cyclops.VehicleUpgradesAboard` | `true` | Make Seamoth and Prawn Suit upgrades at the Cyclops's own fabricator, without building a moonpool |
| `Cyclops.LaunchBayTerminal` | `true` | Switch on the terminal in the Cyclops's launch bay, where you name and paint the docked Seamoth or Prawn Suit |
| `Cyclops.LightMoods` | `true` | Hold the Cyclops's inside light switch for half a second to change the mood: normal, evening, deep blue, red night watch. You both see it |
| `Cyclops.HighBeams` | `true` | Hold the Cyclops's floodlight switch for half a second to turn on high beams that reach further ahead. You both see them |
| `Cyclops.HullCreaks` | `true` | The Cyclops's hull groans now and then when you go deep, and when you dive fast. You both hear the same groan |
| `Cyclops.FeelTheShip` | `true` | In VR you feel the Cyclops in your hands: a soft hum at the engine and at full speed, and a touch when it sets off, stops hard or scrapes along something |
| `Cyclops.PowerLowVoice` | `true` | The Cyclops tells you when its power falls below 20 percent, at most once in five minutes |
| `Cyclops.SleepTogether` | `true` | When everyone in the session lies in bed, the time skips ahead: at night to noon, during the day to midnight. Everyone needs HundoBuddy for it, and one of you must be allowed to change the time, which the host is |
| `Cyclops.Knock` | `true` | In VR, make a fist and rap on a wall, door, window or locker in the Cyclops: everyone aboard hears it there. Off also mutes your friend's knocking |
| `Cyclops.CrewOnHologram` | `true` | Show everyone aboard as a small figure in the hologram of the Cyclops next to the helm, in the colour they have in Nitrox |
| `Cyclops.SayWhoHasTheHelm` | `true` | Show a short note when another player sits down at the helm while you are elsewhere on the ship, at most once a minute |
| `Cyclops.LeakNotes` | `true` | Show a short note when the Cyclops you are in springs a leak, with the room and the side of the ship to weld |
| `Cyclops.SmoothLadders` | `true` | In VR, ladders and hatches blink for a moment instead of jumping. You keep looking the way you looked, and your tool comes back in your hand |
| `Cyclops.CalmDocking` | `true` | In VR, keep your view level while the Seamoth or Prawn suit is launched or docked, instead of tilting it along |
| `Cyclops.DuckUnderSmoke` | `true` | In VR, bend down or crouch when the Cyclops is full of smoke, and you see better: the smoke is thinner near the floor |
| `Cyclops.CoolTheEngine` | `true` | Spray the Cyclops's engine with a fire extinguisher to cool it down, so you can go flat out for longer before it catches fire |
| `Cyclops.ShareAlarm` | `true` | Start the Cyclops's alarm for everyone aboard when something hits it, not only for whoever drives |
| `Cyclops.CountEveryBite` | `true` | Crabsquids and ampeels hurt the Cyclops whoever's game moves them. Without this, many of their bites do nothing in multiplayer. Both players need it on |
| `Cyclops.SeaMap` | `true` | Show the sea floor around the ship on the sonar map next to the helm, and creatures up to 160 metres away, all to the same scale. The red ball is how far creatures can hear the ship |
| `Cyclops.SeaMapNames` | `true` | Name the creatures on the sonar map when you stand next to it, and warn you there when one starts hunting the ship |
| `Cyclops.MarkCreatures` | `true` | Mark a creature on the sonar map by touching or clicking it, so everyone aboard sees where it is. Turning this off also hides marks from others |
| `Cyclops.CopilotPad` | `true` | In VR, show small copies of the ship's ability buttons next to the sonar map, for whoever isn't steering |
| `Cyclops.ShareCameraLamp` | `true` | See the light of the outside camera another player is steering, and let them see yours |
| `Cyclops.CameraHeading` | `true` | Show which way you look and how deep you are in the Cyclops's outside cameras, so you can call out "reaper at 210" |
| `Cyclops.OutsideScreen` | `true` | When the Cyclops backs up, or sinks or rises towards something, a small screen lights up right of the helm's window and shows how many metres are left |
| `Cyclops.OutsidePicture` | `true` | Also show a live picture of the water behind, below or above the Cyclops on that screen. It takes some computing power and turns itself off if your view would stutter |
| `Cyclops.GrabExtinguisher` | `true` | In VR, close your grip on a fire extinguisher and pull it off the wall. Hold it in the empty bracket and close your grip to hang it back |
| `Cyclops.PowerCellsByHand` | `true` | In VR, close your grip on one of the Cyclops's power cells and pull it out, or on an empty slot to put your fullest one in |
| `Cyclops.ClimbLadders` | `true` | In VR, climb the Cyclops's ladders with your hands: close your grip on a rung and pull, one hand after the other. Your view stands still until you are there |
| `Cyclops.DecoysByHand` | `true` | In VR, with a decoy in your bag, close your grip at the decoy tube to take it in your hand, and open your hand there to load it |
| `Cyclops.DoorsByHand` | `true` | In VR, close your grip on a door handle or on the door of a built-in locker in the Cyclops and pull to open it. Doors close the same way. One that swings towards you needs you to step back |
| `Cyclops.Burner` | `true` | Put the parts of a bioreactor into an empty wall locker in the Cyclops, and it becomes a burner. Plants and fish you put in after that are burned for ship power. Take a part out to stop it. Set it the same in both games |
| `Cyclops.WaterMaker` | `true` | Put the parts of a water filtration machine into an empty wall locker in the Cyclops, and it makes water and salt from ship power. It waits while the ship has less than 30 percent. Set it the same in both games |
| `Cyclops.WaterPlantsAboard` | `true` | Small underwater plants, such as acid mushrooms and gel sacks, also grow in the pots and planter boxes in the Cyclops |
| `Cyclops.FishTank` | `true` | Two fish of the same kind in an aquarium in the Cyclops have a young one every day, once you know how to build alien containment. Set it the same in both games |
| `Cyclops.SharePictures` | `true` | A picture you hang in a picture frame is copied to your friend's PC and hangs there too, and theirs with you. Pictures you don't hang up are never sent |
| `Cyclops.TakePictures` | `true` | Adds a button to the Photo Manager in your PDA that takes a picture after three seconds, and tells you when a friend near you takes one |
| `Cyclops.ShipsLog` | `true` | Keeps a log of what you did together in the Cyclops, to read in the PDA's Photo Manager or in a picture frame. It is stored on your PCs only |
| `Cyclops.WelcomeBack` | `true` | Says after loading where you two left off, from the ship's log |
| `Cyclops.HoldOnToHull` | `true` | Under water in VR, close your empty hand on the outside of the Cyclops while a friend is aboard, and it takes you along |
| `Cyclops.SpeedLever` | `true` | A speed lever stands left of the Cyclops's wheel: Astern, Stop, Slow, Standard, Flank. In VR, close your hand on it and push or pull. The ship keeps that speed while you steer, or walk around. Your friend can move it too. Needs the setting Cruise control |
| `Cyclops.TakeTheWheel` | `true` | Ask a friend for the Cyclops's wheel: close your hand on it while they steer, tap them on the shoulder, or click the seat. They let go of the wheel or get up, and you sit down in their place while the ship sails on |
| `Cyclops.SonarWave` | `true` | Each ping of the Cyclops's sonar runs out from the little ship on the sonar map next to the helm as a glowing wave, and creatures light up as it passes. You both see it |
| `Cyclops.SonarGrid` | `Never` | With SonarWave on: when the Cyclops's sonar also draws the game's own grid over your whole view, which shows the ground in the dark. Through the outside cameras you always see it |
| `Cyclops.HatchWheelByHand` | `true` | In VR, close your grip above the wheel of the Cyclops's lower dive hatch and turn it to leave. Pointing at the hatch and pulling the trigger works as well |
| `Cyclops.LongerLaser` | `true` | VR: aboard the Cyclops, the laser reaches things you can use from 3 metres away instead of 2 |
| `Cyclops.FineHatchWheel` | `true` | Show a finer wheel on the Cyclops's lower dive hatch, with rubber grips. Off: the game's own |
| `Cyclops.HullRails` | `true` | Show a yellow rail on the outside of the Cyclops on either side of its dive hatch. In VR, close your empty hand on one to hold on to it, also while nobody is aboard. Needs the setting Hold on to hull |
| `Cyclops.TowEye` | `true` | Show a tow eye at the stern of the Cyclops, where a Prawn Suit's hook holds well for water skiing. The hook still holds anywhere on the ship |
| `Cyclops.CraftFromLockers` | `true` | In the Cyclops, fabricators, the workbench and the builder tool also use what lies in the ship's lockers, once your bag has no more of it. Lockers whose label begins with Private or Mail are left alone |
| `Cyclops.LockerList` | `true` | Show terminals for the Cyclops's lockers on three of its walls, with a list of everything in them. Touch or click a thing to take it out, to put it away, or to light up the lockers that hold it for 15 seconds. Wall lockers whose label begins with Private or Mail are left out |
| `Cyclops.OwnBunk` | `true` | Beds in the Cyclops have a name plate. Touch or click it to make the bunk yours. You then join beside it when you left aboard that ship, and wake up there after dying |
| `Cyclops.WelcomeAboard` | `true` | When a friend joins, the Cyclops rings a bell, lights up warmly for a moment and says welcome aboard. Not after a short dropout, and not while the ship is in trouble |
| `Cyclops.GoodNight` | `true` | Rest both open hands on the Cyclops's wheel for three seconds, or sleep together, to end the evening: when all of you agree, the ship stops, the lights go down and you read how it was. The game stays open |
| `Cyclops.FriendScreen` | `true` | At the Cyclops's helm, show what a friend outside sees on a small screen. Off also means that friends can't look through your eyes |
| `Cyclops.ShipRadio` | `true` | A radio set to the left of the Cyclops's pilot seat plays for everyone aboard: the game's music, YouTube, or your own ogg, mp3 and wav files from BepInEx/config/HundoBuddy-Music. It also plays your Spotify or browser, only for you. If you stream or record, songs that aren't the game's can get you into trouble over copyright |
| `Cyclops.RadioVolume` | `0.6` | How loud the ship's radio is, only for you. The left knob of the set changes it too |
| `Cyclops.RadioFillsIn` | `true` | When a friend plays a file on the ship's radio that you don't have, you hear the game's music instead. Off: you hear nothing |
| `Cyclops.YouTubeAgreed` | `false` | You have pressed OK when the ship's radio asked about YouTube, so you agree to its terms (youtube.com/t/terms), and Google's privacy policy applies (policies.google.com/privacy). Off: YouTube is closed, nothing of it is loaded, and the radio asks again |
| `Cyclops.RadioTurnsPrograms` | `true` | While the ship's radio plays the music of a program on this PC, such as Spotify or your browser, it also turns that program louder and quieter: with the knob, the way to the set, alarms and voices. Never below a quarter, and afterwards it is as before. Off: it only presses play, stop and next |
| `Cyclops.VideoScreens` | `true` | Screens for the videos of the Cyclops's radio: one on a swing arm left of the pilot's seat, a larger one on a wall, and one at each end of the hall while you play table tennis or pool. In VR, take the one at the helm by a bar at its side. Off: the radio doesn't offer YouTube either, because its rules want its player to be seen |
| `Cyclops.WarnBeforeHullVehiclesCrush` | `true` | Aboard the Cyclops, warn 50 and 10 metres before a vehicle parked on its hull gets crushed by the depth |
| `Cyclops.HullVehiclesOnHologram` | `true` | Show vehicles that are parked on the hull in the hologram of the Cyclops next to the helm |
| `Cyclops.EggsInTheAquarium` | `true` | Eggs hatch in an aquarium in the Cyclops, as fast as in alien containment. Point at the aquarium to see how long it takes. Set it the same in both games |
| `Cyclops.HatchDangerousEggs` | `true` | Also hatch eggs of creatures that can hurt you, such as Stalkers. They stay in the aquarium until you take them out. When this is off, the aquarium doesn't take such eggs, and those inside wait. Set it the same in both games |
| `Cyclops.CuddlefishSwimsAlong` | `true` | While you are in the Cyclops, a cuddlefish that follows you swims along in front of the bow window instead of staying behind. Set it the same in both games |

## Seaglide

| Setting | Default | Meaning |
|---|---|---|
| `Seaglide.SteerWith` | `Hand` | VR: where the Seaglide takes you. Hand: where you point it, so you can look around. Head: where you look |
| `Seaglide.ClearMap` | `true` | In VR, show the Seaglide's map as a steady, clear model of the sea floor with you, your friends, the Cyclops, vehicles and beacons on it. Turn off for the game's own map |
| `Seaglide.MapInVr` | `false` | VR: whether the Seaglide's map is on. Holding A changes this, so you find the map as you left it |
| `Seaglide.MapOn` | `true` | Without VR: whether the Seaglide's map is on. The map button changes this, so you find the map as you left it |
| `Seaglide.Gauge` | `true` | In VR, show the Seaglide's battery as five small windows around the edge of its screen |
| `Seaglide.HoldOnToFriends` | `true` | In VR, hold on to a friend with a Seaglide, and it pulls you along. Open your hand to let go |
| `Seaglide.HearFriends` | `true` | Hear the motor of a friend's Seaglide when they come near. It gets louder the closer they are |
| `Seaglide.FeelMotor` | `true` | In VR, feel the Seaglide's motor softly in your hand while it speeds up. It fades out when you keep going. Two short ticks every ten seconds mean the battery is nearly empty |
| `Seaglide.BothHands` | `true` | VR: close your left hand at the Seaglide's left handle to hold it with both hands. It goes straighter then |

## Vehicles

| Setting | Default | Meaning |
|---|---|---|
| `Vehicles.SeamothStaysLevel` | `true` | In VR, the Seamoth stays level however you turn, with the nose up or down as well, so the horizon never tips. It steers the same, but the nose stops just before straight up or down, where the game would roll you over |
| `Vehicles.PrawnArmsFollowHands` | `true` | In VR, each steel arm of the Prawn Suit turns to where your hand on that side points, and works there. Off: both arms work where your right hand points |
| `Vehicles.PrawnSnapTurning` | `true` | In VR, if you chose snap turning in SubmersedVR's options, the Prawn Suit turns in the same steps. Off: it always turns smoothly |
| `Vehicles.SeamothSeatForward` | `0` | In VR, moves you forward (metres) in the Seamoth's seat, or back below 0. In the seat you can also hold X, press the right stick in and then move it |
| `Vehicles.SeamothSeatHeight` | `0` | In VR, moves you up (metres) in the Seamoth's seat, or down below 0. In the seat you can also hold X, press the right stick in and then move it |
| `Vehicles.PrawnSeatForward` | `0` | In VR, moves you forward (metres) in the Prawn Suit, or back below 0. In the seat you can also hold X, press the right stick in and then move it |
| `Vehicles.PrawnSeatHeight` | `0` | In VR, moves you up (metres) in the Prawn Suit, or down below 0. In the seat you can also hold X, press the right stick in and then move it |
| `Vehicles.SayWhoLaunches` | `true` | Show a short note when another player launches the Seamoth or Prawn Suit from the Cyclops you are in |
| `Vehicles.ShareSonar` | `true` | When another player pings with the Seamoth's sonar near you, you hear it and see the wave, too. Aboard a ship or a base you only hear it |
| `Vehicles.RocketWaitsForEveryone` | `true` | When you start the Neptune while another player isn't in its cockpit, it says so first, because they would be left behind. Press again within ten seconds to start it anyway |
| `Vehicles.HangOnToSeamoth` | `true` | Under water in VR, close your empty hand on the Seamoth a friend drives, and it takes you along. Open your hand to let go |
| `Vehicles.GrabHandles` | `true` | Show three yellow handles on the outside of every Seamoth and Prawn Suit. They mark where a friend can hang on |
| `Vehicles.RideOnPrawnSuit` | `true` | Under water in VR, close your empty hand on a shoulder or the back of a friend's Prawn Suit, and it carries you. Your other hand can use a tool. Open your hand to let go |
| `Vehicles.WaterSkiing` | `true` | Shoot the grappling hook of the Prawn Suit into the Cyclops, and it tows you on a rope. Left stick forward makes the rope shorter, back makes it longer. Let go of the trigger to end it. Off, the hook pulls you against the ship as in the game |
| `Vehicles.SeamothHandles` | `true` | In VR, close your grip at one of the Seamoth's two handles to steer with that hand. Move it to the side to turn, tip it for the nose, push, pull, raise or lower it to drive. The sticks keep working |
| `Vehicles.SeamothGrips` | `true` | Show rubber grips on the yoke of every Seamoth, with a trigger and a lamp each. In VR the triggers move with yours. The right lamp shows whether the lights are on, the left one the chosen module and whether it is ready |
| `Vehicles.CockpitButtons` | `true` | In VR, show small buttons beside the controls of the Seamoth and the Prawn Suit: lights, modules, torpedoes, storage and getting out. Press them with a fingertip, or look at one, point the laser at it and pull a trigger |
| `Vehicles.LightsOnlyByButton` | `false` | In VR, the right trigger no longer switches the Seamoth's lights, only the button in its cockpit does |
| `Vehicles.SteelFist` | `true` | When the arms of two Prawn Suits meet, both of you hear it clang and feel it. While you play together, the suit's claw and drill don't damage vehicles or the Cyclops |
| `Vehicles.ReaperRescue` | `true` | When a Reaper Leviathan grabs a Seamoth or Prawn Suit, both of you see a countdown and what helps, and the driver's marker turns red. Electricity, gas or any torpedo makes it let go in both games |
| `Vehicles.ParkOnHull` | `true` | Park a Seamoth or Prawn Suit in one of four places on the outside of the Cyclops: get out next to a glowing outline, and clamps hold it. Get in to let it go. Out there it isn't protected as in the bay: the depth can crush it, and creatures can attack it |
| `Vehicles.LeaveTogether` | `true` | The Neptune takes off when everyone in the cockpit agrees. Pressing the launch button asks the others, who have twenty seconds to press it as well, or to give a thumbs up in VR. Both of you need this on: whoever has it off is never asked, and starts the rocket for everyone in the cockpit with a single press |

## Tools

| Setting | Default | Meaning |
|---|---|---|
| `Tools.ThrowByHand` | `true` | VR: hold the trigger, swing your arm and let go to throw flares, floaters, gravity traps and live fish. They fly the way your arm moved. A plain press still just drops them |
| `Tools.WheelMiddleEmptiesHand` | `false` | VR: letting go of the tool wheel in the middle puts your tool away. Off, you keep the tool you had. B always puts it away |
| `Tools.ExtinguisherPushesFromHand` | `true` | VR: under water, a fire extinguisher pushes you away from where you point it. Off, away from where you look, as in the game |
| `Tools.ToolSounds` | `true` | You hear the tools in your friend's hand: the repair tool, scanner, builder, fire extinguisher, flare and cannons |
| `Tools.ToolBeams` | `true` | You see the beams of your friend's habitat builder and propulsion cannon, and the flash when they fire a cannon or the stasis rifle |
| `Tools.ShareTrail` | `true` | You both see the glowing discs of a Pathfinder trail. Your friend's are in their colour |
| `Tools.DoctorScanner` | `true` | Scan your friend with the scanner for a check-up: health, air, food, water, and an opinion |
| `Tools.NoFriendlyFire` | `true` | Knives don't hurt friends: yours doesn't hurt them, and theirs doesn't hurt you |
| `Tools.ToolsOnBelt` | `true` | VR: your first four quick slots are on your body: right hip, left hip, right shoulder, left shoulder. Close your empty right hand there to take that tool, and close it there again to put it back |
| `Tools.ReachForBelt` | `0.16` | VR: how near your hand has to be to a tool on your belt, in metres. Smaller if you take tools by accident |
| `Tools.BeltHeight` | `0` | VR: moves the tools at your hips up or down, in metres |
| `Tools.TorchInOtherHand` | `true` | VR: with the flashlight in your right hand, close your left hand on it to take it over, or close either hand at your left shoulder to wear it as a lamp. Close your empty right hand on it to take it back. The left trigger switches it |
| `Tools.SwingToCut` | `true` | VR: a real swing of the knife or heat blade through something cuts it, once per swing. The trigger still works |
| `Tools.BladesClash` | `true` | When your knife meets your friend's, there are sparks and a clang, and in VR you both feel it |
| `Tools.WeldTogether` | `true` | Two repair tools on the same thing are faster than two alone, with brighter sparks and a shared pulse in your hands |
| `Tools.ShoveFriends` | `true` | The repulsion cannon gives a friend a harmless shove in the water, if you both have this on. Never inside, and at most once every three seconds |
| `Tools.FoamFight` | `true` | Spray a friend with the fire extinguisher and they get foam at the edge of their view, never over the middle. It slides off, or you wave it off with a hand. Never while someone is in danger |

## World

| Setting | Default | Meaning |
|---|---|---|
| `World.ShareYourAir` | `true` | Under water, hold on to a friend whose tank is less than half full, or hold an empty hand to their face: you both breathe from your tank. You always keep about 10 seconds |
| `World.StrokeTheCuddlefish` | `true` | In VR: lay an empty hand on a cuddlefish to stroke it. It makes a happy sound and a little move, and your friends see it too |
| `World.SettingsInOptionsMenu` | `true` | Show a HundoBuddy page with all these settings in the game's options menu, so you can change them with the headset on |
| `World.RideReefbacks` | `true` | Stand or lie still on the back of a reefback for a moment, and it takes you along. In VR you can also hold on to it with an empty hand |
| `World.CallTheCuddlefish` | `true` | Hold an empty hand to your mouth for a moment to call your cuddlefish. It comes to you, or to the bow window when you are in the Cyclops |
| `World.CallTheCuddlefishKey` | `K` | The key that does the same on the keyboard, such as K or J |
| `World.FeedTheCuddlefish` | `true` | Hold a small live fish out to a cuddlefish. It comes to your hand and eats it |
| `World.HighFiveTheCuddlefish` | `true` | In VR: clap an empty hand against a cuddlefish and it gives you a high five with its fin. Your friends see it too |

## Hands

| Setting | Default | Meaning |
|---|---|---|
| `Hands.ShareMyHands` | `true` | Send your VR hand and finger movements to other HundoBuddy players, and let them see you use your PDA and tools |
| `Hands.ShowOtherHands` | `true` | Show other players' VR hand movements, PDA and tool sparks |
| `Hands.ShowOtherFingers` | `true` | Also curl their fingers the way they do |
| `Hands.SendRate` | `30` | Hand updates sent per second (5 to 60) |
| `Hands.OffsetUp` / `Hands.OffsetForward` | `0` | Nudge other players' hands if they look too low or too close (metres) |

## Together

| Setting | Default | Meaning |
|---|---|---|
| `Together.Vibration` | `true` | Feel high fives, fist bumps, markers and warnings in your controllers |
| `Together.LookHereMarkers` | `true` | Place and see "look here" markers |
| `Together.WarnWhenFriendInTrouble` | `true` | Say so when a friend is running out of air or badly hurt |
| `Together.ShowFriendDepth` | `true` | Show how deep friends are on their markers |
| `Together.ThingsInYourHand` | `true` | VR: pull anything off the PDA to take it in your hand. Point at it, hold the trigger, move off the PDA and let go. B puts it back in your bag. To drop something into the water, use the button that the PDA shows for it |
| `Together.EatWithYourHands` | `true` | VR: hold food, a drink or a first aid kit in your hand to your mouth to use it. For a live fish, or something you could plant, also pull the trigger |
| `Together.HandThingsOver` | `true` | VR: close your grip on a tool, a bottle or anything else in a friend's hand to take it. Turn it off and nobody can take things out of your hand |
| `Together.ThrowAndCatch` | `true` | VR: close your grip on what is in your hand, swing and let go to throw it. Close a hand near something that flies to catch it. Turn it off and nothing leaves your hand that way |
| `Together.FirstAidForFriends` | `true` | VR: hold a first aid kit in your hand against a hurt friend's body for a moment to heal them. The kit is only used up when it helped |
| `Together.Cheers` | `true` | VR: when you and a friend each hold a drink, knock them together for a toast. Aboard your Cyclops it goes into the ship's log, once an evening |
| `Together.DinnerTogether` | `true` | Eat or drink within a minute of a friend, close together aboard a Cyclops, and you both get hungry and thirsty 20 percent slower for 15 minutes |
| `Together.PullMeOut` | `true` | When you run out of air and a friend could reach you, you pass out instead of dying. They get a minute to bring you air. You can give up at any time by holding a button. Works at most once a minute, and both of you need it on |
| `Together.FriendsCanPullMe` | `true` | A friend who holds on to you in the water pulls you along with their hand. Push your left stick to swim free. When you have passed out, they always can |
| `Together.HeadsetOff` | `true` | When somebody takes the VR headset off, a cup and "be right back" show over their head, and the others hear when they are in danger |
| `Together.LowBattery` | `true` | Tells you and your friend once when the battery of your headset or a controller is below 15 percent, if SteamVR knows it |
| `Together.ShowMyPda` | `true` | What you look at in your PDA is on a card at the PDA in your avatar's hand, and you see what a friend looks at: an item, a blueprint and what it needs, a databank entry. Messages, beacons and photos are never shown |
| `Together.ScanNews` | `true` | One line when a friend has scanned something new, such as "scanned Seamoth Fragment: 2 of 3" |
| `Together.TableGames` | `true` | Noughts and crosses, four in a row, and rock, paper, scissors on a bar table, desk or counter aboard, with a friend or against the computer. In VR, lay an open hand on the table for a second. You can take your pieces from the tray by hand. On a monitor, look at the table top and click |
| `Together.RockPaperScissors` | `true` | In VR: face a friend and shake your fists three times together, then show rock, paper or scissors. Scissors is the index finger stretched out of the fist. Three rounds win |

## Creatures

| Setting | Default | Meaning |
|---|---|---|
| `Creatures.ShareKills` | `true` | Make creatures you kill die or cook for everyone |

## Prayer

| Setting | Default | Meaning |
|---|---|---|
| `Prayer.RemindMe` | `AskMe` | Yes: tells you when it is time to pray, by your PC's clock and the times in your city. AskMe: asks you once, at a quiet moment in a base, a Cyclops or a lifepod, whether you want that and where you are. No: never asks and never tells. Set it back to AskMe to choose another city. See [Prayer times](../GUIDE.md#prayer-times) |
| `Prayer.WayOfCalculating` | `Automatic` | Whose times count for Fajr and Isha, and with a few of them for Maghrib. Automatic: what is usual in your country, or the Muslim World League where there is nothing for your country. The others are the 23 ways that [AlAdhan](https://aladhan.com/calculation-methods) knows, such as MuslimWorldLeague, NorthAmerica, Makkah, Egypt, Karachi and Turkey |
| `Prayer.Asr` | `Standard` | When Asr begins. Standard: as the Shafi'i, Maliki and Hanbali schools have it. Hanafi: later |

## Messages

| Setting | Default | Meaning |
|---|---|---|
| `Messages.ShowInGame` | `true` | Show a short note in the game when versions don't match |

## Sky

| Setting | Default | Meaning |
|---|---|---|
| `Sky.BetterMoon` | `true` | In VR, make the moons look far away: smaller, and with a soft glow at night. Off: as the game draws them |
| `Sky.MoonSize` | `18` | How wide the big moon is, in degrees. The game's own is 41. A fist at arm's length is about 10 |
| `Sky.SmallMoonSize` | `5` | How wide the small white moon is, in degrees. The game's own is 11.5 |
| `Sky.MoonGlow` | `0.6` | How bright the glow around the moons is. 0: none |

## Games

| Setting | Default | Meaning |
|---|---|---|
| `Games.Surroundings` | `DarkHall` | What you see around you while you play table tennis or pool: a calm dark hall, your Cyclops (without what stands in the way of the game), or a games room at the sea floor. Only for you |
| `Games.NoHunger` | `true` | While you play table tennis or pool, you get neither hungry nor thirsty |
| `Games.SittingAtTables` | `false` | You sit while you play table tennis or pool. The buttons "I'm sitting" and "I'm standing" at the tables change it |
| `Games.EyesStandingCm` | `155` | How high your eyes are over the floor at both tables while you stand, in centimetres, from 110 to 195. More makes the tables lower. The buttons "Table lower" and "Table higher" change it |
| `Games.EyesSittingCm` | `135` | The same while you sit |
| `Games.BatAndCueHand` | `TheOneThatTakesIt` | Which hand has the bat or the cue: TheOneThatTakesIt, Left or Right. Changing hands at a table sets this for the next time |

## TableTennis

| Setting | Default | Meaning |
|---|---|---|
| `TableTennis.Table` | `true` | A table tennis table in the middle room of the Cyclops. Take a bat to play |
| `TableTennis.Help` | `ALittle` | Off is called "Real" in the options: nothing helps you, and the edge of the bat is a real edge. It goes well with the serve rule Strict. ALittle: saves what the headset gets wrong. ALot: saves most near misses. Your friend sees what you chose. Counts from the next game on |
| `TableTennis.BestOf` | `Three` | How many games a match has at most |
| `TableTennis.ServeRules` | `Normal` | How exact a serve has to be. Easy: the first bad serve of each point is played again, and a ball that you only drop may be served, too |
| `TableTennis.ChangeEnds` | `true` | Change ends after each game, as in a real match |
| `TableTennis.RedSide` | `AllRound` | The rubber on the red side of your bat. Spinny is fast and grips more. Slow is calmer: it counts your swing at 70 %, unless the help is off. LongPimples and Anti send spin back turned round, and sound duller. Counts from the next game on |
| `TableTennis.BlackSide` | `AllRound` | The rubber on the black side of your bat, with the same choice |
| `TableTennis.BallColour` | `White` | The colour of the ball |
| `TableTennis.StepWithStick` | `true` | Small steps with the stick of your free hand, for small rooms |
| `TableTennis.Vibration` | `1` | How strongly the bat vibrates |

## Pool

| Setting | Default | Meaning |
|---|---|---|
| `Pool.Table` | `true` | A pool table in the Cyclops. Take a cue from the games wall to play |
| `Pool.Line` | `CueLine` | Off: nothing. CueLine: a line from the cue to the first ball. Path: also where the balls go. Your friend sees on the board what you use |
| `Pool.TipDot` | `true` | Shows beside the cue ball where the tip meets it |
| `Pool.HandMagnet` | `Calm` | Calm: the bridge stands where your hand is. Strong: the cue and the bridge come to you from far, as in 0.9.0. Off: only the trigger puts the cue on your hand |
| `Pool.Steady` | `Off` | Half: a shaking hand moves the line only half as much. Lock: holds the line while you pull the trigger of the cue hand |
| `Pool.ShowMyLine` | `true` | Your friend may see your line |
| `Pool.JumpShots` | `true` | A cue that is lifted high can make the ball jump. Off: such a cue doesn't strike |
| `Pool.SecondTouch` | `true` | A cue that goes on hits the cue ball again when another ball right in front has stopped it, as on a real table. Each of you has their own |
| `Pool.DoubleHits` | `false` | Touching the ball twice is a foul, as on a real table. Counts from the next game on, for both of you when you begin it |
| `Pool.Calls` | `true` | A ball only counts if it was meant. Straight pots need no word. Counts from the next game on, for both of you when you begin it |
| `Pool.Length` | `Normal` | How long a match is: Short, Normal or Long. Counts from the next game on, for both of you when you begin it |
| `Pool.Cloth` | `Normal` | How far a ball rolls. Snooker has a fast cloth unless you choose Slow. Counts from the next game on, for both of you when you begin it |
| `Pool.OneHand` | `false` | One controller: its trigger lays the cue on a rest |
| `Pool.ChalkMatters` | `false` | The tip slips more easily with every shot, until you touch the chalk on the table with it |
| `Pool.Vibration` | `1` | How strongly the cue vibrates |

## Voice

| Setting | Default | Meaning |
|---|---|---|
| `Voice.VoiceChat` | `Off` | Talk with your friends in the game. OpenMic: they hear you whenever you speak. PushToTalk: only while you hold a hand to your ear, or V on the keyboard. All of you have to turn it on. A small lamp is red while your microphone is open and green while you are heard |
| `Voice.VoiceVolume` | `1` | How loud your friends' voices are |
| `Voice.VoiceDistance` | `35` | How many metres a voice carries. Under water and through a hull it is less. Further away your friend comes over the radio |
| `Voice.Microphone` | `(empty)` | Which microphone to use: a part of its name, such as Headset. Empty means the one Windows uses |
| `Voice.PushToTalkKey` | `V` | The key you hold to talk with PushToTalk, such as V, B or CapsLock. In a headset a hand on your ear does the same |
