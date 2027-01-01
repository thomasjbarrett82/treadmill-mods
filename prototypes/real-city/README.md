# Real city (prototype)

Walk or run along Broadway in SoHo, New York, at the belt's pace, with your eyes at 2 m. The streets, buildings and heights are real, from
the city's open data. [CITY_PLAN.md](CITY_PLAN.md) has the plan and its status, [SOURCES.md](SOURCES.md) the data and its terms.

```
open data --> generator (Python) --> web/city --> page (three.js) <-- server.cs <-- bridge <-- treadmill
```

## Run it

1. Start the bridge: `bridge\start.ps1 --sim` pretends to be a treadmill; without `--sim` it connects to the real one.
2. In another window: `prototypes\real-city\start.ps1`. The first time it downloads about 130 MB of data and materials and makes the city, which takes a few minutes.
3. Press "Go to the finished block". Between Broome and Spring Street the buildings have fronts from the kit of parts; further away they are simple.

Needs the .NET 10 SDK or later, [uv](https://docs.astral.sh/uv/), which brings its own Python packages, [Blender](https://www.blender.org/download/) 5 to make the
kit, and an internet connection (three.js comes from a CDN). Made for a good graphics card.

To make the city again after changing the generator: `start.ps1 -Rebuild`, or `build.ps1`. `start.ps1` also does so by itself if a
script of the generator or the kit is newer than what it made. `build.ps1 -Kit` makes the kit again in any case, and `-Refresh` downloads the
city's data again.

## What it does not do

- It only reads the bridge: no incline, no recording. `server.cs` never sends the bridge anything.
- Stopping it stops neither the bridge nor the belt.
- The fronts, shops and most street furniture are invented. Only the layout, heights, trees and hydrants are real, and hydrants that
  the data has in the middle of the sidewalk were moved to the curb. There are no cars or people.

## How it is made

| File | What it does |
|---|---|
| `generator/city/area.py` | The area, the route, and the change from degrees to local metres |
| `generator/city/fetch.py` | Downloads the data once into `cache` |
| `generator/city/terrain.py` | The ground as a grid of triangles, through the heights measured in the streets |
| `generator/city/layout.py` | Clean footprints, joined with tax lots; which walls face a street |
| `generator/city/route.py` | The walks on both sidewalks and in the middle of the street |
| `generator/city/mesh.py`, `gltf.py` | Triangles, and the file they go in |
| `generator/city/fronts.py` | The rules for fronts: style, floors, bays, shops |
| `generator/city/furniture.py` | Road paint, trees, hydrants, lamps and the like |
| `generator/city/materials.py` | Downloads and makes the textures |
| `kit/` | Blender scripts for the parts. `make.py` runs them, and also works out the light in the shops |
| `web/` | The page. `city.js` places the parts, `looks.js` has the materials, sky and glass, `draw.js` the shadow in corners, `app.js` the walk |

- `web/city/city.glb` has the ground and plain walls, `kit.glb` the parts, and `city.json` says where each part goes: x, y, z, its turn in radians anticlockwise from
  east, its scale along the wall, into it and up, and the number of its colours in `looks` (-1 for none).
- A building's front is drawn by chance, seeded by its ID, so it is the same every time.
- Local metres: x is east, y north, z up. Only `gltf.py` and the page use glTF's axes, where y is up and north is -z.
- For pictures, the page takes `?walk=west&at=300&yaw=40&tilt=5&back&clean`. `walk` is `west`, `street` or `east`; `back` walks south.
- Tests, without a browser or the data: `uv run --project generator pytest generator`, and `node --test "tests/*.test.js"`.
