# Real places (prototype)

Walk or run through the real Paris and New York in your browser, seen from a drone that follows you at the belt's pace.
A throwaway experiment, to find out whether Google's 3D cities look good enough to build a proper app on.

```
treadmill --Bluetooth--> bridge --local connection--> server.cs --> page (CesiumJS, Google Photorealistic 3D Tiles)
```

## Run it

1. Make an account at [Cesium ion](https://ion.cesium.com/) and copy its token. Or use a Google Maps key with the Map Tiles API enabled.
2. Start the bridge: `bridge\start.ps1 --sim` pretends to be a treadmill; without `--sim` it connects to the real one.
3. In another window: `prototypes\real-places\start.ps1`. Paste the token in the page. It is kept in that browser only.

Needs the .NET 10 SDK or later, and an internet connection. There is also a flat map that needs no token.

## What it does not do

- It only reads the bridge: no incline, no recording. `server.cs` never sends the bridge anything.
- Stopping it stops neither the bridge nor the belt.

## Good to know

- The routes in `web/routes` come from OpenStreetMap (© OpenStreetMap contributors, ODbL). Any GPX track or route works too.
- The ground's height is measured in the 3D city while walking, and not stored. A low value of those nearby is used, as some hit treetops.
- Keep the attribution at the bottom of the map: Google and Cesium require it.
- Tests, without a browser: `node --test prototypes/real-places/tests/`
