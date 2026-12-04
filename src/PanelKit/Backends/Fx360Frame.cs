using System;
using System.Collections.Generic;
using System.Linq;

namespace PanelKit.Backends;

/// <summary>
/// Pure, testable helpers for the FX360 HID frame format.
/// Protocol: 32-byte header "CRT\\0\\0 DRA\\0\\0 LL LL(BE) B1 00x19" + JPEG,
/// sent in 1024-byte chunks each prefixed with report id 0x00.
/// </summary>
public static class Fx360Frame
{
    public const int ChunkSize = 1024;
    public const int ReportSize = 1025; // report id + chunk

    /// <summary>Builds the 32-byte header for a JPEG of the given length.</summary>
    public static byte[] BuildHeader(int jpegLength)
    {
        int payloadLen = 32 + jpegLength;
        var h = new byte[32];
        h[0] = 0x43; h[1] = 0x52; h[2] = 0x54; h[3] = 0x00; h[4] = 0x00;
        h[5] = 0x44; h[6] = 0x52; h[7] = 0x41; h[8] = 0x00; h[9] = 0x00;
        h[10] = (byte)((payloadLen >> 8) & 0xFF);
        h[11] = (byte)(payloadLen & 0xFF);
        h[12] = 0xB1;
        // 13..31 already zero
        return h;
    }

    /// <summary>Builds the full blob (header + jpeg).</summary>
    public static byte[] BuildBlob(byte[] jpeg)
    {
        var h = BuildHeader(jpeg.Length);
        var blob = new byte[32 + jpeg.Length];
        Array.Copy(h, 0, blob, 0, 32);
        Array.Copy(jpeg, 0, blob, 32, jpeg.Length);
        return blob;
    }

    /// <summary>Splits a blob into 1024-byte chunks, padding the last with zeros.</summary>
    public static List<byte[]> Chunk(byte[] blob)
    {
        var chunks = new List<byte[]>();
        for (int off = 0; off < blob.Length; off += ChunkSize)
        {
            int len = Math.Min(ChunkSize, blob.Length - off);
            var c = new byte[ChunkSize];
            Array.Copy(blob, off, c, 0, len);
            chunks.Add(c);
        }
        if (chunks.Count == 0)
            chunks.Add(new byte[ChunkSize]);
        return chunks;
    }

    /// <summary>Wraps a 1024-byte chunk into a 1025-byte HID report (report id 0x00 + chunk).</summary>
    public static byte[] ToReport(byte[] chunk)
    {
        if (chunk.Length != ChunkSize) throw new ArgumentException("chunk must be 1024 bytes");
        var r = new byte[ReportSize];
        r[0] = 0x00;
        Array.Copy(chunk, 0, r, 1, ChunkSize);
        return r;
    }

    /// <summary>Builds the DIS command report (clear).</summary>
    public static byte[] DisReport()
    {
        var r = new byte[ReportSize];
        r[0] = 0x00;
        r[1] = 0x43; r[2] = 0x52; r[3] = 0x54; r[4] = 0x00; r[5] = 0x00;
        r[6] = 0x44; r[7] = 0x49; r[8] = 0x53;
        return r;
    }

    /// <summary>Builds the LIG (brightness) command report.</summary>
    public static byte[] LigReport(int level)
    {
        int clamped = level < 0 ? 0 : (level > 100 ? 100 : level);
        var r = new byte[ReportSize];
        r[0] = 0x00;
        r[1] = 0x43; r[2] = 0x52; r[3] = 0x54; r[4] = 0x00; r[5] = 0x00;
        r[6] = 0x4C; r[7] = 0x49; r[8] = 0x47; r[9] = 0x00; r[10] = 0x00;
        r[11] = (byte)clamped;
        return r;
    }
}