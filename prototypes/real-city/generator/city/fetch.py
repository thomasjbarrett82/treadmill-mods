"""Downloads New York's open data for the area once, and keeps it in the cache. See SOURCES.md for the terms."""
from datetime import datetime, timezone
import http.client
import json
import os
import time
import urllib.error
import urllib.parse
import urllib.request

from .area import BOUNDS

SITE = "https://data.cityofnewyork.us"
LIMIT = 50000
# name: (dataset, format, name of the column with the place)
DATASETS = {
    "buildings": ("5zhs-2jue", "geojson", "the_geom"),
    "lots": ("64uk-42ks", "json", None),
    "roads": ("i36f-5ih7", "geojson", "the_geom"),
    "heights": ("9uxf-ng6q", "geojson", "the_geom"),
    "trees": ("hn5i-inap", "json", "location"),
    "hydrants": ("5bgh-vtsn", "geojson", "the_geom"),
}


def _get(url):
    for attempt in range(4):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "city-generator"}), timeout=120) as response:
                return json.load(response)
        except (OSError, http.client.HTTPException, json.JSONDecodeError) as error:
            if attempt == 3 or isinstance(error, urllib.error.HTTPError) and error.code < 500 and error.code != 429:
                raise
            time.sleep(2 ** attempt)


def write(file, text):
    """Writes the file whole or not at all, so that an interrupted run leaves nothing half done."""
    part = file.with_name(file.name + ".part")
    part.write_text(text, "utf8")
    os.replace(part, file)


def _read(file):
    """What a JSON file holds, or None if there is none or it is damaged."""
    try:
        return json.loads(file.read_text("utf8"))
    except (OSError, ValueError):
        return None


def _where(column):
    west, south, east, north = BOUNDS
    if column:
        return f"intersects({column}, 'POLYGON(({west} {south}, {east} {south}, {east} {north}, {west} {north}, {west} {south}))')"
    margin = 0.003  # a lot's own point may lie outside while its building is inside
    return (f"latitude between {south - margin} and {north + margin} and longitude between {west - margin} and {east + margin}")


def fetch(cache, refresh=False):
    """Returns the sources: for each dataset its title, version and download date."""
    cache.mkdir(parents=True, exist_ok=True)
    record = cache / "sources.json"
    sources = _read(record) or {}
    for name, (dataset, kind, column) in DATASETS.items():
        file = cache / f"{name}.json"
        known = sources.get(name, {})
        if not refresh and known.get("bounds") == list(BOUNDS) and known.get("id") == dataset and _read(file):
            continue
        print(f"Downloading {name}...")
        about = _get(f"{SITE}/api/views/{dataset}.json")
        query = urllib.parse.urlencode({"$where": _where(column), "$limit": LIMIT})
        data = _get(f"{SITE}/resource/{dataset}.{kind}?{query}")
        rows = data["features"] if kind == "geojson" else data
        if not rows or len(rows) >= LIMIT:
            raise RuntimeError(f"{name}: {len(rows)} rows, so the download is empty or cut off.")
        write(file, json.dumps(data))
        sources[name] = {
            "id": dataset, "title": about["name"], "agency": about.get("attribution"), "url": f"{SITE}/d/{dataset}", "bounds": list(BOUNDS),
            "version": datetime.fromtimestamp(about["rowsUpdatedAt"], timezone.utc).date().isoformat(),
            "downloaded": datetime.now(timezone.utc).date().isoformat(),
        }
        write(record, json.dumps(sources, indent=1))
    return sources
