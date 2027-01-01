"""The fronts and the street furniture, on made-up buildings. The street is west of them, as in test_city.py."""
from pathlib import Path
import re

import numpy as np
import pytest
import shapely
from shapely.geometry import LineString, box

from city import area, fronts, furniture, layout, mesh, terrain

KIT = Path(__file__).resolve().parents[2] / "kit"
SIGNS = [(n * 0.05, 0.1, n * 0.05 + 0.04, 0.15, 4.0 + n % 7, ("", "", "clothes", "gallery", "shelves")[n % 5]) for n in range(20)]
STREET = box(-10, -60, 0, 160)


@pytest.fixture(scope="module")
def ground():
    places = np.array([(x, y) for x in range(-40, 81, 40) for y in range(-80, 201, 40)], float)
    return terrain.Terrain((-40, -60, 80, 160), places, 5 + 0.02 * places[:, 1])


def house(width=15.0, height=22.0, name="7", **facts):
    found = layout.Building(name, shapely.geometry.polygon.orient(box(4, 0, 30, width)), height, **facts)
    found.ground = 5.0
    layout.find_walls([found], STREET)
    return found


def dressed(building, ground, **more):
    scene = fronts.Scene()
    wall, = [w for w in building.walls if w.street]
    fronts.dress(scene, building, wall, ground, SIGNS, **more)
    return scene, wall


# --- Floors ---

def test_recorded_floors_are_used_only_if_they_fit_the_height():
    assert fronts.count_floors(house(height=22, floors=5)) == 5
    assert fronts.count_floors(house(height=10.3, floors=6)) == 2  # 529 Broadway: the height is of an older building
    assert fronts.count_floors(house(height=17, floors=None)) == 4
    assert fronts.count_floors(house(height=3, floors=None)) == 1


@pytest.mark.parametrize("height, floors", [(8, 2), (14, 4), (22, 5), (35, 8), (50, 12), (10, 5), (5, 1)])
def test_levels_fill_the_front_without_gaps(height, floors):
    plan = fronts.levels(5, 5 + height, floors)
    edge = plan.shop_top
    assert edge > 5
    for z0, z1 in plan.floors:
        assert z0 == pytest.approx(edge + fronts.BAND)
        assert z1 - z0 >= 2.3
        edge = z1
    assert (edge if plan.floors else edge + fronts.BAND) == pytest.approx(plan.crown)
    assert plan.top == 5 + height


@pytest.mark.parametrize("width", [3.0, 5.5, 7.1, 15.3, 37.8, 60.5])
def test_bays_fill_the_width(width):
    count, bay = fronts.split(width)
    assert count * bay + 2 * fronts.PIER == pytest.approx(width)
    assert 1.6 < bay < 3.2


# --- Fronts ---

@pytest.mark.parametrize("width", [3.2, 5.5, 7.1, 15.3, 37.8])
@pytest.mark.parametrize("name, height, year", [("1", 22, 1860), ("2", 22, 1860), ("3", 50, 1903), ("4", 9, 1930), ("5", 14, None)])
def test_a_front_stays_within_its_wall_and_every_bay_has_a_shop(ground, width, name, height, year):
    building = house(width, height, name, year=year)
    scene, wall = dressed(building, ground)
    count, bay = fronts.split(width)
    shops = [p for part in ("shop_window", "shop_door", "entry", "shutter") for p in scene.parts.get(part, [])]
    # Looking at it from the west, left is north.
    assert sorted(width - p[1] for p in shops) == pytest.approx([fronts.PIER + (i + 0.5) * bay for i in range(count)], abs=0.01)
    for part, places in scene.parts.items():
        for x, y, z, yaw, wide, deep, tall, look in places:
            assert -0.01 <= y <= width + 0.01, part
            assert 3.8 < x < 4.2, part
            assert 4.5 < z < building.ground + height + 1, part
            assert min(wide, deep, tall) > 0, part
            assert yaw == pytest.approx(-np.pi / 2, abs=1e-3), part
            assert 0 <= look < len(scene.looks), part
    crown = scene.parts["crown"]
    assert crown[0][2] + fronts.CROWN * crown[0][6] == pytest.approx(building.ground + height + 0.55, abs=0.01)


