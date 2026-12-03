using LaunchkeyPlayer.Core;

namespace LaunchkeyPlayer;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var instance = new Mutex(true, @"Local\Studio13.LaunchkeyPlayer.Instance", out bool first);
        using var showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Studio13.LaunchkeyPlayer.Show");
        using var exitRequest = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Studio13.LaunchkeyPlayer.Exit");
        if (!first)
        {
            if (args.Contains("--exit")) exitRequest.Set(); else showRequest.Set();
            return;
        }
        if (args.Contains("--exit")) { instance.ReleaseMutex(); return; }
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => AppFiles.Log("UI error: " + e.Exception);
        try
        {
            AppFiles.Log("Launchkey Player 0.1.6 starting: " + Environment.ProcessPath);
            using var player = new PlayerController(PlayerSettings.Load(AppFiles.SettingsPath));
            using var form = new PlayerForm(player);
            using var context = new ApplicationContext();
            form.FormClosed += (_, _) => context.ExitThread();
            using var activation = new System.Windows.Forms.Timer { Interval = 250 };
            activation.Tick += (_, _) =>
            {
                if (exitRequest.WaitOne(0)) form.ExitPlayer();
                else if (showRequest.WaitOne(0)) form.Reveal();
            };
            activation.Start();
            // Force a UI handle and synchronization context even when starting hidden.
            _ = form.Handle;
            if (!args.Contains("--tray")) form.Show();
            player.Start();
            // A MainForm-based context automatically shows the form, including --tray starts.
            Application.Run(context);
            AppFiles.Log("Launchkey Player exited");
        }
        catch (Exception ex)
        {
            AppFiles.Log("Startup failed: " + ex);
            MessageBox.Show("Launchkey Player could not start.\n\n" + ex.Message +
                "\n\nDetails: " + Path.Combine(AppFiles.DirectoryPath, "player.log"),
                "Launchkey Player", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { instance.ReleaseMutex(); }
    }
}
