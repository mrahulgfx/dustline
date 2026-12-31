//! Poses a soldier's skeleton: mixes recorded movement, keeps the feet on the ground, the hands on the rifle and the rifle on target.
use crate::{grip::{self, Body, Hand, Place, frame, twist, two_part}, moves::{AIM, BONES, CREEP, DEATH, EASY, LOW, LOW_AIM, Mix, Pose, RUN, STROLL, WALK, clips}, places::elevation, world::smoothstep};
use bevy::prelude::*;
use std::f32::consts::{PI, TAU};

const OFFSET: Vec3 = Vec3::new(-0.176, 0., 0.042);
const HIPS: f32 = 1.056;
const RIFLE_SIZE: f32 = 0.48;

struct Bone {
    entity: Entity,
    parent: Option<usize>,
    rest: Transform,
    now: Transform,
}
struct Limb {
    upper: usize,
    lower: usize,
    end: usize,
    a: f32,
    b: f32,
}
/// What the fingers of a hand can be bent to.
type Fold = [[Quat; 3]; 5];
const ON_GUN: usize = 0;
const ON_MAGAZINE: usize = 1;
const OPEN: usize = 2;
const EASED: usize = 3;

struct Arm {
    limb: Limb,
    left: bool,
    /// Measured in metres, though the skeleton's own measure is a little larger.
    hand: Hand,
    digits: [[usize; 3]; 5],
    /// The pad on the elbow, which must not turn with the forearm.
    pad: Option<usize>,
    /// The wrist on the gun and on its magazine, in the gun's space but in metres.
    wrists: [Transform; 2],
    folds: [Fold; 4],
    fold: Fold,
    /// The fold the fingers have reached.
    folded: Option<usize>,
    /// Which way the elbow is drawn, from the shoulder.
    pole: Vec3,
    /// How far the hand is turned about the forearm.
    turn: f32,
    /// Where the palm should lie.
    goal: Transform,
    /// How the hand was turned on every gun before there were grips.
    old: Quat,
}
/// The arms as the calibration mode draws them, in the soldier's space, left first.
pub struct View3 {
    /// Shoulder, elbow, wrist.
    pub arms: [[Vec3; 3]; 2],
    pub palms: [Transform; 2],
    pub targets: [Transform; 2],
    /// The points the elbows are drawn to.
    pub poles: [Vec3; 2],
}
struct Leg {
    limb: Limb,
    /// Where the foot is in the world and which way it points.
    at: Vec3,
    turn: Quat,
    /// Where its step began, and how much of the step is done; 1 is standing.
    from: (Vec3, Quat),
    part: f32,
    /// How far it is from where the recording has it.
    off: Vec3,
}
/// How high the middle of a knee is over the ground it lies on.
const KNEE: f32 = 0.065;
/// How high the ankle and the root of the toes are over the ground a foot stands on.
const ANKLE: f32 = 0.128;
const TOE: f32 = 0.041;
/// Seconds a foot needs for a step on the spot.
const STEP: f32 = 0.28;
struct Joint {
    bone: usize,
}

/// How far an eyelid turns to shut the eye.
const LID: f32 = 0.6;
/// What the soldier is doing this frame.
#[derive(Default, Clone, Copy)]
pub struct Motion {
    pub at: Vec3,
    pub yaw: f32,
    pub aim: Option<f32>,
    pub kick: f32,
    pub flinch: f32,
    /// Hit for good: which death, seconds into it, and how much of its way over the ground there is room for.
    pub fall: Option<(usize, f32, f32)>,
    /// Seconds of reloading left, from 2.1.
    pub loading: f32,
    /// Stands on something above the ground at this height.
    pub floor: Option<f32>,
    /// Empty hands: the arms hang and swing.
    pub unarmed: bool,
    /// Down on bent knees behind something.
    pub crouch: bool,
    /// A hand on something: 0 for the left one, where, seen from the body, and how far it is on its way there.
    pub reach: Option<(usize, Vec3, f32)>,
}

#[derive(Component)]
pub struct Rig {
    /// Jaw and eyelids, for those who have them: the bone and the body's sideways axis seen from it.
    face: Vec<(usize, Vec3)>,
    bones: Vec<Bone>,
    global: Vec<Transform>,
    /// Where each bone of a recorded pose is in `bones`, and what holds the hips.
    places: [usize; BONES.len()],
    base: Quat,
    hips: Joint,
    spine: Joint,
    head: Joint,
    arms: [Arm; 2],
    legs: [Leg; 2],
    /// Every bone that is ever turned, but for the fingers.
    posed: Vec<usize>,
    gun: &'static str,
    /// Of the grips in `wrists` and `folds`.
    version: u32,
    /// The ends of the gun, in its own space.
    tip: Vec3,
    butt: Vec3,
    /// Close enough for fingers to be seen moving.
    pub near: bool,
    fingers_moved: bool,
    /// Nothing to blend from: just made, or put somewhere else.
    fresh: bool,
    prev: Vec3,
    yaw: f32,
    /// Speed to the left and forwards, and the last way they went, in radians.
    vel: Vec2,
    way: f32,
    /// Round of two steps, from 0 to 1; the left foot comes down at 0.
    cycle: f32,
    /// Whether they are getting anywhere (1) or standing (0), and running (1) or walking (0).
    pace: f32,
    gait: f32,
    pitch: f32,
    /// How far the rifle is up in the shoulder, from carried (0) to on target (1).
    raise: f32,
    /// How far down on the knees, 0 to 1.
    pub low: f32,
    down: f32,
    /// Where the feet of someone standing point; the body turns above them until that gets uncomfortable.
    stand: f32,
    /// Turning on the spot: how far it has come, and to which side.
    round: f32,
    left: bool,
    clock: f32,
    /// The last mix of clips, the one before a change of clips, and how much of that still shows.
    shown: Pose,
    held: Pose,
    cut: f32,
    /// The last pose alive, and how the rifle lay in the right hand.
    last: Pose,
    grip: Transform,
    /// Reloading: the rifle down, the left hand on the magazine, the magazine out.
    lower: f32,
    grab: f32,
    pull: f32,
    flinch: f32,
    /// A foot came down this frame.
    pub stepped: bool,
    pub rifle: Transform,
    pub magazine: f32,
}

/// Wrists on any gun, in its own space, before there were grips: left, on the magazine, right.
const OLD_WRISTS: [Vec3; 3] = [Vec3::new(-0.11, -0.06, -0.02), Vec3::new(-0.05, -0.078, 0.017), Vec3::new(0.08, -0.09, 0.48)];
/// How far the skin of the palms lies in front of the bones, in the guns' space.
const THICK: [f32; 2] = [0.089, 0.067];

/// The muzzle and the end of the stock of a soldier's gun, for a model without nodes that say so.
fn ends(gun: &str) -> (Vec3, Vec3) {
    let muzzle = match gun {
        "ak" => Vec3::new(0., 0.124, -0.969),
        "mp5" => Vec3::new(0., 0.128, -0.771),
        "m110" => Vec3::new(0., 0.118, -1.241),
        _ => Vec3::new(0., 0.11, -0.84),
    };
    (muzzle, Vec3::new(0., 0.031, 0.84))
}
/// Goes towards `to` by no more than `step`.
fn near(from: f32, to: f32, step: f32) -> f32 {
    from + (to - from).clamp(-step, step)
}
fn wrap(a: f32) -> f32 {
    (a + PI).rem_euclid(TAU) - PI
}

