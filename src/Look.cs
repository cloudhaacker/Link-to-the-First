using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// The other look of the land: the map stays the cartridge's, square for square, drawn with the tiles of Triforge's own game,
/// from the player's own data. A square that one of that game's tiles shows as it is, is that tile (so its water is
/// real water, with all its effects); the others are drawn here: cliffs from the distance to their foot, ground that meets another.
/// </summary>
public sealed class Look
{
    private const int W = RomReader.Across * 16, H = RomReader.Down * 11, PW = W * 16, PH = H * 16;
    private const AreaId Home = AreaId.LinksHouse, Graves = (AreaId)0x14, Desert = (AreaId)0x30, Woods = (AreaId)0x00, Palace = (AreaId)0x1E, Falls = (AreaId)0x0F;
    private const int Far = 200;

    private enum Is : byte { Ground, Water, Rock, Tree, Boulder, Grave, Statue, Sand, Fall, Stairs, Bridge, Cave, DeadTree, Face, Black, Down }
    private enum Land : byte { Grass, Olive, Sand }

    private readonly RomReader _rom;
    private readonly byte[] _squares = new byte[W * H], _first;     // as they are now, as the file has them
    private readonly Is[] _is = new Is[W * H];
    private readonly byte[] _rim = new byte[128], _middle = new byte[128];
    private byte[] _south, _north, _west, _east;     // how far each pixel of a rock is from what is not rock
    private readonly Dictionary<(AreaId, int), uint[]> _tiles = new();
    private readonly Dictionary<int, (uint[] Px, int W)> _parts = new();   // square -> what stands there, larger than a square
    private uint _green, _greenDark, _olive, _oliveDark, _sand;
    private uint[][] _cliffs;

    /// <summary>A screen's squares changed: read again. (Rock stays rock: only its way in shows.)</summary>
    public void Refresh(int s)
    {
        var q = _rom.SquaresOf(s);
        for (int i = 0; i < q.Length; i++) _squares[(s / 16 * 11 + i / 16) * W + s % 16 * 16 + i % 16] = q[i];
        for (int i = 0; i < q.Length; i++) { int x = s % 16 * 16 + i % 16, y = s / 16 * 11 + i / 16; _is[y * W + x] = What(x, y); }
        _parts.Clear();
        _large.Clear();
        _trees.Clear();
        Parts();
    }

    public Look(RomReader rom)
    {
        _rom = rom;
        for (int s = 0; s < 128; s++)
        {
            var q = rom.SquaresOf(s);
            (int rim, int middle) = rom.ColorsOf(s);
            (_rim[s], _middle[s]) = ((byte)rim, (byte)middle);
            for (int i = 0; i < q.Length; i++) _squares[(s / 16 * 11 + i / 16) * W + s % 16 * 16 + i % 16] = q[i];
        }
        _first = (byte[])_squares.Clone();
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                _is[y * W + x] = What(x, y);
        Measure();
        Colors();
        Parts();
    }

    /// <summary>The game's tile that shows a square by itself, or -1: its picture is needed.</summary>
    public int TileOf(int x, int y)
    {
        if (_parts.ContainsKey(y * W + x)) return -1;
        var ground = LandAt(x, y);
        int luck = Luck(x, y);
        switch (_is[y * W + x])
        {
            case Is.Water: return WaterTile(x, y);
            case Is.Ground when Alone(x, y):
                return ground == Land.Grass ? luck switch { < 6 => 53, < 10 => 113, < 12 => 226, < 13 => 225, _ => 52 }
                    : ground == Land.Olive ? luck switch { < 7 => 748, < 13 => 749, _ => 742 } : -1;
            // (trees and boulders are pictures: the game's own tiles would let the sword cut them and Link lift them,
            // with the way still closed after)
        }
        return -1;
    }

