using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// The NES look for everyone Triforge's own game draws: its enemies, what they and Link throw, what they leave, and Link himself, each
/// with the pictures of the player's file. How they move stays the same; the other look gives them back to the game.
/// </summary>
public sealed class Classic
{
    private readonly RomReader _rom;
    private readonly Dictionary<ActorType, ILook> _before = new();
    private readonly List<(ActorType Type, ILook Look)> _looks = new();
    private bool _on;

    /// <summary>Who stands in a slot of the game: the file's number of him (its red and blue ones are one to the game).</summary>
    public static readonly Dictionary<int, int> Kinds = new();

    public Classic(RomReader rom)
    {
        _rom = rom;
        void Foe(SpriteId id, int usual, Action<Sprite, int, int> draw) => _looks.Add((Game.Sprites[id], new Drawn((a, p) => { if (a is Sprite s) draw(s, KindOf(s, id, usual), p); })));
        Foe(SpriteId.Octorok, 0x07, (s, k, p) =>
        {
            int step = Step(s, 3);
            if (s.Facing is Facing.Left or Facing.Right) Put(s, Of(k, step * 3, 0, false), p, s.Facing == Facing.Right);
            else Put(s, Of(k, 1 + step, 0, true), p, false, s.Facing == Facing.Up);
        });
        Foe(SpriteId.Moblin, 0x04, (s, k, p) => Walker(s, k, 0, p));
        Foe(SpriteId.Lynel, 0x02, (s, k, p) => Walker(s, k, 0, p));
        Foe(SpriteId.Tektite, 0x0D, (s, k, p) => Put(s, Of(k, s.Z > 0 ? 1 : 0, 0, true), p));
        Foe(SpriteId.Leever, 0x0F, (s, k, p) =>
        {
            if (s.AiState == 0) return;
            Put(s, Of(k, (s.Frame <= 2 ? 0 : s.Frame <= 8 ? 2 : 4) + Step(s, 3), 0, true), p);
        });
        Foe(SpriteId.Ropa, 0x1A, (s, k, p) => Put(s, Of(k, s.Z > 0 ? Step(s, 1) : 0, 0, true), p));
        Foe(SpriteId.Poe, 0x21, (s, k, p) => Put(s, Of(k, s.VelocityY < 0 ? 0 : 1, 0, false), p, s.VelocityX < 0));
        Foe(SpriteId.ArmosStatue, 0x1E, (s, k, p) => Put(s, Of(k, s.VelocityY < 0 ? 1 + Step(s, 3) * 2 : Step(s, 3) * 2, 0, false), p));
        Foe(SpriteId.Stalfos, 0x2A, (s, k, p) => Put(s, Of(k, 0, 1, false), p, Step(s, 3) != 0));
        Foe(SpriteId.Keese, 0x1B, (s, k, p) => Put(s, Of(k, s.VelocityX == 0 && s.VelocityY == 0 ? 1 : Step(s, 2), 1, true), p));
        // (the second quest's flash: they are harder to beat)
        Foe(SpriteId.Rope, 0x28, (s, k, p) => Put(s, Of(k, Step(s, 3), 1, false, _rom.Quest == 2 ? Clock & 3 : -1), p, s.VelocityX != 0 ? s.VelocityX < 0 : s.Facing == Facing.Left));
        Foe(SpriteId.Gibdo, 0x30, (s, k, p) => Put(s, Of(k, 0, 3, false), p, Step(s, 3) != 0));
        Foe(SpriteId.Blob, 0x13, (s, k, p) =>
        {
            if (s.AiState == 0) return;
            if (k == 0x15) Put(s, Column(1, 3, _rom.PictureOfCreature(k, Step(s, 2)).Tile), p, false, false, 4);
            else Put(s, Of(k, Step(s, 3), 3, true), p);
        });
        Foe(SpriteId.MiniMoldorm, 0x41, Worm);
        Foe(SpriteId.FireballZora, 0x11, (s, k, p) =>
        {
            if (Hazards.IsFire(s)) { Put(s, Piece(0x44, Clock & 3), p, false, false, 0); return; }
            if (s.AiState == 0) return;
            bool up = s.AiState == 2;
            Put(s, Of(k, up ? Game.Link.Y < s.Y ? 3 : 2 : Step(s, 3), 0, true), p);
        });
        Foe(SpriteId.Boulder, 0x20, (s, k, p) => Put(s, Of(k, Step(s, 3), 0, false), p));
        Foe(SpriteId.OctorokRock, 0, (s, _, p) => Put(s, Piece(0x9E, 0), p, false, false, 4));
        Foe(SpriteId.Arrow, 0, (s, _, p) => Arrow(s, p));
        Foe(SpriteId.Fairy, 0, (s, _, p) => Put(s, Piece(Step(s, 2) == 0 ? 0x50 : 0x52, 2), p, false, false, 4));
        foreach (var (id, thing) in new[] { (SpriteId.Heart, 0x22), (SpriteId.GreenRupee, 0x18), (SpriteId.BlueRupee, 0x0F), (SpriteId.RedRupee, 0x0F), (SpriteId.Bomb1, 0x00), (SpriteId.Bombs4, 0x00), (SpriteId.Bombs8, 0x00), (SpriteId.SmallKey, 0x19), (SpriteId.HeartContainer, 0x1A) })
            Foe(id, 0, (s, _, p) => Put(s, Thing(thing), p));

        void Shot(AncillaId id, Action<Ancilla, int> draw) => _looks.Add((Game.Ancillas[id], new Drawn((a, p) => { if (a is Ancilla x) draw(x, p); })));
        Shot(AncillaId.Arrow, Arrow);
        Shot(AncillaId.ArrowInTheWall, Arrow);
        // (its place is the middle of a circle that the other game's beam goes round; here a sword, on from the one in his hand)
        Shot(AncillaId.SwordBeam, (a, p) =>
        {
            var (dx, dy) = Ways.Speed(a.Facing, 8);
            Sword(a.X - 8 + dx + (a.Facing == Facing.Up ? -1 : a.Facing == Facing.Down ? 1 : 0), a.Y - (a.Facing is Facing.Left or Facing.Right ? 3 : 8) + dy, a.Facing, Clock >> 1 & 3, p);
        });
        Shot(AncillaId.LampFlame, (a, p) => Game.Graphics.DrawWorld(Pair(0x5C, 2, false), 0, a.X, a.Y - 4, p, (Clock >> 2 & 1) != 0));
        Shot(AncillaId.Boomerang, (a, p) =>
        {
            int turn = Clock / 3 % 8, tile = turn switch { 0 or 4 => 0x36, 2 or 6 => 0x3A, _ => 0x38 };
            Game.Graphics.DrawWorld(Piece(tile, _rom.ItemLook(Game.Items[ItemId.Boomerang].Level > 1 ? 0x1E : 0x1D).Colors & 3), 0, a.X + 4, a.Y, p, turn is >= 3 and <= 5, turn is >= 5 and <= 7);
        });
    }

