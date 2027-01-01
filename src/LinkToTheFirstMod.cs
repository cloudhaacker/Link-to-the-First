using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// Turns the player's own NES cartridge file into a world to walk in. The whole overworld, its caves and
/// its nine dungeons, in its own look or in Zelda 3's. Idea, design and tests: cloudhaacker. Code: Claude (AI).
/// </summary>
public sealed partial class LinkToTheFirstMod : Mod
{
    public override string Id => "LinkToTheFirst";
    public override string Name => "Link to the First";
    public override Version Version => new(0, 27, 2);
    public override string Author => "cloudhaacker, Claude AI";
    public override string Description => "EARLY TEST. The original NES game, played inside Triforge: the whole overworld, both quests with their nine dungeons each, and the endings. "
        + "Play it in Zelda 3's look or in the classic NES look, scrolling smoothly or screen by screen, and switch at any time. Maps that fill in as you explore, optional hints, saves that go on where you stopped, achievements of its own.\n\n"
        + "You need your own NES ROM file (.nes, the original USA version works best): the mod asks for it once and copies it into its folder on your computer. No ROM and no game graphics, music or text are included, and please don't ask for them. It does not use the Internet.\n\n"
        + "It is not finished, and nobody has reported a full playthrough yet. Give it a profile of its own and start a new game file.\n\n"
        + "Ideas, design and testing by cloudhaacker. All of the code by Claude, Anthropic's AI. A fan project, not made or approved by Nintendo.";
    public override string Website => "https://github.com/cloudhaacker/Link-to-the-First";
    public override void LoadServer(ModServer server) { }

    private const string Kept = "my-rom.nes";
    private static readonly WorldCell Land = new(0, 0);
    private const int CaveDoorX = 7, CaveDoorY = 11;     // where Link arrives in the cave
    // Every map lies 3 tiles under its area's top: the status bar's height, so that a whole screen shows under it.
    private const int Top = 3, TopPx = Top * 16, LandH = RomReader.Down * 11 + Top + 1;

    private ModContext _ctx;
    private ModWorld _world;
    private RomReader _rom;
    private readonly Dictionary<(int, int), int> _waysIn = new();   // tile of the land -> its screen
    private int _wait;
    private CaveScene _caves;
    private PackMusic _music;
    private Sounds _sounds;
    private Hints _hints;
    private Opening _opening;
    private int _bound;                                             // the dungeon he goes into
    private EntranceId _caveDoor;
    private Buttons _held;
    private int _both;
    private bool _quiet;
    private bool _justOut, _shaped, _landed;
    private string _status = "No ROM chosen yet.";

    public override void Load(ModContext ctx)
    {
        _ctx = ctx;
        _world = ctx.CreateWorld("Overworld");
        _world.Name = "Imported world";
        _world.IsOutdoors = true;
        // a new world is laid out as the game's own, with its areas of 2 x 2 cells: each cell apart first
        for (int cell = 0; cell < 64; cell++)
            _world.SetSmall(WorldCell.At(cell));
        _world.SetArea(Land, 8, 3);
        _world.SetTileSize(Land, RomReader.Across * 16, LandH);
        _world.SetLookFrom(Land, AreaId.LinksHouse);

        string file = File.Exists(ctx.PathOf(Kept)) ? ctx.PathOf(Kept) : Directory.GetFiles(ctx.Folder, "*.nes").FirstOrDefault();
        _hints = new Hints(ctx, () => Game.Items.Mods.Has(_recorder));
        _music = new PackMusic(ctx, () => DungeonHere?.Level ?? _bound);
        if (file != null) Import(File.ReadAllBytes(file));
        if (_rom == null) ctx.AddStartupScreen(Menu);
        ctx.AddMenu("Your NES ROM", Menu);
        _world.SetMusic(Land, MusicTrack.LightWorld);
        _land = song => Game.World.ModWorld == _world ? MusicTrack.LightWorld : _landBefore?.Invoke(song) ?? song;
        KeepSongs();
        Game.Events.Input.Read.Subscribe(e => { if (DungeonSprites.SwordStopped > 0) { DungeonSprites.SwordStopped--; e.Held &= ~Buttons.B; } if (DungeonSprites.NoSword) e.Held = WithoutSword(e.Held); _held = e.Held; if (UnderOurs) e.Held &= ~Buttons.X; });
        Game.Events.World.MapOpening.Subscribe(e => { if (_rom != null && e.World == _world) { e.Cancel = true; OpenMap(null); } });
        Game.Events.Game.FileStarted.Subscribe(_ => FileStarted());
        Game.Events.Frame.Ended.Subscribe(_ => AfterFrame());
    }

    // The land's place is the other game's woods, which has a song of its own wherever it is asked. The engine asks one mod only,
    // the last that wished to be (the Randomizer does too): this quest's answer is put back, and the other mod's holds everywhere else.
    private Func<MusicTrack, MusicTrack> _land, _landBefore;
    private void KeepSongs()
    {
        if (Game.Sound.OverworldMusic != _land) (_landBefore, Game.Sound.OverworldMusic) = (Game.Sound.OverworldMusic, _land);
        _music.KeepRecordings(Game.World.ModWorld == _world || UnderOurs);
    }

