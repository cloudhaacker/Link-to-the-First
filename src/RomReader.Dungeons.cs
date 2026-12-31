using Triforge.Api;

namespace LinkToTheFirst;

public enum Door { Open, Wall, False, FalseToo, Bombable, Locked, LockedToo, Shutter }

/// <summary>A dungeon's room, as the player's file has it.</summary>
public sealed record DungeonRoom(int Id, Door North, Door South, Door West, Door East, int Rim, int Middle, int Enemies, int Count,
    int Layout, bool HasBlock, int Item, int ItemX, int ItemY, bool IsDark, int Secret)
{
    public const int NoItem = 3;
    public Door DoorOn(Facing side) => side switch { Facing.Up => North, Facing.Down => South, Facing.Left => West, _ => East };
    public bool ItemComesLast => Secret is 3 or 7;
    /// <summary>Its shutters wait for its enemies (1, 7), for a block pushed (4).</summary>
    public bool OpensOnceClear => Secret is 1 or 7;
    public bool OpensByBlock => Secret == 4;
    public bool BlockHidesStairs => Secret == 5;
}

/// <summary>The dungeons, out of the player's own file.</summary>
public sealed partial class RomReader
{
    private const int DungeonRooms = 0x18700, DungeonRoomsToo = 0x18A00, LevelInfo = 0xFC, FloorLayouts = 0x160DE, FloorColumns = 0x16704, FloorSquares = 0x16718,
        WallTiles = 0x15FA0, DoorEast = 0x15FEE, DoorWest = 0x1602A, DoorSouth = 0x16066, DoorNorth = 0x160A2, CellarRooms = 0x163B4, CellarColumns = 0x163D4,
        DungeonPictures = 0xC11B, DungeonSprites = 0xDCBB, FirstDungeonSolid = 0x78, DungeonTexts = 0x4000;

    private static int RoomsOf(int level) => level <= 6 ? DungeonRooms : DungeonRoomsToo;
    private static int InfoOf(int level) => Info + level * LevelInfo;

    /// <summary>The number on its sign: the second quest gives some of them each other's.</summary>
    public int SignOf(int level) => _rom[InfoOf(level) + 0x33] is >= 1 and <= 9 and var sign ? sign : level;
    public int FirstRoomOf(int level) => _rom[InfoOf(level) + 0x2F];
    public int BossRoomOf(int level) => _rom[InfoOf(level) + 0x3E];
    /// <summary>Which roar of its boss is heard in a room (1-3; 0 none).</summary>
    public int RoarIn(int level, int room) => _rom[RoomsOf(level) + 0x200 + room] >> 5 & 3;
    /// <summary>The rooms under the ground (their two ways up lead to CellarWays).</summary>
    public IEnumerable<int> CellarsOf(int level) =>
        Enumerable.Range(0, 128).Where(r => (_rom[RoomsOf(level) + r + 0x180] & 0x3F) is 0x3E or 0x3F);
    public (int Left, int Right, int X, int Y, bool IsTreasure, int Item) CellarOf(int level, int room)
    {
        int at = RoomsOf(level) + room, c = _rom[at + 0x100];
        return (_rom[at], _rom[at + 0x80], c & 0xF0, (c & 15) * 16, (_rom[at + 0x180] & 0x3F) == 0x3F, _rom[at + 0x200] & 0x1F);
    }

    public DungeonRoom RoomOf(int level, int id)
    {
        int at = RoomsOf(level) + id;
        int a = _rom[at], b = _rom[at + 0x80], c = _rom[at + 0x100], d = _rom[at + 0x180], e = _rom[at + 0x200], f = _rom[at + 0x280];
        int place = _rom[InfoOf(level) + 0x29 + (f >> 4 & 3)];
        int kind = c & 0x3F | (d & 0x80) >> 1;
        return new DungeonRoom(id, (Door)(a >> 5), (Door)(a >> 2 & 7), (Door)(b >> 5), (Door)(b >> 2 & 7), a & 3, b & 3, kind,
            kind is >= 0x32 and < FirstList ? 1 : _rom[InfoOf(level) + 0x24 + (c >> 6)], d & 0x3F, (d & 0x40) != 0, e & 0x1F,
            place & 0xF0, ((place & 15) - 4) * 16, (e & 0x80) != 0, f & 7);
    }

    /// <summary>A room's enemies, by the file's numbers.</summary>
    public int[] EnemiesOf(DungeonRoom room)
    {
        if (room.Enemies == 0) return Array.Empty<int>();
        if (room.Enemies < FirstList) return Enumerable.Repeat(room.Enemies, room.Count).ToArray();
        int t = EnemyLists + (room.Enemies - FirstList) * 2, at = EnemyBank + (_rom[t] | _rom[t + 1] << 8) - 0x8000;
        return Enumerable.Range(0, room.Count).Select(i => (int)_rom[at + i]).Where(k => k != 0).ToArray();
    }

