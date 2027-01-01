# Red Dead Redemption 2's road map

`roads.txt` is where the roads and trails of the five states are, for the course builder: points without links, as the game does not tell
scripts those. `src/RedDeadRun2/Core/RoadBook.cs` has the format.

It was saved on 2026-12-31 and 2027-01-01 with the mod's own "Save the map for the course builder", in Red Dead Redemption 2 1.0.1491.50 without any mod that
changes the roads. It is two saves merged by the points' numbers, which the game keeps the
same: the first missed roads apart from the others, and the second some 512 m blocks around Hanging Dog Ranch. Guarma is not in it. To renew it after a game update, save the map again in such a game and
copy `roads.txt` from `Documents\Rockstar Games\Red Dead Redemption 2\RedDeadRun2` over this one.

**This data comes from Rockstar Games' Red Dead Redemption 2, and this repository's MIT licence does not apply to it.** It has only
positions and widths, and none of the game's files. This project has nothing to do with Rockstar Games.
