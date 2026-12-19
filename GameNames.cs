namespace DevilsAdvocate;

/// <summary>
/// The game's own names for the things it counts by number.
/// Reference: https://github.com/NoahStolk/ddinfo-core/blob/main/docs/game-formats/death-types.md
/// </summary>
internal static class GameNames
{
	/// <summary>Enemy types in the order the game counts kills: entry 0 is Skull I, entry 16 is Spider egg.</summary>
	public static readonly string[] EnemyKinds =
	[
		"Skull I", "Skull II", "Skull III", "Spiderling", "Skull IV", "Squid I", "Squid II", "Squid III", "Centipede",
		"Gigapede", "Spider I", "Spider II", "Leviathan", "Orb", "Thorn", "Ghostpede", "Spider egg",
	];

	// The word the game shows on the death screen. Type 0 is falling off; types 1 to 16 follow the enemy order above.
	private static readonly string[] Deaths =
	[
		"Fallen", "Swarmed", "Impaled", "Gored", "Infested", "Opened", "Purged", "Desecrated", "Sacrificed",
		"Eviscerated", "Annihilated", "Intoxicated", "Envenomated", "Incarnated", "Discarnated", "Entangled", "Haunted",
	];

	/// <summary>The death screen's word for a death type, or null for a number the game doesn't use.</summary>
	public static string? Death(int? type) => type is >= 0 and <= 16 ? Deaths[type.Value] : null;

	/// <summary>What killed the player, for a death type: an enemy, or the fall.</summary>
	public static string? Killer(int? type) => type switch
	{
		0 => "fell off the arena",
		>= 1 and <= 16 => "killed by a " + EnemyKinds[type.Value - 1],
		_ => null,
	};
}
