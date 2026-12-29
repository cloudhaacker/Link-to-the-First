using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>The people, words, gifts and wares of the cave Link is in, read from the player's file.</summary>
public sealed class CaveScene
{
    private const int LetterFrames = 6, WareY = 0x58;
    private static readonly int[] WareX = { 0x58, 0x78, 0x98 };

    private readonly ModContext _ctx;
    private readonly RomReader _rom;
    private readonly int _x, _y;                // the cave's top left in its world
    private readonly Dictionary<int, ModImage> _letters = new(), _items = new();
    private uint[] _fire, _lamp, _bare;         // the fires, and the cave's picture without them

    private int _screen = -1, _frame, _shown, _hold, _wager;
    private CaveInfo _cave;                     // null: a dungeon's way in, or an empty cave
    private byte[] _text;
    private ModImage _person;
    private int[] _prices;
    private bool _gone, _done, _signs;

    public CaveScene(ModContext ctx, RomReader rom, int x, int y)
    {
        (_ctx, _rom, _x, _y) = (ctx, rom, x, y);
        Redraw();
    }

    /// <summary>The cartridge's own look, or the other one.</summary>
    public bool Nes { get => _nes; set { if (value == _nes) return; _nes = value; Redraw(); } }
    private bool _nes = true;

    private void Redraw()
    {
        _items.Clear();
        (_fire, _lamp) = (_rom.Fire(), Palace.Of(0).Lamp);
        _floor = new ModImage(16, 16, _nes ? Enumerable.Repeat(0xFF000000u, 256).ToArray() : Palace.Of(0).Floor);
        _stairs = new ModImage(16, 16, _nes ? _rom.CaveStairs() : Palace.Of(0).Stairs);
        _bare = _nes ? _rom.DrawCave() : Palace.Of(0).DrawCave();
        var lit = (uint[])_bare.Clone();
        Torch.Draw(lit, _nes, _fire, _lamp, 0);
        Interiors.Show(Interiors.Cave, lit);
        if (_cave != null) _person = Someone();
        if (_signs && IsRoads) foreach (int x in RoadX) Game.World.Tiles.SetPictureInRoom(Interiors.Cave, x * 16, Interiors.Top + RoadY * 16, _stairs);
    }

    // Nobody walks through the fires, nor through who stands there.
    private int _stands = -1;
    private void Stand()
    {
        bool someone = _person != null && !_gone;
        if (_stands == (someone ? 1 : 0)) return;
        _stands = someone ? 1 : 0;
        var map = _rom.Cave();
        Interiors.SetWalls(Interiors.Cave, (x, y) => _rom.IsSolid(map[y * RomReader.TilesW + x]) || Torch.Stops(x, y, someone));
    }

    private ModImage Someone() => _nes ? new ModImage(16, 16, _rom.Person(_cave.Kind)) : ZeldaThings.Person(_rom, _cave.Kind);

    private string Key => $"Taken{_screen:X2}";

    public void Leave() => (_screen, Road) = (-1, -1);

    /// <summary>The screen of the road Link just took down one of three stairs, or -1.</summary>
    public int Road { get; private set; } = -1;
    /// <summary>What a map says of a cave of this kind.</summary>
    public static (string Name, bool IsShop) Called(CaveInfo c) => c switch
    {
        { Kind: 4 } => ("A road under the land", false), { IsMedicineShop: true } => ("Medicine shop", true), { IsMoneyGame: true } => ("Money making game", false),
        { IsMoneyGift: true } => ("A secret to everybody", false), { IsDoorCharge: true } => ("A door that was not free", false), { IsHint: true } => ("Someone who sells advice", true),
        { ShowsPrices: true, ShowsItems: true } => ("Shop", true), _ => ("Cave", false)
    };
    private bool IsRoads => _cave is { Kind: 4 };
    private static readonly int[] RoadX = { 5, 8, 11 };
    private const int RoadY = 6;

    private void Enter(int screen)
    {
        _screen = screen;
        _frame = _shown = _hold = _wager = 0;
        _gone = _done = _signs = false;
        _stands = -1;
        _person = null;
        foreach (int x in RoadX) Game.World.Tiles.SetPictureInRoom(Interiors.Cave, x * 16, Interiors.Top + RoadY * 16, _floor);
        int inside = _rom.InsideOf(screen);
        _cave = inside is >= 16 and < 16 + RomReader.CaveKinds ? _rom.CaveOf(inside - 16) : null;
        if (_cave == null)
        {
            _text = Words($"DUNGEON {inside}", "NOT READY YET");
            return;
        }
        _text = _cave.Text;
        _prices = (int[])_cave.Prices.Clone();
        _person = Someone();
        _gone = _cave.IsOnce && _ctx.FileData.Get(Key, false) && !Lost();
    }

    // A sword taken here that Link no longer has: until 0.5 dying could lose it while this cave stayed empty. It is given again.
    private bool Lost() => _cave.Items.Any(i => i is 0x01 or 0x02 or 0x03 && Game.Items[Equipment.Sword].Level < i);

