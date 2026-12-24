#if DEBUG
using System.Drawing.Imaging;
using System.Text.Json;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the text tools in the real app. Copies are caught in memory, so the real clipboard stays as it is.</summary>
    private async Task VerifyTextTools(Checker t)
    {
        string Quote(string text) => JsonSerializer.Serialize(text);
        Task Press(string name) => t.Js($"[...document.querySelectorAll('main button,dialog button')].find(b=>b.ariaLabel==={Quote(name)}||b.textContent==={Quote(name)}).click()");
        // Sets the value the way typing does, so the page notices.
        Task Type(string field, string text) => t.Js($"(e=>{{Object.getOwnPropertyDescriptor(Object.getPrototypeOf(e),'value').set.call(e,{Quote(text)});e.dispatchEvent(new Event('input',{{bubbles:true}}))}})(document.querySelector({Quote(field)}))");
        async Task Until(Func<bool> done, string what)
        {
            for (int i = 0; i < 100 && !done(); i++) await Task.Delay(50);
            t.Check(done(), what);
        }
        string? Copied() => checkedCopy?.GetData(DataFormats.UnicodeText) as string;

        await t.Open("text");
        await t.WaitFor("document.querySelector('.empty')");
        await Press("Create a snippet");
        await t.WaitFor("document.querySelector('dialog textarea')");
        await Type("dialog input", "Greeting");
        await Type("dialog textarea", "Grüße, İpek 👋 {clipboard}");
        await Press("Save snippet");
        await Until(() => store.Current.Snippets.Length == 1, "the page saves a snippet");
        t.Check(new LocalStore(directory).Current.Snippets.Single() is { Name: "Greeting", Text: "Grüße, İpek 👋 {clipboard}" }, "a snippet is still there after a restart");
        checkedCopy = new DataObject(DataFormats.UnicodeText, "{date}");
        await t.WaitFor("!document.querySelector('dialog')&&document.querySelector('.snippetGrid')");
        await Press("Copy Greeting");
        await Until(() => Copied() == "Grüße, İpek 👋 {date}", "a snippet is copied with its blank filled in");
        checkedCopy = PrivateClipboard.Mark(new DataObject(DataFormats.UnicodeText, "private"));
        await t.Api("text.snippet", new { id = store.Current.Snippets[0].Id });
        t.Check(Copied()!.EndsWith("private") && Clipboards.Private(checkedCopy!), "private text stays private inside a snippet");
        await t.Capture("text");

        await Press("Text workshop");
        await Type("textarea", string.Concat(Enumerable.Repeat("satır 👋\n", 8000)));
        await Press("UPPER");
        await t.WaitFor("document.querySelector('textarea[readonly]').value.length>70000");
        await Press("Copy");
        await Until(() => Copied() is { Length: 72000 } text && text.StartsWith("SATIR 👋\n") && !text.Contains('\ufffd'), "a long result arrives whole");
        await t.Capture("text-workshop");

        await Press("Passwords");
        await t.WaitFor("document.querySelector('.secretText')");
        var secret = JsonSerializer.Deserialize<string>(await t.Js("document.querySelector('.secretText').textContent"))!;
        checkedCopy = null;
        await Press("Copy password");
        await Until(() => checkedSecret == secret, "a password takes the private way to the clipboard");
        t.Check(checkedCopy == null && !File.ReadAllText(Path.Combine(directory, "workspace.json")).Contains(secret), "a password is never saved");
        checkedSecret = null;
        await t.Capture("text-passwords");

        await Press("QR codes");
        await Type("textarea", "https://example.com/ü");
        await t.WaitFor("document.querySelector('.qrCode')");
        await Press("Copy picture");
        await Until(() => checkedCopy?.GetData(DataFormats.Bitmap) is Bitmap, "the page copies a QR code");
        using (var picture = (Bitmap)checkedCopy!.GetData(DataFormats.Bitmap)!)
        {
            // The picture must show the same squares as the page.
            var path = JsonSerializer.Deserialize<string>(await t.Js("document.querySelector('.qrCode path').getAttribute('d')"))!;
            var dark = new HashSet<(int, int)>();
            foreach (System.Text.RegularExpressions.Match run in System.Text.RegularExpressions.Regex.Matches(path, @"M(\d+) (\d+)h(\d+)"))
                for (int i = 0; i < int.Parse(run.Groups[3].Value); i++) dark.Add((int.Parse(run.Groups[1].Value) + i, int.Parse(run.Groups[2].Value)));
            int size = dark.Max(d => d.Item1) + 1, scale = picture.Width / (size + 8);
            bool same = picture.Width == scale * (size + 8) && picture.Height == picture.Width;
            for (int y = -4; y < size + 4; y++)
                for (int x = -4; x < size + 4; x++)
                    same &= picture.GetPixel((x + 4) * scale, (y + 4) * scale).R < 128 == dark.Contains((x, y)) && picture.GetPixel((x + 5) * scale - 1, (y + 5) * scale - 1).R < 128 == dark.Contains((x, y));
            t.Check(same && size >= 21, "the copied QR picture matches the code on the page");
            if (Environment.GetEnvironmentVariable("DESKORI_CHECKS") is { } output) picture.Save(Path.Combine(output, "qr.png"), ImageFormat.Png);
        }
        checkedCopy = null;
        await t.Capture("text-qr");
    }
}
#endif
