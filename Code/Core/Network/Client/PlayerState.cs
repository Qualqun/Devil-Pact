using Sandbox;
using System.Collections.Generic;
using System.Linq;

public enum BoostType
{
	Hp,
	Lives,
	MoveSpeed,
	FireRate,
	TimeInvulnerability,
	BulletDamage,
	BulletSpeed,
	Shotgun,
	Uzi,
	Sniper,
	Percing,
	Bounce,
	Explosion,
	HomingShot,
	Laser,
	OrbMagnet,
	Flamethrower,
	FlameWidth,
	CritChance,
	CritDamage
}

public enum ModifierType
{
	Shotgun,
	Uzi,
	Sniper,
	Percing,
	Bounce,
	Explosion,
	HomingShot,
	Laser,
	Flamethrower
}

public sealed class PlayerState : Component
{
	[Property, Sync] public float MaxHp { get; set; } = 100f;
	[Sync( SyncFlags.FromHost )] public float Hp { get; set; } = 100f;
	[Property, Sync] public int MaxLives { get; set; } = 5;
	[Sync( SyncFlags.FromHost )] public int Lives { get; set; } = 5;
	[Property, Sync] public int Experience { get; set; } = 0;
	[Property, Sync] public bool Dead { get; set; } = false;
	[Property, Sync, Group( "Pact XP" ), Title( "Starting XP Threshold" )] public int MaxExperience { get; set; } = 100;
	[Property, Group( "Pact XP" ), Title( "Growth per Card (%)" )] public float ExperienceGrowthPercent { get; set; } = 10f;
	[Property, Sync] public int XpMultiplier { get; set; } = 3;
	[Property, Sync] public float MoveSpeed { get; set; } = 220f;
	[Property, Sync, Group( "XP Orbs" )] public float AttractionRadius { get; set; } = 120f;
	[Property, Sync] public float TimeInvulnerability { get; set; } = 1f;
	[Property, Sync] public float BaseFireRate { get; set; } = 1.25f;
	[Property, Sync] public float BaseBulletDamage { get; set; } = 12f;
	[Property, Sync] public float BaseBulletSize { get; set; } = 1f;
	[Property, Sync] public float BaseBulletSpeed { get; set; } = 650f;
	[Property, Sync( SyncFlags.FromHost )] public bool RewardTaken { get; set; } = false;
	[Property, Sync] public float FireRateMultiplier { get; set; } = 1f;
	[Property, Sync, Range( 0f, 0.75f )] public float CritChance { get; set; } = 0.05f;
	[Property, Sync] public float CritMultiplier { get; set; } = 2f;
	[Property, Sync] public float DamageMultiplier { get; set; } = 1f;
	[Property, Sync] public float SizeMultiplier { get; set; } = 1f;
	[Property, Sync] public NetList<ModifierType> ActiveModifiers { get; set; } = new();
	[Sync] public Vector3 Velocity { get; set; } = Vector3.Zero;

	const float CritChanceBonus = 0.02f;
	const float CritMultiplierBonus = 0.3f;

	const float DamageGrowth = 1.20f;
	const float FireRateGrowth = 1.15f;

	float NextMoveSpeed => System.MathF.Min( MoveSpeed + 15f, 400f );
	float NextAttractionRadius => System.MathF.Min( AttractionRadius + OrbMagnetRangeBonus, 500f );
	float NextInvulnerability => System.MathF.Min( TimeInvulnerability + 0.25f, 2.5f );
	float NextCritChance => System.MathF.Min( System.MathF.Round( CritChance + CritChanceBonus, 4 ), 0.75f );

	public bool IsBoostMaxed( BoostType boost ) => boost switch
	{
		BoostType.MoveSpeed => MoveSpeed >= NextMoveSpeed,
		BoostType.OrbMagnet => AttractionRadius >= NextAttractionRadius,
		BoostType.TimeInvulnerability => TimeInvulnerability >= NextInvulnerability,
		BoostType.CritChance => CritChance >= NextCritChance,
		_ => false
	};

	public float FireRate => BaseFireRate * FireRateMultiplier;
	public float BulletDamage => BaseBulletDamage * DamageMultiplier;
	public float BulletSize => BaseBulletSize * SizeMultiplier;
	public float BulletSpeed => BaseBulletSpeed;

	#region Spawn snapshot

