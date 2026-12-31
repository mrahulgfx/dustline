//! Where people can walk, what blocks a line of sight, and routes around obstacles.
use crate::{places::{self, elevation}, world::Ladder};
use bevy::prelude::*;
use std::collections::VecDeque;

#[derive(Resource)]
pub struct Nav {
    pub solids: Vec<(Vec3, Vec3)>,
    pub ladders: Vec<Ladder>,
    /// Boxes around vehicles, renewed on every frame, with the vehicle they belong to.
    pub moving: Vec<(Vec3, Vec3, Entity)>,
    /// Clouds of smoke: their middle, how far they reach and how old they are.
    pub smoke: Vec<(Vec3, f32, f32)>,
    /// Nobody walks further out than this.
    pub bounds: f32,
    /// Half-metre cells along one side of the map, and which of them a person fits in.
    side: usize,
    open: Vec<bool>,
    wall: Vec<bool>,
    /// Whether anything solid is within a metre: most cells lie in the open and need no look at the boxes.
    near: Vec<bool>,
    /// Too steep or too deep to walk.
    cliff: Vec<bool>,
}

impl Nav {
    /// The outpost alone for the waves, or the whole country of a mission. The game moves there.
    pub fn new(mission: Option<usize>) -> Self {
        let place = places::place_of(mission);
        places::go_to(place);
        let land = places::land(place);
        let bounds = if mission.is_some() { 150. } else { 29. };
        let side = if mission.is_some() { 601 } else { 121 };
        let mut nav = Self { solids: land.solids.clone(), ladders: land.ladders.clone(), moving: vec![], smoke: vec![], bounds, side, open: vec![], wall: vec![false; side * side], near: vec![false; side * side], cliff: vec![] };
        nav.cliff = places::cliffs(&nav, place, side);
        nav.open = (0..side * side).map(|i| nav.spot(i).abs().max_element() <= bounds - 0.35 && !nav.cliff[i]).collect();
        let mid = (side / 2) as f32;
        let cell = |v: f32| (v * 2. + mid).clamp(0., side as f32 - 1.) as usize;
        for (lo, hi) in &nav.solids {
            for z in cell(lo.z - 1.5)..=cell(hi.z + 1.5) {
                nav.near[z * side + cell(lo.x - 1.5)..=z * side + cell(hi.x + 1.5)].fill(true);
            }
        }
        for (lo, hi) in nav.solids.clone() {
            for z in cell(lo.z - 1.)..=cell(hi.z + 1.) {
                for x in cell(lo.x - 1.)..=cell(hi.x + 1.) {
                    let (i, p) = (z * side + x, nav.spot(z * side + x));
                    nav.open[i] &= !nav.blocked(p, 0.35);
                    nav.wall[i] |= p.x >= lo.x - 0.25 && p.x <= hi.x + 0.25 && p.y >= lo.z - 0.25 && p.y <= hi.z + 0.25;
                }
            }
        }
        nav
    }
    pub fn spot(&self, i: usize) -> Vec2 {
        Vec2::new((i % self.side) as f32, (i / self.side) as f32) / 2. - (self.side / 2) as f32 / 2.
    }
    fn cell(&self, p: Vec2) -> IVec2 {
        (p * 2. + (self.side / 2) as f32).round().as_ivec2()
    }
    /// For maps: whether something solid stands here.
    pub fn wall_at(&self, p: Vec2) -> bool {
        let c = self.cell(p);
        c.min_element() >= 0 && c.max_element() < self.side as i32 && self.wall[c.y as usize * self.side + c.x as usize]
    }
    pub fn blocked(&self, p: Vec2, r: f32) -> bool {
        self.blocked_for(None, p, r)
    }
    /// The same for a vehicle, which does not stand in its own way.
    pub fn blocked_for(&self, me: Option<Entity>, p: Vec2, r: f32) -> bool {
        if p.abs().max_element() > self.bounds - r {
            return true;
        }
        let c = self.cell(p);
        let c = c.y as usize * self.side + c.x as usize;
        if self.cliff[c] {
            return true;
        }
        // The way up to a ladder stays clear even where a boulder's square box overlaps it.
        let strip = |l: &Ladder| {
            let q = p - l.at;
            let away = q.dot(l.out);
            away > 0.05 && away < l.reach && q.perp_dot(l.out).abs() < 0.7
        };
        let inside = |lo: &Vec3, hi: &Vec3| p.x > lo.x - r && p.x < hi.x + r && p.y > lo.z - r && p.y < hi.z + r;
        (self.near[c] || r > 1.) && !self.ladders.iter().any(strip) && self.solids.iter().any(|(lo, hi)| inside(lo, hi)) || self.moving.iter().any(|(lo, hi, who)| Some(*who) != me && inside(lo, hi))
    }
    /// The nearest place to this one where a person can stand.
    pub fn free(&self, p: Vec2) -> Vec2 {
        if !self.blocked(p, 0.36) {
            return p;
        }
        // The map of walkable places knows only what stands still, so step out from under a vehicle by hand.
        let q = self.nearest(p).map_or(p, |i| self.spot(i));
        (0..200).map(|i| q + Vec2::from_angle(i as f32 * 2.4) * 0.35 * (i as f32).sqrt()).find(|q| !self.blocked(*q, 0.36)).unwrap_or(q)
    }
    /// Moves along each axis on its own, so walking into a wall slides along it.
    pub fn slide(&self, p: &mut Vec2, step: Vec2) {
        // Someone a vehicle has rolled or landed on can always walk out of it.
        let under = self.under(*p);
        let shut = |q: Vec2| self.blocked(q, 0.35) && !(under && self.under(q));
        if !shut(*p + Vec2::new(step.x, 0.)) {
            p.x += step.x;
        }
        if !shut(*p + Vec2::new(0., step.y)) {
            p.y += step.y;
        }
    }
    /// Whether a vehicle covers this place.
    pub fn under(&self, p: Vec2) -> bool {
        self.moving.iter().any(|(lo, hi, _)| p.x > lo.x - 0.35 && p.x < hi.x + 0.35 && p.y > lo.z - 0.35 && p.y < hi.z + 0.35)
    }
    pub fn clear_walk(&self, a: Vec2, b: Vec2) -> bool {
        let steps = (a.distance(b) / 0.25).ceil().max(1.) as usize;
        let mut inside = self.blocked(a, 0.35);
        for i in 1..=steps {
            let hit = self.blocked(a.lerp(b, i as f32 / steps as f32), 0.35);
            if hit && !inside {
                return false;
            }
            inside &= hit;
        }
        !inside
    }
    /// Distance along a ray to the first solid box, up to `limit`.
    pub fn wall_distance(&self, from: Vec3, dir: Vec3, limit: f32) -> f32 {
        self.ray(from, dir, limit, true)
    }
    /// The same, with or without the vehicles.
    pub fn ray(&self, from: Vec3, dir: Vec3, limit: f32, vehicles: bool) -> f32 {
        self.cast(from, dir, limit, |_| vehicles)
    }
    /// The same past one's own vehicle.
    pub fn ray_from(&self, me: Option<Entity>, from: Vec3, dir: Vec3, limit: f32) -> f32 {
        self.cast(from, dir, limit, |who| Some(who) != me)
    }
    fn cast(&self, from: Vec3, dir: Vec3, limit: f32, stops: impl Fn(Entity) -> bool) -> f32 {
        let inv = dir.recip();
        self.solids.iter().map(|(lo, hi)| (lo, hi)).chain(self.moving.iter().filter(|m| stops(m.2)).map(|(lo, hi, _)| (lo, hi))).fold(limit, |best, (lo, hi)| {
            let (a, b) = ((*lo - from) * inv, (*hi - from) * inv);
            let (near, far) = (a.min(b).max_element(), a.max(b).min_element());
            if far >= near.max(0.) && near.max(0.) < best { near.max(0.) } else { best }
        })
    }
    pub fn clear_line(&self, a: Vec3, b: Vec3) -> bool {
        self.clear_line_to(None, a, b)
    }
    /// The same to someone who sits in this vehicle, which does not hide them.
    pub fn clear_line_to(&self, ride: Option<Entity>, a: Vec3, b: Vec3) -> bool {
        let to = b - a;
        self.ray_from(ride, a, to.normalize(), 200.) >= to.length() - 0.4
            && !self.smoke.iter().any(|(c, r, _)| c.distance(a + to * ((*c - a).dot(to) / to.length_squared()).clamp(0., 1.)) < *r)
            && (1..12).all(|i| {
                let p = a + to * (i as f32 / 12.);
                elevation(p.x, p.z) <= p.y - 0.15
            })
    }
    /// Corners to walk through to reach `to`, straightened where the way is clear. Empty when there is no route.
    pub fn route(&self, from: Vec2, to: Vec2) -> Vec<Vec2> {
        if self.clear_walk(from, to) {
            return vec![to];
        }
        let (Some(start), Some(end)) = (self.nearest(from), self.nearest(to)) else { return vec![] };
        let mut came = vec![usize::MAX; self.open.len()];
        came[end] = end;
        let mut queue = VecDeque::from([end]);
        // Vehicles, as ranges of cells, so that routes go around them. Both ends stay usable.
        let grow = Vec2::splat(0.4);
        let parked: Vec<(IVec2, IVec2)> = self.moving.iter().map(|(lo, hi, _)| (self.cell(lo.xz() - grow), self.cell(hi.xz() + grow))).collect();
        let taken = |i: usize| i != start && parked.iter().any(|(lo, hi)| { let c = IVec2::new((i % self.side) as i32, (i / self.side) as i32); c.cmpge(*lo).all() && c.cmple(*hi).all() });
        // Searched backwards from the goal, so following `came` from the start walks forwards.
        while let Some(i) = queue.pop_front() {
            if i == start {
                break;
            }
            let side = self.side;
            let (x, z) = (i % side, i / side);
            for j in [(x > 0).then(|| i - 1), (x + 1 < side).then_some(i + 1), (z > 0).then(|| i.wrapping_sub(side)), (z + 1 < side).then_some(i + side)].into_iter().flatten() {
                if self.open[j] && came[j] == usize::MAX && !taken(j) {
                    came[j] = i;
                    queue.push_back(j);
                }
            }
        }
        if came[start] == usize::MAX {
            return vec![];
        }
        let mut cells = vec![self.spot(start)];
        let mut i = start;
        while i != end {
            i = came[i];
            cells.push(self.spot(i));
        }
        let (mut out, mut at, mut k) = (vec![], from, 0);
        while k < cells.len() {
            // Skip ahead to the furthest corner that can be walked to directly.
            let next = (k..cells.len().min(k + 40)).rev().find(|&j| self.clear_walk(at, cells[j])).unwrap_or(k);
            at = cells[next];
            out.push(at);
            k = next + 1;
        }
        out
    }
    fn nearest(&self, p: Vec2) -> Option<usize> {
        let c = self.cell(p);
        (0..24i32).find_map(|r| {
            (-r..=r)
                .flat_map(|a| (-r..=r).map(move |b| IVec2::new(a, b)))
                .filter(|o| o.x.abs().max(o.y.abs()) == r)
                .map(|o| c + o)
                .filter(|q| q.min_element() >= 0 && q.max_element() < self.side as i32)
                .map(|q| q.y as usize * self.side + q.x as usize)
                .filter(|&i| self.open[i])
                .min_by(|&a, &b| self.spot(a).distance_squared(p).total_cmp(&self.spot(b).distance_squared(p)))
        })
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn the_short_look_misses_nothing_solid() {
        let nav = Nav::new(Some(6));
        for i in 0..40_000 {
            let p = Vec2::new((i as f32 * 0.7549).fract(), (i as f32 * 0.5698).fract()) * 290. - 145.;
            for r in [0.35, 0.95] {
                let solid = nav.solids.iter().any(|(lo, hi)| p.x > lo.x - r && p.x < hi.x + r && p.y > lo.z - r && p.y < hi.z + r);
                assert!(!solid || nav.near[(nav.cell(p).y as usize) * nav.side + nav.cell(p).x as usize], "{p}");
            }
        }
    }
    #[test]
    fn every_spawn_can_reach_the_player_start() {
        let nav = Nav::new(None);
        let start = Vec2::new(0., 25.);
        assert!(!nav.blocked(start, 0.35));
        for (x, z) in crate::soldier::SPAWNS {
            let from = nav.free(Vec2::new(x, z));
            assert!(!nav.blocked(from, 0.35), "nobody fits at {from}");
            let route = nav.route(from, start);
            assert!(!route.is_empty(), "no route from {from}");
            let mut at = from;
            for p in route {
                assert!(nav.clear_walk(at, p), "route from {from} cuts through a wall at {p}");
                at = p;
            }
            assert!(at.distance(start) < 0.8);
        }
    }
    #[test]
    fn walls_stop_bullets_and_people() {
        let nav = Nav::new(None);
        let (from, to) = (Vec2::new(-13., -4.), Vec2::new(-13., -26.));
        assert!(!nav.clear_walk(from, to));
        assert!(!nav.clear_line(Vec3::new(-19., 1.5, -14.) - Vec3::X * 4., Vec3::new(-7., 1.5, -14.) + Vec3::X * 3.));
        assert_eq!(nav.wall_distance(Vec3::new(0., 100., 0.), Vec3::Y, 50.), 50.);
    }
    #[test]
    fn only_the_own_jeep_hides_no_driver() {
        let mut nav = Nav::new(None);
        let mut world = World::new();
        let (jeep, truck) = (world.spawn_empty().id(), world.spawn_empty().id());
        // High up, clear of everything else.
        let (guard, driver) = (Vec3::new(0., 101.5, 0.), Vec3::new(20., 101.7, 0.));
        let round = |c: Vec3, who| (c - Vec3::new(1., 2.7, 1.), c + Vec3::new(1., 0.2, 1.), who);
        nav.moving = vec![round(driver, jeep)];
        assert!(!nav.clear_line(guard, driver) && nav.clear_line_to(Some(jeep), guard, driver));
        nav.moving.push(round(Vec3::new(10., 101.7, 0.), truck));
        assert!(!nav.clear_line_to(Some(jeep), guard, driver));
    }
    #[test]
    fn every_mission_can_be_walked() {
        // All faults together, because moving one thing often puts another in the way.
        let mut faults = vec![];
        for (i, m) in crate::story::MISSIONS.iter().enumerate() {
            let nav = Nav::new(Some(i));
            let mut at = Vec2::from(m.start);
            assert!(!nav.blocked(at, 0.35), "mission {i} starts inside something");
            for (k, t) in m.tasks.iter().enumerate() {
                let route = nav.route(at, t.at.into());
                let end = *route.last().unwrap_or_else(|| panic!("mission {i}: no way to objective {k}"));
                if end.distance(t.at.into()) >= t.radius() - 0.3 {
                    faults.push(format!("mission {i}: objective {k} is only reached to {end}"));
                }
                at = end;
            }
            // Everyone and everything stands in the open, on ground that is joined to the start.
            for q in m.places() {
                let (meant, q) = (Vec2::from(q), nav.free(q.into()));
                if nav.blocked(q, 0.35) || nav.route(q, m.start.into()).is_empty() {
                    faults.push(format!("mission {i}: {q} is cut off"));
                }
                if i > 6 && meant.distance(q) > 1. {
                    faults.push(format!("mission {i}: {meant} is taken, {q} is the nearest"));
                }
            }
            for r in m.routes {
                for w in 0..r.len() {
                    let (a, b) = (nav.free(r[w].into()), nav.free(r[(w + 1) % r.len()].into()));
                    if nav.route(a, b).is_empty() {
                        faults.push(format!("mission {i}: patrol cannot walk from {a} to {b}"));
                    }
                }
            }
        }
        assert!(faults.is_empty(), "{}", faults.join("\n"));
    }
}
