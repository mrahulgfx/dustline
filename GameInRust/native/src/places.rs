//! The countries the missions play in, and the outpost of the waves: how the ground lies, where the roads run, what grows there and what is solid.
use crate::{nav::Nav, world::{Ladder, parse_ladders, smoothstep}};
use bevy::prelude::*;
use std::{cmp::Reverse, collections::{BinaryHeap, HashMap}, sync::LazyLock};

/// The waves' outpost, then one place for each mission.
pub const PLACES: usize = 13;
pub const OUTPOST: usize = 0;
pub const DESERT: usize = 1;
pub const SALT: usize = 2;
pub const QUARRY: usize = 3;
pub const COAST: usize = 4;
pub const SNOW: usize = 5;
/// The research station of Black Ice, with the laboratory inside its mountain.
pub const ICE: usize = 6;
/// The forest valley of Friendly Fire, with the railway tunnel.
pub const VALE: usize = 7;
/// Darwan at night: a grid of streets, a cellar and a parking deck.
pub const CITY: usize = 8;
/// The detention facility, half of it inside a hill.
pub const JAIL: usize = 9;
/// The naval terminal of Red Harbour.
pub const PORT: usize = 10;
/// Directorate Seven's regional headquarters.
pub const HQ: usize = 11;
/// The Horizon command complex, its summit, and the cemetery of the last scene.
pub const PEAK: usize = 12;
/// The graves of the last scene: the middle, and which way the row of them runs.
pub const GRAVES: Vec2 = Vec2::new(-104., 96.);

/// Where snow lies on everything.
pub fn snowy(place: usize) -> bool {
    (SNOW..=VALE).contains(&place) || place == PEAK
}
/// Where the snowstorm rages.
pub fn stormy(place: usize) -> bool {
    place == ICE || place == VALE
}
/// Where the ground is paved or built on.
pub fn built(place: usize) -> bool {
    (CITY..=HQ).contains(&place)
}

pub fn place_of(mission: Option<usize>) -> usize {
    mission.map_or(OUTPOST, |m| m + 1)
}

// Every system asks for the height of the ground, so the current place is kept where all of them can reach it.
#[cfg(not(test))]
static HERE: std::sync::atomic::AtomicUsize = std::sync::atomic::AtomicUsize::new(0);
#[cfg(not(test))]
pub fn here() -> usize {
    HERE.load(std::sync::atomic::Ordering::Relaxed)
}
#[cfg(not(test))]
pub fn go_to(place: usize) {
    HERE.store(place, std::sync::atomic::Ordering::Relaxed);
}
// Tests run side by side, each in its own place.
#[cfg(test)]
thread_local!(static HERE: std::cell::Cell<usize> = const { std::cell::Cell::new(0) });
#[cfg(test)]
pub fn here() -> usize {
    HERE.get()
}
#[cfg(test)]
pub fn go_to(place: usize) {
    HERE.set(place);
}

/// Ground height where the game is being played.
pub fn elevation(x: f32, z: f32) -> f32 {
    height(here(), x, z)
}

/// Height of open water, and the depth beyond which nobody wades.
pub fn water(place: usize) -> Option<(f32, f32)> {
    match place {
        SALT => Some((1.82, 1.)),
        COAST | PORT => Some((0., 0.7)),
        _ => None,
    }
}

fn bump(x: f32, z: f32, a: f32, b: f32) -> f32 {
    (x * a + 1.3 * (z * b).sin()).sin() * (z * a * 0.8 + 1.7 * (x * b * 0.7).cos()).cos()
}
/// 1 on level ground laid out for a site, fading to 0 around it.
fn pad(x: f32, z: f32, (cx, cz): (f32, f32), (rx, rz): (f32, f32)) -> f32 {
    1. - smoothstep(((x - cx) / rx).hypot((z - cz) / rz), 0.75, 1.2)
}
/// How far along a straight line a point is, and how far beside it.
fn beside(x: f32, z: f32, a: Vec2, b: Vec2) -> (f32, f32) {
    let (q, way) = (Vec2::new(x, z) - a, (b - a).normalize());
    (q.dot(way), q.perp_dot(way).abs())
}

