namespace LinkToTheFirst;

/// <summary>
/// Reads the overworld out of the player's own NES cartridge file. Everything shown comes from that file as the game runs:
/// this code holds only where things are in it, never what they are.
/// </summary>
public sealed partial class RomReader
{
    /// <summary>The cartridge's program, for its music.</summary>
    public byte[] Program => _given;

    public const int Across = 16, Down = 8, TilesW = 32, TilesH = 22, ScreenW = 256, ScreenH = 176;

    // Where things are (without the 16-byte header).
    private const int Layouts = 0x15418, Objects = 0x16976, Squares = 0x1697C, Squares4 = 0x169B4, Walkable = 0x1EDEB,
        Columns = 0x19D0F, Attributes = 0x18400, Info = 0x19300, CommonPictures = 0x877F, MiscPictures = 0x8E7F, WorldPictures = 0xC93B;
    private const int LayoutCount = 121, FirstSolid = 0x89;

    // the file as it is; and as the quest played has it
    private readonly byte[] _given;
    private byte[] _rom;

    public int StartScreen => _rom[Info + 0x2F];
    public int StartX => 7;
    public int StartY => Math.Clamp((_rom[Info + 0x28] - 0x40 + 8) / 16, 1, 9);

    private RomReader(byte[] rom) => _rom = _given = rom;

    /// <summary>The file read, or why it cannot be.</summary>
    public static RomReader Open(byte[] file, out string problem)
    {
        problem = null;
        if (file.Length < 16 || file[0] != 'N' || file[1] != 'E' || file[2] != 'S' || file[3] != 0x1A)
            problem = "This is not an NES file (.nes).";
        else if (file.Length != 16 + 0x20000)
            problem = "This NES file is not the size expected (128 KB).";
        if (problem != null) return null;
        var rom = file[16..];
        bool ok = rom[Info] == 0x3F && rom[Info + 1] == 0 && rom[Info + 2] == 0x20 && rom[Info + 0x2F] < 128;
        for (int i = 0, last = 0; i < 16 && ok; i++)
        {
            int p = rom[Columns + 2 * i] | rom[Columns + 2 * i + 1] << 8;
            ok = p > last && p >= 0x8000 && p < 0xC000;
            last = p;
        }
        for (int s = 0; s < 128 && ok; s++)
            ok = (rom[Attributes + 0x180 + s] & 0x7F) < LayoutCount + 7;
        if (ok) return new RomReader(rom);
        problem = "The maps are not where this version should have them: try the original USA version.";
        return null;
    }

    /// <summary>One of the first console's 64 colors, 0xAABBGGRR.</summary>
    public static uint NesColor(int number) => Nes[number & 63];

    /// <summary>What is behind a screen's way in: 1-9 a dungeon, 16 and more a cave, 0 nothing.</summary>
    /// <summary>The sea is heard on a screen of the land.</summary>
    public bool HearsSea(int screen) => (_rom[Attributes + screen] & 4) != 0;
    public int InsideOf(int screen) => _rom[Attributes + 0x80 + screen] >> 2;

    /// <summary>A screen's 8-pixel tiles, row by row.</summary>
    public byte[] Screen(int screen) => Build(Layouts + 16 * (_rom[Attributes + 0x180 + screen] & 0x7F), null, screen);

    /// <summary>The cave's.</summary>
    public byte[] Cave() => Build(Layouts + 16 * LayoutCount);

    /// <summary>A screen's 16-pixel squares (their numbers, 0-63), row by row.</summary>
    public byte[] SquaresOf(int screen)
    {
        var squares = new byte[16 * 11];
        Build(Layouts + 16 * (_rom[Attributes + 0x180 + screen] & 0x7F), squares, screen);
        return squares;
    }

    // Squares that are others while playing (a secret opened, a statue gone).
    private readonly Dictionary<(int Screen, int X, int Y), byte> _changes = new();
    private readonly byte[][] _squaresNow = new byte[128][];

    public void Change(int screen, int x, int y, byte square)
    {
        if (x is < 0 or > 15 || y is < 0 or > 10) return;
        _changes[(screen, x, y)] = square;
        _squaresNow[screen] = null;
    }

    /// <summary>A screen's squares as the file has them.</summary>
    public void Restore(int screen)
    {
        foreach (var k in _changes.Keys.Where(k => k.Screen == screen).ToList()) _changes.Remove(k);
        _squaresNow[screen] = null;
    }

    public byte SquareAt(int screen, int x, int y) => (_squaresNow[screen] ??= SquaresOf(screen))[y * 16 + x];

    /// <summary>Whether a screen's hidden way is there in the quest played (some are the first's only, some the second's).</summary>
    public bool Hides(int screen) => _rom[Attributes + 0x280 + screen] >> 6 is var only && (only == 0 || only == Quest);

    /// <summary>Where a screen's stairs come out from under a rock or a grave.</summary>
    public (int X, int Y) StairsOf(int screen)
    {
        int p = _rom[Info + 0x29 + (_rom[Attributes + 0x280 + screen] >> 4 & 3)];
        return (p >> 4, (p & 15) - 4);
    }

    /// <summary>The four screens joined by the caves' roads.</summary>
    public int[] Roads => _rom[(Info + 0x34)..(Info + 0x38)].Select(b => (int)b).ToArray();

    /// <summary>Stairs, in the caves' colors (16 x 16).</summary>
    public uint[] CaveStairs()
    {
        var px = new uint[256];
        for (int k = 0; k < 4; k++) Tile(px, 16, (k >> 1) * 8, (k & 1) * 8, PictureOf(0x70 + k), CaveColors, false, true);
        return px;
    }

