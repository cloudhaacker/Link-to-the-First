namespace LinkToTheFirst;

/// <summary>The first console's processor (6502): runs the program of the player's own file. What is at an address is the user's part.</summary>
public abstract class Processor
{
    protected readonly byte[] _m = new byte[0x10000];

    protected int _a, _x, _y, _s, _pc;
    protected bool _c, _z, _i, _d, _v, _n;

    protected abstract int Read(int at);
    protected abstract void Write(int at, int v);
    protected int Word(int at) => Read(at) | Read(at + 1) << 8;
    private int ZeroWord(int at) => Read(at & 255) | Read(at + 1 & 255) << 8;
    protected void Push(int v) => _m[0x100 + (_s-- & 255)] = (byte)v;
    private int Pull() => _m[0x100 + (++_s & 255)];
    private int Set(int v) { v &= 255; _z = v == 0; _n = v >= 128; return v; }

    protected void Step()
    {
        int op = Read(_pc++), group = op & 3, kind = op >> 5, how = op >> 2 & 7;
        switch (op)
        {
            case 0x20: Push(_pc + 1 >> 8); Push(_pc + 1); _pc = Word(_pc); return;
            case 0x60: _pc = Pull(); _pc = (_pc | Pull() << 8) + 1 & 0xFFFF; return;
            case 0x40: Flags(Pull()); _pc = Pull(); _pc |= Pull() << 8; return;
            case 0x4C: _pc = Word(_pc); return;
            case 0x6C: { int p = Word(_pc); _pc = Read(p) | Read(p & 0xFF00 | p + 1 & 255) << 8; return; }
            case 0x00: _pc = 0xFFFF; return;                     // (never in the game)
            case 0x08: Push(Flags() | 0x10); return;
            case 0x28: Flags(Pull()); return;
            case 0x48: Push(_a); return;
            case 0x68: _a = Set(Pull()); return;
            case 0x88: _y = Set(_y - 1); return;
            case 0xA8: _y = Set(_a); return;
            case 0xC8: _y = Set(_y + 1); return;
            case 0xE8: _x = Set(_x + 1); return;
            case 0x8A: _a = Set(_x); return;
            case 0x9A: _s = _x; return;
            case 0xAA: _x = Set(_a); return;
            case 0xBA: _x = Set(_s); return;
            case 0xCA: _x = Set(_x - 1); return;
            case 0xEA: return;
            case 0x98: _a = Set(_y); return;
            case 0x18: _c = false; return;
            case 0x38: _c = true; return;
            case 0x58: _i = false; return;
            case 0x78: _i = true; return;
            case 0xB8: _v = false; return;
            case 0xD8: _d = false; return;
            case 0xF8: _d = true; return;
        }
        if ((op & 0x1F) == 0x10)
        {
            bool flag = (op >> 6) switch { 0 => _n, 1 => _v, 2 => _c, _ => _z };
            int by = (sbyte)Read(_pc++);
            if (flag == ((op & 0x20) != 0)) _pc = _pc + by & 0xFFFF;
            return;
        }
        // where: the ways to say it, by the operation's low bits
        bool onA = group == 2 && how == 2;
        int at = 0;
        if (!onA)
            switch (group == 1 ? how : how == 0 ? 2 : how == 2 ? 8 : how)
            {
                case 0: at = ZeroWord(Read(_pc++) + _x); break;
                case 1: at = Read(_pc++); break;
                case 2: at = _pc++; break;
                case 3: at = Word(_pc); _pc += 2; break;
                case 4: at = ZeroWord(Read(_pc++)) + _y; break;
                case 5: at = Read(_pc++) + (group == 2 && (kind is 4 or 5) ? _y : _x) & 255; break;
                case 6: at = Word(_pc) + _y; _pc += 2; break;
                case 7: at = Word(_pc) + (group == 2 && kind == 5 ? _y : _x); _pc += 2; break;
            }
        at &= 0xFFFF;
        if (group == 1)
        {
            if (kind == 4) { Write(at, _a); return; }
            int v = Read(at);
            switch (kind)
            {
                case 0: _a = Set(_a | v); break;
                case 1: _a = Set(_a & v); break;
                case 2: _a = Set(_a ^ v); break;
                case 3: Add(v); break;
                case 5: _a = Set(v); break;
                case 6: _c = _a >= v; Set(_a - v); break;
                case 7: Add(v ^ 255); break;
            }
            return;
        }
        if (group == 2)
        {
            if (kind == 4) { Write(at, _x); return; }
            if (kind == 5) { _x = Set(Read(at)); return; }
            int v = onA ? _a : Read(at), was = v;
            switch (kind)
            {
                case 0: v = v << 1; _c = was >= 128; break;
                case 1: v = v << 1 | (_c ? 1 : 0); _c = was >= 128; break;
                case 2: v >>= 1; _c = (was & 1) != 0; break;
                case 3: v = v >> 1 | (_c ? 128 : 0); _c = (was & 1) != 0; break;
                case 6: v--; break;
                case 7: v++; break;
            }
            v = Set(v);
            if (onA) _a = v; else Write(at, v);
            return;
        }
        int m = kind == 4 ? 0 : Read(at);
        switch (kind)
        {
            case 1: _z = (_a & m) == 0; _n = (m & 128) != 0; _v = (m & 64) != 0; break;
            case 4: Write(at, _y); break;
            case 5: _y = Set(m); break;
            case 6: _c = _y >= m; Set(_y - m); break;
            case 7: _c = _x >= m; Set(_x - m); break;
        }
    }

    private void Add(int v)
    {
        int sum = _a + v + (_c ? 1 : 0);
        _v = (~(_a ^ v) & (_a ^ sum) & 128) != 0;
        _c = sum > 255;
        _a = Set(sum);
    }
    protected int Flags() => (_n ? 128 : 0) | (_v ? 64 : 0) | 32 | (_d ? 8 : 0) | (_i ? 4 : 0) | (_z ? 2 : 0) | (_c ? 1 : 0);
    private void Flags(int f) => (_n, _v, _d, _i, _z, _c) = ((f & 128) != 0, (f & 64) != 0, (f & 8) != 0, (f & 4) != 0, (f & 2) != 0, (f & 1) != 0);
}