/// Rooms cut into a mountain: low and high corner over the ground.
fn cuts(place: usize) -> &'static [(Vec2, Vec2)] {
    const LAB: [(Vec2, Vec2); 2] = [(Vec2::new(-4.4, -73.), Vec2::new(4.4, -42.)), (Vec2::new(-32.4, -110.4), Vec2::new(32.4, -71.))];
    const TUNNEL: [(Vec2, Vec2); 1] = [(Vec2::new(-4.6, -76.), Vec2::new(4.6, -10.))];
    const CELLAR: [(Vec2, Vec2); 2] = [(Vec2::new(-44., 14.), Vec2::new(-38.4, 42.)), (Vec2::new(-38.5, 14.), Vec2::new(-20., 34.))];
    const CELLS: [(Vec2, Vec2); 3] = [(Vec2::new(-4.4, -73.), Vec2::new(4.4, -42.)), (Vec2::new(-32.4, -118.4), Vec2::new(32.4, -71.)), (Vec2::new(-96., -98.4), Vec2::new(-31., -91.6))];
    const COMMAND: [(Vec2, Vec2); 4] = [(Vec2::new(-5.4, -62.), Vec2::new(5.4, -24.)), (Vec2::new(-22.4, -100.4), Vec2::new(22.4, -61.)), (Vec2::new(-46.4, -92.4), Vec2::new(-22., -71.6)), (Vec2::new(22., -86.4), Vec2::new(84., -79.6))];
    match place {
        ICE => &LAB,
        VALE => &TUNNEL,
        CITY => &CELLAR,
        JAIL => &CELLS,
        PEAK => &COMMAND,
        _ => &[],
    }
}
/// The top of the parking deck and its ramp, from the west.
const DECK: (Vec2, Vec2) = (Vec2::new(-40., -50.), Vec2::new(-14., -26.));
const UP: (Vec2, Vec2) = (Vec2::new(-54., -34.), Vec2::new(-39.9, -28.));
/// The floor of such a room, where there is one.
pub fn carve(place: usize, x: f32, z: f32) -> Option<f32> {
    let inside = |(lo, hi): &(Vec2, Vec2)| x > lo.x && x < hi.x && z > lo.y && z < hi.y;
    if place == CITY && (inside(&DECK) || inside(&UP)) {
        return Some(2. + 4.2 * ((x - UP.0.x) / (UP.1.x - UP.0.x)).clamp(0., 1.));
    }
    cuts(place).iter().any(inside).then(|| match place {
        ICE => 6. - 4. * smoothstep(-z, 52., 70.),
        JAIL => 6. - 4. * smoothstep(-z, 52., 70.).max(smoothstep(-x, 5., 6.)),
        CITY => 2. - 4.2 * smoothstep(-z, -41., -23.),
        PEAK => 20.,
        _ => 4.,
    })
}
/// Whether the mountain closes over this spot: how high it must stand above the floor for that.
pub fn covered(place: usize, x: f32, z: f32) -> bool {
    carve(place, x, z).is_some_and(|floor| surface(place, x, z) > floor + if place == VALE { 6.4 } else { 4.9 })
}
/// All the covered rooms together: low corner, then high corner.
pub fn roof(place: usize) -> Vec4 {
    match place {
        ICE => Vec4::new(-33., -111., 33., -50.),
        VALE => Vec4::new(-5., -68., 5., -18.),
        JAIL => Vec4::new(-82., -119., 33., -50.),
        PEAK => Vec4::new(-47., -101., 72., -30.),
        _ => Vec4::ZERO,
    }
}
/// Rooms on open ground with a roof over them: low corner, high corner.
fn halls(place: usize) -> &'static [(Vec2, Vec2)] {
    const OFFICE: [(Vec2, Vec2); 2] = [(Vec2::new(14., -46.), Vec2::new(50., -16.)), (Vec2::new(-44., 14.), Vec2::new(-20., 42.))];
    const DOCKS: [(Vec2, Vec2); 3] = [(Vec2::new(-56., -6.), Vec2::new(-12., 34.)), (Vec2::new(-52., -48.), Vec2::new(-28., -28.)), (Vec2::new(10., -72.), Vec2::new(40., -48.))];
    const STAFF: [(Vec2, Vec2); 1] = [(Vec2::new(-44., -64.), Vec2::new(44., -16.))];
    match place {
        CITY => &OFFICE,
        PORT => &DOCKS,
        HQ => &STAFF,
        _ => &[],
    }
}
/// Whether this spot is out of the weather.
pub fn indoors(place: usize, q: Vec2) -> bool {
    let r = roof(place);
    q.x > r.x && q.x < r.z && q.y > r.y && q.y < r.w && carve(place, q.x, q.y).is_some() || halls(place).iter().any(|(lo, hi)| q.cmpgt(*lo).all() && q.cmplt(*hi).all())
}

pub fn height(place: usize, x: f32, z: f32) -> f32 {
    carve(place, x, z).unwrap_or_else(|| surface(place, x, z))
}
/// The land as it was before anyone dug into it.
pub fn surface(place: usize, x: f32, z: f32) -> f32 {
    match place {
        SALT => salt(x, z),
        QUARRY => quarry(x, z),
        COAST => coast(x, z),
        SNOW => snow(x, z),
        ICE => ice(x, z),
        VALE => vale(x, z),
        CITY => city(x, z),
        JAIL => jail(x, z),
        PORT => port(x, z),
        HQ => hq(x, z),
        PEAK => peak(x, z),
        _ => desert(x, z),
    }
}

/// Flat around the buildings, rolling into the hills outside the walls.
fn desert(x: f32, z: f32) -> f32 {
    let edge = x.abs().max(z.abs());
    let roll = (x * 0.33 + z * 0.17).sin() * 0.46 + (z * 0.48).cos() * 0.27 + (x * 1.3 + z).sin() * 0.048;
    let near = smoothstep(edge, 20., 35.) * (0.4 + roll) + smoothstep(edge, 29., 47.) * (3. + 2. * (x * 0.2 + z * 0.18).sin());
    if edge < 56. {
        return near;
    }
    // Dunes, a high ridge to the south, a lower one to the north, steep edges at 150 m.
    let dunes = 2.4 * (x * 0.061 + 1.).sin() * (z * 0.052).cos() + 1.1 * (x * 0.13 - z * 0.09).sin();
    let south = 13. * (-((z - 106.) / 13.).powi(2)).exp() * (1. + 0.25 * (x * 0.045).sin());
    let north = 9. * (-((z + 106.) / 16.).powi(2)).exp();
    near + smoothstep(edge, 56., 80.) * (dunes + 2.4 + south + north) + smoothstep(edge, 118., 150.) * 26.
}

