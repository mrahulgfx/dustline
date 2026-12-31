//! The end of "No Man Left Behind": David holds the door for the others, it falls, and they go on without him.
use super::*;
use crate::rig::Rig;

/// Until everything is said the scene waits here.
const SAID: f32 = 1.2;
/// Seconds after the last word: the door has fallen, the walk begins, the vehicle, driving off, the end.
const FELL: f32 = 1.5;
const WALK: f32 = 7.8;
const YARD: f32 = 15.6;
const LEAVE: f32 = 20.4;
const END: f32 = 27.;

pub(super) fn here(stage: Res<Stage>) -> bool {
    stage.0 == Some(HELD)
}
/// How black the picture is.
pub fn dark(t: f32) -> f32 {
    let t = t - SAID;
    let cut = |at: f32| 1. - smoothstep((t - at).abs(), 0.05, 0.4);
    cut(WALK).max(cut(YARD)).max(cut(LEAVE)).max(smoothstep(t, END - 2.4, END - 0.8)).max(1. - smoothstep(t + SAID, 0., 0.7))
}

/// Brings Kestrel into the picture, who is behind the camera for the rest of the mission.
pub(super) fn cast(mut commands: Commands, assets: Res<AssetServer>, props: Res<Props>) {
    let at = Vec3::new(-64.7, elevation(-64.7, -95.4), -95.4);
    spawn_soldier(&mut commands, &assets, at, PI / 2., 1, Side::Meridian, Role::Friend(Who::Kestrel));
    commands.spawn((Stagecraft, PointLight { color: Color::srgb_u8(0xff, 0xc9, 0x90), intensity: 60_000., range: 9., shadow_maps_enabled: false, ..default() }, Transform::from_xyz(-64.2, at.y + 2.9, -96.6)));
    commands.spawn((Stagecraft, Mesh3d(props.ball.clone()), MeshMaterial3d(props.beacon.clone()), Transform::from_xyz(-61.62, at.y + 1.86, -92.82).with_scale(Vec3::splat(0.022))));
}

