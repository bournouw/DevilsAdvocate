using System;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace DevilsAdvocate;

/// <summary>Snapshot of the fields we care about from the game's __ddstats__ block.</summary>
public readonly record struct GameStats(
	float Timer,
	int Gems,
	int Kills,
	int DaggersFired,
	int DaggersHit,
	bool IsPlayerAlive,
	bool IsReplay,
	bool IsInGame,
	int GameStatus,
	byte[] SurvivalHash,
	float LevelUpTime2 = 0,
	float LevelUpTime3 = 0,
	float LevelUpTime4 = 0,
	int[]? KillsByType = null,
	int DeathType = -1,
	int GemsDespawned = 0,
	int GemsEaten = 0,
	float LeviathanDownTime = 0,
	float OrbDownTime = 0,
	int HomingMax = 0,
	float HomingMaxTime = 0,
	int EnemiesAliveMax = 0,
	float EnemiesAliveMaxTime = 0)
{
	/// <summary>
	/// Kills of one enemy type so far. <see cref="KillsByType"/> is in the game's own order:
	/// Skull I-III, Spiderling, Skull IV, Squid I-III, Centipede, Gigapede, Spider I-II, Leviathan, Orb, Thorn, Ghostpede, Spider egg.
	/// </summary>
	public int KillsOf(Enemy enemy)
	{
		int index = enemy switch
		{
			Enemy.SquidI => 5,
			Enemy.SquidII => 6,
			Enemy.SquidIII => 7,
			Enemy.Centipede => 8,
			Enemy.Gigapede => 9,
			Enemy.SpiderI => 10,
			Enemy.SpiderII => 11,
			Enemy.Leviathan => 12,
			Enemy.Thorn => 14,
			Enemy.Ghostpede => 15,
			_ => -1,
		};
		return index >= 0 && KillsByType != null && index < KillsByType.Length ? KillsByType[index] : 0;
	}

	/// <summary>Timer value when hand level 2, 3 or 4 was reached, or 0 if it hasn't been yet.</summary>
	public float LevelUpTime(int level) => level switch
	{
		2 => LevelUpTime2,
		3 => LevelUpTime3,
		4 => LevelUpTime4,
		_ => 0,
	};
}

/// <summary>
/// Read-only access to Devil Daggers' stats block. Nothing is ever written to the game.
/// Layout reference: https://github.com/NoahStolk/ddinfo-core/blob/main/docs/game-formats/game-memory.md
/// </summary>
public sealed class GameMemory : IDisposable
{
	public const int StatusLobby = 2;
	public const int StatusTitle = 0;
	public const int StatusMenu = 1;
	public const int StatusPlaying = 3;
	public const int StatusDead = 4;

	private static readonly byte[] Marker = Encoding.ASCII.GetBytes("__ddstats__\0");
	private const int BlockSize = 320;

	private readonly Process _process;
	private readonly IntPtr _handle;
	private long _blockAddress;
	private readonly byte[] _buffer = new byte[BlockSize];

	private GameMemory(Process process, IntPtr handle)
	{
		_process = process;
		_handle = handle;
	}

	public string GameDirectory { get; private set; } = "";
	public bool HasExited => _process.HasExited;
	public string? LocateMethod { get; private set; }
	/// <summary>The signed-in player's leaderboard id and name, as the game last reported them. 0 and empty until read.</summary>
	public int PlayerId { get; private set; }
	public string PlayerName { get; private set; } = "";

	/// <summary>The game's main window, or zero if it has none yet.</summary>
	public IntPtr FindMainWindow()
	{
		try
		{
			_process.Refresh();
			return _process.MainWindowHandle;
		}
		catch
		{
			return IntPtr.Zero;
		}
	}

	public static GameMemory? TryOpen()
	{
		Process? process = Process.GetProcessesByName("dd").FirstOrDefault();
		if (process == null)
			return null;

		IntPtr handle = Native.OpenProcess(Native.PROCESS_VM_READ | Native.PROCESS_QUERY_INFORMATION, false, process.Id);
		if (handle == IntPtr.Zero)
			return null;

		GameMemory mem = new(process, handle);
		try
		{
			mem.GameDirectory = System.IO.Path.GetDirectoryName(process.MainModule?.FileName) ?? "";
		}
		catch
		{
			// MainModule can throw briefly while the game is starting; the directory is only used to find the spawnset.
		}

		return mem;
	}

	/// <summary>Finds the stats block. Tries the published pointer offset first, then scans memory.</summary>
	public async Task<bool> LocateAsync()
	{
		long? offset = await FetchMarkerOffsetAsync();
		try
		{
			if (offset is > 0 && _process.MainModule is { } module)
			{
				long ptrAddress = module.BaseAddress.ToInt64() + offset.Value;
				if (TryReadInt64(ptrAddress, out long candidate) && IsBlockAt(candidate))
				{
					_blockAddress = candidate;
					LocateMethod = "pointer";
					return true;
				}
			}
		}
		catch
		{
			// MainModule can be unavailable while the game starts; the scan below doesn't need it.
		}

		long scanned = await Task.Run(ScanForBlock);
		if (scanned != 0)
		{
			_blockAddress = scanned;
			LocateMethod = "scan";
			return true;
		}

		return false;
	}

