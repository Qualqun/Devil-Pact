using Sandbox;
using System;

/// <summary>
/// A hold-to-fire weapon with a heat gauge, as the HUD reads it.
/// </summary>
public interface IHeatWeapon
{
	bool IsFiring { get; }
	float Charge { get; }
	bool Overheated { get; }
}

/// <summary>
/// Firing drains the gauge, releasing refills it after a short delay.
/// Draining it completely overheats the weapon, which then stays locked until the gauge is full again.
/// </summary>
public sealed class HeatGauge
{
	public float DrainTime = 3f;
	public float RefillTime = 2f;
	public float RefillDelay = 0.3f;

	public float Charge { get; private set; } = 1f;
	public bool Overheated { get; private set; }

	TimeSince sinceFired;

	/// <summary>
	/// Call every frame with whether the trigger is held. Returns whether the weapon really fires this frame.
	/// </summary>
	public bool Update( bool firing )
	{
		if ( firing && !Overheated )
		{
			sinceFired = 0f;
			Charge = MathF.Max( 0f, Charge - Time.Delta / DrainTime );

			if ( Charge > 0f )
				return true;

			Overheated = true;
			return false;
		}

		if ( sinceFired > RefillDelay )
		{
			Charge = MathF.Min( 1f, Charge + Time.Delta / RefillTime );

			if ( Charge >= 1f )
				Overheated = false;
		}

		return false;
	}
}
