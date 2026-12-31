using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// What a screen has besides its enemies, for as long as Link is on it: in the water one Zora, up in another place each time to spit a ball of
/// fire, and on some mountains rocks that come bouncing down. Which screens, and how strong: the player's file; how they move: this game's own.
/// </summary>
public static class Hazards
{
    private const int Hidden = 96, Rises = 63, Stays = 80, Beside = 40;        // (the first game's times, in frames)
    private const int Rocks = 3, Between = 70;
    private const byte Untouchable = 0x40;

    private static int s_on = -1, s_wait;
    private static Sprite s_zora;
    private static bool s_beaten;
    private static readonly List<(int X, int Y)> s_water = new();
    private static readonly List<Sprite> s_rocks = new();

    public static void Forget() => (s_on, s_zora) = (-1, null);

    /// <summary>The Zora's own ball of fire is the same sprite to the game, with a mark.</summary>
    public static bool IsFire(Sprite s) => s.GameType == SpriteId.FireballZora && Game.Memory.Get_sprite_E(s.Slot) != 0;

    private static bool Is(Sprite s, SpriteId id) => s is { Exists: true, ModType: null } && s.GameType == id;

    /// <summary>A frame with Link on the land.</summary>
    /// <param name="screen">The one he is on.</param>
    /// <param name="settled">The view is there too.</param>
    public static void Update(RomReader rom, int screen, int top, bool settled)
    {
        int left = screen % 16 * RomReader.ScreenW, above = top * 16 + screen / 16 * RomReader.ScreenH;
        if (screen != s_on)
        {
            if (Is(s_zora, SpriteId.FireballZora) && !IsFire(s_zora)) s_zora.Remove();
            (s_on, s_wait, s_zora, s_beaten) = (screen, Between, null, false);
            s_water.Clear();
            if (rom.HasZora(screen))
                for (int y = 1; y < 10; y++)
                    for (int x = 0; x < 16; x++)
                        if (Look.IsWet(rom.SquareAt(screen, x, y))) s_water.Add((left + x * 16, above + y * 16));
        }
        if (!settled) return;
        if (s_water.Count > 0 && !s_beaten) Zora();
        if (rom.HasRocks(screen)) Fall(left, above);
    }

    private static void Zora()
    {
        if (s_zora == null)
        {
            if (Place() is not { } at || Game.Sprites[SpriteId.FireballZora].Spawn(at.X, at.Y) is not { } made) return;
            Game.Memory.Set_sprite_N_word(made.Slot, 0xFFFF);                  // (not one of the area's own list)
            s_zora = made;
            return;
        }
        if (!Is(s_zora, SpriteId.FireballZora) || IsFire(s_zora)) { (s_zora, s_beaten) = (null, true); return; }
        if (!s_zora.IsActive) return;
        int k = s_zora.Slot, left = Game.Memory.Get_sprite_delay_main(k);
        switch (s_zora.AiState)
        {
            case 0:
                if (left > Hidden) Game.Memory.Set_sprite_delay_main(k, Hidden);
                // the game looks for its own deep water, which there is none of here: he is told where
                if (left > 1 || Place() is not { } at) { if (left <= 1) Game.Memory.Set_sprite_delay_main(k, 8); return; }
                (s_zora.X, s_zora.Y) = (at.X, at.Y - 4);
                s_zora.AiState = 1;
                Game.Memory.Set_sprite_delay_main(k, Rises);
                Game.Memory.Set_sprite_flags3(k, (byte)(Game.Memory.Get_sprite_flags3(k) | Untouchable));
                break;
            case 2 when left > Stays:
                Game.Memory.Set_sprite_delay_main(k, Stays);
                break;
        }
    }

    private static (int X, int Y)? Place()
    {
        for (int i = 0; i < 12; i++)
        {
            var (x, y) = s_water[Random.Shared.Next(s_water.Count)];
            if (Math.Abs(Game.Link.X - x) >= Beside || Math.Abs(Game.Link.Y + 8 - y) >= Beside) return (x, y);
        }
        return null;
    }

    private static void Fall(int left, int above)
    {
        s_rocks.RemoveAll(s => !Is(s, SpriteId.Boulder));
        foreach (var s in s_rocks.ToArray())
        {
            s.Invincible = true;
            if (s.Y - s.Z > above + RomReader.ScreenH + 8 || s.X < left - 24 || s.X > left + RomReader.ScreenW + 8) s.Remove();
        }
        if (--s_wait > 0 || s_rocks.Count >= Rocks) return;
        s_wait = Between / 2 + Random.Shared.Next(Between);
        if (Game.Sprites[SpriteId.Boulder].Spawn(left + Random.Shared.Next(16, RomReader.ScreenW - 32), above) is not { } made) return;
        Game.Memory.Set_sprite_N_word(made.Slot, 0xFFFF);
        s_rocks.Add(made);
    }
}
