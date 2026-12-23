using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace DeadworksManaged.Api;

/// <summary>One named input of an <see cref="AnimGraph"/>. Get them from <see cref="AnimGraph.Parameters"/> or <see cref="AnimGraph.Find(string)"/>.</summary>
public sealed class AnimParameter {
	internal AnimParameter(AnimGraph graph, string name, AnimParameterType type) {
		Graph = graph;
		Name = name;
		Type = type;
	}

	/// <summary>The graph it belongs to.</summary>
	public AnimGraph Graph { get; }

	/// <summary>Its name, such as <c>"crouch_fraction"</c>.</summary>
	public string Name { get; }

	/// <summary>The kind of value it holds.</summary>
	public AnimParameterType Type { get; }

	/// <summary>
	/// The value the graph reads: the winning override's if one applies, else the game's. A <see cref="bool"/>,
	/// <see cref="string"/>, <see cref="float"/> or <see cref="Vector3"/> by <see cref="Type"/>; null for a target.
	/// </summary>
	public object? Value => Graph.Read(Name, Type, ignoreOverrides: false);

	/// <summary>The value the game set, ignoring overrides. Same types as <see cref="Value"/>.</summary>
	public object? GameValue => Graph.Read(Name, Type, ignoreOverrides: true);

	/// <summary>
	/// For an <see cref="AnimParameterType.Id"/> parameter, every ID the graph compares it against, sorted. The game
	/// can set others, but only these change the pose. Empty for other types.
	/// </summary>
	public IReadOnlyList<string> KnownValues {
		get {
			nint instance = Graph.Instance;
			var table = AnimGraphTable.For(instance);
			int index = table?.IndexOf(Name) ?? -1;
			return index >= 0 ? table!.KnownValues(instance, index) : [];
		}
	}

	/// <summary>The override that wins for this parameter, or null if the game's value applies.</summary>
	public AnimOverride? ActiveOverride => AnimOverrides.Applied(Graph.Entity, Name);

	/// <inheritdoc cref="AnimGraph.Override(string, float, int, Duration?)"/>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride<float> Override(float value, int priority = 0, Duration? duration = null)
		=> Graph.Add(Name, AnimParameterType.Float, value, null, priority, duration, Assembly.GetCallingAssembly());

	/// <inheritdoc cref="AnimGraph.Override(string, bool, int, Duration?)"/>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride<bool> Override(bool value, int priority = 0, Duration? duration = null)
		=> Graph.Add(Name, AnimParameterType.Bool, value, null, priority, duration, Assembly.GetCallingAssembly());

	/// <inheritdoc cref="AnimGraph.Override(string, string, int, Duration?)"/>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride<string> Override(string value, int priority = 0, Duration? duration = null)
		=> Graph.Add(Name, AnimParameterType.Id, value ?? "", null, priority, duration, Assembly.GetCallingAssembly());

	/// <inheritdoc cref="AnimGraph.Override(string, Vector3, int, Duration?)"/>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public AnimOverride<Vector3> Override(Vector3 value, int priority = 0, Duration? duration = null)
		=> Graph.Add(Name, AnimParameterType.Vector, value, null, priority, duration, Assembly.GetCallingAssembly());

	/// <summary>Returns the name, type and value, for logs.</summary>
	public override string ToString() => $"{Name} ({Type}) = {Format(Value)}";

	internal static string Format(object? value) => value switch {
		null => "-",
		string id => id.Length == 0 ? "\"\"" : id,
		float f => f.ToString("0.###"),
		Vector3 v => $"{v.X:0.##} {v.Y:0.##} {v.Z:0.##}",
		bool b => b ? "true" : "false",
		_ => value.ToString() ?? "",
	};
}
