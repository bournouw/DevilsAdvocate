using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace DevilsAdvocate;

/// <summary>
/// A red frame around the whole game window that lights with the spawn cue.
/// It's four thin strips, not one screen-sized transparent window: a see-through window covering
/// a 4K screen has to be redrawn in full every frame it changes, which would cost the game frames.
/// </summary>
internal sealed class BorderCue
{
	private const double MaxOpacity = 0.9;

	private readonly Window[] _strips = new Window[4]; // top, bottom, left, right
	private readonly double _thickness;
	private Rect _area = Rect.Empty;
	private double _intensity = -1;

	public BorderCue(Window owner, Color color, double thickness)
	{
		_thickness = Math.Clamp(thickness, 2, 200);
		SolidColorBrush brush = new(color);
		brush.Freeze();

		for (int i = 0; i < _strips.Length; i++)
		{
			Window strip = new()
			{
				Title = "Devil's Advocate border",
				WindowStyle = WindowStyle.None,
				AllowsTransparency = true,
				Background = brush,
				Opacity = 0,
				Topmost = true,
				ShowInTaskbar = false,
				ShowActivated = false,
				Focusable = false,
				ResizeMode = ResizeMode.NoResize,
				WindowStartupLocation = WindowStartupLocation.Manual,
				Left = 0,
				Top = 0,
				Width = _thickness,
				Height = _thickness,
				Owner = owner,
			};
			strip.SourceInitialized += (_, _) =>
			{
				// Click-through and never focused, like the panel itself.
				IntPtr hwnd = new WindowInteropHelper(strip).Handle;
				long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
				ex |= Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
				Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
			};
			_strips[i] = strip;
			strip.Show();
		}

		SetIntensity(0);
	}

	/// <summary>Fits the frame to the inside edge of an area, given in WPF units.</summary>
	public void SetArea(Rect area)
	{
		if (area == _area || area.Width < 4 * _thickness || area.Height < 4 * _thickness)
			return;

		_area = area;
		double t = _thickness;
		Place(_strips[0], area.Left, area.Top, area.Width, t);
		Place(_strips[1], area.Left, area.Bottom - t, area.Width, t);
		// The sides stop short of the corners so the strips never overlap and double up.
		Place(_strips[2], area.Left, area.Top + t, t, area.Height - 2 * t);
		Place(_strips[3], area.Right - t, area.Top + t, t, area.Height - 2 * t);
	}

	private static void Place(Window strip, double left, double top, double width, double height)
	{
		strip.Left = left;
		strip.Top = top;
		strip.Width = width;
		strip.Height = height;
	}

	/// <summary>How brightly the frame shows, 0 (invisible) to 1.</summary>
	public void SetIntensity(double intensity)
	{
		intensity = Math.Clamp(intensity, 0, 1);
		if (Math.Abs(intensity - _intensity) < 0.01 && (intensity > 0) == (_intensity > 0))
			return;

		_intensity = intensity;
		foreach (Window strip in _strips)
			strip.Opacity = intensity * MaxOpacity;
	}

	/// <summary>Puts the strips back above a game that has raised itself over them.</summary>
	public void BringToTop()
	{
		foreach (Window strip in _strips)
		{
			IntPtr hwnd = new WindowInteropHelper(strip).Handle;
			if (hwnd != IntPtr.Zero)
				Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
		}
	}

	public void Close()
	{
		foreach (Window strip in _strips)
			strip.Close();
	}
}
