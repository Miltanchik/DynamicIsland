use crate::gfx::{D2DContext, FontWeight, LayeredSurface, RectF, TextAlign};
use crate::theme::Rgba;
use crate::win32::{get_monitor_dpi_at_point, to_wide};
use std::cell::RefCell;
use std::sync::atomic::{AtomicI32, AtomicU64, Ordering};
use std::time::{Instant, SystemTime, UNIX_EPOCH};
use windows::core::PCWSTR;
use windows::Win32::Foundation::{HWND, LPARAM, LRESULT, POINT, WPARAM};
use windows::Win32::Graphics::Gdi::{
    GetMonitorInfoW, MonitorFromPoint, MONITORINFO, MONITOR_DEFAULTTONEAREST,
};
use windows::Win32::System::LibraryLoader::GetModuleHandleW;
use windows::Win32::UI::Input::KeyboardAndMouse::VK_ESCAPE;
use windows::Win32::UI::WindowsAndMessaging::{
    CreateWindowExW, DefWindowProcW, DestroyWindow, GetWindowLongPtrW, KillTimer,
    LoadCursorW, RegisterClassW, SetForegroundWindow, SetTimer, SetWindowLongPtrW, ShowWindow,
    CS_HREDRAW, CS_VREDRAW, GWLP_USERDATA, IDC_ARROW, MA_NOACTIVATE, SW_SHOW, SW_SHOWNOACTIVATE,
    WM_ACTIVATE, WM_DESTROY, WM_KEYDOWN, WM_LBUTTONDOWN, WM_LBUTTONUP, WM_MOUSEACTIVATE,
    WM_MOUSEMOVE, WM_TIMER, WNDCLASSW, WS_EX_LAYERED, WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW,
    WS_EX_TOPMOST, WS_POPUP,
};

pub static LAST_MENU_INTERACTION_MS: AtomicU64 = AtomicU64::new(0);
pub static OPEN_MENU_DEPTH: AtomicI32 = AtomicI32::new(0);

fn now_epoch_ms() -> u64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .unwrap_or_default()
        .as_millis() as u64
}

pub fn mark_menu_interaction() {
    LAST_MENU_INTERACTION_MS.store(now_epoch_ms(), Ordering::SeqCst);
}

pub fn is_recent_menu_interaction(window_ms: u64) -> bool {
    if OPEN_MENU_DEPTH.load(Ordering::SeqCst) > 0 {
        return true;
    }
    let last = LAST_MENU_INTERACTION_MS.load(Ordering::SeqCst);
    now_epoch_ms().saturating_sub(last) < window_ms
}

pub enum MenuEntry {
    Header(String),
    Separator,
    Item {
        text: String,
        glyph: Option<String>,
        checked: bool,
        bold: bool,
        destructive: bool,
        on_click: Option<Box<dyn FnOnce()>>,
    },
    Submenu {
        text: String,
        glyph: Option<String>,
        items: Vec<MenuEntry>,
    },
}

pub struct MenuBuilder {
    pub entries: Vec<MenuEntry>,
}

impl MenuBuilder {
    pub fn new() -> Self {
        Self {
            entries: Vec::new(),
        }
    }
    pub fn header(&mut self, text: impl Into<String>) {
        self.entries.push(MenuEntry::Header(text.into()));
    }
    pub fn separator(&mut self) {
        self.entries.push(MenuEntry::Separator);
    }
    pub fn item(
        &mut self,
        text: impl Into<String>,
        glyph: Option<&str>,
        checked: bool,
        bold: bool,
        destructive: bool,
        on_click: impl FnOnce() + 'static,
    ) {
        self.entries.push(MenuEntry::Item {
            text: text.into(),
            glyph: glyph.map(|s| s.to_string()),
            checked,
            bold,
            destructive,
            on_click: Some(Box::new(on_click)),
        });
    }
    pub fn submenu(&mut self, text: impl Into<String>, glyph: Option<&str>, sub: MenuBuilder) {
        self.entries.push(MenuEntry::Submenu {
            text: text.into(),
            glyph: glyph.map(|s| s.to_string()),
            items: sub.entries,
        });
    }
}

