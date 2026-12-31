//! What moves on its own: trucks, the jeep, helicopters and security cameras. How they drive, fly, watch, shoot and break.
use crate::{
    fx::{Fx, Loud},
    game::{Blast, Damage, Game, Phase, Player},
    nav::Nav,
    soldier::{Alert, Role, Soldier},
    story::{Run, Stage, Stagecraft},
    places::{elevation, here, indoors, road, snowy},
    world::{ease, smoothstep},
};
use bevy::{
    audio::{PlaybackMode, SpatialScale, Volume},
    light::NotShadowCaster,
    prelude::*,
    world_serialization::WorldInstanceReady,
};
use std::f32::consts::{PI, TAU};

#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Kind {
    Truck,
    Jeep,
    Heli,
}
#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Job {
    Parked,
    /// Along a road, from this share of its length: round and round, or once.
    Drive { road: &'static str, start: f32, around: bool },
    /// A gunship circling a place, looking for the player.
    Hunt,
    /// The way out: flies in while the player holds the landing place, or warms up if it already stands there.
    Lift { flies: bool },
}
/// One machine of a mission.
pub struct Unit {
    pub kind: Kind,
    /// Tells the objectives which one is meant; 0 is just traffic.
    pub tag: u8,
    pub at: (f32, f32),
    pub yaw: f32,
    pub job: Job,
    /// The objective with which it turns up.
    pub from: usize,
}

#[derive(Component)]
pub struct Machine {
    pub kind: Kind,
    pub tag: u8,
    pub at: Vec3,
    pub yaw: f32,
    pub speed: f32,
    pub hp: f32,
    /// Seconds since it was destroyed.
    pub burning: Option<f32>,
    /// How far a helicopter has come: 1 is standing on the ground with its rotors turning.
    pub arrived: f32,
    job: Job,
    way: Vec<Vec2>,
    along: f32,
    /// Soldiers in the back who get out where the road ends.
    load: u32,
    tilt: Vec2,
    steer: f32,
    rolled: f32,
    rotor: f32,
    velocity: Vec3,
    aware: f32,
    seen: Vec3,
    unseen: f32,
    timer: f32,
    rounds: u32,
    dust: f32,
    centre: Vec2,
}
#[derive(Component, Default)]
pub struct Parts {
    /// Entity, radius and resting place; the first two steer.
    wheels: Vec<(Entity, f32, Vec3)>,
    rotor: Option<Entity>,
    tail: Option<Entity>,
    discs: Vec<Entity>,
}
#[derive(Component)]
struct Noise;
#[derive(Component)]
pub struct Beam;

/// A security camera on its post.
#[derive(Component)]
pub struct Eye {
    pub id: u32,
    pub at: Vec3,
    pub aware: f32,
    pub dead: bool,
    pub spotted: bool,
    face: f32,
    yaw: f32,
    clock: f32,
    rest: f32,
    beep: f32,
    head: Option<Entity>,
    lamp: Entity,
}
#[derive(Component)]
pub struct Charge {
    fuse: f32,
    beep: f32,
    power: f32,
}
#[derive(Resource)]
struct Look {
    charred: Handle<StandardMaterial>,
    lamps: [Handle<StandardMaterial>; 4],
    dot: Handle<Mesh>,
}

pub struct MachinePlugin;
impl Plugin for MachinePlugin {
    fn build(&self, app: &mut App) {
        let live = in_state(Phase::Playing).or_else(in_state(Phase::Intro)).or_else(in_state(Phase::Outro)).or_else(in_state(Phase::Over));
        app.add_observer(find_parts)
            .add_systems(Startup, load_look)
            .add_systems(PreUpdate, mark_solid)
            .add_systems(Update, (drive, fly, animate, hum).chain().before(crate::game::look_and_move).run_if(live))
            .add_systems(Update, (harm, watch, tick_charges).before(drive).run_if(in_state(Phase::Playing)))
            .add_systems(OnEnter(Phase::Paused), quiet)
            .add_systems(OnEnter(Phase::Title), quiet);
    }
}

fn load_look(mut commands: Commands, mut meshes: ResMut<Assets<Mesh>>, mut materials: ResMut<Assets<StandardMaterial>>) {
    let mut lit = |r: f32, g: f32, b: f32| materials.add(StandardMaterial { base_color: LinearRgba::rgb(r, g, b).into(), unlit: true, fog_enabled: false, ..default() });
    let lamps = [lit(0.2, 4., 0.6), lit(7., 3.6, 0.3), lit(9., 0.4, 0.1), lit(0.02, 0.02, 0.02)];
    commands.insert_resource(Look {
        charred: materials.add(StandardMaterial { base_color: Color::srgb_u8(0x1c, 0x19, 0x17), perceptual_roughness: 0.95, ..default() }),
        lamps,
        dot: meshes.add(Sphere::new(0.028)),
    });
}

fn ground(q: Vec2) -> Vec3 {
    Vec3::new(q.x, elevation(q.x, q.y), q.y)
}
pub fn ahead(yaw: f32) -> Vec2 {
    Vec2::new(yaw.sin(), yaw.cos())
}
fn length(way: &[Vec2]) -> f32 {
    way.windows(2).map(|w| w[0].distance(w[1])).sum()
}
/// The place some metres along a road.
fn sample(way: &[Vec2], along: f32) -> Vec2 {
    let mut left = along.max(0.);
    for w in way.windows(2) {
        let d = w[0].distance(w[1]);
        if left <= d {
            return w[0].lerp(w[1], left / d.max(1e-4));
        }
        left -= d;
    }
    *way.last().unwrap()
}

impl Machine {
    /// The helicopter the player leaves on.
    pub fn leaving(&self) -> bool {
        matches!(self.job, Job::Lift { .. })
    }
}
/// How something standing here on a wide undercarriage leans.
fn settle(q: Vec2, yaw: f32) -> Vec2 {
    let slope = |d: Vec2| (elevation(q.x + d.x, q.y + d.y) - elevation(q.x - d.x, q.y - d.y)) / (2. * d.length());
    Vec2::new(-slope(ahead(yaw) * 3.).atan(), slope(ahead(yaw + PI / 2.) * 1.4).atan())
}
impl Kind {
    /// Half its width and half its length, for running into it.
    fn size(self) -> (f32, f32) {
        match self {
            Kind::Truck => (1.25, 3.7),
            Kind::Jeep => (1.02, 2.3),
            Kind::Heli => (1.2, 3.),
        }
    }
    fn axles(self) -> f32 {
        if self == Kind::Truck { 2.2 } else { 1.48 }
    }
}

