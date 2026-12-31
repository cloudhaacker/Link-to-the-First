using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// One of the dungeons, from the player's file: its rooms, doors, keys, blocks, cellars, treasures and enemies, played by the
/// first game's rules. All its rooms lie side by side in one big room of this game, so Link walks from one to the next with no
/// stop; the view follows him or holds each room, as outside. Its cellars are small rooms of their own.
/// What was opened and taken is kept in the game file; who was beaten, until Link leaves.
/// </summary>
public sealed class Dungeon
{
    private const int Top = Interiors.Top, BlockTile = 0xB0, FloorTile = 0x74, StairsTile = 0x70;
    private const int W = RomReader.TilesW, H = RomReader.TilesH;
    private static readonly Facing[] Sides = { Facing.Up, Facing.Down, Facing.Left, Facing.Right };

    private readonly ModContext _ctx;
    private readonly RomReader _rom;
    private readonly DungeonSprites _sprites;
    private readonly ModDungeon _dungeon;
    private readonly Dictionary<int, EntranceId> _entrances = new();
    private readonly Dictionary<int, int> _beaten = new();       // room -> how many of its enemies are gone, this visit
    private readonly HashSet<int> _cellars;
    private readonly List<int> _cellarList;
    private readonly Action _leave;
    private readonly int _firstCol, _firstRow, _cols, _rows, _partsAcross;

    public int Level { get; }
    /// <summary>The number the player knows it by.</summary>
    public int Sign { get; }
    /// <summary>1 or 2: whose dungeon it is.</summary>
    public int Quest { get; }
    private readonly int _bank;
    public int First { get; }
    public IReadOnlyCollection<int> Rooms { get; }               // (without the cellars)

    private int _at = -1, _frame, _shown, _held, _blockLeft, _blockX, _blockY, _won, _passing, _cover, _livePart = -1;
    private Facing _heldWay, _blockWay;
    private DungeonRoom _room;
    private byte[] _map, _words;
    private bool _shutters, _clear, _blockDone, _hadEnemies, _inside, _strict, _arrived;
    private Facing? _from;
    private ModImage _blockImage, _person;
    private readonly HashSet<int> _shownRooms = new();

    private sealed class Foe { public Sprite Sprite; public int Kind, X, Y; public bool Counts, Listed, Ready; }
    private readonly List<Foe> _alive = new();

    public Dungeon(ModContext ctx, RomReader rom, int level, DungeonSprites sprites, ModDungeon dungeon, Action leave)
    {
        Quest = rom.Quest;
        _bank = Interiors.Bank + (Quest - 1) * 10 + level;
        (_ctx, _rom, Level, Sign, _sprites, _leave) = (ctx, rom, level, rom.SignOf(level), sprites, leave);
        First = rom.FirstRoomOf(level);
        _cellars = rom.CellarsOf(level).ToHashSet();
        var all = RoomsFrom(First).ToArray();
        _cellarList = all.Where(_cellars.Contains).ToList();
        _cellars = _cellarList.ToHashSet();
        Rooms = all.Where(r => !_cellars.Contains(r)).ToHashSet();
        (_firstCol, _firstRow) = (Rooms.Min(r => r % 16), Rooms.Min(r => r / 16));
        (_cols, _rows) = (Rooms.Max(r => r % 16) - _firstCol + 1, Rooms.Max(r => r / 16) - _firstRow + 1);

        _dungeon = dungeon;

        // the floor: parts of 512 x 512 joined, each stretch of wall where the file has one
        _partsAcross = (_cols * W + 63) / 64;
        int down = (Top / 8 + _rows * H + 63) / 64;
        for (int p = 0; p < _partsAcross * down; p++)
            Interiors.MakePart(Part(p), (x, y) => DefaultWall(p % _partsAcross * 64 + x, p / _partsAcross * 64 + y));
        Game.World.Rooms.SetBigRoom(Head, _partsAcross, down);
        Game.World.Tiles.SetPictureInRoom(Head, 0, 0, Black(_partsAcross * 512, down * 512));

        _doors.Add(AddDoor());
        foreach (int id in all)
        {
            var room = _cellars.Contains(id) ? CellarRoom(id) : Part(PartUnder(id, 120, 120));
            if (_cellars.Contains(id)) Interiors.Make(room, (_, _) => true);
            _entrances[id] = Game.World.Entrances.Add(room, 7, 11, _dungeon.DungeonId, MusicTrack.LightWorldDungeon);
        }
        _doors.Add(AddDoor());
        _ladder = new Ladder((x, y) => x is >= 2 and < 14 && y is >= 2 and < 9 && _map[y * 2 * W + x * 2] == Water, Repaint);
    }

    private const int Water = 0xF4;
    private readonly Ladder _ladder;
    /// <summary>What only this mod has, given as it is found.</summary>
    public ModItemType Recorder, Rod;
    /// <summary>The first game's song for a piece of the Triforce (null: none).</summary>
    public Action<string> PlayOver { get; set; }
    public string Fanfare;

    private static ModImage Black(int w, int h) { var px = new uint[w * h]; Array.Fill(px, 0xFF000000u); return new ModImage(w, h, px); }

    /// <summary>He is taken out of it.</summary>
    public void Leave() { Clear(); Keep(); _at = -1; }

    // The way in from outside, where a hand from the ceiling or a lost life also take him back. The game remembers the last
    // way in by its low byte: one of the two made shares the rest with each room's.
    private readonly List<EntranceId> _doors = new();
    private EntranceId AddDoor()
    {
        var id = Game.World.Entrances.Add(Part(PartUnder(First, 120, Top + 144 - 24)), 7, 11, _dungeon.DungeonId, MusicTrack.LightWorldDungeon);
        var door = Game.World.Entrances[id];
        (door.PlayerX, door.PlayerY) = (OriginX(First) + 120, OriginY(First) + Top + 144 - 24);
        return id;
    }

    private void BackToDoor()
    {
        foreach (var door in _doors)
            if ((int)door >> 8 == (int)_entrances[_at] >> 8) Game.Memory.which_entrance = (byte)(int)door;
    }

    // ---- Where things are. A room's own pixels: 256 wide, its picture from line 48 (the status bar's height) on.

    private RoomId Head => Game.World.Rooms.NewId(_bank, 0, 0);
    private RoomId Part(int p) => Game.World.Rooms.NewId(_bank, p % _partsAcross, p / _partsAcross);
    private RoomId CellarRoom(int id) => Game.World.Rooms.NewId(_bank, _cellarList.IndexOf(id), 15);
    // The part of the floor his middle is in: a room can lie across two.
    private int PartUnder(int id, int x, int y) => ((id / 16 - _firstRow) * RomReader.ScreenH + y + 12) / 512 * _partsAcross + ((id % 16 - _firstCol) * RomReader.ScreenW + x + 8) / 512;
    private int OriginX(int id) => _cellars.Contains(id) ? Game.World.Rooms.WorldX(CellarRoom(id), 0) : Game.World.Rooms.WorldX(Head, 0) + (id % 16 - _firstCol) * RomReader.ScreenW;
    private int OriginY(int id) => _cellars.Contains(id) ? Game.World.Rooms.WorldY(CellarRoom(id), 0) : Game.World.Rooms.WorldY(Head, 0) + (id / 16 - _firstRow) * RomReader.ScreenH;
    private int WX(int x) => Place.X + x;
    private int WY(int y) => Place.Y + y;
    private int LinkX => Game.Link.X - Place.X;
    private int LinkY => Game.Link.Y - Place.Y;

    public bool Has(RoomId room) => (int)room >> 8 == (int)Head >> 8;
    public int RoomCount => _entrances.Count;

    /// <summary>The room Link is in, by the file's number, and what the view holds there; null in a cellar.</summary>
    public (int Room, int Left, int Top)? View => _at < 0 || InCellar ? null : (_at, Place.X, Place.Y);
    /// <summary>Someone speaks here: his words are kept in view, whichever way it scrolls.</summary>
    public bool HoldsView => _words != null;
    /// <summary>All of it, in the world: where the view may go.</summary>
    public (int X, int Y, int W, int H) Floor => (Game.World.Rooms.WorldX(Head, 0), Game.World.Rooms.WorldY(Head, 0), Math.Max(256, _cols * RomReader.ScreenW), Top + _rows * RomReader.ScreenH);
    /// <summary>He just came in: the view goes there at once, unseen.</summary>
    public bool IsCovered => _cover > 0;

