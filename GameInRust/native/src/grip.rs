//! How hands hold the guns: where each palm lies on each gun, how the fingers bend, and what puts both on a skeleton.
//! The places come from nodes in the models (`Grip_R`, `Grip_L`, `ReloadTarget`, `ForegripSocket`); `assets/grips.txt` holds the same as a fallback, the fingers, and what the calibration mode changed.
//! A palm is a place and a turn: x along the fingers, y out of the palm, its middle on the skin. Everything here is in the guns' own space.
use bevy::prelude::*;
use std::{collections::HashMap, sync::{RwLock, atomic::{AtomicBool, AtomicU32, Ordering::Relaxed}}};

/// Spread, three bends and roll in degrees, for the thumb and four fingers.
pub type Fingers = [[f32; 5]; 5];

/// Whose hands: the player's own arms or a soldier's.
#[derive(Clone, Copy, PartialEq, Eq, Hash, Debug)]
pub enum Body {
    First,
    Third,
}
/// Which hold of a gun.
#[derive(Clone, Copy, PartialEq, Eq, Hash, Debug)]
pub enum Place {
    Right,
    Left,
    /// The left hand on the magazine while it is in the gun.
    Magazine,
    /// The left hand on a foregrip.
    Vertical,
    Angled,
}
pub const PLACES: [Place; 5] = [Place::Right, Place::Left, Place::Magazine, Place::Vertical, Place::Angled];
impl Place {
    fn letter(self) -> &'static str {
        ["R", "L", "M", "V", "A"][self as usize]
    }
    /// The node of the models that says where it is.
    pub fn node(self) -> &'static str {
        ["Grip_R", "Grip_L", "ReloadTarget", "ForegripSocket", "ForegripSocket_A"][self as usize]
    }
}
impl Body {
    fn word(self) -> &'static str {
        if self == Self::First { "fp" } else { "tp" }
    }
}

#[derive(Clone, Copy, PartialEq, Debug)]
pub struct Hold {
    pub palm: Transform,
    pub fingers: Fingers,
}
impl Hold {
    pub fn mix(&self, to: &Self, t: f32) -> Self {
        let mut fingers = self.fingers;
        for (a, b) in fingers.iter_mut().flatten().zip(to.fingers.iter().flatten()) {
            *a += (b - *a) * t;
        }
        let palm = Transform { translation: self.palm.translation.lerp(to.palm.translation, t), rotation: self.palm.rotation.slerp(to.palm.rotation, t), scale: Vec3::ONE };
        Self { palm, fingers }
    }
}

