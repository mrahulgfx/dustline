//! Sounds, sparks, smoke, tracers, casings, bullet holes and explosions.
use crate::{game::{Phase, View}, menus::Calm, radio::Radio, places::{COAST, HQ, PEAK, PORT, SNOW, built, elevation, here, indoors, place_of, snowy, stormy}, settings::Settings, story::Stage, world::{dark, smoothstep}};
use bevy::{asset::{AssetLoader, LoadContext, io::Reader}, camera::visibility::NoFrustumCulling, audio::{AddAudioSource, ChannelCount, Decodable, PlaybackMode, Sample, SampleRate, Source, Volume}, light::NotShadowCaster, prelude::*};
use std::{collections::{HashMap, VecDeque}, f32::consts::{PI, TAU}, sync::Arc, time::Duration};

/// Small repeatable random source; nothing here needs better.
#[derive(Resource)]
pub struct Dice(u32);
impl Dice {
    pub fn roll(&mut self) -> f32 {
        self.0 ^= self.0 << 13;
        self.0 ^= self.0 >> 17;
        self.0 ^= self.0 << 5;
        (self.0 >> 8) as f32 / (1u32 << 24) as f32
    }
    pub fn spread(&mut self) -> Vec3 {
        Vec3::new(self.roll(), self.roll(), self.roll()) - 0.5
    }
}

/// A short sound, unpacked once while loading. The engine's own kind is unpacked again on every play, which costs a
/// frame 1 to 2 ms for each shot, step and hit.
#[derive(Asset, TypePath, Clone)]
pub struct Clip {
    samples: Arc<[Sample]>,
    channels: ChannelCount,
    rate: SampleRate,
}
impl Decodable for Clip {
    type Decoder = Playing;
    fn decoder(&self) -> Playing {
        Playing(self.clone(), 0)
    }
}
pub struct Playing(Clip, usize);
impl Iterator for Playing {
    type Item = Sample;
    fn next(&mut self) -> Option<Sample> {
        self.1 += 1;
        self.0.samples.get(self.1 - 1).copied()
    }
}
impl Source for Playing {
    fn current_span_len(&self) -> Option<usize> {
        Some(if self.1 < self.0.samples.len() { self.0.samples.len() } else { 0 })
    }
    fn channels(&self) -> ChannelCount {
        self.0.channels
    }
    fn sample_rate(&self) -> SampleRate {
        self.0.rate
    }
    fn total_duration(&self) -> Option<Duration> {
        None
    }
}
#[derive(Default, TypePath)]
struct Unpack;
impl AssetLoader for Unpack {
    type Asset = Clip;
    type Settings = ();
    type Error = std::io::Error;
    async fn load(&self, reader: &mut dyn Reader, _: &(), _: &mut LoadContext<'_>) -> Result<Clip, std::io::Error> {
        let mut bytes = vec![];
        reader.read_to_end(&mut bytes).await?;
        let packed = AudioSource { bytes: bytes.into() }.decoder();
        Ok(Clip { channels: packed.channels(), rate: packed.sample_rate(), samples: packed.collect() })
    }
    fn extensions(&self) -> &[&str] {
        &["ogg"]
    }
}

#[derive(Resource)]
pub struct Kit {
    quad: Handle<Mesh>,
    bar: Handle<Mesh>,
    shell: Handle<Mesh>,
    chip: Handle<Mesh>,
    pebble: Handle<Mesh>,
    nades: [Handle<WorldAsset>; 3],
    glow: Handle<Image>,
    star: Handle<Image>,
    smoke: Handle<Image>,
    hole: Handle<StandardMaterial>,
    tracers: [Handle<StandardMaterial>; 2],
    spark: Handle<StandardMaterial>,
    brass: Handle<StandardMaterial>,
    stone: Handle<StandardMaterial>,
    pub olive: Handle<StandardMaterial>,
}

#[derive(Component, Default, Clone)]
pub struct Particle {
    pub velocity: Vec3,
    pub gravity: f32,
    pub life: f32,
    pub span: f32,
    pub grow: f32,
    pub fade: f32,
    pub spin: Vec3,
    /// Turns to the camera; the value is its roll.
    pub billboard: Option<f32>,
    pub bounce: bool,
    pub clink: bool,
    pub streak: bool,
}
/// A snowflake or a speck of dust: its place in the box of air round the camera, and its size.
#[derive(Component)]
struct Mote(Vec3, f32);
/// The box of air is this wide, high and deep.
const AIR: Vec3 = Vec3::new(26., 13., 26.);

