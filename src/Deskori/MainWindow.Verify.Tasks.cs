#if DEBUG
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Tasks page in the real app.</summary>
    private async Task VerifyTasks(Checker t)
    {
        await t.Open("tasks");
        await t.Capture("tasks");
    }
}
#endif
