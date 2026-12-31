using System.Numerics;
using Dustline.Engine.Animation;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Scene;
using Dustline.Game.Characters.Soldiers;

namespace Dustline.Game.World;

/// <summary>
/// Whoever is only in the films of the raid: the people at the headquarters, and Kestrel with the truck that brings him.
/// </summary>
public sealed class RaidCast
{
    /// <summary>Middle of the headquarters' floor: deep under the outpost, where neither sun nor bullets reach.</summary>
    public static readonly Vector3 Room = new(0f, -14f, 0f);

    private const float EyesOverFeetMeters = 1.62f;
    private const float WalkMetersPerSecond = 1.25f;
    // The truck: how far it comes and how long it takes to stop.
    private const float DriveMeters = 17f;
    private const float DriveSeconds = 4.2f;
    private const float StopsBeforeBarrierMeters = 5.6f;
    private const float AxleApartMeters = 2f;
    // In the truck's own space: the floor of its bed, and its open end.
    private const float BedHeightMeters = 1.3f;
    private const float WaitsAt = -2.3f;
    private const float EdgeAt = -3.72f;
    private const float LandsAt = -5f;
    // When he gets up, leaves the bed, is down, and walks on.
    private const float RisesAfter = DriveSeconds + 0.1f;
    private const float LeapsAfter = DriveSeconds + 1.55f;
    private const float FallSeconds = 0.62f;
    private const float LandedAfter = LeapsAfter + FallSeconds;
    private const float WalksAfter = LandedAfter + 0.75f;
    private const float PlaneMetersPerSecondSquared = 9.8f;
    private const float SecondPictureAfter = DriveSeconds - 0.5f;

    /// <summary>How long the way there is shown.</summary>
    internal const float ArrivalSeconds = WalksAfter + 1.4f;

    private readonly RaidPlan.Office _office;
    private readonly string[] _mouths;
    private readonly TruckFigure _truck;
    private readonly Vector2[] _road;
    private readonly DynamicModel[] _officeModels;
    private readonly DynamicModel[] _roadModels;
    private RaidPlan.RadioLine? _spoken;
    private float _walked;
    private float _engine;
    private Vector3 _truckPlace;
    private float _truckYaw;
    private Matrix4x4 _truckWorld = Matrix4x4.Identity;
    private Vector2 _wayOut;
    private bool _hasLanded;
    private bool _hasStopped;

    private RaidCast(RaidPlan.Office office, string[] mouths, Soldier[] people, Soldier jumper, TruckFigure truck, Vector2[] road)
    {
        (_office, _mouths, People, Jumper, _truck, _road) = (office, mouths, people, jumper, truck, road);
        _officeModels = [.. people.SelectMany(person => person.Models)];
        _roadModels = [.. truck.Models, .. jumper.Models];
        Models = [.. _officeModels, .. _roadModels];
    }

    /// <summary>Everybody at the headquarters, in the order of the plan. The last one is Kestrel, who comes in.</summary>
    public IReadOnlyList<Soldier> People { get; }

    /// <summary>Kestrel in full kit.</summary>
    public Soldier Jumper { get; }

    /// <summary>All there is to draw, in any of the films.</summary>
    public IReadOnlyList<DynamicModel> Models { get; }

    /// <summary>Middle of the truck on the ground.</summary>
    public Vector3 TruckPlace => _truckPlace;

