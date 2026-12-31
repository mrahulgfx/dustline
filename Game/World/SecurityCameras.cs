using System.Numerics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Resources.Textures;
using Dustline.Game.AI;
using Dustline.Game.Audio;

namespace Dustline.Game.World;

/// <summary>Cameras on posts that sweep their ground, follow what they notice and call the guards.</summary>
/// <remarks>Ported from <c>watch</c> in <c>GameInRust/native/src/machines.rs</c>, numbers included.</remarks>
public sealed class SecurityCameras
{
    /// <summary>How far one sees somebody who stands.</summary>
    public const float SeesMeters = 25f;
    private const float PivotMeters = 3.98f;
    private const float PivotAheadMeters = 0.34f;
    private const float LensMeters = 3.73f;
    private const float LooksDownRadians = 0.32f;
    private const float WidthCosine = 0.88f;
    private const float SweepRadians = 0.95f;
    private const float MostRadians = 1.3f;
    private const float TurnPerSecond = 0.9f;
    private const float RestsSeconds = 9f;
    private const float CallsMeters = 45f;
    private const float HitMeters = 0.5f;

    /// <summary>What the light on a camera tells.</summary>
    private enum Light
    {
        Watching,
        Noticing,
        Alarm
    }

    private sealed class Eye(Vector3 foot, float face, float clock, DynamicModel head, DynamicModel lamp)
    {
        public readonly Vector3 Foot = foot;
        public readonly float Face = face;
        public readonly DynamicModel Head = head;
        public readonly DynamicModel Lamp = lamp;
        public readonly float Start = clock;
        public float Clock = clock;
        public float Yaw;
        public float Aware;
        public float Rest;
        public float Beep;
        public bool IsBroken;

        public Vector3 Lens => Foot + new Vector3(0f, LensMeters, 0f) + (Way * PivotAheadMeters);

        private Vector3 Way => new(MathF.Sin(Face), 0f, MathF.Cos(Face));
    }

    private readonly Eye[] _eyes;
    private readonly int _firstLamp;
    private readonly List<DynamicModel> _shown;

    private SecurityCameras(Eye[] eyes, int firstLamp)
    {
        _eyes = eyes;
        _firstLamp = firstLamp;
        _shown = [];
        Reset();
    }

    /// <summary>Whether somebody has switched them off.</summary>
    public bool IsOff { get; private set; }

    public int Count => _eyes.Length;

    /// <summary>How many still see something.</summary>
    public int Working => IsOff ? 0 : _eyes.Count(eye => !eye.IsBroken);

    /// <summary>How sure the one that is surest of the player is, from 0 to 1, and where it stands.</summary>
    public (float Awareness, Vector3 Place) Nearest
    {
        get
        {
            (float Awareness, Vector3 Place) most = default;
            foreach (Eye eye in _eyes)
            {
                most = eye.Aware > most.Awareness ? (eye.Aware, eye.Lens) : most;
            }

            return most;
        }
    }

    /// <summary>What the renderer draws of them besides the posts.</summary>
    internal IReadOnlyList<DynamicModel> Models => _shown;

    /// <summary>Where they stand and which way, for the map: 0 faces +Z.</summary>
    internal IEnumerable<(Vector3 Place, float Yaw, bool Works)> All => _eyes.Select(eye => (eye.Lens, eye.Face + eye.Yaw, !IsOff && !eye.IsBroken));

    /// <param name="camera">The model, with a head apart from its post.</param>
    /// <param name="places">Feet and headings in radians.</param>
    /// <param name="models">The renderer's list, to which head and lights are added.</param>
    internal static SecurityCameras Create(LoadedModelAsset camera, IReadOnlyList<(Vector3 Foot, float Yaw)> places, List<LoadedModelAsset> models)
    {
        int head = models.Count;
        models.Add(HeadOf(camera));
        int lamp = models.Count;
        foreach (Vector3 color in (Vector3[])[new(0.1f, 2.2f, 0.4f), new(3f, 1.7f, 0.1f), new(3.5f, 0.15f, 0.05f)])
        {
            models.Add(EnvironmentMeshBuilder.CreateLight("cctv_light", color, 0.022f));
        }

        return new SecurityCameras([.. places.Select((place, i) => new Eye(place.Foot, place.Yaw, i * 1.9f,
            new DynamicModel(head, new Matrix4x4[1]) { RadiusMeters = 1f }, new DynamicModel(lamp, new Matrix4x4[1]) { RadiusMeters = 0.1f }))], lamp);
    }

    /// <summary>Only what turns.</summary>
    internal static LoadedModelAsset HeadOf(LoadedModelAsset camera) => new("cctv_head", [.. camera.LodLevels.Select(level => new ModelLodLevel(level.LodIndex,
        [.. level.Parts.Where(part => part.Name.Contains("head", StringComparison.Ordinal))]))], camera.LocalBounds, camera.EmbeddedTextures);

