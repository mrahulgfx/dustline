//! The menu music. Inside a mission there are only the sounds of the place.
use crate::{game::Phase, settings::Settings};
use bevy::{audio::Volume, prelude::*};

#[derive(Component)]
struct Tune;
pub struct MusicPlugin;
impl Plugin for MusicPlugin {
    fn build(&self, app: &mut App) {
        app.add_systems(Startup, start).add_systems(Update, fade);
    }
}
fn start(mut commands: Commands, assets: Res<AssetServer>) {
    commands.spawn((Tune, AudioPlayer::new(assets.load("sounds/music_menu.ogg")), PlaybackSettings { volume: Volume::Linear(0.), ..PlaybackSettings::LOOP }));
}
fn fade(phase: Res<State<Phase>>, settings: Res<Settings>, time: Res<Time<Real>>, mut tune: Single<&mut AudioSink, With<Tune>>, mut now: Local<f32>) {
    let step = time.delta_secs().min(0.05);
    let was = *now;
    *now = if *phase.get() == Phase::Title { (*now + step / 2.).min(1.) } else { (*now - step / 1.2).max(0.) };
    tune.set_volume(Volume::Linear(*now * settings.music / 100. * settings.gain()));
    if *now == 0. && was > 0. {
        debug!("music stops");
        tune.pause();
    } else if *now > 0. && tune.is_paused() {
        debug!("music goes on");
        tune.play();
    }
}
