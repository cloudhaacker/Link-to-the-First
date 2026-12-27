namespace LinkToTheFirst;

/// <summary>
/// Plays the songs and the sound effects of the player's own file as the first console did: the file's own music program, run by a small copy of its processor,
/// and what it asks of the sound chip (two square waves, a triangle, a noise, samples) worked out wave by wave. The result is a .wav.
/// </summary>
public sealed class NesPlayer : Processor
{
    public const int Rate = 44100;
    private const double Clock = 1789772.727, FrameRate = 60.0988;
    private const int Play = 0x9825, Ask = 0x0600, Playing = 0x0609, Noise = 0x0606;       // the program of the first game: where it starts, the song asked for, the one playing, the noise playing

    /// <summary><paramref name="rom"/>: the cartridge's program, without the file's header.</summary>
    public NesPlayer(byte[] rom)
    {
        Array.Copy(rom, 0, _m, 0x8000, 0x4000);                 // the bank with the music, and the one always there
        Array.Copy(rom, 0x1C000, _m, 0xC000, 0x4000);
        for (int i = 0; i < 31; i++) _pulseTable[i] = i == 0 ? 0 : (float)(95.52 / (8128.0 / i + 100));
        for (int i = 0; i < 203; i++) _restTable[i] = i == 0 ? 0 : (float)(163.67 / (24329.0 / i + 100));
        Chip(21, 15);                                            // (the game switches the chip on as it starts)
    }

    /// <summary>Whether the file's music program is where it is known to be.</summary>
    public bool Knows => _m[Play] == 0xA5 && _m[Play + 1] == 0xE0 && _m[Play + 16] == 0xA9;

    /// <summary>A song, and where it begins again (in seconds; -1: it is played once).</summary>
    public (short[] Samples, double Loop) Song(int number, int mostFrames = 60 * 200)
    {
        var made = new List<float>(Rate * 60);
        var seen = new Dictionary<string, int>();
        int loop = -1, frames = 0, tail = 0;
        _m[Ask] = (byte)number;
        for (; frames < mostFrames; frames++)
        {
            Run(Play);
            if (_m[Playing] == 0) { if (++tail > 24) break; }
            else
            {
                // everything as it was before: from here on it is the same again
                string state = Convert.ToHexString(_m, 0x60, 0x10) + Convert.ToHexString(_m, 0x5F0, 0x30);
                if (!seen.TryAdd(state, frames)) { loop = seen[state]; break; }
            }
            Frame(made);
        }
        var px = Heard(made);                                    // (and a soft seam)
        int from = (int)(loop / FrameRate * Rate);
        if (loop > 0)
            for (int i = 0, n = Math.Min(220, from); i < n; i++)
            {
                float t = (i + 1f) / n;
                px[px.Length - n + i] = px[px.Length - n + i] * (1 - t) + px[from - n + i] * t;
            }
        return (px.Select(v => (short)Math.Clamp(v * 60000, short.MinValue, short.MaxValue)).ToArray(), loop < 0 ? -1 : (double)from / Rate);
    }

    /// <summary>
    /// A sound effect: <paramref name="ask"/> is where the game asks for it (0x601 a recording, 0x602 a tune, 0x603 a noise, 0x604 a second
    /// tune), <paramref name="which"/> the one of the eight there. From where it is first heard to where it no longer is; one that
    /// <paramref name="goesOn"/>: from its beginning to where it begins again.
    /// </summary>
    public short[] Effect(int ask, int which, bool goesOn = false)
    {
        for (int i = 0; i < 4; i++) Run(Play);
        var made = new List<float>(Rate * 3);
        _m[ask] = (byte)which;
        int begun = 0, again = -1;
        for (int f = 0; f < 300 && again < 0; f++)
        {
            int starts = _dmcStarts;
            Run(Play);
            if (goesOn && (ask == 0x601 ? _dmcStarts != starts && begun++ > 0 : f > 0 && _m[Noise] == 0)) again = made.Count;
            Frame(made);
        }
        var px = Heard(made);
        int from = 0, end = px.Length;
        if (again > 0) end = again;
        else
        {
            while (end > 0 && Math.Abs(px[end - 1]) < 0.002f) end--;
            while (from < end && Math.Abs(px[from]) < 0.002f) from++;
            (from, end) = (Math.Max(0, from - 40), Math.Min(px.Length, end + 200));
        }
        var cut = px[from..end];
        for (int i = 0; i < 200 && i < cut.Length; i++) cut[^(i + 1)] *= i / 200f;           // (no click at the end)
        return Array.ConvertAll(cut, v => (short)Math.Clamp(v * 60000, short.MinValue, short.MaxValue));
    }

