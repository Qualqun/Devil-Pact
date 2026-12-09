using Sandbox;
using System;
using System.Collections.Generic;


public enum BonusType
{
	XP,
	LVL_UP,
}

public struct BonusInfo
{
	public BonusType type { get; set; }
	[Range( 0, 100 )] public int percent { get; set; }
	public Material matAssociate { get; set; }


}

public sealed class BonusBehaviour : Component, Component.ITriggerListener
{
	[Property] float speed { get; set; } = 20f;
	[Property] float levitateAmount { get; set; } = 20f;
	[Property] float levitateSpeed { get; set; } = 2f;
	[Property] public float AttractionSpeed { get; set; } = 500f;
	[Property] BonusInfo[] bonusRate { get; set; }

	[Property, Group( "Refs" )] ModelRenderer modelRenderer { get; set; }

	BonusInfo actualBonus { get; set; }

	public int amountExperience { get; set; } = 1;
	public float offset { get; set; } = 32f;
	public Vector3 center { get; set; }
	public float angle { get; set; }

	float timerLevitate;
	IReadOnlyList<PlayerBehaviour> players;
	bool collected;

	Vector3 OrbitOffset => Rotation.FromYaw( angle ) * (Vector3.Forward * offset)
		+ MathF.Sin( timerLevitate * levitateSpeed ) * levitateAmount * Vector3.Up;

	protected override void OnStart()
	{
		base.OnStart();

		timerLevitate = Game.Random.Float( -1f, 1f );

		if ( IsProxy )
		{
			Destroy();
		}
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();

		var target = FindAttractingPlayer();

		if ( target == null )
		{
			UpdateOrbit();
			return;
		}
		else
		{
			Vector3 toPlayer = target.WorldPosition - WorldPosition;
			float step = Math.Clamp( AttractionSpeed * Time.Delta, 0f, toPlayer.Length );

			WorldPosition += toPlayer.Normal * step;
			center = WorldPosition - OrbitOffset;
		}

		
	}

	PlayerBehaviour FindAttractingPlayer()
	{
		PlayerBehaviour nearest = null;
		float nearestDistance = float.PositiveInfinity;

		if ( players == null )
			return null;

		foreach ( var player in players )
		{
			if ( !player.IsValid() || player.isDead || !player.State.IsValid() )
				continue;

			float radius = player.State.AttractionRadius;
			float distance = WorldPosition.DistanceSquared( player.WorldPosition );

			if ( radius > 0f && distance <= radius * radius && distance < nearestDistance )
			{
				nearest = player;
				nearestDistance = distance;
			}
		}

		return nearest;
	}

	void UpdateOrbit()
	{
		angle += speed * Time.Delta;
		timerLevitate += Time.Delta;

		WorldPosition = center + OrbitOffset;
	}

	public void OnTriggerEnter( Collider other )
	{
		PlayerBehaviour player;

		if ( collected || !other.Tags.Has( "player" ) ) return;

		player = other.GetComponent<PlayerBehaviour>();

		if ( player.IsValid() && !player.isDead )
		{
			Connection owner = player.GameObject.Network.Owner;

			collected = true;

			using ( Rpc.FilterInclude( c => c == owner ) )
			{
				player.Broadcast_AddExperience( actualBonus.type == BonusType.XP ? amountExperience : 100 );
			}

			GameObject.Destroy();
		}
	}

	public void InitBonus( IReadOnlyList<PlayerBehaviour> activePlayers )
	{
		int random = Game.Random.Int( 1, 100 );

		players = activePlayers;

		foreach ( BonusInfo bonus in bonusRate )
		{
			if ( random <= bonus.percent )
			{
				actualBonus = bonus;

				modelRenderer.SetMaterial( bonus.matAssociate );

				return;
			}

			random -= bonus.percent;
		}

	}

}
