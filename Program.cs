using System;
using System.IO;
using System.Text.Json;
using System.Windows;

namespace DevilsAdvocate;

public sealed class OverlayConfig
{
	/// <summary>Fixed left edge in screen pixels. Null places the overlay beside the game's own timer (see Side and Gap).</summary>
	public double? X { get; set; }
	/// <summary>Distance from the top of the game window, or from the top of the screen when X is set.</summary>
	public double Y { get; set; } = 40;
	/// <summary>Which side of the game's top-centre timer the overlay sits on: "right", "left" or "center".</summary>
	public string Side { get; set; } = "right";
	/// <summary>Pixels between the middle of the game window and the overlay's near edge. Null uses 18% of the game's height.</summary>
	public double? Gap { get; set; }
	/// <summary>How many upcoming spawn groups to show (first one is the big "next" line).</summary>
	public int Lookahead { get; set; } = 4;
	public double Scale { get; set; } = 1.0;
	public double Opacity { get; set; } = 0.85;
	/// <summary>Countdown turns red below this many seconds.</summary>
	public double WarnSeconds { get; set; } = 3.0;
	/// <summary>Pulse the panel in the warning window and flash it when a spawn happens.</summary>
	public bool SpawnCue { get; set; } = true;
	/// <summary>Show daggers hit / daggers fired for the current run.</summary>
	public bool ShowAccuracy { get; set; } = true;
	public bool ShowInReplays { get; set; } = true;
	/// <summary>Force a specific spawnset file instead of auto-detecting mods/survival or dd/survival.</summary>
	public string? SpawnsetPath { get; set; }

	public static OverlayConfig Load()
	{
		string path = Path.Combine(AppContext.BaseDirectory, "overlay.json");
		try
		{
			if (File.Exists(path))
				return JsonSerializer.Deserialize<OverlayConfig>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) ?? new OverlayConfig();
		}
		catch
		{
			// Bad config: fall back to defaults rather than refusing to start.
		}

		return new OverlayConfig();
	}
}

public static class Program
{
	[STAThread]
	public static void Main()
	{
		Application app = new() { ShutdownMode = ShutdownMode.OnMainWindowClose };
		OverlayWindow window = new(OverlayConfig.Load());
		app.Run(window);
	}
}
