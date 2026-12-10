use crate::config::{save_config_debounced, IslandConfigData};
use crate::gfx::{D2DContext, FontWeight, LayeredSurface, RectF, TextAlign};
use crate::theme::Rgba;
use crate::updater::{UpdateCheckState, UpdateManager};
use crate::win32::{apply_dwm_rounded_corners, shell_open, to_wide};
use std::cell::RefCell;
use std::sync::{Arc, Mutex};
use windows::core::PCWSTR;
use windows::Win32::Foundation::{HWND, LPARAM, LRESULT, POINT, WPARAM};
use windows::Win32::System::LibraryLoader::GetModuleHandleW;
use windows::Win32::UI::Input::KeyboardAndMouse::VK_ESCAPE;
use windows::Win32::UI::WindowsAndMessaging::{
    CreateWindowExW, DefWindowProcW, DestroyWindow, GetCursorPos, GetSystemMetrics,
    GetWindowLongPtrW, KillTimer, LoadCursorW, RegisterClassW, SetForegroundWindow, SetTimer,
    SetWindowLongPtrW, ShowWindow, CS_HREDRAW, CS_VREDRAW, GWLP_USERDATA, IDC_ARROW, SM_CXSCREEN,
    SM_CYSCREEN, SW_SHOW, WM_DESTROY, WM_KEYDOWN, WM_LBUTTONDOWN, WM_LBUTTONUP, WM_MOUSEMOVE,
    WM_MOUSEWHEEL, WM_TIMER, WNDCLASSW, WS_EX_LAYERED, WS_EX_TOOLWINDOW, WS_EX_TOPMOST, WS_POPUP,
};

const WIN_W: i32 = 560;
const WIN_H: i32 = 392;

struct UpdateBtn {
    rect: RectF,
    id: &'static str,
}

struct UpdateDialogState {
    hwnd: HWND,
    x: i32,
    y: i32,
    dragging: bool,
    drag_off: POINT,
    scroll_y: f32,
    hover_id: Option<&'static str>,
    btns: Vec<UpdateBtn>,
    updater: Arc<UpdateManager>,
    cfg: Arc<Mutex<IslandConfigData>>,
    surface: LayeredSurface,
    ctx: D2DContext,
}

thread_local! {
    static UPD_CLASS_REG: RefCell<bool> = const { RefCell::new(false) };
    static ACTIVE_UPD_HWND: RefCell<HWND> = RefCell::new(HWND::default());
}

fn ensure_upd_class() -> Vec<u16> {
    let cls = to_wide("DynamicIslandRustUpdateDialog");
    UPD_CLASS_REG.with(|r| {
        if !*r.borrow() {
            unsafe {
                let hinst = GetModuleHandleW(None).unwrap_or_default();
                let wc = WNDCLASSW {
                    style: CS_HREDRAW | CS_VREDRAW,
                    lpfnWndProc: Some(upd_wnd_proc),
                    hInstance: hinst.into(),
                    hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(),
                    lpszClassName: PCWSTR(cls.as_ptr()),
                    ..Default::default()
                };
                let _ = RegisterClassW(&wc);
            }
            *r.borrow_mut() = true;
        }
    });
    cls
}

