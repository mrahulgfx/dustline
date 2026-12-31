//! Pictures drawn in code: the surveyed map of the valley, small icons, and the binocular mask.
use crate::{nav::Nav, places::elevation};
use bevy::{
    asset::RenderAssetUsages,
    prelude::*,
    render::render_resource::{Extent3d, TextureDimension, TextureFormat},
};

/// The map shows this many metres to each side of the middle, at this many pixels a metre.
pub const REACH: f32 = 150.;
const SCALE: f32 = 3.4;

pub fn picture(width: usize, height: usize, data: Vec<u8>) -> Image {
    Image::new(Extent3d { width: width as u32, height: height as u32, depth_or_array_layers: 1 }, TextureDimension::D2, data, TextureFormat::Rgba8UnormSrgb, RenderAssetUsages::default())
}

/// Slopes shaded from the north-west, a contour every two metres and a stronger one every ten, tactical grid lines, and everything solid in pale stone.
pub fn survey(nav: &Nav) -> Image {
    let n = (REACH * 2. * SCALE) as usize;
    let mut data = vec![255; n * n * 4];
    let workers = 6;
    std::thread::scope(|scope| {
        for (part, rows) in data.chunks_mut(n * 4 * n.div_ceil(workers)).enumerate() {
            scope.spawn(move || {
                let first = part * n.div_ceil(workers);
                let at = |x: usize, y: usize| Vec2::new(x as f32 + 0.5, y as f32 + 0.5) / SCALE - REACH;
                let height = |x: usize, y: usize| {
                    let q = at(x, y);
                    elevation(q.x, q.y)
                };
                for (j, row) in rows.chunks_mut(n * 4).enumerate() {
                    let y = first + j;
                    let mut here = height(0, y);
                    for x in 0..n {
                        let q = at(x, y);
                        let (right, down) = (height(x + 1, y), height(x, y + 1));
                        let slope = Vec2::new(right - here, down - here);
                        let steep = slope.length().max(1e-4);
                        let light = (0.28 + slope.dot(Vec2::splat(0.7)) * 1.65).clamp(0., 1.);
                        let mut c = Vec3::new(10., 18., 26.).lerp(Vec3::new(42., 64., 78.), light);
                        for (every, ink, tint) in [(2., 0.16, Vec3::new(120., 162., 180.)), (10., 0.45, Vec3::new(245., 182., 64.))] {
                            let off = (here / every - (here / every).round()).abs() * every / steep;
                            // Level ground would otherwise turn into one wide line.
                            c = c.lerp(tint, ink * (1.2 - off).clamp(0., 1.) * (steep / 0.012).min(1.));
                        }
                        // Tactical 20 m coordinate grid and concentric radar range rings.
                        let gx = ((q.x / 20.).fract().abs()).min(1. - (q.x / 20.).fract().abs()) * 20. * SCALE;
                        let gy = ((q.y / 20.).fract().abs()).min(1. - (q.y / 20.).fract().abs()) * 20. * SCALE;
                        if gx < 0.75 || gy < 0.75 {
                            c = c.lerp(Vec3::new(115., 165., 185.), 0.28);
                        }
                        let r = q.length();
                        let ring = ((r / 35.).fract().abs()).min(1. - (r / 35.).fract().abs()) * 35. * SCALE;
                        if r > 12. && ring < 0.85 {
                            c = c.lerp(Vec3::new(150., 198., 214.), 0.26);
                        }
                        if nav.wall_at(q) {
                            c = Vec3::new(186., 196., 200.);
                        }
                        for k in 0..3 {
                            row[x * 4 + k] = c[k] as u8;
                        }
                        here = right;
                    }
                }
            });
        }
    });
    picture(n, n, data)
}

