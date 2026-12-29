namespace LinkToTheFirst;

/// <summary>Which enemies the player's file puts on each screen, and where.</summary>
public sealed partial class RomReader
{
    private const int EnemyLists = 0x1473F, EnemyBank = 0x14000, Places = 0x1464E, PlaceCount = 9, Health = 0x1FB4E, Counts = Info + 0x24, FirstList = 0x62, Hurts = 0x72BA, Rope = 0x28, RopeSecond = 4;

    /// <summary>A screen's enemies, by the file's own numbers.</summary>
    public int[] EnemiesOf(int screen)
    {
        int c = _rom[Attributes + 0x100 + screen], kind = c & 0x3F | (_rom[Attributes + 0x180 + screen] & 0x80) >> 1;
        if (kind == 0) return Array.Empty<int>();
        int count = kind is >= 0x32 and < FirstList ? 1 : _rom[Counts + (c >> 6)];
        if (kind < FirstList) return Enumerable.Repeat(kind, count).ToArray();
        int t = EnemyLists + (kind - FirstList) * 2, at = EnemyBank + (_rom[t] | _rom[t + 1] << 8) - 0x8000;
        return Enumerable.Range(0, count).Select(i => (int)_rom[at + i]).ToArray();
    }

    /// <summary>How many blows of the first sword an enemy takes.</summary>
    public int BlowsFor(int enemy)
    {
        int pair = _rom[Health + enemy / 2];
        if (enemy == Rope && Quest == 2) return RopeSecond;
        return Math.Max(1, enemy % 2 == 0 ? pair >> 4 : pair & 15);
    }

    /// <summary>Not even one: whatever touches it beats it, the boomerang too.</summary>
    public bool HasNoHealth(int enemy) => (enemy % 2 == 0 ? _rom[Health + enemy / 2] >> 4 : _rom[Health + enemy / 2] & 15) == 0;

    /// <summary>What an enemy, or what it shoots, takes from Link by its touch, in halves of a heart.</summary>
    public int HurtOf(int enemy)
    {
        int b = _rom[Hurts + enemy];
        return (b & 15) * 2 + (b >> 7);
    }

    /// <summary>Where a screen's enemies stand (16-pixel tiles), only on free ground.</summary>
    public IEnumerable<(int X, int Y)> PlacesOn(int screen, byte[] map)
    {
        // The file has a list for each way Link may come from: the world has its enemies there beforehand, so each screen keeps one.
        int list = Places + screen % 4 * PlaceCount;
        for (int i = 0; i < PlaceCount; i++)
        {
            int p = _rom[list + (i + screen) % PlaceCount], x = p & 15, y = (p >> 4) - 3;
            if (y is < 0 or > 10) continue;
            bool free = true;
            for (int k = 0; k < 4; k++)
            {
                byte tile = map[(y * 2 + k / 2) * TilesW + x * 2 + k % 2];
                free &= !IsSolid(tile) && !IsWayIn(tile);
            }
            if (free) yield return (x, y);
        }
    }
}
