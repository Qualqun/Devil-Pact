using System;
using System.Linq;
using System.Threading.Tasks;


public sealed class PlayerBehaviour : Component, Component.ICollisionListener
{
	[Sync( SyncFlags.FromHost )] public bool isInvulnerable { get; set; }
	[Sync( SyncFlags.FromHost )] public bool isDead { get; set; } = false;
	[Sync( SyncFlags.FromHost )] public bool isPermanentlyDead { get; set; } = false;
	[Sync( SyncFlags.FromHost )] public bool mustDevilPact { get; set; } = false;
	[Sync( SyncFlags.FromHost )] public bool isInStartZone { get; set; } = false;
	[Sync( SyncFlags.FromHost )] public GameManager gameManager { get; set; }

	[Property, Group( "Refs" )] public PlayerState State { get; set; }
	[Property, Group( "Refs" )] public GameObject gunPoint { get; set; }
	[Property, Group( "Refs" )] public PlayerPresentation playerPresentation { get; set; }

	[Property, Group( "Refs" )] GameObject cameraPivot { get; set; }
	[Property, Group( "Refs" )] GameObject body { get; set; }
	[Property, Group( "Refs" )] PlayerUI playerUI { get; set; }
	[Property, Group( "Refs" )] MPlayerController controller { get; set; }

	public DroneInteraction droneInteraction { get; set; }

	PoolManager poolManager { get; set; }
	bool canShoot = true;
	TimeUntil nextShot;

	// The Laser power has its own component, fed from Fire() once the player holds it
	PlayerLaser laser;
	PlayerFlamethrower flamethrower;

	[Description( "Whether the gun may fire right now: not dead and not locked by a pending fire rate timer." )]
	public bool CanShoot => canShoot && !isDead;

	[Description( "Flat direction the player is aiming in, from the body's yaw." )]
	public Vector3 AimDirection => (Rotation.FromYaw( body.WorldRotation.Yaw() ) * Vector3.Forward).WithZ( 0 ).Normal;

	protected override void OnStart()
	{
		if ( State == null )
			State = Components.Get<PlayerState>();

		droneInteraction = GetComponentInChildren<DroneInteraction>();
		laser = Components.Get<PlayerLaser>();
		flamethrower = Components.Get<PlayerFlamethrower>();

		if ( laser == null )
			Log.Warning( "[PlayerBehaviour] No PlayerLaser on the player prefab, the Laser power won't fire" );

		if ( IsProxy )
		{
			cameraPivot.Destroy();
			controller.Destroy();
			playerUI.Destroy();
		}
		else
		{
			playerUI.GameState = gameManager.GameState;
			playerUI?.SetHealth( State.Hp, State.MaxHp );
			playerUI?.ShowArrowToWorldPosition( gameManager.StartZonePoint.WorldPosition );

			poolManager = gameManager.PoolManager;

		}

		base.OnStart();
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();

		if ( gameManager.GameState.State == GameStateType.Playing )
		{
			playerUI?.HideWorldArrow();
		}
	}

	List<BulletInfo> BuildVolley()
	{
		List<GunOutPut> outputs = new();
		List<BulletInfo> bullets = new();

		BulletInfo bullet = new()
		{
			size = State.BulletSize,
			speed = State.BulletSpeed,
			damage = State.BulletDamage,
			direction = AimDirection,
			onAirModifier = new List<OnAirModifier>(),
			endModifiers = new List<EndModifier>(),
			shooter = State
		};

		foreach ( ModifierType mod in State.ActiveModifiers )
		{
			switch ( mod )
			{
				case ModifierType.HomingShot:
					bullet.AddAirModifier( new HomingShot() );
					break;
				case ModifierType.Bounce:
					bullet.AddEndModifiers( new Bounce() );
					break;
				case ModifierType.Percing:
					bullet.AddEndModifiers( new Percing() );
					break;
				case ModifierType.Explosion:
					bullet.AddEndModifiers( new EndExplosion() );
					break;
				default:
					GunOutPut.AddModifier( outputs, mod );
					break;
			}
		}

		bullets.Add( bullet );

		foreach ( GunOutPut output in outputs )
			output.BulletOutPut( bullet, bullets );

		return bullets;
	}

	async Task TimerHit()
	{
		Broadcast_SetInvulnerability( true );

		await Task.DelaySeconds( State.TimeInvulnerability );

		Broadcast_SetInvulnerability( false );
	}

	public void OnCollisionStart( Collision collision )
	{
		if ( IsProxy )
			return;

		GameObject otherObj = collision.Other.Collider.GameObject;

		if ( otherObj.Tags.Has( "enemy" ) )
			gameManager.PlayerTakeDamageFromEnemy( this, otherObj );
	}

	public void Fire()
	{
		// The laser fires continuously from its own component while the button is held
		if ( State.HasLaser && laser.IsValid() )
		{
			laser.Fire();
			return;
		}

		if ( State.HasFlamethrower && flamethrower.IsValid() )
		{
			flamethrower.Fire();
			return;
		}

		if ( !CanShoot || nextShot > 0f )
			return;

		FireVolley();
	}

