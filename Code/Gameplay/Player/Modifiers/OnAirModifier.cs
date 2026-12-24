using Sandbox;
using System;

public abstract class OnAirModifier
{
	public ModifierType modifierType;
	public int level = 1;

	public virtual Vector3 BulletBehaviour( Vector3 baseDirection, PlayerBullet bullet )
	{
		return baseDirection;
	}

	public virtual Vector3 LaserBehaviour( Vector3 direction, LaserInfo laser ) => direction;

	public virtual float GetSegmentLength( LaserInfo laser ) => laser.range;

	public virtual void Reset() { }

	public virtual void AddLevel()
	{
		level++;
	}

	public abstract OnAirModifier Clone();
}

public class HomingShot : OnAirModifier
{
	GameManager manager = null;
	const float SegmentLength = 100f;

	public HomingShot()
	{
		modifierType = ModifierType.HomingShot;

	}

	public override OnAirModifier Clone() => new HomingShot { level = this.level };

	public override float GetSegmentLength( LaserInfo laser ) => SegmentLength;

	public override Vector3 LaserBehaviour( Vector3 direction, LaserInfo laser )
	{
		GameObject laserTarget = FindTarget( laser );

		if ( !laserTarget.IsValid() )
			return direction;

		Vector3 desired = (laserTarget.WorldPosition - laser.startPosition).WithZ( 0f ).Normal;
		float angle = MathF.Atan2( Vector3.Cross( direction, desired ).z, Vector3.Dot( direction, desired ) )
			* 180f / MathF.PI;
		float maxTurn = MathF.Min( 12.5f, 2.5f * level ) * laser.segmentLength / SegmentLength;

		return Rotation.FromYaw( Math.Clamp( angle, -maxTurn, maxTurn ) ) * direction;
	}

	static GameObject FindTarget( LaserInfo laser )
	{
		if ( !laser.gameState.IsValid() )
			return null;

		GameObject best = null;
		float bestDistanceSquared = float.MaxValue;

		foreach ( GameObject enemy in laser.gameState.Enemies )
		{
			if ( !enemy.IsValid() || !enemy.Enabled || laser.enemiesHit.Contains( enemy ) )
				continue;

			Vector3 offset = (enemy.WorldPosition - laser.startPosition).WithZ( 0f );
			float distanceSquared = offset.LengthSquared;

			if ( distanceSquared >= bestDistanceSquared )
				continue;

			bestDistanceSquared = distanceSquared;
			best = enemy;
		}

		return best;
	}

	public override Vector3 BulletBehaviour( Vector3 baseDirection, PlayerBullet bullet )
	{
		Vector3 newDirection = baseDirection;
		Scene scene = bullet.GameObject.Scene;

		if ( manager == null )
		{
			manager = bullet.gameManager;
		}

		if ( manager.GameState.Enemies.Count > 0 )
		{
			Vector3 directionToEnemy;
			Vector3 targetPos = Vector3.Zero;
			Vector3 bulletPos = bullet.WorldPosition;

			float targetDist = float.MaxValue;
			float powerHoming = 1f - MathF.Exp( -level * Time.Delta );

			foreach ( GameObject enemyObj in manager.GameState.Enemies )
			{
				Vector3 enemyPos = enemyObj.WorldPosition;
				float distance = Vector3.DistanceBetween( enemyPos, bulletPos );

				if ( distance < targetDist )
				{
					targetPos = enemyPos;
					targetDist = distance;
				}
			}

			directionToEnemy = (targetPos - bulletPos).WithZ( 0 ).Normal;

			newDirection = Vector3.Lerp( baseDirection, directionToEnemy, powerHoming );
			newDirection = newDirection.WithZ( 0 ).Normal;
		}

		return newDirection.Normal;
	}
}