type Key = (Body, String, Place);
#[derive(Default, Clone)]
pub struct Grips {
    /// Read from the models.
    nodes: HashMap<Key, Transform>,
    /// From the file, for a model without them.
    sockets: HashMap<Key, Transform>,
    /// Moved by hand in the calibration mode, on top of the socket.
    pub nudges: HashMap<Key, Transform>,
    pub fingers: HashMap<Key, Fingers>,
    /// Named hands: open, relaxed, grenade.
    pub poses: HashMap<String, Fingers>,
}
impl Grips {
    pub fn parse(text: &str) -> Self {
        let mut all = Self::default();
        for line in text.lines().filter(|l| !l.starts_with('#')) {
            let words: Vec<&str> = line.split_whitespace().collect();
            let numbers = |from: usize| words.get(from..).unwrap_or_default().iter().filter_map(|w| w.parse::<f32>().ok()).collect::<Vec<_>>();
            let hand = |n: Vec<f32>| -> Option<Fingers> { (n.len() == 25).then(|| std::array::from_fn(|f| std::array::from_fn(|j| n[f * 5 + j]))) };
            if let ["pose", name, ..] = words[..] {
                if let Some(f) = hand(numbers(2)) {
                    all.poses.insert(name.into(), f);
                }
                continue;
            }
            let [kind, body, gun, place, ..] = words[..] else { continue };
            let Some(place) = PLACES.into_iter().find(|p| p.letter() == place) else { continue };
            let key = (if body == "fp" { Body::First } else { Body::Third }, gun.to_string(), place);
            let n = numbers(4);
            match (kind, &n[..]) {
                ("socket" | "nudge", &[x, y, z, a, b, c, d]) => {
                    let t = Transform::from_xyz(x, y, z).with_rotation(Quat::from_xyzw(a, b, c, d).normalize());
                    if kind == "socket" { all.sockets.insert(key, t) } else { all.nudges.insert(key, t) };
                }
                ("fingers", _) => {
                    if let Some(f) = hand(n) {
                        all.fingers.insert(key, f);
                    }
                }
                _ => {}
            }
        }
        all
    }
    /// The file again, with what the calibration mode changed. Comments and sockets stay as they were in `old`.
    pub fn write(&self, old: &str) -> String {
        let mut lines: Vec<String> = old.lines().filter(|l| l.starts_with('#') || l.starts_with("pose") || l.starts_with("socket")).map(Into::into).collect();
        let name = |(b, g, p): &Key| format!("{} {g} {}", b.word(), p.letter());
        let mut rest: Vec<String> = self.fingers.iter().map(|(k, f)| format!("fingers {} {}", name(k), f.iter().flatten().map(|a| format!("{a:.0}")).collect::<Vec<_>>().join(" "))).collect();
        rest.extend(self.nudges.iter().filter(|(_, t)| **t != Transform::IDENTITY).map(|(k, t)| {
            let (p, q) = (t.translation, t.rotation);
            format!("nudge {} {:.4} {:.4} {:.4} {:.5} {:.5} {:.5} {:.5}", name(k), p.x, p.y, p.z, q.x, q.y, q.z, q.w)
        }));
        rest.sort();
        lines.extend(rest);
        lines.join("\n") + "\n"
    }
    /// The model's own socket, then the file's, then the M4A1's (or the pistol's).
    pub fn socket(&self, body: Body, gun: &str, place: Place) -> Option<Transform> {
        let key = |g: &str| (body, g.to_string(), place);
        let like = if gun == "eagle" { "p226" } else { "m4a1" };
        self.nodes.get(&key(gun)).or_else(|| self.sockets.get(&key(gun))).or_else(|| self.sockets.get(&key(like))).copied()
    }
    pub fn hold(&self, body: Body, gun: &str, place: Place) -> Option<Hold> {
        let key = (body, gun.to_string(), place);
        let socket = self.socket(body, gun, place)?;
        let nudge = self.nudges.get(&key).copied().unwrap_or_default();
        let fingers = self.fingers.get(&key).or_else(|| self.fingers.get(&(body, "m4a1".into(), place))).copied()?;
        Some(Hold { palm: Transform { translation: socket.translation + nudge.translation, rotation: (socket.rotation * nudge.rotation).normalize(), scale: Vec3::ONE }, fingers })
    }
    pub fn pose(&self, name: &str) -> Fingers {
        self.poses.get(name).copied().unwrap_or([[0., 10., 15., 10., 0.]; 5])
    }
}

static GRIPS: RwLock<Option<Grips>> = RwLock::new(None);
/// Goes up with every change, so that whoever keeps a hold knows when to ask again.
static VERSION: AtomicU32 = AtomicU32::new(1);
pub const FILE: &str = include_str!("../assets/grips.txt");

