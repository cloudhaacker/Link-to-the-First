using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>Pictures of this game for dungeon enemies: put together from its own sheets, where it has no ready ones to give.</summary>
public static class ZeldaPictures
{
    private const int Flip = 0x4000;

    // pieces: x, y, tile of the sheet (with Flip), 16 pixels wide or 8
    private static readonly (int X, int Y, int Tile, bool Big)[][] s_goriya =
    {
        new[] { (-4, -8, 0x04, true), (12, -8, Flip | 0x04, false), (-4, 8, 0x24, false), (4, 0, Flip | 0x14, true) },          // toward us
        new[] { (-4, -8, 0x04, true), (12, -8, Flip | 0x04, false), (-4, 8, Flip | 0x34, false), (4, 0, Flip | 0x22, true) },
        new[] { (-4, -8, 0x04, false), (4, -8, Flip | 0x04, true), (-4, 0, 0x22, true), (12, 8, Flip | 0x24, false) },
        new[] { (-4, -8, 0x06, true), (12, -8, Flip | 0x06, false), (-4, 8, 0x26, false), (4, 0, Flip | 0x16, true) },          // away
        new[] { (-4, -8, 0x06, true), (12, -8, Flip | 0x06, false), (-4, 8, Flip | 0x35, false), (4, 0, Flip | 0x2A, true) },
        new[] { (-4, -8, 0x06, false), (4, -8, Flip | 0x06, true), (-4, 0, 0x2A, true), (12, 8, 0x35, false) },
        new[] { (-2, -8, 0x0E, true), (0, 0, 0x2C, true) },                                                                    // left
        new[] { (-2, -7, 0x0E, true), (0, 0, 0x2E, true) },
        new[] { (2, -8, Flip | 0x0E, true), (0, 0, Flip | 0x2C, true) },                                                       // right
        new[] { (2, -7, Flip | 0x0E, true), (0, 0, Flip | 0x2E, true) },
    };

    private static readonly (int X, int Y, int Tile, bool Big)[][] s_hand =
    {
        new[] { (-4, 0, 0x26, true), (12, 0, 0x2A, false), (-4, 16, 0x3A, false), (4, 8, 0x28, true) },
        new[] { (-4, 0, 0x2B, true), (12, 0, 0x2F, false), (-4, 16, 0x3F, false), (4, 8, 0x2D, true) },
    };

    /// <summary>10 pictures (3 toward us, 3 away, 2 left, 2 right) of 32 x 32, its place at (8, 8).</summary>
    public static ModImage Goriya(bool blue) => Draw(SpriteSheetId.PopoAndBeamos, blue ? 12 : 20, s_goriya);

    /// <summary>Open and closed, as <see cref="Goriya"/>.</summary>
    public static ModImage Hand() => Draw(SpriteSheetId.Gibdo, 1, s_hand);

    /// <summary>Zelda (16 x 24) as she stands: her head and her dress, two pieces of the sheet of those who follow Link.</summary>
    public static ModImage Zelda()
    {
        try
        {
            byte[] from = Game.Graphics.SpriteSheets[SpriteSheetId.Followers1].Indexes, ram = Game.Memory.g_ram;
            int at = Game.Memory.aux_palette_buffer_offset + 256 + 4 * 32;
            var px = new uint[16 * 24];
            void Piece(int column, int down)
            {
                for (int i = 0; i < 256; i++)
                {
                    int c = from[i / 16 * 128 + column + i % 16], y = down + i / 16;
                    if (c != 0 && y < 24) px[y * 16 + i % 16] = Rgba(ram[at + c * 2] | ram[at + c * 2 + 1] << 8);
                }
            }
            Piece(80, 8);
            Piece(0, 0);
            return px.Count(c => c >> 24 != 0) < 60 ? null : new ModImage(16, 24, px);
        }
        catch (Exception) { return null; }
    }

    private static ModImage Draw(SpriteSheetId sheet, int palette, (int X, int Y, int Tile, bool Big)[][] pictures)
    {
        byte[] from = Game.Graphics.SpriteSheets[sheet].Indexes;
        int[] colors = Game.Graphics.SpritePalettes.Colors(5, palette);
        var px = new uint[32 * 32 * pictures.Length];
        for (int n = 0; n < pictures.Length; n++)
            for (int p = pictures[n].Length - 1; p >= 0; p--)          // the first ones are in front
            {
                var (x, y, tile, big) = pictures[n][p];
                bool flip = (tile & Flip) != 0;
                int size = big ? 16 : 8, left = (tile & 15) * 8, top = (tile >> 4 & 3) * 8;
                for (int dy = 0; dy < size; dy++)
                    for (int dx = 0; dx < size; dx++)
                    {
                        int c = from[(top + dy) * 128 + left + (flip ? size - 1 - dx : dx)], tx = 8 + x + dx, ty = 8 + y + dy;
                        if (c != 0 && tx is >= 0 and < 32 && ty is >= 0 and < 32) px[(n * 32 + ty) * 32 + tx] = Rgba(colors[c - 1]);
                    }
            }
        return new ModImage(32, 32 * pictures.Length, px, 32, 32);
    }

    private static uint Rgba(int c) => 0xFF000000u | (uint)((c & 31) << 3) | (uint)((c >> 5 & 31) << 11) | (uint)((c >> 10 & 31) << 19);
}

/// <summary>For those who start out of sight (Leevers, Zols): the game takes the wrong graphics for them, from a picture with nothing in it.</summary>
public sealed class HiddenLook : ILook
{
    private readonly Dictionary<int, SpriteFrame> _frames = new();
    public void Draw(Actor actor, int priority)
    {
        if (actor is not Sprite s || s.AiState == 0) return;
        if (!_frames.TryGetValue(s.Frame, out var frame)) _frames[s.Frame] = frame = s.SpriteType.Pictures.Frame(s.Frame, 0, 2);
        Put(frame, s, s.X, s.Y - s.Z, s.FlipX, priority);
    }

    /// <summary>A frame of the game's drawn where it draws it, white by turns while its sprite is hit.</summary>
    public static void Put(SpriteFrame frame, Sprite s, int x, int y, bool flipX, int priority = 2)
    {
        if (frame == null) return;
        if (s.HitFlash > 0 && (Game.World.FrameCounter & 2) != 0)
            Game.Graphics.DrawWorld(frame.Image, 0, x - frame.OriginX, y - frame.OriginY, priority, flipX, false, true);
        else frame.Draw(x, y, 0, flipX, priority);
    }
}