pub fn show_update_dialog(updater: Arc<UpdateManager>, cfg: Arc<Mutex<IslandConfigData>>) {
    let existing = ACTIVE_UPD_HWND.with(|h| *h.borrow());
    if !existing.0.is_null() {
        unsafe {
            let _ = ShowWindow(existing, SW_SHOW);
            let _ = SetForegroundWindow(existing);
        }
        return;
    }

    let Ok(ctx) = D2DContext::new() else { return };
    let Ok(surface) = LayeredSurface::new(&ctx, WIN_W, WIN_H) else {
        return;
    };

    let (x, y) = unsafe {
        let sw = GetSystemMetrics(SM_CXSCREEN);
        let sh = GetSystemMetrics(SM_CYSCREEN);
        ((sw - WIN_W) / 2, (sh - WIN_H) / 2)
    };

    let cls = ensure_upd_class();
    let hwnd = unsafe {
        let hinst = GetModuleHandleW(None).unwrap_or_default();
        CreateWindowExW(
            WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST,
            PCWSTR(cls.as_ptr()),
            PCWSTR::null(),
            WS_POPUP,
            x,
            y,
            WIN_W,
            WIN_H,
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
    apply_dwm_rounded_corners(hwnd);
    ACTIVE_UPD_HWND.with(|h| *h.borrow_mut() = hwnd);

    let st = Box::new(UpdateDialogState {
        hwnd,
        x,
        y,
        dragging: false,
        drag_off: POINT { x: 0, y: 0 },
        scroll_y: 0.0,
        hover_id: None,
        btns: Vec::new(),
        updater,
        cfg,
        surface,
        ctx,
    });

    unsafe {
        let ptr = Box::into_raw(st);
        SetWindowLongPtrW(hwnd, GWLP_USERDATA, ptr as isize);
        render_upd(&mut *ptr);
        let _ = ShowWindow(hwnd, SW_SHOW);
        let _ = SetForegroundWindow(hwnd);
        SetTimer(hwnd, 1, 90, None);
    }
}

fn render_upd(st: &mut UpdateDialogState) {
    let snap = st.updater.snapshot();
    st.btns.clear();

    if st.surface.begin_draw().is_err() {
        return;
    }

    let w = WIN_W as f32;
    let h = WIN_H as f32;
    let full = RectF::new(0.0, 0.0, w, h);

    // Chassis + header
    st.surface
        .fill_round_rect(full, 16.0, Rgba::rgb(13, 15, 22));
    st.surface
        .fill_round_rect(RectF::new(0.0, 0.0, w, 38.0), 16.0, Rgba::rgb(18, 21, 32));
    st.surface.draw_line(
        0.0,
        38.0,
        w,
        38.0,
        Rgba::new(255, 255, 255, 36),
        1.0,
        None,
    );
    st.surface.stroke_round_rect(
        full.inflate(-0.5, -0.5),
        16.0,
        Rgba::new(255, 255, 255, 46),
        1.0,
        None,
    );

    // Header content
    st.surface.fill_circle(18.0, 19.0, 4.5, Rgba::rgb(34, 211, 238));
    st.surface.draw_text(
        &st.ctx,
        "DYNAMIC ISLAND • ОБНОВЛЕНИЕ",
        RectF::new(30.0, 0.0, 260.0, 38.0),
        "Consolas",
        12.0,
        FontWeight::Bold,
        TextAlign::Left,
        Rgba::rgb(244, 246, 252),
        false,
    );
    st.surface.draw_text(
        &st.ctx,
        &format!("ТЕКУЩАЯ v{}", snap.current_version),
        RectF::new(w - 220.0, 0.0, 140.0, 38.0),
        "Consolas",
        11.0,
        FontWeight::Normal,
        TextAlign::Right,
        Rgba::rgb(140, 148, 166),
        false,
    );

    let close_r = RectF::new(w - 72.0, 7.0, 60.0, 24.0);
    draw_btn(st, close_r, "close", "ЗАКРЫТЬ", 0);

    let bot_y = h - 50.0;
    match snap.state {
        UpdateCheckState::Available => {
            st.surface.draw_text(
                &st.ctx,
                &format!("Доступна новая версия: v{} → v{}", snap.current_version, snap.latest_version),
                RectF::new(20.0, 52.0, w - 40.0, 26.0),
                "Segoe UI",
                16.0,
                FontWeight::SemiBold,
                TextAlign::Left,
                Rgba::rgb(52, 211, 153),
                false,
            );
            let box_r = RectF::new(20.0, 86.0, w - 40.0, 224.0);
            st.surface
                .fill_round_rect(box_r, 10.0, Rgba::rgb(10, 12, 18));
            st.surface
                .stroke_round_rect(box_r, 10.0, Rgba::new(255, 255, 255, 30), 1.0, None);
            let notes = if snap.release_notes.trim().is_empty() {
                "Улучшения стабильности и производительности.".to_string()
            } else {
                snap.release_notes.clone()
            };
            st.surface.draw_text(
                &st.ctx,
                &notes,
                RectF::new(
                    box_r.x + 12.0,
                    box_r.y + 10.0 - st.scroll_y,
                    box_r.w - 24.0,
                    box_r.h - 20.0 + st.scroll_y,
                ),
                "Segoe UI",
                12.5,
                FontWeight::Normal,
                TextAlign::Left,
                Rgba::rgb(218, 224, 238),
                true,
            );
            st.surface.draw_text(
                &st.ctx,
                if snap.expected_sha256.len() == 64 {
                    "✓ Проверка целостности SHA-256 активна"
                } else {
                    "Загрузка из официального репозитория GitHub"
                },
                RectF::new(20.0, 316.0, w - 40.0, 18.0),
                "Segoe UI",
                11.0,
                FontWeight::Normal,
                TextAlign::Left,
                Rgba::rgb(140, 148, 166),
                false,
            );

            draw_btn(st, RectF::new(20.0, bot_y, 210.0, 34.0), "update", "ОБНОВИТЬ СЕЙЧАС", 1);
            draw_btn(st, RectF::new(238.0, bot_y, 118.0, 34.0), "later", "ПОЗЖЕ", 0);
            draw_btn(st, RectF::new(364.0, bot_y, w - 384.0, 34.0), "skip", "ПРОПУСТИТЬ", 2);
        }
        UpdateCheckState::Downloading | UpdateCheckState::Installing => {
            st.surface.draw_text(
                &st.ctx,
                &snap.status_text,
                RectF::new(20.0, 130.0, w - 40.0, 28.0),
                "Segoe UI",
                17.0,
                FontWeight::SemiBold,
                TextAlign::Center,
                Rgba::rgb(244, 246, 252),
                false,
            );
            let bar = RectF::new(50.0, 178.0, w - 100.0, 12.0);
            st.surface
                .fill_round_rect(bar, 6.0, Rgba::rgb(24, 28, 40));
            let fill_w = (bar.w * (snap.download_progress.clamp(0, 100) as f32 / 100.0)).max(6.0);
            st.surface.fill_round_rect(
                RectF::new(bar.x, bar.y, fill_w, bar.h),
                6.0,
                Rgba::rgb(34, 211, 238),
            );
            st.surface.draw_text(
                &st.ctx,
                &format!("{}% • Автоматическая установка и перезапуск", snap.download_progress),
                RectF::new(20.0, 200.0, w - 40.0, 22.0),
                "Segoe UI",
                12.5,
                FontWeight::Normal,
                TextAlign::Center,
                Rgba::rgb(178, 186, 204),
                false,
            );
        }
        UpdateCheckState::Checking => {
            st.surface.draw_text(
                &st.ctx,
                "ПРОВЕРКА ОБНОВЛЕНИЙ…",
                RectF::new(20.0, 146.0, w - 40.0, 28.0),
                "Consolas",
                16.0,
                FontWeight::Bold,
                TextAlign::Center,
                Rgba::rgb(34, 211, 238),
                false,
            );
            st.surface.draw_text(
                &st.ctx,
                &format!("Запрос к GitHub: {}", snap.repo_slug),
                RectF::new(20.0, 180.0, w - 40.0, 22.0),
                "Segoe UI",
                12.5,
                FontWeight::Normal,
                TextAlign::Center,
                Rgba::rgb(178, 186, 204),
                false,
            );
        }
        UpdateCheckState::Error => {
            st.surface.draw_text(
                &st.ctx,
                "ОШИБКА ПРОВЕРКИ",
                RectF::new(20.0, 120.0, w - 40.0, 28.0),
                "Consolas",
                16.0,
                FontWeight::Bold,
                TextAlign::Center,
                Rgba::rgb(255, 105, 95),
                false,
            );
            st.surface.draw_text(
                &st.ctx,
                &snap.error_text,
                RectF::new(34.0, 158.0, w - 68.0, 90.0),
                "Segoe UI",
                13.0,
                FontWeight::Normal,
                TextAlign::Center,
                Rgba::rgb(218, 224, 238),
                true,
            );
            draw_btn(st, RectF::new(20.0, bot_y, 250.0, 34.0), "retry", "ПОВТОРИТЬ", 1);
            draw_btn(st, RectF::new(280.0, bot_y, w - 300.0, 34.0), "open_rel", "ОТКРЫТЬ ПАПКУ RELEASE", 0);
        }
        _ => {
            st.surface.draw_text(
                &st.ctx,
                "✓ ВЫ НА АКТУАЛЬНОЙ ВЕРСИИ",
                RectF::new(20.0, 140.0, w - 40.0, 28.0),
                "Consolas",
                16.0,
                FontWeight::Bold,
                TextAlign::Center,
                Rgba::rgb(52, 211, 153),
                false,
            );
            st.surface.draw_text(
                &st.ctx,
                &format!("Установлена v{} • {}", snap.current_version, snap.repo_slug),
                RectF::new(20.0, 174.0, w - 40.0, 22.0),
                "Segoe UI",
                13.0,
                FontWeight::Normal,
                TextAlign::Center,
                Rgba::rgb(178, 186, 204),
                false,
            );
            draw_btn(st, RectF::new(20.0, bot_y, 250.0, 34.0), "check", "ПРОВЕРИТЬ СНОВА", 1);
            draw_btn(st, RectF::new(280.0, bot_y, w - 300.0, 34.0), "close", "ЗАКРЫТЬ", 0);
        }
    }

    st.surface.end_draw();
    st.surface.present(st.hwnd, st.x, st.y, 255, None);
}

fn draw_btn(st: &mut UpdateDialogState, r: RectF, id: &'static str, label: &str, kind: u8) {
    let hovered = st.hover_id == Some(id);
    let (bg, fg, border) = match kind {
        1 => (
            if hovered {
                Rgba::rgb(56, 225, 248)
            } else {
                Rgba::rgb(34, 211, 238)
            },
            Rgba::rgb(10, 14, 22),
            Rgba::new(255, 255, 255, 80),
        ),
        2 => (
            if hovered {
                Rgba::new(255, 85, 85, 80)
            } else {
                Rgba::new(255, 85, 85, 42)
            },
            Rgba::rgb(255, 130, 124),
            Rgba::new(255, 105, 95, 90),
        ),
        _ => (
            if hovered {
                Rgba::rgb(34, 40, 56)
            } else {
                Rgba::rgb(24, 28, 40)
            },
            Rgba::rgb(232, 238, 248),
            Rgba::new(255, 255, 255, 46),
        ),
    };
    st.surface.fill_round_rect(r, 8.0, bg);
    st.surface.stroke_round_rect(r, 8.0, border, 1.0, None);
    st.surface.draw_text(
        &st.ctx,
        label,
        r,
        "Consolas",
        11.5,
        FontWeight::Bold,
        TextAlign::Center,
        fg,
        false,
    );
    st.btns.push(UpdateBtn { rect: r, id });
}

unsafe extern "system" fn upd_wnd_proc(
    hwnd: HWND,
    msg: u32,
    wparam: WPARAM,
    lparam: LPARAM,
) -> LRESULT {
    let ptr = GetWindowLongPtrW(hwnd, GWLP_USERDATA) as *mut UpdateDialogState;
    if ptr.is_null() {
        return DefWindowProcW(hwnd, msg, wparam, lparam);
    }
    let st = &mut *ptr;

    match msg {
        WM_TIMER => {
            render_upd(st);
            return LRESULT(0);
        }
        WM_MOUSEMOVE => {
            let x = (lparam.0 & 0xFFFF) as i16 as f32;
            let y = ((lparam.0 >> 16) & 0xFFFF) as i16 as f32;
            if st.dragging {
                let mut cp = POINT::default();
                let _ = GetCursorPos(&mut cp);
                st.x = cp.x - st.drag_off.x;
                st.y = cp.y - st.drag_off.y;
                st.surface.present(st.hwnd, st.x, st.y, 255, None);
                return LRESULT(0);
            }
            let next = st.btns.iter().find(|b| b.rect.contains(x, y)).map(|b| b.id);
            if next != st.hover_id {
                st.hover_id = next;
                render_upd(st);
            }
            return LRESULT(0);
        }
        WM_LBUTTONDOWN => {
            let x = (lparam.0 & 0xFFFF) as i16 as f32;
            let y = ((lparam.0 >> 16) & 0xFFFF) as i16 as f32;
            if let Some(btn) = st.btns.iter().find(|b| b.rect.contains(x, y)) {
                match btn.id {
                    "close" | "later" => {
                        st.updater.dismiss_for_session();
                        let _ = DestroyWindow(hwnd);
                    }
                    "check" | "retry" => {
                        let c = st.cfg.lock().unwrap().clone();
                        st.updater.check_for_updates_async(c, true, || {});
                        render_upd(st);
                    }
                    "update" => {
                        st.updater.start_download_and_apply_async(|| {});
                        render_upd(st);
                    }
                    "skip" => {
                        let latest = st.updater.snapshot().latest_version;
                        if !latest.is_empty() {
                            if let Ok(mut c) = st.cfg.lock() {
                                c.skipped_version = latest;
                                save_config_debounced(&c);
                            }
                        }
                        let _ = DestroyWindow(hwnd);
                    }
                    "open_rel" => {
                        let url = st.updater.snapshot().release_page_url;
                        shell_open(&url, "");
                    }
                    _ => {}
                }
                return LRESULT(0);
            }
            if y <= 38.0 {
                st.dragging = true;
                let mut cp = POINT::default();
                let _ = GetCursorPos(&mut cp);
                st.drag_off = POINT {
                    x: cp.x - st.x,
                    y: cp.y - st.y,
                };
            }
            return LRESULT(0);
        }
        WM_LBUTTONUP => {
            st.dragging = false;
            return LRESULT(0);
        }
        WM_MOUSEWHEEL => {
            let delta = ((wparam.0 >> 16) as i16) as f32;
            st.scroll_y = (st.scroll_y - delta.signum() * 36.0).clamp(0.0, 600.0);
            render_upd(st);
            return LRESULT(0);
        }
        WM_KEYDOWN => {
            if wparam.0 as u16 == VK_ESCAPE.0 {
                st.updater.dismiss_for_session();
                let _ = DestroyWindow(hwnd);
                return LRESULT(0);
            }
        }
        WM_DESTROY => {
            let _ = KillTimer(hwnd, 1);
            ACTIVE_UPD_HWND.with(|h| *h.borrow_mut() = HWND::default());
            SetWindowLongPtrW(hwnd, GWLP_USERDATA, 0);
            let _ = Box::from_raw(ptr);
            return LRESULT(0);
        }
        _ => {}
    }
    DefWindowProcW(hwnd, msg, wparam, lparam)
}
