use std::ffi::OsStr;
use std::os::windows::ffi::OsStrExt;
use windows::core::{PCWSTR, PWSTR};
use windows::Win32::Foundation::{BOOL, HWND, LPARAM, POINT, RECT};
use windows::Win32::Graphics::Dwm::{
    DwmSetWindowAttribute, DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_ROUND,
};
use windows::Win32::Graphics::Gdi::{
    EnumDisplayMonitors, EnumDisplaySettingsW, GetMonitorInfoW, MonitorFromPoint,
    DEVMODEW, ENUM_CURRENT_SETTINGS, HDC, HMONITOR, MONITORINFO,
    MONITORINFOEXW, MONITOR_DEFAULTTONEAREST,
};
use windows::Win32::Media::{timeBeginPeriod, timeEndPeriod};
use windows::Win32::System::Power::{GetSystemPowerStatus, SYSTEM_POWER_STATUS};
use windows::Win32::System::Threading::{AttachThreadInput, GetCurrentThreadId};
use windows::Win32::UI::HiDpi::{
    GetDpiForMonitor, GetDpiForWindow, SetProcessDpiAwarenessContext,
    DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2, MDT_EFFECTIVE_DPI,
};
use windows::Win32::UI::Input::KeyboardAndMouse::{
    keybd_event, GetAsyncKeyState, KEYEVENTF_EXTENDEDKEY, KEYEVENTF_KEYUP, VK_LCONTROL,
    VK_MEDIA_NEXT_TRACK, VK_MEDIA_PLAY_PAUSE, VK_MEDIA_PREV_TRACK, VK_MENU, VK_RCONTROL, VK_TAB,
};
use windows::Win32::UI::Shell::ShellExecuteW;
use windows::Win32::UI::WindowsAndMessaging::{
    BringWindowToTop, GetForegroundWindow, GetWindowLongW, GetWindowThreadProcessId, IsIconic,
    IsWindow, SetForegroundWindow, SetWindowLongW, SetWindowPos, ShowWindow, ShowWindowAsync,
    GWL_EXSTYLE, HWND_TOPMOST, SWP_NOACTIVATE, SWP_NOMOVE, SWP_NOSIZE, SWP_NOSENDCHANGING,
    SW_RESTORE, SW_SHOW, SW_SHOWMINNOACTIVE, SW_SHOWNORMAL, WS_EX_LAYERED, WS_EX_NOACTIVATE,
    WS_EX_TOOLWINDOW, WS_EX_TOPMOST, WS_EX_TRANSPARENT,
};

pub fn to_wide(s: &str) -> Vec<u16> {
    OsStr::new(s).encode_wide().chain(std::iter::once(0)).collect()
}

pub fn enable_per_monitor_v2_dpi() {
    unsafe {
        let _ = SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    }
}

#[derive(Debug, Clone)]
pub struct MonitorInfoData {
    pub bounds: RECT,
    pub work_area: RECT,
    pub is_primary: bool,
    pub refresh_hz: u32,
    pub dpi: u32,
    pub device_name: String,
}

unsafe extern "system" fn monitor_enum_cb(
    hmon: HMONITOR,
    _hdc: HDC,
    _rc: *mut RECT,
    lparam: LPARAM,
) -> BOOL {
    let list = &mut *(lparam.0 as *mut Vec<MonitorInfoData>);
    let mut info = MONITORINFOEXW::default();
    info.monitorInfo.cbSize = std::mem::size_of::<MONITORINFOEXW>() as u32;
    if GetMonitorInfoW(hmon, &mut info.monitorInfo as *mut MONITORINFO).as_bool() {
        let mut dev = DEVMODEW::default();
        dev.dmSize = std::mem::size_of::<DEVMODEW>() as u16;
        let hz = if EnumDisplaySettingsW(
            PCWSTR(info.szDevice.as_ptr()),
            ENUM_CURRENT_SETTINGS,
            &mut dev,
        )
        .as_bool()
            && dev.dmDisplayFrequency >= 30
            && dev.dmDisplayFrequency <= 540
        {
            dev.dmDisplayFrequency
        } else {
            60
        };
        let mut dpi_x = 96u32;
        let mut dpi_y = 96u32;
        let _ = GetDpiForMonitor(hmon, MDT_EFFECTIVE_DPI, &mut dpi_x, &mut dpi_y);
        let nul_pos = info
            .szDevice
            .iter()
            .position(|&c| c == 0)
            .unwrap_or(info.szDevice.len());
        let dev_name = String::from_utf16_lossy(&info.szDevice[..nul_pos]);
        list.push(MonitorInfoData {
            bounds: info.monitorInfo.rcMonitor,
            work_area: info.monitorInfo.rcWork,
            is_primary: (info.monitorInfo.dwFlags & 1) != 0,
            refresh_hz: hz,
            dpi: dpi_x.max(96),
            device_name: dev_name,
        });
    }
    BOOL(1)
}

