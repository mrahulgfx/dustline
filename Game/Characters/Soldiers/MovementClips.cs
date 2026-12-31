using System.Numerics;

namespace Dustline.Game.Characters.Soldiers;

/// <summary>The soldiers' recorded movement, 30 poses a second, as written by <c>GameInRust/native/art/moves.py</c>.</summary>
public sealed class MovementClips
{
    private const float PosesPerSecond = 30f;

    // Places in the file. Walks come in eight directions: forwards, then round by the left. 5 and 6 are unused turns.
    private const int FirstWalk = 8;
    private const int FirstRun = 16;
    private const int FirstCreep = 24;
    private const int FirstDeath = 32;
    private const int ClipCount = 38;

    /// <summary>How many directions each way of walking was recorded in.</summary>
    public const int Directions = 8;

    private readonly Clip[] _clips;

    private MovementClips(Clip[] clips) => _clips = clips;

    /// <summary>One recording. <paramref name="Travel"/> is how far one round goes: to the left, and forwards.</summary>
    public sealed record Clip(SoldierPose[] Poses, Vector2 Travel)
    {
        public float Seconds => (Poses.Length - 1) / PosesPerSecond;

        /// <summary>The two poses on either side of <paramref name="part"/> of the round, and how far it is to the second.</summary>
        public (SoldierPose From, SoldierPose To, float Amount) Around(float part)
        {
            float frame = Math.Clamp(part, 0f, 1f) * (Poses.Length - 1);
            int index = Math.Min((int)frame, Poses.Length - 2);
            return (Poses[index], Poses[index + 1], frame - index);
        }
    }

    /// <summary>Standing at ease with the rifle held low.</summary>
    public Clip Idle => _clips[0];

    /// <summary>Standing with the rifle in the shoulder.</summary>
    public Clip Aim => _clips[2];

    public Clip Crouch => _clips[3];

    public Clip CrouchAim => _clips[4];

    /// <summary>The unhurried walk of a patrol.</summary>
    public Clip Stroll => _clips[7];

    public Clip Walk(int direction) => _clips[FirstWalk + direction];

    public Clip Run(int direction) => _clips[FirstRun + direction];

    public Clip Creep(int direction) => _clips[FirstCreep + direction];

    public Clip Death(SoldierDeath death) => _clips[FirstDeath + (int)death];

    public static MovementClips Load(string filePath)
    {
        using var reader = new BinaryReader(File.OpenRead(filePath));
        try
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual("MOVE"u8))
            {
                throw new InvalidDataException($"'{filePath}' is not a movement file.");
            }

            var clips = new Clip[reader.ReadInt16()];
            if (clips.Length != ClipCount || reader.ReadInt16() != SoldierPose.Bones.Length)
            {
                throw new InvalidDataException($"'{filePath}' holds other clips or bones than the game expects.");
            }

            for (int i = 0; i < clips.Length; i++)
            {
                var poses = new SoldierPose[reader.ReadInt16()];
                var travel = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                for (int p = 0; p < poses.Length; p++)
                {
                    poses[p] = new SoldierPose { Hips = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()) };
                    foreach (ref Quaternion turn in poses[p].Turns.AsSpan())
                    {
                        turn = Quaternion.Normalize(new Quaternion(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16()));
                    }
                }

                clips[i] = new Clip(poses, travel);
            }

            return new MovementClips(clips);
        }
        catch (EndOfStreamException exception)
        {
            throw new InvalidDataException($"'{filePath}' ends too early.", exception);
        }
    }
}
