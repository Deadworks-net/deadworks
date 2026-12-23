using System.Numerics;
using System.Runtime.InteropServices;

namespace DeadworksManaged.Api;

/// <summary>Parameter names and types of one graph definition, shared by every entity running it.</summary>
internal sealed unsafe class AnimGraphTable {
	private const int MaxParameters = 512;
	private const int MaxKnownValues = 1024;
	private static readonly Dictionary<nint, AnimGraphTable> _byDefinition = new();

	private readonly Dictionary<string, int> _indices = new(StringComparer.Ordinal);
	private readonly IReadOnlyList<string>?[] _knownValues;
	private readonly nint _variationPtr;

	public string Variation { get; }
	public string[] Names { get; }
	public AnimParameterType[] Types { get; }

	private AnimGraphTable(nint instance, nint variationPtr) {
		_variationPtr = variationPtr;
		Variation = Marshal.PtrToStringUTF8(variationPtr) ?? "";
		var names = new byte*[MaxParameters];
		var types = new byte[MaxParameters];
		int count;
		fixed (byte** namesPtr = names)
		fixed (byte* typesPtr = types)
			count = Math.Min(NativeInterop.AnimGraphGetParameters((void*)instance, namesPtr, typesPtr, MaxParameters), MaxParameters);
		Names = new string[count];
		Types = new AnimParameterType[count];
		for (int i = 0; i < count; i++) {
			Names[i] = Marshal.PtrToStringUTF8((nint)names[i]) ?? "";
			Types[i] = (AnimParameterType)types[i];
			_indices.TryAdd(Names[i], i);
		}
		_knownValues = new IReadOnlyList<string>?[count];
	}

	/// <summary>The table for the definition an instance runs, or null if it has none.</summary>
	public static AnimGraphTable? For(nint instance) {
		if (instance == 0)
			return null;
		nint definition = (nint)NativeInterop.AnimGraphGetDefinition((void*)instance);
		if (definition == 0)
			return null;
		nint variation = (nint)NativeInterop.AnimGraphGetVariation((void*)instance);
		if (_byDefinition.TryGetValue(definition, out var table) && table._variationPtr == variation)
			return table;
		table = new AnimGraphTable(instance, variation);
		_byDefinition[definition] = table;
		return table;
	}

	public int IndexOf(string name) => _indices.TryGetValue(name, out int index) ? index : -1;

	public IReadOnlyList<string> KnownValues(nint instance, int index) {
		if (Types[index] != AnimParameterType.Id)
			return [];
		if (_knownValues[index] is { } cached)
			return cached;
		var ids = new byte*[MaxKnownValues];
		int count;
		fixed (byte** idsPtr = ids)
			count = Math.Min(NativeInterop.AnimGraphGetKnownValues((void*)instance, index, idsPtr, MaxKnownValues), MaxKnownValues);
		var values = new string[count];
		for (int i = 0; i < count; i++)
			values[i] = Marshal.PtrToStringUTF8((nint)ids[i]) ?? "";
		Array.Sort(values, StringComparer.Ordinal);
		return _knownValues[index] = values;
	}

	/// <summary>The value the game last wrote, or null for a type that can't be read.</summary>
	public static object? ReadGameValue(nint instance, int index) {
		byte* value = stackalloc byte[16];
		return (AnimParameterType)NativeInterop.AnimGraphGetValue((void*)instance, index, value) switch {
			AnimParameterType.Bool => value[0] != 0,
			AnimParameterType.Id => Marshal.PtrToStringUTF8(*(nint*)value) ?? "",
			AnimParameterType.Float => *(float*)value,
			AnimParameterType.Vector => *(Vector3*)value,
			_ => null,
		};
	}

	internal static void Clear() => _byDefinition.Clear();
}
