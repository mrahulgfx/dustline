//! Developer checks, off unless asked for. `--shots dir x,y,z,yaw,pitch ...` saves pictures from fixed spots.
//! `--play dir step ...` plays by itself; each step is `seconds:command`, done that long after the one before:
//! `shot`, `bench` (start) then `report`, `+KeyW`, `-KeyW`, `+Left`, `-Left`, `at=x,z,yaw,pitch`, `face`, `noface`, `die`,
//! `arms` hands out every gun, `hands` prints how far each palm is from its place on the gun in hand, `who` prints what each soldier is doing, `wreck` destroys the objective's machine, `hold=30` sets the seconds held, `see=heli,20,6` watches a machine,
//! `menus` first of all stays on the title screen so that keys can work the menus,
//! `pad=South` presses a button of a controller and `nopad=South` lets it go,
//! `mission=1` to `mission=5` first of all plays (or pictures) that mission, `task` walks up to its current objective,
//! and `orbit=angle,distance,height`, which watches the nearest soldier from that many degrees off their front (`orbit=0,0,0` ends it); `only=running` before it picks one doing that (see `Soldier::status`).
//! `drill=4.5` makes one soldier run a wide circle at that speed beside the player, to look at how they move; -1 stands, -2 aims, -3 aims from a crouch, -4 aims and reloads in a loop, -5 turns on the spot, 11.8 walks at 1.8 with the rifle up;
//! `without=pine.glb#Mesh0` hides every part whose file has this in its name, to measure what it costs.
//! `outro` goes straight to the end of a mission, and `scene=26` to that second of it.
//! `point=120,40` puts a pretend pointer there, `press` and `unpress` its left button.
//! With `--editor --live` the window stays open and takes further steps from `more.txt` in that folder.
//! `edit=1,0,3,5,0,40,2` with `--editor` first shows something in the editor (see `ask` in `calibrate.rs`).
//! `lose` takes the graphics card away, which has to end in a note in `failures.txt`.
//! `graphics=2` changes the graphics setting, 0 to 2, while the game runs.
//! `fell=180` then shoots them dead with the player that many degrees off their front.
use crate::{game::{Damage, Phase, Player, View}, machines::{Kind, Machine}, nav::Nav, soldier::{Role, Soldier}, story::{Goal, Run, Stage}, places::elevation, world::{Loading, ShadersReady}};
use bevy::{
    input::{InputSystems, gamepad::{GamepadConnection, GamepadConnectionEvent, RawGamepadButtonChangedEvent, RawGamepadEvent}},
    prelude::*,
    render::view::screenshot::{Screenshot, save_to_disk},
};

enum Step {
    Look([f32; 5]),
    Play(String),
}
#[derive(Resource)]
pub struct Probe {
    dir: String,
    steps: Vec<(f32, Step)>,
    next: usize,
    since: f32,
    shots: u32,
    times: Option<Vec<f32>>,
    face: bool,
    playing: bool,
    /// `--live`: more steps are read from `more.txt` in the folder of the pictures.
    live: bool,
    dying: bool,
    orbit: Option<[f32; 3]>,
    /// The orbit watches only soldiers whose status starts with this.
    only: String,
    see: Option<(Kind, f32, f32)>,
    mission: Option<usize>,
    /// Stays on the title screen and works the menus.
    pub menus: bool,
    /// A controller that is not there.
    pad: Entity,
}
impl Probe {
    pub fn holds_camera(&self) -> bool {
        !self.playing || self.orbit.is_some() || self.see.is_some()
    }
}

