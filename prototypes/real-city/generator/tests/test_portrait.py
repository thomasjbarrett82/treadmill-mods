"""The fronts of real buildings: that each description fits its wall, and that what is made of it is closed and turned the right way."""
import json
from pathlib import Path
import re

import numpy as np
import pytest
import shapely

from city import known, layout, mesh, portrait, materials
from test_fronts import KIT, dressed, ground, house  # ground is a fixture

SIGNS = {text: (0.1, 0.1, 0.3, 0.15, 5.0, kind) for text, _, kind in materials.SIGNS}
# The widths of the real walls along Broadway, and round the corner.
WIDTHS = {"1079887": 21.9, "1079135": 8.7, "1079892": 6.7, "1007227": 20.2, "1007228": 7.5, "1007229": 7.1, "1007230": 13.8, "1079922": 13.2, "1007231": 7.9, "1007242": 7.9, "1007233": 7.5, "1007234": 11.2,
          "1007235": 10.6, "1007236": 8.3, "1007237": 15.3, "1007238": 15.7, "1007560": 23.1, "1007561": 14.8, "1007050": 16.1, "1007049": 8.0, "1007048": 16.0, "1007047": 9.4, "1007254": 5.5, "1007253": 9.6, "1007252": 14.9, "1079928": 6.2,
          "1087558": 8.1, "1007251": 37.8, "1083498": 30.4, "1007250": 8.3, "1007249": 7.6, "1007248": 15.2, "1007583": 13.1, "1007582": 8.0, "1007581": 11.0, "1007580": 11.6}
ROUND = {"1079892": 30.5, "1007227": 31.4, "1007238": 60.5, "1007560": 30.6, "1007047": 60.8, "1007254": 30.8, "1007248": 30.3, "1007583": 43.7}
HEIGHTS = {"1007050": 22.7, "1007049": 16.8, "1007048": 25.7, "1007228": 14.3, "1007231": 14.0, "1007227": 22.9, "1079928": 16.8, "1007237": 49.6, "1007047": 50.9, "1007253": 50.5, "1007238": 43.7, "1007560": 44.6, "1007561": 45.5}
CASES = [(n, w, True) for n, w in WIDTHS.items()] + [(n, w, False) for n, w in ROUND.items()] + [("1007583", 2.9, False)]


def make(number, width, main, ground):
    from city.fronts import Scene
    building = house(width, HEIGHTS.get(number, 26.0), number + "-1")
    wall, = [w for w in building.walls if w.street]
    scene = Scene()
    portrait.dress(scene, building, wall, ground, known.FRONTS[number], SIGNS, main)
    return scene, building


def test_every_described_building_is_tested():
    assert WIDTHS.keys() == known.FRONTS.keys()


@pytest.mark.parametrize("number, width, main", CASES)
def test_a_real_front_fits_its_wall(ground, number, width, main):
    scene, building = make(number, width, main, ground)
    top = building.ground + building.height
    for part, places in scene.parts.items():
        for x, y, z, yaw, wide, deep, tall, look in places:
            assert -0.01 <= y <= width + 0.01 and 3.2 < x < 4.2 and 4.4 < z < top + 1, part
            assert min(wide, deep, tall) > 0, part
    for name in scene.meshes:
        if name.startswith("sign") or not scene.meshes[name].arrays()[0].size:
            continue
        places, normals, uv = scene.meshes[name].arrays()
        assert np.isfinite(places).all() and np.isfinite(normals).all() and np.isfinite(uv).all(), name
        assert places[:, 1].min() > -0.3 and places[:, 1].max() < width + 0.3, name
        assert places[:, 2].max() < top + 3, name
    for part, places in scene.parts.items():
        if part.startswith("sash_"):
            sizes = [(1.2 * p[4], 2.4 * p[6]) for p in places]
            assert min(w for w, _ in sizes) > 0.35 and min(h for _, h in sizes) > 0.9 and max(w for w, _ in sizes) < 6, part


