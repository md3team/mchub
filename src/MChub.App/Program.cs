using System.Text;

namespace MChub.App;

/// <summary>原生版 MChub 入口：WinForms 现代表单，无任何 WebView2 依赖。</summary>
internal static class Program
{
    [STAThread]
    private static void Main()
    {
        try
        {
            Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
            ApplicationConfiguration.Initialize();
            App.LoadLocal();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) => WriteError(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, e) => WriteError(e.ExceptionObject as Exception);
            Application.Run(new MainForm());
        }
        catch (Exception ex)
        {
            WriteError(ex);
            try { MessageBox.Show("MChub 启动失败：\n" + ex.Message, "MChub", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
        }
    }

    private static void WriteError(Exception? ex)
    {
        if (ex is null) return;
        try
        {
            Directory.CreateDirectory(App.NativeDir);
            File.AppendAllText(Path.Combine(App.NativeDir, "native-error.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + ex + "\n\n", Encoding.UTF8);
        }
        catch { }
    }
}
