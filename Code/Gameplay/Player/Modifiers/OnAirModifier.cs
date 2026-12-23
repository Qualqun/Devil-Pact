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

	public virtual void AddLevel()
	{
		level++;
	}

	public abstract OnAirModifier Clone();
}

public class HomingShot : OnAirModifier
{
	GameManager manager = null;


	public HomingShot()
	{
		modifierType = ModifierType.HomingShot;

	}

	public override OnAirModifier Clone() => new HomingShot { level = this.level };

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

