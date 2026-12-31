using System.Numerics;
using Dustline.Engine.Rendering;
using Dustline.Game.World;

namespace Dustline.Game.UI;

/// <summary>Joins the HUD and the menus with the level: which of them is up, and what a choice does.</summary>
public sealed class GameUi(OutpostSession session, FontAtlas font)
{
    private readonly Canvas _canvas = new(font);
    private readonly GameMenu _menu = new();

    public GameScreen Screen => _menu.Screen;

    public bool IsPlaying => _menu.Screen == GameScreen.Playing;

    /// <summary>The font file the overlay uses.</summary>
    public static string FontPath(string assetsRoot) => Path.Combine(assetsRoot, "Fonts", "Rajdhani-Bold.ttf");

    /// <summary>Starts or continues the game without a menu.</summary>
    public void Play() => _menu.Show(GameScreen.Playing);

    public void Pause()
    {
        if (IsPlaying)
        {
            _menu.Show(GameScreen.Paused);
        }
    }

    public void Move(int rows) => _menu.Move(rows);

    /// <summary>Lights up what the pointer is on, and says whether that is anything.</summary>
    public bool Point(int pixelX, int pixelY, int pixelHeight)
    {
        float scale = Canvas.ScaleFor(pixelHeight);
        return _menu.Point(new Vector2(pixelX, pixelY) / scale, pixelHeight / scale);
    }

    /// <summary>Does what is lit up.</summary>
    /// <returns>The choice. Quitting is left to the window.</returns>
    public MenuChoice Choose()
    {
        MenuChoice choice = _menu.Current;
        switch (choice)
        {
            case MenuChoice.Play:
            case MenuChoice.Resume:
                Play();
                break;
            case MenuChoice.Restart:
                session.Restart();
                Play();
                break;
            case MenuChoice.MainMenu:
                session.Restart();
                _menu.Show(GameScreen.Start);
                break;
        }

        return choice;
    }

    /// <summary>The picture of this moment with what lies over it.</summary>
    public RenderFrameState BuildFrame(int pixelWidth, int pixelHeight)
    {
        _canvas.Begin(pixelWidth, pixelHeight);
        if (IsPlaying)
        {
            Hud.Draw(_canvas, session);
        }

        _menu.Draw(_canvas);
        RenderFrameState frame = Screen == GameScreen.Start ? session.BuildMenuFrame() : session.BuildRenderFrame();
        return frame with { Overlay = _canvas.Quads };
    }
}
