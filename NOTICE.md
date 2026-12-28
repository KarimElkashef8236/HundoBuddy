# Notices

HundoBuddy is licensed under GPL-3.0-or-later. See `LICENSE`.

## Relationship to BuddySystem / NitroxVrCompat

HundoBuddy solves the same problem as [BuddySystem](https://github.com/TheGeeks0424/BuddySystem)
(NitroxVrCompat), and contains none of its code or assets. In particular, it does not include
BuddySystem's custom diver avatar or animations.

This is not a clean-room implementation. The author reviewed a decompiled copy of BuddySystem
during a security audit, and that informed which problems to look at. The fixes themselves were
worked out from the public source of Nitrox and SubmersedVR and from the game's own code.
Credit goes to BuddySystem's authors for proving this combination could work.

## Taken from SubmersedVR

The finger bone names and the straight and closed finger angles in `src/RemoteFingers.cs` come from
SubmersedVR's `VRHands.cs`, so that other players see your fingers the way you do. See its license below.

## Pictures and letters in the models

The models in `art/` are made for HundoBuddy. Some of them use free material:

- Wood and chalk from [Poly Haven](https://polyhaven.com) (`white_maple_veneer` and `rosewood_veneer1` by Jenelle van
  Heerden) and [ambientCG](https://ambientcg.com) (`Wood051`, `Wood094`, `Plaster003`, and
  for the pool tables `Wood026`, `Leather026`, `Metal009`, `Metal048B`). All of it is
  [CC0](https://creativecommons.org/publicdomain/zero/1.0/).
- Rubber around the wrists of the gloves from ambientCG (`Rubber004`), CC0 as well.
- Words in three typefaces, all under the [SIL Open Font License 1.1](https://openfontlicense.org). Only shapes and pictures
  of the letters are in the models, not the fonts themselves.
  - [Barlow Condensed](https://github.com/jpt/barlow), Copyright 2017 The Barlow Project Authors
  - [Jost](https://github.com/indestructible-type/Jost), Copyright 2020 The Jost Project Authors
  - Rajdhani, Copyright 2014 Indian Type Foundry

## Sounds

The levers, switches, knobs, clamps, the bell, the terminals of the lockers and a few sounds of the pool table are cut from
recordings that their makers gave away under [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/).
`art/kit/sounds.py` says which part is from where.

- Nicholas A. Judy (TDC), from [Designer's Choice](https://archive.org/details/Designers-Choice-Collection-Mechanical) at the Internet Archive
- Joseph Sardin, from [BigSoundBank](https://bigsoundbank.com)

## Prayer times

If you ask for them, they come from three free services on the internet. Nothing of theirs is in HundoBuddy.

- Times of prayer: [AlAdhan](https://aladhan.com/prayer-times-api) by the Islamic Network
- The city of your internet address: [GeoJS](https://www.geojs.io), which uses GeoLite data created by
  [MaxMind](https://www.maxmind.com)
- Cities by name: [Open-Meteo](https://open-meteo.com/en/docs/geocoding-api), with data from
  [GeoNames](https://www.geonames.org), both under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)

## Third-party files in the release zip

`Subnautica_Data/Managed/Valve.Newtonsoft.Json.dll` is an unmodified copy from Valve's
[SteamVR Unity Plugin](https://github.com/ValveSoftware/steamvr_unity_plugin) (BSD 3-Clause,
Copyright (c) Valve Corporation). It is a build of SaladLab's
[Json.Net.Unity3D](https://github.com/SaladLab/Json.Net.Unity3D) (MIT, Copyright (c) 2016 SaladLab), which is
based on [Json.NET](https://github.com/JamesNK/Newtonsoft.Json) (MIT, Copyright (c) 2007 James Newton-King).

SHA-256: `5c0d896b41de72178ace5e3fce9f7b74977b3504be3727fa3b495166eccd3eba`

## Projects this works with

- [Nitrox](https://github.com/SubnauticaNitrox/Nitrox) (GPL-3.0)
- [SubmersedVR](https://github.com/Okabintaro/SubmersedVR) (MIT)
- [BepInEx](https://github.com/BepInEx/BepInEx) (LGPL-2.1)
- [HarmonyX](https://github.com/BepInEx/HarmonyX) (MIT)

Subnautica is a trademark of Unknown Worlds Entertainment. HundoBuddy isn't affiliated with or
endorsed by Unknown Worlds, Nitrox, SubmersedVR, or BuddySystem. No game files are included.

YouTube is a trademark of Google LLC, Spotify a trademark of Spotify AB. HundoBuddy isn't affiliated with or endorsed by
either of them. YouTube's player comes from YouTube itself, on your PC and only after your OK. Nothing of either is included.

## License texts

### SubmersedVR

```text
MIT License

Copyright (c) 2023 Okabintaro, ihatetn931

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### SteamVR Unity Plugin (`Valve.Newtonsoft.Json.dll`)

```text
Copyright (c) Valve Corporation
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met

1. Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
this list of conditions and the following disclaimer in the documentation andor
other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its contributors
may be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS AS IS AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

### Json.Net.Unity3D (`Valve.Newtonsoft.Json.dll`)

```text
The MIT License (MIT)

Copyright (c) 2016 SaladLab

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### Json.NET (`Valve.Newtonsoft.Json.dll`)

```text
The MIT License (MIT)

Copyright (c) 2007 James Newton-King

Permission is hereby granted, free of charge, to any person obtaining a copy of
this software and associated documentation files (the "Software"), to deal in
the Software without restriction, including without limitation the rights to
use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of
the Software, and to permit persons to whom the Software is furnished to do so,
subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS
FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER
IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN
CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```
