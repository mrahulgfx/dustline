//! The player: moving, looking, weapons and grenades, plus the wave campaign's rules.
use crate::{
    arms::{self, Act, TYPED, Arm, ArmsView, Follow, Reload},
    grip::{self, Body, Fingers, Hold as Grasp, Place},
    attach::{self, Fit, Fitted, Loadout, GRIP, MAGAZINE, MUZZLE, OPTIC, SIDE, Worn},
    fx::{Fx, Hole, Particle, Surface},
    nav::Nav,
    probe::Probe,
    rig::Rig,
    machines::{Eye, Kind, Machine},
    soldier::{Alert, Role, Soldier, spawn_wave},
    story::{Run, Stage, Stagecraft},
    places::elevation,
    settings::Settings,
    world::{Loading, ease, smoothstep},
};
use bevy::{
    mesh::skinning::SkinnedMesh,
    camera::visibility::NoFrustumCulling,
    gltf::GltfMaterialName,
    input::mouse::{AccumulatedMouseMotion, AccumulatedMouseScroll},
    light::NotShadowCaster,
    picking::mesh_picking::ray_cast::{MeshRayCast, MeshRayCastSettings},
    prelude::*,
    window::{CursorGrabMode, CursorOptions},
    world_serialization::WorldInstanceReady,
};
use std::f32::consts::{PI, TAU};

#[derive(States, Default, Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub enum Phase {
    #[default]
    Title,
    /// A security camera shows the first objective.
    Intro,
    Playing,
    Paused,
    /// The camera leaves the finished mission.
    Outro,
    Over,
}

/// The player's camera.
#[derive(Component)]
pub struct View;
#[derive(Component)]
pub struct Arms;

pub struct GunSpec {
    pub label: &'static str,
    pub model: &'static str,
    automatic: bool,
    interval: f32,
    camera: f32,
    pub capacity: u32,
    aim_fov: f32,
    wave_reserve: u32,
    pub pistol: bool,
    /// How far guards hear a shot.
    carries: f32,
    pub damage: f32,
    reload: f32,
    /// Height of the sights above the gun's own middle.
    sight: f32,
    /// How hard it climbs, against the M4A1.
    climb: f32,
    /// How quickly it comes up to the eye, and back up after a sprint.
    raise: f32,
    /// Which way each shot of a burst pulls: right is positive. Learning it is the player's to do.
    pull: &'static [f32],
    sound: &'static str,
    /// The sound with a suppressor, for guns that take one.
    muffled: Option<&'static str>,
    /// Quiet as it is.
    quiet: bool,
    pub scope: bool,
    /// How many pellets leave the barrel at once.
    pellets: u32,
    /// Loaded one shell at a time, which a shot can interrupt.
    shells: bool,
}
const M4: GunSpec = GunSpec { label: "M4A1", model: "fp_m4a1", automatic: true, interval: 0.105, camera: 0.009, capacity: 30, aim_fov: 21., wave_reserve: 60, pistol: false, carries: 55., damage: 36., reload: 1.9, sight: 0.262, climb: 1., raise: 12., pull: &[0.1, 0.2, 0.5, 0.7, 0.5, -0.2, -0.6, -0.8, -0.5, 0.1, 0.6], sound: "rifle", muffled: Some("rifle_sd"), quiet: false, scope: false, pellets: 1, shells: false };
impl GunSpec {
    #[cfg(test)]
    pub fn reload_seconds(&self) -> f32 {
        self.reload
    }
}
/// The prompt beside a jeep.
pub const DRIVE: &str = "PRESS E TO DRIVE";
/// How long after its start a reload sound has its contact, as in art/sounds_real.py.
const LEAD: f32 = 0.06;
pub const RACK: usize = 8;
pub const GUNS: [GunSpec; RACK] = [
    M4,
    GunSpec { label: "P226", model: "fp_p226", automatic: false, interval: 0.21, camera: 0.014, capacity: 15, aim_fov: 6., wave_reserve: 15, pistol: true, carries: 35., damage: 34., sight: 0.139, raise: 15., pull: &[0.], sound: "pistol", muffled: Some("pistol_sd"), ..M4 },
    GunSpec { label: "AKM", model: "fp_ak", interval: 0.112, camera: 0.012, aim_fov: 17., wave_reserve: 30, carries: 60., damage: 44., reload: 1.95, sight: 0.286, climb: 1.4, raise: 10.5, pull: &[0.3, 0.8, 1.1, 1.2, 0.7, -0.4, -1.1, -1.3, -0.8, 0.3, 0.9], sound: "ak", muffled: Some("rifle_sd"), ..M4 },
    GunSpec { label: "MP5SD", model: "fp_mp5", interval: 0.078, camera: 0.005, aim_fov: 17., wave_reserve: 30, carries: 9., damage: 27., reload: 1.75, sight: 0.293, climb: 0.6, raise: 14., pull: &[-0.1, -0.3, -0.4, -0.1, 0.3, 0.4, 0.2], sound: "smg_sd", muffled: None, quiet: true, ..M4 },
    GunSpec { label: "M110", model: "fp_m110", automatic: false, interval: 0.3, camera: 0.02, capacity: 20, aim_fov: 56., wave_reserve: 10, carries: 24., damage: 96., reload: 2.1, sight: 0.262, climb: 2.2, raise: 8.5, pull: &[0.], sound: "marksman", muffled: None, quiet: true, scope: true, ..M4 },
    GunSpec { label: "DESERT EAGLE", model: "fp_eagle", automatic: false, interval: 0.34, camera: 0.03, capacity: 7, aim_fov: 9., wave_reserve: 14, pistol: true, carries: 65., damage: 78., reload: 1.8, sight: 0.145, climb: 2.6, pull: &[0.], sound: "eagle", muffled: None, ..M4 },
    GunSpec { label: "M1014", model: "fp_m1014", automatic: false, interval: 0.26, camera: 0.03, capacity: 7, aim_fov: 12., wave_reserve: 14, carries: 60., damage: 19., reload: 0.62, sight: 0.21, climb: 2.6, raise: 11., pull: &[0.], sound: "shotgun", muffled: None, pellets: 8, shells: true, ..M4 },
    GunSpec { label: "M249", model: "fp_m249", interval: 0.078, camera: 0.012, capacity: 100, aim_fov: 15., wave_reserve: 100, carries: 65., damage: 38., reload: 4.4, sight: 0.333, climb: 1.25, raise: 6.5, pull: &[0.2, 0.6, 0.9, 0.4, -0.5, -1., -0.7, 0.1, 0.8, 0.5, -0.4], sound: "lmg", muffled: None, ..M4 },
];
/// The size of what a pistol's barrel carries, against a rifle's.
const SMALL: f32 = 0.72;
/// How wide the pellets of a shotgun spread, in radians.
const SCATTER: f32 = 0.034;
/// A gun fires again once this little is left of a sprint.
const READY: f32 = 0.18;
/// How far the head goes to the side in a lean.
const LEAN: f32 = 0.42;
/// How far a suppressed shot is heard.
const HUSHED: f32 = 9.;

/// An explosion on its way: where, and how strong against a hand grenade's 1.
pub struct Blast {
    pub at: Vec3,
    pub power: f32,
}
/// What hits the machines this frame: which one (a blast reaches all of them), where and how hard.
#[derive(Resource, Default)]
pub struct Damage {
    pub hits: Vec<(Option<Entity>, Vec3, f32)>,
    pub blasts: Vec<Blast>,
}

#[derive(Resource, Clone)]
pub struct Game {
    pub wave: u32,
    /// How many there are, by difficulty.
    pub waves: u32,
    pub alive: u32,
    pub kills: u32,
    pub next_wave: f32,
    pub played: f32,
    pub banner: (String, String, f32),
    /// Set once the fight is decided: true when the outpost held.
    pub over: Option<bool>,
}
impl Default for Game {
    fn default() -> Self {
        Self { wave: 0, waves: 5, alive: 0, kills: 0, next_wave: 0.8, played: 0., banner: default(), over: None }
    }
}
impl Game {
    pub fn say(&mut self, title: impl Into<String>, line: impl Into<String>) {
        self.banner = (title.into(), line.into(), 2.2);
    }
}

/// What holds the player up.
#[derive(Clone, Copy, PartialEq)]
enum Hold {
    Ground,
    /// On a ladder, with the feet this high.
    Climb(usize, f32),
    /// On the platform above a ladder.
    Perch(usize),
    /// Down a cable: how far along, and how fast.
    Ride(usize, f32, f32),
    /// Over something low: from, to, how high, and how far along.
    Vault(Vec3, Vec3, f32, f32),
}

#[derive(Resource, Clone)]
pub struct Player {
    hold: Hold,
    /// The highest point of a jump or fall.
    peak: f32,
    /// Feet on the ground, before jumping.
    pub at: Vec3,
    pub yaw: f32,
    pub pitch: f32,
    pub health: f32,
    pub since_hurt: f32,
    pub hits_from: Vec<(Vec3, f32)>,
    pub crouch: f32,
    crouched: bool,
    pub airborne: bool,
    jump: f32,
    fall: f32,
    /// How far the knees give after landing, and what they still have to take.
    landing: f32,
    thud: f32,
    /// What is left between the eyes and where the feet suddenly are, on a ladder or a step, and how fast that closes.
    glide: Vec3,
    glide_speed: Vec3,
    /// How fast the knees bend and the body leans just now.
    bend: f32,
    leaning: f32,
    pub sprint: f32,
    pub motion: f32,
    bob: f32,
    pub aim: f32,
    pub recoil: f32,
    shake: f32,
    roll: f32,
    sway: Vec2,
    look: Vec2,
    /// Metres a second over the ground.
    pub velocity: Vec2,
    strafe: f32,
    /// The gun on a spring: pushed back, tipped up, twisted sideways.
    punch: Vec3,
    punch_speed: Vec3,
    /// Muzzle climb still to settle back once the trigger is let go.
    climb: f32,
    /// Recoil on its way into the view: sideways and up.
    push: Vec2,
    pub slot: usize,
    /// The gun to change to once this one is down.
    next: Option<usize>,
    /// How low the gun goes before it comes up again.
    stow: f32,
    /// What the view keeps of the last gun's sights, in degrees.
    refit: f32,
    pub ammo: [u32; RACK],
    pub reserve: [u32; RACK],
    pub owned: [bool; RACK],
    /// What is fixed to each gun, whether its light or laser is on, and whether the gun is held up to change that.
    pub fits: [Fit; RACK],
    pub lamp: bool,
    pub bench: bool,
    /// How far it is held up.
    pub shown: f32,
    /// Automatic guns set to one shot at a time.
    pub single: [bool; RACK],
    pub driving: Option<Entity>,
    /// Seconds of a slide left, and of a knife stroke.
    slide: f32,
    /// How far the view tips over in it.
    tip: f32,
    pub stab: f32,
    /// This strike goes straight ahead instead of across, and whom it will hit, unaware or not.
    thrust: bool,
    cut: Option<(Entity, bool)>,
    /// Seconds left of working on an objective by hand, where it is, and whether it is picked up.
    pub work: f32,
    pub work_at: Vec3,
    /// How long this work takes from start to end.
    pub work_for: f32,
    /// Where the eyes are while a computer is worked: close to its screen.
    pub desk: Option<Transform>,
    /// What the left hand does there.
    pub doing: Act,
    /// Seconds since a grenade was reached for, 0 without one, and which; seconds left of the injector and of fetching magazines.
    pub nade: f32,
    pub charge: usize,
    pub heal: f32,
    pub grab: f32,
    /// A guard close by has their back turned.
    pub behind: bool,
    pub reload: f32,
    /// This reload began with an empty gun, so the bolt has to be worked too.
    pub dry: bool,
    /// Shots since the trigger was last let go for a moment.
    burst: usize,
    /// How far the gun is turned over to be loaded, kept up from one shell to the next.
    tilt: f32,
    /// -1 to the left, 1 to the right, less where a wall is in the way.
    pub lean: f32,
    /// Where the aim wanders to, breath left to hold it with, and whether it ran out.
    drift: Vec2,
    air: f32,
    winded: bool,
    pub steady: bool,
    /// How far the gun is pushed down by a wall right in front.
    wall: f32,
    /// How well guards can see the player: 0 in the dark, 1 in daylight or under a lamp; and whether that matters here.
    pub lit: f32,
    pub night: bool,
    /// The body being dragged.
    pub drag: Option<Entity>,
    /// Until the next stone.
    thrown: f32,
    cooldown: f32,
    pub drawing: f32,
    pressed: bool,
    pub grenades: u32,
    pub smokes: u32,
    pub flashes: u32,
    /// What G throws: fragmentation, smoke or flash.
    pub held: usize,
    /// What is left of a flash in the eyes.
    pub dazzle: f32,
    pub hit: (f32, Color),
}
/// How long a strike with the knife takes.
const STAB: f32 = 0.62;
/// Fetching magazines from the ground, and when the injector works, in seconds from its start.
pub const GRAB: f32 = 0.85;
const EASED: (f32, f32) = (1.15, 1.55);
/// How long the hand is busy with an objective, and how much of that is left when it is done.
pub const WORK: f32 = 1.5;
/// A computer takes longer.
pub const DECODE: f32 = 3.6;
impl Default for Player {
    fn default() -> Self {
        Self {
            hold: Hold::Ground, peak: 0., at: Vec3::new(0., 0., 25.), yaw: 0., pitch: 0., health: 100., since_hurt: 10., hits_from: vec![], crouch: 0., crouched: false, airborne: false,
            jump: 0., fall: 0., landing: 0., thud: 0., glide: Vec3::ZERO, glide_speed: Vec3::ZERO, bend: 0., leaning: 0., sprint: 0., motion: 0., bob: 0., aim: 0., recoil: 0., shake: 0., roll: 0., sway: Vec2::ZERO, look: Vec2::ZERO,
            velocity: Vec2::ZERO, strafe: 0., punch: Vec3::ZERO, punch_speed: Vec3::ZERO, climb: 0., push: Vec2::ZERO,
            slot: 0, next: None, stow: 0., refit: 0., tip: 0., ammo: [30, 15, 30, 30, 20, 7, 7, 100], reserve: [120, 45, 0, 90, 0, 0, 0, 0], owned: [true, true, false, true, false, false, false, false], fits: Loadout::default().0, lamp: false, bench: false, shown: 0., single: [false; RACK], driving: None, slide: 0., stab: 0., thrust: false, cut: None, work: 0., work_at: Vec3::ZERO, work_for: WORK, desk: None, doing: Act::Press, nade: 0., charge: 0, heal: 0., grab: 0., behind: false, reload: 0., dry: false, burst: 0, tilt: 0., lean: 0., drift: Vec2::ZERO, air: 1., winded: false, steady: false, wall: 0., lit: 1., night: false, drag: None, thrown: 0., cooldown: 0., drawing: 0.35, pressed: false, grenades: 3, smokes: 2, flashes: 2, held: 0, dazzle: 0., hit: (0., Color::WHITE),
        }
    }
}
/// What is left of a distance, and its speed, pulled back by a spring that never overshoots: solved exactly, so frame rates agree.
fn spring_back<T: Copy + std::ops::Add<Output = T> + std::ops::Sub<Output = T> + std::ops::Mul<f32, Output = T>>(off: T, speed: T, pull: f32, dt: f32) -> (T, T) {
    let (pace, left) = (speed + off * pull, (-pull * dt).exp());
    ((off + pace * dt) * left, (speed - pace * (pull * dt)) * left)
}

