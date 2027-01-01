# Sources

Every dataset and asset, with its licence. Nothing else may be used. Checked on 2027-01-01.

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
> projected to metres, cleaned and simplified. Façades, shops and most street furniture are invented.

**Units.** Downloads are in degrees (WGS 84). Heights and lengths are in US survey feet, elevations above NAVD 88
([footprints](https://github.com/CityOfNewYork/nyc-geo-metadata/blob/master/Metadata/Metadata_BuildingFootprints.md),
[planimetrics](https://github.com/CityOfNewYork/nyc-planimetrics/blob/master/Capture_Rules.md)). `height_roof` is above the building's own `ground_elevation`, not
above the sea. For older buildings the datum of `ground_elevation` is not certain. Areas and lengths in the files are not used.

## Materials and software

| What | Licence | Note |
|---|---|---|
| Materials from [ambientCG](https://docs.ambientcg.com/license/) | CC0 1.0 | [Road012B](https://ambientcg.com/a/Road012B), [Concrete042A](https://ambientcg.com/a/Concrete042A), [Bricks074](https://ambientcg.com/a/Bricks074), [PaintedPlaster017](https://ambientcg.com/a/PaintedPlaster017), [Plaster003](https://ambientcg.com/a/Plaster003), [Granite005B](https://ambientcg.com/a/Granite005B), [Bark001](https://ambientcg.com/a/Bark001), [WoodFloor040](https://ambientcg.com/a/WoodFloor040). Downloaded when the city is made, not kept in this repo |
| [Google Fonts](https://github.com/google/fonts/tree/main/ofl): Playfair Display, Bebas Neue, Josefin Sans, Cormorant Garamond, Pacifico | SIL Open Font License 1.1 | Only to draw the shop signs as a picture. The fonts themselves are not passed on |
| [three.js](https://github.com/mrdoob/three.js/blob/dev/LICENSE) | MIT | The viewer |
| Kit of parts, leaves, road paint, sky | Our own | Made by our scripts in `kit`, `generator/city/materials.py` and `web/looks.js`. What Blender makes is not under Blender's GPL |

The shop names are invented, and no façade copies a real one. [Poly Haven](https://polyhaven.com/license) is CC0 too, but nothing of it is used yet.

## Looked at and not used

- **OpenStreetMap**: ODbL. A published database made with it must be shared alike, and mixing it with the city's data invites that. The city's
  own data covers all we need, so the question does not arise.
- **USGS elevation**: public domain, so it is free to use if the spot heights ever turn out too coarse.
- **[TUM's New York model](https://www.asg.ed.tum.de/gis/projekte/new-york-city-3d/)**: its streets lie at height 0, and the city's own layers are simpler to read. Its terms were not checked.
- **2015 street tree census**: older than the forestry points.
- **Mapillary, Panoramax**: Mapillary is CC BY-SA; Panoramax depends on the server (IGN's is under Etalab 2.0, OpenStreetMap France's CC BY-SA). Not used so far.
