using System;
using System.Threading;
using System.Threading.Tasks;

public sealed class MainBoss : BaseEnemyBehaviour
{
	enum Pattern { Burst, ThrowArm, Mortar }
	enum Phase { Chase, Burst, ThrowArm, ArmFlight, AimCharge, Charge, RecoverArm, Mortar }

	[Property, Group( "Base stats" ), MinMax( 3, int.MaxValue )] public int HealthSegments { get; set; } = 5;
	[Property, Group( "Base stats" )] public Color FullColor { get; set; } = Color.FromBytes( 105, 255, 145 );
	[Property, Group( "Base stats" )] public Color MiddleColor { get; set; } = Color.FromBytes( 255, 224, 105 );
	[Property, Group( "Base stats" )] public Color LastColor { get; set; } = Color.FromBytes( 255, 60, 60 );

	[Property, Group( "Combat" )] float advanceDuration { get; set; } = 4f;
	[Property, Group( "Combat" )] float aimTime { get; set; } = 0.55f;
	[Property, Group( "Combat" )] float bulletSpeed { get; set; } = 500f;
	[Property, Group( "Combat" )] float bulletDamage { get; set; } = 6f;
	[Property, Group( "Combat" ), MinMax( 0.1f, float.MaxValue )] float bulletPerSecond { get; set; } = 2;

	[Property, Group( "Arm and charges" )] float armDuration { get; set; } = 6f;
	[Property, Group( "Arm and charges" ), MinMax( 0.1f, float.MaxValue )] float minThrowBulletsPerSecond { get; set; } = 3f;
	[Property, Group( "Arm and charges" ), MinMax( 0.1f, float.MaxValue )] float maxThrowBulletsPerSecond { get; set; } = 9f;

	[Property, Group( "Arm and charges" )] int nbDash { get; set; } = 3;
	[Property, Group( "Arm and charges" ), MinMax( 0.01f, float.MaxValue )] float minChargePause { get; set; } = 0.25f;
	[Property, Group( "Arm and charges" )] float dashDistance { get; set; } = 300f;
	[Property, Group( "Arm and charges" )] float dashSpeed { get; set; } = 600f;
	[Property, Group( "Arm and charges" )] float rotationSpeed { get; set; } = 200f;
	[Property, Group( "Arm and charges" )] float armThrowSpeed { get; set; } = 650f;
	[Property, Group( "Arm and charges" )] float armPickupDuration { get; set; } = 0.4f;

	[Property, Group( "Mortar" )] int nbShell { get; set; } = 4;
	[Property, Group( "Mortar" )] float bombingDuration { get; set; } = 4f;
	[Property, Group( "Mortar" )] float arcHeight { get; set; } = 180f;
	[Property, Group( "Mortar" )] float durationShellTravel { get; set; } = 1.5f;
	[Property, Group( "Mortar" )] float blastRadius { get; set; } = 64f;
	[Property, Group( "Mortar" )] float blastDamage { get; set; } = 12f;

	[Property, Group( "Refs" )] MainBossArm arm { get; set; }
	[Property, Group( "Refs" )] GameObject mortarShell { get; set; }

	[Property, Group( "Debug" ), Order( 1000 )] bool showDebug { get; set; }
	[Property, Group( "Debug" )] bool showBurst { get; set; } = true;
	[Property, Group( "Debug" )] bool showArmAndCharges { get; set; } = true;
	[Property, Group( "Debug" )] bool showMortar { get; set; } = true;
	[Property, Group( "Debug" )] bool activePatternOnly { get; set; }

	MainBossPresentation Presentation => (MainBossPresentation)enemyPresentation;

	Phase phase;
	Pattern nextSpecial = Pattern.ThrowArm;
	bool specialAvailable;
	CancellationTokenSource patternCancellation;
	Task activePattern;

	Vector3 landingPoint;
	Vector3 chargeDirection;
	float chargeLeft;
	int encounterBonus;

	float teamHealthFactor = 1f;
	TimeUntil attackStart;

	public void SetEncounter( int encounter, int index, int players, int bosses )
	{
		encounterBonus = Math.Max( 0, encounter - 1 );
		teamHealthFactor = 1f + (players / (float)bosses - 1f) * 0.5f;
		attackStart = index * 0.75f;
	}

