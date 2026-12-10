use crate::audio::CoreAudioBridge;
use crate::config::{save_config_debounced, IslandConfigData};
use crate::media::{is_browser_app_id, MediaSessionSnapshot, MultiPlayerMediaController};
use crate::sensors::try_query_process_name_fast;
use crate::win32::{
    enforce_minimized_no_focus, force_foreground_window, send_media_play_pause, shell_open,
    to_wide,
};
use std::path::Path;
use std::process::Command;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::Arc;
use std::time::{Duration, Instant};
use windows::core::PCWSTR;
use windows::Win32::Foundation::{BOOL, HWND, LPARAM, WPARAM};
use windows::Win32::UI::WindowsAndMessaging::{
    EnumChildWindows, EnumWindows, GetClassNameW, GetForegroundWindow, GetWindowThreadProcessId,
    IsIconic, IsWindow, IsWindowVisible, PostMessageW, SendMessageTimeoutW, SMTO_ABORTIFHUNG,
    WM_APPCOMMAND, WM_KEYDOWN, WM_KEYUP,
};

#[derive(Debug, Clone)]
pub struct DiscoveredMusicPlayer {
    pub id: String,
    pub display_name: String,
    pub launch_target: String,
    pub launch_args: String,
    pub icon_source_path: String,
    pub is_web_fallback: bool,
    pub is_last_used: bool,
    pub match_keywords: Vec<String>,
}

struct CatalogSpec {
    id: &'static str,
    name: &'static str,
    exe_candidates: &'static [&'static str],
    uwp_prefixes: &'static [&'static str],
    uwp_entry: &'static str,
    web_url: &'static str,
    keywords: &'static [&'static str],
}

