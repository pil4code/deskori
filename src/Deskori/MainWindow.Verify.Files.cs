#if DEBUG
namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Files page in the real app.</summary>
    private async Task VerifyFiles(Checker t)
    {
        await t.Open("files");
    }
}
#endif