    private ModMenu Menu() => new ModMenu("Link to the First", "Early test 0.27.2")
        .Text(() => _status)
        .Choice("Scrolling", new[] { "Smooth", "Screen by screen" }, () => ByScreen ? 1 : 0, v => _ctx.Settings.Set("ByScreen", v == 1),
            "Or press L and R together while playing. Smooth follows Link. Screen by screen stays still until he walks off the edge, and plays in 4:3.")
        .Choice("Enemies outdoors", new[] { "Everywhere in view", "About half as many", "Only on Link's screen, as in Zelda 1" }, () => ByScreen ? 2 : _ctx.Settings.Get("Foes", 0), v => _ctx.Settings.Set("Foes", v),
            "For smooth scrolling, where several screens' enemies are in view at once. They may follow Link a little way off their own screen, then go home. Only on Link's screen: they appear out of smoke as he comes to it, and the others are not there yet. Screen by screen always does that.")
        .Choice("Look", new[] { "Zelda 3", "NES" }, () => Nes ? 1 : 0, v => _ctx.Settings.Set("Nes", v == 1),
            "Or hold L and R together for a second while playing. Zelda 3 draws the land, the dungeons and everyone in them with what Triforge's own game has. NES is the classic look: your ROM's own graphics for all of it, Link, the enemies and the opening too.")
        .Choice("Opening", new[] { "Zelda 1's", "Only the mod's name" }, () => _ctx.Settings.Get("Opening", true) ? 0 : 1, v => _ctx.Settings.Set("Opening", v == 0),
            "Zelda 1's title, story and treasures, run from your ROM and drawn in the look chosen above. Start goes on to the game files.")
        .Choice("A loaded game goes on", new[] { "Where you saved", "At the first screen, as in Zelda 1" }, () => Resumes ? 0 : 1, v => _ctx.Settings.Set("Resume", v == 0),
            "Where you saved: on the land, in a cave or in the same room of a dungeon. Its enemies are back. A life lost still takes you to the dungeon's door or the first screen, as in Zelda 1.")
        .Button("Choose your NES ROM (.nes)", () => Game.Ui.Files.Choose("Your NES ROM", new[] { ".nes" }, (name, bytes) =>
        {
            if (_rom != null) { _status = "A ROM is already in use. To change it, delete my-rom.nes in the mod's folder, then restart."; return; }
            if (Import(bytes)) File.WriteAllBytes(_ctx.PathOf(Kept), bytes);
        }), "It is copied into this mod's folder on your computer, and nowhere else.")
        .Choice("Sword beam", new[] { "Zelda 1", "Zelda 3" }, () => Beam ? 0 : 1, v => _ctx.Settings.Set("SwordBeam", v == 0),
            "Zelda 1: with all hearts full every sword throws its beam. Zelda 3: only the Master Sword does. The spin attack stays either way.")
        .Choice("Enemies at the edge of their screen", new[] { "Stay on it", "Follow a little way" }, () => Enemies.Walls ? 0 : 1, v => _ctx.Settings.Set("FoesStay", v == 0),
            "For smooth scrolling. Stay on it: they lose interest once Link is some six steps away, and spread out again. Follow a little way: they come after him, and turn back sooner the further they are from home.")
        .Choice("Arrows", new[] { "A rupee each, as in Zelda 1", "Counted, as in Zelda 3" }, () => ArrowsCost ? 0 : 1, v => _ctx.Settings.Set("ArrowsCost", v == 0),
            "A rupee each: buy or find arrows once, and each shot costs a rupee; the number beside the arrow is how many you can pay for. Counted: a shop sells 30, and you find more.")
        .Choice("Weapons at trees and cliffs", new[] { "Fly over, as in Zelda 1", "Stop, as in Zelda 3" }, () => TallStops ? 1 : 0, v => { _ctx.Settings.Set("TallStops", v == 1); LayAgain(); },
            "Outdoors, for sword beams, arrows, boomerangs and magic, the enemies' too. In Zelda 1 they fly over everything. Water, rocks, bushes, graves and statues never stop them.")
        .Choice("Magic meter", new[] { "Hidden", "Shown" }, () => _ctx.Settings.Get("MagicMeter", false) ? 1 : 0, v => _ctx.Settings.Set("MagicMeter", v == 1),
            "Zelda 1 has no magic, so nothing here uses it.")
        .Choice("Dark rooms", new[] { "Until the candle burns", "Never" }, () => _ctx.Settings.Get("DarkRooms", true) ? 0 : 1, v => _ctx.Settings.Set("DarkRooms", v == 0),
            "In Zelda 1 some dungeon rooms are dark until you light the candle there. Shows from the next room on.")
        .Choice("Light indoors", new[] { "Lamp light", "As dark as the night", "Dark rooms only", "Flat, as in Zelda 1" }, () => _ctx.Settings.Get("Light", 0), v => _ctx.Settings.Set("Light", v),
            "Lamp light: caves and dungeons are dim, and Link, his candle and the fires light them as they do outside at night. Rain, snow and fog stay outside in any case.")
        .Submenu("Maps", Maps, "X shows the land or the dungeon you are in as it really looks, filling in as you explore.")
        .Submenu("Hints", () => _hints.Menu(), "A chime when a secret is near, and signs on the maps where one is. All off at first.")
        .Submenu("Music", () => _music.Menu(), "Zelda 1's own songs from your ROM, Zelda 3's, or your own sets of music: what plays where, and a player to compare them.")
        .Submenu("Sound effects", () => _sounds?.Menu() ?? new ModMenu("Sound effects", "").Text("Choose your ROM first."), "Zelda 1's own from your ROM or Zelda 3's, all of them or a kind at a time.")
        .Submenu("The second quest", SecondQuest, "Other dungeons and other secrets on the same land. It opens once you have found Zelda, as in Zelda 1, or from here for new game files.")
        .Text("Unzip the ROM first. Then go back and start a NEW game file.");

    // ---- The maps

    private ModMenu Maps() => new ModMenu("Maps", "What X shows")
        .Choice("The land", new[] { "Fills in as you explore", "All of it", "Squares, filling in", "Plain grey, as in Zelda 1" }, () => (int)LandWay, v => _ctx.Settings.Set("LandMap", v),
            "Fills in as you explore: the real land, seen from far away, once you have been there. Squares: a square lights up for each screen you have been on. Plain grey: only Link's place, which is all Zelda 1 shows.")
        .Toggle("Mark what you found", () => _ctx.Settings.Get("MapMarks", true), v => _ctx.Settings.Set("MapMarks", v),
            "The numbers of the dungeons, the shops and the caves you have been in.")
        .Choice("Dungeons", new[] { "The rooms themselves", "Squares, as in Zelda 1" }, () => _ctx.Settings.Get("RoomMap", true) ? 0 : 1, v => _ctx.Settings.Set("RoomMap", v == 0),
            "The rooms you have been in, with a closer view as on the land. The dungeon's map adds a square for each of the others.")
        .Choice("The compass", new[] { "Shows the other rooms too", "Only the Triforce" }, () => _ctx.Settings.Get("CompassRooms", true) ? 0 : 1, v => _ctx.Settings.Set("CompassRooms", v == 0),
            "With the map and the compass, the rooms you have not been in show too, dark until you go there. The compass marks the Triforce either way.");

    private LandMap LandWay => (LandMap)Math.Clamp(_ctx.Settings.Get("LandMap", 0), 0, 3);
    private bool UnderOurs => _rom != null && Game.World.IsIndoors && Interiors.IsOurs(Game.World.Room);
    private bool InCave => UnderOurs && DungeonHere == null;

    // Which screens a game file has seen, and gone inside: a sign for every four of them.
    private bool Has(string key, int screen) => _ctx.FileData.Get(key, "") is { Length: 32 } all && (Convert.ToInt32(all[screen / 4].ToString(), 16) >> screen % 4 & 1) != 0;
    private void Note(string key, int screen)
    {
        if (Has(key, screen)) return;
        var all = (_ctx.FileData.Get(key, "") is { Length: 32 } was ? was : new string('0', 32)).ToCharArray();
        all[screen / 4] = (Convert.ToInt32(all[screen / 4].ToString(), 16) | 1 << screen % 4).ToString("X")[0];
        _ctx.FileData.Set(key, new string(all));
    }

    private void OpenMap(Dungeon dungeon)
    {
        Game.Sound.PlayEffect(SoundEffect.MapOpen);
        if (dungeon != null)
        {
            Game.Ui.Screens.Open(new DungeonMapScreen(dungeon, _ctx.Settings.Get("RoomMap", true), _ctx.Settings.Get("CompassRooms", true), _hints.OnMap && _hints.Tells(Hidden.Bomb)));
            return;
        }
        bool cave = InCave, nes = Nes;
        int at = cave ? _ctx.FileData.Get("InScreen", _rom.StartScreen) : ScreenAt(Game.Link.X + 8, Game.Link.Y + 12);
        int x = cave ? _ctx.FileData.Get("OutX", 0) * 16 + 8 : Game.Link.X + 8, y = (cave ? _ctx.FileData.Get("OutY", Top) * 16 - 8 : Game.Link.Y + 12) - TopPx;
        Game.Ui.Screens.Open(new LandMapScreen(new LandMapScreen.Source
        {
            Picture = s => nes ? _rom.Draw(_rom.Screen(s), s) : _look.Draw(s),
            Seen = s => Has("LandSeen", s),
            Inside = Found,
            Hidden = _hints.OnMap ? _secrets.StillHidden().Where(h => Has("LandSeen", h.S) && _hints.Tells(h.What)).ToArray() : Array.Empty<(int, int, int, Hidden)>(),
            Way = LandWay, Marks = _ctx.Settings.Get("MapMarks", true), Nes = nes, At = at,
            Link = (Math.Clamp(x / 256f - at % 16, 0.03f, 0.97f), Math.Clamp(y / 176f - at / 16, 0.03f, 0.97f))
        }));
    }

