//! The player's own arms: where both hands go on the gun in hand and during a reload, and what bends the arms to get them there.
//! Everything is in the gun's own space (y up, the muzzle towards -z), of which one unit is 48 cm.
use crate::{
    game::RACK,
    grip::{self, Body, Fingers, Hand, Hold, PLACES, Place},
    world::smoothstep,
};
use bevy::prelude::*;
use std::f32::consts::{PI, TAU};

/// Metres in one unit of the guns' space.
pub const SIZE: f32 = 0.48;

/// What the calibration mode and the checks read of the gun in hand, in the space of `Arms`; left first, then right.
#[derive(Resource, Default)]
pub struct ArmsView {
    /// Filled only while somebody asks.
    pub wanted: bool,
    /// The left palm, always filled: what it holds hangs on it.
    pub left: Transform,
    pub right: Transform,
    /// A grenade is in both hands.
    pub nade: bool,
    /// Shoulder, elbow and wrist.
    pub arms: [[Vec3; 3]; 2],
    pub palms: [Transform; 2],
    pub targets: [Transform; 2],
    /// Which way each elbow sticks out.
    pub poles: [Vec3; 2],
    /// How far each palm is from its target, in metres (of the hand's true size) and degrees.
    pub miss: [(f32, f32); 2],
}

/// A value that follows its goal with weight and never overshoots, the same at every frame rate.
#[derive(Default, Clone, Copy)]
pub struct Follow {
    pub at: Vec3,
    speed: Vec3,
}
impl Follow {
    pub fn to(&mut self, goal: Vec3, quick: f32, dt: f32) -> Vec3 {
        let (off, fade) = (self.at - goal, (-quick * dt).exp());
        let push = self.speed + off * quick;
        self.at = goal + (off + push * dt) * fade;
        self.speed = (self.speed - push * quick * dt) * fade;
        self.at
    }
    pub fn snap(&mut self, goal: Vec3) {
        *self = Self { at: goal, speed: Vec3::ZERO };
    }
}

/// The hand of the M4A1's model, left and right, which every hold was made for; the pistols' models spread the knuckles differently.
/// For the thumb and each finger: the turn of the bone in the palm (the thumb has none), then of its three bones.
const SHAPE: [[[[f32; 4]; 4]; 5]; 2] = [
    [
        [[0., 0., 0., 1.], [-0.5531, 0.6086, -0.0593, 0.5658], [-0.4403, -0.0418, -0.0875, 0.8926], [-0.363, -0.082, -0.242, 0.8961]],
        [[-0.1343, 0.0198, -0.0779, 0.9877], [0.6085, -0.1224, 0.2504, 0.7431], [0.3721, 0.0301, 0.0672, 0.9253], [0.0035, -0.0026, 0.2194, 0.9756]],
        [[-0.0457, -0.0123, -0.0166, 0.9987], [0.1515, -0.2594, 0.1426, 0.9431], [0.3779, 0.1076, 0.2228, 0.8922], [0.3678, 0.138, 0.2623, 0.8814]],
        [[0.033, -0.005, 0.0305, 0.999], [0.0039, -0.235, 0.2541, 0.9382], [-0.1823, -0.1075, 0.4253, 0.88], [-0.2367, -0.1728, -0.1048, 0.9503]],
        [[0.0821, 0.5082, 0.1191, 0.849], [-0.309, -0.6881, 0.3033, 0.5823], [0.0247, -0.0058, 0.5019, 0.8645], [-0.0647, -0.0038, 0.3642, 0.9291]],
    ],
    [
        [[0., 0., 0., 1.], [-0.3684, -0.8331, 0.1619, 0.3794], [-0.4008, 0.1923, 0.1927, 0.8748], [-0.3965, -0.0823, 0.1852, 0.8954]],
        [[-0.1343, -0.0198, 0.0779, 0.9877], [0.106, 0.1317, -0.1456, 0.9748], [-0.0103, -0.0019, -0.0613, 0.9981], [0.0031, 0.003, -0.3504, 0.9366]],
        [[-0.025, 0.036, 0.0538, 0.9976], [0.1045, 0.1709, -0.3585, 0.9118], [-0.4863, 0.2171, -0.3572, 0.7673], [0.3059, -0.0536, -0.0965, 0.9457]],
        [[0.0593, 0.0562, 0.0024, 0.9967], [-0.0035, 0.1744, -0.3094, 0.9348], [0.2739, -0.1334, -0.4654, 0.831], [-0.2825, 0.032, -0.1524, 0.9465]],
        [[0.157, 0.0877, -0.0272, 0.9833], [-0.111, 0.2171, -0.3178, 0.9163], [0.0252, 0.0028, -0.395, 0.9183], [0.0573, -0.0448, -0.3864, 0.9195]],
    ],
];

/// One bone as the model was made: its own transform, and where it is in the gun's space.
#[derive(Clone, Copy)]
struct Bone {
    entity: Entity,
    own: Transform,
    at: Transform,
}
/// One arm of a gun's model.
pub struct Arm {
    left: bool,
    hand: Hand,
    upper: Bone,
    fore: Bone,
    /// Along the forearm, with the axis of each and its share of the hand's twist.
    twists: [(Bone, Vec3, f32); 3],
    /// Carries the hand.
    wrist: Bone,
    /// What the shoulder and the wrist hang from.
    above: [Transform; 2],
    /// The hand as seen from what carries it.
    held: Transform,
    fingers: [[Bone; 3]; 5],
    /// The bones in the palm that the four fingers hang from, and how they lie in `SHAPE`.
    palms: [(Bone, Quat); 4],
    /// The ends of the fingers seen from their last bones, and what each finger hangs from, seen from the wrist.
    ends: [Vec3; 5],
    roots: [Transform; 5],
    lengths: (f32, f32),
    /// Where the shoulder is, and which way the elbow sticks out from there. The models have theirs in sight of a player who aims.
    home: Vec3,
    pole: Vec3,
    /// The same at rest in the model.
    bent: Vec3,
    /// How far the gun rolls over in a reload, which would lift the elbow into the eye.
    roll: f32,
    /// The same two for a pistol that is held up to be loaded: the forearms come from below and not across the picture.
    raised: Option<(Vec3, Vec3)>,
    /// The last twist, so that it never jumps a whole turn.
    wrung: f32,
    holds: [Option<Hold>; PLACES.len()],
    pull: Option<Hold>,
}
/// Where a solved arm is.
pub struct Bent {
    pub joints: [Vec3; 3],
    pub palm: Transform,
    pub pole: Vec3,
    pub miss: (f32, f32),
}

