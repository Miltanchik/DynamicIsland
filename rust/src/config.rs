use serde::{Deserialize, Serialize};
use std::fs;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicI64, Ordering};
use std::sync::Mutex;
use std::time::{Duration, SystemTime, UNIX_EPOCH};
use windows::core::{PCWSTR, PWSTR};
use windows::Win32::System::Registry::{
    RegCloseKey, RegDeleteValueW, RegOpenKeyExW, RegQueryValueExW, RegSetValueExW, HKEY,
    HKEY_CURRENT_USER, KEY_READ, KEY_WRITE, REG_SZ,
};

pub const CURRENT_VERSION_STR: &str = "4.0.1";
pub const DEFAULT_GITHUB_REPO: &str = "Miltanchik/DynamicIsland";

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct PinnedAppItem {
    #[serde(default)]
    pub name: String,
    #[serde(default)]
    pub target_path: String,
    #[serde(default = "default_kind_app")]
    pub kind: String,
}

fn default_kind_app() -> String {
    "app".to_string()
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(default)]
pub struct IslandConfigData {
    // Geometry & Layout
    pub monitor_index: i32,
    pub top_margin: i32,
    pub horizontal_offset: i32,
    pub idle_width: i32,
    pub idle_height: i32,
    pub expanded_width: i32,
    pub expanded_height: i32,
    pub ui_scale_percent: i32,
    pub corner_radius: i32,

    // Theme & Background
    pub custom_bg_path: String,
    pub custom_bg_fit_mode: String,
    pub custom_bg_scope: String,
    pub custom_bg_dim_percent: i32,
    pub theme_preset: String,
    pub bg_opacity: i32,
    pub border_glow: i32,
    pub settings_theme_preset: String,
    pub settings_sync_island_accent: bool,
    pub settings_custom_accent_hex: String,
    pub settings_custom_bg_hex: String,

    // Compact Equalizer
    pub eq_style: String,
    pub eq_color_mode: String,
    pub eq_custom_color_hex: String,
    pub eq_bar_count: i32,
    pub eq_sensitivity_pct: i32,
    pub eq_smoothing_pct: i32,
    pub show_compact_cover: bool,

    // Expanded Equalizer
    pub exp_eq_style: String,
    pub exp_eq_color_mode: String,
    pub exp_eq_color1_hex: String,
    pub exp_eq_color2_hex: String,
    pub exp_eq_color3_hex: String,
    pub exp_eq_glow_enabled: bool,
    pub exp_eq_opacity_pct: i32,
    pub exp_eq_bar_count: i32,
    pub exp_eq_thickness_px: i32,
    pub exp_eq_roundness_pct: i32,
    pub exp_eq_height_pct: i32,
    pub exp_eq_smoothing_pct: i32,

    // Behavior, Media & Fullscreen
    pub expand_on_hover: bool,
    pub anim_duration_ms: i32,
    pub spring_overshoot_pct: i32,
    pub collapse_delay_ms: i32,
    pub enable_lctrl_resize: bool,
    pub hide_in_fullscreen: bool,
    pub hide_on_video_playback: bool,
    pub video_autohide_v36_applied: bool,
    pub prefer_music_players: bool,
    pub default_music_player_id: String,
    pub last_used_music_player_id: String,
    pub last_used_music_player_name: String,
    pub last_used_music_player_path: String,

    // Modules, Timers, Updates & Collections
    pub enable_live_activities: bool,
    pub show_clock: bool,
    pub show_battery: bool,
    pub show_dropzone: bool,
    pub show_telemetry: bool,
    pub pomodoro_minutes: i32,
    pub timer_sound_preset: String,
    pub timer_custom_sound_path: String,
    pub autostart: bool,
    pub fullscreen_mode: String,
    pub enable_ghost_mode: bool,
    pub enable_mic_indicator: bool,
    pub enable_screenshot_vault: bool,
    pub enable_download_watchdog: bool,
    pub watchdog_action: String,
    pub download_threshold_mbps: i32,
    pub skipped_version: String,
    pub auto_update_enabled: bool,
    pub github_repo: String,
    pub pinned_apps: Vec<PinnedAppItem>,
    pub liked_tracks: Vec<String>,
}

