//! The splash, the main menu, the way over difficulty to a mission, the pause and debrief screens, and the lettering over the camera scenes.
use crate::{
    chart::{Icons, REACH},
    game::{Field, Game, Phase, View, restart},
    hud::{AMBER, Fonts, INK, Survey, diamond, pin, place},
    probe::Probe,
    settings::{Dial, Settings},
    nav::Nav,
    story::{CLOSING, COUNT, MISSIONS, Progress, Run, SHOTS, Saved, Scene, Stage, finish, forget, intro, restore, resume},
    world::{Loading, ShadersReady, smoothstep},
};
use bevy::{
    app::SceneSpawnerSystems,
    asset::RenderAssetUsages,
    image::{CompressedImageFormats, ImageSampler, ImageType},
    input::InputSystems,
    picking::hover::Hovered,
    prelude::*,
    text::{FontSource, LetterSpacing, LineHeight},
    ui::RelativeCursorPosition,
    ui_widgets::Button,
    window::{CursorIcon, SystemCursorIcon},
};

const PALE: Color = Color::srgb(0.882, 0.898, 0.906);
const DIM: Color = Color::srgb(0.64, 0.69, 0.72);
const REGULAR: FontWeight = FontWeight(400);
const BOLD: FontWeight = FontWeight(700);

fn face(f: &Fonts, weight: FontWeight, size: FontSize) -> TextFont {
    TextFont { font: FontSource::Handle(if weight == BOLD { f.bold.clone() } else { f.slim.clone() }), font_size: size, ..default() }
}
fn text(f: &Fonts, weight: FontWeight, size: f32, color: Color, spacing: f32, words: impl Into<String>) -> impl Bundle {
    (Text::new(words), face(f, weight, FontSize::Px((size * 1.14).round())), TextColor(color), LetterSpacing::Px(spacing * 0.75))
}

/// The falcon and the name, carried inside the program so that they are there before anything else has loaded.
#[derive(Resource)]
struct Brand {
    falcon: Handle<Image>,
    word: Handle<Image>,
    small: Handle<Image>,
}
impl FromWorld for Brand {
    fn from_world(world: &mut World) -> Self {
        let mut images = world.resource_mut::<Assets<Image>>();
        let mut add = |bytes: &[u8]| images.add(Image::from_buffer(bytes, ImageType::Extension("png"), CompressedImageFormats::NONE, true, ImageSampler::linear(), RenderAssetUsages::RENDER_WORLD).expect("the logo is a picture"));
        Self { falcon: add(include_bytes!("../art/brand/game-falcon.png")), word: add(include_bytes!("../art/brand/game-wordmark.png")), small: add(include_bytes!("../art/brand/game-wordmark-small.png")) }
    }
}

#[derive(Resource, Default, PartialEq, Clone, Copy)]
enum Screen {
    #[default]
    Main,
    Restart,
    Quit,
    /// Leaving for the desktop.
    Exit,
    Difficulty,
    /// A new game over old progress.
    Erase,
    Missions,
    Waves,
    Settings,
}
/// Which way through the menus the player is on.
#[derive(Resource, PartialEq, Clone, Copy)]
struct Way {
    /// Missions, not waves.
    story: bool,
    /// The difficulty is being chosen for a new game, and it is this one.
    fresh: Option<usize>,
}
/// The last thing touched was a controller, so its buttons are the ones to name.
#[derive(Resource, Default, PartialEq)]
struct Pad(bool);
/// The mission highlighted in the list.
#[derive(Resource, Default, PartialEq)]
struct Pick(usize);
/// The user asked Windows for less movement on screen.
#[derive(Resource)]
pub struct Calm(pub bool);

#[derive(Component)]
struct Menu;
/// Lettering over a camera scene.
#[derive(Component)]
struct Titles;
/// A black bar above or below a camera scene.
#[derive(Component)]
struct Bar;
/// Lettering shown between these two moments of the way in.
#[derive(Component)]
struct Between(f32, f32);
/// How far an entry is lit, and its parts that light up with it.
#[derive(Component)]
struct Glow(f32);
#[derive(Component)]
struct Plate;
#[derive(Component)]
struct Mark;
#[derive(Component)]
struct Label;
#[derive(Component)]
struct Note;
/// Names a button of the controller, or else of the keyboard.
#[derive(Component)]
struct Hint(bool);
/// A part of the splash: when it begins to appear, and how far to the left of its place, in hundredths of its width.
#[derive(Component)]
struct Entrance(f32, f32);
/// The splash while everything loads, and the filled part of the line under the logo.
#[derive(Component)]
struct Splash;
#[derive(Component)]
struct Loaded;
/// Black over everything while one part of the game makes room for the next.
#[derive(Component)]
struct Curtain;
#[derive(Resource)]
pub struct Dark {
    now: f32,
    /// Closing, to open again as soon as it is shut.
    closing: bool,
    /// What happens in the dark: the way into a mission.
    then: Option<Choice>,
    /// Seconds left for a new place to appear before that.
    wait: f32,
    /// How long the splash has been on the screen.
    shown: f32,
}
/// What the camera sees, inside a frame on the menu.
#[derive(Component)]
struct Preview;
#[derive(Component)]
struct Ending;
/// Goes black while the view cuts from one place to another.
#[derive(Component)]
struct Veil;

#[derive(Component, Clone, Copy, PartialEq)]
enum Choice {
    Continue,
    NewGame,
    /// The new game itself, once nothing stands in its way.
    Begin,
    Waves,
    AskExit,
    AskLevel,
    Level(usize),
    SetLevel(usize),
    Graphics(usize),
    Slide(Dial),
    Settings,
    Deploy,
    Missions,
    Pick(usize),
    Resume,
    Retry,
    AskRestart,
    AskQuit,
    ToTitle,
    Cancel,
    Exit,
}
#[derive(Clone, Copy, PartialEq)]
enum Look {
    Primary,
    Ghost,
    /// One of a pair, and whether it is the one in force.
    Tab(bool),
    Row,
    /// One line of a big list.
    Item,
    /// A step already taken, at the top of the page.
    Step,
    Slider,
}
/// The value and the filled part of a slider.
#[derive(Component)]
struct Reading(Dial);
#[derive(Component)]
struct Filled(Dial);
#[derive(Component)]
struct Order(usize, Look);
#[derive(Resource, Default)]
struct Focus(usize);

pub struct MenuPlugin;
impl Plugin for MenuPlugin {
    fn build(&self, app: &mut App) {
        let in_menu = in_state(Phase::Title).or_else(in_state(Phase::Paused)).or_else(in_state(Phase::Over)).and_then(menus_wanted);
        app.init_resource::<Screen>()
            .init_resource::<Focus>()
            .insert_resource(Way { story: true, fresh: None })
            .init_resource::<Pad>()
            .init_resource::<Brand>()
            .init_resource::<Pick>()
            .insert_resource(Calm(wants_calm()))
            .insert_resource(Dark { now: 1., closing: false, then: None, wait: 0., shown: 0. })
            .add_systems(Startup, (|mut commands: Commands| {
                for z in [4, 12] {
                    let black = commands.spawn((Pickable::IGNORE, Node { position_type: PositionType::Absolute, width: Val::Percent(100.), height: Val::Percent(100.), ..default() }, GlobalZIndex(z))).id();
                    if z == 4 {
                        commands.entity(black).insert((Veil, BackgroundColor(Color::NONE)));
                    } else {
                        commands.entity(black).insert((Curtain, BackgroundColor(Color::BLACK)));
                    }
                }
            }, open_splash.run_if(menus_open)))
            .add_systems(OnEnter(Phase::Playing), close_menu)
            .add_systems(OnEnter(Phase::Intro), (close_menu, open_intro))
            .add_systems(OnExit(Phase::Intro), close_titles)
            .add_systems(OnEnter(Phase::Outro), open_outro.after(finish))
            .add_systems(OnExit(Phase::Outro), close_titles)
            .add_systems(Update, run_titles.run_if(in_state(Phase::Intro).or_else(in_state(Phase::Outro))))
            .add_systems(Update, (build_menu, use_sliders, use_menu, light_items, frame_preview).chain().run_if(in_menu))
            .add_systems(PreUpdate, pad_as_keys.after(InputSystems))
            .add_systems(Last, hold_back.run_if(in_state(Phase::Title).or_else(in_state(Phase::Paused)).or_else(in_state(Phase::Over))))
            .configure_sets(SpawnScene, SceneSpawnerSystems::WorldInstanceSpawn.run_if(world_may_come))
            .add_systems(Update, (|mut camera: Single<&mut Camera, With<View>>| { if !camera.is_active { camera.is_active = true } }).run_if(world_may_come))
            .add_systems(PostUpdate, draw_curtain)
            .add_systems(Update, (cut, menu_camera).chain().run_if(in_state(Phase::Title).and_then(menus_wanted).and_then(menus_open)));
    }
}

/// Automatic play goes straight into the game, unless it is there to work the menus.
fn menus_open(probe: Option<Res<Probe>>) -> bool {
    probe.is_none_or(|p| p.menus)
}
fn menus_wanted(probe: Option<Res<Probe>>) -> bool {
    probe.is_none_or(|p| !p.holds_camera())
}

#[cfg(windows)]
fn wants_calm() -> bool {
    #[link(name = "user32")]
    unsafe extern "system" {
        fn SystemParametersInfoW(action: u32, param: u32, out: *mut i32, flags: u32) -> i32;
    }
    let mut animated = 1;
    // SPI_GETCLIENTAREAANIMATION: Windows' own "Animation effects" switch.
    let known = unsafe { SystemParametersInfoW(0x1042, 0, &mut animated, 0) } != 0;
    known && animated == 0
}
#[cfg(not(windows))]
fn wants_calm() -> bool {
    false
}

/// In the menus a controller works the same keys as a keyboard: its cross and stick the arrows, A Enter and B Escape.
fn pad_as_keys(time: Res<Time<Real>>, phase: Res<State<Phase>>, pads: Query<&Gamepad>, mouse: Res<ButtonInput<MouseButton>>, mut keys: ResMut<ButtonInput<KeyCode>>, mut pad: ResMut<Pad>, mut down: Local<Vec<KeyCode>>, mut held: Local<(IVec2, f32)>) {
    for key in down.drain(..) {
        keys.release(key);
    }
    if keys.get_just_pressed().next().is_some() || mouse.get_just_pressed().next().is_some() {
        pad.set_if_neq(Pad(false));
    }
    if *phase.get() == Phase::Playing {
        return;
    }
    for p in &pads {
        // Held over, the stick steps once, waits, and then goes on by itself.
        let lean = (p.left_stick() + p.dpad()).to_array().map(|v| (v.abs() > 0.5) as i32 * v.signum() as i32);
        let lean = if lean[1] != 0 { IVec2::new(0, lean[1]) } else { IVec2::new(lean[0], 0) };
        held.1 -= time.delta_secs();
        if lean != held.0 || (lean != IVec2::ZERO && held.1 <= 0.) {
            *held = (lean, if lean == held.0 { 0.12 } else { 0.4 });
            down.extend(match lean.to_array() { [0, 1] => Some(KeyCode::ArrowUp), [0, -1] => Some(KeyCode::ArrowDown), [-1, 0] => Some(KeyCode::ArrowLeft), [1, 0] => Some(KeyCode::ArrowRight), _ => None });
        }
        down.extend([(GamepadButton::South, KeyCode::Enter), (GamepadButton::East, KeyCode::Escape)].into_iter().filter(|b| p.just_pressed(b.0)).map(|b| b.1));
    }
    if !down.is_empty() {
        pad.set_if_neq(Pad(true));
    }
    for key in down.iter() {
        keys.press(*key);
    }
}
/// Menus draw no more than 60 pictures a second, however fast the screen is.
fn hold_back(mut due: Local<Option<std::time::Instant>>) {
    // A little under a 60th, so that this never waits against a 60 Hz screen.
    let frame = std::time::Duration::from_micros(16_600);
    let now = std::time::Instant::now();
    if let Some(due) = due.filter(|d| *d > now) {
        std::thread::sleep(due - now);
    }
    *due = Some(due.map_or(now, |d| d.max(now)) + frame);
}

