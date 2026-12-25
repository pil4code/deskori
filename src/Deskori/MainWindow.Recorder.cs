using System.Text.Json;
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    private Task<object?> RecorderFeature(string command, JsonElement p)
    {
        throw new ArgumentException("This action is not available.");
    }
}
