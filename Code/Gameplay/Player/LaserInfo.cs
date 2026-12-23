using Sandbox;

public sealed class LaserInfo
{
	public Vector3 startPosition;
	public Vector3 direction;
	public float range;
	public float damage;
	public PlayerState shooter;

	public readonly List<GunOutPut> outputs = new();
	public readonly List<OnAirModifier> onAirModifiers = new();
	public readonly List<EndModifier> endModifiers = new();

	public readonly List<Vector3> points = new();
	public readonly List<(GameObject Enemy, Vector3 Position)> targets = new();

	readonly Percing percing = new() { level = 0 };
	readonly Bounce bounce = new() { level = 0 };

	public void Reset( PlayerState state, Vector3 start, Vector3 aim, float maxRange )
	{
		shooter = state;
		startPosition = start;
		direction = aim;
		range = maxRange;
		damage = state.LaserDps;

		points.Clear();
		targets.Clear();

		UpdateModifiers();

		foreach ( EndModifier modifier in endModifiers )
			modifier.Reset();
	}

	void UpdateModifiers()
	{
		int pierces = 0;
		int bounces = 0;

		for ( int i = 0; i < shooter.ActiveModifiers.Count; i++ )
		{
			switch ( shooter.ActiveModifiers[i] )
			{
				case ModifierType.Percing:
					pierces++;
					break;
				case ModifierType.Bounce:
					bounces++;
					break;
			}
		}

		if ( pierces == percing.level && bounces == bounce.level )
			return;

		percing.level = pierces;
		bounce.level = bounces;
		endModifiers.Clear();

		if ( pierces > 0 )
			endModifiers.Add( percing );

		if ( bounces > 0 )
			endModifiers.Add( bounce );
	}

	public LaserHitResult ExecuteEndModifiers( SceneTraceResult hit )
	{
		foreach ( EndModifier modifier in endModifiers )
		{
			LaserHitResult result = modifier.LaserBehaviour( hit, this );

			if ( result != LaserHitResult.Stop )
				return result;
		}

		return LaserHitResult.Stop;
	}
}