pub fn spawn(commands: &mut Commands, assets: &AssetServer, unit: &Unit, wreck: Option<(Vec3, f32)>, load: u32) -> Entity {
    let way = if let Job::Drive { road: name, .. } = unit.job { road(name) } else { vec![] };
    let (mut at, mut yaw) = (ground(unit.at.into()), unit.yaw);
    let mut along = 0.;
    let mut arrived = 0.;
    let mut rotor = 0.;
    match unit.job {
        Job::Drive { start, .. } => {
            along = length(&way) * start + 4.;
            let to = sample(&way, along + 2.) - sample(&way, along - 2.);
            (at, yaw) = (ground(sample(&way, along)), to.x.atan2(to.y));
        }
        Job::Hunt => (at, rotor) = (at + Vec3::new(-60., 40., -50.), 1.),
        Job::Lift { flies: true } => (at, rotor) = (at + Vec3::Y * 200., 1.),
        _ => arrived = 1.,
    }
    if let Some((place, turn)) = wreck {
        (at, yaw) = (place, turn);
        rotor = if unit.kind == Kind::Heli { -1. } else { 0. };
    }
    let (name, hp) = match unit.kind {
        Kind::Truck => ("truck", 620.),
        Kind::Jeep => ("jeep_live", 700.),
        Kind::Heli => ("helicopter", 1100.),
    };
    let model = WorldAssetRoot(assets.load(GltfAssetLabel::Scene(0).from_asset(format!("models/{name}.glb"))));
    let (sound, volume, scale) = if unit.kind == Kind::Heli { ("rotor", 0.75, 0.045) } else { ("engine", 0.5, 0.13) };
    let body = commands
        .spawn((
            Stagecraft,
            model,
            Transform::from_translation(at).with_rotation(Quat::from_rotation_y(yaw)),
            Visibility::Inherited,
            Parts::default(),
            Machine {
                kind: unit.kind, tag: unit.tag, at, yaw, speed: 0., hp, burning: wreck.map(|_| 3.), arrived, job: if wreck.is_some() { Job::Parked } else { unit.job }, way, along, load, tilt: Vec2::ZERO,
                steer: 0., rolled: 0., rotor, velocity: Vec3::ZERO, aware: 0., seen: Vec3::ZERO, unseen: 99., timer: 2., rounds: 0, dust: 0., centre: unit.at.into(),
            },
        ))
        .id();
    commands.spawn((
        Noise,
        Loud(volume * 0.6),
        AudioPlayer::new(assets.load::<AudioSource>(format!("sounds/{sound}.ogg"))),
        PlaybackSettings { mode: PlaybackMode::Loop, volume: Volume::Linear(volume), spatial: true, spatial_scale: Some(SpatialScale::new(scale)), muted: true, ..default() },
        Transform::default(),
        ChildOf(body),
    ));
    if unit.job == Job::Hunt && wreck.is_none() {
        commands.spawn((Beam, SpotLight { color: Color::srgb_u8(0xf4, 0xf0, 0xdc), intensity: 26_000_000., range: 90., outer_angle: 0.14, inner_angle: 0.09, shadow_maps_enabled: false, ..default() }, Transform::from_xyz(0., 0.6, 4.), ChildOf(body)));
    }
    body
}

/// Lamps on the front of a vehicle, for the night mission.
pub fn headlights(commands: &mut Commands, body: Entity, truck: bool) {
    let (y, z) = if truck { (1.1, 3.9) } else { (0.95, 2.2) };
    commands.spawn((SpotLight { color: Color::srgb_u8(0xff, 0xe9, 0xc0), intensity: 3_000_000., range: 30., outer_angle: 0.5, inner_angle: 0.2, shadow_maps_enabled: false, ..default() }, Transform::from_xyz(0., y, z).looking_to(Vec3::new(0., -0.1, 1.), Vec3::Y), ChildOf(body)));
}

pub fn spawn_eye(commands: &mut Commands, assets: &AssetServer, id: u32, at: Vec2, face: f32, dead: bool) {
    let place = ground(at);
    let lamp = commands.spawn((Transform::from_xyz(0.055, -0.1, 0.27), Visibility::Inherited)).id();
    commands
        .spawn((
            Stagecraft,
            WorldAssetRoot(assets.load(GltfAssetLabel::Scene(0).from_asset("models/cctv.glb"))),
            Transform::from_translation(place).with_rotation(Quat::from_rotation_y(face)),
            Visibility::Inherited,
            Parts::default(),
            Eye { id, at: place + Vec3::Y * 3.85 + Vec3::new(face.sin(), 0., face.cos()) * 0.34, aware: 0., dead, spotted: false, face, yaw: 0., clock: id as f32 * 1.9, rest: 0., beep: 0., head: None, lamp },
        ))
        .add_child(lamp);
}

pub fn plant(commands: &mut Commands, assets: &AssetServer, at: Vec3, fuse: f32, power: f32) {
    commands.spawn((Stagecraft, Charge { fuse, beep: 0., power }, WorldAssetRoot(assets.load(GltfAssetLabel::Scene(0).from_asset("models/charge.glb"))), Transform::from_translation(at)));
}

