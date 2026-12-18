using System.Security.Principal;

namespace PanelKit;

/// <summary>Who is running the app, for features that need elevation.</summary>
public static class WindowsUser
{
    /// <summary>LHM needs this for CPU temperatures, clocks and fans.</summary>
    public static bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }
}
