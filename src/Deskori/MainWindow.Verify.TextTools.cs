#if DEBUG
namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the TextTools page in the real app.</summary>
    private async Task VerifyTextTools(Checker t)
    {
        await t.Open("text");
    }
}
#endif