impl Default for IslandConfigData {
    fn default() -> Self {
        Self {
            monitor_index: 0,
            top_margin: 8,
            horizontal_offset: 0,
            idle_width: 310,
            idle_height: 36,
            expanded_width: 520,
            expanded_height: 224,
            ui_scale_percent: 100,
            corner_radius: 30,

            custom_bg_path: String::new(),
            custom_bg_fit_mode: "1:1 По размеру островка".to_string(),
            custom_bg_scope: "Везде".to_string(),
            custom_bg_dim_percent: 20,
            theme_preset: "Dinasmic Neon".to_string(),
            bg_opacity: 248,
            border_glow: 52,
            settings_theme_preset: "Kinetic Dark".to_string(),
            settings_sync_island_accent: false,
            settings_custom_accent_hex: "#FF5500".to_string(),
            settings_custom_bg_hex: String::new(),

            eq_style: "Столбики".to_string(),
            eq_color_mode: "Градиент темы".to_string(),
            eq_custom_color_hex: "#22D3EE".to_string(),
            eq_bar_count: 6,
            eq_sensitivity_pct: 100,
            eq_smoothing_pct: 55,
            show_compact_cover: true,

            exp_eq_style: "Столбики".to_string(),
            exp_eq_color_mode: "Градиент темы".to_string(),
            exp_eq_color1_hex: "#22D3EE".to_string(),
            exp_eq_color2_hex: "#A855F7".to_string(),
            exp_eq_color3_hex: "#EC4899".to_string(),
            exp_eq_glow_enabled: true,
            exp_eq_opacity_pct: 68,
            exp_eq_bar_count: 28,
            exp_eq_thickness_px: 5,
            exp_eq_roundness_pct: 85,
            exp_eq_height_pct: 100,
            exp_eq_smoothing_pct: 55,

            expand_on_hover: true,
            anim_duration_ms: 330,
            spring_overshoot_pct: 112,
            collapse_delay_ms: 360,
            enable_lctrl_resize: true,
            hide_in_fullscreen: false,
            hide_on_video_playback: true,
            video_autohide_v36_applied: true,
            prefer_music_players: true,
            default_music_player_id: String::new(),
            last_used_music_player_id: String::new(),
            last_used_music_player_name: String::new(),
            last_used_music_player_path: String::new(),

            enable_live_activities: true,
            show_clock: true,
            show_battery: true,
            show_dropzone: true,
            show_telemetry: true,
            pomodoro_minutes: 25,
            timer_sound_preset: "Apple Radar".to_string(),
            timer_custom_sound_path: String::new(),
            autostart: false,
            fullscreen_mode: "Неоновая телеметрия".to_string(),
            enable_ghost_mode: false,
            enable_mic_indicator: false,
            enable_screenshot_vault: true,
            enable_download_watchdog: false,
            watchdog_action: "Сон".to_string(),
            download_threshold_mbps: 2,
            skipped_version: String::new(),
            auto_update_enabled: false,
            github_repo: DEFAULT_GITHUB_REPO.to_string(),
            pinned_apps: Vec::new(),
            liked_tracks: Vec::new(),
        }
    }
}

static PENDING_SAVE: Mutex<Option<IslandConfigData>> = Mutex::new(None);
static PENDING_SAVE_DEADLINE_MS: AtomicI64 = AtomicI64::new(0);

fn now_ms() -> i64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .unwrap_or_default()
        .as_millis() as i64
}

pub fn appdata_dir() -> PathBuf {
    std::env::var_os("APPDATA")
        .map(PathBuf::from)
        .unwrap_or_else(|| PathBuf::from("."))
}

pub fn get_config_path() -> PathBuf {
    appdata_dir().join("DynamicIslandWin").join("config.json")
}

pub fn get_mirror_config_path() -> PathBuf {
    appdata_dir().join("DinamicIsland").join("settings.json")
}

