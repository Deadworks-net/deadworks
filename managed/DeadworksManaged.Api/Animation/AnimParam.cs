using System.Numerics;

namespace DeadworksManaged.Api;

/// <summary>
/// A parameter's name and value type, usable on any graph that has it. <see cref="HeroAnimParameters"/> and
/// <see cref="TrooperAnimParameters"/> list the game's; the typed form is <see cref="AnimParam{T}"/>.
/// </summary>
public abstract class AnimParam {
	private protected AnimParam(string name, AnimParameterType type) {
		ArgumentException.ThrowIfNullOrEmpty(name);
		Name = name;
		Type = type;
	}

	/// <summary>The parameter's name in the graph, such as <c>"crouch_fraction"</c>.</summary>
	public string Name { get; }

	/// <summary>The kind of value it holds.</summary>
	public AnimParameterType Type { get; }

	/// <summary>Returns the name.</summary>
	public override string ToString() => Name;
}

/// <summary>
/// A parameter's name with its value type, so <see cref="AnimGraph.Get{T}(AnimParam{T}, bool)"/> and
/// <see cref="AnimGraph.Override{T}(AnimParam{T}, T, int, Duration?)"/> check the type at compile time.
/// </summary>
/// <typeparam name="T"><see cref="float"/>, <see cref="bool"/>, <see cref="string"/> (an ID) or <see cref="Vector3"/>.</typeparam>
/// <example>
/// <code>
/// static readonly AnimParam&lt;float&gt; Speed = new("run_speed");
/// float speed = trooper.AnimGraph!.Get(Speed);
/// </code>
/// </example>
public sealed class AnimParam<T> : AnimParam {
	/// <summary>Names a parameter holding a <typeparamref name="T"/>.</summary>
	/// <param name="name">The parameter's name in the graph.</param>
	/// <exception cref="NotSupportedException"><typeparamref name="T"/> isn't a type a graph parameter can hold.</exception>
	public AnimParam(string name) : base(name, TypeOf()) { }

	private static AnimParameterType TypeOf() {
		if (typeof(T) == typeof(float)) return AnimParameterType.Float;
		if (typeof(T) == typeof(bool)) return AnimParameterType.Bool;
		if (typeof(T) == typeof(string)) return AnimParameterType.Id;
		if (typeof(T) == typeof(Vector3)) return AnimParameterType.Vector;
		throw new NotSupportedException($"An animation parameter holds a float, bool, string or Vector3, not {typeof(T).Name}.");
	}
}
