using System.Numerics;
using System.Text.Json.Serialization;
using Dustline.Engine.Core;

namespace Dustline.Game.World;

/// <summary>What finishes a step of the raid.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RaidGoal>))]
public enum RaidGoal
{
    /// <summary>Get there.</summary>
    Reach,

    /// <summary>Open a supply crate.</summary>
    Supply,

    /// <summary>Throw something and let it go off.</summary>
    Throw,

    /// <summary>Nobody near the place is left standing.</summary>
    Clear,

    /// <summary>Take what lies there.</summary>
    Take,

    /// <summary>Look straight at it from afar.</summary>
    Photograph,

    /// <summary>Work at the computer there, which switches the cameras off.</summary>
    Computer,

    /// <summary>Leave a charge there and let it go off.</summary>
    Destroy,

    /// <summary>Stay near for some time while everybody comes.</summary>
    Hold,

    /// <summary>Set somebody free who follows from then on.</summary>
    Free,

    /// <summary>Leave from there.</summary>
    Board
}

/// <summary>The raid on a level: its steps, its words and where its things stand, from its <c>raid.json</c>.</summary>
public sealed class RaidPlan
{
    /// <summary>One line over the radio.</summary>
    /// <param name="Voice">The recording.</param>
    /// <param name="Speaker">Whose name is shown.</param>
    /// <param name="Words">What is shown while they speak.</param>
    /// <param name="Seconds">How long, with a breath after it.</param>
    public sealed record RadioLine(string Voice, string Speaker, string Words, float Seconds);

    /// <summary>One step.</summary>
    /// <param name="Goal">What finishes it.</param>
    /// <param name="Text">What the screen says.</param>
    /// <param name="Position">Where, as [x, z].</param>
    /// <param name="RadiusMeters">How near is near enough.</param>
    /// <param name="Prompt">What the E key does there.</param>
    /// <param name="Note">What is shown while a charge burns.</param>
    /// <param name="Seconds">The time of a charge, or how long to stay.</param>
    /// <param name="Radio">What is said once it is done.</param>
    /// <param name="Calls">How many come running once it is done.</param>
    /// <param name="CutsCameras">Whether work at this computer switches the cameras off.</param>
    public sealed record Step(RaidGoal Goal, string Text, float[] Position, float RadiusMeters, string Prompt = "", string Note = "",
        float Seconds = 0f, RadioLine[]? Radio = null, bool CutsCameras = true, int Calls = 0)
    {
        public Vector2 Place => new(Position[0], Position[1]);
    }

    /// <summary>One picture of the way in.</summary>
    /// <param name="From">Where the camera stands [x, y, z].</param>
    /// <param name="To">Where it looks.</param>
    /// <param name="Slide">How it moves, in meters a second.</param>
    /// <param name="Seconds">How long it lasts.</param>
    /// <param name="ViewDegrees">How much it sees from top to bottom.</param>
    /// <param name="Line">What is said meanwhile.</param>
    /// <param name="Speaker">Which of the people at the headquarters says it.</param>
    /// <param name="HasGesture">Whether they raise a hand while they speak.</param>
    public sealed record Shot(float[] From, float[] To, float[] Slide, float Seconds, float ViewDegrees, RadioLine? Line = null, int Speaker = 0, bool HasGesture = false);

    /// <summary>Somebody at the headquarters.</summary>
    /// <param name="ModelId">Their model.</param>
    /// <param name="Position">Where they stand in the room, as [x, z].</param>
    /// <param name="YawDegrees">Which way they face.</param>
    public sealed record Person(string ModelId, float[] Position, float YawDegrees);

    /// <summary>The briefing at the headquarters. Places are the room's own, from the middle of its floor.</summary>
    /// <param name="People">Everybody there. The last one is Kestrel.</param>
    /// <param name="EntersFrom">Where Kestrel comes in, as [x, z].</param>
    /// <param name="Shots">One picture for every line.</param>
    public sealed record Office(Person[] People, float[] EntersFrom, Shot[] Shots);

