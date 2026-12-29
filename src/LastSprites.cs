using System.Text.Json.Serialization;
using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>An eye with wings, and eight small ones that circle around it: only once they are gone does a sword reach it.</summary>
public sealed class Patra : ModSpriteType
{
    internal sealed class State { public double X, Y, DX, DY; public int Turn, Clock; public Held Kept = new(); [JsonIgnore] public Sprite[] Small { get => Kept.Of; set => Kept.Of = value; } }

    private readonly bool _wide;                                 // its circle grows and shrinks; or it turns over in space
    private readonly PatraEye _eye;
    private readonly Art _image;

    public Patra(string id, RomReader rom, int kind, bool wide, PatraEye eye)
    {
        (Id, _wide, _eye, Health) = (id, wide, eye, rom.BlowsFor(kind) * 2);
        _image = new Art(16, 16, rom.Pieces(9, 1, false, 0xF8, 0xFA), 16, 16);
    }

    public override string Id { get; }
    public override int Health { get; }
    public override int ContactDamage => 1;
    public override bool StaysOffScreen => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        s.RecoilTimer = s.StunTimer = 0;
        if (st.Small == null)
        {
            (st.X, st.Y, st.Small) = (s.X, s.Y, new Sprite[8]);
            for (int i = 0; i < 8; i++) st.Small[i] = _eye.Grow(s.X, s.Y);
        }
        st.Clock++;
        s.CheckContactWithLink();
        Digdogger.Drift(ref st.X, ref st.Y, ref st.DX, ref st.DY, ref st.Turn, 0.3, 80, 160, 40, 100);
        (s.X, s.Y) = ((int)st.X, (int)st.Y);
        bool any = false;
        for (int i = 0; i < 8; i++)
        {
            if (st.Small[i] is not { Exists: true, ModType: PatraEye } e || !e.IsAlive && e.State != SpriteState.Initializing) continue;
            any = true;
            double a = st.Clock * Math.PI * 2 / (_wide ? 85 : 68) + i * Math.PI / 4, open = Math.Min(1, st.Clock / 40.0);
            double across = _wide ? 52 - 26 * Math.Cos(st.Clock * Math.PI * 2 / 84) : 45, down = _wide ? across : 45 * Math.Cos(st.Clock * Math.PI * 2 / 152);
            (e.X, e.Y) = ((int)Math.Round(s.X + Math.Cos(a) * across * open), (int)Math.Round(s.Y + Math.Sin(a) * down * open));
        }
        s.Invincible = any;
    }

    public override void Draw(Sprite s) => _image.Draw(0, s.X, s.Y + 5, 2, (s.Data<State>().Clock & 4) != 0, false, Pieces.Flash(s));
}

public sealed class PatraEye : ModSpriteType
{
    private readonly Art _images;
    public PatraEye(RomReader rom)
    {
        Health = rom.BlowsFor(0x25) * 2;
        _images = new Art(8, 32, rom.Pieces(9, 2, false, 0xFC).Concat(rom.Pieces(9, 2, false, 0xFE)).ToArray(), 8, 16);
    }

    public override string Id => "PatraEye";
    public override int Health { get; }
    public override int ContactDamage => 1;
    public override bool StaysOffScreen => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;
    internal Sprite Grow(int x, int y) => Spawn(x, y);

    public override void Update(Sprite s)
    {
        s.RecoilTimer = s.StunTimer = 0;
        s.CheckContactWithLink();
    }

    public override void Draw(Sprite s) => _images.Draw(s.Age >> 2 & 1, s.X + 4, s.Y + 5, 2, false, false, Pieces.Flash(s));
}

/// <summary>A long worm that runs along the squares. Each time it is hit hard enough it loses its last ring; the head goes last.</summary>
public sealed class Lanmola : ModSpriteType
{
    internal sealed class State { public Walk Walk = new(); public List<(int X, int Y)> Trail = new(); public Held Kept = new(); [JsonIgnore] public Sprite[] Rings { get => Kept.Of; set => Kept.Of = value; } public int Left = 4; }

