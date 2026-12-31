//! The story missions: their data, objectives, alarms, pickups, checkpoints and saved progress.
mod farewell;
pub mod passage;
use crate::{
    fx::{Fx, Loud, Particle},
    menus::{CHECKPOINT, Calm, VIEWS},
    game::{Arms, DRIVE, GUNS, Game, InHand, Phase, Player, RACK, View, DECODE, GRAB, WORK},
    arms::{Act, HEAL},
    nav::Nav,
    machines::{self, Job, Kind, Machine, Unit},
    soldier::{Alert, Guard, Role, Side, Soldier, spawn_soldier},
    places::{elevation, road},
    radio::{Line, Radio, Who},
    world::smoothstep,
};
use bevy::{audio::{PlaybackMode, Volume}, camera::visibility::NoFrustumCulling, light::NotShadowCaster, prelude::*};
use std::{collections::HashSet, f32::consts::{FRAC_PI_4, PI}};

/// What finishes an objective.
#[derive(Clone, Copy, PartialEq)]
pub enum Goal {
    /// Get there.
    Reach,
    /// Look straight at it and press E.
    Spot(Target),
    /// Take something from this guard once they are down.
    Search(u32),
    /// Free whoever is held there.
    Free,
    /// Press E there. A number means at the wreck of that machine.
    Use(u8),
    /// The same, and it cuts the power to the alarm and the cameras.
    Power,
    /// The same, for the cameras alone.
    Cameras,
    /// Leaves a charge with this many seconds on it.
    Charge(f32),
    /// Destroy the machine with this number.
    Wreck(u8),
    /// Get into the jeep.
    Mount,
    /// Bring the jeep there.
    Drive,
    /// Stay close for this many seconds while the helicopter gets ready.
    Hold(f32),
    /// Climb aboard with E.
    Board,
    /// Stay alive for this many seconds, wherever that is best done.
    Last(f32),
    /// Get there with a team of soldiers close behind.
    Evade,
    /// Leave no guard standing within this many metres of it.
    Clear(f32),
    /// The guard with this number has to fall.
    Down(u32),
}
impl Goal {
    /// The last stands: for how long, while everyone left comes for the player.
    pub fn stand(self) -> Option<f32> {
        match self { Goal::Hold(s) | Goal::Last(s) => Some(s), _ => None }
    }
}
/// What there is to look at.
#[derive(Clone, Copy, PartialEq)]
pub enum Target {
    /// Something that stands where the objective is.
    Place,
    /// The guard with this number, counted through the posts first.
    Guard(u32),
    /// The machine with this number.
    Machine(u8),
}
pub struct Task {
    pub text: &'static str,
    /// What the E key does here.
    pub prompt: Option<&'static str>,
    pub at: (f32, f32),
    pub goal: Goal,
}
pub struct Mission {
    pub code: &'static str,
    pub line: &'static str,
    pub brief: &'static str,
    /// Where and when, for the briefing.
    pub facts: &'static [(&'static str, &'static str)],
    /// What came of it, for the page after the mission.
    pub outcome: &'static str,
    /// What is said once so many objectives are done; the last ones over the way out.
    pub talk: &'static [(usize, &'static [Line])],
    /// Seconds for the best rating.
    pub target: f32,
    pub start: (f32, f32),
    /// Guards on posts: x, z and where they face.
    posts: &'static [(f32, f32, f32)],
    pub routes: &'static [&'static [(f32, f32)]],
    /// Guards on platforms: x, z, facing, height.
    /// Marksmen on their platforms, on the side away from the ladder so that whoever climbs up has room.
    towers: &'static [(f32, f32, f32, f32)],
    medkits: &'static [(f32, f32)],
    reinforce: (f32, f32),
    units: &'static [Unit],
    /// Security cameras: x, z and where they face.
    eyes: &'static [(f32, f32, f32)],
    /// Weapon cases: x, z and the gun inside.
    crates: &'static [(f32, f32, usize)],
    /// The road reinforcements arrive on.
    pub carrier: &'static str,
    side: Side,
    /// Who is brought along, and where they wait or start.
    friend: Option<(Who, (f32, f32))>,
    /// With which objective they come along, if nobody has to free them first.
    joins: usize,
    /// Who fights beside the player, where they wait, and with which objective they join.
    pub ally: Option<(Who, (f32, f32), usize)>,
    /// One of the two waits somewhere: who, from which objective, where, which way they face, and until which objective.
    pub stay: Option<(Who, usize, (f32, f32), f32, usize)>,
    /// From this number on the guards on posts are Horizon Guard.
    elite: usize,
    /// The first guard is General Soren.
    boss: bool,
    /// People who only stand there: who, where, facing, and from which objective.
    extras: &'static [(Who, (f32, f32), f32, usize)],
    /// More soldiers turn up with this objective: which, where, and how many.
    ambush: &'static [(usize, (f32, f32), u32)],
    pub tasks: &'static [Task],
}
impl Mission {
    /// The first objective with something to see at it.
    pub fn sight(&self) -> &Task {
        self.tasks.iter().find(|t| t.goal != Goal::Reach).unwrap()
    }
    /// The first `Use` here is done.
    fn used(&self, run: &Run) -> bool {
        self.tasks.iter().position(|t| t.goal == Goal::Use(0)).is_some_and(|i| run.task > i)
    }
    /// Whether this is who the player brings along.
    pub fn leads(&self, who: Who) -> bool {
        self.friend.is_some_and(|f| f.0 == who)
    }
    /// Where this person has to wait during this objective.
    pub fn waits(&self, who: Who, task: usize) -> Option<(Who, usize, (f32, f32), f32, usize)> {
        self.stay.filter(|s| s.0 == who && (s.1..s.4).contains(&task))
    }
    /// Everywhere people and things are put.
    pub fn places(&self) -> impl Iterator<Item = (f32, f32)> {
        let turned = self.posts.iter().chain(self.eyes).map(|(x, z, _)| (*x, *z));
        let still = self.units.iter().filter(|u| !matches!(u.job, Job::Drive { .. })).map(|u| u.at);
        turned.chain(still).chain(self.routes.iter().flat_map(|r| r.iter().copied())).chain(self.medkits.iter().copied()).chain(self.crates.iter().map(|(x, z, _)| (*x, *z))).chain([self.reinforce]).chain(self.friend.map(|f| f.1)).chain(self.ally.map(|a| a.1)).chain(self.stay.map(|s| s.2)).chain(self.extras.iter().map(|e| e.1).filter(|q| Vec2::from(*q).distance(crate::places::GRAVES) > 20.)).chain(self.ambush.iter().map(|a| a.1))
    }
}
impl Task {
    pub fn radius(&self) -> f32 {
        match self.goal {
            Goal::Hold(_) => 17.,
            Goal::Board => 6.5,
            Goal::Drive => 9.,
            Goal::Charge(_) => 5.2,
            Goal::Wreck(_) => 4.8,
            Goal::Mount => 3.4,
            Goal::Last(_) | Goal::Down(_) => 999.,
            Goal::Clear(_) => 12.,
            Goal::Reach | Goal::Evade => 5.5,
            Goal::Spot(_) => 45.,
            _ => 2.8,
        }
    }
}
const fn parked(kind: Kind, tag: u8, x: f32, z: f32, yaw: f32) -> Unit {
    Unit { kind, tag, at: (x, z), yaw, job: Job::Parked, from: 0 }
}
const fn traffic(kind: Kind, tag: u8, road: &'static str, start: f32, from: usize) -> Unit {
    Unit { kind, tag, at: (0., 0.), yaw: 0., job: Job::Drive { road, start, around: true }, from }
}
const fn gunship(tag: u8, x: f32, z: f32, from: usize) -> Unit {
    Unit { kind: Kind::Heli, tag, at: (x, z), yaw: 0., job: Job::Hunt, from }
}
const fn lift(x: f32, z: f32, from: usize) -> Unit {
    Unit { kind: Kind::Heli, tag: 0, at: (x, z), yaw: 0., job: Job::Lift { flies: true }, from }
}
const fn task(text: &'static str, prompt: &'static str, x: f32, z: f32, goal: Goal) -> Task {
    Task { text, prompt: Some(prompt), at: (x, z), goal }
}
const fn reach(text: &'static str, x: f32, z: f32, goal: Goal) -> Task {
    Task { text, prompt: None, at: (x, z), goal }
}
const PLANT: &str = "PRESS E TO PLANT THE CHARGE";
const ABOARD: &str = "PRESS E TO CLIMB ABOARD";
/// How many missions there are so far.
pub const COUNT: usize = 12;
pub const MISSIONS: [Mission; COUNT] = [
    Mission {
        code: "OUTPOST 07",
        line: "Stealth and reconnaissance",
        brief: "Satellite imagery has identified coalition equipment inside an abandoned border checkpoint occupied by the Saltmen.\n\nKestrel is deployed outside the perimeter before sunrise.",
        facts: &[("LOCATION", "Southern Karsovia"), ("LOCAL TIME", "05:40"), ("ENVIRONMENT", "Desert military checkpoint")],
        outcome: "The manifest reveals that the missing aircraft was transporting a classified device designated HORIZON-01.\n\nSeveral containers bear Directorate Seven identification numbers.\n\nAn intercepted radio transmission identifies a second facility in the salt flats.",
        talk: &[
            (0, &[
                (Who::Tanya, "You're approaching the outer perimeter. Four patrols, two cameras. Take your time."),
            ]),
            (7, &[
                (Who::Kestrel, "These containers are ours."),
                (Who::Tanya, "That's impossible. According to the records, they were destroyed six months ago."),
                (Who::David, "Well, somebody forgot to tell the containers."),
            ]),
        ],
        target: 780.,
        start: (0., 103.),
        posts: &[(3., 68., 0.), (-6., 34., 0.), (6., 33., 0.2), (46., -8., 0.6), (-11.5, 11., 0.), (16., 15., 0.), (9., -10., 0.4), (1., -19., 0.), (17., -16., -1.4), (-12., 20., 1.6)],
        routes: &[
            &[(-2., 58.), (-2., 80.)],
            &[(-20., 40.), (22., 40.), (40., 22.), (40., -26.), (40., 22.), (22., 40.)],
            &[(40., -21.), (49., -21.), (49., -3.), (40., -3.)],
            &[(0., -14.), (0., 24.)],
            &[(-24., -6.), (-24., 16.)],
        ],
        towers: &[(9.7, 36., 0., 7.5456), (38.7, -38., 0.8, 8.0733), (-37.3, -31., -0.9, 6.9841)],
        medkits: &[(-3., 63.), (39., -16.), (-17.5, 7.), (19., -19.)],
        reinforce: (-13., -12.),
        units: &[
            Unit { kind: Kind::Heli, tag: 0, at: (13., -5.), yaw: -PI / 2., job: Job::Lift { flies: false }, from: 0 },
            parked(Kind::Truck, 1, 4., -5., 2.6),
            traffic(Kind::Truck, 0, "ring", 0.1, 0),
            traffic(Kind::Jeep, 0, "ring", 0.6, 0),
        ],
        eyes: &[(-4., 64., 0.4), (6.5, 45., 0.), (41., -17., 0.9), (-20., 12., -0.9), (3., 12., 0.3), (8., -12., -0.6)],
        crates: &[(-8., 88., 3), (43., -18., 4), (13., 42., 5)],
        carrier: "gate_west",
        side: Side::Raiders,
        friend: None,
        ally: None,
        ambush: &[],
        tasks: &[
            reach("REACH THE OBSERVATION POINT", 3., 90., Goal::Reach),
            reach("INFILTRATE OUTPOST 07", -2., 75., Goal::Reach),
            task("DISABLE THE SECURITY CAMERAS", "PRESS E TO SHUT DOWN THE CAMERAS", 1., 66., Goal::Cameras),
            task("CUT THE ALARM POWER", "PRESS E TO CUT THE POWER", 44., -12., Goal::Power),
            reach("LOCATE THE COMMUNICATIONS BUILDING", -17.6, 2.2, Goal::Reach),
            task("RECOVER THE AIRCRAFT'S CARGO MANIFEST", "PRESS E TO TAKE THE MANIFEST", -17.6, 2.2, Goal::Use(0)),
            task("PHOTOGRAPH THE UNIDENTIFIED MILITARY EQUIPMENT", "PRESS E TO TAKE THE PHOTOGRAPH", 6., -10., Goal::Spot(Target::Place)),
            task("DESTROY THE FUEL TRUCK", PLANT, 4., -5., Goal::Wreck(1)),
            reach("REACH THE EXTRACTION POINT", 13., -5., Goal::Hold(50.)),
            task("BOARD THE HELICOPTER", ABOARD, 13., -5., Goal::Board),
        ],
        ..PLAIN
    },
    Mission {
        code: "SALT FLATS RELAY",
        line: "Long-range reconnaissance and sabotage",
        brief: "An intercepted radio transmission identifies a second facility in the salt flats.",
        facts: &[("LOCATION", "Eastern salt desert"), ("LOCAL TIME", "12:15"), ("ENVIRONMENT", "Radio towers, tents and open terrain")],
        outcome: "Tanya discovers that someone has been transmitting classified coalition movements to the Saltmen.\n\nOne recording contains the voice of a surviving helicopter pilot. It is Noah Reed.\n\nThe transmission places Noah inside a nearby stone quarry.",
        talk: &[
            (7, &[
                (Who::David, "You have a remarkable talent for turning simple assignments into international incidents."),
            ]),
            (9, &[
                (Who::Kestrel, "He's alive. We're bringing him home."),
                (Who::Hale, "Your priority is the equipment, Captain."),
                (Who::Kestrel, "Then let's hope they're keeping them together."),
            ]),
        ],
        target: 960.,
        start: (-78., 4.),
        posts: &[(68., -45., 0.), (85., -54., PI), (59., -61., 0.7), (82., -70., 3.), (72., -41., -0.5), (64., -68., 1.1), (77., -48., -1.8), (60., -51., 0.3), (-57., -2., -1.2), (-30., -6., -0.4), (-2., -86., -1.6), (36., -58., -1.9), (28., -36., -1.2), (22., -84., 1.2)],
        routes: &[&[(54., -72.), (88., -65.), (89., -47.), (62., -47.)], &[(91., -76.), (66., -80.)], &[(57., -55.), (73., -44.)], &[(86., -51.), (86., -72.)], &[(-40., -22.), (-40., 2.), (-18., 4.), (-18., -26.)], &[(-8., -66.), (20., -70.), (22., -96.), (-6., -96.)], &[(34., -42.), (56., -64.)]],
        towers: &[],
        medkits: &[(55., -65.), (82., -69.), (-30., -14.), (8., -86.)],
        reinforce: (93., -69.),
        units: &[traffic(Kind::Truck, 1, "supply", 0.35, 0), parked(Kind::Jeep, 2, 58., -80., 0.4), lift(38., -76., 7), traffic(Kind::Jeep, 0, "ring", 0.2, 0)],
        eyes: &[(63., -58., -0.8), (79., -51., 0.3), (88., -66., 1.4), (70., -74., 3.0)],
        crates: &[(47., -84., 4), (80., -66., 3), (8., -82., 5)],
        carrier: "salt",
        side: Side::Raiders,
        friend: None,
        ally: None,
        ambush: &[],
        tasks: &[
            reach("CROSS THE EXPOSED SALT FLATS", 34., -42., Goal::Reach),
            reach("LOCATE THE ENEMY RELAY STATION", 57., -55., Goal::Reach),
            task("IDENTIFY THE COMMUNICATIONS OFFICER", "PRESS E TO IDENTIFY THE OFFICER", 77., -48., Goal::Spot(Target::Guard(6))),
            task("RECOVER HIS ACCESS CARD", "PRESS E TO TAKE THE ACCESS CARD", 77., -48., Goal::Search(6)),
            task("ACCESS THE TRANSMISSION ARCHIVE", "PRESS E TO ACCESS THE ARCHIVE", 84., -61., Goal::Use(0)),
            task("DISABLE THE RELAY'S BACKUP POWER", "PRESS E TO CUT THE POWER", 75., -56., Goal::Power),
            reach("STOP THE SUPPLY TRUCK", 62., -40., Goal::Wreck(1)),
            reach("ESCAPE BEFORE REINFORCEMENTS ARRIVE", 38., -76., Goal::Hold(45.)),
            task("BOARD THE HELICOPTER", ABOARD, 38., -76., Goal::Board),
        ],
        ..PLAIN
    },
    Mission {
        code: "THE QUARRY",
        line: "Prisoner rescue and combat",
        brief: "One recording contains the voice of a surviving helicopter pilot. It is Noah Reed.\n\nThe transmission places Noah inside a nearby stone quarry.",
        facts: &[("LOCATION", "Blackstone Quarry"), ("LOCAL TIME", "16:45"), ("ENVIRONMENT", "Terraced quarry")],
        outcome: "Noah reveals that the aircraft was forced to land following an emergency instruction from a recognised coalition command channel. The attackers knew exactly what it was carrying.\n\nHe also reveals that Dr. Elena Markovic survived and was transported to the coast.",
        talk: &[
            (9, &[
                (Who::David, "You look terrible, Lieutenant."),
                (Who::Noah, "You should see the accommodation."),
                (Who::Tanya, "Kestrel, the emergency order came from inside Directorate Seven."),
            ]),
        ],
        target: 990.,
        start: (78., -22.),
        posts: &[(-87., 19., 0.), (-66., 12., PI), (-94., 4., 0.7), (-70., 1., 3.), (-81., 27., -0.5), (-75., 15., -1.6), (-93., 18., 0.9), (-83., 4., 0.), (-65., 20., 2.4), (20., 24., 1.3), (36., 28., 1.6), (38., 9., 1.6), (15., 16., 1.6), (50., 32., 1.2), (8., 52., 0.9)],
        routes: &[&[(-101., 23.), (-68., 24.), (-68., 2.), (-99., 2.)], &[(-60., 7.), (-91., 8.)], &[(-89., 18.), (-89., 6.)], &[(-74., 17.), (-74., 4.)], &[(-98., 30.), (-72., 29.)], &[(24., 16.), (24., 44.), (54., 46.), (54., 20.)], &[(-12., 17.), (-46., 13.)], &[(-8., 56.), (14., 72.)]],
        towers: &[],
        medkits: &[(-96., 13.), (-68., 20.), (32., 30.), (36., 2.)],
        reinforce: (-60., 1.),
        units: &[parked(Kind::Jeep, 2, -80., 31., 1.6), traffic(Kind::Truck, 0, "ring", 0.75, 0), lift(-2., 66., 7)],
        eyes: &[(-99., 26., 0.9), (-86., 21., 0.2), (-72., 6., -1.2), (-66., 27., -0.7)],
        crates: &[(66., -14., 3), (-95., 11., 4), (36., 8., 5), (38.5, 10., 6)],
        carrier: "quarry",
        side: Side::Raiders,
        friend: Some((Who::Noah, (-76., 10.))),
        ally: None,
        ambush: &[],
        tasks: &[
            reach("ENTER THE QUARRY THROUGH THE MAINTENANCE ROUTE", -20., 16., Goal::Reach),
            reach("LOCATE THE DETENTION COMPOUND", -66., 16., Goal::Reach),
            task("DISABLE THE ALARM NETWORK", "PRESS E TO DISABLE THE ALARM", -91., 18., Goal::Power),
            task("RESCUE LIEUTENANT REED", "PRESS E TO FREE THE PILOT", -78.4, 10., Goal::Free),
            task("RECOVER THE AIRCRAFT'S FLIGHT RECORDER", "PRESS E TO TAKE THE FLIGHT RECORDER", -94., 9., Goal::Use(0)),
            task("GET REED TO THE JEEP", DRIVE, -80., 31., Goal::Mount),
            reach("ESCORT REED TO THE UPPER TERRACE", -14., 80., Goal::Drive),
            reach("DEFEND THE EXTRACTION ZONE", -2., 66., Goal::Hold(50.)),
            task("ESCAPE ABOARD DAVID'S HELICOPTER", ABOARD, -2., 66., Goal::Board),
        ],
        ..PLAIN
    },
    Mission {
        code: "PUMP STATION NINE",
        line: "Night infiltration",
        brief: "The aircraft was forced to land following an emergency instruction from a recognised coalition command channel. The attackers knew exactly what it was carrying.\n\nDr. Elena Markovic survived and was transported to the coast.",
        facts: &[("LOCATION", "Western industrial coastline"), ("LOCAL TIME", "23:20"), ("ENVIRONMENT", "Industrial pumps, containers and coastal facilities")],
        outcome: "Kestrel discovers that the Saltmen are receiving orders from professional soldiers belonging to Black Meridian.\n\nThe Horizon equipment is being moved through a mountain border crossing called Northgate.",
        talk: &[
            (8, &[
                (Who::Soren, "Power belongs to whoever controls what the world believes."),
            ]),
            (13, &[
                (Who::Soren, "The desert operation has served its purpose. Move everything north. Leave nothing behind."),
            ]),
        ],
        target: 1040.,
        start: (6., 62.),
        posts: &[(75., 24., 0.), (90., 30., PI), (68., 39., 0.7), (85., 48., 3.), (76., 12., -0.5), (96., 23., -1.2), (69., 29., 1.3), (83., 42., -0.7), (97., 41., 2.2), (58., 17., -1.4), (66., -7., -1.2), (74., 71., -1.6), (108., 18., 1.6), (124., 8., 1.6), (57., 40., -1.6)],
        routes: &[&[(63., 22.), (96., 22.), (96., 43.), (64., 43.)], &[(100., 34.), (70., 32.)], &[(80., 18.), (95., 18.)], &[(66., 46.), (92., 46.)], &[(102., 26.), (102., 44.)], &[(40., 60.), (54., 34.)], &[(64., 8.), (98., 8.)], &[(114., 6.), (140., 6.)]],
        towers: &[],
        medkits: &[(66., 46.), (91., 16.), (72., 76.), (138., 6.)],
        reinforce: (100., 49.),
        units: &[traffic(Kind::Truck, 0, "supply", 0.6, 0), traffic(Kind::Jeep, 0, "ring", 0.4, 0), gunship(3, 84., 34., 10), lift(100., 50., 11)],
        eyes: &[(93., 42., 3.7), (72., 26., 0.6), (88., 28., 0.2), (66., 34., 1.2), (92., 18., -0.5)],
        crates: &[(16., 60., 3), (72., 47., 4), (72., 72., 5)],
        carrier: "pump",
        side: Side::Raiders,
        friend: None,
        ally: None,
        ambush: &[],
        tasks: &[
            reach("REACH THE PUMPING STATION PERIMETER", 46., 52., Goal::Reach),
            task("CUT POWER TO THE CAMERAS", "PRESS E TO CUT THE CAMERAS", 70., 20., Goal::Cameras),
            task("SHUT DOWN THE TRANSFER LINE", "PRESS E TO SHUT DOWN THE LINE", 78., 22., Goal::Power),
            reach("ENTER THE ADMINISTRATION BUILDING", 70., 71., Goal::Reach),
            task("LOCATE THE SHIPPING RECORDS", "PRESS E TO READ THE RECORDS", 79., 74., Goal::Use(0)),
            task("IDENTIFY THE HORIZON TRANSPORT CONTAINER", "PRESS E TO IDENTIFY THE CONTAINER", 80., 58., Goal::Spot(Target::Place)),
            task("RECOVER THE TRANSPORT SCHEDULE", "PRESS E TO TAKE THE SCHEDULE", 80., 58., Goal::Use(0)),
            task("LOCATE EVIDENCE OF BLACK MERIDIAN", "PRESS E TO PLAY THE RECORDING", 90., 33., Goal::Use(0)),
            task("SET A CHARGE ON THE FIRST TANK", PLANT, 79.5, 28., Goal::Charge(40.)),
            task("SET A CHARGE ON THE SECOND TANK", PLANT, 78., 40., Goal::Charge(12.)),
            reach("BRING DOWN THE GUNSHIP", 84., 34., Goal::Wreck(3)),
            reach("ESCAPE THROUGH THE MAINTENANCE DOCKS", 100., 50., Goal::Hold(45.)),
            task("BOARD THE HELICOPTER", ABOARD, 100., 50., Goal::Board),
        ],
        ..PLAIN
    },
    Mission {
        code: "NORTHGATE",
        line: "Convoy interception",
        brief: "Black Meridian is transporting classified Horizon equipment across the northern border. Intercept the convoy before it leaves Karsovian territory and recover the transport case.",
        facts: &[("LOCATION", "Northern Karsovia"), ("LOCAL TIME", "06:10"), ("TEMPERATURE", "-14°C"), ("WEATHER", "Light snowfall")],
        outcome: "The recovered case is empty.\n\nInside lies a photograph of Adrian's former squad, taken five years earlier.\n\nWritten on the back are two words.\n\nASK HALE.",
        talk: &[
            (9, &[
                (Who::Noah, "Next time you request an extraction, try somewhere without half an army waiting for us."),
            ]),
            (11, &[
                (Who::David, "Where did you get that?"),
                (Who::Kestrel, "Apparently, someone wants us to remember."),
                (Who::David, "There are things about that night you were never told."),
            ]),
        ],
        target: 1120.,
        start: (-8., 94.),
        posts: &[(-7., -100., 0.), (13., -105., PI), (-17., -108., 0.7), (4., -119., 3.), (21., -98., -0.5), (-4., -115., 1.2), (15., -118., -2.1), (-19., -96., 0.4), (1., -95., 0.), (-6., 11., 0.), (9., 11., 0.), (4., -37., 0.), (15., -23., 0.4), (-4., -29., -0.3), (22., -83., 0.), (-19., -88., 0.5)],
        routes: &[&[(-24., -98.), (24., -98.), (24., -116.), (-24., -116.)], &[(-6., -90.), (8., -117.)], &[(-16., -102.), (-16., -120.)], &[(16., -102.), (16., -120.)], &[(-2., -124.), (14., -124.)], &[(0., 30.), (4., 0.)], &[(12., -38.), (11., -14.), (-1., -14.)], &[(5., -50.), (2., -76.)]],
        towers: &[(-9.3, -103., 0., 8.9), (10.3, -103., 0., 8.9)],
        medkits: &[(-23., -111.), (17., -95.), (-8., 20.), (14., -28.)],
        reinforce: (25., -119.),
        units: &[parked(Kind::Jeep, 2, 12., -94., 0.), traffic(Kind::Truck, 1, "escape", 0., 5), gunship(3, 0., -104., 8), lift(-36., -118., 9)],
        eyes: &[(-6., -96., 0.), (6., -102., 0.6), (-14., -112., 1.6), (10., -121., 2.6), (0., -128., 3.1)],
        crates: &[(-12., 24., 4), (18., -112., 3), (14., -25., 5), (-9.5, 24., 7)],
        carrier: "north",
        side: Side::Arctic,
        friend: None,
        ally: None,
        ambush: &[],
        tasks: &[
            reach("APPROACH THE BORDER CROSSING", 5., -76., Goal::Reach),
            task("DROP THE BORDER GATE", "PRESS E TO DROP THE GATE", 0., -99., Goal::Power),
            task("LOCATE THE CONVOY COMMANDER", "PRESS E TO IDENTIFY THE COMMANDER", -4., -115., Goal::Spot(Target::Guard(5))),
            task("DESTROY THE LEAD TRUCK", PLANT, 3.5, -111., Goal::Charge(7.)),
            task("DESTROY THE LAST TRUCK", PLANT, 5.4, -134., Goal::Charge(7.)),
            task("IDENTIFY THE VEHICLE CARRYING HORIZON", "PRESS E TO IDENTIFY THE VEHICLE", 3., -96., Goal::Spot(Target::Machine(1))),
            reach("CATCH THE TRUCK THAT BROKE AWAY", 3., -96., Goal::Wreck(1)),
            task("RECOVER THE CLASSIFIED TRANSPORT CASE", "PRESS E TO TAKE THE CASE", 3., -96., Goal::Use(1)),
            reach("BRING DOWN THE GUNSHIP", 0., -104., Goal::Wreck(3)),
            reach("SURVIVE THE ENEMY COUNTERATTACK", -36., -118., Goal::Hold(55.)),
            task("WITHDRAW THROUGH THE FOREST", ABOARD, -36., -118., Goal::Board),
        ],
        ..PLAIN
    },
    Mission {
        code: "BLACK ICE",
        line: "Close-quarters stealth and investigation",
        brief: "Dr. Elena Markovic helped develop Horizon. She was travelling aboard the aircraft that disappeared. Her testimony is essential to uncovering the conspiracy.\n\nLocate the abandoned research station and find her.",
        facts: &[("LOCATION", "Abandoned mountain research installation"), ("LOCAL TIME", "19:40"), ("ENVIRONMENT", "Underground laboratories and bunkers"), ("WEATHER", "Snowstorm")],
        outcome: "Elena reveals that Horizon was originally developed to coordinate emergency military communications. Five years ago, Adrian's squad discovered evidence of its illegal testing and was deliberately abandoned.\n\nDavid received an evacuation order directing him away from Adrian's position. He ignored it and returned.\n\nThe order was signed by Colonel Hale.",
        talk: &[
            (8, &[
                (Who::Hale, "Hand over the scientist, Captain. That is a direct order."),
                (Who::Kestrel, "I'd like to hear what she has to say first."),
                (Who::Hale, "Then you've made your decision."),
                (Who::Tanya, "Adrian, get away from the landing zone. That helicopter isn't here to extract you."),
            ]),
        ],
        target: 1100.,
        start: (-16., 112.),
        posts: &[(-4., 47., 0.), (15., 17., 0.3), (-13., 14., -0.2), (18., -11., 0.5), (-16., -26., 0.2), (3., -37., 0.), (-3.5, -84., 0.), (4., -99., 0.), (-17., -82., 1.6), (-27.5, -80., 1.2), (10.5, -76., -1.6), (27., -86., -1.2), (22., -100., -1.6), (-10.5, -99., -1.6), (-20., -96., 0.8)],
        routes: &[&[(-9., 88.), (8., 68.)], &[(-8., 30.), (4., 22.), (4., 2.), (-9., 10.)], &[(8., -8.), (-6., -30.), (6., -30.)], &[(0., -76.), (3.5, -84.), (3.5, -96.), (0., -103.)], &[(-11., -80.), (-15., -88.), (-27., -88.), (-23., -80.)], &[(10.5, -84.), (16., -86.), (22., -86.), (22., -76.)]],
        towers: &[],
        medkits: &[(-29.5, -90.), (10.5, -86.5), (-19., 17.), (28.5, -106.)],
        reinforce: (-2., 24.),
        units: &[],
        eyes: &[(-7., 24., 0.3), (10., -12., 0.4), (-8., -40., 0.2)],
        crates: &[(-20., 40., 4), (27.5, -76., 3), (-27., -98., 5), (27.5, -73.5, 6)],
        carrier: "track",
        side: Side::Arctic,
        friend: Some((Who::Elena, (-27., -106.))),
        ally: None,
        ambush: &[(6, (0., -24.), 4)],
        tasks: &[
            reach("LOCATE THE ABANDONED RESEARCH STATION", 2., 12., Goal::Reach),
            task("RESTORE EMERGENCY POWER", "PRESS E TO START THE GENERATOR", 21., -13.6, Goal::Use(0)),
            reach("ENTER THE UNDERGROUND LABORATORY", 0., -75., Goal::Reach),
            task("SEARCH THE MEDICAL WING", "PRESS E TO SEARCH THE RECORDS", -26.5, -83., Goal::Use(0)),
            task("LOCATE DR. MARKOVIC", "PRESS E TO FREE DR. MARKOVIC", -27.4, -104., Goal::Free),
            task("RECOVER THE HORIZON DEVELOPMENT RECORDS", "PRESS E TO TAKE THE RECORDS", 26., -103.2, Goal::Use(0)),
            reach("ESCORT ELENA TO THE SURFACE", 0., -36., Goal::Reach),
            reach("SURVIVE THE EVACUATION", 0., 38., Goal::Hold(55.)),
        ],
        ..PLAIN
    },
    Mission {
        code: "FRIENDLY FIRE",
        line: "Survival, pursuit and escape",
        brief: "Hale officially declares Kestrel, David and Tanya rogue operatives responsible for stealing classified military equipment.\n\nTheir identities and photographs appear across coalition military channels. For the first time, coalition soldiers become hostile.",
        facts: &[("LOCATION", "Mountain evacuation corridor"), ("LOCAL TIME", "20:05"), ("ENVIRONMENT", "Damaged roads and forest valleys"), ("WEATHER", "Snowstorm")],
        outcome: "Tanya disconnects from headquarters and disappears from the radio.\n\nThere is someone in Karsovia who can help. Her name is Farah Nasser.",
        talk: &[
            (9, &[
                (Who::Tanya, "If you're hearing this, they've found me."),
                (Who::Tanya, "There's someone in Karsovia who can help you. Her name is Farah Nasser."),
                (Who::Tanya, "And Adrian… don't come looking for me until you've got Elena somewhere safe."),
            ]),
        ],
        target: 1000.,
        start: (20., 100.),
        posts: &[(6., 74., 0.6), (-6., 60., 0.3), (11., 50., 0.), (2., 24., 0.), (-5., 3., 0.2), (4., -8., 0.), (1.6, -48.5, 0.), (-6., -82., 0.), (7., -91., 0.3), (-10., -96., 0.4), (-57., -94., 1.5), (-61., -103., 1.5), (-99., -108., 1.5), (-107., -115., 1.5)],
        routes: &[&[(-5., 66.), (8., 46.)], &[(5., 22.), (5., 4.), (-4., -4.)], &[(-2., -80.), (1., -96.), (-10., -92.)]],
        towers: &[],
        medkits: &[(28., 103.), (17., 29.), (2.2, -59.), (2., -106.)],
        reinforce: (0., -9.),
        units: &[gunship(3, 10., 78., 0), parked(Kind::Jeep, 2, 4., -98., -1.45), gunship(4, -70., -102., 8)],
        eyes: &[],
        crates: &[(12., 95., 2), (10., 36., 4), (-11., -88., 3), (12.5, 36., 7)],
        carrier: "evac",
        side: Side::Seven,
        friend: Some((Who::Elena, (20., 97.))),
        ally: Some((Who::David, (13., 31.), 3)),
        ambush: &[(5, (0., -14.), 5)],
        tasks: &[
            reach("SURVIVE THE COMPROMISED EXTRACTION", 20., 100., Goal::Last(45.)),
            reach("PROTECT DR. MARKOVIC", -2., 56., Goal::Reach),
            reach("REGROUP WITH DAVID", 13., 31., Goal::Reach),
            reach("REACH THE ABANDONED RAILWAY TUNNEL", 0., -20., Goal::Reach),
            task("RECOVER EMERGENCY SUPPLIES", "PRESS E TO TAKE THE SUPPLIES", 1.8, -43.2, Goal::Use(0)),
            reach("EVADE DIRECTORATE SEVEN'S PURSUIT TEAM", -2., -88., Goal::Evade),
            task("ESTABLISH INDEPENDENT COMMUNICATIONS", "PRESS E TO START THE TRANSMITTER", -7.6, -101.8, Goal::Use(0)),
            task("REACH THE JEEP", DRIVE, 4., -98., Goal::Mount),
            reach("ESCAPE THE MOUNTAIN REGION", -112., -111., Goal::Drive),
        ],
        ..PLAIN
    },
    Mission {
        code: "THE SILENT CITY",
        line: "Urban infiltration and investigation",
        brief: "Tanya has disappeared from the radio. Farah Nasser leads the Karsovian Resistance and knows the territory better than anyone in Directorate Seven.\n\nBring Elena through the occupied capital and find her.",
        facts: &[("LOCATION", "Darwan, Karsovian capital"), ("LOCAL TIME", "01:30"), ("ENVIRONMENT", "Abandoned streets and residential buildings")],
        outcome: "Farah reveals that Black Meridian has been manufacturing confrontations between neighbouring countries. Soren intends to create a fabricated international incident using Horizon.\n\nHale believes he can control the resulting crisis. Soren intends to make it permanent.",
        talk: &[
            (3, &[
                (Who::Farah, "Your people call this a covert operation. We call it Tuesday."),
                (Who::Kestrel, "I'm here to stop it."),
                (Who::Farah, "Then start by listening."),
            ]),
        ],
        target: 1000.,
        start: (-34., 110.),
        posts: &[(-2.5, 69.5, 0.), (3., 56., 0.4), (-8.5, 55., 0.2), (22., 61., -1.), (-28., 58.5, 0.3), (9.5, 30., -1.5), (1.5, 6., 0.), (-5., -9., 0.3), (7.5, -28., -1.5), (18., -36., -1.5), (33., -38., -1.), (-22., -36., -0.4), (-34., -74., 0.), (-38., -96., 0.), (-28., -89., 0.6), (4., -70., 0.3), (22., -91.5, -1.5)],
        routes: &[&[(-25., 82.), (-25., 63.), (-10., 62.)], &[(3., 40.), (3., 14.), (-3., 14.), (-3., 40.)], &[(-30., 47.), (-9., 5.), (-52., 5.)], &[(27., -29.), (46., -28.5), (32., -18.)], &[(-3., -30.), (-3., -56.), (4., -56.)], &[(-42., -106.), (-42., -80.), (-34., -84.)], &[(12., -65.), (50., -66.)]],
        towers: &[],
        medkits: &[(-46., 108.), (46., 32.), (-24., 30.), (48., -34.), (-37., -39.), (54., -72.)],
        reinforce: (0., 2.),
        units: &[traffic(Kind::Jeep, 0, "ring", 0.3, 0), parked(Kind::Truck, 1, -34., -92., 0.3)],
        eyes: &[(-5., 72.5, 0.4), (12.2, -28., -1.4), (-31., -78., 0.)],
        crates: &[(-52., 88., 2), (44., 42., 5), (-34., 30., 3), (-16., -42., 4), (-49.5, 88., 7)],
        carrier: "north",
        side: Side::Meridian,
        friend: Some((Who::Elena, (-36., 111.))),
        ambush: &[(6, (8., -52.), 5), (7, (-34., -70.), 4)],
        stay: Some((Who::Elena, 4, (-23., 24.6), -1.57, 99)),
        extras: &[(Who::Fighter, (36., 28.6), -1.6, 0), (Who::Farah, (-28., 21.6), -1.2, 0), (Who::Fighter, (39., -100.), -1.2, 0), (Who::Fighter, (46., -101.), -0.8, 0)],
        tasks: &[
            reach("ENTER THE OCCUPIED DISTRICT", -8., 61., Goal::Reach),
            reach("MEET FARAH'S RESISTANCE CONTACT", 33., 29.5, Goal::Reach),
            reach("LOCATE THE UNDERGROUND SAFEHOUSE", -34., 20., Goal::Reach),
            task("DELIVER ELENA TO SAFETY", "PRESS E TO LEAVE ELENA WITH FARAH", -27., 22.2, Goal::Use(0)),
            task("SEARCH THE ABANDONED INTELLIGENCE OFFICE", "PRESS E TO SEARCH THE DESK", 40., -18.4, Goal::Use(0)),
            task("RECOVER TANYA'S DETENTION RECORDS", "PRESS E TO TAKE THE RECORDS", 46.4, -41.8, Goal::Use(0)),
            task("IDENTIFY THE TRANSPORT VEHICLE", "PRESS E TO IDENTIFY THE VEHICLE", -34., -92., Goal::Spot(Target::Machine(1))),
            reach("REACH THE RESISTANCE EVACUATION POINT", 38., -96., Goal::Reach),
        ],
        ..PLAIN
    },
    Mission {
        code: "NO MAN LEFT BEHIND",
        line: "Rescue, coordinated infiltration and escape",
        brief: "The records name a Meridian detention facility. Tanya is held in its underground cells.\n\nDavid goes in by another way. Get to Tanya, find him, and get out before the facility is sealed.",
        facts: &[("LOCATION", "Meridian detention facility"), ("LOCAL TIME", "03:45"), ("ENVIRONMENT", "High-security prison and underground cells")],
        outcome: "Tanya has discovered the location of Horizon's final assembly facility.\n\nDavid remained behind to keep the emergency passage open. His radio has fallen silent.",
        talk: &[
            (8, &[
                (Who::Kestrel, "David, move! We're through!"),
                (Who::David, "The door closes the second I let go."),
                (Who::Kestrel, "Then we'll find another way."),
                (Who::David, "You've spent five years trying to save a squad that's already gone. Don't lose another one tonight."),
                (Who::Kestrel, "David…"),
                (Who::David, "Get them home, brother."),
            ]),
        ],
        target: 1000.,
        start: (14., 116.),
        posts: &[(-3., 63., 0.), (3., 54., 0.2), (-18., 30., 0.3), (12., 18., 0.), (-25., 5., 1.5), (3., -4., 0.), (-6., -31., 0.3), (5., -37., 0.), (-2.5, -78., 0.), (3., -89., 0.), (-9., -86., 1.4), (12., -82., -1.4), (24., -80., -1.), (-3., -100., 0.), (3., -114., 0.), (-9., -106., 1.5), (-21., -104., 1.2), (11., -105., -1.4)],
        routes: &[&[(8., 92.), (-6., 74.), (12., 64.)], &[(-20., 48.), (20., 48.), (20., 28.)], &[(-14., 22.), (-14., -12.), (12., -14.), (12., 2.)], &[(0., -50.), (0., -70.)], &[(10., -88.), (26., -88.), (26., -82.)], &[(0., -95.), (3., -106.), (-3., -112.)]],
        towers: &[(-42., 54., 0.6, 12.49), (42., 54., -0.6, 12.49), (42., -29., -2.4, 12.49)],
        medkits: &[(24., 92.), (-36., 8.), (22., 14.), (-16., -89.), (29., -107.), (-28., -99.)],
        reinforce: (0., 50.),
        units: &[parked(Kind::Truck, 0, -10., 52., 1.57), parked(Kind::Jeep, 2, -108., -88., 3.)],
        eyes: &[(-6.4, 60.5, 0.2), (15., -10., -0.4), (-4., -74., 0.4), (4.6, -97., -0.4)],
        crates: &[(22., 100., 4), (-34., -14., 2), (28., -74.5, 3), (-20.5, -99., 5), (25.5, -74.5, 6)],
        carrier: "gate",
        side: Side::Meridian,
        friend: Some((Who::Tanya, (-27., -112.6))),
        ally: Some((Who::David, (-28., -95.), 6)),
        ambush: &[(3, (0., -76.), 4), (6, (-2., -98.), 5), (7, (-13., -95.), 5)],
        stay: Some((Who::David, 7, (-59.6, -93.), -1.57, 99)),
        tasks: &[
            reach("ENTER THE DETENTION COMPLEX", 0., 52., Goal::Reach),
            task("LOCATE THE PRISONER REGISTRY", "PRESS E TO READ THE REGISTRY", -16., -77.8, Goal::Use(0)),
            task("DISABLE THE INTERNAL LOCKDOWN", "PRESS E TO LIFT THE LOCKDOWN", 21., -88.6, Goal::Use(0)),
            reach("REACH THE INTERROGATION WING", -10., -105.5, Goal::Reach),
            task("RESCUE TANYA", "PRESS E TO FREE TANYA", -27., -111., Goal::Free),
            task("RECOVER HER INTELLIGENCE DEVICE", "PRESS E TO TAKE THE DEVICE", -10., -96.6, Goal::Use(0)),
            reach("REGROUP WITH DAVID", -28., -95., Goal::Reach),
            reach("ESCAPE BEFORE THE FACILITY IS SEALED", -71., -95., Goal::Reach),
        ],
        ..PLAIN
    },
    Mission {
        code: "RED HARBOUR",
        line: "Large-scale infiltration and combat",
        brief: "Tanya has found where Horizon is being assembled: Black Meridian's naval terminal.\n\nFarah's resistance goes in with you. Keep the remaining equipment from leaving, and find General Soren.",
        facts: &[("LOCATION", "Black Meridian naval terminal"), ("LOCAL TIME", "04:50"), ("ENVIRONMENT", "Cargo ships, warehouses and industrial docks")],
        outcome: "Horizon is already operational. Soren has betrayed Hale and transferred control to an underground military command facility.\n\nHale authorised the destruction of Adrian's former squad and personally approved David's elimination.\n\nTanya discovers the remaining activation countdown: 02:17:43",
        talk: &[
            (6, &[
                (Who::Soren, "You still think killing me ends this?"),
                (Who::Kestrel, "No. But it changes who gets to finish it."),
            ]),
        ],
        target: 1000.,
        start: (-32., 124.),
        posts: &[(25., -70., 0.), (-22., 99., 0.), (-17., 91., 0.3), (-8., 72., 0.), (-34., 61., 0.4), (-24., 44., 0.), (-38., 37.5, 0.), (-26., 24., 1.5), (-36., 16., 0.), (-18., 8., 1.), (-9., 18., 1.4), (6., 24., 0.), (48., 20., 0.3), (54., 2., 0.2), (-24., -24., 0.3), (-35., -42., 1.), (30., -22., 0.2), (6., -47., 0.4), (18., -44., 0.2), (17., -52., 0.), (31., -55., -1.), (34., -64., -0.8), (15., -64., 0.8), (58., -76., 0.5), (76., -85., -1.4)],
        elite: 17,
        boss: true,
        routes: &[&[(-22., 80.), (-22., 52.), (-6., 52.)], &[(10., 50.), (48., 50.), (48., 66.)], &[(-30., 8.), (-18., 24.), (-48., 20.), (-36., 8.)], &[(10., 28.), (10., -12.), (30., -12.)], &[(58., 40.), (58., -36.)], &[(-10., -20.), (-22., -50.), (4., -50.)], &[(44., -44.), (44., -80.), (62., -84.)]],
        towers: &[],
        medkits: &[(-40., 104.), (40., 64.), (-54., 29.), (-53., -4.5), (-30.5, -45.), (38., -50.), (62., -64.)],
        reinforce: (0., 42.),
        units: &[parked(Kind::Truck, 1, 52., 32., 3.1), traffic(Kind::Truck, 0, "quay", 0.2, 0), gunship(3, 40., -20., 3), lift(118., -83., 7)],
        eyes: &[(-14.4, 93., 0.4), (-34., 35.8, 0.), (-26.6, -36., 1.4), (9., -50., 0.6)],
        crates: &[(-44., 116., 4), (-47., 30., 2), (56., 50., 4), (-50., -30., 3), (12., -50.5, 5), (-44., 113.5, 6)],
        carrier: "gate",
        side: Side::Meridian,
        ally: Some((Who::Farah, (-30., 122.), 0)),
        ambush: &[(3, (20., 40.), 5), (5, (0., -30.), 4), (7, (30., -40.), 6)],
        extras: &[(Who::Fighter, (-37., 121.), 2.8, 0), (Who::Fighter, (-39., 125.), 2.4, 0)],
        tasks: &[
            reach("ENTER THE HARBOUR WITH FARAH'S RESISTANCE", -20., 89., Goal::Reach),
            reach("LOCATE THE HORIZON ASSEMBLY WAREHOUSE", -18., 16., Goal::Reach),
            task("RECOVER THE FINAL DEPLOYMENT RECORDS", "PRESS E TO TAKE THE RECORDS", -50., -3.1, Goal::Use(0)),
            task("PREVENT THE REMAINING EQUIPMENT FROM LEAVING", PLANT, 52., 32., Goal::Wreck(1)),
            task("SECURE THE INTELLIGENCE ARCHIVE", "PRESS E TO SECURE THE ARCHIVE", -43.4, -45.1, Goal::Use(0)),
            reach("LOCATE GENERAL SOREN", 25., -55., Goal::Reach),
            reach("CONFRONT SOREN", 25., -70., Goal::Down(0)),
            reach("ESCAPE THE HARBOUR", 118., -83., Goal::Hold(50.)),
        ],
        ..PLAIN
    },
    Mission {
        code: "BROKEN COMMAND",
        line: "Espionage and confrontation",
        brief: "The evidence against Hale lies in his own headquarters. With her access restored, Tanya can send it to independent coalition command.\n\nThe activation countdown is running.",
        facts: &[("LOCATION", "Directorate Seven regional headquarters"), ("LOCAL TIME", "05:35"), ("ENVIRONMENT", "Military headquarters, offices and secure archives")],
        outcome: "Hale admits that he sacrificed Adrian's squad to protect Horizon. Coalition officers arrest him after Tanya releases the evidence.\n\nHorizon's automated operation continues. Only Elena can permanently shut it down from its original control facility.",
        talk: &[
            (7, &[
                (Who::Hale, "How many wars do you think you've prevented, Adrian?"),
                (Who::Kestrel, "How many did you start?"),
                (Who::Hale, "I gave you purpose."),
                (Who::Kestrel, "You gave me orders. David gave me a reason to question them."),
            ]),
        ],
        target: 900.,
        start: (-100., 34.),
        posts: &[(-62., -36., -1.5), (-52., -42., -1.5), (-48., -34., -1.5), (-34., -39., -1.5), (-8., -39.5, -1.5), (20., -38.5, -1.5), (-16., -33., 0.5), (1., -23., -1.), (-8., -18.5, 2.8), (14., -33., 0.8), (31., -26., -1.), (38., -29., -1.), (-20., -44.5, -1.), (-33., -47., 0.2), (-7., -46., 0.4), (6., -56., -0.8), (35., -45., -0.6), (0., 4., 0.), (52., -40., 1.5), (30., -86., 0.4), (44., -92., 0.6), (-3., 60., 0.)],
        routes: &[&[(-84., 0.), (-80., -30.), (-88., -52.)], &[(-60., 10.), (-60., -70.), (-30., -72.)], &[(-40., -40.5), (40., -40.5)], &[(-10., -23.5), (0., -28.5), (6., -23.5)], &[(-14., 10.), (14., 10.), (14., 56.), (-14., 56.)], &[(50., -10.), (52., -80.), (20., -80.)]],
        towers: &[],
        medkits: &[(-92., 6.), (-30., -29.), (13.5, -33.5), (-14.5, -58.), (39., -46.), (56., -50.)],
        reinforce: (0., 14.),
        units: &[traffic(Kind::Jeep, 0, "ring", 0.1, 0), parked(Kind::Truck, 0, 24., 14., 1.2), Unit { kind: Kind::Heli, tag: 0, at: (36., -100.), yaw: 0., job: Job::Lift { flies: false }, from: 0 }],
        eyes: &[(-66., -28., -1.4), (-42.8, -37., -1.2), (8.6, -37., -1.2), (42.6, -41., -1.7)],
        crates: &[(-104., 20., 3), (-22., -32., 2), (30., -33.6, 5), (56., -90., 4), (30., -31., 6)],
        carrier: "gate",
        side: Side::Seven,
        ambush: &[(4, (-28., -39.), 4), (6, (6., -39.), 4), (7, (50., -56.), 6)],
        extras: &[(Who::Hale, (28., -60.4), 0., 0), (Who::Officer, (24., -46.), 2.9, 6), (Who::Officer, (32.4, -46.), 3.3, 6)],
        tasks: &[
            reach("ENTER HEADQUARTERS THROUGH A RESTRICTED SERVICE ENTRANCE", -41., -39., Goal::Reach),
            reach("REACH THE INTELLIGENCE DIVISION", -8., -30., Goal::Reach),
            task("RESTORE TANYA'S AUTHORISED ACCESS", "PRESS E TO RESTORE THE ACCESS", -7.5, -19.3, Goal::Use(0)),
            task("RECOVER THE ORIGINAL MISSION RECORDS", "PRESS E TO TAKE THE RECORDS", 37.4, -20.5, Goal::Use(0)),
            task("LOCATE EVIDENCE OF HALE'S INVOLVEMENT", "PRESS E TO TAKE THE EVIDENCE", -38., -61.6, Goal::Use(0)),
            task("TRANSMIT THE EVIDENCE TO INDEPENDENT COALITION COMMAND", "PRESS E TO TRANSMIT THE EVIDENCE", -9., -59.9, Goal::Use(0)),
            reach("CONFRONT COLONEL HALE", 28., -53., Goal::Reach),
            task("REACH THE EVACUATION HELICOPTER", ABOARD, 36., -100., Goal::Board),
        ],
        ..PLAIN
    },
    Mission {
        code: "SILENT HORIZON",
        line: "Combined stealth, combat, defence and evacuation",
        brief: "Horizon can only be shut down for good from its original control facility, and only by Elena.\n\nOpen the mountain for her and Farah, and keep her alive until it is done.",
        facts: &[("LOCATION", "Horizon Command Complex, Karsovian mountains"), ("LOCAL TIME", "06:30"), ("ENVIRONMENT", "Mountain fortress, command centre and exposed summit")],
        outcome: "Horizon is offline. Kestrel and Elena escaped aboard Noah's helicopter as the morning sun rose above the mountains.",
        talk: &[
            (6, &[
                (Who::Tanya, "It's over."),
                (Who::Kestrel, "No. Now they get to know what happened."),
            ]),
            (LATE + 5, &[
                (Who::Tanya, "Adrian, we're losing the connection."),
                (Who::Elena, "I need ten more seconds!"),
                (Who::Kestrel, "You've got them."),
            ]),
            (GRAVE, &[
                (Who::Tanya, "They offered you a medal."),
                (Who::Kestrel, "What did you tell them?"),
                (Who::Tanya, "That you'd probably prefer a holiday."),
            ]),
            (FALCON, &[
                (Who::Kestrel, "We got them home, brother."),
            ]),
            (NODE, &[
                (Who::Unknown, "Hale was always going to fail. Begin the second phase."),
            ]),
        ],
        target: 1000.,
        start: (12., 126.),
        posts: &[(-14., 96., 0.4), (-2., 82., 0.), (14., 72., 0.), (2., 50., 0.2), (-8., 38., 0.2), (4., 24., 0.), (-9., 8., 0.2), (6., -4., 0.), (-3., -16., 0.), (2., -30., 0.), (-2., -40., 0.), (3., -50., 0.), (-6., -64., 0.8), (8., -66., -0.6), (0., -72., 0.), (-14., -78., 0.8), (14., -92., -0.8), (-28., -82., 1.5), (-37., -83., 1.5), (34., -83., -1.5), (60., -82., -1.5), (88., -84., -1.5), (92., -72., -1.2)],
        elite: 0,
        routes: &[&[(-16., 106.), (4., 84.), (14., 68.)], &[(-4., 34.), (0., 14.), (10., 8.)], &[(-14., -10.), (8., -12.)], &[(0., -34.), (0., -58.)], &[(-17., -70.), (-6., -88.), (17., -80.), (6., -72.)]],
        towers: &[(22., 18., 0., 26.09)],
        medkits: &[(18., 120.), (12., 62.), (-12., 14.), (3.6, -57.), (-18., -90.), (18., -76.), (-44., -90.), (80., -76.)],
        reinforce: (0., 2.),
        units: &[parked(Kind::Truck, 0, -9., -4., 0.4), lift(98., -82., 7)],
        eyes: &[(-7., -13., 0.4), (4., -33., -0.2), (-4., -57., 0.2)],
        crates: &[(20., 110., 4), (-6., 72., 2), (-12., -16., 3), (4., -56., 5), (-43., -73.6, 4), (-6., 74.5, 7), (-9.5, -16., 6)],
        carrier: "climb",
        side: Side::Horizon,
        friend: Some((Who::Elena, (9.4, -9.))),
        joins: 2,
        ally: Some((Who::Farah, (10.4, -6.4), 2)),
        ambush: &[(3, (0., -66.), 4), (5, (0., -50.), 6), (6, (17., -90.), 3), (7, (14., -72.), 4)],
        stay: Some((Who::Elena, 5, (0., -93.5), PI, 6)),
        extras: &[(Who::Kestrel, (-104.7, 95.4), PI, 0), (Who::Tanya, (-103.1, 95.9), PI + 0.25, 0)],
        tasks: &[
            reach("REACH THE MOUNTAIN COMMAND COMPLEX", 0., 4., Goal::Reach),
            task("OPEN THE ENTRANCE FOR ELENA AND FARAH", "PRESS E TO OPEN THE GATE", 6.2, -18.4, Goal::Use(0)),
            reach("SECURE THE CENTRAL ACCESS CORRIDOR", 0., -45., Goal::Clear(15.)),
            task("RESTORE COMMUNICATION WITH TANYA", "PRESS E TO RESTORE COMMUNICATION", -15., -66.4, Goal::Use(0)),
            reach("ESCORT ELENA TO THE COMMAND CHAMBER", 0., -91.5, Goal::Reach),
            reach("PROTECT ELENA DURING THE SHUTDOWN", 0., -93.5, Goal::Last(80.)),
            task("RECOVER THE ORIGINAL HORIZON ARCHIVE", "PRESS E TO TAKE THE ARCHIVE", -39.2, -82.4, Goal::Use(0)),
            reach("ESCAPE THE COLLAPSING FACILITY", 98., -82., Goal::Hold(40.)),
        ],
        ..PLAIN
    },
];
/// Lines said when a last stand is nearly over have this added to their number; the closing scenes have numbers of their own.
pub const LATE: usize = 50;
pub const GRAVE: usize = 60;
pub const FALCON: usize = 61;
pub const NODE: usize = 62;
/// What most missions do not need.
const PLAIN: Mission = Mission {
    code: "", line: "", brief: "", facts: &[], outcome: "", talk: &[], target: 0., start: (0., 0.), posts: &[], routes: &[], towers: &[], medkits: &[], reinforce: (0., 0.), units: &[], eyes: &[], crates: &[], carrier: "",
    side: Side::Raiders, friend: None, joins: 0, ally: None, ambush: &[], stay: None, elite: 99, boss: false, extras: &[], tasks: &[],
};
/// A steel door: the mission, its middle, its size, and whether it is open once so many objectives are done.
struct Gate(usize, Vec3, Vec3, fn(usize) -> bool);
const GATES: [Gate; 5] = [
    // The laboratory stays shut until there is power.
    Gate(5, Vec3::new(0., 5.4, -55.4), Vec3::new(4.9, 3.7, 0.22), |done| done > 1),
    // The lockdown between the prison's offices and its cells, and the passage that David holds open.
    Gate(8, Vec3::new(0., 3.7, -91.), Vec3::new(3.6, 3.4, 0.2), |done| done > 2),
    Gate(HELD, Vec3::new(-62., 3.7, -95.), Vec3::new(0.25, 3.4, 4.5), |done| done < 8),
    // Soren's office.
    Gate(9, Vec3::new(25., 3.15, -60.), Vec3::new(2.05, 2.3, 0.16), |done| done > 5),
    // The mountain.
    Gate(11, Vec3::new(0., 22.2, -27.), Vec3::new(6.9, 4.4, 0.25), |done| done > 1),
];
/// The mission of the door that waits for the last words.
const HELD: usize = 8;
pub fn passage_ends(stage: &Stage) -> bool {
    stage.0 == Some(HELD)
}
pub fn shut_doors(stage: &Stage, run: &Run) -> impl Iterator<Item = (Vec3, Vec3)> {
    let (here, done) = (stage.0, run.task);
    GATES.iter().filter(move |g| here == Some(g.0) && !(g.3)(done)).map(|g| (g.1 - g.2 / 2. - Vec3::new(0.05, 1., 0.05), g.1 + g.2 / 2. + Vec3::new(0.05, 4., 0.05)))
}

