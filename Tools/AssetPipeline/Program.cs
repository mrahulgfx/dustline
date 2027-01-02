using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dustline.AssetPipeline;

/// <summary>
/// Reproducible local asset import tool that copies approved runtime assets required by the C# game
/// from the preserved read-only <c>GameInRust/native/assets</c> archive into <c>Assets/</c> and writes
/// a deterministic SHA-256 manifest without creating runtime dependencies on <c>GameInRust</c>.
/// </summary>
internal static class Program
{
    private static readonly string[] AudioNames =
    [
        "wind", "radio", "slide", "whiz", "thud",
        "rifle_far0", "rifle_far1", "hit_earth0", "hit_earth1", "hit_earth2",
        "hit_earth3", "hit_stone0", "hit_stone1", "hit_stone2", "hit_stone3", "hit_metal0",
        "hit_metal1", "hit_metal2", "hit_metal3", "hit_metal4", "hit_glass0", "hit_glass1",
        "hit_glass2", "hit_body0", "hit_body1", "hit_body2", "hit_body3", "hit_head0",
        "hit_head1", "hit_head2", "ricochet0", "ricochet1", "ricochet2", "shell0",
        "shell1", "shell2", "shell3", "step0", "step1", "step2",
        "step3", "step4", "step5", "step_sand0", "step_sand1", "step_sand2",
        "step_sand3", "step_sand4", "step_sand5", "fall0", "fall1", "fall2",
        "say_what0", "say_contact0", "say_lost0", "say_hurt0", "say_death0", "say_down0",
        "say_body0", "say_cover0", "say_reload0", "talk10_6_0", "talk10_6_1", "talk11_7_0",
        "talk11_7_1", "talk11_7_2", "talk11_7_3", "talk12_55_0", "talk12_55_1", "talk12_55_2",
        "talk12_60_0", "talk12_60_1", "talk12_60_2", "talk12_61_0", "talk12_62_0", "talk12_6_0",
        "talk12_6_1", "talk1_0_0", "talk1_7_0", "talk1_7_1", "talk1_7_2", "talk2_7_0",
        "talk2_9_0", "talk2_9_1", "talk2_9_2", "talk3_9_0", "talk3_9_1", "talk3_9_2",
        "talk4_13_0", "talk4_8_0", "talk5_11_0", "talk5_11_1", "talk5_11_2", "talk5_9_0",
        "talk6_8_0", "talk6_8_1", "talk6_8_2", "talk6_8_3", "talk7_9_0", "talk7_9_1",
        "talk7_9_2", "talk8_3_0", "talk8_3_1", "talk8_3_2", "talk9_8_0", "talk9_8_1",
        "talk9_8_2", "talk9_8_3", "talk9_8_4", "talk9_8_5", "music_menu",
        "boom0", "boom1", "beep", "rotor", "camera_off", "engine", "skid", "land", "spotted",
        "cover", "belt", "ak0", "ak1", "ak2", "eagle0", "eagle1", "eagle2", "lmg0", "lmg1", "lmg2",
        "air_snow", "air_coast", "step_snow0", "step_snow1", "step_snow2", "step_snow3", "step_snow4", "step_snow5",
        "pin", "flash", "bounce0", "bounce1", "say_frag0", "door", "rifle_sd0", "rifle_sd1", "rifle_sd2"
    ];

    private static readonly string[] BriefingAudio =
    [
        "brief1_0", "brief1_1", "brief1_2", "brief1_3", "brief1_4", "brief1_5", "brief1_6", "radio1_0", "radio1_1", "radio1_2", "radio1_3",
        "brief2_0", "brief2_1", "brief2_2", "brief2_3", "brief2_4", "radio2_0", "radio2_1", "radio2_2",
        "brief3_0", "brief3_1", "brief3_2", "brief3_3", "brief3_4", "radio3_0", "radio3_1", "radio3_2", "radio3_3",
        "brief4_0", "brief4_1", "brief4_2", "brief4_3", "brief4_4", "radio4_0", "radio4_1", "radio4_2",
        "brief5_0", "brief5_1", "brief5_2", "brief5_3", "brief5_4", "radio5_0", "radio5_1", "radio5_2"
    ];