    /// <summary>What the mission is called on the screen, and the line under it.</summary>
    public string Name { get; init; } = "";

    /// <summary>What kind of mission it is.</summary>
    public string Line { get; init; } = "";

    /// <summary>File name of the level's model and boxes.</summary>
    public string Level { get; init; } = "";

    /// <summary>Where the player starts: [x, z, degrees to the right of north].</summary>
    public float[] Start { get; init; } = [0f, 26f, 0f];

    /// <summary>The way of the truck in the first film, up to where it cannot go on. Empty for the first road and its barrier.</summary>
    public float[][] Arrival { get; init; } = [];

    public string[] Briefing { get; init; } = [];

    public Shot[] Opening { get; init; } = [];

    /// <summary>The briefing in pictures, before the way in.</summary>
    public Office? Headquarters { get; init; }

    /// <summary>What is said over the radio as soon as the player can move.</summary>
    public RadioLine[] Radio { get; init; } = [];

    /// <summary>What is said on the way home.</summary>
    public RadioLine? ClosingLine { get; init; }

    /// <summary>From where the way out is seen [x, y, z].</summary>
    public float[] ClosingFrom { get; init; } = [];

    public string Location { get; init; } = "";

    public string Environment { get; init; } = "";

    /// <summary>What came of it, for the page after the raid.</summary>
    public string[] Outcome { get; init; } = [];

    /// <summary>Middle of the fuel truck [x, z].</summary>
    public float[] Truck { get; init; } = [];

    public float TruckYawDegrees { get; init; }

    /// <summary>More trucks: [x, z, degrees].</summary>
    public float[][] Trucks { get; init; } = [];

    /// <summary>All trucks that can be blown up.</summary>
    internal IReadOnlyList<float[]> AllTrucks => Truck.Length == 2 ? [[Truck[0], Truck[1], TruckYawDegrees], .. Trucks] : Trucks;

    /// <summary>Tables with something to take, one for every such step.</summary>
    internal IEnumerable<float[]> Tables => Steps.Where(step => step.Goal == RaidGoal.Take).Select(step => step.Position);

    /// <summary>Security cameras: [x, z, degrees], where 0 faces +Z.</summary>
    public float[][] Cameras { get; init; } = [];

    /// <summary>Computers somebody can work at: [x, z, degrees]. At 0 the screen faces +Z.</summary>
    public float[][] Computers { get; init; } = [];

    /// <summary>Doors of houses, by their hinge, as [x, z, degrees]. They open for whoever comes near.</summary>
    public float[][] Doors { get; init; } = [];

    /// <summary>Supply crates, as [x, z, degrees]. The first holds the third gun of the rack, and so on; the second a silencer as well.</summary>
    public float[][] Crates { get; init; } = [];

    /// <summary>Where reinforcements come from, as [x, z]. Without any, the places of Outpost 07.</summary>
    public float[][] Reinforcements { get; init; } = [];

    public Step[] Steps { get; init; } = [];

    /// <summary>Every mission in its order, by the name of its folder.</summary>
    public static readonly string[] Missions = ["Outpost07", "SaltFlats", "Quarry", "PumpStation", "Northgate"];

    /// <summary>The training ground, which is not one of the missions.</summary>
    public const string Training = "Training";

    /// <summary>Whether a level of this name has a plan.</summary>
    public static bool IsKnown(string mission) => mission == Training || Missions.Contains(mission);