/// Table mountains round the salt pan: middle, radius, height.
const MESAS: [(f32, f32, f32, f32); 13] = [
    (-128., -120., 34., 34.), (-60., -152., 26., 22.), (142., -140., 30., 40.), (-148., 10., 30., 30.), (150., 60., 28., 26.), (30., 150., 36., 24.), (-90., 130., 32., 36.), (120., 142., 24., 44.),
    (-260., -60., 60., 58.), (250., -30., 55., 48.), (60., -290., 80., 62.), (-80., 300., 90., 70.), (290., 210., 70., 80.),
];
/// Brine pools: middle and radii.
const POOLS: [(f32, f32, f32, f32); 9] = [(16., -62., 15., 10.), (26., -104., 17., 9.), (108., -28., 15., 11.), (6., -18., 20., 12.), (-48., -66., 24., 15.), (62., 4., 22., 11.), (118., -92., 12., 16.), (-30., 40., 26., 14.), (40., 66., 20., 12.)];
fn salt(x: f32, z: f32) -> f32 {
    let mut h = 2. + 0.1 * bump(x, z, 0.09, 0.05);
    for (cx, cz, rx, rz) in POOLS {
        let d = ((x - cx) / rx).hypot((z - cz) / rz) + 0.13 * bump(x, z, 0.21, 0.13);
        h -= 0.5 * (1. - smoothstep(d, 0.72, 1.));
    }
    for (cx, cz, r, top) in MESAS {
        let d = (x - cx).hypot(z - cz) / r;
        if d < 1.7 {
            let (q, a) = (d + 0.07 * bump(x, z, 0.16, 0.09) + 0.03 * bump(x, z, 0.5, 0.31), (x * 0.3).sin() * 0.6 + (z * 0.27).cos() * 0.6);
            // A slope of rubble, then a sheer wall in two steps, then the flat top.
            h = h.max(2. + top * (0.22 * smoothstep(q, 1.6, 0.98) + 0.42 * smoothstep(q, 1.0, 0.93) + 0.36 * smoothstep(q, 0.88, 0.81)) + a * smoothstep(q, 1., 0.8));
        }
    }
    h
}

const PIT: Vec2 = Vec2::new(-84., 12.);
/// Height of the plateau above the quarry floor.
const RIM: f32 = 16.;
/// The two haul roads out of the pit: foot and top.
const RAMPS: [(Vec2, Vec2); 2] = [(Vec2::new(-60., 13.), Vec2::new(8., 20.)), (Vec2::new(-68., 31.), Vec2::new(-22., 84.))];
fn quarry(x: f32, z: f32) -> f32 {
    let q = Vec2::new(x, z) - PIT;
    let turn = q.y.atan2(q.x);
    let r = q.length() + (2.4 * (turn * 3. + 1.).sin() + 1.3 * (turn * 7.).sin() + 0.5 * (turn * 17.).sin()) * smoothstep(q.length(), 27., 40.);
    // Four cut benches, five metres of floor between each.
    let steps = [32., 41., 50., 59.].iter().map(|at| smoothstep(r, *at, at + 1.7)).sum::<f32>() * RIM / 4.;
    let away = smoothstep(r, 62., 95.);
    let wild = away * (2.2 * bump(x, z, 0.05, 0.03) + 0.8 * bump(x, z, 0.13, 0.08));
    let edge = x.abs().max(z.abs());
    // Broken red buttes where the plateau ends.
    let buttes = smoothstep(edge + 9. * bump(x, z, 0.06, 0.04), 126., 140.) * (15. + 7. * bump(x, z, 0.08, 0.05)) * away + smoothstep(edge, 170., 300.) * 30. * (0.6 + 0.4 * bump(x, z, 0.02, 0.011));
    let mut h = 0.6 + steps + wild + buttes;
    for (foot, top) in RAMPS {
        let (along, side) = beside(x, z, foot, top);
        let t = along / foot.distance(top);
        if t > -0.1 && t < 1.15 {
            let w = (1. - smoothstep(side, 4.6, 7.5)) * smoothstep(t, -0.1, 0.) * (1. - smoothstep(t, 1., 1.15));
            h += w * (0.6 + RIM * t.clamp(0., 1.) - h);
        }
    }
    // The landing site and the camp on the plateau.
    for (at, size) in [((-2., 66.), (20., 18.)), ((38., 20.), (32., 38.))] {
        h += pad(x, z, at, size) * (0.6 + RIM - h);
    }
    h
}

/// Where the sea wall runs, for the harbour and the beaches either side of it.
pub const QUAY: f32 = 113.;
fn coast(x: f32, z: f32) -> f32 {
    let inland = 1. - smoothstep(x, 8., 58.);
    let hills = inland * (6. + 4.6 * bump(x, z, 0.045, 0.028) + 1.3 * bump(x, z, 0.12, 0.07)) + smoothstep(-x, 60., 150.) * 22. * (0.75 + 0.25 * bump(x, z, 0.05, 0.03));
    let headland = 17. * (-(((x - 92.) / 30.).powi(2) + ((z + 88.) / 26.).powi(2))).exp() + 12. * (-(((x - 80.) / 34.).powi(2) + ((z - 128.) / 24.).powi(2))).exp();
    let mut h = 2. + hills + headland + 0.12 * bump(x, z, 0.2, 0.11) * (1. - pad(x, z, (84., 34.), (36., 34.)));
    // A quay by the pumps, beaches further along.
    let harbour = smoothstep(z, -8., -4.) * (1. - smoothstep(z, 66., 70.));
    let shore = 112. + 7. * (z * 0.035).sin() + 3. * (z * 0.09).cos();
    let beach = smoothstep(x, shore - 9., shore + 24.) * (h + 7.);
    let wall = smoothstep(x, QUAY, QUAY + 0.9) * 8.;
    h -= beach + (wall - beach) * harbour;
    // The mole: a stone pier out into the bay.
    let mole = (1. - smoothstep((z - 6.).abs(), 4.2, 5.)) * (1. - smoothstep(x, 146., 146.8)) * smoothstep(x, 108., 110.);
    h += mole * (2. - h);
    h + pad(x, z, (89., -86.), (15., 11.)) * (18.4 - h)
}