/// The turn that has x along `x` and z along `z`, which must be at right angles.
fn basis(x: Vec3, z: Vec3) -> Quat {
    Quat::from_mat3(&Mat3::from_cols(x, z.cross(x), z))
}
fn seen(from: &Transform, t: &Transform) -> Transform {
    Transform::from_matrix(from.to_matrix().inverse() * t.to_matrix())
}

impl Arm {
    /// `find` gives a bone by name: its entity, own transform and place in the gun's space, and that of its parent.
    pub fn new(left: bool, find: impl Fn(&str) -> Option<(Entity, Transform, Transform, Transform)>) -> Option<Self> {
        let side = if left { "L" } else { "R" };
        let bone = |name: String| find(&name).map(|(entity, own, at, _)| Bone { entity, own, at });
        let hand = bone(format!("Hand_{side}"))?.at;
        let (upper, fore, wrist) = (bone(format!("UpArm_{side}"))?, bone(format!("Forearm_{side}"))?, bone(format!("IK_Hand_Cntrl_{side}"))?);
        let above = [find(&format!("UpArm_{side}"))?.3, find(&format!("IK_Hand_Cntrl_{side}"))?.3];
        let mut fingers = [[wrist; 3]; 5];
        let mut chains = [([Transform::IDENTITY; 4], Quat::IDENTITY); 5];
        let (mut ends, mut roots) = ([Vec3::ZERO; 5], [Transform::IDENTITY; 5]);
        let mut palms = [(wrist, Quat::IDENTITY); 4];
        for (f, first) in [20, 5, 9, 13, 17].into_iter().enumerate() {
            let shape = SHAPE[!left as usize][f].map(|q| Quat::from_array(q).normalize());
            if f > 0 {
                let b = bone(format!("Bone_{side}.{:03}", f * 4))?;
                palms[f - 1] = (b, shape[0]);
                roots[f] = b.own.with_rotation(shape[0]);
            }
            let mut at = roots[f];
            for j in 0..3 {
                fingers[f][j] = bone(format!("Bone_{side}.{:03}", first + j))?;
                at = at.mul_transform(fingers[f][j].own.with_rotation(shape[j + 1]));
                chains[f].0[j] = at;
            }
            ends[f] = bone(format!("Bone_{side}.{:03}_end", first + 2))?.own.translation;
            chains[f].0[3] = Transform::from_translation(at.transform_point(ends[f]));
            chains[f].1 = roots[f].rotation;
        }
        let (shoulder, elbow, end) = (upper.at.translation, fore.at.translation, hand.translation);
        let along = (end - elbow).normalize();
        let twist = |n: u32, share: f32| {
            let b = bone(format!("BoneTwist_0{n}.{side}"))?;
            Some((b, b.at.rotation.inverse() * along, share))
        };
        let hand_bones = Hand::new(chains, left, if left { 0.0635 } else { 0.0493 });
        let expected = if left { Vec3::new(-0.0566, 0.1301, -0.0298) } else { Vec3::new(0.0398, 0.1345, -0.0147) };
        // The way from the wrist to the elbow, and on to the shoulder, which stays below and behind the picture.
        let pistol = wrist.at.translation.z > 0.3 && left || !left && elbow.x < 0.41;
        let lengths = (shoulder.distance(elbow), elbow.distance(end));
        let (out, on) = match (left, pistol) {
            (true, false) => (elbow - end, Vec3::new(-0.35, -0.85, 0.35)),
            (true, true) => (Vec3::new(-0.38, 0.05, 0.92), Vec3::new(-0.25, -0.75, 0.6)),
            (false, false) => (Vec3::new(0.38, -0.42, 0.82), Vec3::new(0., -0.5, 0.85)),
            (false, true) => (Vec3::new(0.42, -0.15, 0.90), Vec3::new(0.25, -0.75, 0.6)),
        };
        let point = end + out.normalize() * lengths.1;
        let home = point + on.normalize() * lengths.0;
        let raised = pistol.then(|| {
            let (out, on) = if left { (Vec3::new(-0.26, -0.74, 0.56), Vec3::new(-0.2, -0.8, 0.5)) } else { (Vec3::new(0.25, -0.6, 0.8), Vec3::new(0.35, -0.8, 0.5)) };
            let point = end + out.normalize() * lengths.1;
            let home = point + on.normalize() * lengths.0;
            (home, (point - home).reject_from(end - home).normalize())
        });
        debug_assert!(hand_bones.palm.translation.distance(expected) < 0.004, "{side} {}", hand_bones.palm.translation);
        Some(Self {
            left, hand: hand_bones, upper, fore, twists: [twist(3, 0.25)?, twist(2, 0.35)?, twist(1, 0.3)?], wrist, above, held: seen(&wrist.at, &hand), fingers, palms, ends, roots,
            lengths, home, roll: if pistol { 0.6 } else { 0.4 }, pole: (point - home).reject_from(end - home).normalize(), bent: (elbow - shoulder).reject_from(end - shoulder).normalize(), raised, wrung: 0., holds: [None; PLACES.len()], pull: None,
        })
    }
    /// Takes the holds of this gun again, after they have changed.
    pub fn learn(&mut self, gun: &str, slot: usize) {
        self.holds = grip::read(|g| PLACES.map(|p| g.hold(Body::First, gun, p)));
        self.pull = self.left.then(|| grip::read(|g| self.hook(&HANDLES[slot], g.pose("relaxed")))).flatten();
    }
    pub fn hold(&self, place: Place) -> Hold {
        self.holds[place as usize].unwrap_or(Hold { palm: self.palm(&self.wrist.at.mul_transform(self.held)), fingers: [[0.; 5]; 5] })
    }
    /// The palm that belongs to a wrist.
    fn palm(&self, wrist: &Transform) -> Transform {
        wrist.mul_transform(self.hand.palm)
    }
    /// The hand that has a charging handle in the crook of its first two fingers.
    fn hook(&self, handle: &Option<[[f32; 3]; 3]>, fingers: Fingers) -> Option<Hold> {
        let [at, along, out] = (*handle)?.map(Vec3::from);
        let along = along.normalize();
        let out = out.reject_from(along).normalize();
        let rotation = Quat::from_mat3(&Mat3::from_cols(along, out, along.cross(out)));
        let turns = self.hand.bend(&fingers);
        let crook = [1, 2].map(|f| {
            let last = (0..3).fold(self.roots[f], |t, j| t.mul_transform(self.fingers[f][j].own.with_rotation(turns[f][j])));
            (last.translation + last.transform_point(self.ends[f])) / 2.
        });
        let crook = seen(&self.hand.palm, &Transform::from_translation((crook[0] + crook[1]) / 2.)).translation;
        Some(Hold { palm: Transform { translation: at - rotation * crook, rotation, scale: Vec3::ONE }, fingers })
    }
    /// Bends the arm so that the palm lies at `goal`, and closes the fingers. `obey` 0 leaves the hand where the model has it; `wide` keeps the elbow low while the gun is rolled over or the hand is away from it.
    pub fn solve(&mut self, goal: &Hold, obey: f32, wide: f32, mut set: impl FnMut(Entity, Transform)) -> Bent {
        let rest = self.wrist.at.mul_transform(self.held);
        let palm = if obey < 1. { Hold { palm: self.palm(&rest), fingers: goal.fingers }.mix(goal, obey).palm } else { goal.palm };
        let wrist = self.hand.wrist(&palm);
        // The shoulder drops as well, or the sleeve's open end would point at the eye.
        let level = Quat::from_rotation_z(self.roll * wide);
        let (home, out) = match self.raised {
            // The shoulder goes along, so that the wrist bends no more down at the belt than up at the gun.
            Some((home, out)) => (self.home.lerp(home + wrist.translation - rest.translation, wide), self.pole.lerp(out, wide)),
            None => {
                // Keep the rifle left shoulder behind and below the wrist when it leaves the handguard for the magazine or pouch.
                let follow = if self.left { (wrist.translation - rest.translation) * Vec3::new(0.4, 0.7, 1.) * wide } else { Vec3::ZERO };
                (level * self.home + Vec3::new(0., -0.75, if self.left { 0.45 } else { -0.35 }) * self.roll * wide + follow, level * self.pole.lerp(Vec3::new(-0.15, -0.95, 0.35), wide))
            }
        };
        let (shoulder, elbow, pole) = reach(home, wrist.translation, self.lengths, out, palm.rotation * Vec3::X);
        // The same bend as at rest, turned to where the arm lies now.
        let way = |s: Vec3, w: Vec3, pole: Vec3| (w - s).cross(pole).normalize();
        let (was, now) = (way(self.upper.at.translation, rest.translation, self.bent), way(shoulder, wrist.translation, pole));
        let turned = |b: &Bone, from: Vec3, to: Vec3| basis(to.normalize(), now) * basis(from.normalize(), was).inverse() * b.at.rotation;
        let upper = turned(&self.upper, self.fore.at.translation - self.upper.at.translation, elbow - shoulder);
        let fore = turned(&self.fore, rest.translation - self.fore.at.translation, wrist.translation - elbow);
        set(self.upper.entity, self.upper.own.with_translation(self.above[0].rotation.inverse() * (shoulder - self.above[0].translation)).with_rotation((self.above[0].rotation.inverse() * upper).normalize()));
        set(self.fore.entity, self.fore.own.with_rotation((upper.inverse() * fore).normalize()));
        // The sleeve takes the hand's twist bit by bit.
        let straight = fore * self.fore.at.rotation.inverse() * rest.rotation;
        let wrung = grip::twist(wrist.rotation * straight.inverse(), (wrist.translation - elbow).normalize());
        let near = wrung + TAU * ((self.wrung - wrung) / TAU).round();
        self.wrung = if near.abs() < 1.2 * PI { near } else { wrung };
        for (b, axis, share) in &self.twists {
            set(b.entity, b.own.with_rotation(b.own.rotation * Quat::from_axis_angle(*axis, self.wrung * share)));
        }
        let carrier = wrist.mul_transform(seen(&self.held, &Transform::IDENTITY));
        set(self.wrist.entity, seen(&self.above[1], &carrier).with_scale(self.wrist.own.scale));
        for (b, shape) in &self.palms {
            set(b.entity, b.own.with_rotation(b.own.rotation.slerp(*shape, obey)));
        }
        let turns = self.hand.bend(&goal.fingers);
        for (bones, turns) in self.fingers.iter().zip(turns) {
            for (b, turn) in bones.iter().zip(turns) {
                set(b.entity, b.own.with_rotation(if obey < 1. { b.own.rotation.slerp(turn, obey) } else { turn }));
            }
        }
        let has = self.hand.miss(&Transform { translation: elbow + (wrist.translation - elbow).normalize() * self.lengths.1, ..wrist }, &goal.palm);
        Bent { joints: [shoulder, elbow, wrist.translation], palm: self.palm(&wrist), pole, miss: (has.0 * SIZE, has.1) }
    }
}

