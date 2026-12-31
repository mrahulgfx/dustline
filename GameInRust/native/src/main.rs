#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]
mod arms;
mod attach;
mod calibrate;
mod chart;
mod fx;
mod game;
mod grip;
mod hud;
mod live;
mod machines;
mod menus;
mod moves;
mod music;
mod nav;
mod places;
mod probe;
mod radio;
mod rig;
mod settings;
mod soldier;
mod squeeze;
mod story;
mod world;

use bevy::{
    camera::RenderTarget,
    render::{error_handler::{RenderErrorHandler, RenderErrorPolicy}, render_resource::TextureFormat},
    ui::IsDefaultUiCamera,
    anti_alias::{contrast_adaptive_sharpening::ContrastAdaptiveSharpening, taa::TemporalAntiAliasing},
    core_pipeline::tonemapping::Tonemapping,
    pbr::{DistanceFog, FogFalloff, ScreenSpaceAmbientOcclusion, ScreenSpaceAmbientOcclusionQualityLevel},
    post_process::bloom::Bloom,
    prelude::*,
    render::view::{ColorGrading, ColorGradingGlobal, ColorGradingSection},
    window::{MonitorSelection, PresentMode, WindowMode},
};

/// The finished game has no console, so why it stopped goes into a file beside the saves.
fn note_failure(what: &str) {
    if let Some(path) = story::save_path() {
        use std::io::Write;
        let when = std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map_or(0, |d| d.as_secs());
        let _ = path.parent().map(std::fs::create_dir_all);
        let _ = std::fs::OpenOptions::new().create(true).append(true).open(path.with_file_name("failures.txt")).and_then(|mut f| f.write_all(format!("{when} {what}\n\n").as_bytes()));
    }
}

fn main() -> AppExit {
    let usual = std::panic::take_hook();
    std::panic::set_hook(Box::new(move |info| {
        note_failure(&info.to_string());
        usual(info);
    }));
    let has = |flag: &str| std::env::args().any(|a| a == flag);
    let windowed = has("--windowed");
    App::new()
        .add_plugins(DefaultPlugins.set(WindowPlugin {
            primary_window: Some(Window {
                title: "Dustline".into(),
                // A check must not take the keyboard from whoever is using the computer.
                focused: !has("--play") && !has("--shots"),
                mode: if windowed { WindowMode::Windowed } else { WindowMode::BorderlessFullscreen(MonitorSelection::Primary) },
                resolution: (1600, 900).into(),
                // Developer checks run free of the screen's refresh rate, so they show the true cost of a frame.
                present_mode: if has("--play") { PresentMode::AutoNoVsync } else { PresentMode::AutoVsync },
                ..default()
            }),
            ..default()
        }).set(AssetPlugin {
            // Finished builds carry their assets beside the program; development builds read them from the project.
            file_path: if cfg!(debug_assertions) || calibrate::wanted() && std::path::Path::new(concat!(env!("CARGO_MANIFEST_DIR"), "/assets")).is_dir() { concat!(env!("CARGO_MANIFEST_DIR"), "/assets") } else { "assets" }.into(),
            ..default()
        }))
        .insert_resource(RenderErrorHandler(|error, world, _| {
            note_failure(&format!("{error:?}\n{:?} mission {:?}", world.resource::<settings::Settings>(), world.resource::<story::Stage>().0));
            world.write_message(AppExit::error());
            RenderErrorPolicy::StopRendering
        }))
        .add_plugins((settings::SettingsPlugin, world::WorldPlugin, game::GamePlugin, attach::AttachPlugin, soldier::SoldierPlugin, story::StoryPlugin, machines::MachinePlugin, fx::FxPlugin, music::MusicPlugin, hud::HudPlugin, radio::RadioPlugin, menus::MenuPlugin, probe::ProbePlugin, (calibrate::CalibratePlugin, live::LivePlugin)))
        .add_systems(Startup, (camera, window_icon))
        .add_systems(PreUpdate, fit_picture)
        .run()
}

