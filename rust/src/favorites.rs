use crate::media::{is_browser_app_id, MediaSessionSnapshot};
use crate::players::find_player_window_by_keywords;
use std::collections::HashMap;
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering};
use std::sync::{Arc, Condvar, Mutex};
use std::time::{Duration, Instant};
use windows::Win32::Foundation::{HWND, LPARAM, WPARAM};
use windows::Win32::Graphics::Dwm::{
    DwmRegisterThumbnail, DwmUnregisterThumbnail, DwmUpdateThumbnailProperties,
    DWM_THUMBNAIL_PROPERTIES, DWM_TNP_OPACITY, DWM_TNP_RECTDESTINATION, DWM_TNP_VISIBLE,
};
use windows::Win32::System::Com::{
    CoCreateInstance, CoInitializeEx, CoUninitialize, CLSCTX_INPROC_SERVER,
    COINIT_APARTMENTTHREADED,
};
use windows::Win32::UI::Accessibility::{
    CUIAutomation8, IUIAutomation, IUIAutomationInvokePattern, IUIAutomationTogglePattern,
    TreeScope_Descendants, ToggleState_On, UIA_ButtonControlTypeId, UIA_CheckBoxControlTypeId,
    UIA_ControlTypePropertyId, UIA_InvokePatternId, UIA_TogglePatternId,
};
use windows::Win32::UI::WindowsAndMessaging::{PostMessageW, WM_KEYDOWN, WM_KEYUP};

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum FavoriteSupport {
    Unsupported,
    SupportedUiaAndBgKey,
    SupportedUiaOnly,
}

#[derive(Debug, Clone)]
pub struct FavoriteSyncResult {
    pub track_key: String,
    pub is_liked: bool,
    pub synced_from_player: bool,
    pub generation: u64,
}

enum FavJob {
    Sync {
        snap: MediaSessionSnapshot,
        generation: u64,
    },
    Toggle {
        snap: MediaSessionSnapshot,
        target_liked: bool,
        generation: u64,
    },
}

pub fn classify_favorite_support(snap: &MediaSessionSnapshot) -> FavoriteSupport {
    if !snap.has_live_session || snap.is_video {
        return FavoriteSupport::Unsupported;
    }
    let low = format!("{} {}", snap.app_id, snap.display_app_name).to_lowercase();
    if low.contains("yandex") || low.contains("яндекс") {
        return FavoriteSupport::SupportedUiaAndBgKey;
    }
    if low.contains("spotify")
        || low.contains("vk")
        || low.contains("youtube music")
        || low.contains("applemusic")
        || low.contains("itunes")
        || low.contains("aimp")
        || is_browser_app_id(&snap.app_id)
    {
        return FavoriteSupport::SupportedUiaOnly;
    }
    FavoriteSupport::Unsupported
}

pub struct PlayerFavoriteEngine {
    pending_toggle: Mutex<Option<FavJob>>,
    pending_sync: Mutex<Option<FavJob>>,
    wake_cvar: Condvar,
    latest_gen: AtomicU64,
    stop_flag: AtomicBool,
    cached_states: Mutex<HashMap<String, bool>>,
    island_hwnd: Mutex<isize>,
    on_result: Mutex<Option<Box<dyn Fn(FavoriteSyncResult) + Send + Sync>>>,
}

impl PlayerFavoriteEngine {
    pub fn start(on_result: impl Fn(FavoriteSyncResult) + Send + Sync + 'static) -> Arc<Self> {
        let eng = Arc::new(Self {
            pending_toggle: Mutex::new(None),
            pending_sync: Mutex::new(None),
            wake_cvar: Condvar::new(),
            latest_gen: AtomicU64::new(0),
            stop_flag: AtomicBool::new(false),
            cached_states: Mutex::new(HashMap::new()),
            island_hwnd: Mutex::new(0),
            on_result: Mutex::new(Some(Box::new(on_result))),
        });

        let e_clone = Arc::clone(&eng);
        std::thread::Builder::new()
            .name("DynamicIslandPlayerFavSTA".to_string())
            .spawn(move || e_clone.sta_worker_loop())
            .ok();

        eng
    }

