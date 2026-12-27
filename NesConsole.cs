namespace LinkToTheFirst;

/// <summary>
/// As much of the first console as its game's opening needs: the player's own file runs, frame by frame, and what it asks of the
/// picture chip is drawn. Its sounds are not made here (<see cref="NesPlayer"/>).
/// </summary>
public sealed class NesConsole : Processor
{
    public const int W = 256, H = 240;

    /// <summary>The picture, 0xAABBGGRR.</summary>
    public readonly uint[] Picture = new uint[W * H];
    /// <summary>The color numbers of the picture (0-63), and which of the 32 colors in use each is (0: nothing there, 16 and more: a sprite).</summary>
    public readonly byte[] Numbers = new byte[W * H], Inks = new byte[W * H];
    /// <summary>The frames run.</summary>
    public int Frame { get; private set; }
    /// <summary>The buttons held (bit 7 A, B, Select, Start, up, down, left, right).</summary>
    public int Held;

    private readonly byte[] _rom;
    public readonly byte[] Video = new byte[0x4000], Sprites = new byte[256], Colors = new byte[32];

    public NesConsole(byte[] rom)
    {
        _rom = rom;
        _s = 0xFD;
        _pc = Word(0xFFFC);
        Rest();
    }

    /// <summary>The picture is on.</summary>
    public bool Shows => (_ppuMask & 0x18) == 0x18;
    /// <summary>The line of the two maps, one over the other, that the picture begins with.</summary>
    public int Line => ((_wanted >> 5 & 31) * 8 + (_wanted >> 12 & 7)) + ((_wanted & 0x800) != 0 ? 240 : 0);
    /// <summary>A tile of the two maps (0-59 down), with its colors.</summary>
    public (int Tile, int Colors) TileAt(int x, int y)
    {
        int map = 0x2000 | (y >= 30 ? 0x800 : 0);
        y %= 30;
        return (Video[Place(map | y << 5 | x)], Video[Place(map | 0x3C0 | y >> 2 << 3 | x >> 2)] >> ((y & 2) << 1 | x & 2) & 3);
    }
    /// <summary>The two bits of a pixel of a ground tile.</summary>
    public int Bits(int tile, int x, int y)
    {
        int at = (_ppuControl & 16) << 8 | tile << 4 | y;
        return Video[at] >> 7 - x & 1 | (Video[at | 8] >> 7 - x & 1) << 1;
    }

    /// <summary>A byte of the console's own memory.</summary>
    public int Peek(int at) => _m[at];
    public void Poke(int at, int v) => _m[at] = (byte)v;

    // ---- What is at an address

    private int _bank, _shift, _shifts, _control = 0x0F;        // the cartridge's switch (MMC1)
    private int _ppuControl, _ppuMask, _address, _wanted, _fine, _buffer, _oamAt, _polls, _pad;
    private bool _second, _blank;

    protected override int Read(int at)
    {
        at &= 0xFFFF;
        if (at < 0x2000) return _m[at & 0x7FF];
        if (at >= 0xC000) return _rom[_rom.Length - 0x4000 + at - 0xC000];
        if (at >= 0x8000) return _rom[(_bank * 0x4000 + at - 0x8000) % _rom.Length];
        if (at >= 0x6000) return _m[at];
        if (at < 0x4000)
            switch (at & 7)
            {
                case 2:
                    // (whoever waits for something here sees it come: the picture's end, its first sprite)
                    _second = false;
                    int v = (_blank || ++_polls % 8 == 0 ? 128 : 0) | (_polls % 16 >= 8 ? 64 : 0);
                    _blank = false;
                    return v;
                case 4: return Sprites[_oamAt];
                case 7:
                    int a = _address & 0x3FFF, was = _buffer;
                    _buffer = Video[Place(a)];
                    if (a >= 0x3F00) was = Colors[ColorPlace(a)];
                    _address += (_ppuControl & 4) != 0 ? 32 : 1;
                    return was;
                default: return 0;
            }
        if (at == 0x4016) { int b = _pad >> 7 & 1; _pad = _pad << 1 | 1; return 0x40 | b; }
        return at == 0x4017 ? 0x40 : 0;
    }

    protected override void Write(int at, int v)
    {
        at &= 0xFFFF; v &= 255;
        if (at < 0x2000) { _m[at & 0x7FF] = (byte)v; return; }
        if (at >= 0x8000) { Switch(at, v); return; }
        if (at >= 0x6000) { _m[at] = (byte)v; return; }
        if (at == 0x4014) { for (int i = 0; i < 256; i++) Sprites[_oamAt + i & 255] = (byte)Read(v << 8 | i); return; }
        if (at == 0x4016) { if ((v & 1) == 0) _pad = Held; return; }
        if (at >= 0x4000) return;
        switch (at & 7)
        {
            case 0: _ppuControl = v; _wanted = _wanted & ~0xC00 | (v & 3) << 10; break;
            case 1: _ppuMask = v; break;
            case 3: _oamAt = v; break;
            case 4: Sprites[_oamAt] = (byte)v; _oamAt = _oamAt + 1 & 255; break;
            case 5:
                if (!_second) { _wanted = _wanted & ~31 | v >> 3; _fine = v & 7; }
                else _wanted = _wanted & ~0x73E0 | (v & 7) << 12 | (v >> 3) << 5;
                _second = !_second;
                break;
            case 6:
                if (!_second) _wanted = _wanted & 0xFF | (v & 0x3F) << 8;
                else { _wanted = _wanted & 0x7F00 | v; _address = _wanted; }
                _second = !_second;
                break;
            case 7:
                int a = _address & 0x3FFF;
                if (a >= 0x3F00) Colors[ColorPlace(a)] = (byte)(v & 63); else Video[Place(a)] = (byte)v;
                _address += (_ppuControl & 4) != 0 ? 32 : 1;
                break;
        }
    }

