using System.Numerics;
using Dustline.Engine.Core;
using Dustline.Game.Characters.Hands;

namespace Dustline.Game.Weapons;

/// <summary>Everything that makes one gun different from another, from <c>Assets/Data/Weapons/*.json</c>.</summary>
public sealed class WeaponDefinition
{
    /// <summary>Meters in one unit of the guns' own space.</summary>
    public const float MetersPerUnit = 0.48f;

    public string ModelId { get; init; } = string.Empty;

    /// <summary>Its name on the screen.</summary>
    public string Label { get; init; } = string.Empty;
    /// <summary>How it is loaded.</summary>
    public WeaponFeed Feed { get; init; }

    public bool Automatic { get; init; }
    public float SecondsPerShot { get; init; }
    public int MagazineCapacity { get; init; }
    public int ReserveRounds { get; init; }

    /// <summary>What a new wave brings for it.</summary>
    public int ResupplyRounds { get; init; }

    /// <summary>How many leave the barrel at once.</summary>
    public int Pellets { get; init; } = 1;
    public float Damage { get; init; }
    public float HeadDamage { get; init; }
    public float ReloadSeconds { get; init; }

    /// <summary>How far a shot is heard, in meters.</summary>
    public float NoiseMeters { get; init; }

    /// <summary>Has a suppressor of its own, which also steadies it.</summary>
    public bool IsQuiet { get; init; }

    /// <summary>Its sight is a telescope, which takes the whole picture.</summary>
    public bool HasScope { get; init; }

    /// <summary>Name of its shots among the sounds, without the number of the take.</summary>
    public string Sound { get; init; } = string.Empty;

    /// <summary>Local playback gain, independent of the distance at which guards notice the shot.</summary>
    public float ShotVolume { get; init; } = 0.55f;

    /// <summary>An empty magazine falls out by itself.</summary>
    public bool DropsMagazine { get; init; }

    /// <summary>The left hand makes it ready with a slap and not by pulling a handle.</summary>
    public bool SlapsBolt { get; init; }

    /// <summary>The way out of a pistol's grip.</summary>
    public float[] MagazineWell { get; init; } = [];

    /// <summary>How much longer a reload takes when the last round is gone and the bolt has to be released.</summary>
    public float EmptyReloadFactor { get; init; } = 1f;

    /// <summary>How many degrees the view narrows behind the sights.</summary>
    public float AimZoomDegrees { get; init; }

    /// <summary>How quickly the gun comes up to the eye.</summary>
    public float AimSpeed { get; init; }

    /// <summary>Height of the sights above the gun's own middle, in its own space.</summary>
    public float SightHeight { get; init; }

    /// <summary>How far each shot tips the camera, in radians.</summary>
    public float CameraKick { get; init; }

    /// <summary>How hard the muzzle climbs, against the carbine.</summary>
    public float Climb { get; init; } = 1f;

    /// <summary>How far its shots go astray, against the carbine.</summary>
    public float Stray { get; init; } = 1f;

    /// <summary>Which way each shot of a burst pulls: right is positive.</summary>
    public float[] Pull { get; init; } = [];

    /// <summary>How far the magazine tips as it comes out, in radians.</summary>
    public float MagazineTip { get; init; }

    /// <summary>
    /// What the left hand works when the gun ran dry: its place, the way the fingers point there, and the way the palm
    /// looks. Empty for guns that close with a catch under the right hand.
    /// </summary>
    public float[][] BoltCatch { get; init; } = [];

    public float[][] RightFingers { get; init; } = [];
    public float[][] LeftFingers { get; init; } = [];
    public float[][] MagazineFingers { get; init; } = [];
    public float[][] OpenFingers { get; init; } = [];
    public float[][] RelaxedFingers { get; init; } = [];

    /// <summary>How far each palm lies from its place on the gun's model. See <see cref="PalmOffset"/>.</summary>
    public float[] LeftOffset { get; init; } = new float[PalmOffset.Numbers];
    public float[] RightOffset { get; init; } = new float[PalmOffset.Numbers];
    public float[] MagazineOffset { get; init; } = new float[PalmOffset.Numbers];

