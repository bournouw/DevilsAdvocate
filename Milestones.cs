using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace DevilsAdvocate;

public enum MilestoneKind
{
	/// <summary>Reaching hand level 2, 3 or 4. Measured as the time it happened.</summary>
	Level,
	/// <summary>Collecting a number of gems. Measured as the time it happened.</summary>
	Gems,
	/// <summary>Killing a number of enemies. Measured as the time it happened.</summary>
	Kills,
	/// <summary>Surviving to a time. Measured as the gems collected by then.</summary>
	Time,
}

/// <summary>One split: something to reach in a run, with an optional value from a reference run to compare against.</summary>
public sealed class Milestone : INotifyPropertyChanged
{
	private MilestoneKind _kind;

	/// <summary>Raised when the kind changes, so the settings table can show the reference's new unit.</summary>
	public event PropertyChangedEventHandler? PropertyChanged;

	public MilestoneKind Kind
	{
		get => _kind;
		set
		{
			if (_kind == value)
				return;

			_kind = value;
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Kind)));
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ReferenceUnit)));
		}
	}

	/// <summary>
	/// What <see cref="Reference"/> counts for this kind of milestone: gems to hold at a time mark,
	/// or the seconds to reach a level, gem count or kill count by.
	/// </summary>
	[JsonIgnore]
	public string ReferenceUnit => Kind == MilestoneKind.Time ? "gems" : "seconds";
	/// <summary>Hand level, gem count, kill count, or seconds, depending on <see cref="Kind"/>.</summary>
	public double Value { get; set; }
	/// <summary>For Kills only: count kills of this enemy alone. Null counts every enemy.</summary>
	public Enemy? Enemy { get; set; }
	/// <summary>Custom label. Null uses a generated one.</summary>
	public string? Name { get; set; }
	/// <summary>
	/// The reference run's result: the time it reached this milestone (Level, Gems, Kills),
	/// or the gems it had by this time (Time). Null means nothing to compare against.
	/// </summary>
	public double? Reference { get; set; }

	[JsonIgnore]
	public string DisplayName => !string.IsNullOrWhiteSpace(Name) ? Name! : Kind switch
	{
		MilestoneKind.Level => $"Level {Value:0}",
		MilestoneKind.Gems => $"{Value:0} gems",
		MilestoneKind.Kills when Enemy is Enemy enemy => $"{Value:0} {EnemyInfo.Name(enemy)} killed",
		MilestoneKind.Kills => $"{Value:0} kills",
		_ => MilestoneBuilder.TimeName(Value),
	};

	/// <summary>The enemy as text for the settings table, where "Any enemy" stands for none chosen.</summary>
	[JsonIgnore]
	public string EnemyChoice
	{
		get => Enemy is Enemy enemy ? EnemyInfo.Name(enemy) : MilestoneBuilder.AnyEnemy;
		set => Enemy = MilestoneBuilder.EnemyChoices.TryGetValue(value ?? "", out Enemy enemy) ? enemy : null;
	}

	/// <summary>True when a bigger measured value is the better one (gems by a time), false when smaller is better (time to reach something).</summary>
	[JsonIgnore]
	public bool HigherIsBetter => Kind == MilestoneKind.Time;

	/// <summary>
	/// Where this milestone's target sits on a graph of gems against time, when it has one:
	/// the gems to hold at a time mark, or a gem count (10 and 70 for levels 2 and 3) to reach by a time.
	/// Level 4 and kills aren't a number of gems, so they have no point.
	/// </summary>
	[JsonIgnore]
	public (double Seconds, double Gems)? TargetPoint => Reference is not double reference ? null : Kind switch
	{
		MilestoneKind.Time => (Value, reference),
		MilestoneKind.Gems => (reference, Value),
		MilestoneKind.Level when Value == 2 => (reference, 10),
		MilestoneKind.Level when Value == 3 => (reference, 70),
		_ => null,
	};
}

public static class MilestoneBuilder
{
	/// <summary>The game's dagger thresholds.</summary>
	private static readonly (double Seconds, string Name)[] Daggers =
	[
		(60, "Bronze"),
		(120, "Silver"),
		(250, "Golden"),
		(500, "Devil"),
		(1000, "Leviathan"),
	];