    private void Switch(int at, int v)
    {
        if ((v & 128) != 0) { _shift = _shifts = 0; _control |= 0x0C; return; }
        _shift |= (v & 1) << _shifts;
        if (++_shifts < 5) return;
        if (at < 0xA000) _control = _shift; else if (at >= 0xE000) _bank = _shift & 15;
        _shift = _shifts = 0;
    }

    private int Place(int a)
    {
        a &= 0x3FFF;
        if (a < 0x2000) return a;
        int table = a >> 10 & 3;
        table = (_control & 3) switch { 0 => 0, 1 => 1, 2 => table & 1, _ => table >> 1 };
        return 0x2000 | table << 10 | a & 0x3FF;
    }
    private static int ColorPlace(int a) { a &= 31; return (a & 19) == 16 ? a & 15 : a; }

    // ---- A frame: the program works in the picture's pause, then waits in place

    private bool Rest()
    {
        for (int n = 0; n < 400000; n++)
        {
            if (Read(_pc) == 0x4C && Word(_pc + 1) == _pc) return true;
            Step();
        }
        return false;
    }

    /// <summary>The next picture. <paramref name="draw"/> false: only the program's part, to get further on.</summary>
    public void Next(bool draw = true)
    {
        _blank = true;
        if ((_ppuControl & 128) != 0)
        {
            Push(_pc >> 8); Push(_pc); Push(Flags());
            _pc = Word(0xFFFA);
        }
        Rest();
        Frame++;
        if (draw) Draw();
    }

    // ---- The picture

    /// <summary>Its 64 colors, 0xAABBGGRR.</summary>
    public static uint Color(int number) => RomReader.NesColor(number);

    /// <summary>Draws it as it is now.</summary>
    public void Draw()
    {
        var over = new byte[W];
        int v = _wanted;
        for (int y = 0; y < H; y++)
        {
            int row = y * W;
            // the ground
            v = v & ~0x41F | _wanted & 0x41F;                   // (each line begins where the program said, across)
            int fine = v >> 12 & 7, table = (_ppuControl & 16) << 8;
            for (int x = -_fine; x < W; x += 8)
            {
                int name = Video[Place(0x2000 | v & 0xFFF)], attr = Video[Place(0x23C0 | v & 0xC00 | v >> 4 & 0x38 | v >> 2 & 7)] >> (v >> 4 & 4 | v & 2) & 3;
                int lo = Video[table | name << 4 | fine], hi = Video[table | name << 4 | fine | 8];
                for (int i = 0; i < 8; i++)
                {
                    int px = x + i;
                    if (px < 0 || px >= W) continue;
                    int c = (_ppuMask & 8) != 0 && (px >= 8 || (_ppuMask & 2) != 0) ? lo >> 7 - i & 1 | (hi >> 7 - i & 1) << 1 : 0;
                    Numbers[row + px] = Colors[c == 0 ? 0 : attr * 4 + c];
                    Inks[row + px] = (byte)(c == 0 ? 0 : attr * 4 + c);
                }
                if ((v & 31) == 31) v = v & ~31 ^ 0x400; else v++;
            }
            if ((v & 0x7000) != 0x7000) v += 0x1000;
            else
            {
                v &= ~0x7000;
                int down = v >> 5 & 31;
                if (down == 29) { down = 0; v ^= 0x800; } else down = down + 1 & 31;
                v = v & ~0x3E0 | down << 5;
            }
            // the sprites, the first ones before the others
            if ((_ppuMask & 16) == 0) continue;
            Array.Clear(over);
            int tall = (_ppuControl & 32) != 0 ? 16 : 8;
            for (int k = 0; k < 256; k += 4)
            {
                int line = y - Sprites[k] - 1;
                if (line < 0 || line >= tall) continue;
                int tile = Sprites[k + 1], how = Sprites[k + 2], left = Sprites[k + 3];
                if ((how & 128) != 0) line = tall - 1 - line;
                int from = tall == 16 ? (tile & 1) << 12 | (tile & 0xFE) << 4 | (line & 8) << 1 | line & 7 : (_ppuControl & 8) << 9 | tile << 4 | line;
                int lo = Video[from], hi = Video[from | 8];
                for (int i = 0; i < 8 && left + i < W; i++)
                {
                    int bit = (how & 64) != 0 ? i : 7 - i, c = lo >> bit & 1 | (hi >> bit & 1) << 1, px = left + i;
                    if (c == 0 || over[px] != 0 || px < 8 && (_ppuMask & 4) == 0) continue;
                    over[px] = 1;
                    if ((how & 32) != 0 && Inks[row + px] is >= 1 and < 16) continue;
                    Numbers[row + px] = Colors[16 + (how & 3) * 4 + c];
                    Inks[row + px] = (byte)(16 + (how & 3) * 4 + c);
                }
            }
        }
        for (int i = 0; i < Picture.Length; i++) Picture[i] = Color(Numbers[i]);
    }
}
