using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace DevilsAdvocate;

/// <summary>A player's best run as the leaderboard lists it.</summary>
public sealed record LeaderboardEntry(int Rank, int PlayerId, string Name, double Time, int Gems, int Kills = 0, int DaggersFired = 0, int DaggersHit = 0, int DeathType = -1, LifetimeTotals? Lifetime = null);

/// <summary>What a player has done across every run they ever submitted, as the leaderboard counts it.</summary>
public sealed class LifetimeTotals
{
	/// <summary>Runs ended. Every run ends in a death, so this is also the number of runs.</summary>
	public long Deaths { get; set; }
	public long Kills { get; set; }
	public long DaggersFired { get; set; }
	public long DaggersHit { get; set; }
	public long Gems { get; set; }
	/// <summary>Time alive, in seconds, added up over every run.</summary>
	public double Seconds { get; set; }
}

/// <summary>
/// The game's public leaderboard: look up a rank or a player, and download a player's replay.
/// These are the same requests the game makes. Only what is being looked up is sent.
/// Reference: https://github.com/NoahStolk/ddinfo-core/blob/main/docs/game-formats/leaderboard-api.md
/// </summary>
public static class Leaderboard
{
	private const string ScoresUrl = "http://dd.hasmodai.com/dd3/get_scores.php";
	private const string SearchUrl = "http://dd.hasmodai.com/dd3/get_user_search_public.php";
	private const string UserUrl = "http://dd.hasmodai.com/dd3/get_user_by_id_public.php";
	private const string ReplayUrl = "http://dd.hasmodai.com/dd3/get_replay.php";
	private const int ScoresHeaderSize = 83;
	private const int UserHeaderSize = 19;

	private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

	public static async Task<LeaderboardEntry> GetEntryAsync(int rank)
	{
		if (rank < 1)
			throw new ArgumentOutOfRangeException(nameof(rank), "Rank starts at 1.");

		byte[] body = await PostAsync(ScoresUrl, "offset", (rank - 1).ToString(CultureInfo.InvariantCulture));
		if (body.Length < ScoresHeaderSize + 2 || BitConverter.ToUInt16(body, 59) == 0)
			throw new InvalidDataException($"The leaderboard returned no score for rank {rank}.");

		using MemoryStream ms = new(body);
		using BinaryReader br = new(ms);
		ms.Position = ScoresHeaderSize;
		LeaderboardEntry entry = ReadEntry(br) ?? throw new InvalidDataException("The leaderboard response isn't in the expected format.");
		if (entry.Rank != rank)
			throw new InvalidDataException("The leaderboard response isn't in the expected format.");
		return entry;
	}

	/// <summary>Players whose name contains the text, as the leaderboard's own search returns them. The search takes 3 to 16 characters.</summary>
	public static async Task<List<LeaderboardEntry>> SearchAsync(string name)
	{
		byte[] body = await PostAsync(SearchUrl, "search", name);
		List<LeaderboardEntry> entries = [];
		if (body.Length < UserHeaderSize)
			return entries;

		int count = BitConverter.ToUInt16(body, 11);
		using MemoryStream ms = new(body);
		using BinaryReader br = new(ms);
		ms.Position = UserHeaderSize;
		for (int i = 0; i < count; i++)
		{
			if (ReadEntry(br) is not LeaderboardEntry entry)
				break;
			entries.Add(entry);
			ms.Position += 4; // unidentified
		}

		return entries;
	}

	/// <summary>The player with this id, or null if the leaderboard has none.</summary>
	public static async Task<LeaderboardEntry?> GetByIdAsync(int playerId)
	{
		byte[] body = await PostAsync(UserUrl, "uid", playerId.ToString(CultureInfo.InvariantCulture));
		if (body.Length < UserHeaderSize + 2)
			return null;

		using MemoryStream ms = new(body);
		using BinaryReader br = new(ms);
		ms.Position = UserHeaderSize;
		return ReadEntry(br) is LeaderboardEntry entry && entry.PlayerId == playerId ? entry : null;
	}

