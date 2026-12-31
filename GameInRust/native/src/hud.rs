//! On-screen display while playing.
use crate::{
    chart::{self, Icons, REACH, picture},
    game::{GUNS, Game, Phase, Player, View, bearing},
    nav::Nav,
    soldier::{Alert, Role, Soldier},
    machines::{Eye, Kind, Machine},
    story::{Run, Stage},
    places::elevation,
    world::ease,
};
use bevy::{
    prelude::*,
    text::{FontSource, LetterSpacing},
};

pub const GOLD: Color = Color::srgb(1., 0.745, 0.208);
pub const INK: Color = Color::srgb(0.067, 0.098, 0.11);
pub const TOMATO: Color = Color::srgb(1., 0.388, 0.278);
const RADAR: usize = 192;

/// Bundled Rajdhani faces (SIL OFL 1.1, in assets/fonts) shared by menus and HUD.
#[derive(Resource, Clone)]
pub struct Fonts {
    pub bold: Handle<Font>,
    pub italic: Handle<Font>,
    pub title: Handle<Font>,
    /// Medium weight for menu body copy and notes.
    pub slim: Handle<Font>,
}
/// The colour of the falcon.
pub const AMBER: Color = Color::srgb(1., 0.639, 0.02);

#[derive(Component)]
struct HudRoot;
#[derive(Component, Clone, Copy, PartialEq)]
enum Label {
    Health,
    Wave,
    Count,
    Grenades,
    Gun,
    Ammo,
    Reserve,
    Banner,
    BannerLine,
    Note,
    Hit,
    Step,
    Objective,
    Distance,
    Key,
    Prompt,
    MarkerRange,
    Range,
}
/// Shown only on missions.
#[derive(Component)]
struct Orders;
#[derive(Component)]
struct PromptBox;
#[derive(Component)]
struct Marker;
#[derive(Component)]
struct Notice(usize);
#[derive(Component)]
struct Glass;
#[derive(Component)]
struct GlassMask;
#[derive(Component)]
struct MapSheet;
#[derive(Component)]
struct MapPins;
/// The map of the valley for the mission it was drawn for.
#[derive(Resource, Default)]
pub struct Survey(pub Option<usize>, pub Handle<Image>);
/// Whether guards can see the player well: an open eye in the light, a crossed one in the dark.
#[derive(Component)]
struct Exposure;
#[derive(Component)]
struct HealthBar;
#[derive(Component)]
struct AmmoTick(u32);
#[derive(Component)]
struct Tick(Vec2);
#[derive(Component)]
struct Dot;
#[derive(Component)]
struct HoloRing;
#[derive(Component)]
struct HurtMark(usize);
#[derive(Component)]
struct Wash;
/// White over everything after a flash grenade.
#[derive(Component)]
struct Glare;
#[derive(Resource)]
struct Radar(Handle<Image>);

pub struct HudPlugin;
impl Plugin for HudPlugin {
    fn build(&self, app: &mut App) {
        app.init_resource::<Survey>()
            .add_systems(PreStartup, (load_fonts, chart::draw_icons))
            .add_systems(Startup, build_hud)
            .add_systems(Update, (fit_screen, draw_survey.run_if(resource_changed::<Stage>)))
            .add_systems(OnEnter(Phase::Playing), show_hud)
            .add_systems(OnExit(Phase::Playing), hide_hud)
            .add_systems(Update, (update_text, show_exposure, update_marks, update_orders, draw_radar, pin_map).after(crate::game::place_camera).run_if(in_state(Phase::Playing)));
    }
}

/// Everything on screen is sized for a height of 864 and grows or shrinks with the window.
fn fit_screen(window: Single<&Window>, mut scale: ResMut<UiScale>) {
    let fit = (window.height() / 864.).clamp(0.6, 3.);
    if (scale.0 - fit).abs() > 0.001 {
        scale.0 = fit;
    }
}
fn draw_survey(stage: Res<Stage>, mut survey: ResMut<Survey>, mut images: ResMut<Assets<Image>>, mut sheet: Single<&mut ImageNode, With<MapSheet>>) {
    if stage.0.is_some() && survey.0 != stage.0 {
        *survey = Survey(stage.0, images.add(chart::survey(&Nav::new(stage.0))));
        sheet.image = survey.1.clone();
    }
}

fn load_fonts(mut commands: Commands, mut fonts: ResMut<Assets<Font>>) {
    let bold = fonts.add(Font::from_bytes(include_bytes!("../assets/fonts/Rajdhani-Bold.ttf").to_vec()));
    let slim = fonts.add(Font::from_bytes(include_bytes!("../assets/fonts/Rajdhani-Medium.ttf").to_vec()));
    commands.insert_resource(Fonts { italic: bold.clone(), title: bold.clone(), bold, slim });
}

pub fn text(font: &Handle<Font>, size: f32, color: Color, spacing: f32, words: impl Into<String>) -> impl Bundle {
    (
        Text::new(words),
        TextFont { font: FontSource::Handle(font.clone()), font_size: FontSize::Px((size * 1.18).round()), ..default() },
        TextColor(color),
        LetterSpacing::Px(spacing * 0.75),
        TextShadow { offset: Vec2::new(1., 2.), color: if color == INK { Color::NONE } else { Color::srgba(0.03, 0.05, 0.06, 0.85) } },
    )
}

