using System.Runtime.InteropServices;
using Deskori.Core;

namespace Deskori;

/// <summary>What a note on the desktop can ask for.</summary>
internal sealed record StickyHost(Action<string, string> Write, Action<string, Func<Sticky, Sticky>> Change, Action<string> TakeOff, Action OpenNotes);

/// <summary>One note as a small paper on the desktop. Drag the top to move it, any edge to resize it.</summary>
internal sealed class StickyWindow : Form
{
    private static readonly Dictionary<string, (Color Paper, Color Top, string Name)> Papers = new()
    {
        ["peach"] = (Color.FromArgb(255, 241, 219), Color.FromArgb(255, 226, 188), "Peach"), ["aqua"] = (Color.FromArgb(221, 246, 237), Color.FromArgb(191, 235, 220), "Mint"),
        ["blue"] = (Color.FromArgb(225, 239, 255), Color.FromArgb(196, 222, 253), "Blue"), ["pink"] = (Color.FromArgb(255, 231, 243), Color.FromArgb(252, 206, 230), "Pink"),
        ["iris"] = (Color.FromArgb(236, 232, 255), Color.FromArgb(216, 208, 253), "Violet")
    };
    private static readonly Color Ink = Color.FromArgb(38, 35, 52), Faint = Color.FromArgb(84, 80, 104);
    private readonly StickyHost host;
    private readonly bool unseen;
    private readonly int number;
    private readonly PaperText text = new();
    private readonly Button list, more, front, off;
    private readonly ToolTip tips = new();
    private readonly ContextMenuStrip menu = new();
    private readonly System.Windows.Forms.Timer saving = new() { Interval = 700 }, settling = new() { Interval = 1500 };
    private Sticky place;
    private string title = "", body = "";
    private bool filling, dismissed;
    private Font? titleFont;

    /// <param name="unseen">For checks on a PC someone is using: stays off every screen and is never activated.</param>
    public StickyWindow(Sticky sticky, Note note, StickyHost host, Icon? icon, bool unseen, int number)
    {
        (this.host, this.unseen, this.number, place) = (host, unseen, number, sticky);
        Icon = icon;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = MaximizeBox = MinimizeBox = false;
        DoubleBuffered = ResizeRedraw = KeyPreview = true;
        Button Make(string name, string glyph, Action run)
        {
            var button = new Button { Text = glyph, AccessibleName = name, FlatStyle = FlatStyle.Flat, UseCompatibleTextRendering = false, ForeColor = Faint, Cursor = Cursors.Hand, TabStop = true, UseMnemonic = false };
            button.FlatAppearance.BorderSize = 0;
            button.Click += (_, _) => run();
            tips.SetToolTip(button, name);
            return button;
        }
        list = Make("Checklist", "\uE9D5", () => { text.ToggleList(); text.Focus(); });
        more = Make("Color and more", "\uE712", () => menu.Show(more!, new Point(0, more!.Height)));
        front = Make("Keep in front", "\uE718", () => host.Change(place.Id, k => k with { Front = !k.Front }));
        off = Make("Take off the desktop. The note stays in Deskori.", "\uE8BB", () => BeginInvoke(() => host.TakeOff(place.Id)));
        text.AccessibleName = "Note text";
        text.TextChanged += (_, _) =>
        {
            if (filling) return;
            int length = Stickies.Save(text.Text).Length;
            if (length > Stickies.MostText) { filling = true; text.Undo(); filling = false; System.Media.SystemSounds.Beep.Play(); return; }
            // Undo takes back a whole run of typing. Close to the limit it may only take the last key.
            if (length > Stickies.MostText - 100) text.EndStep();
            // Not restarted by every key, so long typing is saved on the way.
            if (!saving.Enabled) saving.Start();
        };
        text.LostFocus += (_, _) => Flush();
        Controls.AddRange([text, list, more, front, off]);
        foreach (var (key, paper) in Papers)
        {
            var swatch = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(swatch)) { using var fill = new SolidBrush(paper.Top); using var line = new Pen(Color.FromArgb(120, 120, 135)); g.FillRectangle(fill, 1, 1, 13, 13); g.DrawRectangle(line, 1, 1, 13, 13); }
            menu.Items.Add(new ToolStripMenuItem(paper.Name, swatch, (_, _) => host.Change(place.Id, k => k with { Color = key })) { Tag = key });
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Open Notes in Deskori", null, (_, _) => host.OpenNotes());
        menu.Items.Add("Take off the desktop", null, (_, _) => BeginInvoke(() => host.TakeOff(place.Id)));
        menu.Opening += (_, _) => { foreach (var item in menu.Items.OfType<ToolStripMenuItem>()) if (item.Tag is string key) { item.Checked = key == place.Color; item.AccessibleName = Papers[key].Name + (item.Checked ? ", current color" : ""); } };
        ContextMenuStrip = menu;
        saving.Tick += (_, _) => Flush();
        settling.Tick += (_, _) => { settling.Stop(); Place(); };
        Bounds = new(unseen ? -16000 : sticky.X, unseen ? -16000 : sticky.Y, 10, 10); // the screen it is created on decides its scale
        _ = Handle;
        Dress();
        Place();
        Apply(sticky, note);
    }

