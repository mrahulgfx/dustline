//! What can be fixed to the guns: which gun takes what, what it changes, how it is chosen in the hand, and the light and laser.
use crate::{
    fx::Fx,
    game::{GUNS, Player, RACK, View, Phase},
    hud::{self, Fonts, GOLD, INK},
    nav::Nav,
    soldier::Soldier,
    rig::Rig,
    story::{self, Run},
};
use bevy::{light::NotShadowCaster, prelude::*};

pub const OPTIC: usize = 0;
pub const MUZZLE: usize = 1;
pub const GRIP: usize = 2;
pub const SIDE: usize = 3;
pub const MAGAZINE: usize = 4;
pub const PLACES: usize = 5;
/// For each place on a gun: its name, and every choice with what it changes. The first is the gun as it was made.
pub const CHOICES: [(&str, &[(&str, &str)]); PLACES] = [
    ("SIGHT", &[("IRON SIGHTS", ""), ("RED DOT", "QUICKER TO AIM"), ("HOLOGRAPHIC", "CLOSER VIEW"), ("4X SCOPE", "LONG RANGE, SLOWER TO AIM")]),
    ("MUZZLE", &[("NONE", ""), ("SUPPRESSOR", "QUIET"), ("COMPENSATOR", "LESS RECOIL, LOUDER")]),
    ("GRIP", &[("NONE", ""), ("VERTICAL GRIP", "LESS RECOIL"), ("ANGLED GRIP", "QUICKER TO AIM")]),
    ("LIGHT", &[("NONE", ""), ("FLASHLIGHT", "GUARDS SEE IT"), ("LASER", "STRAIGHTER FROM THE HIP")]),
    ("MAGAZINE", &[("STANDARD", ""), ("EXTENDED", "HALF AS MANY ROUNDS AGAIN, SLOWER RELOAD")]),
];
pub type Fit = [usize; PLACES];

/// What a gun takes, and where it goes in the gun's own space: +Y up, the muzzle towards -Z.
struct Mount {
    /// One bit for each choice besides the first.
    takes: [u8; PLACES],
    /// How far its sights sit above, and behind, where the M4A1 has them.
    optic: Vec2,
    grip: Vec2,
    side: Vec3,
}
const fn mount(takes: [u8; PLACES], optic: Vec2, grip: Vec2, side: Vec3) -> Mount {
    Mount { takes, optic, grip, side }
}
const MOUNTS: [Mount; RACK] = [
    mount([7, 3, 3, 3, 1], Vec2::ZERO, Vec2::new(0.056, -0.4), Vec3::new(-0.074, 0.15, -0.5)),
    mount([1, 1, 0, 3, 1], Vec2::new(-0.099, 0.06), Vec2::ZERO, Vec3::new(0., 0.026, -0.13)),
    mount([7, 3, 3, 3, 1], Vec2::new(0.024, 0.13), Vec2::new(0.026, -0.29), Vec3::new(-0.1, 0.124, -0.39)),
    mount([7, 0, 3, 3, 1], Vec2::new(0.031, 0.11), Vec2::new(0.056, -0.29), Vec3::new(-0.109, 0.1235, -0.36)),
    mount([0, 0, 0, 3, 1], Vec2::ZERO, Vec2::ZERO, Vec3::new(-0.082, 0.118, -0.6)),
    mount([1, 0, 0, 3, 0], Vec2::new(-0.1, -0.13), Vec2::ZERO, Vec3::new(0., 0.014, -0.2)),
    mount([3, 0, 0, 3, 0], Vec2::new(0.011, 0.02), Vec2::ZERO, Vec3::new(-0.096, 0.0875, -0.68)),
    mount([7, 2, 0, 3, 0], Vec2::new(0.071, 0.16), Vec2::ZERO, Vec3::new(-0.068, 0.1, -0.53)),
];
pub fn takes(slot: usize, place: usize, choice: usize) -> bool {
    choice == 0 || MOUNTS[slot].takes[place] >> (choice - 1) & 1 == 1
}
/// How high the middle of a sight sits in the gun's own space.
pub fn sight_line(slot: usize) -> f32 {
    0.262 + MOUNTS[slot].optic.x
}
/// Where along the gun its sight sits.
pub fn sight_seat(slot: usize) -> f32 {
    MOUNTS[slot].optic.y
}

