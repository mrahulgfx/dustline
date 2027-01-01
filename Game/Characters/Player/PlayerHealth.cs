using System.Numerics;

namespace Dustline.Game.Characters.Player;

/// <summary>What the player can take, and where the last hits came from.</summary>
/// <remarks>The numbers follow <c>GameInRust/native/src/game.rs</c>.</remarks>
public sealed class PlayerHealth
{
    public const float Full = 100f;
    private const float RecoversAfterSeconds = 4f;
    private const float RecoveryPerSecond = 14f;
    private const float WoundShowsSeconds = 1f;

    /// <summary>A hit that is still shown: where it came from, and how strongly it shows, from 1 down to 0.</summary>
    public readonly record struct Wound(Vector3 From, float Strength);

    private readonly Wound[] _wounds = new Wound[3];
    private int _nextWound;
    private float _heals = Full;

    public float Health { get; private set; } = Full;

    public bool IsAlive => Health > 0f;

    public float SecondsSinceHurt { get; private set; } = float.MaxValue;

    public ReadOnlySpan<Wound> Wounds => _wounds;

    public void Hurt(float damage, Vector3 from)
    {
        Health = MathF.Max(0f, Health - damage);
        SecondsSinceHurt = 0f;
        // Only up to the next quarter. For the rest it takes the bandages of a supply crate.
        _heals = MathF.Min(_heals, MathF.Ceiling(Health / (Full / 4f)) * (Full / 4f));
        _wounds[_nextWound] = new Wound(from, 1f);
        _nextWound = (_nextWound + 1) % _wounds.Length;
    }

    public void Update(float deltaSeconds)
    {
        SecondsSinceHurt += deltaSeconds;
        if (IsAlive && SecondsSinceHurt > RecoversAfterSeconds)
        {
            Health = MathF.Min(_heals, Health + (RecoveryPerSecond * deltaSeconds));
        }

        foreach (ref Wound wound in _wounds.AsSpan())
        {
            wound = wound with { Strength = MathF.Max(0f, wound.Strength - (deltaSeconds / WoundShowsSeconds)) };
        }
    }

    public void Reset()
    {
        Health = _heals = Full;
        SecondsSinceHurt = float.MaxValue;
        Array.Clear(_wounds);
    }
}