const CATALOG: &[CatalogSpec] = &[
    CatalogSpec {
        id: "yandex_music",
        name: "Яндекс Музыка",
        exe_candidates: &[
            r"%LOCALAPPDATA%\Programs\YandexMusic\Яндекс Музыка.exe",
            r"%LOCALAPPDATA%\Programs\YandexMusic\YandexMusic.exe",
        ],
        uwp_prefixes: &["Yandex.Music_"],
        uwp_entry: "App",
        web_url: "https://music.yandex.ru",
        keywords: &[
            "яндекс",
            "yandexmusic",
            "yandex.music",
            "music.yandex",
            "ru.yandex.desktop.music",
        ],
    },
    CatalogSpec {
        id: "spotify",
        name: "Spotify",
        exe_candidates: &[
            r"%APPDATA%\Spotify\Spotify.exe",
            r"%LOCALAPPDATA%\Microsoft\WindowsApps\Spotify.exe",
        ],
        uwp_prefixes: &["SpotifyAB.SpotifyMusic_"],
        uwp_entry: "Spotify",
        web_url: "https://open.spotify.com",
        keywords: &["spotify"],
    },
    CatalogSpec {
        id: "vk_music",
        name: "VK Музыка",
        exe_candidates: &[
            r"%LOCALAPPDATA%\Programs\vk-music\VK Музыка.exe",
            r"%LOCALAPPDATA%\Programs\VK Music\VK Music.exe",
            r"%LOCALAPPDATA%\Programs\vkmusic\VKMusic.exe",
        ],
        uwp_prefixes: &[],
        uwp_entry: "App",
        web_url: "https://vkmusic.vk.com",
        keywords: &["vkmusic", "vk музыка", "vk music", "vk.com"],
    },
    CatalogSpec {
        id: "youtube_music",
        name: "YouTube Music",
        exe_candidates: &[
            r"%LOCALAPPDATA%\Programs\youtube-music\YouTube Music.exe",
            r"%LOCALAPPDATA%\Programs\YouTube Music Desktop App\YouTube Music Desktop App.exe",
        ],
        uwp_prefixes: &[],
        uwp_entry: "App",
        web_url: "https://music.youtube.com",
        keywords: &["youtube music", "youtube-music", "music.youtube"],
    },
    CatalogSpec {
        id: "soundcloud",
        name: "SoundCloud",
        exe_candidates: &[r"%LOCALAPPDATA%\Programs\SoundCloud\SoundCloud.exe"],
        uwp_prefixes: &["SoundCloud."],
        uwp_entry: "App",
        web_url: "https://soundcloud.com/discover",
        keywords: &["soundcloud"],
    },
    CatalogSpec {
        id: "apple_music",
        name: "Apple Music",
        exe_candidates: &[
            r"%LOCALAPPDATA%\Microsoft\WindowsApps\AppleMusic.exe",
            r"%ProgramFiles%\iTunes\iTunes.exe",
            r"%ProgramFiles(x86)%\iTunes\iTunes.exe",
        ],
        uwp_prefixes: &["AppleInc.AppleMusicWin_", "AppleInc.iTunes_"],
        uwp_entry: "App",
        web_url: "https://music.apple.com",
        keywords: &["applemusic", "itunes", "apple music"],
    },
    CatalogSpec {
        id: "aimp",
        name: "AIMP",
        exe_candidates: &[
            r"%ProgramFiles%\AIMP\AIMP.exe",
            r"%ProgramFiles(x86)%\AIMP\AIMP.exe",
            r"%LOCALAPPDATA%\Programs\AIMP\AIMP.exe",
        ],
        uwp_prefixes: &[],
        uwp_entry: "",
        web_url: "",
        keywords: &["aimp"],
    },
    CatalogSpec {
        id: "foobar2000",
        name: "foobar2000",
        exe_candidates: &[
            r"%ProgramFiles%\foobar2000\foobar2000.exe",
            r"%ProgramFiles(x86)%\foobar2000\foobar2000.exe",
        ],
        uwp_prefixes: &[],
        uwp_entry: "",
        web_url: "",
        keywords: &["foobar2000", "foobar"],
    },
    CatalogSpec {
        id: "musicbee",
        name: "MusicBee",
        exe_candidates: &[
            r"%ProgramFiles%\MusicBee\MusicBee.exe",
            r"%ProgramFiles(x86)%\MusicBee\MusicBee.exe",
        ],
        uwp_prefixes: &[],
        uwp_entry: "",
        web_url: "",
        keywords: &["musicbee"],
    },
    CatalogSpec {
        id: "wmp",
        name: "Медиаплеер Windows",
        exe_candidates: &[r"%ProgramFiles%\Windows Media Player\wmplayer.exe"],
        uwp_prefixes: &["Microsoft.ZuneMusic_"],
        uwp_entry: "Microsoft.ZuneMusic",
        web_url: "",
        keywords: &["zunemusic", "wmplayer", "music.ui"],
    },
];

static LAUNCH_IN_FLIGHT: AtomicBool = AtomicBool::new(false);

fn expand_env(raw: &str) -> String {
    let mut out = raw.to_string();
    for var in [
        "LOCALAPPDATA",
        "APPDATA",
        "ProgramFiles",
        "ProgramFiles(x86)",
        "USERPROFILE",
    ] {
        let token = format!("%{}%", var);
        if out.contains(&token) {
            if let Ok(val) = std::env::var(var) {
                out = out.replace(&token, &val);
            }
        }
    }
    out
}

fn find_uwp_pfn(prefixes: &[&str]) -> Option<String> {
    if prefixes.is_empty() {
        return None;
    }
    let local = std::env::var("LOCALAPPDATA").ok()?;
    let pkg_dir = Path::new(&local).join("Packages");
    let entries = std::fs::read_dir(pkg_dir).ok()?;
    for e in entries.flatten() {
        let name = e.file_name().to_string_lossy().to_string();
        for pref in prefixes {
            if name.to_lowercase().starts_with(&pref.to_lowercase()) {
                return Some(name);
            }
        }
    }
    None
}