fn default_pinned_apps() -> Vec<PinnedAppItem> {
    vec![
        PinnedAppItem {
            name: "Explorer".to_string(),
            target_path: r"C:\Windows\explorer.exe".to_string(),
            kind: "app".to_string(),
        },
        PinnedAppItem {
            name: "Notepad".to_string(),
            target_path: r"C:\Windows\System32\notepad.exe".to_string(),
            kind: "app".to_string(),
        },
        PinnedAppItem {
            name: "TaskMgr".to_string(),
            target_path: r"C:\Windows\System32\Taskmgr.exe".to_string(),
            kind: "app".to_string(),
        },
    ]
}

pub fn load_config() -> IslandConfigData {
    let path = get_config_path();
    let mut dirty_migration = false;

    let mut cfg = if path.is_file() {
        match fs::read_to_string(&path) {
            Ok(raw) => {
                let clean = raw.trim_start_matches('\u{feff}');
                serde_json::from_str::<IslandConfigData>(clean).unwrap_or_else(|_| {
                    let mut d = IslandConfigData::default();
                    d.pinned_apps = default_pinned_apps();
                    d.autostart = is_autostart_enabled();
                    dirty_migration = true;
                    d
                })
            }
            Err(_) => {
                let mut d = IslandConfigData::default();
                d.pinned_apps = default_pinned_apps();
                d.autostart = is_autostart_enabled();
                d
            }
        }
    } else {
        let mut d = IslandConfigData::default();
        d.pinned_apps = default_pinned_apps();
        d.autostart = is_autostart_enabled();
        d.video_autohide_v36_applied = true;
        save_config_immediate(&d);
        return d;
    };

    // Validation & clamping (1:1 with C# ConfigManager.Load)
    if cfg.idle_width < 160 { cfg.idle_width = 310; }
    if cfg.idle_height < 26 { cfg.idle_height = 36; }
    if cfg.expanded_width < 360 { cfg.expanded_width = 520; }
    if cfg.expanded_height < 160 { cfg.expanded_height = 224; }
    if cfg.ui_scale_percent < 75 || cfg.ui_scale_percent > 160 { cfg.ui_scale_percent = 100; }
    if cfg.corner_radius < 10 { cfg.corner_radius = 30; }
    if cfg.bg_opacity < 120 { cfg.bg_opacity = 248; }
    if cfg.custom_bg_dim_percent < 0 || cfg.custom_bg_dim_percent > 90 { cfg.custom_bg_dim_percent = 20; }
    if cfg.custom_bg_fit_mode.trim().is_empty() { cfg.custom_bg_fit_mode = "1:1 По размеру островка".to_string(); }
    if cfg.custom_bg_scope.trim().is_empty() { cfg.custom_bg_scope = "Везде".to_string(); }
    if cfg.theme_preset.trim().is_empty() { cfg.theme_preset = "Dinasmic Neon".to_string(); }
    if cfg.settings_theme_preset.trim().is_empty() { cfg.settings_theme_preset = "Kinetic Dark".to_string(); }
    if cfg.settings_custom_accent_hex.trim().is_empty() { cfg.settings_custom_accent_hex = "#FF5500".to_string(); }

    // EQ legacy migrations
    match cfg.eq_style.as_str() {
        "5 Полос" => {
            cfg.eq_style = "Столбики".to_string();
            if cfg.eq_bar_count <= 0 { cfg.eq_bar_count = 5; }
            dirty_migration = true;
        }
        "7 Полос" => {
            cfg.eq_style = "Столбики".to_string();
            if cfg.eq_bar_count <= 0 { cfg.eq_bar_count = 7; }
            dirty_migration = true;
        }
        "Off" => {
            cfg.eq_style = "Выкл".to_string();
            dirty_migration = true;
        }
        "" => cfg.eq_style = "Столбики".to_string(),
        _ => {}
    }
    if cfg.exp_eq_style == "Off" {
        cfg.exp_eq_style = "Выкл".to_string();
        dirty_migration = true;
    } else if cfg.exp_eq_style.trim().is_empty() {
        cfg.exp_eq_style = "Столбики".to_string();
    }

    if cfg.eq_color_mode.trim().is_empty() { cfg.eq_color_mode = "Градиент темы".to_string(); }
    if cfg.eq_custom_color_hex.trim().is_empty() { cfg.eq_custom_color_hex = "#22D3EE".to_string(); }
    if cfg.eq_bar_count < 4 || cfg.eq_bar_count > 12 { cfg.eq_bar_count = 6; }
    if cfg.eq_sensitivity_pct < 40 || cfg.eq_sensitivity_pct > 220 { cfg.eq_sensitivity_pct = 100; }
    if cfg.eq_smoothing_pct < 10 || cfg.eq_smoothing_pct > 95 { cfg.eq_smoothing_pct = 55; }

    if cfg.exp_eq_color_mode.trim().is_empty() { cfg.exp_eq_color_mode = "Градиент темы".to_string(); }
    if cfg.exp_eq_color1_hex.trim().is_empty() { cfg.exp_eq_color1_hex = "#22D3EE".to_string(); }
    if cfg.exp_eq_color2_hex.trim().is_empty() { cfg.exp_eq_color2_hex = "#A855F7".to_string(); }
    if cfg.exp_eq_color3_hex.trim().is_empty() { cfg.exp_eq_color3_hex = "#EC4899".to_string(); }
    if cfg.exp_eq_opacity_pct < 15 || cfg.exp_eq_opacity_pct > 100 { cfg.exp_eq_opacity_pct = 68; }
    if cfg.exp_eq_bar_count < 8 || cfg.exp_eq_bar_count > 48 { cfg.exp_eq_bar_count = 28; }
    if cfg.exp_eq_thickness_px < 2 || cfg.exp_eq_thickness_px > 14 { cfg.exp_eq_thickness_px = 5; }
    if cfg.exp_eq_roundness_pct < 0 || cfg.exp_eq_roundness_pct > 100 { cfg.exp_eq_roundness_pct = 85; }
    if cfg.exp_eq_height_pct < 35 || cfg.exp_eq_height_pct > 180 { cfg.exp_eq_height_pct = 100; }
    if cfg.exp_eq_smoothing_pct < 10 || cfg.exp_eq_smoothing_pct > 95 { cfg.exp_eq_smoothing_pct = 55; }

    if cfg.anim_duration_ms < 100 { cfg.anim_duration_ms = 330; }
    if cfg.spring_overshoot_pct < 60 { cfg.spring_overshoot_pct = 112; }
    if cfg.collapse_delay_ms < 100 { cfg.collapse_delay_ms = 360; }
    if cfg.pomodoro_minutes < 1 { cfg.pomodoro_minutes = 25; }
    if cfg.timer_sound_preset.trim().is_empty() { cfg.timer_sound_preset = "Apple Radar".to_string(); }
    if cfg.watchdog_action.trim().is_empty() { cfg.watchdog_action = "Сон".to_string(); }
    if cfg.download_threshold_mbps < 1 { cfg.download_threshold_mbps = 2; }

    if cfg.fullscreen_mode.trim().is_empty() {
        cfg.fullscreen_mode = if cfg.hide_in_fullscreen {
            "Авто-скрытие".to_string()
        } else {
            "Неоновая телеметрия".to_string()
        };
        dirty_migration = true;
    }

    if cfg.github_repo.trim().is_empty()
        || cfg.github_repo.contains("DynamicIslandWin/DynamicIslandWin")
        || !cfg.github_repo.contains('/')
    {
        cfg.github_repo = DEFAULT_GITHUB_REPO.to_string();
        dirty_migration = true;
    }

    if !cfg.video_autohide_v36_applied {
        cfg.hide_on_video_playback = true;
        cfg.video_autohide_v36_applied = true;
        dirty_migration = true;
    }

    let before_likes = cfg.liked_tracks.len();
    cfg.liked_tracks.retain(|s| {
        let low = s.trim().to_lowercase();
        if low.is_empty() || low == "—" || low == " — " {
            return false;
        }
        if low.starts_with("яндекс музыка —")
            || low.starts_with("yandex music —")
            || low.starts_with("spotify —")
            || low.starts_with("не воспроизводится")
        {
            return false;
        }
        if low.ends_with("— воспроизведение")
            || low.ends_with("— на паузе")
            || low.ends_with("— автостарт воспроизведения")
        {
            return false;
        }
        true
    });
    if cfg.liked_tracks.len() != before_likes {
        dirty_migration = true;
    }

    if dirty_migration {
        save_config_immediate(&cfg);
    }

    cfg
}

