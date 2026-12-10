use crate::theme::Rgba;
use crate::win32::to_wide;
use std::ffi::c_void;
use windows::core::{Interface, PCWSTR};
use windows::Win32::Foundation::{HWND, POINT, RECT, SIZE};
use windows::Win32::Graphics::Direct2D::Common::{
    D2D1_ALPHA_MODE_PREMULTIPLIED, D2D1_COLOR_F, D2D1_GRADIENT_STOP, D2D1_PIXEL_FORMAT,
    D2D_POINT_2F, D2D_RECT_F, D2D_SIZE_U,
};
use windows::Win32::Graphics::Direct2D::{
    D2D1CreateFactory, ID2D1Bitmap, ID2D1DCRenderTarget, ID2D1Factory, ID2D1GradientStopCollection,
    ID2D1Layer, ID2D1LinearGradientBrush, ID2D1RenderTarget, ID2D1SolidColorBrush,
    ID2D1StrokeStyle, D2D1_ANTIALIAS_MODE_PER_PRIMITIVE, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR,
    D2D1_BITMAP_PROPERTIES, D2D1_CAP_STYLE_ROUND, D2D1_DASH_STYLE_DASH, D2D1_DASH_STYLE_SOLID,
    D2D1_ELLIPSE, D2D1_EXTEND_MODE_CLAMP, D2D1_FACTORY_TYPE_SINGLE_THREADED,
    D2D1_FEATURE_LEVEL_DEFAULT, D2D1_GAMMA_2_2, D2D1_LAYER_OPTIONS_NONE, D2D1_LAYER_PARAMETERS,
    D2D1_LINE_JOIN_ROUND, D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES, D2D1_RENDER_TARGET_PROPERTIES,
    D2D1_RENDER_TARGET_TYPE_DEFAULT, D2D1_RENDER_TARGET_USAGE_NONE, D2D1_ROUNDED_RECT,
    D2D1_STROKE_STYLE_PROPERTIES, D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE,
};
use windows::Win32::Graphics::DirectWrite::{
    DWriteCreateFactory, IDWriteFactory, IDWriteTextFormat, IDWriteTextLayout,
    DWRITE_FACTORY_TYPE_SHARED, DWRITE_FONT_STRETCH_NORMAL, DWRITE_FONT_STYLE_NORMAL,
    DWRITE_FONT_WEIGHT_BOLD, DWRITE_FONT_WEIGHT_MEDIUM, DWRITE_FONT_WEIGHT_NORMAL,
    DWRITE_FONT_WEIGHT_SEMI_BOLD, DWRITE_PARAGRAPH_ALIGNMENT_CENTER,
    DWRITE_PARAGRAPH_ALIGNMENT_NEAR, DWRITE_TEXT_ALIGNMENT_CENTER, DWRITE_TEXT_ALIGNMENT_LEADING,
    DWRITE_TEXT_ALIGNMENT_TRAILING, DWRITE_TRIMMING, DWRITE_TRIMMING_GRANULARITY_CHARACTER,
    DWRITE_WORD_WRAPPING_NO_WRAP, DWRITE_WORD_WRAPPING_WRAP,
};
use windows::Win32::Graphics::Dxgi::Common::DXGI_FORMAT_B8G8R8A8_UNORM;
use windows::Win32::Graphics::Gdi::{
    CreateCompatibleDC, CreateDIBSection, DeleteDC, DeleteObject, SelectObject, AC_SRC_ALPHA,
    AC_SRC_OVER, BITMAPINFO, BITMAPINFOHEADER, BI_RGB, BLENDFUNCTION, DIB_RGB_COLORS, HBITMAP,
    HDC, HGDIOBJ,
};
use windows::Win32::Graphics::Imaging::{
    CLSID_WICImagingFactory, GUID_WICPixelFormat32bppPBGRA, IWICBitmapSource, IWICImagingFactory,
    WICBitmapDitherTypeNone, WICBitmapInterpolationModeHighQualityCubic,
    WICBitmapPaletteTypeCustom, WICDecodeMetadataCacheOnLoad,
};
use windows::Win32::System::Com::{CoCreateInstance, CLSCTX_INPROC_SERVER};
use windows::Win32::UI::WindowsAndMessaging::{
    UpdateLayeredWindow, UpdateLayeredWindowIndirect, ULW_ALPHA, UPDATELAYEREDWINDOWINFO,
};

