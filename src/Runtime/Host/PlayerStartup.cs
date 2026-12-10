#if NETDOT2D_PLAYER_BUILD
using System.Runtime.InteropServices;
using System.Text;
using NetDot2D.Native;

namespace NetDot2D.Runtime;

internal static class PlayerStartup
{
    public static int Run(string[] args)
    {
        if (args is ["-h" or "--help"] or ["capture", ..]) return Player.Run(args);

        string? logPath = null;
        var stdout = Console.Out;
        var stderr = Console.Error;
        bool graphical = Console.IsErrorRedirected && (args.Length == 0 || args[0] == "--");
        StreamWriter? file = null;
        try
        {
            var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
            if (baseDir.Length != 0)
            {
                var folder = Directory.CreateDirectory(Path.Combine(baseDir,"NetDot2D","logs")).FullName;
                var path = Path.Combine(folder, "player-"+Environment.ProcessId+".log");
                file = new StreamWriter(path) { AutoFlush = true };
                logPath = path;
                var shared = TextWriter.Synchronized(file);
                Console.SetOut(new TeeWriter(stdout,shared));
                Console.SetError(new TeeWriter(stderr,shared));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stderr.WriteLine("Could not open the player log: "+e.Message);
        }

        try
        {
            int result;
            try { result = Player.Run(args); }
            catch (Exception e) { Console.Error.WriteLine(e); result = 1; }
            if (result != 0 && graphical)
            {
                string message = "The game could not start.";
                if (logPath is not null) message += "\nDetails: "+logPath;
                ShowError(message);
            }
            return result;
        }
        finally
        {
            Console.SetOut(stdout);
            Console.SetError(stderr);
            try { file?.Dispose(); } catch (IOException) { }
        }
    }

    private static void ShowError(string message)
    {
        if (OperatingSystem.IsWindows())
        {
            MessageBoxW(0,message,"NetDot2D",0x10);
            return;
        }
        if (OperatingSystem.IsLinux() &&
            string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")) &&
            string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
            return;
        try { _=DialogNative.s2_show_startup_error(message); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { Console.Error.WriteLine(message); }
    }

    [DllImport("user32.dll", ExactSpelling=true, CharSet=CharSet.Unicode)]
    private static extern int MessageBoxW(nint window,string text,string caption,uint type);

    private sealed class TeeWriter(TextWriter terminal,TextWriter log) : TextWriter
    {
        public override Encoding Encoding => terminal.Encoding;
        public override void Write(char value) { terminal.Write(value); try { log.Write(value); } catch (IOException) { } }
        public override void Write(string? value) { terminal.Write(value); try { log.Write(value); } catch (IOException) { } }
        public override void WriteLine(string? value) { terminal.WriteLine(value); try { log.WriteLine(value); } catch (IOException) { } }
    }
}
#endif