    /// <summary>Where a room's enemies stand (squares), away from the side Link comes from.</summary>
    public IEnumerable<(int X, int Y)> PlacesFrom(Facing side, byte[] map)
    {
        int list = Places + side switch { Facing.Left => 0, Facing.Right => 1, Facing.Up => 2, _ => 3 } * PlaceCount;
        for (int i = 0; i < PlaceCount; i++)
        {
            int p = _rom[list + i], x = p & 15, y = (p >> 4) - 3;
            if (x is < 2 or > 13 || y is < 2 or > 8 || IsDungeonSolid(map[y * 2 * TilesW + x * 2])) continue;
            yield return (x, y);
        }
    }

    /// <summary>Where a room full of money has it (ten rupees; their corner in the room's picture).</summary>
    public IEnumerable<(int X, int Y)> Money => Enumerable.Range(0, 10).Select(i => ((int)_rom[0x62CE + i], _rom[0x62D8 + i] - 0x40));

    /// <summary>What a dungeon's old man says.</summary>
    public byte[] WordsOf(int level, int person)
    {
        if (person == LifeOrMoney) return TextAt(0x36);
        // (which text: three lists in the game's code, by the level)
        int list = level is 1 or 2 or 5 or 7 ? 0x4A1B : level == 9 ? 0x4A80 : 0x4A61, n = person - 0x4B;
        return n >= 0 && n < (level == 9 ? 4 : 8) ? TextAt(_rom[list + n] & 0x7F) : Array.Empty<byte>();
    }
    /// <summary>What the hungry one says until he is fed.</summary>
    public byte[] Grumble => TextAt(0x24);
    /// <summary>One of the second quest's: nobody leaves before he has paid, with money or with a heart.</summary>
    public const int LifeOrMoney = 0x51;

    // ---- A room's tiles (32 x 22), its doors as they are now

    public byte[] DungeonMap(DungeonRoom room, Func<Facing, bool> isOpen)
    {
        const int H = TilesH;                                   // the file lays its tiles out column by column
        var m = new byte[TilesW * H];
        Array.Fill(m, (byte)0xF5);
        // the walls' left half; its bottom is its top mirrored
        int top = H + 1, bottom = H + 20, count = 10;
        for (int i = 0; i < 78; i++)
        {
            int t = _rom[WallTiles + i];
            if (t == 0) { count = 19; top += 19; bottom += 25; continue; }
            m[top] = (byte)t;
            m[bottom] = (byte)(t != 0xDE && t < 0xE2 ? t + 1 : t);
            if (--count != 0) { top++; bottom--; }
            else { count = 10; top += 13; bottom += 31; }
        }
        for (int i = 0; i < 16 * H; i++)                        // the right half: turned around
        {
            int t = m[i];
            m[TilesW * H - 1 - i] = (byte)(t == 0xDD ? 0xDC : t < 0xDC ? t + 2 : t < 0xE0 ? t + 1 : t);
        }
        // the floor: 12 x 7 squares
        int layout = FloorLayouts + room.Layout * 12;
        for (int col = 0; col < 12; col++)
        {
            int d = _rom[layout + col], t = FloorColumns + (d >> 4) * 2, at = 0x14000 + (_rom[t] | _rom[t + 1] << 8) - 0x8000 - 1;
            for (int n = d & 15; n >= 0; n--) do at++; while ((_rom[at] & 0x80) == 0);
            for (int row = 0, again = 0; row < 7; row++)
            {
                int b = _rom[at];
                Square(m, col + 2, row + 2, _rom[FloorSquares + (b & 7)]);
                if (again == (b >> 4 & 7)) { again = 0; at++; } else again++;
            }
        }
        Face(DoorEast, 28 * H + 9, 3, 2, room.East, isOpen(Facing.Right));
        Face(DoorWest, H + 9, 3, 2, room.West, isOpen(Facing.Left));
        Face(DoorSouth, 14 * H + 18, 2, 3, room.South, isOpen(Facing.Down));
        Face(DoorNorth, 14 * H + 1, 2, 3, room.North, isOpen(Facing.Up));
        // row by row, as the rest of the mod has them
        var map = new byte[m.Length];
        for (int i = 0; i < m.Length; i++) map[i % H * TilesW + i / H] = m[i];
        return map;

        void Face(int tiles, int at, int columns, int rows, Door door, bool open)
        {
            int face = door switch
            {
                Door.Open => 0, Door.Locked or Door.LockedToo => open ? 0 : 1, Door.Shutter => open ? 0 : 2, Door.Bombable => open ? 4 : 3, _ => -1
            };
            if (face < 0) return;
            for (int half = 0, i = 0; half < 2; half++)
            {
                int to = at + half * (rows == 2 ? 2 : 2 * H);
                for (int c = 0; c < columns; c++)
                    for (int r = 0; r < rows; r++) m[to + c * H + r] = _rom[tiles + face * 12 + i++];
            }
        }
    }

    private static void Square(byte[] m, int col, int row, int first)
    {
        for (int k = 0; k < 4; k++) m[(col * 2 + (k >> 1)) * TilesH + row * 2 + (k & 1)] = (byte)(first is < 0x70 or >= 0xF3 ? first : first + k);
    }

