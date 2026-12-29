using Microsoft.Xna.Framework.Input;
using Triforge.Api;
using Triforge.Presentation.Ui;
using Color = Microsoft.Xna.Framework.Color;
using Buttons = Microsoft.Xna.Framework.Input.Buttons;

namespace LinkToTheFirst;

/// <summary>
/// The first game's own end, once Zelda is found: the player's own file at work (<see cref="NesConsole"/>), from the words after the
/// curtain on, shown as it draws them or in the other look (<see cref="OpeningArt"/>). Start leaves its last page.
/// </summary>
public sealed class Ending : ModHdScreen
{
    // Places of the program's memory
    private const int Level = 0x10, Ready = 0x11, Mode = 0x12, Step = 0x13, Room = 0xEB, X = 0x70, Y = 0x84, Hearts = 0x66F, Ring = 0x662, Pieces = 0x671, Sword = 0x657, SecondQuest = 0x62D, Lives = 0x630, Name = 0x638;
    private const int Playing = 5, Won = 0x13, Blank = 0x24;

    private readonly NesConsole _console;
    private readonly byte[] _program;
    private readonly OpeningArt _art;
    private readonly Action _song, _done;
    private readonly bool _nes;
    private double _made;
    private int _frames, _rolling, _leaving;
    private bool _sang, _held = true;
    private uint[] _picture;

    /// <param name="art">The other look (null: as the file draws it).</param>
    public Ending(NesConsole console, byte[] program, OpeningArt art, bool nes, Action song, Action done) => (_console, _program, _art, _nes, _song, _done) = (console, program, art, nes || art == null, song, done);

    public override bool KeepsSound => true;
    public override bool HasTouchBack => false;

    /// <summary>
    /// A console brought to that moment: through its first screens, into Level 9, up from the room under Zelda's and to her side. Null: this
    /// version of the game does not get there.
    /// </summary>
    /// <param name="second">The second quest's end: its last page is another, with the player's name and the lives he lost.</param>
    public static NesConsole Prepare(byte[] program, int ring, bool second = false, byte[] name = null, int lives = 0)
    {
        var c = new NesConsole(program);
        void Go(int frames, int held = 0) { c.Held = held; for (int i = 0; i < frames; i++) c.Next(false); }
        bool Until(Func<bool> there, int most, int held = 0) { for (int i = 0; i < most && !there(); i++) Go(1, held); return there(); }
        void Heal() { c.Poke(Hearts, 0xFF); c.Poke(Hearts + 1, 0xFF); }
        Go(120); Go(3, 16); Go(120);
        c.Poke(0x16, 0); c.Poke(Level, 9); Heal(); c.Poke(Sword, 3); c.Poke(Pieces, 0xFF); c.Poke(Ring, ring);
        c.Poke(Mode, 2); c.Poke(Step, 0); c.Poke(Ready, 0);
        if (!Until(() => c.Peek(Mode) == Playing && c.Peek(Ready) == 1, 1200)) return null;
        c.Poke(Room, 0x42);                                      // (the room under hers, by its door)
        Go(1);
        c.Poke(X, 0x78); c.Poke(Y, 0x45);
        if (!Until(() => c.Peek(Room) == 0x32 && c.Peek(Mode) == Playing && c.Peek(Ready) == 1, 1200, 8)) return null;
        for (int i = 0; i < 600 && c.Peek(Mode) != Won; i++) { Heal(); Go(1, 8); }
        if (!Until(() => c.Peek(Mode) == Won && c.Peek(Step) >= 2, 1200)) return null;
        if (second)
        {
            int file = c.Peek(0x16);
            c.Poke(SecondQuest + file, 1);
            c.Poke(Lives + file, Math.Min(lives, 255));
            for (int i = 0; i < 8; i++) c.Poke(Name + file * 8 + i, name != null && i < name.Length ? name[i] : Blank);
        }
        return c;
    }

    private int Stage => c(Ready) * 16 + c(Step);
    private int c(int at) => _console.Peek(at);
    private bool IsLast => Stage >= 0x14;

    public override void Update(UiInput input)
    {
        bool start = input.Confirm || input.Click || input.Pad.IsButtonDown(Buttons.Start) || input.Pad.IsButtonDown(Buttons.A) || input.Keyboard.IsKeyDown(Keys.Enter), pressed = start && !_held;
        _held = start;
        if (_leaving > 0) { if (++_leaving > 40) Close(); return; }
        if (IsLast && pressed && _frames > 60) { _leaving = 1; return; }
        // sixty pictures a second, however often this is asked; faster while a button is held
        double now = Age * 60;
        int due = (int)Math.Clamp(now - _made, 0, 4);
        _made = Math.Max(_made + due, now - 4);
        if (due == 0) return;
        int run = start && !IsLast && _frames > 60 ? due * 5 : due;
        for (int i = 0; i < run; i++) Next(i == run - 1);
    }

    private void Next(bool draw)
    {
        _frames++;
        _console.Next(false);
        if (!_sang && Stage >= 0x11) { _sang = true; _song(); }
        // its status bar is not ours: taken off the page until that rolls away
        if (Stage < 0x13) for (int at = 0x2000; at < 0x2100; at++) _console.Video[at] = Blank; else _rolling++;
        // (the page flashed in bright colors as the Triforce is held up: hard on the eyes, and not safe for everyone; it stays dark)
        _console.Colors[0] = 0x0F;
        if (draw && _nes) _console.Draw();
    }

    public override void OnClose() => _done();

    // The title's place by night is behind the words: made from the title itself, where the opening was not seen this wide.
    private void Behind(int width)
    {
        if (_art.HasPlace(width)) return;
        var title = new NesConsole(_program);
        for (int n = 0; n < 60 && !(title.TileAt(10, 24).Tile == 0x26 && title.Shows && title.Colors[0] == 0x36); n++) title.Next(false);
        _art.Title(title, new uint[width * NesConsole.H], width, 1, 0);
    }

    public override void Draw(UiPainter p)
    {
        p.Fill(new Microsoft.Xna.Framework.Rectangle(0, 0, p.Width, p.Height), Color.Black);
        if (_frames == 0) return;
        int times = Math.Max(1, p.Height / 224), lines = Math.Min(NesConsole.H, p.Height / times), width = Math.Clamp(p.Width / times, NesConsole.W, 640);
        if (_picture?.Length != width * NesConsole.H) _picture = new uint[width * NesConsole.H];
        if (_nes)
        {
            Array.Fill(_picture, 0xFF000000u);
            for (int y = 0; y < NesConsole.H; y++) Array.Copy(_console.Picture, y * NesConsole.W, _picture, y * width + (width - NesConsole.W) / 2, NesConsole.W);
        }
        else Behind(width);
        if (!_nes) _art.Story(_console, _picture, width, Math.Clamp(_frames / 120.0, 0, 1));
        double seen = _leaving > 0 ? 1 - _leaving / 40.0 : Math.Min(1, _frames / 30.0);
        var shown = _picture.AsSpan((NesConsole.H - lines) / 2 * width, lines * width).ToArray();
        if (seen < 1) Opening.Dim(shown, (float)Math.Clamp(seen, 0, 1));
        p.Pixels(width, lines, shown, new Microsoft.Xna.Framework.Rectangle((p.Width - width * times) / 2, (p.Height - lines * times) / 2, width * times, lines * times));
    }
}
