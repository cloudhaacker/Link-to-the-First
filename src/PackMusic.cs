using System.Text.RegularExpressions;
using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// Which music plays where: the first game's own songs, Zelda 3's (or the player's pack's track of the same number), or any track of his pack.
/// </summary>
public sealed class PackMusic
{
    private const int Silent = -2;                           // nothing at all
    private const int Own = -3;                              // a song of one of the player's sets: the file is in "MusicFile" + place
    private const int First = -1;                            // the first game's own; 0: the other game's number; else a track of the pack

    private readonly ModContext _ctx;
    private readonly Func<int> _level;                       // the dungeon Link is in or goes into (0: none)
    private string _playing;                                 // the last file of the pack that played: where its others are
    private readonly Dictionary<MusicTrack, string> _set = new();   // track -> the file put in its place (null: none)
    private readonly MusicSets _sets;

    private readonly string _silence;

    public OriginalMusic Songs { get; set; }

    private static readonly (string Key, string Name, MusicTrack Track, int Song)[] s_places =
    {
        ("Title", "Title screen", MusicTrack.Title, OriginalMusic.Title), ("Land", "Overworld", MusicTrack.LightWorld, OriginalMusic.Land), ("Cave", "Caves and shops", MusicTrack.Cave, OriginalMusic.Silence),
        ("D1", "Dungeon 1", MusicTrack.LightWorldDungeon, OriginalMusic.Dungeon), ("D2", "Dungeon 2", MusicTrack.LightWorldDungeon, OriginalMusic.Dungeon), ("D3", "Dungeon 3", MusicTrack.LightWorldDungeon, OriginalMusic.Dungeon),
        ("D4", "Dungeon 4", MusicTrack.LightWorldDungeon, OriginalMusic.Dungeon), ("D5", "Dungeon 5", MusicTrack.LightWorldDungeon, OriginalMusic.Dungeon), ("D6", "Dungeon 6", MusicTrack.LightWorldDungeon, OriginalMusic.Dungeon),
        ("D7", "Dungeon 7", MusicTrack.LightWorldDungeon, OriginalMusic.Dungeon), ("D8", "Dungeon 8", MusicTrack.LightWorldDungeon, OriginalMusic.Dungeon), ("D9", "Dungeon 9", MusicTrack.LightWorldDungeon, OriginalMusic.LastDungeon),
    };

