namespace DemoView;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        using var one = new Mutex(true, @"Local\DemoView", out var first);
        ApplicationConfiguration.Initialize();
        if (!first)
        {
            MessageBox.Show("DemoView เปิดอยู่แล้ว ดูที่ไอคอนมุมขวาล่างของจอ", "DemoView", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Application.ThreadException += (_, e) => Log.Write("Error: " + e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("Crash: " + e.ExceptionObject);
        Log.Write($"DemoView {Application.ProductVersion} on {Environment.OSVersion.VersionString}");
        Application.Run(new TrayApp(Options.Parse(args)));
    }
}
