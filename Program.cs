namespace frm_lag_doctor;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        using var singleInstanceMutex = new Mutex(true, "Global\\LagDoctor_SingleInstance_8F3C2A1D", out bool isFirstInstance);
        if (!isFirstInstance)
        {
            MessageBox.Show("LagDoctor đang chạy rồi. Mỗi bản sao thêm chỉ nhân đôi tải CPU/RAM/handles mà công cụ này đang đi chẩn đoán.",
                "LagDoctor", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
