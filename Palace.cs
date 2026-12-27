using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// The other look of the places under a roof: each room stays the cartridge's, square for square, drawn with the walls, doors and floors
/// of one of the palaces (or caves) of Triforge's own game, cut out of its rooms from the player's own data. The walls of both games are
/// as thick and their doors as wide.
/// </summary>
public sealed class Palace
{
    private const int W = RomReader.ScreenW, H = RomReader.ScreenH;

    /// <summary>A door to cut out: the room, its side, its place along the walls (0-2: the upper or left half's, 6-8: the other's).</summary>
    private readonly record struct Cut(int Room, Facing Side, int Place);

    /// <summary>A look: a room with a plain quarter (its first), one its objects are drawn as in, and where its doors are.</summary>
    private sealed record Set(int Plain, int Things, Cut[] Open, Cut[] Key, Cut[] Shut);

    private static Cut U(int room, int place) => new(room, Facing.Up, place);
    private static Cut D(int room, int place) => new(room, Facing.Down, place);
    private static Cut L(int room, int place) => new(room, Facing.Left, place);
    private static Cut R(int room, int place) => new(room, Facing.Right, place);

    // Where a side has no door of a kind in that palace, the opposite one's is turned around.
    private static readonly Set s_east = new(0xC8, 0xC9, new[] { U(0xC9, 6), R(0xB8, 6) }, new[] { D(0x99, 7), L(0xBA, 0) }, new[] { U(0xBA, 0), D(0xC8, 8), L(0xDA, 2), R(0xD9, 8) }),
        s_ice = new(0xDE, 0x1E, new[] { U(0x7F, 6), L(0xAF, 0), R(0xAE, 6) }, new[] { U(0x4E, 0), D(0x3E, 6), L(0x5F, 2), R(0xBE, 8) }, new[] { U(0x3E, 8), D(0xBE, 8), L(0x0E, 8) }),
        s_mire = new(0x90, 0x97, new[] { U(0x97, 6), D(0xB1, 8), L(0x92, 2), R(0x91, 8) }, new[] { U(0x93, 8), D(0xA1, 8), L(0xC3, 0) }, new[] { U(0xD2, 2), L(0xDA, 2) }),
        s_desert = new(0x33, 0x63, new[] { D(0x63, 0) }, new[] { D(0x43, 8) }, new[] { U(0x63, 6), D(0x33, 6) }),
        s_town = new(0xAB, 0xBC, new[] { U(0xBC, 6), D(0xAB, 6), L(0xBC, 2), R(0xBB, 8) }, new[] { D(0xBC, 8), L(0xBC, 8) }, new[] { D(0xAC, 8), L(0xBC, 6) }),
        s_skull = new(0x57, 0x57, new[] { U(0x67, 2), D(0x57, 8), L(0x56, 8), R(0x56, 8) }, new[] { U(0x56, 6), D(0x49, 6), R(0x57, 8), L(0x58, 2) }, new[] { L(0x68, 2) }),
        s_dark = new(0x5A, 0x1A, new[] { U(0x4A, 7), D(0x1B, 6), L(0x1A, 6) }, new[] { U(0x1A, 8), D(0x1A, 6), L(0x1A, 0), R(0x19, 6) }, new[] { U(0x4A, 6), D(0x5A, 8) }),
        s_rock = new(0xA4, 0xC6, new[] { U(0x24, 0), D(0x04, 6), L(0x24, 2), R(0x13, 6) }, new[] { U(0xC6, 0), L(0xC5, 2), R(0x13, 8) }, new[] { U(0xC7, 0), D(0xA4, 6) }),
        s_tower = new(0x8D, 0x8D, new[] { U(0x9C, 0), D(0x8B, 6), L(0x8D, 0), R(0x9B, 8) }, new[] { U(0x7D, 6), L(0x8B, 8), R(0x7B, 6) }, new[] { D(0x7B, 6), R(0x9C, 8) }),
        s_cave = new(0x114, 0x114, new[] { D(0x114, 6) }, Array.Empty<Cut>(), Array.Empty<Cut>());

    private static readonly Dictionary<int, Palace> s_made = new();
    /// <summary>A level's; 0: the caves'.</summary>
    public static Palace Of(int level) => s_made.TryGetValue(level, out var p) ? p : s_made[level] = new Palace(level switch { 0 => s_cave, 2 => s_ice, 3 => s_mire, 4 => s_desert, 5 => s_town, 6 => s_skull, 7 => s_dark, 8 => s_rock, 9 => s_tower, _ => s_east });