pub fn discover_players(cfg: &IslandConfigData) -> Vec<DiscoveredMusicPlayer> {
    let mut local_list = Vec::new();
    let mut web_list = Vec::new();

    for spec in CATALOG {
        let mut found_exe: Option<String> = None;
        for cand in spec.exe_candidates {
            let p = expand_env(cand);
            if Path::new(&p).is_file() {
                found_exe = Some(p);
                break;
            }
        }

        let is_last = !cfg.last_used_music_player_id.is_empty()
            && cfg
                .last_used_music_player_id
                .eq_ignore_ascii_case(spec.id);

        if let Some(exe) = found_exe {
            local_list.push(DiscoveredMusicPlayer {
                id: spec.id.to_string(),
                display_name: spec.name.to_string(),
                icon_source_path: exe.clone(),
                launch_target: exe,
                launch_args: String::new(),
                is_web_fallback: false,
                is_last_used: is_last,
                match_keywords: spec.keywords.iter().map(|s| s.to_string()).collect(),
            });
        } else if let Some(pfn) = find_uwp_pfn(spec.uwp_prefixes) {
            let target = format!("shell:AppsFolder\\{}!{}", pfn, spec.uwp_entry);
            local_list.push(DiscoveredMusicPlayer {
                id: spec.id.to_string(),
                display_name: spec.name.to_string(),
                icon_source_path: String::new(),
                launch_target: target,
                launch_args: String::new(),
                is_web_fallback: false,
                is_last_used: is_last,
                match_keywords: spec.keywords.iter().map(|s| s.to_string()).collect(),
            });
        } else if !spec.web_url.is_empty() {
            web_list.push(DiscoveredMusicPlayer {
                id: spec.id.to_string(),
                display_name: format!("{} (веб)", spec.name),
                icon_source_path: String::new(),
                launch_target: spec.web_url.to_string(),
                launch_args: String::new(),
                is_web_fallback: true,
                is_last_used: is_last,
                match_keywords: spec.keywords.iter().map(|s| s.to_string()).collect(),
            });
        }
    }

    local_list.sort_by_key(|p| !p.is_last_used);
    local_list.extend(web_list);
    local_list
}

/// Strict 1:1 SMTC session matching (prevents Opera/browser from ever matching desktop Yandex/Spotify!)
pub fn does_smtc_session_match_player(
    session: &MediaSessionSnapshot,
    player: &DiscoveredMusicPlayer,
) -> bool {
    if !session.has_live_session {
        return false;
    }
    let app_id_low = session.app_id.to_lowercase();
    let app_name_low = session.display_app_name.to_lowercase();
    let title_low = session.title.to_lowercase();

    if !player.is_web_fallback {
        let target_is_browser = is_browser_app_id(&player.id)
            || is_browser_app_id(&player.display_name)
            || is_browser_app_id(&player.launch_target);
        if !target_is_browser && is_browser_app_id(&session.app_id) {
            return false;
        }

        let identity = format!("{} {}", app_id_low, app_name_low);
        for kw in &player.match_keywords {
            if !kw.is_empty() && identity.contains(&kw.to_lowercase()) {
                return true;
            }
        }
        if player.launch_target.to_lowercase().ends_with(".exe") {
            if let Some(stem) = Path::new(&player.launch_target)
                .file_stem()
                .and_then(|s| s.to_str())
            {
                let stem_low = stem.to_lowercase();
                if !stem_low.is_empty() && stem_low != "explorer" && identity.contains(&stem_low) {
                    return true;
                }
            }
        }
        if !player.display_name.is_empty() && identity.contains(&player.display_name.to_lowercase())
        {
            return true;
        }
        return false;
    }

    let web_comb = format!("{} {} {}", app_id_low, app_name_low, title_low);
    for kw in &player.match_keywords {
        if !kw.is_empty() && web_comb.contains(&kw.to_lowercase()) {
            return true;
        }
    }
    false
}

pub fn is_window_responsive(hwnd: HWND) -> bool {
    unsafe {
        if hwnd.0.is_null() || !IsWindow(hwnd).as_bool() {
            return false;
        }
        let mut res: usize = 0;
        SendMessageTimeoutW(hwnd, 0, WPARAM(0), LPARAM(0), SMTO_ABORTIFHUNG, 220, Some(&mut res)).0
            != 0
    }
}

struct FindWinCtx {
    keywords: Vec<String>,
    found_top: HWND,
    found_render: HWND,
}

