using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HidSharp;

namespace PanelKit.Backends;

/// <summary>
/// ID-COOLING FX360 LCD backend (VID 0x2000 / PID 0x3000).
/// Speaks the verified HID protocol: 32-byte CRT/DRA header + baseline JPEG,
/// sent in 1024-byte chunks prefixed with report id 0x00, paced ~3 ms.
/// </summary>
public sealed class Fx360Backend : IPanelBackend
{
    private const int Vid = 0x2000;
    private const int Pid = 0x3000;
    private HidDevice? _device;
    private HidStream? _stream;
    private Thread? _worker;
    private readonly System.Collections.Concurrent.ConcurrentQueue<byte[]> _queue = new();
    private volatile bool _running;

    public string Name => "FX360/HID";
    public int Width => 240;
    public int Height => 240;
    public int RotationDegrees => 180;

    public bool Open()
    {
        try
        {
            var devs = DeviceList.Local.GetHidDevices(Vid, Pid).ToList();
            if (devs.Count == 0)
            {
                Console.WriteLine("[FX360] device not found (VID 0x2000/PID 0x3000)");
                return false;
            }
            _device = devs[0];
            _stream = _device.Open();
            Console.WriteLine($"[FX360] opened {_device.DevicePath}");

            // DIS at session start
            SendCommand("DIS", 0);
            Thread.Sleep(50);
            // brightness 100%
            SendBrightness(100);

            _running = true;
            _worker = new Thread(WorkerLoop) { IsBackground = true, Name = "Fx360Send" };
            _worker.Start();
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("[FX360] Open failed: " + ex.Message);
            return false;
        }
    }

    private void SendCommand(string three, byte extra)
    {
        // 00 + "CRT"(43 52 54 00 00) + 3 letters + pad to 1025
        var buf = new byte[1025];
        buf[0] = 0x00;
        buf[1] = 0x43; buf[2] = 0x52; buf[3] = 0x54; buf[4] = 0x00; buf[5] = 0x00;
        var b = System.Text.Encoding.ASCII.GetBytes(three);
        for (int i = 0; i < b.Length && 6 + i < buf.Length; i++) buf[6 + i] = b[i];
        if (three == "LIG") buf[11] = extra; // brightness byte after LIG 00 00
        try { _stream?.Write(buf, 0, buf.Length); } catch (Exception ex) { Console.WriteLine("[FX360] cmd err: " + ex.Message); }
    }

    private void SendBrightness(int level)
    {
        var buf = new byte[1025];
        buf[0] = 0x00;
        buf[1] = 0x43; buf[2] = 0x52; buf[3] = 0x54; buf[4] = 0x00; buf[5] = 0x00;
        buf[6] = 0x4C; buf[7] = 0x49; buf[8] = 0x47; buf[9] = 0x00; buf[10] = 0x00;
        int clamped = level < 0 ? 0 : (level > 100 ? 100 : level);
        buf[11] = (byte)clamped;
        try { _stream?.Write(buf, 0, buf.Length); } catch (Exception ex) { Console.WriteLine("[FX360] bright err: " + ex.Message); }
    }

    public void PushFrame(byte[] jpeg)
    {
        while (_queue.Count > 0) _queue.TryDequeue(out _);
        _queue.Enqueue(jpeg);
    }

    private void WorkerLoop()
    {
        while (_running)
        {
            if (_queue.TryDequeue(out var jpeg))
            {
                try { SendImage(jpeg); }
                catch (Exception ex) { Console.WriteLine("[FX360] send err: " + ex.Message); }
            }
            else Thread.Sleep(5);
        }
    }

    private void SendImage(byte[] jpeg)
    {
        // Build 32-byte header + jpeg
        int payloadLen = 32 + jpeg.Length;
        var blob = new byte[payloadLen];
        blob[0] = 0x43; blob[1] = 0x52; blob[2] = 0x54; blob[3] = 0x00; blob[4] = 0x00;
        blob[5] = 0x44; blob[6] = 0x52; blob[7] = 0x41; blob[8] = 0x00; blob[9] = 0x00;
        // length BE u16 = 32 + jpeg size
        blob[10] = (byte)((payloadLen >> 8) & 0xFF);
        blob[11] = (byte)(payloadLen & 0xFF);
        blob[12] = 0xB1;
        // 19 zeros already (indices 13..31)
        Array.Copy(jpeg, 0, blob, 32, jpeg.Length);

        // chunk into 1024, pad last
        int chunkSize = 1024;
        int numChunks = (blob.Length + chunkSize - 1) / chunkSize;
        for (int c = 0; c < numChunks; c++)
        {
            int off = c * chunkSize;
            int len = Math.Min(chunkSize, blob.Length - off);
            var chunk = new byte[chunkSize];
            Array.Copy(blob, off, chunk, 0, len);
            // pad with zeros (already zero-initialized)
            var report = new byte[1025];
            report[0] = 0x00;
            Array.Copy(chunk, 0, report, 1, chunkSize);
            _stream?.Write(report, 0, report.Length);
            Thread.Sleep(3);
        }
    }

    public void SetBrightness(int level)
    {
        SendBrightness(level);
    }

    public void Close()
    {
        _running = false;
        try { _worker?.Join(2000); } catch { }
        try { SendCommand("DIS", 0); } catch { }
        try { _stream?.Close(); _stream?.Dispose(); } catch { }
        _stream = null;
    }

    public void Dispose() => Close();
}