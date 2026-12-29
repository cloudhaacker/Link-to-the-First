using System.Text.Json.Serialization;
using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>Pieces of pictures put together, for those of the deeper dungeons.</summary>
internal static class Pieces
{
    /// <summary>Pictures of 16 x 16, one under the other: each a column of the file and its mirror.</summary>
    public static ModImage Mirrored(RomReader rom, int level, int colors, params int[] tiles)
    {
        var all = new uint[256 * tiles.Length];
        for (int n = 0; n < tiles.Length; n++)
        {
            uint[] l = rom.Pieces(level, colors, false, tiles[n]), r = rom.Pieces(level, colors, true, tiles[n]);
            for (int i = 0; i < 128; i++) (all[n * 256 + i / 8 * 16 + i % 8], all[n * 256 + i / 8 * 16 + 8 + i % 8]) = (l[i], r[i]);
        }
        return new ModImage(16, 16 * tiles.Length, all, 16, 16);
    }

    /// <summary>What Link has shot just here: gone, and true.</summary>
    public static bool Arrow(int x, int y, int w, int h)
    {
        foreach (var a in Game.Actors.Ancillas)
        {
            // (the game may have stopped it already, at its body's edge)
            if (a.Id is not (AncillaId.Arrow or AncillaId.ArrowInTheWall) || a.X + 12 < x || a.X > x + w + 4 || a.Y + 12 < y || a.Y > y + h + 10) continue;
            a.Remove();
            return true;
        }
        return false;
    }

    /// <summary>Someone wide has touched Link beside its own box: a heart, and not on top of another hit, nor while he still blinks from one.</summary>
    public static void Touch() { if (Game.Link.Blinking == 0 && Game.Memory.link_auxiliary_state == 0 && Game.Memory.link_give_damage == 0) Game.Link.Damage(8); }

    public static bool Flash(Sprite s) => s.HitFlash > 0 && (s.Age & 2) != 0;
}

/// <summary>Hops as it goes to the side. It falls in two bats.</summary>
public sealed class Vire : ModSpriteType
{
    private sealed class State { public Walk Walk = new(); public int Clock; }
    private readonly Art _images;

    public Vire(RomReader rom) => (Health, _images) = (rom.BlowsFor(0x12) * 2, new Art(Pieces.Mirrored(rom, 4, 1, 0xAC, 0xAE, 0xB0, 0xB2)));

    public override string Id => "Vire";
    public override int Health { get; }
    public override int ContactDamage => 2;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    public override void Update(Sprite s)
    {
        s.CheckContactWithLink();
        var st = s.Data<State>();
        st.Clock++;
        st.Walk.Step(s, 0.625, 0.5);
    }

    public override void Draw(Sprite s)
    {
        var st = s.Data<State>();
        int hop = st.Walk.Way is Facing.Left or Facing.Right ? (int)(10 * Math.Abs(Math.Sin(st.Clock * Math.PI / 26))) : 0;
        s.DrawShadow();
        _images.Draw((st.Walk.Way == Facing.Up ? 2 : 0) + (st.Clock >> 3 & 1), s.X, s.Y + 5 - hop, 2, false, false, Pieces.Flash(s));
    }
}

/// <summary>Hops over anything. It hates noise in the other half of the world; here, one arrow is enough.</summary>
public sealed class PolsVoice : ModSpriteType
{
    private sealed class State { public int FromX, FromY, ToX, ToY, Time, Length, Rest = 20, High; }
    private readonly Art _images;

    public PolsVoice(RomReader rom) => (Health, _images) = (rom.BlowsFor(0x16) * 2, new Art(Pieces.Mirrored(rom, 5, 0, 0xA0, 0xA2)));

