using System.Text.Json.Serialization;
using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// Who lives in the dungeons. Those this game has too are its own; others behave as in the first game but wear this game's
/// pictures; the ones only the first game has are drawn from the player's file.
/// </summary>
public sealed class DungeonSprites
{
    private readonly RomReader _rom;
    private readonly Dictionary<(int, bool), ModImage> _items = new();
    private readonly Dictionary<int, ModSpriteType> _own = new();
    private static readonly HashSet<ModSpriteType> s_ours = new();

    /// <summary>Frames the sword is still held back (a bubble touched Link).</summary>
    public static int SwordStopped;

    /// <summary>One of the second quest's red bubbles touched him: no sword until a blue one does, or he is healed.</summary>
    public static bool NoSword;

    public static bool IsOurs(ModSpriteType type) => s_ours.Contains(type);

    public DungeonSprites(ModContext ctx, RomReader rom)
    {
        _rom = rom;
        T Add<T>(int kind, T type, int strength = 0) where T : ModSpriteType { ctx.RegisterSprite(type); s_ours.Add(type); if (kind != 0) _own[kind] = type; Strength.Of(type, strength != 0 ? strength : kind); return type; }
        var boomerang = Add(0, new ThrownBoomerang(new ModImage(16, 16, rom.Item(0x1D))), Strength.Boomerang);
        var fireball = Add(0, new Fireball(new ModImage(8, 16, rom.Pieces(1, 2, false, rom.PictureOfCreature(0x55, 0).Tile))));
        Add(0x05, new Goriya("BlueGoriya", true, rom.BlowsFor(0x05) * 2, boomerang));
        Add(0x06, new Goriya("Goriya", false, rom.BlowsFor(0x06) * 2, boomerang));
        Add(0x0B, new Knight("RedKnight", SpriteId.RedSpearSoldier, 0.5, rom.BlowsFor(0x0B) * 2));
        Add(0x0C, new Knight("BlueKnight", SpriteId.BlueSwordSoldier, 0.625, rom.BlowsFor(0x0C) * 2));
        Add(0x2B, new Bubble(0x2B));
        Add(0x2C, new Bubble(0x2C));
        Add(0x2D, new Bubble(0x2D));
        Sword = Add(0, new ThrownSword(this), Strength.SwordShot);
        Add(0x32, new Dodongo(rom));
        _own[0x31] = _own[0x32];                                             // (three of them)
        Add(0x3C, new Manhandla(rom, fireball, Add(0, new ManhandlaHand(rom), 0x3C)));
        Add(0x3D, new Aquamentus(rom, fireball));
        Add(0x49, new BladeTrap());
        Add(0x27, new WallHand(rom));
        Add(0x12, new Vire(rom));
        Add(0x16, new PolsVoice(rom));
        Add(0x17, new LikeLike(rom));
        Wave = Add(0, new WizardWave());
        Add(0x23, new Wizzrobe(rom, true, Wave));
        Add(0x24, new Wizzrobe(rom, false, Wave));
        var head = Add(0, new GleeokHead(rom, fireball), 0x43);
        for (int heads = 1; heads <= 4; heads++) Add(0x41 + heads, new Gleeok(rom, heads, head));
        var small = Add(0, new SmallDigdogger(rom), 0x18);
        Add(0x38, new Digdogger("Digdogger3", rom, 3, small));
        Add(0x39, new Digdogger("Digdogger", rom, 1, small));
        Add(0x33, new Gohma("BlueGohma", rom, 0x33, fireball));
        Add(0x34, new Gohma("Gohma", rom, 0x34, fireball));
        var eye = Add(0, new PatraEye(rom), 0x25);
        Add(0x47, new Patra("Patra", rom, 0x47, false, eye));
        Add(0x48, new Patra("WidePatra", rom, 0x48, true, eye));
        var ring = Add(0, new LanmolaRing(rom), 0x3A);
        Add(0x3A, new Lanmola("Lanmola", rom, 0x3A, 1, ring));
        Add(0x3B, new Lanmola("BlueLanmola", rom, 0x3B, 2, ring));
        Add(0x3E, new Ganon(rom, fireball));
        Add(0x3F, new GuardFire(rom));
        Game.Sprites[SpriteId.Blob].Look = new HiddenLook();
    }

    /// <summary>What a skeleton of the second quest throws.</summary>
    public ThrownSword Sword { get; }

    /// <summary>What a wizard casts, and Link's rod.</summary>
    public WizardWave Wave { get; }

    public ModImage Item(int id, bool nes) => _items.TryGetValue((id, nes), out var i) ? i : _items[(id, nes)] = ZeldaThings.Item(_rom, id, nes);

    public Sprite Spawn(int kind, int x, int y)
    {
        if (_own.TryGetValue(kind, out var type)) return type.Spawn(x, y);
        var spawned = GameOwn(kind) is { } known ? Game.Sprites[known].Spawn(x, y) : null;
        if (spawned != null) Classic.Kinds[spawned.Slot] = kind;
        return spawned;
    }

    /// <summary>Whom the game has itself for a creature of the file.</summary>
    public static SpriteId? GameOwn(int kind) => kind switch
    {
        >= 0x13 and <= 0x15 => SpriteId.Blob, 0x30 => SpriteId.Gibdo, >= 0x1B and <= 0x1D => SpriteId.Keese, 0x28 => SpriteId.Rope,
        0x2A => SpriteId.Stalfos, 0x41 => SpriteId.MiniMoldorm, _ => null
    };
    /// <summary>The cartridge's own pictures, for the NES look.</summary>
    public static Classic Classic { get; set; }

    /// <summary>Once the game has set him up: what is his own among those of his kind.</summary>
    public void Ready(int kind, Sprite s)
    {
        if (GameOwn(kind) != null) Strength.Set(s, kind);
        if (kind is < 0x13 or > 0x15) return;
        if (kind is 0x14 or 0x15) s.Scale = Classic.GelScale;                       // the small ones
        if (s.AiState == 0) { s.AiState = 1; s.Timer = 32; }    // out of the ground now, not only once Link is near
    }
}

