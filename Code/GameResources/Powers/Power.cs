using Sandbox;
using System.Text.RegularExpressions;

public enum PowerRarity
{
	Common,
	Uncommon,
	Rare,
	Epic,
	Legendary
}

[GameResource( "Power", "power", "Description de la ressource", Icon = "bolt" )]
public partial class Power : GameResource
{
	[Property]
	public string Title { get; set; }

	[Property]
	public BoostType BoostType { get; set; }

	[Property]
	public PowerRarity Rarity { get; set; } = PowerRarity.Common;

	[Property]
	public Texture Image { get; set; }

	[Property, TextArea]
	public string Description { get; set; }

	public Texture GetIcon( bool laser )
	{
		if ( !laser )
			return Image;

		return BoostType switch
		{
			BoostType.FireRate => Texture.Load( "art/asset/icons/laserrecuperation.png" ),
			BoostType.BulletSpeed => Texture.Load( "art/asset/icons/laserduration.png" ),
			_ => Image
		};
	}

	public (string Title, string Description) GetCardText( bool laser, bool hasShotgun )
	{
		if ( BoostType == BoostType.Shotgun )
		{
			if ( laser )
				return (Title, hasShotgun ? "+1 Ray" : "+2 Rays");

			return (Title, hasShotgun ? "+1 Bullet" : "+2 Bullets");
		}

		// Resource descriptions can also contain durations, e.g. "0.25s".
		string description = Regex.Replace( Description ?? "", @"(\d)s\b", "$1 s" );

		if ( !laser )
			return (Title, description);

		return BoostType switch
		{
			BoostType.FireRate => ("Laser Recover", "Recover sooner and refill faster after firing. Time shown includes the delay and a full refill."),
			BoostType.BulletSpeed => ("Laser Duration", "Fire longer before the laser overheats."),
			BoostType.BulletDamage => ("Laser Damage", "+20% damage per ray."),
			_ => (Title, description)
		};
	}

	[Description( "Relative chance of a rarity being rolled for one card, before a power of that rarity is picked." )]
	public static float GetRarityWeight( PowerRarity rarity )
	{
		switch ( rarity )
		{
			case PowerRarity.Uncommon:
				return 35f;
			case PowerRarity.Rare:
				return 28f;
			case PowerRarity.Epic:
				return 13f;
			case PowerRarity.Legendary:
				return 4f;
			default:
				return 55f;
		}
	}
}
