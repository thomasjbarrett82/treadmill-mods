"""The real fronts around the block between Broome and Spring Street, described by eye from openly licensed photos on Wikimedia Commons. SOURCES.md credits them.
Those without photos are made from the words of the city's landmark report (REPORT), and their colours, shops and all that it does not say are guesses.

Widths, and heights unless noted, are from the city's data; the numbers of windows and floors, shapes, colours and shop names are from the photos, taken
between 2010 and 2024, so the shops are of different years. Depths, mouldings and the heights of single storeys are estimates. left and right are as seen from the street.
The keys are the buildings' numbers (BIN) in the city's data. A building that is not here gets an invented front: see fronts.py."""
from dataclasses import replace

from .portrait import Crown, Known, Row, Shop

JULY = lambda *n: tuple(f"SoHo Manhattan July 2022 {i:03}.jpg" for i in n)
FEBRUARY = lambda *n: tuple(f"SoHo Manhattan February 2023 {i:03}.jpg" for i in n)

REPORT = {"title": "SoHo-Cast Iron Historic District Designation Report (LP-0768, 1973), Landmarks Preservation Commission", "url": "https://s-media.nyc.gov/agencies/lpc/lp/0768.pdf",
          "licence": "only facts were taken from its text", "downloaded": "2027-01-02"}

# Every real shop name that is used, with the kind of letters that comes closest. No logos.
NAMES = [("bloomingdale's", "round"), ("MINISO", "sans"), ("PANDORA", "round"), ("melissa", "round"), ("MAC", "sans"), ("ZARA", "serif"), ("PACSUN", "sans"), ("UNO de 50", "serif"),
         ("CALZEDONIA", "round"), ("intimissimi", "round"), ("Lady Foot Locker", "round"), ("ARITZIA", "sans"), ("SOHO CAFE", "serif"), ("GUESS", "serif"), ("LACOSTE", "sans"),
         ("TOPSHOP", "sans"), ("TOPMAN", "sans"), ("Madewell", "script"), ("541", "serif")]


def rows(*storeys, **same):
    """Storeys from the bottom up, given as dicts, which share what is in same."""
    return [Row(**(same | storey)) for storey in storeys]


# --- East side, from south to north ---

TOPSHOP = Known("478-482 Broadway", ("478 Broadway.jpg",), wall="paint-e9e6dc", trim="#eeebe2", frame="#8a8272", groups=(3, 3, 3), pier=0.85, gap=0.2, piers="strip",
    rows=rows(dict(tall=4.4, foot=0.25, top=0.3), dict(tall=4.0, panel="#9b958b"), dict(tall=4.3, head="soft", panel="#9b958b"), dict(tall=3.5, band="belt", foot=0.7), foot=0.6, top=0.3, sash="sash_two", posts="column_round"),
    crown=Crown(1.5, 0.6, every=2.4), shop=Shop(5.4, "ewwddwww", (3, 2, 3), colour="#4b4d47", frame="#3a3c38", names=(("TOPMAN", 0.2, 0.4), ("TOPSHOP", 0.62, 0.4))))

NO_484 = Known("484 Broadway", ("478 Broadway.jpg", "486 Broadway.jpg"), wall="brick-b3a488", trim="#b9ab92", groups=(1, 1, 1), pier=1.0, piers="",
    rows=rows(*[dict()] * 4, tall=3.7, foot=0.7, top=0.6, hood="flat", sill=True), crown=Crown(1.0, 0.6, "#4a4742", 0.9), shop=Shop(4.4, "wde", colour="#2b2a28"), escapes=((0.35, 0.85),))

BANK = Known("486 Broadway (Mechanics' Bank)", ("486 Broadway.jpg",), wall="brick-ab6450", trim="#a04a35", frame="#5d1f22", groups=(2,), pier=1.1, gap=0.9,
    rows=rows(dict(), dict(band="string"), dict(band="string"), dict(tall=3.9, head="flat", groups=(3,), pier=1.2, gap=0.15, wall="paint-2f5f5a", foot=0.3, hood="", band="string"),
              dict(tall=3.6, head="flat", groups=(3,), pier=1.2, gap=0.15, wall="paint-2f5f5a", foot=0.9, top=0.4, hood=""), tall=3.8, head="round", hood="arch", foot=0.6, top=0.75, sill=True),
    crown=Crown(1.5, 0.45, "#2f6660", 0.0, posts=True), shop=Shop(4.6, "wd", colour="#232a30", names=(("Madewell", 0.5, 0.3),), pier=0.9))
