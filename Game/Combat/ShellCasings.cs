using System.Numerics;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Resources.Textures;
using Dustline.Game.Audio;

namespace Dustline.Game.Combat;

/// <summary>Spent brass: thrown out of the gun, bounces once or twice and stays until its turn comes again.</summary>
public sealed class ShellCasings
{
    private const int MaxCasings = 24;
    private const float RadiusMeters = 0.0048f;
    private const float LengthMeters = 0.045f;
    private const float Gravity = 9.81f;
    private static readonly Vector3 Spin = new(17f, 0f, 25f);

    private struct Casing
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public Vector3 Turn;
        public bool Moves;
        public int Generation;
    }

    private readonly Casing[] _casings = new Casing[MaxCasings];
    private readonly DynamicModel[] _models;
    private int _next;

    /// <param name="modelIndex">Where <see cref="CreateModel"/> is in the renderer's list.</param>
    public ShellCasings(int modelIndex)
    {
        _models = [.. Enumerable.Range(0, MaxCasings).Select(_ =>
            // Until it is needed a casing lies far below the ground.
            new DynamicModel(modelIndex, [Matrix4x4.CreateTranslation(0f, -500f, 0f)]) { RadiusMeters = LengthMeters, Centre = new(0f, -500f, 0f) })];
    }

    public IReadOnlyList<DynamicModel> Models => _models;

    public void Eject(Vector3 position, Vector3 velocity, int generation = 0)
    {
        _casings[_next] = new Casing { Position = position, Velocity = velocity, Moves = true, Generation = generation };
        _next = (_next + 1) % MaxCasings;
    }

    public void Update(float deltaSeconds, CollisionWorld world, SoundCues? sounds = null)
    {
        for (int i = 0; i < MaxCasings; i++)
        {
            ref Casing casing = ref _casings[i];
            if (!casing.Moves)
            {
                continue;
            }

            casing.Velocity.Y -= Gravity * deltaSeconds;
            casing.Position += casing.Velocity * deltaSeconds;
            casing.Turn += Spin * deltaSeconds;
            float ground = world.GroundHeight(new Vector2(casing.Position.X, casing.Position.Z)) + RadiusMeters;
            if (casing.Position.Y < ground)
            {
                casing.Position.Y = ground;
                if (casing.Velocity.Y < -1.2f && sounds?.Generation == casing.Generation)
                {
                    sounds.PlayAt(sounds.Take(Takes.Shell), casing.Position, 0.25f * MathF.Min(1f, -casing.Velocity.Y / 4f), 3f);
                }

                casing.Velocity *= new Vector3(0.45f, -0.3f, 0.45f);
                if (casing.Velocity.Length() < 0.4f)
                {
                    // It comes to rest on its side.
                    casing.Moves = false;
                    casing.Turn = new Vector3(0f, casing.Turn.X, 0f);
                }
            }

            _models[i].Matrices[0] = Matrix4x4.CreateFromYawPitchRoll(casing.Turn.Y, casing.Turn.X, casing.Turn.Z)
                * Matrix4x4.CreateTranslation(casing.Position);
            _models[i].Centre = casing.Position;
        }
    }

    /// <summary>A small brass tube along Z.</summary>
    public static LoadedModelAsset CreateModel()
    {
        const int sides = 10;
        var vertices = new List<TexturedVertex>();
        var indices = new List<uint>();
        for (int i = 0; i <= sides; i++)
        {
            (float sin, float cos) = MathF.SinCos(MathF.Tau * i / sides);
            var normal = new Vector3(cos, sin, 0f);
            foreach (float z in (ReadOnlySpan<float>)[-LengthMeters / 2f, LengthMeters / 2f])
            {
                vertices.Add(new TexturedVertex((normal * RadiusMeters) + new Vector3(0f, 0f, z), normal, new Vector4(0f, 0f, 1f, 1f), Vector2.Zero, Vector4.One));
            }

            if (i < sides)
            {
                uint first = (uint)i * 2;
                indices.AddRange([first, first + 2, first + 1, first + 1, first + 2, first + 3]);
            }
        }

        var brass = new SurfaceMaterialDefinition
        {
            Name = "brass", BaseColorFactor = new Vector4(0.72f, 0.5f, 0.2f, 1f), MetallicFactor = 1f, RoughnessFactor = 0.35f, DoubleSided = true
        };
        var half = new Vector3(RadiusMeters, RadiusMeters, LengthMeters / 2f);
        var bounds = new AxisAlignedBox(-half, half);
        return new LoadedModelAsset("casing", [new ModelLodLevel(0, [new ModelPrimitivePart("casing", [.. vertices], [.. indices], brass, bounds)])],
            bounds, new Dictionary<string, DecodedTextureData>());
    }
}