    /// <summary>A square is another than the file has: the game's tile there, laid with the land, does not show it.</summary>
    public bool IsChanged(int x, int y) => _squares[y * W + x] != _first[y * W + x];

    /// <summary>What lies under a square's picture: water stays water.</summary>
    public int Under(int x, int y) => _is[y * W + x] is Is.Fall ? 717 : LandAt(x, y) == Land.Grass ? 52 : 742;

    /// <summary>A screen's picture: only what TileOf leaves out needs it.</summary>
    public uint[] Draw(int screen)
    {
        var px = new uint[RomReader.ScreenW * RomReader.ScreenH];
        int left = screen % 16 * 16, top = screen / 16 * 11;
        for (int y = 0; y < 11; y++)
            for (int x = 0; x < 16; x++)
                Square(px, x * 16, y * 16, left + x, top + y);
        for (int y = -2; y < 13; y++)                    // the large things, those of the next screens' edges too
            for (int x = -3; x < 19; x++)
                if (left + x >= 0 && top + y >= 0 && left + x < W && top + y < H && _large.TryGetValue((top + y) * W + left + x, out var part))
                    Put(px, x * 16 + part.DX, y * 16 + part.DY, part.Px, part.W, LandAt(left + x, top + y));
        return px;
    }

    // ---- What is on each square

    private int At(int x, int y) => _squares[Math.Clamp(y, 0, H - 1) * W + Math.Clamp(x, 0, W - 1)];
    private Is IsAt(int x, int y) => _is[Math.Clamp(y, 0, H - 1) * W + Math.Clamp(x, 0, W - 1)];
    private static bool Wall(int q) => q is 0x1A or 0x1B or 0x27 or >= 0x32 and <= 0x35;
    private static bool Wet(int q) => q is >= 0x05 and <= 0x09 or >= 0x15 and <= 0x18 or >= 0x2E and <= 0x31;
    /// <summary>A square of water, by the file's number.</summary>
    public static bool IsWet(int q) => Wet(q);
    /// <summary>A cliff or a tree, taller than Link (a square of the land): not water, a rock, a bush, a grave or a statue.</summary>
    public bool IsTall(int x, int y) => _trees.Contains(y * W + x) || IsAt(x, y) is Is.Rock or Is.Fall or Is.Cave or Is.Face or Is.DeadTree;
    private static bool Leaves(int q) => q is 0x19 or 0x28;

    private Is What(int x, int y)
    {
        int q = At(x, y);
        if (Wet(q)) return Is.Water;
        if (Wall(q)) return Is.Rock;
        switch (q)
        {
            case 0x0F or 0x36: return Is.Fall;
            case 0x13 or 0x26: return Is.Boulder;
            case 0x14 or 0x29: return Is.Grave;
            case 0x19 or 0x28: return Is.Tree;
            case 0x2C: return Is.Statue;
            case 0x37: return Is.Sand;
            case 0x0A or 0x0B: return Wall(At(x - 1, y)) || Wall(At(x + 1, y)) ? Is.Stairs : Is.Bridge;
            case 0x0C when At(x - 1, y) is not (0x1F or 0x24) && (Wall(At(x - 1, y)) || Wall(At(x + 1, y)) || Wall(At(x, y - 1))): return Is.Cave;
            case 0x0C: return Is.Black;
            case 0x12: return Is.Down;
            case >= 0x1C and <= 0x20: return Is.DeadTree;
            case >= 0x21 and <= 0x25 or 0x2D: return Is.Face;
        }
        return Is.Ground;
    }

    private Land LandAt(int x, int y)
    {
        x = Math.Clamp(x, 0, W - 1);
        y = Math.Clamp(y, 0, H - 1);
        return _squares[y * W + x] == 0x37 ? Land.Sand : _rim[y / 11 * 16 + x / 16] == 2 ? Land.Grass : Land.Olive;
    }

    private bool Alone(int x, int y)
    {
        var land = LandAt(x, y);
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (LandAt(x + dx, y + dy) != land) return false;
        return true;
    }