pub fn place(left: Val, right: Val, top: Val, bottom: Val) -> Node {
    Node { position_type: PositionType::Absolute, left, right, top, bottom, flex_direction: FlexDirection::Column, ..default() }
}

/// Lifts small print to stand on the same line as the large figure beside it.
fn small() -> Node {
    Node { margin: UiRect::bottom(Val::Px(8.)), ..default() }
}

fn build_hud(mut commands: Commands, fonts: Res<Fonts>, icons: Res<Icons>, mut images: ResMut<Assets<Image>>) {
    let f = fonts.into_inner();
    let radar = images.add(picture(RADAR, RADAR, vec![0; RADAR * RADAR * 4]));
    commands.insert_resource(Radar(radar.clone()));
    let (auto, white) = (Val::Auto, Color::WHITE);
    commands
        .spawn((HudRoot, Node { width: Val::Percent(100.), height: Val::Percent(100.), ..default() }, Visibility::Hidden))
        .with_children(|hud| {
            hud.spawn((Glare, Node { position_type: PositionType::Absolute, width: Val::Percent(100.), height: Val::Percent(100.), ..default() }, BackgroundColor(Color::NONE)));
            hud.spawn((Wash, Node { position_type: PositionType::Absolute, width: Val::Percent(100.), height: Val::Percent(100.), ..default() }, BackgroundGradient::default()));
            hud.spawn((ImageNode::new(radar), Node { width: Val::Vh(17.), height: Val::Vh(17.), ..place(Val::Percent(3.), auto, Val::Percent(4.), auto) }));

            hud.spawn((Node { align_items: AlignItems::End, row_gap: Val::Px(6.), padding: UiRect::axes(Val::Px(16.), Val::Px(12.)), ..place(auto, Val::Percent(3.), Val::Percent(4.), auto) }, BackgroundColor(Color::srgba_u8(0x0b, 0x12, 0x18, 0xd8)))).with_children(|p| {
                p.spawn((Label::Wave, text(&f.bold, 13., GOLD, 2., "")));
                p.spawn((Label::Count, text(&f.bold, 12., white, 2., "")));
            });
            hud.spawn(place(Val::Percent(4.), auto, auto, Val::Percent(6.))).with_children(|p| {
                p.spawn(Node { align_items: AlignItems::End, column_gap: Val::Px(8.), ..default() }).with_children(|row| {
                    row.spawn((Label::Health, text(&f.italic, 38., white, 0., "")));
                    row.spawn((text(&f.bold, 12., white, 2., "HP"), small()));
                    row.spawn((Exposure, ImageNode::new(icons.eye.clone()), Visibility::Hidden, Node { width: Val::Px(22.), height: Val::Px(22.), margin: UiRect::new(Val::Px(12.), Val::ZERO, Val::ZERO, Val::Px(6.)), ..default() }));
                });
                p.spawn((Node { width: Val::Px(180.), height: Val::Px(6.), margin: UiRect::top(Val::Px(4.)), ..default() }, BackgroundColor(Color::srgba(1., 1., 1., 0.27))))
                    .with_child((HealthBar, Node { height: Val::Percent(100.), ..default() }, BackgroundColor(white)));
            });
            hud.spawn(Node { align_items: AlignItems::End, ..place(auto, Val::Percent(4.), auto, Val::Percent(6.)) }).with_children(|p| {
                p.spawn((Label::Grenades, text(&f.bold, 12., white, 2., ""), Node { margin: UiRect::bottom(Val::Px(6.)), ..default() }));
                p.spawn((Label::Gun, text(&f.bold, 12., white, 2., "")));
                p.spawn(Node { align_items: AlignItems::End, column_gap: Val::Px(8.), ..default() }).with_children(|row| {
                    row.spawn((Label::Ammo, text(&f.italic, 38., white, 0., "")));
                    row.spawn((Label::Reserve, text(&f.bold, 12., white, 2., ""), small()));
                });
                p.spawn(Node { width: Val::Px(180.), height: Val::Px(8.), column_gap: Val::Px(2.5), margin: UiRect::top(Val::Px(6.)), ..default() }).with_children(|row| {
                    for i in 0..30 {
                        row.spawn((AmmoTick(i), Node { flex_grow: 1., height: Val::Percent(100.), ..default() }, BackgroundColor(white)));
                    }
                });
            });
            let whole = || Node { width: Val::Percent(100.), height: Val::Percent(100.), align_items: AlignItems::Center, justify_content: JustifyContent::Center, ..place(Val::Px(0.), auto, Val::Px(0.), auto) };
            for i in 0..4 {
                hud.spawn((Notice(i), Orders, whole(), UiTransform::default())).with_child((ImageNode::new(icons.arc.clone()), Node { width: Val::Px(260.), height: Val::Px(260.), ..default() }));
            }
            hud.spawn((Glass, whole(), Visibility::Hidden)).with_children(|p| {
                p.spawn((GlassMask, ImageNode::default(), Node { width: Val::Percent(100.), height: Val::Percent(100.), ..place(Val::Px(0.), auto, Val::Px(0.), auto) }));
                p.spawn((Node { width: Val::Vh(32.), height: Val::Px(1.), position_type: PositionType::Absolute, ..default() }, BackgroundColor(white.with_alpha(0.7))));
                p.spawn((Node { width: Val::Px(1.), height: Val::Vh(18.), position_type: PositionType::Absolute, ..default() }, BackgroundColor(white.with_alpha(0.7))));
                p.spawn((Label::Range, text(&f.bold, 14., GOLD, 2., ""), Node { position_type: PositionType::Absolute, top: Val::Percent(66.), ..default() }));
            });
            let middle = |top| Node { width: Val::Percent(100.), align_items: AlignItems::Center, ..place(Val::Px(0.), auto, Val::Percent(top), auto) };
            hud.spawn(middle(13.)).with_children(|p| {
                p.spawn((Label::Banner, text(&f.title, 34., white, 1.3, "")));
                p.spawn((Label::BannerLine, text(&f.bold, 13., GOLD, 3., "")));
            });
            hud.spawn(middle(65.)).with_child((Label::Note, text(&f.bold, 12., white, 2., "")));
            hud.spawn((Orders, middle(5.))).with_child((
                Node { column_gap: Val::Px(16.), padding: UiRect::axes(Val::Px(16.), Val::Px(12.)), ..default() },
                BackgroundColor(Color::srgba(0.027, 0.067, 0.094, 0.65)),
                Children::spawn((
                    Spawn((Label::Step, text(&f.bold, 13., GOLD, 2., ""))),
                    Spawn((Label::Objective, text(&f.bold, 13., white, 2., ""))),
                    Spawn((Label::Distance, text(&f.bold, 13., Color::srgb_u8(0xcf, 0xd6, 0xda), 2., ""))),
                )),
            ));
            hud.spawn((Orders, middle(72.))).with_child((
                PromptBox,
                Node { column_gap: Val::Px(12.), padding: UiRect::axes(Val::Px(12.), Val::Px(8.)), align_items: AlignItems::Center, ..default() },
                BackgroundColor(Color::srgba(0.027, 0.067, 0.094, 0.65)),
                Children::spawn((
                    Spawn((
                        Node { min_width: Val::Px(26.), height: Val::Px(26.), padding: UiRect::horizontal(Val::Px(5.)), align_items: AlignItems::Center, justify_content: JustifyContent::Center, ..default() },
                        BackgroundColor(GOLD),
                        Children::spawn_one((Label::Key, text(&f.bold, 13., INK, 0., ""))),
                    )),
                    Spawn((Label::Prompt, text(&f.bold, 13., white, 2., ""))),
                )),
            ));
            hud.spawn((Marker, Orders, Node { width: Val::Px(80.), margin: UiRect { left: Val::Px(-40.), top: Val::Px(-8.), ..default() }, align_items: AlignItems::Center, row_gap: Val::Px(8.), ..place(Val::Percent(50.), auto, Val::Percent(50.), auto) }, UiTransform::default())).with_children(|p| {
                p.spawn((Node { width: Val::Px(14.), height: Val::Px(14.), border: UiRect::all(Val::Px(2.)), ..default() }, BorderColor::all(GOLD), BackgroundColor(GOLD.with_alpha(0.25)), Outline::new(Val::Px(1.), Val::ZERO, Color::srgba(0., 0., 0., 0.5)), UiTransform::from_rotation(Rot2::degrees(45.))));
                p.spawn((Label::MarkerRange, text(&f.bold, 12., GOLD, 1., "")));
            });
            let centre = |w: f32, h: f32| Node {
                width: Val::Px(w),
                height: Val::Px(h),
                margin: UiRect { left: Val::Px(-w / 2.), top: Val::Px(-h / 2.), ..default() },
                ..place(Val::Percent(50.), auto, Val::Percent(50.), auto)
            };
            for side in [Vec2::X, Vec2::NEG_X, Vec2::Y, Vec2::NEG_Y] {
                let (w, h) = if side.x != 0. { (7., 2.) } else { (2., 7.) };
                hud.spawn((Tick(side), centre(w, h), UiTransform::default(), BackgroundColor(Color::srgba(1., 1., 1., 0.9)), Outline::new(Val::Px(1.), Val::ZERO, Color::srgba(0., 0., 0., 0.35))));
            }
            let sight_red = Color::srgb_u8(0xff, 0x34, 0x20);
            let sight_edge = Color::srgba(0., 0., 0., 0.82);
            hud.spawn((Dot, Node { border_radius: BorderRadius::MAX, ..centre(5., 5.) }, BackgroundColor(white), Outline::new(Val::Px(1.2), Val::ZERO, sight_edge)));
            hud.spawn((
                HoloRing,
                Visibility::Hidden,
                Node { border: UiRect::all(Val::Px(2.)), border_radius: BorderRadius::MAX, ..centre(38., 38.) },
                BorderColor::all(sight_red),
                Outline::new(Val::Px(1.2), Val::ZERO, sight_edge),
            ))
            .with_children(|ring| {
                for (l, t, w, h) in [(16., -5., 2., 5.), (16., 34., 2., 5.), (-5., 16., 5., 2.), (34., 16., 5., 2.)] {
                    ring.spawn((
                        Node { width: Val::Px(w), height: Val::Px(h), ..place(Val::Px(l), auto, Val::Px(t), auto) },
                        BackgroundColor(sight_red),
                        Outline::new(Val::Px(1.), Val::ZERO, sight_edge),
                    ));
                }
            });
            hud.spawn(Node { width: Val::Percent(100.), height: Val::Percent(100.), align_items: AlignItems::Center, justify_content: JustifyContent::Center, ..place(Val::Px(0.), auto, Val::Px(0.), auto) })
                .with_child((Label::Hit, text(&f.bold, 34., white, 0., "")));
            for i in 0..3 {
                hud.spawn((
                    HurtMark(i),
                    Node { border: UiRect::top(Val::Px(4.)), border_radius: BorderRadius::top(Val::Percent(50.)), ..centre(110., 26.) },
                    BorderColor::all(Color::NONE),
                    UiTransform::default(),
                ));
            }
            hud.spawn((MapSheet, ImageNode::default(), GlobalZIndex(2), Visibility::Hidden, Outline::new(Val::Px(1.), Val::ZERO, white.with_alpha(0.25)), Node { width: Val::Vh(80.), height: Val::Vh(80.), margin: UiRect { left: Val::Vh(-40.), ..default() }, ..place(Val::Percent(50.), auto, Val::Vh(7.), auto) }))
                .with_children(|p| {
                    p.spawn((MapPins, Node { width: Val::Percent(100.), height: Val::Percent(100.), ..place(Val::Px(0.), auto, Val::Px(0.), auto) }));
                    p.spawn(Node { flex_direction: FlexDirection::Row, column_gap: Val::Px(24.), align_items: AlignItems::Center, ..place(Val::Px(0.), auto, auto, Val::Px(-36.)) }).with_children(|row| {
                        let mut entry = |mark: &dyn Fn(&mut ChildSpawnerCommands), words: &str| {
                            row.spawn(Node { column_gap: Val::Px(12.), align_items: AlignItems::Center, ..default() }).with_children(|e| {
                                mark(e);
                                e.spawn(text(&f.bold, 12., white, 2., words));
                            });
                        };
                        entry(&|e| { e.spawn(diamond(GOLD, 12.)); }, "OBJECTIVE");
                        entry(&|e| { e.spawn(dot(SEEN)); }, "GUARD SEEN");
                        entry(&|e| { e.spawn((ImageNode::new(icons.you.clone()).with_color(GOLD), Node { width: Val::Px(14.), height: Val::Px(14.), ..default() })); }, "YOU");
                    });
                });
        });
}