/// Finds the wheels, rotors and camera heads once a model has arrived.
fn find_parts(ready: On<WorldInstanceReady>, mut commands: Commands, look: Res<Look>, children: Query<&Children>, names: Query<&Name>, places: Query<&Transform>, mut found: Query<(&mut Parts, Option<&Machine>, Option<&mut Eye>)>) {
    let Ok((mut parts, machine, eye)) = found.get_mut(ready.entity) else { return };
    let mut wheels = vec![];
    let mut head = None;
    for e in children.iter_descendants(ready.entity) {
        let Ok(name) = names.get(e) else { continue };
        match name.as_str() {
            "rotor" => parts.rotor = parts.rotor.or(Some(e)),
            "tail" => parts.tail = parts.tail.or(Some(e)),
            "disc" | "tail_disc" => parts.discs.push(e),
            "head" => head = head.or(Some(e)),
            n => {
                if let Some(i) = n.strip_prefix("wheel").and_then(|i| i.parse::<usize>().ok()) {
                    wheels.push((i, e));
                }
            }
        }
        // The blur of the blades must not throw a square shadow.
        if name.as_str().contains("disc") {
            commands.entity(e).insert(NotShadowCaster);
        }
    }
    wheels.sort_by_key(|w| w.0);
    wheels.dedup_by_key(|w| w.0);
    let radius = if machine.is_some_and(|m| m.kind == Kind::Truck) { 0.52 } else { 0.395 };
    parts.wheels = wheels.into_iter().map(|(_, e)| (e, radius, places.get(e).map_or(Vec3::ZERO, |t| t.translation))).collect();
    if let (Some(mut eye), Some(head)) = (eye, head) {
        eye.head = Some(head);
        commands.entity(eye.lamp).insert((ChildOf(head), Mesh3d(look.dot.clone()), MeshMaterial3d(look.lamps[0].clone())));
    }
}

/// Boxes along each vehicle, which block people, bullets' lines of sight and other vehicles.
/// The road out of the last place, for the way home by jeep.
pub const AWAY: &str = "out";
fn mark_solid(mut nav: ResMut<Nav>, stage: Res<Stage>, run: Res<Run>, machines: Query<(Entity, &Machine)>, mut p: ResMut<Player>) {
    nav.moving.clear();
    for (lo, hi) in crate::story::shut_doors(&stage, &run) {
        nav.moving.push((lo, hi, Entity::PLACEHOLDER));
    }
    for (e, m) in &machines {
        if m.at.y - elevation(m.at.x, m.at.z) > 1.5 {
            continue;
        }
        let (half, long) = m.kind.size();
        let n = (long / half).round() as i32;
        for i in 0..n {
            let q = m.at.xz() + ahead(m.yaw) * (i as f32 - (n - 1) as f32 / 2.) * (2. * (long - half) / (n - 1).max(1) as f32);
            let y = m.at.y;
            nav.moving.push((Vec3::new(q.x - half, y - 1., q.y - half), Vec3::new(q.x + half, y + 1.9, q.y + half), e));
        }
        if m.kind == Kind::Heli {
            // The nose, and the tail that grows thin.
            for (far, r) in [(4.1, 1.), (-3.3, 0.6), (-4.4, 0.5), (-5.4, 0.45), (-6.3, 0.4)] {
                let q = m.at.xz() + ahead(m.yaw) * far;
                nav.moving.push((Vec3::new(q.x - r, m.at.y - 1., q.y - r), Vec3::new(q.x + r, m.at.y + 1.9, q.y + r), e));
            }
        }
    }
    // Nobody stays inside a vehicle that rolls or falls onto them slowly; `drive` throws them out of the way of fast ones.
    let at = p.at;
    let within = |(lo, hi, _): &(Vec3, Vec3, Entity)| at.x > lo.x && at.x < hi.x && at.z > lo.z && at.z < hi.z && at.y > lo.y && at.y < hi.y - 0.9;
    if p.on_foot() && nav.moving.iter().any(within) {
        let q = nav.free(at.xz());
        p.shift(Vec3::new(q.x, elevation(q.x, q.y), q.y));
    }
}

/// Bullets and blasts take their toll; what has had enough goes up in flames.
fn harm(
    mut fx: Fx,
    nav: Res<Nav>,
    look: Res<Look>,
    mut damage: ResMut<Damage>,
    mut run: ResMut<Run>,
    mut p: ResMut<Player>,
    mut machines: Query<(Entity, &mut Machine)>,
    mut eyes: Query<(Entity, &mut Eye)>,
    children: Query<&Children>,
    painted: Query<(), With<MeshMaterial3d<StandardMaterial>>>,
    noises: Query<(), With<Noise>>,
    beams: Query<(), Or<(With<Beam>, With<SpotLight>)>>,
) {
    let mut fatal = vec![];
    for (who, at, power) in damage.hits.drain(..) {
        for (e, mut m) in &mut machines {
            let share = match who {
                Some(w) => (w == e) as i8 as f32,
                None => (1. - (m.at.distance(at) - 1.5).max(0.) / 7.).max(0.),
            };
            if share <= 0. || m.burning.is_some() {
                continue;
            }
            m.hp -= power * share;
            if let Job::Hunt = m.job {
                (m.seen, m.unseen, m.aware) = (p.eye(), 0., 1.);
            }
            if m.hp <= 0. {
                fatal.push(e);
            }
        }
        for (e, mut eye) in &mut eyes {
            if !eye.dead && (who == Some(e) || (who.is_none() && eye.at.distance(at) < 6.)) {
                eye.dead = true;
                run.eyes.insert(eye.id);
                fx.play_at("camera_off", eye.at, 0.8, 8.);
                fx.commands.entity(eye.lamp).insert(MeshMaterial3d(look.lamps[3].clone()));
            }
        }
    }
    // Whatever arrives already wrecked, from a checkpoint, only needs its looks.
    for (e, mut m) in &mut machines {
        let fresh = fatal.contains(&e);
        if fresh {
            m.burning = Some(0.);
            let at = m.at;
            if m.kind != Kind::Heli {
                (m.job, m.speed) = (Job::Parked, 0.);
                damage.blasts.push(Blast { at: at + Vec3::Y * 0.6, power: 1.3 });
                let (tag, yaw) = (m.tag, m.yaw);
                run.wrecks.push((tag, at, yaw));
                run.noises.push((at, 70.));
                m.load = 0;
            } else {
                fx.blast(at + Vec3::Y * 2.);
            }
            if p.driving == Some(e) {
                p.leave_vehicle(&nav, m.at, m.yaw);
                p.hurt(60., at);
            }
        }
        if (fresh && m.kind != Kind::Heli || m.burning.is_some_and(|b| b >= 3.) && m.rotor >= 0. && m.kind != Kind::Heli && m.dust >= 0.) || m.rotor < 0. {
            // Black metal is all that is left.
            let mut any = false;
            for part in children.iter_descendants(e) {
                if painted.contains(part) {
                    fx.commands.entity(part).insert(MeshMaterial3d(look.charred.clone()));
                    any = true;
                }
                if noises.contains(part) || beams.contains(part) {
                    fx.commands.entity(part).try_despawn();
                }
            }
            if any {
                m.dust = -1.;
                m.rotor = 0.;
            }
        }
    }
}

