use crate::sensors::try_query_process_name_fast;
use std::collections::HashSet;
use std::sync::atomic::{AtomicBool, AtomicI32, AtomicU32, Ordering};
use std::sync::{Arc, Condvar, Mutex};
use std::time::Duration;
use windows::core::Interface;
use windows::Win32::Media::Audio::Endpoints::{IAudioEndpointVolume, IAudioMeterInformation};
use windows::Win32::Media::Audio::{
    eMultimedia, eRender, AudioSessionStateActive, IAudioSessionControl2, IAudioSessionManager2,
    IMMDeviceEnumerator, ISimpleAudioVolume, MMDeviceEnumerator,
};
use windows::Win32::System::Com::{
    CoCreateInstance, CoInitializeEx, CoUninitialize, CLSCTX_ALL, COINIT_MULTITHREADED,
};

const MUSIC_PROCESS_KEYWORDS: &[&str] = &[
    "yandex", "яндекс", "spotify", "aimp", "foobar", "vlc", "mpv", "musicbee", "itunes",
    "applemusic", "vkmusic", "deezer", "tidal", "soundcloud", "chrome", "msedge", "firefox",
    "opera", "brave", "vivaldi",
];

const VIDEO_PROCESS_KEYWORDS: &[&str] = &[
    "vlc", "mpv", "mpc-hc", "mpc-be", "potplayer", "kmplayer", "gom", "zunevideo", "video.ui",
    "smplayer", "telegram",
];

const BROWSER_PROCESS_KEYWORDS: &[&str] = &[
    "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "waterfox", "thorium", "arc",
    "zen", "browser",
];

struct AudioCommandState {
    pending_master_vol: i32,
    pending_master_mute: i32, // -1 none, 0 unmute, 1 mute, 2 toggle
    pending_music_vol: i32,
    pending_music_mute: i32,
    pending_music_target: String,
    active_target_app_id: String,
}

pub struct CoreAudioBridge {
    last_volume: AtomicI32,
    last_muted: AtomicBool,
    last_music_volume: AtomicI32,
    last_music_muted: AtomicBool,
    peak_master: AtomicU32,
    peak_left: AtomicU32,
    peak_right: AtomicU32,
    want_peak_sampling: AtomicBool,
    local_video_audio_active: AtomicBool,
    browser_audio_active: AtomicBool,
    active_audio_pids: Mutex<HashSet<u32>>,
    active_audio_names: Mutex<Vec<String>>,
    cmd_state: Mutex<AudioCommandState>,
    wake_cvar: Condvar,
    stop_flag: AtomicBool,
}

impl CoreAudioBridge {
    pub fn start() -> Arc<Self> {
        let bridge = Arc::new(Self {
            last_volume: AtomicI32::new(50),
            last_muted: AtomicBool::new(false),
            last_music_volume: AtomicI32::new(100),
            last_music_muted: AtomicBool::new(false),
            peak_master: AtomicU32::new(0),
            peak_left: AtomicU32::new(0),
            peak_right: AtomicU32::new(0),
            want_peak_sampling: AtomicBool::new(false),
            local_video_audio_active: AtomicBool::new(false),
            browser_audio_active: AtomicBool::new(false),
            active_audio_pids: Mutex::new(HashSet::new()),
            active_audio_names: Mutex::new(Vec::new()),
            cmd_state: Mutex::new(AudioCommandState {
                pending_master_vol: -1,
                pending_master_mute: -1,
                pending_music_vol: -1,
                pending_music_mute: -1,
                pending_music_target: String::new(),
                active_target_app_id: String::new(),
            }),
            wake_cvar: Condvar::new(),
            stop_flag: AtomicBool::new(false),
        });

        let b_clone = Arc::clone(&bridge);
        std::thread::Builder::new()
            .name("DynamicIslandAudioMTA".to_string())
            .spawn(move || b_clone.worker_loop())
            .ok();

        bridge
    }

    pub fn stop(&self) {
        self.stop_flag.store(true, Ordering::SeqCst);
        self.wake_cvar.notify_all();
    }

