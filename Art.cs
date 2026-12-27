using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// Pictures of those only the first game has: as the player's file has them (three flat colors), and painted over for the other look:
/// lit from the top left, rounded, with a dark line around them, as the pictures of Triforge's own game are.
/// </summary>
public sealed class Art
{
    /// <summary>Which of the two is shown.</summary>
    public static bool Nes;

    private readonly ModImage _plain, _painted;

    public Art(ModImage plain) => (_plain, _painted) = (plain, Paint(plain));
    public Art(int w, int h, uint[] px, int frameW, int frameH) : this(new ModImage(w, h, px, frameW, frameH)) { }

    public void Draw(int frame, int x, int y, int priority = 2, bool flipX = false, bool flipY = false, bool flash = false)
    {
        if (Nes) Game.Graphics.DrawWorld(_plain, frame, x, y, priority, flipX, flipY, flash);
        else Game.Graphics.DrawWorld(_painted, frame, x - 1, y - 1, priority, flipX, flipY, flash);
    }

    public ModImage Painted => _painted;

    // Each picture gets a line of one pixel more all around.
    private static ModImage Paint(ModImage plain)
    {
        int fw = plain.FrameWidth, fh = plain.FrameHeight, count = plain.Height / fh, w = fw + 2, h = fh + 2;
        var from = plain.GetPixels();
        var to = new uint[w * h * count];
        for (int n = 0; n < count; n++)
        {
            uint At(int x, int y) => x < 0 || y < 0 || x >= fw || y >= fh ? 0 : from[(n * fh + y) * plain.Width + x];
            bool In(int x, int y) => At(x, y) >> 24 != 0;
            // how deep inside the shape each pixel lies, and inside its own patch of color
            int Deep(int x, int y, bool same)
            {
                uint c = At(x, y);
                for (int r = 1; r <= 4; r++)
                    for (int i = -r; i <= r; i++)
                        foreach (var (dx, dy) in new[] { (i, -r), (i, r), (-r, i), (r, i) })
                            if (dx * dx + dy * dy <= r * r + 1 && (same ? At(x + dx, y + dy) != c : !In(x + dx, y + dy))) return r;
                return 5;
            }
            var shape = new double[fw * fh];
            for (int y = 0; y < fh; y++) for (int x = 0; x < fw; x++) if (In(x, y)) shape[y * fw + x] = Math.Sqrt(Deep(x, y, false)) * 1.5 + Math.Sqrt(Deep(x, y, true)) * 0.7;
            double High(int x, int y) => x < 0 || y < 0 || x >= fw || y >= fh ? 0 : shape[y * fw + x];
            for (int y = -1; y <= fh; y++)
                for (int x = -1; x <= fw; x++)
                {
                    ref uint o = ref to[(n * h + y + 1) * w + x + 1];
                    if (!In(x, y))
                    {
                        uint near = In(x - 1, y) ? At(x - 1, y) : In(x + 1, y) ? At(x + 1, y) : In(x, y - 1) ? At(x, y - 1) : In(x, y + 1) ? At(x, y + 1) : 0;
                        if (near != 0) o = Tone(near, 0.22, 0.10);
                        continue;
                    }
                    double sx = High(x + 1, y) - High(x - 1, y), sy = High(x, y + 1) - High(x, y - 1);
                    double light = (sx * 0.55 + sy * 0.85) / Math.Sqrt(sx * sx + sy * sy + 1.6);      // (rising to the right and down: lit)
                    light = Math.Round(light * 3) / 3;                                                   // a few clear steps, as pixels are painted
                    o = Tone(At(x, y), 0.80 + light * 0.34, light > 0.5 ? 0.0 : light < -0.3 ? 0.10 : 0.03);
                }
        }
        return new ModImage(w, h * count, to, w, h);
    }

    // Darker or lighter: the dark ones a little toward blue, the light ones toward yellow, white kept a warm white.
    private static uint Tone(uint c, double by, double cool)
    {
        double r = c & 255, g = c >> 8 & 255, b = c >> 16 & 255;
        double grey = (r + g + b) / 3;
        (r, g, b) = (grey + (r - grey) * 0.92, grey + (g - grey) * 0.92, grey + (b - grey) * 0.92);
        (r, g, b) = by <= 1 ? (r * by, g * by, b * by) : (r + (255 - r) * (by - 1) * 2.4, g + (250 - g) * (by - 1) * 2.4, b + (225 - b) * (by - 1) * 1.6);
        (r, g, b) = (r * (1 - cool), g * (1 - cool * 0.7), b + (90 - b) * cool);
        uint Part(double v) => (uint)Math.Clamp((int)v & ~7, 0, 248);
        return 0xFF000000 | Part(b) << 16 | Part(g) << 8 | Part(r);
    }
}
