using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Engine.Rendering;
using Dustline.Game.AI;
using Dustline.Game.World;

namespace Dustline.Game.Combat;

/// <summary>Hand grenades and flashbangs: the player's, and those of guards who want somebody out from behind cover.</summary>
/// <remarks>Fuses, speeds and reach are those of <c>GameInRust/native/src/game.rs</c>.</remarks>
public sealed class Grenades
{
    public const int MostFrags = 4;
    public const int MostFlashes = 3;
    private const int MostInTheAir = 8;
    private const float Falls = 9.8f;
    private const float RadiusMeters = 0.04f;
    private const float FragFuse = 2.1f;
    private const float FlashFuse = 1.5f;
    private const float GuardFuse = 2.9f;
    private const float FlashReachMeters = 13f;
    private const float FlashSeenMeters = 16f;
    private const float DazzleFadesPerSecond = 0.34f;
    private const float ThrowEverySeconds = 0.8f;
    // Whoever stays this long in one place during a fight gets a grenade.
    private const float CampsSeconds = 11f;
    private const float CampsWithinMeters = 2.5f;
    private const float GuardsRestSeconds = 16f;
    private static readonly OutpostSession.Blast FragBlast = new(6.5f, 88f, 210f, 60f, 0.85f);

    private sealed class Thrown(DynamicModel frag, DynamicModel flash)
    {
        public DynamicModel Model => IsFlash ? flash : frag;
        public bool IsFlash;
        public bool IsLive;
        public Vector3 At;
        public Vector3 Speed;
        public float Fuse;
        public float Turn;
    }

    private readonly Thrown[] _thrown;
    private float _rest;
    private float _guardsRest;
    private float _camps;
    private Vector2 _camp;

    internal Grenades(int fragModel, int flashModel) => _thrown = [.. Enumerable.Range(0, MostInTheAir).Select(_ => new Thrown(
        new DynamicModel(fragModel, new Matrix4x4[1]) { RadiusMeters = 0.2f }, new DynamicModel(flashModel, new Matrix4x4[1]) { RadiusMeters = 0.2f }))];

    /// <summary>How many hand grenades the player has.</summary>
    public int Frags { get; private set; }

    /// <summary>How many flashbangs.</summary>
    public int Flashes { get; private set; }

    /// <summary>What is left of a flash in the player's eyes, from 0 to 1.</summary>
    public float Dazzle { get; private set; }

    /// <summary>How many of the player's have gone off, for the training.</summary>
    public int Used { get; private set; }

    internal IEnumerable<DynamicModel> Models => _thrown.Where(thrown => thrown.IsLive).Select(thrown => thrown.Model);

    /// <summary>The nearest live hand grenade, so that the HUD can warn of it.</summary>
    public Vector3? Nearest(Vector3 eye, float withinMeters)
    {
        Vector3? nearest = null;
        foreach (Thrown thrown in _thrown)
        {
            if (thrown.IsLive && !thrown.IsFlash && Vector3.Distance(thrown.At, eye) is float distance && distance < withinMeters)
            {
                (nearest, withinMeters) = (thrown.At, distance);
            }
        }

        return nearest;
    }

    internal void Reset()
    {
        (Frags, Flashes, Used) = (2, 1, 0);
        Dazzle = _rest = _camps = 0f;
        _guardsRest = GuardsRestSeconds;
        foreach (Thrown thrown in _thrown)
        {
            thrown.IsLive = false;
        }
    }

    internal void Add(int frags, int flashes) => (Frags, Flashes) = (Math.Min(MostFrags, Frags + frags), Math.Min(MostFlashes, Flashes + flashes));

    internal void Update(in MovementInputState input, float deltaSeconds, OutpostSession session)
    {
        Dazzle = MathF.Max(0f, Dazzle - (deltaSeconds * DazzleFadesPerSecond));
        _rest = MathF.Max(0f, _rest - deltaSeconds);
        PlayerCombat combat = session.Combat!;
        bool isFlash = input.FlashPressed;
        if ((input.GrenadePressed || isFlash) && _rest == 0f && session.Health.IsAlive && !combat.IsSwitching && !combat.Weapon.IsReloading && (isFlash ? Flashes : Frags) > 0)
        {
            (Frags, Flashes) = isFlash ? (Frags, Flashes - 1) : (Frags - 1, Flashes);
            _rest = ThrowEverySeconds;
            Vector3 ahead = Vector3.Transform(-Vector3.UnitZ, Matrix4x4.CreateRotationX(session.Player.PitchRadians) * Matrix4x4.CreateRotationY(-session.Player.YawRadians));
            combat.LowerForThrow();
            combat.Sounds.Play("pin", 0.7f);
            Launch(session, session.Squad!.PlayerEye + (ahead * 0.35f) - new Vector3(0f, 0.12f, 0f), (ahead * 14f) + new Vector3(0f, 3f, 0f), isFlash ? FlashFuse : FragFuse, isFlash);
            Used++;
        }

        FlushOut(deltaSeconds, session);
        bool hasGone = false;
        foreach (Thrown thrown in _thrown)
        {
            if (thrown.IsLive)
            {
                Fly(thrown, deltaSeconds, session);
                hasGone |= !thrown.IsLive;
            }
        }

        if (hasGone)
        {
            session.ShowPieces();
        }
    }

    private void Launch(OutpostSession session, Vector3 from, Vector3 speed, float fuse, bool isFlash)
    {
        if (Array.Find(_thrown, thrown => !thrown.IsLive) is Thrown next)
        {
            (next.IsLive, next.IsFlash, next.At, next.Speed, next.Fuse, next.Turn) = (true, isFlash, from, speed, fuse, 0f);
            Place(next);
            session.ShowPieces();
        }
    }

