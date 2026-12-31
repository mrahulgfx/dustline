//! The cemetery at the end of the game: Tanya comes with the envelope, Adrian leaves the falcon beside David's photograph, and they go.
use super::*;
use crate::{places::GRAVES, rig::Rig};
use bevy::render::view::ColorGrading;
use std::f32::consts::TAU;

const FALCON_AT: Vec3 = Vec3::new(0.17, 0.165, -2.93);
/// Seconds after the kneeling begins: the hand is at the stone, and it lets go.
const LAID: f32 = 3.3;
const FREE: f32 = 3.9;
/// The camera goes to the photograph.
const CLOSE: f32 = 2.1;

pub(super) fn here(stage: Res<Stage>, scene: Option<Res<Scene>>) -> bool {
    stage.0 == Some(COUNT - 1) && scene.is_some_and(|s| s.0 > CLOSING[0] + 1.)
}
pub(super) fn last(stage: Res<Stage>) -> bool {
    stage.0 == Some(COUNT - 1)
}
fn spot(x: f32, y: f32, z: f32) -> Vec3 {
    Vec3::new(GRAVES.x + x, elevation(GRAVES.x, GRAVES.y) + y, GRAVES.y + z)
}

pub(super) fn cast(mut commands: Commands, assets: Res<AssetServer>) {
    let mut put = |name: &str, at: Transform, thing: Option<Thing>| {
        let mut e = commands.spawn((Stagecraft, at, WorldAssetRoot(assets.load(GltfAssetLabel::Scene(0).from_asset(format!("models/{name}.glb"))))));
        if let Some(t) = thing {
            e.insert(t);
        }
    };
    put("grave", Transform::from_translation(spot(0., 0., -3.6)), None);
    put("photo", Transform::from_translation(spot(-0.13, 0.13, -3.12)).with_rotation(Quat::from_rotation_y(0.14)), None);
    put("falcon_pin", Transform::from_scale(Vec3::ZERO), Some(Thing::Falcon));
    put("envelope", Transform::from_scale(Vec3::ZERO), Some(Thing::Letter));
}