/// Which mission is loaded; none is the wave campaign.
#[derive(Resource, Default, PartialEq)]
pub struct Stage(pub Option<usize>);
impl Stage {
    pub fn mission(&self) -> Option<&'static Mission> {
        self.0.map(|i| &MISSIONS[i])
    }
}

#[derive(Clone, Copy, PartialEq)]
pub enum Item {
    Medkit,
    /// A fallen guard's rifle.
    Rounds,
    /// A gun from a weapon case, with rounds for everything else.
    Gun(usize),
}
/// How the mission stands. A checkpoint is a copy of this.
#[derive(Resource, Clone)]
pub struct Run {
    /// The people and things still have to be placed.
    pub fresh: bool,
    pub task: usize,
    pub alarm: bool,
    pub power: bool,
    pub alarms: u32,
    pub fired: u32,
    pub hits: u32,
    reinforce: f32,
    reinforced: u32,
    /// Trucks of reinforcements sent so far.
    sent: u32,
    pub pilot_free: bool,
    pub pilot: Vec2,
    /// Where the guard an objective is about stands or fell.
    officer: Vec2,
    /// Cameras shot, and whether all of them are switched off.
    pub eyes: HashSet<u32>,
    pub eyes_off: bool,
    /// Machines destroyed: number, place and direction.
    pub wrecks: Vec<(u8, Vec3, f32)>,
    /// Places that burn.
    pub fires: Vec<Vec3>,
    /// Soldiers getting out of a truck: where, and how many.
    pub dropped: Vec<(Vec2, u32)>,
    /// Seconds held so far, out of how many.
    pub hold: (f32, f32),
    /// Where the gunship's searchlight falls.
    pub beam: Vec3,
    /// Someone sees the player right now.
    pub eyes_on_player: bool,
    /// Where the current objective is, which may be moving.
    pub mark: Vec2,
    /// What E or V would do here.
    pub prompt: Option<&'static str>,
    /// Where the wave soldiers last saw the player, shared between them, and how long ago.
    pub sight: (Vec2, f32),
    /// The place the player has not left for a while, and for how long.
    pub camp: (Vec3, f32),
    /// Seconds until another grenade may be thrown at the player.
    pub lobbed: f32,
    /// Bodies the guards have already found.
    pub found: Vec<Vec3>,
    /// The player's latest shot: from, direction, reach.
    pub passed: Option<(Vec3, Vec3, f32)>,
    /// The lines for the end of this stand have been said.
    late: bool,
    /// Seconds until the mountain shakes again.
    tremor: f32,
    /// Machines are in place for the objectives before this one.
    placed: usize,
    dead: HashSet<u32>,
    items: Vec<(Item, Vec2)>,
    pub toast: (String, f32),
    pub map: bool,
    pub binos: bool,
    /// Shots and blasts this frame: where, and how far they carry.
    pub noises: Vec<(Vec3, f32)>,
    /// Guards who just called out: who, and where they stand.
    pub shouts: Vec<(u32, Vec3)>,
    /// Where stones landed.
    pub lures: Vec<Vec3>,
    /// What E does with the body at the player's feet.
    pub body: Option<&'static str>,
    /// A guard has reached the alarm.
    pub raise: bool,
}
impl Default for Run {
    fn default() -> Self {
        Self {
            fresh: true, task: 0, alarm: false, power: true, alarms: 0, fired: 0, hits: 0, reinforce: 0., reinforced: 0, pilot_free: false, pilot: Vec2::ZERO, officer: Vec2::ZERO, sent: 0, eyes: default(), eyes_off: false, wrecks: vec![], fires: vec![], dropped: vec![], hold: (0., 0.), beam: Vec3::ZERO, eyes_on_player: false, mark: Vec2::ZERO, prompt: None, sight: (Vec2::new(0., 25.), 0.), camp: default(), lobbed: 5., found: vec![], passed: None, late: false, tremor: 2., placed: 0,
            dead: default(), items: vec![], toast: default(), map: false, binos: false, noises: vec![], shouts: vec![], lures: vec![], body: None, raise: false,
        }
    }
}
impl Run {
    pub fn say(&mut self, words: &str) {
        self.toast = (words.into(), 2.2);
    }
    pub fn accuracy(&self) -> u32 {
        if self.fired > 0 { (self.hits as f32 * 100. / self.fired as f32).round() as u32 } else { 0 }
    }
    pub fn rating(&self, mission: &Mission, played: f32) -> u32 {
        let lost = (self.alarms > 0) as i32 + (self.alarms > 2) as i32 + (self.accuracy() < 30) as i32 + (played > mission.target) as i32;
        // A mission nobody noticed is always worth two.
        (3 - lost).max(if self.alarms == 0 { 2 } else { 1 }) as u32
    }
}

