//! The editor, only with `--editor` (or `Dustline Editor.bat`): looks at the player's hands with every gun and the knife, or at any character, without playing a mission.
//! The panel works with the mouse. Everything can be stopped and moved through by hand; palms, fingers and the knife can be moved; `SAVE` writes `grips.txt`, which the game reads when it starts.
//! Beside a character: right button turns the view, the wheel comes closer. Beside the own arms: W A S D walk, middle button looks round.
//! Keys as before: arrows choose and change (Shift ten times as much), F5 saves, F6 compares, F7 lines, F8 stops, a full stop goes one frame on, F9 reads the file again, F10 the model.
//! `--show=1,2,0,3` starts with characters (0 for the own arms), the third gun, the first person, the fourth thing to do; for the arms the last number is the action and a fifth one its moment in per cent, stopped.
use crate::{
    arms::{Act, ArmsView},
    game::{Arms, Field, GUNS, Phase, Player, RACK, View},
    grip::{self, Body, Grips, Place},
    hud::{self, Fonts},
    places::elevation,
    radio::Who,
    rig::Rig,
    soldier::{Guard, Role, Side, Soldier, spawn_armed},
    story::Stage,
    world::{Loading, ShadersReady},
};
use bevy::{gltf::Gltf, input::mouse::{AccumulatedMouseMotion, AccumulatedMouseScroll, MouseButtonInput}, picking::hover::Hovered, prelude::*, ui::UiSystems, ui_widgets::Button, window::{CursorIcon, SystemCursorIcon}};
use std::sync::{LazyLock, Mutex};

const ROWS: [&str; 20] = ["Gun", "Character", "Does", "Action", "Moment %", "Hold", "Move X mm", "Move Y mm", "Move Z mm", "Turn X", "Turn Y", "Turn Z", "Finger", "Spread", "Bend 1", "Bend 2", "Bend 3", "Roll", "Obeys the gun %", "Speed %"];
const GUN: usize = 0;
const LOOK: usize = 1;
const DOES: usize = 2;
const ACTION: usize = 3;
const MOMENT: usize = 4;
const HOLD: usize = 5;
const MOVE: usize = 6;
const FINGER: usize = 12;
const OBEY: usize = 18;
const FINGERS: [&str; 5] = ["thumb", "index", "middle", "ring", "little"];
/// What a character can be made to do, by its number for `Soldier::drill_at`.
const DOING: [(&str, f32); 7] = [("stands", -1.), ("aims", -2.), ("aims crouched", -3.), ("reloads", -4.), ("turns", -5.), ("walks", 1.8), ("runs", 4.5)];
/// What the own arms do, and how long it takes.
const ACTIONS: [(&str, f32); 14] = [("holds the gun", 1.), ("knife: slash", 0.62), ("knife: stab", 0.62), ("works a screen", 1.5), ("takes something", 1.5), ("reloads", 2.6), ("aims", 1.), ("fires", 1.), ("pulls a lever", 1.5), ("sets a charge", 1.5), ("fetches magazines", 0.85), ("uses the injector", 1.95), ("throws a grenade", 1.37), ("reloads, empty", 2.6)];
const LOOKS: [(&str, Result<Who, Side>); 15] = [
    ("Kestrel", Ok(Who::Kestrel)), ("David", Ok(Who::David)), ("Tanya", Ok(Who::Tanya)), ("Elena", Ok(Who::Elena)), ("Farah", Ok(Who::Farah)), ("Noah", Ok(Who::Noah)), ("Hale", Ok(Who::Hale)), ("Farah's fighter", Ok(Who::Fighter)), ("officer", Ok(Who::Officer)),
    ("Soren", Err(Side::Soren)), ("raider", Err(Side::Raiders)), ("arctic guard", Err(Side::Arctic)), ("Directorate guard", Err(Side::Seven)), ("Black Meridian", Err(Side::Meridian)), ("Horizon Guard", Err(Side::Horizon)),
];
/// The guns characters carry, by their names in `grips.txt`.
const CARRIED: [&str; 4] = ["m4a1", "ak", "mp5", "m110"];

pub fn wanted() -> bool {
    static WANTED: LazyLock<bool> = LazyLock::new(|| std::env::args().any(|a| a == "--editor" || a == "--calibrate"));
    *WANTED
}