/// The middle of the pass at this point.
pub fn pass(z: f32) -> f32 {
    10. * ((z + 110.) * 0.03).sin() - 4.
}
fn snow(x: f32, z: f32) -> f32 {
    let off = x - pass(z);
    let width = 25. + 25. * (-((z + 108.) / 42.).powi(2)).exp() + 7. * (z * 0.045).sin();
    let d = off.abs() - width + 3.5 * bump(x, z, 0.07, 0.05);
    let open = smoothstep(off.abs(), 6., 16.) * (1. - pad(x, z, (-4., -112.), (40., 34.)));
    // Drifts on the valley floor, wooded slopes, then rock faces.
    let drifts = open * (0.9 + 0.8 * bump(x, z, 0.1, 0.06) + 0.25 * bump(x, z, 0.31, 0.17));
    let foot = smoothstep(d, 0., 20.) * 7.;
    let cliff = (d - 12.).max(0.);
    let ridge = 0.8 + 0.3 * bump(x, z, 0.05, 0.03) + 0.13 * bump(x, z, 0.16, 0.1);
    let wall = 95. * (1. - (-cliff * 0.016 * ridge).exp()) * ridge;
    // The road climbs a little towards the south.
    let mut h = 3.5 + 5. * smoothstep(z, -60., 60.) + drifts + foot + wall + smoothstep(z, 120., 150.) * 24.;
    for (at, size, level) in [((10., -25.), (27., 19.), 4.4), ((0., 14.), (21., 13.), 6.6)] {
        h += pad(x, z, at, size) * (level - h);
    }
    h
}

/// Distance to a line through several points.
fn off(x: f32, z: f32, line: &[(f32, f32)]) -> f32 {
    let q = Vec2::new(x, z);
    line.windows(2).fold(f32::MAX, |best, w| {
        let (a, b) = (Vec2::from(w[0]), Vec2::from(w[1]));
        let t = ((q - a).dot(b - a) / a.distance_squared(b)).clamp(0., 1.);
        best.min(q.distance(a.lerp(b, t)))
    })
}
/// Wooded slopes and rock faces, `d` metres outside the floor of a valley.
fn flanks(x: f32, z: f32, d: f32, top: f32) -> f32 {
    let cliff = (d - 10.).max(0.);
    let ridge = 0.8 + 0.3 * bump(x, z, 0.05, 0.03) + 0.13 * bump(x, z, 0.16, 0.1);
    smoothstep(d, 0., 17.) * 6.5 + top * (1. - (-cliff * 0.018 * ridge).exp()) * ridge
}
fn hump(v: f32, middle: f32, wide: f32) -> f32 {
    (-((v - middle) / wide).powi(2)).exp()
}
fn drifts(x: f32, z: f32) -> f32 {
    0.8 + 0.7 * bump(x, z, 0.1, 0.06) + 0.25 * bump(x, z, 0.31, 0.17)
}

/// A track climbs into a bowl under the mountain.
fn ice(x: f32, z: f32) -> f32 {
    let away = off(x, z, &[(-30., 170.), (-20., 130.), (-14., 98.), (10., 70.), (-3., 40.), (0., 8.), (0., -40.)]);
    let d = away - 13. - 25. * hump(z, -14., 32.) - 9. * hump(z, 38., 15.) + 3. * bump(x, z, 0.07, 0.05);
    let mut h = 6. - 5. * smoothstep(z, 46., 112.) + smoothstep(away, 4., 12.) * drifts(x, z) + flanks(x, z, d, 85.);
    for (at, size) in [((0., -16.), (38., 37.)), ((0., 38.), (20., 18.))] {
        h += pad(x, z, at, size) * (6. - h);
    }
    let n = (-47. - z + 1.6 * bump(x, z, 0.11, 0.07)).max(0.);
    h + 56. * (1. - (-n * 0.042).exp()) * (1. + 0.16 * bump(x, z, 0.06, 0.04)) + smoothstep(z, 134., 158.) * 24.
}
/// A valley that a ridge closes in the middle, but for the railway tunnel, and that then turns west.
fn vale(x: f32, z: f32) -> f32 {
    let away = off(x, z, &[(30., 190.), (24., 146.), (20., 100.), (-2., 62.), (9., 30.), (0., 2.), (0., -84.), (-8., -104.), (-60., -98.), (-104., -112.), (-150., -106.), (-220., -120.)]);
    let d = away - 15. - 11. * hump(x, 20., 24.) * hump(z, 100., 22.) - 9. * hump(x, -2., 24.) * hump(z, -100., 18.) + 3. * bump(x, z, 0.07, 0.05);
    let mut h = 4. + 5. * smoothstep(z, 14., 84.) + smoothstep(away, 4., 12.) * drifts(x, z) + flanks(x, z, d, 85.);
    for (at, size, level) in [((20., 100.), (20., 18.), 9.), ((14., 32.), (13., 11.), 4.8), ((-3., -100.), (20., 14.), 4.)] {
        h += pad(x, z, at, size) * (level - h);
    }
    // The railway keeps level through all of it.
    let bed = (1. - smoothstep(x.abs(), 3.6, 7.5)) * smoothstep(z, -92., -84.) * (1. - smoothstep(z, 22., 40.));
    h += bed * (4. - h);
    h + 36. * smoothstep(-z, 16., 31.) * (1. - smoothstep(-z, 55., 70.)) * (1. + 0.14 * bump(x, z, 0.09, 0.06))
}

