namespace DeadworksManaged.Api;

/// <summary>
/// Marks a property as a console variable. Supports int, float, bool, and string.
/// Typing the name in console prints the current value; typing with an argument sets it.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ConVarAttribute : Attribute
{
    public string Name { get; }
    public string Description { get; set; } = "";

    /// <summary>
    /// Only the server console and RCON may set it. Set to false to let every player set it from their own
    /// game console: there is no permission check.
    /// </summary>
    public bool ServerOnly { get; set; } = true;

    public ConVarAttribute(string name) => Name = name;
}
