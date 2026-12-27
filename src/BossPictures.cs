using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>A picture of each dungeon's boss, put together from the player's own file: for the achievements.</summary>
internal static class BossPictures
{
    private static ModImage One(RomReader rom, int type, int level, bool mirrored, int frame, int palette = -1, bool flip = false)
    {
        var (tile, colors) = rom.PictureOfCreature(type, frame);
        if (palette >= 0) colors = palette;
        var px = level == 0 ? rom.LandPieces(tile, colors, mirrored)
            : mirrored ? Beside(rom.Pieces(level, colors, false, tile), rom.Pieces(level, colors, true, tile)) : rom.Pieces(level, colors, false, tile, tile + 2);
        var image = new ModImage(16, 16, px);
        return flip ? image.Crop(0, 0, 16, 16, true) : image;
    }

    private static uint[] Beside(uint[] left, uint[] right)
    {
        var px = new uint[256];
        for (int i = 0; i < 128; i++) (px[i / 8 * 16 + i % 8], px[i / 8 * 16 + 8 + i % 8]) = (left[i], right[i]);
        return px;
    }

    private static ModImage Join(int w, int h, params (ModImage Image, int X, int Y, bool FlipX, bool FlipY)[] parts) =>
        ModImage.Compose(w, h, parts.Select(p => (p.Image, 0, 0, p.Image.Width, p.Image.Height, p.X, p.Y, p.FlipX, p.FlipY)).ToArray());

    private static ModImage[] Dragon(RomReader rom) => new[] { new ModImage(24, 32,
        rom.Pieces(1, RomReader.DragonColors, false, 0xCC, 0xC4, 0xC8).Concat(rom.Pieces(1, RomReader.DragonColors, false, 0xC2, 0xC6, 0xCA)).ToArray()) };

    private static ModImage[] BigDinosaur(RomReader rom) => new[] { Join(32, 16, (One(rom, 0x32, 1, false, 0, RomReader.DodongoColors), 0, 0, false, false), (One(rom, 0x32, 1, false, 1, RomReader.DodongoColors), 16, 0, false, false)) };

    private static ModImage[] Plant(RomReader rom)
    {
        ModImage tall = One(rom, 0x3C, 3, true, 0), wide = One(rom, 0x3C, 3, false, 2);
        return new[] { Join(48, 48, (One(rom, 0x3C, 3, true, 4), 16, 16, false, false), (tall, 16, 0, false, false), (tall, 16, 32, false, true), (wide, 0, 16, false, false), (wide, 32, 16, true, false)) };
    }

    private static ModImage[] Urchin(RomReader rom)
    {
        var corner = One(rom, 0x38, 1, false, 0, RomReader.DodongoColors);
        return new[] { Join(32, 32, (corner, 0, 0, false, false), (corner, 16, 0, true, false), (corner, 0, 16, false, true), (corner, 16, 16, true, true)), One(rom, 0x18, 1, true, 0, RomReader.DodongoColors) };
    }

    private static ModImage[] Spider(RomReader rom)
    {
        ModImage Whole(int type, int colors) => Join(48, 16, (One(rom, type, 3, true, 0, colors), 16, 0, false, false), (One(rom, type, 3, false, 4, colors), 0, 0, false, false), (One(rom, type, 3, false, 5, colors), 32, 0, true, false));
        return new[] { Whole(0x33, 1), Whole(0x34, 2) };
    }

    private static ModImage[] Hydra(RomReader rom)
    {
        int c = rom.Find(0x3F, 0x1C, 0x04, 0x0F, 0x2A, 0x1A, 0x0C) + 3;
        ModImage body = new(24, 32, rom.Pieces(4, c, false, 0xC0, 0xC4, 0xC8).Concat(rom.Pieces(4, c, false, 0xC2, 0xC6, 0xCA)).ToArray()),
            neck = new(8, 16, rom.Pieces(4, c, false, 0xDA)), head = new(8, 16, rom.Pieces(4, c, false, 0xDC));
        return new[] { Join(40, 72, (body, 8, 0, false, false), (neck, 8, 28, false, false), (neck, 6, 38, false, false), (head, 4, 50, false, false), (neck, 22, 28, false, false), (neck, 25, 38, false, false), (head, 28, 50, false, false)) };
    }

    private static ModImage[] King(RomReader rom)
    {
        int c = rom.Find(0x3F, 0x1C, 0x04, 0x0F, 0x16, 0x2C, 0x3C) + 3;
        ModImage P(int f) => One(rom, 0x3E, 9, false, f, c);
        return new[] { Join(32, 32, (P(6), 0, 0, false, false), (P(8), 16, 0, true, false), (P(7), 0, 16, false, false), (P(9), 16, 16, true, false)) };
    }

    /// <summary>The boss of a dungeon.</summary>
    public static ModImage Boss(RomReader rom, int level) => (level switch { 1 or 7 => Dragon(rom), 2 => BigDinosaur(rom), 3 => Plant(rom), 4 or 8 => Hydra(rom), 5 => Urchin(rom), 9 => King(rom), _ => Spider(rom) })[0];
}