def test_shops_stand_on_the_sloping_sidewalk(ground):
    scene, _ = dressed(house(37.8, 26), ground)
    for part in ("shop_window", "shop_door", "entry", "shutter"):
        for x, y, z, *_ in scene.parts.get(part, []):
            assert 0 < z - (float(ground.at([(x, y)])[0]) + mesh.CURB) < 0.12


def test_a_building_always_gets_the_same_front(ground):
    first, second = (dressed(house(name="42"), ground)[0] for _ in range(2))
    assert first.parts == second.parts and first.looks == second.looks
    assert dressed(house(name="43"), ground)[0].parts != first.parts


def test_every_shop_has_one_door_and_a_wide_building_has_several_shops(ground):
    seen = set()
    for name in map(str, range(12)):
        scene, _ = dressed(house(37.8, 26, name), ground)
        doors = len(scene.parts.get("shop_door", []))
        seen.add(doors)
        assert len(scene.parts["entry"]) == 1
        assert doors <= 4
    assert max(seen) >= 3


def test_cornices_cover_the_wall_and_go_round_a_corner(ground):
    plain, _ = dressed(house(), ground)
    corner, _ = dressed(house(), ground, corners=(0, 0.5))
    for scene in (plain, corner):
        for part in ("crown", "belt"):
            row = [p for p in scene.parts[part] if p[2] == scene.parts[part][0][2]]
            assert sum(p[4] for p in row) * fronts.BAY == pytest.approx(15, abs=0.01)
    assert not any(name.endswith(("_left", "_right")) for name in plain.parts)
    assert not any(name.endswith("_left") for name in corner.parts)
    (x, y, z, _, wide, deep, tall, _), = corner.parts["crown_right"]
    assert (x, y) == pytest.approx((4, 0)) and z == corner.parts["crown"][0][2]
    assert wide == pytest.approx(0.5 * deep, abs=1e-3) and deep == tall == corner.parts["crown"][0][5]


def corners_of(scene, mesh):
    """The corners of a mesh as (metres from the left, height, out from the wall), and their picture coordinates."""
    places, _, uv = scene.mesh(mesh).arrays()
    return np.column_stack([-places[:, 1], places[:, 2], 4 - places[:, 0]]), uv


SOME = [dict(width=w, height=h, name=str(n), year=y) for n in range(8) for w, h, y in ((7.1, 18, 1860), (15, 22, 1870), (37.8, 30, 1890))]


@pytest.mark.parametrize("facts", SOME)
def test_signs_read_from_left_to_right_and_fit(ground, facts):
    scene, wall = dressed(house(**facts), ground)
    bay = fronts.split(wall.length)[1]
    for name, room in (("sign_light", 3 * bay), ("sign_dark", 3 * bay), ("glass_light", bay - 0.5), ("glass_dark", bay - 0.5)):
        spots, uv = corners_of(scene, name)
        for s, t in zip(spots.reshape(-1, 6, 3), uv.reshape(-1, 6, 2)):
            left, right, low, high = s[:, 0] == s[:, 0].min(), s[:, 0] == s[:, 0].max(), s[:, 1] == s[:, 1].min(), s[:, 1] == s[:, 1].max()
            assert t[left, 0].max() < t[right, 0].min() and t[low, 1].max() < t[high, 1].min()
            sign, = [q for q in SIGNS if q[0] == pytest.approx(t[:, 0].min())]
            wide, tall = np.ptp(s[:, 0]), np.ptp(s[:, 1])
            assert wide < room and wide / tall == pytest.approx(sign[4], rel=0.01)


@pytest.mark.parametrize("facts", SOME)
def test_awnings_are_level_and_high_enough(ground, facts):
    building = house(**facts)
    scene, wall = dressed(building, ground)
    for x, y, z, yaw, wide, deep, tall, look in scene.parts.get("awning", []):
        edge = z + fronts.AWNING * tall
        assert edge - (float(ground.at([(x - 1, y)])[0]) + mesh.CURB) > 2.3
        assert 1.3 * deep < 1.1
        beside = [p for p in scene.parts["awning"] if 0 < abs(p[1] - y) < 2.6 and p[2] != z]
        assert not beside or fronts.split(wall.length)[0] > 3  # another shop's