BANK.side = replace(BANK, groups=(2, 5, 2), share=(2, 7, 2), pier=1.3, gap=0.7, escapes=(), rows=rows(
    dict(head="round", hood="arch", sill=True), dict(head="round", hood="arch", wall=("brick-ab6450", "paint-2f5f5a", "brick-ab6450"), band="string"),
    dict(head="round", hood="arch", wall=("brick-ab6450", "paint-2f5f5a", "brick-ab6450"), band="string"),
    dict(wall=("brick-ab6450", "paint-2f5f5a", "brick-ab6450"), foot=0.4, band="string"), dict(wall="paint-566478", tall=3.4, hood="gable", foot=0.7, top=1.0), tall=3.8, foot=0.6, top=0.7),
    shop=Shop(4.6, "swwwwwwwww", colour="#a05c49", frame="#232a30", fascia=0.5, columns=False, pier=1.2))

HAUGHWOUT = Known("488-492 Broadway (E. V. Haughwout Building)", ("Haughwout Building from west.jpg", "Cast Iron Haughwout Building (4683172769).jpg", *JULY(64), *FEBRUARY(68)),
    wall="paint-a5a4a3", trim="#adacab", frame="#2b2b2c", groups=(9,), pier=0.62, gap=0.78, piers="courses",
    rows=rows(dict(tall=4.5), dict(tall=4.3), dict(tall=4.1), dict(tall=3.9), head="round", hood="surround key", posts="column_round", rail=True, foot=0.42, top=0.62, sash="sash_two", band="belt"),
    crown=Crown(1.55, 0.95, every=1.12), shop=Shop(5.4, "wwwddwwww", (9,), colour="#8f8e8d", frame="#2c2c2d"), clock=True, banners=(("MINISO", 0.97, "#c41f2c"),))
HAUGHWOUT.side = replace(HAUGHWOUT, groups=(14,), clock=False, banners=(), shop=Shop(5.4, "w" * 14, colour="#8f8e8d", frame="#2c2c2d"))

NO_494 = Known("494 Broadway", JULY(64, 65), wall="stone-b3a085", trim="#b2977a", frame="#8f897c", groups=(3,), pier=0.75, gap=0.75,
    rows=rows(dict(tall=3.9), dict(tall=3.4), dict(tall=3.3), head="low", hood="arch key", sash="sash_two", foot=0.5, top=0.72, band="string", posts="column_flat", ends=False),
    crown=Crown(1.35, 0.7, "#41463f", 0.5), shop=Shop(3.9, "wdw", colour="#ddd3b8", frame="#3a3934", names=(("PANDORA", 0.55, 0.26),), pale=True), escapes=((0.35, 1.15),), escape_colour="#d8d3c4")

NO_496 = Known("496 Broadway", (*JULY(65), *FEBRUARY(71)), wall="stone-cdbfa4", trim="#cdb590", frame="#77746a", groups=(3,), pier=0.7, gap=0.5,
    rows=rows(dict(tall=4.3), dict(tall=4.0), dict(tall=3.7), dict(tall=3.5), head="low", hood="arch", sash="sash_two", foot=0.5, top=0.7, band="string", posts="column_flat"),
    crown=Crown(1.2, 0.65, "#3d423d", 0.6), shop=Shop(4.4, "wdw", colour="#2f3230"), escapes=((0.66, 1.05),))

NO_498 = Known("498-500 Broadway", (*JULY(63, 65), *FEBRUARY(69, 71)), wall="stone-a28c74", trim="#9f8a73", frame="#22252a", groups=(1, 1, 2, 1, 1), pier=1.0, gap=0.4, piers="",
    rows=rows(dict(tall=4.5, top=0.85), dict(tall=4.1), dict(tall=3.8), dict(tall=3.5), foot=0.6, top=0.75, hood="flat", sill=True, band="string", sash="sash_two"),
    crown=Crown(1.15, 0.65, "#2a2a2b", 0.0), shop=Shop(4.4, "wwdwde", (4, 2), colour="#ddd5bd", frame="#3b3a36", names=(("melissa", 0.3, 0.34),), pale=True), escapes=((0.16, 1.05),))

BLOOMINGDALES = Known("502-504 Broadway (Bloomingdale's)", ("502-504 Broadway Bloomingdale's SoHo from west.jpg", "502-504 Broadway Bloomingdale's SoHo from north.jpg", *JULY(66, 67)),
    wall="stone-e6dcc4", trim="#e9dfc8", frame="#a59a80", groups=(6,), pier=0.85, gap=0.5, piers="quoins",
    rows=rows(dict(tall=4.4, top=0.28, foot=0.25, posts="column_tall"), dict(tall=4.2, head="round", hood="arch key", foot=0.25, top=0.5, panel=""),
              dict(tall=3.8, top=0.28, foot=0.3, posts="column_tall", band="string"), dict(tall=3.9, head="round", hood="arch", foot=0.25, top=0.5), sash="sash_two"),
    crown=Crown(1.9, 0.6, every=0.0, posts=True), shop=Shop(5.8, "wwddww", (6,), colour="#e4dac3", frame="#c9c0ab", fascia=1.15, arches="stone-e6dcc4", pier=0.75, names=()),
    banners=(("bloomingdale's", 0.42, "#151515"),))