#[derive(Debug, Clone, Copy)]
pub struct RectF {
    pub x: f32,
    pub y: f32,
    pub w: f32,
    pub h: f32,
}

impl RectF {
    pub const fn new(x: f32, y: f32, w: f32, h: f32) -> Self {
        Self { x, y, w, h }
    }
    pub fn right(self) -> f32 {
        self.x + self.w
    }
    pub fn bottom(self) -> f32 {
        self.y + self.h
    }
    pub fn contains(self, px: f32, py: f32) -> bool {
        px >= self.x && px <= self.x + self.w && py >= self.y && py <= self.y + self.h
    }
    pub fn inflate(self, dx: f32, dy: f32) -> Self {
        Self {
            x: self.x - dx,
            y: self.y - dy,
            w: (self.w + dx * 2.0).max(0.0),
            h: (self.h + dy * 2.0).max(0.0),
        }
    }
    pub fn to_d2d(self) -> D2D_RECT_F {
        D2D_RECT_F {
            left: self.x,
            top: self.y,
            right: self.x + self.w,
            bottom: self.y + self.h,
        }
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum TextAlign {
    Left,
    Center,
    Right,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum FontWeight {
    Normal,
    Medium,
    SemiBold,
    Bold,
}

pub struct D2DContext {
    pub d2d_factory: ID2D1Factory,
    pub dwrite_factory: IDWriteFactory,
    pub round_stroke: ID2D1StrokeStyle,
    pub dash_stroke: ID2D1StrokeStyle,
}

impl D2DContext {
    pub fn new() -> windows::core::Result<Self> {
        unsafe {
            let d2d_factory: ID2D1Factory =
                D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, None)?;
            let dwrite_factory: IDWriteFactory =
                DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED)?;

            let round_props = D2D1_STROKE_STYLE_PROPERTIES {
                startCap: D2D1_CAP_STYLE_ROUND,
                endCap: D2D1_CAP_STYLE_ROUND,
                dashCap: D2D1_CAP_STYLE_ROUND,
                lineJoin: D2D1_LINE_JOIN_ROUND,
                miterLimit: 10.0,
                dashStyle: D2D1_DASH_STYLE_SOLID,
                dashOffset: 0.0,
            };
            let round_stroke = d2d_factory.CreateStrokeStyle(&round_props, None)?;

            let dash_props = D2D1_STROKE_STYLE_PROPERTIES {
                startCap: D2D1_CAP_STYLE_ROUND,
                endCap: D2D1_CAP_STYLE_ROUND,
                dashCap: D2D1_CAP_STYLE_ROUND,
                lineJoin: D2D1_LINE_JOIN_ROUND,
                miterLimit: 10.0,
                dashStyle: D2D1_DASH_STYLE_DASH,
                dashOffset: 0.0,
            };
            let dash_stroke = d2d_factory.CreateStrokeStyle(&dash_props, None)?;

            Ok(Self {
                d2d_factory,
                dwrite_factory,
                round_stroke,
                dash_stroke,
            })
        }
    }

    pub fn create_dc_target(&self) -> windows::core::Result<ID2D1DCRenderTarget> {
        unsafe {
            let props = D2D1_RENDER_TARGET_PROPERTIES {
                r#type: D2D1_RENDER_TARGET_TYPE_DEFAULT,
                pixelFormat: D2D1_PIXEL_FORMAT {
                    format: DXGI_FORMAT_B8G8R8A8_UNORM,
                    alphaMode: D2D1_ALPHA_MODE_PREMULTIPLIED,
                },
                dpiX: 96.0,
                dpiY: 96.0,
                usage: D2D1_RENDER_TARGET_USAGE_NONE,
                minLevel: D2D1_FEATURE_LEVEL_DEFAULT,
            };
            let rt = self.d2d_factory.CreateDCRenderTarget(&props)?;
            rt.SetAntialiasMode(D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);
            // Critical for transparent layered windows: Grayscale AA eliminates ClearType stair-stepping
            rt.SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
            Ok(rt)
        }
    }

    pub fn text_format(
        &self,
        family: &str,
        size_px: f32,
        weight: FontWeight,
        align: TextAlign,
        wrap: bool,
    ) -> windows::core::Result<IDWriteTextFormat> {
        unsafe {
            let fam_w = to_wide(family);
            let loc_w = to_wide("ru-RU");
            let dw_weight = match weight {
                FontWeight::Normal => DWRITE_FONT_WEIGHT_NORMAL,
                FontWeight::Medium => DWRITE_FONT_WEIGHT_MEDIUM,
                FontWeight::SemiBold => DWRITE_FONT_WEIGHT_SEMI_BOLD,
                FontWeight::Bold => DWRITE_FONT_WEIGHT_BOLD,
            };
            let fmt = self.dwrite_factory.CreateTextFormat(
                PCWSTR(fam_w.as_ptr()),
                None,
                dw_weight,
                DWRITE_FONT_STYLE_NORMAL,
                DWRITE_FONT_STRETCH_NORMAL,
                size_px.max(6.0),
                PCWSTR(loc_w.as_ptr()),
            )?;
            let _ = fmt.SetTextAlignment(match align {
                TextAlign::Left => DWRITE_TEXT_ALIGNMENT_LEADING,
                TextAlign::Center => DWRITE_TEXT_ALIGNMENT_CENTER,
                TextAlign::Right => DWRITE_TEXT_ALIGNMENT_TRAILING,
            });
            let _ = fmt.SetParagraphAlignment(if wrap {
                DWRITE_PARAGRAPH_ALIGNMENT_NEAR
            } else {
                DWRITE_PARAGRAPH_ALIGNMENT_CENTER
            });
            let _ = fmt.SetWordWrapping(if wrap {
                DWRITE_WORD_WRAPPING_WRAP
            } else {
                DWRITE_WORD_WRAPPING_NO_WRAP
            });
            if !wrap {
                if let Ok(ellipsis) = self.dwrite_factory.CreateEllipsisTrimmingSign(&fmt) {
                    let trim = DWRITE_TRIMMING {
                        granularity: DWRITE_TRIMMING_GRANULARITY_CHARACTER,
                        delimiter: 0,
                        delimiterCount: 0,
                    };
                    let _ = fmt.SetTrimming(&trim, &ellipsis);
                }
            }
            Ok(fmt)
        }
    }

    pub fn measure_text_width(&self, text: &str, family: &str, size_px: f32, weight: FontWeight) -> f32 {
        unsafe {
            if let Ok(fmt) = self.text_format(family, size_px, weight, TextAlign::Left, false) {
                let w: Vec<u16> = text.encode_utf16().collect();
                if let Ok(layout) = self
                    .dwrite_factory
                    .CreateTextLayout(&w, &fmt, 4096.0, 200.0)
                {
                    let mut metrics = Default::default();
                    if layout.GetMetrics(&mut metrics).is_ok() {
                        return metrics.widthIncludingTrailingWhitespace;
                    }
                }
            }
            (text.chars().count() as f32) * size_px * 0.56
        }
    }

    pub fn create_layout(
        &self,
        text: &str,
        fmt: &IDWriteTextFormat,
        max_w: f32,
        max_h: f32,
    ) -> windows::core::Result<IDWriteTextLayout> {
        unsafe {
            let w: Vec<u16> = text.encode_utf16().collect();
            self.dwrite_factory
                .CreateTextLayout(&w, fmt, max_w.max(1.0), max_h.max(1.0))
        }
    }
}

/// Persistent 32-bit premultiplied BGRA DIB + Direct2D DC RenderTarget for flicker-free layered windows
pub struct LayeredSurface {
    pub width: i32,
    pub height: i32,
    pub hdc: HDC,
    pub hbmp: HBITMAP,
    pub old_obj: HGDIOBJ,
    pub bits: *mut u8,
    pub rt: ID2D1DCRenderTarget,
}

impl LayeredSurface {
    pub fn new(ctx: &D2DContext, width: i32, height: i32) -> windows::core::Result<Self> {
        let width = width.max(1);
        let height = height.max(1);
        unsafe {
            let hdc = CreateCompatibleDC(HDC::default());
            let mut bmi = BITMAPINFO::default();
            bmi.bmiHeader = BITMAPINFOHEADER {
                biSize: std::mem::size_of::<BITMAPINFOHEADER>() as u32,
                biWidth: width,
                biHeight: -height, // top-down DIB
                biPlanes: 1,
                biBitCount: 32,
                biCompression: BI_RGB.0,
                ..Default::default()
            };
            let mut bits: *mut c_void = std::ptr::null_mut();
            let hbmp = CreateDIBSection(hdc, &bmi, DIB_RGB_COLORS, &mut bits, None, 0)?;
            let old_obj = SelectObject(hdc, HGDIOBJ(hbmp.0));
            let rt = ctx.create_dc_target()?;
            Ok(Self {
                width,
                height,
                hdc,
                hbmp,
                old_obj,
                bits: bits as *mut u8,
                rt,
            })
        }
    }