pub(super) fn play(
    mut fx: Fx,
    time: Res<Time>,
    (calm, keys): (Res<Calm>, Res<ButtonInput<KeyCode>>),
    mut scene: ResMut<Scene>,
    mut radio: ResMut<Radio>,
    mut game: ResMut<Game>,
    mut p: ResMut<Player>,
    mut next: ResMut<NextState<Phase>>,
    view: Single<(&mut Transform, &mut Projection), With<View>>,
    mut people: Query<(&mut Soldier, &mut Rig, &mut Visibility)>,
    mut doors: Query<(&Thing, &mut Transform), Without<View>>,
    machines: Query<(Entity, &Machine)>,
) {
    let dt = time.delta_secs().min(0.05);
    let before = scene.0 - SAID;
    scene.0 += dt;
    if !radio.quiet() {
        scene.0 = scene.0.min(SAID);
    }
    let t = scene.0 - SAID;
    let now = |at: f32| before < at && t >= at;
    if t > END || (scene.0 > 0.7 && keys.any_just_pressed([KeyCode::Escape, KeyCode::Enter, KeyCode::Space])) {
        fx.commands.remove_resource::<Scene>();
        game.over = Some(true);
        next.set(Phase::Over);
        return;
    }
    let ground = |x: f32, z: f32| Vec3::new(x, elevation(x, z), z);
    let floor = elevation(-64.7, -95.4);
    let gate = &GATES[2];

    // David lets go, and the door comes down by its own weight.
    let shut = ((t - 0.95) / (FELL - 0.95)).clamp(0., 1.);
    for (thing, mut at) in &mut doors {
        if *thing == Thing::Door(2) {
            at.translation.y = gate.1.y + gate.2.y * (1. - shut * shut);
        }
    }
    if now(FELL) {
        fx.play_at("crash", gate.1, 1.2, 16.);
        for i in 0..7 {
            fx.gust(Vec3::new(-62.4, floor + 0.2, -97. + i as f32 * 0.65), Vec3::new(-1.6, 0.25, 0.), LinearRgba::new(0.3, 0.27, 0.23, 0.45));
        }
    }
    if now(3.4) {
        // His radio, for the last time.
        fx.play("radio", 0.45, 0.8);
        radio.silence(3.);
    }
    if now(6.2) {
        fx.play_at("boom0", Vec3::new(-20., floor, -95.), 0.9, 30.);
        for i in 0..6 {
            fx.gust(Vec3::new(-68. + i as f32 * 1.1, floor + 3.3, -96.6 + (i % 3) as f32), Vec3::new(0., -1.3, 0.), LinearRgba::new(0.3, 0.27, 0.23, 0.3));
        }
    }
    // The mountain breathes out through the tunnel.
    let tower = Vec3::new(-83., floor + 0.6, -95.);
    for (at, off) in [(YARD + 1.6, Vec3::ZERO), (LEAVE + 1.3, Vec3::new(3., 1., 0.))] {
        if now(at) {
            fx.blast(tower + off);
        }
    }
    if t > YARD + 1.6 && (t * 9.) as i32 != (before * 9.) as i32 {
        fx.plume(tower + Vec3::Y * 2., LinearRgba::new(0.16, 0.13, 0.11, 0.8), 2.4, 3.);
        fx.flame(tower + Vec3::new((t * 5.).sin(), 0., (t * 7.).cos() * 2.));
    }
    let jeep = machines.iter().find(|(_, x)| x.kind == Kind::Jeep && x.tag == 2).map(|(e, x)| (e, x.at));
    let (car, car_at) = jeep.map_or((None, ground(-108., -88.)), |j| (Some(j.0), j.1));
    if t > LEAVE && p.driving.is_none() {
        fx.play("door", 0.6, 1.);
        p.driving = car;
    }

    // Where everyone is, and what their hands do.
    let from = Vec2::new(-88., -94.4);
    let to = car_at.xz() - from;
    let way = to.normalize();
    let along = (from + way * ((t - WALK).max(0.) * 1.9).min(to.length() - 3.4)).to_array();
    let face = |d: Vec2| d.x.atan2(d.y);
    for (mut who, mut rig, mut shown) in &mut people {
        let Role::Friend(name) = who.role else {
            // Whoever was still after them is left on the far side of the door.
            shown.set_if_neq(Visibility::Hidden);
            continue;
        };
        if t > LEAVE {
            shown.set_if_neq(Visibility::Hidden);
        }
        let (at, yaw, reach) = match name {
            Who::David => {
                let (at, yaw) = (Vec3::new(-61.3, floor, -93.42), -PI / 2. - 0.12);
                let handle = Vec3::new(-61.62, elevation(-61.62, -92.82) + 1.4, -93.03) - at;
                (at, yaw, Some((0, Quat::from_rotation_y(-yaw) * handle - Vec3::X * 0.045, 1. - smoothstep(t, 0.5, 0.95))))
            }
            Who::Kestrel if t < WALK => {
                // Up to the door, a hand on it, and at last away from it.
                let step = smoothstep(t, 1.9, 3.1);
                let turn = smoothstep(t, 6.3, 7.4);
                (Vec3::new(-64.7 + 1.98 * step, floor, -95.4), PI / 2. + 2.4 * turn, Some((1, Vec3::new(-0.16, 1.42, 0.5), smoothstep(t, 2.9, 3.7) - smoothstep(t, 5.6, 6.3))))
            }
            Who::Tanya if t < WALK => (Vec3::new(-66.2, floor, -93.7), PI / 2. + 0.25, None),
            Who::Kestrel if t < YARD => (ground(along[0], along[1]), face(way), None),
            // She walks beside him with a hand at her ear and calls David again and again.
            Who::Tanya if t < YARD => {
                let q = Vec2::from(along) - way * 1.5 + way.perp() * 1.15;
                (ground(q.x, q.y), face(way), Some((1, Vec3::new(-0.12, 1.55, 0.09), 1.)))
            }
            Who::Kestrel => (ground(-104.9, -91.7), face(tower.xz() - Vec2::new(-104.9, -91.7)), None),
            _ => {
                let at = ground(-104.5, -90.2);
                let back = tower.xz() - at.xz();
                (at, face(back), Some((1, Vec3::new(-0.12, 1.55, 0.09), 1. - smoothstep(t, YARD + 1., YARD + 1.9))))
            }
        };
        who.act(&mut rig, at, yaw, reach, dt);
    }

    // The pictures: whoever speaks is in them.
    let still = |v: f32| if calm.0 { 0. } else { v };
    let spot = |x: f32, y: f32, z: f32| Vec3::new(x, floor + y, z);
    let mut view = view.into_inner();
    let drift = still((time.elapsed_secs() * 0.5).sin() * 0.02);
    let (mut eye, look, lens) = match (radio.left(), t) {
        (6.., _) => (spot(-58.5, 1.75, -95.8), spot(-64.6, 1.3, -93.85), 42.),
        (5, _) => (spot(-65.5, 1.72, -96.2), spot(-61.2, 1.4, -93.7), 34.),
        (4, _) => (spot(-62.7, 1.6, -94.3), spot(-64.7, 1.58, -95.4), 30.),
        (3, _) | (1, _) => (spot(-63.2, 1.58, -94.6), spot(-61.3, 1.55, -93.45), if radio.left() == 1 { 25. } else { 31. }),
        (2, _) => (spot(-63.2, 1.56, -94.6), spot(-64.7, 1.6, -95.4), 25.),
        (_, t) if t < 0.95 => (spot(-63.2, 1.58, -94.6), spot(-61.3, 1.5, -93.45), 25.),
        (_, t) if t < 5.2 => (spot(-68.4 + still(t) * 0.1, 1.65, -96.9), spot(-62., 1.45, -95.2), 38.),
        (_, t) if t < WALK => (spot(-63.6, 1.58, -97.), spot(-62.75, 1.6, -95.4), 30.),
        (_, t) if t < YARD => {
            let q = Vec2::from(along) + way * 5.2 - way.perp() * 1.7;
            (ground(q.x, q.y) + Vec3::Y * 1.25, ground(along[0], along[1]) + Vec3::Y * 1.3, 42.)
        }
        (_, t) if t < LEAVE => (ground(-108.6, -92.1) + Vec3::Y * 1.65, ground(-104.7, -90.95) + Vec3::Y * 2.1, 46.),
        (_, t) => {
            let rise = still(smoothstep(t, LEAVE, END));
            (ground(-103., -80.) + Vec3::Y * (3.2 + 4. * rise), car_at + Vec3::Y * 1.2, 46.)
        }
    };
    eye.y += drift;
    let shake = still([FELL, 6.2, YARD + 1.6].iter().map(|at| if t > *at { (-(t - at) * 4.).exp() } else { 0. }).sum::<f32>()) * 0.05;
    eye += Vec3::new((t * 61.).sin(), (t * 47.).sin(), 0.) * shake;
    aim_camera(&mut view, eye, look, lens);
}