	public bool TryRead(out GameStats stats)
	{
		stats = default;
		if (_blockAddress == 0 || !ReadBytes(_blockAddress, _buffer, BlockSize))
			return false;

		if (!_buffer.AsSpan(0, Marker.Length).SequenceEqual(Marker))
			return false; // block moved or game is shutting down

		// Who is playing: the id at 16 and a 32-byte name at 20. The name is only decoded when the id changes.
		int playerId = BitConverter.ToInt32(_buffer, 16);
		if (playerId != PlayerId)
		{
			PlayerId = playerId;
			int length = _buffer.AsSpan(20, 32).IndexOf((byte)0);
			PlayerName = Encoding.UTF8.GetString(_buffer, 20, length < 0 ? 32 : length).Trim();
		}

		// 17 per-enemy kill counts, two bytes each, starting at 134.
		int[] killsByType = new int[17];
		for (int i = 0; i < killsByType.Length; i++)
			killsByType[i] = BitConverter.ToUInt16(_buffer, 134 + 2 * i);

		stats = new GameStats(
			Timer: BitConverter.ToSingle(_buffer, 52),
			Gems: BitConverter.ToInt32(_buffer, 56),
			Kills: BitConverter.ToInt32(_buffer, 60),
			DaggersFired: BitConverter.ToInt32(_buffer, 64),
			DaggersHit: BitConverter.ToInt32(_buffer, 68),
			IsPlayerAlive: _buffer[168] != 0,
			IsReplay: _buffer[169] != 0,
			IsInGame: _buffer[171] != 0,
			GameStatus: BitConverter.ToInt32(_buffer, 244),
			SurvivalHash: _buffer.AsSpan(208, 16).ToArray(),
			LevelUpTime2: BitConverter.ToSingle(_buffer, 224),
			LevelUpTime3: BitConverter.ToSingle(_buffer, 228),
			LevelUpTime4: BitConverter.ToSingle(_buffer, 232),
			KillsByType: killsByType,
			DeathType: _buffer[170],
			GemsDespawned: BitConverter.ToInt32(_buffer, 84),
			GemsEaten: BitConverter.ToInt32(_buffer, 88),
			LeviathanDownTime: BitConverter.ToSingle(_buffer, 236),
			OrbDownTime: BitConverter.ToSingle(_buffer, 240),
			HomingMax: BitConverter.ToInt32(_buffer, 248),
			HomingMaxTime: BitConverter.ToSingle(_buffer, 252),
			EnemiesAliveMax: BitConverter.ToInt32(_buffer, 256),
			EnemiesAliveMaxTime: BitConverter.ToSingle(_buffer, 260));
		return true;
	}

	private static async Task<long?> FetchMarkerOffsetAsync()
	{
		try
		{
			using HttpClient http = new() { Timeout = TimeSpan.FromSeconds(4) };
			string json = await http.GetStringAsync("https://devildaggers.info/api/process-memory/marker?operatingSystem=Windows");
			using JsonDocument doc = JsonDocument.Parse(json);
			foreach (JsonProperty p in doc.RootElement.EnumerateObject())
			{
				if (p.Name.Equals("value", StringComparison.OrdinalIgnoreCase) && p.Value.TryGetInt64(out long v))
					return v;
			}
		}
		catch
		{
			// Offline or API changed; fall back to scanning.
		}

		return null;
	}

	private long ScanForBlock()
	{
		const int chunk = 1 << 20;
		byte[] buf = new byte[chunk + Marker.Length + 4];
		long address = 0;
		const long max = 0x7FFF_FFFF_FFFF;

		while (address < max)
		{
			if (Native.VirtualQueryEx(_handle, new IntPtr(address), out Native.MEMORY_BASIC_INFORMATION mbi, (uint)Marshal.SizeOf<Native.MEMORY_BASIC_INFORMATION>()) == 0)
				break;

			long regionStart = mbi.BaseAddress.ToInt64();
			long regionSize = mbi.RegionSize.ToInt64();
			if (regionSize <= 0)
				break;

			// The block is writable heap/data; skipping read-only pages avoids matching the string literal in the exe.
			bool writable = (mbi.Protect & (Native.PAGE_READWRITE | Native.PAGE_EXECUTE_READWRITE)) != 0;
			bool guard = (mbi.Protect & Native.PAGE_GUARD) != 0;
			if (mbi.State == Native.MEM_COMMIT && writable && !guard)
			{
				for (long pos = regionStart; pos < regionStart + regionSize; pos += chunk)
				{
					int len = (int)Math.Min(chunk + Marker.Length + 4, regionStart + regionSize - pos);
					if (len < Marker.Length + 4 || !ReadBytes(pos, buf, len))
						continue;

					Span<byte> span = buf.AsSpan(0, len);
					int searchFrom = 0;
					while (true)
					{
						int idx = span[searchFrom..].IndexOf(Marker);
						if (idx < 0)
							break;
						idx += searchFrom;
						if (idx + Marker.Length + 4 <= len)
						{
							int version = BitConverter.ToInt32(buf, idx + Marker.Length);
							if (version is > 0 and < 1000)
								return pos + idx;
						}

						searchFrom = idx + 1;
					}
				}
			}

			address = regionStart + regionSize;
		}

		return 0;
	}

	private bool IsBlockAt(long address)
	{
		if (address == 0)
			return false;
		byte[] b = new byte[Marker.Length];
		return ReadBytes(address, b, b.Length) && b.AsSpan().SequenceEqual(Marker);
	}

	private bool TryReadInt64(long address, out long value)
	{
		byte[] b = new byte[8];
		bool ok = ReadBytes(address, b, 8);
		value = ok ? BitConverter.ToInt64(b, 0) : 0;
		return ok;
	}

	private bool ReadBytes(long address, byte[] buffer, int size)
	{
		return Native.ReadProcessMemory(_handle, new IntPtr(address), buffer, size, out IntPtr read) && read.ToInt64() == size;
	}

	public void Dispose()
	{
		if (_handle != IntPtr.Zero)
			Native.CloseHandle(_handle);
		_process.Dispose();
	}
}
