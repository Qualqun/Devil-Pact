using Sandbox;
using System;
using System.Linq;

public sealed class EnemySpawner : Component
{
	[Property, Group( "Settings" )] public int baseNbEnemy { get; set; } = 5;
	[Property, Group( "Settings" )] public int bossSpawnRound { get; set; } = 5;

	[Property, Group( "Settings" )] public float factorEnemyPerRound { get; set; } = 1.1f;
	[Property, Group( "Settings" )] public float ExtraPlayerFactor { get; set; } = 0.75f;
	[Property, Group( "Settings" )] public float rangeSpawnAirEnemies { get; set; } = 1000f;
	[Property, Group( "Settings" )] public float hightSpawnAirEnemies { get; set; } = 200f;

	[Property, Group( "List Refs" )] public List<GameObject> enemiesPrefabs { get; set; }
	[Property, Group( "List Refs" )] public List<GameObject> bossPrefabs { get; set; }
	[Property, Group( "List Refs" )] public GameObject spawnPoints { get; set; }

	[Property, Group( "Debug" ), Order( 100 )] bool showGizmo = false;

	public GameManager gameManager { get; set; }
	public int NbEnemyThisRound { get; private set; }
	public int SpawnedThisRound { get; private set; }
	public int EnemiesLeftToSpawn => NbEnemyThisRound - SpawnedThisRound;

	int playerCount;
	float duration;

	public bool IsBossRound => gameManager.GameState.CurrentRound % Math.Max( 1, bossSpawnRound ) == 0;

	public void StartRound( float seconds )
	{
		var state = gameManager.GameState;
		int round = state.CurrentRound;
		int encounter = round / Math.Max( 1, bossSpawnRound );

		playerCount = Math.Max( 1, state.Players.Count( p => p.IsValid() && !p.isPermanentlyDead ) );
		duration = seconds;
		SpawnedThisRound = 0;

		if ( IsBossRound )
		{
			if ( bossPrefabs == null || bossPrefabs.Count == 0 || spawnPoints == null || spawnPoints.Children.Count == 0 )
			{
				NbEnemyThisRound = 0;
				return;
			}

			NbEnemyThisRound = Math.Min( encounter, Math.Min( playerCount, 4 ) );

			for ( int i = 0; i < NbEnemyThisRound; i++ )
			{
				SpawnBoss( encounter, i );
				SpawnedThisRound++;
			}

			return;
		}

		double teamFactor = 1d + ExtraPlayerFactor * (playerCount - 1);
		double count = baseNbEnemy * (duration / Math.Max( 1f, gameManager.TimePerRound )) * Math.Pow( factorEnemyPerRound, round - 1 ) * teamFactor;

		NbEnemyThisRound = Math.Max( 1, (int)Math.Round( count, MidpointRounding.AwayFromZero ) );
		SpawnDueEnemies( duration );
	}

	public void SpawnDueEnemies( float remaining )
	{
		// Use the same clock as the round, including any spawns due on its final tick.
		float elapsed = duration - remaining;

		while ( SpawnedThisRound < NbEnemyThisRound && SpawnedThisRound * duration <= elapsed * NbEnemyThisRound )
		{
			SpawnEnemy();
			SpawnedThisRound++;
		}
	}

	static bool MatchesRoll( BaseEnemyBehaviour enemy, int round, int roll )
	{
		int melee = round == 1 ? 60 : round == 2 ? 50 : 40;

		if ( roll <= melee ) return enemy is MeleeEnemy;
		if ( round == 1 || roll <= melee + 30 ) return enemy is PistolEnemy;
		if ( round == 2 || roll <= 90 ) return enemy is DroneEnemy;

		return enemy is SniperEnemy;
	}

