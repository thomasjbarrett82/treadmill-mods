# Real city (prototype)

Walk or run along Broadway in SoHo, New York, at the belt's pace, with your eyes at 2 m. The streets, buildings and heights are real, from
the city's open data. [CITY_PLAN.md](CITY_PLAN.md) has the plan and its status, [SOURCES.md](SOURCES.md) the data and its terms.

```
open data --> generator (Python) --> web/city --> page (three.js) <-- server.cs <-- bridge <-- treadmill
```

## Run it

1. Start the bridge: `bridge\start.ps1 --sim` pretends to be a treadmill; without `--sim` it connects to the real one.
2. In another window: `prototypes\real-city\start.ps1`. The first time it downloads the data (about 10 MB) and makes the city, which takes about a minute.

Needs the .NET 10 SDK or later, [uv](https://docs.astral.sh/uv/), which brings its own Python packages, and an internet connection (three.js comes from a CDN).
To make the city again after changing the generator: `start.ps1 -Rebuild`, or `build.ps1`. `build.ps1 -Refresh` also downloads the data again.

## What it does not do

- It only reads the bridge: no incline, no recording. `server.cs` never sends the bridge anything.
- Stopping it stops neither the bridge nor the belt.

## How it is made

| File | What it does |
|---|---|
| `generator/city/area.py` | The area, the route, and the change from degrees to local metres |
| `generator/city/fetch.py` | Downloads the data once into `cache` |
| `generator/city/terrain.py` | The ground as a grid of triangles, through the heights measured in the streets |
| `generator/city/layout.py` | Clean footprints, joined with tax lots; which walls face a street |
| `generator/city/route.py` | The walks on both sidewalks and in the middle of the street |
| `generator/city/mesh.py`, `gltf.py` | Triangles, and the file they go in |
| `web/` | The page. `city.js` loads and lights the city, `app.js` walks through it |

- Local metres: x is east, y north, z up. Only `gltf.py` and the page use glTF's axes, where y is up and north is -z.
- For pictures, the page takes `?walk=west&at=300&yaw=40&tilt=5&back&clean`. `walk` is `west`, `street` or `east`; `back` walks south.
- Tests, without a browser or the data: `uv run --project generator pytest generator`, and `node --test "tests/*.test.js"`.
