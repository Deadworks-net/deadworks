using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace DeadworksManaged.Api;

/// <summary>
/// The animation graph (AnimGraph2) that poses an entity, such as a hero. Get one from <see cref="CBaseEntity.AnimGraph"/>.
/// </summary>
/// <remarks>
/// <para>
/// The graph picks animations from named <see cref="Parameters"/> that the game sets every tick from the entity's
/// movement, abilities and modifiers, so a value you write is lost on the next tick. <see cref="Override{T}(AnimParam{T}, T, int, Duration?)"/>
/// replaces the value the graph reads until you remove it. Players see the result with no client mod.
/// </para>
/// <para>
/// An override can only reach animations the graph already has. An ID state can also need other parameters to agree:
/// <c>hero_state</c> = <c>"flame_dash"</c> only shows while the hero moves, exactly as with the real ability.
/// Every hero runs the same graph, so <see cref="HeroAnimParameters"/> lists its parameters.
/// </para>
/// </remarks>
/// <example>
/// Crouch for 3 seconds, look at another hero until told otherwise, and animate at half speed:
/// <code>
/// var graph = pawn.AnimGraph!;
/// graph.Override(HeroAnimParameters.CrouchFraction, 1f, duration: 3.Seconds());
/// var look = graph.LookAt(otherPawn);
/// graph.Override(HeroAnimParameters.TimeScale, 0.5f);
/// // ...
/// look.Remove();
/// </code>
/// </example>
public sealed unsafe class AnimGraph {
	internal AnimGraph(CBaseEntity entity) => Entity = entity;

	/// <summary>The entity this graph poses.</summary>
	public CBaseEntity Entity { get; }

	/// <summary>True while the entity exists and still runs an animation graph.</summary>
	public bool IsValid => Instance != 0;

	/// <summary>The variation of the graph the entity runs, such as <c>"inferno"</c> or <c>"abrams"</c> for heroes.</summary>
	public string Variation => Table?.Variation ?? "";

	/// <summary>Every parameter of the graph, in the graph's order.</summary>
	public IReadOnlyList<AnimParameter> Parameters {
		get {
			if (Table is not { } table)
				return [];
			var parameters = new AnimParameter[table.Names.Length];
			for (int i = 0; i < parameters.Length; i++)
				parameters[i] = new AnimParameter(this, table.Names[i], table.Types[i]);
			return parameters;
		}
	}

	/// <summary>Returns the parameter with this name, or null if the graph has none.</summary>
	public AnimParameter? Find(string name) {
		var table = Table;
		int index = table?.IndexOf(name) ?? -1;
		return index >= 0 ? new AnimParameter(this, name, table!.Types[index]) : null;
	}

	/// <inheritdoc cref="Find(string)"/>
	public AnimParameter? Find(AnimParam parameter) => Find(parameter.Name);

	/// <summary>The parameter with this name.</summary>
	/// <exception cref="KeyNotFoundException">The graph has no such parameter.</exception>
	public AnimParameter this[string name]
		=> Find(name) ?? throw new KeyNotFoundException($"{Describe()} has no animation parameter '{name}'.");

	/// <inheritdoc cref="this[string]"/>
	public AnimParameter this[AnimParam parameter] => this[parameter.Name];

	/// <summary>Every active override on this entity, from any plugin.</summary>
	public IReadOnlyList<AnimOverride> Overrides => AnimOverrides.On(Entity);

	/// <summary>Returns the value the graph reads: the winning override's if one applies, else the game's.</summary>
	/// <param name="parameter">The parameter.</param>
	/// <param name="ignoreOverrides">Read the game's own value.</param>
	/// <exception cref="KeyNotFoundException">The graph has no such parameter.</exception>
	/// <exception cref="ArgumentException">The parameter holds another type.</exception>
	public T Get<T>(AnimParam<T> parameter, bool ignoreOverrides = false) => (T)Read(parameter.Name, parameter.Type, ignoreOverrides)!;

	/// <summary>Returns the value the graph reads: the winning override's if one applies, else the game's.</summary>
	/// <param name="name">A <see cref="AnimParameterType.Float"/> parameter.</param>
	/// <param name="ignoreOverrides">Read the game's own value.</param>
	/// <exception cref="KeyNotFoundException">The graph has no such parameter.</exception>
	/// <exception cref="ArgumentException">The parameter holds another type.</exception>
	public float GetFloat(string name, bool ignoreOverrides = false) => (float)Read(name, AnimParameterType.Float, ignoreOverrides)!;