def test_the_awning_in_the_kit_hangs_as_low_as_the_rules_think():
    text = (KIT / "facade.py").read_text("utf8")
    low = float(re.search(r"out, low, high, steps = [\d.]+, ([\d.]+),", text)[1])
    assert low - 0.24 == pytest.approx(fronts.AWNING)


@pytest.mark.parametrize("facts", SOME)
def test_shops_are_closed_rooms_over_a_granite_plinth(ground, facts):
    scene, wall = dressed(house(**facts), ground)
    count, bay = fronts.split(wall.length)
    spots, _ = corners_of(scene, "granite")
    assert len(spots) == 6 * count and spots[:, 0].min() == pytest.approx(-wall.length + fronts.PIER) and spots[:, 0].max() == pytest.approx(-fronts.PIER)
    rooms = {name: {round(p[1], 2) for p in places} for name, places in scene.parts.items() if name.startswith("inside_")}
    walls = {round(-u, 2) for u in corners_of(scene, "shop_wall")[0][:, 0]}
    kind = {}  # by the middle of the bay, as y
    for name, places in rooms.items():
        kind |= {y: name.split("_")[1] for y in places}
    for y, one in kind.items():
        for side in (-1, 1):
            other = next((k for v, k in kind.items() if abs(v - y - side * bay) < 0.05), None)
            if other != one:
                assert any(abs(w - y - side * bay / 2) < 0.02 for w in walls)


def test_side_windows_near_a_corner_have_a_screen_and_no_room(ground):
    building = house(25)
    scene, _ = dressed(building, ground, main=False, corners=(1, 0))
    rooms = [p[1] for name, places in scene.parts.items() if name.startswith("inside_") for p in places]
    bay = fronts.split(25)[1]
    assert rooms and max(rooms) + bay / 2 < 25 - fronts.DEEP
    screens, _ = corners_of(scene, "screen")
    assert screens[:, 0].min() == pytest.approx(-25 + fronts.PIER) and screens[:, 0].max() == pytest.approx(-(max(rooms) + bay / 2))
    assert (screens[:, 2] == pytest.approx(-0.3))


def test_bricks_and_windows_cover_a_brick_front(ground):
    building = next(b for b in (house(7.1, 18, str(n), year=1860) for n in range(30)) if fronts.style_of(b, 7.1) == "brick")
    scene, _ = dressed(building, ground)
    name, = [m for m in scene.meshes if m.startswith("brick_")]
    spots, _ = corners_of(scene, name)
    triangles = spots.reshape(-1, 3, 3)[:, :, :2]
    covered = sum(shapely.Polygon(t).area for t in triangles)
    windows = sum(1.15 * 2.25 * p[6] for p in scene.parts["brick_window"])
    low, high = spots[:, 1].min(), spots[:, 1].max()
    assert covered + windows == pytest.approx(7.1 * (high - low), rel=0.001)
    assert shapely.union_all([shapely.Polygon(t) for t in triangles]).area == pytest.approx(covered, rel=0.001)


def test_fire_escapes_end_above_the_sidewalk(ground):
    scene, _ = dressed(next(b for b in (house(7.1, 18, str(n), year=1860) for n in range(30)) if fronts.style_of(b, 7.1) == "brick"), ground)
    levels = sorted(p[2] for name in ("fire_escape", "fire_landing") for p in scene.parts[name])
    assert len(scene.parts["fire_landing"]) == 1 and scene.parts["fire_landing"][0][2] == levels[0]
    assert levels[0] > 5 + 3.5