/// Level streets; the country only rises far outside the town.
fn city(x: f32, z: f32) -> f32 {
    2. + smoothstep(x.abs().max(z.abs()), 330., 620.) * 60. * (1. + 0.4 * bump(x, z, 0.012, 0.007))
}
/// A yard at the foot of a hill, with a valley behind a spur to the west.
fn jail(x: f32, z: f32) -> f32 {
    let edge = x.abs().max(z.abs()) + 7. * bump(x, z, 0.06, 0.04);
    let west = 1. - smoothstep(x, -92., -74.);
    let yard = pad(x, z, (0., 14.), (62., 62.));
    let mut h = 6. - 4. * west * smoothstep(-z, 50., 82.) + (1. - yard) * smoothstep(z, -40., -10.) * (1. + 0.9 * bump(x, z, 0.09, 0.05));
    let n = (-47. - z + 1.6 * bump(x, z, 0.11, 0.07)).max(0.);
    let side = smoothstep(x + 1.5 * bump(x, z, 0.12, 0.08), -86., -72.);
    h += 52. * (1. - (-n * 0.045).exp()) * side * (1. + 0.14 * bump(x, z, 0.06, 0.04));
    // The spur that keeps the yard and the valley apart.
    h += 24. * hump(z, -46., 13.) * (1. - smoothstep(x, -72., -54.)) * (1. + 0.2 * bump(x, z, 0.13, 0.09));
    h + smoothstep(edge, 122., 150.) * 20. + smoothstep(edge, 150., 420.) * 60. * (0.7 + 0.3 * bump(x, z, 0.02, 0.011))
}
/// The edge of the quay at Red Harbour.
pub const DOCK: f32 = 72.;
fn port(x: f32, z: f32) -> f32 {
    let land = smoothstep(-x, 80., 145.) * 24. * (0.8 + 0.2 * bump(x, z, 0.05, 0.03)) + smoothstep(z.abs(), 124., 150.) * 16. * (1. - smoothstep(x, 30., 64.)) * (1. + 0.2 * bump(x, z, 0.07, 0.05));
    let h = 2. + land - smoothstep(x, DOCK, DOCK + 0.9) * 9.;
    let pier = (1. - smoothstep((z + 83.).abs(), 5.2, 6.)) * (1. - smoothstep(x, 130., 130.8)) * smoothstep(x, 66., 68.);
    h + pier * (2. - h)
}
/// Lawns and woods, level inside the fence.
fn hq(x: f32, z: f32) -> f32 {
    let edge = x.abs().max(z.abs());
    let wild = 1. - pad(x, z, (0., -24.), (92., 118.));
    4. + wild * (1.2 + 1.5 * bump(x, z, 0.06, 0.04) + 0.4 * bump(x, z, 0.17, 0.1)) + smoothstep(edge + 8. * bump(x, z, 0.04, 0.03), 120., 160.) * 15. + smoothstep(edge, 160., 500.) * 46. * (0.7 + 0.3 * bump(x, z, 0.018, 0.012))
}
/// A road climbs to a fortress mouth; behind the mountain a terrace hangs over the drop.
fn peak(x: f32, z: f32) -> f32 {
    let away = off(x, z, &[(24., 190.), (14., 140.), (-18., 104.), (16., 70.), (-6., 36.), (0., 8.), (0., -20.)]);
    let d = away - 13. - 15. * hump(z, 2., 22.) - 7. * hump(z, 88., 16.) + 3. * bump(x, z, 0.07, 0.05);
    let mut h = 20. - 14. * smoothstep(z, 14., 130.) + smoothstep(away, 4., 12.) * drifts(x, z) + flanks(x, z, d, 62.);
    h += pad(x, z, (0., 0.), (30., 30.)) * (20. - h);
    let n = (-29. - z + 1.6 * bump(x, z, 0.11, 0.07)).max(0.);
    h += 48. * (1. - (-n * 0.05).exp()) * (1. + 0.16 * bump(x, z, 0.06, 0.04)) + smoothstep(z, 134., 158.) * 24.;
    // East of the mountain there is nothing but air.
    let east = smoothstep(x + 2. * bump(x, z, 0.1, 0.07), 64., 76.) * (1. - smoothstep(z, -34., 4.));
    let from = ((x - 96.) / 1.1).hypot(z + 82.);
    let ledge = 20. - 74. * smoothstep(from + 3. * bump(x, z, 0.12, 0.08), 25., 74.) * (1. + 0.15 * bump(x, z, 0.05, 0.03));
    h += east * (ledge - h);
    h + pad(x, z, (GRAVES.x, GRAVES.y), (24., 20.)) * (14. - h)
}

/// Ways for vehicles: the name and the places it passes.
fn stops(place: usize) -> &'static [(&'static str, &'static [(f32, f32)])] {
    match place {
        DESERT => &[
            ("ring", &[(-48., -52.), (50., -54.), (52., 0.), (50., 50.), (2., 50.), (-46., 50.), (-50., 0.), (-48., -52.)]),
            ("gate_west", &[(-50., -20.), (-50., 20.), (-46., 50.), (1., 52.), (1., 30.)]),
        ],
        SALT => &[
            ("supply", &[(62., -36.), (40., -40.), (34., -80.), (56., -92.), (98., -84.), (100., -50.), (62., -36.)]),
            ("ring", &[(-60., -30.), (-10., -44.), (34., -40.), (40., -14.), (0., 6.), (-50., 6.), (-60., -30.)]),
            ("salt", &[(140., -56.), (104., -60.), (94., -66.)]),
            ("track", &[(-78., 2.), (-40., -4.), (0., 6.), (40., -14.), (56., -38.), (64., -44.)]),
        ],
        QUARRY => &[
            ("ring", &[(60., -30.), (62., 40.), (20., 62.), (-16., 76.), (8., 20.), (20., -30.), (60., -30.)]),
            ("quarry", &[(40., 6.), (8., 20.), (-30., 16.), (-58., 12.), (-60., 4.)]),
            ("south", &[(-80., 30.), (-66., 34.), (-44., 59.), (-20., 86.), (-6., 78.)]),
        ],
        COAST => &[
            ("supply", &[(62., 10.), (106., 10.), (106., 56.), (62., 56.), (58., 30.), (62., 10.)]),
            ("ring", &[(-20., -30.), (30., -24.), (56., 0.), (56., 60.), (24., 70.), (-10., 40.), (-20., -30.)]),
            ("pump", &[(-20., -30.), (30., -24.), (56., 0.), (66., 10.), (104., 10.), (105., 24.), (105., 46.)]),
        ],
        SNOW => &[
            ("north", &[(-6., -40.), (-2., -70.), (0., -86.), (-1., -94.)]),
            ("escape", &[(3., -96.), (0., -84.), (-1., -60.), (6., -10.), (0., 40.), (-10., 84.), (-10., 100.)]),
        ],
        ICE => &[("track", &[(-22., 136.), (-14., 98.), (10., 70.), (-4., 42.), (-3., 8.)])],
        VALE => &[
            ("evac", &[(24., 146.), (28., 112.), (12., 82.), (-2., 62.), (6., 40.), (5., 6.)]),
            ("out", &[(6., -98.), (-20., -102.), (-60., -98.), (-104., -112.), (-142., -107.)]),
        ],
        CITY => &[
            ("ring", &[(0., 60.), (70., 60.), (70., 0.), (70., -64.), (0., -64.), (0., 0.), (0., 60.)]),
            ("north", &[(0., -142.), (0., -100.), (0., -64.), (0., -20.), (0., 0.)]),
        ],
        JAIL => &[("gate", &[(10., 142.), (4., 100.), (0., 62.), (0., 30.), (0., 4.)]), ("valley", &[(-112., -62.), (-104., -84.), (-112., -112.)])],
        PORT => &[
            ("gate", &[(-24., 136.), (-20., 96.), (-20., 60.), (0., 42.), (4., 20.)]),
            ("quay", &[(4., 20.), (52., 50.), (52., 0.), (52., -40.), (4., -40.), (0., 0.), (4., 20.)]),
        ],
        HQ => &[
            ("gate", &[(0., 140.), (0., 100.), (0., 66.), (0., 30.), (0., 6.)]),
            ("ring", &[(0., 6.), (56., 6.), (56., -84.), (0., -84.), (-56., -84.), (-56., 6.), (0., 6.)]),
        ],
        PEAK => &[("climb", &[(13., 134.), (-18., 104.), (16., 70.), (-6., 36.), (0., 12.)])],
        _ => &[],
    }
}