	public static string TimeName(double seconds)
	{
		foreach ((double s, string name) in Daggers)
		{
			if (Math.Abs(s - seconds) < 0.0001)
				return $"{name} {seconds:0}s";
		}

		return seconds.ToString("0.####", CultureInfo.InvariantCulture) + "s";
	}

	public const string AnyEnemy = "Any enemy";

	/// <summary>Enemy names as shown in the settings table, mapped back to the enemy.</summary>
	public static readonly IReadOnlyDictionary<string, Enemy> EnemyChoices = new[]
	{
		Enemy.SquidI, Enemy.SquidII, Enemy.SquidIII, Enemy.SpiderI, Enemy.SpiderII,
		Enemy.Centipede, Enemy.Gigapede, Enemy.Ghostpede, Enemy.Leviathan, Enemy.Thorn,
	}.ToDictionary(EnemyInfo.Name);

	/// <summary>
	/// The list used until the user builds or writes their own: a road map to 500 seconds on the standard
	/// spawnset. The time marks are the spawns that shape the run. Each has a gem target: the median gems
	/// held at that moment across 30 leaderboard runs that ended just past 500 seconds (measured from
	/// their replays, December 2026). The other rows are things to have by a deadline. Level 3 before the
	/// second Centipede (174s) and one Gigapede dead before the Squid III trio (304s) follow the "Devil
	/// Daggers Achievement Guide" video, https://www.youtube.com/watch?v=j6WUFM0UA6o. Level 4 by 310s
	/// comes from the same 30 runs: three quarters of those that reached level 4 had it by 308s.
	/// </summary>
	public static List<Milestone> Defaults() =>
	[
		new() { Kind = MilestoneKind.Level, Value = 2 },
		Spawn(39, "Spider I", 7),
		Spawn(114, "Centipede", 38),
		new() { Kind = MilestoneKind.Level, Value = 3, Reference = 174 },
		Spawn(174, "Centipede + Spiders", 86),
		Spawn(229, "Squid swarm", 136),
		Spawn(259, "Gigapede trio", 151),
		Spawn(274, "Spider II", 192),
		new() { Kind = MilestoneKind.Kills, Enemy = Enemy.Gigapede, Value = 1, Name = "Gigapede dead", Reference = 304 },
		Spawn(304, "Squid III trio", 228),
		new() { Kind = MilestoneKind.Level, Value = 4, Reference = 310 },
		Spawn(350, "Leviathan", 285),
		Spawn(412, "Gigapede", 332),
		Spawn(442, "Ghostpede", 356),
		Spawn(456, "Loop wave", 360),
		Spawn(500, "Devil dagger", 361),
	];

	/// <summary>True when a list is the built-in one unchanged, so it needn't be stored as a custom list.</summary>
	public static bool IsDefault(IReadOnlyList<Milestone> milestones)
	{
		List<Milestone> defaults = Defaults();
		if (milestones.Count != defaults.Count)
			return false;

		for (int i = 0; i < defaults.Count; i++)
		{
			Milestone a = milestones[i], b = defaults[i];
			if (a.Kind != b.Kind || a.Value != b.Value || a.Enemy != b.Enemy || a.Name != b.Name || a.Reference != b.Reference)
				return false;
		}

		return true;
	}

	/// <summary>A time mark named for what spawns then, with the gems to hold by it. The time leads so it survives if the label is cut short.</summary>
	private static Milestone Spawn(double seconds, string what, double gems) =>
		new() { Kind = MilestoneKind.Time, Value = seconds, Name = $"{seconds:0}s {what}", Reference = gems };

	/// <summary>
	/// Builds a full list from a replay: each level-up the run reached, its gems at every dagger threshold
	/// and every 100 seconds, and a last split at the run's final time. Sorted by when the run got there.
	/// </summary>
	public static List<Milestone> FromReplay(ReplayData replay, double finalTime)
	{
		List<(double At, Milestone Milestone)> items = [];

		for (int level = 2; level <= 4; level++)
		{
			if (LevelTime(replay, level) is double t)
				items.Add((t, new Milestone { Kind = MilestoneKind.Level, Value = level, Reference = Math.Round(t, 2) }));
		}

		SortedSet<double> marks = [];
		foreach ((double seconds, _) in Daggers)
			marks.Add(seconds);
		for (double t = 100; t < finalTime; t += 100)
			marks.Add(t);

		foreach (double mark in marks.Where(m => m > replay.StartTime && m < finalTime))
			items.Add((mark, new Milestone { Kind = MilestoneKind.Time, Value = mark, Reference = replay.GemsAt((float)mark) }));

		string who = string.IsNullOrWhiteSpace(replay.PlayerName) ? "Reference" : replay.PlayerName;
		items.Add((finalTime, new Milestone
		{
			Kind = MilestoneKind.Time,
			Value = Math.Round(finalTime, 4),
			Name = $"{who}'s time",
			Reference = replay.GemTimes.Count,
		}));

		return items.OrderBy(i => i.At).Select(i => i.Milestone).ToList();
	}