    /// <summary>The console's own filters.</summary>
    private static float[] Heard(List<float> made)
    {
        float slow = made.Count > 0 ? made[0] : 0, last = 0;
        var px = new float[made.Count];
        for (int i = 0; i < px.Length; i++)
        {
            slow += (made[i] - slow) * 0.0053f;                 // under 37 Hz nothing
            last += (made[i] - slow - last) * 0.86f;            // over 14 kHz little
            px[i] = last;
        }
        return px;
    }

    public static void Save(string path, short[] samples)
    {
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + samples.Length * 2); w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(samples.Length * 2);
        var bytes = new byte[samples.Length * 2];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        w.Write(bytes);
    }

    // ---- The processor's memory, for the music alone

    protected override int Read(int at) { at &= 0xFFFF; return at < 0x2000 ? _m[at & 0x7FF] : _m[at]; }
    protected override void Write(int at, int v)
    {
        at &= 0xFFFF;
        if (at < 0x2000) _m[at & 0x7FF] = (byte)v;
        else if (at is >= 0x4000 and <= 0x4017) Chip(at & 31, v & 255);
    }

    private void Run(int at)
    {
        _s = 0xFD;
        _m[0x1FE] = 0xFE; _m[0x1FF] = 0xFF;                     // it comes back to 0xFFFF: the end
        _pc = at;
        for (int n = 0; n < 60000 && _pc != 0xFFFF; n++) Step();
    }

    // ---- The sound chip

    private sealed class Voice
    {
        public int Control, Sweep, Period, Timer, Step, Length, Level, Divider, SweepDivider;
        public bool Start, SweepReload, On, First;
        public int Volume => (Control & 16) != 0 ? Control & 15 : Level;

        public void Envelope()
        {
            if (Start) { Start = false; Level = 15; Divider = Control & 15; }
            else if (Divider > 0) Divider--;
            else { Divider = Control & 15; if (Level > 0) Level--; else if ((Control & 32) != 0) Level = 15; }
        }
        public int Target => (Sweep & 8) == 0 ? Period + (Period >> (Sweep & 7)) : Period - (Period >> (Sweep & 7)) - (First ? 1 : 0);
        public bool Muted => Period < 8 || (Sweep & 8) == 0 && Target > 0x7FF;
        public void Half()
        {
            if ((Control & 32) == 0 && Length > 0) Length--;
            if (SweepDivider == 0 && (Sweep & 128) != 0 && (Sweep & 7) != 0 && !Muted) Period = Math.Max(0, Target);
            if (SweepDivider == 0 || SweepReload) { SweepDivider = Sweep >> 4 & 7; SweepReload = false; } else SweepDivider--;
        }
    }

    private readonly Voice[] _square = { new() { First = true }, new() };
    private readonly Voice _noise = new();
    private int _triControl, _triPeriod, _triTimer, _triStep, _triLength, _triLinear, _noiseBits = 1;
    private bool _triReload, _triOn, _noiseShort;
    private int _dmcRate = 428, _dmcTimer, _dmcLevel, _dmcStart, _dmcSize, _dmcAt, _dmcLeft, _dmcBits, _dmcBuffer, _dmcStarts;
    private bool _dmcLoop;
    private readonly float[] _pulseTable = new float[31], _restTable = new float[203];

    private static readonly int[] s_lengths = { 10, 254, 20, 2, 40, 4, 80, 6, 160, 8, 60, 10, 14, 12, 26, 14, 12, 16, 24, 18, 48, 20, 96, 22, 192, 24, 72, 26, 16, 28, 32, 30 };
    private static readonly int[] s_noise = { 4, 8, 16, 32, 64, 96, 128, 160, 202, 254, 380, 508, 762, 1016, 2034, 4068 };
    private static readonly int[] s_dmc = { 428, 380, 340, 320, 286, 254, 226, 214, 190, 160, 142, 128, 106, 84, 72, 54 };
    private static readonly int[] s_shapes = { 0b01000000, 0b01100000, 0b01111000, 0b10011111 };       // (first step on the left)

    private void Chip(int r, int v)
    {
        if (r < 8)
        {
            var s = _square[r >> 2];
            switch (r & 3)
            {
                case 0: s.Control = v; break;
                case 1: s.Sweep = v; s.SweepReload = true; break;
                case 2: s.Period = s.Period & 0x700 | v; break;
                default: s.Period = s.Period & 255 | (v & 7) << 8; if (s.On) s.Length = s_lengths[v >> 3]; s.Step = 0; s.Start = true; break;
            }
            return;
        }
        switch (r)
        {
            case 8: _triControl = v; break;
            case 10: _triPeriod = _triPeriod & 0x700 | v; break;
            case 11: _triPeriod = _triPeriod & 255 | (v & 7) << 8; if (_triOn) _triLength = s_lengths[v >> 3]; _triReload = true; break;
            case 12: _noise.Control = v; break;
            case 14: _noiseShort = (v & 128) != 0; _noise.Period = s_noise[v & 15]; break;
            case 15: if (_noise.On) _noise.Length = s_lengths[v >> 3]; _noise.Start = true; break;
            case 16: _dmcLoop = (v & 64) != 0; _dmcRate = s_dmc[v & 15]; break;
            case 17: _dmcLevel = v & 127; break;
            case 18: _dmcStart = 0xC000 + v * 64; break;
            case 19: _dmcSize = v * 16 + 1; break;
            case 21:
                _square[0].On = (v & 1) != 0; _square[1].On = (v & 2) != 0; _triOn = (v & 4) != 0; _noise.On = (v & 8) != 0;
                foreach (var s in _square) if (!s.On) s.Length = 0;
                if (!_triOn) _triLength = 0;
                if (!_noise.On) _noise.Length = 0;
                if ((v & 16) == 0) _dmcLeft = 0; else if (_dmcLeft == 0) { (_dmcAt, _dmcLeft) = (_dmcStart, _dmcSize); _dmcStarts++; }
                break;
            case 23: if ((v & 128) != 0) { Quarter(); Half(); } break;
        }
    }

    private void Quarter()
    {
        _square[0].Envelope(); _square[1].Envelope(); _noise.Envelope();
        if (_triReload) _triLinear = _triControl & 127; else if (_triLinear > 0) _triLinear--;
        if ((_triControl & 128) == 0) _triReload = false;
    }

    private void Half()
    {
        _square[0].Half(); _square[1].Half();
        if ((_triControl & 128) == 0 && _triLength > 0) _triLength--;
        if ((_noise.Control & 32) == 0 && _noise.Length > 0) _noise.Length--;
    }

    private double _due;                                        // clocks of this frame not yet run
    private double _sum, _part;

    // One frame of sound. The music program sets the chip's own clock anew each frame: its ticks fall at the same places in each.
    private void Frame(List<float> to)
    {
        _due += Clock / FrameRate;
        const double each = Clock / Rate;
        for (int at = 0; _due >= 2; at += 2, _due -= 2)
        {
            if (at is 7456 or 14912 or 22370) { Quarter(); if (at == 14912) Half(); }
            int pulses = 0;
            foreach (var s in _square)
            {
                if (--s.Timer < 0) { s.Timer = s.Period; s.Step = s.Step + 1 & 7; }
                if (s.Length > 0 && !s.Muted && (s_shapes[s.Control >> 6] >> 7 - s.Step & 1) != 0) pulses += s.Volume;
            }
            _triTimer -= 2;
            if (_triTimer < 0) { _triTimer += _triPeriod + 1; if (_triLength > 0 && _triLinear > 0 && _triPeriod > 1) _triStep = _triStep + 1 & 31; }
            int tri = _triStep < 16 ? 15 - _triStep : _triStep - 16;
            _noise.Timer -= 2;
            if (_noise.Timer < 0)
            {
                _noise.Timer += Math.Max(4, _noise.Period);
                _noiseBits = _noiseBits >> 1 | ((_noiseBits ^ _noiseBits >> (_noiseShort ? 6 : 1)) & 1) << 14;
            }
            int noise = _noise.Length > 0 && (_noiseBits & 1) == 0 ? _noise.Volume : 0;
            _dmcTimer -= 2;
            if (_dmcTimer < 0) { _dmcTimer += _dmcRate; Sample(); }
            float v = _pulseTable[pulses] + _restTable[3 * tri + 2 * noise + _dmcLevel];
            _sum += v * 2;
            _part += 2;
            if (_part < each) continue;
            double over = _part - each;
            to.Add((float)((_sum - v * over) / each));
            (_sum, _part) = (v * over, over);
        }
    }

    private void Sample()
    {
        if (_dmcBits == 0)
        {
            if (_dmcLeft == 0) return;
            _dmcBuffer = Read(_dmcAt);
            _dmcAt = _dmcAt == 0xFFFF ? 0x8000 : _dmcAt + 1;
            _dmcBits = 8;
            if (--_dmcLeft == 0 && _dmcLoop) (_dmcAt, _dmcLeft) = (_dmcStart, _dmcSize);
        }
        int next = _dmcLevel + ((_dmcBuffer & 1) != 0 ? 2 : -2);
        if (next is >= 0 and <= 127) _dmcLevel = next;
        _dmcBuffer >>= 1;
        _dmcBits--;
    }
}
