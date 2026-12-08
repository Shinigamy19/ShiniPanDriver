using PanelKit.Backends;
using PanelKit.Config;
using Xunit;

namespace PanelKit.Tests;

public class LiveSettingsTests
{
    private class FakeBackend : IPanelBackend
    {
        public int Brightness = -1;
        public string Name => "fake";
        public int Width => 240;
        public int Height => 240;
        public int RotationDegrees => 0;
        public bool Open() => true;
        public void PushFrame(byte[] jpeg) { }
        public void SetBrightness(int level) => Brightness = level;
        public void Close() { }
        public void Dispose() { }
    }

    [Fact]
    public void Apply_SwapsSettingsAndForcesRedraw()
    {
        var backend = new FakeBackend();
        var original = new PanelSettings { Brightness = 50 };
        using var state = new BackendState(backend, original, false, _ => { });
        state.LastKey = "old";

        var edited = new PanelSettings { Brightness = 80 };
        state.Apply(edited, _ => { });

        Assert.Same(edited, state.Settings);
        Assert.Same(original, state.Original);
        Assert.Null(state.LastKey);      // next tick re-renders instead of re-pushing the cached frame
        Assert.Equal(80, backend.Brightness);
    }
}
