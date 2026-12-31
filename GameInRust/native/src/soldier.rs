//! Enemy soldiers: waves, movement, cover, shooting and dying.
use crate::{
    fx::Fx,
    game::{Game, Phase, Player, lob},
    grip::{self, Body},
    nav::Nav,
    radio::Who,
    rig::{Motion, Rig},
    story::{Run, Stage},
    places::elevation,
    world::{ease, smoothstep},
};
use bevy::{gltf::GltfMaterialName, prelude::*, world_serialization::WorldInstanceReady};
use std::{collections::HashMap, f32::consts::{PI, TAU}};

pub const SPAWNS: [(f32, f32); 22] = [
    (-2., 0.), (5., -9.), (-11., 4.), (16., 3.), (-17., -14.), (9., 15.), (0., 14.), (-6., -5.), (14., -17.), (-12., 18.), (19., -17.),
    (-19., 19.), (20., 20.), (-20., -19.), (23., -8.), (1., -14.), (-24., 8.), (22., 23.), (-23., -12.), (12., 19.), (25., -22.), (-22., 19.),
];

#[derive(PartialEq, Clone, Copy)]
enum Mode {
    Advance,
    /// Out in the open and shooting, until it is their turn to move.
    Hold,
    /// Running to a place, then fighting from it.
    Cover,
}