impl Player {
    /// Where a thrown thing starts: short of a wall close in front, inside of which it would hang in the air.
    fn leaves_hand(&self, nav: &Nav, reach: Vec3) -> Vec3 {
        let (way, far) = (reach.normalize(), reach.length());
        self.eye() + way * (nav.ray(self.eye(), way, far + 0.05, false) - 0.05)
    }
    /// Standing or walking, not on a ladder, a cable or in the middle of a leap.
    pub fn on_foot(&self) -> bool {
        matches!(self.hold, Hold::Ground) && !self.airborne && self.driving.is_none()
    }
    pub fn eye(&self) -> Vec3 {
        let up = 1.68 - 0.56 * self.crouch + self.jump - 0.15 * self.landing * self.landing + self.bob.sin() * self.motion * (0.015 + 0.019 * self.sprint);
        self.at + self.glide + Vec3::Y * (up - 0.06 * self.lean.abs()) + Quat::from_rotation_y(self.yaw) * Vec3::X * LEAN * self.lean
    }
    /// Where the gun points: the aim wanders a little around where the player looks.
    pub fn facing(&self) -> Quat {
        Quat::from_euler(EulerRot::YXZ, self.yaw + self.drift.x, self.pitch + self.drift.y, 0.)
    }
    /// How far a shot may go astray, in radians. The crosshair opens by the same angle.
    pub fn spread(&self) -> f32 {
        let gun = &GUNS[self.slot];
        let hip = 0.005 + 0.013 * self.motion + 0.03 * self.airborne as u8 as f32 + 0.0018 * self.burst.min(6) as f32 + 0.02 * self.scope() as u8 as f32;
        // A laser shows where the gun points without the sights.
        let hip = if self.lamp && self.fits[self.slot][SIDE] == 2 { hip * 0.6 } else { hip };
        let aimed = if self.burst == 0 { 0. } else { 0.0003 } + 0.0035 * self.motion + 0.02 * self.airborne as u8 as f32;
        (hip + (aimed - hip) * smoothstep(self.aim, 0.5, 0.8)) * (1. - 0.35 * self.crouch) * gun.climb.sqrt()
    }
    /// How far away a guard notices the player.
    pub fn noticed_from(&self) -> f32 {
        18. * (1. - 0.25 * self.crouch) * (0.55 + 0.45 * self.lit)
    }
    /// Seconds the present reload takes from beginning to end.
    fn reload_time(&self) -> f32 {
        GUNS[self.slot].reload * if self.dry { 1.35 } else { 1. } * if self.fits[self.slot][MAGAZINE] == 1 { 1.15 } else { 1. }
    }
    pub fn capacity(&self, slot: usize) -> u32 {
        GUNS[slot].capacity * if self.fits[slot][MAGAZINE] == 1 { 3 } else { 2 } / 2
    }
    /// How quickly the gun comes up to the eye.
    pub fn raise(&self) -> f32 {
        let fit = self.fits[self.slot];
        GUNS[self.slot].raise * [1., 1.15, 1., 0.8][fit[OPTIC]] * if fit[GRIP] == 2 { 1.2 } else { 1. }
    }
    /// How hard it climbs and pulls.
    pub fn kick(&self) -> f32 {
        let fit = self.fits[self.slot];
        [if GUNS[self.slot].quiet { 0.85 } else { 1. }, 0.85, 0.75][fit[MUZZLE]] * if fit[GRIP] == 1 { 0.8 } else { 1. }
    }
    pub fn hushed(&self) -> bool {
        GUNS[self.slot].quiet || self.fits[self.slot][MUZZLE] == 1
    }
    /// How far guards hear a shot.
    pub fn noise(&self) -> f32 {
        let far = GUNS[self.slot].carries;
        match self.fits[self.slot][MUZZLE] { 1 => far.min(HUSHED), 2 => far * 1.2, _ => far }
    }
    /// Its sight is a telescope.
    pub fn scope(&self) -> bool {
        GUNS[self.slot].scope || self.fits[self.slot][OPTIC] == 3
    }
    /// A light in the hand gives the player away.
    pub fn torch(&self) -> bool {
        self.lamp && self.fits[self.slot][SIDE] == 1 && !self.busy()
    }
    /// How much narrower the view gets behind the sights.
    fn zoom(&self) -> f32 {
        match self.fits[self.slot][OPTIC] { 3 => 47., 2 if self.slot > 0 => GUNS[self.slot].aim_fov + 4., _ => GUNS[self.slot].aim_fov }
    }
    /// How many are left of what G throws.
    pub fn pouch(&self) -> u32 {
        [self.grenades, self.smokes, self.flashes][self.held]
    }
    /// For the editor: the left hand in the middle of something, `m` from 0 to 1.
    pub fn stage(&mut self, act: Option<Act>, reload: bool, m: f32) {
        let left = 1. - m.clamp(0.001, 0.999);
        (self.heal, self.grab, self.nade) = (0., 0., 0.);
        (self.stab, self.work, self.reload, self.cut) = (0., 0., if reload { left * self.reload_time() } else { 0. }, None);
        match act {
            Some(Act::Slash | Act::Thrust) => (self.stab, self.thrust) = (STAB * left, act == Some(Act::Thrust)),
            Some(Act::Heal) => self.heal = arms::HEAL * left,
            Some(Act::Grab) => self.grab = GRAB * left,
            Some(Act::Throw) => self.nade = (arms::READY + arms::THROWN) * (1. - left),
            Some(act) => (self.work, self.work_for, self.doing, self.desk) = (WORK * left, WORK, act, None),
            _ => {}
        }
        self.ammo[self.slot] = self.capacity(self.slot);
    }
    /// It counts from here on, and the hand goes back.
    pub fn worked(&self) -> f32 {
        self.work_for * if self.desk.is_some() { 0.18 } else { 0.4 }
    }
    /// How far the hand is in its movement with so much time left; at a computer it goes on typing.
    pub fn hand_at(&self, left: f32) -> f32 {
        let u = 1. - left / self.work_for.max(0.01);
        match u {
            _ if self.desk.is_none() => u,
            ..0.14 => u / 0.14 * 0.3,
            ..0.82 => 0.3 + ((u - 0.14) / 0.68 * 7.).fract() * TYPED,
            _ => 0.3 + TYPED + (u - 0.82) / 0.18 * (0.7 - TYPED),
        }
    }
    /// Both hands are on something other than the gun.
    pub fn hands_full(&self) -> bool {
        self.busy() || self.drag.is_some() || self.nade > 0. || self.work > self.work_for * 0.14
    }
    /// The ground jumps under their feet.
    pub fn jolt(&mut self, much: f32) {
        self.shake = self.shake.max(much);
    }
    /// Puts the feet somewhere else at once; the eyes follow in a moment.
    pub fn shift(&mut self, to: Vec3) {
        self.glide += self.at - to;
        self.at = to;
    }
    /// What happens to the body by itself: a jump comes down, the knees give, the eyes catch up with the feet.
    /// Returns how high the fall was when it ends.
    fn settle(&mut self, dt: f32) -> Option<f32> {
        let mut landed = None;
        if self.airborne {
            self.jump += self.fall * dt - 6.5 * dt * dt;
            self.fall -= 13. * dt;
            self.peak = self.peak.max(self.jump);
            if self.jump <= 0. {
                (self.jump, self.airborne, self.thud) = (0., false, 1.);
                landed = Some(self.peak);
            }
        }
        self.landing += (self.thud - self.landing) * ease(25., dt);
        self.thud = (self.thud - dt * 4.).max(0.);
        (self.glide, self.glide_speed) = spring_back(self.glide, self.glide_speed, 10., dt);
        landed
    }
    /// The gun settles after a shot, and what the shot does to the view reaches it over a few frames.
    fn spring(&mut self, dt: f32) {
        // In steps so small that every frame rate shows the same swing.
        let steps = (dt * 240.).ceil().max(1.);
        for _ in 0..steps as usize {
            self.punch_speed += (-190. * self.punch - 17. * self.punch_speed) * dt / steps;
            self.punch += self.punch_speed * dt / steps;
        }
        let now = self.push * ease(45., dt);
        self.push -= now;
        self.yaw += now.x;
        self.pitch = (self.pitch + now.y).min(1.25);
    }
    /// Lowers the gun as far as asked, then brings it up again.
    fn draw(&mut self, dt: f32) {
        if self.hands_full() {
            // It hangs while the hands are taken, and comes back up after.
            self.stow = 0.35;
        }
        if self.drawing < self.stow || self.hands_full() {
            self.drawing = (self.drawing + dt * 4.4).min(self.stow);
        } else {
            (self.stow, self.drawing) = (0., (self.drawing - dt).max(0.));
        }
        // A throw lowers it to 0.3 only.
        if let (0.3.., Some(slot)) = (self.drawing, self.next) {
            self.refit += self.aim * self.zoom();
            (self.slot, self.next, self.reload, self.aim, self.recoil, self.cooldown) = (slot, None, 0., 0., 0., 0.22);
        }
    }
    /// Speeds up or slows down towards this velocity and walks, along any wall in the way.
    fn stride(&mut self, nav: &Nav, goal: Vec2, rate: f32, dt: f32) {
        let before = self.velocity;
        self.velocity += (goal - before) * ease(rate, dt);
        let (from, step) = (self.at, (before + self.velocity) / 2. * dt);
        let mut q = from.xz();
        nav.slide(&mut q, step);
        // A wall takes the speed into it away, not the speed along it.
        let share = |moved: f32, meant: f32| if meant.abs() > 1e-6 { (moved / meant).clamp(0., 1.) } else { 1. };
        self.velocity *= Vec2::new(share(q.x - from.x, step.x), share(q.y - from.z, step.y));
        self.at = Vec3::new(q.x, elevation(q.x, q.y), q.y);
        let rise = self.at.y - from.y;
        if self.airborne {
            // The ground moves under the jump, the jump does not move with the ground.
            self.jump = (self.jump - rise).max(0.);
        } else if rise.abs() < 1.5 && rise.abs() > 0.05 + q.distance(from.xz()) * 1.2 {
            // A step is taken with the legs; anything higher is a new place.
            self.glide.y -= rise;
        }
    }
    /// Off any ladder, platform or cable.
    pub fn grounded(self) -> Self {
        Self { hold: Hold::Ground, airborne: false, jump: 0., fall: 0., glide: Vec3::ZERO, glide_speed: Vec3::ZERO, ..self }
    }
    /// Both hands are on a ladder or a cable.
    pub fn busy(&self) -> bool {
        self.driving.is_some() || matches!(self.hold, Hold::Climb(..) | Hold::Ride(..) | Hold::Vault(..))
    }
    /// On the platform of a tower.
    pub fn perched(&self) -> bool {
        matches!(self.hold, Hold::Perch(_))
    }
    /// Looking through a rifle scope.
    pub fn scoped(&self) -> bool {
        self.scope() && self.aim > 0.85
    }
    /// Takes a gun, or its rounds when the player already carries one.
    pub fn take(&mut self, slot: usize, rounds: u32) {
        self.owned[slot] = true;
        self.reserve[slot] += rounds;
    }
    /// Steps out beside it, or where there is room if a wall is there.
    pub fn leave_vehicle(&mut self, nav: &Nav, at: Vec3, yaw: f32) {
        self.driving = None;
        let q = nav.free(at.xz() + Vec2::from_angle(-yaw) * 2.);
        self.at = Vec3::new(q.x, elevation(q.x, q.y), q.y);
        self.velocity = Vec2::ZERO;
    }
    /// Something low straight ahead that the player can climb over, and where that ends.
    fn low_wall(&self, nav: &Nav, dir: Vec2) -> Option<(Vec3, f32)> {
        let q = self.at.xz();
        let near = nav.ray(self.at + Vec3::Y * 0.35, Vec3::new(dir.x, 0., dir.y), 1.1, true);
        let clear = nav.ray(self.at + Vec3::Y * 1.5, Vec3::new(dir.x, 0., dir.y), 3.2, true);
        if near >= 1.1 {
            return None;
        }
        let far = (6..16).map(|i| i as f32 * 0.2).find(|d| !nav.blocked(q + dir * *d, 0.36))?;
        let to = q + dir * far;
        // With room to stand and walk on, not squeezed against the next wall.
        (clear > far + 0.9).then(|| {
            // The lowest height at which the way over is open.
            let top = (4..15).map(|i| i as f32 * 0.1).find(|h| nav.ray(self.at + Vec3::Y * *h, Vec3::new(dir.x, 0., dir.y), 2., true) >= 1.9).unwrap_or(1.4);
            (Vec3::new(to.x, elevation(to.x, to.y), to.y), top)
        })
    }
    /// Moves on a ladder, platform or cable. Returns false on open ground.
    fn cling(&mut self, nav: &Nav, step: Vec2, jump: bool, dt: f32) -> bool {
        let beside = |l: &crate::world::Ladder, q: Vec2, way: Vec2| q.dot(way) > 1.2 && q.perp_dot(way).abs() < 0.45 && l.reach >= 0.;
        match self.hold {
            Hold::Ground => {
                let near = nav.ladders.iter().position(|l| {
                    let q = self.at.xz() - l.at;
                    (-0.1..0.5).contains(&q.dot(l.out)) && q.perp_dot(l.out).abs() < 0.6 && step.dot(l.out) < 0.
                });
                if let (Some(i), false) = (near, self.airborne) {
                    // The ground may lie higher than the foot of the ladder.
                    self.hold = Hold::Climb(i, self.at.y.clamp(nav.ladders[i].foot, nav.ladders[i].top));
                }
                return near.is_some() && !self.airborne;
            }
            Hold::Climb(i, y) => {
                // Moving toward the ladder climbs and moving away goes down, whichever way the player looks.
                let l = &nav.ladders[i];
                let toward = -step.dot(l.out) / (4.9 * dt).max(1e-4);
                let y = (y + toward.clamp(-1., 1.) * 2.2 * dt).clamp(l.foot, l.top);
                self.hold = Hold::Climb(i, y);
                let mut at = l.at + l.out * 0.45;
                // Up and down goes with the hands; only the step to the side is made up for.
                self.at.y = y;
                self.crouched = false;
                if y >= l.top && toward > 0.3 {
                    self.hold = Hold::Perch(i);
                    at = l.at - l.out * 0.9;
                } else if y <= l.foot && toward < -0.3 {
                    self.hold = Hold::Ground;
                    at = l.at + l.out * 0.6;
                }
                self.shift(Vec3::new(at.x, y, at.y));
            }
            Hold::Perch(i) => {
                let l = &nav.ladders[i];
                let middle = l.at - l.out * 1.75;
                let q = self.at.xz() + step - middle;
                let zip = l.zip.as_ref().filter(|z| beside(l, q, z.off) && !self.airborne);
                if zip.is_some() {
                    self.hold = Hold::Ride(i, 0., 1.5);
                    let z = l.zip.as_ref().unwrap();
                    self.shift(z.from - Vec3::Y * 2.18);
                } else if beside(l, q, l.out) && !self.airborne {
                    self.hold = Hold::Climb(i, l.top);
                } else {
                    let q = middle + q.clamp(Vec2::splat(-1.2), Vec2::splat(1.2));
                    self.at = Vec3::new(q.x, l.top, q.y);
                }
            }
            Hold::Vault(from, to, top, t) => {
                let t = t + dt / (0.38 + 0.16 * top);
                // The run carries on over the top.
                self.at = from.lerp(to, 0.6 * t.min(1.) + 0.4 * smoothstep(t, 0., 1.)) + Vec3::Y * top * 0.75 * (PI * t.min(1.)).sin();
                self.hold = Hold::Vault(from, to, top, t);
                if t >= 1. {
                    (self.hold, self.at, self.thud) = (Hold::Ground, to, 0.7);
                }
            }
            Hold::Ride(i, t, v) => {
                let z = nav.ladders[i].zip.as_ref().unwrap();
                let span = z.from.distance(z.to);
                let v = (v + dt * 7.).min(13.);
                let t = (t + v * dt / span).min(1.);
                self.at = z.from.lerp(z.to, t) - Vec3::Y * 2.18;
                self.hold = Hold::Ride(i, t, v);
                if jump || t >= 1. - 1.3 / span {
                    // Letting go: the player drops from where they hang.
                    let height = self.at.y - elevation(self.at.x, self.at.z);
                    self.hold = Hold::Ground;
                    self.velocity = (z.to - z.from).xz().normalize_or_zero() * v.min(4.);
                    self.at.y -= height;
                    if height > 0.05 {
                        (self.airborne, self.jump, self.peak, self.fall) = (true, height, height, 0.);
                    }
                }
            }
        }
        true
    }
    pub fn hurt(&mut self, damage: f32, from: Vec3) {
        self.health = (self.health - damage).max(0.);
        self.since_hurt = 0.;
        self.hits_from.push((from, 1.));
        if self.hits_from.len() > 3 {
            self.hits_from.remove(0);
        }
    }
}