    private const int Whole = 200, Apart = 8;
    private readonly double _speed;
    private readonly int _blows;
    private readonly LanmolaRing _ring;
    private readonly Art _image;

    public Lanmola(string id, RomReader rom, int kind, double speed, LanmolaRing ring)
    {
        (Id, _speed, _ring, _blows) = (id, speed, ring, rom.BlowsFor(kind) * 2);
        _image = new Art(8, 16, rom.Pieces(9, kind == 0x3A ? 2 : 1, false, 0x9E), 8, 16);
    }

    public override string Id { get; }
    public override int Health => Whole;
    public override int ContactDamage => 1;
    public override bool StaysOffScreen => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        s.RecoilTimer = s.StunTimer = 0;
        s.CheckContactWithLink();
        if (st.Rings == null)
        {
            st.Rings = new Sprite[4];
            for (int i = 0; i < 4; i++) st.Rings[i] = _ring.Grow(s.X, s.Y);
        }
        bool hit = s.Health <= Whole - _blows;
        foreach (var r in st.Rings) if (r is { Exists: true } && r.Health <= Whole - _blows) hit = true;
        if (hit)
        {
            s.Health = Whole;
            foreach (var r in st.Rings) if (r is { Exists: true }) r.Health = Whole;
            if (st.Left == 0) { foreach (var r in st.Rings) if (r is { Exists: true }) r.Remove(); s.Kill(); return; }
            var last = st.Rings[--st.Left];
            if (last is { Exists: true }) last.Kill();
            st.Rings[st.Left] = null;
        }
        st.Walk.Step(s, _speed, 0.25);
        // each ring where the head was
        if (st.Trail.Count == 0 || st.Trail[^1] != (s.X, s.Y))
        {
            if (st.Trail.Count > 0)
                while (st.Trail[^1] is var (px, py) && Math.Abs(px - s.X) + Math.Abs(py - s.Y) is > 1 and < 24) st.Trail.Add((px + Math.Sign(s.X - px), py + (px == s.X ? Math.Sign(s.Y - py) : 0)));
            if (st.Trail.Count == 0 || st.Trail[^1] != (s.X, s.Y)) st.Trail.Add((s.X, s.Y));
            if (st.Trail.Count > 80) st.Trail.RemoveRange(0, st.Trail.Count - 48);
        }
        for (int i = 0; i < st.Left; i++)
            if (st.Rings[i] is { Exists: true } r) (r.X, r.Y) = st.Trail[Math.Max(0, st.Trail.Count - 1 - (i + 1) * Apart)];
    }

    public override void Draw(Sprite s)
    {
        var st = s.Data<State>();
        if (st.Rings != null) foreach (var r in st.Rings) if (r is { Exists: true, IsAlive: true }) _ring.Show(r, _speed > 1);
        _image.Draw(0, s.X + 4, s.Y + 5, 2, false, false, Pieces.Flash(s));
    }
}

public sealed class LanmolaRing : ModSpriteType
{
    private readonly Art _red, _blue;
    public LanmolaRing(RomReader rom) => (_red, _blue) = (new Art(8, 16, rom.Pieces(9, 2, false, 0xA0), 8, 16), new Art(8, 16, rom.Pieces(9, 1, false, 0xA0), 8, 16));

    public override string Id => "LanmolaRing";
    public override int Health => 200;
    public override int ContactDamage => 1;
    public override bool StaysOffScreen => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;
    internal Sprite Grow(int x, int y) => Spawn(x, y);
    internal void Show(Sprite s, bool blue) => (blue ? _blue : _red).Draw(0, s.X + 4, s.Y + 5, 2, false, false, Pieces.Flash(s));

