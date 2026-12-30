# Course builder

The part of the course builders that does not depend on the game: a small web server for this computer only, and a page to click a course together on
a map. Each mod builds its own `course-builder.exe` from it, and its README says how to use it.

`web/` is the page, which only draws and edits. There are two servers for it, because each mod's builder uses the mod's own code to find the way:

| | C++, in this folder | C#, in `dotnet/` |
|---|---|---|
| Mods | SkyRun, CyberRun, WitcherRun | GTRunV, GTRunIV, Red Dead Run 2 |
| Finds the game, starts the server, opens the browser | `Main.cpp` | `Program.cs` |
| What the page asks for | `Api` | `Api.cs` |
| The way, its length and its climb | `Planner` | `Planner.cs`, `Streets.cs` |
| The user's course files | `Library` | `Library.cs` |
| Pictures | `Png`; each mod draws its own | `Picture.cs` |
| For the mod's project | `CourseBuilder.cmake` | `CourseBuilder.props` |

**Keep the two in step:** they answer the same requests in the same way. `install.ps1` is for every mod's `deploy.ps1`.

The tests in `tests/` and `dotnet/tests/` are compiled into the tests of each mod. After a change, run `build.ps1 -Test` of the three C++ mods, or
`dotnet test tests\CourseBuilder.Tests` in the three C# ones.

## Another game

In C++, its mod needs the same `Core` as CyberRun (`WalkMap`, `Guide`, `Course`, `Settings`), or something that looks like it, and in `src/CourseBuilder`:

1. `Mod.h`, which includes them and says `namespace Mod = YourMod;`, what `Usual` is, how many of the game's units make a metre (`Scale`), and how fast the character
   moves (`GameMps`). The builder works in metres. Skyrim's `Mod.h` shows how to adapt a mod that differs.
2. `Game.cpp`, which defines `TheProgram` and `OpenGame` from `Game.h`, with a `World` that reads and draws the game's map.

Its tests must define `CourseBuilder::TwoRoads` (see `tests/Page.h`).

In C#, its mod needs `RoadSearch`, `RoadRoute` and `CourseLibrary` as in GTRunIV, and in `src/CourseBuilder` a project that imports `CourseBuilder.props`, and `Game.cs` with
`TheGame.Open` and a `Game`.
