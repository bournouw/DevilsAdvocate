using System;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace DevilsAdvocate;

/// <summary>
/// The dark look shared by the app's ordinary windows: the game's black, blood red and bone.
/// Colours and control styles live in Theme.xaml; this hands them out and applies them to a window.
/// </summary>
internal static class Theme
{
	private static ResourceDictionary? _dictionary;

	public static ResourceDictionary Dictionary => _dictionary ??= (ResourceDictionary)Application.LoadComponent(
		new Uri($"/{Assembly.GetExecutingAssembly().GetName().Name};component/Theme.xaml", UriKind.Relative));

	public static Brush Brush(string key) => (Brush)Dictionary[key];

	public static Color Color(string key) => ((SolidColorBrush)Dictionary[key]).Color;

	public static Style Style(string key) => (Style)Dictionary[key];

	/// <summary>Body text stays in the system's plain face so small print reads easily; the game's font is for headings and buttons.</summary>
	public static readonly FontFamily BodyFont = new("Segoe UI");

	public static void Apply(Window window)
	{
		window.Resources.MergedDictionaries.Add(Dictionary);
		window.Background = Brush("Ground");
		window.Foreground = Brush("Bone");
		window.FontFamily = BodyFont;
		window.FontSize = 13;
		UseGameFont();

		// The game's font may only become available once the game has been found.
		window.Activated += (_, _) => UseGameFont();
		window.SourceInitialized += (_, _) =>
		{
			// A dark title bar to go with the rest. Older Windows versions ignore this.
			int on = 1;
			Native.DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
		};
	}

	private static void UseGameFont()
	{
		if (GameFont.TryLoad(null) is FontFamily family && !ReferenceEquals(Dictionary["HeadFont"], family))
			Dictionary["HeadFont"] = family;
	}
}
