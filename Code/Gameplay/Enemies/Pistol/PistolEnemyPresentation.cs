using Sandbox;

public class PistolEnemyPresentation : BaseEnemyPresentation
{
	[Property, Group( "Refs" )] GameObject spine { get; set; }
	[Property, Group( "Aim" )] float spineRotationSpeed { get; set; } = 360f;

	[Sync( SyncFlags.Interpolate )] public float SpineYaw { get; private set; }
	[Sync] bool shootLeft { get; set; }
	[Sync] float shotInterval { get; set; }

	Rotation restRotation;

	protected override void OnStart()
	{
		base.OnStart();

		restRotation = spine.LocalRotation;
	}

	public void TurnSpine( float yaw )
	{
		SpineYaw = SpineYaw.Approach( yaw, Time.Delta * System.MathF.Max( 0f, spineRotationSpeed ) );
	}

	public void PlayShot( bool left, float interval )
	{
		shootLeft = left;
		shotInterval = interval;
	}

	public void StopShooting()
	{
		shotInterval = 0f;
	}

	protected override void AnimationUpdate()
	{
		bool shooting = shotInterval > 0f;

		if ( !IsProxy && !shooting )
			TurnSpine( 0f );

		// Twist around world up, keeping the original tilt relative to the hips.
		spine.WorldRotation = Rotation.FromYaw( SpineYaw ) * spine.Parent.WorldRotation * restRotation;

		// Each shot sequence lasts one second at the graph's default speed.
		model.PlaybackRate = shooting ? 1f / shotInterval : 1f;
		model.Set( "ShootLeft", shooting && shootLeft );
		model.Set( "ShootRight", shooting && !shootLeft );
	}
}