	[Description( "Values the prefab was spawned with, restored when the whole game is reset." )]
	bool spawnStatsCaptured;
	float spawnMaxHp;
	int spawnMaxLives;
	int spawnExperience;
	int spawnMaxExperience;
	int spawnXpMultiplier;
	float spawnMoveSpeed;
	float spawnAttractionRadius;
	const float OrbMagnetRangeBonus = 50f;
	float spawnTimeInvulnerability;
	float spawnBaseFireRate;
	float spawnBaseBulletDamage;
	float spawnCritChance;
	float spawnCritMultiplier;
	float spawnBaseBulletSize;
	float spawnBaseBulletSpeed;

	[Description( "Max hp the prefab spawns with, readable from any machine." )]
	public float SpawnMaxHp => spawnMaxHp;

	protected override void OnAwake()
	{
		base.OnAwake();

		CaptureSpawnStats();
	}

	void CaptureSpawnStats()
	{
		if ( spawnStatsCaptured )
			return;

		spawnStatsCaptured = true;

		Lives = MaxLives;
		spawnMaxHp = MaxHp;
		spawnMaxLives = MaxLives;
		spawnExperience = Experience;
		spawnMaxExperience = System.Math.Max( 1, MaxExperience );
		MaxExperience = spawnMaxExperience;
		spawnXpMultiplier = XpMultiplier;
		spawnMoveSpeed = MoveSpeed;
		spawnAttractionRadius = AttractionRadius;
		spawnTimeInvulnerability = TimeInvulnerability;
		spawnBaseFireRate = BaseFireRate;
		spawnBaseBulletDamage = BaseBulletDamage;
		spawnCritChance = CritChance;
		spawnCritMultiplier = CritMultiplier;
		spawnBaseBulletSize = BaseBulletSize;
		spawnBaseBulletSpeed = BaseBulletSpeed;
	}

	#endregion

	#region Run stats

	public int Kills { get; private set; }
	public float DamageDealt { get; private set; }
	public int Deaths { get; private set; }
	public int PactsMade { get; private set; }
	public int LevelsGained { get; private set; }
	public List<BoostType> ClaimedBoosts { get; private set; } = new();

	[Rpc.Owner]
	public void AddDamageDealt( float amount ) => DamageDealt += amount;
	public void AddDeath() => Deaths++;
	public void AddLevelGained() => LevelsGained++;

	public void AddPactMade()
	{
		PactsMade++;
		RunAchievements.OnPactMade();
	}

	[Rpc.Owner]
	public void Owner_AddKill()
	{
		Kills++;
		RunAchievements.OnKill();
	}

	void ResetRunStats()
	{
		Kills = 0;
		DamageDealt = 0f;
		Deaths = 0;
		PactsMade = 0;
		LevelsGained = 0;
		ClaimedBoosts.Clear();
	}

	#endregion

	private void AddModifier( ModifierType modifier )
	{
		ActiveModifiers.Add( modifier );
	}

	#region Laser

	public const float LaserDpsFactor = 1.6f;
	const float BaseLaserDuration = 3f;

	[Property, Sync, Group( "Laser" ), Title( "Base Refill Time (s)" )]
	public float BaseLaserRefillTime { get; set; } = 1.5f;

	[Property, Sync, Group( "Laser" ), Title( "Base Refill Delay (s)" )]
	public float BaseLaserRefillDelay { get; set; } = 0.3f;

	public bool HasLaser => ActiveModifiers.Contains( ModifierType.Laser );

	// Use the original gun cadence for damage. Only recharge scales with current fire rate.
	public float LaserDps => BulletDamage * spawnBaseFireRate * LaserDpsFactor;
	public float LaserRecuperation => FireRate / spawnBaseFireRate;
	public float LaserRefillTime => System.MathF.Max( 0.001f, BaseLaserRefillTime ) / LaserRecuperation;
	public float LaserRefillDelay => System.MathF.Max( 0f, BaseLaserRefillDelay ) / LaserRecuperation;
	public float LaserRecoverTime => LaserRefillDelay + LaserRefillTime;
	public float LaserDuration => DurationForSpeed( BulletSpeed );

	float DurationForSpeed( float speed ) => BaseLaserDuration * speed / spawnBaseBulletSpeed;

	[Property, Group( "Debug" ), Description( "Spawns the player already holding the Laser, to test it. Remove before committing." )]
	public bool DebugStartWithLaser { get; set; } = true;

