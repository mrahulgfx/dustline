using System.Numerics;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Rendering;
using Dustline.Engine.Resources.Models;

namespace Dustline.Game.World;

/// <summary>The military truck as it is drawn: its body and three pairs of wheels that roll.</summary>
internal sealed class TruckFigure
{
    private const float HubHeightMeters = 0.52f;
    private const float RadiusMeters = 4.5f;
    // Middle of each axle along the truck in the model, and the wheels on it.
    private static readonly (float Z, string Left, string Right)[] Axles = [(2.45f, "wheel0", "wheel1"), (-1.45f, "wheel2", "wheel3"), (-2.7f, "wheel4", "wheel5")];

    // Everything behind this line and over the floor of the bed closes its back.
    private const float BackMeters = -3.66f;
    private const float FloorMeters = 1.3f;

    private readonly DynamicModel[] _parts;

    /// <param name="firstModel">What <see cref="AddModels"/> returned.</param>
    /// <param name="world">Where it stands.</param>
    /// <param name="isOpen">Whether people can get out of its back.</param>
    public TruckFigure(int firstModel, Matrix4x4 world, bool isOpen = false)
    {
        // The open body comes after the wheels.
        _parts = [.. Enumerable.Range(firstModel, 1 + Axles.Length).Select((index, i) =>
            new DynamicModel(i == 0 && isOpen ? firstModel + 1 + Axles.Length : index, new Matrix4x4[1]) { RadiusMeters = RadiusMeters })];
        Place(world);
    }

    public IReadOnlyList<DynamicModel> Models => _parts;

    /// <summary>Adds the parts to the renderer's list. Any number of trucks can be drawn from them.</summary>
    /// <returns>Where they begin.</returns>
    public static int AddModels(LoadedModelAsset truck, List<LoadedModelAsset> models)
    {
        int first = models.Count;
        models.Add(Only(truck, "truck_body", static name => !name.Contains("wheel", StringComparison.Ordinal)));
        foreach ((_, string left, string right) in Axles)
        {
            models.Add(Only(truck, "truck_" + left, name => name.Contains(left, StringComparison.Ordinal) || name.Contains(right, StringComparison.Ordinal)));
        }

        models.Add(Opened(models[first]));
        return first;
    }

    /// <summary>The same body without its tailgate and the canvas over it.</summary>
    private static LoadedModelAsset Opened(LoadedModelAsset body) => new(body.AssetPath + "_open",
        [.. body.LodLevels.Select(level => new ModelLodLevel(level.LodIndex, [.. level.Parts.Select(part =>
        {
            uint[] all = [.. part.Indices];
            TexturedVertex[] vertices = [.. part.Vertices];
            uint[] kept = [.. all.Chunk(3).Where(corners =>
            {
                Vector3 middle = (vertices[corners[0]].Position + vertices[corners[1]].Position + vertices[corners[2]].Position) / 3f;
                return middle.Z > BackMeters || middle.Y < FloorMeters;
            }).SelectMany(corners => corners)];
            // One sees the canvas from inside.
            return new ModelPrimitivePart(part.Name, vertices, kept, part.Material with { DoubleSided = true }, part.LocalBounds);
        })]))],
        body.LocalBounds, body.EmbeddedTextures);

    /// <summary>Puts it somewhere, with its wheels turned as far as this way has taken them.</summary>
    public void Place(Matrix4x4 world, float rolledMeters = 0f)
    {
        Vector3 centre = Vector3.Transform(new Vector3(0f, 1.9f, 0f), world);
        _parts[0].Matrices[0] = world;
        _parts[0].Centre = centre;
        for (int i = 0; i < Axles.Length; i++)
        {
            var hub = new Vector3(0f, HubHeightMeters, Axles[i].Z);
            _parts[i + 1].Matrices[0] = Matrix4x4.CreateTranslation(-hub) * Matrix4x4.CreateRotationX(rolledMeters / HubHeightMeters)
                * Matrix4x4.CreateTranslation(hub) * world;
            _parts[i + 1].Centre = centre;
        }
    }

    private static LoadedModelAsset Only(LoadedModelAsset truck, string id, Func<string, bool> isWanted) => new(id,
        [.. truck.LodLevels.Select(level => new ModelLodLevel(level.LodIndex, [.. level.Parts.Where(part => isWanted(part.Name))]))],
        truck.LocalBounds, truck.EmbeddedTextures);
}
