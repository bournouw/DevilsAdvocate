<img src="docs/icon.png" width="72" align="right" alt="Devil's Advocate icon">

# Devil's Advocate

A speedrun-timer style overlay for [Devil Daggers](https://devildaggers.com/). It sits at the edge of the game, ignores your clicks, and shows:

- **Milestone splits** with ahead/behind deltas against a reference run, such as a leaderboard replay
- **The run timer**
- **Upcoming enemy spawns** with a countdown and a cue as each one arrives
- **Live accuracy** for the run

It also **logs every run** on your PC and graphs your progress against the milestones, so you can see how far you are from the next one.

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

The warning pulse and the spawn flash also light a **red border around the whole game window**, so you catch them without looking at the panel. It can be turned off, or made thicker, under Spawns in the settings.

The overlay hides itself in menus. Text is drawn in the game's own font, read from your Devil Daggers install; the font isn't part of this repo.

## Milestones

A milestone is something to reach in a run:

| Type | Reached when | Result shown | Better is |
|---|---|---|---|
| Level | You reach hand level 2, 3 or 4 | The time it happened | Earlier |
| Gems | You've collected that many gems | The time it happened | Earlier |
| Kills | You've killed that many enemies, of any kind or of one kind | The time it happened | Earlier |
| Time | The timer reaches that many seconds | Your gems at that moment | More |

Each milestone can have a **reference** value to compare against: a time to get there by, or for a Time milestone the gems to have by then. You can type these in yourself, or build the whole list from a replay.

### The built-in list: the road to 500

<img src="docs/roadmap-run.png" width="300" align="right" alt="The built-in list partway through a run">

Out of the box the milestones are a road map to the 500-second achievement on the standard spawnset. The time marks are the spawns that shape the run. Each has a **gem target**, and the overlay shows how many gems you are ahead or behind when you get there. Three more rows are things to have by a **deadline**.

| Milestone | Target | Why it's there |
|---|---|---|
| Level 2 | | First hand upgrade, at 10 gems |
| 39s Spider I | 7 gems | First spider, with the first Squid II |
| 114s Centipede | 38 gems | First Centipede |
| **Level 3** | by 174s | The second Centipede arrives with three spiders; with level 3 it usually dies in one pass |
| 174s Centipede + Spiders | 86 gems | |
| 229s Squid swarm | 136 gems | Six Squid I, then three Squid II and a Squid III |
| 259s Gigapede trio | 151 gems | The hardest part of the run |
| 274s Spider II | 192 gems | First Spider II; spend homing daggers on it |
| **A Gigapede dead** | by 304s | At least one down before the Squid III trio |
| 304s Squid III trio | 228 gems | |
| **Level 4** | by 310s | Comes from the Gigapedes' gems |
| 350s Leviathan | 285 gems | Not killed on this route; keep its beckoned skulls under control |
| 412s Gigapede | 332 gems | The last hard wave, with spiders and squids close behind |
| 442s Ghostpede | 356 gems | It eats homing daggers, so spend them before it arrives |
| 456s Loop wave | 360 gems | The first end-loop wave and the last real danger |
| 500s Devil dagger | 361 gems | |

<br clear="right">

Where the numbers come from:

- **Spawn times** are read from the game's own spawnset file.
- **Gem targets** are the median gems held at that moment in 30 leaderboard runs that ended just past 500 seconds, measured from their replays in December 2026. Half of those runs had fewer, so being a little behind is not a lost run.
- **Level 3 by 174s** and **a Gigapede dead by 304s** follow the [Devil Daggers Achievement Guide](https://www.youtube.com/watch?v=j6WUFM0UA6o) video. All 30 runs had level 3 by 174s.
- **Level 4 by 310s** comes from the same 30 runs: 27 reached level 4, three quarters of those by 308s, and none before 275s.

If you play a custom spawnset, edit the list to match.

### Building milestones from a replay

Click the taskbar button to open the app's window. Settings are on its left side; under **Milestones**:

- **Leaderboard:** enter a rank and press **Build from this player's replay**. The overlay downloads that player's replay from the game's public leaderboard and builds milestones from it: each level-up, the gems they had at every dagger threshold (60, 120, 250, 500, 1000 seconds) and every 100 seconds, and a last split at their final time.
- **Replay file:** press **Build from a replay file…** and pick a `.ddreplay`.
- Tick **Keep my rows and only fill in their reference values** to keep your own list and just refresh the numbers.

Press **Apply and save** to use the result. Kill counts can't be read from a replay, so Kills milestones only ever have the reference you type in.

<img src="docs/settings.png" width="520" alt="The settings side of the window">

## Progress graph

Every run you finish while Devil's Advocate is open is added to a log on your PC. The right side of the app's window graphs it, next to the settings:

<img src="docs/window.png" width="900" alt="The app window: settings on the left, progress graphs on the right">

- **Time survived, run by run, day by day or by time played.** Run by run is one dot per run, oldest on the left. Day by day puts the calendar along the bottom: each day's runs sit in one column, with that day's best picked out and days you didn't play left empty. By time played puts the time you have spent in logged runs along the bottom, so a run sits at the amount of play it took to get there and the graph shows what the practice bought. All three have a line for your best so far, and each time milestone is a dashed line across the graph, with the next one past your best picked out. The switch is above the graph and is remembered.

  <img src="docs/by-day.png" width="700" alt="The first graph on its day-by-day view">

  <img src="docs/by-play-time.png" width="700" alt="The first graph against time played">

- **Run details.** Click a dot in a graph and everything the log holds about that run is listed under the first graph: exact time, gems, kills and accuracy, when each hand level arrived, how the run ended and which enemy did it, the last spawn before the end, the most enemies alive and homing daggers held at once, gems lost, and kills by enemy type. Below that is the time played: the total in this log, the total up to the picked run, and your lifetime totals from the leaderboard (time played, runs, kills, gems, accuracy) once **Add leaderboard best** has been pressed.

  <img src="docs/run-details.png" width="700" alt="The details of one run, with the time played in all">

- **Where your runs end, against the spawn schedule.** Time runs left to right, every spawn is a faint line, and every death is a dot at the moment it happened. The stretch after the spawn that came before the most deaths is shaded and named, and the bars underneath rank the spawns by how many runs ended after them. Hover a line to see what spawns there.
- **Gems through one run.** The picked run in red and your best run in grey, over the gem targets from the milestone list. Above the dashed line is ahead of target. Diamonds mark deadlines for a level or a gem count. Click a dot in either graph above it to look at another run; hover any graph for the numbers.
- **Milestones in that run.** A table of each milestone's target, what the run did, and the difference.

The graphs use whatever milestone list the overlay is using, so a list built from a replay turns them into a comparison with that run. The spawn schedule is the one from the spawnset the game last ran.

**Add leaderboard best** fetches your best run from the game's leaderboard, with its replay when the server has one, and adds it to the log, along with your rank and lifetime totals. If that run is already in the log, pressing it again brings the rank and totals up to date. Type your name as it appears in the game; once the game has been seen with this app open, the name is filled in and looked up by your player id, so it can't be mistaken for another player with the same name. If several players share the name you typed, the app lists them with their ids and you type the id instead. The leaderboard doesn't record when a run was played, so this run is listed first, marked "from the leaderboard, date unknown".

**Import saved replays** adds the runs you have saved as replays in the game (`%APPDATA%\DevilDaggers`), so the history can reach back before the log began. Replays of other players, practice starts and runs already in the log are left out, except that a replay of a logged run fills in how that run ended if the log doesn't say.

What is logged for each run: when it started, the final time, gems, kills (in total and by enemy type), daggers fired and hit, when each hand level arrived, the gem count at every second, how the run ended, the most enemies alive and homing daggers held, gems lost, and when the Leviathan and Orb died if they did. Runs brought in from a replay or the leaderboard carry less: the leaderboard knows the totals and the cause of death, a replay adds the gems through time. Replays, runs you restart or quit without dying, runs under 10 seconds and runs the overlay joined partway through are not logged. The log is `%LOCALAPPDATA%\DevilsAdvocate\runs.jsonl`, one line per run, and never leaves your PC.

## Build and run

Needs Windows and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```
dotnet run -c Release
```

Or double-click `build.bat`, which builds a single exe into `publish\` and starts it. The same thing by hand:

```
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

You can start it before or after the game. It starts minimized on the taskbar with the overlay showing "Waiting for Devil Daggers…"; click the taskbar button for the settings and your progress graphs. Only one copy runs at a time: starting it again opens the running copy's settings window, and replaces that copy if it has stopped responding.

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

Click the taskbar button to open the app's window. The left side has every setting: which edge of the game the panel sits on and how far in, its width, size and opacity, which sections to show, how many milestone and spawn rows, the spawn warning, and the milestone list. **Apply and save** writes them to `overlay.json` next to the exe.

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
