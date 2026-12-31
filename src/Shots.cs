using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// What flies on the land. In the first game Link's arrows, boomerang, sword beam and rod, and the enemies' arrows, swords and fireballs, go over
/// everything he cannot walk on: water, rocks, trees. Only an Octorok's rock breaks on it.
/// </summary>
public static class Shots
{
    /// <summary>Ground that stops Link and whoever walks, and nothing that flies: one of the game's own kinds, which its shots do not mind.</summary>
    public static readonly TileBehavior Low = (TileBehavior)0x02;

    private const byte Flies = 8;           // (in the game's own marks of a sprite: it minds the ground as a shot does, not as a walker)

    /// <summary>Each frame on the land.</summary>
    public static void Update()
    {
        foreach (var s in Game.Actors.Sprites)
            if (s.ModType == null && s.GameType == SpriteId.OctorokRock && (Game.Memory.Get_sprite_defl_bits(s.Slot) & Flies) != 0)
                Game.Memory.Set_sprite_defl_bits(s.Slot, (byte)(Game.Memory.Get_sprite_defl_bits(s.Slot) & ~Flies));
    }
}