    private void Fly(Thrown thrown, float deltaSeconds, OutpostSession session)
    {
        thrown.Fuse -= deltaSeconds;
        thrown.Speed.Y -= Falls * deltaSeconds;
        Vector3 way = thrown.Speed * deltaSeconds;
        float length = way.Length();
        if (length > 1e-5f && session.Combat!.Targets.TraceScenery(thrown.At, way / length, length + RadiusMeters) is ShotTargets.Hit hit)
        {
            Vector3 normal = Vector3.Dot(hit.Normal, way) > 0f ? -hit.Normal : hit.Normal;
            thrown.At = hit.Point + (normal * (RadiusMeters + 0.005f));
            float against = -Vector3.Dot(thrown.Speed, normal);
            if (against > 1.2f)
            {
                session.Combat.Sounds.PlayAt(session.Combat.Sounds.Roll() < 0.5f ? "bounce0" : "bounce1", thrown.At, 0.5f, 7f);
            }

            // It jumps off with a third of what it hit with, and the ground holds the rest back.
            thrown.Speed = Vector3.Reflect(thrown.Speed, normal) * (against > 0.6f ? 0.42f : 0.9f);
            thrown.Speed -= normal * (Vector3.Dot(thrown.Speed, normal) * 0.25f);
        }
        else
        {
            thrown.At += way;
        }

        float ground = session.CollisionWorld.GroundHeight(new Vector2(thrown.At.X, thrown.At.Z)) + RadiusMeters;
        if (thrown.At.Y < ground)
        {
            thrown.At.Y = ground;
            thrown.Speed = new Vector3(thrown.Speed.X * 0.7f, MathF.Abs(thrown.Speed.Y) * 0.3f, thrown.Speed.Z * 0.7f);
        }

        thrown.Turn += thrown.Speed.Length() * deltaSeconds * 4f;
        Place(thrown);
        if (thrown.Fuse > 0f)
        {
            return;
        }

        thrown.IsLive = false;
        if (thrown.IsFlash)
        {
            Flash(thrown.At + new Vector3(0f, 0.3f, 0f), session);
        }
        else
        {
            session.BlowUp(thrown.At, FragBlast);
        }
    }

    private static void Place(Thrown thrown)
    {
        thrown.Model.Matrices[0] = Matrix4x4.CreateFromYawPitchRoll(thrown.Turn * 0.7f, thrown.Turn, 0.4f) * Matrix4x4.CreateTranslation(thrown.At);
        thrown.Model.Centre = thrown.At;
    }

    private void Flash(Vector3 at, OutpostSession session)
    {
        session.Combat!.Effects.Flashbang(at);
        session.Combat.Sounds.PlayAt("flash", at, 0.9f, 16f);
        session.Squad!.Hear(at, 26f);
        foreach (Guard guard in session.Squad.Guards)
        {
            Vector3 eyes = guard.Body.Feet + new Vector3(0f, 1.5f, 0f);
            float distance = Vector3.Distance(eyes, at);
            if (guard.Body.IsAlive && distance < FlashReachMeters && session.CollisionWorld.IsLineClear(at, eyes))
            {
                guard.Daze(5f * (1f - (distance / 18f)));
            }
        }

        Vector3 to = at - session.Squad.PlayerEye;
        if (to.Length() < FlashSeenMeters && session.CollisionWorld.IsLineClear(at, session.Squad.PlayerEye))
        {
            var flat = new Vector2(to.X, to.Z);
            float facing = MathF.Max(0f, Vector2.Dot(flat / MathF.Max(0.01f, flat.Length()), session.Player.Forward));
            Dazzle = MathF.Max(Dazzle, (1f - (to.Length() / 20f)) * (0.25f + (0.75f * facing)));
        }
    }

    /// <summary>Somebody who stays put in a fight gets a grenade sooner or later.</summary>
    private void FlushOut(float deltaSeconds, OutpostSession session)
    {
        _guardsRest = MathF.Max(0f, _guardsRest - deltaSeconds);
        _camps += deltaSeconds;
        if (Vector2.Distance(session.Player.Position, _camp) > CampsWithinMeters)
        {
            (_camp, _camps) = (session.Player.Position, 0f);
        }

        if (_camps < CampsSeconds || _guardsRest > 0f || !session.Health.IsAlive || session.Squad!.Difficulty.Sharpness <= 1f)
        {
            return;
        }

        foreach (Guard guard in session.Squad.Guards)
        {
            Vector3 from = guard.Body.Feet + new Vector3(0f, 1.7f, 0f);
            Vector3 to = session.Squad.PlayerEye - new Vector3(0f, 1.3f, 0f) - from;
            float distance = to.Length();
            if (!guard.Body.IsAlive || guard.Alert != GuardAlert.Fight || guard.IsDazed || distance is < 9f or > 28f)
            {
                continue;
            }

            const float seconds = 1.35f;
            Vector3 speed = (to / seconds) + new Vector3(0f, 0.5f * Falls * seconds, 0f);
            // Not against the wall they hide behind.
            if (session.Combat!.Targets.TraceScenery(from, Vector3.Normalize(speed), 3.5f) is null)
            {
                session.Combat.Sounds.PlayAt("say_frag0", from, 1f, 20f);
                Launch(session, from, speed, GuardFuse, isFlash: false);
                _guardsRest = GuardsRestSeconds;
                return;
            }
        }
    }
}
