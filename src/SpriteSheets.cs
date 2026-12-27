using System.IO.Compression;
using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// Two pictures for whoever draws the sprites still missing: everyone of the first game beside the nearest this game has, and
/// everyone this game has. Made on the player's computer, from his own files, and kept there.
/// </summary>
public static class SpriteSheets
{
    private enum Match { None, Near, Same }

    private sealed record Row(Match Match, string Name, Func<RomReader, ModImage[]> First, string OtherName, SpriteId? Other, string Note = "");

    // ---- The first game's pictures

    // One picture of 16 x 16 for each frame. "level": whose graphics (0: the land's); mirrored: half of it, twice.
    private static Func<RomReader, ModImage[]> Of(int type, int level, bool mirrored, params int[] frames) => rom => frames.Select(f => One(rom, type, level, mirrored, f)).ToArray();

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

    private static ModImage[] Eyes(RomReader rom) => new[] { One(rom, 0x47, 9, true, 0), One(rom, 0x25, 9, true, 0) };

    /// <summary>The boss of a level, for its achievement.</summary>
    public static ModImage Boss(RomReader rom, int level) => (level switch { 1 or 7 => Dragon(rom), 2 => BigDinosaur(rom), 3 => Plant(rom), 4 or 8 => Hydra(rom), 5 => Urchin(rom), 9 => King(rom), _ => Spider(rom) })[0];

    // Pieces one behind the other.
    private static ModImage[] Worm(RomReader rom, int level, int colors, params int[] tiles) =>
        new[] { Join(tiles.Length * 8, 16, tiles.Select((t, i) => (new ModImage(8, 16, rom.Pieces(level, colors, false, t)), i * 8, 0, false, false)).ToArray()) };

    private static Func<RomReader, ModImage[]> People(params int[] kinds) => rom => kinds.Select(k => new ModImage(16, 16, rom.Person(k))).ToArray();
    private static Func<RomReader, ModImage[]> Things(params int[] items) => rom => items.Select(k => new ModImage(16, 16, rom.Item(k))).ToArray();

