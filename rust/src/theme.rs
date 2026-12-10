use crate::config::IslandConfigData;
use windows::Win32::Graphics::Direct2D::Common::D2D1_COLOR_F;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Rgba {
    pub r: u8,
    pub g: u8,
    pub b: u8,
    pub a: u8,
}

impl Rgba {
    pub const fn new(r: u8, g: u8, b: u8, a: u8) -> Self {
        Self { r, g, b, a }
    }

    pub const fn rgb(r: u8, g: u8, b: u8) -> Self {
        Self { r, g, b, a: 255 }
    }

    pub const fn with_alpha(self, a: u8) -> Self {
        Self { a, ..self }
    }

    pub fn to_d2d(self) -> D2D1_COLOR_F {
        D2D1_COLOR_F {
            r: self.r as f32 / 255.0,
            g: self.g as f32 / 255.0,
            b: self.b as f32 / 255.0,
            a: self.a as f32 / 255.0,
        }
    }

    pub fn to_hex(self) -> String {
        format!("#{:02X}{:02X}{:02X}", self.r, self.g, self.b)
    }

    pub fn luminance(self) -> f64 {
        0.299 * (self.r as f64) + 0.587 * (self.g as f64) + 0.114 * (self.b as f64)
    }

    pub fn blend(self, other: Rgba, t: f32) -> Rgba {
        let t = t.clamp(0.0, 1.0);
        let lerp = |a: u8, b: u8| -> u8 {
            ((a as f32) + ((b as f32) - (a as f32)) * t)
                .round()
                .clamp(0.0, 255.0) as u8
        };
        Rgba::new(
            lerp(self.r, other.r),
            lerp(self.g, other.g),
            lerp(self.b, other.b),
            lerp(self.a, other.a),
        )
    }

    pub fn boost_vibrance(self, factor: f32) -> Rgba {
        let max_c = self.r.max(self.g).max(self.b) as f32;
        let min_c = self.r.min(self.g).min(self.b) as f32;
        let mid = (max_c + min_c) * 0.5;
        let boost = |v: u8| -> u8 {
            let fv = v as f32;
            (mid + (fv - mid) * (1.0 + factor)).round().clamp(0.0, 255.0) as u8
        };
        Rgba::new(boost(self.r), boost(self.g), boost(self.b), self.a)
    }
}

pub fn parse_hex(hex: &str, fallback: Rgba) -> Rgba {
    let s = hex.trim().trim_start_matches('#');
    if s.len() == 6 {
        if let (Ok(r), Ok(g), Ok(b)) = (
            u8::from_str_radix(&s[0..2], 16),
            u8::from_str_radix(&s[2..4], 16),
            u8::from_str_radix(&s[4..6], 16),
        ) {
            return Rgba::rgb(r, g, b);
        }
    } else if s.len() == 8 {
        if let (Ok(a), Ok(r), Ok(g), Ok(b)) = (
            u8::from_str_radix(&s[0..2], 16),
            u8::from_str_radix(&s[2..4], 16),
            u8::from_str_radix(&s[4..6], 16),
            u8::from_str_radix(&s[6..8], 16),
        ) {
            return Rgba::new(r, g, b, a);
        }
    }
    fallback
}

/// 1:1 with ColorThemeUtils.ResolveIslandThemeAccents (all 9 presets + default)
pub fn resolve_island_theme_accents(preset: &str, alpha: u8) -> (Rgba, Rgba) {
    let (c1, c2) = match preset {
        "Kinetic Orange" => (Rgba::rgb(255, 85, 0), Rgba::rgb(255, 159, 10)),
        "Acid Lime" => (Rgba::rgb(200, 255, 0), Rgba::rgb(16, 185, 129)),
        "Dinasmic Neon" => (Rgba::rgb(34, 211, 238), Rgba::rgb(236, 72, 153)),
        "Apple Blue" => (Rgba::rgb(10, 132, 255), Rgba::rgb(139, 92, 246)),
        "iOS Cyan-Purple" => (Rgba::rgb(34, 211, 238), Rgba::rgb(168, 85, 247)),
        "Yandex Gold-Yellow" => (Rgba::rgb(255, 214, 10), Rgba::rgb(255, 159, 10)),
        "Spotify Neon Green" => (Rgba::rgb(48, 209, 88), Rgba::rgb(34, 211, 238)),
        "Crimson Sunset" => (Rgba::rgb(255, 55, 95), Rgba::rgb(255, 159, 10)),
        "Minimal White" => (Rgba::rgb(245, 245, 247), Rgba::rgb(174, 174, 178)),
        _ => (Rgba::rgb(34, 211, 238), Rgba::rgb(192, 132, 252)),
    };
    (c1.with_alpha(alpha), c2.with_alpha(alpha))
}