MAC = Known("506 Broadway", JULY(66, 67), wall="paint-eceae5", trim="#efede8", frame="#55534f", groups=(3,), pier=0.85, gap=0.7,
    rows=rows(dict(tall=4.4, head="round", hood="surround", band="string", foot=0.3), dict(tall=3.9, hood="gable", top=1.25, foot=0.6, sill=True, sash="sash_two"), sash="sash_two"),
    crown=Crown(0.75, 0.3, every=0.0, teeth=False), shop=Shop(4.5, "wdw", colour="#111112", frame="#111112", names=(("MAC", 0.65, 0.34),)), escapes=((0.3, 1.0),), escape_colour="#dedbd2")

NO_508 = Known("508 Broadway", (*JULY(66, 67), *FEBRUARY(75)), wall="stone-c9b898", trim="#bfae8f", frame="#1e2124", groups=(3,), pier=0.85, gap=0.8,
    rows=rows(dict(tall=4.4, head="round", hood="surround", foot=0.3), dict(tall=3.8, hood="flat key", band="string", top=0.8), dict(tall=3.6, hood="flat"), dict(tall=3.3), foot=0.6, top=0.65, sill=True, sash="sash_two"),
    crown=Crown(1.25, 0.65, "#3f4f4a", 0.65, top="round"), shop=Shop(4.4, "wdw", colour="#e6e3da", frame="#9a2430"), escapes=((0.62, 1.1),))

NO_510 = Known("510 Broadway", (*JULY(69), *FEBRUARY(75)), wall="stone-d0c5ab", trim="#ccc0a5", frame="#8b8471", groups=(3,), pier=0.6, gap=0.42, piers="strip",
    rows=rows(dict(tall=4.5), dict(tall=4.1), dict(tall=3.8), dict(tall=3.5), head="soft", sash="sash_two", posts="column_flat", foot=0.6, top=0.45, band="string", panel="#c6b28b"),
    crown=Crown(1.5, 0.7, "#4b4f45", 0.75, top="round", posts=True), shop=Shop(4.6, "wdw", colour="#17181a"))

# One building, of which the city's data has two halves of different height.
LAMB = Known("512-516 Broadway, left half", ("512-514 Broadway.jpg", "Broadway - panoramio (38).jpg", *JULY(69), *FEBRUARY(75)), wall="brick-a85745", trim="#b5ad97", frame="#1f3331", groups=(1, 1, 1, 1), pier=0.95, piers="ears",
    pier_colour="#bdb5a0",
    rows=rows(dict(tall=4.9, wall="stone-9d9685", piers="courses", foot=0.35, hood="", panel=""), dict(tall=4.2), dict(tall=4.0), dict(tall=3.8), dict(tall=3.7, hood="key", top=0.7),
              dict(tall=3.6, head="round", hood="arch", band="string", piers="", panel="")) , crown=Crown(1.5, 0.2, "#8f4535", 0.0, teeth=False, posts=True),
    shop=Shop(5.0, "ewdw", colour="#e9e7e1", frame="#d9d6ce", pale=True), escapes=((0.62, 1.15),))
for row in LAMB.rows[1:5]:
    row.foot, row.top, row.panel = 0.85, max(row.top, 0.25), "#aaa28d"
LAMB_RIGHT = replace(LAMB, name="512-516 Broadway, right half", shop=Shop(5.0, "wwwd", colour="#1b1e22", frame="#1b1e22"), escapes=(), banners=(("UNO de 50", 0.95, "#a31d27"),))

NO_518 = Known("518 Broadway", JULY(69, 75), wall="stone-8f8a7f", trim="#857f74", frame="#33363a", groups=(1, 2), pier=1.0, gap=0.5,
    rows=rows(dict(tall=4.3, top=0.3, foot=0.2, sash="sash_six", groups=(3,), pier=0.7, gap=0.2), dict(tall=3.9), dict(tall=3.6), dict(tall=3.4), foot=0.6, top=0.65, hood="flat", sill=True, sash="sash_one"),
    crown=Crown(1.3, 0.12, "#a39d90", 0.0, teeth=False), shop=Shop(4.3, "wdw", colour="#2e2f30"), escapes=((0.6, 1.1),))