    public override string Id => "PolsVoice";
    public override int Health { get; }
    public override int ContactDamage => 4;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    public override void Update(Sprite s)
    {
        if (Pieces.Arrow(s.X - 2, s.Y - 2, 20, 20)) { s.Kill(); return; }
        s.RecoilTimer = 0;
        s.CheckContactWithLink();
        var st = s.Data<State>();
        if (st.Length > 0)
        {
            double t = ++st.Time / (double)st.Length;
            s.X = Place.X + (int)Math.Round(st.FromX + (st.ToX - st.FromX) * t);
            s.Y = Place.Y + (int)Math.Round(st.FromY + (st.ToY - st.FromY) * t);
            if (st.Time >= st.Length) (st.Length, st.Rest) = (0, 6 + Random.Shared.Next(14));
            return;
        }
        if (--st.Rest > 0) return;
        // from square to square, one or two at a time, toward Link every other time
        int col = (s.X - Place.X + 8) / 16, row = (s.Y - Place.Y - Interiors.Top + 16) / 16;
        for (int tries = 0; tries < 24; tries++)
        {
            int dx = Random.Shared.Next(5) - 2, dy = Random.Shared.Next(5) - 2;
            if (tries < 8 && Random.Shared.Next(2) == 0) (dx, dy) = (Math.Sign(Game.Link.X - s.X) * Random.Shared.Next(3), Math.Sign(Game.Link.Y - s.Y) * Random.Shared.Next(3));
            if (dx == 0 && dy == 0 || !Place.IsFree(col + dx, row + dy)) continue;
            int far = Math.Max(Math.Abs(dx), Math.Abs(dy));
            (st.FromX, st.FromY, st.ToX, st.ToY) = (s.X - Place.X, s.Y - Place.Y, (col + dx) * 16, Interiors.Top - 8 + (row + dy) * 16);
            (st.Time, st.Length, st.High) = (0, 16 + far * 8, 8 + far * 6);
            return;
        }
        st.Rest = 20;
    }

    public override void Draw(Sprite s)
    {
        var st = s.Data<State>();
        int up = st.Length > 0 ? (int)(st.High * Math.Sin(Math.PI * st.Time / st.Length)) : 0;
        s.DrawShadow();
        _images.Draw(up > 3 ? 1 : 0, s.X, s.Y + 5 - up, 2, false, false, Pieces.Flash(s));
    }
}

/// <summary>Swallows Link and holds him until it is beaten; a magic shield it eats.</summary>
public sealed class LikeLike : ModSpriteType
{
    private sealed class State { public Walk Walk = new(); public int Clock, Held; public bool Swung; }
    private static readonly int[] s_steps = { 0, 1, 2, 1 };
    private readonly Art _images;

    public LikeLike(RomReader rom) => (Health, _images) = (rom.BlowsFor(0x17) * 2, new Art(Pieces.Mirrored(rom, 4, 2, 0xA2, 0xA4, 0xA6)));

    public override string Id => "LikeLike";
    public override int Health { get; }
    public override int ContactDamage => 0;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        st.Clock++;
        s.CheckHitByLink();
        if (!s.IsAlive) return;
        if (st.Held > 0)
        {
            s.RecoilTimer = 0;
            (Game.Link.X, Game.Link.Y) = (s.X, s.Y - 2);
            // from in there his sword passes over it: each swing is a blow all the same
            bool swings = Game.Link.IsSwingingSword;
            if (swings && !st.Swung && s.HitFlash == 0)
            {
                s.HitFlash = 12;
                s.PlaySound(SoundEffect.EnemyHit);
                s.Damage(1 << Math.Max(1, Game.Items[Equipment.Sword].Level));
                if (!s.IsAlive) return;
            }
            st.Swung = swings;
            if (++st.Held == 96 && Game.Items[Equipment.Shield].Level == 2)
            {
                Game.Items[Equipment.Shield].Level = 1;
                Game.Sound.PlayEffect(SoundEffect.MagicDrain);
            }
            return;
        }
        if (Math.Abs(Game.Link.X - s.X) < 9 && Math.Abs(Game.Link.Y + 2 - s.Y) < 9 && Game.Link.State == LinkState.Ground && Game.Memory.flag_is_link_immobilized == 0)
        {
            st.Held = 1;
            s.PlaySound(SoundEffect.Pop);
            Game.Link.Damage(8);
            return;
        }
        st.Walk.Step(s, 0.5, 0.5);
    }

    public override void Draw(Sprite s)
    {
        var st = s.Data<State>();
        _images.Draw(s_steps[st.Clock >> (st.Held > 0 ? 2 : 3) & 3], s.X, s.Y + 5, st.Held > 0 ? 3 : 2, false, false, Pieces.Flash(s));
    }
}

/// <summary>
/// A wizard. The red one is there, casts, and is gone, to come back in line with Link; the blue one walks, casting whenever Link is
/// in line with him, and slips through what is in his way.
/// </summary>
public sealed class Wizzrobe : ModSpriteType
{
    private sealed class State { public Walk Walk = new(); public int Clock, Mode, Timer = 30, Cast, FromX, FromY, DX, DY; public Facing Way = Facing.Down; }

