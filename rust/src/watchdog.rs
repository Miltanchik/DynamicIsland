use std::process::Command;
use windows::Win32::System::Power::SetSuspendState;

pub struct DownloadWatchdogService {
    pub current_down_mbps: f32,
    pub average_down_mbps: f32,
    pub session_downloaded_mb: f32,
    pub is_active_download_detected: bool,
    pub is_watchdog_armed: bool,
    pub is_countdown_active: bool,
    pub countdown_remaining_sec: i32,
    high_sec: f32,
    low_sec: f32,
}

impl Default for DownloadWatchdogService {
    fn default() -> Self {
        Self {
            current_down_mbps: 0.0,
            average_down_mbps: 0.0,
            session_downloaded_mb: 0.0,
            is_active_download_detected: false,
            is_watchdog_armed: false,
            is_countdown_active: false,
            countdown_remaining_sec: 0,
            high_sec: 0.0,
            low_sec: 0.0,
        }
    }
}

impl DownloadWatchdogService {
    pub fn update_traffic_sample(&mut self, down_kbps: i32, dt_sec: f32, threshold_mbps: i32) {
        let mbps = (down_kbps.max(0) as f32) / 1024.0;
        self.current_down_mbps = mbps;
        self.average_down_mbps = self.average_down_mbps * 0.8 + mbps * 0.2;
        if mbps > 0.05 {
            self.session_downloaded_mb += mbps * dt_sec;
        }

        let thresh = threshold_mbps.max(1) as f32;
        if mbps >= thresh {
            self.high_sec += dt_sec;
            self.low_sec = 0.0;
            if self.high_sec >= 5.0 {
                self.is_active_download_detected = true;
            }
        } else if mbps < 0.15 {
            self.high_sec = 0.0;
            if self.is_active_download_detected {
                self.low_sec += dt_sec;
                if self.low_sec >= 25.0 {
                    self.is_active_download_detected = false;
                    if self.is_watchdog_armed && !self.is_countdown_active {
                        self.is_countdown_active = true;
                        self.countdown_remaining_sec = 15;
                    }
                }
            }
        } else {
            self.low_sec = 0.0;
        }
    }

    pub fn tick_countdown_second(&mut self, action: &str) -> bool {
        if !self.is_countdown_active {
            return false;
        }
        self.countdown_remaining_sec -= 1;
        if self.countdown_remaining_sec <= 0 {
            self.is_countdown_active = false;
            self.is_watchdog_armed = false;
            Self::execute_power_action(action);
            return true;
        }
        false
    }

    pub fn cancel_countdown(&mut self) {
        self.is_countdown_active = false;
        self.countdown_remaining_sec = 0;
        self.low_sec = 0.0;
    }

    pub fn execute_power_action(action: &str) {
        match action {
            "Гибернация" => unsafe {
                let _ = SetSuspendState(true, false, false);
            },
            "Выключение" => {
                let _ = Command::new("shutdown.exe").args(["/s", "/t", "0"]).spawn();
            }
            _ => unsafe {
                let _ = SetSuspendState(false, false, false);
            },
        }
    }
}