/// Shoulder, elbow and the way the elbow sticks out for a wrist at `goal`. The shoulder, which nobody sees, glides when the arm is too short; nothing stretches.
fn reach(home: Vec3, goal: Vec3, lengths: (f32, f32), rest: Vec3, fingers: Vec3) -> (Vec3, Vec3, Vec3) {
    let to = goal - home;
    let far = to.length();
    let shoulder = goal - to.normalize_or(Vec3::NEG_Z) * far.clamp(0.24, (lengths.0 + lengths.1) * 0.97);
    // The elbow keeps its habit, but gives way so that the wrist stays as straight as it can.
    let axis = (goal - shoulder).normalize();
    let pole = (rest - fingers * 0.6).reject_from(axis).normalize_or(rest);
    let (elbow, _) = grip::two_part(shoulder, goal, lengths, pole);
    (shoulder, elbow, pole)
}

/// Where the left hand works the bolt when a gun ran dry: the handle, the way the fingers point and the way the palm looks. The AKM's is on the right, so it reaches under the gun. The M4A1 and the M110 have a catch on the left to slap (`SLAPS`), as their handles are right before the eye, and the M249 a cover to press shut over the belt. Pistols and the shotgun close theirs with a catch.
const HANDLES: [Option<[[f32; 3]; 3]>; RACK] = [
    Some([[-0.076, 0.045, 0.085], [0.15, 0.6, -0.78], [1., 0., 0.12]]),
    None,
    Some([[0.075, 0.15, 0.04], [0.45, 0.85, 0.2], [-0.3, 0., 0.9]]),
    Some([[-0.05, 0.19, -0.235], [0.45, 0.65, -0.55], [0.7, 0.1, 0.65]]),
    Some([[-0.076, 0.045, 0.085], [0.15, 0.6, -0.78], [1., 0., 0.12]]),
    None,
    None,
    Some([[-0.11, 0.165, 0.02], [0.15, 0.6, -0.78], [1., -0.2, 0.12]]),
];