    /// <summary>Which colors a screen's rim has, and its middle: 0 grey, 2 green, 3 brown.</summary>
    public (int Rim, int Middle) ColorsOf(int screen) => (_rom[Attributes + screen] & 3, _rom[Attributes + 0x80 + screen] & 3);

    private byte[] Build(int layout, byte[] squares = null, int screen = -1)
    {
        var map = new byte[TilesW * TilesH];
        for (int col = 0; col < 16; col++)
        {
            int d = _rom[layout + col], t = Columns + (d >> 4) * 2;
            int at = 0x14000 + (_rom[t] | _rom[t + 1] << 8) - 0x8000 - 1;
            for (int n = d & 15; n >= 0; n--)          // the n-th column of its table: each begins with bit 7
                do at++; while ((_rom[at] & 0x80) == 0);
            bool again = false;
            for (int row = 0; row < 11; row++)
            {
                int b = _rom[at], q = b & 0x3F;
                if (screen >= 0 && _changes.TryGetValue((screen, col, row), out byte other)) q = other;
                int first = _rom[Squares + q];
                if (squares != null) squares[row * 16 + col] = (byte)q;
                if (first is >= 0xE5 and <= 0xEA) first = _rom[Objects + first - 0xE5];
                for (int k = 0; k < 4; k++)            // top left, bottom left, top right, bottom right
                    map[(row * 2 + (k & 1)) * TilesW + col * 2 + (k >> 1)] = q < 16 ? _rom[Squares4 + q * 4 + k] : (byte)(first + k);
                again = (b & 0x40) != 0 && !again;
                if (!again) at++;
            }
        }
        return map;
    }

    public static bool IsWayIn(byte tile) => tile == 0x24 || tile is >= 0x70 and <= 0x73;

    public bool IsSolid(byte tile)
    {
        if (tile < FirstSolid) return false;
        for (int i = 0; i < 9; i++)
            if (_rom[Walkable + i] == tile) return false;
        return true;
    }

    /// <summary>A screen's picture (0xAABBGGRR). <paramref name="colorsOf"/>: the screen whose colors it has.</summary>
    public uint[] Draw(byte[] map, int colorsOf)
    {
        var px = new uint[ScreenW * ScreenH];
        int outer = _rom[Attributes + colorsOf] & 3, inner = _rom[Attributes + 0x80 + colorsOf] & 3;
        for (int ty = 0; ty < TilesH; ty++)
            for (int tx = 0; tx < TilesW; tx++)
            {
                bool inside = tx is >= 4 and < 28 && ty is >= 4 and < 18;
                int pal = Info + 3 + (inside ? inner : outer) * 4, src = PictureOf(map[ty * TilesW + tx]);
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                    {
                        int c = _rom[src + y] >> 7 - x & 1 | (_rom[src + y + 8] >> 7 - x & 1) << 1;
                        px[(ty * 8 + y) * ScreenW + tx * 8 + x] = Nes[_rom[c == 0 ? Info + 3 : pal + c] & 0x3F];
                    }
            }
        return px;
    }

    /// <summary>The cave's picture, in the caves' own colors.</summary>
    public uint[] DrawCave()
    {
        var map = Cave();
        var px = new uint[ScreenW * ScreenH];
        for (int ty = 0; ty < TilesH; ty++)
            for (int tx = 0; tx < TilesW; tx++)
                Tile(px, ScreenW, tx * 8, ty * 8, PictureOf(map[ty * TilesW + tx]),
                    CaveColors + (tx is >= 4 and < 28 && ty is >= 4 and < 18 ? 0 : 4), false, true);
        return px;
    }

    private static int PictureOf(int tile) =>
        tile < 0x70 ? CommonPictures + tile * 16 : tile < 0xF2 ? WorldPictures + (tile - 0x70) * 16 : MiscPictures + (tile - 0xF2) * 16;

    // The console's 64 colors, 0xRRGGBB, turned to 0xAABBGGRR.
    private static readonly uint[] Nes = new uint[]
    {
        0x666666, 0x002A88, 0x1412A7, 0x3B00A4, 0x5C007E, 0x6E0040, 0x6C0600, 0x561D00, 0x333500, 0x0B4800, 0x005200, 0x004F08, 0x00404D, 0, 0, 0,
        0xADADAD, 0x155FD9, 0x4240FF, 0x7527FE, 0xA01ACC, 0xB71E7B, 0xB53120, 0x994E00, 0x6B6D00, 0x388700, 0x0C9300, 0x008F32, 0x007C8D, 0, 0, 0,
        0xFFFEFF, 0x64B0FF, 0x9290FF, 0xC676FF, 0xF36AFF, 0xFE6ECC, 0xFE8170, 0xEA9E22, 0xBCBE00, 0x88D800, 0x5CE430, 0x45E082, 0x48CDDE, 0x4F4F4F, 0, 0,
        0xFFFEFF, 0xC0DFFF, 0xD3D2FF, 0xE8C8FF, 0xFBC2FF, 0xFEC4EA, 0xFECCC5, 0xF7D8A5, 0xE4E594, 0xCFEF96, 0xBDF4AB, 0xB3F3CC, 0xB5EBF2, 0xB8B8B8, 0, 0,
    }.Select(c => 0xFF000000 | (c & 0xFF) << 16 | c & 0xFF00 | c >> 16).ToArray();
}
