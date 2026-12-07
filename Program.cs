using frm_lag_doctor.Core;

namespace frm_lag_doctor;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        bool startHidden = args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));

        using var singleInstanceMutex = new Mutex(true, "Global\\LagDoctor_SingleInstance_8F3C2A1D", out bool isFirstInstance);
        if (!isFirstInstance)
        {
            // A --tray launch at Windows logon racing an already-running copy is routine, not a user
            // action, so it should just exit quietly instead of popping up a message box at every boot.
            if (!startHidden)
            {
                MessageBox.Show("LagDoctor đang chạy rồi. Mỗi bản sao thêm chỉ nhân đôi tải CPU/RAM/handles mà công cụ này đang đi chẩn đoán.",
                    "LagDoctor", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            return;
        }

        // Try to start elevated so diagnostics/fixes can see every process on the machine, not just
        // this user's own. A silent --tray launch at logon skips this: an unattended UAC prompt would
        // just block the background start. If the user declines UAC, fall back to running unprivileged
        // (the single-instance lock is released first so the new elevated copy, if any, isn't blocked
        // by this one still holding it).
        if (!startHidden && !AdminHelper.IsRunningAsAdmin())
        {
            singleInstanceMutex.ReleaseMutex();
            if (AdminHelper.TryRelaunchElevated(args)) return;
            singleInstanceMutex.WaitOne();
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(startHidden));
    }
}
