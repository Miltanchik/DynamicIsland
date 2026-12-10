use crate::audio::CoreAudioBridge;
use crate::background::CustomBackgroundEngine;
use crate::config::{
    flush_pending_save, load_config, save_config_debounced, IslandConfigData, PinnedAppItem,
    CURRENT_VERSION_STR,
};
use crate::favorites::PlayerFavoriteEngine;
use crate::gfx::{D2DContext, FontWeight, LayeredSurface, RectF, TextAlign};
use crate::media::{MediaSessionSnapshot, MultiPlayerMediaController, TransportCmd};
use crate::players::{
    activate_player_window_async, discover_players, launch_or_open_player_normal_async,
    launch_player_and_auto_play_async, DiscoveredMusicPlayer,
};
use crate::sensors::{
    is_foreground_fullscreen_game, is_transient_shell_foreground, is_universal_video_playing,
};
use crate::sound::play_timer_sound;
use crate::telemetry::MicroTelemetryService;
use crate::theme::{resolve_island_theme_accents, Rgba};
use crate::ui_menu::{is_recent_menu_interaction, show_context_menu, MenuBuilder};
use crate::ui_settings::show_settings_window;
use crate::ui_update::show_update_dialog;
use crate::updater::{UpdateCheckState, UpdateManager};
use crate::vault::ScreenshotVaultManager;
use crate::watchdog::DownloadWatchdogService;
use crate::win32::{
    assert_topmost_no_activate, enforce_game_mode_passive_styles, get_monitor_for_index,
    is_alt_tab_held, is_lctrl_pressed, is_modifier_held_for_ghost_exit, query_battery,
    set_click_through, set_high_res_timer, shell_open, to_wide,
};
use std::collections::HashSet;
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering};
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant};
use windows::core::PCWSTR;
use windows::Win32::Foundation::{HWND, LPARAM, LRESULT, POINT, RECT, WPARAM};
use windows::Win32::System::LibraryLoader::GetModuleHandleW;
use windows::Win32::System::SystemInformation::GetLocalTime;
use windows::Win32::UI::Input::KeyboardAndMouse::{
    RegisterHotKey, UnregisterHotKey, MOD_ALT, VK_ESCAPE, VK_SPACE,
};
use windows::Win32::UI::Shell::{
    Shell_NotifyIconW, NIF_ICON, NIF_MESSAGE, NIF_TIP, NIM_ADD, NIM_DELETE, NOTIFYICONDATAW,
};
use windows::Win32::UI::WindowsAndMessaging::{
    CreateWindowExW, DefWindowProcW, DispatchMessageW, GetCursorPos, GetMessageW,
    GetWindowLongPtrW, KillTimer, LoadCursorW, LoadIconW, PostMessageW, PostQuitMessage,
    RegisterClassW, SetTimer, SetWindowLongPtrW, ShowWindow, TranslateMessage, CS_HREDRAW,
    CS_VREDRAW, GWLP_USERDATA, HWND_TOPMOST, IDC_ARROW, IDI_APPLICATION, MA_NOACTIVATE, MSG,
    SWP_NOACTIVATE, SW_SHOWNOACTIVATE, WINDOWPOS, WM_APP, WM_CHAR, WM_DESTROY, WM_DISPLAYCHANGE,
    WM_DPICHANGED, WM_HOTKEY, WM_KEYDOWN, WM_LBUTTONDOWN, WM_LBUTTONUP, WM_MBUTTONDOWN,
    WM_MOUSEACTIVATE, WM_MOUSEMOVE, WM_MOUSEWHEEL, WM_RBUTTONDOWN, WM_RBUTTONUP, WM_TIMER,
    WM_WINDOWPOSCHANGING, WNDCLASSW, WS_EX_LAYERED, WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW,
    WS_EX_TOPMOST, WS_POPUP,
};

const CANVAS_W: i32 = 1280;
const CANVAS_H: i32 = 720;
const WM_TRAY_ICON: u32 = WM_APP + 101;
const WM_WAKE_REDRAW: u32 = WM_APP + 102;
const HOTKEY_ALT_SPACE: i32 = 0x4449;
const TIMER_FRAME: usize = 1;
const TIMER_POLL_BG: usize = 2;
const TIMER_COLLAPSE: usize = 3;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum IslandMode {
    Idle,
    LiveActivity,
    Expanded,
}

struct SharedPollState {
    players: Vec<MediaSessionSnapshot>,
    current: MediaSessionSnapshot,
    current_idx: usize,
    is_fullscreen_game: bool,
    is_video_playing: bool,
    dirty: bool,
}

struct IslandAppState {
    hwnd: HWND,
    win_x: i32,
    win_y: i32,
    monitor_frame_ms: u32,
    high_res_timer: bool,
    current_timer_ms: u32,

    cfg: Arc<Mutex<IslandConfigData>>,
    audio: Arc<CoreAudioBridge>,
    media: Arc<MultiPlayerMediaController>,
    favs: Arc<PlayerFavoriteEngine>,
    telemetry: Arc<MicroTelemetryService>,
    vault: Arc<ScreenshotVaultManager>,
    updater: Arc<UpdateManager>,
    watchdog: DownloadWatchdogService,
    bg_engine: CustomBackgroundEngine,

    poll_state: Arc<Mutex<SharedPollState>>,
    stop_flag: Arc<AtomicBool>,
    like_gen: Arc<AtomicU64>,
    liked_set: Arc<Mutex<HashSet<String>>>,

    // Animation & UI state
    mode: IslandMode,
    expanded_page: usize,
    cur_w: f32,
    cur_h: f32,
    cur_prog: f32,
    start_w: f32,
    start_h: f32,
    start_prog: f32,
    target_w: f32,
    target_h: f32,
    target_prog: f32,
    is_animating: bool,
    anim_expanding: bool,
    anim_start: Instant,
    anim_dur_ms: f32,
    last_frame_t: Instant,

    is_hovered: bool,
    ghost_mode_active: bool,
    ghost_opacity: f32,
    autohide_factor: f32,
    ghost_unlocked: bool,
    center_hover_start: Option<Instant>,
    was_fullscreen_game: bool,
    lctrl_held: bool,
    resizing_lctrl: bool,
    resize_start_pt: POINT,
    resize_start_w: i32,
    resize_start_h: i32,

    live_banner_text: String,
    live_banner_until: Option<Instant>,

    // Equalizer state
    eq_bars: [f32; 12],
    exp_eq_bars: [f32; 48],
    eq_phase: f32,

    // Pomodoro timer
    pomo_running: bool,
    pomo_remaining_sec: i32,
    pomo_last_tick: Instant,

    // Dock & Dropzone
    dock_scroll: usize,
    hovered_dock_idx: Option<usize>,
    dropzone_files: Vec<String>,

    // Sliders & inline numeric volume edit
    dragging_master_vol: bool,
    dragging_music_vol: bool,
    dragging_seek: bool,
    vol_edit_target: Option<(bool, String)>, // (is_music, digits)

    // Interactive hitboxes (computed per frame)
    rc_open_player_btn: RectF,
    rc_player_badge: RectF,
    rc_song_zone: RectF,
    rc_like_btn: RectF,
    rc_prev_btn: RectF,
    rc_play_btn: RectF,
    rc_next_btn: RectF,
    rc_seek_bar: RectF,
    rc_master_vol_bar: RectF,
    rc_master_vol_pct: RectF,
    rc_master_mute_icon: RectF,
    rc_music_vol_bar: RectF,
    rc_music_vol_pct: RectF,
    rc_music_mute_icon: RectF,
    rc_pomo_btn: RectF,
    rc_settings_btn: RectF,
    rc_page_left: RectF,
    rc_page_right: RectF,
    rc_vault_pill: RectF,
    rc_watchdog_pill: RectF,
    rc_dock_prev: RectF,
    rc_dock_next: RectF,
    rc_dock_add: RectF,
    rc_dock_tiles: Vec<(RectF, usize)>,
    rc_vault_clear: RectF,
    rc_vault_del_sel: RectF,
    rc_watchdog_toggle: RectF,
    rc_watchdog_action: RectF,
    rc_update_btn: RectF,

    // Last rendered state for dirty tracking
    last_render_dirty: bool,
    last_topmost_t: Instant,
    last_watchdog_t: Instant,
    startup_update_checked: bool,

    surface: LayeredSurface,
    ctx: D2DContext,
}

fn evaluate_damped_spring(t: f32, expanding: bool, overshoot_pct: i32) -> f32 {
    let t = t.clamp(0.0, 1.0);
    if t >= 1.0 {
        return 1.0;
    }
    let (zeta, omega0) = if expanding {
        let z = (1.30 - (overshoot_pct as f32) / 190.0).clamp(0.52, 0.94);
        (z, 11.4f32)
    } else {
        (0.94f32, 10.4f32)
    };
    let omega_d = omega0 * (1.0 - zeta * zeta).max(0.01).sqrt();
    let decay = (-zeta * omega0 * t).exp();
    let val = 1.0 - decay * ((omega_d * t).cos() + (zeta * omega0 / omega_d) * (omega_d * t).sin());
    val.clamp(0.0, 1.15)
}

fn damp(cur: f32, target: f32, lambda: f32, dt: f32) -> f32 {
    cur + (target - cur) * (1.0 - (-lambda * dt).exp())
}

fn format_mmss(sec: f64) -> String {
    let s = sec.max(0.0).round() as i64;
    format!("{}:{:02}", s / 60, s % 60)
}