    private readonly bool _blue;
    private readonly WizardWave _wave;
    private readonly Art _plain;
    private readonly Dictionary<int, (ModImage Image, int X, int Y)> _frames = new();

    public Wizzrobe(RomReader rom, bool blue, WizardWave wave)
    {
        (_blue, _wave, Health) = (blue, wave, rom.BlowsFor(blue ? 0x23 : 0x24) * 2);
        int colors = blue ? 1 : 2;
        var px = new uint[256 * 4];
        for (int n = 0; n < 4; n++) { int t = new[] { 0xB4, 0xB8, 0xBC, 0xBE }[n]; (n < 2 ? rom.Pieces(4, colors, false, t, t + 2) : Pieces.Mirrored(rom, 4, colors, t).GetPixels()).CopyTo(px, n * 256); }
        _plain = new Art(16, 64, px, 16, 16);
    }

    public override string Id => _blue ? "BlueWizzrobe" : "RedWizzrobe";
    public override int Health { get; }
    public override int ContactDamage => 2;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    public override void OnSpawn(Sprite s) => s.Data<State>().Timer = 20 + Random.Shared.Next(100);

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        st.Clock++;
        s.RecoilTimer = s.StunTimer = 0;
        if (_blue) Blue(s, st); else Red(s, st);
    }

    // 0 away, 1 coming, 2 there, 3 going
    private void Red(Sprite s, State st)
    {
        s.Invincible = st.Mode != 2;
        if (st.Mode == 2) s.CheckContactWithLink();
        if (st.Mode == 2 && st.Timer == 40) _wave.Cast(s, st.Way);
        if (--st.Timer > 0) return;
        if (st.Mode == 0 && !Appear(s, st)) { st.Timer = 10; return; }
        st.Mode = st.Mode + 1 & 3;
        st.Timer = st.Mode switch { 0 => 40 + Random.Shared.Next(80), 2 => 72, _ => 28 };
    }

    // On a free square in line with Link, some way off, looking at him.
    private static bool Appear(Sprite s, State st)
    {
        int lc = (Game.Link.X - Place.X + 8) / 16, lr = (Game.Link.Y - Place.Y - Interiors.Top + 16) / 16;
        var places = new List<(int C, int R)>();
        for (int c = 2; c <= 13; c++) if (Math.Abs(c - lc) is >= 3 && Place.IsFree(c, lr)) places.Add((c, lr));
        for (int r = 2; r <= 8; r++) if (Math.Abs(r - lr) is >= 2 && Place.IsFree(lc, r)) places.Add((lc, r));
        if (places.Count == 0) return false;
        var (col, row) = places[Random.Shared.Next(places.Count)];
        (s.X, s.Y) = (Place.X + col * 16, Place.Y + Interiors.Top - 8 + row * 16);
        st.Way = row == lr ? col < lc ? Facing.Right : Facing.Left : row < lr ? Facing.Down : Facing.Up;
        return true;
    }

    private void Blue(Sprite s, State st)
    {
        bool slipping = st.Mode == 1;
        s.Invincible = slipping;
        if (!slipping) s.CheckContactWithLink();
        if (slipping)
        {
            double t = 1 - --st.Timer / 32.0;
            (s.X, s.Y) = (Place.X + (int)(st.FromX + st.DX * 16 * t), Place.Y + (int)(st.FromY + st.DY * 16 * t));
            if (st.Timer <= 0) (st.Mode, st.Timer) = (0, 60 + Random.Shared.Next(120));
            return;
        }
        if (--st.Timer <= 0)
        {
            // two squares across, whatever is between
            int col = (s.X - Place.X + 8) / 16, row = (s.Y - Place.Y - Interiors.Top + 16) / 16;
            for (int tries = 0; tries < 12; tries++)
            {
                var (dx, dy) = (Random.Shared.Next(2) * 4 - 2, Random.Shared.Next(2) * 4 - 2);
                if (!Place.IsFree(col + dx, row + dy)) continue;
                (st.FromX, st.FromY) = (col * 16, Interiors.Top - 8 + row * 16);
                (st.DX, st.DY, st.Mode, st.Timer) = (dx, dy, 1, 32);
                return;
            }
            st.Timer = 40;
        }
        st.Walk.Step(s, 0.75, 0.5);
        st.Way = st.Walk.Way;
        if (st.Cast > 0) { st.Cast--; return; }
        int ex = Game.Link.X - s.X, ey = Game.Link.Y - s.Y;
        bool inLine = st.Way switch { Facing.Left => ex < 0 && Math.Abs(ey) < 10, Facing.Right => ex > 0 && Math.Abs(ey) < 10, Facing.Up => ey < 0 && Math.Abs(ex) < 10, _ => ey > 0 && Math.Abs(ex) < 10 };
        if (!inLine) return;
        st.Cast = 48 + Random.Shared.Next(48);
        _wave.Cast(s, st.Way);
    }

    public override void Draw(Sprite s)
    {
        var st = s.Data<State>();
        if (!_blue && st.Mode == 0 || (_blue ? st.Mode == 1 : st.Mode != 2) && (st.Clock & 1) != 0) return;
        int step = _blue && (st.Clock >> 3 & 1) != 0 || !_blue && st.Mode == 2 && st.Timer is < 44 and > 20 ? 1 : 0;
        if (Art.Nes)
        {
            if (st.Way == Facing.Up) _plain.Draw(2 + step, s.X, s.Y + 5, 2, false, false, Pieces.Flash(s));
            else _plain.Draw(step, s.X, s.Y + 5, 2, st.Way == Facing.Left, false, Pieces.Flash(s));
            return;
        }
        int frame = st.Way switch { Facing.Down => 0, Facing.Left => 2, Facing.Right => 4, _ => 6 } + step;
        if (!_frames.TryGetValue(frame, out var p)) _frames[frame] = p = Dressed(frame);
        if (p.Image == null) { _plain.Draw(step, s.X, s.Y + 5, 2, st.Way == Facing.Left); return; }
        Game.Graphics.DrawWorld(p.Image, 0, s.X - p.X, s.Y + 5 - p.Y, 2, false, false, Pieces.Flash(s));
    }

    // Zelda 3 has him in green only: his robe dyed.
    private (ModImage, int, int) Dressed(int frame)
    {
        SpriteFrame f = null;
        try { f = Game.Sprites[SpriteId.Wizzrobe].Pictures.Frame(frame, 0, 1); } catch (Exception) { }
        if (f == null) return default;
        var px = (uint[])f.Image.GetPixels().Clone();
        for (int i = 0; i < px.Length; i++)
        {
            uint r = px[i] & 255, g = px[i] >> 8 & 255, b = px[i] >> 16 & 255;
            if (px[i] >> 24 == 0 || g <= r + 8 || g <= b + 8) continue;
            uint low = Math.Min(r, b);
            px[i] = 0xFF000000 | (_blue ? g << 16 | (low + g) / 2 << 8 | low : low << 16 | low << 8 | g);
        }
        return (new ModImage(f.Image.Width, f.Image.Height, px), f.OriginX, f.OriginY);
    }
}