/// What the picture tool wants to see: `edit=third,gun,look,does or action,moment %,turn in degrees,distance,height looked at`; it takes the numbers it finds.
static ASKED: Mutex<Option<Vec<f32>>> = Mutex::new(None);
pub fn ask(numbers: Vec<f32>) {
    *ASKED.lock().unwrap() = Some(numbers);
}

#[derive(Resource)]
struct Bench {
    third: bool,
    gun: usize,
    look: usize,
    doing: usize,
    action: usize,
    /// How far the action is, from 0 to 1.
    moment: f32,
    hold: usize,
    finger: usize,
    row: usize,
    speed: f32,
    lines: bool,
    /// Let time run for one more frame.
    step: bool,
    /// What the character beside the player was made with.
    made: Option<(usize, usize)>,
    /// Where the view is around the character: turn, height, distance.
    orbit: Vec3,
    aim: f32,
    said: String,
    /// A button held down, and when it counts again.
    again: f32,
    /// The left button is down, and only just.
    left: (bool, bool),
    /// Model files that were read again.
    files: Vec<Handle<Gltf>>,
}
#[derive(Component)]
struct Panel;
#[derive(Component)]
struct Line(usize);
#[derive(Component)]
struct Value(usize);
#[derive(Component)]
struct Note;
#[derive(Component, Clone, Copy, PartialEq)]
enum Do {
    Tab(bool),
    Pick(usize),
    Change(usize, i32),
    Stop,
    Frame,
    Lines,
    Save,
    Again,
    Models,
}

pub struct CalibratePlugin;
impl Plugin for CalibratePlugin {
    fn build(&self, app: &mut App) {
        if !wanted() {
            return;
        }
        let first: Vec<usize> = std::env::args().find_map(|a| a.strip_prefix("--show=").map(|l| l.split(',').filter_map(|n| n.parse().ok()).collect())).unwrap_or_default();
        let at = |i: usize, below: usize| first.get(i).copied().unwrap_or(0).min(below - 1);
        let third = at(0, 2) == 1;
        app.insert_resource(Bench {
            third, gun: at(1, if third { CARRIED.len() } else { RACK }), look: at(2, LOOKS.len()), doing: if third { at(3, DOING.len()) } else { 0 }, action: if third { 0 } else { at(3, ACTIONS.len()) }, moment: at(4, 100) as f32 / 100.,
            hold: 0, finger: 0, row: 0, speed: 1., lines: false, step: first.len() > 4, made: None, orbit: Vec3::new(0.5, 0.12, 2.6), aim: 1., said: "".into(), again: 0., left: (false, false), files: vec![],
        })
        .add_systems(PostStartup, panel)
        .add_systems(PreUpdate, press.after(UiSystems::Focus).run_if(in_state(Phase::Playing)))
        .add_systems(Update, begin.run_if(in_state(Phase::Title)))
        .add_systems(Update, (work, stage_set, draw, tell).chain().run_if(in_state(Phase::Playing)))
        .add_systems(PostUpdate, orbit.before(TransformSystems::Propagate).run_if(in_state(Phase::Playing)));
    }
}

