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
	[Description( "End of every segment, including bends, impacts and the end of each ray." )]
	[Sync] public NetList<Vector3> BeamPoints { get; set; } = new();
	[Sync] public NetList<int> ImpactIndices { get; set; } = new();
	[Sync] public NetList<int> RayPointCounts { get; set; } = new();

	const float Range = 3000f;
	const float Radius = 12f;
	const float TicksPerSecond = 15f;
	const float ShootFxInterval = 0.25f;
	const string HitFxPrefab = "art/fx/prefab/gunhit.prefab";

	static readonly string[] IgnoredTags = { "player", "ground", "bullet" };

	bool triggerHeld;
	TimeUntil nextTick;
	TimeUntil nextShootFx;

	readonly LaserInfo laserInfo = new();

	#endregion

	// Firing drains the gauge and draining it completely overheats the laser, see HeatGauge
	readonly HeatGauge heat = new();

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
		var state = State;
		if ( state == null )
		{
			triggerHeld = false;
			IsFiring = false;
			return;
		}

		heat.DrainTime = state.LaserDuration;
		heat.RefillTime = state.LaserRefillTime;
		heat.RefillDelay = state.LaserRefillDelay;

		bool firing = heat.Update( triggerHeld && state.HasLaser && Player.CanShoot );
		triggerHeld = false;

		IsFiring = firing;

		if ( !firing )
			return;

		Vector3 start = Player.gunPoint.WorldPosition;

		laserInfo.Reset( state, Player.AimDirection, Player.gameManager?.GameState );

		foreach ( Vector3 direction in laserInfo.directions )
		{
			int firstPoint = laserInfo.points.Count;

			laserInfo.ResetRay( start, direction, Range );
			Trace();

			laserInfo.rayPointCounts.Add( laserInfo.points.Count - firstPoint );
		}

		SyncList( BeamPoints, laserInfo.points );
		SyncList( ImpactIndices, laserInfo.impactIndices );
		SyncList( RayPointCounts, laserInfo.rayPointCounts );

		if ( nextShootFx <= 0f )
		{
			nextShootFx = ShootFxInterval;
			Player.playerPresentation.Shoot( Player.gunPoint, playShootAnimation: false );
		}

		if ( nextTick <= 0f )
			Tick();
	}

	void Trace()
	{
		while ( laserInfo.range > 0f )
		{
			laserInfo.ExecuteAirModifiers();

			Vector3 end = laserInfo.startPosition + laserInfo.direction * laserInfo.segmentLength;
			bool newSegment = false;

			var hits = Scene.Trace.Sphere( Radius, laserInfo.startPosition, end )
				.WithoutTags( IgnoredTags )
				.RunAll()
				.OrderBy( hit => hit.Distance );

			foreach ( SceneTraceResult hit in hits )
			{
				GameObject hitObj = hit.Collider?.GameObject;

				if ( hitObj == null )
					continue;

				if ( hit.HasTag( "enemy" ) )
				{
					// A repeated hit after a bounce costs no pierce and deals no extra damage.
					if ( laserInfo.enemiesHit.Contains( hitObj ) )
						continue;

					laserInfo.enemiesHit.Add( hitObj );
					laserInfo.targets.Add( (hitObj, hit.HitPosition) );
				}

				LaserHitResult result = laserInfo.ExecuteEndModifiers( hit );

				if ( result == LaserHitResult.Continue )
					continue;

				laserInfo.impactIndices.Add( laserInfo.points.Count );
				laserInfo.points.Add( hit.HitPosition );

				if ( result == LaserHitResult.Stop )
					return;

				newSegment = true;
				break;
			}

			if ( newSegment )
				continue;

			laserInfo.points.Add( end );
			laserInfo.startPosition = end;
			laserInfo.range -= laserInfo.segmentLength;
		}
	}

	static void SyncList<T>( NetList<T> synced, List<T> values )
	{
		while ( synced.Count > values.Count )
			synced.RemoveAt( synced.Count - 1 );

		for ( int i = 0; i < values.Count; i++ )
		{
			if ( i < synced.Count )
				synced[i] = values[i];
			else
				synced.Add( values[i] );
		}
	}

	void Tick()
	{
		const float interval = 1f / TicksPerSecond;
		float remaining = nextTick;
		float damage = laserInfo.damage * interval;

		// Carry frame rounding forward without accumulating missed shots while idle.
		nextTick = interval + (remaining >= -Time.Delta ? remaining : 0f);

		bool showFx = nextHitFx <= 0f;

		if ( showFx )
			nextHitFx = HitFxInterval;

		foreach ( var (enemy, position) in laserInfo.targets )
		{
			Player.gameManager.EnemyTakeDamage( enemy, damage, position, laserInfo.shooter );

			// The impact faces back along the aim, at the shooter's side of the hit
			if ( showFx )
				GameObject.GetPrefab( HitFxPrefab )?.Clone( position, Rotation.LookAt( -Player.AimDirection ) );
		}
	}
}