/// <summary>What a wizard casts, and Link's rod: only the magic shield stops a wizard's.</summary>
public sealed class WizardWave : ModSpriteType
{
    private sealed class State { public Facing Way; public int Age; public bool Links; }

    private readonly ModImage _image = Wave();
    /// <summary>Where one of Link's own ends, fire burns: he has the book.</summary>
    public Func<bool> Burns { get; set; }
    private void End(Sprite s)
    {
        if (s.Data<State>().Links && Burns?.Invoke() == true && Game.Ancillas[AncillaId.LampFlame].LaunchFromLink() is { } fire) (fire.X, fire.Y) = (s.X, s.Y);
        s.Remove();
    }

    public override string Id => "WizardWave";
    public override int ContactDamage => 2;
    public override int Health => 255;
    public override bool Untouchable => true;

    // Three bows one behind the other, flying up; then the same flying to the left; both in two colors.
    private static ModImage Wave()
    {
        var px = new uint[16 * 16 * 4];
        for (int n = 0; n < 4; n++)
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    double across = x - 7.5, along = y;
                    for (int bow = 0; bow < 3; bow++)
                    {
                        double half = 3.5 + bow * 2, line = 1.5 + bow * 4.5 + across * across / (half * 2.6), off = Math.Abs(along - line);
                        if (Math.Abs(across) > half || off > 1.6) continue;
                        uint light = n % 2 == 0 ? 0xFFF8F8F8 : 0xFF70E8F8, dark = n % 2 == 0 ? 0xFFF89040 : 0xFF2858F0;
                        px[(n * 16 + (n < 2 ? y : x)) * 16 + (n < 2 ? x : y)] = off < 0.8 ? light : dark;
                    }
                }
        return new ModImage(16, 64, px, 16, 16);
    }

    public void Cast(Sprite from, Facing way)
    {
        var (dx, dy) = Ways.Speed(way, 10);
        Send(from.X + dx, from.Y + dy, way, false);
        from.PlaySound(SoundEffect.CaneMagic);
    }

    public Sprite Send(int x, int y, Facing way, bool links) => Spawn(x, y, s =>
    {
        var st = s.Data<State>();
        (st.Way, st.Links) = (way, links);
        s.BlockedByShield = !links && Game.Items[Equipment.Shield].Level >= 2;
    });

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        var (dx, dy) = Ways.Speed(st.Way, 3);
        s.X += dx;
        s.Y += dy;
        if (++st.Age > 90) { End(s); return; }
        if (Game.World.IsIndoors && Interiors.IsOurs(Game.World.Room) && (s.X - Place.X is < 20 or > 222 || s.Y - Place.Y is < Interiors.Top + 12 or > Interiors.Top + 142)) { End(s); return; }
        if (!st.Links) { if (s.CheckContactWithLink()) s.Remove(); return; }
        foreach (var foe in Game.Actors.Sprites.ToArray())
        {
            if (foe.Slot == s.Slot || !foe.IsActive || foe.ModType is { } t && t.Untouchable || foe.Invincible || foe.HitFlash > 0) continue;
            var box = foe.HitBox;
            if (box.Width == 0 || box.X > s.X + 13 || box.X + box.Width < s.X + 3 || box.Y > s.Y + 13 || box.Y + box.Height < s.Y + 3) continue;
            int before = foe.Health;
            foe.Hurt(Weapon.Beam);
            if (foe.Exists && foe.Health == before) continue;
            if (foe.IsAlive) foe.Damage(2);
            End(s);
            return;
        }
    }

    public override void Draw(Sprite s)
    {
        var st = s.Data<State>();
        int color = st.Age >> 1 & 1;
        if (st.Way is Facing.Up or Facing.Down) Game.Graphics.DrawWorld(_image, color, s.X, s.Y, 2, false, st.Way == Facing.Down);
        else Game.Graphics.DrawWorld(_image, 2 + color, s.X, s.Y, 2, st.Way == Facing.Right);
    }
}

