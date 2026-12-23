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

	readonly LaserInfo laserInfo = new();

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

		laserInfo.Reset( State, Player.gunPoint.WorldPosition, Player.AimDirection, Range );

		foreach ( GunOutPut output in laserInfo.outputs )
			output.LaserOutPut( laserInfo );

		Trace();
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

	void Trace()
	{
		while ( laserInfo.range > 0f )
		{
			foreach ( OnAirModifier modifier in laserInfo.onAirModifiers )
				laserInfo.direction = modifier.LaserBehaviour( laserInfo.direction, laserInfo );

			Vector3 end = laserInfo.startPosition + laserInfo.direction * laserInfo.range;
			bool bounced = false;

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
					if ( AlreadyTargeted( hitObj ) )
						continue;

					laserInfo.targets.Add( (hitObj, hit.HitPosition) );
				}

				LaserHitResult result = laserInfo.ExecuteEndModifiers( hit );

				if ( result == LaserHitResult.Continue )
					continue;

				laserInfo.points.Add( hit.HitPosition );

				if ( result == LaserHitResult.Stop )
					return;

				bounced = true;
				break;
			}

			if ( !bounced )
			{
				laserInfo.points.Add( end );
				return;
			}
		}
	}

	bool AlreadyTargeted( GameObject enemy )
	{
		foreach ( var target in laserInfo.targets )
		{
			if ( target.Enemy == enemy )
				return true;
		}

		return false;
	}

	void SyncPoints()
	{
		while ( BeamPoints.Count > laserInfo.points.Count )
			BeamPoints.RemoveAt( BeamPoints.Count - 1 );

		for ( int i = 0; i < laserInfo.points.Count; i++ )
		{
			if ( i < BeamPoints.Count )
				BeamPoints[i] = laserInfo.points[i];
			else
				BeamPoints.Add( laserInfo.points[i] );
		}
	}

	void Tick()
	{
		// Damage follows the time really spent since the last tick, so frame timing never eats into the DPS
		float damage = laserInfo.damage * MathF.Min( sinceTick, 1f / TicksPerSecond );

		nextTick = 1f / TicksPerSecond;
		sinceTick = 0f;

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