NO_520 = Known("520-522 Broadway", (*JULY(75), *FEBRUARY(81, 210)), wall="stone-c8bda5", trim="#cbbd9f", frame="#1e2529", groups=(1, 1, 1), pier=1.55, piers="",
    rows=rows(dict(tall=4.4, foot=0.2, top=0.3, pier=0.7, sash="sash_three"), dict(tall=4.6, head="low", hood="arch key", foot=0.3, top=1.1, piers="courses", band="belt", sash="sash_bronze"),
              dict(tall=3.8, band="ledge", rail=True, groups=(3, 3, 3), gap=0.25, posts="column_round", ends=False, sash="sash_plain"),
              dict(band="string"), dict(), dict(), dict(tall=4.3, head="round", hood="arch key", top=0.75), dict(tall=3.0, groups=(3, 3, 3), gap=0.3, foot=0.7, band="belt"),
              dict(tall=3.2, groups=(3, 3, 3), gap=0.3, foot=0.8, top=0.9, band="ledge"), tall=3.9, foot=0.12, top=0.3, sash="sash_bronze"),
    crown=Crown(1.5, 0.75, "#8fa698", 1.0), shop=Shop(5.0, "wwdwwe", (5, 1), colour="#a89b80", frame="#22282b"))

PAIRS = dict(groups=(2, 2, 2), gap=0.42, pier=1.5)
ARITZIA = Known("524-528 Broadway", ("Aritzia (54024638434).jpg", "SoHo Manhattan March 2023 034.jpg", *JULY(74, 75), *FEBRUARY(81, 210)), wall="stone-c0b7a5", trim="#c9bda5", frame="#26292b", **PAIRS, piers="courses",
    rows=rows(dict(tall=4.4, groups=(1, 1, 1), pier=1.3, sash="sash_three", foot=0.2, top=0.5), dict(band="belt"), dict(band="string"), dict(), dict(), dict(), dict(), dict(head="low"), dict(tall=3.2, band="belt"),
              dict(tall=3.2), tall=3.75, foot=0.75, top=0.5, hood="key"),
    crown=Crown(1.8, 0.95, every=1.3), shop=Shop(5.4, "wdww", colour="#b9ad96", frame="#1b1d1f", fascia=0.8, pier=1.2, names=(("ARITZIA", 0.4, 0.3),), pale=True),
    banners=(("ARITZIA", 0.35, "#111111"), ("ARITZIA", 0.72, "#111111")))
ARITZIA.side = replace(ARITZIA, groups=(2,) * 10, banners=(), shop=Shop(5.4, "w" * 20, colour="#b9ad96", frame="#1b1d1f", fascia=0.8, pier=1.2),
    rows=[replace(ARITZIA.rows[0], groups=(1,) * 10), *ARITZIA.rows[1:]])

CORNER_530 = Known("530 Broadway", ("SoHo Manhattan July 2022 080.jpg", *JULY(74), *FEBRUARY(82)), wall="brick-bfb092", trim="#9c8e75", frame="#3a2b25", groups=(3,), pier=1.35, gap=0.16, piers="courses",
    rows=rows(dict(tall=4.4, head="low", groups=(1,), sash="sash_three", band="ledge", foot=0.3, top=0.6), dict(band="belt"), dict(), dict(), dict(), dict(), dict(tall=3.3), dict(tall=4.4, groups=(2,), gap=0.4, head="round", hood="arch", band="belt", foot=0.5),
              dict(tall=3.2), tall=3.85, foot=0.9, top=0.25, panel="#8f816a"),
    crown=Crown(1.7, 1.1, "#5c463c", 1.0), shop=Shop(5.2, "wdw", colour="#8d8069", frame="#2a2523", arches="stone-9c8e75", fascia=1.0, pier=0.9))
CORNER_530.side = replace(CORNER_530, groups=(3,) * 6, pier=0.9, rows=[replace(r, groups=(1,) * 6 if r.groups == (1,) else (2,) * 6 if r.groups else ()) for r in CORNER_530.rows],
    shop=Shop(5.2, "w" * 12, colour="#8d8069", frame="#2a2523", fascia=0.8, pier=0.9))
NO_532 = Known("532-534 Broadway", ("SoHo Manhattan July 2022 080.jpg", *FEBRUARY(209)), wall="stone-d9ceb2", trim="#d5cab0", frame="#2f2e2d", groups=(1, 4, 1), share=(1, 3.7, 1), pier=1.0, gap=0.55, piers="courses",
    rows=rows(dict(tall=4.5, band="ledge"), dict(band="ledge", hood="key"), dict(hood="key"), dict(), dict(band="string"), dict(tall=3.5), dict(tall=4.0, head="round", hood="arch"), dict(tall=3.1, band="string"), dict(tall=3.1),
              tall=3.8, foot=0.7, top=0.6), crown=Crown(1.5, 0.95, "#6d4a3e", 0.8), shop=Shop(5.2, "wwwdww", colour="#8f8570", frame="#2a2826"))
