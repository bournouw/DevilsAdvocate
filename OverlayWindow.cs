using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace DevilsAdvocate;

public sealed record SpawnGroup(float Time, int Wave, IReadOnlyList<(Enemy Enemy, int Count)> Enemies);

/// <summary>
/// The in-game panel: a speedrun-timer style column with milestone splits, the run timer,
/// upcoming spawns and accuracy. Click-through and never takes focus.
/// </summary>
public sealed class OverlayWindow : Window
{
	private const int HotkeyToggle = 1;
	private const int HotkeyQuit = 2;
	private const int HotkeyBorderless = 3;

	/// <summary>Transparent room around the panel so the cue glow isn't clipped by the window edge.</summary>
	private const double GlowMargin = 22;
	/// <summary>How long the spawn section stays lit after a spawn, in game seconds.</summary>
	private const float FlashSeconds = 0.6f;

	// The game's look: black, blood red and bone.
	private static readonly Color BoneColor = Color.FromRgb(0xE0, 0xD6, 0xC2);
	private static readonly Color DimColor = Color.FromRgb(0x94, 0x89, 0x78);
	private static readonly Color HotColor = Color.FromRgb(0xFF, 0x34, 0x20);
	private static readonly Color AheadColor = Color.FromRgb(0x6F, 0xD3, 0x6A);
	private static readonly Color EdgeColor = Color.FromRgb(0x62, 0x0C, 0x0C);
	private static readonly Color TrackColor = Color.FromRgb(0x2E, 0x0A, 0x0A);
	private static readonly Color PanelColor = Color.FromRgb(0x07, 0x04, 0x04);
	private static readonly Color FlashColor = Color.FromRgb(0xA8, 0x08, 0x08);

	private static readonly Brush Bone = Frozen(BoneColor);
	private static readonly Brush Dim = Frozen(DimColor);
	private static readonly Brush Hot = Frozen(HotColor);
	private static readonly Brush Ahead = Frozen(AheadColor);
	private static readonly Brush Edge = Frozen(EdgeColor);
	private static readonly Brush CurrentRow = Frozen(Color.FromArgb(0x70, EdgeColor.R, EdgeColor.G, EdgeColor.B));
	private static readonly Dictionary<Enemy, Brush> EnemyBrushes = [];

	private readonly OverlayConfig _config;
	private readonly DispatcherTimer _timer;
	private readonly SplitTracker _tracker;

	private readonly Border _root;
	private readonly TextBlock _status;
	private readonly StackPanel _runPanel;

	private readonly List<(Border Row, TextBlock Name, TextBlock Delta, TextBlock Value)> _splitRows = [];
	private readonly TextBlock? _timerText;
	private readonly TextBlock _nextLabel = new();
	private readonly TextBlock _nextNames = new();
	private readonly TextBlock _nextCountdown = new();
	private readonly TextBlock _accuracyValue = new();
	private readonly TextBlock _accuracyDetail = new();
	private readonly List<(TextBlock Time, TextBlock Names)> _spawnRows = [];

	// Mutated every frame by the spawn cue.
	private readonly SolidColorBrush _panelBrush;
	private readonly SolidColorBrush _spawnBrush = new(Colors.Transparent);
	private readonly SolidColorBrush _edgeBrush;
	private readonly SolidColorBrush _barBrush;
	private readonly DropShadowEffect _glow;
	private readonly ScaleTransform _barScale = new(1, 1);
	private readonly ScaleTransform _countdownScale = new(1, 1);

	private IntPtr _hwnd;
	private Matrix _fromDevice = Matrix.Identity;
	private bool _userHidden;
	private int _frame;

	private GameMemory? _memory;
	private IntPtr _gameHwnd;
	private bool _locating;
	private DateTime _nextAttachAttempt = DateTime.MinValue;
	private bool _gameFontApplied;

	private string _notice = "";
	private DateTime _noticeUntil = DateTime.MinValue;

