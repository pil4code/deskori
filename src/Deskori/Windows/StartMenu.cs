namespace Deskori.Windows;

internal record StartApp(string Id, string Name);

/// <summary>Everything in the Windows "All apps" list, including Store apps.</summary>
internal static class StartMenu
{
    private static StartApp[] apps = [];

    internal static Task<T> OnShellThread<T>(Func<T> action)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { done.SetResult(action()); }
            catch (Exception e) { done.SetException(e); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); // the Shell object needs it
        thread.Start();
        return done.Task;
    }

    public static bool Known(string id) => apps.Any(a => a.Id == id);

    public static Task<StartApp[]> Read() => OnShellThread(() =>
    {
        List<StartApp> found = [];
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!)!;
        foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items())
        {
            string name = item.Name, id = item.Path;
            if (name.Length == 0 || id.Length == 0 || id.StartsWith("http", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("uninstall", StringComparison.OrdinalIgnoreCase)) continue;
            found.Add(new(id, name));
        }
        return apps = [.. found.DistinctBy(a => a.Id).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    });

    public static void Launch(string id)
    {
        if (!Known(id)) throw new InvalidOperationException("Refresh the app list and try again.");
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(@"shell:AppsFolder\" + id) { UseShellExecute = true });
    }
}