	protected override void OnStart()
	{
		base.OnStart();

		if ( !IsProxy )
			GiveDebugWeapon();
	}

	void GiveDebugWeapon()
	{
		if ( DebugStartWithFlamethrower && !HasFlamethrower )
			AddModifier( ModifierType.Flamethrower );
		else if ( DebugStartWithLaser && !HasLaser )
			AddModifier( ModifierType.Laser );
	}

	[Description( "Taking the laser keeps Shotgun, Homing Shot, Piercing and Bounce." )]
	public static bool IsIncompatibleWithLaser( BoostType boost )
	{
		switch ( boost )
		{
			case BoostType.Uzi:
			case BoostType.Sniper:
			case BoostType.Explosion:
				return true;
			default:
				return false;
		}
	}

	static ModifierType? ToModifier( BoostType boost )
	{
		switch ( boost )
		{
			case BoostType.Percing: return ModifierType.Percing;
			case BoostType.Shotgun: return ModifierType.Shotgun;
			case BoostType.Uzi: return ModifierType.Uzi;
			case BoostType.Sniper: return ModifierType.Sniper;
			case BoostType.Bounce: return ModifierType.Bounce;
			case BoostType.HomingShot: return ModifierType.HomingShot;
			case BoostType.Explosion: return ModifierType.Explosion;
			default: return null;
		}
	}

	[Description( "Incompatible powers the player holds right now, the ones taking the Laser would remove." )]
	public List<BoostType> GetLaserRemovals()
	{
		var removals = new List<BoostType>();

		foreach ( BoostType boost in System.Enum.GetValues<BoostType>() )
		{
			var modifier = ToModifier( boost );

			if ( modifier.HasValue && IsIncompatibleWithLaser( boost ) && ActiveModifiers.Contains( modifier.Value ) )
				removals.Add( boost );
		}

		return removals;
	}

	void RemoveLaserIncompatibles()
	{
		int sniperStacks = ActiveModifiers.Count( m => m == ModifierType.Sniper );

		// The Sniper card also gave bullet speed and a Piercing stack, take both back with it
		for ( int i = 0; i < sniperStacks; i++ )
		{
			BaseBulletSpeed -= 100f;
			ActiveModifiers.Remove( ModifierType.Percing );
		}

		foreach ( BoostType boost in GetLaserRemovals() )
		{
			var modifier = ToModifier( boost ).Value;

			while ( ActiveModifiers.Contains( modifier ) )
				ActiveModifiers.Remove( modifier );
		}

		// Shotgun is the only weapon card retained by the laser.
		var factors = ShotgunOutPut.Factors( ShotgunStacks );

		FireRateMultiplier = factors.Rate;
		DamageMultiplier = factors.Damage;
	}

	#endregion

	#region Flamethrower

	[Description( "Direct flamethrower damage per second compared to the gun. Lower than the gun because it hits a whole cone and leaves a burn on top." )]
	public const float FlamethrowerDpsFactor = 0.9f;

	public bool HasFlamethrower => ActiveModifiers.Contains( ModifierType.Flamethrower );

	public float FlamethrowerDps => BulletDamage * FireRate * FlamethrowerDpsFactor;

	[Property, Group( "Debug" ), Description( "Spawns the player already holding the Flamethrower, to test it. Remove before committing." )]
	public bool DebugStartWithFlamethrower { get; set; } = false;

	public const float FlameBaseRange = 200f;
	[Description( "Range each Bullet Speed card gives while holding the Flamethrower." )]
	public const float FlameRangeBonus = 40f;

	// Half of the cone: 15 means a 30° cone
	public const float FlameBaseHalfAngle = 15f;
	[Description( "Half-angle each Wide Nozzle card adds, so +8° on the whole cone." )]
	public const float FlameHalfAngleBonus = 4f;
	public const float FlameMaxHalfAngle = 45f;

	[Sync] public float FlameRange { get; set; } = FlameBaseRange;
	[Sync] public float FlameHalfAngle { get; set; } = FlameBaseHalfAngle;

	public bool FlameWidthMaxed => FlameHalfAngle >= FlameMaxHalfAngle;

	[Description( "Powers the player holds right now that taking the Flamethrower would remove: the Laser and every bullet power." )]
	public List<BoostType> GetFlamethrowerRemovals()
	{
		var removals = new List<BoostType>();

		if ( HasLaser )
			removals.Add( BoostType.Laser );

		foreach ( BoostType boost in System.Enum.GetValues<BoostType>() )
		{
			var modifier = ToModifier( boost );

			if ( modifier.HasValue && ActiveModifiers.Contains( modifier.Value ) )
				removals.Add( boost );
		}

		return removals;
	}

