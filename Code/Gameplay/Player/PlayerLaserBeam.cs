using Sandbox;
using System;

/// <summary>
/// Draws a player's laser on every machine from the beam state the owner syncs on PlayerLaser.
/// The look lives in three prefabs under art/fx/ai (beam, impact, muzzle), cloned locally and never networked.
/// </summary>
public sealed class PlayerLaserBeam : Component
{
	const string BeamPrefab = "art/fx/ai/laser_beam.prefab";
	const string ImpactPrefab = "art/fx/ai/laser_impact.prefab";
	const string MuzzlePrefab = "art/fx/ai/laser_muzzle.prefab";

	public PlayerLaser Laser { get; set; }
	public GameObject GunPoint { get; set; }

	// One beam per straight stretch, more are spawned the first time the laser bounces further
	readonly List<(GameObject Go, BeamEffect[] Effects)> beams = new();
	GameObject impact;
	GameObject muzzle;

	(PointLight Light, float Intensity)[] lights = Array.Empty<(PointLight, float)>();

	// Grows in when the trigger is pressed and fades out on release instead of popping
	float strength;
	bool visible = true;

	public static PlayerLaserBeam Create( PlayerLaser source, GameObject gunPoint )
	{
		var go = new GameObject( source.GameObject, true, "Laser Beam" );
		go.NetworkMode = NetworkMode.Never;

		var laser = go.Components.Create<PlayerLaserBeam>();
		laser.Laser = source;
		laser.GunPoint = gunPoint;
		laser.Build();

		return laser;
	}

	void Build()
	{
		impact = Spawn( ImpactPrefab );
		muzzle = Spawn( MuzzlePrefab );

		// Remember each light's authored intensity so the fade scales it instead of overwriting it
		lights = new[] { impact, muzzle }
			.Where( go => go != null )
			.SelectMany( go => go.GetComponentsInChildren<PointLight>( true ) )
			.Select( light => (light, light.Intensity) )
			.ToArray();

		SetVisible( false );
	}

	GameObject Spawn( string prefab )
	{
		var go = GameObject.GetPrefab( prefab )?.Clone( new CloneConfig { Parent = GameObject, StartEnabled = true } );

		if ( go == null )
		{
			Log.Warning( $"[Laser] Missing VFX prefab {prefab}" );
			return null;
		}

		go.NetworkMode = NetworkMode.Never;
		return go;
	}

	protected override void OnUpdate()
	{
		if ( Laser == null || !Laser.IsValid() || GunPoint == null || !GunPoint.IsValid() )
			return;

		bool firing = Laser.IsFiring;
		strength = strength.Approach( firing ? 1f : 0f, Time.Delta * (firing ? 12f : 8f) );

		var points = Laser.BeamPoints;

		if ( strength <= 0.05f || points.Count == 0 )
		{
			SetVisible( false );
			return;
		}

		SetVisible( true );

		Vector3 start = GunPoint.WorldPosition;

		if ( muzzle != null )
			muzzle.WorldPosition = start;

		while ( beams.Count < points.Count )
		{
			var go = Spawn( BeamPrefab );

			if ( go == null )
				break;

			beams.Add( (go, go.GetComponentsInChildren<BeamEffect>( true ).ToArray()) );
		}

		for ( int i = 0; i < beams.Count; i++ )
		{
			var (go, effects) = beams[i];
			go.Enabled = i < points.Count;

			if ( !go.Enabled )
				continue;

			go.WorldPosition = start;

			foreach ( var effect in effects )
				effect.TargetPosition = points[i];

			// The last stretch leaves `start` on its origin, for the impact below
			if ( i < points.Count - 1 )
				start = points[i];
		}

		Vector3 end = points[points.Count - 1];

		// The impact faces back along the beam, so its sparks spray at the shooter's side of the hit
		if ( impact != null )
		{
			impact.WorldPosition = end;
			impact.WorldRotation = Rotation.LookAt( start - end );
		}

		float flicker = 0.85f + 0.15f * MathF.Sin( Time.Now * 60f ) + Game.Random.Float( -0.08f, 0.08f );

		foreach ( var (light, intensity) in lights )
			light.Intensity = intensity * strength * flicker;
	}

	void SetVisible( bool show )
	{
		if ( visible == show )
			return;

		visible = show;

		// Showing only turns on the stretches in use, which OnUpdate does
		if ( !show )
		{
			foreach ( var (go, _) in beams )
				go.Enabled = false;
		}

		if ( impact != null ) impact.Enabled = show;
		if ( muzzle != null ) muzzle.Enabled = show;
	}
}