/// Icon outlines on a 24-unit square (white so they can be tinted) plus 9-slice menu plates and corner-cut frames.
#[derive(Resource)]
pub struct Icons {
    pub star: Handle<Image>,
    pub no_star: Handle<Image>,
    pub you: Handle<Image>,
    pub arc: Handle<Image>,
    pub eye: Handle<Image>,
    pub no_eye: Handle<Image>,
    pub plate_off: Handle<Image>,
    pub plate_on: Handle<Image>,
    pub frame: Handle<Image>,
    pub map_frame: Handle<Image>,
    pub play: Handle<Image>,
    pub hex: Handle<Image>,
    pub compass: Handle<Image>,
    pub target: Handle<Image>,
    pub gear: Handle<Image>,
    pub exit: Handle<Image>,
    pub restart: Handle<Image>,
    pub shield: Handle<Image>,
    pub monitor: Handle<Image>,
    pub speaker: Handle<Image>,
    pub music: Handle<Image>,
    pub mouse: Handle<Image>,
    pub back: Handle<Image>,
}
/// Tabler's star.
const STAR: [(f32, f32); 10] = [(12., 17.75), (5.828, 20.995), (7.007, 14.122), (2.007, 9.255), (8.907, 8.255), (11.993, 2.002), (15.079, 8.255), (21.979, 9.255), (16.979, 14.122), (18.158, 20.995)];
const YOU: [(f32, f32); 4] = [(12., 1.), (21., 22.), (12., 17.5), (3., 22.)];
const PLAY: [(f32, f32); 3] = [(6.5, 4.), (19.5, 12.), (6.5, 20.)];
const HEX: [(f32, f32); 6] = [(12., 3.), (20., 7.5), (20., 16.5), (12., 21.), (4., 16.5), (4., 7.5)];
const SHIELD: [(f32, f32); 6] = [(12., 3.), (19.5, 6.), (18.5, 14.5), (12., 21.), (5.5, 14.5), (4.5, 6.)];
const BACK_ARROW: [(f32, f32); 3] = [(15.5, 5.), (8.5, 12.), (15.5, 19.)];

fn seg(p: Vec2, a: Vec2, b: Vec2) -> f32 {
    let t = ((p - a).dot(b - a) / (b - a).length_squared().max(1e-6)).clamp(0., 1.);
    p.distance(a.lerp(b, t))
}
fn glyph(f: impl Fn(Vec2) -> f32) -> Image {
    const N: usize = 64;
    let data = (0..N * N)
        .flat_map(|i| {
            let p = Vec2::new((i % N) as f32 + 0.5, (i / N) as f32 + 0.5) * 24. / N as f32;
            [255, 255, 255, ((0.5 - f(p) * N as f32 / 24.).clamp(0., 1.) * 255.) as u8]
        })
        .collect();
    picture(N, N, data)
}
/// Bold slanted chamfered menu plate (128×64, 9-slice border 14 px): rich dark slate with crisp steel edge when idle, warm amber gradient when selected.
fn plate(selected: bool) -> Image {
    const W: usize = 128;
    const H: usize = 64;
    let (w, h, c) = (W as f32, H as f32, 10.0);
    let poly = [(c + 2., 2.), (w - 2., 2.), (w - 2., h - c - 2.), (w - c - 2., h - 2.), (2., h - 2.), (2., c + 2.)];
    let data = (0..W * H)
        .flat_map(|i| {
            let p = Vec2::new((i % W) as f32 + 0.5, (i / W) as f32 + 0.5);
            let d = outline(&poly, p);
            let inside = (0.5 - d).clamp(0., 1.);
            let edge = (1.6 - d.abs()).clamp(0., 1.);
            let v = (p.y / h).clamp(0., 1.);
            if selected {
                let glow = (1. - d.max(0.) / 2.2).clamp(0., 1.);
                let top_hi = if p.y < 5. { 1. } else { 0. };
                let r = 255.0_f32;
                let g = (184. - 36. * v + 32. * edge * top_hi).clamp(0., 255.);
                let b = (28. - 24. * v + 55. * edge * top_hi).clamp(0., 255.);
                let a = (inside * 255.).max(glow * 70.);
                [r as u8, g as u8, b as u8, a.clamp(0., 255.) as u8]
            } else {
                let fill_r = 24. - 8. * v;
                let fill_g = 34. - 10. * v;
                let fill_b = 44. - 12. * v;
                let top_hi = if p.y < 5. { 1.25 } else { 1.0 };
                let r = fill_r * (1. - edge) + (98. * top_hi) * edge;
                let g = fill_g * (1. - edge) + (116. * top_hi) * edge;
                let b = fill_b * (1. - edge) + (130. * top_hi) * edge;
                let a = (inside * 238.).max(edge * 245.) * inside.max(edge);
                [r.clamp(0., 255.) as u8, g.clamp(0., 255.) as u8, b.clamp(0., 255.) as u8, a.clamp(0., 255.) as u8]
            }
        })
        .collect();
    picture(W, H, data)
}
/// V2 dark chamfered panel frame with bold amber corner-cut L-brackets (160×160, 9-slice border 48 px; brackets stay inside 48 px so nothing leaks into center slices).
fn corner_frame(fill_alpha: f32) -> Image {
    const N: usize = 160;
    let (w, h, c) = (N as f32, N as f32, 22.0);
    let poly = [(c + 4., 4.), (w - 4., 4.), (w - 4., h - c - 4.), (w - c - 4., h - 4.), (4., h - 4.), (4., c + 4.)];
    let tl = [Vec2::new(4., 40.), Vec2::new(4., c + 4.), Vec2::new(c + 4., 4.), Vec2::new(40., 4.)];
    let br = [Vec2::new(w - 40., h - 4.), Vec2::new(w - c - 4., h - 4.), Vec2::new(w - 4., h - c - 4.), Vec2::new(w - 4., h - 40.)];
    let tr = [Vec2::new(w - 26., 4.), Vec2::new(w - 4., 4.), Vec2::new(w - 4., 26.)];
    let bl = [Vec2::new(4., h - 26.), Vec2::new(4., h - 4.), Vec2::new(26., h - 4.)];
    let all_corners = fill_alpha == 0.;
    let data = (0..N * N)
        .flat_map(|i| {
            let p = Vec2::new((i % N) as f32 + 0.5, (i / N) as f32 + 0.5);
            let d = outline(&poly, p);
            let inside = (0.5 - d).clamp(0., 1.);
            let border = (1.5 - d.abs()).clamp(0., 1.);
            let mut bd = tl.windows(2).chain(br.windows(2)).map(|s| seg(p, s[0], s[1])).fold(f32::MAX, f32::min);
            if all_corners {
                bd = bd.min(tr.windows(2).chain(bl.windows(2)).map(|s| seg(p, s[0], s[1])).fold(f32::MAX, f32::min));
            }
            let bracket = (2.6 - bd).clamp(0., 1.);
            let glow = (1. - (bd / 5.0)).clamp(0., 1.) * 0.35;
            let v = (p.y / h).clamp(0., 1.);
            let mut r = (15. - 4. * v) * inside;
            let mut g = (22. - 6. * v) * inside;
            let mut b = (29. - 7. * v) * inside;
            let mut a = inside * fill_alpha;
            if border > 0. {
                r = r * (1. - border) + 82. * border;
                g = g * (1. - border) + 100. * border;
                b = b * (1. - border) + 114. * border;
                a = a.max(border * 225.);
            }
            if glow > 0. {
                r = r * (1. - glow) + 255. * glow;
                g = g * (1. - glow) + 163. * glow;
                b = b * (1. - glow) + 5. * glow;
                a = a.max(glow * 180.);
            }
            if bracket > 0. {
                r = r * (1. - bracket) + 255. * bracket;
                g = g * (1. - bracket) + 168. * bracket;
                b = b * (1. - bracket) + 10. * bracket;
                a = a.max(bracket * 255.);
            }
            [r.clamp(0., 255.) as u8, g.clamp(0., 255.) as u8, b.clamp(0., 255.) as u8, a.clamp(0., 255.) as u8]
        })
        .collect();
    picture(N, N, data)
}