/// Goes up whenever objectives are added, removed or moved.
const STORY: f32 = 2.;
#[derive(Clone)]
pub struct Checkpoint {
    pub mission: usize,
    game: Game,
    player: Player,
    run: Run,
}
/// The latest checkpoint, which the menu can go back to, also after the game was closed.
#[derive(Resource, Default)]
pub struct Saved {
    pub at: Option<Checkpoint>,
    /// It belongs to the mission being played.
    pub live: bool,
}
impl Checkpoint {
    /// One line for each thing worth keeping: its name and numbers.
    fn write(&self) -> String {
        let (g, p, r) = (&self.game, &self.player, &self.run);
        let mut out = String::new();
        let mut line = |name: &str, v: &[f32]| {
            out += name;
            v.iter().for_each(|n| out += &format!(" {n}"));
            out += "\n";
        };
        line("story", &[STORY]);
        line("mission", &[self.mission as f32, r.task as f32, g.kills as f32, g.played]);
        line("player", &[p.at.x, p.at.z, p.yaw, p.pitch, p.health, p.slot as f32, p.grenades as f32]);
        line("ammo", &p.ammo.map(|n| n as f32));
        line("reserve", &p.reserve.map(|n| n as f32));
        line("owned", &p.owned.map(|b| b as u8 as f32));
        line("pouch", &[p.smokes as f32, p.flashes as f32, p.held as f32]);
        line("flags", &[r.alarm, r.power, r.pilot_free, r.eyes_off].map(|b| b as u8 as f32));
        line("counts", &[r.alarms, r.fired, r.hits, r.reinforced, r.sent].map(|n| n as f32));
        line("times", &[r.reinforce, r.hold.0, r.hold.1]);
        line("pilot", &[r.pilot.x, r.pilot.y]);
        line("officer", &[r.officer.x, r.officer.y]);
        line("dead", &r.dead.iter().map(|n| *n as f32).collect::<Vec<_>>());
        line("eyes", &r.eyes.iter().map(|n| *n as f32).collect::<Vec<_>>());
        for (tag, at, yaw) in &r.wrecks {
            line("wreck", &[*tag as f32, at.x, at.y, at.z, *yaw]);
        }
        for at in &r.fires {
            line("fire", &at.to_array());
        }
        for (item, at) in &r.items {
            line("item", &[match item { Item::Medkit => 0., Item::Rounds => 1., Item::Gun(i) => 2. + *i as f32 }, at.x, at.y]);
        }
        line("end", &[]);
        out
    }
    /// Anything odd or missing, and there is no checkpoint: the mission then starts from its beginning.
    fn parse(text: &str) -> Option<Self> {
        let mut lines = vec![];
        for l in text.lines() {
            let mut words = l.split_whitespace();
            let name = words.next()?;
            let v: Option<Vec<f32>> = words.map(|w| w.parse::<f32>().ok().filter(|n| n.is_finite())).collect();
            lines.push((name, v?));
        }
        let one = |name: &str| lines.iter().find(|l| l.0 == name).map(|l| l.1.as_slice());
        let many = |name: &'static str| lines.iter().filter(move |l| l.0 == name).map(|l| l.1.as_slice());
        fn row<const N: usize>(v: Option<&[f32]>) -> Option<[f32; N]> {
            v?.try_into().ok()
        }
        // From before the shotgun and the machine gun there are only six numbers.
        let rack = |name: &str, rest: [f32; RACK]| one(name).filter(|v| v.len() == 6 || v.len() == RACK).map(|v| std::array::from_fn::<f32, RACK, _>(|i| v.get(i).copied().unwrap_or(rest[i])));
        one("end")?;
        // Another version of the story has other objectives under the same numbers.
        row::<1>(one("story")).filter(|v| v[0] == STORY)?;
        let [mission, task, kills, played] = row(one("mission"))?;
        let m = MISSIONS.get(mission as usize)?;
        if !(0. ..m.tasks.len() as f32).contains(&task) {
            return None;
        }
        let game = Game { kills: kills as u32, played: played.max(0.01), ..default() };
        let [x, z, yaw, pitch, health, slot, grenades] = row(one("player"))?;
        let owned = rack("owned", [0.; RACK])?.map(|n| n > 0.);
        let slot = slot as usize;
        if slot >= RACK || !owned[slot] {
            return None;
        }
        let mut player = Player::default();
        (player.at, player.yaw, player.pitch, player.health) = (Vec3::new(x, 0., z), yaw, pitch, health.clamp(1., 100.));
        (player.slot, player.grenades, player.owned) = (slot, grenades as u32, owned);
        player.ammo = rack("ammo", Player::default().ammo.map(|n| n as f32))?.map(|n| n as u32);
        player.reserve = rack("reserve", [0.; RACK])?.map(|n| n as u32);
        if let Some([smokes, flashes, held]) = row(one("pouch")) {
            (player.smokes, player.flashes, player.held) = (smokes as u32, flashes as u32, (held as usize).min(2));
        }
        let [alarm, power, pilot_free, eyes_off] = row::<4>(one("flags"))?.map(|n| n > 0.);
        let [alarms, fired, hits, reinforced, sent] = row::<5>(one("counts"))?.map(|n| n as u32);
        let [reinforce, held, of] = row(one("times"))?;
        let run = Run {
            task: task as usize, alarm, power, pilot_free, eyes_off, alarms, fired, hits, reinforced, sent, reinforce, hold: (held, of),
            pilot: Vec2::from(row::<2>(one("pilot"))?),
            officer: Vec2::from(row::<2>(one("officer"))?),
            dropped: m.ambush.iter().filter(|a| a.0 == task as usize).map(|a| (a.1.into(), a.2)).collect(),
            dead: one("dead")?.iter().map(|n| *n as u32).collect(),
            eyes: one("eyes")?.iter().map(|n| *n as u32).collect(),
            wrecks: many("wreck").map(|v| row(Some(v)).map(|[tag, x, y, z, yaw]: [f32; 5]| (tag as u8, Vec3::new(x, y, z), yaw))).collect::<Option<_>>()?,
            fires: many("fire").map(|v| row::<3>(Some(v)).map(Vec3::from)).collect::<Option<_>>()?,
            items: many("item").map(|v| {
                let [kind, x, z] = row(Some(v))?;
                let item = match kind as usize { 0 => Item::Medkit, 1 => Item::Rounds, n if n - 2 < RACK => Item::Gun(n - 2), _ => return None };
                Some((item, Vec2::new(x, z)))
            }).collect::<Option<_>>()?,
            ..default()
        };
        Some(Self { mission: mission as usize, game, player, run })
    }
}
impl Saved {
    /// Where Continue leads: the mission, and whether it is to its latest checkpoint.
    pub fn next(&self, progress: &Progress) -> Option<(usize, bool)> {
        self.at.as_ref().map(|c| (c.mission, true)).or((1..COUNT).contains(&progress.done()).then(|| (progress.done(), false)))
    }
}
/// Goes to the latest checkpoint from the menu.
pub fn resume(commands: &mut Commands, saved: &mut Saved, nav: &Nav) {
    let Some(c) = &saved.at else { return };
    let mut player = c.player.clone();
    // Beside whatever stands there, with both feet on the ground.
    let q = nav.free(player.at.xz());
    player.at = Vec3::new(q.x, elevation(q.x, q.y), q.y);
    commands.insert_resource(c.run.clone());
    commands.insert_resource(c.game.clone());
    commands.insert_resource(player.grounded());
    saved.live = true;
}
/// Writes beside the old file first, so that a power cut cannot leave half of one.
pub fn keep(name: &str, text: &str) {
    let Some(path) = save_path().map(|p| p.with_file_name(name)) else { return };
    let new = path.with_extension("new");
    let kept = std::fs::create_dir_all(path.parent().unwrap()).and_then(|_| std::fs::write(&new, text)).and_then(|_| std::fs::rename(&new, &path));
    if let Err(e) = kept {
        error!("{name} was not saved: {e}");
    }
}
/// A new game: nothing is finished any more. What was reached before stays in `progress.old.txt`.
pub fn forget(progress: &mut Progress, saved: &mut Saved) {
    if progress.any() {
        keep("progress.old.txt", &progress.write());
    }
    (*progress, *saved) = default();
    keep("progress.txt", &progress.write());
    keep("checkpoint.txt", "");
}

