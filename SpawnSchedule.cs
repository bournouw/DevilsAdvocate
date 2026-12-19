using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DevilsAdvocate;

/// <summary>Everything that spawns at one moment.</summary>
public sealed record SpawnGroup(float Time, int Wave, IReadOnlyList<(Enemy Enemy, int Count)> Enemies);

/// <summary>
/// The spawn schedule of the spawnset the game last ran, shared between the overlay, which reads it from
/// the game's folder, and the progress graphs, which need it even when the game isn't open. A copy of the
/// spawnset is kept in the app's own folder for that.
/// </summary>
public static class SpawnSchedule
{
	private static byte[]? _bytes;

	private static string CachePath => Path.Combine(RunLog.Folder, "last-spawnset");

	/// <summary>The schedule in time order, or empty if no spawnset has been seen yet.</summary>
	public static IReadOnlyList<SpawnGroup> Current { get; private set; } = [];

	/// <summary>Raised when a different spawnset has been loaded.</summary>
	public static event Action? Changed;

	/// <summary>Gathers spawns that happen together into one group.</summary>
	public static List<SpawnGroup> Group(List<ScheduledSpawn> schedule)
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

	/// <summary>A group as words, such as "Centipede + Spider I ×3".</summary>
	public static string Describe(SpawnGroup group) =>
		string.Join(" + ", group.Enemies.Select(e => e.Count > 1 ? $"{EnemyInfo.Name(e.Enemy)} ×{e.Count}" : EnemyInfo.Name(e.Enemy)));

	/// <summary>The last group to spawn at or before a time, or -1 if nothing had spawned yet.</summary>
	public static int LastBefore(IReadOnlyList<SpawnGroup> groups, double seconds)
	{
		int lo = 0, hi = groups.Count;
		while (lo < hi)
		{
			int mid = (lo + hi) / 2;
			if (groups[mid].Time <= seconds)
				lo = mid + 1;
			else
				hi = mid;
		}

		return lo - 1;
	}

	/// <summary>Called by the overlay with the spawnset the game is running.</summary>
	public static void Use(byte[] spawnset, List<SpawnGroup> groups)
	{
		if (_bytes != null && _bytes.AsSpan().SequenceEqual(spawnset))
			return;

		_bytes = spawnset;
		Current = groups;
		try
		{
			Directory.CreateDirectory(RunLog.Folder);
			File.WriteAllBytes(CachePath, spawnset);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// Without the copy the graphs only lose the schedule until the game is next found.
		}

		Changed?.Invoke();
	}

	/// <summary>Loads the copy kept from an earlier session, if no spawnset has been seen in this one.</summary>
	public static void LoadCached()
	{
		if (Current.Count > 0)
			return;

		try
		{
			if (!File.Exists(CachePath))
				return;

			byte[] bytes = File.ReadAllBytes(CachePath);
			Current = Group(Spawnset.Parse(bytes).BuildSchedule());
			_bytes = bytes;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or EndOfStreamException or ArgumentException)
		{
			// A damaged copy is ignored; the next run of the game replaces it.
		}
	}
}