pub fn run_island_app() {
    let cfg_data = load_config();
    let cfg = Arc::new(Mutex::new(cfg_data.clone()));
    let liked_set = Arc::new(Mutex::new(
        cfg_data
            .liked_tracks
            .iter()
            .map(|s| s.to_lowercase())
            .collect::<HashSet<String>>(),
    ));

    let Ok(ctx) = D2DContext::new() else { return };
    let Ok(surface) = LayeredSurface::new(&ctx, CANVAS_W, CANVAS_H) else {
        return;
    };

    let mon = get_monitor_for_index(cfg_data.monitor_index);
    let mon_w = mon.bounds.right - mon.bounds.left;
    let win_x = mon.bounds.left + (mon_w - CANVAS_W) / 2 + cfg_data.horizontal_offset;
    let win_y = mon.bounds.top - 14;
    let mon_frame_ms = (1000 / mon.refresh_hz.max(60)).clamp(4, 16);

    let cls = to_wide("DynamicIslandRustOverlay");
    let hwnd = unsafe {
        let hinst = GetModuleHandleW(None).unwrap_or_default();
        let wc = WNDCLASSW {
            style: CS_HREDRAW | CS_VREDRAW,
            lpfnWndProc: Some(island_wnd_proc),
            hInstance: hinst.into(),
            hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(),
            lpszClassName: PCWSTR(cls.as_ptr()),
            ..Default::default()
        };
        let _ = RegisterClassW(&wc);
        CreateWindowExW(
            WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE,
            PCWSTR(cls.as_ptr()),
            PCWSTR::null(),
            WS_POPUP,
            win_x,
            win_y,
            CANVAS_W,
            CANVAS_H,
            HWND::default(),
            None,
            hinst,
            None,
        )
        .unwrap_or_default()
    };
    if hwnd.0.is_null() {
        return;
    }

    let audio = CoreAudioBridge::start();
    let media = MultiPlayerMediaController::start();
    let telemetry = MicroTelemetryService::start();
    let vault = ScreenshotVaultManager::new();
    let updater = UpdateManager::new();

    let hwnd_raw = hwnd.0 as isize;
    let liked_for_fav = Arc::clone(&liked_set);
    let cfg_for_fav = Arc::clone(&cfg);
    let favs = PlayerFavoriteEngine::start(move |res| {
        if !res.track_key.is_empty() {
            if let Ok(mut ls) = liked_for_fav.lock() {
                if res.is_liked {
                    ls.insert(res.track_key.clone());
                } else {
                    ls.remove(&res.track_key);
                }
            }
            if let Ok(mut c) = cfg_for_fav.lock() {
                c.liked_tracks.retain(|k| !k.eq_ignore_ascii_case(&res.track_key));
                if res.is_liked {
                    c.liked_tracks.push(res.track_key.clone());
                }
                save_config_debounced(&c);
            }
        }
        unsafe {
            let _ = PostMessageW(
                HWND(hwnd_raw as *mut std::ffi::c_void),
                WM_WAKE_REDRAW,
                WPARAM(0),
                LPARAM(0),
            );
        }
    });
    favs.set_island_hwnd(hwnd);

    let poll_state = Arc::new(Mutex::new(SharedPollState {
        players: Vec::new(),
        current: MediaSessionSnapshot::default(),
        current_idx: 0,
        is_fullscreen_game: false,
        is_video_playing: false,
        dirty: true,
    }));
    let stop_flag = Arc::new(AtomicBool::new(false));
    let like_gen = Arc::new(AtomicU64::new(1));

    // Spawn background polling thread (SMTC + fullscreen game + video + vault scan)
    {
        let ps = Arc::clone(&poll_state);
        let sf = Arc::clone(&stop_flag);
        let m = Arc::clone(&media);
        let a = Arc::clone(&audio);
        let c = Arc::clone(&cfg);
        let v = Arc::clone(&vault);
        let f = Arc::clone(&favs);
        let lg = Arc::clone(&like_gen);
        std::thread::Builder::new()
            .name("DynamicIslandBgPoll".to_string())
            .spawn(move || {
                let mut last_sig = String::new();
                let mut last_fs_true = Instant::now() - Duration::from_secs(10);
                let mut prev_fs = false;
                let mut tick = 0u64;
                while !sf.load(Ordering::Relaxed) {
                    let (prefer_music, hide_vid, enable_vault) = {
                        let g = c.lock().unwrap();
                        (
                            g.prefer_music_players,
                            g.hide_on_video_playback,
                            g.enable_screenshot_vault,
                        )
                    };
                    let our_h = HWND(hwnd_raw as *mut std::ffi::c_void);
                    let (fs_raw, def_non_game) = is_foreground_fullscreen_game(our_h);
                    let fs_now = if fs_raw {
                        last_fs_true = Instant::now();
                        true
                    } else if prev_fs
                        && (is_alt_tab_held()
                            || is_transient_shell_foreground()
                            || (!def_non_game && last_fs_true.elapsed() < Duration::from_millis(450)))
                    {
                        true
                    } else {
                        false
                    };
                    prev_fs = fs_now;

                    let (players, active, active_idx) = m.query_all_players(prefer_music);
                    a.set_active_music_target(&active.app_id);

                    let vid_now = if hide_vid && !fs_now {
                        is_universal_video_playing(our_h, &a, &m)
                    } else {
                        false
                    };

                    let sig = format!("{}::{}::{}", active.app_id, active.title, active.artist);
                    if sig != last_sig {
                        last_sig = sig;
                        if active.has_live_session && !fs_now {
                            let gen = lg.fetch_add(1, Ordering::SeqCst) + 1;
                            f.notify_latest_generation(gen);
                            f.request_sync_async(active.clone(), gen);
                        }
                    }

                    if enable_vault && tick % 4 == 0 {
                        v.scan_screenshots_folder();
                    }

                    {
                        let mut g = ps.lock().unwrap();
                        g.players = players;
                        g.current = active;
                        g.current_idx = active_idx;
                        g.is_fullscreen_game = fs_now;
                        g.is_video_playing = vid_now;
                        g.dirty = true;
                    }
                    unsafe {
                        let _ = PostMessageW(our_h, WM_WAKE_REDRAW, WPARAM(0), LPARAM(0));
                    }

                    tick = tick.wrapping_add(1);
                    std::thread::sleep(Duration::from_millis(if fs_now { 900 } else { 450 }));
                }
            })
            .ok();
    }

    let idle_w = cfg_data.idle_width as f32;
    let idle_h = cfg_data.idle_height as f32;
    let pomo_sec = cfg_data.pomodoro_minutes * 60;

    let st = Box::new(IslandAppState {
        hwnd,
        win_x,
        win_y,
        monitor_frame_ms: mon_frame_ms,
        high_res_timer: false,
        current_timer_ms: 260,
        cfg,
        audio,
        media,
        favs,
        telemetry,
        vault,
        updater,
        watchdog: DownloadWatchdogService::default(),
        bg_engine: CustomBackgroundEngine::default(),
        poll_state,
        stop_flag,
        like_gen,
        liked_set,
        mode: IslandMode::Idle,
        expanded_page: 0,
        cur_w: idle_w,
        cur_h: idle_h,
        cur_prog: 0.0,
        start_w: idle_w,
        start_h: idle_h,
        start_prog: 0.0,
        target_w: idle_w,
        target_h: idle_h,
        target_prog: 0.0,
        is_animating: false,
        anim_expanding: false,
        anim_start: Instant::now(),
        anim_dur_ms: cfg_data.anim_duration_ms as f32,
        last_frame_t: Instant::now(),
        is_hovered: false,
        ghost_mode_active: false,
        ghost_opacity: 1.0,
        autohide_factor: 1.0,
        ghost_unlocked: false,
        center_hover_start: None,
        was_fullscreen_game: false,
        lctrl_held: false,
        resizing_lctrl: false,
        resize_start_pt: POINT { x: 0, y: 0 },
        resize_start_w: cfg_data.idle_width,
        resize_start_h: cfg_data.idle_height,
        live_banner_text: String::new(),
        live_banner_until: None,
        eq_bars: [0.12; 12],
        exp_eq_bars: [0.08; 48],
        eq_phase: 0.0,
        pomo_running: false,
        pomo_remaining_sec: pomo_sec,
        pomo_last_tick: Instant::now(),
        dock_scroll: 0,
        hovered_dock_idx: None,
        dropzone_files: Vec::new(),
        dragging_master_vol: false,
        dragging_music_vol: false,
        dragging_seek: false,
        vol_edit_target: None,
        rc_open_player_btn: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_player_badge: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_song_zone: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_like_btn: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_prev_btn: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_play_btn: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_next_btn: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_seek_bar: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_master_vol_bar: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_master_vol_pct: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_master_mute_icon: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_music_vol_bar: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_music_vol_pct: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_music_mute_icon: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_pomo_btn: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_settings_btn: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_page_left: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_page_right: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_vault_pill: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_watchdog_pill: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_dock_prev: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_dock_next: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_dock_add: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_dock_tiles: Vec::new(),
        rc_vault_clear: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_vault_del_sel: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_watchdog_toggle: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_watchdog_action: RectF::new(0.0, 0.0, 0.0, 0.0),
        rc_update_btn: RectF::new(0.0, 0.0, 0.0, 0.0),
        last_render_dirty: true,
        last_topmost_t: Instant::now(),
        last_watchdog_t: Instant::now(),
        startup_update_checked: false,
        surface,
        ctx,
    });

    unsafe {
        let ptr = Box::into_raw(st);
        SetWindowLongPtrW(hwnd, GWLP_USERDATA, ptr as isize);
        add_tray_icon(hwnd);
        let _ = RegisterHotKey(hwnd, HOTKEY_ALT_SPACE, MOD_ALT, VK_SPACE.0 as u32);
        render_island(&mut *ptr);
        let _ = ShowWindow(hwnd, SW_SHOWNOACTIVATE);
        assert_topmost_no_activate(hwnd);
        SetTimer(hwnd, TIMER_FRAME, 32, None);
        SetTimer(hwnd, TIMER_POLL_BG, 1000, None);

        let mut msg = MSG::default();
        while GetMessageW(&mut msg, HWND::default(), 0, 0).as_bool() {
            let _ = TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }

        let _ = UnregisterHotKey(hwnd, HOTKEY_ALT_SPACE);
        remove_tray_icon(hwnd);
        flush_pending_save();
    }
}

fn add_tray_icon(hwnd: HWND) {
    unsafe {
        let mut nid = NOTIFYICONDATAW {
            cbSize: std::mem::size_of::<NOTIFYICONDATAW>() as u32,
            hWnd: hwnd,
            uID: 1,
            uFlags: NIF_ICON | NIF_MESSAGE | NIF_TIP,
            uCallbackMessage: WM_TRAY_ICON,
            hIcon: LoadIconW(None, IDI_APPLICATION).unwrap_or_default(),
            ..Default::default()
        };
        let tip = to_wide("Dynamic Island for Windows v4.0.0 (Rust)");
        let len = tip.len().min(nid.szTip.len());
        nid.szTip[..len].copy_from_slice(&tip[..len]);
        let _ = Shell_NotifyIconW(NIM_ADD, &nid);
    }
}

fn remove_tray_icon(hwnd: HWND) {
    unsafe {
        let nid = NOTIFYICONDATAW {
            cbSize: std::mem::size_of::<NOTIFYICONDATAW>() as u32,
            hWnd: hwnd,
            uID: 1,
            ..Default::default()
        };
        let _ = Shell_NotifyIconW(NIM_DELETE, &nid);
    }
}

impl IslandAppState {
    fn ui_scale(&self, cfg: &IslandConfigData) -> f32 {
        (cfg.ui_scale_percent as f32 / 100.0).clamp(0.75, 1.60)
    }

    fn is_neon_game_mode(&self, cfg: &IslandConfigData, is_fs: bool) -> bool {
        is_fs
            && self.mode == IslandMode::Idle
            && !self.is_animating
            && cfg.fullscreen_mode == "Неоновая телеметрия"
            && !cfg.hide_in_fullscreen
    }

    fn current_pill_rect(&self, cfg: &IslandConfigData, is_fs: bool) -> RectF {
        let mut w = self.cur_w;
        let mut h = self.cur_h;
        let mut top = 14.0 + cfg.top_margin as f32;

        if self.is_neon_game_mode(cfg, is_fs) {
            w = w.max(368.0);
            h = 24.0;
            top = top.min(18.0);
        }
        let lift = -42.0 * (1.0 - self.autohide_factor) - 5.0 * (1.0 - self.ghost_opacity);
        RectF::new((CANVAS_W as f32 - w) * 0.5, top + lift, w, h)
    }

    fn start_transition(&mut self, cfg: &IslandConfigData, mode: IslandMode) {
        let s = self.ui_scale(cfg);
        let (tw, th, tp, expanding) = match mode {
            IslandMode::Idle => (
                (cfg.idle_width as f32).max(236.0 * s),
                (cfg.idle_height as f32).max(33.0 * s),
                0.0,
                false,
            ),
            IslandMode::LiveActivity => (
                (cfg.idle_width as f32 + 100.0).max(340.0 * s),
                (cfg.idle_height as f32 + 10.0).max(46.0 * s),
                0.25,
                true,
            ),
            IslandMode::Expanded => {
                let has_row4 = cfg.show_dropzone || cfg.show_telemetry;
                let min_h = if has_row4 { 206.0 * s } else { 176.0 * s };
                (
                    (cfg.expanded_width as f32).max(450.0 * s),
                    (cfg.expanded_height as f32).max(min_h),
                    1.0,
                    true,
                )
            }
        };
        self.mode = mode;
        self.start_w = self.cur_w;
        self.start_h = self.cur_h;
        self.start_prog = self.cur_prog;
        self.target_w = tw;
        self.target_h = th;
        self.target_prog = tp;
        self.anim_expanding = expanding;
        self.anim_dur_ms = if expanding {
            cfg.anim_duration_ms.max(120) as f32
        } else {
            (cfg.anim_duration_ms as f32 * 0.80).max(130.0)
        };
        self.anim_start = Instant::now();
        self.is_animating = true;
        self.last_render_dirty = true;
    }

    fn expand(&mut self) {
        let cfg = self.cfg.lock().unwrap().clone();
        if self.mode != IslandMode::Expanded {
            self.start_transition(&cfg, IslandMode::Expanded);
        }
    }

    fn collapse_to_idle(&mut self) {
        if self.is_hovered || self.lctrl_held || self.resizing_lctrl || is_recent_menu_interaction(180) {
            return;
        }
        let cfg = self.cfg.lock().unwrap().clone();
        if self.mode != IslandMode::Idle {
            self.vol_edit_target = None;
            self.start_transition(&cfg, IslandMode::Idle);
        }
    }

    fn reposition_to_monitor(&mut self) {
        let cfg = self.cfg.lock().unwrap().clone();
        let mon = get_monitor_for_index(cfg.monitor_index);
        let mon_w = mon.bounds.right - mon.bounds.left;
        self.win_x = mon.bounds.left + (mon_w - CANVAS_W) / 2 + cfg.horizontal_offset;
        self.win_y = mon.bounds.top - 14;
        self.monitor_frame_ms = (1000 / mon.refresh_hz.max(60)).clamp(4, 16);
        if !self.is_animating {
            let s = self.ui_scale(&cfg);
            if self.mode == IslandMode::Idle {
                self.cur_w = (cfg.idle_width as f32).max(236.0 * s);
                self.cur_h = (cfg.idle_height as f32).max(33.0 * s);
            } else if self.mode == IslandMode::Expanded {
                self.cur_w = (cfg.expanded_width as f32).max(450.0 * s);
                self.cur_h = (cfg.expanded_height as f32).max(206.0 * s);
            }
        }
        self.last_render_dirty = true;
    }

    fn open_settings(&self) {
        let hwnd_raw = self.hwnd.0 as isize;
        show_settings_window(
            Arc::clone(&self.cfg),
            Arc::clone(&self.updater),
            Arc::new(move || unsafe {
                let _ = PostMessageW(
                    HWND(hwnd_raw as *mut std::ffi::c_void),
                    WM_WAKE_REDRAW,
                    WPARAM(1),
                    LPARAM(0),
                );
            }),
        );
    }