/// <summary>A dragon with several heads on long necks. A head beaten comes off, and flies about for as long as the dragon lives.</summary>
public sealed class Gleeok : ModSpriteType
{
    internal sealed class State { public Held Kept = new(); [JsonIgnore] public Sprite[] Heads { get => Kept.Of; set => Kept.Of = value; } public int Clock; }

    private static readonly int[][] s_body = { new[] { 0xC0, 0xC4, 0xC8, 0xC2, 0xC6, 0xCA }, new[] { 0xCC, 0xC4, 0xCE, 0xC2, 0xC6, 0xD0 }, new[] { 0xD2, 0xD6, 0xD8, 0xD4, 0xC6, 0xD0 } };
    private static readonly int[] s_steps = { 0, 1, 2, 1 };
    private readonly int _heads;
    private readonly GleeokHead _head;
    private readonly Art _body, _neck;

    public static int ColorsOf(RomReader rom) => rom.Find(0x3F, 0x1C, 0x04, 0x0F, 0x2A, 0x1A, 0x0C) + 3;

    public Gleeok(RomReader rom, int heads, GleeokHead head)
    {
        (_heads, _head) = (heads, head);
        int c = ColorsOf(rom);
        var all = new uint[24 * 32 * 3];
        for (int n = 0; n < 3; n++)
            for (int half = 0; half < 2; half++) rom.Pieces(4, c, false, s_body[n][(half * 3)..(half * 3 + 3)]).CopyTo(all, (n * 32 + half * 16) * 24);
        _body = new Art(24, 96, all, 24, 32);
        _neck = new Art(8, 16, rom.Pieces(4, c, false, 0xDA), 8, 16);
    }

