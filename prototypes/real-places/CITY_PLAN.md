# Plan: a real city at eye level

Handoff plan, written 2027-01-01. **Nothing in it is built yet.** It follows on from the prototype in this folder
(see [README.md](README.md)), which works but uses Google's 3D tiles.

## Goal

Walk or run through a real city at the belt's pace, with the camera at **2 m**, in a city generated from open data.
First target: about 500 m of Broadway in SoHo, New York.

## Decided by the user

- A 2 m camera. Google's 3D tiles are not good enough for that.
- Plausible façades are fine: real layout, building sizes and positions, but the shopfronts need not be the real ones.
- Open data only, as Google forbids extraction.
- Our own generator, without a Houdini licence.

## Proposed, not yet confirmed by the user

- New York before Paris; SoHo first, as its repeating cast-iron façades suit a kit of parts.
- Generator and browser preview first, Unreal only if the façades convince.
- Our own kit instead of Epic's City Sample: that is a very large download, and its content packs are marked for use in Unreal only.
- Blender scripts to make the kit. Blender would have to be installed: ask first.

## Rules

- **Nothing may come from Google Maps, Street View or the 3D tiles**, by hand, by script or by AI. The
  [terms](https://cloud.google.com/maps-platform/terms) (No Scraping) and the
  [Map Tiles policy](https://developers.google.com/maps/documentation/tile/policies) name 3D building models, terrain models and
  indexing trees from Street View as examples of what is forbidden.
- The prototype measures ground heights in Google's tiles to place its camera. It stores none, but that may count as extraction too.
  Do not reuse that (`sampleGround` in `web/app.js`); take heights from open data.
- Record the source, licence and download date of every dataset and asset in a `SOURCES.md`. Assets in this repo must be our own or CC0.
  Downloaded data and generated tiles are git-ignored.
- Mapillary and Panoramax photos are CC BY-SA. Models made from them may have to be as well, so use them only to look at, if at all.
- The app reads the bridge. If it ever sends anything, only what `protocol/README.md` allows; the safety rules in `AGENTS.md` apply.

## Shape

```
open data --> generator --> tiles (glTF + placements) --> browser preview, later Unreal <-- bridge
                 ^
           kit of parts (Blender scripts, CC0 materials)
```

| Part | What it does |
|---|---|
| Fetch | Downloads the data for one bounding box once, and keeps it in a git-ignored cache |
| Layout | Projects to local metres (x east, y north, z up), cleans footprints, joins them with PLUTO, finds which walls face a street |
| Façades | Rules from height, age and use to a style, then floors and bays. Seeded by the building's ID, so it always looks the same |
| Kit | Windows, doors, cornices, shopfronts, fire escapes, lamps, hydrants, trees: modular, with levels of detail |
| Export | Simple walls and ground as meshes; kit parts as placements (part, position, rotation, scale), **not** merged, so that an engine can instance them |
| Viewer | Walks a route at 2 m at the speed from the bridge |

Keep the generator independent of any engine and testable without one. Its language is open: C# fits this repo, Python has the better
geometry libraries and is what Blender uses.

## Data

| Need | Source | Known | To check |
|---|---|---|---|
| Buildings | [NYC building footprints](https://github.com/CityOfNewYork/nyc-geo-metadata/blob/master/Metadata/Metadata_BuildingFootprints.md) | Outline, height, ground level; 95% within 2 ft; `MPLUTO_BBL` joins to PLUTO | [Terms of use](https://www.nyc.gov/html/data/terms.html), units |
| Age, use, floors | [PLUTO](https://s-media.nyc.gov/agencies/dcp/assets/files/pdf/data-tools/bytes/PLUTODD.pdf) | One record per tax lot, so lots with several buildings are ambiguous | Exact field names, terms |
| Roads, sidewalks, curbs | NYC planimetric data, or [TUM's New York model](https://www.asg.ed.tum.de/gis/projekte/new-york-city-3d/) | TUM's has LoD2 buildings and street space in CityGML, but streets lie at height 0 | Terms, which is easier |
| Trees | NYC street tree census | Not looked at yet | Everything |
| Terrain | NYC or USGS elevation data | Not looked at yet | Everything |
| Route, crossings | OpenStreetMap | ODbL: credit it, and share derived databases alike | Whether mixing it into tiles makes them a derived database |
| Materials | [Poly Haven](https://polyhaven.com), ambientCG | CC0 | |

Paris, later: [its tree inventory](https://www.data.gouv.fr/datasets/les-arbres-paris/) is ODbL. Building data was not researched (start with IGN's).

## Milestones

**0. Check the sources.** Fill in "To check" above for what milestone 1 needs, and write `SOURCES.md`.
*Done when* every source's licence allows this use.

**1. Grey boxes.** Fetch, layout, ground, curbs and plain buildings for the SoHo stretch, walked at 2 m in the browser with the
simulated bridge. Reuse `server.cs`, `web/path.js` and the HUD; remove the tiles and ground sampling. Cesium is no longer
needed: three.js is the likely replacement.
*Done when* street width, building heights and corners look right, and tests cover projection, footprint cleaning and street-facing walls.

**2. One convincing block. This decides whether to go on.** One cast-iron style, its kit and the ground-floor shopfronts, on both sides of one
block, with sidewalk, lamps and trees.
*Done when* the user has walked it and says it holds up at 2 m. If not, stop or rethink before doing more.

**3. The whole stretch.** More styles by age and use, corner buildings, setbacks, odd lots, blank side walls, parked cars if models with a
suitable licence turn up.
*Done when* 500 m has no obviously broken building and runs at 60 fps on the user's PC.

**4. Unreal.** Import tiles and placements as instanced meshes, lighting, a 2 m camera, and the bridge's TCP connection read directly. Ask before installing it.
*Done when* the same walk runs there and looks clearly better than the browser.

**5. Treadmill features.** Slopes to incline control, and recording with real coordinates: `begin_session` takes `origin_lat` and
`origin_long`, and `move` takes metres from there. Then longer routes, with tiles loaded on the way.
*Done when* a recorded walk lies on the right street in a map program. Incline is first tried in practice mode.

## Risks

- **Close-up quality** is most of the work. Ground floors and sidewalks matter most, as they fill the view at 2 m. Milestone 2 tests it early.
- **Messy geometry:** courtyards, slivers, party walls, towers with setbacks that the footprint's single height hides.
- **Empty streets:** no traffic or pedestrians at first.
- **Disk space:** see below.

## The user's PC (2027-01-01)

RTX 5060 Ti with 16 GB, 32 GB RAM, 100 GB free on C:. Unreal and Blender were not in their usual folders.

## Worth knowing

- A [free generator](https://forums.unrealengine.com/t/free-city-generator-real-city-districts-in-unreal-engine-5-8-2-houdini-22-epic-city-sample/2838564)
  does this for City Sample, but needs Houdini Indie or commercial, and its licence forbids redistribution. Do not copy from it.
- Epic [rebuilt City Sample with Unreal's own PCG tools](https://www.unrealengine.com/learning/city-sample-gets-a-major-update-with-pcg-and-unreal-mcp-workflows)
  for 5.8, without Houdini. That is from a search summary: the page itself could not be read.
- The prototype ran only in headless Edge with a simulated treadmill: how smooth it is on the user's screen is unknown.

## Begin here

1. Ask the user to confirm the "Proposed" list.
2. Do milestone 0, then 1. Neither needs Blender or Unreal.