    /// <summary>Loads the people and the lips' movement for what they say.</summary>
    /// <param name="assetsRoot">The assets directory.</param>
    /// <param name="level">Whose road the truck comes along.</param>
    /// <param name="characters">Models are added to theirs, and Kestrel is taken from them.</param>
    /// <param name="pieces">Has the truck.</param>
    public static RaidCast Load(string assetsRoot, LevelData level, OutpostCharacters characters, SetPieces pieces)
    {
        RaidPlan plan = RaidPlan.Load(assetsRoot, level.Name);
        RaidPlan.Office office = plan.Headquarters!;
        List<LoadedModelAsset> models = characters.Models;
        string[] missing = [.. office.People.Select(person => person.ModelId).Distinct(StringComparer.Ordinal).Where(id => models.All(model => model.AssetPath != id))];
        var loaded = new LoadedModelAsset[missing.Length];
        Parallel.For(0, missing.Length, i =>
            loaded[i] = GlbModelLoader.LoadFromFile(Path.Combine(assetsRoot, "Models", "Characters", missing[i] + ".glb"), missing[i]));
        models.AddRange(loaded);

        Soldier Hire(string model, float yawDegrees, bool isUnarmed, float startSeconds)
        {
            int body = models.FindIndex(asset => asset.AssetPath == model);
            Skeleton bones = models[body].Skeleton!;
            var rig = new SoldierRig(bones, models[0].Skeleton!, characters.Grip, characters.Clips, startSeconds, isUnarmed);
            return new Soldier(rig, bones, body, rifleModel: 0, new SoldierPlacement.Entry(model, [0f, 0f], yawDegrees, Unarmed: isUnarmed));
        }

        Soldier[] people = [.. office.People.Select((person, i) => Hire(person.ModelId, person.YawDegrees, isUnarmed: true, i * 2.9f))];
        var lips = File.ReadLines(Path.Combine(assetsRoot, "Maps", "Headquarters", "mouths.txt")).Select(line => line.Split(' ')).ToDictionary(line => line[0], line => line[1]);
        string[] mouths = [.. office.Shots.Select(shot => lips[shot.Line!.Voice])];
        Vector2[] road = [.. (plan.Arrival.Length > 0 ? plan.Arrival : [.. level.Environment.Roads[0].Points.Reverse()]).Select(point => new Vector2(point[0], point[1]))];
        var barriers = level.Environment.Props;
        Vector2 barrier = plan.Arrival.Length > 0 ? road[^1] : new Vector2(barriers.Average(prop => prop.X), barriers.Average(prop => prop.Z));
        return new RaidCast(office, mouths, people, Hire(office.People[^1].ModelId, 0f, isUnarmed: false, 0f), pieces.CreateTruck(), WayOf(road, barrier));
    }

    /// <summary>What is drawn at this moment of the film.</summary>
    internal ReadOnlySpan<DynamicModel> Shown(RaidScene scene) =>
        scene.IsInBriefing ? _officeModels : scene.IsArriving || scene.IsDropping ? _roadModels : [];

    internal void Reset()
    {
        foreach (Soldier person in People)
        {
            person.Reset();
        }

        Jumper.Reset();
        _spoken = null;
        _walked = _engine = 0f;
        _hasLanded = _hasStopped = false;
        _wayOut = default;
    }

    internal void Update(RaidScene scene, float deltaSeconds, OutpostSession session)
    {
        if (scene.IsInBriefing)
        {
            Brief(scene, deltaSeconds, session);
        }
        else if (scene.IsArriving)
        {
            Arrive(scene.PartSeconds, deltaSeconds, session);
        }
        else if (scene.IsDropping)
        {
            // Where the player is about to stand, facing their way.
            Vector2 at = session.Player.Position;
            var feet = new Vector3(at.X, session.CollisionWorld.GroundHeight(at), at.Y);
            Jumper.Stand(feet, MathF.PI - session.Player.YawRadians, new SoldierMotion { Crouch = scene.PartSeconds < 0.5f }, deltaSeconds, session.CollisionWorld.GroundHeight);
        }
    }

    // Nobody walks but Kestrel. Everybody looks at whoever speaks, and they at Kestrel.
    private void Brief(RaidScene scene, float deltaSeconds, OutpostSession session)
    {
        RaidPlan.Shot shot = _office.Shots[scene.ShotNumber];
        if (scene.Line is RaidPlan.RadioLine line && line != _spoken)
        {
            session.Combat!.Sounds.Speak(line.Voice, isOverRadio: false);
            _spoken = line;
        }

        int kestrel = People.Count - 1;
        int before = scene.ShotNumber > 0 ? _office.Shots[scene.ShotNumber - 1].Speaker : 0;
        for (int i = 0; i < People.Count; i++)
        {
            RaidPlan.Person person = _office.People[i];
            var place = new Vector2(person.Position[0], person.Position[1]);
            float yaw = float.DegreesToRadians(person.YawDegrees);
            if (i == kestrel)
            {
                (place, yaw) = WalkIn(place, yaw, deltaSeconds);
            }

            int seen = i != shot.Speaker ? shot.Speaker : i == kestrel ? before : kestrel;
            bool speaks = i == shot.Speaker && scene.Line is not null;
            People[i].Rig.Speak(speaks ? OpenAt(_mouths[scene.ShotNumber], scene.LineSeconds) : 0f, deltaSeconds);
            bool wasOnFoot = People[i].Rig.Stepped;
            People[i].Stand(Room + new Vector3(place.X, 0f, place.Y), yaw, new SoldierMotion
            {
                LookAt = Room + new Vector3(_office.People[seen].Position[0], EyesOverFeetMeters, _office.People[seen].Position[1]),
                Gesture = speaks && shot.HasGesture ? 1f : 0f
            }, deltaSeconds, static _ => Room.Y);
            if (i == kestrel && People[i].Rig.Stepped && !wasOnFoot && _walked < 1f)
            {
                session.Combat!.Sounds.PlayAt(session.Combat.Sounds.Take(["step0", "step1", "step2", "step3"]), People[i].Feet, 0.5f, 6f);
            }
        }
    }

