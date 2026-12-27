using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// The first game's sound effects in the place of Zelda 3's, made out of the player's own file once, on his computer (the mod's Sounds
/// folder), by its own sound program (<see cref="NesPlayer"/>). All of them, or a kind at a time.
/// </summary>
public sealed class Sounds
{
    // The sounds of the first game: where its program is asked for them (a recording, a tune, a noise, a second tune) and which of the
    // eight there it is.
    private const int None = 0, Beam = 0x101, BossHurt = 0x102, Door = 0x104, Hurt = 0x108, Roar1 = 0x190, Roar2 = 0x1A0, Roar3 = 0x1C0, Rupee = 0x201, Appears = 0x202,
        Secret = 0x204, Item = 0x208, Recorder = 0x210, Beaten = 0x220, Dies = 0x280, Sword = 0x301, Arrow = 0x302, Fire = 0x304, Stairs = 0x308, Bomb = 0x310, Sea = 0x320,
        Shield = 0x401, Hit = 0x402, Magic = 0x404, Heart = 0x408, Count = 0x410, Laid = 0x420, LowHearts = 0x440;

    private static readonly (int Id, string Name)[] s_files =
    {
        (Sword, "Sword"), (Beam, "Sword beam"), (Arrow, "Arrow and boomerang"), (Laid, "Bomb laid"), (Bomb, "Bomb"), (Fire, "Fire"), (Magic, "Magic rod"), (Recorder, "Recorder"),
        (Shield, "Shield"), (Hurt, "Link is hurt"), (LowHearts, "Low on hearts"), (Dies, "Link dies"), (Hit, "Enemy hit"), (Beaten, "Enemy beaten"), (BossHurt, "Boss hit"),
        (Roar1, "Boss roar 1"), (Roar2, "Boss roar 2"), (Roar3, "Boss roar 3"), (Rupee, "Rupee"), (Heart, "Heart or key"), (Count, "Rupees counted, letters"), (Item, "Item"),
        (Appears, "Item appears"), (Secret, "Secret"), (Door, "Door"), (Stairs, "Stairs"), (Sea, "Sea")
    };
    private static bool GoesOn(int id) => id is Sea or Roar1 or Roar2 or Roar3;

    private sealed record Kind(string Key, string Name, string About, (SoundEffect Of, int By, string Called)[] All);

    // What stands for what. Things the first game is silent about are silent (None); what it does not have at all stays Zelda 3's.
    private static readonly Kind[] s_kinds =
    {
        new("Sword", "Sword", "The swing and the beam.", new[]
        {
            (SoundEffect.SwordSwing1, Sword, "Sword"), (SoundEffect.SwordSwing2, Sword, null), (SoundEffect.SwordSwing3, Sword, null), (SoundEffect.SwordSwing4, Sword, null),
            (SoundEffect.SwordBeam, Beam, "Sword beam")
        }),
        new("Items", "Things Link uses", "Bow, boomerang, bombs, candle, magic rod and recorder. Zelda 1's rocks and arrows land without a sound.", new[]
        {
            (SoundEffect.ArrowShoot, Arrow, "Arrow"), (SoundEffect.Boomerang, Arrow, "Boomerang"), (SoundEffect.ArrowHit, None, null), (SoundEffect.Shatter, None, null),
            (SoundEffect.Thud, Laid, "Bomb laid"), (SoundEffect.Explosion, Bomb, "Bomb"), (SoundEffect.Flame, Fire, "Candle"), (SoundEffect.FireRod, Fire, null),
            (SoundEffect.CaneMagic, Magic, "Magic rod"), (SoundEffect.Flute, Recorder, "Recorder")
        }),
        new("Link", "Link", "Hurt, low on hearts, his shield, and his end.", new[]
        {
            (SoundEffect.LinkHurt, Hurt, "Hurt"), (SoundEffect.LowHealthBeep, LowHearts, "Low on hearts"), (SoundEffect.Clank, Shield, "Shield"), (SoundEffect.Tink, Shield, null),
            (SoundEffect.LinkDies, Dies, "Link dies")
        }),
        new("Enemies", "Enemies", "Hit and beaten. Zelda 1's bats fly without a sound.", new[]
        {
            (SoundEffect.EnemyHit, Hit, "Enemy hit"), (SoundEffect.EnemyHitBig, Hit, null), (SoundEffect.EnemyDefeated, Beaten, "Enemy beaten"),
            (SoundEffect.BossHit, BossHurt, "Boss hit"), (SoundEffect.BossDefeated, BossHurt, null), (SoundEffect.WingFlap, None, null), (SoundEffect.EnemyFireball, None, null)
        }),
        new("Finds", "Things Link finds", "Rupees, hearts, keys and items, a secret, and the letters of what is said.", new[]
        {
            (SoundEffect.RupeePickup, Rupee, "Rupee"), (SoundEffect.RupeeCounter, Count, "Rupees counted"), (SoundEffect.ItemPickup, Heart, "Heart"), (SoundEffect.HeartRefill, Heart, null),
            (SoundEffect.KeyPickup, Heart, "Key"), (SoundEffect.ItemGet, Item, "Item"), (SoundEffect.HeartContainer, Item, null), (SoundEffect.Chime, Appears, "Item appears"),
            (SoundEffect.Secret, Secret, "Secret"), (SoundEffect.TextLetter, Count, "Letters")
        }),
        new("Doors", "Doors and stairs", "Doors, and the steps into and out of a cave or a dungeon, which only Zelda 1 has. Its blocks slide without a sound.", new[]
        {
            (SoundEffect.DoorOpen, Door, "Door opens"), (SoundEffect.DoorShut, Door, "Door shuts"), (SoundEffect.KeyClink, Door, "Key in a lock"), (SoundEffect.HeavyPush, None, null),
            (SoundEffect.Poof, None, null)
        }),
        new("Around", "The sea and the roars", "Waves along the coast, and a boss that is heard rooms away, until it is beaten. Only Zelda 1 has them.", Array.Empty<(SoundEffect, int, string)>())
    };

