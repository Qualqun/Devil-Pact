using Sandbox;

public enum LaserHitResult
{
	Stop,
	Continue,
	Bounce
}

public abstract class EndModifier
{
	public ModifierType modifierType;
	public int level = 1;

	public virtual bool BulletBehaviour( SceneTraceResult traceResult, PlayerBullet bullet, out bool updateNextStep )
	{
		updateNextStep = false;
		return true;
	}

	public virtual void AddLevel()
	{
		level++;
	}

	public virtual LaserHitResult LaserBehaviour( SceneTraceResult hit, LaserInfo laser ) => LaserHitResult.Stop;

	public virtual void Reset() { }

	public abstract EndModifier Clone();

}

public class Bounce : EndModifier
{
	int nbBounce { get; set; } = 1;

	public Bounce()
	{
		modifierType = ModifierType.Bounce;
	}

	public override bool BulletBehaviour( SceneTraceResult traceResult, PlayerBullet bullet, out bool updateNextStep )
	{
		Vector3 normal = traceResult.Normal.WithZ( 0f );

		if ( !traceResult.HasTag( "enemy" ) && nbBounce > 0 && normal.Length > 0.001f )
		{
			Vector3 newDir = Vector3.Reflect( bullet.bulletInfo.direction, normal.Normal );

			bullet.SetNewDirection( newDir );

			nbBounce--;

			updateNextStep = true;

			return false;
		}

		updateNextStep = false;
		return true;
	}

	public override LaserHitResult LaserBehaviour( SceneTraceResult hit, LaserInfo laser )
	{
		if ( hit.HasTag( "enemy" ) || nbBounce <= 0 || hit.Distance >= laser.range )
			return LaserHitResult.Stop;

		Vector3 normal = hit.Normal.WithZ( 0f );

		if ( normal.Length <= 0.001f )
			return LaserHitResult.Stop;

		normal = normal.Normal;
		nbBounce--;

		// Start outside the wall and keep the remaining distance for the next segment.
		laser.startPosition += laser.direction * hit.Distance + normal;
		laser.direction = Vector3.Reflect( laser.direction, normal );
		laser.range -= hit.Distance;

		return LaserHitResult.Bounce;
	}

	public override void Reset() => nbBounce = level;

	public override void AddLevel()
	{
		base.AddLevel();
		Reset();
	}

	public override EndModifier Clone()
	{
		Bounce bounceClone = new Bounce();

		bounceClone.level = level;
		bounceClone.nbBounce = level;

		return bounceClone;
	}

}

public class Percing : EndModifier
{
	int nbPercing = 1;

	public Percing()
	{
		modifierType = ModifierType.Percing;
	}

	public override bool BulletBehaviour( SceneTraceResult traceResult, PlayerBullet bullet, out bool updateNextStep )
	{
		GameObject collisionObj = traceResult.Collider.GameObject;
		bool alreadyEncountered = bullet.enemyHit.Contains( collisionObj );

		if ( traceResult.HasTag( "enemy" ) )
		{
			updateNextStep = true;


			if ( !alreadyEncountered )
			{
				nbPercing--;

				return nbPercing < 0;
			}

			return false;
		}

		updateNextStep = false;
		return true;
	}

	public override LaserHitResult LaserBehaviour( SceneTraceResult hit, LaserInfo laser )
	{
		if ( !hit.HasTag( "enemy" ) || nbPercing <= 0 )
			return LaserHitResult.Stop;

		nbPercing--;

		return LaserHitResult.Continue;
	}

	public override void Reset() => nbPercing = level;

	public override void AddLevel()
	{
		base.AddLevel();
		Reset();
	}


	public override EndModifier Clone()
	{
		Percing bounceClone = new Percing();

		bounceClone.level = level;
		bounceClone.nbPercing = level;

		return bounceClone;
	}

}

public class EndExplosion : EndModifier
{
	public EndExplosion()
	{
		modifierType = ModifierType.Explosion;
	}

	public override bool BulletBehaviour( SceneTraceResult traceResult, PlayerBullet bullet, out bool updateNextStep )
	{
		GameObject collisionObj = traceResult.Collider.GameObject;
		GameObject bulletObj = bullet.GameObject;
		BulletInfo bulletInfo = bullet.bulletInfo;

		bool alreadyEncountered = bullet.enemyHit.Contains( collisionObj );


		if ( !alreadyEncountered )
		{
			int nbBullets = 4;
			int anglePerBullet = 360 / nbBullets;

			bulletInfo.damage = bulletInfo.damage * 0.15f * level;
			bulletInfo.endModifiers = null;
			bulletInfo.size /= 2f;
			bulletInfo.direction = Vector3.Forward;

			for ( int i = 0; i < nbBullets; i++ )
			{
				GameObject newBullet = bullet.poolManager.playerBullet.GetObject();
				PlayerBullet bulletBehaviour = newBullet.GetComponent<PlayerBullet>();

				newBullet.WorldPosition = bulletObj.WorldPosition;

				bulletBehaviour.InitBall( bulletInfo, bullet.gameManager );
				bulletBehaviour.poolManager = bullet.poolManager;

				bulletInfo.direction = Rotation.FromYaw( anglePerBullet ) * bulletInfo.direction;
			}

		}

		updateNextStep = false;

		return true;
	}

	public override EndExplosion Clone()
	{
		return new EndExplosion { level = this.level };
	}
}