#[derive(Debug, PartialEq, Clone, Copy)]
pub enum Alert {
    Calm,
    /// Going to look at something seen or heard.
    Search,
    Fight,
}
/// What a mission guard knows and does when nobody is shooting.
pub struct Guard {
    pub id: u32,
    pub alert: Alert,
    /// How sure they are that they see the player, 0 to 1.
    pub awareness: f32,
    /// Where they last saw or heard something.
    pub goal: Vec3,
    /// Stands on a tower and never leaves it.
    pub fixed: bool,
    /// Seen by the player at least once.
    pub spotted: bool,
    /// Their death has been dealt with.
    pub counted: bool,
    /// Their rifle is on the ground as something to pick up.
    pub searched: bool,
    /// What they last let the others know about how things stand.
    told: Alert,
    home: Vec2,
    face: f32,
    route: Vec<Vec2>,
    leg: usize,
    wait: f32,
    look: f32,
    /// How long they have been looking around, and which way they started.
    scan: Option<(f32, f32)>,
    unseen: f32,
    to_alarm: f32,
    /// Places still to look at before giving up.
    sweeps: u32,
}
impl Guard {
    pub fn new(id: u32, home: Vec2, face: f32, route: Vec<Vec2>, fixed: bool) -> Self {
        Self {
            id, alert: Alert::Calm, awareness: 0., goal: Vec3::ZERO, fixed, spotted: false, counted: false, searched: false, told: Alert::Calm, home, face, route, leg: 0, wait: 0.,
            look: id as f32 * 1.7, scan: None, unseen: 0., to_alarm: 1.5, sweeps: 1,
        }
    }
    pub fn investigate(&mut self, point: Vec3) {
        (self.alert, self.goal, self.scan) = (Alert::Search, point, None);
    }
    fn fight(&mut self, player: Vec3, delay: f32) {
        if self.alert != Alert::Fight {
            (self.alert, self.awareness, self.spotted, self.to_alarm, self.unseen) = (Alert::Fight, 1., true, delay, 0.);
            self.goal = player;
        }
    }
}
pub enum Role {
    Wave,
    Guard(Guard),
    /// Someone on the player's side: follows once freed or met. Only a mission's `ally` shoots.
    Friend(Who),
}
impl Role {
    /// Carries no rifle.
    pub fn bare(&self) -> bool {
        matches!(self, Role::Friend(who) if !matches!(who, Who::David | Who::Farah))
    }
}
/// Whose soldiers these are, which decides what they wear.
#[derive(Clone, Copy, PartialEq)]
pub enum Side {
    Raiders,
    Arctic,
    Seven,
    Meridian,
    Horizon,
    /// The general himself.
    Soren,
}
/// What someone wears: the model, and for those who share one, a tint for the uniform and one for helmet and gear.
type Dress = (&'static str, Option<[Vec3; 2]>);
fn dress(role: &Role, side: Side) -> Dress {
    let dyed = |body: &'static str, cloth: Vec3, gear: Vec3| (body, Some([cloth, gear]));
    match (role, side) {
        (Role::Friend(Who::Kestrel), _) => ("kestrel", None),
        (Role::Friend(Who::Elena), _) => ("elena", None),
        (Role::Friend(Who::Tanya), _) => ("tanya", None),
        (Role::Friend(Who::Farah), _) => ("farah", None),
        (Role::Friend(Who::David), _) => ("david", None),
        (Role::Friend(Who::Hale), _) => ("hale", None),
        (Role::Friend(Who::Noah), _) => ("noah", None),
        (Role::Friend(Who::Fighter), _) => dyed("guard", Vec3::new(0.85, 0.62, 0.42), Vec3::new(0.8, 0.62, 0.45)),
        (Role::Guard(_), Side::Arctic) => ("arctic", None),
        (Role::Guard(_), Side::Seven) => ("seven", None),
        (Role::Guard(_), Side::Soren) => dyed("meridian", Vec3::new(2.1, 2.1, 2.25), Vec3::new(1.3, 1.3, 1.35)),
        // Black, and the same in a warm brown.
        (Role::Guard(_), Side::Meridian) => ("meridian", None),
        (Role::Guard(_), Side::Horizon) => dyed("meridian", Vec3::new(1.75, 1.45, 1.1), Vec3::new(1.25, 1.1, 0.95)),
        _ => ("guard", None),
    }
}
/// The tinted copies of shared uniforms' materials, made once for each colour.
#[derive(Resource, Default)]
struct Dyes(HashMap<(AssetId<StandardMaterial>, u32), Handle<StandardMaterial>>);

#[derive(Component)]
pub struct Soldier {
    pub role: Role,
    pub hp: f32,
    pub yaw: f32,
    at: Vec3,
    mode: Mode,
    mode_timer: f32,
    settled: bool,
    timer: f32,
    flank: Option<f32>,
    strafe: f32,
    strafe_timer: f32,
    /// Shots left in the burst being fired.
    burst: u32,
    /// In the middle of one.
    firing: bool,
    route: Vec<Vec2>,
    route_timer: f32,
    /// There was no way there at the last look.
    lost: bool,
    /// How fast they are turning.
    spin: f32,
    cover: Vec2,
    /// Where they step out to from cover to shoot; the same place when they can shoot over it.
    peek: Vec2,
    /// How long they have had the player in view: the first shots go wide.
    sighted: f32,
    /// Badly hit, and has already pulled back for it.
    pulled_back: bool,
    /// Hit or nearly hit: wants cover at once.
    scared: bool,
    /// Speed over the ground, which builds up and dies away.
    vel: Vec2,
    pub flee: Option<(Vec3, f32)>,
    /// Seconds until they can see again after a flash.
    pub dazed: f32,
    kick: f32,
    flinch: f32,
    shots: u32,
    loading: f32,
    /// Seconds since the fatal hit.
    fall: Option<f32>,
    /// Something to say, in this many seconds, and how high their voice is.
    words: Option<(&'static str, f32)>,
    voice: f32,
    /// Where the rifle of a fallen soldier lies, once it is someone else's to take.
    dropped: Option<Vec2>,
    /// Which death it is, and how much of its way over the ground there is room for.
    death: (usize, f32),
    /// The sound of their gun from a distance.
    report: &'static str,
    /// What the grips call it.
    gun: &'static str,
    model: Entity,
    rifle: Entity,
    /// Its magazine, and where its model says the muzzle and the end of the stock are, once it is there.
    magazine: Option<Entity>,
    ends: [Option<Vec3>; 2],
    /// The body at three levels of detail.
    /// Colours of their cloth and markings, for those who wear a dyed uniform.
    dye: Option<[Vec3; 2]>,
    looks: Vec<(usize, Entity)>,
    /// For checks: moves in a wide circle at this speed and does nothing else; -1 stands, -2 aims, -3 aims kneeling, -4 aims and reloads again and again, -5 turns on the spot.
    drill: f32,
}

pub struct SoldierPlugin;
impl Plugin for SoldierPlugin {
    fn build(&self, app: &mut App) {
        app.add_observer(build_rig)
            .add_observer(fit_gun)
            .init_resource::<Dyes>()
            .add_systems(Update, (think, separate, animate).chain().run_if(in_state(Phase::Playing).or_else(in_state(Phase::Intro))))
            .add_systems(Update, drag_bodies.after(think).run_if(in_state(Phase::Playing)))
            .add_systems(Update, animate.run_if(in_state(Phase::Over).or_else(in_state(Phase::Outro))));
    }
}

pub fn spawn_wave(commands: &mut Commands, assets: &AssetServer, nav: &Nav, game: &mut Game, player: &Player, fx: &mut crate::fx::Dice) {
    game.wave += 1;
    let count = (game.wave * 2 + 1).min(9);
    // They come from out of sight and not from close by, as long as there are such places.
    let mut places: Vec<(bool, Vec3)> = SPAWNS
        .iter()
        .map(|(x, z)| nav.free(Vec2::new(*x, *z)))
        .map(|q| Vec3::new(q.x, elevation(q.x, q.y), q.y))
        .filter(|at| at.distance(player.at) > 13.)
        .map(|at| (at.distance(player.at) < 17. || nav.clear_line_to(player.driving, at + Vec3::Y * 1.5, player.eye()), at))
        .collect();
    places.sort_by_key(|p| p.0);
    game.alive = 0;
    for (_, at) in places.into_iter().take(count as usize) {
        let yaw = fx.roll() * TAU;
        // Every third soldier swings wide to come at the player's side.
        spawn_soldier(commands, assets, at, yaw, game.alive, Side::Raiders, Role::Wave);
        game.alive += 1;
    }
    game.say(format!("WAVE {:02}", game.wave), format!("{} HOSTILES INBOUND", game.alive));
}

pub fn spawn_soldier(commands: &mut Commands, assets: &AssetServer, at: Vec3, yaw: f32, number: u32, side: Side, role: Role) {
    spawn_armed(commands, assets, at, yaw, number, side, role, None);
}
/// The same with a gun of choice: m4a1, ak, mp5 or m110.
#[allow(clippy::too_many_arguments)]
pub fn spawn_armed(commands: &mut Commands, assets: &AssetServer, at: Vec3, yaw: f32, number: u32, side: Side, role: Role, gun: Option<&'static str>) {
    let scene = |name: &str| WorldAssetRoot(assets.load(GltfAssetLabel::Scene(0).from_asset(format!("models/{name}.glb"))));
    let (look, dye) = dress(&role, side);
    let body = commands.spawn((Transform::from_translation(at).with_rotation(Quat::from_rotation_y(yaw)), Visibility::Hidden)).id();
    let model = commands.spawn((scene(&format!("characters_{look}")), Transform::default(), ChildOf(body))).id();
    let armed = if role.bare() { Visibility::Hidden } else { Visibility::Inherited };
    // Marksmen hold the towers; most of the others carry an AK and some an MP5.
    let gun = gun.unwrap_or(match &role {
        Role::Guard(g) if g.fixed => "m110",
        Role::Guard(g) if g.id % 5 == 4 => "mp5",
        Role::Guard(_) => "ak",
        _ => ["m4a1", "ak"][number as usize % 2],
    });
    let file = if gun == "m4a1" { "rifle".into() } else { format!("gun_{gun}") };
    let rifle = commands.spawn((scene(&file), Transform::default(), armed, ChildOf(body))).id();
    // Spreads out the soldiers' timing, so they do not move as one.
    let odd = (number as f32 * 0.618).fract();
    let side = if odd < 0.5 { -1. } else { 1. };
    commands.entity(body).insert(Soldier {
        role,
        hp: 100.,
        yaw,
        at,
        mode: Mode::Advance,
        mode_timer: 0.,
        settled: false,
        timer: 1. + odd,
        // One in three goes straight at the player, the others take a side each.
        flank: [None, Some(1.), Some(-1.)][number as usize % 3],
        sighted: 0.,
        pulled_back: false,
        drill: 0.,
        strafe: side,
        strafe_timer: 1.,
        burst: 3,
        firing: false,
        route: vec![],
        route_timer: odd * 0.4,
        lost: false,
        spin: 0.,
        cover: Vec2::ZERO,
        peek: Vec2::ZERO,
        scared: false,
        vel: Vec2::ZERO,
        flee: None,
        dazed: 0.,
        kick: 0.,
        flinch: 0.,
        shots: 0,
        loading: 0.,
        fall: None,
        death: (0, 1.),
        dropped: None,
        words: None,
        voice: 0.9 + 0.17 * odd,
        report: match gun {
            "m110" => "marksman_far",
            "mp5" => "smg_far",
            "ak" => "ak_far",
            _ => "rifle_far",
        },
        gun,
        model,
        rifle,
        magazine: None,
        ends: [None; 2],
        dye,
        looks: vec![],
    });
}

fn build_rig(
    ready: On<WorldInstanceReady>,
    mut commands: Commands,
    parents: Query<&ChildOf>,
    mut soldiers: Query<&mut Soldier>,
    nodes: Query<(Option<&Name>, &Transform, Option<&Children>, Option<(&MeshMaterial3d<StandardMaterial>, Option<&GltfMaterialName>)>)>,
    mut materials: ResMut<Assets<StandardMaterial>>,
    mut dyes: ResMut<Dyes>,
) {
    let Ok(body) = parents.get(ready.entity).map(|p| p.parent()) else { return };
    let Ok(mut soldier) = soldiers.get_mut(body) else { return };
    if ready.entity != soldier.model {
        return;
    }
    let mut list: Vec<(Entity, Option<usize>, String, Transform)> = vec![];
    let mut stack = vec![(ready.entity, None)];
    while let Some((entity, parent)) = stack.pop() {
        let Ok((name, transform, children, mesh)) = nodes.get(entity) else { continue };
        if let (Some((worn, part)), Some([cloth, marks])) = (mesh, soldier.dye) {
            let tone = if part.is_some_and(|n| n.0.starts_with("Gear")) { marks } else { cloth };
            let key = (worn.0.id(), Color::linear_rgb(tone.x, tone.y, tone.z).to_linear().as_u32());
            if !dyes.0.contains_key(&key) {
                if let Some(mut copy) = materials.get(&worn.0).cloned() {
                    copy.base_color = Color::linear_rgb(tone.x, tone.y, tone.z);
                    let made = materials.add(copy);
                    dyes.0.insert(key, made);
                }
            }
            if let Some(dyed) = dyes.0.get(&key) {
                commands.entity(entity).try_insert(MeshMaterial3d(dyed.clone()));
            }
        }
        if let Some(i) = (0..3).find(|i| name.is_some_and(|n| n.ends_with(&format!("_lod{i}")))) {
            soldier.looks.push((i, entity));
        }
        let index = list.len();
        list.push((entity, parent, name.map(|n| n.to_string()).unwrap_or_default(), *transform));
        stack.extend(children.into_iter().flatten().map(|c| (*c, Some(index))));
    }
    match Rig::new(list, soldier.at, soldier.yaw, soldier.gun) {
        Some(mut rig) => {
            rig.fit(soldier.ends);
            commands.entity(body).try_insert((rig, Visibility::Inherited));
        }
        None => error!("the soldier model is missing bones"),
    }
}

/// Reads the places for the hands, the muzzle and the end of the stock from a gun that has just been loaded.
fn fit_gun(ready: On<WorldInstanceReady>, parents: Query<&ChildOf>, mut soldiers: Query<(&mut Soldier, Option<&mut Rig>)>, nodes: Query<(Option<&Name>, &Transform, Option<&Children>)>) {
    let Ok(body) = parents.get(ready.entity).map(|p| p.parent()) else { return };
    let Ok((mut soldier, rig)) = soldiers.get_mut(body) else { return };
    if ready.entity != soldier.rifle {
        return;
    }
    let mut stack: Vec<(Entity, Transform)> = nodes.get(ready.entity).ok().and_then(|n| n.2).into_iter().flatten().map(|c| (*c, Transform::IDENTITY)).collect();
    while let Some((entity, above)) = stack.pop() {
        let Ok((name, own, children)) = nodes.get(entity) else { continue };
        let at = above * *own;
        match name.map_or("", |n| n.as_str()) {
            "rifle_magazine" => soldier.magazine = Some(entity),
            "Muzzle" => soldier.ends[0] = Some(at.translation),
            "ShoulderAnchor" => soldier.ends[1] = Some(at.translation),
            node => grip::learn(Body::Third, soldier.gun, node, at),
        }
        stack.extend(children.into_iter().flatten().map(|c| (*c, at)));
    }
    if let Some(mut rig) = rig {
        rig.fit(soldier.ends);
    }
}

impl Soldier {
    /// For the automatic checks: what they are doing and how fast.
    pub fn status(&self) -> String {
        let doing = match self.mode {
            _ if !self.alive() => "dead",
            Mode::Advance => "advance",
            Mode::Hold => "hold",
            Mode::Cover if self.settled => "in cover",
            Mode::Cover => "running",
        };
        format!("{doing} {:.1}{}", self.vel.length(), if self.firing { " firing" } else { "" })
    }
    /// Where their rifle lies, told once the body is down.
    pub fn dropped(&self) -> Option<Vec2> {
        self.dropped
    }
    pub fn alive(&self) -> bool {
        self.fall.is_none()
    }
    /// The way they face, over the ground.
    pub fn facing(&self) -> Vec2 {
        Vec2::new(self.yaw.sin(), self.yaw.cos())
    }
    pub fn drill_at(&mut self, at: Vec3, speed: f32) {
        (self.at, self.drill) = (at, speed);
    }
    /// The same for a caller that asks on every frame: moves them only for a new drill, or once they are far from `at`.
    pub fn drill_as(&mut self, at: Vec3, drill: f32) {
        if self.drill != drill || self.at.xz().distance(at.xz()) > 6. {
            self.drill_at(at, drill);
        }
    }
    /// For checks: puts those on the player's side next to them.
    pub fn bring(&mut self, at: Vec3) {
        if matches!(self.role, Role::Friend(_)) {
            (self.at, self.route) = (at, vec![]);
        }
    }
    /// Plays a part in a scene: here, facing this way, with a hand on its way to something.
    pub fn act(&mut self, rig: &mut Rig, at: Vec3, yaw: f32, reach: Option<(usize, Vec3, f32)>, dt: f32) {
        self.act_low(rig, at, yaw, reach, false, dt);
    }
    /// The same, down on a knee if `crouch`.
    pub fn act_low(&mut self, rig: &mut Rig, at: Vec3, yaw: f32, reach: Option<(usize, Vec3, f32)>, crouch: bool, dt: f32) {
        (self.at, self.yaw, self.vel) = (at, yaw, Vec2::ZERO);
        rig.pose(Motion { at, yaw, unarmed: self.role.bare(), reach, crouch, ..default() }, dt);
    }
    /// Still standing and an enemy.
    pub fn hostile(&self) -> bool {
        self.alive() && !matches!(self.role, Role::Friend(_))
    }
    /// Distance along a ray to this soldier, and whether it meets the head.
    pub fn hit(&self, rig: &Rig, from: Vec3, dir: Vec3) -> Option<(f32, bool)> {
        let back = Quat::from_rotation_y(-self.yaw);
        let (o, d) = (back * (from - self.at), back * dir);
        rig.shapes().into_iter().filter_map(|(a, b, r, head)| ray_capsule(o, d, a, b, r).map(|t| (t, head))).min_by(|a, b| a.0.total_cmp(&b.0))
    }
    /// Picks a place nearby that hides them and that they can shoot from. `forward` asks for one nearer the player.
    fn take_cover(&mut self, nav: &Nav, ride: Option<Entity>, player: Vec3, taken: &[Vec2], forward: bool) -> bool {
        let q = self.at.xz();
        let now = q.distance(player.xz());
        let eye = |c: Vec2| Vec3::new(c.x, elevation(c.x, c.y) + 1.55, c.y);
        let (mut best, mut found) = (if forward { 15. } else { 12. }, false);
        let across = (q - player.xz()).normalize_or(Vec2::X).perp();
        for (lo, hi) in nav.solids.iter().map(|(lo, hi)| (lo, hi)).chain(nav.moving.iter().map(|(lo, hi, _)| (lo, hi))) {
            let (cx, cz) = ((lo.x + hi.x) / 2., (lo.z + hi.z) / 2.);
            for c in [Vec2::new(hi.x + 0.7, cz), Vec2::new(lo.x - 0.7, cz), Vec2::new(cx, hi.z + 0.7), Vec2::new(cx, lo.z - 0.7)] {
                let (d, left) = (c.distance(q), c.distance(player.xz()));
                // Those who flank take the places out on their side first.
                let d = d - if forward { self.flank.unwrap_or(0.) * (c - player.xz()).normalize_or_zero().dot(across) * 5. } else { 0. };
                if d >= best || left < 6. || (forward && (c.distance(q) < 2. || left > now - 1.5)) || taken.iter().any(|t| t.distance(c) < 1.4) || nav.blocked(c, 0.4) {
                    continue;
                }
                // Hidden when crouched...
                if !hides(nav, ride, c, player) {
                    continue;
                }
                // ...and able to shoot over it or from a step or two to the side.
                let across = (player.xz() - c).normalize_or(Vec2::X).perp();
                let peek = [0., 0.9, -0.9, 1.6, -1.6, 2.3, -2.3].iter().map(|o| c + across * *o).find(|s| !nav.blocked(*s, 0.4) && nav.clear_line_to(ride, eye(*s), player) && nav.clear_walk(c, *s));
                if peek.is_none() && forward {
                    continue;
                }
                (best, found) = (d, true);
                self.go(c, peek.unwrap_or(c));
            }
        }
        found
    }
    /// Runs to a place to fight from.
    fn go(&mut self, to: Vec2, peek: Vec2) {
        (self.cover, self.peek, self.mode, self.mode_timer, self.settled, self.route_timer) = (to, peek, Mode::Cover, 9.5, false, 0.);
    }
    /// Without cover to run to: a short rush of about five metres along the way to the player.
    fn rush(&mut self, nav: &Nav, known: Vec2) {
        let (mut at, mut left) = (self.at.xz(), 5.);
        for p in nav.route(at, known) {
            let d = at.distance(p);
            at = at.lerp(p, (left / d.max(0.01)).min(1.));
            left -= d;
            if left <= 0. {
                break;
            }
        }
        let spot = nav.free(at);
        self.go(spot, spot);
    }
    /// The death that fits where the shot came from, and whether the body has room to go with it.
    fn pick_death(&self, rig: &Rig, nav: &Nav, from: Vec3) -> (usize, f32) {
        let to = Quat::from_rotation_y(-self.yaw) * (from - self.at);
        let other = (self.at.x * 10.).abs() as usize % 2;
        let death = if rig.low > 0.5 {
            5
        } else if to.x < -to.z.abs() {
            4
        } else if to.z > 0. {
            other
        } else {
            2 + other
        };
        let travel = crate::moves::clips()[crate::moves::DEATH + death].travel;
        let end = self.at + Quat::from_rotation_y(self.yaw) * Vec3::new(travel.x, 0., travel.y) * 1.4;
        let fixed = matches!(&self.role, Role::Guard(g) if g.fixed);
        (death, if fixed || nav.blocked(end.xz(), 0.4) { 0.15 } else { 1. })
    }
    /// Applies damage. Returns true when it was fatal.
    pub fn wound(&mut self, damage: f32, player: Vec3, chance: f32) -> bool {
        self.hp -= damage;
        if self.hp <= 0. {
            self.fall = Some(0.);
            // Shot in the head, stabbed or blown up, there is no time to cry out.
            self.words = (damage < 100.).then_some(("death", 0.));
            return true;
        }
        self.flinch = 1.;
        self.timer += 0.4;
        self.words = Some(("hurt", 0.));
        if let Role::Guard(g) = &mut self.role {
            g.fight(player, 1.5);
            g.goal = player;
            if g.fixed {
                return false;
            }
        }
        self.scared |= chance < 0.7;
        if self.hp < 40. && !self.pulled_back {
            (self.scared, self.pulled_back, self.flank) = (true, true, None);
        }
        false
    }
    /// Steps toward a place, around whatever stands between. Returns the direction moved.
    fn walk(&mut self, nav: &Nav, goal: Vec2, speed: f32, dt: f32) -> Option<Vec2> {
        let q = self.at.xz();
        if q.distance(goal) < 0.25 {
            return None;
        }
        self.route_timer -= dt;
        // Close by, a new goal counts at once.
        let other = q.distance(goal) < 3. && self.route.last().is_some_and(|p| p.distance(goal) > 0.4);
        if self.route_timer <= 0. || !self.lost && (other || self.route.is_empty()) {
            self.route = nav.route(q, goal);
            // A search costs up to 6 ms on a long way, which hardly changes from one moment to the next.
            (self.route_timer, self.lost) = ((q.distance(goal) * 0.04).clamp(0.45, 2.), self.route.is_empty());
        }
        while self.route.first().is_some_and(|p| p.distance(q) < 0.25) {
            self.route.remove(0);
        }
        let next = self.route.first()?;
        // They slow down on the last few steps and swing round corners instead of snapping.
        let left = q.distance(*next);
        let top = if self.route.len() == 1 { speed.min(0.7 + 3.5 * left) } else { speed };
        let way = (*next - q).normalize_or_zero();
        self.push(nav, way * top, dt)
    }
    /// Speeds up or slows down towards this velocity and moves. Returns the direction moved.
    fn push(&mut self, nav: &Nav, want: Vec2, dt: f32) -> Option<Vec2> {
        self.vel = self.vel.move_towards(want, 14. * dt);
        let before = self.at.xz();
        let mut q = before;
        nav.slide(&mut q, self.vel * dt);
        if q.distance(before) < self.vel.length() * dt * 0.3 {
            // Caught on a corner the way only just clears: round it, on the open side.
            let on = self.vel.normalize_or_zero();
            if let Some(side) = [on.perp(), -on.perp()].into_iter().find(|s| !nav.blocked(before + *s * 0.25 + on * 0.3, 0.35)) {
                nav.slide(&mut q, side * self.vel.length() * dt);
            }
        }
        self.at = Vec3::new(q.x, elevation(q.x, q.y), q.y);
        let way = way(before, q, self.vel.length() * dt);
        if way.is_none() {
            self.vel = Vec2::ZERO;
        }
        way
    }
    /// A couple of steps to come to a stop.
    fn halt(&mut self, nav: &Nav, dt: f32) -> Option<Vec2> {
        if self.vel.length() > 0.05 { self.push(nav, Vec2::ZERO, dt) } else { None }
    }
    /// The body starts to turn, turns and settles; it has weight.
    fn turn(&mut self, to: f32, dt: f32) -> f32 {
        let delta = (to - self.yaw + PI).rem_euclid(TAU) - PI;
        let step = swing(delta, self.spin, dt);
        self.spin = step / dt.max(1e-4);
        self.yaw += step;
        delta.abs()
    }
    /// A guard's turn while no fight is on: stand, patrol, notice, go and look.
    fn watch(&mut self, g: &mut Guard, rig: &mut Rig, nav: &Nav, p: &Player, chance: f32, sharpness: f32, dt: f32) {
        let eye = self.at + Vec3::Y * 1.55;
        let to = p.eye() - eye;
        let range = p.noticed_from();
        let ahead = Vec2::new(self.yaw.sin(), self.yaw.cos()).dot(to.xz().normalize_or_zero());
        let sees = to.length() < range && (ahead > 0.707 || to.length() < 3.5) && nav.clear_line_to(p.driving, eye, p.eye());
        if sees {
            let clear = 1. - 0.8 * to.length() / range;
            let sharp = if g.alert == Alert::Search { 1.6 } else { 1. };
            g.awareness += dt * (0.25 + 1.1 * clear) * sharpness * sharp * if p.sprint > 0.5 { 1.4 } else { 1. } * (0.45 + 0.55 * p.lit);
            if g.awareness >= 1. {
                g.fight(p.eye(), 1.5);
                self.timer = self.timer.max(0.6);
            } else if g.awareness > 0.4 {
                g.investigate(p.eye());
            }
        } else {
            g.awareness = (g.awareness - dt * 0.2).max(0.);
        }
        let q = self.at.xz();
        let mut step = None;
        let mut aim = None;
        if g.alert == Alert::Search {
            if !g.fixed && g.scan.is_none() && q.distance(g.goal.xz()) > 1. {
                let goal = nav.free(g.goal.xz());
                step = self.walk(nav, goal, 2.4, dt);
            }
            if step.is_none() {
                // Rifle up, they sweep left and right once each before giving up.
                let (time, start) = g.scan.unwrap_or((0., if g.fixed { (g.goal.x - q.x).atan2(g.goal.z - q.y) } else { self.yaw }));
                aim = Some(if g.fixed { 0.35 } else { 0.05 });
                let off = self.turn(start + PI / 4. * (time * 1.6).sin(), dt);
                let time = if off < 0.2 { time + dt } else { time };
                g.scan = Some((time, start));
                if time > 4. && g.sweeps > 0 && !g.fixed {
                    // Not here: try somewhere close by.
                    g.sweeps -= 1;
                    // Each takes another direction, so that together they comb the area.
                    let a = g.id as f32 * 2.4 + g.sweeps as f32 * 1.3 + chance;
                    let next = nav.free(g.goal.xz() + Vec2::new(a.sin(), a.cos()) * (6. + chance * 7.));
                    (g.goal, g.scan) = (Vec3::new(next.x, elevation(next.x, next.y) + 1.5, next.y), None);
                } else if time > 4. {
                    g.sweeps = 1;
                    (g.alert, g.awareness, g.wait, g.scan) = (Alert::Calm, g.awareness.min(0.3), 0., None);
                }
            }
        } else if !g.route.is_empty() {
            if g.wait > 0. {
                g.wait -= dt;
                g.look += dt;
                self.turn(self.yaw + (g.look * 1.5).sin() * dt * 0.6, dt);
            } else {
                step = self.walk(nav, g.route[g.leg], 1.05, dt);
                if step.is_none() {
                    (g.leg, g.wait) = ((g.leg + 1) % g.route.len(), 1.5 + chance * 2.);
                }
            }
        } else if !g.fixed && q.distance(g.home) > 0.3 {
            step = self.walk(nav, g.home, 1.05, dt);
        } else {
            g.look += dt;
            self.turn(g.face + (g.look * 0.45).sin() * 0.65, dt);
        }
        if let Some(d) = step {
            self.turn(d.x.atan2(d.y), dt);
        } else if !g.fixed {
            self.halt(nav, dt);
        }
        self.flinch = (self.flinch - dt * 4.).max(0.);
        rig.pose(Motion { at: self.at, yaw: self.yaw, aim, flinch: self.flinch, floor: g.fixed.then_some(self.at.y), ..default() }, dt);
    }
    /// Those on the player's side keep a couple of paces behind, or wait where they have to stay.
    fn follow(&mut self, rig: &mut Rig, nav: &Nav, p: &Player, run: &mut Run, tie: Tie, dt: f32) {
        let Tie { fights: armed, led, along, aim, stay } = tie;
        // Two of them keep to different sides.
        let beside = if armed { 3.4 } else { 2.1 };
        let far = self.at.xz().distance(p.at.xz());
        let aboard = riding(self.at);
        // They run up and get in; only when it drives off without them they are in at once.
        if along && p.driving.is_some() && (aboard || far < 3. || far < if armed { 20. } else { 9. } && p.velocity.length() > 2.) {
            // In the jeep's back seat, behind its dark windows.
            self.at = p.at - SEAT;
            if led {
                run.pilot = p.at.xz();
            }
            rig.pose(Motion { at: self.at, yaw: self.yaw, unarmed: true, floor: Some(self.at.y), ..default() }, dt);
            return;
        }
        if aboard {
            // Out by the other doors, one behind the other.
            let out = (self.at.xz() - p.at.xz()).clamp_length_max(2.5);
            let row = out.perp() * if armed { 0.25 } else { -0.25 };
            let mut q = nav.free(self.at.xz() + out + row);
            if q.distance(self.at.xz()) < 1.7 {
                // Close to a wall there: they follow the player out.
                q = nav.free(p.at.xz() - out * 0.5 + row * 2.);
            }
            (self.at.x, self.at.z, self.vel, self.route) = (q.x, q.y, Vec2::ZERO, vec![]);
        }
        self.at.y = elevation(self.at.x, self.at.z);
        let to = p.at.xz() - self.at.xz();
        let mut step = None;
        if let Some((spot, face)) = stay {
            step = self.walk(nav, nav.free(spot), 3.4, dt);
            if let Some(way) = step {
                self.turn(way.x.atan2(way.y), dt);
            } else if aim.is_none() {
                self.turn(face, dt);
            }
        } else if along {
            // Once they stand they stay until the player is a few steps on.
            let slack = if self.vel.length() > 0.3 { 0.3 } else { 1.3 };
            let beside = if p.driving.is_some() { 0. } else { beside };
            if to.length() > beside + slack && aim.is_none_or(|_| to.length() > 9.) {
                step = self.walk(nav, nav.free(p.at.xz() - to.normalize() * beside), 3.2 + (to.length() - 5.).clamp(0., 3.9), dt);
            }
            let face = step.unwrap_or(to);
            if aim.is_none() || step.is_some() {
                self.turn(face.x.atan2(face.y), dt);
            }
        }
        if step.is_none() {
            self.halt(nav, dt);
        }
        if led {
            run.pilot = self.at.xz();
        }
        let aim = aim.filter(|_| step.is_none());
        rig.pose(Motion { at: self.at, yaw: self.yaw, unarmed: self.role.bare(), aim, kick: self.kick, ..default() }, dt);
    }
    /// Turns to the nearest soldier who is after the player and fires; returns how far up or down the rifle points.
    fn cover_player(&mut self, nav: &Nav, foes: &[(Entity, Vec3)], fx: &mut Fx, rig: &Rig, struck: &mut Vec<(Entity, f32, Vec3)>, dt: f32) -> Option<f32> {
        let eye = self.at + Vec3::Y * 1.45;
        self.kick = (self.kick - dt * 7.).max(0.);
        self.timer -= dt;
        let near = foes.iter().filter(|(_, at)| at.distance(self.at) < 38. && nav.clear_line(eye, *at + Vec3::Y * 1.3)).min_by(|a, b| a.1.distance(self.at).total_cmp(&b.1.distance(self.at)));
        let (foe, at) = *near?;
        let to = at + Vec3::Y * 1.2 - eye;
        self.turn(to.x.atan2(to.z), dt);
        let dir = to.normalize();
        if self.timer <= 0. && (dir.x.atan2(dir.z) - self.yaw).cos() > 0.99 {
            self.timer = if self.burst > 1 { self.timer.max(-dt) + 0.12 } else { 1.5 + fx.dice.roll() };
            self.burst = if self.burst > 1 { self.burst - 1 } else { 3 };
            self.kick = 1.;
            let muzzle = self.at + Quat::from_rotation_y(self.yaw) * rig.muzzle();
            let landed = fx.dice.roll() < (0.3 - to.length() * 0.005).max(0.08);
            let end = at + Vec3::Y * 1.2 + fx.dice.spread() * if landed { 0.2 } else { 2.2 };
            fx.muzzle(muzzle, dir, 0.6);
            fx.tracer(muzzle, end, false);
            let shot = fx.take(self.report, 2);
            fx.play_at(&shot, muzzle, 0.7, 15.);
            if landed {
                struck.push((foe, 30., self.at));
            }
        }
        Some((-dir.y).asin())
    }
}

/// How someone on the player's side stands to them.
struct Tie {
    fights: bool,
    /// Where they are counts for the objectives.
    led: bool,
    along: bool,
    aim: Option<f32>,
    /// Where they have to wait, and facing which way.
    stay: Option<(Vec2, f32)>,
}
fn ray_capsule(o: Vec3, d: Vec3, a: Vec3, b: Vec3, r: f32) -> Option<f32> {
    let (ba, oa) = (b - a, o - a);
    let (baba, bard, baoa) = (ba.dot(ba), ba.dot(d), ba.dot(oa));
    let (k2, k1, k0) = (baba - bard * bard, baba * oa.dot(d) - baoa * bard, baba * oa.dot(oa) - baoa * baoa - r * r * baba);
    let h = k1 * k1 - k2 * k0;
    if h < 0. {
        return None;
    }
    let t = (-k1 - h.sqrt()) / k2.max(1e-9);
    let y = baoa + t * bard;
    if y > 0. && y < baba {
        return (t > 0.).then_some(t);
    }
    let oc = if y <= 0. { oa } else { o - b };
    let (m, c) = (d.dot(oc), oc.dot(oc) - r * r);
    let h = m * m - c;
    (h > 0. && -m - h.sqrt() > 0.).then(|| -m - h.sqrt())
}

fn think(
    time: Res<Time>,
    nav: Res<Nav>,
    mut game: ResMut<Game>,
    mut player: ResMut<Player>,
    mut fx: Fx,
    stage: Res<Stage>,
    mut run: ResMut<Run>,
    mut soldiers: Query<(&mut Soldier, &mut Rig, Entity)>,
) {
    let dt = time.delta_secs().min(0.05);
    let p = player.eye();
    let here = p.xz();
    let run = &mut *run;
    // Someone who stays put behind cover gets a grenade sooner or later.
    if player.at.distance(run.camp.0) > 2.5 {
        run.camp = (player.at, 0.);
    }
    run.camp.1 += dt;
    run.lobbed = (run.lobbed - dt).max(0.);
    let bodies: Vec<Vec3> = soldiers.iter().filter(|(s, ..)| !s.alive()).map(|(s, ..)| s.at).collect();
    let mut seen_now = false;
    // Out of sight for long, the wave soldiers work their way towards where the player went.
    run.sight.1 += dt;
    if run.sight.1 > 7. {
        run.sight.0 = run.sight.0.move_towards(here, 4. * dt);
    }
    let pass = run.passed.take();
    let (noises, shouts, lures) = (std::mem::take(&mut run.noises), std::mem::take(&mut run.shouts), std::mem::take(&mut run.lures));
    if let Some((from, _)) = noises.iter().find(|(from, reach)| *reach > 20. && from.distance(player.at) < 4.) {
        run.sight = (from.xz(), run.sight.1.min(3.));
    }
    if !(noises.is_empty() && shouts.is_empty() && lures.is_empty()) {
        for (mut s, ..) in &mut soldiers {
            let at = s.at;
            let Role::Guard(g) = &mut s.role else { continue };
            // A guard's call brings the close ones into the fight and the next ones over to look.
            for (id, from) in &shouts {
                let d = from.distance(at);
                if g.id != *id && g.alert != Alert::Fight {
                    if d < 10. {
                        g.fight(player.eye(), 2.);
                    } else if d < 20. {
                        g.investigate(player.eye());
                        g.awareness = g.awareness.max(0.6);
                    }
                }
            }
            // A stone landing somewhere is worth a look, but nothing to shoot at.
            if let Some(q) = lures.iter().find(|q| q.distance(at) < 16. && g.alert != Alert::Fight) {
                g.investigate(*q);
                g.awareness = g.awareness.max(0.2);
            }
            for (from, reach) in &noises {
                let d = from.distance(at);
                if g.alert == Alert::Calm && d < reach * 0.4 {
                    g.fight(*from, 1.5);
                    run.shouts.push((g.id, at));
                } else if g.alert != Alert::Fight && d < *reach {
                    g.investigate(*from);
                    g.awareness = g.awareness.max(0.5);
                }
            }
        }
    }
    // Bodies are solid: walking into one pushes the player back.
    if player.driving.is_none() {
        for (s, ..) in &soldiers {
            if !s.alive() || (s.at.y - player.at.y).abs() > 1.5 {
                continue;
            }
            let away = player.at.xz() - s.at.xz();
            if away.length() < 1.1 && player.perched() {
                // Up there only the railing is in the way, not the tower itself.
                let q = away.normalize_or(Vec2::X) * (1.1 - away.length());
                player.at += Vec3::new(q.x, 0., q.y);
            } else if away.length() < 0.8 {
                let mut q = player.at.xz();
                nav.slide(&mut q, away.normalize_or(Vec2::X) * (0.8 - away.length()));
                (player.at.x, player.at.z) = (q.x, q.y);
            }
        }
    }
    // Those under the jeep stand in nobody's line of fire.
    let mates: Vec<(Entity, Vec3)> = soldiers.iter().filter(|(s, ..)| s.alive() && !riding(s.at)).map(|(s, _, e)| (e, s.at)).collect();
    let mut taken: Vec<Vec2> = soldiers.iter().filter(|(s, ..)| s.alive() && s.mode == Mode::Cover).map(|(s, ..)| s.cover).collect();
    // Half of them at most run at any time, while the others keep the player's head down.
    let fighters = soldiers.iter().filter(|(s, ..)| s.alive() && match &s.role { Role::Wave => true, Role::Guard(g) => !g.fixed && g.alert == Alert::Fight, Role::Friend(_) => false }).count();
    let mut running = soldiers.iter().filter(|(s, ..)| s.alive() && s.mode == Mode::Cover && !s.settled).count();
    // Only a few fire at the same moment; the others move and wait for their turn.
    let mut shooting = soldiers.iter().filter(|(s, ..)| s.alive() && s.firing).count();
    let mut lost = None;
    // Whom David may shoot at, and whom he has hit.
    let foes: Vec<(Entity, Vec3)> = soldiers.iter().filter(|(s, ..)| s.alive() && matches!(&s.role, Role::Guard(g) if g.alert == Alert::Fight)).map(|(s, _, e)| (e, s.at)).collect();
    let mut struck: Vec<(Entity, f32, Vec3)> = vec![];
    for (mut e, mut rig, me) in &mut soldiers {
        let e = &mut *e;
        if let Some((line, wait)) = e.words.take() {
            if wait > dt {
                e.words = Some((line, wait - dt));
            } else {
                fx.say(line, e.at + Vec3::Y * 1.6, e.voice);
            }
        }
        if let Some(fall) = e.fall {
            if fall == 0. {
                lost = Some(e.at);
                e.death = e.pick_death(&rig, &nav, player.at);
            }
            if fall < 4.5 {
                let fixed = matches!(&e.role, Role::Guard(g) if g.fixed);
                rig.pose(Motion { at: e.at, yaw: e.yaw, fall: Some((e.death.0, fall, e.death.1)), floor: fixed.then_some(e.at.y), ..default() }, dt);
                if rig.stepped {
                    let sound = fx.take("fall", 3);
                    fx.play_at(&sound, e.at, 0.8, 7.);
                }
            }
            if fall > 2.6 && e.dropped.is_none() && matches!(e.role, Role::Guard(_)) {
                // It slid out of the hand, clear of the body.
                let hand = rig.rifle.translation;
                let clear = hand + (hand - rig.hips()).with_y(0.).normalize_or(Vec3::X) * 0.45;
                e.dropped = Some((e.at + Quat::from_rotation_y(e.yaw) * clear).xz());
            }
            continue;
        }
        if e.drill < 0. {
            // Stands and looks round like a guard on a post, or aims at -2.
            e.yaw += (time.elapsed_secs() * 0.45).sin() * 0.3 * dt;
            let does = -e.drill as u32;
            if does == 4 {
                // Two seconds of reloading and one of aiming.
                e.loading = if e.loading <= -1. { 2.1 } else { e.loading - dt };
            } else if does == 5 {
                e.yaw += dt * 0.9;
            }
            rig.pose(Motion { at: e.at, yaw: e.yaw, aim: (2..5).contains(&does).then_some(0.03), crouch: does == 3, loading: e.loading.max(0.), unarmed: e.role.bare(), ..default() }, dt);
            continue;
        }
        if e.drill > 0. {
            let way = Quat::from_rotation_y(0.35 * dt) * e.facing().extend(0.).xzy();
            e.push(&nav, way.xz() * (e.drill % 10.), dt);
            e.yaw = way.x.atan2(way.z);
            rig.pose(Motion { at: e.at, yaw: e.yaw, aim: (e.drill > 10.).then_some(0.03), unarmed: e.role.bare(), ..default() }, dt);
            continue;
        }
        if let Role::Friend(who) = e.role {
            // An ally joins once they have been met and shoots at whoever is after the player. Bystanders only stand there.
            let m = stage.mission();
            let fights = m.and_then(|m| m.ally).filter(|a| a.0 == who);
            let led = m.is_some_and(|m| m.leads(who)) && fights.is_none();
            let along = fights.map_or(led && run.pilot_free, |a| run.task >= a.2);
            let aim = if along && fights.is_some() && player.driving.is_none() { e.cover_player(&nav, &foes, &mut fx, &rig, &mut struck, dt) } else { None };
            let stay = m.and_then(|m| m.waits(who, run.task)).map(|s| (Vec2::from(s.2), s.3));
            e.follow(&mut rig, &nav, &player, run, Tie { fights: fights.is_some(), led, along, aim, stay }, dt);
            continue;
        }
        if e.dazed > 0. {
            // Blind and deaf: they stand where they are, bent away from the light.
            e.dazed -= dt;
            (e.firing, e.sighted, e.mode) = (false, 0., Mode::Hold);
            e.yaw += (time.elapsed_secs() * 2.1 + e.voice * 9.).sin() * 0.9 * dt;
            let floor = matches!(&e.role, Role::Guard(g) if g.fixed).then_some(e.at.y);
            rig.pose(Motion { at: e.at, yaw: e.yaw, flinch: 0.75 + 0.25 * (time.elapsed_secs() * 5.).sin(), crouch: floor.is_none(), floor, ..default() }, dt);
            if e.dazed <= 0. {
                e.timer = e.timer.max(0.8);
            }
            continue;
        }
        let mut role = std::mem::replace(&mut e.role, Role::Wave);
        if let Role::Guard(g) = &mut role {
            if g.alert != g.told {
                let line = match (g.told, g.alert) {
                    (_, Alert::Fight) => Some("contact"),
                    (Alert::Fight, _) => Some("lost"),
                    (_, Alert::Search) => Some("what"),
                    _ => None,
                };
                (g.told, e.words) = (g.alert, line.map(|l| (l, 0.25)));
            }
            if g.alert != Alert::Fight {
                e.watch(g, &mut rig, &nav, &player, fx.dice.roll(), fx.level.aim(), dt);
                if rig.stepped && e.at.distance(player.at) < 25. {
                    let foot = fx.step();
                    fx.play_at(&foot, e.at, 0.2, 5.);
                }
                let eye = e.at + Vec3::Y * 1.55;
                let body = bodies.iter().find(|b| b.distance(e.at) < 15. && (**b - e.at).xz().normalize_or_zero().dot(e.facing()) > 0.6 && !run.found.iter().any(|f| f.distance(**b) < 0.6) && nav.clear_line(eye, **b + Vec3::Y * 0.6));
                if let Some(b) = body.filter(|_| g.alert == Alert::Calm) {
                    // A comrade on the ground: they call out, and everyone near starts looking.
                    run.found.push(*b);
                    run.shouts.push((g.id, e.at));
                    g.investigate(*b);
                    (g.awareness, g.sweeps, g.told) = (0.7, 3, Alert::Search);
                    e.words = Some(("body", 0.4));
                }
                if g.alert == Alert::Fight {
                    run.shouts.push((g.id, e.at));
                }
                e.role = role;
                continue;
            }
        }
        let fixed_post = matches!(&role, Role::Guard(g) if g.fixed);
        let eye = e.at + Vec3::Y * 1.4;
        let to = p - eye;
        let (dist, dir) = (to.length(), to.normalize());
        let visible = dist < if fixed_post { 110. } else { 60. } && nav.clear_line_to(player.driving, eye + Vec3::Y * 0.15, p);
        let pace = stage.0.map_or(2.9 + game.wave as f32 * 0.08, |m| 3.1 + m.min(6) as f32 * 0.08);
        // Wave soldiers tell each other where the player is. A guard only knows where they last saw them.
        if visible {
            if e.sighted == 0. {
                // A moment to take in what they see and bring the rifle up.
                e.timer = e.timer.max(0.55 / fx.level.aim() + fx.dice.roll() * 0.3);
                if stage.0.is_none() && e.words.is_none() {
                    e.words = Some(("contact", 0.2));
                }
            }
            e.sighted += dt;
        } else {
            e.sighted = (e.sighted - dt * 0.7).max(0.);
        }
        if visible && stage.0.is_none() {
            run.sight = (here, 0.);
        }
        let (mut known, mut since, mut fixed) = (run.sight.0, run.sight.1, false);
        if let Role::Guard(g) = &mut role {
            fixed = g.fixed;
            if visible {
                (g.goal, g.unseen) = (p, 0.);
                seen_now = true;
            }
            g.unseen += dt;
            g.to_alarm -= dt;
            run.raise |= g.to_alarm <= 0.;
            (known, since) = (g.goal.xz(), g.unseen);
            if g.unseen > 9. {
                g.investigate(g.goal);
                (g.awareness, g.sweeps) = (0.6, 3);
            }
        }
        e.role = role;
        e.flinch = (e.flinch - dt * 4.).max(0.);
        e.kick = (e.kick - dt * 7.).max(0.);
        e.loading = (e.loading - dt).max(0.);
        e.mode_timer -= dt;
        if let Some((from, way, far)) = pass {
            // A bullet close by makes them duck and think of cover.
            let chest = e.at + Vec3::Y * 1.2 - from;
            let along = chest.dot(way);
            if along > 0. && along < far + 2. && (chest - way * along).length() < 1.3 {
                (e.flinch, e.timer) = (e.flinch.max(0.6), e.timer.max(0.6));
                e.scared |= fx.dice.roll() < 0.5;
            }
        }
        if !fixed && run.camp.1 > 6. && run.lobbed == 0. && (8.0..25.).contains(&dist) && (visible || game.wave == 0) && stage.0.map_or(game.wave > 1, |_| true) && player.driving.is_none() {
            run.lobbed = 11. + fx.dice.roll() * 5.;
            lob(&mut fx, eye + dir * 0.4, player.at);
            e.words = Some(("frag", 0.));
        }
        let q = e.at.xz();
        let may_run = running < (fighters / 2).max(1);
        if std::mem::take(&mut e.scared) && !fixed && e.mode != Mode::Cover && e.take_cover(&nav, player.driving, p, &taken, false) {
            if e.words.is_none() {
                e.words = Some(("cover", 0.3));
            }
            running += 1;
            taken.push(e.cover);
        }
        // Behind cover they stay down between bursts and come up, or step out, to fire.
        let covered = e.mode == Mode::Cover && e.settled;
        if covered && e.timer > 0.8 && dist > 5. && visible && !hides(&nav, player.driving, e.cover, p) {
            // The player has got round it: find another.
            (e.scared, e.mode) = (true, Mode::Hold);
        }
        let covered = covered && e.mode == Mode::Cover;
        // Others keep firing at the spot where the player went out of sight, to pin them there.
        let pin = !visible && !fixed && since < 4.5 && dist > 7. && e.sighted > 0. && (covered || e.mode == Mode::Hold) && player.driving.is_none();
        let down = covered && (e.timer > 0.8 || e.loading > 0.);
        let mut step = None;
        // Rifle up, slowly round the last corners.
        let mut wary = false;
        if fixed {
            e.flee = None;
        } else if let Some((from, left)) = e.flee {
            let away = q + (q - from.xz()).normalize_or_zero() * 3.;
            step = e.walk(&nav, away, 4.2, dt);
            e.flee = (left > dt).then_some((from, left - dt));
        } else if e.mode == Mode::Cover && !e.settled {
            step = e.walk(&nav, e.cover, pace, dt);
            if step.is_none() {
                (e.settled, e.mode_timer) = (true, 4. + fx.dice.roll() * 3.);
            } else if e.mode_timer <= 0. {
                e.mode = Mode::Advance;
            }
        } else if covered {
            if dist < 5. && visible {
                // Found out: no use hiding any more.
                (e.mode, e.mode_timer) = (Mode::Hold, 2.);
            } else if e.mode_timer <= 0. && e.loading == 0. && !e.firing {
                e.mode = Mode::Advance;
            } else {
                let spot = if down { e.cover } else { e.peek };
                step = e.walk(&nav, spot, 1.5, dt);
            }
        } else if visible {
            if e.mode == Mode::Advance {
                // Their turn: on to the next cover, or a short rush where there is none. Otherwise they shoot from here.
                if may_run && dist > 8. {
                    if !e.take_cover(&nav, player.driving, p, &taken, true) {
                        e.rush(&nav, known);
                    }
                    running += 1;
                    taken.push(e.cover);
                } else {
                    (e.mode, e.mode_timer) = (Mode::Hold, 1.5 + fx.dice.roll() * 1.5);
                }
            } else if e.mode_timer <= 0. && !e.firing {
                e.mode = Mode::Advance;
            }
            // Close in, they take a few steps to a side now and then and stand again, so as not to be an easy target.
            e.strafe_timer -= dt;
            if e.strafe_timer <= 0. {
                (e.strafe, e.strafe_timer) = (if fx.dice.roll() < 0.4 { -e.strafe } else { e.strafe }, 2.4 + fx.dice.roll() * 2.);
            }
            // Too close, they give ground as well.
            let back = (5. - dist).clamp(0., 1.2);
            let aside = if e.strafe_timer < 1.1 { e.strafe } else { 0. };
            if e.mode == Mode::Hold && dist < 15. && !e.firing && e.loading == 0. && (aside != 0. || back > 0.) {
                step = e.push(&nav, Vec2::new(-dir.z, dir.x) * aside * 1.15 - dir.xz() * back * 1.15, dt);
                if step.is_none() && aside != 0. {
                    // Something is in the way there: next time the other side.
                    (e.strafe, e.strafe_timer) = (-e.strafe, 2.4 + fx.dice.roll() * 2.);
                }
            }
        } else if pin && e.mode == Mode::Hold && e.mode_timer > -2. {
        } else {
            e.mode = Mode::Advance;
            // Each has a place of their own round the last known one, or they would all end on one spot.
            let round = Vec2::from_angle(e.voice * 97.) * (2. + (e.voice * 31.).fract() * 2.5);
            let mine = if nav.clear_walk(known, known + round) { known + round } else { known };
            let mut goal = mine;
            if let Some(side) = e.flank {
                let wide = known + Vec2::new(-dir.z, dir.x) * side * 7.;
                if dist > 9. && !nav.blocked(wide, 0.5) {
                    goal = wide;
                }
            }
            wary = dist < 16.;
            if q.distance(goal) > 0.8 {
                step = e.walk(&nav, goal, if wary { 1.6 } else { pace }, dt);
            }
            if step.is_none() && goal != mine {
                // No way round on that side.
                e.flank = None;
            }
        }
        if step.is_none() && !fixed {
            step = e.halt(&nav, dt);
        }
        let spot = if visible { p } else { Vec3::new(known.x, elevation(known.x, known.y) + 1.3, known.y) };
        let (dist, dir) = ((spot - eye).length(), (spot - eye).normalize_or(Vec3::Z));
        let tracking = (visible || pin) && e.flee.is_none() && (e.mode != Mode::Cover || covered);
        // Standing, they face where they believe the player to be.
        let heading = if tracking { Some(dir.xz()) } else { step.or((dist > 1.8).then(|| dir.xz())) };
        if let Some(h) = heading {
            e.turn(h.x.atan2(h.y), dt);
        }
        let ready = tracking && !down && (dir.x.atan2(dir.z) - e.yaw).cos() > 0.995;
        rig.pose(
            Motion { at: e.at, yaw: e.yaw, aim: if ready { Some((-dir.y).asin().max(0.12 * smoothstep(dist, 2., 1.))) } else { wary.then_some(0.05) }, kick: e.kick, flinch: e.flinch, loading: e.loading, floor: fixed.then_some(e.at.y), crouch: down && q.distance(e.cover) < 0.6, ..default() },
            dt,
        );
        if rig.stepped && dist < 25. {
            let foot = fx.step();
            fx.play_at(&foot, e.at, 0.13 * e.vel.length(), 5.);
        }
        if down {
            e.timer -= dt;
            continue;
        }
        if !ready || e.loading > 0. {
            e.firing = false;
            e.timer = e.timer.max(if covered { 0.4 } else { 0.7 });
            continue;
        }
        e.timer -= dt;
        let muzzle = e.at + Quat::from_rotation_y(e.yaw) * rig.barrel();
        // Nobody fires through a comrade.
        let line = (spot - muzzle).normalize();
        let blocked = mates.iter().any(|(m, at)| {
            let to = *at + Vec3::Y * 1.2 - muzzle;
            let along = to.dot(line);
            *m != me && along > 0. && along < dist && (to - line * along).xz().length() < 0.5
        });
        // Pinning fire has to get at least most of the way there.
        let reach = if visible { dist } else { nav.wall_distance(muzzle, line, dist) };
        if e.timer > 0. || blocked || (visible && !nav.clear_line_to(player.driving, muzzle, p)) || reach < dist * 0.55 {
            continue;
        }
        if !fixed && !e.firing {
            if shooting >= 3 {
                e.timer = 0.25 + fx.dice.roll() * 0.5;
                continue;
            }
            shooting += 1;
        }
        // Bursts of three to five; a marksman takes one careful shot at a time.
        if fixed {
            e.timer = 2.3 + fx.dice.roll();
        } else if e.burst > 1 {
            // What is left of the frame counts, or slow frames would mean slow fire.
            (e.burst, e.timer, e.firing) = (e.burst - 1, e.timer.max(-dt) + 0.115, true);
        } else {
            e.firing = false;
            (e.burst, e.timer) = (3 + (fx.dice.roll() * 3.) as u32, 1.25 + fx.dice.roll() * 0.9 - game.wave as f32 * 0.1);
        }
        let p_runs = player.sprint > 0.5;
        let odds = if fixed { 0.55 - dist * 0.003 } else { (0.46 - dist * 0.014).max(0.07) } * fx.level.aim() * (1. - 0.3 * player.crouch) * if player.airborne { 0.75 } else { 1. } * (0.3 + e.sighted * 0.5).min(1.) * if p_runs { 0.75 } else { 1. };
        let landed = visible && fx.dice.roll() < odds.min(0.95);
        let end = if !visible {
            muzzle + (line + Vec3::new(fx.dice.roll() - 0.5, (fx.dice.roll() - 0.4) * 0.5, fx.dice.roll() - 0.5) * 0.07).normalize() * reach
        } else {
            p - dir * 0.5 - Vec3::Y * if landed { 0.15 } else { 0.88 }
        };
        // What misses a driver rings on the jeep.
        let end = if visible && !landed && player.driving.is_some() {
            let way = (end - muzzle).normalize();
            let q = muzzle + way * nav.wall_distance(muzzle, way, muzzle.distance(end));
            fx.clank(q, -way);
            q
        } else {
            end
        };
        e.kick = 1.;
        e.shots += 1;
        // After a burst the soldier reloads, often from behind something.
        if e.shots == if fixed { 6 } else { 18 } {
            (e.loading, e.shots) = (2.1, 0);
            e.words = Some(("reload", 0.2));
            e.scared |= fx.dice.roll() < 0.6;
        }
        let tip = e.at + Quat::from_rotation_y(e.yaw) * rig.muzzle();
        fx.muzzle(tip, dir, 0.6);
        fx.tracer(tip, end, true);
        let shot = fx.take(e.report, 2);
        fx.play_at(&shot, muzzle, 0.75, if fixed { 26. } else { 15. });
        if landed {
            fx.play("thud", 0.8, 1.);
            player.hurt(if fixed { 19. } else { 5.5 + game.wave as f32 * 0.5 } * fx.level.damage(), e.at);
        } else if dist > 3. {
            fx.play_at("whiz", p + (muzzle - p).normalize() * 0.7, 0.6, 3.);
        }
    }
    for (foe, damage, from) in struck {
        if let Ok((mut s, ..)) = soldiers.get_mut(foe) {
            s.wound(damage, from, 1.);
        }
    }
    if let Some(at) = lost {
        // The nearest comrade in the fight sees them go down.
        let fighting = soldiers.iter_mut().filter(|(s, ..)| s.alive() && s.at.distance(at) < 20. && match &s.role { Role::Wave => true, Role::Guard(g) => g.alert == Alert::Fight, Role::Friend(_) => false });
        if let Some((mut s, ..)) = fighting.min_by(|a, b| a.0.at.distance(at).total_cmp(&b.0.at.distance(at))) {
            s.words = Some(("down", 1.1));
        }
    }
    run.eyes_on_player = seen_now;
    if player.health <= 0. && game.over.is_none() {
        game.over = Some(false);
    }
}

/// Those who ride along are kept out of sight this far under the jeep.
const SEAT: Vec3 = Vec3::new(0., 5., 0.);
/// Whether someone rides along. Only the ground above them counts: the player may simply stand on a hill.
fn riding(at: Vec3) -> bool {
    at.y < elevation(at.x, at.z) - 3.
}
/// Whether something stands between the player's eyes and someone crouched here.
fn hides(nav: &Nav, ride: Option<Entity>, c: Vec2, player: Vec3) -> bool {
    let low = Vec3::new(c.x, elevation(c.x, c.y) + 0.8, c.y);
    nav.ray_from(ride, low, (player - low).normalize(), 200.) < low.distance(player) - 0.4
}
/// How far someone turns in this frame who has this far to go and turns this fast.
fn swing(delta: f32, spin: f32, dt: f32) -> f32 {
    let going = if spin * delta > 0. { spin.abs() } else { 0. };
    (delta.abs() * ease(9., dt)).min((going + 36. * dt).min(6.) * dt).copysign(delta)
}

/// Keeps soldiers from standing inside each other and from walking in a clump: they make room step by step.
fn separate(time: Res<Time>, nav: Res<Nav>, mut soldiers: Query<&mut Soldier>) {
    let dt = time.delta_secs().min(0.05);
    let mut pairs = soldiers.iter_combinations_mut();
    while let Some([mut a, mut b]) = pairs.fetch_next() {
        let gap = Vec2::new(a.at.x - b.at.x, a.at.z - b.at.z);
        let d = gap.length();
        if d >= 1.7 || (a.at.y - b.at.y).abs() > 2. || !a.alive() || !b.alive() {
            continue;
        }
        // On the move they keep further apart than side by side behind a wall.
        let space = if a.vel.length().min(b.vel.length()) > 0.5 { 1.7 } else { 0.9 };
        let push = if d < 0.001 { Vec2::X } else { gap / d } * ((space - d).max(0.) * ease(10., dt) / 2.).min(1.2 * dt);
        for (s, mut push) in [(&mut a, push), (&mut b, -push)] {
            // Those in the jeep would come up through its floor.
            if riding(s.at) || matches!(&s.role, Role::Guard(g) if g.fixed) {
                continue;
            }
            // Nobody is hurried along by the one behind, and whoever has someone in the way steps round them.
            let (on, pace) = (s.vel.normalize_or_zero(), s.vel.length() * dt);
            let against = push.dot(on);
            push -= on * against;
            if against < 0. {
                let side = if push.dot(on.perp()) < 0. { -on.perp() } else { on.perp() };
                push += on * against.max(-0.35 * pace) - side * against;
            }
            let mut q = Vec2::new(s.at.x, s.at.z);
            nav.slide(&mut q, push);
            s.at = Vec3::new(q.x, elevation(q.x, q.y), q.y);
        }
    }
}

/// The player takes hold of a body with E, pulls it along, and lets go with E.
fn drag_bodies(keys: Res<ButtonInput<KeyCode>>, mut p: ResMut<Player>, mut run: ResMut<Run>, mut soldiers: Query<(Entity, &mut Soldier)>) {
    let pressed = keys.just_pressed(KeyCode::KeyE) && run.body.is_some() && run.prompt == run.body;
    if let Some((_, mut s)) = p.drag.and_then(|e| soldiers.get_mut(e).ok()) {
        let to = s.at.xz() - p.at.xz();
        if pressed || p.busy() || p.airborne || to.length() > 3. {
            (p.drag, run.body) = (None, None);
            return;
        }
        let q = p.at.xz() + to.clamp_length_max(0.95);
        s.at = Vec3::new(q.x, elevation(q.x, q.y), q.y);
        s.fall = s.fall.map(|f| f.min(LIE - 40.));
        run.body = Some("PRESS E TO LET GO");
        return;
    }
    p.drag = None;
    let near = soldiers
        .iter()
        .filter(|(_, s)| s.fall.is_some_and(|f| f > 2.7 && f < LIE) && matches!(&s.role, Role::Guard(g) if !g.fixed) && s.at.distance(p.at) < 1.7)
        .min_by(|a, b| a.1.at.distance(p.at).total_cmp(&b.1.at.distance(p.at)))
        .map(|n| n.0);
    run.body = near.filter(|_| !p.busy() && !p.airborne).map(|_| "PRESS E TO DRAG THE BODY");
    if pressed {
        p.drag = near;
    }
}
/// Seconds a fallen guard stays.
const LIE: f32 = 60.;

fn animate(
    mut commands: Commands,
    time: Res<Time>,
    mut soldiers: Query<(Entity, &mut Soldier, &mut Rig)>,
    mut transforms: Query<&mut Transform, Without<Rig>>,
    mut bodies: Query<&mut Transform, With<Rig>>,
    view: Single<&GlobalTransform, With<crate::game::View>>,
    mut shown: Query<&mut Visibility>,
    radio: Res<crate::radio::Radio>,
) {
    for (entity, mut e, mut rig) in &mut soldiers {
        if let Role::Friend(who) = e.role {
            // A blink every four seconds or so, each at their own time.
            let t = (time.elapsed_secs() + who as u8 as f32 * 1.7) % 4.3;
            rig.speak(radio.mouth(who), 1. - smoothstep((t - 0.1).abs(), 0.03, 0.1));
        }
        rig.apply(&mut transforms);
        // The engine's own switch by distance (`VisibilityRange`) loses the shadow of models with a skeleton.
        let far = view.translation().distance(e.at);
        let look = if far < 14. { 0 } else if far < 28. { 1 } else { 2 };
        rig.near = look < 2;
        for (i, part) in &e.looks {
            if let Ok(mut v) = shown.get_mut(*part) {
                v.set_if_neq(if *i == look { Visibility::Inherited } else { Visibility::Hidden });
            }
        }
        if e.dropped.is_some() {
            // It is on the ground now, for the player to pick up.
            if let Ok(mut v) = shown.get_mut(e.rifle) {
                v.set_if_neq(Visibility::Hidden);
            }
        }
        if let Ok(mut rifle) = transforms.get_mut(e.rifle) {
            *rifle = rig.rifle;
        }
        if let Some(mut magazine) = e.magazine.and_then(|m| transforms.get_mut(m).ok()) && magazine.translation.y != rig.magazine {
            magazine.translation.y = rig.magazine;
        }
        let Ok(mut body) = bodies.get_mut(entity) else { continue };
        body.translation = e.at;
        body.rotation = Quat::from_rotation_y(e.yaw);
        let end = if matches!(e.role, Role::Guard(_)) { LIE } else { 14. };
        if let Some(fall) = &mut e.fall {
            // They go down, lie for a while and sink into the ground. Guards lie longer, for others to find or the player to hide.
            *fall += time.delta_secs();
            body.translation.y -= 0.7 * smoothstep(*fall, end, end + 3.);
            if *fall > end + 3. {
                commands.entity(entity).try_despawn();
            }
        }
    }
}

/// The direction of a step that was meant to be this long; none for a stop or a wall.
fn way(from: Vec2, to: Vec2, meant: f32) -> Option<Vec2> {
    (to - from).try_normalize().filter(|_| from.distance(to) >= meant * 0.05)
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn standing_still_has_no_direction() {
        let q = Vec2::new(35.119, -42.02);
        assert_eq!((way(q, q, 0.), way(q, q, 0.02), way(q, q + Vec2::X * 0.0004, 0.02)), (None, None, None));
        assert!((way(q, q + Vec2::Y * 0.02, 0.02).unwrap() - Vec2::Y).length() < 0.01);
    }
    #[test]
    fn a_body_turns_the_same_at_every_frame_rate() {
        let after = |rate: u32, seconds: f32| {
            let (mut left, mut spin, dt) = (3., 0., 1. / rate as f32);
            for _ in 0..(seconds * rate as f32) as u32 {
                let step = swing(left, spin, dt);
                // It never jumps and never swings past.
                assert!(step <= 6. * dt + 1e-5 && (step / dt - spin) <= 36. * dt + 1e-3 && step <= left);
                (left, spin) = (left - step, step / dt);
            }
            left
        };
        for t in [0.2, 0.5, 1.] {
            assert!((after(30, t) - after(120, t)).abs() < 0.13, "{t}: {} {}", after(30, t), after(120, t));
        }
        assert!(after(60, 1.) < 0.06);
    }
    #[test]
    fn only_those_in_the_jeep_ride_along() {
        for (i, m) in crate::story::MISSIONS.iter().enumerate() {
            crate::places::go_to(crate::places::place_of(Some(i)));
            for (x, z) in m.places() {
                // Wherever the player is, high or low, someone on their feet is not in the jeep.
                let at = Vec3::new(x, elevation(x, z), z);
                assert!(!riding(at) && riding(at - SEAT), "mission {}: {x} {z}", i + 1);
            }
        }
    }
    #[test]
    fn bullets_hit_capsules() {
        let (a, b) = (Vec3::new(0., 1., -5.), Vec3::new(0., 1.5, -5.));
        let t = ray_capsule(Vec3::new(0., 1.2, 0.), Vec3::NEG_Z, a, b, 0.2).unwrap();
        assert!((t - 4.8).abs() < 0.001);
        assert!(ray_capsule(Vec3::new(0., 1.2, 0.), Vec3::Z, a, b, 0.2).is_none());
        assert!(ray_capsule(Vec3::new(0.5, 1.2, 0.), Vec3::NEG_Z, a, b, 0.2).is_none());
        assert!(ray_capsule(Vec3::new(0., 1.65, 0.), Vec3::NEG_Z, a, b, 0.2).is_some());
    }
}