/// The guns that the left hand makes ready with a slap and not by pulling a handle.
pub const SLAPS: [usize; 3] = [0, 4, 7];

/// The guns whose straight magazines fall out by themselves.
pub const FLICKS: [usize; 2] = [0, 4];

/// The way out of a pistol's grip.
pub fn well(slot: usize) -> Option<Vec3> {
    match slot { 1 => Some(Vec3::new(0., -0.973, 0.23)), 5 => Some(Vec3::new(0., -0.989, 0.144)), _ => None }
}

/// How far a reload is and what kind it is.
#[derive(Clone, Copy, Default)]
pub struct Reload {
    /// From 0 to 1; 0 while there is none.
    pub t: f32,
    pub dry: bool,
    pub shells: bool,
    /// Only pistols have one, and how much further an extended magazine reaches out of it.
    pub well: Option<Vec3>,
    pub long: f32,
    pub slap: bool,
    /// An empty rifle magazine is thrown out with a turn of the gun while the hand already fetches the next one.
    pub flick: bool,
    /// How far the gun is turned over for shells.
    pub tilt: f32,
}
impl Reload {
    fn ramp(&self, a: f32, b: f32) -> f32 {
        smoothstep(self.t, a, b)
    }
    /// The gun comes up and turns over to be loaded.
    pub fn lift(&self) -> f32 {
        if self.shells { smoothstep(self.tilt, 0., 1.) } else if self.well.is_some() { self.ramp(0., 0.2) - if self.dry { self.ramp(0.76, 0.97) } else { self.ramp(0.7, 0.94) } } else { self.ramp(0., 0.24) - if self.dry { self.ramp(0.84, 1.) } else { self.ramp(0.75, 1.) } }
    }
    /// How far the magazine is out: down into the pouch and up again as a full one.
    pub fn out(&self) -> f32 {
        if self.shells { self.ramp(0., 0.36) - self.ramp(0.42, 0.7) } else { self.ramp(0.22, 0.43) - if self.dry { self.ramp(0.48, 0.67) } else { self.ramp(0.5, 0.72) } }
    }
    /// The turn of the gun that throws the empty magazine out.
    pub fn fling(&self) -> f32 {
        if self.flick && self.dry { self.ramp(0.02, 0.09) - self.ramp(0.12, 0.26) } else { 0. }
    }
    /// How far the left hand has the bolt back.
    pub fn rack(&self) -> f32 {
        if self.dry && !self.shells && !self.well.is_some() { self.ramp(0.765, 0.82) - self.ramp(0.82, 0.86) } else { 0. }
    }
    /// The jolt when the magazine goes home.
    pub fn seat(&self) -> f32 {
        if self.shells { return self.ramp(0.62, 0.7) - self.ramp(0.7, 0.9) }
        let at = if self.well.is_some() { 0.63 } else if self.dry { 0.66 } else { 0.7 };
        self.ramp(at - 0.04, at) - self.ramp(at, at + 0.1)
    }
    /// The jolt when an empty pistol's slide runs home.
    pub fn snap(&self) -> f32 {
        if self.well.is_some() && self.dry { self.ramp(0.725, 0.745) - self.ramp(0.745, 0.84) } else { 0. }
    }
    /// The way of a pistol's next magazine: up from the belt into view, below the grip, and home.
    fn fresh(&self, well: Vec3) -> (Vec3, Quat) {
        let (up, home) = (self.ramp(0.3, 0.5), self.ramp(0.54, 0.63));
        ((Vec3::new(-0.42, -0.62, 0.2).lerp(well * 0.2, up) + Vec3::new(-0.05, 0., 0.03) * (up * PI).sin()) * (1. - home) + well * self.long, Quat::from_euler(EulerRot::XYZ, 0.35 * (1. - up), 0., -0.45 * (1. - up)))
    }
    /// The way of the magazine, and of the hand on it: how far it moved and how it tips.
    pub fn magazine(&self, rock: f32) -> (Vec3, Quat) {
        if let Some(well) = self.well {
            // The empty one drops out by itself; it is out of the picture before the next one enters.
            let fall = ((self.t - 0.215) / 0.1).max(0.);
            return if self.t < 0.33 { (well * (0.1 * fall + 0.9 * fall * fall + self.long), Quat::IDENTITY) } else { self.fresh(well) };
        }
        if self.flick && self.dry && self.t < 0.33 {
            let fall = ((self.t - 0.06) / 0.12).max(0.);
            return (Vec3::new(-0.12 * fall, -0.25 * fall - 0.7 * fall * fall, 0.03 * fall), Quat::from_rotation_z(0.5 * fall.min(3.)));
        }
        self.carried(rock)
    }
    /// The way of the magazine in the hand of a rifle.
    fn carried(&self, rock: f32) -> (Vec3, Quat) {
        let out = if self.flick && self.dry { 1. - self.ramp(0.36, 0.66) } else { self.out() };
        (Vec3::new(-0.075, -0.48, 0.086) * out, Quat::from_rotation_x(rock * smoothstep(out, 0., 0.5)))
    }
    /// The left hand: from its place on the gun to the magazine, out with it, back with a full one, to the bolt if the gun was dry, and home. Also how much of it is still at its place.
    pub fn left(&self, home: &Hold, magazine: &Hold, pivot: Vec3, rock: f32, pull: Option<&Hold>, open: &Fingers) -> (Hold, f32) {
        let pull = pull.filter(|_| self.dry && !self.shells);
        let (drop, tip) = self.well.map_or_else(|| self.carried(rock), |w| self.fresh(w));
        let mut on = *magazine;
        if self.well.is_some() {
            // It cups the magazine from below; turned about it, the wrist stays straighter while the gun is raised.
            let (base, turn) = (Vec3::new(0., -0.14, 0.14), Quat::from_rotation_x(0.35) * Quat::from_rotation_y(0.52));
            on.palm.translation = base + turn * (on.palm.translation - base);
            on.palm.rotation = turn * on.palm.rotation;
        }
        on.palm.translation = pivot + drop + tip * (on.palm.translation - pivot);
        on.palm.rotation = tip * on.palm.rotation;
        // How far the hand is on each way, and how firmly it holds what it has.
        let (go, bolt, back, grips) = if self.shells {
            let near = smoothstep(self.tilt, 0., 1.);
            (near, 0., 0., [1. - smoothstep(self.tilt, 0., 0.3), self.ramp(0.26, 0.37) - self.ramp(0.68, 0.76), 0.])
        } else if self.well.is_some() {
            (self.ramp(0.03, 0.27), 0., self.ramp(0.68, 0.87), [1. - self.ramp(0., 0.06) + self.ramp(0.83, 0.92), self.ramp(0.2, 0.28) - self.ramp(0.64, 0.7), 0.])
        } else if pull.is_some() {
            (self.ramp(0.04, 0.19), self.ramp(0.68, 0.755), self.ramp(0.87, 0.975), [1. - self.ramp(0., 0.05) + self.ramp(0.955, 1.), self.ramp(0.17, 0.225) - self.ramp(0.665, 0.695), self.ramp(0.74, 0.768) - self.ramp(0.85, 0.88)])
        } else {
            (self.ramp(0.04, 0.19), 0., self.ramp(0.735, 0.93), [1. - self.ramp(0., 0.05) + self.ramp(0.9, 0.98), self.ramp(0.17, 0.225) - self.ramp(0.7, 0.75), 0.])
        };
        let mut hand = home.mix(&on, go);
        let mut fingers = if go < 0.5 { home.fingers } else { magazine.fingers };
        if let Some(p) = pull {
            hand = hand.mix(p, bolt);
            hand.palm.translation += if self.slap { Vec3::X * 0.017 } else { Vec3::Z * 0.095 } * self.rack();
            if bolt > 0.5 { fingers = p.fingers }
        }
        hand = hand.mix(home, back);
        if back > 0.5 { fingers = home.fingers }
        // Ways between things swing out to the side, and an open hand keeps a little clear of what it leaves or takes.
        let arc = |x: f32| (x * PI).sin();
        let swing = arc(go) + arc(bolt) + arc(back);
        let firm = grips.iter().sum::<f32>().clamp(0., 1.);
        hand.palm.translation += Vec3::new(-0.06, -0.035, 0.02) * swing - hand.palm.rotation * Vec3::Y * 0.035 * (1. - firm);
        hand.fingers = Hold { palm: hand.palm, fingers: *open }.mix(&Hold { palm: hand.palm, fingers }, firm).fingers;
        (hand, (1. - go).max(back))
    }
}
impl Arm {
    pub fn bolt(&self) -> Option<&Hold> {
        self.pull.as_ref()
    }
}

