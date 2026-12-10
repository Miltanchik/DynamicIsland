use crate::config::{save_config_debounced, set_autostart_enabled, IslandConfigData};
use crate::gfx::{D2DContext, FontWeight, LayeredSurface, RectF, TextAlign};
use crate::sound::{play_timer_sound, stop_timer_sound};
use crate::theme::{resolve_island_theme_accents, Rgba, SettingsPalette};
use crate::ui_update::show_update_dialog;
use crate::updater::UpdateManager;
use crate::win32::{apply_dwm_rounded_corners, enumerate_monitors, to_wide};
use std::cell::RefCell;
use std::sync::{Arc, Mutex};
use windows::core::PCWSTR;
use windows::Win32::Foundation::{HWND, LPARAM, LRESULT, POINT, WPARAM};
use windows::Win32::System::LibraryLoader::GetModuleHandleW;
use windows::Win32::UI::Input::KeyboardAndMouse::{VK_ESCAPE, VK_NUMPAD1, VK_NUMPAD4};
use windows::Win32::UI::WindowsAndMessaging::{
    CreateWindowExW, DefWindowProcW, DestroyWindow, GetCursorPos, GetSystemMetrics,
    GetWindowLongPtrW, KillTimer, LoadCursorW, PostQuitMessage, RegisterClassW,
    SetForegroundWindow, SetTimer, SetWindowLongPtrW, ShowWindow, CS_HREDRAW, CS_VREDRAW,
    GWLP_USERDATA, IDC_ARROW, SM_CXSCREEN, SM_CYSCREEN, SW_SHOW, WM_CHAR, WM_DESTROY, WM_KEYDOWN,
    WM_LBUTTONDOWN, WM_LBUTTONUP, WM_MOUSEMOVE, WM_MOUSEWHEEL, WM_TIMER, WNDCLASSW, WS_EX_LAYERED,
    WS_EX_TOPMOST, WS_POPUP,
};

const SET_W: i32 = 880;
const SET_H: i32 = 640;

