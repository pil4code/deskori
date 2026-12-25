using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    private readonly Dictionary<string, StickyWindow> stickies = [];
    private (Note[]? Notes, Sticky[]? Stickies) laid; // what the windows show now
    private bool layingOut;

    private object? StickyFeature(string command, string id)
    {
        switch (command)
        {
            case "sticky.open":
                var screen = Screen.FromControl(this);
                Commit(Stickies.Open(store.Current, id, screen.WorkingArea, DeviceDpi / 96d));
                if (!verify && stickies.TryGetValue(id, out var window)) { window.Activate(); window.Paper.Focus(); }
                return null;
            case "sticky.close": Commit(Stickies.Close(store.Current, id)); return null;
        }
        throw new ArgumentException("Unknown command.");
    }

    /// <summary>Makes the windows on the desktop match what is saved. Called after every change, so it does nothing when notes stayed the same.</summary>
    private void SyncStickies()
    {
        if (quitting || IsDisposed || layingOut) return;
        layingOut = true;
        try
        {
            // Closing a window writes its last words, which changes the notes once more.
            while (store.Current is var state && (!ReferenceEquals(laid.Notes, state.Notes) || !ReferenceEquals(laid.Stickies, state.Stickies)))
            {
                laid = (state.Notes, state.Stickies);
                var wanted = Stickies.Keep(state.Stickies, state.Notes);
                foreach (var gone in stickies.Keys.Except(wanted.Select(k => k.Id)).ToArray())
                {
                    stickies.Remove(gone, out var old);
                    old!.Dismiss();
                }
                foreach (var sticky in wanted)
                {
                    var note = state.Notes.First(n => n.Id == sticky.Id);
                    if (stickies.TryGetValue(sticky.Id, out var open)) { open.Apply(sticky, note); continue; }
                    var window = new StickyWindow(sticky, note, new(
                        (id, body) => Keep(Stickies.Write(store.Current, id, body, DateTimeOffset.Now)),
                        (id, change) => Keep(Stickies.Change(store.Current, id, change)),
                        id => Keep(Stickies.Close(store.Current, id)),
                        () => Go("notes")), Icon, verify, stickies.Count);
                    stickies[sticky.Id] = window;
                    window.Show();
                }
            }
        }
        finally { layingOut = false; }
    }

    private void FlushStickies() { foreach (var window in stickies.Values.ToArray()) window.Flush(); }

    /// <summary>The windows close, their places stay saved for the next start.</summary>
    private void EndStickies()
    {
        layingOut = true;
        foreach (var window in stickies.Values.ToArray()) window.Dismiss();
        stickies.Clear();
    }
}