    public override void Update(Sprite s)
    {
        s.RecoilTimer = s.StunTimer = 0;
        s.CheckContactWithLink();
    }
}

/// <summary>A fire that guards Zelda: a sword puts it out.</summary>
public sealed class GuardFire : ModSpriteType
{
    private readonly Art _image;
    public GuardFire(RomReader rom) => (Health, _image) = (Math.Max(1, rom.BlowsFor(0x3F) * 2), new Art(new ModImage(16, 16, rom.Fire())));

    // Zelda 3 burns on its stands (Torch): the same flame.
    private static readonly ModImage s_flame = Flames();
    private static ModImage Flames()
    {
        var px = new uint[16 * 64];
        for (int n = 0; n < 4; n++) for (int y = 0; y < 15; y++) for (int x = 0; x < 12; x++) px[(n * 16 + y) * 16 + 2 + x] = Torch.Flame(x, y, n);
        return new ModImage(16, 64, px, 16, 16);
    }

    public override string Id => "GuardFire";
    public override int Health { get; }
    public override int ContactDamage => 1;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    public override void Update(Sprite s)
    {
        s.RecoilTimer = s.StunTimer = 0;
        s.CheckContactWithLink();
    }

    public override void Draw(Sprite s)
    {
        Game.World.Lights.Glow(s.X + 8, s.Y + 12, 44, LightColor.Fire, 0.5f);
        if (!Art.Nes) { Game.Graphics.DrawWorld(s_flame, s.Age / Torch.Pace % 4, s.X, s.Y + 7, 2); return; }
        _image.Draw(0, s.X, s.Y + 8, 2, (s.Age >> 3 & 1) != 0);
    }
}

/// <summary>
/// Ganon. Nobody sees him but for a moment after each blow; he goes about his room and throws fire. With no strength left he turns brown
/// and stands still for a while: only a silver arrow beats him then, or he is as strong as before.
/// </summary>
public sealed class Ganon : ModSpriteType
{
    public enum Mood { Shown, Unseen, Struck, Weak, Falling }
    internal sealed class State { public Mood Mood; public int Timer, Clock, Fire = 70, Left; public Facing Way = Facing.Down; public double X, Y; public bool Set; public int Lost; }

    private const int SeenFor = 64, WeakFor = 510, FallsFor = 120, Kept = 10;    // (his health never reaches 0 by itself)
    private readonly int _strength;
    private readonly Fireball _fireball;
    private readonly ModImage _blue, _brown;
    private readonly Dictionary<(int, bool), (ModImage Image, int X, int Y)> _others = new();

    public Ganon(RomReader rom, Fireball fireball)
    {
        (_fireball, _strength) = (fireball, rom.BlowsFor(0x3E) * 2);
        int c = rom.Find(0x3F, 0x1C, 0x04, 0x0F, 0x16, 0x2C, 0x3C) + 3;
        var px = Whole(rom, c);
        _blue = new ModImage(32, 64, (uint[])px.Clone(), 32, 32);
        // the same colors as the red ones of the dungeon's own: what the file gives him once he is weak
        uint skin = RomReader.NesColor(0x2C), light = RomReader.NesColor(0x3C), red = RomReader.NesColor(0x16);
        for (int i = 0; i < px.Length; i++) px[i] = px[i] == skin ? RomReader.NesColor(0x07) : px[i] == light ? RomReader.NesColor(0x37) : px[i] == red ? RomReader.NesColor(0x17) : px[i];
        _brown = new ModImage(32, 64, px, 32, 32);
    }

    // Two pictures: his arms down, and up.
    private static uint[] Whole(RomReader rom, int colors)
    {
        var all = new uint[32 * 64];
        for (int n = 0; n < 2; n++)
            for (int q = 0; q < 4; q++)
            {
                int frame = (n == 0 ? new[] { 6, 8, 7, 9 } : new[] { 0, 2, 1, 3 })[q];
                int tile = rom.PictureOfCreature(0x3E, frame).Tile;
                var part = rom.Pieces(9, colors, false, tile, tile + 2);
                bool right = (q & 1) != 0;
                for (int i = 0; i < 256; i++) all[(n * 32 + (q >> 1) * 16 + i / 16) * 32 + (right ? 16 + 15 - i % 16 : i % 16)] = part[i];
            }
        return all;
    }

