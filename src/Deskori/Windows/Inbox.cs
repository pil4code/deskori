using Windows.ApplicationModel;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Deskori.Windows;

internal record SystemAlert(uint Id, string App, string Title, string Body, DateTimeOffset At);
internal record InboxResult(string Status, SystemAlert[] Items);

/// <summary>Windows grants listener access to packages with the capability. No system
/// notifications are persisted. Request permission only on the explicit consent action.</summary>
internal static class Inbox
{
    // Require a click per run, even when Windows already grants this process access.
    private static bool connected;
    private static int generation;
    private static HashSet<uint> shown = [];

    public static InboxResult Disconnect()
    {
        connected = false;
        shown.Clear();
        generation++;
        return new("ask", []);
    }

    public static bool Packaged { get; } = IsPackaged();
    private static bool IsPackaged()
    {
        try { return !string.IsNullOrEmpty(Package.Current.Id.Name); }
        catch { return false; }
    }

    public static async Task<InboxResult> Read(bool request = false, uint? dismiss = null)
    {
        if (!connected && !request) return new("ask", []);
        int start = generation;
        try
        {
            var listener = UserNotificationListener.Current;
            var access = request ? await listener.RequestAccessAsync() : listener.GetAccessStatus();
            if (start != generation) return new("ask", []);
            if (access != UserNotificationListenerAccessStatus.Allowed)
            {
                Disconnect();
                return new(access == UserNotificationListenerAccessStatus.Denied ? "denied" : "ask", []);
            }
            connected = true;
            if (dismiss.HasValue && shown.Contains(dismiss.Value)) listener.RemoveNotification(dismiss.Value);
            List<SystemAlert> result = [];
            var alerts = await listener.GetNotificationsAsync(NotificationKinds.Toast);
            foreach (var alert in alerts.OrderByDescending(x => x.CreationTime))
            {
                try
                {
                    var binding = alert.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
                    if (binding == null) continue;
                    var lines = binding.GetTextElements().Select(x => x.Text).ToArray();
                    var app = alert.AppInfo?.DisplayInfo?.DisplayName ?? "Windows";
                    result.Add(new(alert.Id, app, lines.FirstOrDefault() ?? app, string.Join(" ", lines.Skip(1)), alert.CreationTime));
                }
                catch { /* a notification or its app can disappear mid-enumeration */ }
            }
            if (start != generation) return new("ask", []);
            shown = result.Select(x => x.Id).ToHashSet();
            return new("allowed", result.ToArray());
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine(e);
            Disconnect();
            return new(Packaged ? "unavailable" : "portable", []);
        }
    }
}