pub fn version() -> u32 {
    VERSION.load(Relaxed)
}
pub fn read<T>(f: impl FnOnce(&Grips) -> T) -> T {
    if let Some(g) = GRIPS.read().unwrap().as_ref() {
        return f(g);
    }
    f(GRIPS.write().unwrap().get_or_insert_with(kept))
}
/// The file beside the program, so that what the editor saved counts without a new build; the program's own copy if it is missing or broken.
fn kept() -> Grips {
    let path = if cfg!(debug_assertions) { concat!(env!("CARGO_MANIFEST_DIR"), "/assets/grips.txt").into() } else { std::env::current_exe().unwrap_or_default().with_file_name("assets").join("grips.txt") };
    let (own, there) = (Grips::parse(FILE), std::fs::read_to_string(path).map(|t| Grips::parse(&t)).unwrap_or_default());
    if own.fingers.keys().all(|k| there.fingers.contains_key(k)) && own.sockets.keys().all(|k| there.sockets.contains_key(k)) { there } else { own }
}
pub fn change<T>(f: impl FnOnce(&mut Grips) -> T) -> T {
    let out = f(GRIPS.write().unwrap().get_or_insert_with(kept));
    VERSION.fetch_add(1, Relaxed);
    out
}
/// For the calibration mode: how much each hand (right, left) obeys the gun, from 0 to 1, and whether the hands are held as they were before there were sockets.
static WEIGHTS: [AtomicU32; 2] = [AtomicU32::new(0x3f80_0000), AtomicU32::new(0x3f80_0000)];
static OLD: AtomicBool = AtomicBool::new(false);
pub fn weight(left: bool) -> f32 {
    f32::from_bits(WEIGHTS[left as usize].load(Relaxed))
}
pub fn set_weight(left: bool, weight: f32) {
    WEIGHTS[left as usize].store(weight.clamp(0., 1.).to_bits(), Relaxed);
}
pub fn old() -> bool {
    OLD.load(Relaxed)
}
pub fn set_old(on: bool) {
    OLD.store(on, Relaxed);
    VERSION.fetch_add(1, Relaxed);
}
/// Takes a socket from a model that has just been loaded; `at` is in the gun's own space.
pub fn learn(body: Body, gun: &str, node: &str, at: Transform) {
    let Some(place) = PLACES.into_iter().find(|p| p.node() == node) else { return };
    let key = (body, gun.to_string(), place);
    if read(|g| g.nodes.get(&key).is_none_or(|t| t.translation.distance(at.translation) > 1e-5)) {
        change(|g| g.nodes.insert(key, Transform { scale: Vec3::ONE, ..at }));
    }
}

