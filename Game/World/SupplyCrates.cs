using System.Numerics;
using Dustline.Engine.Rendering;
using Dustline.Game.Combat;

namespace Dustline.Game.World;

/// <summary>Crates with a gun, rounds, grenades and bandages. A medical bag on the lid shows that one is still full.</summary>
public sealed class SupplyCrates
{
    public const float ReachMeters = 2f;
    public const float TrayMeters = 0.1f;
    private const float TellsSeconds = 3.5f;

    private readonly (Vector2 Place, DynamicModel Bag)[] _crates;
    private readonly bool[] _isOpen;
    private float _tells;
    private string _found = "";

    internal SupplyCrates((Vector2 Place, DynamicModel Bag)[] crates)
    {
        _crates = crates;
        _isOpen = new bool[crates.Length];
        _full = new Vector2[crates.Length];
        Count();
    }

    /// <summary>What the player can do or has just found, or nothing.</summary>
    public string Note { get; private set; } = "";

    /// <summary>How many have been opened since the start, for the training.</summary>
    public int Opened { get; private set; }

    /// <summary>Where the full ones stand.</summary>
    public ReadOnlySpan<Vector2> Full => _full.AsSpan(0, _count);

    private readonly Vector2[] _full;
    private int _count;

    private void Count()
    {
        _count = 0;
        for (int i = 0; i < _crates.Length; i++)
        {
            if (!_isOpen[i])
            {
                _full[_count++] = _crates[i].Place;
            }
        }
    }

    internal IEnumerable<DynamicModel> Models => _crates.Where((_, i) => !_isOpen[i]).Select(crate => crate.Bag);

    internal void Reset()
    {
        Opened = 0;
        _tells = 0f;
        Note = "";
        Fill();
    }

    /// <summary>All are full again, as between two waves.</summary>
    internal void Fill()
    {
        _isOpen.AsSpan().Clear();
        Count();
    }

    internal void Update(bool isUsed, float deltaSeconds, OutpostSession session, Grenades grenades)
    {
        _tells = MathF.Max(0f, _tells - deltaSeconds);
        Note = _tells > 0f ? _found : "";
        if (session.Raid is { Prompt.Length: > 0 } or { Work: not null } || !session.Health.IsAlive)
        {
            return;
        }

        for (int i = 0; i < _crates.Length; i++)
        {
            if (_isOpen[i] || Vector2.Distance(_crates[i].Place, session.Player.Position) > ReachMeters)
            {
                continue;
            }

            Note = "PRESS E TO OPEN THE CRATE";
            if (isUsed)
            {
                _isOpen[i] = true;
                Count();
                Opened++;
                grenades.Add(2, 1);
                session.Health.Reset();
                _found = session.Combat!.Resupply() is string gun ? $"{gun}, ROUNDS AND GRENADES" : "ROUNDS AND GRENADES";
                _tells = TellsSeconds;
                Note = _found;
                session.Combat.Sounds.Play("cover", 0.7f);
                session.Combat.Sounds.Play("mag_in", 0.6f);
                session.ShowPieces();
            }

            return;
        }
    }
}