/// Snow falls in the pass and dust hangs in the air of the dry places.
fn fill_air(mut commands: Commands, kit: Res<Kit>, stage: Res<Stage>, calm: Res<Calm>, old: Query<Entity, With<Mote>>, mut materials: ResMut<Assets<StandardMaterial>>, mut dice: Local<Option<Dice>>) {
    for mote in &old {
        commands.entity(mote).despawn();
    }
    let (count, color, size) = match place_of(stage.0) {
        _ if calm.0 => return,
        SNOW | PEAK => (900, Color::srgba(0.95, 0.97, 1., 0.9), 0.045),
        // The storm: more of it, and grey in the dark.
        p if stormy(p) => (2600, Color::srgba(0.72, 0.78, 0.88, 0.6), 0.036),
        COAST => return,
        p if built(p) => return,
        _ => (220, Color::srgba(1., 0.86, 0.66, 0.35), 0.018),
    };
    let dice = dice.get_or_insert(Dice(0x2F6E_2B1));
    let material = materials.add(StandardMaterial { base_color: color, base_color_texture: Some(kit.glow.clone()), unlit: true, alpha_mode: AlphaMode::Blend, ..default() });
    for _ in 0..count {
        let place = (dice.spread() + 0.5) * AIR;
        commands.spawn((Mesh3d(kit.quad.clone()), MeshMaterial3d(material.clone()), NotShadowCaster, NoFrustumCulling, Transform::default(), Mote(place, size * (0.6 + 0.8 * dice.roll()))));
    }
}
/// The air moves past, and what leaves the box on one side comes back in on the other.
// shortcut: flakes fall through the roofs of buildings, only rooms inside a mountain keep them out.
fn move_air(time: Res<Time>, stage: Res<Stage>, view: Single<&GlobalTransform, With<View>>, mut motes: Query<(&Mote, &mut Transform)>) {
    let t = time.elapsed_secs();
    let here = place_of(stage.0);
    let wind = match here { SNOW | PEAK => Vec3::new(1.1, -1.5, 0.5), p if stormy(p) => Vec3::new(7.5, -3.2, 3.), _ => Vec3::new(0.5, -0.03, 0.22) };
    let (eye, facing) = (view.translation(), view.rotation());
    for (Mote(place, size), mut at) in &mut motes {
        let swirl = Vec3::new((t * 0.9 + place.x).sin(), 0.3 * (t * 0.7 + place.y).sin(), (t * 0.8 + place.z).cos()) * 0.35;
        // Bigger ones move faster.
        let from_eye = (*place + wind * t * (0.7 + place.x / AIR.x * 0.6) + swirl - eye).rem_euclid(AIR) - AIR / 2.;
        let edge = (from_eye.abs() / (AIR / 2.)).max_element();
        let q = eye + from_eye;
        let dry = indoors(here, q.xz());
        *at = Transform { translation: q, rotation: facing, scale: Vec3::splat(if dry { 0. } else { size * (1. - smoothstep(edge, 0.75, 1.)) }) };
        if stormy(here) {
            // Driven by the wind, a flake is a streak along its way.
            let z = -from_eye.normalize_or(Vec3::Z);
            let x = wind.cross(z).normalize_or(Vec3::X);
            at.rotation = Quat::from_mat3(&Mat3::from_cols(x, z.cross(x), z));
            at.scale.y *= 5.5;
        }
    }
}

#[derive(Component)]
struct Blink(f32, f32);
#[derive(Component)]
pub struct Hole;

#[derive(Clone, Copy, PartialEq)]
pub enum Surface {
    Metal,
    Earth,
    Stone,
    Glass,
}

/// Who may speak: when each line was last heard, and until when the others keep quiet.
#[derive(Resource, Default)]
pub struct Talk {
    last: std::collections::HashMap<&'static str, f32>,
    until: f32,
}
impl Talk {
    /// Whether this line may be said now. Cries and warnings do not wait for the others to finish.
    fn may(&mut self, line: &'static str, now: f32) -> bool {
        let (pause, wait) = match line {
            "hurt" => (3.5, false),
            "death" => (1.2, false),
            "frag" => (4., false),
            "body" => (10., false),
            "what" => (14., true),
            _ => (24., true),
        };
        if self.last.get(line).is_some_and(|t| now - t < pause) || (wait && now < self.until) {
            return false;
        }
        self.last.insert(line, now);
        debug!("says {line}");
        if line != "hurt" && line != "death" {
            self.until = now + 5.;
        }
        true
    }
}

/// What sprites are painted with, in steps of thickness, so that they share materials; and the bullet holes, oldest first.
#[derive(Resource, Default)]
struct Worn {
    paints: HashMap<(AssetId<Image>, [u32; 3], u8), Handle<StandardMaterial>>,
    holes: VecDeque<Entity>,
}
/// How a sprite looks: its picture, its colour, whether it glows, and which step of thickness it shows.
#[derive(Component)]
struct Paint(Handle<Image>, LinearRgba, bool, u8);
const STEPS: f32 = 48.;

/// Everything needed to make an effect happen.
#[derive(bevy::ecs::system::SystemParam)]
pub struct Fx<'w, 's> {
    pub commands: Commands<'w, 's>,
    pub kit: Res<'w, Kit>,
    /// Difficulty.
    pub level: Res<'w, Settings>,
    materials: ResMut<'w, Assets<StandardMaterial>>,
    assets: Res<'w, AssetServer>,
    pub dice: ResMut<'w, Dice>,
    worn: ResMut<'w, Worn>,
    ears: Query<'w, 's, &'static GlobalTransform, With<SpatialListener>>,
    talk: ResMut<'w, Talk>,
    clock: Res<'w, Time<Real>>,
    hush: Res<'w, Hush>,
}