#[derive(Component)]
pub struct Grenade {
    velocity: Vec3,
    fuse: f32,
    charge: Charge,
}
#[derive(Clone, Copy, PartialEq)]
enum Charge {
    Frag,
    Smoke,
    Flash,
    /// Only a stone, to make a noise where it lands; true until it has.
    Stone(bool),
}
#[derive(Component)]
struct FirstPerson(usize);
/// The moving parts of a first-person gun, by entity, with where they rest.
#[derive(Component)]
struct GunRig {
    magazine: Part,
    slide: Part,
    /// Left, then right.
    arms: [Arm; 2],
    /// Where the holds are from, and which edition of them.
    name: &'static str,
    edition: u32,
    /// Where the gun itself lies between the arms.
    gun: Vec3,
    /// The end of the barrel, seen from the arms and from the gun.
    muzzle: Vec3,
    socket: Vec3,
    /// The rear sight, and what makes the magazine longer.
    irons: Option<Entity>,
    /// What the hands and sleeves are drawn with.
    skin: Vec<Entity>,
    long: Vec3,
    stretch: Vec3,
}
#[derive(Clone, Copy)]
struct Part {
    entity: Entity,
    home: Vec3,
    turn: Quat,
    /// Where it turns about, seen from the gun.
    pivot: Vec3,
    /// Turns view directions into the part's parent's directions.
    basis: Quat,
}
/// What the picture of the gun remembers from one frame to the next.
#[derive(Default)]
struct Held {
    /// The gun to be seen, which is the old one until it is down, and what is on its muzzle.
    slot: usize,
    muzzle: usize,
    /// How far it is lowered out of sight.
    low: f32,
    at: Follow,
    turn: Follow,
    /// A reload that ended early leaves the old gun as it was.
    reload: Reload,
    /// The foregrip in use, and what the left hand comes from after a change.
    grip: usize,
    from: Option<(Grasp, f32)>,
    left: Option<Grasp>,
    trigger: f32,
    /// What is left of a throw, and the waiting time that gives it away.
    toss: f32,
    thrown: f32,
    scoped: bool,
    /// Both hands are on a grenade.
    nade: bool,
    /// The gun was to be seen on the last frame.
    out: bool,
    edition: u32,
    open: Fingers,
    knife: Fingers,
    grenade: Fingers,
}

pub struct GamePlugin;
impl Plugin for GamePlugin {
    fn build(&self, app: &mut App) {
        app.init_state::<Phase>()
            .init_resource::<Game>()
            .init_resource::<Player>()
            .init_resource::<Damage>()
            .init_resource::<ArmsView>()
            .add_observer(build_gun)
            .add_systems(PostStartup, spawn_guns)
            .add_systems(OnEnter(Phase::Playing), lock_mouse)
            .add_systems(OnExit(Phase::Playing), free_mouse)
            .add_systems(OnEnter(Phase::Title), title_view)
            .add_systems(Update, warm_guns)
            .add_systems(OnEnter(Phase::Intro), lower_guns)
            .add_systems(OnEnter(Phase::Outro), lower_guns)
            .add_systems(
                Update,
                (look_and_move, weapon, grenades, spread_smoke, explode, rules, place_camera, animate_gun, hold_things).chain().run_if(in_state(Phase::Playing)),
            )
            .add_systems(Update, fall_down.run_if(in_state(Phase::Over)))
            .add_systems(Update, pause.run_if(in_state(Phase::Playing)));
    }
}

fn lock_mouse(mut cursor: Single<&mut CursorOptions>, probe: Option<Res<Probe>>) {
    if probe.is_none() && !crate::calibrate::wanted() {
        cursor.visible = false;
        cursor.grab_mode = CursorGrabMode::Locked;
    }
}
fn free_mouse(mut cursor: Single<&mut CursorOptions>) {
    cursor.visible = true;
    cursor.grab_mode = CursorGrabMode::None;
}
fn lower_guns(guns: Query<(Entity, &GunRig), With<FirstPerson>>, held: Query<Entity, With<InHand>>, mut shown: Query<&mut Visibility>) {
    for (gun, rig) in &guns {
        // With a grenade the arms are shown by themselves, whatever becomes of their gun.
        for e in &rig.skin {
            if let Ok(mut on) = shown.get_mut(*e) {
                *on = Visibility::Inherited;
            }
        }
        if let Ok(mut on) = shown.get_mut(gun) {
            *on = Visibility::Hidden;
        }
    }
    for e in &held {
        if let Ok(mut on) = shown.get_mut(e) {
            *on = Visibility::Hidden;
        }
    }
}
/// Every gun is drawn once behind the logo, so that none is a flat shape when it is first raised.
fn warm_guns(loading: Res<Loading>, phase: Res<State<Phase>>, mut guns: Query<&mut Visibility, With<FirstPerson>>, mut done: Local<bool>) {
    if *done || *phase.get() != Phase::Title {
        return;
    }
    *done = loading.0;
    for mut shown in &mut guns {
        *shown = if loading.0 { Visibility::Hidden } else { Visibility::Inherited };
    }
}
/// The title looks out over the outpost with empty hands.
fn title_view(view: Single<(&mut Transform, &mut Projection), With<View>>, mut guns: Query<&mut Visibility, With<FirstPerson>>) {
    let (mut t, mut projection) = view.into_inner();
    *t = Transform::from_xyz(7.5, 3.1, 24.).with_rotation(Quat::from_euler(EulerRot::YXZ, 0.42, -0.04, 0.));
    if let Projection::Perspective(lens) = &mut *projection {
        lens.fov = 60f32.to_radians();
    }
    for mut shown in &mut guns {
        *shown = Visibility::Hidden;
    }
}
fn pause(keys: Res<ButtonInput<KeyCode>>, window: Single<&Window>, probe: Option<Res<Probe>>, mut next: ResMut<NextState<Phase>>) {
    if keys.just_pressed(KeyCode::Escape) || (!window.focused && probe.is_none()) {
        next.set(Phase::Paused);
    }
}

/// Everyone and everything placed for one game.
pub type Field = Or<(With<Soldier>, With<Grenade>, With<Stagecraft>, With<Hole>, With<Particle>)>;
/// Clears the field for a new game.
pub fn restart(commands: &mut Commands, field: &Query<Entity, Field>) {
    for e in field {
        commands.entity(e).try_despawn();
    }
    commands.insert_resource(Run::default());
    commands.insert_resource(Damage::default());
    commands.insert_resource(Game::default());
    commands.insert_resource(Player::default());
}

fn spawn_guns(mut commands: Commands, assets: Res<AssetServer>, view: Single<Entity, With<View>>) {
    let arms = commands.spawn((Arms, Transform::default(), Visibility::Inherited, ChildOf(*view))).id();
    let model = |name: &str| WorldAssetRoot(assets.load(GltfAssetLabel::Scene(0).from_asset(format!("models/{name}.glb"))));
    commands.spawn((InHand::Knife, Worn, model("knife"), Transform::default(), Visibility::Hidden, ChildOf(arms)));
    for (i, name) in GEAR.iter().enumerate() {
        commands.spawn((InHand::Gear(i), Worn, model(name), Transform::default(), Visibility::Hidden, ChildOf(arms)));
    }
    for (i, spec) in GUNS.iter().enumerate() {
        let gun = commands
            .spawn((FirstPerson(i), model(spec.model), Transform::from_xyz(0., if spec.pistol { -0.1 } else { -0.11 }, if spec.pistol { -0.91 } else { -0.59 }), Visibility::Hidden, ChildOf(arms)))
            .id();
        attach::spawn(&mut commands, &assets, gun, i);
    }
}


/// Something in the left hand: the knife, or what was just taken, with its size.
#[derive(Component)]
pub enum InHand {
    Knife,
    Taken(Vec3),
    /// One of `GEAR`.
    Gear(usize),
}
/// What comes out of the pouches: the three grenades in the order of `Player::held`, then the rest.
const GEAR: [&str; 7] = ["nade_frag", "nade_smoke", "nade_flash", "ring", "stim", "mags", "charge"];
fn hold_things(mut commands: Commands, p: Res<Player>, seen: Res<ArmsView>, mut things: Query<(Entity, &InHand, &mut Transform, &mut Visibility)>) {
    for (e, thing, mut at, mut shown) in &mut things {
        let on = match thing {
            InHand::Knife => {
                let on = grip::read(|g| g.hold(Body::First, "knife", Place::Left)).map(|h| h.palm).unwrap_or_default();
                let on = on.to_matrix().inverse();
                *at = seen.left * Transform::from_matrix(on);
                (0.1..0.86).contains(&(1. - p.stab / STAB)) && p.stab > 0.
            }
            InHand::Gear(i) => {
                // Upright in a fist: its top on the thumb's side, its front towards the palm.
                let fist = Quat::from_mat3(&Mat3::from_cols(Vec3::NEG_X, Vec3::NEG_Z, Vec3::NEG_Y));
                let place = |x, y, z, turn| Transform::from_xyz(x, y, z).with_rotation(turn).with_scale(Vec3::splat(1. / arms::SIZE));
                let flip = |x, z| Mat4::from_scale(Vec3::new(x, 1., z));
                let nade = seen.right * Transform::from_matrix(flip(1., -1.) * place(0.03, 0.062, 0., fist).to_matrix() * flip(-1., 1.));
                let (hand, shown) = match i {
                    0..=2 => (nade, seen.nade && *i == p.charge && p.nade < arms::READY + arms::LEAVES),
                    // On the grenade until it is torn off, then on the forefinger.
                    3 if p.nade < arms::TORN => (nade * Transform::from_xyz(-0.026, [0.046, 0.063, 0.056][p.charge], 0.), seen.nade),
                    3 => (seen.left * place(0.19, 0.045, -0.035, Quat::from_rotation_z(PI)), seen.nade && p.nade < arms::DROPPED),
                    4 => (seen.left * place(0.05, 0.03, 0., fist), (0.02..arms::HEAL - 0.32).contains(&(arms::HEAL - p.heal))),
                    5 => (seen.left * place(0.06, 0.06, 0., Quat::from_rotation_z(-PI / 2.)), p.grab > 0. && p.grab < GRAB * 0.6),
                    _ => (seen.left * place(0.08, 0.02, 0., Quat::from_rotation_y(PI / 2.)).with_scale(Vec3::splat(0.75 / arms::SIZE)), p.doing == Act::Place && p.work > p.worked()),
                };
                *at = hand;
                shown
            }
            InHand::Taken(size) => {
                *at = seen.left * Transform::from_xyz(0.1, 0.02 + size.y * 0.5 / arms::SIZE, 0.).with_rotation(Quat::from_rotation_y(PI / 2.)).with_scale(*size / arms::SIZE);
                if p.work <= 0. {
                    commands.entity(e).despawn();
                }
                p.work > p.work_for * 0.03
            }
        };
        shown.set_if_neq(if on { Visibility::Inherited } else { Visibility::Hidden });
    }
}