	void RemoveFlamethrowerIncompatibles()
	{
		int sniperStacks = ActiveModifiers.Count( m => m == ModifierType.Sniper );

		// The Sniper card also gave bullet speed, take it back with it
		BaseBulletSpeed -= 100f * sniperStacks;

		foreach ( ModifierType modifier in ActiveModifiers.Where( m => m != ModifierType.Flamethrower ).ToList() )
			ActiveModifiers.Remove( modifier );

		// Only the weapon cards touch the multipliers
		FireRateMultiplier = 1f;
		DamageMultiplier = 1f;
	}

	[Description( "Powers that shape or change bullets. The flames ignore all of them." )]
	public static bool IsBulletPower( BoostType boost ) => ToModifier( boost ).HasValue;

	#endregion

	public void TakeDamage( float amount )
	{
		if ( !Networking.IsHost )
			return;

		Hp -= amount;
	}

	public void WinLife()
	{
		Lives++;
	}

	public void LoseLife()
	{
		Lives = System.Math.Max( 0, Lives - 1 );
	}

	
	public bool AddExperience( int amount )
	{
		long totalExperience = (long)Experience + amount;
		int units = (int)(totalExperience / MaxExperience);

		Experience = (int)(totalExperience % MaxExperience);
		XpMultiplier += units;

		// The pickup notification counts the first level gained.
		if ( units > 1 && !IsProxy )
			LevelsGained += units - 1;

		return units > 0;
	}

	
	[Rpc.Host]
	public void Host_LoseLife()
	{
		LoseLife();
	}

	public void LoseHalfLevels()
	{
		if ( !Networking.IsHost )
			return;

		XpMultiplier = System.Math.Max( 0, XpMultiplier / 2 );
	}

	[Rpc.Host]
	public void Host_ConsumeLevel()
	{
		XpMultiplier = System.Math.Max( 0, XpMultiplier - 1 );
	}

	[Rpc.Host]
	public void Host_TakeReward()
	{
		RewardTaken = true;
	}
	[Rpc.Host]
	public void Host_ApplyBoost( BoostType boost )
	{
		switch ( boost )
		{
			case BoostType.Hp:
				Hp += 25f;
				break;
			case BoostType.Lives:
				Lives += 1;
				break;
		}
	}

	[Rpc.Broadcast]
	public void Broadcast_ResetAll()
	{
		CaptureSpawnStats();

		if ( Networking.IsHost )
		{
			Hp = spawnMaxHp;
			Lives = spawnMaxLives;
			Experience = spawnExperience;
			XpMultiplier = spawnXpMultiplier;
			RewardTaken = false;
		}

		if ( IsProxy )
			return;

		MaxHp = spawnMaxHp;
		MaxLives = spawnMaxLives;
		MaxExperience = spawnMaxExperience;
		MoveSpeed = spawnMoveSpeed;
		AttractionRadius = spawnAttractionRadius;
		TimeInvulnerability = spawnTimeInvulnerability;

		BaseFireRate = spawnBaseFireRate;
		BaseBulletDamage = spawnBaseBulletDamage;
		CritChance = spawnCritChance;
		CritMultiplier = spawnCritMultiplier;
		BaseBulletSize = spawnBaseBulletSize;
		BaseBulletSpeed = spawnBaseBulletSpeed;

		FireRateMultiplier = 1f;
		DamageMultiplier = 1f;
		SizeMultiplier = 1f;

		FlameRange = FlameBaseRange;
		FlameHalfAngle = FlameBaseHalfAngle;

		Dead = false;

		ActiveModifiers.Clear();
		GiveDebugWeapon();
		ResetRunStats();
	}

	public void ResetRewardTaken()
	{
		if ( !Networking.IsHost )
			return;

		RewardTaken = false;
	}

	#region Authority Methods

	int ShotgunStacks => ActiveModifiers.Count( m => m == ModifierType.Shotgun );

	(float Rate, float Damage) NextShotgunFactors()
	{
		int stacks = ShotgunStacks;
		var current = ShotgunOutPut.Factors( stacks );
		var next = ShotgunOutPut.Factors( stacks + 1 );

		// Replace only the Shotgun contribution, preserving other weapon multipliers.
		return (next.Rate / current.Rate, next.Damage / current.Damage);
	}

