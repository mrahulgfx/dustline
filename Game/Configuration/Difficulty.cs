namespace Dustline.Game.Configuration;

/// <summary>What a difficulty changes, with the approved numbers of <c>GameInRust/native/src/settings.rs</c>.</summary>
/// <param name="Name">Its name on the screen.</param>
/// <param name="Note">What it means for the player.</param>
/// <param name="Sharpness">How well guards see and shoot.</param>
/// <param name="Damage">How hard they hit.</param>
/// <param name="Waves">How many waves attack.</param>
public sealed record Difficulty(string Name, string Note, float Sharpness, float Damage, int Waves)
{
    /// <summary>From the easiest to the hardest.</summary>
    public static readonly IReadOnlyList<Difficulty> All =
    [
        new("Easy", "Enemies are slowest to spot you and hit the least hard.", 1f, 1f, 3),
        new("Normal", "Enemies see and aim 10% better and hit 15% harder.", 1.1f, 1.15f, 5),
        new("Hard", "Enemies see and aim 25% better and hit 35% harder.", 1.25f, 1.35f, 7)
    ];

    public static Difficulty Normal => All[1];
}
