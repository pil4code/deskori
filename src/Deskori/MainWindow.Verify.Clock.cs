#if DEBUG
namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Clock page in the real app.</summary>
    private async Task VerifyClock(Checker t)
    {
        await t.Open("clock");
    }
}
#endif