fn drive(
    time: Res<Time>,
    keys: Res<ButtonInput<KeyCode>>,
    phase: Res<State<Phase>>,
    nav: Res<Nav>,
    mut run: ResMut<Run>,
    mut game: ResMut<Game>,
    mut p: ResMut<Player>,
    mut fx: Fx,
    mut machines: Query<(Entity, &mut Machine)>,
    mut soldiers: Query<(&mut Soldier, &GlobalTransform)>,
) {
    let dt = time.delta_secs().min(0.05);
    let playing = *phase.get() == Phase::Playing;
    let others: Vec<(Entity, Vec2)> = machines.iter().map(|(e, m)| (e, m.at.xz())).collect();
    let people: Vec<Vec2> = soldiers.iter().filter(|(s, _)| s.alive()).map(|(_, t)| t.translation().xz()).collect();
    for (e, mut m) in &mut machines {
        let m = &mut *m;
        if m.kind == Kind::Heli || m.burning.is_some() {
            continue;
        }
        let before = m.at.xz();
        if p.driving == Some(e) && playing {
            steer(m, e, &keys, &nav, &mut fx, dt);
        } else if let Job::Drive { around, .. } = m.job {
            let total = length(&m.way);
            // A round trip ends where it began and goes straight on.
            let sample = |a: f32| sample(&m.way, if around { a.rem_euclid(total) } else { a });
            // Corners are taken slowly, and nobody gets run down unless the alarm is on.
            let dir = |a: f32| (sample(a + 3.) - sample(a - 1.)).normalize_or_zero();
            let bend = dir(m.along).dot(dir(m.along + 9.)).clamp(0., 1.);
            let top = if run.alarm || m.load > 0 { 12. } else { 7.5 };
            let mut goal = top * (0.35 + 0.65 * bend * bend);
            let look = ahead(m.yaw);
            let mut stop = |q: Vec2, room: f32| {
                let to = q - before;
                let front = to.dot(look) - m.kind.size().1;
                if front > -0.5 && front < room && to.perp_dot(look).abs() < 1.9 {
                    goal = 0.;
                }
            };
            if p.driving.is_none() && !(run.alarm && run.eyes_on_player) {
                stop(p.at.xz(), 5.);
            }
            for q in &people {
                stop(*q, 5.);
            }
            for (o, q) in &others {
                if *o != e {
                    stop(*q, 9.);
                }
            }
            if !around && total - m.along < 14. {
                goal = goal.min((total - m.along - 4.).max(0.) * 0.9);
                if goal < 0.4 {
                    m.job = Job::Parked;
                    goal = 0.;
                }
            }
            m.speed += (goal - m.speed).clamp(-9. * dt, 3.2 * dt);
            m.along += m.speed * dt;
            if around {
                m.along %= total;
            }
            let (nose, tail) = (sample(m.along + m.kind.axles()), sample(m.along - m.kind.axles()));
            let to = nose - tail;
            let yaw = to.x.atan2(to.y);
            let turn = (yaw - m.yaw + PI).rem_euclid(TAU) - PI;
            m.steer += ((turn * 9.).clamp(-0.5, 0.5) - m.steer) * ease(5., dt);
            m.yaw += turn * ease(6., dt);
            let q = (nose + tail) / 2.;
            m.at = ground(q);
        } else if p.driving == Some(e) && *phase.get() == Phase::Outro {
            // Away down the road while the mission closes.
            m.speed += (9. - m.speed) * dt;
            let way = road(if here() == crate::places::JAIL { "valley" } else { AWAY });
            let near = (0..way.len()).min_by(|a, b| way[*a].distance(before).total_cmp(&way[*b].distance(before))).unwrap_or(0);
            if let Some(q) = way[near..].iter().find(|q| q.distance(before) > 6.) {
                let to = *q - before;
                m.yaw += ((to.x.atan2(to.y) - m.yaw + PI).rem_euclid(TAU) - PI) * ease(3., dt);
            }
            m.at = ground(before + ahead(m.yaw) * m.speed * dt);
        } else {
            m.speed *= 1. - ease(3., dt);
            if m.load > 0 && m.speed < 0.3 {
                // The tailgate drops and the men in the back get out.
                let back = m.at.xz() - ahead(m.yaw) * 5.;
                run.dropped.push((back, m.load));
                m.load = 0;
                fx.play_at("bolt", m.at, 0.7, 6.);
            }
        }
        // It stands on four wheels, so the ground under them tips it.
        let (f, side, (half, _)) = (ahead(m.yaw) * m.kind.axles(), ahead(m.yaw + PI / 2.) * 0.95, m.kind.size());
        let h = |q: Vec2| elevation(q.x, q.y);
        let c = m.at.xz();
        let (front, rear, left, right) = (h(c + f), h(c - f), h(c + side), h(c - side));
        let shiver = m.speed.abs().min(9.) * 0.0011 * (m.rolled * 5.3).sin();
        let want = Vec2::new(((rear - front) / (2. * m.kind.axles())).atan(), ((left - right) / (2. * half)).atan() * 0.8) + shiver;
        m.tilt += (want - m.tilt) * ease(9., dt);
        // Over a crest the ground in the middle carries it.
        m.at.y = ((front + rear) / 2.).max(h(c) - 0.42);
        m.rolled += m.speed * dt;
        if m.speed.abs() > 3. && m.dust >= 0. {
            m.dust -= dt * m.speed.abs() / 9.;
            if m.dust <= 0. {
                m.dust = 0.1;
                if m.at.distance(p.at) < 95. {
                    let back = m.at.xz() - ahead(m.yaw) * m.kind.axles();
                    let q = back + ahead(m.yaw + PI / 2.) * (fx.dice.roll() - 0.5) * 2.;
                    let dust = if snowy(here()) { LinearRgba::new(0.5, 0.54, 0.6, 0.3) } else { LinearRgba::new(0.46, 0.36, 0.25, 0.3) };
                    fx.plume(ground(q) + Vec3::Y * 0.35, dust, 0.7, 0.9);
                }
            }
        }
        if !playing || m.speed.abs() < 2.5 {
            continue;
        }
        // Anyone in the way of a moving vehicle is thrown aside.
        let (wide, long) = m.kind.size();
        let hit = |q: Vec2| {
            let to = q - m.at.xz();
            to.dot(ahead(m.yaw)).abs() < long + 0.25 && to.perp_dot(ahead(m.yaw)).abs() < wide + 0.25
        };
        for (mut s, t) in &mut soldiers {
            if s.hostile() && hit(t.translation().xz()) && m.speed.abs() > 4. && s.wound(200., m.at, 1.) {
                crate::game::killed(&mut game);
                fx.play_at("thud", m.at, 0.9, 8.);
            }
        }
        if p.driving.is_none() && hit(p.at.xz()) && p.at.y - m.at.y < 1. {
            let side = ahead(m.yaw + PI / 2.);
            let out = side * (p.at.xz() - m.at.xz()).dot(side).signum();
            let q = nav.free(m.at.xz() + out * (wide + 0.7));
            p.shift(ground(q));
            p.hurt(m.speed.abs() * 6., m.at);
            fx.play("thud", 0.9, 0.8);
        }
    }
}