    private LandMapScreen.Place Found(int s)
    {
        int inside = _rom.InsideOf(s);
        if (!Has("LandIn", s) && !(_dungeons.TryGetValue(inside, out var d) && d.WasIn(d.First))) return null;
        float x = 0.5f, y = 0.5f;
        foreach (var ((tx, ty), of) in _waysIn) if (of == s) { (x, y) = ((tx % 16 + 0.5f) / 16, (ty - Top - s / 16 * 11 + 0.5f) / 11); break; }
        if (inside is > 0 and < 10) return new($"Level-{_rom.SignOf(inside)}", _rom.SignOf(inside), false, x, y);
        if (inside < 16) return null;
        var (name, shop) = CaveScene.Called(_rom.CaveOf(inside - 16));
        return new(name, 0, shop, x, y);
    }

    // X under a roof is ours: in a cave the other game would show the map of a dungeon.
    private bool _mapHeld;
    private void MapInside()
    {
        bool x = (_held & Buttons.X) != 0;
        if (x && !_mapHeld && UnderOurs && Game.World.IsPlaying) OpenMap(DungeonHere);
        _mapHeld = x;
    }

    private bool ByScreen => _ctx.Settings.Get("ByScreen", false);
    // (a screen at a time has a screen's enemies at a time, always)
    private Enemies.Way FoesNow => ByScreen ? Enemies.Way.OneScreen : (Enemies.Way)Math.Clamp(_ctx.Settings.Get("Foes", 0), 0, 2);

    private bool Import(byte[] bytes)
    {
        var rom = RomReader.Open(bytes, out string problem);
        if (rom == null)
        {
            _status = problem;
            _ctx.LogWarning(problem);
            return false;
        }
        _look = _lookOf[1] = new Look(rom);
        Lay();
        // dark and solid all around the maps
        Dark(Land, 0, 0, 4096, TopPx);
        Dark(Land, 0, TopPx + RomReader.Down * RomReader.ScreenH, 4096, 1536 - TopPx - RomReader.Down * RomReader.ScreenH);
        for (int s = 0; s < 128; s++)
        {
            if (s % 16 == 0) _ctx.Progress("The overworld", s, 128);
            LayScreen(rom, s);
        }
        var inside = rom.Cave();
        Interiors.Make(Interiors.Cave, (x, y) => rom.IsSolid(inside[y * RomReader.TilesW + x]));
        _caves = new CaveScene(_ctx, rom, Game.World.Rooms.WorldX(Interiors.Cave, 0), Game.World.Rooms.WorldY(Interiors.Cave, 0) + Interiors.Top);

        var foes = new DungeonSprites(_ctx, rom);
        DungeonSprites.Classic = _classic = new Classic(rom);
        _recorder = _ctx.RegisterItem(new Recorder(() => foes.Item(0x05, Nes), Played));
        foes.Wave.Burns = () => _ctx.FileData.Get("Book", false);
        _rod = _ctx.RegisterItem(new MagicRod(() => foes.Item(0x10, Nes), foes.Wave));
        Dig(rom, foes);
        _music.Songs = new OriginalMusic(_ctx, rom.Program);
        _sounds = new Sounds(_ctx, rom.Program, () => Nes);
        _crossing = new Crossing(_ctx, rom, TopPx, (x, y, solid) => Game.World.Tiles.SetOutdoors(_world, x * 16, TopPx + y * 16, 2, 2, solid ? Shots.Low : TileBehavior.Floor));
        Drops();
        _ctx.Log(Enemies.Set(rom, Top));
        Enemies.Follow(_world);
        Strength.Begin(_ctx, rom, () => (int)Game.World.Module >= 5 && (Game.World.ModWorld == _world || UnderOurs));
        _secrets = new Secrets(_ctx, rom, TopPx, Changed, PieceOf);
        _feats = new Feats(_ctx, rom, foes, _dungeons, _secrets, _recorder, _rod, IsOurs);
        foreach (var d in _dug.Values) d.Feats = _feats;
        Game.Events.Player.Damaged.Subscribe(_ => DungeonHere?.Hurt());
        // what a sword throws strikes as hard as that sword, as in the first game: the engine gives it the first one's strength
        Game.Events.Sprites.Damaging.Subscribe(e =>
        {
            int sword = Game.Items[Equipment.Sword].Level;
            if (e.Sprite?.ModType is Ganon) { if (!e.BySword) { e.Cancel = true; return; } }        // (nothing else hurts him; what beats him is his own affair)
            if (e.BySword && e.Amount == 2 && sword >= 2 && (UnderOurs || Game.World.ModWorld == _world)) e.Amount = sword == 2 ? 4 : 8;
            if (e.Sprite?.ModType is Ganon) e.Amount = Math.Min(e.Amount, Math.Max(0, e.Sprite.Health - 1));
        });
        _opening = new Opening(_ctx, rom, _music, () => Nes);
        _start = (rom.StartScreen % 16 * 16 + rom.StartX, Top + rom.StartScreen / 16 * 11 + rom.StartY);
        BeginAt(_start);
        Game.Story.SetRule(StoryRule.Rain, () => false);     // the other game's first night
        // its first night, for whatever follows its story's step (a mod's sky, its music): the days after it
        Game.Story.WorldStepRule = () => StoryProgress.ZeldaRescued;
        Game.Story.SetRule(StoryRule.SpawnMenu, () => false);
        Game.Story.SetRule(StoryRule.Intro, () => false);     // nor its Link asleep in the first room he enters
        Game.Story.SetRule(StoryRule.Equipment, () => true);  // its sword and shield, held back until its uncle gives them
        // dying, or leaving, saves: before its own story has begun the other game loads the file again as it was, and what
        // Link had found was lost while the caves stayed empty
        Game.Story.SetRule(StoryRule.SaveOnDeath, () => true);
        Game.Story.NewFile.Hearts = 3;
        Game.Story.NewFile.SetEquipment(Equipment.Shield, 1);
        _rom = rom;
        _caveDoor = Game.World.Entrances.Add(Interiors.Cave, CaveDoorX, CaveDoorY, null, MusicTrack.Cave);
        DigSecond(rom, foes);
        _status = "Your ROM is imported.";
        _ctx.Log($"Imported: 128 screens, {_waysIn.Count} tiles that lead inside, {_secrets.Count} hidden ways");
        return true;
    }

    // The game's own tiles of the land: under the NES look's pictures plain ground, so nothing of the other game shows its
    // effects there; in the Zelda 3 look what each square shows. What stops Link is the same for both (Walls).
    private void Lay()
    {
        _laidNes = Nes;
        _world.Fill(Land, 0, 0, 256, 96, (int)OverworldTile.Grass);
        if (_laidNes) return;
        for (int y = 0; y < RomReader.Down * 11; y++)
            for (int x = 0; x < RomReader.Across * 16; x++)
            {
                int tile = _look.TileOf(x, y);
                _world.SetTile(Land, x, Top + y, tile >= 0 ? tile : _look.Under(x, y));
            }
    }

    private bool Nes => _ctx.Settings.Get("Nes", false);

    // The other look chosen: the pictures around go, and the land is loaded again under Link.
    private void Relook()
    {
        foreach (int s in _there) Unshow(s);
        _there.Clear();
        _around = -1;
        Lay();
        if (Game.World.IsIndoors) return;
        _wait = 60;
        _justOut = _landed = true;
        Game.World.ModWorlds.Warp(_world, _world.AddExit(Land, (Game.Link.X + 8) / 16, (Game.Link.Y + 12) / 16), Facing.Up);   // (without the walk down out of a door)
    }

    /// <summary>What the mod keeps in the game file is written as it changes.</summary>
    public override void OnSaving(ModFileData data)
    {
        DungeonHere?.CountKeys();
        if (!IsOurs()) return;
        if (WhereHeIs() is { } place) data.Set("Place", place); else data.Remove("Place");
    }

