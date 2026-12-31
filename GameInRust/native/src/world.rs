//! What the player sees of every place: ground, water, buildings, plants, sky and sun.
use crate::{squeeze, places::{self, CITY, COAST, DESERT, HQ, ICE, JAIL, OUTPOST, PEAK, PORT, Plant, QUARRY, SALT, SNOW, VALE, built, covered, height, indoors, land, place_of, road_near, snowy, surface}, story::Stage};
use bevy::{
    asset::{AssetEvent, AssetEventSystems, RenderAssetUsages},
    camera::visibility::VisibilityRange,
    gltf::GltfMaterialName,
    image::{ImageAddressMode, ImageFilterMode, ImageLoaderSettings, ImageSampler, ImageSamplerDescriptor},
    light::{CascadeShadowConfigBuilder, DirectionalLightShadowMap, EnvironmentMapLight, GeneratedEnvironmentMapLight, NotShadowCaster, Skybox},
    mesh::{Indices, MeshVertexBufferLayoutRef, PrimitiveTopology},
    pbr::{DistanceFog, ExtendedMaterial, FogFalloff, MaterialExtension, MaterialExtensionKey, MaterialExtensionPipeline, MeshPipelineKey},
    prelude::*,
    render::{Render, RenderApp, RenderSystems, view::ColorGrading},
    render::render_resource::{AsBindGroup, CompareFunction, Extent3d, PipelineCache, RenderPipelineDescriptor, SpecializedMeshPipelineError, TextureFormat, TextureViewDescriptor, TextureViewDimension},
    shader::ShaderRef,
};
use std::sync::{Arc, atomic::{AtomicBool, Ordering::Relaxed}};

/// Where the sun stands, as seen from the middle of the map.
pub const SUN: Vec3 = Vec3::new(24., 21., -39.);

/// The share of the way to go this frame when closing in on something at this rate: the same after a second whatever the frame rate.
pub fn ease(rate: f32, dt: f32) -> f32 {
    1. - (-rate * dt).exp()
}
pub fn smoothstep(x: f32, a: f32, b: f32) -> f32 {
    let t = ((x - a) / (b - a)).clamp(0., 1.);
    t * t * (3. - 2. * t)
}

/// The light and air of one place: the wave campaign first, then the five missions.
struct Mood {
    sky: usize,
    /// Direction to the sun or moon.
    from: Vec3,
    sun: u32,
    lux: f32,
    seen: f32,
    fill: f32,
    fog: u32,
    haze: f32,
    glow: f32,
    exposure: f32,
    saturation: f32,
    contrast: f32,
    warmth: f32,
}
/// What is left of the sky in a snowstorm at night.
const STORM: u32 = 0x202a36;
const MOODS: [Mood; places::PLACES] = [
    Mood { sky: 0, from: SUN, sun: 0xffdfb6, lux: 14000., seen: 1500., fill: 1600., fog: 0xd6c6ae, haze: 0.0045, glow: 0.45, exposure: 0.3, saturation: 1.12, contrast: 1.1, warmth: 0. },
    // Outpost 07: twenty to six, the first light.
    Mood { sky: 2, from: Vec3::new(30., 9., -30.), sun: 0xffb27a, lux: 6500., seen: 1400., fill: 1500., fog: 0x9a8f8f, haze: 0.0036, glow: 0.5, exposure: 0.8, saturation: 1., contrast: 1.1, warmth: 0.01 },
    // Salt Flats: bleached glare.
    Mood { sky: 0, from: Vec3::new(20., 34., -30.), sun: 0xffefd6, lux: 15500., seen: 1500., fill: 1050., fog: 0xc2cdd6, haze: 0.0024, glow: 0.3, exposure: 0.05, saturation: 0.98, contrast: 1.2, warmth: -0.01 },
    // The Quarry: dusty ochre.
    Mood { sky: 0, from: SUN, sun: 0xffd3a6, lux: 15000., seen: 1300., fill: 1100., fog: 0xc3b09c, haze: 0.0026, glow: 0.4, exposure: 0.16, saturation: 0.94, contrast: 1.2, warmth: 0.012 },
    // Pump Station Nine: night under sodium lamps.
    Mood { sky: 1, from: SUN, sun: 0xa9bfe8, lux: 900., seen: 1000., fill: 2600., fog: 0x0c1522, haze: 0.005, glow: 0.08, exposure: 1.35, saturation: 1.05, contrast: 1.22, warmth: -0.01 },
    // Northgate: cold dusk.
    Mood { sky: 2, from: Vec3::new(24., 9., -39.), sun: 0xffa873, lux: 7000., seen: 1300., fill: 1300., fog: 0x8d8088, haze: 0.0048, glow: 0.5, exposure: 0.75, saturation: 0.92, contrast: 1.1, warmth: -0.01 },
    // Black Ice: a snowstorm after dark.
    Mood { sky: 1, from: Vec3::new(30., 26., 24.), sun: 0x9fb6de, lux: 600., seen: 170., fill: 2300., fog: STORM, haze: 0.021, glow: 0.05, exposure: 1.3, saturation: 0.92, contrast: 1.16, warmth: -0.02 },
    // Friendly Fire: the same storm, a little later.
    Mood { sky: 1, from: Vec3::new(-24., 26., 30.), sun: 0xa3b8dc, lux: 750., seen: 190., fill: 2500., fog: STORM, haze: 0.0175, glow: 0.05, exposure: 1.35, saturation: 0.95, contrast: 1.16, warmth: -0.015 },
    // The Silent City: half past one, wet streets under a few lamps.
    Mood { sky: 1, from: Vec3::new(26., 30., 18.), sun: 0x9db4e4, lux: 850., seen: 900., fill: 2300., fog: 0x111823, haze: 0.0075, glow: 0.06, exposure: 1.4, saturation: 1., contrast: 1.2, warmth: -0.012 },
    // No Man Left Behind: the dead hour before morning.
    Mood { sky: 1, from: Vec3::new(-22., 28., 26.), sun: 0x9fb4d8, lux: 800., seen: 800., fill: 2300., fog: 0x121a20, haze: 0.0085, glow: 0.06, exposure: 1.38, saturation: 0.92, contrast: 1.2, warmth: -0.02 },
    // Red Harbour: the sky over the sea begins to pale.
    Mood { sky: 1, from: Vec3::new(34., 20., -16.), sun: 0xb9b4d4, lux: 1300., seen: 1500., fill: 2900., fog: 0x222a38, haze: 0.006, glow: 0.12, exposure: 1.36, saturation: 1.02, contrast: 1.18, warmth: 0. },
    // Broken Command: first light on wet lawns.
    Mood { sky: 2, from: Vec3::new(30., 11., -30.), sun: 0xffb98a, lux: 5200., seen: 1250., fill: 1450., fog: 0x8a8c94, haze: 0.0048, glow: 0.45, exposure: 0.82, saturation: 0.98, contrast: 1.1, warmth: 0. },
    // Silent Horizon: sunrise over the summit.
    Mood { sky: 2, from: Vec3::new(32., 10., -26.), sun: 0xffb06e, lux: 9500., seen: 1500., fill: 1500., fog: 0xa08c88, haze: 0.0034, glow: 0.6, exposure: 0.62, saturation: 1.04, contrast: 1.1, warmth: 0.01 },
];

/// The helicopter standing at the outpost. In the first mission one that flies takes its place.
#[derive(Component)]
pub struct OnPad;

/// Scenery that stands only in some places, one bit for each.
#[derive(Component)]
pub struct Only(u16);

