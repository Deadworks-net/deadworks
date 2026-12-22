namespace DeadworksManaged.Api;

/// <summary>
/// Parameters of the lane troopers' animation graph (variation <c>"default"</c>), for <see cref="AnimGraph"/>.
/// A game update can rename or drop any of these: <see cref="AnimGraph.Parameters"/> lists what the running game has.
/// </summary>
public static class TrooperAnimParameters {
	/// <summary>
	/// <c>trooper_action</c>: <c>"idle"</c>, <c>"RUN"</c>, <c>"JUMP"</c>, <c>"in_air"</c>, <c>"melee"</c>, <c>"range"</c>,
	/// <c>"hit_react"</c>, <c>"blocked"</c> or <c>"boss"</c>.
	/// </summary>
	public static readonly AnimParam<string> TrooperAction = new("trooper_action");
	/// <summary><c>run_speed</c>.</summary>
	public static readonly AnimParam<float> RunSpeed = new("run_speed");
	/// <summary><c>aim_pitch</c>.</summary>
	public static readonly AnimParam<float> AimPitch = new("aim_pitch");
	/// <summary><c>aim_yaw</c>.</summary>
	public static readonly AnimParam<float> AimYaw = new("aim_yaw");
	/// <summary><c>attack</c>.</summary>
	public static readonly AnimParam<bool> Attack = new("attack");
	/// <summary><c>flinch</c>.</summary>
	public static readonly AnimParam<string> Flinch = new("flinch");
	/// <summary><c>pivot</c>: <c>"left"</c> or <c>"right"</c>.</summary>
	public static readonly AnimParam<string> Pivot = new("pivot");
	/// <summary><c>jumped</c>.</summary>
	public static readonly AnimParam<bool> Jumped = new("jumped");
	/// <summary><c>landed</c>.</summary>
	public static readonly AnimParam<bool> Landed = new("landed");
	/// <summary><c>in_air_forced</c>.</summary>
	public static readonly AnimParam<bool> InAirForced = new("in_air_forced");
	/// <summary><c>movement_blocked_id</c>: <c>"01"</c> or <c>"02"</c>.</summary>
	public static readonly AnimParam<string> MovementBlockedId = new("movement_blocked_id");
	/// <summary><c>random_seed</c>.</summary>
	public static readonly AnimParam<float> RandomSeed = new("random_seed");
}