const IDLE: Color = Color::srgba(1., 1., 1., 0.07);
fn button(p: &mut ChildSpawnerCommands, fonts: &Fonts, what: Do, words: &str, wide: f32) {
    p.spawn((Button, Hovered::default(), what, BackgroundColor(IDLE), Node { width: px(wide), height: px(26), align_items: AlignItems::Center, justify_content: JustifyContent::Center, border_radius: BorderRadius::all(px(4)), ..default() }))
        .with_child(hud::text(&fonts.slim, 15., Color::WHITE, 0., words));
}
fn panel(mut commands: Commands, fonts: Res<Fonts>, mut gizmos: ResMut<GizmoConfigStore>) {
    // Drawn over everything, or the hand would hide its own bones.
    gizmos.config_mut::<DefaultGizmoConfigGroup>().0.depth_bias = -1.;
    let row = || Node { column_gap: px(4), align_items: AlignItems::Center, ..default() };
    commands.spawn((Panel, GlobalZIndex(50), Visibility::Hidden, BackgroundColor(Color::srgba(0.02, 0.04, 0.05, 0.86)), Node { position_type: PositionType::Absolute, left: px(16), top: px(16), padding: UiRect::all(px(14)), row_gap: px(4), flex_direction: FlexDirection::Column, border_radius: BorderRadius::all(px(8)), ..default() })).with_children(|p| {
        p.spawn(Node { margin: UiRect::bottom(px(8)), ..row() }).with_children(|p| {
            button(p, &fonts, Do::Tab(false), "Hands and guns", 178.);
            button(p, &fonts, Do::Tab(true), "Characters", 178.);
        });
        for (i, name) in ROWS.iter().enumerate() {
            p.spawn((Line(i), row())).with_children(|p| {
                p.spawn((Button, Hovered::default(), Do::Pick(i), BackgroundColor(Color::NONE), Node { width: px(128), height: px(26), align_items: AlignItems::Center, padding: UiRect::left(px(6)), border_radius: BorderRadius::all(px(4)), ..default() })).with_child(hud::text(&fonts.slim, 15., Color::WHITE, 0., *name));
                button(p, &fonts, Do::Change(i, -1), "-", 30.);
                p.spawn(Node { width: px(160), justify_content: JustifyContent::Center, ..default() }).with_child((Value(i), hud::text(&fonts.slim, 15., hud::AMBER, 0., "")));
                button(p, &fonts, Do::Change(i, 1), "+", 30.);
            });
        }
        for line in [[(Do::Stop, "Stop / go"), (Do::Frame, "One frame"), (Do::Lines, "Bones")], [(Do::Save, "Save"), (Do::Again, "Undo all"), (Do::Models, "Reload model")]] {
            p.spawn(Node { margin: UiRect::top(px(6)), ..row() }).with_children(|p| line.into_iter().for_each(|(what, words)| button(p, &fonts, what, words, 117.)));
        }
        p.spawn((Note, hud::text(&fonts.slim, 14., Color::srgb(0.75, 0.8, 0.82), 0., "")));
    });
}

fn begin(loading: Res<Loading>, shaders: Res<ShadersReady>, mut stage: ResMut<Stage>, mut next: ResMut<NextState<Phase>>) {
    if loading.0 && shaders.yes() {
        stage.0 = None;
        next.set(Phase::Playing);
    }
}

impl Bench {
    fn body(&self) -> Body {
        if self.third { Body::Third } else { Body::First }
    }
    fn name(&self) -> &'static str {
        if self.third { CARRIED[self.gun] } else { GUNS[self.gun].model.trim_start_matches("fp_") }
    }
    /// The places that can be moved; the last one of the own arms is the knife.
    fn holds(&self) -> usize {
        if self.third { 3 } else { grip::PLACES.len() + 1 }
    }
    fn key(&self) -> (Body, String, Place) {
        let i = self.hold.min(self.holds() - 1);
        if i == grip::PLACES.len() { (Body::First, "knife".into(), Place::Left) } else { (self.body(), self.name().into(), grip::PLACES[i]) }
    }
    fn act(&self) -> Option<Act> {
        [None, Some(Act::Slash), Some(Act::Thrust), Some(Act::Press), Some(Act::Take), None, None, None, Some(Act::Pull), Some(Act::Place), Some(Act::Grab), Some(Act::Heal), Some(Act::Throw)].get(self.action).copied().flatten()
    }
    fn shows(&self, row: usize) -> bool {
        match row {
            LOOK | DOES => self.third,
            ACTION | MOMENT | OBEY => !self.third,
            _ => true,
        }
    }
    fn change(&mut self, row: usize, by: i32, much: f32) {
        self.said.clear();
        let round = |v: usize, n: usize| (v as i32 + by).rem_euclid(n as i32) as usize;
        let key = self.key();
        match row {
            GUN => self.gun = round(self.gun, if self.third { CARRIED.len() } else { RACK }),
            LOOK => self.look = round(self.look, LOOKS.len()),
            DOES => self.doing = round(self.doing, DOING.len()),
            ACTION => {
                (self.action, self.moment) = (round(self.action, ACTIONS.len()), 0.);
                if matches!(self.action, 1 | 2) {
                    self.hold = grip::PLACES.len();
                }
            }
            MOMENT => self.moment = (self.moment + much * 0.01).rem_euclid(1.),
            HOLD => self.hold = round(self.hold, self.holds()),
            MOVE..FINGER => grip::change(|g| {
                let t = g.nudges.entry(key).or_default();
                let axis = [Vec3::X, Vec3::Y, Vec3::Z][(row - MOVE) % 3];
                if row < MOVE + 3 {
                    // Millimetres on the real gun; it is modelled at one unit for 48 cm.
                    t.translation += axis * much * 0.001 / 0.48;
                } else {
                    t.rotation = (t.rotation * Quat::from_axis_angle(axis, much.to_radians())).normalize();
                }
            }),
            FINGER => self.finger = round(self.finger, 5),
            _ if row < OBEY => {
                let finger = self.finger;
                grip::change(|g| {
                    if let Some(f) = g.hold(key.0, &key.1, key.2).map(|h| h.fingers) {
                        g.fingers.entry(key).or_insert(f)[finger][row - FINGER - 1] += much;
                    }
                });
            }
            OBEY => grip::set_weight(self.hold != 0, grip::weight(self.hold != 0) + much * 0.05),
            _ => self.speed = (self.speed + much * 0.05).clamp(0.05, 1.),
        }
    }
}

