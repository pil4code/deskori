using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    private async Task<object?> TextToolsFeature(string command, JsonElement p)
    {
        switch (command)
        {
            case "text.save":
            case "text.pin":
            case "text.delete":
                Commit(Snippets.Apply(store.Current, command, p));
                return null;
            case "text.snippet":
                return CopySnippet(store.Current.Snippets.SingleOrDefault(s => s.Id == p.Text("id", 64)) ?? throw new InvalidOperationException("That snippet no longer exists."));
            case "text.copy":
            {
                // Long results arrive in pieces, because one message has a size limit.
                if (p.GetProperty("first").GetBoolean()) longText.Clear();
                longText.Append(p.GetProperty("text").GetString());
                bool last = p.GetProperty("last").GetBoolean();
                if (longText.Length > 5_000_000) { longText = new(); throw new ArgumentException("This text is too long to copy."); }
                if (!last) return null;
                var text = longText.ToString();
                longText = new();
                if (text.Length == 0) throw new ArgumentException("There is nothing to copy yet.");
                PutOnClipboard(new DataObject(DataFormats.UnicodeText, Snippets.ForClipboard(text)));
                return null;
            }
            case "text.secret":
            {
                var secret = p.GetProperty("text").GetString() ?? "";
                if (secret.Length is 0 or > 512 || secret.Contains('\0')) throw new ArgumentException("There is no password to copy.");
                CopySecret(secret);
                return null;
            }
            case "text.qr.copy":
            {
                bool hidden = p.GetProperty("hidden").GetBoolean(); // a Wi-Fi code holds the password
                using var picture = QrPicture.Draw(QrRows.Read(p.GetProperty("rows")));
                var data = new DataObject();
                data.SetImage(picture);
                PutOnClipboard(hidden ? PrivateClipboard.Mark(data) : data);
                return null;
            }
            case "text.qr.save":
            {
                var rows = QrRows.Read(p.GetProperty("rows"));
                await Task.Yield(); // never open a dialog from inside a browser event
                using var picker = new SaveFileDialog { Title = "Save QR code", Filter = "PNG picture (*.png)|*.png", FileName = "QR code.png", DefaultExt = "png" };
                if (picker.ShowDialog(this) != DialogResult.OK) return null;
                using var picture = QrPicture.Draw(rows);
                using var png = new MemoryStream();
                picture.Save(png, ImageFormat.Png);
                await File.WriteAllBytesAsync(picker.FileName, png.ToArray());
                return Path.GetFileName(picker.FileName);
            }
        }
        throw new ArgumentException("Unknown command.");
    }

    private StringBuilder longText = new();

    /// <summary>The checks must never touch the real clipboard, so they read what would have been copied here.</summary>
    private DataObject? checkedQr;
    private void PutOnClipboard(DataObject data)
    {
        if (verify)
        {
            if (data.GetData(DataFormats.Bitmap) is Bitmap picture) data.SetImage(new Bitmap(picture)); // the caller disposes its own
            checkedQr = data;
            return;
        }
        try { Clipboard.SetDataObject(data, true, 5, 60); }
        catch (ExternalException e) { throw new InvalidOperationException("Another app is using the clipboard. Try again.", e); }
    }

    // What {clipboard} stood for last time. Copying the same snippet again must not fill in its own result.
    private (uint Number, string Text, bool Hidden) source;

    /// <returns>True when it holds private text, which leaves the clipboard after a minute like the password it came from.</returns>
    private bool CopySnippet(Snippet snippet)
    {
        bool needs = Snippets.NeedsClipboard(snippet.Text), hidden = false;
        string copied = "";
        if (needs)
        {
            if (!verify && source.Text != null && source.Number == PrivateClipboard.Number) (_, copied, hidden) = source;
            else
            {
                try
                {
                    var data = verify ? checkedQr : Clipboard.GetDataObject();
                    copied = data?.GetData(DataFormats.UnicodeText) as string ?? "";
                    hidden = data != null && Clipboards.Private(data);
                }
                catch (ExternalException e) { throw new InvalidOperationException("Another app is using the clipboard. Try again.", e); }
            }
            if (copied.Length == 0) throw new InvalidOperationException("This snippet needs copied text. Copy some text first.");
            if (copied.Length > 1_000_000) throw new InvalidOperationException("The copied text is too long for a snippet.");
        }
        var text = Snippets.ForClipboard(Snippets.Fill(snippet.Text, DateTime.Now, store.Current.Settings.Use24Hour, CultureInfo.CurrentCulture, copied));
        if (hidden && !verify) CopySecret(text);
        else
        {
            var result = new DataObject(DataFormats.UnicodeText, text);
            PutOnClipboard(hidden ? PrivateClipboard.Mark(result) : result);
        }
        source = needs && !verify ? (PrivateClipboard.Number, copied, hidden) : default;
        return hidden;
    }

    private System.Windows.Forms.Timer? secretTimer;
    private uint secretNumber;
    private string? checkedSecret;

    /// <summary>For passwords: no history keeps them, and they leave the clipboard after a minute.</summary>
    private void CopySecret(string text)
    {
        if (verify) { checkedSecret = text; return; }
        secretNumber = PrivateClipboard.Set(Handle, text);
        if (secretTimer == null)
        {
            secretTimer = new();
            secretTimer.Tick += (_, _) =>
            {
                secretTimer.Interval = 1000; // only used again while another app holds the clipboard
                if (!PrivateClipboard.Clear(Handle, secretNumber)) return;
                secretTimer.Stop();
                if (source.Hidden) source = default;
            };
            // Quitting early must not leave the password behind.
            FormClosing += (_, e) =>
            {
                if (e.Cancel || !secretTimer.Enabled) return;
                for (int i = 0; i < 10 && !PrivateClipboard.Clear(Handle, secretNumber); i++) Thread.Sleep(20);
            };
            Disposed += (_, _) => secretTimer.Dispose();
        }
        secretTimer.Stop();
        secretTimer.Interval = 60_000;
        secretTimer.Start();
    }
}
