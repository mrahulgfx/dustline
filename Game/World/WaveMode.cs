using Dustline.Game.Configuration;
using System.Numerics;
using Dustline.Game.AI;

namespace Dustline.Game.World;

/// <summary>Holding the outpost against wave after wave: when each comes, how many there are and where they start.</summary>
/// <remarks>Ported from <c>game.rs</c> and <c>spawn_wave</c> in <c>GameInRust/native/src/soldier.rs</c>, numbers included.</remarks>
public sealed class WaveMode
{
    /// <summary>Seconds a banner stays.</summary>
    public const float BannerSeconds = 2.2f;

    private const float FirstAfterSeconds = 0.8f;
    private const float NextAfterSeconds = 4f;
    // The last one gets to fall before the result covers the picture.
    private const float WonAfterSeconds = 1.5f;
    private const int MostAtOnce = 9;
    private const float NearestMeters = 13f;
    private const float NearMeters = 17f;
    private const float RoomMeters = 1.5f;
    private const int GrowsAfterWave = 4;
    private const float SeenCountsMeters = 20f;

    private static readonly Vector2[] Places =
    [
        new(-2f, 0f), new(5f, -9f), new(-11f, 4f), new(16f, 3f), new(-17f, -14f), new(9f, 15f), new(0f, 14f), new(-6f, -5f),
        new(14f, -17f), new(-12f, 18f), new(19f, -17f), new(-19f, 19f), new(20f, 20f), new(-20f, -19f), new(23f, -8f),
        new(1f, -14f), new(-24f, 8f), new(22f, 23f), new(-23f, -12f), new(12f, 19f), new(25f, -22f), new(-22f, 19f)
    ];

    private readonly OutpostSession _session;
    private readonly GuardSquad _squad;
    private readonly Difficulty _start;
    private float _wonSeconds;

    internal WaveMode(OutpostSession session, GuardSquad squad, int waves)
    {
        _session = session;
        _squad = squad;
        _start = squad.Difficulty;
        Waves = waves;
        UntilNext = FirstAfterSeconds;
    }

    /// <summary>The wave under way, from 1. 0 before the first.</summary>
    public int Wave { get; private set; }

    /// <summary>How many have to be beaten.</summary>
    public int Waves { get; }

    /// <summary>Seconds until the next wave, or 0 while one is fought.</summary>
    public float UntilNext { get; private set; }

    /// <summary>Whether it goes on until the player falls.</summary>
    public bool IsEndless => Waves == int.MaxValue;

    /// <summary>Attackers still standing.</summary>
    public int Alive { get; private set; }

    /// <summary>The last wave is beaten.</summary>
    public bool IsWon => _wonSeconds >= WonAfterSeconds;

    /// <summary>What is written large across the picture, the line below it, and how long it still stays.</summary>
    public (string Title, string Line, float SecondsLeft) Banner { get; private set; } = ("", "", 0f);

    /// <summary>How many attack in a wave.</summary>
    public static int CountFor(int wave) => Math.Min((wave * 2) + 1, MostAtOnce);

    internal void Update(float deltaSeconds)
    {
        Banner = Banner with { SecondsLeft = MathF.Max(0f, Banner.SecondsLeft - deltaSeconds) };
        if (UntilNext > 0f)
        {
            UntilNext = MathF.Max(0f, UntilNext - deltaSeconds);
            if (UntilNext == 0f)
            {
                Begin();
            }

            return;
        }

        int before = Alive;
        Alive = 0;
        foreach (Guard guard in _squad.Guards)
        {
            Alive += guard.Body.IsAlive ? 1 : 0;
        }

        if (Alive > 0)
        {
            return;
        }

        if (Wave >= Waves)
        {
            _wonSeconds += deltaSeconds;
        }
        else if (before > 0)
        {
            UntilNext = NextAfterSeconds;
            Banner = ("WAVE CLEARED", "SUPPLY CRATES REFILLED NEXT WAVE", BannerSeconds);
        }
    }

    private void Begin()
    {
        if (Wave > 0)
        {
            // Rounds come for the gun in hand.
            _session.Combat!.Weapon.AddReserve(_session.Combat.Weapon.Definition.ResupplyRounds);
            _session.Refill();
        }

        Wave++;
        if (Wave > GrowsAfterWave)
        {
            // From here on there are no more of them at once, so each gets better.
            float more = 1f + (MathF.Min(Wave - GrowsAfterWave, 20) * 0.04f);
            _squad.Difficulty = _start with { Sharpness = _start.Sharpness * more, Damage = _start.Damage * more };
        }

        Alive = 0;
        foreach (Vector2 place in ChoosePlaces(_squad, _session.Player.Position, Math.Min(CountFor(Wave), _squad.Guards.Length)))
        {
            _squad.Guards[Alive].Hunt(_squad, place, _squad.Roll() * MathF.Tau);
            Alive++;
        }

        _session.RefreshModels();
        Banner = ($"WAVE {Wave:00}", $"{Alive} HOSTILES INBOUND", BannerSeconds);
    }

    /// <summary>They come from out of sight and not from close by, as long as there are such places.</summary>
    /// <param name="squad">Who comes.</param>
    /// <param name="player">Where the player stands.</param>
    /// <param name="count">How many places are needed.</param>
    /// <param name="ownPlaces">Where they come from on this map, or null for the outpost.</param>
    /// <param name="isTaken">Whether some of them may already stand in the outpost and need room.</param>
    internal static Vector2[] ChoosePlaces(GuardSquad squad, Vector2 player, int count, bool isTaken = false, IReadOnlyCollection<Vector2>? ownPlaces = null)
    {
        bool IsSeen(Vector2 place)
        {
            var head = new Vector3(place.X, squad.World.GroundHeight(place) + 1.5f, place.Y);
            return Vector2.Distance(place, player) < NearMeters || squad.World.IsLineClear(head, squad.PlayerEye);
        }

        bool IsFree(Vector2 place) => !isTaken || !squad.Guards.Any(guard => guard.Body.IsAlive && Vector2.Distance(guard.Body.Position, place) < RoomMeters);
        if (ownPlaces is not null)
        {
            // A map may be far wider than the outpost: the near ones that are out of sight first, then the rest by their distance.
            return [.. ownPlaces.Where(place => Vector2.Distance(place, player) > NearestMeters && IsFree(place))
                .OrderBy(place => Vector2.Distance(place, player) + (IsSeen(place) ? SeenCountsMeters : 0f)).Take(count)];
        }

        return [.. Places.Select(squad.Grid.FindFree).Where(place => Vector2.Distance(place, player) > NearestMeters && IsFree(place)).OrderBy(IsSeen).Take(count)];
    }
}