impl Rig {
    /// `nodes` lists the model root first, then every descendant after its parent.
    pub fn new(nodes: Vec<(Entity, Option<usize>, String, Transform)>, at: Vec3, yaw: f32, gun: &'static str) -> Option<Self> {
        let names: Vec<String> = nodes.iter().map(|n| n.2.clone()).collect();
        let find = |name: &str| names.iter().position(|n| n.strip_prefix("mixamorig:").and_then(|n| n.rsplit_once('_')).is_some_and(|(n, _)| n == name));
        let mut bones: Vec<Bone> = nodes.into_iter().map(|(entity, parent, _, rest)| Bone { entity, parent, rest, now: rest }).collect();
        bones[0].rest.translation = OFFSET;
        bones[0].now.translation = OFFSET;
        let global = spread(&bones);
        let limb = |upper: usize, lower: usize, end: usize| Limb {
            upper,
            lower,
            end,
            a: global[upper].translation.distance(global[lower].translation),
            b: global[lower].translation.distance(global[end].translation),
        };
        let arm = |side: &str| {
            let left = side == "Left";
            let hand = find(&format!("{side}Hand"))?;
            let mut digits = [[0; 3]; 5];
            let mut chains = [([Transform::IDENTITY; 4], Quat::IDENTITY); 5];
            for (f, name) in ["Thumb", "Index", "Middle", "Ring", "Pinky"].into_iter().enumerate() {
                let mut seen = Transform::IDENTITY;
                for j in 0..4 {
                    let bone = find(&format!("{side}Hand{name}{}", j + 1))?;
                    seen = seen * bones[bone].rest;
                    chains[f].0[j] = seen;
                    if j < 3 {
                        digits[f][j] = bone;
                    }
                }
            }
            let mut hand_shape = Hand::new(chains, left, THICK[!left as usize] * RIFLE_SIZE);
            let palm = hand_shape.palm.rotation;
            hand_shape.palm.translation *= global[hand].scale.x;
            let old = if left { frame(Vec3::new(0.75, 0.3, -0.7), Vec3::new(-0.6, 0., -0.7)) } else { frame(Vec3::new(-0.1, 0.16, -1.), Vec3::Y) };
            let across = chains[1].0[0].translation - chains[4].0[0].translation;
            let rest = digits.map(|d| d.map(|b| bones[b].rest.rotation));
            Some(Arm {
                limb: limb(find(&format!("{side}Arm"))?, find(&format!("{side}ForeArm"))?, hand),
                left,
                digits,
                pad: names.iter().position(|n| n.starts_with(&format!("{side}_Elbow_Pads"))),
                wrists: [Transform::IDENTITY; 2],
                folds: [rest; 4],
                fold: rest,
                folded: Some(ON_GUN),
                pole: Vec3::NEG_Y,
                turn: 0.,
                goal: Transform::IDENTITY,
                old: old * frame(palm * Vec3::X, across).inverse(),
                hand: hand_shape,
            })
        };
        let leg = |side: &str| Some(Leg { limb: limb(find(&format!("{side}UpLeg"))?, find(&format!("{side}Leg"))?, find(&format!("{side}Foot"))?), at, turn: Quat::IDENTITY, from: (at, Quat::IDENTITY), part: 1., off: Vec3::ZERO });
        let joint = |name: &str| Some(Joint { bone: find(name)? });
        let mut places = [0; BONES.len()];
        for (place, name) in places.iter_mut().zip(BONES) {
            *place = find(name)?;
        }
        let (hips, spine, head) = (joint("Hips")?, joint("Spine2")?, joint("Head")?);
        let base = global[bones[hips.bone].parent?].rotation;
        let (arms, legs) = ([arm("Left")?, arm("Right")?], [leg("Left")?, leg("Right")?]);
        let mut posed = vec![0];
        posed.extend(places);
        posed.extend(arms.iter().filter_map(|a| a.pad));
        let face: Vec<_> = ["Jaw", "LeftLid", "RightLid"].into_iter().filter_map(find).map(|b| (b, global[b].rotation.inverse() * Vec3::X)).collect();
        posed.extend(face.iter().map(|f| f.0));
        let (tip, butt) = ends(gun);
        let mut rig = Self {
            face, posed, gun, version: 0, tip, butt, near: true, fingers_moved: true, fresh: true, yaw, lower: 0., grab: 0., pull: 0., flinch: 0.,
            bones, global, places, base, hips, spine, head, arms, legs, prev: at, vel: Vec2::ZERO, way: 0., cycle: 0., pace: 0., gait: 0., pitch: 0., raise: 0., low: 0., down: 0., stand: yaw, round: 0., left: false,
            clock: yaw.abs() * 7., last: clips()[EASY].at(0.), shown: clips()[EASY].at(0.), held: clips()[EASY].at(0.), cut: 0., grip: Transform::IDENTITY, stepped: false, rifle: Transform::IDENTITY, magazine: 0.,
        };
        rig.pose(Motion { at, yaw, ..default() }, 0.);
        Some(rig)
    }

    pub fn hips(&self) -> Vec3 {
        self.global[self.hips.bone].translation
    }
    pub fn head(&self) -> Vec3 {
        self.global[self.head.bone].translation
    }
    /// Capsules for bullets, in the soldier's own space: start, end, radius, and whether it is the head.
    pub fn shapes(&self) -> [(Vec3, Vec3, f32, bool); 6] {
        let at = |i: usize| self.global[i].translation;
        let [l, r] = &self.legs;
        let chest = at(self.spine.bone);
        [
            (self.head() + Vec3::Y * 0.05, self.head() + Vec3::Y * 0.13, 0.125, true),
            (at(self.hips.bone), chest + Vec3::Y * 0.12, 0.21, false),
            (at(l.limb.upper), at(l.limb.lower), 0.1, false),
            (at(l.limb.lower), at(l.limb.end), 0.085, false),
            (at(r.limb.upper), at(r.limb.lower), 0.1, false),
            (at(r.limb.lower), at(r.limb.end), 0.085, false),
        ]
    }
    pub fn muzzle(&self) -> Vec3 {
        self.rifle.transform_point(self.tip)
    }
    /// Takes over what the model of the gun says about its ends.
    pub fn fit(&mut self, [muzzle, butt]: [Option<Vec3>; 2]) {
        (self.tip, self.butt) = (muzzle.unwrap_or(self.tip), butt.unwrap_or(self.butt));
    }
    /// Where their shots are judged from: the same for every gun, so that a long barrel is no advantage.
    pub fn barrel(&self) -> Vec3 {
        self.rifle.transform_point(Vec3::new(0., 0.11, -0.84))
    }
    /// Opens the mouth and shuts the eyes, each 0 to 1.
    pub fn speak(&mut self, open: f32, shut: f32) {
        for (i, (bone, axis)) in self.face.iter().enumerate() {
            let angle = if i == 0 { open * 0.12 } else { shut * LID };
            self.bones[*bone].now.rotation = self.bones[*bone].rest.rotation * Quat::from_axis_angle(*axis, angle);
        }
    }
    pub fn apply(&mut self, bones: &mut Query<&mut Transform, Without<Self>>) {
        let fingers = self.arms.iter().flat_map(|a| a.digits.iter().flatten()).filter(|_| self.fingers_moved);
        for i in self.posed.iter().chain(fingers) {
            if let Ok(mut t) = bones.get_mut(self.bones[*i].entity) {
                t.set_if_neq(self.bones[*i].now);
            }
        }
        self.fingers_moved = false;
    }
    fn palm(&self, i: usize) -> Transform {
        let (wrist, palm) = (self.global[self.arms[i].limb.end], self.arms[i].hand.palm);
        Transform::from_translation(wrist.translation + wrist.rotation * palm.translation).with_rotation(wrist.rotation * palm.rotation)
    }
    pub fn view(&self) -> View3 {
        let at = |b: usize| self.global[b].translation;
        View3 {
            arms: [0, 1].map(|i| [self.arms[i].limb.upper, self.arms[i].limb.lower, self.arms[i].limb.end].map(at)),
            palms: [self.palm(0), self.palm(1)],
            targets: [self.arms[0].goal, self.arms[1].goal],
            poles: [0, 1].map(|i| at(self.arms[i].limb.upper) + self.arms[i].pole * 0.5),
        }
    }
    /// How far each palm is from where it should lie, in metres and degrees, and how far its wrist is bent in degrees; left first.
    #[cfg(test)]
    pub fn hands(&self) -> [(f32, f32, f32); 2] {
        [0, 1].map(|i| {
            let (limb, hand, goal) = (&self.arms[i].limb, &self.arms[i].hand, &self.arms[i].goal);
            let (far, turned) = hand.miss(&self.global[limb.end], goal);
            let fore = self.global[limb.end].translation - self.global[limb.lower].translation;
            (far, turned, (self.palm(i).rotation * Vec3::X).angle_between(fore).to_degrees())
        })
    }

