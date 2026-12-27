using System.Reflection;
using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// Achievements of the first quest, beside the engine's own page, card and sound for them. What the game file holds is looked at a few
/// times a second, so a quest begun before they were there gets what it has earned; a few are told as they happen.
/// The other game's own set would take Link's new sword or bow for its own: it rests while this quest is played.
/// </summary>
public sealed class Feats
{
    private readonly ModContext _ctx;
    private readonly RomReader _rom;
    private readonly DungeonSprites _things;
    private readonly Func<bool> _isOurs;

    private sealed record Feat(ModAchievement Shown, Func<int> Now, Func<bool, ModImage> Icon);
    private readonly List<Feat> _all = new();
    private bool? _nes;
    private int _clock;

    private static readonly string[] s_bosses = { "", "Aquamentus", "Dodongo", "Manhandla", "Gleeok", "Digdogger", "Gohma", "Aquamentus", "Gleeok", "Ganon" };
    private static readonly string[] s_levels = { "", "The First Piece", "Moonlit Halls", "Third Time's the Charm", "Snake Eyes", "Leaping Lizard", "Into the Dragon's Den", "Under the Pond", "In the Lion's Den" };

    public Feats(ModContext ctx, RomReader rom, DungeonSprites things, IReadOnlyDictionary<int, Dungeon> dungeons, Secrets secrets, ModItemType recorder, ModItemType rod, Func<bool> isOurs)
    {
        (_ctx, _rom, _things, _isOurs) = (ctx, rom, things, isOurs);
        int Sword() => Game.Items[Equipment.Sword].Level;
        int Won() => dungeons.Values.Count(d => d.Level != Dungeon.Last && d.IsWon);
        bool Kept(string key) => ctx.FileData.Get(key, false);

        // the quest
        Add("sword", "Never Go Alone", "Take the wooden sword.", 0x01, () => Sword() >= 1);
        Add("white_sword", "A Sharper Edge", "Earn the White Sword.", 0x02, () => Sword() >= 2);
        Add("magic_sword", "Fit for a Hero", "Earn the Magical Sword.", 0x03, () => Sword() >= 3);
        foreach (int level in dungeons.Keys.OrderBy(l => l))
        {
            int l = level;
            if (l == Dungeon.Last) continue;
            Put("level" + l, s_levels[l], $"Win the piece of the Triforce in Level {l}.", 0, () => dungeons[l].IsWon ? 1 : 0, nes => Numbered(l, nes));
        }
        Put("pieces", "Piece by Piece", "Win six pieces of the Triforce.", 6, Won, _ => Thing(0x1B, false));
        Put("all_pieces", "The Whole Picture", "Win all eight pieces of the Triforce.", 8, Won, _ => Thing(0x1B, false));

        Add("ganon", "Bringing Home the Bacon", "Beat Ganon and take back his Triforce.", 0x0E, () => Kept("Power"));
        Put("zelda", "Thanks, Link!", "Find Princess Zelda and finish the quest.", 0, () => Kept("Won") ? 1 : 0, nes => (nes ? null : ZeldaPictures.Zelda()) ?? DungeonSprites.Classic.Of(0x37, 0, 9, true));

        // what is found
        Add("boomerang", "It Comes Back", "Find a boomerang.", 0x1D, () => Game.Items[ItemId.Boomerang].Level >= 1);
        Add("magic_boomerang", "It Comes Back Faster", "Find the Magical Boomerang.", 0x1E, () => Game.Items[ItemId.Boomerang].Level >= 2);
        Add("bow", "String Section", "Find the bow.", 0x0A, () => Game.Items[ItemId.Bow].Level >= 1);
        Add("raft", "Set Sail", "Find the raft.", 0x0C, () => Kept("Raft"));
        Add("ladder", "Mind the Gap", "Find the stepladder.", 0x0D, () => Kept("Ladder"));
        Add("recorder", "Whistle While You Walk", "Find the recorder.", 0x05, () => Game.Items.Mods.Has(recorder));
        Add("rod", "Making Waves", "Find the Magical Rod.", 0x10, () => Game.Items.Mods.Has(rod));
        Add("bracelet", "Heavy Lifting", "Find the Power Bracelet under a statue.", 0x14, () => Kept("Bracelet"));
        Add("letter", "Special Delivery", "Get the letter that opens the medicine shops.", 0x15, () => Kept("Letter"));
        Add("candle", "Bright Idea", "Buy a candle.", 0x06, () => Game.Items[ItemId.Lamp].Level >= 1);
        Add("red_candle", "Playing with Fire", "Find the Red Candle.", 0x07, () => Kept("RedCandle"));
        Add("magic_key", "Never Locked Out", "Find the Magical Key.", 0x0B, () => Kept("MagicKey"));
        Add("book", "Fire Hazard", "Find the Book of Magic.", 0x11, () => Kept("Book"));
        Add("silver", "Silver Lining", "Find the silver arrows.", 0x09, () => Kept("Silver"));
        Add("red_ring", "Seeing Red", "Get the Red Ring.", 0x13, () => Game.Items[Equipment.Armor].Level >= 2);
        Add("ring", "Feeling Blue", "Buy the Blue Ring.", 0x12, () => Game.Items[Equipment.Armor].Level >= 1);
        Add("shield", "Bigger Is Better", "Get the Magical Shield.", 0x1C, () => Game.Items[Equipment.Shield].Level >= 2);
        Add("bombs", "Room for More", "Buy room for more bombs from an old man.", 0x00, () => ctx.FileData.Get("MoreBombs", 0) > 0);
        Add("hearts", "Big Hearted", "Have eight hearts.", 0x1A, () => Game.Link.MaxHealth / 8, 8);
        Add("rupees", "Purse Strings", "Carry 255 rupees, all a purse could hold in 1986.", 0x18, () => Game.Link.Rupees, 255);

        // the land and its secrets
        Add("explore", "Wanderer", "Explore half of the overworld.", 0x17, () => Bits("LandSeen"), 64);
        Add("explore_all", "Mapmaker", "Explore every screen of the overworld.", 0x17, () => Bits("LandSeen"), 128);
        Add("secret", "What's This Doing Here?", "Uncover a hidden way.", 0x00, () => secrets.Uncovered >= 1);
        Add("secrets", "Leave No Bush Unburned", "Uncover 25 hidden ways.", 0x07, () => secrets.Uncovered, 25);
        Put("gift", "Between You and Me", "Find a Moblin who pays you to keep quiet.", 0, () => Kept("Gift") ? 1 : 0, _ => new ModImage(16, 16, rom.Person(17)));
        Add("gamble", "Beginner's Luck", "Win at the money making game.", 0x0F, () => Kept("Lucky"));
        Add("door", "Sorry About the Door", "Pay for a door you broke.", 0x19, () => Kept("PaidDoor"), true);
        Add("compass", "Every Last Corner", "Visit every room of a dungeon.", 0x16, () => dungeons.Values.Any(d => d.Rooms.All(d.WasIn)));

        // how it is done
        Add("fed", "The Way to His Heart", "Feed someone hungry.", 0x04, () => ctx.FileData.Has("D7Fed28"));
        Add("dark", "Let There Be Light", "Light up a dark dungeon room.", 0x06, () => Kept("Lit"));
        foreach (int level in dungeons.Keys.OrderBy(l => l))
        {
            int l = level;
            Put($"boss{l}", l switch { 7 => "Untouched, Again: Aquamentus", 8 => "Untouched: Four Heads", 9 => "Untouched: The King of Evil", _ => $"Untouched: {s_bosses[l]}" }, $"Beat {s_bosses[l]} in Level {l} without being hurt in the room.", 0, null, _ => SpriteSheets.Boss(rom, l));
        }
        Add("brink", "By a Thread", "Beat a dungeon's boss with one heart or less.", 0x22, null);
        Add("unarmed", "Who Needs a Sword?", "Win the piece of the Triforce in Level 1 without a sword.", 0x08, null, true);
        Add("classic_end", "The Whole Nine Yards", "Free Zelda in the NES look, screen by screen.", 0x03, null, true);
        Add("classic", "Like It's 1986", "Win a piece of the Triforce in the NES look, screen by screen.", 0x1B, null);
        Rest();
        ctx.Log($"{_all.Count} achievements");
    }