    pub fn clear_all(&self) {
        unsafe {
            if !self.bits.is_null() {
                std::ptr::write_bytes(self.bits, 0, (self.width * self.height * 4) as usize);
            }
        }
    }

    pub fn begin_draw(&self) -> windows::core::Result<()> {
        self.clear_all();
        unsafe {
            let rc = RECT {
                left: 0,
                top: 0,
                right: self.width,
                bottom: self.height,
            };
            self.rt.BindDC(self.hdc, &rc)?;
            self.rt.BeginDraw();
            self.rt.Clear(Some(&D2D1_COLOR_F {
                r: 0.0,
                g: 0.0,
                b: 0.0,
                a: 0.0,
            }));
            Ok(())
        }
    }

    pub fn end_draw(&self) {
        unsafe {
            let _ = self.rt.EndDraw(None, None);
        }
    }

    pub fn present(&self, hwnd: HWND, x: i32, y: i32, alpha: u8, dirty: Option<RECT>) {
        unsafe {
            let pt_dst = POINT { x, y };
            let size = SIZE {
                cx: self.width,
                cy: self.height,
            };
            let pt_src = POINT { x: 0, y: 0 };
            let blend = BLENDFUNCTION {
                BlendOp: AC_SRC_OVER as u8,
                BlendFlags: 0,
                SourceConstantAlpha: alpha,
                AlphaFormat: AC_SRC_ALPHA as u8,
            };
            if let Some(drc) = dirty {
                let info = UPDATELAYEREDWINDOWINFO {
                    cbSize: std::mem::size_of::<UPDATELAYEREDWINDOWINFO>() as u32,
                    hdcDst: HDC::default(),
                    pptDst: &pt_dst,
                    psize: &size,
                    hdcSrc: self.hdc,
                    pptSrc: &pt_src,
                    crKey: windows::Win32::Foundation::COLORREF(0),
                    pblend: &blend,
                    dwFlags: ULW_ALPHA,
                    prcDirty: &drc,
                };
                if UpdateLayeredWindowIndirect(hwnd, &info).as_bool() {
                    return;
                }
            }
            let _ = UpdateLayeredWindow(
                hwnd,
                HDC::default(),
                Some(&pt_dst),
                Some(&size),
                self.hdc,
                Some(&pt_src),
                windows::Win32::Foundation::COLORREF(0),
                Some(&blend),
                ULW_ALPHA,
            );
        }
    }