    fn open_update_dialog(&self, manual_check: bool) {
        if manual_check {
            let c = self.cfg.lock().unwrap().clone();
            self.updater.check_for_updates_async(c, true, || {});
        }
        show_update_dialog(Arc::clone(&self.updater), Arc::clone(&self.cfg));
    }

    fn show_discovered_players_menu(&self, cmd: &'static str, pt: POINT) {
        let cfg_snap = self.cfg.lock().unwrap().clone();
        let discovered = discover_players(&cfg_snap);
        let has_live = self.poll_state.lock().unwrap().current.has_live_session;

        let mut mb = MenuBuilder::new();
        mb.header(if has_live {
            "Открыть другой плеер"
        } else {
            "Нет активной сессии — открыть плеер"
        });
        mb.separator();

        let mut added_local = false;
        let mut added_web_sep = false;
        for dp in &discovered {
            if dp.is_web_fallback && added_local && !added_web_sep {
                added_web_sep = true;
                mb.separator();
            }
            if !dp.is_web_fallback {
                added_local = true;
            }
            let title = if dp.is_last_used {
                format!("{}  ·  недавний", dp.display_name)
            } else {
                dp.display_name.clone()
            };
            let glyph = if dp.is_last_used {
                "star"
            } else if dp.is_web_fallback {
                "web"
            } else {
                "note"
            };
            let cap = dp.clone();
            let cfg_c = Arc::clone(&self.cfg);
            let media_c = Arc::clone(&self.media);
            let audio_c = Arc::clone(&self.audio);
            let hwnd_raw = self.hwnd.0 as isize;
            mb.item(title, Some(glyph), false, dp.is_last_used, false, move || {
                launch_player_action(cap, cmd, cfg_c, media_c, audio_c, hwnd_raw);
            });
        }

        mb.separator();
        let mut sub = MenuBuilder::new();
        let cur_def = cfg_snap.default_music_player_id.clone();
        let cfg_clear = Arc::clone(&self.cfg);
        sub.item(
            "Всегда показывать это меню",
            None,
            cur_def.is_empty(),
            false,
            false,
            move || {
                if let Ok(mut c) = cfg_clear.lock() {
                    c.default_music_player_id.clear();
                    save_config_debounced(&c);
                }
            },
        );
        sub.separator();
        for dp2 in discovered {
            let is_sel = cur_def.eq_ignore_ascii_case(&dp2.id);
            let label = format!("{} (запустить сейчас)", dp2.display_name);
            let cfg_c = Arc::clone(&self.cfg);
            let media_c = Arc::clone(&self.media);
            let audio_c = Arc::clone(&self.audio);
            let hwnd_raw = self.hwnd.0 as isize;
            sub.item(label, None, is_sel, false, false, move || {
                if let Ok(mut c) = cfg_c.lock() {
                    c.default_music_player_id = dp2.id.clone();
                    save_config_debounced(&c);
                }
                launch_player_action(dp2, cmd, cfg_c, media_c, audio_c, hwnd_raw);
            });
        }
        mb.submenu("Запускать по умолчанию без вопроса", Some("gear"), sub);
        show_context_menu(mb, pt);
    }

    fn show_player_selection_menu(&self, pt: POINT) {
        let (players, cur) = {
            let g = self.poll_state.lock().unwrap();
            (g.players.clone(), g.current.clone())
        };
        if players.is_empty() || !cur.has_live_session {
            self.show_discovered_players_menu("open", pt);
            return;
        }
        let mut mb = MenuBuilder::new();
        let cur_clone = cur.clone();
        mb.item(
            format!("Открыть окно текущего плеера ({})", cur.display_app_name),
            Some("open"),
            false,
            false,
            false,
            move || activate_player_window_async(cur_clone),
        );
        mb.separator();
        mb.header("Активные плееры");
        for p in players {
            let is_cur = p.app_id.eq_ignore_ascii_case(&cur.app_id);
            let label = format!("{} — {}", p.display_app_name, p.title);
            let glyph = if p.is_playing { "play" } else { "pause" };
            let app_id = p.app_id.clone();
            let media_c = Arc::clone(&self.media);
            let hwnd_raw = self.hwnd.0 as isize;
            mb.item(label, Some(glyph), is_cur, is_cur, false, move || {
                media_c.select_player_by_app_id(&app_id);
                unsafe {
                    let _ = PostMessageW(
                        HWND(hwnd_raw as *mut std::ffi::c_void),
                        WM_WAKE_REDRAW,
                        WPARAM(0),
                        LPARAM(0),
                    );
                }
            });
        }
        mb.separator();
        let hwnd_raw = self.hwnd.0 as isize;
        let cfg_c = Arc::clone(&self.cfg);
        let media_c = Arc::clone(&self.media);
        let audio_c = Arc::clone(&self.audio);
        let has_live = cur.has_live_session;
        mb.item("Запустить другой плеер...", Some("plus"), false, false, false, move || {
            let c = cfg_c.lock().unwrap().clone();
            let list = discover_players(&c);
            let mut m2 = MenuBuilder::new();
            m2.header(if has_live {
                "Открыть другой плеер"
            } else {
                "Нет активной сессии — открыть плеер"
            });
            m2.separator();
            for dp in list {
                let cap = dp.clone();
                let cc = Arc::clone(&cfg_c);
                let mc = Arc::clone(&media_c);
                let ac = Arc::clone(&audio_c);
                m2.item(
                    dp.display_name,
                    Some(if dp.is_web_fallback { "web" } else { "note" }),
                    false,
                    dp.is_last_used,
                    false,
                    move || launch_player_action(cap, "open", cc, mc, ac, hwnd_raw),
                );
            }
            show_context_menu(m2, pt);
        });
        show_context_menu(mb, pt);
    }

    fn show_tray_menu(&self, pt: POINT) {
        let mut mb = MenuBuilder::new();
        let hwnd_raw = self.hwnd.0 as isize;
        let cfg_c = Arc::clone(&self.cfg);
        let upd_c = Arc::clone(&self.updater);
        mb.item("Раскрыть островок", Some("open"), false, true, false, move || unsafe {
            let _ = PostMessageW(
                HWND(hwnd_raw as *mut std::ffi::c_void),
                WM_HOTKEY,
                WPARAM(HOTKEY_ALT_SPACE as usize),
                LPARAM(0),
            );
        });
        let cfg_s = Arc::clone(&self.cfg);
        let upd_s = Arc::clone(&self.updater);
        mb.item("Пульт настроек...", Some("gear"), false, false, false, move || {
            show_settings_window(
                Arc::clone(&cfg_s),
                Arc::clone(&upd_s),
                Arc::new(move || unsafe {
                    let _ = PostMessageW(
                        HWND(hwnd_raw as *mut std::ffi::c_void),
                        WM_WAKE_REDRAW,
                        WPARAM(1),
                        LPARAM(0),
                    );
                }),
            );
        });
        mb.item("Обновить программу...", Some("refresh"), false, false, false, move || {
            let c = cfg_c.lock().unwrap().clone();
            upd_c.check_for_updates_async(c, true, || {});
            show_update_dialog(Arc::clone(&upd_c), Arc::clone(&cfg_c));
        });
        let cfg_r = Arc::clone(&self.cfg);
        mb.item("Сбросить позицию по центру", Some("center"), false, false, false, move || {
            if let Ok(mut c) = cfg_r.lock() {
                c.horizontal_offset = 0;
                c.top_margin = 8;
                save_config_debounced(&c);
            }
            unsafe {
                let _ = PostMessageW(
                    HWND(hwnd_raw as *mut std::ffi::c_void),
                    WM_WAKE_REDRAW,
                    WPARAM(1),
                    LPARAM(0),
                );
            }
        });
        mb.separator();
        mb.item("Выйти из Dynamic Island", Some("power"), false, false, true, || unsafe {
            PostQuitMessage(0);
        });
        show_context_menu(mb, pt);
    }
}

fn launch_player_action(
    player: DiscoveredMusicPlayer,
    cmd: &'static str,
    cfg: Arc<Mutex<IslandConfigData>>,
    media: Arc<MultiPlayerMediaController>,
    audio: Arc<CoreAudioBridge>,
    hwnd_raw: isize,
) {
    let c = cfg.lock().unwrap().clone();
    let wake = move || unsafe {
        let _ = PostMessageW(
            HWND(hwnd_raw as *mut std::ffi::c_void),
            WM_WAKE_REDRAW,
            WPARAM(0),
            LPARAM(0),
        );
    };
    if cmd == "open" {
        launch_or_open_player_normal_async(player, c, media, wake);
    } else {
        launch_player_and_auto_play_async(player, c, media, audio, cmd.to_string(), wake);
    }
}