fn build_gun(ready: On<WorldInstanceReady>, mut commands: Commands, guns: Query<&FirstPerson>, worn: Query<(), With<Worn>>, all: Query<&Children>, nodes: Query<(Option<&Name>, &Transform, Option<&Children>, Has<Mesh3d>, Has<SkinnedMesh>), Without<Fitted>>) {
    if worn.contains(ready.entity) {
        for part in all.iter_descendants(ready.entity) {
            commands.entity(part).insert((NoFrustumCulling, NotShadowCaster));
        }
    }
    let Ok(FirstPerson(slot)) = guns.get(ready.entity) else { return };
    let mut found: Vec<(Entity, String, Transform, Transform, Transform)> = vec![]; // entity, name, local, global, parent global
    let mut stack = vec![(ready.entity, Transform::IDENTITY)];
    let mut skin = vec![];
    while let Some((entity, parent)) = stack.pop() {
        let Ok((name, local, children, mesh, bent)) = nodes.get(entity) else { continue };
        if bent {
            skin.push(entity);
        }
        let name = name.map(|n| n.to_string()).unwrap_or_default();
        if mesh {
            commands.entity(entity).insert((NoFrustumCulling, NotShadowCaster));
        }
        let global = parent * *local;
        found.push((entity, name, *local, global, parent));
        stack.extend(children.into_iter().flatten().map(|c| (*c, global)));
    }
    // Everything found is placed from the arms; what is fixed to the gun is placed from the gun itself.
    let gun_at = found[0].2.translation;
    let on_gun = |t: &Transform| Transform { translation: t.translation - gun_at, ..*t };
    let get = |name: &str| found.iter().find(|f| f.1 == name);
    let part = |name: &str| get(name).map(|(entity, _, local, at, parent)| Part { entity: *entity, home: local.translation, turn: local.rotation, pivot: at.translation - gun_at, basis: parent.rotation.inverse() });
    let name = GUNS[*slot].model.trim_start_matches("fp_");
    for f in &found {
        grip::learn(Body::First, name, &f.1, on_gun(&f.3));
    }
    let bone = |name: &str| get(name).map(|(entity, _, local, at, parent)| (*entity, *local, on_gun(at), on_gun(parent)));
    let rig = (|| {
        Some(GunRig {
            magazine: part("Magazine")?,
            slide: part("ChargingHandle")?,
            arms: [Arm::new(true, bone)?, Arm::new(false, bone)?],
            name,
            edition: 0,
            gun: gun_at,
            muzzle: get("MuzzleSocket")?.3.translation,
            socket: get("MuzzleSocket")?.3.translation - gun_at,
            irons: found.iter().find(|f| f.1 == "RearIronSightGeometry" || f.1.contains("_sight_")).map(|f| f.0),
            skin: skin.clone(),
            long: get("Magazine")?.2.scale,
            stretch: Vec3::ONE + get("Magazine")?.3.rotation.inverse().mul_vec3(Vec3::Y).abs() * 0.4,
        })
    })();
    match rig {
        Some(rig) => {
            commands.entity(ready.entity).insert(rig);
        }
        None => error!("a first-person gun is missing parts"),
    }
}

pub fn look_and_move(
    time: Res<Time>,
    keys: Res<ButtonInput<KeyCode>>,
    buttons: Res<ButtonInput<MouseButton>>,
    mouse: Res<AccumulatedMouseMotion>,
    nav: Res<Nav>,
    mut p: ResMut<Player>,
    mut fx: Fx,
    probe: Option<Res<Probe>>,
    run: Res<Run>,
    machines: Query<(Entity, &Machine)>,
) {
    let dt = time.delta_secs().min(0.05);
    let p = &mut *p;
    let sensitivity = fx.level.mouse * if run.binos || p.scoped() { 0.0004 } else { 0.0021 - p.aim * 0.001 };
    if probe.is_none() && !crate::calibrate::wanted() {
        p.yaw -= mouse.delta.x * sensitivity;
        p.pitch = (p.pitch - mouse.delta.y * sensitivity).clamp(-1.25, 1.25);
        p.climb = (p.climb - mouse.delta.y.max(0.) * sensitivity).max(0.);
    }
    // As far as the mouse would go in a 60th of a second.
    p.look = mouse.delta / (time.delta_secs() * 60.).max(0.1);
    let axis = |a, b| keys.pressed(a) as i8 as f32 - keys.pressed(b) as i8 as f32;
    let mut wish = Vec2::new(axis(KeyCode::KeyD, KeyCode::KeyA), axis(KeyCode::KeyS, KeyCode::KeyW));
    if p.work > p.worked() {
        // They stand and look at what the hand does.
        wish = Vec2::ZERO;
        let to = p.work_at - p.eye();
        if to.xz().length() > 0.35 {
            p.yaw += (((-to.x).atan2(-to.z) - p.yaw + PI).rem_euclid(TAU) - PI) * ease(9., dt);
        }
        p.pitch += (to.y.atan2(to.xz().length().max(0.5)).clamp(-0.9, 0.5) - p.pitch) * ease(9., dt);
    }
    if let Some(m) = p.driving.and_then(|e| machines.get(e).ok()).map(|(_, m)| m) {
        // At the wheel the view swings back behind the jeep unless the mouse says otherwise.
        let behind = (m.yaw + PI - p.yaw + PI).rem_euclid(TAU) - PI;
        if m.speed.abs() > 1.5 && mouse.delta.x.abs() < 1. {
            p.yaw += behind * ease(2.4, dt);
        }
        (p.at, p.motion, p.sprint, p.aim, p.crouch, p.crouched, p.slide) = (m.at, 0., 0., 0., 0., false, 0.);
        p.velocity = Vec2::new(m.yaw.sin(), m.yaw.cos()) * m.speed;
        (p.lean, p.drift, p.glide, p.glide_speed) = (0., Vec2::ZERO, Vec3::ZERO, Vec3::ZERO);
        if keys.just_pressed(KeyCode::KeyE) && m.speed.abs() < 4. {
            p.leave_vehicle(&nav, m.at, m.yaw);
            fx.play("door", 0.6, 1.);
        }
        return;
    }
    // E does what the prompt on screen says, so an objective right beside the jeep comes first.
    if keys.just_pressed(KeyCode::KeyE) && !p.airborne && !p.busy() && run.prompt.is_none_or(|t| t == DRIVE) {
        if let Some((e, m)) = machines.iter().find(|(_, m)| m.kind == Kind::Jeep && m.burning.is_none() && m.speed.abs() < 3. && m.at.distance(p.at) < 3.4) {
            (p.driving, p.yaw, p.pitch) = (Some(e), m.yaw + PI, -0.12);
            fx.play("door", 0.7, 1.);
            return;
        }
    }
    let zoom = p.heal == 0. && buttons.pressed(MouseButton::Right) && !run.binos && !run.map && !p.hands_full();
    let running = p.drag.is_none() && keys.pressed(KeyCode::ShiftLeft) && wish.y < 0. && !buttons.pressed(MouseButton::Left) && !zoom && p.reload == 0.;
    if nav.under(p.at.xz()) {
        // A helicopter came down here: step back to its side.
        let to = nav.free(p.at.xz()) - p.at.xz();
        let q = p.at.xz() + to.clamp_length_max(6. * dt);
        p.at = Vec3::new(q.x, elevation(q.x, q.y), q.y);
    }
    let heading = (Quat::from_rotation_y(p.yaw) * Vec3::new(wish.x, 0., wish.y).normalize_or_zero()).xz();
    if keys.just_pressed(KeyCode::KeyC) && !p.airborne {
        if p.sprint > 0.6 && p.slide <= 0. {
            // Out of a sprint, crouching becomes a slide.
            (p.slide, p.crouched, p.velocity) = (0.8, true, if wish == Vec2::ZERO { p.velocity.normalize_or_zero() } else { heading } * 8.6);
            fx.play("slide", 0.6, 1.);
        } else {
            p.crouched = !p.crouched;
        }
    }
    p.slide = (p.slide - dt).max(0.);
    if running && p.slide == 0. {
        p.crouched = false;
    }
    let low = p.crouched as i8 as f32;
    let (off, bend) = spring_back(p.crouch - low, p.bend, 17., dt);
    (p.crouch, p.bend) = (low + off, bend);
    p.tip += ((p.slide > 0.) as i8 as f32 - p.tip) * ease(11., dt);
    let riding = matches!(p.hold, Hold::Ride(..));
    if keys.just_pressed(KeyCode::Space) && !p.airborne && !p.busy() {
        let over = if wish.y < 0. { p.low_wall(&nav, heading) } else { None };
        if let Some((to, top)) = over {
            p.hold = Hold::Vault(p.at, to, top, 0.);
            fx.play("vault", 0.7, 1.);
        } else if p.crouched && p.slide == 0. {
            p.crouched = false;
        } else {
            (p.slide, p.crouched) = (0., false);
            (p.airborne, p.fall, p.peak) = (true, 4.6, 0.);
        }
    }
    if let Some(peak) = p.settle(dt) {
        let harm = ((peak - 3.) * 100. / 6.).clamp(0., 100.);
        if harm > 0. {
            let below = p.at;
            p.hurt(harm, below);
        }
        fx.play("land", 0.5, 1.);
    }
    let gun = &GUNS[p.slot];
    p.aim += ((zoom && p.reload == 0. && p.next.is_none()) as i8 as f32 - p.aim) * ease(p.raise(), dt);
    p.refit -= p.refit * ease(14., dt);
    p.sprint += (running as i8 as f32 - p.sprint) * ease(if running { 10. } else { p.raise() * 0.75 }, dt);
    // Around a corner without stepping out: only as far as there is room for the head.
    let side = if p.hands_full() || p.airborne || p.sprint > 0.3 || run.map { 0. } else { axis(KeyCode::KeyF, KeyCode::KeyQ) };
    let upright = p.eye() - Quat::from_rotation_y(p.yaw) * Vec3::X * LEAN * p.lean;
    let room = if side == 0. { 0. } else { ((nav.ray(upright, Quat::from_rotation_y(p.yaw) * Vec3::X * side, LEAN + 0.2, true) - 0.2) / LEAN).clamp(0., 1.) };
    let (off, leaning) = spring_back(p.lean - side * room, p.leaning, 15., dt);
    (p.lean, p.leaning) = (side * room + off, leaning);
    // Breathing moves the sights; held, it stills them for a few seconds.
    p.steady = p.scoped() && keys.pressed(KeyCode::ShiftLeft) && !p.winded;
    p.air = (p.air + dt * if p.steady { -0.25 } else { 0.3 }).clamp(0., 1.);
    p.winded = p.air <= 0. || (p.winded && p.air < 0.5);
    let sway = p.aim * if gun.scope { 0.0048 } else if p.scope() { 0.003 } else { 0.0011 } * (1. + p.motion) * (1. - 0.4 * p.crouch) * if p.steady { 0.06 } else if p.winded { 1.7 } else { 1. };
    let t = time.elapsed_secs();
    let to = Vec2::new((t * 0.83).sin() + 0.4 * (t * 2.1).sin(), 0.8 * (t * 1.31).sin() + 0.35 * (t * 2.9).sin()) * sway;
    p.drift += (to - p.drift) * ease(6., dt);
    // A gun does not fit between the player and a wall.
    let long = if gun.pistol { 0.55 } else if gun.climb < 1. { 0.72 } else { 0.88 };
    let close = nav.ray(p.eye(), Quat::from_euler(EulerRot::YXZ, p.yaw, p.pitch, 0.) * Vec3::NEG_Z, long, true) < long;
    p.wall += (close as i8 as f32 - p.wall) * ease(10., dt);
    let moving = wish != Vec2::ZERO;
    p.motion += ((moving && !p.busy()) as i8 as f32 - p.motion) * ease(12., dt);
    let speed = if p.aim > 0.5 { 2.7 } else { 4.6 + p.sprint * 2.5 } * (1. - 0.45 * p.crouch) * if p.drag.is_some() { 0.5 } else { 1. };
    // The body has weight: it takes a moment to get going, to stop, and can hardly steer in the air.
    let goal = heading * speed;
    let rate = if p.airborne { 2. } else if p.slide > 0. { 1.3 } else { 11. };
    p.strafe += (wish.x - p.strafe) * ease(7., dt);
    let rung = (p.at.y / 0.6).floor();
    if p.hold != Hold::Ground {
        p.velocity += (goal - p.velocity) * ease(rate, dt);
    }
    // On the ground it is what the player wants that takes hold of a ladder, not the last bit of a stop.
    let step = if p.hold == Hold::Ground { goal } else { p.velocity } * dt;
    if p.cling(&nav, step, riding && keys.just_pressed(KeyCode::Space), dt) {
        if matches!(p.hold, Hold::Climb(..)) && (p.at.y / 0.6).floor() != rung {
            let rung = fx.take("rung", 4);
            fx.play(&rung, 0.3, 1.);
        }
        return;
    }
    p.stride(&nav, goal, rate, dt);
    if moving && !p.airborne && p.slide == 0. {
        // One footfall for each half of the bob cycle, left foot then right.
        let last = (p.bob / PI).floor();
        // About three steps a second walking, close to four sprinting, fewer when slower.
        p.bob += dt * (9.2 + 2.6 * p.sprint) * (1. - 0.2 * p.aim.max(p.crouch));
        if (p.bob / PI).floor() != last {
            let foot = fx.step();
            fx.play(&foot, 0.22 + p.sprint * 0.14, 0.9 + p.sprint * 0.1);
        }
    }
}