    pub fn last_volume(&self) -> i32 {
        self.last_volume.load(Ordering::Relaxed)
    }

    pub fn last_muted(&self) -> bool {
        self.last_muted.load(Ordering::Relaxed)
    }

    pub fn last_music_volume(&self) -> i32 {
        self.last_music_volume.load(Ordering::Relaxed)
    }

    pub fn last_music_muted(&self) -> bool {
        self.last_music_muted.load(Ordering::Relaxed)
    }

    pub fn set_peak_sampling_demand(&self, active: bool) {
        let prev = self.want_peak_sampling.swap(active, Ordering::Relaxed);
        if active && !prev {
            self.wake_cvar.notify_one();
        }
    }

    pub fn sample_audio_peaks(&self) -> (f32, f32, f32) {
        (
            f32::from_bits(self.peak_master.load(Ordering::Relaxed)),
            f32::from_bits(self.peak_left.load(Ordering::Relaxed)),
            f32::from_bits(self.peak_right.load(Ordering::Relaxed)),
        )
    }

    pub fn set_volume(&self, pct: i32) {
        let clamped = pct.clamp(0, 100);
        self.last_volume.store(clamped, Ordering::Relaxed);
        if let Ok(mut st) = self.cmd_state.lock() {
            st.pending_master_vol = clamped;
        }
        self.wake_cvar.notify_one();
    }

    pub fn toggle_mute(&self) {
        let next = !self.last_muted.load(Ordering::Relaxed);
        self.last_muted.store(next, Ordering::Relaxed);
        if let Ok(mut st) = self.cmd_state.lock() {
            st.pending_master_mute = if next { 1 } else { 0 };
        }
        self.wake_cvar.notify_one();
    }

    pub fn set_music_volume(&self, pct: i32, target_app_id: &str) {
        let clamped = pct.clamp(0, 100);
        self.last_music_volume.store(clamped, Ordering::Relaxed);
        if let Ok(mut st) = self.cmd_state.lock() {
            st.pending_music_vol = clamped;
            st.pending_music_target = target_app_id.to_string();
            st.active_target_app_id = target_app_id.to_string();
        }
        self.wake_cvar.notify_one();
    }

    pub fn toggle_music_mute(&self, target_app_id: &str) {
        let next = !self.last_music_muted.load(Ordering::Relaxed);
        self.last_music_muted.store(next, Ordering::Relaxed);
        if let Ok(mut st) = self.cmd_state.lock() {
            st.pending_music_mute = if next { 1 } else { 0 };
            st.pending_music_target = target_app_id.to_string();
            st.active_target_app_id = target_app_id.to_string();
        }
        self.wake_cvar.notify_one();
    }

    pub fn set_active_music_target(&self, target_app_id: &str) {
        if let Ok(mut st) = self.cmd_state.lock() {
            if st.active_target_app_id != target_app_id {
                st.active_target_app_id = target_app_id.to_string();
                self.wake_cvar.notify_one();
            }
        }
    }

    pub fn check_active_video_and_browser_audio(&self) -> (bool, bool, HashSet<u32>) {
        let pids = self
            .active_audio_pids
            .lock()
            .map(|g| g.clone())
            .unwrap_or_default();
        (
            self.local_video_audio_active.load(Ordering::Relaxed),
            self.browser_audio_active.load(Ordering::Relaxed),
            pids,
        )
    }

    pub fn is_any_audio_session_active_for_keywords(&self, keywords: &[String]) -> bool {
        if let Ok(names) = self.active_audio_names.lock() {
            for nm in names.iter() {
                for kw in keywords {
                    if !kw.is_empty() && nm.contains(&kw.to_lowercase()) {
                        return true;
                    }
                }
            }
        }
        false
    }

