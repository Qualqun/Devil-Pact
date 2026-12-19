using Sandbox;
using System;
using System.Threading;
using System.Threading.Tasks;

public class PistolEnemy : BaseEnemyBehaviour
{
	[Property, Group( "Stats" ), Order( 20 )] public float range { get; set; } = 300f;
	[Property, Group( "Stats" )] public float wanderRadius { get; set; } = 500f;
	[Property, Group( "Stats" )] public float bulletSpeed { get; set; } = 500f;
	[Property, Group( "Stats" )] public float bulletDamage { get; set; } = 6f;
	[Property, Group( "Stats" )] public float burstFrequency { get; set; } = 1.2f;
	[Property, Group( "Stats" )] public float burstDuration { get; set; } = 3f;
	[Property, Group( "Stats" )] public int nbBulletBurst { get; set; } = 3;

	[Property, Group( "Aim" )] float maxSpineAngle { get; set; } = 45f;
	[Property, Group( "Aim" )] float bodyRotationSpeed { get; set; } = 180f;

	[Property, Group( "Refs" )] GameObject gunPointLeft { get; set; }
	[Property, Group( "Refs" )] GameObject gunPointRight { get; set; }

	[Property, Group( "Shoot" )] EnemyProjectile projectileType { get; set; }

	PistolEnemyPresentation presentation;
	GameObject activeGunPoint;
	Task attackTask;
	CancellationTokenSource burstCancellation;
	[Sync] TimeSince timeSinceBurst { get; set; }
	TimeUntil nextWander;
	float bulletSize;
	bool shootLeft = true;

	public override void InitEnemy( int roundNb )
	{
		base.InitEnemy( roundNb );

		presentation = (PistolEnemyPresentation)enemyPresentation;
		bulletSize = gameManager.PoolManager.enemyProjectile[(int)projectileType].item.GetComponent<EnemyBullet>().size;
		timeSinceBurst = burstFrequency;
	}

	protected override void OnDisabled()
	{
		base.OnDisabled();

		burstCancellation?.Cancel();
		burstCancellation?.Dispose();
		burstCancellation = null;
	}

	protected override void OnUpdate()
	{
		if ( IsProxy || !presentation.IsValid() )
			return;

		if ( attackTask is { IsCompleted: false } )
		{
			if ( TargetIsAlive() && activeGunPoint.IsValid() )
				UpdateAim();

			return;
		}

		if ( attackTask?.IsFaulted == true )
		{
			Log.Error( attackTask.Exception );
			attackTask = null;
		}

		base.OnUpdate();

		if ( noTarget )
			Wander();
		else
		{
			burstCancellation = new CancellationTokenSource();
			attackTask = BurstShoot( burstCancellation.Token );
		}
	}

	void Wander()
	{
		if ( agent.IsNavigating || !nextWander )
			return;

		Vector3? destination = Scene.NavMesh.GetRandomPoint( WorldPosition, wanderRadius );

		nextWander = 0.25f;

		if ( destination.HasValue )
			agent.MoveTo( destination.Value );
	}

	protected override void CheckTarget()
	{
		target = null;
		targetDist = range;
		noTarget = true;

		if ( timeSinceBurst < burstFrequency || nbBulletBurst <= 0 )
			return;

		Vector3 origin = WorldPosition + Vector3.Up * 40f;

		foreach ( var player in gameManager.GameState.Players )
		{
			if ( !player.IsValid() || player.isDead )
				continue;

			float distance = WorldPosition.Distance( player.WorldPosition );

			if ( distance > targetDist || !CanShoot( player, origin ) )
				continue;

			target = player;
			targetDist = distance;
		}

		noTarget = target is null;
	}

	bool CanShoot( PlayerBehaviour player, Vector3 origin )
	{
		Vector3 center = player.WorldPosition + Vector3.Up * 32f;
		SceneTraceResult hit = Scene.Trace.Sphere( bulletSize, origin, center )
			.WithoutTags( "enemy", "bullet" ).Run();

		return !hit.StartedSolid && hit.Hit && hit.Collider.IsValid() && hit.Collider.GetComponent<PlayerBehaviour>() == player;
	}

	bool TargetIsAlive()
	{
		return target.IsValid() && !target.isDead;
	}