/// Heads the file. One from before the guns were equipped gives way to the new equipment once.
const EDITION: &str = "equipped 4\n";
/// What the player has fixed to each gun. It stays from mission to mission.
#[derive(Resource, Clone, PartialEq, Debug)]
pub struct Loadout(pub [Fit; RACK]);
impl Default for Loadout {
    fn default() -> Self {
        // Sight, muzzle, grip, light or laser, magazine.
        Self([
            [2, 1, 2, 2, 0],
            [1, 1, 0, 1, 0],
            [2, 1, 1, 2, 0],
            [1, 0, 1, 1, 0],
            [0, 0, 0, 2, 0],
            [1, 0, 0, 1, 0],
            [1, 0, 0, 1, 0],
            [2, 0, 0, 2, 0],
        ])
    }
}
impl Loadout {
    fn write(&self) -> String {
        EDITION.to_string() + &self.0.iter().map(|f| f.map(|n| n.to_string()).join(" ") + "\n").collect::<String>()
    }
    /// Whatever is odd in the file counts as the gun as it was made.
    fn parse(text: &str) -> Self {
        let mut all = Self::default();
        let Some(text) = text.strip_prefix(EDITION) else { return all };
        for (slot, line) in text.lines().take(RACK).enumerate() {
            for (place, word) in line.split_whitespace().take(PLACES).enumerate() {
                all.0[slot][place] = word.parse().ok().filter(|n| *n < CHOICES[place].1.len() && takes(slot, place, *n)).unwrap_or(0);
            }
        }
        all
    }
}

#[derive(Component)]
pub struct Worn;
/// One thing that can be fixed to one gun.
#[derive(Component)]
pub struct Fitted {
    pub slot: usize,
    pub place: usize,
    pub choice: usize,
}
#[derive(Component)]
struct Torch;
#[derive(Component)]
struct Spark;
#[derive(Component)]
struct Bench;
#[derive(Component)]
struct Row(usize);
#[derive(Component)]
struct Words(usize, bool);
#[derive(Component)]
struct Title;

pub struct AttachPlugin;
impl Plugin for AttachPlugin {
    fn build(&self, app: &mut App) {
        let kept = story::save_path().and_then(|p| std::fs::read_to_string(p.with_file_name("loadout.txt")).ok());
        app.insert_resource(Loadout::parse(&kept.unwrap_or_else(|| Loadout::default().write())))
            .add_systems(Startup, build_bench)
            .add_systems(PostStartup, spawn_lamps)
            .add_systems(Update, ((carry, choose, show_bench).chain(), shine.after(crate::game::place_camera)).run_if(in_state(Phase::Playing)))
            .add_systems(OnExit(Phase::Playing), put_out);
    }
}

/// Models for everything the guns take, hidden until chosen.
pub fn spawn(commands: &mut Commands, assets: &AssetServer, gun: Entity, slot: usize) {
    const MODELS: [&[&str]; PLACES] = [&["reddot", "optic", "scope4"], &["suppressor", "compensator"], &["grip_v", "grip_a"], &["light", "laser"], &[]];
    for (place, models) in MODELS.iter().enumerate() {
        for (i, name) in models.iter().enumerate().filter(|(i, _)| takes(slot, place, i + 1)) {
            let m = &MOUNTS[slot];
            let at = match place {
                OPTIC => Transform::from_xyz(0., m.optic.x, m.optic.y),
                GRIP => Transform::from_xyz(0., m.grip.x, m.grip.y),
                // Under a pistol's barrel instead of beside a rifle's.
                SIDE if GUNS[slot].pistol => Transform::from_translation(m.side).with_rotation(Quat::from_rotation_z(std::f32::consts::FRAC_PI_2)),
                SIDE => Transform::from_translation(m.side),
                _ => Transform::default(),
            };
            let name = if place == OPTIC && GUNS[slot].pistol { "compact" } else { name };
            let scene = WorldAssetRoot(assets.load(GltfAssetLabel::Scene(0).from_asset(format!("models/{name}.glb"))));
            commands.spawn((Worn, Fitted { slot, place, choice: i + 1 }, scene, at, Visibility::Hidden, ChildOf(gun)));
        }
    }
}

/// A player who has just arrived picks up the guns as they were set up.
fn carry(loadout: Res<Loadout>, mut p: ResMut<Player>) {
    if p.fits != loadout.0 {
        p.fits = loadout.0;
        for slot in 0..RACK {
            // They were loaded beforehand, too.
            if p.ammo[slot] == GUNS[slot].capacity {
                p.ammo[slot] = p.capacity(slot);
            }
        }
    }
}

