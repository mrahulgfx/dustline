using Dustline.Engine.Core;

namespace Dustline.Game.Characters.Soldiers;

/// <summary>Who stands or patrols where in a level, from its <c>characters.json</c>.</summary>
public sealed class SoldierPlacement
{
    /// <summary>
    /// One soldier: a model, a starting place [x, z], a heading, and points to walk round in a loop.
    /// A route point is [x, z], or [x, z, seconds] to stop there and look round.
    /// Bullets only meet hostile soldiers. A reserve is not in the level before a wave needs them.
    /// </summary>
    public sealed record Entry(string ModelId, float[] Position, float YawDegrees, float[][]? Route = null,
        bool WatchesPlayer = false, bool Hostile = false, bool Unarmed = false, bool Reserve = false);

    public IReadOnlyList<Entry> Soldiers { get; init; } = [];

    public static SoldierPlacement Load(string filePath) =>
        JsonConfigurationLoader.Load<SoldierPlacement>(filePath, static (placement, path) =>
        {
            static bool IsPoint(float[]? point) => point?.Length == 2 && point.All(float.IsFinite);
            if (placement.Soldiers.Any(soldier => soldier.Hostile && soldier.Unarmed))
            {
                throw new ConfigurationValidationException(path, "Soldiers.Unarmed", "Hostile guards require a rifle for combat.");
            }
            static bool IsStop(float[]? point) => IsPoint(point) || (point?.Length == 3 && point.All(float.IsFinite) && point[2] >= 0f);
            if (!placement.Soldiers.All(soldier => !string.IsNullOrWhiteSpace(soldier.ModelId) && float.IsFinite(soldier.YawDegrees)
                && IsPoint(soldier.Position) && (soldier.Route is null || (soldier.Route.Length >= 2 && soldier.Route.All(IsStop)))))
            {
                throw new ConfigurationValidationException(path, nameof(Soldiers),
                    "Each soldier needs a model id, an [x, z] position, a heading, and at least two [x, z] or [x, z, seconds] points if it has a route.");
            }
        });
}
