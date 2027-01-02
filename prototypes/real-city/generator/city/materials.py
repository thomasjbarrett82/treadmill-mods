"""Textures: CC0 materials from ambientCG, and our own made from them or drawn here. SOURCES.md lists them."""
from datetime import datetime, timezone
import io
import math
import random
import urllib.request
import zipfile

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

from .known import NAMES

# our name: (ambientCG's name, pixels, metres that the picture covers)
MATERIALS = {
    "road": ("Road012B", "2K", 5.0),
    "concrete": ("Concrete042A", "2K", 3.0),
    "brick": ("Bricks074", "2K", 2.6),
    "paint": ("PaintedPlaster017", "1K", 2.0),
    "stone": ("Plaster003", "1K", 2.0),
    "granite": ("Granite005B", "1K", 1.2),
    "bark": ("Bark001", "1K", 1.0),
    "floor": ("WoodFloor040", "1K", 2.4),
}
# Open fonts, used only to draw the signs. All are under the SIL Open Font License.
FONTS = {
    "serif": "ofl/playfairdisplay/PlayfairDisplay%5Bwght%5D.ttf",
    "narrow": "ofl/bebasneue/BebasNeue-Regular.ttf",
    "round": "ofl/josefinsans/JosefinSans%5Bwght%5D.ttf",
    "fine": "ofl/cormorantgaramond/CormorantGaramond%5Bwght%5D.ttf",
    "script": "ofl/pacifico/Pacifico-Regular.ttf",
    "sans": "ofl/inter/Inter%5Bopsz%2Cwght%5D.ttf",
}
# Invented names, and the kind of shop if the name says so. None is meant to be a real shop. The real names follow them, as the kind "real".
SIGNS = [
    ("HOLLIS & WREN", "serif", ""), ("NORTHLIGHT", "round", "gallery"), ("Marigold", "script", ""), ("TALLOW STREET", "narrow", ""), ("ODDMENT", "round", ""),
    ("FERN & FOLLY", "serif", ""), ("Quillon", "fine", ""), ("BRASS MONDAY", "narrow", ""), ("SALTBOX GOODS", "narrow", "shelves"), ("Ottoline", "script", "clothes"),
    ("PAPER LANTERN CO.", "serif", "shelves"), ("LOOM NINE", "round", "clothes"), ("HALF MOON COATS", "narrow", "clothes"), ("Verity Blue", "fine", ""), ("COPPERLEAF", "round", ""),
    ("GALLERY ELEVEN", "fine", "gallery"), ("THE INKWELL", "serif", "shelves"), ("PLUM & THISTLE", "fine", ""), ("KITE SUPPLY", "narrow", "shelves"), ("Dovetail", "script", ""),
    ("ARBOR HOUSE", "serif", ""), ("SEVENTH PEARL", "round", ""), ("LARKSPUR", "fine", ""), ("UMBER", "round", ""),
    ("TIN SPARROW", "narrow", ""), ("Winterbourne", "fine", "clothes"), ("PILLAR & POST", "serif", "shelves"), ("LOWTIDE", "round", ""), ("Juniper Row", "script", ""),
    ("SECOND STOREY", "narrow", "gallery"), ("MOSS & MERCER", "serif", "clothes"), ("Halcyon Room", "fine", "gallery"), ("OLD THIMBLE", "serif", "clothes"), ("PENNY ORCHARD", "round", ""),
    ("GREY HERON", "narrow", "clothes"), ("Bellwether", "script", ""), ("THE LONG WALL", "fine", "gallery"), ("CINDER & CLAY", "serif", "shelves"), ("FOXGLOVE", "round", ""), ("TWO ANCHORS", "narrow", ""),
] + [(text, font, "real") for text, font in NAMES]
SLABS, SLAB = 4, 1.5  # the sidewalk picture shows 4 x 4 slabs of 1.5 m


def _download(url, file):
    if not file.exists():
        print(f"Downloading {file.name}...")
        file.parent.mkdir(parents=True, exist_ok=True)
        with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "city-generator"}), timeout=120) as response:
            data = response.read()
        part = file.with_name(file.name + ".part")
        part.write_bytes(data)
        part.replace(file)
    return file