    private (Vector2 Place, float Yaw) WalkIn(Vector2 to, float yawThere, float deltaSeconds)
    {
        var from = new Vector2(_office.EntersFrom[0], _office.EntersFrom[1]);
        Vector2 way = to - from;
        float length = way.Length();
        _walked = MathF.Min(1f, _walked + (deltaSeconds * MathF.Min(WalkMetersPerSecond, 0.15f + (2.2f * length * (1f - _walked))) / length));
        float ahead = MathF.Atan2(way.X, way.Y);
        float round = EnvironmentMeshBuilder.SmoothStep(_walked, 0.85f, 1f);
        return (from + (way * _walked), ahead + (SoldierMovement.Wrap(yawThere - ahead) * round));
    }

    /// <summary>How far the mouth is open: 25 levels a second, from 0 to f.</summary>
    private static float OpenAt(string levels, float seconds)
    {
        float at = seconds * 25f;
        int index = (int)at;
        if (at < 0f || index >= levels.Length - 1)
        {
            return 0f;
        }

        return float.Lerp(Convert.ToInt32(levels.Substring(index, 1), 16), Convert.ToInt32(levels.Substring(index + 1, 1), 16), at - index) / 15f;
    }

    private void Arrive(float seconds, float deltaSeconds, OutpostSession session)
    {
        Audio.SoundCues sounds = session.Combat!.Sounds;
        Func<Vector2, float> ground = session.CollisionWorld.GroundHeight;
        float part = MathF.Min(1f, seconds / DriveSeconds);
        // It brakes evenly all the way.
        float rolled = DriveMeters * part * (2f - part);
        Vector2 middle = AlongRoad(rolled);
        Vector2 front = AlongRoad(rolled + AxleApartMeters);
        Vector2 rear = AlongRoad(rolled - AxleApartMeters);
        Vector2 ahead = Vector2.Normalize(front - rear);
        _truckYaw = MathF.Atan2(ahead.X, ahead.Y);
        float rise = ground(front) - ground(rear);
        // Whoever brakes, nods, and rocks back once it stands.
        float nod = part < 1f ? 0.02f * part : 0.035f * MathF.Exp(-2.6f * (seconds - DriveSeconds)) * MathF.Cos(7f * (seconds - DriveSeconds));
        _truckPlace = new Vector3(middle.X, (ground(front) + ground(rear)) / 2f, middle.Y);
        _truckWorld = Matrix4x4.CreateRotationX(nod - MathF.Atan2(rise, 2f * AxleApartMeters)) * Matrix4x4.CreateRotationY(_truckYaw) * Matrix4x4.CreateTranslation(_truckPlace);
        _truck.Place(_truckWorld, rolled);

        _engine -= deltaSeconds;
        if (_engine <= 0f)
        {
            _engine = 1.7f;
            sounds.PlayAt("engine", _truckPlace, 1f, 14f);
        }

        if (part < 1f)
        {
            session.Combat.Effects.Dust(new Vector3(rear.X, _truckPlace.Y + 0.25f, rear.Y), new Vector3(-ahead.X, 0.2f, -ahead.Y) * (1.5f * (1f - part)), 0.35f * (1f - part));
        }
        else if (!_hasStopped)
        {
            _hasStopped = true;
            sounds.PlayAt("skid", _truckPlace, 0.35f, 10f);
        }

        Jump(seconds, deltaSeconds, session, ahead);
    }

