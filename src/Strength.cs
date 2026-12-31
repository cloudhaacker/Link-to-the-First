using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// How hard everyone hits and is hit, by the first game's own rules: what each takes from Link, how much of it his rings keep off, how
/// many blows each stands and which weapons do nothing to it. The numbers are read in the player's file; the engine's own tables rest
/// while this quest is played.
/// </summary>
public static class Strength
{
    // What hits, as the first game counts them.
    [Flags] public enum By { Sword = 1, Boomerang = 2, Arrow = 4, Bomb = 8, Rod = 16, Fire = 32 }

    /// <summary>What Link and the others shoot, by the first game's numbers.</summary>
    public const int Rock = 0x53, Fireball = 0x55, BossFire = 0x56, SwordShot = 0x57, BlueMagic = 0x58, RedMagic = 0x59, Arrow = 0x5B, Boomerang = 0x5C;

    private static RomReader s_rom;
    private static readonly Dictionary<ModSpriteType, int> s_kinds = new();
    private static readonly HashSet<Sprite> s_split = new();
    private static Func<bool> s_here;
    private static bool s_on;
    private static int[] s_before;

    /// <summary>A sprite of the mod whose number depends on who sent it.</summary>
    public interface IShot { int KindOf(Sprite s); }

    public static void Of(ModSpriteType type, int kind) => s_kinds[type] = kind;

    /// <summary><paramref name="here"/>: Link is in this quest.</summary>
    public static void Begin(ModContext ctx, RomReader rom, Func<bool> here)
    {
        (s_rom, s_here) = (rom, here);
        Game.Events.Player.Damaging.Subscribe(e =>
        {
            // (a shot is gone as it strikes, and the hurt comes a moment later)
            int kind = !s_on || e.Amount <= 0 ? 0 : e.Attacker is { } s && KindOf(s) is > 0 and var known ? known : s_struck.Ago > 0 ? s_struck.Kind : 0;
            s_struck = default;
            if (kind <= 0) return;
            e.Amount = On(kind);
            if (e.Amount == 0) e.Cancel = true;
        });
        Game.Events.Sprites.Damaging.Subscribe(e =>
        {
            if (!s_on || KindOf(e.Sprite) is not (> 0 and < Rock and var kind) || Hit(e) is not { } hit) return;
            if ((Shrugs(kind) & hit.By) != 0) { e.Cancel = true; e.Sprite.PlaySound(SoundEffect.Tink); return; }
            e.Amount = hit.Much * 2;                                  // (as everyone's health is counted here: the first sword takes 2)
            // a blow that does not beat them makes two of them
            if (kind is not (0x12 or 0x13) || e.Amount >= e.Sprite.Health) return;
            s_split.Add(e.Sprite);
            e.Amount = e.Sprite.Health;
        });
    }

    private static (int Kind, int Ago) s_struck;
    /// <summary>A shot that is used up by what it hits: whether it has hit Link. His shield stops it if he faces it (and it is one that can be stopped).</summary>
    public static bool Strikes(Sprite shot)
    {
        int kind = KindOf(shot);
        if (!shot.CheckContactWithLink()) return false;
        s_struck = (kind, 4);
        return true;
    }

    /// <summary>Each frame: the engine's tables of what a weapon does are the mod's while Link is in this quest, and only then.</summary>
    public static void Update()
    {
        if (s_struck.Ago > 0) s_struck.Ago--;
        bool on = s_here?.Invoke() == true;
        if (on == s_on) return;
        s_on = on;
        var rules = Game.Items.Functions;
        if (!on) { rules.WeaponDamages = s_before; s_split.Clear(); return; }
        s_before = rules.WeaponDamages;
        // Every weapon must land for the numbers above to count: Zelda 3 has some that do nothing to some, or burn or change them at once.
        var all = new int[128];
        for (int i = 0; i < all.Length; i++)
        {
            int was = s_before is { } b && b[i] >= 0 ? b[i] : rules.OriginalWeaponDamage(i);
            all[i] = (i >> 3) is (>= 1 and <= 6) or 8 or 9 or 11 && was is 0 or >= 249 ? 2 : was;
        }
        rules.WeaponDamages = all;
    }

    /// <summary>It was hit but not beaten, and falls in two. Asked once.</summary>
    public static bool FellInTwo(Sprite s) => s_split.Remove(s);