    // ---- Going on from where he saved

    private (int X, int Y) _start, _spot;      // the first screen's tile; the last tile of the land he stood on
    private string _back;                      // the place a loaded file goes on from, until he is there
    private bool Resumes => _ctx.Settings.Get("Resume", true);

    // Where every load of a file, and going on after a life lost, puts him.
    private void BeginAt((int X, int Y) tile) => Game.Story.NewFile.StartOutdoors(_world, Land, tile.X, tile.Y);

    // The place kept in the game file: "L x y" on the land, "C" in a cave, "D level room x y side" in a dungeon, "D level" at its
    // door; null: the first screen. A life lost takes him where going on would.
    private string WhereHeIs()
    {
        if ((int)Game.World.Module == 0x12) return _fellIn is { } fell ? $"D {fell.Level}" : null;
        if (_back != null) return _back;                             // (not there yet)
        if (DungeonHere is { } d) return $"D {d.Level} {d.Spot}".Trim();
        if (InCave) return "C";
        return _spot == default ? null : $"L {_spot.X} {_spot.Y}";
    }

    // A file is loaded from the file select, before the game puts Link anywhere.
    private void FileStarted()
    {
        KeepSongs();
        if (_rom == null) return;
        (_back, _spot, _fellIn) = (null, default, null);
        _hints.Forget();
        DungeonSprites.NoSword = false;
        if (_ctx.FileData.IsNewFile && (NewFilesBeginSecond || IsNamedZelda())) _ctx.FileData.Set("Quest", 2);
        _offer = _begin = false;
        KeepQuest();
        BeginAt(_start);
        if (_ctx.FileData.IsNewFile || !Resumes || _ctx.FileData.Get("Place", "") is not { Length: > 0 } place) return;
        _secrets.Sync();                                             // the land as this file has it
        var at = place.Split(' ');
        int N(int i) => at.Length > i && int.TryParse(at[i], out int n) ? n : -1;
        if (at[0] == "L")
        {
            if (!IsFree(N(1), N(2))) return;
            BeginAt((N(1), N(2)));
        }
        else
        {
            // by the way he went in: he goes on inside as soon as the land is there, and it is not seen
            if (at[0] == "D" ? !_dungeons.ContainsKey(N(1)) : at[0] != "C" || _rom.InsideOf(_ctx.FileData.Get("InScreen", _rom.StartScreen)) < 16) return;
            BeginAt((_ctx.FileData.Get("OutX", _start.X), _ctx.FileData.Get("OutY", _start.Y)));
        }
        _back = place;
        _ctx.Log($"The game goes on at {place}");
    }

    // He is on the land: inside, if that is where he saved. True: he is on his way.
    private bool GoBack()
    {
        var at = _back.Split(' ');
        _back = null;
        BeginAt(_start);
        _justOut = _landed = true;                                             // (a way in he stands on waits until he has stepped off it)
        if (at[0] == "L") { Game.Memory.countdown_for_blink = 90; return false; }      // (someone may stand right where he is)
        _wait = 60;
        if (at[0] == "C") { _caves.Nes = Nes; Game.World.EnterEntrance(_caveDoor); return true; }
        var dungeon = _dungeons[int.Parse(at[1])];
        _bound = dungeon.Level;
        dungeon.Nes = Nes;
        dungeon.Resume(at[2..]);
        return true;
    }

    // Nothing of a tile of the land stops Link, and it leads nowhere.
    private bool IsFree(int x, int y)
    {
        int row = y - Top;
        if (x is < 0 or >= RomReader.Across * 16 || row is < 0 or >= RomReader.Down * 11 || _waysIn.ContainsKey((x, y))) return false;
        var map = _rom.Screen(row / 11 * 16 + x / 16);
        int at = row % 11 * 2 * RomReader.TilesW + x % 16 * 2;
        return !_rom.IsSolid(map[at]) && !_rom.IsSolid(map[at + 1]) && !_rom.IsSolid(map[at + RomReader.TilesW]) && !_rom.IsSolid(map[at + RomReader.TilesW + 1]);
    }

    // Put on a square of the land, he stands with his feet in the one below: where that stops him, among trees, he could go neither left nor right.
    private void StandClear()
    {
        if (!_landed || (int)Game.World.Module != 9 || Game.Memory.submodule_index != 0 || Game.Link.State != LinkState.Ground) return;
        _landed = false;
        int x = (Game.Link.X + 8) / 16, y = (Game.Link.Y + 12) / 16;
        bool Stops(int by) => Game.World.Tiles.BehaviorAt(x * 16 + by, y * 16 + 20) is { } kind && (kind == TileBehavior.Solid || kind == Shots.Low);
        if (Game.Link.Y + 24 > (y + 1) * 16 && (Stops(2) || Stops(13))) (Game.Link.X, Game.Link.Y) = (x * 16, y * 16 - 8);
        // (a game saved right here goes on beside the stairs)
        if (IsFree(x, y)) return;
        foreach (var (dx, dy) in new[] { (0, 1), (-1, 0), (1, 0), (0, -1) }) if (IsFree(x + dx, y + dy)) { _spot = (x + dx, y + dy); return; }
    }

    private void KeepSpot()
    {
        var tile = ((Game.Link.X + 8) / 16, (Game.Link.Y + 12) / 16);
        if (tile != _spot && Game.Link.State == LinkState.Ground && IsFree(tile.Item1, tile.Item2)) _spot = tile;
    }

    // ---- The end

    private Task<NesConsole> _end;
    // One of the first game's songs, where its own play.
    private string Own(int song) => _music.IsFirst("D9") ? _music.Songs.PathOf(song) : null;

    // Its console takes a moment to get there: begun as he comes to Ganon's room or Zelda's.
    private void GetReady()
    {
        if (_end != null) return;
        int ring = Math.Min(2, Game.Items[Equipment.Armor].Level);
        var program = _rom.Program;
        bool second = _rom.Quest == 2;
        var name = NameOfFile();
        int lives = _ctx.FileData.Get("Lost", 0);
        _end = Task.Run(() => { try { return Ending.Prepare(program, ring, second, name, lives); } catch (Exception) { return null; } });
    }

    private void TheEnd()
    {
        GetReady();
        var console = _end.Result;
        _end = null;
        if (console == null) { _ctx.LogWarning("The end could not be run from this file."); Ended(); return; }
        Game.Ui.Screens.Open(new Ending(console, _rom.Program, _opening?.Art, Nes, () => { if (_music.Songs is { Ready: true }) _music.PlayOver(_music.Songs.PathOf(OriginalMusic.End)); }, Ended));
    }

    // Out again where the quest began, with all he has.
    private void Ended()
    {
        Game.Sound.StopMusic();
        DungeonHere?.Leave();
        Game.Link.Heal(Game.Link.MaxHealth);
        Out(StartTileX, StartTileY, false);
        _offer = true;
    }

    private Secrets _secrets;
    private Crossing _crossing;
    private Recorder _recorder;
    private MagicRod _rod;

    // The recorder on the land: to the door of a dungeon whose piece of the Triforce he has, the next one's each time.
    private int _whirl;
    private void Played()
    {
        if (Game.World.IsIndoors || Game.World.ModWorld != _world || _crossing.Sails) return;
        if (_secrets.Played(ScreenAt(Game.Link.X + 8, Game.Link.Y + 12))) return;
        int have = _ctx.FileData.Get("Triforce", 0);
        if (have != 0) _whirl = 100;
    }