/// Missions finished, their best ratings and the time spent, kept in a small text file.
#[derive(Resource, Default, PartialEq, Debug)]
pub struct Progress {
    pub stars: [u32; COUNT],
    pub total: f32,
}
impl Progress {
    pub fn any(&self) -> bool {
        self.stars.iter().any(|s| *s > 0)
    }
    /// Every mission can be played at any time; the story goes on after the furthest one finished.
    pub fn done(&self) -> usize {
        self.stars.iter().rposition(|s| *s > 0).map_or(0, |i| i + 1)
    }
    fn parse(text: &str) -> Self {
        // The file can be edited by hand, so anything odd counts as not done.
        let n: Vec<f32> = text.split_whitespace().map(|v| v.parse::<f32>().ok().filter(|v| v.is_finite() && *v >= 0.).unwrap_or(0.)).collect();
        let mut stars = [0; COUNT];
        // Files from when there were five or seven missions have the time right behind those.
        let known = match n.len() { 6 => 5, 8 => 7, _ => COUNT };
        stars.iter_mut().zip(&n).take(known).for_each(|(s, v)| *s = (*v as u32).min(3));
        let total = n.get(known).copied().unwrap_or(0.);
        Self { stars, total }
    }
    fn write(&self) -> String {
        self.stars.iter().map(|s| format!("{s} ")).collect::<String>() + &self.total.to_string()
    }
}
/// Automatic checks neither read nor touch the player's own files; `DUSTLINE_SAVES` names a folder for those that try saving itself.
pub fn save_path() -> Option<std::path::PathBuf> {
    let folder = match std::env::var_os("DUSTLINE_SAVES") {
        Some(folder) => folder.into(),
        None if cfg!(test) || std::env::args().any(|a| a == "--play" || a == "--shots") => return None,
        None => std::path::PathBuf::from(std::env::var_os("APPDATA")?).join("Dustline"),
    };
    Some(folder.join("progress.txt"))
}