const FILE: &str = concat!(env!("CARGO_MANIFEST_DIR"), "/assets/grips.txt");
/// The finished game beside the project, if there is one.
const GAME: &str = concat!(env!("CARGO_MANIFEST_DIR"), "/../Dustline-Native/assets/grips.txt");
fn save() -> &'static str {
    let Ok(old) = std::fs::read_to_string(FILE) else { return "Could not be saved." };
    let text = grip::read(|g| g.write(&old));
    let _ = std::fs::write(concat!(env!("CARGO_MANIFEST_DIR"), "/art/grips.old.txt"), &old);
    if std::fs::write(FILE, &text).is_err() {
        return "Could not be saved.";
    }
    if std::path::Path::new(GAME).exists() && std::fs::write(GAME, text).is_ok() { "Saved, also for the finished game." } else { "Saved." }
}

/// A click on the panel is no shot, and the right button turns the view.
fn press(mut b: ResMut<Bench>, clock: Res<Time<Virtual>>, mut held: Local<bool>, mut events: MessageReader<MouseButtonInput>, mut buttons: ResMut<ButtonInput<MouseButton>>) {
    let was = *held;
    events.read().filter(|e| e.button == MouseButton::Left).for_each(|e| *held = e.state.is_pressed());
    b.left = (*held, *held && !was);
    buttons.reset(MouseButton::Left);
    if !b.third && (6..8).contains(&b.action) {
        // Pressed anew on every frame, for guns that fire once for each.
        let which = if b.action == 6 { MouseButton::Right } else { MouseButton::Left };
        if !clock.is_paused() || b.action == 6 { buttons.press(which) }
    } else if !b.third {
        buttons.reset(MouseButton::Right);
    }
}

