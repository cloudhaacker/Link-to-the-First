using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// The two quests. Each game file plays one of them; the land, its secrets and the dungeons are those of the file played. After Zelda is
/// found the second one is offered, and the file goes over to it with nothing but three hearts, as in the first game.
/// </summary>
public sealed partial class LinkToTheFirstMod
{
    private readonly Look[] _lookOf = new Look[3];
    private readonly Dictionary<(int Quest, int Level), Dungeon> _dug = new();       // every dungeon of both; _dungeons: those of the quest played
    private readonly Dictionary<int, ModDungeon> _kept = new();                       // (their keys, map and compass: one for each level)
    private bool _offer, _begin;

    private int QuestOfFile => _ctx.FileData.Get("Quest", 1) == 2 ? 2 : 1;
    private bool NewFilesBeginSecond => _ctx.Settings.Get("NewFilesSecond", false);

    // A screen's walls, and the ways that lead inside.
    private void LayScreen(RomReader rom, int s)
    {
        var map = rom.Screen(s);
        int sx = s % 16, sy = s / 16;
        Walls(rom, Land, sx * RomReader.ScreenW, TopPx + sy * RomReader.ScreenH, map);
        for (int y = 0; y < 11; y++)
            for (int x = 0; x < 16; x++)
            {
                var at = (sx * 16 + x, Top + sy * 11 + y);
                _waysIn.Remove(at);
                if (!IsWayIn(map, x, y) || rom.InsideOf(s) == 0) continue;
                _waysIn[at] = s;
                Game.World.Tiles.SetOutdoors(_world, at.Item1 * 16, at.Item2 * 16, 2, 2, TileBehavior.Floor);
            }
    }

    // The nine dungeons of the quest the reader is at.
    private void Dig(RomReader rom, DungeonSprites foes)
    {
        for (int level = 1; level <= 9; level++)
        {
            if (!_kept.TryGetValue(level, out var kept))
            {
                kept = _kept[level] = _ctx.CreateDungeon($"Dungeon{level}");
                kept.Name = $"Level {level}";
            }
            var dungeon = _dug[(rom.Quest, level)] = new Dungeon(_ctx, rom, level, foes, kept, () => Out(_ctx.FileData.Get("OutX", StartTileX), _ctx.FileData.Get("OutY", StartTileY)));
            (dungeon.Recorder, dungeon.Rod, dungeon.PlayOver) = (_recorder, _rod, _music.PlayOver);
            (dungeon.Nearly, dungeon.Freed, dungeon.KingSong, dungeon.FreeSong) = (GetReady, TheEnd, () => Own(OriginalMusic.Ganon), () => Own(OriginalMusic.Triforce));
            dungeon.Feats = _feats;
            if (rom.Quest == 1) _dungeons[level] = dungeon;
            _ctx.Log($"{(rom.Quest == 2 ? "Second quest, level" : "Level")} {level}: {dungeon.RoomCount} rooms");
        }
    }

    private void DigSecond(RomReader rom, DungeonSprites foes)
    {
        rom.Quest = 2;
        Dig(rom, foes);
        rom.Quest = 1;
    }

    /// <summary>The land and the dungeons are those of the file played (another file, or a saved state, may have been loaded).</summary>
    private void KeepQuest()
    {
        int quest = QuestOfFile;
        if (_rom == null || _rom.Quest == quest || _ctx.FileData.File == 0) return;
        var differ = _rom.ScreensThatDiffer().ToList();
        _crossing.Leave();
        _secrets.Forget();                                           // (the land as the file has it)
        _rom.Quest = quest;
        _look = _lookOf[quest] ??= new Look(_rom);
        foreach (int s in differ) LayScreen(_rom, s);
        foreach (int s in _there) Unshow(s);
        _there.Clear();
        _around = -1;
        Array.Clear(_pictures);
        Array.Clear(_frames);
        for (int s = 0; s < 128; s++) LandMapScreen.Forget(s);
        Lay();
        _secrets.Search();
        Enemies.Set(_rom, Top);
        for (int level = 1; level <= 9; level++)
        {
            _dungeons[level] = _dug[(quest, level)];
            _kept[level].Name = $"Level {_dungeons[level].Sign}";
        }
        _ctx.Log($"Quest {quest}: {differ.Count} screens differ, {_secrets.Count} hidden ways");
    }

    // Each dungeon had keys of its own before 0.22, and those bought opened nothing: all together, once.
    private void GatherKeys()
    {
        if (_ctx.FileData.Has("Keys") || !Game.World.IsPlaying || !IsOurs()) return;
        _ctx.FileData.Set("Keys", _kept.Values.Sum(d => d.Keys is > 0 and < 100 and var n ? n : 0) + _ctx.FileData.Get("Item19", 0));
        _ctx.FileData.Remove("Item19");
    }

    // ---- From the first to the second

    private ModMenu SecondQuest() => new ModMenu("The second quest", "Other dungeons, other secrets, tougher enemies")
        .Text(() => _rom == null ? "Choose your ROM first." : !IsPlayedNow ? "No game file of this quest is being played." : _rom.Quest == 2 ? "This game file plays the second quest." : CanBegin ? "You found Zelda: this game file can go over to the second quest." : "This game file plays the first quest. The second one opens once you have found Zelda.")
        .Button("Begin it in this game file", () => _begin = true, "Link starts over with three hearts and no sword, and this file's first quest is gone, as in Zelda 1. Copy the file on the file select first if you want to keep it. It begins when you close the menu.", () => CanBegin)
        .Choice("New game files", new[] { "The first quest", "The second quest" }, () => NewFilesBeginSecond ? 1 : 0, v => _ctx.Settings.Set("NewFilesSecond", v == 1),
            "Which quest a new game file starts. A file named ZELDA always starts the second one, as in Zelda 1.");