unsafe extern "system" fn enum_render_cb(hwnd: HWND, lparam: LPARAM) -> BOOL {
    let out = &mut *(lparam.0 as *mut HWND);
    let mut cls = [0u16; 128];
    let len = GetClassNameW(hwnd, &mut cls) as usize;
    let s = String::from_utf16_lossy(&cls[..len]);
    if s.contains("Chrome_RenderWidgetHostHWND") || s.contains("Intermediate D3D Window") {
        *out = hwnd;
        return BOOL(0);
    }
    BOOL(1)
}

unsafe extern "system" fn enum_player_win_cb(hwnd: HWND, lparam: LPARAM) -> BOOL {
    let ctx = &mut *(lparam.0 as *mut FindWinCtx);
    if !IsWindowVisible(hwnd).as_bool() && !IsIconic(hwnd).as_bool() {
        return BOOL(1);
    }
    let mut pid = 0u32;
    GetWindowThreadProcessId(hwnd, Some(&mut pid));
    if pid == 0 {
        return BOOL(1);
    }
    let proc_name = try_query_process_name_fast(pid)
        .unwrap_or_default()
        .to_lowercase();
    if proc_name.is_empty() {
        return BOOL(1);
    }
    if ctx.keywords.iter().any(|k| !k.is_empty() && proc_name.contains(k)) {
        ctx.found_top = hwnd;
        let mut render = HWND::default();
        let _ = EnumChildWindows(
            hwnd,
            Some(enum_render_cb),
            LPARAM(&mut render as *mut HWND as isize),
        );
        ctx.found_render = render;
        return BOOL(0);
    }
    BOOL(1)
}

pub fn find_player_window_by_keywords(keywords: &[String]) -> (HWND, HWND) {
    let mut ctx = FindWinCtx {
        keywords: keywords.iter().map(|s| s.to_lowercase()).collect(),
        found_top: HWND::default(),
        found_render: HWND::default(),
    };
    unsafe {
        let _ = EnumWindows(
            Some(enum_player_win_cb),
            LPARAM(&mut ctx as *mut FindWinCtx as isize),
        );
    }
    (ctx.found_top, ctx.found_render)
}

pub fn activate_player_window_async(snap: MediaSessionSnapshot) {
    if !snap.has_live_session {
        return;
    }
    std::thread::spawn(move || {
        let mut kws = Vec::new();
        let stem = snap
            .app_id
            .rsplit(|c| c == '\\' || c == '/' || c == '!')
            .next()
            .unwrap_or(&snap.app_id)
            .trim_end_matches(".exe")
            .to_lowercase();
        if !stem.is_empty() {
            kws.push(stem);
        }
        let disp = snap.display_app_name.to_lowercase();
        if disp.contains("яндекс") {
            kws.push("яндекс музыка".to_string());
            kws.push("yandexmusic".to_string());
        } else if !disp.is_empty() {
            kws.push(disp);
        }
        let (top, _) = find_player_window_by_keywords(&kws);
        if !top.0.is_null() {
            let _ = force_foreground_window(top);
        }
    });
}

fn is_chromium_or_electron(p: &DiscoveredMusicPlayer) -> bool {
    let comb = format!(
        "{} {} {}",
        p.id.to_lowercase(),
        p.display_name.to_lowercase(),
        p.launch_target.to_lowercase()
    );
    [
        "yandex",
        "яндекс",
        "spotify",
        "vk",
        "youtube",
        "deezer",
        "tidal",
        "soundcloud",
        "apple",
        "chrome",
        "edge",
        "opera",
        "brave",
    ]
    .iter()
    .any(|k| comb.contains(k))
}