NO_530 = replace(NO_532, name="530-534 Broadway", split=((15.2, NO_532), (7.9, CORNER_530)), side=CORNER_530.side)

NO_536 = Known("536-538 Broadway", ("SoHo Manhattan July 2022 080.jpg", *FEBRUARY(209)), wall="stone-d8cfbd", trim="#d6cdbb", frame="#4b3229", groups=(3, 3, 3), pier=1.15, gap=0.16, piers="strip",
    rows=rows(dict(tall=4.3, band="belt", posts="column_round", gap=0.3, foot=0.3), dict(tall=4.2, posts="column_round", gap=0.3, foot=0.3), *[dict(foot=0.9, top=0.2, panel="#4b3229", wall="paint-56392f")] * 5,
              dict(tall=3.3, band="string"), dict(tall=3.3, band="belt"), tall=3.7, foot=0.6, top=0.4),
    crown=Crown(1.2, 0.9, "#7d4133", 0.7), shop=Shop(5.0, "wwdwwe", (5, 1), colour="#6c6253", frame="#2a2523"))

# --- West side, from south to north ---

NO_477 = Known("477-479 Broadway", (), wall="paint-cfc9ba", trim="#d6d0c1", frame="#3a3b3a", groups=(3, 3), pier=0.95, gap=0.4, piers="strip",
    rows=rows(dict(tall=4.3), dict(tall=4.0), dict(tall=3.8), dict(tall=3.5), head="soft", posts="column_round", band="string", foot=0.6, top=0.5, sash="sash_two", panel="#bdb7a8"),
    crown=Crown(1.5, 0.75, every=1.3), shop=Shop(4.8, "wdwwdw", colour="#cfc9ba", frame="#3a3b3a"),
    report="Iron, 1869-70, H. W. Smith & Sons. 5 storeys, 6 bays. Moulded pilasters at the ends and in the middle make two groups; columns between the windows, which have rounded lintels; "
           "ornament on the spandrels; simple cornices between the storeys; panelled frieze, and a simple cornice on curved brackets. Ground floor with pilasters, largely intact.")

NO_481 = Known("481 Broadway", (), wall="stone-b3a791", trim="#aba089", frame="#2e3031", groups=(1, 1, 1), pier=1.15,
    rows=rows(dict(tall=3.9), dict(tall=3.6), dict(tall=3.2), foot=0.7, top=0.75, sill=True, sash="sash_two"), crown=Crown(0.5, 0.1, every=0.0, teeth=False), shop=Shop(4.3, "wdw", colour="#2c2d2f"),
    report="Stone, 1855-56, architect unknown. 4 storeys, 3 bays. Cornice and window ornament removed, windows filled in, some iron left on the ground floor.")

# The photo shows the northern half. The other half is the same according to the report.
NO_483 = Known("483-485 Broadway", ("Building Broadway and Broome St 3 (6231905991).jpg",), wall="paint-dfdcd2", trim="#e6e3da", frame="#75695f", groups=(3, 3), pier=0.95, gap=0.5, piers="strip",
    rows=rows(dict(tall=4.5), dict(tall=4.2), dict(tall=3.9), dict(tall=3.7), head="soft", posts="column_round", band="belt", foot=0.2, top=0.6, sash="sash_two"),
    crown=Crown(1.5, 0.8, every=2.6, posts=True), shop=Shop(4.9, "wwdwwe", (5, 1), colour="#d9d5ca", frame="#8b8a85", pale=True),
    report="Iron, 1869-70, Robert Mook. 5 storeys, 6 bays. Panelled pilasters at the ends and in the middle make two groups of three; simple round columns between the windows; sparse ornament; "
           "cornice with modillions on scrolled brackets, and urns above it over the pilasters. Ground floor altered.")

SILK = Known("487 Broadway (451 Broome Street)", ("451 Broome Street from north.jpg", "451 Broome Street top from Broadway.jpg", *JULY(62)), wall="stone-d6ccb8", trim="#d2c8b4", frame="#2f4a45", groups=(3,), pier=1.75, gap=0.22, piers="",
    rows=rows(dict(tall=4.2, groups=(1,), sash="sash_three", piers="courses", foot=0.3), dict(piers="courses", band="belt"), dict(piers="courses"), dict(band="ledge"), dict(), dict(), dict(), dict(), dict(tall=4.3, head="round", groups=(1,), hood="arch", sash="sash_three", top=0.7),
              dict(tall=3.0, band="belt"), dict(tall=4.0, head="round", hood="arch", gap=0.5), tall=3.7, foot=0.8, top=0.25, panel="#bfb49c"),
    crown=Crown(2.1, 1.3, "#5d8576", 0.9), shop=Shop(4.8, "wdw", colour="#8d8777", frame="#2f4a45", pier=0.9))