#[allow(clippy::too_many_arguments)]
fn work(
    mut commands: Commands,
    keys: Res<ButtonInput<KeyCode>>,
    real: Res<Time<Real>>,
    assets: Res<AssetServer>,
    window: Single<Entity, With<Window>>,
    mut b: ResMut<Bench>,
    mut clock: ResMut<Time<Virtual>>,
    mut p: ResMut<Player>,
    mut clicks: Query<(&Hovered, &Do, &mut BackgroundColor)>,
) {
    let b = &mut *b;
    if let Some(n) = ASKED.lock().unwrap().take() {
        if let Some(height) = n.get(7) { b.aim = *height; }
        let get = |i: usize, old: f32| n.get(i).copied().unwrap_or(old);
        b.third = get(0, 0.) > 0.;
        (b.gun, b.look, b.hold) = ((get(1, 0.) as usize).min(if b.third { CARRIED.len() } else { RACK } - 1), (get(2, 0.) as usize).min(LOOKS.len() - 1), 0);
        if b.third { b.doing = (get(3, 0.) as usize).min(DOING.len() - 1) } else { b.action = (get(3, 0.) as usize).min(ACTIONS.len() - 1) }
        if !b.third && matches!(b.action, 1 | 2) { b.hold = grip::PLACES.len() }
        clock.unpause();
        (b.made, p.pitch) = (None, 0.);
        if n.len() > 4 && !b.third { (b.moment, b.step) = (get(4, 0.) / 100., false); clock.pause() }
        (b.orbit.x, b.orbit.z) = (get(5, b.orbit.x.to_degrees()).to_radians(), get(6, b.orbit.z));
    } else if b.step {
        b.step = false;
        clock.pause();
    }
    let key = |k| keys.just_pressed(k);
    let mut todo = vec![];
    for (k, what) in [(KeyCode::F5, Do::Save), (KeyCode::F7, Do::Lines), (KeyCode::F8, Do::Stop), (KeyCode::Period, Do::Frame), (KeyCode::F9, Do::Again), (KeyCode::F10, Do::Models)] {
        if key(k) { todo.push(what) }
    }
    if key(KeyCode::F6) {
        grip::set_old(!grip::old());
    }
    let step = |a: KeyCode, z: KeyCode| key(z) as i32 - key(a) as i32;
    let down = step(KeyCode::ArrowUp, KeyCode::ArrowDown);
    if down != 0 {
        b.row = (0..ROWS.len()).map(|i| (b.row as i32 + down * (i as i32 + 1)).rem_euclid(ROWS.len() as i32) as usize).find(|r| b.shows(*r)).unwrap();
    }
    let by = step(KeyCode::ArrowLeft, KeyCode::ArrowRight);
    if by != 0 { todo.push(Do::Change(b.row, by)) }
    b.again -= real.delta_secs();
    let mut hovered = false;
    for (fresh, what, mut back) in &mut clicks {
        hovered |= fresh.0;
        if fresh.0 && b.left.0 {
            if b.left.1 {
                (b.again, _) = (0.35, todo.push(*what));
            } else if b.again <= 0. && matches!(what, Do::Change(MOMENT | MOVE..FINGER | 13.., _)) {
                (b.again, _) = (0.05, todo.push(*what));
            }
        }
        let on = match what { Do::Tab(third) => *third == b.third, Do::Pick(row) => *row == b.row, Do::Stop => clock.is_paused(), Do::Lines => b.lines, _ => false };
        back.set_if_neq(BackgroundColor(match fresh.0 {
            _ if on => hud::AMBER.with_alpha(0.38),
            false => if matches!(what, Do::Pick(_)) { Color::NONE } else { IDLE },
            true => Color::srgba(1., 1., 1., 0.18),
        }));
    }
    commands.entity(*window).insert(CursorIcon::System(if hovered { SystemCursorIcon::Pointer } else { SystemCursorIcon::Default }));
    for what in todo {
        match what {
            Do::Tab(third) if third != b.third => (b.third, b.gun, b.hold, b.row, b.said) = (third, 0, 0, 0, String::new()),
            Do::Tab(_) => {}
            Do::Pick(row) => b.row = row,
            Do::Change(row, by) => {
                b.row = row;
                if row == MOMENT { clock.pause() }
                b.change(row, by, by as f32 * if keys.pressed(KeyCode::ShiftLeft) { 10. } else { 1. });
            }
            Do::Stop => if clock.is_paused() { clock.unpause() } else { clock.pause() },
            Do::Frame => { clock.unpause(); b.step = true }
            Do::Lines => b.lines = !b.lines,
            Do::Save => b.said = save().into(),
            Do::Again => if let Ok(text) = std::fs::read_to_string(FILE) {
                let kept = Grips::parse(&text);
                grip::change(|g| *g = kept);
                b.said = "Back to what was saved.".into();
            },
            Do::Models => {
                let mut files = vec![];
                if b.third {
                    files.extend(["kestrel", "david", "tanya", "elena", "farah", "hale", "noah", "guard", "arctic", "seven", "meridian"].map(|n| format!("characters_{n}")));
                    files.push(if b.gun == 0 { "rifle".into() } else { format!("gun_{}", b.name()) });
                } else {
                    files.extend([format!("fp_{}", b.name()), "knife".into()]);
                }
                // The engine reads a file again only while the whole of it is held, not just its scene.
                for path in files.into_iter().map(|f| format!("models/{f}.glb")) {
                    if assets.get_handle::<Gltf>(&path).is_some() { assets.reload(path) } else { b.files.push(assets.load(path)) }
                }
                b.said = "Reading the model again.".into();
            }
        }
    }
    clock.set_relative_speed(b.speed);
    if !b.third && p.slot != b.gun {
        (p.owned[b.gun], p.slot, p.drawing) = (true, b.gun, 0.35);
    }
}