    private static int Luck(int x, int y)
    {
        uint n = (uint)(x * 374761393 + y * 668265263);
        n = (n ^ n >> 13) * 1274126177;
        return (int)((n ^ n >> 16) % 100);
    }

    private int WaterTile(int x, int y)
    {
        bool Dry(int dx, int dy) => IsAt(x + dx, y + dy) is not (Is.Water or Is.Fall or Is.Bridge);
        bool n = Dry(0, -1), s = Dry(0, 1), w = Dry(-1, 0), e = Dry(1, 0);
        if (n && w) return 721;
        if (n && e) return 724;
        if (s && w) return 760;
        if (s && e) return 767;
        if (n) return 732;
        if (w) return 709;
        if (e) return 718;
        if (s) return 805;
        return Luck(x, y) switch { < 5 => 726, < 10 => 740, _ => 717 };
    }

    // ---- Rock: how far each of its pixels is from its foot, its back and its sides

    private bool Rocky(int px, int py)
    {
        int x = px >> 4, y = py >> 4, ix = px & 15, iy = py & 15;
        var what = _is[y * W + x];
        if (what is Is.Stairs or Is.Cave) return true;
        if (what != Is.Rock) return false;
        switch (_squares[y * W + x])
        {
            case 0x35: return ix + iy < 16;
            case 0x34: return 15 - ix + iy < 16;
            case 0x33: return ix + 15 - iy < 16;
            case 0x32: return 15 - ix + 15 - iy < 16;
        }
        // its corners rounded
        int cx = ix < 8 ? ix : 15 - ix, cy = iy < 8 ? iy : 15 - iy, sx = ix < 8 ? -1 : 1, sy = iy < 8 ? -1 : 1;
        if (cx + cy >= 6) return true;
        return Solid(x + sx, y) || Solid(x, y + sy);
        bool Solid(int a, int b) => a < 0 || b < 0 || a >= W || b >= H || IsAt(a, b) is Is.Rock or Is.Stairs or Is.Cave;
    }

    private void Measure()
    {
        var rock = new bool[PW * PH];
        for (int y = 0; y < PH; y++) for (int x = 0; x < PW; x++) rock[y * PW + x] = Rocky(x, y);
        (_south, _north, _west, _east) = (new byte[PW * PH], new byte[PW * PH], new byte[PW * PH], new byte[PW * PH]);
        for (int x = 0; x < PW; x++)
        {
            for (int y = 0, d = Far; y < PH; y++) _north[y * PW + x] = (byte)(d = rock[y * PW + x] ? Math.Min(d + 1, Far) : 0);
            for (int y = PH - 1, d = Far; y >= 0; y--) _south[y * PW + x] = (byte)(d = rock[y * PW + x] ? Math.Min(d + 1, Far) : 0);
        }
        for (int y = 0; y < PH; y++)
        {
            for (int x = 0, d = Far; x < PW; x++) _west[y * PW + x] = (byte)(d = rock[y * PW + x] ? Math.Min(d + 1, Far) : 0);
            for (int x = PW - 1, d = Far; x >= 0; x--) _east[y * PW + x] = (byte)(d = rock[y * PW + x] ? Math.Min(d + 1, Far) : 0);
        }
    }

    // ---- Colors and pieces

    private uint[] Tile(AreaId area, int tile) =>
        _tiles.TryGetValue((area, tile), out var px) ? px : _tiles[(area, tile)] = Game.Graphics.TilePixels(area, tile, false);