/// <summary>The first game's way to walk: from a square to the next free one, turning now and then, toward Link more or less often.</summary>
public sealed class Walk
{
    private double _x, _y;
    private int _left;
    private bool _set;
    public Facing Way = Facing.Down;

    /// <summary><paramref name="keen"/>: the chance (0-1) that a turn is toward Link.</summary>
    public void Step(Sprite s, double speed, double keen, Func<int, int, bool> free = null)
    {
        free ??= Place.IsFree;
        int px = s.X - Place.X, py = s.Y - Place.Y - Interiors.Top + 8;        // (he stands 8 lower than his place)
        if (s.RecoilTimer > 0) { _set = false; s.Step(); return; }
        if (!_set)
        {
            // from wherever a blow left him to the nearest free square
            int bc = -1, br = -1, best = int.MaxValue;
            for (int r = 2; r <= 8; r++)
                for (int c = 2; c <= 13; c++)
                    if (free(c, r) && Math.Abs(c * 16 - px) + Math.Abs(r * 16 - py) is var d && d < best) (best, bc, br) = (d, c, r);
            if (bc < 0) return;
            if (best > 1)
            {
                s.X += Math.Sign(bc * 16 - px); s.Y += Math.Sign(br * 16 - py);
                return;
            }
            (_x, _y, _left, _set) = (bc * 16, br * 16, 0, true);
        }
        if (_left <= 0)
        {
            int col = (int)Math.Round(_x / 16), row = (int)Math.Round(_y / 16);
            (_x, _y) = (col * 16, row * 16);
            bool Can(Facing f) => free(col + (f == Facing.Left ? -1 : f == Facing.Right ? 1 : 0), row + (f == Facing.Up ? -1 : f == Facing.Down ? 1 : 0));
            var want = Random.Shared.Next(4) != 0 ? Way : Random.Shared.NextDouble() < keen ? s.FacingToward(Game.Link) : (Facing)Random.Shared.Next(4);
            if (!Can(want))
            {
                var ways = Enumerable.Range(0, 4).Select(i => (Facing)i).Where(Can).ToArray();
                if (ways.Length == 0) return;
                want = ways[Random.Shared.Next(ways.Length)];
            }
            (Way, _left) = (want, 16);
        }
        double go = Math.Min(speed, 16);
        _x += Way == Facing.Left ? -go : Way == Facing.Right ? go : 0;
        _y += Way == Facing.Up ? -go : Way == Facing.Down ? go : 0;
        _travel += go;
        while (_travel >= 1) { _travel--; _left--; }
        s.X = Place.X + (int)Math.Round(_x);
        s.Y = Place.Y + Interiors.Top - 8 + (int)Math.Round(_y);
        s.Facing = Way;
    }
    private double _travel;
}

/// <summary>Throws its boomerang now and then, and waits for it.</summary>
public sealed class Goriya : ModSpriteType
{
    private sealed class State { public Walk Walk = new(); public int Throw = 60 + Random.Shared.Next(120), Clock; public Held Kept = new(); [JsonIgnore] public Sprite Out { get => Kept.Of?[0]; set => Kept.Of = new[] { value }; } }

    private static readonly int[] s_down = { 0, 1, 0, 2 }, s_up = { 3, 4, 3, 5 };
    private readonly ModImage _images;
    private readonly ThrownBoomerang _boomerang;

    public Goriya(string id, bool blue, int health, ThrownBoomerang boomerang) => (Id, Health, _boomerang, _images, _blue) = (id, health, boomerang, ZeldaPictures.Goriya(blue), blue);
    private readonly bool _blue;

    public override string Id { get; }
    public override int Health { get; }
    public override int ContactDamage => 1;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    public override void Update(Sprite s)
    {
        s.CheckContactWithLink();
        var st = s.Data<State>();
        if (st.Out is { Exists: true }) return;                 // until it is back
        st.Clock++;
        if (--st.Throw <= 0 && s.RecoilTimer == 0)
        {
            st.Throw = 120 + Random.Shared.Next(160);
            st.Out = _boomerang.Throw(s, st.Walk.Way);
            return;
        }
        st.Walk.Step(s, 0.5, 0.4);
    }

    public override void Draw(Sprite s)
    {
        var st = s.Data<State>();
        int step = st.Clock >> 3 & 3;
        int frame = st.Walk.Way switch { Facing.Down => s_down[step], Facing.Up => s_up[step], Facing.Left => 6 + (step & 1), _ => 8 + (step & 1) };
        if (Art.Nes)
        {
            bool side = st.Walk.Way is Facing.Left or Facing.Right;
            Game.Graphics.DrawWorld(DungeonSprites.Classic.Of(_blue ? 0x05 : 0x06, side ? step & 1 : st.Walk.Way == Facing.Down ? 2 : 3, 1, false), 0, s.X, s.Y, 2, side ? st.Walk.Way == Facing.Left : (step & 1) != 0, false, s.HitFlash > 0 && (s.Age & 2) != 0);
            return;
        }
        s.DrawShadow();
        Game.Graphics.DrawWorld(_images, frame, s.X - 8, s.Y - 8, 2, false, false, s.HitFlash > 0 && (s.Age & 2) != 0);
    }
}

/// <summary>A knight behind his shield: only from the side or behind does a sword reach him.</summary>
public sealed class Knight : ModSpriteType
{
    private sealed class State { public Walk Walk = new(); public int Clock; }

    private readonly SpriteId _looks;
    private readonly double _speed;
    private readonly Dictionary<int, (ModImage Image, int X, int Y)> _frames = new();

    public Knight(string id, SpriteId looks, double speed, int health) => (Id, _looks, _speed, Health) = (id, looks, speed, health);