const SEEN: Color = Color::srgb(1., 0.6, 0.48);
pub fn diamond(color: Color, size: f32) -> impl Bundle {
    (Node { width: Val::Px(size), height: Val::Px(size), flex_shrink: 0., ..default() }, BackgroundColor(color), Outline::new(Val::Px(1.5), Val::ZERO, INK), UiTransform::from_rotation(Rot2::degrees(45.)))
}
fn dot(color: Color) -> impl Bundle {
    (Node { width: Val::Px(10.), height: Val::Px(10.), border_radius: BorderRadius::MAX, ..default() }, BackgroundColor(color), Outline::new(Val::Px(1.), Val::ZERO, INK))
}
/// A box of no size at a place on a map, so that whatever is inside sits centred on it.
pub fn pin(share: Vec2) -> Node {
    Node { width: Val::ZERO, height: Val::ZERO, align_items: AlignItems::Center, justify_content: JustifyContent::Center, ..place(Val::Percent(share.x * 100.), Val::Auto, Val::Percent(share.y * 100.), Val::Auto) }
}

/// Redraws the marks on the open map a few times a second.
fn pin_map(mut commands: Commands, time: Res<Time>, run: Res<Run>, stage: Res<Stage>, p: Res<Player>, icons: Res<Icons>, soldiers: Query<(&Soldier, &GlobalTransform)>, pins: Single<Entity, With<MapPins>>, mut wait: Local<f32>) {
    *wait -= time.delta_secs();
    let Some(m) = stage.mission().filter(|_| run.map && *wait <= 0.) else { return };
    *wait = 0.1;
    let share = |q: Vec2| (q + REACH) / (REACH * 2.);
    commands.entity(*pins).despawn_children().with_children(|map| {
        for (i, task) in m.tasks.iter().enumerate() {
            let at = if i == run.task { run.mark } else { task.at.into() };
            map.spawn(pin(share(at))).with_child(diamond(if i < run.task { Color::WHITE.with_alpha(0.4) } else { GOLD }, 12.));
        }
        for (s, place) in &soldiers {
            let color = match &s.role {
                Role::Guard(g) if g.spotted && s.alive() => if g.alert == Alert::Fight { Color::srgb(1., 0.33, 0.2) } else { SEEN },
                Role::Friend(_) => Color::srgb(0.49, 1., 0.42),
                _ => continue,
            };
            map.spawn(pin(share(place.translation().xz()))).with_child(dot(color));
        }
        map.spawn(pin(share(p.at.xz()))).with_child((ImageNode::new(icons.you.clone()).with_color(GOLD), Node { width: Val::Px(24.), height: Val::Px(24.), flex_shrink: 0., ..default() }, UiTransform::from_rotation(Rot2::radians(-p.yaw))));
    });
}