struct MenuWindowState {
    hwnd: HWND,
    is_sub: bool,
    parent_hwnd: HWND,
    child_hwnd: HWND,
    entries: Vec<MenuEntry>,
    rects: Vec<RectF>,
    hover_idx: i32,
    scale: f32,
    pad: i32,
    body_w: i32,
    body_h: i32,
    base_x: i32,
    base_y: i32,
    closing: bool,
    anim_start: Instant,
    anim_opening: bool,
    alpha_t: f32,
    surface: LayeredSurface,
    ctx: D2DContext,
}

thread_local! {
    static MENU_CLASS_REGISTERED: RefCell<bool> = const { RefCell::new(false) };
}

fn ensure_menu_class() -> Vec<u16> {
    let cls = to_wide("DynamicIslandRustMenu");
    MENU_CLASS_REGISTERED.with(|reg| {
        if !*reg.borrow() {
            unsafe {
                let hinst = GetModuleHandleW(None).unwrap_or_default();
                let wc = WNDCLASSW {
                    style: CS_HREDRAW | CS_VREDRAW,
                    lpfnWndProc: Some(menu_wnd_proc),
                    hInstance: hinst.into(),
                    hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(),
                    lpszClassName: PCWSTR(cls.as_ptr()),
                    ..Default::default()
                };
                let _ = RegisterClassW(&wc);
            }
            *reg.borrow_mut() = true;
        }
    });
    cls
}

pub fn show_context_menu(builder: MenuBuilder, screen_pt: POINT) {
    show_menu_internal(builder.entries, screen_pt, false, HWND::default());
}