    private void Whirl()
    {
        if (_whirl == 0 || --_whirl > 0) return;
        int have = _ctx.FileData.Get("Triforce", 0), level = _ctx.FileData.Get("Whirled", 0);
        do level = level % 8 + 1; while ((have >> level - 1 & 1) == 0);
        _ctx.FileData.Set("Whirled", level);
        foreach (var (at, s) in _waysIn)
            if (_rom.InsideOf(s) == level) { _crossing.Leave(); Game.Sound.PlayEffect(SoundEffect.Warp); Out(at.Item1, at.Item2 + 1, false); return; }
    }

    // What the player chose of the two games' rules.
    private bool _hiddenMeter, _hiddenArrows;
    private void Rules()
    {
        Game.Items.Functions.SwordBeamFrom = Beam ? 1 : null;
        Game.Items.Functions.BombCapacity = Dungeon.Carries(_ctx);
        Dungeon.DarkRooms = _ctx.Settings.Get("DarkRooms", true);
        Lamp.Chosen = (Lamp.Way)Math.Clamp(_ctx.Settings.Get("Light", 0), 0, 3);
        Art.Nes = Nes;
        _classic.Update(Nes);
        _rod.Update();
        if (Game.World.IsPlaying && (UnderOurs || Game.World.ModWorld == _world)) Purse();
        Enemies.Walls = _ctx.Settings.Get("FoesStay", true);
        bool hide = !_ctx.Settings.Get("MagicMeter", false);
        if (hide != _hiddenMeter) Game.Ui.Hud.SetPart(HudPart.MagicMeter, 0, 0, _hiddenMeter = hide);
        TakeOutMeter(hide);
        // arrows that are paid for have no number, as in the first game: the keys move up to where it was
        bool none = ArrowsCost && (UnderOurs || Game.World.ModWorld == _world);
        if (none != _hiddenArrows)
        {
            _hiddenArrows = none;
            Game.Ui.Hud.SetPart(HudPart.Arrows, 0, 0, none);
            Game.Ui.Hud.SetPart(HudPart.Keys, none ? -3 : 0, 0, false);
        }
        // the meter's column holds the item box's left side too: drawn again
        if (hide && Game.Graphics.IsHudShown) Game.Graphics.DrawHud(s_boxSide, 0, 37, 20);     // (the engine slides it with the bar, as the menu comes and goes)
        foreach (var d in _dungeons.Values) d.ByScreen = ByScreen;
        foreach (var d in _dungeons.Values) d.Fanfare = _music.IsFirst("D" + d.Level) ? _music.Songs.PathOf(OriginalMusic.Triforce) : null;
    }
    // The game goes on writing the hidden meter in its own table of the bar, unseen. A mod that lays light over the picture (Open Dungeons) reads
    // there what the bar covers, and would leave a dark shape of it: taken out of there too.
    private readonly ushort[] _meter = new ushort[18];
    private bool _meterOut;
    private void TakeOutMeter(bool hide)
    {
        const ushort blank = 0x207F;
        if (!hide && !_meterOut || (int)Game.World.Module is < 6 or 0x14) return;
        for (int i = 0; i < _meter.Length; i++)
        {
            int at = i / 3 * 32 + 2 + i % 3;
            ushort there = Game.Memory.Get_hud_tile_indices_buffer(at);
            if (hide && there != blank) { _meter[i] = there; Game.Memory.Set_hud_tile_indices_buffer(at, blank); }
            else if (!hide && there == blank && _meter[i] != 0) Game.Memory.Set_hud_tile_indices_buffer(at, _meter[i]);
        }
        _meterOut = hide;
    }
    private static readonly ModImage s_boxSide = BoxSide();
    private static ModImage BoxSide()
    {
        const uint gold = 0xFF00ADE7, white = 0xFFFFFFFF;
        var px = new uint[5 * 22];
        for (int y = 0; y < 22; y++)
        {
            string row = y is 0 or 21 ? " gggg" : y is 1 or 20 ? "ggwww" : y is 2 or 19 ? "gww  " : "gw   ";
            for (int x = 0; x < 5; x++) px[y * 5 + x] = row[x] == 'g' ? gold : row[x] == 'w' ? white : 0;
        }
        return new ModImage(5, 22, px);
    }
    private bool ArrowsCost => _ctx.Settings.Get("ArrowsCost", true);

    // ---- What Link carries, as the first game counts it. Each frame of play.

    private readonly BottleContent[] _drunk = new BottleContent[4];
    private int _arrows = -1;
    private void Purse()
    {
        // the keys show everywhere: the engine has a count for its dungeons only
        byte keys = (byte)Math.Clamp(_ctx.FileData.Get("Keys", 0), 0, 99);
        if (DungeonHere == null && Game.Memory.link_num_keys != keys)
        {
            Game.Memory.link_num_keys = keys;
            Game.Link.Bombs = Game.Link.Bombs;                   // (has the numbers written again)
        }

        // the red medicine is for twice: what is left of it is the blue one
        var bottles = Game.Items.Bottles;
        for (int i = 0; i < _drunk.Length; i++)
        {
            if (_drunk[i] == BottleContent.RedPotion && bottles[i].Content == BottleContent.Empty) bottles[i].Content = BottleContent.BluePotion;
            _drunk[i] = bottles[i].Content;
        }

        // arrows, once he has any, are paid for as they are shot
        if (!_ctx.FileData.Get("HasArrows", false))
        {
            _arrows = -1;
            if (Game.Link.Arrows == 0) return;
            _ctx.FileData.Set("HasArrows", true);
        }
        if (!ArrowsCost) { _arrows = -1; return; }
        int there = Game.Link.Arrows;
        if (_arrows - there is 1 or 2) Game.Link.Rupees -= Math.Min(Game.Link.Rupees, _arrows - there);
        _arrows = Math.Min(Game.Link.Rupees, 30);
        if (there != _arrows) Game.Link.Arrows = _arrows;
        _arrows = Game.Link.Arrows;
    }

    private bool TallStops => _ctx.Settings.Get("TallStops", false);
    private void LayAgain()
    {
        if (_rom == null) return;
        _crossing.Leave();
        for (int s = 0; s < 128; s++) LayScreen(_rom, s);
    }
    private bool Beam => _ctx.Settings.Get("SwordBeam", true);
    private readonly Dictionary<int, Dungeon> _dungeons = new();
    private Dungeon _fellIn;
    private bool _arriving = true;

    // A screen's squares are others: what stops Link, the ways in, the pictures.
    private void Changed(int s)
    {
        int sx = s % 16, sy = s / 16;
        _look.Refresh(s);
        LayScreen(_rom, s);
        LandMapScreen.Forget(s);
        if (!_laidNes)
            for (int y = sy * 11; y < sy * 11 + 11; y++)
                for (int x = sx * 16; x < sx * 16 + 16; x++)
                    if (_look.IsChanged(x, y)) _world.SetTile(Land, x, Top + y, _look.TileOf(x, y) is >= 0 and var tile ? tile : _look.Under(x, y));
        _frames[s] = _pictures[s] = null;
        if (!_there.Contains(s) || Game.World.ModWorld != _world) return;
        _justOut = true;                            // stairs that open under Link wait until he has stepped off them
        Unshow(s);
        Show(s);
    }

    private ModImage PieceOf(int s, int x, int y)
    {
        var from = _laidNes ? _rom.Draw(_rom.Screen(s), s) : _look.Draw(s);
        var px = new uint[256];
        for (int row = 0; row < 16; row++) Array.Copy(from, (y * 16 + row) * RomReader.ScreenW + x * 16, px, row * 16, 16);
        return new ModImage(16, 16, px);
    }

    private static int ScreenAt(int x, int y) =>
        Math.Clamp((y - TopPx) / RomReader.ScreenH, 0, RomReader.Down - 1) * 16 + Math.Clamp(x / RomReader.ScreenW, 0, RomReader.Across - 1);

