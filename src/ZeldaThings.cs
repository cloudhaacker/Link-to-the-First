using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>What Triforge's own game shows for the first game's things and people; what it has nothing like stays the cartridge's.</summary>
public static class ZeldaThings
{
    private static readonly Dictionary<int, ReceiptId> s_like = new()
    {
        [0x00] = ReceiptId.Bomb, [0x01] = ReceiptId.FightersSword, [0x02] = ReceiptId.MasterSword, [0x03] = ReceiptId.TemperedSword, [0x05] = ReceiptId.Flute,
        [0x06] = ReceiptId.Lamp, [0x07] = ReceiptId.Lamp, [0x08] = ReceiptId.Arrow, [0x09] = ReceiptId.Arrow, [0x0A] = ReceiptId.Bow, [0x0B] = ReceiptId.BigKey,
        [0x0F] = ReceiptId.FiveRupees, [0x10] = ReceiptId.CaneOfByrna, [0x11] = ReceiptId.BookOfMudora, [0x12] = ReceiptId.BlueMail, [0x13] = ReceiptId.RedMail,
        [0x14] = ReceiptId.PowerGlove, [0x16] = ReceiptId.Compass, [0x17] = ReceiptId.Map, [0x18] = ReceiptId.OneRupee, [0x19] = ReceiptId.SmallKey,
        [0x1A] = ReceiptId.HeartContainer, [0x1C] = ReceiptId.FireShield, [0x1D] = ReceiptId.Boomerang, [0x1E] = ReceiptId.MagicBoomerang,
        [0x1F] = ReceiptId.BluePotion, [0x20] = ReceiptId.RedPotion, [0x22] = ReceiptId.Heart,
    };

    /// <summary>A thing (16 x 16) by the file's number. Null: its colors are not there yet (a sword's and a shield's come with the place).</summary>
    public static ModImage Item(RomReader rom, int id, bool nes)
    {
        if (!nes && id is 0x1B or 0x0E) return Triforce();
        if (nes || !s_like.TryGetValue(id, out var like) || Game.Items.ReceiptIcon(like, id is not (0x01 or 0x02 or 0x03 or 0x1C)) is not { } icon)
        {
            // (the ladder, the raft, the letter...: painted over)
            var own = new ModImage(16, 16, id == 0x0E ? rom.Pieces(9, 2, false, 0xF2, 0xF4) : rom.Item(id));
            return nes ? own : new Art(own).Painted.Crop(1, 1, 16, 16);
        }
        var px = new uint[256];
        int w = Math.Min(16, icon.Width), h = Math.Min(16, icon.Height);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[(y + (16 - h) / 2) * 16 + x + (16 - w) / 2] = icon.GetPixel(x, y);
        if (id is 0x01 or 0x02 or 0x03 or 0x1C) InItsOwn(px, id);
        if (id is 0x01 or 0x02 or 0x03 or 0x1C && !px.Any(c => c >> 24 != 0 && (c & 255) + (c >> 8 & 255) + (c >> 16 & 255) > 420)) return null;
        return new ModImage(16, 16, px);
    }

    // The place has the colors of the sword and the shield Link holds now; this one has its own, those it will have in his hand.
    private static void InItsOwn(uint[] px, int id)
    {
        const int Swords = 217, Shields = 220;                      // (where the screen's colors have the two)
        static uint Coarse(uint c) => c >> 3 & 0x1F1F1F;             // (a picture's colors are a little off the screen's)
        bool shield = id == 0x1C;
        var own = Game.Graphics.Palettes[shield ? PaletteId.Shield : PaletteId.Sword];
        int first = shield ? Shields : Swords, n = shield ? 4 : 3, from = (shield ? 1 : id - 1) * n;
        var now = Enumerable.Range(0, n).Select(i => Coarse(Game.Graphics.ScreenColors[first + i])).ToArray();
        for (int i = 0; i < px.Length; i++)
            if (px[i] >> 24 != 0 && Array.IndexOf(now, Coarse(px[i])) is >= 0 and var c) px[i] = own[from + c];
    }

    // A golden triangle: the other game has it only as a scene of its own.
    private static ModImage Triforce()
    {
        var px = new uint[256];
        for (int y = 0; y < 14; y++)
            for (int x = 0; x < 16; x++)
            {
                int half = y / 2 + 1, d = x < 8 ? 7 - x : x - 8;
                if (d >= half) continue;
                px[(y + 1) * 16 + x] = d == half - 1 || y == 13 ? 0xFF105088 : x < 8 && d >= half - 3 ? 0xFFB8F8F8 : x < 8 ? 0xFF40D8F8 : 0xFF20A0E0;
            }
        return new ModImage(16, 16, px);
    }

    /// <summary>A cave's person (16 x 24, his head 8 over his place): an old man, an old woman, a seller, a monster.</summary>
    public static ModImage Person(RomReader rom, int kind)
    {
        var like = kind >= 17 ? SpriteId.Moblin : rom.Person(kind).SequenceEqual(rom.Person(9)) ? SpriteId.ElderWife : rom.Person(kind).SequenceEqual(rom.Person(13)) ? SpriteId.Shopkeeper : SpriteId.Elder;
        var px = new uint[16 * 24];
        try
        {
            var image = Game.Sprites[like].Pictures.Frame(0)?.Image;
            if (image != null)
            {
                int w = image.FrameWidth, h = image.FrameHeight, foot = 0, head = h, left = w, right = 0;
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (image.GetPixel(x, y) >> 24 != 0) { foot = y + 1; head = Math.Min(head, y); left = Math.Min(left, x); right = Math.Max(right, x + 1); }
                int ox = (16 - (right - left)) / 2 - left;
                for (int y = head; y < foot; y++) for (int x = left; x < right; x++) if (y + 24 - foot >= 0 && x + ox is >= 0 and < 16) px[(y + 24 - foot) * 16 + x + ox] = image.GetPixel(x, y);
                return new ModImage(16, 24, px);
            }
        }
        catch (Exception) { }                                       // (no picture of him: the cartridge's)
        rom.Person(kind).CopyTo(px, 16 * 8);
        return new ModImage(16, 24, px);
    }
}
