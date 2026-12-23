using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using DeadworksManaged.Api;
using Xunit;

namespace DeadworksManaged.Tests;

/// <summary>
/// Override bookkeeping against a fake graph: what reaches the graph, priorities, expiry, plugin unloads, rebuilt
/// graphs and dead entities. The natives below stand in for NativeAnimGraph.cpp.
/// </summary>
public sealed unsafe class AnimGraphTests : IDisposable
{
    private const uint Hero = 0x1001, Other = 0x1002;
    private const nint HeroInstance = 0xA000, OtherInstance = 0xB000, RebuiltInstance = 0xA100;
    private const float GameCrouch = 0.25f;

    private static readonly string[] Names = ["crouch_fraction", "hero_state", "has_look_target", "look_target"];
    private static readonly AnimParameterType[] Types =
        [AnimParameterType.Float, AnimParameterType.Id, AnimParameterType.Bool, AnimParameterType.Vector];
    private static readonly nint[] NamePtrs = Names.Select(Marshal.StringToCoTaskMemUTF8).ToArray();
    private static readonly nint VariationPtr = Marshal.StringToCoTaskMemUTF8("hero");
    private static readonly nint IdlePtr = Marshal.StringToCoTaskMemUTF8("idle");
    private static readonly byte* Globals = (byte*)NativeMemory.AllocZeroed(0x100);

    // The fake world. An entity's pointer is its handle; it exists while it has an entry (0 = no graph).
    private static readonly Dictionary<uint, nint> Graphs = new();
    // What the native side currently forces, by (instance, parameter index).
    private static readonly Dictionary<(nint, int), object> Forced = new();
    private static readonly List<nint> Forgotten = new();

    private static readonly AssemblyLoadContext OtherPlugin = new("OtherPlugin", isCollectible: true);

    public AnimGraphTests()
    {
        var callbacks = default(NativeCallbacks);
        callbacks.GetEntityFromHandle = (nint)(delegate* unmanaged[Cdecl]<uint, void*>)&GetEntityFromHandle;
        callbacks.GetGlobalVars = (nint)(delegate* unmanaged[Cdecl]<void*>)&GetGlobalVars;
        callbacks.AnimGraphGetInstance = (nint)(delegate* unmanaged[Cdecl]<void*, void*>)&GetInstance;
        callbacks.AnimGraphGetDefinition = (nint)(delegate* unmanaged[Cdecl]<void*, void*>)&GetDefinition;
        callbacks.AnimGraphGetVariation = (nint)(delegate* unmanaged[Cdecl]<void*, byte*>)&GetVariation;
        callbacks.AnimGraphGetParameters = (nint)(delegate* unmanaged[Cdecl]<void*, byte**, byte*, int, int>)&GetParameters;
        callbacks.AnimGraphGetValue = (nint)(delegate* unmanaged[Cdecl]<void*, int, void*, byte>)&GetValue;
        callbacks.AnimGraphSetOverride = (nint)(delegate* unmanaged[Cdecl]<void*, int, void*, byte>)&SetOverride;
        callbacks.AnimGraphClearOverride = (nint)(delegate* unmanaged[Cdecl]<void*, int, byte>)&ClearOverride;
        callbacks.AnimGraphForget = (nint)(delegate* unmanaged[Cdecl]<void*, void>)&Forget;
        NativeInterop.Bind(&callbacks);

        AnimOverrides.Clear();
        Graphs.Clear();
        Forced.Clear();
        Forgotten.Clear();
        Graphs[Hero] = HeroInstance;
        Graphs[Other] = OtherInstance;
        SetTick(100);
        *(float*)(Globals + 0x54) = 1f / 64;
    }

    public void Dispose()
    {
        AnimOverrides.Clear();
        var none = default(NativeCallbacks);
        NativeInterop.Bind(&none);
    }

    private static AnimGraph Graph(uint handle) => new CBaseEntity(handle).AnimGraph!;
    private static void SetTick(int tick) => *(int*)(Globals + 0x44) = tick;

    [Fact]
    public void Discovery_ReadsTheDefinition()
    {
        var graph = Graph(Hero);

        Assert.True(graph.IsValid);
        Assert.Equal("hero", graph.Variation);
        Assert.Equal(Names, graph.Parameters.Select(p => p.Name));
        Assert.Equal(Types, graph.Parameters.Select(p => p.Type));
        Assert.Equal(AnimParameterType.Vector, graph.Find("look_target")?.Type);
        Assert.Null(graph.Find("nope"));
        Assert.Equal("idle", graph.GetId("hero_state"));
        Assert.Equal(GameCrouch, graph["crouch_fraction"].Value);
    }

