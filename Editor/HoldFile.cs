using System.Globalization;
using Dustline.Engine.Core;

namespace Dustline.Editor;

/// <summary>
/// The hands in one weapon file: reads the numbers, and writes changed ones back in place, so that comments, order and
/// everything else in the file stay as somebody wrote them.
/// </summary>
/// <typeparam name="T">What the file describes.</typeparam>
public sealed class HoldFile<T>
    where T : class
{
    private readonly string _path;
    private readonly Func<string, T> _load;
    private readonly Func<T, IReadOnlyList<Hold>> _holds;

    /// <param name="path">The weapon file.</param>
    /// <param name="load">Reads and checks it.</param>
    /// <param name="holds">Finds the hands in what was read.</param>
    public HoldFile(string path, Func<string, T> load, Func<T, IReadOnlyList<Hold>> holds)
    {
        _path = path;
        _load = load;
        _holds = holds;
        Saved = load(path);
        Edited = load(path);
    }

    /// <summary>What the file says.</summary>
    public T Saved { get; private set; }

    /// <summary>What the editor shows. Its arrays are changed in place.</summary>
    public T Edited { get; private set; }

    public IReadOnlyList<Hold> Holds => _holds(Edited);

    public void Undo()
    {
        Saved = _load(_path);
        Edited = _load(_path);
    }

    /// <summary>Writes the changes. The file as it was goes to <paramref name="backupFolder"/> first.</summary>
    /// <exception cref="ConfigurationValidationException">The game would not accept the numbers. The file is as it was.</exception>
    public void Save(string backupFolder)
    {
        string old = File.ReadAllText(_path);
        string text = old;
        foreach ((Hold now, Hold before) in _holds(Edited).Zip(_holds(Saved)))
        {
            if (!now.Fingers.SelectMany(finger => finger).SequenceEqual(before.Fingers.SelectMany(finger => finger)))
            {
                text = SetArray(text, now.FingersName, $"[{string.Join(", ", now.Fingers.Select(Write))}]");
            }

            if (!now.Offset.SequenceEqual(before.Offset))
            {
                text = SetArray(text, now.OffsetName, Write(now.Offset), before: now.FingersName);
            }
        }

        if (text == old)
        {
            return;
        }

        Directory.CreateDirectory(backupFolder);
        File.WriteAllText(Path.Combine(backupFolder, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Path.GetFileName(_path)}"), old);
        // The game's own reader judges the new text before it replaces the old one.
        string draft = _path + ".new";
        try
        {
            File.WriteAllText(draft, text);
            _load(draft);
            File.Move(draft, _path, overwrite: true);
        }
        finally
        {
            File.Delete(draft);
        }

        Saved = _load(_path);
    }

    private static string Write(float[] numbers) =>
        $"[{string.Join(", ", numbers.Select(number => MathF.Round(number, 2).ToString("0.##", CultureInfo.InvariantCulture)))}]";

    /// <summary>Replaces the array of a property, or adds the property above another one.</summary>
    private static string SetArray(string text, string name, string value, string? before = null)
    {
        int key = text.IndexOf($"\"{name}\"", StringComparison.Ordinal);
        if (key < 0)
        {
            int neighbour = before is null ? -1 : text.IndexOf($"\"{before}\"", StringComparison.Ordinal);
            return neighbour >= 0
                ? text.Insert(neighbour, $"\"{name}\": {value},{Environment.NewLine}  ")
                : throw new InvalidDataException($"The file has no \"{name}\".");
        }

        int start = text.IndexOf('[', key);
        int depth = 0;
        for (int end = start; end < text.Length; end++)
        {
            depth += text[end] == '[' ? 1 : text[end] == ']' ? -1 : 0;
            if (depth == 0)
            {
                return string.Concat(text.AsSpan(0, start), value, text.AsSpan(end + 1));
            }
        }

        throw new InvalidDataException($"The array \"{name}\" does not end.");
    }
}