    private static readonly Row[] s_rows =
    {
        // no one like them
        new(Match.None, "Aquamentus (1, 7)", Dragon, "nothing like it", null),
        new(Match.None, "Dodongo (2, 5, 7)", BigDinosaur, "only small: Kodongo", SpriteId.Kodongo),
        new(Match.None, "Manhandla (3, 4, 8)", Plant, "nothing like it", null),
        new(Match.None, "Gohma (6, 8)", Spider, "nothing like it", null),
        new(Match.None, "Digdogger (5, 7)", Urchin, "nearest: Vitreous", SpriteId.Vitreous),
        new(Match.None, "Patra (9)", Eyes, "nearest: Vitreous' eyes", SpriteId.VitreousEye),
        new(Match.None, "Vire (4, 6, 9)", Of(0x12, 4, true, 0, 1), "nothing like it", null),
        new(Match.None, "Pols Voice (5, 8)", Of(0x16, 3, true, 0, 1), "nothing like it", null),
        // near enough to stand in
        new(Match.Near, "Gleeok (4, 6, 8)", Hydra, "Trinexx, 3 heads too", SpriteId.TrinexxFireHead),
        new(Match.Near, "Like Like (4, 6, 9)", Of(0x17, 4, true, 0, 1), "Pikit, a shield thief too", SpriteId.Pikit),
        new(Match.Near, "Darknut (3, 5, 8)", rom => new[] { One(rom, 0x0B, 3, true, 0), One(rom, 0x0C, 3, true, 0) }, "Soldiers (used now)", SpriteId.BlueSwordSoldier),
        new(Match.Near, "Peahat", Of(0x1A, 0, true, 0, 1), "Ropa (used now)", SpriteId.Ropa),
        new(Match.Near, "Ghini", Of(0x21, 0, false, 0, 1), "Poe (used now)", SpriteId.Poe),
        new(Match.Near, "Blade trap", Of(0x49, 1, true, 0), "Spike block (used now)", SpriteId.SpikeBlock),
        new(Match.Near, "Bubble", Of(0x2B, 1, true, 0), "Anti-fairy (used now)", SpriteId.AntiFairy),
        new(Match.Near, "Hungry Goriya", Of(0x36, 1, false, 0), "Goriya", null, "goriya"),
        new(Match.Near, "Old man", People(0), "Elder", SpriteId.Elder),
        new(Match.Near, "Old woman", People(9), "Elder's wife", SpriteId.ElderWife),
        new(Match.Near, "Merchant", People(13), "Shopkeeper", SpriteId.Shopkeeper),
        // in both
        new(Match.Same, "Octorok", Of(0x07, 0, true, 0), "Octorok (used now)", SpriteId.Octorok),
        new(Match.Same, "Moblin", rom => new[] { One(rom, 0x04, 0, false, 0), One(rom, 0x03, 0, false, 0) }, "Moblin (used now)", SpriteId.Moblin),
        new(Match.Same, "Tektite", rom => new[] { One(rom, 0x0E, 0, true, 0), One(rom, 0x0D, 0, true, 0) }, "Tektite (used now)", SpriteId.Tektite),
        new(Match.Same, "Leever", Of(0x0F, 0, true, 3, 4), "Leever (used now)", SpriteId.Leever),
        new(Match.Same, "Lynel", rom => new[] { One(rom, 0x02, 0, false, 0), One(rom, 0x01, 0, false, 0) }, "Lynel (used now)", SpriteId.Lynel),
        new(Match.Same, "Zora", Of(0x11, 0, true, 2, 3), "Zora", SpriteId.FireballZora, "2"),
        new(Match.Same, "Armos", Of(0x1E, 0, false, 0, 1), "Armos statue (used now)", SpriteId.ArmosStatue),
        new(Match.Same, "Falling rock", Of(0x20, 0, false, 0), "Boulder", SpriteId.Boulder),
        new(Match.Same, "Stalfos", Of(0x2A, 1, false, 0), "Stalfos (used now)", SpriteId.Stalfos),
        new(Match.Same, "Keese", Of(0x1B, 1, true, 0, 1), "Keese (used now)", SpriteId.Keese),
        new(Match.Same, "Gel", rom => new[] { new ModImage(8, 16, rom.Pieces(1, 3, false, rom.PictureOfCreature(0x15, 0).Tile)) }, "Zol, small (used now)", SpriteId.Blob),
        new(Match.Same, "Zol", Of(0x13, 3, true, 0), "Zol (used now)", SpriteId.Blob),
        new(Match.Same, "Goriya", rom => new[] { One(rom, 0x06, 1, false, 0), One(rom, 0x05, 1, false, 0) }, "Goriya (used now)", null, "goriya"),
        new(Match.Same, "Wallmaster", Of(0x27, 1, false, 0), "Wallmaster (used now)", null, "hand"),
        new(Match.Same, "Rope", Of(0x28, 1, false, 0), "Rope (used now)", SpriteId.Rope),
        new(Match.Same, "Gibdo", Of(0x30, 3, false, 0), "Gibdo (used now)", SpriteId.Gibdo),
        new(Match.Same, "Wizzrobe", rom => new[] { One(rom, 0x24, 4, false, 0), One(rom, 0x23, 4, false, 0) }, "Wizzrobe (used now, dyed)", SpriteId.Wizzrobe),
        new(Match.Same, "Moldorm", rom => Worm(rom, 1, 2, 0x44, 0x44, 0x44, 0x44, 0x44), "Mini-Moldorm (used now)", SpriteId.MiniMoldorm),
        new(Match.Same, "Lanmola (9)", rom => Worm(rom, 9, 2, 0x9E, 0xA0, 0xA0, 0xA0).Concat(Worm(rom, 9, 1, 0x9E, 0xA0, 0xA0, 0xA0)).ToArray(), "Lanmolas", SpriteId.Lanmolas),
        new(Match.Same, "Fairy", Things(0x23), "Fairy (used now)", SpriteId.Fairy),
        new(Match.Same, "Zelda", Of(0x37, 9, true, 0), "Zelda", SpriteId.Zelda),
        new(Match.Same, "Ganon (9)", King, "Ganon", SpriteId.Ganon),
    };

    // ---- This game's

    private static ModImage[] Pictures(SpriteId id, int most)
    {
        var found = new List<(ModImage Image, int Filled)>();
        foreach (int behavior in new[] { -1, 1, 2, 3 })
        {
            for (int n = 0; n < 16; n++)
            {
                ModImage image = null;
                try { image = Game.Sprites[id].Pictures.Frame(n, 0, behavior)?.Image; } catch (Exception) { }          // (some have none away from their own place)
                if (image == null) continue;
                image = Trim(image);
                if (image == null) continue;
                int filled = image.GetPixels().Count(p => p >> 24 != 0);
                if (filled < 12 || found.Any(f => f.Filled == filled && f.Image.Width == image.Width && f.Image.GetPixels().SequenceEqual(image.GetPixels()))) continue;
                found.Add((image, filled));
            }
            if (found.Count > 0) break;
        }
        if (found.Count == 0) return Array.Empty<ModImage>();
        int whole = found.Max(f => f.Filled);
        return found.Where(f => f.Filled * 2 >= whole).Take(most).Select(f => f.Image).ToArray();
    }