/// The player at the wheel.
fn steer(m: &mut Machine, me: Entity, keys: &ButtonInput<KeyCode>, nav: &Nav, fx: &mut Fx, dt: f32) {
    let axis = |a, b| keys.pressed(a) as i8 as f32 - keys.pressed(b) as i8 as f32;
    let (gas, turn) = (axis(KeyCode::KeyW, KeyCode::KeyS), axis(KeyCode::KeyA, KeyCode::KeyD));
    let brake = keys.pressed(KeyCode::Space) || gas * m.speed < -0.5;
    if keys.just_pressed(KeyCode::Space) && m.speed > 7. {
        fx.play("skid", 0.5, 1.);
    }
    let push = if brake { -m.speed.signum() * 17. } else { gas * 10. * (1. - (m.speed / if gas > 0. { 17. } else { 6. }).abs()).max(0.) };
    m.speed += (push - m.speed * 0.28 - 5.5 * -m.tilt.x.sin()) * dt;
    if gas == 0. && m.speed.abs() < 0.35 {
        m.speed = 0.;
    }
    m.steer += (turn * (0.58 - 0.024 * m.speed.abs()) - m.steer) * ease(6., dt);
    let yaw = m.yaw + m.speed / 2.96 * m.steer.tan() * dt;
    let q = m.at.xz() + ahead(yaw) * m.speed * dt;
    let free = |q: Vec2, yaw: f32| [-1.35, 0., 1.35].iter().all(|o| !nav.blocked_for(Some(me), q + ahead(yaw) * *o, 0.95));
    if free(q, yaw) || !free(m.at.xz(), m.yaw) {
        (m.yaw, m.at) = (yaw, ground(q));
    } else {
        if m.speed.abs() > 4. {
            fx.play("crash", (m.speed.abs() / 14.).min(1.), 1.);
            m.hp -= m.speed.abs() * 6.;
            fx.impact(m.at + Vec3::Y * 0.8 + Vec3::new(m.yaw.sin(), 0., m.yaw.cos()) * 2.3 * m.speed.signum(), Vec3::Y, crate::fx::Surface::Metal);
        }
        m.speed *= -0.25;
    }
}

