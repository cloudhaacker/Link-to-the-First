using Microsoft.Xna.Framework;
using Triforge.Api;
using Triforge.Presentation.Ui;

namespace LinkToTheFirst;

/// <summary>How the maps are drawn: the player's choice.</summary>
public enum LandMap { Explored, All, Squares, Plain }

/// <summary>What the maps share: a picture as big as it fits, made of the places' own pictures seen from far away.</summary>
public abstract class FarMap : ModHdScreen
{
    protected static uint Rgb(int r, int g, int b) => 0xFF000000 | (uint)b << 16 | (uint)g << 8 | (uint)r;
    protected static readonly Color Green = new(0x50, 0xE8, 0x78);
    protected double Age_ => Age;

    /// <summary>A picture made smaller: each new pixel is the mean of what it covers.</summary>
    public static uint[] Shrink(uint[] from, int fw, int fh, int w, int h)
    {
        var to = new uint[w * h];
        // the columns' shares first, then the rows' (in 1/256ths of a pixel)
        var half = new int[w * fh * 3];
        for (int x = 0; x < w; x++)
        {
            int a = x * fw * 256 / w, b = Math.Max(a + 1, (x + 1) * fw * 256 / w);
            for (int y = 0; y < fh; y++)
            {
                long r = 0, g = 0, bl = 0;
                for (int i = a / 256; i * 256 < b; i++)
                {
                    int part = Math.Min(b, (i + 1) * 256) - Math.Max(a, i * 256);
                    uint c = from[y * fw + i];
                    r += (c & 255) * part; g += (c >> 8 & 255) * part; bl += (c >> 16 & 255) * part;
                }
                int at = (y * w + x) * 3;
                (half[at], half[at + 1], half[at + 2]) = ((int)(r * 256 / (b - a)), (int)(g * 256 / (b - a)), (int)(bl * 256 / (b - a)));
            }
        }
        for (int y = 0; y < h; y++)
        {
            int a = y * fh * 256 / h, b = Math.Max(a + 1, (y + 1) * fh * 256 / h);
            for (int x = 0; x < w; x++)
            {
                long r = 0, g = 0, bl = 0;
                for (int i = a / 256; i * 256 < b; i++)
                {
                    int part = Math.Min(b, (i + 1) * 256) - Math.Max(a, i * 256), at = (i * w + x) * 3;
                    r += (long)half[at] * part; g += (long)half[at + 1] * part; bl += (long)half[at + 2] * part;
                }
                long all = (long)(b - a) * 256;
                to[y * w + x] = Rgb((int)(r / all), (int)(g / all), (int)(bl / all));
            }
        }
        return to;
    }

    // The pixels of the screen are given to the engine at most 2560 across: twice as big on a very fine screen.
    protected static int Fine(UiPainter p) => Math.Max(1, (p.Width + 2559) / 2560);

    /// <summary>Copies a picture into another where they meet.</summary>
    protected static void Stamp(uint[] to, int tw, int th, uint[] px, int w, int h, int x, int y)
    {
        int from = Math.Max(0, -x), until = Math.Min(w, tw - x);
        if (until <= from) return;
        for (int row = Math.Max(0, -y); row < h && y + row < th; row++) Array.Copy(px, row * w + from, to, (y + row) * tw + x + from, until - from);
    }

    protected static void Fill(uint[] to, int tw, int th, int x, int y, int w, int h, uint c)
    {
        int left = Math.Max(0, x), right = Math.Min(tw, x + w);
        if (right <= left) return;
        for (int row = Math.Max(0, y); row < Math.Min(th, y + h); row++) Array.Fill(to, c, row * tw + left, right - left);
    }

    // Link's mark: the first game's green square, in a dark rim to be seen on anything. It blinks.
    protected void LinkAt(UiPainter p, float x, float y, float size)
    {
        if (Age % 0.7 > 0.5) return;
        int s = Math.Max(6, (int)size), rim = Math.Max(2, s / 5);
        p.Fill(new Rectangle((int)x - s / 2 - rim, (int)y - s / 2 - rim, s + rim * 2, s + rim * 2), new Color(0, 0, 0));
        p.Fill(new Rectangle((int)x - s / 2, (int)y - s / 2, s, s), Green);
    }

