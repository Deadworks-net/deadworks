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
/// movement, abilities and modifiers. Writing them yourself wouldn't stick, so <see cref="Override(string, float, int, Duration?)"/>
/// replaces the value the graph reads instead, until you remove it. Players see the result with no client mod.
/// </para>
/// <para>
/// An override can only reach animations the graph already has. An ID state can also need other parameters to agree:
/// <c>hero_state</c> = <c>"flame_dash"</c> only shows while the hero moves, exactly as with the real ability.
/// Every hero runs the same graph, so <see cref="HeroAnimParameters"/> lists its parameters.
/// </para>
/// </remarks>
/// <example>
/// Hold a hero in a crouch for 3 seconds, and give Infernus the flame dash pose until removed:
/// <code>
/// var graph = pawn.AnimGraph!;
/// graph.Override(HeroAnimParameters.CrouchFraction, 1f, duration: 3.Seconds());
/// var dash = graph.Override(HeroAnimParameters.HeroState, "flame_dash");
/// // ...
/// dash.Remove();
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

	/// <summary>The parameter with this name, or null if the graph has none.</summary>
	public AnimParameter? Find(string name) {
		var table = Table;
		int index = table?.IndexOf(name) ?? -1;
		return index >= 0 ? new AnimParameter(this, name, table!.Types[index]) : null;
	}

	/// <summary>The parameter with this name.</summary>
	/// <exception cref="KeyNotFoundException">The graph has no such parameter.</exception>
	public AnimParameter this[string name]
		=> Find(name) ?? throw new KeyNotFoundException($"{Describe()} has no animation parameter '{name}'.");

	/// <summary>Every active override on this entity, from any plugin.</summary>
	public IReadOnlyList<AnimOverride> Overrides => AnimOverrides.On(Entity);

	/// <summary>The value the graph reads: the winning override's if one applies, else the game's.</summary>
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
	/// <param name="name">A <see cref="AnimParameterType.Float"/> parameter.</param>
	/// <param name="value">The value.</param>
	/// <param name="priority">Beats your and other plugins' overrides of the same parameter with a lower priority.</param>
	/// <param name="duration">Removes it after this long. Null keeps it until you remove it.</param>
	/// <returns>The override. Keep it to change its value or remove it.</returns>
	/// <exception cref="KeyNotFoundException">The graph has no such parameter.</exception>
	/// <exception cref="ArgumentException">The parameter holds another type.</exception>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride<float> Override(string name, float value, int priority = 0, Duration? duration = null)
		=> Add(name, AnimParameterType.Float, value, priority, duration, Assembly.GetCallingAssembly());

	/// <summary>Makes the graph read <paramref name="value"/> for a parameter instead of the game's value.</summary>
	/// <param name="name">A <see cref="AnimParameterType.Bool"/> parameter.</param>
	/// <param name="value">The value.</param>
	/// <param name="priority">Beats your and other plugins' overrides of the same parameter with a lower priority.</param>
	/// <param name="duration">Removes it after this long. Null keeps it until you remove it.</param>
	/// <returns>The override. Keep it to change its value or remove it.</returns>
	/// <exception cref="KeyNotFoundException">The graph has no such parameter.</exception>
	/// <exception cref="ArgumentException">The parameter holds another type.</exception>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride<bool> Override(string name, bool value, int priority = 0, Duration? duration = null)
		=> Add(name, AnimParameterType.Bool, value, priority, duration, Assembly.GetCallingAssembly());

	/// <summary>Makes the graph read <paramref name="value"/> for a parameter instead of the game's value.</summary>
	/// <param name="name">An <see cref="AnimParameterType.Id"/> parameter. <see cref="AnimParameter.KnownValues"/> lists what the graph checks for.</param>
	/// <param name="value">The ID, or <c>""</c> for none.</param>
	/// <param name="priority">Beats your and other plugins' overrides of the same parameter with a lower priority.</param>
	/// <param name="duration">Removes it after this long. Null keeps it until you remove it.</param>
	/// <returns>The override. Keep it to change its value or remove it.</returns>
	/// <exception cref="KeyNotFoundException">The graph has no such parameter.</exception>
	/// <exception cref="ArgumentException">The parameter holds another type.</exception>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride<string> Override(string name, string value, int priority = 0, Duration? duration = null)
		=> Add(name, AnimParameterType.Id, value ?? "", priority, duration, Assembly.GetCallingAssembly());

	/// <summary>Makes the graph read <paramref name="value"/> for a parameter instead of the game's value.</summary>
	/// <param name="name">A <see cref="AnimParameterType.Vector"/> parameter.</param>
	/// <param name="value">The value.</param>
	/// <param name="priority">Beats your and other plugins' overrides of the same parameter with a lower priority.</param>
	/// <param name="duration">Removes it after this long. Null keeps it until you remove it.</param>
	/// <returns>The override. Keep it to change its value or remove it.</returns>
	/// <exception cref="KeyNotFoundException">The graph has no such parameter.</exception>
	/// <exception cref="ArgumentException">The parameter holds another type.</exception>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride<Vector3> Override(string name, Vector3 value, int priority = 0, Duration? duration = null)
		=> Add(name, AnimParameterType.Vector, value, priority, duration, Assembly.GetCallingAssembly());

	/// <summary>Removes the overrides your plugin put on this entity.</summary>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public void ClearOverrides() {
		var owner = AssemblyLoadContext.GetLoadContext(Assembly.GetCallingAssembly());
		foreach (var animOverride in Overrides)
			if (animOverride.Owner == owner)
				animOverride.Remove();
	}

	/// <summary>The entity and variation, for logs.</summary>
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

	internal AnimOverride<T> Add<T>(string name, AnimParameterType type, T value, int priority, Duration? duration, Assembly caller) {
		var table = Table ?? throw new InvalidOperationException($"{Describe()} has no animation graph.");
		int index = table.IndexOf(name);
		if (index < 0)
			throw new KeyNotFoundException($"{Describe()} has no animation parameter '{name}'.");
		if (table.Types[index] != type)
			throw new ArgumentException($"'{name}' is a {table.Types[index]} parameter, so it can't take a {type} value.", nameof(name));
		var animOverride = new AnimOverride<T>(Entity, name, type, value, priority, AnimOverrides.ExpireTick(duration),
			AssemblyLoadContext.GetLoadContext(caller));
		AnimOverrides.Add(animOverride);
		return animOverride;
	}

	private string Describe() => $"{Entity.Classname} #{Entity.EntityIndex}";
}