	public override void InitEnemy( int roundNb )
	{
		hp *= teamHealthFactor;
		base.InitEnemy( encounterBonus + 1 );

		Presentation.Health = new BossHealth( hp, hp, Math.Max( 3, HealthSegments ), FullColor, MiddleColor, LastColor, Presentation.EmptyBackgroundColor );
	}

	public override void TakeDamage( float amount )
	{
		base.TakeDamage( amount );

		if ( Presentation.IsValid() )
			Presentation.Health = Presentation.Health with { Current = Math.Max( 0f, hp ) };
	}

	protected override void OnUpdate()
	{
		if ( IsProxy || !gameManager.IsValid() || !gameManager.GameState.IsValid() )
			return;

		base.OnUpdate();

		if ( noTarget )
		{
			if ( patternCancellation is { IsCancellationRequested: false } )
			{
				patternCancellation.Cancel();
				ResetPattern();
			}

			specialAvailable = false;
			return;
		}

		if ( attackStart > 0f || activePattern is { IsCompleted: false } )
			return;

		if ( activePattern?.Exception is { } error )
			Log.Error( error );

		patternCancellation?.Dispose();
		patternCancellation = new CancellationTokenSource();
		activePattern = RunPattern( patternCancellation.Token );
	}

	bool CanContinue( CancellationToken token )
	{
		return !token.IsCancellationRequested && IsValid && target.IsValid() && !target.isDead;
	}

	async Task RunPattern( CancellationToken token )
	{
		var healthPhase = Presentation.Health.Phase;
		bool useMortar = healthPhase == BossPhase.Yellow || (healthPhase == BossPhase.Red && nextSpecial == Pattern.Mortar);
		bool canBomb = mortarShell.IsValid() && arm.MortarPoint.IsValid();

		agent.UpdateRotation = false;

		try
		{
			if ( specialAvailable && useMortar && canBomb )
			{
				specialAvailable = false;
				nextSpecial = Pattern.ThrowArm;
				await Bombard( token );
			}
			else if ( specialAvailable && healthPhase == BossPhase.Red )
			{
				specialAvailable = false;
				nextSpecial = Pattern.Mortar;
				await ThrowAndCharge( token );
			}
			else
			{
				await AdvanceAndShoot( token );
				specialAvailable = CanContinue( token );
			}
		}
		finally
		{
			if ( IsValid && !token.IsCancellationRequested )
				ResetPattern();
		}
	}

	void ResetPattern()
	{
		phase = Phase.Chase;

		if ( arm.IsValid() )
			arm.Attach();

		if ( agent.IsValid() )
		{
			agent.Stop();
			agent.UpdateRotation = true;
		}

		if ( Presentation.IsValid() )
			Presentation.CurrentAnimation = MainBossAnimation.Walking;
	}

	// Place each shot halfway through its share of the pattern duration.
	static float ShotTime( int index, int count, float duration )
	{
		return (index + 0.5f) * duration / count;
	}

	async Task AdvanceAndShoot( CancellationToken token )
	{
		float duration = Math.Max( 0.05f, advanceDuration );
		int fired = 0;
		float firerate = 1f / (bulletPerSecond + encounterBonus);
		TimeSince elapsed;

		phase = Phase.Burst;
		Presentation.CurrentAnimation = MainBossAnimation.Shooting;

		await Task.DelaySeconds( 0.25f ); // wait for the animation to be sync

		elapsed = 0;

		while ( CanContinue( token ) )
		{
			FollowPlayer();
			FaceTarget();

			if ( elapsed >= firerate * fired )
			{
				var sight = Scene.Trace.Ray( arm.WorldPosition, target.WorldPosition + Vector3.Up * 1000f )
					.WithoutTags( "enemy", "player", "bullet" ).Run();

				if ( !sight.Hit )
					arm.Shoot( gameManager, bulletSpeed, bulletDamage );

				fired++;
			}

			if ( elapsed >= duration )
				break;

			await Task.FrameEnd();
		}
	}