	void SpawnEnemy()
	{
		if ( enemiesPrefabs == null || enemiesPrefabs.Count == 0 ) return;
		if ( spawnPoints == null || spawnPoints.Children.Count == 0 ) return;

		int round = gameManager.GameState.CurrentRound;
		int roll = Game.Random.Int( 1, 100 );
		GameObject enemyPrefab = enemiesPrefabs.FirstOrDefault( p => MatchesRoll( p.GetComponent<BaseEnemyBehaviour>(), round, roll ) )
			?? enemiesPrefabs[Game.Random.Int( enemiesPrefabs.Count - 1 )];

		SpawnType spawnType = enemyPrefab.GetComponent<BaseEnemyBehaviour>().spawnType;
		GameObject enemy = enemyPrefab.Clone( GetSpawnPosition( spawnType ) );

		BaseEnemyBehaviour enemyBehaviour = enemy.GetComponent<BaseEnemyBehaviour>();

		enemy.NetworkSpawn();

		enemyBehaviour.gameManager = gameManager;

		enemyBehaviour.SetPlayers( gameManager.GameState.Players );
		enemyBehaviour.InitEnemy( gameManager.GameState.CurrentRound );

		gameManager.GameState.Server_AddEnemy( enemy );
	}

	void SpawnBoss( int encounter, int index )
	{
		int bossType = Game.Random.Int( bossPrefabs.Count - 1 );

		GameObject bossPrefab = bossPrefabs[bossType];

		SpawnType spawnType = bossPrefab.GetComponent<BaseEnemyBehaviour>().spawnType;
		GameObject boss = bossPrefab.Clone( GetSpawnPosition( spawnType ) );

		BaseEnemyBehaviour bossBehaviour = boss.GetComponent<BaseEnemyBehaviour>();

		if ( bossBehaviour is MainBoss mainBoss )
			mainBoss.SetEncounter( encounter, index, playerCount, NbEnemyThisRound );

		boss.NetworkSpawn();

		bossBehaviour.gameManager = gameManager;

		bossBehaviour.SetPlayers( gameManager.GameState.Players );
		bossBehaviour.InitEnemy( gameManager.GameState.CurrentRound );

		gameManager.GameState.Server_AddEnemy( boss );
	}


	Vector3 GetSpawnPosition( SpawnType type )
	{
		switch ( type )
		{
			case SpawnType.Doors:
				return DoorSpawnPoint();

			case SpawnType.Air:
				return AirSpawnPoint();

			default:
				break;
		}

		return Vector3.Zero;
	}

	Vector3 DoorSpawnPoint()
	{
		int spawnPoint = Game.Random.Int( spawnPoints.Children.Count - 1 );
		Vector3 position = spawnPoints.Children[spawnPoint].WorldPosition;
		return position;
	}

	Vector3 AirSpawnPoint()
	{
		int iterationsNB = 0; // security

		while ( iterationsNB < 100000 )
		{
			Vector3 randGroundPosition = Game.Random.VectorInSphere( rangeSpawnAirEnemies ).WithZ( 0 );
			List<SceneTraceResult> results = Scene.Trace.Sphere( MathX.MeterToInch( 1f ), randGroundPosition, randGroundPosition ).RunAll().ToList();

			if ( results.Count > 0 )
			{
				bool isOnlyGround = true;

				foreach ( SceneTraceResult result in results )
				{
					if ( !result.HasTag( "ground" ) )
					{
						isOnlyGround = false;
						break;
					}
				}

				if ( isOnlyGround )
				{
					return randGroundPosition.WithZ( hightSpawnAirEnemies );
				}
			}

			iterationsNB++;
		}

		return Vector3.Zero;
	}

	protected override void DrawGizmos()
	{
		if ( showGizmo )
		{
			base.DrawGizmos();

			Gizmo.Transform = global::Transform.Zero;
			Gizmo.Draw.Color = Color.Yellow;
			Gizmo.Draw.LineSphere( WorldPosition, rangeSpawnAirEnemies );
			Gizmo.Draw.LineSphere( WorldPosition + Vector3.Up * hightSpawnAirEnemies, MathX.MeterToInch( 1f ) );
		}
	}
}