    // ---- Drawing Primitives ----
    pub fn brush(&self, color: Rgba) -> windows::core::Result<ID2D1SolidColorBrush> {
        unsafe {
            let rt: ID2D1RenderTarget = self.rt.cast()?;
            rt.CreateSolidColorBrush(&color.to_d2d(), None)
        }
    }

    pub fn linear_brush(
        &self,
        p0: (f32, f32),
        p1: (f32, f32),
        stops: &[(f32, Rgba)],
    ) -> windows::core::Result<ID2D1LinearGradientBrush> {
        unsafe {
            let rt: ID2D1RenderTarget = self.rt.cast()?;
            let d2d_stops: Vec<D2D1_GRADIENT_STOP> = stops
                .iter()
                .map(|(pos, col)| D2D1_GRADIENT_STOP {
                    position: *pos,
                    color: col.to_d2d(),
                })
                .collect();
            let col: ID2D1GradientStopCollection = rt.CreateGradientStopCollection(
                &d2d_stops,
                D2D1_GAMMA_2_2,
                D2D1_EXTEND_MODE_CLAMP,
            )?;
            let props = D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES {
                startPoint: D2D_POINT_2F { x: p0.0, y: p0.1 },
                endPoint: D2D_POINT_2F { x: p1.0, y: p1.1 },
            };
            rt.CreateLinearGradientBrush(&props, None, &col)
        }
    }

