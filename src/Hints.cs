using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>What opens a hidden way.</summary>
public enum Hidden { Bomb, Burn, Rock, Grave, Statue, Recorder }

/// <summary>
/// Hints for who wants them, all off at first: a chime when something is hidden close by, and signs on the maps where it is. Either
/// for everything, or for what Link has the means to open.
/// </summary>
public sealed class Hints
{
    // in frames: on a screen before it is told; of the sparkle; from one to the next, where it goes on; before a place is told of again
    private const int Wait = 20, Shine = 64, Again = 180, Quiet = 300;

    private readonly ModContext _ctx;
    private readonly Func<bool> _hasRecorder;
    private readonly Dictionary<int, int> _told = new();     // the places told of, and when
    private int _at = -1, _since, _shine, _now;
    private bool _hides;

    public Hints(ModContext ctx, Func<bool> hasRecorder) => (_ctx, _hasRecorder) = (ctx, hasRecorder);

    /// <summary>0: silent; 1: told as he arrives; 2: and sparkling for as long as he stays.</summary>
    public int Near { get => Math.Clamp(_ctx.Settings.Get("HintChime", _ctx.Settings.Get("HintNear", false) ? 1 : 0), 0, 2); private set => _ctx.Settings.Set("HintChime", value); }
    public bool OnMap { get => _ctx.Settings.Get("HintMap", false); private set => _ctx.Settings.Set("HintMap", value); }
    public bool OnlyNow { get => _ctx.Settings.Get("HintNow", false); private set => _ctx.Settings.Set("HintNow", value); }

    public ModMenu Menu() => new ModMenu("Hints", "Help with the hidden ways")
        .Choice("When a secret is near", new[] { "Nothing", "A chime and a sparkle", "And sparkles until it is open" }, () => Near, v => Near = v,
            "A chime, and a sparkle around Link, each time he comes to a screen or a dungeon room that hides something you have not opened. It does not say where. The last choice goes on sparkling, without a sound, for as long as he is there.")
        .Toggle("Secrets on the map", () => OnMap, v => OnMap = v,
            "A sign on the spot itself: a bomb, a flame, arrows for what is pushed, a note for the recorder, a ! for a statue. Only where you have been, and gone once it is open. The plain grey map shows none.")
        .Toggle("Only what you can open now", () => OnlyNow, v => OnlyNow = v,
            "For both hints above. On: nothing for the candle, bombs, the bracelet or the recorder until you have found them. Off: everything, so you know where to come back to.")
        .Text("The hints were @EliParker28's idea, on YouTube.");

    /// <summary>To be told of, by what is chosen.</summary>
    public bool Tells(Hidden what) => !OnlyNow || what switch
    {
        Hidden.Bomb => _ctx.FileData.Get("HadBombs", false) || Game.Link.Bombs > 0,           // (he knows where to get more)
        Hidden.Burn => Game.Items[ItemId.Lamp].Level > 0,
        Hidden.Rock => Game.Items[Equipment.Gloves].Level > 0,
        Hidden.Recorder => _hasRecorder(),
        _ => true
    };

    public static string Called(Hidden what) => what switch
    {
        Hidden.Bomb => "A wall to bomb", Hidden.Burn => "A bush to burn", Hidden.Rock => "A rock to push", Hidden.Grave => "A grave to push",
        Hidden.Statue => "A statue to touch", _ => "A place for the recorder"
    };

    /// <summary>Another game file, or in and out of a dungeon: everything may be told again.</summary>
    public void Forget() { _told.Clear(); (_at, _shine) = (-1, 0); }

    /// <summary>A frame with Link at a place.</summary>
    public void Update(int place, Func<IEnumerable<Hidden>> hidden)
    {
        if (Game.World.FrameCounter % 32 == 0 && Game.Link.Bombs > 0 && !_ctx.FileData.Get("HadBombs", false)) _ctx.FileData.Set("HadBombs", true);
        Sparkle();
        if (place != _at)
        {
            (_at, _since, _hides) = (place, 0, false);
        }
        _now++;
        // (looked at now and then: he may just have found what opens it)
        if (++_since < Wait || _since % 10 != 0 || Near == 0) return;
        bool hides = hidden().Any(Tells), found = hides && !_hides;
        _hides = hides;
        // (told once for each time he comes; back and forth over a screen's edge is not a new one; what he can open only now is)
        if (found && (_since > Wait + 9 || !_told.TryGetValue(place, out int when) || _now - when > Quiet))
        {
            _told[place] = _now;
            _shine = Shine;
            Game.Sound.PlayEffect(SoundEffect.Fairy);
        }
        else if (hides && Near == 2 && _shine <= 0 && _now % Again < 10) _shine = Shine;
    }

