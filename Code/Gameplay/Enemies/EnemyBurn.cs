using Sandbox;
using System;

/// <summary>
/// Damage over time on an enemy set on fire. Added by the host when it ignites, removed once the fire is out.
/// The look is EnemyBurnVisual, on every machine.
/// </summary>
public sealed class EnemyBurn : Component
{
	const float TickInterval = 0.25f;
	// The flamethrower re-ignites its targets many times a second, the visual is only told this often
	const float VisualRefresh = 0.5f;

	BaseEnemyBehaviour enemy;
	PlayerState attacker;
	float dps;
	TimeUntil end;
	TimeUntil visualEnd;
	TimeUntil nextTick;

	public static void Ignite( BaseEnemyBehaviour enemy, float dps, float duration, PlayerState attacker )
	{
		var burn = enemy.Components.GetOrCreate<EnemyBurn>();

		burn.Flags |= ComponentFlags.NotNetworked;
		burn.enemy = enemy;
		burn.attacker = attacker;
		// Two players burning the same enemy don't add up, the stronger fire wins
		burn.dps = burn.end > 0f ? MathF.Max( burn.dps, dps ) : dps;
		burn.end = duration;

		if ( burn.visualEnd < duration - VisualRefresh )
		{
			burn.visualEnd = duration;

			// Looked up rather than read from the enemy: Drone and Sniper hide the base reference with their own
			enemy.Components.Get<BaseEnemyPresentation>( FindMode.EverythingInSelfAndDescendants )?.Ignite( duration );
		}
	}

	protected override void OnUpdate()
	{
		if ( end <= 0f || !enemy.IsValid() )
		{
			Destroy();
			return;
		}

		if ( nextTick > 0f )
			return;

		nextTick = TickInterval;

		bool wasAlive = enemy.hp > 0f;

		enemy.TakeDamage( dps * TickInterval );

		if ( wasAlive && enemy.hp <= 0f )
			attacker?.Owner_AddKill();
	}
}