fn clock(t: f32) -> String {
    format!("{}:{:02}", t as u32 / 60, t as u32 % 60)
}

/// Where each mission is seen from behind the menus: x, height, z, yaw, pitch. The site sits right of the lettering.
pub const VIEWS: [[f32; 5]; COUNT] = [[-14., 14., 66., 0.0, -0.17], [55., 8., -84., -2.3, -0.1], [-100., 18., 34., -0.3, -0.2], [104., 8., 56., 1.05, -0.16], [-24., 14., -124., -1.75, -0.13], [-19., 15., 46., -0.22, -0.2], [-13., 12., 22., -0.32, -0.16],
    [-6., 11., 92., -0.06, -0.14], [-20., 18., 92., -0.2, -0.17], [30., 17., 74., -0.75, -0.17], [-58., 16., 52., -0.62, -0.17], [-14., 31., 40., -0.3, -0.16]];

/// The same for the checkpoint the waves attack.
pub const CHECKPOINT: [f32; 5] = [-7., 7.5, 41., -0.14, -0.17];

/// Cuts to the highlighted mission's site through black, so the change of light is never seen.
fn cut(time: Res<Time>, dark: Res<Dark>, shaders: Res<ShadersReady>, screen: Res<Screen>, pick: Res<Pick>, mut stage: ResMut<Stage>, mut veil: Single<&mut BackgroundColor, With<Veil>>, mut hold: Local<f32>) {
    // On the way into a mission its place is already chosen.
    if dark.then.is_some() {
        return;
    }
    let want = (*screen == Screen::Missions).then_some(pick.0);
    let dt = time.delta_secs().min(0.05);
    let mut dark = veil.0.alpha();
    if stage.0 != want {
        dark += dt / 0.12;
        if dark >= 1. {
            (stage.0, *hold) = (want, 0.3);
        }
    } else if *hold > 0. {
        *hold -= dt;
    } else if shaders.yes() {
        // A new sky asks for new shaders, and until they are here plants and people are flat shapes.
        dark -= dt / 0.25;
    }
    veil.0 = Color::BLACK.with_alpha(dark.clamp(0., 1.));
}
fn menu_camera(time: Res<Time>, calm: Res<Calm>, screen: Res<Screen>, stage: Res<Stage>, view: Single<(&mut Transform, &mut Projection), With<View>>) {
    let [x, y, z, yaw, pitch] = stage.0.map_or(if *screen == Screen::Waves { CHECKPOINT } else { [7.5, 3.1, 24., 0.42, -0.04] }, |i| VIEWS[i]);
    let drift = if calm.0 || (stage.0.is_none() && *screen != Screen::Waves) { 0. } else { (time.elapsed_secs() * 0.1).sin() * 0.05 };
    let (mut t, mut projection) = view.into_inner();
    *t = Transform::from_xyz(x, y, z).with_rotation(Quat::from_euler(EulerRot::YXZ, yaw + drift, pitch, 0.));
    if let Projection::Perspective(lens) = &mut *projection {
        lens.fov = 60f32.to_radians();
    }
}

fn close_menu(mut commands: Commands, menus: Query<Entity, With<Menu>>, window: Single<Entity, With<Window>>, mut veil: Single<&mut BackgroundColor, With<Veil>>) {
    for menu in &menus {
        commands.entity(menu).despawn();
    }
    commands.entity(*window).insert(CursorIcon::default());
    veil.0 = Color::NONE;
}