    private static readonly ModImage[] s_stars =
    {
        Star("....o....", "....o....", "...ooo...", "..ooWoo..", "ooWWWWWoo", "..ooWoo..", "...ooo...", "....o....", "....o...."),
        Star(".........", "....o....", "....o....", "...oWo...", ".ooWWWoo.", "...oWo...", "....o....", "....o....", "........."),
        Star(".........", ".........", ".........", "....o....", "...oWo...", "....o....", ".........", ".........", ".........")
    };
    // (in a dark rim, to be seen on sand as well as on grass)
    private static ModImage Star(params string[] rows)
    {
        var px = new uint[11 * 11];
        char At(int x, int y) => x is < 0 or > 8 || y is < 0 or > 8 ? '.' : rows[y][x];
        for (int y = 0; y < 11; y++)
            for (int x = 0; x < 11; x++)
                px[y * 11 + x] = At(x - 1, y - 1) switch
                {
                    'W' => 0xFFFFFFFF, 'o' => 0xFF50D8FF,
                    _ => At(x - 2, y - 1) != '.' || At(x, y - 1) != '.' || At(x - 1, y - 2) != '.' || At(x - 1, y) != '.' ? 0xFF102038 : 0
                };
        return new(11, 11, px);
    }

    // Stars that go round him, wider and wider, and fade away one after the other.
    private void Sparkle()
    {
        if (_shine <= 0) return;
        int age = Shine - _shine--;
        for (int i = 0; i < 6; i++)
        {
            int own = age - i * 3;
            if (own is < 0 or >= Shine - 16) continue;
            double turn = i * Math.PI * 2 / 6 + own * 0.09, wide = 12 + own * 0.35;
            Game.Graphics.DrawWorld(s_stars[(own / 5 + i) % 2 + (own > 28 ? 1 : 0)], 0, Game.Link.X + 8 + (int)(Math.Cos(turn) * wide) - 5, Game.Link.Y + 12 + (int)(Math.Sin(turn) * wide) - 5, 3);
        }
    }

    // ---- The signs on the maps, 11 x 11

    private static readonly string[][] s_signs =
    {
        new[] { ".......Y...", "......W.Y..", ".....W.....", "...BBBB....", "..BBBBBB...", ".BLLBBBBB..", ".BLBBBBBB..", ".BBBBBBBB..", ".BBBBBBBB..", "..BBBBBB...", "...BBBB...." },
        new[] { ".....R.....", "....RR.....", "....RRR....", "..R.RORR...", "..RRROORR..", ".RROOOORR..", ".RROYYOORR.", ".ROYYYYOR..", ".ROYYYYOR..", "..ROYYOR...", "...RRRR...." },
        new[] { ".....G.....", "....GGG....", "...GGGGG...", "..GGGGGGG..", "....GGG....", "....GGG....", "....GGG....", "..GGGGGGG..", "...GGGGG...", "....GGG....", ".....G....." },
        new[] { "....YYY....", "....YYY....", "....YYY....", "....YYY....", "....YYY....", ".....Y.....", ".....Y.....", "...........", "....YYY....", "....YYY....", "..........." },
        new[] { ".....W.....", ".....WW....", ".....WWW...", ".....W.WW..", ".....W..W..", ".....W..W..", ".....W.....", "..WWWW.....", ".WWWWW.....", ".WWWWW.....", "..WWW......" }
    };
    public static string[] Sign(Hidden what) => s_signs[what switch { Hidden.Bomb => 0, Hidden.Burn => 1, Hidden.Rock or Hidden.Grave => 2, Hidden.Statue => 3, _ => 4 }];
}