#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Plant {
    Pine,
    Bush,
    Grass,
    Crag,
    Stone,
}
pub struct Grown {
    pub plant: Plant,
    pub at: Vec2,
    pub size: f32,
    pub turn: f32,
}

/// All that stands still in one place.
pub struct Land {
    pub solids: Vec<(Vec3, Vec3)>,
    pub ladders: Vec<Ladder>,
    pub roads: HashMap<&'static str, Vec<Vec2>>,
    pub grown: Vec<Grown>,
}
pub fn land(place: usize) -> &'static Land {
    static LANDS: [LazyLock<Land>; PLACES] = [
        LazyLock::new(|| Land::new(0)), LazyLock::new(|| Land::new(1)), LazyLock::new(|| Land::new(2)), LazyLock::new(|| Land::new(3)), LazyLock::new(|| Land::new(4)), LazyLock::new(|| Land::new(5)),
        LazyLock::new(|| Land::new(6)), LazyLock::new(|| Land::new(7)), LazyLock::new(|| Land::new(8)), LazyLock::new(|| Land::new(9)), LazyLock::new(|| Land::new(10)), LazyLock::new(|| Land::new(11)),
        LazyLock::new(|| Land::new(12)),
    ];
    &LANDS[place]
}
/// The way a vehicle takes here, as points a few metres apart.
pub fn road(name: &str) -> Vec<Vec2> {
    land(here()).roads.get(name).unwrap_or_else(|| panic!("no road called {name}")).clone()
}
/// Distance to the nearest road.
pub fn road_near(land: &Land, q: Vec2) -> f32 {
    land.roads.values().flat_map(|r| r.windows(2)).fold(99., |best, w| {
        let way = w[1] - w[0];
        let t = ((q - w[0]).dot(way) / way.length_squared().max(0.01)).clamp(0., 1.);
        best.min(q.distance(w[0] + way * t))
    })
}

/// A repeatable number from 0 to 1 for a place on a grid.
fn chance(i: i32, j: i32, k: i32) -> f32 {
    let n = (i.wrapping_mul(374761393) ^ j.wrapping_mul(668265263) ^ k.wrapping_mul(1274126177)) as u32;
    let n = (n ^ (n >> 13)).wrapping_mul(1274126177);
    ((n ^ (n >> 16)) & 0xffff) as f32 / 65535.
}

impl Land {
    fn new(place: usize) -> Self {
        let mut land = Self { solids: crate::world::parse_solids(place), ladders: parse_ladders(place), roads: HashMap::new(), grown: vec![] };
        if place != OUTPOST {
            land.lay_roads(place);
        }
        land.plant(place);
        land
    }