	private byte[]? _loadedHash;
	private string? _loadedPath;
	private List<SpawnGroup> _groups = [];
	private float[] _groupTimes = [];
	private float _timerStart;
	private int _shownSpawnIndex = -1;
	private int _shownFired = -1;
	private int _shownHit = -1;
	private int _shownSplitVersion = -1;
	private int _shownSplitStart = -1;

	public OverlayWindow(OverlayConfig config)
	{
		_config = config;
		_tracker = new SplitTracker(config.ShowSplits ? config.Milestones ?? MilestoneBuilder.Defaults() : []);

		Title = "Devil's Advocate overlay";
		WindowStyle = WindowStyle.None;
		AllowsTransparency = true;
		Background = Brushes.Transparent;
		Topmost = true;
		ShowInTaskbar = false;
		ShowActivated = false;
		ResizeMode = ResizeMode.NoResize;
		SizeToContent = SizeToContent.WidthAndHeight;
		Top = config.Y - GlowMargin;
		Left = (config.X ?? 0) - GlowMargin;

		// Every text block inherits these. Georgia stands in until the game's own font is found.
		FontFamily = new FontFamily("Georgia");
		FontWeight = FontWeights.Bold;
		Foreground = Bone;
		TryUseGameFont(null);

		byte alpha = (byte)Math.Clamp(config.Opacity * 255, 0, 255);
		_panelBrush = new SolidColorBrush(Color.FromArgb(alpha, PanelColor.R, PanelColor.G, PanelColor.B));
		_edgeBrush = new SolidColorBrush(EdgeColor);
		_barBrush = new SolidColorBrush(BoneColor);
		_glow = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 0, Opacity = 0.85, Color = Colors.Black };

		_status = new TextBlock { FontSize = 16, Foreground = Dim };
		_runPanel = new StackPanel { Width = Math.Clamp(config.Width, 200, 800) };

		if (_tracker.Splits.Count > 0)
			BuildSplits();