    /// Takes over the grips for this gun when they are new.
    fn learn(&mut self) {
        let version = grip::version();
        if self.version == version {
            return;
        }
        self.version = version;
        let old = grip::old();
        for arm in &mut self.arms {
            if old {
                let rest = arm.digits.map(|d| d.map(|b| self.bones[b].rest.rotation));
                let wrist = |i: usize| Transform::from_translation(OLD_WRISTS[i] * RIFLE_SIZE).with_rotation(arm.old);
                (arm.wrists, arm.folds) = (if arm.left { [wrist(0), wrist(1)] } else { [wrist(2); 2] }, [rest; 4]);
            } else {
                let holds = grip::read(|g| if arm.left { [Place::Left, Place::Magazine] } else { [Place::Right; 2] }.map(|p| g.hold(Body::Third, self.gun, p)));
                let [Some(on), Some(magazine)] = holds else { continue };
                let (open, eased) = grip::read(|g| (g.pose("open"), g.pose("relaxed")));
                arm.wrists = [on, magazine].map(|h| arm.hand.wrist(&Transform { translation: h.palm.translation * RIFLE_SIZE, ..h.palm }));
                arm.folds = [on.fingers, magazine.fingers, open, eased].map(|f| arm.hand.bend(&f));
            }
            if let Some(now) = arm.folded {
                arm.fold = arm.folds[now];
            }
            for (bone, q) in arm.digits.iter().flatten().zip(arm.fold.iter().flatten()) {
                self.bones[*bone].now.rotation = *q;
            }
        }
        self.fingers_moved = true;
    }
    /// Bends the fingers of a hand towards one of its folds.
    fn fold(&mut self, i: usize, to: usize, dt: f32) {
        let arm = &mut self.arms[i];
        if arm.folded == Some(to) || !(self.near || self.fresh) {
            return;
        }
        let t = if self.fresh { 1. } else { (dt * 16.).min(1.) };
        let mut left = 0f32;
        for (bone, (q, goal)) in arm.digits.iter().flatten().zip(arm.fold.iter_mut().flatten().zip(arm.folds[to].iter().flatten())) {
            *q = q.slerp(*goal, t);
            left = left.max(q.angle_between(*goal));
            self.bones[*bone].now.rotation = *q;
        }
        // The last hundredth of a radian is left as it is.
        arm.folded = (left < 0.01).then_some(to);
        self.fingers_moved = true;
    }
    /// Brings a wrist to `goal`, with the elbow drawn towards `pole`.
    fn arm(&mut self, i: usize, goal: Transform, pole: Vec3, dt: f32) {
        let Arm { limb: l, left, hand, pad, turn, .. } = &self.arms[i];
        let (upper, fore, end, size, pad, was) = (l.upper, l.lower, l.end, (l.a, l.b), *pad, *turn);
        let (weight, palm) = (grip::weight(*left), Transform::from_translation(goal.translation + goal.rotation * hand.palm.translation).with_rotation(goal.rotation * hand.palm.rotation));
        let recorded = [upper, fore, end].map(|b| self.bones[b].now.rotation);
        let axis = (goal.translation - self.global[upper].translation).normalize_or(Vec3::NEG_Y);
        let pole = pole.reject_from(axis).normalize_or(Vec3::NEG_Y);
        let pole = if self.fresh { pole } else { self.arms[i].pole.lerp(pole, (dt * 14.).min(1.)) };
        let inv = self.reach(upper, fore, end, size, goal.translation, pole);
        let own = (inv * goal.rotation).normalize();
        // Half of the turn of the hand is the forearm's, or the skin of the wrist would be wrung.
        let along = self.bones[end].rest.translation.normalize();
        let turn = twist(own * self.bones[end].rest.rotation.inverse(), along);
        let turn = if self.fresh { turn } else { turn + TAU * ((was - turn) / TAU).round() };
        let half = Quat::from_axis_angle(along, turn * 0.5);
        self.bones[fore].now.rotation = (self.bones[fore].now.rotation * half).normalize();
        self.bones[end].now.rotation = (half.inverse() * own).normalize();
        if let Some(pad) = pad {
            self.bones[pad].now = Transform::from_rotation(half.inverse()) * self.bones[pad].rest;
        }
        if weight < 1. {
            for (b, q) in [upper, fore, end].into_iter().zip(recorded) {
                self.bones[b].now.rotation = q.slerp(self.bones[b].now.rotation, weight);
            }
        }
        (self.arms[i].pole, self.arms[i].turn, self.arms[i].goal) = (pole, turn, palm);
    }

    /// Bends a two-part limb so its end reaches `goal`. Returns the inverse direction of the last part.
    fn reach(&mut self, upper: usize, lower: usize, end: usize, (a, b): (f32, f32), goal: Vec3, pole: Vec3) -> Quat {
        let parent = self.global[self.bones[upper].parent.unwrap()];
        let mut inv = parent.rotation.inverse();
        let root = parent.transform_point(self.bones[upper].now.translation);
        let (bend, goal) = two_part(root, goal, (a, b), pole);
        for (bone, next, from, target) in [(upper, lower, root, bend), (lower, end, bend, goal)] {
            let rest = self.bones[bone].rest.rotation;
            let dir = rest * self.bones[next].rest.translation.normalize();
            let now = Quat::from_rotation_arc(dir, (inv * (target - from).normalize()).normalize()) * rest;
            self.bones[bone].now.rotation = now;
            inv = now.inverse() * inv;
        }
        inv
    }

