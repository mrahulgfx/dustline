using System.Numerics;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Game.AI;

namespace Dustline.Game.World;

/// <summary>Remembers which guards the player has laid eyes on. Whoever attacks counts as seen.</summary>
/// <remarks>Reach and angle follow <c>spot</c> in <c>GameInRust/native/src/story.rs</c>.</remarks>
public sealed class Sightings(GuardSquad squad)
{
    private const float FarMeters = 90f;
    private const float NarrowestCosine = 0.76f;
    private const float HeadMeters = 1.5f;
    private const float SecondsBetweenLooks = 0.25f;

    private readonly bool[] _seen = new bool[squad.Guards.Length];
    private float _untilLook;

    /// <summary>Whether the player has seen the guard with this place in <see cref="GuardSquad.Guards"/>.</summary>
    public bool HasSeen(int guard) => _seen[guard];

    public void Update(in FirstPersonCamera camera, CollisionWorld world, float deltaSeconds)
    {
        _untilLook -= deltaSeconds;
        if (_untilLook > 0f)
        {
            return;
        }

        _untilLook = SecondsBetweenLooks;
        Vector3 eye = camera.WorldPosition;
        for (int i = 0; i < _seen.Length; i++)
        {
            Guard guard = squad.Guards[i];
            if (_seen[i] || !guard.Body.IsAlive)
            {
                continue;
            }

            Vector3 head = guard.Body.Feet + new Vector3(0f, HeadMeters, 0f);
            float distance = Vector3.Distance(head, eye);
            _seen[i] = guard.Alert == GuardAlert.Fight
                || (distance < FarMeters && Vector3.Dot(head - eye, camera.Forward3D) > NarrowestCosine * distance && world.IsLineClear(eye, head));
        }
    }

    public void Reset()
    {
        Array.Clear(_seen);
        _untilLook = 0f;
    }
}