    private readonly ModContext _ctx;
    private readonly byte[] _program;
    private readonly Func<bool> _nes;
    private readonly HashSet<SoundEffect> _put = new();
    private volatile bool _ready;
    private volatile string _state = "The sounds are being made...";
    private string _as = "";                                    // what is put in place now
    private bool _here;
    private SoundLoop _loop;
    private int _looped, _nextLoop;

    public Sounds(ModContext ctx, byte[] program, Func<bool> nes)
    {
        (_ctx, _program, _nes) = (ctx, program, nes);
        Task.Run(Make);
    }

    // ---- The files

    private const string Version = "1";                          // another one: they are made again
    private string PathOf(int id) => Path.Combine(_ctx.PathOf("Sounds"), id == None ? "Silence.wav" : $"Zelda 1 - {s_files.First(f => f.Id == id).Name}.wav");

    private void Make()
    {
        try
        {
            string done = Path.Combine(_ctx.PathOf("Sounds"), "made.txt");
            if (!File.Exists(done) || File.ReadAllText(done) != Version || s_files.Any(f => !File.Exists(PathOf(f.Id))) || !File.Exists(PathOf(None)))
            {
                if (!new NesPlayer(_program).Knows) { _state = "This version of the game keeps its sounds elsewhere: Zelda 3's play."; return; }
                Directory.CreateDirectory(_ctx.PathOf("Sounds"));
                if (File.Exists(done)) File.Delete(done);
                foreach (var (id, _) in s_files) NesPlayer.Save(PathOf(id), new NesPlayer(_program).Effect(0x600 + (id >> 8), id & 255, GoesOn(id)));
                NesPlayer.Save(PathOf(None), new short[NesPlayer.Rate / 100]);
                File.WriteAllText(done, Version);
            }
            _state = "Made from your ROM, on this computer.";
            _ready = true;
        }
        catch (Exception e) { _state = "The sounds could not be made: " + e.Message; }
    }

    // ---- Which play

    private int All => Math.Clamp(_ctx.Settings.Get("Sounds", 0), 0, 2);
    private float Loud => Math.Clamp(_ctx.Settings.Get("SoundsLoud", 1), 0, 2) switch { 0 => 0.6f, 1 => 1f, _ => 1.6f };
    private bool IsFirst(Kind kind) => _ctx.Settings.Get("Sound" + kind.Key, 0) switch { 1 => true, 2 => false, _ => All == 0 ? _nes() : All == 1 };
    private bool IsFirst(string key) => _ready && _here && IsFirst(s_kinds.First(k => k.Key == key));