    [Fact]
    public void AnEntityWithoutAGraphHasNone()
    {
        Graphs[Other] = 0;
        Assert.Null(new CBaseEntity(Other).AnimGraph);
        Assert.Null(new CBaseEntity(0x7777u).AnimGraph);
    }

    [Fact]
    public void Override_ReachesTheGraph_AndRemoveHandsItBack()
    {
        var graph = Graph(Hero);
        var crouch = graph.Override("crouch_fraction", 1f);

        Assert.True(crouch.IsActive);
        Assert.True(crouch.IsApplied);
        Assert.Equal(1f, Forced[(HeroInstance, 0)]);
        Assert.Equal(1f, graph.GetFloat("crouch_fraction"));
        Assert.Equal(GameCrouch, graph.GetFloat("crouch_fraction", ignoreOverrides: true));
        Assert.Same(crouch, graph["crouch_fraction"].ActiveOverride);
        Assert.Equal(GameCrouch, graph["crouch_fraction"].GameValue);
        Assert.Same(crouch, Assert.Single(graph.Overrides));

        crouch.Remove();

        Assert.False(crouch.IsActive);
        Assert.False(crouch.IsApplied);
        Assert.Empty(Forced);
        Assert.Equal(GameCrouch, graph.GetFloat("crouch_fraction"));
        Assert.Null(graph["crouch_fraction"].ActiveOverride);
        Assert.Empty(graph.Overrides);
        crouch.Remove();
    }

    [Fact]
    public void EveryValueType_ReachesTheGraph()
    {
        var graph = Graph(Hero);
        var target = new Vector3(1, 2, 3);

        graph.Override("hero_state", "flame_dash");
        graph.Override("has_look_target", true);
        graph.Override("look_target", target);

        Assert.Equal("flame_dash", Forced[(HeroInstance, 1)]);
        Assert.Equal(true, Forced[(HeroInstance, 2)]);
        Assert.Equal(target, Forced[(HeroInstance, 3)]);
        Assert.Equal("flame_dash", graph.GetId("hero_state"));
        Assert.True(graph.GetBool("has_look_target"));
        Assert.Equal(target, graph.GetVector("look_target"));
    }

    [Fact]
    public void AnEmptyId_MeansNone()
    {
        var none = Graph(Hero).Override("hero_state", "");
        Assert.Equal("", Forced[(HeroInstance, 1)]);
        none.Value = null!;
        Assert.Equal("", Forced[(HeroInstance, 1)]);
    }

    [Fact]
    public void AValueOfTheWrongType_IsRefused()
    {
        var graph = Graph(Hero);
        Assert.Throws<ArgumentException>(() => graph.Override("crouch_fraction", "x"));
        Assert.Throws<ArgumentException>(() => graph.Override("hero_state", 1f));
        Assert.Throws<ArgumentException>(() => graph.GetFloat("hero_state"));
        Assert.Empty(Forced);
        Assert.Empty(graph.Overrides);
    }

    [Fact]
    public void HigherPriorityWins_ThenFallsBack()
    {
        var graph = Graph(Hero);
        var low = graph.Override("crouch_fraction", 1f);
        var high = graph.Override("crouch_fraction", 0f, priority: 5);
        var lower = graph.Override("crouch_fraction", 0.5f, priority: -1);

        Assert.True(high.IsApplied);
        Assert.False(low.IsApplied);
        Assert.False(lower.IsApplied);
        Assert.Equal(0f, Forced[(HeroInstance, 0)]);

        high.Remove();
        Assert.True(low.IsApplied);
        Assert.Equal(1f, Forced[(HeroInstance, 0)]);

        low.Remove();
        Assert.True(lower.IsApplied);
        Assert.Equal(0.5f, Forced[(HeroInstance, 0)]);
    }

    [Fact]
    public void EqualPriority_NewestWins()
    {
        var graph = Graph(Hero);
        var first = graph.Override("crouch_fraction", 1f);
        var second = graph.Override("crouch_fraction", 0.5f);

        Assert.True(second.IsApplied);
        Assert.False(first.IsApplied);
        Assert.Equal(0.5f, Forced[(HeroInstance, 0)]);
    }

