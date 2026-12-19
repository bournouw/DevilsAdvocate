using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;

namespace DevilsAdvocate;

/// <summary>
/// The app's taskbar window. It owns the overlay. On the left, everything about the overlay is set up:
/// layout, the milestone list, and building milestones from a leaderboard replay or a replay file.
/// On the right are the graphs of the player's logged runs.
/// </summary>
public sealed class SettingsWindow : Window
{
	/// <summary>Width of the settings column; the progress graphs take the rest of the window.</summary>
	private const double SettingsWidth = 680;

	private OverlayConfig _config;
	private OverlayWindow _overlay;
	private string? _referenceName;
	private bool _placed;
	private readonly ProgressView _progress;
	private readonly ObservableCollection<Milestone> _rows = [];

	private readonly ComboBox _side = new() { Width = 120 };
	private readonly TextBox _edgeMargin = Number();
	private readonly TextBox _y = Number();
	private readonly TextBox _width = Number();
	private readonly TextBox _scale = Number();
	private readonly TextBox _opacity = Number();
	private readonly TextBox _splitRows = Number();
	private readonly TextBox _lookahead = Number();
	private readonly TextBox _warn = Number();
	private readonly TextBox _rank = Number();
	private readonly CheckBox _showSplits = Check("Show milestone splits");
	private readonly CheckBox _showTimer = Check("Show the run timer");
	private readonly CheckBox _showSpawns = Check("Show upcoming spawns");
	private readonly CheckBox _cue = Check("Pulse before a spawn and flash when it happens");
	private readonly CheckBox _borderCue = Check("Also flash a red border around the whole game window");
	private readonly TextBox _borderThickness = Number();
	private readonly CheckBox _accuracy = Check("Show accuracy");
	private readonly CheckBox _replays = Check("Also show the overlay while watching replays");
	private readonly CheckBox _keepRows = Check("Keep my rows and only fill in their reference values");
	private readonly DataGrid _grid = new();
	private readonly TextBlock _referenceLabel = new() { Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap };
	private readonly TextBlock _statusText = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
	private readonly List<Button> _buildButtons = [];

	/// <param name="config">The saved settings.</param>
	/// <param name="runs">Runs for the progress graphs. Null uses the run log and keeps up with it.</param>
	public SettingsWindow(OverlayConfig config, IReadOnlyList<RunRecord>? runs = null)
	{
		_config = config;

		Title = "Devil's Advocate";
		Theme.Apply(this);
		MinWidth = SettingsWidth + 520;
		MinHeight = 420;
		_progress = new ProgressView(config.Milestones ?? MilestoneBuilder.Defaults(), runs, config.HistoryByDay);
		_progress.HistoryViewChanged += byDay =>
		{
			// Remembered straight away, without waiting for Apply: it's a view choice, not an overlay setting.
			_config.HistoryByDay = byDay;
			try
			{
				_config.Save();
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				// Not remembered for next time; the graph has still switched.
			}
		};
		// Starts on the taskbar, out of the way; click the taskbar button to open it.
		WindowState = WindowState.Minimized;
		StateChanged += (_, _) => PlaceOnFirstOpen();

		_side.Items.Add("Right edge");
		_side.Items.Add("Left edge");
		Content = Build();
		LoadControls(config);

		_overlay = new OverlayWindow(config);
		_overlay.Show();
		Closed += (_, _) => _overlay.Close();
	}

	/// <summary>Opens this window when the exe is started again while this copy is running. Throws if the window has been closed.</summary>
	public void OpenFromSecondLaunch()
	{
		if (PresentationSource.FromVisual(this) == null)
			throw new InvalidOperationException("The settings window is closed.");

		if (WindowState == WindowState.Minimized)
			WindowState = WindowState.Normal;
		Activate();
	}