    /// Walking, the feet go where the recording has them. Else they stay where they stand until that is too far off, and then step there one by one.
    fn step(&mut self, goals: [(Vec3, Quat); 2], dt: f32) {
        let (walks, turning, left) = (self.vel.length() > 0.25, self.round > 0., self.left);
        let keep = if self.fresh { 0. } else { 1. - crate::world::ease(10., dt) };
        if walks || self.fresh {
            for (leg, (at, turn)) in self.legs.iter_mut().zip(goals) {
                leg.off *= keep;
                (leg.at, leg.turn, leg.part) = (at + leg.off, turn.slerp(leg.turn, keep), 1.);
            }
            return;
        }
        if self.legs.iter().all(|l| l.part >= 1.) {
            let far = [0, 1].map(|i| (self.legs[i].at.distance(goals[i].0) + 0.25 * self.legs[i].turn.angle_between(goals[i].1)) * if turning && left == (i == 0) { 1.5 } else { 1. });
            let first = (far[1] > far[0]) as usize;
            if far[first] > if turning || self.low * (1. - self.low) > 0. { 0.06 } else { 0.12 } {
                let l = &mut self.legs[first];
                (l.from, l.part) = ((l.at, l.turn), 0.);
            }
        }
        for (leg, (at, turn)) in self.legs.iter_mut().zip(goals) {
            if leg.part < 1. {
                leg.part = (leg.part + dt / STEP).min(1.);
                let there = smoothstep(leg.part, 0., 1.);
                leg.at = leg.from.0.lerp(at, there) + Vec3::Y * 0.07 * (PI * leg.part).sin();
                leg.turn = leg.from.1.slerp(turn, there);
            }
            leg.off = leg.at - at;
        }
    }

    /// Mixes the recordings that fit what the soldier does.
    fn choose(&mut self, m: &Motion, dt: f32) -> Pose {
        let clips = clips();
        let moved = m.at.xz() - self.prev.xz();
        let reset = self.fresh;
        let was_off = wrap(self.yaw - self.stand);
        (self.prev, self.yaw) = (m.at, m.yaw);
        self.clock += dt;
        let ease = |rate: f32| if reset { 1. } else { (dt * rate).min(1.) };
        let vel = if reset { Vec2::ZERO } else if dt == 0. { self.vel } else { Vec2::from_angle(m.yaw).rotate(moved) / dt };
        self.vel = self.vel.lerp(vel, ease(12.));
        let speed = self.vel.length();
        // From one clip to a quite different one: the last pose fades out over the new one.
        let mut cut = false;
        if speed > 0.25 {
            let way = std::f32::consts::FRAC_PI_2 - self.vel.to_angle();
            cut |= wrap(way - self.way).abs() > 0.7;
            self.way = way;
        }
        self.pace += ((speed > 0.2) as i8 as f32 - self.pace) * ease(8.);
        self.gait += (smoothstep(speed, 1.7, 3.3) - self.gait) * ease(6.);
        self.raise += (m.aim.is_some() as i8 as f32 - self.raise) * ease(7.);
        // The body goes down no faster than the feet find their places.
        self.down = near(self.down, m.crouch as i8 as f32, if reset { 1. } else { dt / 0.65 });
        self.low = smoothstep(self.down, 0., 1.);

        // Standing, the feet stay where they are while the waist turns, until they have to step round.
        if reset || speed > 0.2 {
            // Walking off, the legs come round to where the body faces.
            (self.stand, self.round) = (m.yaw - was_off * (1. - ease(10.)), 0.);
        }
        let off = wrap(m.yaw - self.stand);
        if self.round == 0. && speed <= 0.2 && off.abs() > 0.75 {
            (self.round, self.left) = (0.001, off > 0.);
        }
        if self.round > 0. {
            let step = dt / 0.62;
            // Whatever is left to turn is shared over what is left of the step.
            self.stand += off * (step / (1. - self.round).max(step)).min(1.);
            self.round += step;
            if self.round >= 1. {
                self.round = 0.;
            }
        }

        let mut mix = Mix::default();
        let (pace, low, raise) = (self.pace, self.low, self.raise);
        let still = 1. - pace;
        let idle = |clip: usize| clips[clip].at((self.clock / clips[clip].seconds()).fract());
        mix.add(&idle(LOW), still * low * (1. - raise));
        mix.add(&idle(LOW_AIM), still * low * raise);
        let up = still * (1. - low);
        let (mut easy, aimed) = (idle(EASY), idle(AIM));
        // The patrol clip scans through 260 degrees. Bystanders face their scene partners.
        if m.unarmed || m.reach.is_some() {
            let rest = clips[EASY].at(0.);
            for i in 1..14 {
                easy.turns[i] = rest.turns[i].slerp(easy.turns[i], 0.22);
            }
        }
        easy.turns[5] = Quat::IDENTITY.slerp(easy.turns[5], if m.unarmed { 0.62 } else { 0.48 });
        mix.add(&easy, up * (1. - raise));
        mix.add(&aimed, up * raise);

        // One of eight ways to go, or something between two of them.
        let eighth = (self.way / std::f32::consts::FRAC_PI_4).rem_euclid(8.);
        let (one, part) = (eighth as usize % 8, eighth.fract());
        // Patrolling, the rifle hangs across the body.
        let easy = (1. - raise) * smoothstep(self.way.cos(), 0.4, 0.9);
        let gait = self.gait * (1. - low);
        let sets = [(CREEP, low), (RUN, gait), (WALK, (1. - low - gait).max(0.) * (1. - easy))];
        let mut going = [(STROLL, (1. - low - gait).max(0.) * easy); 7];
        for (i, (set, w)) in sets.into_iter().enumerate() {
            (going[1 + 2 * i], going[2 + 2 * i]) = ((set + one, w * (1. - part)), (set + (one + 1) % 8, w * part));
        }
        let length: f32 = going.iter().map(|(clip, w)| clips[*clip].travel.length() * w).sum();
        let before = self.cycle;
        self.cycle = (self.cycle + if reset { 0. } else { speed * dt / length.max(0.5) }).fract();
        self.stepped = pace > 0.5 && (self.cycle < before || (before < 0.5 && self.cycle >= 0.5));
        for (clip, w) in going {
            mix.add(&clips[clip].at(self.cycle), pace * w);
        }
        let mut pose = mix.done();
        // Kneeling, the toes bend and lie flat on the ground; the recording stands on their tips.
        for i in [17, 21] {
            let side = |q: Quat| { let x = q * Vec3::X; x.z.atan2(x.x) };
            let (was, flat) = (pose.turns[i], clips[AIM].at(0.).turns[i]);
            pose.turns[i] = was.slerp(Quat::from_rotation_y(wrap(side(flat) - side(was))) * flat, low * still);
        }
        if cut && !reset {
            (self.cut, self.held) = (1., self.shown);
        }
        self.cut = if reset { 0. } else { (self.cut - dt * 4.).max(0.) };
        if self.cut > 0. {
            let held = smoothstep(self.cut, 0., 1.);
            let mut mix = Mix::default();
            mix.add(&self.held, held);
            mix.add(&pose, 1. - held);
            pose = mix.done();
        }
        self.shown = pose;
        pose
    }