    private void Colors()
    {
        static (uint, uint) Two(uint[] px)
        {
            var by = px.GroupBy(c => c).OrderByDescending(g => g.Count()).Select(g => g.Key).ToArray();
            return (by[0], by.Length > 1 ? by[1] : by[0]);
        }
        (_green, _greenDark) = Two(Tile(Home, 53));
        (_olive, _oliveDark) = Two(Tile(Home, 748));
        _sand = Two(Tile(Desert, 1767)).Item1;
        // the cliffs' tiles: foot side in rows from the top; back, left and right sides
        int[][] tops = { new[] { 364, 1312, 227, 350, 737, 301, 741, 1333, 305 }, new[] { 209, 1312, 227, 350, 357, 206, 197, 540, 362 } };
        _cliffs = new uint[tops.Length][];
        for (int k = 0; k < tops.Length; k++)
        {
            _cliffs[k] = new uint[tops[k].Length * 256];
            for (int i = 0; i < tops[k].Length; i++) Tile(Home, tops[k][i]).CopyTo(_cliffs[k], i * 256);
        }
    }

    // A color of the ground in a tile, turned to the one of the land it is put on.
    private uint OnLand(uint c, Land land, uint ground)
    {
        if (c == _green || c == _olive || c == _sand && land == Land.Sand) return ground;
        if (c == _greenDark || c == _oliveDark) return land == Land.Grass ? _greenDark : _oliveDark;
        return c;
    }

    private static uint Grey(uint c)
    {
        uint r = c & 255, g = c >> 8 & 255, b = c >> 16 & 255, l = (r * 3 + g * 5 + b * 2) / 10;
        uint Mix(uint v, uint add) => Math.Min(255, (v + l * 5) / 6 * 11 / 10 + add);
        return 0xFF000000 | Mix(b, 12) << 16 | Mix(g, 6) << 8 | Mix(r, 2);
    }

    // The ground at a pixel of the world: two lands meet in a wavy line.
    private uint Ground(int px, int py)
    {
        var land = Wavy(px, py);
        if (land == Land.Grass)
        {
            if (Wavy(px + 2, py) != land || Wavy(px - 2, py) != land || Wavy(px, py + 2) != land || Wavy(px, py - 2) != land) return _greenDark;
            return _green;
        }
        if (land == Land.Sand) return Tile(Desert, 1767)[(py & 15) * 16 + (px & 15)];
        return _olive;
    }

    private static int Wave(int v) => Math.Abs((v & 15) - 8) / 2 + Math.Abs((v + 5 & 31) - 16) / 4 - 4;

    private Land Wavy(int px, int py)
    {
        return LandAt(Math.Clamp(px + Wave(py), 0, PW - 1) >> 4, Math.Clamp(py + Wave(px), 0, PH - 1) >> 4);
    }

    // ---- Drawing

    private void Square(uint[] to, int tx, int ty, int x, int y)
    {
        int tile = TileOf(x, y);
        var land = LandAt(x, y);
        var what = _is[y * W + x];
        uint[] on = tile >= 0 ? Tile(Home, tile) : what switch
        {
            Is.Tree => Tile(Home, 54),
            Is.Boulder => Tile(Home, 527),
            Is.Grave => Tile(Home, 883),
            Is.Statue => Statue(),
            Is.Down => Steps(),
            Is.Fall => Tile(Falls, IsAt(x, y - 1) != Is.Fall ? 787 : IsAt(x, y + 1) != Is.Fall ? 797 : 695),
            Is.Bridge => Planks(x, y),
            _ => null,
        };
        bool rock = what is Is.Rock or Is.Stairs or Is.Cave;
        for (int iy = 0; iy < 16; iy++)
            for (int ix = 0; ix < 16; ix++)
            {
                int px = x * 16 + ix, py = y * 16 + iy;
                uint c = rock ? Cliff(px, py) : tile >= 0 || what is Is.Fall or Is.Bridge ? on[iy * 16 + ix] : Ground(px, py);
                if (!rock && tile < 0 && on != null && what is not (Is.Fall or Is.Bridge)) c = OnLand(on[iy * 16 + ix], land, c);
                if (what == Is.Stairs) c = Stair(ix, iy, c);
                if (what == Is.Black) c = 0xFF181818;
                to[(ty + iy) * RomReader.ScreenW + tx + ix] = c;
            }
    }