pub fn enumerate_monitors() -> Vec<MonitorInfoData> {
    let mut list: Vec<MonitorInfoData> = Vec::new();
    unsafe {
        let _ = EnumDisplayMonitors(
            HDC::default(),
            None,
            Some(monitor_enum_cb),
            LPARAM(&mut list as *mut Vec<MonitorInfoData> as isize),
        );
    }
    if list.is_empty() {
        list.push(MonitorInfoData {
            bounds: RECT {
                left: 0,
                top: 0,
                right: 1920,
                bottom: 1080,
            },
            work_area: RECT {
                left: 0,
                top: 0,
                right: 1920,
                bottom: 1040,
            },
            is_primary: true,
            refresh_hz: 60,
            dpi: 96,
            device_name: "DISPLAY1".to_string(),
        });
    }
    list
}

pub fn get_monitor_for_index(idx: i32) -> MonitorInfoData {
    let mons = enumerate_monitors();
    let i = idx.clamp(0, (mons.len() as i32) - 1) as usize;
    mons[i].clone()
}

pub fn get_window_dpi_scale(hwnd: HWND) -> f32 {
    unsafe {
        let dpi = GetDpiForWindow(hwnd);
        if dpi >= 96 {
            dpi as f32 / 96.0
        } else {
            1.0
        }
    }
}

pub fn get_monitor_dpi_at_point(pt: POINT) -> f32 {
    unsafe {
        let hmon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
        let mut dx = 96u32;
        let mut dy = 96u32;
        if GetDpiForMonitor(hmon, MDT_EFFECTIVE_DPI, &mut dx, &mut dy).is_ok() && dx >= 96 {
            dx as f32 / 96.0
        } else {
            1.0
        }
    }
}

pub fn is_lctrl_pressed() -> bool {
    unsafe { (GetAsyncKeyState(VK_LCONTROL.0 as i32) as u16 & 0x8000) != 0 }
}

pub fn is_any_ctrl_pressed() -> bool {
    unsafe {
        ((GetAsyncKeyState(VK_LCONTROL.0 as i32) as u16 & 0x8000) != 0)
            || ((GetAsyncKeyState(VK_RCONTROL.0 as i32) as u16 & 0x8000) != 0)
    }
}

pub fn is_alt_tab_held() -> bool {
    unsafe {
        ((GetAsyncKeyState(VK_MENU.0 as i32) as u16 & 0x8000) != 0)
            || ((GetAsyncKeyState(VK_TAB.0 as i32) as u16 & 0x8000) != 0)
    }
}

pub fn is_modifier_held_for_ghost_exit(is_fullscreen_game: bool) -> bool {
    // STRICT FIX: Never react to Ctrl (or Alt) during fullscreen Game Mode!
    if is_fullscreen_game {
        return false;
    }
    unsafe {
        ((GetAsyncKeyState(VK_LCONTROL.0 as i32) as u16 & 0x8000) != 0)
            || ((GetAsyncKeyState(VK_MENU.0 as i32) as u16 & 0x8000) != 0)
    }
}

pub fn set_click_through(hwnd: HWND, enable: bool) {
    unsafe {
        if hwnd.0.is_null() {
            return;
        }
        let ex = GetWindowLongW(hwnd, GWL_EXSTYLE);
        let want = if enable {
            ex | (WS_EX_TRANSPARENT.0 as i32)
        } else {
            ex & !(WS_EX_TRANSPARENT.0 as i32)
        };
        if want != ex {
            SetWindowLongW(hwnd, GWL_EXSTYLE, want);
        }
    }
}

/// Enforce strictly passive, non-activating, click-through styles in Game Mode
pub fn enforce_game_mode_passive_styles(hwnd: HWND) {
    unsafe {
        if hwnd.0.is_null() {
            return;
        }
        let ex = GetWindowLongW(hwnd, GWL_EXSTYLE);
        let required = (WS_EX_NOACTIVATE.0
            | WS_EX_TRANSPARENT.0
            | WS_EX_LAYERED.0
            | WS_EX_TOOLWINDOW.0) as i32;
        if (ex & required) != required {
            SetWindowLongW(hwnd, GWL_EXSTYLE, ex | required);
        }
    }
}

pub fn assert_topmost_no_activate(hwnd: HWND) {
    unsafe {
        if hwnd.0.is_null() {
            return;
        }
        let _ = SetWindowPos(
            hwnd,
            HWND_TOPMOST,
            0,
            0,
            0,
            0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOSENDCHANGING,
        );
    }
}

