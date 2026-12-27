using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>Plays its tune. Who hates it hears it; on the land it takes Link to the door of a dungeon he has finished, each time the next one's.</summary>
public sealed class Recorder : ModItemType
{
    private readonly Func<ModImage> _icon;
    private readonly Action _played;
    public Recorder(Func<ModImage> icon, Action played) => (_icon, _played) = (icon, played);

    public override string Id => "Recorder";
    public override string Name => "RECORDER        ";
    public override ModImage Icon => _icon();
    public override int Cooldown => 150;
    public override void Use(ItemUse use)
    {
        Game.Sound.PlayEffect(SoundEffect.Flute);
        Digdogger.Heard++;
        _played();
    }
}

/// <summary>Sends the wizards' own waves.</summary>
public sealed class MagicRod : ModItemType
{
    private readonly Func<ModImage> _icon;
    private readonly WizardWave _wave;
    private Sprite _out;
    public MagicRod(Func<ModImage> icon, WizardWave wave) => (_icon, _wave) = (icon, wave);

    public override string Id => "MagicRod";
    public override string Name => "MAGIC   ROD     ";
    public override ModImage Icon => _icon();
    public override int Cooldown => 24;
    public override void Use(ItemUse use)
    {
        Game.Link.Pose = BodyPose.UsingRod;
        _posed = 14;
        if (_out is { Exists: true }) return;                    // one at a time
        _out = _wave.Send(use.X + use.StepX * 12, use.Y + use.StepY * 12, use.Facing, true);
        Game.Sound.PlayEffect(SoundEffect.CaneMagic);
    }

    private int _posed;
    /// <summary>Each frame.</summary>
    public void Update() { if (_posed > 0 && --_posed == 0) Game.Link.Pose = null; }
}

/// <summary>The ladder: laid by itself over one square of water Link walks into, and picked up again once he is across.</summary>
public sealed class Ladder
{
    private readonly Func<int, int, bool> _isWater;              // by squares
    private readonly Action _changed;                            // the way is free there, or no more
    private int _held;
    private Facing _way;

    public Ladder(Func<int, int, bool> isWater, Action changed) => (_isWater, _changed) = (isWater, changed);

    /// <summary>The square it lies on.</summary>
    public (int X, int Y)? At { get; private set; }
    public void Forget() => At = null;

    /// <summary><paramref name="x"/>, <paramref name="y"/>: Link's place where the squares are counted from.</summary>
    public void Update(Buttons held, int x, int y)
    {
        if (At is { } on)
        {
            // off it with his whole body: taken up; on it, kept in its line
            if (x + 19 < on.X * 16 || x > on.X * 16 + 19 || y + 26 < on.Y * 16 || y + 5 > on.Y * 16 + 15) { At = null; _changed(); }
            else if (_way is Facing.Up or Facing.Down) { if ((held & (Buttons.Up | Buttons.Down)) != 0) Game.Link.X += Math.Sign(on.X * 16 - x); }
            else if ((held & (Buttons.Left | Buttons.Right)) != 0) Game.Link.Y += Math.Sign(on.Y * 16 - 8 - y);
            if ((x + 8) / 16 == on.X && (y + 16) / 16 == on.Y) return;
        }
        Facing? way = (held & Buttons.Up) != 0 ? Facing.Up : (held & Buttons.Down) != 0 ? Facing.Down : (held & Buttons.Left) != 0 ? Facing.Left : (held & Buttons.Right) != 0 ? Facing.Right : null;
        if (way is not { } to || Game.Link.State != LinkState.Ground) { _held = 0; return; }
        int cx = x + 8 + (to == Facing.Left ? -11 : to == Facing.Right ? 11 : 0), cy = y + 16 + (to == Facing.Up ? -12 : to == Facing.Down ? 11 : 0);
        if (cx < 0 || cy < 0 || At == (cx / 16, cy / 16) || !_isWater(cx / 16, cy / 16) || _isWater((x + 8) / 16, (y + 16) / 16)) { _held = 0; return; }
        if (++_held < 6) return;
        (_held, _way, At) = (0, to, (cx / 16, cy / 16));
        _changed();
    }
}

/// <summary>What takes Link over water on the land: his raft, from the two docks to the shore north of them; the ladder; and what waits off the coast.</summary>
public sealed class Crossing
{
    private const int Coast = 0x5F, CoastX = 12, CoastY = 5;
    private static readonly (int Screen, int X, int Y)[] s_docks = { (0x55, 8, 4), (0x3F, 6, 4) };     // (the game has them in its code)

