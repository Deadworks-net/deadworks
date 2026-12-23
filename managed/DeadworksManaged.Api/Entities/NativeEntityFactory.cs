using System.Text;

namespace DeadworksManaged.Api;

internal static class NativeEntityFactory {
	private static readonly Dictionary<Type, Func<nint, CBaseEntity>> _constructors = new();

	public static T Create<T>(nint handle) where T : CBaseEntity {
		if (!_constructors.TryGetValue(typeof(T), out var ctor)) {
			var ci = typeof(T).GetConstructor(
				System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
				null, [typeof(nint)], null)
				?? throw new InvalidOperationException($"No (nint) constructor on {typeof(T).Name}");
			ctor = h => (CBaseEntity)ci.Invoke([h]);
			_constructors[typeof(T)] = ctor;
		}
		return (T)ctor(handle);
	}

	/// <summary>
	/// True if <paramref name="entity"/>, whose DLL class is <paramref name="dllClassName"/>, is a T: its class is one
	/// of T's native classes or derives from one in the server schema (CCitadel_Ability_SleepDagger is a CCitadelBaseAbility).
	/// </summary>
	public static unsafe bool IsMatch<T>(nint entity, string dllClassName) where T : CBaseEntity {
		if (string.IsNullOrEmpty(dllClassName))
			return false;

		// Whether a class derives from another depends only on the class, so each class is asked about once per T.
		var matches = Matches<T>.ByClass;
		if (matches.TryGetValue(dllClassName, out bool match))
			return match;

		var utf8Names = Matches<T>.Utf8Names;
		match = Array.IndexOf(Matches<T>.Names, dllClassName) >= 0;
		for (int i = 0; !match && i < utf8Names.Length; i++) {
			fixed (byte* p = utf8Names[i])
				match = NativeInterop.EntityDerivesFrom((void*)entity, p) != 0;
		}
		matches[dllClassName] = match;
		return match;
	}

	private static class Matches<T> where T : CBaseEntity {
		public static readonly string[] Names = NativeClassNames(typeof(T));
		public static readonly byte[][] Utf8Names = Names.Select(n => Encoding.UTF8.GetBytes(n + '\0')).ToArray();
		public static readonly Dictionary<string, bool> ByClass = new(StringComparer.Ordinal);
	}

	// From the [NativeClass] attribute on the type, or the C# class name itself.
	private static string[] NativeClassNames(Type type) {
		var attr = type.GetCustomAttributes(typeof(NativeClassAttribute), false);
		return attr.Length > 0
			? attr.SelectMany(a => ((NativeClassAttribute)a).ClassNames).Distinct().ToArray()
			: [type.Name];
	}
}
