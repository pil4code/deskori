#if DEBUG
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Screen time page in the real app.</summary>
    private async Task VerifyUsage(Checker t)
    {
        await t.Open("usage");
        await t.Capture("usage");
    }
}
#endif
