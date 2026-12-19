using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Windows;

namespace DevilsAdvocate;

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
	public int SplitRows { get; set; } = 8;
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
	/// <summary>Show daggers hit / daggers fired for the current run.</summary>
	public bool ShowAccuracy { get; set; } = true;
	public bool ShowInReplays { get; set; } = true;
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
	[STAThread]
	public static void Main()
	{
		// A second copy would draw a second overlay on top of the first and fight it for the hotkeys.
		using Mutex mutex = new(true, "DevilsAdvocate.SingleInstance", out bool isFirst);
		if (!isFirst)
			return;

		Application app = new() { ShutdownMode = ShutdownMode.OnMainWindowClose };
		SettingsWindow settings = new(OverlayConfig.Load());
		app.MainWindow = settings;
		app.Run(settings);
	}
}
