//! Packs pictures while they load, so that they take a quarter or an eighth of the graphics card's memory: BC1 for colours, BC5 for the two directions of a normal map.
use bevy::render::render_resource::TextureFormat;

/// What a picture of this kind may be packed as. Pictures with see-through parts and small ones stay as they are; 1024+ model maps pack to fit 4 GB VRAM.
pub fn format(data: &[u8], size: (usize, usize), srgb: bool, model: bool) -> Option<TextureFormat> {
    let min_dim = if model { 1024 } else { 1025 };
    if size.0 % 4 != 0 || size.1 % 4 != 0 || size.0.max(size.1) < min_dim || data.chunks_exact(4).any(|p| p[3] < 255) {
        return None;
    }
    if srgb {
        return Some(TextureFormat::Bc1RgbaUnormSrgb);
    }
    // A normal map points outwards everywhere, so it is blue all over.
    let blue = data.chunks_exact(4 * 97).filter(|p| p[2] > 140 && p[0].abs_diff(128) < 115 && p[1].abs_diff(128) < 115).count();
    if blue * 100 < data.len() / (4 * 97) * 97 {
        return Some(TextureFormat::Bc1RgbaUnorm);
    }
    // The ground's shader reads all three numbers of its normal maps; the engine's own works the third out.
    model.then_some(TextureFormat::Bc5RgUnorm)
}
/// Packs a picture with all its halves (see `shrink`).
pub fn pack(all: &[u8], (mut w, mut h): (usize, usize), format: TextureFormat) -> Vec<u8> {
    let (mut out, mut at) = (Vec::with_capacity(all.len() / 4), 0);
    loop {
        let level = &all[at..at + w * h * 4];
        for y in (0..h).step_by(4) {
            for x in (0..w).step_by(4) {
                let block: [[u8; 4]; 16] = std::array::from_fn(|i| {
                    let p = ((y + i / 4).min(h - 1) * w + (x + i % 4).min(w - 1)) * 4;
                    [level[p], level[p + 1], level[p + 2], level[p + 3]]
                });
                if format == TextureFormat::Bc5RgUnorm {
                    out.extend(channel(&block, 0));
                    out.extend(channel(&block, 1));
                } else {
                    out.extend(colours(&block));
                }
            }
        }
        at += w * h * 4;
        if w == 1 && h == 1 {
            return out;
        }
        (w, h) = ((w / 2).max(1), (h / 2).max(1));
    }
}
/// Sixteen colours as two and the steps between them, along the line on which they differ most.
fn colours(block: &[[u8; 4]; 16]) -> [u8; 8] {
    let p = block.map(|c| [c[0] as f32, c[1] as f32, c[2] as f32]);
    let dot = |a: [f32; 3], b: [f32; 3]| a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
    let mean: [f32; 3] = std::array::from_fn(|c| p.iter().map(|q| q[c]).sum::<f32>() / 16.);
    let off = p.map(|q| std::array::from_fn::<f32, 3, _>(|c| q[c] - mean[c]));
    let mut spread = [[0.; 3]; 3];
    for q in &off {
        for (r, row) in spread.iter_mut().enumerate() {
            for (c, v) in row.iter_mut().enumerate() {
                *v += q[r] * q[c];
            }
        }
    }
    let mut axis = [0.9, 1., 0.7];
    for _ in 0..4 {
        let next = spread.map(|row| dot(row, axis));
        let size = dot(next, next).sqrt();
        if size < 1e-3 {
            break;
        }
        axis = next.map(|v| v / size);
    }
    let size = dot(axis, axis).sqrt();
    axis = axis.map(|v| v / size);
    let (low, high) = off.iter().map(|q| dot(*q, axis)).fold((f32::MAX, f32::MIN), |(l, h), v| (l.min(v), h.max(v)));
    // A little inwards: the steps then lie nearer to most of the colours.
    let inset = (high - low) / 32.;
    let end = |t: f32| {
        let part = |c: usize, most: f32| ((mean[c] + axis[c] * t).clamp(0., 255.) / 255. * most).round() as u16;
        part(0, 31.) << 11 | part(1, 63.) << 5 | part(2, 31.)
    };
    let (mut a, mut b) = (end(high - inset), end(low + inset));
    if a < b {
        (a, b) = (b, a);
    }
    let mut steps = 0u32;
    if a != b {
        let (from, to) = (open(a), open(b));
        let line: [f32; 3] = std::array::from_fn(|c| to[c] - from[c]);
        let long = dot(line, line);
        for (i, q) in p.iter().enumerate() {
            let t = dot(std::array::from_fn(|c| q[c] - from[c]), line) / long;
            steps |= [0, 2, 3, 1][(t * 3.).round().clamp(0., 3.) as usize] << (2 * i);
        }
    }
    let (a, b, s) = (a.to_le_bytes(), b.to_le_bytes(), steps.to_le_bytes());
    [a[0], a[1], b[0], b[1], s[0], s[1], s[2], s[3]]
}
fn open(c: u16) -> [f32; 3] {
    [(c >> 11) as f32 * 255. / 31., (c >> 5 & 63) as f32 * 255. / 63., (c & 31) as f32 * 255. / 31.]
}
/// Sixteen values of one channel as the highest, the lowest and eight steps.
fn channel(block: &[[u8; 4]; 16], c: usize) -> [u8; 8] {
    let (low, high) = block.iter().fold((255, 0), |(l, h): (u8, u8), p| (l.min(p[c]), h.max(p[c])));
    let mut steps = 0u64;
    if high > low {
        for (i, p) in block.iter().enumerate() {
            let t = ((high - p[c]) as f32 / (high - low) as f32 * 7.).round() as usize;
            steps |= [0u64, 2, 3, 4, 5, 6, 7, 1][t] << (3 * i);
        }
    }
    let s = steps.to_le_bytes();
    [high, low, s[0], s[1], s[2], s[3], s[4], s[5]]
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn packed_pictures_stay_close_to_the_real_ones() {
        // A slope of skin tones: every colour comes back within a few steps of 255.
        let block: [[u8; 4]; 16] = std::array::from_fn(|i| [150 + 5 * i as u8, 100 + 4 * i as u8, 80 + 3 * i as u8, 255]);
        let b = colours(&block);
        let (x, y) = (open(u16::from_le_bytes([b[0], b[1]])), open(u16::from_le_bytes([b[2], b[3]])));
        let steps = u32::from_le_bytes([b[4], b[5], b[6], b[7]]);
        for (i, p) in block.iter().enumerate() {
            let t = [0., 1., 1. / 3., 2. / 3.][(steps >> (2 * i) & 3) as usize];
            assert!((0..3).all(|c| (x[c] + (y[c] - x[c]) * t - p[c] as f32).abs() < 18.), "{i}");
        }
        let d = channel(&block, 0);
        let steps = u64::from_le_bytes([d[2], d[3], d[4], d[5], d[6], d[7], 0, 0]);
        for (i, p) in block.iter().enumerate() {
            let t = [0., 7., 1., 2., 3., 4., 5., 6.][(steps >> (3 * i) & 7) as usize] / 7.;
            assert!((d[0] as f32 + (d[1] as f32 - d[0] as f32) * t - p[0] as f32).abs() < 6., "{i}");
        }
        // One plain colour, and the size of a whole picture with its halves: 8 + 4 + 2 + 1 blocks across.
        assert_eq!(colours(&[[128; 4]; 16])[4..], [0; 4]);
        let all = vec![200; (0..6).map(|i| (32usize >> i).pow(2) * 4).sum()];
        assert_eq!(pack(&all, (32, 32), TextureFormat::Bc1RgbaUnormSrgb).len(), (64 + 16 + 4 + 1 + 1 + 1) * 8);
    }
}