fn slice(image: Handle<Image>, border: f32) -> ImageNode {
    ImageNode::new(image).with_mode(NodeImageMode::Sliced(TextureSlicer { border: BorderRect::all(border), ..default() }))
}
/// 9-slice slanted plate as an absolute background child so the parent's padding sits inside the chamfered border.
fn plate_bg(p: &mut ChildSpawnerCommands, image: Handle<Image>) {
    p.spawn((
        Plate,
        Pickable::IGNORE,
        slice(image, 14.),
        Node { position_type: PositionType::Absolute, left: Val::Px(0.), top: Val::Px(0.), width: Val::Percent(100.), height: Val::Percent(100.), ..default() },
    ));
}
/// V2 dark chamfered panel with bold amber corner-cut L-brackets (160×160, 9-slice border 48 px).
fn panel(frame: &Handle<Image>, p: &mut ChildSpawnerCommands, pad_x: f32, pad_y: f32, row_gap: f32, body: impl FnOnce(&mut ChildSpawnerCommands)) {
    p.spawn(Node { flex_direction: FlexDirection::Column, align_items: AlignItems::Start, flex_shrink: 0., padding: UiRect::axes(Val::Px(pad_x.max(28.)), Val::Px(pad_y.max(26.))), row_gap: Val::Px(row_gap), ..default() })
        .with_children(|inner| {
            inner.spawn((Pickable::IGNORE, slice(frame.clone(), 48.), Node { position_type: PositionType::Absolute, left: Val::Px(0.), top: Val::Px(0.), width: Val::Percent(100.), height: Val::Percent(100.), ..default() }));
            body(inner);
        });
}
/// What a screen is built from: its lettering and its buttons, which are numbered as they are added.
struct Sheet<'a> {
    f: &'a Fonts,
    icons: &'a Icons,
    brand: &'a Brand,
    count: usize,
}
impl Sheet<'_> {
    /// Stacked amber falcon over white slanted wordmark (Title screen).
    fn stacked_brand(&self, p: &mut ChildSpawnerCommands) {
        p.spawn(Node { width: Val::Px(404.), flex_direction: FlexDirection::Column, align_items: AlignItems::Center, row_gap: Val::Px(12.), margin: UiRect::bottom(Val::Px(24.)), ..default() }).with_children(|b| {
            b.spawn((ImageNode::new(self.brand.falcon.clone()), Node { width: Val::Px(132.), ..default() }));
            b.spawn((ImageNode::new(self.brand.word.clone()), Node { width: Val::Px(396.), ..default() }));
        });
    }
    /// Compact amber falcon + white slanted wordmark + thin vertical divider + spaced uppercase page name.
    fn header(&self, row: &mut ChildSpawnerCommands, title: &str) {
        row.spawn(Node { align_items: AlignItems::Center, column_gap: Val::Px(14.), ..default() }).with_children(|h| {
            h.spawn((ImageNode::new(self.brand.falcon.clone()), Node { width: Val::Px(38.), ..default() }));
            h.spawn((ImageNode::new(self.brand.small.clone()), Node { width: Val::Px(196.), ..default() }));
            if !title.is_empty() {
                h.spawn((Node { width: Val::Px(1.5), height: Val::Px(28.), margin: UiRect::horizontal(Val::Px(4.)), ..default() }, BackgroundColor(Color::WHITE.with_alpha(0.35))));
                h.spawn(text(self.f, BOLD, 26., Color::WHITE, 5.5, title));
            }
        });
    }
    /// Section heading with a crisp amber accent underline (V2 panel header).
    fn section(&self, p: &mut ChildSpawnerCommands, title: &str, width: f32) {
        p.spawn(Node { width: Val::Px(width), flex_direction: FlexDirection::Column, row_gap: Val::Px(6.), margin: UiRect::bottom(Val::Px(6.)), ..default() }).with_children(|h| {
            h.spawn(text(self.f, BOLD, 18., Color::WHITE, 3., title));
            h.spawn((Node { width: Val::Percent(100.), height: Val::Px(1.5), ..default() }, BackgroundColor(Color::WHITE.with_alpha(0.18)))).with_child((Node { width: Val::Px(72.), height: Val::Px(2.5), ..default() }, BackgroundColor(AMBER)));
        });
    }
    /// Keycap-left | action-right binding row matching V2 Settings & Pause references.
    fn binding(&self, p: &mut ChildSpawnerCommands, label: &str, keys: &str, width: f32, height: f32) {
        p.spawn((
            Node { width: Val::Px(width), height: Val::Px(height), align_items: AlignItems::Center, column_gap: Val::Px(10.), border: UiRect::bottom(Val::Px(1.)), ..default() },
            BorderColor::all(Color::WHITE.with_alpha(0.1)),
        ))
        .with_children(|row| {
            row.spawn(Node { width: Val::Px(116.), align_items: AlignItems::Center, flex_shrink: 0., ..default() }).with_children(|k| self.keycaps(k, keys));
            row.spawn((Node { width: Val::Px(1.), height: Val::Px(14.), ..default() }, BackgroundColor(Color::WHITE.with_alpha(0.22))));
            row.spawn(text(self.f, BOLD, 14., PALE, 1.2, label));
        });
    }
    /// Key cap badges for a binding string like "W A S D", "SHIFT C", or "1 TO 8".
    fn keycaps(&self, row: &mut ChildSpawnerCommands, keys: &str) {
        let caps: Vec<&str> = if keys == "1 TO 8" { vec!["1-8"] } else { keys.split_whitespace().collect() };
        row.spawn(Node { align_items: AlignItems::Center, column_gap: Val::Px(4.), ..default() }).with_children(|g| {
            for cap in caps {
                g.spawn((
                    Node { min_width: Val::Px(26.), height: Val::Px(24.), padding: UiRect::horizontal(Val::Px(6.)), border: UiRect::all(Val::Px(1.)), border_radius: BorderRadius::all(Val::Px(3.)), align_items: AlignItems::Center, justify_content: JustifyContent::Center, ..default() },
                    BackgroundColor(Color::srgba(0.05, 0.08, 0.11, 0.92)),
                    BorderColor::all(Color::WHITE.with_alpha(0.45)),
                ))
                .with_child(text(self.f, BOLD, 13., Color::WHITE, 0.5, cap));
            }
        });
    }
    /// The steps to a mission, with what was chosen at each. Those behind the player lead back.
    fn steps(&mut self, p: &mut ChildSpawnerCommands, at: usize, names: [String; 3]) {
        p.spawn(Node { align_items: AlignItems::Center, column_gap: Val::Px(10.), ..default() }).with_children(|row| {
            for (i, name) in names.into_iter().enumerate() {
                if i > 0 {
                    row.spawn((Node { width: Val::Px(24.), height: Val::Px(1.5), ..default() }, BackgroundColor(if i <= at { AMBER } else { Color::WHITE.with_alpha(0.24) })));
                }
                if i < at {
                    self.button(row, &name, if i == 0 { Choice::ToTitle } else { Choice::AskLevel }, Look::Step);
                } else {
                    row.spawn((Node { height: Val::Px(38.), padding: UiRect::horizontal(Val::Px(10.)), align_items: AlignItems::Center, ..default() }, children![text(self.f, BOLD, 15., if i == at { AMBER } else { DIM }, 2., name)]));
                }
            }
        });
    }
    /// Bold slanted chamfered menu plate with icon, uppercase label, and optional note underneath.
    fn item(&mut self, p: &mut ChildSpawnerCommands, icon: &Handle<Image>, label: &str, note: &str, choice: Choice) {
        let tall = !note.is_empty();
        p.spawn((
            Button,
            Hovered::default(),
            choice,
            Order(self.count, Look::Item),
            Glow(0.),
            Node { width: Val::Px(if tall { 548. } else { 404. }), min_height: Val::Px(if tall { 104. } else { 56. }), padding: UiRect::axes(Val::Px(24.), Val::Px(if tall { 16. } else { 10. })), flex_direction: FlexDirection::Row, align_items: AlignItems::Center, column_gap: Val::Px(if tall { 20. } else { 18. }), ..default() },
            BackgroundGradient::default(),
            BackgroundColor(Color::NONE),
            BorderColor::all(Color::NONE),
        ))
        .with_children(|p| {
            plate_bg(p, self.icons.plate_off.clone());
            let icon_px = if tall { 36. } else { 28. };
            p.spawn((Mark, ImageNode::new(icon.clone()).with_color(Color::WHITE), UiTransform::default(), Node { width: Val::Px(icon_px), height: Val::Px(icon_px), flex_shrink: 0., ..default() }));
            p.spawn(Node { flex_direction: FlexDirection::Column, row_gap: Val::Px(4.), flex_shrink: 1., ..default() }).with_children(|col| {
                col.spawn((Label, text(self.f, BOLD, if tall { 25. } else { 22. }, Color::WHITE, 1.5, label.to_uppercase())));
                if tall {
                    col.spawn((Note, text(self.f, REGULAR, 16., PALE, 0., note)));
                }
            });
        });
        self.count += 1;
    }
    /// What the keys do, as crisp framed key caps at the foot of the page.
    fn hints(&self, p: &mut ChildSpawnerCommands, pad: bool) {
        p.spawn(Node { width: Val::Percent(100.), padding: UiRect::top(Val::Px(12.)), justify_content: JustifyContent::Start, column_gap: Val::Px(28.), ..default() }).with_children(|row| {
            for (key, button, does) in [("ENTER", "A", "SELECT"), ("ESC", "B", "BACK")] {
                row.spawn(Node { align_items: AlignItems::Center, column_gap: Val::Px(10.), ..default() }).with_children(|row| {
                    for (of_pad, name) in [(false, key), (true, button)] {
                        let shown = if of_pad == pad { Display::Flex } else { Display::None };
                        row.spawn((
                            Hint(of_pad),
                            Node { display: shown, min_width: Val::Px(28.), height: Val::Px(26.), padding: UiRect::horizontal(Val::Px(8.)), border: UiRect::all(Val::Px(1.)), border_radius: BorderRadius::all(Val::Px(if of_pad { 13. } else { 3. })), align_items: AlignItems::Center, justify_content: JustifyContent::Center, ..default() },
                            BackgroundColor(Color::srgba(0.05, 0.08, 0.11, 0.88)),
                            BorderColor::all(Color::WHITE.with_alpha(0.45)),
                        ))
                        .with_child(text(self.f, BOLD, 13., Color::WHITE, 0.5, name));
                    }
                    row.spawn(text(self.f, BOLD, 14., DIM, 1.5, does));
                });
            }
        });
    }
    /// The place itself in a corner-cut amber frame, with its name and what is at stake written into the picture.
    fn preview(&self, p: &mut ChildSpawnerCommands, tag: &str, name: &str, line: &str, stars: u32, height: f32) {
        let shade = |a| Color::srgba(0.012, 0.024, 0.035, a);
        p.spawn((Preview, ImageNode::default(), Node { flex_grow: 1., flex_basis: Val::Px(0.), height: Val::Vh(height), flex_direction: FlexDirection::Column, justify_content: JustifyContent::End, overflow: Overflow::clip(), ..default() })).with_children(|p| {
            p.spawn((Node { width: Val::Percent(100.), padding: UiRect::new(Val::Px(22.), Val::Px(22.), Val::Px(64.), Val::Px(16.)), flex_direction: FlexDirection::Column, row_gap: Val::Px(4.), ..default() }, BackgroundGradient(vec![LinearGradient::new(LinearGradient::TO_BOTTOM, vec![ColorStop::percent(shade(0.), 0.), ColorStop::percent(shade(0.75), 48.), ColorStop::percent(shade(0.92), 100.)]).into()]))).with_children(|p| {
                p.spawn(Node { align_items: AlignItems::Center, column_gap: Val::Px(14.), ..default() }).with_children(|row| {
                    row.spawn(text(self.f, BOLD, 15., AMBER, 3., tag));
                    if stars > 0 {
                        self.stars(row, stars, AMBER, DIM);
                    }
                });
                p.spawn(text(self.f, BOLD, 38., Color::WHITE, 1., name));
                p.spawn(text(self.f, REGULAR, 17., PALE, 0., line));
            });
            // Bold amber 4-corner bracket frame overlay.
            p.spawn((Pickable::IGNORE, slice(self.icons.map_frame.clone(), 48.), Node { position_type: PositionType::Absolute, left: Val::Px(0.), top: Val::Px(0.), width: Val::Percent(100.), height: Val::Percent(100.), ..default() }));
        });
    }
    fn tag(&self, p: &mut ChildSpawnerCommands, words: &str, below: f32) {
        p.spawn((text(self.f, BOLD, 16., AMBER, 3., words), Node { margin: UiRect::bottom(Val::Px(below)), ..default() }));
    }
    fn heading(&self, p: &mut ChildSpawnerCommands, words: &str) {
        p.spawn((text(self.f, BOLD, 38., Color::WHITE, 1., words.to_uppercase()), Node { margin: UiRect::bottom(Val::Px(12.)), ..default() }));
    }
    fn body(&self, p: &mut ChildSpawnerCommands, words: &str, below: f32) {
        p.spawn((text(self.f, REGULAR, 17., PALE, 0., words), LineHeight::RelativeToFont(1.45), Node { margin: UiRect::bottom(Val::Px(below)), max_width: Val::Px(520.), ..default() }));
    }
    fn button(&mut self, row: &mut ChildSpawnerCommands, label: &str, choice: Choice, look: Look) {
        let primary = look == Look::Primary;
        let active_tab = look == Look::Tab(true);
        let step = look == Look::Step;
        let (height, size) = if matches!(look, Look::Tab(_) | Look::Step) { (36., 15.) } else { (44., if primary { 18. } else { 16. }) };
        let ink = if primary || active_tab { INK } else if step { PALE } else { Color::WHITE };
        let plate_img = if primary || active_tab { self.icons.plate_on.clone() } else { self.icons.plate_off.clone() };
        row.spawn((
            Button,
            Hovered::default(),
            choice,
            Order(self.count, look),
            Node { min_width: Val::Px(if primary { 196. } else if look == Look::Ghost { 142. } else if matches!(look, Look::Tab(_)) { 112. } else { 0. }), height: Val::Px(height), padding: UiRect::horizontal(Val::Px(if step { 10. } else { 22. })), column_gap: Val::Px(8.), align_items: AlignItems::Center, justify_content: JustifyContent::Center, ..default() },
            BackgroundColor(Color::NONE),
            BorderColor::all(Color::NONE),
        ))
        .with_children(|b| {
            if !step {
                plate_bg(b, plate_img);
            }
            if label == "BACK" {
                b.spawn((ImageNode::new(self.icons.back.clone()).with_color(ink), Node { width: Val::Px(15.), height: Val::Px(15.), ..default() }));
            } else if label == "DEPLOY" {
                b.spawn((ImageNode::new(self.icons.play.clone()).with_color(ink), Node { width: Val::Px(15.), height: Val::Px(15.), ..default() }));
            }
            b.spawn(text(self.f, BOLD, size, ink, 1.5, label));
        });
        self.count += 1;
    }
    /// Side by side: one of them is in force.
    fn tabs(&mut self, row: &mut ChildSpawnerCommands, names: &[&str], now: usize, choice: fn(usize) -> Choice) {
        for (i, name) in names.iter().enumerate() {
            self.button(row, name, choice(i), Look::Tab(i == now));
        }
    }
    fn slider(&mut self, p: &mut ChildSpawnerCommands, icon: &Handle<Image>, label: &str, dial: Dial, settings: &Settings, width: f32) {
        p.spawn((
            Button,
            Hovered::default(),
            RelativeCursorPosition::default(),
            Choice::Slide(dial),
            Order(self.count, Look::Slider),
            Node { width: Val::Px(width), height: Val::Px(56.), padding: UiRect::horizontal(Val::Px(24.)), align_items: AlignItems::Center, column_gap: Val::Px(14.), ..default() },
            BackgroundColor(Color::NONE),
            BorderColor::all(Color::NONE),
        ))
        .with_children(|row| {
            plate_bg(row, self.icons.plate_off.clone());
            row.spawn((ImageNode::new(icon.clone()).with_color(PALE), Node { width: Val::Px(24.), height: Val::Px(24.), flex_shrink: 0., ..default() }));
            row.spawn((text(self.f, BOLD, 16., Color::WHITE, 1.5, label), Node { width: Val::Px(176.), flex_shrink: 0., ..default() }));
            row.spawn((Node { flex_grow: 1., height: Val::Px(7.), border_radius: BorderRadius::all(Val::Px(3.)), ..default() }, BackgroundColor(Color::WHITE.with_alpha(0.24)))).with_children(|track| {
                track.spawn((Filled(dial), Node { width: Val::Percent(settings.share(dial) * 100.), height: Val::Percent(100.), border_radius: BorderRadius::all(Val::Px(3.)), justify_content: JustifyContent::End, align_items: AlignItems::Center, ..default() }, BackgroundColor(AMBER))).with_children(|end| {
                    end.spawn((Node { width: Val::Px(18.), height: Val::Px(18.), border_radius: BorderRadius::MAX, flex_shrink: 0., margin: UiRect::right(Val::Px(-9.)), ..default() }, BackgroundColor(Color::WHITE)));
                });
            });
            row.spawn((
                Node { width: Val::Px(68.), height: Val::Px(32.), border: UiRect::all(Val::Px(1.)), border_radius: BorderRadius::all(Val::Px(3.)), align_items: AlignItems::Center, justify_content: JustifyContent::Center, flex_shrink: 0., ..default() },
                BackgroundColor(Color::srgba(0.04, 0.06, 0.09, 0.92)),
                BorderColor::all(Color::WHITE.with_alpha(0.32)),
            ))
            .with_child((Reading(dial), text(self.f, BOLD, 15., Color::WHITE, 0.5, settings.words(dial))));
        });
        self.count += 1;
    }
    /// The first button is the main one.
    fn buttons(&mut self, p: &mut ChildSpawnerCommands, list: &[(&str, Choice)]) {
        p.spawn(Node { column_gap: Val::Px(12.), ..default() }).with_children(|row| {
            for (i, (label, choice)) in list.iter().enumerate() {
                self.button(row, label, *choice, if i == 0 { Look::Primary } else { Look::Ghost });
            }
        });
    }
    fn stars(&self, p: &mut ChildSpawnerCommands, n: u32, lit: Color, off: Color) {
        p.spawn(Node { column_gap: Val::Px(3.), ..default() }).with_children(|row| {
            for i in 1..=3 {
                let (image, color) = if i <= n { (&self.icons.star, lit) } else { (&self.icons.no_star, off) };
                row.spawn((ImageNode::new(image.clone()).with_color(color), Node { width: Val::Px(16.), height: Val::Px(16.), ..default() }));
            }
        });
    }
    /// A label with its value at the far end, over a hairline.
    fn pair(&self, p: &mut ChildSpawnerCommands, label: &str, width: f32, height: f32, value: impl FnOnce(&mut ChildSpawnerCommands)) {
        p.spawn((
            Node { width: Val::Px(width), height: Val::Px(height), align_items: AlignItems::Center, justify_content: JustifyContent::SpaceBetween, border: UiRect::bottom(Val::Px(1.)), ..default() },
            BorderColor::all(Color::WHITE.with_alpha(0.12)),
        ))
        .with_children(|row| {
            row.spawn(text(self.f, BOLD, 14., PALE, 1.5, label));
            value(row);
        });
    }
    fn missions(&mut self, p: &mut ChildSpawnerCommands, progress: &Progress, picked: usize) {
        p.spawn(Node { flex_direction: FlexDirection::Column, row_gap: Val::Px(3.), ..default() }).with_children(|list| {
            for (i, m) in MISSIONS.iter().enumerate() {
                let on = i == picked;
                let ink = if on { INK } else { Color::WHITE };
                let num_ink = if on { INK } else { AMBER };
                list.spawn((
                    Button,
                    Hovered::default(),
                    Choice::Pick(i),
                    Order(self.count, Look::Row),
                    Node { width: Val::Px(LIST), height: Val::Px(36.), padding: UiRect::horizontal(Val::Px(24.)), align_items: AlignItems::Center, column_gap: Val::Px(10.), ..default() },
                    BorderColor::all(Color::NONE),
                    BackgroundColor(Color::NONE),
                ))
                .with_children(|r| {
                    plate_bg(r, if on { self.icons.plate_on.clone() } else { self.icons.plate_off.clone() });
                    r.spawn((text(self.f, BOLD, 15., num_ink, 2., format!("{:02}", i + 1)), Node { width: Val::Px(28.), ..default() }));
                    r.spawn((text(self.f, BOLD, 15., ink, 1., m.code), Node { flex_grow: 1., ..default() }));
                    if progress.stars[i] > 0 {
                        self.stars(r, progress.stars[i], if on { INK } else { AMBER }, if on { INK.with_alpha(0.35) } else { DIM });
                    } else {
                        r.spawn(text(self.f, BOLD, 12., if on { INK } else { DIM }, 1.5, "AVAILABLE"));
                    }
                });
                self.count += 1;
            }
        });
    }
    /// The part of the valley around the mission, framed with amber corner cuts, player start marker, and numbered objectives.
    fn map(&self, p: &mut ChildSpawnerCommands, mission: usize, survey: &Handle<Image>) {
        let m = &MISSIONS[mission];
        let places: Vec<Vec2> = m.tasks.iter().map(|t| t.at).chain([m.start]).map(Vec2::from).collect();
        let (lo, hi) = places.iter().fold((Vec2::MAX, Vec2::MIN), |(lo, hi), q| (lo.min(*q), hi.max(*q)));
        let half = ((hi - lo).max_element() / 2. + 16.).max(36.);
        let middle = ((lo + hi) / 2.).clamp(Vec2::splat(half - REACH), Vec2::splat(REACH - half));
        let mut image = ImageNode::new(survey.clone());
        let pixels = (REACH * 2. * 3.4).floor() / (REACH * 2.);
        image.rect = Some(Rect::from_center_half_size((middle + REACH) * pixels, Vec2::splat(half * pixels)));
        p.spawn((image, Node { width: Val::Vh(30.), height: Val::Vh(30.), flex_shrink: 0., overflow: Overflow::clip(), ..default() })).with_children(|map| {
            let start = (Vec2::from(m.start) - middle + half) / (half * 2.);
            map.spawn(pin(start)).with_child((ImageNode::new(self.icons.you.clone()).with_color(Color::WHITE), Node { width: Val::Px(14.), height: Val::Px(14.), ..default() }));
            for (i, task) in m.tasks.iter().enumerate().filter(|(i, t)| !m.tasks[..*i].iter().any(|b| b.at == t.at)) {
                let at = (Vec2::from(task.at) - middle + half) / (half * 2.);
                map.spawn(pin(at)).with_children(|c| {
                    c.spawn(pin(Vec2::ZERO)).with_child(diamond(AMBER, 20.));
                    c.spawn(text(self.f, BOLD, 14., INK, 0., (i + 1).to_string()));
                });
            }
            map.spawn((Pickable::IGNORE, slice(self.icons.map_frame.clone(), 48.), Node { position_type: PositionType::Absolute, left: Val::Px(0.), top: Val::Px(0.), width: Val::Percent(100.), height: Val::Percent(100.), ..default() }));
        });
    }
}