    private uint Cliff(int px, int py)
    {
        int at = py * PW + px, s = _south[at], n = _north[at], w = _west[at], e = _east[at];
        if (s == 0) return Ground(px, py);
        int screen = Math.Clamp(py + Wave(px), 0, PH - 1) / 176 * 16 + Math.Clamp(px + Wave(py), 0, PW - 1) / 256;
        bool grass = _rim[screen] == 2, grey = _rim[screen] == 0;
        var land = LandAt(px >> 4, py >> 4);
        var set = _cliffs[grass ? 0 : 1];
        int tall = s + n - 1, wide = w + e - 1;
        int hs = Math.Clamp(tall * 2 / 3, 1, 32), hn = Math.Min(grass ? 20 : 16, Math.Max(4, tall - hs));
        int side = Math.Min(grass ? 26 : 24, wide / 2 + 1);
        // the nearest edge, each measured in its own slope's depth: slopes meet in a corner's diagonal by themselves
        float fs = (float)s / hs, fn = (float)n / hn, fw = (float)w / side, fe = (float)e / side, least = Math.Min(Math.Min(fs, fn), Math.Min(fw, fe));
        int ix = px & 15, iy = py & 15;
        uint c;
        if (least > 1)
        {
            // where the rock turns around a corner of the ground: the farther of the two edges goes on around it
            int across = 0, along = 0, way = 0;
            float best = 1.001f;
            for (int k = 1; k <= side; k++)
            {
                for (int m = 0; m < 4; m++)
                {
                    int x = (m & 1) == 0 ? px - k : px + k;
                    if (x < 0 || x >= PW) continue;
                    int j = (m & 2) == 0 ? _north[py * PW + x] : _south[py * PW + x], deep = (m & 2) == 0 ? hn : hs;
                    if (j == 0 || j > deep) continue;
                    int next = py * PW + ((m & 1) == 0 ? x + 1 : x - 1);   // a square corner only: a slope's edge is near on every column
                    if (((m & 2) == 0 ? _north[next] : _south[next]) < j + 8) continue;
                    float f = Math.Max((float)k / side, (float)j / deep);
                    if (f < best) (best, across, along, way) = (f, k, j, m + 1);
                }
            }
            if (way != 0)
            {
                way--;
                bool up = (way & 2) == 0, left = (way & 1) == 0;
                least = best;
                (fs, fn, fw, fe) = (9, 9, 9, 9);
                if ((float)along / (up ? hn : hs) > (float)across / side) { if (up) (fn, n) = (best, along); else (fs, s) = (best, along); }
                else if (left) (fw, w) = (best, across);
                else (fe, e) = (best, across);
            }
        }
        if (least > 1) c = grass ? _green : Top(px, py);
        else if (fs == least)
        {
            int row = s <= 16 ? 48 - s : 32 - s;                     // its foot, and its lip above
            c = set[row * 16 + ix];
        }
        else if (fn == least)
        {
            int row = 8 + n - 1;                                     // half of the first tile is the ground behind
            c = set[(3 * 16 + row) * 16 + ix];
        }
        else if (fw == least) c = Sideways(set, 5, w - 1, iy);
        else c = Sideways(set, 7, 32 - e, iy);
        c = OnLand(c, grass ? Land.Grass : land, least > 1 || grass ? (grass ? _green : c) : Ground(px, py));
        return grey ? Grey(c) : c;

        static uint Sideways(uint[] set, int first, int col, int row) => set[((first + col / 16) * 16 + row) * 16 + col % 16];
    }

    private uint Top(int px, int py)
    {
        int luck = Luck(px >> 4, py >> 4);
        return Tile(Home, luck < 4 ? 170 : luck < 8 ? 171 : luck < 11 ? 901 : 198)[(py & 15) * 16 + (px & 15)];
    }

