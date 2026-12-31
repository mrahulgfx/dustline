using Dustline.Engine.Core;

namespace Dustline.Game.Weapons;

/// <summary>Which guns there are, in the order of the number keys, from <c>Assets/Data/Weapons/rack.json</c>.</summary>
public sealed class WeaponRack
{
    private const int MostGuns = 9;

    /// <summary>File names of the guns without extension.</summary>
    public string[] Guns { get; init; } = [];

    /// <summary>Those the player has from the start of a mission. The first gun is always one of them.</summary>
    public string[] Carried { get; init; } = [];

    public static WeaponRack Load(string filePath) => JsonConfigurationLoader.Load<WeaponRack>(filePath, static (rack, path) =>
    {
        if (rack.Guns.Length is 0 or > MostGuns || rack.Guns.Distinct().Count() != rack.Guns.Length)
        {
            throw new ConfigurationValidationException(path, nameof(Guns), $"Needs one to {MostGuns} different guns.");
        }

        if (!rack.Carried.Contains(rack.Guns[0]) || rack.Carried.Except(rack.Guns).Any())
        {
            throw new ConfigurationValidationException(path, nameof(Carried), "Needs the first gun, and only guns of the rack.");
        }
    });
}
