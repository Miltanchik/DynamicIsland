use crate::audio::CoreAudioBridge;
use crate::media::MultiPlayerMediaController;
use once_cell::sync::Lazy;
use std::collections::HashMap;
use std::path::Path;
use std::sync::atomic::Ordering;
use std::sync::Mutex;
use std::time::{Duration, Instant};
use windows::core::PWSTR;
use windows::Win32::Foundation::{CloseHandle, HWND, RECT};
use windows::Win32::Graphics::Gdi::{
    GetMonitorInfoW, MonitorFromWindow, MONITORINFO, MONITOR_DEFAULTTONEAREST,
};
use windows::Win32::System::Threading::{
    OpenProcess, QueryFullProcessImageNameW, PROCESS_NAME_WIN32,
    PROCESS_QUERY_LIMITED_INFORMATION,
};
use windows::Win32::UI::Shell::{
    SHQueryUserNotificationState, QUNS_RUNNING_D3D_FULL_SCREEN,
};
use windows::Win32::UI::WindowsAndMessaging::{
    GetClassNameW, GetForegroundWindow, GetWindowRect, GetWindowTextW, GetWindowThreadProcessId,
    IsIconic, IsWindow, IsWindowVisible,
};

struct CachedPidInfo {
    proc_name: String,
    full_path: String,
    at: Instant,
}

static PID_CACHE: Lazy<Mutex<HashMap<u32, CachedPidInfo>>> =
    Lazy::new(|| Mutex::new(HashMap::new()));

pub fn try_query_process_path_and_name(pid: u32) -> Option<(String, String)> {
    if pid == 0 {
        return None;
    }
    if let Ok(g) = PID_CACHE.lock() {
        if let Some(c) = g.get(&pid) {
            if c.at.elapsed() < Duration::from_secs(30) {
                return Some((c.full_path.clone(), c.proc_name.clone()));
            }
        }
    }

    unsafe {
        let h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid).ok()?;
        let mut buf = [0u16; 512];
        let mut len = buf.len() as u32;
        let ok = QueryFullProcessImageNameW(
            h,
            PROCESS_NAME_WIN32,
            PWSTR(buf.as_mut_ptr()),
            &mut len,
        )
        .is_ok();
        let _ = CloseHandle(h);
        if !ok || len == 0 {
            return None;
        }
        let full = String::from_utf16_lossy(&buf[..len as usize]);
        let name = Path::new(&full)
            .file_stem()
            .and_then(|s| s.to_str())
            .unwrap_or("")
            .to_string();

        if let Ok(mut g) = PID_CACHE.lock() {
            if g.len() > 256 {
                g.clear();
            }
            g.insert(
                pid,
                CachedPidInfo {
                    proc_name: name.clone(),
                    full_path: full.clone(),
                    at: Instant::now(),
                },
            );
        }
        Some((full, name))
    }
}

pub fn try_query_process_name_fast(pid: u32) -> Option<String> {
    try_query_process_path_and_name(pid).map(|(_, n)| n)
}

fn get_window_class(hwnd: HWND) -> String {
    unsafe {
        let mut buf = [0u16; 128];
        let len = GetClassNameW(hwnd, &mut buf) as usize;
        String::from_utf16_lossy(&buf[..len])
    }
}

fn get_window_title(hwnd: HWND) -> String {
    unsafe {
        let mut buf = [0u16; 256];
        let len = GetWindowTextW(hwnd, &mut buf) as usize;
        String::from_utf16_lossy(&buf[..len])
    }
}

pub fn is_transient_shell_foreground() -> bool {
    unsafe {
        let fg = GetForegroundWindow();
        if fg.0.is_null() {
            return true;
        }
        let cls = get_window_class(fg);
        matches!(
            cls.as_str(),
            "MultitaskingViewFrame"
                | "TaskSwitcherWnd"
                | "ForegroundStaging"
                | "Shell_TrayWnd"
                | "Shell_SecondaryTrayWnd"
                | "NotifyIconOverflowWindow"
        )
    }
}

const NON_GAME_PROCS: &[&str] = &[
    "explorer",
    "chrome",
    "msedge",
    "firefox",
    "opera",
    "brave",
    "vivaldi",
    "yandex",
    "code",
    "devenv",
    "rider64",
    "idea64",
    "discord",
    "telegram",
    "vlc",
    "mpv",
    "potplayer",
    "potplayermini64",
    "mpc-hc64",
    "mpc-be64",
    "spotify",
    "yandexmusic",
    "яндекс музыка",
    "notepad",
    "cmd",
    "powershell",
    "windowsterminal",
    "taskmgr",
    "dynamicislandwin",
];

