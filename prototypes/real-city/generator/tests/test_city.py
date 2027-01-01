"""The generator on small made-up streets, without the downloaded data."""
import json
import struct

import numpy as np
import pytest
import shapely
from shapely.geometry import LineString, MultiPolygon, Polygon, box

from city import area, fetch, gltf, layout, mesh, route, terrain


def building(outline, height=15.0, name="1"):
    return layout.Building(name, shapely.geometry.polygon.orient(outline), height)


def footprint(outline, **facts):
    """An outline in local metres, as the city would send it."""
    degrees = shapely.transform(outline, area.to_degrees)
    return {"geometry": shapely.geometry.mapping(degrees), "properties": {"bin": "1", "doitt_id": "2", "mappluto_bbl": "100", **facts}}


# --- Projection ---

def test_origin_is_zero_and_axes_point_east_and_north():
    lon, lat = area.ORIGIN
    places = area.to_local([(lon, lat), (lon + 0.01, lat), (lon, lat + 0.01)])
    assert places[0] == pytest.approx([0, 0], abs=1e-6)
    # Lengths of a hundredth of a degree at 40.72 north on the WGS 84 ellipsoid.
    assert places[1] == pytest.approx([844.5, 0], abs=1)
    assert places[2] == pytest.approx([0, 1110.4], abs=1)


def test_projection_can_be_reversed():
    places = [(0, 0), (346, 549), (-200, 90)]
    assert area.to_local(area.to_degrees(places)) == pytest.approx(np.array(places), abs=1e-3)


# --- Footprints ---

def test_clean_keeps_a_good_outline():
    assert layout.clean(box(0, 0, 10, 20)).equals(box(0, 0, 10, 20))


def test_clean_repairs_and_simplifies():
    bow_tie = Polygon([(0, 0), (10, 10), (10, 0), (0, 10)])
    assert layout.clean(bow_tie).is_valid
    jagged = Polygon([(0, 0), (5, 0.1), (10, 0), (10, 20), (5, 20), (0, 20)])
    assert len(layout.clean(jagged).exterior.coords) == 5
    spike = box(0, 0, 10, 20).union(box(10, 10, 15, 10.05))
    assert layout.clean(spike).bounds == pytest.approx((0, 0, 10, 20), abs=0.01)


def test_clean_keeps_courtyards_but_not_small_holes():
    outline = Polygon(box(0, 0, 30, 30).exterior, [box(5, 5, 15, 15).exterior, box(20, 20, 21, 21).exterior])
    result = layout.clean(outline)
    assert len(result.interiors) == 1
    assert result.exterior.is_ccw and not result.interiors[0].is_ccw


def test_clean_drops_what_is_too_small():
    assert layout.clean(box(0, 0, 2, 2)) is None
    assert layout.clean(Polygon()) is None
    assert layout.clean(MultiPolygon([box(0, 0, 2, 2), box(5, 0, 15, 20)])).bounds == (5, 0, 15, 20)


def test_heights_are_turned_into_metres_and_lots_are_joined():
    lots = [{"bbl": "100.00000000", "numfloors": "5.0", "numbldgs": "1", "yearbuilt": "0", "bldgclass": "O5"}]
    known, = layout.read_buildings([footprint(box(0, 0, 10, 20), height_roof="100", construction_year="1872")], lots)
    assert known.height == pytest.approx(30.48, abs=0.001)
    assert (known.year, known.floors, known.kind) == (1872, 5, "O5")
    assert known.outline.area == pytest.approx(200, rel=1e-3)


@pytest.mark.parametrize("height", ["0", None, ""])
def test_unknown_heights_are_guessed(height):
    lots = [{"bbl": "100", "numfloors": "5", "numbldgs": "1"}]
    assert layout.read_buildings([footprint(box(0, 0, 10, 20), height_roof=height)], lots)[0].height == 5 * layout.STOREY
    assert layout.read_buildings([footprint(box(0, 0, 10, 20), height_roof=height)], [])[0].height == 2 * layout.STOREY


