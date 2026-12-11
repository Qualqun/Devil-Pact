using Sandbox;
using System;

public enum BossPhase { Green, Yellow, Red }

public readonly record struct BossHealth( float Current, float Maximum, int SegmentCount, Color FullColor, Color MiddleColor, Color LastColor, Color EmptyBackgroundColor )
{
	double HealthInSegments => Maximum > 0f ? Math.Clamp( (double)Current * SegmentCount / Maximum, 0d, SegmentCount ) : 0d;
	public int RemainingSegments => (int)Math.Ceiling( HealthInSegments );
	public float SegmentFill => (float)(HealthInSegments - Math.Max( 0, RemainingSegments - 1 ));

	public BossPhase Phase
	{
		get
		{
			if ( RemainingSegments == SegmentCount )
				return BossPhase.Green;

			if ( RemainingSegments > SegmentCount / 2 )
				return BossPhase.Yellow;

			return BossPhase.Red;
		}
	}

	public Color SegmentColor => ColorForSegment( RemainingSegments );
	public Color? NextSegmentColor => RemainingSegments > 1 ? ColorForSegment( RemainingSegments - 1 ) : (Color?)null;

	Color ColorForSegment( int remaining )
	{
		float position = 2f * Math.Max( 0, remaining - 1 ) / Math.Max( 1, SegmentCount - 1 );

		return position <= 1f
			? Color.Lerp( LastColor, MiddleColor, position )
			: Color.Lerp( MiddleColor, FullColor, position - 1f );
	}
}

public enum MainBossAnimation
{
	Walking,
	Shooting,
	Mortar,
	Counter,
	Running,
	HitWall,
	ShootArm,
	AimCharge,
	ChargeRest
}

public sealed class MainBossPresentation : BaseEnemyPresentation
{
	[Property, Group( "Health bar" )] public Color EmptyBackgroundColor { get; set; } = Color.FromBytes( 23, 19, 27 );

	[Property, Group( "Health bar" )] public string DisplayName { get; set; } = "Moloch";
	[Property, Group( "Health bar" )] public string DisplayTitle { get; set; } = "Warden of the Pit";

	[Sync( SyncFlags.FromHost )] public BossHealth Health { get; set; }

	/// <summary>Set on the host. Use HitWall after Running when a dash hits an obstacle.</summary>
	[Sync] public MainBossAnimation CurrentAnimation { get; set; } = MainBossAnimation.Walking;
	[Sync( SyncFlags.FromHost )] public float MortarRecoil { get; set; }
	[Sync( SyncFlags.FromHost )] public float ChargePreparation { get; set; }

	protected override void AnimationUpdate()
	{
		if ( !model.IsValid() || !model.Animation.IsValid )
			return;

		var parameters = model.Animation.Parameters;

		parameters.Set( "isShooting", CurrentAnimation == MainBossAnimation.Shooting );
		parameters.Set( "isMortarFire", CurrentAnimation == MainBossAnimation.Mortar );
		parameters.Set( "mortarRecoil", MortarRecoil );
		parameters.Set( "isCounter", CurrentAnimation == MainBossAnimation.Counter );
		parameters.Set( "isRunning", CurrentAnimation == MainBossAnimation.Running );
		parameters.Set( "isAimingCharge", CurrentAnimation is MainBossAnimation.AimCharge or MainBossAnimation.ChargeRest );
		parameters.Set( "chargePreparation", CurrentAnimation == MainBossAnimation.ChargeRest ? 0f : ChargePreparation );
		parameters.Set( "HitWall", CurrentAnimation == MainBossAnimation.HitWall );
		parameters.Set( "IsShootingArm", CurrentAnimation == MainBossAnimation.ShootArm );
	}
}
