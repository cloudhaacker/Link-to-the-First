using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// Places under a roof: real rooms of the game (so that the sky, its weather and its animals stay outside), one screen each, with
/// a picture of the file's own over the whole room and its walls where the file has them.
/// </summary>
public static class Interiors
{
    public const int Top = 48;                       // under the status bar
    public const int Bank = 40;

    /// <summary>The caves share one room.</summary>
    public static RoomId Cave => Game.World.Rooms.NewId(Bank);

    public static bool IsOurs(RoomId? room) => room is { } r && (int)r >> 8 is >= Bank and <= Bank + 19;      // (the first quest's dungeons, then the second's)

    /// <summary>Link's place in his room, in pixels.</summary>
    public static int LinkX => Game.Link.X & 511;
    public static int LinkY => Game.Link.Y & 511;

    /// <summary>Makes a room of one screen. <paramref name="solid"/>: the file's 8-pixel tiles that stop Link (32 x 22).</summary>
    public static void Make(RoomId id, Func<int, int, bool> solid, bool dark = false)
    {
        var room = new RoomDefinition();
        room.CopyLookFrom(Game.World.Rooms[RoomId.KakarikoElderHouseWest].Definition);
        room.Layout = RoomLayout.FourQuarters;
        room.Bounds = new RoomArea(0, 40, 256, 184);         // (with the status bar over it: just the view, which so stays put)
        room.LightsOut = dark;
        Game.World.Rooms[id].Set(room);
        s_walls[id] = solid;
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                int ty = y - Top / 8;
                bool wall = x >= RomReader.TilesW || ty < 0 || ty >= RomReader.TilesH || solid(x, ty);
                Game.World.Tiles.SetInRoom(id, x, y, wall ? TileBehavior.Solid : TileBehavior.Floor);
                Game.World.Tiles.SetInRoom(id, x, y, wall ? TileBehavior.Solid : TileBehavior.Floor, upper: true);
            }
    }

    /// <summary>A part of a dungeon's floor (512 x 512), to be joined with others. <paramref name="solid"/>: by 8-pixel tiles.</summary>
    public static void MakePart(RoomId id, Func<int, int, bool> solid)
    {
        var room = new RoomDefinition();
        room.CopyLookFrom(Game.World.Rooms[RoomId.KakarikoElderHouseWest].Definition);
        room.Layout = RoomLayout.FourQuarters;
        Game.World.Rooms[id].Set(room);
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                var kind = solid(x, y) ? TileBehavior.Solid : TileBehavior.Floor;
                Game.World.Tiles.SetInRoom(id, x, y, kind);
                Game.World.Tiles.SetInRoom(id, x, y, kind, upper: true);
            }
    }

    private static readonly Dictionary<RoomId, ModImage> s_shown = new();

    /// <summary>The room's picture (256 x 176), dark above and beside it.</summary>
    public static void Show(RoomId id, uint[] picture)
    {
        var px = new uint[256 * 224];
        Array.Fill(px, 0xFF000000u);
        picture.CopyTo(px, Top * RomReader.ScreenW);
        if (!s_shown.ContainsKey(id)) Game.World.Tiles.SetPictureInRoom(id, 0, 0, s_dark);
        Game.World.Tiles.SetPictureInRoom(id, 0, 0, s_shown[id] = new ModImage(256, 224, px));
    }

    private static readonly ModImage s_dark = new(512, 512, Enumerable.Repeat(0xFF000000u, 512 * 512).ToArray());

    private static readonly Dictionary<RoomId, Func<int, int, bool>> s_walls = new();

    /// <summary>The walls of the room Link just came in, put again: the game forgets them where the same room is loaded anew.</summary>
    public static void Arrived(RoomId id) { if (s_walls.TryGetValue(id, out var solid)) SetWalls(id, solid); }

    /// <summary>What stops Link in the room, from now on; at once if he is in it.</summary>
    public static void SetWalls(RoomId id, Func<int, int, bool> solid)
    {
        s_walls[id] = solid;
        bool here = Game.World.IsIndoors && Game.World.Room == id;
        for (int y = 0; y < RomReader.TilesH; y++)
            for (int x = 0; x < RomReader.TilesW; x++)
            {
                var kind = solid(x, y) ? TileBehavior.Solid : TileBehavior.Floor;
                Game.World.Tiles.SetInRoom(id, x, y + Top / 8, kind);
                Game.World.Tiles.SetInRoom(id, x, y + Top / 8, kind, upper: true);
                if (!here) continue;
                Game.Memory.Set_dung_bg2_attr_table((y + Top / 8) * 64 + x, (byte)kind);
                Game.Memory.Set_dung_bg1_attr_table((y + Top / 8) * 64 + x, (byte)kind);
            }
    }
}
