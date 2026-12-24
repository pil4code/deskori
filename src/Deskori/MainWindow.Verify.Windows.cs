#if DEBUG
namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Windows page in the real app.</summary>
    private async Task VerifyWindows(Checker t)
    {
        await t.Open("windows");
    }
}
#endif