    private void Add(string id, string name, string what, int icon, Func<bool> done, bool hidden = false) => Put(id, name, what, 0, done == null ? null : () => done() ? 1 : 0, nes => Thing(icon, nes), hidden);
    private void Add(string id, string name, string what, int icon, Func<int> count, int goal) => Put(id, name, what, goal, count, nes => Thing(icon, nes));
    private void Put(string id, string name, string what, int goal, Func<int> now, Func<bool, ModImage> icon, bool hidden = false) =>
        _all.Add(new Feat(_ctx.Achievements.Add(id, name, what, goal, hidden), now, icon));

    private int Bits(string key) => _ctx.FileData.Get(key, "").Sum(c => System.Numerics.BitOperations.PopCount((uint)Convert.ToInt32(c.ToString(), 16)));

    /// <summary>Each frame.</summary>
    public void Update(bool nes)
    {
        if (_nes != nes && (int)Game.World.Module > 5)       // (some pictures come with the game's own, once it runs)
        {
            _nes = nes;
            foreach (var f in _all) try { f.Shown.Icon = f.Icon(nes); } catch (Exception e) { _ctx.LogWarning($"No icon for {f.Shown.Id}: {e.Message}"); }
        }
        if (++_clock % 10 != 0 || !Game.World.IsPlaying || !_isOurs() || !Game.Achievements.Enabled) return;
        foreach (var f in _all)
        {
            if (f.Now == null || f.Shown.IsUnlocked) continue;
            int now = f.Now();
            if (f.Shown.Goal > 0) f.Shown.Progress = Math.Max(f.Shown.Progress, now);
            else if (now > 0) f.Shown.Unlock();
        }
    }

