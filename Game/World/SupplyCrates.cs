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
    private const float TeachesSeconds = 12f;

    /// <summary>One of them.</summary>
    /// <param name="Place">Where it stands.</param>
    /// <param name="Bag">Shows that it is still full.</param>
    /// <param name="Slot">Which gun of the rack lies in it.</param>
    /// <param name="Gun">What is drawn of that gun, until the player has it.</param>
    /// <param name="HasSilencer">Whether the silencer for the first gun lies in it too.</param>
    internal sealed record Crate(Vector2 Place, DynamicModel Bag, int Slot, DynamicModel[] Gun, bool HasSilencer);

    private readonly Crate[] _crates;
    private readonly bool[] _isOpen;
    private PlayerCombat? _combat;
    private static readonly string?[] Prompts = new string?[16];
    private float _tells;
    private float _teaches;
    private string _found = "";

    internal SupplyCrates(Crate[] crates)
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

    internal IEnumerable<DynamicModel> Models => _crates.Where((_, i) => !_isOpen[i])
        .SelectMany(crate => _combat?.Owns(crate.Slot) == true ? [crate.Bag] : (IEnumerable<DynamicModel>)[crate.Bag, .. crate.Gun]);

    internal void Reset()
    {
        Opened = 0;
        _tells = _teaches = 0f;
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
        _combat = session.Combat!;
        _tells = MathF.Max(0f, _tells - deltaSeconds);
        Note = _tells > 0f ? _found : "";
        if (_tells == 0f && _teaches > 0f && _combat.TakesSilencer)
        {
            _teaches = _combat.Weapon.IsSilenced ? 0f : _teaches - deltaSeconds;
            Note = "PRESS T TO ATTACH THE SILENCER";
        }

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

            Crate crate = _crates[i];
            bool isNew = crate.Slot < _combat.GunCount && !_combat.Owns(crate.Slot);
            Note = isNew ? Prompts[crate.Slot] ??= $"PRESS E TO TAKE THE {_combat.GunAt(crate.Slot).Definition.Label}" : "PRESS E TO OPEN THE CRATE";
            if (isUsed)
            {
                _isOpen[i] = true;
                Count();
                Opened++;
                grenades.Add(2, 1);
                session.Health.Reset();
                string gun = isNew ? _combat.GunAt(crate.Slot).Definition.Label + ", " : "";
                string silencer = "";
                if (crate.HasSilencer && !_combat.HasSilencer)
                {
                    silencer = "SILENCER, ";
                    _teaches = TeachesSeconds;
                }

                _combat.Resupply(crate.Slot, crate.HasSilencer);
                _found = $"{gun}{silencer}ROUNDS AND GRENADES";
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
