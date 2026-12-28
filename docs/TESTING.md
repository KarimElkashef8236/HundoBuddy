# Testing checklist

Work through these in order. `BepInEx/LogOutput.log` has the details if one fails.

1. **Log:** lines starting `Hooked`, ending at `(371/371)`. Without SubmersedVR there are 234.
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
14. **High five:** slap your friend's hand. Both of you feel it. Holding hands still or moving them slowly does nothing.
15. **Marker:** with an empty right hand, hold X, point and let go. Your friend sees the marker in the same place.
16. **Chat:** open the PDA and press Chat. Send a ready-made line and a typed one. Both show in the corner, on both sides.
17. **Riding:** your friend gets into a Seamoth and drives off. They stay in it on your screen, every time.
18. **Creatures:** kill a fish near your friend. It is dead for them too.
19. **Doors:** open and close a bulkhead door. It moves for your friend too.
20. **Leaning:** lean sideways without the stick. Your friend sees your body follow.
21. **Steering:** sit at a Cyclops's helm, close your grip on the wheel and turn it. The ship turns, and your friend sees
    your hands on the wheel.
22. **Cruise control:** push the stick forward, click it, and get up. The ship keeps going, and your friend hears the engine.
23. **Riding:** stand aboard while your friend steers. The sea outside passes smoothly.
24. **Fire and damage:** when something hits the ship, both of you see the same health, leaks and fires.
25. **Sleep:** at night, both lie down in a bed. The picture fades, and it is day.
26. **Sea map:** stand at the map next to the helm and touch a creature. Your friend sees the mark in the sea.
27. **By hand:** in VR, pull a fire extinguisher off the wall, climb a ladder and pull out a power cell. Your friend sees
    the bracket and the slot empty.
28. **Machines:** turn an empty wall locker into a burner and put in a plant. The label is the same in both games.
29. **Pictures:** hang a picture in a frame aboard. It hangs in your friend's game within a few seconds.
30. **Ship's log:** open the Photo Manager in the PDA and press Ship's log. You both read the same.
31. **Seaglide:** in VR, the right trigger drives it where you point it. A short press of A is the light, holding A the map. Your
    friend is on the map.
32. **Seamoth:** turn and dive in VR. The horizon stays level. Your friend launches from the moving ship without a bump.
33. **Prawn Suit:** move both hands. Each arm follows its own hand, and your friend sees it.
34. **Throwing:** hold the trigger, swing and let go of a flare. It lands in the same place for both of you.
35. **Shared air:** under water, hold an empty hand to your friend's face when they are nearly out. Your air evens out.
36. **Crates:** open a supply crate, swim far away and come back. It is still open for both of you.
37. **Table tennis:** in the Cyclops's middle room, close your hand on a bat at the folded table. It unfolds, and your
    friend takes the other bat. Play a rally: both of you see the same ball and hear the same score.
38. **At the table:** have someone turn and dive the ship meanwhile, or wait for something to bite it. You stand still,
    and the match pauses while the ship is in trouble.
39. **Pool:** close your hand on a cue at the games wall, and let your friend take the other one. Choose 8-ball on the
    panel, press "With my friend" and "Start". Break: both of you see the balls lie in the same places, and the board
    says the same. Press "Cue: playing" on the panel: you hold the short jump cue, and your friend sees it. Then
    one of you presses "Leave" and stays at the table. They still see the balls and the other cue.
40. **Surroundings:** press "Room: dark hall" below the panel three times. The dark hall, the Cyclops and the games room
    follow each other, and your friend sees nothing of it.
41. **Speed lever:** left of the helm, push it to Slow. The ship keeps that speed, and your friend can move it too.
42. **Changing seats:** take hold of the wheel while your friend steers. They let go, you sit down, the ship sails on.
43. **On the hull:** get out of a Seamoth beside a glowing outline on the Cyclops. Clamps hold it, and it rides along.
44. **Holding on:** under water in VR, close an empty hand on the Seamoth your friend drives. It takes you along.
45. **Belt:** in VR, reach to your right hip with an empty hand. The tool from quick slot 1 is in it.
46. **Handing over:** in VR, pull something off the PDA and hold it out. Your friend takes it, and it is in their bag.
47. **Pull me out:** pass out near your friend. They swim to you and hold on, or you hold the button to give up.
48. **Voices:** both turn on voices in the options. Your friend sounds near when they are near, and dull under water.
49. **Moon:** at night, look up in VR. It is a small disc far away, not something in front of your face.
50. **Settings:** the options menu has a HundoBuddy page, and a switch there works at once.
51. **Single-player:** launching through Steam shows `nothing is patched` and plays normally.
52. **Terminals:** on the lower deck, touch a thing on the screen across from the lockers and take it out of the alcove. It
    is in your hand, and one less is in the locker in both games. Let go of it in the alcove, and it is back.
53. **Crafting:** aboard, craft something whose parts only lie in the lockers. The recipe says "from lockers", and the parts
    are gone from there in both games.
54. **Spotify:** start a song in Spotify and press "Music on this PC (Spotify)" on the radio. Only you hear it, and it gets
    quieter as you walk away from the helm.
55. **YouTube:** press "YouTube" on the radio, then a song, and "OK" on both PCs. You both see and hear the same second, on the
    screen left of the pilot.