@pytest.mark.parametrize("number, width, main", CASES)
def test_walls_and_openings_cover_the_front(ground, number, width, main):
    """Seen from the street, there is a wall, window or shop everywhere above the sidewalk."""
    scene, building = make(number, width, main, ground)
    shapes = []
    for name, made in scene.meshes.items():
        corners, normals, _ = made.arrays()
        for c, n in zip(corners.reshape(-1, 3, 3), normals.reshape(-1, 3, 3)):
            if n[:, 0].mean() < -0.9 and not name.startswith("sign"):
                shapes.append(shapely.Polygon(c[:, 1:]))
    for part, places in scene.parts.items():
        size = (1.2, 0, 2.4) if part.startswith("sash_") else (2 * 0.97, 0, 4.4) if part in ("shop_window", "shop_door", "entry", "shutter") else (0.48, 0, 4.4) if part == "shop_column" else (0.48, 0, 3.5) if part == "column_round" else None
        for x, y, z, _, wide, _, tall, _ in places if size else []:
            shapes.append(shapely.box(y - wide * size[0] / 2, z, y + wide * size[0] / 2, z + tall * size[2]))
    bare = shapely.box(0.02, 7, width - 0.02, building.ground + building.height).difference(shapely.union_all([s for s in shapes if s.is_valid]).buffer(0.03))
    assert bare.area < 0.02


@pytest.mark.parametrize("head", ["flat", "low", "soft", "round"])
def test_openings_keep_their_size(head):
    line = portrait.opening(1, 2.4, 3, 6, head)
    assert line[0] == pytest.approx((2.4, 3)) and line[-1] == pytest.approx((1, 3))
    assert line.min(axis=0) == pytest.approx((1, 3)) and line.max(axis=0) == pytest.approx((2.4, 6))
    area = shapely.Polygon(line)
    assert area.is_valid and area.exterior.is_ccw


def test_windows_are_spread_between_the_piers():
    groups = portrait.spread(20, (2, 3), 1.0, 0.5)
    assert groups[0][0][0] == pytest.approx(1) and groups[-1][-1][1] == pytest.approx(19)
    assert groups[1][0][0] - groups[0][-1][1] == pytest.approx(1)
    assert {round(b - a, 6) for group in groups for a, b in group} == {round((20 - 3 - 1.5) / 5, 6)}


def test_triangles_face_the_way_of_their_light(ground):
    for number in ("1007227", "1007252", "1079922"):
        scene, _ = make(number, WIDTHS[number], True, ground)
        for name, made in scene.meshes.items():
            corners, normals, _ = made.arrays()
            c = corners.reshape(-1, 3, 3)
            flat = np.cross(c[:, 1] - c[:, 0], c[:, 2] - c[:, 0])
            assert (np.einsum("ij,ij->i", flat, normals.reshape(-1, 3, 3).sum(axis=1)) >= -1e-9).all(), name


def test_a_described_front_uses_only_parts_and_names_that_exist(ground):
    made = set(re.findall(r'"([a-z_]+)"', "".join(f.read_text("utf8") for f in KIT.glob("*.py"))))
    for number, width, main in CASES:
        scene, _ = make(number, width, main, ground)
        assert scene.parts.keys() <= made, number
        for name in scene.meshes:
            assert re.fullmatch(r"(brick|stone|paint|flat)-[0-9a-f]{6}|sign_light|sign_dark|granite|shop_wall|screen|back", name), name


def test_every_photo_is_credited():
    credits = json.loads((Path(known.__file__).parents[1] / "photos.json").read_text("utf8"))
    sources = (Path(known.__file__).parents[2] / "SOURCES.md").read_text("utf8")
    assert credits.keys() >= set(known.photos())
    for photo in known.photos():
        assert credits[photo]["licence"].startswith("CC BY") and " by " in credits[photo]["title"] and credits[photo]["url"].startswith("https://commons.wikimedia.org/")
        assert photo.removesuffix(".jpg") in sources


def test_every_front_says_what_it_is_made_from():
    for front in known.FRONTS.values():
        assert front.photos or front.report, front.name


def test_wrong_heights_are_corrected():
    new, other = layout.Building("1007583-1", shapely.box(0, 0, 9, 9), 10.3), layout.Building("5-1", shapely.box(0, 0, 9, 9), 10.3)
    known.correct([new, other])
    assert new.height == 26.5 and other.height == 10.3


def test_real_names_are_not_given_to_invented_shops():
    from city.fronts import Scene, random
    places = [(0, 0, 1, 1, 4.0, kind) for _, _, kind in materials.SIGNS]
    scene, rng = Scene(), random.Random(3)
    assert all(places[scene.name_shop((n, 0), "clothes", places, rng)][5] != "real" for n in range(80))
