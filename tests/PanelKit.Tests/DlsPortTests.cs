using PanelKit.Backends;
using Xunit;

namespace PanelKit.Tests;

public class DlsPortTests
{
    [Fact]
    public void ResolvePort_ExplicitWins_OtherwiseFindsAPort()
    {
        Assert.Equal("COM3", DlsBackend.ResolvePort("COM3"));
        Assert.Equal("COM3", DlsBackend.ResolvePort(" COM3 "));

        // No explicit port: whatever Windows assigned to the panel (COM8 here) or the fallback.
        var auto = DlsBackend.ResolvePort(null);
        Assert.Matches(@"^COM\d+$", auto);
    }
}
