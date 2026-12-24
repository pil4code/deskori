using System.Text.Json;
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    private Task<object?> ClockFeature(string command, JsonElement p)
    {
        Commit(Clocks.Apply(store.Current, command, p, DateTimeOffset.Now));
        return Task.FromResult<object?>(null);
    }
}