    // Every room that can be walked to, and the cellars under them.
    private IEnumerable<int> RoomsFrom(int first)
    {
        var seen = new HashSet<int> { first };
        var next = new Queue<int>(seen);
        while (next.TryDequeue(out int id))
        {
            yield return id;
            if (_cellars.Contains(id))
            {
                var c = _rom.CellarOf(Level, id);
                foreach (int up in new[] { c.Left, c.Right }) if (seen.Add(up)) next.Enqueue(up);
                continue;
            }
            var room = _rom.RoomOf(Level, id);
            foreach (var side in Sides)
                if (room.DoorOn(side) != Door.Wall && !(id == First && side == Facing.Down) && Beyond(id, side) is var to and >= 0 && seen.Add(to)) next.Enqueue(to);
            foreach (int c in _cellars) if (_rom.CellarOf(Level, c) is var w && (w.Left == id || w.Right == id) && seen.Add(c)) next.Enqueue(c);
        }
    }

    private static int Beyond(int id, Facing side)
    {
        int to = id + side switch { Facing.Up => -16, Facing.Down => 16, Facing.Left => -1, _ => 1 };
        return to is < 0 or > 127 || side is Facing.Left or Facing.Right && to / 16 != id / 16 ? -1 : to;
    }

    private int CellarUnder(int id)
    {
        foreach (int c in _cellars) { var ways = _rom.CellarOf(Level, c); if (ways.Left == id || ways.Right == id) return c; }
        return -1;
    }

    private static Facing Opposite(Facing f) => f switch { Facing.Up => Facing.Down, Facing.Down => Facing.Up, Facing.Left => Facing.Right, _ => Facing.Left };

    // ---- What the game file keeps

    private string Key(string what, int id) => $"D{Level}{what}{id:X2}";
    private static readonly string[] s_keeps = { "Doors", "Item", "Seen", "Boss", "Money", "Fed" };
    /// <summary>All that a game file keeps of the dungeons.</summary>
    public static void Forget(ModFileData file)
    {
        for (int level = 1; level <= Last; level++)
            foreach (string what in s_keeps)
                for (int id = 0; id < 128; id++) file.Remove($"D{level}{what}{id:X2}");
    }
    private bool IsUnlocked(int id, Facing side) => (_ctx.FileData.Get(Key("Doors", id), 0) >> (int)side & 1) != 0;
    private void Unlock(int id, Facing side)
    {
        _ctx.FileData.Set(Key("Doors", id), _ctx.FileData.Get(Key("Doors", id), 0) | 1 << (int)side);
        int to = Beyond(id, side);
        if (to >= 0) _ctx.FileData.Set(Key("Doors", to), _ctx.FileData.Get(Key("Doors", to), 0) | 1 << (int)Opposite(side));
    }
    private bool IsTaken(int id) => _ctx.FileData.Get(Key("Item", id), false);
    public bool WasIn(int id) => _ctx.FileData.Get(Key("Seen", id), false);
    // One key opens a door of any dungeon, and the shops sell them too: the game file has one count for all.
    private int Keys
    {
        get => _ctx.FileData.Get("Keys", 0);
        set { _ctx.FileData.Set("Keys", Math.Clamp(value, 0, 99)); _dungeon.Keys = Keys; }
    }
    /// <summary>The keys in Link's hand, written down: the engine's own save, inside a mod's dungeon, forgets them.</summary>
    public void CountKeys() { if (_dungeon.Keys < 100) _dungeon.Keys = _dungeon.Keys; }
    /// <summary>Its piece of the Triforce is taken.</summary>
    public bool IsWon => Level == Last ? _ctx.FileData.Get("Power", false) : (_ctx.FileData.Get("Triforce", 0) >> Level - 1 & 1) != 0;
    /// <summary>The one under Spectacle Rock: Ganon's, and Zelda's.</summary>
    public const int Last = 9;
    private bool IsWhole => (_ctx.FileData.Get("Triforce", 0) & 0xFF) == 0xFF;
    /// <summary>Where Link is in his room, 0 to 1 each way.</summary>
    public (float X, float Y) LinkIn => InCellar ? (0.5f, 0.5f) : (Math.Clamp((LinkX + 8) / 256f, 0, 1), Math.Clamp((LinkY + 12 - Top) / 176f, 0, 1));
    public bool HasMap => _dungeon.HasMap;
    public bool HasCompass => _dungeon.HasCompass;
    public int Here => _at;
    /// <summary>The room he is in; in a cellar, the one above the stairs he is nearer to.</summary>
    public int Above => _at >= 0 && InCellar ? _rom.CellarOf(Level, _at) is var c && LinkX < 128 ? c.Left : c.Right : _at;
    /// <summary>The roar of the boss heard from there (0: none, or it is beaten).</summary>
    public int Roar => _at < 0 || _ctx.FileData.Get(Key("Boss", _rom.BossRoomOf(Level)), false) ? 0 : _rom.RoarIn(Level, _at);
    public int TriforceRoom => Level == Last ? _rom.BossRoomOf(Last) : Rooms.FirstOrDefault(r => _rom.RoomOf(Level, r).Item == 0x1B, -1);
    /// <summary>A room's walls that a bomb would open.</summary>
    public IEnumerable<Facing> WallsToBomb(int id) => _cellars.Contains(id) || !Rooms.Contains(id) ? Array.Empty<Facing>() : Sides.Where(s => _rom.RoomOf(Level, id).DoorOn(s) == Door.Bombable && !IsUnlocked(id, s));
    /// <summary>A way the map may show: seen open.</summary>
    public bool IsWay(int id, Facing side) => Rooms.Contains(id) && !(id == First && side == Facing.Down) && _rom.RoomOf(Level, id).DoorOn(side) switch
    {
        Door.Open or Door.Shutter => true, Door.Locked or Door.LockedToo or Door.Bombable => IsUnlocked(id, side), _ => false
    };

    private bool IsOpen(int id, Facing side) => _rom.RoomOf(Level, id).DoorOn(side) switch
    {
        Door.Open => true, Door.Locked or Door.LockedToo or Door.Bombable => IsUnlocked(id, side),
        Door.Shutter => id != _at || !_inside || _shutters, _ => false
    };
    private bool IsOpen(Facing side) => IsOpen(_at, side);

    // ---- Its walls and pictures

    // Between rooms every way is free but the ones that are walls on both sides: what is shut stops Link in his own room.
    private bool Leads(int id, Facing side)
    {
        if (id == First && side == Facing.Down) return true;
        int to = Beyond(id, side);
        return to >= 0 && Rooms.Contains(to) && (_rom.RoomOf(Level, id).DoorOn(side) != Door.Wall || _rom.RoomOf(Level, to).DoorOn(Opposite(side)) != Door.Wall);
    }

    private readonly Dictionary<int, byte[]> _maps = new();
    private byte[] MapOf(int id) => _maps.TryGetValue(id, out var m) ? m : _maps[id] = _rom.DungeonMap(_rom.RoomOf(Level, id), _ => true);

    private int RoomAtTile(int gx, int gy)
    {
        int col = gx / W, row = (gy - Top / 8) / H;
        if (gy < Top / 8 || col >= _cols || row >= _rows) return -1;
        int id = (_firstRow + row) * 16 + _firstCol + col;
        return Rooms.Contains(id) ? id : -1;
    }

    private bool DefaultWall(int gx, int gy) =>
        RoomAtTile(gx, gy) is var id && (id < 0 || Wall(MapOf(id), side => Leads(id, side), gx % W, (gy - Top / 8) % H));

    private static bool Wall(byte[] map, Func<Facing, bool> open, int x, int y)
    {
        // the ways through open doors, to the edge
        if (x is 15 or 16 && (y < 4 && open(Facing.Up) || y >= 18 && open(Facing.Down))) return false;
        if (y is 10 or 11 && (x < 4 && open(Facing.Left) || x >= 28 && open(Facing.Right))) return false;
        if (x < 4 || x >= 28 || y < 4 || y >= 18) return true;
        return RomReader.IsDungeonSolid(map[y * W + x]);
    }

    // A square with some floor in it is floor: Link is taller here than in the first game.
    private bool CellarWall(int x, int y)
    {
        for (int k = 0; k < 4; k++)
            if (_map[((y & ~1) + (k >> 1)) * W + (x & ~1) + (k & 1)] is 0x24 or 0x6F) return false;
        return true;
    }

    // What stands in his room besides its walls: the fires and who is between them; a block as it slides, where it was and where it goes.
    private bool Stops(int x, int y)
    {
        if (IsHungry) return y is 8 or 9;                          // (nobody gets past him)
        if (_words != null) return Torch.Stops(x, y, _words.Length > 0);
        if (_blockLeft == 0) return false;
        var (dx, dy) = Ways.Speed(_blockWay, 1);
        return x / 2 == _blockX && y / 2 == _blockY || x / 2 == _blockX + dx && y / 2 == _blockY + dy;
    }

