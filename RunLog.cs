using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DevilsAdvocate;

/// <summary>One finished run, as kept in the local log.</summary>
public sealed class RunRecord
{
	/// <summary>Local time the run started.</summary>
	public DateTime Started { get; set; }
	/// <summary>Final time in seconds.</summary>
	public double Time { get; set; }
	public int Gems { get; set; }
	public int Kills { get; set; }
	public int DaggersFired { get; set; }
	public int DaggersHit { get; set; }
	/// <summary>Timer value when each hand level was reached, or null if it never was.</summary>
	public double? Level2 { get; set; }
	public double? Level3 { get; set; }
	public double? Level4 { get; set; }
	/// <summary>Gems held at each whole second of the run: entry 0 is the start, entry 60 is one minute in.</summary>
	public int[] GemsBySecond { get; set; } = [];
	/// <summary>Kills per enemy type at the end, in the game's own order.</summary>
	public int[]? KillsByType { get; set; }
	/// <summary>The game's hash of the spawnset the run was played on.</summary>
	public string? Spawnset { get; set; }
	/// <summary>
	/// True for the player's best run as fetched from the leaderboard. The leaderboard doesn't say when a run
	/// was played, so <see cref="Started"/> is then only when it was fetched, and the run is listed first.
	/// </summary>
	public bool? FromLeaderboard { get; set; }
	/// <summary>The game's number for how the run ended: 0 fell off the arena, 1 to 16 an enemy type. Null when it wasn't recorded.</summary>
	public int? DeathType { get; set; }
	/// <summary>The most enemies alive at once, and when. Only known for runs recorded as they were played.</summary>
	public int? EnemiesAliveMax { get; set; }
	public double? EnemiesAliveMaxTime { get; set; }
	/// <summary>The most homing daggers held at once, and when.</summary>
	public int? HomingMax { get; set; }
	public double? HomingMaxTime { get; set; }
	/// <summary>Gems that vanished before being picked up, and gems eaten by enemies.</summary>
	public int? GemsDespawned { get; set; }
	public int? GemsEaten { get; set; }
	/// <summary>When the Leviathan and then the Orb were killed, if they were.</summary>
	public double? LeviathanDown { get; set; }
	public double? OrbDown { get; set; }
	/// <summary>For the run that is the player's best on the leaderboard: its rank, the player's name there, and when that was looked up.</summary>
	public int? Rank { get; set; }
	public string? Player { get; set; }
	public DateTime? LeaderboardChecked { get; set; }
	/// <summary>The player's lifetime totals as the leaderboard gave them at <see cref="LeaderboardChecked"/>.</summary>
	public LifetimeTotals? Lifetime { get; set; }

	/// <summary>How the run came to be in the log, as words.</summary>
	[JsonIgnore]
	public string Source => FromLeaderboard == true ? "fetched from the leaderboard"
		: KillsByType != null ? "recorded as it was played"
		: "imported from a saved replay";

	/// <summary>When the run was played, as words.</summary>
	[JsonIgnore]
	public string When => FromLeaderboard == true ? "from the leaderboard, date unknown" : Started.ToString("d MMM yyyy HH:mm");

	/// <summary>Gems held at a point in the run, or null if the run had ended by then.</summary>
	public int? GemsAt(double seconds)
	{
		if (seconds > Time || seconds < 0)
			return null;
		if (GemsBySecond.Length == 0)
			return null; // only the final count is known
		return GemsBySecond[Math.Min((int)seconds, GemsBySecond.Length - 1)];
	}

	/// <summary>When the gem count first reached a number, to the second, or null if it never did.</summary>
	public double? TimeAtGems(int gems)
	{
		for (int i = 0; i < GemsBySecond.Length; i++)
		{
			if (GemsBySecond[i] >= gems)
				return i;
		}

		return Gems >= gems ? Time : null;
	}