    // What is hidden there: its sign, in a dark rim.
    protected static void Sign(UiPainter p, Hidden what, float x, float y, float size)
    {
        var rows = Hints.Sign(what);
        int dot = Math.Max(1, (int)Math.Round(size / 11)), left = (int)x - dot * 11 / 2, top = (int)y - dot * 11 / 2, rim = Math.Max(1, dot * 2 / 3);
        for (int pass = 0; pass < 2; pass++)
            for (int row = 0; row < rows.Length; row++)
                for (int col = 0; col < 11; col++)
                {
                    char c = rows[row][col];
                    if (c == '.') continue;
                    int from = col;
                    while (col < 10 && (pass == 0 ? rows[row][col + 1] != '.' : rows[row][col + 1] == c)) col++;
                    var box = new Rectangle(left + from * dot, top + row * dot, (col - from + 1) * dot, dot);
                    if (pass == 0) box.Inflate(rim, rim);
                    p.Fill(box, pass == 0 ? new Color(0, 0, 0) : c switch
                    {
                        'Y' => new Color(0xFF, 0xE0, 0x50), 'W' => new Color(0xFF, 0xFF, 0xFF), 'B' => new Color(0x48, 0x60, 0xD0), 'L' => new Color(0xB8, 0xD0, 0xFF),
                        'R' => new Color(0xE8, 0x38, 0x18), 'O' => new Color(0xFF, 0x90, 0x20), _ => new Color(0x70, 0xF0, 0xE0)
                    });
                }
    }

    // The engine's own names of the keys: it draws the player's buttons for them.
    protected const string Arrows = "\u2190 \u2192 \u2191 \u2193", Ok = "Enter / A", Back = "Esc / B";

    protected static bool Closes(UiInput input) => input.Back || input.PageDown || input.Select;
}

/// <summary>
/// The map of the land: the land itself seen from far away, each screen shown once Link has been there; closer with a button.
/// </summary>
public sealed class LandMapScreen : FarMap
{
    /// <summary>X, Y: where its door is on the screen, 0 to 1.</summary>
    public sealed record Place(string Name, int Level, bool IsShop, float X, float Y);

    /// <summary>What it shows: given by the mod.</summary>
    public sealed class Source
    {
        public Func<int, uint[]> Picture;                    // a screen's, 256 x 176, as it is now
        public Func<int, bool> Seen;
        public Func<int, Place> Inside;                      // what Link found there (null: nothing)
        public (int S, int X, int Y, Hidden What)[] Hidden = Array.Empty<(int, int, int, Hidden)>();      // to be told of, where he has been
        public LandMap Way;
        public bool Marks, Nes;
        public int At;                                       // the screen Link is on (or whose cave he is in)
        public (float X, float Y) Link;                      // where on it, 0 to 1
    }

    private const int Across = RomReader.Across, Down = RomReader.Down, ScreenW = RomReader.ScreenW, ScreenH = RomReader.ScreenH;
    // pictures kept from one opening to the next: by the look, how wide, and the screen
    private static readonly Dictionary<(bool Nes, int W, int Screen), uint[]> s_small = new();
    /// <summary>A screen changed (a secret opened): drawn again when next seen.</summary>
    public static void Forget(int screen) { foreach (var k in s_small.Keys.Where(k => k.Screen == screen).ToArray()) s_small.Remove(k); }

    private readonly Source _is;
    private int _col, _row;
    private bool _close;
    private float _x = -1, _y;                               // the closer view's corner, in the land's pixels
    private uint[] _px;
    private string _drawn;
    private Rectangle _where;
    private Point _cell;

    public LandMapScreen(Source source) => (_is, _col, _row) = (source, source.At % 16, source.At / 16);

