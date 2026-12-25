#if DEBUG
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Bills page in the real app.</summary>
    private async Task VerifyBills(Checker t)
    {
        await t.Open("bills");
        await t.Capture("bills");
    }
}
#endif
