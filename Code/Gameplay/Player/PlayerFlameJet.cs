using Sandbox;
using System;

/// <summary>
/// Draws a player's flamethrower on every machine from the state the owner syncs on PlayerFlamethrower.
/// The look lives in art/fx/ai/flame_jet.prefab, cloned locally and never networked.
/// </summary>
public sealed class PlayerFlameJet : Component
{
	const string JetPrefab = "art/fx/ai/flame_jet.prefab";

	// The prefab is authored for this reach and cone, the jet is stretched from there to the player's stats
	const float AuthoredRange = 300f;
	const float AuthoredHalfAngle = 22f;

	public PlayerFlamethrower Source { get; set; }
	public GameObject GunPoint { get; set; }

	GameObject jet;
	ParticleEmitter[] emitters = Array.Empty<ParticleEmitter>();
	(PointLight Light, float Intensity)[] lights = Array.Empty<(PointLight, float)>();
	(ParticleEffect Effect, float Min, float Max)[] speeds = Array.Empty<(ParticleEffect, float, float)>();
	(ParticleConeEmitter Cone, float Min, float Max)[] cones = Array.Empty<(ParticleConeEmitter, float, float)>();
	(GameObject Child, Vector3 Position)[] offsets = Array.Empty<(GameObject, Vector3)>();
	float shapedRange, shapedHalfAngle;

	// Lights grow in when the trigger is pressed and fade out on release instead of popping
	float strength;

	public static PlayerFlameJet Create( PlayerFlamethrower source, GameObject gunPoint )
	{
		var go = new GameObject( source.GameObject, true, "Flame Jet" );
		go.NetworkMode = NetworkMode.Never;

		var flames = go.Components.Create<PlayerFlameJet>();
		flames.Source = source;
		flames.GunPoint = gunPoint;
		flames.Build();

		return flames;
	}

	void Build()
	{
		jet = GameObject.GetPrefab( JetPrefab )?.Clone( new CloneConfig { Parent = GameObject, StartEnabled = true } );

		if ( jet == null )
		{
			Log.Warning( $"[Flamethrower] Missing VFX prefab {JetPrefab}" );
			return;
		}

		jet.NetworkMode = NetworkMode.Never;

		emitters = jet.GetComponentsInChildren<ParticleEmitter>( true ).ToArray();

		// Remember each light's authored intensity so the fade scales it instead of overwriting it
		lights = jet.GetComponentsInChildren<PointLight>( true )
			.Select( light => (light, light.Intensity) )
			.ToArray();

		// Authored values, so the stats scale them instead of compounding
		speeds = jet.GetComponentsInChildren<ParticleEffect>( true )
			.Select( effect => (effect, effect.StartVelocity.ConstantA, effect.StartVelocity.ConstantB) )
			.ToArray();

		cones = jet.GetComponentsInChildren<ParticleConeEmitter>( true )
			.Select( cone => (cone, cone.ConeAngle.ConstantA, cone.ConeAngle.ConstantB) )
			.ToArray();

		offsets = jet.Children
			.Select( child => (child, child.LocalPosition) )
			.ToArray();

		SetEmitting( false );
	}

	/// <summary>
	/// Flames go further with a faster start (the damping keeps distance proportional to it), and open with the cone.
	/// </summary>
	void Shape( float range, float halfAngle )
	{
		if ( range == shapedRange && halfAngle == shapedHalfAngle )
			return;

		shapedRange = range;
		shapedHalfAngle = halfAngle;

		float reach = range / AuthoredRange;
		float spread = halfAngle / AuthoredHalfAngle;

		foreach ( var (effect, min, max) in speeds )
		{
			var velocity = effect.StartVelocity;
			velocity.ConstantA = min * reach;
			velocity.ConstantB = max * reach;
			effect.StartVelocity = velocity;
		}

		foreach ( var (cone, min, max) in cones )
		{
			var angle = cone.ConeAngle;
			angle.ConstantA = min * spread;
			angle.ConstantB = max * spread;
			cone.ConeAngle = angle;
		}

		// The smoke and the far light sit along the jet
		foreach ( var (child, position) in offsets )
			child.LocalPosition = position * reach;
	}

	protected override void OnUpdate()
	{
		if ( jet == null || Source == null || !Source.IsValid() || GunPoint == null || !GunPoint.IsValid() )
			return;

		bool firing = Source.IsFiring;
		strength = strength.Approach( firing ? 1f : 0f, Time.Delta * (firing ? 12f : 5f) );

		jet.WorldPosition = GunPoint.WorldPosition;
		jet.WorldRotation = Rotation.LookAt( Source.Player.AimDirection );

		var state = Source.Player.State;

		if ( state != null )
			Shape( state.FlameRange, state.FlameHalfAngle );

		// Only the emitters stop, so the flames already in the air finish their life
		SetEmitting( firing );

		float flicker = 0.8f + 0.2f * MathF.Sin( Time.Now * 40f ) + Game.Random.Float( -0.1f, 0.1f );

		foreach ( var (light, intensity) in lights )
			light.Intensity = intensity * strength * flicker;
	}

	void SetEmitting( bool emit )
	{
		foreach ( var emitter in emitters )
			emitter.Enabled = emit;
	}
}
