#if DEBUG
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Storage map page in the real app.</summary>
    private async Task VerifyStorage(Checker t)
    {
        await t.Open("storage");
        await t.Capture("storage");
    }
}
#endif
