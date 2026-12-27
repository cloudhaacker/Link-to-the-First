using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// The opening in the other look. What is where comes from the player's file, as it runs (<see cref="NesConsole"/>); it is
/// drawn with Triforge's own game: its lake under the sky, its rock, its falls, its sword, its things. What that game has nothing like (the name
/// in its frame of leaves, the letters) is painted over, as <see cref="Art"/> does.
/// </summary>
public sealed class OpeningArt
{
    public const int H = NesConsole.H;
    private const int FallX = 80, FallW = 32, FallY = 178;     // the falls of the title, in the file's picture

    private readonly RomReader _rom;
    private readonly uint[] _lake;                             // the other game's title: its lake, 256 x 224
    private readonly uint[] _sword;                            // its sword, lying: 144 x 48

    public OpeningArt(RomReader rom, uint[] lake, uint[] swordPieces) => (_rom, _lake, _sword) = (rom, lake, Lying(swordPieces));

    // ---- Colors

    private static uint Rgb(double r, double g, double b) => 0xFF000000 | (uint)Math.Clamp(b, 0, 255) << 16 | (uint)Math.Clamp(g, 0, 255) << 8 | (uint)Math.Clamp(r, 0, 255);
    private static (double R, double G, double B) Parts(uint c) => (c & 255, c >> 8 & 255, c >> 16 & 255);
    private static uint Mix(uint a, uint b, double t)
    {
        var (r, g, u) = Parts(a); var (r2, g2, u2) = Parts(b);
        return Rgb(r + (r2 - r) * t, g + (g2 - g) * t, u + (u2 - u) * t);
    }
    private static double Light(uint c) { var (r, g, b) = Parts(c); return r * 0.3 + g * 0.59 + b * 0.11; }
    private static void Put(uint[] to, int w, int x, int y, uint c) { if (c >> 24 != 0 && x >= 0 && x < w && y >= 0 && y < H) to[y * w + x] = c; }