def test_neighbouring_shops_have_different_names_that_suit_them(ground):
    scene = fronts.Scene()
    for n in range(12):
        building = house(37.8, 26, str(n))
        fronts.dress(scene, building, next(w for w in building.walls if w.street), ground, SIGNS)
    numbers = [number for _, number in scene.shops]
    assert len(numbers) > 24
    assert all(len({*numbers[i:i + 8]}) == 8 for i in range(len(numbers) - 8) if i < 8)
    lone, rng = fronts.Scene(), fronts.random.Random(1)
    assert {SIGNS[lone.name_shop((0, 0), "gallery", SIGNS, rng)][5] for _ in range(12)} == {"", "gallery"}


def test_all_parts_exist_in_the_kit():
    made = set(re.findall(r'"([a-z_]+)"', "".join(f.read_text("utf8") for f in KIT.glob("*.py"))))
    sources = "".join((Path(fronts.__file__).parent / f).read_text("utf8") for f in ("fronts.py", "furniture.py"))
    used = set(re.findall(r'(?:place|put|run)\(\s*"([a-z_]+)"', sources)) | {"inside_" + k + e for k in ("clothes", "gallery", "shelves") for e in ("", "_door")} | {"inside_clothes_b"}
    used |= {"window_flat", "window_low", "window_round", "column_round", "column_flat", "blind_low", "blind_high", "fire_escape", "fire_landing",
             "shop_window", "shop_door", "entry", "shutter", "tree_a", "tree_b", "tree_c", "rack", "bin", "mailbox"}
    assert {"crown", "lamp", "pit"} <= used
    assert used <= made


# --- Which walls get one ---

def test_the_chief_front_is_the_one_along_the_walk():
    corner = layout.Building("1", shapely.geometry.polygon.orient(box(4, 4, 24, 20)), 20)
    layout.find_walls([corner], shapely.union_all([STREET, box(-10, -50, 60, 0)]))
    found = {main: (wall, corners) for wall, main, corners in layout.front_walls(corner, [(-5, -50), (-5, 100)])}
    assert found[True][0].a == pytest.approx((4, 20)) and found[True][1] == pytest.approx((0, 1))
    assert found[False][0].a == pytest.approx((4, 4)) and found[False][1] == pytest.approx((1, 0))


def test_walls_with_a_front_leave_a_hole_in_the_box():
    building = house()
    walls, roofs = mesh.Mesh(), mesh.Mesh()
    mesh.box_building(walls, roofs, building, 4, 27, [w for w in building.walls if w.street])
    places = walls.arrays()[0].reshape(-1, 3, 3).mean(axis=1)
    assert len(walls) == 6 and not (np.abs(places[:, 0] - 4) < 0.01).any()
    assert len(roofs) == 2


def test_the_core_is_a_closed_box_inside_the_building():
    made = mesh.Mesh()
    mesh.core(made, box(0, 0, 10, 20), 4, 20)
    corners = made.arrays()[0]
    assert corners.min(axis=0) == pytest.approx((0.5, 0.5, 4)) and corners.max(axis=0) == pytest.approx((9.5, 19.5, 20))
    sides = corners.reshape(-1, 3, 3)
    area = np.linalg.norm(np.cross(sides[:, 1] - sides[:, 0], sides[:, 2] - sides[:, 0]), axis=1).sum() / 2
    assert area == pytest.approx(2 * 9 * 19 + 2 * (9 + 19) * 16)
    empty = mesh.Mesh()
    mesh.core(empty, box(0, 0, 10, 20), 4, 3)
    mesh.core(empty, box(0, 0, 0.8, 20), 4, 20)
    assert len(empty) == 0


# --- The street ---

CROSS = shapely.union_all([STREET, box(-60, 40, 60, 52)])
WALKS = {"street": [(-5, -40), (-5, 140)], "west curb": [(-10, -40), (-10, 140)], "east curb": [(0, -40), (0, 140)]}


def test_side_streets_are_found():
    (first, last), = furniture.crossings(WALKS["street"], CROSS, [WALKS["west curb"], WALKS["east curb"]])
    assert first == pytest.approx(80, abs=1) and last == pytest.approx(92, abs=1)


def test_an_opening_on_one_side_is_not_a_crossing():
    assert furniture.crossings(WALKS["street"], shapely.union_all([STREET, box(0, 40, 60, 52)]), [WALKS["west curb"], WALKS["east curb"]]) == []


