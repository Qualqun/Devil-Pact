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

	readonly List<Vector3> path = new();
	readonly List<Vector3> center = new();
	readonly List<Vector3> filament = new();

	readonly List<(GameObject Go, LineRenderer[] Layers)> beams = new();
	readonly List<(GameObject Go, PointLight Light, float Intensity)> impacts = new();
	GameObject muzzle;

	PointLight muzzleLight;
	float muzzleIntensity;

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
		muzzle = Spawn( MuzzlePrefab );

		muzzleLight = muzzle?.GetComponent<PointLight>( true );
		muzzleIntensity = muzzleLight?.Intensity ?? 0f;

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
		var counts = Laser.RayPointCounts;
		int total = 0;

		for ( int i = 0; i < counts.Count; i++ )
			total += counts[i];

		// The network lists can arrive in separate updates.
		if ( strength <= 0.05f || points.Count == 0 || total != points.Count )
		{
			SetVisible( false );
			return;
		}

		SetVisible( true );

		Vector3 start = GunPoint.WorldPosition;

		if ( muzzle != null )
			muzzle.WorldPosition = start;

		while ( impacts.Count < Laser.ImpactIndices.Count )
		{
			var impact = Spawn( ImpactPrefab );
			if ( impact == null )
				break;

			var light = impact.GetComponent<PointLight>( true );

			impacts.Add( (impact, light, light?.Intensity ?? 0f) );
		}

		float flicker = 0.85f + 0.15f * MathF.Sin( Time.Now * 60f ) + Game.Random.Float( -0.08f, 0.08f );

		int ray = 0;
		int rayEnd = 0;
		int impactIndex = 0;
		int beamIndex = 0;

		for ( int i = 0; i < points.Count; i++ )
		{
			if ( i == rayEnd )
			{
				start = GunPoint.WorldPosition;
				rayEnd += counts[ray++];
				path.Clear();
				path.Add( start );
			}

			Vector3 end = points[i];
			bool hit = impactIndex < Laser.ImpactIndices.Count && Laser.ImpactIndices[impactIndex] == i;

			if ( (end - start).LengthSquared > 0.0001f )
				path.Add( end );

			if ( hit || i + 1 == rayEnd )
			{
				if ( path.Count > 1 )
					DrawBeam( beamIndex++, ray * 2.4f );

				path.Clear();
				path.Add( end );
			}

			if ( hit && impactIndex < impacts.Count )
			{
				var (impact, light, intensity) = impacts[impactIndex++];
				bool bounce = i + 1 < rayEnd;

				// The two directions away from a reflection point bisect along the wall normal.
				Vector3 back = (start - end).Normal;
				Vector3 direction = bounce ? back + (points[i + 1] - end).Normal : back;

				impact.Enabled = true;
				impact.WorldPosition = end;
				impact.WorldRotation = Rotation.LookAt( direction.LengthSquared > 0.0001f ? direction : back );

				if ( light != null )
					light.Intensity = intensity * strength * flicker * (bounce ? 0.45f : 1f);
			}

			start = end;
		}

		for ( int i = beamIndex; i < beams.Count; i++ )
			beams[i].Go.Enabled = false;

		for ( int i = impactIndex; i < impacts.Count; i++ )
			impacts[i].Go.Enabled = false;

		if ( muzzleLight != null )
			muzzleLight.Intensity = muzzleIntensity * strength * flicker;
	}

	// Each reflection starts a new strip so the spline never rounds a wall hit.
	void DrawBeam( int index, float phase )
	{
		if ( index > beams.Count )
			return;

		if ( index == beams.Count )
		{
			var go = Spawn( BeamPrefab );

			if ( go == null )
				return;

			var lines = go.GetComponentsInChildren<LineRenderer>( true ).ToArray();
			beams.Add( (go, lines) );
		}

		var (beam, layers) = beams[index];

		beam.Enabled = true;
		beam.WorldTransform = new Transform( Vector3.Zero, Rotation.Identity, 1f );

		float totalLength = 0f;

		for ( int i = 1; i < path.Count; i++ )
			totalLength += path[i - 1].Distance( path[i] );

		center.Clear();
		filament.Clear();
		center.Add( path[0] );
		filament.Add( path[0] );

		float distance = 0f;

		for ( int i = 1; i < path.Count; i++ )
		{
			Vector3 a = path[i - 1];
			Vector3 b = path[i];
			Vector3 direction = (b - a).Normal;
			Vector3 from = i > 1 ? ((a - path[i - 2]).Normal + direction).Normal : direction;
			Vector3 to = i + 1 < path.Count ? (direction + (path[i + 1] - b).Normal).Normal : direction;
			float length = a.Distance( b );
			bool curved = from.Dot( direction ) < 0.99999f || to.Dot( direction ) < 0.99999f;
			int steps = curved ? 8 : 1;
			int arcSteps = Math.Max( 1, (int)MathF.Ceiling( length / 6f ) );

			// Cubic Bézier handles scale with the chord, including short segments near impacts.
			Vector3 c1 = a + from * (length / 3f);
			Vector3 c2 = b - to * (length / 3f);

			Vector3 Sample( float t )
			{
				float u = 1f - t;

				return a * (u * u * u) + c1 * (3f * u * u * t) + c2 * (3f * u * t * t) + b * (t * t * t);
			}

			for ( int j = 1; j <= steps; j++ )
				center.Add( Sample( (float)j / steps ) );

			// Follow the local normal, but keep the wave phase continuous across bends.
			for ( int j = 1; j <= arcSteps; j++ )
			{
				float t = (float)j / arcSteps;
				float u = 1f - t;
				Vector3 tangent = (c1 - a) * (u * u) + (c2 - c1) * (2f * u * t) + (b - c2) * (t * t);
				Vector3 side = Vector3.Up.Cross( tangent ).Normal;
				float s = distance + length * t;
				float fade = Math.Clamp( MathF.Min( s, totalLength - s ) / 20f, 0f, 1f );

				filament.Add( Sample( t ) + side * (fade * ArcOffset( s, phase )) );
			}

			distance += length;
		}

		foreach ( var line in layers )
		{
			line.VectorPoints.Clear();
			line.VectorPoints.AddRange( line.GameObject.Name == "Arcs" ? filament : center );
		}
	}

	static float ArcOffset( float distance, float phase )
	{
		float time = Time.Now;
		float wave = distance * 0.025f - time * 10f + phase;
		float pulse = MathF.Sin( wave + 0.55f * MathF.Sin( wave * 0.7f + time * 3f ) );
		float ripple = MathF.Sin( distance * 0.27f - time * 34f + phase );

		return pulse * pulse * pulse * (8f + 2f * ripple);
	}

	void SetVisible( bool show )
	{
		if ( visible == show )
			return;

		visible = show;

		// Showing only turns on the stretches in use, which OnUpdate does
		if ( !show )
		{
			foreach ( var beam in beams )
				beam.Go.Enabled = false;

			foreach ( var impact in impacts )
				impact.Go.Enabled = false;
		}

		if ( muzzle != null ) muzzle.Enabled = show;
	}
}
