using DeadworksManaged.Api;

namespace DeadworksManaged;

/// <summary>
/// <c>dw_animgraph</c>: lists the heroes' animation graphs, or with an entity index, prints every parameter of that
/// entity's graph with its value, active override and the IDs the graph checks for.
/// </summary>
internal static class AnimGraphCommands
{
    private const int MaxKnownShown = 24;

    public static void Initialize()
    {
        ConCommandManager.RegisterBuiltInCommand(
            name: "dw_animgraph",
            description: "List hero animation graphs, or print one entity's graph parameters: dw_animgraph [entity index]",
            serverOnly: true,
            handler: OnAnimGraph);
    }

    private static void OnAnimGraph(ConCommandContext ctx)
    {
        if (ctx.Args.Length < 2)
        {
            foreach (var player in Players.GetAll())
            {
                if (player.GetHeroPawn() is { AnimGraph: { } graph } pawn)
                    Console.WriteLine($"[AnimGraph] #{pawn.EntityIndex} {player.PlayerName}: {graph.Variation}, {graph.Parameters.Count} parameters, {graph.Overrides.Count} overrides");
            }
            return;
        }

        if (!int.TryParse(ctx.Args[1], out int index) || CBaseEntity.FromIndex(index) is not { } entity)
        {
            Console.WriteLine($"[AnimGraph] No entity #{ctx.Args[1]}.");
            return;
        }
        if (entity.AnimGraph is not { } entityGraph)
        {
            Console.WriteLine($"[AnimGraph] {entity.Classname} #{index} has no animation graph.");
            return;
        }

        Console.WriteLine($"[AnimGraph] {entity.Classname} #{index}, variation '{entityGraph.Variation}':");
        foreach (var parameter in entityGraph.Parameters)
        {
            string line = $"  {parameter.Name,-24} {parameter.Type,-6} {AnimParameter.Format(parameter.Value)}";
            if (parameter.ActiveOverride is { } active)
                line += $"  (overridden, game: {AnimParameter.Format(parameter.GameValue)}, priority {active.Priority}, {active.Owner?.Name ?? "?"})";
            var known = parameter.KnownValues;
            if (known.Count > 0)
                line += $"  [{string.Join(", ", known.Take(MaxKnownShown))}{(known.Count > MaxKnownShown ? $", +{known.Count - MaxKnownShown}" : "")}]";
            Console.WriteLine(line);
        }
    }
}
