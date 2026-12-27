using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// The two fires beside whoever lives under a roof, burning on Zelda 3's stands. They are part of the room's picture: that is where the
/// game's own light ("Room ambience") looks for flames, by their colors, to light what is around them.
/// </summary>
public static class Torch
{
    public static readonly int[] X = { 0x48, 0xA8 };
    /// <summary>Their part of the room's picture.</summary>
    public const int Y = 0x38, W = 16, H = 40;
    public const int Steps = 4, Pace = 7;                       // frames each step shows

    private static readonly uint[] s_colors = { 0, 0xFF1048D8, 0xFF1890F8, 0xFF58D8F8 };       // red, orange, yellow

    // The flame, a step: a drop leaning to and fro. 12 wide, 15 high.
    internal static uint Flame(int x, int y, int step)
    {
        double up = (14 - y) / 14.0, lean = Math.Sin(step * Math.PI / 2 + up * 3) * 1.6 * up, off = Math.Abs(x - 5.5 - lean);
        double tall = 1 - (step & 1) * 0.12;
        if (up > tall) return 0;
        double wide = 5.6 * Math.Pow(Math.Sin(Math.PI * Math.Pow(1 - up / tall, 0.75) * 0.80 + 0.12), 0.9);
        return s_colors[off < wide * 0.38 && up < 0.52 ? 3 : off < wide * 0.70 && up < 0.76 ? 2 : off < wide ? 1 : 0];
    }

    /// <summary>Drawn on a room's picture (256 wide).</summary>
    public static void Draw(uint[] room, bool nes, uint[] fire, uint[] lamp, int step)
    {
        foreach (int left in X)
        {
            void Set(int x, int y, uint c) { if (c >> 24 != 0) room[(Y + y) * RomReader.ScreenW + left + x] = c; }
            if (nes)
            {
                for (int i = 0; i < 256; i++) Set((step & 1) != 0 ? 15 - i % 16 : i % 16, 8 + i / 16, fire[i]);
                continue;
            }
            for (int i = 0; i < lamp.Length; i++) Set(i % 16, 8 + i / 16, lamp[i]);
            for (int y = 0; y < 15; y++) for (int x = 0; x < 12; x++) Set(2 + x, 4 + y, Flame(x, y, step));
        }
    }

    /// <summary>The next step, on a room whose bare picture is given.</summary>
    public static void Show(RoomId on, int left, int top, uint[] bare, bool nes, uint[] fire, uint[] lamp, int step)
    {
        var px = (uint[])bare.Clone();
        Draw(px, nes, fire, lamp, step);
        foreach (int x in X)
        {
            var part = new uint[W * H];
            for (int row = 0; row < H; row++) Array.Copy(px, (Y + row) * RomReader.ScreenW + x, part, row * W, W);
            Game.World.Tiles.SetPictureInRoom(on, left + x, top + Y, new ModImage(W, H, part));
        }
    }

    /// <summary>Light for a really dark place too (a mod's night). <paramref name="x"/>, <paramref name="y"/>: the room's picture in the world.</summary>
    public static void Glow(int x, int y)
    {
        foreach (int at in X) Game.World.Lights.Glow(x + at + 8, y + Y + 14, 60, LightColor.Fire, 0.5f);
    }

    /// <summary>What stops Link, by 8-pixel tiles: the stands, and the one between them.</summary>
    public static bool Stops(int x, int y, bool someone) => x is 9 or 10 or 21 or 22 && y is >= 8 and < 12 || someone && x is 15 or 16 && y is 8 or 9;
}