fn on_frame_tick(st: &mut IslandAppState) {
    let now = Instant::now();
    let dt = now.duration_since(st.last_frame_t).as_secs_f32().clamp(0.001, 0.1);
    st.last_frame_t = now;

    let cfg = st.cfg.lock().unwrap().clone();
    let (is_fs, is_vid, is_playing) = {
        let g = st.poll_state.lock().unwrap();
        (g.is_fullscreen_game, g.is_video_playing, g.current.is_playing)
    };

    let mut needs_redraw = st.last_render_dirty;
    st.last_render_dirty = false;

    // -------------------------------------------------------------------------
    // STRICT GAME MODE CTRL FIX:
    // Never read/react to Ctrl (LCtrl/RCtrl) while a fullscreen game is active!
    // Force passive WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW.
    // -------------------------------------------------------------------------
    if is_fs {
        if st.lctrl_held || st.resizing_lctrl {
            st.lctrl_held = false;
            st.resizing_lctrl = false;
            needs_redraw = true;
        }
        if st.mode == IslandMode::Expanded {
            st.start_transition(&cfg, IslandMode::Idle);
        }
        enforce_game_mode_passive_styles(st.hwnd);
        st.was_fullscreen_game = true;
    } else {
        if st.was_fullscreen_game {
            st.was_fullscreen_game = false;
            assert_topmost_no_activate(st.hwnd);
            needs_redraw = true;
        }
        let lctrl_now = cfg.enable_lctrl_resize && is_lctrl_pressed();
        if lctrl_now != st.lctrl_held {
            st.lctrl_held = lctrl_now;
            if !lctrl_now && st.resizing_lctrl {
                st.resizing_lctrl = false;
                save_config_debounced(&cfg);
            }
            needs_redraw = true;
        }
    }

    // Auto-hide (fullscreen Auto-Hide or video playback)
    let want_autohide = (is_fs && (cfg.hide_in_fullscreen || cfg.fullscreen_mode == "Авто-скрытие"))
        || (is_vid && cfg.hide_on_video_playback && !is_fs);
    let target_ah = if want_autohide { 0.0 } else { 1.0 };
    if (st.autohide_factor - target_ah).abs() > 0.008 {
        st.autohide_factor = damp(st.autohide_factor, target_ah, 15.0, dt);
        needs_redraw = true;
    } else if st.autohide_factor != target_ah {
        st.autohide_factor = target_ah;
        needs_redraw = true;
    }

    // Cursor position in canvas space
    let pill = st.current_pill_rect(&cfg, is_fs);
    let mut cp = POINT::default();
    unsafe {
        let _ = GetCursorPos(&mut cp);
    }
    let lx = (cp.x - st.win_x) as f32;
    let ly = (cp.y - st.win_y) as f32;
    let cursor_near = pill.inflate(42.0, 38.0).contains(lx, ly);

    // Ghost Mode (1:1 with C#): ONLY activates when cursor is within 35px proximity buffer!
    // Outside proximity -> 100% opaque. 500ms center dwell or Alt/Ctrl unlocks and expands.
    if cfg.enable_ghost_mode
        && st.mode != IslandMode::Expanded
        && !st.lctrl_held
        && !st.resizing_lctrl
        && !want_autohide
        && !is_fs
    {
        let base_pill = RectF::new(
            (CANVAS_W as f32 - pill.w) * 0.5,
            14.0 + cfg.top_margin as f32,
            pill.w,
            pill.h,
        );
        let prox_zone = base_pill.inflate(35.0, 35.0);
        let center_core = base_pill.inflate(-base_pill.w * 0.16, 0.0);

        if prox_zone.contains(lx, ly) {
            if is_modifier_held_for_ghost_exit(is_fs) {
                st.ghost_unlocked = true;
                st.ghost_mode_active = false;
                st.center_hover_start = None;
                st.expand();
            } else if !st.ghost_unlocked {
                if center_core.contains(lx, ly) {
                    let t0 = *st.center_hover_start.get_or_insert(now);
                    if t0.elapsed() >= Duration::from_millis(500) {
                        st.ghost_unlocked = true;
                        st.ghost_mode_active = false;
                        st.center_hover_start = None;
                        st.expand();
                    } else {
                        st.ghost_mode_active = true;
                    }
                } else {
                    st.center_hover_start = None;
                    st.ghost_mode_active = true;
                }
            }
        } else {
            st.ghost_mode_active = false;
            st.ghost_unlocked = false;
            st.center_hover_start = None;
        }
    } else {
        st.ghost_mode_active = false;
        st.center_hover_start = None;
    }

    let ghost_active = st.ghost_mode_active;
    let target_ghost = if ghost_active { 0.22 } else { 1.0 };
    if (st.ghost_opacity - target_ghost).abs() > 0.008 {
        st.ghost_opacity = damp(st.ghost_opacity, target_ghost, 18.0, dt);
        needs_redraw = true;
    } else if st.ghost_opacity != target_ghost {
        st.ghost_opacity = target_ghost;
        needs_redraw = true;
    }

    // Live activity timeout
    if st.mode == IslandMode::LiveActivity {
        if let Some(until) = st.live_banner_until {
            if now >= until {
                st.live_banner_until = None;
                st.start_transition(&cfg, IslandMode::Idle);
            }
        }
    }

    // Spring animation
    if st.is_animating && !st.resizing_lctrl {
        let elapsed_ms = st.anim_start.elapsed().as_secs_f32() * 1000.0;
        let raw_t = (elapsed_ms / st.anim_dur_ms.max(100.0)).clamp(0.0, 1.0);
        let eased = evaluate_damped_spring(raw_t, st.anim_expanding, cfg.spring_overshoot_pct);
        st.cur_w = st.start_w + (st.target_w - st.start_w) * eased;
        st.cur_h = st.start_h + (st.target_h - st.start_h) * eased;
        st.cur_prog = (st.start_prog + (st.target_prog - st.start_prog) * eased).clamp(0.0, 1.0);
        if raw_t >= 1.0 {
            st.cur_w = st.target_w;
            st.cur_h = st.target_h;
            st.cur_prog = st.target_prog;
            st.is_animating = false;
        }
        needs_redraw = true;
    }

    // Hitbox & Hover / Click-Through (skipped in Game Mode where window is strictly passive!)
    if !is_fs {
        let infl = if st.lctrl_held { 14.0 } else { 4.0 };
        let inside = st.autohide_factor > 0.05 && !ghost_active && pill.inflate(infl, infl).contains(lx, ly);
        set_click_through(st.hwnd, (!inside || ghost_active || want_autohide) && !st.resizing_lctrl);

        if inside && !st.is_hovered {
            st.is_hovered = true;
            unsafe {
                let _ = KillTimer(st.hwnd, TIMER_COLLAPSE);
            }
            if cfg.expand_on_hover && !st.lctrl_held {
                st.expand();
            }
        } else if !inside && st.is_hovered && !st.resizing_lctrl {
            st.is_hovered = false;
            st.dragging_master_vol = false;
            st.dragging_music_vol = false;
            st.dragging_seek = false;
            st.ghost_unlocked = false;
            if !st.lctrl_held {
                unsafe {
                    SetTimer(
                        st.hwnd,
                        TIMER_COLLAPSE,
                        cfg.collapse_delay_ms.max(100) as u32,
                        None,
                    );
                }
            }
        }
    }

    // Equalizer (auto-paused when hidden, in game mode, or music paused)
    let want_compact_eq = cfg.eq_style != "Выкл" && st.cur_prog < 0.95;
    let want_exp_eq = cfg.exp_eq_style != "Выкл" && st.cur_prog > 0.05;
    let eq_active = !is_fs && !want_autohide && is_playing && !st.audio.last_muted() && (want_compact_eq || want_exp_eq);
    st.audio.set_peak_sampling_demand(eq_active);
    if eq_active {
        let (pm, pl, pr) = st.audio.sample_audio_peaks();
        let base = if pm > 0.003 { pm.powf(0.48) } else { 0.42 };
        let sens = (cfg.eq_sensitivity_pct as f32 / 100.0).clamp(0.4, 2.2);
        st.eq_phase += (0.28 + base * 0.4) * (dt * 60.0);
        for i in 0..st.eq_bars.len() {
            let norm = i as f32 / 11.0;
            let ch = if norm < 0.34 { pl.max(base * 0.8) } else if norm > 0.66 { pr.max(base * 0.8) } else { base };
            let wave = 0.68 + 0.28 * (st.eq_phase * (1.1 + (i % 3) as f32 * 0.25) + i as f32 * 0.85).sin();
            let tgt = (ch * sens * wave).clamp(0.10, 1.0);
            st.eq_bars[i] = damp(st.eq_bars[i], tgt, 16.0, dt);
        }
        for i in 0..st.exp_eq_bars.len() {
            let wave = 0.62 + 0.34 * (st.eq_phase * 1.3 + i as f32 * 0.48).sin();
            let tgt = (base * sens * wave).clamp(0.08, 1.0);
            st.exp_eq_bars[i] = damp(st.exp_eq_bars[i], tgt, 14.0, dt);
        }
        needs_redraw = true;
    } else if !is_fs && !want_autohide {
        for b in &mut st.eq_bars {
            if *b > 0.11 {
                *b = (*b * 0.82).max(0.10);
                needs_redraw = true;
            }
        }
        for b in &mut st.exp_eq_bars {
            if *b > 0.07 {
                *b = (*b * 0.82).max(0.06);
                needs_redraw = true;
            }
        }
    }

    // Pomodoro countdown
    if st.pomo_running && st.pomo_last_tick.elapsed() >= Duration::from_secs(1) {
        st.pomo_last_tick = now;
        st.pomo_remaining_sec -= 1;
        if st.pomo_remaining_sec <= 0 {
            st.pomo_running = false;
            st.pomo_remaining_sec = cfg.pomodoro_minutes * 60;
            play_timer_sound(&cfg.timer_sound_preset, &cfg.timer_custom_sound_path);
            st.live_banner_text = "⏰ Таймер завершён!".to_string();
            st.live_banner_until = Some(now + Duration::from_millis(3200));
            st.start_transition(&cfg, IslandMode::LiveActivity);
        }
        needs_redraw = true;
    }

    // Watchdog 1-second traffic & countdown tick
    if st.last_watchdog_t.elapsed() >= Duration::from_secs(1) {
        let dt_w = st.last_watchdog_t.elapsed().as_secs_f32();
        st.last_watchdog_t = now;
        if cfg.enable_download_watchdog {
            st.watchdog.update_traffic_sample(
                st.telemetry.down_kbps.load(Ordering::Relaxed),
                dt_w,
                cfg.download_threshold_mbps,
            );
            if st.watchdog.is_countdown_active {
                st.watchdog.tick_countdown_second(&cfg.watchdog_action);
                needs_redraw = true;
            }
        }
    }

    // Periodic TopMost assertion (every 650ms so normal windows never overlap the island)
    if !want_autohide && st.last_topmost_t.elapsed() >= Duration::from_millis(650) {
        st.last_topmost_t = now;
        if !(is_fs && cfg.fullscreen_mode == "Только по клику") {
            assert_topmost_no_activate(st.hwnd);
        }
    }

    // Render on demand!
    if needs_redraw {
        render_island(st);
    }

    // Adaptive VSync / On-Demand Timer (~0% CPU when idle or hidden!)
    let active_visuals = st.is_animating
        || st.is_hovered
        || st.lctrl_held
        || st.resizing_lctrl
        || st.mode != IslandMode::Idle
        || eq_active
        || st.watchdog.is_countdown_active;

    set_high_res_timer(active_visuals && !is_fs, &mut st.high_res_timer);
    let desired_ms = if want_autohide && !st.is_animating {
        400
    } else if is_fs {
        250
    } else if active_visuals {
        st.monitor_frame_ms
    } else if cursor_near {
        28
    } else {
        260
    };
    if desired_ms != st.current_timer_ms {
        st.current_timer_ms = desired_ms;
        unsafe {
            SetTimer(st.hwnd, TIMER_FRAME, desired_ms, None);
        }
    }
}

fn render_island(st: &mut IslandAppState) {
    let cfg = st.cfg.lock().unwrap().clone();
    let (players, cur, cur_idx, is_fs) = {
        let mut g = st.poll_state.lock().unwrap();
        g.dirty = false;
        (g.players.clone(), g.current.clone(), g.current_idx, g.is_fullscreen_game)
    };

    st.bg_engine.ensure_loaded(&cfg.custom_bg_path);
    let pill = st.current_pill_rect(&cfg, is_fs);
    let s = st.ui_scale(&cfg);
    let (acc1, acc2) = resolve_island_theme_accents(&cfg.theme_preset, 255);
    let radius = (pill.h * 0.5) * (1.0 - st.cur_prog)
        + (cfg.corner_radius.max(12) as f32) * st.cur_prog;
    let radius = radius.min(pill.h * 0.5).min(pill.w * 0.5);

    if st.surface.begin_draw().is_err() {
        return;
    }

    // Soft 4-layer drop shadow
    for &(spread, oy, alpha) in &[(10.0, 4.5, 9u8), (6.5, 3.0, 16), (3.5, 1.8, 26), (1.5, 0.8, 38)] {
        let sh = RectF::new(
            pill.x - spread,
            pill.y - spread + oy,
            pill.w + spread * 2.0,
            pill.h + spread * 2.0,
        );
        st.surface
            .fill_round_rect(sh, radius + spread * 0.4, Rgba::new(2, 4, 12, alpha));
    }

    // Main glass capsule body (opaque dark base so text & icons stay vivid even at lower bg_opacity)
    let bg_a = cfg.bg_opacity.clamp(210, 255) as u8;
    st.surface.fill_round_rect_grad(
        pill,
        radius,
        (pill.x, pill.y),
        (pill.x, pill.bottom()),
        &[
            (0.0, Rgba::new(18, 22, 34, bg_a)),
            (0.55, Rgba::new(9, 11, 18, bg_a)),
            (1.0, Rgba::new(14, 16, 26, bg_a)),
        ],
    );

    // Clip ALL interior contents (custom background, scrim, cover art, HUD) strictly to the rounded pill!
    let pill_clip = st.surface.push_rounded_clip(&st.ctx, pill, radius);

    // Optional custom background photo (clipped strictly inside the rounded capsule + readability scrim)
    let show_bg = st.bg_engine.has_image()
        && match cfg.custom_bg_scope.as_str() {
            "Только раскрытый" => st.cur_prog > 0.3,
            "Только компакт" => st.cur_prog < 0.7,
            _ => true,
        };
    if show_bg {
        if let Some(img) = st.bg_engine.current_image() {
            if let Some(bmp) = st.surface.create_bitmap_bgra(&img.bgra, img.width, img.height) {
                let dim = (1.0 - (cfg.custom_bg_dim_percent as f32 / 100.0)).clamp(0.15, 0.95);
                st.surface.draw_bitmap(&bmp, pill, dim);
                // Dark readability scrim so white text & equalizer stay crisp over bright photos
                let scrim_a = (105.0 + (cfg.custom_bg_dim_percent as f32 * 1.1)).clamp(95.0, 210.0) as u8;
                st.surface.fill_round_rect(pill, radius, Rgba::new(8, 10, 16, scrim_a));
            }
        }
    }

    // Mode-specific contents (strictly clipped inside capsule)
    if st.is_neon_game_mode(&cfg, is_fs) {
        let line = st.telemetry.format_neon_telemetry_line();
        st.surface.draw_text(
            &st.ctx,
            &line,
            pill,
            "Consolas",
            11.5,
            FontWeight::Bold,
            TextAlign::Center,
            Rgba::rgb(235, 245, 255),
            false,
        );
    } else if st.mode == IslandMode::LiveActivity {
        st.surface.draw_text(
            &st.ctx,
            &st.live_banner_text,
            pill.inflate(-14.0, -4.0),
            "Segoe UI",
            12.5 * s,
            FontWeight::SemiBold,
            TextAlign::Center,
            Rgba::rgb(248, 250, 255),
            false,
        );
    } else if st.cur_prog < 0.5 {
        paint_compact_hud(st, &cfg, pill, s, &cur, acc1, acc2);
    } else {
        paint_expanded_dashboard(st, &cfg, pill, s, &players, &cur, cur_idx, acc1, acc2);
    }

    st.surface.pop_clip(pill_clip);

    // Crisp rim border drawn cleanly on top of clipped capsule
    let glow_a = (cfg.border_glow.clamp(0, 140) as u8).max(44);
    if st.is_neon_game_mode(&cfg, is_fs) {
        st.surface.stroke_round_rect_grad(
            pill,
            radius,
            (pill.x, pill.y),
            (pill.right(), pill.y),
            &[(0.0, acc1), (1.0, acc2)],
            1.55,
        );
    } else if st.watchdog.is_countdown_active {
        st.surface
            .stroke_round_rect(pill, radius, Rgba::rgb(255, 85, 85), 1.9, None);
    } else {
        st.surface.stroke_round_rect_grad(
            pill,
            radius,
            (pill.x, pill.y),
            (pill.right(), pill.bottom()),
            &[
                (0.0, Rgba::new(255, 255, 255, glow_a)),
                (0.5, acc1.with_alpha((glow_a / 2).max(24))),
                (1.0, Rgba::new(255, 255, 255, 36)),
            ],
            1.1,
        );
    }

    // LCtrl Resize HUD — NEVER shown during fullscreen Game Mode!
    if !is_fs && st.lctrl_held && cfg.enable_lctrl_resize {
        st.surface.stroke_round_rect(
            pill.inflate(2.0, 2.0),
            radius + 2.0,
            Rgba::rgb(10, 132, 255),
            1.6,
            Some(&st.ctx.dash_stroke),
        );
        let badge = RectF::new(pill.x + (pill.w - 110.0) * 0.5, pill.bottom() + 6.0, 110.0, 20.0);
        st.surface
            .fill_round_rect(badge, 6.0, Rgba::new(10, 132, 255, 230));
        st.surface.draw_text(
            &st.ctx,
            &format!("{}×{}px", pill.w.round() as i32, pill.h.round() as i32),
            badge,
            "Consolas",
            10.5,
            FontWeight::Bold,
            TextAlign::Center,
            Rgba::rgb(255, 255, 255),
            false,
        );
    }

    st.surface.end_draw();

    let alpha = (255.0 * st.ghost_opacity * st.autohide_factor)
        .round()
        .clamp(0.0, 255.0) as u8;
    let dirty = RECT {
        left: (pill.x - 20.0).max(0.0) as i32,
        top: (pill.y - 20.0).max(0.0) as i32,
        right: (pill.right() + 20.0).min(CANVAS_W as f32) as i32,
        bottom: (pill.bottom() + 40.0).min(CANVAS_H as f32) as i32,
    };
    st.surface
        .present(st.hwnd, st.win_x, st.win_y, alpha, Some(dirty));
}