	/// <inheritdoc cref="GetFloat"/>
	/// <param name="name">A <see cref="AnimParameterType.Bool"/> parameter.</param>
	/// <param name="ignoreOverrides">Read the game's own value.</param>
	public bool GetBool(string name, bool ignoreOverrides = false) => (bool)Read(name, AnimParameterType.Bool, ignoreOverrides)!;

	/// <inheritdoc cref="GetFloat"/>
	/// <param name="name">An <see cref="AnimParameterType.Id"/> parameter. <c>""</c> means none.</param>
	/// <param name="ignoreOverrides">Read the game's own value.</param>
	public string GetId(string name, bool ignoreOverrides = false) => (string)Read(name, AnimParameterType.Id, ignoreOverrides)!;

	/// <inheritdoc cref="GetFloat"/>
	/// <param name="name">A <see cref="AnimParameterType.Vector"/> parameter.</param>
	/// <param name="ignoreOverrides">Read the game's own value.</param>
	public Vector3 GetVector(string name, bool ignoreOverrides = false) => (Vector3)Read(name, AnimParameterType.Vector, ignoreOverrides)!;

	/// <summary>Makes the graph read <paramref name="value"/> for a parameter instead of the game's value.</summary>
	/// <param name="parameter">The parameter.</param>
	/// <param name="value">The value. For an ID, <c>""</c> means none.</param>
	/// <param name="priority">Higher beats other overrides of the same parameter, from any plugin. On a tie, the newest wins.</param>
	/// <param name="duration">Removes it after this long. Null keeps it until you remove it.</param>
	/// <returns>The override. Keep it to change its value or remove it.</returns>
	/// <exception cref="KeyNotFoundException">The graph has no such parameter.</exception>
	/// <exception cref="ArgumentException">The parameter holds another type.</exception>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride<T> Override<T>(AnimParam<T> parameter, T value, int priority = 0, Duration? duration = null)
		=> Add(parameter.Name, parameter.Type, value, null, priority, duration, Assembly.GetCallingAssembly());