    // The walls of the part of the floor the game has at hand, as they are now.
    private void Walls()
    {
        if (InCellar) { Interiors.SetWalls(CellarRoom(_at), CellarWall); return; }
        if (Game.World.Room is not { } here || !Game.World.IsIndoors || !Has(here)) return;
        int p = ((int)here >> 4 & 15) * _partsAcross + ((int)here & 15);
        _livePart = (int)here;
        var open = Sides.ToDictionary(s => s, s => IsOpen(_at, s));
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                int gx = p % _partsAcross * 64 + x, gy = p / _partsAcross * 64 + y;
                bool inIt = RoomAtTile(gx, gy) == _at, bridged = inIt && _ladder.At is { } on && gx % W / 2 == on.X && (gy - Top / 8) % H / 2 == on.Y;
                bool wall = !bridged && (_strict && _passing == 0 && inIt ? Wall(_map, s => open[s], gx % W, (gy - Top / 8) % H) || Stops(gx % W, (gy - Top / 8) % H) : DefaultWall(gx, gy));
                // what stands inside the room, water, blocks and statues, stops no weapon; its walls do
                bool low = wall && inIt && gx % W is >= 4 and < 28 && (gy - Top / 8) % H is >= 4 and < 18;
                byte kind = (byte)(!wall ? TileBehavior.Floor : low ? Shots.Low : TileBehavior.Solid);
                Game.Memory.Set_dung_bg2_attr_table(y * 64 + x, kind);
                Game.Memory.Set_dung_bg1_attr_table(y * 64 + x, kind);
            }
    }

    private static readonly (int X, int Y, int W, int H)[] s_frames =
        { (96, 0, 64, 16), (96, RomReader.ScreenH - 16, 64, 16), (0, 48, 16, 80), (RomReader.ScreenW - 16, 48, 16, 80) };

    // As he leaves, the game parts the floor into its rooms again while the screen closes: the picture of what is in view goes on
    // the part he is in too (until then all is on the first), or the bare room under it would show.
    private RoomId? _kept;
    private void Keep()
    {
        if (InCellar || Game.World.Room is not { } here || here == Head) return;
        _kept = here;
        int dx = ((int)here & 15) * 512, dy = ((int)here >> 4 & 15) * 512;
        int left = Math.Clamp(Place.X - Game.World.Rooms.WorldX(Head, 0) - 72, 0, 1 << 20) / 8 * 8, top = (_at / 16 - _firstRow) * RomReader.ScreenH;
        Game.World.Tiles.SetPictureInRoom(here, left - dx, top - dy, Black(256 + 144, Top + RomReader.ScreenH + 48));
        foreach (int id in new[] { _at - 17, _at - 16, _at - 15, _at - 1, _at + 1, _at }) if (_shownRooms.Contains(id)) Put(here, id, -dx, -dy);
    }

    private void Paint(int id) => Put(Head, id, 0, 0);

    /// <summary>A room as it is now (256 x 176). <paramref name="whole"/>: with the fires of who lives there.</summary>
    public uint[] PictureOf(int id, bool whole = false)
    {
        var room = _rom.RoomOf(Level, id);
        var map = id == _at && !InCellar ? _map : _rom.DungeonMap(room, s => IsOpen(id, s));
        var px = _nes ? _rom.DrawDungeon(Level, map, room.Rim, room.Middle) : Palace.Of(Level).Draw(map, room, s => id == First && s == Facing.Down || IsOpen(id, s));
        if (whole && IsHome(room)) Torch.Draw(px, _nes, _rom.Fire(), Palace.Of(Level).Lamp, 0);
        return px;
    }

    private void Put(RoomId on, int id, int dx, int dy)
    {
        if (id < 0 || !Rooms.Contains(id)) return;
        var room = _rom.RoomOf(Level, id);
        int left = (id % 16 - _firstCol) * RomReader.ScreenW + dx, top = Top + (id / 16 - _firstRow) * RomReader.ScreenH + dy;
        var px = PictureOf(id);
        if (id == _at && _ladder.At is { } over)
        {
            var ladder = _sprites.Item(0x0D, _nes);
            for (int i = 0; i < 256; i++) if (ladder.GetPixel(i % 16, i / 16) is var c && c >> 24 != 0) px[(over.Y * 16 + i / 16) * RomReader.ScreenW + over.X * 16 + i % 16] = c;
        }
        if (room.IsDark && !(id == _at && _lit) && DarkRooms && Lamp.Chosen == Lamp.Way.Flat) for (int i = 0; i < px.Length; i++) px[i] = Dim(px[i]);
        if (IsHome(room))
        {
            if (id == _at) _bare = (uint[])px.Clone();
            Torch.Draw(px, _nes, _rom.Fire(), Palace.Of(Level).Lamp, 0);
        }
        Game.World.Tiles.SetPictureInRoom(on, left, top, new ModImage(RomReader.ScreenW, RomReader.ScreenH, px));
        // the frames of the doors and the wall behind them, to the room's edge: above Link, who goes through under them
        foreach (var (x, y, w, h) in s_frames)
        {
            var part = new uint[w * h];
            for (int row = 0; row < h; row++) Array.Copy(px, (y + row) * RomReader.ScreenW + x, part, row * w, w);
            Game.World.Tiles.SetPictureInRoom(on, left + x, top + y, new ModImage(w, h, part), 0, TileLayer.GroundHigh);
        }
        _shownRooms.Add(id);
    }

    // Someone lives there, between two fires.
    private static bool IsHome(DungeonRoom room) => room.Enemies is >= 0x4B and < 0x53;
    private uint[] _bare;

    // The statues stand: Link goes behind their heads, not over them.
    private readonly Dictionary<(bool, bool), ModImage> _statues = new();
    private void Statues()
    {
        if (_nes || InCellar) return;
        bool dim = IsUnlit && Lamp.Chosen == Lamp.Way.Flat;
        for (int row = 2; row < 9; row++)
            for (int col = 2; col < 14; col++)
            {
                int what = _map[row * 2 * W + col * 2];
                if (what is not (0x94 or 0xB4)) continue;
                if (!_statues.TryGetValue((what == 0xB4, dim), out var image))
                    image = _statues[(what == 0xB4, dim)] = new ModImage(16, 24, Palace.Of(Level).Statue(what == 0xB4).Select(c => dim && c >> 24 != 0 ? Dim(c) : c).ToArray());
                Game.Graphics.DrawWorldStanding(image, 0, WX(col * 16), WY(Top + row * 16 - 8));
            }
    }

    // Some rooms are dark until Link's candle burns in them. (Dark by the engine's own light, Lamp; or by a darker picture.)
    private bool _lit;
    /// <summary>Told what is done here worth remembering.</summary>
    public Feats Feats { get; set; }
    public bool ByScreen { get; set; }
    /// <summary>Link was hurt in this room.</summary>
    public void Hurt() => _hurt = true;
    private bool _hurt;
    public static bool DarkRooms = true;
    /// <summary>Link is in a dark room, and nothing has lit it.</summary>
    public bool IsUnlit => _at >= 0 && !InCellar && _room is { IsDark: true } && !_lit && DarkRooms;
    private static uint Dim(uint c) => 0xFF000000 | (c >> 16 & 255) * 40 / 100 << 16 | (c >> 8 & 255) * 28 / 100 << 8 | (c & 255) * 26 / 100;
    private void Light()
    {
        if (_lit || !_room.IsDark || InCellar || !Game.Actors.Ancillas.Any(a => a.Id is AncillaId.LampFlame or AncillaId.FireRodShot)) return;
        _lit = true;
        _ctx.FileData.Set("Lit", true);
        Repaint();
    }

    /// <summary>The cartridge's own look, or the other one: what was drawn is drawn again.</summary>
    public bool Nes
    {
        get => _nes;
        set
        {
            if (value == _nes) return;
            _nes = value;
            foreach (int id in _shownRooms.ToArray()) Paint(id);
            if (_at >= 0) Repaint();
            if (_words != null) People();
        }
    }
    private bool _nes = true;

    // The rooms behind open doors come out of the dark.
    private void ShowNear()
    {
        foreach (var side in Sides)
            if (IsOpen(side) && !(_at == First && side == Facing.Down) && Beyond(_at, side) is var to && to >= 0 && !_shownRooms.Contains(to)) Paint(to);
    }

    // Its doors are others: drawn again, what was moved in it kept.
    private void Refresh()
    {
        var floor = _map;
        _map = _rom.DungeonMap(_room, IsOpen);
        for (int y = 4; y < 18; y++) Array.Copy(floor, y * W + 4, _map, y * W + 4, 24);
        Repaint();
    }

    private void Repaint()
    {
        Place.Map = _map;
        if (InCellar) Interiors.Show(CellarRoom(_at), _nes ? _rom.DrawDungeon(Level, _map, 0, 0) : Palace.Of(Level).DrawCellar(_map));
        else { Paint(_at); ShowNear(); }
        Walls();
    }

    // ---- Coming and going

    /// <summary>Into the dungeon by its door.</summary>
    public void Enter()
    {
        Afresh();
        GoTo(First, 120, Top + 144 - 24);
    }

    private void Afresh()
    {
        _beaten.Clear();
        if (_kept is { } part) Game.World.Tiles.ClearPictureInRoom(part, -4096, -4096, 8192 + 512, 8192 + 512);
        _kept = null;
        _from = Facing.Down;
    }

    // ---- Going on from where he saved

    /// <summary>The last place he stood in a room (its number, his place in it, the side he came in by), as the game file keeps it;
    /// empty: the door.</summary>
    public string Spot { get; private set; } = "";
    private void KeepSpot(int x, int y)
    {
        if (_blockLeft > 0 || _passing > 0 || _ladder.At != null || Game.Link.State != LinkState.Ground || !InCellar && !Fits(_map, x, y - Top)) return;
        // in a cellar: the ladder he is nearer to
        if (InCellar) (x, y) = (x < 128 || _rom.CellarOf(Level, _at).IsTreasure ? 48 : 192, Top + 16);
        Spot = $"{_at:X2} {x} {y - Top} {(_from is { } side ? (int)side : -1)}";
    }

    // His feet and body on nothing that stops him, nor on stairs.
    private static bool Fits(byte[] map, int x, int y)
    {
        if (x is < 30 or > 210 || y is < 22 or > 122) return false;
        foreach (int fx in new[] { x + 1, x + 8, x + 14 })
            foreach (int fy in new[] { y + 9, y + 16, y + 22 })
            {
                byte tile = map[fy / 8 * W + fx / 8];
                if (tile is >= StairsTile and < StairsTile + 4 || RomReader.IsDungeonSolid(tile)) return false;
            }
        return true;
    }

    /// <summary>On from the place kept (<see cref="Spot"/>), or one nearby where he can stand; else from the door. The enemies are back.</summary>
    public void Resume(string[] spot)
    {
        if (spot.Length < 4 || !int.TryParse(spot[0], System.Globalization.NumberStyles.HexNumber, null, out int room) || !_entrances.ContainsKey(room)
            || !int.TryParse(spot[1], out int x) || !int.TryParse(spot[2], out int y) || !int.TryParse(spot[3], out int side)) { Enter(); return; }
        Afresh();
        _from = side is >= 0 and < 4 ? (Facing)side : null;
        if (!_cellars.Contains(room))
        {
            // (a block he pushed is back, a wall he went through is one again)
            var map = _rom.DungeonMap(_rom.RoomOf(Level, room), s => IsOpen(room, s));
            var places = new List<(int X, int Y)> { (x, y) };
            foreach (var s in _from is { } f ? Sides.OrderBy(s => s == f ? 0 : 1).ToArray() : Sides)
                if (IsWay(room, s) || room == First && s == Facing.Down) places.Add(s switch { Facing.Up => (120, 24), Facing.Down => (120, 118), Facing.Left => (32, 72), _ => (208, 72) });
            int fit = places.FindIndex(p => Fits(map, p.X, p.Y));
            if (fit < 0) { Enter(); return; }
            (x, y) = places[fit];
        }
        GoTo(room, x, Top + y);
        _spared = true;
    }
    private bool _spared;

    // Link's place there: his top left, in the room's pixels.
    private void GoTo(int id, int x, int y)
    {
        Clear();
        var entrance = Game.World.Entrances[_entrances[id]];
        if (!_cellars.Contains(id)) entrance.Room = Part(PartUnder(id, x, y));
        entrance.PlayerX = OriginX(id) + x;
        entrance.PlayerY = OriginY(id) + y;
        Prepare(id);
        _spared = false;
        Spot = id == First ? "" : $"{id:X2} {x} {y - Top} {(_from is { } side ? (int)side : -1)}";
        if (!InCellar) _cover = 10;
        Game.World.EnterEntrance(_entrances[id]);
    }

    // The room as it is before he comes in: its walls and picture.
    private void Prepare(int id)
    {
        _at = id;
        _frame = _shown = _held = _blockLeft = _won = _passing = 0;
        _ladder.Forget();
        _lit = false;
        _shutters = _clear = _blockDone = _hadEnemies = _inside = _strict = _arrived = _hurt = false;
        _alive.Clear();
        _coming.Clear();
        _handWait = 60;
        _thrown = 0;
        _handsLeft = 0;
        (_scene, _met, _fell) = (0, 0, null);
        _words = null;
        _room = _rom.RoomOf(Level, id);
        (Place.X, Place.Y) = (OriginX(id), OriginY(id));
        _map = InCellar ? _rom.CellarMap(_rom.CellarOf(Level, id).IsTreasure) : _rom.DungeonMap(_room, IsOpen);
        Repaint();
    }

    // Nobody follows him from a room to the next.
    private void Clear()
    {
        if (_alive.Any(f => f.Kind == Hands)) { Game.Memory.flag_is_link_immobilized = Game.Memory.link_disable_sprite_damage = 0; WallHand.TookLink = false; }
        foreach (var f in _alive) if (f.Sprite.Exists) f.Sprite.Remove();
        _alive.Clear();
        _coming.Clear();
        foreach (var s in Game.Actors.ModSprites.ToArray()) if (s.ModType is { } t && DungeonSprites.IsOurs(t)) s.Remove();
    }

    private void Cross(int to)
    {
        int old = _at;
        _from = to == old - 16 ? Facing.Down : to == old + 16 ? Facing.Up : to == old - 1 ? Facing.Right : Facing.Left;
        Clear();
        Prepare(to);
        Paint(old);
    }

    private bool InCellar => _cellars.Contains(_at);

    private void Down()
    {
        int cellar = CellarUnder(_at);
        if (cellar < 0) return;
        bool left = _rom.CellarOf(Level, cellar).Left == _at;
        _from = null;
        GoTo(cellar, left ? 48 : 192, Top + 16);
    }

    private void Climb()
    {
        var c = _rom.CellarOf(Level, _at);
        int to = LinkX < 128 ? c.Left : c.Right;
        _from = null;
        GoTo(to, c.X, Top + c.Y - 64 - 8 + 16);
    }

    // ---- A frame in it

    /// <summary>Each frame, before the game's picture: nothing of a room that is not ready.</summary>
    public void Cover()
    {
        if (_cover <= 0) return;
        if (Game.World.IsPlaying && !Game.World.IsIndoors && _at < 0) { _cover = 0; return; }
        Hide();
    }
    /// <summary>A frame of nothing but dark.</summary>
    public static void Hide() { for (int x = -256; x <= 256; x += 256) Game.Graphics.DrawScreenInFront(s_dark, x, 0); }
    /// <summary>The game loads it anew (a hand took him, a life lost).</summary>
    public void CoverAgain() { if (Game.World.Room is { } r && !_cellarList.Any(c => CellarRoom(c) == r)) _cover = 10; }
    private static readonly ModImage s_dark = Black(256, 224);

    /// <summary><paramref name="room"/>: the game's room Link is in; <paramref name="arrived"/>: he just came in it (maybe not by a way of ours:
    /// he began again there).</summary>
    public void Update(RoomId room, Buttons held, bool arrived)
    {
        int id = _cellarList.Find(c => CellarRoom(c) == room) is var cellar && cellar != 0 && CellarRoom(cellar) == room ? cellar : IdUnder(Game.Link.X + 8, Game.Link.Y + 12);
        if (arrived)
        {
            if (id < 0) return;
            if (id != _at || _frame > 0) { _from = Facing.Down; Clear(); Prepare(id); }
            _livePart = -1;
            if (!InCellar) _cover = 10;
        }
        else if (id != _at && Game.Memory.flag_is_link_immobilized == 0)     // (a hand lifts him past the wall: he is still in its room)
        {
            if (id >= 0 && !InCellar && !_cellars.Contains(id)) Cross(id);
        }
        if (_cover > 0) _cover--;
        if (_dungeon.Keys != Keys) _dungeon.Keys = Keys;
        if (_frame++ == 0) { BackToDoor(); if (!InCellar) _ctx.FileData.Set(Key("Seen", _at), true); }
        int x = LinkX, y = LinkY;
        bool strict = InCellar || x is >= 30 and <= 210 && y is >= Top + 22 and <= Top + 122;
        if (_passing > 0 && --_passing == 0 && strict) Walls();
        if (strict && !_arrived) { _arrived = _inside = _strict = true; Arrive(); Refresh(arrived); }
        else if (strict != _strict || (int)room != _livePart && !InCellar) { _strict = strict; Walls(); }
        if (strict && Game.Memory.flag_is_link_immobilized == 0) KeepSpot(x, y);
        if (_spared && strict) { _spared = false; Game.Memory.countdown_for_blink = 90; }      // (someone may stand right where he is)
        if (Taken()) return;
        DrawPerson();
        Come();
        CountEnemies();
        DrawItem();
        Money();
        Light();
        Statues();
        if (_won > 0) { Win(); return; }
        if (Tale()) return;
        MoveBlock();
        Blasts();
        if (Game.Memory.flag_is_link_immobilized != 0) return;       // (a hand has him)
        if (InCellar) { if (y < Top + 8) Climb(); return; }
        if (_at == First && y > Top + 144) { Clear(); Keep(); _at = -1; _leave(); return; }
        if (!strict) return;
        if (_ctx.FileData.Get("Ladder", false)) _ladder.Update(held, x, y - Top);
        if (TileAt(x + 8, y + 16) is >= StairsTile and < StairsTile + 4 && _frame > 30) { Down(); return; }
        Push(held, x, y);
    }

    // As he comes in, shutters fall behind him.
    private void Refresh(bool quiet)
    {
        if (InCellar) { Walls(); return; }
        bool shut = Sides.Any(s => _room.DoorOn(s) == Door.Shutter);
        if (shut && !_clear && _alive.All(f => !f.Counts) && !_coming.Any(c => c.Counts) && _handsLeft <= 0 && _room.OpensOnceClear) _shutters = true;   // (nobody left in there)
        if (Level == Last && _at == _rom.BossRoomOf(Last) && IsTaken(_at)) _shutters = true;
        if (shut && !_shutters && !quiet) Game.Sound.PlayEffect(SoundEffect.DoorShut);
        if (shut) Refresh(); else Walls();
    }

    private int IdUnder(int wx, int wy)
    {
        int col = wx - Game.World.Rooms.WorldX(Head, 0), row = wy - Game.World.Rooms.WorldY(Head, 0) - Top;
        if (col < 0 || row < 0) return -1;
        int id = (_firstRow + row / RomReader.ScreenH) * 16 + _firstCol + col / RomReader.ScreenW;
        return Rooms.Contains(id) ? id : -1;
    }

    private int TileAt(int x, int y) => y < Top || y >= Top + 176 || x is < 0 or > 255 ? 0xF5 : _map[(y - Top) / 8 * W + x / 8];

    private void Arrive()
    {
        _ctx.Log($"Level {Level}, room {_at:X2}");
        if (InCellar)
        {
            for (int i = 0; i < 4; i++) Spawn(0x1B, new[] { 0x20, 0x60, 0x90, 0xD0 }[i], Top + new[] { 128, 112, 112, 128 }[i], false, false);
            return;
        }
        if (_room.Enemies is >= 0x4B and < 0x53)
        {
            // (the first of the last dungeon's: gone, his doors open, for whoever has all of the Triforce)
            bool gone = IsGate && IsWhole || _room.Enemies == RomReader.LifeOrMoney && IsTaken(_at);
            _words = gone ? Array.Empty<byte>() : _rom.WordsOf(Level, _room.Enemies);
            if (gone) _shutters = true;
            People();
            return;
        }
        if (_room.Enemies == Hungry)
        {
            if (_ctx.FileData.Get(Key("Fed", _at), false)) return;
            _words = _rom.Grumble;
            People();
            return;
        }
        if (_room.Enemies == Rupees) return;
        if (_room.Enemies == Princess)
        {
            foreach (var (x, y) in new[] { (0x60, 0x75), (0x70, 0x5D), (0x80, 0x5D), (0x90, 0x75) }) Spawn(0x3F, x, Top + y - 8, false, false);
            Nearly?.Invoke();
            return;
        }
        if (_room.Enemies == Hands) { _handsLeft = _room.Count - _beaten.GetValueOrDefault(_at); _hadEnemies = _handsLeft > 0; return; }
        // (its master, once beaten, never comes back)
        bool boss = _at == _rom.BossRoomOf(Level);
        var kinds = boss && _ctx.FileData.Get(Key("Boss", _at), false) ? new List<int>() : _rom.EnemiesOf(_room).ToList();
        if (kinds.Contains(King)) { Nearly?.Invoke(); _scene = 1; _hadEnemies = true; return; }
        if (_at == _rom.BossRoomOf(Level) && Level == Last && _room.IsDark) { _lit = true; Repaint(); }
        if (kinds.Remove(0x4A))                                  // the four corners' traps
            foreach (var (x, y) in new[] { (32, 32), (208, 32), (32, 128), (208, 128) }) Spawn(0x49, x, Top + y - 8, false, false);
        if (_room.Enemies == 0x49 && kinds.Remove(0x49))         // six of them, two halfway along the walls
            foreach (var (x, y) in new[] { (32, 32), (32, 128), (208, 32), (208, 128), (64, 80), (176, 80) }) Spawn(0x49, x, Top + y - 8, false, false);
        var places = new Queue<(int X, int Y)>(_rom.PlacesFrom(_from ?? Facing.Down, _map));
        int skip = _beaten.GetValueOrDefault(_at);
        foreach (int kind in kinds)
        {
            bool bubble = kind is >= 0x2B and <= 0x2D;
            if (!bubble && skip > 0) { skip--; continue; }
            if (!places.TryDequeue(out var at)) break;
            if (kind == 0x3D) at = (11, 4);
            if (kind is 0x32 or 0x3C) at = (kind == 0x32 ? 9 : 7, 5);
            if (kind is 0x33 or 0x34 or 0x38 or 0x39) at = (8, 5);
            if (kind is >= 0x42 and <= 0x45) { Spawn(kind, 120, Top + 28, true, true); continue; }
            // (a master is there already; the others come out of smoke, which gives Link a moment to look round)
            Action<int, int, int, bool, bool> bring = kind is <= 0x30 and not 0x2F or 0x3A or 0x3B or 0x41 ? Call : Spawn;
            bring(kind, at.X * 16, Top + at.Y * 16 - 8, !bubble, !bubble);
            if (kind is 0x41 or 0x3A or 0x3B && places.TryDequeue(out var second)) bring(kind, second.X * 16, Top + second.Y * 16 - 8, true, false);   // (there are two)
        }
        _hadEnemies = _alive.Any(a => a.Counts) || _coming.Any(c => c.Counts);
    }

    // Those of this room still in their smoke.
    private readonly List<(int Kind, int X, int Y, bool Counts, bool Listed)> _coming = new();
    private int _smoke;

    private void Call(int kind, int x, int y, bool counts, bool listed)
    {
        _coming.Add((kind, x, y, counts, listed));
        _smoke = 0;
    }

    private void Come()
    {
        if (_coming.Count == 0) return;
        foreach (var c in _coming) Smoke.Draw(WX(c.X), WY(c.Y), _smoke);
        if (++_smoke < Smoke.Lasts) return;
        foreach (var c in _coming) Spawn(c.Kind, c.X, c.Y, c.Counts, c.Listed);
        _coming.Clear();
    }

    private void Spawn(int kind, int x, int y, bool counts, bool listed)
    {
        var sprite = _sprites.Spawn(kind, WX(x), WY(y));
        if (sprite != null) _alive.Add(new Foe { Sprite = sprite, Kind = kind, X = x, Y = y, Counts = counts, Listed = listed });
    }

    private void CountEnemies()
    {
        foreach (var f in _alive.ToArray())
        {
            var s = f.Sprite;
            if (s.Exists && (s.IsAlive || s.State == SpriteState.Initializing))
            {
                if (!f.Ready && s.IsActive) { f.Ready = true; _sprites.Ready(f.Kind, s); }
                (f.X, f.Y) = (s.X - Place.X, s.Y - Place.Y);
                if (f.Ready && s.StunTimer > 0 && Strength.IsFrail(f.Kind) && DungeonSprites.GameOwn(f.Kind) != null) { s.Kill(); continue; }
                if (InCellar || f.Kind == Hands || !f.Counts) continue;
                if (Quest == 2 && f.Kind == Stalfos && f.Ready) Throws(f);
                // they don't walk out by the doors
                int nx = Math.Clamp(f.X, 28, 212), ny = Math.Clamp(f.Y, Top + 18, Top + 130);
                if (nx != f.X) s.X += nx - f.X;
                if (ny != f.Y) s.Y += ny - f.Y;
                continue;
            }
            if (f.Kind == Hands) continue;
            if (f.Kind == King) (_fell, _hadEnemies) = ((Math.Clamp(f.X + 8, 32, 208), Math.Clamp(f.Y + 12, Top + 32, Top + 128)), true);
            bool leader = _room.Secret == 2 && _alive[0] == f;
            _alive.Remove(f);
            if (f.Listed) _beaten[_at] = _beaten.GetValueOrDefault(_at) + 1;
            bool two = Strength.FellInTwo(s);
            if (two && f.Kind == 0x13) foreach (int side in new[] { -6, 6 }) Spawn(0x15, f.X + side, f.Y, true, false);   // it falls in two
            if (two && f.Kind == 0x12) foreach (int side in new[] { -8, 8 }) Spawn(0x1C, f.X + side, f.Y, true, false);         // two red bats
            if (leader) foreach (var other in _alive) if (other.Sprite.Exists) other.Sprite.Kill();
        }
        if (InCellar) return;
        DropHands();
        if (_clear || !_arrived || _scene is > 0 and <= Dark || _alive.Any(a => a.Counts) || _coming.Any(c => c.Counts) || _room.Enemies == Hands && _handsLeft > 0) return;
        _clear = true;
        if (_at == _rom.BossRoomOf(Level) && !_ctx.FileData.Get(Key("Boss", _at), false))
        {
            _ctx.FileData.Set(Key("Boss", _at), true);
            if (_hadEnemies) Feats?.Beaten(Level, _hurt);
        }
        if (_room.OpensOnceClear) OpenShutters();
        if (_room.ItemComesLast && HasItem && _hadEnemies) Game.Sound.PlayEffect(SoundEffect.Chime);
    }

    // In the second quest the skeletons throw swords, at Link when he is in line with them.
    private const int Stalfos = 0x2A;
    private int _thrown;
    private void Throws(Foe f)
    {
        if (_frame < _thrown || !_arrived || f.Sprite.StunTimer > 0 || f.Sprite.RecoilTimer > 0 || Random.Shared.Next(32) != 0) return;
        int dx = LinkX - f.X, dy = LinkY + 8 - f.Y;
        if (Math.Abs(dx) > 10 && Math.Abs(dy) > 10 || Math.Abs(dx) + Math.Abs(dy) < 24) return;
        _thrown = _frame + 48;
        _sprites.Sword.Throw(f.Sprite, Math.Abs(dx) <= Math.Abs(dy) ? dy < 0 ? Facing.Up : Facing.Down : dx < 0 ? Facing.Left : Facing.Right);
    }

    // The hands wait in the walls. One comes out beside Link when he is near a wall, goes along it toward him, and back in: the middle
    // of the room is safe. Whoever it holds is back at the dungeon's door.
    private const int Hands = 0x27;
    private int _handsLeft, _handWait;

    private void DropHands()
    {
        if (_room.Enemies != Hands) return;
        foreach (var f in _alive.ToArray())
        {
            var hand = f.Sprite;
            if (hand.Exists && hand.IsAlive || hand.Exists && hand.State == SpriteState.Initializing) continue;
            _alive.Remove(f);
            if (!WallHand.WentIn(hand)) { _handsLeft--; _beaten[_at] = _beaten.GetValueOrDefault(_at) + 1; }
        }
        if (_handsLeft <= _alive.Count || _alive.Count >= 2 || --_handWait > 0 || Game.Link.State != LinkState.Ground) return;
        int x = LinkX, y = LinkY - Top;
        Facing? wall = x <= 44 ? Facing.Left : x >= 196 ? Facing.Right : y <= 36 ? Facing.Up : y >= 108 ? Facing.Down : null;
        if (wall is not { } side) return;
        // beside him, ahead or behind, where the room goes on
        int along = side is Facing.Left or Facing.Right ? y : x, least = side is Facing.Left or Facing.Right ? 24 : 32, most = side is Facing.Left or Facing.Right ? 120 : 208;
        int way = Random.Shared.Next(2) * 2 - 1;
        if (along - way * 44 < least || along - way * 44 > most) way = -way;
        int from = Math.Clamp(along - way * 44, least, most);
        var (hx, hy) = side switch { Facing.Left => (12, from), Facing.Right => (228, from), Facing.Up => (from, 4), _ => (from, 142) };
        _handWait = 70;
        Spawn(Hands, hx, Top + hy, false, false);
        if (_alive.Count > 0) WallHand.Send(_alive[^1].Sprite, side, way);
    }

    // A hand has taken him into the wall.
    private bool Taken()
    {
        if (!WallHand.TookLink) return false;
        WallHand.TookLink = false;
        _from = Facing.Down;
        _ctx.Log($"Level {Level}, room {_at:X2}: a hand took Link");
        GoTo(First, 120, Top + 144 - 24);
        return true;
    }

    private void OpenShutters()
    {
        if (_shutters || !Sides.Any(s => _room.DoorOn(s) == Door.Shutter)) return;
        _shutters = true;
        Game.Sound.PlayEffect(SoundEffect.DoorOpen);
        Refresh();
    }

    // ---- Link against things: locked doors, blocks

    private void Push(Buttons held, int x, int y)
    {
        Facing? way = (held & Buttons.Up) != 0 ? Facing.Up : (held & Buttons.Down) != 0 ? Facing.Down : (held & Buttons.Left) != 0 ? Facing.Left : (held & Buttons.Right) != 0 ? Facing.Right : null;
        if (way is not { } to || Game.Link.State != LinkState.Ground || _blockLeft > 0) { _held = 0; return; }
        if (to != _heldWay) (_heldWay, _held) = (to, 0);
        bool atDoor = to switch
        {
            Facing.Up => y <= Top + 26 && Math.Abs(x - 120) <= 10, Facing.Down => y >= Top + 118 && Math.Abs(x - 120) <= 10,
            Facing.Left => x <= 34 && Math.Abs(y - 120) <= 10, _ => x >= 206 && Math.Abs(y - 120) <= 10
        };
        var door = _room.DoorOn(to);
        if (atDoor && !IsOpen(to))
        {
            _held++;
            bool every = _ctx.FileData.Get("MagicKey", false);      // (one that opens them all)
            if (door is Door.Locked or Door.LockedToo && _held >= 8 && (every || Keys > 0))
            {
                _held = 0;
                if (!every) Keys--;
                Unlock(_at, to);
                Game.Sound.PlayEffect(SoundEffect.KeyClink);
                Refresh();
                Paint(Beyond(_at, to));
            }
            else if (door is Door.False or Door.FalseToo && _held >= 24) { _passing = 40; Walls(); }
            return;
        }
        // the block: once everyone is beaten, one square, once
        if (!_room.HasBlock || _blockDone || !_clear) { _held = 0; return; }
        var (bx, by) = BlockPlace();
        if (bx < 0) return;
        int cx = x + 8 - (bx * 16 + 8), cy = y + 16 - (Top + by * 16 + 8);
        bool against = to switch
        {
            Facing.Up => cy is > 0 and <= 18 && Math.Abs(cx) <= 9, Facing.Down => cy is < 0 and >= -18 && Math.Abs(cx) <= 9,
            Facing.Left => cx is > 0 and <= 18 && Math.Abs(cy) <= 9, _ => cx is < 0 and >= -18 && Math.Abs(cy) <= 9
        };
        if (!against) { _held = 0; return; }
        if (++_held < 16) return;
        (_blockX, _blockY, _blockWay, _blockLeft, _blockDone) = (bx, by, to, 32, true);
        _blockImage = new ModImage(16, 16, _nes ? _rom.DrawDungeonSquare(Level, BlockTile, _room.Middle) : Palace.Of(Level).Block);
        RomReader.SetSquare(_map, bx, by, FloorTile);
        Repaint();
        Game.Sound.PlayEffect(SoundEffect.HeavyPush);
    }

    // (the file looks for it along one row of squares)
    private (int X, int Y) BlockPlace()
    {
        for (int col = 2; col < 14; col++) if (_map[10 * RomReader.TilesW + col * 2] == BlockTile) return (col, 5);
        return (-1, -1);
    }

    private void MoveBlock()
    {
        if (_blockLeft == 0) return;
        _blockLeft--;
        int gone = (32 - _blockLeft) / 2, dx = _blockWay == Facing.Left ? -1 : _blockWay == Facing.Right ? 1 : 0, dy = _blockWay == Facing.Up ? -1 : _blockWay == Facing.Down ? 1 : 0;
        Game.Graphics.DrawWorld(_blockImage, 0, WX(_blockX * 16 + dx * gone), WY(Top + _blockY * 16 + dy * gone), 2);
        if (_blockLeft > 0) return;
        RomReader.SetSquare(_map, _blockX + dx, _blockY + dy, BlockTile);
        if (_room.BlockHidesStairs) RomReader.SetSquare(_map, 13, 2, StairsTile);
        Repaint();
        if (_room.OpensByBlock || _room.BlockHidesStairs) Game.Sound.PlayEffect(SoundEffect.Secret);
        if (_room.OpensByBlock) OpenShutters();
    }

    private void Blasts()
    {
        if (InCellar) return;
        foreach (var a in Game.Actors.Ancillas)
        {
            if (a.Id != AncillaId.Bomb || !Game.Effects.IsExploding(a)) continue;
            int x = a.X - Place.X, y = a.Y - Place.Y;
            foreach (var side in Sides)
            {
                if (_room.DoorOn(side) != Door.Bombable || IsOpen(side)) continue;
                var (dx, dy) = side switch { Facing.Up => (128, Top + 24), Facing.Down => (128, Top + 152), Facing.Left => (24, Top + 88), _ => (232, Top + 88) };
                if (Math.Abs(x - dx) > 28 || Math.Abs(y - dy) > 28) continue;
                Unlock(_at, side);
                Game.Sound.PlayEffect(SoundEffect.Secret);
                Refresh();
                Paint(Beyond(_at, side));
                return;
            }
        }
    }

    // ---- What there is to find

    private bool HasItem => _room.Item != DungeonRoom.NoItem && !IsTaken(_at) && _words == null;

    private void DrawItem()
    {
        if (!_arrived || !HasItem || _room.ItemComesLast && !_clear || _won > 0) return;
        int x = _room.ItemX - (_room.Item == 0x1B ? 8 : 0), y = Top + _room.ItemY;
        if (_fell is { } where) (x, y) = where;
        var image = _sprites.Item(_room.Item, _nes);
        Game.Graphics.DrawWorld(image, 0, WX(x), WY(y), 2);
        if (Math.Abs(LinkX - x) > 11 || Math.Abs(LinkY + 8 - y) > 12) return;
        bool small = _room.Item is 0x19 or 0x0F or 0x00 or 0x18;
        if (!small && !Game.Link.ReceivePicture(image)) return;
        _ctx.FileData.Set(Key("Item", _at), true);
        _ctx.Log($"Level {Level}, room {_at:X2}: item {_room.Item:X2} taken");
        Give(_room.Item);
    }

    private void Give(int item)
    {
        switch (item)
        {
            case 0x19: Keys++; Game.Sound.PlayEffect(SoundEffect.KeyPickup); break;
            case 0x16: _dungeon.HasCompass = true; break;
            case 0x17: _dungeon.HasMap = true; break;
            case 0x00: Game.Link.Bombs += 4; Game.Sound.PlayEffect(SoundEffect.KeyPickup); break;
            case 0x0F: Game.Link.Rupees += 5; Game.Sound.PlayEffect(SoundEffect.RupeePickup); break;
            case 0x18: Game.Link.Rupees += 1; Game.Sound.PlayEffect(SoundEffect.RupeePickup); break;
            case 0x0A:
                if (Game.Items[ItemId.Bow].Level < 1) Game.Items[ItemId.Bow].Level = 1;
                Silver(_ctx);
                Game.Link.Arrows += 10;
                break;
            case 0x1D: if (Game.Items[ItemId.Boomerang].Level < 1) Game.Items[ItemId.Boomerang].Level = 1; break;
            case 0x1E: Game.Items[ItemId.Boomerang].Level = 2; break;
            case 0x1A: Game.Link.MaxHealth += 8; Game.Link.Heal(Game.Link.MaxHealth); break;
            case 0x1B:
                _ctx.FileData.Set("Triforce", _ctx.FileData.Get("Triforce", 0) | 1 << Level - 1);
                _won = 1;
                Feats?.Won(Level, _nes && ByScreen);
                break;
            case 0x0C: _ctx.FileData.Set("Raft", true); break;
            case 0x0D: _ctx.FileData.Set("Ladder", true); break;
            case 0x05: Game.Items.Mods.Give(Recorder); break;
            case 0x10: Game.Items.Mods.Give(Rod); break;
            case 0x07: if (Game.Items[ItemId.Lamp].Level < 1) Game.Items[ItemId.Lamp].Level = 1; _ctx.FileData.Set("RedCandle", true); break;
            case 0x0B: _ctx.FileData.Set("MagicKey", true); break;
            case 0x11: _ctx.FileData.Set("Book", true); break;
            case 0x09:                                               // (they need a bow, as the others do)
                _ctx.FileData.Set("Silver", true);
                Silver(_ctx);
                Game.Link.Arrows += 10;
                break;
            case 0x13: Game.Items[Equipment.Armor].Level = 2; break;
            case 0x0E: _ctx.FileData.Set("Power", true); OpenShutters(); break;
            default: _ctx.LogWarning($"Item {item:X2} is not made yet"); break;
        }
    }

    /// <summary>The bow shoots silver arrows, once they are found.</summary>
    public static void Silver(ModContext ctx)
    {
        var bow = Game.Items[ItemId.Bow];
        if (bow.Level is 1 or 2 && ctx.FileData.Get("Silver", false)) bow.Level += 2;
    }

    // ---- The last two rooms

    private const int King = 0x3E, Princess = 0x37, Gate = 0x4B, Dark = 64, SceneEnds = 300, Rescued = 330;
    private bool IsGate => Level == Last && _room.Enemies == Gate;
    private int _scene, _met;
    private (int X, int Y)? _fell;
    private ModImage _zelda;
    private bool _zeldaNes;
    /// <summary>He is close to the end: what takes a while may be made ready.</summary>
    public Action Nearly;
    /// <summary>Zelda is free.</summary>
    public Action Freed;
    public Func<string> KingSong, FreeSong;

    private static void Hold(bool on)
    {
        Game.Memory.flag_is_link_immobilized = Game.Memory.link_disable_sprite_damage = (byte)(on ? 1 : 0);
        Game.Memory.link_pose_for_item = (byte)(on ? 2 : 0);
    }

    // What happens there by itself; true: nothing else does.
    private bool Tale()
    {
        if (_room.Enemies == King && _fell is { } at && !InCellar)
        {
            _ash ??= new ModImage(16, 16, _rom.Ashes());
            Game.Graphics.DrawWorld(_ash, 0, WX(at.X), WY(at.Y + (_nes ? 0 : 4)), 2);
            if (_clear && HasItem) DrawItem();                       // (it lies on them)
            if (!HasItem) return false;
        }
        if (_scene > 0) return KingScene();
        if (_room.Enemies != Princess || InCellar) return false;
        DrawZelda();
        if (_met < 0) return false;                                  // (told once, each time he comes)
        if (_met == 0)
        {
            if (Math.Abs(LinkX - 0x78) > 18 || LinkY + 8 - Top > 0x48 + 15 || Game.Link.State != LinkState.Ground) return false;
            _met = 1;
            foreach (var f in _alive) if (f.Sprite.Exists) f.Sprite.Remove();
            _alive.Clear();
            _ctx.FileData.Set("Won", true);
            if (Quest == 2) _ctx.FileData.Set("WonSecond", true);
            Feats?.Saved(_nes && ByScreen);
            if (FreeSong?.Invoke() is { } song) PlayOver(song); else Game.Sound.PlayEffect(SoundEffect.Secret);
        }
        // beside her, the Triforce over his head
        Hold(true);
        (Game.Link.X, Game.Link.Y, Game.Link.Facing) = (WX(0x88), WY(Top + 0x48 - 8), Facing.Down);
        DrawPiece();
        if (++_met < Rescued) return true;
        _met = -1;
        Hold(false);
        Freed?.Invoke();
        return true;
    }

    private void DrawPiece() => Game.Graphics.DrawWorld(_sprites.Item(0x1B, _nes), 0, Game.Link.X, Game.Link.Y - (_nes ? 8 : 15), 2);

    // The whole Triforce lights the dark, and there he is.
    private bool KingScene()
    {
        Hold(true);
        DrawPiece();
        if (_scene == 1 && KingSong?.Invoke() is { } song) PlayOver(song);
        if (_scene == Dark)
        {
            _lit = true;
            Repaint();
            Spawn(King, 48, Top + 45, true, true);
        }
        if (++_scene < SceneEnds) return true;
        _scene = 0;
        Hold(false);
        if (KingSong?.Invoke() != null) Game.Sound.StopMusic();
        foreach (var f in _alive) if (f.Kind == King && f.Sprite.Exists) Ganon.Begin(f.Sprite);
        return false;
    }
    private ModImage _ash;

    private void DrawZelda()
    {
        if (_zelda == null || _zeldaNes != _nes) (_zelda, _zeldaNes) = (_nes ? DungeonSprites.Classic.Of(Princess, 0, Last, true) : ZeldaPictures.Zelda() ?? DungeonSprites.Classic.Of(Princess, 0, Last, true), _nes);
        Game.Graphics.DrawWorld(_zelda, 0, WX(0x78), WY(Top + 0x48 + 16 - _zelda.Height), 2);
    }

    // A room with money lying in it: each piece once.
    private const int Rupees = 0x35;
    private void Money()
    {
        if (_room.Enemies != Rupees || !_arrived || InCellar) return;
        int taken = _ctx.FileData.Get(Key("Money", _at), 0), n = 0;
        var image = _sprites.Item(0x18, _nes);
        foreach (var (x, y) in _rom.Money)
        {
            int bit = 1 << n++;
            if ((taken & bit) != 0) continue;
            Game.Graphics.DrawWorld(image, 0, WX(x), WY(Top + y), 2);
            if (Math.Abs(LinkX - x) > 11 || Math.Abs(LinkY + 8 - Top - y) > 12) continue;
            _ctx.FileData.Set(Key("Money", _at), taken |= bit);
            Give(0x18);
        }
    }

    // One of the men sells room for more bombs.
    private const int BombSeller = 0x4F, MoreBombs = 100;
    private ModImage _price;
    private void Sell()
    {
        if (IsTaken(_at) || _shown < _words.Length) return;
        const int x = 0x78, y = 0x60;
        var bomb = _sprites.Item(0x00, _nes);
        Game.Graphics.DrawWorld(bomb, 0, WX(x), WY(Top + y - 4), 2);
        _price ??= ModImage.Text($"-{MoreBombs}", 0xFFF8F8F8, false);
        Game.Graphics.DrawWorld(_price, 0, WX(x + 8 - _price.Width / 2), WY(Top + y + 14), 2);
        if (Math.Abs(LinkX - x) > 9 || Math.Abs(LinkY + 8 - Top - y) > 9 || Game.Link.Rupees < MoreBombs || !Game.Link.ReceivePicture(bomb)) return;
        Game.Link.Rupees -= MoreBombs;
        _ctx.FileData.Set(Key("Item", _at), true);
        _ctx.FileData.Set("MoreBombs", _ctx.FileData.Get("MoreBombs", 0) + 1);
        Game.Items.Functions.BombCapacity = Carries(_ctx);
        Game.Link.Bombs = Carries(_ctx);
    }

    /// <summary>The bombs Link can carry: eight, and four more from each man who sells room for them.</summary>
    public static int Carries(ModContext ctx) => 8 + 4 * ctx.FileData.Get("MoreBombs", 0);

    // One man of the second quest wants a heart, for good, or money: the doors stay shut until he has one of them.
    private const int HisMoney = 50;
    private ModImage _hisPrice, _hisHeart;
    private void Demand()
    {
        if (IsTaken(_at) || _shown < _words.Length) return;
        const int y = 0x60, heartX = 0x58, moneyX = 0x98;
        _hisHeart ??= ModImage.Text("-1", 0xFFF8F8F8, false);
        _hisPrice ??= ModImage.Text($"-{HisMoney}", 0xFFF8F8F8, false);
        void Show(int item, ModImage price, int x)
        {
            Game.Graphics.DrawWorld(_sprites.Item(item, _nes), 0, WX(x), WY(Top + y - 4), 2);
            Game.Graphics.DrawWorld(price, 0, WX(x + 8 - price.Width / 2), WY(Top + y + 14), 2);
        }
        Show(0x1A, _hisHeart, heartX);
        Show(0x18, _hisPrice, moneyX);
        if (Math.Abs(LinkY + 8 - Top - y) > 9) return;
        if (Math.Abs(LinkX - moneyX) <= 9)
        {
            if (Game.Link.Rupees < HisMoney) return;
            Game.Link.Rupees -= HisMoney;
        }
        else if (Math.Abs(LinkX - heartX) <= 9)
        {
            // (with three hearts or fewer there is none to give: it is his life)
            if (Game.Link.MaxHealth <= 3 * 8) { if (Game.Link.Health > 0) Game.Link.Kill(); return; }
            Game.Link.MaxHealth -= 8;
            Game.Link.Health = Math.Min(Game.Link.Health, Game.Link.MaxHealth);
        }
        else return;
        _ctx.FileData.Set(Key("Item", _at), true);
        _ctx.Log($"Level {Level}, room {_at:X2}: he is paid");
        _words = Array.Empty<byte>();
        _shown = 0;
        Game.Sound.PlayEffect(SoundEffect.Secret);
        OpenShutters();
        Repaint();
    }

    // A piece of the Triforce: all hearts back, and out.
    private void Win()
    {
        _won++;
        if (_won == 2 && Fanfare != null) PlayOver(Fanfare);
        if (_won == 60) Game.Link.Heal(Game.Link.MaxHealth);
        if (_won < (Fanfare != null ? 300 : 150)) return;
        if (Fanfare != null) Game.Sound.StopMusic();
        _won = 0;
        Keep();
        _at = -1;
        _leave();
    }

    // ---- Someone in the dark

    private readonly Dictionary<int, ModImage> _letters = new();

    private void People()
    {
        if (_room.Enemies == Hungry)
        {
            _person = _nes ? DungeonSprites.Classic.Of(0x36, 0, 1, false) : ZeldaPictures.Goriya(false).Crop(0, 0, 32, 32);
            return;
        }
        _person = _nes ? new ModImage(16, 16, _rom.Person(0)) : ZeldaThings.Person(_rom, 0);
    }

    private void DrawPerson()
    {
        if (_words == null) return;
        void At(ModImage image, int x, int y, bool flip = false) =>
            Game.Graphics.DrawWorld(image, 0, WX(x), WY(Top + y), 2, flip);
        if (IsHungry) { At(_person, _nes ? 0x78 : 0x70, _nes ? 0x40 : 0x38, _nes && (_frame >> 4 & 1) != 0); Say(At); Feed(); return; }
        if (_frame % Torch.Pace == 0 && _bare != null)
            Torch.Show(Head, (_at % 16 - _firstCol) * RomReader.ScreenW, Top + (_at / 16 - _firstRow) * RomReader.ScreenH, _bare, _nes, _rom.Fire(), Palace.Of(Level).Lamp, _frame / Torch.Pace % Torch.Steps);
        Torch.Glow(WX(0), WY(Top));
        if (_words.Length > 0) At(_person, 0x78, _nes ? 0x40 : 0x38);
        Say(At);
        if (_room.Enemies == BombSeller && Level is 1 or 2 or 5 or 7) Sell();
        if (_room.Enemies == RomReader.LifeOrMoney) Demand();
    }

    // The hungry one: he is out of the way once he has something to eat.
    private const int Hungry = 0x36;
    private bool IsHungry => _words != null && _room.Enemies == Hungry;
    private void Feed()
    {
        int food = _ctx.FileData.Get("Item04", 0);
        if (food <= 0 || _shown < _words.Length || Math.Abs(LinkX - 0x78) > 14 || LinkY - Top > 0x40 + 22) return;
        _ctx.FileData.Set("Item04", food - 1);
        _ctx.FileData.Set(Key("Fed", _at), true);
        _ctx.FileData.Set("FedOne", true);
        _ctx.Log($"Level {Level}, room {_at:X2}: he is fed");
        _words = null;
        Game.Sound.PlayEffect(SoundEffect.Secret);
        Walls();
    }

    private void Say(Action<ModImage, int, int, bool> at)
    {
        if (_frame > 20 && _shown < _words.Length && _frame % 6 == 0) { _shown++; Game.Sound.PlayEffect(SoundEffect.TextLetter); }
        int column = 4, row = 5;
        for (int i = 0; i < _shown; i++)
        {
            int tile = _words[i] & 0x3F, next = _words[i] >> 6;
            if (tile is not (0x24 or 0x25))
            {
                if (!_letters.TryGetValue(tile, out var image)) image = _letters[tile] = new ModImage(8, 8, _rom.Letter(tile));
                at(image, column * 8, row * 8, false);
            }
            column++;
            if (next == 2) (column, row) = (4, 6); else if (next == 1) (column, row) = (4, 7);
        }
    }
}

/// <summary>The room Link is in, for those who live there: its corner in the world, and its floor.</summary>
public static class Place
{
    public static int X, Y;
    public static byte[] Map;
    /// <summary>A square of it (16 x 16) someone can stand on.</summary>
    public static bool IsFree(int col, int row) => col is >= 2 and <= 13 && row is >= 2 and <= 8 && !RomReader.IsDungeonSolid(Map[row * 2 * RomReader.TilesW + col * 2]);
}
