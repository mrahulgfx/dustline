using System.Numerics;
using Dustline.Engine.Animation;
using Dustline.Engine.Navigation;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Game.AI;

namespace Dustline.Game.Characters.Soldiers;

/// <summary>
/// A soldier in the level: the body, how it moves, and what it does when nothing is wrong, which is to stand at a
/// post or walk a route in a loop. A <see cref="Guard"/> decides everything beyond that.
/// </summary>
public sealed class Soldier
{
    /// <summary>The approved patrol speed. Never raise it.</summary>
    public const float PatrolMetersPerSecond = 1.05f;

    public const float FullHealth = 100f;

    private const float TurnRadiansPerSecond = 6f;
    private const float TurnAcceleration = 36f;
    private const float Acceleration = 14f;
    private const float ArrivalMeters = 0.25f;
    private const float RadiusMeters = 0.3f;
    private const float HeightMeters = 1.8f;
    private const float EyeMeters = 1.55f;
    // Whoever watches the player notices them this close. A glance needs only the head; beyond it the body comes round.
    private const float WatchMeters = 9f;
    private const float WatchTurnRadians = 0.35f;
    private const float PlayerEyeMeters = 1.6f;
    // After this the body lies still and need not be posed any more.
    private const float FallSeconds = 4.5f;
    private const float FlinchPerSecond = 4f;
    // Whoever is hit takes this long to come round, and stumbles on for the first part of it. Never faster than they
    // sidestep in a fight.
    private const float StaggerSeconds = 2f;
    private const float StumbleSeconds = 0.75f;
    private const float StumbleMetersPerSecond = 1.1f;

    private readonly SoldierRig _rig;
    private readonly Skeleton _skeleton;
    private readonly float[][] _route;
    private readonly bool _watchesPlayer;
    private readonly bool _isReserve;
    private readonly Vector2 _post;
    private readonly float _postYaw;
    private readonly DynamicModel _body;
    private readonly DynamicModel _rifle;
    private readonly DynamicModel _magazine;
    private readonly RouteFollower _way = new();
    private Func<Vector2, float>? _groundHeight;
    private Vector3 _feet;
    private float _spin;
    private float _facing;
    private float _pause;
    private float _looked;
    private int _next;
    private float _flinch;
    private float _staggered = StaggerSeconds;
    private Vector2 _push;
    private bool _reelsLow;
    private SoldierFall? _fall;

    /// <param name="rig">Poses the skeleton.</param>
    /// <param name="skeleton">The body's skeleton.</param>
    /// <param name="bodyModel">Index of the body in the renderer's list of moving models.</param>
    /// <param name="rifleModel">Index of the rifle there. Its magazine follows it.</param>
    /// <param name="placement">Where they stand and what they do there.</param>
    public Soldier(SoldierRig rig, Skeleton skeleton, int bodyModel, int rifleModel, SoldierPlacement.Entry placement)
    {
        _rig = rig;
        _skeleton = skeleton;
        _route = placement.Route ?? [];
        _watchesPlayer = placement.WatchesPlayer;
        IsHostile = placement.Hostile;
        _isReserve = placement.Reserve;
        _post = new Vector2(placement.Position[0], placement.Position[1]);
        _postYaw = float.DegreesToRadians(placement.YawDegrees);
        _body = new DynamicModel(bodyModel, new Matrix4x4[skeleton.Joints.Length]) { RadiusMeters = 1.3f };
        _rifle = new DynamicModel(rifleModel, new Matrix4x4[1]) { RadiusMeters = 1.3f };
        _magazine = new DynamicModel(rifleModel + 1, new Matrix4x4[1]) { RadiusMeters = 1.3f };
        Models = rig.Unarmed ? [_body] : [_body, _rifle, _magazine];
        Reset();
    }

    /// <summary>Position (X, Z) in world meters.</summary>
    public Vector2 Position { get; private set; }

    /// <summary>Speed over the ground (X, Z) in meters per second.</summary>
    public Vector2 Velocity { get; private set; }

    /// <summary>Heading in radians: 0 faces +Z, positive turns toward +X.</summary>
    public float YawRadians { get; private set; }

    /// <summary>The way they face over the ground (X, Z).</summary>
    public Vector2 Facing => new(MathF.Sin(YawRadians), MathF.Cos(YawRadians));

    /// <summary>The soles in world meters, as of the last pose.</summary>
    public Vector3 Feet => _feet;

    /// <summary>Where they look from when they stand.</summary>
    public Vector3 Eye => _feet + new Vector3(0f, EyeMeters, 0f);

    /// <summary>The end of the barrel in world meters.</summary>
    public Vector3 Muzzle => _feet + Vector3.Transform(_rig.Muzzle, Quaternion.CreateFromAxisAngle(Vector3.UnitY, YawRadians));

    public SoldierRig Rig => _rig;

