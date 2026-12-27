using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// The light under a roof: the engine's own night, as other mods draw it over the land, so Link's lamp and the fires light the caves
/// and the dungeons too. Only light: the weather stays outside.
/// </summary>
public static class Lamp
{
    /// <summary>How it is drawn: everywhere under a roof (dim, or as dark as the night outside), in the dark rooms only, or not at all (the pictures darkened, as in the first game).</summary>
    public enum Way { Everywhere, Night, DarkRooms, Flat }

    private const float Dim = 0.62f, Dark = 3.0f, Pace = 0.12f;
    private static float _now, _radius, _given = -1;         // what was given to the engine last: another's is not taken for ours

    /// <summary>The way chosen draws light itself: dark rooms need no darkened pictures.</summary>
    public static Way Chosen;

    /// <summary>A frame under a roof. <paramref name="dark"/>: a room without light; <paramref name="atOnce"/>: he just came in.</summary>
    public static void Inside(bool dark, bool atOnce)
    {
        var grade = Game.Graphics.Grade;
        grade.Fog = 0;
        float aim = Chosen == Way.Flat ? 0 : dark ? Dark : Chosen == Way.Everywhere ? Dim : Chosen == Way.Night ? Math.Clamp(Game.Time.Lights.Darkness / 100, 1, 5) : 0;
        bool deep = aim > 1;
        _now = atOnce ? aim : _now + (aim - _now) * Pace;
        if (Math.Abs(aim - _now) < 0.01f) _now = aim;
        if (_now <= 0) { Outside(); return; }
        // his candle throws the lamp's light ahead of him, as wide as at night; without it, only what is close is seen
        bool candle = Game.Items[ItemId.Lamp].Level > 0;
        if (grade.Darkness != _given) _radius = grade.LightRadius;                                  // (another mod's own light, kept if wider)
        grade.Darkness = _given = Math.Max(grade.Darkness == _given ? 0 : grade.Darkness, _now);
        grade.LightRadius = candle ? Math.Max(_radius, Game.Time.Lights.LampRadius) : _radius;
        grade.LightWarmth = Game.Time.Lights.Warmth;
        Game.World.Lights.Glow(Game.Link.X + 8, Game.Link.Y + 12, deep ? candle ? 48 : 40 : 72, LightColor.Lantern, 0.25f, deep ? 0.75f : 0.9f);
    }

    /// <summary>Back under the sky: the light is another's again.</summary>
    public static void Outside()
    {
        if (_given < 0) return;
        var grade = Game.Graphics.Grade;
        if (grade.Darkness == _given) (grade.Darkness, grade.LightRadius) = (0, _radius);
        (_now, _given, _radius) = (0, -1, 0);
    }
}