/// The objective marker, who is noticing the player, the binoculars and the map.
fn update_orders(
    run: Res<Run>,
    stage: Res<Stage>,
    p: Res<Player>,
    window: Single<&Window>,
    scale: Res<UiScale>,
    view: Single<(&Transform, &Projection), With<View>>,
    (soldiers, eyes): (Query<(&Soldier, &GlobalTransform)>, Query<&Eye>),
    mut images: ResMut<Assets<Image>>,
    mut mask: Single<&mut ImageNode, (With<GlassMask>, Without<MapSheet>)>,
    mut shown: ParamSet<(
        Query<&mut Visibility, With<Orders>>,
        Single<&mut Visibility, With<PromptBox>>,
        Single<(&mut Visibility, &mut UiTransform), With<Marker>>,
        Single<&mut Visibility, With<Glass>>,
        Single<&mut Visibility, With<MapSheet>>,
        Query<(&Notice, &mut UiTransform, &mut Visibility, &Children)>,
    )>,
    mut tints: Query<&mut ImageNode, (Without<GlassMask>, Without<MapSheet>)>,
    mut masked: Local<(bool,)>,
) {
    let show = |yes: bool| if yes { Visibility::Inherited } else { Visibility::Hidden };
    let mission = stage.mission();
    for mut v in &mut shown.p0() {
        *v = show(mission.is_some() && !run.map);
    }
    // The binoculars and the rifle scope share one overlay with different windows.
    let scoped = p.scoped() && !run.binos && !run.map;
    **shown.p3() = show(run.binos || scoped);
    **shown.p4() = show(run.map);
    let aspect = window.width() / window.height().max(1.);
    if (run.binos || scoped) && (masked.0 != scoped || images.get(&mask.image).is_none_or(|i| (i.size().x as f32 / i.size().y as f32 - aspect).abs() > 0.01)) {
        mask.image = images.add(chart::binoculars(aspect, if scoped { 0. } else { 0.15 }, if scoped { 0.43 } else { 0.3 }));
        masked.0 = scoped;
    }
    let Some(m) = mission else { return };
    let task = m.tasks.get(run.task);
    **shown.p1() = show(run.prompt.is_some() && !run.map);
    let half = Vec2::new(window.width(), window.height()) / 2. / scale.0;
    if task.is_some() {
        let (eye, Projection::Perspective(lens)) = *view else { return };
        let v = eye.to_matrix().inverse().transform_point3(Vec3::new(run.mark.x, elevation(run.mark.x, run.mark.y) + 1.8, run.mark.y));
        let high = (lens.fov / 2.).tan() * v.z.abs().max(0.05);
        let mut at = Vec2::new(v.x / (high * aspect), -v.y / high);
        let edge = (at.x.abs() / 0.92).max(at.y.abs() / 0.85);
        // Beside or behind the player it waits at the edge of the screen on that side.
        if v.z > 0. || edge > 1. {
            at /= edge.max(1e-6);
        }
        // It floats above the crosshair and below the objective's own strip, and goes once the player is there.
        let there = run.prompt.is_some() || p.at.xz().distance(run.mark) < 4.;
        let mut marker = shown.p2();
        *marker.0 = show(!run.map && !run.binos && !there);
        marker.1.translation = Val2::px(at.x * half.x, (at.y * half.y - 34.).max(-0.74 * half.y));
    }
    let mut noticing: Vec<(f32, Vec3)> = soldiers
        .iter()
        .filter_map(|(s, place)| match &s.role {
            Role::Guard(g) if s.alive() && g.alert != Alert::Fight => Some((if g.alert == Alert::Search { g.awareness.max(0.5) } else { g.awareness }, place.translation())),
            _ => None,
        })
        .chain(eyes.iter().filter(|e| !e.dead).map(|e| (e.aware, e.at)))
        .filter(|n| n.0 > 0.04)
        .collect();
    noticing.sort_by(|a, b| b.0.total_cmp(&a.0));
    // Several guards on one side share a single arc, the surest one's.
    let mut sides: Vec<f32> = vec![];
    noticing.retain(|n| {
        let side = bearing(&p, n.1);
        let new = sides.iter().all(|s| Vec2::from_angle(*s).dot(Vec2::from_angle(side)) < 0.86);
        if new {
            sides.push(side);
        }
        new
    });
    for (notice, mut t, mut v, children) in &mut shown.p5() {
        let Some((sure, from)) = noticing.get(notice.0).filter(|_| !run.map && !run.binos) else {
            *v = Visibility::Hidden;
            continue;
        };
        *v = Visibility::Inherited;
        t.rotation = Rot2::radians(bearing(&p, *from));
        if let Ok(mut arc) = tints.get_mut(children[0]) {
            arc.color = Color::WHITE.mix(&GOLD, (sure * 2.).min(1.)).mix(&TOMATO, (sure * 2. - 1.).max(0.)).with_alpha(0.35 + 0.65 * sure);
        }
    }
}