    // Wooden steps, as wide as a square: the ends of the game's, which are two wide.
    private uint Stair(int ix, int iy, uint under)
    {
        uint c = Tile(Home, ix < 8 ? 388 : 389)[iy * 16 + ix];
        return c;
    }

    private uint[] Planks(int x, int y)
    {
        bool across = IsAt(x - 1, y) is not (Is.Water or Is.Fall) || IsAt(x + 1, y) is not (Is.Water or Is.Fall);
        if (IsAt(x, y - 1) is not (Is.Water or Is.Fall) && IsAt(x, y + 1) is not (Is.Water or Is.Fall)) across = false;
        var px = new uint[256];
        for (int iy = 0; iy < 16; iy++)
            for (int ix = 0; ix < 16; ix++)
                px[iy * 16 + ix] = across ? Stair(iy, ix, 0) : Stair(ix, iy, 0);
        return px;
    }

    private uint[] _statue;
    private uint[] Statue()
    {
        if (_statue != null) return _statue;
        uint[] head = Tile(Graves, 890), foot = Tile(Graves, 895);
        _statue = new uint[256];
        Array.Copy(head, 0, _statue, 0, 10 * 16);
        Array.Copy(foot, 10 * 16, _statue, 10 * 16, 6 * 16);
        return _statue;
    }

    // ---- What takes several squares: pairs of trees, dead trees, faces of stone, ways into the rock

    private readonly Dictionary<int, (uint[] Px, int W, int DX, int DY)> _large = new();
    private readonly HashSet<int> _trees = new();                         // the squares of whole trees: a bush is not one

    private void Parts()
    {
        var grouped = new bool[W * H];
        uint[] tree = Block(Woods, 2, 140, 141, 150, 151), stump = Block(Home, 2, 142, 143, 152, 153);
        uint[] hollow = Block(Woods, 3, 94, 86, 95, 97, 98, 99), owl = Block(Palace, 2, 1446, 1447, 1448, 1449);
        uint[] mouth = Opening();
        var stone = Block(Desert, 4, 1727, 1728, 1729, 1730, 1735, 1736, 1737, 1738, 1743, 1744, 1745, 1746);
        for (int i = 0; i < hollow.Length; i++)          // the leaves on both sides of it: ground
            if ((hollow[i] >> 8 & 255) > (hollow[i] & 255)) hollow[i] = _green;
        for (int i = 0; i < stump.Length; i++)
            if (stump[i] != _green && (stump[i] >> 8 & 255) > (stump[i] & 255)) stump[i] = _greenDark;
        var face = new uint[48 * 32];
        for (int y = 0; y < 32; y++) Array.Copy(stone, (y + 16) * 64 + 8, face, y * 48, 48);
        for (int y = 0; y < 6; y++)                      // its upper corners cut
            for (int x = 0; x < 6 - y; x++) face[y * 48 + x] = face[y * 48 + 47 - x] = _green;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int q = At(x, y);
                if (q == 0x1C && At(x + 1, y) == 0x1D) Large(x, y, 3, 2, hollow);
                else if (q == 0x1C) Large(x, y, 2, 2, stump);
                else if (q == 0x21 && At(x + 1, y) is 0x22 or 0x2D) Large(x, y, 3, 2, face);
                else if (q == 0x21) Large(x, y, 2, 2, owl);
                else if (_is[y * W + x] == Is.Cave)
                {
                    // the opening is as wide as two squares: over its neighbors where they are rock too
                    _large[y * W + x] = (mouth, 32, -8, -16);
                    for (int dy = -1; dy <= 0; dy++) for (int dx = -1; dx <= 1; dx++) Take(x + dx, y + dy, mouth, 32);
                }
                else if (Free(x, y) && Free(x + 1, y) && Free(x, y + 1) && Free(x + 1, y + 1))
                {
                    // the trees stand as the file has them; one burnt, the three beside it stay as bushes
                    bool whole = Leaves(q) && Leaves(At(x + 1, y)) && Leaves(At(x, y + 1)) && Leaves(At(x + 1, y + 1));
                    foreach (int k in new[] { 0, 1, W, W + 1 }) grouped[y * W + x + k] = true;
                    if (!whole) continue;
                    Large(x, y, 2, 2, tree);
                    foreach (int k in new[] { 0, 1, W, W + 1 }) _trees.Add(y * W + x + k);
                }
            }

