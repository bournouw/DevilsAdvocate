using System;
using System.Globalization;
using System.IO;

namespace DevilsAdvocate;

/// <summary>
/// Who plays on this PC, as the game reports it: the leaderboard id and name. It's remembered between
/// sessions so the player's leaderboard record can be looked up without the game open. Kept locally only.
/// </summary>
public static class PlayerIdentity
{
	private static bool _loaded;
	private static int _id;
	private static string _name = "";

	private static string FilePath => Path.Combine(RunLog.Folder, "player.txt");

	/// <summary>The player's leaderboard id, or 0 if the game hasn't been seen yet.</summary>
	public static int Id
	{
		get
		{
			Load();
			return _id;
		}
	}

	public static string Name
	{
		get
		{
			Load();
			return _name;
		}
	}

	/// <summary>Raised when the game reports a different player than the one remembered.</summary>
	public static event Action? Changed;

	/// <summary>Called with what the game's stats block says. Ids of 0 or below mean nobody is signed in.</summary>
	public static void Seen(int id, string name)
	{
		Load();
		if (id <= 0 || string.IsNullOrWhiteSpace(name) || (id == _id && name == _name))
			return;

		_id = id;
		_name = name;
		try
		{
			Directory.CreateDirectory(RunLog.Folder);
			File.WriteAllLines(FilePath, [id.ToString(CultureInfo.InvariantCulture), name]);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// Not remembered for next time; still known for this session.
		}

		Changed?.Invoke();
	}

	private static void Load()
	{
		if (_loaded)
			return;

		_loaded = true;
		try
		{
			if (!File.Exists(FilePath))
				return;

			string[] lines = File.ReadAllLines(FilePath);
			if (lines.Length >= 2 && int.TryParse(lines[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id > 0)
			{
				_id = id;
				_name = lines[1].Trim();
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// Nothing remembered.
		}
	}
}