#[derive(Asset, AsBindGroup, TypePath, Clone)]
pub struct Ground {
    #[texture(100)]
    #[sampler(101)]
    gravel: Handle<Image>,
    #[texture(102)]
    gravel_normal: Handle<Image>,
    #[texture(103)]
    paving: Handle<Image>,
    #[texture(104)]
    paved_normal: Handle<Image>,
    /// Which place this is the ground of.
    #[uniform(105)]
    place: Vec4,
}
impl MaterialExtension for Ground {
    fn fragment_shader() -> ShaderRef {
        "shaders/ground.wesl".into()
    }
}
#[derive(Asset, AsBindGroup, TypePath, Clone)]
pub struct Weathered {
    /// Whether it is glass, how much snow lies on it, how much sand has blown over it.
    #[uniform(100)]
    wear: Vec4,
    /// Rooms where neither snow nor sand gets in: low and high corner over the ground.
    #[uniform(101)]
    roof: Vec4,
}
impl MaterialExtension for Weathered {
    fn fragment_shader() -> ShaderRef {
        "shaders/weathered.wesl".into()
    }
    /// The nearest surface of every pixel is known before the light is worked out, so only that one gets any.
    /// Otherwise everything that may have gaps, such as needles, is lit layer behind layer.
    fn specialize(_: &MaterialExtensionPipeline, to: &mut RenderPipelineDescriptor, _: &MeshVertexBufferLayoutRef, key: MaterialExtensionKey<Self>) -> Result<(), SpecializedMeshPipelineError> {
        let lights = matches!(to.label.as_deref(), Some("opaque_mesh_pipeline" | "alpha_mask_mesh_pipeline"));
        if lights && key.mesh_key.contains(MeshPipelineKey::DEPTH_PREPASS) && let Some(depth) = &mut to.depth_stencil {
            (depth.depth_compare, depth.depth_write_enabled) = (Some(CompareFunction::Equal), Some(false));
        }
        Ok(())
    }
}
/// Open water. The mesh carries its depth at every point.
#[derive(Asset, AsBindGroup, TypePath, Clone)]
pub struct Water {
    /// The colour of deep water, and the height of its waves.
    #[uniform(100)]
    deep: Vec4,
}
impl MaterialExtension for Water {
    fn fragment_shader() -> ShaderRef {
        "shaders/water.wesl".into()
    }
}
type WaterMaterial = ExtendedMaterial<StandardMaterial, Water>;
type GroundMaterial = ExtendedMaterial<StandardMaterial, Ground>;
pub type WallMaterial = ExtendedMaterial<StandardMaterial, Weathered>;