fn show_hud(mut hud: Single<&mut Visibility, With<HudRoot>>) {
    **hud = if crate::calibrate::wanted() { Visibility::Hidden } else { Visibility::Inherited };
}
fn hide_hud(mut hud: Single<&mut Visibility, With<HudRoot>>) {
    **hud = Visibility::Hidden;
}

/// How far the player's line of sight reaches before it meets the ground or something solid.
pub fn sight_range(p: &Player, nav: &Nav) -> Option<f32> {
    let dir = Quat::from_euler(EulerRot::YXZ, p.yaw, p.pitch, 0.) * Vec3::NEG_Z;
    let ground = (1..320).map(|t| t as f32).find(|t| {
        let q = p.eye() + dir * *t;
        q.y < elevation(q.x, q.z)
    });
    let far = nav.wall_distance(p.eye(), dir, 320.).min(ground.unwrap_or(320.));
    (far < 319.).then_some(far)
}

/// "PRESS E TO DRIVE" is drawn as the key E beside DRIVE.
fn key_and_action(prompt: &str) -> (&str, &str) {
    let Some((key, action)) = prompt.strip_prefix("PRESS ").and_then(|p| p.split_once(' ')) else { return ("", prompt) };
    (key, action.strip_prefix("TO ").or(action.strip_prefix("FOR A ")).unwrap_or(action))
}
fn count(n: usize, what: &str) -> String {
    format!("{n} {what}{}", if n == 1 { "" } else { "S" })
}

