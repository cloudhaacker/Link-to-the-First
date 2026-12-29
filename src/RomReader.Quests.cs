namespace LinkToTheFirst;

/// <summary>
/// The second quest, which the player's file holds beside the first: other dungeons, and a few screens of the land. The game writes it
/// over the first one's as it loads a level; the same is done here, once, on a copy, so everything else reads either quest the same way.
/// </summary>
public sealed partial class RomReader
{
    // (two bytes for each level, its pointer; one for each, its length; the land's: screens, then what they get)
    private const int DungeonRoomsSecond = 0x18D00, LevelPatches = 0x183A2, LevelPatchLengths = 0x183B5, LandPatches = 0x1815F, LandPatchCount = 8, PatchedInfo = 0x29;
    // (the rest of the land's are in the game's code, one after the other: "load a number, store it there")
    private const int LandCode = 0x1813B, LoadNumber = 0xA9, StoreThere = 0x8D, AttributesInMemory = 0x687E;

    private byte[] _second;
    /// <summary>1 or 2: whose maps are read. What was changed on the land while playing is forgotten.</summary>
    public int Quest
    {
        get => _quest;
        set
        {
            if (value == _quest) return;
            _quest = value;
            _rom = value == 2 ? _second ??= Second() : _given;
            _changes.Clear();
            Array.Clear(_squaresNow);
        }
    }
    private int _quest = 1;

    /// <summary>The screens where the recorder uncovers stairs: the list's first is the first quest's, the others the second's.</summary>
    public IReadOnlyList<int> RecorderScreens => Quest == 1 ? _given[RecorderList..(RecorderList + 1)].Select(b => (int)b).ToArray()
        : _given[(RecorderList + 1)..(RecorderList + RecorderCount)].Select(b => (int)b).ToArray();
    /// <summary>Where they come out, on any of them (the game's code has it).</summary>
    public (int X, int Y) RecorderStairs => (_given[0x1FF2A] >> 4, (_given[0x1FF2E] >> 4) - 4);
    private const int RecorderList = 0x1EF66, RecorderCount = 11;

    private byte[] Second()
    {
        var rom = (byte[])_given.Clone();
        // all the rooms: two blocks, as the first one's
        Array.Copy(_given, DungeonRoomsSecond, rom, DungeonRooms, Info - DungeonRoomsSecond);
        for (int level = 1; level <= 9; level++)
        {
            int from = 0x18000 + (_given[LevelPatches + 2 * level] | _given[LevelPatches + 2 * level + 1] << 8) - 0x8000;
            Array.Copy(_given, from, rom, InfoOf(level) + PatchedInfo, _given[LevelPatchLengths + level] + 1);
        }
        for (int i = 0; i < LandPatchCount; i++) rom[Attributes + 0x80 + _given[LandPatches + i]] = _given[LandPatches + LandPatchCount + i];
        for (int at = LandCode; _given[at] == LoadNumber && _given[at + 2] == StoreThere; at += 5)
            rom[Attributes + (_given[at + 3] | _given[at + 4] << 8) - AttributesInMemory] = _given[at + 1];
        return rom;
    }

    /// <summary>The screens of the land that differ between the quests.</summary>
    public IEnumerable<int> ScreensThatDiffer()
    {
        var other = _second ??= Second();
        return Enumerable.Range(0, 128).Where(s => Enumerable.Range(0, 6).Any(k => _given[Attributes + k * 0x80 + s] != other[Attributes + k * 0x80 + s]));
    }
}
