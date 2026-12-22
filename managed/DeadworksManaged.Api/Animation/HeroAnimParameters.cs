using System.Numerics;

namespace DeadworksManaged.Api;

/// <summary>
/// Parameters of the animation graph every hero runs, for <see cref="AnimGraph"/>. Example IDs are Infernus';
/// <see cref="AnimParameter.KnownValues"/> lists the ones a hero's graph checks for. A game update can rename or drop
/// any of these: <see cref="AnimGraph.Parameters"/> lists what the running game has.
/// </summary>
public static class HeroAnimParameters {
	// --- States and actions (Id) ---

	/// <summary><c>hero_state</c>: a hero-specific pose an ability holds, such as <c>"flame_dash"</c>.</summary>
	public static readonly AnimParam<string> HeroState = new("hero_state");
	/// <summary><c>hero_action</c>: what the hero's weapon or ability is doing, such as <c>"selected"</c>, <c>"casting"</c> or <c>"channeling"</c>. Each hero's abilities add their own, such as <c>"flame_dash_casting"</c>.</summary>
	public static readonly AnimParam<string> HeroAction = new("hero_action");
	/// <summary><c>hero_action_source</c>: where <see cref="HeroAction"/> comes from, such as <c>"weapon"</c>, <c>"item"</c>, <c>"mantle"</c> or an ability's name.</summary>
	public static readonly AnimParam<string> HeroActionSource = new("hero_action_source");
	/// <summary><c>hero_action_is_instant</c>.</summary>
	public static readonly AnimParam<bool> HeroActionIsInstant = new("hero_action_is_instant");
	/// <summary><c>hero_action_is_alt_cast</c>.</summary>
	public static readonly AnimParam<bool> HeroActionIsAltCast = new("hero_action_is_alt_cast");
	/// <summary><c>base_state</c>: such as <c>"out_of_combat"</c>, <c>"aiming"</c>, <c>"shopping"</c>, <c>"zipline_boosted"</c> or <c>"wall_attach_left"</c>.</summary>
	public static readonly AnimParam<string> BaseState = new("base_state");
	/// <summary><c>base_action</c>: a move or reaction every hero has, such as <c>"ground_jump"</c>, <c>"Sliding"</c>, <c>"mantle_64"</c>, <c>"lifted"</c> or <c>"knockdown_small_start"</c>.</summary>
	public static readonly AnimParam<string> BaseAction = new("base_action");
	/// <summary><c>movement_type</c>: <c>"running"</c>, <c>"run_to_stop"</c>, <c>"in_air"</c>, or <c>""</c> standing.</summary>
	public static readonly AnimParam<string> MovementType = new("movement_type");
	/// <summary><c>emote</c>: such as <c>"emote_01"</c> or <c>"spicy_idle_01"</c>. An emote keeps playing after the override ends, so a short one starts it.</summary>
	public static readonly AnimParam<string> Emote = new("emote");
	/// <summary><c>flinch</c>: the hit reaction, <c>"back"</c>, <c>"left"</c> or <c>"right"</c>.</summary>
	public static readonly AnimParam<string> Flinch = new("flinch");
	/// <summary><c>shoot</c>: such as <c>"shoot_first"</c> or <c>"shoot_burst"</c>.</summary>
	public static readonly AnimParam<string> Shoot = new("shoot");
	/// <summary><c>reload_state</c>: <c>"Reloading"</c>, <c>"active_reload"</c>, or <c>""</c>.</summary>
	public static readonly AnimParam<string> ReloadState = new("reload_state");
	/// <summary><c>lean</c>: <c>"locolean"</c> or <c>"corner_lean"</c>.</summary>
	public static readonly AnimParam<string> Lean = new("lean");
	/// <summary><c>corner_lean</c>: such as <c>"lean_right"</c>.</summary>
	public static readonly AnimParam<string> CornerLean = new("corner_lean");
	/// <summary><c>muzzle</c>.</summary>
	public static readonly AnimParam<string> Muzzle = new("muzzle");
	/// <summary><c>environment</c>: such as <c>"hideout"</c>.</summary>
	public static readonly AnimParam<string> Environment = new("environment");
	/// <summary><c>aim_set</c>: the upper-body aim set, <c>"idle"</c>, <c>"RUN"</c>, <c>"crouch"</c>, <c>"crouch_run"</c>, <c>"in_air"</c> or <c>"slide"</c>.</summary>
	public static readonly AnimParam<string> AimSet = new("aim_set");
	/// <summary><c>camera_mode</c>: such as <c>"over_the_shoulder"</c>.</summary>
	public static readonly AnimParam<string> CameraMode = new("camera_mode");

	// --- Movement (Float) ---

