namespace DeadworksManaged.Api;

/// <summary>
/// Parameter names of the animation graph every hero runs, for <see cref="AnimGraph"/>. Example IDs are Infernus';
/// <see cref="AnimParameter.KnownValues"/> lists the ones a hero's graph checks for. A game update can rename or drop
/// any of these: <see cref="AnimGraph.Parameters"/> lists what the running game has.
/// </summary>
public static class HeroAnimParameters {
	// --- States and actions (Id) ---

	/// <summary>Id. A hero-specific pose an ability holds, such as <c>"flame_dash"</c>.</summary>
	public const string HeroState = "hero_state";
	/// <summary>Id. What the hero's weapon or ability is doing, such as <c>"selected"</c>, <c>"casting"</c> or <c>"channeling"</c>.</summary>
	public const string HeroAction = "hero_action";
	/// <summary>Id. Where <see cref="HeroAction"/> comes from: <c>"weapon"</c>, <c>"item"</c> or <c>"mantle"</c>.</summary>
	public const string HeroActionSource = "hero_action_source";
	/// <summary>Bool.</summary>
	public const string HeroActionIsInstant = "hero_action_is_instant";
	/// <summary>Bool.</summary>
	public const string HeroActionIsAltCast = "hero_action_is_alt_cast";
	/// <summary>Id. Such as <c>"out_of_combat"</c>, <c>"aiming"</c>, <c>"shopping"</c>, <c>"zipline_boosted"</c> or <c>"wall_attach_left"</c>.</summary>
	public const string BaseState = "base_state";
	/// <summary>Id. A move or reaction every hero has, such as <c>"ground_jump"</c>, <c>"Sliding"</c>, <c>"mantle_64"</c>, <c>"lifted"</c> or <c>"knockdown_small_start"</c>.</summary>
	public const string BaseAction = "base_action";
	/// <summary>Id. <c>"running"</c>, <c>"run_to_stop"</c>, <c>"in_air"</c>, or <c>""</c> standing.</summary>
	public const string MovementType = "movement_type";
	/// <summary>Id. Such as <c>"emote_01"</c> or <c>"cancel"</c>.</summary>
	public const string Emote = "emote";
	/// <summary>Id. Hit reaction: <c>"back"</c>, <c>"left"</c> or <c>"right"</c>.</summary>
	public const string Flinch = "flinch";
	/// <summary>Id. Such as <c>"shoot_first"</c> or <c>"shoot_burst"</c>.</summary>
	public const string Shoot = "shoot";
	/// <summary>Id. <c>"Reloading"</c>, <c>"active_reload"</c>, or <c>""</c>.</summary>
	public const string ReloadState = "reload_state";
	/// <summary>Id. <c>"locolean"</c> or <c>"corner_lean"</c>.</summary>
	public const string Lean = "lean";
	/// <summary>Id. Such as <c>"lean_right"</c>.</summary>
	public const string CornerLean = "corner_lean";
	/// <summary>Id.</summary>
	public const string Muzzle = "muzzle";
	/// <summary>Id. Such as <c>"hideout"</c>.</summary>
	public const string Environment = "environment";
	/// <summary>Id. Upper-body aim set: <c>"idle"</c>, <c>"RUN"</c>, <c>"crouch"</c>, <c>"crouch_run"</c>, <c>"in_air"</c> or <c>"slide"</c>.</summary>
	public const string AimSet = "aim_set";
	/// <summary>Id. Such as <c>"over_the_shoulder"</c>.</summary>
	public const string CameraMode = "camera_mode";

	// --- Movement (Float) ---

	/// <summary>Float. 0 standing, 1 crouched.</summary>
	public const string CrouchFraction = "crouch_fraction";
	/// <summary>Float. Velocity along the hero's facing, in units per second.</summary>
	public const string ForwardSpeed = "forward_speed";
	/// <summary>Float. Sideways velocity, in units per second; positive is left.</summary>
	public const string StrafeSpeed = "strafe_speed";
	/// <summary>Float. Horizontal speed, in units per second.</summary>
	public const string MoveSpeed = "move_speed";
	/// <summary>Float.</summary>
	public const string VerticalSpeed = "vertical_speed";
	/// <summary>Float.</summary>
	public const string TurnSpeed = "turn_speed";
	/// <summary>Float.</summary>
	public const string DirectionCommitment = "direction_commitment";
	/// <summary>Float.</summary>
	public const string InputForward = "input_forward";
	/// <summary>Float.</summary>
	public const string InputRight = "input_right";
	/// <summary>Float.</summary>
	public const string ZiplineAttachBlend = "zipline_attach_blend";

	// --- Aim (Float, Bool, Vector) ---

	/// <summary>Float. Aim yaw relative to the body, in degrees; positive is left.</summary>
	public const string LookHeading = "look_heading";
	/// <summary>Float. Aim pitch, in degrees; positive is up.</summary>
	public const string LookPitch = "look_pitch";
	/// <summary>Float.</summary>
	public const string LookHeadingSpeed = "look_heading_speed";
	/// <summary>Float.</summary>
	public const string LookPitchSpeed = "look_pitch_speed";
	/// <summary>Bool. Turns the hero toward <see cref="LookTarget"/>.</summary>
	public const string HasLookTarget = "has_look_target";
	/// <summary>Vector. Where to look while <see cref="HasLookTarget"/> is true, in the hero's local space (x forward, y left, z up). Only its direction matters much.</summary>
	public const string LookTarget = "look_target";

	// --- Weapon (Float) ---

	/// <summary>Float.</summary>
	public const string ReloadFraction = "reload_fraction";
	/// <summary>Float. 1 by default.</summary>
	public const string ReloadSpeed = "reload_speed";
	/// <summary>Float. 1 by default.</summary>
	public const string FireRateScale = "fire_rate_scale";
	/// <summary>Float.</summary>
	public const string Ammo = "ammo";
	/// <summary>Float.</summary>
	public const string AmmoMax = "ammo_max";
	/// <summary>Float.</summary>
	public const string AmmoFraction = "ammo_fraction";

	// --- Timing and hero-specific (Float) ---

	/// <summary>Float.</summary>
	public const string TimeScale = "time_scale";
	/// <summary>Float.</summary>
	public const string FlTimeScale = "fl_TimeScale";
	/// <summary>Float.</summary>
	public const string RandomSeed = "random_seed";
	/// <summary>Float. Meaning depends on the hero.</summary>
	public const string HeroFloat1 = "hero_float_1";
	/// <summary>Float. Meaning depends on the hero.</summary>
	public const string HeroFloat2 = "hero_float_2";
	/// <summary>Float. Meaning depends on the hero.</summary>
	public const string HeroFloat3 = "hero_float_3";
}
