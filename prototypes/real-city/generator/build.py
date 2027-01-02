"""Makes the city: uv run build.py [--refresh]. The kit of parts comes from Blender: see build.ps1."""
import argparse
import json
from pathlib import Path
import time

import numpy as np
import shapely

from city import area, fetch, fronts, furniture, gltf, known, layout, materials, mesh, portrait, route, terrain

HERE = Path(__file__).resolve().parent.parent
CREDIT = ("Contains data from NYC Open Data (Office of Technology and Innovation, City Planning, Parks, Environmental Protection), changed: "
          "projected to metres, cleaned and simplified. The fronts between Broome and Spring Street were modelled after photos from Wikimedia Commons, listed here with their "
          "authors and licences, or from the city's landmark report; the shops are of different years. Other fronts, the insides of shops and most street furniture are invented.")
CURBSTONE = 0.18


def main():
    options = argparse.ArgumentParser()
    options.add_argument("--refresh", action="store_true", help="download the data again")
    options.add_argument("--cache", type=Path, default=HERE / "cache")
    options.add_argument("--out", type=Path, default=HERE / "web" / "city")
    options = options.parse_args()
    began = time.perf_counter()
    options.out.mkdir(parents=True, exist_ok=True)
    sources = fetch.fetch(options.cache, options.refresh)
    textures, signs, more = materials.make(options.cache, options.out / "textures")
    names = {sign[0]: place for sign, place in zip(materials.SIGNS, signs)}
    credited = json.loads((HERE / "generator" / "photos.json").read_text("utf8"))
    sources |= more | {photo: credited[photo] for photo in known.photos()} | {"report": known.REPORT}
    load = lambda name: layout.load(options.cache, name)

    region = area.region()
    street = layout.read_street(load("roads"), region)
    ground = terrain.Terrain(region.bounds, *layout.read_heights(load("heights")))
    buildings = [b for b in layout.read_buildings(load("buildings"), load("lots")) if region.covers(b.outline)]
    known.correct(buildings)
    for building in buildings:
        building.ground = float(ground.at(shapely.get_coordinates(building.outline.exterior)).min())
    layout.find_walls(buildings, street)
    walks = route.walks(area.BROADWAY, street, buildings)

    scene = fronts.Scene()
    block = area.detailed()
    dressed = {b.id: layout.front_walls(b, walks["street"]) for b in buildings if block.intersects(b.outline)}
    opened = []  # buildings that can be looked into
    for building in buildings:
        walls = [(w, main, corners) for w, main, corners in dressed.get(building.id, []) if block.intersects(shapely.LineString([w.a, w.b]))]
        for wall, main, corners in walls:
            if real := known.of(building):
                portrait.dress(scene, building, wall, ground, real, names, main, corners)
            else:
                fronts.dress(scene, building, wall, ground, signs, main, corners)
        if walls:
            mesh.core(scene.mesh("core"), building.outline, building.ground + 4, building.ground + building.height - 0.3)
            opened.append(building.outline)
        special = [w for w, _, _ in walls]
        for wall in building.walls:
            if wall.street and wall.length > 1.5 and not any(wall is w for w in special):
                fronts.dress_far(scene, building, wall, building.ground - 0.5)
                special.append(wall)
        mesh.box_building(scene.mesh("wall"), scene.mesh("roof"), building, building.ground - 1, building.ground + building.height, special)

    along = np.subtract(walks["street"][-1], walks["street"][0])
    grain = float(np.arctan2(along[1], along[0]))  # slabs lie along Broadway
    raised = region.difference(street)
    paved = raised.difference(shapely.union_all(opened).buffer(-0.3))  # shops have their own floors, from just behind the glass
    stone = street.buffer(CURBSTONE).intersection(raised)
    mesh.lay(scene.mesh("road"), street, ground, turn=grain)
    mesh.lay(scene.mesh("sidewalk"), paved.difference(stone), ground, mesh.CURB, grain)
    mesh.lay(scene.mesh("curb"), stone, ground, mesh.CURB, grain)
    mesh.curbs(scene.mesh("curb"), street, region, ground)
    found = furniture.paint(scene, walks, street, ground)
    furniture.furnish(scene, walks, street, buildings, ground, load("trees"), load("hydrants"), found, shapely.LineString(walks["street"]).buffer(150))

    gltf.write(options.out / "city.glb", scene.meshes, {"credit": CREDIT, "sources": sources})
    paths = {}
    for name in ("west", "street", "east"):
        points = walks[name]
        paths[name] = np.column_stack([points, ground.at(points) + np.where(shapely.contains_xy(street, points), 0, mesh.CURB)]).round(3).tolist()
    about = {"name": "New York: Broadway, Canal Street to Prince Street", "origin": area.ORIGIN, "walks": paths, "block": area.BLOCK, "textures": textures, "looks": scene.looks,
             "parts": scene.parts, "colours": {"far": fronts.FAR, "brick": fronts.BRICKS}, "credit": CREDIT, "sources": sources}
    fetch.write(options.out / "city.json", json.dumps(about))
    print(f"{len(buildings)} buildings, {len(dressed)} of them with a front from the kit; {sum(len(p) for p in scene.parts.values())} parts; "
          f"{sum(len(m) for m in scene.meshes.values())} triangles besides; {time.perf_counter() - began:.0f} s")


if __name__ == "__main__":
    main()