    public static WeaponDefinition Load(string filePath) =>
        JsonConfigurationLoader.Load<WeaponDefinition>(filePath, static (weapon, path) => weapon.Validate(path));

    private void Validate(string path)
    {
        void Require(bool valid, string field, string reason)
        {
            if (!valid)
            {
                throw new ConfigurationValidationException(path, field, reason);
            }
        }

        void Within(float value, float low, float high, string field) =>
            Require(value >= low && value <= high, field, $"Value {value} must be within [{low}, {high}].");

        Require(!string.IsNullOrWhiteSpace(ModelId), nameof(ModelId), "Must name a model.");
        Require(!string.IsNullOrWhiteSpace(Label), nameof(Label), "Must give the name on the screen.");
        Within(SecondsPerShot, 0.03f, 5f, nameof(SecondsPerShot));
        Within(MagazineCapacity, 1, 500, nameof(MagazineCapacity));
        Within(ReserveRounds, 0, 5000, nameof(ReserveRounds));
        Within(ResupplyRounds, 0, 5000, nameof(ResupplyRounds));
        Within(Pellets, 1, 20, nameof(Pellets));
        Require(!string.IsNullOrWhiteSpace(Sound), nameof(Sound), "Must name a sound.");
        Within(ShotVolume, 0f, 1f, nameof(ShotVolume));
        Require(Feed != WeaponFeed.Pistol || (MagazineWell.Length == 3 && MagazineWell.All(float.IsFinite)), nameof(MagazineWell),
            "A pistol needs the way out of its grip as [x, y, z].");
        Within(Damage, 0f, 1000f, nameof(Damage));
        Within(HeadDamage, 0f, 1000f, nameof(HeadDamage));
        Within(ReloadSeconds, 0.2f, 20f, nameof(ReloadSeconds));
        Within(NoiseMeters, 0f, 1000f, nameof(NoiseMeters));
        Within(EmptyReloadFactor, 1f, 5f, nameof(EmptyReloadFactor));
        Within(AimZoomDegrees, 0f, 60f, nameof(AimZoomDegrees));
        Within(AimSpeed, 1f, 60f, nameof(AimSpeed));
        Within(SightHeight, 0f, 1f, nameof(SightHeight));
        Within(CameraKick, 0f, 0.2f, nameof(CameraKick));
        Within(Climb, 0f, 10f, nameof(Climb));
        Within(Stray, 0f, 10f, nameof(Stray));
        Within(MagazineTip, -2f, 2f, nameof(MagazineTip));
        Require(Pull.Length > 0 && Pull.All(float.IsFinite), nameof(Pull), "Needs at least one finite number.");
        Require((BoltCatch.Length == 0 && Feed is WeaponFeed.Pistol or WeaponFeed.Shells) || BoltCatch.Length == 3 && BoltCatch.All(vector => vector?.Length == 3 && vector.All(float.IsFinite)
            && new Vector3(vector).LengthSquared() > 0f), nameof(BoltCatch), "Needs three [x, y, z] vectors that are not zero.");
        foreach (var (offset, field) in new[] { (LeftOffset, nameof(LeftOffset)), (RightOffset, nameof(RightOffset)), (MagazineOffset, nameof(MagazineOffset)) })
        {
            Require(PalmOffset.IsValid(offset), field, "Needs three distances within 200 mm and three turns within 180 degrees.");
        }

        foreach (var (fingers, field) in new[]
        {
            (RightFingers, nameof(RightFingers)), (LeftFingers, nameof(LeftFingers)), (MagazineFingers, nameof(MagazineFingers)),
            (OpenFingers, nameof(OpenFingers)), (RelaxedFingers, nameof(RelaxedFingers))
        })
        {
            Require(FingerAngles.IsValid(fingers), field, "Needs five fingers with five angles each, within [-180, 180] degrees.");
        }
    }
}