    pub fn set_island_hwnd(&self, hwnd: HWND) {
        if let Ok(mut g) = self.island_hwnd.lock() {
            *g = hwnd.0 as isize;
        }
    }

    pub fn stop(&self) {
        self.stop_flag.store(true, Ordering::SeqCst);
        self.wake_cvar.notify_all();
    }

    pub fn notify_latest_generation(&self, gen: u64) {
        self.latest_gen.store(gen, Ordering::SeqCst);
    }

    pub fn request_sync_async(&self, snap: MediaSessionSnapshot, generation: u64) {
        if classify_favorite_support(&snap) == FavoriteSupport::Unsupported {
            return;
        }
        if let Ok(mut g) = self.pending_sync.lock() {
            *g = Some(FavJob::Sync { snap, generation });
        }
        self.wake_cvar.notify_one();
    }

    pub fn request_toggle_async(
        &self,
        snap: MediaSessionSnapshot,
        target_liked: bool,
        generation: u64,
    ) {
        let tk = snap.track_key();
        if !tk.is_empty() {
            if let Ok(mut c) = self.cached_states.lock() {
                c.insert(tk, target_liked);
            }
        }
        if let Ok(mut g) = self.pending_toggle.lock() {
            *g = Some(FavJob::Toggle {
                snap,
                target_liked,
                generation,
            });
        }
        self.wake_cvar.notify_one();
    }

    fn emit(&self, res: FavoriteSyncResult) {
        if let Ok(g) = self.on_result.lock() {
            if let Some(ref cb) = *g {
                cb(res);
            }
        }
    }

    fn sta_worker_loop(&self) {
        unsafe {
            let _ = CoInitializeEx(None, COINIT_APARTMENTTHREADED);
        }

        let uia: Option<IUIAutomation> = unsafe {
            CoCreateInstance(&CUIAutomation8, None, CLSCTX_INPROC_SERVER).ok()
        };

        let mut last_toggle_at = Instant::now() - Duration::from_secs(10);

        while !self.stop_flag.load(Ordering::Relaxed) {
            let job = {
                let mut t = self.pending_toggle.lock().unwrap();
                if let Some(j) = t.take() {
                    Some(j)
                } else {
                    drop(t);
                    let mut s = self.pending_sync.lock().unwrap();
                    if let Some(j) = s.take() {
                        Some(j)
                    } else {
                        let _ = self.wake_cvar.wait_timeout(s, Duration::from_millis(500));
                        None
                    }
                }
            };

            let Some(job) = job else { continue };

            match job {
                FavJob::Sync { snap, generation } => {
                    if last_toggle_at.elapsed() < Duration::from_millis(1200) {
                        continue;
                    }
                    if generation < self.latest_gen.load(Ordering::Relaxed) {
                        continue;
                    }
                    let tk = snap.track_key();
                    if tk.is_empty() {
                        continue;
                    }
                    if let Some(liked) = self.probe_like_state(uia.as_ref(), &snap, false) {
                        if let Ok(mut c) = self.cached_states.lock() {
                            c.insert(tk.clone(), liked);
                        }
                        self.emit(FavoriteSyncResult {
                            track_key: tk,
                            is_liked: liked,
                            synced_from_player: true,
                            generation,
                        });
                    }
                }
                FavJob::Toggle {
                    snap,
                    target_liked,
                    generation,
                } => {
                    last_toggle_at = Instant::now();
                    let tk = snap.track_key();
                    let sup = classify_favorite_support(&snap);

                    let mut toggled_via_uia = false;
                    if let Some(ref u) = uia {
                        toggled_via_uia = self.toggle_like_via_uia(u, &snap, target_liked);
                    }
                    if !toggled_via_uia && sup == FavoriteSupport::SupportedUiaAndBgKey {
                        self.send_silent_yandex_like_key(&snap);
                    }

                    // Verification pass after short delay
                    std::thread::sleep(Duration::from_millis(380));
                    let verified = self.probe_like_state(uia.as_ref(), &snap, true);
                    let final_liked = verified.unwrap_or(target_liked);
                    if !tk.is_empty() {
                        if let Ok(mut c) = self.cached_states.lock() {
                            c.insert(tk.clone(), final_liked);
                        }
                        self.emit(FavoriteSyncResult {
                            track_key: tk,
                            is_liked: final_liked,
                            synced_from_player: verified.is_some(),
                            generation,
                        });
                    }
                }
            }
        }

        unsafe {
            CoUninitialize();
        }
    }

