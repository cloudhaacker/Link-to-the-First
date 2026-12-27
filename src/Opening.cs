using Triforge.Api;
using Triforge.Presentation.Ui;
using Color = Microsoft.Xna.Framework.Color;

namespace LinkToTheFirst;

/// <summary>
/// The game's opening: the mod's name for a moment, then the first game's title, its story and its treasures, over and over, until Start.
/// They are the player's own file at work (<see cref="NesConsole"/>), shown as it draws them or in the other look (<see cref="OpeningArt"/>).
/// </summary>
public sealed class Opening
{
    private const int NameFor = 190, FadeIn = 34, FadeOut = 22;

    private readonly ModContext _ctx;
    private readonly RomReader _rom;
    private readonly PackMusic _music;
    private readonly Func<bool> _nes;

    private NesConsole _console;
    private OpeningArt _art;
    private bool _failed;
    private int _frame = -1, _sinceTitle, _leaving, _dark, _story, _capture;
    private byte[] _kept;
    private uint[] _picture;
    private int _width, _lines;
    private bool _held;

    public Opening(ModContext ctx, RomReader rom, PackMusic music, Func<bool> nes)
    {
        (_ctx, _rom, _music, _nes) = (ctx, rom, music, nes);
        Game.Ui.Title.Replace(Draw);
    }

    /// <summary>The other look's painter, once there is one.</summary>
    public OpeningArt Art => _art;

    /// <summary>Off: the mod's name alone, and Start.</summary>
    public bool Plays => !_failed && _ctx.Settings.Get("Opening", true);

    /// <summary>Each frame, with what is held.</summary>
    public void Update(Buttons held)
    {
        if (!Game.Ui.Title.IsShown) { _frame = -1; return; }
        if (_frame < 0) Begin();
        _frame++;
        // the engine's own title goes on under this one, unseen: unheard too
        Game.Memory.sound_effect_1 = 0;
        Game.Memory.sound_effect_2 = 0;
        if (_art == null && _capture >= 0) Capture();
        bool start = (held & Buttons.Start) != 0 && !_held;
        _held = (held & Buttons.Start) != 0;
        if (_leaving > 0) { Leave(); return; }

        if (_frame < NameFor && Plays)
        {
            if (Game.Memory.music_control == 1) Game.Memory.music_control = 0;       // (its song waits for its title)
            if (start && _frame > 60 && (_art != null || _nes())) _frame = Math.Max(_frame, NameFor - FadeOut);
            if (_frame == NameFor - 1) _music.Again(MusicTrack.Title);
            return;
        }
        if (start && (Plays || _frame > 60)) { _leaving = 1; return; }
        if (!Plays) return;
        try { Run(); }
        catch (Exception e)
        {
            _failed = true;
            _ctx.LogWarning("The opening stopped: " + e.Message);
        }
    }

    private void Begin()
    {
        (_frame, _sinceTitle, _leaving, _dark, _story, _held) = (0, 0, 0, 0, 0, true);
        _picture = null;
        _console = null;
    }

    private void Leave()
    {
        if (++_leaving < FadeOut) return;
        _leaving = FadeOut;
        Game.Ui.Title.ToFileSelect();
    }

    // The first frame of its title.
    private void Switch()
    {
        _console = new NesConsole(_rom.Program);
        for (int n = 0; n < 60 && !(IsTitle && _console.Shows && _console.Colors[0] == 0x36); n++) _console.Next();
        if (!IsTitle) throw new InvalidOperationException("the file does not show its title as it should");
    }

    private bool IsTitle => _console.TileAt(10, 24).Tile == 0x26 && _console.TileAt(10, 28).Tile == 0x26;

    private void Run()
    {
        if (_console == null) Switch(); else _console.Next(_nes() || _art == null);
        _sinceTitle++;
        bool title = IsTitle, bright = _console.Colors[0] == 0x36;
        if (title && bright)
        {
            if (_story > 0) { _sinceTitle = 0; _music.Again(MusicTrack.Title); }     // round again: the song with it
            _dark = _story = 0;
        }
        else if (title) _dark++;
        else _story++;
        if (_width == 0) return;                                                      // (nothing drawn yet)
        if (_picture?.Length != _width * OpeningArt.H) _picture = new uint[_width * OpeningArt.H];
        if (_nes() || _art == null)
        {
            Array.Fill(_picture, 0xFF000000u);
            int left = (_width - NesConsole.W) / 2;
            for (int y = 0; y < NesConsole.H; y++) Array.Copy(_console.Picture, y * NesConsole.W, _picture, y * _width + left, NesConsole.W);
        }
        else if (title) _art.Title(_console, _picture, _width, _sinceTitle, Math.Clamp(_dark / 232.0, 0, 1));
        else _art.Story(_console, _picture, _width, Math.Clamp((_story - 10) / 90.0, 0, 1));
    }