fn write_json_file(path: &Path, json: &str) {
    if let Some(parent) = path.parent() {
        let _ = fs::create_dir_all(parent);
    }
    let _ = fs::write(path, json.as_bytes());
}

pub fn save_config_immediate(cfg: &IslandConfigData) {
    if let Ok(json) = serde_json::to_string_pretty(cfg) {
        write_json_file(&get_config_path(), &json);
        write_json_file(&get_mirror_config_path(), &json);
    }
}

pub fn save_config_debounced(cfg: &IslandConfigData) {
    let deadline = now_ms() + 220;
    {
        if let Ok(mut guard) = PENDING_SAVE.lock() {
            *guard = Some(cfg.clone());
        }
    }
    let prev = PENDING_SAVE_DEADLINE_MS.swap(deadline, Ordering::SeqCst);
    if prev == 0 {
        std::thread::spawn(|| loop {
            std::thread::sleep(Duration::from_millis(80));
            let dl = PENDING_SAVE_DEADLINE_MS.load(Ordering::SeqCst);
            if dl == 0 {
                break;
            }
            if now_ms() >= dl {
                let to_write = PENDING_SAVE.lock().ok().and_then(|mut g| g.take());
                PENDING_SAVE_DEADLINE_MS.store(0, Ordering::SeqCst);
                if let Some(c) = to_write {
                    save_config_immediate(&c);
                }
                break;
            }
        });
    }
}

