//! The player's choices: difficulty, mouse, volume, field of view and graphics, kept in a small text file.
use crate::game::View;
use bevy::{
    audio::Volume,
    light::DirectionalLightShadowMap,
    pbr::{ScreenSpaceAmbientOcclusion, ScreenSpaceAmbientOcclusionQualityLevel},
    prelude::*,
};

#[derive(Resource, PartialEq, Debug, Clone)]
pub struct Settings {
    /// Mouse speed against the normal one.
    pub mouse: f32,
    /// Percent.
    pub volume: f32,
    /// Percent, on top of the volume.
    pub music: f32,
    /// Degrees.
    pub view: f32,
    /// Easy, normal or hard.
    pub level: usize,
    /// The player has chosen a difficulty, so the menu does not ask again.
    pub asked: bool,
    /// Low, medium or high.
    pub graphics: usize,
}
impl Default for Settings {
    fn default() -> Self {
        Self { mouse: 1., volume: 80., music: 70., view: 67., level: 1, asked: false, graphics: 1 }
    }
}
#[derive(Clone, Copy, PartialEq)]
pub enum Dial {
    Mouse,
    Volume,
    Music,
    View,
}
impl Dial {
    /// Lowest and highest value and the smallest step.
    fn range(self) -> (f32, f32, f32) {
        match self {
            Dial::Mouse => (0.3, 2.5, 0.05),
            Dial::Volume | Dial::Music => (0., 100., 1.),
            Dial::View => (60., 90., 1.),
        }
    }
}
impl Settings {
    fn value(&mut self, dial: Dial) -> &mut f32 {
        match dial {
            Dial::Mouse => &mut self.mouse,
            Dial::Volume => &mut self.volume,
            Dial::Music => &mut self.music,
            Dial::View => &mut self.view,
        }
    }
    /// Sets a dial by how far along its range it is, from 0 to 1.
    pub fn slide(&mut self, dial: Dial, share: f32) {
        let (lo, hi, step) = dial.range();
        *self.value(dial) = ((lo + (hi - lo) * share.clamp(0., 1.)) / step).round() * step;
    }
    /// One press of an arrow key.
    pub fn nudge(&mut self, dial: Dial, way: f32) {
        let (lo, hi, step) = dial.range();
        let v = self.value(dial);
        *v = (*v + way * step * if matches!(dial, Dial::Volume | Dial::Music) { 5. } else { 1. }).clamp(lo, hi);
    }
    pub fn share(&self, dial: Dial) -> f32 {
        let (lo, hi, _) = dial.range();
        (*self.clone().value(dial) - lo) / (hi - lo)
    }
    pub fn words(&self, dial: Dial) -> String {
        match dial {
            Dial::Mouse => format!("{:.2}×", self.mouse),
            Dial::Volume => format!("{:.0}%", self.volume),
            Dial::Music => format!("{:.0}%", self.music),
            Dial::View => format!("{:.0}°", self.view),
        }
    }
    /// 80 % is how loud the game was mixed.
    pub fn gain(&self) -> f32 {
        self.volume / 80.
    }
    pub fn waves(&self) -> u32 {
        [3, 5, 7][self.level]
    }
    /// How well enemies see and shoot.
    pub fn aim(&self) -> f32 {
        [1., 1.1, 1.25][self.level]
    }
    pub fn damage(&self) -> f32 {
        [1., 1.15, 1.35][self.level]
    }
    /// How much of the window's height the 3D view is drawn at, and the fewest lines.
    pub fn picture(&self) -> (f32, u32) {
        [(0.55, 540), (0.75, 720), (1., 720)][self.graphics]
    }
    fn parse(text: &str) -> Self {
        // The file can be edited by hand, so anything odd falls back to the usual value.
        let mut s = Self::default();
        for (name, v) in text.lines().filter_map(|l| l.split_once(' ')).filter_map(|(n, v)| Some((n, v.trim().parse::<f32>().ok().filter(|v| v.is_finite())?))) {
            match name {
                "mouse" => s.mouse = v.clamp(0.3, 2.5),
                "volume" => s.volume = v.clamp(0., 100.),
                "music" => s.music = v.clamp(0., 100.),
                "view" => s.view = v.clamp(60., 90.),
                "level" => s.level = (v.max(0.) as usize).min(2),
                "asked" => s.asked = v > 0.,
                "graphics" => s.graphics = (v.max(0.) as usize).min(2),
                _ => {}
            }
        }
        s
    }
    fn write(&self) -> String {
        format!("mouse {}\nvolume {}\nmusic {}\nview {}\nlevel {}\nasked {}\ngraphics {}\n", self.mouse, self.volume, self.music, self.view, self.level, self.asked as u8, self.graphics)
    }
}

