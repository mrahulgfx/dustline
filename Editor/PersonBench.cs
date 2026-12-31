using System.Numerics;
using Dustline.Engine.Animation;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Game.Characters.Soldiers;

namespace Dustline.Editor;

/// <summary>A character on the empty floor who does one thing over and over, with the view going round them.</summary>
public sealed class PersonBench(IReadOnlyList<(int Model, Skeleton Skeleton)> people, Skeleton rifle, MovementClips clips, Func<WeaponGrip> grip) : Bench
{
    /// <summary>What a character can be made to do, as the panel calls it.</summary>
    public static readonly string[] Doings = ["stands", "aims", "aims crouched", "reloads", "turns", "walks", "runs", "patrols"];

    // Those who walk go round in a wide circle. Nobody runs faster here than in the game.
    private const float CircleRadiansPerSecond = 0.35f;
    private const float WalkMetersPerSecond = 1.8f;
    private const float RunMetersPerSecond = 3.1f;
    private const float TurnRadiansPerSecond = 0.9f;
    private const float FocalScale = 0.8f;

    private readonly CollisionWorld _floor = new([]);
    private Soldier _soldier = null!;
    private DynamicModel[] _models = [];
    public bool Unarmed { get; set; }
    public string ActionName => Unarmed && Doing == 2 ? "kneels" : Doings[Doing];

    public int Person { get; set; }

    public int Doing { get; set; }

    /// <summary>Where the view is: turn and tilt in radians, distance and height looked at in meters.</summary>
    public float Turn { get; set; } = 0.5f;

    public float Tilt { get; set; } = 0.12f;

    public float Distance { get; set; } = 2.6f;

    public float Height { get; set; } = 1f;

    public override int Length => Doing switch { 3 => 186, 4 => 419, _ => 600 };

    public override (float Left, float Right) GripErrors => _soldier.Rig.GripErrors;

    public override (Vector3 Shoulder, Vector3 Elbow, Vector3 Wrist) Arm(bool isLeft)
    {
        var (shoulder, elbow, wrist) = _soldier.Rig.ArmJoints(isLeft);
        Matrix4x4 place = Matrix4x4.CreateRotationY(_soldier.YawRadians) * Matrix4x4.CreateTranslation(_soldier.Feet);
        return (Vector3.Transform(shoulder, place), Vector3.Transform(elbow, place), Vector3.Transform(wrist, place));
    }

    public override RenderFrameState Frames(float aspect)
    {
        Vector3 target = _soldier.Feet + new Vector3(0f, Height, 0f);
        (float sin, float cos) = MathF.SinCos(Turn);
        (float up, float flat) = MathF.SinCos(Tilt);
        Vector3 from = target + (new Vector3(sin * flat, up, cos * flat) * Distance);
        from.Y = MathF.Max(0.05f, from.Y);
        Vector3 way = Vector3.Normalize(target - from);
        var camera = new FirstPersonCamera(new Vector2(from.X, from.Z), from.Y, MathF.Atan2(way.X, -way.Z), FocalScale, pitchRadians: MathF.Asin(way.Y));
        return new RenderFrameState(camera, [], _models);
    }

    protected override void Prepare()
    {
        (int model, Skeleton skeleton) = people[Person];
        var rig = new SoldierRig(skeleton, rifle, grip(), clips, unarmed: Unarmed);
        _soldier = new Soldier(rig, skeleton, model, rifleModel: 0, new SoldierPlacement.Entry("bench", [0f, 0f], 0f));
        _models = [.. _soldier.Models];
    }

    protected override void Advance()
    {
        float speed = Doing switch { 5 => WalkMetersPerSecond, 6 => RunMetersPerSecond, 7 => Soldier.PatrolMetersPerSecond, _ => 0f };
        if (speed > 0f)
        {
            _soldier.Move(_soldier.Facing * speed, StepSeconds, _floor);
        }

        if (speed > 0f || Doing == 4)
        {
            _soldier.TurnTowards(_soldier.YawRadians + ((speed > 0f ? CircleRadiansPerSecond : TurnRadiansPerSecond) / 9f), StepSeconds);
        }

        float reloaded = Frame * StepSeconds;
        _soldier.Act(new SoldierMotion
        {
            AimPitchRadians = Doing is 1 or 2 or 3 ? 0.03f : null,
            Crouch = Doing == 2,
            ReloadLeft = Doing == 3 ? MathF.Max(0f, SoldierRig.ReloadSeconds - reloaded) : 0f
        }, StepSeconds, _floor);
    }
}
