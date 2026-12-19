using Sandbox;
using System;

/// <summary>
/// The Laser power: a continuous beam fired while the button is held, with a heat gauge that
/// overheats when drained. Piercing lets it go through enemies and Bounce reflects it off walls,
/// one per stack like the bullets. Lives on the player prefab next to PlayerBehaviour, which only forwards
/// Fire() here once the player has the Laser.
/// </summary>
public sealed class PlayerLaser : Component, IHeatWeapon
{
	[Property, Group( "Refs" )] public PlayerBehaviour Player { get; set; }

	#region Beam

	// Written by the owner, read by every machine to draw the beam
	[Sync] public bool IsFiring { get; set; }
	[Description( "Where each straight stretch of the beam ends: one point per bounce, then the end of the beam." )]
	[Sync] public NetList<Vector3> BeamPoints { get; set; } = new();

	const float Range = 3000f;
	const float Radius = 12f;
	const float TicksPerSecond = 15f;
	const float ShootFxInterval = 0.25f;
	const string HitFxPrefab = "art/fx/prefab/gunhit.prefab";

	static readonly string[] IgnoredTags = { "player", "ground", "bullet" };

	bool triggerHeld;
	TimeUntil nextTick;
	TimeSince sinceTick;
	TimeUntil nextShootFx;

	// Result of the last Trace, reused every frame
	readonly List<Vector3> points = new();
	readonly List<(GameObject Enemy, Vector3 Position)> targets = new();

	#endregion

	// Firing drains the gauge and draining it completely overheats the laser, see HeatGauge
	readonly HeatGauge heat = new() { RefillTime = 1.5f };

	// The host shows the damage numbers, the laser only throttles its impact FX
	const float HitFxInterval = 0.25f;
	TimeUntil nextHitFx;

	[Description( "Charge left, 1 is full. Local to the owner, read by its HUD." )]
	public float Charge => heat.Charge;
	public bool Overheated => heat.Overheated;

	PlayerState State => Player?.State;

	protected override void OnStart()
	{
		base.OnStart();

		Player ??= Components.Get<PlayerBehaviour>();

		// Every machine draws this player's beam
		PlayerLaserBeam.Create( this, Player.gunPoint );
	}

	/// <summary>
	/// Called every frame the fire button is down, so the trigger counts as released when a frame skips it.
	/// </summary>
	public void Fire()
	{
		triggerHeld = true;
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();

		if ( !IsProxy )
			UpdateBeam();
	}

	void UpdateBeam()
	{
		bool firing = heat.Update( triggerHeld && State.HasLaser && Player.CanShoot );
		triggerHeld = false;

		IsFiring = firing;

		if ( !firing )
			return;

		Vector3 start = Player.gunPoint.WorldPosition;
		Vector3 direction = Player.AimDirection;
		Trace( start, direction );
		SyncPoints();

		if ( nextShootFx <= 0f )
		{
			nextShootFx = ShootFxInterval;
			Player.playerPresentation.speedShoot = State.FireRate;
			Player.playerPresentation.Shoot( Player.gunPoint, playShootAnimation: false );
		}

		if ( nextTick <= 0f )
			Tick();
	}

	int Stacks( ModifierType modifier ) => State.ActiveModifiers.Count( m => m == modifier );

	// Follows the beam into `points` and lists the enemies it burns in `targets`.
	// Each Piercing stack lets it through one more enemy, each Bounce stack reflects it off one more wall.
	void Trace( Vector3 start, Vector3 direction )
	{
		points.Clear();
		targets.Clear();

		int pierces = Stacks( ModifierType.Percing );
		int bounces = Stacks( ModifierType.Bounce );
		float range = Range;

		while ( true )
		{
			var hits = Scene.Trace.Sphere( Radius, start, start + direction * range )
				.WithoutTags( IgnoredTags )
				.RunAll()
				.OrderBy( hit => hit.Distance );

			SceneTraceResult? stop = null;

			foreach ( SceneTraceResult hit in hits )
			{
				GameObject hitObj = hit.Collider?.GameObject;

				if ( hitObj == null )
					continue;

				if ( hit.HasTag( "enemy" ) )
				{
					// Met again after a bounce: it neither takes damage twice nor uses up a pierce
					if ( targets.Any( target => target.Enemy == hitObj ) )
						continue;

					targets.Add( (hitObj, hit.HitPosition) );

					if ( pierces > 0 )
					{
						pierces--;
						continue;
					}
				}

				stop = hit;
				break;
			}

			if ( stop is not SceneTraceResult wall )
			{
				points.Add( start + direction * range );
				return;
			}

			points.Add( wall.HitPosition );

			// Bounces stay flat like the bullets' do
			Vector3 reflected = Vector3.Reflect( direction, wall.Normal ).WithZ( 0f );
			range -= wall.Distance;

			if ( wall.HasTag( "enemy" ) || bounces <= 0 || range <= 0f || reflected.Length < 0.01f )
				return;

			bounces--;

			// Leave from just off the wall, so the next stretch doesn't start inside it
			start += direction * wall.Distance + wall.Normal;
			direction = reflected.Normal;
		}
	}

	void SyncPoints()
	{
		while ( BeamPoints.Count > points.Count )
			BeamPoints.RemoveAt( BeamPoints.Count - 1 );

		for ( int i = 0; i < points.Count; i++ )
		{
			if ( i < BeamPoints.Count )
				BeamPoints[i] = points[i];
			else
				BeamPoints.Add( points[i] );
		}
	}

	void Tick()
	{
		// Damage follows the time really spent since the last tick, so frame timing never eats into the DPS
		float damage = State.LaserDps * MathF.Min( sinceTick, 1f / TicksPerSecond );

		nextTick = 1f / TicksPerSecond;
		sinceTick = 0f;

		bool showFx = nextHitFx <= 0f;

		if ( showFx )
			nextHitFx = HitFxInterval;

		foreach ( var (enemy, position) in targets )
		{
			Player.gameManager.EnemyTakeDamage( enemy, damage, position, State );

			// The impact faces back along the aim, at the shooter's side of the hit
			if ( showFx )
				GameObject.GetPrefab( HitFxPrefab )?.Clone( position, Rotation.LookAt( -Player.AimDirection ) );
		}
	}
}