#[derive(Resource)]
struct Finishes {
    walls: Vec<(&'static str, Handle<WallMaterial>)>,
    plain: Vec<(&'static str, Handle<StandardMaterial>)>,
}

/// How far away a prop's detail levels hand over, in metres. The last one is where it disappears.
#[derive(Component)]
pub struct Detail(pub [f32; 3]);

/// Models kept in memory from the start, so nothing pops in when a wave arrives. True once they are all here.
#[derive(Resource, Default)]
pub struct Loading(pub bool, /** How far it is, 0 to 1. */ pub f32);
#[derive(Resource)]
struct Kept(Vec<UntypedHandle>);
fn keep_loaded(mut commands: Commands, assets: Res<AssetServer>) {
    let props = TEXTS.iter().flat_map(|t| t.lines()).filter_map(|l| l.strip_prefix("prop ")?.split(' ').next()).filter(|n| *n != "grass_bermuda_01").map(|n| format!("models/{n}"));
    let mut names: Vec<String> = props.collect();
    names.sort();
    names.dedup();
    names.extend(["level/outpost", "level/camp", "level/salt", "level/quarry", "level/pump", "level/north", "level/ice", "level/vale", "level/city", "level/jail", "level/port", "level/hq", "level/peak", "models/characters_guard", "models/characters_meridian", "models/characters_arctic", "models/characters_seven", "models/characters_kestrel", "models/characters_david", "models/characters_elena", "models/characters_tanya", "models/characters_farah", "models/characters_noah", "models/grave", "models/photo", "models/falcon_pin", "models/envelope", "models/characters_hale", "models/rifle", "models/fp_m4a1", "models/fp_p226", "models/fp_ak", "models/fp_mp5", "models/fp_m110", "models/fp_eagle", "models/gun_ak", "models/gun_mp5", "models/gun_m110", "models/gun_eagle", "models/optic", "models/suppressor", "models/truck", "models/jeep_live", "models/helicopter", "models/cctv", "models/charge", "models/knife", "models/nade_frag", "models/nade_smoke", "models/nade_flash", "models/ring", "models/stim", "models/mags", "models/terminal", "models/crate", "models/medkit", "models/grass", "models/shrub_04", "models/pine", "models/crag", "models/stone"].map(String::from));
    let bare = crate::calibrate::wanted();
    // There everything else is read when it is chosen.
    names.retain(|n| !bare || n == "models/knife");
    let mut kept: Vec<UntypedHandle> = names
        .iter()
        .map(|n| assets.load::<WorldAsset>(GltfAssetLabel::Scene(0).from_asset(format!("{n}.glb"))).untyped())
        .collect();
    // Long or endless ones stay packed; the rest play so often that they are unpacked once and for all.
    let long = |n: &str| matches!(n, "engine" | "rotor" | "siren" | "wind" | "air_coast" | "air_snow" | "music_menu");
    kept.extend(SOUNDS.iter().filter(|_| !bare).map(|n| {
        let path = format!("sounds/{n}.ogg");
        if long(n) { assets.load::<AudioSource>(path).untyped() } else { assets.load::<crate::fx::Clip>(path).untyped() }
    }));
    kept.extend(crate::radio::files().filter(|_| !bare).map(|n| assets.load::<AudioSource>(format!("sounds/{n}.ogg")).untyped()));
    commands.insert_resource(Kept(kept));
}
pub const SOUNDS: &[&str] = &[
    "ak0", "ak1", "ak2", "ak_far0", "ak_far1", "beep", "bolt", "boom0", "boom1", "camera_off", "crash", "draw", "eagle0", "eagle1", "eagle2", "empty",
    "engine", "knife", "land", "mag_in", "mag_out", "mag_release", "marksman0", "marksman1", "marksman2",
    "marksman_far0", "marksman_far1", "pin", "pistol0", "pistol1", "pistol2", "pistol_sd0", "pistol_sd1", "pistol_sd2", "radio",
    "rifle0", "rifle1", "rifle2", "rifle_far0", "rifle_far1", "rifle_sd0", "rifle_sd1", "rifle_sd2", "rotor", "siren",
    "skid", "slide", "smg_far0", "smg_far1", "smg_sd0", "smg_sd1", "smg_sd2", "spotted", "step0", "step1", "step2", "step3",
    "thud", "vault", "whiz", "wind",
    "hit_earth0", "hit_earth1", "hit_earth2", "hit_stone0", "hit_stone1", "hit_stone2", "hit_metal0", "hit_metal1", "hit_metal2", "hit_glass0", "hit_body0", "hit_body1", "hit_body2", "hit_head0", "hit_head1", "ricochet0", "ricochet1", "step_sand0", "step_sand1",
    "step_sand2", "step_sand3", "step_snow0", "step_snow1", "step_snow2", "step_snow3", "step_grass0", "step_grass1", "step_grass2", "step_grass3", "fall0", "fall1", "air_coast", "air_snow",
    "say_contact0", "say_what0", "say_lost0", "say_body0", "say_reload0", "say_cover0", "say_down0", "say_frag0", "say_frag1", "say_hurt0", "say_death0",
    "music_menu",
    "shotgun0", "shotgun1", "shotgun2", "lmg0", "lmg1", "lmg2", "belt", "flash", "smoke",
    "bolt_pull", "clip_in", "clip_out", "cover", "door", "slide_home", "shell_bolt", "shell_in0", "shell_in1", "shell_in2", "shell_in3", "rung0", "rung1", "rung2", "rung3",
    "shell0", "shell1", "shell2", "shell3", "bounce0", "bounce1", "bounce2", "pebble0", "pebble1", "step4", "step5", "step_sand4", "step_sand5", "step_snow4", "step_snow5", "step_grass4", "step_grass5",
    "fall2", "hit_body3", "hit_head2", "hit_metal3", "hit_metal4", "hit_stone3", "hit_earth3", "hit_glass1", "hit_glass2", "ricochet2",
];
/// Set by the renderer while every shader asked for so far is compiled.
#[derive(Resource, Clone, Default)]
pub struct ShadersReady(Arc<AtomicBool>);
impl ShadersReady {
    pub fn yes(&self) -> bool {
        self.0.load(Relaxed)
    }
}
fn watch_shaders(cache: Res<PipelineCache>, ready: Res<ShadersReady>) {
    ready.0.store(cache.waiting_pipelines().next().is_none(), Relaxed);
}
fn check_loading(assets: Res<AssetServer>, kept: Res<Kept>, shaders: Res<ShadersReady>, mut loading: ResMut<Loading>, mut settled: Local<u32>) {
    if loading.0 {
        return;
    }
    // Everything has to stay ready for a while, because each new thing drawn can ask for another shader.
    let here = kept.0.iter().filter(|h| assets.is_loaded_with_dependencies(*h)).count();
    let ready = shaders.yes() && here == kept.0.len();
    *settled = if ready { *settled + 1 } else { 0 };
    loading.1 = loading.1.max(here as f32 / kept.0.len() as f32 * 0.8 + *settled as f32 / 300.);
    if *settled > 60 {
        loading.0 = true;
    }
}

pub struct WorldPlugin;
impl Plugin for WorldPlugin {
    fn build(&self, app: &mut App) {
        let ready = ShadersReady::default();
        app.insert_resource(ready.clone());
        app.sub_app_mut(RenderApp).insert_resource(ready).add_systems(Render, watch_shaders.in_set(RenderSystems::Cleanup));
        app.add_plugins((MaterialPlugin::<GroundMaterial>::default(), MaterialPlugin::<WallMaterial>::default(), MaterialPlugin::<WaterMaterial>::default()))
            .insert_resource(DirectionalLightShadowMap { size: 2048 })
            .insert_resource(GlobalAmbientLight::NONE)
            .init_resource::<Loading>()
            .add_systems(Startup, (build, keep_loaded, load_skies))
            .add_systems(Update, (check_loading.run_if(crate::menus::world_may_come), finish_meshes, cast_lamps, ((set_mood, grow.run_if(|| !crate::calibrate::wanted())).run_if(resource_changed::<Stage>), dress_sky, settle_sky).chain(), dim_indoors, light_player.run_if(in_state(crate::game::Phase::Playing))))
            // In the same frame the picture arrives, before the graphics card gets its copy.
            .add_systems(PostUpdate, add_mipmaps.after(AssetEventSystems));
    }
}

/// The outpost itself, then what each mission's place adds or has instead.
const TEXTS: [&str; places::PLACES] = [
    include_str!("../assets/level/outpost.txt"), include_str!("../assets/level/camp.txt"), include_str!("../assets/level/salt.txt"),
    include_str!("../assets/level/quarry.txt"), include_str!("../assets/level/pump.txt"), include_str!("../assets/level/north.txt"),
    include_str!("../assets/level/ice.txt"), include_str!("../assets/level/vale.txt"), include_str!("../assets/level/city.txt"), include_str!("../assets/level/jail.txt"),
    include_str!("../assets/level/port.txt"), include_str!("../assets/level/hq.txt"), include_str!("../assets/level/peak.txt"),
];
/// The level files a place is made of. The first mission plays at the outpost of the waves.
fn texts(place: usize) -> &'static [&'static str] {
    if place == DESERT { &TEXTS[..2] } else { &TEXTS[place..=place] }
}

/// Rows of numbers that start with one word in a level file.
fn rows<'a>(text: &'a str, word: &str) -> impl Iterator<Item = Vec<f32>> + 'a {
    let word = word.to_string();
    text.lines().filter_map(move |l| l.strip_prefix(word.as_str())?.strip_prefix(' ')).map(|l| l.split(' ').map(|v| v.parse().unwrap()).collect())
}
/// Everything solid, as low and high corners.
pub fn parse_solids(place: usize) -> Vec<(Vec3, Vec3)> {
    let mut solids: Vec<(Vec3, Vec3)> = texts(place).iter().flat_map(|t| rows(t, "box")).map(|n| (Vec3::new(n[0], n[1], n[2]), Vec3::new(n[3], n[4], n[5]))).collect();
    // The level files give a boulder one square box, whichever way it is turned. A row of small ones follows its shape.
    for text in texts(place) {
        for n in rows(text, "prop namaqualand_boulder_02") {
            let (at, size, turn) = (Vec3::new(n[0], if place > DESERT { n[1] + height(place, n[0], n[2]) } else { n[1] }, n[2]), n[3], n[4]);
            solids.retain(|(lo, hi)| ((*lo + *hi) / 2. - at).xz().length() > 0.6);
            let along = Quat::from_rotation_y(turn) * Vec3::X * size;
            for i in -2..=2 {
                let (c, half) = (at + along * i as f32 * 0.4, size * 0.48);
                solids.push((c - Vec3::new(half, 1.5, half), c + Vec3::new(half, 0.8 * size, half)));
            }
        }
    }
    solids
}

/// Props down a slope whose height in `sites.py` is not the ground's hang in the air. What is large (a pier, a heap that goes deep) or stands on a floor or on something else is left out, and so is the quarry's jeep, whose box is its own.
#[test]
fn nothing_floats() {
    let mut bad = vec![];
    for place in SALT..places::PLACES {
        let solids = parse_solids(place);
        for (lo, hi) in &solids {
            // `solid` in `sites.py` goes 1.5 m into the ground.
            let (foot, mid) = (lo.y + 1.5, (*lo + *hi) / 2.);
            let up = foot - [(lo.x, lo.z), (lo.x, hi.z), (hi.x, lo.z), (hi.x, hi.z)].map(|(x, z)| height(place, x, z)).into_iter().fold(f32::MAX, f32::min);
            let held = solids.iter().any(|(a, b)| (b.y - foot).abs() < 0.4 && a.x < hi.x && b.x > lo.x && a.z < hi.z && b.z > lo.z);
            if up > 0.6 && !held && (hi.x - lo.x).max(hi.z - lo.z) < 5.5 && !indoors(place, mid.xz()) && (place, mid.x) != (QUARRY, -88.) {
                bad.push(format!("{place}: {:.1}, {:.1} is {up:.2} m up", mid.x, mid.z));
            }
        }
    }
    assert!(bad.is_empty(), "{}", bad.join(", "));
}

/// A cable to slide down: the way to step off the platform, and its two ends.
#[derive(Clone)]
pub struct Zip {
    pub off: Vec2,
    pub from: Vec3,
    pub to: Vec3,
}
#[derive(Clone)]
pub struct Ladder {
    pub at: Vec2,
    /// Points away from the tower.
    pub out: Vec2,
    pub foot: f32,
    pub top: f32,
    /// How far in front of the ladder the way is kept clear.
    pub reach: f32,
    pub zip: Option<Zip>,
}
pub fn parse_ladders(place: usize) -> Vec<Ladder> {
    texts(place).iter().flat_map(|t| rows(t, "ladder"))
        .map(|n| Ladder {
            at: Vec2::new(n[1], n[2]),
            out: Vec2::new(n[3], n[4]),
            foot: n[5],
            top: n[6],
            reach: n[7],
            zip: (n.len() > 8).then(|| Zip { off: Vec2::new(n[8], n[9]), from: Vec3::from_slice(&n[10..]), to: Vec3::from_slice(&n[13..]) }),
        })
        .collect()
}