def _day(file):
    return datetime.fromtimestamp(file.stat().st_mtime, timezone.utc).date().isoformat()


def _maps(cache, asset, size):
    """Colour, normal and roughness of an ambientCG material."""
    with zipfile.ZipFile(_download(f"https://ambientcg.com/get?file={asset}_{size}-JPG.zip", cache / "materials" / f"{asset}_{size}.zip")) as package:
        read = lambda kind: Image.open(io.BytesIO(package.read(f"{asset}_{size}-JPG_{kind}.jpg"))).convert("RGB")
        return read("Color"), read("NormalGL"), read("Roughness").convert("L")


def _noise(size, cells, seed):
    """Soft noise from 0 to 1 that repeats without a seam."""
    small = np.random.default_rng(seed).random((cells, cells))
    big = Image.fromarray((np.tile(small, (3, 3)) * 255).astype(np.uint8)).resize((size * 3, size * 3), Image.BICUBIC)
    return np.asarray(big.crop((size, size, 2 * size, 2 * size)), float) / 255


def _sidewalk(colour, normal, rough, size=2048):
    """Concrete slabs with joints, each a little different, and the dark spots of old chewing gum."""
    rng = random.Random(7)
    spread = lambda image: image.resize((size // 2, size // 2), Image.LANCZOS)
    def tile(image):
        whole, part = Image.new(image.mode, (size, size)), spread(image)
        for x in (0, size // 2):
            for y in (0, size // 2):
                whole.paste(part, (x, y))
        return np.asarray(whole, float)
    c, n, r = tile(colour), tile(normal), tile(rough)
    grey = c.mean(axis=2, keepdims=True)
    c = (c * 0.35 + grey * 0.65) * 1.28 * np.array([1.02, 1.0, 0.96])
    step = size // SLABS
    for i in range(SLABS):
        for j in range(SLABS):
            c[j * step:(j + 1) * step, i * step:(i + 1) * step] *= rng.uniform(0.9, 1.07)
    c *= (0.86 + 0.26 * _noise(size, 7, 3))[..., None]
    at = np.arange(size) % step
    away = np.minimum(at, step - at).astype(float)  # pixels from the nearest joint
    far = np.minimum(away[None, :], away[:, None])
    joint = np.clip((4.0 - far) / 2, 0, 1)
    soil = np.clip((26 - far) / 26, 0, 1) * 0.16
    c *= (1 - 0.62 * joint - soil)[..., None]
    lean = lambda distance, sign: np.where((distance > 1) & (distance < 7), sign * 55, 0)
    left = np.where(at < step / 2, -1, 1)
    n[..., 0] += lean(away, left)[None, :]
    n[..., 1] += lean(away, -left)[:, None]
    gum = Image.new("L", (size, size), 0)
    draw = ImageDraw.Draw(gum)
    for _ in range(190):
        x, y, radius = rng.randrange(20, size - 20), rng.randrange(20, size - 20), rng.uniform(3, 8)
        draw.ellipse((x - radius, y - radius * rng.uniform(0.7, 1), x + radius, y + radius), fill=rng.randrange(40, 120))
    gum = np.asarray(gum.filter(ImageFilter.GaussianBlur(1.2)), float) / 255
    c *= (1 - gum)[..., None]
    image = lambda a: Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))
    return image(c), image(n), image(r + 30 * joint - 40 * gum)


def _worn_paint(size=512):
    """White road paint with the asphalt coming through."""
    grain = _noise(size, 160, 5) * 0.6 + _noise(size, 40, 6) * 0.5 + _noise(size, 6, 8) * 0.4
    alpha = np.clip((1.12 - grain) * 5, 0, 1) * 0.92
    picture = np.dstack([np.full((size, size, 3), (226, 224, 214)) * (0.86 + 0.14 * _noise(size, 30, 9))[..., None], alpha * 255])
    return Image.fromarray(picture.astype(np.uint8), "RGBA")


def _leaves(size=512):
    """A spray of small leaves on twigs, for the cards that make up a tree's crown."""
    rng = random.Random(4)
    big = size * 2
    image = Image.new("RGBA", (big, big), (70, 92, 38, 0))
    draw = ImageDraw.Draw(image)
    def leaf(x, y, angle, length):
        shade = rng.uniform(0.72, 1.18)
        points = []
        for t in np.linspace(0, 2 * math.pi, 16, endpoint=False):
            along, across = (1 - math.cos(t)) / 2 * length, math.sin(t) * length * 0.27
            points.append((x + along * math.cos(angle) - across * math.sin(angle), y + along * math.sin(angle) + across * math.cos(angle)))
        draw.polygon(points, fill=(int(92 * shade), int(122 * shade), int(48 * shade), 255))
        draw.line([(x, y), (x + length * 0.9 * math.cos(angle), y + length * 0.9 * math.sin(angle))], fill=(int(112 * shade), int(138 * shade), int(66 * shade), 255), width=2)
    for _ in range(15):
        x, y, angle = big / 2, big * 0.52, rng.uniform(0, 2 * math.pi)
        for step in range(13):
            nx, ny = x + math.cos(angle) * big * 0.034, y + math.sin(angle) * big * 0.034
            draw.line([(x, y), (nx, ny)], fill=(84, 74, 50, 255), width=3)
            for side in (-1, 1):
                leaf(nx, ny, angle + side * rng.uniform(0.6, 1.2), big * rng.uniform(0.045, 0.068))
            x, y, angle = nx, ny, angle + rng.uniform(-0.22, 0.22)
    return image.resize((size, size), Image.LANCZOS)


def _signs(cache, width=2048, row=128):
    """All shop names as white letters, two to a row. Returns the picture, and for each name: its left, top, right and bottom from 0 to 1, how many
    times wider than high it is, and its kind of shop."""
    height = row * math.ceil(len(SIGNS) / 2)
    image, places = Image.new("L", (width, height), 0), []
    draw = ImageDraw.Draw(image)
    files = {name: _download("https://raw.githubusercontent.com/google/fonts/main/" + path, cache / "fonts" / f"{name}.ttf") for name, path in FONTS.items()}
    for n, (text, font, kind) in enumerate(SIGNS):
        x, y = (n % 2) * width // 2, (n // 2) * row
        size = 96
        while True:
            face = ImageFont.truetype(files[font], size)
            if "wght" in FONTS[font]:
                face.set_variation_by_axes([600 if axis["minimum"] >= 100 else axis["default"] for axis in face.get_variation_axes()])
            box = draw.textbbox((0, 0), text, font=face)
            if box[2] - box[0] < width // 2 - 24 and box[3] - box[1] < row - 20:
                break
            size -= 4
        draw.text((x + 12 - box[0], y + 10 - box[1]), text, font=face, fill=255)
        left, top, right, bottom = x + 8, y + 6, x + 16 + box[2] - box[0], y + 14 + box[3] - box[1]
        places.append((left / width, top / height, right / width, bottom / height, (right - left) / (bottom - top), kind))
    white = Image.new("RGBA", image.size, (255, 255, 255, 0))
    white.putalpha(image)
    return white, places


def make(cache, out):
    """Writes all textures. Returns what the viewer needs to know of them, where each sign is, and the sources."""
    out.mkdir(parents=True, exist_ok=True)
    about, sources = {}, {}
    for name, (asset, pixels, metres) in MATERIALS.items():
        maps = _maps(cache, asset, pixels)
        if name == "concrete":
            name, metres, maps = "sidewalk", SLABS * SLAB, _sidewalk(*maps)
        for kind, image in zip(("color", "normal", "rough"), maps):
            image.save(out / f"{name}_{kind}.jpg", quality=90)
        about[name] = {"metres": metres}
        if name == "brick":  # the same without its own colour, for walls whose colour is known
            grey = np.asarray(maps[0].convert("L"), float)
            Image.fromarray(np.clip(232 * (grey / grey.mean()) ** 0.8, 0, 255).astype(np.uint8)).save(out / "masonry_color.jpg", quality=90)
        sources[asset] = {"title": asset, "url": f"https://ambientcg.com/a/{asset}", "licence": "CC0 1.0",
                          "downloaded": _day(cache / "materials" / f"{asset}_{pixels}.zip")}
    _worn_paint().save(out / "marking.png")
    _leaves().save(out / "leaves.png")
    picture, places = _signs(cache)
    picture.save(out / "signs.png")
    for file in out.glob("*.part"):
        file.unlink()
    return about, places, sources
