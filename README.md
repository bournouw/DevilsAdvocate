<img src="docs/icon.png" width="72" align="right" alt="Devil's Advocate icon">

# Devil's Advocate

A speedrun-timer style overlay for [Devil Daggers](https://devildaggers.com/). It sits at the edge of the game, ignores your clicks, and shows:

- **Milestone splits** with ahead/behind deltas against a reference run, such as a leaderboard replay
- **The run timer**
- **Upcoming enemy spawns** with a countdown and a cue as each one arrives
- **Live accuracy** for the run

<img src="docs/countdown.gif" width="372" alt="The overlay counting down to a spawn, then a level-up split landing">

It only reads the game's public stats block. Nothing is injected, hooked or written to the game.

## What it shows

| | |
|---|---|
| <img src="docs/ready.png" width="300" alt="In the lobby"> | **Ready.** In the dagger lobby the panel shows your milestones and what the reference run did at each one, so you can see it's attached before the run starts. |
| <img src="docs/warning.png" width="300" alt="Warning window"> | **Spawn warning.** In the last 3 seconds before a spawn the countdown turns red and the panel pulses on each second, twice a second in the final second. A bar drains as the spawn gets closer. |
| <img src="docs/spawn.png" width="300" alt="A spawn just happened"> | **Spawn.** The spawn section flashes when the spawn happens and the list moves up. |
| <img src="docs/midrun.png" width="300" alt="Mid run"> | **Splits.** Each milestone you reach shows your result and the difference from the reference run: green when you're ahead, red when you're behind. The list scrolls to keep the current milestone in view. |
| <img src="docs/dead.png" width="300" alt="After the run"> | **After the run** the panel stays up with your final splits until you go back to the menu. |

The overlay hides itself in menus. Text is drawn in the game's own font, read from your Devil Daggers install; the font isn't part of this repo.

## Milestones

A milestone is something to reach in a run:

| Type | Reached when | Result shown | Better is |
|---|---|---|---|
| Level | You reach hand level 2, 3 or 4 | The time it happened | Earlier |
| Gems | You've collected that many gems | The time it happened | Earlier |
| Kills | You've killed that many enemies | The time it happened | Earlier |
| Time | The timer reaches that many seconds | Your gems at that moment | More |

Each milestone can have a **reference** value to compare against. You can type these in yourself, or build the whole list from a replay.

### Building milestones from a replay

Click the taskbar button to open the settings window, then under **Milestones**:

- **Leaderboard:** enter a rank and press **Build from this player's replay**. The overlay downloads that player's replay from the game's public leaderboard and builds milestones from it: each level-up, the gems they had at every dagger threshold (60, 120, 250, 500, 1000 seconds) and every 100 seconds, and a last split at their final time.
- **Replay file:** press **Build from a replay file…** and pick a `.ddreplay`.
- Tick **Keep my rows and only fill in their reference values** to keep your own list and just refresh the numbers.

Press **Apply and save** to use the result. Kill counts can't be read from a replay, so Kills milestones only ever have the reference you type in.

<img src="docs/settings.png" width="520" alt="The settings window">

## Build and run

Needs Windows and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```
dotnet run -c Release
```

Or double-click `build.bat`, which builds a single exe into `publish\` and starts it. The same thing by hand:

```
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

You can start it before or after the game. It starts minimized on the taskbar with the overlay showing "Waiting for Devil Daggers…"; click the taskbar button for settings. Starting it a second time does nothing while one copy is running.

## Fullscreen

A separate window can't draw over a game in exclusive fullscreen, and this overlay deliberately doesn't inject into the game to get around that. Run Devil Daggers in **windowed** mode instead.

For a fullscreen look, set the game to windowed and press **Ctrl+Shift+F11**: the overlay removes the game window's frame and stretches it over the monitor. Press it again to put the window back. This is experimental.

## Hotkeys

| Keys | Action |
|---|---|
| Ctrl+Shift+F9 | Show or hide the overlay |
| Ctrl+Shift+F10 | Quit |
| Ctrl+Shift+F11 | Toggle borderless fullscreen for a windowed game |

## Settings

Everything is in the settings window: which edge of the game the panel sits on and how far in, its width, size and opacity, which sections to show, how many milestone and spawn rows, the spawn warning, and the milestone list. **Apply and save** writes them to `overlay.json` next to the exe.

Two settings are only in that file: `X` pins the panel at a fixed screen position instead of following the game window, and `SpawnsetPath` forces a specific spawnset file.

## How it works

- **Timer and stats:** reads the game's public `__ddstats__` block (the same one ddstats and Custom Leaderboards use). The block is found through the pointer offset DevilDaggers.info publishes, with a memory scan as a fallback if the API can't be reached.
- **Spawns:** parses the spawnset the game is running. It checks `mods/survival` (custom spawnsets) and `dd/survival`, and picks the one whose MD5 matches the hash the game reports. Custom spawnsets and practice "timer start" work automatically.
- **End loop:** after the last scripted spawn it calculates the looping waves, including each wave speeding up and every third wave's Gigapede becoming a Ghostpede, the same as DevilDaggers.info.
- **Replays:** reads the replay's event stream to find when each gem was collected and when each hand level was first used. Levels 2 and 3 come at 10 and 70 gems; level 4 is taken from the first level 4 dagger fired.
- **Placement:** follows the game window, so it works in windowed mode and on any monitor.

The file formats come from the [ddinfo-core documentation](https://github.com/NoahStolk/ddinfo-core/tree/main/docs/game-formats).

## Notes

- Spawn times show when each enemy is scheduled. Squids and other enemies take a moment to emerge after that.
- If Devil Daggers updates and the stats layout changes, the offsets are in `GameMemory.TryRead`.
- Check the DD community's rules before using an overlay on leaderboard runs.
- Not affiliated with Sorath or Devil Daggers.
