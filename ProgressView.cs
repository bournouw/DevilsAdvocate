using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DevilsAdvocate;

/// <summary>
/// The player's logged runs as graphs: how long each run lasted, with the milestones drawn across it,
/// and one run's gems through time against the milestone targets, with a table of the differences.
/// It fills the right-hand side of the app's window.
/// </summary>
public sealed class ProgressView : ContentControl
{
	private IReadOnlyList<Milestone> _milestones;
	private readonly bool _live;
	private List<RunRecord> _runs;
	private int _selected;

	private readonly UniformGrid _tiles = new() { Rows = 1, Margin = new Thickness(0, 0, 0, 10) };
	private readonly HistoryChart _history = new() { Height = 250, Margin = new Thickness(6) };
	private readonly GroupBox _historyGroup = new() { Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(2) };
	private readonly Button _byRun = new() { Content = "Run by run", Padding = new Thickness(12, 3, 12, 3) };
	private readonly Button _byDay = new() { Content = "Day by day", Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(-1, 0, 0, 0) };
	private readonly Button _byPlayTime = new() { Content = "By time played", Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(-1, 0, 0, 0) };
	private HistoryView _historyView;
	private readonly TextBlock _detailsCaption = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 8, 8, 2) };
	private readonly Grid _details = new() { Margin = new Thickness(8, 0, 8, 0) };
	private readonly StackPanel _killsByEnemy = new() { Margin = new Thickness(8, 8, 8, 0) };
	private readonly Grid _totals = new() { Margin = new Thickness(8, 0, 8, 6) };
	private readonly DeathChart _deaths = new() { Height = 170, Margin = new Thickness(6, 6, 6, 0) };
	private readonly Grid _deadliest = new() { Margin = new Thickness(8, 4, 8, 8) };
	private readonly RunChart _runChart = new() { Height = 290, Margin = new Thickness(6) };
	private readonly TextBlock _runCaption = new() { Foreground = Theme.Brush("Dim"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 6, 8, 0) };
	private readonly Grid _table = new() { Margin = new Thickness(8, 6, 8, 8) };
	private readonly StackPanel _charts = new();
	private readonly TextBlock _empty = new()
	{
		Text = "Your progress will be graphed here. No runs are logged yet: play a run with Devil's Advocate open and it will appear when you die. " +
			"Runs you have saved as replays in the game can be brought in with the button below.",
		TextWrapping = TextWrapping.Wrap,
		Foreground = Theme.Brush("Dim"),
		Margin = new Thickness(4, 30, 4, 30),
		HorizontalAlignment = HorizontalAlignment.Center,
	};
	private readonly TextBlock _status = new() { Foreground = Theme.Brush("Dim"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
	private readonly TextBox _playerName = new() { Width = 150, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 16 };
	private readonly Button _addBest = new() { Content = "Add leaderboard best", Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(8, 0, 0, 0) };

	/// <param name="milestones">The milestone list to draw over the graphs.</param>
	/// <param name="runs">Runs to show. Null reads the log and keeps up with it as runs are added.</param>
	/// <param name="historyView">The view the first graph starts on.</param>
	public ProgressView(IReadOnlyList<Milestone> milestones, IReadOnlyList<RunRecord>? runs = null, HistoryView historyView = HistoryView.ByRun)
	{
		_historyView = historyView;
		_milestones = milestones;
		_live = runs == null;
		_runs = runs?.ToList() ?? RunLog.Load();
		_selected = _runs.Count - 1;
		Focusable = false;

		SpawnSchedule.LoadCached();
		_history.RunPicked += Pick;
		_deaths.RunPicked += Pick;

		_charts.Children.Add(_tiles);
		// The first graph has three views of the same runs: in the order they were played, against the calendar,
		// or against the time spent playing.
		_byRun.Click += (_, _) => SetHistoryView(HistoryView.ByRun);
		_byDay.Click += (_, _) => SetHistoryView(HistoryView.ByDay);
		_byPlayTime.Click += (_, _) => SetHistoryView(HistoryView.ByPlayTime);
		StackPanel views = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 8, 8, 0) };
		views.Children.Add(new TextBlock { Text = "Show progress", Foreground = Theme.Brush("Dim"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
		views.Children.Add(_byRun);
		views.Children.Add(_byDay);
		views.Children.Add(_byPlayTime);
		StackPanel history = new();
		history.Children.Add(views);
		history.Children.Add(_history);
		_historyGroup.Content = history;
		_charts.Children.Add(_historyGroup);

		// Everything known about the run that was clicked, directly under the graph it was clicked in.
		StackPanel details = new();
		details.Children.Add(_detailsCaption);
		details.Children.Add(_details);
		details.Children.Add(_killsByEnemy);
		details.Children.Add(new TextBlock { Text = "Time played", FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 12, 8, 0) });
		details.Children.Add(_totals);
		_charts.Children.Add(Group("Run details", details));
		StackPanel deaths = new();
		deaths.Children.Add(_deaths);
		deaths.Children.Add(_deadliest);
		_charts.Children.Add(Group("Where your runs end, against the spawn schedule", deaths));
		StackPanel run = new();
		run.Children.Add(_runCaption);
		run.Children.Add(_runChart);
		_charts.Children.Add(Group("Gems through one run", run));
		_charts.Children.Add(Group("Milestones in that run", _table));

		StackPanel body = new() { Margin = new Thickness(12) };
		body.Children.Add(_empty);
		body.Children.Add(_charts);

		Button import = new() { Content = "Import saved replays", Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(8, 0, 0, 0) };
		import.Click += (_, _) =>
		{
			_status.Text = RunLog.ImportReplays();
			if (!_live)
				return;
			Reload();
		};
		Button folder = new() { Content = "Open the log folder", Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(8, 0, 0, 0) };
		folder.Click += (_, _) => OpenFolder();
		_status.Text = @"Runs are logged on this PC only, in %LOCALAPPDATA%\DevilsAdvocate\runs.jsonl";

		// The player's best run on the game's leaderboard, looked up by name. The name the game last reported is filled in.
		_playerName.Text = PlayerIdentity.Name;
		_playerName.ToolTip = "Your name in the game, or your player id";
		PlayerIdentity.Changed += () => Dispatcher.BeginInvoke(() =>
		{
			if (string.IsNullOrWhiteSpace(_playerName.Text))
				_playerName.Text = PlayerIdentity.Name;
		});
		_addBest.Click += (_, _) => _ = AddLeaderboardBestAsync();

		DockPanel buttons = new();
		DockPanel.SetDock(folder, Dock.Right);
		DockPanel.SetDock(import, Dock.Right);
		buttons.Children.Add(folder);
		buttons.Children.Add(import);
		StackPanel best = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
		best.Children.Add(new TextBlock { Text = "Player name", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
		best.Children.Add(_playerName);
		best.Children.Add(_addBest);
		buttons.Children.Add(best);

		StackPanel footer = new() { Margin = new Thickness(12, 8, 12, 12) };
		footer.Children.Add(_status);
		footer.Children.Add(buttons);

		DockPanel root = new();
		DockPanel.SetDock(footer, Dock.Bottom);
		root.Children.Add(footer);
		root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body });
		Content = root;

		// The view lasts as long as the app does, so it never needs to stop listening.
		if (_live)
			RunLog.Changed += OnLogChanged;
		SpawnSchedule.Changed += () => Dispatcher.BeginInvoke(Refresh);

		Refresh();
	}

	/// <summary>
	/// Fetches the named player's best run from the game's leaderboard, with its replay when the server
	/// has one, and adds it to the log.
	/// </summary>
	private async Task AddLeaderboardBestAsync()
	{
		string text = _playerName.Text.Trim();
		if (text.Length == 0)
		{
			_status.Text = "Type your name as it appears in the game, then press Add leaderboard best.";
			return;
		}

		_addBest.IsEnabled = false;
		try
		{
			_status.Text = $"Looking up {text} on the leaderboard…";
			// The name the game reported is looked up by its id, which can't be confused with another player's.
			int? known = PlayerIdentity.Id > 0 && text.Equals(PlayerIdentity.Name, StringComparison.OrdinalIgnoreCase) ? PlayerIdentity.Id : null;
			LeaderboardEntry entry = await Leaderboard.FindPlayerAsync(text, known);

			ReplayData? replay = null;
			try
			{
				_status.Text = $"Downloading {entry.Name}'s replay…";
				byte[] bytes = await Leaderboard.DownloadReplayAsync(entry.PlayerId);
				replay = await Task.Run(() => ReplayParser.Parse(bytes));
			}
			catch (Exception ex) when (ex is System.IO.InvalidDataException or System.IO.EndOfStreamException)
			{
				// No replay on the server, or not one this app can read: the totals are still worth having.
			}

			_status.Text = RunLog.AddLeaderboardBest(entry, replay);
			if (_live)
				Reload();
		}
		catch (Exception ex) when (ex is System.IO.InvalidDataException or System.Net.Http.HttpRequestException or TaskCanceledException or System.IO.IOException)
		{
			_status.Text = ex is System.IO.InvalidDataException ? ex.Message : "The leaderboard couldn't be reached: " + ex.Message;
		}
		finally
		{
			_addBest.IsEnabled = true;
		}
	}

	/// <summary>Raised when the user switches the first graph to another of its views.</summary>
	public event Action<HistoryView>? HistoryViewChanged;

	private void SetHistoryView(HistoryView view)
	{
		if (_historyView == view)
			return;

		_historyView = view;
		Refresh();
		HistoryViewChanged?.Invoke(view);
	}

	/// <summary>Marks which of the view buttons is the one in use.</summary>
	private void ShowHistoryView()
	{
		_historyGroup.Header = _historyView switch
		{
			HistoryView.ByDay => "Time survived, day by day (seconds)",
			HistoryView.ByPlayTime => "Time survived (seconds), against time played in logged runs",
			_ => "Time survived, run by run (seconds)",
		};
		foreach ((Button button, bool on) in new[] { (_byRun, _historyView == HistoryView.ByRun), (_byDay, _historyView == HistoryView.ByDay), (_byPlayTime, _historyView == HistoryView.ByPlayTime) })
		{
			button.Background = Theme.Brush(on ? "Selected" : "Surface");
			button.BorderBrush = Theme.Brush(on ? "EdgeBright" : "Edge");
			button.Foreground = Theme.Brush(on ? "Bone" : "Dim");
		}
	}

	private void Pick(int index)
	{
		_selected = index;
		Refresh();
	}

	/// <summary>Redraws against a changed milestone list.</summary>
	public void SetMilestones(IReadOnlyList<Milestone> milestones)
	{
		_milestones = milestones;
		Refresh();
	}

	private void OnLogChanged() => Dispatcher.BeginInvoke(Reload);

	private void Reload()
	{
		// Stay on the newest run if that's where the user was; otherwise keep the run they picked.
		bool onLatest = _selected >= _runs.Count - 1;
		RunRecord? picked = _selected >= 0 && _selected < _runs.Count ? _runs[_selected] : null;
		_runs = RunLog.Load();
		_selected = onLatest || picked == null
			? _runs.Count - 1
			: Math.Max(0, _runs.FindIndex(r => r.Started == picked.Started && r.Time == picked.Time));
		Refresh();
	}

	private static void OpenFolder()
	{
		try
		{
			System.IO.Directory.CreateDirectory(RunLog.Folder);
			Process.Start(new ProcessStartInfo("explorer.exe", $"\"{RunLog.Folder}\"") { UseShellExecute = true });
		}
		catch (Exception ex) when (ex is System.IO.IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
		{
			// Nothing to open; the path is shown in the window.
		}
	}

	private static GroupBox Group(string header, UIElement content) => new() { Header = header, Content = content, Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(2) };

	private void Refresh()
	{
		bool any = _runs.Count > 0;
		_empty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
		_charts.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
		if (!any)
			return;

		_selected = Math.Clamp(_selected, 0, _runs.Count - 1);
		RunRecord run = _runs[_selected];
		RunRecord best = _runs.MaxBy(r => r.Time)!;

		FillTiles(best);
		ShowHistoryView();
		_history.Show(_runs, _milestones, _selected, _historyView);
		_deaths.Show(_runs, SpawnSchedule.Current, _selected);
		FillDeadliest();
		_runChart.Show(run, best, _milestones);
		_runCaption.Text = $"Run {_selected + 1} of {_runs.Count}, {run.When}" + (ReferenceEquals(run, best) ? ", your best." : ".");
		FillDetails(run, best);
		FillTable(run);
	}

	/// <summary>
	/// Everything the log holds about one run, as labelled figures, followed by how much has been played in all:
	/// in this log, and over the player's lifetime when the leaderboard has been asked.
	/// </summary>
	private void FillDetails(RunRecord run, RunRecord best)
	{
		Brush dim = Theme.Brush("Dim");
		_detailsCaption.Inlines.Clear();
		_detailsCaption.Inlines.Add(new System.Windows.Documents.Run($"Run {_selected + 1} of {_runs.Count}") { FontWeight = FontWeights.SemiBold });
		string played = run.FromLeaderboard == true ? "date unknown" : run.Started.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);
		_detailsCaption.Inlines.Add(new System.Windows.Documents.Run($"  ·  {played}  ·  {run.Source}. Click a dot in a graph to look at another run; in the day-by-day view a click picks that day's best.") { Foreground = dim });

		List<UIElement> cells = [];
		int longer = _runs.Count(r => r.Time > run.Time);
		cells.Add(Cell("Time survived", run.Time.ToString("0.0000", CultureInfo.InvariantCulture) + "s",
			(ReferenceEquals(run, best) ? "your best" : $"{Seconds(best.Time - run.Time)} short of your best")
			+ (_runs.Count > 1 ? $", {(longer == 0 ? "the" : Ordinal(longer + 1))} longest of {_runs.Count}" : "")));
		double minutes = run.Time / 60;
		cells.Add(Cell("Gems", Count(run.Gems), minutes > 0 ? $"{(run.Gems / minutes).ToString("0.0", CultureInfo.InvariantCulture)} a minute" : ""));
		cells.Add(run.Kills > 0 || run.KillsByType != null
			? Cell("Kills", Count(run.Kills), minutes > 0 ? $"{(run.Kills / minutes).ToString("0.0", CultureInfo.InvariantCulture)} a minute" : "")
			: Cell("Kills", "Not recorded", ""));
		cells.Add(run.DaggersFired > 0
			? Cell("Accuracy", (100.0 * run.DaggersHit / run.DaggersFired).ToString("0.0", CultureInfo.InvariantCulture) + "%", $"{Count(run.DaggersHit)} of {Count(run.DaggersFired)} daggers hit")
			: Cell("Accuracy", "Not recorded", ""));

		bool levelsKnown = run.GemsBySecond.Length > 0 || run.Level2 != null;
		for (int level = 2; level <= 4; level++)
		{
			cells.Add(run.LevelTime(level) is double at ? Cell($"Level {level} hand", Seconds(at), "into the run")
				: Cell($"Level {level} hand", levelsKnown ? "Not reached" : "Not recorded", ""));
		}

		cells.Add(GameNames.Death(run.DeathType) is string death
			? Cell("How it ended", death, GameNames.Killer(run.DeathType) ?? "")
			: Cell("How it ended", "Not recorded", "recorded for runs from now on"));

		IReadOnlyList<SpawnGroup> groups = SpawnSchedule.Current;
		int lastSpawn = SpawnSchedule.LastBefore(groups, run.Time);
		if (lastSpawn >= 0)
			cells.Add(Cell("Last spawn before the end", SpawnSchedule.Describe(groups[lastSpawn]), $"at {groups[lastSpawn].Time:0}s, {Seconds(run.Time - groups[lastSpawn].Time)} before the run ended"));
		if (run.EnemiesAliveMax is int alive)
			cells.Add(Cell("Most enemies alive", Count(alive), run.EnemiesAliveMaxTime is double when ? $"at {Seconds(when)}" : ""));
		if (run.HomingMax is int homing)
			cells.Add(Cell("Most homing daggers", Count(homing), run.HomingMaxTime is double when ? $"at {Seconds(when)}" : ""));
		if (run.GemsDespawned is int despawned && run.GemsEaten is int eaten)
			cells.Add(Cell("Gems lost", Count(despawned + eaten), $"{Count(despawned)} vanished, {Count(eaten)} eaten"));
		if (run.LeviathanDown is double leviathan)
			cells.Add(Cell("Leviathan killed", Seconds(leviathan), run.OrbDown is double orb ? $"Orb killed at {Seconds(orb)}" : "Orb not killed"));
		if (run.Rank is int rank)
			cells.Add(Cell("Leaderboard rank", Count(rank), run.LeaderboardChecked is DateTime asOf ? $"{run.Player}'s best, as of {asOf:d MMM yyyy}" : ""));
		Lay(_details, cells);

		// Kills by enemy type, most killed first. Only runs recorded as they were played have these.
		_killsByEnemy.Children.Clear();
		List<(string Name, int Count)> kinds = run.KillsByType == null ? [] : run.KillsByType
			.Select((count, index) => (Name: index < GameNames.EnemyKinds.Length ? GameNames.EnemyKinds[index] : "", Count: count))
			.Where(k => k.Count > 0 && k.Name.Length > 0)
			.OrderByDescending(k => k.Count)
			.ToList();
		_killsByEnemy.Visibility = kinds.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
		if (kinds.Count > 0)
		{
			_killsByEnemy.Children.Add(new TextBlock { Text = "Kills by enemy", Foreground = dim, FontSize = 12, Margin = new Thickness(0, 0, 0, 2) });
			WrapPanel list = new();
			foreach ((string name, int count) in kinds)
			{
				TextBlock item = new() { Margin = new Thickness(0, 0, 18, 2) };
				item.Inlines.Add(new System.Windows.Documents.Run(name + " ") { Foreground = dim });
				item.Inlines.Add(new System.Windows.Documents.Run(Count(count)) { FontWeight = FontWeights.SemiBold });
				list.Children.Add(item);
			}

			_killsByEnemy.Children.Add(list);
		}

		// Totals: what this log adds up to, and the lifetime figures from the latest leaderboard lookup.
		List<UIElement> totals = [];
		totals.Add(Cell("In this log", Duration(_runs.Sum(r => r.Time)), $"{Count(_runs.Count)} run{(_runs.Count == 1 ? "" : "s")}; restarts and runs under {RunRecorder.ShortestLoggedRun:0}s aren't logged"));
		if (run.FromLeaderboard != true)
		{
			List<RunRecord> upTo = _runs.Where(r => r.FromLeaderboard != true && r.Started <= run.Started).ToList();
			totals.Add(Cell("Logged up to this run", Duration(upTo.Sum(r => r.Time)), $"{Count(upTo.Count)} run{(upTo.Count == 1 ? "" : "s")}, this one included"));
		}

		RunRecord? ranked = _runs.Where(r => r.Lifetime != null).OrderByDescending(r => r.LeaderboardChecked).FirstOrDefault();
		if (ranked?.Lifetime is LifetimeTotals life)
		{
			string asOf = ranked.LeaderboardChecked is DateTime checkedOn ? $", as of {checkedOn:d MMM yyyy}" : "";
			totals.Add(Cell("Lifetime, all runs ever", Duration(life.Seconds), $"{ranked.Player} on the leaderboard{asOf}"));
			totals.Add(Cell("Lifetime runs", Count(life.Deaths), life.Deaths > 0 ? $"{Seconds(life.Seconds / life.Deaths)} on average" : ""));
			totals.Add(Cell("Lifetime kills", Count(life.Kills), life.Deaths > 0 ? $"{(life.Kills / (double)life.Deaths).ToString("0.0", CultureInfo.InvariantCulture)} a run" : ""));
			totals.Add(Cell("Lifetime gems", Count(life.Gems), life.Deaths > 0 ? $"{(life.Gems / (double)life.Deaths).ToString("0.0", CultureInfo.InvariantCulture)} a run" : ""));
			if (life.DaggersFired > 0)
				totals.Add(Cell("Lifetime accuracy", (100.0 * life.DaggersHit / life.DaggersFired).ToString("0.0", CultureInfo.InvariantCulture) + "%", $"{Count(life.DaggersHit)} of {Count(life.DaggersFired)} daggers hit"));
		}
		else
		{
			totals.Add(Cell("Lifetime, all runs ever", "Not looked up", "press Add leaderboard best below"));
		}

		Lay(_totals, totals);
	}

	/// <summary>One labelled figure: a small label, the value, and a note under it.</summary>
	private static UIElement Cell(string label, string value, string note)
	{
		StackPanel panel = new() { Margin = new Thickness(0, 8, 14, 0) };
		panel.Children.Add(new TextBlock { Text = label, Foreground = Theme.Brush("Dim"), FontSize = 12 });
		panel.Children.Add(new TextBlock { Text = value, FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = value.Length > 24 ? value : null });
		if (note.Length > 0)
			panel.Children.Add(new TextBlock { Text = note, Foreground = Theme.Brush("Dim"), FontSize = 12, TextWrapping = TextWrapping.Wrap });
		return panel;
	}

	/// <summary>Lays figures out four to a row.</summary>
	private static void Lay(Grid grid, List<UIElement> cells)
	{
		const int columns = 4;
		grid.Children.Clear();
		grid.RowDefinitions.Clear();
		if (grid.ColumnDefinitions.Count == 0)
		{
			for (int i = 0; i < columns; i++)
				grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
		}

		for (int i = 0; i < cells.Count; i++)
		{
			if (i % columns == 0)
				grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
			Grid.SetRow(cells[i], i / columns);
			Grid.SetColumn(cells[i], i % columns);
			grid.Children.Add(cells[i]);
		}
	}

	private static string Count(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

	private static string Ordinal(int n) => n + ((n % 100) is >= 11 and <= 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

	/// <summary>A length of time in the two largest units that matter: 31h 12m, 21m 40s, or 42s.</summary>
	private static string Duration(double seconds)
	{
		TimeSpan span = TimeSpan.FromSeconds(Math.Round(seconds));
		return span.TotalHours >= 1 ? $"{(int)span.TotalHours:N0}h {span.Minutes}m"
			: span.TotalMinutes >= 1 ? $"{span.Minutes}m {span.Seconds}s"
			: $"{span.Seconds}s";
	}

	/// <summary>
	/// The count behind the deaths graph: the spawns that most often were the last thing to arrive
	/// before a run ended, as ranked bars.
	/// </summary>
	private void FillDeadliest()
	{
		_deadliest.Children.Clear();
		_deadliest.RowDefinitions.Clear();
		_deadliest.ColumnDefinitions.Clear();

		IReadOnlyList<SpawnGroup> groups = SpawnSchedule.Current;
		List<(SpawnGroup Group, int Deaths)> ranked = _runs
			.Select(r => SpawnSchedule.LastBefore(groups, r.Time))
			.Where(index => index >= 0)
			.GroupBy(index => index)
			.Select(g => (groups[g.Key], g.Count()))
			.OrderByDescending(x => x.Item2)
			.ThenBy(x => x.Item1.Time)
			.Take(5)
			.ToList();
		if (ranked.Count == 0)
			return;

		_deadliest.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
		_deadliest.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
		_deadliest.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

		Brush dim = Theme.Brush("Dim");
		_deadliest.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
		TextBlock heading = new() { Text = "Last spawn before the run ended", Foreground = dim, FontSize = 12, Margin = new Thickness(0, 0, 0, 3) };
		_deadliest.Children.Add(heading);
		TextBlock unit = new() { Text = "Runs", Foreground = dim, FontSize = 12, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 0, 0, 3) };
		Grid.SetColumn(unit, 2);
		_deadliest.Children.Add(unit);

		int most = ranked[0].Deaths;
		foreach ((SpawnGroup group, int count) in ranked)
		{
			int row = _deadliest.RowDefinitions.Count;
			_deadliest.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

			string when = group.Wave > 0 ? $"{group.Time:0}s (loop {group.Wave})" : $"{group.Time:0}s";
			TextBlock name = new() { Text = $"{when} {SpawnSchedule.Describe(group)}", TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 12, 3) };
			Grid.SetRow(name, row);
			_deadliest.Children.Add(name);

			// A thin bar from a shared baseline, as long as this spawn's share of the worst one.
			Grid track = new() { VerticalAlignment = VerticalAlignment.Center };
			track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(count, GridUnitType.Star) });
			track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(most - count, GridUnitType.Star) });
			track.Children.Add(new Border { Height = 8, Background = Theme.Brush("Hot"), CornerRadius = new CornerRadius(0, 4, 4, 0) });
			Grid.SetRow(track, row);
			Grid.SetColumn(track, 1);
			_deadliest.Children.Add(track);

			TextBlock number = new() { Text = count.ToString(CultureInfo.InvariantCulture), TextAlignment = TextAlignment.Right, MinWidth = 34, Margin = new Thickness(10, 3, 0, 3) };
			Grid.SetRow(number, row);
			Grid.SetColumn(number, 2);
			_deadliest.Children.Add(number);
		}
	}

	private void FillTiles(RunRecord best)
	{
		RunRecord last = _runs[^1];
		_tiles.Children.Clear();
		_tiles.Children.Add(Tile("Runs logged", _runs.Count.ToString("N0", CultureInfo.InvariantCulture), _runs.FirstOrDefault(r => r.FromLeaderboard != true) is RunRecord first ? $"since {first.Started:d MMM yyyy}" : "from the leaderboard"));
		_tiles.Children.Add(Tile("Best run", Seconds(best.Time), $"{best.Gems} gems, {(best.FromLeaderboard == true ? "from the leaderboard" : best.Started.ToString("d MMM yyyy"))}"));
		_tiles.Children.Add(Tile("Latest run", Seconds(last.Time), ReferenceEquals(last, best) ? "your best so far" : $"{Seconds(best.Time - last.Time)} short of your best"));

		Milestone? next = _milestones.Where(m => m.Kind == MilestoneKind.Time && m.Value > best.Time).OrderBy(m => m.Value).FirstOrDefault();
		_tiles.Children.Add(next != null
			? Tile("Next milestone", next.DisplayName, $"{Seconds(next.Value - best.Time)} past your best")
			: Tile("Next milestone", "All reached", "every time mark in the list"));
	}

	private static UIElement Tile(string label, string value, string note)
	{
		StackPanel panel = new();
		panel.Children.Add(new TextBlock { Text = label, Foreground = Theme.Brush("Dim"), FontSize = 12 });
		panel.Children.Add(new TextBlock { Text = value, FontSize = 22, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 1) });
		panel.Children.Add(new TextBlock { Text = note, Foreground = Theme.Brush("Dim"), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis });
		return new Border
		{
			Background = Theme.Brush("Panel"),
			BorderBrush = Theme.Brush("Edge"),
			BorderThickness = new Thickness(1),
			Padding = new Thickness(12, 8, 12, 9),
			Margin = new Thickness(0, 0, 8, 0),
			Child = panel,
		};
	}

	/// <summary>The table behind the run graph: each milestone's target, what the run did, and the gap.</summary>
	private void FillTable(RunRecord run)
	{
		_table.Children.Clear();
		_table.RowDefinitions.Clear();
		_table.ColumnDefinitions.Clear();
		_table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.2, GridUnitType.Star) });
		for (int i = 0; i < 3; i++)
			_table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

		Brush dim = Theme.Brush("Dim");
		AddRow(["Milestone", "Target", "This run", "Difference"], [dim, dim, dim, dim], header: true);

		foreach (Milestone m in _milestones)
		{
			string target = m.Reference is double reference ? (m.HigherIsBetter ? Measure(m, reference) : "by " + Measure(m, reference)) : "";
			double? result = run.ResultAt(m);
			string did;
			string difference = "";
			Brush differenceBrush = dim;

			if (result is double measured)
			{
				did = Measure(m, measured);
				if (m.Reference is double r)
				{
					double gap = measured - r;
					bool good = m.HigherIsBetter ? gap >= 0 : gap <= 0;
					// The sign and the word carry the meaning; the colour only repeats it.
					difference = Math.Abs(gap) < 0.05 ? "on target"
						: m.HigherIsBetter ? $"{gap:+0;-0} gems, {(good ? "ahead" : "behind")}"
						: $"{Math.Abs(gap).ToString("0.0", CultureInfo.InvariantCulture)}s {(good ? "early" : "late")}";
					differenceBrush = good ? Theme.Brush("Ahead") : Theme.Brush("Hot");
				}
			}
			else if (m.Kind == MilestoneKind.Kills)
			{
				did = "not in the log";
			}
			else
			{
				did = "not reached";
				if (m.Kind == MilestoneKind.Time)
					difference = $"{Seconds(m.Value - run.Time)} short";
			}

			Brush ink = result != null ? Theme.Brush("Bone") : dim;
			AddRow([m.DisplayName, target, did, difference], [ink, dim, ink, differenceBrush], header: false);
		}
	}

	private void AddRow(string[] cells, Brush[] brushes, bool header)
	{
		int row = _table.RowDefinitions.Count;
		_table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
		if (!header)
		{
			Border rule = new() { BorderBrush = Theme.Brush("GridLine"), BorderThickness = new Thickness(0, 1, 0, 0) };
			Grid.SetRow(rule, row);
			Grid.SetColumnSpan(rule, cells.Length);
			_table.Children.Add(rule);
		}

		for (int column = 0; column < cells.Length; column++)
		{
			TextBlock text = new()
			{
				Text = cells[column],
				Foreground = brushes[column],
				FontSize = header ? 12 : 13,
				TextTrimming = TextTrimming.CharacterEllipsis,
				TextAlignment = column == 0 ? TextAlignment.Left : TextAlignment.Right,
				Margin = new Thickness(column == 0 ? 0 : 12, 4, 0, 4),
			};
			Grid.SetRow(text, row);
			Grid.SetColumn(text, column);
			_table.Children.Add(text);
		}
	}

	private static string Measure(Milestone milestone, double value) => milestone.HigherIsBetter
		? value.ToString("0", CultureInfo.InvariantCulture) + " gems"
		: Seconds(value);

	private static string Seconds(double value) => value.ToString("0.0", CultureInfo.InvariantCulture) + "s";
}
