using Sandbox;
using System;

/// <summary>
/// The Flamethrower power: a short cone of fire sprayed while the button is held, with a fuel gauge.
/// Everything in the cone takes damage and catches fire, then keeps burning for a few seconds.
/// Lives on the player prefab next to PlayerBehaviour, which forwards Fire() here.
/// </summary>
public sealed class PlayerFlamethrower : Component, IHeatWeapon
{
	[Property, Group( "Refs" )] public PlayerBehaviour Player { get; set; }

	// Written by the owner, read by every machine to draw the flames
	[Sync] public bool IsFiring { get; set; }

	// Reach and cone width are player stats (PlayerState.FlameRange / FlameHalfAngle), raised by cards
	// Enemies hugging the player are in the flames whatever the angle
	const float CloseRange = 60f;
	const float TicksPerSecond = 8f;

	// A burning enemy keeps taking this share of the direct damage per second once out of the flames
	const float BurnDpsFactor = 0.4f;
	const float BurnDuration = 3f;

	static readonly string[] WallIgnoredTags = { "player", "ground", "bullet", "enemy" };

	readonly HeatGauge heat = new() { DrainTime = 4f, RefillTime = 2.5f };

	bool triggerHeld;
	TimeUntil nextTick;
	TimeSince sinceTick;

	public float Charge => heat.Charge;
	public bool Overheated => heat.Overheated;

	PlayerState State => Player?.State;

	protected override void OnStart()
	{
		base.OnStart();

		Player ??= Components.Get<PlayerBehaviour>();

		// Every machine draws this player's flames
		PlayerFlameJet.Create( this, Player.gunPoint );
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
			UpdateFlames();
	}

	void UpdateFlames()
	{
		bool firing = heat.Update( triggerHeld && State.HasFlamethrower && Player.CanShoot );
		triggerHeld = false;

		IsFiring = firing;

		if ( !firing )
			return;

		if ( nextTick <= 0f )
			Tick();
	}

	void Tick()
	{
		// Damage follows the time really spent since the last tick, so frame timing never eats into the DPS
		float damage = State.FlamethrowerDps * MathF.Min( sinceTick, 1f / TicksPerSecond );
		float burnDps = State.FlamethrowerDps * BurnDpsFactor;

		nextTick = 1f / TicksPerSecond;
		sinceTick = 0f;

		Vector3 origin = Player.gunPoint.WorldPosition;
		Vector3 direction = Player.AimDirection;
		float range = State.FlameRange;
		float halfAngle = State.FlameHalfAngle;

		foreach ( GameObject enemy in Scene.FindInPhysics( new Sphere( origin, range ) ).Distinct().ToList() )
		{
			if ( !enemy.Tags.Has( "enemy" ) )
				continue;

			Vector3 toEnemy = (enemy.WorldPosition - origin).WithZ( 0f );

			if ( toEnemy.Length > CloseRange && Vector3.GetAngle( direction, toEnemy ) > halfAngle )
				continue;

			// Flames don't go through walls
			if ( Scene.Trace.Ray( origin, origin + toEnemy ).WithoutTags( WallIgnoredTags ).Run().Hit )
				continue;

			Player.gameManager.EnemyTakeBurn( enemy, damage, enemy.WorldPosition + Vector3.Up * 40f, State, burnDps, BurnDuration );
		}
	}
}