fn start_player_process(player: &DiscoveredMusicPlayer) -> bool {
    let target = player.launch_target.trim();
    if target.is_empty() {
        return false;
    }
    if target.to_lowercase().starts_with("shell:") {
        return shell_open("explorer.exe", target);
    }
    if player.is_web_fallback || target.contains("://") {
        return shell_open(target, "");
    }
    let mut args = player.launch_args.clone();
    if is_chromium_or_electron(player) && target.to_lowercase().ends_with(".exe") {
        if !args.contains("CalculateNativeWinOcclusion") {
            if !args.is_empty() {
                args.push(' ');
            }
            args.push_str("--disable-features=CalculateNativeWinOcclusion");
        }
    }
    let mut cmd = Command::new(target);
    if !args.is_empty() {
        for part in args.split_whitespace() {
            cmd.arg(part);
        }
    }
    if let Some(dir) = Path::new(target).parent() {
        if dir.is_dir() {
            cmd.current_dir(dir);
        }
    }
    cmd.spawn().is_ok() || shell_open(target, &args)
}

/// Strictly launch/focus the chosen player without ever touching or playing another SMTC session (e.g. Opera)
pub fn launch_or_open_player_normal_async(
    player: DiscoveredMusicPlayer,
    mut cfg: IslandConfigData,
    media: Arc<MultiPlayerMediaController>,
    on_wake: impl Fn() + Send + 'static,
) {
    cfg.last_used_music_player_id = player.id.clone();
    cfg.last_used_music_player_name = player.display_name.clone();
    if !player.is_web_fallback && player.launch_target.to_lowercase().ends_with(".exe") {
        cfg.last_used_music_player_path = player.launch_target.clone();
    }
    save_config_debounced(&cfg);
    media.expect_launched_player(player.clone(), 20_000);

    std::thread::spawn(move || {
        if LAUNCH_IN_FLIGHT.swap(true, Ordering::SeqCst) {
            return;
        }
        struct ResetGuard;
        impl Drop for ResetGuard {
            fn drop(&mut self) {
                LAUNCH_IN_FLIGHT.store(false, Ordering::SeqCst);
            }
        }
        let _guard = ResetGuard;

        if !player.is_web_fallback {
            let (existing_top, _) = find_player_window_by_keywords(&player.match_keywords);
            if !existing_top.0.is_null() {
                let _ = force_foreground_window(existing_top);
                let (sessions, _, _) = media.query_all_players(true);
                if let Some(m) = sessions
                    .iter()
                    .find(|s| does_smtc_session_match_player(s, &player))
                {
                    media.select_player_by_app_id(&m.app_id);
                }
                on_wake();
                return;
            }
        }

        if !start_player_process(&player) {
            return;
        }

        let start = Instant::now();
        let mut focused = false;
        while start.elapsed() < Duration::from_secs(10) {
            std::thread::sleep(Duration::from_millis(250));
            let (sessions, _, _) = media.query_all_players(true);
            if let Some(m) = sessions
                .iter()
                .find(|s| does_smtc_session_match_player(s, &player))
            {
                media.select_player_by_app_id(&m.app_id);
                on_wake();
                return;
            }
            if !player.is_web_fallback && !focused {
                let (wh, _) = find_player_window_by_keywords(&player.match_keywords);
                if !wh.0.is_null() && is_window_responsive(wh) {
                    std::thread::sleep(Duration::from_millis(300));
                    let _ = force_foreground_window(wh);
                    focused = true;
                    on_wake();
                }
            }
        }
        on_wake();
    });
}