    private bool IsPlain => _is.Way is LandMap.Squares or LandMap.Plain;
    private bool Shows(int s) => _is.Way == LandMap.All || _is.Seen(s);

    public override void Update(UiInput input)
    {
        if (Closes(input)) { Close(); return; }
        if (input.Left) _col = Math.Max(0, _col - 1);
        if (input.Right) _col = Math.Min(Across - 1, _col + 1);
        if (input.Up) _row = Math.Max(0, _row - 1);
        if (input.Down) _row = Math.Min(Down - 1, _row + 1);
        if (IsPlain) return;
        if (input.Confirm || input.Wheel > 0 && !_close || input.Wheel < 0 && _close) { _close = !_close; _drawn = null; _x = -1; }
        if (input.Click && !_close && _where.Contains(input.Mouse) && _cell.X > 0)
            (_col, _row) = (Math.Clamp((input.Mouse.X - _where.X) / _cell.X, 0, Across - 1), Math.Clamp((input.Mouse.Y - _where.Y) / _cell.Y, 0, Down - 1));
    }

    private uint[] Small(int s, int w, int h)
    {
        if (s_small.TryGetValue((_is.Nes, w, s), out var px)) return px;
        if (s_small.Count > 600) s_small.Clear();            // (the window changed its size many times)
        return s_small[(_is.Nes, w, s)] = Shrink(_is.Picture(s), ScreenW, ScreenH, w, h);
    }

    private static readonly uint s_unknown = Rgb(0x1A, 0x17, 0x14), s_line = Rgb(0x26, 0x21, 0x1B),
        s_seen = Rgb(0xE0, 0xC8, 0x90), s_dim = Rgb(0x2E, 0x28, 0x21);

    public override void Draw(UiPainter p)
    {
        p.Background();
        float S = p.S;
        int fine = Fine(p), foot = (int)(84 * S), head = (int)(58 * S);
        int w = p.Width, h = p.Height - foot - head;
        p.TextCentered("Hyrule", p.Width / 2f, 12 * S, UiTheme.Gold, UiTextSize.Title);
        if (_close) Closer(p, new Rectangle(0, head, w, h), fine); else Whole(p, new Rectangle(0, head, w, h), fine);

        int at = _row * 16 + _col;
        var found = _is.Marks && _is.Seen(at) ? _is.Inside(at) : null;
        string name = at == _is.At ? "You are here" : !_is.Seen(at) && _is.Way != LandMap.All ? "Not explored yet" : "";
        if (found != null) name += (name == "" ? "" : "  -  ") + found.Name;
        if (_is.Way != LandMap.Plain)
            foreach (var hidden in _is.Hidden) if (hidden.S == at) name += (name == "" ? "" : "  -  ") + Hints.Called(hidden.What);
        p.TextCentered(name, p.Width / 2f, p.Height - foot + 10 * S, UiTheme.Text);
        if (_is.Way == LandMap.Plain) p.Hints(24 * S, p.Height - 36 * S, (Back, "Back"));
        else if (IsPlain) p.Hints(24 * S, p.Height - 36 * S, (Arrows, "Look around"), (Back, "Back"));
        else p.Hints(24 * S, p.Height - 36 * S, (Arrows, "Look around"), (Ok, _close ? "The whole land" : "Closer"), (Back, "Back"));
    }

