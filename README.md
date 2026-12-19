<img src="docs/icon.png" width="72" align="right" alt="Devil's Advocate icon">

# Devil's Advocate

A spawn overlay for [Devil Daggers](https://devildaggers.com/). It sits beside the game's timer, ignores your clicks, and shows which enemies spawn next with a countdown taken from the in-game timer, plus your live accuracy for the run.

![The overlay counting down to a spawn](docs/countdown.gif)

## What it shows

| | |
|---|---|
| ![Waiting in the lobby](docs/ready.png) | **Ready.** In the dagger lobby, so you know it's attached before the run starts. |
| ![Between spawns](docs/calm.png) | **Next spawn** with a countdown, a bar that drains as it gets closer, the spawns after it, and accuracy (daggers hit / daggers fired). |
| ![Warning window](docs/warning.png) | **Warning.** In the last 3 seconds the countdown turns red and the panel pulses on each second, twice a second in the final second. |
| ![A spawn just happened](docs/spawn.png) | **Spawn.** The panel flashes when the spawn happens and the list moves up. |
| ![Later in a run](docs/later.png) | Grouped spawns are counted, and each enemy family has its own colour. |

The overlay hides itself in menus and when you're dead. Text is drawn in the game's own font, read from your Devil Daggers install; the font isn't part of this repo.

## How it works

- **Timer and stats:** reads the game's public `__ddstats__` block (the same one ddstats and Custom Leaderboards use). It's **read-only**: nothing is injected, hooked or written to the game. The block is found through the pointer offset DevilDaggers.info publishes, with a memory scan as a fallback if the API can't be reached.
- **Spawns:** parses the spawnset the game is running. It checks `mods/survival` (custom spawnsets) and `dd/survival`, and picks the one whose MD5 matches the hash the game reports. Custom spawnsets and practice "timer start" work automatically.
- **End loop:** after the last scripted spawn it calculates the looping waves, including each wave speeding up and every third wave's Gigapede becoming a Ghostpede, the same as DevilDaggers.info.
- **Placement:** follows the game window and sits to one side of the game's top-centre timer, so it works in windowed mode and on any monitor.

## Build and run

Needs Windows and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```
dotnet run -c Release
```

Or double-click `build.bat`, which builds a single exe into `publish\` and starts it. The same thing by hand:

```
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

You can start the overlay before or after the game. It has a taskbar button; close it from there or with the hotkey.

## Fullscreen

A separate window can't draw over a game in exclusive fullscreen, and this overlay deliberately doesn't inject into the game to get around that. Run Devil Daggers in **windowed** mode instead.

For a fullscreen look, set the game to windowed and press **Ctrl+Shift+F11**: the overlay removes the game window's frame and stretches it over the monitor. Press it again to put the window back. This is experimental.

## Hotkeys

| Keys | Action |
|---|---|
| Ctrl+Shift+F9 | Show or hide the overlay |
| Ctrl+Shift+F10 | Quit |
| Ctrl+Shift+F11 | Toggle borderless fullscreen for a windowed game |

## Settings (`overlay.json`, next to the exe)

Restart the overlay after changing them.

| Key | Default | Meaning |
|---|---|---|
| `Side` | `"right"` | Which side of the game's timer the overlay sits on: `"right"`, `"left"` or `"center"` |
| `Gap` | `null` | Pixels from the middle of the game window to the overlay's near edge. `null` uses 18% of the game's height. Raise it if the overlay touches the game's counters |
| `Y` | `40` | Pixels below the top of the game window |
| `X` | `null` | Set this to pin the overlay at a fixed screen position instead; `Y` is then measured from the top of the screen |
| `Lookahead` | `4` | Upcoming spawn groups shown, counting the big "next" line |
| `Scale` | `1.0` | Size multiplier |
| `Opacity` | `0.85` | Background opacity |
| `WarnSeconds` | `3.0` | Length of the warning window before a spawn |
| `SpawnCue` | `true` | Pulse during the warning window and flash on a spawn. `false` leaves only the red countdown and the bar |
| `ShowAccuracy` | `true` | Show accuracy for the run |
| `ShowInReplays` | `true` | Also show the overlay while watching replays |
| `SpawnsetPath` | `null` | Force a specific spawnset file |

## Notes

- Spawn times show when each enemy is scheduled. Squids and other enemies take a moment to emerge after that.
- If Devil Daggers updates and the stats layout changes, the offsets are in `GameMemory.TryRead`.
- Check the DD community's rules before using an overlay on leaderboard runs.
- Not affiliated with Sorath or Devil Daggers.