fn tiling() -> ImageSampler {
    ImageSampler::Descriptor(ImageSamplerDescriptor {
        address_mode_u: ImageAddressMode::Repeat,
        address_mode_v: ImageAddressMode::Repeat,
        mag_filter: ImageFilterMode::Linear,
        min_filter: ImageFilterMode::Linear,
        mipmap_filter: ImageFilterMode::Linear,
        anisotropy_clamp: 8,
        ..default()
    })
}

fn tiled(assets: &AssetServer, name: &str, srgb: bool) -> Handle<Image> {
    assets
        .load_builder()
        .with_settings(move |s: &mut ImageLoaderSettings| {
            s.is_srgb = srgb;
            s.sampler = tiling();
        })
        .load(format!("textures/{name}.jpg"))
}

fn build(
    mut commands: Commands,
    assets: Res<AssetServer>,
    mut meshes: ResMut<Assets<Mesh>>,
    mut ground: ResMut<Assets<GroundMaterial>>,
    mut water: ResMut<Assets<WaterMaterial>>,
    mut walls: ResMut<Assets<WallMaterial>>,
    mut plain: ResMut<Assets<StandardMaterial>>,
) {
    let mut earth = |place: usize| {
        MeshMaterial3d(ground.add(GroundMaterial {
            base: StandardMaterial { reflectance: 0.3, ..default() },
            extension: Ground {
                gravel: tiled(&assets, "sandy_gravel_02", true),
                gravel_normal: tiled(&assets, "sandy_gravel_02_normal", false),
                paving: tiled(&assets, "asphalt", true),
                paved_normal: tiled(&assets, "asphalt_normal", false),
                place: Vec4::splat(place as f32),
            },
        }))
    };
    // The editor shows people and guns on a plain floor and needs none of the places.
    let bare = crate::calibrate::wanted();
    if !bare {
        commands.spawn((Only(1 << OUTPOST | 1 << DESERT), Visibility::Hidden, Mesh3d(meshes.add(ground_mesh(DESERT, Vec2::splat(-55.), 220, 0.5))), earth(DESERT)));
    }
    // The country comes in tiles, so what lies behind the camera is not drawn. Each place is laid out on a thread of its own.
    let made: Vec<Vec<Mesh>> = std::thread::scope(|s| {
        let work: Vec<_> = (DESERT..if bare { DESERT } else { places::PLACES })
            .map(|place| {
                s.spawn(move || {
                    let mut tiles: Vec<Mesh> = (0..64).map(|t| ground_mesh(place, Vec2::new((t % 8) as f32, (t / 8) as f32) * 40. - 160., 40, 1.)).collect();
                    // Everything out to the horizon, in broad strokes.
                    tiles.push(ground_mesh(place, Vec2::splat(-FAR), (FAR / 4.) as usize, 8.));
                    tiles.push(lid_mesh(place));
                    tiles.extend(water_mesh(place));
                    tiles
                })
            })
            .collect();
        work.into_iter().map(|w| w.join().unwrap()).collect()
    });
    for (tiles, place) in made.into_iter().zip(DESERT..) {
        let soil = earth(place);
        for (i, mesh) in tiles.into_iter().enumerate() {
            let mut tile = commands.spawn((Only(1 << place), Visibility::Hidden, Mesh3d(meshes.add(mesh))));
            if i < 66 {
                tile.insert(soil.clone());
            } else {
                let deep = if place == SALT { Vec4::new(0.10, 0.30, 0.29, 0.25) } else { Vec4::new(0.012, 0.035, 0.045, 1.) };
                let base = StandardMaterial { perceptual_roughness: 0.08, reflectance: 0.5, alpha_mode: AlphaMode::Blend, ..default() };
                tile.insert((MeshMaterial3d(water.add(WaterMaterial { base, extension: Water { deep } })), NotShadowCaster));
            }
        }
    }
    // In the storm the sky is as grey as the snow in the air, so nothing stands out against it.
    let murk = plain.add(StandardMaterial { base_color: Color::srgb_u8((STORM >> 16) as u8, (STORM >> 8) as u8, STORM as u8), unlit: true, fog_enabled: false, cull_mode: None, ..default() });
    commands.spawn((Only(1 << ICE | 1 << VALE), Visibility::Hidden, Mesh3d(meshes.add(Sphere::new(640.))), MeshMaterial3d(murk), NotShadowCaster));
    // Leaves and needles are single sheets, seen from both sides.
    let plant = walls.add(WallMaterial {
        base: StandardMaterial {
            perceptual_roughness: 0.9,
            reflectance: 0.2,
            double_sided: true,
            cull_mode: None,
            ..default()
        },
        extension: Weathered { wear: Vec4::ZERO, roof: Vec4::ZERO },
    });
    let bough = walls.add(WallMaterial {
        base: StandardMaterial {
            base_color_texture: Some(assets.load("textures/needles.png")),
            alpha_mode: AlphaMode::Mask(0.4),
            perceptual_roughness: 0.9,
            reflectance: 0.2,
            double_sided: true,
            cull_mode: None,
            ..default()
        },
        extension: Weathered { wear: Vec4::ZERO, roof: Vec4::ZERO },
    });
    let mut wall = |texture: Option<&str>, roughness, metallic, glass, base_color: Color| {
        let texture = texture.filter(|_| !bare);
        walls.add(WallMaterial {
            base: StandardMaterial {
                base_color,
                base_color_texture: texture.map(|t| tiled(&assets, t, true)),
                normal_map_texture: texture.map(|t| tiled(&assets, &format!("{t}_normal"), false)),
                perceptual_roughness: roughness,
                metallic,
                ..default()
            },
            extension: Weathered { wear: Vec4::new(glass, 0., 1., 0.), roof: Vec4::ZERO },
        })
    };
    // Floors shine where they are worn smooth, so they have a third picture for that.
    let floors = ["floor", "worn"].map(|n| {
        let name = wall(Some(n), 1., 0., 0., Color::WHITE);
        (n, name)
    });
    let (plaster, ruin) = (wall(Some("plaster"), 0.75, 0., 0., Color::WHITE), wall(Some("ruin"), 0.92, 0., 0., Color::WHITE));
    let shiny = floors.clone();
    let [floor, worn] = floors;
    commands.insert_resource(Finishes {
        walls: vec![
            floor,
            worn,
            ("plaster", plaster),
            ("ruin", ruin),
            ("metal", wall(Some("rusty_metal_02"), 0.7, 0.25, 0., Color::WHITE)),
            ("concrete", wall(Some("concrete_wall_004"), 0.88, 0., 0., Color::WHITE)),
            ("wood", wall(Some("weathered_brown_planks"), 0.88, 0., 0., Color::WHITE)),
            ("paint", wall(None, 0.6, 0.1, 0., Color::WHITE)),
            ("canvas", wall(None, 0.95, 0., 0., Color::WHITE)),
            ("rock", wall(Some("sandy_gravel_02"), 0.96, 0., 0., Color::srgb(1.12, 1.12, 1.1))),
            ("crag", wall(Some("sandy_gravel_02"), 0.95, 0., 0., Color::WHITE)),
            ("plant", plant),
            ("bough", bough),
            ("glass", wall(None, 0.12, 0.9, 1., Color::srgb_u8(0x22, 0x38, 0x47))),
        ],
        plain: vec![
            ("lamp", plain.add(StandardMaterial { emissive: LinearRgba::rgb(5200., 4300., 2900.), ..default() })),
            ("cable", plain.add(StandardMaterial { base_color: Color::srgb_u8(0x19, 0x21, 0x2b), perceptual_roughness: 0.8, ..default() })),
            (
                "ridge",
                plain.add(StandardMaterial {
                    base_color: Color::srgb_u8(0xa8, 0x8c, 0x78),
                    base_color_texture: Some(tiled(&assets, "sandy_gravel_02", true)),
                    normal_map_texture: Some(tiled(&assets, "sandy_gravel_02_normal", false)),
                    perceptual_roughness: 0.95,
                    double_sided: true,
                    cull_mode: None,
                    ..default()
                }),
            ),
            (
                "grass",
                plain.add(StandardMaterial {
                    perceptual_roughness: 0.85,
                    reflectance: 0.2,
                    diffuse_transmission: 0.35,
                    double_sided: true,
                    cull_mode: None,
                    ..default()
                }),
            ),
        ],
    });
    commands.spawn((
        DirectionalLight { shadow_maps_enabled: true, color: Color::srgb_u8(0xff, 0xdf, 0xb6), illuminance: 14000., ..default() },
        CascadeShadowConfigBuilder { num_cascades: 3, maximum_distance: 75., first_cascade_far_bound: 9., ..default() }.build(),
        Transform::from_translation(SUN).looking_at(Vec3::ZERO, Vec3::Y),
    ));
    if bare {
        let floor = plain.add(StandardMaterial { base_color: Color::srgb(0.2, 0.21, 0.22), perceptual_roughness: 0.9, ..default() });
        commands.spawn((Mesh3d(meshes.add(Plane3d::default().mesh().size(400., 400.))), MeshMaterial3d(floor), Transform::from_xyz(0., 0.005, 0.)));
        return;
    }
    for (n, handle) in &shiny {
        walls.get_mut(handle).unwrap().base.metallic_roughness_texture = Some(tiled(&assets, &format!("{n}_rough"), false));
    }
    let mut root = |only: u16, name: &str| {
        let scene = assets.load(GltfAssetLabel::Scene(0).from_asset(format!("level/{name}.glb")));
        commands.spawn((Only(only), Visibility::Hidden, WorldAssetRoot(scene), Transform::default())).id()
    };
    let roots = [root(1 << OUTPOST | 1 << DESERT, "outpost"), root(1 << DESERT, "camp"), root(1 << SALT, "salt"), root(1 << QUARRY, "quarry"), root(1 << COAST, "pump"), root(1 << SNOW, "north"), root(1 << ICE, "ice"), root(1 << VALE, "vale"), root(1 << CITY, "city"), root(1 << JAIL, "jail"), root(1 << PORT, "port"), root(1 << HQ, "hq"), root(1 << PEAK, "peak")];
    let model = |name: &str| WorldAssetRoot(assets.load(GltfAssetLabel::Scene(0).from_asset(format!("models/{name}.glb"))));
    for (line, place) in TEXTS.iter().enumerate().flat_map(|(i, t)| t.lines().map(move |l| (l, i))) {
        let far = place > OUTPOST;
        let w: Vec<&str> = line.split(' ').collect();
        let n = |i: usize| w[i].parse::<f32>().unwrap();
        match w[0] {
            "prop" => {
                let floor = if place > DESERT { height(place, n(2), n(4)) } else { 0. };
                let (at, size, turn) = (Vec3::new(n(2), n(3) + floor, n(4)), n(5), Quat::from_rotation_y(n(6)));
                let stand = Transform::from_translation(at).with_rotation(turn).with_scale(Vec3::splat(size));
                if w[1] == "grass_bermuda_01" {
                    // Each patch of the old flat grass becomes a small clump of modelled tufts.
                    for i in 0..if far { 1 } else { 4 } {
                        let a = n(6) + i as f32 * 2.4;
                        let (x, z) = (at.x + a.cos() * 0.3 * i as f32, at.z + a.sin() * 0.3 * i as f32);
                        let size = 0.75 + 0.3 * (a * 7.).sin().abs() + size * 0.15 + 0.35 * far as i8 as f32;
                        commands.spawn((
                            ChildOf(roots[place]),
                            model("grass"),
                            Detail([7., 17., 40.]),
                            Transform::from_xyz(x, height(DESERT, x, z), z).with_rotation(Quat::from_rotation_y(a)).with_scale(Vec3::splat(size)),
                        ));
                    }
                    continue;
                }
                let steps = match w[1] {
                    "rock_09" => [5., 12., if far { 75. } else { 45. }],
                    "shrub_04" => [8., 20., if far { 110. } else { 60. }],
                    "Barrel_02" | "old_military_crate" | "security_light" | "utility_box_01" | "exterior_aircon_unit" => [9., 22., 400.],
                    _ => [16., 34., 400.],
                };
                let mut prop = commands.spawn((ChildOf(roots[place]), model(w[1]), Detail(steps), stand));
                if w[1] == "uh60" {
                    prop.insert(OnPad);
                }
            }
            "sign" => {
                commands.spawn((
                    Mesh3d(meshes.add(Rectangle::new(n(5), n(6)))),
                    MeshMaterial3d(plain.add(StandardMaterial {
                        base_color_texture: Some(assets.load(format!("textures/sign{}.png", w[1]))),
                        alpha_mode: AlphaMode::Mask(0.45),
                        perceptual_roughness: 0.9,
                        ..default()
                    })),
                    NotShadowCaster,
                    ChildOf(roots[place]),
                    Transform::from_xyz(n(2), n(3), n(4)),
                ));
            }
            // Lamp posts throw light where it is dark enough to matter.
            "lamp" if place >= COAST => {
                let light = SpotLight { color: Color::srgb_u8(0xff, 0xb8, 0x6a), intensity: if place == COAST || (CITY..=PORT).contains(&place) { 4_200_000. } else { 2_000_000. }, range: 26., outer_angle: 1.25, inner_angle: 0.5, shadow_maps_enabled: false, ..default() };
                commands.spawn((Lamp, ChildOf(roots[place]), light, Transform::from_xyz(n(1), n(2), n(3)).looking_to(Vec3::NEG_Y, Vec3::X)));
            }
            // The ceiling lights of rooms.
            "glow" => {
                let light = SpotLight { color: Color::srgb_u8(0xd9, 0xe8, 0xff), intensity: if place == ICE { 550_000. } else if place < CITY { 900_000. } else if place < HQ { 2_600_000. } else { 3_600_000. }, range: 18., outer_angle: 1.45, inner_angle: 0.7, shadow_maps_enabled: false, ..default() };
                commands.spawn((Lamp, ChildOf(roots[place]), light, Transform::from_xyz(n(1), n(2), n(3)).looking_to(Vec3::NEG_Y, Vec3::X)));
                if place == ICE {
                    // What the floor throws back: without it a face under the lamp is black from the cheekbones down.
                    commands.spawn((ChildOf(roots[place]), PointLight { color: Color::srgb_u8(0xd9, 0xe8, 0xff), intensity: 45_000., range: 7., shadow_maps_enabled: false, ..default() }, Transform::from_xyz(n(1), height(place, n(1), n(3)) + 0.5, n(3))));
                }
            }
            _ => {}
        }
    }
}