/// How wide the list of missions is.
const LIST: f32 = 424.;
/// What each difficulty changes, as `Settings::aim` and `Settings::damage` have it.
const LEVELS: [(&str, &str); 3] = [
    ("Easy", "Enemies are slowest to spot you and hit the least hard."),
    ("Normal", "Enemies see and aim 10% better and hit 15% harder."),
    ("Hard", "Enemies see and aim 25% better and hit 35% harder."),
];
const CONTROLS: [(&str, &str); 24] = [
    ("MOVE", "W A S D"), ("SPRINT", "SHIFT"), ("CROUCH", "C"), ("JUMP", "SPACE"), ("FIRE", "LMB"), ("AIM", "RMB"), ("RELOAD", "R"), ("GRENADE", "G"), ("WEAPONS", "1 TO 8"),
    ("ATTACHMENTS", "N"), ("LIGHT / LASER", "L"), ("SUPPRESSOR", "X"), ("FIRE MODE", "Z"), ("GRENADE TYPE", "H"), ("KNIFE", "V"), ("SLIDE", "SHIFT C"), ("LEAN", "Q F"), ("HOLD BREATH", "SHIFT"),
    ("PAUSE", "ESC"), ("USE", "E"), ("MAP", "M"), ("BINOCULARS", "B"), ("THROW A STONE", "T"), ("DRAG A BODY", "E"),
];

