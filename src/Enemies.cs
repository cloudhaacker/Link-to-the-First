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
        _ => null,                      // (the falling rocks: Hazards)
    };

    /// <summary>Which of them are about: every screen's that comes into view, about half of those, or as in the first game.</summary>
    public enum Way { InView, Fewer, OneScreen }

    private sealed record Place(int Screen, int Index, int Enemy, SpriteId Id, int X, int Y);        // (in the world's pixels)
    private static readonly Place[][] s_places = new Place[128][];
    private static RomReader s_rom;
    private static int s_top;

    /// <summary>All of them written down, where the quest played has them. They come in as Link goes (<see cref="Update"/>).</summary>
    public static string Set(RomReader rom, int top)
    {
        (s_rom, s_top) = (rom, top);
        SendAllAway();
        s_beaten.Clear();
        s_visited.Clear();
        int placed = 0, left = 0;
        for (int s = 0; s < 128; s++)
        {
            var places = rom.PlacesOn(s, rom.Screen(s)).ToList();
            var here = new List<Place>();
            foreach (int enemy in rom.EnemiesOf(s))
            {
                if (For(enemy) is not { } id || here.Count >= places.Count) { left++; continue; }
                var (x, y) = places[here.Count];
                here.Add(new Place(s, here.Count, enemy, id, (s % 16 * 16 + x) * 16, (top + s / 16 * 11 + y) * 16));
            }
            s_places[s] = here.ToArray();
            placed += here.Count;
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

    // ---- Who comes and goes. The land is one area of the game, which would have all its enemies walk about at once: they are brought in
    // and sent away here.

    private static readonly Dictionary<int, (Sprite Sprite, Place From)> s_out = new();       // by slot
    private static readonly HashSet<(int Screen, int Index)> s_beaten = new();
    private static readonly List<int> s_visited = new();                       // the last screens Link was on
    private const int Remembered = 6, Most = 12;                               // (the game has 16 slots: some are left for what they throw and drop)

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
            if (s_out.TryGetValue(e.Sprite.Slot, out var o) && o.From.Id == e.Sprite.GameType) return;
            s_out.Remove(e.Sprite.Slot);
            Classic.Kinds.Remove(e.Sprite.Slot);
        });
        Game.Events.Sprites.Died.Subscribe(e =>
        {
            if (Game.World.ModWorld == world && s_out.Remove(e.Sprite.Slot, out var o)) s_beaten.Add((o.From.Screen, o.From.Index));
        });
        Game.Events.World.AreaEntered.Subscribe(_ => { s_beaten.Clear(); s_visited.Clear(); s_out.Clear(); s_new.Clear(); Begin(); });    // the area loaded again: all of them are there
        // (a saved state has those of its own moment: they make way for these)
        Game.Events.Game.StateLoaded.Subscribe(_ =>
        {
            if (Game.World.ModWorld != world || Game.World.IsIndoors) return;
            foreach (var s in Game.Actors.Sprites.ToList()) if (s.ModType == null && s_kinds.Contains(s.GameType)) s.Remove();
            s_out.Clear();
            Begin();
        });
    }
    private static readonly HashSet<SpriteId> s_kinds = Enumerable.Range(1, 0x2F).Select(For).OfType<SpriteId>().ToHashSet();

    private static void SendAllAway()
    {
        foreach (var (slot, o) in s_out.ToArray()) if (o.Sprite.Exists) o.Sprite.Remove();
        s_out.Clear();
        Begin();
    }
    private static void Begin()
    {
        s_fresh = true;
        Hazards.Forget();
        s_on = -1;
        s_coming.Clear();
        s_going.Clear();
        s_bored.Clear();
    }

    // Put there; the game's own list of the area's sprites is told to forget him, or it would bring him in a second time.
    private static bool Bring(Place p, int x, int y)
    {
        var s = Game.Sprites[p.Id].Spawn(x, y);
        if (s == null) return false;
        Game.Memory.Set_sprite_N_word(s.Slot, 0xFFFF);
        s_out[s.Slot] = (s, p);
        s_bored.Remove(s.Slot);                                 // (that was whoever had this slot before)
        Classic.Kinds[s.Slot] = p.Enemy;
        s_new[s.Slot] = s;
        return true;
    }

    /// <summary>None leaves his own screen; else whoever is after Link comes along a little way.</summary>
    public static bool Walls;
    private static Way s_way;
    private static bool s_fresh = true;

    /// <summary>A frame of play on the land.</summary>
    /// <param name="screen">The one Link is on.</param>
    /// <param name="settled">The view is there too.</param>
    public static void Update(Way way, int screen, bool settled)
    {
        if (way != s_way) { s_way = way; SendAllAway(); }
        foreach (var (slot, o) in s_out.ToArray()) if (!o.Sprite.Exists) s_out.Remove(slot);
        Remember(screen);
        if (way == Way.OneScreen) OneScreen(screen, settled); else InView(way == Way.Fewer, screen);
        foreach (var (_, o) in s_out) if (o.From.Id == SpriteId.Ropa && o.Sprite.IsActive && !s_bored.ContainsKey(o.Sprite.Slot)) Roam(o.Sprite);
        s_fresh = false;
    }

    /// <summary>Those beaten on a screen are back once Link has been on six others since, as in the first game.</summary>
    private static void Remember(int screen)
    {
        if (s_visited.Count > 0 && s_visited[^1] == screen) return;
        s_visited.Remove(screen);
        s_visited.Add(screen);
        if (s_visited.Count > Remembered) s_visited.RemoveAt(0);
        s_beaten.RemoveWhere(b => !s_visited.Contains(b.Screen) && Math.Max(Math.Abs(b.Screen % 16 - screen % 16), Math.Abs(b.Screen / 16 - screen / 16)) > 1);
    }

    private static bool IsAbout(Place p) => s_beaten.Contains((p.Screen, p.Index)) || s_out.Values.Any(o => o.From == p) || s_coming.Any(c => c.Place == p);

    // ---- Every screen's: each comes in just before his place is in view, and leaves once he is far out of it.

    private static void InView(bool fewer, int screen)
    {
        const int Away = 128, Near = 48;
        var (vx, vy, vw, vh) = Game.World.View;
        int Out(int x, int y) => Math.Max(Math.Max(vx - 16 - x, x - vx - vw), Math.Max(vy - 16 - y, y - vy - vh));
        bool Within(int x, int y, int by) => x > vx - 16 - by && x < vx + vw + by && y > vy - 16 - by && y < vy + vh + by;
        foreach (var s in Game.Actors.Sprites.ToList()) if (!Within(s.X, s.Y, Away)) s.Remove();
        Come();
        Follow(screen);
        int free = Most - Game.Actors.Sprites.Count() - s_coming.Count;
        for (int row = Math.Max(0, (vy - Near) / 16 - s_top) / 11; row < RomReader.Down && (s_top + row * 11) * 16 < vy + vh + Near; row++)
            for (int col = Math.Max(0, vx - Near) / RomReader.ScreenW; col < RomReader.Across && col * RomReader.ScreenW < vx + vw + Near; col++)
            {
                var all = s_places[row * 16 + col];
                int count = fewer ? (all.Length + 1) / 2 : all.Length;
                for (int i = 0; i < count; i++)
                {
                    var p = all[i];
                    // (not before Link's eyes, but where he has just come to; and never beside him)
                    if (!Within(p.X, p.Y, Near) || Within(p.X, p.Y, Edge) && (!s_fresh || IsBeside(p.X, p.Y, 56)) || IsAbout(p)) continue;
                    if (free <= 0)
                    {
                        // full: whoever is further out of view than this one makes room
                        var last = s_out.Values.Where(o => o.Sprite.Exists && !Within(o.Sprite.X, o.Sprite.Y, Edge)).OrderByDescending(o => Out(o.Sprite.X, o.Sprite.Y)).FirstOrDefault().Sprite;
                        if (last == null || Out(last.X, last.Y) <= Out(p.X, p.Y)) continue;
                        s_out.Remove(last.Slot);
                        last.Remove();
                        free++;
                    }
                    // (Link has only just come: whoever is before his eyes gives him a moment)
                    if (Within(p.X, p.Y, Edge) && p.Id != SpriteId.Fairy) { s_coming.Add(new Coming { Place = p, X = p.X, Y = p.Y, Smokes = true, Wait = Smoke.Lasts + Moment }); free--; }
                    else if (Bring(p, p.X, p.Y)) free--;
                }
            }
    }

    private static bool IsBeside(int x, int y, int by) => Math.Abs(Game.Link.X - x) < by && Math.Abs(Game.Link.Y + 8 - y) < by;

    // ---- As in the first game: only those of the screen Link is on. They come out of smoke once he is there, on the squares the file has for
    // the side he comes from and not beside him, or walk in from the edges; none leaves the screen.

    private sealed class Coming { public Place Place; public int X, Y, Wait; public bool Smokes; }
    private static readonly List<Coming> s_coming = new();
    private static readonly List<(int X, int Y, int Age)> s_going = new();
    private static int s_on = -1, s_turn;
    private static bool s_came;
    private const int FromEdge = 40;

    private static void OneScreen(int screen, bool settled)
    {
        int left = screen % 16 * RomReader.ScreenW, top = s_top * 16 + screen / 16 * RomReader.ScreenH;
        if (screen != s_on)
        {
            (s_on, s_came) = (screen, false);
            s_coming.Clear();
            foreach (var (_, o) in s_out.ToArray())
            {
                if (!o.Sprite.Exists) continue;
                if (settled) s_going.Add((o.Sprite.X, o.Sprite.Y, 0));          // (seen to go, where the view goes on past the screen)
                o.Sprite.Remove();
            }
            s_out.Clear();
        }
        for (int i = s_going.Count - 1; i >= 0; i--)
        {
            var (x, y, age) = s_going[i];
            Smoke.Draw(x, y, age);
            if (age + 2 < Smoke.Lasts) s_going[i] = (x, y, age + 2); else s_going.RemoveAt(i);
        }
        if (settled && !s_came)
        {
            s_came = true;
            Call(screen, left, top);
        }
        Come();
        // nobody leaves the screen; what was thrown or dropped past its edge is gone
        int right = left + RomReader.ScreenW - 16, bottom = top + RomReader.ScreenH - 16;
        foreach (var s in Game.Actors.Sprites.ToList())
        {
            if (s.X >= left && s.X <= right && s.Y >= top - 4 && s.Y <= bottom) continue;
            if (!s_out.ContainsKey(s.Slot))
            {
                if (s.X < left - 8 || s.X > right + 8 || s.Y < top - 12 || s.Y > bottom + 8) s.Remove();
                continue;
            }
            Hold(s, screen);
        }
    }

    // ---- In between. With walls none leaves his screen, but he goes on after Link as long as that one is a few steps from it: whoever stands at the
    // border has soon enough of it, and once Link is further away all of them have, and spread over their screen again.
    // Without, as in this game: whoever is after Link comes along, off his own screen too. There is no line that stops him: the further he is
    // from home, the sooner he has enough of it, and sooner still if others are out already. Then he goes back to some place of his own, in the way
    // he moves, and leaves Link alone for a while, so that nobody waits at the border. Link on their screen has all of them after him again.

    private const int Moment = 20, Followers = 2, Enough = 240, Inside = 32, Edge = 16;
    private const int Sees = 96;                                               // six steps
    private const double Waits = 0.006;                                       // whoever stands at the border with Link beyond it: three seconds or so
    private static readonly Dictionary<int, Home> s_bored = new();             // by slot

    private sealed class Home { public int For, X, Y, WasX, WasY, State; }     // for how long yet, where to, and where he was

    /// <summary>How likely he is to have enough of it in this frame, so far off his screen: half of them have before four squares, few come beyond seven.</summary>
    public static double Tires(int off, bool many) => off <= 0 ? 0 : 1.3e-5 * off * off * (many ? 10 : 1) + (many ? 0.02 : 0.001);

    private static void Follow(int screen)
    {
        int after = 0, lx = Game.Link.X + 8, ly = Game.Link.Y + 12;
        foreach (var (slot, o) in s_out.OrderBy(o => s_bored.ContainsKey(o.Key)))
        {
            var s = o.Sprite;
            if (!s.IsActive) continue;
            int left = o.From.Screen % 16 * RomReader.ScreenW, top = s_top * 16 + o.From.Screen / 16 * RomReader.ScreenH - 4;
            int Off(int by, out int dx, out int dy)
            {
                dx = s.X < left + by ? s.X - left - by : Math.Max(0, s.X - (left + RomReader.ScreenW - 16 - by));
                dy = s.Y < top + by ? s.Y - top - by : Math.Max(0, s.Y - (top + RomReader.ScreenH - 12 - by));
                return Math.Max(Math.Abs(dx), Math.Abs(dy));
            }
            if (Walls) Hold(s, o.From.Screen);
            int off = Off(0, out _, out _), beyond = Math.Max(Math.Max(left - lx, lx - left - RomReader.ScreenW), Math.Max(top + 4 - ly, ly - top - 4 - RomReader.ScreenH));
            bool lost = Walls && beyond > Sees;
            if (!s_bored.TryGetValue(slot, out var home))
            {
                double tires = off > 0 ? Tires(off, ++after > Followers) : lost ? 0.05
                    : screen != o.From.Screen && Off(Edge, out _, out _) > 0 ? Walls && ++after > Followers ? 0.05 : Waits : 0;
                if (tires == 0 || Random.Shared.NextDouble() >= tires) continue;
                s_bored[slot] = home = new Home { For = Enough + Random.Shared.Next(Enough), WasX = s.X, WasY = s.Y, State = s.AiState };
                Choose(home, left, top);
            }
            else if (off == 0 && (home.For <= 0 && !lost || screen == o.From.Screen)) { s_bored.Remove(slot); continue; }
            home.For--;
            if (Math.Abs(s.X - home.WasX) > 8 || Math.Abs(s.Y - home.WasY) > 8) (home.WasX, home.WasY) = (s.X, s.Y);       // (struck back, or moved by something else)
            if (Math.Abs(home.X - s.X) < 12 && Math.Abs(home.Y - s.Y) < 12) Choose(home, left, top);
            Off(Inside, out int dx, out int dy);
            Return(s, o.From.Id, home, dx, dy, left, top);
            (home.WasX, home.WasY, home.State) = (s.X, s.Y, s.AiState);
        }
        foreach (int slot in s_bored.Keys.ToArray()) if (!s_out.ContainsKey(slot)) s_bored.Remove(slot);
    }

    private static bool IsFree(int x, int y) => Game.World.Tiles.BehaviorAt(x, y) == TileBehavior.Floor;

    // Some place on his own screen, away from its edges.
    private static void Choose(Home home, int left, int top)
    {
        for (int i = 0; i < 20; i++)
        {
            (home.X, home.Y) = (left + Random.Shared.Next(Inside + 8, RomReader.ScreenW - Inside - 24), top + Random.Shared.Next(Inside + 8, RomReader.ScreenH - Inside - 20));
            if (IsFree(home.X + 8, home.Y + 8)) return;
        }
    }

    // On the way home, each as he moves. (dx, dy: how far he is out of the middle of his screen)
    private static void Return(Sprite s, SpriteId kind, Home home, int dx, int dy, int left, int top)
    {
        int hx = home.X - s.X, hy = home.Y - s.Y;
        double far = Math.Max(1, Math.Sqrt(hx * hx + hy * hy));
        switch (kind)
        {
            case SpriteId.Tektite or SpriteId.Ropa:                 // a hop, once begun, is hopped to its end: the next one leads home
                if (home.State != 0 || s.AiState == 0) return;
                if (Random.Shared.Next(3) == 0) Choose(home, left, top);      // (something may be in the way)
                int fast = Math.Max(Math.Abs(s.VelocityX), Math.Abs(s.VelocityY));
                if (kind == SpriteId.Tektite) (s.VelocityX, s.VelocityY) = (hx < 0 ? -fast : fast, hy < 0 ? -fast : fast);
                else (s.VelocityX, s.VelocityY) = ((int)(hx / far * fast), (int)(hy / far * fast));
                return;
            case SpriteId.Leever when s.AiState == 0:               // under the sand, where the game takes him to Link each frame
                int x = home.WasX + (int)Math.Round(hx / far), y = home.WasY + (int)Math.Round(hy / far);
                if (IsFree(x + 2, y + 4) && IsFree(x + 13, y + 4) && IsFree(x + 2, y + 14) && IsFree(x + 13, y + 14)) (s.X, s.Y) = (x, y);
                else { (s.X, s.Y) = (home.WasX, home.WasY); Choose(home, left, top); }
                return;
            case SpriteId.Leever when s.AiState == 2:
                double speed = Math.Max(8, Math.Sqrt(s.VelocityX * s.VelocityX + s.VelocityY * s.VelocityY));
                (s.VelocityX, s.VelocityY) = ((int)(hx / far * speed), (int)(hy / far * speed));
                return;
            case SpriteId.Leever: return;
            case SpriteId.Lynel:                                    // he goes to a place he has chosen: this one
                if (s.AiState != 1) return;
                if (home.State != 1) Choose(home, left, top);
                Game.Memory.Set_sprite_A(s.Slot, (byte)home.X);
                Game.Memory.Set_sprite_B(s.Slot, (byte)(home.X >> 8));
                Game.Memory.Set_sprite_C(s.Slot, (byte)home.Y);
                Game.Memory.Set_sprite_E(s.Slot, (byte)(home.Y >> 8));
                return;
        }
        // whoever walks as it comes to him turns round
        bool round = false;
        if (dx != 0 && Math.Sign(s.VelocityX) == Math.Sign(dx)) { s.VelocityX = -s.VelocityX; round = Math.Abs(s.VelocityX) >= Math.Abs(s.VelocityY); }
        if (dy != 0 && Math.Sign(s.VelocityY) == Math.Sign(dy)) { s.VelocityY = -s.VelocityY; round |= Math.Abs(s.VelocityY) >= Math.Abs(s.VelocityX); }
        if (round && kind is SpriteId.Octorok or SpriteId.Moblin) s.Facing = Math.Abs(s.VelocityX) >= Math.Abs(s.VelocityY) ? s.VelocityX < 0 ? Facing.Left : Facing.Right : s.VelocityY < 0 ? Facing.Up : Facing.Down;     // (he looks where he goes)
    }

    // As in the first game none leaves his screen: else those that hop after Link would gather round him from all sides.
    private static void Hold(Sprite s, int screen)
    {
        if (!s.IsActive) return;
        int left = screen % 16 * RomReader.ScreenW, top = s_top * 16 + screen / 16 * RomReader.ScreenH - 4, right = left + RomReader.ScreenW - 16, bottom = top + RomReader.ScreenH - 12;
        if (s.X < left || s.X > right) { s.X = Math.Clamp(s.X, left, right); s.VelocityX = -s.VelocityX; }
        if (s.Y < top || s.Y > bottom) { s.Y = Math.Clamp(s.Y, top, bottom); s.VelocityY = -s.VelocityY; }
    }

    // This game's hopping plant always hops at Link; the first game's flower flies about as it likes. Two hops in three go anywhere.
    private static readonly HashSet<int> s_up = new();
    private static void Roam(Sprite s)
    {
        if (s.AiState == 0) { s_up.Remove(s.Slot); return; }
        if (!s_up.Add(s.Slot) || Random.Shared.Next(3) == 0) return;
        double fast = Math.Sqrt(s.VelocityX * s.VelocityX + s.VelocityY * s.VelocityY), way = Random.Shared.Next(8) * Math.PI / 4;
        (s.VelocityX, s.VelocityY) = ((int)(Math.Cos(way) * fast), (int)(Math.Sin(way) * fast));
    }

    // Those called: each out of his smoke, once his time has come.
    private static void Come()
    {
        foreach (var c in s_coming.ToArray())
        {
            if (--c.Wait > 0)
            {
                if (c.Smokes && c.Wait <= Smoke.Lasts) Smoke.Draw(c.X, c.Y, Smoke.Lasts - c.Wait);
                continue;
            }
            s_coming.Remove(c);
            Bring(c.Place, c.X, c.Y);
        }
    }

    private static void Call(int screen, int left, int top)
    {
        var all = s_places[screen].Where(p => !IsAbout(p)).ToList();
        if (all.Count == 0) return;
        var map = s_rom.Screen(screen);
        bool edges = s_rom.ComeFromEdges(screen);
        var squares = (edges ? s_rom.EdgesOf(map).OrderBy(_ => Random.Shared.Next()) : s_rom.PlacesFrom(Game.Link.Facing, map, s_turn++)).ToList();
        squares.RemoveAll(q => IsBeside(left + q.X * 16, top + q.Y * 16, edges ? 56 : 0x22));
        int n = 0;
        foreach (var p in all)
        {
            var (x, y) = (p.X, p.Y);
            if (p.Id == SpriteId.Fairy) { s_coming.Add(new Coming { Place = p, X = x, Y = y, Wait = 1 }); continue; }      // (she is there already)
            if (squares.Count > 0) (x, y) = (left + squares[n % squares.Count].X * 16, top + squares[n % squares.Count].Y * 16);
            s_coming.Add(new Coming { Place = p, X = x, Y = y, Smokes = !edges, Wait = edges ? FromEdge * (n + 1) : Smoke.Lasts });
            n++;
        }
    }
}