SILK.side = replace(SILK, groups=(3,) * 9, pier=1.3, rows=[replace(r, groups=(1,) * 9 if r.groups == (1,) else ()) for r in SILK.rows], shop=Shop(4.8, "w" * 18, colour="#8d8777", frame="#2f4a45", pier=0.9))

CAFE = Known("489 Broadway (442-444 Broome Street)", ("Broadway and Broome St (6240451354).jpg",), wall="paint-d9d8d2", trim="#d9d8d2", frame="#33302c", groups=(2,), pier=0.8, gap=0.8,
    rows=rows(*[dict()] * 4, tall=3.6, foot=0.7, top=0.7, hood="flat", sill=True, sash="sash_two"), crown=Crown(1.2, 0.7, "#242322", 0.8),
    shop=Shop(4.2, "wd", colour="#262220", names=(("SOHO CAFE", 0.5, 0.27),), cloth="#a3202a"))
CAFE.side = replace(CAFE, wall="brick-905442", trim="#8d7b68", groups=(1,) * 10, pier=1.75, shop=Shop(4.2, "wwwwwwwwwwwe", colour="#262220", cloth="#a3202a"))

NEW_ERA = Known("491-493 Broadway", ("Broadway and Broome St (6240451354).jpg", "495 Broadway (6239939607).jpg", *FEBRUARY(70)), wall="stone-c1ad90", trim="#bda98c", frame="#2c2b2a", groups=(1, 1, 1), share=(1, 1.9, 1), pier=1.1, piers="courses",
    rows=rows(dict(tall=4.3, sash="sash_pair", band="ledge"), dict(tall=4.0, hood="key", band="belt"), dict(band="belt"), *[dict()] * 4, dict(head="low", hood="key"), dict(tall=3.3, band="belt"), dict(tall=3.2, hood="flat", top=0.8), tall=3.7, foot=0.7, top=0.6, sash="sash_pair"),
    crown=Crown(1.9, 0.9, "#64887a", 1.5, posts=True), shop=Shop(5.0, "wdww", colour="#24272a"))

COPPER = "#74a390"
NO_495 = Known("495-497 Broadway (New Era Building)", ("495 Broadway.jpg", "495 Broadway (6239939607).jpg", "New Era Building 491 Broadway (4674886966).jpg", "Broadway and Broome St (6240451354).jpg"),
    wall="brick-d9ccb0", trim="#e6dcc3", frame="#2b2724", groups=(1, 1, 1), pier=1.35, piers="ears", pier_colour="#b89b6a",
    rows=rows(dict(tall=4.3), dict(), dict(), dict(), dict(tall=4.0, head="round", hood="arch", wall="stone-e2d8bf", piers="", sash="sash_three", top=0.9, band="string"),
              dict(tall=2.9, wall="paint-74a390", piers="", panel="", sash="sash_pair", foot=0.4, top=0.5, hood="", band="ledge"), dict(tall=2.8, wall="paint-74a390", piers="", panel="", pier=2.0, sash="sash_one", foot=0.6, top=0.6),
              tall=4.0, foot=0.85, top=0.2, panel="#e8dfc8", sash="sash_grid"),
    crown=Crown(1.3, 0.8, COPPER, 0.0, top="gable"), shop=Shop(4.8, "wdwwe", (4, 1), colour="#dcd2ba", frame="#2e2c2a", arches="stone-e2d8bf", fascia=1.0, pier=0.6, cloth="#1c2638"))

NO_499 = Known("499 Broadway", ("495 Broadway.jpg", *FEBRUARY(72, 73)), wall="stone-c6b88c", trim="#bfb082", frame="#33343a", groups=(1, 1, 1), pier=0.68,
    rows=rows(dict(tall=3.9, top=0.8), dict(tall=3.3), dict(tall=3.0), foot=0.55, top=0.65, hood="flat", sill=True, sash="sash_six"), crown=Crown(0.95, 0.6, "#2e2723", 0.9),
    shop=Shop(3.8, "wd", colour="#28282a"), escapes=((0.4, 1.0),))