fn case_mesh() -> Mesh {
    let [body, rubber, steel, label]: [u32; 4] = [0xb8480c, 0x17191a, 0x8b9296, 0xd8d2c0];
    let mut whole: Option<Mesh> = None;
    let mut put = |colour: u32, at: [f32; 3], size: [f32; 3]| {
        let c = Color::srgb_u8((colour >> 16) as u8, (colour >> 8) as u8, colour as u8).to_linear().to_f32_array();
        let part = Cuboid::from_size(size.into()).mesh().build().with_inserted_attribute(Mesh::ATTRIBUTE_COLOR, vec![c; 24]).translated_by(at.into());
        match &mut whole {
            Some(m) => m.merge(&part).unwrap(),
            None => whole = Some(part),
        }
    };
    // Two shells with a rubber seal between them.
    put(body, [0., -0.2, 0.], [0.95, 0.56, 0.95]);
    put(rubber, [0., 0.11, 0.], [0.92, 0.06, 0.92]);
    put(body, [0., 0.29, 0.], [0.95, 0.3, 0.95]);
    for x in [-1., 1.] {
        for z in [-1., 1.] {
            put(rubber, [x * 0.43, 0., z * 0.43], [0.14, 1., 0.14]);
        }
        put(steel, [x * 0.24, 0.1, 0.485], [0.1, 0.34, 0.03]);
        put(rubber, [x * 0.485, 0.0, 0.], [0.03, 0.3, 0.4]);
        put(body, [x * 0.27, 0.455, 0.], [0.07, 0.05, 0.7]);
    }
    put(label, [0., 0.445, 0.], [0.36, 0.02, 0.56]);
    put(rubber, [0., 0.452, -0.17], [0.28, 0.02, 0.12]);
    for (i, long) in [0.28, 0.22, 0.25].into_iter().enumerate() {
        put(rubber, [(long - 0.28) / 2., 0.452, i as f32 * 0.09], [long, 0.02, 0.03]);
    }
    whole.unwrap()
}

/// Everything placed for one mission besides the people, cleared with it.
#[derive(Component)]
pub struct Stagecraft;
#[derive(Component, PartialEq, Clone, Copy, Debug)]
enum Thing {
    /// The status light of what the first task switches off.
    Light,
    Ledger,
    /// There until this many objectives are done.
    Until(usize),
    /// Changes from red to green once this many objectives are done.
    Status(usize),
    /// The screen of a computer that is worked at for this objective.
    Monitor(usize),
    /// One of the `GATES`.
    Door(usize),
    /// A screen that is lit until this many objectives are done.
    Live(usize),
    /// The insignia Adrian leaves at the end, and what Tanya brings.
    Falcon,
    Letter,
    Gate,
    Search,
}
#[derive(Component)]
struct Pickup(Item);
#[derive(Component)]
struct Siren;

#[derive(Resource)]
struct Props {
    cube: Handle<Mesh>,
    /// The rugged case that records, recorders and devices lie in, one unit long each way.
    case: Handle<Mesh>,
    shell: Handle<StandardMaterial>,
    ball: Handle<Mesh>,
    quad: Handle<Mesh>,
    green: Handle<StandardMaterial>,
    dead: Handle<StandardMaterial>,
    beacon: Handle<StandardMaterial>,
    white: Handle<StandardMaterial>,
    orange: Handle<StandardMaterial>,
    steel: Handle<StandardMaterial>,
    door: Handle<StandardMaterial>,
    wood: Handle<StandardMaterial>,
    book: Handle<StandardMaterial>,
    glow: Handle<StandardMaterial>,
    screen: Handle<StandardMaterial>,
    code: Handle<StandardMaterial>,
    dark: Handle<StandardMaterial>,
}

pub struct StoryPlugin;
impl Plugin for StoryPlugin {
    fn build(&self, app: &mut App) {
        let kept = match save_path() {
            Some(path) => std::fs::read_to_string(path).ok(),
            None => Some("3 2 1 2".into()),
        };
        let progress = Progress::parse(&kept.unwrap_or_default());
        let at = save_path().and_then(|p| std::fs::read_to_string(p.with_file_name("checkpoint.txt")).ok()).and_then(|t| Checkpoint::parse(&t));
        app.init_resource::<Stage>()
            .init_resource::<Run>()
            .insert_resource(Saved { at, live: false })
            .insert_resource(Nav::new(None))
            .insert_resource(progress)
            .add_systems(Startup, load_props)
            .add_systems(PreUpdate, change_nav.run_if(resource_changed::<Stage>))
            .add_systems(Update, set_up.run_if(on_mission).run_if(in_state(Phase::Playing).or_else(in_state(Phase::Intro))))
            .add_systems(Update, (use_things, tick, collect, spot, show_things, run_screens, machines::point_beam, machines::burn).chain().after(set_up).run_if(on_mission).run_if(in_state(Phase::Playing)))
            .add_systems(OnExit(Phase::Playing), hush)
            .add_systems(Update, intro_camera.run_if(in_state(Phase::Intro)))
            .add_systems(OnEnter(Phase::Outro), finish)
            .add_systems(OnEnter(Phase::Outro), (passage::cast.run_if(passage::here), farewell::cast.run_if(farewell::last)).after(finish))
            .add_systems(Update, ((outro_camera.run_if(not(passage::here)), farewell::play.run_if(farewell::here)).chain(), passage::play.run_if(passage::here)).run_if(in_state(Phase::Outro)));
    }
}
pub fn on_mission(stage: Res<Stage>) -> bool {
    stage.0.is_some()
}
fn change_nav(stage: Res<Stage>, mut nav: ResMut<Nav>) {
    *nav = Nav::new(stage.0);
}

fn load_props(mut commands: Commands, assets: Res<AssetServer>, mut meshes: ResMut<Assets<Mesh>>, mut materials: ResMut<Assets<StandardMaterial>>) {
    let mut lit = |r: f32, g: f32, b: f32| materials.add(StandardMaterial { base_color: LinearRgba::rgb(r, g, b).into(), unlit: true, fog_enabled: false, ..default() });
    let (green, dead, beacon, dark) = (lit(0.9, 4.6, 0.6), lit(0.1, 0.01, 0.006), lit(9., 0.7, 0.2), lit(0.006, 0.008, 0.011));
    let mut plain = |c: u32, rough| materials.add(StandardMaterial { base_color: Color::srgb_u8((c >> 16) as u8, (c >> 8) as u8, c as u8), perceptual_roughness: rough, ..default() });
    let (shell, white, book, orange, steel) = (plain(0xffffff, 0.55), plain(0xe8e4da, 0.6), plain(0x5b1f1a, 0.7), plain(0xd9560f, 0.45), plain(0x59676e, 0.5));
    let code = materials.add(StandardMaterial { base_color: LinearRgba::rgb(2.6, 2.6, 2.6).into(), base_color_texture: Some(assets.load("textures/terminal.png")), unlit: true, fog_enabled: false, ..default() });
    let screen = materials.add(StandardMaterial { base_color: LinearRgba::rgb(3.2, 3.2, 3.2).into(), base_color_texture: Some(assets.load("textures/screen.png")), unlit: true, fog_enabled: false, ..default() });
    commands.insert_resource(Props {
        cube: meshes.add(Cuboid::new(1., 1., 1.)),
        case: meshes.add(case_mesh()),
        shell,
        ball: meshes.add(Sphere::new(1.)),
        quad: meshes.add(Rectangle::new(1., 1.)),
        door: materials.add(StandardMaterial { base_color: Color::srgb_u8(0x8d, 0x99, 0xa0), base_color_texture: Some(assets.load("textures/rusty_metal_02.jpg")), perceptual_roughness: 0.62, metallic: 0.35, ..default() }),
        green, dead, beacon, white, book, orange, steel, screen, code, dark,
        wood: materials.add(StandardMaterial { base_color: Color::srgb_u8(0xb0, 0x8a, 0x62), base_color_texture: Some(assets.load("textures/weathered_brown_planks.jpg")), perceptual_roughness: 0.88, ..default() }),
        glow: materials.add(StandardMaterial { base_color: LinearRgba::new(1.4, 0.85, 0.3, 0.5).into(), base_color_texture: Some(assets.load("textures/fx_glow.png")), unlit: true, fog_enabled: false, alpha_mode: AlphaMode::Add, cull_mode: None, ..default() }),
    });
}

