using Sandbox;
using System;
using System.Threading;
using System.Threading.Tasks;

public sealed class EnemySpawner : Component
{
	[Property, Group( "Settings" )] public int baseNbEnemy { get; set; } = 10;
	[Property, Group( "Settings" )] public int bossSpawnRound { get; set; } = 5;

	[Property, Group( "Settings" )] public float factorEnemyPerRound { get; set; } = 1.4f;
	[Property, Group( "Settings" )] public float rangeSpawnAirEnemies { get; set; } = 1000f;
	[Property, Group( "Settings" )] public float hightSpawnAirEnemies { get; set; } = 200f;

	[Property, Group( "List Refs" )] public List<GameObject> enemiesPrefabs { get; set; }
	[Property, Group( "List Refs" )] public List<GameObject> bossPrefabs { get; set; }
	[Property, Group( "List Refs" )] public GameObject spawnPoints { get; set; }

	[Property, Group( "Debug" ), Order( 100 )] bool showGizmo = false;

	public GameManager gameManager { get; set; }
	public int NbEnemyThisRound => (int)(baseNbEnemy * MathF.Pow( factorEnemyPerRound, gameManager.GameState.CurrentRound - 1 ));


	public int SpawnedThisRound { get; private set; }
	int bossEncounter;
	public int EnemiesLeftToSpawn => Math.Max( 0, NbEnemyThisRound - SpawnedThisRound );


	public async Task RoundSpawner( CancellationToken token )
	{
		int nbEnemy = NbEnemyThisRound;
		float spawnDelay = gameManager.TimePerRound / nbEnemy;



		SpawnedThisRound = 0;

		if ( gameManager.GameState.CurrentRound == 1 )
			bossEncounter = 0;

		if ( gameManager.GameState.CurrentRound % bossSpawnRound == 0 )
		{
			int nbBoss = gameManager.GameState.CurrentRound / bossSpawnRound;

			if ( bossPrefabs == null || bossPrefabs.Count == 0 ) return;
			if ( spawnPoints == null || spawnPoints.Children.Count == 0 ) return;

			bossEncounter++;

			for(int i = 0; i < nbBoss; i++)
			{
				SpawnBoss();
			}

		}
		else
		{
			// Stop at the round's total so the "enemies remaining" count can include the ones still to come
			while ( !token.IsCancellationRequested && SpawnedThisRound < nbEnemy )
			{
				SpawnEnemy();
				SpawnedThisRound++;

				await Task.DelaySeconds( spawnDelay );
			}
		}


	}

	void SpawnEnemy()
	{
		if ( enemiesPrefabs == null || enemiesPrefabs.Count == 0 ) return;
		if ( spawnPoints == null || spawnPoints.Children.Count == 0 ) return;

		int enemyType = Game.Random.Int( enemiesPrefabs.Count - 1 );

		GameObject enemyPrefab = enemiesPrefabs[enemyType];

		SpawnType spawnType = enemyPrefab.GetComponent<BaseEnemyBehaviour>().spawnType;
		GameObject enemy = enemyPrefab.Clone( GetSpawnPosition( spawnType ) );

		BaseEnemyBehaviour enemyBehaviour = enemy.GetComponent<BaseEnemyBehaviour>();

		enemy.NetworkSpawn();

		enemyBehaviour.gameManager = gameManager;

		enemyBehaviour.SetPlayers( gameManager.GameState.Players );
		enemyBehaviour.InitEnemy( gameManager.GameState.CurrentRound );

		gameManager.GameState.Server_AddEnemy( enemy );
	}

	void SpawnBoss()
	{
		int bossType = Game.Random.Int( bossPrefabs.Count - 1 );

		GameObject bossPrefab = bossPrefabs[bossType];

		SpawnType spawnType = bossPrefab.GetComponent<BaseEnemyBehaviour>().spawnType;
		GameObject boss = bossPrefab.Clone( GetSpawnPosition( spawnType ) );

		BaseEnemyBehaviour bossBehaviour = boss.GetComponent<BaseEnemyBehaviour>();

		if ( bossBehaviour is MainBoss mainBoss )
			mainBoss.SetEncounter( bossEncounter );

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
