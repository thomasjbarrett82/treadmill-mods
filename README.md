# Treadmill mods

Walk or run on an iFit treadmill to move your character in a game.

```
treadmill --Bluetooth--> bridge --local connection--> mod in the game
```

One **bridge** reads the treadmill. Each game has its own **mod**, which connects to the bridge and moves the character.

| Folder | What it is |
|---|---|
| [`bridge/`](bridge/README.md) | The bridge, in C#. Also the `ifit` command-line tool |
| [`protocol/`](protocol/README.md) | The messages between the bridge and the mods |
| [`mods/gta5/`](mods/gta5/README.md) | **GTRunV**, for GTA V Enhanced |
| [`mods/gta4/`](mods/gta4/README.md) | **GTRunIV**, for GTA IV: The Complete Edition |
| [`mods/skyrim/`](mods/skyrim/README.md) | **SkyRun**, for Skyrim Special Edition, in C++ |
| [`mods/cyberpunk/`](mods/cyberpunk/README.md) | **CyberRun**, for Cyberpunk 2077, in C++ and Lua |
| [`mods/witcher3/`](mods/witcher3/README.md) | **WitcherRun**, for The Witcher 3 (remastered), in C++ and Lua |
| [`mods/rdr2/`](mods/rdr2/README.md) | **Red Dead Run 2**, for Red Dead Redemption 2's story mode, in C# |

An experiment: [`prototypes/real-places/`](prototypes/real-places/README.md) walks through the real Paris and New York in the browser. [`prototypes/real-city/`](prototypes/real-city/README.md) does so at eye level, in a city made from open data.

The design and the status are in [PLAN.md](PLAN.md).

## Begin

1. Choose your game's mod in the table above and open its README.
2. Follow **Setup** there: download a zip from the [releases](https://github.com/thomasjbarrett82/treadmill-mods/releases) and run its `Install.cmd`. That
   also installs the [bridge](bridge/README.md) and finds your treadmill. You do not need this source code or any developer tools.
3. Follow **Play** to walk, and **Walk a course** to follow one.
4. Follow **Make your own courses** to click one together on a map, in your browser. Every mod has a course builder.

## Safety

- The bridge never starts, stops or changes the speed of the belt. Unless you turn on
  incline control, it only reads, and connects without the activation code. **Use the treadmill's own controls, and wear the safety key.**
- Stopping the bridge stops the avatar, **not the belt**.
- If readings stop for 2 seconds, all input is released.

## A mod for another game

Put it in `mods/<game>`, in whatever language that game's mods use. It only needs to speak the
[protocol](protocol/README.md). Mods share the bridge, not code: movement, cameras and menus differ too much between games.

## Licence

[MIT](LICENSE), except for what comes from others:

- The iFit code in `bridge` is a port of [ianchi/ifit](https://github.com/ianchi/ifit), also MIT: see [its licence](bridge/LICENSE-ifit.txt).
- The courses in `mods/gta5/courses` are from [GTBikeV](https://github.com/gtbikev/courses), under CC0.
- The road map in `mods/gta5/map` is data from Rockstar Games' Grand Theft Auto V: see [its note](mods/gta5/map/README.md).
- The road map in `mods/rdr2/map` is data from Rockstar Games' Red Dead Redemption 2: see [its note](mods/rdr2/map/README.md).
- The Witcher 3 mod is built with the headers of [TW3SE](https://github.com/MaximdeWinter/TW3SE), whose licence does not allow commercial use. They are not in this
  repository.
