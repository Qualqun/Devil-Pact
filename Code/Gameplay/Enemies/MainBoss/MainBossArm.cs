using System;

public sealed class MainBossArm : Component
{
	[Property] GameObject[] bulletPoints { get; set; }
	[Property] public GameObject MortarPoint { get; set; }
	[Property] ModelRenderer visual { get; set; }
	[Property] TrailRenderer groundTrail { get; set; }
	[Property] ParticleConeEmitter scrapeSparks { get; set; }
	[Sync] float pivotBlend { get; set; }
	[Sync] bool spinningOnGround { get; set; }

	public void DrawBulletGizmos( float distance )
	{
		if ( bulletPoints is null )
			return;

		foreach ( var muzzle in bulletPoints )
		{
			if ( !muzzle.IsValid() )
				continue;

			Gizmo.Draw.LineSphere( muzzle.WorldPosition, 1.5f );
			Gizmo.Draw.Line( muzzle.WorldPosition, muzzle.WorldPosition + WorldRotation.Up * distance );
		}
	}

	public float Length => WorldPosition.Distance( MortarPoint.WorldPosition ) + 5f;
	public bool Detached => socket is not null;
	GameObject socket;
	Transform heldPose;
	int nextBarrel;
	Vector3? previousContact;

	protected override void OnUpdate()
	{
		if ( IsProxy )
			UpdateVisualPivot();

		if ( spinningOnGround )
			UpdateGroundTrail();
		else
			SetContactEmission( false );
	}

	void UpdateGroundTrail()
	{
		if ( !groundTrail.IsValid() )
			return;

		var anchor = groundTrail.GameObject.Parent.WorldPosition;
		var floor = Scene.Trace.Ray( anchor + Vector3.Up * 16f, anchor + Vector3.Down * 48f )
			.IgnoreGameObjectHierarchy( GameObject )
			.WithoutTags( "enemy", "player", "bullet" ).Run();

		if ( floor.Hit )
		{
			groundTrail.WorldPosition = floor.EndPosition + floor.Normal * 0.8f;
			groundTrail.WorldRotation = Rotation.FromToRotation( Vector3.Up, floor.Normal );

			if ( scrapeSparks.IsValid() )
			{
				var backwards = (previousContact.GetValueOrDefault( floor.EndPosition ) - floor.EndPosition).Normal;
				var tangent = backwards - floor.Normal * Vector3.Dot( backwards, floor.Normal );

				scrapeSparks.WorldPosition = floor.EndPosition + floor.Normal * 0.8f;
				scrapeSparks.WorldRotation = Rotation.LookAt( tangent + floor.Normal * 0.85f );
			}

			previousContact = floor.EndPosition;
		}

		SetContactEmission( floor.Hit );
	}

	void SetContactEmission( bool active )
	{
		if ( !active )
			previousContact = null;

		if ( groundTrail.IsValid() )
			groundTrail.Emitting = active;

		if ( scrapeSparks.IsValid() )
			scrapeSparks.Enabled = active;
	}

	void StopGroundTrail()
	{
		spinningOnGround = false;
		SetContactEmission( false );
	}

	void UpdateVisualPivot()
	{
		if ( visual.IsValid() && visual.Model is not null )
			visual.LocalPosition = -visual.Model.Bounds.Center * pivotBlend;
	}

	public Vector3 Detach( Vector3 drop, Vector3 forward )
	{
		SceneTraceResult floor;

		socket = GameObject.Parent;
		heldPose = LocalTransform;

		GameObject.SetParent( null, true );
		WorldRotation = Rotation.LookAt( forward ) * Rotation.FromPitch( 90 );

		if ( visual.IsValid() && visual.Model is not null )
		{
			// Move the pivot to the model center without moving the visible turret.
			WorldPosition = visual.WorldTransform.PointToWorld( visual.Model.Bounds.Center );
			pivotBlend = 1f;
			UpdateVisualPivot();
		}

		floor = Scene.Trace.Ray( drop + Vector3.Up * 32f, drop + Vector3.Down * 100f )
			.WithoutTags( "enemy", "player", "bullet" ).Run();

		return (floor.Hit ? floor.EndPosition : drop) + Vector3.Up * (9f * WorldScale.x);
	}

	public bool FlyTo( Vector3 destination, float speed )
	{
		var offset = destination - WorldPosition;
		float step = Math.Max( 1f, speed ) * Time.Delta;

		if ( offset.Length <= step )
		{
			WorldPosition = destination;
			return true;
		}

		WorldPosition += offset.Normal * step;

		return false;
	}

	public void Spin( float speed )
	{
		spinningOnGround = speed != 0f;
		WorldRotation = Rotation.FromYaw( speed * Time.Delta ) * WorldRotation;
	}

	public void Attach()
	{
		if ( !Detached )
			return;

		StopGroundTrail();
		GameObject.SetParent( socket, false );
		LocalTransform = heldPose;
		pivotBlend = 0f;
		UpdateVisualPivot();
		socket = null;
	}

	public void MoveToSocket( Transform start, float fraction )
	{
		var destination = socket.WorldTransform.ToWorld( heldPose );

		StopGroundTrail();
		WorldTransform = start.LerpTo( destination, fraction );
		pivotBlend = 1f - fraction;
		UpdateVisualPivot();
	}

	public void Shoot( GameManager manager, float speed, float damage )
	{
		var muzzle = bulletPoints[nextBarrel];
		Vector3 direction;
		ItemPool pool;
		EnemyBullet shot;

		nextBarrel = (nextBarrel + 1) % bulletPoints.Length;

		if ( Scene.Trace.Ray( WorldPosition, muzzle.WorldPosition )
			.WithoutTags( "enemy", "player", "ground", "bullet" ).Run().Hit )
			return;

		// The barrels point along the arm model's local Z axis.
		direction = WorldRotation.Up.WithZ(0);
		pool = manager.PoolManager.enemyProjectile[(int)EnemyProjectile.NORMAL];
		shot = pool.GetObject( muzzle.WorldPosition, Rotation.LookAt( direction ) ).GetComponent<EnemyBullet>();

		shot.speed = speed;
		shot.damage = damage;
		shot.direction = direction;
		shot.gameManager = manager;
	}
}