    pub fn pose(&mut self, m: Motion, dt: f32) {
        // Without a gun nobody bends over its sights.
        let m = Motion { aim: m.aim.filter(|_| !m.unarmed), ..m };
        if let Some(fall) = m.fall {
            return self.die(&m, fall, dt);
        }
        self.learn();
        self.fresh |= m.at.xz().distance(self.prev.xz()) > 0.6;
        let mut pose = self.choose(&m, dt);
        let step = if self.fresh { f32::MAX } else { dt * 7. };
        let swap = (1. - m.loading / 2.1 - 0.1).max(0.);
        self.lower = near(self.lower, smoothstep(swap, 0., 0.22) - smoothstep(swap, 0.62, 0.9), step);
        self.grab = near(self.grab, smoothstep(swap, 0., 0.18) - smoothstep(swap, 0.66, 0.9), step);
        self.pull = near(self.pull, smoothstep(swap, 0.22, 0.38) - smoothstep(swap, 0.46, 0.62), step);
        self.flinch = near(self.flinch, m.flinch, step * 2.);
        let (lower, grab, flinch) = (self.lower, self.grab, self.flinch * self.flinch);
        self.magazine = -0.38 * self.pull;
        self.pitch += (m.aim.unwrap_or(0.) - self.pitch) * if self.fresh { 1. } else { (dt * 9.).min(1.) };

        // The hips stay with the feet, and the waist takes up the rest of the turn.
        let hip = (self.stand - m.yaw + PI).rem_euclid(TAU) - PI;
        pose.hips = Quat::from_rotation_y(hip) * pose.hips;
        let nod = self.pitch * self.raise - 0.05 * m.kick - 0.42 * flinch;
        for (i, q) in pose.turns.iter_mut().enumerate() {
            let (turn, tilt) = match i {
                0 | 14.. => (1., 0.),
                1 => (0.66, 0.2),
                2 => (0.33, 0.5),
                _ => (0., 1.),
            };
            *q = Quat::from_rotation_y(hip * turn) * Quat::from_rotation_x(nod * tilt) * *q;
        }
        // Behind the sights: the head bows to the stock, and the shoulder comes up to it.
        for (i, part) in [(4, 0.6), (5, 1.)] {
            pose.turns[i] = Quat::from_euler(EulerRot::ZXY, 0.12 * self.raise * part, 0.2 * self.raise * part, 0.) * pose.turns[i];
        }
        pose.turns[10] = Quat::from_rotation_z(-0.4 * self.raise) * pose.turns[10];
        self.wear(&pose, 0.);

        // Each foot stands on the ground under it, and the body comes down with the lower one.
        let out = Quat::from_rotation_y(m.yaw);
        // In a turn on the spot the feet go straight to where it ends.
        let ahead = Quat::from_rotation_y(if self.round > 0. { wrap(m.yaw - self.stand) } else { 0. });
        let feet = [0, 1].map(|i| {
            let l = &self.legs[i].limb;
            let [hip, knee, foot] = [l.upper, l.lower, l.end].map(|b| self.global[b].translation);
            let at = m.at + ahead * out * foot;
            let rise = (m.floor.unwrap_or_else(|| elevation(at.x, at.z)) - m.at.y).clamp(-0.25, 0.25);
            // Standing or kneeling, the heel or the toes touch the ground; the recordings hold some feet above it.
            let toe = self.global[self.places[17 + 4 * i]].translation.y;
            let sole = (foot.y - ANKLE).min(toe - TOE) * (1. - self.pace);
            (at + Vec3::Y * (rise - sole), (ahead * out * pose.turns[16 + 4 * i]).normalize(), knee - (hip + foot) / 2., rise)
        });
        self.step(feet.map(|f| (f.0, f.1)), dt);
        let goals = [0, 1].map(|i| out.inverse() * (self.legs[i].at - m.at));
        // Someone kneeling comes up a little to step round, and nobody stands higher than both legs reach.
        let mut body = feet[0].3.min(feet[1].3).min(0.) + 0.12 * self.low * (PI * self.round).sin().max(0.);
        for (leg, goal) in self.legs.iter().zip(goals) {
            let (hip, most) = (self.global[leg.limb.upper].translation, leg.limb.a + leg.limb.b - 0.004);
            body = body.min(goal.y + (most * most - hip.xz().distance_squared(goal.xz())).max(0.).sqrt() - hip.y);
        }
        // The knee somebody kneels on lies on the ground, not in it.
        for i in [0, 1, 0, 1] {
            let l = &self.legs[i].limb;
            let hip = self.global[l.upper].translation + Vec3::Y * body;
            body += (feet[i].3 + KNEE - two_part(hip, goals[i], (l.a, l.b), feet[i].2).0.y).max(0.) * self.low;
        }
        self.wear(&pose, body);
        for (i, goal) in goals.into_iter().enumerate() {
            let l = &self.legs[i].limb;
            let (upper, knee, end, size) = (l.upper, l.lower, l.end, (l.a, l.b));
            let inv = self.reach(upper, knee, end, size, goal, feet[i].2);
            self.bones[end].now.rotation = (inv * out.inverse() * self.legs[i].turn).normalize();
        }

        // The rifle lies in the recorded hands; on target it points exactly where they aim.
        let hands = [0, 1].map(|i| self.global[self.arms[i].limb.end].translation);
        let elbows = [0, 1].map(|i| self.global[self.arms[i].limb.lower].translation - self.global[self.arms[i].limb.upper].translation);
        let [on_left, on_right] = [0, 1].map(|i| self.arms[i].wrists[ON_GUN]);
        let carried = frame(hands[0] - hands[1], Vec3::Y) * frame(on_left.translation - on_right.translation, Vec3::Y).inverse();
        // The recorded rifle is shorter; ours points further ahead and down, or the left wrist would be bent double.
        let ready = Quat::from_rotation_y(PI + 0.1) * Quat::from_rotation_x(-0.12);
        let carried = carried.slerp(ready, 0.35);
        let aimed = Quat::from_rotation_x(self.pitch - 0.25 * flinch) * Quat::from_rotation_y(PI);
        let rotation = Quat::from_rotation_x(-0.32 * lower - 0.085 * m.kick) * carried.slerp(aimed, self.raise) * Quat::from_rotation_z(-0.32 * lower);
        let carry = hands[1] + Vec3::new(0.12, 0.01, 0.055) - rotation * on_right.translation;
        // Up at the eye, with the stock in the shoulder. Every sight is as high over the middle of its gun, but the stocks are not.
        let (head, shoulder) = (self.head(), self.global[self.arms[1].limb.upper].translation);
        let butt = Vec3::new(head.x - 0.045, head.y - 0.088, shoulder.z + 0.185);
        let sighted = butt - rotation * self.butt.with_y(0.04) * RIFLE_SIZE;
        self.rifle = Transform { translation: carry.lerp(sighted, self.raise) - Vec3::new(0., 0.1 * lower, 0.04 * m.kick), rotation, scale: Vec3::splat(RIFLE_SIZE) };
        let swing = (self.cycle * TAU).cos() * self.pace * (0.16 + 0.14 * self.gait);
        if m.unarmed {
            for i in 0..2 {
                let Arm { limb: l, hand, left, .. } = &self.arms[i];
                let side = if *left { 1. } else { -1. };
                let goal = Vec3::new(side * 0.27, 0.99 + pose.hips.y - 1.04 + 0.4 * swing.abs(), 0.06 - side * swing);
                let (to, share) = m.reach.filter(|r| r.0 == i).map_or((goal, 0.), |r| (r.1, r.2));
                let goal = goal.lerp(to, share);
                let pole = Vec3::new(side * 0.25, 0., -1.).lerp(Vec3::new(side * 0.7, -1., -0.2), share);
                // The hand goes on where the forearm points, with the palm to the thigh.
                let (elbow, end) = two_part(self.global[l.upper].translation, goal, (l.a, l.b), pole);
                let palm = frame(end - elbow, (end - elbow).cross(Vec3::new(-side, 0., -0.35)));
                let rotation = palm * Quat::from_rotation_x(-std::f32::consts::FRAC_PI_2) * hand.palm.rotation.inverse();
                self.arm(i, Transform::from_translation(goal).with_rotation(rotation), pole, dt);
                self.fold(i, EASED, dt);
            }
        } else {
            // The left hand lets go, swings out below the rifle, and moves with the magazine.
            let on_magazine = self.arms[0].wrists[ON_MAGAZINE];
            let out = Vec3::new(-0.03, -0.05, 0.) * 4. * grab * (1. - grab) + Vec3::Y * self.magazine * RIFLE_SIZE * grab;
            let on_left = Transform::from_translation(on_left.translation.lerp(on_magazine.translation, grab) + out).with_rotation(on_left.rotation.slerp(on_magazine.rotation, grab));
            // The rifle comes to where both hands get to it, and if they cannot, stays in the right one.
            for i in [1, 0, 1, 0, 1] {
                let (l, on) = (&self.arms[i].limb, [on_left, on_right][i]);
                let to = self.rifle.translation + rotation * on.translation - self.global[l.upper].translation;
                self.rifle.translation -= to - to.clamp_length_max(l.a + l.b - 0.004);
            }
            for i in [1, 0] {
                let (on, l, hand) = ([on_left, on_right][i], &self.arms[i].limb, &self.arms[i].hand);
                let goal = Transform::from_translation(self.rifle.translation + rotation * on.translation).with_rotation(rotation * on.rotation);
                // The elbow between where it was recorded and right behind the hand.
                let (shoulder, side) = (self.global[l.upper].translation, 1. - 2. * i as f32);
                let axis = (goal.translation - shoulder).normalize_or(Vec3::NEG_Y);
                let behind = goal.translation - goal.rotation * hand.palm.rotation * Vec3::X * l.b - shoulder;
                let pole = elbows[i].reject_from(axis).normalize_or_zero() * 0.7 + behind.reject_from(axis).normalize_or_zero() * 0.53 + Vec3::new(side * 0.8, -1.36, 0.);
                let goal = match m.reach {
                    Some((which, to, share)) if which == i => {
                        // The palm closes round it from the outside, thumb up.
                        let way = to - shoulder;
                        let there = frame(way, way.cross(Vec3::new(-side, 0., 0.))) * Quat::from_rotation_x(-std::f32::consts::FRAC_PI_2) * hand.palm.rotation.inverse();
                        Transform::from_translation(goal.translation.lerp(to - there * hand.palm.translation, share)).with_rotation(goal.rotation.slerp(there, share))
                    }
                    _ => goal,
                };
                self.arm(i, goal, pole, dt);
            }
            self.fold(0, if grab < 0.03 { ON_GUN } else if grab < 0.8 { OPEN } else { ON_MAGAZINE }, dt);
            self.fold(1, ON_GUN, dt);
        }
        self.spread();
        self.grip = Transform::from_matrix(self.global[self.arms[1].limb.end].to_matrix().inverse() * self.rifle.to_matrix());
        // A death starts from what was really seen.
        self.last.hips = self.bones[0].now.translation - OFFSET + Vec3::Y * HIPS;
        for (turn, bone) in self.last.turns.iter_mut().zip(self.places) {
            *turn = self.global[bone].rotation;
        }
        self.fresh = false;
    }

