using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Windows;

namespace DevilsAdvocate;

/// <summary>What the bottom axis of the first progress graph is: the runs in order, the calendar, or the time played.</summary>
public enum HistoryView
{
	ByRun,
	ByDay,
	ByPlayTime,
}

public sealed class OverlayConfig
{
	// Layout
	/// <summary>Which edge of the game window the panel sits against: "right" or "left".</summary>
	public string Side { get; set; } = "right";
	/// <summary>Pixels between the panel and that edge.</summary>
	public double EdgeMargin { get; set; } = 24;
	/// <summary>Pixels below the top of the game window, or the top of the screen when X is set.</summary>
	public double Y { get; set; } = 120;
	/// <summary>Fixed left edge in screen pixels. Null follows the game window.</summary>
	public double? X { get; set; }
	public double Width { get; set; } = 300;
	public double Scale { get; set; } = 1.0;
	public double Opacity { get; set; } = 0.85;

	// Splits
	public bool ShowSplits { get; set; } = true;
	/// <summary>How many milestone rows are visible at once; the list scrolls as the run goes on.</summary>
	public int SplitRows { get; set; } = 10;
	public bool ShowTimer { get; set; } = true;
	/// <summary>Label for the run the milestones are compared against.</summary>
	public string? ReferenceName { get; set; }
	/// <summary>Null uses the built-in list.</summary>
	public List<Milestone>? Milestones { get; set; }

	// Spawns
	public bool ShowSpawns { get; set; } = true;
	/// <summary>How many upcoming spawn groups to show (first one is the big "next" line).</summary>
	public int Lookahead { get; set; } = 4;
	/// <summary>Countdown turns red below this many seconds.</summary>
	public double WarnSeconds { get; set; } = 3.0;
	/// <summary>Pulse the panel in the warning window and flash it when a spawn happens.</summary>
	public bool SpawnCue { get; set; } = true;
	/// <summary>The cue also flashes a red frame around the whole game window.</summary>
	public bool BorderCue { get; set; } = true;
	/// <summary>Thickness of that frame in pixels.</summary>
	public double BorderCueThickness { get; set; } = 10;
	/// <summary>Show daggers hit / daggers fired for the current run.</summary>
	public bool ShowAccuracy { get; set; } = true;
	public bool ShowInReplays { get; set; } = true;
	/// <summary>The progress graph shows runs against the calendar, day by day, instead of in the order played.</summary>
	public HistoryView HistoryView { get; set; }
	/// <summary>How settings files written before there was a third view stored the choice. Still read, so that choice isn't lost.</summary>
	public bool HistoryByDay
	{
		get => HistoryView == HistoryView.ByDay;
		set
		{
			if (value)
				HistoryView = HistoryView.ByDay;
			else if (HistoryView == HistoryView.ByDay)
				HistoryView = HistoryView.ByRun;
		}
	}
	/// <summary>Force a specific spawnset file instead of auto-detecting mods/survival or dd/survival.</summary>
	public string? SpawnsetPath { get; set; }

	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		PropertyNameCaseInsensitive = true,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
		WriteIndented = true,
		Converters = { new JsonStringEnumConverter() },
	};

	public static string FilePath => Path.Combine(AppContext.BaseDirectory, "overlay.json");

	public static OverlayConfig Load()
	{
		try
		{
			if (File.Exists(FilePath))
				return JsonSerializer.Deserialize<OverlayConfig>(File.ReadAllText(FilePath), JsonOptions) ?? new OverlayConfig();
		}
		catch
		{
			// Bad config: fall back to defaults rather than refusing to start.
		}

		return new OverlayConfig();
	}

	public void Save() => File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
}

public static class Program
{
	private const string MutexName = "DevilsAdvocate.SingleInstance";
	private const string ShowEventName = "DevilsAdvocate.ShowSettings";
	private const string ShownEventName = "DevilsAdvocate.SettingsShown";

	[DllImport("user32.dll")]
	private static extern bool AllowSetForegroundWindow(int processId);