	public double? LevelTime(int level) => level switch { 2 => Level2, 3 => Level3, 4 => Level4, _ => null };

	/// <summary>
	/// What this run did at a milestone, in the same terms the overlay shows: gems for a time mark,
	/// a time for a level or gem count. Null when it wasn't reached, or for kills, which aren't logged over time.
	/// </summary>
	public double? ResultAt(Milestone milestone) => milestone.Kind switch
	{
		MilestoneKind.Time => GemsAt(milestone.Value),
		MilestoneKind.Level => LevelTime((int)milestone.Value),
		MilestoneKind.Gems => TimeAtGems((int)milestone.Value),
		_ => null,
	};
}

/// <summary>The log of finished runs: one line of JSON per run, kept on this PC only.</summary>
public static class RunLog
{
	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		PropertyNameCaseInsensitive = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
	};

	/// <summary>Set by tests to keep them away from the real log. Never set by the app.</summary>
	internal static string? FolderOverride { get; set; }

	public static string Folder => FolderOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DevilsAdvocate");

	public static string FilePath => Path.Combine(Folder, "runs.jsonl");

	/// <summary>Raised after a run has been added.</summary>
	public static event Action? Changed;

	/// <summary>Every logged run, oldest first. Lines that can't be read are skipped.</summary>
	public static List<RunRecord> Load()
	{
		List<RunRecord> runs = [];
		try
		{
			if (!File.Exists(FilePath))
				return runs;

			foreach (string line in File.ReadLines(FilePath))
			{
				if (string.IsNullOrWhiteSpace(line))
					continue;
				try
				{
					if (JsonSerializer.Deserialize<RunRecord>(line, JsonOptions) is RunRecord run && run.Time > 0)
						runs.Add(run);
				}
				catch (JsonException)
				{
					// A damaged line loses one run, not the whole history.
				}
			}
		}
		catch (IOException)
		{
			// Unreadable right now: show what was read so far.
		}

		// Imported replays are added after the runs that followed them, so the file isn't in date order.
		// A leaderboard best has no date. It goes first: it wasn't logged here, so it most likely predates the log.
		return runs.OrderBy(r => r.FromLeaderboard == true ? 0 : 1).ThenBy(r => r.Started).ToList();
	}

	/// <summary>Where the game keeps replays the player has saved.</summary>
	public static string ReplayFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DevilDaggers");

	/// <summary>
	/// Adds the player's saved replays to the log, so the history reaches back before the log began.
	/// Replays of other players (the folder can hold downloaded ones), practice starts, and runs already
	/// in the log are left out. The run's date is taken from the replay file's date.
	/// </summary>
	public static string ImportReplays()
	{
		if (!Directory.Exists(ReplayFolder))
			return "No saved replays were found.";

		List<(ReplayData Replay, DateTime Saved)> replays = [];
		int unreadable = 0;
		foreach (string path in Directory.EnumerateFiles(ReplayFolder, "*.ddreplay", SearchOption.AllDirectories))
		{
			try
			{
				ReplayData replay = ReplayParser.Parse(File.ReadAllBytes(path));
				if (replay.HeaderPlayerId >= 0 && replay.HeaderTime > 0)
					replays.Add((replay, File.GetLastWriteTime(path)));
			}
			catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or EndOfStreamException)
			{
				unreadable++;
			}
		}

		if (replays.Count == 0)
			return "No saved replays were found.";

		// The player is whoever most of the saved replays belong to.
		int player = replays.GroupBy(r => r.Replay.HeaderPlayerId).OrderByDescending(g => g.Count()).First().Key;
		List<RunRecord> existing = Load();
		int added = 0, others = 0, practice = 0, known = 0, tooShort = 0;
		Dictionary<(double Time, int Gems), int> causes = [];
		List<string> lines = [];
		foreach ((ReplayData replay, DateTime saved) in replays.OrderBy(r => r.Saved))
		{
			if (replay.HeaderPlayerId != player)
			{
				others++;
				continue;
			}

			if (replay.StartTime > 0.01f)
			{
				practice++;
				continue;
			}

			if (replay.HeaderTime < RunRecorder.ShortestLoggedRun)
			{
				tooShort++;
				continue;
			}

			RunRecord run = FromReplay(replay, replay.HeaderTime, saved.AddSeconds(-replay.HeaderTime));
			if (existing.FirstOrDefault(r => Math.Abs(r.Time - run.Time) < 0.02 && r.Gems == run.Gems) is RunRecord same)
			{
				// Already logged, but the replay may know how the run ended where the log doesn't yet.
				if (same.DeathType == null && run.DeathType is int cause)
					causes[(same.Time, same.Gems)] = cause;
				known++;
				continue;
			}

			existing.Add(run);
			lines.Add(JsonSerializer.Serialize(run, JsonOptions));
			added++;
		}

		if (added > 0)
		{
			try
			{
				Directory.CreateDirectory(Folder);
				File.AppendAllLines(FilePath, lines);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				return "The replays were read, but the log couldn't be written: " + ex.Message;
			}

			Changed?.Invoke();
		}

		int filled = causes.Count == 0 ? 0 : Update(r =>
		{
			if (r.DeathType != null || !causes.TryGetValue((r.Time, r.Gems), out int cause))
				return false;
			r.DeathType = cause;
			return true;
		});

		List<string> skipped = [];
		if (known > 0)
			skipped.Add($"{known} already in the log");
		if (others > 0)
			skipped.Add($"{others} by other players");
		if (practice > 0)
			skipped.Add($"{practice} practice starts");
		if (tooShort > 0)
			skipped.Add($"{tooShort} shorter than {RunRecorder.ShortestLoggedRun:0} seconds");
		if (unreadable > 0)
			skipped.Add($"{unreadable} unreadable");
		return $"Imported {added} saved replay{(added == 1 ? "" : "s")}."
			+ (filled > 0 ? $" Filled in how {filled} logged run{(filled == 1 ? "" : "s")} ended." : "")
			+ (skipped.Count > 0 ? " Left out: " + string.Join(", ", skipped) + "." : "");
	}

	/// <summary>
	/// The player's best run from the leaderboard as a log entry. With the replay it carries the gems for every
	/// second; without one (the server keeps none for older scores, or holds a different run) only the totals.
	/// </summary>
	public static RunRecord FromLeaderboard(LeaderboardEntry entry, ReplayData? replay)
	{
		// The stored replay must be the run on the board, from a standard start.
		bool usable = replay != null && replay.StartTime <= 0.01f && Math.Abs(replay.EndTime - entry.Time) <= 2 && Math.Abs(replay.GemTimes.Count - entry.Gems) <= 2;
		RunRecord run = usable
			? FromReplay(replay!, entry.Time, DateTime.Now)
			: new RunRecord { Started = DateTime.Now, Time = Math.Round(entry.Time, 4) };
		run.Started = new DateTime(run.Started.Ticks - run.Started.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Local);
		run.Gems = entry.Gems;
		run.Kills = entry.Kills;
		run.DaggersFired = entry.DaggersFired;
		run.DaggersHit = entry.DaggersHit;
		run.FromLeaderboard = true;
		Stamp(run, entry);
		return run;
	}

	/// <summary>Adds a leaderboard best to the log unless that run is already there. Says what happened.</summary>
	public static string AddLeaderboardBest(LeaderboardEntry entry, ReplayData? replay)
	{
		string what = $"{entry.Name}'s leaderboard best, {entry.Time.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}s at rank {entry.Rank}";
		if (Load().Any(r => Math.Abs(r.Time - entry.Time) < 0.02 && r.Gems == entry.Gems))
		{
			// The run itself is known; its rank and the player's lifetime totals move on, so those are refreshed.
			int refreshed = Update(r =>
			{
				if (Math.Abs(r.Time - entry.Time) >= 0.02 || r.Gems != entry.Gems)
					return false;
				Stamp(r, entry);
				return true;
			});
			return refreshed > 0
				? $"{what}, is already in the log. Its rank and lifetime totals were brought up to date."
				: $"{what}, is already in the log.";
		}

		RunRecord run = FromLeaderboard(entry, replay);
		try
		{
			Directory.CreateDirectory(Folder);
			File.AppendAllText(FilePath, JsonSerializer.Serialize(run, JsonOptions) + "\n");
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return "The run was fetched, but the log couldn't be written: " + ex.Message;
		}

		Changed?.Invoke();
		return run.GemsBySecond.Length > 0
			? $"Added {what}."
			: $"Added {what}. The server has no replay of that run, so only its totals are known.";
	}

	/// <summary>Puts what the leaderboard says about a player's best run onto its log entry.</summary>
	private static void Stamp(RunRecord run, LeaderboardEntry entry)
	{
		run.Rank = entry.Rank;
		run.Player = entry.Name;
		run.LeaderboardChecked = new DateTime(DateTime.Now.Ticks - DateTime.Now.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Local);
		run.Lifetime = entry.Lifetime;
		if (entry.DeathType is >= 0 and <= 16)
			run.DeathType ??= entry.DeathType;
	}

	/// <summary>
	/// Changes runs already in the log. Each line is read, offered to <paramref name="change"/>, and written back
	/// only if that returned true; every other line, readable or not, is kept exactly as it was.
	/// The new file replaces the old one in a single step. Returns how many runs changed.
	/// </summary>
	public static int Update(Func<RunRecord, bool> change)
	{
		int changed = 0;
		try
		{
			if (!File.Exists(FilePath))
				return 0;

			string[] lines = File.ReadAllLines(FilePath);
			for (int i = 0; i < lines.Length; i++)
			{
				if (string.IsNullOrWhiteSpace(lines[i]))
					continue;
				try
				{
					if (JsonSerializer.Deserialize<RunRecord>(lines[i], JsonOptions) is RunRecord run && change(run))
					{
						lines[i] = JsonSerializer.Serialize(run, JsonOptions);
						changed++;
					}
				}
				catch (JsonException)
				{
					// Left as it is.
				}
			}

			if (changed == 0)
				return 0;

			string temporary = FilePath + ".new";
			File.WriteAllLines(temporary, lines);
			File.Move(temporary, FilePath, overwrite: true);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return 0;
		}

		Changed?.Invoke();
		return changed;
	}

	private static RunRecord FromReplay(ReplayData replay, double time, DateTime started)
	{
		int[] gems = new int[(int)time + 1];
		for (int second = 0; second < gems.Length; second++)
			gems[second] = replay.GemsAt(second);

		return new RunRecord
		{
			Started = new DateTime(started.Ticks - started.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Local),
			Time = Math.Round(time, 4),
			Gems = replay.GemTimes.Count,
			Kills = Math.Max(0, replay.HeaderKills),
			DaggersFired = Math.Max(0, replay.HeaderDaggersFired),
			DaggersHit = Math.Max(0, replay.HeaderDaggersHit),
			Level2 = Rounded(replay.TimeAtGems(10)),
			Level3 = Rounded(replay.TimeAtGems(70)),
			Level4 = Rounded(replay.LevelTimes[2]),
			GemsBySecond = gems,
			DeathType = replay.HeaderDeathType is >= 0 and <= 16 ? replay.HeaderDeathType : null,
		};
	}

	private static double? Rounded(float? time) => time is float t ? Math.Round(t, 2) : null;

	public static void Append(RunRecord run)
	{
		try
		{
			Directory.CreateDirectory(Folder);
			File.AppendAllText(FilePath, JsonSerializer.Serialize(run, JsonOptions) + "\n");
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// The log is a convenience; a run that can't be saved mustn't disturb the overlay.
			return;
		}

		Changed?.Invoke();
	}
}