    private static int Clock => Game.World.FrameCounter;
    private static int Step(Actor a, int every) => Clock >> every & 1;

    private int KindOf(Sprite s, SpriteId id, int usual) => Kinds.TryGetValue(s.Slot, out int k) && (Enemies.For(k) ?? DungeonSprites.GameOwn(k)) == id ? k : usual;

    /// <summary>Each frame: the look chosen, given to all of them or taken back.</summary>
    public void Update(bool nes)
    {
        if (nes != _on)
        {
            _on = nes;
            foreach (var (type, look) in _looks)
            {
                if (nes) { _before[type] = type.Look; type.Look = look; }
                else if (type.Look == look) type.Look = _before.GetValueOrDefault(type);
            }
            foreach (var s in Game.Actors.Sprites) if (s.GameType == SpriteId.Blob && KindOf(s, SpriteId.Blob, 0) == 0x15) s.Scale = GelScale;
            if (!nes) { Game.Link.IsHidden = false; Fit(); }
        }
        if (nes) Link();
    }
    // The engine gives each of its sprites its own graphics as it appears, but not to one that a mod draws: whoever came while the NES
    // look was on has none yet, and would show whatever else is loaded there. It is asked again for all who are here.
    private static void Fit()
    {
        try
        {
            var check = typeof(Actor).Assembly.GetType("Triforge.Modding.SpriteFit").GetMethod("Check");
            foreach (var s in Game.Actors.Sprites.ToArray()) if (s.ModType == null) check.Invoke(null, new object[] { s });
        }
        catch (Exception e) { Game.Log.Write("LinkToTheFirst", "The enemies here may look wrong until Link leaves the room: " + e.Message); }
    }