	/// <summary>
	/// A window created minimized gets whatever size and position Windows picks when it's first restored,
	/// so the real size is set at that moment: centred on the primary screen and no taller than it.
	/// </summary>
	private void PlaceOnFirstOpen()
	{
		if (_placed || WindowState != WindowState.Normal)
			return;

		_placed = true;
		Rect work = SystemParameters.WorkArea;
		Width = Math.Min(SettingsWidth + 1000, work.Width - 40);
		Height = Math.Min(1000, work.Height - 40);
		Left = work.Left + (work.Width - Width) / 2;
		Top = work.Top + (work.Height - Height) / 2;
	}

	private static TextBox Number() => new() { Width = 70, VerticalContentAlignment = VerticalAlignment.Center };

	private static CheckBox Check(string text) => new() { Content = text, Margin = new Thickness(0, 4, 0, 4) };

	private UIElement Build()
	{
		StackPanel sections = new() { Margin = new Thickness(12) };

		Grid layout = Form();
		AddRow(layout, "Side of the game window", _side);
		AddRow(layout, "Distance from that edge", _edgeMargin, "pixels");
		AddRow(layout, "Distance from the top", _y, "pixels");
		AddRow(layout, "Panel width", _width, "pixels");
		AddRow(layout, "Size", _scale, "1 is normal, 1.5 is half as big again");
		AddRow(layout, "Background opacity", _opacity, "0 is see-through, 1 is solid");
		sections.Children.Add(Group("Layout", layout));

		StackPanel show = new() { Margin = new Thickness(6) };
		show.Children.Add(_showSplits);
		show.Children.Add(_showTimer);
		show.Children.Add(_showSpawns);
		show.Children.Add(_accuracy);
		show.Children.Add(_replays);
		Grid rows = Form();
		rows.Margin = new Thickness(0, 4, 0, 0);
		AddRow(rows, "Milestone rows shown", _splitRows, "the list scrolls as the run goes on");
		show.Children.Add(rows);
		sections.Children.Add(Group("Sections", show));

		Grid spawns = Form();
		AddRow(spawns, "Spawn groups listed", _lookahead, "counting the next one");
		AddRow(spawns, "Warning starts", _warn, "seconds before a spawn");
		StackPanel spawnPanel = new();
		spawnPanel.Children.Add(spawns);
		_cue.Margin = new Thickness(6, 0, 6, 4);
		spawnPanel.Children.Add(_cue);
		_borderCue.Margin = new Thickness(6, 0, 6, 0);
		spawnPanel.Children.Add(_borderCue);
		Grid border = Form();
		AddRow(border, "Border thickness", _borderThickness, "pixels");
		spawnPanel.Children.Add(border);
		// The border is part of the cue, so it can't be on without it.
		_cue.Checked += (_, _) => _borderCue.IsEnabled = true;
		_cue.Unchecked += (_, _) => _borderCue.IsEnabled = false;
		sections.Children.Add(Group("Spawns", spawnPanel));

		sections.Children.Add(Group("Milestones", BuildMilestones()));

		sections.Children.Add(new TextBlock
		{
			Text = "Hotkeys: Ctrl+Shift+F9 shows or hides the overlay, Ctrl+Shift+F10 quits, Ctrl+Shift+F11 makes a windowed game borderless fullscreen. Closing this window quits too.",
			TextWrapping = TextWrapping.Wrap,
			Foreground = Theme.Brush("Dim"),
			Margin = new Thickness(2, 8, 2, 0),
		});

		Button apply = new() { Content = "Apply and save", Padding = new Thickness(16, 5, 16, 5), IsDefault = true, Margin = new Thickness(8, 0, 0, 0) };
		apply.Click += (_, _) => Apply();
		Button quit = new() { Content = "Quit", Padding = new Thickness(16, 5, 16, 5), Margin = new Thickness(8, 0, 0, 0) };
		quit.Click += (_, _) => Close();

		DockPanel footer = new() { Margin = new Thickness(12, 8, 12, 12) };
		DockPanel.SetDock(quit, Dock.Right);
		DockPanel.SetDock(apply, Dock.Right);
		footer.Children.Add(quit);
		footer.Children.Add(apply);
		footer.Children.Add(_statusText);

		DockPanel root = new();
		DockPanel.SetDock(footer, Dock.Bottom);
		root.Children.Add(footer);
		root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = sections });

		// Settings on the left at a fixed width; the progress graphs get everything to the right of them.
		Border progress = new() { BorderBrush = Theme.Brush("Edge"), BorderThickness = new Thickness(1, 0, 0, 0), Child = _progress };
		Grid split = new();
		split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SettingsWidth) });
		split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
		Grid.SetColumn(progress, 1);
		split.Children.Add(root);
		split.Children.Add(progress);
		return split;
	}

	private UIElement BuildMilestones()
	{
		_grid.AutoGenerateColumns = false;
		_grid.CanUserAddRows = false;
		_grid.CanUserSortColumns = false;
		_grid.CanUserReorderColumns = false;
		_grid.HeadersVisibility = DataGridHeadersVisibility.Column;
		_grid.SelectionMode = DataGridSelectionMode.Single;
		_grid.Height = 240;
		_grid.ItemsSource = _rows;
		_grid.Columns.Add(new DataGridComboBoxColumn
		{
			Header = "Type",
			ItemsSource = Enum.GetValues(typeof(MilestoneKind)),
			SelectedItemBinding = new Binding(nameof(Milestone.Kind)),
			ElementStyle = Theme.Style("GridComboText"),
			EditingElementStyle = Theme.Style("GridComboEdit"),
			Width = 80,
		});
		_grid.Columns.Add(new DataGridTextColumn { Header = "Target", Binding = new Binding(nameof(Milestone.Value)), Width = 70, EditingElementStyle = Theme.Style("GridEditBox") });
		_grid.Columns.Add(new DataGridComboBoxColumn
		{
			Header = "Kills of",
			ItemsSource = new[] { MilestoneBuilder.AnyEnemy }.Concat(MilestoneBuilder.EnemyChoices.Keys).ToArray(),
			SelectedItemBinding = new Binding(nameof(Milestone.EnemyChoice)),
			ElementStyle = Theme.Style("GridComboText"),
			EditingElementStyle = Theme.Style("GridComboEdit"),
			Width = 100,
		});
		_grid.Columns.Add(new DataGridTextColumn { Header = "Label (optional)", Binding = new Binding(nameof(Milestone.Name)) { TargetNullValue = "" }, Width = new DataGridLength(1, DataGridLengthUnitType.Star), EditingElementStyle = Theme.Style("GridEditBox") });
		_grid.Columns.Add(new DataGridTextColumn { Header = "Reference", Binding = new Binding(nameof(Milestone.Reference)) { TargetNullValue = "" }, Width = 78, EditingElementStyle = Theme.Style("GridEditBox") });

		// A reference is gems on a Time row and seconds on every other, so each row says which.
		Style unit = new(typeof(TextBlock));
		unit.Setters.Add(new Setter(TextBlock.ForegroundProperty, Theme.Brush("Dim")));
		_grid.Columns.Add(new DataGridTextColumn
		{
			Header = "in",
			Binding = new Binding(nameof(Milestone.ReferenceUnit)) { Mode = BindingMode.OneWay },
			IsReadOnly = true,
			Width = 72,
			ElementStyle = unit,
		});

		StackPanel rowButtons = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
		rowButtons.Children.Add(SmallButton("Add", () =>
		{
			_rows.Add(new Milestone { Kind = MilestoneKind.Time, Value = 60 });
			_grid.SelectedIndex = _rows.Count - 1;
		}));
		rowButtons.Children.Add(SmallButton("Remove", () =>
		{
			int i = _grid.SelectedIndex;
			if (i >= 0 && Commit())
				_rows.RemoveAt(i);
		}));
		rowButtons.Children.Add(SmallButton("Move up", () => MoveSelected(-1)));
		rowButtons.Children.Add(SmallButton("Move down", () => MoveSelected(1)));
		rowButtons.Children.Add(SmallButton("Reset to the built-in list", () =>
		{
			if (!Commit())
				return;
			SetRows(MilestoneBuilder.Defaults());
			SetReference(null);
			Status("Milestones reset. Press Apply and save to use them.");
		}));

		Button fromLeaderboard = SmallButton("Build from this player's replay", () => _ = BuildFromLeaderboardAsync());
		Button fromFile = SmallButton("Build from a replay file…", () => _ = BuildFromFileAsync());
		_buildButtons.Add(fromLeaderboard);
		_buildButtons.Add(fromFile);

		StackPanel leaderboard = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
		leaderboard.Children.Add(new TextBlock { Text = "Leaderboard rank", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
		_rank.Width = 60;
		_rank.Text = "1";
		leaderboard.Children.Add(_rank);
		leaderboard.Children.Add(fromLeaderboard);
		leaderboard.Children.Add(fromFile);

		StackPanel panel = new() { Margin = new Thickness(6) };
		panel.Children.Add(_referenceLabel);
		panel.Children.Add(_grid);
		panel.Children.Add(rowButtons);
		panel.Children.Add(new TextBlock
		{
			Text = "Type and Target say what has to happen: Level 2 to 4, a number of Gems or Kills, or a Time in seconds. " +
				"For Kills, \"Kills of\" can narrow it to one enemy, such as 1 Gigapede. " +
				"Reference is what to compare against, and the column after it gives its unit: for a Time row, the gems to have by then; " +
				"for every other row, the seconds to get there by (Level 3 with a reference of 174 means level 3 by 174 seconds). " +
				"The overlay shows how far ahead or behind you are. " +
				"Leave Reference empty to track a milestone without comparing.",
			TextWrapping = TextWrapping.Wrap,
			Foreground = Theme.Brush("Dim"),
			Margin = new Thickness(0, 8, 0, 8),
		});
		panel.Children.Add(new TextBlock { Text = "Build the list from a replay", FontWeight = FontWeights.SemiBold });
		panel.Children.Add(leaderboard);
		panel.Children.Add(_keepRows);
		return panel;
	}

	private static GroupBox Group(string header, UIElement content) => new() { Header = header, Content = content, Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(2) };

	private static Grid Form()
	{
		Grid grid = new() { Margin = new Thickness(6) };
		grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
		grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
		return grid;
	}

	private static void AddRow(Grid grid, string label, FrameworkElement control, string? hint = null)
	{
		int row = grid.RowDefinitions.Count;
		grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

		TextBlock text = new() { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4) };
		Grid.SetRow(text, row);
		grid.Children.Add(text);

		StackPanel cell = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
		cell.Children.Add(control);
		if (hint != null)
			cell.Children.Add(new TextBlock { Text = hint, Foreground = Theme.Brush("Dim"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
		Grid.SetRow(cell, row);
		Grid.SetColumn(cell, 1);
		grid.Children.Add(cell);
	}

	private static Button SmallButton(string text, Action onClick)
	{
		Button button = new() { Content = text, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 0) };
		button.Click += (_, _) => onClick();
		return button;
	}

	/// <summary>Puts a config's values into the controls.</summary>
	private void LoadControls(OverlayConfig config)
	{
		_side.SelectedIndex = config.Side.Trim().Equals("left", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
		_edgeMargin.Text = Text(config.EdgeMargin);
		_y.Text = Text(config.Y);
		_width.Text = Text(config.Width);
		_scale.Text = Text(config.Scale);
		_opacity.Text = Text(config.Opacity);
		_splitRows.Text = config.SplitRows.ToString(CultureInfo.InvariantCulture);
		_lookahead.Text = config.Lookahead.ToString(CultureInfo.InvariantCulture);
		_warn.Text = Text(config.WarnSeconds);
		_showSplits.IsChecked = config.ShowSplits;
		_showTimer.IsChecked = config.ShowTimer;
		_showSpawns.IsChecked = config.ShowSpawns;
		_cue.IsChecked = config.SpawnCue;
		_borderCue.IsChecked = config.BorderCue;
		_borderCue.IsEnabled = config.SpawnCue;
		_borderThickness.Text = Text(config.BorderCueThickness);
		_accuracy.IsChecked = config.ShowAccuracy;
		_replays.IsChecked = config.ShowInReplays;
		SetRows(config.Milestones ?? MilestoneBuilder.Defaults());
		SetReference(config.ReferenceName);
	}

	private static string Text(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

	private void SetRows(IEnumerable<Milestone> milestones)
	{
		_rows.Clear();
		foreach (Milestone m in milestones)
			_rows.Add(new Milestone { Kind = m.Kind, Value = m.Value, Enemy = m.Enemy, Name = m.Name, Reference = m.Reference });
	}

	private void SetReference(string? name)
	{
		_referenceName = string.IsNullOrWhiteSpace(name) ? null : name;
		_referenceLabel.Text = _referenceName == null
			? "Not comparing against a replay. The built-in list is a road map to 500 seconds; edit it, or build a list from a replay below."
			: "Comparing against: " + _referenceName;
	}

	/// <summary>Finishes any cell being edited so the table's values are current. False if the cell holds something that can't be used.</summary>
	private bool Commit()
	{
		if (_grid.CommitEdit(DataGridEditingUnit.Row, true))
			return true;

		Status("Finish or correct the milestone cell you're editing first.");
		return false;
	}

	private void MoveSelected(int by)
	{
		int from = _grid.SelectedIndex;
		int to = from + by;
		if (from < 0 || to < 0 || to >= _rows.Count || !Commit())
			return;

		_rows.Move(from, to);
		_grid.SelectedIndex = to;
	}

	private void Status(string text) => _statusText.Text = text;

	private void Apply()
	{
		if (!Commit())
			return;
		if (!TryRead(out OverlayConfig next, out string error))
		{
			Status(error);
			return;
		}

		_config = next;
		_overlay.Close();
		_overlay = new OverlayWindow(next);
		_overlay.Show();
		_progress.SetMilestones(next.Milestones ?? MilestoneBuilder.Defaults());

		try
		{
			next.Save();
			Status("Applied and saved.");
		}
		catch (Exception ex)
		{
			Status("Applied, but the settings file couldn't be saved: " + ex.Message);
		}
	}

	/// <summary>Reads the controls into a new config. False with a message if something isn't usable.</summary>
	private bool TryRead(out OverlayConfig config, out string error)
	{
		config = new OverlayConfig { X = _config.X, SpawnsetPath = _config.SpawnsetPath, HistoryByDay = _config.HistoryByDay };
		error = "";

		if (!Read(_edgeMargin, "Distance from that edge", -4000, 4000, out double edgeMargin, ref error) ||
			!Read(_y, "Distance from the top", -4000, 4000, out double y, ref error) ||
			!Read(_width, "Panel width", 200, 800, out double width, ref error) ||
			!Read(_scale, "Size", 0.5, 3, out double scale, ref error) ||
			!Read(_opacity, "Background opacity", 0, 1, out double opacity, ref error) ||
			!Read(_splitRows, "Milestone rows shown", 1, 40, out double splitRows, ref error) ||
			!Read(_lookahead, "Spawn groups listed", 1, 12, out double lookahead, ref error) ||
			!Read(_warn, "Warning starts", 0, 30, out double warn, ref error) ||
			!Read(_borderThickness, "Border thickness", 2, 200, out double borderThickness, ref error))
		{
			return false;
		}

		List<Milestone> milestones = [];
		for (int i = 0; i < _rows.Count; i++)
		{
			Milestone m = _rows[i];
			if (m.Kind == MilestoneKind.Level && m.Value is not (2 or 3 or 4))
			{
				error = $"Milestone row {i + 1}: a Level target must be 2, 3 or 4.";
				return false;
			}

			if (m.Value <= 0)
			{
				error = $"Milestone row {i + 1}: the target must be more than 0.";
				return false;
			}

			milestones.Add(new Milestone
			{
				Kind = m.Kind,
				Value = m.Value,
				Enemy = m.Kind == MilestoneKind.Kills ? m.Enemy : null,
				Name = string.IsNullOrWhiteSpace(m.Name) ? null : m.Name!.Trim(),
				Reference = m.Reference,
			});
		}

		config.Side = _side.SelectedIndex == 1 ? "left" : "right";
		config.EdgeMargin = edgeMargin;
		config.Y = y;
		config.Width = width;
		config.Scale = scale;
		config.Opacity = opacity;
		config.SplitRows = (int)splitRows;
		config.Lookahead = (int)lookahead;
		config.WarnSeconds = warn;
		config.ShowSplits = _showSplits.IsChecked == true;
		config.ShowTimer = _showTimer.IsChecked == true;
		config.ShowSpawns = _showSpawns.IsChecked == true;
		config.SpawnCue = _cue.IsChecked == true;
		config.BorderCue = _borderCue.IsChecked == true;
		config.BorderCueThickness = borderThickness;
		config.ShowAccuracy = _accuracy.IsChecked == true;
		config.ShowInReplays = _replays.IsChecked == true;
		// The built-in list unchanged isn't stored, so it keeps following the app's defaults.
		config.Milestones = _referenceName == null && MilestoneBuilder.IsDefault(milestones) ? null : milestones;
		config.ReferenceName = _referenceName;
		return true;
	}

	private static bool Read(TextBox box, string name, double min, double max, out double value, ref string error)
	{
		if (double.TryParse(box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value >= min && value <= max)
			return true;

		error = $"{name} must be a number from {Text(min)} to {Text(max)}.";
		return false;
	}

	private async Task BuildFromLeaderboardAsync()
	{
		if (!int.TryParse(_rank.Text.Trim(), out int rank) || rank < 1)
		{
			Status("Enter a leaderboard rank of 1 or more.");
			return;
		}

		if (!Commit())
			return;

		SetBusy(true);
		try
		{
			Status($"Looking up rank {rank}…");
			LeaderboardEntry entry = await Leaderboard.GetEntryAsync(rank);
			Status($"Downloading {entry.Name}'s replay…");
			byte[] bytes = await Leaderboard.DownloadReplayAsync(entry.PlayerId);
			ReplayData replay = await Task.Run(() => ReplayParser.Parse(bytes));
			UseReplay(replay, entry.Time, $"{entry.Name} {entry.Time.ToString("0.0", CultureInfo.InvariantCulture)}");
		}
		catch (Exception ex)
		{
			Status("Couldn't build from the leaderboard: " + ex.Message);
		}
		finally
		{
			SetBusy(false);
		}
	}

	private async Task BuildFromFileAsync()
	{
		if (!Commit())
			return;

		OpenFileDialog dialog = new() { Title = "Choose a Devil Daggers replay", Filter = "Devil Daggers replays (*.ddreplay)|*.ddreplay|All files (*.*)|*.*" };
		string replays = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DevilDaggers");
		if (Directory.Exists(replays))
			dialog.InitialDirectory = replays;
		if (dialog.ShowDialog(this) != true)
			return;

		SetBusy(true);
		try
		{
			string path = dialog.FileName;
			ReplayData replay = await Task.Run(() => ReplayParser.Parse(File.ReadAllBytes(path)));
			double finalTime = replay.HeaderTime > 0 ? replay.HeaderTime : replay.EndTime;
			string who = string.IsNullOrWhiteSpace(replay.PlayerName) ? Path.GetFileNameWithoutExtension(path) : replay.PlayerName;
			UseReplay(replay, finalTime, $"{who} {finalTime.ToString("0.0", CultureInfo.InvariantCulture)}");
		}
		catch (Exception ex)
		{
			Status("Couldn't read that replay: " + ex.Message);
		}
		finally
		{
			SetBusy(false);
		}
	}

	private void UseReplay(ReplayData replay, double finalTime, string referenceName)
	{
		if (_keepRows.IsChecked == true)
		{
			MilestoneBuilder.FillReferences(_rows, replay);
			_grid.Items.Refresh();
			Status($"Reference values filled in from {referenceName}. Press Apply and save to use them.");
		}
		else
		{
			SetRows(MilestoneBuilder.FromReplay(replay, finalTime));
			Status($"Built {_rows.Count} milestones from {referenceName}. Press Apply and save to use them.");
		}

		SetReference(referenceName);
	}

	private void SetBusy(bool busy)
	{
		foreach (Button button in _buildButtons)
			button.IsEnabled = !busy;
	}
}
