namespace Dustline.Game.Configuration;

/// <summary>What a difficulty changes, the first with the numbers of <c>GameInRust/native/src/settings.rs</c>.</summary>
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
        new("Normal", "Enemies see and aim 20% better, hit 60% harder and throw grenades.", 1.2f, 1.6f, 5),
        new("Hard", "Enemies see and aim 40% better and hit twice as hard.", 1.4f, 2f, 7),
        new("Endless", "As Normal, but every wave is a little stronger than the last. It ends when you fall.", 1.2f, 1.6f, int.MaxValue)
    ];

    public static Difficulty Normal => All[1];
}