	(float Rate, float Damage) WeaponFactors( BoostType boost ) => boost switch
	{
		BoostType.Uzi => (1.5f, 0.8f),
		BoostType.Shotgun => NextShotgunFactors(),
		BoostType.Sniper when !ActiveModifiers.Contains( ModifierType.Sniper ) => (0.65f, 1.8f),
		BoostType.Sniper => (1f, 1.15f),
		_ => (1f, 1f)
	};

	[Authority]
	public void ApplyBoost( BoostType boost )
	{
		if ( IsBoostMaxed( boost ) )
			return;

		double growthFactor = 1d + System.Math.Max( 0f, ExperienceGrowthPercent ) / 100d;

		Host_ConsumeLevel();
		Host_ApplyBoost( boost );

		ClaimedBoosts.Add( boost );
		double threshold = spawnMaxExperience * System.Math.Pow( growthFactor, ClaimedBoosts.Count );
		MaxExperience = (int)System.Math.Min( int.MaxValue, System.Math.Round( threshold, System.MidpointRounding.AwayFromZero ) );

		RunAchievements.OnPowerClaimed( ClaimedBoosts );

		switch ( boost )
		{
			case BoostType.Hp:
				MaxHp += 25f;
				break;
			case BoostType.Lives:
				MaxLives += 1;
				break;
			case BoostType.MoveSpeed:
				MoveSpeed = NextMoveSpeed;
				break;
			case BoostType.OrbMagnet:
				AttractionRadius = NextAttractionRadius;
				break;
			case BoostType.FireRate:
				BaseFireRate *= FireRateGrowth;
				break;
			case BoostType.TimeInvulnerability:
				TimeInvulnerability = NextInvulnerability;
				break;
			case BoostType.BulletDamage:
				BaseBulletDamage *= DamageGrowth;
				break;
			case BoostType.CritChance:
				CritChance = NextCritChance;
				break;
			case BoostType.CritDamage:
				CritMultiplier += CritMultiplierBonus;
				break;
			// The flames have no bullets: the card makes them reach further instead
			case BoostType.BulletSpeed:
				if ( HasFlamethrower )
					FlameRange += FlameRangeBonus;
				else
					BaseBulletSpeed += 100f;
				break;

			case BoostType.Shotgun:
			case BoostType.Uzi:
			case BoostType.Sniper:
			{
				var factors = WeaponFactors( boost );

				FireRateMultiplier *= factors.Rate;
				DamageMultiplier *= factors.Damage;
				AddModifier( ToModifier( boost ).Value );

				if ( boost == BoostType.Sniper )
				{
					BaseBulletSpeed += 100f;
					AddModifier( ModifierType.Percing );
				}
				break;
			}

			case BoostType.Percing:
				AddModifier( ModifierType.Percing );
				break;
			case BoostType.Bounce:
				AddModifier( ModifierType.Bounce );
				break;
			case BoostType.Explosion:
				AddModifier( ModifierType.Explosion );
				break;
			case BoostType.HomingShot:
				AddModifier( ModifierType.HomingShot );
				break;

			case BoostType.Laser:
				RemoveLaserIncompatibles();

				while ( ActiveModifiers.Contains( ModifierType.Flamethrower ) )
					ActiveModifiers.Remove( ModifierType.Flamethrower );

				AddModifier( ModifierType.Laser );
				break;

			case BoostType.Flamethrower:
				RemoveFlamethrowerIncompatibles();
				AddModifier( ModifierType.Flamethrower );
				break;
			case BoostType.FlameWidth:
				FlameHalfAngle = System.MathF.Min( FlameHalfAngle + FlameHalfAngleBonus, FlameMaxHalfAngle );
				break;
		}
	}