	async Task Bombard( CancellationToken token )
	{
		float duration = Math.Max( 0.05f, bombingDuration );
		int shellCount = Math.Max( 0, nbShell + encounterBonus );
		float shotInterval = duration / Math.Max( 1, shellCount );
		// BossHeavenShoot spans 25 frame intervals at 30 fps and ends in its ready pose.
		float recoilDuration = Math.Min( 25f / 30f, shotInterval );
		TimeSince elapsed;
		TimeSince preparation = 0;
		TimeSince sinceShot = 0;
		int fired = 0;

		phase = Phase.Mortar;
		agent.Stop();
		FaceTarget();
		Presentation.MortarRecoil = 0f;
		Presentation.CurrentAnimation = MainBossAnimation.Mortar;

		// Local Z follows the animated barrel. Wait for its raised pose.
		do
		{
			await Task.FrameEnd();

			if ( !CanContinue( token ) )
				return;

			if ( preparation > Math.Max( 2f, aimTime * 3f ) )
				return;
		}
		while ( arm.WorldRotation.Up.z < 0.93f );

		elapsed = 0;

		while ( CanContinue( token ) )
		{
			if ( fired < shellCount && elapsed >= ShotTime( fired, shellCount, duration )
				&& (fired == 0 || sinceShot >= recoilDuration) )
			{
				FireMortar();
				sinceShot = 0;
				fired++;
			}

			if ( fired > 0 )
				Presentation.MortarRecoil = Math.Clamp( sinceShot / recoilDuration, 0f, 1f );

			if ( fired == shellCount && elapsed >= duration && (fired == 0 || sinceShot >= recoilDuration) )
				break;

			await Task.FrameEnd();
		}
	}

	async Task ThrowAndCharge( CancellationToken token )
	{
		float baseDuration = Math.Max( 0.05f, armDuration );
		int charges = Math.Max( 1, nbDash + encounterBonus );
		float baseSlot = baseDuration * 0.75f / charges;
		float aimDuration = Math.Max( baseSlot * 0.3f, Math.Max( 0.01f, minChargePause ) );
		float travelDuration = Math.Max( 0f, dashDistance ) / Math.Max( 1f, dashSpeed );
		float slot = aimDuration + Math.Max( baseSlot * 0.7f, travelDuration );
		float chargeWindow = charges * slot;
		float duration = chargeWindow + baseDuration * 0.25f;
		float bendDuration = Math.Min( 8f / 30f, aimDuration );
		float? wallImpactTime = null;
		float minRate = Math.Max( 0.1f, minThrowBulletsPerSecond + encounterBonus );
		float maxRate = Math.Max( minRate, maxThrowBulletsPerSecond );
		float landingTime = 0f;
		float nextShot = 0f;
		int currentCharge = -1;
		bool grounded = false;
		bool recovering = false;
		TimeSince elapsed;
		TimeSince preparation = 0;

		phase = Phase.ThrowArm;
		agent.Stop();
		Presentation.CurrentAnimation = MainBossAnimation.ShootArm;

		while ( preparation < aimTime && CanContinue( token ) )
		{
			FaceTarget();
			await Task.FrameEnd();
		}

		if ( !CanContinue( token ) )
			return;

		FaceTarget();
		ThrowArm();
		elapsed = 0;

		while ( CanContinue( token ) && elapsed < duration )
		{
			float now = elapsed;

			if ( !grounded )
			{
				grounded = arm.FlyTo( landingPoint, armThrowSpeed );

				if ( grounded )
					landingTime = now;
			}

			if ( now >= chargeWindow && grounded && WorldPosition.WithZ( 0 ).Distance( landingPoint.WithZ( 0 ) ) < agent.Radius + 12f )
				break;

			if ( grounded && arm.Detached )
			{
				float timeOnGround = now - landingTime;
				float progress = timeOnGround / (duration - landingTime);
				float currentRate = minRate + (maxRate - minRate) * progress;
				// A linear ramp schedules shots at the average rate over the elapsed time.
				float scheduledShots = timeOnGround * (minRate + currentRate) * 0.5f;

				arm.Spin( rotationSpeed );

				if ( scheduledShots >= nextShot )
				{
					arm.Shoot( gameManager, bulletSpeed, bulletDamage );
					nextShot = MathF.Floor( scheduledShots ) + 1f;
				}
			}


			if ( now < chargeWindow )
			{
				int index = Math.Min( charges - 1, (int)(now / slot) );
				float withinSlot = now - index * slot;

				if ( index != currentCharge )
				{
					currentCharge = index;
					phase = Phase.AimCharge;
					Presentation.CurrentAnimation = MainBossAnimation.AimCharge;
				}


				if ( Presentation.CurrentAnimation == MainBossAnimation.AimCharge )
				{
					float bendElapsed = wallImpactTime.HasValue ? now - wallImpactTime.Value : withinSlot;

					Presentation.ChargePreparation = Math.Clamp( bendElapsed / bendDuration, 0f, 1f );
				}

				if ( phase == Phase.AimCharge && withinSlot >= aimDuration )
				{
					FaceTarget();
					wallImpactTime = null;
					chargeDirection = WorldRotation.Forward;
					chargeLeft = dashDistance;
					phase = Phase.Charge;
					Presentation.CurrentAnimation = MainBossAnimation.Running;
				}

				if ( phase == Phase.Charge && chargeLeft > 0f )
				{
					if ( UpdateCharge() )
					{
						wallImpactTime = now;
						Presentation.ChargePreparation = 0f;
						Presentation.CurrentAnimation = MainBossAnimation.AimCharge;
					}
				}
				else
				{
					FaceTarget();
				}
			}
			else if ( !recovering )
			{
				recovering = true;
				phase = Phase.RecoverArm;
				Presentation.CurrentAnimation = MainBossAnimation.Walking;
				agent.UpdateRotation = true;
				agent.MoveTo( landingPoint );
			}
			await Task.FrameEnd();
		}

		if ( !CanContinue( token ) )
			return;

		agent.Stop();
		Presentation.CurrentAnimation = MainBossAnimation.ChargeRest;
		await PickUpArm( token );

		while ( CanContinue( token ) && elapsed < duration )
			await Task.FrameEnd();
	}