    public override string Id { get; }
    public override int Health { get; }
    public override int ContactDamage => 1;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        s.StunTimer = 0;
        // (a bomb that goes off beside him gets past his shield)
        bool bomb = Game.Actors.Ancillas.Any(a => a.Id == AncillaId.Bomb && Math.Abs(a.X - s.X - 8) < 40 && Math.Abs(a.Y - s.Y - 8) < 40 && Game.Effects.IsExploding(a));
        bool shielded = !bomb && s.FacingToward(Game.Link) == st.Walk.Way;
        s.Invincible = shielded;
        s.SwordClinks = shielded;
        s.CheckContactWithLink();
        st.Clock++;
        st.Walk.Step(s, _speed, 0.5);
    }

    public override void Draw(Sprite s)
    {
        var st = s.Data<State>();
        int step = st.Clock >> 3 & 1;
        if (Art.Nes)
        {
            int side = st.Walk.Way switch { Facing.Down => 1, Facing.Up => 2, _ => 0 };
            Game.Graphics.DrawWorld(DungeonSprites.Classic.Of(_looks == SpriteId.RedSpearSoldier ? 0x0B : 0x0C, side + step * 3, 3, false), 0, s.X, s.Y, 2, st.Walk.Way == Facing.Left, false, s.HitFlash > 0 && (s.Age & 2) != 0);
            return;
        }
        // four steps, as the game has them: down from 0, up from 7, and to the left 4, 5, 6, 5
        step = st.Clock >> 3 & 3;
        int frame = st.Walk.Way switch { Facing.Down => step, Facing.Up => 7 + step, _ => 4 + (step == 3 ? 1 : step) };
        if (!_frames.TryGetValue(frame, out var picture)) _frames[frame] = picture = Picture(frame, st.Walk.Way);
        if (picture.Image == null) return;
        // (turned over, his own 16 dots stay where they are)
        int x = st.Walk.Way == Facing.Right ? s.X + 16 + picture.X - picture.Image.Width : s.X - picture.X;
        Game.Graphics.DrawWorld(picture.Image, 0, x, s.Y - picture.Y, 2, st.Walk.Way == Facing.Right, false, s.HitFlash > 0 && (Game.World.FrameCounter & 2) != 0);
    }

    // The game takes a picture of a soldier only after a moment of his own life, and so it shows him in any pose and with his head anywhere. It is put
    // together here from the game's tables of him: his head, four pieces of him and his shield, two of his weapon.
    private const int Middle = 24, Canvas = 64, ShieldColors = 4, FirstWithSpear = 0x43;
    private (ModImage Image, int X, int Y) Picture(int frame, Facing way)
    {
        var all = Game.Sprites[_looks].Pictures.Frame(0, 2);
        if (all == null) return default;
        try
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            T Get<T>(object of, string name) => (T)of.GetType().GetProperty(name, any).GetValue(of);
            ushort[] tiles = Get<ushort[]>(all, "SpriteVram"), colors = Get<ushort[]>(all, "Colours");
            object head = Get<Array>(all, "Pieces").GetValue(0);
            int page = Get<int>(head, "Char") & 0x100, own = Get<int>(head, "Pal");
            var game = Type.GetType("Triforge.ZeldaGame.SpriteMain, Triforge.Game", true);
            int Of(string table, int at) => Convert.ToInt32(((Array)game.GetField("kSoldier_" + table, any).GetValue(null)).GetValue(at));

            var pieces = new List<(int X, int Y, int Tile, int Flags, int Size, int Pal)>();      // (the first in front)
            // (the game's directions: 1 left, 2 down, 3 up)
            int d = way switch { Facing.Down => 2, Facing.Up => 3, _ => 1 };
            pieces.Add((0, -Of("Draw1_Yd", frame), Of("Draw1_Char", d), Of("Draw1_Flags", d), 16, own));
            void Weapon()
            {
                for (int i = frame * 2 + 1; i >= frame * 2; i--)
                    pieces.Add((Of("Draw3_Xd", i), Of("Draw3_Yd", i), Of("Draw3_Char", i) + ((int)_looks < FirstWithSpear ? 3 : 0), Of("Draw3_Flags", i), 8, own));
            }
            if (d != 3) Weapon();
            for (int i = frame * 4 + 3; i >= frame * 4; i--)
            {
                bool big = Of("Draw2_Big", i) != 0;
                pieces.Add((Of("Draw2_Xd", i), Of("Draw2_Yd", i), Of("Draw2_Char", i), Of("Draw2_Flags", i), big ? 16 : 8, big ? own : ShieldColors));
            }
            if (d == 3) Weapon();

            var px = new uint[Canvas * Canvas];
            for (int n = pieces.Count - 1; n >= 0; n--)
            {
                var (left, top, tile, flags, size, pal) = pieces[n];
                for (int i = 0; i < size * size; i++)
                {
                    int x = i % size, y = i / size, sx = (flags & 0x40) != 0 ? size - 1 - x : x, sy = (flags & 0x80) != 0 ? size - 1 - y : y;
                    int at = page * 16 - 0x400 + (((tile >> 4 & 15) + sy / 8) * 16 + (tile + sx / 8 & 15)) * 16 + sy % 8, bit = 7 - sx % 8;
                    int c = tiles[at] >> bit & 1 | (tiles[at] >> bit + 8 & 1) << 1 | (tiles[at + 8] >> bit & 1) << 2 | (tiles[at + 8] >> bit + 8 & 1) << 3;
                    if (c == 0) continue;
                    uint snes = colors[pal * 16 + c], r = snes & 31, g = snes >> 5 & 31, b = snes >> 10 & 31;
                    px[(top + y + Middle) * Canvas + left + x + Middle] = 0xFF000000 | (b << 3 | b >> 2) << 16 | (g << 3 | g >> 2) << 8 | r << 3 | r >> 2;
                }
            }
            return (new ModImage(Canvas, Canvas, px), Middle, Middle);
        }
        catch (Exception e)
        {
            Game.Log.Write("LinkToTheFirst", "The Darknuts keep the game's own heads: " + e.Message);
            return (all.Image, all.OriginX, all.OriginY);
        }
    }
}

