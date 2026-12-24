#if DEBUG
namespace Deskori;

/// <summary>What the real-app checks of each page can use.</summary>
internal sealed record Checker(
    Func<string, Task<string>> Js, Func<string, Task> WaitFor, Action<bool, string> Check,
    Func<string, object, Task<object?>> Api, Func<string, Task> Capture, Action<string> Say)
{
    public async Task Open(string page)
    {
        await Js($"document.querySelector('.navLink[data-page=\"{page}\"]').click()");
        await WaitFor($"document.querySelector('.{page}Page')");
    }
}
#endif