/// Keeps one character beside the player, and nobody else, or the own arms at what they do.
#[allow(clippy::too_many_arguments)]
fn stage_set(mut commands: Commands, time: Res<Time>, assets: Res<AssetServer>, mut b: ResMut<Bench>, mut p: ResMut<Player>, mut home: Local<Option<Vec3>>, mut arms: Single<&mut Visibility, With<Arms>>, field: Query<Entity, Field>, mut soldiers: Query<(Entity, &mut Soldier)>) {
    p.health = 100.;
    arms.set_if_neq(if b.third { Visibility::Hidden } else { Visibility::Inherited });
    if b.third {
        p.at = *home.get_or_insert(p.at);
        p.stage(None, false, 0.);
    } else {
        *home = None;
        b.moment = (b.moment + time.delta_secs() / ACTIONS[b.action].1).fract();
        p.dry = b.action == 13;
        p.stage(b.act(), matches!(b.action, 5 | 13), b.moment);
    }
    let want = b.third.then_some((b.gun, b.look));
    let at = Vec3::new(p.at.x, 0., p.at.z - 5.);
    let at = at.with_y(elevation(at.x, at.z));
    if b.made != want {
        field.iter().for_each(|e| commands.entity(e).try_despawn());
        b.made = want;
        if b.third {
            let (role, side) = match LOOKS[b.look].1 {
                Ok(who) => (Role::Friend(who), Side::Raiders),
                Err(side) => (Role::Guard(Guard::new(7777, at.xz(), 0., vec![], true)), side),
            };
            spawn_armed(&mut commands, &assets, at, 0., 7777, side, role, Some(CARRIED[b.gun]));
        }
        return;
    }
    let mut ours = false;
    for (e, mut s) in &mut soldiers {
        if want.is_none() || ours {
            commands.entity(e).try_despawn();
        } else {
            ours = true;
            s.drill_as(at, DOING[b.doing].1);
        }
    }
}

/// The view goes round the character, or looks round from the player's eyes.
fn orbit(buttons: Res<ButtonInput<MouseButton>>, mouse: Res<AccumulatedMouseMotion>, wheel: Res<AccumulatedMouseScroll>, mut b: ResMut<Bench>, mut p: ResMut<Player>, soldiers: Query<&GlobalTransform, With<Soldier>>, mut view: Single<&mut Transform, With<View>>) {
    if !b.third {
        if buttons.pressed(MouseButton::Middle) {
            p.yaw -= mouse.delta.x * 0.002;
            p.pitch = (p.pitch - mouse.delta.y * 0.002).clamp(-1.25, 1.25);
        }
        return;
    }
    if buttons.pressed(MouseButton::Right) {
        b.orbit.x -= mouse.delta.x * 0.006;
        b.orbit.y = (b.orbit.y + mouse.delta.y * 0.005).clamp(-0.4, 1.4);
    }
    if buttons.pressed(MouseButton::Middle) {
        b.aim = (b.aim + mouse.delta.y * 0.002).clamp(0.05, 1.9);
    }
    b.orbit.z = (b.orbit.z * (1. - 0.1 * wheel.delta.y.clamp(-3., 3.))).clamp(0.35, 9.);
    let Some(who) = soldiers.iter().next() else { return };
    let target = who.translation() + Vec3::Y * b.aim;
    let from = target + Quat::from_euler(EulerRot::YXZ, b.orbit.x, -b.orbit.y, 0.) * Vec3::Z * b.orbit.z;
    // A little aside, because the panel covers the left of the picture.
    let look = Transform::from_translation(from).looking_at(target, Vec3::Y);
    **view = Transform::from_translation(from - look.right() * b.orbit.z * 0.18).with_rotation(look.rotation);
}

/// Bones, wrists, where palms are and should be, and what the elbows are drawn to.
fn draw(b: Res<Bench>, mut lines: Gizmos, rigs: Query<(&Rig, &GlobalTransform), With<Soldier>>, arms: Single<&GlobalTransform, With<Arms>>, mut own: ResMut<ArmsView>) {
    own.wanted = !b.third;
    if !b.lines {
        return;
    }
    let mut show = |space: &GlobalTransform, joints: &[[Vec3; 3]; 2], palms: &[Transform; 2], targets: &[Transform; 2], poles: &[Vec3; 2], size: f32| {
        for i in 0..2 {
            let [shoulder, elbow, wrist] = joints[i].map(|p| space.transform_point(p));
            let warm = Color::srgb(1., 0.62, 0.1);
            lines.line(shoulder, elbow, warm);
            lines.line(elbow, wrist, warm);
            for p in [shoulder, elbow, wrist] {
                lines.sphere(p, 0.012 * size, warm);
            }
            lines.line(elbow, space.transform_point(poles[i]), Color::srgb(0.7, 0.3, 1.));
            lines.axes(space.mul_transform(Transform { scale: Vec3::ONE, ..palms[i] }), 0.05 * size);
            lines.sphere(space.transform_point(targets[i].translation), 0.01 * size, Color::srgb(0.2, 1., 0.9));
        }
    };
    if b.third {
        if let Some((rig, at)) = rigs.iter().next() {
            let v = rig.view();
            show(at, &v.arms, &v.palms, &v.targets, &v.poles, 1.);
        }
    } else {
        show(&arms, &own.arms, &own.palms, &own.targets, &[0, 1].map(|i| own.arms[i][1] + own.poles[i].normalize_or_zero() * 0.1), 1.);
    }
}