/// How loud a sound is meant to be. Everything but the voices on the radio and the music has it, and gives way while someone speaks.
#[derive(Component)]
pub struct Loud(pub f32);
/// What is left of all these sounds just now: 1, or `UNDER` while a line is spoken.
#[derive(Resource)]
pub struct Hush(f32);
const UNDER: f32 = 0.3;
/// Shots, blasts, steps and hits beside the voices.
const EFFECTS: f32 = 0.7;
/// Smoke that hangs about this many seconds thickens first instead of being there at once.
const LONG: f32 = 2.;
/// Where a sound lies from the listener. It keeps that place, or whoever runs on leaves it behind and it breaks off.
#[derive(Component)]
struct Beside(Vec3);
fn keep_beside(ear: Single<&GlobalTransform, With<SpatialListener>>, mut sounds: Query<(&Beside, &mut Transform)>) {
    for (beside, mut t) in &mut sounds {
        t.translation = ear.translation() + beside.0;
    }
}
fn give_way(time: Res<Time<Real>>, radio: Res<Radio>, settings: Res<Settings>, mut hush: ResMut<Hush>, mut near: Query<(&Loud, &mut AudioSink)>, mut far: Query<(&Loud, &mut SpatialAudioSink)>) {
    let (to, pace) = if radio.silent() { (0., 2.5) } else if radio.speaking() { (UNDER, 3.5) } else { (1., 1.) };
    hush.0 = hush.0.move_towards(to, time.delta_secs().min(0.1) * pace);
    let share = hush.0 * settings.gain();
    if radio.is_changed() {
        trace!("others at {:.2}, storm and near sounds {:?}", hush.0, near.iter().map(|(_, s)| s.volume().to_linear()).collect::<Vec<_>>());
    }
    near.iter_mut().for_each(|(l, mut sink)| sink.set_volume(Volume::Linear(l.0 * share)));
    far.iter_mut().for_each(|(l, mut sink)| sink.set_volume(Volume::Linear(l.0 * share)));
}

/// The sound of the weather, and how loud it is outside.
#[derive(Component)]
struct Air(f32);
const STORM: f32 = 0.26;
fn change_air(mut commands: Commands, assets: Res<AssetServer>, stage: Res<Stage>, old: Query<Entity, With<Air>>) {
    for air in &old {
        commands.entity(air).despawn();
    }
    let (name, volume) = match place_of(stage.0) {
        COAST | PORT => ("air_coast", 0.22),
        SNOW | PEAK => ("air_snow", 0.22),
        p if built(p) => ("wind", 0.16),
        p if stormy(p) => ("air_snow", STORM),
        _ => ("wind", 0.25),
    };
    commands.spawn((
        Air(volume),
        Loud(volume),
        AudioPlayer::new(assets.load(format!("sounds/{name}.ogg"))),
        PlaybackSettings { mode: PlaybackMode::Loop, volume: Volume::Linear(volume), ..default() },
    ));
}

/// The weather stays outside.
fn hush_air(time: Res<Time>, ears: Single<&GlobalTransform, With<SpatialListener>>, mut air: Query<(&mut Loud, &Air)>, mut shut: Local<f32>) {
    *shut = shut.move_towards(indoors(here(), ears.translation().xz()) as u8 as f32, time.delta_secs() * 0.8);
    for (mut loud, air) in &mut air {
        loud.0 = air.0 * (1. - 0.75 * *shut);
    }
}

/// How loud a sound still is at this distance.
fn heard(distance: f32, reach: f32) -> f32 {
    reach / (reach + distance)
}

