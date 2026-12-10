using Sandbox;
using System;

/// <summary>
/// The look of a burning enemy, local to each machine: flames on its body while it burns,
/// a model that chars to black the longer it burns, and a puff of ash if it dies on fire.
/// </summary>
public sealed class EnemyBurnVisual : Component
{
	const string FlamesPrefab = "art/fx/ai/enemy_burn.prefab";
	const string AshPrefab = "art/fx/ai/enemy_ash.prefab";

	// Seconds on fire for the model to go fully black. It stays charred once the fire is out.
	const float CharTime = 2f;
	static readonly Color Charred = new Color( 0.05f, 0.04f, 0.04f );

	ModelRenderer model;
	Color baseTint;
	float charred;
	TimeUntil burnEnd;

	public bool Burning => burnEnd > 0f;

	GameObject flames;
	ParticleEmitter[] emitters = Array.Empty<ParticleEmitter>();
	(PointLight Light, float Intensity)[] lights = Array.Empty<(PointLight, float)>();
	float strength;

	public static void Ignite( GameObject enemy, ModelRenderer model, float duration )
	{
		var visual = enemy.Components.Get<EnemyBurnVisual>();

		if ( visual == null )
		{
			visual = enemy.Components.Create<EnemyBurnVisual>();
			visual.Flags |= ComponentFlags.NotNetworked;
			// Not every presentation has its model wired, any renderer of the enemy will do
			visual.model = model.IsValid() ? model : enemy.Components.Get<ModelRenderer>( FindMode.EverythingInSelfAndDescendants );
			visual.baseTint = visual.model.IsValid() ? visual.model.Tint : Color.White;
			visual.Build();
		}

		visual.burnEnd = duration;
	}

	void Build()
	{
		flames = GameObject.GetPrefab( FlamesPrefab )?.Clone( new CloneConfig { Parent = GameObject, StartEnabled = true } );

		if ( flames == null )
		{
			Log.Warning( $"[Burn] Missing VFX prefab {FlamesPrefab}" );
			return;
		}

		flames.NetworkMode = NetworkMode.Never;
		emitters = flames.GetComponentsInChildren<ParticleEmitter>( true ).ToArray();
		lights = flames.GetComponentsInChildren<PointLight>( true )
			.Select( light => (light, light.Intensity) )
			.ToArray();
	}

	protected override void OnUpdate()
	{
		bool burning = Burning;

		if ( burning )
			charred = MathF.Min( 1f, charred + Time.Delta / CharTime );

		if ( model.IsValid() )
			model.Tint = Color.Lerp( baseTint, Charred, charred );

		if ( flames == null )
			return;

		// Flames sit on the body and grow with it, so a boss burns bigger than a grunt
		if ( model.IsValid() )
		{
			BBox bounds = model.Bounds;
			flames.WorldPosition = bounds.Center;
			flames.WorldScale = Math.Clamp( bounds.Size.z / 70f, 1f, 4f );
		}

		foreach ( var emitter in emitters )
			emitter.Enabled = burning;

		strength = strength.Approach( burning ? 1f : 0f, Time.Delta * 6f );
		float flicker = 0.8f + 0.2f * MathF.Sin( Time.Now * 35f ) + Game.Random.Float( -0.1f, 0.1f );

		foreach ( var (light, intensity) in lights )
			light.Intensity = intensity * strength * flicker;
	}

	protected override void OnDestroy()
	{
		// Only an enemy that dies on fire crumbles to ash, not one cleaned up with the scene
		if ( !Burning || !Game.IsPlaying || !Scene.IsValid() )
			return;

		Vector3 position = model.IsValid() ? model.Bounds.Center : WorldPosition;
		GameObject ash = GameObject.GetPrefab( AshPrefab )?.Clone( position );

		if ( ash != null )
			ash.NetworkMode = NetworkMode.Never;
	}
}