#[derive(Clone)]
enum HitAction {
    Close,
    ExitApp,
    OpenUpdates,
    ResetDefaults,
    SelectTab(usize),
    ToggleBool(&'static str),
    SetString(&'static str, String),
    SetInt(&'static str, i32),
    TestTimerSound,
    StopTimerSound,
    StartNumericEdit(&'static str, i32, i32),
}

#[derive(Clone)]
struct HitZone {
    rect: RectF,
    action: HitAction,
}

struct SliderZone {
    rect: RectF,
    key: &'static str,
    min: i32,
    max: i32,
}

struct SettingsState {
    hwnd: HWND,
    x: i32,
    y: i32,
    dragging_win: bool,
    drag_off: POINT,
    active_tab: usize,
    active_slider: Option<(&'static str, RectF, i32, i32)>,
    editing_key: Option<(&'static str, String, i32, i32)>,
    preview_expanded: bool,
    hits: Vec<HitZone>,
    sliders: Vec<SliderZone>,
    cfg: Arc<Mutex<IslandConfigData>>,
    updater: Arc<UpdateManager>,
    on_apply: Arc<dyn Fn() + Send + Sync>,
    surface: LayeredSurface,
    ctx: D2DContext,
}

thread_local! {
    static SET_CLASS_REG: RefCell<bool> = const { RefCell::new(false) };
    static ACTIVE_SET_HWND: RefCell<HWND> = RefCell::new(HWND::default());
}

fn ensure_set_class() -> Vec<u16> {
    let cls = to_wide("DynamicIslandRustSettings");
    SET_CLASS_REG.with(|r| {
        if !*r.borrow() {
            unsafe {
                let hinst = GetModuleHandleW(None).unwrap_or_default();
                let wc = WNDCLASSW {
                    style: CS_HREDRAW | CS_VREDRAW,
                    lpfnWndProc: Some(set_wnd_proc),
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

pub fn show_settings_window(
    cfg: Arc<Mutex<IslandConfigData>>,
    updater: Arc<UpdateManager>,
    on_apply: Arc<dyn Fn() + Send + Sync>,
) {
    let existing = ACTIVE_SET_HWND.with(|h| *h.borrow());
    if !existing.0.is_null() {
        unsafe {
            let _ = ShowWindow(existing, SW_SHOW);
            let _ = SetForegroundWindow(existing);
        }
        return;
    }

    let Ok(ctx) = D2DContext::new() else { return };
    let Ok(surface) = LayeredSurface::new(&ctx, SET_W, SET_H) else {
        return;
    };
    let (x, y) = unsafe {
        let sw = GetSystemMetrics(SM_CXSCREEN);
        let sh = GetSystemMetrics(SM_CYSCREEN);
        ((sw - SET_W) / 2, (sh - SET_H) / 2)
    };

    let cls = ensure_set_class();
    let hwnd = unsafe {
        let hinst = GetModuleHandleW(None).unwrap_or_default();
        CreateWindowExW(
            WS_EX_LAYERED | WS_EX_TOPMOST,
            PCWSTR(cls.as_ptr()),
            PCWSTR::null(),
            WS_POPUP,
            x,
            y,
            SET_W,
            SET_H,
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
    ACTIVE_SET_HWND.with(|h| *h.borrow_mut() = hwnd);

    let st = Box::new(SettingsState {
        hwnd,
        x,
        y,
        dragging_win: false,
        drag_off: POINT { x: 0, y: 0 },
        active_tab: 0,
        active_slider: None,
        editing_key: None,
        preview_expanded: false,
        hits: Vec::new(),
        sliders: Vec::new(),
        cfg,
        updater,
        on_apply,
        surface,
        ctx,
    });

    unsafe {
        let ptr = Box::into_raw(st);
        SetWindowLongPtrW(hwnd, GWLP_USERDATA, ptr as isize);
        render_settings(&mut *ptr);
        let _ = ShowWindow(hwnd, SW_SHOW);
        let _ = SetForegroundWindow(hwnd);
        SetTimer(hwnd, 1, 250, None);
    }
}

fn apply_slider_val(cfg: &mut IslandConfigData, key: &str, val: i32) {
    match key {
        "idle_width" => cfg.idle_width = val,
        "idle_height" => cfg.idle_height = val,
        "expanded_width" => cfg.expanded_width = val,
        "expanded_height" => cfg.expanded_height = val,
        "corner_radius" => cfg.corner_radius = val,
        "ui_scale_percent" => cfg.ui_scale_percent = val,
        "anim_duration_ms" => cfg.anim_duration_ms = val,
        "spring_overshoot_pct" => cfg.spring_overshoot_pct = val,
        "collapse_delay_ms" => cfg.collapse_delay_ms = val,
        "pomodoro_minutes" => cfg.pomodoro_minutes = val,
        "eq_bar_count" => cfg.eq_bar_count = val,
        "eq_sensitivity_pct" => cfg.eq_sensitivity_pct = val,
        "exp_eq_bar_count" => cfg.exp_eq_bar_count = val,
        "exp_eq_opacity_pct" => cfg.exp_eq_opacity_pct = val,
        "horizontal_offset" => cfg.horizontal_offset = val,
        "top_margin" => cfg.top_margin = val,
        "bg_opacity" => cfg.bg_opacity = val,
        "border_glow" => cfg.border_glow = val,
        "download_threshold_mbps" => cfg.download_threshold_mbps = val,
        _ => {}
    }
}

fn render_settings(st: &mut SettingsState) {
    let cfg = st.cfg.lock().unwrap().clone();
    let pal = SettingsPalette::from_config(&cfg);
    st.hits.clear();
    st.sliders.clear();

    if st.surface.begin_draw().is_err() {
        return;
    }

    let w = SET_W as f32;
    let h = SET_H as f32;
    let full = RectF::new(0.0, 0.0, w, h);

    st.surface.fill_round_rect(full, 10.0, pal.chassis);
    st.surface
        .fill_round_rect(RectF::new(0.0, 0.0, w, 36.0), 10.0, pal.header_bar);
    st.surface
        .draw_line(0.0, 36.0, w, 36.0, pal.border, 1.0, None);
    st.surface
        .stroke_round_rect(full.inflate(-0.5, -0.5), 10.0, pal.border_hi, 1.0, None);

    // Header bar
    st.surface.draw_text(
        &st.ctx,
        "DYNAMIC ISLAND // KINETIC STAGE & DECK  v4.0.0 RUST",
        RectF::new(14.0, 0.0, 380.0, 36.0),
        "Consolas",
        12.0,
        FontWeight::Bold,
        TextAlign::Left,
        pal.text_main,
        false,
    );
    st.surface.draw_text(
        &st.ctx,
        "1–4 ВКЛАДКИ • КОЛЕСО ±1 • КЛИК = ВВОД",
        RectF::new(380.0, 0.0, 220.0, 36.0),
        "Consolas",
        10.0,
        FontWeight::Normal,
        TextAlign::Center,
        pal.text_dim,
        false,
    );

    draw_hw_btn(st, &pal, RectF::new(w - 270.0, 6.0, 92.0, 24.0), "ОБНОВЛЕНИЯ", false, false, HitAction::OpenUpdates);
    draw_hw_btn(st, &pal, RectF::new(w - 172.0, 6.0, 82.0, 24.0), "ВЫХОД APP", false, true, HitAction::ExitApp);
    draw_hw_btn(st, &pal, RectF::new(w - 84.0, 6.0, 74.0, 24.0), "ГОТОВО ✕", true, false, HitAction::Close);

    // Zone 1: Live Interactive Stage
    let stage = RectF::new(14.0, 44.0, w - 28.0, 140.0);
    st.surface.fill_round_rect(stage, 8.0, pal.stage_bg);
    st.surface
        .stroke_round_rect(stage, 8.0, pal.border, 1.0, None);
    let (acc1, acc2) = resolve_island_theme_accents(&cfg.theme_preset, 255);
    let pw = (cfg.idle_width as f32).clamp(180.0, 420.0);
    let ph = (cfg.idle_height as f32).clamp(28.0, 56.0);
    let pill = RectF::new(stage.x + (stage.w - pw) * 0.5, stage.y + 42.0, pw, ph);
    st.surface
        .fill_round_rect(pill, ph * 0.5, Rgba::rgb(10, 12, 18));
    st.surface.stroke_round_rect_grad(
        pill,
        ph * 0.5,
        (pill.x, pill.y),
        (pill.right(), pill.y),
        &[(0.0, acc1), (1.0, acc2)],
        1.5,
    );
    st.surface.draw_text(
        &st.ctx,
        "12:00   ♪  Dynamic Island Native Rust  4.0.0",
        pill,
        "Segoe UI",
        11.5,
        FontWeight::SemiBold,
        TextAlign::Center,
        Rgba::rgb(245, 247, 252),
        false,
    );
    st.surface.draw_text(
        &st.ctx,
        &format!(
            "LIVE STAGE • {}×{}px • R:{}px • SCALE:{}% • {}",
            cfg.idle_width, cfg.idle_height, cfg.corner_radius, cfg.ui_scale_percent, cfg.theme_preset
        ),
        RectF::new(stage.x + 12.0, stage.y + 8.0, stage.w - 24.0, 18.0),
        "Consolas",
        10.5,
        FontWeight::Normal,
        TextAlign::Left,
        pal.text_muted,
        false,
    );

    // Zone 2: 4-Tab Mode Rail (keys 1-4)
    let tabs = [
        "1 · ФИЗИКА И ФОРМА",
        "2 · МОДУЛИ ОСТРОВА",
        "3 · ЭКРАН И РЕЖИМЫ",
        "4 · СКИН И СИСТЕМА",
    ];
    let tab_w = 186.0;
    for (i, t) in tabs.iter().enumerate() {
        let r = RectF::new(14.0 + i as f32 * (tab_w + 6.0), 192.0, tab_w, 30.0);
        let active = st.active_tab == i;
        st.surface.fill_round_rect(
            r,
            6.0,
            if active { pal.accent } else { pal.deck_card },
        );
        st.surface.stroke_round_rect(r, 6.0, pal.border, 1.0, None);
        st.surface.draw_text(
            &st.ctx,
            t,
            r,
            "Consolas",
            11.0,
            FontWeight::Bold,
            TextAlign::Center,
            if active {
                Rgba::rgb(12, 14, 18)
            } else {
                pal.text_main
            },
            false,
        );
        st.hits.push(HitZone {
            rect: r,
            action: HitAction::SelectTab(i),
        });
    }
    draw_hw_btn(st, &pal, RectF::new(w - 94.0, 194.0, 80.0, 26.0), "↺ СБРОС", false, false, HitAction::ResetDefaults);

    // Zone 3: Bento Deck for active tab
    let deck_y = 232.0;
    let deck_h = h - deck_y - 14.0;
    match st.active_tab {
        0 => paint_tab_physics(st, &cfg, &pal, deck_y, deck_h),
        1 => paint_tab_modules(st, &cfg, &pal, deck_y, deck_h),
        2 => paint_tab_screen(st, &cfg, &pal, deck_y, deck_h),
        _ => paint_tab_skin(st, &cfg, &pal, deck_y, deck_h),
    }

    st.surface.end_draw();
    st.surface.present(st.hwnd, st.x, st.y, 255, None);
}

fn draw_bento(st: &SettingsState, pal: &SettingsPalette, r: RectF, title: &str) {
    st.surface.fill_round_rect(r, 8.0, pal.deck_card);
    st.surface.stroke_round_rect(r, 8.0, pal.border, 1.0, None);
    st.surface.draw_text(
        &st.ctx,
        title,
        RectF::new(r.x + 12.0, r.y + 6.0, r.w - 24.0, 20.0),
        "Consolas",
        11.0,
        FontWeight::Bold,
        TextAlign::Left,
        pal.accent,
        false,
    );
    st.surface
        .draw_line(r.x + 10.0, r.y + 28.0, r.right() - 10.0, r.y + 28.0, pal.border, 1.0, None);
}

fn draw_hw_btn(
    st: &mut SettingsState,
    pal: &SettingsPalette,
    r: RectF,
    label: &str,
    primary: bool,
    danger: bool,
    action: HitAction,
) {
    let bg = if primary {
        pal.accent
    } else if danger {
        Rgba::new(255, 69, 58, 52)
    } else {
        pal.deck_inset
    };
    let fg = if primary {
        Rgba::rgb(12, 14, 18)
    } else if danger {
        Rgba::rgb(255, 118, 112)
    } else {
        pal.text_main
    };
    st.surface.fill_round_rect(r, 5.0, bg);
    st.surface.stroke_round_rect(r, 5.0, pal.border, 1.0, None);
    st.surface.draw_text(
        &st.ctx,
        label,
        r,
        "Consolas",
        10.5,
        FontWeight::Bold,
        TextAlign::Center,
        fg,
        false,
    );
    st.hits.push(HitZone { rect: r, action });
}

fn draw_slider(
    st: &mut SettingsState,
    pal: &SettingsPalette,
    r: RectF,
    label: &str,
    key: &'static str,
    val: i32,
    min: i32,
    max: i32,
    suffix: &str,
) {
    st.surface.fill_round_rect(r, 6.0, pal.deck_inset);
    st.surface.draw_text(
        &st.ctx,
        label,
        RectF::new(r.x + 10.0, r.y + 4.0, r.w - 86.0, 18.0),
        "Segoe UI",
        11.0,
        FontWeight::SemiBold,
        TextAlign::Left,
        pal.text_muted,
        false,
    );
    let val_r = RectF::new(r.right() - 74.0, r.y + 3.0, 66.0, 19.0);
    let is_editing = st.editing_key.as_ref().map(|(k, _, _, _)| *k == key).unwrap_or(false);
    st.surface.fill_round_rect(
        val_r,
        4.0,
        if is_editing { pal.accent } else { pal.well_bg },
    );
    let disp = if let Some((ek, ref buf, _, _)) = st.editing_key {
        if ek == key {
            format!("{}|", buf)
        } else {
            format!("{}{}", val, suffix)
        }
    } else {
        format!("{}{}", val, suffix)
    };
    st.surface.draw_text(
        &st.ctx,
        &disp,
        val_r,
        "Consolas",
        11.0,
        FontWeight::Bold,
        TextAlign::Center,
        if is_editing {
            Rgba::rgb(12, 14, 18)
        } else {
            pal.text_main
        },
        false,
    );
    st.hits.push(HitZone {
        rect: val_r,
        action: HitAction::StartNumericEdit(key, min, max),
    });

    let track = RectF::new(r.x + 10.0, r.y + 30.0, r.w - 20.0, 6.0);
    st.surface.fill_round_rect(track, 3.0, pal.well_bg);
    let ratio = ((val - min) as f32 / (max - min).max(1) as f32).clamp(0.0, 1.0);
    st.surface.fill_round_rect(
        RectF::new(track.x, track.y, (track.w * ratio).max(4.0), track.h),
        3.0,
        pal.accent,
    );
    st.surface
        .fill_circle(track.x + track.w * ratio, track.y + 3.0, 5.5, Rgba::rgb(255, 255, 255));
    st.sliders.push(SliderZone {
        rect: RectF::new(track.x - 4.0, track.y - 8.0, track.w + 8.0, 22.0),
        key,
        min,
        max,
    });
}

fn draw_toggle(
    st: &mut SettingsState,
    pal: &SettingsPalette,
    r: RectF,
    label: &str,
    key: &'static str,
    on: bool,
) {
    st.surface.fill_round_rect(r, 6.0, pal.deck_inset);
    st.surface.draw_text(
        &st.ctx,
        label,
        RectF::new(r.x + 10.0, r.y, r.w - 76.0, r.h),
        "Segoe UI",
        11.5,
        FontWeight::SemiBold,
        TextAlign::Left,
        pal.text_main,
        false,
    );
    let pill = RectF::new(r.right() - 62.0, r.y + 4.0, 54.0, r.h - 8.0);
    st.surface
        .fill_round_rect(pill, 4.0, if on { pal.accent } else { pal.well_bg });
    st.surface.draw_text(
        &st.ctx,
        if on { "● ON" } else { "OFF" },
        pill,
        "Consolas",
        10.5,
        FontWeight::Bold,
        TextAlign::Center,
        if on {
            Rgba::rgb(12, 14, 18)
        } else {
            pal.text_muted
        },
        false,
    );
    st.hits.push(HitZone {
        rect: r,
        action: HitAction::ToggleBool(key),
    });
}

fn paint_tab_physics(st: &mut SettingsState, cfg: &IslandConfigData, pal: &SettingsPalette, y: f32, h: f32) {
    let left = RectF::new(14.0, y, 424.0, h);
    let right = RectF::new(446.0, y, 420.0, h);
    draw_bento(st, pal, left, "ГЕОМЕТРИЯ И ПРОПОРЦИИ");
    draw_bento(st, pal, right, "ФИЗИКА ПРУЖИНЫ И ОТКЛИК");

    let lx = left.x + 10.0;
    let lw = left.w - 20.0;
    draw_slider(st, pal, RectF::new(lx, left.y + 36.0, lw, 46.0), "ШИРИНА КОМПАКТ", "idle_width", cfg.idle_width, 160, 480, "px");
    draw_slider(st, pal, RectF::new(lx, left.y + 88.0, lw, 46.0), "ВЫСОТА КОМПАКТ", "idle_height", cfg.idle_height, 26, 68, "px");
    draw_slider(st, pal, RectF::new(lx, left.y + 140.0, lw, 46.0), "ШИРИНА РАСКРЫТОГО", "expanded_width", cfg.expanded_width, 360, 860, "px");
    draw_slider(st, pal, RectF::new(lx, left.y + 192.0, lw, 46.0), "ВЫСОТА РАСКРЫТОГО", "expanded_height", cfg.expanded_height, 165, 430, "px");
    draw_slider(st, pal, RectF::new(lx, left.y + 244.0, lw, 46.0), "РАДИУС СКРУГЛЕНИЯ", "corner_radius", cfg.corner_radius, 12, 48, "px");
    draw_slider(st, pal, RectF::new(lx, left.y + 296.0, lw, 46.0), "МАСШТАБ UI", "ui_scale_percent", cfg.ui_scale_percent, 80, 150, "%");

    let rx = right.x + 10.0;
    let rw = right.w - 20.0;
    draw_slider(st, pal, RectF::new(rx, right.y + 36.0, rw, 46.0), "СКОРОСТЬ АНИМАЦИИ", "anim_duration_ms", cfg.anim_duration_ms, 120, 800, "ms");
    draw_slider(st, pal, RectF::new(rx, right.y + 88.0, rw, 46.0), "УПРУГОСТЬ ПРУЖИНЫ", "spring_overshoot_pct", cfg.spring_overshoot_pct, 75, 180, "%");
    draw_slider(st, pal, RectF::new(rx, right.y + 140.0, rw, 46.0), "ЗАДЕРЖКА СВОРАЧИВАНИЯ", "collapse_delay_ms", cfg.collapse_delay_ms, 100, 3000, "ms");
    draw_toggle(st, pal, RectF::new(rx, right.y + 202.0, rw, 34.0), "РАСКРЫВАТЬ ПРИ НАВЕДЕНИИ (HOVER)", "expand_on_hover", cfg.expand_on_hover);
    draw_toggle(st, pal, RectF::new(rx, right.y + 244.0, rw, 34.0), "СВОБОДНЫЙ РЕСАЙЗ LCTRL + МЫШЬ (ВНЕ ИГР)", "enable_lctrl_resize", cfg.enable_lctrl_resize);
}

fn paint_tab_modules(st: &mut SettingsState, cfg: &IslandConfigData, pal: &SettingsPalette, y: f32, h: f32) {
    let left = RectF::new(14.0, y, 424.0, h);
    let right = RectF::new(446.0, y, 420.0, h);
    draw_bento(st, pal, left, "АКТИВНЫЕ МОДУЛИ ОСТРОВА");
    draw_bento(st, pal, right, "ТАЙМЕР, ЭКВАЛАЙЗЕР И СОН");

    let lx = left.x + 10.0;
    let lw = left.w - 20.0;
    draw_toggle(st, pal, RectF::new(lx, left.y + 36.0, lw, 32.0), "ЧАСЫ (24Ч)", "show_clock", cfg.show_clock);
    draw_toggle(st, pal, RectF::new(lx, left.y + 74.0, lw, 32.0), "ЗАРЯД БАТАРЕИ", "show_battery", cfg.show_battery);
    draw_toggle(st, pal, RectF::new(lx, left.y + 112.0, lw, 32.0), "ОБЛОЖКА В КОМПАКТ-РЕЖИМЕ", "show_compact_cover", cfg.show_compact_cover);
    draw_toggle(st, pal, RectF::new(lx, left.y + 150.0, lw, 32.0), "LIVE-УВЕДОМЛЕНИЯ (ТРЕКИ / ЗВУК)", "enable_live_activities", cfg.enable_live_activities);
    draw_toggle(st, pal, RectF::new(lx, left.y + 188.0, lw, 32.0), "ЗОНА DROPZONE", "show_dropzone", cfg.show_dropzone);
    draw_toggle(st, pal, RectF::new(lx, left.y + 226.0, lw, 32.0), "СИСТЕМНАЯ ТЕЛЕМЕТРИЯ (CPU / RAM / NET)", "show_telemetry", cfg.show_telemetry);
    draw_toggle(st, pal, RectF::new(lx, left.y + 264.0, lw, 32.0), "ХРАНИЛИЩЕ СКРИНШОТОВ (VAULT)", "enable_screenshot_vault", cfg.enable_screenshot_vault);
    draw_toggle(st, pal, RectF::new(lx, left.y + 302.0, lw, 32.0), "КОНТРОЛЬ ЗАГРУЗОК (АВТО-СОН)", "enable_download_watchdog", cfg.enable_download_watchdog);

    let rx = right.x + 10.0;
    let rw = right.w - 20.0;
    draw_slider(st, pal, RectF::new(rx, right.y + 36.0, rw, 46.0), "ТАЙМЕР POMODORO (МИН)", "pomodoro_minutes", cfg.pomodoro_minutes, 1, 240, "м");
    draw_hw_btn(st, pal, RectF::new(rx, right.y + 88.0, 195.0, 28.0), "▶ ТЕСТ ЗВУКА ТАЙМЕРА", false, false, HitAction::TestTimerSound);
    draw_hw_btn(st, pal, RectF::new(rx + 203.0, right.y + 88.0, rw - 203.0, 28.0), "■ СТОП ЗВУК", false, false, HitAction::StopTimerSound);
    draw_slider(st, pal, RectF::new(rx, right.y + 124.0, rw, 46.0), "КОМПАКТ ЭКВАЛАЙЗЕР (ПОЛОС)", "eq_bar_count", cfg.eq_bar_count, 4, 12, "");
    draw_slider(st, pal, RectF::new(rx, right.y + 176.0, rw, 46.0), "ЧУВСТВИТЕЛЬНОСТЬ ЭКВАЛАЙЗЕРА", "eq_sensitivity_pct", cfg.eq_sensitivity_pct, 40, 220, "%");
    draw_slider(st, pal, RectF::new(rx, right.y + 228.0, rw, 46.0), "РАСКРЫТЫЙ ЭКВАЛАЙЗЕР (ПОЛОС)", "exp_eq_bar_count", cfg.exp_eq_bar_count, 8, 48, "");
    draw_slider(st, pal, RectF::new(rx, right.y + 280.0, rw, 46.0), "ПОРОГ ЗАГРУЗКИ (MB/S)", "download_threshold_mbps", cfg.download_threshold_mbps, 1, 50, "M");
}

fn paint_tab_screen(st: &mut SettingsState, cfg: &IslandConfigData, pal: &SettingsPalette, y: f32, h: f32) {
    let left = RectF::new(14.0, y, 424.0, h);
    let right = RectF::new(446.0, y, 420.0, h);
    draw_bento(st, pal, left, "ПОЗИЦИЯ И МОНИТОР");
    draw_bento(st, pal, right, "ИГРОВОЙ РЕЖИМ, ВИДЕО И ПРИЗРАК");

    let lx = left.x + 10.0;
    let lw = left.w - 20.0;
    let mons = enumerate_monitors();
    let chip_w = (lw - 8.0 * (mons.len().saturating_sub(1) as f32)) / (mons.len().max(1) as f32);
    for (i, m) in mons.iter().enumerate() {
        let cr = RectF::new(lx + i as f32 * (chip_w + 8.0), left.y + 38.0, chip_w, 28.0);
        let active = cfg.monitor_index == i as i32;
        draw_hw_btn(
            st,
            pal,
            cr,
            &format!("MON {} ({}Hz)", i + 1, m.refresh_hz),
            active,
            false,
            HitAction::SetInt("monitor_index", i as i32),
        );
    }
    draw_slider(st, pal, RectF::new(lx, left.y + 82.0, lw, 46.0), "СДВИГ ПО X", "horizontal_offset", cfg.horizontal_offset, -500, 500, "px");
    draw_slider(st, pal, RectF::new(lx, left.y + 136.0, lw, 46.0), "ОТСТУП СВЕРХУ Y", "top_margin", cfg.top_margin, 0, 120, "px");
    draw_hw_btn(st, pal, RectF::new(lx, left.y + 196.0, 160.0, 28.0), "ЦЕНТР [0, +8]", false, false, HitAction::SetInt("center_pos", 0));

    let rx = right.x + 10.0;
    let rw = right.w - 20.0;
    let modes = ["Неоновая телеметрия", "Авто-скрытие", "Только по клику"];
    let mw = (rw - 12.0) / 3.0;
    for (i, m) in modes.iter().enumerate() {
        let mr = RectF::new(rx + i as f32 * (mw + 6.0), right.y + 38.0, mw, 28.0);
        draw_hw_btn(
            st,
            pal,
            mr,
            match i {
                0 => "Неон-телеметрия",
                1 => "Авто-скрытие",
                _ => "По клику",
            },
            cfg.fullscreen_mode == *m,
            false,
            HitAction::SetString("fullscreen_mode", (*m).to_string()),
        );
    }
    draw_toggle(st, pal, RectF::new(rx, right.y + 80.0, rw, 34.0), "СКРЫВАТЬ ПРИ ПОЛНОЭКРАННОМ ВИДЕО", "hide_on_video_playback", cfg.hide_on_video_playback);
    draw_toggle(st, pal, RectF::new(rx, right.y + 122.0, rw, 34.0), "РЕЖИМ «ПРИЗРАКА» (20% OPACITY)", "enable_ghost_mode", cfg.enable_ghost_mode);
    draw_toggle(st, pal, RectF::new(rx, right.y + 164.0, rw, 34.0), "ПРИОРИТЕТ ЯНДЕКС МУЗЫКИ / SPOTIFY", "prefer_music_players", cfg.prefer_music_players);
    st.surface.draw_text(
        &st.ctx,
        "ИГРОВОЙ РЕЖИМ: окно строго пассивно (WS_EX_TRANSPARENT | WS_EX_NOACTIVATE)\nи полностью игнорирует клавишу Ctrl в играх.",
        RectF::new(rx, right.y + 212.0, rw, 44.0),
        "Segoe UI",
        11.0,
        FontWeight::Normal,
        TextAlign::Left,
        pal.text_muted,
        true,
    );
}

fn paint_tab_skin(st: &mut SettingsState, cfg: &IslandConfigData, pal: &SettingsPalette, y: f32, h: f32) {
    let left = RectF::new(14.0, y, 424.0, h);
    let right = RectF::new(446.0, y, 420.0, h);
    draw_bento(st, pal, left, "АКЦЕНТНЫЕ ТЕМЫ ОСТРОВА (9 ПРОФИЛЕЙ)");
    draw_bento(st, pal, right, "ТЕМА НАСТРОЕК И СИСТЕМА");

    let themes = [
        "Kinetic Orange",
        "Acid Lime",
        "Dinasmic Neon",
        "Apple Blue",
        "iOS Cyan-Purple",
        "Yandex Gold-Yellow",
        "Spotify Neon Green",
        "Crimson Sunset",
        "Minimal White",
    ];
    let lx = left.x + 10.0;
    let cw = (left.w - 32.0) / 3.0;
    for (i, t) in themes.iter().enumerate() {
        let row = (i / 3) as f32;
        let col = (i % 3) as f32;
        let r = RectF::new(lx + col * (cw + 6.0), left.y + 38.0 + row * 34.0, cw, 28.0);
        draw_hw_btn(
            st,
            pal,
            r,
            t,
            cfg.theme_preset == *t,
            false,
            HitAction::SetString("theme_preset", (*t).to_string()),
        );
    }
    draw_slider(st, pal, RectF::new(lx, left.y + 150.0, left.w - 20.0, 46.0), "НЕПРОЗРАЧНОСТЬ ФОНА", "bg_opacity", cfg.bg_opacity, 120, 255, "");
    draw_slider(st, pal, RectF::new(lx, left.y + 204.0, left.w - 20.0, 46.0), "СВЕЧЕНИЕ КОНТУРА", "border_glow", cfg.border_glow, 0, 140, "");

    let rx = right.x + 10.0;
    let rw = right.w - 20.0;
    let ui_themes = ["Kinetic Dark", "Daylight Light", "Cyber Neon", "Monochrome"];
    let uw = (rw - 18.0) / 4.0;
    for (i, ut) in ui_themes.iter().enumerate() {
        let r = RectF::new(rx + i as f32 * (uw + 6.0), right.y + 38.0, uw, 28.0);
        draw_hw_btn(
            st,
            pal,
            r,
            match i {
                0 => "Тёмная",
                1 => "Светлая",
                2 => "Неон",
                _ => "Моно",
            },
            cfg.settings_theme_preset == *ut,
            false,
            HitAction::SetString("settings_theme_preset", (*ut).to_string()),
        );
    }
    draw_toggle(st, pal, RectF::new(rx, right.y + 80.0, rw, 34.0), "СИНХРОНИЗИРОВАТЬ АКЦЕНТ С ОСТРОВОМ", "settings_sync_island_accent", cfg.settings_sync_island_accent);
    draw_toggle(st, pal, RectF::new(rx, right.y + 122.0, rw, 34.0), "АВТОЗАПУСК ВМЕСТЕ С WINDOWS", "autostart", cfg.autostart);
    draw_toggle(st, pal, RectF::new(rx, right.y + 164.0, rw, 34.0), "АВТОМАТИЧЕСКАЯ ПРОВЕРКА ОБНОВЛЕНИЙ", "auto_update_enabled", cfg.auto_update_enabled);
    draw_hw_btn(st, pal, RectF::new(rx, right.y + 212.0, rw, 32.0), "ПРОВЕРИТЬ ОБНОВЛЕНИЯ СЕЙЧАС (GITHUB)", true, false, HitAction::OpenUpdates);
}

unsafe extern "system" fn set_wnd_proc(
    hwnd: HWND,
    msg: u32,
    wparam: WPARAM,
    lparam: LPARAM,
) -> LRESULT {
    let ptr = GetWindowLongPtrW(hwnd, GWLP_USERDATA) as *mut SettingsState;
    if ptr.is_null() {
        return DefWindowProcW(hwnd, msg, wparam, lparam);
    }
    let st = &mut *ptr;

    match msg {
        WM_TIMER => {
            render_settings(st);
            return LRESULT(0);
        }
        WM_MOUSEMOVE => {
            let x = (lparam.0 & 0xFFFF) as i16 as f32;
            if st.dragging_win {
                let mut cp = POINT::default();
                let _ = GetCursorPos(&mut cp);
                st.x = cp.x - st.drag_off.x;
                st.y = cp.y - st.drag_off.y;
                st.surface.present(st.hwnd, st.x, st.y, 255, None);
                return LRESULT(0);
            }
            if let Some((key, rect, min, max)) = st.active_slider {
                let t = ((x - rect.x) / rect.w.max(1.0)).clamp(0.0, 1.0);
                let val = (min as f32 + t * (max - min) as f32).round() as i32;
                if let Ok(mut c) = st.cfg.lock() {
                    apply_slider_val(&mut c, key, val);
                    save_config_debounced(&c);
                }
                (st.on_apply)();
                render_settings(st);
                return LRESULT(0);
            }
            return LRESULT(0);
        }
        WM_LBUTTONDOWN => {
            let x = (lparam.0 & 0xFFFF) as i16 as f32;
            let y = ((lparam.0 >> 16) & 0xFFFF) as i16 as f32;
            st.editing_key = None;

            if let Some(sl) = st.sliders.iter().find(|s| s.rect.contains(x, y)) {
                let t = ((x - sl.rect.x) / sl.rect.w.max(1.0)).clamp(0.0, 1.0);
                let val = (sl.min as f32 + t * (sl.max - sl.min) as f32).round() as i32;
                st.active_slider = Some((sl.key, sl.rect, sl.min, sl.max));
                if let Ok(mut c) = st.cfg.lock() {
                    apply_slider_val(&mut c, sl.key, val);
                    save_config_debounced(&c);
                }
                (st.on_apply)();
                render_settings(st);
                return LRESULT(0);
            }

            if let Some(hit) = st.hits.iter().find(|h| h.rect.contains(x, y)).cloned() {
                match hit.action {
                    HitAction::Close => {
                        let _ = DestroyWindow(hwnd);
                        return LRESULT(0);
                    }
                    HitAction::ExitApp => {
                        PostQuitMessage(0);
                        return LRESULT(0);
                    }
                    HitAction::OpenUpdates => {
                        let c = st.cfg.lock().unwrap().clone();
                        st.updater.check_for_updates_async(c, true, || {});
                        show_update_dialog(Arc::clone(&st.updater), Arc::clone(&st.cfg));
                    }
                    HitAction::ResetDefaults => {
                        if let Ok(mut c) = st.cfg.lock() {
                            let apps = c.pinned_apps.clone();
                            let likes = c.liked_tracks.clone();
                            *c = IslandConfigData::default();
                            c.pinned_apps = apps;
                            c.liked_tracks = likes;
                            save_config_debounced(&c);
                        }
                        (st.on_apply)();
                    }
                    HitAction::SelectTab(i) => st.active_tab = i,
                    HitAction::ToggleBool(k) => {
                        if let Ok(mut c) = st.cfg.lock() {
                            match k {
                                "expand_on_hover" => c.expand_on_hover = !c.expand_on_hover,
                                "enable_lctrl_resize" => c.enable_lctrl_resize = !c.enable_lctrl_resize,
                                "show_clock" => c.show_clock = !c.show_clock,
                                "show_battery" => c.show_battery = !c.show_battery,
                                "show_compact_cover" => c.show_compact_cover = !c.show_compact_cover,
                                "enable_live_activities" => c.enable_live_activities = !c.enable_live_activities,
                                "show_dropzone" => c.show_dropzone = !c.show_dropzone,
                                "show_telemetry" => c.show_telemetry = !c.show_telemetry,
                                "enable_screenshot_vault" => c.enable_screenshot_vault = !c.enable_screenshot_vault,
                                "enable_download_watchdog" => c.enable_download_watchdog = !c.enable_download_watchdog,
                                "hide_on_video_playback" => c.hide_on_video_playback = !c.hide_on_video_playback,
                                "enable_ghost_mode" => c.enable_ghost_mode = !c.enable_ghost_mode,
                                "prefer_music_players" => c.prefer_music_players = !c.prefer_music_players,
                                "settings_sync_island_accent" => c.settings_sync_island_accent = !c.settings_sync_island_accent,
                                "autostart" => {
                                    c.autostart = !c.autostart;
                                    set_autostart_enabled(c.autostart);
                                }
                                "auto_update_enabled" => c.auto_update_enabled = !c.auto_update_enabled,
                                _ => {}
                            }
                            save_config_debounced(&c);
                        }
                        (st.on_apply)();
                    }
                    HitAction::SetString(k, v) => {
                        if let Ok(mut c) = st.cfg.lock() {
                            match k {
                                "fullscreen_mode" => {
                                    c.hide_in_fullscreen = v == "Авто-скрытие";
                                    c.fullscreen_mode = v;
                                }
                                "theme_preset" => c.theme_preset = v,
                                "settings_theme_preset" => c.settings_theme_preset = v,
                                _ => {}
                            }
                            save_config_debounced(&c);
                        }
                        (st.on_apply)();
                    }
                    HitAction::SetInt(k, v) => {
                        if let Ok(mut c) = st.cfg.lock() {
                            match k {
                                "monitor_index" => c.monitor_index = v,
                                "center_pos" => {
                                    c.horizontal_offset = 0;
                                    c.top_margin = 8;
                                }
                                _ => {}
                            }
                            save_config_debounced(&c);
                        }
                        (st.on_apply)();
                    }
                    HitAction::TestTimerSound => {
                        let c = st.cfg.lock().unwrap().clone();
                        play_timer_sound(&c.timer_sound_preset, &c.timer_custom_sound_path);
                    }
                    HitAction::StopTimerSound => stop_timer_sound(),
                    HitAction::StartNumericEdit(k, min, max) => {
                        st.editing_key = Some((k, String::new(), min, max));
                    }
                }
                render_settings(st);
                return LRESULT(0);
            }

            if y <= 36.0 {
                st.dragging_win = true;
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
            st.dragging_win = false;
            st.active_slider = None;
            return LRESULT(0);
        }
        WM_MOUSEWHEEL => {
            let x = (lparam.0 & 0xFFFF) as i16 as f32 - st.x as f32;
            let y = ((lparam.0 >> 16) & 0xFFFF) as i16 as f32 - st.y as f32;
            let delta = ((wparam.0 >> 16) as i16).signum() as i32;
            if let Some(sl) = st.sliders.iter().find(|s| s.rect.inflate(40.0, 20.0).contains(x, y)) {
                if let Ok(mut c) = st.cfg.lock() {
                    let cur = match sl.key {
                        "idle_width" => c.idle_width,
                        "idle_height" => c.idle_height,
                        "expanded_width" => c.expanded_width,
                        "expanded_height" => c.expanded_height,
                        "corner_radius" => c.corner_radius,
                        "ui_scale_percent" => c.ui_scale_percent,
                        "anim_duration_ms" => c.anim_duration_ms,
                        "spring_overshoot_pct" => c.spring_overshoot_pct,
                        "collapse_delay_ms" => c.collapse_delay_ms,
                        "pomodoro_minutes" => c.pomodoro_minutes,
                        "eq_bar_count" => c.eq_bar_count,
                        "eq_sensitivity_pct" => c.eq_sensitivity_pct,
                        "exp_eq_bar_count" => c.exp_eq_bar_count,
                        "horizontal_offset" => c.horizontal_offset,
                        "top_margin" => c.top_margin,
                        "bg_opacity" => c.bg_opacity,
                        "border_glow" => c.border_glow,
                        "download_threshold_mbps" => c.download_threshold_mbps,
                        _ => sl.min,
                    };
                    apply_slider_val(&mut c, sl.key, (cur + delta).clamp(sl.min, sl.max));
                    save_config_debounced(&c);
                }
                (st.on_apply)();
                render_settings(st);
            }
            return LRESULT(0);
        }
        WM_CHAR => {
            if let Some((key, ref mut buf, min, max)) = st.editing_key {
                let ch = wparam.0 as u8 as char;
                if ch == '\r' {
                    if let Ok(v) = buf.parse::<i32>() {
                        if let Ok(mut c) = st.cfg.lock() {
                            apply_slider_val(&mut c, key, v.clamp(min, max));
                            save_config_debounced(&c);
                        }
                        (st.on_apply)();
                    }
                    st.editing_key = None;
                    render_settings(st);
                    return LRESULT(0);
                } else if ch == '\u{8}' {
                    buf.pop();
                    render_settings(st);
                    return LRESULT(0);
                } else if ch.is_ascii_digit() || (ch == '-' && buf.is_empty() && min < 0) {
                    if buf.len() < 5 {
                        buf.push(ch);
                        render_settings(st);
                    }
                    return LRESULT(0);
                }
            }
        }
        WM_KEYDOWN => {
            let vk = wparam.0 as u16;
            if vk == VK_ESCAPE.0 {
                if st.editing_key.is_some() {
                    st.editing_key = None;
                    render_settings(st);
                } else {
                    let _ = DestroyWindow(hwnd);
                }
                return LRESULT(0);
            }
            // Keys 1-4 switch tabs ONLY when not typing in a numeric input box!
            if st.editing_key.is_none() {
                if (b'1' as u16..=b'4' as u16).contains(&vk) {
                    st.active_tab = (vk - b'1' as u16) as usize;
                    render_settings(st);
                    return LRESULT(0);
                }
                if (VK_NUMPAD1.0..=VK_NUMPAD4.0).contains(&vk) {
                    st.active_tab = (vk - VK_NUMPAD1.0) as usize;
                    render_settings(st);
                    return LRESULT(0);
                }
            }
        }
        WM_DESTROY => {
            let _ = KillTimer(hwnd, 1);
            ACTIVE_SET_HWND.with(|h| *h.borrow_mut() = HWND::default());
            SetWindowLongPtrW(hwnd, GWLP_USERDATA, 0);
            let _ = Box::from_raw(ptr);
            return LRESULT(0);
        }
        _ => {}
    }
    DefWindowProcW(hwnd, msg, wparam, lparam)
}