    /// <summary>The other game's blobs are all as big: the small ones made smaller, but their own picture is small already.</summary>
    public static double GelScale => Art.Nes ? 1 : 0.7;

    // ---- Pictures

    private readonly Dictionary<(int, int, int, int, bool), ModImage> _made = new();
    private ModImage Make(int what, int a, int b, int c, bool d, Func<ModImage> make) => _made.TryGetValue((what, a, b, c, d), out var i) ? i : _made[(what, a, b, c, d)] = make();

    /// <summary>The n-th picture (16 x 16) of a creature. <paramref name="level"/>: whose graphics (0: the land's); <paramref name="mirrored"/>: one half, twice.</summary>
    public ModImage Of(int kind, int n, int level, bool mirrored, int colors = -1) => Make(0, kind * 16 + n, level, colors, mirrored, () =>
    {
        var (tile, own) = _rom.PictureOfCreature(kind, n);
        int c = colors < 0 ? own : colors;
        if (level == 0) return new ModImage(16, 16, _rom.LandPieces(tile, c, mirrored));
        uint[] left = _rom.Pieces(level, c, false, tile), right = _rom.Pieces(level, c, mirrored, mirrored ? tile : tile + 2);
        var px = new uint[256];
        for (int i = 0; i < 128; i++) (px[i / 8 * 16 + i % 8], px[i / 8 * 16 + 8 + i % 8]) = (left[i], right[i]);
        return new ModImage(16, 16, px);
    });
    private ModImage Pair(int tile, int colors, bool mirrored) => Make(1, tile, colors, 0, mirrored, () => new ModImage(16, 16, _rom.LandPieces(tile, colors, mirrored)));
    private ModImage Piece(int tile, int colors) => Make(2, tile, colors, 0, false, () => new ModImage(16, 16, _rom.LandPieces(tile, colors, false)).Crop(0, 0, 8, 16));
    private ModImage Column(int level, int colors, int tile) => Make(3, tile, colors, level, false, () => new ModImage(8, 16, _rom.Pieces(level, colors, false, tile)));
    private ModImage Thing(int item) => Make(4, item, 0, 0, false, () => new ModImage(16, 16, _rom.Item(item)));

    private static void Put(Sprite s, ModImage image, int priority, bool flipX = false, bool flipY = false, int dx = 0) =>
        Game.Graphics.DrawWorld(image, 0, s.X + dx, s.Y - s.Z, priority, flipX, flipY, s.HitFlash > 0 && (Clock & 2) != 0);

    // Two pictures of his side (to the right), one of his front, one of his back: these step by turning over.
    private void Walker(Sprite s, int kind, int level, int p)
    {
        int step = Step(s, 3);
        if (s.Facing is Facing.Left or Facing.Right) Put(s, Of(kind, step, level, false), p, s.Facing == Facing.Left);
        else Put(s, Of(kind, s.Facing == Facing.Down ? 2 : 3, level, false), p, step != 0);
    }

    // A worm of five rings, each where the head was a while ago.
    private readonly Dictionary<int, List<(int X, int Y)>> _trails = new();
    private void Worm(Sprite s, int kind, int p)
    {
        if (!_trails.TryGetValue(s.Slot, out var trail) || trail.Count > 0 && Math.Abs(trail[^1].X - s.X) + Math.Abs(trail[^1].Y - s.Y) > 16) trail = _trails[s.Slot] = new();
        if (trail.Count == 0 || trail[^1] != (s.X, s.Y)) trail.Add((s.X, s.Y));
        if (trail.Count > 40) trail.RemoveAt(0);
        var ring = Column(1, 2, 0x44);
        for (int i = 4; i >= 0; i--)
        {
            var (x, y) = trail[Math.Max(0, trail.Count - 1 - i * 8)];
            Game.Graphics.DrawWorld(ring, 0, x + 4, y, p, false, false, s.HitFlash > 0 && (Clock & 2) != 0);
        }
    }

