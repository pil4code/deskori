#if DEBUG
using System.Runtime.InteropServices;
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint surface, int how);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint window, int what);

    /// <summary>Real notes on the desktop, off screen and without the focus.</summary>
    private async Task VerifyStickies(Checker t)
    {
        string output = Environment.GetEnvironmentVariable("DESKORI_CHECKS") ?? directory;
        async Task Until(Func<bool> done, string message)
        {
            for (int i = 0; i < 80 && !done(); i++) await Task.Delay(50);
            t.Check(done(), message);
        }
        async Task Picture(StickyWindow window, string name)
        {
            window.Refresh();
            foreach (Control part in window.Controls) part.Refresh();
            await Task.Delay(50);
            using var picture = new Bitmap(window.Width, window.Height);
            using (var g = Graphics.FromImage(picture)) { nint surface = g.GetHdc(); PrintWindow(window.Handle, surface, 0); g.ReleaseHdc(surface); }
            picture.Save(Path.Combine(output, name + ".png"));
        }
        Note Saved(string id) => new LocalStore(directory).Current.Notes.Single(n => n.Id == id);
        var now = DateTimeOffset.Now;
        Commit(new Workspace { Notes = [new("trip", "Weekend trip", "Leave at nine.\n- [ ] Tent\n- [x] Map\n- [ ] Water bottles", false, now), new("idea", "", "A thought", false, now)] });
        await t.Open("notes");
        await t.WaitFor("document.querySelector('[aria-label=\"Put on desktop\"]')");
        await t.Js("document.querySelector('[aria-label=\"Put on desktop\"]').click()");
        await Until(() => stickies.Count == 1, "the page puts a note on the desktop");
        await t.Api("sticky.open", new { id = "idea" });
        await t.Api("sticky.open", new { id = "trip" });
        await Until(() => stickies.Count == 2, "both notes are on the desktop once");
        var trip = stickies["trip"];
        t.Check(trip.Paper.Text == "Leave at nine.\n☐ Tent\n☑ Map\n☐ Water bottles" && !trip.Pending, "checklist lines have boxes and nothing is written back");
        t.Check(stickies.Values.All(w => !Screen.AllScreens.Any(s => s.Bounds.IntersectsWith(w.Bounds)) && !w.TopMost && (GetWindowLongW(w.Handle, -20) & 0x80) != 0 && GetForegroundWindow() != w.Handle), "notes stay off screen here, take no focus and are not in Alt + Tab");
        t.Check(Screen.AllScreens.Any(s => s.WorkingArea.Contains(trip.Wanted)), "their real place is on a screen");

        // A real click on a box, then real typing.
        void Click(Point at) => SendMessageW(trip.Paper.Handle, 0x201, 1, at.Y << 16 | at.X & 0xFFFF);
        var box = trip.Paper.GetPositionFromCharIndex(15);
        t.Check(trip.Paper.BoxAt(new(box.X + 4, box.Y + 6)) == 15 && trip.Paper.BoxAt(new(box.X + 60, box.Y + 6)) == -1, "only the box itself can be ticked");
        Click(new(box.X + 4, box.Y + 6));
        await Until(() => Saved("trip").Body.Contains("- [x] Tent"), "a click ticks a box and it is saved");
        trip.Paper.Select(trip.Paper.TextLength, 0);
        t.Check(trip.Paper.Continue(), "Enter continues a checklist");
        foreach (char c in "Käse") SendMessageW(trip.Paper.Handle, 0x102, c, 0);
        await Until(() => Saved("trip").Body.EndsWith("\n- [ ] Käse"), "typing on the desktop is saved in the note");
        await t.WaitFor("document.querySelector('.noteCard')?.textContent.includes('Käse')||[...document.querySelectorAll('.noteCard')].some(n=>n.textContent.includes('Käse'))");
        t.Check(trip.Paper.Continue() && trip.Paper.Continue() && trip.Paper.Text.EndsWith("Käse\n"), "Enter on an empty item ends the list");
        trip.Paper.Undo();
        t.Check(trip.Paper.CanUndo, "undo works on the desktop");
        await Task.Delay(900);
        await t.Api("note.check", new { id = "trip", line = 2 });
        t.Check(trip.Paper.Text.Contains("☐ Map"), "ticking on the page changes the desktop");
        await Picture(trip, "sticky");

        // Both open at once. The page never saw the latest words on the desktop, which are not even saved yet.
        await t.Js("[...document.querySelectorAll('.noteCard .noteContent')].find(b=>b.textContent.includes('A thought')).click()");
        await t.WaitFor("document.querySelector('dialog textarea')");
        var idea = stickies["idea"];
        idea.Paper.Select(idea.Paper.TextLength, 0);
        idea.Paper.SelectedText = " about boats";
        idea.Flush();
        await t.WaitFor("document.querySelector('dialog textarea').value==='A thought about boats'");
        t.Check(true, "an open editor follows the desktop");
        await t.Js("(e=>{Object.getOwnPropertyDescriptor(Object.getPrototypeOf(e),'value').set.call(e,'Something else');e.dispatchEvent(new Event('input',{bubbles:true}))})(document.querySelector('dialog textarea'))");
        idea.Paper.Select(idea.Paper.TextLength, 0);
        idea.Paper.SelectedText = " and trains";
        t.Check(idea.Pending, "the last words are not saved yet");
        await t.Js("document.querySelector('dialog [type=submit]').click()");
        await Until(() => Saved("idea").Body == "Something else", "the last one to save wins");
        t.Check(store.Current.Notes.Any(n => n.Id != "idea" && n.Body == "A thought about boats and trains") && idea.Paper.Text == "Something else", "the other text is kept as its own note");

        // A checklist takes more room saved than shown, so the note can be full while typing.
        string rows = string.Concat(Enumerable.Repeat("- [ ] ab\n", 3300));
        Commit(store.Current with { Notes = [new("full", "Full", rows + new string('x', Stickies.MostText - rows.Length - 5), false, now), .. store.Current.Notes] });
        await t.Api("sticky.open", new { id = "full" });
        var full = stickies["full"].Paper;
        full.Select(full.TextLength, 0);
        foreach (char c in "abcdefg") SendMessageW(full.Handle, 0x102, c, 0);
        t.Check(full.Text.EndsWith("xabcde") || full.Text.EndsWith("xabcdeg"), "a full note refuses more text and keeps what was typed: " + full.Text[^12..]);
        await t.Api("note.delete", new { id = "full" });

        // Color, place, restart, removal.
        Keep(Stickies.Change(store.Current, "trip", k => k with { Color = "blue", Front = true }));
        trip.Remember(new(trip.Wanted.X - 40, trip.Wanted.Y + 30, trip.Wanted.Width + 80, trip.Wanted.Height));
        var place = store.Current.Stickies.Single(k => k.Id == "trip");
        t.Check(place is { Color: "blue", Front: true, Height: Stickies.UsualHeight } && place.Width > Stickies.UsualWidth && !trip.TopMost, "color, size and place are remembered");
        await Picture(trip, "sticky-blue");
        idea.Paper.Select(0, 0);
        idea.Paper.SelectedText = "Last words. ";
        EndStickies();
        layingOut = false; laid = default;
        t.Check(stickies.Count == 0 && trip.IsDisposed && Saved("idea").Body == "Last words. Something else", "closing Deskori saves what was typed a moment ago");
        SyncStickies();
        t.Check(stickies.Count == 2 && stickies["trip"].Wanted.X == place.X && stickies["idea"].Paper.Text.StartsWith("Last words"), "notes come back after a restart");
        stickies["trip"].Close(); // as with Alt + F4
        await Until(() => !stickies.ContainsKey("trip") && store.Current.Stickies.Length == 1, "closing it takes it off the desktop");
        t.Check(store.Current.Notes.Any(n => n.Id == "trip"), "the note itself stays");
        var last = stickies["idea"];
        await t.Api("note.delete", new { id = "idea" });
        t.Check(last.IsDisposed && stickies.Count == 0 && store.Current.Stickies.Length == 0, "deleting the note closes its window");
        await t.Capture("stickies");
        Commit(new Workspace());
    }
}
#endif
