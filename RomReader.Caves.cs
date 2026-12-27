namespace LinkToTheFirst;

/// <summary>What is inside a cave, as the player's file has it.</summary>
public sealed record CaveInfo(int Kind, byte[] Text, int[] Items, int[] Prices, int Flags)
{
    public bool PicksUp => (Flags & 1) != 0;
    public bool Pays => (Flags & 2) != 0;
    public bool ShowsItems => (Flags & 4) != 0;
    public bool ShowsPrices => (Flags & 8) != 0;
    public bool IsHint => (Flags & 0x10) != 0;
    public bool IsMoneyGame => (Flags & 0x20) != 0;
    public bool NeedsHearts => (Flags & 0x40) != 0;
    public bool ShowsMinus => (Flags & 0x80) != 0;
    /// <summary>Its person and gift are there only once.</summary>
    public bool IsOnce => Kind is < 4 or 7 or 8 or >= 17;
    public bool IsDoorCharge => Kind == 7;
    public bool IsMedicineShop => Kind == 10;
    public bool IsMoneyGift => Kind >= 17;
}

public sealed partial class RomReader
{
    public const int NoItem = 0x3F, CaveKinds = 20;

    private const int TextTable = 0x4000, TextBank = 0x4000, TextOf = 0x45A2, HintTexts = 0x493B, CaveData = Attributes + 0x200,
        ItemSlots = 0x6B14, ItemKinds = 0x6B38, SlotColors = 0x6B5C, Animations = 0x6E04, Frames = 0x6E83, FrameColors = 0x6F4F,
        ItemFrames = 0x7127, ItemTiles = 0x714C, CaveColors = 0x1A25D + 3, CommonSprites = 0x807F, WorldSprites = 0xD15B,
        TitleSprites = 0x4DB4;                             // (loaded with the title, and still there in the game: the ladder)

    public CaveInfo CaveOf(int kind)
    {
        int selector = _rom[TextOf + kind], at = CaveData + kind * 3;
        int a = _rom[at], b = _rom[at + 1], c = _rom[at + 2];
        int flags = a & 0xC0 | (b & 0xC0) >> 2 | (c & 0xC0) >> 4 | (selector & 0x80) >> 6 | (selector & 0x40) >> 6;
        return new CaveInfo(kind, TextAt(selector & 0x3F), new[] { a & 0x3F, b & 0x3F, c & 0x3F },
            new int[] { _rom[at + 60], _rom[at + 61], _rom[at + 62] }, flags);
    }

    /// <summary>What a hint seller says of the ware chosen.</summary>
    public byte[] HintText(int kind, int chosen) => TextAt(_rom[HintTexts + (kind == 11 ? 0 : 3) + chosen]);

    private byte[] TextAt(int selector)
    {
        int at = TextBank + (_rom[TextTable + selector] | _rom[TextTable + selector + 1] << 8) - 0x8000, end = at;
        while ((_rom[end] & 0xC0) != 0xC0) end++;
        return _rom[at..(end + 1)];
    }

    /// <summary>A letter, digit or sign of the file (8 x 8), in the cave's text color.</summary>
    public uint[] Letter(int tile)
    {
        var px = new uint[64];
        Tile(px, 8, 0, 0, PictureOf(tile), CaveColors, false, false);
        return px;
    }

    /// <summary>A cave's person (16 x 16).</summary>
    public uint[] Person(int kind) => Creature(0x6A + kind, kind < 17);
    /// <summary>The fires beside him.</summary>
    public uint[] Fire() => Creature(0x40, false);
    /// <summary>What is left of Ganon.</summary>
    public uint[] Ashes()
    {
        int c = Find(0x3F, 0x1C, 0x04, 0x0F, 0x16, 0x2C, 0x3C) + 3;                  // (his own colors, all turned to reds)
        uint Red(uint p) => p == NesColor(0x2C) ? NesColor(0x06) : p == NesColor(0x3C) ? NesColor(0x17) : p;
        return Pieces(9, c, false, 0xEA, 0xEC).Select(Red).ToArray();
    }

