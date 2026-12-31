//! The live version, only with `--live-edit` (or `Dustline Live.bat`): whenever a file of the game changes, `live.ps1` builds it again
//! and asks for a refresh here. The game notes where the player is, stops, and the new one carries on from that place. F5 asks for it by hand.
use crate::{game::{Game, Phase, Player}, nav::Nav, story::{Run, Saved, Stage, note_place, save_path}};
use bevy::prelude::*;

/// What the program ends with when it wants to be started again.
const AGAIN: u8 = 5;

pub fn wanted() -> bool {
    static WANTED: std::sync::LazyLock<bool> = std::sync::LazyLock::new(|| std::env::args().any(|a| a == "--live-edit"));
    *WANTED
}

pub struct LivePlugin;
impl Plugin for LivePlugin {
    fn build(&self, app: &mut App) {
        if wanted() {
            app.add_systems(Update, refresh);
        }
    }
}

fn refresh(
    time: Res<Time<Real>>,
    keys: Res<ButtonInput<KeyCode>>,
    phase: Res<State<Phase>>,
    (stage, game, player, run, nav): (Res<Stage>, Res<Game>, Res<Player>, Res<Run>, Res<Nav>),
    mut saved: ResMut<Saved>,
    mut exit: MessageWriter<AppExit>,
    mut wait: Local<f32>,
) {
    *wait -= time.delta_secs();
    let mut asked = keys.just_pressed(KeyCode::F5);
    if *wait <= 0. {
        *wait = 0.5;
        // The script leaves this file when the new program is ready.
        asked |= save_path().is_some_and(|p| std::fs::remove_file(p.with_file_name("refresh")).is_ok());
    }
    if asked {
        if stage.0.is_some() && matches!(phase.get(), Phase::Playing | Phase::Paused) {
            note_place(&stage, &game, &player, run.clone(), &nav, &mut saved);
        }
        exit.write(AppExit::from_code(AGAIN));
    }
}