fn weapon(
    time: Res<Time>,
    keys: Res<ButtonInput<KeyCode>>,
    buttons: Res<ButtonInput<MouseButton>>,
    mut p: ResMut<Player>,
    mut game: ResMut<Game>,
    mut fx: Fx,
    mut ray_cast: MeshRayCast,
    solid: Query<(Option<&GltfMaterialName>, &Mesh3d), (Without<Particle>, Without<Hole>, Without<Grenade>)>,
    parents: Query<&ChildOf>,
    guns: Query<(&FirstPerson, &GunRig)>,
    arms: Single<&Transform, With<Arms>>,
    mut soldiers: Query<(Entity, &mut Soldier, &Rig, &GlobalTransform)>,
    mut run: ResMut<Run>,
    (mut damage, targets, scroll): (ResMut<Damage>, Query<(), Or<(With<Machine>, With<Eye>)>>, Res<AccumulatedMouseScroll>),
) {
    let dt = time.delta_secs().min(0.05);
    let p = &mut *p;
    p.draw(dt);
    p.spring(dt);
    let spec = &GUNS[p.slot];
    p.cooldown -= dt;
    p.hit.0 -= dt;
    p.recoil = (p.recoil - dt * 10.).max(0.);
    p.shake = (p.shake - dt * 9.).max(0.);
    let before = p.stab;
    p.stab = (p.stab - dt).max(0.);
    p.dazzle = (p.dazzle - dt * 0.45).max(0.);
    p.tilt = p.tilt.move_towards((p.reload > 0. && spec.shells) as u8 as f32, dt * 5.);
    p.behind = false;
    if p.cooldown < -0.22 {
        p.burst = 0;
    }
    if p.cooldown < -0.03 {
        let back = p.climb * ease(7., dt);
        p.climb -= back;
        p.pitch -= back;
    }
    let settle = ease(12., dt);
    let hold = if p.aim > 0.5 { 0.35 } else { 1. };
    let pull = (p.look * -0.0015).clamp(Vec2::new(-0.07, -0.05), Vec2::new(0.07, 0.05)) * hold;
    p.sway += (pull - p.sway) * settle;

    if p.hands_full() || run.map || run.binos {
        p.pressed = false;
        return;
    }
    // Whoever is within arm's reach: from behind the knife is silent and final, in a fight it only wounds.
    let forward = Quat::from_rotation_y(p.yaw) * Vec3::NEG_Z;
    let near = soldiers
        .iter()
        .filter(|(_, s, ..)| s.hostile())
        .map(|(e, s, _, t)| (e, t.translation() - p.at, s.dazed > 0. || matches!(&s.role, Role::Guard(g) if g.alert != Alert::Fight) && s.facing().dot((p.at - t.translation()).xz().normalize_or_zero()) < 0.25))
        .filter(|(_, to, _)| to.length() < 2.3 && to.xz().normalize_or_zero().dot(forward.xz()) > 0.5)
        .min_by(|a, b| a.1.length().total_cmp(&b.1.length()));
    p.behind = near.is_some_and(|n| n.2);
    // The left hand strikes, the right one keeps the gun.
    if keys.just_pressed(KeyCode::KeyV) && p.stab == 0. && p.reload == 0. && p.work == 0. && p.heal == 0. {
        p.stab = STAB;
        p.thrust = p.behind || !p.thrust;
        p.cut = near.map(|n| (n.0, n.2));
        // A step closer, if there is one to take.
        p.velocity += forward.xz() * near.map_or(0., |n| (n.1.length() - 1.1).max(0.) * 5.);
        fx.play("knife", 0.6, 1.);
        return;
    }
    // The blade is there a moment later.
    let lands = STAB - 0.24;
    if before > lands && p.stab <= lands && let Some((e, unaware)) = p.cut.take() {
        if let Ok((_, mut s, _, place)) = soldiers.get_mut(e) && s.hostile() {
            let to = place.translation() - p.at;
            fx.blood(p.at + to * 0.8 + Vec3::Y * 1.25);
            let dead = s.wound(if unaware { 500. } else { 55. }, p.eye(), 1.);
            p.hit = (0.14, if dead { Color::srgb_u8(0xff, 0x55, 0x33) } else { Color::WHITE });
            if dead {
                killed(&mut game);
            }
        }
    }
    if keys.just_pressed(KeyCode::KeyZ) && spec.automatic && p.reload == 0. {
        let slot = p.slot;
        p.single[slot] = !p.single[slot];
        run.say(if p.single[slot] { "SINGLE FIRE" } else { "AUTOMATIC FIRE" });
        fx.play("empty", 0.5, 1.2);
    }
    let turned = -scroll.delta.y.signum() as i32 * (scroll.delta.y != 0.) as i32;
    let held = p.next.unwrap_or(p.slot);
    let next = (1..RACK as i32).map(|i| (held as i32 + turned * i).rem_euclid(RACK as i32) as usize).find(|s| p.owned[*s]).filter(|_| turned != 0);
    let picked = [KeyCode::Digit1, KeyCode::Digit2, KeyCode::Digit3, KeyCode::Digit4, KeyCode::Digit5, KeyCode::Digit6, KeyCode::Digit7, KeyCode::Digit8].iter().position(|k| keys.just_pressed(*k)).filter(|s| p.owned[*s] && !p.bench);
    if let Some(slot) = picked.or(next) {
        if held != slot {
            (p.next, p.stow) = (Some(slot), 0.35);
            fx.play("draw", 0.5, 1.);
        }
    }
    if p.next.is_some() {
        p.pressed = false;
        return;
    }
    if spec.shells && p.reload > 0. && p.ammo[p.slot] > 0 && buttons.just_pressed(MouseButton::Left) {
        // No time to fill the tube: what is in it will do.
        (p.reload, p.dry) = (0., false);
    }
    if p.reload > 0. {
        // Each sound starts so early that its contact falls on the one of the hands: the times are those of `Reload` in arms.rs.
        let whole = p.reload_time();
        let (box_fed, slap) = (spec.capacity > 60, arms::SLAPS.contains(&p.slot));
        let (steps, last): ([(f32, &str); 2], [(f32, &str); 2]) = if spec.shells {
            ([(0.7, "shell_in"), (2., "")], [(0.8, "shell_bolt"), (2., "")])
        } else if arms::well(p.slot).is_some() {
            ([(0.225, "clip_out"), (0.63, "clip_in")], [(0.74, "slide_home"), (2., "")])
        } else {
            let home = if p.dry { 0.66 } else { 0.7 };
            ([(if p.dry && arms::FLICKS.contains(&p.slot) { 0.075 } else { 0.235 }, "mag_out"), (home, if box_fed { "belt" } else { "mag_in" })], if box_fed { [(0.82, "cover"), (2., "")] } else if slap { [(0.82, "bolt"), (2., "")] } else { [(0.815, "bolt_pull"), (0.858, "bolt")] })
        };
        for (t, name) in steps.into_iter().chain(last.into_iter().filter(|_| p.dry)) {
            let at = (1. - t) * whole + LEAD;
            if p.reload > at && p.reload - dt <= at {
                let name = if name == "shell_in" { fx.take(name, 4) } else { name.into() };
                // A little higher or lower for each gun.
                fx.play(&name, 0.6, 1.07 - 0.02 * p.slot as f32);
            }
        }
        p.reload -= dt;
        if p.reload <= 0. {
            p.reload = 0.;
            // A round still in the chamber stays there on top of the new magazine.
            let room = (p.capacity(p.slot) + !p.dry as u32).saturating_sub(p.ammo[p.slot]);
            let count = if spec.shells { room.min(1) } else { room }.min(p.reserve[p.slot]);
            p.reserve[p.slot] -= count;
            p.ammo[p.slot] += count;
            if spec.shells && p.ammo[p.slot] < spec.capacity && p.reserve[p.slot] > 0 && !p.pressed {
                p.dry = false;
                p.reload = p.reload_time();
            }
        }
    }
    let wants_reload = keys.just_pressed(KeyCode::KeyR) && p.heal == 0.;
    p.pressed |= buttons.just_pressed(MouseButton::Left);
    let trigger = if spec.automatic && !p.single[p.slot] { buttons.pressed(MouseButton::Left) || p.pressed } else { p.pressed };
    let empty = p.ammo[p.slot] == 0;
    if trigger && p.reload == 0. && p.sprint < READY && p.cooldown <= 0. && empty {
        fx.play("empty", 0.6, 1.);
        p.pressed = false;
        p.cooldown = 0.3;
    }
    if (wants_reload || (trigger && empty)) && p.reload == 0. && p.ammo[p.slot] < p.capacity(p.slot) && p.reserve[p.slot] > 0 {
        p.dry = empty;
        p.reload = p.reload_time();
        if !spec.shells {
            fx.play("mag_release", 0.5, 1.);
        }
        return;
    }
    if !trigger || p.shown > 0.4 || p.stab > 0. || p.reload > 0. || p.sprint >= READY || p.wall > 0.5 || p.cooldown > 0. || empty {
        return;
    }
    p.pressed = false;
    p.ammo[p.slot] -= 1;
    run.fired += 1;
    let hushed = p.hushed();
    run.noises.push((p.at, p.noise()));
    // The next shot is due an interval after this one was, not after the frame it fell into.
    let late = if p.cooldown > -dt { p.cooldown } else { 0. };
    (p.cooldown, p.recoil, p.shake, p.roll) = (spec.interval + late, 1., 1., fx.dice.roll() - 0.5);
    let eye = p.eye();
    let turn = p.facing();
    let (wide, round) = (p.spread() * fx.dice.roll().sqrt(), fx.dice.roll() * TAU);
    let dir = turn * Vec3::new(wide * round.cos(), wide * round.sin(), -1.).normalize();
    let speed = 0.96 + fx.dice.roll() * 0.08;
    let shot = fx.take(spec.muffled.filter(|_| hushed).unwrap_or(spec.sound), 3);
    fx.play(&shot, 0.55, speed);

    // What the crosshair meets first: something solid or a soldier.
    let is_scenery = |e: Entity| {
        solid.get(e).is_ok_and(|(name, _)| name.is_none_or(|n| n.0 != "grass"))
            && !parents.iter_ancestors(e).any(|a| guns.contains(a) || soldiers.contains(a))
    };
    // Whom it hits with how much harm, in the head or not, and where; and what else it meets.
    let mut struck: Vec<(Entity, f32, bool, Vec3)> = vec![];
    let mut marks: Vec<(Entity, Vec3, Vec3, f32)> = vec![];
    let mut ends = vec![];
    for i in 0..spec.pellets {
        let way = if spec.pellets == 1 {
            dir
        } else {
            let (off, round) = (SCATTER * fx.dice.roll().sqrt(), fx.dice.roll() * TAU);
            Quat::from_rotation_arc(Vec3::NEG_Z, dir) * Vec3::new(off * round.cos(), off * round.sin(), -1.).normalize()
        };
        let wall = ray_cast
            .cast_ray(Ray3d::new(eye, Dir3::new(way).unwrap()), &MeshRayCastSettings::default().with_filter(&is_scenery))
            .first()
            .map(|(e, hit)| (*e, hit.point, hit.normal, hit.distance));
        let reach = wall.as_ref().map_or(150., |w| w.3);
        if i == 0 {
            run.passed = Some((eye, way, reach));
        }
        let body = soldiers
            .iter()
            .filter(|(_, s, ..)| s.hostile())
            .filter_map(|(e, s, rig, _)| s.hit(rig, eye, way).map(|(t, head)| (e, t, head)))
            .filter(|(_, t, _)| *t < reach)
            .min_by(|a, b| a.1.total_cmp(&b.1));
        ends.push(eye + way * body.map_or(reach, |b| b.1));
        // Pellets lose their force on the way; a bullet does not at these distances.
        let force = |far: f32| spec.damage * if spec.pellets == 1 { 1. } else { 1. - 0.8 * smoothstep(far, 9., 32.) };
        if let Some((e, far, head)) = body {
            let harm = if !head { force(far) } else if spec.pellets == 1 { 100. } else { force(far) * 2. };
            let at = eye + way * far;
            match struck.iter_mut().find(|s| s.0 == e) {
                Some(s) => (s.1, s.2) = (s.1 + harm, s.2 || head),
                None => struck.push((e, harm, head, at)),
            }
        } else if let Some((e, at, normal, far)) = wall {
            marks.push((e, at, normal, force(far)));
        }
    }
    // The flash leaves the end of whatever is on the barrel.
    let longer = [0., 0.4, 0.107][p.fits[p.slot][MUZZLE]] * if spec.pistol { SMALL } else { 1. };
    let local = guns.iter().find(|(g, _)| g.0 == p.slot).map_or(Vec3::new(0.1, -0.1, -0.8), |(_, g)| arms.transform_point(g.muzzle - Vec3::Z * longer));
    let muzzle = eye + turn * local;
    fx.muzzle(muzzle, dir, if hushed { 0.1 } else if spec.pistol { 0.3 } else { 0.4 });
    for end in ends.iter().step_by(3) {
        fx.tracer(muzzle, *end, false);
    }
    let throw = Vec3::new(1.65, 1.7 + fx.dice.roll(), 0.4);
    fx.casing(eye + turn * arms.transform_point(Vec3::new(0.065, 0.012, if spec.pistol { -0.89 } else { -0.43 })), turn * throw);

    // The muzzle climbs and drifts sideways; aiming and crouching steady it.
    let steady = 1. - 0.3 * p.crouch;
    let steady = steady * p.kick();
    let rise = if p.aim > 0.5 { 0.007 } else { 0.014 } * steady * spec.climb;
    // The first shots of a burst climb hardest; then the gun settles into pulling sideways.
    let rise = rise * [0.85, 1.15, 1.2, 1.][p.burst.min(3)];
    let pull = spec.pull[p.burst % spec.pull.len()];
    p.burst += 1;
    p.climb = (p.climb + rise * 0.7).min(0.12);
    let side = p.roll * 2.4;
    p.punch_speed += if spec.pistol { Vec3::new(1.5, 3.8, side) } else { Vec3::new(1.9, 1.2, side) * spec.climb.sqrt() } * (1. - 0.45 * p.aim) * steady;
    p.push += Vec2::new(((fx.dice.roll() - 0.5) * 0.5 - pull) * if p.aim > 0.5 { 0.0045 } else { 0.009 } * steady, rise);

    run.hits += !struck.is_empty() as u32;
    for (entity, harm, head, end) in &struck {
        let (head, end) = (*head, *end);
        let chance = fx.dice.roll();
        let (_, mut soldier, ..) = soldiers.get_mut(*entity).unwrap();
        let dead = soldier.wound(*harm, eye, chance);
        fx.blood(end - dir * 0.05);
        p.hit = (0.14, if head { Color::srgb_u8(0xff, 0xbe, 0x35) } else if dead { Color::srgb_u8(0xff, 0x55, 0x33) } else { Color::WHITE });
        let sound = if head { fx.take("hit_head", 3) } else { fx.take("hit_body", 4) };
        fx.play_at(&sound, end, 0.95, 22.);
        if dead {
            killed(&mut game);
        }
    }
    let mut metal = false;
    for (entity, point, normal, force) in marks {
        let surface = match solid.get(entity).ok().and_then(|(n, _)| n.map(|n| n.0.as_str())) {
            None => Surface::Earth,
            Some("metal" | "lamp" | "cable") => Surface::Metal,
            Some("glass") => Surface::Glass,
            Some(n) if n.starts_with("car_") || n.contains("paint") || n.contains("arrel") || n.contains("door") || n.contains("aircon") => Surface::Metal,
            _ => Surface::Stone,
        };
        fx.impact(point, normal, surface);
        if let Some(machine) = parents.iter_ancestors(entity).find(|a| targets.contains(*a)) {
            damage.hits.push((Some(machine), point, force));
            run.hits += (!metal && struck.is_empty()) as u32;
            metal = true;
            p.hit = (0.14, Color::WHITE);
        }
    }
}