/// <summary>
/// Does not hurt: Link cannot use his sword for a while after its touch. Nothing beats it. The second quest's red ones take the sword
/// away for good, its blue ones give it back.
/// </summary>
public sealed class Bubble : ModSpriteType
{
    private sealed class State { public Walk Walk = new(); }
    private readonly Dictionary<int, SpriteFrame> _frames = new();

    private readonly int _kind;
    public Bubble(int kind) => (_kind, Id) = (kind, kind switch { 0x2C => "BlueBubble", 0x2D => "RedBubble", _ => "Bubble" });

    public override string Id { get; }
    public override int Health => 255;
    public override int ContactDamage => 0;
    public override bool Untouchable => true;

    public override void Update(Sprite s)
    {
        s.Data<State>().Walk.Step(s, 1, 0.25);
        if (Math.Abs(Game.Link.X - s.X) < 12 && Math.Abs(Game.Link.Y + 8 - s.Y - 8) < 12)
        {
            if (_kind == 0x2B)
            {
                if (DungeonSprites.SwordStopped < 100) s.PlaySound(SoundEffect.MagicDrain);
                DungeonSprites.SwordStopped = 160;
            }
            else if (DungeonSprites.NoSword != (_kind == 0x2D))
            {
                DungeonSprites.NoSword = _kind == 0x2D;
                s.PlaySound(_kind == 0x2D ? SoundEffect.MagicDrain : SoundEffect.Chime);
            }
        }
    }

    public override void Draw(Sprite s)
    {
        if (Art.Nes) { Game.Graphics.DrawWorld(DungeonSprites.Classic.Of(0x2B, 0, 1, false, _kind == 0x2B ? s.Age >> 1 & 3 : _kind - 0x2B), 0, s.X, s.Y); return; }
        int frame = s.Age / 4 % 6;
        if (!_frames.TryGetValue(frame, out var picture)) _frames[frame] = picture = Game.Sprites[SpriteId.AntiFairy].Pictures.Frame(frame);
        if (picture == null) return;
        if (_kind == 0x2B) { picture.Draw(s.X, s.Y); return; }
        if (!_tinted.TryGetValue(frame, out var own)) _tinted[frame] = own = Tinted(picture.Image, _kind == 0x2D);
        Game.Graphics.DrawWorld(own, 0, s.X - picture.OriginX, s.Y - picture.OriginY, 2);
    }

    // The same picture in reds or in blues, as light and as dark.
    private readonly Dictionary<int, ModImage> _tinted = new();
    private static ModImage Tinted(ModImage from, bool red)
    {
        var px = new uint[from.Width * from.Height];
        for (int i = 0; i < px.Length; i++)
        {
            uint c = from.GetPixel(i % from.Width, i / from.Width);
            if (c >> 24 == 0) continue;
            uint light = Math.Max(c & 255, Math.Max(c >> 8 & 255, c >> 16 & 255)), low = light * light / 255 * (light > 230 ? 4u : 1u) / 5, mid = light * (light > 230 ? 4u : 2u) / 5;
            px[i] = c & 0xFF000000 | (red ? low << 16 | low << 8 | light : light << 16 | mid << 8 | low);
        }
        return new ModImage(from.Width, from.Height, px);
    }
}

internal static class Ways
{
    public static (int X, int Y) Speed(Facing way, int speed) => way switch
    {
        Facing.Up => (0, -speed), Facing.Down => (0, speed), Facing.Left => (-speed, 0), _ => (speed, 0)
    };
}

/// <summary>Flies out, slows down, and back to who threw it. Link's shield stops it.</summary>
public sealed class ThrownBoomerang : ModSpriteType
{
    private sealed class State { public int Age, FromX, FromY; public Facing Way; }

    private readonly ModImage _image;
    public ThrownBoomerang(ModImage image) => _image = image;

    public override string Id => "ThrownBoomerang";
    public override int ContactDamage => 1;
    public override int Health => 255;
    public override bool Untouchable => true;

    public Sprite Throw(Sprite from, Facing way) => Spawn(from.X, from.Y, s =>
    {
        var st = s.Data<State>();
        (st.Way, st.FromX, st.FromY) = (way, from.X, from.Y);
        s.BlockedByShield = true;
        s.Facing = way;
    });

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        st.Age++;
        if (st.Age < 40) (s.VelocityX, s.VelocityY) = Ways.Speed(st.Way, Math.Max(4, 34 - st.Age / 2));
        else s.SetVelocityToward(st.FromX, st.FromY, 28);
        s.Facing = st.Age < 40 ? st.Way : st.Way switch { Facing.Up => Facing.Down, Facing.Down => Facing.Up, Facing.Left => Facing.Right, _ => Facing.Left };
        s.Move();
        if (Strength.Strikes(s)) st.Age = Math.Max(st.Age, 40);
        if (st.Age > 140 || st.Age > 44 && Math.Abs(s.X - st.FromX) < 6 && Math.Abs(s.Y - st.FromY) < 6) s.Remove();
    }

    public override void Draw(Sprite s)
    {
        int turn = s.Data<State>().Age >> 2 & 3;
        Game.Graphics.DrawWorld(_image, 0, s.X + 4, s.Y, 2, turn is 1 or 2, turn >= 2);
    }
}

/// <summary>A sword that flies straight on, with the color changing as the first game has it. Only the magic shield stops it.</summary>
public sealed class ThrownSword : ModSpriteType
{
    private sealed class State { public Facing Way; }
    private const int Speed = 3;

    private readonly DungeonSprites _things;
    private readonly Dictionary<Facing, ModImage> _images = new();
    public ThrownSword(DungeonSprites things) => _things = things;

    public override string Id => "ThrownSword";
    public override int ContactDamage => 1;
    public override int Health => 255;
    public override bool Untouchable => true;