	void UpdateAim()
	{
		Vector3 offset = (target.WorldPosition - activeGunPoint.WorldPosition).WithZ( 0 );
		Vector3 velocity = target.State.Velocity.WithZ( 0 );
		float time = CalculateInterceptTime( offset, velocity );
		Vector3 aim = offset + velocity * time;
		Vector3 forward = activeGunPoint.WorldRotation.Forward.WithZ( 0 );

		if ( aim.LengthSquared < 0.001f || forward.LengthSquared < 0.001f )
			return;

		// The animated arm already includes the current spine rotation.
		float error = MathF.Atan2( Vector3.Cross( forward, aim ).z, Vector3.Dot( forward, aim ) ) * (180f / MathF.PI);
		float desiredYaw = presentation.SpineYaw + error;
		float limit = Math.Clamp( maxSpineAngle, 0f, 90f );
		float excess = desiredYaw - Math.Clamp( desiredYaw, -limit, limit );

		if ( excess != 0f )
		{
			float step = MathF.Max( 0f, bodyRotationSpeed ) * Time.Delta;
			float turn = Math.Clamp( excess, -step, step );

			WorldRotation = Rotation.FromYaw( turn ) * WorldRotation;
		}

		presentation.TurnSpine( Math.Clamp( desiredYaw, -limit, limit ) );
	}

	async Task BurstShoot( CancellationToken token )
	{
		int count = nbBulletBurst;
		float interval = MathF.Max( 0.1f, burstDuration / count );

		try
		{
			agent.Stop();
			agent.UpdateRotation = false;

			for ( int i = 0; i < count && TargetIsAlive(); i++ )
			{
				activeGunPoint = shootLeft ? gunPointLeft : gunPointRight;
				presentation.PlayShot( shootLeft, interval );

				await Task.DelaySeconds( interval * 0.5f, token );

				if ( token.IsCancellationRequested || !this.IsValid() || !Active || !TargetIsAlive() )
					break;

				if ( !activeGunPoint.IsValid() )
					break;

				Vector3 origin = activeGunPoint.WorldPosition;
				Vector3 direction = activeGunPoint.WorldRotation.Forward.WithZ( 0 ).Normal;

				if ( direction.LengthSquared == 0f )
					break;

				Shoot( origin, direction );
				shootLeft = !shootLeft;

				await Task.DelaySeconds( interval * 0.5f, token );

				if ( token.IsCancellationRequested || !this.IsValid() || !Active )
					break;
			}
		}
		finally
		{
			activeGunPoint = null;
			burstCancellation?.Dispose();
			burstCancellation = null;

			if ( this.IsValid() && agent.IsValid() )
			{
				timeSinceBurst = 0f;
				agent.UpdateRotation = true;
				nextWander = 0f;

				if ( presentation.IsValid() )
					presentation.StopShooting();

				if ( Active )
					Wander();
			}
		}
	}

	float CalculateInterceptTime( Vector3 offset, Vector3 velocity )
	{
		float a = velocity.LengthSquared - bulletSpeed * bulletSpeed;
		float b = 2f * Vector3.Dot( offset, velocity );
		float c = offset.LengthSquared;
		float discriminant = b * b - 4f * a * c;

		if ( MathF.Abs( a ) < 0.001f )
			return b < 0f ? -c / b : 0f;

		if ( discriminant < 0f )
			return 0f;

		float root = MathF.Sqrt( discriminant );
		float first = (-b - root) / (2f * a);
		float second = (-b + root) / (2f * a);

		if ( first > 0f && second > 0f )
			return MathF.Min( first, second );

		return MathF.Max( 0f, MathF.Max( first, second ) );
	}

	void Shoot( Vector3 origin, Vector3 direction )
	{
		GameObject newBullet = gameManager.PoolManager.enemyProjectile[(int)projectileType].GetObject( origin, Rotation.LookAt( direction ) );
		EnemyBullet bulletBehaviour = newBullet.GetComponent<EnemyBullet>();

		bulletBehaviour.speed = bulletSpeed;
		bulletBehaviour.damage = bulletDamage;
		bulletBehaviour.direction = direction;
		bulletBehaviour.gameManager = gameManager;
	}

	protected override void DrawGizmos()
	{
		base.DrawGizmos();

		Gizmo.Transform = global::Transform.Zero;
		Gizmo.Draw.Color = Color.Green;
		Gizmo.Draw.LineSphere( WorldPosition, range );
	}
}
