namespace frm_lag_doctor.Core;

/// <summary>
/// Single-instance guard using an exclusive file lock instead of a named <see cref="Mutex"/>.
/// A Mutex created by an elevated (Admin) process gets an implicit mandatory-integrity-level ACL
/// that a later non-elevated copy can't properly synchronize against (and vice versa) — which let
/// two copies run side by side across the Admin elevation relaunch in <c>Program.cs</c>. A file
/// under %LocalAppData% has no such gotcha: both an elevated and unelevated process of the same
/// Windows user share the same AppData access, and NTFS sharing violations apply regardless of
/// integrity level.
/// </summary>
public static class SingleInstance
{
    private static readonly string LockPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LagDoctor", "instance.lock");

    /// <summary>
    /// Returns an open handle that must be kept alive — and disposed on exit — while this is the
    /// only running instance; returns null if another instance already holds the lock.
    /// </summary>
    public static FileStream? TryAcquire()
    {
        try
        {
            string? dir = Path.GetDirectoryName(LockPath);
            if (dir != null) Directory.CreateDirectory(dir);
            return new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null; // already locked by another instance
        }
    }
}