impl Fx<'_, '_> {
    pub fn play(&mut self, name: &str, volume: f32, speed: f32) {
        debug!("sound {name}");
        let volume = volume * EFFECTS;
        self.commands.spawn((
            Loud(volume),
            AudioPlayer::<Clip>(self.assets.load(format!("sounds/{name}.ogg"))),
            PlaybackSettings { mode: PlaybackMode::Despawn, volume: Volume::Linear(volume * self.hush.0), speed, ..default() },
        ));
    }
    /// One of the numbered takes of a sound, so that repeated shots do not sound like one clip.
    pub fn take(&mut self, name: &str, takes: u32) -> String {
        format!("{name}{}", (self.dice.roll() * takes as f32) as u32 % takes)
    }
    /// A footstep on the ground of this place.
    pub fn step(&mut self) -> String {
        let inside = self.ears.iter().next().is_some_and(|e| indoors(here(), e.translation().xz()));
        self.take(match here() { _ if inside => "step", p if snowy(p) => "step_snow", COAST | HQ => "step_grass", p if built(p) => "step", _ => "step_sand" }, 6)
    }
    /// A sound out in the world, heard from its direction. At `reach` metres it is half as loud as next to the ear.
    pub fn play_at(&mut self, name: &str, at: Vec3, volume: f32, reach: f32) {
        debug!("sound {name} at {at:.1}");
        let speed = 0.95 + self.dice.roll() * 0.1;
        self.place(name, at, volume, reach, speed);
    }
    /// A soldier says one of their lines, if nobody else is talking. `voice` is how high theirs is, about 1.
    pub fn say(&mut self, line: &'static str, at: Vec3, voice: f32) {
        let far = self.ears.single().map_or(0., |t| t.translation().distance(at));
        if far < 50. && self.talk.may(line, self.clock.elapsed_secs()) {
            let name = self.take(&format!("say_{line}"), if line == "frag" { 2 } else { 1 });
            self.place(&name, at, 0.55 / EFFECTS, 12., voice);
        }
    }
    fn place(&mut self, name: &str, at: Vec3, volume: f32, reach: f32, speed: f32) {
        // The engine fades with the square of the distance, which leaves a rifle at 15 m under a hundredth. So the
        // source goes right beside the listener, on the side it comes from, and the fading is done here.
        let ear = self.ears.single().map_or(at, |t| t.translation());
        let volume = volume * EFFECTS * heard(at.distance(ear), reach);
        let beside = (at - ear).clamp_length_max(0.8);
        let at = ear + beside;
        self.commands.spawn((
            Beside(beside),
            Loud(volume),
            AudioPlayer::<Clip>(self.assets.load(format!("sounds/{name}.ogg"))),
            PlaybackSettings { mode: PlaybackMode::Despawn, volume: Volume::Linear(volume * self.hush.0), speed, spatial: true, ..default() },
            Transform::from_translation(at),
        ));
    }
    /// The shared material for this thickness.
    fn paint(&mut self, paint: &mut Paint, thick: f32) -> Handle<StandardMaterial> {
        let Paint(picture, color, add, step) = paint;
        *step = (thick * STEPS).round() as u8;
        let key = (picture.id(), [color.red, color.green, color.blue].map(f32::to_bits), *step);
        if let Some(m) = self.worn.paints.get(&key) {
            return m.clone();
        }
        let made = self.materials.add(StandardMaterial {
            base_color: color.with_alpha(*step as f32 / STEPS).into(),
            base_color_texture: Some(picture.clone()),
            unlit: true,
            fog_enabled: !*add,
            alpha_mode: if *add { AlphaMode::Add } else { AlphaMode::Blend },
            cull_mode: None,
            ..default()
        });
        self.worn.paints.insert(key, made.clone());
        made
    }
    fn puff(&mut self, picture: Handle<Image>, mut color: LinearRgba, add: bool, at: Vec3, size: f32, p: Particle) {
        if p.life > LONG && p.fade > 0. {
            color.alpha = 0.;
        }
        if !add && dark() {
            // Smoke is not lit by the lamps here, so at night it may only be dark, or it glows.
            let shade = (0.12 / color.red.max(color.green).max(color.blue)).min(1.);
            (color.red, color.green, color.blue) = (color.red * shade, color.green * shade, color.blue * shade);
        }
        let mut paint = Paint(picture, color, add, 0);
        let material = self.paint(&mut paint, color.alpha);
        self.commands.spawn((
            Mesh3d(self.kit.quad.clone()),
            MeshMaterial3d(material),
            paint,
            Transform::from_translation(at).with_scale(Vec3::splat(size)),
            NotShadowCaster,
            Particle { span: p.life, billboard: Some(p.billboard.unwrap_or(0.)), ..p },
        ));
    }
    pub fn muzzle(&mut self, at: Vec3, forward: Vec3, size: f32) {
        let (star, glow, smoke) = (self.kit.star.clone(), self.kit.glow.clone(), self.kit.smoke.clone());
        let roll = self.dice.roll() * TAU;
        let big = 0.75 + self.dice.roll() * 0.5;
        let brief = |billboard| Particle { life: 0.045, billboard: Some(billboard), fade: 0., ..default() };
        self.puff(star, LinearRgba::new(9., 5.6, 2.4, 1.), true, at, size * big, brief(roll));
        self.puff(glow, LinearRgba::new(3., 1.5, 0.5, 1.), true, at, size * 1.15, brief(0.));
        self.puff(smoke, LinearRgba::new(0.55, 0.5, 0.43, 0.2), false, at, 0.1, Particle { velocity: forward * 0.6 + Vec3::Y * 0.35, life: 0.8, grow: 0.9, fade: 0.2, billboard: Some(roll), ..default() });
        self.light(at, 60_000., 0.05);
    }
    fn light(&mut self, at: Vec3, power: f32, life: f32) {
        self.commands.spawn((
            PointLight { color: Color::srgb(1., 0.68, 0.34), intensity: power, range: 22., shadow_maps_enabled: false, ..default() },
            Transform::from_translation(at),
            Blink(life, life),
        ));
    }
    pub fn tracer(&mut self, from: Vec3, to: Vec3, enemy: bool) {
        let dist = from.distance(to);
        if dist < 2.5 {
            return;
        }
        let dir = (to - from) / dist;
        let speed = if enemy { 190. } else { 280. };
        self.commands.spawn((
            Mesh3d(self.kit.bar.clone()),
            MeshMaterial3d(self.kit.tracers[enemy as usize].clone()),
            Transform::from_translation(from + dir * 1.1).looking_to(dir, Vec3::Y).with_scale(Vec3::new(0.014, 0.014, 2.2)),
            NotShadowCaster,
            Particle { velocity: dir * speed, life: (dist - 1.1) / speed, ..default() },
        ));
    }
    pub fn casing(&mut self, at: Vec3, velocity: Vec3) {
        self.commands.spawn((
            Mesh3d(self.kit.shell.clone()),
            MeshMaterial3d(self.kit.brass.clone()),
            Transform::from_translation(at),
            Particle { velocity, gravity: 9.81, life: 6., spin: Vec3::new(17., 0., 25.), bounce: true, clink: true, ..default() },
        ));
    }
    fn sparks(&mut self, at: Vec3, normal: Vec3, count: usize, power: f32) {
        for _ in 0..count {
            let velocity = self.dice.spread() * power + normal * (power * 0.8 + self.dice.roll() * power * 0.8);
            let life = 0.1 + self.dice.roll() * 0.25;
            self.commands.spawn((
                Mesh3d(self.kit.bar.clone()),
                MeshMaterial3d(self.kit.spark.clone()),
                Transform::from_translation(at).with_scale(Vec3::new(0.007, 0.007, 0.1)),
                NotShadowCaster,
                Particle { velocity, gravity: 9.8, life, span: life, streak: true, ..default() },
            ));
        }
    }
    fn chips(&mut self, at: Vec3, normal: Vec3, count: usize, size: f32, power: f32) {
        for _ in 0..count {
            let velocity = normal * (power + self.dice.roll() * power) + self.dice.spread() * power;
            let scale = size * (0.6 + self.dice.roll());
            self.commands.spawn((
                Mesh3d(self.kit.chip.clone()),
                MeshMaterial3d(self.kit.stone.clone()),
                Transform::from_translation(at).with_scale(Vec3::splat(scale)),
                Particle { velocity, gravity: 9.81, life: 1.6, spin: Vec3::new(17., 5., 25.), bounce: true, ..default() },
            ));
        }
    }
    pub fn impact(&mut self, at: Vec3, normal: Vec3, surface: Surface) {
        let back = at + normal * 0.03;
        let (name, takes) = match surface {
            Surface::Metal => ("hit_metal", 5),
            Surface::Earth => ("hit_earth", 4),
            Surface::Stone => ("hit_stone", 4),
            Surface::Glass => ("hit_glass", 3),
        };
        let sound = self.take(name, takes);
        self.play_at(&sound, at, 0.7, 10.);
        if matches!(surface, Surface::Metal | Surface::Stone) && self.dice.roll() < 0.08 {
            let sound = self.take("ricochet", 3);
            self.play_at(&sound, at, 0.45, 10.);
        }
        self.sparks(back, normal, if surface == Surface::Metal { 10 } else { 3 }, 5.);
        let dust = match surface {
            Surface::Earth => LinearRgba::new(0.42, 0.31, 0.2, 0.75),
            _ => LinearRgba::new(0.4, 0.37, 0.32, 0.65),
        };
        for _ in 0..if surface == Surface::Metal { 2 } else { 5 } {
            let velocity = normal * (0.5 + self.dice.roll() * 1.4) + self.dice.spread() * 0.7;
            let (life, roll, smoke) = (0.45 + self.dice.roll() * 0.6, self.dice.roll() * TAU, self.kit.smoke.clone());
            self.puff(smoke, dust, false, back, 0.12, Particle { velocity, life, grow: 0.9, fade: dust.alpha, billboard: Some(roll), ..default() });
        }
        if matches!(surface, Surface::Earth | Surface::Stone) {
            self.chips(back, normal, 4, 1., 2.);
        }
        let turn = Quat::from_rotation_arc(Vec3::Z, normal) * Quat::from_rotation_z(self.dice.roll() * TAU);
        let size = 0.09 + self.dice.roll() * 0.05;
        self.mark(at + normal * 0.006, turn, size);
    }
    /// A hit on something that drives on, where a hole would stay behind in the air.
    pub fn clank(&mut self, at: Vec3, normal: Vec3) {
        let sound = self.take("hit_metal", 5);
        self.play_at(&sound, at, 0.7, 10.);
        self.sparks(at + normal * 0.03, normal, 10, 5.);
    }
    fn mark(&mut self, at: Vec3, turn: Quat, size: f32) {
        if self.worn.holes.len() > 90 && let Some(first) = self.worn.holes.pop_front() {
            self.commands.entity(first).try_despawn();
        }
        let hole = self.commands.spawn((
            Mesh3d(self.kit.quad.clone()),
            MeshMaterial3d(self.kit.hole.clone()),
            Transform { translation: at, rotation: turn, scale: Vec3::splat(size) },
            NotShadowCaster,
            Hole,
        )).id();
        self.worn.holes.push_back(hole);
    }
    pub fn blood(&mut self, at: Vec3) {
        for _ in 0..5 {
            let velocity = self.dice.spread() * 1.2 + Vec3::Y * 0.2;
            let (roll, smoke) = (self.dice.roll() * TAU, self.kit.smoke.clone());
            self.puff(smoke, LinearRgba::new(0.16, 0.012, 0.01, 0.8), false, at, 0.09, Particle { velocity, life: 0.4, grow: 0.5, fade: 0.8, billboard: Some(roll), ..default() });
        }
    }
    pub fn blast(&mut self, at: Vec3) {
        let up = at + Vec3::Y * 0.3;
        let (glow, smoke) = (self.kit.glow.clone(), self.kit.smoke.clone());
        self.light(up + Vec3::Y * 0.6, 3_500_000., 0.35);
        self.puff(glow, LinearRgba::new(14., 8., 3., 1.), true, up, 6., Particle { life: 0.25, grow: 14., fade: 1., ..default() });
        for i in 0..16 {
            let velocity = self.dice.spread() * 7. + Vec3::Y * 2.6;
            let (life, roll) = (0.45 + self.dice.roll() * 0.3, self.dice.roll() * TAU);
            let hot = if i % 2 == 0 { LinearRgba::new(7., 1.9, 0.35, 1.) } else { LinearRgba::new(8., 3.8, 0.9, 1.) };
            self.puff(smoke.clone(), hot, true, up, 1.6, Particle { velocity, life, grow: 5., fade: 1., billboard: Some(roll), ..default() });
        }
        for i in 0..18 {
            let velocity = self.dice.spread() * 3.4 + Vec3::Y * 1.6;
            let (life, roll) = (2.4 + self.dice.roll() * 1.4, self.dice.roll() * TAU);
            let tone = if i % 3 == 0 { 0.17 } else { 0.07 };
            self.puff(smoke.clone(), LinearRgba::new(tone, tone * 0.88, tone * 0.75, 0.85), false, up, 1.9, Particle { velocity, life, grow: 2.2, fade: 0.85, billboard: Some(roll), ..default() });
        }
        for _ in 0..14 {
            let mut velocity = self.dice.spread() * 13.;
            velocity.y = 0.4;
            let roll = self.dice.roll() * TAU;
            self.puff(smoke.clone(), LinearRgba::new(0.42, 0.31, 0.2, 0.6), false, up, 0.6, Particle { velocity, life: 0.9, grow: 3.4, fade: 0.6, billboard: Some(roll), ..default() });
        }
        self.sparks(up, Vec3::Y, 26, 9.);
        self.chips(up, Vec3::Y, 14, 3.5, 4.);
        let turn = Quat::from_rotation_x(-PI / 2.);
        self.mark(Vec3::new(at.x, elevation(at.x, at.z) + 0.02, at.z), turn, 2.6);
        let boom = self.take("boom", 2);
        self.play_at(&boom, at, 1., 32.);
    }
    /// One puff of a steady column of steam or smoke.
    pub fn plume(&mut self, at: Vec3, color: LinearRgba, rise: f32, size: f32) {
        let (roll, smoke, drift) = (self.dice.roll() * TAU, self.kit.smoke.clone(), self.dice.spread() * 0.35);
        self.puff(smoke, color, false, at, size, Particle { velocity: drift + Vec3::new(0.25, rise, 0.1), life: 2.6, grow: 1.2, fade: color.alpha, billboard: Some(roll), ..default() });
    }
    /// One of the many puffs of a smoke grenade; `light` is how bright the place is, because smoke takes its light from there.
    pub fn cloud(&mut self, at: Vec3, light: f32) {
        let shade = light * (0.8 + 0.35 * self.dice.roll());
        let (roll, smoke, drift) = (self.dice.roll() * TAU, self.kit.smoke.clone(), self.dice.spread() * 0.25);
        self.puff(smoke, LinearRgba::new(shade, shade * 1.02, shade * 1.05, 0.7), false, at, 1.5, Particle { velocity: drift + Vec3::new(0.12, 0.2, 0.05), life: 3.4, grow: 0.75, fade: 0.7, billboard: Some(roll), ..default() });
    }
    /// A flash grenade going off.
    pub fn flash(&mut self, at: Vec3) {
        let (glow, smoke, roll) = (self.kit.glow.clone(), self.kit.smoke.clone(), self.dice.roll() * TAU);
        self.puff(glow, LinearRgba::new(9., 9., 8.6, 1.), true, at, 4.5, Particle { life: 0.16, fade: 1., ..default() });
        self.puff(smoke, LinearRgba::new(0.5, 0.5, 0.5, 0.5), false, at, 0.6, Particle { velocity: Vec3::Y * 0.5, life: 1.4, grow: 1.6, fade: 0.5, billboard: Some(roll), ..default() });
        self.light(at + Vec3::Y * 0.4, 900_000., 0.14);
    }
    /// Dust driven along the ground by a helicopter's blades.
    pub fn gust(&mut self, at: Vec3, velocity: Vec3, color: LinearRgba) {
        let (roll, smoke) = (self.dice.roll() * TAU, self.kit.smoke.clone());
        self.puff(smoke, color, false, at, 1.1, Particle { velocity, life: 1.1, grow: 3., fade: color.alpha, billboard: Some(roll), ..default() });
    }
    /// One lick of a steady fire.
    pub fn flame(&mut self, at: Vec3) {
        let (roll, smoke, glow, side) = (self.dice.roll() * TAU, self.kit.smoke.clone(), self.kit.glow.clone(), self.dice.spread());
        self.puff(smoke, LinearRgba::new(7., 2.2, 0.4, 1.), true, at + side * Vec3::new(1.6, 0.2, 1.6), 0.9, Particle { velocity: Vec3::new(0.2, 1.7, 0.1), life: 0.7, grow: 0.5, fade: 0.9, billboard: Some(roll), ..default() });
        self.puff(glow, LinearRgba::new(1.6, 0.7, 0.2, 1.), true, at + Vec3::Y * 0.4, 4., Particle { life: 0.3, fade: 0.5, ..default() });
    }
    /// What was thrown: a fragmentation, smoke or flash grenade, or only a stone.
    pub fn grenade(&mut self, at: Vec3, kind: Option<usize>) -> EntityCommands<'_> {
        match kind {
            Some(i) => self.commands.spawn((WorldAssetRoot(self.kit.nades[i].clone()), Transform::from_translation(at), Visibility::default())),
            None => self.commands.spawn((Mesh3d(self.kit.pebble.clone()), MeshMaterial3d(self.kit.olive.clone()), Transform::from_translation(at).with_scale(Vec3::new(1., 0.7, 0.8)))),
        }
    }
}

