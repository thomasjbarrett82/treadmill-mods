"""Looks for openly licensed photos of buildings that known.py does not describe yet: uv run find_photos.py [--all] [--building BIN]

Not part of the build: it only lists candidates, for somebody to look at. For each building near the finished block (--all: along the whole walk) it asks, in this order,
1. Wikimedia Commons, by address and by place,
2. Openverse, which searches Flickr and many other collections. It allows few searches a day without a key, so answers are kept in cache/candidates.json,
3. the city's landmark records, for the age, material and architect, from which a front can be made if there is no photo.
Before using a photo, check on its own page that the licence is right and that it shows the right building, and add it to photos.json and SOURCES.md."""
import argparse
import json
from pathlib import Path
import re
import time
import urllib.error
import urllib.parse
import urllib.request

import shapely

from city import area, fetch, known, layout

CACHE = Path(__file__).resolve().parent.parent / "cache"
COMMONS, OPENVERSE = "https://commons.wikimedia.org/w/api.php", "https://api.openverse.org/v1/images/"
LANDMARKS = f"{fetch.SITE}/resource/gpmc-yuvp.json"
PAUSE, NEAR = 3.0, 35  # seconds between questions, and metres from the building


def usable(licence):
    """Whether a licence lets us model from a photo and share the result: public domain, CC0, CC BY and CC BY-SA, but not NC or ND."""
    words = re.sub(r"[^a-z0-9]+", " ", licence.lower()).split()
    if {"nc", "nd"} & {*words}:
        return False
    return "cc0" in words or "pdm" in words or words[:2] in (["public", "domain"], ["cc", "by"]) or words[:1] == ["by"]


def addresses(text):
    """The addresses to search for: '483-485 Broadway (aka 56-58 Mercer Street)' gives the whole one, and each number in it that is on Broadway."""
    found = re.match(r"\s*(\d+)(?:\s*-\s*(\d+))?\s+(.+?)\s*(?:\(|$)", text)
    if not found:
        return []
    first, last, street = found.groups()
    return [f"{first}-{last} {street}", f"{first} {street}", f"{last} {street}"] if last else [f"{first} {street}"]


def ask(url, **query):
    time.sleep(PAUSE)
    request = urllib.request.Request(f"{url}?{urllib.parse.urlencode(query)}", headers={"User-Agent": "image-license-search/1.0"})
    with urllib.request.urlopen(request, timeout=60) as response:
        return json.load(response)


def commons(search, lon_lat):
    """Photos that have one of the addresses in their title or text, or were taken close by."""
    about = {"action": "query", "format": "json", "prop": "imageinfo", "iiprop": "url|extmetadata|mime"}
    asked = [dict(generator="search", gsrnamespace=6, gsrlimit=20, gsrsearch=f'"{one}" "New York" filetype:bitmap') for one in search]
    asked.append(dict(generator="geosearch", ggsnamespace=6, ggslimit=30, ggsradius=NEAR, ggscoord=f"{lon_lat[1]:.6f}|{lon_lat[0]:.6f}"))
    found = {}
    for one in asked:
        for page in ask(COMMONS, **about, **one).get("query", {}).get("pages", {}).values():
            image = page["imageinfo"][0]
            if image["mime"].startswith("image/"):
                more = {key: re.sub("<[^>]+>", "", str(value["value"])).strip() for key, value in image["extmetadata"].items()}
                found[image["descriptionurl"]] = {"title": page["title"].removeprefix("File:"), "by": more.get("Artist", ""), "licence": more.get("LicenseShortName", ""), "taken": more.get("DateTimeOriginal", "")[:10]}
    return found


def openverse(search):
    found = {}
    for one in search[:1]:
        for image in ask(OPENVERSE, q=f'"{one}" New York', license="cc0,pdm,by,by-sa", page_size=20)["results"]:
            found[image["foreign_landing_url"]] = {"title": image["title"] or "", "by": image["creator"] or "", "licence": f"CC {image['license'].upper()} {image['license_version']}", "taken": ""}
    return found


def main():
    options = argparse.ArgumentParser()
    options.add_argument("--all", action="store_true", help="all buildings along Broadway, not only those near the finished block")
    options.add_argument("--building", help="only the one with this number (BIN), even if it is described")
    options = options.parse_args()
    fetch.fetch(CACHE)
    place = shapely.LineString(area.BROADWAY).buffer(20) if options.all else area.detailed()
    buildings = [b for b in layout.read_buildings(layout.load(CACHE, "buildings"), layout.load(CACHE, "lots")) if place.intersects(b.outline)]
    numbers = {b.id.split("-")[0]: b for b in buildings}
    if options.building:
        numbers = {options.building: numbers[options.building]}
    else:
        print(f"{len(numbers)} buildings, {sum(n in known.FRONTS for n in numbers)} of them described")
        numbers = {n: b for n, b in numbers.items() if n not in known.FRONTS or not known.FRONTS[n].photos}
    file = CACHE / "candidates.json"
    kept = json.loads(file.read_text("utf8")) if file.exists() else {}
    closed = False
    for number, building in numbers.items():
        entry = kept.setdefault(number, {})
        if "record" not in entry:
            entry["record"] = (ask(LANDMARKS, bin=number) or [{}])[0]
            entry["record"].pop("the_geom", None)
        record = entry["record"]
        search = addresses(record.get("des_addres", ""))
        if "commons" not in entry:
            entry["commons"] = commons(search, area.to_degrees(building.outline.centroid.coords[0])[0])
        if "openverse" not in entry and search and not closed:
            try:
                entry["openverse"] = openverse(search)
            except urllib.error.HTTPError as error:
                if error.code not in (401, 429):
                    raise
                closed = True  # it said to stop, so nothing more is asked today
                print("Openverse allows no more searches today. Run this again tomorrow for the rest.")
        fetch.write(file, json.dumps(kept, indent=1))
        print(f"\n{number}  {record.get('des_addres', 'no landmark record')}: {record.get('date_combo', '?')}, {record.get('mat_prim', '?')} and {record.get('mat_sec', '?')}, {record.get('arch_build', '?')}")
        for source in ("commons", "openverse"):
            photos = {url: p for url, p in entry.get(source, {}).items() if usable(p["licence"])}
            print(f"  {source}: {len(photos)} usable" if source in entry else f"  {source}: not asked")
            for url, p in photos.items():
                print(f"    {p['title'][:70]} | {p['by'][:30]} | {p['licence']} | {p['taken']} | {url}")


if __name__ == "__main__":
    main()
