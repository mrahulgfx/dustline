using System.Numerics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;

namespace Dustline.Game.World;

/// <summary>
/// Blends the last two simulation steps, so that the picture moves evenly however the screen's refreshes fall between
/// them. It only reads the simulation. The turn of the mouse is never blended, because the hand would feel it lag.
/// </summary>
internal sealed class BetweenSteps
{
    // Nobody moves this far in one step: they were put there.
    private const float JumpMeters = 1f;
    // Flames this near to the eye are at the player's own muzzle.
    private const float OwnMuzzleMeters = 1.5f;

    private sealed class Track(DynamicModel model)
    {
        public readonly DynamicModel Drawn = model with { Matrices = new Matrix4x4[model.Matrices.Length] };

        /// <summary>One step ago, in the world, or seen from the eye for what the player holds.</summary>
        public readonly Matrix4x4[] Before = new Matrix4x4[model.Matrices.Length];

        public Vector3 CentreBefore;
        public int Step;
    }

    // A record compares by its contents, which change with every step.
    private readonly Dictionary<DynamicModel, Track> _tracks = new(ReferenceEqualityComparer.Instance);
    private DynamicModel[] _models = [];
    private EffectSprite[] _sprites = [];
    private FirstPersonCamera _camera;
    private float _gunFieldOfView;
    private int _step;

    /// <summary>Keeps how things stand right before a step changes them.</summary>
    public void Remember(in RenderFrameState now)
    {
        _step++;
        _camera = now.Camera;
        _gunFieldOfView = now.ViewModelFieldOfViewRadians;
        Matrix4x4 view = now.Camera.CreateViewMatrix();
        foreach (DynamicModel model in now.DynamicModels!)
        {
            Track track = TrackOf(model);
            track.Step = _step;
            track.CentreBefore = model.Centre;
            for (int i = 0; i < track.Before.Length; i++)
            {
                track.Before[i] = model.IsViewModel ? model.Matrices[i] * view : model.Matrices[i];
            }
        }
    }

    /// <summary>The same frame at a moment before the last step was over. It holds until the next call.</summary>
    /// <param name="now">The frame after the last step.</param>
    /// <param name="part">How much of that step is shown, from 0 to 1.</param>
    /// <param name="turned">How far the player's own hand turned the view right and up in that step.</param>
    /// <param name="look">How far it has turned the view since.</param>
    public RenderFrameState Blend(in RenderFrameState now, float part, Vector2 turned, Vector2 look)
    {
        FirstPersonCamera to = now.Camera;
        bool isKnown = _step > 0 && Vector3.Distance(_camera.WorldPosition, to.WorldPosition) < JumpMeters;
        FirstPersonCamera from = isKnown ? _camera : to;
        Vector2 byItself = isKnown ? new Vector2(to.YawRadians - from.YawRadians, to.PitchRadians - from.PitchRadians) - turned : Vector2.Zero;
        Vector2 facing = new Vector2(to.YawRadians, to.PitchRadians) - (byItself * (1f - part)) + look;
        var camera = new FirstPersonCamera(
            Vector2.Lerp(from.HorizontalPosition, to.HorizontalPosition, part),
            float.Lerp(from.EyeHeightMeters, to.EyeHeightMeters, part),
            facing.X,
            float.Lerp(from.HorizontalFocalScale, to.HorizontalFocalScale, part),
            to.NearPlaneMeters,
            to.FarPlaneMeters,
            facing.Y)
        {
            RollRadians = float.Lerp(from.RollRadians, to.RollRadians, part)
        };

        Matrix4x4 view = to.CreateViewMatrix();
        Matrix4x4.Invert(camera.CreateViewMatrix(), out Matrix4x4 eyeToWorld);
        return now with
        {
            Camera = camera,
            DynamicModels = Blend(now.DynamicModels!, part, view, eyeToWorld),
            Sprites = Carry(now.Sprites, to.WorldPosition, view * eyeToWorld),
            ViewModelFieldOfViewRadians = isKnown ? float.Lerp(_gunFieldOfView, now.ViewModelFieldOfViewRadians, part) : now.ViewModelFieldOfViewRadians
        };
    }

    private DynamicModel[] Blend(DynamicModel[] models, float part, in Matrix4x4 view, in Matrix4x4 eyeToWorld)
    {
        if (_models.Length != models.Length)
        {
            _models = new DynamicModel[models.Length];
        }

        for (int m = 0; m < models.Length; m++)
        {
            DynamicModel model = models[m];
            Track track = TrackOf(model);
            // Who has just come, or was put somewhere else, has no way behind them.
            bool isNew = track.Step != _step || (!model.IsViewModel && Vector3.Distance(track.CentreBefore, model.Centre) >= JumpMeters);
            for (int i = 0; i < track.Before.Length; i++)
            {
                Matrix4x4 to = model.IsViewModel ? model.Matrices[i] * view : model.Matrices[i];
                Matrix4x4 at = isNew ? to : Matrix4x4.Lerp(track.Before[i], to, part);
                track.Drawn.Matrices[i] = model.IsViewModel ? at * eyeToWorld : at;
            }

            track.Drawn.Centre = isNew ? model.Centre : Vector3.Lerp(track.CentreBefore, model.Centre, part);
            _models[m] = track.Drawn;
        }

        return _models;
    }

    /// <summary>Takes along what hangs before the eye: the crosshair, the marks of wounds and the flame at the muzzle.</summary>
    private ArraySegment<EffectSprite> Carry(ArraySegment<EffectSprite> sprites, Vector3 eye, in Matrix4x4 move)
    {
        if (_sprites.Length < sprites.Count)
        {
            _sprites = new EffectSprite[sprites.Array!.Length];
        }

        for (int i = 0; i < sprites.Count; i++)
        {
            EffectSprite sprite = sprites[i];
            bool isCarried = sprite.Kind == EffectKind.Crosshair
                || (sprite.Kind is EffectKind.Flash or EffectKind.Glow && Vector3.Distance(sprite.Position, eye) < OwnMuzzleMeters);
            _sprites[i] = !isCarried ? sprite : sprite with
            {
                Position = Vector3.Transform(sprite.Position, move),
                Right = Vector3.TransformNormal(sprite.Right, move),
                Up = Vector3.TransformNormal(sprite.Up, move)
            };
        }

        return new ArraySegment<EffectSprite>(_sprites, 0, sprites.Count);
    }

    private Track TrackOf(DynamicModel model)
    {
        if (!_tracks.TryGetValue(model, out Track? track))
        {
            _tracks[model] = track = new Track(model);
        }

        return track;
    }
}