    fn worker_loop(&self) {
        unsafe {
            let _ = CoInitializeEx(None, COINIT_MULTITHREADED);
        }

        let mut tick_count: u64 = 0;

        while !self.stop_flag.load(Ordering::Relaxed) {
            let (p_mvol, p_mmute, p_musvol, p_musmute, p_mustgt, cur_tgt) = {
                let mut st = self.cmd_state.lock().unwrap();
                let res = (
                    st.pending_master_vol,
                    st.pending_master_mute,
                    st.pending_music_vol,
                    st.pending_music_mute,
                    st.pending_music_target.clone(),
                    st.active_target_app_id.clone(),
                );
                st.pending_master_vol = -1;
                st.pending_master_mute = -1;
                st.pending_music_vol = -1;
                st.pending_music_mute = -1;
                res
            };

            let want_peaks = self.want_peak_sampling.load(Ordering::Relaxed);
            let do_full_scan = (tick_count % 12 == 0)
                || p_musvol >= 0
                || p_musmute >= 0
                || !want_peaks;

            unsafe {
                self.poll_com(
                    p_mvol,
                    p_mmute,
                    p_musvol,
                    p_musmute,
                    if !p_mustgt.is_empty() {
                        &p_mustgt
                    } else {
                        &cur_tgt
                    },
                    want_peaks,
                    do_full_scan,
                );
            }

            tick_count = tick_count.wrapping_add(1);

            let wait_ms = if want_peaks { 22 } else { 700 };
            let st = self.cmd_state.lock().unwrap();
            if st.pending_master_vol < 0
                && st.pending_master_mute < 0
                && st.pending_music_vol < 0
                && st.pending_music_mute < 0
                && !self.stop_flag.load(Ordering::Relaxed)
            {
                let _ = self
                    .wake_cvar
                    .wait_timeout(st, Duration::from_millis(wait_ms));
            }
        }

        unsafe {
            CoUninitialize();
        }
    }