    public bool IsHostile { get; }

    /// <summary>Whether they only stand there for the player to see.</summary>
    internal bool WatchesPlayer => _watchesPlayer;

    /// <summary>Whether they come along wherever the player goes.</summary>
    internal bool Follows { get; set; }

    private const float FollowsAtMeters = 3.2f;
    private const float FollowMetersPerSecond = 3.1f;

    public float Health { get; private set; }

    public bool IsAlive => Health > 0f;

    /// <summary>Whether they are in the level at all. Whoever is not is neither drawn, heard nor hit.</summary>
    public bool IsPresent { get; private set; }

    internal bool CriesOnDeath { get; private set; }

    /// <summary>Whether they have a route instead of a post.</summary>
    public bool Patrols => _route.Length > 0;

    /// <summary>What the renderer draws: the body, the rifle and its magazine.</summary>
    public IReadOnlyList<DynamicModel> Models { get; }

    /// <summary>Starts over at the first place, unhurt.</summary>
    public void Reset()
    {
        Position = _post;
        YawRadians = _facing = _postYaw;
        Velocity = Vector2.Zero;
        IsPresent = !_isReserve;
        Follows = false;
        Health = IsPresent ? FullHealth : 0f;
        _fall = null;
        CriesOnDeath = false;
        _flinch = _spin = _pause = _looked = 0f;
        _staggered = StaggerSeconds;
        _next = 0;
        _way.Reset();
        _rig.Reset();
    }

    /// <summary>Takes them out of the level.</summary>
    internal void Leave()
    {
        Reset();
        IsPresent = false;
        Health = 0f;
    }

    /// <summary>Puts them into the level at a place of its own, unhurt.</summary>
    internal void Arrive(Vector2 place, float yawRadians, CollisionWorld world)
    {
        Reset();
        IsPresent = true;
        Health = FullHealth;
        Position = place;
        YawRadians = _facing = yawRadians;
        // Others look at the feet before the first pose.
        _feet = OnGround(place, world);
    }

    /// <summary>One step of an ordinary day: the route, or the post. The dead only fall.</summary>
    /// <param name="deltaSeconds">Length of the step.</param>
    /// <param name="world">What they walk on and around.</param>
    /// <param name="player">Where the player stands (X, Z).</param>
    /// <param name="grid">Leads them back after they have left their way. Without it they walk straight.</param>
    /// <param name="lookAt">Something that has caught their eye.</param>
    public void Update(float deltaSeconds, CollisionWorld world, Vector2 player, NavigationGrid? grid = null, Vector3? lookAt = null)
    {
        if (_fall is SoldierFall fall)
        {
            if (fall.Seconds < FallSeconds)
            {
                _fall = fall with { Seconds = fall.Seconds + deltaSeconds };
                Pose(new SoldierMotion(OnGround(Position, world), YawRadians) { Fall = _fall }, deltaSeconds, world);
            }

            return;
        }

        if (Follows && grid is not null)
        {
            if (Vector2.Distance(player, Position) > FollowsAtMeters && Walk(player, FollowMetersPerSecond, deltaSeconds, world, grid) is Vector2 way)
            {
                _facing = MathF.Atan2(way.X, way.Y);
            }
            else
            {
                Halt(deltaSeconds, world);
            }
        }
        else if (_watchesPlayer)
        {
            lookAt = WatchPlayer(player, world);
        }
        else if (Patrols)
        {
            Patrol(deltaSeconds, world, grid);
        }
        else if (grid is not null && Vector2.Distance(Position, _post) > 0.3f)
        {
            if (Walk(_post, PatrolMetersPerSecond, deltaSeconds, world, grid) is Vector2 back)
            {
                _facing = MathF.Atan2(back.X, back.Y);
            }
        }
        else
        {
            // On a post they look over the place in front of them.
            Halt(deltaSeconds, world);
            _looked += deltaSeconds;
            _facing = _postYaw + (MathF.Sin(_looked * 0.45f) * 0.65f);
        }

        TurnTowards(_facing, deltaSeconds);
        Act(new SoldierMotion { LookAt = lookAt }, deltaSeconds, world);
    }

    /// <summary>Steps towards a place, around whatever stands between.</summary>
    /// <returns>The direction moved, or null when they are there or cannot get any nearer.</returns>
    public Vector2? Walk(Vector2 goal, float speed, float deltaSeconds, CollisionWorld world, NavigationGrid grid)
    {
        if (_way.Next(grid, Position, goal, deltaSeconds) is not Vector2 corner)
        {
            return null;
        }

        Vector2 to = corner - Position;
        float left = to.Length();
        // They slow down on the last few steps.
        float most = _way.IsOnLastStretch ? MathF.Min(speed, 0.7f + (3.5f * left)) : speed;
        return Move(to * (most / left), deltaSeconds, world);
    }