    public override string Id => "Ganon";
    public override int Health => _strength + Kept;
    public override int ContactDamage => 1;
    public override bool StaysOffScreen => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box32x29;

    /// <summary>The scene before the fight is over: he vanishes.</summary>
    public static void Begin(Sprite s) { var st = s.Data<State>(); if (st.Mood == Mood.Shown) Vanish(st, false, s); }
    public static Mood MoodOf(Sprite s) => s.Data<State>().Mood;

    private static void Vanish(State st, bool away, Sprite s)
    {
        (st.Mood, st.Left) = (Mood.Unseen, 0);
        if (!away) return;
        // somewhere else, not where Link stands
        var places = new List<(int, int)>();
        for (int c = 0; c <= 8; c++) for (int r = 0; r <= 4; r++) if (Math.Abs(48 + c * 16 - (Game.Link.X - Place.X)) > 56 || Math.Abs(48 + r * 16 - (Game.Link.Y - Place.Y - Interiors.Top)) > 56) places.Add((48 + c * 16, 48 + r * 16));
        if (places.Count > 0) (st.X, st.Y) = places[Random.Shared.Next(places.Count)];
    }

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        if (!st.Set) (st.Set, st.X, st.Y) = (true, s.X + 16 - Place.X, s.Y + 16 - Place.Y - Interiors.Top);      // (his middle, in the room)
        st.Clock++;
        s.RecoilTimer = s.StunTimer = 0;
        s.Invincible = st.Mood != Mood.Unseen;
        if (st.Mood == Mood.Unseen) s.CheckContactWithLink();             // (his blows and Link's)
        switch (st.Mood)
        {
            case Mood.Unseen:
                if (s.Health < Health - Lost(st))
                {
                    st.Lost = Health - s.Health;
                    s.PlaySound(SoundEffect.BossHit);
                    s.HitFlash = 0;
                    bool weak = st.Lost >= _strength;
                    (st.Mood, st.Timer) = weak ? (Mood.Weak, WeakFor) : (Mood.Struck, SeenFor);
                    s.Health = Math.Max(Kept, s.Health);
                    break;
                }
                Go(st);
                if (--st.Fire <= 0)
                {
                    st.Fire = 48 + Random.Shared.Next(32);
                    _fireball.Shoot(s.X + 8, s.Y + 8, 0, Strength.BossFire);
                    s.PlaySound(SoundEffect.EnemyFireball);
                }
                break;
            case Mood.Struck:
                if (--st.Timer <= 0) Vanish(st, true, s);
                break;
            case Mood.Weak:
                if (Pieces.Arrow(s.X - 2, s.Y - 2, 34, 34))
                {
                    if (Game.Items[ItemId.Bow].Level > 2) { (st.Mood, st.Timer) = (Mood.Falling, FallsFor); s.PlaySound(SoundEffect.BossHit); break; }
                    s.PlaySound(SoundEffect.Tink);
                }
                if (--st.Timer > 0) break;
                (s.Health, st.Lost) = (Health, 0);
                Vanish(st, true, s);
                break;
            case Mood.Falling:
                if (st.Timer % 16 == 0) s.PlaySound(SoundEffect.BossHit);
                if (--st.Timer > 0) break;
                s.Invincible = false;
                s.PrizePack = 0;
                s.Kill();
                return;
        }
        (s.X, s.Y) = (Place.X + (int)Math.Round(st.X) - 16, Place.Y + Interiors.Top + (int)Math.Round(st.Y) - 16);
    }
    private static int Lost(State st) => st.Lost;

    // From square to square, one step each frame, toward Link as often as not.
    private static void Go(State st)
    {
        const int l = 48, r = 176, t = 48, b = 112;
        if (st.Left <= 0)
        {
            st.Left = 16;
            bool Can(Facing f) => f switch { Facing.Left => st.X - 16 >= l, Facing.Right => st.X + 16 <= r, Facing.Up => st.Y - 16 >= t, _ => st.Y + 16 <= b };
            if (Random.Shared.Next(3) == 0 || !Can(st.Way))
            {
                double dx = Game.Link.X + 8 - Place.X - st.X, dy = Game.Link.Y + 14 - Place.Y - Interiors.Top - st.Y;
                var to = Random.Shared.Next(2) == 0 ? (Facing)Random.Shared.Next(4) : Math.Abs(dx) > Math.Abs(dy) ? dx < 0 ? Facing.Left : Facing.Right : dy < 0 ? Facing.Up : Facing.Down;
                for (int i = 0; i < 8 && !Can(to); i++) to = (Facing)Random.Shared.Next(4);
                if (!Can(to)) { st.Left = 0; return; }
                st.Way = to;
            }
        }
        st.Left--;
        var (mx, my) = Ways.Speed(st.Way, 1);
        (st.X, st.Y) = (st.X + mx, st.Y + my);
    }

    public override void Draw(Sprite s)
    {
        var st = s.Data<State>();
        if (st.Mood == Mood.Unseen || st.Mood == Mood.Struck && st.Timer < 16 && (st.Timer & 2) != 0) return;
        bool weak = st.Mood is Mood.Weak or Mood.Falling, flash = st.Mood == Mood.Falling && (st.Timer & 4) != 0 || st.Mood == Mood.Struck && st.Timer > SeenFor - 20 && (st.Timer & 2) != 0;
        if (st.Mood == Mood.Weak && st.Timer < 90 && (st.Timer & 4) != 0) weak = false;       // (about to come round)
        int mx = s.X + 16, my = s.Y + 16;
        if (Art.Nes)
        {
            Game.Graphics.DrawWorld(weak ? _brown : _blue, st.Mood == Mood.Struck ? 1 : 0, mx - 16, my - 16, 2, false, false, flash);
            return;
        }
        var p = Other(st.Mood == Mood.Struck ? 6 : weak ? 16 : 2, weak);
        if (p.Image == null) { Game.Graphics.DrawWorld(weak ? _brown : _blue, 0, mx - 16, my - 16, 2, false, false, flash); return; }
        Game.Graphics.DrawWorld(p.Image, 0, s.X + 8 - p.X, s.Y + 8 - p.Y, 2, false, false, flash);
    }

    // The other game's own, from the player's data; brown when he is weak.
    private (ModImage Image, int X, int Y) Other(int frame, bool weak)
    {
        if (_others.TryGetValue((frame, weak), out var o)) return o;
        SpriteFrame f = null;
        try { f = Game.Sprites[SpriteId.Ganon].Pictures.Frame(frame); } catch (Exception) { }
        if (f?.Image == null) return _others[(frame, weak)] = default;
        var px = f.Image.GetPixels().ToArray();
        if (weak)
            for (int i = 0; i < px.Length; i++)
            {
                uint r = px[i] & 255, g = px[i] >> 8 & 255, b = px[i] >> 16 & 255;
                if (px[i] >> 24 == 0 || b <= r + 8) continue;                                    // (his blue skin)
                uint l = (r * 2 + g * 3 + b) / 6;
                px[i] = 0xFF000000 | Math.Min(255, l * 45 / 100) << 16 | Math.Min(255, l * 80 / 100) << 8 | Math.Min(255, l * 125 / 100);
            }
        return _others[(frame, weak)] = (new ModImage(f.Image.Width, f.Image.Height, px), f.OriginX, f.OriginY);
    }
}
