"""Makes the city: uv run build.py [--refresh]"""
import argparse
import json
from pathlib import Path
import time

import numpy as np
import shapely

from city import area, fetch, gltf, layout, mesh, route, terrain

HERE = Path(__file__).resolve().parent.parent
CREDIT = ("Contains data from NYC Open Data (Office of Technology and Innovation, City Planning, Parks, Environmental Protection), changed: "
          "projected to metres, cleaned and simplified. Façades and street furniture are invented.")


def main():
    options = argparse.ArgumentParser()
    options.add_argument("--refresh", action="store_true", help="download the data again")
    options.add_argument("--cache", type=Path, default=HERE / "cache")
    options.add_argument("--out", type=Path, default=HERE / "web" / "city")
    options = options.parse_args()
    began = time.perf_counter()
    sources = fetch.fetch(options.cache, options.refresh)
    load = lambda name: layout.load(options.cache, name)

    region = area.region()
    street = layout.read_street(load("roads"), region)
    ground = terrain.Terrain(region.bounds, *layout.read_heights(load("heights")))
    buildings = [b for b in layout.read_buildings(load("buildings"), load("lots")) if region.covers(b.outline)]
    layout.find_walls(buildings, street)
    print(f"{len(buildings)} buildings, {sum(any(w.street for w in b.walls) for b in buildings)} of them on a street")

    meshes = {name: mesh.Mesh() for name in ("road", "sidewalk", "curb", "wall", "roof")}
    mesh.lay(meshes["road"], street, ground)
    mesh.lay(meshes["sidewalk"], region.difference(street), ground, mesh.CURB)
    mesh.curbs(meshes["curb"], street, region, ground)
    for building in buildings:
        building.ground = float(ground.at(shapely.get_coordinates(building.outline.exterior)).min())
        mesh.box_building(meshes["wall"], meshes["roof"], building, building.ground - 1, building.ground + building.height)

    options.out.mkdir(parents=True, exist_ok=True)
    gltf.write(options.out / "city.glb", meshes, {"credit": CREDIT, "sources": sources})
    walks = {}
    for name, points in route.walks(area.BROADWAY, street, buildings).items():
        on_road = shapely.contains_xy(street, points)
        walks[name] = np.column_stack([points, ground.at(points) + np.where(on_road, 0, mesh.CURB)]).round(3).tolist()
    about = {"name": "New York: Broadway, Canal Street to Prince Street", "origin": area.ORIGIN, "walks": walks, "credit": CREDIT, "sources": sources}
    fetch.write(options.out / "city.json", json.dumps(about))
    print(f"{sum(len(m) for m in meshes.values())} triangles, {(options.out / 'city.glb').stat().st_size / 1e6:.1f} MB, {time.perf_counter() - began:.0f} s")


if __name__ == "__main__":
    main()