/// Rebuilds the menu whenever the phase, the page or the loading state changes.
fn build_menu(
    mut commands: Commands,
    (fonts, icons, brand, pad): (Res<Fonts>, Res<Icons>, Res<Brand>, Res<Pad>),
    phase: Res<State<Phase>>,
    screen: Res<Screen>,
    way: Res<Way>,
    stage: Res<Stage>,
    survey: Res<Survey>,
    (game, run, saved, progress): (Res<Game>, Res<Run>, Res<Saved>, Res<Progress>),
    pick: Res<Pick>,
    settings: Res<Settings>,
    mut focus: ResMut<Focus>,
    menus: Query<Entity, With<Menu>>,
    mut last: Local<Option<(Screen, Phase, usize, usize)>>,
    splash: Query<(), With<Splash>>,
) {
    // The logo has the screen to itself.
    if !splash.is_empty() {
        return;
    }
    let chosen = (*screen, *phase.get(), settings.level, settings.graphics);
    let tabs_moved = last.is_some_and(|l| l != chosen);
    let new_map = *screen == Screen::Missions && (survey.is_changed() || pick.is_changed());
    if !(menus.is_empty() || phase.is_changed() || screen.is_changed() || way.is_changed() || new_map || tabs_moved) {
        return;
    }
    for menu in &menus {
        commands.entity(menu).despawn();
    }
    let mut s = Sheet { f: &fonts, icons: &icons, brand: &brand, count: 0 };
    let phase = *phase.get();
    // The first page of the menu and of the pause have the name over their list; the others have it in the corner.
    let deep = !(*screen == Screen::Main && phase != Phase::Over);
    // Pages with a frame on the right are dark all over, so that the picture in it is the one bright thing.
    let step = match *screen { Screen::Difficulty => 1, Screen::Missions | Screen::Waves => 2, _ => 0 };
    let dark = |a| Color::srgba(0.012, 0.014, 0.018, a);
    // Many small steps, so that no edge shows where the dark ends; keep the 3D world breathing behind sub-screens.
    let shade = if step > 0 { [0.88, 0.82, 0.74, 0.66, 0.62, 0.60] } else if deep { [0.92, 0.86, 0.76, 0.62, 0.45, 0.28] } else { [0.95, 0.90, 0.76, 0.48, 0.18, 0.] };
    let shade: [(f32, f32); 6] = std::array::from_fn(|i| (shade[i], [0., 18., 32., 46., 62., 80.][i]));
    // The same page drawn again keeps its place.
    let kept = last.replace(chosen).filter(|l| l.0 == chosen.0 && l.1 == chosen.1 && !menus.is_empty()).map(|_| focus.0);
    focus.0 = 0;
    commands
        .spawn((
            Menu,
            Node {
                position_type: PositionType::Absolute,
                width: Val::Percent(100.),
                height: Val::Percent(100.),
                flex_direction: FlexDirection::Column,
                justify_content: JustifyContent::SpaceBetween,
                padding: UiRect::axes(Val::Vw(if deep { 5. } else { 8.4 }), Val::Vh(5.)),
                ..default()
            },
            BackgroundGradient(vec![
                LinearGradient::new(LinearGradient::TO_RIGHT, shade.map(|(a, at)| ColorStop::percent(dark(a), at)).to_vec()).into(),
                LinearGradient::new(LinearGradient::TO_BOTTOM, vec![ColorStop::percent(dark(0.), 64.), ColorStop::percent(dark(0.92), 100.)]).into(),
            ]),
            GlobalZIndex(5),
        ))
        .with_children(|menu| {
            menu.spawn(Node { width: Val::Percent(100.), flex_direction: FlexDirection::Column, row_gap: Val::Px(10.), ..default() }).with_children(|top| {
                let page_title = match (*screen, phase) {
                    (Screen::Main, Phase::Paused) => "PAUSED",
                    (Screen::Main, Phase::Over) => if game.over == Some(true) { "MISSION COMPLETE" } else { "MISSION FAILED" },
                    (Screen::Main, _) => "",
                    (Screen::Settings, _) => "SETTINGS",
                    (Screen::Difficulty, _) => "DIFFICULTY",
                    (Screen::Missions, _) => "MISSION SELECT",
                    (Screen::Waves, _) => "BRIEFING",
                    (Screen::Restart, _) => "RESTART MISSION",
                    (Screen::Quit, _) => "QUIT TO TITLE",
                    (Screen::Exit, _) => "QUIT TO DESKTOP",
                    (Screen::Erase, _) => "NEW GAME",
                };
                top.spawn(Node { width: Val::Percent(100.), min_height: Val::Px(44.), align_items: AlignItems::Center, justify_content: JustifyContent::SpaceBetween, ..default() }).with_children(|row| {
                    if !page_title.is_empty() {
                        s.header(row, page_title);
                    }
                    if step > 0 {
                        let mode = if way.story { "STORY" } else { "WAVE MODE" };
                        s.steps(row, step, [format!("1  {mode}"), if step == 1 { "2  DIFFICULTY".into() } else { format!("2  {}", LEVELS[settings.level].0.to_uppercase()) }, "3  MISSION".into()]);
                    }
                });
                if !page_title.is_empty() {
                    top.spawn((Node { width: Val::Percent(100.), height: Val::Px(1.), ..default() }, BackgroundColor(Color::WHITE.with_alpha(0.18))))
                        .with_child((Node { width: Val::Px(240.), height: Val::Px(2.), ..default() }, BackgroundColor(AMBER)));
                }
            });
            menu.spawn(Node { width: Val::Percent(100.), flex_direction: FlexDirection::Column, align_items: AlignItems::Start, ..default() }).with_children(|p| match (*screen, phase) {
                (Screen::Restart | Screen::Quit, _) => {
                    let again = *screen == Screen::Restart;
                    panel(&icons.frame, p, 28., 24., 10., |p| {
                        s.heading(p, if again { "Restart Mission" } else { "Quit to Title" });
                        s.body(p, if saved.live && !again { "Progress since the last checkpoint will be lost." } else { "Progress in this run will be lost." }, 24.);
                        s.buttons(p, &[if again { ("RESTART", Choice::Deploy) } else { ("QUIT", Choice::ToTitle) }, ("CANCEL", Choice::Cancel)]);
                    });
                    // Nothing is lost by pressing Enter without looking.
                    focus.0 = 1;
                }
                (Screen::Exit, _) => {
                    panel(&icons.frame, p, 28., 24., 12., |p| {
                        s.heading(p, "Quit to Desktop");
                        s.buttons(p, &[("QUIT", Choice::Exit), ("CANCEL", Choice::Cancel)]);
                    });
                }
                (Screen::Erase, _) => {
                    panel(&icons.frame, p, 28., 24., 10., |p| {
                        s.heading(p, "New Game");
                        let done = progress.stars.iter().filter(|s| **s > 0).count();
                        let lost = match (done, saved.at.is_some()) { (0, _) => "your checkpoint".into(), (n, false) => format!("{n} of {COUNT} completed missions"), (n, true) => format!("{n} of {COUNT} completed missions and your checkpoint") };
                        s.body(p, &format!("This erases your story progress: {lost}."), 24.);
                        s.buttons(p, &[("ERASE AND START", Choice::Begin), ("CANCEL", Choice::Cancel)]);
                    });
                    focus.0 = 1;
                }
                (Screen::Settings, _) => {
                    p.spawn(Node { column_gap: Val::Px(28.), margin: UiRect::bottom(Val::Px(16.)), align_items: AlignItems::Stretch, ..default() }).with_children(|both| {
                        let head = |p: &mut ChildSpawnerCommands, words: &str| {
                            p.spawn((text(&fonts, BOLD, 16., Color::WHITE, 3., words), Node { margin: UiRect::top(Val::Px(6.)), ..default() }));
                        };
                        panel(&icons.frame, both, 28., 26., 10., |p| {
                            head(p, "GRAPHICS");
                            p.spawn(Node { width: Val::Px(588.), height: Val::Px(56.), padding: UiRect::horizontal(Val::Px(24.)), align_items: AlignItems::Center, column_gap: Val::Px(14.), ..default() }).with_children(|row| {
                                plate_bg(row, s.icons.plate_off.clone());
                                row.spawn((ImageNode::new(s.icons.monitor.clone()).with_color(PALE), Node { width: Val::Px(24.), height: Val::Px(24.), flex_shrink: 0., ..default() }));
                                row.spawn((text(s.f, BOLD, 16., Color::WHITE, 1.5, "GRAPHICS"), Node { flex_grow: 1., ..default() }));
                                row.spawn(Node { column_gap: Val::Px(8.), ..default() }).with_children(|tabs| s.tabs(tabs, &["LOW", "MEDIUM", "HIGH"], settings.graphics, Choice::Graphics));
                            });
                            s.slider(p, &s.icons.eye, "FIELD OF VIEW", Dial::View, &settings, 588.);
                            head(p, "AUDIO");
                            s.slider(p, &s.icons.speaker, "VOLUME", Dial::Volume, &settings, 588.);
                            s.slider(p, &s.icons.music, "MUSIC", Dial::Music, &settings, 588.);
                            head(p, "GAMEPLAY");
                            p.spawn(Node { width: Val::Px(588.), height: Val::Px(56.), padding: UiRect::horizontal(Val::Px(24.)), align_items: AlignItems::Center, column_gap: Val::Px(14.), ..default() }).with_children(|row| {
                                plate_bg(row, s.icons.plate_off.clone());
                                row.spawn((ImageNode::new(s.icons.shield.clone()).with_color(PALE), Node { width: Val::Px(24.), height: Val::Px(24.), flex_shrink: 0., ..default() }));
                                row.spawn((text(s.f, BOLD, 16., Color::WHITE, 1.5, "DIFFICULTY"), Node { flex_grow: 1., ..default() }));
                                row.spawn(Node { column_gap: Val::Px(8.), ..default() }).with_children(|tabs| s.tabs(tabs, &LEVELS.map(|l| l.0.to_uppercase()).each_ref().map(|l| l.as_str()), settings.level, Choice::SetLevel));
                            });
                        });
                        panel(&icons.frame, both, 28., 26., 8., |p| {
                            s.section(p, "CONTROLS", 588.);
                            s.slider(p, &s.icons.mouse, "MOUSE SENSITIVITY", Dial::Mouse, &settings, 588.);
                            p.spawn(Node { column_gap: Val::Px(24.), ..default() }).with_children(|cols| {
                                for chunk in [&CONTROLS[..12], &CONTROLS[12..]] {
                                    cols.spawn(Node { flex_direction: FlexDirection::Column, ..default() }).with_children(|col| {
                                        for (label, key) in chunk {
                                            s.binding(col, label, key, 282., 29.);
                                        }
                                    });
                                }
                            });
                        });
                    });
                    p.spawn(Node { column_gap: Val::Px(24.), align_items: AlignItems::Center, ..default() }).with_children(|row| {
                        s.button(row, "BACK", Choice::Cancel, Look::Ghost);
                        // The licence of these models asks for these lines.
                        row.spawn(Node { flex_direction: FlexDirection::Column, row_gap: Val::Px(2.), ..default() }).with_children(|lines| {
                            for line in ["Models from sketchfab.com, CC BY 4.0, changed. Jeep: UAZ 001 by hawol.",
                                "M4A1: AR-15 by IVA (dxmhl). Desert Eagle .50AE by drcrazzie.",
                                "AKM by kennethtzh. MP5SD by ecler. M249 by Nortenko Dmytro.",
                                "M1014 by drollShark. M110 by D_U. Tactical Knife by re1monsen.",
                                "People: jeandiz (soldiers), Renderpeople (Eric, Carla, Claudia, Nathan, Sophia, Manuel)."] {
                                lines.spawn(text(s.f, REGULAR, 12., DIM, 0., line));
                            }
                        });
                    });
                }
                (_, Phase::Paused) => {
                    p.spawn(Node { width: Val::Percent(100.), column_gap: Val::Px(40.), align_items: AlignItems::Center, justify_content: JustifyContent::SpaceBetween, ..default() }).with_children(|both| {
                        panel(&icons.frame, both, 28., 26., 10., |p| {
                            s.section(p, "MISSION PAUSED", 404.);
                            s.body(p, &stage.mission().map_or_else(|| waves_brief(game.waves), |m| m.line.into()), 10.);
                            for (icon, label, choice) in [(&s.icons.play, "Resume", Choice::Resume), (&s.icons.restart, "Restart", Choice::AskRestart), (&s.icons.gear, "Settings", Choice::Settings), (&s.icons.exit, "Quit to Title", Choice::AskQuit)] {
                                s.item(p, icon, label, "", choice);
                            }
                        });
                        panel(&icons.frame, both, 28., 26., 6., |p| {
                            s.section(p, "CONTROLS", 588.);
                            let list = &CONTROLS[..if stage.0.is_some() { 24 } else { 19 }];
                            let half = list.len().div_ceil(2);
                            p.spawn(Node { column_gap: Val::Px(24.), ..default() }).with_children(|cols| {
                                for chunk in [&list[..half], &list[half..]] {
                                    cols.spawn(Node { flex_direction: FlexDirection::Column, ..default() }).with_children(|col| {
                                        for (label, key) in chunk {
                                            s.binding(col, label, key, 282., 30.);
                                        }
                                    });
                                }
                            });
                        });
                    });
                }
                (_, Phase::Over) => {
                    let won = game.over == Some(true);
                    let Some(m) = stage.mission() else {
                        panel(&icons.frame, p, 28., 24., 10., |p| {
                            s.tag(p, if won { "OUTPOST SECURED" } else { "OUTPOST LOST" }, 8.);
                            let clear = if won { format!("  •  {}", clock(game.played)) } else { String::new() };
                            s.body(p, &format!("Wave {} / {}  •  {} eliminations{clear}", game.wave, game.waves, game.kills), 24.);
                            s.buttons(p, &[("PLAY AGAIN", Choice::Deploy), ("QUIT TO TITLE", Choice::ToTitle)]);
                        });
                        return;
                    };
                    panel(&icons.frame, p, 28., 24., 8., |p| {
                        s.tag(p, if won { "MISSION COMPLETE" } else { "MISSION FAILED" }, 4.);
                        s.heading(p, m.code);
                        let rows = [("TIME", clock(game.played)), ("KILLS", game.kills.to_string()), ("ACCURACY", format!("{}%", run.accuracy())), ("ALARMS", run.alarms.to_string()), ("OBJECTIVES", format!("{} / {}", run.task, m.tasks.len()))];
                        for (label, value) in rows {
                            s.pair(p, label, 420., 38., |v| {
                                v.spawn(text(s.f, BOLD, 18., Color::WHITE, 1., value));
                            });
                        }
                        if won {
                            s.pair(p, "RATING", 420., 38., |v| s.stars(v, run.rating(m, game.played), AMBER, DIM));
                            p.spawn((text(s.f, REGULAR, 17., PALE, 0., m.outcome), LineHeight::RelativeToFont(1.4), Node { max_width: Val::Px(420.), margin: UiRect::top(Val::Px(8.)), ..default() }));
                        }
                        p.spawn(Node { height: Val::Px(14.), ..default() });
                        let first = if won { ("REPLAY", Choice::Deploy) } else if saved.live { ("RETRY CHECKPOINT", Choice::Retry) } else { ("RESTART MISSION", Choice::Deploy) };
                        let mut list = vec![first];
                        if !won && saved.live {
                            list.push(("RESTART MISSION", Choice::Deploy));
                        }
                        list.extend([("MISSIONS", Choice::Missions), ("QUIT TO TITLE", Choice::ToTitle)]);
                        s.buttons(p, &list);
                    });
                }
                (Screen::Difficulty, _) => {
                    panel(&icons.frame, p, 22., 22., 10., |p| {
                        focus.0 = s.count + settings.level;
                        let icons = [&s.icons.shield, &s.icons.star, &s.icons.target];
                        for (i, (name, note)) in LEVELS.iter().enumerate() {
                            // How many waves come matters only where there are waves.
                            let waves = if way.story { String::new() } else { format!("  {} waves.", [3, 5, 7][i]) };
                            s.item(p, icons[i], name, &format!("{note}{waves}"), Choice::Level(i));
                        }
                    });
                    p.spawn(Node { margin: UiRect::top(Val::Px(14.)), ..default() }).with_children(|p| s.button(p, "BACK", Choice::ToTitle, Look::Ghost));
                }
                (Screen::Missions | Screen::Waves, _) => {
                    let waves = *screen == Screen::Waves;
                    p.spawn(Node { width: Val::Percent(100.), column_gap: Val::Px(28.), align_items: AlignItems::Start, ..default() }).with_children(|both| {
                        panel(&icons.frame, both, 28., 28., 10., |p| {
                            s.section(p, if waves { "OPERATION  /  LAST STAND" } else { "OPERATION SILENT HORIZON" }, if waves { 360. } else { LIST });
                            focus.0 = s.count;
                            if waves {
                                s.body(p, &waves_brief(settings.waves()), 8.);
                                s.pair(p, "LOCATION", 360., 32., |v| { v.spawn(text(s.f, BOLD, 15., Color::WHITE, 1., "Outpost 07")); });
                                s.pair(p, "WAVES", 360., 32., |v| { v.spawn(text(s.f, BOLD, 15., Color::WHITE, 1., format!("{} Waves", settings.waves()))); });
                                s.pair(p, "DIFFICULTY", 360., 32., |v| { v.spawn(text(s.f, BOLD, 15., AMBER, 1., LEVELS[settings.level].0)); });
                            } else {
                                focus.0 += pick.0;
                                s.missions(p, &progress, pick.0);
                            }
                            p.spawn(Node { margin: UiRect::top(Val::Px(14.)), ..default() }).with_children(|p| s.buttons(p, &[("DEPLOY", Choice::Deploy), ("BACK", Choice::ToTitle)]));
                        });
                        both.spawn(Node { flex_grow: 1., flex_basis: Val::Px(0.), flex_direction: FlexDirection::Column, row_gap: Val::Px(18.), ..default() }).with_children(|p| {
                            if waves {
                                p.spawn(Node { width: Val::Percent(100.), ..default() }).with_children(|row| s.preview(row, "OPERATION", "LAST STAND", &format!("{} WAVES", settings.waves()), 0, 56.));
                                return;
                            }
                            let m = &MISSIONS[pick.0];
                            p.spawn(Node { width: Val::Percent(100.), column_gap: Val::Px(16.), ..default() }).with_children(|row| {
                                s.preview(row, &format!("MISSION  {:02}  /  {COUNT}", pick.0 + 1), m.code, m.line, progress.stars[pick.0], 30.);
                                // Until the new place is there the old map would be the wrong one.
                                if survey.0 == Some(pick.0) {
                                    s.map(row, pick.0, &survey.1);
                                } else {
                                    row.spawn((slice(s.icons.frame.clone(), 48.), Node { width: Val::Vh(30.), height: Val::Vh(30.), flex_shrink: 0., ..default() }));
                                }
                            });
                            panel(&icons.frame, p, 22., 18., 8., |panel| {
                                panel.spawn(Node { width: Val::Percent(100.), column_gap: Val::Px(32.), min_height: Val::Px(260.), ..default() }).with_children(|row| {
                                    let column = || Node { flex_grow: 1., flex_basis: Val::Px(0.), flex_direction: FlexDirection::Column, ..default() };
                                    row.spawn(column()).with_children(|p| {
                                        p.spawn((text(s.f, REGULAR, 16., PALE, 0., m.brief), LineHeight::RelativeToFont(1.38), Node { margin: UiRect::bottom(Val::Px(10.)), ..default() }));
                                        for (label, value) in m.facts {
                                            p.spawn(Node { min_height: Val::Px(24.), column_gap: Val::Px(12.), ..default() }).with_children(|row| {
                                                row.spawn((text(s.f, BOLD, 14., DIM, 2., *label), Node { width: Val::Px(136.), flex_shrink: 0., ..default() }));
                                                row.spawn((text(s.f, REGULAR, 15., Color::WHITE, 0., *value), Node { flex_shrink: 1., ..default() }));
                                            });
                                        }
                                    });
                                    row.spawn(column()).with_children(|p| {
                                        s.section(p, "OBJECTIVES", 280.);
                                        for (i, task) in m.tasks.iter().enumerate() {
                                            p.spawn(Node { min_height: Val::Px(22.), align_items: AlignItems::Center, column_gap: Val::Px(10.), ..default() }).with_children(|row| {
                                                row.spawn((text(s.f, BOLD, 14., AMBER, 0., (i + 1).to_string()), Node { width: Val::Px(22.), flex_shrink: 0., ..default() }));
                                                row.spawn(text(s.f, BOLD, 14., Color::WHITE, 0.5, task.text));
                                            });
                                        }
                                    });
                                });
                            });
                        });
                    });
                }
                (Screen::Main, _) => {
                    s.stacked_brand(p);
                    let mut entries: Vec<(&Handle<Image>, &str, Choice)> = if saved.next(&progress).is_some() { vec![(&s.icons.play, "Continue", Choice::Continue)] } else { vec![] };
                    entries.extend([
                        (&s.icons.hex, "New Game", Choice::NewGame),
                        (&s.icons.compass, "Mission Select", Choice::Missions),
                        (&s.icons.target, "Wave Mode", Choice::Waves),
                        (&s.icons.gear, "Settings", Choice::Settings),
                        (&s.icons.exit, "Quit to Desktop", Choice::AskExit),
                    ]);
                    p.spawn(Node { flex_direction: FlexDirection::Column, row_gap: Val::Px(10.), ..default() }).with_children(|rail| {
                        for (icon, label, choice) in entries {
                            s.item(rail, icon, label, "", choice);
                        }
                    });
                }
            });
            s.hints(menu, pad.0);
        });
    if let Some(kept) = kept {
        focus.0 = kept.min(s.count - 1);
    }
}
fn waves_brief(waves: u32) -> String {
    let count = match waves { 3 => "three", 7 => "seven", _ => "five" };
    format!("Defend the airfield checkpoint against {count} enemy waves.\nUse cover to recover health between firefights.")
}

