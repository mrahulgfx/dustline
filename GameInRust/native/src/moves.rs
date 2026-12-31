//! The soldiers' recorded movement: Mixamo clips fitted to our soldier by `art/moves.py`.
use bevy::prelude::*;
use std::sync::OnceLock;

/// The bones of a pose, every one after its parent.
pub const BONES: [&str; 22] = [
    "Hips", "Spine", "Spine1", "Spine2", "Neck", "Head", "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand", "RightShoulder", "RightArm", "RightForeArm", "RightHand",
    "LeftUpLeg", "LeftLeg", "LeftFoot", "LeftToeBase", "RightUpLeg", "RightLeg", "RightFoot", "RightToeBase",
];
/// Places of the clips in the file. The walks start with one of eight: forwards, then round by the left.
pub const EASY: usize = 0;
pub const AIM: usize = 2;
pub const LOW: usize = 3;
pub const LOW_AIM: usize = 4;
// 5 and 6 are turns on the spot, no longer used: `Rig::step` sets the feet instead.
pub const STROLL: usize = 7;
pub const WALK: usize = 8;
pub const RUN: usize = 16;
pub const CREEP: usize = 24;
/// From the front, front (head), back, back (head), right, and crouching.
pub const DEATH: usize = 32;

#[derive(Clone, Copy)]
pub struct Pose {
    pub hips: Vec3,
    /// Which way each bone points, in the soldier's own space.
    pub turns: [Quat; BONES.len()],
}
pub struct Clip {
    poses: Vec<Pose>,
    /// How far one round of it goes: to the left and forwards.
    pub travel: Vec2,
}
impl Clip {
    pub fn seconds(&self) -> f32 {
        (self.poses.len() - 1) as f32 / 30.
    }
    /// The pose at `t`, from 0 to 1.
    pub fn at(&self, t: f32) -> Pose {
        let f = t.clamp(0., 1.) * (self.poses.len() - 1) as f32;
        let i = (f as usize).min(self.poses.len() - 2);
        let mut mix = Mix::default();
        mix.add(&self.poses[i], 1. - (f - i as f32));
        mix.add(&self.poses[i + 1], f - i as f32);
        mix.done()
    }
}

/// A weighted blend of poses.
#[derive(Default)]
pub struct Mix {
    hips: Vec3,
    turns: [Vec4; BONES.len()],
    weight: f32,
}
impl Mix {
    pub fn add(&mut self, pose: &Pose, weight: f32) {
        if weight < 0.001 {
            return;
        }
        self.weight += weight;
        self.hips += pose.hips * weight;
        for (sum, q) in self.turns.iter_mut().zip(&pose.turns) {
            let q = Vec4::from(*q);
            *sum += q * if sum.dot(q) < 0. { -weight } else { weight };
        }
    }
    pub fn done(&self) -> Pose {
        Pose { hips: self.hips / self.weight, turns: self.turns.map(|q| Quat::from_vec4(q.normalize())) }
    }
}

pub fn clips() -> &'static [Clip] {
    static CLIPS: OnceLock<Vec<Clip>> = OnceLock::new();
    CLIPS.get_or_init(|| {
        let mut rest: &[u8] = include_bytes!("moves.bin");
        let mut take = |n: usize| {
            let (a, b) = rest.split_at(n);
            rest = b;
            a
        };
        let short = |b: &[u8]| i16::from_le_bytes([b[0], b[1]]);
        let float = |b: &[u8]| f32::from_le_bytes([b[0], b[1], b[2], b[3]]);
        assert_eq!(take(4), b"MOVE");
        let count = short(take(2)) as usize;
        assert_eq!(short(take(2)) as usize, BONES.len());
        (0..count)
            .map(|_| {
                let frames = short(take(2)) as usize;
                let travel = Vec2::new(float(take(4)), float(take(4)));
                let poses = (0..frames)
                    .map(|_| Pose {
                        hips: Vec3::new(float(take(4)), float(take(4)), float(take(4))),
                        turns: std::array::from_fn(|_| {
                            let q = take(8);
                            Quat::from_xyzw(short(q) as f32, short(&q[2..]) as f32, short(&q[4..]) as f32, short(&q[6..]) as f32).normalize()
                        }),
                    })
                    .collect();
                Clip { poses, travel }
            })
            .collect()
    })
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn clips_are_where_the_names_say() {
        let clips = clips();
        assert_eq!(clips.len(), DEATH + 6);
        for set in [WALK, RUN, CREEP] {
            for i in 0..8 {
                let way = Vec2::from_angle(std::f32::consts::FRAC_PI_4 * i as f32);
                let travel = clips[set + i].travel.normalize();
                assert!(travel.dot(Vec2::new(way.y, way.x)) > 0.99, "clip {} goes {travel}", set + i);
            }
        }
        assert!((0.3..0.7).contains(&clips[LOW_AIM].at(0.5).hips.y) && clips[AIM].at(0.5).hips.y > 0.9);
        assert!(clips[DEATH..].iter().all(|c| c.at(1.).hips.y < 0.35));
    }
}