    pub fn fill_round_rect(&self, r: RectF, radius: f32, color: Rgba) {
        if r.w <= 0.5 || r.h <= 0.5 || color.a == 0 {
            return;
        }
        unsafe {
            if let Ok(br) = self.brush(color) {
                let rad = radius.min(r.w * 0.5).min(r.h * 0.5);
                let rr = D2D1_ROUNDED_RECT {
                    rect: r.to_d2d(),
                    radiusX: rad,
                    radiusY: rad,
                };
                self.rt.FillRoundedRectangle(&rr, &br);
            }
        }
    }

    pub fn fill_round_rect_grad(
        &self,
        r: RectF,
        radius: f32,
        p0: (f32, f32),
        p1: (f32, f32),
        stops: &[(f32, Rgba)],
    ) {
        if r.w <= 0.5 || r.h <= 0.5 {
            return;
        }
        unsafe {
            if let Ok(br) = self.linear_brush(p0, p1, stops) {
                let rad = radius.min(r.w * 0.5).min(r.h * 0.5);
                let rr = D2D1_ROUNDED_RECT {
                    rect: r.to_d2d(),
                    radiusX: rad,
                    radiusY: rad,
                };
                self.rt.FillRoundedRectangle(&rr, &br);
            }
        }
    }

    pub fn stroke_round_rect(
        &self,
        r: RectF,
        radius: f32,
        color: Rgba,
        width: f32,
        style: Option<&ID2D1StrokeStyle>,
    ) {
        if r.w <= 0.5 || r.h <= 0.5 || color.a == 0 {
            return;
        }
        unsafe {
            if let Ok(br) = self.brush(color) {
                let rad = radius.min(r.w * 0.5).min(r.h * 0.5);
                let rr = D2D1_ROUNDED_RECT {
                    rect: r.to_d2d(),
                    radiusX: rad,
                    radiusY: rad,
                };
                self.rt.DrawRoundedRectangle(&rr, &br, width, style);
            }
        }
    }

    pub fn stroke_round_rect_grad(
        &self,
        r: RectF,
        radius: f32,
        p0: (f32, f32),
        p1: (f32, f32),
        stops: &[(f32, Rgba)],
        width: f32,
    ) {
        if r.w <= 0.5 || r.h <= 0.5 {
            return;
        }
        unsafe {
            if let Ok(br) = self.linear_brush(p0, p1, stops) {
                let rad = radius.min(r.w * 0.5).min(r.h * 0.5);
                let rr = D2D1_ROUNDED_RECT {
                    rect: r.to_d2d(),
                    radiusX: rad,
                    radiusY: rad,
                };
                self.rt.DrawRoundedRectangle(&rr, &br, width, None);
            }
        }
    }

    pub fn fill_circle(&self, cx: f32, cy: f32, rad: f32, color: Rgba) {
        if rad <= 0.2 || color.a == 0 {
            return;
        }
        unsafe {
            if let Ok(br) = self.brush(color) {
                let e = D2D1_ELLIPSE {
                    point: D2D_POINT_2F { x: cx, y: cy },
                    radiusX: rad,
                    radiusY: rad,
                };
                self.rt.FillEllipse(&e, &br);
            }
        }
    }