/// N holds the gun up; then the number keys change what is fixed to it. X and L work at any time.
fn choose(time: Res<Time>, keys: Res<ButtonInput<KeyCode>>, buttons: Res<ButtonInput<MouseButton>>, run: Res<Run>, mut loadout: ResMut<Loadout>, mut p: ResMut<Player>, mut fx: Fx) {
    let slot = p.slot;
    let busy = p.hands_full() || run.map || run.binos || p.health <= 0.;
    if keys.just_pressed(KeyCode::KeyN) && !busy && p.reload == 0. {
        p.bench = !p.bench;
        fx.play("draw", 0.4, 1.2);
    }
    // Fighting, running or reloading comes first.
    if busy || p.reload > 0. || p.sprint > 0.3 || buttons.any_just_pressed([MouseButton::Left, MouseButton::Right]) {
        p.bench = false;
    }
    p.shown += (p.bench as u8 as f32 - p.shown) * crate::world::ease(9., time.delta_secs());
    if keys.just_pressed(KeyCode::KeyL) && p.fits[slot][SIDE] > 0 {
        p.lamp = !p.lamp;
        fx.play("empty", 0.4, 1.6);
    }
    let picked = p.bench.then(|| [KeyCode::Digit1, KeyCode::Digit2, KeyCode::Digit3, KeyCode::Digit4, KeyCode::Digit5].iter().position(|k| keys.just_pressed(*k))).flatten();
    let swap = |place: usize, now: usize| {
        let of = CHOICES[place].1.len();
        (1..=of).map(|i| (now + i) % of).find(|c| takes(slot, place, *c)).unwrap_or(0)
    };
    let (place, next) = if let Some(place) = picked {
        (place, swap(place, p.fits[slot][place]))
    } else if keys.just_pressed(KeyCode::KeyX) && p.reload == 0. && takes(slot, MUZZLE, 1) {
        p.drawing = 0.35;
        (MUZZLE, (p.fits[slot][MUZZLE] != 1) as usize)
    } else {
        return;
    };
    if next == p.fits[slot][place] {
        return;
    }
    p.fits[slot][place] = next;
    if place == SIDE {
        p.lamp = next > 0;
    }
    // What a smaller magazine does not hold goes back into the pouch.
    let over = p.ammo[slot].saturating_sub(p.capacity(slot) + 1);
    p.ammo[slot] -= over;
    p.reserve[slot] += over;
    fx.play("mag_in", 0.4, 1.4);
    loadout.0 = p.fits;
    story::keep("loadout.txt", &loadout.write());
}

fn build_bench(mut commands: Commands, fonts: Res<Fonts>) {
    let f = fonts.into_inner();
    let slate = BackgroundColor(Color::srgba(0.027, 0.067, 0.094, 0.72));
    commands
        .spawn((Bench, Visibility::Hidden, Node { row_gap: Val::Px(8.), padding: UiRect::all(Val::Px(16.)), width: Val::Px(400.), ..hud::place(Val::Auto, Val::Percent(4.), Val::Percent(20.), Val::Auto) }, slate))
        .with_children(|p| {
            p.spawn((Title, hud::text(&f.bold, 13., GOLD, 2., ""), Node { margin: UiRect::bottom(Val::Px(4.)), ..default() }));
            for i in 0..PLACES {
                p.spawn((Row(i), Node { column_gap: Val::Px(12.), align_items: AlignItems::Center, min_height: Val::Px(36.), ..default() })).with_children(|row| {
                    row.spawn((Node { width: Val::Px(24.), height: Val::Px(24.), flex_shrink: 0., align_items: AlignItems::Center, justify_content: JustifyContent::Center, ..default() }, BackgroundColor(GOLD)))
                        .with_child(hud::text(&f.bold, 13., INK, 0., (i + 1).to_string()));
                    row.spawn((hud::text(&f.bold, 12., Color::srgb_u8(0xcf, 0xd6, 0xda), 2., CHOICES[i].0), Node { width: Val::Px(100.), flex_shrink: 0., ..default() }));
                    row.spawn(Node { flex_direction: FlexDirection::Column, row_gap: Val::Px(2.), ..default() }).with_children(|c| {
                        c.spawn((Words(i, false), hud::text(&f.bold, 13., Color::WHITE, 2., "")));
                        c.spawn((Words(i, true), hud::text(&f.bold, 11., Color::srgb_u8(0xcf, 0xd6, 0xda), 1., "")));
                    });
                });
            }
        });
}
fn show_bench(p: Res<Player>, mut bench: Single<&mut Visibility, With<Bench>>, mut rows: Query<(&Row, &mut Node)>, mut words: Query<(&Words, &mut Text), Without<Title>>, mut title: Single<&mut Text, With<Title>>) {
    bench.set_if_neq(if p.bench { Visibility::Visible } else { Visibility::Hidden });
    if !p.bench {
        return;
    }
    title.set_if_neq(Text::new(GUNS[p.slot].label));
    for (row, mut node) in &mut rows {
        let some = (1..CHOICES[row.0].1.len()).any(|c| takes(p.slot, row.0, c));
        let display = if some { Display::Flex } else { Display::None };
        if node.display != display {
            node.display = display;
        }
    }
    for (w, mut text) in &mut words {
        let (name, what) = CHOICES[w.0].1[p.fits[p.slot][w.0]];
        text.set_if_neq(Text::new(if w.1 { what } else { name }));
    }
}