	void FireVolley()
	{
		const float maxShotsPerSecond = 20f;
		const float maxProjectilesPerSecond = 60f;

		List<BulletInfo> bullets = BuildVolley();
		float rateLimit = MathF.Min( maxShotsPerSecond, maxProjectilesPerSecond / bullets.Count );
		float rate = MathF.Min( State.FireRate, rateLimit );
		float remaining = nextShot;
		float damageScale = State.FireRate / rate;

		nextShot = 1f / rate + (remaining >= -Time.Delta ? remaining : 0f);

		playerPresentation.speedShoot = rate;
		playerPresentation.Shoot( gunPoint );

		foreach ( BulletInfo bullet in bullets )
		{
			BulletInfo info = bullet;
			GameObject projectile = poolManager.playerBullet.GetObject();
			PlayerBullet behaviour = projectile.GetComponent<PlayerBullet>();

			// Preserve DPS when the projectile budget limits the fire rate.
			info.damage *= damageScale;

			projectile.WorldPosition = gunPoint.WorldPosition;
			behaviour.InitBall( info, gameManager );
			behaviour.poolManager = poolManager;
		}
	}

	public void SetDead( bool permanent = false )
	{
		playerPresentation.DeadTint( permanent );

		Tags.Add( "invulnerability" );

		canShoot = false;
	}


	#region RPC Broadcast

	[Rpc.Broadcast]
	public void Broadcast_RefreshHealth( float hp, float maxHp )
	{
		playerUI?.SetHealth( hp, maxHp );
	}

	[Rpc.Broadcast]
	public void Broadcast_AddExperience( int amount )
	{
		bool levelUp = State.AddExperience( amount );

		if ( levelUp && !IsProxy )
			State.AddLevelGained();

		playerUI.ShowExperienceNotification( levelUp );
	}

	[Rpc.Broadcast]
	public void Broadcast_ShowLifeUP()
	{
		//bool levelUp = State.AddExperience( amount );

		playerUI.ShowLifeNotification();
	}


	[Rpc.Broadcast]
	public void Broadcast_Revive( float hp, float maxHp )
	{
		canShoot = true;
		nextShot = 0f;
		Tags.Remove( "invulnerability" );

		playerPresentation.ResetTint();

		playerUI?.SetHealth( hp, maxHp );
	}

	[Rpc.Broadcast]
	public void Broadcast_FullReset( Vector3 spawnPosition )
	{
		canShoot = true;
		nextShot = 0f;
		Tags.Remove( "invulnerability" );

		playerPresentation.ResetTint();

		if ( !IsProxy )
		{
			WorldPosition = spawnPosition;

			Rigidbody body = Components.Get<Rigidbody>();

			if ( body != null )
			{
				body.Velocity = Vector3.Zero;
				body.AngularVelocity = Vector3.Zero;
			}

			playerUI?.SetHealth( State.SpawnMaxHp, State.SpawnMaxHp );

			if ( gameManager?.StartZonePoint != null )
				playerUI?.ShowArrowToWorldPosition( gameManager.StartZonePoint.WorldPosition );
		}
	}

	[Rpc.Broadcast]
	public void Broadcast_SetInvulnerability( bool mode, bool dash = false )
	{
		if ( !isDead )
		{
			playerPresentation.InvulnerabilityTint( mode, dash );
			isInvulnerable = mode;

			if ( mode )
			{
				Tags.Add( "invulnerability" );
			}
			else
			{
				Tags.Remove( "invulnerability" );
			}
		}
	}

	[Rpc.Broadcast]
	public void Broadcast_SetDead( bool permanent )
	{
		SetDead( permanent );

		if ( !IsProxy )
			State.AddDeath();
	}

	#endregion

	#region Server methods

	public void Server_TakeHit( float amount )
	{
		if ( !Networking.IsHost )
			return;

		if ( isDead || isInvulnerable )
			return;

		State.Hp = MathF.Max( 0f, State.Hp - amount );
		Broadcast_RefreshHealth( State.Hp, State.MaxHp );

		if ( State.Hp <= 0f )
		{
			Server_Die();
		}
		else
		{
			Broadcast_SetInvulnerability( true );
			_ = TimerHit();
		}
	}
	public void Server_Die()
	{
		if ( !Networking.IsHost )
			return;

		if ( isDead )
			return;

		isDead = true;
		State.Hp = 0f;

		State.LoseLife();
		State.LoseHalfLevels();

		isPermanentlyDead = State.Lives <= 0;
		mustDevilPact = !isPermanentlyDead;

		Broadcast_SetDead( isPermanentlyDead );
		Broadcast_RefreshHealth( State.Hp, State.MaxHp );

		gameManager?.Server_OnPlayerDied( this );
	}

	public void Server_Revive()
	{
		if ( !Networking.IsHost )
			return;

		if ( isPermanentlyDead )
			return;

		isDead = false;
		isInvulnerable = false;
		State.Hp = State.MaxHp;

		Broadcast_Revive( State.Hp, State.MaxHp );
	}

	public void Server_FullReset( Vector3 spawnPosition )
	{
		if ( !Networking.IsHost )
			return;

		isDead = false;
		isPermanentlyDead = false;
		mustDevilPact = false;
		isInvulnerable = false;
		isInStartZone = false;

		State.Broadcast_ResetAll();
		Broadcast_FullReset( spawnPosition );
	}
	#endregion
}
