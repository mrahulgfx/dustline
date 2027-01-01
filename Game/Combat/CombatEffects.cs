using System.Numerics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Game.Characters.Player;

namespace Dustline.Game.Combat;

/// <summary>
/// The flashes, smoke, sparks, tracers and holes that shots leave. A fixed number of particles is reused, oldest
/// first, so a long fight allocates nothing.
/// </summary>
/// <remarks>Sizes, colours and lifetimes follow <c>GameInRust/native/src/fx.rs</c>.</remarks>
public sealed class CombatEffects
{
    // Enough for several drums that burst at once.
    private const int MaxParticles = 640;
    private const int MaxHoles = 96;
    private const int CrosshairBars = 4;
    // Three marks for where hits came from, the red edges and the dark.
    private const int OverlaySprites = 5;
    private const float WidescreenAspect = 16f / 9f;
    private const float LowHealth = 40f;
    private static readonly Vector3 Blooded = new(0.3f, 0.006f, 0.003f);
    private static readonly Vector3 WoundMark = new(1f, 0.07f, 0.024f);
    private const float TracerMetersPerSecond = 280f;
    private const float TracerHalfLength = 1.1f;

    private struct Particle
    {
        public EffectKind Kind;
        public Vector3 Position;
        public Vector3 Velocity;
        public Vector4 Color;
        public float Size;
        public float Growth;
        public float Gravity;
        public float Life;
        public float Span;
        public float Seed;
        /// <summary>Half the length of a streak in meters. 0 faces the viewer instead.</summary>
        public float Length;
    }

    private readonly Particle[] _particles = new Particle[MaxParticles];
    private readonly EffectSprite[] _holes = new EffectSprite[MaxHoles];
    /// <summary>What falls from the sky here, or null.</summary>
    internal Weather? WeatherHere { get; set; }

    private readonly EffectSprite[] _sprites = new EffectSprite[MaxParticles + MaxHoles + CrosshairBars + OverlaySprites + Weather.Most];
    private readonly Random _dice = new(11);
    private int _nextParticle;
    private int _nextHole;
    private float _seconds;

    /// <summary>What to draw, as of the last <see cref="Build"/>.</summary>
    public ArraySegment<EffectSprite> Sprites { get; private set; }

    /// <summary>Forgets everything that is flying or has left a mark.</summary>
    public void Clear()
    {
        Array.Clear(_particles);
        Array.Clear(_holes);
    }

    public void Update(float deltaSeconds)
    {
        _seconds += deltaSeconds;
        foreach (ref Particle particle in _particles.AsSpan())
        {
            if (particle.Life <= 0f)
            {
                continue;
            }

            particle.Life -= deltaSeconds;
            particle.Velocity.Y -= particle.Gravity * deltaSeconds;
            particle.Position += particle.Velocity * deltaSeconds;
            particle.Size += particle.Growth * deltaSeconds;
        }
    }

    /// <param name="muzzle">Where it is.</param>
    /// <param name="forward">The way of the shot.</param>
    /// <param name="part">Its size against that of a rifle.</param>
    public void MuzzleFlash(Vector3 muzzle, Vector3 forward, float part = 1f)
    {
        // Half of the approved size of 0.4 units, which are 0.48 m each.
        float size = 0.096f * part;
        Add(new Particle { Kind = EffectKind.Flash, Position = muzzle, Color = new(3f, 1.9f, 0.8f, 1f), Size = size * (0.75f + (Roll() * 0.5f)), Span = 0.045f });
        Add(new Particle { Kind = EffectKind.Glow, Position = muzzle, Color = new(1f, 0.5f, 0.17f, 1f), Size = size * 1.15f, Span = 0.045f });
        Add(new Particle
        {
            Kind = EffectKind.Smoke, Position = muzzle, Velocity = (forward * 0.6f) + (Vector3.UnitY * 0.35f),
            Color = new(0.55f, 0.5f, 0.43f, 0.2f), Size = 0.03f, Growth = 0.25f, Span = 0.8f
        });
    }

