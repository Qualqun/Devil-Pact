using Sandbox;
using System;
using System.Threading;
using System.Threading.Tasks;

public class DroneEnemy : BaseEnemyBehaviour
{

	[Property, Group( "Bullet stats" ), Order( 21 )] public float bulletSpeed { get; set; } = 180f;
	[Property, Group( "Bullet stats" )] public float bulletDamage { get; set; } = 6f;
	[Property, Group( "Bullet stats" )] public float burstFrequency { get; set; } = 1.2f;
	[Property, Group( "Bullet stats" )] public float burstDuration { get; set; } = 3;
	[Property, Group( "Bullet stats" )] public int nbBulletBurst { get; set; } = 3;


	[Property, Group( "Stats" ), Order( 20 )] float rotationSpeed { get; set; } = 500f;
	[Property, Group( "Stats" )] float flightSpeed { get; set; } = 500f;
	[Property, Group( "Stats" )] float fallDuration { get; set; } = 1f;
	[Property, Group( "Stats" )] float heightFly { get; set; } = 100f;

	[Property, Group( "Refs" )] new DronePresentation enemyPresentation { get; set; }
	[Property, Group( "Refs" )] public GameObject gunPoint { get; set; }
	[Property, Group( "Shoot" )] EnemyProjectile projectileType { get; set; } = EnemyProjectile.PISTOL;

	[Property, Group( "Debug" ), Order( 1000 )] bool showGizmo = false;

	Task fallTask = null;
	Task moveTask = null;

	DroneInteraction playerLocked = null;
	CancellationTokenSource shootCancellation;
	CancellationTokenSource moveCancellation;
	CancellationTokenSource cancellation;

	bool canShoot = false;
	int rotationDir = 0;
	int lastReachedIndex = -1;
	bool needsReposition;

	public override void InitEnemy( int roundNb )
	{
		base.InitEnemy( roundNb );

		cancellation = new CancellationTokenSource();
		fallTask = DroneFall();
	}

	protected override void OnUpdate()
	{

		if ( fallTask != null )
			return;

		if ( playerLocked is not null && (!playerLocked.IsValid() || !target.IsValid() || target.isDead) )
		{
			CancelLockedActions();
			playerLocked = null;
			lastReachedIndex = -1;
			needsReposition = false;
			moveTask = null;
			canShoot = false;
			SetRotationDir( 0 );

			agent.Enabled = true;
			agent.Stop();
		}

		if ( playerLocked is null )
		{
			base.OnUpdate();

			if ( noTarget )
			{
				agent.Stop();
				return;
			}

			FollowPlayer();

			if ( target.droneInteraction.IsValid() && targetDist <= target.droneInteraction.distance )
			{
				if ( !target.droneInteraction.TryGetClosestPosition( WorldPosition, out int firstIndex ) )
				{
					agent.Stop();
					return;
				}

				shootCancellation = new CancellationTokenSource();
				moveCancellation = new CancellationTokenSource();

				playerLocked = target.droneInteraction;
				agent.Enabled = false;

				moveTask = GoTo( firstIndex, moveCancellation.Token );

				AttackBehaviour( shootCancellation.Token );
			}


		}
		else
		{
			WorldRotation = Rotation.LookAt( (target.WorldPosition - WorldPosition).WithZ( 0 ) );

			if ( moveTask == null || moveTask.IsCompleted )
			{
				if ( needsReposition )
				{
					if ( playerLocked.TryGetClosestPosition( WorldPosition, out int recoveryIndex ) )
						moveTask = GoTo( recoveryIndex, moveCancellation.Token );

					return;
				}

				if ( rotationDir == 0 )
					SetRotationDir( 1 );

				if ( !GetNextPosition() )
					FindNewPosition();

			}
		}
	}

	void CancelLockedActions()
	{
		shootCancellation?.Cancel();
		shootCancellation?.Dispose();
		shootCancellation = null;

		moveCancellation?.Cancel();
		moveCancellation?.Dispose();
		moveCancellation = null;
	}

	protected override void OnDestroy()
	{
		CancelLockedActions();
		base.OnDestroy();

		cancellation?.Cancel();
		cancellation?.Dispose();
		cancellation = null;
	}

	protected override void DrawGizmos()
	{
		base.DrawGizmos();

		if ( showGizmo )
		{
			Gizmo.Transform = global::Transform.Zero;
			Gizmo.Draw.LineSphere( WorldPosition.WithZ( 0 ) + Vector3.Up * heightFly, 32f );

		}

	}

	#region Setters/Getters
	void SetRotationDir( int newDir )
	{
		if ( newDir != rotationDir )
		{
			rotationDir = newDir;
			enemyPresentation.Move( rotationDir );
		}
	}
	#endregion

