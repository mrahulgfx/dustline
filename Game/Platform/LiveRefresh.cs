using System.Numerics;
using System.Text.Json;
using Dustline.Game.World;

namespace Dustline.Game.Platform;

/// <summary>
/// The live version, only with <c>--live &lt;folder&gt;</c> (or <c>Dustline Live.bat</c>): when a file of the game has
/// changed, the script builds it again and asks for a refresh here. The game notes where the player is and stops, and
/// the new one carries on from that place. F5 asks for it by hand.
/// </summary>
public sealed class LiveRefresh(string folder)
{
    /// <summary>What the program ends with when it wants to be started again.</summary>
    public const int StartAgain = 5;

    private const float SecondsBetweenLooks = 0.5f;
    private readonly string _request = Path.Combine(folder, "refresh");
    private readonly string _place = Path.Combine(folder, "place.json");
    private float _untilLook;

    private sealed record Place(float X, float Z, float Yaw, float Pitch);

    /// <summary>Whether the script has left its request, which this takes away.</summary>
    public bool IsAsked(float deltaSeconds)
    {
        _untilLook -= deltaSeconds;
        if (_untilLook > 0f)
        {
            return false;
        }

        _untilLook = SecondsBetweenLooks;
        if (!File.Exists(_request))
        {
            return false;
        }

        File.Delete(_request);
        return true;
    }

    public void NotePlace(OutpostSession session) => File.WriteAllText(_place, JsonSerializer.Serialize(new Place(
        session.Player.Position.X, session.Player.Position.Y, session.Player.YawRadians, session.Player.PitchRadians)));

    /// <summary>Puts the player back, if there is a place and it is still free in the changed level.</summary>
    public void ReturnToPlace(OutpostSession session)
    {
        try
        {
            if (File.Exists(_place) && JsonSerializer.Deserialize<Place>(File.ReadAllText(_place)) is Place place)
            {
                File.Delete(_place);
                session.Player.TryStandAt(new Vector2(place.X, place.Z), place.Yaw, place.Pitch, session.CollisionWorld);
            }
        }
        catch (JsonException)
        {
            // A half-written note only costs the place: the game starts at the gate.
        }
    }
}