    /// <summary>A square of a room's map changed (16 pixels; its number the first of its tiles).</summary>
    public static void SetSquare(byte[] map, int x, int y, int first)
    {
        for (int k = 0; k < 4; k++) map[(y * 2 + (k & 1)) * TilesW + x * 2 + (k >> 1)] = (byte)(first is < 0x70 or >= 0xF3 ? first : first + k);
    }

    /// <summary>A cellar's tiles, seen from its side.</summary>
    public byte[] CellarMap(bool treasure)
    {
        var m = new byte[TilesW * TilesH];
        for (int col = 0; col < 16; col++)
        {
            int at = CellarColumns - 1;
            for (int n = _rom[CellarRooms + (treasure ? 16 : 0) + col] & 15; n >= 0; n--) do at++; while ((_rom[at] & 0x80) == 0);
            bool again = false;
            for (int row = 0; row < 11; row++)
            {
                int b = _rom[at], q = b & 0x3F, first = _rom[Squares + q];
                for (int k = 0; k < 4; k++) m[(row * 2 + (k & 1)) * TilesW + col * 2 + (k >> 1)] = q < 16 ? _rom[Squares4 + q * 4 + k] : (byte)(first + k);
                again = (b & 0x40) != 0 && !again;
                if (!again) at++;
            }
        }
        return m;
    }

    public static bool IsDungeonSolid(byte tile) => tile >= FirstDungeonSolid;

    /// <summary>A room's picture (256 x 176).</summary>
    public uint[] DrawDungeon(int level, byte[] map, int rim, int middle)
    {
        var px = new uint[ScreenW * ScreenH];
        for (int ty = 0; ty < TilesH; ty++)
            for (int tx = 0; tx < TilesW; tx++)
            {
                bool inside = tx is >= 4 and < 28 && ty is >= 4 and < 18;
                Tile(px, ScreenW, tx * 8, ty * 8, DungeonPictureOf(map[ty * TilesW + tx]), InfoOf(level) + 3 + (inside ? middle : rim) * 4, false, true);
            }
        return px;
    }

    /// <summary>One square of it (16 x 16).</summary>
    public uint[] DrawDungeonSquare(int level, int first, int colors)
    {
        var px = new uint[256];
        for (int k = 0; k < 4; k++) Tile(px, 16, (k >> 1) * 8, (k & 1) * 8, DungeonPictureOf(first is < 0x70 or >= 0xF3 ? first : first + k), InfoOf(level) + 3 + colors * 4, false, true);
        return px;
    }

    private static int DungeonPictureOf(int tile) =>
        tile < 0x70 ? CommonPictures + tile * 16 : tile < 0xF2 ? DungeonPictures + (tile - 0x70) * 16 : MiscPictures + (tile - 0xF2) * 16;

    // Dungeon creatures: their pictures by the level's group.
    private static readonly int[] s_groups = { 0, 0xDDBB, 0xDDBB, 0xD87B, 0xDA9B, 0xD87B, 0xDA9B, 0xDDBB, 0xD87B, 0xDA9B };
    private static readonly int[] s_bosses = { 0, 0xDFDB, 0xDFDB, 0xE3DB, 0xE3DB, 0xDFDB, 0xE3DB, 0xDFDB, 0xE3DB, 0xE7DB };

    /// <summary>The first dragon's own colors, for <see cref="Pieces"/>.</summary>
    public const int DragonColors = 4, DodongoColors = 5;
    private const int DragonPalette = 0x1A28E + 3, DodongoPalette = 0x1A296 + 3;

    /// <summary>A picture of 16 lines made of columns of 8 pixels, each the file's sprite tile (and the one under it).</summary>
    public uint[] Pieces(int level, int colors, bool mirrored, params int[] tiles)
    {
        int w = tiles.Length * 8;
        var px = new uint[w * 16];
        for (int i = 0; i < tiles.Length; i++)
            for (int k = 0; k < 2; k++)
            {
                int t = (tiles[i] & 0xFE) + k;
                int src = (tiles[i] & 1) != 0 ? DungeonPictureOf(t) : t < 0x70 ? CommonSprites + t * 16 : t >= 0xC0 ? s_bosses[level] + (t - 0xC0) * 16
                    : t >= 0x9E ? s_groups[level] + (t - 0x9E) * 16 : t >= 0x8E ? DungeonSprites + (t - 0x8E) * 16 : -1;
                if (src >= 0) Tile(px, w, mirrored ? w - 8 - i * 8 : i * 8, k * 8, src, colors >= 0x100 ? colors : colors == DragonColors ? DragonPalette : colors == DodongoColors ? DodongoPalette : InfoOf(level) + 3 + 16 + colors * 4, mirrored, false);
            }
        return px;
    }

    /// <summary>The tile and colors of a creature's n-th picture in the file.</summary>
    public (int Tile, int Colors) PictureOfCreature(int type, int n)
    {
        int frame = _rom[Animations + type + 1] + n;
        return (_rom[Frames + frame], _rom[FrameColors + frame] & 3);
    }
}