/// A street lamp. Only the two nearest cast shadows, which is where they can be seen.
#[derive(Component)]
struct Lamp;
/// How much light falls on the player: from the sky, from lamps with a clear way to them, and from their own shots.
fn light_player(time: Res<Time>, stage: Res<Stage>, nav: Res<crate::nav::Nav>, mut p: ResMut<crate::game::Player>, lamps: Query<(&GlobalTransform, &InheritedVisibility), With<Lamp>>) {
    let here = place_of(stage.0);
    let sky = smoothstep(mood(&stage).lux, 1500., 5000.);
    let chest = p.at + Vec3::Y * 1.1;
    let inside = indoors(here, p.at.xz());
    let mut light = sky * if inside { 0.3 } else { 1. };
    for (lamp, _) in lamps.iter().filter(|l| l.1.get()) {
        let to = lamp.translation() - chest;
        let far = to.length();
        if far < 14. && to.y > 0. && nav.ray(chest, to / far, far - 0.7, false) >= far - 0.7 {
            light += smoothstep(to.y / far, 0.3, 0.6) * (1. - smoothstep(far, 5., 14.));
        }
    }
    let light = if p.recoil > 0.3 || p.torch() { 1. } else { light.min(1.) };
    p.night = stage.0.is_some() && (sky < 0.5 || inside);
    p.lit += (light - p.lit) * ease(5., time.delta_secs());
}
/// The sky lights a room only through its door.
fn dim_indoors(time: Res<Time>, stage: Res<Stage>, eye: Single<(&GlobalTransform, &mut DistanceFog, Option<&mut EnvironmentMapLight>), With<Camera3d>>, mut shade: Local<f32>) {
    let here = place_of(stage.0);
    if here < ICE {
        return;
    }
    let (at, mut fog, light) = eye.into_inner();
    let to = if indoors(here, at.translation().xz()) { 1. } else { 0. };
    *shade = shade.move_towards(to, time.delta_secs() * 0.9);
    let m = mood(&stage);
    if let Some(mut light) = light {
        // More of the light their lamps throw about stays in rooms: without it a lamp overhead leaves black holes for eyes.
        light.intensity = m.fill * (1. + 0.5 * *shade);
    }
    fog.falloff = FogFalloff::Exponential { density: m.haze * (1. - 0.8 * *shade) };
}
fn cast_lamps(time: Res<Time>, eye: Single<&GlobalTransform, With<Camera3d>>, mut lamps: Query<(Entity, &GlobalTransform, &InheritedVisibility, &mut SpotLight), With<Lamp>>, mut wait: Local<f32>) {
    *wait -= time.delta_secs();
    if *wait > 0. {
        return;
    }
    *wait = 0.4;
    let mut near: Vec<(f32, Entity)> = lamps.iter().filter(|l| l.2.get()).map(|(e, at, ..)| (at.translation().distance(eye.translation()), e)).filter(|l| l.0 < 34.).collect();
    near.sort_by(|a, b| a.0.total_cmp(&b.0));
    near.truncate(2);
    for (e, _, _, mut light) in &mut lamps {
        let cast = near.iter().any(|n| n.1 == e);
        if light.shadow_maps_enabled != cast {
            light.shadow_maps_enabled = cast;
        }
    }
}