def test_floors_are_not_trusted_if_the_lot_has_several_buildings():
    lots = [{"bbl": "100", "numfloors": "12", "numbldgs": "2"}]
    assert layout.read_buildings([footprint(box(0, 0, 10, 20), height_roof="30")], lots)[0].floors is None


def test_overlapping_buildings_do_not_overlap_any_more():
    rows = [footprint(box(0, 0, 10, 20), height_roof="90"), footprint(box(8, 0, 20, 20), height_roof="30", bin="2")]
    first, second = layout.read_buildings(rows, [])
    assert first.outline.intersection(second.outline).area < 0.5
    assert first.outline.area == pytest.approx(200, rel=1e-3)


# --- Walls. The street runs north at x = -10..0, with a sidewalk of 4 m and then buildings ---

STREET = box(-10, -50, 0, 100)


def walls(*buildings):
    layout.find_walls(buildings, STREET)
    return [[(w.a, w.b) for w in b.walls if w.street] for b in buildings]


def test_only_the_front_faces_the_street():
    (front,), = [walls(building(box(4, 0, 24, 10)))[0]]
    # As seen from the street, which is west of it, left is north.
    assert front == (pytest.approx((4, 10)), pytest.approx((4, 0)))


def test_party_walls_are_left_out():
    rows = [building(box(4, 0, 24, 10)), building(box(4, 10, 24, 20)), building(box(4, 20.3, 24, 30))]
    walls(*rows)
    assert [len(b.walls) for b in rows] == [3, 2, 3]  # the middle one has only its front and back


def test_a_building_behind_another_has_no_street_wall():
    front, back = walls(building(box(4, 0, 8, 10)), building(box(8.5, 0, 24, 10)))
    assert len(front) == 1 and back == []


def test_a_building_far_behind_another_has_no_street_wall():
    yard = building(box(12, 0, 24, 10))
    assert len(walls(yard)[0]) == 1  # the same place without anything in front of it
    front, back = walls(building(box(4, 0, 7, 10)), yard)
    assert len(front) == 1 and back == []


def test_a_recess_behind_its_own_wing_is_not_on_the_street():
    hooked = building(box(4, 0, 24, 20).difference(box(6, 3, 12, 20)))  # a strip along the street with a yard behind it
    (front,), = [walls(hooked)[0]]
    assert front[0][0] == pytest.approx(4)


def test_a_street_out_of_reach_does_not_count():
    assert walls(building(box(13, 0, 30, 10)))[0] and not walls(building(box(15, 0, 30, 10)))[0]


def test_a_wall_half_behind_a_neighbour_is_cut():
    low, high = building(box(4, 0, 24, 10)), building(box(4, 10, 24, 20))
    beside = building(box(-0.5, 10, 4, 15))
    layout.find_walls([low, high, beside], box(-10, -50, -4, 100))
    front = [w for w in high.walls if w.street]
    assert len(front) == 1 and front[0].length == pytest.approx(5)


def test_a_courtyard_is_not_on_the_street():
    ring = Polygon(box(4, 0, 40, 36).exterior, [box(8, 10, 20, 20).exterior])
    block = building(ring)
    assert len(walls(block)[0]) == 1
    assert len(block.walls) == 8


def test_a_corner_building_has_two_street_walls():
    corner = building(box(4, 4, 24, 20))
    layout.find_walls([corner], shapely.union_all([STREET, box(-10, -50, 60, 0)]))
    assert sum(w.street for w in corner.walls) == 2


# --- Ground ---

def test_only_heights_in_the_street_are_read_in_metres():
    lon, lat = area.ORIGIN
    spot = lambda code, feet: {"geometry": {"type": "Point", "coordinates": [lon, lat]}, "properties": {"sub_code": code, "elevation": feet}}
    places, heights = layout.read_heights([spot("302000", "250"), spot("300000", "100")])
    assert places == pytest.approx(np.zeros((1, 2)), abs=1e-6) and heights == pytest.approx([30.48], abs=0.001)


