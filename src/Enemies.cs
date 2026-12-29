using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// The overworld's enemies: which, how many, where and how tough come from the player's file; how they look and move is
/// this game's own, the nearest it has.
/// </summary>
public static class Enemies
{
    public static SpriteId? For(int enemy) => enemy switch
    {
        0x01 or 0x02 => SpriteId.Lynel,
        0x03 or 0x04 => SpriteId.Moblin,
        >= 0x07 and <= 0x0A => SpriteId.Octorok,
        0x0D or 0x0E => SpriteId.Tektite,
        0x0F or 0x10 => SpriteId.Leever,
        0x1A => SpriteId.Ropa,   // a plant that hops, for the flower that spins and flies
        0x21 => SpriteId.Poe,
        0x2F => SpriteId.Fairy,
        _ => null,                      // the falling rocks: not yet
    };

    /// <summary>All of them put on the land, where the quest played has them.</summary>
    public static string Place(ModContext ctx, RomReader rom, ModWorld world, WorldCell land, int top)
    {
        foreach (var (px, py) in s_places.Keys) world.RemoveSprite(land, px / 16, py / 16);
        s_places.Clear();
        s_beaten.Clear();
        s_out.Clear();
        s_visited.Clear();
        int placed = 0, left = 0;
        for (int s = 0; s < 128; s++)
        {
            var places = rom.PlacesOn(s, rom.Screen(s)).ToList();
            int n = 0;
            foreach (int enemy in rom.EnemiesOf(s))
            {
                if (For(enemy) is not { } id || n >= places.Count) { left++; continue; }
                var (x, y) = places[n++];
                world.AddSprite(land, s % 16 * 16 + x, top + s / 16 * 11 + y, id);
                s_places[((s % 16 * 16 + x) * 16, (top + s / 16 * 11 + y) * 16)] = (id, s, enemy);
                placed++;
            }
        }
        if (!s_fitted)
        {
            s_fitted = true;
            Game.Sprites[SpriteId.Leever].Look = new HiddenLook();
            Game.Graphics.FitSprites(Game.Data.AssetsFile);          // each with its own graphics, wherever it is
        }
        return $"{placed} enemies placed, {left} left out";
    }

    private static bool s_fitted;

    // ---- Who comes and goes. The land is one area of the game: what it keeps for its own small ones is done here.

    private static readonly Dictionary<(int X, int Y), (SpriteId Id, int Screen, int Enemy)> s_places = new();
    private static readonly Dictionary<int, (int X, int Y)> s_out = new();     // slot -> the place he came from
    private static readonly List<(SpriteId Id, int X, int Y, int Screen)> s_beaten = new();
    private static readonly List<int> s_visited = new();                       // the last screens Link was on
    private const int Remembered = 6;

    private static readonly Dictionary<int, Sprite> s_new = new();             // not set up by the game yet

    /// <summary>Each frame on the land: who has just come is given his strength.</summary>
    public static void Settle()
    {
        foreach (var (slot, s) in s_new.ToArray())
        {
            if (s.Exists && !s.IsActive && s.State == SpriteState.Initializing) continue;
            s_new.Remove(slot);
            if (s.Exists && s.IsActive) Strength.Set(s, Strength.KindOf(s));
        }
    }

    public static void Follow(ModWorld world)
    {
        Game.Events.Sprites.Spawned.Subscribe(e =>
        {
            if (Game.World.ModWorld != world || Game.World.IsIndoors) return;
            if (e.Sprite.ModType == null) s_new[e.Sprite.Slot] = e.Sprite;
            if (s_places.TryGetValue((e.Sprite.X, e.Sprite.Y), out var p) && p.Id == e.Sprite.GameType) { s_out[e.Sprite.Slot] = (e.Sprite.X, e.Sprite.Y); Classic.Kinds[e.Sprite.Slot] = p.Enemy; }
            else { s_out.Remove(e.Sprite.Slot); Classic.Kinds.Remove(e.Sprite.Slot); }
        });
        Game.Events.Sprites.Died.Subscribe(e =>
        {
            if (Game.World.ModWorld != world || !s_out.Remove(e.Sprite.Slot, out var at)) return;
            var p = s_places[at];
            s_beaten.Add((p.Id, at.X, at.Y, p.Screen));
        });
        Game.Events.World.AreaEntered.Subscribe(_ => { s_beaten.Clear(); s_out.Clear(); s_new.Clear(); s_visited.Clear(); });    // the area loaded again: all of them are there
    }

    /// <summary>
    /// Burrowers and fairies stay in their slot for ever, however far Link goes: after a walk they had all the slots, and
    /// nobody else could come. Far out of the view, everyone leaves, and comes back as his place nears it.
    /// </summary>
    public static void SendAway()
    {
        const int Away = 128;
        var (vx, vy, vw, vh) = Game.World.View;
        foreach (var sprite in Game.Actors.Sprites.ToList())
            if (sprite.X < vx - Away || sprite.X > vx + vw + Away || sprite.Y < vy - Away || sprite.Y > vy + vh + Away)
                sprite.Unload();
    }

    /// <summary>Those beaten on a screen are back once Link has been on six others since.</summary>
    public static void Return(int screen)
    {
        if (s_visited.Count == 0 || s_visited[^1] != screen)
        {
            s_visited.Remove(screen);
            s_visited.Add(screen);
            if (s_visited.Count > Remembered) s_visited.RemoveAt(0);
        }
        int i = s_beaten.FindIndex(b => !s_visited.Contains(b.Screen) && Math.Max(Math.Abs(b.Screen % 16 - screen % 16), Math.Abs(b.Screen / 16 - screen / 16)) > 1);
        if (i < 0) return;
        var (id, x, y, _) = s_beaten[i];
        // put at his place and sent away at once: the game brings him in when Link comes near, as the others
        var sprite = Game.Sprites[id].Spawn(x, y);
        if (sprite == null) return;
        sprite.Unload();
        s_beaten.RemoveAt(i);
    }
}