/// How far the land goes on around the player.
const FAR: f32 = 720.;
/// A square of ground from its low corner, `n` cells a side. The colour carries the distance to the nearest road.
fn ground_mesh(place: usize, low: Vec2, n: usize, cell: f32) -> Mesh {
    let (mut positions, mut normals, mut uvs, mut colors, mut indices) = (vec![], vec![], vec![], vec![], vec![]);
    let ways = land(place);
    let step = cell / 2.;
    for j in 0..=n {
        for i in 0..=n {
            let (x, z) = (low.x + i as f32 * cell, low.y + j as f32 * cell);
            let edge = x.abs().max(z.abs());
            // The broad strokes start under the last of the fine tiles, a little lower, so no gap shows.
            let sink = if cell > 1. { 2.5 * (1. - smoothstep(edge, 158., 185.)) } else { 0. };
            positions.push([x, height(place, x, z) - sink, z]);
            let slope = |dx: f32, dz: f32| height(place, x - dx, z - dz) - height(place, x + dx, z + dz);
            let mut up = Vec3::new(slope(step, 0.), cell, slope(0., step)).normalize();
            if place == SALT && cell == 1. {
                // The sheer walls are steeper than the grid is fine: a corner on a ledge would smear its light down the face in spikes.
                let wide = Vec3::new(slope(2.6, 0.), 5.2, slope(0., 2.6)).normalize();
                up = if wide.y < up.y { wide } else { up };
            }
            normals.push(up.to_array());
            uvs.push([x / 6., z / 6.]);
            let near = if cell == 1. { road_near(ways, Vec2::new(x, z)) } else { 99. };
            colors.push([near.min(20.), 0., 0., 1.]);
            // The outpost has its own, finer ground.
            let inner = x.max(-x - cell).max(z).max(-z - cell);
            let taken = (place == DESERT && cell == 1. && inner < 54.) || (cell > 1. && inner < 144.);
            if i < n && j < n && !taken {
                let k = (j * (n + 1) + i) as u32;
                let row = n as u32 + 1;
                indices.extend([k, k + row, k + 1, k + 1, k + row, k + row + 1]);
            }
        }
    }
    Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default())
        .with_inserted_attribute(Mesh::ATTRIBUTE_POSITION, positions)
        .with_inserted_attribute(Mesh::ATTRIBUTE_NORMAL, normals)
        .with_inserted_attribute(Mesh::ATTRIBUTE_UV_0, uvs)
        .with_inserted_attribute(Mesh::ATTRIBUTE_COLOR, colors)
        .with_inserted_indices(Indices::U32(indices))
}

/// The mountainside over the rooms dug into it.
fn lid_mesh(place: usize) -> Mesh {
    let (mut positions, mut normals, mut uvs, mut colors) = (vec![], vec![], vec![], vec![]);
    let r = places::roof(place).as_ivec4();
    for z in r.y - 3..r.w + 3 {
        for x in r.x - 3..r.z + 3 {
            let corners = [(x, z), (x, z + 1), (x + 1, z), (x + 1, z + 1)].map(|(x, z)| (x as f32, z as f32));
            // Every corner over a room has to be above its ceiling, and at least one is over a room.
            let over = |(x, z): (f32, f32)| places::carve(place, x, z).is_some();
            if !corners.iter().any(|c| over(*c)) || corners.iter().any(|c| over(*c) && !covered(place, c.0, c.1)) {
                continue;
            }
            for i in [0, 1, 2, 2, 1, 3] {
                let (x, z) = corners[i];
                let slope = |dx: f32, dz: f32| surface(place, x - dx, z - dz) - surface(place, x + dx, z + dz);
                positions.push([x, surface(place, x, z), z]);
                normals.push(Vec3::new(slope(0.5, 0.), 1., slope(0., 0.5)).normalize().to_array());
                uvs.push([x / 6., z / 6.]);
                colors.push([20., 0., 0., 1.]);
            }
        }
    }
    let indices = (0..positions.len() as u32).collect();
    Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default())
        .with_inserted_attribute(Mesh::ATTRIBUTE_POSITION, positions)
        .with_inserted_attribute(Mesh::ATTRIBUTE_NORMAL, normals)
        .with_inserted_attribute(Mesh::ATTRIBUTE_UV_0, uvs)
        .with_inserted_attribute(Mesh::ATTRIBUTE_COLOR, colors)
        .with_inserted_indices(Indices::U32(indices))
}

