#if DEBUG
namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Captures page in the real app.</summary>
    private async Task VerifyCaptures(Checker t)
    {
        await t.Open("captures");
    }
}
#endif