    /// Goes down for good, with the rifle still in the right hand.
    fn die(&mut self, m: &Motion, (death, seconds, room): (usize, f32, f32), dt: f32) {
        self.learn();
        self.fold(0, EASED, dt * 0.4);
        self.pull = near(self.pull, 0., dt * 7.);
        self.magazine = -0.38 * self.pull;
        let clip = &clips()[DEATH + death];
        let mut pose = clip.at(seconds * 1.25 / clip.seconds());
        pose.hips *= Vec3::new(room, 1., room);
        let on = m.at + Quat::from_rotation_y(m.yaw) * pose.hips;
        let rise = (m.floor.unwrap_or_else(|| elevation(on.x, on.z)) - m.at.y).clamp(-0.6, 0.6);
        let mut mix = Mix::default();
        let fresh = smoothstep(seconds, 0., 0.25);
        mix.add(&self.last, 1. - fresh);
        mix.add(&pose, fresh);
        let pose = mix.done();
        self.wear(&pose, rise * fresh);
        // The recording starts with a jolt that would lift a soldier in this much kit off the ground.
        let sole = self.legs.iter().map(|l| self.global[l.limb.end].translation.y).fold(f32::MAX, f32::min) - rise * fresh - 0.13;
        if pose.hips.y > 0.6 && sole > 0. {
            self.wear(&pose, rise * fresh - sole);
        }
        self.rifle = self.global[self.arms[1].limb.end] * self.grip;
        // Heard once, when the body meets the ground.
        let height = |s: f32| clip.at(s.max(0.) * 1.25 / clip.seconds()).hips.y;
        self.stepped = height(seconds) < 0.42 && height(seconds - dt) >= 0.42;
    }

    /// Puts a pose on the skeleton, `rise` above the ground.
    fn wear(&mut self, pose: &Pose, rise: f32) {
        // The model's own hips are at x 0.176, z -0.042 and this high.
        self.bones[0].now.translation = OFFSET + pose.hips + Vec3::Y * (rise - HIPS);
        for (i, bone) in self.places.into_iter().enumerate() {
            let parent = self.bones[bone].parent;
            let above = self.places[..i].iter().position(|p| Some(*p) == parent).map_or(self.base, |p| pose.turns[p]);
            self.bones[bone].now.rotation = (above.inverse() * pose.turns[i]).normalize();
        }
        self.spread();
    }
    fn spread(&mut self) {
        for (i, b) in self.bones.iter().enumerate() {
            self.global[i] = b.parent.map_or(b.now, |p| self.global[p] * b.now);
        }
    }
}

