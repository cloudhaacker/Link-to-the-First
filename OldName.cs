using System.Text.RegularExpressions;
using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// The mod was called Quest Importer up to 0.11. Its ROM, its options and the progress in the saved games are kept under a
/// mod's id: they are brought over once, and what is changed in the saves is copied first.
/// </summary>
internal static class OldName
{
    private const string Old = "QuestImporter", New = "LinkToTheFirst";

    /// <summary>True when the old mod is still running: the two cannot run together.</summary>
    public static bool Take(ModContext ctx)
    {
        string mods = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(ctx.Folder)));
        // (a mod turned off is kept in Mods.off)
        try { Files(ctx, Path.Combine(mods, Old)); Files(ctx, Path.Combine(mods + ".off", Old)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ctx.LogWarning("Quest Importer's files were not copied: " + e.Message); }
        if (AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == Old)) return true;
        try { Saves(ctx, Path.Combine(Path.GetDirectoryName(mods), "saves", "mods")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ctx.LogWarning("Quest Importer's saved games were not carried over: " + e.Message); }
        return false;
    }

    public static ModMenu Screen() => new ModMenu("Link to the First", "One step left")
        .Text("Quest Importer is now called Link to the First, and both are switched on.")
        .Text("Your ROM and options are copied already.")
        .Text("Close the game, turn off or remove Quest Importer in your mods, then start again. Your saved games come along then.");

    private static void Files(ModContext ctx, string old)
    {
        if (!Directory.Exists(old)) return;
        string rom = ctx.PathOf("my-rom.nes");
        if (!File.Exists(rom) && Directory.GetFiles(old, "*.nes").OrderBy(f => Path.GetFileName(f) != "my-rom.nes").FirstOrDefault() is { } from)
        {
            File.Copy(from, rom);
            ctx.Log("Your ROM was copied from Quest Importer's folder");
        }
        string settings = Path.Combine(old, "settings.json");
        if (File.Exists(ctx.PathOf("settings.json")) || !File.Exists(settings)) return;
        var values = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, System.Text.Json.JsonElement>>(File.ReadAllText(settings));
        foreach (var (key, value) in values) ctx.Settings.Set(key, value);
        ctx.Log("Your options were copied from Quest Importer's folder");
    }

    private static void Saves(ModContext ctx, string root)
    {
        for (int n = 1; n <= 3; n++)
        {
            string name = $"file{n}.json", from = Path.Combine(root, Old, name), to = Path.Combine(root, New, name), game = Path.Combine(root, "Triforge", name);
            if (!File.Exists(from) || File.Exists(to)) continue;
            if (File.Exists(game))
            {
                // the game's own notes on that file name the mod's world, dungeons and items by the old id
                string text = File.ReadAllText(game), changed = Regex.Replace(text, $"\"{Old}(?=[\".])", "\"" + New);
                if (changed != text)
                {
                    Directory.CreateDirectory(ctx.PathOf("Save backup"));
                    File.Copy(game, Path.Combine(ctx.PathOf("Save backup"), name), true);
                    File.WriteAllText(game, changed);
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(from, to);
            ctx.Log($"Game file {n} was carried over from Quest Importer");
        }
    }
}