pub fn apply_dwm_rounded_corners(hwnd: HWND) {
    unsafe {
        let pref = DWMWCP_ROUND;
        let _ = DwmSetWindowAttribute(
            hwnd,
            DWMWA_WINDOW_CORNER_PREFERENCE,
            &pref as *const _ as *const std::ffi::c_void,
            std::mem::size_of_val(&pref) as u32,
        );
    }
}

pub fn force_foreground_window(target: HWND) -> bool {
    unsafe {
        if target.0.is_null() || !IsWindow(target).as_bool() {
            return false;
        }
        if IsIconic(target).as_bool() {
            let _ = ShowWindow(target, SW_RESTORE);
        } else {
            let _ = ShowWindow(target, SW_SHOW);
        }
        let fg = GetForegroundWindow();
        let cur_tid = GetCurrentThreadId();
        let fg_tid = if !fg.0.is_null() {
            GetWindowThreadProcessId(fg, None)
        } else {
            0
        };
        let tgt_tid = GetWindowThreadProcessId(target, None);
        if fg_tid != 0 && fg_tid != cur_tid {
            let _ = AttachThreadInput(cur_tid, fg_tid, true);
        }
        if tgt_tid != 0 && tgt_tid != cur_tid {
            let _ = AttachThreadInput(cur_tid, tgt_tid, true);
        }
        let _ = BringWindowToTop(target);
        let ok = SetForegroundWindow(target).as_bool();
        if fg_tid != 0 && fg_tid != cur_tid {
            let _ = AttachThreadInput(cur_tid, fg_tid, false);
        }
        if tgt_tid != 0 && tgt_tid != cur_tid {
            let _ = AttachThreadInput(cur_tid, tgt_tid, false);
        }
        ok
    }
}

pub fn enforce_minimized_no_focus(player_hwnd: HWND, saved_fg: HWND) {
    unsafe {
        if player_hwnd.0.is_null() || !IsWindow(player_hwnd).as_bool() {
            return;
        }
        if !IsIconic(player_hwnd).as_bool() {
            let _ = ShowWindowAsync(player_hwnd, SW_SHOWMINNOACTIVE);
        }
        let cur_fg = GetForegroundWindow();
        if cur_fg == player_hwnd && !saved_fg.0.is_null() && saved_fg != player_hwnd && IsWindow(saved_fg).as_bool() {
            let _ = SetForegroundWindow(saved_fg);
        }
    }
}

pub fn send_media_key(vk: u8) {
    unsafe {
        keybd_event(vk, 0, KEYEVENTF_EXTENDEDKEY, 0);
        keybd_event(vk, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, 0);
    }
}

pub fn send_media_play_pause() {
    send_media_key(VK_MEDIA_PLAY_PAUSE.0 as u8);
}

pub fn send_media_next() {
    send_media_key(VK_MEDIA_NEXT_TRACK.0 as u8);
}

pub fn send_media_prev() {
    send_media_key(VK_MEDIA_PREV_TRACK.0 as u8);
}

pub fn shell_open(target: &str, args: &str) -> bool {
    unsafe {
        let verb = to_wide("open");
        let file = to_wide(target);
        let params = to_wide(args);
        let res = ShellExecuteW(
            HWND::default(),
            PCWSTR(verb.as_ptr()),
            PCWSTR(file.as_ptr()),
            if args.is_empty() {
                PCWSTR::null()
            } else {
                PCWSTR(params.as_ptr())
            },
            PCWSTR::null(),
            SW_SHOWNORMAL,
        );
        (res.0 as isize) > 32
    }
}

pub fn set_high_res_timer(active: bool, current: &mut bool) {
    if active == *current {
        return;
    }
    unsafe {
        if active {
            let _ = timeBeginPeriod(1);
        } else {
            let _ = timeEndPeriod(1);
        }
    }
    *current = active;
}

pub fn query_battery() -> (bool, bool, i32) {
    unsafe {
        let mut sps = SYSTEM_POWER_STATUS::default();
        if GetSystemPowerStatus(&mut sps).is_ok() {
            let has_bat = (sps.BatteryFlag & 128) == 0 && sps.BatteryLifePercent <= 100;
            let charging = sps.ACLineStatus == 1 || (sps.BatteryFlag & 8) != 0;
            let pct = if has_bat {
                (sps.BatteryLifePercent as i32).clamp(0, 100)
            } else {
                100
            };
            return (has_bat, charging, pct);
        }
    }
    (false, false, 100)
}

#[allow(dead_code)]
pub fn _keep_imports(_: PWSTR, _: HMONITOR) {
    let _ = WS_EX_TOPMOST;
}