/// The surface of the sea or the brine pools, wherever there is water, with its depth in the colour.
fn water_mesh(place: usize) -> Option<Mesh> {
    let (top, _) = places::water(place)?;
    // Close cells where the player gets near, wide ones out to sea.
    let mut marks: Vec<f32> = (-100..=100).map(|i| i as f32 * 1.6).collect();
    if place == COAST || place == PORT {
        let wide: Vec<f32> = (1..=14).map(|i| 160. + i as f32 * 40.).collect();
        marks = wide.iter().rev().map(|v| -v).chain(marks).chain(wide.iter().copied()).collect();
    }
    let n = marks.len();
    let (mut positions, mut colors, mut indices) = (vec![], vec![], vec![]);
    let mut depths = vec![];
    for z in &marks {
        for x in &marks {
            let depth = top - height(place, *x, *z);
            positions.push([*x, top, *z]);
            colors.push([depth, 0., 0., 1.]);
            depths.push(depth);
        }
    }
    for j in 0..n - 1 {
        for i in 0..n - 1 {
            let k = j * n + i;
            if [k, k + 1, k + n, k + n + 1].iter().any(|c| depths[*c] > 0.) {
                let (k, n) = (k as u32, n as u32);
                indices.extend([k, k + n, k + 1, k + 1, k + n, k + n + 1]);
            }
        }
    }
    let count = positions.len();
    Some(
        Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default())
            .with_inserted_attribute(Mesh::ATTRIBUTE_POSITION, positions)
            .with_inserted_attribute(Mesh::ATTRIBUTE_NORMAL, vec![[0., 1., 0.]; count])
            .with_inserted_attribute(Mesh::ATTRIBUTE_UV_0, vec![[0., 0.]; count])
            .with_inserted_attribute(Mesh::ATTRIBUTE_COLOR, colors)
            .with_inserted_indices(Indices::U32(indices)),
    )
}

/// What grows in the place being played.
#[derive(Component)]
struct Growth;
fn grow(mut commands: Commands, stage: Res<Stage>, assets: Res<AssetServer>, finishes: Res<Finishes>, old: Query<Entity, With<Growth>>) {
    for e in &old {
        commands.entity(e).despawn();
    }
    let place = place_of(stage.0);
    let look = |n: &str| finishes.walls.iter().find(|w| w.0 == n).unwrap().1.clone();
    let (green, bough, stone) = (look("plant"), look("bough"), look("crag"));
    for g in &land(place).grown {
        let stand = Transform::from_xyz(g.at.x, height(place, g.at.x, g.at.y) - 0.04, g.at.y).with_rotation(Quat::from_rotation_y(g.turn)).with_scale(Vec3::splat(g.size));
        let scene = |name: &str| WorldAssetRoot(assets.load(GltfAssetLabel::Scene(0).from_asset(format!("models/{name}.glb"))));
        let (name, far, coat) = match g.plant {
            Plant::Grass => {
                commands.spawn((Growth, scene("grass"), Detail([7., 17., 42.]), stand));
                continue;
            }
            Plant::Bush => {
                commands.spawn((Growth, scene("shrub_04"), Detail([8., 20., 110.]), stand));
                continue;
            }
            Plant::Pine => ("pine", [14., 48., 420.], &green),
            Plant::Crag => ("crag", [10., 40., 420.], &stone),
            Plant::Stone => ("stone", [4., 14., 110.], &stone),
        };
        // Small stones are the same model at a fraction of the size.
        let stand = if g.plant == Plant::Stone { stand.with_scale(Vec3::splat(g.size * 0.28)) } else { stand };
        for i in 0..3 {
            let start = if i == 0 { 0. } else { far[i - 1] };
            let mut part = commands.spawn((
                Growth,
                Mesh3d(assets.load(GltfAssetLabel::Primitive { mesh: i, primitive: 0 }.from_asset(format!("models/{name}.glb")))),
                // Only the nearest pines have see-through boughs: at a distance solid needles look the same and cost far less.
                MeshMaterial3d(if i == 0 && g.plant == Plant::Pine { bough.clone() } else { coat.clone() }),
                VisibilityRange { start_margin: start..start * 1.08, end_margin: far[i]..far[i] * 1.08, use_aabb: false },
                stand,
            ));
            if i == 2 && g.plant != Plant::Pine {
                part.insert(NotShadowCaster);
            }
        }
    }
}

/// Gives freshly loaded model parts the level's own materials and their detail distances.
fn finish_meshes(
    mut commands: Commands,
    finishes: Res<Finishes>,
    stage: Res<Stage>,
    fresh: Query<(Entity, Option<&GltfMaterialName>, &ChildOf), Added<Mesh3d>>,
    names: Query<(Option<&Name>, Option<&ChildOf>, Option<&Detail>)>,
) {
    // `try_`, because plants of the last place can be cleared away in the very moment they arrive.
    for (part, material, parent) in &fresh {
        if let Some(GltfMaterialName(name)) = material {
            if let Some((_, m)) = finishes.walls.iter().find(|(n, _)| n == name) {
                commands.entity(part).try_remove::<MeshMaterial3d<StandardMaterial>>().try_insert(MeshMaterial3d(m.clone()));
            } else if let Some((id, m)) = finishes.plain.iter().find(|(n, _)| n == name) {
                commands.entity(part).try_insert(MeshMaterial3d(m.clone()));
                if matches!(*id, "grass" | "ridge" | "lamp") {
                    commands.entity(part).try_insert(NotShadowCaster);
                }
                if *id == "ridge" {
                    // The painted hills stand where the valley opens up in the missions.
                    commands.entity(part).try_insert((Only(1 << OUTPOST), if stage.0.is_some() { Visibility::Hidden } else { Visibility::Inherited }));
                }
            }
        }
        let (mut at, mut level) = (Some(parent.parent()), None);
        while let Some(e) = at {
            let Ok((name, up, detail)) = names.get(e) else { break };
            if let Some(n) = name {
                level = level.or((0..3).find(|i| n.ends_with(&format!("_lod{i}"))));
            }
            if let (Some(Detail(far)), Some(i)) = (detail, level) {
                let start = if i == 0 { 0. } else { far[i - 1] };
                commands.entity(part).try_insert(VisibilityRange {
                    start_margin: start..start * 1.08,
                    end_margin: far[i]..far[i] * 1.08,
                    use_aabb: false,
                });
                break;
            }
            at = up.map(|c| c.parent());
        }
    }
}

/// Picture files carry no smaller copies of themselves, and without them distant surfaces shimmer.
/// Nearly all of them arrive at once while the splash is on the screen, so every core takes a share.
fn add_mipmaps(mut events: MessageReader<AssetEvent<Image>>, assets: Res<AssetServer>, card: Option<Res<bevy::render::renderer::RenderDevice>>, mut images: ResMut<Assets<Image>>) {
    let packs = card.is_some_and(|c| c.features().contains(bevy::render::settings::WgpuFeatures::TEXTURE_COMPRESSION_BC));
    let mut new = vec![];
    for event in events.read() {
        let AssetEvent::Added { id } = event else { continue };
        // Pictures the game draws itself, like the radar, change all the time and keep one size.
        let Some(path) = assets.get_path(*id) else { continue };
        // The player's own guns and hands fill the screen: they keep every colour.
        let (near, model) = (path.path().to_string_lossy().contains("fp_"), path.label().is_some());
        let Some(image) = images.get(*id) else { continue };
        let size = image.size();
        let rgba = matches!(image.texture_descriptor.format, TextureFormat::Rgba8Unorm | TextureFormat::Rgba8UnormSrgb);
        // The stacked sky faces are six times taller than wide.
        if !rgba || size.x < 64 || size.y > size.x * 4 || image.texture_descriptor.size.depth_or_array_layers > 1 || image.texture_descriptor.mip_level_count > 1 {
            continue;
        }
        let srgb = image.texture_descriptor.format == TextureFormat::Rgba8UnormSrgb;
        if let Some(data) = images.get_mut_untracked(*id).unwrap().data.take() {
            // Keep FP weapon/hand sRGB base colour uncompressed; pack FP normal (BC5) and ORM (BC1) to save ~300 MB VRAM.
            new.push((*id, size, data, srgb, packs && (!near || !srgb), model));
        }
    }
    let todo = std::sync::Mutex::new(new);
    let done = std::sync::Mutex::new(vec![]);
    let workers = std::thread::available_parallelism().map_or(4, |n| n.get()).min(todo.lock().unwrap().len());
    std::thread::scope(|scope| {
        for _ in 0..workers {
            scope.spawn(|| {
                loop {
                    let Some((id, size, data, srgb, pack, model)) = todo.lock().unwrap().pop() else { break };
                    let size = (size.x as usize, size.y as usize);
                    let format = pack.then(|| squeeze::format(&data, size, srgb, model)).flatten();
                    let (all, count) = shrink(data, size.0, size.1);
                    let ready = (match format { Some(f) => squeeze::pack(&all, size, f), None => all }, count, format);
                    done.lock().unwrap().push((id, ready));
                }
            });
        }
    });
    for (id, (data, count, format)) in done.into_inner().unwrap() {
        let image = images.get_mut_untracked(id).unwrap();
        image.data = Some(data);
        image.texture_descriptor.mip_level_count = count;
        if let Some(format) = format {
            image.texture_descriptor.format = format;
        }
        image.sampler = tiling();
    }
}
/// A picture followed by all its halves, down to one pixel, and how many that makes.
fn shrink(mut all: Vec<u8>, mut w: usize, mut h: usize) -> (Vec<u8>, u32) {
    let mut level = all.clone();
    let mut count = 1;
    while w > 1 || h > 1 {
        let (nw, nh) = ((w / 2).max(1), (h / 2).max(1));
        let mut next = Vec::with_capacity(nw * nh * 4);
        for y in 0..nh {
            let (y0, y1) = (y * 2 * w * 4, (y * 2 + 1).min(h - 1) * w * 4);
            for x in 0..nw {
                let (x0, x1) = (x * 8, (x * 2 + 1).min(w - 1) * 4);
                for c in 0..4 {
                    let sum: u32 = [y0 + x0, y0 + x1, y1 + x0, y1 + x1].iter().map(|i| level[i + c] as u32).sum();
                    next.push((sum / 4) as u8);
                }
            }
        }
        all.extend_from_slice(&next);
        (level, w, h) = (next, nw, nh);
        count += 1;
    }
    (all, count)
}