fn paint_compact_hud(
    st: &IslandAppState,
    cfg: &IslandConfigData,
    pill: RectF,
    s: f32,
    cur: &MediaSessionSnapshot,
    acc1: Rgba,
    acc2: Rgba,
) {
    if st.watchdog.is_countdown_active {
        st.surface.draw_text(
            &st.ctx,
            &format!("🌙 {} через {}с (клик — отмена)", cfg.watchdog_action, st.watchdog.countdown_remaining_sec),
            pill.inflate(-12.0, 0.0),
            "Segoe UI",
            11.5 * s,
            FontWeight::Bold,
            TextAlign::Center,
            Rgba::rgb(255, 95, 86),
            false,
        );
        return;
    }

    let pad = 12.0 * s;
    let mut left_x = pill.x + pad;

    // Clock or Pomodoro
    if st.pomo_running {
        let txt = format_mmss(st.pomo_remaining_sec as f64);
        st.surface.draw_text(
            &st.ctx,
            &txt,
            RectF::new(left_x, pill.y, 46.0 * s, pill.h),
            "Consolas",
            12.0 * s,
            FontWeight::Bold,
            TextAlign::Left,
            acc1,
            false,
        );
        left_x += 48.0 * s;
    } else if cfg.show_clock {
        let lt = unsafe { GetLocalTime() };
        let clk = format!("{:02}:{:02}", lt.wHour, lt.wMinute);
        st.surface.draw_text(
            &st.ctx,
            &clk,
            RectF::new(left_x, pill.y, 44.0 * s, pill.h),
            "Consolas",
            12.4 * s,
            FontWeight::Bold,
            TextAlign::Left,
            Rgba::rgb(248, 250, 255),
            false,
        );
        left_x += 46.0 * s;
    }

    // Cover art thumbnail (clipped to clean rounded corners inside capsule)
    if cfg.show_compact_cover && cur.has_live_session {
        let csz = (pill.h - 10.0).clamp(16.0, 22.0 * s);
        let cr = RectF::new(left_x, pill.y + (pill.h - csz) * 0.5, csz, csz);
        if let Some(ref img) = cur.cover {
            if let Some(bmp) = st.surface.create_bitmap_bgra(&img.bgra, img.width, img.height) {
                let cov_clip = st.surface.push_rounded_clip(&st.ctx, cr, 5.5);
                st.surface.draw_bitmap(&bmp, cr, 1.0);
                st.surface.pop_clip(cov_clip);
                st.surface.stroke_round_rect(cr, 5.5, Rgba::new(255, 255, 255, 42), 0.8, None);
            }
        } else {
            st.surface.fill_round_rect(cr, 5.5, Rgba::new(255, 255, 255, 28));
        }
        left_x += csz + 7.0 * s;
    }

    // Right side: Compact Equalizer or Battery
    let mut right_x = pill.right() - pad;
    if cfg.eq_style != "Выкл" && cur.has_live_session {
        let bars = cfg.eq_bar_count.clamp(4, 12) as usize;
        let eq_w = bars as f32 * 4.5 * s;
        let ex0 = right_x - eq_w;
        for i in 0..bars {
            let t = i as f32 / (bars.saturating_sub(1).max(1) as f32);
            let col = acc1.blend(acc2, t);
            let bh = ((pill.h - 12.0) * st.eq_bars[i]).max(3.0);
            let bx = ex0 + i as f32 * 4.5 * s;
            let by = pill.y + (pill.h - bh) * 0.5;
            st.surface
                .fill_round_rect(RectF::new(bx, by, 2.8 * s, bh), 1.4 * s, col);
        }
        right_x = ex0 - 8.0 * s;
    } else if cfg.show_battery {
        let (has_bat, chg, pct) = query_battery();
        if has_bat {
            let txt = format!("{}{}%", if chg { "⚡" } else { "" }, pct);
            st.surface.draw_text(
                &st.ctx,
                &txt,
                RectF::new(right_x - 42.0 * s, pill.y, 42.0 * s, pill.h),
                "Consolas",
                11.0 * s,
                FontWeight::SemiBold,
                TextAlign::Right,
                if chg { Rgba::rgb(52, 211, 153) } else { Rgba::rgb(220, 226, 240) },
                false,
            );
            right_x -= 46.0 * s;
        }
    }

    // Center title
    let text_w = (right_x - left_x).max(20.0);
    let label = if cur.has_live_session {
        if cur.artist.is_empty() {
            cur.title.clone()
        } else {
            format!("{} — {}", cur.title, cur.artist)
        }
    } else {
        "Dynamic Island".to_string()
    };
    st.surface.draw_text(
        &st.ctx,
        &label,
        RectF::new(left_x, pill.y, text_w, pill.h),
        "Segoe UI",
        11.2 * s,
        FontWeight::SemiBold,
        TextAlign::Left,
        Rgba::rgb(244, 247, 252),
        false,
    );
}

