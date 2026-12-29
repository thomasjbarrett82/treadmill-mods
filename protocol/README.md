# Bridge protocol

How a game mod talks to the bridge: a TCP connection to `127.0.0.1`, port 47800 unless changed, with one JSON object
per line (UTF-8, ending in `\n`). Any number of mods can connect. This works the same from C#, C++ or Lua.

The files in `samples/` are read by the tests of the bridge and of the mods. Add to them when the protocol changes.

## Bridge to game: readings, 10 times a second

```json
{"t":1735249200123,"speed_mps":1.61,"distance_m":42,"incline_pct":2,"source":"ifit","belt_moving":true,"stale":false,"can_incline":false,"status":"connected","session_m":812.5,"session_s":340.2,"recording":true,"slope_pct":2.75,"practice_pct":null,"notice":""}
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
| `can_incline` | The bridge may tilt the treadmill |
| `status` | For people to read: `starting`, `connecting`, `connected`, `reconnecting`, `crashed`, or starting with `simulated` |
| `session_m`, `session_s` | Distance and moving time of the session, or null without one |
| `recording` | The session is being recorded |
| `slope_pct` | The game's slope, smoothed |
| `practice_pct` | The incline that practice mode would have set, or null |
| `notice` | Something to show the player, or `""`. Repeated for 5 seconds; show it once |

A mod must also stop the character when the connection closes, or no line arrives for 2 seconds. It should then try to
connect again every second. Ignore fields you do not know.

## Game to bridge

The bridge counts, records and follows slopes; a mod only says what happens in the game. A **session** is one walk, from
when the player starts following the treadmill until they stop.

```json
{"cmd":"begin_session","id":"5b1c","record":true,"origin_lat":-19.1,"origin_long":-169.8}
{"cmd":"move","x":1988.2,"y":3739.3,"z":32.1,"slope_pct":2.5}
{"cmd":"incline","mode":"on","strength":1,"min_pct":0,"max_pct":6}
{"cmd":"end_lap"}
{"cmd":"discard_activity"}
{"cmd":"end_session"}
```

| Message | Meaning |
|---|---|
| `begin_session` | `id`: any text of up to 64 characters, new for each walk. After a lost connection send the same one again, and the session goes on; if `record` is now false, its recording is discarded. `record`: save it as FIT and TCX. `origin_lat`, `origin_long` (optional): where on Earth the map's 0, 0 is |
| `move` | About 10 times a second during a session, also while standing. In metres: `x` east, `y` north, `z` up. `slope_pct`: of the ground ahead, or null if it is unknown or the treadmill is not moving the character |
| `incline` | What the player wants; applies until changed. `mode`: `off`, `practice` (only shows it) or `on`. Optional: `strength` (0 to 2, multiplies the slope) and limits |
| `end_lap` | Begins a new lap in the recording, such as after a course |
| `discard_activity` | Deletes the recording. The session goes on without one |
| `end_session` | Saves the recording if it has a minute of movement, and puts the incline back |

With `incline` on, the treadmill follows the slope during a session: 0.5 to 2% at a time, at most every 10 seconds,
only while the belt is moving and a `slope_pct` came in the last 2 seconds, and within the limits of the player, the bridge's
config and the treadmill. If the game disappears, the session ends after 10 seconds.

**Nothing else is accepted.** There is no way to set the speed or to start or stop the belt, and there must never be one.
Whoever sends anything else, including unknown fields, is disconnected.

## Starting and stopping the bridge

A mod can run `treadmill-bridge.exe` hidden, with these options:

| Option | Meaning |
|---|---|
| `--game PID` | Quit when this process ends. Always pass it |
| `--port N` | Use this port, whatever the config says |
| `--output FILE` | Write messages here. If it cannot start, the exit code is not 0 and a line starts with `Error: ` |
| `--activities FOLDER` | Where to save recordings. Those older than 30 days are deleted at the start |
| `--find-code` | Do not serve games: find the activation code, save it in the config, allow incline control there, and quit. The exit code is 0 if it worked, 3 if it was stopped. The last line in the output says how far it is |
| `--config FILE`, `--sim`, `--log` | As on the command line |

To stop it, set the Windows event `Local\TreadmillBridge.Stop.<port>`, which exists for as long as the bridge runs. It can
take 30 seconds to let go of the treadmill. The exit code is then 0, or 4 if the treadmill may still be raised. **Never kill it:** then it cannot put the incline back. This is not part of
the connection above, where nothing but the incline is accepted.