fn window_covers_monitor(hwnd: HWND) -> bool {
    unsafe {
        let mut rc = RECT::default();
        if GetWindowRect(hwnd, &mut rc).is_err() {
            return false;
        }
        let hmon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        let mut mi = MONITORINFO {
            cbSize: std::mem::size_of::<MONITORINFO>() as u32,
            ..Default::default()
        };
        if !GetMonitorInfoW(hmon, &mut mi).as_bool() {
            return false;
        }
        let m = mi.rcMonitor;
        rc.left <= m.left + 4
            && rc.top <= m.top + 4
            && rc.right >= m.right - 4
            && rc.bottom >= m.bottom - 4
    }
}

/// Returns `(is_fullscreen_game, definite_non_game_foreground)`
pub fn is_foreground_fullscreen_game(our_hwnd: HWND) -> (bool, bool) {
    unsafe {
        let fg = GetForegroundWindow();
        if fg.0.is_null() || fg == our_hwnd || !IsWindow(fg).as_bool() || IsIconic(fg).as_bool() {
            return (false, true);
        }
        if !IsWindowVisible(fg).as_bool() {
            return (false, true);
        }
        let cls = get_window_class(fg);
        if cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" {
            return (false, true);
        }

        let mut pid = 0u32;
        GetWindowThreadProcessId(fg, Some(&mut pid));
        let (full_path, proc_name) = try_query_process_path_and_name(pid)
            .unwrap_or_else(|| (String::new(), String::new()));
        let proc_low = proc_name.to_lowercase();
        let path_low = full_path.to_lowercase();

        if NON_GAME_PROCS.iter().any(|&p| proc_low == p) {
            return (false, true);
        }

        let covers = window_covers_monitor(fg);
        if !covers {
            return (false, true);
        }

        let quns_d3d = SHQueryUserNotificationState()
            .map(|st| st == QUNS_RUNNING_D3D_FULL_SCREEN)
            .unwrap_or(false);

        let game_path_hint = path_low.contains("\\steamapps\\")
            || path_low.contains("\\epic games\\")
            || path_low.contains("\\riot games\\")
            || path_low.contains("\\games\\")
            || path_low.contains("\\ubisoft\\")
            || path_low.contains("\\ea games\\")
            || path_low.contains("\\gog galaxy\\");

        let game_class_hint = cls.contains("UnrealWindow")
            || cls.contains("UnityWndClass")
            || cls.contains("SDL_app")
            || cls.contains("Valve001")
            || cls.contains("GLFW")
            || cls.contains("RiotWindowClass");

        if quns_d3d || game_path_hint || game_class_hint {
            return (true, false);
        }
        (false, false)
    }
}

/// Universal fullscreen video detector (SMTC video + Telegram media viewer + fullscreen browsers/video players)
pub fn is_universal_video_playing(
    our_hwnd: HWND,
    audio: &CoreAudioBridge,
    media: &MultiPlayerMediaController,
) -> bool {
    if media.smtc_video_playing_now.load(Ordering::Relaxed) {
        return true;
    }

    let (local_vid_audio, browser_audio, active_pids) =
        audio.check_active_video_and_browser_audio();

    unsafe {
        let fg = GetForegroundWindow();
        if fg.0.is_null() || fg == our_hwnd || !IsWindowVisible(fg).as_bool() || IsIconic(fg).as_bool() {
            return false;
        }
        let covers = window_covers_monitor(fg);
        if !covers {
            return false;
        }

        let mut pid = 0u32;
        GetWindowThreadProcessId(fg, Some(&mut pid));
        let proc_low = try_query_process_name_fast(pid)
            .unwrap_or_default()
            .to_lowercase();

        // Fullscreen Telegram video / media viewer
        if proc_low == "telegram" {
            let title = get_window_title(fg).to_lowercase();
            if active_pids.contains(&pid) || title.contains("media viewer") || title.is_empty() {
                return true;
            }
        }

        // Dedicated video player in fullscreen with active audio
        if local_vid_audio
            && [
                "vlc",
                "mpv",
                "mpc-hc64",
                "mpc-be64",
                "potplayer",
                "potplayermini64",
                "kmplayer",
                "smplayer",
            ]
            .iter()
            .any(|v| proc_low.contains(v))
        {
            return true;
        }

        // Fullscreen browser playing video / audio (YouTube, Twitch, KinoPoisk, etc.)
        if (browser_audio || media.smtc_browser_playing_now.load(Ordering::Relaxed))
            && [
                "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "yandex", "arc", "zen",
            ]
            .iter()
            .any(|b| proc_low.contains(b))
        {
            return true;
        }
    }

    false
}
