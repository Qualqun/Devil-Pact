using Sandbox;

public sealed class LaserInfo
{
	public Vector3 startPosition;
	public Vector3 direction;
	public float range;
	public float segmentLength;
	public float damage;
	public PlayerState shooter;
	public GameState gameState;

	public readonly List<GunOutPut> outputs = new();
	public readonly List<OnAirModifier> onAirModifiers = new();
	public readonly List<EndModifier> endModifiers = new();

	public readonly List<Vector3> directions = new();
	public readonly List<Vector3> points = new();
	public readonly List<int> impactIndices = new();
	public readonly List<int> rayPointCounts = new();
	public readonly List<GameObject> enemiesHit = new();
	public readonly List<(GameObject Enemy, Vector3 Position)> targets = new();

	readonly ShotgunOutPut shotgun = new() { level = 0 };
	readonly HomingShot homing = new() { level = 0 };
	readonly Percing percing = new() { level = 0 };
	readonly Bounce bounce = new() { level = 0 };

	public void Reset( PlayerState state, Vector3 aim, GameState game )
	{
		shooter = state;
		gameState = game;
		direction = aim;
		damage = state.LaserDps;

		directions.Clear();
		directions.Add( aim );
		points.Clear();
		impactIndices.Clear();
		rayPointCounts.Clear();
		targets.Clear();

		UpdateModifiers();

		foreach ( GunOutPut output in outputs )
			output.LaserOutPut( this );
	}

	public void ResetRay( Vector3 start, Vector3 aim, float maxRange )
	{
		startPosition = start;
		direction = aim;
		range = maxRange;

		enemiesHit.Clear();
		ResetAirModifiers();

		foreach ( EndModifier modifier in endModifiers )
			modifier.Reset();
	}

	void UpdateModifiers()
	{
		int shotgunLevel = 0;
		int homingLevel = 0;
		int pierces = 0;
		int bounces = 0;

		for ( int i = 0; i < shooter.ActiveModifiers.Count; i++ )
		{
			switch ( shooter.ActiveModifiers[i] )
			{
				case ModifierType.Shotgun:
					shotgunLevel++;
					break;
				case ModifierType.HomingShot:
					homingLevel++;
					break;
				case ModifierType.Percing:
					pierces++;
					break;
				case ModifierType.Bounce:
					bounces++;
					break;
			}
		}

		if ( shotgunLevel == shotgun.level && homingLevel == homing.level &&
			pierces == percing.level && bounces == bounce.level )
			return;

		shotgun.level = shotgunLevel;
		homing.level = homingLevel;
		percing.level = pierces;
		bounce.level = bounces;

		outputs.Clear();
		onAirModifiers.Clear();
		endModifiers.Clear();

		if ( shotgunLevel > 0 )
			outputs.Add( shotgun );

		if ( homingLevel > 0 )
			onAirModifiers.Add( homing );

		if ( pierces > 0 )
			endModifiers.Add( percing );

		if ( bounces > 0 )
			endModifiers.Add( bounce );
	}

	void ResetAirModifiers()
	{
		foreach ( OnAirModifier modifier in onAirModifiers )
			modifier.Reset();
	}

	public void ExecuteAirModifiers()
	{
		segmentLength = range;

		// All steering modifiers must use the same distance, including the final short segment.
		foreach ( OnAirModifier modifier in onAirModifiers )
		{
			float length = modifier.GetSegmentLength( this );

			if ( length > 0f && length < segmentLength )
				segmentLength = length;
		}

		foreach ( OnAirModifier modifier in onAirModifiers )
			direction = modifier.LaserBehaviour( direction, this );
	}

	public LaserHitResult ExecuteEndModifiers( SceneTraceResult hit )
	{
		LaserHitResult result = LaserHitResult.Stop;

		foreach ( EndModifier modifier in endModifiers )
		{
			LaserHitResult current = modifier.LaserBehaviour( hit, this );

			if ( current > result )
				result = current;
		}

		// Reacquire along the reflected direction without restoring pierces or bounces.
		if ( result == LaserHitResult.Bounce )
			ResetAirModifiers();

		return result;
	}
}
