using Sandbox;

public sealed class PlayerPresentation : Component
{
	#region Animation
	[Property] SkinnedModelRenderer model { get; set; }
	[Sync] public Vector2 move { get; set; }
	[Sync] public float speedShoot { get; set; } = 1f;
	#endregion

	#region FX
	[Property] GameObject muzzleFlash { get; set; }
	#endregion

	#region Audio
	[Property] SoundEvent shootSound { get; set; }
	[Property] SoundFile mainMusic { get; set; }

	#endregion

	bool dashAnim = false;
	bool shotFired;

	// AnimGraph 2 version of the player's animations; the legacy .vanmgrph on the prefab stays as a fallback
	const string AnimGraphPath = "animgraphs/player/player.ag";
	Sandbox.Animation.Graph animGraph;

	protected override void OnStart()
	{
		base.OnStart();

		UseAnimGraph2();

		if ( !IsProxy )
		{
			Game.Music.Play( mainMusic, fade: 1.0f, loop: true, volume: 0.05f );
		}

	}

	void UseAnimGraph2()
	{
		animGraph = Sandbox.Animation.Graph.Load( AnimGraphPath );

		if ( animGraph == null || animGraph.IsError )
		{
			Log.Warning( $"[PlayerPresentation] Couldn't load {AnimGraphPath}, keeping the legacy animgraph" );
			animGraph = null;
			return;
		}

		model.Animation.Graph = animGraph;
	}

	protected override void OnUpdate()
	{
		AnimationUpdate();
	}
	void AnimationUpdate()
	{
		// Parameters can only be written while the AG2 instance runs, which isn't the case if the graph was swapped out
		if ( animGraph != null && model.Animation.Graph == animGraph )
		{
			var parameters = model.Animation.Parameters;
			parameters.Set( "move_x", move.x, false );
			parameters.Set( "move_y", move.y, false );
			parameters.Set( "ShootSpeed", speedShoot, false );
			parameters.Set( "Shoot", shotFired, false );
			parameters.Set( "Dash", dashAnim, false );
		}
		else
		{
			model.Set( "move_x", move.x );
			model.Set( "move_y", move.y );
			model.Set( "ShootSpeed", speedShoot );
			model.Set( "Shoot", shotFired );
			model.Set( "Dash", dashAnim );
		}

		dashAnim = false;
		shotFired = false;
	}


	[Rpc.Broadcast]
	public void Shoot( GameObject gunPoint, bool playShootAnimation = true )
	{
		GameObject.PlaySound( shootSound );

		if ( !playShootAnimation )
			return;

		GameObject flash = muzzleFlash.Clone();

		flash.WorldPosition = gunPoint.WorldPosition;
		flash.LocalRotation = gunPoint.WorldRotation;
		shotFired = true;
	}

	[Rpc.Broadcast]
	public void Dash()
	{
		dashAnim = true;
	}


	#region Visuals
	public void InvulnerabilityTint( bool mode, bool dash = false )
	{
		Color colorTint;

		if ( mode )
		{
			colorTint = dash ? model.Tint : Color.Red;
			colorTint.a = 0.35f;
		}
		else
		{
			colorTint = Color.White;
			colorTint.a = 1f;
		}

		model.Tint = colorTint;
	}

	public void DeadTint( bool permanent )
	{
		Color colorTint;

		colorTint = permanent ? Color.Black : Color.Blue;
		colorTint.a = 0.35f;

		model.Tint = colorTint;
	}

	public void ResetTint()
	{
		Color colorTint = Color.White;
		colorTint.a = 1f;

		model.Tint = colorTint;
	}
	#endregion
}
