using System.Globalization;
using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>The songs of the player's own file as sound files, made once on his computer, in the mod's Music folder.</summary>
public sealed class OriginalMusic
{
    /// <summary>By the number the first game asks for them with.</summary>
    public static readonly (int Number, string Name)[] Songs =
    {
        (0x80, "Title"), (0x01, "Overworld"), (0x40, "Dungeon"), (0x20, "Level 9"), (0x08, "Item found"), (0x06, "Triforce"), (0x02, "Ganon appears"), (0x04, "Zelda rescued"), (0x10, "Ending")
    };
    public const int Title = 0x80, Land = 0x01, Dungeon = 0x40, Triforce = 0x06, LastDungeon = 0x20, Ganon = 0x02, End = 0x10, Silence = 0;

    private readonly ModContext _ctx;
    private readonly byte[] _program;
    private volatile string _state = "The songs are being made...";
    private volatile bool _ready;
    private readonly Dictionary<int, double> _loops = new();

    public string State => _state;
    public bool Ready => _ready;
    public string Folder => _ctx.PathOf("Music");

    public OriginalMusic(ModContext ctx, byte[] program)
    {
        (_ctx, _program) = (ctx, program);
        Task.Run(Make);
    }

    private static string FileName(int number) => number == Silence ? "Silence.wav" : $"Zelda 1 - {Array.FindIndex(Songs, s => s.Number == number) + 1:00} {Songs.First(s => s.Number == number).Name}.wav";
    public string PathOf(int number) => Path.Combine(Folder, FileName(number));
    /// <summary>Where it begins again, in seconds (under 0: played once).</summary>
    public double LoopOf(int number) => _loops.GetValueOrDefault(number, number == Silence ? 0 : -1);

    private const string Version = "1";                          // another one: they are made again

    private void Make()
    {
        try
        {
            string list = Path.Combine(Folder, "loops.txt");
            if (File.Exists(list) && File.ReadAllLines(list) is { Length: > 1 } lines && lines[0] == Version && Songs.All(s => File.Exists(PathOf(s.Number))) && File.Exists(PathOf(Silence)))
                foreach (var l in lines.Skip(1)) { var p = l.Split(' '); _loops[int.Parse(p[0])] = double.Parse(p[1], CultureInfo.InvariantCulture); }
            else
            {
                if (!new NesPlayer(_program).Knows) { _state = "This version of the game keeps its music elsewhere: its songs can't be played yet."; return; }
                Directory.CreateDirectory(Folder);
                if (File.Exists(list)) File.Delete(list);
                foreach (var (number, _) in Songs)
                {
                    var (samples, loop) = new NesPlayer(_program).Song(number);
                    NesPlayer.Save(PathOf(number), samples);
                    _loops[number] = loop;
                }
                if (!File.Exists(PathOf(Silence))) NesPlayer.Save(PathOf(Silence), new short[NesPlayer.Rate]);
                File.WriteAllLines(list, _loops.Select(l => $"{l.Key} {l.Value.ToString(CultureInfo.InvariantCulture)}").Prepend(Version));
            }
            _state = "Made from your ROM, on this computer.";
            _ready = true;
        }
        catch (Exception e) { _state = "The songs could not be made: " + e.Message; }
    }
}