    public override string Id => "Gleeok" + _heads;
    public override int Health => 255;
    public override int ContactDamage => 2;
    public override bool StaysOffScreen => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        st.Clock++;
        s.RecoilTimer = s.StunTimer = 0;
        s.Invincible = true;
        s.CheckContactWithLink();
        if (st.Heads == null)
        {
            st.Heads = new Sprite[_heads];
            for (int i = 0; i < _heads; i++) st.Heads[i] = _head.Grow(s.X + 4, s.Y + 40);
        }
        for (int i = 0; i < _heads; i++)
        {
            if (st.Heads[i] is not { Exists: true } h || h.Data<GleeokHead.State>().IsLoose) continue;
            double t = st.Clock / 60.0, side = (i - (_heads - 1) / 2.0) * (_heads == 2 ? 34 : 25);
            h.X = (int)Math.Round(s.X + 4 + side + 13 * Math.Sin(t * 1.7 + i * 2.1));
            h.Y = (int)Math.Round(s.Y + 46 + 9 * Math.Sin(t * 2.3 + i * 1.3) - Math.Abs(side) / 4);
        }
        if (!st.Heads.All(h => h is not { Exists: true } || h.Data<GleeokHead.State>().IsLoose)) return;
        foreach (var h in st.Heads) if (h is { Exists: true }) h.Remove();
        s.Invincible = false;
        s.Kill();
    }

    public override void Draw(Sprite s)
    {
        var st = s.Data<State>();
        _body.Draw(s_steps[st.Clock >> 4 & 3], s.X - 4, s.Y, 2);
        if (st.Heads == null) return;
        foreach (var h in st.Heads)
        {
            if (h is not { Exists: true } || h.Data<GleeokHead.State>().IsLoose) continue;
            // from its shoulders to the head, hanging a little
            for (int n = 1; n <= 3; n++)
            {
                double t = n / 4.0;
                _neck.Draw(0, (int)(s.X + 4 + (h.X + 4 - s.X - 4) * t), (int)(s.Y + 20 + (h.Y - s.Y - 20) * (t * 0.75 + t * t * 0.25)), 2);
            }
        }
    }
}

public sealed class GleeokHead : ModSpriteType
{
    internal sealed class State { public bool IsLoose; public double X, Y, DX, DY; public int Age, Turn; }

    private const int Whole = 200;
    private readonly int _blows;
    private readonly Art _on, _off;
    private readonly Fireball _fireball;

    public GleeokHead(RomReader rom, Fireball fireball) => (_blows, _fireball, _on, _off) = (rom.BlowsFor(0x43) * 2, fireball,
        new Art(8, 16, rom.Pieces(4, Gleeok.ColorsOf(rom), false, 0xDC), 8, 16), new Art(Pieces.Mirrored(rom, 4, 2, 0xDE, 0xEE)));

    public override string Id => "GleeokHead";
    public override int Health => Whole;
    public override int ContactDamage => 2;
    public override bool StaysOffScreen => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    internal Sprite Grow(int x, int y) => Spawn(x, y);

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        s.RecoilTimer = s.StunTimer = 0;
        s.Invincible = st.IsLoose;
        s.CheckContactWithLink();
        if (Random.Shared.Next(st.IsLoose ? 260 : 170) == 0 && ++st.Age > 0) { _fireball.Shoot(s.X, s.Y + 2, 0); s.PlaySound(SoundEffect.EnemyFireball); }
        if (!st.IsLoose)
        {
            if (s.Health > Whole - _blows) return;
            (st.IsLoose, st.X, st.Y, st.DX, st.DY) = (true, s.X, s.Y, Random.Shared.Next(2) * 2 - 1, -1);
            s.PlaySound(SoundEffect.BossHit);
            return;
        }
        // from wall to wall, slantwise, turning now and then
        if (--st.Turn <= 0) { st.Turn = 40 + Random.Shared.Next(60); if (Random.Shared.Next(2) == 0) st.DX = -st.DX; else st.DY = -st.DY; }
        st.X += st.DX;
        st.Y += st.DY;
        if (st.X - Place.X is < 34 or > 206) { st.DX = st.X - Place.X < 34 ? 1 : -1; st.X += st.DX * 2; }
        if (st.Y - Place.Y is < Interiors.Top + 26 or > Interiors.Top + 126) { st.DY = st.Y - Place.Y < Interiors.Top + 30 ? 1 : -1; st.Y += st.DY * 2; }
        (s.X, s.Y) = ((int)st.X, (int)st.Y);
    }

    public override void Draw(Sprite s)
    {
        if (s.Data<State>().IsLoose) _off.Draw(s.Age >> 2 & 1, s.X, s.Y, 3);
        else _on.Draw(0, s.X + 4, s.Y, 3, false, false, Pieces.Flash(s));
    }
}

/// <summary>A great ball of spines nothing hurts. It hates the sound of a flute: it shrinks, and then a sword does.</summary>
public sealed class Digdogger : ModSpriteType
{
    /// <summary>Goes up each time Link plays.</summary>
    public static int Heard;

    private sealed class State { public double X, Y, DX = 1, DY = 1; public int Turn, Heard = -1, Shrinking; public Held Kept = new(); [JsonIgnore] public Sprite[] Small { get => Kept.Of; set => Kept.Of = value; } }