    protected override bool ShowWithoutActivation => true;
    private double Zoom => DeviceDpi / 96d;
    private int S(double value) => (int)Math.Round(value * Zoom);
    /// <summary>Where it belongs, also while checks keep it off the screen.</summary>
    internal Rectangle Wanted { get; private set; }
    internal PaperText Paper => text;
    internal bool Pending => saving.Enabled;

    /// <summary>Shows the current state of the note. Its own unsaved typing is always written before anything else can change the note.</summary>
    public void Apply(Sticky sticky, Note note)
    {
        bool moved = (sticky.X, sticky.Y, sticky.Width, sticky.Height) != (place.X, place.Y, place.Width, place.Height), dressed = sticky.Color != place.Color;
        place = sticky;
        if (dressed) Dress();
        if (moved) Place();
        if (TopMost != sticky.Front && !unseen) TopMost = sticky.Front;
        front.Text = sticky.Front ? "\uE841" : "\uE718";
        front.ForeColor = sticky.Front ? Ink : Faint;
        front.AccessibleName = sticky.Front ? "Stop keeping in front" : "Keep in front";
        tips.SetToolTip(front, front.AccessibleName);
        if (title != note.Title || Text == "")
        {
            title = note.Title;
            Text = "Deskori note" + (title == "" ? "" : ": " + title);
            Invalidate();
        }
        if (body == note.Body && text.Tag != null) return;
        body = note.Body;
        text.Tag = true; // filled once
        filling = true;
        text.Fill(Stickies.Show(body));
        filling = false;
    }

    /// <summary>Saves what was typed. Text that was only looked at is never written back.</summary>
    public void Flush()
    {
        if (!saving.Enabled) return;
        saving.Stop();
        var next = Stickies.Save(text.Text);
        if (next == body) return;
        body = next;
        host.Write(place.Id, next);
    }