pub fn killed(game: &mut Game) {
    game.kills += 1;
    game.alive = game.alive.saturating_sub(1);
    // The missions have no waves.
    if game.alive == 0 && game.wave > 0 {
        if game.wave >= game.waves {
            game.over = Some(true);
        } else {
            game.next_wave = 4.;
            game.say("WAVE CLEARED", "");
        }
    }
}

fn grenades(
    time: Res<Time>,
    keys: Res<ButtonInput<KeyCode>>,
    mut nav: ResMut<Nav>,
    mut p: ResMut<Player>,
    mut fx: Fx,
    mut live: Query<(Entity, &mut Grenade, &mut Transform)>,
    mut soldiers: Query<(&mut Soldier, &GlobalTransform)>,
    mut run: ResMut<Run>,
    mut damage: ResMut<Damage>,
) {
    let dt = time.delta_secs().min(0.05);
    p.thrown = (p.thrown - dt).max(0.);
    if keys.just_pressed(KeyCode::KeyT) && !p.hands_full() && !run.map && !run.binos && p.reload == 0. && p.thrown == 0. && p.heal == 0. && p.grab == 0. {
        (p.thrown, p.stow) = (1.2, 0.3);
        let forward = p.facing() * Vec3::NEG_Z;
        let at = p.leaves_hand(&nav, forward * 0.45);
        fx.grenade(at, None).insert(Grenade { velocity: forward * 13. + Vec3::Y * 2.5, fuse: 8., charge: Charge::Stone(true) });
    }
    let (healing, before) = (arms::HEAL - p.heal, p.nade);
    if p.heal > 0. {
        if healing > EASED.0 && healing < EASED.1 {
            p.health = (p.health + 50. * dt / (EASED.1 - EASED.0)).min(100.);
        }
        if healing <= 0.62 && healing + dt > 0.62 {
            fx.play("clip_in", 0.5, 1.5);
        }
        p.heal = (p.heal - dt).max(0.);
    }
    p.grab = (p.grab - dt).max(0.);
    if keys.just_pressed(KeyCode::KeyH) && p.nade == 0. {
        p.held = (p.held + 1) % 3;
        fx.play("draw", 0.35, 1.3);
    }
    if keys.just_pressed(KeyCode::KeyG) && !p.hands_full() && !run.map && !run.binos && p.pouch() > 0 && p.reload == 0. && p.heal == 0. && p.grab == 0. && p.stab == 0. {
        (p.nade, p.charge) = (f32::EPSILON, p.held);
        fx.play("draw", 0.4, 1.2);
    }
    if p.nade > 0. {
        // The pin comes out, it is held ready as long as the key is, and thrown once that is let go.
        p.nade += dt;
        if keys.pressed(KeyCode::KeyG) && before <= arms::READY {
            p.nade = p.nade.min(arms::READY);
        }
        if before < arms::TORN && p.nade >= arms::TORN {
            fx.play("pin", 0.5, 1.);
        }
        let leaves = arms::READY + arms::LEAVES;
        if before < leaves && p.nade >= leaves {
            let charge = [Charge::Frag, Charge::Smoke, Charge::Flash][p.charge];
            let left = match charge { Charge::Smoke => &mut p.smokes, Charge::Flash => &mut p.flashes, _ => &mut p.grenades };
            *left = left.saturating_sub(1);
            let turn = Quat::from_euler(EulerRot::YXZ, p.yaw, p.pitch, 0.);
            let forward = turn * Vec3::NEG_Z;
            let at = p.leaves_hand(&nav, forward * 0.45 + turn * Vec3::new(0.1, 0.08, 0.));
            fx.grenade(at, Some(p.charge)).insert(Grenade { velocity: forward * 14. + Vec3::Y * 3., fuse: if charge == Charge::Flash { 1.5 } else { 2.1 }, charge });
            fx.play("knife", 0.3, 0.7);
        }
        if p.nade >= arms::READY + arms::THROWN || p.health <= 0. || p.busy() {
            p.nade = 0.;
        }
    }
    for (entity, mut g, mut t) in &mut live {
        let inside = |q: Vec3| {
            q.xz().abs().max_element() > nav.bounds - 0.1 || nav.solids.iter().any(|(lo, hi)| q.cmpge(*lo).all() && q.cmple(*hi).all())
        };
        let mut impact = 0f32;
        let steps = (dt / 0.0055).ceil().max(1.);
        for _ in 0..steps as usize {
            let dt = dt / steps;
            g.velocity.y -= 9.8 * dt;
            for axis in 0..3 {
                let mut next = t.translation;
                next[axis] += g.velocity[axis] * dt;
                let floor = elevation(next.x, next.z) + 0.05;
                if inside(next) || (axis == 1 && next.y < floor) {
                    impact = impact.max(g.velocity[axis].abs());
                    if axis == 1 {
                        g.velocity *= Vec3::new(0.62, -0.32, 0.62);
                        t.translation.y = t.translation.y.max(floor);
                    } else {
                        g.velocity[axis] *= -0.4;
                    }
                } else {
                    t.translation = next;
                }
            }
        }
        if impact > 2. {
            let sound = if let Charge::Stone(_) = g.charge { fx.take("pebble", 2) } else { fx.take("bounce", 3) };
            fx.play_at(&sound, t.translation, (impact / 8.).min(0.8), 6.);
        }
        // It tumbles in flight and lies still at rest.
        t.rotate_local(Quat::from_scaled_axis(Vec3::new(9., 0., 6.) * smoothstep(g.velocity.length(), 0.2, 4.) * dt));
        g.fuse -= dt;
        let at = t.translation;
        if let Charge::Stone(fresh) = g.charge {
            if fresh && impact > 1. {
                (g.charge, g.fuse) = (Charge::Stone(false), 2.5);
                run.lures.push(at);
                let sound = fx.take("pebble", 2);
                fx.play_at(&sound, at, 1., 9.);
            }
            if g.fuse <= 0. {
                fx.commands.entity(entity).try_despawn();
            }
            continue;
        }
        if g.fuse < 1.7 && g.charge == Charge::Frag {
            // Soldiers who notice a grenade landing near them scatter.
            for (mut s, place) in &mut soldiers {
                if place.translation().distance(at) < 7. {
                    s.flee = Some((at, g.fuse + 0.35));
                }
            }
        }
        if g.fuse > 0. {
            continue;
        }
        fx.commands.entity(entity).try_despawn();
        match g.charge {
            Charge::Smoke => {
                nav.smoke.push((at + Vec3::Y * 1.2, 0., 0.));
                run.noises.push((at, 8.));
                fx.play_at("smoke", at, 0.7, 7.);
            }
            Charge::Flash => {
                run.noises.push((at, 26.));
                fx.play_at("flash", at, 0.9, 16.);
                fx.flash(at + Vec3::Y * 0.3);
                let lit = at + Vec3::Y * 0.3;
                for (mut s, place) in &mut soldiers {
                    let eye = place.translation() + Vec3::Y * 1.5;
                    let d = eye.distance(lit);
                    if d < 13. && s.hostile() && nav.clear_line(lit, eye) {
                        s.dazed = s.dazed.max(5. * (1. - d / 18.));
                    }
                }
                let to = lit - p.eye();
                if to.length() < 16. && nav.clear_line(lit, p.eye()) {
                    let facing = (p.facing() * Vec3::NEG_Z).dot(to.normalize_or_zero()).max(0.);
                    p.dazzle = p.dazzle.max((1. - to.length() / 20.) * (0.25 + 0.75 * facing));
                }
            }
            _ => damage.blasts.push(Blast { at, power: 1. }),
        }
    }
}
/// Smoke grenades: the cloud grows, stands and thins out. Nobody sees through it.
fn spread_smoke(time: Res<Time>, p: Res<Player>, mut nav: ResMut<Nav>, mut fx: Fx, mut wait: Local<f32>) {
    if nav.smoke.is_empty() {
        return;
    }
    let dt = time.delta_secs().min(0.05);
    *wait -= dt;
    let puff = *wait <= 0.;
    if puff {
        *wait = (*wait + 0.075).max(0.);
    }
    nav.smoke.retain_mut(|(at, size, age)| {
        *age += dt;
        *size = 3.6 * smoothstep(*age, 0., 2.) * (1. - smoothstep(*age, 13., 16.));
        if puff && *age < 12.5 {
            // Rounder at the top, and low puffs start small, so that the ground does not cut them off.
            let off = fx.dice.spread() * smoothstep(*age, 0., 2.);
            fx.cloud(*at + off * Vec3::new(2.4, 0.9, 2.4), if p.night { 0.07 } else { 0.4 });
        }
        *age < 16.
    });
}
/// Throws one so that it lands about where the target stands.
pub fn lob(fx: &mut Fx, from: Vec3, to: Vec3) {
    let time = 1.15;
    let velocity = (to - from) / time * Vec3::new(1., 0., 1.) + Vec3::Y * ((to.y - from.y) / time + 4.9 * time);
    fx.grenade(from, Some(0)).insert(Grenade { velocity, fuse: 2.9, charge: Charge::Frag });
    fx.play_at("pin", from, 0.7, 6.);
}

/// Everything that blew up this frame, and whom it hurts.
fn explode(nav: Res<Nav>, mut p: ResMut<Player>, mut game: ResMut<Game>, mut fx: Fx, mut soldiers: Query<(&mut Soldier, &GlobalTransform)>, mut run: ResMut<Run>, mut damage: ResMut<Damage>) {
    for Blast { at, power } in std::mem::take(&mut damage.blasts) {
        fx.blast(at);
        run.noises.push((at, 60.));
        damage.hits.push((None, at, 380. * power));
        let far = 6.5 * power.sqrt();
        let lit = at + Vec3::Y * 0.3;
        let exposed = |target: Vec3| {
            let to = target - lit;
            nav.ray(lit, to.normalize(), 100., false) >= to.length()
        };
        let eye = p.eye();
        for (mut s, place) in &mut soldiers {
            let chest = place.translation() + Vec3::Y * 1.1;
            let r = chest.distance(at);
            if s.hostile() && r < far && exposed(chest) && s.wound(170. * power * (1. - r / far), eye, fx.dice.roll()) {
                killed(&mut game);
            }
        }
        let d = at.distance(eye);
        if d < far && exposed(eye) {
            p.hurt(60. * power * (1. - d / far), at);
            if p.health <= 0. {
                game.over = Some(false);
            }
        }
        p.shake = p.shake.max((2.4 * (1. - d / 22.)).min(2.));
        p.roll = fx.dice.roll() - 0.5;
    }
}

fn rules(
    time: Res<Time>,
    assets: Res<AssetServer>,
    nav: Res<Nav>,
    mut game: ResMut<Game>,
    mut p: ResMut<Player>,
    mut fx: Fx,
    mut next: ResMut<NextState<Phase>>,
    stage: Res<Stage>,
) {
    let dt = time.delta_secs().min(0.05);
    game.played += dt;
    game.banner.2 = (game.banner.2 - dt).max(0.);
    p.since_hurt += dt;
    p.hits_from.retain_mut(|h| {
        h.1 -= dt;
        h.1 > 0.
    });
    if p.health <= 0. {
        game.over = Some(false);
    }
    // On a mission only medkits help.
    if p.since_hurt > 4. && stage.0.is_none() {
        p.health = (p.health + dt * 14.).min(100.);
    }
    if game.over.is_some() {
        next.set(Phase::Over);
        return;
    }
    if game.next_wave > 0. && stage.0.is_none() {
        game.next_wave -= dt;
        if game.next_wave <= 0. {
            game.next_wave = 0.;
            if game.wave == 0 {
                game.waves = fx.level.waves();
                // The campaign hands out the whole rack; missions make the player find it.
                (p.owned, p.reserve) = ([true; RACK], [120, 45, 90, 90, 40, 28, 28, 100]);
            } else {
                let slot = p.slot;
                p.reserve[slot] += GUNS[slot].wave_reserve;
                p.health = 100.;
                p.grenades = (p.grenades + 1).min(4);
                (p.smokes, p.flashes) = ((p.smokes + 1).min(3), (p.flashes + 1).min(3));
            }
            let Fx { commands, dice, .. } = &mut fx;
            spawn_wave(commands, &assets, &nav, &mut game, &p, dice);
        }
    }
}