    /// <summary>A frame in the cave.</summary>
    public void Update(int screen)
    {
        if (screen != _screen) Enter(screen);
        _frame++;
        if (_frame % Torch.Pace == 0) Torch.Show(Interiors.Cave, 0, Interiors.Top, _bare, _nes, _fire, _lamp, _frame / Torch.Pace % Torch.Steps);
        Torch.Glow(_x, _y);
        Stand();
        if (_gone) return;
        if (_person != null) Draw(_person, 0x78, _nes ? 0x40 : 0x38);

        // the medicine is sold to who brings the letter
        if (_cave is { IsMedicineShop: true } && !_ctx.FileData.Get("Letter", false)) return;

        if (_frame > 20 && _shown < _text.Length && _frame % LetterFrames == 0)
        {
            while (_shown < _text.Length && (_text[_shown] & 0x3F) == 0x25) _shown++;
            _shown++;
            Game.Sound.PlayEffect(SoundEffect.TextLetter);
        }
        DrawText();
        if (_cave == null) return;
        if (IsRoads) { Roads(); return; }
        if (!_done && _cave.ShowsItems)
            for (int i = 0; i < 3; i++)
                if (_cave.Items[i] != RomReader.NoItem) Draw(Item(_cave.Items[i]), WareX[i], WareY);
        if (_signs || _cave.ShowsPrices && !_done) DrawPrices();
        if (_hold > 0) { if (--_hold == 0) _gone = true; return; }
        if (_shown < _text.Length || _done) return;

        if (_cave.PicksUp) { Touch(); return; }
        _done = true;
        if (_cave.IsDoorCharge)
        {
            Game.Link.Rupees = Math.Max(0, Game.Link.Rupees - 20);
            _ctx.FileData.Set(Key, true);
            _ctx.FileData.Set("PaidDoor", true);
        }
    }

    // Three stairs, to the three other screens the file joins this one with.
    private void Roads()
    {
        if (!_signs)
        {
            _signs = true;
            foreach (int x in RoadX) Game.World.Tiles.SetPictureInRoom(Interiors.Cave, x * 16, Interiors.Top + RoadY * 16, _stairs);
        }
        int lx = Game.Link.X + 8 - _x, ly = Game.Link.Y + 16 - _y;
        int way = Array.FindIndex(RoadX, x => Math.Abs(lx - x * 16 - 8) < 7 && Math.Abs(ly - RoadY * 16 - 8) < 7);
        var roads = _rom.Roads;
        int here = Array.IndexOf(roads, _screen);
        if (way >= 0 && here >= 0) Road = roads[(here + way + 1) & 3];
    }

    private ModImage _stairs;
    private ModImage _floor;

    // Link on a ware or a gift.
    private void Touch()
    {
        int x = Game.Link.X - _x, y = Game.Link.Y + 6 - _y;
        for (int i = 0; i < 3; i++)
            if (_cave.Items[i] != RomReader.NoItem && Math.Abs(x - WareX[i]) < 7 && Math.Abs(y - WareY) < 9)
            {
                if (_wager == i + 1) return;    // refused already: he steps away first
                if (!Choose(i))
                {
                    _wager = i + 1;
                    Game.Sound.PlayEffect(SoundEffect.Error);
                }
                return;
            }
        _wager = 0;
    }

    private bool Choose(int i)
    {
        int price = _prices[i];
        if (_cave.IsMoneyGame && !_cave.IsMoneyGift) return Play(i);   // (a gift has the game's mark too)
        if (_cave.IsMoneyGift)
        {
            Game.Link.Rupees += _prices[1];
            _prices[0] = _prices[2] = 0;
            _signs = _done = true;
            _ctx.FileData.Set(Key, true);
            _ctx.FileData.Set("Gift", true);
            Game.Sound.PlayEffect(SoundEffect.RupeePickup);
            return true;
        }
        bool pays = _cave.Pays || _cave.IsHint;
        if (pays && Game.Link.Rupees < price) return false;
        if (_cave.IsHint)
        {
            Game.Link.Rupees -= price;
            _text = _rom.HintText(_cave.Kind, i);
            _shown = 0;
            _done = true;
            return true;
        }
        if (_cave.NeedsHearts && Game.Link.MaxHealth < (_cave.Kind == 2 ? 5 : 12) * 8) return false;
        int id = _cave.Items[i];
        if (!CanTake(id) || !Game.Link.ReceivePicture(Item(id))) return false;
        if (pays) Game.Link.Rupees -= price;
        Give(id);
        if (_cave.IsOnce) _ctx.FileData.Set(Key, true);
        _ctx.Log($"Cave {_cave.Kind}: item {id:X2} taken{(pays ? $" for {price}" : "")}");
        _done = true;
        _hold = 64;
        return true;
    }