fn show_menu_internal(
    entries: Vec<MenuEntry>,
    screen_pt: POINT,
    is_sub: bool,
    parent_hwnd: HWND,
) -> HWND {
    let Ok(ctx) = D2DContext::new() else {
        return HWND::default();
    };
    let s = get_monitor_dpi_at_point(screen_pt).clamp(1.0, 2.5);
    let pad = (18.0 * s).ceil() as i32;
    let pad_x = 6.0 * s;

    let has_lead = entries.iter().any(|e| match e {
        MenuEntry::Item { glyph, .. } | MenuEntry::Submenu { glyph, .. } => glyph.is_some(),
        _ => false,
    });
    let has_trail = entries.iter().any(|e| match e {
        MenuEntry::Item { checked: true, .. } | MenuEntry::Submenu { .. } => true,
        _ => false,
    });
    let lead_w = if has_lead { 28.0 * s } else { 0.0 };
    let trail_w = if has_trail { 26.0 * s } else { 0.0 };

    let mut max_text = 120.0 * s;
    for e in &entries {
        let (t, sz, w) = match e {
            MenuEntry::Header(t) => (t.as_str(), 11.5 * s, FontWeight::SemiBold),
            MenuEntry::Item { text, bold, .. } => (
                text.as_str(),
                13.0 * s,
                if *bold {
                    FontWeight::SemiBold
                } else {
                    FontWeight::Normal
                },
            ),
            MenuEntry::Submenu { text, .. } => (text.as_str(), 13.0 * s, FontWeight::Normal),
            MenuEntry::Separator => continue,
        };
        let mw = ctx.measure_text_width(t, "Segoe UI", sz, w);
        if mw > max_text {
            max_text = mw;
        }
    }

    let body_w = (pad_x * 2.0 + 10.0 * s + lead_w + max_text + 14.0 * s + trail_w)
        .clamp(210.0 * s, 440.0 * s)
        .ceil() as i32;

    let mut y = pad as f32 + 6.0 * s;
    let mut rects = Vec::with_capacity(entries.len());
    for e in &entries {
        let h = match e {
            MenuEntry::Header(_) => 28.0 * s,
            MenuEntry::Separator => 11.0 * s,
            MenuEntry::Item { .. } | MenuEntry::Submenu { .. } => 32.0 * s,
        };
        rects.push(RectF::new(
            pad as f32 + pad_x,
            y,
            body_w as f32 - pad_x * 2.0,
            h,
        ));
        y += h;
    }
    let body_h = (y - pad as f32 + 6.0 * s).ceil() as i32;
    let surf_w = body_w + pad * 2;
    let surf_h = body_h + pad * 2;

    let Ok(surface) = LayeredSurface::new(&ctx, surf_w, surf_h) else {
        return HWND::default();
    };

    // Clamp position inside monitor work area
    let mut bx = screen_pt.x - pad;
    let mut by = screen_pt.y - pad;
    unsafe {
        let hmon = MonitorFromPoint(screen_pt, MONITOR_DEFAULTTONEAREST);
        let mut mi = MONITORINFO {
            cbSize: std::mem::size_of::<MONITORINFO>() as u32,
            ..Default::default()
        };
        if GetMonitorInfoW(hmon, &mut mi).as_bool() {
            let w = mi.rcWork;
            if bx + pad + body_w > w.right - 6 {
                bx = (w.right - 6 - body_w - pad).max(w.left - pad + 4);
            }
            if by + pad + body_h > w.bottom - 6 {
                by = (w.bottom - 6 - body_h - pad).max(w.top - pad + 4);
            }
            if bx + pad < w.left + 4 {
                bx = w.left + 4 - pad;
            }
            if by + pad < w.top + 4 {
                by = w.top + 4 - pad;
            }
        }
    }

    let cls = ensure_menu_class();
    let ex = if is_sub {
        WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE
    } else {
        WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST
    };

    let hwnd = unsafe {
        let hinst = GetModuleHandleW(None).unwrap_or_default();
        CreateWindowExW(
            ex,
            PCWSTR(cls.as_ptr()),
            PCWSTR::null(),
            WS_POPUP,
            bx,
            by,
            surf_w,
            surf_h,
            HWND::default(),
            None,
            hinst,
            None,
        )
        .unwrap_or_default()
    };
    if hwnd.0.is_null() {
        return HWND::default();
    }

    let state = Box::new(MenuWindowState {
        hwnd,
        is_sub,
        parent_hwnd,
        child_hwnd: HWND::default(),
        entries,
        rects,
        hover_idx: -1,
        scale: s,
        pad,
        body_w,
        body_h,
        base_x: bx,
        base_y: by,
        closing: false,
        anim_start: Instant::now(),
        anim_opening: true,
        alpha_t: 0.01,
        surface,
        ctx,
    });

    OPEN_MENU_DEPTH.fetch_add(1, Ordering::SeqCst);
    mark_menu_interaction();

    unsafe {
        let ptr = Box::into_raw(state);
        SetWindowLongPtrW(hwnd, GWLP_USERDATA, ptr as isize);
        render_menu(&mut *ptr);
        let _ = ShowWindow(hwnd, if is_sub { SW_SHOWNOACTIVATE } else { SW_SHOW });
        if !is_sub {
            let _ = SetForegroundWindow(hwnd);
        }
        SetTimer(hwnd, 1, 10, None);
    }
    hwnd
}