pub fn place_camera(p: Res<Player>, time: Res<Time>, settings: Res<Settings>, run: Res<Run>, nav: Res<Nav>, view: Single<(&mut Transform, &mut Projection), With<View>>, probe: Option<Res<Probe>>, mut swing: Local<Swing>) {
    let (mut t, mut projection) = view.into_inner();
    if probe.is_some_and(|p| p.holds_camera()) {
        return;
    }
    let Projection::Perspective(lens) = &mut *projection else { return };
    let dt = time.delta_secs().min(0.05);
    let driving = p.driving.is_some();
    if swing.wheel != driving {
        // From the eyes to behind the jeep and back in one move, unless the player starts again somewhere else.
        *swing = Swing { wheel: driving, left: (t.translation.distance(p.at) < 12.) as i8 as f32, from: *t, fov: lens.fov, room: 2. };
    }
    let (to, fov) = if driving {
        // From behind and above the jeep, closer where a wall is in the way.
        let turn = Quat::from_euler(EulerRot::YXZ, p.yaw, p.pitch.clamp(-0.9, 0.5), 0.);
        let from = p.at + Vec3::Y * 1.9;
        let back = (turn * Vec3::Z + Vec3::Y * 0.12).normalize();
        let room = (nav.ray_from(p.driving, from, back, 7.2) - 0.3).max(1.5);
        swing.room += (room - swing.room) * ease(if room < swing.room { 16. } else { 3. }, dt);
        let mut at = from + back * swing.room;
        at.y = at.y.max(elevation(at.x, at.z) + 0.6);
        (Transform::from_translation(at).with_rotation(turn), 70f32)
    } else {
        let kick = p.shake * p.shake;
        let tilt = -0.13 * p.lean + p.roll * 0.012 * kick - 0.011 * p.strafe * p.motion * (1. - p.aim) + 0.05 * p.tip;
        let turn = p.facing() * Quat::from_euler(EulerRot::YXZ, 0., GUNS[p.slot].camera * kick, tilt);
        (Transform::from_translation(p.eye()).with_rotation(turn), if run.binos { 11. } else { settings.view + p.sprint * 7. - p.aim * p.zoom() - p.refit })
    };
    swing.left = (swing.left - dt / 0.45).max(0.);
    let back = smoothstep(swing.left, 0., 1.);
    *t = to;
    // Over the roof, not through the cabin.
    t.translation = to.translation.lerp(swing.from.translation, back) + Vec3::Y * 1.5 * (PI * back).sin();
    t.rotation = to.rotation.slerp(swing.from.rotation, back);
    if let Some(desk) = p.desk.filter(|_| p.work > 0.) {
        // Down to the screen, and back up.
        let u = 1. - p.work / p.work_for;
        let k = smoothstep(u, 0., 0.17) * (1. - smoothstep(u, 0.84, 1.));
        (t.translation, t.rotation) = (t.translation.lerp(desk.translation, k), t.rotation.slerp(desk.rotation, k));
    }
    if p.work > 0. && p.desk.is_none() && p.work_at != Vec3::ZERO {
        // Close enough for the hand to reach it, down on a knee if it lies on the ground, but never into a wall.
        let to = p.work_at - t.translation;
        let way = to.normalize_or_zero();
        let near = (to.length() - 0.56).min(nav.ray(t.translation, way, to.length(), false) - 0.3).clamp(0., 1.3);
        let at = t.translation + way * near;
        let u = 1. - p.work / p.work_for;
        let k = smoothstep(u, 0., 0.26) * (1. - smoothstep(u, 0.7, 1.));
        let look = Transform::from_translation(at).looking_at(p.work_at + Vec3::Y * 0.08, Vec3::Y).rotation;
        (t.translation, t.rotation) = (t.translation.lerp(at, k), t.rotation.slerp(look, k));
    }
    lens.fov = fov.to_radians() + (swing.fov - fov.to_radians()) * back;
}
/// The camera's way between the player's eyes and the place behind the jeep.
#[derive(Default)]
pub struct Swing {
    wheel: bool,
    /// How much of it is left, from 1 to 0, and where it began.
    left: f32,
    from: Transform,
    fov: f32,
    /// How far behind the jeep there is room.
    room: f32,
}
/// A player who is shot goes down behind the menu.
fn fall_down(time: Res<Time>, nav: Res<Nav>, phase: Res<State<Phase>>, game: Res<Game>, p: Res<Player>, calm: Res<crate::menus::Calm>, mut view: Single<&mut Transform, With<View>>, mut arms: Single<&mut Transform, (With<Arms>, Without<View>)>, mut start: Local<(f32, Transform, Transform)>) {
    if phase.is_changed() {
        *start = (0., **view, **arms);
    }
    if game.over != Some(false) || p.health > 0. || p.driving.is_some() || calm.0 {
        return;
    }
    start.0 += time.delta_secs().min(0.05);
    let (from, down) = (start.1, smoothstep(start.0, 0., 0.75));
    // Faster towards the ground, as things fall.
    let low = (p.at.y + 0.32).min(from.translation.y);
    view.translation.y = from.translation.y + (low - from.translation.y) * down * down;
    view.rotation = from.rotation * Quat::from_rotation_z(0.75 * down * down);
    // Backwards, away from the desk or crate they stood at: straight down the eye would pass through it.
    let (mut spot, back) = (from.translation.xz(), (from.rotation * Vec3::Z).xz().normalize_or_zero() * 0.1);
    for _ in 0..6 {
        nav.slide(&mut spot, back);
    }
    let spot = from.translation.xz().lerp(spot, smoothstep(start.0, 0., 0.45));
    (view.translation.x, view.translation.z) = (spot.x, spot.y);
    // The gun slips from the hands ahead of the body and tips over.
    let (held, slip) = (start.2, smoothstep(start.0, 0.05, 0.6));
    arms.translation = held.translation + Vec3::new(0.06, -0.5 * slip, -0.04) * slip;
    arms.rotation = held.rotation * Quat::from_euler(EulerRot::XYZ, -0.55 * slip, 0.25 * slip, 0.8 * slip);
}

/// Where a pistol is held, seen from the eye when nothing moves it.
const GRIP_OF_PISTOLS: Vec3 = Vec3::new(0.02, -0.15, -0.77);
/// Where the arms go so that the grip is at `at` with this turn.
fn placed(turn: Vec3, grip: Vec3, at: Vec3) -> Vec3 {
    at - Quat::from_euler(EulerRot::XYZ, turn.x, turn.y, turn.z) * grip
}

