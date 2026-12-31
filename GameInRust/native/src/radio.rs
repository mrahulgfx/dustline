//! What people say over the radio: spoken (art/radio_voices.py) and shown as subtitles.
use crate::{fx::Fx, game::Phase, hud::{AMBER, Fonts, place, text}, story::MISSIONS};
use bevy::{audio::Volume, prelude::*, text::LineHeight};
use std::{collections::{HashMap, VecDeque}, sync::OnceLock};

#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Who {
    Kestrel,
    Tanya,
    David,
    Hale,
    Noah,
    Soren,
    Elena,
    Farah,
    /// Whoever speaks after the end.
    Unknown,
    /// People who are seen but never heard: one of Farah's, and a coalition officer.
    Fighter,
    Officer,
}
impl Who {
    /// Name and callsign.
    fn title(self) -> &'static str {
        match self {
            Who::Kestrel => "ADRIAN COLE  /  KESTREL",
            Who::Tanya => "TANYA VOLKOV  /  ECHO",
            Who::David => "DAVID MERCER  /  SPECTER",
            Who::Hale => "COLONEL HALE  /  OVERWATCH",
            Who::Noah => "NOAH REED  /  FALCON TWO",
            Who::Soren => "GENERAL SOREN",
            Who::Elena => "DR. ELENA MARKOVIC  /  ARCHIVE",
            Who::Farah => "FARAH NASSER  /  NOMAD",
            Who::Unknown => "UNKNOWN",
            Who::Fighter | Who::Officer => "",
        }
    }
}
pub type Line = (Who, &'static str);

/// The lines still to come; the first one is on the screen for this many more seconds.
#[derive(Resource, Default)]
pub struct Radio {
    lines: VecDeque<(String, Line)>,
    left: f32,
    /// Seconds for which nothing at all is heard.
    still: f32,
}
/// How loud each line is over time, from `art/mouths.py`.
const MOUTHS: &str = include_str!("mouths.txt");
/// The sound file of the nth line said in this mission after so many objectives.
fn file(mission: usize, done: usize, n: usize) -> String {
    format!("talk{}_{done}_{n}", mission + 1)
}
/// Every sound file of the story, to have them ready.
pub fn files() -> impl Iterator<Item = String> {
    MISSIONS.iter().enumerate().flat_map(|(i, m)| m.talk.iter().flat_map(move |(done, lines)| (0..lines.len()).map(move |n| file(i, *done, n))))
}
/// Long enough to read while doing something else.
fn seconds(words: &str) -> f32 {
    (1.4 + words.len() as f32 * 0.06).max(2.6)
}
impl Radio {
    /// What is said once this many objectives are done.
    pub fn after(&mut self, mission: usize, done: usize) {
        for (_, lines) in MISSIONS[mission].talk.iter().filter(|t| t.0 == done) {
            if self.lines.is_empty() {
                // A short breath after whatever was just done.
                self.left = seconds(lines[0].1) + 0.8;
            }
            self.lines.extend(lines.iter().enumerate().map(|(n, l)| (file(mission, done, n), *l)));
        }
    }
    /// Everything falls silent, and whoever speaks next waits that long.
    pub fn silence(&mut self, seconds: f32) {
        self.still = seconds;
    }
    pub fn silent(&self) -> bool {
        self.still > 0.
    }
    pub fn quiet(&self) -> bool {
        self.lines.is_empty()
    }
    /// How many lines are still to be said, with the one being spoken.
    pub fn left(&self) -> usize {
        self.lines.len()
    }
    pub fn speaking(&self) -> bool {
        self.now().is_some()
    }
    pub fn clear(&mut self) {
        *self = default();
    }
    /// Moves on; true when a new line begins.
    fn pass(&mut self, dt: f32) -> bool {
        let Some((_, line)) = self.lines.front() else { return false };
        let whole = seconds(line.1);
        let before = self.left;
        self.left -= dt;
        if self.left <= 0. {
            self.lines.pop_front();
            self.left = self.lines.front().map_or(0., |l| seconds(l.1.1));
            return !self.quiet();
        }
        before > whole && self.left <= whole
    }
    /// How far this person's mouth is open for what they are saying, 0 to 1.
    pub fn mouth(&self, who: Who) -> f32 {
        static LEVELS: OnceLock<HashMap<&str, &[u8]>> = OnceLock::new();
        let Some((file, line)) = self.lines.front().filter(|l| l.1.0 == who && self.left <= seconds(l.1.1)) else { return 0. };
        let levels = LEVELS.get_or_init(|| MOUTHS.lines().filter_map(|l| l.split_once(' ')).map(|(n, l)| (n, l.as_bytes())).collect());
        let at = (seconds(line.1) - self.left) * 25.;
        let level = |i: usize| levels.get(file.as_str()).and_then(|l| l.get(i)).and_then(|c| (*c as char).to_digit(16)).unwrap_or(0) as f32 / 15.;
        level(at as usize).lerp(level(at as usize + 1), at.fract())
    }
    fn now(&self) -> Option<Line> {
        self.lines.front().map(|l| l.1).filter(|l| self.left <= seconds(l.1))
    }
}

#[derive(Component)]
struct Subtitle;
#[derive(Component)]
struct Speaker;
#[derive(Component)]
struct Words;
/// A voice that is speaking.
#[derive(Component)]
struct Voice;

pub struct RadioPlugin;
impl Plugin for RadioPlugin {
    fn build(&self, app: &mut App) {
        app.init_resource::<Radio>()
            .add_systems(Startup, build)
            .add_systems(Update, talk.run_if(in_state(Phase::Playing).or_else(in_state(Phase::Outro))))
            .add_systems(PostUpdate, show)
            .add_systems(OnEnter(Phase::Paused), |voices: Query<&AudioSink, With<Voice>>| voices.iter().for_each(|v| { v.pause(); debug!("voice waits at {:?}", v.position()) }))
            .add_systems(OnExit(Phase::Paused), |voices: Query<&AudioSink, With<Voice>>| voices.iter().for_each(|v| { debug!("voice goes on at {:?}", v.position()); v.play() }))
            .add_systems(OnEnter(Phase::Over), hang_up)
            .add_systems(OnEnter(Phase::Title), hang_up);
    }
}
fn hang_up(mut commands: Commands, mut radio: ResMut<Radio>, voices: Query<Entity, With<Voice>>) {
    radio.clear();
    voices.iter().for_each(|v| commands.entity(v).try_despawn());
}
fn talk(time: Res<Time>, mut radio: ResMut<Radio>, mut fx: Fx, assets: Res<AssetServer>) {
    if radio.silent() {
        radio.still -= time.delta_secs().min(0.1);
        return;
    }
    if !radio.quiet() && radio.pass(time.delta_secs().min(0.1)) {
        fx.play("radio", 0.25, 1.);
        let (file, line) = &radio.lines[0];
        debug!("{} says {}", line.0.title(), line.1);
        let how = PlaybackSettings { volume: Volume::Linear(1.05), ..PlaybackSettings::DESPAWN };
        fx.commands.spawn((Voice, AudioPlayer::new(assets.load(format!("sounds/{file}.ogg"))), how));
    }
}
fn build(mut commands: Commands, f: Res<Fonts>) {
    let whole = Node { width: Val::Percent(100.), align_items: AlignItems::Center, ..place(Val::Px(0.), Val::Auto, Val::Auto, Val::Percent(12.)) };
    commands.spawn((Subtitle, Pickable::IGNORE, GlobalZIndex(4), Visibility::Hidden, whole)).with_children(|p| {
        p.spawn((
            Node { flex_direction: FlexDirection::Column, align_items: AlignItems::Center, row_gap: Val::Px(4.), max_width: Val::Px(680.), padding: UiRect::axes(Val::Px(20.), Val::Px(12.)), ..default() },
            BackgroundColor(Color::srgba(0.012, 0.014, 0.018, 0.72)),
        ))
        .with_children(|p| {
            p.spawn((Speaker, text(&f.bold, 12., AMBER, 2., "")));
            p.spawn((Words, text(&f.bold, 18., Color::WHITE, 0., ""), LineHeight::RelativeToFont(1.35), TextLayout::justify(Justify::Center)));
        });
    });
}
fn show(radio: Res<Radio>, phase: Res<State<Phase>>, mut root: Single<&mut Visibility, With<Subtitle>>, mut who: Single<&mut Text, (With<Speaker>, Without<Words>)>, mut words: Single<&mut Text, With<Words>>) {
    let line = radio.now().filter(|_| matches!(phase.get(), Phase::Playing | Phase::Outro));
    root.set_if_neq(if line.is_some() { Visibility::Inherited } else { Visibility::Hidden });
    if let Some((speaker, said)) = line.filter(|l| words.0 != l.1) {
        who.0 = speaker.title().into();
        words.0 = said.into();
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn every_line_is_spoken_within_its_subtitle() {
        for (i, m) in MISSIONS.iter().enumerate() {
            for (done, lines) in m.talk {
                for (n, line) in lines.iter().enumerate() {
                    let name = file(i, *done, n);
                    let ogg = std::fs::read(format!("{}/assets/sounds/{name}.ogg", env!("CARGO_MANIFEST_DIR"))).unwrap_or_else(|_| panic!("{name}: run art/radio_voices.py"));
                    // The last page of the file says how many samples there are.
                    let page = ogg.windows(4).rposition(|w| w == b"OggS").unwrap();
                    let long = u64::from_le_bytes(ogg[page + 6..page + 14].try_into().unwrap()) as f32 / 44100.;
                    assert!(long > 0.5 && long < seconds(line.1), "{name} lasts {long}");
                }
            }
        }
    }
    #[test]
    fn every_line_is_said_once_and_long_enough_to_read() {
        for (i, m) in MISSIONS.iter().enumerate() {
            for (done, lines) in m.talk {
                assert!(*done <= m.tasks.len() || *done >= crate::story::LATE, "mission {i} never gets to {done}");
                let mut radio = Radio::default();
                radio.after(i, *done);
                let (mut heard, mut time) = (0, 0.);
                while !radio.quiet() {
                    heard += radio.pass(0.05) as usize;
                    time += 0.05;
                }
                assert_eq!(heard, lines.len(), "mission {i} after {done}");
                // Nobody reads faster than 20 letters a second.
                assert!(time > lines.iter().map(|l| l.1.len() as f32 / 20.).sum::<f32>());
                assert!(!radio.pass(1.) && radio.now().is_none());
            }
        }
    }
}