    // All of it, as wide as the window.
    private void Whole(UiPainter p, Rectangle room, int fine)
    {
        float S = p.S;
        int cw = Math.Min((room.Width - (int)(24 * S)) / fine / Across, room.Height / fine / Down * 16 / 11), ch = cw * 11 / 16, w = cw * Across, h = ch * Down;
        _cell = new Point(cw * fine, ch * fine);
        _where = new Rectangle(room.X + (room.Width - w * fine) / 2, room.Y + (room.Height - h * fine) / 2, w * fine, h * fine);
        bool plain = _is.Way == LandMap.Plain, squares = _is.Way == LandMap.Squares;
        string key = $"{cw}";
        if (_drawn != key)
        {
            // as many screens as there is time for each frame: the map is there at once, and fills in within a moment
            if (_px == null || _px.Length != w * h) { _px = new uint[w * h]; Array.Fill(_px, plain ? Rgb(0x74, 0x74, 0x74) : s_unknown); _done = 0; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (; _done < Across * Down && clock.ElapsedMilliseconds < 14; _done++)
            {
                int s = _done, x = s % 16 * cw, y = s / 16 * ch;
                if (plain) continue;
                if (squares)
                {
                    int gap = Math.Max(1, cw / 40);
                    Fill(_px, w, h, x + gap, y + gap, cw - gap * 2, ch - gap * 2, _is.Seen(s) ? s_seen : s_dim);
                    continue;
                }
                if (Shows(s)) Stamp(_px, w, h, Small(s, cw, ch), cw, ch, x, y);
                else { Fill(_px, w, h, x, y, cw, 1, s_line); Fill(_px, w, h, x, y, 1, ch, s_line); }
            }
            if (_done == Across * Down) { _drawn = key; _done = 0; }
        }
        p.Fill(new Rectangle(_where.X - 2, _where.Y - 2, _where.Width + 4, _where.Height + 4), UiTheme.GoldDark);
        p.Pixels(w, h, _px, _where);
        if (_is.Marks && !plain)
            for (int s = 0; s < Across * Down; s++) if (_is.Seen(s) && _is.Inside(s) is { } place) Mark(p, place, _where.X + (s % 16 + place.X) * _cell.X, _where.Y + (s / 16 + place.Y) * _cell.Y, _cell.Y * 0.42f);
        if (!plain)
            foreach (var (s, x, y, what) in _is.Hidden) Sign(p, what, _where.X + (s % 16 + (x + 0.5f) / 16) * _cell.X, _where.Y + (s / 16 + (y + 0.5f) / 11) * _cell.Y, _cell.Y * 0.36f);
        LinkAt(p, _where.X + (_is.At % 16 + _is.Link.X) * _cell.X, _where.Y + (_is.At / 16 + _is.Link.Y) * _cell.Y, _cell.Y * (plain || squares ? 0.3f : 0.17f));
        if (!plain) p.Frame(new Rectangle(_where.X + _col * _cell.X, _where.Y + _row * _cell.Y, _cell.X, _cell.Y), UiTheme.Text, Math.Max(2, (int)(2 * S)));
    }
    private int _done;

    // The land's own pixels, whole ones, around the screen chosen.
    private void Closer(UiPainter p, Rectangle room, int fine)
    {
        int zoom = Math.Max(1, (int)Math.Round(p.S * 1.4f / fine)), w = room.Width / fine / zoom, h = room.Height / fine / zoom, landW = Across * ScreenW, landH = Down * ScreenH;
        float ax = Math.Clamp(_col * ScreenW + ScreenW / 2 - w / 2, 0, Math.Max(0, landW - w)), ay = Math.Clamp(_row * ScreenH + ScreenH / 2 - h / 2, 0, Math.Max(0, landH - h));
        if (_x < 0) (_x, _y) = (ax, ay);
        (_x, _y) = (_x + (ax - _x) * 0.22f, _y + (ay - _y) * 0.22f);
        if (Math.Abs(ax - _x) + Math.Abs(ay - _y) < 1) (_x, _y) = (ax, ay);
        int left = (int)_x, top = (int)_y;
        string key = $"c{left},{top},{w},{h}";
        if (_drawn != key || _px == null || _px.Length != w * h)
        {
            _px = _px?.Length == w * h ? _px : new uint[w * h];
            Array.Fill(_px, s_unknown);
            for (int row = top / ScreenH; row < Down && row * ScreenH < top + h; row++)
                for (int col = left / ScreenW; col < Across && col * ScreenW < left + w; col++)
                {
                    int s = row * 16 + col, x = col * ScreenW - left, y = row * ScreenH - top;
                    if (Shows(s)) Stamp(_px, w, h, Small(s, ScreenW, ScreenH), ScreenW, ScreenH, x, y);
                    else { Fill(_px, w, h, x, y, ScreenW, 1, s_line); Fill(_px, w, h, x, y, 1, ScreenH, s_line); }
                }
            _drawn = key;
        }
        int unit = zoom * fine;
        var at = new Rectangle(room.X + (room.Width - w * unit) / 2, room.Y + (room.Height - h * unit) / 2, w * unit, h * unit);
        p.Pixels(w, h, _px, at);
        p.Clip(at);
        float X(float x) => at.X + (x - left) * unit;
        float Y(float y) => at.Y + (y - top) * unit;
        if (_is.Marks)
            for (int s = 0; s < Across * Down; s++)
                if (_is.Seen(s) && _is.Inside(s) is { } place) Mark(p, place, X((s % 16 + place.X) * ScreenW), Y((s / 16 + place.Y) * ScreenH), 26 * unit);
        foreach (var (s, x, y, what) in _is.Hidden) Sign(p, what, X(s % 16 * ScreenW + x * 16 + 8), Y(s / 16 * ScreenH + y * 16 + 8), 16 * unit);
        LinkAt(p, X((_is.At % 16 + _is.Link.X) * ScreenW), Y((_is.At / 16 + _is.Link.Y) * ScreenH), 10 * unit);
        p.Frame(new Rectangle((int)X(_col * ScreenW), (int)Y(_row * ScreenH), ScreenW * unit, ScreenH * unit), UiTheme.Text, Math.Max(2, (int)(2 * p.S)));
        p.Clip(null);
    }

    // A dungeon: its number on a dark sign. Anything else he went into: a small one, gold for a shop.
    private static void Mark(UiPainter p, Place place, float x, float y, float size)
    {
        if (place.Level == 0)
        {
            int d = Math.Max(6, (int)(size * 0.32f));
            p.Fill(new Rectangle((int)x - d / 2 - 2, (int)y - d / 2 - 2, d + 4, d + 4), new Color(0, 0, 0));
            p.Fill(new Rectangle((int)x - d / 2, (int)y - d / 2, d, d), place.IsShop ? UiTheme.Gold : new Color(0x9C, 0xC8, 0xF8));
            return;
        }
        var box = new Rectangle((int)(x - size / 2), (int)(y - size / 2), (int)size, (int)size);
        p.Fill(box, new Color(0x18, 0x10, 0x08));
        p.Frame(box, UiTheme.Gold, Math.Max(1, (int)(size / 14)));
        string text = $"{place.Level}";
        float zoom = size * 0.80f / p.LineHeight(UiTextSize.Normal);
        p.Text(text, x - p.Measure(text, UiTextSize.Normal).X * zoom / 2, y - p.LineHeight(UiTextSize.Normal) * zoom / 2, UiTheme.Gold, UiTextSize.Normal, zoom);
    }
}

/// <summary>
/// A dungeon's map: the rooms Link was in, as they are; with its map, a square for each of the others; with its compass, those rooms too,
/// dark until he comes, and where the Triforce lies. Closer with a button, as the land's.
/// </summary>
public sealed class DungeonMapScreen : FarMap
{
    private readonly Dungeon _dungeon;
    private readonly bool _pictures, _dark, _hints;
    private readonly int _col, _row, _cols, _rows;
    private readonly int[] _rooms;
    private uint[] _px;
    private int _done, _made;
    private int _x, _y;                                      // the room chosen, from the first column and row
    private bool _close;
    private float _left = float.NaN, _top;                   // the closer view's corner, in the rooms' pixels
    private string _drawn;
    private Rectangle _where;
    private Point _cell;
    private readonly Dictionary<int, uint[]> _large = new();

