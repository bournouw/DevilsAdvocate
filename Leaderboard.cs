using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace DevilsAdvocate;

public sealed record LeaderboardEntry(int Rank, int PlayerId, string Name, double Time, int Gems);

/// <summary>
/// The game's public leaderboard: look up a rank and download that player's replay.
/// These are the same requests the game makes. Nothing about the local player is sent.
/// Reference: https://github.com/NoahStolk/ddinfo-core/blob/main/docs/game-formats/leaderboard-api.md
/// </summary>
public static class Leaderboard
{
	private const string ScoresUrl = "http://dd.hasmodai.com/dd3/get_scores.php";
	private const string ReplayUrl = "http://dd.hasmodai.com/dd3/get_replay.php";
	private const int ScoresHeaderSize = 83;

	private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

	public static async Task<LeaderboardEntry> GetEntryAsync(int rank)
	{
		if (rank < 1)
			throw new ArgumentOutOfRangeException(nameof(rank), "Rank starts at 1.");

		byte[] body = await PostAsync(ScoresUrl, "offset", (rank - 1).ToString());
		if (body.Length < ScoresHeaderSize + 2 || BitConverter.ToUInt16(body, 59) == 0)
			throw new InvalidDataException($"The leaderboard returned no score for rank {rank}.");

		using MemoryStream ms = new(body);
		using BinaryReader br = new(ms);
		ms.Position = ScoresHeaderSize;
		int nameLength = br.ReadInt16();
		if (nameLength < 0 || nameLength > 64)
			throw new InvalidDataException("The leaderboard response isn't in the expected format.");

		string name = Encoding.UTF8.GetString(br.ReadBytes(nameLength));
		int entryRank = br.ReadInt32();
		int playerId = br.ReadInt32();
		br.ReadInt32(); // unidentified
		double time = br.ReadInt32() / 10000.0;
		br.ReadInt32(); // kills
		br.ReadInt32(); // daggers fired
		br.ReadInt32(); // daggers hit
		int gems = br.ReadInt32();
		if (entryRank != rank)
			throw new InvalidDataException("The leaderboard response isn't in the expected format.");

		return new LeaderboardEntry(entryRank, playerId, name, time, gems);
	}

	public static async Task<byte[]> DownloadReplayAsync(int playerId)
	{
		byte[] body = await PostAsync(ReplayUrl, "replay", playerId.ToString());
		if (body.Length < 16)
			throw new InvalidDataException("The leaderboard has no replay for this player.");
		return body;
	}

	private static async Task<byte[]> PostAsync(string url, string key, string value)
	{
		using FormUrlEncodedContent content = new(new Dictionary<string, string> { [key] = value });
		using HttpResponseMessage response = await Http.PostAsync(url, content);
		response.EnsureSuccessStatusCode();
		return await response.Content.ReadAsByteArrayAsync();
	}
}