    unsafe fn poll_com(
        &self,
        p_mvol: i32,
        p_mmute: i32,
        p_musvol: i32,
        p_musmute: i32,
        target_app_id: &str,
        want_peaks: bool,
        do_full_scan: bool,
    ) {
        let enumerator: IMMDeviceEnumerator =
            match CoCreateInstance(&MMDeviceEnumerator, None, CLSCTX_ALL) {
                Ok(e) => e,
                Err(_) => return,
            };
        let device = match enumerator.GetDefaultAudioEndpoint(eRender, eMultimedia) {
            Ok(d) => d,
            Err(_) => return,
        };

        // Master volume & mute
        if let Ok(ep) = device.Activate::<IAudioEndpointVolume>(CLSCTX_ALL, None) {
            if p_mvol >= 0 {
                let _ = ep.SetMasterVolumeLevelScalar(p_mvol as f32 / 100.0, std::ptr::null());
            }
            if p_mmute == 0 || p_mmute == 1 {
                let _ = ep.SetMute(p_mmute == 1, std::ptr::null());
            }
            if p_mvol < 0 {
                if let Ok(s) = ep.GetMasterVolumeLevelScalar() {
                    self.last_volume
                        .store((s * 100.0).round().clamp(0.0, 100.0) as i32, Ordering::Relaxed);
                }
            }
            if p_mmute < 0 {
                if let Ok(m) = ep.GetMute() {
                    self.last_muted.store(m.as_bool(), Ordering::Relaxed);
                }
            }
        }

        // Peak meter (only when equalizer needs peaks)
        if want_peaks {
            if let Ok(meter) = device.Activate::<IAudioMeterInformation>(CLSCTX_ALL, None) {
                let master = meter.GetPeakValue().unwrap_or(0.0).clamp(0.0, 1.0);
                let mut left = master;
                let mut right = master;
                if let Ok(ch_cnt) = meter.GetMeteringChannelCount() {
                    if ch_cnt >= 2 {
                        let mut ch = vec![0.0f32; ch_cnt as usize];
                        if meter.GetChannelsPeakValues(&mut ch).is_ok() {
                            left = ch[0].clamp(0.0, 1.0);
                            right = ch[1].clamp(0.0, 1.0);
                        }
                    }
                }
                self.peak_master.store(master.to_bits(), Ordering::Relaxed);
                self.peak_left.store(left.to_bits(), Ordering::Relaxed);
                self.peak_right.store(right.to_bits(), Ordering::Relaxed);
            }
        } else {
            self.peak_master.store(0, Ordering::Relaxed);
            self.peak_left.store(0, Ordering::Relaxed);
            self.peak_right.store(0, Ordering::Relaxed);
        }

        if !do_full_scan {
            return;
        }

        // Per-app sessions: music volume + active video/browser audio detection
        let mgr: IAudioSessionManager2 = match device.Activate(CLSCTX_ALL, None) {
            Ok(m) => m,
            Err(_) => return,
        };
        let sess_enum = match mgr.GetSessionEnumerator() {
            Ok(e) => e,
            Err(_) => return,
        };
        let count = sess_enum.GetCount().unwrap_or(0);
        let tgt_low = target_app_id.to_lowercase();
        let tgt_stem = tgt_low
            .rsplit(|c| c == '\\' || c == '/' || c == '!')
            .next()
            .unwrap_or(&tgt_low)
            .trim_end_matches(".exe");

        let mut video_active = false;
        let mut browser_active = false;
        let mut active_pids = HashSet::new();
        let mut active_names = Vec::new();
        let mut best_music_vol: Option<(i32, bool)> = None;
        let mut exact_matched = false;

        for i in 0..count {
            let ctrl = match sess_enum.GetSession(i) {
                Ok(c) => c,
                Err(_) => continue,
            };
            let ctrl2: IAudioSessionControl2 = match ctrl.cast() {
                Ok(c2) => c2,
                Err(_) => continue,
            };
            let state = ctrl2.GetState().unwrap_or(windows::Win32::Media::Audio::AudioSessionStateInactive);
            let pid = ctrl2.GetProcessId().unwrap_or(0);
            let proc_name = if pid > 0 {
                try_query_process_name_fast(pid).unwrap_or_default().to_lowercase()
            } else {
                String::new()
            };
            let is_active = state == AudioSessionStateActive;

            if is_active && pid > 0 {
                active_pids.insert(pid);
                if !proc_name.is_empty() {
                    active_names.push(proc_name.clone());
                }
                if VIDEO_PROCESS_KEYWORDS.iter().any(|k| proc_name.contains(k)) {
                    video_active = true;
                }
                if BROWSER_PROCESS_KEYWORDS.iter().any(|k| proc_name.contains(k)) {
                    browser_active = true;
                }
            }

            let is_target_exact = !tgt_stem.is_empty()
                && !proc_name.is_empty()
                && (proc_name.contains(tgt_stem) || tgt_low.contains(&proc_name));
            let is_music_fallback =
                !proc_name.is_empty() && MUSIC_PROCESS_KEYWORDS.iter().any(|k| proc_name.contains(k));

            if is_target_exact || (!exact_matched && is_music_fallback) {
                if let Ok(vol) = ctrl.cast::<ISimpleAudioVolume>() {
                    if is_target_exact {
                        exact_matched = true;
                    }
                    if p_musvol >= 0 {
                        let _ = vol.SetMasterVolume(p_musvol as f32 / 100.0, std::ptr::null());
                    }
                    if p_musmute == 0 || p_musmute == 1 {
                        let _ = vol.SetMute(p_musmute == 1, std::ptr::null());
                    }
                    let v = vol
                        .GetMasterVolume()
                        .map(|f| (f * 100.0).round().clamp(0.0, 100.0) as i32)
                        .unwrap_or(100);
                    let m = vol.GetMute().map(|b| b.as_bool()).unwrap_or(false);
                    best_music_vol = Some((v, m));
                }
            }
        }

        if let Some((mv, mm)) = best_music_vol {
            if p_musvol < 0 {
                self.last_music_volume.store(mv, Ordering::Relaxed);
            }
            if p_musmute < 0 {
                self.last_music_muted.store(mm, Ordering::Relaxed);
            }
        }

        self.local_video_audio_active
            .store(video_active, Ordering::Relaxed);
        self.browser_audio_active
            .store(browser_active, Ordering::Relaxed);
        if let Ok(mut g) = self.active_audio_pids.lock() {
            *g = active_pids;
        }
        if let Ok(mut g) = self.active_audio_names.lock() {
            *g = active_names;
        }
    }
}
