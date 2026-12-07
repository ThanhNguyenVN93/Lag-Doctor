using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;

namespace frm_lag_doctor.Core;

/// <summary>
/// LagDoctor normally runs unprivileged (see CLAUDE.md — stays lightweight, no forced elevation
/// in the manifest). Running as Admin additionally sees/manages processes owned by other users or
/// SYSTEM, which a standard user otherwise gets Access Denied on. This lets a normal launch try to
/// elevate once, with a graceful fallback to the regular unprivileged mode if the user declines UAC.
/// </summary>
public static class AdminHelper
{
    private const int ErrorCancelled = 1223; // UAC prompt dismissed

    public static bool IsRunningAsAdmin()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>
    /// Starts an elevated copy of this exe with the same arguments. Returns true if the new
    /// process was launched (the caller should exit immediately); false if the user declined
    /// the UAC prompt or elevation otherwise failed (the caller should keep running as-is).
    /// </summary>
    public static bool TryRelaunchElevated(IEnumerable<string> args)
    {
        try
        {
            var psi = new ProcessStartInfo(Application.ExecutablePath)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = string.Join(' ', args.Select(a => $"\"{a}\""))
            };
            Process.Start(psi);
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return false;
        }
        catch
        {
            return false;
        }
    }
}
