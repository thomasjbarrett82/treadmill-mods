"""The ground: a smooth surface through the heights measured at street centres."""
import numpy as np
import shapely

CELL = 10.0  # metres between the points of the surface
REACH = 20.0  # how far a measured height counts at least; where they are further apart, as far as the second nearest


class Terrain:
    """A grid of triangles. Everything that lies on the ground is cut along them, so that nothing floats or cracks."""

    def __init__(self, bounds, points, heights):
        west, south, east, north = bounds
        self.x0, self.y0 = np.floor(west / CELL) * CELL, np.floor(south / CELL) * CELL
        self.columns = int(np.ceil((east - self.x0) / CELL)) + 1
        self.rows = int(np.ceil((north - self.y0) / CELL)) + 1
        gx, gy = np.meshgrid(self.x0 + np.arange(self.columns) * CELL, self.y0 + np.arange(self.rows) * CELL)
        self.z = _smooth(np.column_stack([gx.ravel(), gy.ravel()]), np.asarray(points, float), np.asarray(heights, float)).reshape(gx.shape)

    def at(self, xy):
        """Height at each [x, y]. Outside the grid it is that of the edge."""
        xy = np.asarray(xy, float).reshape(-1, 2)
        u = np.clip((xy[:, 0] - self.x0) / CELL, 0, self.columns - 1 - 1e-9)
        v = np.clip((xy[:, 1] - self.y0) / CELL, 0, self.rows - 1 - 1e-9)
        i, j = u.astype(int), v.astype(int)
        u, v = u - i, v - j
        a, b, c, d = self.z[j, i], self.z[j, i + 1], self.z[j + 1, i + 1], self.z[j + 1, i]
        return np.where(u >= v, a + (b - a) * u + (c - b) * v, a + (c - d) * u + (d - a) * v)

    def triangles(self):
        """The triangles as polygons, cut from corner to corner as at() expects."""
        i, j = np.meshgrid(np.arange(self.columns - 1), np.arange(self.rows - 1))
        x, y = self.x0 + i.ravel() * CELL, self.y0 + j.ravel() * CELL
        corner = lambda dx, dy: np.column_stack([x + dx * CELL, y + dy * CELL])
        lower = np.stack([corner(0, 0), corner(1, 0), corner(1, 1)], axis=1)
        upper = np.stack([corner(0, 0), corner(1, 1), corner(0, 1)], axis=1)
        return shapely.polygons(np.concatenate([lower, upper]))


def _smooth(places, points, heights):
    """Fits a plane to the heights near each place, which follows slopes without steps."""
    result = np.empty(len(places))
    for n, place in enumerate(places):
        offset = points - place
        distance2 = (offset ** 2).sum(axis=1)
        reach2 = max(REACH ** 2, np.partition(distance2, 1)[1])
        root = np.sqrt(np.exp(-0.5 * distance2 / reach2))
        # A little is added for a slope of zero, for when all points lie on one line.
        matrix = np.vstack([np.column_stack([np.ones(len(points)), offset]) * root[:, None], [[0, 2, 0], [0, 0, 2]]])
        result[n] = np.linalg.lstsq(matrix, np.append(heights * root, [0, 0]), rcond=None)[0][0]
    return result
