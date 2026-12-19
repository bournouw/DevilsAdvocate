using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DevilsAdvocate;

public enum Enemy
{
	Empty = -1,
	SquidI = 0,
	SquidII = 1,
	Centipede = 2,
	SpiderI = 3,
	Leviathan = 4,
	Gigapede = 5,
	SquidIII = 6,
	Thorn = 7,
	SpiderII = 8,
	Ghostpede = 9,
}

public readonly record struct ScheduledSpawn(float Time, Enemy Enemy, int Wave);

/// <summary>
/// Parser for the Devil Daggers "survival" spawnset binary.
/// Format reference: https://github.com/NoahStolk/ddinfo-core/blob/main/docs/game-formats/spawnset-binary.md
/// </summary>
public sealed class Spawnset
{
	public int SpawnVersion { get; private init; }
	public int WorldVersion { get; private init; }
	public int GameMode { get; private init; } // 0 Survival, 1 Time Attack, 2 Race
	public float TimerStart { get; private init; }
	public IReadOnlyList<(Enemy Enemy, float Delay)> Spawns { get; private init; } = [];

	public static Spawnset Parse(byte[] bytes)
	{
		using MemoryStream ms = new(bytes);
		using BinaryReader br = new(ms);

		int spawnVersion = br.ReadInt32();
		int worldVersion = br.ReadInt32();
		br.BaseStream.Seek(16, SeekOrigin.Current); // shrink end, shrink start, shrink rate, brightness
		int gameMode = br.ReadInt32();
		int arenaDimension = br.ReadInt32();
		if (arenaDimension is < 0 or > 100)
			throw new InvalidDataException($"Unexpected arena dimension {arenaDimension}; this doesn't look like a spawnset.");
		br.BaseStream.Seek(4, SeekOrigin.Current); // unknown

		br.BaseStream.Seek((long)arenaDimension * arenaDimension * 4, SeekOrigin.Current); // arena tiles

		br.BaseStream.Seek(8 + 8 + 16, SeekOrigin.Current); // race dagger X/Z, unknown, 4x unused dagger times
		if (worldVersion >= 9)
			br.BaseStream.Seek(4, SeekOrigin.Current); // debug flag
		int spawnCount = br.ReadInt32();
		if (spawnCount is < 0 or > 100_000)
			throw new InvalidDataException($"Unexpected spawn count {spawnCount}.");

		List<(Enemy, float)> spawns = new(spawnCount);
		for (int i = 0; i < spawnCount; i++)
		{
			int type = br.ReadInt32();
			float delay = br.ReadSingle();
			br.BaseStream.Seek(20, SeekOrigin.Current);
			spawns.Add((type is >= 0 and <= 9 ? (Enemy)type : Enemy.Empty, delay));
		}

		float timerStart = 0;
		if (spawnVersion >= 6 && br.BaseStream.Length - br.BaseStream.Position >= 9)
		{
			br.ReadByte();  // initial hand
			br.ReadInt32(); // additional gems
			timerStart = br.ReadSingle();
		}

		return new Spawnset
		{
			SpawnVersion = spawnVersion,
			WorldVersion = worldVersion,
			GameMode = gameMode,
			TimerStart = timerStart,
			Spawns = spawns,
		};
	}

	/// <summary>
	/// Index of the last Empty spawn. Everything after it is the end loop (survival only).
	/// </summary>
	private int GetLoopStartIndex()
	{
		for (int i = Spawns.Count - 1; i >= 0; i--)
		{
			if (Spawns[i].Enemy == Enemy.Empty)
				return i;
		}

		return 0;
	}

	/// <summary>
	/// Absolute in-game times of every spawn. Mirrors DevilDaggersInfo's SpawnsView, including the
	/// end loop speeding up each wave and every third wave turning Gigapedes into Ghostpedes.
	/// </summary>
	public List<ScheduledSpawn> BuildSchedule(int loopWaves = 60)
	{
		List<ScheduledSpawn> result = [];
		if (Spawns.All(s => s.Enemy == Enemy.Empty))
			return result;

		float total = SpawnVersion >= 6 ? TimerStart : 0f;

		bool survival = GameMode == 0;
		int loopStart = survival ? GetLoopStartIndex() : Spawns.Count;

		for (int i = 0; i < loopStart; i++)
		{
			(Enemy enemy, float delay) = Spawns[i];
			total += delay;
			if (enemy != Enemy.Empty)
				result.Add(new ScheduledSpawn(total, enemy, 0));
		}

		if (!survival)
			return result;

		List<(Enemy Enemy, float Delay)> loop = Spawns.Skip(loopStart).ToList();
		if (loop.All(s => s.Enemy == Enemy.Empty))
			return result;

		const float frame = 1f / 60f;
		for (int wave = 0; wave < loopWaves; wave++)
		{
			float enemyTimer = 0;
			float delay = 0;
			foreach ((Enemy enemy, float d) in loop)
			{
				delay += d;
				while (enemyTimer < delay)
				{
					total += frame;
					enemyTimer += frame + frame / 8f * wave;
				}

				if (enemy == Enemy.Empty)
					continue;

				Enemy final = enemy;
				if (wave % 3 == 2 && final == Enemy.Gigapede)
					final = Enemy.Ghostpede;

				result.Add(new ScheduledSpawn(total, final, wave + 1));
			}
		}

		return result;
	}
}

public static class EnemyInfo
{
	public static string Name(Enemy e) => e switch
	{
		Enemy.SquidI => "Squid I",
		Enemy.SquidII => "Squid II",
		Enemy.SquidIII => "Squid III",
		Enemy.Centipede => "Centipede",
		Enemy.Gigapede => "Gigapede",
		Enemy.Ghostpede => "Ghostpede",
		Enemy.SpiderI => "Spider I",
		Enemy.SpiderII => "Spider II",
		Enemy.Leviathan => "Leviathan",
		Enemy.Thorn => "Thorn",
		_ => "?",
	};

	// One hue per enemy family, in the game's warm palette and bright enough to read on black:
	// squids amber, pedes bone/green/lilac, spiders green, Leviathan and Thorn red.
	public static string Color(Enemy e) => e switch
	{
		Enemy.SquidI => "#B0752E",
		Enemy.SquidII => "#D98E30",
		Enemy.SquidIII => "#FFB23F",
		Enemy.Centipede => "#C2B9A6",
		Enemy.Gigapede => "#62B85A",
		Enemy.Ghostpede => "#CDA7CD",
		Enemy.SpiderI => "#36B52C",
		Enemy.SpiderII => "#74FF62",
		Enemy.Leviathan => "#E81414",
		Enemy.Thorn => "#B8472A",
		_ => "#E0D6C2",
	};
}