	async Task PickUpArm( CancellationToken token )
	{
		var start = arm.WorldTransform;
		float duration = armPickupDuration;
		TimeSince elapsed = 0;

		while ( CanContinue( token ) && arm.Detached && elapsed < duration )
		{
			arm.MoveToSocket( start, elapsed / duration );
			await Task.FrameEnd();
		}

		if ( CanContinue( token ) )
			arm.Attach();
	}

	void FaceTarget()
	{
		var direction = (target.WorldPosition - WorldPosition).WithZ( 0 );
		if ( direction.LengthSquared > 0.01f )
			WorldRotation = Rotation.LookAt( direction );
	}

	Vector3 GetMortarAimPoint()
	{
		Vector3 velocity = target.State.IsValid() ? target.State.Velocity.WithZ( 0 ) : Vector3.Zero;

		return target.WorldPosition + velocity * durationShellTravel;
	}

	void FireMortar()
	{
		var gameObjectShell = mortarShell.Clone( arm.MortarPoint.WorldPosition );
		EnemyShell shell = gameObjectShell.GetComponent<EnemyShell>();

		shell.damage = blastDamage;
		shell.radiusExplosion = blastRadius;
		shell.InitProjectile( gameManager, GetMortarAimPoint(), arcHeight, durationShellTravel );

		gameObjectShell.NetworkSpawn();
	}

	void ThrowArm()
	{
		var forward = WorldRotation.Forward;
		var drop = GetThrowDestination( forward, targetDist, true );

		landingPoint = arm.Detach( drop, forward );
		phase = Phase.ArmFlight;
	}

	Vector3 GetThrowDestination( Vector3 forward, float targetDistance, bool useNavigation )
	{
		// Leave enough room for the barrels to turn on our side of a wall.
		float clearance = arm.Length;
		var start = WorldPosition + Vector3.Up * agent.Radius;

		var wall = Scene.Trace.Sphere( agent.Radius, start, start + forward * (targetDistance + clearance) )
			.WithoutTags( "enemy", "player", "ground", "bullet" ).Run();

		float distance = wall.Hit ? Math.Max( 0, wall.Distance - clearance ) : targetDistance;
		var drop = WorldPosition + forward * Math.Min( distance, targetDistance );

		if ( !useNavigation )
		{
			return drop;
		}
		else
		{
			var path = Scene.NavMesh.CalculatePath( new Sandbox.Navigation.CalculatePathRequest
			{
				Start = WorldPosition,
				Target = drop,
				Agent = agent
			} );

			if ( path.Points is { Count: > 0 } points )
				return points[^1].Position;

			return drop;
		}
	}