/// Sliders follow the mouse for as long as its button is down, even when it slips off them, and the arrow keys.
fn use_sliders(
    mouse: Res<ButtonInput<MouseButton>>,
    keys: Res<ButtonInput<KeyCode>>,
    focus: Res<Focus>,
    mut settings: ResMut<Settings>,
    sliders: Query<(&Choice, &Order, &Hovered, &RelativeCursorPosition, &ComputedNode)>,
    mut words: Query<(&Reading, &mut Text)>,
    mut fills: Query<(&Filled, &mut Node)>,
    mut held: Local<Option<usize>>,
) {
    if !mouse.pressed(MouseButton::Left) {
        *held = None;
    }
    let mut next = settings.clone();
    for (choice, order, hovered, cursor, node) in &sliders {
        let Choice::Slide(dial) = *choice else { continue };
        if hovered.get() && mouse.just_pressed(MouseButton::Left) {
            *held = Some(order.0);
        }
        if let (true, Some(at)) = (*held == Some(order.0), cursor.normalized) {
            // The track sits between the icon+label on the left (252 px) and the readout box on the right (106 px).
            let w = (node.size().x * node.inverse_scale_factor()).max(380.);
            next.slide(dial, ((at.x + 0.5) * w - 252.) / (w - 358.));
        }
        if focus.0 == order.0 {
            next.nudge(dial, keys.just_pressed(KeyCode::ArrowRight) as i32 as f32 - keys.just_pressed(KeyCode::ArrowLeft) as i32 as f32);
        }
    }
    if *settings != next {
        *settings = next;
        for (Reading(dial), mut t) in &mut words {
            t.0 = settings.words(*dial);
        }
        for (Filled(dial), mut node) in &mut fills {
            node.width = Val::Percent(settings.share(*dial) * 100.);
        }
    }
}

/// The highlighted entry fills solid amber with dark ink; neighbours stay dark translucent; hints match input device.
fn light_items(
    time: Res<Time<Real>>,
    calm: Res<Calm>,
    focus: Res<Focus>,
    pad: Res<Pad>,
    icons: Res<Icons>,
    mut items: Query<(&Order, &Children, &mut Glow)>,
    mut plates: Query<&mut ImageNode, (With<Plate>, Without<Mark>)>,
    mut marks: Query<&mut ImageNode, (With<Mark>, Without<Plate>)>,
    children_q: Query<&Children>,
    mut labels: Query<&mut TextColor, (With<Label>, Without<Note>)>,
    mut notes: Query<&mut TextColor, (With<Note>, Without<Label>)>,
    mut hints: Query<(&Hint, &mut Node)>,
) {
    for (order, parts, mut glow) in &mut items {
        let want = (order.0 == focus.0) as u8 as f32;
        if glow.0 == want && !glow.is_added() {
            continue;
        }
        let step = if calm.0 { 1. } else { time.delta_secs().min(0.05) / 0.12 };
        glow.0 += (want - glow.0).clamp(-step, step);
        let on = smoothstep(glow.0, 0., 1.);
        let target = if want > 0. { &icons.plate_on } else { &icons.plate_off };
        for part in parts {
            if let Ok(mut plate) = plates.get_mut(*part) {
                if plate.image != *target {
                    plate.image = target.clone();
                }
                plate.color = Color::WHITE;
            }
            if let Ok(mut mark) = marks.get_mut(*part) {
                mark.color = Color::WHITE.mix(&INK, on);
            }
            if let Ok(kids) = children_q.get(*part) {
                for kid in kids {
                    if let Ok(mut ink) = labels.get_mut(*kid) {
                        ink.0 = Color::WHITE.mix(&INK, on);
                    }
                    if let Ok(mut ink) = notes.get_mut(*kid) {
                        ink.0 = PALE.mix(&INK, on);
                    }
                }
            }
        }
    }
    if pad.is_changed() {
        for (hint, mut node) in &mut hints {
            node.display = if hint.0 == pad.0 { Display::Flex } else { Display::None };
        }
    }
}

/// Keeps the frame showing what the camera sees, cut to the frame's own shape and dark while the place changes.
fn frame_preview(picture: Single<&ImageNode, (With<crate::Picture>, Without<Preview>)>, images: Res<Assets<Image>>, veil: Single<&BackgroundColor, With<Veil>>, mut frames: Query<(&ComputedNode, &mut ImageNode), With<Preview>>) {
    let Some(size) = images.get(&picture.image).map(|i| i.size_f32()) else { return };
    for (node, mut frame) in &mut frames {
        let want = node.size();
        if want.min_element() < 1. {
            continue;
        }
        frame.image = picture.image.clone();
        frame.rect = Some(Rect::from_center_size(size / 2., want * (size / want).min_element()));
        frame.color = Color::WHITE.mix(&Color::BLACK, veil.0.alpha());
    }
}

