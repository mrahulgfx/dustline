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

    /// <summary>Take what lies there.</summary>
    Take,

    /// <summary>Look straight at it from afar.</summary>
    Photograph,

    /// <summary>Leave a charge there and let it go off.</summary>
    Destroy,

    /// <summary>Stay near for some time while everybody comes.</summary>
    Hold,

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
    public sealed record Step(RaidGoal Goal, string Text, float[] Position, float RadiusMeters, string Prompt = "", string Note = "",
        float Seconds = 0f, RadioLine[]? Radio = null)
    {
        public Vector2 Place => new(Position[0], Position[1]);
    }

    /// <summary>One picture of the way in.</summary>
    /// <param name="From">Where the camera stands [x, y, z].</param>
    /// <param name="To">Where it looks.</param>
    /// <param name="Slide">How it moves, in meters a second.</param>
    /// <param name="Seconds">How long it lasts.</param>
    /// <param name="ViewDegrees">How much it sees from top to bottom.</param>
    public sealed record Shot(float[] From, float[] To, float[] Slide, float Seconds, float ViewDegrees);

    public string[] Briefing { get; init; } = [];

    public Shot[] Opening { get; init; } = [];

    /// <summary>From where the way out is seen [x, y, z].</summary>
    public float[] ClosingFrom { get; init; } = [];

    public string Location { get; init; } = "";

    public string Environment { get; init; } = "";

    /// <summary>What came of it, for the page after the raid.</summary>
    public string[] Outcome { get; init; } = [];

    /// <summary>Middle of the fuel truck [x, z].</summary>
    public float[] Truck { get; init; } = [];

    public float TruckYawDegrees { get; init; }

    /// <summary>The table with the manifest [x, z].</summary>
    public float[] Table { get; init; } = [];

    public Step[] Steps { get; init; } = [];

    /// <summary>Loads the plan of Outpost 07.</summary>
    public static RaidPlan Load(string assetsRoot) =>
        JsonConfigurationLoader.Load<RaidPlan>(Path.Combine(assetsRoot, "Maps", "Outpost07", "raid.json"), static (plan, path) =>
        {
            static bool IsPoint(float[]? point) => point?.Length == 2 && point.All(float.IsFinite);
            void Require(bool isRight, string field, string reason)
            {
                if (!isRight)
                {
                    throw new ConfigurationValidationException(path, field, reason);
                }
            }

            Require(IsPoint(plan.Truck) && float.IsFinite(plan.TruckYawDegrees), nameof(Truck), "The truck needs an [x, z] place and a heading.");
            Require(IsPoint(plan.Table), nameof(Table), "The table needs an [x, z] place.");
            static bool IsPlace(float[]? place) => place?.Length == 3 && place.All(float.IsFinite);
            Require(IsPlace(plan.ClosingFrom) && plan.Opening.All(shot => IsPlace(shot.From) && IsPlace(shot.To) && IsPlace(shot.Slide)
                && shot.Seconds > 0f && shot.ViewDegrees is > 5f and < 120f), nameof(Opening), "Every picture needs three places, seconds and a view.");
            Require(plan.Steps.Length > 0, nameof(Steps), "A raid needs steps.");
            foreach (Step step in plan.Steps)
            {
                Require(IsPoint(step.Position) && step.RadiusMeters > 0f && !string.IsNullOrWhiteSpace(step.Text), nameof(Steps),
                    "Every step needs a text, an [x, z] place and a radius.");
                Require(step.Goal is RaidGoal.Reach or RaidGoal.Hold || step.Prompt.Length > 0, nameof(Steps), $"'{step.Text}' needs a prompt for the E key.");
                Require(step.Goal is not (RaidGoal.Destroy or RaidGoal.Hold) || step.Seconds > 0f, nameof(Steps), $"'{step.Text}' needs seconds.");
                Require(step.Radio is null || step.Radio.All(line => line.Seconds > 0f && !string.IsNullOrWhiteSpace(line.Voice)), nameof(Steps),
                    $"Every radio line after '{step.Text}' needs a voice and seconds.");
            }
        });
}
