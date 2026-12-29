using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// The land's hidden ways: walls to bomb, trees to burn, rocks and graves to push, statues that wake. Where they are and
/// what they hide comes from the player's file; what was opened is kept in the game file.
/// </summary>
public sealed class Secrets
{
    public const byte Way = 0x0C, Floor = 0x0E, Stairs = 0x12, Rock = 0x26, Wall = 0x27, Tree = 0x28, Grave = 0x29, PlainGrave = 0x14, Statue = 0x2C;
    private const int Bracelet = 0x14, PushFrames = 14, SlideFrames = 32;

    private readonly ModContext _ctx;
    private readonly RomReader _rom;
    private readonly int _top;                                   // the first screen's top, in pixels
    private readonly Action<int> _changed;                       // a screen's squares are others: walls and pictures again
    private readonly Func<int, int, int, ModImage> _pieceOf;     // a square's picture, as it is shown
    private readonly List<(int S, int X, int Y, byte Square)> _spots = new();
    private readonly HashSet<int> _woken = new();                // statues that walked off: back when Link is far
    private readonly Dictionary<int, int> _ghosts = new();       // a grave touched: not again before a while
    private string _applied = "";
    private ModImage _braceletImage;
    private int _pushed, _pushAt = -1, _frame;
    private (int S, int X, int Y, int Way, int Left, ModImage Image)? _slide;

    public Secrets(ModContext ctx, RomReader rom, int top, Action<int> changed, Func<int, int, int, ModImage> pieceOf)
    {
        (_ctx, _rom, _top, _changed, _pieceOf) = (ctx, rom, top, changed, pieceOf);
        Search();
    }

    /// <summary>The other quest is about to be read: the land as the file has it. Then what that one hides (<see cref="Search"/>).</summary>
    public void Forget()
    {
        var touched = Entries(_applied).Select(e => e.S).Concat(_woken.Select(k => k >> 8)).Distinct().ToList();
        (_applied, _slide, _pushed) = ("", null, 0);
        _woken.Clear();
        _ghosts.Clear();
        foreach (int s in touched) { _rom.Restore(s); _changed(s); }
    }

    public void Search()
    {
        _spots.Clear();
        _statues = s_statues.Where(s => StatueOver(s) is var (x, y) && _rom.SquareAt(s, x, y) == Statue).ToArray();
        for (int s = 0; s < 128; s++)
        {
            if (_rom.InsideOf(s) == 0 || !_rom.Hides(s) || Ponds.Contains(s)) continue;
            var q = _rom.SquaresOf(s);
            for (int i = 0; i < q.Length; i++)
                if (q[i] is Rock or Wall or Tree or Grave) _spots.Add((s, i % 16, i / 16, q[i]));
        }
    }

    public int Count => _spots.Count;
    /// <summary>What is still hidden: the screen, the square, and what opens it.</summary>
    public IEnumerable<(int S, int X, int Y, Hidden What)> StillHidden()
    {
        foreach (var (s, x, y, square) in _spots)
            if (!IsOpen(s)) yield return (s, x, y, square switch { Wall => Hidden.Bomb, Tree => Hidden.Burn, Grave => Hidden.Grave, _ => Hidden.Rock });
        foreach (int s in _statues)
        {
            var (x, y) = StatueOver(s);
            if (s == 0x24 ? !_ctx.FileData.Get("Bracelet", false) : _rom.InsideOf(s) != 0 && _rom.Hides(s) && !IsOpen(s)) yield return (s, x, y, Hidden.Statue);
        }
        foreach (int s in Ponds) if (!IsOpen(s)) { var (x, y) = _rom.RecorderStairs; yield return (s, x, y, Hidden.Recorder); }
    }
    private static readonly int[] s_statues = { 0x0B, 0x1C, 0x22, 0x24, 0x34, 0x3D, 0x4E };
    private int[] _statues = Array.Empty<int>();                 // (those there in the quest played)
    /// <summary>The screens whose hidden way this game file has opened.</summary>
    public int Uncovered => Entries(Opened).Select(e => e.S).Distinct().Count(s => _rom.InsideOf(s) != 0);

    private string Opened { get => _ctx.FileData.Get("Opened", ""); set => _ctx.FileData.Set("Opened", value); }
    private bool IsOpen(int s) => _applied.Contains($"{s:X2}", StringComparison.Ordinal) && Entries(_applied).Any(e => e.S == s);
    private static IEnumerable<(int S, char How)> Entries(string opened) =>
        opened.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(e => e.Length == 3).Select(e => (Convert.ToInt32(e[..2], 16), e[2]));

    /// <summary>A screen's stairs are there from now on (a road taken from another cave comes out of them), its rock out of the
    /// way: some have others all around, and Link would be shut in.</summary>
    public void OpenStairs(int s)
    {
        if (IsOpen(s)) return;
        var rock = _spots.FirstOrDefault(p => p.S == s && p.Square == Rock);
        Add(s, rock.Square == Rock && rock.Y > 0 && _rom.SquareAt(s, rock.X, rock.Y - 1) == Floor ? 'U' : 'S');
    }

