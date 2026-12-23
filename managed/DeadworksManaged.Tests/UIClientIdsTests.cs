using DeadworksManaged.Api;
using DeadworksManaged.Api.UI;
using Xunit;

namespace DeadworksManaged.Tests;

/// <summary>Panel ids a client sends on the dw_ui return channel must not make the server keep anything.</summary>
public class UIClientIdsTests
{
    [Fact]
    public void An_event_for_a_panel_no_plugin_made_keeps_nothing()
    {
        UI.DispatchFromClient(null!, "UIClientIdsTests_never_made", "click", []);
        Assert.Null(UI.Find("UIClientIdsTests_never_made"));
    }

    [Fact]
    public void An_event_for_a_plugin_panel_reaches_its_handler()
    {
        string? got = null;
        UI.Panel("UIClientIdsTests_made").On("click", e => got = e.ArgAt(0));
        UI.DispatchFromClient(null!, "UIClientIdsTests_made", "click", ["x"]);
        Assert.Equal("x", got);
    }

    [Fact]
    public void An_addon_report_counts_only_for_a_layout_the_server_sent()
    {
        UIChannel.OnMapStart();
        UIChannel.ReportAddon(0, "UIClientIdsTests_junk", "ready");
        Assert.Equal(AddonState.Unknown, UIChannel.AddonStatus(0, "UIClientIdsTests_junk"));

        try
        {
            UIChannel.EnqueueLoadXml(RecipientFilter.Single(0), "UIClientIdsTests_sent", "file://{resources}/layout/x.xml");
            UIChannel.ReportAddon(0, "UIClientIdsTests_sent", "ready");
            Assert.Equal(AddonState.Ready, UIChannel.AddonStatus(0, "UIClientIdsTests_sent"));
        }
        finally
        {
            UIChannel.OnMapStart(); // drop the queued LoadXml and the report
        }
    }
}
