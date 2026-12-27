using System.Text.RegularExpressions;
using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// The player's own music: a folder for each set in the mod's "Music sets", and the packs he already has for the Music packs mod
/// (read where they are, that mod turned on or not). Any song of any of them can be put anywhere.
/// </summary>
public sealed class MusicSets
{
    public sealed record Song(string Name, string File, int Number);
    public sealed record Set(string Name, bool IsPack, Song[] Songs);

    public const string Folder = "Music sets";
    private static readonly string[] s_kinds = { ".pcm", ".ogg", ".mp3", ".wav" };
    private static readonly Regex s_number = new(@"(\d+)\D*$");

    private readonly string _own, _packs;

    public MusicSets(ModContext ctx)
    {
        _own = ctx.PathOf(Folder);
        _packs = Path.GetFullPath(Path.Combine(ctx.Folder, "..", "MusicPacks", "Packs"));
        try
        {
            Directory.CreateDirectory(_own);
            string read = Path.Combine(_own, "How to add music.txt");
            const string help = """
                YOUR OWN MUSIC FOR LINK TO THE FIRST

                1. Make a new folder here, next to this file. Name it as you like: that is the set's name in the game.
                2. Put your songs in it (.mp3, .ogg, .wav or .pcm).
                3. In the game, open the mod's options, then Music. Press "Use a whole set", or choose a song for one
                   place at a time.

                For example:

                    Music sets/My favorite set/Overworld.mp3
                    Music sets/My favorite set/Dungeon.mp3
                    Music sets/My favorite set/Dungeon 9.mp3

                "Use a whole set" finds each song by its name:

                    Title    Overworld    Cave    Dungeon    Dungeon 1 ... Dungeon 9

                "Dungeon" is for every dungeon that has no song of its own. Any other name works too, if you choose the
                song yourself. The numbers of Zelda 3 music packs (as in name-2.pcm) are understood as well.

                DO YOU USE THE MUSIC PACKS MOD? You don't need it here. If you have it, its packs are in the list by
                themselves: nothing to copy.
                """;
            if (!File.Exists(read) || File.ReadAllText(read) != help) File.WriteAllText(read, help);
        }
        catch (Exception e) { ctx.LogWarning("The folder for music sets could not be made: " + e.Message); }
    }

    /// <summary>Shows the folder on the player's computer.</summary>
    public string Open()
    {
        try
        {
            Directory.CreateDirectory(_own);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_own) { UseShellExecute = true });
            return "The folder is open in another window. Close this menu and open it again once your songs are there.";
        }
        catch (Exception) { return $"It could not be opened from here. It is: {_own}"; }
    }

    /// <summary>What is there now.</summary>
    public Set[] All() => In(_own, false).Concat(In(_packs, true)).ToArray();

    private static IEnumerable<Set> In(string root, bool pack)
    {
        string[] folders;
        try { folders = Directory.Exists(root) ? Directory.GetDirectories(root) : Array.Empty<string>(); } catch (Exception) { yield break; }
        foreach (string folder in folders.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            Song[] songs;
            try { songs = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Where(f => s_kinds.Contains(Path.GetExtension(f).ToLowerInvariant())).Select(One).ToArray(); }
            catch (Exception) { continue; }
            if (songs.Length > 0) yield return new Set(Path.GetFileName(folder), pack, songs.OrderBy(s => s.Number < 0 ? 1000 : s.Number).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToArray());
        }
    }

    private static Song One(string file)
    {
        string name = Path.GetFileNameWithoutExtension(file);
        int n = Path.GetExtension(file).Equals(".pcm", StringComparison.OrdinalIgnoreCase) && s_number.Match(name) is { Success: true, Groups: var g } && int.TryParse(g[1].Value, out int v) ? v : -1;
        return new Song(n >= 0 ? PackMusic.Named(n) : name, file, n);
    }

    private static readonly (string Place, string[] Words)[] s_words =
    {
        ("Title", new[] { "title", "intro", "opening" }), ("Land", new[] { "overworld", "hyrule field", "field", "main theme" }), ("Cave", new[] { "cave", "shop" }),
    };

    /// <summary>The song of a set made for a place, by its name or its number in Zelda 3 (null: none).</summary>
    public static Song For(Set set, string place, int zelda3)
    {
        bool Has(Song s, string word) => s.Name.Contains(word, StringComparison.OrdinalIgnoreCase);
        if (set.Songs.All(s => s.Number >= 0)) return set.Songs.FirstOrDefault(s => s.Number == zelda3);
        if (place[0] == 'D')
        {
            var own = new Regex($@"(dungeon|level|labyrinth|palace)\W*0*{place[1..]}(\D|$)", RegexOptions.IgnoreCase);
            return set.Songs.FirstOrDefault(s => own.IsMatch(s.Name))
                ?? set.Songs.FirstOrDefault(s => (Has(s, "dungeon") || Has(s, "labyrinth") || Has(s, "underworld")) && !Regex.IsMatch(s.Name, @"(dungeon|labyrinth)\W*\d"));
        }
        foreach (string word in s_words.First(w => w.Place == place).Words)
            if (set.Songs.FirstOrDefault(s => Has(s, word)) is { } found) return found;
        return null;
    }
}