    // Three hidden amounts: two lost, one won.
    private bool Play(int i)
    {
        if (Game.Link.Rupees < 10) return false;
        var amounts = new[] { -10, Random.Shared.Next(2) == 0 ? -10 : -40, Random.Shared.Next(2) == 0 ? 20 : 50 };
        Random.Shared.Shuffle(amounts);
        _prices = amounts;
        _signs = _done = true;
        Game.Link.Rupees = Math.Max(0, Game.Link.Rupees + amounts[i]);
        if (amounts[i] > 0) _ctx.FileData.Set("Lucky", true);
        Game.Sound.PlayEffect(amounts[i] > 0 ? SoundEffect.RupeePickup : SoundEffect.Error);
        return true;
    }

    private static Bottle FreeBottle() => Game.Items.Bottles.FirstOrDefault(b => b.Content is BottleContent.None or BottleContent.Empty);

    private static bool CanTake(int id) => id is not (0x1F or 0x20) || FreeBottle() != null;

    // The nearest thing this game has. The bait is only counted, until someone asks for it.
    private void Give(int id)
    {
        switch (id)
        {
            case 0x00: Game.Link.Bombs += 4; break;
            case 0x01 or 0x02 or 0x03: AtLeast(Game.Items[Equipment.Sword], id); break;
            case 0x06 or 0x07: AtLeast(Game.Items[ItemId.Lamp], 1); break;
            case 0x08 or 0x09: Game.Link.Arrows += 30; break;
            case 0x12 or 0x13: AtLeast(Game.Items[Equipment.Armor], id - 0x11); break;
            case 0x14: AtLeast(Game.Items[Equipment.Gloves], 1); break;
            case 0x15: _ctx.FileData.Set("Letter", true); break;
            case 0x19: _ctx.FileData.Set("Keys", _ctx.FileData.Get("Keys", 0) + 1); break;
            case 0x18: Game.Link.Rupees += 1; break;
            case 0x1A: Game.Link.MaxHealth += 8; Game.Link.Heal(8); break;
            case 0x1C: AtLeast(Game.Items[Equipment.Shield], 2); break;
            case 0x1F: FreeBottle().Content = BottleContent.BluePotion; break;
            case 0x20: FreeBottle().Content = BottleContent.RedPotion; break;
            case 0x22: Game.Link.Heal(8); break;
            default: _ctx.FileData.Set($"Item{id:X2}", _ctx.FileData.Get($"Item{id:X2}", 0) + 1); break;
        }
    }

    private static void AtLeast(Item item, int level) { if (item.Level < level) item.Level = level; }

    // ---- Drawing ----

    private void Draw(ModImage image, int x, int y, bool flip = false) => Game.Graphics.DrawWorld(image, 0, _x + x, _y + y, 2, flip);

    private ModImage Item(int id)
    {
        if (_items.TryGetValue(id, out var i)) return i;
        if (ZeldaThings.Item(_rom, id, _nes) is not { } made) return new ModImage(16, 16, _rom.Item(id));
        return _items[id] = made;
    }

    private void DrawLetter(int tile, int column, int row)
    {
        if (tile is 0x24 or 0x25) return;
        if (!_letters.TryGetValue(tile, out var image)) image = _letters[tile] = new ModImage(8, 8, _rom.Letter(tile));
        Draw(image, column * 8, row * 8);
    }

    // The low 6 bits: the letter; the high 2: the line ends (and which comes next).
    private void DrawText()
    {
        int column = 4, row = 5;
        for (int i = 0; i < _shown && i < _text.Length; i++)
        {
            DrawLetter(_text[i] & 0x3F, column++, row);
            int next = _text[i] >> 6;
            if (next == 2) (column, row) = (4, 6);
            else if (next == 1) (column, row) = (4, 7);
        }
    }

    private void DrawPrices()
    {
        if (_cave.ShowsPrices && !_done)
        {
            Draw(Item(0x18), 0x30, 0x6B);
            DrawLetter(0x21, 8, 14);
        }
        for (int i = 0; i < 3; i++)
        {
            int n = Math.Abs(_prices[i]);
            if (n == 0) continue;
            string digits = n.ToString();
            int column = 13 + i * 4 - digits.Length;
            for (int d = 0; d < digits.Length; d++) DrawLetter(digits[d] - '0', column + d, 14);
            if (_cave.IsMoneyGame && _signs) DrawLetter(_prices[i] > 0 ? 0x64 : 0x62, column - 1, 14);
            else if (_cave.ShowsMinus) DrawLetter(0x62, column - 1, 14);
        }
    }

    // Words of the mod's own, in the file's letters (0-9, A-Z, space).
    private static byte[] Words(string first, string second)
    {
        static IEnumerable<byte> Of(string s, int end) => s.Select((c, i) =>
            (byte)((c is >= '0' and <= '9' ? c - '0' : c is >= 'A' and <= 'Z' ? c - 'A' + 10 : 0x25) | (i == s.Length - 1 ? end : 0)));
        return Of(first.PadLeft(16), 0x80).Concat(Of(second.PadLeft(18), 0xC0)).ToArray();
    }
}