	public List<(string Label, string From, string To)> GetBoostPreview( BoostType boost )
	{
		var lines = new List<(string Label, string From, string To)>();

		void Add( string label, float from, float to ) => lines.Add( (label, from.ToString( "0.##" ), to.ToString( "0.##" )) );

		void AddRate( float factor )
		{
			if ( HasLaser )
				lines.Add( ("Laser Recover", $"{LaserRecoverTime:0.00}", $"{LaserRecoverTime / factor:0.00}") );
			else
				Add( "Fire Rate", FireRate, FireRate * factor );
		}

		void AddStacks( ModifierType modifier )
		{
			int stacks = ActiveModifiers.Count( m => m == modifier );
			Add( "Stacks", stacks, stacks + 1 );
		}

		switch ( boost )
		{
			case BoostType.Hp:
				Add( "Max HP", MaxHp, MaxHp + 25f );
				break;
			case BoostType.Lives:
				Add( "Lives", MaxLives, MaxLives + 1 );
				break;
			case BoostType.MoveSpeed:
				Add( "Move Speed", MoveSpeed, NextMoveSpeed );
				break;
			case BoostType.OrbMagnet:
				Add( "Collection Range", AttractionRadius, NextAttractionRadius );
				break;
			case BoostType.FireRate:
				AddRate( FireRateGrowth );
				break;
			case BoostType.TimeInvulnerability:
				Add( "Invulnerability", TimeInvulnerability, NextInvulnerability );
				break;
			case BoostType.BulletDamage:
				if ( HasLaser )
					Add( "DPS / Ray", LaserDps, LaserDps * DamageGrowth );
				else
					Add( "Damage", BulletDamage, BulletDamage * DamageGrowth );
				break;
			case BoostType.CritChance:
				lines.Add( ("Crit Chance", $"{CritChance * 100f:0.##}%", $"{NextCritChance * 100f:0.##}%") );
				break;
			case BoostType.CritDamage:
				lines.Add( ("Crit Multiplier", $"×{CritMultiplier:0.##}", $"×{CritMultiplier + CritMultiplierBonus:0.##}") );
				break;
			case BoostType.BulletSpeed:
				if ( HasLaser )
					Add( "Laser Duration", LaserDuration, DurationForSpeed( BulletSpeed + 100f ) );
				else if ( HasFlamethrower )
					Add( "Flame Range", FlameRange, FlameRange + FlameRangeBonus );
				else
					Add( "Bullet Speed", BulletSpeed, BulletSpeed + 100f );
				break;

			case BoostType.Shotgun:
			case BoostType.Uzi:
			case BoostType.Sniper:
			{
				var factors = WeaponFactors( boost );

				if ( factors.Rate != 1f )
					AddRate( factors.Rate );

				if ( factors.Damage != 1f && !HasLaser )
					Add( "Damage", BulletDamage, BulletDamage * factors.Damage );

				if ( boost == BoostType.Sniper )
					Add( "Bullet Speed", BulletSpeed, BulletSpeed + 100f );

				if ( boost == BoostType.Shotgun )
				{
					int stacks = ShotgunStacks;

					Add( HasLaser ? "Rays" : "Pellets", ShotgunOutPut.ProjectileCount( stacks ), ShotgunOutPut.ProjectileCount( stacks + 1 ) );

					if ( HasLaser && factors.Damage != 1f )
						Add( "DPS / Ray", LaserDps, LaserDps * factors.Damage );
				}
				break;
			}

			case BoostType.Percing:
				AddStacks( ModifierType.Percing );
				break;
			case BoostType.Bounce:
				AddStacks( ModifierType.Bounce );
				break;
			case BoostType.Explosion:
				AddStacks( ModifierType.Explosion );
				break;
			case BoostType.HomingShot:
				AddStacks( ModifierType.HomingShot );
				break;

			// Compare one projectile stream to one ray, retaining Shotgun penalties.
			case BoostType.Laser:
			{
				int stacks = ShotgunStacks;
				var factors = ShotgunOutPut.Factors( stacks );
				float gunDps = BulletDamage * FireRate;
				float laserDps = BaseBulletDamage * factors.Damage * spawnBaseFireRate * LaserDpsFactor;

				Add( stacks > 0 ? "DPS / Shot → Ray" : "DPS", gunDps, laserDps );
				break;
			}

			// Direct damage per second against the current weapon, before the burn it leaves
			case BoostType.Flamethrower:
			{
				float currentDps = HasLaser ? LaserDps : BulletDamage * FireRate;
				float flameDps = BaseBulletDamage * BaseFireRate * FlamethrowerDpsFactor;

				Add( "DPS", currentDps, flameDps );
				break;
			}
			case BoostType.FlameWidth:
				Add( "Flame Cone", FlameHalfAngle * 2f, System.MathF.Min( FlameHalfAngle + FlameHalfAngleBonus, FlameMaxHalfAngle ) * 2f );
				break;
		}

		return lines;
	}

	#endregion
}
