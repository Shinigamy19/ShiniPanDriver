using System;
using System.IO;
using PanelKit;
using PanelKit.Rendering;
using PanelKit.Sensors;
using Xunit;

namespace PanelKit.Tests;

public class MediaTests
{
    private static string TempFile(string ext, byte[] head, int len = 64)
    {
        var path = Path.Combine(Path.GetTempPath(), $"panelkit_media_{Guid.NewGuid():N}{ext}");
        var bytes = new byte[len];
        Array.Copy(head, bytes, Math.Min(head.Length, len));
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public void IsGif_UsesContentNotExtension()
    {
        var realGif = TempFile(".gif", new byte[] { (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a' });
        var webpNamedGif = TempFile(".gif", new byte[]
        {
            (byte)'R', (byte)'I', (byte)'F', (byte)'F', 0, 0, 0, 0, (byte)'W', (byte)'E', (byte)'B', (byte)'P'
        });
        try
        {
            Assert.True(Media.IsGif(realGif));
            Assert.False(Media.IsGif(webpNamedGif)); // GDI+ cannot decode this
            Assert.True(Media.IsWebp(webpNamedGif));
            Assert.False(Media.IsWebp(realGif));
        }
        finally
        {
            File.Delete(realGif);
            File.Delete(webpNamedGif);
        }
    }

    [Fact]
    public void CpuTemp_Unavailable_ShowsDashes()
    {
        var m = Measurements.Find("cpuTemp")!;
        Assert.Equal("--", m.Format(new SensorSnapshot()));
        Assert.Equal("55°C", m.Format(new SensorSnapshot { CpuTemp = 55 }));
    }
}