    /// <summary>Each frame. <paramref name="here"/>: Link is in this quest; <paramref name="sea"/>: by the sea; <paramref name="roar"/>: 1-3, the boss heard there.</summary>
    public void Update(bool here, bool sea, int roar)
    {
        _here = here;
        if (!_ready) return;
        string now = here ? string.Concat(s_kinds.Select(k => IsFirst(k) ? '1' : '3')) + Loud : "";
        if (now != _as) { _as = now; Put(); }
        int loop = !IsFirst("Around") ? None : roar switch { 1 => Roar1, 2 => Roar2, 3 => Roar3, _ => sea ? Sea : None };
        if (loop == _looped && (loop == None || _loop is { IsPlaying: true })) return;
        if (loop == _looped && --_nextLoop > 0) return;          // (none was free: asked for again in a while)
        _loop?.Stop(loop == None || _looped == Sea ? 0.4 : 0.1);
        _loop = loop == None ? null : Game.Sound.PlayLoop(_ctx, PathOf(loop), Math.Min(1, 0.7f * Loud));
        (_looped, _nextLoop) = (loop, 60);
    }

    private void Put()
    {
        foreach (var kind in s_kinds)
            foreach (var (of, by, _) in kind.All)
                if (_as != "" && IsFirst(kind)) { if (Game.Sound.ReplaceEffect(of, PathOf(by), Loud)) _put.Add(of); }
                else if (_put.Remove(of)) Game.Sound.ResetEffect(of);
    }

    /// <summary>The steps into and out of a cave or a dungeon: only the first game has them.</summary>
    public void Steps() { if (IsFirst("Doors")) Game.Sound.PlayEffectAt(PathOf(Stairs), 0, Math.Min(1, Loud)); }

    // ---- The menu

    private static readonly string[] s_ways = { "With the look", "Zelda 1's", "Zelda 3's" };

    public ModMenu Menu()
    {
        var menu = new ModMenu("Sound effects", "Zelda 1's or Zelda 3's") { KeepsSound = true, OnClose = Again };
        menu.Choice("Sound effects", s_ways, () => All, v => _ctx.Settings.Set("Sounds", v),
            "With the look: Zelda 1's in the NES look, Zelda 3's in the Zelda 3 look. Or the same ones always.");
        menu.Choice("Zelda 1's sounds", new[] { "Softer", "As loud as its music", "Louder" }, () => Math.Clamp(_ctx.Settings.Get("SoundsLoud", 1), 0, 2), v => _ctx.Settings.Set("SoundsLoud", v),
            "How loud Zelda 1's sound effects are. Zelda 3's stay as they are.");
        menu.Header("One kind at a time, and to listen");
        foreach (var k in s_kinds)
        {
            var kind = k;
            menu.Submenu(kind.Name, () => One(kind), kind.About);
            menu.Text(() => "    " + (IsFirst(kind) ? "Zelda 1" : kind.All.Length == 0 ? "Off" : "Zelda 3") + (_ctx.Settings.Get("Sound" + kind.Key, 0) == 0 ? "" : ", chosen for this kind"));
        }
        return menu.Text(() => _state);
    }

    private ModMenu One(Kind kind)
    {
        var menu = new ModMenu(kind.Name, "Sound effects") { KeepsSound = true, OnClose = Again };
        menu.Choice(kind.Name, new[] { "As the others", "Zelda 1's", kind.All.Length == 0 ? "Off" : "Zelda 3's" }, () => Math.Clamp(_ctx.Settings.Get("Sound" + kind.Key, 0), 0, 2),
            v => _ctx.Settings.Set("Sound" + kind.Key, v), kind.About);
        menu.Header("Listen: Zelda 1");
        foreach (var (_, by, called) in kind.All) if (called != null) menu.Button(called, () => Hear(by));
        if (kind.Key == "Doors") menu.Button("Stairs", () => Hear(Stairs));
        if (kind.All.Length == 0) foreach (int id in new[] { Sea, Roar1, Roar2, Roar3 }) menu.Button(s_files.First(f => f.Id == id).Name, () => Hear(id));
        if (kind.All.Length == 0) return menu;
        menu.Header("Listen: Zelda 3");
        foreach (var (of, _, called) in kind.All)
            if (called != null) menu.Button(called, () => { Game.Sound.ResetEffect(of); _put.Remove(of); _as = null; Game.Sound.PlayEffect(of); });
        return menu;
    }

    private void Hear(int id) { if (_ready) Game.Sound.PlayEffectAt(PathOf(id), 0, Math.Min(1, Loud)); }

    // (the sounds of Zelda 3 heard in the menu are put aside again with the next frame of the game)
    private void Again() => _as = null;
}