		if (config.ShowTimer)
		{
			_timerText = new TextBlock { FontSize = 36, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 2, 0, 0) };
			AddSection(_timerText);
		}

		if (config.ShowSpawns)
			BuildSpawns();

		if (config.ShowAccuracy)
		{
			StackPanel accuracyRow = new() { Orientation = Orientation.Horizontal };
			accuracyRow.Children.Add(new TextBlock { Text = "ACCURACY", FontSize = 14, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
			_accuracyValue.FontSize = 18;
			_accuracyValue.VerticalAlignment = VerticalAlignment.Center;
			_accuracyDetail.FontSize = 14;
			_accuracyDetail.Foreground = Dim;
			_accuracyDetail.VerticalAlignment = VerticalAlignment.Center;
			_accuracyDetail.Margin = new Thickness(12, 0, 0, 0);
			accuracyRow.Children.Add(_accuracyValue);
			accuracyRow.Children.Add(_accuracyDetail);
			AddSection(accuracyRow);
		}

		StackPanel content = new();
		content.Children.Add(_status);
		content.Children.Add(_runPanel);

		_root = new Border
		{
			Background = _panelBrush,
			BorderBrush = _edgeBrush,
			BorderThickness = new Thickness(2),
			Padding = new Thickness(12, 8, 12, 10),
			Margin = new Thickness(GlowMargin),
			Child = content,
			Effect = _glow,
			LayoutTransform = new ScaleTransform(config.Scale, config.Scale),
		};
		Content = _root;

		SizeChanged += (_, _) => Reposition();
		SourceInitialized += OnSourceInitialized;
		Closed += OnClosed;

		_timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
		_timer.Tick += (_, _) => Tick();
		_timer.Start();

		SetStatus("Waiting for Devil Daggers…");
	}

	private static Brush Frozen(Color color)
	{
		SolidColorBrush brush = new(color);
		brush.Freeze();
		return brush;
	}

	/// <summary>Adds a block to the panel with a rule above it, unless it's the first one.</summary>
	private void AddSection(UIElement element)
	{
		if (_runPanel.Children.Count > 0)
			_runPanel.Children.Add(new Border { Height = 1, Background = Edge, Margin = new Thickness(0, 7, 0, 7) });
		_runPanel.Children.Add(element);
	}

	private void BuildSplits()
	{
		StackPanel section = new();
		string title = !string.IsNullOrWhiteSpace(_config.ReferenceName) ? "VS " + _config.ReferenceName!.ToUpperInvariant()
			: _config.Milestones == null ? "ROAD TO 500"
			: "SPLITS";
		section.Children.Add(new TextBlock { Text = title, FontSize = 14, Foreground = Dim, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 4) });

		int visible = Math.Min(Math.Max(1, _config.SplitRows), _tracker.Splits.Count);
		for (int i = 0; i < visible; i++)
		{
			TextBlock name = new() { FontSize = 16, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
			TextBlock delta = new() { FontSize = 15, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
			TextBlock value = new() { FontSize = 16, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, MinWidth = 78, Margin = new Thickness(8, 0, 0, 0) };

			Grid grid = new();
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
			Grid.SetColumn(delta, 1);
			Grid.SetColumn(value, 2);
			grid.Children.Add(name);
			grid.Children.Add(delta);
			grid.Children.Add(value);

			Border row = new() { Padding = new Thickness(5, 2, 5, 2), Margin = new Thickness(-5, 0, -5, 0), Child = grid };
			section.Children.Add(row);
			_splitRows.Add((row, name, delta, value));
		}

		AddSection(section);
	}

	private void BuildSpawns()
	{
		_nextLabel.FontSize = 14;
		_nextLabel.Foreground = Dim;
		_nextLabel.VerticalAlignment = VerticalAlignment.Center;
		_nextCountdown.FontSize = 26;
		_nextCountdown.HorizontalAlignment = HorizontalAlignment.Right;
		_nextCountdown.VerticalAlignment = VerticalAlignment.Center;
		_nextCountdown.RenderTransform = _countdownScale;
		_nextCountdown.RenderTransformOrigin = new Point(1, 0.5);
		_nextNames.FontSize = 21;
		_nextNames.TextWrapping = TextWrapping.Wrap;

		Grid top = new();
		top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
		Grid.SetColumn(_nextCountdown, 1);
		top.Children.Add(_nextLabel);
		top.Children.Add(_nextCountdown);

		// Drains from full to empty over the gap between the previous spawn and the next one.
		Border barFill = new() { Background = _barBrush, RenderTransform = _barScale, RenderTransformOrigin = new Point(0, 0.5) };
		Border barTrack = new() { Height = 5, Background = Frozen(TrackColor), Margin = new Thickness(0, 6, 0, 5), Child = barFill };

		StackPanel section = new();
		section.Children.Add(top);
		section.Children.Add(_nextNames);
		section.Children.Add(barTrack);

		for (int i = 1; i < Math.Max(1, _config.Lookahead); i++)
		{
			TextBlock time = new() { FontSize = 15, Foreground = Dim, MinWidth = 62, Margin = new Thickness(0, 0, 8, 0) };
			TextBlock names = new() { FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis };
			Grid row = new() { Margin = new Thickness(0, 2, 0, 0) };
			row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
			row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
			Grid.SetColumn(names, 1);
			row.Children.Add(time);
			row.Children.Add(names);
			section.Children.Add(row);
			_spawnRows.Add((time, names));
		}

		// The cue lights this box, so it reaches the panel's edges.
		AddSection(new Border { Background = _spawnBrush, Padding = new Thickness(8, 5, 8, 6), Margin = new Thickness(-8, -5, -8, -6), Child = section });
	}

	private void OnSourceInitialized(object? sender, EventArgs e)
	{
		_hwnd = new WindowInteropHelper(this).Handle;
		HwndSource? source = HwndSource.FromHwnd(_hwnd);
		if (source?.CompositionTarget != null)
			_fromDevice = source.CompositionTarget.TransformFromDevice;

		// Click-through, no focus stealing, and out of Alt+Tab: the settings window is the app's taskbar presence.
		long ex = Native.GetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE).ToInt64();
		ex |= Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
		Native.SetWindowLongPtr(_hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));

		source?.AddHook(WndProc);
		uint mods = Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT;
		Native.RegisterHotKey(_hwnd, HotkeyToggle, mods, Native.VK_F9);
		Native.RegisterHotKey(_hwnd, HotkeyQuit, mods, Native.VK_F10);
		Native.RegisterHotKey(_hwnd, HotkeyBorderless, mods, Native.VK_F11);
	}

	private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
	{
		if (msg == Native.WM_HOTKEY)
		{
			int id = wParam.ToInt32();
			if (id == HotkeyToggle)
				_userHidden = !_userHidden;
			else if (id == HotkeyQuit)
				Application.Current?.Shutdown();
			else if (id == HotkeyBorderless)
				ShowNotice(GameWindow.ToggleBorderless(_gameHwnd));
			handled = true;
		}

		return IntPtr.Zero;
	}

	private void OnClosed(object? sender, EventArgs e)
	{
		_timer.Stop();
		if (_hwnd != IntPtr.Zero)
		{
			Native.UnregisterHotKey(_hwnd, HotkeyToggle);
			Native.UnregisterHotKey(_hwnd, HotkeyQuit);
			Native.UnregisterHotKey(_hwnd, HotkeyBorderless);
		}

		_memory?.Dispose();
	}

	private void Tick()
	{
		_frame++;

		// About once a second: borderless games can push themselves above us, and the game window can change.
		if (_frame % 60 == 0 && _hwnd != IntPtr.Zero)
		{
			Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
			if (_memory != null && !_locating && !Native.IsWindow(_gameHwnd))
				_gameHwnd = _memory.FindMainWindow();
		}

		// Follow the game window if it's moved or resized.
		if (_frame % 6 == 0)
			Reposition();

		if (_memory != null && _memory.HasExited)
		{
			Detach();
			SetStatus("Waiting for Devil Daggers…");
		}

		if (_memory == null)
		{
			TryAttach();
			return;
		}

		if (_locating)
			return;

		if (!_memory.TryRead(out GameStats stats))
		{
			// Lost the block (e.g. game restarting a level); look for it again.
			Detach();
			return;
		}

		Present(stats);
	}

	/// <summary>Decides what the overlay shows for one snapshot of the game's state.</summary>
	private void Present(GameStats stats)
	{
		if (DateTime.UtcNow < _noticeUntil)
		{
			SetStatus(_notice, Bone);
			return;
		}

		bool lobby = stats.GameStatus == GameMemory.StatusLobby;
		bool playing = stats.GameStatus == GameMemory.StatusPlaying && stats.IsPlayerAlive;
		bool dead = stats.GameStatus == GameMemory.StatusDead || (stats.GameStatus == GameMemory.StatusPlaying && !stats.IsPlayerAlive);
		bool replay = _config.ShowInReplays && stats.GameStatus is >= 5 and <= 8;
		if (!lobby && !playing && !dead && !replay)
		{
			ShowRoot(false);
			return;
		}

		EnsureSpawnset(stats.SurvivalHash);
		if (lobby)
			_tracker.Reset();
		else
			_tracker.Update(stats);

		ShowRun();
		UpdateSplits();
		if (_timerText != null)
			_timerText.Text = lobby ? "READY" : stats.Timer.ToString("0.0000", CultureInfo.InvariantCulture);
		UpdateAccuracy(stats.DaggersFired, stats.DaggersHit);
		if (_config.ShowSpawns)
			UpdateSpawns(stats.Timer, cue: _config.SpawnCue && !lobby && !dead);
	}

	private void Detach()
	{
		_memory?.Dispose();
		_memory = null;
		_gameHwnd = IntPtr.Zero;
		_loadedHash = null;
	}

	private void TryAttach()
	{
		if (_locating || DateTime.UtcNow < _nextAttachAttempt)
			return;

		_nextAttachAttempt = DateTime.UtcNow.AddSeconds(2);
		GameMemory? mem = GameMemory.TryOpen();
		if (mem == null)
		{
			SetStatus("Waiting for Devil Daggers…");
			return;
		}

		_locating = true;
		SetStatus("Found dd.exe, locating stats…");
		_memory = mem;
		TryUseGameFont(mem.GameDirectory);
		mem.LocateAsync().ContinueWith(t =>
		{
			Dispatcher.Invoke(() =>
			{
				_locating = false;
				if (t.IsCompletedSuccessfully && t.Result)
				{
					_gameHwnd = mem.FindMainWindow();
					Reposition();
					SetStatus($"Connected ({mem.LocateMethod})");
				}
				else
				{
					SetStatus("Couldn't find the game's stats block, retrying…");
					if (ReferenceEquals(_memory, mem))
						Detach();
				}
			});
		});
	}

	/// <summary>
	/// Switches to the font the game itself ships (core/goethebold.ttf). The file is copied to our own
	/// folder and loaded from there, so the overlay never holds a lock on the game's files.
	/// </summary>
	private void TryUseGameFont(string? gameDirectory)
	{
		if (_gameFontApplied)
			return;

		try
		{
			string cacheDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DevilsAdvocate");
			string cached = Path.Combine(cacheDirectory, "goethebold.ttf");
			if (!string.IsNullOrEmpty(gameDirectory))
			{
				string source = Path.Combine(gameDirectory, "core", "goethebold.ttf");
				if (File.Exists(source) && (!File.Exists(cached) || new FileInfo(cached).Length != new FileInfo(source).Length))
				{
					Directory.CreateDirectory(cacheDirectory);
					File.Copy(source, cached, true);
				}
			}

			if (!File.Exists(cached))
				return;

			Uri uri = new(cached);
			string? family = new GlyphTypeface(uri).FamilyNames.Values.FirstOrDefault();
			if (string.IsNullOrEmpty(family))
				return;

			FontFamily = new FontFamily(uri.AbsoluteUri + "#" + family);
			_gameFontApplied = true;
		}
		catch
		{
			// No game font: the fallback serif stays.
		}
	}

	private void EnsureSpawnset(byte[] hash)
	{
		if (_loadedHash != null && _loadedHash.AsSpan().SequenceEqual(hash))
			return;

		_loadedHash = hash;
		_loadedPath = ResolveSpawnsetPath(hash);
		_groups = [];
		_groupTimes = [];
		_timerStart = 0;
		_shownSpawnIndex = -1;

		if (_loadedPath == null)
			return;

		try
		{
			Spawnset spawnset = Spawnset.Parse(File.ReadAllBytes(_loadedPath));
			_groups = Group(spawnset.BuildSchedule());
			_groupTimes = _groups.Select(g => g.Time).ToArray();
			_timerStart = spawnset.SpawnVersion >= 6 ? spawnset.TimerStart : 0f;
		}
		catch
		{
			// Unreadable spawnset: the spawn section says so and the rest of the panel carries on.
			_loadedPath = null;
		}
	}

	private string? ResolveSpawnsetPath(byte[] hash)
	{
		if (!string.IsNullOrWhiteSpace(_config.SpawnsetPath))
			return File.Exists(_config.SpawnsetPath) ? _config.SpawnsetPath : null;

		string dir = _memory?.GameDirectory ?? "";
		string[] candidates =
		[
			Path.Combine(dir, "mods", "survival"), // custom spawnset, takes priority in game
			Path.Combine(dir, "dd", "survival"),   // default game spawnset
		];
		string[] existing = candidates.Where(File.Exists).ToArray();

		// Prefer the file whose MD5 matches the hash the game reports for the loaded spawnset.
		if (hash.Any(b => b != 0))
		{
			foreach (string path in existing)
			{
				try
				{
					if (MD5.HashData(File.ReadAllBytes(path)).AsSpan().SequenceEqual(hash))
						return path;
				}
				catch
				{
					// ignore unreadable file and try the next one
				}
			}
		}

		return existing.FirstOrDefault();
	}

	private static List<SpawnGroup> Group(List<ScheduledSpawn> schedule)
	{
		List<SpawnGroup> groups = [];
		int i = 0;
		while (i < schedule.Count)
		{
			float t = schedule[i].Time;
			int wave = schedule[i].Wave;
			List<Enemy> enemies = [];
			while (i < schedule.Count && schedule[i].Time - t < 0.05f)
			{
				enemies.Add(schedule[i].Enemy);
				i++;
			}

			List<(Enemy, int)> counted = enemies.GroupBy(e => e).Select(g => (g.Key, g.Count())).ToList();
			groups.Add(new SpawnGroup(t, wave, counted));
		}

		return groups;
	}

	/// <summary>
	/// Fills the visible milestone rows. The list scrolls so the milestone being worked on stays
	/// near the middle, with finished ones above it and upcoming ones below.
	/// </summary>
	private void UpdateSplits()
	{
		if (_splitRows.Count == 0)
			return;

		IReadOnlyList<SplitState> splits = _tracker.Splits;
		int current = _tracker.Current;
		int start = Math.Clamp(current - _splitRows.Count / 2, 0, Math.Max(0, splits.Count - _splitRows.Count));
		if (_tracker.Version == _shownSplitVersion && start == _shownSplitStart)
			return;

		_shownSplitVersion = _tracker.Version;
		_shownSplitStart = start;

		for (int r = 0; r < _splitRows.Count; r++)
		{
			(Border row, TextBlock name, TextBlock delta, TextBlock value) = _splitRows[r];
			int index = start + r;
			SplitState split = splits[index];
			Milestone m = split.Milestone;
			bool isCurrent = index == current;

			name.Text = m.DisplayName;
			name.Foreground = split.Achieved || isCurrent ? Bone : Dim;
			row.Background = isCurrent ? CurrentRow : Brushes.Transparent;

			if (split.Achieved)
			{
				value.Text = Measure(m, split.Measured);
				value.Foreground = Bone;
				if (m.Reference is double reference)
				{
					double difference = split.Measured - reference;
					bool good = m.HigherIsBetter ? difference >= 0 : difference <= 0;
					delta.Text = (difference < 0 ? "-" : "+") + Math.Abs(difference).ToString(m.HigherIsBetter ? "0" : "0.0", CultureInfo.InvariantCulture);
					delta.Foreground = good ? Ahead : Hot;
				}
				else
				{
					delta.Text = "";
				}
			}
			else
			{
				// Not reached yet: show what the reference run did, dimmed.
				delta.Text = "";
				value.Text = m.Reference is double reference ? Measure(m, reference) : "";
				value.Foreground = Dim;
			}
		}
	}

	/// <summary>A milestone's result as text: gems for time marks, seconds for everything else.</summary>
	private static string Measure(Milestone milestone, double value) => milestone.HigherIsBetter
		? value.ToString("0", CultureInfo.InvariantCulture) + " gems"
		: value.ToString("0.0", CultureInfo.InvariantCulture) + "s";

	private void UpdateSpawns(float timer, bool cue)
	{
		if (_groups.Count == 0)
		{
			_nextLabel.Text = "NEXT";
			_nextCountdown.Text = "";
			_nextNames.Inlines.Clear();
			_nextNames.Inlines.Add(new Run(_loadedPath == null ? "Spawnset not found" : "No spawns") { Foreground = Dim });
			_barScale.ScaleX = 0;
			ApplyCue(0, 0);
			return;
		}

		int next = FirstAfter(timer);
		if (next != _shownSpawnIndex)
		{
			_shownSpawnIndex = next;
			if (next < _groups.Count)
			{
				_nextLabel.Text = _groups[next].Wave > 0 ? $"LOOP {_groups[next].Wave}" : "NEXT";
				FillNames(_nextNames, _groups[next]);
			}
			else
			{
				_nextLabel.Text = "NEXT";
				_nextNames.Inlines.Clear();
				_nextNames.Inlines.Add(new Run("No more spawns") { Foreground = Dim });
				_nextCountdown.Text = "";
			}

			for (int r = 0; r < _spawnRows.Count; r++)
			{
				int gi = next + 1 + r;
				if (gi < _groups.Count)
					FillNames(_spawnRows[r].Names, _groups[gi]);
				else
					_spawnRows[r].Names.Inlines.Clear();
			}
		}

		for (int r = 0; r < _spawnRows.Count; r++)
		{
			int gi = next + 1 + r;
			_spawnRows[r].Time.Text = gi < _groups.Count
				? "+" + (_groups[gi].Time - timer).ToString("0.0", CultureInfo.InvariantCulture) + "s"
				: "";
		}

		// Time since the spawn that just happened drives the flash, including after the very last spawn.
		float sinceSpawn = next > 0 ? timer - _groupTimes[next - 1] : float.MaxValue;
		double flash = cue && sinceSpawn >= 0 && sinceSpawn < FlashSeconds ? 1 - sinceSpawn / FlashSeconds : 0;

		if (next >= _groups.Count)
		{
			_barScale.ScaleX = 0;
			ApplyCue(0, flash);
			return;
		}

		float remaining = _groupTimes[next] - timer;
		float previous = next > 0 ? _groupTimes[next - 1] : _timerStart;
		float gap = Math.Max(0.1f, _groupTimes[next] - previous);
		bool warn = remaining <= _config.WarnSeconds;

		_nextCountdown.Text = remaining.ToString("0.0", CultureInfo.InvariantCulture) + "s";
		_nextCountdown.Foreground = warn ? Hot : Bone;
		_barScale.ScaleX = Math.Clamp(remaining / gap, 0, 1);
		_barBrush.Color = warn ? HotColor : BoneColor;

		// A beat on every whole second of the warning window, twice a second in the final second.
		// It's driven by the game timer, so it stays in step in replays and never drifts.
		double pulse = 0;
		if (cue && warn)
		{
			double beat = remaining <= 1 ? remaining * 2 : remaining;
			double phase = beat - Math.Floor(beat);
			pulse = phase * phase;
		}

		ApplyCue(pulse, flash);
	}

	/// <summary>Lights the spawn section and the panel's edge. Both inputs run 0..1: pulse is the countdown beat, flash is a spawn that just happened.</summary>
	private void ApplyCue(double pulse, double flash)
	{
		double edge = Math.Max(pulse, flash);
		double fill = Math.Max(pulse * 0.5, flash) * 0.9;

		_spawnBrush.Color = Color.FromArgb((byte)(235 * Math.Clamp(fill, 0, 1)), FlashColor.R, FlashColor.G, FlashColor.B);
		_edgeBrush.Color = Lerp(EdgeColor, HotColor, edge);
		_glow.Color = Lerp(Colors.Black, HotColor, edge);
		_glow.BlurRadius = 8 + 12 * edge;

		double scale = 1 + 0.14 * pulse;
		_countdownScale.ScaleX = scale;
		_countdownScale.ScaleY = scale;
	}

	private static Color Lerp(Color from, Color to, double t)
	{
		t = Math.Clamp(t, 0, 1);
		return Color.FromArgb(
			(byte)(from.A + (to.A - from.A) * t),
			(byte)(from.R + (to.R - from.R) * t),
			(byte)(from.G + (to.G - from.G) * t),
			(byte)(from.B + (to.B - from.B) * t));
	}

	private void UpdateAccuracy(int fired, int hit)
	{
		if (!_config.ShowAccuracy || (fired == _shownFired && hit == _shownHit))
			return;

		_shownFired = fired;
		_shownHit = hit;
		bool valid = fired > 0 && hit >= 0 && hit <= fired;
		_accuracyValue.Text = valid ? (100.0 * hit / fired).ToString("0.0", CultureInfo.InvariantCulture) + "%" : "-";
		_accuracyDetail.Text = valid ? $"{hit} / {fired}" : "";
	}

	private int FirstAfter(float timer)
	{
		int lo = 0, hi = _groupTimes.Length;
		while (lo < hi)
		{
			int mid = (lo + hi) / 2;
			if (_groupTimes[mid] <= timer)
				lo = mid + 1;
			else
				hi = mid;
		}

		return lo;
	}

	private static void FillNames(TextBlock block, SpawnGroup group)
	{
		block.Inlines.Clear();
		for (int i = 0; i < group.Enemies.Count; i++)
		{
			if (i > 0)
				block.Inlines.Add(new Run(" + ") { Foreground = Dim });

			(Enemy enemy, int count) = group.Enemies[i];
			string text = count > 1 ? $"{EnemyInfo.Name(enemy)} ×{count}" : EnemyInfo.Name(enemy);
			block.Inlines.Add(new Run(text) { Foreground = EnemyBrush(enemy) });
		}
	}

	private static Brush EnemyBrush(Enemy enemy)
	{
		if (!EnemyBrushes.TryGetValue(enemy, out Brush? brush))
		{
			brush = Frozen((Color)ColorConverter.ConvertFromString(EnemyInfo.Color(enemy)));
			EnemyBrushes[enemy] = brush;
		}

		return brush;
	}

	private void ShowNotice(string text)
	{
		_notice = text;
		_noticeUntil = DateTime.UtcNow.AddSeconds(3);
		SetStatus(text, Bone);
	}

	private void SetStatus(string text, Brush? brush = null)
	{
		_status.Text = text;
		_status.Foreground = brush ?? Dim;
		_status.Visibility = Visibility.Visible;
		_runPanel.Visibility = Visibility.Collapsed;
		ApplyCue(0, 0);
		ShowRoot(true);
	}

	private void ShowRun()
	{
		_status.Visibility = Visibility.Collapsed;
		_runPanel.Visibility = Visibility.Visible;
		ShowRoot(true);
	}

	private void ShowRoot(bool show)
	{
		_root.Visibility = show && !_userHidden ? Visibility.Visible : Visibility.Hidden;
	}

	/// <summary>
	/// Keeps the panel against one edge of the game window, like a speedrun timer beside the game.
	/// It follows the game window in windowed mode and across monitors.
	/// </summary>
	private void Reposition()
	{
		double panelWidth = ActualWidth - 2 * GlowMargin;
		if (panelWidth <= 0)
			return;

		double panelLeft, panelTop;
		if (_config.X is double fixedLeft)
		{
			panelLeft = fixedLeft;
			panelTop = _config.Y;
		}
		else
		{
			Rect area = GameArea();
			bool left = _config.Side.Trim().Equals("left", StringComparison.OrdinalIgnoreCase);
			panelLeft = left ? area.Left + _config.EdgeMargin : area.Right - _config.EdgeMargin - panelWidth;
			panelTop = area.Top + _config.Y;
		}

		if (Math.Abs(Left - (panelLeft - GlowMargin)) > 0.5)
			Left = panelLeft - GlowMargin;
		if (Math.Abs(Top - (panelTop - GlowMargin)) > 0.5)
			Top = panelTop - GlowMargin;
	}

	/// <summary>The game's drawable area in WPF units, or the primary screen when the game window isn't available.</summary>
	private Rect GameArea()
	{
		if (GameWindow.TryGetClientRect(_gameHwnd, out Native.RECT r))
		{
			Point topLeft = _fromDevice.Transform(new Point(r.Left, r.Top));
			Point bottomRight = _fromDevice.Transform(new Point(r.Right, r.Bottom));
			return new Rect(topLeft, bottomRight);
		}

		return new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
	}
}