pub struct ProbePlugin;
impl Plugin for ProbePlugin {
    fn build(&self, app: &mut App) {
        let args: Vec<String> = std::env::args().collect();
        let Some(at) = args.iter().position(|a| a == "--shots" || a == "--play") else { return };
        let playing = args[at] == "--play";
        let mission = args.get(at + 2).and_then(|a| a.strip_prefix("mission=")).map(|n| n.parse::<usize>().unwrap() - 1);
        let menus = args.get(at + 2).is_some_and(|a| a == "menus");
        let steps = args[at + 2 + (mission.is_some() || menus) as usize..]
            .iter()
            .map(|a| if playing { step(a) } else { (1.2, Step::Look(numbers(a).try_into().expect("x,y,z,yaw,pitch"))) })
            .collect();
        // The engine slows windows that are not in front; the checks run behind other windows.
        // The open editor leaves the graphics card to the game beside it.
        let calm = |ms| bevy::winit::UpdateMode::reactive(std::time::Duration::from_millis(ms));
        app.insert_resource(if crate::calibrate::wanted() { bevy::winit::WinitSettings { focused_mode: calm(16), unfocused_mode: calm(33) } } else { bevy::winit::WinitSettings::continuous() }).add_plugins(bevy::render::diagnostic::RenderDiagnosticsPlugin);
        let pad = app.world_mut().spawn_empty().id();
        app.insert_resource(Probe { pad, dir: args[at + 1].clone(), steps, next: 0, since: -5., shots: 0, times: None, face: false, playing, live: args.iter().any(|a| a == "--live"), dying: false, orbit: None, only: String::new(), see: None, mission, menus })
            .add_systems(PreUpdate, run.after(InputSystems));
    }
}
fn step(a: &str) -> (f32, Step) {
    let (wait, what) = a.split_once(':').expect("seconds:command");
    (wait.parse().unwrap(), Step::Play(what.into()))
}
fn numbers(list: &str) -> Vec<f32> {
    list.split(',').map(|v| v.parse().unwrap()).collect()
}