def test_paint_lies_on_the_road(ground):
    scene = fronts.Scene()
    furniture.paint(scene, WALKS, CROSS, ground)
    corners = scene.meshes["marking"].arrays()[0]
    assert len(corners)
    assert shapely.dwithin(CROSS, shapely.points(corners[:, :2]), 0.001).all()
    assert corners[:, 2] == pytest.approx(ground.at(corners[:, :2]) + 0.012)


def test_edge_lines_run_along_both_curbs_without_steps(ground):
    scene = fronts.Scene()
    bent = WALKS | {"west curb": [(-10, -40), (-10, 0), (-9, 0.1), (-9, 140)]}  # the curb steps one metre
    furniture.paint(scene, bent, STREET, ground)
    middles = scene.meshes["marking"].arrays()[0].reshape(-1, 3, 3).mean(axis=1)
    for side, curb in ((middles[:, 0] < -6, -10), (middles[:, 0] > -4, 0)):
        line = middles[side][np.argsort(middles[side][:, 1])]
        assert np.diff(line[:, 1]).max() < 20 and np.ptp(line[:, 1]) > 150
        slope = np.abs(np.diff(line[:, 0])) / np.maximum(np.diff(line[:, 1]), 0.5)
        assert slope.max() < 0.2
        assert np.abs(np.abs(line[:, 0] - curb) - 2.4).max() < 1.1


PATHS = WALKS | {"west": [(-12.2, -40), (-12.2, 140)], "east": [(2.5, -40), (2.5, 140)]}
HYDRANTS = [{"geometry": {"coordinates": list(area.to_degrees([at])[0])}} for at in ((2.4, 60), (0.5, 70))]


def test_furniture_keeps_off_the_road_the_walls_and_each_other(ground):
    def tree(x, y, **more):
        lon, lat = area.to_degrees([(x, y)])[0]
        return {"objectid": f"{x}{y}", "tpstructure": "Full", "tpcondition": "Good", "dbh": "8", "location": {"coordinates": [lon, lat]}, **more}
    trees = [tree(1, 10), tree(2.4, 100), tree(1, 10.5), tree(1, 20, tpcondition="Dead"), tree(1, 25, tpstructure="Retired"), tree(-5, 30), tree(10, 5)]
    scene = fronts.Scene()
    furniture.furnish(scene, PATHS, CROSS, [house(height=12), house(width=20, height=30, name="5")], ground, trees, HYDRANTS, [(80, 92)], box(-60, -60, 60, 160))
    planted = [p for name in ("tree_a", "tree_b", "tree_c") for p in scene.parts.get(name, [])]
    assert [(round(p[0]), round(p[1])) for p in planted] == [(1, 10)]
    assert [(round(p[0], 1), round(p[1])) for p in scene.parts["hydrant"]] == [(0.6, 60), (0.5, 70)]  # one was in the walker's way
    assert all(p[4:7] == [1, 1, 1] for p in scene.parts["hydrant"])
    assert all(p[2] in (17, 35) for p in scene.parts.get("tank", []))
    standing = [p for name in ("lamp", "signal", "bin", "rack", "mailbox", "pit", "hydrant") for p in scene.parts.get(name, [])]
    places = shapely.points([p[:2] for p in standing])
    assert len(standing) > 15 and len(scene.parts["signal"]) == 4
    assert not shapely.contains(CROSS, places).any()
    assert all(LineString(PATHS[name]).distance(p) >= 0.75 for name in ("west", "street", "east") for p in places)
    assert all(a.distance(b) > 0.7 for i, a in enumerate(places) for b in places[:i])
    for x, y, z, yaw, *_ in scene.parts["lamp"]:  # its arm is along -y of the part, and must hang over the road
        assert shapely.contains_xy(CROSS, x + 1.24 * np.sin(yaw), y - 1.24 * np.cos(yaw))
        assert z == pytest.approx(float(ground.at([(x, y)])[0]) + mesh.CURB, abs=0.001)