    fn keywords_for_snap(snap: &MediaSessionSnapshot) -> Vec<String> {
        let mut kws = Vec::new();
        let low = format!("{} {}", snap.app_id, snap.display_app_name).to_lowercase();
        if low.contains("yandex") || low.contains("яндекс") {
            kws.push("яндекс музыка".to_string());
            kws.push("yandexmusic".to_string());
        } else if low.contains("spotify") {
            kws.push("spotify".to_string());
        } else {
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
        }
        kws
    }

    /// Silent compositor wake for minimized/occluded Electron windows without stealing focus
    fn pulse_window_compositor_silent(&self, target_hwnd: HWND) {
        let dst_raw = self.island_hwnd.lock().map(|g| *g).unwrap_or(0);
        if dst_raw == 0 || target_hwnd.0.is_null() {
            return;
        }
        unsafe {
            let dst = HWND(dst_raw as *mut std::ffi::c_void);
            if let Ok(thumb) = DwmRegisterThumbnail(dst, target_hwnd) {
                let props = DWM_THUMBNAIL_PROPERTIES {
                    dwFlags: DWM_TNP_RECTDESTINATION | DWM_TNP_OPACITY | DWM_TNP_VISIBLE,
                    rcDestination: windows::Win32::Foundation::RECT {
                        left: 0,
                        top: 0,
                        right: 1,
                        bottom: 1,
                    },
                    opacity: 0,
                    fVisible: windows::Win32::Foundation::BOOL(1),
                    ..Default::default()
                };
                let _ = DwmUpdateThumbnailProperties(thumb, &props);
                std::thread::sleep(Duration::from_millis(60));
                let _ = DwmUnregisterThumbnail(thumb);
            }
        }
    }

    fn send_silent_yandex_like_key(&self, snap: &MediaSessionSnapshot) {
        let kws = Self::keywords_for_snap(snap);
        let (top, render) = find_player_window_by_keywords(&kws);
        let tgt = if !render.0.is_null() { render } else { top };
        if tgt.0.is_null() {
            return;
        }
        unsafe {
            let scan_f: isize = 0x21;
            let _ = PostMessageW(tgt, WM_KEYDOWN, WPARAM(0x46), LPARAM((scan_f << 16) | 1));
            std::thread::sleep(Duration::from_millis(25));
            let _ = PostMessageW(
                tgt,
                WM_KEYUP,
                WPARAM(0x46),
                LPARAM((0xC000_0001u32 | ((scan_f as u32) << 16)) as isize),
            );
        }
    }

    fn is_like_button_name(name_low: &str) -> Option<bool> {
        if name_low.is_empty() {
            return None;
        }
        // Reject playlist/card hearts
        if name_low.contains("плейлист") || name_low.contains("playlist") || name_low.contains("альбом") {
            return None;
        }
        if name_low.contains("убрать из любимых")
            || name_low.contains("убрать лайк")
            || name_low.contains("удалить из медиатеки")
            || name_low.contains("remove from your library")
            || name_low.contains("unlike")
        {
            return Some(true);
        }
        if name_low.contains("нравится")
            || name_low.contains("мне нравится")
            || name_low.contains("добавить в любимые")
            || name_low.contains("save to your library")
            || name_low.contains("add to liked")
            || name_low == "like"
        {
            return Some(false);
        }
        None
    }