fn render_menu(st: &mut MenuWindowState) {
    let s = st.scale;
    let pad = st.pad as f32;
    let bw = st.body_w as f32;
    let bh = st.body_h as f32;
    let body = RectF::new(pad, pad, bw, bh);

    if st.surface.begin_draw().is_err() {
        return;
    }

    // 6-layer soft shadow
    for i in (1..=6).rev() {
        let grow = i as f32 * 2.0 * s;
        let sh = RectF::new(
            body.x - grow,
            body.y - grow + 5.0 * s,
            body.w + grow * 2.0,
            body.h + grow * 2.0,
        );
        st.surface
            .fill_round_rect(sh, 14.0 * s + grow * 0.5, Rgba::new(0, 0, 0, 13));
    }

    // Glass dark body gradient
    st.surface.fill_round_rect_grad(
        body,
        14.0 * s,
        (body.x, body.y),
        (body.x, body.bottom()),
        &[
            (0.0, Rgba::new(30, 33, 46, 252)),
            (1.0, Rgba::new(17, 19, 28, 252)),
        ],
    );
    st.surface
        .stroke_round_rect(body, 14.0 * s, Rgba::new(255, 255, 255, 54), 1.0, None);
    st.surface.stroke_round_rect(
        body.inflate(-1.0, -1.0),
        (14.0 * s - 1.0).max(2.0),
        Rgba::new(255, 255, 255, 14),
        1.0,
        None,
    );

    let has_lead = st.entries.iter().any(|e| match e {
        MenuEntry::Item { glyph, .. } | MenuEntry::Submenu { glyph, .. } => glyph.is_some(),
        _ => false,
    });
    let lead_w = if has_lead { 28.0 * s } else { 0.0 };

    for (idx, entry) in st.entries.iter().enumerate() {
        let r = st.rects[idx];
        let hovered = idx as i32 == st.hover_idx;
        match entry {
            MenuEntry::Separator => {
                let y = r.y + r.h * 0.5;
                st.surface.draw_line(
                    r.x + 8.0 * s,
                    y,
                    r.right() - 8.0 * s,
                    y,
                    Rgba::new(255, 255, 255, 24),
                    1.0,
                    None,
                );
            }
            MenuEntry::Header(txt) => {
                let tr = RectF::new(r.x + 10.0 * s, r.y, r.w - 16.0 * s, r.h);
                st.surface.draw_text(
                    &st.ctx,
                    txt,
                    tr,
                    "Segoe UI",
                    11.5 * s,
                    FontWeight::SemiBold,
                    TextAlign::Left,
                    Rgba::rgb(168, 176, 196),
                    false,
                );
            }
            MenuEntry::Item {
                text,
                glyph,
                checked,
                bold,
                destructive,
                ..
            } => {
                if hovered {
                    let fill = if *destructive {
                        Rgba::new(255, 69, 58, 64)
                    } else {
                        Rgba::new(255, 255, 255, 40)
                    };
                    st.surface.fill_round_rect(r, 9.0 * s, fill);
                }
                let col = if *destructive {
                    if hovered {
                        Rgba::rgb(255, 132, 124)
                    } else {
                        Rgba::rgb(255, 105, 97)
                    }
                } else if hovered {
                    Rgba::rgb(255, 255, 255)
                } else {
                    Rgba::rgb(238, 241, 248)
                };
                if let Some(g) = glyph {
                    let sym = glyph_to_symbol(g);
                    st.surface.draw_text(
                        &st.ctx,
                        sym,
                        RectF::new(r.x + 6.0 * s, r.y, 20.0 * s, r.h),
                        "Segoe UI Symbol",
                        12.5 * s,
                        FontWeight::Normal,
                        TextAlign::Center,
                        col,
                        false,
                    );
                }
                let tr = RectF::new(
                    r.x + 10.0 * s + lead_w,
                    r.y,
                    r.w - 24.0 * s - lead_w,
                    r.h,
                );
                st.surface.draw_text(
                    &st.ctx,
                    text,
                    tr,
                    "Segoe UI",
                    13.0 * s,
                    if *bold {
                        FontWeight::SemiBold
                    } else {
                        FontWeight::Normal
                    },
                    TextAlign::Left,
                    col,
                    false,
                );
                if *checked {
                    st.surface.draw_text(
                        &st.ctx,
                        "✓",
                        RectF::new(r.right() - 22.0 * s, r.y, 18.0 * s, r.h),
                        "Segoe UI",
                        13.0 * s,
                        FontWeight::Bold,
                        TextAlign::Center,
                        Rgba::rgb(52, 211, 238),
                        false,
                    );
                }
            }
            MenuEntry::Submenu { text, glyph, .. } => {
                if hovered {
                    st.surface
                        .fill_round_rect(r, 9.0 * s, Rgba::new(255, 255, 255, 40));
                }
                let col = if hovered {
                    Rgba::rgb(255, 255, 255)
                } else {
                    Rgba::rgb(238, 241, 248)
                };
                if let Some(g) = glyph {
                    st.surface.draw_text(
                        &st.ctx,
                        glyph_to_symbol(g),
                        RectF::new(r.x + 6.0 * s, r.y, 20.0 * s, r.h),
                        "Segoe UI Symbol",
                        12.5 * s,
                        FontWeight::Normal,
                        TextAlign::Center,
                        col,
                        false,
                    );
                }
                let tr = RectF::new(
                    r.x + 10.0 * s + lead_w,
                    r.y,
                    r.w - 28.0 * s - lead_w,
                    r.h,
                );
                st.surface.draw_text(
                    &st.ctx,
                    text,
                    tr,
                    "Segoe UI",
                    13.0 * s,
                    FontWeight::Normal,
                    TextAlign::Left,
                    col,
                    false,
                );
                st.surface.draw_text(
                    &st.ctx,
                    "›",
                    RectF::new(r.right() - 20.0 * s, r.y, 16.0 * s, r.h),
                    "Segoe UI",
                    15.0 * s,
                    FontWeight::SemiBold,
                    TextAlign::Center,
                    Rgba::rgb(172, 180, 200),
                    false,
                );
            }
        }
    }

    st.surface.end_draw();

    let y_off = if st.anim_opening {
        (-6.0 * s * (1.0 - st.alpha_t)).round() as i32
    } else {
        (-3.0 * s * (1.0 - st.alpha_t)).round() as i32
    };
    let alpha = (st.alpha_t * 255.0).round().clamp(1.0, 255.0) as u8;
    st.surface
        .present(st.hwnd, st.base_x, st.base_y + y_off, alpha, None);
}