    private enum Face { None, Open, Key, Shut, Hole }

    private readonly Dictionary<int, uint[]> _rooms = new();                  // 512 x 512
    private readonly Dictionary<(Face, Facing), uint[]> _doors = new();
    private readonly uint[] _walls = new uint[W * H], _block, _stairs, _water, _statue, _ladder, _lamp;

    private Palace(Set set)
    {
        const int T = 8;
        var plain = Room(set.Plain);
        // the walls: four corners, and between them the same four tiles again and again
        for (int ty = 0; ty < H / T; ty++)
            for (int tx = 0; tx < W / T; tx++)
            {
                int sx = tx < 4 ? 2 + tx : tx >= 28 ? tx - 28 + 26 : 8 + (tx & 3), sy = ty < 4 ? 4 + ty : ty >= 18 ? ty - 18 + 26 : 8 + (ty & 3);
                Copy(plain, 512, sx * T, sy * T, _walls, W, tx * T, ty * T, T, T);
            }
        foreach (var (face, cuts) in new[] { (Face.Open, set.Open), (Face.Key, set.Key), (Face.Shut, set.Shut) })
        {
            foreach (var c in cuts)
            {
                int along = c.Place % 3 * 16 + 14;
                bool far = c.Place >= 6;
                var (x, y, w, h) = c.Side switch
                {
                    Facing.Up => (along, far ? 36 : 4, 4, 3), Facing.Down => (along, far ? 59 : 27, 4, 3),
                    Facing.Left => (far ? 34 : 2, along + 1, 3, 4), _ => (far ? 59 : 27, along + 1, 3, 4)
                };
                var px = new uint[w * h * T * T];
                Copy(Room(c.Room), 512, x * T, y * T, px, w * T, 0, 0, w * T, h * T);
                _doors[(face, c.Side)] = px;
            }
            for (int again = 0; again < 2; again++)
            foreach (var side in new[] { Facing.Up, Facing.Down, Facing.Left, Facing.Right })
            {
                // (none on either side: one of the others', laid over)
                var turned = side switch { Facing.Up => Facing.Left, Facing.Left => Facing.Up, Facing.Down => Facing.Right, _ => Facing.Down };
                if (again == 1 && !_doors.ContainsKey((face, side)) && _doors.TryGetValue((face, turned), out var lying)) _doors[(face, side)] = Laid(lying, turned is Facing.Up or Facing.Down ? 32 : 24);
                var other = side switch { Facing.Up => Facing.Down, Facing.Down => Facing.Up, Facing.Left => Facing.Right, _ => Facing.Left };
                if (!_doors.ContainsKey((face, side)) && _doors.TryGetValue((face, other), out var px)) _doors[(face, side)] = side is Facing.Up or Facing.Down ? Upside(px, 32) : Mirrored(px, 24);
            }
        }
        _block = Thing(set.Things, 0x89, 0, 0, 16, 16);
        _statue = Thing(set.Things, 0x38, 0, 0, 16, 24);
        _stairs = Steps(_block);
        _ladder = Part(Game.Graphics.Object((RoomId)set.Things, (RoomSingleObject)0x2D), 8, 0, 16, 32);
        _lamp = Thing(set.Things, 0x3D, 0, 0, 16, 32);
        _water = new uint[32 * 32];
        Copy(Room(0x16), 512, 16 * T, 48 * T, _water, 32, 0, 0, 32, 32);
        _rooms.Clear();
    }

    private uint[] Room(int id) => _rooms.TryGetValue(id, out var px) ? px : _rooms[id] = Game.Graphics.RoomPicture((RoomId)id, 0, 0, 64, 64).GetPixels();

    private static uint[] Thing(int room, int id, int x, int y, int w, int h) => Part(Game.Graphics.Object((RoomId)room, (RoomObjectId)id), x, y, w, h);

    private static uint[] Part(RoomObjectPicture o, int x, int y, int w, int h)
    {
        var px = new uint[w * h];
        for (int row = 0; row < h; row++)
            for (int col = 0; col < w; col++)
                if (y + row < o.H * 8 && x + col < o.W * 8) px[row * w + col] = o.Rgba[(y + row) * o.W * 8 + x + col];
        return px;
    }