    public void Dismiss() { Flush(); dismissed = true; Close(); }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        Flush();
        // Alt + F4 takes it off the desktop like the button does.
        if (!dismissed && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; BeginInvoke(() => host.TakeOff(place.Id)); }
        base.OnFormClosing(e);
    }

    private void Place()
    {
        var size = new Size(S(place.Width), S(place.Height));
        Wanted = Stickies.Fit(new(new(place.X, place.Y), size), [.. Screen.AllScreens.OrderByDescending(s => s.Primary).Select(s => s.WorkingArea)]);
        Bounds = unseen ? new(-16000 + number * 700, -16000, Wanted.Width, Wanted.Height) : Wanted;
    }

    private void Dress()
    {
        var (paper, top, _) = Papers.GetValueOrDefault(place.Color, Papers["peach"]);
        BackColor = text.BackColor = paper;
        text.ForeColor = Ink;
        foreach (var button in new[] { list, more, front, off })
        {
            button.BackColor = top;
            button.FlatAppearance.MouseOverBackColor = ControlPaint.Dark(top, -0.25f);
            button.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(top, -0.1f);
        }
        int edge = ColorTranslator.ToWin32(ControlPaint.Dark(top, -0.2f));
        DwmSetWindowAttribute(Handle, 34, ref edge, 4);
        Fonts();
        Invalidate();
    }

    private void Fonts()
    {
        var old = (titleFont, text.Font, list.Font, off.Font);
        titleFont = new Font("Segoe UI Semibold", (float)(13 * Zoom), GraphicsUnit.Pixel);
        // The same letters as Segoe UI, and it has the boxes too, so a line never mixes fonts.
        filling = true;
        text.Font = new Font("Segoe UI Symbol", (float)(14.5 * Zoom), GraphicsUnit.Pixel);
        filling = false;
        var icons = new Font("Segoe MDL2 Assets", (float)(14 * Zoom), GraphicsUnit.Pixel);
        list.Font = more.Font = front.Font = icons;
        off.Font = new Font(icons.FontFamily, (float)(10.5 * Zoom), GraphicsUnit.Pixel);
        if (old.titleFont != null) { old.titleFont.Dispose(); old.Item2.Dispose(); old.Item3.Dispose(); old.Item4.Dispose(); }
        PerformLayout();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (off == null) return;
        int edge = S(5), side = S(27), x = ClientSize.Width - edge - side;
        foreach (var button in new[] { off, front, more, list }) { button.Bounds = new(x, S(4), side, side); x -= side; }
        int top = S(Stickies.HeaderHeight);
        text.Bounds = new(S(14), top + S(9), Math.Max(10, ClientSize.Width - S(14) - edge), Math.Max(10, ClientSize.Height - top - S(9) - S(8)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int top = S(Stickies.HeaderHeight);
        using (var fill = new SolidBrush(list.BackColor)) e.Graphics.FillRectangle(fill, 0, 0, Width, top);
        TextRenderer.DrawText(e.Graphics, title, titleFont, new Rectangle(S(12), 0, list.Left - S(14), top), Ink, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        e.Cancel = true;
        base.OnDpiChanged(e);
        Fonts();
        Bounds = e.SuggestedRectangle;
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        // A click on the top moves nothing. The note may only be here because its own screen is away.
        if (unseen || Bounds == Wanted) return;
        Remember(Bounds);
    }
    /// <summary>Only a move by hand is remembered. Windows also moves windows when a screen goes away.</summary>
    internal void Remember(Rectangle spot)
    {
        // Moving alone never changes the size, however the scale rounds.
        int Side(int now, int saved) => Math.Abs(now - S(saved)) <= 1 ? saved : (int)Math.Round(now / Zoom);
        int width = Side(spot.Width, place.Width), height = Side(spot.Height, place.Height);
        host.Change(place.Id, k => k with { X = spot.X, Y = spot.Y, Width = width, Height = height });
    }

    protected override bool ProcessCmdKey(ref Message message, Keys key)
    {
        if (key == (Keys.Control | Keys.W)) { BeginInvoke(() => host.TakeOff(place.Id)); return true; }
        return base.ProcessCmdKey(ref message, key);
    }

    protected override void WndProc(ref Message message)
    {
        const int WmNcHitTest = 0x84, WmNcDoubleClick = 0xA3, WmDisplayChange = 0x7E, WmGetMinMax = 0x24, WmNcRightUp = 0xA5;
        switch (message.Msg)
        {
            case WmNcHitTest:
                var at = PointToClient(new Point(unchecked((short)(long)message.LParam), unchecked((short)((long)message.LParam >> 16))));
                int edge = S(6), x = at.X < edge ? -1 : at.X >= ClientSize.Width - edge ? 1 : 0, y = at.Y < S(4) ? -1 : at.Y >= ClientSize.Height - edge ? 1 : 0;
                message.Result = (x, y) switch { (-1, -1) => 13, (1, -1) => 14, (-1, 1) => 16, (1, 1) => 17, (-1, 0) => 10, (1, 0) => 11, (0, -1) => 12, (0, 1) => 15, _ => at.Y < S(Stickies.HeaderHeight) ? 2 : 1 };
                return;
            case WmNcDoubleClick: return; // a double click on the top does not maximize
            case WmNcRightUp: menu.Show(MousePosition); return;
            case WmGetMinMax:
                base.WndProc(ref message);
                Marshal.WriteInt32(message.LParam, 24, S(Stickies.LeastWidth));
                Marshal.WriteInt32(message.LParam, 28, S(Stickies.LeastHeight));
                return;
            case WmDisplayChange: settling.Stop(); settling.Start(); break; // once the screens have settled
        }
        base.WndProc(ref message);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ClassStyle |= 0x20000; // a soft shadow
            parameters.ExStyle |= 0x80; // not in Alt + Tab
            return parameters;
        }
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int rounded = 2;
        DwmSetWindowAttribute(Handle, 33, ref rounded, 4);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        saving.Dispose(); settling.Dispose(); tips.Dispose();
        foreach (ToolStripItem item in menu.Items) item.Image?.Dispose();
        menu.Dispose(); titleFont?.Dispose();
    }
}

/// <summary>Plain text with boxes to tick at the start of a line. Undo keeps working for all of it.</summary>
internal sealed class PaperText : RichTextBox
{
    public PaperText()
    {
        BorderStyle = BorderStyle.None;
        ScrollBars = RichTextBoxScrollBars.Vertical;
        DetectUrls = AcceptsTab = AllowDrop = EnableAutoDragDrop = false;
        MaxLength = Stickies.MostText;
        HideSelection = true;
    }

    [DllImport("user32.dll")] private static extern nint SendMessageW(nint window, int message, nint wide, ref Point data);
    [DllImport("user32.dll")] private static extern nint SendMessageW(nint window, int message, nint wide, nint data);

    /// <summary>Text from elsewhere. The caret and the scroll position stay where they were.</summary>
    public void Fill(string next)
    {
        if (Text == next) { if (next == "") Air(); return; }
        int at = SelectionStart;
        var scroll = Point.Empty;
        SendMessageW(Handle, 0x4DD, 0, ref scroll);
        SendMessageW(Handle, 0xB, 0, 0);
        Text = next;
        Air();
        Select(Math.Min(at, TextLength), 0);
        SendMessageW(Handle, 0x4DE, 0, ref scroll);
        SendMessageW(Handle, 0xB, 1, 0);
        Invalidate();
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct Paragraph
    {
        public int Size; public uint Mask; public short Numbering, Effects; public int Start, Right, Offset; public short Alignment, TabCount;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public int[] Tabs;
        public int Before, After, Spacing; public short Style; public byte Rule, Outline; public short ShadingWeight, ShadingStyle, NumberStart, NumberStyle, NumberTab, BorderSpace, BorderWidth, Borders;
    }
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern nint SendParagraph(nint window, int message, nint wide, ref Paragraph data);
    /// <summary>A little more room between the lines. New lines take it over from the one before.</summary>
    private void Air()
    {
        SelectAll();
        var format = new Paragraph { Size = Marshal.SizeOf<Paragraph>(), Mask = 0x100, Spacing = 23, Rule = 5, Tabs = new int[32] }; // in twentieths of a line
        SendParagraph(Handle, 0x447, 0, ref format);
        ClearUndo();
    }

    public void EndStep() => SendMessageW(Handle, 0x458, 0, 0);

    private static bool Box(char c) => c is Stickies.Empty or Stickies.Done;
    private static int LineStart(string text, int at) => at == 0 ? 0 : text.LastIndexOf('\n', at - 1) + 1;

    private void Swap(int from, int length, string next)
    {
        int start = SelectionStart, size = SelectionLength, shift = next.Length - length;
        Select(from, length);
        SelectedText = next;
        if (size > 0 && start <= from) Select(start, Math.Max(0, size + shift));
        else Select(Math.Max(from, start > from ? start + shift : start), size);
    }

    public bool Tick(int at)
    {
        var text = Text;
        if (at < 0 || at >= text.Length || !Box(text[at]) || LineStart(text, at) != at) return false;
        Swap(at, 1, (text[at] == Stickies.Empty ? Stickies.Done : Stickies.Empty).ToString());
        return true;
    }

    /// <summary>Adds a box to the chosen lines, or removes the boxes when every line has one.</summary>
    public void ToggleList()
    {
        var text = Text;
        int from = LineStart(text, SelectionStart), last = SelectionStart + SelectionLength, end = text.IndexOf('\n', last);
        if (end < 0) end = text.Length;
        var lines = text[from..end].Split('\n');
        bool all = lines.All(l => l.Length > 0 && Box(l[0]));
        Swap(from, end - from, string.Join('\n', lines.Select(l => all ? l[1..].TrimStart(' ') : l.Length > 0 && Box(l[0]) ? l : Stickies.Empty + " " + l)));
        if (SelectionLength == 0) Select(Math.Min(TextLength, from), 0);
        int stop = Text.IndexOf('\n', SelectionStart + SelectionLength);
        Select(stop < 0 ? TextLength : stop, 0);
    }

    /// <summary>Enter continues a list. Enter on an empty item ends it.</summary>
    internal bool Continue()
    {
        var text = Text;
        int at = SelectionStart, start = LineStart(text, at);
        if (SelectionLength > 0 || start >= text.Length || !Box(text[start]) || at <= start) return false;
        int end = text.IndexOf('\n', at);
        if (text[(start + 1)..(end < 0 ? text.Length : end)].Trim().Length == 0) { Select(start, (end < 0 ? text.Length : end) - start); SelectedText = ""; }
        else SelectedText = "\n" + Stickies.Empty + " ";
        return true;
    }

    private void PasteText()
    {
        string copied;
        try { copied = Clipboard.GetText(); }
        catch (ExternalException) { return; } // another app holds the clipboard
        copied = Stickies.Show(copied.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\0", ""));
        int room = MaxLength - TextLength + SelectionLength;
        if (copied.Length > room) { System.Media.SystemSounds.Beep.Play(); return; } // half a text is worse than none
        if (copied.Length > 0) SelectedText = copied;
    }

    protected override bool ProcessCmdKey(ref Message message, Keys key)
    {
        switch (key)
        {
            case Keys.Enter: if (Continue()) return true; break;
            case Keys.Control | Keys.Enter: if (Tick(LineStart(Text, SelectionStart))) return true; break;
            case Keys.Control | Keys.V or Keys.Shift | Keys.Insert or Keys.Control | Keys.Shift | Keys.V: PasteText(); return true;
        }
        // Everything that would format text, since notes are plain.
        if ((key & Keys.Control) != 0 && (key & Keys.Alt) == 0 && (key & Keys.KeyCode) is Keys.B or Keys.I or Keys.U or Keys.E or Keys.R or Keys.L or Keys.J or Keys.D0 or Keys.D1 or Keys.D2 or Keys.D5 or Keys.Oemplus or Keys.Oemcomma or Keys.OemPeriod) return true;
        if (key == (Keys.Control | Keys.Shift | Keys.A)) return true;
        return base.ProcessCmdKey(ref message, key);
    }

    /// <summary>The box under the pointer, or -1.</summary>
    internal int BoxAt(Point at)
    {
        if (TextLength == 0) return -1;
        int index = GetCharIndexFromPosition(at);
        var text = Text;
        if (index >= text.Length) return -1;
        index = LineStart(text, index);
        if (index >= text.Length || !Box(text[index])) return -1;
        var from = GetPositionFromCharIndex(index);
        int width = index + 1 < text.Length && text[index + 1] != '\n' ? GetPositionFromCharIndex(index + 1).X - from.X : Font.Height;
        return at.X >= from.X - 3 && at.X <= from.X + width + 1 && at.Y >= from.Y && at.Y <= from.Y + Font.Height + 2 ? index : -1;
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg is 0x201 or 0x203) // a click on a box ticks it and leaves the caret alone
        {
            int box = BoxAt(new(unchecked((short)(long)message.LParam), unchecked((short)((long)message.LParam >> 16))));
            if (box >= 0) { Tick(box); return; }
        }
        if (message.Msg == 0x20 && BoxAt(PointToClient(MousePosition)) >= 0) { Cursor.Current = Cursors.Hand; message.Result = 1; return; }
        base.WndProc(ref message);
    }
}
