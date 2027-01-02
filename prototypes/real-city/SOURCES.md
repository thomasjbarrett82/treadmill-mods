# Sources

Every dataset, photo and asset, with its licence. Nothing else may be used. Checked on 2027-01-01, the photos on 2027-01-02.

Nothing here comes from Google Maps, Street View or the 3D tiles.

## New York City open data

All from [NYC Open Data](https://data.cityofnewyork.us). "Updated" is the version checked; the program that downloads the data
writes the version and download date of what it really got to `cache/sources.json`. They go into the generated tiles too, and the page's credits show them.
The planimetric layers (roadbed, sidewalk, elevation) were uploaded in 2024, but show Manhattan as photographed in March 2022.

| Dataset | ID | Updated | Used for |
|---|---|---|---|
| [Building footprints](https://data.cityofnewyork.us/d/5zhs-2jue) | `5zhs-2jue` | 2026-12-29 | Outline, roof height, ground level, year |
| [PLUTO](https://data.cityofnewyork.us/d/64uk-42ks) 26v3 | `64uk-42ks` | 2026-11-23 | Floors, year, class, address, per tax lot |
| [Roadbed](https://data.cityofnewyork.us/d/i36f-5ih7) | `i36f-5ih7` | 2024-04-24 | Road surface |
| [Sidewalk](https://data.cityofnewyork.us/d/52n9-sdep) | `52n9-sdep` | 2024-04-24 | Sidewalks, one polygon per block; its outer edge is the curb |
| [Elevation points](https://data.cityofnewyork.us/d/9uxf-ng6q) | `9uxf-ng6q` | 2024-04-24 | Terrain: heights at street centres (`sub_code` 300000) |
| [Forestry tree points](https://data.cityofnewyork.us/d/hn5i-inap) | `hn5i-inap` | 2026-12-24 | Street trees: place, species, trunk |
| [Hydrants](https://data.cityofnewyork.us/d/5bgh-vtsn) | `5bgh-vtsn` | 2025-12-18 | Hydrants |

**Terms.** The datasets carry no licence label. Our reading, not a lawyer's, is that we may use them, change them and publish the result:

- The city's law says that public data sets "shall be made available without any registration requirement, license requirement or
  restrictions on their use". The city may require whoever passes the data on, or makes an application with it, to name the source and version
  and describe the changes ([Administrative Code § 23-502 d](https://nyc-laws.readthedocs.io/en/latest/nycadmincode/t23/c05/), an unofficial copy).
- The [portal's own terms](https://data.cityofnewyork.us/stories/s/Terms-of-Use/k9k7-3cje) speak to "application developers who obtain City data". They restrict
  nothing and give no warranty.

Against it:

- That law tells the city how to publish. It is not a licence to us, and it leaves out "materials subject to copyright" (§ 23-501 g).
- The portal's terms also make users agree to the [general NYC.gov terms](https://www.nyc.gov/main/terms-of-use), which reserve all rights to "items and materials" on NYC.gov
  and do not mention data sets.
- The [FAQ](https://www.nyc.gov/opendata/get-started/FAQs) refuses programs, so it is unread. A search result quotes it as "There are no restrictions on the use of
  Open Data. Refer to Terms of Use for more information."

That is enough for a prototype on the user's own PC. **Before publishing generated tiles, a person should read the last two pages.**

We always give this credit, and the generator writes each dataset's version and download date into the tiles:

> Contains data from NYC Open Data (Office of Technology and Innovation, City Planning, Parks, Environmental Protection), changed:
> projected to metres, cleaned and simplified. The fronts between Broome and Spring Street were modelled after photos from Wikimedia Commons, listed here with their
> authors and licences; the shops are of different years. Other fronts, the insides of shops and most street furniture are invented.

**Units.** Downloads are in degrees (WGS 84). Heights and lengths are in US survey feet, elevations above NAVD 88
([footprints](https://github.com/CityOfNewYork/nyc-geo-metadata/blob/master/Metadata/Metadata_BuildingFootprints.md),
[planimetrics](https://github.com/CityOfNewYork/nyc-planimetrics/blob/master/Capture_Rules.md)). `height_roof` is above the building's own `ground_elevation`, not
above the sea. For older buildings the datum of `ground_elevation` is not certain. Areas and lengths in the files are not used.

## Photos

The real fronts in `generator/city/known.py` were described by eye from these photos. No photo, or part of one, is in the repo or in the generated city: only numbers of windows and
floors, shapes, colours and shop names were taken from them. `generator/photos.json` has the same list for the page's credits; a test checks that no photo is missing from either.

| Photographer | Licence | Photos on Wikimedia Commons, and the year taken |
|---|---|---|
| Beyond My Ken | [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/) | [451 Broome Street from north](https://commons.wikimedia.org/wiki/File:451_Broome_Street_from_north.jpg) (2012), [451 Broome Street top from Broadway](https://commons.wikimedia.org/wiki/File:451_Broome_Street_top_from_Broadway.jpg) (2011), [478 Broadway](https://commons.wikimedia.org/wiki/File:478_Broadway.jpg) (2011), [486 Broadway](https://commons.wikimedia.org/wiki/File:486_Broadway.jpg) (2011), [495 Broadway](https://commons.wikimedia.org/wiki/File:495_Broadway.jpg) (2011), [502-504 Broadway Bloomingdale's SoHo from north](https://commons.wikimedia.org/wiki/File:502-504_Broadway_Bloomingdale%27s_SoHo_from_north.jpg) (2011), [502-504 Broadway Bloomingdale's SoHo from west](https://commons.wikimedia.org/wiki/File:502-504_Broadway_Bloomingdale%27s_SoHo_from_west.jpg) (2011), [503-511 Broadway from north](https://commons.wikimedia.org/wiki/File:503-511_Broadway_from_north.jpg) (2011), [503-511 Broadway from south](https://commons.wikimedia.org/wiki/File:503-511_Broadway_from_south.jpg) (2011), [512-514 Broadway](https://commons.wikimedia.org/wiki/File:512-514_Broadway.jpg) (2011), [513-517 Broadway](https://commons.wikimedia.org/wiki/File:513-517_Broadway.jpg) (2011), [521-523 Broadway St. Nicholas Hotel](https://commons.wikimedia.org/wiki/File:521-523_Broadway_St._Nicholas_Hotel.jpg) (2012), [537 & 541 Broadway](https://commons.wikimedia.org/wiki/File:537_%26_541_Broadway.jpg) (2012), [Haughwout Building from west](https://commons.wikimedia.org/wiki/File:Haughwout_Building_from_west.jpg) (2011) |
| Elvis Boaventura | [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/) | [Broadway - panoramio (3)](https://commons.wikimedia.org/wiki/File:Broadway_-_panoramio_%283%29.jpg) (2011) |
| Kidfly182 | [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/) | [SoHo Manhattan February 2023 068](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_068.jpg) (2023), [SoHo Manhattan February 2023 069](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_069.jpg) (2023), [SoHo Manhattan February 2023 070](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_070.jpg) (2023), [SoHo Manhattan February 2023 071](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_071.jpg) (2023), [SoHo Manhattan February 2023 072](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_072.jpg) (2023), [SoHo Manhattan February 2023 073](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_073.jpg) (2023), [SoHo Manhattan February 2023 074](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_074.jpg) (2023), [SoHo Manhattan February 2023 075](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_075.jpg) (2023), [SoHo Manhattan February 2023 076](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_076.jpg) (2023), [SoHo Manhattan February 2023 077](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_077.jpg) (2023), [SoHo Manhattan February 2023 078](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_078.jpg) (2023), [SoHo Manhattan February 2023 079](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_079.jpg) (2023), [SoHo Manhattan February 2023 080](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_080.jpg) (2023), [SoHo Manhattan February 2023 081](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_081.jpg) (2023), [SoHo Manhattan February 2023 082](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_082.jpg) (2023), [SoHo Manhattan February 2023 208](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_208.jpg) (2023), [SoHo Manhattan February 2023 209](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_209.jpg) (2023), [SoHo Manhattan February 2023 210](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_February_2023_210.jpg) (2023), [SoHo Manhattan July 2022 062](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_062.jpg) (2022), [SoHo Manhattan July 2022 063](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_063.jpg) (2022), [SoHo Manhattan July 2022 064](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_064.jpg) (2022), [SoHo Manhattan July 2022 065](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_065.jpg) (2022), [SoHo Manhattan July 2022 066](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_066.jpg) (2022), [SoHo Manhattan July 2022 067](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_067.jpg) (2022), [SoHo Manhattan July 2022 068](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_068.jpg) (2022), [SoHo Manhattan July 2022 069](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_069.jpg) (2022), [SoHo Manhattan July 2022 070](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_070.jpg) (2022), [SoHo Manhattan July 2022 071](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_071.jpg) (2022), [SoHo Manhattan July 2022 072](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_072.jpg) (2022), [SoHo Manhattan July 2022 073](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_073.jpg) (2022), [SoHo Manhattan July 2022 074](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_074.jpg) (2022), [SoHo Manhattan July 2022 075](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_075.jpg) (2022), [SoHo Manhattan July 2022 076](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_076.jpg) (2022), [SoHo Manhattan July 2022 080](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_080.jpg) (2022), [SoHo Manhattan July 2022 081](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_July_2022_081.jpg) (2022), [SoHo Manhattan March 2023 034](https://commons.wikimedia.org/wiki/File:SoHo_Manhattan_March_2023_034.jpg) (2023) |
| Tony Hisgett from Birmingham, UK | [CC BY 2.0](https://creativecommons.org/licenses/by/2.0/) | [495 Broadway (6239939607)](https://commons.wikimedia.org/wiki/File:495_Broadway_%286239939607%29.jpg) (2011), [Broadway and Broome St (6240451354)](https://commons.wikimedia.org/wiki/File:Broadway_and_Broome_St_%286240451354%29.jpg) (2011), [Cast Iron Haughwout Building (4683172769)](https://commons.wikimedia.org/wiki/File:Cast_Iron_Haughwout_Building_%284683172769%29.jpg) (2010), [New Era Building 491 Broadway (4674886966)](https://commons.wikimedia.org/wiki/File:New_Era_Building_491_Broadway_%284674886966%29.jpg) (2010), [Building Broadway and Broome St 3 (6231905991)](https://commons.wikimedia.org/wiki/File:Building_Broadway_and_Broome_St_3_%286231905991%29.jpg) (2011) |
| ajay_suresh | [CC BY 2.0](https://creativecommons.org/licenses/by/2.0/) | [Aritzia (54024638434)](https://commons.wikimedia.org/wiki/File:Aritzia_%2854024638434%29.jpg) (2024) |
| qwesy qwesy | [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/) | [Broadway - panoramio (38)](https://commons.wikimedia.org/wiki/File:Broadway_-_panoramio_%2838%29.jpg) (2015) |

**Terms.** Most are CC BY-SA 4.0: whoever shares something *adapted* from such a photo must name its author and share it under the same licence. Whether a model made by looking at a photo is
adapted from it is a legal question that we have not settled. So we take the careful side: the credits are always shown, and **if the generated fronts or `known.py` are ever published, do so under CC BY-SA 4.0**,
or have someone qualified decide otherwise. Using them privately asks for nothing.

The shop names are trademarks of their owners. They are set in ordinary open fonts, without logos, only to show what was there. Have that looked at too before publishing.

**Without a photo.** 477-479 and 481 Broadway, and the southern half of 483-485, are made from the words of the
[SoHo-Cast Iron Historic District Designation Report](https://s-media.nyc.gov/agencies/lpc/lp/0768.pdf) (LP-0768, 1973, Landmarks Preservation Commission). Only facts were taken: storeys, bays, materials and
what ornament there is. Its photos were not used.

**Where to look.** `generator/find_photos.py` asks Commons, then [Openverse](https://api.openverse.org/v1/), then the city's [landmark records](https://data.cityofnewyork.us/d/gpmc-yuvp), and lists what has a usable licence.
Openverse searches Flickr and others and needs no key, but soon allows no more for the day: this happened after about 25 searches on 2027-01-02. What it and the script say about a licence must be checked on the photo's own page.
Commons has few photos under the address of a building: the one of 483-485 was found by its place, in a photo of the building next to it.

Commons asks programs to go slowly: `geosearch` finds photos by place, and a few seconds between downloads avoids its limits. Look at each photo's own licence, since they differ.

## Materials and software

| What | Licence | Note |
|---|---|---|
| Materials from [ambientCG](https://docs.ambientcg.com/license/) | CC0 1.0 | [Road012B](https://ambientcg.com/a/Road012B), [Concrete042A](https://ambientcg.com/a/Concrete042A), [Bricks074](https://ambientcg.com/a/Bricks074), [PaintedPlaster017](https://ambientcg.com/a/PaintedPlaster017), [Plaster003](https://ambientcg.com/a/Plaster003), [Granite005B](https://ambientcg.com/a/Granite005B), [Bark001](https://ambientcg.com/a/Bark001), [WoodFloor040](https://ambientcg.com/a/WoodFloor040). Downloaded when the city is made, not kept in this repo |
| [Google Fonts](https://github.com/google/fonts/tree/main/ofl): Playfair Display, Bebas Neue, Josefin Sans, Cormorant Garamond, Pacifico, Inter | SIL Open Font License 1.1 | Only to draw the shop signs as a picture. The fonts themselves are not passed on |
| [three.js](https://github.com/mrdoob/three.js/blob/dev/LICENSE) | MIT | The viewer |
| Kit of parts, leaves, road paint, sky | Our own | Made by our scripts in `kit`, `generator/city/materials.py` and `web/looks.js`. What Blender makes is not under Blender's GPL |

Shop names outside the real fronts are invented. [Poly Haven](https://polyhaven.com/license) is CC0 too, but nothing of it is used yet.

## Looked at and not used

- **OpenStreetMap**: ODbL. A published database made with it must be shared alike, and mixing it with the city's data invites that. The city's
  own data covers all we need, so the question does not arise.
- **USGS elevation**: public domain, so it is free to use if the spot heights ever turn out too coarse.
- **[TUM's New York model](https://www.asg.ed.tum.de/gis/projekte/new-york-city-3d/)**: its streets lie at height 0, and the city's own layers are simpler to read. Its terms were not checked.
- **2015 street tree census**: older than the forestry points.
- **Mapillary**: CC BY-SA, and its API needs an access token, so what it has here is unknown. Its terms also limit extraction. A further place to look if the search finds nothing.
- **Panoramax**: no photos of this stretch on 2027-01-02.
- **KartaView**: a few photos of this stretch, from 2018 to 2024, but they could not be downloaded.
- **The city's own panoramas** (Cyclomedia): no sign that they are open.