pub(super) fn play(
    time: Res<Time>,
    calm: Res<Calm>,
    scene: Res<Scene>,
    radio: Res<Radio>,
    view: Single<(&mut Transform, &mut Projection), With<View>>,
    grade: Single<(&mut ColorGrading, &mut DistanceFog)>,
    sun: Single<(&mut DirectionalLight, &mut Transform), Without<View>>,
    mut people: Query<(&mut Soldier, &mut Rig)>,
    mut things: Query<(&Thing, &mut Transform), (Without<View>, Without<DirectionalLight>)>,
) {
    let dt = time.delta_secs().min(0.05);
    let since = |i: usize| scene.0 - CLOSING[i];
    let (come, kneel, leave) = (since(1), since(2), since(3));

    // Three months later the sky is clear and the morning sun is on the stones.
    let (mut light, mut from) = sun.into_inner();
    (light.color, light.illuminance) = (Color::srgb_u8(0xff, 0xc9, 0x92), 4_300.);
    *from = Transform::from_xyz(-17., 44., 19.).looking_at(Vec3::ZERO, Vec3::Y);
    let (mut look, mut fog) = grade.into_inner();
    look.global.exposure = 0.62;
    fog.falloff = FogFalloff::Exponential { density: 0.0022 };

    let face = |d: Vec2| d.x.atan2(d.y);
    let mut palms = [None; 2];
    for (mut who, mut rig) in &mut people {
        let Role::Friend(name) = who.role else { continue };
        let (at, yaw, reach, low) = match name {
            Who::Kestrel if leave > 0. => (spot(-1.78, 0., -4.3 - leave), PI, None, false),
            Who::Kestrel => {
                // The knee goes into the snow. In the close picture he is nearer, so that the hand comes all the way down.
                let bent = smoothstep(kneel, 1., 1.6);
                let at = spot(0.02, -0.08 * bent, if kneel > CLOSE { -2.52 } else { -2.2 });
                let local = |q: Vec3| Quat::from_rotation_y(-PI) * (q - at);
                // To the insignia on his chest, down to the stone, and back.
                let down = smoothstep(kneel, 1.4, LAID - 0.2);
                let hand = Vec3::new(-0.02, 1.32 - 0.55 * smoothstep(kneel, 0.75, 1.15), 0.22).lerp(local(spot(FALCON_AT.x, FALCON_AT.y + 0.05, FALCON_AT.z + 0.05)), down);
                let turn = 0.55 * (smoothstep(come, 4.6, 5.8) - smoothstep(kneel, 0., 0.8));
                (at, PI - turn, Some((1, hand, smoothstep(kneel, 0.1, 0.9) - smoothstep(kneel, FREE + 0.2, FREE + 1.2))), kneel > 1.)
            }
            Who::Tanya if leave > 0. => (spot(-0.98, 0., -3.9 - leave), PI, None, false),
            Who::Tanya => {
                let (from, to) = (Vec2::new(4.6, 3.4), Vec2::new(0.98, -1.75));
                let way = to - from;
                let gone = ((come + 0.6) * 1.3).clamp(0., way.length());
                let q = from + way.normalize() * gone;
                let settled = smoothstep(gone, way.length() - 0.5, way.length());
                let turned = face(way).rem_euclid(TAU).lerp(PI + 0.75 - 0.5 * smoothstep(kneel, 0., 1.5), settled);
                // She holds the envelope out while they talk of the medal, and lowers it again.
                let give = smoothstep(come, 4.6, 5.6) - smoothstep(kneel, -0.6, 0.6);
                (spot(q.x, 0., q.y), turned, Some((0, Vec3::new(0.12, 1.12 - 0.1 * (1. - give), 0.24 + 0.14 * give), 0.55 + 0.45 * give)), false)
            }
            _ => continue,
        };
        who.act_low(&mut rig, at, yaw, reach, low, dt);
        palms[(name == Who::Tanya) as usize] = Some(Transform::from_translation(at).with_rotation(Quat::from_rotation_y(yaw)) * rig.view().palms[(name == Who::Kestrel) as usize]);
    }
    for (thing, mut at) in &mut things {
        // A flat thing lies in a palm: its face looks out of it.
        let held = |p: Option<Transform>, out: f32| p.map_or(Transform::from_scale(Vec3::ZERO), |p| Transform::from_translation(p.translation + p.rotation * Vec3::new(0.02, out, 0.)).with_rotation(p.rotation * Quat::from_rotation_x(-PI / 2.)));
        match thing {
            Thing::Letter => *at = if leave > 0. { Transform::from_scale(Vec3::ZERO) } else { held(palms[1], 0.012) },
            Thing::Falcon => {
                let laid = Transform::from_translation(spot(FALCON_AT.x, FALCON_AT.y, FALCON_AT.z)).with_rotation(Quat::from_rotation_y(-0.18) * Quat::from_rotation_x(-0.95));
                let hand = held(palms[0], 0.012);
                let down = smoothstep(kneel, LAID, FREE);
                *at = if kneel < 0.9 { Transform::from_scale(Vec3::ZERO) } else { Transform { translation: hand.translation.lerp(laid.translation, down), rotation: hand.rotation.slerp(laid.rotation, down), scale: Vec3::ONE } };
            }
            _ => {}
        }
    }

    let still = |v: f32| if calm.0 { 0. } else { v };
    let (eye, at, lens) = if leave > CLOSING[4] - CLOSING[3] + 1. {
        // Behind the black, for the results: the words there need the plain stone.
        (spot(-0.78, 0.52, -1.72), spot(-0.47, 0.3, -3.4), 40.)
    } else if leave > 0. {
        // They walk away; the camera stays with the falcon.
        (spot(-0.78 + still(leave) * 0.012, 0.52, -1.72), spot(-0.47, 0.47, -3.4), 40.)
    } else if kneel > CLOSE {
        (spot(0.84 - still(kneel - CLOSE) * 0.015, 0.62, -2.42), spot(0.02, 0.21, -3.), 36.)
    } else if kneel > 0. {
        (spot(2.35, 0.95, -3.35), spot(0.1, 0.78, -2.6), 40.)
    } else {
        match (radio.left(), come) {
            (3, _) => (spot(-1.05, 1.52, -3.5), spot(0.62, 1.4, -1.9), 34.),
            (2, _) => (spot(1.0, 1.55, -3.75), spot(0.1, 1.5, -2.2), 27.),
            (1, _) => (spot(0.3, 1.52, -3.3), spot(0.98, 1.5, -1.75), 25.),
            (_, t) if t > 5. => (spot(1.0, 1.55, -3.75), spot(0.1, 1.5, -2.2), 27.),
            (_, t) => (spot(-3.1 + still(t) * 0.1, 1.35, 1.6 - still(t) * 0.08), spot(0.35, 0.95, -2.7), 40.),
        }
    };
    aim_camera(&mut view.into_inner(), eye, at, lens);
}