#[derive(Debug, Clone, Copy)]
pub struct SettingsPalette {
    pub is_light: bool,
    pub chassis: Rgba,
    pub header_bar: Rgba,
    pub stage_bg: Rgba,
    pub deck_card: Rgba,
    pub deck_hover: Rgba,
    pub deck_inset: Rgba,
    pub well_bg: Rgba,
    pub accent: Rgba,
    pub secondary: Rgba,
    pub text_main: Rgba,
    pub text_muted: Rgba,
    pub text_dim: Rgba,
    pub border: Rgba,
    pub border_hi: Rgba,
}

impl SettingsPalette {
    pub fn from_config(cfg: &IslandConfigData) -> Self {
        let preset = cfg.settings_theme_preset.as_str();
        let (mut is_light, mut chassis, mut header_bar, mut stage_bg, mut deck_card, mut deck_hover, mut deck_inset, mut well_bg, def_acc, def_sec) =
            match preset {
                "Daylight Light" => (
                    true,
                    Rgba::rgb(239, 241, 246),
                    Rgba::rgb(229, 233, 241),
                    Rgba::rgb(231, 235, 243),
                    Rgba::rgb(255, 255, 255),
                    Rgba::rgb(243, 246, 252),
                    Rgba::rgb(234, 238, 246),
                    Rgba::rgb(223, 228, 239),
                    Rgba::rgb(10, 132, 255),
                    Rgba::rgb(16, 185, 129),
                ),
                "Cyber Neon" => (
                    false,
                    Rgba::rgb(7, 9, 19),
                    Rgba::rgb(10, 14, 28),
                    Rgba::rgb(10, 13, 26),
                    Rgba::rgb(16, 21, 40),
                    Rgba::rgb(24, 32, 58),
                    Rgba::rgb(11, 15, 30),
                    Rgba::rgb(6, 8, 17),
                    Rgba::rgb(34, 211, 238),
                    Rgba::rgb(236, 72, 153),
                ),
                "Monochrome" => (
                    false,
                    Rgba::rgb(14, 14, 16),
                    Rgba::rgb(18, 18, 21),
                    Rgba::rgb(17, 17, 20),
                    Rgba::rgb(24, 24, 28),
                    Rgba::rgb(35, 35, 41),
                    Rgba::rgb(18, 18, 21),
                    Rgba::rgb(10, 10, 12),
                    Rgba::rgb(228, 228, 234),
                    Rgba::rgb(161, 161, 170),
                ),
                _ => (
                    false,
                    Rgba::rgb(11, 11, 13),
                    Rgba::rgb(14, 14, 17),
                    Rgba::rgb(14, 14, 17),
                    Rgba::rgb(18, 18, 21),
                    Rgba::rgb(26, 26, 31),
                    Rgba::rgb(13, 13, 16),
                    Rgba::rgb(9, 9, 11),
                    Rgba::rgb(255, 85, 0),
                    Rgba::rgb(200, 255, 0),
                ),
            };

        let mut accent = def_acc;
        let mut secondary = def_sec;

        if preset == "Custom" {
            if !cfg.settings_custom_bg_hex.trim().is_empty() {
                let base_bg = parse_hex(&cfg.settings_custom_bg_hex, Rgba::rgb(14, 16, 22));
                is_light = base_bg.luminance() >= 140.0;
                chassis = base_bg;
                if is_light {
                    header_bar = base_bg.blend(Rgba::rgb(0, 0, 0), 0.04);
                    stage_bg = base_bg.blend(Rgba::rgb(0, 0, 0), 0.03);
                    deck_card = base_bg.blend(Rgba::rgb(255, 255, 255), 0.65);
                    deck_hover = base_bg.blend(Rgba::rgb(255, 255, 255), 0.35);
                    deck_inset = base_bg.blend(Rgba::rgb(0, 0, 0), 0.05);
                    well_bg = base_bg.blend(Rgba::rgb(0, 0, 0), 0.09);
                } else {
                    header_bar = base_bg.blend(Rgba::rgb(255, 255, 255), 0.03);
                    stage_bg = base_bg.blend(Rgba::rgb(255, 255, 255), 0.02);
                    deck_card = base_bg.blend(Rgba::rgb(255, 255, 255), 0.06);
                    deck_hover = base_bg.blend(Rgba::rgb(255, 255, 255), 0.12);
                    deck_inset = base_bg.blend(Rgba::rgb(0, 0, 0), 0.18);
                    well_bg = base_bg.blend(Rgba::rgb(0, 0, 0), 0.32);
                }
            }
            accent = parse_hex(&cfg.settings_custom_accent_hex, def_acc);
            secondary = accent.blend(
                if is_light {
                    Rgba::rgb(16, 185, 129)
                } else {
                    Rgba::rgb(255, 255, 255)
                },
                0.28,
            );
        }

        if cfg.settings_sync_island_accent {
            let (ic1, ic2) = resolve_island_theme_accents(&cfg.theme_preset, 255);
            accent = ic1;
            secondary = ic2;
        }

        let (text_main, text_muted, text_dim, border, border_hi) = if is_light {
            (
                Rgba::rgb(18, 22, 33),
                Rgba::rgb(78, 86, 106),
                Rgba::rgb(118, 126, 146),
                Rgba::new(15, 22, 40, 32),
                Rgba::new(15, 22, 40, 76),
            )
        } else {
            (
                Rgba::rgb(242, 243, 247),
                Rgba::rgb(172, 177, 192),
                Rgba::rgb(130, 136, 152),
                Rgba::new(255, 255, 255, 36),
                Rgba::new(255, 255, 255, 80),
            )
        };

        Self {
            is_light,
            chassis,
            header_bar,
            stage_bg,
            deck_card,
            deck_hover,
            deck_inset,
            well_bg,
            accent,
            secondary,
            text_main,
            text_muted,
            text_dim,
            border,
            border_hi,
        }
    }
}

