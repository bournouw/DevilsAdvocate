using System;
using System.Runtime.InteropServices;

namespace DevilsAdvocate;

internal static class Native
{
	public const uint PROCESS_VM_READ = 0x0010;
	public const uint PROCESS_QUERY_INFORMATION = 0x0400;

	public const uint MEM_COMMIT = 0x1000;
	public const uint PAGE_READWRITE = 0x04;
	public const uint PAGE_EXECUTE_READWRITE = 0x40;
	public const uint PAGE_GUARD = 0x100;

	public const int GWL_STYLE = -16;
	public const int GWL_EXSTYLE = -20;
	public const long WS_MAXIMIZEBOX = 0x00010000;
	public const long WS_MINIMIZEBOX = 0x00020000;
	public const long WS_THICKFRAME = 0x00040000;
	public const long WS_SYSMENU = 0x00080000;
	public const long WS_CAPTION = 0x00C00000;
	public const long WS_EX_TRANSPARENT = 0x00000020;
	public const long WS_EX_TOOLWINDOW = 0x00000080;
	public const long WS_EX_APPWINDOW = 0x00040000;
	public const long WS_EX_LAYERED = 0x00080000;
	public const long WS_EX_NOACTIVATE = 0x08000000;

	public static readonly IntPtr HWND_TOPMOST = new(-1);
	public const uint SWP_NOSIZE = 0x0001;
	public const uint SWP_NOMOVE = 0x0002;
	public const uint SWP_NOZORDER = 0x0004;
	public const uint SWP_NOACTIVATE = 0x0010;
	public const uint SWP_FRAMECHANGED = 0x0020;

	public const uint MONITOR_DEFAULTTONEAREST = 2;

	public const int WM_HOTKEY = 0x0312;
	public const uint MOD_CONTROL = 0x0002;
	public const uint MOD_SHIFT = 0x0004;
	public const uint MOD_NOREPEAT = 0x4000;
	public const uint VK_F9 = 0x78;
	public const uint VK_F10 = 0x79;
	public const uint VK_F11 = 0x7A;

	[StructLayout(LayoutKind.Sequential)]
	public struct MEMORY_BASIC_INFORMATION
	{
		public IntPtr BaseAddress;
		public IntPtr AllocationBase;
		public uint AllocationProtect;
		public ushort PartitionId;
		public IntPtr RegionSize;
		public uint State;
		public uint Protect;
		public uint Type;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct RECT
	{
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct POINT
	{
		public int X;
		public int Y;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct MONITORINFO
	{
		public int Size;
		public RECT Monitor;
		public RECT Work;
		public uint Flags;
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	public static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

	[DllImport("kernel32.dll", SetLastError = true)]
	public static extern bool CloseHandle(IntPtr handle);

	[DllImport("kernel32.dll", SetLastError = true)]
	public static extern bool ReadProcessMemory(IntPtr process, IntPtr baseAddress, byte[] buffer, int size, out IntPtr bytesRead);

	[DllImport("kernel32.dll", SetLastError = true)]
	public static extern int VirtualQueryEx(IntPtr process, IntPtr address, out MEMORY_BASIC_INFORMATION buffer, uint length);

	[DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
	public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

	[DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
	public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);

	[DllImport("user32.dll")]
	public static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

	[DllImport("user32.dll")]
	public static extern bool IsWindow(IntPtr hWnd);

	[DllImport("user32.dll")]
	public static extern bool IsIconic(IntPtr hWnd);

	[DllImport("user32.dll")]
	public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

	[DllImport("user32.dll")]
	public static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

	[DllImport("user32.dll")]
	public static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);

	[DllImport("user32.dll")]
	public static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);

	[DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
	public static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

	/// <summary>DWMWA_USE_IMMERSIVE_DARK_MODE: draws a window's title bar dark.</summary>
	public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

	[DllImport("dwmapi.dll")]
	public static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);

	[DllImport("user32.dll", SetLastError = true)]
	public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);

	[DllImport("user32.dll")]
	public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
