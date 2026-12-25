#if DEBUG
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Tidy up page in the real app.</summary>
    private async Task VerifyTidy(Checker t)
    {
        await t.Open("tidy");
        await t.Capture("tidy");
    }
}
#endif