    public void Tracer(Vector3 from, Vector3 to)
    {
        float distance = Vector3.Distance(from, to);
        if (distance < 2.5f)
        {
            return;
        }

        Vector3 direction = (to - from) / distance;
        Add(new Particle
        {
            Kind = EffectKind.Streak, Position = from + (direction * TracerHalfLength), Velocity = direction * TracerMetersPerSecond,
            Color = new(2.4f, 1.5f, 0.6f, 1f), Size = 0.012f, Length = TracerHalfLength, Span = (distance - TracerHalfLength) / TracerMetersPerSecond
        });
    }

    public void Impact(Vector3 point, Vector3 normal, SurfaceKind surface)
    {
        Vector3 at = point + (normal * 0.03f);
        for (int i = 0; i < (surface == SurfaceKind.Metal ? 10 : 3); i++)
        {
            Add(new Particle
            {
                Kind = EffectKind.Streak, Position = at, Velocity = (Scatter() * 5f) + (normal * (4f + (Roll() * 4f))), Gravity = 9.8f,
                Color = new(3f, 1.7f, 0.6f, 1f), Size = 0.004f, Length = 0.05f, Span = 0.1f + (Roll() * 0.25f)
            });
        }

        Vector4 dust = surface == SurfaceKind.Earth ? new(0.42f, 0.31f, 0.2f, 0.75f) : new(0.4f, 0.37f, 0.32f, 0.65f);
        for (int i = 0; i < (surface == SurfaceKind.Metal ? 2 : 5); i++)
        {
            Add(new Particle
            {
                Kind = EffectKind.Smoke, Position = at, Velocity = (normal * (0.5f + (Roll() * 1.4f))) + (Scatter() * 0.7f),
                Color = dust, Size = 0.06f, Growth = 0.45f, Span = 0.45f + (Roll() * 0.6f)
            });
        }

        AddHole(point, normal);
    }

    /// <summary>An explosion on the ground: a flash, fire, black smoke, dust that runs out along the ground, and sparks.</summary>
    public void Blast(Vector3 ground)
    {
        Vector3 at = ground + new Vector3(0f, 0.5f, 0f);
        Add(new Particle { Kind = EffectKind.Glow, Position = at + Vector3.UnitY, Color = new(3f, 1.8f, 0.7f, 1f), Size = 3f, Growth = 7f, Span = 0.25f });
        for (int i = 0; i < 16; i++)
        {
            Add(new Particle
            {
                Kind = EffectKind.Glow, Position = at, Velocity = (Scatter() * 7f) + (Vector3.UnitY * 2.6f),
                Color = i % 2 == 0 ? new(2.6f, 0.75f, 0.14f, 1f) : new(3f, 1.4f, 0.32f, 1f), Size = 0.8f, Growth = 2.5f, Span = 0.45f + (Roll() * 0.3f)
            });
        }

        for (int i = 0; i < 18; i++)
        {
            float tone = i % 3 == 0 ? 0.17f : 0.07f;
            Add(new Particle
            {
                Kind = EffectKind.Smoke, Position = at, Velocity = (Scatter() * 3.4f) + (Vector3.UnitY * 1.6f),
                Color = new(tone, tone * 0.88f, tone * 0.75f, 0.85f), Size = 0.95f, Growth = 1.1f, Span = 2.4f + (Roll() * 1.4f)
            });
        }

        for (int i = 0; i < 14; i++)
        {
            Vector3 way = Scatter() * 13f;
            way.Y = 0.4f;
            Add(new Particle { Kind = EffectKind.Smoke, Position = at, Velocity = way, Color = new(0.42f, 0.31f, 0.2f, 0.6f), Size = 0.3f, Growth = 1.7f, Span = 0.9f });
        }

        for (int i = 0; i < 26; i++)
        {
            Add(new Particle
            {
                Kind = EffectKind.Streak, Position = at, Velocity = (Scatter() * 14f) + (Vector3.UnitY * 7f), Gravity = 9.8f,
                Color = new(3f, 1.7f, 0.6f, 1f), Size = 0.012f, Length = 0.12f, Span = 0.4f + (Roll() * 0.7f)
            });
        }
    }

    /// <summary>One puff of a steady column of smoke.</summary>
    public void Plume(Vector3 at, Vector4 color, float rise, float size) => Add(new Particle
    {
        Kind = EffectKind.Smoke, Position = at, Velocity = (Scatter() * 0.35f) + new Vector3(0.25f, rise, 0.1f), Color = color, Size = size, Growth = 0.6f, Span = 2.6f
    });