    // He waits in the bed, comes to its end, jumps down, goes into his knees and walks on.
    private void Jump(float seconds, float deltaSeconds, OutpostSession session, Vector2 ahead)
    {
        Func<Vector2, float> ground = session.CollisionWorld.GroundHeight;
        float back = MathF.Atan2(-ahead.X, -ahead.Y);
        Vector3 InTruck(float z) => Vector3.Transform(new Vector3(0f, BedHeightMeters, z), _truckWorld);
        Vector3 feet;
        float yaw = back;
        // Under the canvas he keeps his head down.
        bool isLow = seconds < LeapsAfter;
        if (seconds < LeapsAfter)
        {
            feet = InTruck(float.Lerp(WaitsAt, EdgeAt, EnvironmentMeshBuilder.SmoothStep(seconds, RisesAfter + 0.35f, LeapsAfter - 0.05f)));
        }
        else
        {
            Vector3 edge = InTruck(EdgeAt);
            Vector3 down = InTruck(LandsAt);
            down.Y = ground(new Vector2(down.X, down.Z));
            float fall = MathF.Min(FallSeconds, seconds - LeapsAfter);
            // Up a little first, so that he comes down with his full weight just in time.
            float up = ((down.Y - edge.Y) / FallSeconds) + (0.5f * PlaneMetersPerSecondSquared * FallSeconds);
            feet = Vector3.Lerp(edge, down, fall / FallSeconds);
            feet.Y = edge.Y + (up * fall) - (0.5f * PlaneMetersPerSecondSquared * fall * fall);
            isLow = fall < 0.12f || (seconds > LandedAfter - 0.12f && seconds < LandedAfter + 0.35f);
            if (seconds >= LandedAfter)
            {
                if (!_hasLanded)
                {
                    _hasLanded = true;
                    session.Combat!.Sounds.PlayAt("land", down, 0.9f, 10f);
                    session.Combat.Effects.Dust(down + new Vector3(0f, 0.15f, 0f), new Vector3(0.4f, 0.3f, 0f), 0.4f);
                    session.Combat.Effects.Dust(down + new Vector3(0f, 0.15f, 0f), new Vector3(-0.4f, 0.3f, 0f), 0.4f);
                }

                // Round the truck, towards the outpost.
                float turned = back + (MathF.PI * 0.62f * EnvironmentMeshBuilder.SmoothStep(seconds, WalksAfter - 0.35f, WalksAfter + 0.5f));
                float speed = 2f * EnvironmentMeshBuilder.SmoothStep(seconds, WalksAfter, WalksAfter + 0.5f);
                _wayOut += new Vector2(MathF.Sin(turned), MathF.Cos(turned)) * (speed * deltaSeconds);
                var at = new Vector2(down.X + _wayOut.X, down.Z + _wayOut.Y);
                feet = new Vector3(at.X, ground(at), at.Y);
                yaw = turned;
            }
        }

        float floor = feet.Y;
        bool isOnGround = seconds >= LandedAfter;
        Jumper.Stand(feet, yaw, new SoldierMotion { Crouch = isLow }, deltaSeconds, isOnGround ? ground : _ => floor);
    }

    /// <summary>First the truck as it comes round the bend, then its open end from beside the road.</summary>
    internal FirstPersonCamera ArrivalCamera(float seconds, Func<Vector2, float> ground)
    {
        Vector2 stop = AlongRoad(DriveMeters);
        Vector2 ahead = Vector2.Normalize(AlongRoad(DriveMeters + AxleApartMeters) - AlongRoad(DriveMeters - AxleApartMeters));
        var side = new Vector2(ahead.Y, -ahead.X);
        if (seconds < SecondPictureAfter)
        {
            Vector2 at = stop + (ahead * 7.2f) + (side * 0.9f);
            var from = new Vector3(at.X, ground(at) + 1.75f, at.Y);
            return RaidScene.LookAt(from, Vector3.Lerp(_truckPlace + new Vector3(0f, 1.6f, 0f), new Vector3(stop.X, ground(stop) + 1.6f, stop.Y), 0.25f), 44f);
        }

        Vector2 place = stop - (ahead * 8.2f) + (side * 3.1f);
        var eye = new Vector3(place.X, ground(place) + 0.9f, place.Y);
        Vector2 tail = stop - (ahead * 4.3f);
        return RaidScene.LookAt(eye, new Vector3(tail.X, ground(tail) + 1.35f, tail.Y), 52f);
    }

    private Vector2 AlongRoad(float meters)
    {
        for (int i = 1; i < _road.Length; i++)
        {
            float length = Vector2.Distance(_road[i - 1], _road[i]);
            if (meters <= length || i == _road.Length - 1)
            {
                return Vector2.Lerp(_road[i - 1], _road[i], meters / length);
            }

            meters -= length;
        }

        return _road[^1];
    }

    /// <summary>The road from where the truck is first seen, its corners rounded, to beyond the barrier.</summary>
    private static Vector2[] WayOf(Vector2[] road, Vector2 barrier)
    {
        // Corners cut twice bend like a road.
        for (int round = 0; round < 3; round++)
        {
            road = [road[0], .. road.Zip(road.Skip(1)).SelectMany(pair => new[] { Vector2.Lerp(pair.First, pair.Second, 0.25f), Vector2.Lerp(pair.First, pair.Second, 0.75f) }), road[^1]];
        }

        int nearest = Enumerable.Range(0, road.Length).MinBy(i => Vector2.Distance(road[i], barrier));
        float back = StopsBeforeBarrierMeters + DriveMeters;
        int first = nearest;
        while (first > 0 && back > 0f)
        {
            float length = Vector2.Distance(road[first], road[first - 1]);
            if (length > back)
            {
                return [Vector2.Lerp(road[first], road[first - 1], back / length), .. road[first..]];
            }

            back -= length;
            first--;
        }

        return road[first..];
    }
}