def test_the_street_is_one_surface_inside_the_area():
    pieces = [{"geometry": footprint(shape)["geometry"]} for shape in (box(0, 0, 10, 50), box(0, 50.02, 10, 200))]
    street = layout.read_street(pieces, box(-20, -20, 40, 100))
    assert street.geom_type == "Polygon"
    assert street.bounds == pytest.approx((0, 0, 10, 100), abs=0.05)


def slope(x, y):
    return 3 + 0.02 * y - 0.01 * x


@pytest.fixture
def hill():
    places = np.array([(x, y) for x in range(-40, 121, 40) for y in range(-40, 121, 40)], float)
    return terrain.Terrain((0, 0, 60, 60), places, slope(places[:, 0], places[:, 1]))


def test_terrain_follows_an_even_slope(hill):
    places = np.random.default_rng(1).uniform(0, 60, (200, 2))
    assert hill.at(places) == pytest.approx(slope(places[:, 0], places[:, 1]), abs=0.15)


def test_terrain_passes_near_its_points():
    places = np.array([(x, y) for x in (0, 80, 160) for y in range(0, 401, 65)], float)
    heights = 4 + 0.9 * np.sin(places[:, 1] / 75) + places[:, 1] * 0.013 + places[:, 0] * 0.01  # about as uneven as Broadway
    uneven = terrain.Terrain((0, 0, 160, 390), places, heights)
    assert np.abs(uneven.at(places) - heights).max() < 0.3


def test_terrain_works_with_points_on_one_line():
    flat = terrain.Terrain((0, 0, 30, 30), [(0, 0), (0, 10), (0, 20), (0, 30)], [5, 5, 5, 5])
    assert flat.at([(30, 15)]) == pytest.approx([5], abs=0.05)


def test_ground_covers_the_shape_and_lies_on_the_terrain(hill):
    shape = Polygon(box(3, 3, 47, 41).exterior, [box(10, 10, 21, 22).exterior])
    ground = mesh.Mesh()
    mesh.lay(ground, shape, hill, 0.15)
    corners, normals, _ = ground.arrays()
    triangles = corners.reshape(-1, 3, 3)
    flat = np.cross(triangles[:, 1] - triangles[:, 0], triangles[:, 2] - triangles[:, 0])[:, 2] / 2
    assert (flat > 0).all() and flat.sum() == pytest.approx(shape.area)
    assert (normals[:, 2] > 0.9).all()
    assert corners[:, 2] == pytest.approx(hill.at(corners[:, :2]) + 0.15)
    # Also in the middle of each triangle, so nothing cuts through anything else.
    middles = triangles.mean(axis=1)
    assert middles[:, 2] == pytest.approx(hill.at(middles[:, :2]) + 0.15, abs=1e-6)


def test_curbs_face_the_road(hill):
    street, edges = box(20, 0, 30, 60), mesh.Mesh()
    mesh.curbs(edges, street, box(0, 0, 60, 60), hill)
    corners, normals, _ = edges.arrays()
    assert len(corners)
    for corner, normal in zip(corners, normals):
        assert normal[0] == pytest.approx(1 if corner[0] < 25 else -1)
    t = corners.reshape(-1, 3, 3)
    assert np.linalg.norm(np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0]), axis=1).sum() / 2 == pytest.approx(2 * 60 * mesh.CURB, rel=0.01)


def test_walls_of_a_building_face_outwards():
    walls, roofs = mesh.Mesh(), mesh.Mesh()
    mesh.box_building(walls, roofs, building(Polygon(box(0, 0, 30, 30).exterior, [box(10, 10, 20, 20).exterior])), 0, 12)
    for corner, normal in zip(*[part.reshape(-1, 3, 3).mean(axis=1) for part in walls.arrays()[:2]]):
        outside = corner[:2] + normal[:2] * 0.1
        in_yard = (np.abs(outside - 15) < 5).all()
        assert in_yard or not ((outside > 0) & (outside < 30)).all()
    assert (roofs.arrays()[1][:, 2] == 1).all()