    private static ModImage Trim(ModImage image)
    {
        var px = image.GetPixels();
        int w = image.Width, x0 = w, x1 = -1, y0 = image.Height, y1 = -1;
        for (int i = 0; i < px.Length; i++)
            if (px[i] >> 24 != 0) (x0, x1, y0, y1) = (Math.Min(x0, i % w), Math.Max(x1, i % w), Math.Min(y0, i / w), Math.Max(y1, i / w));
        return x1 < 0 ? null : image.Crop(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    private static ModImage[] OthersOf(Row row) => row.Note switch
    {
        "goriya" => new[] { Trim(ZeldaPictures.Goriya(false).Crop(0, 0, 32, 32)), Trim(ZeldaPictures.Goriya(true).Crop(0, 0, 32, 32)) },
        "hand" => new[] { Trim(ZeldaPictures.Hand().Crop(0, 0, 32, 32)) },
        _ => row.Other is { } id ? Pictures(id, 4).Skip(row.Note == "" ? 0 : int.Parse(row.Note)).Take(1).ToArray() : Array.Empty<ModImage>()
    };

    // ---- The sheets

    private sealed class Sheet
    {
        public readonly int W, H;
        public readonly uint[] Px;
        public Sheet(int w, int h, uint color) { (W, H, Px) = (w, h, new uint[w * h]); Array.Fill(Px, color); }
        public void Box(int x, int y, int w, int h, uint color) { for (int j = y; j < y + h; j++) Array.Fill(Px, color, j * W + x, w); }
        public void Put(ModImage image, int x, int y, int left = 0, int top = 0, int right = int.MaxValue, int bottom = int.MaxValue)
        {
            var from = image.GetPixels();
            for (int i = 0; i < from.Length; i++)
            {
                int tx = x + i % image.Width, ty = y + i / image.Width;
                if (from[i] >> 24 != 0 && tx >= left && tx < Math.Min(W, right) && ty >= top && ty < Math.Min(H, bottom)) Px[ty * W + tx] = from[i];
            }
        }
        public void Write(string text, int x, int y, uint color) => Put(Game.Graphics.Font.Picture(text, color), x, y);
        /// <summary>Pictures one beside the other, in the middle of a box.</summary>
        public void Middle(ModImage[] images, int x, int y, int w, int h)
        {
            int wide = images.Sum(i => i.Width) + 4 * (images.Length - 1), at = x + (w - wide) / 2;
            foreach (var i in images) { Put(i, at, y + (h - i.Height) / 2, x, y, x + w, y + h); at += i.Width + 4; }
        }
    }

    private const uint Back = 0xFF302820, White = 0xFFF8F8F8, Grey = 0xFFB0A8A0;
    private const int Scale = 2;

    public static string Save(ModContext ctx, RomReader rom)
    {
        try
        {
            Png(ctx.PathOf("Sprites - Zelda 1 beside Zelda 3.png"), Compared(rom));
            Png(ctx.PathOf("Sprites - everyone in Zelda 3.png"), Everyone());
            ctx.Log("Sprite sheets saved in " + ctx.Folder);
            return "Saved: two pictures named Sprites, in the mod's folder (Mods, LinkToTheFirst).";
        }
        catch (Exception e)
        {
            ctx.LogWarning("Sprite sheets: " + e);
            return "The sheets could not be saved. The log says why.";
        }
    }

    private static Sheet Compared(RomReader rom)
    {
        const int Across = 3, CardW = 320, Head = 24;
        var groups = new[] { (Match.None, "Not in Zelda 3: these need new art", 0xFF3838C0u, 88), (Match.Near, "Not in Zelda 3, but something near can stand in", 0xFF2890C8u, 98), (Match.Same, "In both games", 0xFF50A038u, 72) };
        int Rows(Match m) => (s_rows.Count(r => r.Match == m) + Across - 1) / Across;
        var sheet = new Sheet(Across * CardW + 8, 30 + groups.Sum(g => Head + Rows(g.Item1) * g.Item4 + 8), Back);
        sheet.Write("Left: Zelda 1.  Right: the nearest in Zelda 3.  Numbers: the dungeons they are in.", 8, 8, White);
        int y = 30;
        foreach (var (match, title, color, cardH) in groups)
        {
            sheet.Box(4, y, sheet.W - 8, 20, color);
            sheet.Write(title, 10, y + 3, White);
            y += Head;
            int n = 0;
            foreach (var row in s_rows.Where(r => r.Match == match))
            {
                int x = 4 + n % Across * CardW, top = y + n / Across * cardH;
                sheet.Box(x + 1, top, CardW - 2, cardH - 3, 0xFF584838);
                sheet.Box(x + 1, top, 3, cardH - 3, color);
                sheet.Write(row.Name, x + 8, top + 2, White);
                sheet.Write(row.OtherName, x + CardW / 2 + 4, top + 2, Grey);
                sheet.Middle(row.First(rom), x + 4, top + 17, CardW / 2 - 8, cardH - 22);
                var others = OthersOf(row);
                sheet.Middle(others, x + CardW / 2, top + 17, CardW / 2 - 4, cardH - 22);
                if (others.Length == 0 && row.Other != null) sheet.Write("(no picture to show)", x + CardW / 2 + 4, top + 20, Grey);
                n++;
            }
            y += Rows(match) * cardH + 8;
        }
        return sheet;
    }

    private static Sheet Everyone()
    {
        const int Across = 8, CellW = 140, CellH = 82;
        var all = new List<(string Name, ModImage[] Images)>();
        var none = new List<string>();
        for (int i = 0; i <= 0xF2; i++)
        {
            var id = (SpriteId)i;
            var images = Pictures(id, 4);
            while (images.Length > 1 && images.Sum(p => p.Width + 4) > CellW - 8) images = images[..^1];
            if (images.Length == 0 && id == SpriteId.Wallmaster) images = new[] { Trim(ZeldaPictures.Hand().Crop(0, 0, 32, 32)) };
            string name = string.Concat(id.ToString().Select((c, k) => k > 0 && char.IsUpper(c) ? " " + c : c.ToString()));
            if (images.Length > 0) all.Add((name, images)); else none.Add(name);
        }
        all.Add(("Goriya", new[] { Trim(ZeldaPictures.Goriya(false).Crop(0, 0, 32, 32)), Trim(ZeldaPictures.Goriya(true).Crop(0, 0, 32, 32)) }));
        int rows = (all.Count + Across - 1) / Across, words = (none.Count + 4) / 5;
        var sheet = new Sheet(Across * CellW + 8, 30 + rows * CellH + 24 + words * 16 + 8, Back);
        sheet.Write("Everyone in Zelda 3 (characters, enemies, items and traps). The odd scraps are leftovers of the game's own pictures.", 8, 8, White);
        for (int n = 0; n < all.Count; n++)
        {
            int x = 4 + n % Across * CellW, y = 30 + n / Across * CellH;
            sheet.Box(x + 1, y + 1, CellW - 2, CellH - 2, 0xFF584838);
            sheet.Write(all[n].Name, x + 5, y + 2, White);
            sheet.Middle(all[n].Images, x + 3, y + 18, CellW - 6, CellH - 21);
        }
        int at = 30 + rows * CellH + 8;
        sheet.Write("No picture to show (the engine gives none for these by themselves):", 8, at, White);
        for (int n = 0; n < none.Count; n++) sheet.Write(none[n], 8 + n % 5 * 220, at + 18 + n / 5 * 16, Grey);
        return sheet;
    }

    // ---- A PNG file: 8 bits a color, each line as it is.

    private static void Png(string path, Sheet sheet)
    {
        int w = sheet.W * Scale, h = sheet.H * Scale;
        using var lines = new MemoryStream();
        using (var z = new ZLibStream(lines, CompressionLevel.Optimal, true))
        {
            var line = new byte[1 + w * 3];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    uint c = sheet.Px[y / Scale * sheet.W + x / Scale];
                    (line[1 + x * 3], line[2 + x * 3], line[3 + x * 3]) = ((byte)c, (byte)(c >> 8), (byte)(c >> 16));
                }
                z.Write(line);
            }
        }
        using var file = new MemoryStream();
        file.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        void Chunk(string kind, byte[] data)
        {
            byte[] body = System.Text.Encoding.ASCII.GetBytes(kind).Concat(data).ToArray();
            file.Write(Big((uint)data.Length));
            file.Write(body);
            file.Write(Big(Crc(body)));
        }
        Chunk("IHDR", Big((uint)w).Concat(Big((uint)h)).Concat(new byte[] { 8, 2, 0, 0, 0 }).ToArray());
        Chunk("IDAT", lines.ToArray());
        Chunk("IEND", Array.Empty<byte>());
        File.WriteAllBytes(path, file.ToArray());
    }

    private static byte[] Big(uint v) => new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };

    private static uint Crc(byte[] data)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte b in data) { c ^= b; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ c >> 1 : c >> 1; }
        return ~c;
    }
}