    /// <param name="pictures">The rooms themselves (else squares, as in the first game).</param>
    /// <param name="dark">With the compass, the rooms he has not seen too.</param>
    /// <param name="hints">The walls to bomb, in the rooms he has seen.</param>
    public DungeonMapScreen(Dungeon dungeon, bool pictures, bool dark, bool hints)
    {
        (_dungeon, _pictures, _dark, _hints) = (dungeon, pictures, dark, hints);
        _rooms = dungeon.Rooms.OrderBy(r => r).ToArray();
        (_col, _row) = (_rooms.Min(r => r % 16), _rooms.Min(r => r / 16));
        (_cols, _rows) = (_rooms.Max(r => r % 16) - _col + 1, _rooms.Max(r => r / 16) - _row + 1);
        int from = _rooms.Contains(dungeon.Above) ? dungeon.Above : dungeon.First;
        (_x, _y) = (from % 16 - _col, from / 16 - _row);
    }

    public override void Update(UiInput input)
    {
        if (Closes(input) || input.Confirm && !_pictures) { Close(); return; }
        if (input.Left) _x = Math.Max(0, _x - 1);
        if (input.Right) _x = Math.Min(_cols - 1, _x + 1);
        if (input.Up) _y = Math.Max(0, _y - 1);
        if (input.Down) _y = Math.Min(_rows - 1, _y + 1);
        if (!_pictures) return;
        if (input.Confirm || input.Wheel > 0 && !_close || input.Wheel < 0 && _close) { _close = !_close; _drawn = null; _px = null; _left = float.NaN; }
        if (input.Click && !_close && _where.Contains(input.Mouse) && _cell.X > 0)
            (_x, _y) = (Math.Clamp((input.Mouse.X - _where.X) / _cell.X, 0, _cols - 1), Math.Clamp((input.Mouse.Y - _where.Y) / _cell.Y, 0, _rows - 1));
    }

