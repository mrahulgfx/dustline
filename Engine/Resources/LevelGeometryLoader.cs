using System.Globalization;
using System.Numerics;
using Dustline.Engine.Physics;
using Dustline.Engine.Scene;

namespace Dustline.Engine.Resources;

/// <summary>
/// Loads static level collision volumes, 3D prop placements, and signboard placements from
/// Dustline text level descriptors (such as <c>outpost.txt</c>).
/// </summary>
public static class LevelGeometryLoader
{
    /// <summary>
    /// Reads and validates a text level file from disk.
    /// </summary>
    /// <param name="filePath">Path to the level file.</param>
    /// <returns>Immutable <see cref="LevelData"/> containing validated collision boxes, props, and signs.</returns>
    /// <exception cref="FileNotFoundException">Thrown when <paramref name="filePath"/> does not exist.</exception>
    /// <exception cref="InvalidDataException">Thrown when any record is malformed or non-finite.</exception>
    public static LevelData LoadFromFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException($"Level file not found: '{filePath}'.", filePath);
        }

        var boxes = new List<AxisAlignedBox>();
        var props = new List<PropPlacement>();
        var signs = new List<SignPlacement>();
        int lineNumber = 0;

        foreach (string rawLine in File.ReadLines(filePath))
        {
            lineNumber++;
            if (string.IsNullOrWhiteSpace(rawLine))
            {
                continue;
            }

            if (rawLine.StartsWith("box ", StringComparison.Ordinal))
            {
                boxes.Add(ParseBoxRecord(rawLine, filePath, lineNumber));
            }
            else if (rawLine.StartsWith("prop ", StringComparison.Ordinal))
            {
                props.Add(ParsePropRecord(rawLine, filePath, lineNumber));
            }
            else if (rawLine.StartsWith("sign ", StringComparison.Ordinal))
            {
                signs.Add(ParseSignRecord(rawLine, filePath, lineNumber));
            }
        }

        string levelName = Path.GetFileNameWithoutExtension(filePath);
        return new LevelData(levelName, boxes, props, signs);
    }

    private static AxisAlignedBox ParseBoxRecord(string line, string filePath, int lineNumber)
    {
        string[] tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length != 7)
        {
            throw new InvalidDataException(
                $"Invalid box record in '{filePath}' at line {lineNumber}: expected 6 numeric coordinates, got {tokens.Length - 1}.");
        }

        Span<float> coordinates = stackalloc float[6];
        for (int index = 0; index < 6; index++)
        {
            coordinates[index] = ParseFiniteFloat(tokens[index + 1], "box coordinate", filePath, lineNumber);
        }

        Vector3 min = new(coordinates[0], coordinates[1], coordinates[2]);
        Vector3 max = new(coordinates[3], coordinates[4], coordinates[5]);

        if (min.X > max.X || min.Y > max.Y || min.Z > max.Z)
        {
            throw new InvalidDataException(
                $"Inverted box bounds in '{filePath}' at line {lineNumber}: min {min} exceeds max {max}.");
        }

        return new AxisAlignedBox(min, max);
    }

    private static PropPlacement ParsePropRecord(string line, string filePath, int lineNumber)
    {
        string[] tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length != 7)
        {
            throw new InvalidDataException(
                $"Invalid prop record in '{filePath}' at line {lineNumber}: expected 'prop <model> <x> <y> <z> <scale> <yaw>'.");
        }

        string modelId = tokens[1];
        float x = ParseFiniteFloat(tokens[2], "prop X", filePath, lineNumber);
        float y = ParseFiniteFloat(tokens[3], "prop Y", filePath, lineNumber);
        float z = ParseFiniteFloat(tokens[4], "prop Z", filePath, lineNumber);
        float scale = ParseFiniteFloat(tokens[5], "prop scale", filePath, lineNumber);
        float yaw = ParseFiniteFloat(tokens[6], "prop yaw", filePath, lineNumber);

        if (scale <= 0f)
        {
            throw new InvalidDataException(
                $"Invalid prop scale '{scale}' in '{filePath}' at line {lineNumber}: scale must be positive.");
        }

        return new PropPlacement(modelId, new Vector3(x, y, z), scale, yaw);
    }

    private static SignPlacement ParseSignRecord(string line, string filePath, int lineNumber)
    {
        string[] tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length != 7)
        {
            throw new InvalidDataException(
                $"Invalid sign record in '{filePath}' at line {lineNumber}: expected 'sign <index> <x> <y> <z> <width> <height>'.");
        }

        if (!int.TryParse(tokens[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int signIndex) || signIndex < 0)
        {
            throw new InvalidDataException(
                $"Invalid sign index '{tokens[1]}' in '{filePath}' at line {lineNumber}.");
        }

        float x = ParseFiniteFloat(tokens[2], "sign X", filePath, lineNumber);
        float y = ParseFiniteFloat(tokens[3], "sign Y", filePath, lineNumber);
        float z = ParseFiniteFloat(tokens[4], "sign Z", filePath, lineNumber);
        float width = ParseFiniteFloat(tokens[5], "sign width", filePath, lineNumber);
        float height = ParseFiniteFloat(tokens[6], "sign height", filePath, lineNumber);

        if (width <= 0f || height <= 0f)
        {
            throw new InvalidDataException(
                $"Invalid sign size ({width}x{height}) in '{filePath}' at line {lineNumber}.");
        }

        return new SignPlacement(signIndex, new Vector3(x, y, z), width, height);
    }

    private static float ParseFiniteFloat(string token, string label, string filePath, int lineNumber)
    {
        if (!float.TryParse(token, CultureInfo.InvariantCulture, out float value) || !float.IsFinite(value))
        {
            throw new InvalidDataException(
                $"Invalid {label} '{token}' in '{filePath}' at line {lineNumber}.");
        }

        return value;
    }
}
