using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DevilsAdvocate;

/// <summary>
/// The player's logged runs as graphs: how long each run lasted, with the milestones drawn across it,
/// and one run's gems through time against the milestone targets, with a table of the differences.
/// </summary>
public sealed class ProgressWindow : Window
{
	private IReadOnlyList<Milestone> _milestones;
	private readonly bool _live;
	private List<RunRecord> _runs;
	private int _selected;

	private readonly UniformGrid _tiles = new() { Rows = 1, Margin = new Thickness(0, 0, 0, 10) };
	private readonly HistoryChart _history = new() { Height = 250, Margin = new Thickness(6) };
	private readonly RunChart _runChart = new() { Height = 290, Margin = new Thickness(6) };
	private readonly TextBlock _runCaption = new() { Foreground = Theme.Brush("Dim"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 6, 8, 0) };
	private readonly Grid _table = new() { Margin = new Thickness(8, 6, 8, 8) };
	private readonly StackPanel _charts = new();
	private readonly TextBlock _empty = new()
	{
		Text = "No runs logged yet. Play a run with Devil's Advocate open and it will appear here when you die. " +
			"Runs you have saved as replays in the game can be brought in with the button below.",
		TextWrapping = TextWrapping.Wrap,
		Foreground = Theme.Brush("Dim"),
		Margin = new Thickness(4, 30, 4, 30),
		HorizontalAlignment = HorizontalAlignment.Center,
	};
	private readonly TextBlock _status = new() { Foreground = Theme.Brush("Dim"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

	/// <param name="milestones">The milestone list to draw over the graphs.</param>
	/// <param name="runs">Runs to show. Null reads the log and keeps up with it as runs are added.</param>
	public ProgressWindow(IReadOnlyList<Milestone> milestones, IReadOnlyList<RunRecord>? runs = null)
	{
		_milestones = milestones;
		_live = runs == null;
		_runs = runs?.ToList() ?? RunLog.Load();
		_selected = _runs.Count - 1;

		Title = "Devil's Advocate progress";
		Theme.Apply(this);
		ShowInTaskbar = false;
		MinWidth = 760;
		MinHeight = 420;
		Rect work = SystemParameters.WorkArea;
		Width = Math.Min(1040, work.Width - 40);
		Height = Math.Min(1000, work.Height - 40);
		WindowStartupLocation = WindowStartupLocation.CenterScreen;

		_history.RunPicked += index =>
		{
			_selected = index;
			Refresh();
		};

		_charts.Children.Add(_tiles);
		_charts.Children.Add(Group("Time survived, run by run (seconds)", _history));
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

		DockPanel footer = new() { Margin = new Thickness(12, 8, 12, 12) };
		DockPanel.SetDock(folder, Dock.Right);
		DockPanel.SetDock(import, Dock.Right);
		footer.Children.Add(folder);
		footer.Children.Add(import);
		footer.Children.Add(_status);

		DockPanel root = new();
		DockPanel.SetDock(footer, Dock.Bottom);
		root.Children.Add(footer);
		root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body });
		Content = root;

		if (_live)
		{
			RunLog.Changed += OnLogChanged;
			Closed += (_, _) => RunLog.Changed -= OnLogChanged;
		}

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
		_history.Show(_runs, _milestones, _selected);
		_runChart.Show(run, best, _milestones);
		_runCaption.Text = $"Run {_selected + 1} of {_runs.Count}, {run.Started:d MMM yyyy HH:mm}"
			+ (ReferenceEquals(run, best) ? ", your best." : ".")
			+ " Click a dot in the graph above to look at another run.";
		FillTable(run);
	}

	private void FillTiles(RunRecord best)
	{
		RunRecord last = _runs[^1];
		_tiles.Children.Clear();
		_tiles.Children.Add(Tile("Runs logged", _runs.Count.ToString("N0", CultureInfo.InvariantCulture), $"since {_runs[0].Started:d MMM yyyy}"));
		_tiles.Children.Add(Tile("Best run", Seconds(best.Time), $"{best.Gems} gems, {best.Started:d MMM yyyy}"));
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
