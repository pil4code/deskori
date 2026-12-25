#if DEBUG
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Recorder page in the real app.</summary>
    private async Task VerifyRecorder(Checker t)
    {
        await t.Open("recorder");
        await t.Capture("recorder");
    }
}
#endif
