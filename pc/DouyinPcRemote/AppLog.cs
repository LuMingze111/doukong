using System.Text;

namespace DouyinPcRemote;

public static class AppLog
{
    private static readonly object Gate = new();

    public static void Write(string message)
    {
        string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}";
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                FileInfo info = new(AppPaths.LogFile);
                if (info.Exists && info.Length > 512 * 1024)
                {
                    string old = AppPaths.LogFile + ".old";
                    File.Delete(old);
                    File.Move(AppPaths.LogFile, old);
                }
                File.AppendAllText(AppPaths.LogFile, line + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never break the remote.
        }
    }
}
