#if DEBUG
using System.Text.Json;
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Bills page in the real app.</summary>
    private async Task VerifyBills(Checker t)
    {
        async Task Until(Func<bool> done, string message)
        {
            for (int i = 0; i < 60 && !done(); i++) await Task.Delay(50);
            t.Check(done(), message);
        }
        BillBook Saved() => new LocalStore(directory).Current.Bills;
        string Day(int days) => DateTime.Now.AddDays(days).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await t.Open("bills");
        await t.WaitFor("document.querySelector('.billIdeas')");
        t.Check(Bills.Currencies.Contains(HomeCurrency()), "a currency is suggested for this region");

        // Fill in the real form.
        await t.Js("document.querySelector('.billIdeas button').click()");
        await t.WaitFor("document.querySelector('dialog select')?.value.length===3");
        // The suggested currency depends on this PC, so the check chooses one with cents.
        async Task Type(string field, string text, string kind) => await t.Js($"(e=>{{Object.getOwnPropertyDescriptor(Object.getPrototypeOf(e),'value').set.call(e,'{text}');e.dispatchEvent(new Event('{kind}',{{bubbles:true}}))}})(document.querySelector('dialog {field}'))");
        await Type("select", "EUR", "change");
        await Type("[inputmode=decimal]", "890,50", "input");
        for (int i = 0; i < 20 && await t.Js("Boolean(document.querySelector('.billPreview'))") != "true"; i++) await Task.Delay(100);
        t.Check(await t.Js("Boolean(document.querySelector('.billPreview'))") == "true", "the form reads the amount: " + await t.Js("[...document.querySelectorAll('dialog input,dialog select')].map(e=>e.value).join('|')"));
        await t.Js("document.querySelector('dialog [type=submit]').click()");
        await Until(() => Saved().Items is [{ Name: "Rent", Amount: 890.50m, Auto: false }], "the page adds a bill with exact cents");
        await t.WaitFor("document.querySelector('.billRow') && document.querySelector('.billTotals')");
        await t.Js("document.querySelector('[aria-label=\"Mark Rent as paid\"]').click()");
        await Until(() => Saved().Items[0].History is [{ Amount: 890.50m }], "the page marks it as paid");
        await t.WaitFor("document.querySelector('.billPast [aria-label^=\"Undo Rent\"]')");
        await t.Js("document.querySelector('.billPast [aria-label^=\"Undo Rent\"]').click()");
        await Until(() => Saved().Items[0] is { History: [] } b && b.Next == Day(0), "and takes it back");

        // The real loop closes and reminds.
        object Entry(string name, string next, bool auto, int? remind, string trial = "") =>
            new { name, amount = "12", currency = "EUR", repeat = "monthly", next, category = "software", accent = "blue", note = "", remind, auto, trial };
        Commit(new Workspace());
        await t.Api("bills.save", Entry("Late one", Day(-2), false, 1));
        await Until(() => store.Current.Alerts.Count(a => a.Kind == "bill") == 1, "a late bill reminds");
        await t.Api("bills.save", Entry("Trial", Day(4), true, 5, Day(3)));
        await Until(() => store.Current.Alerts[0].Title == "Trial: free trial ends in 3 days", "a free trial reminds");
        await Task.Delay(1100);
        t.Check(store.Current.Alerts.Count(a => a.Kind == "bill") == 2, "bills remind once");
        await t.WaitFor("document.querySelector('.billTrial')");
        var view = JsonSerializer.SerializeToElement(await t.Api("bills.view", new { year = DateTime.Now.Year, month = DateTime.Now.Month }), Workspace.Json);
        t.Check(view.GetProperty("today").GetString() == Day(0) && view.GetProperty("totals").GetArrayLength() >= 1, "Windows adds up the month");
        await t.Capture("bills");
        Commit(new Workspace());
    }
}
#endif