MODERN = Known("72 Mercer Street (501 Broadway)", ("Broadway and Broome St (6240451354).jpg", "503-511 Broadway from north.jpg", *FEBRUARY(72, 73)), wall="stone-ddd6c6", trim="#33373c", frame="#3a3e44", groups=(4,), pier=0.8, gap=0.14,
    rows=rows(*[dict()] * 5, dict(wall="paint-33373c"), tall=4.3, foot=0.35, top=0.3, sash="sash_bronze", ends=False, band="string"), crown=Crown(0.7, 0.3, every=0.0, teeth=False),
    shop=Shop(5.2, "wdw", colour="#ddd6c6", frame="#3a3e44", columns=False, pier=0.8, pale=True))

IRON_503 = Known("503-511 Broadway", ("503-511 Broadway from south.jpg", "503-511 Broadway from north.jpg", *JULY(68, 71), *FEBRUARY(74, 76, 77)), wall="paint-c8c3b6", trim="#d9d5c9", frame="#b3a67e", groups=(6, 6, 3), pier=0.95, gap=0.42, piers="strip",
    rows=rows(dict(tall=4.6), dict(tall=4.2), dict(tall=3.9), dict(tall=3.7), foot=0.35, top=0.5, posts="column_round", band="belt", ends=False, sash="sash_one"),
    crown=Crown(1.7, 0.75, "#dedbd1", 0.62, posts=True), shop=Shop(5.2, "wdwwwwwwdwwwwww", (6, 9), colour="#232426", frame="#1d1e20", fascia=1.1, names=(("PACSUN", 0.2, 0.5), ("ZARA", 0.62, 0.5))))

GREEN = "#6f9382"
WARNER = Known("513-519 Broadway", ("513-517 Broadway.jpg", "Broadway - panoramio (3).jpg", *JULY(70, 72, 73, 76), *FEBRUARY(78, 79)), wall="brick-b06a54", trim="#a06a55", frame="#4d6f5f", post_colour="#6f9382", groups=(4, 5, 4), pier=1.25, gap=0.5, piers="panels",
    rows=rows(dict(tall=4.4, band="ledge"), dict(tall=4.1, band="string"), dict(tall=3.9, band="string"), dict(tall=3.7, band="string"), dict(tall=3.3, posts="", band="belt", foot=0.6, top=0.5, gap=0.7), foot=0.55, top=0.4, posts="column_flat", sash="sash_one"),
    crown=Crown(1.3, 0.45, "#a5614b", 0.0, top="gables"), shop=Shop(5.0, "wdwwewwdwwwdw", (4, 5, 4), colour=GREEN, frame="#3f6a58"), escapes=((0.36, 1.1), (0.68, 1.1)))

ST_NICHOLAS = Known("521 Broadway (St. Nicholas Hotel)", ("521-523 Broadway St. Nicholas Hotel.jpg", "Broadway - panoramio (3).jpg", *JULY(76), *FEBRUARY(80)), wall="stone-b9a095", trim="#b0978c", frame="#5f4a40", groups=(1, 1, 1), pier=1.15,
    rows=rows(dict(tall=4.1), dict(tall=3.9), dict(tall=3.6), dict(tall=3.3), foot=0.6, top=0.75, hood="surround flat", sill=True, sash="sash_two"),
    crown=Crown(1.15, 0.85, "#3a3634", 2.0, teeth=False), shop=Shop(4.4, "wdw", colour="#e8e6e0", frame="#dcdad4", names=(("CALZEDONIA", 0.3, 0.24), ("intimissimi", 0.74, 0.26)), pale=True), escapes=((0.62, 1.15),))
NO_523 = Known("523 Broadway (St. Nicholas Hotel)", ("521-523 Broadway St. Nicholas Hotel.jpg", "Broadway - panoramio (3).jpg", *FEBRUARY(80)), wall="stone-a9a594", trim="#a29e8e", frame="#3b3d3c", groups=(1, 1, 1), pier=1.05,
    rows=rows(dict(tall=4.1), dict(tall=3.9), dict(tall=3.6), dict(tall=3.3), foot=0.6, top=0.8, sill=True, sash="sash_two"),
    crown=Crown(1.15, 0.85, "#3a3634", 2.0, teeth=False), shop=Shop(4.4, "ewdw", (1, 3), colour="#1c1d1f", names=(("Lady Foot Locker", 0.65, 0.28),)), escapes=((0.62, 1.1),))

NO_525 = Known("525-527 Broadway", ("521-523 Broadway St. Nicholas Hotel.jpg", *JULY(73, 74), *FEBRUARY(80)), wall="brick-8a5d4c", trim="#cfc6b2", frame="#4a3b32", groups=(1,) * 5, pier=1.35, piers="",
    rows=rows(dict(tall=4.0, band="ledge"), *[dict()] * 5, dict(band="string"), tall=3.7, foot=0.8, top=0.6, sill=True, sash="sash_six"), crown=Crown(1.3, 0.3, "#a8816c", 0.0, teeth=False),
    shop=Shop(4.8, "wwdwww", colour="#3a3634", frame="#26282a"))