pub struct FxPlugin;
impl Plugin for FxPlugin {
    fn build(&self, app: &mut App) {
        app.add_audio_source::<Clip>()
            .init_asset_loader::<Unpack>()
            .init_resource::<Talk>()
            .init_resource::<Worn>()
            .insert_resource(Hush(1.))
            .add_systems(PostUpdate, give_way)
            .add_systems(Update, keep_beside)
            .insert_resource(Dice(0x9e37_79b9))
            .add_systems(PreStartup, load)
            .add_systems(Update, (fill_air.run_if(resource_exists_and_changed::<Stage>), move_air).chain())
            .add_systems(Update, hush_air)
            .add_systems(Update, change_air.run_if(resource_exists_and_changed::<Stage>))
            .add_systems(Update, (fly, blink).run_if(in_state(Phase::Playing).or_else(in_state(Phase::Over)).or_else(in_state(Phase::Outro)).or_else(in_state(Phase::Intro))));
    }
}

fn load(mut commands: Commands, assets: Res<AssetServer>, mut meshes: ResMut<Assets<Mesh>>, mut materials: ResMut<Assets<StandardMaterial>>) {
    let mut bright = |r, g, b| {
        materials.add(StandardMaterial { base_color: LinearRgba::rgb(r, g, b).into(), unlit: true, fog_enabled: false, alpha_mode: AlphaMode::Add, ..default() })
    };
    let (tracers, spark) = ([bright(9., 5.6, 1.8), bright(9., 2.6, 0.9)], bright(12., 6.5, 2.));
    commands.insert_resource(Kit {
        quad: meshes.add(Rectangle::new(1., 1.)),
        bar: meshes.add(Cuboid::new(1., 1., 1.)),
        shell: meshes.add(Cylinder::new(0.0045, 0.028)),
        chip: meshes.add(Cuboid::new(0.016, 0.01, 0.013)),
        pebble: meshes.add(Sphere::new(0.035).mesh().ico(1).unwrap()),
        nades: ["frag", "smoke", "flash"].map(|n| assets.load(GltfAssetLabel::Scene(0).from_asset(format!("models/nade_{n}.glb")))),
        glow: assets.load("textures/fx_glow.png"),
        star: assets.load("textures/fx_star.png"),
        smoke: assets.load("textures/fx_smoke.png"),
        hole: materials.add(StandardMaterial { base_color_texture: Some(assets.load("textures/fx_hole.png")), alpha_mode: AlphaMode::Blend, perceptual_roughness: 1., reflectance: 0., depth_bias: 60., ..default() }),
        tracers,
        spark,
        brass: materials.add(StandardMaterial { base_color: Color::srgb_u8(0xd7, 0xa5, 0x50), metallic: 1., perceptual_roughness: 0.3, ..default() }),
        stone: materials.add(StandardMaterial { base_color: Color::srgb_u8(0x7a, 0x6a, 0x54), perceptual_roughness: 1., ..default() }),
        olive: materials.add(StandardMaterial { base_color: Color::srgb_u8(0x3d, 0x4a, 0x2c), perceptual_roughness: 0.7, ..default() }),
    });
}

