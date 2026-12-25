#if DEBUG
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Tasks page in the real app.</summary>
    private async Task VerifyTasks(Checker t)
    {
        async Task Until(Func<bool> done, string message)
        {
            for (int i = 0; i < 60 && !done(); i++) await Task.Delay(50);
            t.Check(done(), message);
        }
        Todo[] Saved() => new LocalStore(directory).Current.Tasks.Items;
        string today = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        // The page listens to the same event as when a person types.
        async Task Type(string text)
        {
            await t.Js($"(()=>{{const i=document.querySelector('.quickTask input');Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(i,'{text}');i.dispatchEvent(new Event('input',{{bubbles:true}}))}})()");
            await t.WaitFor("!document.querySelector('.quickTask [type=submit]').disabled");
            await t.Js("document.querySelector('.quickTask [type=submit]').click()");
            await t.WaitFor("document.querySelector('.quickTask input').value===''");
        }
        await t.Open("tasks");
        await t.WaitFor("document.querySelector('.empty')");
        await Type("water the plants every day #home");
        await Type("sort photos !");
        await Until(() => Saved() is [{ Title: "Water the plants", Repeat: "daily", List: "Home" } a, { Title: "Sort photos", Important: true, Due: null } b] && a.Due == today && b.Planned == today, "typed tasks are understood and saved");
        await t.Js("document.querySelector('[aria-label=\"Complete Water the plants\"]').click()");
        await Until(() => Saved() is [{ Done: not null }, { Done: null, Repeat: "daily" }, _] && string.CompareOrdinal(Saved()[1].Due, today) > 0, "completing a repeating task creates the next one");
        await t.WaitFor("document.querySelector('.toast')?.textContent.includes('Task completed')");
        await t.Js("[...document.querySelectorAll('.toast button')].find(b=>b.textContent==='Undo').click()");
        await Until(() => Saved() is [{ Done: null }, _] && Saved()[0].Due == today, "undo brings it back and removes the next one");
        await t.WaitFor("document.querySelectorAll('[data-task]').length===2");
        await t.Js("[...document.querySelectorAll('[data-grip]')].find(b=>b.ariaLabel==='Move Sort photos').dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowUp',bubbles:true}))");
        await Until(() => Saved()[0].Title == "Sort photos", "the arrow keys change the order");
        await t.Js("document.querySelector('[data-task] [aria-label=\"Delete task\"]').click()");
        await Until(() => Saved().Length == 1, "delete a task");
        await t.WaitFor("document.querySelector('.toast')?.textContent.includes('Task deleted')");
        await t.Js("[...document.querySelectorAll('.toast button')].find(b=>b.textContent==='Undo').click()");
        await Until(() => Saved() is [{ Title: "Sort photos", Important: true }, _], "undo a delete in the same place");
        await t.Capture("tasks");
        await t.Open("home");
        await t.WaitFor("document.querySelectorAll('.taskChips button').length===2");
        await t.Capture("tasks-home");
        try { await t.Api("tasks.save", new { title = "", note = "", due = "", repeat = "none", list = "", important = false, steps = Array.Empty<object>() }); throw new Exception("A task without a title was saved."); } catch (ArgumentException) { }
        Commit(store.Current with { Tasks = new() });
    }
}
#endif