    public PackMusic(ModContext ctx, Func<int> level)
    {
        (_ctx, _level, _silence, _sets) = (ctx, level, ctx.PathOf("Music/Silence.wav"), new MusicSets(ctx));
        if (!File.Exists(_silence))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_silence));
            NesPlayer.Save(_silence, new short[NesPlayer.Rate]);
        }
        Game.Events.Game.StateLoaded.Subscribe(_ => _put = true);
        _recordings = track => _ours && PlaceOf(track) is { } p && Chosen(p.Key) is var n and > 0 ? new[] { n } : _before?.Invoke(track) ?? Array.Empty<int>();
    }

    // The engine asks one mod only which of a pack's files to play: this one, which asks the one before it.
    private readonly Func<MusicTrack, IEnumerable<int>> _recordings;
    private Func<MusicTrack, IEnumerable<int>> _before;
    private bool _ours;
    public void KeepRecordings(bool ours)
    {
        _ours = ours || Game.Ui.Title.IsShown;
        if (Game.Sound.Recordings != _recordings) (_before, Game.Sound.Recordings) = (Game.Sound.Recordings, _recordings);
    }

    private int Chosen(string key) => _ctx.Settings.Get("Music" + key, First);
    private string FileFor(string key) => _ctx.Settings.Get("MusicFile" + key, "");

    // The song put in a place, by the engine's first player: its file, and where it goes on from after its end (null: as the file says).
    private (string File, double? Loop) SongFor((string Key, string Name, MusicTrack Track, int Song) p) => Chosen(p.Key) switch
    {
        First => (Songs.PathOf(p.Song), Songs.LoopOf(p.Song)),
        Silent => (_silence, 0),
        Own => File.Exists(FileFor(p.Key)) ? (FileFor(p.Key), null) : (Songs.PathOf(p.Song), Songs.LoopOf(p.Song)),       // (taken away: as in Zelda 1)
        _ => (null, null)
    };

    private (string Key, string Name, MusicTrack Track, int Song)? PlaceOf(MusicTrack track)
    {
        foreach (var p in s_places) if (p.Track == track && (track != MusicTrack.LightWorldDungeon || p.Key == "D" + Math.Max(1, _level()))) return p;
        return null;
    }

    /// <summary>The first game's song plays where Link is.</summary>
    public bool IsFirst(string key) => Songs is { Ready: true } && Chosen(key) == First;

    /// <summary>Each frame.</summary>
    public void Update()
    {
        if (_held) Release();                                // (a menu gone without a word)
        Choose();
        if (Game.Memory.music_unk1 is var t && _set.GetValueOrDefault((MusicTrack)t) != null) Hush();
    }

    // The engine has two players that know nothing of each other: one for the files put in a song's place, one for the music
    // pack and what is heard in a menu. What the second one plays is stopped whenever the first one is to be heard alone.
    private void Hush()
    {
        if (Game.Sound.MusicPackFilePlaying == null) return;
        byte asked = Game.Memory.music_unk1;
        Game.Memory.music_unk1 = 0;                          // (stopping a preview starts the pack's track asked for last)
        if (Game.Sound.PreviewMusic(_silence)) Game.Sound.StopPreview();
        Game.Memory.music_unk1 = asked;
    }

    /// <summary>A song of the mod's own over the game's, once; <see cref="Game.Sound"/>.StopMusic brings the game's back.</summary>
    public void PlayOver(string file)
    {
        if (Game.Sound.PlayMusicAt(file, -1)) Hush();
    }

    /// <summary>A song from its beginning, playing now or not.</summary>
    public void Again(MusicTrack track)
    {
        _set.Remove(track);
        Game.Sound.ResetMusic(track);
        Choose();
        Game.Memory.last_music_control = 0;
        Game.Sound.PlayMusic(track);
    }

    // While the menus are open the game's music waits: only what is chosen there is heard.
    private const SoundEffect Unused = (SoundEffect)0x13F;
    private bool _held;
    private void Hold()
    {
        Game.Sound.PlayMusicAt(_silence, 0);
        if (!_held) Others(false);
        _held = true;
        Hush();
        // the game standing still, its sound chip is told of the pause with a sound effect only: one no one uses, made silent
        if (Game.Sound.ReplaceEffect(Unused, _silence)) Game.Sound.PlayEffect(Unused);
    }
    private void Release()
    {
        Quiet();
        _held = false;
        Others(true);
        Choose();
        Game.Sound.StopMusic();                              // (asks for the game's song again, as chosen now)
        if (_set.GetValueOrDefault((MusicTrack)Game.Memory.music_unk1) != null) Hush();
    }

    // Other mods' sounds that play on and on (birds, water, wind) go on in a menu with sound: down meanwhile, then as they were.
    // The engine gives no way to them: asked for by name, and left alone if it has changed.
    private readonly List<(object Loop, float Was)> _lowered = new();
    private void Others(bool back)
    {
        try
        {
            if (back) foreach (var (loop, was) in _lowered) loop.GetType().GetProperty("TargetVolume").SetValue(loop, was);
            _lowered.Clear();
            if (back) return;
            var audio = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Triforge.ZeldaGame.Audio")).FirstOrDefault(t => t != null);
            if (audio?.GetField("s_loops", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)?.GetValue(null) is not System.Collections.IEnumerable loops) return;
            foreach (var loop in loops.Cast<object>().ToArray())
            {
                var volume = loop.GetType().GetProperty("TargetVolume");
                _lowered.Add((loop, (float)volume.GetValue(loop)));
                volume.SetValue(loop, 0f);
            }
        }
        catch (Exception e) { _ctx.LogWarning("The other mods' sounds stay on in the Music menu: " + e.Message); }
    }

    // A state was put back (an autosave, as the game starts): the song it had is only known by its number, not asked for again. What was
    // asked for last may have been to play it lower or louder.
    private bool _put;

    private void Choose()
    {
        if (Game.Sound.MusicPackFilePlaying is { } file && NumberOf(file) >= 0) _playing = file;
        if (Songs is not { Ready: true }) return;
        foreach (var track in new[] { MusicTrack.Title, MusicTrack.LightWorld, MusicTrack.Cave, MusicTrack.LightWorldDungeon })
        {
            if (PlaceOf(track) is not { } p) continue;
            var (want, loop) = SongFor(p);
            if (_set.TryGetValue(track, out string there) ? there == want : want == null) continue;
            _set[track] = want;
            bool now = Game.Sound.LastMusic == track || _put && Game.Memory.music_unk1 == (byte)track;
            Game.Sound.ResetMusic(track);                    // (playing now: the other game's starts at once)
            if (want == null) continue;
            Game.Sound.ReplaceMusic(track, want, loop);
            if (!now || _held) continue;
            Game.Memory.last_music_control = 0;              // (asked for the song it already plays, the game does nothing)
            Game.Sound.PlayMusic(track);
        }
        _put = false;
    }

    private static readonly Regex s_number = new(@"^(.*?)(\d+)(\.\w+)$");
    private static int NumberOf(string file) => s_number.Match(Path.GetFileName(file)) is { Success: true } m ? int.Parse(m.Groups[2].Value) : -1;

    private string FileOf(int number)
    {
        if (_playing == null || !Directory.Exists(Path.GetDirectoryName(_playing))) return null;
        string start = s_number.Match(Path.GetFileName(_playing)).Groups[1].Value;
        return Directory.GetFiles(Path.GetDirectoryName(_playing)).FirstOrDefault(f => NumberOf(f) == number && Path.GetFileName(f).StartsWith(start, StringComparison.OrdinalIgnoreCase));
    }

    private string _heard = "Nothing";
    private void Hear(string name, int song)                 // one of the first game's
    {
        Quiet();
        if (song != OriginalMusic.Silence && Songs is { Ready: true } && Game.Sound.PlayMusicAt(Songs.PathOf(song), Songs.LoopOf(song))) _heard = name;
    }
    private void Hear(string name, string file)              // one of the player's (read as it plays: the other player keeps each whole song it had)
    {
        Quiet();
        if (file != null && Game.Sound.PreviewMusic(file)) _heard = name;
    }
    private void Quiet() { _heard = "Nothing"; Hold(); }

    private static int[] Tracks() => Enumerable.Range(1, 99).Where(n => Game.Sound.HasRecording(n)).ToArray();

    // What a pack's track of a number is as a rule: the song of Zelda 3 it stands for.
    private static readonly string[] s_names =
    {
        "Title screen", "Overworld", "Rainy night", "Bunny", "Lost Woods", "Story", "Kakariko Village", "Mirror warp", "Dark World", "Master Sword", "File select", "Soldiers", "Death Mountain",
        "Shops and games", "Item fanfare", "Hyrule Castle", "Light World dungeon", "Cave", "Boss beaten", "Sanctuary", "Boss fight", "Dark World dungeon", "Fortune teller", "Secret way",
        "Zelda rescued", "Crystal maiden", "Fairy fountain", "Pyramid", "Agahnim beaten", "Ganon's message", "Ganon fight", "Triforce room", "Ending", "Credits"
    };
    public static string Named(int n) => n <= s_names.Length ? $"{n} - {s_names[n - 1]}" : $"{n}";

    private string NameOf((string Key, string Name, MusicTrack Track, int Song) p) => Chosen(p.Key) switch
    {
        First => "Zelda 1", Silent => "Silent", 0 => $"Zelda 3: {Named((int)p.Track)}",
        Own => File.Exists(FileFor(p.Key)) ? Path.GetFileName(Path.GetDirectoryName(FileFor(p.Key))) + ": " + SetSong(FileFor(p.Key)) : "Zelda 1 (its file is gone)",
        var n => $"Pack: {Named(n)}"
    };
    private static string SetSong(string file) => NumberOf(file) is > 0 and var n && Path.GetExtension(file).Equals(".pcm", StringComparison.OrdinalIgnoreCase) ? Named(n) : Path.GetFileNameWithoutExtension(file);

    private void Put(string key, int choice, string file = "")
    {
        _ctx.Settings.Set("MusicFile" + key, file);
        _ctx.Settings.Set("Music" + key, choice);
    }

    /// <summary>What plays where.</summary>
    public ModMenu Menu()
    {
        Hold();
        var sets = _sets.All();
        var menu = new ModMenu("Music", "What plays where") { KeepsSound = true, OnClose = Release };
        menu.Submenu("Listen to the songs", Player, "Zelda 1's songs, and your own sets beside them.");
        menu.Submenu("Use a whole set", () => Whole(sets), "One set everywhere, each song at its place. Single places can still be changed after.");
        menu.Header("Your own music");
        string said = null;
        int packs = sets.Count(s => s.IsPack), own = sets.Length - packs;
        menu.Button("Open the music folder", () => said = _sets.Open(), $"This mod's \"{MusicSets.Folder}\" folder. Make a folder in it for each set of music and put the songs in that (.mp3, .ogg, .wav or .pcm). The file \"How to add music\" there explains it.");
        menu.Text(() => said ?? $"Found: {own} in this mod's own folder, {packs} from the Music packs mod. That mod is not needed.");
        menu.Header("One place at a time");
        foreach (var place in s_places) { var p = place; menu.Submenu(p.Name, () => One(p, sets), (p.Song == OriginalMusic.Silence ? "Zelda 1 has no music in its caves. " : "") + "Zelda 1's song, Zelda 3's, a song from any of your sets, or none."); menu.Text(() => "    " + NameOf(p)); }
        menu.Text("The game's music waits while this menu is open. You hear each song as you choose it.");
        return menu;
    }

    private ModMenu Whole(MusicSets.Set[] sets)
    {
        var menu = new ModMenu("Use a whole set", "Every place at once") { KeepsSound = true, OnClose = Quiet };
        string said = "";
        menu.Text(() => said);
        menu.Button("Zelda 1's songs", () => { foreach (var p in s_places) Put(p.Key, First); said = "Zelda 1's songs play everywhere."; });
        menu.Button("Zelda 3's songs", () => { foreach (var p in s_places) Put(p.Key, 0); said = "Zelda 3's songs play everywhere, or your music pack's if one is on."; });
        foreach (var set in sets)
            menu.Button(set.Name, () =>
            {
                var none = new List<string>();
                foreach (var p in s_places) if (MusicSets.For(set, p.Key, (int)p.Track) is { } song) Put(p.Key, Own, song.File); else { Put(p.Key, First); none.Add(p.Name); }
                said = $"{set.Name} plays now." + (none.Count == 0 ? "" : $" It has no song named for: {string.Join(", ", none)}. Zelda 1's play there.");
            }, $"{set.Songs.Length} songs{(set.IsPack ? ", from the Music packs mod's folder" : "")}. Each goes to its place by its name, or by its number in Zelda 3.");
        if (sets.Length == 0) menu.Text($"No set yet. Make a folder for one in this mod's \"{MusicSets.Folder}\" folder.");
        return menu;
    }

    private ModMenu One((string Key, string Name, MusicTrack Track, int Song) p, MusicSets.Set[] sets)
    {
        var menu = new ModMenu(p.Name, "What plays here") { KeepsSound = true, OnClose = Quiet };
        menu.Text(() => "Now: " + NameOf(p));
        menu.Button("Zelda 1", () => { Put(p.Key, First); Hear(p.Name, p.Song); });
        menu.Button($"Zelda 3: {Named((int)p.Track)}", () => { Put(p.Key, 0); Hear(p.Name, FileOf((int)p.Track)); }, "Zelda 3's own song, or your music pack's track of that number if one is on. Zelda 3's own is heard in the game only.");
        menu.Button("Silent", () => { Put(p.Key, Silent); Quiet(); });
        foreach (var set in sets)
        {
            menu.Header(set.Name);
            foreach (var song in set.Songs) menu.Button(song.Name, () => { Put(p.Key, Own, song.File); Hear(song.Name, song.File); }, Path.GetFileName(song.File));
        }
        // the pack that is on now, when it is none of those (or was chosen by number before there were sets)
        var there = sets.Any(s => s.IsPack) ? Array.Empty<int>() : Tracks();
        if (there.Length > 0) menu.Header("The music pack that is on");
        foreach (int n in there) menu.Button(Named(n), () => { Put(p.Key, n); Hear(p.Name, FileOf(n)); });
        return menu;
    }

    /// <summary>Each song on its own, to compare.</summary>
    private ModMenu Player()
    {
        Quiet();
        var menu = new ModMenu("Listen", "Zelda 1's songs and your own") { KeepsSound = true, OnClose = Quiet };
        menu.Text(() => $"Playing: {_heard}");
        menu.Button("Stop", Quiet);
        menu.Header("Zelda 1");
        foreach (var (number, name) in OriginalMusic.Songs)
            menu.Button(name, () => Hear(name, number), "Also saved as a .wav file in this mod's Music folder. Keep these for yourself: they are Nintendo's music.");
        menu.Text(() => Songs?.State ?? "Choose your ROM first.");
        var sets = _sets.All();
        foreach (var set in sets)
        {
            menu.Header(set.Name);
            foreach (var song in set.Songs) menu.Button(song.Name, () => Hear(song.Name, song.File), Path.GetFileName(song.File) + (song.Number > 0 ? ". The names are the usual ones of Zelda 3 packs: yours may have others." : ""));
        }
        var there = sets.Any(s => s.IsPack) ? Array.Empty<int>() : Tracks();
        if (there.Length == 0) return menu;
        menu.Header("Your music pack");
        if (_playing == null) return menu.Text("Play the game until one of the pack's tracks is heard, then come back.");
        foreach (int n in there) if (FileOf(n) is { } file) menu.Button(Named(n), () => Hear(Named(n), file), Path.GetFileName(file) + ". The names are the usual ones of these packs: yours may have others.");
        return menu;
    }
}