	/// <summary>
	/// Makes the graph read a value you compute, instead of the game's. <paramref name="value"/> runs once now and then
	/// every tick; if it throws, the override ends.
	/// </summary>
	/// <param name="parameter">The parameter.</param>
	/// <param name="value">Computes the value.</param>
	/// <param name="priority">Higher beats other overrides of the same parameter, from any plugin. On a tie, the newest wins.</param>
	/// <param name="duration">Removes it after this long. Null keeps it until you remove it.</param>
	/// <returns>The override. Setting its <see cref="AnimOverride{T}.Value"/> stops the computing.</returns>
	/// <exception cref="KeyNotFoundException">The graph has no such parameter.</exception>
	/// <exception cref="ArgumentException">The parameter holds another type.</exception>
	/// <example>
	/// Nod up and down for 4 seconds:
	/// <code>
	/// graph.Override(HeroAnimParameters.LookPitch, () => 30 * MathF.Sin(GlobalVars.TickCount * 0.2f), duration: 4.Seconds());
	/// </code>
	/// </example>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride<T> Override<T>(AnimParam<T> parameter, Func<T> value, int priority = 0, Duration? duration = null) {
		ArgumentNullException.ThrowIfNull(value);
		return Add(parameter.Name, parameter.Type, default!, value, priority, duration, Assembly.GetCallingAssembly());
	}

	/// <summary>Makes the graph read <paramref name="value"/> for a parameter instead of the game's value.</summary>
	/// <param name="name">A <see cref="AnimParameterType.Float"/> parameter.</param>
	/// <param name="value">The value.</param>
	/// <param name="priority">Higher beats other overrides of the same parameter, from any plugin. On a tie, the newest wins.</param>
	/// <param name="duration">Removes it after this long. Null keeps it until you remove it.</param>
	/// <returns>The override. Keep it to change its value or remove it.</returns>
	/// <exception cref="KeyNotFoundException">The graph has no such parameter.</exception>
	/// <exception cref="ArgumentException">The parameter holds another type.</exception>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride<float> Override(string name, float value, int priority = 0, Duration? duration = null)
		=> Add(name, AnimParameterType.Float, value, null, priority, duration, Assembly.GetCallingAssembly());

	/// <summary>Makes the graph read <paramref name="value"/> for a parameter instead of the game's value.</summary>
	/// <param name="name">A <see cref="AnimParameterType.Bool"/> parameter.</param>
	/// <param name="value">The value.</param>
	/// <param name="priority">Higher beats other overrides of the same parameter, from any plugin. On a tie, the newest wins.</param>
	/// <param name="duration">Removes it after this long. Null keeps it until you remove it.</param>
	/// <returns>The override. Keep it to change its value or remove it.</returns>
	/// <exception cref="KeyNotFoundException">The graph has no such parameter.</exception>
	/// <exception cref="ArgumentException">The parameter holds another type.</exception>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride<bool> Override(string name, bool value, int priority = 0, Duration? duration = null)
		=> Add(name, AnimParameterType.Bool, value, null, priority, duration, Assembly.GetCallingAssembly());

	/// <summary>Makes the graph read <paramref name="value"/> for a parameter instead of the game's value.</summary>
	/// <param name="name">An <see cref="AnimParameterType.Id"/> parameter. <see cref="AnimParameter.KnownValues"/> lists what the graph checks for.</param>
	/// <param name="value">The ID, or <c>""</c> for none.</param>
	/// <param name="priority">Higher beats other overrides of the same parameter, from any plugin. On a tie, the newest wins.</param>
	/// <param name="duration">Removes it after this long. Null keeps it until you remove it.</param>
	/// <returns>The override. Keep it to change its value or remove it.</returns>
	/// <exception cref="KeyNotFoundException">The graph has no such parameter.</exception>
	/// <exception cref="ArgumentException">The parameter holds another type.</exception>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride<string> Override(string name, string value, int priority = 0, Duration? duration = null)
		=> Add(name, AnimParameterType.Id, value ?? "", null, priority, duration, Assembly.GetCallingAssembly());

	/// <summary>Makes the graph read <paramref name="value"/> for a parameter instead of the game's value.</summary>
	/// <param name="name">A <see cref="AnimParameterType.Vector"/> parameter.</param>
	/// <param name="value">The value.</param>
	/// <param name="priority">Higher beats other overrides of the same parameter, from any plugin. On a tie, the newest wins.</param>
	/// <param name="duration">Removes it after this long. Null keeps it until you remove it.</param>
	/// <returns>The override. Keep it to change its value or remove it.</returns>
	/// <exception cref="KeyNotFoundException">The graph has no such parameter.</exception>
	/// <exception cref="ArgumentException">The parameter holds another type.</exception>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride<Vector3> Override(string name, Vector3 value, int priority = 0, Duration? duration = null)
		=> Add(name, AnimParameterType.Vector, value, null, priority, duration, Assembly.GetCallingAssembly());

	/// <summary>
	/// Turns a hero toward a point in the world, through <see cref="HeroAnimParameters.HasLookTarget"/> and
	/// <see cref="HeroAnimParameters.LookTarget"/>. It keeps facing the point as the hero moves and turns.
	/// </summary>
	/// <param name="point">Where to look, in world space.</param>
	/// <param name="priority">Higher beats other overrides of the same parameters, from any plugin. On a tie, the newest wins.</param>
	/// <param name="duration">Removes it after this long. Null keeps it until you remove it.</param>
	/// <returns>The override. Remove it to hand the look back to the game.</returns>
	/// <exception cref="KeyNotFoundException">The graph has no look target, as on a trooper.</exception>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride LookAt(Vector3 point, int priority = 0, Duration? duration = null)
		=> AddLook(() => ToLocal(Entity, point), priority, duration, Assembly.GetCallingAssembly());

	/// <summary>
	/// Turns a hero toward an entity and follows it until the entity is removed. Aims at a hero's eyes and at any other
	/// entity's origin. A player controller stands for its hero.
	/// </summary>
	/// <param name="target">What to look at.</param>
	/// <param name="offset">Added to the point looked at, in world space.</param>
	/// <param name="priority">Higher beats other overrides of the same parameters, from any plugin. On a tie, the newest wins.</param>
	/// <param name="duration">Removes it after this long. Null keeps it until you remove it or the target is removed.</param>
	/// <returns>The override. Remove it to hand the look back to the game.</returns>
	/// <exception cref="ArgumentException">The target no longer exists.</exception>
	/// <exception cref="KeyNotFoundException">The graph has no look target, as on a trooper.</exception>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride LookAt(CBaseEntity target, Vector3 offset = default, int priority = 0, Duration? duration = null) {
		ArgumentNullException.ThrowIfNull(target);
		if (LookPoint(target) is not { } start)
			throw new ArgumentException("The target no longer exists.", nameof(target));
		AnimOverride? look = null;
		var last = start + offset;
		look = AddLook(() => {
			if (LookPoint(target) is { } point)
				last = point + offset;
			else
				look?.Remove();
			return ToLocal(Entity, last);
		}, priority, duration, Assembly.GetCallingAssembly());
		return look;
	}

	/// <summary>Removes the overrides your plugin put on this entity.</summary>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public void ClearOverrides() {
		var owner = AssemblyLoadContext.GetLoadContext(Assembly.GetCallingAssembly());
		foreach (var animOverride in Overrides)
			if (animOverride.Owner == owner)
				animOverride.Remove();
	}

	/// <summary>Returns the entity and variation, for logs.</summary>
	public override string ToString() => $"AnimGraph({Describe()}, {Variation})";

	internal nint Instance {
		get {
			nint entity = Entity.Handle;
			return entity != 0 ? (nint)NativeInterop.AnimGraphGetInstance((void*)entity) : 0;
		}
	}

	internal AnimGraphTable? Table => AnimGraphTable.For(Instance);

	internal object? Read(string name, AnimParameterType expected, bool ignoreOverrides) {
		nint instance = Instance;
		var table = AnimGraphTable.For(instance) ?? throw new InvalidOperationException($"{Describe()} has no animation graph.");
		int index = table.IndexOf(name);
		if (index < 0)
			throw new KeyNotFoundException($"{Describe()} has no animation parameter '{name}'.");
		if (expected != AnimParameterType.Unknown && table.Types[index] != expected)
			throw new ArgumentException($"'{name}' is a {table.Types[index]} parameter, not {expected}.", nameof(name));
		if (!ignoreOverrides && AnimOverrides.Applied(Entity, name) is { } applied)
			return applied.BoxedValue;
		return AnimGraphTable.ReadGameValue(instance, index);
	}

	internal AnimOverride<T> Add<T>(string name, AnimParameterType type, T value, Func<T>? source, int priority, Duration? duration, Assembly caller) {
		var table = Table ?? throw new InvalidOperationException($"{Describe()} has no animation graph.");
		int index = table.IndexOf(name);
		if (index < 0)
			throw new KeyNotFoundException($"{Describe()} has no animation parameter '{name}'.");
		if (table.Types[index] != type)
			throw new ArgumentException($"'{name}' is a {table.Types[index]} parameter, so it can't take a {type} value.", nameof(name));
		if (source != null)
			value = source();
		if (value is null && typeof(T) == typeof(string))
			value = (T)(object)"";
		var animOverride = new AnimOverride<T>(Entity, name, type, value, source, priority, AnimOverrides.ExpireTick(duration),
			AssemblyLoadContext.GetLoadContext(caller));
		AnimOverrides.Add(animOverride);
		return animOverride;
	}

	private AnimOverride AddLook(Func<Vector3> local, int priority, Duration? duration, Assembly caller) {
		var on = Add(HeroAnimParameters.HasLookTarget.Name, AnimParameterType.Bool, true, null, priority, duration, caller);
		try {
			var target = Add(HeroAnimParameters.LookTarget.Name, AnimParameterType.Vector, default, local, priority, duration, caller);
			target.Linked = on;
			return target;
		} catch {
			on.Remove();
			throw;
		}
	}

	/// <summary>Where a look at this entity aims, or null once it's gone.</summary>
	private static Vector3? LookPoint(CBaseEntity target) {
		if (target is CCitadelPlayerController controller)
			return controller.IsValid && controller.GetHeroPawn() is { } hero ? hero.EyePosition : null;
		if (!target.IsValid)
			return null;
		return target is CCitadelPlayerPawn pawn ? pawn.EyePosition : target.Position;
	}

	/// <summary>A world point in the entity's local space (x forward, y left, z up), which is what look_target takes.</summary>
	internal static Vector3 ToLocal(CBaseEntity entity, Vector3 world) => ToLocal(entity.Position, entity.Rotation.Y, world);

	internal static Vector3 ToLocal(Vector3 origin, float yawDegrees, Vector3 world) {
		var offset = world - origin;
		float yaw = -yawDegrees * MathF.PI / 180;
		float cos = MathF.Cos(yaw), sin = MathF.Sin(yaw);
		return new Vector3(offset.X * cos - offset.Y * sin, offset.X * sin + offset.Y * cos, offset.Z);
	}

	private string Describe() => $"{Entity.Classname} #{Entity.EntityIndex}";
}