/// Holds the gun: aiming, recoil, running, and the hands' work during a reload.
fn animate_gun(
    time: Res<Time>,
    p: Res<Player>,
    game: Res<Game>,
    probe: Option<Res<Probe>>,
    run: Res<Run>,
    view: Single<&GlobalTransform, With<View>>,
    mut held: Local<Held>,
    mut seen: ResMut<ArmsView>,
    mut arms: Single<&mut Transform, With<Arms>>,
    mut guns: Query<(&FirstPerson, &mut GunRig, &mut Visibility), Without<Fitted>>,
    mut parts: Query<&mut Transform, (Without<Arms>, Without<Fitted>)>,
    mut fitted: Query<(&Fitted, &mut Transform, &mut Visibility), Without<Arms>>,
    mut irons: Query<&mut Visibility, (Without<FirstPerson>, Without<Fitted>)>,
) {
    // Nothing moves while time stands still, but changed holds show at once.
    let dt = time.delta_secs().min(0.05);
    let held = &mut *held;
    if held.edition != grip::version() {
        held.edition = grip::version();
        (held.open, held.knife, held.grenade) = grip::read(|g| (g.pose("open"), g.hold(Body::First, "knife", Place::Left).map(|h| h.fingers).unwrap_or_default(), g.pose("grenade")));
    }
    // The gun comes up once the eyes are back from behind the jeep.
    let away = run.binos || game.over == Some(true) || p.driving.is_some() || view.translation().distance(p.eye()) > 0.8 || p.work > 0. && p.desk.is_some() || probe.as_ref().is_some_and(|p| p.holds_camera());
    let fresh = dt > 0. && !held.scoped && !held.out;
    if fresh {
        // It comes up from below after a cutscene, a drive or the binoculars.
        (held.slot, held.muzzle, held.low, held.from, held.left, held.toss) = (p.slot, p.fits[p.slot][MUZZLE], 1., None, None, 0.);
        held.thrown = p.thrown;
    }
    // The old gun goes down before the new one comes up; so does one that gets or loses its suppressor in the field.
    let changed = held.slot != p.slot || (held.muzzle != p.fits[p.slot][MUZZLE] && p.shown < 0.3);
    let lower = changed || p.next.is_some() || p.hands_full();
    held.low = if dt == 0. && seen.wanted { lower as u8 as f32 } else { (held.low + dt * if lower { 9. } else { -4.2 }).clamp(0., 1.) };
    if changed && (held.low >= 1. || dt == 0.) || held.slot == p.slot && p.shown >= 0.3 {
        if held.slot != p.slot {
            (held.from, held.left) = (None, None);
        }
        (held.slot, held.muzzle) = (p.slot, p.fits[p.slot][MUZZLE]);
    }
    // A grenade takes both hands: the gun hangs meanwhile, and comes up from below after.
    let nade = p.nade > 0. && (held.nade || held.low >= 1. || dt == 0.);
    if held.nade && !nade {
        held.low = 1.;
    }
    held.nade = nade;
    let slot = held.slot;
    let spec = &GUNS[slot];
    let pick = |a: f32, b: f32| if spec.pistol { a } else { b };
    let mut cancelled = false;
    if slot == p.slot {
        let now = Reload { t: if p.reload > 0. { 1. - p.reload / p.reload_time() } else { 0. }, dry: p.dry, shells: spec.shells, well: arms::well(slot), long: if p.fits[slot][MAGAZINE] == 1 { 0.077 } else { 0. }, flick: arms::FLICKS.contains(&slot), slap: arms::SLAPS.contains(&slot), tilt: p.tilt };
        // A shot can end the loading of shells halfway.
        cancelled = p.reload == 0. && held.reload.t > 0. && held.reload.t < 0.94;
        held.reload = now;
    }
    let work = held.reload;
    let lift = work.lift();
    let hip = 1. - p.aim;
    let dip = p.landing * p.landing * hip;
    let (stride, sway) = (p.bob.sin(), (p.bob * 0.5).sin());
    let breath = (game.played * 1.7).sin() * (1. - p.motion) * (1. - 0.7 * p.aim);
    let (run_swing, run_bounce) = (p.sprint * stride, p.sprint * p.bob.cos().powi(2));
    let step = p.motion * stride * hip;
    // It floats up in a fall and hangs back in a jump, and leans into a slide.
    let drift = if p.airborne { (p.fall * 0.012).clamp(-0.07, 0.05) * hip } else { 0. };
    let slide = p.tip * hip;
    let stab = (p.stab / STAB * PI).sin();
    // One hand keeps the gun, low, while the other one works the injector or fetches magazines.
    let healing = arms::HEAL - p.heal;
    let single = if p.heal > 0. { smoothstep(healing, 0., 0.25) * (1. - smoothstep(healing, 1.6, arms::HEAL)) } else { (p.grab / GRAB * PI).sin().max(0.) * 0.6 };
    if p.thrown > held.thrown {
        held.toss = 1.;
    }
    held.thrown = p.thrown;
    held.toss = (held.toss - dt / 0.5).max(0.);
    let toss = (held.toss * PI).sin();
    // Held up across the chest to change what is fixed to it.
    let show = smoothstep(p.shown, 0., 1.);
    let sight = if p.fits[slot][OPTIC] > 0 { attach::sight_line(slot) } else { spec.sight } - pick(0.1, 0.11);
    let (seat, rack, snap) = (work.seat(), work.rack(), work.snap());
    // Rifles turn over where they are. A pistol comes up beside the middle, its grip open to the left hand.
    let (raise, over) = if spec.pistol {
        let over = Vec3::new(0.3, 0.55, -0.75);
        (placed(over, GRIP_OF_PISTOLS, Vec3::new(0.22, -0.12, -0.7)) - Vec3::new(0.215, -sight - 0.146, 0.), over - Vec3::new(0., 0.185, -0.045))
    } else {
        // The muzzle goes up to the left and the magazine well turns towards the player; a belt gun and a tube are loaded lower.
        let deep = if spec.shells || spec.capacity > 60 { 0.35 } else { 1. };
        let over = Vec3::new(0.085, 0.45, -0.5).lerp(Vec3::new(0.6, 0.52, -0.62), deep);
        let held_at = Vec3::new(0.255, -0.46, -0.5).lerp(Vec3::new(0.24, -0.4, -0.6), deep);
        (placed(over, Vec3::new(0., -0.17, -0.39), held_at) - Vec3::new(0.21, -sight - 0.135, 0.), over - Vec3::new(0., 0.115, -0.045) - Vec3::Z * 0.3 * work.fling() / lift.max(0.1))
    };
    let at = Vec3::new(
        (pick(0.215, 0.21) + sway * 0.014 * p.motion) * hip + raise.x * lift - 0.08 * p.sprint + 0.018 * run_swing + p.sway.x * 0.12 + pick(0.45, 0.16) * show,
        -sight - pick(0.146, 0.135) * hip + 0.014 * step + raise.y * lift - 0.025 * p.sprint - 0.016 * run_bounce + 0.0025 * breath - 0.05 * dip + pick(0.1, 0.055) * show - drift - 0.03 * slide + pick(0.035, 0.014) * seat,
        raise.z * lift - 0.065 * p.sprint - pick(0.3, 0.4) * show + 0.03 * rack - 0.02 * snap,
    );
    let turn = Vec3::new(
        -0.09 * dip + over.x * lift - 0.14 * p.sprint + 0.04 * run_bounce + 0.018 * step + p.sway.y + 0.6 * drift + pick(0.05, 0.03) * seat + 0.04 * rack - 0.05 * snap,
        pick(0.185, 0.115) * hip + over.y * lift + 0.42 * p.sprint + 0.06 * run_swing + 0.023 * p.motion * sway * hip + p.sway.x + 0.85 * show,
        -0.045 * hip + over.z * lift - 0.36 * p.sprint - 0.04 * run_swing + 0.04 * p.motion * sway * hip - 0.07 * p.strafe * hip + 0.005 * breath * hip - 0.25 * show + 0.16 * slide,
    );
    // Close to a wall it points up beside the head, where it needs no room ahead.
    let near = p.wall * (2. - p.wall) * (1. - show) * (1. - smoothstep(held.low, 0., 1.));
    let (up, grip, beside) = if spec.pistol { (Vec3::new(1.2, 0.1, -0.7), GRIP_OF_PISTOLS, Vec3::new(0.13, -0.19, -0.3)) } else { (Vec3::new(1.42, 0.05, -0.3), Vec3::new(0., -0.17, -0.39), Vec3::new(0.23, -0.55, -0.31)) };
    let hand = (at - placed(turn, grip, Vec3::ZERO)).lerp(beside, near);
    let turn = turn.lerp(up, near);
    let at = placed(turn, grip, hand);
    // In the editor time may stand still while the moment is chosen.
    if fresh || dt == 0. && seen.wanted {
        held.at.snap(at);
        held.turn.snap(turn);
    }
    // The gun has weight: it follows its place smoothly. Only the kick, a stab and the way down act at once.
    let (at, turn) = (held.at.to(at, 38., dt), held.turn.to(turn, 38., dt));
    let (low, punch) = (smoothstep(held.low, 0., 1.), p.punch);
    let free = stab.max(0.6 * toss).max(single);
    arms.translation = at + Vec3::new(0.04 * low - 0.05 * free + 0.08 * toss + 0.11 * single, -0.36 * low - 0.06 * free - 0.05 * single, punch.x + 0.02 * free);
    arms.rotation = Quat::from_euler(EulerRot::XYZ, turn.x + punch.y - 0.6 * low - 0.12 * free, turn.y + 0.3 * punch.z + 0.3 * free, turn.z + punch.z + 0.35 * low - 0.1 * free);
    held.scoped = p.scoped() && !away;
    seen.nade = nade && !away;
    for (FirstPerson(of), mut rig, mut shown) in &mut guns {
        let rig = &mut *rig;
        shown.set_if_neq(if *of == slot && !away && !held.scoped && !nade { Visibility::Inherited } else { Visibility::Hidden });
        // With a grenade the gun is hidden and only its hands stay.
        for e in &rig.skin {
            if let Ok(mut on) = irons.get_mut(*e) {
                on.set_if_neq(if seen.nade && *of == slot { Visibility::Visible } else { Visibility::Inherited });
            }
        }
        if *of == slot {
            held.out = !away;
        }
        if rig.edition != grip::version() {
            rig.edition = grip::version();
            for arm in &mut rig.arms {
                arm.learn(rig.name, *of);
            }
        }
        for (f, mut t, mut on) in fitted.iter_mut().filter(|f| f.0.slot == *of) {
            let mut fit = p.fits[*of][f.place];
            if f.place == MUZZLE {
                let size = if GUNS[*of].pistol { SMALL } else { 1. };
                t.set_if_neq(Transform::from_translation(rig.socket + Vec3::Z * 0.024 * size).with_scale(Vec3::splat(size)));
                if *of == slot {
                    fit = held.muzzle;
                }
            }
            on.set_if_neq(if fit == f.choice { Visibility::Inherited } else { Visibility::Hidden });
        }
        // The rear sight folds away behind another one.
        if let Some(mut on) = rig.irons.and_then(|e| irons.get_mut(e).ok()) {
            on.set_if_neq(if p.fits[*of][OPTIC] > 0 { Visibility::Hidden } else { Visibility::Inherited });
        }
        if *of != slot {
            continue;
        }
        // Curved magazines rock out forwards.
        let rock = match slot { 2 | 3 => 0.45, 1 | 5 | 6 => 0., _ => -0.16 };
        if let Ok(mut t) = parts.get_mut(rig.magazine.entity) {
            let m = &rig.magazine;
            // The next shell only shows once the hand has fetched it.
            let (drop, tip) = if work.shells && work.t < 0.38 { (Vec3::ZERO, Quat::IDENTITY) } else { work.magazine(rock) };
            t.translation = m.home + m.basis * drop;
            t.rotation = (m.basis * tip * m.basis.inverse() * m.turn).normalize();
            t.scale = rig.long * if p.fits[slot][MAGAZINE] == 1 { rig.stretch } else { Vec3::ONE };
        }
        // An empty pistol's slide, and an empty shotgun's bolt, stay back until the reload lets them go.
        let caught = (spec.pistol || spec.shells) && p.slot == slot && p.ammo[slot] == 0 && (p.reload == 0. || work.t < if spec.shells { 0.8 } else { 0.725 });
        let recoil = if p.slot == slot { p.recoil } else { 0. };
        if let Ok(mut t) = parts.get_mut(rig.slide.entity) {
            let back = (pick(0.062, 0.024) * recoil).max(caught as u8 as f32 * 0.062).max(if work.slap { 0. } else { rack * 0.095 });
            t.translation = rig.slide.home + rig.slide.basis * Vec3::Z * back;
            // The P226 has its red dot on the slide; the Eagle's sits on the barrel.
            if slot == 1 {
                for (_, mut t, _) in fitted.iter_mut().filter(|f| f.0.slot == 1 && f.0.place == OPTIC) {
                    t.translation.z = attach::sight_seat(1) + back;
                }
            }
        }

        // The left hand: at home, on its way through a reload, or away from the gun.
        let grip = p.fits[slot][GRIP];
        let home = rig.arms[0].hold([Place::Left, Place::Vertical, Place::Angled][grip]);
        let (mut left, mut at_home) = work.left(&home, &rig.arms[0].hold(Place::Magazine), rig.magazine.pivot, rock, rig.arms[0].bolt(), &held.open);
        if held.grip != grip || cancelled {
            held.from = held.left.map(|was| (was, 1.));
            held.grip = grip;
        }
        if let Some((from, much)) = &mut held.from {
            // It lets go, moves a little clear of the gun and closes again.
            let much_now = smoothstep(*much, 0., 1.);
            let clear = (*much * PI).sin();
            left = left.mix(from, much_now);
            left.palm.translation -= left.palm.rotation * Vec3::Y * 0.05 * clear;
            left.fingers = left.mix(&Grasp { fingers: held.open, ..left }, 0.8 * clear).fingers;
            *much -= dt / 0.3;
            if *much <= 0. {
                held.from = None;
            }
        }
        held.left = Some(left);
        // From the eye's space into the gun's.
        let back = arms.rotation.inverse();
        let to_gun = |h: Grasp| Grasp { palm: Transform { translation: back * (h.palm.translation - arms.translation) - rig.gun, rotation: back * h.palm.rotation, scale: Vec3::ONE }, ..h };
        let wide = (1. - at_home).max(lift);
        let point = Fingers::from(std::array::from_fn(|i| if i == 1 { held.open[1] } else { held.knife[i] }));
        let stroke = (1. - p.stab / STAB, if p.thrust { Act::Thrust } else { Act::Slash });
        let hook = Fingers::from(std::array::from_fn(|i| if i == 1 { held.grenade[1] } else { held.knife[i] }));
        let (s, act, fist) = if p.stab > 0. {
            (stroke.0, stroke.1, &held.knife)
        } else if p.work > 0. {
            (p.hand_at(p.work), p.doing, match p.doing { Act::Press => &point, Act::Pull => &held.knife, _ => &held.grenade })
        } else if p.heal > 0. {
            (healing / arms::HEAL, Act::Heal, &held.knife)
        } else if p.grab > 0. {
            (1. - p.grab / GRAB, Act::Grab, &held.grenade)
        } else {
            (1. - held.toss, Act::Throw, &held.grenade)
        };
        if s < 1. {
            // What it reaches for is really there, as far as the arm goes.
            let touch = view.affine().inverse().transform_point3(p.work_at) / arms::SIZE;
            let touch = (p.work > 0. && p.work_at != Vec3::ZERO).then(|| Vec3::new(touch.x.clamp(-0.4, 0.3), touch.y.clamp(-0.5, 0.25), touch.z.clamp(-1.25, -0.8)));
            let (hand, gone) = arms::strike(s, act, touch, fist, &held.open);
            left = left.mix(&to_gun(hand), gone);
            at_home *= 1. - gone;
        }
        // The forefinger squeezes with every shot and rests in between.
        let mut right = rig.arms[1].hold(Place::Right);
        held.trigger += (smoothstep(recoil, 0., 0.5) - held.trigger) * (1. - (-45. * dt).exp());
        right.fingers[1][1] += 9. * held.trigger - 4.;
        right.fingers[1][2] += 7. * held.trigger - 3.;
        let thrown = nade.then(|| arms::throw(p.nade, &held.grenade, &hook, &held.open));
        if let Some((ring, hand)) = &thrown {
            (left, at_home) = (to_gun(*ring), 0.);
            right = to_gun(arms::mirrored(hand));
        }
        for (i, (arm, goal)) in rig.arms.iter_mut().zip([&left, &right]).enumerate() {
            let obey = if nade { 1. } else if grip::old() { 0. } else { grip::weight(i == 0) };
            // Without its hold a hand still goes to the magazine and back.
            let obey = if i == 0 { 1. - (1. - obey) * at_home } else { obey };
            let bent = arm.solve(goal, obey, if i == 0 { wide } else if nade { 1. } else { lift }, |e, to| {
                if let Ok(mut t) = parts.get_mut(e) {
                    *t = to;
                }
            });
            *(if i == 0 { &mut seen.left } else { &mut seen.right }) = Transform { translation: bent.palm.translation + rig.gun, ..bent.palm };
            if seen.wanted {
                let from_arms = |t: &Transform| Transform { translation: t.translation + rig.gun, ..*t };
                (seen.arms[i], seen.poles[i], seen.miss[i]) = (bent.joints.map(|j| j + rig.gun), bent.pole, bent.miss);
                (seen.palms[i], seen.targets[i]) = (from_arms(&bent.palm), from_arms(&goal.palm));
            }
        }
    }
}

/// Which way a place lies from where the player looks, clockwise from straight ahead.
pub fn bearing(p: &Player, to: Vec3) -> f32 {
    ((to.x - p.at.x).atan2(p.at.z - to.z) + p.yaw).rem_euclid(TAU)
}

#[cfg(test)]
mod tests {
    use super::*;
    /// The same second at 30, 60 and 144 frames.
    fn at_rates(mut run: impl FnMut(usize, f32) -> f32, near: f32) {
        let ends: Vec<f32> = [30, 60, 144].map(|n| run(n, 1. / n as f32)).into();
        assert!(ends.iter().all(|e| (e - ends[2]).abs() < near), "{ends:?}");
    }
    #[test]
    fn a_second_is_the_same_at_every_frame_rate() {
        // Closing in on something, the top of a jump, the end of a landing, a glide and the kick of a gun.
        at_rates(|n, dt| (0..n / 6).fold(0., |x: f32, _| x + (1. - x) * ease(11., dt)), 0.02);
        at_rates(|n, dt| {
            let mut p = Player { airborne: true, fall: 4.6, ..default() };
            (0..n).filter_map(|_| p.settle(dt)).next().unwrap()
        }, 0.02);
        at_rates(|n, dt| {
            let mut p = Player { thud: 1., ..default() };
            (0..n).fold(0., |top, _| { p.settle(dt); top.max(p.landing) })
        }, 0.08);
        at_rates(|n, dt| {
            let mut p = Player { glide: Vec3::X, ..default() };
            (0..n / 6).for_each(|_| { p.settle(dt); });
            p.glide.x
        }, 0.001);
        at_rates(|n, dt| {
            let mut p = Player { punch_speed: Vec3::X * 3., ..default() };
            (0..n / 6).for_each(|_| p.spring(dt));
            p.punch.x
        }, 0.004);
    }
    #[test]
    fn walking_covers_the_same_ground_at_every_frame_rate() {
        let nav = Nav::new(None);
        at_rates(|n, dt| {
            let mut p = Player { at: Vec3::new(0., 0., 24.), ..default() };
            for i in 0..n {
                p.stride(&nav, if i < n / 2 { Vec2::X * 3.4 } else { Vec2::ZERO }, 11., dt);
            }
            p.at.x
        }, 0.03);
    }
    #[test]
    fn nothing_is_thrown_into_a_wall() {
        let nav = Nav::new(None);
        let inside = |q: Vec3| nav.solids.iter().any(|(lo, hi)| q.cmpge(*lo).all() && q.cmple(*hi).all());
        let mut close = 0;
        for (lo, hi) in nav.solids.iter().filter(|(lo, hi)| hi.y - lo.y > 2.) {
            let p = Player { at: Vec3::new(lo.x - 0.36, lo.y.max(0.), (lo.z + hi.z) / 2. + 0.013), ..default() };
            let reach = Vec3::X * 0.45;
            if !inside(p.eye()) && inside(p.eye() + reach) {
                close += 1;
                assert!(!inside(p.leaves_hand(&nav, reach)), "{}", p.at);
            }
        }
        assert!(close > 5, "only {close} walls tried");
    }
    #[test]
    fn a_gun_changes_once_the_old_one_is_down() {
        for n in [30, 60, 144] {
            let (mut p, dt) = (Player { drawing: 0., next: Some(1), stow: 0.35, ..default() }, 1. / n as f32);
            let down = (0..n).position(|_| { p.draw(dt); p.slot == 1 }).unwrap() as f32 * dt;
            assert!((0.03..0.12).contains(&down) && p.next.is_none(), "{down}");
        }
        // A grenade thrown in between lowers the gun less far, and it changes all the same.
        let mut p = Player { drawing: 0., next: Some(1), stow: 0.3, ..default() };
        (0..30).for_each(|_| p.draw(0.016));
        assert!(p.slot == 1);
    }
    #[test]
    fn standing_still_and_aiming_shoot_straighter() {
        for slot in 0..RACK {
            let still = Player { slot, ..default() };
            let walking = Player { slot, motion: 1., ..default() };
            let aimed = Player { slot, aim: 0.85, ..default() };
            assert!(aimed.spread() == 0. && aimed.spread() < still.spread() && still.spread() < walking.spread());
            // Follow-up shots still land within ten centimetres at 60 metres.
            assert!(Player { slot, aim: 1., burst: 1, ..default() }.spread() * 60. < 0.1, "{}", GUNS[slot].label);
            // A burst drifts both ways, so nobody can simply lean against it.
            assert!(GUNS[slot].pellets as f32 * GUNS[slot].damage > 20.);
            assert!(GUNS[slot].pull.len() == 1 || GUNS[slot].pull.iter().any(|p| *p < 0.) && GUNS[slot].pull.iter().any(|p| *p > 0.));
        }
    }
    #[test]
    fn darkness_hides_and_an_empty_gun_takes_longer() {
        let (day, dark) = (Player::default(), Player { lit: 0., crouch: 1., ..default() });
        assert!(day.noticed_from() == 18. && dark.noticed_from() < 8.);
        assert!(Player { dry: true, ..default() }.reload_time() > day.reload_time());
    }
    #[test]
    fn leaning_moves_the_head_and_not_the_feet() {
        let p = Player { lean: 1., ..default() };
        let off = p.eye() - Player::default().eye();
        assert!((off.x - LEAN).abs() < 1e-4 && off.z.abs() < 1e-4 && p.at == Player::default().at);
    }
}
