using Switchboard.Core;

namespace Switchboard;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        const string appId = "Switchboard.Desktop.v1";
        string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Switchboard");
        bool verify = false;
#if DEBUG
        verify = args.Contains("--verify-ui");
        if (verify) directory = Path.Combine(AppContext.BaseDirectory, "test-workspace");
#endif
        string key = appId + (verify ? ".Checks" : "");
        using var single = new Mutex(true, @"Local\" + key, out bool first);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + key + ".Show");
        if (!first)
        {
            if (!args.Contains("--tray")) show.Set();
            return;
        }

        try
        {
            var store = new LocalStore(directory);
            using var form = new MainWindow(directory, store, args.Contains("--tray"), verify);
            var observer = ThreadPool.RegisterWaitForSingleObject(show, (_, _) =>
            {
                if (form.IsHandleCreated && !form.IsDisposed)
                    try { form.BeginInvoke(form.Reveal); } catch (InvalidOperationException) { }
            }, null, Timeout.Infinite, false);
            try { Application.Run(form); }
            finally { observer.Unregister(null); }
        }
        catch (Exception ex)
        {
            if (verify) File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "check-error.txt"), ex.ToString());
            else MessageBox.Show("Could not start Switchboard.\n\n" + ex.Message,
                "Switchboard", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.ExitCode = 1;
        }
    }
}