    public void Throw(Sprite from, Facing way) => Spawn(from.X, from.Y, s =>
    {
        s.Data<State>().Way = way;
        s.BlockedByShield = Game.Items[Equipment.Shield].Level >= 2;
        s.Facing = way;
        s.PlaySound(SoundEffect.SwordBeam);
    });

    public override void Update(Sprite s)
    {
        var (dx, dy) = Ways.Speed(s.Data<State>().Way, Speed);
        (s.X, s.Y) = (s.X + dx, s.Y + dy);
        if (Strength.Strikes(s) || s.Age > 200 || s.X - Place.X is < 24 or > 226 || s.Y - Place.Y is < Interiors.Top + 16 or > Interiors.Top + 146) s.Remove();
    }

    public override void Draw(Sprite s)
    {
        var way = s.Data<State>().Way;
        if (Art.Nes) { DungeonSprites.Classic.Sword(s.X, s.Y, way, s.Age >> 1 & 3, 2); return; }
        if (!_images.TryGetValue(way, out var image)) _images[way] = image = Turned(_things.Item(0x01, false), way);
        Game.Graphics.DrawWorld(image, 0, s.X, s.Y, 2, false, false, (s.Age & 2) != 0);
    }

    // The item's picture has it point up.
    private static ModImage Turned(ModImage from, Facing way)
    {
        int n = from.Width, h = from.Height, side = Math.Max(n, h);
        uint At(int x, int y) { x -= (side - n) / 2; y -= (side - h) / 2; return x < 0 || y < 0 || x >= n || y >= h ? 0 : from.GetPixel(x, y); }
        var px = new uint[side * side];
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
                px[y * side + x] = way switch { Facing.Up => At(x, y), Facing.Down => At(x, side - 1 - y), Facing.Right => At(y, side - 1 - x), _ => At(y, x) };
        return new ModImage(side, side, px);
    }
}

public sealed class Fireball : ModSpriteType, Strength.IShot
{
    public int KindOf(Sprite s) => s.Data<State>().Kind;
    private sealed class State { public int Age, Drift, Kind = Strength.Fireball; public double X, Y, DX, DY; }

    private readonly ModImage _image;
    public Fireball(ModImage image) => _image = image;

    public override string Id => "Fireball";
    public override int ContactDamage => 1;
    public override int Health => 255;
    public override bool Untouchable => true;

    /// <summary>Toward Link; <paramref name="drift"/>: a little more up or down all along.</summary>
    public void Shoot(int x, int y, int drift, int kind = Strength.Fireball) => Spawn(x, y, s =>
    {
        var st = s.Data<State>();
        double dx = Game.Link.X - x, dy = Game.Link.Y + 4 - y, far = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
        (st.X, st.Y, st.DX, st.DY, st.Drift, st.Kind) = (x, y, dx / far * 1.75, dy / far * 1.75, drift, kind);
        s.BlockedByShield = Game.Items[Equipment.Shield].Level >= 2;     // (the magic one)
        s.Facing = Math.Abs(dx) > Math.Abs(dy) ? dx < 0 ? Facing.Left : Facing.Right : dy < 0 ? Facing.Up : Facing.Down;     // (he stops it facing the way it comes from)
    });

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        st.X += st.DX;
        st.Y += st.DY + st.Drift * 0.5;
        (s.X, s.Y) = ((int)st.X, (int)st.Y);
        if (Strength.Strikes(s) || ++st.Age > 200 || s.X - Place.X is < 24 or > 226 || s.Y - Place.Y is < Interiors.Top + 16 or > Interiors.Top + 146) s.Remove();
    }

    public override void Draw(Sprite s) => Game.Graphics.DrawWorld(_image, 0, s.X + 4, s.Y, 2, (s.Data<State>().Age >> 2 & 1) != 0);
}

/// <summary>
/// A hand out of the wall, by the first game's rules: out beside Link, along the wall toward him, and back in. If it touches him he goes in with it.
/// </summary>
public sealed class WallHand : ModSpriteType
{
    private sealed class State { public Facing Wall; public int Way, Step, Left = 40, Age; public double X, Y; public bool Holds; }

    /// <summary>One went into the wall with Link: whoever sees it puts it back to false.</summary>
    public static bool TookLink;
    private static readonly HashSet<Sprite> s_in = new();
    /// <summary>It left by the wall, not beaten. Asked once.</summary>
    public static bool WentIn(Sprite s) => s_in.Remove(s);

    private const double Speed = 0.375;
    private readonly ModImage _images = ZeldaPictures.Hand();

    public WallHand(RomReader rom) => Health = rom.BlowsFor(0x27) * 2;