    pub fn stroke_circle(&self, cx: f32, cy: f32, rad: f32, color: Rgba, width: f32) {
        if rad <= 0.2 || color.a == 0 {
            return;
        }
        unsafe {
            if let Ok(br) = self.brush(color) {
                let e = D2D1_ELLIPSE {
                    point: D2D_POINT_2F { x: cx, y: cy },
                    radiusX: rad,
                    radiusY: rad,
                };
                self.rt.DrawEllipse(&e, &br, width, None);
            }
        }
    }

    pub fn draw_line(
        &self,
        x0: f32,
        y0: f32,
        x1: f32,
        y1: f32,
        color: Rgba,
        width: f32,
        style: Option<&ID2D1StrokeStyle>,
    ) {
        if color.a == 0 {
            return;
        }
        unsafe {
            if let Ok(br) = self.brush(color) {
                self.rt.DrawLine(
                    D2D_POINT_2F { x: x0, y: y0 },
                    D2D_POINT_2F { x: x1, y: y1 },
                    &br,
                    width,
                    style,
                );
            }
        }
    }

    pub fn draw_text(
        &self,
        ctx: &D2DContext,
        text: &str,
        r: RectF,
        family: &str,
        size_px: f32,
        weight: FontWeight,
        align: TextAlign,
        color: Rgba,
        wrap: bool,
    ) {
        if text.is_empty() || r.w <= 1.0 || r.h <= 1.0 || color.a == 0 {
            return;
        }
        unsafe {
            if let (Ok(fmt), Ok(br)) = (
                ctx.text_format(family, size_px, weight, align, wrap),
                self.brush(color),
            ) {
                let w: Vec<u16> = text.encode_utf16().collect();
                self.rt.DrawText(
                    &w,
                    &fmt,
                    &r.to_d2d(),
                    &br,
                    windows::Win32::Graphics::Direct2D::D2D1_DRAW_TEXT_OPTIONS_CLIP,
                    windows::Win32::Graphics::DirectWrite::DWRITE_MEASURING_MODE_NATURAL,
                );
            }
        }
    }

    pub fn create_bitmap_bgra(&self, bgra: &[u8], w: u32, h: u32) -> Option<ID2D1Bitmap> {
        if w == 0 || h == 0 || bgra.len() < (w * h * 4) as usize {
            return None;
        }
        unsafe {
            let props = D2D1_BITMAP_PROPERTIES {
                pixelFormat: D2D1_PIXEL_FORMAT {
                    format: DXGI_FORMAT_B8G8R8A8_UNORM,
                    alphaMode: D2D1_ALPHA_MODE_PREMULTIPLIED,
                },
                dpiX: 96.0,
                dpiY: 96.0,
            };
            self.rt
                .CreateBitmap(
                    D2D_SIZE_U { width: w, height: h },
                    Some(bgra.as_ptr() as *const c_void),
                    w * 4,
                    &props,
                )
                .ok()
        }
    }

    pub fn draw_bitmap(&self, bmp: &ID2D1Bitmap, dst: RectF, opacity: f32) {
        unsafe {
            self.rt.DrawBitmap(
                bmp,
                Some(&dst.to_d2d()),
                opacity.clamp(0.0, 1.0),
                D2D1_BITMAP_INTERPOLATION_MODE_LINEAR,
                None,
            );
        }
    }