    /// <summary>Speeds up or slows down towards this velocity and moves.</summary>
    /// <returns>The direction moved, or null when something is in the way or they stand.</returns>
    public Vector2? Move(Vector2 velocity, float deltaSeconds, CollisionWorld world)
    {
        Vector2 change = velocity - Velocity;
        float most = Acceleration * deltaSeconds;
        Velocity += change.Length() > most ? change * (most / change.Length()) : change;
        Vector2 before = Position;
        Shift(Velocity * deltaSeconds, world);
        Vector2 moved = Position - before;
        if (moved.Length() < MathF.Max(1e-5f, Velocity.Length() * deltaSeconds * 0.05f))
        {
            Velocity = Vector2.Zero;
            return null;
        }

        return Vector2.Normalize(moved);
    }

    /// <summary>Takes the couple of steps it needs to come to a stop.</summary>
    public Vector2? Halt(float deltaSeconds, CollisionWorld world) =>
        Velocity.Length() > 0.05f ? Move(Vector2.Zero, deltaSeconds, world) : null;

    /// <summary>Moves by this much without a step of their own, to make room.</summary>
    public void Shift(Vector2 by, CollisionWorld world) =>
        Position = world.ResolveHorizontalMovement(Position, by, RadiusMeters, HeightMeters);

    /// <summary>The body starts to turn, turns and settles; it has weight.</summary>
    /// <returns>How far it still had to go, in radians.</returns>
    public float TurnTowards(float yaw, float deltaSeconds)
    {
        float left = SoldierMovement.Wrap(yaw - YawRadians);
        float going = _spin * left > 0f ? MathF.Abs(_spin) : 0f;
        float most = MathF.Min(TurnRadiansPerSecond, going + (TurnAcceleration * deltaSeconds)) * deltaSeconds;
        float step = MathF.CopySign(MathF.Min(MathF.Abs(left) * (1f - MathF.Exp(-9f * deltaSeconds)), most), left);
        _spin = step / deltaSeconds;
        YawRadians += step;
        return MathF.Abs(left);
    }

    /// <summary>Poses the body where it stands now. The place, the heading and the flinching are filled in.</summary>
    public void Act(in SoldierMotion motion, float deltaSeconds, CollisionWorld world)
    {
        _flinch = MathF.Max(0f, _flinch - (deltaSeconds * FlinchPerSecond));
        Pose(motion with { Position = OnGround(Position, world), YawRadians = YawRadians, Flinch = _flinch }, deltaSeconds, world);
    }

    /// <summary>Poses the body wherever a film puts it, on a floor of the film's own.</summary>
    internal void Stand(Vector3 feet, float yawRadians, in SoldierMotion motion, float deltaSeconds, Func<Vector2, float> floor)
    {
        (Position, YawRadians) = (new Vector2(feet.X, feet.Z), yawRadians);
        Pose(motion with { Position = feet, YawRadians = yawRadians }, deltaSeconds, floor);
    }

    /// <summary>Whether they still reel from a hit.</summary>
    public bool IsStaggering => IsAlive && _staggered < StaggerSeconds;

    /// <summary>One step of reeling: a few steps away from the shot, doubled over, and up again.</summary>
    public void Stagger(float deltaSeconds, CollisionWorld world)
    {
        _staggered += deltaSeconds;
        float stumble = _reelsLow ? 0f : 1f - SoldierMovement.Smooth(_staggered, 0.25f, StumbleSeconds);
        Move(_push * (StumbleMetersPerSecond * stumble), deltaSeconds, world);
        (float sin, float cos) = MathF.SinCos(YawRadians);
        var push = new Vector2((cos * _push.X) - (sin * _push.Y), (sin * _push.X) + (cos * _push.Y));
        Act(new SoldierMotion { Crouch = _reelsLow, Stagger = new SoldierStagger(push, _staggered) }, deltaSeconds, world);
    }

    /// <summary>Makes them duck, as from a bullet close by.</summary>
    public void Startle(float amount) => _flinch = MathF.Max(_flinch, amount);