fn update_text(p: Res<Player>, game: Res<Game>, stage: Res<Stage>, run: Res<Run>, nav: Res<Nav>, time: Res<Time>, mut full: Local<f32>, mut labels: Query<(&Label, &mut Text, &mut TextColor, &mut TextShadow)>, mut bar: Single<(&mut Node, &mut BackgroundColor), With<HealthBar>>) {
    let gun = &GUNS[p.slot];
    // White when healthy, orange when hurt, red when close to death.
    let tone = if p.health < 31. { TOMATO } else if p.health < 61. { Color::srgb_u8(0xff, 0x9f, 0x1a) } else { Color::WHITE };
    *full += (p.health - *full) * ease(12., time.delta_secs());
    bar.0.width = Val::Percent(*full);
    bar.1.0 = tone;
    let left = game.banner.2;
    let banner = (left * 3.).min((2.2 - left) * 6.).clamp(0., 1.);
    let task = stage.mission().and_then(|m| m.tasks.get(run.task));
    let prompt = run.prompt.map_or(("", ""), key_and_action);
    let metres = || task.map(|_| format!("{} M", p.at.xz().distance(run.mark).round())).unwrap_or_default();
    for (label, mut text, mut color, mut shadow) in &mut labels {
        let words = match label {
            Label::Health => (p.health.ceil() as u32).to_string(),
            Label::Wave if let Some(m) = stage.mission() => m.code.into(),
            Label::Count if stage.0.is_some() => {
                let state = if !run.power { "ALARM CUT" } else if run.alarm { "ALARM" } else { "ALARM ARMED" };
                format!("{state}  ·  {}{}", count(game.kills as usize, "KILL"), if p.crouch > 0.5 { "  ·  CROUCHED" } else { "" })
            }
            Label::Step => stage.mission().map(|m| format!("{:02} / {:02}", run.task + 1, m.tasks.len())).unwrap_or_default(),
            Label::Objective => task.map(|t| t.text.into()).unwrap_or_default(),
            Label::Key => prompt.0.into(),
            Label::Prompt => prompt.1.into(),
            Label::Distance if let Some(s) = task.and_then(|t| t.goal.stand()) => format!("   {} S", (s - run.hold.0).max(0.).ceil()),
            Label::Distance => String::new(),
            Label::MarkerRange => metres(),
            Label::Range if run.binos => sight_range(&p, &nav).map_or("---".into(), |d| format!("{} M", d.round())),
            Label::Range => String::new(),
            Label::Wave => format!("WAVE {:02} / {:02}", game.wave.max(1), game.waves),
            Label::Count => format!("{}  ·  {}{}", count(game.alive as usize, "HOSTILE"), count(game.kills as usize, "KILL"), if p.crouch > 0.5 { "  ·  CROUCHED" } else { "" }),
            Label::Grenades => format!("{} {}", ["GRENADES", "SMOKE", "FLASH"][p.held], p.pouch()),
            Label::Gun => format!("{}{}", gun.label, if p.fits[p.slot][crate::attach::MUZZLE] == 1 { "  SUPPRESSED" } else if p.single[p.slot] { "  SINGLE" } else { "" }),
            Label::Ammo => p.ammo[p.slot].to_string(),
            Label::Reserve => format!("/ {}", p.reserve[p.slot]),
            Label::Banner => game.banner.0.clone(),
            Label::BannerLine => game.banner.1.clone(),
            Label::Note if p.reload > 0. => "RELOADING".into(),
            Label::Note if p.scoped() && !p.steady && !p.driving.is_some() => "HOLD SHIFT TO STEADY".into(),
            Label::Note if run.toast.1 > 0. => run.toast.0.clone(),
            Label::Note if stage.0.is_none() && game.next_wave > 0. && game.wave > 0 => format!("WAVE {} IN {}", game.wave + 1, game.next_wave.ceil()),
            Label::Note if p.ammo[p.slot] == 0 => "PRESS R TO RELOAD".into(),
            Label::Note => String::new(),
            Label::Hit => if p.hit.0 > 0. { "×".into() } else { String::new() },
        };
        let shade = match label {
            Label::Health => tone,
            Label::Banner => Color::srgba(1., 1., 1., banner),
            Label::BannerLine => GOLD.with_alpha(banner),
            Label::Hit => p.hit.1.with_alpha((p.hit.0 / 0.07).clamp(0., 1.)),
            Label::Count => if run.alarm { TOMATO } else { Color::WHITE },
            _ => color.0,
        };
        // Only real changes, so the engine does not lay out every label on every frame.
        if text.0 != words {
            text.0 = words;
        }
        if color.0 != shade {
            color.0 = shade;
            if shade != INK {
                shadow.color.set_alpha(0.85 * shade.alpha());
            }
        }
    }
}

