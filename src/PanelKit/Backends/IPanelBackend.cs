using System;

namespace PanelKit.Backends;

public interface IPanelBackend : IDisposable
{
    string Name { get; }
    int Width { get; }
    int Height { get; }
    int RotationDegrees { get; }
    bool Open();
    void PushFrame(byte[] jpeg);   // non-blocking: enqueues latest frame
    void SetBrightness(int level); // 0..100
    void Close();
}