/// One finger: its three bones and their end as the model was made, seen from the wrist.
struct Finger {
    /// The turn of what the first bone hangs from.
    base: Quat,
    rests: [Quat; 3],
    steps: [Vec3; 3],
}
/// One hand of a skeleton. The same angles give the same hand on every skeleton.
pub struct Hand {
    /// The palm, seen from the wrist in the skeleton's own measure.
    pub palm: Transform,
    left: bool,
    fingers: [Finger; 5],
}
/// Axes from a forward direction and one roughly across it.
pub fn frame(forward: Vec3, across: Vec3) -> Quat {
    let x = forward.normalize();
    let z = x.cross(across).normalize();
    Quat::from_mat3(&Mat3::from_cols(x, z.cross(x), z))
}
impl Hand {
    /// `chains` holds, for the thumb and four fingers from the index on, three bones and the finger's end, all seen from the wrist, and the turn of what the first hangs from.
    /// `thick` is how far the skin of the palm lies in front of the bones.
    pub fn new(chains: [([Transform; 4], Quat); 5], left: bool, thick: f32) -> Self {
        let at = |f: usize| chains[f].0[0].translation;
        let axes = frame(at(2), at(1) - at(4));
        let along = axes * Vec3::X;
        let mut out = axes * Vec3::Z * if left { 1. } else { -1. };
        // Fingers always curl towards the palm.
        if (1..5).map(|f| chains[f].0[3].translation - at(f)).sum::<Vec3>().dot(out) < 0. {
            out = -out;
        }
        let middle = (at(1) + at(2) + at(3) + at(4)) / 4. * 0.62 + out * thick;
        let palm = Transform::from_translation(middle).with_rotation(Quat::from_mat3(&Mat3::from_cols(along, out, along.cross(out))));
        let fingers = chains.map(|(b, base)| Finger { base, rests: [0, 1, 2].map(|j| b[j].rotation), steps: [0, 1, 2].map(|j| (b[j + 1].translation - b[j].translation).normalize()) });
        Self { palm, left, fingers }
    }
    /// The own turn of every finger bone for these angles.
    pub fn bend(&self, angles: &Fingers) -> [[Quat; 3]; 5] {
        let (along, out) = (self.palm.rotation * Vec3::X, self.palm.rotation * Vec3::Y);
        // Towards the forefinger's side.
        let across = along.cross(out) * if self.left { -1. } else { 1. };
        std::array::from_fn(|f| {
            let [side, b1, b2, b3, roll] = angles[f].map(f32::to_radians);
            let (mut ahead, mut inwards) = (along, out);
            if f == 0 {
                // The thumb starts out beside the hand; its spread brings it round in front of the palm.
                ahead = (along * 0.62 + across * 0.78).normalize();
                inwards = (out * 0.8 - across * 0.6 + along * 0.1).normalize();
                ahead = Quat::from_axis_angle(along, if along.cross(across).dot(out) > 0. { side } else { -side }) * ahead;
                inwards = inwards.reject_from(ahead).normalize();
            }
            let mut axis = ahead.cross(inwards);
            if f > 0 {
                let turn = Quat::from_axis_angle(out, side);
                (ahead, axis) = (turn * ahead, turn * axis);
            }
            axis = Quat::from_axis_angle(ahead, roll) * axis;
            let finger = &self.fingers[f];
            let (mut total, mut above) = (0., finger.base);
            std::array::from_fn(|j| {
                total += [b1, b2, b3][j];
                let now = Quat::from_axis_angle(axis, total) * Quat::from_rotation_arc(finger.steps[j], ahead) * finger.rests[j];
                let own = (above.inverse() * now).normalize();
                above = now;
                own
            })
        })
    }
    /// Where the wrist has to be for the palm to lie at `palm`; both in the same space and measure as the skeleton.
    pub fn wrist(&self, palm: &Transform) -> Transform {
        let rotation = (palm.rotation * self.palm.rotation.inverse()).normalize();
        Transform { translation: palm.translation - rotation * self.palm.translation, rotation, scale: Vec3::ONE }
    }
    /// How far a wrist leaves the palm from where it should lie: metres (or the skeleton's measure) and degrees.
    pub fn miss(&self, wrist: &Transform, palm: &Transform) -> (f32, f32) {
        let has = wrist.translation + wrist.rotation * self.palm.translation;
        (has.distance(palm.translation), (wrist.rotation * self.palm.rotation).angle_between(palm.rotation).to_degrees())
    }
}

/// Splits a turn into the part about `axis` and gives its angle, from -PI to PI.
pub fn twist(turn: Quat, axis: Vec3) -> f32 {
    let along = turn.xyz().dot(axis);
    let a = 2. * along.atan2(turn.w);
    (a + std::f32::consts::PI).rem_euclid(std::f32::consts::TAU) - std::f32::consts::PI
}