    private void Arrow(Actor a, int p)
    {
        int colors = _rom.ItemLook(a is Ancilla && Game.Items[ItemId.Bow].Level > 2 ? 0x09 : 0x08).Colors & 3;
        if (a.Facing is Facing.Up or Facing.Down) Game.Graphics.DrawWorld(Piece(0x28, colors), 0, a.X + (a is Ancilla ? 0 : 4), a.Y, p, false, a.Facing == Facing.Down);
        else Game.Graphics.DrawWorld(Pair(0x86, colors, false), 0, a.X, a.Y - (a is Ancilla ? 4 : 0), p, a.Facing == Facing.Left);
    }

    public void Sword(int x, int y, Facing way, int colors, int p)
    {
        if (way is Facing.Up or Facing.Down) Game.Graphics.DrawWorld(Piece(0x20, colors), 0, x + 4, y, p, false, way == Facing.Down);
        else Game.Graphics.DrawWorld(Pair(0x82, colors, false), 0, x, y, p, way == Facing.Left);
    }

    // ---- Link: a step is his side's two pictures, or his front and back turned over; the shield is part of the picture.

    private static readonly Facing[] s_round = { Facing.Down, Facing.Left, Facing.Up, Facing.Right };
    private int _walked;

    private int _blink;
    private void Link()
    {
        var link = Game.Link;
        int module = (int)Game.World.Module;
        link.IsHidden = true;
        if (module is not (7 or 9 or 0x0B or 0x0E or 0x0F or 0x10 or 0x11 or 0x12 or 0x13 or 0x15)) return;
        // the game counts the time he can't be hurt as it draws him: not here before Triforge 1.11, so it is done where it still is as it was left
        if (module is 7 or 9 && Game.Memory.submodule_index == 0 && Game.Memory.countdown_for_blink > 0 && Game.Memory.countdown_for_blink == _blink) Game.Memory.countdown_for_blink--;
        _blink = Game.Memory.countdown_for_blink;
        if (link.IsCapeOn || link.Blinking > 0 && (Clock & 2) != 0 && module != 0x12) return;
        var way = link.Facing;
        int x = link.X, y = link.Y + 8 - link.Z, sword = Game.Items[Equipment.Sword].Level;
        bool spins = link.State is LinkState.SpinAttacking or LinkState.SpinAttackMotion;
        if (link.IsWalking || (int)Game.Memory.submodule_index != 0 && module is 7 or 9 && link.IsWalking) _walked++;
        int step = _walked / 6 & 1;
        int falls = module == 0x12 ? Game.Memory.submodule_index : 0;          // a life lost: he turns round and round, and is gone
        if (falls > 6) return;
        if (falls is 5 or 6 || spins) way = s_round[Clock / 4 % 4];

        if (Game.Memory.link_pose_for_item != 0)
        {
            Me(Game.Memory.link_pose_for_item == 2 ? Hold2 : Hold1, x, y, false);
            return;
        }
        bool strikes = module != 0x12 && sword > 0 && (link.IsSwingingSword || spins), charges = !strikes && sword > 0 && link.SwordFrames >= 9;
        if (strikes || charges)
        {
            // out for the middle of the stroke; held close while he gathers strength
            int far = charges ? 7 : spins || link.SwordFrames is >= 2 and <= 7 ? 12 : 8;
            var (dx, dy) = Ways.Speed(way, far);
            Sword(x + dx + (way == Facing.Up ? -1 : way == Facing.Down ? 1 : 0), y + dy + (way is Facing.Left or Facing.Right ? 1 : 0), way, _rom.ItemLook(Math.Clamp(sword, 1, 3)).Colors & 3, 2);
        }
        if (link.Pose == BodyPose.UsingRod && module != 0x12)
        {
            var (dx, dy) = Ways.Speed(way, 11);
            int c = _rom.ItemLook(0x10).Colors & 3;
            if (way is Facing.Up or Facing.Down) Game.Graphics.DrawWorld(Piece(0x4A, c), 0, x + dx + 4, y + dy, 2, false, way == Facing.Down);
            else Game.Graphics.DrawWorld(Pair(0x8A, c, false), 0, x + dx, y + dy, 2, way == Facing.Left);
        }
        if (strikes || link.Pose == BodyPose.UsingRod || link.ItemInUse != ItemId.None && module is 7 or 9 && link.ItemInUse != ItemId.None)
        {
            Me(way is Facing.Left or Facing.Right ? Strike : way == Facing.Down ? StrikeDown : StrikeUp, x, y, way == Facing.Left);
            return;
        }
        int shield = Math.Min(2, Game.Items[Equipment.Shield].Level);
        if (way is Facing.Left or Facing.Right) Me(step == 0 ? Side : Side2, x, y, way == Facing.Left, shield);
        else if (way == Facing.Up) Me(Back, x, y, step != 0);
        else Me(step == 0 ? Front : Front2, x, y, false, shield);
    }