/// The skies: one picture to look at and one small copy that lights the scene, for day, night and dusk.
#[derive(Resource)]
struct Skies {
    pictures: [[Handle<Image>; 2]; 3],
    /// Frames since the camera got the sky it should have; none while that is still to do.
    worn: Option<u32>,
}
fn load_skies(mut commands: Commands, assets: Res<AssetServer>) {
    let pictures = ["sky", "night", "dusk"].map(|n| [n.to_string(), format!("{n}_light")].map(|n| assets.load(format!("textures/{n}.jpg"))));
    commands.insert_resource(Skies { pictures, worn: None });
}
/// Whether it is night here.
pub fn dark() -> bool {
    MOODS[places::here()].sky == 1
}
fn mood(stage: &Stage) -> &'static Mood {
    &MOODS[place_of(stage.0)]
}
fn set_mood(
    stage: Res<Stage>,
    finishes: Res<Finishes>,
    mut walls: ResMut<Assets<WallMaterial>>,
    mut skies: ResMut<Skies>,
    mut scenery: Query<(&Only, &mut Visibility)>,
    mut parked: Query<&mut Visibility, (With<OnPad>, Without<Only>)>,
    sun: Single<(&mut DirectionalLight, &mut Transform)>,
    camera: Single<(&mut ColorGrading, &mut DistanceFog), With<Camera3d>>,
) {
    let (m, here) = (mood(&stage), place_of(stage.0));
    for (only, mut shown) in &mut scenery {
        *shown = if only.0 >> here & 1 == 1 { Visibility::Inherited } else { Visibility::Hidden };
    }
    for mut shown in &mut parked {
        *shown = if stage.0 == Some(0) { Visibility::Hidden } else { Visibility::Inherited };
    }
    let color = |c: u32| Color::srgb_u8((c >> 16) as u8, (c >> 8) as u8, c as u8);
    let (mut light, mut place) = sun.into_inner();
    (light.color, light.illuminance) = (color(m.sun), m.lux);
    *place = Transform::from_translation(m.from).looking_at(Vec3::ZERO, Vec3::Y);
    let (mut look, mut fog) = camera.into_inner();
    (look.global.exposure, look.global.post_saturation, look.global.temperature, look.midtones.contrast) = (m.exposure, m.saturation, m.warmth, m.contrast);
    // In daylight the picture is crisper and the air clearer; the night and the dusk are dark enough as they are.
    let day = if here >= COAST { 0. } else { 1. };
    // Leave the highlights' contrast as the shadows' is: the engine blends shadows into midtones by way of the highlights, and a difference draws hard edges across the sand.
    look.midtones.contrast *= 1. + 0.1 * day;
    look.global.post_saturation *= 1. + 0.07 * day;
    (fog.color, fog.directional_light_color) = (color(m.fog), color(m.sun).with_alpha(m.glow));
    fog.falloff = FogFalloff::Exponential { density: m.haze * (1. - 0.35 * day) };
    skies.worn = None;
    // Snow lies on every roof in the pass, and sand on every sill in the desert.
    for (name, wall) in &finishes.walls {
        if let Some(mut wall) = walls.get_mut(wall) {
            wall.extension.wear.y = if snowy(here) { 1. } else { 0. };
            wall.extension.roof = places::roof(here);
            wall.extension.wear.z = if here == COAST || built(here) || matches!(*name, "plant" | "bough") { 0. } else { 1. };
            wall.extension.wear.w = if matches!(here, COAST | CITY | PORT) && !matches!(*name, "plant" | "bough") { 2. } else { 0. };
            if *name == "crag" {
                wall.base.base_color = [Color::WHITE, Color::WHITE, Color::srgb(1., 0.92, 0.82), Color::srgb(0.92, 0.79, 0.69), Color::srgb(0.72, 0.76, 0.76), Color::srgb(0.66, 0.72, 0.82)][if snowy(here) { SNOW } else { here.min(COAST) }];
            }
        }
    }
}
fn dress_sky(mut commands: Commands, mut skies: ResMut<Skies>, stage: Res<Stage>, mut images: ResMut<Assets<Image>>, camera: Single<Entity, With<Camera3d>>) {
    if skies.worn.is_some() {
        return;
    }
    let m = mood(&stage);
    let [seen, light] = skies.pictures[m.sky].clone();
    if images.get(&seen).is_none() || images.get(&light).is_none() {
        return;
    }
    for handle in [&seen, &light] {
        let mut image = images.get_mut(handle).unwrap();
        let size = image.size();
        if size.y > size.x {
            image.reinterpret_size(Extent3d { width: size.x, height: size.x, depth_or_array_layers: 6 }).unwrap();
            image.texture_view_descriptor = Some(TextureViewDescriptor { dimension: Some(TextureViewDimension::Cube), ..default() });
        }
    }
    // Turn the daylight picture so its bright side stands over the sun; the painted ones already do.
    let rotation = Quat::from_rotation_y(if m.sky == 0 { 1.63 } else { 0. });
    commands.entity(*camera).remove::<EnvironmentMapLight>().insert((
        Skybox { image: Some(seen), brightness: m.seen, rotation },
        GeneratedEnvironmentMapLight { environment_map: light, intensity: m.fill, rotation, ..default() },
    ));
    skies.worn = Some(0);
}

/// The engine recomputes the sky's light on every frame, a third of the frame's cost. A sky never changes, so once is enough.
fn settle_sky(mut commands: Commands, loading: Res<Loading>, mut skies: ResMut<Skies>, lit: Query<Entity, With<GeneratedEnvironmentMapLight>>) {
    let Some(frames) = &mut skies.worn else { return };
    *frames += loading.0 as u32;
    if *frames > 60 {
        for sky in &lit {
            commands.entity(sky).remove::<GeneratedEnvironmentMapLight>();
        }
    }
}