/// The middle joint and the end of a two-part limb from `root` towards `goal`: `pole` is the way the joint sticks out. The end falls short of a goal out of reach; nothing stretches.
pub fn two_part(root: Vec3, goal: Vec3, (a, b): (f32, f32), pole: Vec3) -> (Vec3, Vec3) {
    let to = goal - root;
    let d = to.length().clamp((a - b).abs() + 0.001, a + b - 0.001);
    let axis = to.normalize_or(Vec3::NEG_Y);
    let along = (a * a - b * b + d * d) / (2. * d);
    let side = pole.reject_from(axis).try_normalize().unwrap_or_else(|| axis.any_orthonormal_vector());
    (root + axis * along + side * (a * a - along * along).max(0.).sqrt(), root + axis * d)
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn the_file_keeps_what_was_calibrated() {
        let mut g = Grips::parse(FILE);
        let key = (Body::Third, "ak".to_string(), Place::Left);
        g.nudges.insert(key.clone(), Transform::from_xyz(0.01, -0.02, 0.03).with_rotation(Quat::from_rotation_y(0.2)));
        g.fingers.get_mut(&key).unwrap()[2][1] = 33.;
        let back = Grips::parse(&g.write(FILE));
        assert!(back.nudges[&key].translation.distance(Vec3::new(0.01, -0.02, 0.03)) < 1e-4);
        assert_eq!((back.fingers, back.poses.len(), back.sockets.len()), (g.fingers, g.poses.len(), g.sockets.len()));
    }
    #[test]
    fn every_gun_can_be_held() {
        let g = Grips::parse(FILE);
        for (body, guns) in [(Body::First, &["m4a1", "p226", "ak", "mp5", "m110", "eagle", "m1014", "m249"][..]), (Body::Third, &["m4a1", "ak", "mp5", "m110"])] {
            for gun in guns {
                for place in [Place::Right, Place::Left, Place::Magazine] {
                    assert!(g.sockets.contains_key(&(body, gun.to_string(), place)) && g.fingers.contains_key(&(body, gun.to_string(), place)), "{body:?} {gun} {place:?}");
                }
            }
        }
        // A gun nobody has set up is held like the M4A1.
        assert!(g.hold(Body::Third, "unknown", Place::Left) == g.hold(Body::Third, "m4a1", Place::Left));
    }
    #[test]
    fn a_limb_reaches_and_never_stretches() {
        let (joint, end) = two_part(Vec3::ZERO, Vec3::new(0.3, -0.2, 0.1), (0.28, 0.25), Vec3::NEG_Y);
        assert!(end.distance(Vec3::new(0.3, -0.2, 0.1)) < 1e-5 && (joint.length() - 0.28).abs() < 1e-5 && (joint.distance(end) - 0.25).abs() < 1e-5);
        let (joint, end) = two_part(Vec3::ZERO, Vec3::X * 3., (0.28, 0.25), Vec3::X);
        assert!(end.length() < 0.53 && joint.is_finite());
    }
}

/// The sockets in the gun models, written by `art/sockets.py`, against `grips.txt` and the guns themselves.
#[cfg(test)]
mod sockets_tests {
    use super::*;
    use bevy::gltf::gltf;

    /// Every named node of a model where it stands, and how far forward and back its meshes go; the arms do not count.
    fn nodes(model: &str) -> (HashMap<String, Transform>, f32, f32) {
        let raw = std::fs::read(format!("{}/assets/models/{model}.glb", env!("CARGO_MANIFEST_DIR"))).unwrap();
        let file = gltf::Gltf::from_slice_without_validation(&raw).unwrap();
        let (mut out, mut front, mut end) = (HashMap::new(), f32::MAX, f32::MIN);
        let mut triangles = 0;
        let mut stack: Vec<_> = file.scenes().next().unwrap().nodes().map(|n| (n, Mat4::IDENTITY)).collect();
        while let Some((node, above)) = stack.pop() {
            let at = above * Mat4::from_cols_array_2d(&node.transform().matrix());
            for p in node.mesh().filter(|_| node.skin().is_none()).iter().flat_map(|m| m.primitives()) {
                triangles += p.indices().map_or_else(|| p.get(&gltf::Semantic::Positions).unwrap().count(), |i| i.count()) / 3;
                for v in p.reader(|_| file.blob.as_deref()).read_positions().unwrap() {
                    let z = at.transform_point3(Vec3::from_array(v)).z;
                    (front, end) = (front.min(z), end.max(z));
                }
            }
            if let Some(name) = node.name() {
                assert!(out.insert(name.to_string(), Transform::from_matrix(at)).is_none() || !NAMES.contains(&name), "{model}: two nodes called {name}");
            }
            stack.extend(node.children().map(|c| (c, at)));
        }
        assert!(triangles <= 45_000, "{model}: {triangles} triangles without arms");
        (out, front, end)
    }
    const NAMES: [&str; 12] = ["WeaponRoot", "Grip_R", "Grip_L", "AimPoint", "Muzzle", "MagazineSocket", "ReloadTarget", "BoltSocket", "ShoulderAnchor", "ShellEject", "OpticSocket", "ForegripSocket"];

