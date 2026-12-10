#![windows_subsystem = "windows"]

mod audio;
mod background;
mod config;
mod favorites;
mod gfx;
mod media;
mod players;
mod sensors;
mod sound;
mod telemetry;
mod theme;
mod ui_island;
mod ui_menu;
mod ui_settings;
mod ui_update;
mod updater;
mod vault;
mod watchdog;
mod win32;

use windows::core::PCWSTR;
use windows::Win32::Foundation::{ERROR_ALREADY_EXISTS, GetLastError};
use windows::Win32::System::Com::{CoInitializeEx, CoUninitialize, COINIT_APARTMENTTHREADED};
use windows::Win32::System::Threading::CreateMutexW;

fn main() {
    win32::enable_per_monitor_v2_dpi();

    // Single-instance guard (1:1 with C# Program.Main)
    let mutex_name = win32::to_wide("Global\\DynamicIslandWinSingleInstanceMutex");
    let _mutex_handle = unsafe {
        let h = CreateMutexW(None, true, PCWSTR(mutex_name.as_ptr())).ok();
        if GetLastError() == ERROR_ALREADY_EXISTS {
            return;
        }
        h
    };

    unsafe {
        let _ = CoInitializeEx(None, COINIT_APARTMENTTHREADED);
    }

    ui_island::run_island_app();

    unsafe {
        CoUninitialize();
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn test_config_roundtrip_and_version() {
        assert_eq!(config::CURRENT_VERSION_STR, "4.0.0");
        let cfg = config::IslandConfigData::default();
        let json = serde_json::to_string(&cfg).unwrap();
        let back: config::IslandConfigData = serde_json::from_str(&json).unwrap();
        assert_eq!(back.idle_width, 310);
        assert_eq!(back.expanded_width, 520);
        assert_eq!(back.fullscreen_mode, "Неоновая телеметрия");
    }

    #[test]
    fn test_game_mode_ctrl_ignored() {
        // In fullscreen Game Mode, Ctrl/Alt ghost-exit modifier MUST always return false
        assert!(!win32::is_modifier_held_for_ghost_exit(true));
    }

    #[test]
    fn test_strict_smtc_player_matching_no_opera_hijack() {
        let opera = media::MediaSessionSnapshot {
            app_id: "OperaSoftware.OperaStable".to_string(),
            display_app_name: "Opera".to_string(),
            title: "Spotify Chill Playlist - YouTube".to_string(),
            has_live_session: true,
            ..Default::default()
        };
        let desktop_spotify = players::DiscoveredMusicPlayer {
            id: "spotify".to_string(),
            display_name: "Spotify".to_string(),
            launch_target: r"C:\Users\u\AppData\Roaming\Spotify\Spotify.exe".to_string(),
            launch_args: String::new(),
            icon_source_path: String::new(),
            is_web_fallback: false,
            is_last_used: false,
            match_keywords: vec!["spotify".to_string()],
        };
        let desktop_yandex = players::DiscoveredMusicPlayer {
            id: "yandex_music".to_string(),
            display_name: "Яндекс Музыка".to_string(),
            launch_target: r"C:\Users\u\AppData\Local\Programs\YandexMusic\Яндекс Музыка.exe".to_string(),
            launch_args: String::new(),
            icon_source_path: String::new(),
            is_web_fallback: false,
            is_last_used: false,
            match_keywords: vec!["яндекс".to_string(), "ru.yandex.desktop.music".to_string()],
        };
        let real_yandex = media::MediaSessionSnapshot {
            app_id: "ru.yandex.desktop.music".to_string(),
            display_app_name: "Яндекс Музыка".to_string(),
            title: "Track 1".to_string(),
            has_live_session: true,
            ..Default::default()
        };

        assert!(!players::does_smtc_session_match_player(&opera, &desktop_spotify));
        assert!(!players::does_smtc_session_match_player(&opera, &desktop_yandex));
        assert!(players::does_smtc_session_match_player(&real_yandex, &desktop_yandex));
        assert!(!players::does_smtc_session_match_player(&real_yandex, &desktop_spotify));
    }

    #[test]
    fn test_update_version_parsing() {
        assert_eq!(updater::UpdateManager::parse_version("4.0.0"), Some((4, 0, 0)));
        assert_eq!(updater::UpdateManager::parse_version("v3.6.10"), Some((3, 6, 10)));
        assert!(updater::UpdateManager::parse_version("4.0.0") > updater::UpdateManager::parse_version("3.6.10"));
    }
}