    private readonly string _id;
    private readonly int _parts;
    private readonly SmallDigdogger _small;
    private readonly Art _whole;

    public Digdogger(string id, RomReader rom, int parts, SmallDigdogger small)
    {
        (_id, _parts, _small) = (id, parts, small);
        var q = rom.Pieces(5, RomReader.DodongoColors, false, 0xD4, 0xD6);
        var px = new uint[32 * 32];
        for (int i = 0; i < px.Length; i++) { int x = i % 32, y = i / 32; px[i] = q[(y < 16 ? y : 31 - y) * 16 + (x < 16 ? x : 31 - x)]; }
        _whole = new Art(32, 32, px, 32, 32);
    }

    public override string Id => _id;
    public override int Health => 255;
    public override int ContactDamage => 4;
    public override bool StaysOffScreen => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        s.RecoilTimer = s.StunTimer = 0;
        s.Invincible = true;
        if (st.Heard < 0) (st.Heard, st.X, st.Y) = (Heard, s.X, s.Y);
        if (st.Small != null)
        {
            var left = st.Small.FirstOrDefault(k => k is { Exists: true, ModType: SmallDigdogger } && (k.IsAlive || k.State == SpriteState.Initializing));
            if (left != null) { (s.X, s.Y) = (left.X, left.Y); return; }
            s.Invincible = false;
            s.Kill();
            return;
        }
        if (st.Shrinking > 0)
        {
            if (--st.Shrinking > 0) return;
            st.Small = new Sprite[_parts];
            for (int i = 0; i < _parts; i++) st.Small[i] = _small.Spawn(s.X + (i - (_parts - 1) / 2) * 12, s.Y);
            return;
        }
        if (Heard != st.Heard) { st.Shrinking = 64; s.PlaySound(SoundEffect.BossHit); return; }
        s.CheckContactWithLink();
        if (Math.Abs(Game.Link.X - s.X) < 19 && Math.Abs(Game.Link.Y + 4 - s.Y) < 18) Pieces.Touch();
        Drift(ref st.X, ref st.Y, ref st.DX, ref st.DY, ref st.Turn, 0.5, 46, 194, 34, 106);
        (s.X, s.Y) = ((int)st.X, (int)st.Y);
    }

    /// <summary>Floats about, a new way (of eight) now and then, off the walls.</summary>
    internal static void Drift(ref double x, ref double y, ref double dx, ref double dy, ref int turn, double speed, int left, int right, int top, int bottom)
    {
        if (--turn <= 0)
        {
            turn = 50 + Random.Shared.Next(70);
            double a = Random.Shared.Next(3) == 0 ? Math.Atan2(Game.Link.Y - y, Game.Link.X - x) : Random.Shared.Next(8) * Math.PI / 4;
            a = Math.Round(a / (Math.PI / 4)) * Math.PI / 4;
            (dx, dy) = (Math.Cos(a), Math.Sin(a));
        }
        x += dx * speed;
        y += dy * speed;
        double lx = x - Place.X, ly = y - Place.Y - Interiors.Top;
        if (lx < left || lx > right) { dx = lx < left ? Math.Abs(dx) : -Math.Abs(dx); x = Place.X + Math.Clamp(lx, left, right); }
        if (ly < top || ly > bottom) { dy = ly < top ? Math.Abs(dy) : -Math.Abs(dy); y = Place.Y + Interiors.Top + Math.Clamp(ly, top, bottom); }
    }

    public override void Draw(Sprite s)
    {
        var st = s.Data<State>();
        if (st.Small != null || st.Shrinking > 0 && (st.Shrinking & 3) == 0) return;
        int shake = st.Shrinking > 0 ? (st.Shrinking >> 1 & 1) * 2 - 1 : 0;
        if (st.Shrinking is > 0 and < 24) { _small.DrawEye(s.X, s.Y, s.Age); return; }
        _whole.Draw(0, s.X - 8 + shake, s.Y - 8, 2);
        _small.DrawEye(s.X + shake, s.Y, s.Age);
    }
}

public sealed class SmallDigdogger : ModSpriteType
{
    private sealed class State { public double X, Y, DX, DY; public int Turn; }
    private readonly Art _images;

    public SmallDigdogger(RomReader rom) => (Health, _images) = (rom.BlowsFor(0x18) * 2, new Art(Pieces.Mirrored(rom, 5, RomReader.DodongoColors, 0xD8, 0xDA)));