fn paint_expanded_dashboard(
    st: &mut IslandAppState,
    cfg: &IslandConfigData,
    pill: RectF,
    s: f32,
    players: &[MediaSessionSnapshot],
    cur: &MediaSessionSnapshot,
    cur_idx: usize,
    acc1: Rgba,
    acc2: Rgba,
) {
    let pad_x = 18.0 * s;
    let pad_y = 12.0 * s;
    let inner_w = pill.w - pad_x * 2.0;
    let ix = pill.x + pad_x;
    let bento_fill = if st.bg_engine.has_image() {
        Rgba::new(8, 10, 16, 212)
    } else {
        Rgba::new(30, 34, 50, 178)
    };
    let bento_border = Rgba::new(255, 255, 255, 42);

    // Subtle edge page arrows
    st.rc_page_left = RectF::new(pill.x + 2.0, pill.y + (pill.h - 44.0) * 0.5, 14.0, 44.0);
    st.rc_page_right = RectF::new(pill.right() - 16.0, pill.y + (pill.h - 44.0) * 0.5, 14.0, 44.0);
    st.surface.draw_text(&st.ctx, "‹", st.rc_page_left, "Segoe UI", 14.0, FontWeight::Bold, TextAlign::Center, Rgba::new(255, 255, 255, 110), false);
    st.surface.draw_text(&st.ctx, "›", st.rc_page_right, "Segoe UI", 14.0, FontWeight::Bold, TextAlign::Center, Rgba::new(255, 255, 255, 110), false);

    // Bottom 2-dot page indicator
    let dot_y = pill.bottom() - 7.0;
    let dot_cx = pill.x + pill.w * 0.5;
    st.surface.fill_circle(dot_cx - 6.0, dot_y, if st.expanded_page == 0 { 2.8 } else { 2.0 }, if st.expanded_page == 0 { acc1 } else { Rgba::new(255, 255, 255, 95) });
    st.surface.fill_circle(dot_cx + 6.0, dot_y, if st.expanded_page == 1 { 2.8 } else { 2.0 }, if st.expanded_page == 1 { acc1 } else { Rgba::new(255, 255, 255, 95) });

    if st.expanded_page == 1 {
        paint_page1_vault(st, cfg, ix, pill.y + pad_y, inner_w, pill.h - pad_y * 2.0 - 8.0, s, bento_fill, bento_border, acc1);
        return;
    }

    // ---- PAGE 0: MAIN DASHBOARD ----
    // Row 1: Media Card
    let row1_h = (74.0 * s).min(pill.h * 0.42);
    let media_card = RectF::new(ix, pill.y + pad_y, inner_w, row1_h);
    st.surface.fill_round_rect(media_card, 16.0, bento_fill);
    st.surface.stroke_round_rect(media_card, 16.0, bento_border, 1.0, None);

    let cov_sz = (row1_h - 22.0).clamp(36.0, 52.0 * s);
    let cov_r = RectF::new(media_card.x + 10.0, media_card.y + 8.0, cov_sz, cov_sz);
    if let Some(ref img) = cur.cover {
        if let Some(bmp) = st.surface.create_bitmap_bgra(&img.bgra, img.width, img.height) {
            let cov_clip = st.surface.push_rounded_clip(&st.ctx, cov_r, 10.0);
            st.surface.draw_bitmap(&bmp, cov_r, 1.0);
            st.surface.pop_clip(cov_clip);
            st.surface.stroke_round_rect(cov_r, 10.0, Rgba::new(255, 255, 255, 46), 0.9, None);
        }
    } else {
        st.surface.fill_round_rect(cov_r, 10.0, Rgba::new(255, 255, 255, 22));
        st.surface.draw_text(&st.ctx, "♪", cov_r, "Segoe UI Symbol", 20.0 * s, FontWeight::Normal, TextAlign::Center, acc1, false);
    }

    // Right-anchored transport buttons (Like, Prev, Play, Next)
    let btn_y = media_card.y + 10.0 + (cov_sz - 30.0 * s) * 0.5;
    let play_sz = 32.0 * s;
    let sm_sz = 26.0 * s;
    let gap = 5.0 * s;
    st.rc_next_btn = RectF::new(media_card.right() - 10.0 - sm_sz, btn_y + 3.0, sm_sz, sm_sz);
    st.rc_play_btn = RectF::new(st.rc_next_btn.x - gap - play_sz, btn_y, play_sz, play_sz);
    st.rc_prev_btn = RectF::new(st.rc_play_btn.x - gap - sm_sz, btn_y + 3.0, sm_sz, sm_sz);
    st.rc_like_btn = RectF::new(st.rc_prev_btn.x - gap - sm_sz, btn_y + 3.0, sm_sz, sm_sz);

    let tk = cur.track_key();
    let is_liked = !tk.is_empty() && st.liked_set.lock().map(|g| g.contains(&tk)).unwrap_or(false);
    st.surface.fill_circle(st.rc_like_btn.x + sm_sz * 0.5, st.rc_like_btn.y + sm_sz * 0.5, sm_sz * 0.5, Rgba::new(255, 255, 255, 22));
    st.surface.draw_text(&st.ctx, if is_liked { "♥" } else { "♡" }, st.rc_like_btn, "Segoe UI Symbol", 13.0 * s, FontWeight::Bold, TextAlign::Center, if is_liked { Rgba::rgb(255, 75, 110) } else { Rgba::rgb(225, 230, 242) }, false);

    st.surface.fill_circle(st.rc_prev_btn.x + sm_sz * 0.5, st.rc_prev_btn.y + sm_sz * 0.5, sm_sz * 0.5, Rgba::new(255, 255, 255, 22));
    st.surface.draw_text(&st.ctx, "⏮", st.rc_prev_btn, "Segoe UI Symbol", 11.5 * s, FontWeight::Normal, TextAlign::Center, Rgba::rgb(240, 244, 252), false);

    st.surface.fill_circle(st.rc_play_btn.x + play_sz * 0.5, st.rc_play_btn.y + play_sz * 0.5, play_sz * 0.5, Rgba::rgb(250, 252, 255));
    st.surface.draw_text(&st.ctx, if cur.is_playing { "❚❚" } else { "▶" }, st.rc_play_btn, "Segoe UI Symbol", 12.5 * s, FontWeight::Bold, TextAlign::Center, Rgba::rgb(12, 14, 20), false);

    st.surface.fill_circle(st.rc_next_btn.x + sm_sz * 0.5, st.rc_next_btn.y + sm_sz * 0.5, sm_sz * 0.5, Rgba::new(255, 255, 255, 22));
    st.surface.draw_text(&st.ctx, "⏭", st.rc_next_btn, "Segoe UI Symbol", 11.5 * s, FontWeight::Normal, TextAlign::Center, Rgba::rgb(240, 244, 252), false);

    // Player badge (1/2 switcher) + Open External button + Title/Artist
    let tx = cov_r.right() + 10.0;
    let tw = (st.rc_like_btn.x - tx - 8.0).max(40.0);
    let badge_lbl = if cur.has_live_session {
        if players.len() > 1 {
            format!("{}  {}/{}", cur.display_app_name, cur_idx + 1, players.len())
        } else {
            cur.display_app_name.clone()
        }
    } else {
        "Выбрать плеер".to_string()
    };
    let badge_w = (st.ctx.measure_text_width(&badge_lbl, "Segoe UI", 10.0 * s, FontWeight::SemiBold) + 14.0).min(tw - 24.0);
    st.rc_player_badge = RectF::new(tx, media_card.y + 7.0, badge_w, 16.0 * s);
    st.surface.fill_round_rect(st.rc_player_badge, 8.0, acc1.with_alpha(46));
    st.surface.draw_text(&st.ctx, &badge_lbl, st.rc_player_badge, "Segoe UI", 9.8 * s, FontWeight::SemiBold, TextAlign::Center, acc1.blend(Rgba::rgb(255, 255, 255), 0.35), false);

    st.rc_open_player_btn = RectF::new(st.rc_player_badge.right() + 5.0, media_card.y + 7.0, 18.0 * s, 16.0 * s);
    st.surface.fill_round_rect(st.rc_open_player_btn, 6.0, Rgba::new(255, 255, 255, 26));
    st.surface.draw_text(&st.ctx, "↗", st.rc_open_player_btn, "Segoe UI", 10.5 * s, FontWeight::Bold, TextAlign::Center, Rgba::rgb(235, 240, 250), false);

    st.rc_song_zone = RectF::new(tx, st.rc_player_badge.bottom() + 2.0, tw, 30.0 * s);
    st.surface.draw_text(&st.ctx, &cur.title, RectF::new(tx, st.rc_song_zone.y, tw, 16.0 * s), "Segoe UI", 12.2 * s, FontWeight::SemiBold, TextAlign::Left, Rgba::rgb(252, 253, 255), false);
    st.surface.draw_text(&st.ctx, &cur.artist, RectF::new(tx, st.rc_song_zone.y + 15.0 * s, tw, 14.0 * s), "Segoe UI", 10.5 * s, FontWeight::Medium, TextAlign::Left, Rgba::rgb(196, 204, 222), false);

    // Seek bar
    let seek_y = media_card.bottom() - 10.0;
    let time_w = 34.0 * s;
    st.surface.draw_text(&st.ctx, &format_mmss(cur.position_sec), RectF::new(media_card.x + 10.0, seek_y - 6.0, time_w, 13.0), "Consolas", 9.5 * s, FontWeight::Normal, TextAlign::Left, Rgba::rgb(192, 200, 218), false);
    st.surface.draw_text(&st.ctx, &format_mmss(cur.duration_sec), RectF::new(media_card.right() - 10.0 - time_w, seek_y - 6.0, time_w, 13.0), "Consolas", 9.5 * s, FontWeight::Normal, TextAlign::Right, Rgba::rgb(192, 200, 218), false);
    st.rc_seek_bar = RectF::new(media_card.x + 12.0 + time_w, seek_y - 2.0, media_card.w - 24.0 - time_w * 2.0, 4.4);
    st.surface.fill_round_rect(st.rc_seek_bar, 2.2, Rgba::new(255, 255, 255, 42));
    let ratio = if cur.duration_sec > 0.1 { (cur.position_sec / cur.duration_sec).clamp(0.0, 1.0) as f32 } else { 0.0 };
    st.surface.fill_round_rect_grad(
        RectF::new(st.rc_seek_bar.x, st.rc_seek_bar.y, (st.rc_seek_bar.w * ratio).max(3.0), st.rc_seek_bar.h),
        2.2,
        (st.rc_seek_bar.x, seek_y),
        (st.rc_seek_bar.right(), seek_y),
        &[(0.0, acc1), (1.0, acc2)],
    );
    st.surface.fill_circle(st.rc_seek_bar.x + st.rc_seek_bar.w * ratio, st.rc_seek_bar.y + 2.2, 4.2, Rgba::rgb(255, 255, 255));

    // Row 2: Master Volume + Music Volume + Pomodoro + Settings
    let row2_y = media_card.bottom() + 7.0;
    let row2_h = (28.0 * s).clamp(24.0, 34.0);
    let set_w = row2_h;
    let pomo_w = 64.0 * s;
    let vol_w = (inner_w - set_w - pomo_w - 18.0) * 0.5;

    let m_card = RectF::new(ix, row2_y, vol_w, row2_h);
    let u_card = RectF::new(m_card.right() + 6.0, row2_y, vol_w, row2_h);
    st.rc_pomo_btn = RectF::new(u_card.right() + 6.0, row2_y, pomo_w, row2_h);
    st.rc_settings_btn = RectF::new(st.rc_pomo_btn.right() + 6.0, row2_y, set_w, row2_h);

    paint_volume_card(st, m_card, false, st.audio.last_volume(), st.audio.last_muted(), s, bento_fill, bento_border, acc1);
    paint_volume_card(st, u_card, true, st.audio.last_music_volume(), st.audio.last_music_muted(), s, bento_fill, bento_border, acc2);

    st.surface.fill_round_rect(st.rc_pomo_btn, 10.0, if st.pomo_running { acc1.with_alpha(54) } else { bento_fill });
    st.surface.stroke_round_rect(st.rc_pomo_btn, 10.0, bento_border, 1.0, None);
    let pomo_lbl = if st.pomo_running { format_mmss(st.pomo_remaining_sec as f64) } else { "Таймер".to_string() };
    st.surface.draw_text(&st.ctx, &pomo_lbl, st.rc_pomo_btn, "Segoe UI", 10.5 * s, FontWeight::SemiBold, TextAlign::Center, if st.pomo_running { acc1 } else { Rgba::rgb(235, 240, 252) }, false);

    st.surface.fill_round_rect(st.rc_settings_btn, 10.0, bento_fill);
    st.surface.stroke_round_rect(st.rc_settings_btn, 10.0, bento_border, 1.0, None);
    st.surface.draw_text(&st.ctx, "⚙", st.rc_settings_btn, "Segoe UI Symbol", 13.0 * s, FontWeight::Normal, TextAlign::Center, Rgba::rgb(238, 242, 252), false);

    // Row 3: App Dock + Quick Pills (Vault & Watchdog)
    let row3_y = row2_y + row2_h + 7.0;
    let row3_h = (34.0 * s).clamp(28.0, 40.0);
    let wd_w = 64.0 * s;
    let vault_w = 50.0 * s;
    st.rc_watchdog_pill = RectF::new(ix + inner_w - wd_w, row3_y, wd_w, row3_h);
    st.rc_vault_pill = RectF::new(st.rc_watchdog_pill.x - 6.0 - vault_w, row3_y, vault_w, row3_h);

    st.surface.fill_round_rect(st.rc_vault_pill, 10.0, bento_fill);
    st.surface.stroke_round_rect(st.rc_vault_pill, 10.0, bento_border, 1.0, None);
    st.surface.draw_text(&st.ctx, &format!("📷 {}", st.vault.count()), st.rc_vault_pill, "Segoe UI", 10.5 * s, FontWeight::SemiBold, TextAlign::Center, Rgba::rgb(236, 242, 252), false);

    st.surface.fill_round_rect(st.rc_watchdog_pill, 10.0, if st.watchdog.is_watchdog_armed { acc1.with_alpha(52) } else { bento_fill });
    st.surface.stroke_round_rect(st.rc_watchdog_pill, 10.0, bento_border, 1.0, None);
    let wd_lbl = if st.watchdog.is_countdown_active { format!("{}с", st.watchdog.countdown_remaining_sec) } else if st.watchdog.is_watchdog_armed { "🌙 ВКЛ".to_string() } else { "🌙 Сон".to_string() };
    st.surface.draw_text(&st.ctx, &wd_lbl, st.rc_watchdog_pill, "Segoe UI", 10.5 * s, FontWeight::SemiBold, TextAlign::Center, if st.watchdog.is_watchdog_armed { acc1 } else { Rgba::rgb(236, 242, 252) }, false);

    // Dock container
    let dock_w = (st.rc_vault_pill.x - 6.0 - ix).max(80.0);
    let dock_r = RectF::new(ix, row3_y, dock_w, row3_h);
    st.surface.fill_round_rect(dock_r, 10.0, bento_fill);
    st.surface.stroke_round_rect(dock_r, 10.0, bento_border, 1.0, None);
    st.rc_dock_tiles.clear();
    let tile_sz = (row3_h - 6.0).clamp(22.0, 32.0);
    let mut dx = dock_r.x + 5.0;
    let max_tiles = ((dock_w - 36.0) / (tile_sz + 5.0)).floor().max(1.0) as usize;
    let total_apps = cfg.pinned_apps.len();
    for slot in 0..max_tiles.min(total_apps) {
        let app_i = (st.dock_scroll + slot) % total_apps;
        let tr = RectF::new(dx, dock_r.y + 3.0, tile_sz, tile_sz);
        st.surface.fill_round_rect(tr, 8.0, Rgba::new(255, 255, 255, 24));
        let ch = cfg.pinned_apps[app_i].name.chars().next().unwrap_or('A').to_uppercase().to_string();
        st.surface.draw_text(&st.ctx, &ch, tr, "Segoe UI", 12.0 * s, FontWeight::Bold, TextAlign::Center, Rgba::rgb(245, 248, 255), false);
        st.rc_dock_tiles.push((tr, app_i));
        dx += tile_sz + 5.0;
    }
    st.rc_dock_add = RectF::new(dock_r.right() - tile_sz - 4.0, dock_r.y + 3.0, tile_sz, tile_sz);
    st.surface.fill_round_rect(st.rc_dock_add, 8.0, Rgba::new(255, 255, 255, 18));
    st.surface.draw_text(&st.ctx, "+", st.rc_dock_add, "Segoe UI", 14.0 * s, FontWeight::Bold, TextAlign::Center, Rgba::rgb(225, 232, 248), false);

    // Row 4: Dropzone + Telemetry
    if cfg.show_dropzone || cfg.show_telemetry {
        let row4_y = row3_y + row3_h + 7.0;
        let row4_h = (pill.bottom() - 14.0 - row4_y).clamp(20.0, 28.0 * s);
        if cfg.show_dropzone && cfg.show_telemetry {
            let hw = (inner_w - 6.0) * 0.5;
            let dz = RectF::new(ix, row4_y, hw, row4_h);
            let tm = RectF::new(dz.right() + 6.0, row4_y, hw, row4_h);
            paint_dropzone_pill(st, dz, s, bento_fill, bento_border, acc1);
            paint_telemetry_pill(st, tm, s, bento_fill, bento_border);
        } else if cfg.show_dropzone {
            paint_dropzone_pill(st, RectF::new(ix, row4_y, inner_w, row4_h), s, bento_fill, bento_border, acc1);
        } else {
            paint_telemetry_pill(st, RectF::new(ix, row4_y, inner_w, row4_h), s, bento_fill, bento_border);
        }
    }
}

fn paint_volume_card(
    st: &mut IslandAppState,
    card: RectF,
    is_music: bool,
    vol: i32,
    muted: bool,
    s: f32,
    fill: Rgba,
    border: Rgba,
    acc: Rgba,
) {
    st.surface.fill_round_rect(card, 10.0, fill);
    st.surface.stroke_round_rect(card, 10.0, border, 1.0, None);
    let ico_r = RectF::new(card.x + 6.0, card.y, 18.0 * s, card.h);
    let pct_r = RectF::new(card.right() - 36.0 * s, card.y, 32.0 * s, card.h);
    let bar_r = RectF::new(ico_r.right() + 4.0, card.y + (card.h - 4.4) * 0.5, (pct_r.x - ico_r.right() - 8.0).max(20.0), 4.4);

    if is_music {
        st.rc_music_mute_icon = ico_r;
        st.rc_music_vol_pct = pct_r;
        st.rc_music_vol_bar = bar_r;
    } else {
        st.rc_master_mute_icon = ico_r;
        st.rc_master_vol_pct = pct_r;
        st.rc_master_vol_bar = bar_r;
    }

    let sym = if muted { "🔇" } else if is_music { "♪" } else { "🖥" };
    st.surface.draw_text(&st.ctx, sym, ico_r, "Segoe UI Symbol", 11.5 * s, FontWeight::Normal, TextAlign::Center, if muted { Rgba::rgb(255, 105, 95) } else { Rgba::rgb(235, 240, 252) }, false);

    st.surface.fill_round_rect(bar_r, 2.2, Rgba::new(255, 255, 255, 42));
    let ratio = (vol.clamp(0, 100) as f32) / 100.0;
    st.surface.fill_round_rect(RectF::new(bar_r.x, bar_r.y, (bar_r.w * ratio).max(3.0), bar_r.h), 2.2, if muted { Rgba::rgb(130, 136, 152) } else { acc });
    st.surface.fill_circle(bar_r.x + bar_r.w * ratio, bar_r.y + 2.2, 4.2, Rgba::rgb(255, 255, 255));

    let is_editing = st.vol_edit_target.as_ref().map(|(m, _)| *m == is_music).unwrap_or(false);
    let txt = if let Some((m, ref buf)) = st.vol_edit_target {
        if m == is_music { format!("{}|", buf) } else { format!("{}%", vol) }
    } else {
        format!("{}%", vol)
    };
    if is_editing {
        st.surface.fill_round_rect(pct_r.inflate(-1.0, -4.0), 4.0, acc);
    }
    st.surface.draw_text(&st.ctx, &txt, pct_r, "Consolas", 10.2 * s, FontWeight::Bold, TextAlign::Right, if is_editing { Rgba::rgb(10, 12, 18) } else { Rgba::rgb(235, 240, 252) }, false);
}