    private static void Copy(uint[] from, int fw, int fx, int fy, uint[] to, int tw, int tx, int ty, int w, int h)
    {
        for (int row = 0; row < h; row++) Array.Copy(from, (fy + row) * fw + fx, to, (ty + row) * tw + tx, w);
    }

    private static uint[] Mirrored(uint[] px, int w)
    {
        var to = new uint[px.Length];
        for (int i = 0; i < px.Length; i++) to[i / w * w + w - 1 - i % w] = px[i];
        return to;
    }

    private static uint[] Upside(uint[] px, int w)
    {
        var to = new uint[px.Length];
        for (int row = 0; row < px.Length / w; row++) Array.Copy(px, row * w, to, px.Length - (row + 1) * w, w);
        return to;
    }

    // Its rows made columns.
    private static uint[] Laid(uint[] px, int w)
    {
        int h = px.Length / w;
        var to = new uint[px.Length];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) to[x * h + y] = px[y * w + x];
        return to;
    }

    private static uint Dark(uint c, int percent) => 0xFF000000 | (uint)((c >> 16 & 255) * percent / 100) << 16 | (uint)((c >> 8 & 255) * percent / 100) << 8 | (uint)((c & 255) * percent / 100);

    // ---- A room

    /// <summary>A dungeon's room (256 x 176): its squares as they are now, its doors open or not.</summary>
    public uint[] Draw(byte[] map, DungeonRoom room, Func<Facing, bool> isOpen)
    {
        var px = (uint[])_walls.Clone();
        foreach (var side in new[] { Facing.Up, Facing.Down, Facing.Left, Facing.Right })
        {
            bool open = isOpen(side);
            Doorway(px, side, room.DoorOn(side) switch
            {
                Door.Open => Face.Open, Door.Locked or Door.LockedToo => open ? Face.Open : Face.Key,
                Door.Shutter => open ? Face.Open : Face.Shut, Door.Bombable => open ? Face.Hole : Face.None, _ => Face.None
            });
        }
        for (int row = 2; row < 9; row++)
            for (int col = 2; col < 14; col++) Square(px, col, row, map[row * 2 * RomReader.TilesW + col * 2], map);
        return px;
    }

    private void Square(uint[] px, int col, int row, int what, byte[] map)
    {
        int x = col * 16, y = row * 16;
        switch (what)
        {
            case 0xB0: Put(px, x, y, _block, 16); break;
            case 0x70: Put(px, x, y, _stairs, 16); break;
            case 0x94: Shade(px, x, y + 12); Put(px, x, y - 8, _statue, 16); break;
            case 0xB4: Shade(px, x, y + 12); Put(px, x, y - 8, Mirrored(_statue, 16), 16); break;
            case 0x68: for (int i = 0; i < 256; i++) { ref uint c = ref px[(y + i / 16) * W + x + i % 16]; c = Dotted(x + i % 16, y + i / 16, c); } break;
            case 0xF4:
                bool shore = row == 2 || map[(row * 2 - 1) * RomReader.TilesW + col * 2] != 0xF4;
                for (int i = 0; i < 256; i++)
                {
                    uint c = _water[(y + i / 16 & 31) * 32 + (x + i % 16 & 31)];
                    px[(y + i / 16) * W + x + i % 16] = shore && i < 16 * 4 ? Dark(c, 35 + i / 16 * 12) : c;
                }
                break;
        }
    }

    // Sand on the floor: grains over it.
    private static uint Dotted(int x, int y, uint floor)
    {
        uint n = (uint)(x * 374761393 + y * 668265263);
        n = (n ^ n >> 13) * 1274126177;
        n = (n ^ n >> 16) % 16;
        uint Mix(uint a, uint b) => (a + b) / 2;
        (uint r, uint g, uint b) sand = n == 0 ? (232u, 208u, 144u) : n < 3 ? (120u, 96u, 56u) : (176u, 152u, 96u);
        return 0xFF000000 | Mix(floor >> 16 & 255, sand.b) << 16 | Mix(floor >> 8 & 255, sand.g) << 8 | Mix(floor & 255, sand.r);
    }

    private static void Shade(uint[] px, int x, int y)
    {
        for (int row = 0; row < 4; row++) for (int col = 0; col < 16; col++) { ref uint c = ref px[(y + row) * W + x + col]; c = Dark(c, 60); }
    }

    private void Doorway(uint[] px, Facing side, Face face)
    {
        if (face == Face.None) return;
        if (face == Face.Hole) { Hole(px, side); return; }
        if (!_doors.TryGetValue((face, side), out var door)) return;
        var (x, y, w) = side switch { Facing.Up => (112, 0, 32), Facing.Down => (112, H - 24, 32), Facing.Left => (0, 72, 24), _ => (W - 24, 72, 24) };
        Put(px, x, y, door, w);
    }

    // What a bomb leaves: a ragged hole through the wall, broken stone around it.
    private static void Hole(uint[] px, Facing side)
    {
        int[] ragged = { 0, 1, -1, 2, 0, -2, 1, 0, 2, -1, 0, 1, -2, 1, 0, -1 };
        for (int deep = 4; deep < 32; deep++)
            for (int across = -20; across < 20; across++)
            {
                var (x, y) = side switch { Facing.Up => (128 + across, 31 - deep + 4), Facing.Down => (128 + across, H - 32 + deep - 4), Facing.Left => (31 - deep + 4, 88 + across), _ => (W - 32 + deep - 4, 88 + across) };
                double half = 13 * Math.Sqrt(Math.Max(0, 1 - Math.Pow((deep - 4) / 24.0, 4))) + ragged[(deep * 3 + (across < 0 ? 7 : 0)) / 2 & 15], far = Math.Abs(across + 0.5);
                ref uint c = ref px[y * W + x];
                if (far < half) c = deep < 12 ? 0xFF282020 : 0xFF000000;
                else if (far < half + 2) c = Dark(c, 45);
                else if (far < half + 3) c = Dark(c, 75);
            }
    }

    private static void Put(uint[] px, int x, int y, uint[] what, int w)
    {
        for (int i = 0; i < what.Length; i++)
            if (what[i] >> 24 != 0 && y + i / w is >= 0 and < H) px[(y + i / w) * W + x + i % w] = what[i];
    }

    // Down into the dark, in the colors of its blocks.
    private static uint[] Steps(uint[] block)
    {
        uint light = block[8 * 16 + 8];
        var px = new uint[256];
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
                px[y * 16 + x] = x is 0 or 15 || y == 0 ? Dark(light, 90) : x is 1 or 14 || y == 1 ? Dark(light, 25) : (y - 2) % 4 == 3 ? 0xFF101010 : Dark(light, (y - 2) % 4 == 0 ? 95 - y * 5 : 70 - y * 4);
        return px;
    }

    /// <summary>A statue (16 x 24), looking to the right or the left.</summary>
    public uint[] Statue(bool left) => left ? Mirrored(_statue, 16) : _statue;

    /// <summary>A light on its stand (16 x 32).</summary>
    public uint[] Lamp => _lamp;

    /// <summary>A square of the bare floor.</summary>
    public uint[] Floor
    {
        get
        {
            var px = new uint[256];
            Copy(_walls, W, 64, 64, px, 16, 0, 0, 16, 16);
            return px;
        }
    }

    /// <summary>A cellar, seen from its side (256 x 176): the file's squares.</summary>
    public uint[] DrawCellar(byte[] map)
    {
        var px = new uint[W * H];
        int At(int x, int y) => map[Math.Clamp(y, 0, RomReader.TilesH - 1) * RomReader.TilesW + Math.Clamp(x, 0, RomReader.TilesW - 1)];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int what = At(x / 8, y / 8);
                bool top = y < 16;
                uint c = 0xFF000000;
                if (what == 0xFA)
                {
                    c = Dark(_block[(y & 15) * 16 + (x & 15)], 62);
                    if (At(x / 8, (y - 4) / 8) != 0xFA && y >= 20) c = Dark(_block[(y & 15) * 16 + (x & 15)], 100);     // the edge walked on
                }
                else if (!top && _walls[(64 + (y & 31)) * W + 64 + (x & 31)] is var floor) c = Dark(floor, 22);
                if (what == 0x6F || top && what == 0x24)
                {
                    uint l = _ladder[(y & 31) * 16 + (x & 15)];
                    if (l >> 24 != 0) c = l;
                }
                px[y * W + x] = c;
            }
        return px;
    }

    /// <summary>The block Link pushes (16 x 16).</summary>
    public uint[] Block => _block;
    public uint[] Stairs => _stairs;

    /// <summary>A cave (256 x 176): the same walls everywhere, its way out at the bottom.</summary>
    public uint[] DrawCave()
    {
        var px = (uint[])_walls.Clone();
        Doorway(px, Facing.Down, Face.Open);
        return px;
    }
}