    /// Finds the gentlest way between the stops of every road, around everything solid.
    fn lay_roads(&mut self, place: usize) {
        const LIM: i32 = 146;
        const SIDE: i32 = LIM * 2 + 1;
        let cell = |x: i32, z: i32| ((z + LIM) * SIDE + x + LIM) as usize;
        let level: Vec<f32> = (0..SIDE * SIDE).map(|i| height(place, (i % SIDE - LIM) as f32, (i / SIDE - LIM) as f32)).collect();
        let deep = water(place).map_or(-99., |(top, _)| top + 0.05);
        let mut clear: Vec<bool> = level.iter().map(|h| *h > deep).collect();
        const ROOM: f32 = 1.9;
        for (lo, hi) in &self.solids {
            for z in ((lo.z - ROOM).ceil() as i32).max(-LIM)..=((hi.z + ROOM).floor() as i32).min(LIM) {
                for x in ((lo.x - ROOM).ceil() as i32).max(-LIM)..=((hi.x + ROOM).floor() as i32).min(LIM) {
                    clear[cell(x, z)] = false;
                }
            }
        }
        for (name, places) in stops(place) {
            let near = |(x, z): (f32, f32)| {
                let near = |i: &usize| Vec2::new((*i as i32 % SIDE - LIM) as f32, (*i as i32 / SIDE - LIM) as f32).distance_squared(Vec2::new(x, z));
                (0..clear.len()).filter(|i| clear[*i]).min_by(|a, b| near(a).total_cmp(&near(b))).unwrap()
            };
            let mut path = vec![near(places[0])];
            for w in places.windows(2) {
                let (a, b) = (near(w[0]), near(w[1]));
                let (mut best, mut came) = (vec![u32::MAX; clear.len()], vec![usize::MAX; clear.len()]);
                let mut queue = BinaryHeap::from([Reverse((0u32, a))]);
                best[a] = 0;
                while let Some(Reverse((d, i))) = queue.pop() {
                    if i == b {
                        break;
                    }
                    if d > best[i] {
                        continue;
                    }
                    let (x, z) = (i as i32 % SIDE, i as i32 / SIDE);
                    for (dx, dz) in [(1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)] {
                        let (u, v) = (x + dx, z + dz);
                        if u < 0 || v < 0 || u >= SIDE || v >= SIDE {
                            continue;
                        }
                        let j = (v * SIDE + u) as usize;
                        if !clear[j] || !clear[(z * SIDE + u) as usize] || !clear[(v * SIDE + x) as usize] {
                            continue;
                        }
                        let far = ((dx * dx + dz * dz) as f32).sqrt();
                        let slope = (level[j] - level[i]).abs() / far;
                        let cost = d + (far * (1. + (slope * 5.).powi(2)) * 1000.) as u32;
                        if cost < best[j] {
                            (best[j], came[j]) = (cost, i);
                            queue.push(Reverse((cost, j)));
                        }
                    }
                }
                assert!(came[b] != usize::MAX || a == b, "place {place}: road {name} cannot reach {:?}", w[1]);
                let mut part = vec![b];
                while *part.last().unwrap() != a {
                    part.push(came[*part.last().unwrap()]);
                }
                path.extend(part.into_iter().rev().skip(1));
            }
            let mut way: Vec<Vec2> = path.iter().map(|i| Vec2::new((*i as i32 % SIDE - LIM) as f32, (*i as i32 / SIDE - LIM) as f32)).collect();
            // Rounded by averaging, except where that would brush something solid, then thinned.
            for _ in 0..6 {
                let old = way.clone();
                for i in 1..old.len() - 1 {
                    let q = (old[i - 1] + old[i] * 2. + old[i + 1]) / 4.;
                    if clear[cell(q.x.round() as i32, q.y.round() as i32)] {
                        way[i] = q;
                    }
                }
            }
            let tight = |a: Vec2, b: Vec2| {
                (0..=8).map(|i| a.lerp(b, i as f32 / 8.)).any(|q| self.solids.iter().any(|(lo, hi)| q.x > lo.x - 1.3 && q.x < hi.x + 1.3 && q.y > lo.z - 1.3 && q.y < hi.z + 1.3))
            };
            let (mut thin, mut i) = (vec![way[0]], 0);
            while i < way.len() - 1 {
                // As long a stretch as clears the corners.
                let next = (1..=4).rev().map(|n| (i + n).min(way.len() - 1)).find(|n| !tight(way[i], way[*n])).unwrap_or(i + 1);
                thin.push(way[next]);
                i = next;
            }
            self.roads.insert(name, thin);
        }
    }

    /// Trees, bushes and rocks, kept off the roads, the buildings and the places that matter.
    fn plant(&mut self, place: usize) {
        if place <= DESERT || place == CITY {
            return;
        }
        let m = &crate::story::MISSIONS[place - 1];
        let kept: Vec<Vec2> = m.tasks.iter().map(|t| t.at).chain([m.start]).chain(m.places()).map(Vec2::from).collect();
        let lift: Vec<Vec2> = m.tasks.iter().filter(|t| matches!(t.goal, crate::story::Goal::Hold(_) | crate::story::Goal::Last(_))).map(|t| t.at.into()).collect();
        let boxes = self.solids.clone();
        let (top, _) = water(place).unwrap_or((-99., 0.));
        let step = 3.;
        for j in -64..64i32 {
            for i in -64..64i32 {
                let r = |k| chance(i, j, k + place as i32 * 50);
                let at = Vec2::new(i as f32 + r(0), j as f32 + r(1)) * step;
                let h = height(place, at.x, at.y);
                let slope = (height(place, at.x + 1., at.y) - h).hypot(height(place, at.x, at.y + 1.) - h);
                let inside = at.abs().max_element() < 149.;
                if h < top + 0.25 || carve(place, at.x, at.y).is_some() || indoors(place, at) || (place == PEAK && (at.distance(GRAVES) < 15. || at.length() < 24.)) {
                    continue;
                }
                // Nothing grows on concrete.
                if place == JAIL && at.x.abs() < 52. && (-44. ..64.).contains(&at.y) || place == PORT && at.x > -76. && at.y.abs() < 122. {
                    continue;
                }
                // Growth comes in patches with clearings between them.
                let patch = bump(at.x, at.y, 0.055, 0.04) * 0.5 + 0.5;
                let (plant, size) = match place {
                    SNOW..=VALE | PEAK if slope < 1.3 && r(2) < if place == ICE { 0.05 + 0.3 * patch } else { 0.1 + 0.5 * patch } => (Plant::Pine, 0.75 + 0.7 * r(3)),
                    COAST if slope < 0.8 && at.x < 62. && r(2) < 0.04 + 0.32 * patch * patch => (Plant::Pine, 0.7 + 0.5 * r(3)),
                    COAST if slope < 0.8 && r(2) < 0.75 && at.x < 104. => (if r(4) < 0.16 { Plant::Bush } else { Plant::Grass }, 0.9 + 0.9 * r(3)),
                    HQ if slope < 0.9 && at.x.abs().max((at.y + 24.).abs() * 0.8) > 80. && r(2) < 0.08 + 0.42 * patch => (Plant::Pine, 0.8 + 0.7 * r(3)),
                    HQ if slope < 0.9 && r(2) < 0.6 => (if r(4) < 0.1 { Plant::Bush } else { Plant::Grass }, 0.8 + 0.7 * r(3)),
                    JAIL | PORT if slope < 0.8 && r(2) < 0.04 + 0.2 * patch * patch => (Plant::Pine, 0.7 + 0.5 * r(3)),
                    JAIL | PORT if slope < 0.8 && r(2) < 0.45 => (if r(4) < 0.2 { Plant::Bush } else { Plant::Grass }, 0.9 + 0.8 * r(3)),
                    QUARRY if slope < 0.5 && h > 12. && r(2) < 0.05 + 0.1 * patch => (if r(4) < 0.5 { Plant::Bush } else { Plant::Grass }, 0.9 + 0.8 * r(3)),
                    _ if slope < 0.9 && r(5) < if place == SALT { 0.006 } else { 0.018 } => (Plant::Crag, 0.7 + 1.5 * r(3) * r(6)),
                    _ if slope < 0.9 && r(5) < if place == SALT { 0.02 } else { 0.09 } => (Plant::Stone, 0.6 + 1.2 * r(3)),
                    _ => continue,
                };
                let room = match plant { Plant::Pine => 1.6, Plant::Crag => 1.9 * size, _ => 0.5 };
                if boxes.iter().any(|(lo, hi)| at.x > lo.x - room && at.x < hi.x + room && at.y > lo.z - room && at.y < hi.z + room) || road_near(self, at) < 2.6 + room {
                    continue;
                }
                let big = matches!(plant, Plant::Pine | Plant::Crag);
                if big && (kept.iter().any(|k| k.distance(at) < 4.) || lift.iter().any(|k| k.distance(at) < 15.)) {
                    continue;
                }
                // Thinner far up the slopes, where nobody walks.
                if !inside && r(7) < 0.4 {
                    continue;
                }
                let half = match plant { Plant::Pine => 0.24 * size, Plant::Crag => 1.05 * size, _ => 0. };
                if half > 0. && inside {
                    let tall = if plant == Plant::Pine { 7. * size } else { 1.45 * size };
                    self.solids.push((Vec3::new(at.x - half, h - 1.5, at.y - half), Vec3::new(at.x + half, h + tall, at.y + half)));
                }
                self.grown.push(Grown { plant, at, size, turn: r(8) * 6.28 });
            }
        }
    }
}