	/// <summary><c>crouch_fraction</c>: 0 standing, 1 crouched.</summary>
	public static readonly AnimParam<float> CrouchFraction = new("crouch_fraction");
	/// <summary><c>forward_speed</c>: velocity along the hero's facing, in units per second.</summary>
	public static readonly AnimParam<float> ForwardSpeed = new("forward_speed");
	/// <summary><c>strafe_speed</c>: sideways velocity, in units per second; positive is left.</summary>
	public static readonly AnimParam<float> StrafeSpeed = new("strafe_speed");
	/// <summary><c>move_speed</c>: horizontal speed, in units per second.</summary>
	public static readonly AnimParam<float> MoveSpeed = new("move_speed");
	/// <summary><c>vertical_speed</c>.</summary>
	public static readonly AnimParam<float> VerticalSpeed = new("vertical_speed");
	/// <summary><c>turn_speed</c>.</summary>
	public static readonly AnimParam<float> TurnSpeed = new("turn_speed");
	/// <summary><c>direction_commitment</c>.</summary>
	public static readonly AnimParam<float> DirectionCommitment = new("direction_commitment");
	/// <summary><c>input_forward</c>.</summary>
	public static readonly AnimParam<float> InputForward = new("input_forward");
	/// <summary><c>input_right</c>.</summary>
	public static readonly AnimParam<float> InputRight = new("input_right");
	/// <summary><c>zipline_attach_blend</c>.</summary>
	public static readonly AnimParam<float> ZiplineAttachBlend = new("zipline_attach_blend");

	// --- Aim (Float, Bool, Vector) ---

	/// <summary><c>look_heading</c>: aim yaw relative to the body, in degrees; positive is left.</summary>
	public static readonly AnimParam<float> LookHeading = new("look_heading");
	/// <summary><c>look_pitch</c>: aim pitch, in degrees; positive is up.</summary>
	public static readonly AnimParam<float> LookPitch = new("look_pitch");
	/// <summary><c>look_heading_speed</c>.</summary>
	public static readonly AnimParam<float> LookHeadingSpeed = new("look_heading_speed");
	/// <summary><c>look_pitch_speed</c>.</summary>
	public static readonly AnimParam<float> LookPitchSpeed = new("look_pitch_speed");
	/// <summary><c>has_look_target</c>: turns the hero toward <see cref="LookTarget"/>.</summary>
	public static readonly AnimParam<bool> HasLookTarget = new("has_look_target");
	/// <summary><c>look_target</c>: where to look while <see cref="HasLookTarget"/> is true, in the hero's local space (x forward, y left, z up). Only its direction matters much.</summary>
	public static readonly AnimParam<Vector3> LookTarget = new("look_target");

	// --- Weapon (Float) ---

	/// <summary><c>reload_fraction</c>.</summary>
	public static readonly AnimParam<float> ReloadFraction = new("reload_fraction");
	/// <summary><c>reload_speed</c>: 1 by default.</summary>
	public static readonly AnimParam<float> ReloadSpeed = new("reload_speed");
	/// <summary><c>fire_rate_scale</c>: 1 by default.</summary>
	public static readonly AnimParam<float> FireRateScale = new("fire_rate_scale");
	/// <summary><c>ammo</c>.</summary>
	public static readonly AnimParam<float> Ammo = new("ammo");
	/// <summary><c>ammo_max</c>.</summary>
	public static readonly AnimParam<float> AmmoMax = new("ammo_max");
	/// <summary><c>ammo_fraction</c>.</summary>
	public static readonly AnimParam<float> AmmoFraction = new("ammo_fraction");

	// --- Timing and hero-specific (Float) ---

	/// <summary><c>time_scale</c>: the animation speed. 1 by default, 0.5 is half speed, 2 double, and 0 freezes the pose.</summary>
	public static readonly AnimParam<float> TimeScale = new("time_scale");
	/// <summary><c>fl_TimeScale</c>. Not the animation speed; that's <see cref="TimeScale"/>.</summary>
	public static readonly AnimParam<float> FlTimeScale = new("fl_TimeScale");
	/// <summary><c>random_seed</c>.</summary>
	public static readonly AnimParam<float> RandomSeed = new("random_seed");
	/// <summary><c>hero_float_1</c>: meaning depends on the hero.</summary>
	public static readonly AnimParam<float> HeroFloat1 = new("hero_float_1");
	/// <summary><c>hero_float_2</c>: meaning depends on the hero.</summary>
	public static readonly AnimParam<float> HeroFloat2 = new("hero_float_2");
	/// <summary><c>hero_float_3</c>: meaning depends on the hero.</summary>
	public static readonly AnimParam<float> HeroFloat3 = new("hero_float_3");
}