    [Fact]
    public void ChangingTheValue_ReachesTheGraph_OnlyForTheWinner()
    {
        var graph = Graph(Hero);
        var winner = graph.Override("crouch_fraction", 1f, priority: 1);
        var loser = graph.Override("crouch_fraction", 0f);

        winner.Value = 0.75f;
        Assert.Equal(0.75f, Forced[(HeroInstance, 0)]);

        loser.Value = 0.1f;
        Assert.Equal(0.75f, Forced[(HeroInstance, 0)]);
        Assert.Equal(0.75f, graph.GetFloat("crouch_fraction"));
    }

    [Fact]
    public void ATickDuration_EndsOnItsTick()
    {
        var crouch = Graph(Hero).Override("crouch_fraction", 1f, duration: 32.Ticks());

        SetTick(131);
        AnimOverrides.OnGameFrame();
        Assert.True(crouch.IsApplied);

        SetTick(132);
        AnimOverrides.OnGameFrame();
        Assert.False(crouch.IsActive);
        Assert.Empty(Forced);
    }

    [Fact]
    public void ATimeDuration_IsCountedInTicks()
    {
        var crouch = Graph(Hero).Override("crouch_fraction", 1f, duration: 0.5.Seconds());

        SetTick(131);
        AnimOverrides.OnGameFrame();
        Assert.True(crouch.IsActive);

        SetTick(132);
        AnimOverrides.OnGameFrame();
        Assert.False(crouch.IsActive);
    }

    [Fact]
    public void ARebuiltGraph_GetsItsOverridesBack()
    {
        var crouch = Graph(Hero).Override("crouch_fraction", 1f);

        Graphs[Hero] = RebuiltInstance;
        AnimOverrides.OnGameFrame();

        Assert.Contains(HeroInstance, Forgotten);
        Assert.False(Forced.ContainsKey((HeroInstance, 0)));
        Assert.Equal(1f, Forced[(RebuiltInstance, 0)]);
        Assert.True(crouch.IsApplied);
    }

    [Fact]
    public void AnOverride_WaitsWhileTheEntityHasNoGraph()
    {
        var crouch = Graph(Hero).Override("crouch_fraction", 1f);

        Graphs[Hero] = 0;
        AnimOverrides.OnGameFrame();
        Assert.True(crouch.IsActive);
        Assert.False(crouch.IsApplied);

        Graphs[Hero] = RebuiltInstance;
        AnimOverrides.OnGameFrame();
        Assert.True(crouch.IsApplied);
        Assert.Equal(1f, Forced[(RebuiltInstance, 0)]);
    }

    [Fact]
    public void AnOverride_EndsWithItsEntity()
    {
        var graph = Graph(Hero);
        var crouch = graph.Override("crouch_fraction", 1f);

        Graphs.Remove(Hero);
        AnimOverrides.OnGameFrame();

        Assert.False(crouch.IsActive);
        Assert.False(crouch.IsApplied);
        Assert.Contains(HeroInstance, Forgotten);
        Assert.Empty(Forced);
        Assert.Empty(graph.Overrides);
    }

    [Fact]
    public void Overrides_StayOnTheirOwnEntity()
    {
        Graph(Hero).Override("crouch_fraction", 1f);

        Assert.Empty(Graph(Other).Overrides);
        Assert.Equal(GameCrouch, Graph(Other).GetFloat("crouch_fraction"));
        Assert.False(Forced.ContainsKey((OtherInstance, 0)));
    }

    [Fact]
    public void APluginUnload_EndsOnlyItsOverrides_AndTheNextFrameHandsBack()
    {
        var graph = Graph(Hero);
        var mine = graph.Override("crouch_fraction", 0.5f);
        var theirs = ForeignOverride(1f, priority: 5);
        Assert.Equal(1f, Forced[(HeroInstance, 0)]);

        AnimOverrides.RemoveOwnedBy(OtherPlugin);

        Assert.False(theirs.IsActive);
        Assert.True(mine.IsActive);
        Assert.Same(mine, Assert.Single(graph.Overrides));
        Assert.Equal(1f, Forced[(HeroInstance, 0)]); // the unload can run off the game thread: no native work yet

        AnimOverrides.OnGameFrame();
        Assert.Equal(0.5f, Forced[(HeroInstance, 0)]);
        Assert.True(mine.IsApplied);
    }

    [Fact]
    public void ClearOverrides_LeavesOtherPluginsAlone()
    {
        var graph = Graph(Hero);
        var mine = graph.Override("crouch_fraction", 0.5f);
        var mineToo = graph.Override("hero_state", "flame_dash");
        var theirs = ForeignOverride(1f, priority: -1);

        graph.ClearOverrides();

        Assert.False(mine.IsActive);
        Assert.False(mineToo.IsActive);
        Assert.True(theirs.IsApplied);
        Assert.Equal(1f, Forced[(HeroInstance, 0)]);
        Assert.False(Forced.ContainsKey((HeroInstance, 1)));
    }

