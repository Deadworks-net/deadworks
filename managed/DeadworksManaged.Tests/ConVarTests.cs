using DeadworksManaged.Api;
using Xunit;

namespace DeadworksManaged.Tests;

/// <summary>A [ConVar] has no permission check, so a player may only set one its plugin opened to everyone.</summary>
public class ConVarTests
{
    private const string PluginPath = "test://ConVarTests";

    private sealed class ConVarPlugin : DeadworksPluginBase
    {
        public override string Name => nameof(ConVarPlugin);

        [ConVar("dw_test_locked")]
        public string Locked { get; set; } = "a";

        [ConVar("dw_test_open", ServerOnly = false)]
        public string Open { get; set; } = "a";
    }

    [Fact]
    public void A_player_cannot_set_a_convar_by_default()
    {
        var plugin = Register();
        try
        {
            ConCommandManager.Dispatch(0, "dw_test_locked", ["dw_test_locked", "b"]);
            Assert.Equal("a", plugin.Locked);

            ConCommandManager.Dispatch(-1, "dw_test_locked", ["dw_test_locked", "c"]);
            Assert.Equal("c", plugin.Locked);
        }
        finally
        {
            ConCommandManager.UnregisterPlugin(PluginPath);
            PluginRegistrationTracker.Remove(PluginPath);
        }
    }

    [Fact]
    public void A_player_can_set_a_convar_opened_to_everyone()
    {
        var plugin = Register();
        try
        {
            ConCommandManager.Dispatch(0, "dw_test_open", ["dw_test_open", "b"]);
            Assert.Equal("b", plugin.Open);
        }
        finally
        {
            ConCommandManager.UnregisterPlugin(PluginPath);
            PluginRegistrationTracker.Remove(PluginPath);
        }
    }

    private static ConVarPlugin Register()
    {
        var plugin = new ConVarPlugin();
        ConCommandManager.RegisterPlugin(PluginPath, [plugin]);
        return plugin;
    }
}