	[STAThread]
	public static void Main()
	{
		// Only one copy runs: a second would draw a second overlay on top of the first and fight it for the hotkeys.
		Mutex mutex = new(true, MutexName, out bool isFirst);
		if (!isFirst)
		{
			// Starting it again opens the running copy's settings window. If that copy doesn't answer,
			// it's stuck or has lost its windows, so it's replaced rather than left blocking every launch.
			if (AskRunningCopyToShow())
				return;

			EndOtherCopies();
			try
			{
				if (!mutex.WaitOne(TimeSpan.FromSeconds(5)))
					return;
			}
			catch (AbandonedMutexException)
			{
				// The copy that was ended held the mutex; it's ours now.
			}
		}

		// Created before anything slow, so a second launch during startup finds them and waits.
		EventWaitHandle show = new(false, EventResetMode.AutoReset, ShowEventName);
		EventWaitHandle shown = new(false, EventResetMode.AutoReset, ShownEventName);

		AppDomain.CurrentDomain.UnhandledException += (_, e) => LogAndExit(e.ExceptionObject as Exception);
		Application app = new() { ShutdownMode = ShutdownMode.OnMainWindowClose };
		app.DispatcherUnhandledException += (_, e) =>
		{
			e.Handled = true;
			LogAndExit(e.Exception);
		};

		SettingsWindow settings = new(OverlayConfig.Load());
		app.MainWindow = settings;
		settings.SourceInitialized += (_, _) => ListenForSecondLaunch(settings, show, shown);
		app.Run(settings);

		GC.KeepAlive(mutex);
		// The window is gone, so the process goes too, whatever else might still be running in it.
		Environment.Exit(0);
	}

	/// <summary>Signals the running copy and waits for it to say its settings window is open.</summary>
	private static bool AskRunningCopyToShow()
	{
		// The other copy may still be starting, so give its signals a moment to exist.
		EventWaitHandle? show = null, shown = null;
		for (int attempt = 0; attempt < 30; attempt++)
		{
			if (EventWaitHandle.TryOpenExisting(ShowEventName, out show) && EventWaitHandle.TryOpenExisting(ShownEventName, out shown))
				break;
			show?.Dispose();
			show = null;
			Thread.Sleep(100);
		}

		if (show == null || shown == null)
			return false;

		using (show)
		using (shown)
		{
			AllowSetForegroundWindow(-1); // let the other copy bring its window to the front
			shown.Reset();
			show.Set();
			return shown.WaitOne(TimeSpan.FromSeconds(4));
		}
	}

	private static void ListenForSecondLaunch(SettingsWindow settings, EventWaitHandle show, EventWaitHandle shown)
	{
		Thread listener = new(() =>
		{
			while (true)
			{
				show.WaitOne();
				try
				{
					settings.Dispatcher.Invoke(settings.OpenFromSecondLaunch);
					shown.Set();
				}
				catch
				{
					// The settings window or its dispatcher is gone, so this copy is a leftover: end it
					// and let the new launch take over.
					Environment.Exit(0);
				}
			}
		})
		{
			IsBackground = true,
			Name = "Second launch listener",
		};
		listener.Start();
	}

	private static void EndOtherCopies()
	{
		using Process current = Process.GetCurrentProcess();
		foreach (Process other in Process.GetProcessesByName(current.ProcessName))
		{
			try
			{
				if (other.Id != current.Id)
				{
					other.Kill();
					other.WaitForExit(3000);
				}
			}
			catch
			{
				// Already gone, or not ours to end.
			}
			finally
			{
				other.Dispose();
			}
		}
	}

	/// <summary>An error nothing else handled: record it, tell the user, and close rather than carry on half-working.</summary>
	private static void LogAndExit(Exception? exception)
	{
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DevilsAdvocate", "error.log");
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{exception}\n\n");
			MessageBox.Show($"Devil's Advocate ran into a problem and has to close.\n\nDetails were saved to:\n{path}", "Devil's Advocate", MessageBoxButton.OK, MessageBoxImage.Error);
		}
		catch
		{
			// Nothing more can be done; still close.
		}

		Environment.Exit(1);
	}
}