# --- The walk ---

def test_walks_stay_on_their_side():
    rows = [building(box(4, y, 24, y + 18), name=str(y)) for y in (0, 18, 50, 68)] + [building(box(-34, y, -15, y + 18), name=f"w{y}") for y in (0, 18, 50, 68)]
    street = shapely.union_all([box(-10, -20, 0, 120), box(-40, 37, 40, 47)])
    found = route.walks([(-3, 2), (-3, 84)], street, rows)
    assert np.allclose(found["street"][:, 0], -5, atol=0.1)  # the drawn line was not in the middle
    assert ((found["east"][:, 0] > 1.9) & (found["east"][:, 0] < 2.7)).all()
    assert ((found["west"][:, 0] > -13.3) & (found["west"][:, 0] < -12.5)).all()


def test_walks_do_not_follow_every_step_in_the_walls():
    rows = [building(box(4 + (y == 30) * 1.5, y, 24, y + 10), name=str(y)) for y in range(0, 100, 10)] + [building(box(-34, 0, -14, 100), name="w")]
    found = route.walks([(-5, 0), (-5, 99)], STREET, rows)
    assert np.ptp(found["east"][:, 0]) < 0.1


def test_a_damaged_cache_is_downloaded_again(tmp_path, monkeypatch):
    asked = []
    def get(url):
        asked.append(url)
        return {"name": "x", "rowsUpdatedAt": 0} if "/views/" in url else {"features": [1]} if "geojson" in url else [1]
    monkeypatch.setattr(fetch, "_get", get)
    fetch.fetch(tmp_path)
    asked.clear()
    fetch.fetch(tmp_path)
    assert not asked
    (tmp_path / "roads.json").write_text('{"feat')
    fetch.fetch(tmp_path)
    assert len(asked) == 2
    (tmp_path / "sources.json").write_text('{"ro')
    assert set(fetch.fetch(tmp_path)) == set(fetch.DATASETS)


def test_a_route_without_walls_is_refused():
    with pytest.raises(ValueError):
        route.walks([(0, 0), (0, 50)], box(-5, 0, 5, 50), [building(box(500, 0, 520, 20))])


# --- Files ---

def test_gltf_turns_the_axes_and_keeps_the_triangles(tmp_path):
    one = mesh.Mesh()
    one.quad([(0, 0, 0), (2, 0, 0), (2, 0, 3), (0, 0, 3)], [(0, 0), (2, 0), (2, 3), (0, 3)])  # a wall that faces south
    gltf.write(tmp_path / "a.glb", {"wall": one, "empty": mesh.Mesh()}, {"credit": "x"})
    data = (tmp_path / "a.glb").read_bytes()
    magic, version, length, size = struct.unpack_from("<4sIII", data)
    assert (magic, version, length) == (b"glTF", 2, len(data))
    document = json.loads(data[20:20 + size])
    blob = data[20 + size + 8:]
    assert [n["name"] for n in document["nodes"]] == ["wall"]
    places, normals, _, index = [
        np.frombuffer(blob, "<u4" if a["componentType"] == 5125 else "<f4", a["count"] * {"SCALAR": 1, "VEC2": 2, "VEC3": 3}[a["type"]],
                      document["bufferViews"][a["bufferView"]]["byteOffset"]) for a in document["accessors"]]
    assert len(places) == 12 and len(index) == 6  # four corners shared by two triangles
    assert places.reshape(-1, 3).max(axis=0).tolist() == [2, 3, 0]
    assert normals.reshape(-1, 3)[0].tolist() == [0, 0, 1]  # south is +z
    corners = places.reshape(-1, 3)[index.reshape(-1, 3)]
    assert (np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0])[:, 2] > 0).all()