fn spawn_lamps(mut commands: Commands, view: Single<Entity, With<View>>, mut meshes: ResMut<Assets<Mesh>>, mut materials: ResMut<Assets<StandardMaterial>>) {
    // From just before the muzzle, so that the gun itself stays dark. So close to the eye it needs no shadows: what would be dark is hidden anyway.
    commands.spawn((
        Torch,
        SpotLight { color: Color::srgb_u8(0xf4, 0xf6, 0xff), intensity: 0., range: 45., outer_angle: 0.36, inner_angle: 0.12, shadow_maps_enabled: false, ..default() },
        Transform::from_xyz(0.08, -0.08, -1.25),
        ChildOf(*view),
    ));
    let red = materials.add(StandardMaterial { base_color: Color::BLACK, emissive: LinearRgba::rgb(60., 1.5, 0.8), unlit: false, ..default() });
    commands.spawn((Spark, Mesh3d(meshes.add(Sphere::new(1.))), MeshMaterial3d(red), Transform::default(), Visibility::Hidden, NotShadowCaster));
}
fn shine(
    p: Res<Player>,
    nav: Res<Nav>,
    soldiers: Query<(&Soldier, &Rig)>,
    mut torch: Single<&mut SpotLight, With<Torch>>,
    spark: Single<(&mut Transform, &mut Visibility), With<Spark>>,
) {
    let ready = p.lamp && p.shown < 0.3 && !p.busy() && p.reload == 0. && p.sprint < 0.3;
    let glow = if ready && p.fits[p.slot][SIDE] == 1 { 6_000_000. } else { 0. };
    if torch.intensity != glow {
        torch.intensity = glow;
    }
    let (mut t, mut shown) = spark.into_inner();
    let far = (ready && p.fits[p.slot][SIDE] == 2 && !p.scoped() && p.shown < 0.1).then(|| hud::sight_range(&p, &nav)).flatten();
    let dir = p.facing() * Vec3::NEG_Z;
    let body = soldiers.iter().filter_map(|(s, rig)| s.hit(rig, p.eye(), dir)).map(|h| h.0).min_by(f32::total_cmp);
    let far = far.map(|f| f.min(body.unwrap_or(f))).filter(|f| *f < 80.);
    shown.set_if_neq(if far.is_some() { Visibility::Visible } else { Visibility::Hidden });
    if let Some(far) = far {
        // The same size to the eye near and far.
        *t = Transform::from_translation(p.eye() + dir * (far - 0.03)).with_scale(Vec3::splat(0.0034 * far.max(2.)));
    }
}
fn put_out(mut p: ResMut<Player>, mut torch: Single<&mut SpotLight, With<Torch>>, mut hidden: Query<&mut Visibility, Or<(With<Spark>, With<Bench>)>>) {
    p.bench = false;
    p.shown = 0.;
    torch.intensity = 0.;
    for mut shown in &mut hidden {
        *shown = Visibility::Hidden;
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn a_loadout_survives_the_file_and_odd_ones_do_no_harm() {
        let mut l = Loadout::default();
        (l.0[0], l.0[1]) = ([3, 1, 2, 2, 1], [0, 1, 0, 1, 1]);
        assert_eq!(Loadout::parse(&l.write()), l);
        // A pistol takes no scope, there is no ninth choice, and words are no numbers.
        assert_eq!(Loadout::parse(&format!("{EDITION}9 x 1 0 0\n3 0 0 0 0")).0[..2], [[0, 0, 1, 0, 0], [0; PLACES]]);
        assert_eq!(Loadout::parse("0 0 0 0 0"), Loadout::default());
    }
    #[test]
    fn everything_fixed_to_a_gun_changes_it() {
        let with = |slot: usize, place: usize, choice: usize| {
            let mut p = Player::default();
            p.slot = slot;
            p.lamp = true;
            p.fits = [[0; PLACES]; RACK];
            p.fits[slot][place] = choice;
            p
        };
        let plain = with(0, OPTIC, 0);
        assert!(with(0, OPTIC, 1).raise() > plain.raise() && with(0, OPTIC, 3).raise() < plain.raise());
        assert!(with(0, OPTIC, 3).scope() && !plain.scope());
        assert!(with(0, MUZZLE, 1).noise() < 10. && with(0, MUZZLE, 2).noise() > plain.noise());
        assert!(with(0, MUZZLE, 2).kick() < plain.kick() && with(0, GRIP, 1).kick() < plain.kick());
        assert!(with(0, GRIP, 2).raise() > plain.raise());
        assert!(with(0, SIDE, 2).spread() < plain.spread());
        assert_eq!((plain.capacity(0), with(0, MAGAZINE, 1).capacity(0), with(1, MAGAZINE, 1).capacity(1)), (30, 45, 22));
    }
}