fn icon(points: &[(f32, f32)], filled: bool) -> Image {
    const N: usize = 72;
    let data = (0..N * N)
        .flat_map(|i| {
            let p = Vec2::new((i % N) as f32 + 0.5, (i / N) as f32 + 0.5) * 24. / N as f32;
            let away = outline(points, p);
            // Outlines are two units wide, like the rest of the icon set.
            let d = if filled { away } else { away.abs() - 1. };
            [255, 255, 255, ((0.5 - d * N as f32 / 24.).clamp(0., 1.) * 255.) as u8]
        })
        .collect();
    picture(N, N, data)
}
/// Distance to the edge of a polygon, negative inside.
fn outline(points: &[(f32, f32)], p: Vec2) -> f32 {
    let (mut near, mut inside) = (f32::MAX, false);
    for i in 0..points.len() {
        let (a, b) = (Vec2::from(points[i]), Vec2::from(points[(i + 1) % points.len()]));
        let t = ((p - a).dot(b - a) / (b - a).length_squared()).clamp(0., 1.);
        near = near.min(p.distance(a.lerp(b, t)));
        if (a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x {
            inside = !inside;
        }
    }
    if inside { -near } else { near }
}
/// Tabler's eye, and the same crossed out.
fn eye(shut: bool) -> Image {
    const N: usize = 72;
    // The lids: a curve through the corners, sampled.
    let lid = |t: f32, up: f32| Vec2::new(3. + 18. * t, 12. + up * 6. * (1. - (2. * t - 1.).powi(2)));
    let edge: Vec<(f32, f32)> = (0..24).map(|i| lid(i as f32 / 24., -1.)).chain((0..24).map(|i| lid(1. - i as f32 / 24., 1.))).map(|q| (q.x, q.y)).collect();
    let data = (0..N * N)
        .flat_map(|i| {
            let p = Vec2::new((i % N) as f32 + 0.5, (i / N) as f32 + 0.5) * 24. / N as f32;
            let mut d = (outline(&edge, p).abs() - 1.).min((p.distance(Vec2::splat(12.)) - 2.).abs() - 1.);
            if shut {
                let along = ((p.x + p.y) / 2.).clamp(3., 21.);
                let off = p.distance(Vec2::splat(along));
                // A gap beside the stroke keeps it apart from the eye.
                d = d.max(2.2 - off).min(off - 1.);
            }
            [255, 255, 255, ((0.5 - d * N as f32 / 24.).clamp(0., 1.) * 255.) as u8]
        })
        .collect();
    picture(N, N, data)
}
/// A short tapering stroke at the top of a circle: someone over there is noticing you.
fn arc() -> Image {
    const N: usize = 256;
    let data = (0..N * N)
        .flat_map(|i| {
            let p = Vec2::new((i % N) as f32 + 0.5, (i / N) as f32 + 0.5) - N as f32 / 2.;
            let turn = p.x.atan2(-p.y).abs() / 0.22;
            let half = 3.6 * (1. - turn * turn).max(0.).sqrt();
            [255, 255, 255, ((half - (p.length() - 116.).abs()).clamp(0., 1.) * 255.) as u8]
        })
        .collect();
    picture(N, N, data)
}
/// Black with two round windows this far from the middle, for a screen of this shape. At no distance they are one: a rifle scope.
pub fn binoculars(aspect: f32, apart: f32, wide: f32) -> Image {
    let (h, w) = (540, (540. * aspect) as usize);
    let data = (0..w * h)
        .flat_map(|i| {
            let p = (Vec2::new((i % w) as f32, (i / w) as f32) + 0.5 - Vec2::new(w as f32, h as f32) / 2.) / h as f32;
            let d = (p - Vec2::X * apart).length().min((p + Vec2::X * apart).length());
            [0, 0, 0, (((d - wide) / 0.035).clamp(0., 1.).powi(2) * 255.) as u8]
        })
        .collect();
    picture(w, h, data)
}
pub fn draw_icons(mut commands: Commands, mut images: ResMut<Assets<Image>>) {
    let c = Vec2::splat(12.);
    let compass = glyph(|p| {
        let ring = (p.distance(c) - 8.5).abs() - 0.9;
        let needle = outline(&[(12., 6.5), (14.5, 12.), (12., 17.5), (9.5, 12.)], p);
        ring.min(needle)
    });
    let target = glyph(|p| {
        let r1 = (p.distance(c) - 8.5).abs() - 0.9;
        let r2 = (p.distance(c) - 3.5).abs() - 0.9;
        let ticks = [
            seg(p, Vec2::new(12., 2.), Vec2::new(12., 5.5)),
            seg(p, Vec2::new(12., 18.5), Vec2::new(12., 22.)),
            seg(p, Vec2::new(2., 12.), Vec2::new(5.5, 12.)),
            seg(p, Vec2::new(18.5, 12.), Vec2::new(22., 12.)),
        ]
        .into_iter()
        .fold(f32::MAX, f32::min)
            - 0.9;
        r1.min(r2).min(ticks)
    });
    let gear = glyph(|p| {
        let q = p - c;
        let a = q.y.atan2(q.x);
        let teeth = (q.length() - (6.8 + 1.5 * (a * 8.).cos().clamp(-1., 1.))).abs() - 1.1;
        let hole = (q.length() - 2.8).abs() - 0.9;
        teeth.min(hole)
    });
    let exit = glyph(|p| {
        let door = [
            seg(p, Vec2::new(13., 4.), Vec2::new(4.5, 4.)),
            seg(p, Vec2::new(4.5, 4.), Vec2::new(4.5, 20.)),
            seg(p, Vec2::new(4.5, 20.), Vec2::new(13., 20.)),
            seg(p, Vec2::new(10., 12.), Vec2::new(20., 12.)),
            seg(p, Vec2::new(16., 8.), Vec2::new(20., 12.)),
            seg(p, Vec2::new(16., 16.), Vec2::new(20., 12.)),
        ]
        .into_iter()
        .fold(f32::MAX, f32::min);
        door - 1.
    });
    let restart = glyph(|p| {
        let q = p - c;
        let ang = q.y.atan2(q.x);
        let arc = if ang > -2.4 && ang < 2.2 { (q.length() - 7.5).abs() - 1. } else { 99. };
        let head = seg(p, Vec2::new(16., 4.5), Vec2::new(18., 8.5)).min(seg(p, Vec2::new(13.5, 7.5), Vec2::new(18., 8.5))) - 1.;
        arc.min(head)
    });
    let monitor = glyph(|p| {
        let box_d = outline(&[(3.5, 4.5), (20.5, 4.5), (20.5, 16.), (3.5, 16.)], p).abs() - 0.95;
        let stand = seg(p, Vec2::new(12., 16.), Vec2::new(12., 19.5)).min(seg(p, Vec2::new(8., 19.5), Vec2::new(16., 19.5))) - 0.95;
        box_d.min(stand)
    });
    let speaker = glyph(|p| {
        let body = outline(&[(4., 9.), (8.5, 9.), (13.5, 5.), (13.5, 19.), (8.5, 15.), (4., 15.)], p).abs() - 0.9;
        let q = p - Vec2::new(13.5, 12.);
        let wave = if q.x > 0. && q.y.abs() < q.x * 1.1 { ((q.length() - 3.6).abs().min((q.length() - 6.5).abs())) - 0.85 } else { 99. };
        body.min(wave)
    });
    let music = glyph(|p| {
        let n1 = p.distance(Vec2::new(7.5, 17.5)) - 2.3;
        let n2 = p.distance(Vec2::new(16.5, 16.)) - 2.3;
        let stems = seg(p, Vec2::new(9.5, 17.5), Vec2::new(9.5, 6.5))
            .min(seg(p, Vec2::new(18.5, 16.), Vec2::new(18.5, 5.)))
            .min(seg(p, Vec2::new(9.5, 6.5), Vec2::new(18.5, 5.)))
            - 0.95;
        n1.min(n2).min(stems)
    });
    let mouse = glyph(|p| {
        let q = Vec2::new((p.x - 12.).abs(), (p.y - 12.).abs());
        let body = ((Vec2::new((q.x - 1.5).max(0.), (q.y - 4.).max(0.)).length() - 4.5)).abs() - 0.95;
        let wheel = seg(p, Vec2::new(12., 7.), Vec2::new(12., 10.5)) - 0.95;
        body.min(wheel)
    });
    let hex = glyph(|p| (outline(&HEX, p).abs() - 1.).min(p.distance(c) - 2.2));
    let back = glyph(|p| seg(p, Vec2::from(BACK_ARROW[0]), Vec2::from(BACK_ARROW[1])).min(seg(p, Vec2::from(BACK_ARROW[1]), Vec2::from(BACK_ARROW[2]))) - 1.1);
    commands.insert_resource(Icons {
        star: images.add(icon(&STAR, true)),
        no_star: images.add(icon(&STAR, false)),
        you: images.add(icon(&YOU, true)),
        arc: images.add(arc()),
        eye: images.add(eye(false)),
        no_eye: images.add(eye(true)),
        plate_off: images.add(plate(false)),
        plate_on: images.add(plate(true)),
        frame: images.add(corner_frame(238.)),
        map_frame: images.add(corner_frame(0.)),
        play: images.add(icon(&PLAY, true)),
        hex: images.add(hex),
        compass: images.add(compass),
        target: images.add(target),
        gear: images.add(gear),
        exit: images.add(exit),
        restart: images.add(restart),
        shield: images.add(icon(&SHIELD, false)),
        monitor: images.add(monitor),
        speaker: images.add(speaker),
        music: images.add(music),
        mouse: images.add(mouse),
        back: images.add(back),
    });
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn icons_know_inside_from_outside() {
        assert!(outline(&STAR, Vec2::splat(12.)) < -3.);
        assert!(outline(&STAR, Vec2::new(2., 2.)) > 3.);
        let on = plate(true);
        let d = on.data.as_ref().unwrap();
        // Top-left chamfer is transparent; center is solid amber.
        assert_eq!(d[3], 0);
        let mid = (32 * 128 + 64) * 4;
        assert!(d[mid] > 240 && d[mid + 1] > 140 && d[mid + 2] < 40 && d[mid + 3] > 240);
    }
}