fn run(
    mut settings: ResMut<crate::settings::Settings>,
    mut commands: Commands,
    mut probe: ResMut<Probe>,
    time: Res<Time<Real>>,
    loading: Res<Loading>,
    phase: Res<State<Phase>>,
    mut next: ResMut<NextState<Phase>>,
    mut player: ResMut<Player>,
    mut keys: ResMut<ButtonInput<KeyCode>>,
    mut buttons: ResMut<ButtonInput<MouseButton>>,
    mut view: Single<&mut Transform, With<View>>,
    mut soldiers: Query<(&mut Soldier, &GlobalTransform)>,
    shaders: Res<ShadersReady>,
    mut exit: MessageWriter<AppExit>,
    diagnostics: Res<bevy::diagnostic::DiagnosticsStore>,
    (mut stage, mut run, nav, mut damage, mut machines, (mut plug, mut pads, mut hands, mut pointer, mut clicks, window)): (ResMut<Stage>, ResMut<Run>, Res<Nav>, ResMut<Damage>, Query<(Entity, &mut Machine)>, (MessageWriter<GamepadConnectionEvent>, MessageWriter<RawGamepadEvent>, ResMut<crate::arms::ArmsView>, MessageWriter<bevy::window::WindowEvent>, MessageWriter<bevy::input::mouse::MouseButtonInput>, Single<Entity, With<Window>>)),
) {
    let probe = &mut *probe;
    if probe.next == 0 {
        plug.write(GamepadConnectionEvent::new(probe.pad, GamepadConnection::Connected { name: "Check".into(), vendor_id: None, product_id: None }));
    }
    // With the menus the steps may come before that, to see the splash.
    if !loading.0 && !probe.menus {
        return;
    }
    if stage.0 != probe.mission && !probe.menus {
        stage.0 = probe.mission;
        return;
    }
    // As in the menus, a mission is not seen before its shaders are ready.
    if probe.playing && !probe.menus && *phase.get() == Phase::Title {
        if probe.since > -4. && shaders.yes() {
            next.set(Phase::Playing);
        } else {
            probe.since = (probe.since + time.delta_secs()).min(-3.5);
            return;
        }
    }
    probe.since += time.delta_secs();
    if let Some(times) = &mut probe.times {
        times.push(time.delta_secs() * 1000.);
    }
    if probe.playing && !probe.dying && *phase.get() == Phase::Playing {
        player.health = player.health.max(60.);
    }
    if probe.face {
        let eye = player.eye();
        let near = soldiers.iter().filter(|(s, _)| s.hostile()).map(|(_, t)| t.translation() + Vec3::Y * 1.2 - eye);
        if let Some(to) = near.min_by(|a, b| a.length().total_cmp(&b.length())) {
            (player.yaw, player.pitch) = ((-to.x).atan2(-to.z), to.normalize().y.asin());
        }
    }
    if let Some([angle, away, height]) = probe.orbit {
        let eye = player.eye();
        if let Some((s, t)) = soldiers.iter().filter(|(s, _)| s.status().starts_with(&probe.only)).min_by(|a, b| a.1.translation().distance(eye).total_cmp(&b.1.translation().distance(eye))) {
            let middle = t.translation() + Vec3::Y * height;
            let from = middle + Quat::from_rotation_y(s.yaw + angle.to_radians()) * Vec3::new(0., 0.15, away);
            **view = Transform::from_translation(from).looking_at(middle, Vec3::Y);
        }
    }
    if let Some((kind, away, up)) = probe.see {
        if let Some((_, m)) = machines.iter().filter(|(_, m)| m.kind == kind).min_by(|a, b| a.1.at.distance(player.at).total_cmp(&b.1.at.distance(player.at))) {
            let from = m.at + Quat::from_rotation_y(m.yaw + 0.7) * Vec3::new(0., up, away);
            **view = Transform::from_translation(from.max(Vec3::new(f32::MIN, elevation(from.x, from.z) + 0.4, f32::MIN))).looking_at(m.at + Vec3::Y * 1.3, Vec3::Y);
        }
    }
    if probe.next == probe.steps.len() && crate::calibrate::wanted() && probe.live {
        // The editor stays open and waits for more to do.
        let more = format!("{}/more.txt", probe.dir);
        if let Ok(text) = std::fs::read_to_string(&more) {
            let _ = std::fs::remove_file(more);
            probe.steps.extend(text.split_whitespace().map(step));
            probe.since = 0.;
        }
        return;
    }
    let Some((wait, step)) = probe.steps.get(probe.next) else {
        if probe.since > 1.5 {
            exit.write(AppExit::Success);
        }
        return;
    };
    let mut shoot = |shots: &mut u32| {
        commands.spawn(Screenshot::primary_window()).observe(save_to_disk(format!("{}/{}.png", probe.dir, shots)));
        *shots += 1;
    };
    match step {
        Step::Look([x, y, z, yaw, pitch]) => {
            **view = Transform::from_xyz(*x, *y, *z).with_rotation(Quat::from_euler(EulerRot::YXZ, *yaw, *pitch, 0.));
            if probe.since < *wait {
                return;
            }
            shoot(&mut probe.shots);
        }
        Step::Play(_) if probe.since < *wait => return,
        Step::Play(what) => match what.as_str() {
            "shot" => shoot(&mut probe.shots),
            "die" => {
                player.health = 0.;
                probe.dying = true;
            }
            "face" => probe.face = true,
            "noface" => probe.face = false,
            what if what.starts_with("only=") => probe.only = what[5..].into(),
            // Everyone within 40 metres falls.
            "clear" => soldiers.iter_mut().filter(|(s, t)| s.hostile() && t.translation().distance(player.at) < 40.).for_each(|(mut s, _)| { s.wound(9000., player.at, 0.); }),
            // Steps up to the nearest body and says how the player stands.
            "body" => {
                if let Some((_, t)) = soldiers.iter().filter(|(s, _)| !s.alive()).min_by(|a, b| a.1.translation().distance(player.at).total_cmp(&b.1.translation().distance(player.at))) {
                    player.at = t.translation() + Vec3::X * 0.9;
                    (player.yaw, player.pitch) = (std::f32::consts::FRAC_PI_2, -0.7);
                }
            }
            // Guards within 40 m: how far, what they are up to and how far the place they look at is from them.
            "minds" => println!("MINDS {}", soldiers.iter().filter_map(|(s, t)| match &s.role {
                Role::Guard(g) if s.alive() && t.translation().distance(player.at) < 40. => Some(format!("{:.0}m {:?} dazed {:.1} sees {:.2} goal {:.1}m", t.translation().distance(player.at), g.alert, s.dazed, g.awareness, g.goal.distance(t.translation()))),
                _ => None,
            }).collect::<Vec<_>>().join(" | ")),
            "me" => println!("ME lit {:.2} lean {:.2} at {:.1} dragging {} ammo {:?} body {:?}", player.lit, player.lean, player.at, player.drag.is_some(), player.ammo, soldiers.iter().filter(|(s, _)| !s.alive()).map(|(_, t)| t.translation()).min_by(|a, b| a.distance(player.at).total_cmp(&b.distance(player.at)))),
            "who" => {
                let all: Vec<String> = soldiers.iter().filter(|(s, _)| s.hostile()).map(|(s, t)| format!("{:.0}m {}", t.translation().distance(player.at), s.status())).collect();
                println!("WHO {}", all.join(" | "));
            }
            what if what.starts_with("drill=") => soldiers.iter_mut().find(|(s, _)| s.alive()).unwrap().0.drill_at(player.at + Vec3::X * 4., numbers(&what[6..])[0]),
            what if what.starts_with("fell=") => {
                let (mut s, t) = soldiers.iter_mut().find(|(s, _)| s.alive()).unwrap();
                let to = player.at - t.translation();
                s.yaw = to.x.atan2(to.z) - numbers(&what[5..])[0].to_radians();
                s.wound(9000., player.at, 0.);
            }
            what if what.starts_with("pad=") || what.starts_with("nopad=") => {
                let (down, name) = what.split_once('=').unwrap();
                let button = [GamepadButton::South, GamepadButton::East, GamepadButton::DPadUp, GamepadButton::DPadDown, GamepadButton::DPadLeft, GamepadButton::DPadRight].into_iter().find(|b| format!("{b:?}") == name).expect("a button");
                pads.write(RawGamepadButtonChangedEvent::new(probe.pad, button, (down == "pad") as u8 as f32).into());
            }
            // How far each hand is from its place on the gun, once the next frame has measured it.
            "hands" if !hands.wanted => {
                hands.wanted = true;
                return;
            }
            "hands" => {
                hands.wanted = false;
                let bend = [0, 1].map(|i| (hands.arms[i][2] - hands.arms[i][1]).angle_between(hands.palms[i].rotation * Vec3::X).to_degrees());
                println!("HANDS slot {} miss {:.4?} (m, degrees) wrists bent {bend:.0?} arms {:.2?}", player.slot, hands.miss, hands.arms);
            }
            // The graphics card gives up, to see what the game does then.
            "lose" => commands.queue(|world: &mut World| world.resource::<bevy::render::renderer::RenderDevice>().wgpu_device().destroy()),
            what if what.starts_with("graphics=") => settings.graphics = what[9..].parse().unwrap(),
            "bench" => probe.times = Some(vec![]),
            "report" => {
                let mut t = probe.times.take().unwrap();
                t.sort_by(f32::total_cmp);
                let at = |q: f32| t[((t.len() - 1) as f32 * q) as usize];
                println!("BENCH frames {} median {:.1} p95 {:.1} worst {:.1} ms", t.len(), at(0.5), at(0.95), at(1.));
                let mut passes: Vec<_> = diagnostics.iter().filter(|d| d.path().as_str().ends_with("elapsed_gpu") && d.measurement().is_some_and(|m| m.time.elapsed().as_secs_f32() < 0.5)).filter_map(|d| Some((d.average()?, d.path().as_str()))).collect();
                passes.sort_by(|a, b| b.0.total_cmp(&a.0));
                // Work that has stopped keeps its last average, so only what was measured just now counts.
                println!("BENCH   {:.2} ms all", passes.iter().map(|p| p.0).sum::<f64>());
                for (ms, name) in passes.iter().take(14) {
                    println!("BENCH   {ms:.2} ms {name}");
                }
            }
            what if what.starts_with("orbit=") => {
                let n: [f32; 3] = numbers(&what[6..]).try_into().expect("angle,distance,height");
                probe.orbit = (n[1] > 0.).then_some(n);
            }
            "wreck" => {
                // Destroys the machine the current objective asks for, or the guard.
                if let Goal::Search(_) | Goal::Down(_) = stage.mission().unwrap().tasks[run.task].goal {
                    let (mut s, _) = soldiers.iter_mut().filter(|(s, _)| s.alive()).min_by(|a, b| a.1.translation().xz().distance(run.mark).total_cmp(&b.1.translation().xz().distance(run.mark))).unwrap();
                    s.wound(9000., player.at, 0.);
                    probe.next += 1;
                    probe.since = 0.;
                    return;
                }
                let e = machines.iter().min_by(|a, b| a.1.at.xz().distance(run.mark).total_cmp(&b.1.at.xz().distance(run.mark))).unwrap();
                damage.hits.push((Some(e.0), e.1.at, 9000.));
            }
            what if what.starts_with("without=") => {
                // Hides every part whose file has this in its name, to see what it costs: `without=pine.glb#Mesh0`, `without=characters`.
                let part = what[8..].to_string();
                commands.queue(move |w: &mut World| {
                    let assets = w.resource::<AssetServer>().clone();
                    let gone: Vec<Entity> = w.query::<(Entity, &Mesh3d)>().iter(w).filter(|(_, m)| assets.get_path(m.id()).is_some_and(|p| p.to_string().contains(&part))).map(|(e, _)| e).collect();
                    println!("WITHOUT {part}: {} parts", gone.len());
                    for e in gone {
                        w.entity_mut(e).insert(Visibility::Hidden);
                    }
                });
            }
            "arms" => (player.owned, player.reserve) = ([true; crate::game::RACK], [90; crate::game::RACK]),
            what if what.starts_with("hold=") => run.hold.0 = numbers(&what[5..])[0],
            what if what.starts_with("see=") => {
                // Looks at a machine from this far away and this high: heli, truck or jeep.
                let n: Vec<&str> = what[4..].split(',').collect();
                let kind = match n[0] { "heli" => Kind::Heli, "truck" => Kind::Truck, _ => Kind::Jeep };
                probe.see = Some((kind, n[1].parse().unwrap(), n[2].parse().unwrap())).filter(|s: &(Kind, f32, f32)| s.1 > 0.);
            }
            what if what.starts_with("point=") => {
                let at = numbers(&what[6..]);
                pointer.write(bevy::window::CursorMoved { window: *window, position: Vec2::new(at[0], at[1]), delta: None }.into());
            }
            "press" | "unpress" => {
                let state = if what == "press" { bevy::input::ButtonState::Pressed } else { bevy::input::ButtonState::Released };
                let click = bevy::input::mouse::MouseButtonInput { button: MouseButton::Left, state, window: *window };
                clicks.write(click);
                pointer.write(click.into());
            }
            what if what.starts_with("edit=") => crate::calibrate::ask(numbers(&what[5..])),
            "echo" => println!("LIVE done"),
            "outro" => commands.queue(|world: &mut World| world.resource_mut::<NextState<Phase>>().set(Phase::Outro)),
            what if what.starts_with("scene=") => commands.insert_resource(crate::story::Scene(what[6..].parse().unwrap())),
            what if what.starts_with("at=") => {
                let n = numbers(&what[3..]);
                (player.at.x, player.at.z, player.yaw, player.pitch) = (n[0], n[1], n[2], n[3]);
            }
            "task" if stage.mission().is_none_or(|m| run.task >= m.tasks.len()) => {}
            "task" => {
                // As close as a person can stand to it, on the side away from the middle of the thing.
                let at = nav.free(if run.mark == Vec2::ZERO { stage.mission().unwrap().tasks[run.task].at.into() } else { run.mark });
                player.at = Vec3::new(at.x, elevation(at.x, at.y), at.y);
                if run.pilot_free {
                    soldiers.iter_mut().filter(|(s, _)| matches!(s.role, Role::Friend(who) if stage.mission().is_some_and(|m| m.waits(who, run.task).is_none() && (m.leads(who) || m.ally.is_some_and(|a| a.0 == who))))).for_each(|(mut s, _)| s.bring(player.at - Vec3::Y * if player.driving.is_some() { 5. } else { 0. }));
                }
                if let (Goal::Spot(_), true) = (stage.mission().unwrap().tasks[run.task].goal, run.mark != Vec2::ZERO) {
                    // Somewhere with a clear view of it, looking at it.
                    let target = Vec3::new(run.mark.x, elevation(run.mark.x, run.mark.y) + 1.1, run.mark.y);
                    for i in 0..24 {
                        let q = nav.free(run.mark + Vec2::from_angle(i as f32 * 0.7854) * (8. + (i / 8) as f32 * 6.));
                        player.at = Vec3::new(q.x, elevation(q.x, q.y), q.y);
                        let to = target - player.eye();
                        if nav.ray(player.eye(), to.normalize(), to.length(), false) > to.length() - 3. {
                            (player.yaw, player.pitch) = ((-to.x).atan2(-to.z), (to.y / to.length()).asin());
                            break;
                        }
                    }
                }
                if let Some((_, mut m)) = player.driving.and_then(|e| machines.get_mut(e).ok()) {
                    m.at = player.at;
                }
            }
            what => {
                let (down, name) = (what.starts_with('+'), &what[1..]);
                let button = match name {
                    "Left" => Some(MouseButton::Left),
                    "Right" => Some(MouseButton::Right),
                    _ => None,
                };
                let key = [KeyCode::ArrowUp, KeyCode::ArrowDown, KeyCode::ArrowLeft, KeyCode::ArrowRight, KeyCode::KeyW, KeyCode::KeyA, KeyCode::KeyS, KeyCode::KeyD, KeyCode::KeyE, KeyCode::KeyM, KeyCode::KeyB, KeyCode::Space, KeyCode::Enter, KeyCode::KeyR, KeyCode::KeyC, KeyCode::KeyG, KeyCode::Digit1, KeyCode::Digit2, KeyCode::Digit3, KeyCode::Digit4, KeyCode::Digit5, KeyCode::Digit6, KeyCode::Digit7, KeyCode::Digit8, KeyCode::Digit9, KeyCode::KeyZ, KeyCode::KeyH, KeyCode::KeyN, KeyCode::KeyL, KeyCode::KeyV, KeyCode::KeyX, KeyCode::KeyQ, KeyCode::KeyF, KeyCode::KeyT, KeyCode::ShiftLeft, KeyCode::Escape, KeyCode::F5, KeyCode::F6, KeyCode::F7, KeyCode::F8, KeyCode::F9, KeyCode::F10, KeyCode::Period]
                    .into_iter()
                    .find(|k| format!("{k:?}") == name);
                match (button, key, down) {
                    (Some(b), _, true) => buttons.press(b),
                    (Some(b), _, false) => buttons.release(b),
                    (_, Some(k), true) => keys.press(k),
                    (_, Some(k), false) => keys.release(k),
                    _ if probe.live => error!("unknown step {what}"),
                    _ => panic!("unknown step {what}"),
                }
            }
        },
    }
    probe.next += 1;
    probe.since = 0.;
}