	#region Damage methods
	void Shoot()
	{
		Vector3 direction = (target.WorldPosition - WorldPosition).WithZ( 0 );

		GameObject newBullet = gameManager.PoolManager.enemyProjectile[(int)projectileType].GetObject( gunPoint.WorldPosition, Rotation.LookAt( direction.Normal ) );
		EnemyBullet bulletBehaviour = newBullet.GetComponent<EnemyBullet>();

		bulletBehaviour.speed = bulletSpeed;
		bulletBehaviour.damage = bulletDamage;
		bulletBehaviour.direction = direction.Normal;
		bulletBehaviour.gameManager = gameManager;
	}
	async void AttackBehaviour( CancellationToken token )
	{
		float timer = 0f;

		while ( !token.IsCancellationRequested )
		{
			timer += canShoot ? Time.Delta : 0f;

			if ( timer >= burstFrequency )
			{
				await BurstShoot( token );

				timer = 0f;
			}

			await Task.FrameEnd();
		}
	}

	async Task BurstShoot( CancellationToken token )
	{
		float timer = 0f;
		float shootDuration = burstDuration / nbBulletBurst;

		int nbShoot = 0;

		while ( !token.IsCancellationRequested )
		{
			timer += canShoot ? Time.Delta : 0f;

			if ( timer >= shootDuration )
			{
				Shoot();

				timer = 0;
				nbShoot++;

				if ( nbShoot >= nbBulletBurst )
					return;

			}

			await Task.FrameEnd();
		}
	}

	#endregion

	#region Movement methods
	async Task DroneFall()
	{
		float timer = 0f;

		Vector3 startPosition = WorldPosition;
		Vector3 endPosition = WorldPosition.WithZ( 0 );

		enemyPresentation.VisualDroneFall( fallDuration );

		while ( timer <= fallDuration )
		{
			float t = timer / fallDuration;
			float easedT = 1f - (float)Math.Pow( 1f - t, 3f );

			WorldPosition = Vector3.Lerp( startPosition, endPosition, easedT );
			timer += Time.Delta;

			await Task.FrameEnd();
		}

		agent.Enabled = true;
		WorldPosition = endPosition;
		fallTask = null;

		_ = enemyPresentation.Hovering( cancellation.Token );

	}

	bool GetNextPosition()
	{
		if ( !playerLocked.NextPositionAvailable( lastReachedIndex, rotationDir, out int direction, out int nextIndex ) )
			return false;

		SetRotationDir( direction );
		moveTask = GoTo( nextIndex, moveCancellation.Token );

		return true;
	}

	void FindNewPosition()
	{
		if ( playerLocked.GetNewPosition( lastReachedIndex, rotationDir, out int nextIndex ) )
		{
			moveTask = GoTo( nextIndex, moveCancellation.Token, flyOverhead: true );
		}
	}

	async Task GoTo( int index, CancellationToken token, bool flyOverhead = false )
	{
		Vector3 start = WorldPosition;
		Vector3 initialDestination = playerLocked.GetWorldPosition( index );
		Vector3 firstControl = start;
		Vector3 secondControl = initialDestination;
		float duration = start.Distance( initialDestination ) / rotationSpeed;
		float elapsed = 0f;

		if ( !needsReposition )
			canShoot = !flyOverhead;

		if ( flyOverhead )
		{
			float diameter = 2f * playerLocked.distance;
			float span = (initialDestination - start).WithZ( 0 ).Length;
			float height = diameter > 0f ? heightFly * Math.Clamp( span / diameter, 0f, 1f ) : 0f;

			firstControl = Vector3.Lerp( start, initialDestination, 1f / 3f ) + Vector3.Up * height;
			secondControl = Vector3.Lerp( start, initialDestination, 2f / 3f ) + Vector3.Up * height;

			duration = (start.Distance( firstControl ) + firstControl.Distance( secondControl ) + secondControl.Distance( initialDestination )) / flightSpeed;
			enemyPresentation.FlyOverHead( duration );
		}

		while ( !token.IsCancellationRequested && playerLocked.IsValid() )
		{
			Vector3 destination = playerLocked.GetWorldPosition( index );

			if ( playerLocked.IsPositionBlocked( index ) )
			{
				needsReposition = true;
				return;
			}

			if ( elapsed >= duration )
			{
				WorldPosition = destination;
				lastReachedIndex = index;
				needsReposition = false;
				canShoot = true;
				break;
			}

			float t = elapsed / duration;
			Vector3 ringDisplacement = destination - initialDestination;
			Vector3 pathPosition = flyOverhead
				? Vector3.CubicBezier( start, initialDestination, firstControl, secondControl, t )
				: Vector3.Lerp( start, initialDestination, t );

			WorldPosition = pathPosition + ringDisplacement;

			elapsed += Time.Delta;
			await Task.FrameEnd();
		}

		if ( flyOverhead && !token.IsCancellationRequested )
			enemyPresentation.Move( rotationDir );
	}
	#endregion
}
