using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>What enemies come out of, as in the first game: a cloud that swells, thins out and is gone.</summary>
public static class Smoke
{
    private static readonly ModImage[] s_puffs = { Cloud(4.5, 0), Cloud(7, 0), Cloud(7.5, 1), Cloud(7.5, 2) };
    
    /// <summary>How long it is there, in frames.</summary>
    public const int Lasts = 36;

    /// <summary>The cloud at that place of the world (16 x 16 pixels), <paramref name="age"/> frames old.</summary>
    public static void Draw(int x, int y, int age) => Game.Graphics.DrawWorld(s_puffs[Math.Clamp(age * 4 / Lasts, 0, 3)], 0, x, y, 2);

    private static ModImage Cloud(double size, int holes)
    {
        var px = new uint[256];
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                double dx = x - 7.5, dy = y - 7.5, far = Math.Sqrt(dx * dx + dy * dy), rim = size - 1.2 + Math.Sin(Math.Atan2(dy, dx) * 6) * 0.9;
                if (far > rim || holes > 0 && far < rim * holes * 0.36 || holes == 2 && ((x ^ y) & 3) == 0) continue;
                px[y * 16 + x] = far > rim - 1.3 ? 0xFFB08878u : far > rim - 3 ? 0xFFF0D8C8u : 0xFFFFFFFFu;
            }
        return new ModImage(16, 16, px);
    }
}
