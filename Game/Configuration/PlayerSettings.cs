using System.Text.Json;

namespace Dustline.Game.Configuration;

/// <summary>A setting with a slider.</summary>
public enum Dial
{
    View,
    Music,
    Effects,
    Voices,
    Mouse
}

/// <summary>What the player has chosen in the settings, kept in a small file of their own.</summary>
/// <remarks>Ranges and defaults are those of <c>GameInRust/native/src/settings.rs</c>.</remarks>
public sealed class PlayerSettings
{
    private const float WidescreenAspect = 16f / 9f;

    /// <summary>Mouse speed against the normal one.</summary>
    public float Mouse { get; set; } = 1f;

    /// <summary>Percent: the tune of the menus.</summary>
    public float Music { get; set; } = 55f;

    /// <summary>Percent: guns, steps, weather and the clicks of the menus.</summary>
    public float Effects { get; set; } = 80f;

    /// <summary>Percent: the radio and whoever speaks.</summary>
    public float Voices { get; set; } = 80f;

    /// <summary>Files from before 2 January 2027 had one volume over everything. It is only read.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public float? Volume { get; set; }

    /// <summary>Vertical field of view in degrees on a 16:9 screen.</summary>
    public float View { get; set; } = 67f;

    /// <summary>Index into <see cref="Configuration.Difficulty.All"/>.</summary>
    public int Level { get; set; } = 1;

    /// <summary>A difficulty has been chosen, so the menu does not ask again.</summary>
    public bool HasChosenLevel { get; set; }

    /// <summary>The farthest the player has got in the waves.</summary>
    public int BestWave { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public Difficulty Difficulty => Difficulty.All[Level];

    /// <summary>The camera's focal scale for the field of view.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public float HorizontalFocalScale => 1f / (2f * WidescreenAspect * MathF.Tan(float.DegreesToRadians(View) / 2f));

    /// <summary>Where the file lies.</summary>
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dustline", "settings.json");

    /// <summary>Reads the file. It can be edited by hand, so anything odd falls back to the usual value.</summary>
    public static PlayerSettings Load(string path)
    {
        PlayerSettings settings = new();
        try
        {
            if (File.Exists(path))
            {
                settings = JsonSerializer.Deserialize<PlayerSettings>(File.ReadAllText(path)) ?? settings;
            }
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"The settings in '{path}' could not be read and start from the usual values: {error.Message}");
        }

        if (settings.Volume is float all)
        {
            // Everything stays as loud as it was.
            (settings.Effects, settings.Voices, settings.Music, settings.Volume) = (all, all, settings.Music * all / 100f, null);
        }

        foreach (Dial dial in Enum.GetValues<Dial>())
        {
            settings.Set(dial, settings.Get(dial));
        }

        settings.Level = Math.Clamp(settings.Level, 0, Difficulty.All.Count - 1);
        return settings;
    }

    /// <summary>Writes the file, all of it or nothing.</summary>
    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string unfinished = path + ".new";
            File.WriteAllText(unfinished, JsonSerializer.Serialize(this));
            File.Move(unfinished, path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Losing a setting is no reason to stop the game.
            Console.Error.WriteLine($"The settings could not be saved to '{path}': {error.Message}");
        }
    }

    public float Get(Dial dial) => dial switch
    {
        Dial.View => View,
        Dial.Music => Music,
        Dial.Effects => Effects,
        Dial.Voices => Voices,
        _ => Mouse
    };

    /// <summary>How far along its range a dial is, from 0 to 1.</summary>
    public float ShareOf(Dial dial)
    {
        (float low, float high, _) = RangeOf(dial);
        return (Get(dial) - low) / (high - low);
    }

    /// <summary>Sets a dial by how far along its range it is, from 0 to 1.</summary>
    public void Slide(Dial dial, float share)
    {
        (float low, float high, _) = RangeOf(dial);
        Set(dial, float.Lerp(low, high, Math.Clamp(share, 0f, 1f)));
    }

    /// <summary>One press of an arrow key.</summary>
    public void Nudge(Dial dial, int way) =>
        Set(dial, Get(dial) + (way * RangeOf(dial).Step * (dial is Dial.Music or Dial.Effects or Dial.Voices ? 5f : 1f)));

    private void Set(Dial dial, float value)
    {
        (float low, float high, float step) = RangeOf(dial);
        value = float.IsFinite(value) ? Math.Clamp(MathF.Round(value / step) * step, low, high) : new PlayerSettings().Get(dial);
        switch (dial)
        {
            case Dial.View:
                View = value;
                break;
            case Dial.Music:
                Music = value;
                break;
            case Dial.Effects:
                Effects = value;
                break;
            case Dial.Voices:
                Voices = value;
                break;
            default:
                Mouse = value;
                break;
        }
    }

    private static (float Low, float High, float Step) RangeOf(Dial dial) => dial switch
    {
        Dial.View => (60f, 90f, 1f),
        Dial.Mouse => (0.3f, 2.5f, 0.05f),
        _ => (0f, 100f, 1f)
    };
}
