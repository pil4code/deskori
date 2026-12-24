using System.Text.Json;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    private async Task<object?> TextToolsFeature(string command, JsonElement p)
    {
        await Task.CompletedTask;
        switch (command)
        {
        }
        throw new ArgumentException("Unknown command.");
    }
}