    private static readonly string[] MenuAudio = ["menu_move", "menu_choose", "menu_back", "menu_deploy"];

    // The archive predates these mixes. Verify the installed copies instead of overwriting them.
    private static readonly string[] GunAudio =
    [
        "rifle0", "rifle1", "rifle2", "pistol0", "pistol1", "pistol2", "smg_sd0", "smg_sd1", "smg_sd2",
        "marksman0", "marksman1", "marksman2", "shotgun0", "shotgun1", "shotgun2",
        "magnum0", "magnum1", "magnum2", "sniper0", "sniper1", "sniper2",
        "goshawk_close", "goshawk_distant", "goshawk_indoor", "goshawk_far0", "goshawk_far1",
        "mag_release", "mag_out", "mag_in", "bolt", "bolt_pull", "clip_out", "clip_in", "slide_home",
        "shell_in0", "shell_in1", "shell_in2", "shell_in3", "shell_bolt", "draw", "empty"
    ];

    private static readonly ImportEntry[] ApprovedOutpost07Entries =
    [
        .. AudioNames.Select(name => new ImportEntry($"sounds/{name}.ogg", $"Audio/{name}.ogg", "Audio", "Approved Dustline gameplay and radio audio")),
        .. GunAudio.Select(name => new ImportEntry(null, $"Audio/{name}.ogg", "Audio", "Dustline weapons, CC0 recordings")),

        .. MenuAudio.Select(name => new ImportEntry(null, $"Audio/{name}.ogg", "Audio", "Original Dustline menu clicks, Tools/menu_sounds.py")),
        .. BriefingAudio.Select(name => new ImportEntry(null, $"Audio/{name}.ogg", "Audio", "Dustline voices by Kokoro-82M (Apache 2.0), Tools/voices.py")),
        new(null, "Audio/music_game.ogg", "Audio", "Google Flow Music, Desert Recon, looped by Tools/game_music.py"),
        new(null, "Audio/rain.ogg", "Audio", "Original Dustline rain, Tools/weather_sounds.py"),
        new(null, "Audio/flow_close.ogg", "Audio", "Google Flow, close rifle report"),
        new(null, "Audio/flow_distant.ogg", "Audio", "Google Flow, distant rifle report"),
        new(null, "Audio/flow_indoor.ogg", "Audio", "Google Flow, indoor rifle report"),

        // Required attribution & credits
        new(null, "CREDITS.txt", "Credits", "CC-BY-4.0 / CC0 / SIL-OFL-1.1 attribution ledger"),

        // Letters of the HUD and the menus
        new("fonts/Rajdhani-Bold.ttf", "Fonts/Rajdhani-Bold.ttf", "Font", "SIL-OFL-1.1 Rajdhani by Indian Type Foundry"),
        new("fonts/Rajdhani-Medium.ttf", "Fonts/Rajdhani-Medium.ttf", "Font", "SIL-OFL-1.1 Rajdhani by Indian Type Foundry"),
        new("fonts/OFL.txt", "Fonts/OFL.txt", "Credits", "Licence of Rajdhani"),
        new("../art/brand/game-falcon.png", "Textures/Brand/game-falcon.png", "Brand", "Original Dustline falcon"),
        new("../art/brand/game-wordmark.png", "Textures/Brand/game-wordmark.png", "Brand", "Original Dustline lettering"),
        new(null, "Textures/Brand/loading.jpg", "Brand", "A view of Outpost 07 from the game, for the loading screen"),
        new("../art/brand/game-wordmark-small.png", "Textures/Brand/game-wordmark-small.png", "Brand", "Original Dustline lettering for page heads"),

        // Outpost 07 & outer desert camp level geometry and placement descriptors
        new("level/outpost.glb", "Maps/Outpost07/outpost.glb", "Environment", "Original Dustline Outpost 07 compound"),
        new("level/outpost.txt", "Maps/Outpost07/outpost.txt", "MapData", "Outpost 07 collision boxes, props, and signs"),
        new(null, "Maps/Headquarters/headquarters.glb", "Environment", "Original Dustline briefing room, built by Tools/headquarters.py"),
        new("level/camp.glb", "Maps/Outpost07/camp.glb", "Environment", "Outer Outpost 07 desert camp structures"),
        new("level/camp.txt", "Maps/Outpost07/camp.txt", "MapData", "Outer camp collision and prop placements"),

        new(null, "Maps/Headquarters/mouths.txt", "MapData", "How far the mouths open in the briefing, Tools/voices.py"),

        // Missions 2 to 5
        new(null, "Maps/SaltFlats/salt.glb", "Environment", "Original Dustline salt flats"),
        new(null, "Maps/SaltFlats/salt.txt", "MapData", "Salt flats collision boxes and props"),
        new(null, "Maps/Quarry/quarry.glb", "Environment", "Original Dustline quarry"),
        new(null, "Maps/Quarry/quarry.txt", "MapData", "Quarry collision boxes and props"),
        new(null, "Maps/PumpStation/pump.glb", "Environment", "Original Dustline pump station"),
        new(null, "Maps/PumpStation/pump.txt", "MapData", "Pump station collision boxes and props"),
        new(null, "Maps/Northgate/north.glb", "Environment", "Original Dustline border crossing"),
        new(null, "Maps/Northgate/north.txt", "MapData", "Northgate collision boxes and props"),

        // Military vehicles placed in Outpost 07 / camp
        new("models/jeep.glb", "Models/Vehicles/jeep.glb", "Vehicle", "CC-BY-4.0 UAZ 001 by hawol (modified)"),
        new(null, "Models/Vehicles/truck.glb", "Vehicle", "Original Dustline 3-axle military truck"),
        new("models/uh60.glb", "Models/Vehicles/uh60.glb", "Vehicle", "Approved utility helicopter on Outpost 07 helipad"),

        // Characters, their rifle and their movement (retargeted clips, not raw recordings)
        // Made by Tools/soldiers.py from the artist's original. The archive's version is worse and must not come back.
        new(null, "Models/Characters/characters_guard.glb", "Character", "CC-BY-4.0 artist-made soldier (modified), see CREDITS.txt"),
        new(null, "Models/Characters/characters_kestrel.glb", "Character", "CC-BY-4.0 artist-made soldier (modified), see CREDITS.txt"),
        new("models/characters_hale.glb", "Models/Characters/characters_hale.glb", "Character", "Colonel Hale at the headquarters, see CREDITS.txt"),
        new("models/characters_tanya.glb", "Models/Characters/characters_tanya.glb", "Character", "Tanya Volkov at the headquarters, see CREDITS.txt"),
        new("models/characters_david.glb", "Models/Characters/characters_david.glb", "Character", "David Mercer at the headquarters, see CREDITS.txt"),
        new("models/characters_arctic.glb", "Models/Characters/characters_arctic.glb", "Character", "Soldier in white for the snow missions, see CREDITS.txt"),
        new("models/characters_noah.glb", "Models/Characters/characters_noah.glb", "Character", "Noah Reed at the quarry, see CREDITS.txt"),
        new("models/rifle.glb", "Models/Weapons/rifle.glb", "Weapon", "CC-BY-4.0 AR-15 by IVA (modified), third-person M4A1"),
        new("models/fp_m4a1.glb", "Models/Weapons/fp_m4a1.glb", "Weapon", "CC-BY-4.0 AR-15 by IVA (modified) with first-person arms, see CREDITS.txt"),
        new("models/fp_p226.glb", "Models/Weapons/fp_p226.glb", "Weapon", "First-person P226 with arms, source not recorded: ask the owner before any release"),
        new("models/fp_ak.glb", "Models/Weapons/fp_ak.glb", "Weapon", "CC-BY-4.0 AKM by kennethtzh (modified) with first-person arms, see CREDITS.txt"),
        new("models/fp_mp5.glb", "Models/Weapons/fp_mp5.glb", "Weapon", "CC-BY-4.0 MP5SD by ecler (modified) with first-person arms, see CREDITS.txt"),
        new(null, "Models/Weapons/fp_saker.glb", "Weapon", "CC-BY-4.0 M110 by D_U, changed suppressor and finish, see CREDITS.txt"),
        new("models/fp_m110.glb", "Models/Weapons/fp_m110.glb", "Weapon", "CC-BY-4.0 M110 SASS by D_U (modified) with first-person arms, see CREDITS.txt"),
        new("models/fp_eagle.glb", "Models/Weapons/fp_eagle.glb", "Weapon", "CC-BY-4.0 Desert Eagle by drcrazzie (modified) with first-person arms, see CREDITS.txt"),
        new("models/fp_m1014.glb", "Models/Weapons/fp_m1014.glb", "Weapon", "CC-BY-4.0 Benelli M4 by drollShark (modified) with first-person arms, see CREDITS.txt"),
        new("models/fp_m249.glb", "Models/Weapons/fp_m249.glb", "Weapon", "CC-BY-4.0 M249 by Nortenko Dmytro (modified) with first-person arms, see CREDITS.txt"),
        new("../src/moves.bin", "Animations/soldier_moves.bin", "Animation", "Mixamo rifle clips retargeted by GameInRust/native/art/moves.py"),

        // Military, industrial, and interior/security props
        new("models/old_military_crate.glb", "Models/Props/old_military_crate.glb", "Prop", "Approved military supply crate (LOD0..2)"),
        new("models/Barrel_02.glb", "Models/Props/Barrel_02.glb", "Prop", "Approved fuel barrel (LOD0..2)"),
        new("models/concrete_road_barrier.glb", "Models/Props/concrete_road_barrier.glb", "Prop", "Approved concrete Jersey barrier (LOD0..2)"),
        new("models/rollershutter_door.glb", "Models/Props/rollershutter_door.glb", "Prop", "Approved hangar rollershutter door (LOD0..2)"),
        new("models/security_light.glb", "Models/Props/security_light.glb", "Prop", "Approved wall security floodlight (LOD0..2)"),
        new("models/exterior_aircon_unit.glb", "Models/Props/exterior_aircon_unit.glb", "Prop", "Approved industrial HVAC unit (LOD0..2)"),
        new("models/utility_box_01.glb", "Models/Props/utility_box_01.glb", "Prop", "Approved electrical utility cabinet (LOD0..2)"),
        new("models/charge.glb", "Models/Props/charge.glb", "Prop", "Original Dustline demolition charge"),
        new("models/cctv.glb", "Models/Props/cctv.glb", "Prop", "Original Dustline security camera"),
        new("models/crate.glb", "Models/Props/crate.glb", "Prop", "Original Dustline tactical weapon case"),
        new(null, "Models/Props/door.glb", "Prop", "Original Dustline door, Tools/places.py"),
        new("models/suppressor.glb", "Models/Props/suppressor.glb", "Prop", "Original Dustline silencer"),
        .. new[] { "paint", "canvas" }.SelectMany(name => new[] { "", "_normal", "_rough" }.Select(part => new ImportEntry(null, $"Textures/{name}{part}.jpg", "Texture", "Original Dustline surface, Tools/surfaces.py"))),
        new("models/medkit.glb", "Models/Props/medkit.glb", "Prop", "Original Dustline medical bag"),
        new("models/nade_frag.glb", "Models/Props/nade_frag.glb", "Prop", "Original Dustline hand grenade"),
        new("models/nade_flash.glb", "Models/Props/nade_flash.glb", "Prop", "Original Dustline flashbang"),
        new("models/terminal.glb", "Models/Props/terminal.glb", "Prop", "Original Dustline command terminal"),

        // Rocks and desert vegetation
        new("models/quiver_tree_01.glb", "Models/Vegetation/quiver_tree_01.glb", "Vegetation", "Approved desert quiver tree (LOD0..2)"),
        new("models/namaqualand_boulder_02.glb", "Models/Vegetation/namaqualand_boulder_02.glb", "Rock", "Approved desert boulder (LOD0..2)"),
        new("models/rock_09.glb", "Models/Vegetation/rock_09.glb", "Rock", "Approved desert rock cluster (LOD0..2)"),
        new("models/shrub_04.glb", "Models/Vegetation/shrub_04.glb", "Vegetation", "Approved desert scrub bush (LOD0..2)"),
        new("models/grass.glb", "Models/Vegetation/grass.glb", "Vegetation", "Original Dustline desert grass tuft (LOD0..2)"),

        new("models/pine.glb", "Models/Vegetation/pine.glb", "Vegetation", "Original Dustline pine"),
        new("models/crag.glb", "Models/Vegetation/crag.glb", "Rock", "Approved crag"),
        new("models/stone.glb", "Models/Vegetation/stone.glb", "Rock", "Approved stone"),

        // Shared environment PBR surface textures (CC0 Poly Haven / procedural) & hangar signs
        new("textures/concrete_wall_004.jpg", "Textures/concrete_wall_004.jpg", "Texture", "CC0 concrete wall albedo"),
        new("textures/concrete_wall_004_normal.jpg", "Textures/concrete_wall_004_normal.jpg", "Texture", "CC0 concrete wall normal"),
        new("textures/rusty_metal_02.jpg", "Textures/rusty_metal_02.jpg", "Texture", "CC0 rusty corrugated metal albedo"),
        new("textures/rusty_metal_02_normal.jpg", "Textures/rusty_metal_02_normal.jpg", "Texture", "CC0 rusty corrugated metal normal"),
        new("textures/weathered_brown_planks.jpg", "Textures/weathered_brown_planks.jpg", "Texture", "CC0 weathered wood planks albedo"),
        new("textures/weathered_brown_planks_normal.jpg", "Textures/weathered_brown_planks_normal.jpg", "Texture", "CC0 weathered wood planks normal"),
        new("textures/sandy_gravel_02.jpg", "Textures/sandy_gravel_02.jpg", "Texture", "CC0 desert sandy gravel albedo"),
        new("textures/sandy_gravel_02_normal.jpg", "Textures/sandy_gravel_02_normal.jpg", "Texture", "CC0 desert sandy gravel normal"),
        new("textures/asphalt.jpg", "Textures/asphalt.jpg", "Texture", "CC0 road asphalt albedo"),
        new("textures/asphalt_normal.jpg", "Textures/asphalt_normal.jpg", "Texture", "CC0 road asphalt normal"),
        new("textures/plaster.jpg", "Textures/plaster.jpg", "Texture", "CC0 interior plaster albedo"),
        new("textures/plaster_normal.jpg", "Textures/plaster_normal.jpg", "Texture", "CC0 interior plaster normal"),
        new("textures/floor.jpg", "Textures/floor.jpg", "Texture", "CC0 interior floor albedo"),
        new("textures/floor_normal.jpg", "Textures/floor_normal.jpg", "Texture", "CC0 interior floor normal"),
        new("textures/floor_rough.jpg", "Textures/floor_rough.jpg", "Texture", "CC0 interior floor roughness"),
        new("textures/worn.jpg", "Textures/worn.jpg", "Texture", "CC0 hangar worn concrete albedo"),
        new("textures/worn_normal.jpg", "Textures/worn_normal.jpg", "Texture", "CC0 hangar worn concrete normal"),
        new("textures/worn_rough.jpg", "Textures/worn_rough.jpg", "Texture", "CC0 hangar worn concrete roughness"),
        new("textures/sign0.png", "Textures/sign0.png", "Texture", "Original Dustline hangar sign 0"),
        new("textures/sign1.png", "Textures/sign1.png", "Texture", "Original Dustline hangar sign 1"),
        new("textures/sign2.png", "Textures/sign2.png", "Texture", "Original Dustline hangar sign 2"),
        new("textures/sign3.png", "Textures/sign3.png", "Texture", "Original Dustline hangar sign 3"),
        new("textures/sign4.png", "Textures/sign4.png", "Texture", "Original Dustline hangar sign 4"),
        new("textures/sign5.png", "Textures/sign5.png", "Texture", "Original Dustline hangar sign 5"),
        new("textures/sign6.png", "Textures/sign6.png", "Texture", "Original Dustline hangar sign 6")
    ];

