using System.Numerics;

namespace Dustline.Game.UI;

/// <summary>Which screen is up.</summary>
public enum GameScreen
{
    Start,
    Playing,
    Paused
}

/// <summary>What the player has chosen in a menu.</summary>
public enum MenuChoice
{
    None,
    Play,
    Resume,
    Restart,
    MainMenu,
    Quit
}

/// <summary>The start menu and the pause menu, for keyboard and mouse.</summary>
public sealed class GameMenu
{
    private const float Left = 96f;
    private const float RowHeight = 52f;
    private const float RowWidth = 300f;
    // The rows stand a little below the middle, where the eye rests.
    private const float FirstRowPart = 0.42f;
    private static readonly Vector4 PausedShade = new(0.02f, 0.04f, 0.05f, 0.62f);
    private static readonly Vector4 StartShade = new(0.02f, 0.04f, 0.05f, 0.35f);
    private static readonly Vector4 Quiet = new(1f, 1f, 1f, 0.72f);

    private static readonly (string Words, MenuChoice Choice)[] StartRows =
        [("Outpost 07", MenuChoice.Play), ("Quit", MenuChoice.Quit)];

    private static readonly (string Words, MenuChoice Choice)[] PausedRows =
    [
        ("Resume", MenuChoice.Resume), ("Restart", MenuChoice.Restart), ("Main Menu", MenuChoice.MainMenu), ("Quit", MenuChoice.Quit)
    ];

    private int _row;

    public GameScreen Screen { get; private set; } = GameScreen.Start;

    /// <summary>The choice that is lit up.</summary>
    public MenuChoice Current => Rows.Length == 0 ? MenuChoice.None : Rows[_row].Choice;

    private (string Words, MenuChoice Choice)[] Rows => Screen switch
    {
        GameScreen.Start => StartRows,
        GameScreen.Paused => PausedRows,
        _ => []
    };

    /// <summary>Changes the screen and lights up its first choice.</summary>
    public void Show(GameScreen screen)
    {
        Screen = screen;
        _row = 0;
    }

    /// <summary>Goes up or down, and round at the ends.</summary>
    public void Move(int rows)
    {
        if (Rows.Length > 0)
        {
            _row = (_row + rows + Rows.Length) % Rows.Length;
        }
    }

    /// <summary>Lights up the choice under the pointer.</summary>
    /// <param name="at">The pointer in canvas units.</param>
    /// <param name="height">Height of the canvas.</param>
    /// <returns>Whether there is one.</returns>
    public bool Point(Vector2 at, float height)
    {
        int row = (int)MathF.Floor((at.Y - (height * FirstRowPart)) / RowHeight);
        if (row < 0 || row >= Rows.Length || at.X < Left - 20f || at.X > Left + RowWidth)
        {
            return false;
        }

        _row = row;
        return true;
    }

    public void Draw(Canvas canvas)
    {
        if (Screen == GameScreen.Playing)
        {
            return;
        }

        canvas.Box(0f, 0f, canvas.Width, canvas.Height, Screen == GameScreen.Paused ? PausedShade : StartShade);
        float y = canvas.Height * FirstRowPart;
        if (Screen == GameScreen.Paused)
        {
            canvas.Text(Left, y - 84f, TextSize.Large, "PAUSED", Palette.White);
        }

        for (int i = 0; i < Rows.Length; i++)
        {
            bool isLit = i == _row;
            if (isLit)
            {
                canvas.Box(Left - 20f, y, RowWidth + 20f, RowHeight - 8f, Palette.Gold, cornerRadius: 3f);
            }

            canvas.Text(Left, y + 5f, TextSize.Menu, Rows[i].Words, isLit ? Palette.Ink : Quiet);
            y += RowHeight;
        }
    }
}