    /// <summary>Distance along a ray to a living body, and whether it meets the head.</summary>
    public (float Distance, bool IsHead)? Raycast(Vector3 origin, Vector3 direction)
    {
        if (!IsAlive)
        {
            return null;
        }

        Quaternion back = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -YawRadians);
        return _rig.Raycast(Vector3.Transform(origin - _feet, back), Vector3.Transform(direction, back));
    }

    /// <summary>Applies damage. Returns whether it was fatal.</summary>
    /// <param name="damage">Health lost, from 100.</param>
    /// <param name="isHead">Whether it hit the head.</param>
    /// <param name="from">Where the shot came from, in world meters.</param>
    /// <param name="world">Decides whether there is room to fall.</param>
    public bool TakeHit(float damage, bool isHead, Vector3 from, CollisionWorld world)
    {
        if (!IsAlive)
        {
            return false;
        }

        Health = MathF.Max(0f, Health - damage);
        if (IsAlive)
        {
            var away = Position - new Vector2(from.X, from.Z);
            _push = away.LengthSquared() > 1e-6f ? Vector2.Normalize(away) : -Facing;
            _staggered = 0f;
            _reelsLow = _rig.IsKneeling;
            return false;
        }

        CriesOnDeath = damage < FullHealth;
        SoldierDeath death = _rig.IsKneeling ? SoldierDeath.Crouching : ChooseDeath(isHead, from);
        Vector2 travel = _rig.DeathTravel(death) * 1.4f;
        (float sin, float cos) = MathF.SinCos(YawRadians);
        Vector2 end = Position + new Vector2((cos * travel.X) + (sin * travel.Y), (cos * travel.Y) - (sin * travel.X));
        _fall = new SoldierFall(death, 0f, world.IsBlocked(end, 0.4f, HeightMeters) ? 0.15f : 1f);
        return true;
    }

    // The death that fits where the shot came from.
    private SoldierDeath ChooseDeath(bool isHead, Vector3 from)
    {
        Vector3 to = Vector3.Transform(from - _feet, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -YawRadians));
        return to.X < -MathF.Abs(to.Z) ? SoldierDeath.Right
            : to.Z > 0f ? (isHead ? SoldierDeath.FrontHead : SoldierDeath.Front)
            : isHead ? SoldierDeath.BackHead : SoldierDeath.Back;
    }

    /// <summary>Poses the body for any motion and hands the result to the renderer.</summary>
    private void Pose(in SoldierMotion motion, float deltaSeconds, CollisionWorld world) =>
        // Kept as one delegate so that posing allocates nothing.
        Pose(motion, deltaSeconds, _groundHeight ??= world.GroundHeight);

    private void Pose(in SoldierMotion motion, float deltaSeconds, Func<Vector2, float> groundHeight)
    {
        _rig.Update(motion, deltaSeconds, groundHeight);
        _feet = motion.Position;
        Matrix4x4 place = Matrix4x4.CreateRotationY(motion.YawRadians) * Matrix4x4.CreateTranslation(motion.Position);
        _skeleton.WritePalette(_rig.Global, place, _body.Matrices);
        _body.Centre = motion.Position + (Vector3.UnitY * (HeightMeters / 2f));
        if (_rig.Unarmed) return;
        _rifle.Matrices[0] = _rig.Rifle.ToMatrix() * place;
        _magazine.Matrices[0] = _rig.Magazine.ToMatrix() * place;
        _rifle.Centre = _magazine.Centre = _body.Centre;
    }

    private static Vector3 OnGround(Vector2 place, CollisionWorld world) => new(place.X, world.GroundHeight(place), place.Y);

    private Vector3? WatchPlayer(Vector2 player, CollisionWorld world)
    {
        Vector2 to = player - Position;
        if (to.Length() > WatchMeters)
        {
            _facing = _postYaw;
            return null;
        }

        float bearing = MathF.Atan2(to.X, to.Y);
        if (MathF.Abs(SoldierMovement.Wrap(bearing - _facing)) > WatchTurnRadians)
        {
            _facing = bearing;
        }

        return OnGround(player, world) + new Vector3(0f, PlayerEyeMeters, 0f);
    }

    private void Patrol(float deltaSeconds, CollisionWorld world, NavigationGrid? grid)
    {
        float[] point = _route[_next];
        var stop = new Vector2(point[0], point[1]);
        float left = Vector2.Distance(stop, Position);
        float speed = 0f;
        if (_pause > 0f)
        {
            // Stands and looks round, and the feet step after the body.
            _pause -= deltaSeconds;
            _looked += deltaSeconds;
            _facing += MathF.Sin(_looked * 1.5f) * deltaSeconds * 0.6f;
        }
        else if (left < ArrivalMeters)
        {
            _next = (_next + 1) % _route.Length;
            _pause = point.Length > 2 ? point[2] : 0f;
            // A corner without a pause is taken at full speed.
            speed = _pause > 0f ? 0f : MathF.Min(Velocity.Length(), PatrolMetersPerSecond);
        }
        else
        {
            Vector2 to = (grid is null ? stop : _way.Next(grid, Position, stop, deltaSeconds) ?? stop) - Position;
            _facing = MathF.Atan2(to.X, to.Y);
            float turned = MathF.Cos(SoldierMovement.Wrap(_facing - YawRadians));
            // They come round to the way before they set off along it.
            speed = PatrolMetersPerSecond * MathF.Max(0f, turned);
            if (point.Length > 2)
            {
                speed = MathF.Min(speed, 0.3f + (1.5f * left));
            }
        }

        Move(Facing * speed, deltaSeconds, world);
    }
}