    /// <summary>What Link loses to it, in eighths of a heart: a ring halves it, the red one again.</summary>
    public static int On(int kind) => s_rom.HurtOf(kind) * 4 >> Math.Clamp(Game.Items[Equipment.Armor].Level, 0, 2);

    /// <summary>Link is hurt by someone whose touch the engine does not see: not on top of another hit, nor while he still blinks from one.</summary>
    public static void Touch(int kind)
    {
        if (Game.Link.Blinking == 0 && Game.Memory.link_auxiliary_state == 0 && Game.Memory.link_give_damage == 0) Game.Link.Damage(Math.Max(1, On(kind)));
    }

    /// <summary>The rod's magic, or a fire of it, on someone: false if it does nothing to him.</summary>
    public static bool Rod(Sprite foe)
    {
        if ((Shrugs(KindOf(foe)) & By.Rod) != 0) { foe.PlaySound(SoundEffect.Tink); return false; }
        s_rod = foe.Slot;
        return true;
    }
    private static int s_rod = -1;

    private static (By By, int Much)? Hit(DamageArgs e)
    {
        if (s_rod == e.Sprite.Slot) { s_rod = -1; return (By.Rod, 2); }
        if (e.BySword)
        {
            int blow = 1 << Math.Clamp(Game.Items[Equipment.Sword].Level, 1, 3) - 1;
            return (By.Sword, Game.Link.State == LinkState.SpinAttacking ? blow * 2 : blow);      // (Zelda 3's own: twice)
        }
        return e.Weapon switch
        {
            Weapon.Arrow => (By.Arrow, 2), Weapon.SilverArrow => (By.Arrow, 4), Weapon.Bomb => (By.Bomb, 4), Weapon.FireRod => (By.Fire, 1), _ => null
        };
    }

    // Who does not mind what (the first game sets it as each appears).
    private static By Shrugs(int kind) => kind switch
    {
        0x0B or 0x0C or 0x23 or 0x24 => ~(By.Sword | By.Bomb),
        0x16 or >= 0x42 and <= 0x46 or 0x47 or 0x48 or 0x25 or 0x26 => ~By.Sword,
        0x3C or 0x3D => By.Boomerang | By.Fire,
        0x3E => ~(By.Sword | By.Arrow),
        _ => 0
    };

    /// <summary>The first game's number of someone (0: not from there).</summary>
    public static int KindOf(Sprite s)
    {
        if (s == null) return 0;
        if (s.ModType is { } type) return type is IShot shot ? shot.KindOf(s) : s_kinds.GetValueOrDefault(type);
        var id = s.GameType;
        if (id == SpriteId.FireballZora) return Hazards.IsFire(s) ? Fireball : 0x11;
        if (Classic.Kinds.TryGetValue(s.Slot, out int k) && (Enemies.For(k) ?? DungeonSprites.GameOwn(k)) == id) return k;
        return Usual(id);
    }

    /// <summary>Whom one of the engine's own stands for, where nothing else says it.</summary>
    public static int Usual(SpriteId id) => id switch
    {
        SpriteId.OctorokRock => Rock, SpriteId.Arrow => Arrow, SpriteId.ArmosStatue => 0x1E, SpriteId.Poe => 0x22, SpriteId.Octorok => 0x07, SpriteId.Moblin => 0x04,
        SpriteId.Lynel => 0x02, SpriteId.Tektite => 0x0E, SpriteId.Leever => 0x10, SpriteId.Ropa => 0x1A, SpriteId.Blob => 0x15, SpriteId.Keese => 0x1B,
        SpriteId.Rope => 0x28, SpriteId.Stalfos => 0x2A, SpriteId.Gibdo => 0x30, SpriteId.MiniMoldorm => 0x41, SpriteId.BlueZazak => SwordShot, SpriteId.Boulder => 0x20, _ => 0
    };

    /// <summary>One of the engine's own, once it has set him up: as strong as in the first game.</summary>
    public static void Set(Sprite s, int kind)
    {
        if (kind is <= 0 or >= Rock || !s.IsAlive) return;
        s.Health = s_rom.BlowsFor(kind) * 2;
        s.ContactDamage = 1;                                          // (any at all: how much is said above)
    }

    /// <summary>The boomerang only stops the others for a while; those with no strength at all it beats.</summary>
    public static bool IsFrail(int kind) => s_rom.HasNoHealth(kind);
}