/// The falcon comes in, the name slides out beside it, and a line fills while the game loads.
fn open_splash(mut commands: Commands, brand: Res<Brand>) {
    let clear = |image: &Handle<Image>| ImageNode::new(image.clone()).with_color(Color::NONE);
    commands.spawn((Splash, Node { align_items: AlignItems::Center, justify_content: JustifyContent::Center, row_gap: Val::Vh(9.), ..whole() }, BackgroundColor(Color::srgb(0.008, 0.009, 0.012)), GlobalZIndex(10))).with_children(|p| {
        p.spawn(Node { align_items: AlignItems::Center, column_gap: Val::Vw(3.), ..default() }).with_children(|row| {
            row.spawn((Entrance(0.4, 40.), clear(&brand.falcon), UiTransform::default(), Node { width: Val::Vw(14.6), ..default() }));
            // The name is cut off at its left edge, so it seems to come out from behind the falcon.
            row.spawn(Node { overflow: Overflow::clip(), ..default() }).with_child((Entrance(0.95, 100.), clear(&brand.word), UiTransform::default(), Node { width: Val::Vw(46.), ..default() }));
        });
        p.spawn((Entrance(1.7, 0.), Node { width: Val::Vw(24.), height: Val::Px(2.), ..default() }, BackgroundColor(Color::NONE))).with_child((Loaded, Node { width: Val::Percent(0.), height: Val::Percent(100.), ..default() }, BackgroundColor(Color::NONE)));
    });
}
fn play_splash(calm: Res<Calm>, shown: f32, parts: &mut Query<(&Entrance, Option<&mut ImageNode>, Option<&mut UiTransform>, Option<&mut BackgroundColor>), (Without<Curtain>, Without<Loaded>)>) {
    for (Entrance(from, left), image, place, back) in parts {
        let t = ((shown - from) / 0.8).clamp(0., 1.);
        // Fast at first, then settling.
        let on = 1. - (1. - t).powi(4);
        if let Some(mut image) = image {
            image.color = Color::WHITE.with_alpha(if *left < 100. || calm.0 { on } else { (t > 0.) as u8 as f32 });
        }
        if let (Some(mut place), false) = (place, calm.0) {
            place.translation.x = Val::Percent(-left * (1. - on));
        }
        if let (Some(mut back), true) = (back, *left == 0.) {
            back.0 = Color::WHITE.with_alpha(0.18 * on);
        }
    }
}
/// Setting up the whole world takes a second or two in which nothing moves, so it waits until the logo stands still.
pub fn world_may_come(probe: Option<Res<Probe>>, dark: Res<Dark>) -> bool {
    !menus_open(probe) || dark.shown > 1.9
}
/// The logo stays until everything is here, and long enough to be seen.
fn draw_curtain(mut commands: Commands, time: Res<Time<Real>>, loading: Res<Loading>, mut dark: ResMut<Dark>, mut curtain: Single<&mut BackgroundColor, With<Curtain>>, splash: Query<Entity, With<Splash>>, mut bar: Query<(&mut Node, &mut BackgroundColor), (With<Loaded>, Without<Curtain>)>, mut parts: Query<(&Entrance, Option<&mut ImageNode>, Option<&mut UiTransform>, Option<&mut BackgroundColor>), (Without<Curtain>, Without<Loaded>)>, calm: Res<Calm>, probe: Option<Res<Probe>>) {
    if !menus_open(probe) {
        curtain.0 = Color::NONE;
        return;
    }
    let dt = time.delta_secs().min(0.05);
    for (mut node, mut fill) in &mut bar {
        fill.0 = AMBER.with_alpha(smoothstep(dark.shown, 1.7, 2.5));
        let Val::Percent(now) = node.width else { continue };
        node.width = Val::Percent(now + (loading.1 * 100. - now).max(0.) * (dt * 6.).min(1.));
    }
    if let Ok(e) = splash.single() {
        dark.shown += dt;
        play_splash(calm, dark.shown, &mut parts);
        if dark.closing && dark.now >= 1. {
            commands.entity(e).despawn();
            dark.closing = false;
        } else if loading.0 && dark.shown > 3.6 {
            dark.closing = true;
        }
    } else if dark.closing && dark.now >= 1. && dark.then.is_none() {
        dark.closing = false;
    }
    dark.now = (dark.now + if dark.closing { dt / 0.35 } else { -dt / 0.6 }).clamp(0., 1.);
    curtain.0 = Color::BLACK.with_alpha(dark.now);
}

fn use_menu(
    mut commands: Commands,
    mouse: Res<ButtonInput<MouseButton>>,
    keys: Res<ButtonInput<KeyCode>>,
    window: Single<Entity, With<Window>>,
    mut focus: ResMut<Focus>,
    (mut screen, mut way, mut pick): (ResMut<Screen>, ResMut<Way>, ResMut<Pick>),
    phase: Res<State<Phase>>,
    mut next: ResMut<NextState<Phase>>,
    mut exit: MessageWriter<AppExit>,
    mut buttons: Query<(&Choice, &Order, &Hovered, &mut BackgroundColor, &mut BorderColor, Option<&Children>)>,
    mut plates: Query<&mut ImageNode, With<Plate>>,
    field: Query<Entity, Field>,
    (mut stage, mut saved, run, mut progress, mut settings, nav): (ResMut<Stage>, ResMut<Saved>, Res<Run>, ResMut<Progress>, ResMut<Settings>, Res<Nav>),
    (mut by_keyboard, mut carried_on): (Local<bool>, Local<bool>),
    (mut dark, shaders, time): (ResMut<Dark>, Res<ShadersReady>, Res<Time<Real>>),
    mut pointer: MessageReader<CursorMoved>,
) {
    // A page can appear under a mouse that lies still; only a moving one points at something.
    let moved = pointer.read().count() > 0;
    let count = buttons.iter().len();
    if count == 0 {
        return;
    }
    // Left and right belong to a slider while it has the focus.
    let on_slider = buttons.iter().any(|b| b.1.0 == focus.0 && b.1.1 == Look::Slider);
    let step = |a: &[KeyCode]| a.iter().any(|k| keys.just_pressed(*k) && !(on_slider && matches!(k, KeyCode::ArrowLeft | KeyCode::ArrowRight)));
    let back = keys.any_pressed([KeyCode::ShiftLeft, KeyCode::ShiftRight]) && keys.just_pressed(KeyCode::Tab);
    if back || step(&[KeyCode::ArrowLeft, KeyCode::ArrowUp]) {
        (focus.0, *by_keyboard) = ((focus.0 + count - 1) % count, true);
    } else if step(&[KeyCode::Tab, KeyCode::ArrowRight, KeyCode::ArrowDown]) {
        (focus.0, *by_keyboard) = ((focus.0 + 1) % count, true);
    }
    let enter = step(&[KeyCode::Enter, KeyCode::NumpadEnter, KeyCode::Space]);
    let mut chosen = None;
    if crate::live::wanted() && !*carried_on {
        // After a refresh the game goes straight back to where the player was.
        *carried_on = true;
        chosen = saved.at.is_some().then_some(Choice::Continue);
    }
    let mut hovered = false;
    for (choice, order, hover, mut fill, mut edge, kids) in &mut buttons {
        let over = hover.get();
        hovered |= over;
        if over && moved && focus.0 != order.0 {
            (focus.0, *by_keyboard) = (order.0, false);
        }
        let focused = focus.0 == order.0;
        if (over && mouse.just_released(MouseButton::Left)) || (focused && enter) {
            chosen = Some(*choice);
        }
        if let (Choice::Pick(i), true, true) = (choice, focused, *by_keyboard) {
            pick.set_if_neq(Pick(*i));
        }
        if order.1 != Look::Item {
            if let Some(kids) = kids {
                for kid in kids {
                    if let Ok(mut plate) = plates.get_mut(*kid) {
                        plate.color = match order.1 {
                            Look::Primary if over || focused => Color::srgb(1.1, 1.1, 1.1),
                            Look::Tab(true) => Color::WHITE,
                            Look::Row if *choice == Choice::Pick(pick.0) => Color::WHITE,
                            Look::Slider | Look::Ghost | Look::Tab(false) | Look::Row if over || focused => Color::srgb(1.35, 1.35, 1.35),
                            _ => Color::WHITE,
                        };
                    }
                }
            }
        }
        fill.0 = match order.1 {
            Look::Step if over || focused => Color::WHITE.with_alpha(0.1),
            _ => Color::NONE,
        };
        *edge = BorderColor::all(if focused && *by_keyboard && order.1 == Look::Step { AMBER } else { Color::NONE });
    }
    commands.entity(*window).insert(CursorIcon::System(if hovered { SystemCursorIcon::Pointer } else { SystemCursorIcon::Default }));
    if keys.just_pressed(KeyCode::Escape) {
        chosen = match *screen {
            Screen::Main => match phase.get() {
                Phase::Title => Some(Choice::AskExit),
                Phase::Paused => Some(Choice::Resume),
                _ => chosen,
            },
            Screen::Restart | Screen::Quit | Screen::Settings | Screen::Exit | Screen::Erase => Some(Choice::Cancel),
            Screen::Difficulty | Screen::Missions | Screen::Waves => Some(Choice::ToTitle),
        };
    }
    // Enter on the mission that is already picked starts it.
    if chosen == Some(Choice::Pick(pick.0)) && enter {
        chosen = Some(Choice::Deploy);
    }
    // The screen goes black first; what follows happens behind it.
    if dark.closing {
        chosen = None;
        if let Some(then) = dark.then.filter(|_| dark.now >= 1.) {
            let to = match (then, *screen) {
                (Choice::Continue, _) => saved.next(&progress).map(|n| n.0),
                (Choice::Begin, _) => Some(0),
                (_, Screen::Missions) => Some(pick.0),
                (_, Screen::Waves) => None,
                _ => stage.0,
            };
            if stage.0 != to {
                (stage.0, dark.wait) = (to, 0.3);
                return;
            }
            // A new place asks for new shaders; it is seen only when they are here.
            dark.wait -= time.delta_secs();
            if dark.wait > 0. || (!shaders.yes() && dark.wait > -8.) {
                return;
            }
            (dark.closing, dark.then) = (false, None);
            chosen = Some(then);
        }
    } else if let Some(way_in @ (Choice::Deploy | Choice::Continue | Choice::Begin)) = chosen {
        (dark.closing, dark.then, dark.wait) = (true, Some(way_in), 0.);
        chosen = None;
    }
    let after_level = |way: &Way| if way.story { Screen::Missions } else { Screen::Waves };
    let mut leave = |to: Phase| {
        if *phase.get() != to {
            next.set(to);
        }
    };
    match chosen {
        Some(Choice::Continue) => {
            if let Some((i, checkpoint)) = saved.next(&progress) {
                restart(&mut commands, &field);
                stage.set_if_neq(Stage(Some(i)));
                saved.live = false;
                if checkpoint {
                    resume(&mut commands, &mut saved, &nav);
                }
                *screen = Screen::Main;
                leave(if checkpoint { Phase::Playing } else { Phase::Intro });
            }
        }
        Some(Choice::NewGame) => {
            *way = Way { story: true, fresh: Some(settings.level) };
            *screen = Screen::Difficulty;
        }
        Some(Choice::Begin) => {
            if let Some(level) = way.fresh.take() {
                (settings.level, settings.asked) = (level, true);
            }
            forget(&mut progress, &mut saved);
            restart(&mut commands, &field);
            *screen = Screen::Main;
            leave(Phase::Intro);
        }
        Some(Choice::Waves) => {
            *way = Way { story: false, fresh: None };
            // Asked once and then remembered; the step at the top of the page leads back to it.
            *screen = if settings.asked { Screen::Waves } else { Screen::Difficulty };
        }
        Some(Choice::AskExit) => *screen = Screen::Exit,
        Some(Choice::AskLevel) => *screen = Screen::Difficulty,
        Some(Choice::Level(i)) if way.fresh.is_some() => {
            way.fresh = Some(i);
            if progress.any() || saved.at.is_some() {
                *screen = Screen::Erase;
            } else {
                (dark.closing, dark.then, dark.wait) = (true, Some(Choice::Begin), 0.);
            }
        }
        Some(Choice::Level(i)) => {
            (settings.level, settings.asked) = (i, true);
            *screen = after_level(&way);
        }
        Some(Choice::SetLevel(i)) if settings.level != i => settings.level = i,
        Some(Choice::Graphics(i)) if settings.graphics != i => settings.graphics = i,
        Some(Choice::Settings) => *screen = Screen::Settings,
        Some(Choice::Deploy) => {
            restart(&mut commands, &field);
            // The checkpoint of before stays for Continue until this mission reaches one.
            saved.live = false;
            *screen = Screen::Main;
            leave(Phase::Intro);
        }
        Some(Choice::Missions) => {
            restart(&mut commands, &field);
            (*way, pick.0) = (Way { story: true, fresh: None }, progress.done().min(COUNT - 1));
            *screen = if settings.asked { Screen::Missions } else { Screen::Difficulty };
            leave(Phase::Title);
        }
        Some(Choice::Pick(i)) => {
            pick.set_if_neq(Pick(i));
        }
        Some(Choice::Retry) => {
            for e in &field {
                commands.entity(e).try_despawn();
            }
            restore(&mut commands, &saved, &run);
            leave(Phase::Playing);
        }
        Some(Choice::Resume) => leave(Phase::Playing),
        Some(Choice::AskRestart) => *screen = Screen::Restart,
        Some(Choice::AskQuit) => *screen = Screen::Quit,
        Some(Choice::Cancel) => *screen = Screen::Main,
        Some(Choice::ToTitle) => {
            restart(&mut commands, &field);
            *screen = Screen::Main;
            leave(Phase::Title);
        }
        Some(Choice::Exit) => {
            exit.write(AppExit::Success);
        }
        _ => {}
    }
}

