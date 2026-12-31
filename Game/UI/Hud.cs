using System.Numerics;
using Dustline.Game.Characters.Player;
using Dustline.Game.Weapons;
using Dustline.Game.World;

namespace Dustline.Game.UI;

/// <summary>What the player sees over the picture while playing. Every word here was approved by the owner.</summary>
internal static class Hud
{
    private const float SideMargin = 48f;
    private const float FootMargin = 46f;
    private const float BarWidth = 180f;
    private const float BarHeight = 6f;
    private const float HurtBelow = 35f;
    // A quarter of a magazine or less asks for a reload.
    private const int LowPart = 4;

    public static void Draw(Canvas canvas, OutpostSession session)
    {
        if (session.Combat is null)
        {
            return;
        }

        if (!session.Health.IsAlive)
        {
            canvas.Text(canvas.Width / 2f, canvas.Height * 0.4f, TextSize.Large, "YOU ARE DOWN", Palette.White, TextAlign.Middle);
            return;
        }

        Radar.Draw(canvas, new Vector2(SideMargin + Radar.Radius, 36f + Radar.Radius), session);
        DrawHealth(canvas, session.Health);
        DrawGun(canvas, session.Combat.Weapon);
    }

    private static void DrawHealth(Canvas canvas, PlayerHealth health)
    {
        Vector4 color = health.Health < HurtBelow ? Palette.Red : Palette.White;
        float bar = canvas.Height - FootMargin - BarHeight;
        float width = Number(canvas, SideMargin, bar - 50f, TextSize.Large, (int)MathF.Ceiling(health.Health), color, TextAlign.Left);
        canvas.Text(SideMargin + width + 8f, bar - 28f, TextSize.Small, "HP", Palette.White);
        canvas.Box(SideMargin, bar, BarWidth, BarHeight, Palette.Track);
        canvas.Box(SideMargin, bar, BarWidth * health.Health / PlayerHealth.Full, BarHeight, color);
    }

    private static void DrawGun(Canvas canvas, PlayerWeapon weapon)
    {
        int capacity = weapon.Definition.MagazineCapacity;
        bool isLow = weapon.Magazine <= capacity / LowPart;
        float right = canvas.Width - SideMargin;
        float bar = canvas.Height - FootMargin - BarHeight;

        float reserve = Number(canvas, right, bar - 28f, TextSize.Small, weapon.Reserve, Palette.White, TextAlign.Right);
        reserve += canvas.Text(right - reserve - 5f, bar - 28f, TextSize.Small, "/", Palette.White, TextAlign.Right) + 5f;
        Number(canvas, right - reserve - 8f, bar - 50f, TextSize.Large, weapon.Magazine, isLow ? Palette.Red : Palette.White, TextAlign.Right);
        canvas.Text(right, bar - 70f, TextSize.Small, weapon.Definition.Label, Palette.White, TextAlign.Right);

        // One tick for every round.
        const float gap = 2.5f;
        float tick = (BarWidth + gap) / capacity;
        for (int i = 0; i < capacity; i++)
        {
            canvas.Box(right - BarWidth + (i * tick), bar - 1f, tick - gap, BarHeight + 2f, i < weapon.Magazine ? (isLow ? Palette.Red : Palette.White) : Palette.Track);
        }

        if (isLow && !weapon.IsReloading && (weapon.Reserve > 0 || weapon.Magazine == 0))
        {
            // Above the crosshair: below it are the gun and the hands.
            canvas.Text(canvas.Width / 2f, canvas.Height * 0.42f, TextSize.Small, weapon.Reserve > 0 ? "RELOAD" : "NO AMMO", Palette.Gold, TextAlign.Middle);
        }
    }

    // Writing a number into a string every frame would leave garbage behind.
    private static float Number(Canvas canvas, float x, float y, TextSize size, int number, Vector4 color, TextAlign align)
    {
        Span<char> digits = stackalloc char[11];
        number.TryFormat(digits, out int length);
        return canvas.Text(x, y, size, digits[..length], color, align);
    }
}
