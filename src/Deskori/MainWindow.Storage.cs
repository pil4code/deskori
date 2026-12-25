using System.Text.Json;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    private sealed record Stored(StorageScan Scan, long? Used, bool Bin, StorageGrowth? Growth, StorageGuard Guard)
    {
        public string? Locked(string path) => Bin ? Guard.Why(path) : "This drive has no Recycle Bin. Remove it in File Explorer instead.";
        public object Show(string? id = null) => new
        {
            Scan.Path, Scan.At, Scan.Folders, Scan.Denied, Scan.Links, Scan.Online, Used, Growth, Bin, View = Scan.View(id, Locked)
        };
    }
    private Stored? stored;
    private string? storageFolder;
    private (string Path, CancellationTokenSource Stop)? storageJob;
    private StorageProgress? storageProgress;
    private bool storageMoving;
    private long storageSeen;

    /// <summary>A big drive takes some memory, so let it go a while after the person left the page.</summary>
    private void StorageStep(long time)
    {
        if (stored == null || storageMoving || page == "storage" && Visible && WindowState != FormWindowState.Minimized) { storageSeen = time; return; }
        if (time - storageSeen < 15 * 60000) return;
        stored = null;
        Push("storage", new { Kind = "forgotten" });
    }

    private async Task<object?> StorageFeature(string command, JsonElement p)
    {
        switch (command)
        {
            case "storage.state":
            {
                var drives = await Task.Run(Telemetry.Drives);
                return new { Drives = drives, Folder = storageFolder, Busy = storageJob?.Path, Progress = storageJob == null ? null : storageProgress, Shown = stored?.Show() };
            }
            case "storage.pick":
            {
                await Task.Yield(); // never open a dialog from inside a browser event
                using var picker = new FolderBrowserDialog { Description = "Choose a folder to look into", UseDescriptionForTitle = true, ShowNewFolderButton = false };
                if (picker.ShowDialog(this) != DialogResult.OK) return null;
                return storageFolder = await Task.Run(() => StoragePlace(picker.SelectedPath));
            }
            case "storage.scan":
            {
                string drive = p.Text("drive", 3, false);
                string place = drive.Length == 0 ? storageFolder ?? throw new InvalidOperationException("Choose a folder first.") : drive;
                if (drive.Length > 0 && !await Task.Run(() => Telemetry.Drives().Any(d => d.Root == drive))) throw new InvalidOperationException("That drive is no longer available.");
                if (storageJob != null || storageMoving) throw new InvalidOperationException("Wait until the current scan is done, or stop it first.");
                _ = ScanStorage(place);
                return null;
            }
            case "storage.cancel": storageJob?.Stop.Cancel(); return null;
            case "storage.open": return Current().Show(p.Text("id", 64, false));
            case "storage.reveal": Integration.RevealFile(Current().Scan.Find(p.Text("id", 64)).Path); return null;
            case "storage.recycle":
            {
                string id = p.Text("id", 64);
                var now = Current();
                if (storageJob != null || storageMoving) throw new InvalidOperationException("Wait until the current scan is done, or stop it first.");
                NotBusy(); // a tidy may be moving files into this folder
                var item = now.Scan.Find(id);
                if (now.Locked(item.Path) is { } why) throw new InvalidOperationException(why);
                storageMoving = true;
                try
                {
                    await Task.Run(() => (item.File == null ? recycleFolder : recycleFile)(now.Scan.Unchanged(id, CancellationToken.None)));
                    return now.Show(now.Scan.Remove(id));
                }
                finally { storageMoving = false; }
            }
            case "storage.forget":
                await Task.Run(new StorageHistory(directory).Clear);
                if (stored != null) stored = stored with { Growth = null };
                return null;
        }
        throw new ArgumentException("Unknown command.");
    }

    private Stored Current() => stored ?? throw new InvalidOperationException("Scan again first.");

    private static string StoragePlace(string path)
    {
        path = StorageScan.RealPath(Path.GetFullPath(path), true);
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || new DriveInfo(Path.GetPathRoot(path)!).DriveType is not (DriveType.Fixed or DriveType.Removable))
            throw new InvalidOperationException("Choose a folder on a drive that is connected to this PC. Network folders are not supported.");
        if (!Directory.Exists(path)) throw new InvalidOperationException("That folder has moved or was deleted.");
        return path;
    }

    private async Task ScanStorage(string place)
    {
        using var stop = new CancellationTokenSource();
        storageJob = (place, stop);
        storageProgress = null;
        void Leave(object? sender, FormClosedEventArgs e) => stop.Cancel();
        FormClosed += Leave;
        IProgress<StorageProgress> steps = new Progress<StorageProgress>(step =>
        {
            if (storageJob?.Stop != stop) return;
            storageProgress = step;
            Push("storage", new { Kind = "progress", Progress = step });
        });
        string kind = "done";
        string? error = null;
        try
        {
            stored = await Task.Run(() =>
            {
                string path = StoragePlace(place);
                var scan = StorageScan.Run(path, steps.Report, stop.Token);
                var drive = new DriveInfo(Path.GetPathRoot(path)!);
                long? used = path == drive.Name ? drive.TotalSize - drive.TotalFreeSpace : null;
                var growth = new StorageHistory(directory).Replace(StorageHistory.Summary(path, scan.At, scan.Root.Bytes, scan.Top()));
                return new Stored(scan, used, drive.DriveType == DriveType.Fixed, growth, SafeStorage());
            });
            storageSeen = Environment.TickCount64;
        }
        catch (OperationCanceledException) { kind = "stopped"; }
        catch (Exception e) { (kind, error) = ("failed", e is InvalidOperationException ? e.Message : FileReads.Why(e)); }
        finally
        {
            FormClosed -= Leave;
            storageJob = null;
        }
        Push("storage", new { Kind = kind, Error = error });
    }

    private StorageGuard SafeStorage()
    {
        static string At(Environment.SpecialFolder place) => Environment.GetFolderPath(place);
        string profile = At(Environment.SpecialFolder.UserProfile), local = At(Environment.SpecialFolder.LocalApplicationData), users = Path.GetDirectoryName(profile) ?? "";
        string[] accounts = [];
        try { if (users.Length > 3) accounts = Directory.GetDirectories(users); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        static string Set(string name) => Environment.GetEnvironmentVariable(name) ?? "";
        string roaming = At(Environment.SpecialFolder.ApplicationData);
        // Scans show real places, so folders that were moved or linked elsewhere are named by both.
        return new(SafeMove.WithReal([At(Environment.SpecialFolder.Windows), At(Environment.SpecialFolder.ProgramFiles), At(Environment.SpecialFolder.ProgramFilesX86), At(Environment.SpecialFolder.CommonApplicationData), Path.GetFullPath(directory), Path.Combine(roaming, "Microsoft")]),
            SafeMove.WithReal([.. accounts, profile, local, Path.Combine(profile, "AppData", "LocalLow"), Path.Combine(profile, "Downloads"), Places.Downloads() ?? "", Set("OneDrive"), Set("OneDriveConsumer"), Set("OneDriveCommercial"),
                roaming, Path.Combine(local, "Microsoft"), Path.Combine(local, "Packages"), At(Environment.SpecialFolder.DesktopDirectory),
                At(Environment.SpecialFolder.MyDocuments), At(Environment.SpecialFolder.MyPictures), At(Environment.SpecialFolder.MyMusic), At(Environment.SpecialFolder.MyVideos),
                Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), Environment.ProcessPath ?? ""]));
    }
}