	protected override void DrawGizmos()
	{
		bool filter = activePatternOnly && !Scene.IsEditor;
		bool armPhase = phase is Phase.ThrowArm or Phase.ArmFlight or Phase.AimCharge or Phase.Charge or Phase.RecoverArm;
		Vector3 aim;

		base.DrawGizmos();

		if ( !showDebug || !arm.IsValid() )
			return;

		aim = target.IsValid() ? target.WorldPosition : WorldPosition + WorldRotation.Forward * 300f;
		Gizmo.Transform = global::Transform.Zero;

		if ( showBurst && (!filter || phase == Phase.Burst) )
		{
			Gizmo.Draw.Color = Color.Red;
			arm.DrawBulletGizmos( 300f );
		}

		if ( showArmAndCharges && agent.IsValid() && arm.MortarPoint.IsValid() && (!filter || armPhase) )
			DrawArmGizmos( aim );

		if ( showMortar && arm.MortarPoint.IsValid() && (!filter || phase == Phase.Mortar) )
			DrawMortarGizmos( target.IsValid() ? GetMortarAimPoint() : aim );
	}

	void DrawArmGizmos( Vector3 aim )
	{
		var offset = aim - WorldPosition;
		var forward = offset.WithZ( 0 ).Normal;
		var drop = arm.Detached ? landingPoint : GetThrowDestination( forward, offset.Length, false );
		var direction = phase == Phase.Charge ? chargeDirection : forward;
		float distance = phase == Phase.Charge ? chargeLeft : dashDistance;
		var start = WorldPosition + Vector3.Up * agent.Radius;
		var end = start + direction * distance;
		var wall = Scene.Trace.Sphere( agent.Radius, start, end )
			.WithoutTags( "enemy", "player", "ground", "bullet" ).Run();

		Gizmo.Draw.Color = Color.Orange;
		Gizmo.Draw.Line( arm.WorldPosition, drop );
		Gizmo.Draw.LineSphere( drop, 6f );

		Gizmo.Draw.Line( start, wall.Hit ? wall.EndPosition : end );
		Gizmo.Draw.LineSphere( wall.Hit ? wall.EndPosition : end, agent.Radius );
	}

	void DrawMortarGizmos( Vector3 aim )
	{
		const int segments = 24;
		var start = arm.MortarPoint.WorldPosition;
		var previous = start;

		Gizmo.Draw.Color = Color.Blue;

		for ( int i = 1; i <= segments; i++ )
		{
			float t = (float)i / segments;
			var point = Vector3.Lerp( start, aim, t ) + Vector3.Up * (4f * Math.Max( 0f, arcHeight ) * t * (1f - t));

			Gizmo.Draw.Line( previous, point );
			previous = point;
		}

		Gizmo.Draw.LineSphere( aim, blastRadius );
	}

	// Returns true on the frame the dash hits a wall.
	bool UpdateCharge()
	{
		float step = Math.Min( chargeLeft, Math.Max( 1, dashSpeed ) * Time.Delta );
		var position = agent.AgentPosition;
		var start = position + Vector3.Up * agent.Radius;
		var hit = Scene.Trace.Sphere( agent.Radius, start, start + chargeDirection * step )
			.WithoutTags( "enemy", "player", "ground", "bullet" ).Run();
		float travel = hit.StartedSolid ? 0f : hit.Distance;

		agent.SetAgentPosition( position + chargeDirection * (hit.Hit ? travel : step) );
		chargeLeft -= step;

		if ( !hit.Hit && chargeLeft > 0f )
			return false;

		chargeLeft = 0f;
		if ( !hit.Hit )
			Presentation.CurrentAnimation = MainBossAnimation.ChargeRest;

		return hit.Hit;
	}

	protected override void OnDisabled()
	{
		patternCancellation?.Cancel();

		if ( !IsProxy )
			ResetPattern();

		specialAvailable = false;
	}

	protected override void OnDestroy()
	{
		patternCancellation?.Cancel();
		patternCancellation?.Dispose();
		patternCancellation = null;

		if ( !IsProxy && arm.IsValid() && arm.Detached )
			arm.GameObject.Destroy();
		base.OnDestroy();
	}
}
