using System.Text.Json;
using Deskori.Core;

static class FavoritesChecks
{
    public static void Run(Action<bool, string> check)
    {
        static string[]? Clean(params string[]? pages) => Changes.Validate(new Preferences(Favorites: pages)).Favorites;
        check(Changes.Validate(new()).Favorites is null, "no favorites until a page is pinned");
        check(Clean("sound", "notes", "sound")!.SequenceEqual(["sound", "notes"]), "a page is pinned once, in the order chosen");
        check(Clean("Sound", "", null!, "a\"]", "../x", "çay", new('a', 21), "home")!.SequenceEqual(["home"]), "only short plain page names are kept");
        check(Clean([.. "abcdefghijkl".Select(c => c.ToString())])!.Length == 8, "at most eight favorites");
        var folder = Directory.CreateTempSubdirectory("deskori-favorites-").FullName;
        try
        {
            var file = Path.Combine(folder, "backup.json");
            LocalStore.Export(new() { Settings = new(Favorites: ["tasks", "clock"]) }, file);
            check(LocalStore.Import(file, new()).Settings.Favorites!.SequenceEqual(["tasks", "clock"]), "favorites are part of a backup");
            File.WriteAllText(file, File.ReadAllText(file).Replace("\"tasks\"", "\"<b>\""));
            check(LocalStore.Import(file, new()).Settings.Favorites!.SequenceEqual(["clock"]), "a changed backup cannot bring odd names");
            var old = JsonSerializer.Deserialize<Preferences>("{\"theme\":\"light\"}", Workspace.Json)!;
            check(old.Favorites is null && Changes.Validate(old).Theme == "light", "settings from before favorites still load");
        }
        finally { Directory.Delete(folder, true); }
    }
}
