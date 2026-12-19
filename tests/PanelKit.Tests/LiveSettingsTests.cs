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
        public int PreferredJpegQuality => 80;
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

    [Fact]
    public void BuildImageOverlay_DecodesImageElementsAndSkipsMissingFiles()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"panelkit_img_{System.Guid.NewGuid():N}.png");
        using (var bmp = new SkiaSharp.SKBitmap(4, 4))
        using (var img = SkiaSharp.SKImage.FromBitmap(bmp))
        using (var data = img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100))
            System.IO.File.WriteAllBytes(path, data.ToArray());
        try
        {
            var settings = new PanelSettings();
            settings.Elements.Add(new PlacedElement { ImagePath = path, X = 5, Y = 6, W = 7, H = 8 });
            settings.Elements.Add(new PlacedElement { ImagePath = path + ".missing", X = 0, Y = 0 });
            using var state = new BackendState(new FakeBackend(), settings, false, _ => { });

            var items = state.BuildImageOverlay();

            Assert.Single(items);
            Assert.Equal((5, 6, 7, 8), (items[0].x, items[0].y, items[0].w, items[0].h));
            Assert.Equal(4, items[0].bmp.Width);
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    [Fact]
    public void Adopt_SwapsSettingsAndBecomesTheNewOriginal()
    {
        var backend = new FakeBackend();
        var original = new PanelSettings { Brightness = 50 };
        using var state = new BackendState(backend, original, false, _ => { });
        state.LastKey = "old";

        var saved = new PanelSettings { Brightness = 70 };
        state.Adopt(saved, _ => { });

        Assert.Same(saved, state.Settings);
        Assert.Same(saved, state.Original); // closing the editor no longer reverts to the old config
        Assert.Null(state.LastKey);
        Assert.Equal(70, backend.Brightness);
    }
}