    private void Tell(string id) { if (_isOurs() && _ctx.Achievements[id] is { } a) a.Unlock(); }

    /// <summary>A dungeon's boss is beaten.</summary>
    public void Beaten(int level, bool hurt)
    {
        if (!hurt) Tell("boss" + level);
        if (Game.Link.Health <= 8) Tell("brink");
    }

    /// <summary>A piece of the Triforce is won.</summary>
    public void Won(int level, bool classic)
    {
        if (level == 1 && Game.Items[Equipment.Sword].Level == 0) Tell("unarmed");
        if (classic) Tell("classic");
    }

    /// <summary>Zelda is free.</summary>
    public void Saved(bool classic) { if (classic) Tell("classic_end"); }

    // ---- Their pictures: from the player's own files

    private ModImage Thing(int id, bool nes) => _things.Item(id, nes) ?? new ModImage(16, 16, _rom.Item(id));

    // A piece of the Triforce with the level's number on it.
    private ModImage Numbered(int level, bool nes)
    {
        var px = new uint[24 * 24];
        var piece = Thing(0x1B, false);
        for (int y = 0; y < 24; y++) for (int x = 0; x < 24; x++) px[y * 24 + x] = piece.GetPixel(x * 16 / 24, y * 16 / 24);
        var digit = _rom.Letter(level);
        for (int ring = 1; ring >= 0; ring--)
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    if ((digit[y * 8 + x] & 0xFFFFFF) == 0) continue;
                    if (ring == 0) { px[(y + 12) * 24 + x + 8] = 0xFFFFFFFF; continue; }
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) px[(y + 12 + dy) * 24 + x + 8 + dx] = 0xFF101010;
                }
        return new ModImage(24, 24, px);
    }

    // ---- The other game's own set

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static Type Book => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Triforge.Engine.Achievements.AchievementBook")).FirstOrDefault(t => t != null);
    private static IEnumerable<object> Theirs() => ((System.Collections.IEnumerable)Book.GetProperty("All").GetValue(null)).Cast<object>().Where(a => (string)a.GetType().GetProperty("Source").GetValue(a) == "game");

    // The engine gives no way to say that its set is not for this quest: each of its questions is asked through ours first. A file of
    // the other game's own adventure earns them as ever.
    private void Rest()
    {
        try
        {
            int n = 0;
            foreach (var a in Theirs().ToArray())
            {
                n++;
                if (a.GetType().GetProperty("Condition", Any) is { } c && c.GetValue(a) is Func<bool> asks) c.SetValue(a, (Func<bool>)(() => !_isOurs() && asks()));
                foreach (string name in new[] { "Measure", "Tally" })
                    if (a.GetType().GetProperty(name, Any) is { } m && m.GetValue(a) is Func<int> counts) m.SetValue(a, (Func<int>)(() => _isOurs() ? 0 : counts()));
            }
            _ctx.Log($"Zelda 3's {n} achievements rest while this quest is played");
        }
        catch (Exception e) { _ctx.LogWarning("Zelda 3's achievements may still come up in this quest: " + e.Message); }
    }

    /// <summary>How many of the other game's this game file was given by mistake.</summary>
    public int Mistaken() => _isOurs() ? Game.Achievements.Original.Count(a => a.IsUnlocked) : 0;

    /// <summary>These are taken back.</summary>
    public string TakeBack()
    {
        try
        {
            int n = Mistaken();
            if (n == 0) return "There are none to take back.";
            foreach (var a in Theirs().ToArray()) a.GetType().GetMethod("Forget", Any).Invoke(a, null);
            Book.GetMethod("Save", Any, Type.EmptyTypes).Invoke(null, null);
            return $"{n} taken back.";
        }
        catch (Exception e) { _ctx.LogWarning("Zelda 3's achievements could not be taken back: " + e); return "It did not work. The log says why."; }
    }
}