    /// <summary>The light of a flashbang and a little smoke.</summary>
    public void Flashbang(Vector3 at)
    {
        Add(new Particle { Kind = EffectKind.Glow, Position = at, Color = new(7f, 7f, 7.5f, 1f), Size = 2.2f, Growth = 12f, Span = 0.16f });
        Plume(at, new Vector4(0.7f, 0.7f, 0.7f, 0.4f), 0.6f, 0.7f);
    }

    /// <summary>A flicker of fire.</summary>
    public void Flame(Vector3 at, float size) => Add(new Particle
    {
        Kind = EffectKind.Glow, Position = at + (Scatter() * size), Velocity = Vector3.UnitY * 0.9f, Color = new(2.4f, 0.85f, 0.18f, 1f),
        Size = size * (0.7f + (Roll() * 0.6f)), Growth = -size, Span = 0.35f
    });

    /// <summary>Dust driven along the ground.</summary>
    public void Dust(Vector3 at, Vector3 velocity, float opacity) => Add(new Particle
    {
        Kind = EffectKind.Smoke, Position = at, Velocity = velocity, Color = new(0.5f, 0.4f, 0.28f, opacity), Size = 0.35f, Growth = 0.9f, Span = 1.3f
    });

    public void Blood(Vector3 point)
    {
        for (int i = 0; i < 5; i++)
        {
            Add(new Particle
            {
                Kind = EffectKind.Smoke, Position = point, Velocity = (Scatter() * 1.2f) + (Vector3.UnitY * 0.2f),
                Color = new(0.16f, 0.012f, 0.01f, 0.8f), Size = 0.045f, Growth = 0.25f, Span = 0.4f
            });
        }
    }

    /// <summary>Turns everything alive into pictures that face this camera, and adds the crosshair.</summary>
    /// <param name="camera">Where they are seen from.</param>
    /// <param name="crosshairSpread">How far the crosshair opens, in radians.</param>
    /// <param name="crosshairOpacity">0 hides it.</param>
    /// <param name="health">Reddens the edges and points to where hits came from.</param>
    /// <param name="darkness">How dark the whole picture is, from 0 to 1.</param>
    public void Build(in FirstPersonCamera camera, float crosshairSpread, float crosshairOpacity, PlayerHealth? health = null, float darkness = 0f)
    {
        Vector3 forward = camera.Forward3D;
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, forward);
        int count = 0;
        // Holes lie flat on the walls, below everything that floats.
        foreach (ref readonly EffectSprite hole in _holes.AsSpan())
        {
            if (hole.Color.W > 0f)
            {
                _sprites[count++] = hole;
            }
        }

        foreach (ref readonly Particle particle in _particles.AsSpan())
        {
            if (particle.Life <= 0f)
            {
                continue;
            }

            Vector4 color = particle.Color;
            color.W *= particle.Kind == EffectKind.Smoke ? particle.Life / particle.Span : 1f;
            (Vector3 across, Vector3 along) = particle.Length > 0f
                ? Stretch(particle, camera.WorldPosition)
                : (right * particle.Size, up * particle.Size);
            _sprites[count++] = new EffectSprite(particle.Position, particle.Seed, across, particle.Kind, along, 0f, color);
        }

        if (WeatherHere is not null)
        {
            count = WeatherHere.Add(camera, _seconds, _sprites, count);
        }

        if (crosshairOpacity > 0.01f)
        {
            Vector3 middle = camera.WorldPosition + forward;
            var color = new Vector4(0.9f, 0.9f, 0.85f, 0.85f * crosshairOpacity);
            float away = MathF.Tan(crosshairSpread) + 0.008f;
            for (int i = 0; i < CrosshairBars; i++)
            {
                (Vector3 along, Vector3 across) = i < 2 ? (right, up) : (up, right);
                Vector3 place = middle + (along * (i % 2 == 0 ? away : -away));
                _sprites[count++] = new EffectSprite(place, 0f, across * 0.0011f, EffectKind.Crosshair, along * 0.0058f, 0f, color);
            }
        }

        if (health is not null)
        {
            AddWounds(camera, right, up, health, ref count);
        }

