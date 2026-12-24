using Sandbox;
using System.Linq;

public abstract class GunOutPut
{
	public ModifierType modifierType;
	public int level = 1;

	public static void AddModifier( List<GunOutPut> outputs, ModifierType modifier )
	{
		GunOutPut existing = outputs.FirstOrDefault( output => output.modifierType == modifier );

		if ( existing != null )
		{
			existing.AddLevel();
			return;
		}

		switch ( modifier )
		{
			case ModifierType.Shotgun:
				outputs.Add( new ShotgunOutPut() );
				break;
		}
	}

	public virtual void AddLevel()
	{
		level++;
	}

	// The volley already contains the aimed shot. Each output adds its own projectiles.
	public virtual void BulletOutPut( BulletInfo baseInfo, List<BulletInfo> bullets ) { }

	public virtual void LaserOutPut( LaserInfo laser ) { }
}

public class ShotgunOutPut : GunOutPut
{
	public ShotgunOutPut()
	{
		modifierType = ModifierType.Shotgun;
	}

	public static int ProjectileCount( int stacks ) => stacks == 0 ? 1 : stacks + 2;

	public static (float Rate, float Damage) Factors( int stacks )
	{
		if ( stacks == 0 )
			return (1f, 1f);

		int extraLevels = stacks - 1;
		float rate = System.MathF.Max( 0.25f, 0.8f - 0.075f * extraLevels );
		float damage = System.MathF.Max( 0.25f, 0.65f - 0.05f * extraLevels );

		return (rate, damage);
	}

	public override void LaserOutPut( LaserInfo laser )
	{
		int count = ProjectileCount( level );
		float step = 180f / count;
		float first = -90f + step * 0.5f;

		laser.directions.Clear();

		for ( int i = 0; i < count; i++ )
		{
			float angle = first + i * step;

			laser.directions.Add( Rotation.FromYaw( angle ) * laser.direction );
		}
	}

	public override void BulletOutPut( BulletInfo baseInfo, List<BulletInfo> bullets )
	{
		const float spread = 120f;
		int count = ProjectileCount( level );
		Vector3 startDirection = Rotation.FromYaw( -spread / 2f ) * baseInfo.direction;

		for ( int i = 1; i < count; i++ )
		{
			BulletInfo pellet = baseInfo;

			// Each pellet consumes its own bounces and pierces.
			pellet.endModifiers = baseInfo.endModifiers.Select( m => m.Clone() ).ToList();
			pellet.onAirModifier = baseInfo.onAirModifier.Select( m => m.Clone() ).ToList();
			pellet.direction = Rotation.FromYaw( Game.Random.Float( spread ) ) * startDirection;

			bullets.Add( pellet );
		}
	}
}