NO_525.side = replace(NO_525, groups=(1,) * 10, shop=Shop(4.8, "w" * 12, colour="#3a3634", frame="#26282a"))

# The city's data still has the height of the two-storey building that was here before. The six storeys are in the photos; 26.5 m is a guess from them.
NO_529 = Known("529-533 Broadway", JULY(74, 80, 81), wall="stone-a08a73", trim="#96806a", frame="#2b2e2e", groups=(1,) * 7, pier=0.55, piers="",
    rows=rows(dict(tall=5.0), dict(tall=4.6), dict(tall=4.2), dict(tall=3.9), dict(tall=3.6, wall="paint-3a3d3e"), foot=0.6, top=0.3, band="ledge", sash="sash_plain", panel="#8b8f8a"),
    crown=Crown(0.8, 1.15, "#2c2b2a", 0.0, teeth=False), shop=Shop(5.6, "wwdwww", colour="#2b2a28", frame="#2b2e2e", columns=False, pier=0.4), height=26.5)
NO_529.side = replace(NO_529, groups=(1,) * 22, shop=Shop(5.6, "w" * 18, colour="#2b2a28", frame="#2b2e2e", columns=False, pier=0.4))

NO_535 = Known("535 Broadway", ("537 & 541 Broadway.jpg",), wall="stone-c4a596", trim="#bfa091", frame="#4b4643", groups=(1, 1, 1), pier=1.05,
    rows=rows(dict(tall=4.0), *[dict()] * 3, tall=3.5, foot=0.6, top=0.75, hood="flat", sill=True, sash="sash_two"), crown=Crown(1.1, 0.7, "#6d5c55", 1.0), shop=Shop(4.3, "wdw", colour="#e3e0d8", frame="#3a3b3c", pale=True))

METTAM = Known("537-539 Broadway", ("537 & 541 Broadway.jpg", *FEBRUARY(208)), wall="paint-d3d0c8", trim="#d8d5cd", frame="#7e7c76", groups=(4,), pier=0.75, gap=0.42, piers="strip",
    rows=rows(dict(tall=4.5, rail=True, foot=0.3), dict(tall=4.2), dict(tall=4.0), dict(tall=3.7), head="soft", posts="column_round", band="belt", foot=0.25, top=0.5, sash="sash_two"),
    crown=Crown(1.4, 0.7, every=1.2, top="round", posts=True), shop=Shop(5.0, "ewdw", (1, 3), colour="#c2bfb7", frame="#6d6b66", names=(("GUESS", 0.55, 0.36),), cloth="#b5213a", pale=True))
NO_541 = replace(METTAM, name="541 Broadway", wall="paint-77736d", trim="#7d7973", frame="#4c4945", shop=Shop(5.0, "wdwe", (3, 1), colour="#6f6b65", frame="#4c4945", names=(("LACOSTE", 0.45, 0.3),), cloth="#17191f"))

FRONTS = {
    "1079887": TOPSHOP, "1079135": NO_484, "1079892": BANK, "1007227": HAUGHWOUT, "1007228": NO_494, "1007229": NO_496, "1007230": NO_498, "1079922": BLOOMINGDALES, "1007231": MAC, "1007242": NO_508,
    "1007233": NO_510, "1007234": LAMB_RIGHT, "1007235": LAMB, "1007236": NO_518, "1007237": NO_520, "1007238": ARITZIA, "1007560": NO_530, "1007561": NO_536,
    "1007050": NO_477, "1007049": NO_481, "1007048": NO_483, "1007047": SILK, "1007254": CAFE, "1007253": NEW_ERA, "1007252": NO_495, "1079928": NO_499, "1087558": MODERN, "1007251": IRON_503, "1083498": WARNER, "1007250": ST_NICHOLAS, "1007249": NO_523,
    "1007248": NO_525, "1007583": NO_529, "1007582": NO_535, "1007581": METTAM, "1007580": NO_541,
}


def of(building):
    """The description of a building from the city's data, or None."""
    return FRONTS.get(building.id.split("-")[0])


def correct(buildings):
    """Heights that the photos show to be wrong."""
    for building in buildings:
        found = of(building)
        if found and found.height:
            building.height = found.height


def photos():
    """All photos that were looked at for the fronts."""
    found = set()
    for front in FRONTS.values():
        for one in (front, *(part for _, part in front.split)):
            found |= {*one.photos}
    return sorted(found)
