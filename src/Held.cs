using System.Text.Json.Serialization;
using Triforge.Api;

namespace LinkToTheFirst;

/// <summary>
/// Other sprites one of the mod's holds on to (its heads, what it threw). The engine writes what a sprite knows into each saved state:
/// the sprites themselves cannot be written down, their places can, and they are looked up again after it is loaded.
/// </summary>
public sealed class Held
{
    private Sprite[] _of;
    private int[] _places;

    /// <summary>Where they are (-1: gone), as it is written down.</summary>
    public int[] Places
    {
        get => _places ?? (_of == null ? null : Array.ConvertAll(_of, s => s is { Exists: true } ? s.Slot : -1));
        set => _places = value;
    }

    [JsonIgnore] public Sprite[] Of
    {
        get
        {
            if (_places == null) return _of;
            var all = Game.Actors.Sprites.ToArray();             // (not while the state is read: not all are there yet)
            _of = Array.ConvertAll(_places, n => n < 0 ? null : all.FirstOrDefault(s => s.Slot == n));
            _places = null;
            return _of;
        }
        set => (_of, _places) = (value, null);
    }
}