/// Launch closed player (minimized after GPU init) & auto-play ONLY once its own SMTC session appears
pub fn launch_player_and_auto_play_async(
    player: DiscoveredMusicPlayer,
    mut cfg: IslandConfigData,
    media: Arc<MultiPlayerMediaController>,
    audio: Arc<CoreAudioBridge>,
    command: String,
    on_wake: impl Fn() + Send + 'static,
) {
    cfg.last_used_music_player_id = player.id.clone();
    cfg.last_used_music_player_name = player.display_name.clone();
    save_config_debounced(&cfg);
    media.expect_launched_player(player.clone(), 20_000);
    let saved_fg_raw = unsafe { GetForegroundWindow().0 as isize };

    std::thread::spawn(move || {
        let saved_fg = HWND(saved_fg_raw as *mut std::ffi::c_void);
        if LAUNCH_IN_FLIGHT.swap(true, Ordering::SeqCst) {
            return;
        }
        struct ResetGuard;
        impl Drop for ResetGuard {
            fn drop(&mut self) {
                LAUNCH_IN_FLIGHT.store(false, Ordering::SeqCst);
            }
        }
        let _guard = ResetGuard;

        // First check if THIS player ALREADY has a matching SMTC session (strict match only!)
        let (init_sessions, _, _) = media.query_all_players(true);
        if let Some(m) = init_sessions
            .iter()
            .find(|s| does_smtc_session_match_player(s, &player))
        {
            media.select_player_by_app_id(&m.app_id);
            if !m.is_playing {
                media.enqueue_transport(crate::media::TransportCmd::Play {
                    app_id: m.app_id.clone(),
                });
            }
            on_wake();
            return;
        }

        let (existing_win, existing_render) = if !player.is_web_fallback {
            find_player_window_by_keywords(&player.match_keywords)
        } else {
            (HWND::default(), HWND::default())
        };

        if existing_win.0.is_null() {
            if !start_player_process(&player) {
                return;
            }
        }

        let start = Instant::now();
        let mut app_cmd_sent = false;
        let mut minimized = false;
        let mut ready_at: Option<Instant> = None;

        while start.elapsed() < Duration::from_secs(14) {
            std::thread::sleep(Duration::from_millis(320));
            let (sessions, _, _) = media.query_all_players(true);
            if let Some(m) = sessions
                .iter()
                .find(|s| does_smtc_session_match_player(s, &player))
            {
                media.select_player_by_app_id(&m.app_id);
                if !m.is_playing {
                    media.enqueue_transport(crate::media::TransportCmd::Play {
                        app_id: m.app_id.clone(),
                    });
                }
                if !player.is_web_fallback && !minimized {
                    let (fh, _) = find_player_window_by_keywords(&player.match_keywords);
                    if !fh.0.is_null() {
                        enforce_minimized_no_focus(fh, saved_fg);
                    }
                }
                on_wake();
                return;
            }

            if !player.is_web_fallback {
                if audio.is_any_audio_session_active_for_keywords(&player.match_keywords) {
                    if !minimized {
                        let (fh, _) = find_player_window_by_keywords(&player.match_keywords);
                        if !fh.0.is_null() {
                            enforce_minimized_no_focus(fh, saved_fg);
                        }
                    }
                    on_wake();
                    return;
                }

                let (wh, wr) = if !existing_win.0.is_null() {
                    (existing_win, existing_render)
                } else {
                    find_player_window_by_keywords(&player.match_keywords)
                };
                if !wh.0.is_null() && is_window_responsive(wh) {
                    let t0 = *ready_at.get_or_insert_with(Instant::now);
                    if !app_cmd_sent && t0.elapsed() >= Duration::from_millis(2000) {
                        app_cmd_sent = true;
                        let app_cmd: isize = match command.as_str() {
                            "next" => 11 << 16,
                            "prev" => 12 << 16,
                            _ => 46 << 16, // APPCOMMAND_MEDIA_PLAY
                        };
                        unsafe {
                            let _ = PostMessageW(wh, WM_APPCOMMAND, WPARAM(wh.0 as usize), LPARAM(app_cmd));
                        }
                    } else if app_cmd_sent && t0.elapsed() >= Duration::from_millis(4500) && command == "play" {
                        let tgt = if !wr.0.is_null() { wr } else { wh };
                        unsafe {
                            let _ = PostMessageW(tgt, WM_KEYDOWN, WPARAM(0x20), LPARAM((0x39 << 16) | 1));
                            let _ = PostMessageW(tgt, WM_KEYUP, WPARAM(0x20), LPARAM((0xC000_0001u32 | (0x39 << 16)) as isize));
                        }
                        if sessions.is_empty() {
                            send_media_play_pause();
                        }
                    }
                    if !minimized && app_cmd_sent && t0.elapsed() >= Duration::from_millis(2400) {
                        enforce_minimized_no_focus(wh, saved_fg);
                        minimized = true;
                    }
                }
            }
        }
        on_wake();
    });
}

#[allow(dead_code)]
pub fn _keep_pcwstr(_: PCWSTR) {
    let _ = to_wide;
}