    // Where the recorder uncovers something: in the first quest a pond that runs dry, in the second ten other screens. (The game has
    // them in one list, the pond first.)
    private IReadOnlyList<int> Ponds => _rom.RecorderScreens;
    /// <summary>The recorder is played on a screen. True: it did something there.</summary>
    public bool Played(int s)
    {
        if (!Ponds.Contains(s)) return false;
        if (!IsOpen(s)) { var (x, y) = _rom.RecorderStairs; Found(s, x, y); Add(s, 'P'); }
        return true;
    }

    private void Add(int s, char how)
    {
        Opened = (Opened + $" {s:X2}{how}").Trim();
        Sync();
    }

    /// <summary>The land as the game file played has it (another one may have been loaded).</summary>
    public void Sync()
    {
        string now = Opened;
        if (now == _applied) return;
        var touched = Entries(_applied).Concat(Entries(now)).Select(e => e.S).Distinct().ToList();
        foreach (int s in touched) _rom.Restore(s);
        _woken.RemoveWhere(k => touched.Contains(k >> 8));
        _applied = now;
        foreach (var (s, how) in Entries(now)) Apply(s, how);
        foreach (int s in touched) _changed(s);
    }

    private void Apply(int s, char how)
    {
        var spot = _spots.FirstOrDefault(p => p.S == s);
        var (sx, sy) = _rom.StairsOf(s);
        switch (how)
        {
            case 'O': _rom.Change(s, spot.X, spot.Y, spot.Square == Wall ? Way : Stairs); break;
            case 'A': var (ax, ay) = StatueOver(s); _rom.Change(s, ax, ay, Stairs); break;
            case 'P':
                // (where there is water, it is a pond, and runs dry)
                (sx, sy) = _rom.RecorderStairs;
                if (Look.IsWet(_rom.SquareAt(s, sx, sy))) for (int i = 0; i < 176; i++) if (Look.IsWet(_rom.SquareAt(s, i % 16, i / 16))) _rom.Change(s, i % 16, i / 16, Floor);
                _rom.Change(s, sx, sy, Stairs);
                break;
            case 'S': _rom.Change(s, sx, sy, Stairs); break;
            case 'U' or 'D':
                _rom.Change(s, spot.X, spot.Y, Floor);
                _rom.Change(s, spot.X, spot.Y + (how == 'U' ? -1 : 1), spot.Square);
                _rom.Change(s, sx, sy, Stairs);
                break;
        }
    }

    // The statues that stand on something: the game has these places in its code.
    private static (int X, int Y) StatueOver(int s) => s switch
    {
        0x24 => (14, 4), 0x0B => (11, 4), 0x1C => (11, 4), 0x22 => (3, 4), 0x34 => (4, 4), 0x3D => (9, 4), 0x4E => (10, 4), _ => (-1, -1)
    };

    /// <summary>A frame with Link on the land. <paramref name="held"/>: the buttons down.</summary>
    public void Update(Buttons held)
    {
        _frame++;
        if (_frame % 30 == 0) Sync();
        Slide();
        Blows();
        int lx = Game.Link.X + 8, ly = Game.Link.Y + 14 - _top;      // the middle of his feet's body
        if (_frame % 30 == 0) Far(lx / 256, ly / 176);
        DrawBracelet(lx, ly);
        var way = (held & Buttons.Up) != 0 ? Facing.Up : (held & Buttons.Down) != 0 ? Facing.Down : (held & Buttons.Left) != 0 ? Facing.Left : (held & Buttons.Right) != 0 ? Facing.Right : (Facing?)null;
        if (way is not { } to || Game.Link.State != LinkState.Ground || _slide != null) { _pushed = 0; return; }
        int ax = lx + (to == Facing.Left ? -13 : to == Facing.Right ? 13 : 0), ay = ly + (to == Facing.Up ? -12 : to == Facing.Down ? 14 : 0);
        if (ax < 0 || ay < 0 || ax >= 4096 || ay >= 1408) return;
        int at = ay / 16 << 8 | ax / 16, s = ay / 176 * 16 + ax / 256, x = ax / 16 % 16, y = ay / 16 % 11;
        if (at != _pushAt) (_pushAt, _pushed) = (at, 0);
        byte square = _rom.SquareAt(s, x, y);
        if (square is not (Rock or Grave or Statue or PlainGrave)) { _pushed = 0; return; }
        if (++_pushed < PushFrames) return;
        _pushed = 0;
        if (square == Statue) Wake(s, x, y);
        else if (square == PlainGrave) Haunt(s, x, y);
        else if (to is Facing.Up or Facing.Down && Math.Abs(ax % 16 - 8) <= 6 && !IsOpen(s) && _spots.Any(p => p.S == s && p.X == x && p.Y == y)
            && (square == Grave || Game.Items[Equipment.Gloves].Level > 0))
        {
            _slide = (s, x, y, to == Facing.Up ? -1 : 1, SlideFrames, _pieceOf(s, x, y));
            _rom.Change(s, x, y, Floor);
            _changed(s);
            Game.Sound.PlayEffect(SoundEffect.HeavyPush);
        }
    }