    // The sword of the title stands on its point: pieces of 16 x 16, put together, then laid down, its hilt to the right.
    private static uint[] Lying(uint[] sheet)
    {
        int[] piece = { 0, 2, 0x20, 0x22, 4, 6, 8, 8, 10, 12, 14 }, px = { 16, 16, 0, 32, 16, 16, 16, 16, 16, 16, 16 }, py = { 0, 16, 24, 24, 32, 48, 64, 80, 96, 112, 128 };
        var lying = new uint[144 * 48];
        for (int k = piece.Length - 1; k >= 0; k--)
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    uint c = sheet[((piece[k] >> 4) * 8 + y) * 128 + (piece[k] & 15) * 8 + x];
                    if (c >> 24 != 0) lying[(px[k] + x) * 144 + 143 - py[k] - y] = c;
                }
        return lying;
    }

    // ---- The title

    private int _w;
    private uint _sky;
    private uint[] _behind, _empty, _title, _night;                              // the sky and the lake; with all that stands before them
    private bool[] _falls, _gold;

    /// <summary>The title, made once for a width. <paramref name="nes"/> shows it now.</summary>
    private void MakeTitle(NesConsole nes, int w)
    {
        _w = w;
        nes.Draw();
        if (nes.Colors[0] != 0x0F && _sky == 0) _sky = NesConsole.Color(nes.Colors[0]);
        int left = (w - NesConsole.W) / 2;
        // the ground's tiles; past the file's picture the rocks go on, higher the further out
        (int Tile, int Colors) At(int x, int y)
        {
            if (x is >= 0 and < 32) return nes.TileAt(x, y);
            int far = x < 0 ? -x : x - 31, top = far switch { 1 => 1, 2 => 1, 3 => 0, _ => -1 };
            if (y < top) return (0x24, 0);
            if (y == top) return nes.TileAt(x < 0 ? far % 2 : 30 + far % 2, 2);
            int lane = x < 0 ? (far * 5 + 1) % 8 : 24 + far * 3 % 8;
            return nes.TileAt(lane, 23 + (y + far * 3) % 7);
        }
        bool Rock(int x, int y) => At(x, y) is var (t, c) && c == 0 && t is >= 0xD4 and <= 0xEF;

        // how light the file has each pixel of rock: 0 a hollow, 1, 2 an edge in the sun; -1 none
        var tone = new sbyte[w * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < w; x++)
            {
                int nx = x - left, tx = nx >= 0 ? nx / 8 : (nx - 7) / 8;
                int bits = Rock(tx, y / 8) ? nes.Bits(At(tx, y / 8).Tile, nx - tx * 8, y % 8) : 0;
                tone[y * w + x] = (sbyte)(bits != 0 ? bits - 1 : (tx < 0 || tx > 31) && Rock(tx, y / 8) && Rock(tx, y / 8 - 1) ? 0 : -1);
            }
        _falls = new bool[w * H];
        for (int y = FallY; y < H; y++) for (int x = 0; x < FallW; x++) if (y > FallY + 3 || (x * 5 + y) % 3 != 0) _falls[y * w + left + FallX + x] = true;

        // behind: the lake, its water line where the rocks open
        _behind = new uint[w * H];
        const int down = 50;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < w; x++)
            {
                int lx = Math.Abs((x - left + 215 * 40) % 430 - 215), ly = Math.Clamp(y - down, 34, 172);
                lx = Math.Clamp(lx, 0, 214);
                uint c = _lake[ly * 256 + lx];
                double high = Math.Clamp(1 - (y - 20) / 130.0, 0, 1);
                // evening, as the file's sky: warm near the hills, the lake with it
                double warm = y < down + 122 ? 0.42 + 0.30 * (1 - Math.Abs(high - 0.35)) : 0.38;
                if (Light(c) < 110) warm *= 0.35;                    // (the woods stay green)
                c = Mix(c, _sky, warm);
                _behind[y * w + x] = Mix(c, Rgb(96, 72, 160), y < down + 122 ? high * high * 0.38 : 0);
            }

        var to = _title = (uint[])_behind.Clone();
        Rocks(to, tone, w);
        _empty = (uint[])to.Clone();

        // the name in its frame, and the words
        var px = new uint[NesConsole.W * H];
        uint[] words = new uint[NesConsole.W * H], small = new uint[NesConsole.W * H];
        for (int y = 0; y < 184; y++)
            for (int x = 0; x < NesConsole.W; x++)
            {
                int i = y * NesConsole.W + x, ink = nes.Inks[i], from = ink == 0 ? 0 : (ink >> 2) + 1;
                bool letters = nes.TileAt(x / 8, y / 8) is var (t, _) && (t < 0x24 || t is 0x2F or 0xF0);
                if (from == 0) continue;
                if (letters && from <= 4) { words[i] = y < 150 ? Rgb(232, 208, 168) : 0xFFFFFFFF; continue; }
                if ((ink & 15) is 7 or 1 && ink < 16 && (y is >= 56 and < 64 && x is >= 64 and < 127 || y is >= 60 and < 72 && x >= 183 && x < 194)) { small[i] = Rgb(248, 240, 224); if (y < 64 && x > 96) px[i] = Gold(6, x, y); continue; }
                if (from is 4 or 8 || tone[y * w + left + x] >= 0 && from == 1) continue;      // (the sword and the rocks are drawn apart)
                px[i] = Gold(ink, x, y);
            }
        // where the sword lay the triforce goes on under it
        for (int y = 103; y < 114; y++)
            for (int x = 112; x < 144; x++)
                if (px[y * 256 + x] == 0 && px[101 * 256 + x] != 0 && Math.Abs(x - 128) < (128 - y) * 0.62) px[y * 256 + x] = Gold(6, x, y);
        Paint(to, w, left, px);
        _gold = new bool[w * H];
        for (int i = 0; i < px.Length; i++) if (px[i] == Gold(6, 0, 0)) _gold[i / 256 * w + left + i % 256] = true;
        for (int y = 0; y < 48; y++) for (int x = 0; x < 144; x++) { Put(to, w, left + 56 + x, 84 + y, _sword[y * 144 + x]); if (_sword[y * 144 + x] >> 24 != 0) _gold[(84 + y) * w + left + 56 + x] = false; }
        // the leaves that hang over it, and the words: what is written on the gold does not glow with it
        var under = (uint[])to.Clone();
        var leaves = new uint[NesConsole.W * H];
        for (int y = 92; y < 120; y++) for (int x = 112; x < 136; x++) if (nes.Inks[y * 256 + x] is >= 24 and < 28) leaves[y * 256 + x] = Gold(nes.Inks[y * 256 + x], x, y);
        Paint(to, w, left, leaves);
        Letters(to, w, left, words);
        Letters(to, w, left, small);
        for (int i = 0; i < to.Length; i++) if (to[i] != under[i]) _gold[i] = false;
    }

    // The file's few colors, made the richer ones they stand for.
    private static uint Gold(int ink, int x, int y) => (ink & 15) switch
    {
        5 => Mix(Rgb(248, 176, 56), Rgb(176, 56, 16), Math.Clamp((y - 62) / 32.0, 0, 1)),      // the name
        6 => Rgb(240, 200, 48),                                                 // the triforce behind it
        1 or 7 => Rgb(56, 24, 24),
        9 => Rgb(120, 72, 32), 10 => Rgb(32, 128, 48), 11 => Rgb(168, 200, 64),              // leaves
        _ => 0,
    };

    private static void Paint(uint[] to, int w, int left, uint[] px)
    {
        var painted = new Art(new ModImage(NesConsole.W, H, px)).Painted;
        var from = painted.GetPixels();
        for (int y = 0; y < painted.Height; y++) for (int x = 0; x < painted.Width; x++) Put(to, w, left + x - 1, y - 1, from[y * painted.Width + x]);
    }

    // Rock: the file's hollows and edges give its shape, the other game's cliffs its colors and its grain.
    private void Rocks(uint[] to, sbyte[] tone, int w)
    {
        const AreaId home = AreaId.LinksHouse;
        // (the other game's rock, as grey as the file's: its northern mountains')
        uint Grey(uint c) { double l = Light(c); return Mix(c, Rgb(l * 1.02 + 6, l * 1.02 + 6, l * 1.10 + 20), 0.78); }
        var grass = Game.Graphics.TilePixels(home, 53, false);
        var ramp = new[] { 301, 305, 1312, 206, 209 }.SelectMany(t => Game.Graphics.TilePixels(home, t, false)).Where(c => (c & 255) >= (c >> 8 & 255)).Distinct().Select(Grey).Append(Rgb(178, 178, 196)).OrderBy(Light).ToArray();
        var greens = grass.Distinct().OrderByDescending(Light).ToArray();
        double Tone(int x, int y) => x < 0 || y < 0 || x >= w || y >= H ? 1 : tone[y * w + x];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < w; x++)
            {
                if (Tone(x, y) < 0) continue;
                double t0 = Tone(x, y), sum = 0, n = 0;
                for (int dy = -3; dy <= 3; dy++)
                    for (int dx = -3; dx <= 3; dx++)
                        if (Tone(x + dx, y + dy) is >= 0 and var t) { double much = 1.0 / (1 + dx * dx + dy * dy * 0.6); sum += t * much; n += much; }
                double wide = sum / n;                                                                // the pillar it is of, 0-2
                double v = 0.13 + wide * 0.20 + t0 * 0.17;
                // each edge: lit from the left and above, its shadow on the other side
                if (Tone(x - 1, y) < t0 || Tone(x, y - 1) < t0) v += 0.13;
                if (Tone(x + 1, y) < t0 || Tone(x, y + 1) < t0) v -= 0.08;
                // cracks across, so that it is stone
                int lane = x + (y >> 3) * 3 >> 3, crack = (y + lane * 7 % 19 + (x >> 1 & 1)) % 19;
                if (crack == 0) v -= 0.17; else if (crack == 1) v += 0.07;
                v -= y / (double)H * 0.08;
                uint c = ramp[(int)(Math.Clamp(v, 0, 0.999) * ramp.Length)];
                // the ledges' tops: grass, hanging over a little
                int up = 1;
                while (up <= 7 && Tone(x, y - up) >= 0) up++;
                int hang = 3 + (x * 7 >> 1 & 3) - (x >> 2 & 1);
                if (up <= hang) c = up == hang ? Mix(greens[^1], Rgb(16, 40, 24), 0.4) : up == 1 ? Mix(greens[0], Rgb(248, 248, 160), 0.30) : up > hang - 2 ? greens[^1] : greens[0];
                to[y * w + x] = c;
            }
        // a dark line where rock meets sky
        for (int y = 0; y < H; y++)
            for (int x = 0; x < w; x++)
                if (Tone(x, y) < 0 && (Tone(x - 1, y) >= 0 && x > 0 || Tone(x + 1, y) >= 0 && x < w - 1 || Tone(x, y + 1) >= 0 && y < H - 1)) to[y * w + x] = Mix(ramp[0], Rgb(16, 16, 40), 0.45);
    }

    /// <summary>The title now: the falls falling, the gold catching the light. <paramref name="night"/> 0-1: how far it has gone dark.</summary>
    public void Title(NesConsole nes, uint[] to, int w, int frame, double night)
    {
        if (_title == null || _w != w) { if (nes.TileAt(10, 24).Tile != 0x26) return; MakeTitle(nes, w); }
        int left = (w - NesConsole.W) / 2;
        Array.Copy(_title, to, to.Length);
        // the falls: that game's, going down
        uint[] fall = Game.Graphics.TilePixels((AreaId)0x0F, 695, false), lip = Game.Graphics.TilePixels((AreaId)0x0F, 787, false);
        for (int y = FallY; y < H; y++)
            for (int x = 0; x < FallW; x++)
            {
                int at = y * w + left + FallX + x;
                if (!_falls[at]) continue;
                int ty = y - frame & 15;
                uint c = y < FallY + 6 ? lip[(y - FallY + 8) * 16 + (x & 15)] : fall[ty * 16 + (x + (y - frame >> 4 & 1) * 8 & 15)];
                double edge = Math.Min(x, FallW - 1 - x);
                if (edge < 3) c = Mix(c, Rgb(24, 40, 96), 0.45 - edge * 0.15);
                to[at] = Mix(c, Rgb(200, 232, 255), y < FallY + 5 ? 0.45 : 0.10);
            }
        // the gold behind the name glows, as the file has it
        double glow = (nes.Colors[6] >> 4) / 3.0;
        for (int i = 0; i < to.Length; i++)
            if (_gold[i]) to[i] = glow < 0.5 ? Mix(to[i], Rgb(120, 64, 16), 0.45 - glow * 0.9) : Mix(to[i], Rgb(255, 248, 200), (glow - 0.5) * 0.7);
        // spray where it breaks
        for (int k = 0; k < 26; k++)
        {
            int t = (frame + k * 13) % 40, x = left + FallX + (k * 11 + (frame + k * 13) / 40 * 7) % FallW, y = FallY + 2 - (int)(t * 0.5 - t * t * 0.0135);
            Put(to, w, x, y, Mix(to[Math.Clamp(y, 0, H - 1) * w + x], 0xFFFFFFFF, 0.85 - t * 0.015));
        }
        if (night > 0) Darken(to, night);
    }

    private static void Darken(uint[] px, double night)
    {
        // first to blue, then to black, as the file's
        double blue = Math.Min(1, night * 2.2), dark = Math.Clamp((night - 0.25) / 0.75, 0, 1);
        for (int i = 0; i < px.Length; i++)
        {
            var (r, g, b) = Parts(px[i]);
            double l = r * 0.3 + g * 0.5 + b * 0.2;
            (r, g, b) = (r + (l * 0.22 - r) * blue, g + (l * 0.34 - g) * blue, b + (l * 0.80 - b) * blue);
            px[i] = Rgb(r * (1 - dark), g * (1 - dark), b * (1 - dark));
        }
    }

    // Letters: plain and light, a dark line around them.
    private static void Letters(uint[] to, int w, int left, uint[] px)
    {
        for (int y = 0; y < px.Length / 256; y++)
            for (int x = 0; x < 256; x++)
            {
                uint c = Letter(px, x, y);
                if (c != 0) Put(to, w, left + x, y, c);
            }
    }
    private static uint Letter(uint[] px, int x, int y)
    {
        int h = px.Length / 256;
        uint At(int ax, int ay) => ax < 0 || ay < 0 || ax >= 256 || ay >= h ? 0 : px[ay * 256 + ax];
        uint c = At(x, y);
        if (c != 0) return At(x, y + 1) == 0 ? Mix(c, Rgb(40, 40, 88), 0.22) : c;
        for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if (At(x + dx, y + dy) != 0) return Rgb(24, 16, 40);
        return 0;
    }

    // ---- The story and the treasures

    private readonly uint[] _paper = new uint[256 * 480];      // the file's two maps, one over the other, painted
    private readonly int[] _rows = new int[60];
    private readonly Dictionary<(int, int, int, int, int), ModImage> _things = new();
    private readonly HashSet<ModImage> _plain = new();
    private Dictionary<int, List<(int Colors, int Id)>> _ids;

    /// <summary>What is behind the words is there for a picture as wide as this.</summary>
    public bool HasPlace(int w) => _behind != null && _w == w;

    /// <summary>The story now. <paramref name="day"/> 0-1: how far what is behind it has come out of the dark.</summary>
    public void Story(NesConsole nes, uint[] to, int w, double day)
    {
        int left = (w - NesConsole.W) / 2;
        if (_behind == null || _w != w) Array.Fill(to, 0xFF000000u);
        else
        {
            if (_night == null || _night.Length != to.Length)
            {
                _night = new uint[to.Length];
                for (int i = 0; i < to.Length; i++)
                {
                    // the title's place at night, far away
                    int x = i % w, y = i / w;
                    double l = Light(_empty[i]);
                                        // (dimmer behind the words)
                    double much = 0.55 + 0.45 * Math.Clamp((Math.Abs(x - w / 2.0) - 100) / 40, 0, 1);
                    _night[i] = Rgb((l * 0.13 + 2) * much, (l * 0.16 + 4) * much, (l * 0.32 + 14) * much + 6);
                }
            }
            for (int i = 0; i < to.Length; i++) to[i] = day >= 1 ? _night[i] : Mix(0xFF000000, _night[i], day);
        }
        // the lines that changed are painted again, with what touches them
        for (int r = 0; r < 60; r++)
        {
            var h = new HashCode();
            for (int x = 0; x < 32; x++) h.Add(nes.TileAt(x, r));
            foreach (byte c in nes.Colors.AsSpan(0, 16)) h.Add(c);
            int now = h.ToHashCode();
            if (_rows[r] == now) continue;
            _rows[r] = now;
            Row(nes, (r + 59) % 60); Row(nes, r); Row(nes, (r + 1) % 60);
        }
        for (int y = 0; y < H; y++)
        {
            int from = (nes.Line + y) % 480 * 256;
            for (int x = 0; x < 256; x++) Put(to, w, left + x, y, _paper[from + x]);
        }
        Things(nes, to, w, left);
    }

    private static uint Ink(int number) => number switch
    {
        0x16 => Rgb(248, 96, 80), 0x21 => Rgb(128, 192, 255), 0x29 => Rgb(160, 232, 96), 0x1A => Rgb(40, 136, 56), 0x09 => Rgb(24, 72, 40),
        0x0F => 0, _ => NesConsole.Color(number),
    };

    // A line of tiles (8 pixels), painted with the two about it in sight.
    private void Row(NesConsole nes, int row)
    {
        uint[] letters = new uint[256 * 24], leaves = new uint[256 * 24], others = new uint[256 * 24];
        bool any = false;
        for (int k = 0; k < 3; k++)
            for (int tx = 0; tx < 32; tx++)
            {
                var (tile, colors) = nes.TileAt(tx, (row + 59 + k) % 60);
                if (tile == 0x24) continue;
                bool letter = tile < 0x24 || tile is >= 0x28 and <= 0x2F;
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                    {
                        int bits = nes.Bits(tile, x, y);
                        if (bits == 0) continue;
                        uint c = Ink(nes.Colors[colors * 4 + bits]);
                        bool leaf = !letter && colors == 3;
                        (letter ? letters : leaf ? leaves : others)[(k * 8 + y) * 256 + tx * 8 + x] = c;
                        any |= leaf;
                    }
            }
        uint[] painted = any ? new Art(new ModImage(256, 24, leaves)).Painted.GetPixels() : null;
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 256; x++)
            {
                uint c = Letter(letters, x, y + 8);
                if (c == 0) c = others[(y + 8) * 256 + x];
                if (c == 0 && painted != null) c = painted[(y + 9) * 258 + x + 1];
                _paper[(row * 8 + y) * 256 + x] = c;
            }
    }

    // The treasures and who shows them: two pieces side by side are one thing.
    private void Things(NesConsole nes, uint[] to, int w, int left)
    {
        if (_ids == null)
        {
            _ids = new();
            for (int id = 0; id < 0x24; id++)
            {
                var (tile, colors) = _rom.ItemLook(id);
                if (!_ids.TryGetValue(tile, out var l)) _ids[tile] = l = new();
                l.Add((colors, id));
            }
        }
        var o = nes.Sprites;
        // (two of the same thing side by side: the right half of one and the left half of the next are no pair)
        bool Neighbors(int a, int b) { var (l, r) = o[a + 3] < o[b + 3] ? (a, b) : (b, a); return o[l + 1] == o[r + 1] && (o[l + 2] & 64) != 0 && (o[r + 2] & 64) == 0; }
        var done = new HashSet<int>();
        for (int k = 0; k < 256; k += 4)
        {
            if (o[k] >= 0xEF || done.Contains(k)) continue;
            int first = k, second = -1;
            for (int j = k + 4; j < 256; j += 4)
                if (o[j] == o[k] && Math.Abs(o[j + 3] - o[k + 3]) is > 0 and <= 8 && !Neighbors(j, k)) { second = j; break; }
                else if (o[j] == o[k] && o[j + 3] == o[k + 3]) done.Add(j);
            for (int j = k + 4; j < 256; j += 4) if (o[j] == o[k] && (o[j + 3] == o[k + 3] || second >= 0 && o[j + 3] == o[second + 3])) done.Add(j);
            if (second >= 0) { done.Add(second); if (o[second + 3] < o[first + 3]) (first, second) = (second, first); }
            int x = o[first + 3], y = o[first] + 1, apart = second < 0 ? 0 : o[second + 3] - x, tile = o[first + 1], how = o[first + 2];
            bool shown = x < 128;                                    // (of two alike, the left one is the lesser)
            var key = (tile, how | (shown ? 256 : 0), second < 0 ? -1 : o[second + 1], second < 0 ? 0 : o[second + 2], apart);
            if (!_things.TryGetValue(key, out var image))
            {
                image = null;
                if (_ids.TryGetValue(tile, out var like))
                {
                    int id = like.Any(l => l.Id == 0x18) ? shown ? 0x18 : 0x0F : like.Where(l => l.Colors == (how & 3)).Concat(like).First().Id;
                    if (id is not (0x01 or 0x02 or 0x03 or 0x09 or 0x1C)) image = ZeldaThings.Item(_rom, id, false);     // (the silver arrow looks as the other there; the swords and the shield have their colors only in play)
                }
                if (image == null)
                {
                    var px = new uint[256];
                    Half(nes, px, tile, how, 0);
                    if (second >= 0) Half(nes, px, o[second + 1], o[second + 2], apart);
                    // (a part of something larger, the sheet of paper, stays plain: no line between its pieces)
                    bool part = Enumerable.Range(0, 64).Any(j => o[j * 4] < 0xEF && Math.Abs(o[j * 4] - o[k]) == 16 && Math.Abs(o[j * 4 + 3] - x) < 16 && (o[j * 4 + 2] & 3) == (how & 3))
                        || Enumerable.Range(0, 64).Any(j => o[j * 4] == o[k] && Math.Abs(o[j * 4 + 3] - x) == 16);
                    if (part) _plain.Add(image = new ModImage(16, 16, px));
                    else image = new Art(new ModImage(16, 16, px)).Painted;
                }
                _things[key] = image;
            }
            int width = second < 0 ? 8 : apart + 8, dx = _plain.Contains(image) ? 0 : image.Width == 16 ? (width - 16) / 2 : -1, dy = image.Width == 16 ? 0 : -1;
            for (int iy = 0; iy < image.Height; iy++) for (int ix = 0; ix < image.Width; ix++) Put(to, w, left + x + dx + ix, y + dy + iy, image.GetPixel(ix, iy));
        }
    }

    private static void Half(NesConsole nes, uint[] px, int tile, int how, int at)
    {
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 8; x++)
            {
                int line = (how & 128) != 0 ? 15 - y : y, bit = (how & 64) != 0 ? x : 7 - x, from = (tile & 1) << 12 | (tile & 0xFE) << 4 | (line & 8) << 1 | line & 7;
                int c = nes.Video[from] >> bit & 1 | (nes.Video[from | 8] >> bit & 1) << 1;
                if (c != 0 && at + x < 16) px[y * 16 + at + x] = NesConsole.Color(nes.Colors[16 + (how & 3) * 4 + c]);
            }
    }
}