fn show_exposure(p: Res<Player>, icons: Res<Icons>, mut eye: Single<(&mut ImageNode, &mut Visibility), With<Exposure>>) {
    let seen = p.lit > 0.45;
    eye.0.image = if seen { icons.eye.clone() } else { icons.no_eye.clone() };
    eye.0.color = if seen { Color::WHITE } else { Color::WHITE.with_alpha(0.55) };
    *eye.1 = if p.night { Visibility::Inherited } else { Visibility::Hidden };
}
fn update_marks(
    p: Res<Player>,
    game: Res<Game>,
    run: Res<Run>,
    window: Single<&Window>,
    scale: Res<UiScale>,
    mut ticks: Query<(&Tick, &mut UiTransform, &mut Visibility), (Without<HurtMark>, Without<HoloRing>)>,
    mut dot: Single<(&mut BackgroundColor, &mut Outline), (With<Dot>, Without<AmmoTick>, Without<Glare>)>,
    mut ring: Single<&mut Visibility, (With<HoloRing>, Without<Tick>)>,
    mut rounds: Query<(&AmmoTick, &mut Node, &mut BackgroundColor), (Without<Dot>, Without<Glare>)>,
    mut marks: Query<(&HurtMark, &mut UiTransform, &mut BorderColor)>,
    mut wash: Single<&mut BackgroundGradient, With<Wash>>,
    (mut glare, calm): (Single<&mut BackgroundColor, (With<Glare>, Without<Dot>, Without<AmmoTick>)>, Res<crate::menus::Calm>),
) {
    // Grey and faint for those who asked their computer for less motion.
    let white = (p.dazzle * 1.5).min(1.);
    glare.0 = if calm.0 { Color::srgba(0.6, 0.6, 0.6, white * 0.5) } else { Color::srgba(1., 1., 1., white * 0.96) };
    // As wide as shots may stray, at a field of view near the usual one.
    let open = 3. + p.spread() * 650. + p.recoil * 4. + p.sprint * 8.;
    let aimed = p.aim > 0.8 || p.shown > 0.3 || p.driving.is_some();
    for (tick, mut t, mut shown) in &mut ticks {
        t.translation = Val2::px(tick.0.x * (open + 3.5), tick.0.y * (open + 3.5));
        *shown = if aimed || run.binos || run.map { Visibility::Hidden } else { Visibility::Inherited };
    }
    let show_sight = !(run.binos || run.map || p.scoped() || p.shown > 0.3 || p.driving.is_some());
    let (dot_color, dot_edge) = if !show_sight {
        (Color::NONE, Color::NONE)
    } else if aimed {
        (Color::srgb_u8(0xff, 0x34, 0x20), Color::srgba(0., 0., 0., 0.85))
    } else {
        (Color::WHITE, Color::srgba(0., 0., 0., 0.45))
    };
    (dot.0.0, dot.1.color) = (dot_color, dot_edge);
    **ring = if show_sight && aimed && p.fits[p.slot][crate::attach::OPTIC] == 2 { Visibility::Inherited } else { Visibility::Hidden };
    let (ammo, capacity) = (p.ammo[p.slot], p.capacity(p.slot));
    // A big box shows one mark for several rounds.
    let shown = capacity.min(30);
    for (tick, mut node, mut color) in &mut rounds {
        let display = if tick.0 < shown { Display::Flex } else { Display::None };
        if node.display != display {
            node.display = display;
        }
        let full = if ammo * 4 <= capacity { TOMATO } else { Color::WHITE };
        color.0 = if tick.0 * capacity < ammo * shown { full } else { Color::srgba(1., 1., 1., 0.2) };
    }
    let half = Vec2::new(window.width(), window.height()) / 2. / scale.0;
    for (mark, mut t, mut border) in &mut marks {
        let hit = p.hits_from.get(mark.0);
        *border = BorderColor::all(Color::NONE);
        let Some((from, time)) = hit else { continue };
        let angle = bearing(&p, *from);
        let dir = Vec2::new(angle.sin(), -angle.cos());
        let edge = ((half.x - 24.) / dir.x.abs().max(1e-4)).min((half.y - 24.) / dir.y.abs().max(1e-4));
        t.translation = Val2::px(dir.x * edge, dir.y * edge);
        t.rotation = Rot2::radians(angle);
        border.top = Color::srgba(1., 0.29, 0.17, *time);
    }
    // A hit reddens the edges, more the worse the player is hurt; under 40 HP they keep a faint red pulse.
    let flash = (1. - p.since_hurt / 0.75).max(0.);
    let low = if p.health > 0. && p.health < 40. { (1. - p.health / 40.) * 0.5 * (0.75 + 0.25 * (game.played * 6.).sin()) } else { 0. };
    let edge = (flash * (0.09 + 0.21 * (1. - p.health / 100.))).max(low * 0.3);
    let red = |a: f32| Color::srgba(0.87, 0.14, 0.08, a);
    let stops = vec![ColorStop::percent(red(0.), 68.), ColorStop::percent(red(edge), 100.)];
    wash.0 = if edge > 0.003 { vec![RadialGradient::new(UiPosition::CENTER, RadialGradientShape::FarthestCorner, stops).into()] } else { vec![] };
}

