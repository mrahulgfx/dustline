using System.Numerics;
using Dustline.Engine.Rendering;
using Dustline.Game.AI;

namespace Dustline.Game.World;

/// <summary>Doors of houses. They swing in when somebody comes near and stay open.</summary>
/// <remarks>shortcut: they stop nobody and no bullet, which needs solid things that move.</remarks>
internal sealed class Doors((Vector3 Hinge, float Yaw, DynamicModel Leaf)[] doors)
{
    private const float NearMeters = 2.3f;
    private const float WideRadians = 1.75f;
    private const float HalfWidthMeters = 0.73f;
    private readonly float[] _open = new float[doors.Length];

    internal IEnumerable<DynamicModel> Models => doors.Select(door => door.Leaf);

    internal void Reset()
    {
        for (int i = 0; i < doors.Length; i++)
        {
            _open[i] = 0f;
            Place(i);
        }
    }

    internal void Update(float deltaSeconds, OutpostSession session)
    {
        for (int i = 0; i < doors.Length; i++)
        {
            if (_open[i] >= 1f)
            {
                continue;
            }

            (Vector3 hinge, float yaw, _) = doors[i];
            Vector2 middle = new Vector2(hinge.X, hinge.Z) + (new Vector2(MathF.Cos(yaw), -MathF.Sin(yaw)) * HalfWidthMeters);
            bool isNear = Vector2.Distance(session.Player.Position, middle) < NearMeters;
            foreach (Guard guard in session.Squad!.Guards)
            {
                isNear |= guard.Body.IsAlive && Vector2.Distance(guard.Body.Position, middle) < NearMeters;
            }

            if (isNear || _open[i] > 0f)
            {
                if (_open[i] == 0f)
                {
                    session.Combat!.Sounds.PlayAt("door", hinge, 0.6f, 8f);
                }

                _open[i] = MathF.Min(1f, _open[i] + (deltaSeconds * 1.7f));
                Place(i);
            }
        }
    }

    private void Place(int i)
    {
        (Vector3 hinge, float yaw, DynamicModel leaf) = doors[i];
        leaf.Matrices[0] = Matrix4x4.CreateRotationY(yaw + (WideRadians * EnvironmentMeshBuilder.SmoothStep(_open[i], 0f, 1f))) * Matrix4x4.CreateTranslation(hinge);
        leaf.Centre = hinge + Vector3.UnitY;
    }
}
