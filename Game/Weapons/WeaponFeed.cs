using System.Text.Json.Serialization;

namespace Dustline.Game.Weapons;

/// <summary>How a gun is loaded, which decides what the hands do.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WeaponFeed>))]
public enum WeaponFeed
{
    /// <summary>A magazine in front of or behind the trigger, changed by the left hand.</summary>
    Magazine,

    /// <summary>A magazine in the grip. The gun is held up to be loaded.</summary>
    Pistol,

    /// <summary>One shell at a time into the tube, which a shot can interrupt.</summary>
    Shells,

    /// <summary>A box with a belt under a cover.</summary>
    Belt
}
