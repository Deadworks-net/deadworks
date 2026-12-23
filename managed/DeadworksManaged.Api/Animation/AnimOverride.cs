using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;

namespace DeadworksManaged.Api;

/// <summary>
/// Replaces the value an <see cref="AnimGraph"/> reads for one parameter. Get one from
/// <see cref="AnimGraph.Override{T}(AnimParam{T}, T, int, Duration?)"/> or its overloads.
/// </summary>
/// <remarks>
/// It lasts until you <see cref="Remove"/> it, its duration runs out, the entity is removed or your plugin unloads.
/// It survives respawns and the graph being rebuilt, such as on a hero swap.
/// </remarks>
public abstract class AnimOverride : IDisposable {
	private protected AnimOverride(CBaseEntity entity, string parameter, AnimParameterType type, int priority, long expireTick, AssemblyLoadContext? owner) {
		Entity = entity;
		Parameter = parameter;
		Type = type;
		Priority = priority;
		ExpireTick = expireTick;
		Owner = owner;
	}

	/// <summary>The entity whose graph this overrides.</summary>
	public CBaseEntity Entity { get; }

	/// <summary>The parameter's name.</summary>
	public string Parameter { get; }

	/// <summary>Beats other overrides of the same parameter with a lower priority. On a tie, the newest wins.</summary>
	public int Priority { get; }

	/// <summary>False once it's removed or has run out.</summary>
	public bool IsActive { get; internal set; }

	/// <summary>
	/// True while the graph reads this override's value: it's active, it beats the other overrides of the parameter,
	/// and the entity's graph has the parameter.
	/// </summary>
	public bool IsApplied { get; internal set; }

	internal AnimParameterType Type { get; }
	internal long ExpireTick { get; }
	internal long Sequence { get; set; }
	internal AssemblyLoadContext? Owner { get; }

	/// <summary>Another override that ends with this one, such as the flag that turns a look target on.</summary>
	internal AnimOverride? Linked { get; set; }

	/// <summary>Hands the parameter back to the game, or to the next override in line. Does nothing if it already ended.</summary>
	public void Remove() {
		AnimOverrides.Remove(this);
		Linked?.Remove();
	}

	/// <summary>Same as <see cref="Remove"/>.</summary>
	public void Dispose() => Remove();

	/// <summary>Returns the parameter, value and priority, for logs.</summary>
	public override string ToString()
		=> $"{Parameter} = {AnimParameter.Format(BoxedValue)} (priority {Priority}{(IsActive ? IsApplied ? "" : ", not applied" : ", ended")})";

	internal abstract object? BoxedValue { get; }
	internal abstract bool IsComputed { get; }
	internal abstract void Compute();
	internal abstract bool Apply(nint instance, int index);
}

/// <summary>An <see cref="AnimOverride"/> whose value you can change while it runs.</summary>
/// <typeparam name="T"><see cref="float"/>, <see cref="bool"/>, <see cref="string"/> (an ID) or <see cref="Vector3"/>.</typeparam>
public sealed class AnimOverride<T> : AnimOverride {
	private T _value;
	private byte[]? _utf8;
	private Func<T>? _source;

	internal AnimOverride(CBaseEntity entity, string parameter, AnimParameterType type, T value, Func<T>? source, int priority, long expireTick, AssemblyLoadContext? owner)
		: base(entity, parameter, type, priority, expireTick, owner) {
		_source = source;
		_value = value;
		Encode();
	}

	/// <summary>
	/// The value the graph reads. Setting it takes effect on the graph's next update, and stops a computed override
	/// from computing.
	/// </summary>
	public T Value {
		get => _value;
		set {
			_source = null;
			_value = value;
			Encode();
			AnimOverrides.Refresh(this);
		}
	}

	internal override object? BoxedValue => _value;
	internal override bool IsComputed => _source != null;

	internal override void Compute() {
		if (_source is not { } source)
			return;
		_value = source();
		Encode();
	}

	private void Encode() {
		if (typeof(T) == typeof(string)) {
			var text = Unsafe.As<T, string?>(ref _value);
			_utf8 = string.IsNullOrEmpty(text) ? null : Encoding.UTF8.GetBytes(text + '\0');
		}
	}

	internal override unsafe bool Apply(nint instance, int index) {
		byte* value = stackalloc byte[16];
		if (typeof(T) == typeof(float))
			*(float*)value = Unsafe.As<T, float>(ref _value);
		else if (typeof(T) == typeof(bool))
			*value = Unsafe.As<T, bool>(ref _value) ? (byte)1 : (byte)0;
		else if (typeof(T) == typeof(Vector3))
			*(Vector3*)value = Unsafe.As<T, Vector3>(ref _value);
		else {
			fixed (byte* text = _utf8) {
				*(byte**)value = text;
				return NativeInterop.AnimGraphSetOverride((void*)instance, index, value) != 0;
			}
		}
		return NativeInterop.AnimGraphSetOverride((void*)instance, index, value) != 0;
	}
}