    public override string Id => "WallHand";
    public override int Health { get; }
    public override int ContactDamage => 0;
    public override bool StaysOffScreen => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    public static void Send(Sprite s, Facing wall, int way) { var st = s.Data<State>(); (st.Wall, st.Way, st.X, st.Y) = (wall, way, s.X, s.Y); }

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        st.Age++;
        s.RecoilTimer = s.StunTimer = 0;
        if (st.X == 0) (st.X, st.Y) = (s.X, s.Y);
        if (!st.Holds)
        {
            s.CheckHitByLink();
            if (!s.IsAlive) return;
            if (st.Step < 3 && Math.Abs(Game.Link.X - s.X) < 11 && Math.Abs(Game.Link.Y + 4 - s.Y) < 12 && Game.Link.State == LinkState.Ground && Game.Memory.flag_is_link_immobilized == 0)
            {
                (st.Holds, st.Step, st.Left) = (true, 2, 60);
                s.PlaySound(SoundEffect.Pop);
                Strength.Touch(0x27);
            }
        }
        // out (0), along the wall (1), in again (2)
        var (ix, iy) = st.Wall switch { Facing.Left => (1, 0), Facing.Right => (-1, 0), Facing.Up => (0, 1), _ => (0, -1) };
        bool sideways = ix != 0;
        double speed = st.Holds ? 1 : Speed;
        if (st.Step == 1) { if (sideways) st.Y += st.Way * speed; else st.X += st.Way * speed; }
        else { int d = st.Step == 0 ? 1 : -1; st.X += ix * d * speed; st.Y += iy * d * speed; }
        (s.X, s.Y) = ((int)Math.Round(st.X), (int)Math.Round(st.Y));
        if (st.Holds)
        {
            s.Invincible = true;
            // (the engine takes the hurt off him first: held, it would not)
            if (Game.Memory.link_give_damage == 0) Game.Memory.flag_is_link_immobilized = Game.Memory.link_disable_sprite_damage = 1;
            (Game.Link.X, Game.Link.Y) = (s.X, s.Y - 4);
        }
        if (--st.Left > 0 && !(st.Step == 2 && Inside(s, st))) return;
        st.Step++;
        st.Left = st.Step == 1 ? 110 : 60;
        if (st.Step < 3) return;
        if (st.Holds) TookLink = true; else s_in.Add(s);
        s.Remove();
    }

    private static bool Inside(Sprite s, State st) => st.Wall switch
    {
        Facing.Left => s.X - Place.X <= 12, Facing.Right => s.X - Place.X >= 228, Facing.Up => s.Y - Place.Y - Interiors.Top <= 4, _ => s.Y - Place.Y - Interiors.Top >= 142
    };

    public override void Draw(Sprite s)
    {
        var st = s.Data<State>();
        if (Art.Nes) { Game.Graphics.DrawWorld(DungeonSprites.Classic.Of(0x27, 0, 1, false), 0, s.X, s.Y, 3, st.Wall == Facing.Right, false, s.HitFlash > 0 && (st.Age & 2) != 0); return; }
        Game.Graphics.DrawWorld(_images, st.Holds ? 1 : st.Age >> 4 & 1, s.X - 8, s.Y - 8, 3, st.Wall == Facing.Right, false, s.HitFlash > 0 && (st.Age & 2) != 0);
    }
}

/// <summary>Waits in its corner; when Link is in line with it, rushes out, then goes back slowly.</summary>
public sealed class BladeTrap : ModSpriteType
{
    private sealed class State { public int HomeX, HomeY, Gone, Mode; public Facing Way; }

    private SpriteFrame _picture;

    public override string Id => "BladeTrap";
    public override int ContactDamage => 1;
    public override int Health => 255;
    public override bool Untouchable => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    public override void OnSpawn(Sprite s)
    {
        var st = s.Data<State>();
        (st.HomeX, st.HomeY) = (s.X, s.Y);
        s.Invincible = true;
    }

    public override void Update(Sprite s)
    {
        s.CheckContactWithLink();
        var st = s.Data<State>();
        int dx = Game.Link.X - s.X, dy = Game.Link.Y - s.Y;
        switch (st.Mode)
        {
            case 0:
                if (Math.Abs(dy) < 14) st.Way = dx > 0 ? Facing.Right : Facing.Left;
                else if (Math.Abs(dx) < 14) st.Way = dy > 0 ? Facing.Down : Facing.Up;
                else return;
                (st.Mode, st.Gone) = (1, 0);
                break;
            case 1:                                          // half the room, no farther
                var (vx, vy) = Ways.Speed(st.Way, 2);
                s.X += vx; s.Y += vy; st.Gone += 2;
                if (st.Gone >= (vx != 0 ? 80 : 48)) st.Mode = 2;
                break;
            default:
                if ((++st.Gone & 1) == 0) return;
                s.X += Math.Sign(st.HomeX - s.X); s.Y += Math.Sign(st.HomeY - s.Y);
                if (s.X == st.HomeX && s.Y == st.HomeY) st.Mode = 0;
                break;
        }
    }

    public override void Draw(Sprite s)
    {
        if (Art.Nes) Game.Graphics.DrawWorld(DungeonSprites.Classic.Of(0x49, 0, 1, true), 0, s.X, s.Y);
        else (_picture ??= Game.Sprites[SpriteId.SpikeBlock].Pictures.Frame(0))?.Draw(s.X, s.Y + 8);
    }
}

/// <summary>The first dragon: a few steps to and fro at the end of its room, three fireballs at a time.</summary>
public sealed class Aquamentus : ModSpriteType
{
    private sealed class State { public int Left, Way = 1, Fire = 90, Age; }

    private static readonly int[] Tiles = { 0xCC, 0xC4, 0xC8, 0xC2, 0xC6, 0xCA, 0xCC, 0xC4, 0xC8, 0xCE, 0xD0, 0xD2 };
    private readonly Art _images;                       // its two steps, then the same with its mouth open
    private readonly Fireball _fireball;

    public Aquamentus(RomReader rom, Fireball fireball)
    {
        _fireball = fireball;
        Health = rom.BlowsFor(0x3D) * 2;
        var all = new uint[24 * 32 * 4];
        for (int n = 0; n < 4; n++)
            for (int half = 0; half < 2; half++)
            {
                var t = Tiles[((n & 1) * 6 + half * 3)..((n & 1) * 6 + half * 3 + 3)];
                if (half == 0 && n >= 2) t[0] = 0xC0;
                rom.Pieces(1, RomReader.DragonColors, false, t).CopyTo(all, (n * 32 + half * 16) * 24);
            }
        _images = new Art(24, 128, all, 24, 32);
    }

    public override string Id => "Aquamentus";
    public override int Health { get; }
    public override int ContactDamage => 1;
    public override bool StaysOffScreen => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box32x29;

    public override void Update(Sprite s)
    {
        s.CheckContactWithLink();
        s.RecoilTimer = 0;                                   // too heavy to be pushed back
        var st = s.Data<State>();
        st.Age++;
        if (st.Age % 8 == 0)
        {
            if (st.Left-- <= 0) (st.Left, st.Way) = (7 + Random.Shared.Next(2) * 8, Random.Shared.Next(2) * 2 - 1);
            int x = s.X - Place.X;
            if (x <= 0x88) st.Way = 1; else if (x >= 0xC4) st.Way = -1;
            s.X += st.Way;
        }
        if (--st.Fire > 0) return;
        st.Fire = 112 + Random.Shared.Next(100);
        for (int drift = -1; drift <= 1; drift++) _fireball.Shoot(s.X - 4, s.Y, drift);
        s.PlaySound(SoundEffect.EnemyFireball);
    }