/// <summary>
/// Watches the game's stats and writes each run to the log when the player dies.
/// Replays, runs joined partway through and runs abandoned by restarting aren't logged.
/// </summary>
public sealed class RunRecorder
{
	/// <summary>Runs shorter than this are restarts and misclicks, not attempts.</summary>
	public const double ShortestLoggedRun = 10;

	/// <summary>One recorder for the whole app, so a run survives the overlay being rebuilt by a settings change.</summary>
	public static RunRecorder Shared { get; } = new();

	private readonly List<int> _gems = [];
	private bool _active;
	private bool _partial;
	private DateTime _started;
	private GameStats _last;

	public void Update(GameStats stats)
	{
		bool playing = stats.GameStatus == GameMemory.StatusPlaying && stats.IsPlayerAlive && !stats.IsReplay;
		if (playing)
		{
			// The timer going backwards means the run was restarted; the old one is dropped.
			if (!_active || stats.Timer < _last.Timer - 0.5f)
				Start(stats);

			int second = (int)stats.Timer;
			while (_gems.Count <= second)
				_gems.Add(stats.Gems);
			_last = stats;
			return;
		}

		if (!_active)
			return;

		_active = false;
		bool died = stats.GameStatus == GameMemory.StatusDead || (stats.GameStatus == GameMemory.StatusPlaying && !stats.IsPlayerAlive);
		if (died && !stats.IsReplay && !_partial)
			Finish(stats);
	}