    private void Slide()
    {
        if (_slide is not { } m) return;
        int left = m.Left - 1;
        Game.Graphics.DrawWorld(m.Image, 0, m.S % 16 * 256 + m.X * 16, _top + m.S / 16 * 176 + m.Y * 16 + m.Way * (SlideFrames - left) / 2, 2);
        _slide = left > 0 ? m with { Left = left } : null;
        if (left > 0) return;
        Found(m.S, m.X, m.Y);
        Add(m.S, m.Way < 0 ? 'U' : 'D');
    }

    // Bombs going off, and flames, beside what they open.
    private void Blows()
    {
        foreach (var a in Game.Actors.Ancillas)
        {
            bool blast = a.Id == AncillaId.Bomb && Game.Effects.IsExploding(a), fire = a.Id is AncillaId.LampFlame or AncillaId.FireRodShot;
            if (!blast && !fire) continue;
            var (cx, cy) = blast ? (a.X, a.Y) : (a.X + 8, a.Y + 8);
            int reach = blast ? 24 : 15;
            foreach (var p in _spots)
            {
                if (p.Square != (blast ? Wall : Tree) || IsOpen(p.S)) continue;
                int dx = cx - (p.S % 16 * 256 + p.X * 16 + 8), dy = cy - (_top + p.S / 16 * 176 + p.Y * 16 + 8);
                if (Math.Abs(dx) >= reach || Math.Abs(dy) >= reach) continue;
                Found(p.S, p.X, p.Y);
                Add(p.S, 'O');
                return;
            }
        }
    }

    private void Found(int s, int x, int y)
    {
        Game.Sound.PlayEffect(SoundEffect.Secret);
        _ctx.Log($"Screen {s:X2}: the way hidden at {x},{y} is open");
    }

    // A statue touched comes alive; what it stood on shows.
    private void Wake(int s, int x, int y)
    {
        _woken.Add(s << 8 | y << 4 | x);
        bool over = (x, y) == StatueOver(s);
        if (over && s != 0x24) { Found(s, x, y); Add(s, 'A'); }
        else
        {
            if (over && !_ctx.FileData.Get("Bracelet", false)) Found(s, x, y);
            _rom.Change(s, x, y, Floor);
            _changed(s);
        }
        Game.Sprites[SpriteId.ArmosStatue].Spawn(s % 16 * 256 + x * 16, _top + s / 16 * 176 + y * 16);
    }

    private void Haunt(int s, int x, int y)
    {
        int key = s << 8 | y << 4 | x;
        if (_ghosts.TryGetValue(key, out int since) && _frame - since < 600) return;
        if (Game.Sprites[SpriteId.Poe].Instances.Count() >= 4) return;
        _ghosts[key] = _frame;
        Game.Sprites[SpriteId.Poe].Spawn(s % 16 * 256 + x * 16, _top + s / 16 * 176 + y * 16);
    }

    // The statues stand again once Link is two screens away.
    private void Far(int sx, int sy)
    {
        foreach (int s in _woken.Select(k => k >> 8).Distinct().Where(s => Math.Max(Math.Abs(s % 16 - sx), Math.Abs(s / 16 - sy)) > 1).ToList())
        {
            _woken.RemoveWhere(k => k >> 8 == s);
            _rom.Restore(s);
            foreach (var (o, how) in Entries(_applied)) if (o == s) Apply(s, how);
            _changed(s);
        }
    }

    private void DrawBracelet(int lx, int ly)
    {
        const int S = 0x24;
        var (x, y) = StatueOver(S);
        if (!_woken.Contains(S << 8 | y << 4 | x) || _ctx.FileData.Get("Bracelet", false)) return;
        int px = S % 16 * 256 + x * 16, py = S / 16 * 176 + y * 16;
        _braceletImage ??= new ModImage(16, 16, _rom.Item(Bracelet));
        Game.Graphics.DrawWorld(_braceletImage, 0, px, _top + py, 2);
        if (Math.Abs(lx - px - 8) > 11 || Math.Abs(ly - py - 8) > 11 || !Game.Link.ReceivePicture(_braceletImage)) return;
        _ctx.FileData.Set("Bracelet", true);
        if (Game.Items[Equipment.Gloves].Level < 1) Game.Items[Equipment.Gloves].Level = 1;
        _ctx.Log("The power bracelet is found: rocks can be pushed");
    }
}
