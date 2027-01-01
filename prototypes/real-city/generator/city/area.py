"""Which part of the city to make, and where its local metres begin."""
from pyproj import Transformer
import numpy as np
import shapely

# Degrees: west, south, east, north. The stretch itself, and about 200 m around it to look at.
BOUNDS = (-74.0045, 40.7175, -73.9945, 40.7265)
# Local 0, 0: the crossing of Broadway and Canal Street. x is metres east, y metres north, z metres above sea level.
ORIGIN = (-74.0019, 40.7193)
# Broadway from Canal Street to Prince Street, drawn by hand in local metres. The generator moves it to the middle of the street.
BROADWAY = [(6, 14), (106, 172), (173, 277), (259, 414), (346, 549)]

# The block between Broome and Spring Street, which has fronts from the kit, and the houses just beyond it that are seen close by.
BLOCK, BEYOND = [(173, 277), (259, 414)], 45.0

FOOT = 1200 / 3937  # the US survey foot, which New York's data uses
_to_state_plane = Transformer.from_crs(4326, 2263, always_xy=True)  # its north is within 0.01 degrees of true north here
_origin = np.array(_to_state_plane.transform(*ORIGIN))


def to_local(lon_lat):
    """An array of [longitude, latitude] as [x, y] in local metres."""
    lon_lat = np.asarray(lon_lat, float).reshape(-1, 2)
    return (np.column_stack(_to_state_plane.transform(lon_lat[:, 0], lon_lat[:, 1])) - _origin) * FOOT


def to_degrees(xy):
    """The reverse of to_local."""
    feet = np.asarray(xy, float).reshape(-1, 2) / FOOT + _origin
    return np.column_stack(_to_state_plane.transform(feet[:, 0], feet[:, 1], direction="INVERSE"))


def region():
    """The area as a rectangle in local metres, just inside what was downloaded."""
    west, south, east, north = BOUNDS
    corners = to_local([(west, south), (east, south), (east, north), (west, north)])
    return shapely.box(corners[[0, 3], 0].max(), corners[[0, 1], 1].max(), corners[[1, 2], 0].min(), corners[[2, 3], 1].min())


def detailed():
    """Where buildings get fronts from the kit: both sides of the block, and a little more at its ends."""
    (x0, y0), (x1, y1) = BLOCK
    length = np.hypot(x1 - x0, y1 - y0)
    dx, dy = (x1 - x0) / length * BEYOND, (y1 - y0) / length * BEYOND
    return shapely.LineString([(x0 - dx, y0 - dy), (x1 + dx, y1 + dy)]).buffer(20, cap_style="flat")