    pub fn push_rounded_clip(&self, ctx: &D2DContext, r: RectF, radius: f32) -> Option<ID2D1Layer> {
        if r.w <= 0.5 || r.h <= 0.5 {
            return None;
        }
        unsafe {
            let rad = radius.min(r.w * 0.5).min(r.h * 0.5);
            let rr = D2D1_ROUNDED_RECT {
                rect: r.to_d2d(),
                radiusX: rad,
                radiusY: rad,
            };
            let geom = ctx.d2d_factory.CreateRoundedRectangleGeometry(&rr).ok()?;
            let rt: ID2D1RenderTarget = self.rt.cast().ok()?;
            let layer = rt.CreateLayer(None).ok()?;
            let params = D2D1_LAYER_PARAMETERS {
                contentBounds: r.to_d2d(),
                geometricMask: std::mem::ManuallyDrop::new(Some(geom.into())),
                maskAntialiasMode: D2D1_ANTIALIAS_MODE_PER_PRIMITIVE,
                maskTransform: windows::Foundation::Numerics::Matrix3x2::identity(),
                opacity: 1.0,
                opacityBrush: std::mem::ManuallyDrop::new(None),
                layerOptions: D2D1_LAYER_OPTIONS_NONE,
            };
            rt.PushLayer(&params, &layer);
            // Drop the ManuallyDrop COM reference inside params after PushLayer AddRef'd it
            let mut m = params.geometricMask;
            std::mem::ManuallyDrop::drop(&mut m);
            Some(layer)
        }
    }

    pub fn pop_clip(&self, layer: Option<ID2D1Layer>) {
        if layer.is_some() {
            unsafe {
                self.rt.PopLayer();
            }
        }
    }
}

impl Drop for LayeredSurface {
    fn drop(&mut self) {
        unsafe {
            if !self.hdc.0.is_null() {
                let _ = SelectObject(self.hdc, self.old_obj);
                let _ = DeleteObject(HGDIOBJ(self.hbmp.0));
                let _ = DeleteDC(self.hdc);
            }
        }
    }
}

/// Decoded premultiplied 32bpp BGRA image
#[derive(Clone)]
pub struct DecodedImage {
    pub width: u32,
    pub height: u32,
    pub bgra: Vec<u8>,
}

/// Decode any PNG/JPG/BMP/GIF/ICO byte slice using Windows Imaging Component (WIC) with high-quality cubic scaling
pub fn decode_image_bytes_wic(bytes: &[u8], max_dim: u32) -> Option<DecodedImage> {
    if bytes.is_empty() {
        return None;
    }
    unsafe {
        let factory: IWICImagingFactory =
            CoCreateInstance(&CLSID_WICImagingFactory, None, CLSCTX_INPROC_SERVER).ok()?;
        let stream = factory.CreateStream().ok()?;
        stream.InitializeFromMemory(bytes).ok()?;
        let decoder = factory
            .CreateDecoderFromStream(
                &stream,
                std::ptr::null(),
                WICDecodeMetadataCacheOnLoad,
            )
            .ok()?;
        let frame = decoder.GetFrame(0).ok()?;
        let mut w = 0u32;
        let mut h = 0u32;
        frame.GetSize(&mut w, &mut h).ok()?;
        if w == 0 || h == 0 {
            return None;
        }

        let source: IWICBitmapSource = if max_dim > 0 && (w > max_dim || h > max_dim) {
            let scale = (max_dim as f32 / w.max(h) as f32).min(1.0);
            let nw = ((w as f32 * scale).round() as u32).max(1);
            let nh = ((h as f32 * scale).round() as u32).max(1);
            let scaler = factory.CreateBitmapScaler().ok()?;
            scaler
                .Initialize(&frame, nw, nh, WICBitmapInterpolationModeHighQualityCubic)
                .ok()?;
            w = nw;
            h = nh;
            scaler.cast().ok()?
        } else {
            frame.cast().ok()?
        };

        let conv = factory.CreateFormatConverter().ok()?;
        conv.Initialize(
            &source,
            &GUID_WICPixelFormat32bppPBGRA,
            WICBitmapDitherTypeNone,
            None,
            0.0,
            WICBitmapPaletteTypeCustom,
        )
        .ok()?;

        let stride = w * 4;
        let mut buf = vec![0u8; (stride * h) as usize];
        conv.CopyPixels(std::ptr::null(), stride, &mut buf).ok()?;
        Some(DecodedImage {
            width: w,
            height: h,
            bgra: buf,
        })
    }
}

pub fn decode_image_file_wic(path: &str, max_dim: u32) -> Option<DecodedImage> {
    let bytes = std::fs::read(path).ok()?;
    decode_image_bytes_wic(&bytes, max_dim)
}