        if (darkness > 0.001f)
        {
            _sprites[count++] = new EffectSprite(default, 1f, default, EffectKind.Veil, default, 0f, new Vector4(0f, 0f, 0f, darkness));
        }

        Sprites = new ArraySegment<EffectSprite>(_sprites, 0, count);
    }

    /// <summary>A hit reddens the edges, more the worse the player is hurt. Badly hurt, they keep a faint pulse.</summary>
    private void AddWounds(in FirstPersonCamera camera, Vector3 right, Vector3 up, PlayerHealth health, ref int count)
    {
        float missing = 1f - (health.Health / PlayerHealth.Full);
        float flash = MathF.Max(0f, 1f - (health.SecondsSinceHurt / 0.75f)) * (0.18f + (0.42f * missing));
        float pulse = health.Health < LowHealth ? (1f - (health.Health / LowHealth)) * (0.22f + (0.07f * MathF.Sin(_seconds * 6f))) : 0f;
        float edge = MathF.Max(flash, pulse);
        if (edge > 0.01f)
        {
            _sprites[count++] = new EffectSprite(default, 0f, default, EffectKind.Veil, default, 0f, new Vector4(Blooded, edge));
        }

        // On a plane one meter ahead, near the edge of the picture, a bar lies across the way to the shooter.
        float halfWidth = 0.5f / camera.HorizontalFocalScale;
        float halfHeight = halfWidth / WidescreenAspect;
        foreach (ref readonly PlayerHealth.Wound wound in health.Wounds)
        {
            if (wound.Strength <= 0f)
            {
                continue;
            }

            Vector3 to = wound.From - camera.WorldPosition;
            var way = new Vector2(Vector2.Dot(new Vector2(to.X, to.Z), camera.RightHorizontal), Vector2.Dot(new Vector2(to.X, to.Z), camera.ForwardHorizontal));
            way = way.LengthSquared() > 1e-6f ? Vector2.Normalize(way) : Vector2.UnitY;
            float reach = halfHeight * 0.72f;
            Vector3 outwards = (right * way.X) + (up * way.Y);
            Vector3 across = (right * way.Y) - (up * way.X);
            _sprites[count++] = new EffectSprite(camera.WorldPosition + camera.Forward3D + (outwards * reach), 0f, across * (halfHeight * 0.13f),
                EffectKind.Crosshair, outwards * (halfHeight * 0.009f), 0f, new Vector4(WoundMark, wound.Strength));
        }
    }

    /// <summary>A streak lies along its way and turns its flat side to the viewer.</summary>
    private static (Vector3 Across, Vector3 Along) Stretch(in Particle particle, Vector3 eye)
    {
        Vector3 way = Vector3.Normalize(particle.Velocity);
        Vector3 across = Vector3.Cross(way, eye - particle.Position);
        across = across.LengthSquared() > 1e-8f ? Vector3.Normalize(across) : Vector3.UnitX;
        // What flies right past the eye would fill half the picture.
        float thin = MathF.Min(1f, Vector3.Distance(eye, particle.Position) / 6f);
        return (across * (particle.Size * thin), way * particle.Length);
    }

    private void Add(Particle particle)
    {
        particle.Life = particle.Span;
        particle.Seed = Roll() * 100f;
        _particles[_nextParticle] = particle;
        _nextParticle = (_nextParticle + 1) % MaxParticles;
    }

    private void AddHole(Vector3 point, Vector3 normal)
    {
        Vector3 across = Vector3.Normalize(Vector3.Cross(normal, MathF.Abs(normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        Vector3 along = Vector3.Cross(normal, across);
        (float sin, float cos) = MathF.SinCos(Roll() * MathF.Tau);
        float half = 0.03f + (Roll() * 0.012f);
        _holes[_nextHole] = new EffectSprite(point + (normal * 0.006f), Roll() * 100f, ((across * cos) + (along * sin)) * half,
            EffectKind.BulletHole, ((along * cos) - (across * sin)) * half, 0f, new Vector4(0.02f, 0.018f, 0.015f, 0.9f));
        _nextHole = (_nextHole + 1) % MaxHoles;
    }

    private float Roll() => _dice.NextSingle();

    private Vector3 Scatter() => new(Roll() - 0.5f, Roll() - 0.5f, Roll() - 0.5f);
}