    private void Dark(WorldCell area, int x, int y, int w, int h) =>
        Game.World.Tiles.SetOutdoors(_world, ModWorld.AreaX(area) + x, ModWorld.AreaY(area) + y, w / 8, h / 8, TileBehavior.Solid);

    // Both lower tiles count: the top of a doorway is its frame.
    private static bool IsWayIn(byte[] map, int x, int y) =>
        RomReader.IsWayIn(map[(y * 2 + 1) * 32 + x * 2]) && RomReader.IsWayIn(map[(y * 2 + 1) * 32 + x * 2 + 1]);

    private void Walls(RomReader rom, WorldCell area, int x, int y, byte[] map)
    {
        int wx = ModWorld.AreaX(area) + x, wy = ModWorld.AreaY(area) + y;
        for (int ty = 0; ty < RomReader.TilesH; ty++)
            for (int tx = 0; tx < RomReader.TilesW; tx++)
                Game.World.Tiles.SetOutdoors(_world, wx + tx * 8, wy + ty * 8,
                    !rom.IsSolid(map[ty * RomReader.TilesW + tx]) ? TileBehavior.Floor : TallStops && _look.IsTall(x / 16 + tx / 2, (y - TopPx) / 16 + ty / 2) ? TileBehavior.Solid : Shots.Low);
    }

    // ---- The pictures: only of the screens around Link. The engine finds a picture's tile by a key that spreads badly:
    // with the 128 screens there at once, each of a line's tiles went through hundreds of others, and the game slowed down.

    private readonly HashSet<int> _there = new();
    private readonly ModImage[] _pictures = new ModImage[129];
    private int _around = -1;

    private void ShowAround()
    {
        int at = ScreenAt(Game.Link.X + 8, Game.Link.Y + 12);
        if (at == _around) return;
        _around = at;
        var wanted = new HashSet<int>();
        for (int sy = Math.Max(0, at / 16 - 1); sy <= Math.Min(RomReader.Down - 1, at / 16 + 1); sy++)
                for (int sx = Math.Max(0, at % 16 - 1); sx <= Math.Min(RomReader.Across - 1, at % 16 + 1); sx++)
                    wanted.Add(sy * 16 + sx);
        foreach (int s in _there.Where(s => !wanted.Contains(s)).ToList())
        {
            Unshow(s);
            _there.Remove(s);
        }
        foreach (int s in wanted)
            if (_there.Add(s)) Show(s);
    }

    private void Show(int s)
    {
        if (_laidNes)
        {
            var (px, py, image) = PictureOf(s);
            Game.World.Tiles.SetPicture(_world, px, py, image);
            return;
        }
        // only the squares that none of the game's tiles shows
        var frames = _frames[s] ??= new ModImage(16, 16 * 176, Cut(_look.Draw(s)), 16, 16);
        int sx = s % 16 * 16, sy = s / 16 * 11;
        for (int i = 0; i < 176; i++)
            if (_look.TileOf(sx + i % 16, sy + i / 16) < 0 || _look.IsChanged(sx + i % 16, sy + i / 16))
                Game.World.Tiles.SetPicture(_world, (sx + i % 16) * 16, (Top + sy + i / 16) * 16, frames, i);
        if (s < 16) Game.World.Tiles.SetPicture(_world, sx * 16, 0, _above);
        if (s >= 112) Game.World.Tiles.SetPicture(_world, sx * 16, TopPx + RomReader.Down * RomReader.ScreenH, _below);
    }

    private void Unshow(int s)
    {
        Game.World.Tiles.ClearPicture(_world, s % 16 * RomReader.ScreenW, s < 16 ? 0 : TopPx + s / 16 * RomReader.ScreenH, RomReader.ScreenW,
            RomReader.ScreenH + (s < 16 ? TopPx : 0) + (s >= 112 ? 80 : 0));
    }

    // A screen's picture cut in its squares, one under the other.
    private static uint[] Cut(uint[] px)
    {
        var cut = new uint[px.Length];
        for (int i = 0; i < 176; i++)
            for (int row = 0; row < 16; row++)
                Array.Copy(px, (i / 16 * 16 + row) * RomReader.ScreenW + i % 16 * 16, cut, (i * 16 + row) * 16, 16);
        return cut;
    }

    private Look _look;
    private bool _laidNes;
    private readonly ModImage[] _frames = new ModImage[128];
    private readonly ModImage _above = Black(256, TopPx), _below = Black(256, 80);
    private static ModImage Black(int w, int h) => new(w, h, Enumerable.Repeat(0xFF000000u, w * h).ToArray());

    // A screen's picture and its place in the world, with the dark above the first row and under the last.
    private (int X, int Y, ModImage Image) PictureOf(int s)
    {
        int above = s < 16 ? TopPx : 0, below = s >= 112 ? 80 : 0;
        if (_pictures[s] == null)
        {
            var px = new uint[RomReader.ScreenW * (above + RomReader.ScreenH + below)];
            Array.Fill(px, 0xFF000000u);
            _rom.Draw(_rom.Screen(s), s).CopyTo(px, above * RomReader.ScreenW);
            _pictures[s] = new ModImage(RomReader.ScreenW, above + RomReader.ScreenH + below, px);
        }
        return (s % 16 * RomReader.ScreenW, TopPx + s / 16 * RomReader.ScreenH - above, _pictures[s]);
    }

    private Feats _feats;
    // This quest is played, not the other game's own adventure in another file: known from its place, or from what the file keeps.
    private bool IsOurs() => _rom != null && _ctx.FileData.File != 0 && (_ctx.FileData.IsNewFile || Game.World.ModWorld == _world || UnderOurs || _ctx.FileData.Has("LandSeen") || _ctx.FileData.Has("InScreen"));

    private bool _last;
    private Classic _classic;
    private void Light()
    {
        if (_rom != null && Game.World.IsIndoors && Interiors.IsOurs(Game.World.Room)) Lamp.Inside(DungeonHere?.IsUnlit == true, _arriving || !Game.World.IsPlaying && DungeonHere == null);
        else Lamp.Outside();
    }

    // The sound effects of the game chosen, in this quest only; the sea, and a boss close by.
    private bool _heard;
    private void Hear()
    {
        int module = (int)Game.World.Module;
        bool ours = Game.World.ModWorld == _world || UnderOurs;
        if (module < 5) _heard = false; else if (ours || Game.World.IsPlaying) _heard = ours;       // (on the way in or out it is as it was)
        bool plays = _heard && module is 7 or 9 or 14 && ours;
        int roar = plays && UnderOurs ? DungeonHere?.Roar ?? 0 : 0;
        _sounds?.Update(_heard, plays && !Game.World.IsIndoors && _rom.HearsSea(ScreenAt(Game.Link.X + 8, Game.Link.Y + 12)), roar);
    }

