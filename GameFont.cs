using System;
using System.IO;
using System.Linq;
using System.Windows.Media;

namespace DevilsAdvocate;

/// <summary>
/// The font the game itself ships (core/goethebold.ttf). It's copied to our own folder and loaded
/// from there, so nothing here ever holds a lock on the game's files. The font isn't redistributed.
/// </summary>
internal static class GameFont
{
	private static FontFamily? _family;

	/// <summary>
	/// Returns the game's font, or null if it hasn't been found yet. Pass the game's folder when it's
	/// known; with null only a copy saved by an earlier run can be used.
	/// </summary>
	public static FontFamily? TryLoad(string? gameDirectory)
	{
		if (_family != null)
			return _family;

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
				return null;

			Uri uri = new(cached);
			string? family = new GlyphTypeface(uri).FamilyNames.Values.FirstOrDefault();
			if (string.IsNullOrEmpty(family))
				return null;

			_family = new FontFamily(uri.AbsoluteUri + "#" + family);
			return _family;
		}
		catch
		{
			return null;
		}
	}
}