fn draw_radar(p: Res<Player>, radar: Res<Radar>, nav: Res<Nav>, machines: Query<&Machine>, soldiers: Query<(&Soldier, &GlobalTransform)>, mut images: ResMut<Assets<Image>>) {
    let Some(mut image) = images.get_mut(&radar.0) else { return };
    let Some(data) = &mut image.data else { return };
    let (half, metre) = (RADAR as f32 / 2., RADAR as f32 / 60.);
    let (s, c) = p.yaw.sin_cos();
    for (i, px) in data.chunks_exact_mut(4).enumerate() {
        let (x, y) = ((i % RADAR) as f32 + 0.5 - half, (i / RADAR) as f32 + 0.5 - half);
        let r = x.hypot(y);
        let cover = (half - 1. - r).clamp(0., 1.);
        let (wx, wz) = ((x * c + y * s) / metre + p.at.x, (y * c - x * s) / metre + p.at.z);
        let wall = nav.wall_at(Vec2::new(wx, wz));
        let ring = (r - (half - 4.)).clamp(0., 1.);
        let base = if wall { [92., 106., 112.] } else { [7., 24., 32.] };
        for k in 0..3 {
            px[k] = (base[k] + (255. - base[k]) * ring) as u8;
        }
        px[3] = ((190. + 40. * ring) * cover) as u8;
    }
    let mut stamp = |x: f32, y: f32, color: [u8; 3], inside: &dyn Fn(f32, f32) -> bool| {
        for dy in -11..=11i32 {
            for dx in -11..=11i32 {
                let (px, py) = ((half + x) as i32 + dx, (half + y) as i32 + dy);
                if inside(dx as f32, dy as f32) && px >= 0 && py >= 0 && px < RADAR as i32 && py < RADAR as i32 {
                    let i = (py as usize * RADAR + px as usize) * 4;
                    data[i..i + 3].copy_from_slice(&color);
                    data[i + 3] = 255;
                }
            }
        }
    };
    for (soldier, place) in &soldiers {
        let color = match &soldier.role {
            Role::Guard(g) if !g.spotted => continue,
            Role::Guard(g) if g.alert != Alert::Fight => [255, 154, 122],
            Role::Friend(_) => [125, 255, 106],
            _ => [255, 85, 52],
        };
        if soldier.alive() {
            let to = place.translation() - p.at;
            let at = (Vec2::new(to.x * c - to.z * s, to.x * s + to.z * c) * metre).clamp_length_max(half - 9.);
            stamp(at.x, at.y, color, &|x, y| x.abs() <= 4. && y.abs() <= 4.);
        }
    }
    // Engines carry far, so machines show whether seen or not: vehicles as bars, helicopters as crosses.
    for m in &machines {
        let to = m.at - p.at;
        if m.burning.is_some() || m.at.y > 190. || p.driving.is_some() && to.length() < 1. {
            continue;
        }
        let at = (Vec2::new(to.x * c - to.z * s, to.x * s + to.z * c) * metre).clamp_length_max(half - 9.);
        let color = if m.leaving() { [125, 255, 106] } else { [214, 222, 226] };
        if m.kind == Kind::Heli {
            stamp(at.x, at.y, color, &|x, y| (x.abs() <= 1. && y.abs() <= 7.) || (y.abs() <= 1. && x.abs() <= 7.));
        } else {
            stamp(at.x, at.y, color, &|x, y| x.abs() <= 3. && y.abs() <= 5.);
        }
    }
    stamp(0., 0., [255, 190, 53], &|x, y| (-10. ..=7.).contains(&y) && x.abs() <= (y + 10.) * 0.43);
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn prompts_split_into_key_and_action() {
        assert_eq!(key_and_action("PRESS E TO CUT THE CAMERAS"), ("E", "CUT THE CAMERAS"));
        assert_eq!(key_and_action("PRESS V FOR A SILENT TAKEDOWN"), ("V", "SILENT TAKEDOWN"));
        assert_eq!((count(1, "KILL"), count(0, "KILL")), ("1 KILL".to_string(), "0 KILLS".to_string()));
    }
}