    // Link's feet on a way in: into the cave; at the cave's bottom edge: back out, under the way he took.
    private void AfterFrame()
    {
        Narrow();
        KeepSongs();
        KeepDrops();
        _music.Update();
        Hear();
        _opening?.Update(_held);
        if (_rom != null)
        {
            KeepQuest();
            CountLives();
            GatherKeys();
            Rules();
            Strength.Update();
            if (Game.World.ModWorld == _world && !Game.World.IsIndoors) { Enemies.Settle(); Shots.Update(); }
            // the engine saves only once the other game's own story has begun (its Link has his sword)
            if ((int)Game.World.Module is 7 or 9 && Game.Story.Progress == StoryProgress.Start) Game.Story.Progress = StoryProgress.UncleGaveSword;
            Quiet();
            if (DungeonHere is { } reloaded && (int)Game.World.Module is 5 or 6 or 0x11) reloaded.CoverAgain();
            foreach (var d in _dungeons.Values) d.Cover();
            if ((_back is { } hidden && hidden[0] != 'L' || _fellIn != null && (int)Game.World.Module != 0x12) && !Game.World.IsIndoors && (int)Game.World.Module >= 5) Dungeon.Hide();
            if (DungeonHere is { View: { } at } loading && Game.World.Module == (GameModule)7 && Game.Memory.submodule_index == 0x0F) PlaceView(loading, at.Left, at.Top);
            if (!Game.World.IsIndoors || Game.World.Module is not (GameModule)7 and not (GameModule)14 || Game.Memory.submodule_index == 0x0F) _arriving = true;
            // before anything of its story has happened, the other game leaves Link where he was (its bed) as he enters a
            // room: this mark of it (its uncle gone from the house) does no more than put him at the door
            if (Game.World.IsPlaying && (Game.Story.Flags & StoryFlags.UncleLeftHouse) == 0) Game.Story.Flags |= StoryFlags.UncleLeftHouse;
            if (Game.World.ModWorld == _world && !Game.World.IsIndoors) ShowAround();
            MapInside();
            _feats.Update(Nes);
        }
        // a life lost in a dungeon: on from its door, as in the first game (unless he left the game there)
        if (_rom != null && Game.World.IsIndoors && (int)Game.World.Module == 0x12) _fellIn = DungeonHere ?? _fellIn;
        if ((int)Game.World.Module < 5) _fellIn = null;
        if (_fellIn is { } again && Game.World.IsPlaying && !Game.World.IsIndoors && Game.World.ModWorld == _world)
        {
            _fellIn = null;
            DungeonSprites.NoSword = false;
            _bound = again.Level;
            again.Enter();
            return;
        }
        if (_back != null && Game.World.IsPlaying && !Game.World.IsIndoors && Game.World.ModWorld == _world && GoBack()) return;
        if (!_last)
        {
            // the light is given after every other mod has given its own, each frame (Living World puts out all light under a roof)
            _last = true;
            Game.Events.Frame.Ended.Subscribe(_ => Light());
        }
        if (_rom != null && Game.World.IsIndoors && Game.World.IsPlaying && Interiors.IsOurs(Game.World.Room))
        {
            Inside();
            return;
        }
        if (_rom == null || !Game.World.IsPlaying || Game.World.IsIndoors || Game.World.ModWorld != _world) 
        {
            _wait = 30;
            _shown = -1;
            if (_shaped && !Game.World.IsPlaying && Game.Ui.Title.IsShown) { Game.Graphics.View.Release(); _shaped = false; _narrowing = 0; }
            return;
        }
        Switches();
        if (Nes != _laidNes)
        {
            Relook();
            return;
        }
        Camera();
        // the first game has no magic: the lamp burns as its candle, as often as wanted
        if (Game.Link.Magic < 128) Game.Link.Magic = 128;
        {
            _caves.Leave();
            StandClear();
            _crossing.Update(_held, Nes);
            if (_crossing.Sails) return;
            Whirl();
            Note("LandSeen", ScreenAt(Game.Link.X + 8, Game.Link.Y + 12));
            _secrets.Update(_held);
            KeepSpot();
            if (Offers()) return;
            int on = ScreenAt(Game.Link.X + 8, Game.Link.Y + 12);
            _hints.Update(on, () => _secrets.StillHidden().Where(h => h.S == on).Select(h => h.What));
            bool settled = !ByScreen || Math.Abs(Game.Camera.X - _left) < 12 && Math.Abs(Game.Camera.Y - _top) < 12;
            Enemies.Update(FoesNow, on, settled);
            Hazards.Update(_rom, on, Top, settled);
        }
        if (_wait > 0) { _wait--; return; }
        int x = Game.Link.X + 8, y = Game.Link.Y + 12;
        bool onWayIn = _waysIn.TryGetValue((x / 16, (y - 6) / 16), out int screen), stairs = false;
        // a doorway takes him as he comes up to it; stairs in the ground once he stands on them
        if (_waysIn.TryGetValue((x / 16, (y + 4) / 16), out int below) && _rom.SquareAt(below, x / 16 % 16, ((y + 4) / 16 - Top) % 11) == Secrets.Stairs)
            (onWayIn, stairs, screen) = (true, true, below);
        else if (onWayIn && _rom.SquareAt(screen, x / 16 % 16, ((y - 6) / 16 - Top) % 11) == Secrets.Stairs) onWayIn = false;
        if (!onWayIn) { _justOut = false; return; }
        if (_justOut) return;                       // he steps off it before it takes him again
        // into a doorway he walks: past it, below, his head alone is in front of it
        if (!stairs && (_held & Buttons.Up) == 0 && !_waysIn.ContainsKey((x / 16, (y + 4) / 16))) return;
        _wait = 60;
        _sounds.Steps();
        _ctx.FileData.Set("OutX", x / 16);
        _ctx.FileData.Set("OutY", stairs ? (y + 4) / 16 : (y - 6) / 16 + 1);   // under a doorway; on the stairs themselves
        _ctx.FileData.Set("InScreen", screen);
        Note("LandIn", screen);
        _crossing.Leave();
        _whirl = 0;
        int inside = _rom.InsideOf(screen);
        _ctx.Log($"Screen {screen:X2} leads to {(inside < 16 ? $"dungeon {inside}" : $"cave {inside - 16}")}");
        if (_dungeons.TryGetValue(inside, out var found)) { _bound = inside; found.Nes = Nes; found.Enter(); }
        else { _caves.Nes = Nes; Game.World.EnterEntrance(_caveDoor); }
    }

    private Dungeon DungeonHere => Game.World.IsIndoors && Game.World.Room is { } room ? _dungeons.Values.FirstOrDefault(d => d.Has(room)) : null;

    // L and R together: the other scrolling as they are let go, the other look once held for a second.
    private void Switches()
    {
        bool both = (_held & (Buttons.L | Buttons.R)) == (Buttons.L | Buttons.R);
        if (both && ++_both == 60) _ctx.Settings.Set("Nes", !Nes);
        if (both) return;
        if (_both is > 0 and < 60) _ctx.Settings.Set("ByScreen", !ByScreen);
        _both = 0;
    }

    // The first game has no magic: its jars are a heart or a rupee here.
    private void Drops()
    {
        _prizes = b =>
        {
            byte given = _prizesBefore?.Invoke(b) ?? b;
            if (Game.World.ModWorld != _world && !Interiors.IsOurs(Game.World.Room)) return given;
            return given switch { 0xDF => 0xD9, 0xE0 => 0xD8, 0xE1 or 0xE2 when ArrowsCost => 0xD9, _ => given };
        };
        KeepDrops();
    }
    // (one mod's answer counts, the last that asked for it: this one asks the one before, as with the songs)
    private Func<byte, byte> _prizes, _prizesBefore;
    private void KeepDrops()
    {
        if (_prizes != null && Game.Items.Functions.Prizes != _prizes) (_prizesBefore, Game.Items.Functions.Prizes) = (Game.Items.Functions.Prizes, _prizes);
    }

    // No rain or snow under a roof. The light is left alone: a mod that darkens the dungeons (Living World) has its way.
    private int _dim;
    private void UnderRoof()
    {
        if (Game.Graphics.Sky.Fall != Precipitation.None) Game.Graphics.Sky.SetFall(Precipitation.None, 0);
        // (not a mod's light: the game itself stays half dark after a hand has thrown Link out)
        _dim = (Game.Memory.INIDISP_copy & 15) is > 0 and < 15 ? _dim + 1 : 0;
        if (_dim > 20) Game.Memory.INIDISP_copy = 15;
    }

