using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace DevilsAdvocate;

/// <summary>What a replay tells us about the pace of a run: when each gem was collected and when each hand level was first used.</summary>
public sealed class ReplayData
{
	public string PlayerName { get; init; } = "";
	/// <summary>Timer value when the run started (0 unless the spawnset sets a practice start time).</summary>
	public float StartTime { get; init; }
	/// <summary>Timer value at the end of the replay, from the number of game ticks recorded.</summary>
	public float EndTime { get; init; }
	/// <summary>Final time in the file header, or 0 when the format doesn't carry one.</summary>
	public float HeaderTime { get; init; }
	/// <summary>Gems in the file header, or -1 when the format doesn't carry it.</summary>
	public int HeaderGems { get; init; } = -1;
	/// <summary>Kills, daggers fired and hit, and the player's id from the file header, or -1 when the format doesn't carry them.</summary>
	public int HeaderKills { get; set; } = -1;
	public int HeaderDaggersFired { get; set; } = -1;
	public int HeaderDaggersHit { get; set; } = -1;
	public int HeaderPlayerId { get; set; } = -1;
	/// <summary>The game's number for how the run ended, from a saved replay's header. -1 when the replay doesn't say.</summary>
	public int HeaderDeathType { get; set; } = -1;
	public int TickCount { get; init; }
	/// <summary>Timer value at each gem collection, in order.</summary>
	public IReadOnlyList<float> GemTimes { get; init; } = [];
	/// <summary>Timer value when a dagger of hand level 2, 3 and 4 was first fired. Null if that level was never reached.</summary>
	public IReadOnlyList<float?> LevelTimes { get; init; } = [null, null, null];

	/// <summary>Gems collected by the given timer value.</summary>
	public int GemsAt(float time)
	{
		int lo = 0, hi = GemTimes.Count;
		while (lo < hi)
		{
			int mid = (lo + hi) / 2;
			if (GemTimes[mid] <= time)
				lo = mid + 1;
			else
				hi = mid;
		}

		return lo;
	}

	/// <summary>Timer value when the gem count reached <paramref name="gems"/>, or null if it never did.</summary>
	public float? TimeAtGems(int gems) => gems >= 1 && gems <= GemTimes.Count ? GemTimes[gems - 1] : null;
}

/// <summary>
/// Reads Devil Daggers replays, both the local "ddrpl." files and the "DF_RPL2" leaderboard format.
/// Format reference: https://github.com/NoahStolk/ddinfo-core/tree/main/docs/game-formats
/// </summary>
public static class ReplayParser
{
	private const float TicksPerSecond = 60f;

	public static ReplayData Parse(byte[] bytes)
	{
		if (StartsWith(bytes, "ddrpl."))
			return ParseLocal(bytes);
		if (StartsWith(bytes, "DF_RPL2"))
			return ParseLeaderboard(bytes);
		throw new InvalidDataException("This isn't a Devil Daggers replay (unknown file header).");
	}

	private static bool StartsWith(byte[] bytes, string identifier) =>
		bytes.Length >= identifier.Length && Encoding.ASCII.GetString(bytes, 0, identifier.Length) == identifier;

	private static ReplayData ParseLocal(byte[] bytes)
	{
		using MemoryStream ms = new(bytes);
		using BinaryReader br = new(ms);
		br.ReadBytes(6);  // "ddrpl."
		br.ReadInt32();   // version
		br.ReadInt64();   // timestamp
		float time = br.ReadSingle();
		float startTime = br.ReadSingle();
		int daggersFired = br.ReadInt32();
		int deathType = br.ReadInt32();
		int gems = br.ReadInt32();
		int daggersHit = br.ReadInt32();
		int kills = br.ReadInt32();
		int playerId = br.ReadInt32();
		string name = Encoding.UTF8.GetString(br.ReadBytes(CheckedLength(br.ReadInt32(), 256, "username")));
		br.ReadBytes(10); // unidentified
		br.ReadBytes(16); // spawnset hash
		br.ReadBytes(CheckedLength(br.ReadInt32(), 1 << 22, "spawnset"));
		byte[] compressed = br.ReadBytes(CheckedLength(br.ReadInt32(), bytes.Length, "event data"));
		ReplayData replay = ReadEvents(Inflate(compressed), name, startTime, time, gems);
		replay.HeaderKills = kills;
		replay.HeaderDaggersFired = daggersFired;
		replay.HeaderDaggersHit = daggersHit;
		replay.HeaderPlayerId = playerId;
		replay.HeaderDeathType = deathType;
		return replay;
	}

