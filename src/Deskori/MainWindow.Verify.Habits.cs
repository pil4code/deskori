#if DEBUG
namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Habits page in the real app.</summary>
    private async Task VerifyHabits(Checker t)
    {
        await t.Open("habits");
    }
}
#endif