/// Puts the guards, lights and pickups in place, for a new mission or a checkpoint.
fn set_up(
    mut commands: Commands,
    stage: Res<Stage>,
    assets: Res<AssetServer>,
    nav: Res<Nav>,
    props: Res<Props>,
    mut run: ResMut<Run>,
    mut p: ResMut<Player>,
    mut game: ResMut<Game>,
    mut radio: ResMut<Radio>,
) {
    if !run.fresh {
        return;
    }
    run.fresh = false;
    let (index, m) = (stage.0.unwrap(), stage.mission().unwrap());
    radio.clear();
    if game.played == 0. {
        radio.after(index, 0);
    }
    let ground = |x: f32, z: f32| Vec3::new(x, elevation(x, z), z);
    if game.played == 0. {
        let to = Vec2::from(m.tasks[0].at) - Vec2::from(m.start);
        p.at = ground(m.start.0, m.start.1);
        // Missions begin quietly: with the silenced MP5SD.
        p.slot = 3;
        p.yaw = if index == 0 { 0. } else { (-to.x).atan2(-to.y) };
        p.pitch = -0.05;
        if let Some((_, at)) = m.friend {
            // Without someone to free, they are along from the beginning.
            run.pilot = nav.free(at.into());
            run.pilot_free = m.joins == 0 && !m.tasks.iter().any(|t| t.goal == Goal::Free);
        }
        run.items = m.medkits.iter().map(|(x, z)| (Item::Medkit, nav.free(Vec2::new(*x, *z)))).chain(m.crates.iter().map(|(x, z, gun)| (Item::Gun(*gun), nav.free(Vec2::new(*x, *z))))).collect();
    }
    game.next_wave = 0.;
    game.alive = 0;
    run.placed = 0;
    let model = |name: &str| WorldAssetRoot(assets.load(GltfAssetLabel::Scene(0).from_asset(format!("models/{name}.glb"))));
    for (i, (x, z, face)) in m.eyes.iter().enumerate() {
        machines::spawn_eye(&mut commands, &assets, i as u32, nav.free(Vec2::new(*x, *z)), *face, run.eyes.contains(&(i as u32)));
    }
    for (x, z, _) in m.crates {
        let q = nav.free(Vec2::new(*x, *z));
        commands.spawn((Stagecraft, model("crate"), Transform::from_translation(ground(q.x, q.y)).with_rotation(Quat::from_rotation_y(q.x)).with_scale(Vec3::splat(0.85))));
    }
    if let Some(t) = m.tasks.iter().find(|t| t.goal == Goal::Cameras) {
        commands.spawn((Stagecraft, model("terminal"), Transform::from_translation(ground(t.at.0, t.at.1))));
    }
    if index == 3 {
        // The shipping records, and the case the transport schedule lies on.
        let [records, schedule] = [4, 6].map(|i| m.tasks[i].at);
        commands.spawn((Stagecraft, model("terminal"), Transform::from_translation(ground(records.0, records.1))));
        commands.spawn((Stagecraft, model("old_military_crate"), Transform::from_translation(ground(schedule.0, schedule.1)).with_scale(Vec3::splat(1.2))));
    }
    let mut id = 0;
    let mut guard = |commands: &mut Commands, at: Vec3, face: f32, route: Vec<Vec2>, fixed: bool| {
        if !run.dead.contains(&id) {
            let side = if m.boss && id == 0 { Side::Soren } else if (m.elite..m.posts.len()).contains(&(id as usize)) { Side::Horizon } else { m.side };
            spawn_soldier(commands, &assets, at, face, id, side, Role::Guard(Guard::new(id, at.xz(), face, route, fixed)));
            game.alive += 1;
        }
        id += 1;
    };
    for (x, z, face) in m.posts {
        let q = nav.free(Vec2::new(*x, *z));
        guard(&mut commands, ground(q.x, q.y), *face, vec![], false);
    }
    for r in m.routes {
        let route: Vec<Vec2> = r.iter().map(|q| nav.free((*q).into())).collect();
        guard(&mut commands, ground(route[0].x, route[0].y), 0., route, false);
    }
    for (x, z, face, top) in m.towers {
        guard(&mut commands, Vec3::new(*x, top + 0.09, *z), *face, vec![], true);
    }
    let called = run.reinforced;
    for i in 0..called {
        if !run.dead.contains(&(id + i)) {
            call_in(&mut commands, &assets, &nav, m, m.reinforce.into(), id + i, p.at);
            game.alive += 1;
        }
    }
    if let Some((who, _)) = m.friend {
        spawn_soldier(&mut commands, &assets, ground(run.pilot.x, run.pilot.y), -PI / 2., 0, m.side, Role::Friend(who));
    }
    if let Some((who, at, from)) = m.ally {
        let q = nav.free(if run.task >= from { p.at.xz() + Vec2::new(1.4, 0.8) } else { at.into() });
        let q = m.waits(who, run.task).map_or(q, |s| s.2.into());
        spawn_soldier(&mut commands, &assets, ground(q.x, q.y), PI, 1, m.side, Role::Friend(who));
    }
    // The computers an objective is done at light up: mission, desk, which way it faces, how many screens stand on it.
    const DESKS: [(usize, [f32; 2], f32, i32); 4] = [(5, [-26.5, -84.6], 0., 2), (8, [-16., -76.], PI, 2), (10, [-7.5, -21.], 0., 2), (10, [-9., -61.6], 0., 3)];
    for (task, t) in m.tasks.iter().enumerate().filter(|(_, t)| matches!(t.goal, Goal::Use(_))) {
        for (_, desk, turn, screens) in DESKS.iter().filter(|d| d.0 == index && Vec2::from(d.1).distance(t.at.into()) < 2.5) {
            for k in 0..*screens {
                let turn = Quat::from_rotation_y(*turn);
                let at = ground(desk[0], desk[1]) + Vec3::Y * 1.08 + turn * Vec3::new((k as f32 - (screens - 1) as f32 / 2.) * 0.62, 0., -0.141);
                let screen = (Stagecraft, Thing::Monitor(task), NotShadowCaster, Mesh3d(props.cube.clone()), MeshMaterial3d(props.code.clone()));
                commands.spawn((screen, Transform::from_translation(at).with_rotation(turn).with_scale(Vec3::new(0.48, 0.3, 0.004))));
            }
        }
    }
    if index == 1 {
        let screen = (Stagecraft, Thing::Monitor(m.tasks.iter().position(|t| matches!(t.goal, Goal::Use(_))).unwrap()), Mesh3d(props.cube.clone()), MeshMaterial3d(props.code.clone()));
        commands.spawn((screen, Transform::from_xyz(82.52, 3.45, -61.).with_rotation(Quat::from_rotation_y(PI / 2.)).with_scale(Vec3::new(0.65, 0.45, 0.05))));
    }
    let mut thing = |kind: Option<Thing>, mesh: &Handle<Mesh>, material: &Handle<StandardMaterial>, at: Vec3, size: Vec3| {
        let mut e = commands.spawn((Stagecraft, Mesh3d(mesh.clone()), MeshMaterial3d(material.clone()), Transform::from_translation(at).with_scale(size)));
        if let Some(kind) = kind {
            e.insert(kind);
        }
    };
    let above = |x: f32, z: f32, h: f32| ground(x, z) + Vec3::Y * h;
    let ball = |r: f32| Vec3::splat(r);
    for (i, gate) in GATES.iter().enumerate().filter(|(_, g)| g.0 == index) {
        let up = if (gate.3)(run.task) { gate.2.y } else { 0. };
        thing(Some(Thing::Door(i)), &props.cube, &props.door, gate.1 + Vec3::Y * up, gate.2);
    }
    // What the objectives name lies there until it is taken.
    let paper = Vec3::new(0.24, 0.03, 0.32);
    match index {
        0 => {
            thing(Some(Thing::Light), &props.ball, &props.green, Vec3::new(45.2, elevation(44., -12.) + 2.02, -12.), ball(0.09));
            let (x, z) = m.tasks.iter().find(|t| t.goal == Goal::Use(0)).unwrap().at;
            thing(None, &props.cube, &props.wood, above(x, z, 0.86), Vec3::new(1.4, 0.06, 0.8));
            for (dx, dz) in [(-0.62, -0.34), (0.62, -0.34), (-0.62, 0.34), (0.62, 0.34)] {
                thing(None, &props.cube, &props.wood, ground(x, z) + Vec3::new(dx, 0.42, dz), Vec3::new(0.07, 0.84, 0.07));
            }
            thing(Some(Thing::Ledger), &props.cube, &props.book, ground(x, z) + Vec3::new(0.2, 0.915, 0.), Vec3::new(0.32, 0.05, 0.24));
        }
        1 => {
            thing(Some(Thing::Light), &props.ball, &props.green, above(75., -56., 1.65), ball(0.1));
            thing(None, &props.ball, &props.beacon, Vec3::new(75., 26.1, -57.33), ball(0.16));
        }
        2 => {
            thing(Some(Thing::Light), &props.ball, &props.beacon, above(-91., 18., 3.5), ball(0.16));
            // The flight recorder.
            let (x, z) = m.tasks.iter().find(|t| t.goal == Goal::Use(0)).unwrap().at;
            thing(Some(Thing::Ledger), &props.case, &props.shell, above(x, z, 0.16), Vec3::new(0.56, 0.32, 0.3));
        }
        3 => {
            thing(Some(Thing::Light), &props.ball, &props.green, above(78., 22.6, 1.45), ball(0.04));
            let (x, z) = m.tasks[6].at;
            thing(Some(Thing::Until(6)), &props.cube, &props.white, above(x, z, 0.4), Vec3::new(0.21, 0.012, 0.3));
        }
        5 => {
            let at = |i: usize| m.tasks[i].at;
            // The generator's light, the medical records, and the development records.
            thing(Some(Thing::Status(2)), &props.ball, &props.beacon, Vec3::new(18., 8.05, -17.), ball(0.1));
            thing(Some(Thing::Until(3)), &props.cube, &props.white, above(at(3).0 - 0.4, -84.5, 0.8), Vec3::new(0.24, 0.03, 0.32));
            thing(Some(Thing::Until(5)), &props.case, &props.shell, above(at(5).0 + 0.55, -104.6, 0.84), Vec3::new(0.42, 0.14, 0.3));
        }
        7 => {
            thing(Some(Thing::Until(4)), &props.cube, &props.white, above(39.6, -20., 0.8), paper);
            thing(Some(Thing::Until(5)), &props.case, &props.shell, above(46.2, -43.3, 0.82), Vec3::new(0.3, 0.07, 0.36));
        }
        8 => {
            thing(Some(Thing::Until(1)), &props.cube, &props.white, above(-16., -76.2, 0.8), paper);
            thing(Some(Thing::Status(3)), &props.ball, &props.beacon, above(21., -89.8, 1.7), ball(0.07));
            thing(Some(Thing::Until(5)), &props.case, &props.shell, above(-10., -97.9, 0.82), Vec3::new(0.26, 0.08, 0.18));
            // The release that David holds.
            thing(None, &props.cube, &props.steel, above(-61.62, -92.82, 1.45), Vec3::new(0.3, 0.62, 0.16));
            thing(None, &props.cube, &props.orange, above(-61.62, -93.03, 1.4), Vec3::new(0.035, 0.3, 0.05));
        }
        9 => {
            thing(Some(Thing::Until(2)), &props.cube, &props.white, above(-50.4, -4.5, 0.8), paper);
            thing(Some(Thing::Until(4)), &props.case, &props.shell, above(-43.8, -46.5, 0.84), Vec3::new(0.42, 0.14, 0.3));
        }
        10 => {
            thing(Some(Thing::Status(3)), &props.ball, &props.beacon, above(-7., -20.9, 0.84), ball(0.05));
            thing(Some(Thing::Until(3)), &props.case, &props.shell, above(37.4, -23., 1.45), Vec3::new(0.4, 0.3, 0.3));
            thing(Some(Thing::Until(4)), &props.case, &props.shell, above(-38., -62.9, 1.45), Vec3::new(0.34, 0.24, 0.06));
            thing(Some(Thing::Status(6)), &props.ball, &props.beacon, above(-8.4, -61.4, 0.84), ball(0.05));
        }
        11 => {
            thing(Some(Thing::Status(2)), &props.ball, &props.beacon, above(6.2, -19.2, 1.5), ball(0.07));
            thing(Some(Thing::Status(4)), &props.ball, &props.beacon, above(-14.4, -67.8, 0.84), ball(0.05));
            thing(Some(Thing::Until(6)), &props.case, &props.shell, above(-40.4, -82.4, 1.12), Vec3::new(0.5, 0.2, 0.36));
            // The command screens, dark once Horizon is offline.
            for i in 0..5 {
                let x = (i as f32 - 2.) * 3.9;
                thing(None, &props.cube, &props.dark, Vec3::new(x, 23.5, -99.5), Vec3::new(3.6, 2.1, 0.1));
                thing(Some(Thing::Live(5)), &props.cube, &props.screen, Vec3::new(x, 23.5, -99.43), Vec3::new(3.4, 1.9, 0.02));
            }
            for (x, side) in [(-21.6, 1.), (21.6, -1.)] {
                for z in [-89.5, -70.] {
                    thing(None, &props.cube, &props.dark, Vec3::new(x, 23.3, z), Vec3::new(0.1, 2.1, 3.6));
                    thing(Some(Thing::Live(5)), &props.cube, &props.screen, Vec3::new(x + side * 0.07, 23.3, z), Vec3::new(0.02, 1.9, 3.4));
                }
            }
        }
        6 => {
            let (x, z) = m.tasks[4].at;
            thing(Some(Thing::Until(4)), &props.case, &props.shell, above(x, z - 1.2, 0.62), Vec3::new(0.8, 0.44, 0.5));
            thing(Some(Thing::Status(7)), &props.ball, &props.beacon, above(-7.6, -102.92, 1.5), ball(0.06));
        }
        _ => {
            // Out of sight until the truck that carries it is a wreck: `show_things` brings it.
            thing(Some(Thing::Until(7)), &props.case, &props.shell, above(3., -96., -60.), Vec3::new(0.7, 0.34, 0.45));
            let arm = commands.spawn((Stagecraft, Thing::Gate, Visibility::default(), Transform::from_translation(above(-4.8, -99., 1.25)).with_rotation(Quat::from_rotation_z(0.42)))).id();
            for i in 0..11 {
                commands.spawn((Mesh3d(props.cube.clone()), MeshMaterial3d(if i % 2 == 0 { props.book.clone() } else { props.white.clone() }), Transform::from_xyz(0.45 + i as f32 * 0.86, 0., 0.).with_scale(Vec3::new(0.86, 0.13, 0.1)), ChildOf(arm)));
            }
            commands.spawn((Stagecraft, Thing::Search, SpotLight { color: Color::srgb_u8(0xff, 0xe6, 0xb0), intensity: 9_000_000., range: 75., outer_angle: 0.26, inner_angle: 0.12, shadow_maps_enabled: false, ..default() }, Transform::from_xyz(-10., 12.4, -104.4)));
        }
    }
    for (item, at) in run.items.clone() {
        lay(&mut commands, &assets, &props, item, at);
    }
}

/// Sends one more guard in, already looking for the player.
fn call_in(commands: &mut Commands, assets: &AssetServer, nav: &Nav, m: &Mission, at: Vec2, id: u32, player: Vec3) {
    let i = id % 3;
    let q = nav.free(at + Vec2::new(i as f32 * 1.4 - 1.4, (i % 2) as f32));
    let mut guard = Guard::new(id, q, 0., vec![], false);
    (guard.alert, guard.goal) = (Alert::Fight, player);
    spawn_soldier(commands, assets, Vec3::new(q.x, elevation(q.x, q.y), q.y), 0., id, m.side, Role::Guard(guard));
}

fn lay(commands: &mut Commands, assets: &AssetServer, props: &Props, item: Item, at: Vec2) {
    let (name, place) = match item {
        Item::Medkit => ("medkit", Transform::IDENTITY),
        // Guns lie on their side, on the ground or on top of the case.
        Item::Rounds => ("gun_ak", Transform::from_xyz(0., 0.05, 0.).with_rotation(Quat::from_rotation_z(PI / 2.)).with_scale(Vec3::splat(0.5))),
        Item::Gun(i) => (["gun_ak", "gun_ak", "gun_ak", "gun_mp5", "gun_m110", "gun_eagle", "gun_m1014", "gun_m249"][i], Transform::from_xyz(0., 0.3, 0.).with_rotation(Quat::from_rotation_y(PI / 2.) * Quat::from_rotation_z(PI / 2.)).with_scale(Vec3::splat(0.5))),
    };
    commands.spawn((Stagecraft, Pickup(item), Visibility::default(), Transform::from_xyz(at.x, elevation(at.x, at.y), at.y).with_rotation(Quat::from_rotation_y(at.x)))).with_children(|c| {
        c.spawn((WorldAssetRoot(assets.load(GltfAssetLabel::Scene(0).from_asset(format!("models/{name}.glb")))), place));
        c.spawn((Mesh3d(props.quad.clone()), MeshMaterial3d(props.glow.clone()), NotShadowCaster, Particle { life: f32::INFINITY, billboard: Some(0.), ..default() }, Transform::from_xyz(0., 0.3, 0.).with_scale(Vec3::splat(0.8))));
    });
}

/// Doing the current task, and the map and binoculars.
fn use_things(
    time: Res<Time>,
    keys: Res<ButtonInput<KeyCode>>,
    stage: Res<Stage>,
    assets: Res<AssetServer>,
    mut run: ResMut<Run>,
    mut game: ResMut<Game>,
    mut p: ResMut<Player>,
    mut fx: Fx,
    (things, arms): (Query<(Entity, &Thing, &Transform)>, Single<Entity, With<Arms>>),
    (mut saved, nav, mut radio): (ResMut<Saved>, Res<Nav>, ResMut<Radio>),
    machines: Query<&Machine>,
    soldiers: Query<(&Soldier, &GlobalTransform)>,
    charges: Query<(), With<machines::Charge>>,
    mut next: ResMut<NextState<Phase>>,
) {
    let run = &mut *run;
    let before = p.work;
    p.work = (p.work - time.delta_secs().min(0.05)).max(0.);
    if keys.just_pressed(KeyCode::KeyM) {
        (run.map, run.binos) = (!run.map, false);
    }
    if keys.just_pressed(KeyCode::KeyB) {
        (run.binos, run.map) = (!run.binos && p.driving.is_none(), false);
    }
    let m = stage.mission().unwrap();
    let Some(task) = m.tasks.get(run.task) else { return };
    let wrecks = run.wrecks.clone();
    let wreck = |tag: u8| wrecks.iter().find(|w| w.0 == tag).map(|w| w.1);
    if let Goal::Spot(Target::Guard(id)) | Goal::Search(id) | Goal::Down(id) = task.goal {
        if let Some((_, place)) = soldiers.iter().find(|(s, _)| matches!(&s.role, Role::Guard(g) if g.id == id)) {
            run.officer = place.translation().xz();
        } else if run.officer == Vec2::ZERO {
            run.officer = task.at.into();
        }
    }
    run.mark = match task.goal {
        Goal::Spot(Target::Guard(_)) | Goal::Search(_) | Goal::Down(_) => Some(run.officer.extend(0.).xzy()),
        Goal::Wreck(tag) | Goal::Spot(Target::Machine(tag)) => machines.iter().find(|x| x.tag == tag).map(|x| x.at),
        // What the truck carried lies behind its wreck.
        Goal::Use(tag @ 1..) => wrecks.iter().find(|w| w.0 == tag).map(|w| nav.free(w.1.xz() - machines::ahead(w.2) * 4.9).extend(0.).xzy()),
        Goal::Mount => machines.iter().find(|x| x.kind == Kind::Jeep && x.tag == 2).map(|x| x.at),
        _ => None,
    }
    .map_or(task.at.into(), |q| q.xz());
    let near = match task.goal {
        Goal::Spot(_) => {
            let to = Vec3::new(run.mark.x, elevation(run.mark.x, run.mark.y) + 1.1, run.mark.y) - p.eye();
            let (far, look) = (to.length(), Quat::from_euler(EulerRot::YXZ, p.yaw, p.pitch, 0.) * Vec3::NEG_Z);
            // The thing itself may be solid, so the line only has to get close to it.
            far < task.radius() * if run.binos { 3. } else { 1. } && to.normalize_or_zero().dot(look) > 0.985 && nav.ray(p.eye(), to.normalize_or_zero(), far, false) > far - 3.5
        }
        Goal::Search(id) => run.dead.contains(&id) && p.at.xz().distance(run.mark) <= task.radius(),
        _ => p.at.xz().distance(run.mark) <= task.radius(),
    };
    let jeep = machines.iter().find(|x| x.kind == Kind::Jeep && x.burning.is_none() && x.at.distance(p.at) < 3.4 && x.speed.abs() < 3.);
    let usable = near && p.driving.is_none() && !p.airborne;
    run.prompt = if p.driving.is_some() {
        jeep.map(|_| "PRESS E TO GET OUT")
    } else if p.behind {
        Some("PRESS V FOR A SILENT TAKEDOWN")
    } else if usable && task.prompt.is_some() && (charges.is_empty() || !matches!(task.goal, Goal::Wreck(_))) {
        task.prompt
    } else {
        jeep.map(|_| DRIVE).or(run.body)
    };
    let mut pressed = usable && task.prompt.is_some() && keys.just_pressed(KeyCode::KeyE);
    let here = Vec3::new(run.mark.x, elevation(run.mark.x, run.mark.y), run.mark.y);
    let says = |word: &str| task.prompt.is_some_and(|t| t.starts_with(&format!("PRESS E TO {word}")));
    if matches!(task.goal, Goal::Use(_) | Goal::Search(_) | Goal::Free | Goal::Power | Goal::Cameras | Goal::Wreck(_) | Goal::Charge(_)) && !says("LEAVE") {
        // Done by hand: E starts it, and it counts once the hand has finished.
        if pressed && p.work == 0. && p.heal == 0. && p.nade == 0. {
            let near = things.iter().filter(|t| t.2.translation.distance(p.at) < 3.2 && !matches!(t.1, Thing::Door(_) | Thing::Search | Thing::Gate));
            let near = near.min_by(|a, b| a.2.translation.distance(here).total_cmp(&b.2.translation.distance(here))).map(|t| t.2.translation);
            p.work_at = match task.goal {
                Goal::Search(_) => here + Vec3::Y * 0.25,
                Goal::Wreck(_) | Goal::Charge(_) => p.at + (here - p.at).normalize_or_zero() * 0.6 + Vec3::Y * 0.06,
                Goal::Free => Vec3::new(run.pilot.x, elevation(run.pilot.x, run.pilot.y) + 1.25, run.pilot.y),
                _ => near.unwrap_or(here + Vec3::Y * 1.15),
            };
            p.doing = match task.goal {
                Goal::Wreck(_) | Goal::Charge(_) => Act::Place,
                Goal::Search(_) => Act::Take,
                _ if says("TAKE") => Act::Take,
                Goal::Power | Goal::Free => Act::Pull,
                _ if ["START", "LIFT", "OPEN"].into_iter().any(says) => Act::Pull,
                _ => Act::Press,
            };
            // A computer: the eyes go down to its screen.
            let screen = things.iter().filter(|t| *t.1 == Thing::Monitor(run.task)).min_by(|a, b| a.2.translation.distance(here).total_cmp(&b.2.translation.distance(here)));
            p.desk = screen.map(|(_, _, t)| {
                p.work_at = t.translation;
                Transform::from_translation(t.translation + t.rotation * Vec3::new(0., -0.02, 0.4 * t.scale.x / 0.49)).with_rotation(t.rotation)
            });
            p.work_for = if p.desk.is_some() { DECODE } else { WORK };
            (p.work, p.reload, p.aim) = (p.work_for, 0., 0.);
        }
        pressed = before > p.worked() && p.work <= p.worked();
        if p.work > 0. {
            run.prompt = None;
        }
        if p.work > 0. && p.doing == Act::Press {
            // A click for each tap of the finger.
            let tap = |left: f32| ((p.hand_at(left) - 0.24) / 0.4 * 3. - 0.5).floor() as i32;
            if tap(before) != tap(p.work) && (0..3).contains(&tap(p.work)) {
                fx.play("empty", 0.22, 1.7);
            }
        }
        if pressed && p.doing == Act::Pull {
            fx.play(if matches!(task.goal, Goal::Free) { "mag_out" } else { "bolt_pull" }, 0.6, 0.8);
        }
        if pressed && p.doing == Act::Take {
            // What lay there is in the hand now.
            if let Some((e, _, t)) = things.iter().find(|t| matches!(t.1, Thing::Until(n) if *n == run.task) || *t.1 == Thing::Ledger) {
                fx.commands.entity(e).remove::<Thing>().insert((InHand::Taken(t.scale * (0.13 / t.scale.max_element()).min(1.)), ChildOf(*arms), NoFrustumCulling, NotShadowCaster));
            }
        }
    }
    let stays = m.friend.is_some_and(|f| m.waits(f.0, run.task).is_some_and(|s| run.task > s.1));
    let with_pilot = !run.pilot_free || stays || run.pilot.distance(run.mark) < 12. && !((stage.0, run.task) == (Some(HELD), 7) && run.pilot.x > GATES[2].1.x - 1.5);
    let done = match task.goal {
        Goal::Wreck(tag) => {
            if pressed && wreck(tag).is_none() && charges.is_empty() {
                machines::plant(&mut fx.commands, &assets, p.at + (here - p.at).normalize_or_zero() * 0.6, 7., 1.6);
                fx.play("mag_in", 0.6, 0.9);
                run.say("CHARGE SET. GET CLEAR");
            }
            wreck(tag).is_some()
        }
        Goal::Charge(fuse) if pressed => {
            machines::plant(&mut fx.commands, &assets, p.at + (here - p.at).normalize_or_zero() * 0.5, fuse, 1.8);
            fx.play("mag_in", 0.6, 0.9);
            true
        }
        Goal::Reach => near && with_pilot,
        Goal::Evade => near && with_pilot,
        Goal::Down(id) => run.dead.contains(&id),
        Goal::Clear(wide) => near && !soldiers.iter().any(|(s, at)| s.hostile() && at.translation().xz().distance(run.mark) < wide),
        // What is already destroyed needs no more looking for.
        Goal::Spot(Target::Machine(tag)) => pressed || wreck(tag).is_some(),
        Goal::Mount => p.driving.is_some() && with_pilot,
        Goal::Drive => near && p.driving.is_some() && with_pilot,
        Goal::Hold(seconds) => {
            run.hold = (run.hold.0 + if near && with_pilot { time.delta_secs().min(0.05) } else { 0. }, seconds);
            run.hold.0 >= seconds
        }
        Goal::Last(seconds) => {
            run.hold = (run.hold.0 + time.delta_secs().min(0.05), seconds);
            if !run.late && run.hold.0 > seconds - 11.5 {
                run.late = true;
                radio.after(stage.0.unwrap(), LATE + run.task);
            }
            run.hold.0 >= seconds && radio.quiet()
        }
        Goal::Board => pressed && with_pilot,
        _ => pressed,
    };
    if !done {
        return;
    }
    match task.goal {
        Goal::Power => {
            (run.power, run.alarm) = (false, false);
            fx.play_at("bolt", here + Vec3::Y, 0.8, 5.);
        }
        Goal::Cameras => {
            run.eyes_off = true;
            fx.play("camera_off", 0.6, 1.);
        }
        Goal::Use(_) | Goal::Search(_) | Goal::Free => fx.play("mag_out", 0.7, 0.8),
        Goal::Spot(_) => fx.play("camera_off", 0.35, 1.6),
        _ => {}
    }
    run.task += 1;
    if run.task == m.tasks.len() {
        run.prompt = None;
        radio.after(stage.0.unwrap(), run.task);
        if stage.0 == Some(5) {
            // The helicopter that comes is not the one that was promised.
            machines::spawn(&mut fx.commands, &assets, &gunship(9, task.at.0, task.at.1, 0), None, 0);
        }
        next.set(Phase::Outro);
        return;
    }
    game.say("OBJECTIVE COMPLETE", m.tasks[run.task].text);
    if (stage.0, run.task) == (Some(COUNT - 1), 6) {
        // The screens go dark, and for a few seconds nobody says anything.
        game.say("HORIZON NETWORK OFFLINE", m.tasks[run.task].text);
        radio.silence(5.);
    }
    if (stage.0, run.task) == (Some(9), 7) {
        game.say("02:17:43", m.tasks[run.task].text);
    }
    radio.after(stage.0.unwrap(), run.task);
    run.pilot_free |= m.joins > 0 && run.task >= m.joins;
    if task.goal == Goal::Free {
        run.pilot_free = true;
        game.say(match m.friend.map(|f| f.0) { Some(Who::Noah) => "PILOT FREED", Some(Who::Tanya) => "TANYA FREED", _ => "DR. MARKOVIC FREED" }, m.tasks[run.task].text);
    }
    if matches!(task.goal, Goal::Charge(_)) {
        game.say("CHARGE SET", "GET CLEAR");
    }
    let holding = m.tasks[run.task].goal.stand().is_some();
    for (_, at, count) in m.ambush.iter().filter(|a| a.0 == run.task) {
        run.dropped.push((Vec2::from(*at), *count));
    }
    if holding {
        // The last stand: everyone left comes for the landing place.
        run.reinforce = run.reinforce.min(6.);
        fx.play("radio", 0.7, 1.);
    }
    run.hold = if m.tasks[run.task].goal == Goal::Board { run.hold } else { (0., 0.) };
    run.say("CHECKPOINT");
    let mut kept = run.clone();
    if let Goal::Charge(_) = task.goal {
        kept.fires.push(here);
    }
    note_place(&stage, &game, &p, kept, &nav, &mut saved);
}
/// Makes a checkpoint of how things stand.
pub fn note_place(stage: &Stage, game: &Game, p: &Player, mut run: Run, nav: &Nav, saved: &mut Saved) {
    (run.fresh, run.noises, run.shouts) = (true, vec![], vec![]);
    let mut player = p.clone();
    if player.driving.is_some() {
        player.leave_vehicle(nav, p.at, p.yaw);
    }
    player.work = 0.;
    let c = Checkpoint { mission: stage.0.unwrap(), game: game.clone(), player, run };
    keep("checkpoint.txt", &c.write());
    *saved = Saved { at: Some(c), live: true };
}