fn glyph_to_symbol(g: &str) -> &'static str {
    match g {
        "play" => "▶",
        "pause" => "❚❚",
        "star" => "★",
        "gear" => "⚙",
        "open" => "↗",
        "trash" => "✕",
        "note" => "♪",
        "web" => "🌐",
        "power" => "⏻",
        "refresh" => "↻",
        "center" => "◎",
        "plus" => "+",
        "check" => "✓",
        _ => "•",
    }
}

fn start_close(st: &mut MenuWindowState) {
    if st.closing {
        return;
    }
    st.closing = true;
    st.anim_opening = false;
    st.anim_start = Instant::now();
    if !st.child_hwnd.0.is_null() {
        unsafe {
            let _ = DestroyWindow(st.child_hwnd);
        }
        st.child_hwnd = HWND::default();
    }
}

unsafe extern "system" fn menu_wnd_proc(
    hwnd: HWND,
    msg: u32,
    wparam: WPARAM,
    lparam: LPARAM,
) -> LRESULT {
    let ptr = GetWindowLongPtrW(hwnd, GWLP_USERDATA) as *mut MenuWindowState;
    if ptr.is_null() {
        return DefWindowProcW(hwnd, msg, wparam, lparam);
    }
    let st = &mut *ptr;

    match msg {
        WM_MOUSEACTIVATE => {
            if st.is_sub {
                return LRESULT(MA_NOACTIVATE as isize);
            }
        }
        WM_TIMER => {
            let elapsed = st.anim_start.elapsed().as_secs_f32();
            if st.anim_opening {
                let t = (elapsed / 0.15).clamp(0.0, 1.0);
                let ease = 1.0 - (1.0 - t).powi(3);
                st.alpha_t = ease;
                render_menu(st);
                if t >= 1.0 {
                    let _ = KillTimer(hwnd, 1);
                }
            } else {
                let t = (elapsed / 0.10).clamp(0.0, 1.0);
                st.alpha_t = 1.0 - t;
                render_menu(st);
                if t >= 1.0 {
                    let _ = KillTimer(hwnd, 1);
                    let _ = DestroyWindow(hwnd);
                }
            }
            return LRESULT(0);
        }
        WM_MOUSEMOVE => {
            if !st.closing {
                let x = (lparam.0 & 0xFFFF) as i16 as f32;
                let y = ((lparam.0 >> 16) & 0xFFFF) as i16 as f32;
                let mut hit = -1;
                for (i, r) in st.rects.iter().enumerate() {
                    if !matches!(st.entries[i], MenuEntry::Separator | MenuEntry::Header(_))
                        && r.contains(x, y)
                    {
                        hit = i as i32;
                        break;
                    }
                }
                if hit != st.hover_idx {
                    st.hover_idx = hit;
                    if !st.child_hwnd.0.is_null() {
                        let _ = DestroyWindow(st.child_hwnd);
                        st.child_hwnd = HWND::default();
                    }
                    if hit >= 0 {
                        if let MenuEntry::Submenu { items, .. } = &mut st.entries[hit as usize] {
                            let sub_items = std::mem::take(items);
                            if !sub_items.is_empty() {
                                let pt = POINT {
                                    x: st.base_x + st.pad + st.body_w + 2,
                                    y: st.base_y + st.rects[hit as usize].y as i32,
                                };
                                st.child_hwnd = show_menu_internal(sub_items, pt, true, hwnd);
                            }
                        }
                    }
                    render_menu(st);
                }
            }
            return LRESULT(0);
        }
        WM_LBUTTONDOWN => {
            mark_menu_interaction();
            if !st.closing {
                let x = (lparam.0 & 0xFFFF) as i16 as f32;
                let y = ((lparam.0 >> 16) & 0xFFFF) as i16 as f32;
                for (i, r) in st.rects.iter().enumerate() {
                    if r.contains(x, y) {
                        if let MenuEntry::Item { on_click, .. } = &mut st.entries[i] {
                            let cb = on_click.take();
                            start_close(st);
                            if st.is_sub && !st.parent_hwnd.0.is_null() {
                                let _ = DestroyWindow(st.parent_hwnd);
                            }
                            let _ = SetTimer(hwnd, 1, 10, None);
                            if let Some(f) = cb {
                                f();
                            }
                            return LRESULT(0);
                        }
                    }
                }
            }
            return LRESULT(0);
        }
        WM_LBUTTONUP => {
            mark_menu_interaction();
            return LRESULT(0);
        }
        WM_KEYDOWN => {
            if wparam.0 as u16 == VK_ESCAPE.0 {
                start_close(st);
                let _ = SetTimer(hwnd, 1, 10, None);
                return LRESULT(0);
            }
        }
        WM_ACTIVATE => {
            if (wparam.0 & 0xFFFF) == 0 && !st.is_sub && st.child_hwnd.0.is_null() {
                start_close(st);
                let _ = SetTimer(hwnd, 1, 10, None);
            }
            return LRESULT(0);
        }
        WM_DESTROY => {
            let _ = KillTimer(hwnd, 1);
            if !st.child_hwnd.0.is_null() {
                let _ = DestroyWindow(st.child_hwnd);
            }
            OPEN_MENU_DEPTH.fetch_sub(1, Ordering::SeqCst);
            SetWindowLongPtrW(hwnd, GWLP_USERDATA, 0);
            let _ = Box::from_raw(ptr);
            return LRESULT(0);
        }
        _ => {}
    }
    DefWindowProcW(hwnd, msg, wparam, lparam)
}
