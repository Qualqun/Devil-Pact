using Sandbox;
using System;

public sealed class DroneInteraction : Component
{

	[Property] public float distance { get; set; } = 100f;
	[Property] float radius { get; set; } = 15f;
	[Property] float height { get; set; } = 30f;
	[Property] float speedFactor { get; set; } = 0.8f;
	[Property] int consecutiveFreePositions { get; set; } = 4;

	[Property, Range( 1f, 2f )] float spacingMultiplier { get; set; } = 1f;
	[Property, Group( "Debug" )] bool showGizmo = false;

	PlayerBehaviour playerBehaviour;
	Vector3 ringCenter;
	bool[] hitObstacle;

	float AngleStep => MathX.RadianToDegree( MathF.Atan( radius / distance ) ) * spacingMultiplier;
	int PositionCount => (int)(360f / AngleStep);

	protected override void OnStart()
	{
		playerBehaviour = GetComponentInParent<PlayerBehaviour>();
		ringCenter = WorldPosition;
	}

	protected override void OnUpdate()
	{
		Vector3 playerPosition = playerBehaviour.WorldPosition;
		Vector3 toPlayer = (playerPosition - ringCenter).WithZ( 0 );
		float speed = MathF.Max( playerBehaviour.State.MoveSpeed, playerBehaviour.State.Velocity.Length ) * speedFactor;
		float step = MathF.Min( speed * Time.Delta, toPlayer.Length );

		ringCenter = ringCenter.WithZ( playerPosition.z ) + toPlayer.Normal * step;
		WorldPosition = ringCenter;
	}

	public Vector3 GetWorldPosition( int index )
	{
		return WorldPosition + Rotation.FromYaw( AngleStep * index ) * Vector3.Forward * distance;
	}

	protected override void OnFixedUpdate()
	{
		int count = PositionCount;

		if ( hitObstacle?.Length != count )
			hitObstacle = new bool[count];

		for ( int i = 0; i < count; i++ )
		{
			Vector3 center = GetWorldPosition( i ) + Vector3.Up * height;

			hitObstacle[i] = Scene.Trace.Sphere( radius, center, center ).WithoutTags( "player", "enemy" ).Run().Hit;
		}
	}

	protected override void DrawGizmos()
	{
		if ( !showGizmo )
			return;

		Gizmo.Transform = global::Transform.Zero;

		for ( int i = 0; i < PositionCount; i++ )
		{
			Vector3 center = GetWorldPosition( i ) + Vector3.Up * height;

			if ( hitObstacle?.Length == PositionCount )
				Gizmo.Draw.Color = hitObstacle[i] ? Color.Red : Color.Green;
			else
				Gizmo.Draw.Color = i < consecutiveFreePositions ? Color.Green : Color.White;

			Gizmo.Draw.LineSphere( center, radius );
		}
	}

	int NormalizeIndex( int index )
	{
		int count = hitObstacle.Length;

		return ((index % count) + count) % count;
	}

	public bool IsPositionBlocked( int index )
	{
		return hitObstacle[NormalizeIndex( index )];
	}

	public bool TryGetClosestPosition( Vector3 dronePosition, out int index )
	{
		float closestDistance = float.MaxValue;

		if ( hitObstacle == null )
			OnFixedUpdate();

		index = -1;

		for ( int i = 0; i < hitObstacle.Length; i++ )
		{
			float candidateDistance = dronePosition.Distance( GetWorldPosition( i ) );

			if ( !hitObstacle[i] && candidateDistance < closestDistance )
			{
				closestDistance = candidateDistance;
				index = i;
			}
		}

		return index >= 0;
	}

	public bool NextPositionAvailable( int index, int direction, out int nextDirection, out int nextIndex )
	{
		nextDirection = direction;
		nextIndex = NormalizeIndex( index + direction );

		if ( !hitObstacle[nextIndex] )
			return true;

		nextDirection = -direction;
		nextIndex = NormalizeIndex( index + nextDirection );

		return !hitObstacle[nextIndex];
	}

	public bool GetNewPosition( int index, int direction, out int nextIndex )
	{
		int candidate = NormalizeIndex( index + hitObstacle.Length / 2 );
		int freeCount = 0;
		int required = Math.Max( 1, consecutiveFreePositions );

		nextIndex = -1;

		if ( required > hitObstacle.Length )
			return false;

		for ( int i = 0; i < hitObstacle.Length + required - 1; i++ )
		{
			freeCount = hitObstacle[candidate] ? 0 : freeCount + 1;

			if ( freeCount == required )
			{
				nextIndex = NormalizeIndex( candidate - (required - 1) * direction );
				return true;
			}

			candidate = NormalizeIndex( candidate + direction );
		}

		return false;
	}
}