/// Goes back to the last finished task. The guards killed since stay down, and what was picked up stays gone.
pub fn restore(commands: &mut Commands, saved: &Saved, now: &Run) {
    let Some(c) = &saved.at else { return };
    let mut run = c.run.clone();
    (run.dead, run.items, run.eyes, run.officer) = (now.dead.clone(), now.items.clone(), now.eyes.clone(), now.officer);
    commands.insert_resource(run);
    commands.insert_resource(c.game.clone());
    commands.insert_resource(c.player.clone());
}

fn tick(
    time: Res<Time>,
    stage: Res<Stage>,
    assets: Res<AssetServer>,
    nav: Res<Nav>,
    props: Res<Props>,
    mut run: ResMut<Run>,
    mut game: ResMut<Game>,
    mut p: ResMut<Player>,
    mut fx: Fx,
    mut soldiers: Query<(&mut Soldier, &GlobalTransform)>,
    sirens: Query<Entity, With<Siren>>,
    mut puff: Local<f32>,
) {
    let dt = time.delta_secs().min(0.05);
    let m = stage.mission().unwrap();
    let run = &mut *run;
    run.toast.1 = (run.toast.1 - dt).max(0.);
    let base = (m.posts.len() + m.routes.len() + m.towers.len()) as u32;
    if run.task >= run.placed {
        // The machines that belong to this objective, and at a checkpoint also those before it.
        for unit in m.units.iter().filter(|u| (run.placed..=run.task).contains(&u.from)) {
            let wreck = run.wrecks.iter().find(|w| w.0 == unit.tag && unit.tag > 0).map(|w| (w.1, w.2));
            let body = machines::spawn(&mut fx.commands, &assets, unit, wreck, 0);
            if stage.0 >= Some(3) && unit.kind != Kind::Heli && wreck.is_none() {
                machines::headlights(&mut fx.commands, body, unit.kind == Kind::Truck);
            }
        }
        for (who, (x, z), face, _) in m.extras.iter().filter(|e| (run.placed..=run.task).contains(&e.3)) {
            spawn_soldier(&mut fx.commands, &assets, Vec3::new(*x, elevation(*x, *z), *z), *face, 2, m.side, Role::Friend(*who));
        }
        run.placed = run.task + 1;
    }
    for (at, count) in std::mem::take(&mut run.dropped) {
        for i in 0..count {
            call_in(&mut fx.commands, &assets, &nav, m, at, base + run.reinforced + i, p.at);
        }
        (run.reinforced, game.alive) = (run.reinforced + count, game.alive + count);
    }
    for (mut s, _) in &mut soldiers {
        let (up, rifle) = (!s.alive(), s.dropped());
        let Role::Guard(g) = &mut s.role else { continue };
        if up && !g.counted {
            g.counted = true;
            run.dead.insert(g.id);
        }
        if let Some(mut at) = rifle.filter(|_| !g.searched) {
            // A fallen guard leaves their rifle, below the ladder if they stood on a tower.
            g.searched = true;
            if g.fixed {
                if let Some(l) = nav.ladders.iter().min_by(|a, b| a.at.distance(at).total_cmp(&b.at.distance(at))) {
                    at = l.at + l.out * 1.2;
                }
            }
            run.items.push((Item::Rounds, at));
            lay(&mut fx.commands, &assets, &props, Item::Rounds, at);
        }
    }
    if std::mem::take(&mut run.raise) && run.power && !run.alarm {
        (run.alarm, run.alarms, run.reinforce) = (true, run.alarms + 1, 10.);
        game.say("ALARM", "REINFORCEMENTS ARE COMING");
        for (mut s, place) in &mut soldiers {
            if let Role::Guard(g) = &mut s.role {
                if g.alert == Alert::Calm && place.translation().distance(p.at) < 75. {
                    g.investigate(p.at);
                }
            }
        }
    }
    // Reinforcements come by truck: while the alarm runs, and for the last stand whether it runs or not.
    let power = m.tasks.iter().find(|t| t.goal == Goal::Power);
    let holding = m.tasks.get(run.task).is_some_and(|t| t.goal.stand().is_some());
    if run.alarm || holding {
        run.reinforce -= dt;
        if run.reinforce <= 0. && run.sent < 5 {
            (run.reinforce, run.sent) = (if holding { 24. } else { 45. }, run.sent + 1);
            let unit = Unit { kind: Kind::Truck, tag: 0, at: (0., 0.), yaw: 0., job: Job::Drive { road: m.carrier, start: 0., around: false }, from: 0 };
            machines::spawn(&mut fx.commands, &assets, &unit, None, 4);
            // Where no switch ends the alarm, each one brings a single truck.
            run.alarm &= power.is_some();
        }
    }
    if let (true, Some(power)) = (run.alarm, power) {
        if sirens.is_empty() {
            let (x, z) = power.at;
            fx.commands.spawn((
                Siren,
                Stagecraft,
                Loud(4.),
                AudioPlayer::new(assets.load::<AudioSource>("sounds/siren.ogg")),
                PlaybackSettings { mode: PlaybackMode::Loop, volume: Volume::Linear(4.), spatial: true, ..default() },
                Transform::from_xyz(x, elevation(x, z) + 8., z),
            ));
        }
    } else {
        for siren in &sirens {
            fx.commands.entity(siren).try_despawn();
        }
    }
    // The prison and the mountain come down while the player runs.
    if (stage.0 == Some(HELD) || stage.0 == Some(COUNT - 1)) && run.task == 7 {
        run.tremor -= dt;
        if run.tremor <= 0. {
            run.tremor = 3.5 + fx.dice.roll() * 4.;
            p.jolt(1.1);
            let name = fx.take("boom", 2);
            fx.play(&name, 0.35, 0.55);
            for _ in 0..7 {
                let q = p.at + Vec3::new(fx.dice.roll() - 0.5, 0., fx.dice.roll() - 0.5) * 9.;
                fx.plume(q + Vec3::Y * 3.1, LinearRgba::new(0.34, 0.33, 0.31, 0.34), -0.9, 0.35);
            }
        }
    }
    *puff -= dt;
    if *puff <= 0. {
        *puff = 0.2;
        if stage.0 == Some(3) && run.power {
            fx.plume(Vec3::new(84., 4.6, 34.), LinearRgba::new(0.55, 0.58, 0.62, 0.16), 1.3, 0.3);
        }
    }
}

fn collect(mut commands: Commands, time: Res<Time>, mut run: ResMut<Run>, mut p: ResMut<Player>, mut fx: Fx, mut pickups: Query<(Entity, &Pickup, &mut Transform)>) {
    for (entity, pickup, mut t) in &mut pickups {
        if pickup.0 == Item::Medkit {
            t.rotate_y(time.delta_secs() * 1.2);
        }
        let at = t.translation;
        if p.driving.is_some() || at.xz().distance(p.at.xz()) > 1.4 || (at.y - p.at.y).abs() > 1.2 || (pickup.0 == Item::Medkit && p.health >= 100.) || p.heal > 0. || p.grab > 0. || p.nade > 0. || p.work > 0. || p.reload > 0. || p.stab > 0. {
            continue;
        }
        match pickup.0 {
            Item::Medkit => {
                // The hand does the rest: see `Player::heal`.
                p.heal = HEAL;
                run.say("+50 HEALTH");
            }
            Item::Rounds => {
                let new = !p.owned[2];
                p.take(2, 30);
                run.say(if new { "AKM: PRESS 3" } else { "+30 RIFLE ROUNDS" });
            }
            Item::Gun(slot) => {
                p.take(slot, match slot { 4 => 40, 5 | 6 => 28, 7 => 100, _ => 90 });
                p.reserve[0] += 60;
                p.reserve[1] += 30;
                p.grenades = (p.grenades + 2).min(6);
                (p.smokes, p.flashes) = ((p.smokes + 1).min(4), (p.flashes + 1).min(4));
                run.say(&format!("{}: PRESS {}", GUNS[slot].label, slot + 1));
            }
        }
        if pickup.0 != Item::Medkit {
            p.grab = GRAB;
        }
        fx.play("mag_in", 0.5, 1.3);
        run.items.retain(|(i, q)| *i != pickup.0 || q.distance(at.xz()) > 0.05);
        commands.entity(entity).try_despawn();
    }
}

/// Marks the guards the player has actually seen, for the radar and the map.
fn spot(time: Res<Time>, nav: Res<Nav>, run: Res<Run>, p: Res<Player>, mut soldiers: Query<(&mut Soldier, &GlobalTransform)>, mut wait: Local<f32>) {
    *wait -= time.delta_secs();
    if *wait > 0. {
        return;
    }
    *wait = 0.25;
    let (eye, look) = (p.eye(), Quat::from_euler(EulerRot::YXZ, p.yaw, p.pitch, 0.) * Vec3::NEG_Z);
    let (far, narrow) = if run.binos { (260., 0.985) } else { (90., 0.76) };
    for (mut s, place) in &mut soldiers {
        let head = place.translation() + Vec3::Y * 1.5;
        let Role::Guard(g) = &mut s.role else { continue };
        if !g.spotted && head.distance(eye) < far && (head - eye).normalize().dot(look) > narrow && nav.clear_line(eye, head) {
            g.spotted = true;
        }
    }
}

/// What the computer beside the player shows: a blinking cursor, the work, and a tick when it is done.
fn run_screens(p: Res<Player>, run: Res<Run>, game: Res<Game>, props: Res<Props>, mut materials: ResMut<Assets<StandardMaterial>>, mut shown: Local<u32>, things: Query<(&Thing, &Transform)>) {
    let Some(task) = things.iter().find_map(|(thing, t)| if let Thing::Monitor(n) = thing && t.translation.distance(p.at) < 9. { Some(*n) } else { None }) else { return };
    let page = if p.work > 0. && p.desk.is_some() {
        2 + (((1. - p.work / p.work_for) / 0.82 * 12.) as u32).min(12)
    } else if run.task > task {
        14
    } else {
        (game.played * 1.8) as u32 % 2
    };
    if page != *shown && let Some(mut m) = materials.get_mut(&props.code) {
        *shown = page;
        m.uv_transform = bevy::math::Affine2::from_scale_angle_translation(Vec2::new(0.25, -0.25), 0., Vec2::new((page % 4) as f32, (page / 4 + 1) as f32) * 0.25);
    }
}

fn show_things(mut commands: Commands, p: Res<Player>, time: Res<Time>, radio: Res<Radio>, mut fx: Fx, run: Res<Run>, game: Res<Game>, stage: Res<Stage>, props: Res<Props>, mut things: Query<(Entity, &Thing, &mut Transform)>) {
    let used = stage.mission().is_some_and(|m| m.used(&run));
    for (entity, thing, mut t) in &mut things {
        match thing {
            Thing::Light if !run.power => {
                commands.entity(entity).insert(MeshMaterial3d(props.dead.clone()));
            }
            // Not while the hand is still at it: `use_things` puts it there.
            Thing::Ledger if used && p.work <= 0. => commands.entity(entity).try_despawn(),
            Thing::Until(n) if run.task > *n && p.work <= 0. => commands.entity(entity).try_despawn(),
            Thing::Until(n) if run.task == *n && stage.mission().is_some_and(|m| matches!(m.tasks[*n].goal, Goal::Use(1..))) => {
                t.translation = Vec3::new(run.mark.x, elevation(run.mark.x, run.mark.y) + 0.17, run.mark.y);
            }
            Thing::Gate if !run.power => {
                let left = t.rotation.to_euler(EulerRot::XYZ).2;
                t.rotation = Quat::from_rotation_z((left - time.delta_secs() * 0.5).max(0.));
            }
            Thing::Status(n) if run.task >= *n => {
                commands.entity(entity).insert(MeshMaterial3d(props.green.clone())).remove::<Thing>();
            }
            Thing::Live(n) if run.task > *n => {
                commands.entity(entity).insert(MeshMaterial3d(props.dark.clone())).remove::<Thing>();
            }
            Thing::Door(i) => {
                let gate = &GATES[*i];
                let open = (gate.3)(run.task) || gate.0 == HELD && !radio.quiet();
                let to = gate.1.y + if open { gate.2.y } else { 0. };
                let from = t.translation.y;
                t.translation.y = from.move_towards(to, time.delta_secs() * if to < from { 5. } else { 1.1 });
                if from > to && t.translation.y == to {
                    fx.play_at("crash", gate.1, 1., 14.);
                }
            }
            Thing::Search => {
                let aim = Vec3::new((game.played * 0.7).sin() * 10., 3.5, -110. + (game.played * 0.5).cos() * 7.);
                t.look_at(aim, Vec3::Y);
            }
            _ => {}
        }
    }
}

