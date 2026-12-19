using System;
using System.Runtime.InteropServices;

namespace DevilsAdvocate;

/// <summary>
/// Looks at, and optionally restyles, the game's window. This only touches the window frame
/// through normal Windows calls; nothing here reads or writes the game's memory.
/// </summary>
internal static class GameWindow
{
	private static IntPtr _borderlessHwnd;
	private static long _savedStyle;
	private static Native.RECT _savedRect;

	/// <summary>The game's drawable area in screen pixels. False if the window is missing or minimized.</summary>
	public static bool TryGetClientRect(IntPtr hwnd, out Native.RECT rect)
	{
		rect = default;
		if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd) || Native.IsIconic(hwnd))
			return false;
		if (!Native.GetClientRect(hwnd, out Native.RECT client))
			return false;

		Native.POINT origin = default;
		if (!Native.ClientToScreen(hwnd, ref origin))
			return false;

		rect = new Native.RECT { Left = origin.X, Top = origin.Y, Right = origin.X + client.Right, Bottom = origin.Y + client.Bottom };
		return rect.Right > rect.Left && rect.Bottom > rect.Top;
	}

	/// <summary>
	/// Switches a windowed game between its normal frame and a frameless window that fills its monitor,
	/// which looks like fullscreen but still lets other windows draw on top. Returns a message for the user.
	/// </summary>
	public static string ToggleBorderless(IntPtr hwnd)
	{
		if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd))
			return "Borderless: game window not found";
		if (Native.IsIconic(hwnd))
			return "Borderless: the game is minimized";

		if (_borderlessHwnd == hwnd)
		{
			Native.SetWindowLongPtr(hwnd, Native.GWL_STYLE, new IntPtr(_savedStyle));
			Native.SetWindowPos(hwnd, IntPtr.Zero, _savedRect.Left, _savedRect.Top, _savedRect.Right - _savedRect.Left, _savedRect.Bottom - _savedRect.Top, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
			_borderlessHwnd = IntPtr.Zero;
			return "Borderless off";
		}

		long style = Native.GetWindowLongPtr(hwnd, Native.GWL_STYLE).ToInt64();
		if ((style & Native.WS_CAPTION) != Native.WS_CAPTION)
			return "Borderless: set the game to windowed mode first";

		Native.MONITORINFO info = new() { Size = Marshal.SizeOf<Native.MONITORINFO>() };
		if (!Native.GetWindowRect(hwnd, out Native.RECT current) || !Native.GetMonitorInfo(Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST), ref info))
			return "Borderless: couldn't read the game's monitor";

		_savedStyle = style;
		_savedRect = current;
		_borderlessHwnd = hwnd;

		long frameless = style & ~(Native.WS_CAPTION | Native.WS_THICKFRAME | Native.WS_MINIMIZEBOX | Native.WS_MAXIMIZEBOX | Native.WS_SYSMENU);
		Native.SetWindowLongPtr(hwnd, Native.GWL_STYLE, new IntPtr(frameless));

		// One pixel taller than the monitor: graphics drivers can treat a frameless OpenGL window that
		// exactly covers the screen as exclusive fullscreen, which would hide the overlay again.
		int width = info.Monitor.Right - info.Monitor.Left;
		int height = info.Monitor.Bottom - info.Monitor.Top + 1;
		Native.SetWindowPos(hwnd, IntPtr.Zero, info.Monitor.Left, info.Monitor.Top, width, height, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
		return "Borderless on";
	}
}