    private bool Known(int id) => _dungeon.WasIn(id) || _dungeon.HasMap;
    // Its picture is shown (else a plain square, if anything).
    private bool Drawn(int id) => _pictures && (_dungeon.WasIn(id) || _dungeon.HasMap && _dark && _dungeon.HasCompass);
    private uint[] Large(int id) => _large.TryGetValue(id, out var px) ? px : _large[id] = _dungeon.WasIn(id) ? _dungeon.PictureOf(id, true) : Darkened(_dungeon.PictureOf(id, true));

    private static readonly uint s_blue = Rgb(0x50, 0x58, 0xE0), s_seen = Rgb(0xE0, 0xC8, 0x90), s_way = Rgb(0xA8, 0x90, 0x60);

    // A room not seen yet: what there is, in the dark.
    private static uint[] Darkened(uint[] px)
    {
        for (int i = 0; i < px.Length; i++)
        {
            uint c = px[i];
            int grey = (int)((c & 255) * 3 + (c >> 8 & 255) * 6 + (c >> 16 & 255)) / 10;
            px[i] = Rgb(((int)(c & 255) + grey) * 15 / 100, ((int)(c >> 8 & 255) + grey) * 17 / 100, ((int)(c >> 16 & 255) + grey) * 26 / 100);
        }
        return px;
    }

    public override void Draw(UiPainter p)
    {
        p.Background();
        float S = p.S;
        int fine = Fine(p), head = (int)(58 * S), foot = (int)(84 * S);
        var room = new Rectangle(0, head, p.Width, p.Height - head - foot);
        p.TextCentered($"Level-{_dungeon.Level}", p.Width / 2f, 12 * S, UiTheme.Gold, UiTextSize.Title);
        int cw = Math.Min(Math.Min((p.Width - (int)(48 * S)) / fine / _cols, room.Height / fine / _rows * 16 / 11), RomReader.ScreenW * 2);
        if (_close) Closer(p, room, fine, cw); else Whole(p, room, fine, cw);

        int at = (_y + _row) * 16 + _x + _col;
        string have = (_dungeon.HasMap, _dungeon.HasCompass) switch { (true, true) => "Map and compass", (true, false) => "Map", (false, true) => "Compass", _ => "No map yet: only the rooms you have been in" };
        string name = at == _dungeon.Above ? "You are here" : _dungeon.HasMap && _rooms.Contains(at) && !_dungeon.WasIn(at) ? "Not explored yet" : "";
        p.TextCentered(name == "" ? have : have + "  -  " + name, p.Width / 2f, p.Height - foot + 10 * S, UiTheme.Text);
        if (_pictures) p.Hints(24 * S, p.Height - 36 * S, (Arrows, "Look around"), (Ok, _close ? "The whole dungeon" : "Closer"), (Back, "Back"));
        else p.Hints(24 * S, p.Height - 36 * S, (Arrows, "Look around"), (Back, "Back"));
    }