    [Fact]
    public void UnloadingEveryPlugin_HandsEverythingBackNextFrame()
    {
        var mine = Graph(Hero).Override("crouch_fraction", 0.5f);
        var theirs = Graph(Other).Override("hero_state", "flame_dash");

        AnimOverrides.RemoveAll();
        Assert.False(mine.IsActive);
        Assert.False(theirs.IsActive);

        AnimOverrides.OnGameFrame();
        Assert.Empty(Forced);
    }

    [Fact]
    public void AMapChange_EndsEverything()
    {
        var crouch = Graph(Hero).Override("crouch_fraction", 1f);

        AnimOverrides.Clear();

        Assert.False(crouch.IsActive);
        Assert.Contains((nint)0, Forgotten);
        Assert.Empty(Graph(Hero).Overrides);
    }

    [Fact]
    public void Dispose_RemovesTheOverride()
    {
        using (Graph(Hero).Override("crouch_fraction", 1f))
            Assert.Single(Forced);
        Assert.Empty(Forced);
    }

    [Fact]
    public void TypedParameters_ReadAndOverrideWithTheirType()
    {
        var graph = Graph(Hero);

        Assert.Equal(GameCrouch, graph.Get(HeroAnimParameters.CrouchFraction));
        Assert.Equal("idle", graph.Get(HeroAnimParameters.HeroState));
        Assert.Same(graph.Find("hero_state")!.Graph, graph[HeroAnimParameters.HeroState].Graph);
        Assert.Equal("hero_state", graph.Find(HeroAnimParameters.HeroState)?.Name);

        var dash = graph.Override(HeroAnimParameters.HeroState, "flame_dash");
        string? missing = null;
        var none = graph.Override(HeroAnimParameters.HeroState, missing!);
        Assert.Equal("", none.Value);
        none.Remove();
        Assert.Equal("flame_dash", graph.Get(HeroAnimParameters.HeroState));
        Assert.Equal("idle", graph.Get(HeroAnimParameters.HeroState, ignoreOverrides: true));
        dash.Remove();
    }

    [Fact]
    public void TypedParameters_CheckTheGraphsType()
    {
        var wrong = new AnimParam<float>("hero_state");
        Assert.Throws<ArgumentException>(() => Graph(Hero).Override(wrong, 1f));
        Assert.Throws<ArgumentException>(() => Graph(Hero).Get(wrong));
        Assert.Throws<NotSupportedException>(() => new AnimParam<int>("crouch_fraction"));
        Assert.Equal(AnimParameterType.Vector, HeroAnimParameters.LookTarget.Type);
        Assert.Equal("look_target", HeroAnimParameters.LookTarget.ToString());
    }

    [Fact]
    public void ComputedOverride_RunsNowAndEveryFrame()
    {
        float next = 0.1f;
        int calls = 0;
        var crouch = Graph(Hero).Override(HeroAnimParameters.CrouchFraction, () => { calls++; return next; });

        Assert.Equal(1, calls);
        Assert.Equal(0.1f, Forced[(HeroInstance, 0)]);

        next = 0.7f;
        AnimOverrides.OnGameFrame();
        Assert.Equal(2, calls);
        Assert.Equal(0.7f, crouch.Value);
        Assert.Equal(0.7f, Forced[(HeroInstance, 0)]);

        crouch.Value = 0.3f;
        AnimOverrides.OnGameFrame();
        Assert.Equal(2, calls);
        Assert.Equal(0.3f, Forced[(HeroInstance, 0)]);
    }

    [Fact]
    public void ComputedOverride_EndsWhenItThrows()
    {
        bool fail = false;
        var crouch = Graph(Hero).Override(HeroAnimParameters.CrouchFraction, () => fail ? throw new InvalidOperationException("boom") : 1f);
        Assert.True(crouch.IsApplied);

        fail = true;
        AnimOverrides.OnGameFrame();

        Assert.False(crouch.IsActive);
        Assert.Empty(Forced);
    }

    [Fact]
    public void ComputedOverride_CanAddAndRemoveOverridesWhileRunning()
    {
        var graph = Graph(Hero);
        AnimOverride? added = null;
        var crouch = graph.Override(HeroAnimParameters.CrouchFraction, () => 1f);
        var look = graph.Override(HeroAnimParameters.LookTarget, () => {
            added ??= graph.Override("hero_state", "flame_dash");
            crouch.Remove();
            return Vector3.One;
        });

        AnimOverrides.OnGameFrame();

        Assert.False(crouch.IsActive);
        Assert.True(added!.IsApplied);
        Assert.True(look.IsApplied);
        Assert.Equal("flame_dash", Forced[(HeroInstance, 1)]);
    }