    private static int Main(string[] args)
    {
        string workspaceRoot = args.Length > 0 ? Path.GetFullPath(args[0]) : FindWorkspaceRoot();
        string sourceRoot = Path.Combine(workspaceRoot, "GameInRust", "native", "assets");
        string targetRoot = Path.Combine(workspaceRoot, "Assets");

        if (!Directory.Exists(sourceRoot))
        {
            Console.Error.WriteLine($"Source asset archive not found: '{sourceRoot}'.");
            return 1;
        }

        Directory.CreateDirectory(targetRoot);
        var manifestItems = new List<ManifestRecord>(ApprovedOutpost07Entries.Length);
        long totalBytes = 0;
        int copiedCount = 0;

        foreach (ImportEntry entry in ApprovedOutpost07Entries)
        {
            string targetPath = Path.Combine(targetRoot, entry.TargetRelativePath.Replace('/', Path.DirectorySeparatorChar));
            // Without a source the project's own file is only checked and listed.
            string sourcePath = entry.SourceRelativePath is null
                ? targetPath
                : Path.Combine(sourceRoot, entry.SourceRelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(sourcePath))
            {
                Console.Error.WriteLine($"Missing required source asset: '{sourcePath}'.");
                return 1;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);

            string sourceHash = ComputeSha256(sourcePath);
            bool upToDate = File.Exists(targetPath) && ComputeSha256(targetPath) == sourceHash;
            if (!upToDate)
            {
                File.Copy(sourcePath, targetPath, overwrite: true);
                copiedCount++;
            }

            long length = new FileInfo(targetPath).Length;
            totalBytes += length;
            manifestItems.Add(new ManifestRecord(entry.TargetRelativePath, entry.Category, length, sourceHash, entry.Attribution));
        }

        string manifestPath = Path.Combine(targetRoot, "asset-manifest.json");
        string json = JsonSerializer.Serialize(
            new AssetManifest("Dustline missions 1 to 5", totalBytes, manifestItems),
            new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(manifestPath, json);

        Console.WriteLine(
            $"Imported {manifestItems.Count} runtime assets ({copiedCount} updated, {totalBytes / (1024.0 * 1024.0):F2} MiB total) into '{targetRoot}'.");
        return 0;
    }

    private static string FindWorkspaceRoot()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory, "Dustline.slnx")))
            {
                return directory;
            }

            directory = Directory.GetParent(directory)?.FullName;
        }

        return Directory.GetCurrentDirectory();
    }

    private static string ComputeSha256(string filePath)
    {
        using FileStream stream = File.OpenRead(filePath);
        byte[] hash = SHA256.HashData(stream);
        return Convert.ToHexStringLower(hash);
    }

    private sealed record ImportEntry(
        string? SourceRelativePath,
        string TargetRelativePath,
        string Category,
        string Attribution);

    private sealed record AssetManifest(
        [property: JsonPropertyName("profile")] string Profile,
        [property: JsonPropertyName("totalBytes")] long TotalBytes,
        [property: JsonPropertyName("assets")] IReadOnlyList<ManifestRecord> Assets);

    private sealed record ManifestRecord(
        [property: JsonPropertyName("path")] string Path,
        [property: JsonPropertyName("category")] string Category,
        [property: JsonPropertyName("sizeBytes")] long SizeBytes,
        [property: JsonPropertyName("sha256")] string Sha256,
        [property: JsonPropertyName("attribution")] string Attribution);
}