fn spread(bones: &[Bone]) -> Vec<Transform> {
    let mut out: Vec<Transform> = Vec::with_capacity(bones.len());
    for b in bones {
        out.push(b.parent.map_or(b.now, |p| out[p] * b.now));
    }
    out
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn legs_keep_a_human_rhythm() {
        // Steps a second at the speeds soldiers walk, creep and run.
        for (set, speeds) in [(STROLL, 0.9..1.3), (WALK, 1.1..2.), (CREEP, 1.1..2.), (RUN, 2.9..4.3)] {
            for speed in [speeds.start, speeds.end] {
                let steps = 2. * speed / clips()[set].travel.length();
                assert!((1.1..4.).contains(&steps), "{steps:.1} steps a second at {speed} m/s");
            }
        }
    }
    /// Just enough JSON for the nodes of a model.
    #[derive(Debug, Clone)]
    enum Json {
        Number(f32),
        Text(String),
        List(Vec<Json>),
        Map(Vec<(String, Json)>),
        Other,
    }
    impl Json {
        fn read(s: &[u8], i: &mut usize) -> Self {
            let skip = |i: &mut usize| while matches!(s[*i], b' ' | b'\n' | b'\r' | b'\t' | b',' | b':') { *i += 1 };
            skip(i);
            let from = *i;
            *i += 1;
            match s[from] {
                b'"' => {
                    while s[*i] != b'"' {
                        *i += 1 + (s[*i] == b'\\') as usize;
                    }
                    *i += 1;
                    Self::Text(String::from_utf8_lossy(&s[from + 1..*i - 1]).into())
                }
                open @ (b'[' | b'{') => {
                    let mut all = vec![];
                    loop {
                        skip(i);
                        if matches!(s[*i], b']' | b'}') {
                            *i += 1;
                            break;
                        }
                        all.push(Self::read(s, i));
                    }
                    if open == b'[' {
                        return Self::List(all);
                    }
                    Self::Map(all.chunks(2).map(|p| (p[0].text().into(), p[1].clone())).collect())
                }
                _ => {
                    while !matches!(s[*i], b',' | b']' | b'}' | b' ' | b'\n' | b'\r') {
                        *i += 1;
                    }
                    std::str::from_utf8(&s[from..*i]).unwrap().parse().map_or(Self::Other, Self::Number)
                }
            }
        }
        fn get(&self, name: &str) -> Option<&Self> {
            let Self::Map(all) = self else { return None };
            all.iter().find(|p| p.0 == name).map(|p| &p.1)
        }
        fn text(&self) -> &str {
            if let Self::Text(t) = self { t } else { "" }
        }
        fn list(&self) -> &[Self] {
            if let Self::List(l) = self { l } else { &[] }
        }
        fn numbers(&self, name: &str) -> Vec<f32> {
            self.get(name).map_or(vec![], |l| l.list().iter().map(|n| if let Self::Number(n) = n { *n } else { 0. }).collect())
        }
    }
    /// The soldiers' own skeleton, as the game gets it.
    fn rig(gun: &'static str) -> Rig {
        let raw = std::fs::read(concat!(env!("CARGO_MANIFEST_DIR"), "/assets/models/characters_soldier_tac.glb")).unwrap();
        let json = Json::read(&raw[20..], &mut 0);
        let nodes = json.get("nodes").unwrap().list();
        let mut list = vec![(Entity::PLACEHOLDER, None, String::new(), Transform::IDENTITY)];
        let mut stack: Vec<(usize, usize)> = json.get("scenes").unwrap().list()[0].numbers("nodes").iter().map(|n| (*n as usize, 0)).collect();
        while let Some((node, parent)) = stack.pop() {
            let n = &nodes[node];
            let mut t = Transform::IDENTITY;
            if let [x, y, z] = n.numbers("translation")[..] {
                t.translation = Vec3::new(x, y, z);
            }
            if let [x, y, z, w] = n.numbers("rotation")[..] {
                t.rotation = Quat::from_xyzw(x, y, z, w);
            }
            if let [x, y, z] = n.numbers("scale")[..] {
                t.scale = Vec3::new(x, y, z);
            }
            stack.extend(n.numbers("children").iter().map(|c| (*c as usize, list.len())));
            list.push((Entity::PLACEHOLDER, Some(parent), n.get("name").map_or("", |n| n.text()).into(), t));
        }
        Rig::new(list, Vec3::ZERO, 0., gun).unwrap()
    }
    const DT: f32 = 1. / 60.;
    const STILL: Motion = Motion { at: Vec3::ZERO, yaw: 0., aim: None, kick: 0., flinch: 0., fall: None, loading: 0., floor: Some(0.), unarmed: false, crouch: false, reach: None };
    const GUNS: [&str; 4] = ["m4a1", "ak", "mp5", "m110"];
    #[test]
    fn palms_are_where_the_workshop_measured_them() {
        let r = rig("m4a1");
        for (arm, at) in r.arms.iter().zip([Vec3::new(0.0092, 0.1721, 0.0661), Vec3::new(-0.0173, 0.1520, 0.0464)]) {
            let scale = r.global[arm.limb.end].scale.x;
            assert!((arm.hand.palm.translation / scale).distance(at * RIFLE_SIZE) < 0.001, "{} {scale}", arm.hand.palm.translation / scale);
        }
    }
    #[test]
    fn both_hands_stay_on_every_gun() {
        let mut wrong = vec![];
        for gun in GUNS {
            for (name, speed, m) in [
                ("stand", 0., STILL),
                ("aim", 0., Motion { aim: Some(0.), ..STILL }),
                ("aim up", 0., Motion { aim: Some(-0.5), ..STILL }),
                ("aim down", 0., Motion { aim: Some(0.5), ..STILL }),
                ("crouch", 0., Motion { crouch: true, ..STILL }),
                ("crouch aim", 0., Motion { crouch: true, aim: Some(0.), ..STILL }),
                ("walk", 1.2, STILL),
                ("walk aim", 1.8, Motion { aim: Some(0.), ..STILL }),
                ("run", 4., STILL),
                ("reload", 0., Motion { loading: 2.1, aim: Some(0.), ..STILL }),
            ] {
                let mut r = rig(gun);
                let (mut m, mut worst) = (m, [(0f32, 0f32, 0f32); 2]);
                for i in 0..240 {
                    m.at.z += speed * DT;
                    r.pose(m, DT);
                    if name == "reload" && i > 60 {
                        m.loading = (m.loading - DT).max(0.);
                    }
                    if i > 60 {
                        for (w, h) in worst.iter_mut().zip(r.hands()) {
                            *w = (w.0.max(h.0), w.1.max(h.1), w.2.max(h.2));
                        }
                    }
                }
                println!("{gun:5} {name:10} left {:.3} m {:.1} bend {:.0}   right {:.3} m {:.1} bend {:.0}   turns {:.0} {:.0}", worst[0].0, worst[0].1, worst[0].2, worst[1].0, worst[1].1, worst[1].2, r.arms[0].turn.to_degrees(), r.arms[1].turn.to_degrees());
                wrong.extend(worst.iter().filter(|(far, turned, bend)| *far > 0.01 || *turned > 5. || *bend > 75.).map(|w| format!("{gun} {name}: {w:.2?}")));
            }
        }
        assert!(wrong.is_empty(), "{wrong:#?}");
    }
    /// The furthest any joint goes in one frame beside how the body itself moves, and the most any bone turns.
    fn jumps(r: &mut Rig, name: &str, frames: usize, mut next: impl FnMut(usize) -> Motion) -> (f32, f32) {
        let mut worst = (0f32, 0f32, 0, 0, 0, 0);
        for i in 0..frames {
            let was: Vec<Transform> = r.global.clone();
            r.pose(next(i), DT);
            for (b, (now, was)) in r.global.iter().zip(&was).enumerate() {
                let (far, turned) = (now.translation.distance(was.translation), now.rotation.angle_between(was.rotation).to_degrees());
                let known = r.places.iter().position(|p| *p == b);
                if let Some(k) = known.filter(|_| i > 0) {
                    if far > worst.0 { (worst.0, worst.2, worst.3) = (far, k, i) }
                    if turned > worst.1 { (worst.1, worst.4, worst.5) = (turned, k, i) }
                }
            }
        }
        println!("{name:26} {:.3} m by {} at {}   {:.1} degrees by {} at {}", worst.0, BONES[worst.2], worst.3, worst.1, BONES[worst.4], worst.5);
        (worst.0, worst.1)
    }
    #[test]
    fn an_unarmed_character_keeps_the_scene_in_view() {
        let mut r = rig("m4a1");
        for _ in 0..340 {
            r.pose(Motion { unarmed: true, ..STILL }, 1. / 30.);
            let forward = r.global[r.head.bone].rotation * Vec3::Z;
            assert!(forward.z > 0.8, "idle gaze {forward:?}");
        }
    }

    /// How far the feet of someone who stays in place are dragged over the ground: only a lifted foot may go anywhere.
    #[test]
    fn feet_do_not_slide() {
        for unarmed in [false, true] {
            let aim = Some(0.);
            let mut r = rig("m4a1");
            let mut wrong = vec![];
            let mut yaw = 0f32;
            let mut run = |name: &str, frames: usize, crouch: bool, aim: Option<f32>, spin: f32| {
                let mut slid = [0f32; 2];
                let mut knee = f32::MAX;
                for i in 0..frames {
                    let ankles = |r: &Rig, yaw: f32| [0, 1].map(|k| Quat::from_rotation_y(yaw) * r.global[r.legs[k].limb.end].translation);
                    let was = ankles(&r, yaw);
                    yaw += if (i as f32) < frames as f32 * 0.7 { spin * DT } else { 0. };
                    r.pose(Motion { yaw, aim, crouch, unarmed, ..STILL }, DT);
                    for (k, (now, was)) in ankles(&r, yaw).into_iter().zip(was).enumerate() {
                        // A foot on its way up or down, or well off the ground, is stepping.
                        if (now.y - was.y).abs() < 0.002 && now.y < 0.175 { slid[k] += now.xz().distance(was.xz()) }
                        knee = knee.min(r.global[r.legs[k].limb.lower].translation.y);
                    }
                }
                println!("{} {name:22} dragged left {:.2} m, right {:.2} m, lowest knee {knee:.2} m", if unarmed { "no gun" } else { "gun   " }, slid[0], slid[1]);
                if slid[0].max(slid[1]) > 0.1 || knee < 0.05 { wrong.push(format!("{name} {slid:.2?} {knee:.2}")) }
            };
            run("settle", 60, false, None, 0.);
            run("turn left", 240, false, None, 1.2);
            run("turn right, aiming", 240, false, aim, -2.);
            run("kneel", 90, true, aim, 0.);
            run("turn left, kneeling", 240, true, aim, 1.2);
            run("turn right, kneeling", 240, true, None, -2.);
            run("get up", 90, false, aim, 0.);
            assert!(wrong.is_empty(), "{wrong:#?}");
        }
    }
    #[test]
    fn nothing_snaps() {
        let aim = Some(0.);
        let mut wrong = vec![];
        for gun in GUNS {
            let mut r = rig(gun);
            println!("{gun}");
            let mut all = vec![];
            let mut run = |name: &str, frames: usize, next: &mut dyn FnMut(usize) -> Motion| all.push((name.to_string(), jumps(&mut r, name, frames, next)));
            run("idle", 700, &mut |_| STILL);
            run("raise", 60, &mut |_| Motion { aim, ..STILL });
            run("reload", 150, &mut |i| Motion { aim, loading: (2.1 - i as f32 * DT).max(0.), ..STILL });
            run("reload cut short", 80, &mut |i| Motion { aim, loading: if i < 50 { 2.1 - i as f32 * DT } else { 0. }, ..STILL });
            run("crouch", 60, &mut |_| Motion { aim, crouch: true, ..STILL });
            run("up", 60, &mut |_| Motion { aim, ..STILL });
            run("look up", 60, &mut |_| Motion { aim: Some(-0.6), ..STILL });
            run("look down", 60, &mut |_| Motion { aim: Some(0.6), ..STILL });
            run("lower", 60, &mut |_| STILL);
            run("flinch", 60, &mut |i| Motion { flinch: (1. - i as f32 * DT * 4.).max(0.), ..STILL });
            let mut yaw = 0f32;
            run("turn", 240, &mut |i| { yaw += if i < 200 { 2.2 * DT } else { 0. }; Motion { yaw, ..STILL } });
            run("turn back", 150, &mut |i| { yaw -= if i < 45 { 3. * DT } else { 0. }; Motion { yaw, ..STILL } });
            let (mut at, mut v) = (Vec3::ZERO, Vec3::ZERO);
            // Speeds build up as those of the soldiers do.
            let mut go = |goal: Vec3| { v += (goal - v).clamp_length_max(9. * DT); at += v * DT; at };
            run("walk off", 90, &mut |_| Motion { at: go(Vec3::Z * 1.2), yaw, ..STILL });
            run("run off", 90, &mut |_| Motion { at: go(Vec3::Z * 4.), yaw, ..STILL });
            run("stop", 90, &mut |_| Motion { at: go(Vec3::ZERO), yaw, aim, ..STILL });
            run("to the left", 90, &mut |_| Motion { at: go(Vec3::X * 1.8), yaw, aim, ..STILL });
            run("to the right", 90, &mut |_| Motion { at: go(Vec3::NEG_X * 1.8), yaw, aim, ..STILL });
            run("back and down", 90, &mut |_| Motion { at: go(Vec3::NEG_Z * 1.8), yaw, crouch: true, ..STILL });
            run("stand", 90, &mut |_| Motion { at: go(Vec3::ZERO), yaw, aim, ..STILL });
            run("die reloading", 150, &mut |i| Motion { at, yaw, loading: 1.2, aim, fall: (i > 30).then_some((0, (i as f32 - 30.) * DT, 1.)), ..STILL });
            wrong.extend(all.into_iter().filter(|(_, (far, turned))| *far > 0.12 || *turned > 20.).map(|j| format!("{gun} {j:.2?}")));
        }
        assert!(wrong.is_empty(), "{wrong:#?}");
    }
    #[test]
    fn time_can_stand_still() {
        let mut r = rig("ak");
        for _ in 0..20 {
            r.pose(Motion { aim: Some(0.), loading: 1.4, ..STILL }, DT);
        }
        let was = r.view().arms;
        for _ in 0..5 {
            r.pose(Motion { aim: Some(0.), loading: 0., ..STILL }, 0.);
        }
        assert!(r.view().arms.iter().flatten().zip(was.iter().flatten()).all(|(a, b)| a.distance(*b) < 1e-4));
    }
}