fn paint_dropzone_pill(st: &IslandAppState, r: RectF, s: f32, fill: Rgba, border: Rgba, acc: Rgba) {
    let has_files = !st.dropzone_files.is_empty();
    st.surface.fill_round_rect(r, 9.0, if has_files { acc.with_alpha(48) } else { fill });
    st.surface.stroke_round_rect(r, 9.0, border, 1.0, None);
    let txt = if has_files {
        format!("📦 Dropzone ({} ф.)", st.dropzone_files.len())
    } else {
        "📦 Dropzone · перетащите файлы".to_string()
    };
    st.surface.draw_text(&st.ctx, &txt, r.inflate(-8.0, 0.0), "Segoe UI", 10.2 * s, FontWeight::Medium, TextAlign::Center, Rgba::rgb(218, 224, 240), false);
}

fn paint_telemetry_pill(st: &IslandAppState, r: RectF, s: f32, fill: Rgba, border: Rgba) {
    st.surface.fill_round_rect(r, 9.0, fill);
    st.surface.stroke_round_rect(r, 9.0, border, 1.0, None);
    let txt = st.telemetry.format_compact_metrics();
    st.surface.draw_text(&st.ctx, &txt, r.inflate(-8.0, 0.0), "Consolas", 10.0 * s, FontWeight::SemiBold, TextAlign::Center, Rgba::rgb(220, 228, 244), false);
}

fn paint_page1_vault(
    st: &mut IslandAppState,
    cfg: &IslandConfigData,
    ix: f32,
    iy: f32,
    iw: f32,
    ih: f32,
    s: f32,
    fill: Rgba,
    border: Rgba,
    acc: Rgba,
) {
    // Header + gallery card
    let hdr_h = 24.0 * s;
    st.surface.draw_text(&st.ctx, &format!("ХРАНИЛИЩЕ СКРИНШОТОВ ({})", st.vault.count()), RectF::new(ix, iy, iw - 140.0, hdr_h), "Consolas", 10.5 * s, FontWeight::Bold, TextAlign::Left, Rgba::rgb(235, 240, 252), false);
    st.rc_vault_del_sel = RectF::new(ix + iw - 134.0, iy, 66.0, hdr_h - 2.0);
    st.rc_vault_clear = RectF::new(ix + iw - 64.0, iy, 64.0, hdr_h - 2.0);
    st.surface.fill_round_rect(st.rc_vault_del_sel, 6.0, fill);
    st.surface.draw_text(&st.ctx, "Удалить", st.rc_vault_del_sel, "Segoe UI", 9.8 * s, FontWeight::SemiBold, TextAlign::Center, Rgba::rgb(230, 236, 248), false);
    st.surface.fill_round_rect(st.rc_vault_clear, 6.0, Rgba::new(255, 69, 58, 52));
    st.surface.draw_text(&st.ctx, "Очистить", st.rc_vault_clear, "Segoe UI", 9.8 * s, FontWeight::SemiBold, TextAlign::Center, Rgba::rgb(255, 130, 124), false);

    let gal_r = RectF::new(ix, iy + hdr_h + 4.0, iw, (ih - hdr_h - 72.0).max(56.0));
    st.surface.fill_round_rect(gal_r, 12.0, fill);
    st.surface.stroke_round_rect(gal_r, 12.0, border, 1.0, None);
    let items = st.vault.snapshot();
    if items.is_empty() {
        st.surface.draw_text(&st.ctx, "Сделайте скриншот (Win+Shift+S) — он появится здесь", gal_r, "Segoe UI", 11.0 * s, FontWeight::Normal, TextAlign::Center, Rgba::rgb(176, 184, 204), false);
    } else {
        let show_n = items.len().min(4);
        let tw = (gal_r.w - 16.0 - (show_n as f32 - 1.0) * 6.0) / show_n as f32;
        for (i, it) in items.iter().take(show_n).enumerate() {
            let tr = RectF::new(gal_r.x + 8.0 + i as f32 * (tw + 6.0), gal_r.y + 6.0, tw, gal_r.h - 12.0);
            if let Some(ref th) = it.thumb {
                if let Some(bmp) = st.surface.create_bitmap_bgra(&th.bgra, th.width, th.height) {
                    st.surface.draw_bitmap(&bmp, tr, 1.0);
                }
            }
            st.surface.stroke_round_rect(tr, 6.0, if it.selected { acc } else { border }, 1.2, None);
        }
    }

    // Watchdog bar
    let wd_r = RectF::new(ix, gal_r.bottom() + 6.0, iw, 30.0);
    st.surface.fill_round_rect(wd_r, 10.0, fill);
    st.surface.stroke_round_rect(wd_r, 10.0, border, 1.0, None);
    st.surface.draw_text(&st.ctx, &format!("Загрузка: {:.1} MB/s", st.watchdog.current_down_mbps), RectF::new(wd_r.x + 10.0, wd_r.y, 140.0, wd_r.h), "Consolas", 10.5 * s, FontWeight::SemiBold, TextAlign::Left, Rgba::rgb(225, 232, 248), false);
    st.rc_watchdog_toggle = RectF::new(wd_r.right() - 184.0, wd_r.y + 4.0, 88.0, 22.0);
    st.rc_watchdog_action = RectF::new(wd_r.right() - 90.0, wd_r.y + 4.0, 84.0, 22.0);
    st.surface.fill_round_rect(st.rc_watchdog_toggle, 6.0, if st.watchdog.is_watchdog_armed { acc } else { Rgba::new(255, 255, 255, 24) });
    st.surface.draw_text(&st.ctx, if st.watchdog.is_watchdog_armed { "АВТО-СОН ВКЛ" } else { "АВТО-СОН" }, st.rc_watchdog_toggle, "Consolas", 9.5 * s, FontWeight::Bold, TextAlign::Center, if st.watchdog.is_watchdog_armed { Rgba::rgb(10, 12, 18) } else { Rgba::rgb(235, 240, 252) }, false);
    st.surface.fill_round_rect(st.rc_watchdog_action, 6.0, Rgba::new(255, 255, 255, 24));
    st.surface.draw_text(&st.ctx, &format!("{} ▾", cfg.watchdog_action), st.rc_watchdog_action, "Segoe UI", 9.8 * s, FontWeight::SemiBold, TextAlign::Center, Rgba::rgb(235, 240, 252), false);

    // Footer: Updater status
    let foot_r = RectF::new(ix, wd_r.bottom() + 6.0, iw, 24.0);
    let upd = st.updater.snapshot();
    st.rc_update_btn = RectF::new(foot_r.right() - 110.0, foot_r.y, 110.0, 22.0);
    let foot_txt = if upd.state == UpdateCheckState::Available {
        format!("Доступно обновление v{}", upd.latest_version)
    } else {
        format!("Dynamic Island v{} (Native Rust)", CURRENT_VERSION_STR)
    };
    st.surface.draw_text(&st.ctx, &foot_txt, RectF::new(foot_r.x, foot_r.y, foot_r.w - 116.0, 22.0), "Segoe UI", 10.2 * s, FontWeight::SemiBold, TextAlign::Left, if upd.state == UpdateCheckState::Available { Rgba::rgb(52, 211, 153) } else { Rgba::rgb(176, 186, 208) }, false);
    st.surface.fill_round_rect(st.rc_update_btn, 6.0, if upd.state == UpdateCheckState::Available { acc } else { fill });
    st.surface.draw_text(&st.ctx, if upd.state == UpdateCheckState::Available { "Обновить" } else { "Обновления" }, st.rc_update_btn, "Segoe UI", 10.0 * s, FontWeight::SemiBold, TextAlign::Center, if upd.state == UpdateCheckState::Available { Rgba::rgb(10, 12, 18) } else { Rgba::rgb(235, 240, 252) }, false);
}