#[allow(clippy::type_complexity)]
fn tell(b: Res<Bench>, clock: Res<Time<Virtual>>, rigs: Query<&Rig, With<Soldier>>, own: Res<ArmsView>, mut panel: Single<&mut Visibility, With<Panel>>, mut lines: Query<(&Line, &mut Node)>, mut values: Query<(&Value, &mut Text), Without<Note>>, mut note: Single<&mut Text, With<Note>>) {
    panel.set_if_neq(Visibility::Inherited);
    let key = b.key();
    let (nudge, fingers) = grip::read(|g| (g.nudges.get(&key).copied().unwrap_or_default(), g.hold(key.0, &key.1, key.2).map(|h| h.fingers).unwrap_or_default()));
    let (x, y, z) = nudge.rotation.to_euler(EulerRot::XYZ);
    for (line, mut node) in &mut lines {
        let show = if b.shows(line.0) { Display::Flex } else { Display::None };
        if node.display != show { node.display = show }
    }
    for (value, mut text) in &mut values {
        text.set_if_neq(Text::new(match value.0 {
            GUN => if b.third { b.name().into() } else { GUNS[b.gun].label.to_string() },
            LOOK => LOOKS[b.look].0.into(),
            DOES => DOING[b.doing].0.into(),
            ACTION => ACTIONS[b.action].0.into(),
            MOMENT => format!("{:.0}", b.moment * 100.),
            HOLD => if key.1 == "knife" { "knife".into() } else { match key.2 { Place::Right => "right hand", Place::Left => "left hand", Place::Magazine => "left on magazine", Place::Vertical => "left, upright grip", Place::Angled => "left, angled grip" }.to_string() },
            i @ MOVE..9 => format!("{:.0}", nudge.translation[i - MOVE] * 480.),
            i @ 9..FINGER => format!("{:.0}", [x, y, z][i - 9].to_degrees()),
            FINGER => FINGERS[b.finger].into(),
            i if i < OBEY => format!("{:.0}", fingers[b.finger][i - FINGER - 1]),
            OBEY => format!("{:.0}", grip::weight(b.hold != 0) * 100.),
            _ => format!("{:.0}", b.speed * 100.),
        }));
    }
    // Against the gun's own sockets, also while the hands are held as before.
    let miss = match rigs.iter().next().filter(|_| b.third) {
        Some(rig) => {
            let v = rig.view();
            [Place::Left, Place::Right].map(|place| {
                let Some(hold) = grip::read(|g| g.hold(Body::Third, b.name(), place)) else { return (0., 0.) };
                let (want, has) = (rig.rifle * hold.palm, v.palms[(place == Place::Right) as usize]);
                (want.translation.distance(has.translation), (rig.rifle.rotation * hold.palm.rotation).angle_between(has.rotation).to_degrees())
            })
        }
        None => own.miss,
    };
    let help = if b.third { "Right button turns, wheel zooms, middle button up and down" } else { "W A S D walk, middle button looks round" };
    let state = if grip::old() { "  Hands as before." } else if clock.is_paused() { "  Stopped." } else { "" };
    // People without a gun have nothing to be off from.
    let off = if b.third && matches!(LOOKS[b.look].1, Ok(who) if Role::Friend(who).bare()) { "No gun in hand".into() } else { format!("Hands off by: left {:.1} mm, right {:.1} mm", miss[0].0 * 1000., miss[1].0 * 1000.) };
    note.set_if_neq(Text::new(format!("{help}\n{off}{state}\n{}", b.said)));
}