/// Helicopters: the gunship that hunts, the one that comes to pick the player up, and one shot out of the sky.
fn fly(
    time: Res<Time>,
    phase: Res<State<Phase>>,
    nav: Res<Nav>,
    mut run: ResMut<Run>,
    mut p: ResMut<Player>,
    mut damage: ResMut<Damage>,
    mut fx: Fx,
    mut machines: Query<&mut Machine>,
    soldiers: Query<&Soldier>,
) {
    let dt = time.delta_secs().min(0.05);
    let playing = *phase.get() == Phase::Playing;
    let fighting = soldiers.iter().any(|s| matches!(&s.role, Role::Guard(g) if g.alert == Alert::Fight) && s.alive());
    for mut m in &mut machines {
        let m = &mut *m;
        if m.kind != Kind::Heli {
            continue;
        }
        let floor = elevation(m.at.x, m.at.z);
        if let Some(t) = &mut m.burning {
            *t += dt;
            if m.rotor <= 0. || !matches!(m.job, Job::Hunt) {
                continue;
            }
            // Spinning down with the tail gone.
            m.velocity.y -= 5.5 * dt;
            m.velocity.x *= 1. - 0.4 * dt;
            m.velocity.z *= 1. - 0.4 * dt;
            m.at += m.velocity * dt;
            m.yaw += (1. + *t * 1.6).min(5.) * dt;
            m.tilt += (Vec2::new(0.35, 0.3) - m.tilt) * dt * 0.8;
            m.timer -= dt;
            if m.timer <= 0. {
                m.timer = 0.05;
                fx.plume(m.at + Vec3::Y * 2., LinearRgba::new(0.04, 0.036, 0.032, 0.8), 1.2, 1.8);
            }
            if m.at.y <= floor + 0.4 {
                m.at.y = floor + 0.1;
                damage.blasts.push(Blast { at: m.at + Vec3::Y, power: 2.2 });
                run.wrecks.push((m.tag, m.at, m.yaw));
                (m.rotor, m.tilt, m.job) = (-1., Vec2::new(0.16, 0.34), Job::Parked);
            }
            continue;
        }
        match m.job {
            Job::Hunt => {
                m.rotor = 1.;
                let target = p.eye();
                let to = target - m.at;
                // The searchlight finds whoever stands in it; in a fight the crew knows where to look.
                let beam = run.beam - m.at;
                let lit = to.normalize().dot(beam.normalize()) > 0.988 && to.length() < 70.;
                // Nobody is seen through a mountain.
                let clear = to.length() < 95. && !indoors(here(), p.at.xz()) && nav.clear_line(m.at - Vec3::Y, target);
                let alert = fighting || run.alarm || m.unseen < 12.;
                if clear && (lit || (alert && m.aware > 0.99)) {
                    m.aware = (m.aware + dt * if lit { 1.1 * (1. - 0.35 * p.crouch) } else { 1. }).min(1.);
                    if m.aware >= 1. {
                        if m.unseen > 12. {
                            fx.play("spotted", 0.6, 0.8);
                            run.raise = true;
                        }
                        (m.seen, m.unseen) = (target, 0.);
                    }
                } else {
                    m.unseen += dt;
                    if m.unseen > 3. {
                        m.aware = (m.aware - dt * 0.12).max(0.);
                    }
                }
                let hot = m.unseen < 12.;
                let (centre, r, up, pace) = if hot { (m.seen.xz(), 27., 17., 12.) } else { (m.centre, 34., 21., 9.) };
                let from = m.at.xz() - centre;
                let angle = from.x.atan2(from.y) + 0.45;
                let place = centre + Vec2::new(angle.sin(), angle.cos()) * r;
                let want = Vec3::new(place.x, elevation(place.x, place.y).max(elevation(m.at.x, m.at.z)) + up, place.y);
                let goal = (want - m.at).clamp_length_max(pace);
                m.velocity += (goal - m.velocity) * ease(0.9, dt);
                m.at += m.velocity * dt;
                let face = if hot { (m.seen - m.at).xz() } else { m.velocity.xz() };
                let turn = (face.x.atan2(face.y) - m.yaw + PI).rem_euclid(TAU) - PI;
                m.yaw += turn.clamp(-1.1 * dt, 1.1 * dt);
                let local = Quat::from_rotation_y(-m.yaw) * m.velocity;
                m.tilt += (Vec2::new(local.z * 0.022, -local.x * 0.03) - m.tilt) * dt * 2.;
                // Where the light falls: on the player once found, otherwise sweeping ahead of the flight.
                let sweep = time.elapsed_secs() * 0.8;
                let search = centre + Vec2::new((sweep * 0.7).sin(), sweep.cos()) * 17.;
                let spot = if hot { m.seen } else { ground(search) };
                run.beam = if run.beam == Vec3::ZERO { spot } else { run.beam.lerp(spot, ease(if hot { 3. } else { 1.1 }, dt)) };
                m.timer -= dt;
                if playing && hot && turn.abs() < 0.5 && clear && m.timer <= 0. && p.health > 0. {
                    if m.rounds == 0 {
                        m.rounds = 14;
                    }
                    m.rounds -= 1;
                    m.timer = if m.rounds == 0 { 2.6 + fx.dice.roll() } else { 0.085 };
                    let gun = m.at + Quat::from_rotation_y(m.yaw) * Vec3::new(0., 0.4, 3.6);
                    let landed = fx.dice.roll() < (0.24 - to.length() * 0.0022) * (1. - 0.4 * p.crouch) * if p.driving.is_some() { 0.6 } else { 1. };
                    let spread = fx.dice.spread() * if landed { 0.3 } else { 5. };
                    let end = target + spread - Vec3::Y * if landed { 0.2 } else { 0.8 };
                    fx.muzzle(gun, (end - gun).normalize(), 0.9);
                    fx.tracer(gun, end, true);
                    let shot = fx.take("ak_far", 2);
                    fx.play_at(&shot, gun, 0.8, 30.);
                    if landed {
                        fx.play("thud", 0.8, 1.);
                        p.hurt(7., gun);
                    } else {
                        let q = end.xz();
                        fx.impact(ground(q), Vec3::Y, crate::fx::Surface::Earth);
                    }
                }
            }
            Job::Lift { flies } => {
                let pad = ground(m.centre);
                let holding = run.hold;
                if *phase.get() == Phase::Outro {
                    // Up, nose down, and away.
                    m.timer += dt;
                    let t = (m.timer - 2.4).max(0.);
                    m.rotor = 1.;
                    let away = (m.centre - Vec2::ZERO).normalize_or(Vec2::Y);
                    let turn = (away.x.atan2(away.y) - m.yaw + PI).rem_euclid(TAU) - PI;
                    // It goes forward only once it faces away, or it crosses the rooftops of the base.
                    m.yaw += turn.clamp(-0.5 * dt, 0.5 * dt) * smoothstep(t, 1., 3.);
                    m.velocity += (Vec3::new(m.yaw.sin(), 0., m.yaw.cos()) * 14. * smoothstep(t, 2., 5.) * turn.cos().max(0.) + Vec3::Y * 6. * smoothstep(t, 0., 3.) - m.velocity) * dt;
                    m.at += m.velocity * dt;
                    m.tilt += (Vec2::new(0.16 * smoothstep(t, 1.5, 4.), 0.02 * (t * 1.3).sin()) - m.tilt) * dt * 2.;
                } else {
                    m.timer = 0.;
                    if flies {
                        // It needs its last 22 seconds to come in, whatever the holding time is.
                        // Before that it is already on its way, far off.
                        let due = ((holding.0 - (holding.1 - 22.5)) / 22.).min(1.);
                        if (due - m.along).abs() > 0.3 {
                            (m.along, m.speed) = (due, 0.);
                        }
                        // When the player steps away the clock stops, but a helicopter does not stop dead in the air.
                        m.speed += ((due - m.along) * 25. - m.speed * 10.) * dt;
                        m.along += m.speed * dt;
                        let t = if m.along > 0.999 { 1. } else { m.along };
                        let near = if t > 0. { 1. - (1. - t).powf(2.2) } else { 2.2 * t };
                        let from = Vec2::new(pad.x, pad.z).normalize_or(Vec2::Y);
                        let start = pad + Vec3::new(from.x, 0., from.y) * 150. + Vec3::Y * 60.;
                        let flat = start.lerp(pad, near);
                        // It rises before a ridge and sinks after it, never steeper than this.
                        // Measured at places that stand still, or the ridge would come nearer in jumps.
                        let far = 150. * (1. - near);
                        let clear = (-20..=20).map(|i| ((far / 5.).round() + i as f32) * 5.).map(|d| elevation(pad.x + from.x * d, pad.z + from.y * d) - (d - far).abs() * 0.7).fold(pad.y, f32::max);
                        let down = smoothstep(t, 0.55, 1.);
                        let height = (clear + (pad.y - clear) * down + 26. * (1. - down) + 12. * (1. - t)).max(elevation(flat.x, flat.z));
                        let last = m.at;
                        m.at = if holding.1 == 0. { start + Vec3::Y * 150. } else { Vec3::new(flat.x, if t >= 1. { pad.y } else { height }, flat.z) };
                        let speed = if dt > 0. && last.distance(m.at) < 5. { last.distance(m.at) / dt } else { 0. };
                        let turn = ((-from.x).atan2(-from.y) - m.yaw + PI).rem_euclid(TAU) - PI;
                        m.yaw += if t < 0.7 { turn } else { 0. };
                        m.tilt += (Vec2::new(-0.012 * speed.min(14.) * smoothstep(t, 0.3, 0.7) * (1. - smoothstep(t, 0.9, 1.)), 0.) + settle(m.at.xz(), m.yaw) * smoothstep(t, 0.96, 1.) - m.tilt) * dt * 2.;
                        (m.arrived, m.rotor) = (t.max(0.), 1.);
                    } else {
                        // Standing there cold: the crew brings the engines up while the player holds.
                        m.rotor = if holding.1 > 0. { (holding.0 / holding.1).clamp(0., 1.) } else { 0. };
                        m.at = pad;
                        m.arrived = m.rotor;
                    }
                }
            }
            _ => {}
        }
        // The downwash blows dust off the ground.
        let height = m.at.y - floor;
        if height < 13. && m.rotor > 0.5 {
            m.dust -= dt;
            if m.dust <= 0. {
                m.dust = 0.07;
                let a = fx.dice.roll() * TAU;
                let q = m.at.xz() + Vec2::new(a.sin(), a.cos()) * (3.5 + fx.dice.roll() * 5.);
                let out = Vec3::new(a.sin(), 0.12, a.cos());
                let thick = 0.4 * (1. - height / 13.) * m.rotor;
                let dust = if snowy(here()) { LinearRgba::new(0.55, 0.59, 0.65, thick) } else { LinearRgba::new(0.5, 0.4, 0.28, thick) };
                fx.gust(ground(q) + Vec3::Y * 0.9, out * 7., dust);
            }
        }
    }
}