    private readonly ModContext _ctx;
    private readonly RomReader _rom;
    private readonly int _top;
    private readonly Action<int, int, bool> _solid;              // a square of the land: stops Link or not
    private readonly Ladder _ladder;
    private (int X, int Y)? _laid;
    private int _goal = -1, _x;

    public Crossing(ModContext ctx, RomReader rom, int top, Action<int, int, bool> solid)
    {
        (_ctx, _rom, _top, _solid) = (ctx, rom, top, solid);
        _ladder = new Ladder(IsWater, Moved);
    }

    public static ModImage Picture(RomReader rom, int item, bool nes) => ZeldaThings.Item(rom, item, nes);

    private bool IsWater(int x, int y) => x is >= 0 and < 256 && y is >= 0 and < 88 && Look.IsWet(_rom.SquareAt(y / 11 * 16 + x / 16, x % 16, y % 11));

    private void Moved()
    {
        if (_laid is { } was) _solid(was.X, was.Y, true);
        _laid = _ladder.At;
        if (_laid is { } now) _solid(now.X, now.Y, false);
    }

    /// <summary>He is under way: nothing else has a say.</summary>
    public bool Sails => _goal >= 0;

    public void Leave() { if (_laid != null) { _ladder.Forget(); Moved(); } if (Sails) Land(); }

    /// <summary>A frame with Link on the land.</summary>
    public void Update(Buttons held, bool nes)
    {
        int x = Game.Link.X, y = Game.Link.Y - _top;
        if (Sails) { Sail(nes); return; }
        if (_ctx.FileData.Get("Raft", false))
            foreach (var (s, dx, dy) in s_docks)
            {
                int px = s % 16 * 256 + dx * 16, py = s / 16 * 176 + dy * 16, shore = s / 16 * 176 - 16;       // the last square of the screen above
                if (Math.Abs(x - px) > 9 || Game.Link.State != LinkState.Ground) continue;
                bool up = (held & Buttons.Up) != 0 && y <= py - 1 && y >= py - 12, down = (held & Buttons.Down) != 0 && y >= shore - 9 && y <= shore + 4;
                if (!up && !down) continue;
                (_goal, _x) = (up ? shore - 9 : py - 4, px);
                Game.Memory.flag_is_link_immobilized = 1;
                Game.Memory.link_disable_sprite_damage = 1;
                Game.Sound.PlayEffect(SoundEffect.SmallSplash);
                _ctx.Log($"The raft leaves screen {(up ? s : s - 16):X2}");
                return;
            }
        if (_ctx.FileData.Get("Ladder", false)) _ladder.Update(held, x, y);
        if (_ladder.At is { } on) Game.Graphics.DrawWorld(Image(0x0D, nes), 0, on.X * 16, _top + on.Y * 16, 2);
        if (_ctx.FileData.Get("Coast", false)) return;
        int hx = Coast % 16 * 256 + CoastX * 16, hy = Coast / 16 * 176 + CoastY * 16;
        if (Math.Abs(x - hx) > 200 || Math.Abs(y - hy) > 200) return;
        var heart = Image(0x1A, nes);
        Game.Graphics.DrawWorld(heart, 0, hx, _top + hy, 2);
        if (Math.Abs(x - hx) > 11 || Math.Abs(y + 8 - hy) > 12 || !Game.Link.ReceivePicture(heart)) return;
        _ctx.FileData.Set("Coast", true);
        Game.Link.MaxHealth += 8;
        Game.Link.Heal(8);
    }

    private readonly Dictionary<(int, bool), ModImage> _images = new();
    private ModImage Image(int item, bool nes) => _images.TryGetValue((item, nes), out var i) ? i : _images[(item, nes)] = Picture(_rom, item, nes);

    private void Sail(bool nes)
    {
        int y = Game.Link.Y - _top;
        Game.Memory.flag_is_link_immobilized = 1;
        Game.Link.X += Math.Sign(_x - Game.Link.X);
        Game.Link.Y += Math.Sign(_goal - y);
        foreach (int half in new[] { -7, 7 }) Game.Graphics.DrawWorld(Image(0x0C, nes), 0, Game.Link.X + half, Game.Link.Y + 11, 2);   // (two of them: Link is larger here)
        if (y == _goal) Land();
    }

    private void Land()
    {
        _goal = -1;
        Game.Memory.flag_is_link_immobilized = Game.Memory.link_disable_sprite_damage = 0;
    }
}