	/// <summary>
	/// Finds one player from what was typed: a player id, or a name. A name must match exactly one player.
	/// When it doesn't, the exception's message says what was found instead.
	/// </summary>
	/// <param name="text">A name, or a player id in digits.</param>
	/// <param name="knownId">The id the game reported for this name, if it's the player on this PC.</param>
	public static async Task<LeaderboardEntry> FindPlayerAsync(string text, int? knownId = null)
	{
		text = text.Trim();
		int? id = knownId ?? (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int typed) ? typed : null);
		if (id is int playerId)
			return await GetByIdAsync(playerId) ?? throw new InvalidDataException($"The leaderboard has no player with id {playerId}.");

		if (text.Length is < 3 or > 16)
			throw new InvalidDataException("The leaderboard's search needs a name of 3 to 16 characters.");

		List<LeaderboardEntry> found = await SearchAsync(text);
		List<LeaderboardEntry> exact = found.Where(e => e.Name.Equals(text, StringComparison.OrdinalIgnoreCase)).ToList();
		if (exact.Count == 1)
			return exact[0];
		if (exact.Count == 0 && found.Count == 1)
			return found[0];

		// Names aren't unique, so more than one match can't be settled here.
		List<LeaderboardEntry> shown = (exact.Count > 0 ? exact : found).OrderBy(e => e.Rank).Take(5).ToList();
		string list = string.Join(", ", shown.Select(e => $"{e.Name} ({e.Time.ToString("0.0", CultureInfo.InvariantCulture)}s, id {e.PlayerId})"));
		throw new InvalidDataException(exact.Count > 1
			? $"{exact.Count} players are called {text}: {list}. Type the id of the one you mean."
			: found.Count == 0
				? $"The leaderboard has no player called {text}."
				: $"No player is called exactly {text}. {found.Count} names contain it, such as {list}. Type the full name or the id.");
	}

	public static async Task<byte[]> DownloadReplayAsync(int playerId)
	{
		byte[] body = await PostAsync(ReplayUrl, "replay", playerId.ToString(CultureInfo.InvariantCulture));
		if (body.Length < 16)
			throw new InvalidDataException("The leaderboard has no replay for this player.");
		return body;
	}

	/// <summary>One player entry, up to and including the six lifetime totals. Null when the data runs out or isn't an entry.</summary>
	private static LeaderboardEntry? ReadEntry(BinaryReader br)
	{
		Stream stream = br.BaseStream;
		if (stream.Length - stream.Position < 2)
			return null;

		int nameLength = br.ReadInt16();
		if (nameLength < 0 || nameLength > 64 || stream.Length - stream.Position < nameLength + 84)
			return null;

		string name = Encoding.UTF8.GetString(br.ReadBytes(nameLength));
		int rank = br.ReadInt32();
		int playerId = br.ReadInt32();
		br.ReadInt32(); // unidentified
		double time = br.ReadInt32() / 10000.0;
		int kills = br.ReadInt32();
		int daggersFired = br.ReadInt32();
		int daggersHit = br.ReadInt32();
		int gems = br.ReadInt32();
		int deathType = br.ReadInt32();
		// Six lifetime totals, eight bytes each. Time is in the same ten-thousandths of a second as a run's time.
		LifetimeTotals lifetime = new()
		{
			Deaths = (long)br.ReadUInt64(),
			Kills = (long)br.ReadUInt64(),
			DaggersFired = (long)br.ReadUInt64(),
			Seconds = br.ReadUInt64() / 10000.0,
			Gems = (long)br.ReadUInt64(),
			DaggersHit = (long)br.ReadUInt64(),
		};
		return new LeaderboardEntry(rank, playerId, name, time, gems, kills, daggersFired, daggersHit, deathType, lifetime);
	}

	private static async Task<byte[]> PostAsync(string url, string key, string value)
	{
		using FormUrlEncodedContent content = new(new Dictionary<string, string> { [key] = value });
		using HttpResponseMessage response = await Http.PostAsync(url, content);
		response.EnsureSuccessStatusCode();
		return await response.Content.ReadAsByteArrayAsync();
	}
}