    private const int Side = 0, Side2 = 1, Front = 2, Front2 = 3, Back = 4, Strike = 5, StrikeDown = 6, StrikeUp = 7, Hold1 = 8, Hold2 = 9;

    private void Me(int pose, int x, int y, bool flip, int shield = 0) =>
        Game.Graphics.DrawWorld(Make(5, pose, shield, Math.Min(2, Game.Items[Equipment.Armor].Level), false, () => LinkIn(pose, shield, Math.Min(2, Game.Items[Equipment.Armor].Level))), 0, x, y, 2, flip);

    private ModImage LinkIn(int pose, int shield, int mail)
    {
        // each half: its piece, and whether it is turned over
        ((int Tile, bool Over) Left, (int Tile, bool Over) Right) halves = pose switch
        {
            Side => ((0x00, false), (shield switch { 0 => 0x02, 1 => 0x54, _ => 0x80 }, false)),
            Side2 => ((0x04, false), (shield switch { 0 => 0x06, 1 => 0x54, _ => 0x80 }, false)),
            Front => ((shield switch { 0 => 0x08, 1 => 0x58, _ => 0x60 }, false), (0x0A, false)),
            Front2 => (shield switch { 0 => (0x0A, true), 1 => (0x5A, false), _ => (0x60, false) }, (0x08, true)),
            Back => ((0x0C, false), (0x0E, false)),
            Strike => ((0x10, false), (0x12, false)), StrikeDown => ((0x14, false), (0x16, false)), StrikeUp => ((0x18, false), (0x1A, false)),
            Hold1 => ((0x78, false), (0x0A, false)), _ => ((0x78, false), (0x78, true))
        };
        var px = new uint[256];
        void Half((int Tile, bool Over) half, int at)
        {
            var from = _rom.LandPieces(half.Tile, 0, false);
            for (int row = 0; row < 16; row++) for (int col = 0; col < 8; col++) px[row * 16 + at + col] = from[row * 16 + (half.Over ? 7 - col : col)];
        }
        Half(halves.Left, 0);
        Half(halves.Right, 8);
        if (mail > 0)
        {
            // the rings change the color of his clothes: that of his cap, seen from behind
            uint green = _rom.LandPieces(0x0C, 0, false).Where(c => c >> 24 != 0).GroupBy(c => c).OrderByDescending(g => g.Count()).First().Key, now = RomReader.NesColor(mail == 1 ? 0x32 : 0x16);
            for (int i = 0; i < 256; i++) if (px[i] == green) px[i] = now;
        }
        return new ModImage(16, 16, px);
    }

    private sealed class Drawn : ILook
    {
        private readonly Action<Actor, int> _draw;
        public Drawn(Action<Actor, int> draw) => _draw = draw;
        public void Draw(Actor actor, int priority) => _draw(actor, priority);
    }
}
