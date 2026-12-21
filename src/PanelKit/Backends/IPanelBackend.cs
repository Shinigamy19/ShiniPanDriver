using System;

namespace PanelKit.Backends;

public interface IPanelBackend : IDisposable
{
    string Name { get; }
    int Width { get; }
    int Height { get; }
    int RotationDegrees { get; }

    /// <summary>JPEG quality the device can digest at full speed; a heavier frame makes it drop frames.</summary>
    int PreferredJpegQuality { get; }

    bool Open();
    void PushFrame(byte[] jpeg);   // non-blocking: enqueues latest frame
    void SetBrightness(int level); // 0..100
    void Close();
}

/// <summary>
/// A backend whose device can stop answering (suspend, replug): the runner closes
/// and reopens it through the normal retry.
/// </summary>
public interface IDetectsFaults
{
    bool Faulted { get; }
}

/// <summary>
/// A backend whose device cannot take the configured frame rate. The runner caps
/// rendering to <see cref="SustainedFps"/> instead of producing frames that would
/// be dropped anyway. 0 = not measured yet.
/// </summary>
public interface IRateLimited
{
    int SustainedFps { get; }
}