    // All of it, as large as it fits.
    private void Whole(UiPainter p, Rectangle room, int fine, int cw)
    {
        int ch = cw * 11 / 16, w = cw * _cols, h = ch * _rows;
        var at = _where = new Rectangle(room.X + (room.Width - w * fine) / 2, room.Y + (room.Height - h * fine) / 2, w * fine, h * fine);
        _cell = new Point(cw * fine, ch * fine);
        if (_px == null || _made != cw || _px.Length != w * h) (_px, _made, _done) = (new uint[w * h], cw, 0);      // (clear: the background shows)
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (; _done < _rooms.Length && clock.ElapsedMilliseconds < 14; _done++)
        {
            int id = _rooms[_done], x = (id % 16 - _col) * cw, y = (id / 16 - _row) * ch;
            if (Drawn(id)) Stamp(_px, w, h, cw <= RomReader.ScreenW ? Shrink(Large(id), RomReader.ScreenW, RomReader.ScreenH, cw, ch) : Grown(Large(id), cw, ch), cw, ch, x, y);
            else if (Known(id)) Plain(_px, w, h, id, x, y, cw, ch);
        }
        p.Pixels(w, h, _px, at);
        Signs(p, at.X, at.Y, cw * fine, ch * fine);
        p.Frame(new Rectangle(at.X + _x * _cell.X, at.Y + _y * _cell.Y, _cell.X, _cell.Y), UiTheme.Text, Math.Max(2, (int)(2 * p.S)));
    }

    // The rooms' own pixels, whole ones, around the room chosen.
    private void Closer(UiPainter p, Rectangle room, int fine, int cw)
    {
        const int RW = RomReader.ScreenW, RH = RomReader.ScreenH;
        // (closer than all of it by half at least: a small dungeon is large already)
        int zoom = Math.Max(Math.Max(1, (int)Math.Round(p.S * 1.4f / fine)), (cw * 3 / 2 + RW - 1) / RW), w = room.Width / fine / zoom, h = room.Height / fine / zoom;
        // around that room; as far as the walls, or in the middle where all of it fits
        static float Aim(int cell, int size, int view, int all) => view >= all ? (all - view) / 2 : Math.Clamp(cell * size + size / 2 - view / 2, 0, all - view);
        float ax = Aim(_x, RW, w, _cols * RW), ay = Aim(_y, RH, h, _rows * RH);
        if (float.IsNaN(_left)) (_left, _top) = (ax, ay);
        (_left, _top) = (_left + (ax - _left) * 0.22f, _top + (ay - _top) * 0.22f);
        if (Math.Abs(ax - _left) + Math.Abs(ay - _top) < 1) (_left, _top) = (ax, ay);
        int left = (int)Math.Floor(_left), top = (int)Math.Floor(_top);
        string key = $"{left},{top},{w},{h}";
        if (_drawn != key || _px == null || _px.Length != w * h)
        {
            if (_px?.Length != w * h) _px = new uint[w * h]; else Array.Clear(_px);
            foreach (int id in _rooms)
            {
                int x = (id % 16 - _col) * RW - left, y = (id / 16 - _row) * RH - top;
                if (x <= -RW || y <= -RH || x >= w || y >= h) continue;
                if (Drawn(id)) Stamp(_px, w, h, Large(id), RW, RH, x, y);
                else if (Known(id)) Plain(_px, w, h, id, x, y, RW, RH);
            }
            _drawn = key;
        }
        int unit = zoom * fine;
        var at = new Rectangle(room.X + (room.Width - w * unit) / 2, room.Y + (room.Height - h * unit) / 2, w * unit, h * unit);
        p.Pixels(w, h, _px, at);
        p.Clip(at);
        Signs(p, at.X - left * unit, at.Y - top * unit, RW * unit, RH * unit);
        p.Frame(new Rectangle(at.X + (_x * RW - left) * unit, at.Y + (_y * RH - top) * unit, RW * unit, RH * unit), UiTheme.Text, Math.Max(2, (int)(2 * p.S)));
        p.Clip(null);
    }