	private static ReplayData ParseLeaderboard(byte[] bytes)
	{
		using MemoryStream ms = new(bytes);
		using BinaryReader br = new(ms);
		br.ReadBytes(7); // "DF_RPL2"
		string name = Encoding.UTF8.GetString(br.ReadBytes(CheckedLength(br.ReadInt16(), 256, "username")));
		br.ReadBytes(CheckedLength(br.ReadInt16(), bytes.Length, "header data")); // unidentified
		byte[] compressed = br.ReadBytes((int)(ms.Length - ms.Position));
		return ReadEvents(Inflate(compressed), name, 0f, 0f, -1);
	}

	private static int CheckedLength(int length, int max, string what)
	{
		if (length < 0 || length > max)
			throw new InvalidDataException($"Replay has an impossible {what} length ({length}).");
		return length;
	}

	private static byte[] Inflate(byte[] compressed)
	{
		if (compressed.Length < 2)
			throw new InvalidDataException("Replay has no event data.");

		// The data is a zlib stream; skip its 2-byte header and inflate the rest.
		using MemoryStream input = new(compressed, 2, compressed.Length - 2);
		using DeflateStream deflate = new(input, CompressionMode.Decompress);
		using MemoryStream output = new();
		deflate.CopyTo(output);
		return output.ToArray();
	}

	private static ReplayData ReadEvents(byte[] data, string name, float startTime, float headerTime, int headerGems)
	{
		List<float> gemTimes = [];
		float?[] levelTimes = [null, null, null];
		int tick = 0;
		int pos = 0;
		bool firstInputs = true;
		bool ended = false;

		while (pos < data.Length && !ended)
		{
			byte type = data[pos++];
			switch (type)
			{
				case 0x00: // entity spawn
				{
					if (pos >= data.Length)
						throw new InvalidDataException("Replay ends in the middle of a spawn event.");
					byte entity = data[pos++];
					int size = entity switch
					{
						0x01 => 30,                 // dagger
						0x03 or 0x04 or 0x05 => 32, // squid I-III
						0x06 => 45,                 // skull or spiderling
						0x07 or 0x0C or 0x0F => 64, // centipede, gigapede, ghostpede
						0x08 or 0x09 => 16,         // spider I-II
						0x0A => 28,                 // spider egg
						0x0B => 4,                  // leviathan
						0x0D => 20,                 // thorn
						_ => throw new InvalidDataException($"Unknown entity type 0x{entity:X2} at byte {pos - 1} of the replay events."),
					};

					if (entity == 0x01 && pos + size <= data.Length)
					{
						// The last byte of a dagger spawn is the dagger type, which gives the hand level it was fired at.
						int level = data[pos + size - 1] switch
						{
							0x02 => 2,
							0x03 or 0x04 => 3,
							0x05 or 0x06 or 0x07 => 4,
							_ => 1,
						};
						for (int l = 2; l <= level; l++)
							levelTimes[l - 2] ??= TickTime(tick);
					}

					pos += size;
					break;
				}

				case 0x01: pos += 10; break; // entity position
				case 0x02: pos += 22; break; // entity orientation
				case 0x04: pos += 10; break; // entity target
				case 0x05: pos += 12; break; // hit
				case 0x06: gemTimes.Add(TickTime(tick)); break; // gem collected
				case 0x07: pos += 28; break; // transmute
				case 0x09: // inputs: always the last event of a game tick
					pos += firstInputs ? 16 : 12;
					firstInputs = false;
					tick++;
					break;
				case 0x0B: ended = true; break;
				default:
					throw new InvalidDataException($"Unknown event type 0x{type:X2} at byte {pos - 1} of the replay events.");
			}
		}

		if (pos > data.Length)
			throw new InvalidDataException("Replay events are cut short.");

		return new ReplayData
		{
			PlayerName = name,
			StartTime = startTime,
			EndTime = TickTime(tick),
			HeaderTime = headerTime,
			HeaderGems = headerGems,
			TickCount = tick,
			GemTimes = gemTimes,
			LevelTimes = levelTimes,
		};

		float TickTime(int t) => startTime + t / TicksPerSecond;
	}
}