    private bool IsPlayedNow => _rom != null && (int)Game.World.Module >= 7 && IsOurs();
    private bool CanBegin => IsPlayedNow && _ctx.FileData.Get("Won", false) && !_begin;

    // On the land with nothing going on: what the ending promised is asked. True: he is taken away.
    private bool Offers()
    {
        if (_begin) { BeginSecond(); return true; }
        if (!_offer || _wait > 0 || Game.Link.State != LinkState.Ground) return false;
        string again = _rom.Quest == 2 ? "Play the second quest once more?" : "Another quest awaits you! New dungeons, new secrets.";
        if (Game.Texts.Ask(again + " You start over with three hearts and no sword. Begin it now?", new[] { "Yes", "Not yet" }, n =>
        {
            if (n == 0) _begin = true;
            else Game.Texts.Show("Find it in the mod's options when you are ready.");
        })) _offer = false;
        return false;
    }

    // What a game file keeps of its quest (the rest is of the player: what he has achieved).
    private static readonly string[] s_ofQuest =
    {
        "LandSeen", "LandIn", "InScreen", "OutX", "OutY", "Place", "Opened", "Bracelet", "Triforce", "Whirled", "Raft", "Ladder", "MagicKey", "Book", "Silver",
        "RedCandle", "Power", "Letter", "HadBombs", "MoreBombs", "Coast", "HasArrows"
    };

    private void BeginSecond()
    {
        (_begin, _offer) = (false, false);
        var kept = _ctx.FileData;
        foreach (string key in s_ofQuest) kept.Remove(key);
        for (int i = 0; i < 0x40; i++) kept.Remove($"Item{i:X2}");
        for (int s = 0; s < 128; s++) kept.Remove($"Taken{s:X2}");
        Dungeon.Forget(kept);
        foreach (var d in _kept.Values) (d.Keys, d.HasMap, d.HasCompass) = (0, false, false);
        kept.Set("Quest", 2);
        kept.Set("Keys", 0);

        var items = Game.Items;
        foreach (var id in new[] { ItemId.Bow, ItemId.Boomerang, ItemId.Lamp }) items[id].Level = 0;
        foreach (var worn in new[] { Equipment.Sword, Equipment.Armor, Equipment.Gloves }) items[worn].Level = 0;
        items[Equipment.Shield].Level = 1;
        foreach (var bottle in items.Bottles) bottle.Content = BottleContent.None;
        items.Mods.Take(_recorder);
        items.Mods.Take(_rod);
        (Game.Link.MaxHealth, Game.Link.Health) = (24, 24);
        (Game.Link.Rupees, Game.Link.Bombs, Game.Link.Arrows) = (0, 0, 0);
        DungeonSprites.NoSword = false;
        DungeonSprites.SwordStopped = _whirl = 0;
        _hints.Forget();
        KeepQuest();
        _ctx.Log("The second quest begins");
        Game.Sound.PlayEffect(SoundEffect.Secret);
        Out(StartTileX, StartTileY, false);
    }

    // The first game's own way into it: a file with her name. (The game keeps a name as the numbers of its letters' pictures.)
    private static bool IsNamedZelda()
    {
        for (int i = 0; i < 6; i++) if (LetterOfName(i) != (i < 5 ? "ZELDA"[i] - 'A' : -1)) return false;
        return true;
    }
    // 0-25 A-Z, 26-51 a-z, 52-61 the digits; -1: none
    private static int LetterOfName(int i)
    {
        const int Name = 0xF000 + 0x3D9, Blank = 0xA9;
        var ram = Game.Memory.g_ram;
        int tile = ram[Name + 2 * i] | ram[Name + 2 * i + 1] << 8, letter = tile >> 1 & 0xF0 | tile & 15;
        return tile == Blank || letter > 61 ? -1 : letter;
    }
    // In the first game's letters (the digits come first there; it has no small ones).
    private static byte[] NameOfFile() => Enumerable.Range(0, 6).Select(LetterOfName).Select(l => (byte)(l < 0 ? 0x24 : l < 26 ? 10 + l : l < 52 ? 10 + l - 26 : l - 52)).ToArray();

    // The lives lost in this file, for the second quest's last page.
    private bool _dying;
    private void CountLives()
    {
        bool dying = (int)Game.World.Module == 0x12;
        if (dying && !_dying && IsOurs()) _ctx.FileData.Set("Lost", _ctx.FileData.Get("Lost", 0) + 1);
        _dying = dying;
    }

    // ---- A red bubble took his sword

    private bool _swung;
    private Buttons WithoutSword(Buttons held)
    {
        if (!UnderOurs && Game.World.ModWorld != _world) return held;
        // (whatever fills many hearts gives it back: a fairy, a medicine)
        if (Game.Memory.link_hearts_filler >= 40) { DungeonSprites.NoSword = false; return held; }
        bool b = (held & Buttons.B) != 0;
        if (b && !_swung && Game.World.IsPlaying) Game.Sound.PlayEffect(SoundEffect.Error);
        _swung = b;
        return held & ~Buttons.B;
    }
}