/// What the left hand does away from the gun.
#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Act {
    Throw,
    Slash,
    Thrust,
    /// Working a screen or a switch.
    Press,
    /// Taking what lies there.
    Take,
    /// Gripping a lever, a breaker or somebody's bonds and pulling.
    Pull,
    /// Leaving what is in the hand there.
    Place,
    /// Fetching magazines up from the ground.
    Grab,
    /// An injector from the medkit, into the chest.
    Heal,
}
/// A palm by where the fingers point and which way it faces.
pub fn turn(along: Vec3, out: Vec3) -> Quat {
    let along = along.normalize();
    let out = out.reject_from(along).normalize();
    Quat::from_mat3(&Mat3::from_cols(along, out, along.cross(out)))
}
/// A fist by where the fingers point and where the thumb's side does; the blade leans from there towards the fingers.
fn cut(along: Vec3, side: Vec3) -> Quat {
    turn(along, along.cross(side))
}
/// The hand passes these places, each with its time, in one movement: it only rests where the same place comes twice.
fn way(s: f32, keys: &[(f32, Vec3, Quat)]) -> (Vec3, Quat) {
    let i = keys.iter().rposition(|k| k.0 <= s).unwrap_or(0).min(keys.len() - 2);
    // The turns as four numbers each, all on the near side of the first one, so that they pass over into each other like places do.
    let near = keys[i].2;
    let side = |k: usize| if keys[k].2.dot(near) < 0. { -keys[k].2 } else { keys[k].2 };
    let row = |k: usize, c: usize| if c < 3 { keys[k].1[c] } else { side(k).to_array()[c - 3] };
    // How fast it passes each place: never so fast that it shoots past it, and at rest at both ends.
    let speed = |k: usize, c: usize| {
        if k == 0 || k == keys.len() - 1 {
            return 0.;
        }
        let (h, g) = (keys[k].0 - keys[k - 1].0, keys[k + 1].0 - keys[k].0);
        let (a, b) = ((row(k, c) - row(k - 1, c)) / h, (row(k + 1, c) - row(k, c)) / g);
        if a * b <= 0. { 0. } else { 3. * (h + g) / ((2. * g + h) / a + (g + 2. * h) / b) }
    };
    let h = keys[i + 1].0 - keys[i].0;
    let x = ((s - keys[i].0) / h).clamp(0., 1.);
    let (x2, x3) = (x * x, x * x * x);
    let v: [f32; 7] = std::array::from_fn(|c| {
        (2. * x3 - 3. * x2 + 1.) * row(i, c) + (x3 - 2. * x2 + x) * h * speed(i, c) + (3. * x2 - 2. * x3) * row(i + 1, c) + (x3 - x2) * h * speed(i + 1, c)
    });
    (Vec3::new(v[0], v[1], v[2]), Quat::from_xyzw(v[3], v[4], v[5], v[6]).normalize())
}
/// Seconds of pulling the pin, after which the grenade is held ready; how long after letting go it leaves the hand, and until the hands are gone.
pub const READY: f32 = 0.75;
pub const LEAVES: f32 = 0.33;
pub const THROWN: f32 = 0.62;
/// Until when the ring is on the grenade, and until when it hangs on the finger.
pub const TORN: f32 = 0.46;
pub const DROPPED: f32 = 0.66;
/// Both hands with a grenade, `t` seconds after it was reached for; it waits at `READY`. The throwing hand is given as if it were the left one.
pub fn throw(t: f32, fist: &Fingers, hook: &Fingers, open: &Fingers) -> (Hold, Hold) {
    let (v, ramp, r) = (Vec3::new, |a, b| smoothstep(t, a, b), READY);
    let (meet, ready) = (turn(v(0.55, 0.12, -0.83), v(0.8, 0., 0.55)), turn(v(0.3, 0.72, -0.6), v(0.8, -0.1, 0.55)));
    let (over, away) = (turn(v(0.1, 0.55, 0.8), v(0., 0.8, -0.55)), turn(v(0.05, 0.8, -0.6), v(0.1, -0.6, -0.8)));
    let after = turn(v(0.45, -0.4, -0.8), v(0.3, -0.85, 0.4));
    let (at, rotation) = way(t, &[
        (0., v(-0.12, -0.75, -0.55), meet), (0.27, v(-0.07, -0.2, -0.8), meet), (0.42, v(-0.07, -0.19, -0.8), meet), (0.6, v(-0.33, -0.1, -0.8), ready), (r, v(-0.36, -0.12, -0.8), ready),
        (r + 0.12, v(-0.42, 0.02, -0.55), ready), (r + 0.24, v(-0.36, 0.34, -0.45), over), (r + LEAVES, v(-0.2, 0.2, -0.86), away), (r + 0.42, v(0.02, -0.16, -0.9), after), (r + THROWN, v(0.22, -0.85, -0.6), after),
    ]);
    let right = Hold { palm: Transform { translation: at, rotation, scale: Vec3::ONE }, fingers: *fist };
    let right = right.mix(&Hold { fingers: *open, ..right }, ramp(r + LEAVES - 0.05, r + LEAVES + 0.05));
    let (pull, free) = (turn(v(0.9, 0.2, -0.35), v(0.3, -0.25, 0.9)), turn(v(0.5, 0.45, -0.75), v(0.6, -0.55, 0.55)));
    let (at, rotation) = way(t, &[
        (0., v(-0.22, -0.8, -0.55), pull), (0.27, v(-0.14, -0.13, -0.8), pull), (0.42, v(-0.12, -0.12, -0.8), pull), (0.55, v(-0.42, -0.17, -0.74), pull), (r, v(-0.44, -0.34, -0.8), free),
        (r + 0.25, v(-0.4, -0.27, -0.84), free), (r + THROWN, v(-0.42, -0.85, -0.6), free),
    ]);
    let left = Hold { palm: Transform { translation: at, rotation, scale: Vec3::ONE }, fingers: *hook };
    (left.mix(&Hold { fingers: *open, ..left }, 1. - ramp(0.2, 0.32) + ramp(0.58, r)), right)
}
/// The hand drawn back for a cut, going through it with the edge first, and with the point ahead.
fn strokes() -> [Quat; 3] {
    let v = Vec3::new;
    [cut(v(0.55, 0.25, -0.8), v(-0.5, 0.8, -0.3)), cut(v(0.85, -0.1, -0.5), v(0.35, 0.45, -0.8)), cut(v(0.8, 0.59, 0.), v(-0.25, 0.33, -0.9))]
}
/// The same hold for the other hand.
pub fn mirrored(h: &Hold) -> Hold {
    let (t, q) = (h.palm.translation, h.palm.rotation);
    let rotation = Quat::from_xyzw(q.x, -q.y, -q.z, q.w) * Quat::from_rotation_y(PI);
    // Bends look the same on both hands; a finger's spread and every roll go the other way. The thumb's spread is measured towards the palm already.
    let fingers = std::array::from_fn(|f| {
        let [spread, a, b, c, roll] = h.fingers[f];
        [if f == 0 { spread } else { -spread }, a, b, c, -roll]
    });
    Hold { palm: Transform { translation: Vec3::new(-t.x, t.y, t.z), rotation, ..h.palm }, fingers }
}
/// Seconds the injector takes.
pub const HEAL: f32 = 1.95;
/// The left hand away from the gun, seen from the eye; `s` from 0 to 1. Gives the hand and how much of it has left the gun.
/// The part of `Act::Press` that can go round and round: two taps.
pub const TYPED: f32 = 0.8 / 3.;
/// `touch` is what it reaches for, if that is somewhere.
pub fn strike(s: f32, act: Act, touch: Option<Vec3>, fist: &Fingers, open: &Fingers) -> (Hold, f32) {
    let ramp = |a, b| smoothstep(s, a, b);
    let v = Vec3::new;
    let flat = |along: Vec3| turn(along, Vec3::NEG_Y);
    let way = |keys: &[(f32, Vec3, Quat)]| way(s, keys);
    let (at, rotation, shut) = match act {
        Act::Throw => {
            let at = v(-0.2, -0.12, -0.42).lerp(v(0., -0.22, -0.98), ramp(0.12, 0.42)) + Vec3::Y * 0.07 * (PI * ramp(0.1, 0.45)).sin() - Vec3::Y * 0.25 * ramp(0.4, 0.95);
            (at, turn(v(0.1, 0.75, -0.65), Vec3::NEG_Z).slerp(turn(v(0.12, 0.3, -0.95), Vec3::NEG_Y), ramp(0.12, 0.42)), 1. - ramp(0.14, 0.3))
        }
        // Across from left to right with the edge first, and away below.
        Act::Slash => {
            let [up, over, _] = strokes();
            let (at, turn) = way(&[(0., v(-0.4, -0.45, -0.45), up), (0.22, v(-0.46, 0.08, -0.68), up), (0.44, v(0.14, 0.04, -0.92), over), (0.54, v(0.27, -0.06, -0.86), over), (0.84, v(-0.1, -0.66, -0.55), over)]);
            (at, turn, 1.)
        }
        Act::Thrust => {
            let ahead = strokes()[2];
            let (at, turn) = way(&[(0., v(-0.34, -0.5, -0.42), ahead), (0.2, v(-0.3, -0.1, -0.52), ahead), (0.38, v(-0.1, -0.17, -0.98), ahead), (0.54, v(-0.12, -0.19, -0.92), ahead), (0.84, v(-0.3, -0.62, -0.5), ahead)]);
            (at, turn, 1.)
        }
        Act::Press => {
            let (low, on) = (flat(v(0.2, 0.5, -0.9)), flat(v(0.22, 0.1, -1.)));
            let key = touch.unwrap_or(v(-0.08, -0.11, -1.06)) - v(0.22, 0.1, -1.).normalize() * 0.2;
            let (at, turn) = way(&[(0., v(-0.3, -0.5, -0.5), low), (0.24, key, on), (0.64, key, on), (0.88, v(-0.3, -0.62, -0.5), low)]);
            // Three taps, each on another key.
            let typing = ramp(0.22, 0.28) - ramp(0.6, 0.66);
            let tap = ((s - 0.24) / TYPED * 2. * PI).sin().powi(2) * typing;
            (at + v(0.05 * ((s - 0.24) / TYPED * TAU).sin() * typing, 0.025 * typing - 0.03 * tap, -0.07 * tap), turn, 1.)
        }
        Act::Take => {
            let (low, on, back) = (flat(v(0.2, 0.4, -0.9)), flat(v(0.15, -0.35, -1.)), turn(v(0.85, 0.2, -0.45), v(0.3, 0.4, 0.85)));
            let there = touch.unwrap_or(v(-0.02, -0.17, -1.2)) + v(-0.02, 0.07, 0.17);
            let (at, turn) = way(&[(0., v(-0.3, -0.5, -0.5), low), (0.36, there + Vec3::Y * 0.04, on), (0.5, there, on), (0.58, there, on), (0.74, v(-0.12, -0.2, -0.72), back), (0.84, v(-0.13, -0.21, -0.71), back), (0.97, v(-0.3, -0.7, -0.5), back)]);
            (at, turn, ramp(0.42, 0.56))
        }
        // Up to the handle, fingers over it, and down with weight.
        Act::Pull => {
            let (low, on, down) = (turn(v(0.2, 0.6, -0.75), v(0.1, -0.7, -0.7)), turn(v(0.15, 0.8, -0.6), v(0.1, -0.55, -0.85)), turn(v(0.12, 0.3, -0.95), v(0.05, -0.95, -0.3)));
            let there = touch.unwrap_or(v(-0.03, 0., -1.08)) + v(-0.01, -0.02, 0.09);
            let (at, turn) = way(&[(0., v(-0.3, -0.5, -0.5), low), (0.26, there + v(0., 0.03, 0.04), on), (0.36, there, on), (0.42, there, on), (0.6, there + v(-0.02, -0.27, 0.14), down), (0.68, there + v(-0.02, -0.27, 0.14), down), (0.92, v(-0.32, -0.68, -0.5), down)]);
            (at, turn, ramp(0.28, 0.38) - ramp(0.68, 0.78))
        }
        Act::Place => {
            let (carry, on) = (turn(v(0.8, 0.1, -0.6), v(0.1, 0.9, 0.3)), flat(v(0.35, -0.25, -0.9)));
            let there = touch.unwrap_or(v(-0.02, -0.17, -1.2)) + v(-0.03, 0.13, 0.12);
            let (at, turn) = way(&[(0., v(-0.3, -0.6, -0.5), carry), (0.2, v(-0.16, -0.3, -0.92), carry), (0.44, there, on), (0.6, there, on), (0.7, there + v(-0.04, 0.08, 0.14), on), (0.94, v(-0.32, -0.7, -0.5), on)]);
            (at, turn, 1. - ramp(0.56, 0.68))
        }
        Act::Grab => {
            let (low, back) = (flat(v(0.2, -0.3, -0.9)), turn(v(0.75, 0.25, -0.6), v(0.4, 0.3, 0.85)));
            let (at, turn) = way(&[(0., v(-0.3, -0.4, -0.6), low), (0.3, v(-0.16, -0.72, -0.86), low), (0.42, v(-0.15, -0.74, -0.86), low), (0.68, v(-0.17, -0.2, -0.76), back), (0.78, v(-0.18, -0.2, -0.75), back), (1., v(-0.34, -0.75, -0.5), back)]);
            (at, turn, ramp(0.3, 0.42))
        }
        // Held up to be read, turned over, driven into the chest, held there, and thrown away.
        Act::Heal => {
            let (up, tip) = (turn(v(0.75, 0.1, -0.65), v(0.62, 0.05, 0.78)), turn(v(0.6, 0.55, -0.55), v(0.65, -0.1, 0.75)));
            let (chest, off) = (turn(v(0.95, 0.12, -0.28), v(0.05, 0.85, 0.5)), turn(v(0.1, 0.5, -0.85), v(0.8, -0.2, 0.55)));
            let t = s * HEAL;
            let (at, turn) = self::way(t, &[(0., v(-0.32, -0.7, -0.5), up), (0.26, v(-0.22, -0.12, -0.8), up), (0.36, v(-0.22, -0.11, -0.79), up), (0.46, v(-0.24, 0., -0.74), tip), (0.6, v(-0.1, -0.33, -0.56), chest), (0.7, v(-0.1, -0.35, -0.55), chest), (1.34, v(-0.1, -0.34, -0.55), chest), (1.48, v(-0.26, -0.2, -0.66), chest), (1.62, v(-0.6, -0.22, -0.74), off), (HEAL, v(-0.5, -0.7, -0.55), off)]);
            (at, turn, 1. - smoothstep(t, 1.5, 1.6))
        }
    };
    let hand = Hold { palm: Transform { translation: at, rotation, scale: Vec3::ONE }, fingers: *open };
    let (gone, home) = match act { Act::Throw => (0.18, 0.68), Act::Take | Act::Pull | Act::Place => (0.13, 0.9), Act::Grab => (0.16, 0.8), Act::Heal => (0.07, 0.88), _ => (0.13, 0.84) };
    (hand.mix(&Hold { fingers: *fist, ..hand }, shut), ramp(0., gone) - ramp(home, 1.))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::grip::{FILE, Grips};
    const GUNS: [&str; RACK] = ["m4a1", "p226", "ak", "mp5", "m110", "eagle", "m1014", "m249"];
    #[test]
    fn a_follower_is_the_same_at_every_frame_rate_and_stands_still_in_a_pause() {
        let run = |n: usize| {
            let mut f = Follow::default();
            (0..n).for_each(|_| { f.to(Vec3::X, 30., 0.2 / n as f32); });
            f.at.x
        };
        assert!((run(6) - run(48)).abs() < 1e-4 && run(12) > 0.97 && run(12) < 1.);
        let mut f = Follow { at: Vec3::Y, speed: Vec3::X };
        assert!(f.to(Vec3::ZERO, 30., 0.) == Vec3::Y && f.speed == Vec3::X);
    }
    #[test]
    fn arms_reach_without_stretching() {
        let lengths = (0.28, 0.4156);
        let home = Vec3::new(-0.439, 0.032, 0.407);
        for i in 0..400 {
            let a = i as f32;
            let goal = Vec3::new((a * 0.7).sin() * 0.6, (a * 1.3).cos() * 0.8, (a * 0.31).sin());
            let (s, e, _) = reach(home, goal, lengths, Vec3::NEG_Y, Vec3::new(a.sin(), 0.3, a.cos()).normalize());
            assert!((s.distance(e) - lengths.0).abs() < 1e-4 && (e.distance(goal) - lengths.1).abs() < 1e-4, "{goal}");
            assert!(goal.distance(home) > 0.67 || goal.distance(home) < 0.24 || s.distance(home) < 1e-5);
        }
    }
    #[test]
    fn the_other_hand_is_a_mirror_image() {
        let none = Fingers::default();
        let left = Hold { palm: Transform::from_xyz(-0.33, -0.27, -0.88).with_rotation(strokes()[0]), fingers: none };
        let right = mirrored(&left);
        for (axis, sign) in [(Vec3::X, 1.), (Vec3::Y, 1.), (Vec3::Z, -1.)] {
            let there = left.palm.rotation * axis * Vec3::new(-1., 1., 1.);
            assert!((right.palm.rotation * axis * sign).distance(there) < 1e-5);
        }
        let hand = Hold { fingers: [[60., 1., 20., 39., 70.], [5., 59., 44., 53., 3.], [0.; 5], [0.; 5], [0.; 5]], ..left };
        assert_eq!(mirrored(&hand).fingers[..2], [[60., 1., 20., 39., -70.], [-5., 59., 44., 53., -3.]]);
        assert_eq!(mirrored(&mirrored(&hand)).fingers, hand.fingers);
        assert!(mirrored(&right).palm.rotation.angle_between(left.palm.rotation) < 3e-3); // an angle this small is only known to about 0.001
    }
    #[test]
    fn the_free_hand_never_jumps() {
        let g = Grips::parse(FILE);
        for act in [Act::Throw, Act::Slash, Act::Thrust, Act::Press, Act::Take, Act::Pull, Act::Place, Act::Grab, Act::Heal] {
            let seconds = match act { Act::Throw | Act::Slash | Act::Thrust => 0.5, Act::Grab => crate::game::GRAB, Act::Heal => HEAL, _ => crate::game::WORK };
            let frames = (seconds * 240.) as usize;
            let all: Vec<_> = (0..=frames).map(|i| strike(i as f32 / frames as f32, act, None, &g.hold(Body::First, "knife", Place::Left).unwrap().fingers, &g.pose("open"))).collect();
            assert!(all[0].1 == 0. && all[frames].1 == 0., "{act:?} starts and ends on the gun");
            for w in all.windows(2) {
                let speed = w[0].0.palm.translation.distance(w[1].0.palm.translation) * SIZE * 240.;
                assert!(w[1].0.palm.is_finite() && speed < 7., "{act:?} {speed:.1} m/s");
            }
        }
    }
    /// The curve through the places has no corners: the speed never changes at once, and both hands of a throw meet at the ring.
    #[test]
    fn a_throw_is_one_movement() {
        let f = Fingers::default();
        let smooth = |name: &str, seconds: f32, place: &dyn Fn(f32) -> Vec3| {
            let step = 1. / 480.;
            let all: Vec<Vec3> = (0..=(seconds / step) as usize).map(|i| place(i as f32 * step) * SIZE).collect();
            let speeds: Vec<Vec3> = all.windows(2).map(|w| (w[1] - w[0]) / step).collect();
            for (i, w) in speeds.windows(2).enumerate() {
                assert!(w[1].length() < 9. && w[1].distance(w[0]) < 1.4, "{name} at {:.2}: {:.1} m/s, a change of {:.1}", i as f32 * step, w[1].length(), w[1].distance(w[0]));
            }
        };
        smooth("throw", READY + THROWN, &|t| throw(t, &f, &f, &f).1.palm.translation);
        smooth("ring", READY + THROWN, &|t| throw(t, &f, &f, &f).0.palm.translation);
        let (left, right) = throw(0.38, &f, &f, &f);
        assert!(left.palm.translation.distance(mirrored(&right).palm.translation) < 0.3);
    }
    #[test]
    fn a_reload_never_makes_the_hand_jump() {
        let g = Grips::parse(FILE);
        for (slot, gun) in GUNS.into_iter().enumerate() {
            let hold = |p| g.hold(Body::First, gun, p).unwrap();
            let (home, magazine) = (hold(Place::Left), hold(Place::Magazine));
            let shells = slot == 6;
            // Any hand on the bolt will do here: the real one needs the model.
            let pull = HANDLES[slot].map(|h| Hold { palm: Transform::from_translation(Vec3::from(h[0]) - Vec3::X * 0.12).with_rotation(home.palm.rotation), fingers: g.pose("relaxed") });
            for dry in [false, true] {
                let long = crate::game::GUNS[slot].reload_seconds() * if dry { 1.25 } else { 1. };
                let frames = (long * 60.) as usize;
                let mut last: Option<Hold> = None;
                let (mut most, mut turned) = (0f32, 0f32);
                for i in 0..=frames {
                    let t = i as f32 / frames as f32;
                    let r = Reload { t, dry, shells, well: well(slot), long: 0., slap: SLAPS.contains(&slot), flick: FLICKS.contains(&slot), tilt: if shells { (t * long * 5.).min(1.) } else { 0. } };
                    let (now, _) = r.left(&home, &magazine, Vec3::new(0., 0.1, 0.017), 0.3, pull.as_ref(), &g.pose("open"));
                    if let Some(l) = last {
                        most = most.max(l.palm.translation.distance(now.palm.translation));
                        turned = turned.max(l.palm.rotation.angle_between(now.palm.rotation).to_degrees());
                        for (a, b) in l.fingers.iter().flatten().zip(now.fingers.iter().flatten()) {
                            assert!((a - b).abs() < 60., "{gun} finger {a} {b} at {t}");
                        }
                    }
                    last = Some(now);
                }
                // Five metres a second at the very most, for a moment.
                assert!(most * SIZE * 60. < 5. && turned < 25., "{gun} dry {dry}: {:.1} m/s, {turned:.0} degrees", most * SIZE * 60.);
                if !shells {
                    assert!(last.unwrap().palm.translation.distance(home.palm.translation) < 1e-3, "{gun} comes home");
                }
            }
        }
    }
}
