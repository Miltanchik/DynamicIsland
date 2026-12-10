use crate::win32::to_wide;
use std::path::Path;
use windows::core::PCWSTR;
use windows::Win32::Media::Audio::{PlaySoundW, SND_ASYNC, SND_FILENAME, SND_MEMORY, SND_NODEFAULT};

pub fn stop_timer_sound() {
    unsafe {
        let _ = PlaySoundW(PCWSTR::null(), None, SND_ASYNC);
    }
}

pub fn play_timer_sound(preset: &str, custom_path: &str) {
    if !custom_path.trim().is_empty() && Path::new(custom_path).is_file() {
        let w = to_wide(custom_path);
        unsafe {
            let _ = PlaySoundW(PCWSTR(w.as_ptr()), None, SND_FILENAME | SND_ASYNC | SND_NODEFAULT);
        }
        return;
    }
    let wav = synthesize_preset_wav(preset);
    std::thread::spawn(move || unsafe {
        let _ = PlaySoundW(
            PCWSTR(wav.as_ptr() as *const u16),
            None,
            SND_MEMORY | SND_NODEFAULT,
        );
    });
}

fn synthesize_preset_wav(preset: &str) -> Vec<u8> {
    let sr: u32 = 22050;
    let notes: &[(f32, f32)] = match preset {
        "Chime" => &[(880.0, 0.16), (1108.7, 0.16), (1318.5, 0.30)],
        "Digital" => &[(1046.5, 0.09), (0.0, 0.06), (1046.5, 0.09), (0.0, 0.06), (1396.9, 0.22)],
        "Bell" => &[(659.2, 0.35), (987.7, 0.40)],
        "Pulse" => &[(523.2, 0.12), (659.2, 0.12), (783.9, 0.24)],
        "Soft" => &[(440.0, 0.25), (554.3, 0.35)],
        _ => &[(987.7, 0.11), (1318.5, 0.11), (0.0, 0.08), (987.7, 0.11), (1318.5, 0.22)],
    };

    let mut samples: Vec<i16> = Vec::new();
    for &(freq, dur) in notes {
        let count = (sr as f32 * dur) as usize;
        for i in 0..count {
            if freq <= 1.0 {
                samples.push(0);
            } else {
                let t = i as f32 / sr as f32;
                let env = (1.0 - (i as f32 / count.max(1) as f32)).powf(0.6);
                let s = (2.0 * std::f32::consts::PI * freq * t).sin() * 0.35 * env;
                samples.push((s * 32767.0) as i16);
            }
        }
    }

    let data_bytes = (samples.len() * 2) as u32;
    let mut wav = Vec::with_capacity(44 + data_bytes as usize);
    wav.extend_from_slice(b"RIFF");
    wav.extend_from_slice(&(36 + data_bytes).to_le_bytes());
    wav.extend_from_slice(b"WAVE");
    wav.extend_from_slice(b"fmt ");
    wav.extend_from_slice(&16u32.to_le_bytes());
    wav.extend_from_slice(&1u16.to_le_bytes()); // PCM
    wav.extend_from_slice(&1u16.to_le_bytes()); // mono
    wav.extend_from_slice(&sr.to_le_bytes());
    wav.extend_from_slice(&(sr * 2).to_le_bytes());
    wav.extend_from_slice(&2u16.to_le_bytes());
    wav.extend_from_slice(&16u16.to_le_bytes());
    wav.extend_from_slice(b"data");
    wav.extend_from_slice(&data_bytes.to_le_bytes());
    for s in samples {
        wav.extend_from_slice(&s.to_le_bytes());
    }
    wav
}