/// Turns wheels, rotors, lights and camera heads the way the machines move.
fn animate(
    mut commands: Commands,
    time: Res<Time>,
    look: Res<Look>,
    run: Res<Run>,
    mut machines: Query<(&Machine, &Parts, &mut Transform)>,
    mut moved: Query<(&mut Transform, &mut Visibility), Without<Machine>>,
    eyes: Query<&Eye>,
    mut shown: Local<Vec<(u32, usize)>>,
) {
    for (m, parts, mut t) in &mut machines {
        t.translation = m.at;
        t.rotation = Quat::from_rotation_y(m.yaw) * Quat::from_rotation_x(m.tilt.x) * Quat::from_rotation_z(m.tilt.y);
        for (i, (wheel, radius, rest)) in parts.wheels.iter().enumerate() {
            if let Ok((mut w, _)) = moved.get_mut(*wheel) {
                // Springs let each wheel follow the ground on its own.
                let hub = *t * *rest;
                w.translation = *rest + Vec3::Y * (elevation(hub.x, hub.z) + radius - hub.y).clamp(-0.42, 0.18);
                w.rotation = Quat::from_rotation_y(if i < 2 { m.steer } else { 0. }) * Quat::from_rotation_x(m.rolled / radius);
            }
        }
        // Turned on from where it stands, so that speeding up never jumps.
        let spin = time.delta_secs() * 31. * m.rotor.max(0.).powi(2);
        let fast = m.rotor > 0.55;
        if let Some((mut r, mut v)) = parts.rotor.and_then(|e| moved.get_mut(e).ok()) {
            r.rotation = (r.rotation * Quat::from_rotation_y(spin)).normalize();
            *v = Visibility::Inherited;
        }
        if let Some((mut r, _)) = parts.tail.and_then(|e| moved.get_mut(e).ok()) {
            r.rotation = (r.rotation * Quat::from_rotation_x(spin * 2.7)).normalize();
        }
        for disc in &parts.discs {
            if let Ok((_, mut v)) = moved.get_mut(*disc) {
                *v = if fast { Visibility::Inherited } else { Visibility::Hidden };
            }
        }
    }
    let off = run.eyes_off || !run.power;
    for eye in &eyes {
        if let Some((mut head, _)) = eye.head.and_then(|e| moved.get_mut(e).ok()) {
            head.rotation = Quat::from_rotation_y(eye.yaw);
        }
        let lamp = if eye.dead || off { 3 } else if eye.aware > 0.99 || eye.rest > 0. { 2 } else if eye.aware > 0.05 { 1 } else { 0 };
        let i = shown.iter().position(|s| s.0 == eye.id).unwrap_or_else(|| {
            shown.push((eye.id, 9));
            shown.len() - 1
        });
        if shown[i].1 != lamp && eye.head.is_some() {
            shown[i].1 = lamp;
            commands.entity(eye.lamp).insert(MeshMaterial3d(look.lamps[lamp].clone()));
        }
    }
    if eyes.is_empty() {
        shown.clear();
    }
}