unsafe extern "system" fn island_wnd_proc(
    hwnd: HWND,
    msg: u32,
    wparam: WPARAM,
    lparam: LPARAM,
) -> LRESULT {
    let ptr = GetWindowLongPtrW(hwnd, GWLP_USERDATA) as *mut IslandAppState;
    if ptr.is_null() {
        return DefWindowProcW(hwnd, msg, wparam, lparam);
    }
    let st = &mut *ptr;

    match msg {
        WM_MOUSEACTIVATE => return LRESULT(MA_NOACTIVATE as isize),
        WM_WINDOWPOSCHANGING => {
            let wp = lparam.0 as *mut WINDOWPOS;
            if !wp.is_null() {
                (*wp).flags |= SWP_NOACTIVATE;
                if st.autohide_factor > 0.05 {
                    (*wp).hwndInsertAfter = HWND_TOPMOST;
                }
            }
            return LRESULT(0);
        }
        WM_WAKE_REDRAW => {
            if wparam.0 == 1 {
                st.reposition_to_monitor();
            }
            st.last_render_dirty = true;
            render_island(st);
            return LRESULT(0);
        }
        WM_DISPLAYCHANGE | WM_DPICHANGED => {
            st.reposition_to_monitor();
            render_island(st);
            return LRESULT(0);
        }
        WM_HOTKEY => {
            if wparam.0 as i32 == HOTKEY_ALT_SPACE {
                let is_fs = st.poll_state.lock().unwrap().is_fullscreen_game;
                if !is_fs {
                    st.ghost_unlocked = true;
                    if st.mode == IslandMode::Expanded {
                        let cfg = st.cfg.lock().unwrap().clone();
                        st.start_transition(&cfg, IslandMode::Idle);
                    } else {
                        st.expand();
                    }
                }
                return LRESULT(0);
            }
        }
        WM_TRAY_ICON => {
            let ev = (lparam.0 & 0xFFFF) as u32;
            if ev == WM_LBUTTONUP {
                st.expand();
            } else if ev == WM_RBUTTONUP {
                let mut cp = POINT::default();
                let _ = GetCursorPos(&mut cp);
                st.show_tray_menu(cp);
            }
            return LRESULT(0);
        }
        WM_TIMER => {
            match wparam.0 {
                TIMER_FRAME => on_frame_tick(st),
                TIMER_COLLAPSE => {
                    let _ = KillTimer(hwnd, TIMER_COLLAPSE);
                    st.collapse_to_idle();
                }
                TIMER_POLL_BG => {
                    if !st.startup_update_checked {
                        st.startup_update_checked = true;
                        let c = st.cfg.lock().unwrap().clone();
                        if c.auto_update_enabled {
                            st.updater.check_for_updates_async(c, false, || {});
                        }
                    }
                }
                _ => {}
            }
            return LRESULT(0);
        }
        WM_MOUSEMOVE => {
            let x = (lparam.0 & 0xFFFF) as i16 as f32;
            let is_fs = st.poll_state.lock().unwrap().is_fullscreen_game;
            if is_fs {
                return LRESULT(0);
            }
            if st.resizing_lctrl {
                let mut cp = POINT::default();
                let _ = GetCursorPos(&mut cp);
                let dx = (cp.x - st.resize_start_pt.x) * 2;
                let dy = cp.y - st.resize_start_pt.y;
                if let Ok(mut c) = st.cfg.lock() {
                    if st.mode == IslandMode::Expanded {
                        c.expanded_width = (st.resize_start_w + dx).clamp(360, CANVAS_W - 24);
                        c.expanded_height = (st.resize_start_h + dy).clamp(165, CANVAS_H - 24);
                        st.cur_w = c.expanded_width as f32;
                        st.cur_h = c.expanded_height as f32;
                    } else {
                        c.idle_width = (st.resize_start_w + dx).clamp(160, 480);
                        c.idle_height = (st.resize_start_h + dy).clamp(26, 68);
                        st.cur_w = c.idle_width as f32;
                        st.cur_h = c.idle_height as f32;
                    }
                }
                render_island(st);
                return LRESULT(0);
            }
            if st.dragging_master_vol {
                let ratio = ((x - st.rc_master_vol_bar.x) / st.rc_master_vol_bar.w.max(1.0)).clamp(0.0, 1.0);
                st.audio.set_volume((ratio * 100.0).round() as i32);
                render_island(st);
            } else if st.dragging_music_vol {
                let ratio = ((x - st.rc_music_vol_bar.x) / st.rc_music_vol_bar.w.max(1.0)).clamp(0.0, 1.0);
                let app_id = st.poll_state.lock().unwrap().current.app_id.clone();
                st.audio.set_music_volume((ratio * 100.0).round() as i32, &app_id);
                render_island(st);
            } else if st.dragging_seek {
                let ratio = ((x - st.rc_seek_bar.x) / st.rc_seek_bar.w.max(1.0)).clamp(0.0, 1.0) as f64;
                let app_id = st.poll_state.lock().unwrap().current.app_id.clone();
                st.media.enqueue_transport(TransportCmd::Seek { app_id, ratio });
            }
            return LRESULT(0);
        }
        WM_LBUTTONDOWN => {
            if is_recent_menu_interaction(180) {
                return LRESULT(0);
            }
            let is_fs = st.poll_state.lock().unwrap().is_fullscreen_game;
            if is_fs {
                return LRESULT(0);
            }
            let x = (lparam.0 & 0xFFFF) as i16 as f32;
            let y = ((lparam.0 >> 16) & 0xFFFF) as i16 as f32;
            st.vol_edit_target = None;

            let cfg = st.cfg.lock().unwrap().clone();
            if st.lctrl_held && cfg.enable_lctrl_resize {
                st.resizing_lctrl = true;
                st.is_animating = false;
                let _ = GetCursorPos(&mut st.resize_start_pt);
                st.resize_start_w = st.cur_w.round() as i32;
                st.resize_start_h = st.cur_h.round() as i32;
                return LRESULT(0);
            }

            if st.mode != IslandMode::Expanded {
                if st.watchdog.is_countdown_active {
                    st.watchdog.cancel_countdown();
                    render_island(st);
                    return LRESULT(0);
                }
                st.expand();
                return LRESULT(0);
            }

            if st.rc_page_left.contains(x, y) || st.rc_page_right.contains(x, y) {
                st.expanded_page = 1 - st.expanded_page;
                render_island(st);
                return LRESULT(0);
            }

            if st.expanded_page == 1 {
                if st.rc_vault_clear.contains(x, y) {
                    st.vault.clear_all();
                } else if st.rc_vault_del_sel.contains(x, y) {
                    st.vault.delete_selected();
                } else if st.rc_watchdog_toggle.contains(x, y) {
                    st.watchdog.is_watchdog_armed = !st.watchdog.is_watchdog_armed;
                } else if st.rc_watchdog_action.contains(x, y) {
                    if let Ok(mut c) = st.cfg.lock() {
                        c.watchdog_action = match c.watchdog_action.as_str() {
                            "Сон" => "Гибернация".to_string(),
                            "Гибернация" => "Выключение".to_string(),
                            _ => "Сон".to_string(),
                        };
                        save_config_debounced(&c);
                    }
                } else if st.rc_update_btn.contains(x, y) {
                    st.open_update_dialog(true);
                }
                render_island(st);
                return LRESULT(0);
            }

            // Page 0 clicks
            let (players, cur) = {
                let g = st.poll_state.lock().unwrap();
                (g.players.clone(), g.current.clone())
            };
            let screen_pt = POINT {
                x: st.win_x + x as i32,
                y: st.win_y + y as i32,
            };

            if st.rc_open_player_btn.contains(x, y) {
                if cur.has_live_session {
                    activate_player_window_async(cur);
                } else {
                    st.show_discovered_players_menu("open", screen_pt);
                }
            } else if st.rc_player_badge.contains(x, y) {
                if !cur.has_live_session {
                    st.show_discovered_players_menu("open", screen_pt);
                } else if players.len() > 1 {
                    st.media.cycle_next_player(&players, &cur.app_id);
                } else {
                    st.show_player_selection_menu(screen_pt);
                }
            } else if st.rc_song_zone.contains(x, y) {
                if cur.has_live_session {
                    activate_player_window_async(cur);
                } else {
                    st.show_discovered_players_menu("play", screen_pt);
                }
            } else if st.rc_play_btn.contains(x, y) {
                if cur.has_live_session {
                    st.media.enqueue_transport(TransportCmd::PlayPause { app_id: cur.app_id });
                } else {
                    st.show_discovered_players_menu("play", screen_pt);
                }
            } else if st.rc_next_btn.contains(x, y) {
                st.media.enqueue_transport(TransportCmd::Next { app_id: cur.app_id });
            } else if st.rc_prev_btn.contains(x, y) {
                st.media.enqueue_transport(TransportCmd::Prev { app_id: cur.app_id });
            } else if st.rc_like_btn.contains(x, y) && cur.has_live_session {
                let tk = cur.track_key();
                let cur_liked = st.liked_set.lock().map(|g| g.contains(&tk)).unwrap_or(false);
                let next_liked = !cur_liked;
                if let Ok(mut g) = st.liked_set.lock() {
                    if next_liked { g.insert(tk.clone()); } else { g.remove(&tk); }
                }
                let gen = st.like_gen.fetch_add(1, Ordering::SeqCst) + 1;
                st.favs.notify_latest_generation(gen);
                st.favs.request_toggle_async(cur, next_liked, gen);
            } else if st.rc_seek_bar.inflate(0.0, 6.0).contains(x, y) && cur.has_live_session {
                st.dragging_seek = true;
                let ratio = ((x - st.rc_seek_bar.x) / st.rc_seek_bar.w.max(1.0)).clamp(0.0, 1.0) as f64;
                st.media.enqueue_transport(TransportCmd::Seek { app_id: cur.app_id, ratio });
            } else if st.rc_master_mute_icon.contains(x, y) {
                st.audio.toggle_mute();
            } else if st.rc_master_vol_pct.contains(x, y) {
                st.vol_edit_target = Some((false, String::new()));
            } else if st.rc_master_vol_bar.inflate(0.0, 6.0).contains(x, y) {
                st.dragging_master_vol = true;
                let ratio = ((x - st.rc_master_vol_bar.x) / st.rc_master_vol_bar.w.max(1.0)).clamp(0.0, 1.0);
                st.audio.set_volume((ratio * 100.0).round() as i32);
            } else if st.rc_music_mute_icon.contains(x, y) {
                st.audio.toggle_music_mute(&cur.app_id);
            } else if st.rc_music_vol_pct.contains(x, y) {
                st.vol_edit_target = Some((true, String::new()));
            } else if st.rc_music_vol_bar.inflate(0.0, 6.0).contains(x, y) {
                st.dragging_music_vol = true;
                let ratio = ((x - st.rc_music_vol_bar.x) / st.rc_music_vol_bar.w.max(1.0)).clamp(0.0, 1.0);
                st.audio.set_music_volume((ratio * 100.0).round() as i32, &cur.app_id);
            } else if st.rc_pomo_btn.contains(x, y) {
                st.pomo_running = !st.pomo_running;
                st.pomo_last_tick = Instant::now();
                if st.pomo_running && st.pomo_remaining_sec <= 0 {
                    st.pomo_remaining_sec = cfg.pomodoro_minutes * 60;
                }
            } else if st.rc_settings_btn.contains(x, y) {
                st.open_settings();
            } else if st.rc_vault_pill.contains(x, y) {
                st.expanded_page = 1;
            } else if st.rc_watchdog_pill.contains(x, y) {
                if st.watchdog.is_countdown_active {
                    st.watchdog.cancel_countdown();
                } else {
                    st.watchdog.is_watchdog_armed = !st.watchdog.is_watchdog_armed;
                }
            } else if st.rc_dock_add.contains(x, y) {
                if let Ok(mut c) = st.cfg.lock() {
                    c.pinned_apps.push(PinnedAppItem {
                        name: "Calc".to_string(),
                        target_path: r"C:\Windows\System32\calc.exe".to_string(),
                        kind: "app".to_string(),
                    });
                    save_config_debounced(&c);
                }
            } else {
                for &(tr, idx) in &st.rc_dock_tiles {
                    if tr.contains(x, y) {
                        if let Some(app) = cfg.pinned_apps.get(idx) {
                            shell_open(&app.target_path, "");
                        }
                        break;
                    }
                }
            }
            render_island(st);
            return LRESULT(0);
        }
        WM_LBUTTONUP => {
            if st.resizing_lctrl {
                st.resizing_lctrl = false;
                let c = st.cfg.lock().unwrap().clone();
                save_config_debounced(&c);
            }
            st.dragging_master_vol = false;
            st.dragging_music_vol = false;
            st.dragging_seek = false;
            return LRESULT(0);
        }
        WM_MBUTTONDOWN => {
            let is_fs = st.poll_state.lock().unwrap().is_fullscreen_game;
            if is_fs {
                return LRESULT(0);
            }
            if st.lctrl_held {
                if let Ok(mut c) = st.cfg.lock() {
                    c.idle_width = 310;
                    c.idle_height = 36;
                    c.expanded_width = 520;
                    c.expanded_height = 224;
                    c.ui_scale_percent = 100;
                    save_config_debounced(&c);
                }
                st.reposition_to_monitor();
                render_island(st);
            }
            return LRESULT(0);
        }
        WM_RBUTTONDOWN => {
            if is_recent_menu_interaction(180) {
                return LRESULT(0);
            }
            let is_fs = st.poll_state.lock().unwrap().is_fullscreen_game;
            if is_fs {
                return LRESULT(0);
            }
            let x = (lparam.0 & 0xFFFF) as i16 as f32;
            let y = ((lparam.0 >> 16) & 0xFFFF) as i16 as f32;
            let pt = POINT {
                x: st.win_x + x as i32,
                y: st.win_y + y as i32,
            };
            if st.mode != IslandMode::Expanded {
                st.open_settings();
            } else {
                st.show_player_selection_menu(pt);
            }
            return LRESULT(0);
        }
        WM_MOUSEWHEEL => {
            let is_fs = st.poll_state.lock().unwrap().is_fullscreen_game;
            if is_fs {
                return LRESULT(0);
            }
            let delta = ((wparam.0 >> 16) as i16).signum() as i32;
            if st.lctrl_held {
                if let Ok(mut c) = st.cfg.lock() {
                    c.ui_scale_percent = (c.ui_scale_percent + delta * 5).clamp(80, 150);
                    save_config_debounced(&c);
                }
                st.reposition_to_monitor();
                render_island(st);
            } else if st.mode == IslandMode::Expanded {
                let total = st.cfg.lock().unwrap().pinned_apps.len();
                if total > 1 {
                    st.dock_scroll = (st.dock_scroll as isize - delta as isize)
                        .rem_euclid(total as isize) as usize;
                    render_island(st);
                }
            }
            return LRESULT(0);
        }
        WM_CHAR => {
            if let Some((is_music, ref mut buf)) = st.vol_edit_target {
                let ch = wparam.0 as u8 as char;
                if ch == '\r' {
                    if let Ok(v) = buf.parse::<i32>() {
                        if is_music {
                            let app_id = st.poll_state.lock().unwrap().current.app_id.clone();
                            st.audio.set_music_volume(v.clamp(0, 100), &app_id);
                        } else {
                            st.audio.set_volume(v.clamp(0, 100));
                        }
                    }
                    st.vol_edit_target = None;
                    render_island(st);
                } else if ch == '\u{8}' {
                    buf.pop();
                    render_island(st);
                } else if ch.is_ascii_digit() && buf.len() < 3 {
                    buf.push(ch);
                    render_island(st);
                }
                return LRESULT(0);
            }
        }
        WM_KEYDOWN => {
            if wparam.0 as u16 == VK_ESCAPE.0 && st.vol_edit_target.is_some() {
                st.vol_edit_target = None;
                render_island(st);
                return LRESULT(0);
            }
        }
        WM_DESTROY => {
            let _ = KillTimer(hwnd, TIMER_FRAME);
            let _ = KillTimer(hwnd, TIMER_POLL_BG);
            let _ = KillTimer(hwnd, TIMER_COLLAPSE);
            set_high_res_timer(false, &mut st.high_res_timer);
            st.stop_flag.store(true, Ordering::SeqCst);
            st.audio.stop();
            st.media.stop();
            st.favs.stop();
            st.telemetry.stop();
            SetWindowLongPtrW(hwnd, GWLP_USERDATA, 0);
            let _ = Box::from_raw(ptr);
            PostQuitMessage(0);
            return LRESULT(0);
        }
        _ => {}
    }
    DefWindowProcW(hwnd, msg, wparam, lparam)
}