	/// <summary>Keeps the rows as they are and only refreshes their reference values from a replay. Kills can't be read from a replay and are left alone.</summary>
	public static void FillReferences(IEnumerable<Milestone> milestones, ReplayData replay)
	{
		foreach (Milestone m in milestones)
		{
			switch (m.Kind)
			{
				case MilestoneKind.Level:
					m.Reference = LevelTime(replay, (int)m.Value) is double level ? Math.Round(level, 2) : null;
					break;
				case MilestoneKind.Gems:
					m.Reference = replay.TimeAtGems((int)m.Value) is float gems ? Math.Round(gems, 2) : null;
					break;
				case MilestoneKind.Time:
					m.Reference = m.Value <= replay.EndTime + 1 ? replay.GemsAt((float)m.Value) : null;
					break;
			}
		}
	}

	/// <summary>
	/// Levels 2 and 3 come at 10 and 70 gems. Level 4 depends on stored homing daggers,
	/// so it's taken from the first level 4 dagger the run fired.
	/// </summary>
	private static double? LevelTime(ReplayData replay, int level) => level switch
	{
		2 => replay.TimeAtGems(10),
		3 => replay.TimeAtGems(70),
		4 => replay.LevelTimes[2],
		_ => null,
	};
}

/// <summary>Live state of one milestone during a run.</summary>
public sealed class SplitState(Milestone milestone)
{
	public Milestone Milestone { get; } = milestone;
	public bool Achieved { get; set; }
	/// <summary>Time reached, or gems held at the time mark. Only meaningful once achieved.</summary>
	public double Measured { get; set; }
}

/// <summary>Watches the game's stats and marks milestones as they're reached.</summary>
public sealed class SplitTracker
{
	private float _lastTimer;

	public SplitTracker(IEnumerable<Milestone> milestones)
	{
		Splits = milestones.Select(m => new SplitState(m)).ToList();
	}

	public IReadOnlyList<SplitState> Splits { get; }

	/// <summary>Goes up whenever anything changes, so the display only redraws when it has to.</summary>
	public int Version { get; private set; }

	/// <summary>Index of the first milestone not reached yet, or the count when all are.</summary>
	public int Current
	{
		get
		{
			for (int i = 0; i < Splits.Count; i++)
			{
				if (!Splits[i].Achieved)
					return i;
			}

			return Splits.Count;
		}
	}

	public void Reset()
	{
		_lastTimer = 0;
		bool any = false;
		foreach (SplitState s in Splits)
		{
			any |= s.Achieved;
			s.Achieved = false;
			s.Measured = 0;
		}

		if (any)
			Version++;
	}

	public void Update(GameStats stats)
	{
		// The timer going backwards means a new run (or a replay restarted).
		if (stats.Timer < _lastTimer - 0.5f)
			Reset();
		_lastTimer = stats.Timer;

		foreach (SplitState s in Splits)
		{
			if (s.Achieved)
				continue;

			Milestone m = s.Milestone;
			switch (m.Kind)
			{
				case MilestoneKind.Level when stats.LevelUpTime((int)m.Value) > 0:
					Mark(s, stats.LevelUpTime((int)m.Value));
					break;
				case MilestoneKind.Gems when m.Value > 0 && stats.Gems >= m.Value:
				case MilestoneKind.Kills when m.Value > 0 && (m.Enemy is Enemy enemy ? stats.KillsOf(enemy) : stats.Kills) >= m.Value:
					Mark(s, stats.Timer);
					break;
				case MilestoneKind.Time when stats.Timer >= m.Value:
					Mark(s, stats.Gems);
					break;
			}
		}
	}

	private void Mark(SplitState state, double measured)
	{
		state.Achieved = true;
		state.Measured = measured;
		Version++;
	}
}