    internal void Reset()
    {
        IsOff = false;
        foreach (Eye eye in _eyes)
        {
            (eye.Clock, eye.Yaw, eye.Aware, eye.Rest, eye.Beep, eye.IsBroken) = (eye.Start, 0f, 0f, 0f, 0f, false);
        }

        Show();
    }

    internal void SwitchOff()
    {
        IsOff = true;
        Show();
    }

    /// <summary>A bullet met something. Says whether it was one of them.</summary>
    internal bool OnHit(Vector3 point)
    {
        foreach (Eye eye in _eyes)
        {
            if (!eye.IsBroken && Vector3.Distance(point, eye.Lens) < HitMeters)
            {
                eye.IsBroken = true;
                eye.Aware = 0f;
                Show();
                return true;
            }
        }

        return false;
    }

    /// <summary>One step. Returns whether a light or a head has changed models.</summary>
    internal bool Update(GuardSquad squad, bool isCrouched, float deltaSeconds)
    {
        if (IsOff)
        {
            return false;
        }

        bool hasChanged = false;
        SoundCues sounds = squad.Sounds;
        foreach (Eye eye in _eyes)
        {
            if (eye.IsBroken)
            {
                continue;
            }

            Light before = LightOf(eye);
            eye.Clock += deltaSeconds;
            eye.Rest = MathF.Max(0f, eye.Rest - deltaSeconds);
            Vector3 to = squad.PlayerEye - eye.Lens;
            float range = SeesMeters * (isCrouched ? 0.75f : 1f);
            float distance = to.Length();
            Vector3 view = Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitX, LooksDownRadians));
            view = Vector3.Transform(view, Quaternion.CreateFromAxisAngle(Vector3.UnitY, eye.Face + eye.Yaw));
            bool sees = distance < range && !squad.IsPlayerDown && Vector3.Dot(to / distance, view) > WidthCosine && squad.World.IsLineClear(eye.Lens, squad.PlayerEye);
            eye.Aware = Math.Clamp(eye.Aware + (deltaSeconds * (sees ? 0.4f + (0.9f * (1f - (distance / range))) : -0.3f)), 0f, 1f);
            // It follows what it notices. Otherwise it sweeps and waits a moment at each end.
            float goal = sees && eye.Aware > 0.25f
                ? MathF.IEEERemainder(MathF.Atan2(to.X, to.Z) - eye.Face, MathF.Tau)
                : Math.Clamp(MathF.Sin(eye.Clock * 0.55f) * 1.25f, -SweepRadians, SweepRadians);
            eye.Yaw += Math.Clamp(Math.Clamp(goal, -MostRadians, MostRadians) - eye.Yaw, -TurnPerSecond * deltaSeconds, TurnPerSecond * deltaSeconds);
            if (sees)
            {
                eye.Beep -= deltaSeconds;
                if (eye.Beep <= 0f)
                {
                    eye.Beep = 0.5f - (0.35f * eye.Aware);
                    sounds.PlayAt("beep", eye.Lens, 0.5f, 9f);
                }
            }

            if (eye.Aware >= 1f && eye.Rest == 0f)
            {
                eye.Rest = RestsSeconds;
                sounds.Play("spotted", 0.6f);
                squad.Hear(squad.PlayerEye, CallsMeters);
            }

            hasChanged |= LightOf(eye) != before;
            Place(eye);
        }

        if (hasChanged)
        {
            Show();
        }

        return hasChanged;
    }

    private static Light LightOf(Eye eye) => eye.Aware > 0.99f || eye.Rest > 0f ? Light.Alarm : eye.Aware > 0.05f ? Light.Noticing : Light.Watching;

    private static void Place(Eye eye)
    {
        var pivot = new Vector3(0f, PivotMeters, PivotAheadMeters);
        Matrix4x4 world = Matrix4x4.CreateTranslation(-pivot) * Matrix4x4.CreateRotationY(eye.Yaw) * Matrix4x4.CreateTranslation(pivot)
            * Matrix4x4.CreateRotationY(eye.Face) * Matrix4x4.CreateTranslation(eye.Foot);
        eye.Head.Matrices[0] = world;
        eye.Lamp.Matrices[0] = Matrix4x4.CreateTranslation(0f, 3.92f, 0.45f) * world;
        eye.Head.Centre = eye.Lamp.Centre = eye.Lens;
    }

    private void Show()
    {
        _shown.Clear();
        foreach (Eye eye in _eyes)
        {
            Place(eye);
            _shown.Add(eye.Head);
            if (!IsOff && !eye.IsBroken)
            {
                _shown.Add(eye.Lamp with { ModelIndex = _firstLamp + (int)LightOf(eye) });
            }
        }
    }
}