    // A frame under a roof.
    private void Inside()
    {
        UnderRoof();
        if (_begin && Game.Link.State == LinkState.Ground) { DungeonHere?.Leave(); BeginSecond(); return; }
        bool arrived = _arriving;
        if (_arriving && Game.World.Room is { } here) Interiors.Arrived(here);
        _arriving = false;
        // (the view may still be led from where he was: it is let go at once)
        if (arrived && Game.Camera.IsLed) Game.Camera.Follow(1 << 20);
        if (Game.Link.Magic < 128) Game.Link.Magic = 128;
        if (DungeonHere is { } dungeon)
        {
            Switches();
            dungeon.Nes = Nes;
            dungeon.Update(Game.World.Room.Value, _held, arrived);
            if (arrived) _shown = -1;
            if (dungeon.Here is >= 0 and var room) _hints.Update(dungeon.Level << 8 | room, () => dungeon.WallsToBomb(room).Select(_ => Hidden.Bomb));
            if (dungeon.View is { } v) HoldView(0x1000 + v.Room, v.Left, v.Top, dungeon.IsCovered ? 255 : 8, dungeon.IsCovered, dungeon.HoldsView);
            return;
        }
        _shown = -1;
        int screen = _ctx.FileData.Get("InScreen", _rom.StartScreen);
        Switches();
        _caves.Nes = Nes;
        _caves.Update(screen);
        if (_wait > 0) { _wait--; return; }
        if (_caves.Road >= 0)
        {
            // a road under the land: out of the stairs of the screen it leads to
            int to = _caves.Road;
            var (tx, ty) = _rom.StairsOf(to);
            _secrets.OpenStairs(to);
            _ctx.Log($"A road leads to screen {to:X2}");
            Out(to % 16 * 16 + tx, Top + to / 16 * 11 + ty);
        }
        else if (Interiors.LinkY >= Interiors.Top + RomReader.ScreenH - 16 - 24 + 8)      // his feet in the doorway at the bottom
            Out(_ctx.FileData.Get("OutX", StartTileX), _ctx.FileData.Get("OutY", StartTileY));
    }

    // Back on the land, facing down all along (else he turns around and walks up while the screen closes, as into a door).
    private void Out(int x, int y, bool steps = true)
    {
        if (steps) _sounds.Steps();
        _wait = 60;
        _justOut = _landed = true;
        _spot = (x, y);
        Game.World.ModWorlds.Warp(_world, _world.AddExit(Land, x, y), Facing.Down);
    }

    // The other game's rain is heard as well as seen: its sound is written in its list of the areas' songs.
    private void Quiet()
    {
        if (!_quiet)
        {
            _quiet = true;
            try
            {
                for (int set = 0; set < Game.Story.World.MusicSetCount; set++)
                    Game.Story.World.SetMusic(set, AreaId.LinksHouse, (MusicTrack)((int)Game.Story.World.Music(set, AreaId.LinksHouse) & 0x0F));
            }
            catch (Exception e) { _ctx.LogWarning("The rain's sound could not be taken out of the list: " + e.Message); }
        }
        if (Game.World.ModWorld == _world && Game.Sound.Ambient == AmbientSound.HeavyRain) Game.Sound.PlayAmbient(AmbientSound.Stop);
    }

    private int _shown = -1, _aimX, _aimY, _left, _top, _tries;
    private readonly ModImage _bar = Black(256, TopPx);

    // Screen by screen: the view on the whole screen Link is on, under the status bar. Smooth: the game's own camera.
    private void Camera()
    {
        int x = Game.Link.X + 8, y = Game.Link.Y + 12;
        int sx = Math.Clamp(x / RomReader.ScreenW, 0, RomReader.Across - 1), sy = Math.Clamp((y - TopPx) / RomReader.ScreenH, 0, RomReader.Down - 1);
        HoldView(sy * 16 + sx, sx * RomReader.ScreenW, sy * RomReader.ScreenH, 4);
    }

    // From a wide picture to the first game's: the engine measures the sides it shows only for a wide or a tall picture, so
    // straight to a plain one it goes on with the wide one's and no picture can be drawn any more. A few frames of a tall one
    // between them, until one was drawn.
    private int _narrowing;
    private void Narrow()
    {
        if (_narrowing == 0 || ++_narrowing < 5 || !Game.Graphics.View.Current.Taller) return;
        _narrowing = 0;
        Game.Graphics.View.Impose(new ViewShape(0, false, false));
    }

    // As he comes into a dungeon, the game's camera is put there, and what makes it scroll with it.
    private void PlaceView(Dungeon dungeon, int left, int top)
    {
        var (x0, y0, w, h) = dungeon.Floor;
        if (!ByScreen) (left, top) = (Math.Clamp(Game.Link.X + 8 - 128, x0, x0 + w - 256), Math.Clamp(Game.Link.Y + 12 - 112, y0, y0 + h - 224));
        var ram = Game.Memory;
        ram.BG1HOFS_copy2 = ram.BG2HOFS_copy2 = (ushort)left;
        ram.BG1VOFS_copy2 = ram.BG2VOFS_copy2 = (ushort)top;
        if (!Game.World.IsPlaying) return;
        ram.camera_x_coord_scroll_low = (ushort)(left - x0 + 127);
        ram.camera_x_coord_scroll_hi = (ushort)(left - x0 + 129);
        ram.camera_y_coord_scroll_low = (ushort)(top - y0 + 111);
        ram.camera_y_coord_scroll_hi = (ushort)(top - y0 + 113);
    }

    // The view on a screen (its corner in the world), or on Link. "atOnce": he just came in.
    private void HoldView(int screen, int left, int top, int speed, bool atOnce = false, bool hold = false)
    {
        if (ByScreen != _shaped)
        {
            _shaped = ByScreen;
            _narrowing = ByScreen ? 1 : 0;
            if (ByScreen) Game.Graphics.View.Impose(new ViewShape(0, true, false)); else Game.Graphics.View.Release();
        }
        if (atOnce && DungeonHere is { } dungeon)
        {
            PlaceView(dungeon, left, top);
            if (Game.Camera.IsLed) Game.Camera.Follow(1 << 20);
            _shown = -1;
            if (ByScreen) Game.Graphics.DrawScreenInFront(_bar, 0, 0);
            return;
        }
        if (!ByScreen && !hold)
        {
            if (Game.Camera.IsLed) Game.Camera.Follow(8);
            _shown = -1;
            return;
        }
        if (ByScreen) Game.Graphics.DrawScreenInFront(_bar, 0, 0);
        if (_shown != screen || !Game.Camera.IsLed)
        {
            // from a screen to the next: aimed as much off as the last one was, so the way that does not change stays still
            if (_shown >= 0 && Game.Camera.IsLed) (_aimX, _aimY) = (_aimX + left - _left, _aimY + top - _top);
            else (_aimX, _aimY) = (left + 128, top + 124);
            (_shown, _left, _top, _tries) = (screen, left, top, 6);
        }
        else if (Game.Camera.Arrived && _tries > 0 && (Game.Camera.X != left || Game.Camera.Y != top))
        {
            _tries--;                                                   // the game's camera has some slack: made up for
            _aimX += left - Game.Camera.X;
            _aimY += top - Game.Camera.Y;
        }
        Game.Camera.PanTo(_aimX, _aimY, speed);
    }

    private int StartTileX => _rom.StartScreen % 16 * 16 + _rom.StartX;
    private int StartTileY => Top + _rom.StartScreen / 16 * 11 + _rom.StartY;
}