    /// <summary>Loads the plan of a mission.</summary>
    public static RaidPlan Load(string assetsRoot, string mission = "Outpost07") =>
        JsonConfigurationLoader.Load<RaidPlan>(Path.Combine(assetsRoot, "Maps", mission, "raid.json"), static (plan, path) =>
        {
            static bool IsPoint(float[]? point) => point?.Length == 2 && point.All(float.IsFinite);
            void Require(bool isRight, string field, string reason)
            {
                if (!isRight)
                {
                    throw new ConfigurationValidationException(path, field, reason);
                }
            }

            Require(plan.Truck.Length == 0 || (IsPoint(plan.Truck) && float.IsFinite(plan.TruckYawDegrees)), nameof(Truck), "The truck needs an [x, z] place and a heading.");
            Require(plan.Level.Length > 0 && plan.Name.Length > 0, nameof(Level), "A mission needs a level and a name.");
            Require(plan.Arrival.Length != 1 && plan.Arrival.All(IsPoint), nameof(Arrival), "The way of the truck needs at least two [x, z] points.");
            static bool IsPlace(float[]? place) => place?.Length == 3 && place.All(float.IsFinite);
            static bool IsShot(Shot shot) => IsPlace(shot.From) && IsPlace(shot.To) && IsPlace(shot.Slide) && shot.Seconds > 0f && shot.ViewDegrees is > 5f and < 120f;
            static bool IsLine(RadioLine line) => line.Seconds > 0f && !string.IsNullOrWhiteSpace(line.Voice);
            Require(IsPlace(plan.ClosingFrom) && plan.Opening.All(IsShot), nameof(Opening), "Every picture needs three places, seconds and a view.");
            Require(plan.Radio.All(IsLine) && (plan.ClosingLine is null || IsLine(plan.ClosingLine)), nameof(Radio), "Every radio line needs a voice and seconds.");
            if (plan.Headquarters is Office office)
            {
                Require(office.People.Length > 0 && office.People.All(person => IsPoint(person.Position) && !string.IsNullOrWhiteSpace(person.ModelId)) && IsPoint(office.EntersFrom),
                    nameof(Headquarters), "Everybody needs a model and an [x, z] place, and Kestrel a door.");
                Require(office.Shots.Length > 0 && office.Shots.All(shot => IsShot(shot) && shot.Line is not null && IsLine(shot.Line)
                    && shot.Speaker >= 0 && shot.Speaker < office.People.Length), nameof(Headquarters), "Every picture needs places, a view, a line and who says it.");
            }

            static bool IsPost(float[]? post) => post?.Length == 3 && post.All(float.IsFinite);
            Require(IsPost(plan.Start), nameof(Start), "The start needs [x, z, degrees].");
            Require(plan.Cameras.All(IsPost) && plan.Computers.All(IsPost) && plan.Trucks.All(IsPost) && plan.Crates.All(IsPost) && plan.Doors.All(IsPost), nameof(Cameras), "Cameras, computers, trucks and crates need [x, z, degrees].");
            Require(plan.Reinforcements.All(IsPoint), nameof(Reinforcements), "Reinforcements come from [x, z].");
            Require(plan.Steps.Length > 0, nameof(Steps), "A raid needs steps.");
            foreach (Step step in plan.Steps)
            {
                Require(IsPoint(step.Position) && step.RadiusMeters > 0f && !string.IsNullOrWhiteSpace(step.Text), nameof(Steps),
                    "Every step needs a text, an [x, z] place and a radius.");
                Require(step.Goal is RaidGoal.Reach or RaidGoal.Hold or RaidGoal.Supply or RaidGoal.Throw or RaidGoal.Clear || step.Prompt.Length > 0, nameof(Steps), $"'{step.Text}' needs a prompt for the E key.");
                Require(step.Goal != RaidGoal.Computer || plan.Computers.Any(post => Vector2.Distance(new Vector2(post[0], post[1]), step.Place) < step.RadiusMeters),
                    nameof(Steps), $"'{step.Text}' needs a computer in reach.");
                Require(step.Goal is not (RaidGoal.Destroy or RaidGoal.Hold) || step.Seconds > 0f, nameof(Steps), $"'{step.Text}' needs seconds.");
                Require(step.Radio is null || step.Radio.All(IsLine), nameof(Steps),
                    $"Every radio line after '{step.Text}' needs a voice and seconds.");
            }
        });
}