/// Which half-metre cells of this place are too steep or too deep to walk.
pub fn cliffs(nav: &Nav, place: usize, side: usize) -> Vec<bool> {
    if place <= DESERT {
        return vec![false; side * side];
    }
    let tall: Vec<f32> = (0..side * side).map(|i| { let q = nav.spot(i); height(place, q.x, q.y) }).collect();
    let deep = water(place).map_or(-99., |(top, wade)| top - wade);
    (0..side * side)
        .map(|i| {
            let (x, z) = (i % side, i / side);
            let at = |x: usize, z: usize| tall[z.min(side - 1) * side + x.min(side - 1)];
            let steep = (at(x + 1, z) - at(x.saturating_sub(1), z)).hypot(at(x, z + 1) - at(x, z.saturating_sub(1)));
            steep > 1.25 || tall[i] < deep
        })
        .collect()
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn sites_stand_on_level_ground() {
        for (place, x, z, h) in [(SALT, 75., -59., 2.), (QUARRY, -84., 12., 0.6), (COAST, 84., 34., 2.), (SNOW, 0., -110., 3.5), (ICE, 0., -20., 6.), (ICE, 0., 38., 6.), (ICE, 20., -90., 2.), (VALE, 0., -44., 4.), (VALE, 20., 100., 9.), (VALE, -4., -100., 4.), (CITY, 0., 60., 2.), (CITY, -30., 20., -2.2), (CITY, -20., -40., 6.2), (JAIL, 0., 20., 6.), (JAIL, 20., -100., 2.), (JAIL, -70., -95., 2.), (JAIL, -108., -88., 2.), (PORT, 0., 0., 2.), (PORT, 118., -83., 2.), (HQ, 0., -30., 4.), (HQ, 36., -100., 4.), (PEAK, 0., 0., 20.), (PEAK, 0., -80., 20.), (PEAK, 98., -82., 20.), (PEAK, -104., 96., 14.), (DESERT, 0., 103., 18.3241), (DESERT, 44., -12., 4.0639)] {
            assert!((height(place, x, z) - h).abs() < 0.25, "{place} at {x},{z}: {} not {h}", height(place, x, z));
        }
    }
    #[test]
    fn the_mountain_closes_over_its_rooms() {
        for (place, x, z, shut) in [(ICE, 0., -46., false), (ICE, 0., -54., true), (ICE, 30., -73., true), (VALE, 0., -14., false), (VALE, 0., -26., true), (VALE, 0., -44., true), (VALE, 0., -72., false), (JAIL, 0., -46., false), (JAIL, 0., -54., true), (JAIL, -31., -116., true), (JAIL, -70., -95., true), (JAIL, -90., -95., false), (PEAK, 0., -36., true), (PEAK, 20., -98., true), (PEAK, -44., -74., true), (PEAK, 60., -83., true), (PEAK, 78., -83., false)] {
            assert_eq!(covered(place, x, z), shut, "{place} at {x},{z}: {} over {}", surface(place, x, z), height(place, x, z));
        }
    }
    #[test]
    fn boulders_are_solid_from_end_to_end() {
        // The boulder at 6, 18 lies along x: a soldier used to fit inside its ends.
        let nav = Nav::new(None);
        for dx in [-1.6, -0.8, 0., 0.8, 1.6] {
            assert!(nav.blocked(Vec2::new(6. + dx, 18.), 0.3), "{dx} m from its middle");
        }
    }
}