fn fly(
    mut fx: Fx,
    time: Res<Time>,
    view: Single<&GlobalTransform, With<View>>,
    mut particles: Query<(Entity, &mut Particle, &mut Transform, &mut MeshMaterial3d<StandardMaterial>, Option<&mut Paint>), Without<View>>,
) {
    let dt = time.delta_secs().min(0.05);
    let facing = view.rotation();
    let mut clinks = vec![];
    for (entity, mut p, mut t, mut material, paint) in &mut particles {
        p.life -= dt;
        if p.life <= 0. {
            fx.commands.entity(entity).try_despawn();
            continue;
        }
        p.velocity.y -= p.gravity * dt;
        t.translation += p.velocity * dt;
        if p.bounce {
            let floor = elevation(t.translation.x, t.translation.z) + 0.006;
            if t.translation.y < floor && p.velocity.y < 0. {
                t.translation.y = floor;
                if p.velocity.y < -1.2 && p.clink {
                    clinks.push((t.translation, -p.velocity.y));
                }
                p.velocity *= Vec3::new(0.45, -0.3, 0.45);
                if p.velocity.y < 0.4 {
                    (p.velocity, p.gravity, p.spin) = (Vec3::ZERO, 0., Vec3::ZERO);
                }
            }
        }
        if p.spin != Vec3::ZERO {
            t.rotate_local(Quat::from_scaled_axis(p.spin * dt));
        }
        if p.streak && p.velocity != Vec3::ZERO {
            t.look_to(p.velocity, Vec3::X);
            t.scale.z = (p.velocity.length() * 0.025).min(0.22) * (p.life / p.span).max(0.2);
        }
        if let Some(roll) = p.billboard {
            t.rotation = facing * Quat::from_rotation_z(roll);
            t.scale += Vec3::splat(p.grow * dt);
            if let (Some(mut paint), true) = (paint, p.fade > 0. && p.span > 0.) {
                // Additive sprites dim through their colour, blended ones through their opacity.
                let grown = if p.span > LONG { ((p.span - p.life) * 5.).min(1.) } else { 1. };
                let thick = p.fade * (p.life / p.span).clamp(0., 1.) * grown;
                if (thick * STEPS).round() as u8 != paint.3 {
                    material.0 = fx.paint(&mut paint, thick);
                }
            }
        }
    }
    for (at, speed) in clinks {
        let sound = fx.take("shell", 4);
        fx.play_at(&sound, at, 0.25 * (speed / 4.).min(1.), 3.);
    }
}