    public override string Id => "SmallDigdogger";
    public override int Health { get; }
    public override int ContactDamage => 2;
    public override bool StaysOffScreen => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    internal void DrawEye(int x, int y, int age) => _images.Draw(age >> 3 & 1, x, y, 2);

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        s.RecoilTimer = 0;
        s.CheckContactWithLink();
        if (st.X == 0) (st.X, st.Y) = (s.X, s.Y);
        Digdogger.Drift(ref st.X, ref st.Y, ref st.DX, ref st.DY, ref st.Turn, 1.25, 34, 206, 26, 126);
        (s.X, s.Y) = ((int)st.X, (int)st.Y);
    }

    public override void Draw(Sprite s) => _images.Draw(s.Age >> 2 & 1, s.X, s.Y, 2, false, false, Pieces.Flash(s));
}

/// <summary>A crab with a hard shell: only an arrow in its open eye hurts it.</summary>
public sealed class Gohma : ModSpriteType
{
    private sealed class State { public int Clock, Way = 1, Left = 40, Down, Eye, Fire = 60, Hits; }

    private readonly string _id;
    private readonly int _arrows;
    private readonly Art _face, _legs;
    private readonly Fireball _fireball;

    public Gohma(string id, RomReader rom, int kind, Fireball fireball)
    {
        int colors = kind == 0x33 ? 1 : 2;
        (_id, _arrows, _fireball) = (id, kind == 0x33 ? 3 : 1, fireball);
        _face = new Art(Pieces.Mirrored(rom, 6, colors, 0xF4, 0xFE, 0xFC));
        _legs = new Art(16, 32, rom.Pieces(6, colors, false, 0xF0, 0xF2).Concat(rom.Pieces(6, colors, false, 0xF8, 0xFA)).ToArray(), 16, 16);
    }

    public override string Id => _id;
    public override int Health => 255;
    public override int ContactDamage => 2;
    public override bool StaysOffScreen => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    // The eye: shut for a while, half open, open
    private static int EyeOf(int clock) => (clock % 320) switch { < 170 => 0, < 186 => 1, < 304 => 2, _ => 1 };

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        st.Clock++;
        s.RecoilTimer = s.StunTimer = 0;
        s.Invincible = s.SwordClinks = true;
        s.CheckContactWithLink();
        if (Math.Abs(Game.Link.X - s.X) < 28 && Math.Abs(Game.Link.Y + 2 - s.Y) < 12) Pieces.Touch();
        st.Eye = EyeOf(st.Clock);
        if (Pieces.Arrow(s.X - 16, s.Y - 2, 48, 18))
        {
            if (st.Eye == 2 && Math.Abs(Game.Link.X - s.X) < 14)
            {
                s.HitFlash = 24;
                s.PlaySound(SoundEffect.BossHit);
                if (++st.Hits >= _arrows) { s.Invincible = false; s.Kill(); return; }
            }
            else s.PlaySound(SoundEffect.Tink);
        }
        if (--st.Left <= 0)
        {
            // to and fro at the end of its room, now and then a little nearer
            st.Left = 32 + Random.Shared.Next(64);
            st.Down = Random.Shared.Next(3) - 1;
            if (Random.Shared.Next(2) == 0) st.Way = -st.Way;
        }
        if ((st.Clock & 1) == 0)
        {
            int x = s.X - Place.X + st.Way, y = s.Y - Place.Y - Interiors.Top + ((st.Clock & 2) == 0 ? st.Down : 0);
            if (x is < 50 or > 190) st.Way = x < 50 ? 1 : -1;
            (s.X, s.Y) = (Place.X + Math.Clamp(x, 50, 190), Place.Y + Interiors.Top + Math.Clamp(y, 28, 64));
        }
        if (--st.Fire > 0) return;
        st.Fire = 65 + Random.Shared.Next(40);
        _fireball.Shoot(s.X, s.Y + 8, 0);
        s.PlaySound(SoundEffect.EnemyFireball);
    }

    public override void Draw(Sprite s)
    {
        var st = s.Data<State>();
        bool flash = Pieces.Flash(s);
        int step = st.Clock >> 3 & 1;
        _legs.Draw(step, s.X - 16, s.Y, 2, false, false, flash);
        _legs.Draw(1 - step, s.X + 16, s.Y, 2, true, false, flash);
        _face.Draw(st.Eye, s.X, s.Y, 2, false, false, flash);
    }
}