fn whole() -> Node {
    Node { width: Val::Percent(100.), height: Val::Percent(100.), ..place(Val::Px(0.), Val::Auto, Val::Px(0.), Val::Auto) }
}
fn open_intro(mut commands: Commands, f: Res<Fonts>, stage: Res<Stage>) {
    let (auto, side) = (Val::Auto, Val::Vw(5.));
    commands.spawn((Titles, Pickable::IGNORE, whole(), GlobalZIndex(5))).with_children(|p| {
        for top in [true, false] {
            let (a, b) = if top { (Val::Px(0.), auto) } else { (auto, Val::Px(0.)) };
            p.spawn((Bar, Node { width: Val::Percent(100.), height: Val::Vh(10.), ..place(Val::Px(0.), auto, a, b) }, BackgroundColor(Color::BLACK)));
        }
        let (tag, name) = stage.0.map_or(("OPERATION".into(), "LAST STAND"), |i| (format!("MISSION  {:02}  /  {COUNT}", i + 1), MISSIONS[i].code));
        // The gold print needs something dark behind it over bright sand.
        p.spawn((Bar, Node { width: Val::Percent(100.), height: Val::Vh(44.), ..place(Val::Px(0.), auto, auto, Val::Px(0.)) }, BackgroundGradient(vec![LinearGradient::new(LinearGradient::TO_BOTTOM, vec![ColorStop::percent(Color::srgba(0.01, 0.02, 0.03, 0.), 0.), ColorStop::percent(Color::srgba(0.01, 0.02, 0.03, 0.8), 76.)]).into()])));
        let mut show = |from, to, tag: String, words: &str, size| {
            p.spawn((Between(from, to), Node { row_gap: Val::Px(8.), padding: UiRect::left(Val::Px(20.)), border: UiRect::left(Val::Px(4.)), ..place(side, auto, auto, Val::Vh(16.)) }, BorderColor::all(AMBER))).with_children(|c| {
                c.spawn(text(&f, BOLD, 18., AMBER, 3., tag));
                c.spawn(text(&f, BOLD, size, Color::WHITE, 1., words));
            });
        };
        show(0.5, SHOTS[0], tag, name, 72.);
        if let Some(m) = stage.mission() {
            show(SHOTS[0], SHOTS[1], format!("01 / {:02}", m.tasks.len()), m.tasks[0].text, 40.);
        }
        p.spawn((Bar, Node { justify_content: JustifyContent::Center, height: Val::Vh(10.), ..place(auto, side, auto, Val::Px(0.)) })).with_child(text(&f, BOLD, 16., DIM, 2., "ANY KEY TO SKIP"));
    });
}
/// What became of everyone, from the story's own ending.
const NEWS: [&str; 7] = [
    "The international investigation into Directorate Seven becomes public.", "Colonel Hale faces trial.", "Black Meridian loses its leadership and begins breaking apart.", "Farah returns to Karsovia to help rebuild her community.",
    "Elena testifies before an international inquiry.", "Noah returns to active service.", "Tanya resigns from Directorate Seven.",
];
fn open_outro(mut commands: Commands, assets: Res<AssetServer>, f: Res<Fonts>, stage: Res<Stage>, brand: Res<Brand>) {
    let Some(m) = stage.mission() else { return };
    commands.spawn((Titles, whole(), GlobalZIndex(3))).with_children(|p| {
        for top in [true, false] {
            let (a, b) = if top { (Val::Px(0.), Val::Auto) } else { (Val::Auto, Val::Px(0.)) };
            p.spawn((Node { width: Val::Percent(100.), height: Val::Vh(10.), ..place(Val::Px(0.), Val::Auto, a, b) }, BackgroundColor(Color::BLACK)));
        }
        p.spawn(place(Val::Vw(5.), Val::Auto, Val::Auto, Val::Vh(4.))).with_child(text(&f, BOLD, 17., AMBER, 3., m.code));
        if crate::story::passage_ends(&stage) {
            p.spawn((Ending, whole(), BackgroundColor(Color::BLACK)));
        }
        if stage.0 == Some(COUNT - 1) {
            let middle = || Node { flex_direction: FlexDirection::Column, align_items: AlignItems::Center, justify_content: JustifyContent::Center, row_gap: Val::Px(20.), ..whole() };
            // The black that comes and goes between the scenes, and what is written on it.
            p.spawn((Ending, whole(), BackgroundColor(Color::NONE)));
            p.spawn(Node { row_gap: Val::Px(18.), ..place(Val::Vw(14.), Val::Auto, Val::Vh(26.), Val::Auto) }).with_children(|c| {
                c.spawn((Between(CLOSING[0] + 1.4, CLOSING[1] - 0.8), text(&f, BOLD, 18., AMBER, 3., "THREE MONTHS LATER")));
                for (i, line) in NEWS.iter().enumerate() {
                    c.spawn((Between(CLOSING[0] + 2.6 + i as f32 * 1.8, CLOSING[1] - 0.8), text(&f, REGULAR, 24., Color::WHITE, 0., *line)));
                }
            });
            p.spawn((Between(CLOSING[4] + 0.8, CLOSING[5] - 0.6), middle())).with_children(|c| {
                c.spawn((ImageNode::new(brand.word.clone()), Node { width: Val::Vw(30.), ..default() }));
                c.spawn(text(&f, BOLD, 18., PALE, 3., "EVERY WAR LEAVES A TRAIL"));
            });
            // The monitor in the dark room.
            p.spawn((Between(CLOSING[5] + 0.2, CLOSING[6] - 0.4), middle())).with_child((ImageNode { rect: Some(Rect::new(512., 320., 1024., 640.)), ..ImageNode::new(assets.load("textures/terminal.png")).with_color(Color::WHITE.with_alpha(0.2)) }, Node { width: Val::Vw(54.), ..default() }));
            p.spawn(Node { row_gap: Val::Px(12.), ..place(Val::Vw(27.), Val::Auto, Val::Vh(39.), Val::Auto) }).with_children(|c| {
                for (i, line) in ["HORIZON RECOVERY NODE", "ARCHIVE STATUS — RESTORED", "PROJECT NIGHTFALL — AUTHORISED"].into_iter().enumerate() {
                    c.spawn((Between(CLOSING[5] + 0.6 + i as f32 * 1.2, CLOSING[6] - 0.7), text(&f, BOLD, 22., if i == 2 { AMBER } else { PALE }, 2., line)));
                }
            });
        }
    });
}
fn run_titles(scene: Option<Res<Scene>>, phase: Res<State<Phase>>, stage: Res<Stage>, mut veil: Single<&mut BackgroundColor, With<Veil>>, mut bars: Query<&mut Node, With<Bar>>, mut words: Query<(&Between, &mut Visibility)>, mut ending: Query<&mut BackgroundColor, (With<Ending>, Without<Veil>)>) {
    let Some(t) = scene.map(|s| s.0) else { return };
    if *phase.get() != Phase::Intro {
        // Black for the news, open for the cemetery, and black again from the title on.
        let shut = smoothstep(t, CLOSING[0] - 1.2, CLOSING[0]) * (1. - smoothstep(t, CLOSING[1], CLOSING[1] + 1.4)) + smoothstep(t, CLOSING[4] - 1.4, CLOSING[4]);
        let shut = if crate::story::passage_ends(&stage) { crate::story::passage::dark(t) } else { shut };
        ending.iter_mut().for_each(|mut black| black.0 = Color::BLACK.with_alpha(shut));
        for (Between(from, to), mut v) in &mut words {
            *v = if (*from..*to).contains(&t) { Visibility::Inherited } else { Visibility::Hidden };
        }
        return;
    }
    // A short dip to black between two pictures.
    let cuts = &SHOTS[..1 + stage.0.is_some() as usize];
    veil.0 = Color::BLACK.with_alpha(cuts.iter().map(|c| 1. - smoothstep((t - c).abs(), 0.05, 0.3)).fold(0., f32::max));
    let end = intro(&stage);
    for mut bar in &mut bars {
        // The shade under the lettering is as tall as it needs to be and leaves with the bars.
        let full = if matches!(bar.height, Val::Vh(h) if h > 10.) && t < end - 0.9 { 44. } else { 10. };
        bar.height = Val::Vh(full * (1. - smoothstep(t, end - 0.9, end - 0.1)));
    }
    for (Between(from, to), mut v) in &mut words {
        *v = if (*from..*to).contains(&t) { Visibility::Inherited } else { Visibility::Hidden };
    }
}
fn close_titles(mut commands: Commands, titles: Query<Entity, With<Titles>>) {
    for e in &titles {
        commands.entity(e).despawn();
    }
}