/// Extract a vibrant dominant color pair from BGRA pixel buffer (cover art)
pub fn extract_dominant_pair_bgra(bgra: &[u8], w: u32, h: u32) -> (Rgba, Rgba) {
    if bgra.len() < (w * h * 4) as usize || w == 0 || h == 0 {
        return (Rgba::rgb(34, 211, 238), Rgba::rgb(168, 85, 247));
    }
    let mut r_sum: u64 = 0;
    let mut g_sum: u64 = 0;
    let mut b_sum: u64 = 0;
    let mut count: u64 = 0;

    let mut best_sat: f32 = -1.0;
    let mut vibrant = Rgba::rgb(34, 211, 238);

    let step_x = (w / 16).max(1);
    let step_y = (h / 16).max(1);
    let mut y = 0;
    while y < h {
        let mut x = 0;
        while x < w {
            let idx = ((y * w + x) * 4) as usize;
            let b = bgra[idx];
            let g = bgra[idx + 1];
            let r = bgra[idx + 2];
            let a = bgra[idx + 3];
            if a > 128 {
                r_sum += r as u64;
                g_sum += g as u64;
                b_sum += b as u64;
                count += 1;
                let mx = r.max(g).max(b) as f32;
                let mn = r.min(g).min(b) as f32;
                let sat = if mx > 1.0 { (mx - mn) / mx } else { 0.0 };
                let score = sat * (mx / 255.0);
                if score > best_sat && mx > 55.0 {
                    best_sat = score;
                    vibrant = Rgba::rgb(r, g, b);
                }
            }
            x += step_x;
        }
        y += step_y;
    }

    if count == 0 {
        return (Rgba::rgb(34, 211, 238), Rgba::rgb(168, 85, 247));
    }
    let avg = Rgba::rgb(
        (r_sum / count) as u8,
        (g_sum / count) as u8,
        (b_sum / count) as u8,
    );
    let c1 = vibrant.boost_vibrance(0.35);
    let c2 = avg.blend(Rgba::rgb(255, 255, 255), 0.18).boost_vibrance(0.25);
    (c1, c2)
}