/// Security cameras sweep their ground, follow what they notice and raise the alarm.
fn watch(time: Res<Time>, nav: Res<Nav>, mut run: ResMut<Run>, p: Res<Player>, mut fx: Fx, mut eyes: Query<&mut Eye>, mut soldiers: Query<(&mut Soldier, &GlobalTransform)>) {
    let dt = time.delta_secs().min(0.05);
    if run.eyes_off || !run.power {
        for mut eye in &mut eyes {
            eye.aware = 0.;
        }
        return;
    }
    for mut eye in &mut eyes {
        let eye = &mut *eye;
        if eye.dead {
            eye.aware = 0.;
            continue;
        }
        eye.clock += dt;
        eye.rest = (eye.rest - dt).max(0.);
        let to = p.eye() - eye.at;
        let yaw = eye.face + eye.yaw;
        let view = Quat::from_rotation_y(yaw) * Quat::from_rotation_x(0.32) * Vec3::Z;
        let range = 25. * (1. - 0.25 * p.crouch);
        let sees = to.length() < range && to.normalize().dot(view) > 0.88 && nav.clear_line(eye.at, p.eye());
        let near = 1. - to.length() / range;
        eye.aware = (eye.aware + dt * if sees { 0.4 + 0.9 * near } else { -0.3 }).clamp(0., 1.);
        // It follows what it is noticing, otherwise it sweeps from side to side and waits a moment at each end.
        let sweep = (eye.clock * 0.55).sin() * 1.25;
        let goal = if eye.aware > 0.25 && sees { (to.x.atan2(to.z) - eye.face + PI).rem_euclid(TAU) - PI } else { sweep.clamp(-0.95, 0.95) };
        eye.yaw += (goal.clamp(-1.3, 1.3) - eye.yaw).clamp(-0.9 * dt, 0.9 * dt);
        if sees {
            eye.spotted = true;
            eye.beep -= dt;
            if eye.beep <= 0. {
                eye.beep = 0.5 - 0.35 * eye.aware;
                fx.play("beep", 0.3, 0.9 + 0.3 * eye.aware);
            }
        }
        if eye.aware >= 1. && eye.rest == 0. {
            eye.rest = 9.;
            run.raise = true;
            fx.play("spotted", 0.6, 1.);
            for (mut s, t) in &mut soldiers {
                let close = t.translation().distance(p.at) < 45.;
                if let (Role::Guard(g), true) = (&mut s.role, close) {
                    if g.alert != Alert::Fight {
                        g.investigate(p.at);
                    }
                }
            }
        }
    }
}

fn tick_charges(mut commands: Commands, time: Res<Time>, mut damage: ResMut<Damage>, mut run: ResMut<Run>, mut fx: Fx, mut charges: Query<(Entity, &mut Charge, &Transform)>) {
    for (e, mut c, t) in &mut charges {
        c.fuse -= time.delta_secs();
        c.beep -= time.delta_secs();
        if c.beep <= 0. {
            c.beep = (c.fuse * 0.14).clamp(0.08, 0.7);
            fx.play_at("beep", t.translation, 0.6, 7.);
        }
        if c.fuse <= 0. {
            let at = t.translation;
            damage.blasts.push(Blast { at: at + Vec3::Y * 0.4, power: c.power });
            damage.hits.push((None, at, 5000.));
            run.fires.push(at);
            run.noises.push((at, 80.));
            commands.entity(e).try_despawn();
        }
    }
}

/// Engine sounds follow how hard the machine works; everything falls silent outside the game.
fn hum(machines: Query<&Machine>, mut sinks: Query<(&mut SpatialAudioSink, &ChildOf), With<Noise>>, p: Res<Player>) {
    for (mut sink, body) in &mut sinks {
        let Ok(m) = machines.get(body.parent()) else { continue };
        let running = match m.kind {
            Kind::Heli => m.rotor > 0.05 && m.at.y < 190.,
            _ => m.burning.is_none() && (matches!(m.job, Job::Drive { .. }) || m.speed.abs() > 0.2 || p.driving.is_some() && m.at.distance(p.at) < 4.),
        };
        if running == sink.is_muted() {
            sink.toggle_mute();
        }
        if running {
            sink.set_speed(match m.kind {
                Kind::Heli => 0.35 + 0.65 * m.rotor.max(0.),
                Kind::Truck => 0.62 + m.speed.abs() * 0.055,
                // The jeep changes up twice on its way to top speed.
                Kind::Jeep => 0.8 + (m.speed.abs() % 6.) * 0.11 + m.speed.abs() * 0.02,
            });
        }
    }
}
fn quiet(mut sinks: Query<&mut SpatialAudioSink, With<Noise>>) {
    for mut sink in &mut sinks {
        if !sink.is_muted() {
            sink.toggle_mute();
        }
    }
}

/// Points the gunship's searchlight; kept apart because the light hangs under the machine.
pub fn point_beam(run: Res<Run>, stage: Res<Stage>, machines: Query<&Transform, (With<Machine>, Without<Beam>)>, mut beams: Query<(&mut Transform, &mut SpotLight, &ChildOf), With<Beam>>) {
    for (mut t, mut light, body) in &mut beams {
        let Ok(b) = machines.get(body.parent()) else { continue };
        let to = b.to_matrix().inverse().transform_point3(run.beam) - t.translation;
        if to.length() > 0.5 {
            t.look_to(to, Vec3::Z);
        }
        // In daylight the beam would not show.
        light.intensity = if stage.0 >= Some(3) { 26_000_000. } else { 0. };
    }
}
/// Fires and smoke where things burn.
pub fn burn(time: Res<Time>, run: Res<Run>, p: Res<Player>, mut fx: Fx, machines: Query<&Machine>, mut wait: Local<f32>) {
    *wait -= time.delta_secs();
    if *wait > 0. {
        return;
    }
    *wait = 0.22;
    let wrecks = machines.iter().filter(|m| m.burning.is_some() && m.rotor <= 0.).map(|m| m.at + Vec3::Y * 1.2);
    let places: Vec<Vec3> = wrecks.chain(run.fires.iter().copied()).filter(|q| q.distance(p.at) < 160.).collect();
    for at in places {
        fx.plume(at + Vec3::Y * 0.8, LinearRgba::new(0.05, 0.045, 0.04, 0.6), 1.9, 0.9);
        if at.distance(p.at) < 70. {
            fx.flame(at);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn roads_are_clear_and_can_be_followed() {
        for (mission, m) in crate::story::MISSIONS.iter().enumerate() {
        let nav = Nav::new(Some(mission));
        assert!(crate::places::land(mission + 1).roads.contains_key(m.carrier));
        for name in crate::places::land(mission + 1).roads.keys().copied() {
            let way = road(name);
            let total = length(&way);
            assert!(sample(&way, 0.).distance(way[0]) < 0.01 && sample(&way, total).distance(*way.last().unwrap()) < 0.05);
            let mut s = 0.;
            while s < total {
                let q = sample(&way, s);
                assert!(!nav.blocked(q, 1.2), "mission {}: {name} runs into something at {q}", mission + 1);
                s += 1.;
            }
        }
        }
    }
}