pub fn flush_pending_save() {
    let to_write = PENDING_SAVE.lock().ok().and_then(|mut g| g.take());
    PENDING_SAVE_DEADLINE_MS.store(0, Ordering::SeqCst);
    if let Some(c) = to_write {
        save_config_immediate(&c);
    }
}

fn wide_null(s: &str) -> Vec<u16> {
    s.encode_utf16().chain(std::iter::once(0)).collect()
}

pub fn is_autostart_enabled() -> bool {
    unsafe {
        let subkey = wide_null(r"Software\Microsoft\Windows\CurrentVersion\Run");
        let val_name = wide_null("DynamicIslandWin");
        let mut hkey = HKEY::default();
        if RegOpenKeyExW(
            HKEY_CURRENT_USER,
            PCWSTR(subkey.as_ptr()),
            0,
            KEY_READ,
            &mut hkey,
        )
        .is_ok()
        {
            let mut size: u32 = 0;
            let res = RegQueryValueExW(
                hkey,
                PCWSTR(val_name.as_ptr()),
                None,
                None,
                None,
                Some(&mut size),
            );
            let _ = RegCloseKey(hkey);
            return res.is_ok() && size > 2;
        }
        false
    }
}

pub fn set_autostart_enabled(enable: bool) {
    unsafe {
        let subkey = wide_null(r"Software\Microsoft\Windows\CurrentVersion\Run");
        let val_name = wide_null("DynamicIslandWin");
        let mut hkey = HKEY::default();
        if RegOpenKeyExW(
            HKEY_CURRENT_USER,
            PCWSTR(subkey.as_ptr()),
            0,
            KEY_WRITE,
            &mut hkey,
        )
        .is_ok()
        {
            if enable {
                if let Ok(exe) = std::env::current_exe() {
                    let quoted = format!("\"{}\"", exe.to_string_lossy());
                    let w = wide_null(&quoted);
                    let bytes = std::slice::from_raw_parts(w.as_ptr() as *const u8, w.len() * 2);
                    let _ = RegSetValueExW(
                        hkey,
                        PCWSTR(val_name.as_ptr()),
                        0,
                        REG_SZ,
                        Some(bytes),
                    );
                }
            } else {
                let _ = RegDeleteValueW(hkey, PCWSTR(val_name.as_ptr()));
            }
            let _ = RegCloseKey(hkey);
        }
    }
}

#[allow(dead_code)]
pub fn _suppress_unused_pwstr(_: PWSTR) {}