fn hush(mut commands: Commands, sirens: Query<Entity, With<Siren>>, mut run: ResMut<Run>) {
    for siren in &sirens {
        commands.entity(siren).try_despawn();
    }
    (run.map, run.binos) = (false, false);
}

/// Seconds a camera scene has run.
#[derive(Resource, Default)]
pub struct Scene(pub f32);
/// When the first and the second picture of the way in end, and how long the last one takes. The waves have no objective to show.
pub const SHOTS: [f32; 2] = [3.4, 6.2];
const DROP: f32 = 2.3;
pub fn intro(stage: &Stage) -> f32 {
    SHOTS[stage.0.is_some() as usize] + DROP
}

fn aim_camera(view: &mut (Mut<Transform>, Mut<Projection>), from: Vec3, to: Vec3, fov: f32) {
    *view.0 = Transform::from_translation(from).looking_at(to, Vec3::Y);
    if let Projection::Perspective(lens) = &mut *view.1 {
        lens.fov = fov.to_radians();
    }
}
/// The best of eight places around a spot to film it from: the first with a clear view, or the least hidden.
/// With something to show `beyond` the spot, places on the far side of it from there win.
fn vantage(nav: &Nav, target: Vec3, away: f32, up: f32, beyond: Option<Vec3>) -> Vec3 {
    let mut best = (-9., Vec3::ZERO);
    for i in 0..8 {
        let a = 0.4 + i as f32 * FRAC_PI_4;
        let (x, z) = (target.x + a.sin() * away, target.z + a.cos() * away);
        let at = Vec3::new(x, elevation(x, z).max(target.y - 1.) + up, z);
        let to = at - target;
        // What stands on the spot itself, like the helicopter, does not count as in the way.
        let look = |up: f32| {
            let to = target + Vec3::Y * up - at;
            (nav.ray(at, to.normalize(), to.length(), false) + 7.).min(to.length()) / to.length()
        };
        let side = to.normalize().cross(Vec3::Y).normalize();
        let room = nav.ray(at, side, 5., false).min(nav.ray(at, -side, 5., false)) / 5.;
        let open = 2. * look(0.) + look(9.) + room - beyond.map_or(0., |b| to.xz().normalize().dot((b - target).xz().normalize()));
        if open > best.0 + 0.01 {
            best = (open, at);
        }
    }
    best.1
}
/// The way in: over the place, on to the first objective, then down into the player's own eyes.
fn intro_camera(
    mut fx: Fx,
    time: Res<Time>,
    (stage, nav, calm): (Res<Stage>, Res<Nav>, Res<Calm>),
    scene: Option<ResMut<Scene>>,
    mut p: ResMut<Player>,
    keys: Res<ButtonInput<KeyCode>>,
    buttons: Res<ButtonInput<MouseButton>>,
    view: Single<(&mut Transform, &mut Projection), With<View>>,
    mut next: ResMut<NextState<Phase>>,
) {
    let Some(mut scene) = scene else {
        fx.commands.init_resource::<Scene>();
        return;
    };
    scene.0 += time.delta_secs().min(0.05);
    let still = |v: f32| if calm.0 { 0. } else { v };
    let t = scene.0;
    let mut view = view.into_inner();
    if t < SHOTS[0] {
        let [x, y, z, yaw, pitch] = stage.0.map_or(CHECKPOINT, |i| VIEWS[i]);
        let turn = Quat::from_euler(EulerRot::YXZ, yaw + still(t / SHOTS[0] - 0.5) * 0.12, pitch, 0.);
        let at = Vec3::new(x, y, z) + turn * Vec3::new(still(t) * 0.6, 0., -still(t) * 1.5);
        aim_camera(&mut view, at, at + turn * Vec3::NEG_Z, 48.);
    } else if let (true, Some(m)) = (t < SHOTS[1], stage.mission()) {
        let (x, z) = m.sight().at;
        let target = Vec3::new(x, elevation(x, z) + 1.2, z);
        let from = vantage(&nav, target, 11., 4.5, None);
        let side = (target - from).cross(Vec3::Y).normalize();
        aim_camera(&mut view, from + side * still(t - SHOTS[0] - 1.4) * 0.7, target, 46.);
    } else {
        let run = if stage.0.is_some() { t - SHOTS[1] } else { t - SHOTS[0] };
        let share = if calm.0 { 1. } else { smoothstep(run, 0., DROP) };
        let (eye, turn) = (p.eye(), Quat::from_euler(EulerRot::YXZ, p.yaw, p.pitch, 0.));
        // From above and behind, as far as whatever stands there allows.
        let out = turn * Vec3::new(1.2, 3.4, 6.5);
        let room = (nav.ray(eye, out.normalize(), out.length(), false) - 0.4).clamp(0., out.length());
        let at = eye + out.normalize() * room * (1. - share);
        *view.0 = Transform::from_translation(at).with_rotation(turn * Quat::from_rotation_x(-0.3 * (1. - share)));
        if let Projection::Perspective(lens) = &mut *view.1 {
            lens.fov = (50. + (fx.level.view - 50.) * share).to_radians();
        }
    }
    let skip = t > 0.3 && (keys.get_just_pressed().next().is_some() || buttons.get_just_pressed().next().is_some());
    if t > intro(&stage) || skip {
        fx.commands.remove_resource::<Scene>();
        p.drawing = 0.35;
        fx.play("draw", 0.5, 1.);
        next.set(Phase::Playing);
    }
}

pub fn finish(stage: Res<Stage>, run: Res<Run>, game: Res<Game>, mut progress: ResMut<Progress>, mut saved: ResMut<Saved>, mut p: ResMut<Player>, mut commands: Commands) {
    let (Some(i), Some(m)) = (stage.0, stage.mission()) else { return };
    commands.init_resource::<Scene>();
    // Jeep and helicopter answer to the same key: whoever boards does not sit in the jeep.
    if m.tasks.last().unwrap().goal != Goal::Drive {
        p.driving = None;
    }
    progress.stars[i] = progress.stars[i].max(run.rating(m, game.played));
    progress.total += game.played;
    keep("progress.txt", &progress.write());
    if saved.at.as_ref().is_some_and(|c| c.mission == i) {
        *saved = default();
        keep("checkpoint.txt", "");
    }
}
/// The last mission does not end with the helicopter: when the news begins, the cemetery, the falcon, the two walking away, the title, the recovery node, and the end.
pub const CLOSING: [f32; 7] = [9., 27., 41., 48., 57., 64., 74.];
/// How far the way out runs before it waits for the last words.
pub const TALK: f32 = 7.;
/// A mission ends on a slow rise over the way out; the last one stays on it for the closing title.
fn outro_camera(
    mut commands: Commands,
    time: Res<Time>,
    stage: Res<Stage>,
    mut scene: ResMut<Scene>,
    nav: Res<Nav>,
    mut game: ResMut<Game>,
    keys: Res<ButtonInput<KeyCode>>,
    view: Single<(&mut Transform, &mut Projection), With<View>>,
    mut next: ResMut<NextState<Phase>>,
    calm: Res<Calm>,
    p: Res<Player>,
    machines: Query<(Entity, &Machine)>,
    mut radio: ResMut<Radio>,
) {
    let before = scene.0;
    scene.0 += time.delta_secs();
    if stage.0 == Some(COUNT - 1) {
        if !radio.quiet() {
            // Each scene lasts for as long as anyone is talking.
            scene.0 = scene.0.min(CLOSING.into_iter().find(|c| *c > before).unwrap_or(99.) - 0.9);
        }
        let t = scene.0;
        for (at, lines) in [(CLOSING[1] + 4.6, GRAVE), (CLOSING[2] + 4., FALCON), (CLOSING[5] + 3.6, NODE)] {
            if before < at && t >= at {
                radio.after(COUNT - 1, lines);
            }
        }
        if t > CLOSING[6] || (t > 0.5 && keys.any_just_pressed([KeyCode::Escape, KeyCode::Enter, KeyCode::Space])) {
            commands.remove_resource::<Scene>();
            game.over = Some(true);
            next.set(Phase::Over);
            return;
        }
        // The cemetery has its own cameras.
        if t > CLOSING[0] + 1. {
            return;
        }
    } else if !radio.quiet() {
        scene.0 = scene.0.min(TALK);
    }
    let Some(m) = stage.mission() else { return };
    // From the edge of the landing place, following the helicopter up and away.
    let (x, z) = m.tasks.last().unwrap().at;
    let pad = Vec3::new(x, elevation(x, z) + 2., z);
    let from = match m.tasks.last().unwrap().goal {
        // On the road behind the jeep, which drives off into the storm.
        Goal::Drive => {
            let way = road(crate::machines::AWAY);
            let near = (0..way.len()).min_by(|a, b| way[*a].distance(pad.xz()).total_cmp(&way[*b].distance(pad.xz()))).unwrap_or(0);
            let q = way[..=near].iter().rev().find(|q| q.distance(pad.xz()) > 9.).copied().unwrap_or(pad.xz());
            Vec3::new(q.x, elevation(q.x, q.y) + 3., q.y)
        }
        // Among those who wait, well inside the clearing.
        Goal::Hold(_) => vantage(&nav, pad, 7., 0.2, None),
        // Chosen with a lower look: the solid part of a heap reaches only half its height.
        _ => vantage(&nav, pad - Vec3::Y * 1.5, 21., 2.2, None) + Vec3::Y,
    };
    // The helicopter that takes them out, the jeep they drive, or the gunship that comes for them.
    let last = |x: &Machine| x.tag == 9 && x.kind == Kind::Heli;
    let craft = machines.iter().find(|(e, x)| x.leaving() || p.driving == Some(*e) || last(x)).map_or(pad, |(_, x)| x.at + Vec3::Y * 1.8);
    let rise = if calm.0 { 0. } else { smoothstep(scene.0, 0., 8.) * 3. };
    aim_camera(&mut view.into_inner(), from + Vec3::Y * rise, craft, 50.);
    if stage.0 == Some(COUNT - 1) {
        return;
    }
    if scene.0 > 10. || (scene.0 > 0.5 && keys.any_just_pressed([KeyCode::Escape, KeyCode::Enter, KeyCode::Space])) {
        commands.remove_resource::<Scene>();
        game.over = Some(true);
        next.set(Phase::Over);
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn progress_survives_the_file() {
        let p = Progress { stars: [3, 1, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0], total: 512.5 };
        assert_eq!(Progress::parse(&p.write()), p);
        assert_eq!(p.done(), 3);
        // Missions may be finished in any order, and nonsense counts as not done.
        assert_eq!(Progress::parse("0 0 3 0").done(), 3);
        assert_eq!(Progress::parse("3 0 9 x 2 1 1 NaN"), Progress { stars: [3, 0, 3, 0, 2, 1, 1, 0, 0, 0, 0, 0], total: 0. });
        // From when there were five missions.
        assert_eq!(Progress::parse("2 2 2 2 1 1772.5"), Progress { stars: [2, 2, 2, 2, 1, 0, 0, 0, 0, 0, 0, 0], total: 1772.5 });
        // From when there were seven.
        assert_eq!(Progress::parse("2 2 2 2 1 3 2 1900.25"), Progress { stars: [2, 2, 2, 2, 1, 3, 2, 0, 0, 0, 0, 0], total: 1900.25 });
        assert_eq!(Progress::parse(""), Progress::default());
    }
    #[test]
    fn a_checkpoint_survives_the_file() {
        let run = Run { task: 3, alarm: true, alarms: 2, fired: 40, hits: 21, reinforce: 12.5, reinforced: 4, sent: 1, pilot_free: true, pilot: Vec2::new(-3.5, 8.), officer: Vec2::new(4., -9.5), dead: [1, 7, 12].into(), eyes: [2].into(), wrecks: vec![(2, Vec3::new(1., 2.5, -3.), 0.5)], fires: vec![Vec3::ONE], hold: (3., 60.), items: vec![(Item::Medkit, Vec2::ONE), (Item::Gun(5), Vec2::NEG_X)], ..default() };
        let mut player = Player::default();
        (player.at, player.yaw, player.health, player.slot, player.grenades) = (Vec3::new(12.25, 0., -40.5), 1.25, 63.5, 5, 1);
        player.take(5, 14);
        let c = Checkpoint { mission: 2, game: Game { kills: 9, played: 312.75, ..default() }, player, run };
        let back = Checkpoint::parse(&c.write()).unwrap();
        assert_eq!((back.mission, back.run.task, back.run.items.len(), back.run.dead.len()), (2, 3, 2, 3));
        assert_eq!(back.run.officer, c.run.officer);
        assert_eq!((back.player.at, back.player.reserve, back.run.wrecks.clone()), (c.player.at, c.player.reserve, c.run.wrecks.clone()));
        // Sets have no order, so the lines are compared without it.
        let sorted = |c: &Checkpoint| { let mut l: Vec<Vec<String>> = c.write().lines().map(|l| { let mut w: Vec<String> = l.split(' ').map(String::from).collect(); w.sort(); w }).collect(); l.sort(); l };
        assert_eq!(sorted(&back), sorted(&c));
        let text = c.write();
        // From before there were eight guns.
        let six = |t: &str| t.lines().map(|l| if l.starts_with("ammo") || l.starts_with("reserve") || l.starts_with("owned") { l.split(' ').take(7).collect::<Vec<_>>().join(" ") } else { l.into() }).filter(|l| !l.starts_with("pouch")).collect::<Vec<_>>().join("\n");
        let old = Checkpoint::parse(&six(&text)).unwrap().player;
        assert!(!old.owned[7] && old.ammo[7] == 100 && old.reserve[5] == c.player.reserve[5]);
        for bad in ["", "end", &text.replace("story 2\n", ""), &text.replace("story 2", "story 1"), &text.replace("end", ""), &text.replace("mission 2", "mission 19"), &text.replace("mission 2 3", "mission 2 80"), &text.replace("63.5", "NaN"), &text[..text.len() / 2]] {
            assert!(Checkpoint::parse(bad).is_none(), "{bad}");
        }
    }
    #[test]
    fn every_mission_can_be_finished() {
        for (i, m) in MISSIONS.iter().enumerate() {
            let count = |goal: fn(&Goal) -> bool| m.tasks.iter().filter(|t| goal(&t.goal)).count();
            assert!(count(|g| *g == Goal::Power) <= 1 && count(|g| *g == Goal::Board) <= 1, "mission {i}");
            let last = m.tasks.last().unwrap().goal;
            assert!(matches!(last, Goal::Board | Goal::Hold(_) | Goal::Drive | Goal::Reach), "mission {i} has no ending");
            assert!(m.friend.is_some() || count(|g| *g == Goal::Free) == 0);
            for (k, t) in m.tasks.iter().enumerate() {
                let there = |tag: u8| m.units.iter().any(|u| u.tag == tag && u.from <= k);
                match t.goal {
                    // Only someone who keeps to their post can be described by it.
                    Goal::Spot(Target::Guard(id)) | Goal::Search(id) => assert!((id as usize) < m.posts.len() && m.posts[id as usize].0 == t.at.0),
                    Goal::Spot(Target::Machine(tag)) | Goal::Wreck(tag) | Goal::Use(tag @ 1..) => assert!(there(tag), "mission {i}: objective {k} has no machine"),
                    Goal::Down(id) => assert!(m.boss && id == 0 && m.posts[0].0 == t.at.0),
                    Goal::Hold(_) if last == Goal::Board => assert!(m.units.iter().any(|u| matches!(u.job, Job::Lift { .. }) && u.from <= k && Vec2::from(u.at) == Vec2::from(t.at))),
                    _ => {}
                }
                assert!(t.prompt.is_some() || matches!(t.goal, Goal::Reach | Goal::Wreck(_) | Goal::Drive | Goal::Hold(_) | Goal::Last(_) | Goal::Evade | Goal::Clear(_) | Goal::Down(_)), "mission {i}: objective {k} says nothing about its key");
            }
        }
    }
    #[test]
    fn continue_leads_to_the_checkpoint_or_the_next_mission() {
        let four = Progress { stars: [2, 2, 2, 2, 0, 0, 0, 0, 0, 0, 0, 0], total: 1. };
        let mut saved = Saved::default();
        assert_eq!(saved.next(&four), Some((4, false)));
        assert_eq!((saved.next(&Progress::default()), saved.next(&Progress { stars: [1; COUNT], total: 1. })), (None, None));
        saved.at = Some(Checkpoint { mission: 1, game: default(), player: default(), run: default() });
        assert_eq!(saved.next(&four), Some((1, true)));
    }
    #[test]
    fn nobody_is_left_behind_who_should_not_be() {
        // Elena stays with Farah in the city, but leaves the mountain with the player.
        assert!(MISSIONS[7].waits(Who::Elena, 7).is_some());
        assert!(MISSIONS[11].waits(Who::Elena, 5).is_some() && MISSIONS[11].waits(Who::Elena, 6).is_none());
        // The door that David holds is the one Tanya has to be through.
        assert!(GATES[2].0 == HELD && !(GATES[2].3)(8) && (GATES[2].3)(7));
    }
    #[test]
    fn ratings_follow_the_rules() {
        let quiet = Run { fired: 10, hits: 8, ..default() };
        assert_eq!(quiet.rating(&MISSIONS[0], 100.), 3);
        assert_eq!(Run::default().rating(&MISSIONS[0], 900.), 2);
        assert_eq!(Run { alarms: 3, fired: 10, hits: 0, ..default() }.rating(&MISSIONS[0], 900.), 1);
        assert_eq!(Run { alarms: 1, fired: 10, hits: 9, ..default() }.rating(&MISSIONS[0], 100.), 2);
    }
}