        bool Free(int x, int y) => x < W && y < H && Leaves(_first[y * W + x]) && !grouped[y * W + x];
    }

    // The way into a rock: an arch as wide as its square and a rim, lower than a cliff's face, so that it is whole in it
    // wherever the cliff turns beside it. In a picture of two squares, its bottom in the middle.
    private static uint[] Opening()
    {
        static bool Hole(int x, int y)
        {
            if (x is < 7 or > 24 || y < 13) return false;
            int side = x < 16 ? x - 7 : 24 - x, down = y - 13;
            return side + down >= 5 && side * 2 + down >= 6 && side + down * 2 >= 6;
        }
        var to = new uint[32 * 32];
        for (int y = 0; y < 32; y++)
            for (int x = 0; x < 32; x++)
            {
                if (Hole(x, y)) { to[y * 32 + x] = y < 16 || x is 7 or 24 ? 0xFF181818 : 0xFF282828; continue; }
                for (int r = 1; r <= 2 && to[y * 32 + x] == 0; r++)
                    for (int dy = 0; dy <= r; dy++)
                        for (int dx = -r; dx <= r; dx++)
                            if (Math.Abs(dx) + dy <= r + (r == 1 ? 0 : 1) && y + dy < 32 && Hole(x + dx, y + dy)) to[y * 32 + x] = r == 2 ? Dark : Rim;
            }
        return to;
    }

    // Stairs down into the ground.
    private static uint[] Steps()
    {
        var px = new uint[256];
        uint[] step = { 0xFF58A0B0, 0xFF407890, 0xFF305868, 0xFF203848 };
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
                px[y * 16 + x] = x is 0 or 15 || y is 0 or 15 ? Dark : x is 1 or 14 ? Rim : (y - 1) % 4 == 3 ? 0xFF181818 : step[Math.Min(3, (y - 1) / 4)];
        return px;
    }

    private const uint Rim = 0xFF285070, Dark = 0xFF283848;

    private void Take(int x, int y, uint[] px, int w)
    {
        if (x >= 0 && y >= 0 && x < W && y < H) _parts[y * W + x] = (px, w);
    }

    private void Large(int x, int y, int w, int h, uint[] px)
    {
        _large[y * W + x] = (px, w * 16, 0, 0);
        for (int dy = 0; dy < h; dy++) for (int dx = 0; dx < w; dx++) Take(x + dx, y + dy, px, w * 16);
    }

    private uint[] Block(AreaId area, int across, params int[] tiles)
    {
        var px = new uint[tiles.Length * 256];
        for (int i = 0; i < tiles.Length; i++)
            for (int row = 0; row < 16; row++)
                Array.Copy(Tile(area, tiles[i]), row * 16, px, (i / across * 16 + row) * across * 16 + i % across * 16, 16);
        return px;
    }

    // Over the picture, the ground around it left out.
    private void Put(uint[] to, int x, int y, uint[] px, int w, Land land)
    {
        for (int i = 0; i < px.Length; i++)
        {
            int tx = x + i % w, ty = y + i / w;
            if (tx < 0 || ty < 0 || tx >= RomReader.ScreenW || ty >= RomReader.ScreenH) continue;
            ref uint c = ref to[ty * RomReader.ScreenW + tx];
            if (px[i] != 0) c = OnLand(px[i], land, c);
        }
    }
}