    public override void Draw(Sprite s)
    {
        var st = s.Data<State>();
        _images.Draw((st.Age >> 4 & 1) + (st.Fire < 32 ? 2 : 0), s.X, s.Y, 2, false, false, s.HitFlash > 0 && (st.Age & 2) != 0);
    }
}

/// <summary>
/// Dodongo "dislikes smoke": a sword does nothing to it. A bomb it walks into it swallows, and two are too many;
/// the smoke of one that goes off beside it leaves it stunned, and then the sword does reach it.
/// </summary>
public sealed class Dodongo : ModSpriteType
{
    private sealed class State { public Walk Walk = new() { Way = Facing.Left }; public int Mode, Timer, Bombs, Clock; }

    private readonly Art _images;                       // the file's ten pictures, each as it is and mirrored; 32 wide for the sides
    public Dodongo(RomReader rom)
    {
        var all = new uint[32 * 16 * 11];
        uint[] Half(int n, bool flip) { int t = rom.PictureOfCreature(0x32, n).Tile; var p = rom.Pieces(2, RomReader.DodongoColors, false, t, t + 2); return flip ? Turn(p) : p; }
        uint[] Both(int n) { int t = rom.PictureOfCreature(0x32, n).Tile; uint[] l = rom.Pieces(2, RomReader.DodongoColors, false, t), r = rom.Pieces(2, RomReader.DodongoColors, true, t), o = new uint[256]; for (int i = 0; i < 128; i++) (o[i / 8 * 16 + i % 8], o[i / 8 * 16 + 8 + i % 8]) = (l[i], r[i]); return o; }
        void Put(int frame, int x, uint[] p) { for (int i = 0; i < 256; i++) all[(frame * 16 + i / 16) * 32 + x + i % 16] = p[i]; }
        // 0-2 to the right (two steps, swollen); 3-5 down (the same); 6-8 up
        for (int n = 0; n < 3; n++) { Put(n, 0, Half(n * 2, false)); Put(n, 16, Half(n * 2 + 1, false)); }
        Put(3, 0, Half(6, false)); Put(4, 0, Half(6, true)); Put(5, 0, Both(7));
        Put(6, 0, Half(8, false)); Put(7, 0, Half(8, true)); Put(8, 0, Both(9));
        _images = new Art(32, 16 * 11, all, 32, 16);
    }
    private static uint[] Turn(uint[] p) { var o = new uint[256]; for (int i = 0; i < 256; i++) o[i] = p[i / 16 * 16 + 15 - i % 16]; return o; }

    public override string Id => "Dodongo";
    public override int Health => 40;
    public override int ContactDamage => 1;
    public override bool StaysOffScreen => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    private static bool IsSideways(Facing f) => f is Facing.Left or Facing.Right;
    // it is two squares long: both must be free
    private static bool Free(int c, int r) => Place.IsFree(c, r) && Place.IsFree(c + 1, r);

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        st.Clock++;
        s.RecoilTimer = 0;
        s.StunTimer = 0;
        s.Invincible = st.Mode != 2;
        s.SwordClinks = st.Mode != 2;
        s.CheckContactWithLink();
        if (st.Mode == 2 && s.Health < 40) { s.Invincible = false; s.Kill(); return; }
        if (IsSideways(st.Walk.Way) && Math.Abs(Game.Link.X - s.X - 16) < 13 && Math.Abs(Game.Link.Y - s.Y) < 13) Strength.Touch(0x32);   // its other half
        if (st.Mode == 0) st.Walk.Step(s, 0.5, 0.5, Free);
        else if (--st.Timer <= 0)
        {
            if (st.Mode == 1 && st.Bombs >= 2) { s.Invincible = false; s.Kill(); return; }
            st.Mode = 0;
        }
        if (st.Mode != 0) return;
        bool side = IsSideways(st.Walk.Way);
        int cx = s.X + (side ? 16 : 8), cy = s.Y + 16;
        foreach (var a in Game.Actors.Ancillas)
        {
            if (a.Id != AncillaId.Bomb) continue;
            int dx = a.X - cx, dy = a.Y - cy;
            if (Game.Effects.IsExploding(a))
            {
                if (Math.Abs(dx) < (side ? 28 : 20) && Math.Abs(dy) < 20) (st.Mode, st.Timer) = (2, 64);
                continue;
            }
            // before its mouth
            bool eaten = st.Walk.Way switch
            {
                Facing.Left => dx is < -2 and > -24 && Math.Abs(dy) < 8, Facing.Right => dx is > 2 and < 24 && Math.Abs(dy) < 8,
                Facing.Up => dy is < 2 and > -18 && Math.Abs(dx) < 8, _ => dy is > -2 and < 18 && Math.Abs(dx) < 8
            };
            if (!eaten) continue;
            a.Remove();
            st.Bombs++;
            (st.Mode, st.Timer) = (1, st.Bombs >= 2 ? 112 : 96);
            s.PlaySound(SoundEffect.EnemyHit);
            return;
        }
    }

    public override void Draw(Sprite s)
    {
        var st = s.Data<State>();
        int step = st.Mode == 1 && st.Timer < 80 ? 2 : (st.Clock >> (st.Mode == 2 ? 5 : 3) & 1);
        if (st.Mode == 1 && st.Bombs >= 2 && st.Timer < 32 && (st.Clock & 2) != 0) return;
        int frame = st.Walk.Way switch { Facing.Down => 3, Facing.Up => 6, _ => 0 } + step;
        _images.Draw(frame, s.X, s.Y + 8, 2, st.Walk.Way == Facing.Left);
    }
}

