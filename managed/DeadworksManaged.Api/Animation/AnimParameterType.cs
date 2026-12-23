namespace DeadworksManaged.Api;

/// <summary>What kind of value an <see cref="AnimParameter"/> holds.</summary>
public enum AnimParameterType : byte {
	/// <summary>Not a type this API knows.</summary>
	Unknown = 0,
	/// <summary>A <see cref="bool"/>.</summary>
	Bool = 1,
	/// <summary>A name, such as a state or action, as a <see cref="string"/>. <c>""</c> means none.</summary>
	Id = 2,
	/// <summary>A <see cref="float"/>.</summary>
	Float = 3,
	/// <summary>A <see cref="System.Numerics.Vector3"/>.</summary>
	Vector = 4,
	/// <summary>A target. Can't be read or overridden.</summary>
	Target = 5,
}