    #[test]
    fn every_gun_model_has_its_sockets() {
        let g = Grips::parse(FILE);
        for gun in ["m4a1", "p226", "ak", "mp5", "m110", "eagle", "m1014", "m249"] {
            for body in [Body::First, Body::Third] {
                let model = match (body, gun) {
                    (Body::First, _) => format!("fp_{gun}"),
                    (_, "m4a1") => "rifle".into(),
                    // Nobody but the player has one.
                    (_, "p226") => continue,
                    _ => format!("gun_{gun}"),
                };
                let (all, front, end) = nodes(&model);
                for name in NAMES {
                    let t = all.get(name).unwrap_or_else(|| panic!("{model} has no {name}; run art/sockets.py"));
                    assert!(t.is_finite() && t.rotation.is_normalized() && t.scale.distance(Vec3::ONE) < 1e-4, "{model} {name}: {t:?}");
                }
                assert!(all["WeaponRoot"].translation.length() < 1e-5 && all["WeaponRoot"].rotation.angle_between(Quat::IDENTITY) < 1e-3, "{model}: not in the gun's space");
                for place in PLACES {
                    // Guns that only lie about in the world have the player's holds.
                    let Some(want) = [body, Body::First].iter().find_map(|b| g.sockets.get(&(*b, gun.to_string(), place))) else { continue };
                    let has = all.get(place.node()).unwrap_or_else(|| panic!("{model} has no {}", place.node()));
                    let turn = 2. * (has.rotation.inverse() * want.rotation).xyz().length().min(1.).asin().to_degrees();
                    assert!(has.translation.distance(want.translation) * 480. < 1. && turn < 0.1, "{model} {}: {has:?} but grips.txt has {want:?}; run art/sockets.py", place.node());
                }
                let at = |name: &str| all[name].translation;
                assert!((at("Muzzle").z - front).abs() < 0.01, "{model}: the muzzle is at {} and the gun ends at {front}", at("Muzzle"));
                // A pistol has no stock: the palm lies round the back of it.
                assert!((at("ShoulderAnchor").z - end).abs() < 0.01 && (matches!(gun, "p226" | "eagle") || at("ShoulderAnchor").z > at("Grip_R").z), "{model}: the shoulder is at {}", at("ShoulderAnchor"));
                assert!(at("Grip_L").z < at("Grip_R").z && at("Grip_L").z > at("Muzzle").z, "{model}: the left hand is not in front of the right one");
                assert!(at("AimPoint").x == 0. && at("AimPoint").y > at("Muzzle").y, "{model}: the sights are not above the barrel");
                if matches!(gun, "m4a1" | "ak" | "mp5" | "m249") {
                    let slot = crate::game::GUNS.iter().position(|g| g.model == format!("fp_{gun}")).unwrap();
                    let line = crate::attach::sight_line(slot);
                    assert!((at("AimPoint").y - line).abs() < 1e-4
                        && (at("OpticSocket").y + 0.262 - line).abs() < 1e-4,
                        "{model}: iron sights and optics must share the same aim height");
                }
                assert!(at("ShellEject").x > 0. && (all["ShellEject"].rotation * Vec3::NEG_Z).x > 0.5, "{model}: cases do not fly to the right");
                assert!(at("BoltSocket").z > at("Muzzle").z && at("BoltSocket").y > at("Grip_R").y && at("MagazineSocket").z < at("Grip_R").z, "{model}: the action or the magazine is out of place");
            }
        }
    }
}