/// <summary>A plant with four mouths around it, that flies about, faster with each one lost. The last one gone, it goes too.</summary>
public sealed class Manhandla : ModSpriteType
{
    internal sealed class State { public double X, Y, DX, DY, Speed = 0.5; public int Turn; public Held Kept = new(); [JsonIgnore] public Sprite[] Hands { get => Kept.Of; set => Kept.Of = value; } public int Lost; }

    private readonly Art _images;
    private readonly Fireball _fireball;
    private readonly ManhandlaHand _hand;
    internal static readonly (int X, int Y)[] Offsets = { (0, -16), (0, 16), (-16, 0), (16, 0) };

    public Manhandla(RomReader rom, Fireball fireball, ManhandlaHand hand) => (_images, _fireball, _hand) = (new Art(Mirrored(rom, 4, 5)), fireball, hand);

    internal static ModImage Mirrored(RomReader rom, params int[] frames)
    {
        var all = new uint[256 * frames.Length];
        for (int n = 0; n < frames.Length; n++)
        {
            int t = rom.PictureOfCreature(0x3C, frames[n]).Tile;
            uint[] l = rom.Pieces(3, 1, false, t), r = rom.Pieces(3, 1, true, t);
            for (int i = 0; i < 128; i++) (all[n * 256 + i / 8 * 16 + i % 8], all[n * 256 + i / 8 * 16 + 8 + i % 8]) = (l[i], r[i]);
        }
        return new ModImage(16, 16 * frames.Length, all, 16, 16);
    }

    public override string Id => "Manhandla";
    public override int Health => 255;
    public override int ContactDamage => 1;
    public override bool StaysOffScreen => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    public override void Update(Sprite s)
    {
        var st = s.Data<State>();
        s.RecoilTimer = s.StunTimer = 0;
        s.Invincible = true;
        s.CheckContactWithLink();
        if (st.Hands == null)
        {
            (st.X, st.Y) = (s.X, s.Y);
            st.Hands = new Sprite[4];
            for (int i = 0; i < 4; i++) st.Hands[i] = _hand.Grow(s, i);
        }
        int lost = st.Hands.Count(h => !(h is { Exists: true, ModType: ManhandlaHand } && (h.IsAlive || h.State == SpriteState.Initializing)));
        if (lost == 4) { s.Invincible = false; s.Kill(); return; }
        if (lost > st.Lost) { st.Speed += 0.5 * (lost - st.Lost); st.Lost = lost; s.PlaySound(SoundEffect.EnemyHit); }
        if (--st.Turn <= 0)
        {
            st.Turn = 16;
            double angle = Random.Shared.Next(2) == 0 ? Math.Atan2(Game.Link.Y - s.Y, Game.Link.X - s.X) : Math.Atan2(st.DY, st.DX) + (Random.Shared.Next(3) - 1) * Math.PI / 4;
            angle = Math.Round(angle / (Math.PI / 4)) * Math.PI / 4;
            (st.DX, st.DY) = (Math.Round(Math.Cos(angle)), Math.Round(Math.Sin(angle)));
        }
        st.X += st.DX * st.Speed;
        st.Y += st.DY * st.Speed;
        double lx = st.X - Place.X, ly = st.Y - Place.Y;
        if (lx is < 48 or > 192) { st.DX = lx < 48 ? 1 : -1; st.X = Place.X + Math.Clamp(lx, 48, 192); }
        if (ly is < Interiors.Top + 42 or > Interiors.Top + 104) { st.DY = ly < Interiors.Top + 60 ? 1 : -1; st.Y = Place.Y + Math.Clamp(ly, Interiors.Top + 42, Interiors.Top + 104); }
        (s.X, s.Y) = ((int)st.X, (int)st.Y);
        for (int i = 0; i < 4; i++)
        {
            if (st.Hands[i] is not { Exists: true, IsAlive: true, ModType: ManhandlaHand } h) continue;
            (h.X, h.Y) = (s.X + Offsets[i].X, s.Y + Offsets[i].Y);
            if (Random.Shared.Next(300) == 0) _fireball.Shoot(h.X, h.Y, 0, Strength.BossFire);
        }
    }

    public override void Draw(Sprite s) => _images.Draw(s.Age >> 4 & 1, s.X, s.Y + 8, 2);
}

public sealed class ManhandlaHand : ModSpriteType
{
    private sealed class State { public int Side; }

    private readonly Art _tall, _wide;
    public ManhandlaHand(RomReader rom)
    {
        Health = rom.BlowsFor(0x3C) * 2;
        _tall = new Art(Manhandla.Mirrored(rom, 0, 1));
        var all = new uint[512];
        for (int n = 0; n < 2; n++) { int t = rom.PictureOfCreature(0x3C, 2 + n).Tile; rom.Pieces(3, 1, false, t, t + 2).CopyTo(all, n * 256); }
        _wide = new Art(16, 32, all, 16, 16);
    }

    public override string Id => "ManhandlaHand";
    public override int Health { get; }
    public override int ContactDamage => 1;
    public override bool StaysOffScreen => true;
    public override HitBoxShape? HitBoxShape => Triforge.Api.HitBoxShape.Box16x16;

    internal Sprite Grow(Sprite body, int side) => Spawn(body.X + Manhandla.Offsets[side].X, body.Y + Manhandla.Offsets[side].Y, s => s.Data<State>().Side = side);

    public override void Update(Sprite s)
    {
        s.RecoilTimer = s.StunTimer = 0;
        s.CheckContactWithLink();
    }

    public override void Draw(Sprite s)
    {
        int side = s.Data<State>().Side, step = s.Age >> 3 & 1;
        bool flash = s.HitFlash > 0 && (s.Age & 2) != 0;
        if (side < 2) _tall.Draw(step, s.X, s.Y + 8, 2, false, side == 1, flash);
        else _wide.Draw(step, s.X, s.Y + 8, 2, side == 3, false, flash);
    }
}
