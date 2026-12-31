namespace DemoView;

// %LOCALAPPDATA%\DemoView\demoview.log, started again when it passes 1 MB.
public static class Log
{
    public static readonly string File = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DemoView", "demoview.log");
    static readonly Lock Gate = new();

    public static void Write(string text)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(File)!);
                var f = new FileInfo(File);
                if (f.Exists && f.Length > 1_000_000) f.Delete();
                System.IO.File.AppendAllText(File, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {text}{Environment.NewLine}");
            }
        }
        catch { } // a log that cannot be written never stops a demonstration
    }
}
