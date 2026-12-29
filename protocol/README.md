# Bridge protocol

How a game mod talks to the bridge: a TCP connection to `127.0.0.1`, port 47800 unless changed, with one JSON object
per line (UTF-8, ending in `\n`). Any number of mods can connect. This works the same from C#, C++ or Lua.

The files in `samples/` are read by the tests of the bridge and of the mods. Add to them when the protocol changes.

## Bridge to game: readings, 10 times a second

```json
{"t":1735249200123,"speed_mps":1.61,"distance_m":42,"incline_pct":2,"source":"ifit","belt_moving":true,"stale":false,"can_incline":false}
```

| Field | Meaning |
|---|---|
| `t` | When it was sent, in milliseconds since 1970 |
| `speed_mps` | Smoothed belt speed in m/s. 0 as soon as the belt stops |
| `distance_m` | The treadmill's own counter in metres, or null. Goes back to 0 with a new treadmill session |
| `incline_pct` | The treadmill's incline, or null |
| `source` | What kind of treadmill |
| `belt_moving` | Whether the speed is above 0 |
| `stale` | There is no recent reading: **stop the character** |
| `can_incline` | Requests for the incline are accepted |

A mod must also stop the character when the connection closes, or no line arrives for 2 seconds. It should then try to
connect again every second. Ignore fields you do not know.

## Game to bridge: the incline

Only if `can_incline` is true:

```json
{"cmd":"set_incline","pct":2.0}
```

`"pct":null` puts the treadmill back. The bridge clamps the value to the user's limits, raises it by at most 2% at a time
and at most every 10 seconds, only while the belt is moving, and puts it back 10 seconds after the game disappears.
Ask again if it is still needed: requests are forgotten after 10 seconds.

**Nothing else is accepted.** There is no way to set the speed or to start or stop the belt, and there must never be one.
Whoever sends anything else is disconnected.
