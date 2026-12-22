using System.Globalization;
using System.Numerics;
using DeadworksManaged.Api;

namespace AnimGraphPlugin;

/// <summary>Poses your hero through its animation graph. Everyone sees it, with no client mod.</summary>
public class AnimGraphPlugin : DeadworksPluginBase
{
	public override string Name => "AnimGraph Example";

	private readonly Dictionary<int, AnimOverride<float>> _crouches = new();
	private readonly Dictionary<int, (AnimOverride<bool> On, AnimOverride<Vector3> Target)> _looks = new();
	private readonly Dictionary<(int, string), AnimOverride> _poses = new();

	// Overrides end by themselves when the plugin unloads, so there's nothing to clean up.
	public override void OnLoad(bool isReload) { }
	public override void OnUnload() { }

	[Command("crouch", Description = "Crouch, or stand back up")]
	public void CmdCrouch(CCitadelPlayerController caller)
	{
		if (Graph(caller) is not { } graph) return;
		if (_crouches.Remove(caller.Slot, out var crouch) && crouch.IsActive)
		{
			crouch.Remove();
			return;
		}
		_crouches[caller.Slot] = graph.Override(HeroAnimParameters.CrouchFraction, 1f);
	}

	[Command("dash", Description = "Infernus: hold the flame dash pose for 5 seconds (shows while moving)")]
	public void CmdDash(CCitadelPlayerController caller)
	{
		if (Graph(caller) is not { } graph) return;
		if (!graph[HeroAnimParameters.HeroState].KnownValues.Contains("flame_dash"))
		{
			Chat.PrintToChat(caller, $"Your hero ({graph.Variation}) has no flame dash pose.");
			return;
		}
		graph.Override(HeroAnimParameters.HeroState, "flame_dash", duration: 5.Seconds());
	}

	[Command("lookat", Description = "Keep looking at the nearest other hero, or stop")]
	public void CmdLookAt(CCitadelPlayerController caller)
	{
		if (Graph(caller) is not { } graph) return;
		if (_looks.Remove(caller.Slot, out var look))
		{
			look.On.Remove();
			look.Target.Remove();
			return;
		}
		// OnGameFrame aims it every tick.
		_looks[caller.Slot] = (graph.Override(HeroAnimParameters.HasLookTarget, true), graph.Override(HeroAnimParameters.LookTarget, Vector3.Zero));
	}

	[Command("pose", Description = "Override any animation parameter: /pose <name> [value|clear]")]
	public void CmdPose(CCitadelPlayerController caller, string name, string? value = null)
	{
		if (Graph(caller) is not { } graph) return;
		if (graph.Find(name) is not { } parameter)
		{
			Chat.PrintToChat(caller, $"No parameter '{name}'. Try /poses.");
			return;
		}

		if (value == null)
		{
			string known = parameter.KnownValues.Count > 0 ? $", known: {string.Join(", ", parameter.KnownValues)}" : "";
			Chat.PrintToChat(caller, $"{parameter}{known}");
			return;
		}

		if (_poses.Remove((caller.Slot, name), out var previous))
			previous.Remove();
		if (value == "clear")
			return;

		try
		{
			_poses[(caller.Slot, name)] = parameter.Type switch
			{
				AnimParameterType.Float => parameter.Override(float.Parse(value, CultureInfo.InvariantCulture)),
				AnimParameterType.Bool => parameter.Override(value is "1" or "true"),
				AnimParameterType.Id => parameter.Override(value),
				AnimParameterType.Vector => parameter.Override(ParseVector(value)),
				_ => throw new FormatException($"{parameter.Type} parameters can't be overridden."),
			};
		}
		catch (FormatException e)
		{
			Chat.PrintToChat(caller, e.Message);
		}
	}

	[Command("poses", Description = "Print your hero's animation parameters to the console")]
	public void CmdPoses(CCitadelPlayerController caller)
	{
		if (Graph(caller) is not { } graph) return;
		caller.PrintToConsole($"{graph}:");
		foreach (var parameter in graph.Parameters)
			caller.PrintToConsole($"  {parameter}{(parameter.ActiveOverride != null ? "  (overridden)" : "")}");
	}

	public override void OnGameFrame(bool simulating, bool firstTick, bool lastTick)
	{
		if (!simulating) return;
		foreach (var (slot, look) in _looks.ToList())
		{
			var pawn = Players.FromSlot(slot)?.GetHeroPawn();
			if (pawn == null || !look.Target.IsActive)
			{
				_looks.Remove(slot);
				continue;
			}
			var nearest = Players.GetAllPawns()
				.Where(other => other.EntityIndex != pawn.EntityIndex && other.IsAlive)
				.MinBy(other => Vector3.DistanceSquared(other.Position, pawn.Position));
			if (nearest != null)
				look.Target.Value = ToLocal(pawn, nearest.Position + new Vector3(0, 0, 64));
		}
	}

	private static AnimGraph? Graph(CCitadelPlayerController caller)
	{
		var graph = caller.GetHeroPawn()?.AnimGraph;
		if (graph == null)
			Chat.PrintToChat(caller, "You need a hero first.");
		return graph;
	}

	// look_target is in the hero's local space: x forward, y left, z up.
	private static Vector3 ToLocal(CBaseEntity entity, Vector3 world)
	{
		var offset = world - entity.Position;
		float yaw = -entity.Rotation.Y * MathF.PI / 180;
		return new Vector3(
			offset.X * MathF.Cos(yaw) - offset.Y * MathF.Sin(yaw),
			offset.X * MathF.Sin(yaw) + offset.Y * MathF.Cos(yaw),
			offset.Z);
	}

	private static Vector3 ParseVector(string text)
	{
		var parts = text.Split(',');
		if (parts.Length != 3)
			throw new FormatException("A vector is x,y,z.");
		return new Vector3(
			float.Parse(parts[0], CultureInfo.InvariantCulture),
			float.Parse(parts[1], CultureInfo.InvariantCulture),
			float.Parse(parts[2], CultureInfo.InvariantCulture));
	}
}
