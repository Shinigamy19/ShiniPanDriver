using System;
using System.Linq;
using PanelKit.Backends;
using Xunit;

namespace PanelKit.Tests;

public class Fx360FrameTests
{
    [Fact]
    public void BuildHeader_Is32Bytes()
    {
        var h = Fx360Frame.BuildHeader(100);
        Assert.Equal(32, h.Length);
    }

    [Fact]
    public void BuildHeader_HasCorrectMagicAndLength()
    {
        var h = Fx360Frame.BuildHeader(100);
        // "CRT\0\0"
        Assert.Equal(0x43, h[0]); Assert.Equal(0x52, h[1]); Assert.Equal(0x54, h[2]);
        Assert.Equal(0x00, h[3]); Assert.Equal(0x00, h[4]);
        // "DRA\0\0"
        Assert.Equal(0x44, h[5]); Assert.Equal(0x52, h[6]); Assert.Equal(0x41, h[7]);
        Assert.Equal(0x00, h[8]); Assert.Equal(0x00, h[9]);
        // length BE u16 = 32 + 100 = 132
        Assert.Equal(0x00, h[10]); Assert.Equal(132, h[11]);
        // magic byte
        Assert.Equal(0xB1, h[12]);
        // rest zero
        for (int i = 13; i < 32; i++) Assert.Equal(0x00, h[i]);
    }

    [Fact]
    public void BuildBlob_HeaderPlusJpeg()
    {
        var jpeg = new byte[] { 1, 2, 3, 4 };
        var blob = Fx360Frame.BuildBlob(jpeg);
        Assert.Equal(36, blob.Length);
        Assert.Equal(jpeg, blob.Skip(32).ToArray());
    }

    [Fact]
    public void Chunk_PadsLastTo1024()
    {
        var blob = new byte[1024 + 10];
        var chunks = Fx360Frame.Chunk(blob);
        Assert.Equal(2, chunks.Count);
        Assert.Equal(1024, chunks[0].Length);
        Assert.Equal(1024, chunks[1].Length);
        // last chunk: 10 bytes data + 1014 zeros
        int zeros = chunks[1].Skip(10).Count(b => b == 0);
        Assert.Equal(1014, zeros);
    }

    [Fact]
    public void Chunk_EmptyBlob_YieldsOneChunk()
    {
        var chunks = Fx360Frame.Chunk(Array.Empty<byte>());
        Assert.Single(chunks);
        Assert.Equal(1024, chunks[0].Length);
    }

    [Fact]
    public void ToReport_Is1025WithReportIdZero()
    {
        var chunk = new byte[1024];
        var report = Fx360Frame.ToReport(chunk);
        Assert.Equal(1025, report.Length);
        Assert.Equal(0x00, report[0]);
    }

    [Fact]
    public void ToReport_WrongSize_Throws()
    {
        Assert.Throws<ArgumentException>(() => Fx360Frame.ToReport(new byte[10]));
    }

    [Fact]
    public void DisReport_HasDisMagic()
    {
        var r = Fx360Frame.DisReport();
        Assert.Equal(1025, r.Length);
        Assert.Equal(0x00, r[0]);
        Assert.Equal(0x43, r[1]); Assert.Equal(0x52, r[2]); Assert.Equal(0x54, r[3]);
        Assert.Equal(0x44, r[6]); Assert.Equal(0x49, r[7]); Assert.Equal(0x53, r[8]);
    }

    [Fact]
    public void LigReport_ClampsBrightness()
    {
        var r0 = Fx360Frame.LigReport(0);
        var r100 = Fx360Frame.LigReport(100);
        var rOver = Fx360Frame.LigReport(250);
        var rNeg = Fx360Frame.LigReport(-5);
        Assert.Equal(0, r0[11]);
        Assert.Equal(100, r100[11]);
        Assert.Equal(100, rOver[11]);
        Assert.Equal(0, rNeg[11]);
        // LIG bytes
        Assert.Equal(0x4C, r0[6]); Assert.Equal(0x49, r0[7]); Assert.Equal(0x47, r0[8]);
    }
}