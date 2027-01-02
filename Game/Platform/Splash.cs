using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Dustline.Game.Platform;

/// <summary>The loading screen of the start. It has a thread of its own, since the program is busy reading the first mission.</summary>
internal sealed class Splash : IDisposable
{
    // The bar reaches what is done at once, and creeps towards what is being done.
    private const float CreepSeconds = 2.4f;
    private const float CatchUpPerSecond = 1.6f;
    private const float LogoSeconds = 0.8f;
    private const float FadeSeconds = 0.3f;

    private readonly Thread _thread;
    private readonly ManualResetEventSlim _isUp = new();
    private Page? _page;
    private volatile float _done;
    private volatile float _next;
    private volatile bool _isFinished;

    /// <param name="place">What it covers, in pixels of the screen.</param>
    /// <param name="hasMotion">Whether the logo comes out of the dark and the whole fades at the end.</param>
    public Splash(Rectangle place, bool hasMotion)
    {
        _thread = new Thread(() =>
        {
            _page = new Page(this, place, hasMotion);
            _page.Shown += (_, _) => _isUp.Set();
            Application.Run(_page);
        })
        { IsBackground = true, Name = "Loading screen" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _isUp.Wait(TimeSpan.FromSeconds(3));
    }

    /// <summary>Whether it is gone again.</summary>
    public bool IsGone => !_thread.IsAlive;

    /// <summary>Says how much is done, from 0 to 1, and how much will be after the next step.</summary>
    public void Reach(float done, float next) => (_done, _next) = (done, next);

    /// <summary>Stays above the window of the game until that has something to show.</summary>
    public void StayOnTop() => _page?.Invoke(() => _page.TopMost = true);

    /// <summary>Fills the bar, fades and goes, without holding anybody up.</summary>
    public void Finish()
    {
        Reach(1f, 1f);
        _isFinished = true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Finish();
        _thread.Join(TimeSpan.FromSeconds(3));
        _isUp.Dispose();
    }

    /// <summary>Paints the loading screen.</summary>
    internal sealed class Art : IDisposable
    {
        private readonly Bitmap _scene;
        private readonly Bitmap _falcon;
        private readonly Bitmap _word;
        private readonly PrivateFontCollection _fonts = new();
        private readonly Font _font;
        private readonly Size _size;
        private readonly float _unit;

        public Art(string assetsRoot, Size size)
        {
            _size = size;
            _unit = MathF.Min(size.Height / 1080f, size.Width / 1440f);
            string brand = Path.Combine(assetsRoot, "Textures", "Brand");
            _falcon = new Bitmap(Path.Combine(brand, "game-falcon.png"));
            _word = new Bitmap(Path.Combine(brand, "game-wordmark.png"));
            _fonts.AddFontFile(Path.Combine(assetsRoot, "Fonts", "Rajdhani-Bold.ttf"));
            _font = new Font(_fonts.Families[0], 27f * _unit, _fonts.Families[0].IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold, GraphicsUnit.Pixel);
            _scene = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using Graphics draw = Graphics.FromImage(_scene);
            draw.Clear(Color.FromArgb(9, 11, 14));
            string picture = Path.Combine(brand, "loading.jpg");
            if (File.Exists(picture))
            {
                using var whole = new Bitmap(picture);
                float scale = MathF.Max(size.Width / (float)whole.Width, size.Height / (float)whole.Height);
                draw.InterpolationMode = InterpolationMode.HighQualityBicubic;
                draw.DrawImage(whole, (size.Width - (whole.Width * scale)) / 2f, (size.Height - (whole.Height * scale)) / 2f, whole.Width * scale, whole.Height * scale);
            }
        }

        /// <summary>The part of the screen that changes while it loads.</summary>
        public Rectangle Foot => new(0, (int)(_size.Height * 0.84f), _size.Width, _size.Height - (int)(_size.Height * 0.84f));

        /// <param name="draw">What to paint on.</param>
        /// <param name="share">How full the bar is, from 0 to 1.</param>
        /// <param name="logo">How far the logo has come out of the dark, from 0 to 1.</param>
        public void Paint(Graphics draw, float share, float logo)
        {
            draw.DrawImageUnscaled(_scene, 0, 0);
            draw.SmoothingMode = SmoothingMode.AntiAlias;
            draw.TextRenderingHint = TextRenderingHint.AntiAlias;
            float middle = _size.Width / 2f;
            float settle = 1f + (0.25f * (1f - logo) * (1f - logo));
            Show(draw, _falcon, middle, _size.Height * 0.22f, 230f * _unit * settle, logo);
            Show(draw, _word, middle, _size.Height * 0.385f, 720f * _unit * settle, logo);

            float width = 640f * _unit;
            float height = 16f * _unit;
            float slant = 12f * _unit;
            float left = middle - (width / 2f);
            float top = _size.Height * 0.915f;
            PointF[] Bar(float from, float to) =>
                [new(left + from + slant, top), new(left + to + slant, top), new(left + to, top + height), new(left + from, top + height)];
            using var track = new SolidBrush(Color.FromArgb(170, 8, 10, 13));
            using var edge = new Pen(Color.FromArgb(150, 255, 255, 255), MathF.Max(1f, 1.5f * _unit));
            using var amber = new SolidBrush(Color.FromArgb(255, 255, 168, 10));
            using var white = new SolidBrush(Color.White);
            draw.FillPolygon(track, Bar(0f, width));
            if (share > 0f)
            {
                draw.FillPolygon(amber, Bar(0f, width * share));
            }

            float gap = 5f * _unit;
            PointF[] rim = [new(left + slant - gap, top - gap), new(left + width + slant + gap, top - gap), new(left + width + gap, top + height + gap), new(left - gap, top + height + gap)];
            draw.DrawPolygon(edge, rim);
            Spaced(draw, white, "LOADING", middle, top - (48f * _unit));
            draw.DrawString($"{(int)(share * 100f)}%", _font, white, left + width + slant + (22f * _unit), top + (height / 2f) - (_font.GetHeight(draw) / 2f));
        }

        private void Spaced(Graphics draw, Brush ink, string word, float middle, float y)
        {
            float step = 6f * _unit;
            float[] wide = [.. word.Select(letter => draw.MeasureString(letter.ToString(), _font, PointF.Empty, StringFormat.GenericTypographic).Width + step)];
            float x = middle - ((wide.Sum() - step) / 2f);
            for (int i = 0; i < word.Length; i++)
            {
                draw.DrawString(word[i].ToString(), _font, ink, x, y, StringFormat.GenericTypographic);
                x += wide[i];
            }
        }

        private static void Show(Graphics draw, Bitmap picture, float x, float y, float width, float opacity)
        {
            float height = width * picture.Height / picture.Width;
            using var fade = new ImageAttributes();
            fade.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
            draw.InterpolationMode = InterpolationMode.HighQualityBicubic;
            PointF[] corners = [new(x - (width / 2f), y - (height / 2f)), new(x + (width / 2f), y - (height / 2f)), new(x - (width / 2f), y + (height / 2f))];
            draw.DrawImage(picture, corners, new RectangleF(0f, 0f, picture.Width, picture.Height), GraphicsUnit.Pixel, fade);
        }

        public void Dispose()
        {
            _font.Dispose();
            _fonts.Dispose();
            _scene.Dispose();
            _falcon.Dispose();
            _word.Dispose();
        }
    }

    private sealed class Page : Form
    {
        private readonly Splash _splash;
        private readonly Art _art;
        private readonly bool _hasMotion;
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _last;
        private float _share;

        public Page(Splash splash, Rectangle place, bool hasMotion)
        {
            _splash = splash;
            _hasMotion = hasMotion;
            _art = new Art(World.OutpostAssets.Root, place.Size);
            Text = "Dustline";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            Bounds = place;
            Cursor = Pointer.Create(Screen.PrimaryScreen!.Bounds.Height, isLit: false);
            _timer.Tick += (_, _) => Advance();
            _timer.Start();
        }

        private float Logo => _hasMotion ? Math.Clamp((float)_clock.Elapsed.TotalSeconds / LogoSeconds, 0f, 1f) : 1f;

        private void Advance()
        {
            double now = _clock.Elapsed.TotalSeconds;
            float seconds = (float)Math.Min(now - _last, 0.1);
            bool isLogoComing = _hasMotion && _last < LogoSeconds;
            _last = now;
            _share = _share < _splash._done
                ? MathF.Min(_splash._done, _share + (CatchUpPerSecond * seconds))
                : _share + (MathF.Max(0f, _splash._next - _share) * (1f - MathF.Exp(-seconds / CreepSeconds)));
            Invalidate(isLogoComing ? ClientRectangle : _art.Foot);
            if (_splash._isFinished && _share >= 1f)
            {
                double left = _hasMotion ? Opacity - (seconds / FadeSeconds) : 0.0;
                if (left <= 0.0)
                {
                    Close();
                    return;
                }

                Opacity = left;
            }
        }

        protected override void OnPaint(PaintEventArgs e) => _art.Paint(e.Graphics, _share, Logo);

        // Alt+F4 would leave the program loading without a face.
        protected override void OnFormClosing(FormClosingEventArgs e) => e.Cancel = !_splash._isFinished;

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _art.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