    fn probe_like_state(
        &self,
        uia: Option<&IUIAutomation>,
        snap: &MediaSessionSnapshot,
        pulse_if_needed: bool,
    ) -> Option<bool> {
        let uia = uia?;
        let kws = Self::keywords_for_snap(snap);
        let (top, render) = find_player_window_by_keywords(&kws);
        let target = if !render.0.is_null() { render } else { top };
        if target.0.is_null() {
            return None;
        }
        if pulse_if_needed {
            self.pulse_window_compositor_silent(top);
        }

        unsafe {
            let root = uia.ElementFromHandle(target).ok()?;
            let c_btn = uia
                .CreatePropertyCondition(
                    UIA_ControlTypePropertyId,
                    &windows::core::VARIANT::from(UIA_ButtonControlTypeId.0),
                )
                .ok()?;
            let c_chk = uia
                .CreatePropertyCondition(
                    UIA_ControlTypePropertyId,
                    &windows::core::VARIANT::from(UIA_CheckBoxControlTypeId.0),
                )
                .ok()?;
            let cond = uia.CreateOrCondition(&c_btn, &c_chk).ok()?;
            let arr = root.FindAll(TreeScope_Descendants, &cond).ok()?;
            let len = arr.Length().unwrap_or(0).min(180);
            for i in 0..len {
                let Ok(el) = arr.GetElement(i) else { continue };
                let name = el
                    .CurrentName()
                    .map(|b| b.to_string().to_lowercase())
                    .unwrap_or_default();
                if let Some(hint_liked) = Self::is_like_button_name(&name) {
                    if let Ok(tp) = el.GetCurrentPatternAs::<IUIAutomationTogglePattern>(UIA_TogglePatternId) {
                        if let Ok(st) = tp.CurrentToggleState() {
                            return Some(st == ToggleState_On);
                        }
                    }
                    return Some(hint_liked);
                }
            }
        }
        None
    }

    fn toggle_like_via_uia(
        &self,
        uia: &IUIAutomation,
        snap: &MediaSessionSnapshot,
        target_liked: bool,
    ) -> bool {
        let kws = Self::keywords_for_snap(snap);
        let (top, render) = find_player_window_by_keywords(&kws);
        let target = if !render.0.is_null() { render } else { top };
        if target.0.is_null() {
            return false;
        }
        self.pulse_window_compositor_silent(top);

        unsafe {
            let Ok(root) = uia.ElementFromHandle(target) else {
                return false;
            };
            let Ok(c_btn) = uia.CreatePropertyCondition(
                UIA_ControlTypePropertyId,
                &windows::core::VARIANT::from(UIA_ButtonControlTypeId.0),
            ) else {
                return false;
            };
            let Ok(c_chk) = uia.CreatePropertyCondition(
                UIA_ControlTypePropertyId,
                &windows::core::VARIANT::from(UIA_CheckBoxControlTypeId.0),
            ) else {
                return false;
            };
            let Ok(cond) = uia.CreateOrCondition(&c_btn, &c_chk) else {
                return false;
            };
            let Ok(arr) = root.FindAll(TreeScope_Descendants, &cond) else {
                return false;
            };
            let len = arr.Length().unwrap_or(0).min(180);
            for i in 0..len {
                let Ok(el) = arr.GetElement(i) else { continue };
                let name = el
                    .CurrentName()
                    .map(|b| b.to_string().to_lowercase())
                    .unwrap_or_default();
                if let Some(hint_liked) = Self::is_like_button_name(&name) {
                    if let Ok(tp) = el.GetCurrentPatternAs::<IUIAutomationTogglePattern>(UIA_TogglePatternId) {
                        if let Ok(st) = tp.CurrentToggleState() {
                            let cur = st == ToggleState_On;
                            if cur == target_liked {
                                return true;
                            }
                            return tp.Toggle().is_ok();
                        }
                    }
                    if hint_liked == target_liked {
                        return true;
                    }
                    if let Ok(ip) = el.GetCurrentPatternAs::<IUIAutomationInvokePattern>(UIA_InvokePatternId) {
                        return ip.Invoke().is_ok();
                    }
                }
            }
        }
        false
    }
}