    [Fact]
    public void LinkedOverrides_EndTogether()
    {
        var graph = Graph(Hero);
        var on = graph.Override(HeroAnimParameters.HasLookTarget, true);
        var target = graph.Override(HeroAnimParameters.LookTarget, Vector3.One);
        target.Linked = on;

        target.Remove();

        Assert.False(on.IsActive);
        Assert.Empty(Forced);
    }

    [Fact]
    public void Override_DescribesItself()
    {
        var graph = Graph(Hero);
        var low = graph.Override(HeroAnimParameters.CrouchFraction, 0.5f);
        var high = graph.Override(HeroAnimParameters.CrouchFraction, 1f, priority: 3);

        Assert.Equal("crouch_fraction = 1 (priority 3)", high.ToString());
        Assert.Equal("crouch_fraction = 0.5 (priority 0, not applied)", low.ToString());
        high.Remove();
        Assert.Equal("crouch_fraction = 1 (priority 3, ended)", high.ToString());
    }

    [Theory]
    [InlineData(0f, 100, 0, 0, 100, 0, 0)]      // facing +x: straight ahead
    [InlineData(90f, 0, 100, 0, 100, 0, 0)]     // facing +y: a point at +y is ahead
    [InlineData(90f, 100, 0, 0, 0, -100, 0)]    // facing +y: a point at +x is on the right
    [InlineData(180f, 0, 100, 50, 0, -100, 50)] // facing -x: +y is on the right, height kept
    public void ToLocal_IsForwardLeftUp(float yaw, float x, float y, float z, float fx, float fy, float fz)
    {
        var local = AnimGraph.ToLocal(new Vector3(10, 20, 30), yaw, new Vector3(10 + x, 20 + y, 30 + z));
        Assert.Equal(fx, local.X, 3);
        Assert.Equal(fy, local.Y, 3);
        Assert.Equal(fz, local.Z, 3);
    }

    private static AnimOverride<float> ForeignOverride(float value, int priority)
    {
        var animOverride = new AnimOverride<float>(new CBaseEntity(Hero), "crouch_fraction", AnimParameterType.Float, value,
            null, priority, long.MaxValue, OtherPlugin);
        AnimOverrides.Add(animOverride);
        return animOverride;
    }

    // --- Fake natives ---

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void* GetEntityFromHandle(uint handle) => Graphs.ContainsKey(handle) ? (void*)handle : null;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void* GetGlobalVars() => Globals;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void* GetInstance(void* entity) => Graphs.TryGetValue((uint)(nint)entity, out var instance) ? (void*)instance : null;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void* GetDefinition(void* instance) => instance != null ? (void*)0x5000 : null;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte* GetVariation(void* instance) => (byte*)VariationPtr;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int GetParameters(void* instance, byte** names, byte* types, int max)
    {
        for (int i = 0; i < Names.Length && i < max; i++)
        {
            names[i] = (byte*)NamePtrs[i];
            types[i] = (byte)Types[i];
        }
        return Names.Length;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte GetValue(void* instance, int index, void* value)
    {
        switch (Types[index])
        {
            case AnimParameterType.Float: *(float*)value = GameCrouch; break;
            case AnimParameterType.Id: *(nint*)value = IdlePtr; break;
            case AnimParameterType.Bool: *(byte*)value = 0; break;
            case AnimParameterType.Vector: *(Vector3*)value = default; break;
        }
        return (byte)Types[index];
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte SetOverride(void* instance, int index, void* value)
    {
        Forced[((nint)instance, index)] = Types[index] switch
        {
            AnimParameterType.Float => *(float*)value,
            AnimParameterType.Id => Marshal.PtrToStringUTF8(*(nint*)value) ?? "",
            AnimParameterType.Bool => *(byte*)value != 0,
            _ => *(Vector3*)value,
        };
        return 1;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte ClearOverride(void* instance, int index) => Forced.Remove(((nint)instance, index)) ? (byte)1 : (byte)0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Forget(void* instance)
    {
        Forgotten.Add((nint)instance);
        foreach (var key in Forced.Keys.Where(k => instance == null || k.Item1 == (nint)instance).ToList())
            Forced.Remove(key);
    }
}