fn blink(mut commands: Commands, time: Res<Time>, mut lights: Query<(Entity, &mut PointLight, &mut Blink)>) {
    for (entity, mut light, mut b) in &mut lights {
        let before = b.0 / b.1;
        b.0 -= time.delta_secs();
        if b.0 <= 0. {
            commands.entity(entity).try_despawn();
        } else {
            light.intensity *= (b.0 / b.1) / before;
        }
    }
}

#[cfg(test)]
mod tests {
    #[test]
    fn sound_files_hold_only_sound() {
        // A cover picture kept inside a file makes the engine crash when it is played.
        for file in std::fs::read_dir(concat!(env!("CARGO_MANIFEST_DIR"), "/assets/sounds")).unwrap() {
            let path = file.unwrap().path();
            let start = std::fs::read(&path).unwrap();
            assert!(!start.windows(6).take(2000).any(|w| w == b"theora"), "{path:?}");
        }
    }
    #[test]
    fn unpacked_sounds_are_the_same_sounds() {
        use super::*;
        use bevy::asset::{AssetPlugin, LoadState};
        let mut app = App::new();
        app.add_plugins((MinimalPlugins, AssetPlugin { file_path: concat!(env!("CARGO_MANIFEST_DIR"), "/assets").into(), ..default() })).init_asset::<Clip>().init_asset_loader::<Unpack>();
        let clip: Handle<Clip> = app.world().resource::<AssetServer>().load("sounds/rifle0.ogg");
        for _ in 0..2000 {
            app.update();
            if matches!(app.world().resource::<AssetServer>().load_state(&clip), LoadState::Loaded) {
                break;
            }
            std::thread::sleep(Duration::from_millis(5));
        }
        let packed = AudioSource { bytes: std::fs::read(concat!(env!("CARGO_MANIFEST_DIR"), "/assets/sounds/rifle0.ogg")).unwrap().into() }.decoder();
        let clip = app.world().resource::<Assets<Clip>>().get(&clip).unwrap().decoder();
        assert_eq!((clip.channels(), clip.sample_rate()), (packed.channels(), packed.sample_rate()));
        assert!(clip.eq(packed));
    }
    #[test]
    fn soldiers_take_turns() {
        let mut talk = super::Talk::default();
        assert!(talk.may("contact", 10.));
        // Nobody talks over them, but a cry and a warning are always heard.
        assert!(!talk.may("reload", 11.) && talk.may("death", 11.) && talk.may("frag", 11.1));
        assert!(!talk.may("reload", 14.) && !talk.may("contact", 30.) && talk.may("contact", 35.));
    }
    #[test]
    fn a_fight_can_be_heard() {
        // Gunfire across a street and a grenade at the edge of its danger, against the player's own shot at 0.55.
        assert!(0.75 * super::heard(15., 15.) > 0.3);
        assert!(super::heard(12., 32.) > 0.7);
        // Footsteps give away someone close, not someone far off.
        assert!(super::heard(3., 5.) > 0.6 && super::heard(25., 5.) < 0.17);
    }
}