    // The other game's title is loaded under this one: its lake and its sword are taken, in a few frames, while nothing of it is seen.
    private void Capture()
    {
        if (Game.Memory.submodule_index != 3 || _frame < 50) return;
        var ram = Game.Memory.g_ram;
        int now = Game.Memory.main_palette_buffer_offset, full = Game.Memory.aux_palette_buffer_offset;
        switch (_capture++)
        {
            case 0:
                _kept = ram[now..(now + 512)];
                Game.Memory.nmi_load_bg_from_vram = 3;
                break;
            case 1 or 2 or 3:
                Array.Copy(ram, full, ram, now, 512);
                Game.Memory.flag_update_cgram_in_nmi = 1;
                Game.Memory.TM_copy = 0x12;
                break;
            default:
                _capture = 0;
                try
                {
                    var lake = Game.Graphics.Background(0, 0, 256, 224).GetPixels();
                    if (lake.Distinct().Count() < 12) throw new InvalidOperationException("this version's title is another one");
                    _art = new OpeningArt(_rom, lake, Game.Graphics.SpriteChars(256, 128, 0).GetPixels());
                }
                catch (Exception e)
                {
                    _ctx.LogWarning("The opening keeps its NES look: " + e.Message);
                    _capture = int.MinValue;                                          // (not again)
                }
                Array.Copy(_kept, 0, ram, now, 512);
                Game.Memory.flag_update_cgram_in_nmi = 1;
                Game.Memory.TM_copy = 0x10;
                break;
        }
    }

    // ---- Drawing

    private static float Curve(double t) => (float)Math.Clamp(t * t * (3 - 2 * t), 0, 1);

    private void Draw(UiPainter p)
    {
        var v = p.GameView;
        p.Fill(v, Color.Black);
        // whole pixels: as many of the 240 lines as that takes (a television hid the first and the last ones too)
        int times = Math.Max(1, v.Height / 216);
        _lines = Math.Min(OpeningArt.H, v.Height / times);
        _width = Math.Clamp(v.Width / times, NesConsole.W, 640);
        double seen = _leaving > 0 ? 1 - _leaving / (double)FadeOut : 1;
        if (_frame < NameFor || !Plays)
        {
            double t = !Plays ? Math.Min(1, _frame / 40.0) : Math.Min(Math.Min(1, (_frame - 12) / 40.0), (NameFor - 6 - _frame) / 30.0);
            Name(p, Curve(Math.Clamp(t, 0, 1) * seen));
            return;
        }
        if (_picture == null || _picture.Length != _width * OpeningArt.H) return;
        seen = Math.Min(seen, (_frame - NameFor) / (double)FadeIn);
        int top = (OpeningArt.H - _lines) / 2;
        var shown = _picture.AsSpan(top * _width, _lines * _width).ToArray();
        if (seen < 1) Dim(shown, Curve(seen));
        p.Pixels(_width, _lines, shown, v);
    }

    internal static void Dim(uint[] px, float much)
    {
        int by = (int)(much * 256);
        for (int i = 0; i < px.Length; i++)
        {
            uint c = px[i];
            px[i] = 0xFF000000 | (uint)((c & 0xFF00FF) * by >> 8) & 0xFF00FF | (uint)((c & 0x00FF00) * by >> 8) & 0x00FF00;
        }
    }

    private void Name(UiPainter p, float much)
    {
        var v = p.GameView;
        if (much <= 0) return;
        float x = v.Center.X;
        p.TextCentered("Link to the First", x, v.Y + v.Height * 0.38f, new Color(240, 196, 120) * much, UiTextSize.Title, 2.2f);
        p.TextCentered("by cloudhaacker, with code by Claude (AI)", x, v.Y + v.Height * 0.55f, new Color(150, 140, 160) * much, UiTextSize.Normal);
        if (!Plays) p.TextCentered("Press Start", x, v.Y + v.Height * 0.74f, new Color(235, 222, 214) * much, UiTextSize.Normal);
    }
}
