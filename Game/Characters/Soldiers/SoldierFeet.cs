using System.Numerics;

namespace Dustline.Game.Characters.Soldiers;

/// <summary>
/// Remembers where both feet stand in the world. Walking, they go where the recording has them. Standing, they stay
/// where they are until that is too far off, and then step there one after the other.
/// </summary>
internal sealed class SoldierFeet
{
    private const float StepSeconds = 0.28f;
    private const float StepHeightMeters = 0.07f;

    private struct Foot
    {
        public Vector3 Place;
        public Quaternion Turn;
        public Vector3 FromPlace;
        public Quaternion FromTurn;
        /// <summary>How much of the step is done; 1 is standing.</summary>
        public float Part;
        /// <summary>How far it is from where the recording has it.</summary>
        public Vector3 Offset;
    }

    private readonly Foot[] _feet = new Foot[2];

    public Vector3 Place(int foot) => _feet[foot].Place;

    public Quaternion Turn(int foot) => _feet[foot].Turn;

    /// <summary>Moves both feet towards where the pose wants them in the world.</summary>
    public void Update(ReadOnlySpan<Vector3> places, ReadOnlySpan<Quaternion> turns, SoldierMovement movement, float deltaSeconds, bool fresh)
    {
        bool walks = movement.Velocity.Length() > 0.25f;
        if (walks || fresh)
        {
            float keep = fresh ? 0f : 1f - MathF.Min(1f, 1f - MathF.Exp(-10f * deltaSeconds));
            for (int i = 0; i < 2; i++)
            {
                ref Foot foot = ref _feet[i];
                foot.Offset *= keep;
                foot.Turn = fresh ? turns[i] : Quaternion.Slerp(turns[i], foot.Turn, keep);
                foot.Place = places[i] + foot.Offset;
                foot.Part = 1f;
            }

            return;
        }

        if (_feet[0].Part >= 1f && _feet[1].Part >= 1f)
        {
            BeginStep(places, turns, movement);
        }

        for (int i = 0; i < 2; i++)
        {
            ref Foot foot = ref _feet[i];
            if (foot.Part < 1f)
            {
                foot.Part = MathF.Min(1f, foot.Part + (deltaSeconds / StepSeconds));
                float there = SoldierMovement.Smooth(foot.Part, 0f, 1f);
                foot.Place = Vector3.Lerp(foot.FromPlace, places[i], there)
                    + new Vector3(0f, StepHeightMeters * MathF.Sin(MathF.PI * foot.Part), 0f);
                foot.Turn = Quaternion.Slerp(foot.FromTurn, turns[i], there);
            }

            foot.Offset = foot.Place - places[i];
        }
    }

    private void BeginStep(ReadOnlySpan<Vector3> places, ReadOnlySpan<Quaternion> turns, SoldierMovement movement)
    {
        bool turning = movement.Round > 0f;
        Span<float> far = stackalloc float[2];
        for (int i = 0; i < 2; i++)
        {
            float angle = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(_feet[i].Turn, turns[i]))));
            // Turning to the left, the left foot goes first.
            float eager = turning && movement.RoundLeft == (i == 0) ? 1.5f : 1f;
            far[i] = (Vector3.Distance(_feet[i].Place, places[i]) + (0.25f * angle)) * eager;
        }

        bool settling = turning || movement.Low is > 0f and < 1f;
        int first = far[1] > far[0] ? 1 : 0;
        if (far[first] > (settling ? 0.06f : 0.12f))
        {
            ref Foot foot = ref _feet[first];
            foot.FromPlace = foot.Place;
            foot.FromTurn = foot.Turn;
            foot.Part = 0f;
        }
    }
}