    /// <summary>A picture (16 x 16) of someone on the land: two pieces, or one and its mirror image.</summary>
    public uint[] LandPieces(int tile, int colors, bool mirrored)
    {
        var px = new uint[256];
        Half(px, 0, tile, colors, false);
        Half(px, 8, mirrored ? tile : tile + 2, colors, mirrored);
        return px;
    }

    /// <summary>Where these bytes are in the file.</summary>
    public int Find(params byte[] bytes) => _rom.AsSpan().IndexOf(bytes);

    private uint[] Creature(int type, bool mirrored)
    {
        int frame = _rom[Animations + type + 1], tile = _rom[Frames + frame], colors = _rom[FrameColors + frame] & 3;
        var px = new uint[256];
        Half(px, 0, tile, colors, false);
        Half(px, 8, mirrored ? tile : tile + 2, colors, mirrored);
        return px;
    }

    /// <summary>How an item is drawn: its left piece and its colors (-1: more than one).</summary>
    public (int Tile, int Colors) ItemLook(int id)
    {
        int slot = _rom[ItemSlots + id], kind = _rom[ItemKinds + id], value = kind == 0x30 ? 0xFF : kind & 15, colors = _rom[SlotColors + slot];
        bool blinks = slot is 0x16 or 0x19 or 0x1A or 0x1B;
        if (slot is 0 or 2 or 4 or 7 or 0xB) colors = colors + value & 0xFF;
        if (slot == 0 && colors == 2) slot = 0x20;
        return (_rom[ItemTiles + _rom[ItemFrames + slot]], blinks ? -1 : colors & 3);
    }

    /// <summary>An item (16 x 16).</summary>
    public uint[] Item(int id)
    {
        int slot = _rom[ItemSlots + id], kind = _rom[ItemKinds + id], value = kind == 0x30 ? 0xFF : kind & 15, colors = _rom[SlotColors + slot];
        if (slot is 0x16 or 0x19 or 0x1A or 0x1B) colors = slot == 0x19 ? 2 : 1;                 // (these blink between two)
        if (slot is 0 or 2 or 4 or 7 or 0xB) colors = colors + value & 0xFF;
        if (slot == 0 && colors == 2) slot = 0x20;
        int tile = _rom[ItemTiles + _rom[ItemFrames + slot]];
        var px = new uint[256];
        if (tile is 0xF3 or >= 0x20 and < 0x62) Half(px, 4, tile, colors & 3, false);
        else if (tile < 0x7C)
        {
            Half(px, tile < 0x6C ? 7 : 8, tile, colors & 3, true);
            Half(px, 0, tile, colors & 3, false);
        }
        else
        {
            Half(px, 0, tile, colors & 3, false);
            Half(px, 8, tile + 2, colors & 3, false);
        }
        return px;
    }

    // Half a sprite, 8 x 16: an odd tile is of the background's pictures.
    private void Half(uint[] px, int x, int tile, int colors, bool flip)
    {
        for (int i = 0; i < 2; i++)
        {
            int t = (tile & 0xFE) + i;
            int src = (tile & 1) != 0 ? PictureOf(t) : t < 0x70 ? CommonSprites + t * 16 : t >= 0x8E ? WorldSprites + (t - 0x8E) * 16 : TitleSprites + (t - 0x70) * 16;
            Tile(px, 16, x, i * 8, src, Info + 3 + 16 + colors * 4, flip, false);
        }
    }

    private void Tile(uint[] px, int width, int ox, int oy, int src, int pal, bool flip, bool opaque)
    {
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
            {
                int bit = flip ? x : 7 - x, c = _rom[src + y] >> bit & 1 | (_rom[src + y + 8] >> bit & 1) << 1;
                if (c != 0 || opaque) px[(oy + y) * width + ox + x] = Nes[(c == 0 ? 0x0F : _rom[pal + c]) & 0x3F];
            }
    }
}