	private void Start(GameStats stats)
	{
		_active = true;
		// Joined after the start (the overlay was opened mid-run): the early seconds are unknown.
		_partial = stats.Timer > 3;
		_started = DateTime.Now.AddSeconds(-stats.Timer);
		_gems.Clear();
		_last = stats;
	}

	private void Finish(GameStats death)
	{
		// The game's last word on the run, unless it has already cleared its numbers.
		GameStats final = death.Timer >= _last.Timer ? death : _last;
		if (final.Timer < ShortestLoggedRun)
			return;

		RunLog.Append(new RunRecord
		{
			Started = new DateTime(_started.Ticks - _started.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Local),
			Time = Math.Round(final.Timer, 4),
			Gems = final.Gems,
			Kills = final.Kills,
			DaggersFired = final.DaggersFired,
			DaggersHit = final.DaggersHit,
			Level2 = Level(final.LevelUpTime2),
			Level3 = Level(final.LevelUpTime3),
			Level4 = Level(final.LevelUpTime4),
			GemsBySecond = _gems.ToArray(),
			KillsByType = final.KillsByType,
			Spawnset = final.SurvivalHash is { Length: > 0 } hash && hash.Any(b => b != 0) ? Convert.ToHexString(hash) : null,
			// How the run ended is only set once the player is dead, so it comes from the death reading alone.
			DeathType = death.Timer >= _last.Timer && death.DeathType is >= 0 and <= 16 ? death.DeathType : null,
			EnemiesAliveMax = final.EnemiesAliveMax > 0 ? final.EnemiesAliveMax : null,
			EnemiesAliveMaxTime = final.EnemiesAliveMax > 0 ? Math.Round(final.EnemiesAliveMaxTime, 2) : null,
			HomingMax = final.HomingMax > 0 ? final.HomingMax : null,
			HomingMaxTime = final.HomingMax > 0 ? Math.Round(final.HomingMaxTime, 2) : null,
			GemsDespawned = final.KillsByType != null ? final.GemsDespawned : null,
			GemsEaten = final.KillsByType != null ? final.GemsEaten : null,
			LeviathanDown = Level(final.LeviathanDownTime),
			OrbDown = Level(final.OrbDownTime),
		});
	}

	private static double? Level(float time) => time > 0 ? Math.Round(time, 2) : null;
}