/// The falcon from the program's own file, for the window and the taskbar.
#[cfg(windows)]
fn window_icon(_main_thread: bevy::ecs::system::NonSendMarker) {
    #[link(name = "user32")]
    unsafe extern "system" {
        fn EnumThreadWindows(thread: u32, each: unsafe extern "system" fn(isize, isize) -> i32, with: isize) -> i32;
        fn LoadImageW(module: isize, name: usize, kind: u32, wide: i32, high: i32, flags: u32) -> isize;
        fn SendMessageW(window: isize, message: u32, which: usize, icon: isize) -> isize;
    }
    #[link(name = "kernel32")]
    unsafe extern "system" {
        fn GetModuleHandleW(name: *const u16) -> isize;
        fn GetCurrentThreadId() -> u32;
    }
    unsafe extern "system" fn dress(window: isize, module: isize) -> i32 {
        // WM_SETICON, small and big; the icon is resource 1 (IMAGE_ICON).
        for (which, size) in [(0, 16), (1, 48)] {
            unsafe { SendMessageW(window, 0x80, which, LoadImageW(module, 1, 1, size, size, 0)) };
        }
        1
    }
    unsafe { EnumThreadWindows(GetCurrentThreadId(), dress, GetModuleHandleW(std::ptr::null())) };
}
#[cfg(not(windows))]
fn window_icon() {}

/// The whole-window image that shows what the 3D camera saw.
#[derive(Component)]
pub struct Picture;

/// The world is drawn at part of the window's height, three quarters unless the graphics setting says otherwise, and stretched to fit; the HUD stays at full size.
/// At full size the full screen would cost this game's target card more than a 60th of a second.
fn fit_picture(window: Single<&Window>, settings: Res<settings::Settings>, mut images: ResMut<Assets<Image>>, mut target: Single<&mut RenderTarget, With<game::View>>, mut picture: Single<&mut ImageNode, With<Picture>>) {
    let full = window.physical_size();
    if full.y == 0 {
        return;
    }
    let (share, fewest) = settings.picture();
    let lines = ((full.y as f32 * share) as u32).max(fewest).min(full.y);
    let size = UVec2::new((full.x * lines / full.y).max(1), lines);
    if images.get(&picture.image).is_none_or(|i| i.size() != size) {
        picture.image = images.add(Image::new_target_texture(size.x, size.y, TextureFormat::Rgba8UnormSrgb, None));
        **target = RenderTarget::Image(picture.image.clone().into());
    }
}

fn camera(mut commands: Commands) {
    commands.spawn((Camera2d, IsDefaultUiCamera, Msaa::Off));
    commands.spawn((Picture, ImageNode::default(), Pickable::IGNORE, GlobalZIndex(-1), Node { position_type: PositionType::Absolute, width: percent(100), height: percent(100), ..default() }));
    commands.spawn((
        // Switched on once the splash has made its entrance.
        Camera { order: -1, is_active: false, ..default() },
        RenderTarget::default(),
        game::View,
        SpatialListener::new(0.25),
        Camera3d::default(),
        Projection::from(PerspectiveProjection { fov: 67f32.to_radians(), near: 0.025, far: 1600., ..default() }),
        Transform::from_xyz(0., 1.68, 25.),
        Tonemapping::AgX,
        ColorGrading {
            global: ColorGradingGlobal { exposure: 0.3, post_saturation: 1.12, ..default() },
            midtones: ColorGradingSection { contrast: 1.1, ..default() },
            ..default()
        },
        Bloom { intensity: 0.12, ..Bloom::NATURAL },
        DistanceFog {
            color: Color::srgb_u8(0xd6, 0xc6, 0xae),
            directional_light_color: Color::srgba(1., 0.85, 0.6, 0.45),
            directional_light_exponent: 18.,
            falloff: FogFalloff::Exponential { density: 0.0045 },
        },
        Msaa::Off,
        TemporalAntiAliasing::default(),
        ContrastAdaptiveSharpening { enabled: true, sharpening_strength: 0.35, ..default() },
        ScreenSpaceAmbientOcclusion { quality_level: ScreenSpaceAmbientOcclusionQualityLevel::Medium, ..default() },
    ));
}