fn path() -> Option<std::path::PathBuf> {
    Some(crate::story::save_path()?.with_file_name("settings.txt"))
}

pub struct SettingsPlugin;
impl Plugin for SettingsPlugin {
    fn build(&self, app: &mut App) {
        // Automatic checks neither read nor touch the player's own choices.
        let kept = path().and_then(|p| std::fs::read_to_string(p).ok());
        let mut settings = Settings::parse(&kept.unwrap_or_default());
        if let Some(n) = std::env::args().find_map(|a| a.strip_prefix("--graphics=").and_then(|n| n.parse::<usize>().ok())) {
            settings.graphics = n.min(2);
        }
        app.insert_resource(settings).add_systems(Update, (apply, save).run_if(resource_changed::<Settings>)).add_systems(Update, keep_level);
    }
}

/// New sounds start at the chosen volume by themselves; those already playing are turned up or down with it.
fn keep_level(settings: Res<Settings>, mut was: Local<Option<f32>>, mut near: Query<&mut AudioSink>, mut far: Query<&mut SpatialAudioSink>) {
    let now = settings.gain().max(0.0001);
    let old = was.replace(now).unwrap_or(now);
    if (now - old).abs() < 1e-6 {
        return;
    }
    for mut sink in &mut near {
        let v = sink.volume().to_linear() * now / old;
        sink.set_volume(Volume::Linear(v));
    }
    for mut sink in &mut far {
        let v = sink.volume().to_linear() * now / old;
        sink.set_volume(Volume::Linear(v));
    }
}
fn apply(settings: Res<Settings>, mut commands: Commands, mut volume: ResMut<GlobalVolume>, mut shadows: ResMut<DirectionalLightShadowMap>, view: Single<Entity, With<View>>) {
    volume.volume = Volume::Linear(settings.gain().max(0.0001));
    // Only powers of two: the engine turned 3072 into 4096, 200 MB more on a card that is nearly full.
    let size = [1024, 2048, 2048][settings.graphics];
    if shadows.size != size {
        shadows.size = size;
    }
    use ScreenSpaceAmbientOcclusionQualityLevel::{High, Medium};
    match settings.graphics {
        0 => commands.entity(*view).remove::<ScreenSpaceAmbientOcclusion>(),
        n => commands.entity(*view).insert(ScreenSpaceAmbientOcclusion { quality_level: if n == 1 { Medium } else { High }, ..default() }),
    };
}
fn save(settings: Res<Settings>) {
    if settings.is_added() {
        return;
    }
    if let Some(path) = path() {
        let _ = path.parent().map(std::fs::create_dir_all);
        if let Err(e) = std::fs::write(&path, settings.write()) {
            warn!("the settings could not be saved: {e}");
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn settings_survive_the_file_and_odd_values() {
        let mut s = Settings { mouse: 1.35, volume: 40., music: 25., view: 80., level: 2, asked: true, graphics: 0 };
        assert_eq!(Settings::parse(&s.write()), s);
        assert_eq!(Settings::parse("mouse NaN\nvolume 900\nlevel -4\ngraphics 77\nnonsense"), Settings { volume: 100., level: 0, graphics: 2, ..default() });
        s.slide(Dial::View, 0.5);
        assert_eq!(s.view, 75.);
        s.slide(Dial::Volume, 7.);
        s.nudge(Dial::Volume, 1.);
        assert_eq!((s.volume, s.share(Dial::Volume)), (100., 1.));
    }
}