    // A square for a room, with the ways out he knows.
    private void Plain(uint[] px, int w, int h, int id, int x, int y, int cw, int ch)
    {
        int gap = Math.Max(2, cw / 24), hole = ch / 5;
        bool seen = _dungeon.WasIn(id);
        Fill(px, w, h, x + gap, y + gap, cw - gap * 2, ch - gap * 2, seen ? s_seen : s_blue);
        if (!seen) return;
        foreach (var side in new[] { Facing.Up, Facing.Down, Facing.Left, Facing.Right })
            if (_dungeon.IsWay(id, side))
                Fill(px, w, h, side == Facing.Left ? x : side == Facing.Right ? x + cw - gap : x + (cw - hole) / 2, side == Facing.Up ? y : side == Facing.Down ? y + ch - gap : y + (ch - hole) / 2,
                    side is Facing.Up or Facing.Down ? hole : gap, side is Facing.Up or Facing.Down ? gap : hole, s_way);
    }

    // The Triforce, the walls to bomb and Link, on rooms of cw x ch pixels of the screen.
    private void Signs(UiPainter p, float left, float top, int cw, int ch)
    {
        float X(int id) => left + (id % 16 - _col + 0.5f) * cw;
        float Y(int id) => top + (id / 16 - _row + 0.5f) * ch;
        if (_dungeon.HasCompass && _dungeon.TriforceRoom is >= 0 and var goal && !_dungeon.IsWon) Triforce(p, X(goal), Y(goal), ch * (_close ? 0.25f : 0.5f));
        if (_hints)
            foreach (int id in _rooms.Where(_dungeon.WasIn))
                foreach (var side in _dungeon.WallsToBomb(id))
                {
                    var (sx, sy) = Ways.Speed(side, 1);
                    Sign(p, Hidden.Bomb, X(id) + sx * cw * 0.5f, Y(id) + sy * ch * 0.5f, ch * (_close ? 0.14f : 0.24f));     // (on the wall itself: the two rooms' is one)
                }
        if (!_rooms.Contains(_dungeon.Above)) return;
        var (lx, ly) = _dungeon.LinkIn;
        LinkAt(p, X(_dungeon.Above) + (lx - 0.5f) * cw, Y(_dungeon.Above) + (ly - 0.5f) * ch, ch * (_close ? 0.07f : _pictures ? 0.12f : 0.3f));
    }

    private static uint[] Grown(uint[] from, int w, int h)
    {
        var to = new uint[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) to[y * w + x] = from[y * RomReader.ScreenH / h * RomReader.ScreenW + x * RomReader.ScreenW / w];
        return to;
    }

    private void Triforce(UiPainter p, float x, float y, float size)
    {
        bool bright = Age % 0.8 < 0.4;
        int rows = Math.Max(6, (int)(size * 0.8f));
        for (int i = -3; i < rows + 3; i++)                  // a dark rim, then the piece itself
        {
            float half = (i + 4) * size / 2 / rows + 2;
            p.Fill(new Rectangle((int)(x - half), (int)(y - rows / 2f + i), (int)(half * 2), 1), new Color(0, 0, 0));
        }
        for (int i = 0; i < rows; i++)
        {
            float half = (i + 0.5f) * size / 2 / rows;
            p.Fill(new Rectangle((int)(x - half), (int)(y - rows / 2f + i), Math.Max(1, (int)(half * 2)), 1), bright ? new Color(0xFF, 0xE0, 0x60) : new Color(0xE8, 0x40, 0x28));
        }
    }
}
