// Language: C# (.NET 4.8 / Win32 CreateDIBSection / WinRT SMTC / Apple macOS Sequoia & iOS 18 Minimalist UI)
// File: dynamic_island/NativeDynamicIsland.cs -> Compiles to DynamicIslandWin.exe
// Runtime: Native 64-bit Windows 10 / Windows 11 Desktop Overlay

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using Point = System.Drawing.Point;
using PointF = System.Drawing.PointF;
using Size = System.Drawing.Size;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Media;
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

using System.Reflection;
[assembly: AssemblyTitle("Dynamic Island for Windows 10/11")]
[assembly: AssemblyDescription("Standalone Native 60 FPS Dynamic Island Overlay for Windows 10 & Windows 11")]
[assembly: AssemblyProduct("Dynamic Island Studio")]
[assembly: AssemblyCompany("DynamicIslandWin")]
[assembly: AssemblyCopyright("Copyright © 2026")]
[assembly: AssemblyVersion("3.6.7.0")]
[assembly: AssemblyFileVersion("3.6.7.0")]
namespace DynamicIslandWin
{
    public static class ColorThemeUtils
    {
        public static string ToHex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        public static Color ParseHex(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            string s = hex.Trim().TrimStart('#');
            if (s.Length == 6)
            {
                int val;
                if (int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out val))
                    return Color.FromArgb(255, (val >> 16) & 0xFF, (val >> 8) & 0xFF, val & 0xFF);
            }
            return fallback;
        }

        public static double GetLuminance(Color c)
        {
            return 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
        }

        public static Color Blend(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static Color SampleGradient3(Color c1, Color c2, Color c3, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            if (t <= 0.5f) return Blend(c1, c2, t * 2.0f);
            return Blend(c2, c3, (t - 0.5f) * 2.0f);
        }

        public static Color BoostVibrance(Color c, float minBright = 0.52f)
        {
            int max = Math.Max(c.R, Math.Max(c.G, c.B));
            int min = Math.Min(c.R, Math.Min(c.G, c.B));
            float r = c.R, g = c.G, b = c.B;
            if (max < (int)(255 * minBright))
            {
                float scale = (max > 8) ? ((255f * minBright) / max) : 1f;
                r = Math.Min(255f, r * scale + 18f);
                g = Math.Min(255f, g * scale + 18f);
                b = Math.Min(255f, b * scale + 18f);
            }
            float avg = (r + g + b) / 3f;
            if (max - min < 55)
            {
                r = Math.Max(0f, Math.Min(255f, avg + (r - avg) * 1.65f));
                g = Math.Max(0f, Math.Min(255f, avg + (g - avg) * 1.65f));
                b = Math.Max(0f, Math.Min(255f, avg + (b - avg) * 1.65f));
            }
            return Color.FromArgb(255, (int)Math.Round(r), (int)Math.Round(g), (int)Math.Round(b));
        }

        public static void ExtractDominantPairFromBitmap(Bitmap bmp, out Color primary, out Color secondary)
        {
            primary = Color.FromArgb(34, 211, 238);
            secondary = Color.FromArgb(236, 72, 153);
            if (bmp == null || bmp.Width < 4 || bmp.Height < 4) return;
            try
            {
                int bw = bmp.Width, bh = bmp.Height;
                var rect = new Rectangle(0, 0, bw, bh);
                BitmapData bd = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] pixels;
                int stride;
                try
                {
                    stride = Math.Abs(bd.Stride);
                    pixels = new byte[stride * bh];
                    Marshal.Copy(bd.Scan0, pixels, 0, pixels.Length);
                }
                finally
                {
                    bmp.UnlockBits(bd);
                }

                long r1 = 0, g1 = 0, b1 = 0, w1 = 0;
                long r2 = 0, g2 = 0, b2 = 0, w2 = 0;
                int stepX = Math.Max(1, bw / 12);
                int stepY = Math.Max(1, bh / 12);
                int halfSum = (bw + bh) / 2;
                for (int y = stepY / 2; y < bh; y += stepY)
                {
                    int rowOff = y * stride;
                    for (int x = stepX / 2; x < bw; x += stepX)
                    {
                        int idx = rowOff + x * 4;
                        if (idx + 3 >= pixels.Length) continue;
                        int pB = pixels[idx];
                        int pG = pixels[idx + 1];
                        int pR = pixels[idx + 2];
                        int pA = pixels[idx + 3];
                        if (pA < 80) continue;
                        int mx = Math.Max(pR, Math.Max(pG, pB));
                        int mn = Math.Min(pR, Math.Min(pG, pB));
                        if (mx < 28) continue;
                        int weight = 1 + ((mx - mn) / 8);
                        if (x + y < halfSum)
                        {
                            r1 += pR * weight; g1 += pG * weight; b1 += pB * weight; w1 += weight;
                        }
                        else
                        {
                            r2 += pR * weight; g2 += pG * weight; b2 += pB * weight; w2 += weight;
                        }
                    }
                }
                if (w1 > 0) primary = BoostVibrance(Color.FromArgb(255, (int)(r1 / w1), (int)(g1 / w1), (int)(b1 / w1)), 0.58f);
                if (w2 > 0) secondary = BoostVibrance(Color.FromArgb(255, (int)(r2 / w2), (int)(g2 / w2), (int)(b2 / w2)), 0.52f);
                else secondary = Blend(primary, Color.White, 0.28f);

                if (Math.Abs(primary.R - secondary.R) + Math.Abs(primary.G - secondary.G) + Math.Abs(primary.B - secondary.B) < 45)
                {
                    secondary = Color.FromArgb(255, Math.Min(255, (int)primary.B + 45), Math.Max(40, (int)primary.R), Math.Min(255, (int)primary.G + 35));
                }
            }
            catch { }
        }

        public static void ResolveIslandThemeAccents(string preset, int alpha, out Color c1, out Color c2)
        {
            string p = preset ?? "Dinasmic Neon";
            if (p == "Kinetic Orange") { c1 = Color.FromArgb(alpha, 255, 85, 0); c2 = Color.FromArgb(alpha, 255, 159, 10); }
            else if (p == "Acid Lime") { c1 = Color.FromArgb(alpha, 200, 255, 0); c2 = Color.FromArgb(alpha, 16, 185, 129); }
            else if (p == "Dinasmic Neon") { c1 = Color.FromArgb(alpha, 34, 211, 238); c2 = Color.FromArgb(alpha, 236, 72, 153); }
            else if (p == "Apple Blue") { c1 = Color.FromArgb(alpha, 10, 132, 255); c2 = Color.FromArgb(alpha, 139, 92, 246); }
            else if (p == "iOS Cyan-Purple") { c1 = Color.FromArgb(alpha, 34, 211, 238); c2 = Color.FromArgb(alpha, 168, 85, 247); }
            else if (p == "Yandex Gold-Yellow") { c1 = Color.FromArgb(alpha, 255, 214, 10); c2 = Color.FromArgb(alpha, 255, 159, 10); }
            else if (p == "Spotify Neon Green") { c1 = Color.FromArgb(alpha, 48, 209, 88); c2 = Color.FromArgb(alpha, 34, 211, 238); }
            else if (p == "Crimson Sunset") { c1 = Color.FromArgb(alpha, 255, 55, 95); c2 = Color.FromArgb(alpha, 255, 159, 10); }
            else if (p == "Minimal White") { c1 = Color.FromArgb(alpha, 245, 245, 247); c2 = Color.FromArgb(alpha, 174, 174, 178); }
            else { c1 = Color.FromArgb(alpha, 34, 211, 238); c2 = Color.FromArgb(alpha, 192, 132, 252); }
        }
    }


    // =========================================================================
    // 1. PERSISTENT CONFIGURATION (%APPDATA%\DynamicIslandWin\config.json)
    // =========================================================================
    public class PinnedAppItem
    {
        public string name { get; set; }
        public string target_path { get; set; }
        public string kind { get; set; }
    }

    public class IslandConfigData
    {
        public int monitor_index { get; set; }
        public int top_margin { get; set; }
        public int horizontal_offset { get; set; }
        public int idle_width { get; set; }
        public int idle_height { get; set; }
        public int expanded_width { get; set; }
        public int expanded_height { get; set; }
        public int ui_scale_percent { get; set; }
        public int corner_radius { get; set; }

        public string custom_bg_path { get; set; }
        public string custom_bg_fit_mode { get; set; }
        public string custom_bg_scope { get; set; }
        public int custom_bg_dim_percent { get; set; }
        public string theme_preset { get; set; }
        public int bg_opacity { get; set; }
        public int border_glow { get; set; }
        public string settings_theme_preset { get; set; }
        public bool settings_sync_island_accent { get; set; }
        public string settings_custom_accent_hex { get; set; }
        public string settings_custom_bg_hex { get; set; }

        public string eq_style { get; set; }
        public string eq_color_mode { get; set; }
        public string eq_custom_color_hex { get; set; }
        public int eq_bar_count { get; set; }
        public int eq_sensitivity_pct { get; set; }
        public int eq_smoothing_pct { get; set; }
        public bool show_compact_cover { get; set; }

        public string exp_eq_style { get; set; }
        public string exp_eq_color_mode { get; set; }
        public string exp_eq_color1_hex { get; set; }
        public string exp_eq_color2_hex { get; set; }
        public string exp_eq_color3_hex { get; set; }
        public bool exp_eq_glow_enabled { get; set; }
        public int exp_eq_opacity_pct { get; set; }
        public int exp_eq_bar_count { get; set; }
        public int exp_eq_thickness_px { get; set; }
        public int exp_eq_roundness_pct { get; set; }
        public int exp_eq_height_pct { get; set; }
        public int exp_eq_smoothing_pct { get; set; }

        public bool expand_on_hover { get; set; }
        public int anim_duration_ms { get; set; }
        public int spring_overshoot_pct { get; set; }
        public int collapse_delay_ms { get; set; }
        public bool enable_lctrl_resize { get; set; }
        public bool hide_in_fullscreen { get; set; }
        public bool hide_on_video_playback { get; set; }
        public bool video_autohide_v36_applied { get; set; }
        public bool prefer_music_players { get; set; }
        public string default_music_player_id { get; set; }
        public string last_used_music_player_id { get; set; }
        public string last_used_music_player_name { get; set; }
        public string last_used_music_player_path { get; set; }

        public bool enable_live_activities { get; set; }
        public bool show_clock { get; set; }
        public bool show_battery { get; set; }
        public bool show_dropzone { get; set; }
        public bool show_telemetry { get; set; }
        public int pomodoro_minutes { get; set; }
        public string timer_sound_preset { get; set; }
        public string timer_custom_sound_path { get; set; }
        public bool autostart { get; set; }
        public string fullscreen_mode { get; set; }
        public bool enable_ghost_mode { get; set; }
        public bool enable_mic_indicator { get; set; }
        public bool enable_screenshot_vault { get; set; }
        public bool enable_download_watchdog { get; set; }
        public string watchdog_action { get; set; }
        public int download_threshold_mbps { get; set; }
        public string skipped_version { get; set; }
        public bool auto_update_enabled { get; set; }
        public string github_repo { get; set; }

        public List<PinnedAppItem> pinned_apps { get; set; }
        public List<string> liked_tracks { get; set; }

        public IslandConfigData()
        {
            monitor_index = 0;
            top_margin = 8;
            horizontal_offset = 0;
            idle_width = 310;
            idle_height = 36;
            expanded_width = 520;
            expanded_height = 224;
            ui_scale_percent = 100;
            corner_radius = 30;

            custom_bg_path = "";
            custom_bg_fit_mode = "1:1 По размеру островка";
            custom_bg_scope = "Везде";
            custom_bg_dim_percent = 20;
            theme_preset = "Dinasmic Neon";
            bg_opacity = 248;
            border_glow = 52;
            settings_theme_preset = "Kinetic Dark";
            settings_sync_island_accent = false;
            settings_custom_accent_hex = "#FF5500";
            settings_custom_bg_hex = "";

            eq_style = "Столбики";
            eq_color_mode = "Градиент темы";
            eq_custom_color_hex = "#22D3EE";
            eq_bar_count = 6;
            eq_sensitivity_pct = 100;
            eq_smoothing_pct = 55;
            show_compact_cover = true;

            exp_eq_style = "Столбики";
            exp_eq_color_mode = "Градиент темы";
            exp_eq_color1_hex = "#22D3EE";
            exp_eq_color2_hex = "#A855F7";
            exp_eq_color3_hex = "#EC4899";
            exp_eq_glow_enabled = true;
            exp_eq_opacity_pct = 68;
            exp_eq_bar_count = 28;
            exp_eq_thickness_px = 5;
            exp_eq_roundness_pct = 85;
            exp_eq_height_pct = 100;
            exp_eq_smoothing_pct = 55;

            expand_on_hover = true;
            anim_duration_ms = 330;
            spring_overshoot_pct = 112;
            collapse_delay_ms = 360;
            enable_lctrl_resize = true;
            hide_in_fullscreen = false;
            hide_on_video_playback = true;
            video_autohide_v36_applied = false;
            prefer_music_players = true;
            default_music_player_id = "";
            last_used_music_player_id = "";
            last_used_music_player_name = "";
            last_used_music_player_path = "";

            enable_live_activities = true;
            show_clock = true;
            show_battery = true;
            show_dropzone = true;
            show_telemetry = true;
            pomodoro_minutes = 25;
            timer_sound_preset = "Apple Radar";
            timer_custom_sound_path = "";
            autostart = false;
            fullscreen_mode = "Неоновая телеметрия";
            enable_ghost_mode = false;
            enable_mic_indicator = false;
            enable_screenshot_vault = true;
            enable_download_watchdog = false;
            watchdog_action = "Сон";
            download_threshold_mbps = 2;
            skipped_version = "";
            auto_update_enabled = false;
            github_repo = "Miltanchik/DynamicIsland";

            pinned_apps = new List<PinnedAppItem>();
            liked_tracks = new List<string>();
        }
    }

    public static class ConfigManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppRegName = "DynamicIslandWin";

        public static string GetConfigPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string dir = Path.Combine(appData, "DynamicIslandWin");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return Path.Combine(dir, "config.json");
        }

        public static IslandConfigData Load()
        {
            string path = GetConfigPath();
            if (!File.Exists(path))
            {
                var def = new IslandConfigData();
                def.video_autohide_v36_applied = true;
                def.pinned_apps.Add(new PinnedAppItem { name = "Explorer", target_path = @"C:\Windows\explorer.exe", kind = "app" });
                def.pinned_apps.Add(new PinnedAppItem { name = "Notepad", target_path = @"C:\Windows\System32\notepad.exe", kind = "app" });
                def.pinned_apps.Add(new PinnedAppItem { name = "TaskMgr", target_path = @"C:\Windows\System32\Taskmgr.exe", kind = "app" });
                def.autostart = IsAutostartEnabled();
                Save(def);
                return def;
            }
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                var ser = new JavaScriptSerializer();
                var cfg = ser.Deserialize<IslandConfigData>(json) ?? new IslandConfigData();
                if (cfg.pinned_apps == null) cfg.pinned_apps = new List<PinnedAppItem>();
                if (cfg.liked_tracks == null) cfg.liked_tracks = new List<string>();
                if (cfg.idle_width < 160) cfg.idle_width = 310;
                if (cfg.idle_height < 26) cfg.idle_height = 36;
                if (cfg.expanded_width < 360) cfg.expanded_width = 520;
                if (cfg.expanded_height < 160) cfg.expanded_height = 224;
                if (cfg.ui_scale_percent < 75 || cfg.ui_scale_percent > 160) cfg.ui_scale_percent = 100;
                if (cfg.corner_radius < 10) cfg.corner_radius = 30;
                if (cfg.bg_opacity < 120) cfg.bg_opacity = 248;
                if (cfg.anim_duration_ms < 100) cfg.anim_duration_ms = 330;
                if (cfg.spring_overshoot_pct < 60) cfg.spring_overshoot_pct = 112;
                if (cfg.collapse_delay_ms < 100) cfg.collapse_delay_ms = 360;
                if (cfg.pomodoro_minutes < 1) cfg.pomodoro_minutes = 25;
                if (string.IsNullOrEmpty(cfg.timer_sound_preset)) cfg.timer_sound_preset = "Apple Radar";
                if (cfg.timer_custom_sound_path == null) cfg.timer_custom_sound_path = "";
                if (cfg.custom_bg_path == null) cfg.custom_bg_path = "";
                if (string.IsNullOrEmpty(cfg.custom_bg_fit_mode)) cfg.custom_bg_fit_mode = "1:1 По размеру островка";
                if (string.IsNullOrEmpty(cfg.custom_bg_scope)) cfg.custom_bg_scope = "Везде";
                if (cfg.custom_bg_dim_percent < 0 || cfg.custom_bg_dim_percent > 90) cfg.custom_bg_dim_percent = 20;
                if (string.IsNullOrEmpty(cfg.theme_preset)) cfg.theme_preset = "Dinasmic Neon";
                if (string.IsNullOrEmpty(cfg.settings_theme_preset)) cfg.settings_theme_preset = "Kinetic Dark";
                if (string.IsNullOrEmpty(cfg.settings_custom_accent_hex)) cfg.settings_custom_accent_hex = "#FF5500";
                if (cfg.settings_custom_bg_hex == null) cfg.settings_custom_bg_hex = "";

                if (string.IsNullOrEmpty(cfg.eq_style)) cfg.eq_style = "Столбики";
                if (cfg.eq_style == "5 Полос") { cfg.eq_style = "Столбики"; if (cfg.eq_bar_count <= 0) cfg.eq_bar_count = 5; }
                else if (cfg.eq_style == "7 Полос") { cfg.eq_style = "Столбики"; if (cfg.eq_bar_count <= 0) cfg.eq_bar_count = 7; }
                else if (cfg.eq_style == "Off") { cfg.eq_style = "Выкл"; }
                if (string.IsNullOrEmpty(cfg.eq_color_mode)) cfg.eq_color_mode = "Градиент темы";
                if (string.IsNullOrEmpty(cfg.eq_custom_color_hex)) cfg.eq_custom_color_hex = "#22D3EE";
                if (cfg.eq_bar_count < 4 || cfg.eq_bar_count > 12) cfg.eq_bar_count = 6;
                if (cfg.eq_sensitivity_pct < 40 || cfg.eq_sensitivity_pct > 220) cfg.eq_sensitivity_pct = 100;
                if (cfg.eq_smoothing_pct < 10 || cfg.eq_smoothing_pct > 95) cfg.eq_smoothing_pct = 55;
                if (string.IsNullOrEmpty(cfg.exp_eq_style)) cfg.exp_eq_style = "Столбики";
                if (cfg.exp_eq_style == "Off") cfg.exp_eq_style = "Выкл";
                if (string.IsNullOrEmpty(cfg.exp_eq_color_mode)) cfg.exp_eq_color_mode = "Градиент темы";
                if (string.IsNullOrEmpty(cfg.exp_eq_color1_hex)) cfg.exp_eq_color1_hex = "#22D3EE";
                if (string.IsNullOrEmpty(cfg.exp_eq_color2_hex)) cfg.exp_eq_color2_hex = "#A855F7";
                if (string.IsNullOrEmpty(cfg.exp_eq_color3_hex)) cfg.exp_eq_color3_hex = "#EC4899";
                if (cfg.exp_eq_opacity_pct < 15 || cfg.exp_eq_opacity_pct > 100) cfg.exp_eq_opacity_pct = 68;
                if (cfg.exp_eq_bar_count < 8 || cfg.exp_eq_bar_count > 48) cfg.exp_eq_bar_count = 28;
                if (cfg.exp_eq_thickness_px < 2 || cfg.exp_eq_thickness_px > 14) cfg.exp_eq_thickness_px = 5;
                if (cfg.exp_eq_roundness_pct < 0 || cfg.exp_eq_roundness_pct > 100) cfg.exp_eq_roundness_pct = 85;
                if (cfg.exp_eq_height_pct < 35 || cfg.exp_eq_height_pct > 180) cfg.exp_eq_height_pct = 100;
                if (cfg.exp_eq_smoothing_pct < 10 || cfg.exp_eq_smoothing_pct > 95) cfg.exp_eq_smoothing_pct = 55;
                if (string.IsNullOrEmpty(cfg.fullscreen_mode)) cfg.fullscreen_mode = cfg.hide_in_fullscreen ? "Авто-скрытие" : "Неоновая телеметрия";
                if (string.IsNullOrEmpty(cfg.watchdog_action)) cfg.watchdog_action = "Сон";
                if (cfg.download_threshold_mbps < 1) cfg.download_threshold_mbps = 2;
                if (cfg.skipped_version == null) cfg.skipped_version = "";
                if (cfg.default_music_player_id == null) cfg.default_music_player_id = "";
                if (cfg.last_used_music_player_id == null) cfg.last_used_music_player_id = "";
                if (cfg.last_used_music_player_name == null) cfg.last_used_music_player_name = "";
                if (cfg.last_used_music_player_path == null) cfg.last_used_music_player_path = "";
                if (string.IsNullOrWhiteSpace(cfg.github_repo) || cfg.github_repo.IndexOf("DynamicIslandWin/DynamicIslandWin", StringComparison.OrdinalIgnoreCase) >= 0 || cfg.github_repo.IndexOf("/") < 1)
                    cfg.github_repo = "Miltanchik/DynamicIsland";

                bool dirtyMigration = false;
                if (!cfg.video_autohide_v36_applied)
                {
                    cfg.hide_on_video_playback = true;
                    cfg.video_autohide_v36_applied = true;
                    dirtyMigration = true;
                }
                if (cfg.liked_tracks != null && cfg.liked_tracks.Count > 0)
                {
                    for (int i = cfg.liked_tracks.Count - 1; i >= 0; i--)
                    {
                        string lt = (cfg.liked_tracks[i] ?? "").Trim().ToLowerInvariant();
                        if (string.IsNullOrEmpty(lt) || lt == " — " ||
                            lt.StartsWith("яндекс музыка —", StringComparison.Ordinal) ||
                            lt.StartsWith("yandex music —", StringComparison.Ordinal) ||
                            lt.StartsWith("spotify —", StringComparison.Ordinal) ||
                            lt.StartsWith("не воспроизводится", StringComparison.Ordinal) ||
                            lt.EndsWith("— воспроизведение", StringComparison.Ordinal) ||
                            lt.EndsWith("— на паузе", StringComparison.Ordinal) ||
                            lt.EndsWith("— автостарт воспроизведения", StringComparison.Ordinal))
                        {
                            cfg.liked_tracks.RemoveAt(i);
                            dirtyMigration = true;
                        }
                    }
                }
                if (dirtyMigration) Save(cfg);
                return cfg;
            }
            catch { return new IslandConfigData(); }
        }

        private static readonly object _saveLock = new object();
        public static readonly object SyncLock = _saveLock;
        private static IslandConfigData _pendingSaveCfg = null;
        private static System.Threading.Timer _debounceSaveTimer = null;

        public static void SaveDebounced(IslandConfigData cfg, int delayMs = 260)
        {
            if (cfg == null) return;
            lock (_saveLock)
            {
                _pendingSaveCfg = cfg;
                if (_debounceSaveTimer == null)
                {
                    _debounceSaveTimer = new System.Threading.Timer(_ => FlushPendingSave(), null, delayMs, Timeout.Infinite);
                }
                else
                {
                    try { _debounceSaveTimer.Change(delayMs, Timeout.Infinite); } catch { }
                }
            }
        }

        public static void FlushPendingSave()
        {
            IslandConfigData toWrite = null;
            lock (_saveLock)
            {
                toWrite = _pendingSaveCfg;
                _pendingSaveCfg = null;
            }
            if (toWrite != null)
                WriteConfigSyncCore(toWrite);
        }

        public static void Save(IslandConfigData cfg)
        {
            SaveDebounced(cfg, 220);
        }

        public static void SaveImmediate(IslandConfigData cfg)
        {
            if (cfg == null) return;
            lock (_saveLock) { _pendingSaveCfg = null; }
            WriteConfigSyncCore(cfg);
        }

        private static void WriteConfigSyncCore(IslandConfigData cfg)
        {
            if (cfg == null) return;
            lock (_saveLock)
            {
                try
                {
                    var ser = new JavaScriptSerializer();
                    string json = ser.Serialize(cfg);
                    File.WriteAllText(GetConfigPath(), json, Encoding.UTF8);
                    string altDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DinamicIsland");
                    if (!Directory.Exists(altDir)) Directory.CreateDirectory(altDir);
                    File.WriteAllText(Path.Combine(altDir, "settings.json"), json, Encoding.UTF8);
                }
                catch { }
            }
        }

        public static bool IsAutostartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                    return key != null && key.GetValue(AppRegName) != null;
            }
            catch { return false; }
        }

        public static void SetAutostart(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return;
                    if (enabled) key.SetValue(AppRegName, "\"" + Application.ExecutablePath + "\"");
                    else key.DeleteValue(AppRegName, false);
                }
            }
            catch { }
        }
    }

    // =========================================================================
    // 2. HIGH-QUALITY CUSTOM GIF / PHOTO ENGINE
    // =========================================================================
    // =========================================================================
    // 1B. TIMER AUDIO ALERT ENGINE (Built-in Apple Chimes + Custom MP3/WAV)
    // =========================================================================
    public static class TimerSoundEngine
    {
        public static readonly string[] Presets = new string[]
        {
            "Apple Radar",
            "Crystal Chime",
            "Digital Pulse",
            "Zen Bell",
            "Свой звук",
            "Без звука"
        };

        private static readonly object _soundLock = new object();
        private static int _playGeneration = 0;
        private static SoundPlayer _activeSoundPlayer = null;
        private static MemoryStream _activeWavStream = null;
        private static object _wmpInstance = null;

        public static void StopAlert()
        {
            Interlocked.Increment(ref _playGeneration);
            try { NativeWin32.PlaySound(null, IntPtr.Zero, NativeWin32.SND_PURGE); } catch { }
            try { NativeWin32.PlaySound(null, IntPtr.Zero, 0); } catch { }

            lock (_soundLock)
            {
                if (_activeSoundPlayer != null)
                {
                    try { _activeSoundPlayer.Stop(); } catch { }
                    try { _activeSoundPlayer.Dispose(); } catch { }
                    _activeSoundPlayer = null;
                }
                if (_activeWavStream != null)
                {
                    try { _activeWavStream.Dispose(); } catch { }
                    _activeWavStream = null;
                }
                if (_wmpInstance != null)
                {
                    try
                    {
                        Type wt = _wmpInstance.GetType();
                        object ctrls = wt.InvokeMember("controls", BindingFlags.GetProperty, null, _wmpInstance, null);
                        if (ctrls != null)
                            ctrls.GetType().InvokeMember("stop", BindingFlags.InvokeMethod, null, ctrls, null);
                        wt.InvokeMember("close", BindingFlags.InvokeMethod, null, _wmpInstance, null);
                    }
                    catch { }
                    _wmpInstance = null;
                }
            }
        }

        public static void PlayAlert(IslandConfigData cfg)
        {
            // Immediately cancel any previous preview/alert melody before switching or silencing
            StopAlert();
            if (cfg == null) return;

            int myGen = Volatile.Read(ref _playGeneration);
            string preset = cfg.timer_sound_preset ?? "Apple Radar";
            string customPath = (cfg.timer_custom_sound_path ?? "").Trim();

            if (preset == "Без звука") return;

            bool useCustom = !string.IsNullOrEmpty(customPath) && File.Exists(customPath) &&
                             (preset == "Свой звук" || Array.IndexOf(Presets, preset) < 0);

            if (useCustom)
            {
                PlayCustomAudioFile(customPath, myGen);
                return;
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (Volatile.Read(ref _playGeneration) != myGen) return;
                    byte[] wavBytes = SynthesizePresetWav(preset);
                    if (wavBytes == null || Volatile.Read(ref _playGeneration) != myGen) return;

                    lock (_soundLock)
                    {
                        if (Volatile.Read(ref _playGeneration) != myGen) return;
                        _activeWavStream = new MemoryStream(wavBytes);
                        _activeSoundPlayer = new SoundPlayer(_activeWavStream);
                        _activeSoundPlayer.Play(); // Async WinMM waveOut so StopAlert() halts it instantaneously
                    }
                }
                catch
                {
                    if (Volatile.Read(ref _playGeneration) == myGen)
                    {
                        try { SystemSounds.Asterisk.Play(); } catch { }
                    }
                }
            });
        }

        private static void PlayCustomAudioFile(string filePath, int myGen)
        {
            try
            {
                if (Volatile.Read(ref _playGeneration) != myGen) return;
                string ext = (Path.GetExtension(filePath) ?? "").ToLowerInvariant();

                // 1) Fast native async WinMM PlaySoundW for .wav files (instantly cancellable via PlaySound(null, ...))
                if (ext == ".wav")
                {
                    if (NativeWin32.PlaySound(filePath, IntPtr.Zero, NativeWin32.SND_FILENAME | NativeWin32.SND_ASYNC | NativeWin32.SND_NODEFAULT))
                        return;
                }

                // 2) Dedicated STA thread with generation-cancelled MCI alias so StopAlert() stops custom MP3/M4A/OGG within <=25ms
                var staThread = new Thread(() =>
                {
                    if (Volatile.Read(ref _playGeneration) != myGen) return;
                    bool playedByMci = false;
                    string alias = "TimerCustomAlert_" + (myGen & 0xFFFF);
                    try
                    {
                        var sbShort = new StringBuilder(512);
                        uint len = NativeWin32.GetShortPathName(filePath, sbShort, 512);
                        string safePath = (len > 0 && len < 512) ? sbShort.ToString() : filePath;

                        NativeWin32.mciSendString("close " + alias, null, 0, IntPtr.Zero);
                        string openCmd = string.Format("open \"{0}\" type mpegvideo alias {1}", safePath, alias);
                        int rc = NativeWin32.mciSendString(openCmd, null, 0, IntPtr.Zero);
                        if (rc != 0)
                        {
                            openCmd = string.Format("open \"{0}\" alias {1}", safePath, alias);
                            rc = NativeWin32.mciSendString(openCmd, null, 0, IntPtr.Zero);
                        }
                        if (rc == 0)
                        {
                            if (Volatile.Read(ref _playGeneration) != myGen)
                            {
                                NativeWin32.mciSendString("close " + alias, null, 0, IntPtr.Zero);
                                return;
                            }
                            NativeWin32.mciSendString("setaudio " + alias + " volume to 1000", null, 0, IntPtr.Zero);
                            if (NativeWin32.mciSendString("play " + alias, null, 0, IntPtr.Zero) == 0)
                            {
                                playedByMci = true;
                                var sw = Stopwatch.StartNew();
                                var statusBuf = new StringBuilder(64);
                                while (sw.ElapsedMilliseconds < 20000)
                                {
                                    if (Volatile.Read(ref _playGeneration) != myGen)
                                    {
                                        NativeWin32.mciSendString("stop " + alias, null, 0, IntPtr.Zero);
                                        break;
                                    }
                                    Application.DoEvents();
                                    Thread.Sleep(25);
                                    if (Volatile.Read(ref _playGeneration) != myGen)
                                    {
                                        NativeWin32.mciSendString("stop " + alias, null, 0, IntPtr.Zero);
                                        break;
                                    }
                                    statusBuf.Clear();
                                    if (NativeWin32.mciSendString("status " + alias + " mode", statusBuf, 64, IntPtr.Zero) == 0)
                                    {
                                        string mode = statusBuf.ToString().Trim().ToLowerInvariant();
                                        if (mode != "playing") break;
                                    }
                                    else break;
                                }
                            }
                            NativeWin32.mciSendString("close " + alias, null, 0, IntPtr.Zero);
                        }
                    }
                    catch
                    {
                        try { NativeWin32.mciSendString("close " + alias, null, 0, IntPtr.Zero); } catch { }
                    }

                    // 3) Fallback to Windows Media Foundation COM player (WMPlayer.OCX.7) with 25ms cancellation check on STA thread
                    if (!playedByMci && Volatile.Read(ref _playGeneration) == myGen)
                    {
                        object localWmp = null;
                        Type wmpType = null;
                        try
                        {
                            wmpType = Type.GetTypeFromProgID("WMPlayer.OCX.7");
                            if (wmpType != null)
                            {
                                localWmp = Activator.CreateInstance(wmpType);
                                lock (_soundLock) { _wmpInstance = localWmp; }
                                object settings = wmpType.InvokeMember("settings", BindingFlags.GetProperty, null, localWmp, null);
                                if (settings != null)
                                    settings.GetType().InvokeMember("volume", BindingFlags.SetProperty, null, settings, new object[] { 100 });
                                wmpType.InvokeMember("URL", BindingFlags.SetProperty, null, localWmp, new object[] { filePath });
                                object controls = wmpType.InvokeMember("controls", BindingFlags.GetProperty, null, localWmp, null);
                                if (controls != null)
                                    controls.GetType().InvokeMember("play", BindingFlags.InvokeMethod, null, controls, null);

                                var sw = Stopwatch.StartNew();
                                while (sw.ElapsedMilliseconds < 20000)
                                {
                                    if (Volatile.Read(ref _playGeneration) != myGen)
                                    {
                                        if (controls != null)
                                            controls.GetType().InvokeMember("stop", BindingFlags.InvokeMethod, null, controls, null);
                                        wmpType.InvokeMember("close", BindingFlags.InvokeMethod, null, localWmp, null);
                                        break;
                                    }
                                    Application.DoEvents();
                                    Thread.Sleep(25);
                                }
                            }
                        }
                        catch { }
                        finally
                        {
                            if (localWmp != null && wmpType != null)
                            {
                                try { wmpType.InvokeMember("close", BindingFlags.InvokeMethod, null, localWmp, null); } catch { }
                            }
                        }
                    }
                });
                staThread.SetApartmentState(ApartmentState.STA);
                staThread.IsBackground = true;
                staThread.Start();
            }
            catch { }
        }

        private static byte[] SynthesizePresetWav(string preset)
        {
            int sampleRate = 44100;
            double durationSec = 1.65;
            int totalSamples = (int)(sampleRate * durationSec);
            short[] pcm = new short[totalSamples];

            double[] freqs;
            double[] starts;
            double[] lengths;

            if (preset == "Crystal Chime")
            {
                freqs = new double[] { 587.33, 880.0, 1174.66, 1760.0 };
                starts = new double[] { 0.0, 0.14, 0.28, 0.42 };
                lengths = new double[] { 0.75, 0.85, 0.95, 1.15 };
            }
            else if (preset == "Digital Pulse")
            {
                freqs = new double[] { 987.77, 1318.51, 987.77, 1318.51, 1975.53 };
                starts = new double[] { 0.0, 0.12, 0.36, 0.48, 0.64 };
                lengths = new double[] { 0.11, 0.18, 0.11, 0.15, 0.85 };
            }
            else if (preset == "Zen Bell")
            {
                freqs = new double[] { 432.0, 648.0, 1296.0 };
                starts = new double[] { 0.0, 0.0, 0.02 };
                lengths = new double[] { 1.60, 1.35, 0.90 };
            }
            else
            {
                freqs = new double[] { 659.25, 880.0, 987.77, 1318.51, 659.25, 880.0, 987.77, 1318.51 };
                starts = new double[] { 0.0, 0.11, 0.22, 0.33, 0.72, 0.83, 0.94, 1.05 };
                lengths = new double[] { 0.24, 0.24, 0.24, 0.45, 0.24, 0.24, 0.24, 0.55 };
            }

            for (int i = 0; i < totalSamples; i++)
            {
                double t = i / (double)sampleRate;
                double mix = 0.0;
                for (int n = 0; n < freqs.Length; n++)
                {
                    double dt = t - starts[n];
                    if (dt >= 0.0 && dt <= lengths[n])
                    {
                        double attack = Math.Min(1.0, dt / 0.008);
                        double decay = Math.Exp(-3.4 * dt / lengths[n]);
                        double env = attack * decay;
                        double wave = Math.Sin(2.0 * Math.PI * freqs[n] * dt)
                                    + 0.28 * Math.Sin(2.0 * Math.PI * (freqs[n] * 2.0) * dt);
                        mix += wave * env * 0.28;
                    }
                }
                mix = Math.Max(-0.95, Math.Min(0.95, mix));
                pcm[i] = (short)(mix * 32767);
            }

            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                int byteRate = sampleRate * 2;
                int dataSize = totalSamples * 2;
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataSize);
                bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1);
                bw.Write((short)1);
                bw.Write(sampleRate);
                bw.Write(byteRate);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(dataSize);
                for (int i = 0; i < totalSamples; i++)
                    bw.Write(pcm[i]);
                return ms.ToArray();
            }
        }
    }

    public sealed class CustomBackgroundEngine : IDisposable
    {
        private string _loadedPath = "";
        private readonly List<Bitmap> _frames = new List<Bitmap>();
        private readonly List<int> _frameDelaysMs = new List<int>();
        private int _currentFrameIdx = 0;
        private long _lastFrameSwitchTick = 0;
        private readonly ImageAttributes _wrapAttrs;

        public bool HasImage { get { return _frames.Count > 0; } }
        public bool IsAnimated { get { return _frames.Count > 1; } }

        public CustomBackgroundEngine()
        {
            _wrapAttrs = new ImageAttributes();
            _wrapAttrs.SetWrapMode(WrapMode.TileFlipXY);
        }

        public void EnsureLoaded(string path)
        {
            string norm = (path ?? "").Trim();
            if (string.Equals(norm, _loadedPath, StringComparison.OrdinalIgnoreCase))
                return;

            ClearFrames();
            _loadedPath = norm;
            if (string.IsNullOrEmpty(norm) || !File.Exists(norm))
                return;

            try
            {
                byte[] rawBytes = File.ReadAllBytes(norm);
                using (var ms = new MemoryStream(rawBytes))
                using (Image img = Image.FromStream(ms, true, true))
                {
                    Guid[] dims = img.FrameDimensionsList;
                    bool hasTimeFrames = false;
                    FrameDimension timeDim = FrameDimension.Time;
                    int frameCount = 1;

                    if (dims != null)
                    {
                        foreach (Guid g in dims)
                        {
                            if (g == FrameDimension.Time.Guid)
                            {
                                hasTimeFrames = true;
                                frameCount = img.GetFrameCount(timeDim);
                                break;
                            }
                        }
                    }

                    int[] delays = new int[Math.Max(1, frameCount)];
                    for (int i = 0; i < delays.Length; i++) delays[i] = 33;
                    if (hasTimeFrames && frameCount > 1)
                    {
                        try
                        {
                            PropertyItem prop = img.GetPropertyItem(0x5100);
                            if (prop != null && prop.Value != null)
                            {
                                for (int i = 0; i < frameCount && (i * 4 + 3) < prop.Value.Length; i++)
                                {
                                    int delayCs = BitConverter.ToInt32(prop.Value, i * 4);
                                    int delayMs = delayCs * 10;
                                    delays[i] = (delayMs < 16) ? 33 : Math.Min(2000, delayMs);
                                }
                            }
                        }
                        catch { }
                    }

                    int targetW = img.Width;
                    int targetH = img.Height;
                    if (targetW > 1000 || targetH > 500)
                    {
                        float ratio = Math.Min(1000f / targetW, 500f / targetH);
                        targetW = Math.Max(1, (int)Math.Round(targetW * ratio));
                        targetH = Math.Max(1, (int)Math.Round(targetH * ratio));
                    }

                    int maxFrames = Math.Min(frameCount, 180);
                    for (int i = 0; i < maxFrames; i++)
                    {
                        if (hasTimeFrames && frameCount > 1)
                            img.SelectActiveFrame(timeDim, i);

                        var frameBmp = new Bitmap(targetW, targetH, PixelFormat.Format32bppPArgb);
                        frameBmp.SetResolution(96f, 96f);
                        using (Graphics fg = Graphics.FromImage(frameBmp))
                        {
                            fg.CompositingMode = CompositingMode.SourceCopy;
                            fg.CompositingQuality = CompositingQuality.HighQuality;
                            fg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            fg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            fg.DrawImage(img, new Rectangle(0, 0, targetW, targetH), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, _wrapAttrs);
                        }
                        _frames.Add(frameBmp);
                        _frameDelaysMs.Add(delays[i]);
                    }
                    _currentFrameIdx = 0;
                    _lastFrameSwitchTick = Environment.TickCount;
                }
            }
            catch { ClearFrames(); }
        }

        public bool AdvanceAnimationFrame()
        {
            if (_frames.Count <= 1) return false;
            long now = Environment.TickCount;
            int delay = _frameDelaysMs[_currentFrameIdx];
            if (now - _lastFrameSwitchTick >= delay)
            {
                _currentFrameIdx = (_currentFrameIdx + 1) % _frames.Count;
                _lastFrameSwitchTick = now;
                return true;
            }
            return false;
        }

        public void DrawBackgroundIntoCapsule(Graphics g, GraphicsPath capsulePath, RectangleF pill, string fitMode, int dimPercent, bool isMorphing)
        {
            if (_frames.Count == 0) return;
            Bitmap bmp = _frames[_currentFrameIdx];
            if (bmp == null) return;

            Region prevClip = g.Clip;
            InterpolationMode prevInterp = g.InterpolationMode;
            PixelOffsetMode prevOffset = g.PixelOffsetMode;

            try
            {
                g.SetClip(capsulePath, CombineMode.Replace);
                g.InterpolationMode = isMorphing ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                RectangleF destRect = pill;
                RectangleF srcRect = new RectangleF(0, 0, bmp.Width, bmp.Height);

                if (fitMode != null && fitMode.Contains("Cover"))
                {
                    float targetAspect = pill.Width / Math.Max(1f, pill.Height);
                    float imgAspect = bmp.Width / (float)Math.Max(1, bmp.Height);
                    if (imgAspect > targetAspect)
                    {
                        float cropW = bmp.Height * targetAspect;
                        srcRect = new RectangleF((bmp.Width - cropW) * 0.5f, 0, cropW, bmp.Height);
                    }
                    else
                    {
                        float cropH = bmp.Width / targetAspect;
                        srcRect = new RectangleF(0, (bmp.Height - cropH) * 0.5f, bmp.Width, cropH);
                    }
                }
                else if (fitMode != null && fitMode.Contains("Contain"))
                {
                    using (var baseBlack = new SolidBrush(Color.FromArgb(248, 8, 8, 11)))
                        g.FillPath(baseBlack, capsulePath);
                    float scale = Math.Min(pill.Width / Math.Max(1f, bmp.Width), pill.Height / Math.Max(1f, bmp.Height));
                    float dw = bmp.Width * scale;
                    float dh = bmp.Height * scale;
                    destRect = new RectangleF(pill.X + (pill.Width - dw) * 0.5f, pill.Y + (pill.Height - dh) * 0.5f, dw, dh);
                }

                PointF[] destPoints = new PointF[]
                {
                    new PointF(destRect.Left, destRect.Top),
                    new PointF(destRect.Right, destRect.Top),
                    new PointF(destRect.Left, destRect.Bottom)
                };
                g.DrawImage(bmp, destPoints, srcRect, GraphicsUnit.Pixel, _wrapAttrs);

                if (dimPercent > 0)
                {
                    int dimAlpha = Math.Max(0, Math.Min(230, (int)Math.Round(dimPercent * 2.55f)));
                    using (var dimBrush = new SolidBrush(Color.FromArgb(dimAlpha, 6, 7, 10)))
                        g.FillPath(dimBrush, capsulePath);
                }
            }
                finally
                {
                    g.Clip = prevClip;
                    if (prevClip != null) prevClip.Dispose();
                    g.InterpolationMode = prevInterp;
                    g.PixelOffsetMode = prevOffset;
                }
            }

            private void ClearFrames()
            {
                foreach (var b in _frames)
                {
                    try { b.Dispose(); } catch { }
                }
                _frames.Clear();
                _frameDelaysMs.Clear();
                _currentFrameIdx = 0;
            }

            public void Dispose()
            {
                ClearFrames();
                try { if (_wrapAttrs != null) _wrapAttrs.Dispose(); } catch { }
            }
    }    // =========================================================================
    // 3. CORE AUDIO COM INTEROP + ASYNC MULTI-PLAYER WINRT SMTC ENGINE
    // =========================================================================
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class MMDeviceEnumeratorComObject { }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PROPERTYKEY
    {
        public Guid fmtid;
        public uint pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PROPVARIANT_RAW
    {
        public ushort vt;
        public ushort wReserved1;
        public ushort wReserved2;
        public ushort wReserved3;
        public IntPtr p;
        public int p2;
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint cProps);
        [PreserveSig] int GetAt(uint iProp, out PROPERTYKEY pkey);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT_RAW pv);
        [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT_RAW propvar);
        [PreserveSig] int Commit();
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint pcDevices);
        [PreserveSig] int Item(uint nDevice, [MarshalAs(UnmanagedType.Interface)] out IMMDevice ppDevice);
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int dwStateMask, [MarshalAs(UnmanagedType.Interface)] out IMMDeviceCollection ppDevices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, [MarshalAs(UnmanagedType.Interface)] out IMMDevice ppEndpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        [PreserveSig] int OpenPropertyStore(int stgmAccess, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore ppProperties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
        [PreserveSig] int GetState(out uint pdwState);
    }

    [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolumeCallback
    {
        [PreserveSig]
        int OnNotify(IntPtr pNotifyData);
    }

    internal sealed class AudioVolumeNotifySink : IAudioEndpointVolumeCallback
    {
        private readonly Action _onChanged;
        public AudioVolumeNotifySink(Action onChanged) { _onChanged = onChanged; }
        public int OnNotify(IntPtr pNotifyData)
        {
            try { if (_onChanged != null) _onChanged(); } catch { }
            return 0;
        }
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify([MarshalAs(UnmanagedType.Interface)] IAudioEndpointVolumeCallback pNotify);
        [PreserveSig] int UnregisterControlChangeNotify([MarshalAs(UnmanagedType.Interface)] IAudioEndpointVolumeCallback pNotify);
        [PreserveSig] int GetChannelCount(out uint pnChannelCount);
        [PreserveSig] int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
        [PreserveSig] int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
        [PreserveSig] int GetMasterVolumeLevel(out float pfLevelDB);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float pfLevel);
        [PreserveSig] int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
        [PreserveSig] int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float pfPeak);
        [PreserveSig] int GetMeteringChannelCount(out uint pnChannelCount);
        [PreserveSig] int GetChannelsPeakValues(uint u32ChannelCount, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] float[] afPeakValues);
        [PreserveSig] int QueryHardwareSupport(out uint pdwHardwareSupportMask);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr AudioSessionGuid, uint StreamFlags, out IntPtr SessionControl);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr AudioSessionGuid, uint StreamFlags, [MarshalAs(UnmanagedType.Interface)] out ISimpleAudioVolume AudioVolume);
        [PreserveSig] int GetSessionEnumerator([MarshalAs(UnmanagedType.Interface)] out IAudioSessionEnumerator SessionEnum);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int SessionCount);
        [PreserveSig] int GetSession(int SessionCount, [MarshalAs(UnmanagedType.IUnknown)] out object Session);
    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int pRetVal);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
        [PreserveSig] int GetGroupingParam(out Guid pRetVal);
        [PreserveSig] int SetGroupingParam(ref Guid Override, ref Guid EventContext);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr NewNotifications);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr NewNotifications);
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
        [PreserveSig] int GetProcessId(out uint pRetVal);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float fLevel, ref Guid EventContext);
        [PreserveSig] int GetMasterVolume(out float pfLevel);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid EventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    public sealed class CoreAudioBridge : IDisposable
    {
        private readonly object _comLock = new object();
        private IAudioEndpointVolume _endpoint;
        private IAudioMeterInformation _meter;
        private IAudioSessionManager2 _sessionMgr;
        private AudioVolumeNotifySink _renderSink;
        public event Action OnAudioEndpointChanged;

        private volatile int _lastVol = 60;
        private volatile bool _lastMuted = false;
        private volatile int _lastMusicVol = 100;
        private volatile bool _lastMusicMuted = false;

        public int LastVolume { get { return _lastVol; } private set { _lastVol = value; } }
        public bool LastMuted { get { return _lastMuted; } private set { _lastMuted = value; } }
        public int LastMusicVolume { get { return _lastMusicVol; } private set { _lastMusicVol = value; } }
        public bool LastMusicMuted { get { return _lastMusicMuted; } private set { _lastMusicMuted = value; } }

        // Asynchronous MTA Audio Worker (zero UI-thread COM calls, zero STA/MTA marshaling stalls!)
        private readonly AutoResetEvent _audioWake = new AutoResetEvent(false);
        private readonly Thread _mtaThread;
        private volatile bool _disposed = false;
        private volatile bool _wantPeakSampling = false;
        private volatile bool _pendingReinit = true;
        private volatile int _pendingMasterVol = -1;
        private volatile int _pendingMasterMute = -1; // -1 none, 0 unmute, 1 mute
        private volatile int _pendingMusicVol = -1;
        private volatile int _pendingMusicMute = -1;
        private volatile string _pendingMusicAppId = "";
        private volatile float _cachedPeakMaster = 0f;
        private volatile float _cachedPeakLeft = 0f;
        private volatile float _cachedPeakRight = 0f;
        private readonly float[] _peakBuf = new float[8];

        private readonly Dictionary<uint, string> _pidNameCache = new Dictionary<uint, string>();
        private int _pidNameCacheClearTick = Environment.TickCount;

        private static readonly string[] MusicProcessKeywords = new string[]
        {
            "яндекс", "yandex", "spotify", "aimp", "foobar", "vlc", "potplayer",
            "mpc-hc", "wmplayer", "itunes", "applemusic", "zunemusic", "music.ui",
            "deezer", "tidal", "soundcloud", "vkmusic", "winamp", "musicbee",
            "chrome", "msedge", "firefox", "opera", "brave"
        };

        internal static readonly HashSet<string> VideoPlayerProcessStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "vlc", "mpv", "mpvnet", "ffplay", "mpc-hc", "mpc-hc64", "mpc-be", "mpc-be64",
            "potplayer", "potplayermini", "potplayermini64", "kmplayer",
            "gom", "gom64", "wmplayer", "video.ui", "zunevideo", "microsoft.media.player",
            "smplayer", "acgplayer", "screenbox"
        };

        internal static readonly HashSet<string> BrowserProcessStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "chrome", "msedge", "firefox", "opera", "opera_gx", "yandex",
            "browser", "brave", "vivaldi", "arc", "zen", "waterfox", "thorium", "librewolf", "floorp", "whale"
        };

        private static void SafeReleaseCom(object comObj)
        {
            if (comObj != null && Marshal.IsComObject(comObj))
            {
                try { Marshal.ReleaseComObject(comObj); } catch { }
            }
        }

        private string ResolvePidStemCached(uint pid)
        {
            if (pid == 0) return "";
            int now = Environment.TickCount;
            if (unchecked(now - _pidNameCacheClearTick) > 20000)
            {
                _pidNameCache.Clear();
                _pidNameCacheClearTick = now;
            }
            string cached;
            if (_pidNameCache.TryGetValue(pid, out cached))
                return cached;

            string stem;
            SystemSensors.TryQueryProcessPathFast(pid, out stem);
            if (!string.IsNullOrEmpty(stem))
                _pidNameCache[pid] = stem;
            return stem ?? "";
        }

        public CoreAudioBridge()
        {
            LastVolume = 60;
            LastMuted = false;
            LastMusicVolume = 100;
            LastMusicMuted = false;
            _mtaThread = new Thread(MtaAudioWorkerLoop)
            {
                IsBackground = true,
                Name = "DynamicIslandAudioMTA"
            };
            _mtaThread.SetApartmentState(ApartmentState.MTA);
            _mtaThread.Start();
        }

        public void SetPeakSamplingDemand(bool active)
        {
            if (_wantPeakSampling != active)
            {
                _wantPeakSampling = active;
                if (!active)
                {
                    _cachedPeakMaster = 0f;
                    _cachedPeakLeft = 0f;
                    _cachedPeakRight = 0f;
                }
                else
                {
                    _audioWake.Set();
                }
            }
        }

        public void InitializeEndpoint()
        {
            _pendingReinit = true;
            _audioWake.Set();
        }

        private void CleanupEndpointUnsafe()
        {
            if (_endpoint != null && _renderSink != null)
            {
                try { _endpoint.UnregisterControlChangeNotify(_renderSink); } catch { }
            }
            SafeReleaseCom(_endpoint);
            SafeReleaseCom(_meter);
            SafeReleaseCom(_sessionMgr);
            _endpoint = null;
            _meter = null;
            _sessionMgr = null;
        }

        private void InitializeEndpointOnMta()
        {
            lock (_comLock)
            {
                CleanupEndpointUnsafe();
                IMMDeviceEnumerator enumerator = null;
                IMMDevice device = null;
                try
                {
                    enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                    if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) == 0 && device != null)
                    {
                        Guid iidVol = typeof(IAudioEndpointVolume).GUID;
                        object objVol;
                        if (device.Activate(ref iidVol, 23, IntPtr.Zero, out objVol) == 0 && objVol != null)
                        {
                            _endpoint = (IAudioEndpointVolume)objVol;
                            _renderSink = new AudioVolumeNotifySink(() =>
                            {
                                RefreshState();
                                Action ev = OnAudioEndpointChanged;
                                if (ev != null) { try { ev(); } catch { } }
                            });
                            try { _endpoint.RegisterControlChangeNotify(_renderSink); } catch { }
                            RefreshStateUnsafe();
                        }

                        Guid iidMeter = typeof(IAudioMeterInformation).GUID;
                        object objMeter;
                        if (device.Activate(ref iidMeter, 23, IntPtr.Zero, out objMeter) == 0 && objMeter != null)
                            _meter = (IAudioMeterInformation)objMeter;

                        Guid iidSes = typeof(IAudioSessionManager2).GUID;
                        object objSes;
                        if (device.Activate(ref iidSes, 23, IntPtr.Zero, out objSes) == 0 && objSes != null)
                            _sessionMgr = (IAudioSessionManager2)objSes;
                    }
                }
                catch
                {
                    CleanupEndpointUnsafe();
                }
                finally
                {
                    SafeReleaseCom(device);
                    SafeReleaseCom(enumerator);
                }
            }
        }

        private void MtaAudioWorkerLoop()
        {
            try { NativeWin32.CoInitializeEx(IntPtr.Zero, 0 /* COINIT_MULTITHREADED */); } catch { }
            while (!_disposed)
            {
                try
                {
                    if (_pendingReinit)
                    {
                        _pendingReinit = false;
                        InitializeEndpointOnMta();
                    }

                    int mv = Interlocked.Exchange(ref _pendingMasterVol, -1);
                    int mm = Interlocked.Exchange(ref _pendingMasterMute, -1);
                    if (mv >= 0 || mm >= 0)
                    {
                        lock (_comLock)
                        {
                            if (_endpoint == null) InitializeEndpointOnMta();
                            if (_endpoint != null)
                            {
                                try
                                {
                                    Guid ctx = Guid.Empty;
                                    if (mv >= 0)
                                    {
                                        _endpoint.SetMasterVolumeLevelScalar(mv / 100.0f, ref ctx);
                                        if (mv > 0 && LastMuted && mm < 0)
                                        {
                                            _endpoint.SetMute(false, ref ctx);
                                            LastMuted = false;
                                        }
                                    }
                                    if (mm >= 0)
                                        _endpoint.SetMute(mm == 1, ref ctx);
                                }
                                catch { _pendingReinit = true; }
                            }
                        }
                    }

                    int musV = Interlocked.Exchange(ref _pendingMusicVol, -1);
                    int musM = Interlocked.Exchange(ref _pendingMusicMute, -1);
                    if (musV >= 0 || musM >= 0)
                    {
                        string appId = _pendingMusicAppId;
                        ApplyMusicVolumeOnMta(musV, musM, appId);
                    }

                    if (_wantPeakSampling)
                        SamplePeaksOnMta();
                }
                catch { }

                int sleepMs = _wantPeakSampling ? 22 : 2500;
                _audioWake.WaitOne(sleepMs);
            }

            lock (_comLock) { CleanupEndpointUnsafe(); }
        }

        private void SamplePeaksOnMta()
        {
            lock (_comLock)
            {
                if (_meter == null) return;
                try
                {
                    float master = 0f, left = 0f, right = 0f;
                    float p;
                    if (_meter.GetPeakValue(out p) == 0)
                        master = Math.Max(0f, Math.Min(1f, p));
                    uint ch;
                    if (_meter.GetMeteringChannelCount(out ch) == 0 && ch >= 2)
                    {
                        uint capCh = Math.Min(ch, (uint)_peakBuf.Length);
                        if (_meter.GetChannelsPeakValues(capCh, _peakBuf) == 0)
                        {
                            left = Math.Max(0f, Math.Min(1f, _peakBuf[0]));
                            right = Math.Max(0f, Math.Min(1f, _peakBuf[1]));
                            _cachedPeakMaster = master;
                            _cachedPeakLeft = left;
                            _cachedPeakRight = right;
                            return;
                        }
                    }
                    _cachedPeakMaster = master;
                    _cachedPeakLeft = master;
                    _cachedPeakRight = master;
                }
                catch
                {
                    SafeReleaseCom(_meter);
                    _meter = null;
                }
            }
        }

        private List<ISimpleAudioVolume> AcquireMusicAudioSessionsLocked(string targetAppId)
        {
            var matched = new List<ISimpleAudioVolume>();
            var fallbackMusic = new List<ISimpleAudioVolume>();
            if (_sessionMgr == null) InitializeEndpointOnMta();
            if (_sessionMgr == null) return matched;

            string cleanTarget = (targetAppId ?? "").Trim();
            if (cleanTarget.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                cleanTarget = cleanTarget.Substring(0, cleanTarget.Length - 4);
            string tLow = cleanTarget.ToLowerInvariant();

            IAudioSessionEnumerator sesEnum = null;
            try
            {
                if (_sessionMgr.GetSessionEnumerator(out sesEnum) != 0 || sesEnum == null)
                    return matched;
                int count;
                if (sesEnum.GetCount(out count) != 0)
                    return matched;

                for (int i = 0; i < count; i++)
                {
                    object raw = null;
                    bool kept = false;
                    try
                    {
                        if (sesEnum.GetSession(i, out raw) != 0 || raw == null) continue;
                        var ctrl2 = raw as IAudioSessionControl2;
                        var simpleVol = raw as ISimpleAudioVolume;
                        if (ctrl2 == null || simpleVol == null) continue;

                        uint pid;
                        ctrl2.GetProcessId(out pid);
                        if (pid == 0) continue;

                        string procName = ResolvePidStemCached(pid);
                        string sesId = "";
                        try { ctrl2.GetSessionIdentifier(out sesId); } catch { }
                        string combined = (procName + " " + sesId).ToLowerInvariant();

                        if (!string.IsNullOrEmpty(tLow))
                        {
                            if (combined.Contains(tLow) ||
                                ((tLow.Contains("яндекс") || tLow.Contains("yandex")) && (combined.Contains("яндекс") || combined.Contains("yandex"))))
                            {
                                matched.Add(simpleVol);
                                kept = true;
                                continue;
                            }
                        }

                        for (int k = 0; k < MusicProcessKeywords.Length; k++)
                        {
                            if (combined.Contains(MusicProcessKeywords[k]))
                            {
                                fallbackMusic.Add(simpleVol);
                                kept = true;
                                break;
                            }
                        }
                    }
                    finally
                    {
                        if (!kept) SafeReleaseCom(raw);
                    }
                }
            }
            catch
            {
                SafeReleaseCom(_sessionMgr);
                _sessionMgr = null;
            }
            finally
            {
                SafeReleaseCom(sesEnum);
            }

            if (matched.Count > 0)
            {
                for (int i = 0; i < fallbackMusic.Count; i++) SafeReleaseCom(fallbackMusic[i]);
                return matched;
            }
            return fallbackMusic;
        }

        private static void ReleaseSessionList(List<ISimpleAudioVolume> list)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++) SafeReleaseCom(list[i]);
            list.Clear();
        }

        private void ApplyMusicVolumeOnMta(int volPct, int muteState, string targetAppId)
        {
            lock (_comLock)
            {
                List<ISimpleAudioVolume> sessions = AcquireMusicAudioSessionsLocked(targetAppId);
                try
                {
                    Guid ctx = Guid.Empty;
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        try
                        {
                            if (volPct >= 0)
                            {
                                sessions[i].SetMasterVolume(volPct / 100.0f, ref ctx);
                                if (volPct > 0 && LastMusicMuted && muteState < 0)
                                {
                                    sessions[i].SetMute(false, ref ctx);
                                    LastMusicMuted = false;
                                }
                            }
                            if (muteState >= 0)
                                sessions[i].SetMute(muteState == 1, ref ctx);
                        }
                        catch { }
                    }
                }
                finally
                {
                    ReleaseSessionList(sessions);
                }
            }
        }

        public void RefreshMusicVolume(string targetAppId)
        {
            if (Volatile.Read(ref _pendingMusicVol) >= 0 || Volatile.Read(ref _pendingMusicMute) >= 0) return;
            lock (_comLock)
            {
                List<ISimpleAudioVolume> sessions = AcquireMusicAudioSessionsLocked(targetAppId);
                try
                {
                    if (sessions.Count == 0) return;
                    float level;
                    bool mute;
                    if (sessions[0].GetMasterVolume(out level) == 0)
                        LastMusicVolume = Math.Max(0, Math.Min(100, (int)Math.Round(level * 100.0f)));
                    if (sessions[0].GetMute(out mute) == 0)
                        LastMusicMuted = mute;
                }
                catch { }
                finally
                {
                    ReleaseSessionList(sessions);
                }
            }
        }

        public void SetMusicVolume(int percent, string targetAppId)
        {
            int clamped = Math.Max(0, Math.Min(100, percent));
            LastMusicVolume = clamped;
            if (clamped > 0 && LastMusicMuted) LastMusicMuted = false;
            _pendingMusicAppId = targetAppId ?? "";
            Interlocked.Exchange(ref _pendingMusicVol, clamped);
            _audioWake.Set();
        }

        public void ToggleMusicMute(string targetAppId)
        {
            bool nextMute = !LastMusicMuted;
            LastMusicMuted = nextMute;
            _pendingMusicAppId = targetAppId ?? "";
            Interlocked.Exchange(ref _pendingMusicMute, nextMute ? 1 : 0);
            _audioWake.Set();
        }

        public void SampleAudioPeaks(out float masterPeak, out float leftPeak, out float rightPeak)
        {
            masterPeak = _cachedPeakMaster;
            leftPeak = _cachedPeakLeft;
            rightPeak = _cachedPeakRight;
        }

        private bool RefreshStateUnsafe()
        {
            if (_endpoint == null) return false;
            try
            {
                float scalar; bool muted;
                _endpoint.GetMasterVolumeLevelScalar(out scalar);
                _endpoint.GetMute(out muted);
                int pct = Math.Max(0, Math.Min(100, (int)Math.Round(scalar * 100.0f)));
                bool changed = (pct != LastVolume) || (muted != LastMuted);
                if (Volatile.Read(ref _pendingMasterVol) < 0) LastVolume = pct;
                if (Volatile.Read(ref _pendingMasterMute) < 0) LastMuted = muted;
                return changed;
            }
            catch
            {
                SafeReleaseCom(_endpoint);
                _endpoint = null;
                return false;
            }
        }

        public bool RefreshState()
        {
            lock (_comLock)
            {
                return RefreshStateUnsafe();
            }
        }

        public void SetVolume(int percent)
        {
            int clamped = Math.Max(0, Math.Min(100, percent));
            LastVolume = clamped;
            if (clamped > 0 && LastMuted) LastMuted = false;
            Interlocked.Exchange(ref _pendingMasterVol, clamped);
            _audioWake.Set();
        }

        public void ToggleMute()
        {
            bool nextMute = !LastMuted;
            LastMuted = nextMute;
            Interlocked.Exchange(ref _pendingMasterMute, nextMute ? 1 : 0);
            _audioWake.Set();
        }

        public void CheckActiveVideoAndBrowserAudio(out bool localVideoAudioActive, out bool browserAudioActive, out HashSet<uint> activeAudioPids)
        {
            localVideoAudioActive = false;
            browserAudioActive = false;
            activeAudioPids = new HashSet<uint>();
            lock (_comLock)
            {
                if (_sessionMgr == null) InitializeEndpointOnMta();
                if (_sessionMgr == null) return;
                IAudioSessionEnumerator sesEnum = null;
                try
                {
                    if (_sessionMgr.GetSessionEnumerator(out sesEnum) != 0 || sesEnum == null) return;
                    int count;
                    if (sesEnum.GetCount(out count) != 0) return;

                    for (int i = 0; i < count; i++)
                    {
                        object raw = null;
                        try
                        {
                            if (sesEnum.GetSession(i, out raw) != 0 || raw == null) continue;
                            var ctrl2 = raw as IAudioSessionControl2;
                            if (ctrl2 == null) continue;

                            int state;
                            if (ctrl2.GetState(out state) != 0 || state != 1) continue; // 1 == AudioSessionStateActive

                            uint pid;
                            ctrl2.GetProcessId(out pid);
                            if (pid == 0) continue;
                            activeAudioPids.Add(pid);

                            string pName = ResolvePidStemCached(pid);
                            if (string.IsNullOrEmpty(pName)) continue;

                            if (VideoPlayerProcessStems.Contains(pName))
                                localVideoAudioActive = true;
                            else if (BrowserProcessStems.Contains(pName))
                                browserAudioActive = true;
                        }
                        finally
                        {
                            SafeReleaseCom(raw);
                        }
                    }
                }
                catch
                {
                    SafeReleaseCom(_sessionMgr);
                    _sessionMgr = null;
                }
                finally
                {
                    SafeReleaseCom(sesEnum);
                }
            }
        }

        public bool IsAnyAudioSessionActiveForKeywords(string[] keywords)
        {
            if (keywords == null || keywords.Length == 0) return false;
            lock (_comLock)
            {
                if (_sessionMgr == null) InitializeEndpointOnMta();
                if (_sessionMgr == null) return false;
                IAudioSessionEnumerator sesEnum = null;
                try
                {
                    if (_sessionMgr.GetSessionEnumerator(out sesEnum) != 0 || sesEnum == null) return false;
                    int count;
                    if (sesEnum.GetCount(out count) != 0) return false;
                    for (int i = 0; i < count; i++)
                    {
                        object raw = null;
                        try
                        {
                            if (sesEnum.GetSession(i, out raw) != 0 || raw == null) continue;
                            var ctrl2 = raw as IAudioSessionControl2;
                            if (ctrl2 == null) continue;
                            int state;
                            if (ctrl2.GetState(out state) != 0 || state != 1) continue;
                            uint pid;
                            ctrl2.GetProcessId(out pid);
                            if (pid == 0) continue;
                            string pName = ResolvePidStemCached(pid);
                            string sesId = "";
                            try { ctrl2.GetSessionIdentifier(out sesId); } catch { }
                            string comb = (pName + " " + sesId).ToLowerInvariant();
                            for (int k = 0; k < keywords.Length; k++)
                            {
                                string kw = keywords[k];
                                if (!string.IsNullOrEmpty(kw) && comb.Contains(kw.ToLowerInvariant()))
                                    return true;
                            }
                        }
                        finally
                        {
                            SafeReleaseCom(raw);
                        }
                    }
                }
                catch { }
                finally
                {
                    SafeReleaseCom(sesEnum);
                }
            }
            return false;
        }

        public void Dispose()
        {
            _disposed = true;
            try { _audioWake.Set(); } catch { }
            try { if (_mtaThread != null && _mtaThread.IsAlive) _mtaThread.Join(180); } catch { }
            lock (_comLock) { CleanupEndpointUnsafe(); }
            try { _audioWake.Dispose(); } catch { }
        }
    }

    public sealed class MediaSessionSnapshot
    {
        public string AppId = "";
        public string DisplayAppName = "Музыка";
        public string Title = "Не воспроизводится";
        public string Artist = "Яндекс Музыка • Spotify • AIMP";
        public bool IsPlaying = false;
        public bool IsDedicatedPlayer = false;
        public bool IsVideoPlayback = false;
        public double PositionSec = 0.0;
        public double DurationSec = 0.0;
        public DateTime SampledAtUtc = DateTime.UtcNow;
        public Bitmap CoverBitmap = null;
        public Color CoverColor1 = Color.FromArgb(34, 211, 238);
        public Color CoverColor2 = Color.FromArgb(236, 72, 153);
        public bool HasCoverColors = false;
        public object NativeSession = null;
        public int ProcessId = 0;
        public string ExecutablePath = "";
        public bool HasRealMetadata = false;

        public double GetLivePositionSec()
        {
            if (DurationSec <= 0) return 0.0;
            if (!IsPlaying) return Math.Max(0.0, Math.Min(DurationSec, PositionSec));
            double dt = Math.Max(0.0, (DateTime.UtcNow - SampledAtUtc).TotalSeconds);
            return Math.Max(0.0, Math.Min(DurationSec, PositionSec + dt));
        }
    }    public static class MultiPlayerMediaController
    {
        private sealed class CachedCoverEntry
        {
            public Bitmap Bitmap;
            public Color Color1;
            public Color Color2;
            public string ByteHash;
            public int ThumbVersion;
            public int LastUsedTick;
        }

        private static readonly object _coverLock = new object();
        private static readonly Queue<Bitmap> _retiredCovers = new Queue<Bitmap>();
        private static readonly Dictionary<string, CachedCoverEntry> _coverCache = new Dictionary<string, CachedCoverEntry>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> _lastCoverHashByApp = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _lastTrackKeyByApp = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static string _loadingCoverKey = "";
        private static int _loadingCoverThumbVer = -1;
        private const int MaxCoverCacheEntries = 12;
        private static int _selectedPlayerIndex = 0;
        private static string _manualSelectedAppId = "";
        public static volatile bool SmtcVideoPlayingNow = false;
        public static volatile bool SmtcBrowserPlayingNow = false;

        private static readonly string[] PureMusicOnlyKeywords = new string[]
        {
            "яндекс", "yandexmusic", "yandex.music", "spotify", "aimp", "foobar",
            "itunes", "applemusic", "zunemusic", "music.ui", "deezer", "tidal",
            "soundcloud", "vkmusic", "vk music", "winamp", "musicbee"
        };

        private static readonly string[] DedicatedVideoAppKeywords = new string[]
        {
            "vlc", "mpv", "mpc-hc", "mpc-be", "potplayer", "kmplayer",
            "gom", "zunevideo", "video.ui", "smplayer"
        };

        public static bool IsBrowserAppId(string appIdOrName)
        {
            if (string.IsNullOrEmpty(appIdOrName)) return false;
            string low = appIdOrName.ToLowerInvariant();
            if (low.Contains("yandexmusic") || low.Contains("yandex.music") || low.Contains("music.yandex") ||
                low.Contains("яндекс музык") || low.Contains("ru.yandex.desktop.music"))
                return false;
            if (low.Contains("chrome") || low.Contains("msedge") || low.Contains("firefox") || low.Contains("308046b0af4a39cb") ||
                low.Contains("opera") || low.Contains("brave") || low.Contains("vivaldi") || low.Contains("browser") ||
                low.Contains("waterfox") || low.Contains("thorium") || low.Contains("librewolf") || low.Contains("floorp") || low.Contains("whale"))
                return true;
            string fileStem = low;
            if (fileStem.EndsWith(".exe", StringComparison.Ordinal)) fileStem = fileStem.Substring(0, fileStem.Length - 4);
            if (fileStem == "yandex" || fileStem == "arc" || fileStem == "zen")
                return true;
            return false;
        }

        public static bool IsPureMusicOnlyApp(string appIdOrName)
        {
            if (string.IsNullOrEmpty(appIdOrName)) return false;
            if (IsBrowserAppId(appIdOrName)) return false;
            string low = appIdOrName.ToLowerInvariant();
            foreach (string m in PureMusicOnlyKeywords)
                if (low.Contains(m)) return true;
            return false;
        }

        public static bool IsDedicatedVideoApp(string appIdOrName)
        {
            if (string.IsNullOrEmpty(appIdOrName)) return false;
            string low = appIdOrName.ToLowerInvariant();
            foreach (string v in DedicatedVideoAppKeywords)
                if (low.Contains(v)) return true;
            return false;
        }
        private static readonly object _exeCacheLock = new object();
        private static readonly Dictionary<string, string> _exePathCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _prevPlayingAppIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static readonly string[] DedicatedPlayerKeywords = new string[]
        {
            "яндекс", "yandex", "spotify", "aimp", "foobar", "vlc", "potplayer",
            "mpc-hc", "wmplayer", "itunes", "applemusic", "zunemusic", "music.ui",
            "deezer", "tidal", "soundcloud", "vkmusic", "winamp", "musicbee"
        };

        private static readonly string[] BrowserKeywords = new string[]
        {
            "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "browser",
            "yandex", "arc", "zen", "waterfox", "thorium", "librewolf", "floorp", "whale"
        };

        public static event Action OnSmtcSessionOrMediaChanged;
        public static event Action OnAsyncCoverArtReady;

        private static readonly object _smtcLock = new object();
        private static GlobalSystemMediaTransportControlsSessionManager _cachedMgr = null;
        private static bool _mgrEventsWired = false;
        private static int _lastSessionListRebuildTick = 0;
        private static volatile bool _sessionsListDirty = true;

        private sealed class CachedSmtcSession
        {
            public GlobalSystemMediaTransportControlsSession Session;
            public string AppId;
            public string Title = "";
            public string Artist = "";
            public bool SmtcTypeVideo = false;
            public bool SmtcTypeMusic = false;
            public IRandomAccessStreamReference ThumbnailRef = null;
            public int ThumbnailVersion = 0;
            public volatile bool PropsDirty = true;
            public int LastPropsFetchTick = 0;
            public int MissingThumbRetries = 0;
            public bool EventsWired = false;
        }

        private static readonly Dictionary<string, CachedSmtcSession> _sessionCache = new Dictionary<string, CachedSmtcSession>(StringComparer.OrdinalIgnoreCase);

        private sealed class TransportCmdItem
        {
            public object NativeSession;
            public string Command;
            public bool WasPlayingBeforeClick;
            public double DurationSec;
            public double SeekRatio;
            public Action OnAfter;
        }

        private static readonly object _transportQueueLock = new object();
        private static readonly Queue<TransportCmdItem> _transportQueue = new Queue<TransportCmdItem>();
        private static readonly AutoResetEvent _transportWake = new AutoResetEvent(false);
        private static Thread _transportThread = null;
        private static int _coverLoadGen = 0;

        private sealed class CachedPlayerHwndEntry
        {
            public IntPtr TopHwnd;
            public IntPtr RenderHwnd;
            public string Title;
            public int CachedTick;
        }
        private static readonly object _hwndCacheLock = new object();
        private static readonly Dictionary<string, CachedPlayerHwndEntry> _playerHwndCache = new Dictionary<string, CachedPlayerHwndEntry>(StringComparer.OrdinalIgnoreCase);

        internal static void DisposeProcessArray(Process[] procs)
        {
            if (procs == null) return;
            for (int i = 0; i < procs.Length; i++)
            {
                if (procs[i] != null) { try { procs[i].Dispose(); } catch { } }
            }
        }

        private static void RaiseSmtcChanged()
        {
            Action ev = OnSmtcSessionOrMediaChanged;
            if (ev != null) { try { ev(); } catch { } }
        }

        internal static T WaitWinRt<T>(IAsyncOperation<T> op, int timeoutMs = 450)
        {
            if (op == null) return default(T);
            try
            {
                IAsyncInfo info = (IAsyncInfo)op;
                if (info.Status == AsyncStatus.Completed)
                    return op.GetResults();

                using (var mres = new ManualResetEventSlim(false))
                {
                    op.Completed = (asyncOp, status) =>
                    {
                        try { mres.Set(); } catch { }
                    };
                    if (info.Status != AsyncStatus.Started)
                        mres.Set();
                    if (!mres.Wait(timeoutMs))
                    {
                        try { if (info.Status == AsyncStatus.Started) info.Cancel(); } catch { }
                    }
                }
                if (info.Status == AsyncStatus.Completed)
                    return op.GetResults();
            }
            catch { }
            return default(T);
        }

        public static bool IsDedicatedMusicApp(string appIdOrName)
        {
            if (string.IsNullOrEmpty(appIdOrName)) return false;
            if (IsBrowserAppId(appIdOrName)) return false;
            string lower = appIdOrName.ToLowerInvariant();
            foreach (string kw in DedicatedPlayerKeywords)
                if (lower.Contains(kw)) return true;
            return !lower.Contains("explorer");
        }

        public static string FormatFriendlyAppName(string rawAppId)
        {
            if (string.IsNullOrWhiteSpace(rawAppId)) return "System Media";
            string clean = rawAppId.Trim();
            if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                clean = clean.Substring(0, clean.Length - 4);
            string lower = clean.ToLowerInvariant();
            if (lower.Contains("яндекс") || lower.Contains("yandex")) return "Яндекс Музыка";
            if (lower.Contains("spotify")) return "Spotify";
            if (lower.Contains("aimp")) return "AIMP";
            if (lower.Contains("foobar")) return "foobar2000";
            if (lower.Contains("vlc")) return "VLC";
            if (lower.Contains("chrome")) return "Chrome";
            if (lower.Contains("msedge") || lower.Contains("edge")) return "Edge";
            if (lower.Contains("firefox")) return "Firefox";
            if (lower.Contains("opera")) return "Opera";
            if (lower.Contains("zunemusic") || lower.Contains("music.ui")) return "Media Player";
            if (lower.Contains("applemusic") || lower.Contains("itunes")) return "Apple Music";
            if (lower.Contains("telegram")) return "Telegram";
            if (clean.Contains("!"))
            {
                string[] parts = clean.Split('!');
                clean = parts[parts.Length - 1];
            }
            return clean;
        }

        private static GlobalSystemMediaTransportControlsSessionManager EnsureSmtcManager()
        {
            if (_cachedMgr != null) return _cachedMgr;
            lock (_smtcLock)
            {
                if (_cachedMgr != null) return _cachedMgr;
                var mgr = WaitWinRt(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), 500);
                if (mgr != null)
                {
                    _cachedMgr = mgr;
                    if (!_mgrEventsWired)
                    {
                        _mgrEventsWired = true;
                        try
                        {
                            mgr.SessionsChanged += (s, e) => { _sessionsListDirty = true; RaiseSmtcChanged(); };
                            mgr.CurrentSessionChanged += (s, e) => { _sessionsListDirty = true; RaiseSmtcChanged(); };
                        }
                        catch { }
                    }
                }
                return _cachedMgr;
            }
        }

        private static void WireSessionEventsOnce(CachedSmtcSession entry)
        {
            if (entry == null || entry.EventsWired || entry.Session == null) return;
            entry.EventsWired = true;
            try
            {
                entry.Session.MediaPropertiesChanged += (s, e) =>
                {
                    entry.PropsDirty = true;
                    Interlocked.Increment(ref entry.ThumbnailVersion);
                    RaiseSmtcChanged();
                };
                entry.Session.PlaybackInfoChanged += (s, e) =>
                {
                    RaiseSmtcChanged();
                };
                entry.Session.TimelinePropertiesChanged += (s, e) =>
                {
                    // Timeline advances locally via GetLivePositionSec(); avoid waking full poll & UI on every player tick
                };
            }
            catch { }
        }

        public static void InvalidateHwndCache()
        {
            lock (_hwndCacheLock) { _playerHwndCache.Clear(); }
        }

        public static void MarkSessionPropsDirty(string appId)
        {
            if (string.IsNullOrEmpty(appId)) return;
            lock (_smtcLock)
            {
                CachedSmtcSession entry;
                if (_sessionCache.TryGetValue(appId, out entry) && entry != null)
                {
                    entry.PropsDirty = true;
                    entry.MissingThumbRetries = 0;
                    Interlocked.Increment(ref entry.ThumbnailVersion);
                }
            }
        }

        public static void DisposeCoverCaches()
        {
            lock (_coverLock)
            {
                foreach (var kv in _coverCache)
                {
                    if (kv.Value != null && kv.Value.Bitmap != null)
                    {
                        try { kv.Value.Bitmap.Dispose(); } catch { }
                    }
                }
                _coverCache.Clear();
                while (_retiredCovers.Count > 0)
                {
                    var old = _retiredCovers.Dequeue();
                    if (old != null) { try { old.Dispose(); } catch { } }
                }
            }
        }

        public static List<MediaSessionSnapshot> QueryAllPlayers(bool preferDedicatedPlayers, out MediaSessionSnapshot activeSession, out int activeIndex)
        {
            var list = new List<MediaSessionSnapshot>();
            bool foundSmtcVideoPlaying = false;
            bool foundBrowserSmtcPlaying = false;
            int nowTick = Environment.TickCount;

            try
            {
                var mgr = EnsureSmtcManager();
                if (mgr != null)
                {
                    var allRawSessions = new List<GlobalSystemMediaTransportControlsSession>();
                    var seenAppIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var sessions = mgr.GetSessions();
                    if (sessions != null)
                    {
                        foreach (var s in sessions)
                        {
                            if (s == null) continue;
                            string aid = s.SourceAppUserModelId ?? "";
                            if (seenAppIds.Add(aid))
                                allRawSessions.Add(s);
                        }
                    }
                    try
                    {
                        var curSes = mgr.GetCurrentSession();
                        if (curSes != null && seenAppIds.Add(curSes.SourceAppUserModelId ?? ""))
                            allRawSessions.Add(curSes);
                    }
                    catch { }

                    _sessionsListDirty = false;
                    _lastSessionListRebuildTick = nowTick;

                    // Prune closed sessions from cache
                    lock (_smtcLock)
                    {
                        if (_sessionCache.Count > seenAppIds.Count + 2)
                        {
                            var deadKeys = new List<string>();
                            foreach (var kv in _sessionCache)
                                if (!seenAppIds.Contains(kv.Key)) deadKeys.Add(kv.Key);
                            for (int d = 0; d < deadKeys.Count; d++) _sessionCache.Remove(deadKeys[d]);
                        }
                    }

                    for (int sIdx = 0; sIdx < allRawSessions.Count; sIdx++)
                    {
                        var s = allRawSessions[sIdx];
                        if (s == null) continue;
                        string appId = s.SourceAppUserModelId ?? "SystemPlayer";

                        CachedSmtcSession entry;
                        lock (_smtcLock)
                        {
                            if (!_sessionCache.TryGetValue(appId, out entry) || !ReferenceEquals(entry.Session, s))
                            {
                                entry = new CachedSmtcSession { Session = s, AppId = appId, PropsDirty = true };
                                _sessionCache[appId] = entry;
                                WireSessionEventsOnce(entry);
                            }
                        }

                        var pb = s.GetPlaybackInfo();
                        bool isPlaying = pb != null && pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

                        // Fetch cross-process MediaProperties when event flagged dirty, empty title, missing delayed thumbnail, or reconciliation
                        int sinceFetchMs = unchecked(nowTick - entry.LastPropsFetchTick);
                        bool missingDelayedThumb = (entry.ThumbnailRef == null && !string.IsNullOrEmpty(entry.Title) &&
                                                    entry.MissingThumbRetries < 6 && sinceFetchMs >= 700);
                        bool needPropsFetch = entry.PropsDirty ||
                                              string.IsNullOrEmpty(entry.Title) ||
                                              missingDelayedThumb ||
                                              (isPlaying && sinceFetchMs >= 8000) ||
                                              (!isPlaying && sinceFetchMs >= 16000);
                        if (needPropsFetch)
                        {
                            var props = WaitWinRt(s.TryGetMediaPropertiesAsync(), 700);
                            if (props != null)
                            {
                                string newTitle = !string.IsNullOrWhiteSpace(props.Title) ? props.Title.Trim() : "";
                                string newArtist = !string.IsNullOrWhiteSpace(props.Artist) ? props.Artist.Trim() : "";
                                bool trackSwitched = !string.Equals(entry.Title, newTitle, StringComparison.Ordinal) ||
                                                     !string.Equals(entry.Artist, newArtist, StringComparison.Ordinal);
                                if (trackSwitched)
                                {
                                    entry.MissingThumbRetries = 0;
                                }
                                else if (props.Thumbnail == null && missingDelayedThumb)
                                {
                                    entry.MissingThumbRetries++;
                                }

                                entry.PropsDirty = false;
                                entry.LastPropsFetchTick = nowTick;
                                entry.Title = newTitle;
                                entry.Artist = newArtist;
                                if (props.Thumbnail != null || entry.MissingThumbRetries == 0)
                                    entry.ThumbnailRef = props.Thumbnail;
                                if (trackSwitched || props.Thumbnail != null)
                                    Interlocked.Increment(ref entry.ThumbnailVersion);
                                entry.SmtcTypeVideo = false;
                                entry.SmtcTypeMusic = false;
                                try
                                {
                                    if (props.PlaybackType.HasValue)
                                    {
                                        if (props.PlaybackType.Value == MediaPlaybackType.Video) entry.SmtcTypeVideo = true;
                                        else if (props.PlaybackType.Value == MediaPlaybackType.Music) entry.SmtcTypeMusic = true;
                                    }
                                }
                                catch { }
                            }
                        }

                        bool hasRealMeta = !string.IsNullOrEmpty(entry.Title);
                        string title = entry.Title;
                        string artist = entry.Artist;
                        if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(artist))
                        {
                            title = FormatFriendlyAppName(appId);
                            artist = isPlaying ? "Воспроизведение" : "На паузе";
                        }
                        else if (string.IsNullOrEmpty(artist))
                        {
                            artist = FormatFriendlyAppName(appId);
                        }

                        double posSec = 0.0, durSec = 0.0;
                        try
                        {
                            var tl = s.GetTimelineProperties();
                            if (tl != null)
                            {
                                posSec = Math.Max(0.0, tl.Position.TotalSeconds);
                                durSec = Math.Max(0.0, tl.EndTime.TotalSeconds);
                                if (isPlaying && durSec > 0 && tl.LastUpdatedTime.Year > 2000)
                                {
                                    double elapsedSinceUpdate = (DateTimeOffset.UtcNow - tl.LastUpdatedTime).TotalSeconds;
                                    if (elapsedSinceUpdate > 0.0 && elapsedSinceUpdate <= durSec + 10.0)
                                        posSec = Math.Min(durSec, posSec + elapsedSinceUpdate);
                                }
                            }
                        }
                        catch { }

                        bool isPureMusic = IsPureMusicOnlyApp(appId);
                        bool isDedVideo = IsDedicatedVideoApp(appId);
                        bool smtcTypeVideo = entry.SmtcTypeVideo;
                        bool smtcTypeMusic = entry.SmtcTypeMusic;
                        try
                        {
                            if (pb != null && pb.PlaybackType.HasValue)
                            {
                                if (pb.PlaybackType.Value == MediaPlaybackType.Video) smtcTypeVideo = true;
                                else if (pb.PlaybackType.Value == MediaPlaybackType.Music) smtcTypeMusic = true;
                            }
                        }
                        catch { }

                        bool isBrowserSession = IsBrowserAppId(appId);

                        bool titleLooksVideoExt = false;
                        if (!smtcTypeMusic && !isPureMusic && !string.IsNullOrEmpty(title))
                        {
                            string tlLow = title.ToLowerInvariant();
                            if (tlLow.EndsWith(".mp4") || tlLow.EndsWith(".mkv") || tlLow.EndsWith(".avi") ||
                                tlLow.EndsWith(".webm") || tlLow.EndsWith(".mov") || tlLow.EndsWith(".wmv") || tlLow.EndsWith(".m4v"))
                                titleLooksVideoExt = true;
                        }

                        bool isVideoSession = !isPureMusic && (smtcTypeVideo || isDedVideo || titleLooksVideoExt);
                        if (isPlaying && isVideoSession)
                            foundSmtcVideoPlaying = true;
                        if (isPlaying && isBrowserSession && !smtcTypeMusic)
                            foundBrowserSmtcPlaying = true;

                        var snap = new MediaSessionSnapshot
                        {
                            AppId = appId,
                            DisplayAppName = FormatFriendlyAppName(appId),
                            Title = title,
                            Artist = artist,
                            IsPlaying = isPlaying,
                            IsDedicatedPlayer = IsDedicatedMusicApp(appId),
                            IsVideoPlayback = isVideoSession,
                            PositionSec = posSec,
                            DurationSec = durSec,
                            SampledAtUtc = DateTime.UtcNow,
                            NativeSession = s,
                            HasRealMetadata = hasRealMeta
                        };
                        string cachedExe;
                        lock (_exeCacheLock)
                        {
                            if (_exePathCache.TryGetValue(appId, out cachedExe))
                                snap.ExecutablePath = cachedExe;
                        }
                        TryApplyCachedCover(snap);
                        list.Add(snap);
                    }
                }
            }
            catch
            {
                lock (_smtcLock)
                {
                    _cachedMgr = null;
                    _mgrEventsWired = false;
                    _sessionCache.Clear();
                    _sessionsListDirty = true;
                }
            }

            SmtcVideoPlayingNow = foundSmtcVideoPlaying;
            SmtcBrowserPlayingNow = foundBrowserSmtcPlaying;

            if (list.Count == 0)
            {
                lock (_smtcLock) { _prevPlayingAppIds.Clear(); }
                activeSession = new MediaSessionSnapshot();
                activeIndex = 0;
                return list;
            }

            // If another player newly transitioned from Paused -> Playing externally, release manual pin so active audio surfaces;
            // otherwise keep user's manual selection strictly pinned (+5000) so GetCurrentSession() / playing browser never snaps back!
            lock (_smtcLock)
            {
                string curManual = _manualSelectedAppId;
                if (!string.IsNullOrEmpty(curManual))
                {
                    bool manualStillExists = false;
                    bool externalNewlyStarted = false;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var it = list[i];
                        if (string.Equals(it.AppId, curManual, StringComparison.OrdinalIgnoreCase))
                            manualStillExists = true;
                        else if (it.IsPlaying && !_prevPlayingAppIds.Contains(it.AppId))
                            externalNewlyStarted = true;
                    }
                    if (!manualStillExists || externalNewlyStarted)
                        _manualSelectedAppId = "";
                }

                _prevPlayingAppIds.Clear();
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].IsPlaying && !string.IsNullOrEmpty(list[i].AppId))
                        _prevPlayingAppIds.Add(list[i].AppId);
                }
            }

            string pinnedAppId = _manualSelectedAppId;
            int bestIdx = 0;
            int bestScore = int.MinValue;
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i];
                int score = 0;
                if (item.IsPlaying) score += 1000;
                if (preferDedicatedPlayers && item.IsDedicatedPlayer) score += 450;
                if (!string.IsNullOrEmpty(pinnedAppId) &&
                    string.Equals(item.AppId, pinnedAppId, StringComparison.OrdinalIgnoreCase))
                {
                    score += 5000;
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }

            _selectedPlayerIndex = bestIdx;
            activeIndex = bestIdx;
            activeSession = list[bestIdx];

            AttachOrQueueCoverArtAsync(activeSession, false);
            return list;
        }

        public static string CycleNextPlayer(List<MediaSessionSnapshot> players, string currentAppId = null)
        {
            if (players == null || players.Count <= 1) return "";
            int curIdx = -1;
            if (!string.IsNullOrEmpty(currentAppId))
            {
                for (int i = 0; i < players.Count; i++)
                {
                    if (string.Equals(players[i].AppId, currentAppId, StringComparison.OrdinalIgnoreCase))
                    {
                        curIdx = i;
                        break;
                    }
                }
            }
            if (curIdx < 0)
                curIdx = Math.Max(0, Math.Min(players.Count - 1, _selectedPlayerIndex));
            int nextIdx = (curIdx + 1) % players.Count;
            _selectedPlayerIndex = nextIdx;
            _manualSelectedAppId = players[nextIdx].AppId ?? "";
            return _manualSelectedAppId;
        }

        public static void SelectPlayerByAppId(string appId)
        {
            _manualSelectedAppId = appId ?? "";
        }

        public static string BuildCoverCacheKey(MediaSessionSnapshot snap)
        {
            if (snap == null) return "";
            string trackKey = PlayerFavoriteEngine.BuildTrackKey(snap);
            if (string.IsNullOrEmpty(trackKey)) return "";
            string appLow = (snap.AppId ?? "").Trim().ToLowerInvariant();
            string artistLow = (snap.Artist ?? "").Trim().ToLowerInvariant();
            string titleLow = (snap.Title ?? "").Trim().ToLowerInvariant();
            return appLow + "::" + artistLow + "::" + titleLow;
        }

        private static string ComputeBytesHashFnv1a(byte[] data, int len)
        {
            if (data == null || len <= 0) return "";
            unchecked
            {
                ulong hash = 14695981039346656037UL;
                int n = Math.Min(data.Length, len);
                int step = n > 65536 ? (n / 16384) : 1;
                for (int i = 0; i < n; i += step)
                {
                    hash ^= data[i];
                    hash *= 1099511628211UL;
                }
                hash ^= (ulong)n;
                return hash.ToString("X16") + ":" + n;
            }
        }

        public static bool TryApplyCachedCover(MediaSessionSnapshot snap)
        {
            if (snap == null) return false;
            string key = BuildCoverCacheKey(snap);
            if (string.IsNullOrEmpty(key)) return false;
            lock (_coverLock)
            {
                CachedCoverEntry ce;
                if (_coverCache.TryGetValue(key, out ce) && ce != null && ce.Bitmap != null)
                {
                    ce.LastUsedTick = Environment.TickCount;
                    snap.CoverBitmap = ce.Bitmap;
                    snap.CoverColor1 = ce.Color1;
                    snap.CoverColor2 = ce.Color2;
                    snap.HasCoverColors = true;
                    return true;
                }
            }
            return false;
        }

        public static bool TryAttachCachedCover(MediaSessionSnapshot snap)
        {
            return TryApplyCachedCover(snap);
        }

        public static void ForceRefreshAllSessionsAfterResume(string reason = "Resume")
        {
            lock (_smtcLock)
            {
                _sessionsListDirty = true;
                foreach (var kv in _sessionCache)
                {
                    if (kv.Value != null)
                    {
                        kv.Value.PropsDirty = true;
                        kv.Value.LastPropsFetchTick = 0;
                        kv.Value.MissingThumbRetries = 0;
                        Interlocked.Increment(ref kv.Value.ThumbnailVersion);
                    }
                }
            }
            lock (_coverLock)
            {
                _loadingCoverKey = "";
                _loadingCoverThumbVer = -1;
            }
            InvalidateHwndCache();
            PlayerFavoriteEngine.LogDiagnosticPublic("STAGE:RESYNC", "Invalidated SMTC metadata, cover flight state & HWND cache (" + (reason ?? "Resume") + ")");
        }

        private static void StoreCoverInCacheLocked(string key, string appId, Bitmap bmp, Color c1, Color c2, string byteHash, int thumbVer)
        {
            CachedCoverEntry existing;
            if (_coverCache.TryGetValue(key, out existing) && existing != null && existing.Bitmap != null && !ReferenceEquals(existing.Bitmap, bmp))
            {
                _retiredCovers.Enqueue(existing.Bitmap);
            }
            _coverCache[key] = new CachedCoverEntry
            {
                Bitmap = bmp,
                Color1 = c1,
                Color2 = c2,
                ByteHash = byteHash,
                ThumbVersion = thumbVer,
                LastUsedTick = Environment.TickCount
            };

            if (!string.IsNullOrEmpty(appId) && !string.IsNullOrEmpty(byteHash))
            {
                _lastCoverHashByApp[appId] = byteHash;
                _lastTrackKeyByApp[appId] = key;
            }

            while (_coverCache.Count > MaxCoverCacheEntries)
            {
                string oldestKey = null;
                int oldestTick = int.MaxValue;
                foreach (var kv in _coverCache)
                {
                    if (string.Equals(kv.Key, key, StringComparison.Ordinal)) continue;
                    if (oldestKey == null || unchecked(kv.Value.LastUsedTick - oldestTick) < 0)
                    {
                        oldestKey = kv.Key;
                        oldestTick = kv.Value.LastUsedTick;
                    }
                }
                if (oldestKey == null) break;
                CachedCoverEntry evicted = _coverCache[oldestKey];
                _coverCache.Remove(oldestKey);
                if (evicted != null && evicted.Bitmap != null)
                    _retiredCovers.Enqueue(evicted.Bitmap);
            }

            while (_retiredCovers.Count > 16)
            {
                var oldCover = _retiredCovers.Dequeue();
                if (oldCover != null) { try { oldCover.Dispose(); } catch { } }
            }
        }

        public static void AttachOrQueueCoverArtAsync(MediaSessionSnapshot snap, bool immediate = false, bool forceReload = false)
        {
            if (snap == null || snap.NativeSession == null) return;
            string key = BuildCoverCacheKey(snap);
            if (string.IsNullOrEmpty(key))
            {
                // Placeholder metadata ("На паузе" / "Воспроизведение"): never poison cover cache!
                return;
            }

            string capturedAppId = snap.AppId ?? "";
            int thumbVer = 0;
            lock (_smtcLock)
            {
                CachedSmtcSession entry;
                if (_sessionCache.TryGetValue(capturedAppId, out entry) && entry != null)
                    thumbVer = Volatile.Read(ref entry.ThumbnailVersion);
            }

            int myGen;
            string prevTrackKeyForApp = "";
            string prevHashForApp = "";
            lock (_coverLock)
            {
                CachedCoverEntry ce;
                bool hasCached = _coverCache.TryGetValue(key, out ce) && ce != null && ce.Bitmap != null;
                if (hasCached)
                {
                    ce.LastUsedTick = Environment.TickCount;
                    snap.CoverBitmap = ce.Bitmap;
                    snap.CoverColor1 = ce.Color1;
                    snap.CoverColor2 = ce.Color2;
                    snap.HasCoverColors = true;
                    if (!forceReload && ce.ThumbVersion >= thumbVer)
                        return;
                }
                else
                {
                    snap.CoverBitmap = null;
                    snap.HasCoverColors = false;
                }

                // Deduplicate: if a worker is already fetching cover art for this exact (key, thumbVer), let it finish!
                if (!forceReload && string.Equals(key, _loadingCoverKey, StringComparison.Ordinal) && _loadingCoverThumbVer == thumbVer)
                    return;

                _loadingCoverKey = key;
                _loadingCoverThumbVer = thumbVer;
                _lastTrackKeyByApp.TryGetValue(capturedAppId, out prevTrackKeyForApp);
                _lastCoverHashByApp.TryGetValue(capturedAppId, out prevHashForApp);
                myGen = Interlocked.Increment(ref _coverLoadGen);
            }

            var capturedSes = (GlobalSystemMediaTransportControlsSession)snap.NativeSession;
            bool isDifferentTrackFromLast = !string.IsNullOrEmpty(prevTrackKeyForApp) &&
                                            !string.Equals(prevTrackKeyForApp, key, StringComparison.Ordinal);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    // Retry schedule handles delayed SMTC thumbnails (200-900ms in Yandex Music / Spotify / Chrome) & post-game swap-in!
                    int[] retryDelaysMs = immediate
                        ? new int[] { 0, 300, 700, 1200 }
                        : new int[] { 90, 300, 750, 1300 };

                    for (int attempt = 0; attempt < retryDelaysMs.Length; attempt++)
                    {
                        if (retryDelaysMs[attempt] > 0)
                            Thread.Sleep(retryDelaysMs[attempt]);
                        if (Volatile.Read(ref _coverLoadGen) != myGen) return;

                        IRandomAccessStreamReference tr = null;
                        if (attempt == 0 && !forceReload)
                        {
                            lock (_smtcLock)
                            {
                                CachedSmtcSession entry;
                                if (_sessionCache.TryGetValue(capturedAppId, out entry) && entry != null)
                                    tr = entry.ThumbnailRef;
                            }
                        }

                        if (tr == null)
                        {
                            var props = WaitWinRt(capturedSes.TryGetMediaPropertiesAsync(), 800);
                            if (Volatile.Read(ref _coverLoadGen) != myGen) return;
                            if (props != null && props.Thumbnail != null)
                            {
                                tr = props.Thumbnail;
                                lock (_smtcLock)
                                {
                                    CachedSmtcSession entry;
                                    if (_sessionCache.TryGetValue(capturedAppId, out entry) && entry != null)
                                        entry.ThumbnailRef = tr;
                                }
                            }
                        }

                        if (tr == null)
                            continue;

                        byte[] raw = null;
                        using (var stream = WaitWinRt(tr.OpenReadAsync(), 1200))
                        {
                            if (Volatile.Read(ref _coverLoadGen) != myGen) return;
                            if (stream != null && stream.Size > 0 && stream.Size < 12000000)
                            {
                                try { stream.Seek(0); } catch { }
                                uint size = (uint)stream.Size;
                                using (var reader = new DataReader(stream))
                                {
                                    uint loadedBytes = WaitWinRt(reader.LoadAsync(size), 1200);
                                    if (Volatile.Read(ref _coverLoadGen) != myGen) return;
                                    if (loadedBytes > 0)
                                    {
                                        uint readLen = Math.Min(size, loadedBytes);
                                        raw = new byte[readLen];
                                        reader.ReadBytes(raw);
                                    }
                                }
                            }
                        }

                        if (raw == null || raw.Length == 0)
                            continue;

                        string byteHash = ComputeBytesHashFnv1a(raw, raw.Length);
                        Bitmap bmp = null;
                        Color ext1 = Color.FromArgb(34, 211, 238);
                        Color ext2 = Color.FromArgb(236, 72, 153);
                        using (var ms = new MemoryStream(raw))
                        using (var srcImg = Image.FromStream(ms))
                        {
                            bmp = new Bitmap(92, 92, PixelFormat.Format32bppPArgb);
                            using (Graphics g = Graphics.FromImage(bmp))
                            {
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                g.SmoothingMode = SmoothingMode.AntiAlias;
                                g.DrawImage(srcImg, new Rectangle(0, 0, 92, 92));
                            }
                            ColorThemeUtils.ExtractDominantPairFromBitmap(bmp, out ext1, out ext2);
                        }

                        if (Volatile.Read(ref _coverLoadGen) != myGen)
                        {
                            if (bmp != null) { try { bmp.Dispose(); } catch { } }
                            return;
                        }

                        bool looksStaleFromPrevTrack = isDifferentTrackFromLast &&
                                                       !string.IsNullOrEmpty(prevHashForApp) &&
                                                       string.Equals(byteHash, prevHashForApp, StringComparison.Ordinal) &&
                                                       attempt < retryDelaysMs.Length - 1;

                        bool shouldNotify = false;
                        lock (_coverLock)
                        {
                            CachedCoverEntry prevEntry;
                            bool sameHashAlreadyCached = _coverCache.TryGetValue(key, out prevEntry) &&
                                                         prevEntry != null &&
                                                         prevEntry.Bitmap != null &&
                                                         string.Equals(prevEntry.ByteHash, byteHash, StringComparison.Ordinal);

                            if (sameHashAlreadyCached)
                            {
                                prevEntry.ThumbVersion = thumbVer;
                                prevEntry.LastUsedTick = Environment.TickCount;
                                snap.CoverBitmap = prevEntry.Bitmap;
                                snap.CoverColor1 = prevEntry.Color1;
                                snap.CoverColor2 = prevEntry.Color2;
                                snap.HasCoverColors = true;
                                try { bmp.Dispose(); } catch { }
                            }
                            else
                            {
                                StoreCoverInCacheLocked(key, capturedAppId, bmp, ext1, ext2, byteHash, thumbVer);
                                snap.CoverBitmap = bmp;
                                snap.CoverColor1 = ext1;
                                snap.CoverColor2 = ext2;
                                snap.HasCoverColors = true;
                                shouldNotify = true;
                            }
                        }

                        if (shouldNotify)
                        {
                            Action ev = OnAsyncCoverArtReady;
                            if (ev != null) { try { ev(); } catch { } }
                        }

                        // If bytes matched the previous track's exact cover (Electron delayed artwork swap), keep retrying!
                        if (looksStaleFromPrevTrack)
                            continue;

                        return;
                    }
                }
                catch { }
                finally
                {
                    lock (_coverLock)
                    {
                        if (Volatile.Read(ref _coverLoadGen) == myGen && string.Equals(_loadingCoverKey, key, StringComparison.Ordinal))
                        {
                            _loadingCoverKey = "";
                            _loadingCoverThumbVer = -1;
                        }
                    }
                }
            });
        }

        private static void EnsureTransportWorkerStarted()
        {
            if (_transportThread != null) return;
            lock (_transportQueueLock)
            {
                if (_transportThread != null) return;
                _transportThread = new Thread(TransportWorkerLoop)
                {
                    IsBackground = true,
                    Name = "DynamicIslandTransportWorker"
                };
                _transportThread.SetApartmentState(ApartmentState.MTA);
                _transportThread.Start();
            }
        }

        private static void TransportWorkerLoop()
        {
            try { NativeWin32.CoInitializeEx(IntPtr.Zero, 0 /* COINIT_MULTITHREADED */); } catch { }
            while (true)
            {
                _transportWake.WaitOne(5000);
                while (true)
                {
                    TransportCmdItem item = null;
                    lock (_transportQueueLock)
                    {
                        if (_transportQueue.Count > 0)
                            item = _transportQueue.Dequeue();
                    }
                    if (item == null) break;

                    bool handledBySmtc = false;
                    try
                    {
                        if (item.NativeSession != null)
                        {
                            var nativeSes = (GlobalSystemMediaTransportControlsSession)item.NativeSession;
                            if (item.Command == "play_pause")
                            {
                                if (item.WasPlayingBeforeClick)
                                {
                                    bool okPause = WaitWinRt(nativeSes.TryPauseAsync(), 280);
                                    if (!okPause)
                                        WaitWinRt(nativeSes.TryTogglePlayPauseAsync(), 280);
                                }
                                else
                                {
                                    bool okPlay = WaitWinRt(nativeSes.TryPlayAsync(), 280);
                                    if (!okPlay)
                                        WaitWinRt(nativeSes.TryTogglePlayPauseAsync(), 280);
                                }
                                handledBySmtc = true;
                            }
                            else if (item.Command == "next")
                            {
                                WaitWinRt(nativeSes.TrySkipNextAsync(), 280);
                                handledBySmtc = true;
                            }
                            else if (item.Command == "prev")
                            {
                                WaitWinRt(nativeSes.TrySkipPreviousAsync(), 280);
                                handledBySmtc = true;
                            }
                            else if (item.Command == "seek" && item.DurationSec > 0)
                            {
                                double targetSec = item.DurationSec * Math.Max(0.0, Math.Min(1.0, item.SeekRatio));
                                long targetTicks = (long)(targetSec * 10000000.0);
                                WaitWinRt(nativeSes.TryChangePlaybackPositionAsync(targetTicks), 280);
                                handledBySmtc = true;
                            }
                        }
                    }
                    catch { }

                    if (!handledBySmtc && item.Command != "seek")
                    {
                        if (item.Command == "play_pause") NativeWin32.SendMediaKey(NativeWin32.VK_MEDIA_PLAY_PAUSE);
                        else if (item.Command == "next") NativeWin32.SendMediaKey(NativeWin32.VK_MEDIA_NEXT_TRACK);
                        else if (item.Command == "prev") NativeWin32.SendMediaKey(NativeWin32.VK_MEDIA_PREV_TRACK);
                    }

                    if (item.OnAfter != null)
                    {
                        try { item.OnAfter(); } catch { }
                    }
                }
            }
        }

        public static void ExecuteTransportCommandAsync(MediaSessionSnapshot snap, string command, double seekRatio = 0.0, Action onAfterCommand = null, bool? explicitWasPlaying = null)
        {
            EnsureTransportWorkerStarted();
            object nativeSes = snap != null ? snap.NativeSession : null;
            bool wasPlaying = explicitWasPlaying.HasValue ? explicitWasPlaying.Value : (snap != null && snap.IsPlaying);
            double durSec = snap != null ? snap.DurationSec : 0.0;

            lock (_transportQueueLock)
            {
                // Coalesce stale seek commands if user drags rapidly; cap backlog if spamming buttons
                if (command == "seek" && _transportQueue.Count > 0)
                {
                    var kept = new List<TransportCmdItem>(_transportQueue.Count);
                    while (_transportQueue.Count > 0)
                    {
                        var q = _transportQueue.Dequeue();
                        if (q.Command != "seek") kept.Add(q);
                    }
                    for (int i = 0; i < kept.Count; i++) _transportQueue.Enqueue(kept[i]);
                }
                else if (_transportQueue.Count > 8)
                {
                    while (_transportQueue.Count > 6) _transportQueue.Dequeue();
                }

                _transportQueue.Enqueue(new TransportCmdItem
                {
                    NativeSession = nativeSes,
                    Command = command,
                    WasPlayingBeforeClick = wasPlaying,
                    DurationSec = durSec,
                    SeekRatio = seekRatio,
                    OnAfter = onAfterCommand
                });
            }
            _transportWake.Set();
        }

        public static IntPtr FindRenderWidgetChild(IntPtr topHwnd)
        {
            if (topHwnd == IntPtr.Zero || !NativeWin32.IsWindow(topHwnd)) return IntPtr.Zero;
            IntPtr foundRender = IntPtr.Zero;
            int bestArea = -1;
            try
            {
                NativeWin32.EnumChildWindows(topHwnd, (ch, lParam) =>
                {
                    var cls = new StringBuilder(128);
                    NativeWin32.GetClassName(ch, cls, 128);
                    if (cls.ToString().IndexOf("Chrome_RenderWidgetHostHWND", StringComparison.Ordinal) >= 0)
                    {
                        NativeWin32.RECT r;
                        int area = 0;
                        if (NativeWin32.GetWindowRect(ch, out r))
                            area = Math.Max(0, r.Right - r.Left) * Math.Max(0, r.Bottom - r.Top);
                        if (area > bestArea) { bestArea = area; foundRender = ch; }
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return foundRender;
        }

        private static void CollectCandidatePidsAndExe(MediaSessionSnapshot snap, bool isSpotify, bool isYandex, out HashSet<uint> pidSet)
        {
            pidSet = new HashSet<uint>();
            if (snap == null) return;

            string rawAppId = (snap.AppId ?? "").Trim();
            string appLow = (rawAppId + " " + (snap.DisplayAppName ?? "")).ToLowerInvariant();
            string stem = rawAppId;
            if (stem.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                stem = stem.Substring(0, stem.Length - 4);
            string bangTail = "";
            if (stem.Contains("!"))
            {
                string[] parts = stem.Split('!');
                stem = parts[0];
                bangTail = parts[parts.Length - 1];
            }
            if (stem.Contains("_"))
                stem = stem.Split('_')[0];

            var candidateStems = new List<string>();
            var seenStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string> addStem = s =>
            {
                if (!string.IsNullOrWhiteSpace(s) && seenStems.Add(s.Trim()))
                    candidateStems.Add(s.Trim());
            };
            addStem(stem);
            addStem(bangTail);
            if (isYandex) { addStem("Яндекс Музыка"); addStem("YandexMusic"); }
            if (isSpotify) { addStem("Spotify"); }
            if (appLow.Contains("vkmusic") || appLow.Contains("vk music") || appLow.Contains("vk музыка"))
            {
                addStem("VK Музыка");
                addStem("VK Music");
                addStem("VKMusic");
            }
            if (appLow.Contains("aimp")) addStem("AIMP");
            if (appLow.Contains("foobar")) addStem("foobar2000");
            if (appLow.Contains("musicbee")) addStem("MusicBee");
            if (appLow.Contains("applemusic")) { addStem("AppleMusic"); addStem("AMPLibraryAgent"); }
            if (appLow.Contains("itunes")) addStem("iTunes");
            if (appLow.Contains("zunemusic") || appLow.Contains("music.ui") || appLow.Contains("microsoft.media.player") || appLow.Contains("media player"))
            {
                addStem("MediaPlayer");
                addStem("Music.UI");
                addStem("wmplayer");
            }
            if (appLow.Contains("vlc")) addStem("vlc");
            if (appLow.Contains("mpc-hc")) { addStem("mpc-hc64"); addStem("mpc-hc"); }
            if (appLow.Contains("potplayer")) { addStem("PotPlayerMini64"); addStem("PotPlayerMini"); }
            if (appLow.Contains("msedge")) addStem("msedge");
            else if (appLow.Contains("chrome")) addStem("chrome");
            else if (appLow.Contains("brave")) addStem("brave");
            else if (appLow.Contains("vivaldi")) addStem("vivaldi");
            else if (appLow.Contains("opera")) { addStem("opera"); addStem("opera_gx"); }
            else if (appLow.Contains("firefox") || appLow.Contains("308046b0af4a39cb")) addStem("firefox");
            else if (appLow.Contains("yandex") && appLow.Contains("browser")) addStem("browser");

            try
            {
                for (int i = 0; i < candidateStems.Count; i++)
                {
                    string cs = candidateStems[i];
                    if (string.IsNullOrWhiteSpace(cs)) continue;
                    Process[] byName = Process.GetProcessesByName(cs);
                    try
                    {
                        for (int j = 0; j < byName.Length; j++)
                        {
                            uint pid = (uint)byName[j].Id;
                            pidSet.Add(pid);
                            if (string.IsNullOrEmpty(snap.ExecutablePath))
                            {
                                string pName;
                                string fullExe = SystemSensors.TryQueryProcessPathFast(pid, out pName);
                                if (!string.IsNullOrEmpty(fullExe) && File.Exists(fullExe))
                                {
                                    snap.ExecutablePath = fullExe;
                                    if (!string.IsNullOrEmpty(rawAppId))
                                    {
                                        lock (_exeCacheLock) { _exePathCache[rawAppId] = fullExe; }
                                    }
                                }
                            }
                        }
                    }
                    finally { DisposeProcessArray(byName); }
                }

                if (pidSet.Count == 0 && !string.IsNullOrWhiteSpace(stem) && stem.Length >= 3)
                {
                    string needle = stem.ToLowerInvariant();
                    if (needle.Contains("."))
                    {
                        string[] dotParts = needle.Split('.');
                        needle = dotParts[dotParts.Length - 1];
                    }
                    if (needle.Length >= 3)
                    {
                        Process[] allProcs = Process.GetProcesses();
                        try
                        {
                            for (int j = 0; j < allProcs.Length; j++)
                            {
                                try
                                {
                                    string pn = (allProcs[j].ProcessName ?? "").ToLowerInvariant();
                                    if (pn.Contains(needle) ||
                                        (isYandex && (pn.Contains("yandexmusic") || pn.Contains("яндекс"))) ||
                                        (isSpotify && pn.Contains("spotify")))
                                    {
                                        uint pid = (uint)allProcs[j].Id;
                                        pidSet.Add(pid);
                                        if (string.IsNullOrEmpty(snap.ExecutablePath))
                                        {
                                            string pName;
                                            string fullExe = SystemSensors.TryQueryProcessPathFast(pid, out pName);
                                            if (!string.IsNullOrEmpty(fullExe) && File.Exists(fullExe))
                                            {
                                                snap.ExecutablePath = fullExe;
                                                if (!string.IsNullOrEmpty(rawAppId))
                                                {
                                                    lock (_exeCacheLock) { _exePathCache[rawAppId] = fullExe; }
                                                }
                                            }
                                        }
                                    }
                                }
                                catch { }
                            }
                        }
                        finally { DisposeProcessArray(allProcs); }
                    }
                }
            }
            catch { }
        }

        public static IntPtr FindPlayerWindowSafe(MediaSessionSnapshot snap, bool isSpotify, bool isYandex, out string bestWindowTitle, out IntPtr renderWidgetHwnd)
        {
            bestWindowTitle = "";
            renderWidgetHwnd = IntPtr.Zero;
            if (snap == null) return IntPtr.Zero;

            string rawAppId = (snap.AppId ?? "").Trim();
            int nowTick = Environment.TickCount;
            if (!string.IsNullOrEmpty(rawAppId) && !IsBrowserAppId(rawAppId))
            {
                lock (_hwndCacheLock)
                {
                    CachedPlayerHwndEntry ce;
                    if (_playerHwndCache.TryGetValue(rawAppId, out ce) &&
                        unchecked(nowTick - ce.CachedTick) < 4000 &&
                        ce.TopHwnd != IntPtr.Zero &&
                        NativeWin32.IsWindow(ce.TopHwnd))
                    {
                        var sbNow = new StringBuilder(256);
                        NativeWin32.GetWindowText(ce.TopHwnd, sbNow, 256);
                        bestWindowTitle = sbNow.ToString();
                        renderWidgetHwnd = (ce.RenderHwnd != IntPtr.Zero && NativeWin32.IsWindow(ce.RenderHwnd))
                            ? ce.RenderHwnd
                            : FindRenderWidgetChild(ce.TopHwnd);
                        ce.RenderHwnd = renderWidgetHwnd;
                        return ce.TopHwnd;
                    }
                }
            }

            HashSet<uint> pidSet;
            CollectCandidatePidsAndExe(snap, isSpotify, isYandex, out pidSet);

            IntPtr bestHwnd = IntPtr.Zero, bestRender = IntPtr.Zero;
            string bestTitle = "";
            int bestScore = int.MinValue;
            string trackTitleLow = (snap.Title ?? "").Trim().ToLowerInvariant();
            string artistLow = (snap.Artist ?? "").Trim().ToLowerInvariant();

            NativeWin32.EnumWindows((hWnd, lParam) =>
            {
                uint pid;
                NativeWin32.GetWindowThreadProcessId(hWnd, out pid);

                var cls = new StringBuilder(256);
                NativeWin32.GetClassName(hWnd, cls, 256);
                string clsName = cls.ToString();
                if (clsName == "Chrome_WidgetWin_0" || clsName == "IME" || clsName == "MSCTFIME UI") return true;

                bool matchedPid = pidSet.Contains(pid);
                if (!matchedPid && clsName == "ApplicationFrameWindow" && pidSet.Count > 0)
                {
                    NativeWin32.EnumChildWindows(hWnd, (ch, lp) =>
                    {
                        uint chPid;
                        NativeWin32.GetWindowThreadProcessId(ch, out chPid);
                        if (pidSet.Contains(chPid)) { matchedPid = true; return false; }
                        return true;
                    }, IntPtr.Zero);
                }
                if (!matchedPid) return true;

                var sbTitle = new StringBuilder(256);
                NativeWin32.GetWindowText(hWnd, sbTitle, 256);
                string wTitle = sbTitle.ToString();
                string wTitleLow = wTitle.ToLowerInvariant();

                NativeWin32.RECT rc;
                NativeWin32.GetWindowRect(hWnd, out rc);
                int w = rc.Right - rc.Left, h = rc.Bottom - rc.Top;
                bool vis = NativeWin32.IsWindowVisible(hWnd);
                bool iconic = NativeWin32.IsIconic(hWnd);
                IntPtr childRender = FindRenderWidgetChild(hWnd);

                int sc = 0;
                if (childRender != IntPtr.Zero) sc += 5000;
                if (clsName == "Chrome_WidgetWin_1" || clsName == "ApplicationFrameWindow" || clsName.Contains("WinUIDesktopWin32WindowClass") || clsName.Contains("Qt") || clsName.Contains("AIMP")) sc += 2200;
                else if (clsName.Contains("Chrome_WidgetWin")) sc += 600;
                if (!string.IsNullOrWhiteSpace(wTitle)) sc += 1200;
                if (!string.IsNullOrEmpty(trackTitleLow) && trackTitleLow.Length >= 3 && wTitleLow.Contains(trackTitleLow)) sc += 2400;
                else if (!string.IsNullOrEmpty(artistLow) && artistLow.Length >= 3 && wTitleLow.Contains(artistLow)) sc += 1100;
                if (wTitleLow.Contains("музык") || wTitleLow.Contains("music") || wTitleLow.Contains("spotify") || wTitleLow.Contains("deezer") || wTitleLow.Contains("soundcloud") || wTitleLow.Contains("tidal")) sc += 900;

                if (vis && !iconic && w >= 180 && h >= 120) sc += 6000 + Math.Min(900, (w * h) / 2500);
                else if (iconic) sc += 4500;
                else if (!vis) sc -= (childRender != IntPtr.Zero || clsName == "Chrome_WidgetWin_1" || clsName == "ApplicationFrameWindow") ? 500 : 3500;

                if (sc > bestScore && sc >= 1100)
                {
                    bestScore = sc; bestHwnd = hWnd; bestRender = childRender; bestTitle = wTitle;
                }
                return true;
            }, IntPtr.Zero);

            bestWindowTitle = bestTitle;
            renderWidgetHwnd = bestRender;
            if (bestHwnd != IntPtr.Zero && !string.IsNullOrEmpty(rawAppId))
            {
                lock (_hwndCacheLock)
                {
                    _playerHwndCache[rawAppId] = new CachedPlayerHwndEntry
                    {
                        TopHwnd = bestHwnd,
                        RenderHwnd = bestRender,
                        Title = bestTitle,
                        CachedTick = nowTick
                    };
                }
            }
            return bestHwnd;
        }

        public static void ActivatePlayerWindowAsync(MediaSessionSnapshot snap)
        {
            if (snap == null) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string rawAppId = (snap.AppId ?? "").Trim();
                    string appLow = (rawAppId + " " + (snap.DisplayAppName ?? "")).ToLowerInvariant();
                    bool isYandex = (appLow.Contains("яндекс") || appLow.Contains("yandex")) && !IsBrowserAppId(rawAppId);
                    bool isSpotify = appLow.Contains("spotify") && !IsBrowserAppId(rawAppId);
                    string trackTitleLow = (snap.Title ?? "").Trim().ToLowerInvariant();

                    HashSet<uint> pidSet;
                    CollectCandidatePidsAndExe(snap, isSpotify, isYandex, out pidSet);

                    IntPtr bestVisOrIconicHwnd = IntPtr.Zero;
                    IntPtr bestHiddenMainHwnd = IntPtr.Zero;
                    int bestVisScore = int.MinValue;
                    int bestHiddenScore = int.MinValue;

                    if (pidSet.Count > 0)
                    {
                        NativeWin32.EnumWindows((hWnd, lParam) =>
                        {
                            uint pid;
                            NativeWin32.GetWindowThreadProcessId(hWnd, out pid);

                            var cls = new StringBuilder(256);
                            NativeWin32.GetClassName(hWnd, cls, 256);
                            string clsName = cls.ToString();
                            if (clsName == "Chrome_WidgetWin_0" || clsName == "IME" || clsName == "MSCTFIME UI") return true;

                            bool matchedPid = pidSet.Contains(pid);
                            if (!matchedPid && clsName == "ApplicationFrameWindow")
                            {
                                NativeWin32.EnumChildWindows(hWnd, (ch, lp) =>
                                {
                                    uint chPid;
                                    NativeWin32.GetWindowThreadProcessId(ch, out chPid);
                                    if (pidSet.Contains(chPid)) { matchedPid = true; return false; }
                                    return true;
                                }, IntPtr.Zero);
                            }
                            if (!matchedPid) return true;

                            var txt = new StringBuilder(256);
                            NativeWin32.GetWindowText(hWnd, txt, 256);
                            string title = txt.ToString();
                            string titleLow = title.ToLowerInvariant();

                            NativeWin32.RECT rc;
                            NativeWin32.GetWindowRect(hWnd, out rc);
                            int w = rc.Right - rc.Left;
                            int h = rc.Bottom - rc.Top;
                            bool vis = NativeWin32.IsWindowVisible(hWnd);
                            bool iconic = NativeWin32.IsIconic(hWnd);

                            bool isMainClass = clsName == "Chrome_WidgetWin_1" || clsName.Contains("Qt") ||
                                               clsName.Contains("AIMP") || clsName == "ApplicationFrameWindow" ||
                                               clsName.Contains("WinUIDesktopWin32WindowClass") || clsName == "MozillaWindowClass";

                            if (vis || iconic)
                            {
                                if (!iconic && (w < 160 || h < 110)) return true;
                                int sc = (iconic ? 450000 : Math.Min(900000, Math.Max(1, w * h))) +
                                         (isMainClass ? 250000 : 0) +
                                         (!string.IsNullOrWhiteSpace(title) ? 60000 : 0) +
                                         (!string.IsNullOrEmpty(trackTitleLow) && trackTitleLow.Length >= 3 && titleLow.Contains(trackTitleLow) ? 300000 : 0);
                                if (sc > bestVisScore)
                                {
                                    bestVisScore = sc;
                                    bestVisOrIconicHwnd = hWnd;
                                }
                            }
                            else if (isMainClass || (!string.IsNullOrWhiteSpace(title) && w >= 160))
                            {
                                int hsc = (isMainClass ? 2000 : 0) + (!string.IsNullOrWhiteSpace(title) ? 1000 : 0) + (FindRenderWidgetChild(hWnd) != IntPtr.Zero ? 3000 : 0);
                                if (hsc > bestHiddenScore)
                                {
                                    bestHiddenScore = hsc;
                                    bestHiddenMainHwnd = hWnd;
                                }
                            }
                            return true;
                        }, IntPtr.Zero);
                    }

                    // Case A: Window is already open on desktop or minimized to taskbar (IsIconic) -> restore & focus directly!
                    if (bestVisOrIconicHwnd != IntPtr.Zero)
                    {
                        bool wasIconic = NativeWin32.IsIconic(bestVisOrIconicHwnd);
                        bool fgOk = NativeWin32.ForceForegroundWindow(bestVisOrIconicHwnd);
                        PlayerFavoriteEngine.LogPlayerOpen(string.Format(
                            "ActivateSession: AppId='{0}' Display='{1}' mode=DirectWindow hwnd=0x{2:X} wasIconic={3} fgOk={4}",
                            rawAppId, snap.DisplayAppName, bestVisOrIconicHwnd.ToInt64(), wasIconic, fgOk));
                        return;
                    }

                    // Case B: Player is closed to system tray (!vis && !iconic) or has no top-level window (UWP/Electron tray).
                    // Re-invoking its executable / shell:AppsFolder URI triggers single-instance restore cleanly (never call SW_SHOW raw on suspended Electron Chrome_WidgetWin_1!).
                    string launchFile = "";
                    string launchArgs = "";
                    bool exeIsProtectedUwp = InstalledMusicPlayerDiscovery.IsProtectedWindowsAppsExe(snap.ExecutablePath);
                    if (!string.IsNullOrEmpty(rawAppId) && rawAppId.Contains("!"))
                    {
                        launchFile = "explorer.exe";
                        launchArgs = @"shell:AppsFolder\" + rawAppId;
                    }
                    else if (!string.IsNullOrEmpty(snap.ExecutablePath) && !exeIsProtectedUwp && File.Exists(snap.ExecutablePath))
                    {
                        launchFile = snap.ExecutablePath;
                    }
                    else
                    {
                        var catalogPlayers = InstalledMusicPlayerDiscovery.DiscoverPlayers(null, false);
                        for (int i = 0; i < catalogPlayers.Count; i++)
                        {
                            var cp = catalogPlayers[i];
                            if (cp.IsWebFallback || cp.MatchKeywords == null) continue;
                            bool kwHit = false;
                            for (int k = 0; k < cp.MatchKeywords.Length; k++)
                            {
                                string kw = cp.MatchKeywords[k];
                                if (!string.IsNullOrEmpty(kw) && appLow.Contains(kw.ToLowerInvariant())) { kwHit = true; break; }
                            }
                            if (kwHit && !string.IsNullOrEmpty(cp.LaunchTarget))
                            {
                                launchFile = cp.LaunchTarget;
                                launchArgs = cp.LaunchArgs ?? "";
                                if (launchFile.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
                                {
                                    launchArgs = launchFile;
                                    launchFile = "explorer.exe";
                                }
                                break;
                            }
                        }
                    }

                    if (!string.IsNullOrEmpty(launchFile))
                    {
                        try
                        {
                            string workDir = "";
                            if (!launchFile.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) &&
                                File.Exists(launchFile) && launchFile.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                            {
                                workDir = Path.GetDirectoryName(launchFile) ?? "";
                            }
                            var psi = new ProcessStartInfo
                            {
                                FileName = launchFile,
                                Arguments = launchArgs,
                                UseShellExecute = true,
                                WindowStyle = ProcessWindowStyle.Normal
                            };
                            if (!string.IsNullOrEmpty(workDir) && Directory.Exists(workDir))
                                psi.WorkingDirectory = workDir;

                            using (Process.Start(psi)) { }
                            PlayerFavoriteEngine.LogPlayerOpen(string.Format(
                                "ActivateSession: AppId='{0}' mode=TraySingleInstanceInvoke target='{1}' args='{2}' workDir='{3}'",
                                rawAppId, launchFile, launchArgs, workDir));

                            int waitStart = Environment.TickCount;
                            while (unchecked(Environment.TickCount - waitStart) < 2600)
                            {
                                Thread.Sleep(160);
                                string wt;
                                IntPtr rw;
                                IntPtr wokenHwnd = FindPlayerWindowSafe(snap, isSpotify, isYandex, out wt, out rw);
                                if (wokenHwnd != IntPtr.Zero && (NativeWin32.IsWindowVisible(wokenHwnd) || NativeWin32.IsIconic(wokenHwnd)))
                                {
                                    if (NativeWin32.GetForegroundWindow() != wokenHwnd || NativeWin32.IsIconic(wokenHwnd))
                                        NativeWin32.ForceForegroundWindow(wokenHwnd);
                                    return;
                                }
                            }
                            return;
                        }
                        catch (Exception exLaunch)
                        {
                            PlayerFavoriteEngine.LogPlayerOpen(string.Format(
                                "ActivateSession ERROR: AppId='{0}' target='{1}' args='{2}' err='{3}'",
                                rawAppId, launchFile, launchArgs, exLaunch.Message));
                        }
                    }

                    if (bestHiddenMainHwnd != IntPtr.Zero && !isYandex && !isSpotify)
                    {
                        bool fgHidden = NativeWin32.ForceForegroundWindow(bestHiddenMainHwnd);
                        PlayerFavoriteEngine.LogPlayerOpen(string.Format(
                            "ActivateSession: AppId='{0}' mode=FallbackShowHiddenHwnd hwnd=0x{1:X} ok={2}",
                            rawAppId, bestHiddenMainHwnd.ToInt64(), fgHidden));
                    }
                    else
                    {
                        PlayerFavoriteEngine.LogPlayerOpen(string.Format(
                            "ActivateSession WARN: No window or launch target resolved for AppId='{0}' Display='{1}'",
                            rawAppId, snap.DisplayAppName));
                    }
                }
                catch (Exception ex)
                {
                    PlayerFavoriteEngine.LogPlayerOpen("ActivateSession EXCEPTION: " + ex.Message);
                }
            });
        }
    }

    // =========================================================================
    // 3B. NATIVE COM CUIAutomation8 (UIA v3) STA FAVORITE SYNC & SAFE DISPATCH
    //     Replaces legacy .NET 3.0 System.Windows.Automation (which crashes Electron/CEF)
    // =========================================================================
    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IComServiceProvider
    {
        [PreserveSig] int QueryService(ref Guid guidService, ref Guid riid, out IntPtr ppvObject);
    }

    public sealed class DiscoveredMusicPlayer
    {
        public string Id = "";
        public string DisplayName = "";
        public string LaunchTarget = "";
        public string LaunchArgs = "";
        public string IconSourcePath = "";
        public bool IsWebFallback = false;
        public bool IsLastUsed = false;
        public string[] MatchKeywords = new string[0];
    }

    public static class InstalledMusicPlayerDiscovery
    {
        private static readonly object _discLock = new object();
        private static List<DiscoveredMusicPlayer> _cachedPlayers = null;
        private static int _lastScanTick = 0;

        private sealed class PlayerCatalogSpec
        {
            public string Id;
            public string Name;
            public string[] ExeCandidates;
            public string[] ShortcutNames;
            public string[] UwpPrefixes;
            public string UwpEntryPoint;
            public string WebUrl;
            public string[] Keywords;
        }

        private static readonly PlayerCatalogSpec[] Catalog = new PlayerCatalogSpec[]
        {
            new PlayerCatalogSpec
            {
                Id = "yandex_music", Name = "Яндекс Музыка",
                ExeCandidates = new[] { @"%LOCALAPPDATA%\Programs\YandexMusic\Яндекс Музыка.exe", @"%LOCALAPPDATA%\Programs\YandexMusic\YandexMusic.exe" },
                ShortcutNames = new[] { "яндекс музыка", "yandex music" },
                UwpPrefixes = new[] { "Yandex.Music_" }, UwpEntryPoint = "App",
                WebUrl = "https://music.yandex.ru",
                Keywords = new[] { "яндекс", "yandexmusic", "yandex.music", "music.yandex" }
            },
            new PlayerCatalogSpec
            {
                Id = "spotify", Name = "Spotify",
                ExeCandidates = new[] { @"%APPDATA%\Spotify\Spotify.exe", @"%LOCALAPPDATA%\Microsoft\WindowsApps\Spotify.exe" },
                ShortcutNames = new[] { "spotify" },
                UwpPrefixes = new[] { "SpotifyAB.SpotifyMusic_" }, UwpEntryPoint = "Spotify",
                WebUrl = "https://open.spotify.com",
                Keywords = new[] { "spotify" }
            },
            new PlayerCatalogSpec
            {
                Id = "vk_music", Name = "VK Музыка",
                ExeCandidates = new[] { @"%LOCALAPPDATA%\Programs\vk-music\VK Музыка.exe", @"%LOCALAPPDATA%\Programs\VK Music\VK Music.exe", @"%LOCALAPPDATA%\Programs\vkmusic\VKMusic.exe" },
                ShortcutNames = new[] { "vk музыка", "vk music", "вк музыка" },
                UwpPrefixes = new string[0], UwpEntryPoint = "App",
                WebUrl = "https://vkmusic.vk.com",
                Keywords = new[] { "vkmusic", "vk музыка", "vk music", "vk.com" }
            },
            new PlayerCatalogSpec
            {
                Id = "youtube_music", Name = "YouTube Music",
                ExeCandidates = new[] { @"%LOCALAPPDATA%\Programs\youtube-music\YouTube Music.exe", @"%LOCALAPPDATA%\Programs\YouTube Music Desktop App\YouTube Music Desktop App.exe" },
                ShortcutNames = new[] { "youtube music", "yt music" },
                UwpPrefixes = new string[0], UwpEntryPoint = "App",
                WebUrl = "https://music.youtube.com",
                Keywords = new[] { "youtube music", "youtube-music", "music.youtube" }
            },
            new PlayerCatalogSpec
            {
                Id = "soundcloud", Name = "SoundCloud",
                ExeCandidates = new[] { @"%LOCALAPPDATA%\Programs\SoundCloud\SoundCloud.exe" },
                ShortcutNames = new[] { "soundcloud" },
                UwpPrefixes = new[] { "SoundCloud." }, UwpEntryPoint = "App",
                WebUrl = "https://soundcloud.com/discover",
                Keywords = new[] { "soundcloud" }
            },
            new PlayerCatalogSpec
            {
                Id = "apple_music", Name = "Apple Music",
                ExeCandidates = new[] { @"%LOCALAPPDATA%\Microsoft\WindowsApps\AppleMusic.exe", @"%ProgramFiles%\iTunes\iTunes.exe", @"%ProgramFiles(x86)%\iTunes\iTunes.exe" },
                ShortcutNames = new[] { "apple music", "itunes" },
                UwpPrefixes = new[] { "AppleInc.AppleMusicWin_", "AppleInc.iTunes_" }, UwpEntryPoint = "App",
                WebUrl = "https://music.apple.com",
                Keywords = new[] { "applemusic", "itunes", "apple music" }
            },
            new PlayerCatalogSpec
            {
                Id = "aimp", Name = "AIMP",
                ExeCandidates = new[] { @"%ProgramFiles%\AIMP\AIMP.exe", @"%ProgramFiles(x86)%\AIMP\AIMP.exe", @"%LOCALAPPDATA%\Programs\AIMP\AIMP.exe" },
                ShortcutNames = new[] { "aimp" },
                UwpPrefixes = new string[0], UwpEntryPoint = "",
                WebUrl = "",
                Keywords = new[] { "aimp" }
            },
            new PlayerCatalogSpec
            {
                Id = "foobar2000", Name = "foobar2000",
                ExeCandidates = new[] { @"%ProgramFiles%\foobar2000\foobar2000.exe", @"%ProgramFiles(x86)%\foobar2000\foobar2000.exe" },
                ShortcutNames = new[] { "foobar2000" },
                UwpPrefixes = new string[0], UwpEntryPoint = "",
                WebUrl = "",
                Keywords = new[] { "foobar" }
            },
            new PlayerCatalogSpec
            {
                Id = "musicbee", Name = "MusicBee",
                ExeCandidates = new[] { @"%ProgramFiles%\MusicBee\MusicBee.exe", @"%ProgramFiles(x86)%\MusicBee\MusicBee.exe" },
                ShortcutNames = new[] { "musicbee" },
                UwpPrefixes = new string[0], UwpEntryPoint = "",
                WebUrl = "",
                Keywords = new[] { "musicbee" }
            },
            new PlayerCatalogSpec
            {
                Id = "wmp", Name = "Медиаплеер Windows",
                ExeCandidates = new[] { @"%LOCALAPPDATA%\Microsoft\WindowsApps\Microsoft.Media.Player.exe" },
                ShortcutNames = new[] { "медиаплеер", "media player" },
                UwpPrefixes = new[] { "Microsoft.ZuneMusic_" }, UwpEntryPoint = "Microsoft.ZuneMusic",
                WebUrl = "",
                Keywords = new[] { "zunemusic", "music.ui", "microsoft.media.player", "wmplayer" }
            }
        };

        public static void RememberFromActiveSession(IslandConfigData cfg, MediaSessionSnapshot snap)
        {
            if (cfg == null || snap == null || string.IsNullOrEmpty(snap.AppId) || snap.NativeSession == null) return;
            if (snap.IsVideoPlayback || !snap.IsDedicatedPlayer) return;

            string appLow = (snap.AppId + " " + snap.DisplayAppName).ToLowerInvariant();
            string matchedId = "";
            string matchedName = snap.DisplayAppName;
            foreach (var spec in Catalog)
            {
                foreach (string kw in spec.Keywords)
                {
                    if (appLow.Contains(kw))
                    {
                        matchedId = spec.Id;
                        matchedName = spec.Name;
                        break;
                    }
                }
                if (!string.IsNullOrEmpty(matchedId)) break;
            }
            if (string.IsNullOrEmpty(matchedId)) matchedId = snap.AppId;

            string exe = snap.ExecutablePath ?? "";
            if (string.IsNullOrEmpty(exe))
            {
                try
                {
                    string stem = snap.AppId;
                    if (stem.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) stem = stem.Substring(0, stem.Length - 4);
                    if (!stem.Contains("!"))
                    {
                        Process[] ps = Process.GetProcessesByName(stem);
                        try
                        {
                            if (ps.Length == 0 && matchedId == "yandex_music")
                            {
                                MultiPlayerMediaController.DisposeProcessArray(ps);
                                ps = Process.GetProcessesByName("Яндекс Музыка");
                                if (ps.Length == 0)
                                {
                                    MultiPlayerMediaController.DisposeProcessArray(ps);
                                    ps = Process.GetProcessesByName("YandexMusic");
                                }
                            }
                            if (ps.Length > 0)
                            {
                                string pName;
                                string qExe = SystemSensors.TryQueryProcessPathFast((uint)ps[0].Id, out pName);
                                if (!string.IsNullOrEmpty(qExe)) exe = qExe;
                            }
                        }
                        finally { MultiPlayerMediaController.DisposeProcessArray(ps); }
                    }
                }
                catch { }
            }

            if (IsProtectedWindowsAppsExe(exe)) exe = "";
            bool needClearBadPath = cfg != null && IsProtectedWindowsAppsExe(cfg.last_used_music_player_path);
            bool changed = !string.Equals(cfg.last_used_music_player_id, matchedId, StringComparison.OrdinalIgnoreCase) ||
                           needClearBadPath ||
                           (!string.IsNullOrEmpty(exe) && !string.Equals(cfg.last_used_music_player_path, exe, StringComparison.OrdinalIgnoreCase));
            if (changed)
            {
                cfg.last_used_music_player_id = matchedId;
                cfg.last_used_music_player_name = matchedName;
                if (needClearBadPath) cfg.last_used_music_player_path = "";
                if (!string.IsNullOrEmpty(exe)) cfg.last_used_music_player_path = exe;
                ConfigManager.Save(cfg);
            }
        }

        private static Dictionary<string, string> ScanStartMenuShortcuts()
        {
            var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string[] roots = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            };
            foreach (string root in roots)
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                try
                {
                    foreach (string f in Directory.GetFiles(root, "*.lnk", SearchOption.TopDirectoryOnly))
                        RegisterShortcutCandidate(found, f);
                    foreach (string sub in Directory.GetDirectories(root))
                    {
                        try
                        {
                            foreach (string f in Directory.GetFiles(sub, "*.lnk", SearchOption.TopDirectoryOnly))
                                RegisterShortcutCandidate(found, f);
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return found;
        }

        private static void RegisterShortcutCandidate(Dictionary<string, string> map, string lnkPath)
        {
            string nm = (Path.GetFileNameWithoutExtension(lnkPath) ?? "").ToLowerInvariant();
            if (nm.Contains("uninstall") || nm.Contains("удалить") || nm.Contains("деинстал")) return;
            foreach (var spec in Catalog)
            {
                if (map.ContainsKey(spec.Id)) continue;
                foreach (string sn in spec.ShortcutNames)
                {
                    if (nm.Equals(sn, StringComparison.OrdinalIgnoreCase) || nm.Contains(sn))
                    {
                        map[spec.Id] = lnkPath;
                        break;
                    }
                }
            }
        }

        private static Dictionary<string, string> ScanRegistryPlayers()
        {
            var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string[] uninstPaths = new string[]
            {
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
            };
            RegistryKey[] hives = new RegistryKey[] { Registry.CurrentUser, Registry.LocalMachine, Registry.LocalMachine };
            for (int r = 0; r < uninstPaths.Length; r++)
            {
                try
                {
                    using (RegistryKey baseKey = hives[r].OpenSubKey(uninstPaths[r], false))
                    {
                        if (baseKey == null) continue;
                        foreach (string subName in baseKey.GetSubKeyNames())
                        {
                            try
                            {
                                using (RegistryKey sk = baseKey.OpenSubKey(subName, false))
                                {
                                    if (sk == null) continue;
                                    string disp = Convert.ToString(sk.GetValue("DisplayName") ?? "");
                                    if (string.IsNullOrEmpty(disp)) continue;
                                    string dLow = disp.ToLowerInvariant();
                                    foreach (var spec in Catalog)
                                    {
                                        if (found.ContainsKey(spec.Id)) continue;
                                        bool match = false;
                                        foreach (string sn in spec.ShortcutNames)
                                            if (dLow.Contains(sn)) { match = true; break; }
                                        if (!match) continue;

                                        string iconRaw = Convert.ToString(sk.GetValue("DisplayIcon") ?? "").Trim('"', ' ');
                                        int comma = iconRaw.IndexOf(',');
                                        if (comma > 0) iconRaw = iconRaw.Substring(0, comma).Trim('"', ' ');
                                        if (iconRaw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                                            iconRaw.IndexOf("uninst", StringComparison.OrdinalIgnoreCase) < 0 &&
                                            File.Exists(iconRaw))
                                        {
                                            found[spec.Id] = iconRaw;
                                            continue;
                                        }
                                        string loc = Convert.ToString(sk.GetValue("InstallLocation") ?? "").Trim('"', ' ');
                                        if (!string.IsNullOrEmpty(loc) && Directory.Exists(loc))
                                        {
                                            foreach (string exe in Directory.GetFiles(loc, "*.exe", SearchOption.TopDirectoryOnly))
                                            {
                                                string fn = Path.GetFileName(exe).ToLowerInvariant();
                                                if (!fn.Contains("unins") && !fn.Contains("update") && !fn.Contains("crash"))
                                                {
                                                    found[spec.Id] = exe;
                                                    break;
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            return found;
        }

        private static string TryFindUwpAppUri(string[] prefixes, string entryPoint)
        {
            if (prefixes == null || prefixes.Length == 0) return "";
            try
            {
                string pkgRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
                if (!Directory.Exists(pkgRoot)) return "";
                foreach (string dir in Directory.GetDirectories(pkgRoot))
                {
                    string folder = Path.GetFileName(dir) ?? "";
                    foreach (string pref in prefixes)
                    {
                        if (folder.StartsWith(pref, StringComparison.OrdinalIgnoreCase))
                        {
                            // Convert PackageFamilyName folder (Name_8wekyb3d8bbwe) to shell:AppsFolder URI
                            return @"shell:AppsFolder\" + folder + "!" + (string.IsNullOrEmpty(entryPoint) ? "App" : entryPoint);
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        public static List<DiscoveredMusicPlayer> DiscoverPlayers(IslandConfigData cfg, bool forceRefresh = false)
        {
            int now = Environment.TickCount;
            lock (_discLock)
            {
                if (!forceRefresh && _cachedPlayers != null && unchecked(now - _lastScanTick) < 30000)
                    return OrderWithConfig(_cachedPlayers, cfg);
            }

            var localList = new List<DiscoveredMusicPlayer>();
            var webFallbacks = new List<DiscoveredMusicPlayer>();
            var shortcuts = ScanStartMenuShortcuts();
            var regExes = ScanRegistryPlayers();

            foreach (var spec in Catalog)
            {
                string target = "";
                string args = "";
                string iconSrc = "";

                // 1) Direct known paths
                foreach (string raw in spec.ExeCandidates)
                {
                    string exp = Environment.ExpandEnvironmentVariables(raw);
                    if (File.Exists(exp)) { target = exp; iconSrc = exp; break; }
                }
                // 2) Registry Uninstall / App Paths
                if (string.IsNullOrEmpty(target) && regExes.ContainsKey(spec.Id))
                {
                    target = regExes[spec.Id];
                    iconSrc = target;
                }
                // 3) Start Menu / Desktop / Browser PWA .lnk
                if (string.IsNullOrEmpty(target) && shortcuts.ContainsKey(spec.Id))
                {
                    target = shortcuts[spec.Id];
                    iconSrc = target;
                }
                // 4) UWP Store package
                if (string.IsNullOrEmpty(target))
                {
                    string uwpUri = TryFindUwpAppUri(spec.UwpPrefixes, spec.UwpEntryPoint);
                    if (!string.IsNullOrEmpty(uwpUri))
                    {
                        target = "explorer.exe";
                        args = uwpUri;
                    }
                }

                if (!string.IsNullOrEmpty(target))
                {
                    localList.Add(new DiscoveredMusicPlayer
                    {
                        Id = spec.Id,
                        DisplayName = spec.Name,
                        LaunchTarget = target,
                        LaunchArgs = args,
                        IconSourcePath = iconSrc,
                        IsWebFallback = false,
                        MatchKeywords = spec.Keywords
                    });
                }
                else if (!string.IsNullOrEmpty(spec.WebUrl))
                {
                    webFallbacks.Add(new DiscoveredMusicPlayer
                    {
                        Id = "web_" + spec.Id,
                        DisplayName = spec.Name + " (Веб)",
                        LaunchTarget = spec.WebUrl,
                        LaunchArgs = "",
                        IconSourcePath = "",
                        IsWebFallback = true,
                        MatchKeywords = spec.Keywords
                    });
                }
            }

            // Include custom last-used executable if it wasn't part of standard catalog
            if (cfg != null && !string.IsNullOrEmpty(cfg.last_used_music_player_path) && File.Exists(cfg.last_used_music_player_path))
            {
                bool already = false;
                foreach (var p in localList)
                    if (string.Equals(p.LaunchTarget, cfg.last_used_music_player_path, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(p.Id, cfg.last_used_music_player_id, StringComparison.OrdinalIgnoreCase))
                    { already = true; break; }
                if (!already)
                {
                    string nm = string.IsNullOrEmpty(cfg.last_used_music_player_name) ? Path.GetFileNameWithoutExtension(cfg.last_used_music_player_path) : cfg.last_used_music_player_name;
                    localList.Insert(0, new DiscoveredMusicPlayer
                    {
                        Id = string.IsNullOrEmpty(cfg.last_used_music_player_id) ? nm : cfg.last_used_music_player_id,
                        DisplayName = nm,
                        LaunchTarget = cfg.last_used_music_player_path,
                        IconSourcePath = cfg.last_used_music_player_path,
                        IsWebFallback = false,
                        MatchKeywords = new[] { nm.ToLowerInvariant() }
                    });
                }
            }

            var combined = new List<DiscoveredMusicPlayer>(localList.Count + webFallbacks.Count);
            combined.AddRange(localList);
            combined.AddRange(webFallbacks);

            lock (_discLock)
            {
                _cachedPlayers = combined;
                _lastScanTick = now;
            }
            return OrderWithConfig(combined, cfg);
        }

        private static List<DiscoveredMusicPlayer> OrderWithConfig(List<DiscoveredMusicPlayer> src, IslandConfigData cfg)
        {
            var res = new List<DiscoveredMusicPlayer>(src.Count);
            string lastId = cfg != null ? (cfg.last_used_music_player_id ?? "") : "";
            DiscoveredMusicPlayer topLast = null;
            foreach (var p in src)
            {
                bool isLast = !string.IsNullOrEmpty(lastId) && string.Equals(p.Id, lastId, StringComparison.OrdinalIgnoreCase);
                var copy = new DiscoveredMusicPlayer
                {
                    Id = p.Id, DisplayName = p.DisplayName, LaunchTarget = p.LaunchTarget,
                    LaunchArgs = p.LaunchArgs, IconSourcePath = p.IconSourcePath,
                    IsWebFallback = p.IsWebFallback, IsLastUsed = isLast, MatchKeywords = p.MatchKeywords
                };
                if (isLast && topLast == null) topLast = copy;
                else res.Add(copy);
            }
            if (topLast != null) res.Insert(0, topLast);
            return res;
        }

        public static DiscoveredMusicPlayer ResolveDefaultPlayer(IslandConfigData cfg)
        {
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.default_music_player_id)) return null;
            var all = DiscoverPlayers(cfg, false);
            foreach (var p in all)
                if (string.Equals(p.Id, cfg.default_music_player_id, StringComparison.OrdinalIgnoreCase))
                    return p;
            return null;
        }

        private static bool IsPlayerProcessRunning(DiscoveredMusicPlayer p, out IntPtr mainWinHwnd, out IntPtr renderHwnd)
        {
            mainWinHwnd = IntPtr.Zero;
            renderHwnd = IntPtr.Zero;
            if (p == null || p.IsWebFallback) return false;

            bool isYandex = p.Id.IndexOf("yandex", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isSpotify = p.Id.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0;
            string exeStem = "";
            if (!string.IsNullOrEmpty(p.LaunchTarget) && p.LaunchTarget.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                exeStem = Path.GetFileNameWithoutExtension(p.LaunchTarget);

            var probeSnap = new MediaSessionSnapshot
            {
                AppId = !string.IsNullOrEmpty(exeStem) ? exeStem : p.DisplayName,
                DisplayAppName = p.DisplayName
            };
            string wt;
            mainWinHwnd = MultiPlayerMediaController.FindPlayerWindowSafe(probeSnap, isSpotify, isYandex, out wt, out renderHwnd);
            if (mainWinHwnd != IntPtr.Zero) return true;

            mainWinHwnd = FindPlayerMainWindowByKeywords(p.MatchKeywords);
            if (mainWinHwnd != IntPtr.Zero)
            {
                renderHwnd = MultiPlayerMediaController.FindRenderWidgetChild(mainWinHwnd);
                return true;
            }

            try
            {
                if (!string.IsNullOrEmpty(exeStem) && !string.Equals(exeStem, "explorer", StringComparison.OrdinalIgnoreCase))
                {
                    Process[] byStem = Process.GetProcessesByName(exeStem);
                    try { if (byStem.Length > 0) return true; }
                    finally { MultiPlayerMediaController.DisposeProcessArray(byStem); }
                }
                if (p.MatchKeywords != null)
                {
                    Process[] allProcs = Process.GetProcesses();
                    try
                    {
                        for (int i = 0; i < allProcs.Length; i++)
                        {
                            string pn = "";
                            try { pn = (allProcs[i].ProcessName ?? "").ToLowerInvariant(); } catch { continue; }
                            if (string.IsNullOrEmpty(pn) || pn == "browser" || pn == "chrome" || pn == "msedge" || pn == "opera" || pn == "firefox") continue;
                            for (int k = 0; k < p.MatchKeywords.Length; k++)
                            {
                                string kw = p.MatchKeywords[k];
                                if (!string.IsNullOrEmpty(kw) && kw.Length >= 3 && pn.Contains(kw.ToLowerInvariant()))
                                    return true;
                            }
                        }
                    }
                    finally { MultiPlayerMediaController.DisposeProcessArray(allProcs); }
                }
            }
            catch { }
            return false;
        }

        public static DiscoveredMusicPlayer FindAlreadyRunningPlayer(IslandConfigData cfg, out IntPtr openWindowHwnd)
        {
            openWindowHwnd = IntPtr.Zero;
            var all = DiscoverPlayers(cfg, false);
            DiscoveredMusicPlayer defP = ResolveDefaultPlayer(cfg);

            // 1) Prefer configured default player if it currently has a visible or taskbar-minimized window
            if (defP != null && !defP.IsWebFallback)
            {
                IntPtr hw, rw;
                if (IsPlayerProcessRunning(defP, out hw, out rw) && hw != IntPtr.Zero &&
                    (NativeWin32.IsWindowVisible(hw) || NativeWin32.IsIconic(hw)))
                {
                    openWindowHwnd = hw;
                    return defP;
                }
            }

            // 2) Next prefer any local player that currently has a visible or taskbar-minimized window on the desktop
            foreach (var p in all)
            {
                if (p.IsWebFallback) continue;
                IntPtr hw, rw;
                if (IsPlayerProcessRunning(p, out hw, out rw) && hw != IntPtr.Zero &&
                    (NativeWin32.IsWindowVisible(hw) || NativeWin32.IsIconic(hw)))
                {
                    openWindowHwnd = hw;
                    return p;
                }
            }

            // 3) Next prefer running background/tray player process (openWindowHwnd stays Zero so tray single-instance wake is used!)
            if (defP != null && !defP.IsWebFallback)
            {
                IntPtr hw, rw;
                if (IsPlayerProcessRunning(defP, out hw, out rw))
                    return defP;
            }
            foreach (var p in all)
            {
                if (p.IsWebFallback) continue;
                IntPtr hw, rw;
                if (IsPlayerProcessRunning(p, out hw, out rw))
                    return p;
            }
            return null;
        }

        private static IntPtr FindPlayerMainWindowByKeywords(string[] keywords)
        {
            if (keywords == null || keywords.Length == 0) return IntPtr.Zero;
            IntPtr found = IntPtr.Zero;
            int bestArea = 0;
            try
            {
                NativeWin32.EnumWindows((hWnd, lParam) =>
                {
                    if (!NativeWin32.IsWindowVisible(hWnd) && !NativeWin32.IsIconic(hWnd)) return true;
                    var sbCls = new StringBuilder(128);
                    NativeWin32.GetClassName(hWnd, sbCls, 128);
                    string cls = sbCls.ToString();
                    if (cls == "Chrome_WidgetWin_0" || cls == "IME" || cls == "MSCTFIME UI") return true;

                    uint pid;
                    NativeWin32.GetWindowThreadProcessId(hWnd, out pid);
                    if (pid == 0) return true;
                    string pName;
                    SystemSensors.TryQueryProcessPathFast(pid, out pName);
                    if (string.IsNullOrEmpty(pName)) return true;
                    if (pName.Equals("DynamicIslandWin", StringComparison.OrdinalIgnoreCase)) return true;

                    var sbTitle = new StringBuilder(256);
                    NativeWin32.GetWindowText(hWnd, sbTitle, 256);
                    string comb = (pName + " " + sbTitle.ToString()).ToLowerInvariant();

                    bool matched = false;
                    foreach (string kw in keywords)
                        if (!string.IsNullOrEmpty(kw) && comb.Contains(kw.ToLowerInvariant())) { matched = true; break; }
                    if (!matched) return true;

                    NativeWin32.RECT rc;
                    int area = 100;
                    if (NativeWin32.GetWindowRect(hWnd, out rc))
                        area = Math.Max(1, (rc.Right - rc.Left) * (rc.Bottom - rc.Top));
                    if (area > bestArea) { bestArea = area; found = hWnd; }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return found;
        }

        private static int _playerLaunchInFlight = 0;
        private static int _playerLaunchStartedTick = 0;
        public static volatile int LastPlayerLaunchTick = 0;

        public static bool IsProtectedWindowsAppsExe(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            return path.IndexOf(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   path.IndexOf("/WindowsApps/", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsChromiumOrElectronPlayer(DiscoveredMusicPlayer player)
        {
            if (player == null) return false;
            string combo = ((player.Id ?? "") + " " + (player.DisplayName ?? "") + " " + (player.LaunchTarget ?? "")).ToLowerInvariant();
            return combo.Contains("yandex") || combo.Contains("яндекс") || combo.Contains("spotify") ||
                   combo.Contains("vk") || combo.Contains("youtube") || combo.Contains("deezer") ||
                   combo.Contains("tidal") || combo.Contains("soundcloud") || combo.Contains("apple") ||
                   combo.Contains("chrome") || combo.Contains("edge") || combo.Contains("opera") || combo.Contains("brave");
        }

        private static bool TryEnterPlayerLaunchGuard()
        {
            int now = Environment.TickCount;
            if (Interlocked.CompareExchange(ref _playerLaunchInFlight, 1, 0) == 0)
            {
                _playerLaunchStartedTick = now;
                return true;
            }
            if (unchecked(now - _playerLaunchStartedTick) > 14000)
            {
                _playerLaunchStartedTick = now;
                return true;
            }
            return false;
        }

        private static void ExitPlayerLaunchGuard()
        {
            Interlocked.Exchange(ref _playerLaunchInFlight, 0);
        }

        private static void SendAppCommandPlayToWindow(IntPtr hwnd, string command)
        {
            if (hwnd == IntPtr.Zero || !NativeWin32.IsWindow(hwnd)) return;
            // Send ONE explicit non-toggling command to topHwnd only (avoiding double-toggle across parent+child!)
            int appCmd = command == "next" ? NativeWin32.APPCOMMAND_MEDIA_NEXTTRACK
                       : (command == "prev" ? NativeWin32.APPCOMMAND_MEDIA_PREVIOUSTRACK : NativeWin32.APPCOMMAND_MEDIA_PLAY);
            IntPtr lParam = new IntPtr(appCmd << 16);
            NativeWin32.PostMessage(hwnd, NativeWin32.WM_APPCOMMAND, hwnd, lParam);
        }

        private static void SendBackgroundSpaceKeyToWindow(IntPtr topHwnd, IntPtr renderHwnd)
        {
            if (topHwnd == IntPtr.Zero || !NativeWin32.IsWindow(topHwnd)) return;
            uint scanSpace = 0x39;
            IntPtr lDown = new IntPtr((int)((scanSpace << 16) | 1));
            IntPtr lUp = new IntPtr(unchecked((int)(0xC0000001u | (scanSpace << 16))));
            IntPtr target = (renderHwnd != IntPtr.Zero && NativeWin32.IsWindow(renderHwnd)) ? renderHwnd : topHwnd;
            NativeWin32.PostMessage(target, NativeWin32.WM_KEYDOWN, new IntPtr(0x20 /* VK_SPACE */), lDown);
            Thread.Sleep(20);
            NativeWin32.PostMessage(target, NativeWin32.WM_KEYUP, new IntPtr(0x20 /* VK_SPACE */), lUp);
        }

        private static bool TryMatchAndTriggerSmtcSession(DiscoveredMusicPlayer player, string command, out int totalSessionsCount)
        {
            totalSessionsCount = 0;
            MediaSessionSnapshot activeSnap;
            int activeIdx;
            var sessions = MultiPlayerMediaController.QueryAllPlayers(true, out activeSnap, out activeIdx);
            totalSessionsCount = sessions.Count;
            if (sessions.Count == 0) return false;

            MediaSessionSnapshot matchedSnap = null;
            foreach (var s in sessions)
            {
                string comb = (s.AppId + " " + s.DisplayAppName + " " + s.Title).ToLowerInvariant();
                if (player.MatchKeywords != null)
                {
                    foreach (string kw in player.MatchKeywords)
                        if (!string.IsNullOrEmpty(kw) && comb.Contains(kw.ToLowerInvariant()))
                        { matchedSnap = s; break; }
                }
                if (matchedSnap != null) break;
            }
            if (matchedSnap == null && sessions.Count == 1)
                matchedSnap = sessions[0];

            if (matchedSnap == null || matchedSnap.NativeSession == null) return false;

            MultiPlayerMediaController.SelectPlayerByAppId(matchedSnap.AppId);
            var nativeSes = (GlobalSystemMediaTransportControlsSession)matchedSnap.NativeSession;
            if (command == "prev")
            {
                try { MultiPlayerMediaController.WaitWinRt(nativeSes.TrySkipPreviousAsync(), 750); } catch { }
            }
            if (!matchedSnap.IsPlaying)
            {
                bool playAccepted = false;
                try { playAccepted = MultiPlayerMediaController.WaitWinRt(nativeSes.TryPlayAsync(), 900); } catch { }

                bool nowPlaying = false;
                for (int w = 0; w < 4; w++)
                {
                    var pbCheck = nativeSes.GetPlaybackInfo();
                    if (pbCheck != null && pbCheck.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                    {
                        nowPlaying = true;
                        break;
                    }
                    Thread.Sleep(220);
                }
                if (!nowPlaying && !playAccepted)
                {
                    try { MultiPlayerMediaController.WaitWinRt(nativeSes.TryTogglePlayPauseAsync(), 800); } catch { }
                    Thread.Sleep(240);
                }
            }
            if (command == "next")
            {
                try { MultiPlayerMediaController.WaitWinRt(nativeSes.TrySkipNextAsync(), 750); } catch { }
            }
            var pbFinal = nativeSes.GetPlaybackInfo();
            return pbFinal != null && pbFinal.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        }

        private static string BuildMinimizedLaunchArgs(DiscoveredMusicPlayer player)
        {
            string baseArgs = (player != null && player.LaunchArgs != null) ? player.LaunchArgs.Trim() : "";
            if (player == null || player.IsWebFallback) return baseArgs;
            string id = (player.Id ?? "").ToLowerInvariant();
            string target = (player.LaunchTarget ?? "").ToLowerInvariant();
            if (target.StartsWith("shell:", StringComparison.Ordinal) || target.Contains("://"))
                return baseArgs;

            // Only pass safe native startup flags for classic players; never force flags that break Electron GPU/renderer init
            if (id.Contains("aimp") || target.EndsWith("aimp.exe", StringComparison.Ordinal))
            {
                if (baseArgs.IndexOf("/MINIMIZED", StringComparison.OrdinalIgnoreCase) < 0)
                    return string.IsNullOrEmpty(baseArgs) ? "/MINIMIZED" : (baseArgs + " /MINIMIZED");
            }
            else if (id.Contains("vlc") || target.EndsWith("vlc.exe", StringComparison.Ordinal))
            {
                if (baseArgs.IndexOf("--qt-start-minimized", StringComparison.OrdinalIgnoreCase) < 0)
                    return string.IsNullOrEmpty(baseArgs) ? "--qt-start-minimized" : (baseArgs + " --qt-start-minimized");
            }
            return baseArgs;
        }

        private static void EnforceMinimizedNoFocus(IntPtr playerHwnd, IntPtr savedForegroundHwnd)
        {
            if (playerHwnd == IntPtr.Zero || !NativeWin32.IsWindow(playerHwnd)) return;
            try
            {
                if (!NativeWin32.IsIconic(playerHwnd))
                    NativeWin32.ShowWindowAsync(playerHwnd, NativeWin32.SW_SHOWMINNOACTIVE);

                IntPtr curFg = NativeWin32.GetForegroundWindow();
                uint fgPid = 0, plPid = 0;
                if (curFg != IntPtr.Zero) NativeWin32.GetWindowThreadProcessId(curFg, out fgPid);
                NativeWin32.GetWindowThreadProcessId(playerHwnd, out plPid);

                if ((curFg == playerHwnd || (fgPid != 0 && fgPid == plPid)) &&
                    savedForegroundHwnd != IntPtr.Zero &&
                    savedForegroundHwnd != playerHwnd &&
                    NativeWin32.IsWindow(savedForegroundHwnd))
                {
                    NativeWin32.SetForegroundWindow(savedForegroundHwnd);
                }
            }
            catch { }
        }

        private static bool StartDiscoveredPlayerProcess(DiscoveredMusicPlayer player, bool minimized, string diagMode, out Process startedProcess)
        {
            startedProcess = null;
            if (player == null || string.IsNullOrWhiteSpace(player.LaunchTarget))
            {
                PlayerFavoriteEngine.LogPlayerOpen("StartPlayer ERROR: empty LaunchTarget (" + diagMode + ")");
                return false;
            }

            string fileName = player.LaunchTarget.Trim();
            if (IsProtectedWindowsAppsExe(fileName))
            {
                var fresh = DiscoverPlayers(null, false);
                for (int i = 0; i < fresh.Count; i++)
                {
                    if (string.Equals(fresh[i].Id, player.Id, StringComparison.OrdinalIgnoreCase) &&
                        !IsProtectedWindowsAppsExe(fresh[i].LaunchTarget))
                    {
                        fileName = fresh[i].LaunchTarget.Trim();
                        break;
                    }
                }
                if (IsProtectedWindowsAppsExe(fileName))
                {
                    PlayerFavoriteEngine.LogPlayerOpen("StartPlayer ERROR: protected WindowsApps path cannot be launched directly: " + fileName);
                    return false;
                }
            }

            // NEVER pass ProcessWindowStyle.Minimized to Electron/Chromium apps at boot — it breaks GPU/swapchain init and causes black screen!
            bool allowNativeMinFlag = minimized && !player.IsWebFallback && !IsChromiumOrElectronPlayer(player);
            // Safe Chromium occlusion flag prevents DOM freeze behind windows without breaking GPU init (WindowStyle stays Normal!)
            string args = allowNativeMinFlag ? BuildMinimizedLaunchArgs(player) : (player.LaunchArgs ?? "").Trim();
            if (!player.IsWebFallback && IsChromiumOrElectronPlayer(player) &&
                !fileName.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) &&
                fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                args.IndexOf("CalculateNativeWinOcclusion", StringComparison.OrdinalIgnoreCase) < 0)
            {
                const string safeOccFlag = "--disable-features=CalculateNativeWinOcclusion";
                args = string.IsNullOrEmpty(args) ? safeOccFlag : (args + " " + safeOccFlag);
            }
            if (fileName.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                args = fileName;
                fileName = "explorer.exe";
            }

            string workDir = "";
            try
            {
                if (!player.IsWebFallback && !fileName.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(fileName) && fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    workDir = Path.GetDirectoryName(fileName) ?? "";
                }
            }
            catch { }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = args,
                    UseShellExecute = true,
                    WindowStyle = allowNativeMinFlag ? ProcessWindowStyle.Minimized : ProcessWindowStyle.Normal
                };
                if (!string.IsNullOrEmpty(workDir) && Directory.Exists(workDir))
                    psi.WorkingDirectory = workDir;

                LastPlayerLaunchTick = Environment.TickCount;
                startedProcess = Process.Start(psi);
                PlayerFavoriteEngine.LogPlayerOpen(string.Format(
                    "StartPlayer OK: mode={0} id='{1}' name='{2}' file='{3}' args='{4}' workDir='{5}' winStyle={6}",
                    diagMode, player.Id, player.DisplayName, fileName, args, workDir, psi.WindowStyle));
                return true;
            }
            catch (Exception ex)
            {
                PlayerFavoriteEngine.LogPlayerOpen(string.Format(
                    "StartPlayer ERROR: mode={0} id='{1}' name='{2}' file='{3}' args='{4}' err='{5}'",
                    diagMode, player.Id, player.DisplayName, fileName, args, ex.Message));
                return false;
            }
        }

        private static bool StartDiscoveredPlayerProcess(DiscoveredMusicPlayer player, bool minimized, string diagMode)
        {
            Process proc;
            bool ok = StartDiscoveredPlayerProcess(player, minimized, diagMode, out proc);
            if (proc != null) { try { proc.Dispose(); } catch { } }
            return ok;
        }

        private static void SaveLastUsedPlayerConfig(DiscoveredMusicPlayer player, IslandConfigData cfg)
        {
            if (cfg == null || player == null) return;
            cfg.last_used_music_player_id = player.Id;
            cfg.last_used_music_player_name = player.DisplayName;
            if (!player.IsWebFallback && !string.IsNullOrEmpty(player.LaunchTarget) &&
                !IsProtectedWindowsAppsExe(player.LaunchTarget) &&
                File.Exists(player.LaunchTarget) && player.LaunchTarget.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                cfg.last_used_music_player_path = player.LaunchTarget;
            }
            else if (IsProtectedWindowsAppsExe(cfg.last_used_music_player_path))
            {
                cfg.last_used_music_player_path = "";
            }
            ConfigManager.Save(cfg);
        }

        public static void BringRunningPlayerToFrontAsync(DiscoveredMusicPlayer player, IntPtr knownWindowHwnd)
        {
            if (player == null) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    IntPtr targetHwnd = knownWindowHwnd;
                    IntPtr renderHwnd;
                    if (targetHwnd == IntPtr.Zero || !NativeWin32.IsWindow(targetHwnd))
                        IsPlayerProcessRunning(player, out targetHwnd, out renderHwnd);

                    if (targetHwnd != IntPtr.Zero && NativeWin32.IsWindow(targetHwnd) &&
                        (NativeWin32.IsWindowVisible(targetHwnd) || NativeWin32.IsIconic(targetHwnd)))
                    {
                        bool wasIconic = NativeWin32.IsIconic(targetHwnd);
                        bool fgOk = NativeWin32.ForceForegroundWindow(targetHwnd);
                        PlayerFavoriteEngine.LogPlayerOpen(string.Format(
                            "BringToFront: id='{0}' mode=VisibleOrIconicHwnd hwnd=0x{1:X} wasIconic={2} fgOk={3}",
                            player.Id, targetHwnd.ToInt64(), wasIconic, fgOk));
                        if (fgOk) return;
                    }

                    if (StartDiscoveredPlayerProcess(player, false, "TrayRestoreOpen"))
                    {
                        int waitStart = Environment.TickCount;
                        while (unchecked(Environment.TickCount - waitStart) < 2800)
                        {
                            Thread.Sleep(180);
                            IntPtr wh, wr;
                            if (IsPlayerProcessRunning(player, out wh, out wr) && wh != IntPtr.Zero &&
                                (NativeWin32.IsWindowVisible(wh) || NativeWin32.IsIconic(wh)))
                            {
                                if (NativeWin32.GetForegroundWindow() != wh || NativeWin32.IsIconic(wh))
                                    NativeWin32.ForceForegroundWindow(wh);
                                return;
                            }
                        }
                    }
                    else if (targetHwnd != IntPtr.Zero && NativeWin32.IsWindow(targetHwnd) && !IsChromiumOrElectronPlayer(player))
                    {
                        NativeWin32.ForceForegroundWindow(targetHwnd);
                    }
                }
                catch (Exception ex)
                {
                    PlayerFavoriteEngine.LogPlayerOpen("BringToFront EXCEPTION: " + ex.Message);
                }
            });
        }

        public static void LaunchOrOpenPlayerNormalAsync(DiscoveredMusicPlayer player, IslandConfigData cfg, Action onReadyWake)
        {
            if (player == null || string.IsNullOrEmpty(player.LaunchTarget)) return;
            SaveLastUsedPlayerConfig(player, cfg);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                if (!TryEnterPlayerLaunchGuard())
                {
                    PlayerFavoriteEngine.LogPlayerOpen("LaunchNormal skipped: launch already in flight for '" + player.DisplayName + "'");
                    return;
                }
                Process startedProc = null;
                try
                {
                    if (!StartDiscoveredPlayerProcess(player, false, "OpenNormalWindow", out startedProc))
                        return;

                    if (startedProc != null)
                    {
                        try { startedProc.WaitForInputIdle(3500); } catch { }
                    }

                    if (!player.IsWebFallback)
                    {
                        int watchStart = Environment.TickCount;
                        while (unchecked(Environment.TickCount - watchStart) < 6000)
                        {
                            Thread.Sleep(250);
                            try
                            {
                                IntPtr wh, wr;
                                if (IsPlayerProcessRunning(player, out wh, out wr) && wh != IntPtr.Zero &&
                                    (NativeWin32.IsWindowVisible(wh) || NativeWin32.IsIconic(wh)) &&
                                    PlayerFavoriteEngine.IsWindowResponsivePublic(wh))
                                {
                                    Thread.Sleep(400);
                                    if (NativeWin32.IsIconic(wh) || NativeWin32.GetForegroundWindow() != wh)
                                        NativeWin32.ForceForegroundWindow(wh);
                                    break;
                                }
                            }
                            catch { }
                        }
                    }
                    if (onReadyWake != null) onReadyWake();
                }
                finally
                {
                    if (startedProc != null) { try { startedProc.Dispose(); } catch { } }
                    ExitPlayerLaunchGuard();
                }
            });
        }

        public static void LaunchPlayerMinimizedOnlyAsync(DiscoveredMusicPlayer player, IslandConfigData cfg, Action onReadyWake)
        {
            if (player == null || string.IsNullOrEmpty(player.LaunchTarget)) return;
            IntPtr savedForegroundHwnd = NativeWin32.GetForegroundWindow();
            SaveLastUsedPlayerConfig(player, cfg);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                if (!TryEnterPlayerLaunchGuard()) return;
                Process startedProc = null;
                try
                {
                    bool launchMinimized = !player.IsWebFallback;
                    if (!StartDiscoveredPlayerProcess(player, launchMinimized, "LaunchMinimizedBg", out startedProc))
                        return;

                    if (startedProc != null)
                    {
                        try { startedProc.WaitForInputIdle(3500); } catch { }
                    }

                    if (launchMinimized)
                    {
                        int watchStart = Environment.TickCount;
                        while (unchecked(Environment.TickCount - watchStart) < 8000)
                        {
                            Thread.Sleep(300);
                            try
                            {
                                IntPtr wh, wr;
                                if (IsPlayerProcessRunning(player, out wh, out wr) && wh != IntPtr.Zero &&
                                    NativeWin32.IsWindowVisible(wh) && PlayerFavoriteEngine.IsWindowResponsivePublic(wh))
                                {
                                    Thread.Sleep(1100);
                                    EnforceMinimizedNoFocus(wh, savedForegroundHwnd);
                                    break;
                                }
                            }
                            catch { }
                        }
                    }
                    if (onReadyWake != null) onReadyWake();
                }
                finally
                {
                    if (startedProc != null) { try { startedProc.Dispose(); } catch { } }
                    ExitPlayerLaunchGuard();
                }
            });
        }

        public static void LaunchPlayerAndAutoPlayAsync(DiscoveredMusicPlayer player, IslandConfigData cfg, CoreAudioBridge audio, string command, Action onReadyWake)
        {
            if (player == null || string.IsNullOrEmpty(player.LaunchTarget)) return;
            IntPtr savedForegroundHwnd = NativeWin32.GetForegroundWindow();
            SaveLastUsedPlayerConfig(player, cfg);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                if (!TryEnterPlayerLaunchGuard())
                {
                    PlayerFavoriteEngine.LogPlayerOpen("AutoPlay skipped: launch already in flight for '" + player.DisplayName + "'");
                    return;
                }

                Process startedProc = null;
                try
                {
                    IntPtr existingWin = IntPtr.Zero;
                    IntPtr existingRender = IntPtr.Zero;
                    bool hadWindowAlready = !player.IsWebFallback && IsPlayerProcessRunning(player, out existingWin, out existingRender) && existingWin != IntPtr.Zero;

                    int initialSesCount;
                    if (TryMatchAndTriggerSmtcSession(player, command, out initialSesCount))
                    {
                        if (onReadyWake != null) onReadyWake();
                        return;
                    }

                    if (hadWindowAlready)
                    {
                        SendAppCommandPlayToWindow(existingWin, command);
                        Thread.Sleep(550);
                        int scAfterAppCmd;
                        if (TryMatchAndTriggerSmtcSession(player, command, out scAfterAppCmd) ||
                            (audio != null && audio.IsAnyAudioSessionActiveForKeywords(player.MatchKeywords)))
                        {
                            if (onReadyWake != null) onReadyWake();
                            return;
                        }

                        if (PlayerFavoriteEngine.IsWindowResponsivePublic(existingWin))
                        {
                            string uiaDbg;
                            bool uiaInvoked = PlayerFavoriteEngine.TryInvokeTransportInPlayerWindow(existingWin, existingRender, command, out uiaDbg);
                            if (uiaInvoked)
                            {
                                for (int w = 0; w < 5; w++)
                                {
                                    Thread.Sleep(260);
                                    int sc;
                                    if (TryMatchAndTriggerSmtcSession(player, command, out sc) ||
                                        (audio != null && audio.IsAnyAudioSessionActiveForKeywords(player.MatchKeywords)))
                                    {
                                        if (onReadyWake != null) onReadyWake();
                                        return;
                                    }
                                }
                            }
                        }

                        if (command == "play")
                        {
                            SendBackgroundSpaceKeyToWindow(existingWin, existingRender);
                            Thread.Sleep(350);
                            int scAfterSpace;
                            if (TryMatchAndTriggerSmtcSession(player, command, out scAfterSpace) ||
                                (audio != null && audio.IsAnyAudioSessionActiveForKeywords(player.MatchKeywords)))
                            {
                                if (onReadyWake != null) onReadyWake();
                                return;
                            }
                            if (scAfterSpace == 0)
                            {
                                NativeWin32.SendMediaKey(NativeWin32.VK_MEDIA_PLAY_PAUSE);
                                Thread.Sleep(280);
                            }
                        }
                        if (onReadyWake != null) onReadyWake();
                        return;
                    }

                    // Launch NORMALLY (WindowStyle=Normal, UseShellExecute=true, proper WorkingDirectory) so Electron initializes
                    // its GPU process, swapchain, and React UI cleanly without black screen or "Not Responding"!
                    bool wantDeferredMinimize = !player.IsWebFallback;
                    if (!StartDiscoveredPlayerProcess(player, false, "AutoPlayClean:" + command, out startedProc))
                        return;

                    if (startedProc != null)
                    {
                        try { startedProc.WaitForInputIdle(3500); } catch { }
                    }

                    int startTick = Environment.TickCount;
                    int windowReadyTick = 0;
                    bool minimizedAfterInit = false;
                    bool appCmdSentOnce = false;
                    bool uiaTriedOnce = false;
                    bool spaceFallbackSent = false;

                    while (unchecked(Environment.TickCount - startTick) < 15000)
                    {
                        Thread.Sleep(350);
                        try
                        {
                            int sesCnt;
                            bool smtcStarted = TryMatchAndTriggerSmtcSession(player, command, out sesCnt);
                            if (smtcStarted)
                            {
                                if (wantDeferredMinimize && !minimizedAfterInit)
                                {
                                    Thread.Sleep(450);
                                    IntPtr fh, fr;
                                    if (IsPlayerProcessRunning(player, out fh, out fr) && fh != IntPtr.Zero && PlayerFavoriteEngine.IsWindowResponsivePublic(fh))
                                    {
                                        EnforceMinimizedNoFocus(fh, savedForegroundHwnd);
                                        minimizedAfterInit = true;
                                    }
                                }
                                if (onReadyWake != null) onReadyWake();
                                return;
                            }

                            if (!player.IsWebFallback)
                            {
                                if (audio != null && audio.IsAnyAudioSessionActiveForKeywords(player.MatchKeywords))
                                {
                                    if (wantDeferredMinimize && !minimizedAfterInit)
                                    {
                                        Thread.Sleep(450);
                                        IntPtr fh, fr;
                                        if (IsPlayerProcessRunning(player, out fh, out fr) && fh != IntPtr.Zero && PlayerFavoriteEngine.IsWindowResponsivePublic(fh))
                                        {
                                            EnforceMinimizedNoFocus(fh, savedForegroundHwnd);
                                            minimizedAfterInit = true;
                                        }
                                    }
                                    if (onReadyWake != null) onReadyWake();
                                    return;
                                }

                                IntPtr pHwnd, rHwnd;
                                if (IsPlayerProcessRunning(player, out pHwnd, out rHwnd) && pHwnd != IntPtr.Zero &&
                                    PlayerFavoriteEngine.IsWindowResponsivePublic(pHwnd))
                                {
                                    if (windowReadyTick == 0)
                                        windowReadyTick = Environment.TickCount;

                                    int readyMs = unchecked(Environment.TickCount - windowReadyTick);

                                    if (!appCmdSentOnce && readyMs >= 2400)
                                    {
                                        appCmdSentOnce = true;
                                        SendAppCommandPlayToWindow(pHwnd, command);
                                    }
                                    else if (appCmdSentOnce && !uiaTriedOnce && readyMs >= 4200)
                                    {
                                        uiaTriedOnce = true;
                                        string dbg1;
                                        PlayerFavoriteEngine.TryInvokeTransportInPlayerWindow(pHwnd, rHwnd, command, out dbg1);
                                    }
                                    else if (uiaTriedOnce && !spaceFallbackSent && readyMs >= 6000 && command == "play")
                                    {
                                        spaceFallbackSent = true;
                                        SendBackgroundSpaceKeyToWindow(pHwnd, rHwnd);
                                        if (sesCnt == 0)
                                            NativeWin32.SendMediaKey(NativeWin32.VK_MEDIA_PLAY_PAUSE);
                                    }

                                    if (wantDeferredMinimize && !minimizedAfterInit && readyMs >= 1600 && (appCmdSentOnce || sesCnt > 0))
                                    {
                                        EnforceMinimizedNoFocus(pHwnd, savedForegroundHwnd);
                                        minimizedAfterInit = true;
                                    }
                                }
                            }
                        }
                        catch { }
                    }

                    if (wantDeferredMinimize && !minimizedAfterInit)
                    {
                        IntPtr fh, fr;
                        if (IsPlayerProcessRunning(player, out fh, out fr) && fh != IntPtr.Zero && PlayerFavoriteEngine.IsWindowResponsivePublic(fh))
                            EnforceMinimizedNoFocus(fh, savedForegroundHwnd);
                    }
                    if (onReadyWake != null) onReadyWake();
                }
                finally
                {
                    if (startedProc != null) { try { startedProc.Dispose(); } catch { } }
                    ExitPlayerLaunchGuard();
                }
            });
        }
    }

    [ComImport, Guid("E22AD333-B25F-460C-83D0-0581107395C9")]
    internal class CUIAutomation8ComObject { }

    [ComImport, Guid("FF48DBA4-60EF-4201-AA87-54103EEF594E")]
    internal class CUIAutomationLegacyComObject { }

    [ComImport, Guid("618736E0-3C3D-11CF-810C-00AA00389B71"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    internal interface IAccessibleNative
    {
        [PreserveSig] int get_accParent([MarshalAs(UnmanagedType.IDispatch)] out object ppdispParent);
        [PreserveSig] int get_accChildCount(out int pcountChildren);
        [PreserveSig] int get_accChild([MarshalAs(UnmanagedType.Struct)] object varChild, [MarshalAs(UnmanagedType.IDispatch)] out object ppdispChild);
        [PreserveSig] int get_accName([MarshalAs(UnmanagedType.Struct)] object varChild, [MarshalAs(UnmanagedType.BStr)] out string pszName);
        [PreserveSig] int get_accValue([MarshalAs(UnmanagedType.Struct)] object varChild, [MarshalAs(UnmanagedType.BStr)] out string pszValue);
        [PreserveSig] int get_accDescription([MarshalAs(UnmanagedType.Struct)] object varChild, [MarshalAs(UnmanagedType.BStr)] out string pszDescription);
        [PreserveSig] int get_accRole([MarshalAs(UnmanagedType.Struct)] object varChild, [MarshalAs(UnmanagedType.Struct)] out object pvarRole);
        [PreserveSig] int get_accState([MarshalAs(UnmanagedType.Struct)] object varChild, [MarshalAs(UnmanagedType.Struct)] out object pvarState);
        [PreserveSig] int get_accHelp([MarshalAs(UnmanagedType.Struct)] object varChild, [MarshalAs(UnmanagedType.BStr)] out string pszHelp);
        [PreserveSig] int get_accHelpTopic([MarshalAs(UnmanagedType.BStr)] out string pszHelpFile, [MarshalAs(UnmanagedType.Struct)] object varChild, out int pidTopic);
        [PreserveSig] int get_accKeyboardShortcut([MarshalAs(UnmanagedType.Struct)] object varChild, [MarshalAs(UnmanagedType.BStr)] out string pszKeyboardShortcut);
        [PreserveSig] int get_accFocus([MarshalAs(UnmanagedType.Struct)] out object pvarChild);
        [PreserveSig] int get_accSelection([MarshalAs(UnmanagedType.Struct)] out object pvarChildren);
        [PreserveSig] int get_accDefaultAction([MarshalAs(UnmanagedType.Struct)] object varChild, [MarshalAs(UnmanagedType.BStr)] out string pszDefaultAction);
        [PreserveSig] int accSelect(int flagsSelect, [MarshalAs(UnmanagedType.Struct)] object varChild);
        [PreserveSig] int accLocation(out int pxLeft, out int pyTop, out int pcxWidth, out int pcyHeight, [MarshalAs(UnmanagedType.Struct)] object varChild);
        [PreserveSig] int accNavigate(int navDir, [MarshalAs(UnmanagedType.Struct)] object varStart, [MarshalAs(UnmanagedType.Struct)] out object pvarEndUpAt);
        [PreserveSig] int accHitTest(int xLeft, int yTop, [MarshalAs(UnmanagedType.Struct)] out object pvarChild);
        [PreserveSig] int accDoDefaultAction([MarshalAs(UnmanagedType.Struct)] object varChild);
        [PreserveSig] int put_accName([MarshalAs(UnmanagedType.Struct)] object varChild, [MarshalAs(UnmanagedType.BStr)] string szName);
        [PreserveSig] int put_accValue([MarshalAs(UnmanagedType.Struct)] object varChild, [MarshalAs(UnmanagedType.BStr)] string szValue);
    }

    [ComImport, Guid("B70D9F59-3B5A-4DBA-AB9E-22012F607DF5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAccessibleAction
    {
        [PreserveSig] int nActions(out int nActions);
        [PreserveSig] int doAction(int actionIndex);
        [PreserveSig] int get_description(int actionIndex, [MarshalAs(UnmanagedType.BStr)] out string description);
        void _Slot6_keyBinding();
        [PreserveSig] int get_name(int actionIndex, [MarshalAs(UnmanagedType.BStr)] out string name);
    }

    [ComImport, Guid("E280AC06-EA73-45EB-B8D6-FC51EDEFEEB6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IUIAutomationLegacyIAccessiblePattern
    {
        void _Slot3_Select();
        [PreserveSig] int DoDefaultAction();
        void _Slot5_SetValue();
        [PreserveSig] int get_CurrentChildId(out int pRetVal);
        [PreserveSig] int get_CurrentName([MarshalAs(UnmanagedType.BStr)] out string pszName);
        [PreserveSig] int get_CurrentValue([MarshalAs(UnmanagedType.BStr)] out string pszValue);
        [PreserveSig] int get_CurrentDescription([MarshalAs(UnmanagedType.BStr)] out string pszDescription);
        [PreserveSig] int get_CurrentRole(out uint pdwRole);
        [PreserveSig] int get_CurrentState(out uint pdwState);
        [PreserveSig] int get_CurrentHelp([MarshalAs(UnmanagedType.BStr)] out string pszHelp);
        [PreserveSig] int get_CurrentKeyboardShortcut([MarshalAs(UnmanagedType.BStr)] out string pszKeyboardShortcut);
        void _Slot14_GetCurrentSelection();
        [PreserveSig] int get_CurrentDefaultAction([MarshalAs(UnmanagedType.BStr)] out string pszDefaultAction);
    }

    [ComImport, Guid("4042C624-389C-4AFC-A630-9DF854A541FC"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IUIAutomationTreeWalker
    {
        [PreserveSig] int GetParentElement(IUIAutomationElement element, out IUIAutomationElement parent);
    }

    [ComImport, Guid("352FFBA8-0973-437C-A61F-F64CAFD81DF9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IUIAutomationCondition { }

    [ComImport, Guid("14314595-B4BC-4055-95F2-58F2E42C9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IUIAutomationElementArray
    {
        [PreserveSig] int get_Length(out int length);
        [PreserveSig] int GetElement(int index, out IUIAutomationElement element);
    }

    [ComImport, Guid("94CF8058-9B8D-4AB9-8BFD-4CD0A33C8C70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IUIAutomationTogglePattern
    {
        [PreserveSig] int Toggle();
        [PreserveSig] int get_CurrentToggleState(out int retVal); // 0=Off, 1=On, 2=Indeterminate
        [PreserveSig] int get_CachedToggleState(out int retVal);
    }

    [ComImport, Guid("FB377FBE-8EA6-46D5-9C73-6499642D3059"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IUIAutomationInvokePattern
    {
        [PreserveSig] int Invoke();
    }

    [ComImport, Guid("D22108AA-8AC5-49A5-837B-37BBB3D7591E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IUIAutomationElement
    {
        void _Slot3_SetFocus();
        void _Slot4_GetRuntimeId();
        [PreserveSig] int FindFirst(int scope, IUIAutomationCondition condition, out IUIAutomationElement found);
        [PreserveSig] int FindAll(int scope, IUIAutomationCondition condition, out IUIAutomationElementArray found);
        void _Slot7_FindFirstBuildCache();
        void _Slot8_FindAllBuildCache();
        void _Slot9_BuildUpdatedCache();
        void _Slot10_GetCurrentPropertyValue();
        void _Slot11_GetCurrentPropertyValueEx();
        void _Slot12_GetCachedPropertyValue();
        void _Slot13_GetCachedPropertyValueEx();
        void _Slot14_GetCurrentPatternAs();
        void _Slot15_GetCachedPatternAs();
        [PreserveSig] int GetCurrentPattern(int patternId, [MarshalAs(UnmanagedType.IUnknown)] out object patternObject);
        void _Slot17_GetCachedPattern();
        void _Slot18_GetCachedParent();
        void _Slot19_GetCachedChildren();
        [PreserveSig] int get_CurrentProcessId(out int retVal);
        [PreserveSig] int get_CurrentControlType(out int retVal);
        void _Slot22_LocalizedControlType();
        [PreserveSig] int get_CurrentName([MarshalAs(UnmanagedType.BStr)] out string retVal);
        [PreserveSig] int get_CurrentAcceleratorKey([MarshalAs(UnmanagedType.BStr)] out string retVal);
        void _Slot25_AccessKey();
        void _Slot26_HasKeyboardFocus();
        void _Slot27_IsKeyboardFocusable();
        [PreserveSig] int get_CurrentIsEnabled(out int retVal);
        [PreserveSig] int get_CurrentAutomationId([MarshalAs(UnmanagedType.BStr)] out string retVal);
        [PreserveSig] int get_CurrentClassName([MarshalAs(UnmanagedType.BStr)] out string retVal);
        [PreserveSig] int get_CurrentHelpText([MarshalAs(UnmanagedType.BStr)] out string retVal);
        void _Slot32_Culture();
        void _Slot33_IsControlElement();
        void _Slot34_IsContentElement();
        void _Slot35_IsPassword();
        void _Slot36_NativeWindowHandle();
        void _Slot37_ItemType();
        [PreserveSig] int get_CurrentIsOffscreen(out int retVal);
        void _Slot39_Orientation();
        void _Slot40_FrameworkId();
        void _Slot41_IsRequiredForForm();
        void _Slot42_ItemStatus();
        [PreserveSig] int get_CurrentBoundingRectangle(out NativeWin32.RECT retVal);
        void _Slot44_LabeledBy();
        [PreserveSig] int get_CurrentAriaRole([MarshalAs(UnmanagedType.BStr)] out string retVal);
        [PreserveSig] int get_CurrentAriaProperties([MarshalAs(UnmanagedType.BStr)] out string retVal);
    }

    [ComImport, Guid("34723AFF-0C9D-49D0-9896-7AB52DF8CD8A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IUIAutomation2
    {
        void _Slot3_CompareElements();
        void _Slot4_CompareRuntimeIds();
        void _Slot5_GetRootElement();
        [PreserveSig] int ElementFromHandle(IntPtr hwnd, out IUIAutomationElement element);
        [PreserveSig] int ElementFromPoint(NativeWin32.POINT pt, out IUIAutomationElement element);
        void _Slot8_GetFocusedElement();
        void _Slot9_GetRootElementBuildCache();
        void _Slot10_ElementFromHandleBuildCache();
        void _Slot11_ElementFromPointBuildCache();
        void _Slot12_GetFocusedElementBuildCache();
        void _Slot13_CreateTreeWalker();
        [PreserveSig] int get_ControlViewWalker(out IUIAutomationTreeWalker walker);
        void _Slot15_ContentViewWalker();
        void _Slot16_RawViewWalker();
        void _Slot17_RawViewCondition();
        void _Slot18_ControlViewCondition();
        void _Slot19_ContentViewCondition();
        void _Slot20_CreateCacheRequest();
        [PreserveSig] int CreateTrueCondition(out IUIAutomationCondition newCondition);
        void _Slot22_CreateFalseCondition();
        [PreserveSig] int CreatePropertyCondition(int propertyId, [In, MarshalAs(UnmanagedType.Struct)] object value, out IUIAutomationCondition newCondition);
        void _Slot24_CreatePropertyConditionEx();
        [PreserveSig] int CreateAndCondition(IUIAutomationCondition condition1, IUIAutomationCondition condition2, out IUIAutomationCondition newCondition);
        void _Slot26_CreateAndConditionFromArray();
        void _Slot27_CreateAndConditionFromNativeArray();
        [PreserveSig] int CreateOrCondition(IUIAutomationCondition condition1, IUIAutomationCondition condition2, out IUIAutomationCondition newCondition);
        void _Slot29_CreateOrConditionFromArray();
        void _Slot30_CreateOrConditionFromNativeArray();
        void _Slot31_CreateNotCondition();
        void _Slot32_AddAutomationEventHandler();
        void _Slot33_RemoveAutomationEventHandler();
        void _Slot34_AddPropChangedNative();
        void _Slot35_AddPropChanged();
        void _Slot36_RemovePropChanged();
        void _Slot37_AddStructChanged();
        void _Slot38_RemoveStructChanged();
        void _Slot39_AddFocusChanged();
        void _Slot40_RemoveFocusChanged();
        void _Slot41_RemoveAllEvents();
        void _Slot42_IntNativeToSafe();
        void _Slot43_IntSafeToNative();
        void _Slot44_RectToVariant();
        void _Slot45_VariantToRect();
        void _Slot46_SafeToRectNative();
        void _Slot47_CreateProxyEntry();
        void _Slot48_ProxyFactoryMapping();
        void _Slot49_GetPropProgName();
        void _Slot50_GetPatProgName();
        void _Slot51_PollPatterns();
        void _Slot52_PollProps();
        void _Slot53_CheckNotSupported();
        void _Slot54_ReservedNotSupported();
        void _Slot55_ReservedMixed();
        [PreserveSig] int ElementFromIAccessible([MarshalAs(UnmanagedType.Interface)] object accessible, int childId, out IUIAutomationElement element);
        void _Slot57_ElemFromIAccCache();
        [PreserveSig] int get_AutoSetFocus(out int autoSetFocus);
        [PreserveSig] int put_AutoSetFocus(int autoSetFocus);
        [PreserveSig] int get_ConnectionTimeout(out uint timeout);
        [PreserveSig] int put_ConnectionTimeout(uint timeout);
        [PreserveSig] int get_TransactionTimeout(out uint timeout);
        [PreserveSig] int put_TransactionTimeout(uint timeout);
    }

    [ComImport, Guid("30CBE57D-D9D0-452A-AB13-7AC5AC4825EE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IUIAutomationLegacy
    {
        void _Slot3(); void _Slot4(); void _Slot5();
        [PreserveSig] int ElementFromHandle(IntPtr hwnd, out IUIAutomationElement element);
        void _Slot7(); void _Slot8(); void _Slot9(); void _Slot10(); void _Slot11(); void _Slot12(); void _Slot13();
        [PreserveSig] int get_ControlViewWalker(out IUIAutomationTreeWalker walker);
        void _Slot15(); void _Slot16(); void _Slot17(); void _Slot18(); void _Slot19(); void _Slot20();
        [PreserveSig] int CreateTrueCondition(out IUIAutomationCondition newCondition);
        void _Slot22();
        [PreserveSig] int CreatePropertyCondition(int propertyId, [In, MarshalAs(UnmanagedType.Struct)] object value, out IUIAutomationCondition newCondition);
        void _Slot24();
        [PreserveSig] int CreateAndCondition(IUIAutomationCondition condition1, IUIAutomationCondition condition2, out IUIAutomationCondition newCondition);
        void _Slot26(); void _Slot27();
        [PreserveSig] int CreateOrCondition(IUIAutomationCondition condition1, IUIAutomationCondition condition2, out IUIAutomationCondition newCondition);
    }

    public enum PlayerFavoriteSupport { Unsupported = 0, SupportedUiaAndBgKey = 1, SupportedUiaOnly = 2 }

    public sealed class PlayerFavoriteSyncResult
    {
        public string TrackKey = "";
        public int Generation = 0;
        public bool SyncedFromPlayer = false;
        public bool IsLiked = false;
        public bool PlayerSupported = true;
        public bool IsToggleResult = false;
        public bool IsProvisionalFirstPass = false;
        public string Source = "UIA";
        public string StatusMessage = "";
    }

    public static class PlayerFavoriteEngine
    {
        public static IntPtr IslandOverlayHwnd = IntPtr.Zero;
        private const int UIA_TreeScope_Descendants = 4;
        private const int UIA_ControlTypePropertyId = 30003;
        private const int UIA_ButtonControlTypeId = 50000;
        private const int UIA_CheckBoxControlTypeId = 50002;
        private const int UIA_TogglePatternId = 10015;
        private const int UIA_InvokePatternId = 10000;
        private const int UIA_LegacyIAccessiblePatternId = 10018;

        private static readonly object _queueLock = new object();
        private static readonly AutoResetEvent _wakeEvt = new AutoResetEvent(false);
        private static Thread _staThread = null;

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int IA2GetAttributesDelegate(IntPtr thisPtr, [MarshalAs(UnmanagedType.BStr)] out string attributes);

        private sealed class FavWorkItem
        {
            public bool IsToggleAction;
            public bool IsProvisionalFirstPass;
            public int Generation;
            public MediaSessionSnapshot Snapshot;
            public string TrackKey;
            public bool ExpectedTargetLiked;
            public Action<PlayerFavoriteSyncResult> Callback;
        }

        private sealed class CandidateMeta
        {
            public object ComNode;
            public bool IsAccNode;
            public string NameLower;
            public string LegacyNameLower;
            public string HelpLower;
            public string AutoIdLower;
            public string ClassLower;
            public string AccelLower;
            public string AriaRoleLower;
            public string ActNameLower;
            public string DefaultActionRaw;
            public string AriaProps;
            public string ContainerLabel;
            public int ContainerGroupId;
            public int SegmentId;
            public int ControlType;
            public bool HasToggle;
            public int ToggleVal;
            public int Enabled;
            public NativeWin32.RECT Bounds;
            public bool HasBounds;
            public bool IsOffscreen;
            public bool InPlayerBarContainer;
            public bool InPlaylistOrCardContainer;
            public bool MatchedByStableId;
            public bool IsSecondaryVibeBar;
            public bool StateReadable;
            public bool SelectedNearStrong;
        }

        [DllImport("oleacc.dll")]
        private static extern int AccessibleChildren(
            [MarshalAs(UnmanagedType.Interface)] object paccContainer,
            int iChildStart,
            int cChildren,
            [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] object[] rgvarChildren,
            out int pcObtained);

        private static readonly object _logLock = new object();
        private static FavWorkItem _pendingToggle = null;
        private static FavWorkItem _pendingSync = null;
        private static int _lastManualToggleTick = 0;
        private static int _latestSubmittedGen = 0;
        private static volatile bool _uiaResetRequested = false;
        private static int _playWakeInFlight = 0;
        private static string _lastLoggedPassiveSync = "";
        [ThreadStatic] private static string _expectedDomTitleProbe;
        [ThreadStatic] private static string _expectedDomArtistProbe;
        [ThreadStatic] private static bool _domTitleProbeMatched;
        [ThreadStatic] private static bool _domShortTitleSeen;
        [ThreadStatic] private static bool _domArtistProbeMatched;
        [ThreadStatic] private static NativeWin32.RECT _probeTopWinRc;
        [ThreadStatic] private static bool _probeValidWin;
        [ThreadStatic] private static bool _probeIsBrowser;

        public static void RequestUiaClientReset(string reason)
        {
            _uiaResetRequested = true;
            _lastLoggedPassiveSync = "";
            LogDiagnostic("STAGE:UIA_RESET", "Scheduled UIA COM client reset (" + (reason ?? "unspecified") + ")");
            _wakeEvt.Set();
        }

        public static void ResetPassiveLogDedupe()
        {
            _lastLoggedPassiveSync = "";
        }

        public static void NotifyLatestGeneration(int gen)
        {
            int cur;
            do
            {
                cur = Volatile.Read(ref _latestSubmittedGen);
                if (gen <= cur) return;
            } while (Interlocked.CompareExchange(ref _latestSubmittedGen, gen, cur) != cur);
        }

        public static bool IsWindowResponsivePublic(IntPtr hwnd)
        {
            return IsWindowResponsive(hwnd);
        }

        private static string NormProbeText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim().ToLowerInvariant();
            if (s.IndexOf('\u0451') >= 0) s = s.Replace('\u0451', '\u0435'); // ё -> е
            if (s.IndexOf('\u2019') >= 0) s = s.Replace('\u2019', '\'');
            if (s.IndexOf('\u2018') >= 0) s = s.Replace('\u2018', '\'');
            if (s.IndexOf('`') >= 0) s = s.Replace('`', '\'');
            if (s.IndexOf('\u2013') >= 0) s = s.Replace('\u2013', '-');
            if (s.IndexOf('\u2014') >= 0) s = s.Replace('\u2014', '-');
            if (s.IndexOf('\u2212') >= 0) s = s.Replace('\u2212', '-');
            return s;
        }

        private static string ExtractDomTitleProbe(string rawTitle)
        {
            string t = NormProbeText(rawTitle);
            if (string.IsNullOrEmpty(t)) return "";
            int pIdx = t.IndexOf(" (", StringComparison.Ordinal);
            if (pIdx >= 3) t = t.Substring(0, pIdx).Trim();
            int bIdx = t.IndexOf(" [", StringComparison.Ordinal);
            if (bIdx >= 3) t = t.Substring(0, bIdx).Trim();
            if (t.Length > 28) t = t.Substring(0, 28).Trim();
            return t;
        }

        private static bool MightMatchDomProbeFast(string rawCandidateText)
        {
            if (string.IsNullOrEmpty(_expectedDomTitleProbe) || string.IsNullOrEmpty(rawCandidateText)) return false;
            string normTxt = NormProbeText(rawCandidateText);
            if (string.IsNullOrEmpty(normTxt)) return false;
            if (_expectedDomTitleProbe.Length >= 4)
                return normTxt.Contains(_expectedDomTitleProbe);
            if (normTxt == _expectedDomTitleProbe ||
                normTxt.StartsWith(_expectedDomTitleProbe + " -", StringComparison.Ordinal) ||
                normTxt.StartsWith(_expectedDomTitleProbe + " ", StringComparison.Ordinal))
                return true;
            if (!string.IsNullOrEmpty(_expectedDomArtistProbe) && normTxt.Contains(_expectedDomArtistProbe))
                return true;
            return false;
        }

        private static void CheckTextAgainstDomProbe(string rawCandidateText, bool hasBounds, int lx, int ly, int lw, int lh)
        {
            if (string.IsNullOrEmpty(_expectedDomTitleProbe) || string.IsNullOrEmpty(rawCandidateText)) return;

            // Reject offscreen / scrolled-out rows completely; for browsers also restrict to player transport regions
            if (_probeValidWin && hasBounds && lw > 0 && lh > 0)
            {
                int winW = Math.Max(1, _probeTopWinRc.Right - _probeTopWinRc.Left);
                int winH = Math.Max(1, _probeTopWinRc.Bottom - _probeTopWinRc.Top);
                float cx = lx + lw * 0.5f;
                float cy = ly + lh * 0.5f;
                if (cx < _probeTopWinRc.Left - 24 || cx > _probeTopWinRc.Right + 24 ||
                    cy < _probeTopWinRc.Top - 24 || cy > _probeTopWinRc.Bottom + 24)
                    return;
                if (_probeIsBrowser)
                {
                    float relX = (cx - _probeTopWinRc.Left) / (float)winW;
                    float relY = (cy - _probeTopWinRc.Top) / (float)winH;
                    bool inTransportRegion = (relY >= 0.68f) || (relY <= 0.24f) || (relX >= 0.64f);
                    if (!inTransportRegion) return;
                }
            }

            string normTxt = NormProbeText(rawCandidateText);
            if (string.IsNullOrEmpty(normTxt)) return;

            if (_expectedDomTitleProbe.Length < 4)
            {
                // Short titles ("Ace", "L", "8", "Да"): order-independent title + artist confirmation!
                if (normTxt == _expectedDomTitleProbe ||
                    normTxt.StartsWith(_expectedDomTitleProbe + " -", StringComparison.Ordinal) ||
                    normTxt.StartsWith(_expectedDomTitleProbe + " ", StringComparison.Ordinal))
                {
                    _domShortTitleSeen = true;
                }
                if (!string.IsNullOrEmpty(_expectedDomArtistProbe) && normTxt.Contains(_expectedDomArtistProbe))
                {
                    _domArtistProbeMatched = true;
                }
                if (_domShortTitleSeen && (string.IsNullOrEmpty(_expectedDomArtistProbe) || _domArtistProbeMatched))
                {
                    _domTitleProbeMatched = true;
                }
            }
            else if (normTxt.Contains(_expectedDomTitleProbe))
            {
                _domTitleProbeMatched = true;
            }
        }

        public static void LogPlayerOpen(string msg)
        {
            LogDiagnostic("STAGE:OPEN_PLAYER", msg);
        }

        public static void LogDiagnosticPublic(string level, string msg)
        {
            LogDiagnostic(level, msg);
        }

        private static void LogDiagnostic(string level, string msg)
        {
            lock (_logLock)
            {
                try
                {
                    string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DynamicIslandWin");
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    string logPath = Path.Combine(dir, "player_sync.log");
                    FileInfo fi = new FileInfo(logPath);
                    if (fi.Exists && fi.Length > 512 * 1024)
                    {
                        string old = logPath + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(logPath, old);
                    }
                    File.AppendAllText(logPath, string.Format("[{0:yyyy-MM-dd HH:mm:ss.fff}] [{1}] {2}{3}", DateTime.Now, level, msg, Environment.NewLine), Encoding.UTF8);
                }
                catch { }
            }
        }

        private static void EnsureStaWorkerStarted()
        {
            if (_staThread != null) return;
            lock (_queueLock)
            {
                if (_staThread != null) return;
                _staThread = new Thread(StaWorkerLoop) { IsBackground = true, Name = "DynamicIslandPlayerFavSTA" };
                _staThread.SetApartmentState(ApartmentState.STA);
                _staThread.Start();
            }
        }

        public static string BuildTrackKey(MediaSessionSnapshot snap)
        {
            if (snap == null) return "";
            string t = (snap.Title ?? "").Trim();
            string a = (snap.Artist ?? "").Trim();
            if (string.IsNullOrEmpty(t)) return "";
            string tLow = t.ToLowerInvariant();
            string aLow = a.ToLowerInvariant();
            string appLow = (snap.DisplayAppName ?? "").Trim().ToLowerInvariant();
            if (tLow == "не воспроизводится" || tLow == "яндекс музыка" || tLow == "yandex music" ||
                tLow == "spotify" || tLow.StartsWith("запуск ", StringComparison.Ordinal) ||
                tLow.Contains("собираем музыку для вас") || tLow.StartsWith("яндекс музыка —", StringComparison.Ordinal))
                return "";
            if (!string.IsNullOrEmpty(appLow) && tLow == appLow &&
                (string.IsNullOrEmpty(aLow) || aLow == "воспроизведение" || aLow == "на паузе"))
                return "";
            if (aLow == "автостарт воспроизведения" || aLow == "запуск воспроизведения...")
                return "";
            return (t + " — " + a).ToLowerInvariant();
        }

        public static PlayerFavoriteSupport ClassifyPlayerSupport(MediaSessionSnapshot snap, out bool isSpotify, out bool isYandex, out bool isBrowser)
        {
            isSpotify = false; isYandex = false; isBrowser = false;
            if (snap == null) return PlayerFavoriteSupport.Unsupported;
            string combined = ((snap.AppId ?? "") + " " + (snap.DisplayAppName ?? "")).ToLowerInvariant();
            isSpotify = combined.Contains("spotify");
            isBrowser = MultiPlayerMediaController.IsBrowserAppId(snap.AppId ?? "") ||
                        combined.Contains("chrome") || combined.Contains("msedge") || combined.Contains("edge") ||
                        combined.Contains("opera") || combined.Contains("brave") || combined.Contains("firefox") ||
                        combined.Contains("vivaldi") || combined.Contains("browser") || combined.Contains("arc") ||
                        combined.Contains("zen") || combined.Contains("waterfox") || combined.Contains("thorium") ||
                        combined.Contains("librewolf") || combined.Contains("floorp") || combined.Contains("whale");
            isYandex = (combined.Contains("яндекс") || combined.Contains("yandex")) && !isBrowser;

            if (isYandex) return PlayerFavoriteSupport.SupportedUiaAndBgKey;
            if (isBrowser)
            {
                string ttl = ((snap.Title ?? "") + " " + (snap.Artist ?? "")).ToLowerInvariant();
                bool hasMusicPlatformHint = ttl.Contains("youtube music") || ttl.Contains("яндекс музык") ||
                                            ttl.Contains("spotify") || ttl.Contains("soundcloud") ||
                                            ttl.Contains("deezer") || ttl.Contains("vk музык") || ttl.Contains("apple music");
                bool looksNonMusicStream = snap.IsVideoPlayback ||
                                           ttl.Contains("смотреть онлайн") || ttl.Contains("сериал") || ttl.Contains("сезон") ||
                                           ttl.Contains("фильм ") || ttl.Contains("hdrezka") || ttl.Contains("kinopoisk") ||
                                           ttl.Contains("кинопоиск") || ttl.Contains("rutube") || ttl.Contains("twitch");
                if (looksNonMusicStream && !hasMusicPlatformHint)
                    return PlayerFavoriteSupport.Unsupported;
            }
            if (isSpotify || isBrowser || combined.Contains("aimp") || combined.Contains("itunes") ||
                combined.Contains("applemusic") || combined.Contains("zunemusic") || combined.Contains("music.ui") ||
                combined.Contains("media player") || combined.Contains("deezer") || combined.Contains("tidal") ||
                combined.Contains("soundcloud") || combined.Contains("vkmusic") || combined.Contains("musicbee") ||
                combined.Contains("foobar") || combined.Contains("winamp"))
                return PlayerFavoriteSupport.SupportedUiaOnly;
            return PlayerFavoriteSupport.Unsupported;
        }

        public static void RequestSyncStateAsync(MediaSessionSnapshot snap, int generation, Action<PlayerFavoriteSyncResult> onCompleted, bool forceImmediate = false, bool provisionalFirstPass = false)
        {
            if (snap == null || string.IsNullOrEmpty(BuildTrackKey(snap))) return;
            NotifyLatestGeneration(generation);
            int lastToggle = Volatile.Read(ref _lastManualToggleTick);
            if (!forceImmediate && lastToggle != 0 && unchecked(Environment.TickCount - lastToggle) < 1400) return;
            EnsureStaWorkerStarted();
            lock (_queueLock)
            {
                if (_pendingToggle != null) return;
                _pendingSync = new FavWorkItem
                {
                    IsToggleAction = false,
                    IsProvisionalFirstPass = provisionalFirstPass,
                    Generation = generation,
                    Snapshot = snap,
                    TrackKey = BuildTrackKey(snap),
                    Callback = onCompleted
                };
            }
            _wakeEvt.Set();
        }

        public static void RequestToggleFavoriteAsync(MediaSessionSnapshot snap, bool targetLiked, int generation, Action<PlayerFavoriteSyncResult> onCompleted)
        {
            if (snap == null) return;
            NotifyLatestGeneration(generation);
            Volatile.Write(ref _lastManualToggleTick, Environment.TickCount);
            EnsureStaWorkerStarted();
            lock (_queueLock)
            {
                _pendingToggle = new FavWorkItem { IsToggleAction = true, Generation = generation, Snapshot = snap, TrackKey = BuildTrackKey(snap), ExpectedTargetLiked = targetLiked, Callback = onCompleted };
                _pendingSync = null;
            }
            _wakeEvt.Set();
        }

        private static void ReleaseCom(object comObj)
        {
            if (comObj != null && Marshal.IsComObject(comObj)) { try { Marshal.ReleaseComObject(comObj); } catch { } }
        }

        private static bool IsWindowResponsive(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !NativeWin32.IsWindow(hwnd)) return false;
            IntPtr res;
            return NativeWin32.SendMessageTimeout(hwnd, 0x0000, IntPtr.Zero, IntPtr.Zero, 0x0002, 180, out res) != IntPtr.Zero;
        }

        private static string Norm(string s)
        {
            return string.IsNullOrEmpty(s) ? "" : s.Trim().ToLowerInvariant().Replace('\u2019', '\'').Replace('\u00A0', ' ').Replace('ё', 'е');
        }

        private static bool IsStrongAnchor(string n, string aid = "")
        {
            if (!string.IsNullOrEmpty(aid))
            {
                if (aid.Contains("skip-forward") || aid.Contains("skip-back") || aid.Contains("control-button-skip") ||
                    aid.Contains("nextbutton") || aid.Contains("previousbutton") || aid.Contains("transportcontrols_next") ||
                    aid.Contains("vibeplayercontrols_skipbutton") || aid.Contains("sonatacontrols") || aid.Contains("playerbardesktop"))
                    return true;
            }
            if (string.IsNullOrEmpty(n)) return false;
            return n.Contains("следующ") || n.Contains("предыдущ") || n.Contains("наступн") || n.Contains("попередн") ||
                   n.Contains("next song") || n.Contains("previous song") || n.Contains("next track") || n.Contains("previous track") ||
                   n == "next" || n == "previous" || n.Contains("nächster") || n.Contains("vorheriger") ||
                   n.Contains("suivant") || n.Contains("précédent") || n.Contains("siguiente") || n.Contains("anterior") ||
                   n.Contains("sonraki") || n.Contains("önceki") || n.Contains("następny") || n.Contains("poprzedni") ||
                   n == "не нравится" || n.Contains("don't like") || n.Contains("dont like") ||
                   n.Contains("ұнамайды") || n.Contains("yoqmaydi") || n.Contains("келесі ән") || n.Contains("алдыңғы ән") ||
                   n.Contains("keyingi tarona") || n.Contains("avvalgi tarona");
        }

        private static bool IsPlayAnchor(string n, string aid = "")
        {
            if (!string.IsNullOrEmpty(aid) && (aid.Contains("play-pause") || aid.Contains("playpause") || aid.Contains("control-button-playpause") || aid.Contains("playbutton") || aid.Contains("vibeplayercontrols_playbutton")))
                return true;
            return n == "пауза" || n == "воспроизведение" || n == "відтворити" || n == "pause" || n == "play" || n == "playback" ||
                   n == "wiedergabe" || n == "lecture" || n == "reproducir" || n == "oynat" || n == "odtwórz";
        }

        private static void ParseIA2AttributesFast(object acc, out string ia2ClassLower, out string ia2IdLower, out bool ia2Checkable, out string ia2AriaProps)
        {
            string xmlRole, tag;
            ParseIA2AttributesFast(acc, out ia2ClassLower, out ia2IdLower, out ia2Checkable, out ia2AriaProps, out xmlRole, out tag);
        }

        private static void ParseIA2AttributesFast(object acc, out string ia2ClassLower, out string ia2IdLower, out bool ia2Checkable, out string ia2AriaProps, out string ia2XmlRole, out string ia2Tag)
        {
            ia2ClassLower = ""; ia2IdLower = ""; ia2Checkable = false; ia2AriaProps = ""; ia2XmlRole = ""; ia2Tag = "";
            var sp = acc as IComServiceProvider;
            if (sp == null) return;
            Guid gAcc = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");
            Guid gIA2 = new Guid("E89F726E-C4F4-4C19-BB19-B647D7FA8478");
            IntPtr pIA2;
            if (sp.QueryService(ref gAcc, ref gIA2, out pIA2) != 0 || pIA2 == IntPtr.Zero) return;
            try
            {
                // IAccessible2::get_attributes is slot 45 (IUnknown=3, IDispatch=4, IAccessible=21 -> 28..45)
                IntPtr vtbl = Marshal.ReadIntPtr(pIA2);
                IntPtr fnPtr = Marshal.ReadIntPtr(vtbl, 45 * IntPtr.Size);
                var fn = (IA2GetAttributesDelegate)Marshal.GetDelegateForFunctionPointer(fnPtr, typeof(IA2GetAttributesDelegate));
                string raw;
                if (fn(pIA2, out raw) == 0 && !string.IsNullOrEmpty(raw))
                {
                    string low = raw.ToLowerInvariant();
                    if (low.Contains("checkable:true")) ia2Checkable = true;
                    var ariaSb = new StringBuilder();
                    string[] parts = low.Split(';');
                    for (int i = 0; i < parts.Length; i++)
                    {
                        string p = parts[i].Trim();
                        if (p.StartsWith("class:", StringComparison.Ordinal))
                            ia2ClassLower = p.Substring(6).Trim();
                        else if (p.StartsWith("id:", StringComparison.Ordinal))
                            ia2IdLower = p.Substring(3).Trim();
                        else if (p.StartsWith("data-testid:", StringComparison.Ordinal) && string.IsNullOrEmpty(ia2IdLower))
                            ia2IdLower = p.Substring(12).Trim();
                        else if (p.StartsWith("xml-roles:", StringComparison.Ordinal))
                            ia2XmlRole = p.Substring(10).Trim();
                        else if (p.StartsWith("tag:", StringComparison.Ordinal))
                            ia2Tag = p.Substring(4).Trim();
                        else if (p == "pressed:true" || p == "aria-pressed:true")
                            ariaSb.Append("pressed=true;");
                        else if (p == "pressed:false" || p == "aria-pressed:false")
                            ariaSb.Append("pressed=false;");
                        else if (p == "checked:true" || p == "aria-checked:true")
                            ariaSb.Append("checked=true;");
                        else if (p == "checked:false" || p == "aria-checked:false")
                            ariaSb.Append("checked=false;");
                        else if (p == "selected:true" || p == "aria-selected:true")
                            ariaSb.Append("selected=true;");
                        else if (p == "selected:false" || p == "aria-selected:false")
                            ariaSb.Append("selected=false;");
                    }
                    if (ariaSb.Length > 0) ia2AriaProps = ariaSb.ToString();
                }
            }
            catch { }
            finally { Marshal.Release(pIA2); }
        }

        private static void ClassifyContainerTraits(string clsLower, string aidLower, string nameLower, string roleLower, string tagLower,
            out bool isPlayerBar, out bool isPlaylistOrCard, out string label)
        {
            isPlayerBar = false;
            isPlaylistOrCard = false;
            label = "";
            string c = (clsLower ?? "") + " " + (aidLower ?? "");
            string nm = nameLower ?? "";
            string rl = roleLower ?? "";
            string tg = tagLower ?? "";

            // Player Bar containers (check VibePlayerBar BEFORE generic playerbar_ so labels are exact!)
            if (c.Contains("vibeplayerbar") || c.Contains("vibeplayercontrols"))
            {
                isPlayerBar = true;
                label = "VibePlayerBar";
                return;
            }
            if (c.Contains("playerbardesktop") || c.Contains("playerdesktopcontrols") || c.Contains("sonatacontrols") ||
                c.Contains("now-playing-bar") || c.Contains("nowplayingbar") || c.Contains("ytmusic-player-bar") ||
                c.Contains("transportcontrols") || c.Contains("audio_page_player") || c.Contains("player-bar") ||
                c.Contains("playerbar_") || c.Contains("player_bar"))
            {
                isPlayerBar = true;
                label = c.Contains("playerbardesktop") ? "PlayerBarDesktop" : (c.Contains("now-playing") ? "NowPlayingBar" : "PlayerBar");
                return;
            }
            if (rl == "contentinfo" || tg == "footer" ||
                nm.Contains("панель воспроизвед") || nm.Contains("плеер") || nm.Contains("player controls") ||
                nm.Contains("now playing") || nm.Contains("playback controls") || nm.Contains("управление воспроизвед"))
            {
                isPlayerBar = true;
                label = rl == "contentinfo" ? "contentinfo" : (tg == "footer" ? "footer" : "PlayerRegion");
                return;
            }

            // Explicit playlist / track-row / album / card / recommendation containers — NEVER pick Like buttons from inside these!
            if (c.Contains("tracklist") || c.Contains("trackrow") || c.Contains("track_") || c.Contains("playlistcard") ||
                c.Contains("entitycard") || c.Contains("horizontalcard") || c.Contains("albumcard") || c.Contains("card_") ||
                c.Contains("commoncontrols_like") || c.Contains("controlsbar_like") || c.Contains("meta_like") ||
                c.Contains("track-list") || c.Contains("track_list") || c.Contains("playlist-track") ||
                rl == "row" || rl == "listitem" || rl == "gridcell" || rl == "article")
            {
                isPlaylistOrCard = true;
                label = "PlaylistOrCard";
            }
        }

        private static string TryReadIA2Action0Name(object acc)
        {
            var sp = acc as IComServiceProvider;
            if (sp == null) return "";
            Guid gAcc = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");
            Guid gAct = new Guid("B70D9F59-3B5A-4DBA-AB9E-22012F607DF5");
            IntPtr pAct;
            if (sp.QueryService(ref gAcc, ref gAct, out pAct) != 0 || pAct == IntPtr.Zero) return "";
            IAccessibleAction actObj = null;
            try
            {
                actObj = Marshal.GetObjectForIUnknown(pAct) as IAccessibleAction;
                if (actObj != null)
                {
                    int n;
                    if (actObj.nActions(out n) == 0 && n > 0)
                    {
                        string nm;
                        if (actObj.get_name(0, out nm) == 0 && !string.IsNullOrEmpty(nm))
                            return nm.Trim().ToLowerInvariant();
                    }
                }
            }
            catch { }
            finally { ReleaseCom(actObj); Marshal.Release(pAct); }
            return "";
        }

        private static bool IsTransportOrNonLikeControl(string nm, string n, string idCombo)
        {
            if (idCombo.Contains("skip-forward") || idCombo.Contains("skip-back") || idCombo.Contains("skipbutton") ||
                idCombo.Contains("nextbutton") || idCombo.Contains("previousbutton") || idCombo.Contains("prevbutton") ||
                idCombo.Contains("playbutton") || idCombo.Contains("playpause") || idCombo.Contains("play-pause") ||
                idCombo.Contains("pausebutton") || idCombo.Contains("stopbutton") || idCombo.Contains("repeatbutton") ||
                idCombo.Contains("shufflebutton") || idCombo.Contains("volumebutton") || idCombo.Contains("mutebutton") ||
                idCombo.Contains("queuebutton") || idCombo.Contains("sonatabutton"))
                return true;

            if (n.Contains("следующ") || n.Contains("предыдущ") || n.Contains("наступн") || n.Contains("попередн") ||
                n.Contains("next song") || n.Contains("previous song") || n.Contains("next track") || n.Contains("previous track") ||
                nm == "next" || nm == "previous" || n.Contains("nächster") || n.Contains("vorheriger") ||
                n.Contains("suivant") || n.Contains("précédent") || n.Contains("siguiente") || n.Contains("anterior") ||
                nm == "пауза" || nm == "воспроизведение" || nm == "воспроизвести" || nm == "остановить" ||
                nm == "pause" || nm == "play" || nm == "playback" || nm == "stop" ||
                n.Contains("перемот") || n.Contains("seek") || n.Contains("rewind") || n.Contains("forward"))
                return true;

            return false;
        }

        private static bool IsPlaylistOrCardLikeElement(CandidateMeta m)
        {
            if (m == null) return false;
            if (m.InPlaylistOrCardContainer && !m.InPlayerBarContainer) return true;
            string cls = m.ClassLower ?? "";
            bool hasBarClass = cls.Contains("playerbar") || cls.Contains("sonata") || cls.Contains("vibeplayerbar") ||
                               cls.Contains("playerdesktopcontrols") || cls.Contains("now-playing");
            if (hasBarClass) return false;
            return cls.Contains("track_") || cls.Contains("trackrow") || cls.Contains("entitycard") ||
                   cls.Contains("horizontalcard") || cls.Contains("commoncontrols_like") || cls.Contains("playlistcard") ||
                   cls.Contains("controlsbar_like") || cls.Contains("meta_like") || cls.Contains("albumcard");
        }

        private static bool ContainsUnlikeWord(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            int idx = 0;
            while ((idx = s.IndexOf("unlike", idx, StringComparison.Ordinal)) >= 0)
            {
                int after = idx + 6;
                // Exclude "unliked" (which means NOT liked!), match "unlike" / "unlike-button" / "unlike song"
                if (after >= s.Length || s[after] != 'd')
                    return true;
                idx = after;
            }
            return false;
        }

        private static bool MatchStableLikeIdentifier(CandidateMeta m, out bool explicitUnlikeId)
        {
            explicitUnlikeId = false;
            m.IsSecondaryVibeBar = false;
            string aid = m.AutoIdLower ?? "";
            string cls = m.ClassLower ?? "";
            string acc = m.AccelLower ?? "";
            string act = m.ActNameLower ?? "";
            string nm = m.NameLower ?? "";
            string legNm = m.LegacyNameLower ?? "";
            string n = nm;
            if (!string.IsNullOrEmpty(legNm) && legNm != nm) n = string.IsNullOrEmpty(n) ? legNm : (n + " | " + legNm);
            if (!string.IsNullOrEmpty(m.HelpLower)) n = string.IsNullOrEmpty(n) ? m.HelpLower : (n + " | " + m.HelpLower);
            string idCombo = aid + " | " + cls;

            if (IsPlaylistOrCardLikeElement(m) ||
                idCombo.Contains("dislike") || idCombo.Contains("thumbs-down") || idCombo.Contains("thumbs_down") ||
                idCombo.Contains("ban-button") || idCombo.Contains("not-interested") || idCombo.Contains("viberesetbutton") ||
                idCombo.Contains("resetbutton") || idCombo.Contains("pinbutton") || idCombo.Contains("sharebutton") ||
                idCombo.Contains("quick-remove") || idCombo.Contains("icon-clear") ||
                IsTransportOrNonLikeControl(nm, n, idCombo))
                return false;

            if (ContainsUnlikeWord(idCombo) || idCombo.Contains("remove-from-liked") || idCombo.Contains("unfavorite"))
            {
                explicitUnlikeId = true;
                return true;
            }

            bool notDislikeName = (nm != "не нравится") && !nm.Contains("дизлайк") && !nm.Contains("dislike") &&
                                  !nm.Contains("don't like") && !nm.Contains("звук") && !nm.Contains("mute");

            bool hasLikeOrToggleSignal = (act == "check" || act == "uncheck" || m.HasToggle ||
                                          nm == "нравится" || nm == "мне нравится" || nm == "like" ||
                                          legNm == "нравится" || legNm == "like" ||
                                          n.Contains("лайк") || n.Contains("любим") || n.Contains("избран") ||
                                          ContainsUnlikeWord(n) || n.Contains("больше не нравится"));

            // Center landing-screen Vibe orb ("Моя волна"): valid fallback ONLY when no bottom Player Bar Like button is present!
            if (cls.Contains("vibeplayerbar_button") && notDislikeName && hasLikeOrToggleSignal)
            {
                m.IsSecondaryVibeBar = true;
                return true;
            }

            // Dedicated Like-specific bottom bar classes
            bool isYmDedicatedLikeClass = cls.Contains("playerdesktopcontrols_like") || cls.Contains("desktopcontrols_like") ||
                                          (cls.Contains("player") && cls.Contains("like") && !cls.Contains("dislike") && !cls.Contains("vibeplayerbar")) ||
                                          (cls.Contains("sonata") && cls.Contains("like") && !cls.Contains("dislike"));
            if (isYmDedicatedLikeClass && notDislikeName)
            {
                return true;
            }

            // Generic Yandex Music v5 Bottom Player Bar: NEVER match plain "press" transport buttons!
            bool isYmPrimaryBarClass = cls.Contains("playerbardesktop") || cls.Contains("basesonatacontrols") || cls.Contains("sonatacontrols");
            if (isYmPrimaryBarClass && notDislikeName && hasLikeOrToggleSignal)
            {
                return true;
            }

            if (aid == "likebutton" || aid == "favoritebutton" || aid == "lovebutton" || aid == "heartbutton" ||
                aid.Contains("control-button-heart") || aid.Contains("context-item-info-save") || aid.Contains("add-to-liked") ||
                aid.Contains("transportcontrols_like") || aid.Contains("button-shape-like") || aid.Contains("like-button-renderer") ||
                aid.Contains("audio_page_player_add") || aid.Contains("player_like") ||
                cls.Contains("playbacksoundbadge__like") || cls.Contains("like-button-shape") ||
                acc == "alt+shift+b")
            {
                return true;
            }
            return false;
        }

        private static bool EvaluateSemantics(CandidateMeta m, bool nearStrong, out bool resolvedLiked, out bool stateReadable)
        {
            resolvedLiked = false;
            stateReadable = false;
            m.MatchedByStableId = false;
            m.StateReadable = false;

            // HARD REJECT track-list / album / card / recommendation hearts so they can NEVER slip through via generic "Нравится"/"Like" text!
            if (IsPlaylistOrCardLikeElement(m))
                return false;

            string nm = !string.IsNullOrEmpty(m.NameLower) ? m.NameLower : (m.LegacyNameLower ?? "");
            string legNm = m.LegacyNameLower ?? "";
            string n = nm;
            if (!string.IsNullOrEmpty(legNm) && legNm != nm) n = string.IsNullOrEmpty(n) ? legNm : (n + " | " + legNm);
            if (!string.IsNullOrEmpty(m.HelpLower)) n = string.IsNullOrEmpty(n) ? m.HelpLower : (n + " | " + m.HelpLower);
            string idCombo = (m.AutoIdLower ?? "") + " | " + (m.ClassLower ?? "");
            string act = m.ActNameLower ?? "";

            // Recognise RU/EN/UA "Remove Like" phrases FIRST so "Больше не нравится" / "Убрать из «Мне нравится»" is NEVER mistaken for Dislike!
            bool isPositiveUnlikeText =
                n.Contains("больше не нравится") || n.Contains("більше не подобається") ||
                n.Contains("отменить «нравится»") || n.Contains("отменить «мне нравится»") ||
                n.Contains("удалить из «мне нравится»") || n.Contains("убрать из «мне нравится»");

            // Exclude non-music browser / player / transport buttons (Next/Prev/Play/Pause, history, queue, downloads, promos, dislike, repeat, shuffle, share, mute)
            bool isTrueDislike = !isPositiveUnlikeText &&
                (idCombo.Contains("dislike") || idCombo.Contains("thumbs-down") || idCombo.Contains("thumbs_down") ||
                 nm == "не нравится" || n.StartsWith("не нравится |", StringComparison.Ordinal) || n.EndsWith("| не нравится", StringComparison.Ordinal) ||
                 n.Contains("не рекомендовать") || n.Contains("дизлайк") ||
                 nm == "не подобається" || n.Contains("dislike") || n.Contains("thumbs down") ||
                 n.Contains("don't like") || n.Contains("dont like") || n.Contains("do not like") ||
                 n.Contains("mag ich nicht") || n.Contains("gefällt mir nicht") || n.Contains("je n'aime pas") ||
                 n.Contains("no me gusta") || n.Contains("non mi piace") || n.Contains("não gostei") ||
                 n.Contains("beğenme") || n.Contains("nie podoba") || n.Contains("ұнамайды") || n.Contains("yoqmaydi"));

            if (isTrueDislike || IsTransportOrNonLikeControl(nm, n, idCombo) ||
                idCombo.Contains("viberesetbutton") || idCombo.Contains("resetbutton") || idCombo.Contains("ban-button") ||
                idCombo.Contains("quick-remove") || idCombo.Contains("icon-clear") ||
                n.Contains("истори") || n.Contains("history") || n.Contains("загруз") ||
                n.Contains("сбросить") || n.Contains("включить мою волну") || n.Contains("моя волна") || n.Contains("мою волну") ||
                n.Contains("станци") || n.Contains("наполните дом") || n.Contains("выбрать ") ||
                n.Contains("скрыть") || n.Contains("закрепить") || n.Contains("открепить") || n.Contains("pin") ||
                n.Contains("повтор") || n.Contains("случайн") || n.Contains("перемеш") || n.Contains("очеред") || n.Contains("queue") ||
                n.Contains("контекстное меню") || n.Contains("поделиться") || n.Contains("share") || n.Contains("звук"))
                return false;

            bool explicitUnlikeId;
            bool byStableId = MatchStableLikeIdentifier(m, out explicitUnlikeId);

            // Reject long promotional sentences (e.g. banners > 52 chars) unless matched by a stable player ID
            if (!byStableId && nm.Length > 52) return false;

            bool explicitRemove = explicitUnlikeId || isPositiveUnlikeText ||
                n.Contains("удалить из любим") || n.Contains("убрать из любим") ||
                n.Contains("удалить из коллекц") || n.Contains("убрать из коллекц") ||
                n.Contains("удалить из медиатек") || n.Contains("убрать из медиатек") ||
                n.Contains("удалить из избранн") || n.Contains("убрать из избранн") ||
                n.Contains("убрать отметку") || n.Contains("снять лайк") || n.Contains("убрать лайк") || n.Contains("удалить лайк") ||
                n.Contains("видалити з улюблен") || n.Contains("прибрати з улюблен") ||
                n.Contains("добавлено в любим") || n.Contains("сохранено в медиатек") || n.Contains("сохранено в любим") ||
                n.Contains("в вашей коллекции") || n.Contains("в моей коллекции") || nm == "в коллекции" ||
                nm == "в медиатеке" || nm == "в избранном" || nm == "в любимых" ||
                n.Contains("remove from your library") || n.Contains("remove from liked") || n.Contains("remove from favorites") ||
                n.Contains("saved to your library") || n.Contains("in your library") ||
                n.Contains("added to liked") || n.Contains("added to your library") ||
                ContainsUnlikeWord(n) || n.Contains("unfavorite") || n.Contains("unlove") || n.Contains("remove like") ||
                n.Contains("aus lieblingssongs entfernen") || n.Contains("aus mediathek entfernen") ||
                n.Contains("supprimer des titres") || n.Contains("retirer des favoris") ||
                n.Contains("quitar de") || n.Contains("eliminar de") || n.Contains("beğenilenlerden kaldır") ||
                n.Contains("usuń z polubionych");

            bool explicitAddActionText =
                n.Contains("добавить в коллекц") || n.Contains("добавить в медиатек") ||
                n.Contains("добавить в избранн") || n.Contains("добавить в любим") || n.Contains("добавить в «любим") ||
                n.Contains("поставить лайк") || n.Contains("в мою коллекцию") || n.Contains("в избранное") ||
                n.Contains("save to your library") || n.Contains("add to liked") || n.Contains("add to favorites") ||
                n.Contains("додати до улюблен") || n.Contains("zu lieblingssongs hinzufügen") ||
                n.Contains("ajouter aux titres") || n.Contains("añadir a canciones");

            bool spotifyPlaylistCheck = nearStrong && m.HasToggle &&
                                        (n.Contains("добавить в плейлист") || n.Contains("add to playlist"));

            bool isLikeText =
                explicitRemove || explicitAddActionText || spotifyPlaylistCheck ||
                nm == "нравится" || nm == "мне нравится" || nm == "like" || nm == "подобається" || nm == "ұнайды" || nm == "yoqadi" ||
                nm == "gefällt mir" || nm == "j'aime" || nm == "me gusta" || nm == "mi piace" || nm == "gostei" || nm == "beğen" || nm == "lubię to" ||
                n == "like" || n.StartsWith("like |") || n.EndsWith("| like") ||
                n.Contains("favourite") || n.Contains("favorite");

            if (!byStableId && !isLikeText) return false;
            m.MatchedByStableId = byStableId;

            bool ariaLiked = false, ariaUnliked = false;
            if (!string.IsNullOrEmpty(m.AriaProps))
            {
                string ap = m.AriaProps.ToLowerInvariant().Replace(" ", "");
                if (ap.Contains("pressed=true") || ap.Contains("checked=true") || ap.Contains("selected=true")) ariaLiked = true;
                else if (ap.Contains("pressed=false") || ap.Contains("checked=false") || ap.Contains("selected=false")) ariaUnliked = true;
            }

            // Priority 1: Explicit authoritative accessibility signals (ToggleState, AriaProperties, IA2 Action, Explicit Remove/Unlike label)
            if (explicitRemove || act == "uncheck" || (m.HasToggle && m.ToggleVal == 1) || ariaLiked)
            {
                resolvedLiked = true;
                stateReadable = true;
                m.StateReadable = true;
                return true;
            }
            if (act == "check" || (m.HasToggle && m.ToggleVal == 0) || ariaUnliked)
            {
                resolvedLiked = false;
                stateReadable = true;
                m.StateReadable = true;
                return true;
            }

            // Priority 2: CSS liked state (ONLY when explicit Toggle/Aria/Action signals were absent, never overriding ToggleVal=0!)
            string clsLow = m.ClassLower ?? "";
            bool classLiked = (clsLow.Contains("is-liked") || clsLow.Contains("_liked") ||
                               clsLow.Contains("button_checked") || clsLow.Contains("heart-active")) &&
                              !clsLow.Contains("unliked") && !clsLow.Contains("not-liked");
            if (classLiked)
            {
                resolvedLiked = true;
                stateReadable = true;
                m.StateReadable = true;
                return true;
            }

            // Priority 3: Explicit "Save to Your Library / Добавить в любимые" action text unambiguously implies NOT currently liked;
            // whereas a static label like "Нравится" / "Like" or empty UWP button WITHOUT Toggle/Aria/Action cannot be trusted as false -> Unknown!
            if (explicitAddActionText)
            {
                resolvedLiked = false;
                stateReadable = true;
                m.StateReadable = true;
                return true;
            }

            resolvedLiked = false;
            stateReadable = false;
            m.StateReadable = false;
            return true;
        }

        private static string FormatRectCompact(NativeWin32.RECT r, bool hasBounds)
        {
            if (!hasBounds) return "none";
            return string.Format("({0},{1},{2}x{3})", r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        }

        private static CandidateMeta SelectBestCandidate(
            List<CandidateMeta> items, List<int> strongAnchors, List<int> playAnchors,
            IntPtr topHwnd, NativeWin32.RECT topWinRc, bool topIconic,
            out bool resolvedLiked, out string dbg)
        {
            resolvedLiked = false; dbg = "";
            if (items == null || items.Count == 0) { dbg = "btns=0"; return null; }

            float dpiScale = 1.0f;
            try
            {
                if (topHwnd != IntPtr.Zero)
                {
                    uint wDpi = NativeWin32.GetDpiForWindow(topHwnd);
                    if (wDpi >= 72 && wDpi <= 480) dpiScale = wDpi / 96f;
                }
            }
            catch { }

            bool topVisible = topHwnd == IntPtr.Zero || NativeWin32.IsWindowVisible(topHwnd);
            bool topIsFg = topHwnd == IntPtr.Zero || (NativeWin32.GetForegroundWindow() == topHwnd);
            int winW = topWinRc.Right - topWinRc.Left, winH = topWinRc.Bottom - topWinRc.Top;
            bool validWin = !topIconic && topVisible && winW >= 200 && winH >= 120;
            int maxBtnW = (int)Math.Ceiling(260f * dpiScale);
            int maxBtnH = (int)Math.Ceiling(150f * dpiScale);
            int bottomBandPx = Math.Max((int)Math.Ceiling(170f * dpiScale), (int)(winH * 0.28f));
            int topBandPx = Math.Max((int)Math.Ceiling(140f * dpiScale), (int)(winH * 0.22f));

            // Identify container groups that hold real transport buttons (Next/Prev/Play)
            var transportGroups = new HashSet<int>();
            for (int s = 0; s < strongAnchors.Count; s++)
            {
                int aIdx = strongAnchors[s];
                if (aIdx >= 0 && aIdx < items.Count && items[aIdx].ContainerGroupId > 0)
                    transportGroups.Add(items[aIdx].ContainerGroupId);
            }
            for (int p = 0; p < playAnchors.Count; p++)
            {
                int pIdx = playAnchors[p];
                if (pIdx >= 0 && pIdx < items.Count && items[pIdx].ContainerGroupId > 0)
                    transportGroups.Add(items[pIdx].ContainerGroupId);
            }

            int bestIdx = -1, bestScore = int.MinValue;
            bool bestLiked = false;
            bool bestNearStrong = false;
            string nearMiss = "";

            for (int k = 0; k < items.Count; k++)
            {
                var m = items[k];
                if (m.Enabled == 0) continue;
                // Only reject STATE_SYSTEM_OFFSCREEN on foreground windows (occluded background Chromium windows mark valid player-bar buttons offscreen!)
                if (validWin && topIsFg && m.IsOffscreen) continue;

                // Never self-anchor (aIdx != k) and never bridge across head/tail scan segments!
                int minStrong = int.MaxValue, minPlay = int.MaxValue;
                for (int s = 0; s < strongAnchors.Count; s++)
                {
                    int aIdx = strongAnchors[s];
                    if (aIdx == k || aIdx < 0 || aIdx >= items.Count) continue;
                    if (items[aIdx].SegmentId != m.SegmentId) continue;
                    int d = Math.Abs(k - aIdx);
                    if (d < minStrong) minStrong = d;
                }
                for (int p = 0; p < playAnchors.Count; p++)
                {
                    int pIdx = playAnchors[p];
                    if (pIdx == k || pIdx < 0 || pIdx >= items.Count) continue;
                    if (items[pIdx].SegmentId != m.SegmentId) continue;
                    int d = Math.Abs(k - pIdx);
                    if (d < minPlay) minPlay = d;
                }

                bool sharesTransportContainer = m.ContainerGroupId > 0 && transportGroups.Contains(m.ContainerGroupId);
                bool inBar = m.InPlayerBarContainer || sharesTransportContainer;
                bool nearStrong = minStrong <= 20 || sharesTransportContainer;
                bool nearPlay = minPlay <= 16;
                bool candLiked;
                bool candReadable;
                if (!EvaluateSemantics(m, nearStrong, out candLiked, out candReadable)) continue;

                int score = 0;
                if ((strongAnchors.Count > 0 || playAnchors.Count > 0) && !nearStrong && !nearPlay && !m.MatchedByStableId && !inBar)
                    score -= 1400;
                if (inBar) score += m.IsSecondaryVibeBar ? 1800 : 4200;
                if (m.MatchedByStableId)
                    score += m.IsSecondaryVibeBar ? 1400 : 4800;
                if (m.ActNameLower == "check" || m.ActNameLower == "uncheck") score += 950;
                if (minStrong <= 20) score += 3600 - minStrong * 55;
                else if (nearPlay) score += 1400 - minPlay * 40;

                int bw = m.Bounds.Right - m.Bounds.Left, bh = m.Bounds.Bottom - m.Bounds.Top;
                bool validBtn = m.HasBounds && bw >= 6 && bw <= maxBtnW && bh >= 6 && bh <= maxBtnH;

                if (validWin && validBtn)
                {
                    float cx = (m.Bounds.Left + m.Bounds.Right) * 0.5f;
                    float cy = (m.Bounds.Top + m.Bounds.Bottom) * 0.5f;

                    // Strictly reject scrolled-off / out-of-window elements so playlist rows below viewport NEVER get high relY bonuses!
                    if (cx < topWinRc.Left - 24 || cx > topWinRc.Right + 24 ||
                        cy < topWinRc.Top - 24 || cy > topWinRc.Bottom + 24)
                    {
                        if (string.IsNullOrEmpty(nearMiss))
                            nearMiss = string.Format("outOfWinReject(name='{0}',rect={1})", m.NameLower, FormatRectCompact(m.Bounds, true));
                        continue;
                    }

                    float relX = (cx - topWinRc.Left) / Math.Max(1f, (float)winW);
                    float relY = (cy - topWinRc.Top) / Math.Max(1f, (float)winH);

                    if (cy >= topWinRc.Bottom - bottomBandPx && cy <= topWinRc.Bottom + 24 * dpiScale)
                    {
                        score += 1800 + (int)(Math.Min(1.0f, relY) * 220f);
                        if (string.IsNullOrEmpty(m.ContainerLabel)) m.ContainerLabel = "BottomBar";
                        if (minStrong <= 12 || sharesTransportContainer) score += 3800;
                    }
                    else if (relY >= 0.65f && relY <= 1.02f)
                    {
                        score += 900 + (int)(Math.Min(1.0f, relY) * 120f);
                    }
                    else if ((cy <= topWinRc.Top + topBandPx || relY <= 0.22f) && relY >= -0.02f)
                    {
                        score += 720; // Top transport bar (Apple Music / iTunes / VK / WMP)
                        if (string.IsNullOrEmpty(m.ContainerLabel)) m.ContainerLabel = "TopBar";
                    }
                    else if (relX >= 0.64f && relX <= 1.02f && relY >= 0.22f && relY <= 0.96f && (inBar || nearStrong || m.MatchedByStableId))
                    {
                        score += 680; // Right Now-Playing sidebar (Spotify Desktop / Store)
                        if (string.IsNullOrEmpty(m.ContainerLabel)) m.ContainerLabel = "RightSidebar";
                    }
                    else if (inBar || nearStrong || m.MatchedByStableId)
                    {
                        score += 620; // Central Vibe / Fullscreen player orb bar (Yandex Music v5 VibePlayerBar_button)
                    }
                    else
                    {
                        if (string.IsNullOrEmpty(nearMiss))
                            nearMiss = string.Format("midScreenReject(name='{0}',cls='{1}',rel={2:0.00},{3:0.00})", m.NameLower, m.ClassLower, relX, relY);
                        continue;
                    }
                }
                else
                {
                    if (!inBar && !nearStrong && !nearPlay && !m.MatchedByStableId && k < items.Count - 32 && k > 28)
                    {
                        if (string.IsNullOrEmpty(nearMiss))
                            nearMiss = string.Format("noBoundsReject(name='{0}',cls='{1}',idx={2}/{3})", m.NameLower, m.ClassLower, k, items.Count);
                        continue;
                    }
                    if (k >= items.Count - 32) score += 450 + (k - (items.Count - 32)) * 10;
                    else if (k <= 28) score += 320;
                }

                if (m.HasToggle) score += 260;
                if (!string.IsNullOrEmpty(m.AriaProps)) score += 120;
                if (candReadable) score += 180;
                if (score >= bestScore) { bestScore = score; bestIdx = k; bestLiked = candLiked; bestNearStrong = nearStrong; }
            }

            // Minimum confidence threshold: never accept a stray unrelated heart with low/negative score!
            if (bestIdx >= 0 && bestScore < 1200)
            {
                nearMiss = string.Format("lowScoreReject(name='{0}',score={1},container='{2}')",
                    items[bestIdx].NameLower, bestScore, items[bestIdx].ContainerLabel ?? "");
                bestIdx = -1;
            }

            CandidateMeta winner = null;
            for (int k = 0; k < items.Count; k++)
            {
                if (k == bestIdx)
                {
                    winner = items[k];
                    winner.SelectedNearStrong = bestNearStrong;
                    string cLabel = !string.IsNullOrEmpty(winner.ContainerLabel) ? winner.ContainerLabel : (winner.InPlayerBarContainer ? "PlayerBar" : "Unscoped");
                    dbg = string.Format("mode={0}, container='{1}', name='{2}', legacyName='{3}', help='{4}', act='{5}', aid='{6}', cls='{7}', tog={8}:{9}, aria='{10}', rect={11}, readable={12}, dpi={13:0.00}x, score={14}, btns={15}",
                        winner.IsAccNode ? "IA2" : "UIA", cLabel, winner.NameLower, winner.LegacyNameLower ?? "", winner.HelpLower, winner.ActNameLower, winner.AutoIdLower,
                        (winner.ClassLower ?? "").Length > 36 ? winner.ClassLower.Substring(winner.ClassLower.Length - 36) : winner.ClassLower,
                        winner.HasToggle ? 1 : 0, winner.ToggleVal, winner.AriaProps ?? "", FormatRectCompact(winner.Bounds, winner.HasBounds),
                        winner.StateReadable ? 1 : 0, dpiScale, bestScore, items.Count);
                }
                else { ReleaseCom(items[k].ComNode); items[k].ComNode = null; }
            }
            if (winner == null)
            {
                dbg = string.Format("noMatch(btns={0}, strong={1}, play={2}, dpi={3:0.00}x, near='{4}')",
                    items.Count, strongAnchors.Count, playAnchors.Count, dpiScale, nearMiss);
            }
            resolvedLiked = bestLiked;
            return winner;
        }

        private static readonly object _boxedChildSelf = 0;

        private static void CollectAccButtonsRecursive(
            object acc, int depth, ref int visitedNodes, bool allowInvisible,
            List<CandidateMeta> items, List<int> strongAnchors, List<int> playAnchors)
        {
            int nextGrp = 1;
            CollectAccButtonsRecursive(acc, depth, ref visitedNodes, allowInvisible,
                "", false, false, 0, 0, ref nextGrp, items, strongAnchors, playAnchors);
        }

        private static void CollectAccButtonsRecursive(
            object acc, int depth, ref int visitedNodes, bool allowInvisible,
            string ancContainerLabel, bool inPlayerBarAnc, bool inPlaylistCardAnc, int curGroupId, int segmentId, ref int nextGroupId,
            List<CandidateMeta> items, List<int> strongAnchors, List<int> playAnchors)
        {
            if (acc == null || depth > 30 || visitedNodes > 2500) return;
            visitedNodes++;

            int role = 0, state = 0, childCount = 0;
            string roleStr = "";
            bool addedSelf = false;
            var accNat = acc as IAccessibleNative;
            try
            {
                if (accNat != null)
                {
                    object rObj;
                    if (accNat.get_accRole(_boxedChildSelf, out rObj) == 0)
                    {
                        if (rObj is int) role = (int)rObj;
                        else if (rObj is string) roleStr = ((string)rObj).Trim().ToLowerInvariant();
                    }
                    object sObj;
                    if (accNat.get_accState(_boxedChildSelf, out sObj) == 0 && sObj is int) state = (int)sObj;
                    accNat.get_accChildCount(out childCount);
                }
                else
                {
                    Type t = acc.GetType();
                    object rObj = t.InvokeMember("accRole", BindingFlags.GetProperty, null, acc, new object[] { _boxedChildSelf });
                    if (rObj is int) role = (int)rObj;
                    else if (rObj is string) roleStr = ((string)rObj).Trim().ToLowerInvariant();
                    object sObj = t.InvokeMember("accState", BindingFlags.GetProperty, null, acc, new object[] { _boxedChildSelf });
                    if (sObj is int) state = (int)sObj;
                    object cObj = t.InvokeMember("accChildCount", BindingFlags.GetProperty, null, acc, null);
                    if (cObj is int) childCount = (int)cObj;
                }

                // Prune invisible container subtrees on visible windows (skips hidden modals/tabs/offscreen pages instantly!)
                if (!allowInvisible && (state & 0x8000) != 0 && depth >= 2)
                    return;

                // Track ancestor container traits ONLY on container nodes BEFORE we enter PlayerBar or PlaylistOrCard (saves ~90% of COM IPC!)
                if (childCount > 0 && depth >= 1 && depth <= 14 && !inPlayerBarAnc && !inPlaylistCardAnc &&
                    role != 43 && role != 44 && role != 62 && role != 42 && role != 40 && role != 30)
                {
                    if (roleStr == "footer")
                    {
                        inPlayerBarAnc = true;
                        inPlaylistCardAnc = false;
                        ancContainerLabel = "footer";
                        curGroupId = ++nextGroupId;
                    }
                    else if (roleStr == "article" || role == 28)
                    {
                        // Explicit article/table-row outside PlayerBar -> prune huge tracklist/feed rows immediately!
                        return;
                    }
                    else
                    {
                        string cCls, cId, cAria, cXmlRole, cTag;
                        bool cChk;
                        ParseIA2AttributesFast(acc, out cCls, out cId, out cChk, out cAria, out cXmlRole, out cTag);
                        string cNm = "";
                        if (cXmlRole == "contentinfo" || cXmlRole == "region" || cTag == "footer")
                        {
                            try
                            {
                                string rawCNm = null;
                                if (accNat != null) accNat.get_accName(_boxedChildSelf, out rawCNm);
                                cNm = Norm(rawCNm);
                            }
                            catch { }
                        }
                        bool isBarNode, isListNode;
                        string nodeLbl;
                        ClassifyContainerTraits(cCls, cId, cNm, cXmlRole, cTag, out isBarNode, out isListNode, out nodeLbl);
                        if (isBarNode)
                        {
                            inPlayerBarAnc = true;
                            inPlaylistCardAnc = false;
                            ancContainerLabel = nodeLbl;
                            curGroupId = ++nextGroupId;
                        }
                        else if (isListNode)
                        {
                            // Explicit multi-item tracklist / playlist card / row: prune entire subtree so we never scan 50+ playlist hearts!
                            bool safeToPrune = (cCls.Contains("tracklist") || cCls.Contains("track-list") || cCls.Contains("track_list") ||
                                                cCls.Contains("trackrow") || cCls.Contains("playlistcard") || cCls.Contains("entitycard") ||
                                                cCls.Contains("horizontalcard") || cCls.Contains("albumcard") || cCls.Contains("playlist-track") ||
                                                cXmlRole == "row" || cXmlRole == "gridcell" || cXmlRole == "article");
                            if (safeToPrune)
                                return;
                            inPlaylistCardAnc = true;
                            ancContainerLabel = nodeLbl;
                        }
                        else if ((role == 20 || role == 16 || role == 15 || role == 0) && childCount >= 2 && childCount <= 28 && !string.IsNullOrEmpty(cCls) &&
                                 (cCls.Contains("bar") || cCls.Contains("controls") || cCls.Contains("player") || cCls.Contains("sonata")))
                        {
                            curGroupId = ++nextGroupId;
                        }
                    }
                }

                // Fast DOM title probe: ONLY inspect text/link/button/leaf nodes, and ONLY call accLocation when text actually matches!
                if (!_domTitleProbeMatched && !string.IsNullOrEmpty(_expectedDomTitleProbe) && depth >= 2 &&
                    (role == 42 || role == 30 || role == 43 || childCount == 0))
                {
                    try
                    {
                        string probeNm = null;
                        if (accNat != null) accNat.get_accName(_boxedChildSelf, out probeNm);
                        else probeNm = acc.GetType().InvokeMember("accName", BindingFlags.GetProperty, null, acc, new object[] { _boxedChildSelf }) as string;

                        if (!string.IsNullOrEmpty(probeNm) && MightMatchDomProbeFast(probeNm))
                        {
                            int plx = 0, ply = 0, plw = 0, plh = 0;
                            bool pHasLoc = _probeValidWin && accNat != null && accNat.accLocation(out plx, out ply, out plw, out plh, _boxedChildSelf) == 0 && plw > 0 && plh > 0;
                            CheckTextAgainstDomProbe(probeNm, pHasLoc, plx, ply, plw, plh);
                        }

                        if (!_domTitleProbeMatched && accNat != null && (role == 42 || role == 30))
                        {
                            string probeVal;
                            if (accNat.get_accValue(_boxedChildSelf, out probeVal) == 0 && !string.IsNullOrEmpty(probeVal) && MightMatchDomProbeFast(probeVal))
                            {
                                int plx = 0, ply = 0, plw = 0, plh = 0;
                                bool pHasLoc = _probeValidWin && accNat.accLocation(out plx, out ply, out plw, out plh, _boxedChildSelf) == 0 && plw > 0 && plh > 0;
                                CheckTextAgainstDomProbe(probeVal, pHasLoc, plx, ply, plw, plh);
                            }
                        }
                    }
                    catch { }
                }

                if (role == 43 || role == 44 || role == 62)
                {
                    // Skip invisible buttons on visible windows, but ALLOW STATE_SYSTEM_INVISIBLE (0x8000) when window is minimized/hidden!
                    if (allowInvisible || (state & 0x8000) == 0)
                    {
                        string rawNm = null, rawDesc = null, rawKey = null, rawDef = null;
                        if (accNat != null)
                        {
                            accNat.get_accName(_boxedChildSelf, out rawNm);
                            accNat.get_accDescription(_boxedChildSelf, out rawDesc);
                            accNat.get_accKeyboardShortcut(_boxedChildSelf, out rawKey);
                            accNat.get_accDefaultAction(_boxedChildSelf, out rawDef);
                        }
                        else
                        {
                            Type t = acc.GetType();
                            try { rawNm = t.InvokeMember("accName", BindingFlags.GetProperty, null, acc, new object[] { _boxedChildSelf }) as string; } catch { }
                            try { rawDesc = t.InvokeMember("accDescription", BindingFlags.GetProperty, null, acc, new object[] { _boxedChildSelf }) as string; } catch { }
                            try { rawKey = t.InvokeMember("accKeyboardShortcut", BindingFlags.GetProperty, null, acc, new object[] { _boxedChildSelf }) as string; } catch { }
                            try { rawDef = t.InvokeMember("accDefaultAction", BindingFlags.GetProperty, null, acc, new object[] { _boxedChildSelf }) as string; } catch { }
                        }

                        string ia2Cls, ia2Id, ia2Aria;
                        bool ia2Checkable;
                        ParseIA2AttributesFast(acc, out ia2Cls, out ia2Id, out ia2Checkable, out ia2Aria);
                        string act0 = TryReadIA2Action0Name(acc);

                        int lx = 0, ly = 0, lw = 0, lh = 0;
                        bool hasLoc = false;
                        if (accNat != null)
                        {
                            if (accNat.accLocation(out lx, out ly, out lw, out lh, _boxedChildSelf) == 0)
                                hasLoc = (lw > 0 && lh > 0);
                        }
                        else
                        {
                            try
                            {
                                object[] locArgs = new object[] { 0, 0, 0, 0, _boxedChildSelf };
                                ParameterModifier pm = new ParameterModifier(5);
                                pm[0] = true; pm[1] = true; pm[2] = true; pm[3] = true; pm[4] = false;
                                acc.GetType().InvokeMember("accLocation", BindingFlags.InvokeMethod, null, acc, locArgs, new ParameterModifier[] { pm }, null, null);
                                lx = (int)locArgs[0]; ly = (int)locArgs[1]; lw = (int)locArgs[2]; lh = (int)locArgs[3];
                                hasLoc = (lw > 0 && lh > 0);
                            }
                            catch { }
                        }

                        string nmNorm = Norm(rawNm);
                        string descNorm = Norm(rawDesc);
                        string keyNorm = Norm(rawKey);
                        if (IsStrongAnchor(nmNorm, ia2Cls) || IsStrongAnchor(descNorm, ia2Id)) strongAnchors.Add(items.Count);
                        else if (IsPlayAnchor(nmNorm, ia2Cls) || IsPlayAnchor(descNorm, ia2Id)) playAnchors.Add(items.Count);

                        int enabled = ((state & 0x01) == 0) ? 1 : 0;
                        bool isOffscreen = (state & 0x10000) != 0;
                        bool isCheckedOrPressed = (((state & 0x10) != 0) || ((state & 0x08) != 0));
                        bool isCheckableAct = (act0 == "check" || act0 == "uncheck" || act0 == "toggle");
                        bool hasToggle = isCheckedOrPressed || isCheckableAct || ia2Checkable || (role == 44);
                        int toggleVal = (isCheckedOrPressed || act0 == "uncheck") ? 1 : 0;

                        items.Add(new CandidateMeta
                        {
                            ComNode = acc,
                            IsAccNode = true,
                            NameLower = nmNorm,
                            LegacyNameLower = nmNorm,
                            HelpLower = descNorm,
                            AutoIdLower = ia2Id,
                            ClassLower = ia2Cls,
                            AccelLower = keyNorm,
                            AriaRoleLower = "",
                            ActNameLower = act0,
                            DefaultActionRaw = rawDef ?? "",
                            AriaProps = string.IsNullOrEmpty(ia2Aria) ? null : ia2Aria,
                            ContainerLabel = ancContainerLabel,
                            ContainerGroupId = curGroupId,
                            SegmentId = segmentId,
                            ControlType = (role == 44) ? UIA_CheckBoxControlTypeId : UIA_ButtonControlTypeId,
                            HasToggle = hasToggle,
                            ToggleVal = toggleVal,
                            Enabled = enabled,
                            Bounds = new NativeWin32.RECT { Left = lx, Top = ly, Right = lx + lw, Bottom = ly + lh },
                            HasBounds = hasLoc,
                            IsOffscreen = isOffscreen,
                            InPlayerBarContainer = inPlayerBarAnc,
                            InPlaylistOrCardContainer = inPlaylistCardAnc
                        });
                        addedSelf = true;
                    }
                    if (childCount <= 0) return;
                }
            }
            catch { if (!addedSelf) return; }

            if (childCount <= 0) return;
            if (childCount <= 360)
            {
                object[] kids = new object[childCount];
                int got;
                if (AccessibleChildren(acc, 0, childCount, kids, out got) == 0 && got > 0)
                {
                    for (int i = 0; i < got; i++)
                    {
                        object k = kids[i];
                        if (k is int && !_domTitleProbeMatched && !string.IsNullOrEmpty(_expectedDomTitleProbe) && accNat != null)
                        {
                            try
                            {
                                string cNm;
                                if (accNat.get_accName(k, out cNm) == 0 && !string.IsNullOrEmpty(cNm) && MightMatchDomProbeFast(cNm))
                                {
                                    int clx = 0, cly = 0, clw = 0, clh = 0;
                                    bool cHasLoc = _probeValidWin && accNat.accLocation(out clx, out cly, out clw, out clh, k) == 0 && clw > 0 && clh > 0;
                                    CheckTextAgainstDomProbe(cNm, cHasLoc, clx, cly, clw, clh);
                                }
                            }
                            catch { }
                        }
                        else if (k != null && !(k is int))
                        {
                            int beforeCount = items.Count;
                            CollectAccButtonsRecursive(k, depth + 1, ref visitedNodes, allowInvisible,
                                ancContainerLabel, inPlayerBarAnc, inPlaylistCardAnc, curGroupId, segmentId, ref nextGroupId,
                                items, strongAnchors, playAnchors);
                            bool retained = false;
                            for (int checkIdx = beforeCount; checkIdx < items.Count; checkIdx++)
                            {
                                if (ReferenceEquals(items[checkIdx].ComNode, k)) { retained = true; break; }
                            }
                            if (!retained) ReleaseCom(k);
                        }
                    }
                }
            }
            else
            {
                // Large playlist container (>360 children): scan head (120, seg=0) + tail (240, seg=1) without index bridging!
                int headCount = 120;
                object[] headKids = new object[headCount];
                int gotHead;
                if (AccessibleChildren(acc, 0, headCount, headKids, out gotHead) == 0 && gotHead > 0)
                {
                    for (int i = 0; i < gotHead; i++)
                    {
                        object k = headKids[i];
                        if (k != null && !(k is int))
                        {
                            int beforeCount = items.Count;
                            CollectAccButtonsRecursive(k, depth + 1, ref visitedNodes, allowInvisible,
                                ancContainerLabel, inPlayerBarAnc, inPlaylistCardAnc, curGroupId, 0, ref nextGroupId,
                                items, strongAnchors, playAnchors);
                            bool retained = false;
                            for (int checkIdx = beforeCount; checkIdx < items.Count; checkIdx++)
                                if (ReferenceEquals(items[checkIdx].ComNode, k)) { retained = true; break; }
                            if (!retained) ReleaseCom(k);
                        }
                    }
                }

                int tailCount = Math.Min(240, childCount - headCount);
                if (tailCount > 0)
                {
                    object[] tailKids = new object[tailCount];
                    int gotTail;
                    if (AccessibleChildren(acc, childCount - tailCount, tailCount, tailKids, out gotTail) == 0 && gotTail > 0)
                    {
                        for (int i = 0; i < gotTail; i++)
                        {
                            object k = tailKids[i];
                            if (k != null && !(k is int))
                            {
                                int beforeCount = items.Count;
                                CollectAccButtonsRecursive(k, depth + 1, ref visitedNodes, allowInvisible,
                                    ancContainerLabel, inPlayerBarAnc, inPlaylistCardAnc, curGroupId, 1, ref nextGroupId,
                                    items, strongAnchors, playAnchors);
                                bool retained = false;
                                for (int checkIdx = beforeCount; checkIdx < items.Count; checkIdx++)
                                    if (ReferenceEquals(items[checkIdx].ComNode, k)) { retained = true; break; }
                                if (!retained) ReleaseCom(k);
                            }
                        }
                    }
                }
            }
        }

        private static CandidateMeta ScanAccWindow(IntPtr topHwnd, IntPtr scanHwnd, NativeWin32.RECT topWinRc, bool topIconic, out bool resolvedLiked, out int totalBtns, out string dbg)
        {
            resolvedLiked = false; totalBtns = 0; dbg = "";
            if (scanHwnd == IntPtr.Zero || !IsWindowResponsive(scanHwnd)) { dbg = "unresponsive"; return null; }

            bool allowInvisible = topIconic || !NativeWin32.IsWindowVisible(topHwnd);
            Guid iidAcc = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");
            object accRoot = null;
            var items = new List<CandidateMeta>();
            var strongAnchors = new List<int>();
            var playAnchors = new List<int>();
            try
            {
                if (NativeWin32.AccessibleObjectFromWindow(scanHwnd, 0xFFFFFFFCu, ref iidAcc, out accRoot) != 0 || accRoot == null)
                    return null;

                int visited = 0;
                CollectAccButtonsRecursive(accRoot, 0, ref visited, allowInvisible, items, strongAnchors, playAnchors);
                bool rootRetained = false;
                for (int i = 0; i < items.Count; i++)
                {
                    if (ReferenceEquals(items[i].ComNode, accRoot)) { rootRetained = true; break; }
                }
                if (!rootRetained) { ReleaseCom(accRoot); accRoot = null; }

                totalBtns = items.Count;
                return SelectBestCandidate(items, strongAnchors, playAnchors, topHwnd, topWinRc, topIconic, out resolvedLiked, out dbg);
            }
            catch (Exception ex)
            {
                for (int i = 0; i < items.Count; i++) { ReleaseCom(items[i].ComNode); items[i].ComNode = null; }
                ReleaseCom(accRoot);
                LogDiagnostic("WARN", "IA2 scan skipped safely: " + ex.Message);
                return null;
            }
        }

        private static void InspectUiaAncestorContainer(object uiaAny, IUIAutomationElement el, CandidateMeta m)
        {
            if (uiaAny == null || el == null || m == null) return;
            IUIAutomationTreeWalker walker = null;
            try
            {
                int hrW = -1;
                if (uiaAny is IUIAutomation2) hrW = ((IUIAutomation2)uiaAny).get_ControlViewWalker(out walker);
                else if (uiaAny is IUIAutomationLegacy) hrW = ((IUIAutomationLegacy)uiaAny).get_ControlViewWalker(out walker);
                if (hrW != 0 || walker == null) return;

                IUIAutomationElement cur = el;
                bool releaseCur = false;
                for (int up = 0; up < 6; up++)
                {
                    IUIAutomationElement parent = null;
                    if (walker.GetParentElement(cur, out parent) != 0 || parent == null)
                        break;
                    if (releaseCur) ReleaseCom(cur);
                    cur = parent;
                    releaseCur = true;

                    string pCls = null, pAid = null, pNm = null, pAriaRole = null;
                    cur.get_CurrentClassName(out pCls);
                    cur.get_CurrentAutomationId(out pAid);
                    cur.get_CurrentName(out pNm);
                    cur.get_CurrentAriaRole(out pAriaRole);

                    bool isBar, isList;
                    string lbl;
                    ClassifyContainerTraits(Norm(pCls), Norm(pAid), Norm(pNm), Norm(pAriaRole), "", out isBar, out isList, out lbl);
                    if (isBar)
                    {
                        m.InPlayerBarContainer = true;
                        m.InPlaylistOrCardContainer = false;
                        m.ContainerLabel = lbl;
                        break;
                    }
                    if (isList && !m.InPlayerBarContainer)
                    {
                        m.InPlaylistOrCardContainer = true;
                        m.ContainerLabel = lbl;
                        break;
                    }
                }
                if (releaseCur) ReleaseCom(cur);
            }
            catch { }
            finally { ReleaseCom(walker); }
        }

        private static void AppendUiaCandidateAtIndex(
            IUIAutomationElementArray arr, int index,
            List<CandidateMeta> items, List<int> strongAnchors, List<int> playAnchors,
            object uiaAny = null, int segmentId = 0)
        {
            IUIAutomationElement el = null;
            if (arr.GetElement(index, out el) != 0 || el == null) return;
            string rawNm = null, rawHelp = null, rawAria = null, rawAid = null, rawCls = null, rawAcc = null, rawRole = null;
            int en = 1, ct = UIA_ButtonControlTypeId, offscreen = 0;
            el.get_CurrentIsEnabled(out en);
            el.get_CurrentControlType(out ct);
            el.get_CurrentIsOffscreen(out offscreen);
            el.get_CurrentName(out rawNm);
            el.get_CurrentAutomationId(out rawAid);
            el.get_CurrentClassName(out rawCls);
            el.get_CurrentHelpText(out rawHelp);
            el.get_CurrentAcceleratorKey(out rawAcc);
            el.get_CurrentAriaRole(out rawRole);
            el.get_CurrentAriaProperties(out rawAria);

            string nmNorm = Norm(rawNm), helpNorm = Norm(rawHelp), aidNorm = Norm(rawAid), clsNorm = Norm(rawCls), accNorm = Norm(rawAcc), roleNorm = Norm(rawRole);
            NativeWin32.RECT brc;
            bool hasBounds = (el.get_CurrentBoundingRectangle(out brc) == 0);
            int bw = brc.Right - brc.Left, bh = brc.Bottom - brc.Top;
            if (!_domTitleProbeMatched && !string.IsNullOrEmpty(_expectedDomTitleProbe))
            {
                if (!string.IsNullOrEmpty(rawNm)) CheckTextAgainstDomProbe(rawNm, hasBounds, brc.Left, brc.Top, bw, bh);
                if (!_domTitleProbeMatched && !string.IsNullOrEmpty(rawHelp)) CheckTextAgainstDomProbe(rawHelp, hasBounds, brc.Left, brc.Top, bw, bh);
            }
            if (IsStrongAnchor(nmNorm, aidNorm) || IsStrongAnchor(helpNorm, clsNorm)) strongAnchors.Add(items.Count);
            else if (IsPlayAnchor(nmNorm, aidNorm) || IsPlayAnchor(helpNorm, clsNorm)) playAnchors.Add(items.Count);

            bool hasTog = false; int togVal = -1; object patObj = null;
            if (el.GetCurrentPattern(UIA_TogglePatternId, out patObj) == 0 && patObj != null)
            {
                var tp = patObj as IUIAutomationTogglePattern;
                if (tp != null && tp.get_CurrentToggleState(out togVal) == 0) hasTog = true;
                ReleaseCom(patObj);
                patObj = null;
            }

            // Also inspect LegacyIAccessiblePattern (LegacyIAccessible.Name, State, Description, DefaultAction)
            string legacyNameNorm = "";
            string legacyDefAct = "";
            if (el.GetCurrentPattern(UIA_LegacyIAccessiblePatternId, out patObj) == 0 && patObj != null)
            {
                try
                {
                    var lp = patObj as IUIAutomationLegacyIAccessiblePattern;
                    if (lp != null)
                    {
                        string lNm = null, lDesc = null, lDef = null;
                        uint lState = 0;
                        if (lp.get_CurrentName(out lNm) == 0 && !string.IsNullOrEmpty(lNm))
                            legacyNameNorm = Norm(lNm);
                        if (string.IsNullOrEmpty(helpNorm) && lp.get_CurrentDescription(out lDesc) == 0 && !string.IsNullOrEmpty(lDesc))
                            helpNorm = Norm(lDesc);
                        if (lp.get_CurrentDefaultAction(out lDef) == 0 && !string.IsNullOrEmpty(lDef))
                            legacyDefAct = lDef.Trim();
                        if (!hasTog && lp.get_CurrentState(out lState) == 0)
                        {
                            bool lChecked = ((lState & 0x10u) != 0) || ((lState & 0x08u) != 0);
                            if (lChecked) { hasTog = true; togVal = 1; }
                            else if (legacyDefAct.Equals("check", StringComparison.OrdinalIgnoreCase) ||
                                     legacyDefAct.Equals("uncheck", StringComparison.OrdinalIgnoreCase))
                            {
                                hasTog = true;
                                togVal = legacyDefAct.Equals("uncheck", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                            }
                        }
                    }
                }
                catch { }
                finally { ReleaseCom(patObj); }
            }

            var cand = new CandidateMeta
            {
                ComNode = el, IsAccNode = false, NameLower = nmNorm, LegacyNameLower = legacyNameNorm, HelpLower = helpNorm,
                AutoIdLower = aidNorm, ClassLower = clsNorm, AccelLower = accNorm, AriaRoleLower = roleNorm,
                ActNameLower = legacyDefAct.ToLowerInvariant(), DefaultActionRaw = legacyDefAct,
                AriaProps = rawAria, ContainerLabel = "", ContainerGroupId = 0, SegmentId = segmentId,
                ControlType = ct, HasToggle = hasTog, ToggleVal = togVal,
                Enabled = en, Bounds = brc, HasBounds = hasBounds, IsOffscreen = (offscreen != 0)
            };

            // Only walk UIA parent chain (1-6 hops) on potential Like candidates so scanning stays blazing fast!
            if (uiaAny != null)
            {
                bool dummyL, dummyR;
                if (EvaluateSemantics(cand, true, out dummyL, out dummyR))
                    InspectUiaAncestorContainer(uiaAny, el, cand);
            }
            items.Add(cand);
        }

        private static CandidateMeta ScanUiaWindow(
            object uiaAny, IntPtr topHwnd, IntPtr scanHwnd, NativeWin32.RECT topWinRc, bool topIconic,
            IUIAutomationCondition condInteractive, out bool resolvedLiked, out int totalBtns, out string dbg)
        {
            resolvedLiked = false; totalBtns = 0; dbg = "";
            if (uiaAny == null || scanHwnd == IntPtr.Zero || !IsWindowResponsive(scanHwnd)) return null;

            IUIAutomationElement root = null;
            IUIAutomationElementArray arr = null;
            var items = new List<CandidateMeta>();
            var strongAnchors = new List<int>();
            var playAnchors = new List<int>();
            try
            {
                int hrElem = -1;
                if (uiaAny is IUIAutomation2) hrElem = ((IUIAutomation2)uiaAny).ElementFromHandle(scanHwnd, out root);
                else if (uiaAny is IUIAutomationLegacy) hrElem = ((IUIAutomationLegacy)uiaAny).ElementFromHandle(scanHwnd, out root);
                if (hrElem != 0 || root == null) { dbg = "uiaRootHr=0x" + hrElem.ToString("X"); return null; }

                if (!_domTitleProbeMatched && !string.IsNullOrEmpty(_expectedDomTitleProbe))
                {
                    try
                    {
                        string rootNm;
                        if (root.get_CurrentName(out rootNm) == 0 && !string.IsNullOrEmpty(rootNm))
                            CheckTextAgainstDomProbe(rootNm, false, 0, 0, 0, 0);
                    }
                    catch { }
                }

                if (root.FindAll(UIA_TreeScope_Descendants, condInteractive, out arr) != 0 || arr == null) { dbg = "uiaFindAllFailed"; return null; }
                int len;
                if (arr.get_Length(out len) != 0 || len <= 0) { dbg = "uiaLen=0"; return null; }
                totalBtns = len;

                if (len <= 640)
                {
                    for (int i = 0; i < len; i++)
                        AppendUiaCandidateAtIndex(arr, i, items, strongAnchors, playAnchors, uiaAny, 0);
                }
                else
                {
                    const int headCount = 260;
                    const int tailCount = 380;
                    for (int i = 0; i < headCount; i++)
                        AppendUiaCandidateAtIndex(arr, i, items, strongAnchors, playAnchors, uiaAny, 0);
                    int tailStart = Math.Max(headCount, len - tailCount);
                    for (int i = tailStart; i < len; i++)
                        AppendUiaCandidateAtIndex(arr, i, items, strongAnchors, playAnchors, uiaAny, 1);
                }

                return SelectBestCandidate(items, strongAnchors, playAnchors, topHwnd, topWinRc, topIconic, out resolvedLiked, out dbg);
            }
            catch (COMException cex)
            {
                for (int i = 0; i < items.Count; i++) { ReleaseCom(items[i].ComNode); items[i].ComNode = null; }
                dbg = "uiaCOM=0x" + cex.ErrorCode.ToString("X");
                _uiaResetRequested = true;
                LogDiagnostic("WARN", "UIA scan COMException (scheduling UIA client reset): " + cex.Message);
                return null;
            }
            catch (Exception ex)
            {
                for (int i = 0; i < items.Count; i++) { ReleaseCom(items[i].ComNode); items[i].ComNode = null; }
                dbg = "uiaErr=" + ex.GetType().Name;
                LogDiagnostic("WARN", "UIA scan error: " + ex.Message);
                return null;
            }
            finally { ReleaseCom(arr); ReleaseCom(root); }
        }

        private static void EnrichWinnerWithBridgedUia(object uiaAny, CandidateMeta winner, ref bool resolvedLiked, ref string debugSummary)
        {
            if (winner == null || !winner.IsAccNode || winner.ComNode == null || !(uiaAny is IUIAutomation2))
                return;

            IUIAutomationElement bridged = null;
            try
            {
                if (((IUIAutomation2)uiaAny).ElementFromIAccessible(winner.ComNode, 0, out bridged) == 0 && bridged != null)
                {
                    bool changed = false;
                    bool conflictDetected = false;
                    object patObj = null;
                    if (bridged.GetCurrentPattern(UIA_TogglePatternId, out patObj) == 0 && patObj != null)
                    {
                        var tp = patObj as IUIAutomationTogglePattern;
                        int togState;
                        if (tp != null && tp.get_CurrentToggleState(out togState) == 0 && (togState == 0 || togState == 1))
                        {
                            // Detect mid-track-transition conflict: e.g. IA2 read act='check' (Off) while bridged UIA read Toggle=On (1)!
                            if ((winner.ActNameLower == "check" && togState == 1) ||
                                (winner.ActNameLower == "uncheck" && togState == 0))
                            {
                                conflictDetected = true;
                            }
                            else
                            {
                                winner.HasToggle = true;
                                if (winner.ToggleVal != togState)
                                {
                                    winner.ToggleVal = togState;
                                    changed = true;
                                }
                            }
                        }
                        ReleaseCom(patObj);
                        patObj = null;
                    }

                    string bName = null;
                    if (string.IsNullOrEmpty(winner.NameLower) && bridged.get_CurrentName(out bName) == 0 && !string.IsNullOrEmpty(bName))
                    {
                        winner.NameLower = Norm(bName);
                        changed = true;
                    }

                    string bAria = null;
                    if (bridged.get_CurrentAriaProperties(out bAria) == 0 && !string.IsNullOrEmpty(bAria))
                    {
                        winner.AriaProps = string.IsNullOrEmpty(winner.AriaProps) ? bAria : (winner.AriaProps + ";" + bAria);
                        changed = true;
                    }

                    string bAid = null;
                    if (string.IsNullOrEmpty(winner.AutoIdLower) && bridged.get_CurrentAutomationId(out bAid) == 0 && !string.IsNullOrEmpty(bAid))
                    {
                        winner.AutoIdLower = Norm(bAid);
                        changed = true;
                    }

                    string bHelp = null;
                    if (string.IsNullOrEmpty(winner.HelpLower) && bridged.get_CurrentHelpText(out bHelp) == 0 && !string.IsNullOrEmpty(bHelp))
                    {
                        winner.HelpLower = Norm(bHelp);
                        changed = true;
                    }

                    if (conflictDetected)
                    {
                        winner.StateReadable = false;
                        debugSummary = string.Format("mode=IA2+UIA_CONFLICT, container='{0}', name='{1}', act='{2}', tog={3}:{4}, aria='{5}', rect={6}, readable=0",
                            winner.ContainerLabel ?? "", winner.NameLower, winner.ActNameLower,
                            winner.HasToggle ? 1 : 0, winner.ToggleVal, winner.AriaProps ?? "", FormatRectCompact(winner.Bounds, winner.HasBounds));
                    }
                    else if (changed)
                    {
                        bool reEvalLiked;
                        bool reEvalReadable;
                        if (EvaluateSemantics(winner, winner.SelectedNearStrong, out reEvalLiked, out reEvalReadable))
                            resolvedLiked = reEvalLiked;
                        debugSummary = string.Format("mode=IA2+UIA, container='{0}', name='{1}', legacyName='{2}', help='{3}', act='{4}', aid='{5}', cls='{6}', tog={7}:{8}, aria='{9}', rect={10}, readable={11}",
                            winner.ContainerLabel ?? "", winner.NameLower, winner.LegacyNameLower ?? "", winner.HelpLower, winner.ActNameLower, winner.AutoIdLower,
                            (winner.ClassLower ?? "").Length > 36 ? winner.ClassLower.Substring(winner.ClassLower.Length - 36) : winner.ClassLower,
                            winner.HasToggle ? 1 : 0, winner.ToggleVal, winner.AriaProps ?? "", FormatRectCompact(winner.Bounds, winner.HasBounds), winner.StateReadable ? 1 : 0);
                    }
                }
            }
            catch { }
            finally { ReleaseCom(bridged); }
        }

        private static void PulseWindowCompositorSilent(IntPtr topHwnd)
        {
            if (topHwnd == IntPtr.Zero || !NativeWin32.IsWindow(topHwnd)) return;
            IntPtr thumb = IntPtr.Zero;
            IntPtr screenDc = IntPtr.Zero, memDc = IntPtr.Zero, hBmp = IntPtr.Zero, oldBmp = IntPtr.Zero;
            try
            {
                // 1) Invisible 1x1 opacity=0 DWM live thumbnail wakes Chromium's WindowOcclusionTrackerWin & Viz compositor
                //    with ZERO window restore, ZERO visibility change, and ZERO focus steal!
                IntPtr hostHwnd = IslandOverlayHwnd;
                if (hostHwnd != IntPtr.Zero && NativeWin32.IsWindow(hostHwnd))
                {
                    if (NativeWin32.DwmRegisterThumbnail(hostHwnd, topHwnd, out thumb) == 0 && thumb != IntPtr.Zero)
                    {
                        var props = new NativeWin32.DWM_THUMBNAIL_PROPERTIES
                        {
                            dwFlags = NativeWin32.DWM_TNP_RECTDESTINATION | NativeWin32.DWM_TNP_OPACITY | NativeWin32.DWM_TNP_VISIBLE,
                            rcDestination = new NativeWin32.RECT { Left = 0, Top = 0, Right = 1, Bottom = 1 },
                            opacity = 0,
                            fVisible = 1,
                            fSourceClientAreaOnly = 0
                        };
                        NativeWin32.DwmUpdateThumbnailProperties(thumb, ref props);
                    }
                }

                // 2) Offscreen 4x4 PW_RENDERFULLCONTENT paint request nudges background renderer frame commit
                screenDc = NativeWin32.GetDC(IntPtr.Zero);
                if (screenDc != IntPtr.Zero)
                {
                    memDc = NativeWin32.CreateCompatibleDC(screenDc);
                    hBmp = NativeWin32.CreateCompatibleBitmap(screenDc, 4, 4);
                    if (memDc != IntPtr.Zero && hBmp != IntPtr.Zero)
                    {
                        oldBmp = NativeWin32.SelectObject(memDc, hBmp);
                        NativeWin32.PrintWindow(topHwnd, memDc, NativeWin32.PW_RENDERFULLCONTENT);
                    }
                }

                Thread.Sleep(150);
            }
            catch { }
            finally
            {
                if (memDc != IntPtr.Zero && oldBmp != IntPtr.Zero) { try { NativeWin32.SelectObject(memDc, oldBmp); } catch { } }
                if (hBmp != IntPtr.Zero) { try { NativeWin32.DeleteObject(hBmp); } catch { } }
                if (memDc != IntPtr.Zero) { try { NativeWin32.DeleteDC(memDc); } catch { } }
                if (screenDc != IntPtr.Zero) { try { NativeWin32.ReleaseDC(IntPtr.Zero, screenDc); } catch { } }
                if (thumb != IntPtr.Zero) { try { NativeWin32.DwmUnregisterThumbnail(thumb); } catch { } }
            }
        }

        private static CandidateMeta FindPlayerBarLikeControl(
            object uiaAny, IntPtr topHwnd, IntPtr renderHwnd, bool isBrowser, string windowTitle,
            bool allowColdWakeRetry, out bool isCurrentlyLiked, out string debugSummary)
        {
            isCurrentlyLiked = false; debugSummary = "";
            if (topHwnd == IntPtr.Zero) { debugSummary = "topHwnd=0"; return null; }

            NativeWin32.RECT winRc;
            if (!NativeWin32.GetWindowRect(topHwnd, out winRc)) winRc = new NativeWin32.RECT();
            bool isIconic = NativeWin32.IsIconic(topHwnd);
            bool isTopVis = NativeWin32.IsWindowVisible(topHwnd);
            _probeTopWinRc = winRc;
            _probeValidWin = !isIconic && isTopVis && (winRc.Right - winRc.Left) >= 200 && (winRc.Bottom - winRc.Top) >= 120;
            _probeIsBrowser = isBrowser;

            var clsSb = new StringBuilder(128);
            NativeWin32.GetClassName(topHwnd, clsSb, 128);
            string winClass = clsSb.ToString();

            IntPtr uwpCoreHwnd = IntPtr.Zero;
            if (winClass == "ApplicationFrameWindow")
            {
                NativeWin32.EnumChildWindows(topHwnd, (ch, lp) =>
                {
                    var ccls = new StringBuilder(128);
                    NativeWin32.GetClassName(ch, ccls, 128);
                    if (ccls.ToString() == "Windows.UI.Core.CoreWindow") { uwpCoreHwnd = ch; return false; }
                    return true;
                }, IntPtr.Zero);
            }

            string lastAttemptDbg = "";
            int maxAttempts = allowColdWakeRetry ? 3 : 1;
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                int renderAccBtns = 0;
                int accBtns = 0;
                string subDbg;
                if (renderHwnd != IntPtr.Zero)
                {
                    var hitAccR = ScanAccWindow(topHwnd, renderHwnd, winRc, isIconic, out isCurrentlyLiked, out renderAccBtns, out subDbg);
                    if (hitAccR != null)
                    {
                        debugSummary = subDbg;
                        // Only bridge to UIA (750-1100ms cross-process overhead!) when IA2 could not read authoritative state!
                        if (!hitAccR.StateReadable)
                            EnrichWinnerWithBridgedUia(uiaAny, hitAccR, ref isCurrentlyLiked, ref debugSummary);
                        return hitAccR;
                    }
                    if (!string.IsNullOrEmpty(subDbg)) lastAttemptDbg = "IA2Render:" + subDbg;
                }
                var hitAccTop = ScanAccWindow(topHwnd, topHwnd, winRc, isIconic, out isCurrentlyLiked, out accBtns, out subDbg);
                if (hitAccTop != null)
                {
                    debugSummary = subDbg;
                    if (!hitAccTop.StateReadable)
                        EnrichWinnerWithBridgedUia(uiaAny, hitAccTop, ref isCurrentlyLiked, ref debugSummary);
                    return hitAccTop;
                }
                if (!string.IsNullOrEmpty(subDbg)) lastAttemptDbg = "IA2Top:" + subDbg;

                int uiaBtns = 0;
                if (uiaAny != null)
                {
                    IUIAutomationCondition cBtn = null, cChk = null, cInter = null;
                    try
                    {
                        if (uiaAny is IUIAutomation2)
                        {
                            var u2 = (IUIAutomation2)uiaAny;
                            u2.CreatePropertyCondition(UIA_ControlTypePropertyId, UIA_ButtonControlTypeId, out cBtn);
                            u2.CreatePropertyCondition(UIA_ControlTypePropertyId, UIA_CheckBoxControlTypeId, out cChk);
                            u2.CreateOrCondition(cBtn, cChk, out cInter);
                        }
                        else if (uiaAny is IUIAutomationLegacy)
                        {
                            var u1 = (IUIAutomationLegacy)uiaAny;
                            u1.CreatePropertyCondition(UIA_ControlTypePropertyId, UIA_ButtonControlTypeId, out cBtn);
                            u1.CreatePropertyCondition(UIA_ControlTypePropertyId, UIA_CheckBoxControlTypeId, out cChk);
                            u1.CreateOrCondition(cBtn, cChk, out cInter);
                        }
                        if (cInter != null)
                        {
                            if (uwpCoreHwnd != IntPtr.Zero)
                            {
                                var hitCore = ScanUiaWindow(uiaAny, topHwnd, uwpCoreHwnd, winRc, isIconic, cInter, out isCurrentlyLiked, out uiaBtns, out subDbg);
                                if (hitCore != null) { debugSummary = "UWPCore+" + subDbg; return hitCore; }
                                if (!string.IsNullOrEmpty(subDbg)) lastAttemptDbg = "UWPCore:" + subDbg;
                            }
                            if (renderHwnd != IntPtr.Zero)
                            {
                                var hitRenderUia = ScanUiaWindow(uiaAny, topHwnd, renderHwnd, winRc, isIconic, cInter, out isCurrentlyLiked, out uiaBtns, out subDbg);
                                if (hitRenderUia != null) { debugSummary = "UIARender+" + subDbg; return hitRenderUia; }
                                if (!string.IsNullOrEmpty(subDbg)) lastAttemptDbg = "UIARender:" + subDbg;
                            }
                            var hitUia = ScanUiaWindow(uiaAny, topHwnd, topHwnd, winRc, isIconic, cInter, out isCurrentlyLiked, out uiaBtns, out subDbg);
                            if (hitUia != null) { debugSummary = subDbg; return hitUia; }
                            if (!string.IsNullOrEmpty(subDbg)) lastAttemptDbg = "UIATop:" + subDbg;
                        }
                    }
                    finally { ReleaseCom(cInter); ReleaseCom(cChk); ReleaseCom(cBtn); }
                }

                if (attempt + 1 < maxAttempts &&
                    ((renderHwnd != IntPtr.Zero && renderAccBtns <= 3) || Math.Max(accBtns, uiaBtns) <= 5))
                {
                    Thread.Sleep(220);
                    continue;
                }
                break;
            }

            debugSummary = string.Format("cls='{0}', iconic={1}, rect={2}x{3}, {4}",
                winClass, isIconic ? 1 : 0, winRc.Right - winRc.Left, winRc.Bottom - winRc.Top, lastAttemptDbg);
            return null;
        }

        private static bool InvokeLikeControlSafe(object uiaAny, CandidateMeta ctrl, out string usedMethod)
        {
            usedMethod = "none";
            if (ctrl == null || ctrl.ComNode == null) return false;
            if (ctrl.IsAccNode)
            {
                // Tier 1: IAccessibleAction::doAction(0) — works silently in background on Electron 32+ / Chromium 130+ (Yandex Music v5, Spotify, Browsers)!
                try
                {
                    var sp = ctrl.ComNode as IComServiceProvider;
                    if (sp != null)
                    {
                        Guid gAcc = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");
                        Guid gAct = new Guid("B70D9F59-3B5A-4DBA-AB9E-22012F607DF5");
                        IntPtr pAct;
                        if (sp.QueryService(ref gAcc, ref gAct, out pAct) == 0 && pAct != IntPtr.Zero)
                        {
                            IAccessibleAction actObj = null;
                            try
                            {
                                actObj = Marshal.GetObjectForIUnknown(pAct) as IAccessibleAction;
                                if (actObj != null)
                                {
                                    int nAct;
                                    if (actObj.nActions(out nAct) == 0 && nAct > 0 && actObj.doAction(0) == 0)
                                    {
                                        usedMethod = "IAccessibleAction.doAction(0:" + (ctrl.ActNameLower ?? "") + ")";
                                        return true;
                                    }
                                }
                            }
                            finally { ReleaseCom(actObj); Marshal.Release(pAct); }
                        }
                    }
                }
                catch (Exception ex) { LogDiagnostic("WARN", "IAccessibleAction.doAction failed: " + ex.Message); }

                // Tier 2: MSAA accDoDefaultAction (fast vtable first, then IDispatch fallback)
                if (!string.IsNullOrEmpty(ctrl.DefaultActionRaw))
                {
                    try
                    {
                        var accNat = ctrl.ComNode as IAccessibleNative;
                        if (accNat != null && accNat.accDoDefaultAction(_boxedChildSelf) == 0)
                        {
                            usedMethod = "MSAA.accDoDefaultAction(" + ctrl.DefaultActionRaw + ")";
                            return true;
                        }
                        ctrl.ComNode.GetType().InvokeMember("accDoDefaultAction", BindingFlags.InvokeMethod, null, ctrl.ComNode, new object[] { 0 });
                        usedMethod = "MSAA.accDoDefaultAction(" + ctrl.DefaultActionRaw + ")";
                        return true;
                    }
                    catch (Exception ex) { LogDiagnostic("WARN", "MSAA accDoDefaultAction failed: " + ex.Message); }
                }

                // Tier 3: Bridge IA2 node into UIA ElementFromIAccessible -> Toggle / Invoke
                if (uiaAny is IUIAutomation2)
                {
                    IUIAutomationElement bridged = null;
                    try
                    {
                        if (((IUIAutomation2)uiaAny).ElementFromIAccessible(ctrl.ComNode, 0, out bridged) == 0 && bridged != null)
                        {
                            object pObj = null;
                            if (bridged.GetCurrentPattern(UIA_TogglePatternId, out pObj) == 0 && pObj is IUIAutomationTogglePattern)
                            {
                                int hr = ((IUIAutomationTogglePattern)pObj).Toggle();
                                ReleaseCom(pObj);
                                if (hr == 0) { usedMethod = "BridgedUIA.Toggle"; return true; }
                            }
                            else ReleaseCom(pObj);

                            pObj = null;
                            if (bridged.GetCurrentPattern(UIA_InvokePatternId, out pObj) == 0 && pObj is IUIAutomationInvokePattern)
                            {
                                int hr = ((IUIAutomationInvokePattern)pObj).Invoke();
                                ReleaseCom(pObj);
                                if (hr == 0) { usedMethod = "BridgedUIA.Invoke"; return true; }
                            }
                            else ReleaseCom(pObj);
                        }
                    }
                    catch { }
                    finally { ReleaseCom(bridged); }
                }
                return false;
            }

            var btn = ctrl.ComNode as IUIAutomationElement;
            if (btn == null) return false;
            object patObj = null;
            try
            {
                if (btn.GetCurrentPattern(UIA_TogglePatternId, out patObj) == 0 && patObj is IUIAutomationTogglePattern)
                {
                    int hr = ((IUIAutomationTogglePattern)patObj).Toggle();
                    ReleaseCom(patObj); patObj = null;
                    if (hr == 0) { usedMethod = "UIA.TogglePattern"; return true; }
                }
                ReleaseCom(patObj); patObj = null;
                if (btn.GetCurrentPattern(UIA_InvokePatternId, out patObj) == 0 && patObj is IUIAutomationInvokePattern)
                {
                    int hr = ((IUIAutomationInvokePattern)patObj).Invoke();
                    ReleaseCom(patObj); patObj = null;
                    if (hr == 0) { usedMethod = "UIA.InvokePattern"; return true; }
                }
                ReleaseCom(patObj); patObj = null;
                if (btn.GetCurrentPattern(UIA_LegacyIAccessiblePatternId, out patObj) == 0 && patObj is IUIAutomationLegacyIAccessiblePattern)
                {
                    int hr = ((IUIAutomationLegacyIAccessiblePattern)patObj).DoDefaultAction();
                    ReleaseCom(patObj); patObj = null;
                    if (hr == 0) { usedMethod = "UIA.LegacyIAccessible"; return true; }
                }
            }
            catch (Exception ex) { LogDiagnostic("WARN", "UIA invoke failed safely: " + ex.Message); }
            finally { ReleaseCom(patObj); }
            return false;
        }

        private static bool SendSilentBackgroundKeyYandex(IntPtr topHwnd, IntPtr renderHwnd)
        {
            if (topHwnd == IntPtr.Zero || !NativeWin32.IsWindow(topHwnd)) return false;
            try
            {
                uint scanF = 0x21;
                IntPtr lDown = new IntPtr((int)((scanF << 16) | 1));
                IntPtr lUp = new IntPtr(unchecked((int)(0xC0000001u | (scanF << 16))));

                // Send to ONE target window only (prefer renderHwnd if alive, otherwise topHwnd) — sending to both double-toggles Like!
                IntPtr target = (renderHwnd != IntPtr.Zero && NativeWin32.IsWindow(renderHwnd)) ? renderHwnd : topHwnd;
                NativeWin32.PostMessage(target, NativeWin32.WM_KEYDOWN, new IntPtr(0x46), lDown);
                Thread.Sleep(20);
                NativeWin32.PostMessage(target, NativeWin32.WM_KEYUP, new IntPtr(0x46), lUp);
                return true;
            }
            catch (Exception ex) { LogDiagnostic("WARN", "Silent background key failed: " + ex.Message); return false; }
        }

        private static object CreateUiaInstanceSafe()
        {
            try
            {
                var uia8 = (IUIAutomation2)(new CUIAutomation8ComObject());
                uia8.put_AutoSetFocus(0);
                uia8.put_ConnectionTimeout(750);
                uia8.put_TransactionTimeout(1100);
                return uia8;
            }
            catch (Exception ex8)
            {
                try
                {
                    var uiaLegacy = (IUIAutomationLegacy)(new CUIAutomationLegacyComObject());
                    LogDiagnostic("INFO", "Initialized legacy CUIAutomation fallback (" + ex8.Message + ")");
                    return uiaLegacy;
                }
                catch (Exception ex1)
                {
                    LogDiagnostic("ERROR", "Both CUIAutomation8 and CUIAutomation init failed: " + ex1.Message);
                    return null;
                }
            }
        }

        private static int ScoreTransportCandidate(CandidateMeta m, string command, List<int> strongAnchors, int selfIdx, NativeWin32.RECT topWinRc, bool validWin, float dpiScale)
        {
            if (m == null || m.Enabled == 0) return int.MinValue;
            string nm = m.NameLower ?? "";
            string help = m.HelpLower ?? "";
            string aid = m.AutoIdLower ?? "";
            string cls = m.ClassLower ?? "";
            string n = string.IsNullOrEmpty(help) ? nm : (nm + " | " + help);
            string idCombo = aid + " | " + cls;

            if (n.Contains("нравится") || n.Contains("like") || n.Contains("dislike") ||
                n.Contains("звук") || n.Contains("громк") || n.Contains("mute") ||
                n.Contains("повтор") || n.Contains("repeat") || n.Contains("случайн") || n.Contains("shuffle") || n.Contains("перемеш") ||
                n.Contains("очеред") || n.Contains("queue") || n.Contains("закрыть") || n.Contains("close") ||
                n.Contains("свернуть") || n.Contains("minimize") || n.Contains("развернуть") || n.Contains("maximize") ||
                n.Contains("настройк") || n.Contains("settings") || n.Contains("поделиться") || n.Contains("share") ||
                n.Contains("поиск") || n.Contains("search") || idCombo.Contains("viberesetbutton") || idCombo.Contains("resetbutton"))
                return int.MinValue;

            if (command == "next")
            {
                bool isNext = idCombo.Contains("skip-forward") || idCombo.Contains("nextbutton") || idCombo.Contains("transportcontrols_next") ||
                              idCombo.Contains("vibeplayercontrols_skipbutton") ||
                              n.Contains("следующ") || n.Contains("наступн") || n.Contains("next song") || n.Contains("next track") || n == "next";
                return isNext ? 5000 : int.MinValue;
            }
            if (command == "prev")
            {
                bool isPrev = idCombo.Contains("skip-back") || idCombo.Contains("previousbutton") || idCombo.Contains("transportcontrols_prev") ||
                              n.Contains("предыдущ") || n.Contains("попередн") || n.Contains("previous song") || n.Contains("previous track") || n == "previous";
                return isPrev ? 5000 : int.MinValue;
            }

            // command == "play": NEVER click Pause, Next Track, or Previous Track!
            if (n == "пауза" || n == "pause" || n.Contains("приостанов") || n.Contains("поставить на паузу") || n == "остановить" || n == "stop" ||
                n.Contains("следующ") || n.Contains("предыдущ") || n.Contains("наступн") || n.Contains("попередн") ||
                n.Contains("next song") || n.Contains("previous song") || n.Contains("next track") || n.Contains("previous track") ||
                nm == "next" || nm == "previous" ||
                idCombo.Contains("skip-forward") || idCombo.Contains("skip-back") || idCombo.Contains("skipbutton") ||
                idCombo.Contains("nextbutton") || idCombo.Contains("previousbutton") || idCombo.Contains("prevbutton"))
                return int.MinValue;

            bool isDedicatedTransportPlayClass =
                cls.Contains("vibeplayercontrols_playbutton") ||
                idCombo.Contains("control-button-playpause") || idCombo.Contains("transportcontrols_play") ||
                ((cls.Contains("basesonatacontrols") || cls.Contains("sonatacontrols") || cls.Contains("playerbardesktop")) &&
                 (nm == "воспроизведение" || nm == "воспроизвести" || nm == "play" || nm == "играть" || idCombo.Contains("playbutton") || idCombo.Contains("playpause")));

            bool isCoverCardPlay = cls.Contains("playbuttonwithcover") || cls.Contains("entitycard") || cls.Contains("card_");

            bool isBarPlay =
                isDedicatedTransportPlayClass ||
                nm == "воспроизведение" || nm == "воспроизвести" || nm == "играть" || nm == "слушать" ||
                nm == "відтворити" || nm == "play" || nm == "playback" || nm == "wiedergabe" || nm == "lecture" ||
                nm == "reproducir" || nm == "oynat" || nm == "odtwórz" ||
                n.StartsWith("воспроизведение |") || n.StartsWith("play |") ||
                idCombo.Contains("play-pause") || idCombo.Contains("playpause") ||
                idCombo.Contains("playbutton") ||
                (cls.Contains("vibeplayerbar") && (n.Contains("воспр") || n.Contains("play") || n.Contains("слушать")));

            bool isVibeStart =
                n.Contains("включить мою волну") || n == "моя волна" || n.Contains("мою волну") ||
                n.Contains("my vibe") || cls.Contains("vibebutton") || cls.Contains("vibeblock_playbutton");

            if (!isBarPlay && !isVibeStart) return int.MinValue;

            int score = isBarPlay ? 6000 : 3400;
            if (isDedicatedTransportPlayClass) score += 5000;
            if (isCoverCardPlay) score -= 4200;

            int minStrong = int.MaxValue;
            for (int s = 0; s < strongAnchors.Count; s++)
            {
                int d = Math.Abs(selfIdx - strongAnchors[s]);
                if (d < minStrong) minStrong = d;
            }
            if (minStrong <= 10) score += 2600 - minStrong * 80;

            if (cls.Contains("sonatacontrols") || cls.Contains("playerbardesktop") || cls.Contains("vibeplayerbar"))
                score += 1800;

            if (validWin && m.HasBounds)
            {
                int winH = Math.Max(1, topWinRc.Bottom - topWinRc.Top);
                float cy = (m.Bounds.Top + m.Bounds.Bottom) * 0.5f;
                float relY = (cy - topWinRc.Top) / (float)winH;
                if (relY >= 0.72f) score += 1600; // Bottom transport bar priority
                else if (relY <= 0.20f) score += 600; // Top transport bar (iTunes/Apple Music)
            }
            return score;
        }

        private static bool InvokeTransportCandidateSafe(object uiaAny, CandidateMeta ctrl, out string usedMethod)
        {
            usedMethod = "none";
            if (ctrl == null || ctrl.ComNode == null) return false;
            if (ctrl.IsAccNode)
            {
                try
                {
                    var sp = ctrl.ComNode as IComServiceProvider;
                    if (sp != null)
                    {
                        Guid gAcc = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");
                        Guid gAct = new Guid("B70D9F59-3B5A-4DBA-AB9E-22012F607DF5");
                        IntPtr pAct;
                        if (sp.QueryService(ref gAcc, ref gAct, out pAct) == 0 && pAct != IntPtr.Zero)
                        {
                            IAccessibleAction actObj = null;
                            try
                            {
                                actObj = Marshal.GetObjectForIUnknown(pAct) as IAccessibleAction;
                                int nAct;
                                if (actObj != null && actObj.nActions(out nAct) == 0 && nAct > 0 && actObj.doAction(0) == 0)
                                {
                                    usedMethod = "IAccessibleAction.doAction(0:" + (ctrl.ActNameLower ?? "press") + ")";
                                    return true;
                                }
                            }
                            finally { ReleaseCom(actObj); Marshal.Release(pAct); }
                        }
                    }
                }
                catch { }

                if (!string.IsNullOrEmpty(ctrl.DefaultActionRaw))
                {
                    try
                    {
                        ctrl.ComNode.GetType().InvokeMember("accDoDefaultAction", BindingFlags.InvokeMethod, null, ctrl.ComNode, new object[] { 0 });
                        usedMethod = "MSAA.accDoDefaultAction(" + ctrl.DefaultActionRaw + ")";
                        return true;
                    }
                    catch { }
                }

                if (uiaAny is IUIAutomation2)
                {
                    IUIAutomationElement bridged = null;
                    try
                    {
                        if (((IUIAutomation2)uiaAny).ElementFromIAccessible(ctrl.ComNode, 0, out bridged) == 0 && bridged != null)
                        {
                            object pObj = null;
                            if (bridged.GetCurrentPattern(UIA_InvokePatternId, out pObj) == 0 && pObj is IUIAutomationInvokePattern)
                            {
                                int hr = ((IUIAutomationInvokePattern)pObj).Invoke();
                                ReleaseCom(pObj);
                                if (hr == 0) { usedMethod = "BridgedUIA.Invoke"; return true; }
                            }
                            else ReleaseCom(pObj);
                        }
                    }
                    catch { }
                    finally { ReleaseCom(bridged); }
                }
                return false;
            }

            var btn = ctrl.ComNode as IUIAutomationElement;
            if (btn == null) return false;
            object patObj = null;
            try
            {
                if (btn.GetCurrentPattern(UIA_InvokePatternId, out patObj) == 0 && patObj is IUIAutomationInvokePattern)
                {
                    int hr = ((IUIAutomationInvokePattern)patObj).Invoke();
                    ReleaseCom(patObj); patObj = null;
                    if (hr == 0) { usedMethod = "UIA.InvokePattern"; return true; }
                }
                ReleaseCom(patObj); patObj = null;
                if (btn.GetCurrentPattern(UIA_LegacyIAccessiblePatternId, out patObj) == 0 && patObj is IUIAutomationLegacyIAccessiblePattern)
                {
                    int hr = ((IUIAutomationLegacyIAccessiblePattern)patObj).DoDefaultAction();
                    ReleaseCom(patObj); patObj = null;
                    if (hr == 0) { usedMethod = "UIA.LegacyIAccessible"; return true; }
                }
                ReleaseCom(patObj); patObj = null;
                if (btn.GetCurrentPattern(UIA_TogglePatternId, out patObj) == 0 && patObj is IUIAutomationTogglePattern)
                {
                    int hr = ((IUIAutomationTogglePattern)patObj).Toggle();
                    ReleaseCom(patObj); patObj = null;
                    if (hr == 0) { usedMethod = "UIA.TogglePattern"; return true; }
                }
            }
            catch { }
            finally { ReleaseCom(patObj); }
            return false;
        }

        public static bool TryInvokeTransportInPlayerWindow(IntPtr topHwnd, IntPtr renderHwnd, string command, out string debugSummary)
        {
            string localDbg = "";
            bool localOk = false;
            if (topHwnd == IntPtr.Zero || !NativeWin32.IsWindow(topHwnd) || !IsWindowResponsive(topHwnd))
            {
                debugSummary = "hwnd_unresponsive";
                return false;
            }
            if (Interlocked.CompareExchange(ref _playWakeInFlight, 1, 0) != 0)
            {
                debugSummary = "already_in_flight";
                return false;
            }

            var done = new ManualResetEvent(false);
            var sta = new Thread(() =>
            {
                object uia = null;
                try
                {
                    uia = CreateUiaInstanceSafe();
                    if (renderHwnd == IntPtr.Zero)
                        renderHwnd = MultiPlayerMediaController.FindRenderWidgetChild(topHwnd);

                    NativeWin32.RECT winRc;
                    if (!NativeWin32.GetWindowRect(topHwnd, out winRc)) winRc = new NativeWin32.RECT();
                    bool iconic = NativeWin32.IsIconic(topHwnd);
                    bool allowInv = iconic || !NativeWin32.IsWindowVisible(topHwnd);
                    int winW = winRc.Right - winRc.Left, winH = winRc.Bottom - winRc.Top;
                    bool validWin = !iconic && winW >= 180 && winH >= 120;
                    float dpi = 1.0f;
                    try { uint wd = NativeWin32.GetDpiForWindow(topHwnd); if (wd >= 72 && wd <= 480) dpi = wd / 96f; } catch { }

                    IntPtr[] targets = (renderHwnd != IntPtr.Zero && renderHwnd != topHwnd)
                        ? new IntPtr[] { renderHwnd, topHwnd }
                        : new IntPtr[] { topHwnd };

                    // 1) Try IA2 / MSAA tree first (fastest & works silently on Electron 32+ Yandex Music v5 / Spotify)
                    Guid iidAcc = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");
                    for (int tIdx = 0; tIdx < targets.Length && !localOk; tIdx++)
                    {
                        IntPtr scanH = targets[tIdx];
                        if (!IsWindowResponsive(scanH)) continue;
                        object accRoot = null;
                        var items = new List<CandidateMeta>();
                        var strong = new List<int>();
                        var play = new List<int>();
                        try
                        {
                            if (NativeWin32.AccessibleObjectFromWindow(scanH, 0xFFFFFFFCu, ref iidAcc, out accRoot) == 0 && accRoot != null)
                            {
                                int vis = 0;
                                CollectAccButtonsRecursive(accRoot, 0, ref vis, allowInv, items, strong, play);
                                bool rootKept = false;
                                for (int i = 0; i < items.Count; i++) if (ReferenceEquals(items[i].ComNode, accRoot)) { rootKept = true; break; }
                                if (!rootKept) { ReleaseCom(accRoot); accRoot = null; }

                                int bestIdx = -1, bestSc = int.MinValue;
                                int promoCloseIdx = -1;
                                for (int k = 0; k < items.Count; k++)
                                {
                                    string cLow = items[k].ClassLower ?? "";
                                    if (cLow.Contains("communicationmodal_closebutton"))
                                        promoCloseIdx = k;
                                    int sc = ScoreTransportCandidate(items[k], command, strong, k, winRc, validWin, dpi);
                                    if (sc > bestSc) { bestSc = sc; bestIdx = k; }
                                }

                                // If an aria-modal promo dialog (CommunicationModal) is blocking the player's DOM on cold launch,
                                // dismiss it silently via IAccessibleAction and immediately re-scan the unlocked player bar!
                                if (bestIdx < 0 && promoCloseIdx >= 0)
                                {
                                    string dismissMethod;
                                    if (InvokeTransportCandidateSafe(uia, items[promoCloseIdx], out dismissMethod))
                                    {
                                        for (int i = 0; i < items.Count; i++) { ReleaseCom(items[i].ComNode); items[i].ComNode = null; }
                                        items.Clear(); strong.Clear(); play.Clear();
                                        ReleaseCom(accRoot); accRoot = null;
                                        Thread.Sleep(360);
                                        if (NativeWin32.AccessibleObjectFromWindow(scanH, 0xFFFFFFFCu, ref iidAcc, out accRoot) == 0 && accRoot != null)
                                        {
                                            int vis2 = 0;
                                            CollectAccButtonsRecursive(accRoot, 0, ref vis2, allowInv, items, strong, play);
                                            bool rk2 = false;
                                            for (int i = 0; i < items.Count; i++) if (ReferenceEquals(items[i].ComNode, accRoot)) { rk2 = true; break; }
                                            if (!rk2) { ReleaseCom(accRoot); accRoot = null; }
                                            for (int k = 0; k < items.Count; k++)
                                            {
                                                int sc = ScoreTransportCandidate(items[k], command, strong, k, winRc, validWin, dpi);
                                                if (sc > bestSc) { bestSc = sc; bestIdx = k; }
                                            }
                                        }
                                    }
                                }

                                if (bestIdx >= 0 && bestSc > 0)
                                {
                                    string used;
                                    localOk = InvokeTransportCandidateSafe(uia, items[bestIdx], out used);
                                    localDbg = string.Format("IA2[{0}] name='{1}' cls='{2}' score={3} => {4}",
                                        used, items[bestIdx].NameLower, items[bestIdx].ClassLower, bestSc, localOk);
                                }
                            }
                        }
                        catch { }
                        finally
                        {
                            for (int i = 0; i < items.Count; i++) { ReleaseCom(items[i].ComNode); items[i].ComNode = null; }
                            ReleaseCom(accRoot);
                        }
                    }

                    // 2) Fallback: CUIAutomation8 InvokePattern scan (covers UWP Media Player, Apple Music, AIMP, Spotify UIA)
                    if (!localOk && uia != null)
                    {
                        IUIAutomationCondition cBtn = null, cChk = null, cInter = null;
                        try
                        {
                            if (uia is IUIAutomation2)
                            {
                                var u2 = (IUIAutomation2)uia;
                                u2.CreatePropertyCondition(UIA_ControlTypePropertyId, UIA_ButtonControlTypeId, out cBtn);
                                u2.CreatePropertyCondition(UIA_ControlTypePropertyId, UIA_CheckBoxControlTypeId, out cChk);
                                u2.CreateOrCondition(cBtn, cChk, out cInter);
                            }
                            else if (uia is IUIAutomationLegacy)
                            {
                                var u1 = (IUIAutomationLegacy)uia;
                                u1.CreatePropertyCondition(UIA_ControlTypePropertyId, UIA_ButtonControlTypeId, out cBtn);
                                u1.CreatePropertyCondition(UIA_ControlTypePropertyId, UIA_CheckBoxControlTypeId, out cChk);
                                u1.CreateOrCondition(cBtn, cChk, out cInter);
                            }

                            for (int tIdx = 0; tIdx < targets.Length && !localOk && cInter != null; tIdx++)
                            {
                                IntPtr scanH = targets[tIdx];
                                if (!IsWindowResponsive(scanH)) continue;
                                IUIAutomationElement root = null;
                                IUIAutomationElementArray arr = null;
                                var items = new List<CandidateMeta>();
                                var strong = new List<int>();
                                var play = new List<int>();
                                try
                                {
                                    int hrE = (uia is IUIAutomation2)
                                        ? ((IUIAutomation2)uia).ElementFromHandle(scanH, out root)
                                        : ((IUIAutomationLegacy)uia).ElementFromHandle(scanH, out root);
                                    if (hrE == 0 && root != null && root.FindAll(UIA_TreeScope_Descendants, cInter, out arr) == 0 && arr != null)
                                    {
                                        int len;
                                        if (arr.get_Length(out len) == 0 && len > 0)
                                        {
                                            int cap = Math.Min(len, 520);
                                            for (int i = 0; i < cap; i++)
                                                AppendUiaCandidateAtIndex(arr, i, items, strong, play);

                                            int bestIdx = -1, bestSc = int.MinValue;
                                            for (int k = 0; k < items.Count; k++)
                                            {
                                                int sc = ScoreTransportCandidate(items[k], command, strong, k, winRc, validWin, dpi);
                                                if (sc > bestSc) { bestSc = sc; bestIdx = k; }
                                            }
                                            if (bestIdx >= 0 && bestSc > 0)
                                            {
                                                string used;
                                                localOk = InvokeTransportCandidateSafe(uia, items[bestIdx], out used);
                                                localDbg = string.Format("UIA[{0}] name='{1}' aid='{2}' score={3} => {4}",
                                                    used, items[bestIdx].NameLower, items[bestIdx].AutoIdLower, bestSc, localOk);
                                            }
                                        }
                                    }
                                }
                                catch { }
                                finally
                                {
                                    for (int i = 0; i < items.Count; i++) { ReleaseCom(items[i].ComNode); items[i].ComNode = null; }
                                    ReleaseCom(arr);
                                    ReleaseCom(root);
                                }
                            }
                        }
                        finally { ReleaseCom(cInter); ReleaseCom(cChk); ReleaseCom(cBtn); }
                    }

                    LogDiagnostic("STAGE:PLAY_WAKE", string.Format("cmd='{0}' hwnd=0x{1:X} ok={2} [{3}]", command, topHwnd.ToInt64(), localOk, localDbg));
                }
                catch (Exception ex)
                {
                    localDbg = "ERR:" + ex.Message;
                }
                finally
                {
                    ReleaseCom(uia);
                    Interlocked.Exchange(ref _playWakeInFlight, 0);
                    done.Set();
                }
            })
            { IsBackground = true, Name = "DynamicIslandPlayWakeSTA" };
            sta.SetApartmentState(ApartmentState.STA);
            sta.Start();
            done.WaitOne(2600);
            debugSummary = localDbg;
            return localOk;
        }

        public static string RunDiagnosticProbe()
        {
            var sb = new StringBuilder();
            object uia = null;
            try
            {
                IntPtr fg0 = NativeWin32.GetForegroundWindow();
                uia = CreateUiaInstanceSafe();
                sb.AppendLine("UIA_READY=" + (uia != null));
                var dummyYm = new MediaSessionSnapshot { AppId = "Яндекс Музыка.exe", DisplayAppName = "Яндекс Музыка", Title = "Probe", Artist = "Probe" };
                string wt; IntPtr rw;
                IntPtr top = MultiPlayerMediaController.FindPlayerWindowSafe(dummyYm, false, true, out wt, out rw);
                if (top != IntPtr.Zero)
                {
                    bool liked; string dbg;
                    var ctrl = FindPlayerBarLikeControl(uia, top, rw, false, wt, true, out liked, out dbg);
                    sb.AppendLine(string.Format("YM_PROBE: found={0} isLiked={1} [{2}]", ctrl != null, liked, dbg));
                    if (ctrl != null) ReleaseCom(ctrl.ComNode);
                }
                else sb.AppendLine("YM_PROBE: window_not_found");
                sb.AppendLine("FG_UNCHANGED=" + (fg0 == NativeWin32.GetForegroundWindow()));
            }
            catch (Exception ex) { sb.AppendLine("ERR: " + ex.Message); }
            finally { ReleaseCom(uia); }
            return sb.ToString();
        }

        private static void StaWorkerLoop()
        {
            object uia = CreateUiaInstanceSafe();
            while (true)
            {
                _wakeEvt.WaitOne(2200);
                if (_uiaResetRequested)
                {
                    _uiaResetRequested = false;
                    ReleaseCom(uia);
                    uia = CreateUiaInstanceSafe();
                }
                FavWorkItem job = null;
                lock (_queueLock)
                {
                    if (_pendingToggle != null) { job = _pendingToggle; _pendingToggle = null; }
                    else if (_pendingSync != null) { job = _pendingSync; _pendingSync = null; }
                }
                if (job == null) continue;
                if (uia == null) uia = CreateUiaInstanceSafe();
                try { ExecuteJobOnSta(uia, job); }
                catch (COMException cex)
                {
                    _uiaResetRequested = true;
                    LogDiagnostic("ERROR", "STA COMException (will reset UIA): " + cex.Message);
                }
                catch (Exception ex) { LogDiagnostic("ERROR", "Unhandled STA job error: " + ex.Message); }
            }
        }

        private static string DescribeWindowState(IntPtr topHwnd)
        {
            if (topHwnd == IntPtr.Zero || !NativeWin32.IsWindow(topHwnd)) return "Missing";
            if (NativeWin32.IsIconic(topHwnd)) return "Minimized";
            if (!NativeWin32.IsWindowVisible(topHwnd)) return "Hidden";
            return (NativeWin32.GetForegroundWindow() == topHwnd) ? "Visible/Foreground" : "Visible/Background";
        }

        private static string ResolveSyncSource(CandidateMeta ctrl, string dbg)
        {
            if (ctrl == null) return "UIA/IA2";
            if (ctrl.IsAccNode)
                return (!string.IsNullOrEmpty(dbg) && dbg.IndexOf("mode=IA2+UIA", StringComparison.OrdinalIgnoreCase) >= 0) ? "IA2+UIA" : "IA2";
            return "UIA";
        }

        private static void ExecuteJobOnSta(object uia, FavWorkItem job)
        {
            var res = new PlayerFavoriteSyncResult
            {
                TrackKey = job.TrackKey,
                Generation = job.Generation,
                IsToggleResult = job.IsToggleAction,
                IsProvisionalFirstPass = job.IsProvisionalFirstPass,
                Source = "UIA/IA2"
            };
            if (job.Generation < Volatile.Read(ref _latestSubmittedGen))
            {
                res.SyncedFromPlayer = false;
                return;
            }
            bool isSpotify, isYandex, isBrowser;
            PlayerFavoriteSupport sup = ClassifyPlayerSupport(job.Snapshot, out isSpotify, out isYandex, out isBrowser);
            string playerLabel = !string.IsNullOrEmpty(job.Snapshot.DisplayAppName) ? job.Snapshot.DisplayAppName : (job.Snapshot.AppId ?? "Unknown");

            if (sup == PlayerFavoriteSupport.Unsupported)
            {
                res.PlayerSupported = false; res.SyncedFromPlayer = false; res.IsLiked = job.ExpectedTargetLiked; res.Source = "Cache";
                if (job.IsToggleAction)
                    LogDiagnostic("STAGE:DETECT", string.Format("Track='{0}' Player='{1}' ({2}) Source=Cache Status={3} (unsupported for UIA/IA2 sync — stored locally)",
                        job.TrackKey, playerLabel, job.Snapshot.AppId, job.ExpectedTargetLiked ? "true" : "false"));
                if (job.Callback != null) job.Callback(res);
                return;
            }

            // Never hammer a freshly-launched Electron player with UIA/IA2 passive scans during its first 3.5s cold boot!
            if (!job.IsToggleAction)
            {
                int launchTick = InstalledMusicPlayerDiscovery.LastPlayerLaunchTick;
                if (launchTick != 0 && unchecked(Environment.TickCount - launchTick) < 3500)
                {
                    res.SyncedFromPlayer = false;
                    if (job.Callback != null) job.Callback(res);
                    return;
                }
            }

            string winTitle; IntPtr renderHwnd;
            IntPtr topHwnd = MultiPlayerMediaController.FindPlayerWindowSafe(job.Snapshot, isSpotify, isYandex, out winTitle, out renderHwnd);
            string winState = DescribeWindowState(topHwnd);

            if (!job.IsToggleAction)
            {
                if (topHwnd == IntPtr.Zero)
                {
                    string missWinSig = "MISS_WIN|" + (job.Snapshot.AppId ?? "") + "|" + job.TrackKey;
                    if (!string.Equals(_lastLoggedPassiveSync, missWinSig, StringComparison.Ordinal))
                    {
                        _lastLoggedPassiveSync = missWinSig;
                        LogDiagnostic("STAGE:DETECT", string.Format(
                            "Track='{0}' Player='{1}' ({2}) WinState=Missing Source=UIA/IA2 Status=unknown (window closed to tray or starting)",
                            job.TrackKey, playerLabel, job.Snapshot.AppId));
                    }
                    res.SyncedFromPlayer = false;
                    if (job.Callback != null) job.Callback(res);
                    return;
                }

                var scanSw = Stopwatch.StartNew();
                string titleProbe = ExtractDomTitleProbe(job.Snapshot.Title);
                string artistProbe = NormProbeText(job.Snapshot.Artist);
                string normWinTitle = NormProbeText(winTitle);
                _expectedDomTitleProbe = titleProbe;
                _expectedDomArtistProbe = artistProbe;
                _domShortTitleSeen = false;
                _domArtistProbeMatched = !string.IsNullOrEmpty(artistProbe) && normWinTitle.Contains(artistProbe);
                _domTitleProbeMatched = !string.IsNullOrEmpty(titleProbe) && titleProbe.Length >= 4 && normWinTitle.Contains(titleProbe);

                bool playerLiked; string dbg;
                var ctrl = FindPlayerBarLikeControl(uia, topHwnd, renderHwnd, isBrowser, winTitle, true, out playerLiked, out dbg);

                bool isChromiumPlayer = isYandex || isSpotify || isBrowser;
                bool isMinOrHidden = NativeWin32.IsIconic(topHwnd) || !NativeWin32.IsWindowVisible(topHwnd);
                bool isForegroundPlayer = (NativeWin32.GetForegroundWindow() == topHwnd);

                // Only pulse DWM/PrintWindow compositor when window is NOT already foreground (minimized, hidden, or occluded behind another app)
                // and DOM title probe did not match yet — never waste time re-scanning a live foreground window!
                if (isChromiumPlayer && !string.IsNullOrEmpty(titleProbe) && !_domTitleProbeMatched &&
                    (isMinOrHidden || !isForegroundPlayer || isBrowser))
                {
                    if (ctrl != null) { ReleaseCom(ctrl.ComNode); ctrl = null; }
                    PulseWindowCompositorSilent(topHwnd);
                    if (renderHwnd == IntPtr.Zero)
                        renderHwnd = MultiPlayerMediaController.FindRenderWidgetChild(topHwnd);

                    var sbFreshTitle = new StringBuilder(256);
                    NativeWin32.GetWindowText(topHwnd, sbFreshTitle, 256);
                    winTitle = sbFreshTitle.ToString();
                    normWinTitle = NormProbeText(winTitle);
                    _domShortTitleSeen = false;
                    _domArtistProbeMatched = !string.IsNullOrEmpty(artistProbe) && normWinTitle.Contains(artistProbe);
                    _domTitleProbeMatched = !string.IsNullOrEmpty(titleProbe) && titleProbe.Length >= 4 && normWinTitle.Contains(titleProbe);

                    ctrl = FindPlayerBarLikeControl(uia, topHwnd, renderHwnd, isBrowser, winTitle, false, out playerLiked, out dbg);
                }

                _expectedDomTitleProbe = null;
                _expectedDomArtistProbe = null;
                scanSw.Stop();

                // Abort if track or generation superseded while scanning!
                if (job.Generation < Volatile.Read(ref _latestSubmittedGen))
                {
                    if (ctrl != null) ReleaseCom(ctrl.ComNode);
                    return;
                }

                string srcLabel = ResolveSyncSource(ctrl, dbg);
                res.Source = srcLabel;

                if (ctrl != null)
                {
                    bool stateReadable = ctrl.StateReadable;
                    ReleaseCom(ctrl.ComNode);

                    if (!stateReadable)
                    {
                        string unrSig = "UNREADABLE|" + (job.Snapshot.AppId ?? "") + "|" + job.TrackKey;
                        if (!string.Equals(_lastLoggedPassiveSync, unrSig, StringComparison.Ordinal))
                        {
                            _lastLoggedPassiveSync = unrSig;
                            LogDiagnostic("STAGE:UNKNOWN", string.Format(
                                "Track='{0}' Player='{1}' ({2}) WinState={3} Source={4} Status=unknown ms={5} (button exposes no readable toggle/aria/text state or mid-transition conflict) [{6}]",
                                job.TrackKey, playerLabel, job.Snapshot.AppId, winState, srcLabel, scanSw.ElapsedMilliseconds, dbg));
                        }
                        res.SyncedFromPlayer = false;
                        if (job.Callback != null) job.Callback(res);
                        return;
                    }

                    // Guard against stale DOM:
                    // 1) Minimized/Hidden/Occluded Chromium window whose AXTree still holds an earlier song;
                    // 2) Browser playing music in a background tab while user views another tab;
                    // 3) Provisional first-pass right after track change (+450ms) before React renders the new song title!
                    bool domStaleForTrack = isChromiumPlayer && !string.IsNullOrEmpty(titleProbe) && !_domTitleProbeMatched &&
                                            (isMinOrHidden || !isForegroundPlayer || isBrowser || job.IsProvisionalFirstPass);
                    if (domStaleForTrack)
                    {
                        string occSig = "DEFERRED|" + winState + "|" + (job.Snapshot.AppId ?? "") + "|" + job.TrackKey;
                        if (!string.Equals(_lastLoggedPassiveSync, occSig, StringComparison.Ordinal))
                        {
                            _lastLoggedPassiveSync = occSig;
                            LogDiagnostic("STAGE:DEFERRED_DOM", string.Format(
                                "Track='{0}' Player='{1}' ({2}) WinState={3} Source={4} Status=unknown ms={5} (DOM title probe '{6}' not yet rendered; preserving cache & retrying) [{7}]",
                                job.TrackKey, playerLabel, job.Snapshot.AppId, winState, srcLabel, scanSw.ElapsedMilliseconds, titleProbe, dbg));
                        }
                        res.SyncedFromPlayer = false;
                        if (job.Callback != null) job.Callback(res);
                        return;
                    }

                    res.SyncedFromPlayer = true;
                    res.IsLiked = playerLiked;
                    string sigLog = job.TrackKey + "|" + playerLiked + "|" + winState + "|" + srcLabel;
                    if (!string.Equals(_lastLoggedPassiveSync, sigLog, StringComparison.Ordinal))
                    {
                        _lastLoggedPassiveSync = sigLog;
                        LogDiagnostic("STAGE:READ", string.Format(
                            "Track='{0}' Player='{1}' ({2}) WinState={3} Source={4} Status={5} ms={6} [{7}]",
                            job.TrackKey, playerLabel, job.Snapshot.AppId, winState, srcLabel, playerLiked ? "true" : "false", scanSw.ElapsedMilliseconds, dbg));
                    }
                    if (job.Callback != null) job.Callback(res);
                }
                else
                {
                    string missCtrlSig = "MISS_CTRL|" + winState + "|" + (job.Snapshot.AppId ?? "") + "|" + job.TrackKey;
                    if (!string.Equals(_lastLoggedPassiveSync, missCtrlSig, StringComparison.Ordinal))
                    {
                        _lastLoggedPassiveSync = missCtrlSig;
                        LogDiagnostic("STAGE:SCAN", string.Format(
                            "Track='{0}' Player='{1}' ({2}) WinState={3} WinTitle='{4}' Source=UIA/IA2 Status=unknown ms={5} (Like control not matched in player bar) [{6}]",
                            job.TrackKey, playerLabel, job.Snapshot.AppId, winState, winTitle, scanSw.ElapsedMilliseconds, dbg));
                    }
                    res.SyncedFromPlayer = false;
                    if (job.Callback != null) job.Callback(res);
                }
                return;
            }

            var toggleSw = Stopwatch.StartNew();
            LogDiagnostic("STAGE:TOGGLE_START", string.Format(
                "Track='{0}' Player='{1}' ({2}) WinState={3} targetLiked={4} hwnd=0x{5:X}",
                job.TrackKey, playerLabel, job.Snapshot.AppId, winState, job.ExpectedTargetLiked ? "true" : "false", topHwnd.ToInt64()));

            if (topHwnd == IntPtr.Zero)
            {
                res.PlayerSupported = false; res.SyncedFromPlayer = false; res.IsLiked = job.ExpectedTargetLiked; res.Source = "Cache";
                LogDiagnostic("STAGE:DETECT", string.Format("Track='{0}' Player='{1}' Source=Cache Status={2} (window unavailable/tray — kept local optimistic state without opening window)",
                    job.TrackKey, playerLabel, job.ExpectedTargetLiked ? "true" : "false"));
                if (job.Callback != null) job.Callback(res);
                return;
            }

            string toggleProbe = ExtractDomTitleProbe(job.Snapshot.Title);
            string toggleArtist = NormProbeText(job.Snapshot.Artist);
            string toggleNormWin = NormProbeText(winTitle);
            _expectedDomTitleProbe = toggleProbe;
            _expectedDomArtistProbe = toggleArtist;
            _domShortTitleSeen = false;
            _domArtistProbeMatched = !string.IsNullOrEmpty(toggleArtist) && toggleNormWin.Contains(toggleArtist);
            _domTitleProbeMatched = !string.IsNullOrEmpty(toggleProbe) && toggleProbe.Length >= 4 && toggleNormWin.Contains(toggleProbe);

            bool curLikedBefore; string beforeDbg;
            var likeCtrl = FindPlayerBarLikeControl(uia, topHwnd, renderHwnd, isBrowser, winTitle, true, out curLikedBefore, out beforeDbg);
            bool beforeDomMatched = _domTitleProbeMatched;
            _expectedDomTitleProbe = null;
            _expectedDomArtistProbe = null;

            // Abort toggle if user skipped to another track while we were scanning!
            if (job.Generation < Volatile.Read(ref _latestSubmittedGen))
            {
                if (likeCtrl != null) ReleaseCom(likeCtrl.ComNode);
                LogDiagnostic("STAGE:TOGGLE_ABORT", "Skipped stale toggle for '" + job.TrackKey + "' (generation superseded, ms=" + toggleSw.ElapsedMilliseconds + ")");
                return;
            }

            bool isWinLive = !NativeWin32.IsIconic(topHwnd) && NativeWin32.IsWindowVisible(topHwnd);
            bool isChromiumLike = isYandex || isSpotify || isBrowser;
            // DOM is live on current track whenever AXTree already contains the current track title (even if hidden/minimized!) or non-Chromium visible window
            bool domIsLive = (!isChromiumLike && isWinLive) ||
                             (string.IsNullOrEmpty(toggleProbe) && isWinLive) ||
                             beforeDomMatched;

            if (likeCtrl != null)
            {
                bool beforeReadable = likeCtrl.StateReadable;
                string beforeSource = ResolveSyncSource(likeCtrl, beforeDbg);
                // Only trust curLikedBefore == ExpectedTargetLiked when the player's DOM is live on the current track AND state is readable!
                if (domIsLive && beforeReadable && curLikedBefore == job.ExpectedTargetLiked)
                {
                    ReleaseCom(likeCtrl.ComNode);
                    res.SyncedFromPlayer = true;
                    res.IsLiked = curLikedBefore;
                    res.Source = beforeSource;
                    _lastLoggedPassiveSync = job.TrackKey + "|" + curLikedBefore + "|" + winState + "|" + beforeSource;
                    LogDiagnostic("STAGE:ALIGNED", string.Format("Track='{0}' Player='{1}' WinState={2} Source={3} Status={4} ms={5} (player already in target state) [{6}]",
                        job.TrackKey, playerLabel, winState, beforeSource, curLikedBefore ? "true" : "false", toggleSw.ElapsedMilliseconds, beforeDbg));
                    if (job.Callback != null) job.Callback(res);
                    return;
                }

                string usedMethod;
                bool invoked = false;
                try { invoked = InvokeLikeControlSafe(uia, likeCtrl, out usedMethod); }
                finally { ReleaseCom(likeCtrl.ComNode); }

                if (invoked)
                {
                    Volatile.Write(ref _lastManualToggleTick, Environment.TickCount);

                    // Always run post-click verification read ~420ms later (open AND minimized/background, without ever restoring window!)
                    bool verifiedLiked = curLikedBefore;
                    bool verifiedReadable = false;
                    bool verifiedDomMatched = domIsLive;
                    bool settled = false;
                    string verifiedDbg = beforeDbg;
                    string verifiedSource = beforeSource;
                    int[] waits = new int[] { 420, 340 };
                    for (int w = 0; w < waits.Length; w++)
                    {
                        Thread.Sleep(waits[w]);
                        if (job.Generation < Volatile.Read(ref _latestSubmittedGen))
                            return;

                        if (!domIsLive && isChromiumLike && w == 0)
                            PulseWindowCompositorSilent(topHwnd);

                        _expectedDomTitleProbe = toggleProbe;
                        _expectedDomArtistProbe = toggleArtist;
                        _domShortTitleSeen = false;
                        _domArtistProbeMatched = !string.IsNullOrEmpty(toggleArtist) && toggleNormWin.Contains(toggleArtist);
                        _domTitleProbeMatched = !string.IsNullOrEmpty(toggleProbe) && toggleProbe.Length >= 4 && toggleNormWin.Contains(toggleProbe);

                        bool vLiked; string vDbg;
                        var checkCtrl = FindPlayerBarLikeControl(uia, topHwnd, renderHwnd, isBrowser, winTitle, false, out vLiked, out vDbg);
                        bool curDomMatched = !isChromiumLike || string.IsNullOrEmpty(toggleProbe) || _domTitleProbeMatched;
                        _expectedDomTitleProbe = null;
                        _expectedDomArtistProbe = null;

                        if (checkCtrl != null)
                        {
                            bool vReadable = checkCtrl.StateReadable;
                            string vSrc = ResolveSyncSource(checkCtrl, vDbg);
                            ReleaseCom(checkCtrl.ComNode);
                            if (vReadable)
                            {
                                verifiedLiked = vLiked;
                                verifiedReadable = true;
                                verifiedDomMatched = curDomMatched;
                                verifiedDbg = vDbg;
                                verifiedSource = vSrc;
                                // Direct state transition (curLikedBefore -> ExpectedTargetLiked) proves the click worked even when minimized/hidden!
                                if (vLiked == job.ExpectedTargetLiked && (domIsLive || curDomMatched || vLiked != curLikedBefore))
                                {
                                    settled = true;
                                    break;
                                }
                            }
                        }
                    }

                    if (settled)
                    {
                        res.SyncedFromPlayer = true;
                        res.IsLiked = verifiedLiked;
                        res.Source = verifiedSource;
                        _lastLoggedPassiveSync = job.TrackKey + "|" + verifiedLiked + "|" + winState + "|" + verifiedSource;
                        LogDiagnostic("STAGE:TOGGLE_VERIFY", string.Format("Track='{0}' Player='{1}' WinState={2} Method={3} Source={4} Status={5} ms={6} (confirmed {7}->{5}) [{8}]",
                            job.TrackKey, playerLabel, winState, usedMethod, verifiedSource, verifiedLiked ? "true" : "false", toggleSw.ElapsedMilliseconds, curLikedBefore ? "true" : "false", verifiedDbg));
                        if (job.Callback != null) job.Callback(res);
                        return;
                    }

                    if (verifiedReadable && (domIsLive || verifiedDomMatched))
                    {
                        // Live player DOM is up to date on the current track and definitively reports real state (click was ignored or reverted)
                        res.SyncedFromPlayer = true;
                        res.IsLiked = verifiedLiked;
                        res.Source = verifiedSource;
                        _lastLoggedPassiveSync = job.TrackKey + "|" + verifiedLiked + "|" + winState + "|" + verifiedSource;
                        LogDiagnostic("STAGE:TOGGLE_VERIFY_REAL", string.Format("Track='{0}' Player='{1}' WinState={2} Method={3} Source={4} Status={5} ms={6} (wanted {7}, player stayed {5}) [{8}]",
                            job.TrackKey, playerLabel, winState, usedMethod, verifiedSource, verifiedLiked ? "true" : "false", toggleSw.ElapsedMilliseconds, job.ExpectedTargetLiked ? "true" : "false", verifiedDbg));
                        if (job.Callback != null) job.Callback(res);
                        return;
                    }

                    // Minimized/occluded Chromium window whose AXTree did not repaint yet after background invoke:
                    // keep user's optimistic toggle intact without overwriting cache with false!
                    res.SyncedFromPlayer = false;
                    res.Source = "Cache";
                    LogDiagnostic("STAGE:TOGGLE_VERIFY_BG", string.Format("Track='{0}' Player='{1}' WinState={2} Method={3} Source=Cache Status=unknown ms={4} (background DOM frozen; kept optimistic target={5}) [{6}]",
                        job.TrackKey, playerLabel, winState, usedMethod, toggleSw.ElapsedMilliseconds, job.ExpectedTargetLiked ? "true" : "false", verifiedDbg));
                    if (job.Callback != null) job.Callback(res);
                    return;
                }
            }

            if (sup == PlayerFavoriteSupport.SupportedUiaAndBgKey && SendSilentBackgroundKeyYandex(topHwnd, renderHwnd))
            {
                Volatile.Write(ref _lastManualToggleTick, Environment.TickCount);
                Thread.Sleep(460);
                if (job.Generation < Volatile.Read(ref _latestSubmittedGen))
                    return;

                if (!domIsLive && isChromiumLike)
                    PulseWindowCompositorSilent(topHwnd);

                _expectedDomTitleProbe = toggleProbe;
                _expectedDomArtistProbe = toggleArtist;
                _domShortTitleSeen = false;
                _domArtistProbeMatched = !string.IsNullOrEmpty(toggleArtist) && toggleNormWin.Contains(toggleArtist);
                _domTitleProbeMatched = !string.IsNullOrEmpty(toggleProbe) && toggleProbe.Length >= 4 && toggleNormWin.Contains(toggleProbe);

                bool afterLiked; string afterDbg;
                var verifyCtrl = FindPlayerBarLikeControl(uia, topHwnd, renderHwnd, isBrowser, winTitle, false, out afterLiked, out afterDbg);
                bool afterDomMatched = !isChromiumLike || string.IsNullOrEmpty(toggleProbe) || _domTitleProbeMatched;
                _expectedDomTitleProbe = null;
                _expectedDomArtistProbe = null;

                if (verifyCtrl != null && verifyCtrl.StateReadable && (domIsLive || afterDomMatched || afterLiked == job.ExpectedTargetLiked))
                {
                    string afterSrc = ResolveSyncSource(verifyCtrl, afterDbg);
                    ReleaseCom(verifyCtrl.ComNode);
                    res.SyncedFromPlayer = true;
                    res.IsLiked = afterLiked;
                    res.Source = afterSrc;
                    _lastLoggedPassiveSync = job.TrackKey + "|" + afterLiked + "|" + winState + "|" + afterSrc;
                    LogDiagnostic("STAGE:KEY_FALLBACK", string.Format("Track='{0}' Player='{1}' WinState={2} Source={3} Status={4} (silent KeyF verified) [{5}]",
                        job.TrackKey, playerLabel, winState, afterSrc, afterLiked ? "true" : "false", afterDbg));
                }
                else
                {
                    if (verifyCtrl != null) ReleaseCom(verifyCtrl.ComNode);
                    res.SyncedFromPlayer = false;
                    res.Source = "Cache";
                    LogDiagnostic("STAGE:KEY_FALLBACK", string.Format("Track='{0}' Player='{1}' WinState={2} Source=Cache Status=unknown (silent KeyF sent; kept optimistic target={3}) [{4}]",
                        job.TrackKey, playerLabel, winState, job.ExpectedTargetLiked ? "true" : "false", afterDbg));
                }
                if (job.Callback != null) job.Callback(res);
                return;
            }

            res.PlayerSupported = false; res.SyncedFromPlayer = false; res.IsLiked = job.ExpectedTargetLiked; res.Source = "Cache";
            LogDiagnostic("STAGE:UNREACHABLE", string.Format("Track='{0}' Player='{1}' ({2}) WinState={3} WinTitle='{4}' Source=Cache Status=unknown (Like control unreachable in background; kept local state) [{5}]",
                job.TrackKey, playerLabel, job.Snapshot.AppId ?? "", winState, winTitle, beforeDbg));
            if (job.Callback != null) job.Callback(res);
        }
    }
    public static class SystemSensors
    {
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageNameW(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

        private static readonly string[] TransientShellClasses = new string[]
        {
            "MultitaskingViewFrame", "XamlExplorerHostIslandWindow", "TaskSwitcherWnd", "TaskSwitcherOverlayWnd",
            "ForegroundStaging", "TaskListThumbnailWnd", "TaskListOverlayWnd", "Shell_InputSwitchTopLevelWindow"
        };

        private static readonly HashSet<string> NonGameProcessBlacklist = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Browsers
            "chrome", "msedge", "opera", "opera_gx", "firefox", "yandex", "browser", "brave", "vivaldi",
            "waterfox", "tor", "arc", "zen", "maxthon", "iexplore", "whale", "thorium", "librewolf", "floorp",
            // Messengers, Voice & Capture Apps
            "discord", "discordptb", "discordcanary", "telegram", "ayugram", "kotatogram", "unigram",
            "whatsapp", "viber", "skype", "slack", "teams", "ms-teams", "zoom", "obs64", "obs32", "streamlabs", "sharex",
            // Video & Audio Players
            "vlc", "mpv", "mpc-hc", "mpc-hc64", "mpc-be", "mpc-be64", "potplayer", "potplayermini", "potplayermini64",
            "kmplayer", "gom", "gom64", "wmplayer", "video.ui", "music.ui", "zunemusic", "microsoft.media.player",
            "yandexmusic", "яндекс музыка", "spotify", "aimp", "foobar2000", "itunes", "applemusic", "winamp", "musicbee",
            // Windows Shell, Terminals, IDEs, Editors, Office & Viewers
            "explorer", "searchhost", "searchapp", "shellexperiencehost", "startmenuexperiencehost", "lockapp",
            "applicationframehost", "systemsettings", "taskmgr", "mmc", "regedit", "cmd", "powershell", "pwsh", "windowsterminal",
            "conhost", "code", "cursor", "windsurf", "antigravity", "devenv", "rider64", "idea64", "pycharm64", "webstorm64",
            "clion64", "goland64", "sublime_text", "notepad", "notepad++", "winword", "excel", "powerpnt", "onenote", "outlook",
            "acrobat", "acrord32", "foxitreader", "sumatrapdf", "mspaint", "paintdotnet", "photoshop", "illustrator", "figma",
            "canva", "blender", "obs", "nvidia share", "nvcontainer", "nvidia overlay", "amdow", "radeonsoftware",
            // Game Launchers / Storefronts
            "steam", "steamwebhelper", "epicgameslauncher", "epicwebhelper", "riotclientux", "riotclientuxrender",
            "riotclientservices", "battle.net", "agent", "galaxyclient", "eadesktop", "eabackgroundservice",
            "ubisoftconnect", "upc", "playnite.desktopapp", "playnite.fullscreenapp",
            // Editors & Self
            "unrealeditor", "ue4editor", "unity", "unityhub", "godot", "dynamicislandwin", "dynamicislandwin_setup", "dinamicisland-setup"
        };

        private static readonly string[] GameInstallPathMarkers = new string[]
        {
            @"\steamapps\common\", @"\steamlibrary\", @"\epic games\", @"\riot games\",
            @"\xboxgames\", @"\windowsapps\", @"\gog galaxy\games\", @"\gog games\",
            @"\ubisoft game launcher\games\", @"\ea games\", @"\origin games\",
            @"\battle.net\", @"\battlenet\", @"\games\", @"\игры\", @"\genshin impact\", @"\honkai", @"\wuthering waves\"
        };

        private static readonly string[] GameEngineWindowClasses = new string[]
        {
            "UnrealWindow", "UnityWndClass", "SDL_app", "GLFW30", "Valve001", "Source2",
            "CryENGINE", "grcWindow", "RiotWindowClass", "LWJGL", "TankWindowClass",
            "Respawn001", "ApexLegends", "CreationEngine", "SkyrimSpecialEdition", "prism", "D3D Window"
        };

        private static readonly string[] GameSiblingSignatures = new string[]
        {
            "UnityPlayer.dll", "GameAssembly.dll", "steam_api64.dll", "steam_api.dll",
            "EOSSDK-Win64-Shipping.dll", "EOSSDK-Win32-Shipping.dll", "nvngx_dlss.dll",
            "amd_fidelityfx_dx12.dll", "amd_fidelityfx_vk.dll", "libxess.dll",
            "bink2w64.dll", "fmodstudio.dll", "AkSoundEngine.dll", "PhysX3_x64.dll",
            "tier0.dll", "engine2.dll", "EasyAntiCheat", "BattlEye"
        };

        private struct CachedPidClassification
        {
            public bool IsKnownBlacklisted;
            public bool HasPositiveGameTraits;
            public string ExePathLower;
            public int CachedAtTick;
        }

        private static readonly object _cacheLock = new object();
        private static readonly Dictionary<uint, CachedPidClassification> _pidCache = new Dictionary<uint, CachedPidClassification>();

        public static string TryQueryProcessPathFast(uint pid, out string procNameNoExt)
        {
            procNameNoExt = "";
            string fullPath = "";
            IntPtr hProc = IntPtr.Zero;
            try
            {
                hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (hProc != IntPtr.Zero)
                {
                    var sb = new StringBuilder(1024);
                    uint sz = (uint)sb.Capacity;
                    if (QueryFullProcessImageNameW(hProc, 0, sb, ref sz) && sz > 0)
                        fullPath = sb.ToString();
                }
            }
            catch { }
            finally
            {
                if (hProc != IntPtr.Zero) CloseHandle(hProc);
            }

            if (!string.IsNullOrEmpty(fullPath))
            {
                try { procNameNoExt = Path.GetFileNameWithoutExtension(fullPath) ?? ""; } catch { }
                return fullPath;
            }

            try
            {
                using (Process pr = Process.GetProcessById((int)pid))
                    procNameNoExt = pr.ProcessName ?? "";
            }
            catch { }
            return "";
        }

        private static bool HasGameFilesInDirectory(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return false;
            try
            {
                string fileName = Path.GetFileName(exePath) ?? "";
                if (fileName.IndexOf("-Win64-Shipping", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    fileName.IndexOf("-WinGDK-Shipping", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;

                string dir = Path.GetDirectoryName(exePath);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;

                for (int i = 0; i < GameSiblingSignatures.Length; i++)
                {
                    string sig = GameSiblingSignatures[i];
                    string p1 = Path.Combine(dir, sig);
                    if (File.Exists(p1) || Directory.Exists(p1)) return true;
                }

                string stem = Path.GetFileNameWithoutExtension(exePath) ?? "";
                if (!string.IsNullOrEmpty(stem) && Directory.Exists(Path.Combine(dir, stem + "_Data")))
                    return true;
                if (dir.IndexOf(@"\binaries\win64", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    dir.IndexOf(@"\binaries\wingdk", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            catch { }
            return false;
        }

        private static CachedPidClassification ClassifyProcessCached(uint pid)
        {
            int now = Environment.TickCount;
            lock (_cacheLock)
            {
                CachedPidClassification existing;
                if (_pidCache.TryGetValue(pid, out existing) && unchecked(now - existing.CachedAtTick) < 45000)
                    return existing;
            }

            string procName;
            string exePath = TryQueryProcessPathFast(pid, out procName);
            string pathLower = (exePath ?? "").ToLowerInvariant();
            string nameTrim = (procName ?? "").Trim();

            bool blacklisted = string.IsNullOrEmpty(nameTrim) || NonGameProcessBlacklist.Contains(nameTrim);
            if (!blacklisted && !string.IsNullOrEmpty(pathLower))
            {
                if (pathLower.Contains(@"\windows\system32\") ||
                    pathLower.Contains(@"\windows\explorer.exe") ||
                    pathLower.Contains(@"\windows\immersivecontrolpanel\") ||
                    pathLower.Contains(@"\program files\google\chrome\") ||
                    pathLower.Contains(@"\program files (x86)\microsoft\edge\") ||
                    pathLower.Contains(@"\appdata\local\discord\") ||
                    pathLower.Contains(@"\appdata\local\programs\yandexmusic\") ||
                    pathLower.Contains(@"\appdata\roaming\spotify\") ||
                    pathLower.Contains(@"\appdata\roaming\telegram desktop\"))
                {
                    blacklisted = true;
                }
            }

            bool positiveGame = false;
            if (!blacklisted)
            {
                for (int i = 0; i < GameInstallPathMarkers.Length; i++)
                {
                    if (pathLower.Contains(GameInstallPathMarkers[i]))
                    {
                        positiveGame = true;
                        break;
                    }
                }
                if (!positiveGame && (nameTrim.Equals("javaw", StringComparison.OrdinalIgnoreCase) || nameTrim.Equals("java", StringComparison.OrdinalIgnoreCase)))
                {
                    if (pathLower.Contains("minecraft") || pathLower.Contains("curseforge") || pathLower.Contains("prismlauncher") || pathLower.Contains("modrinth") || pathLower.Contains("tlauncher") || pathLower.Contains("azul") || pathLower.Contains("adoptium") || pathLower.Contains("runtime"))
                        positiveGame = true;
                }
                if (!positiveGame)
                {
                    positiveGame = HasGameFilesInDirectory(exePath);
                }
            }

            var entry = new CachedPidClassification
            {
                IsKnownBlacklisted = blacklisted,
                HasPositiveGameTraits = positiveGame,
                ExePathLower = pathLower,
                CachedAtTick = now
            };

            lock (_cacheLock)
            {
                if (_pidCache.Count > 256) _pidCache.Clear();
                _pidCache[pid] = entry;
            }
            return entry;
        }

        private static bool IsTransientShellClass(string cls, IntPtr hwnd)
        {
            foreach (string t in TransientShellClasses)
                if (string.Equals(cls, t, StringComparison.Ordinal)) return true;
            if (cls == "ApplicationFrameWindow" || cls == "Windows.UI.Core.CoreWindow")
            {
                var title = new StringBuilder(96);
                NativeWin32.GetWindowText(hwnd, title, 96);
                string tl = title.ToString().ToLowerInvariant();
                if (tl.Contains("task switching") || tl.Contains("task view") || tl.Contains("переключение задач") || tl.Contains("представление задач"))
                    return true;
            }
            return false;
        }

        private static IntPtr _lastFullscreenGameHwnd = IntPtr.Zero;

        private static bool IsLastFullscreenGameStillAlive()
        {
            IntPtr h = _lastFullscreenGameHwnd;
            if (h == IntPtr.Zero) return false;
            if (!NativeWin32.IsWindow(h) || !NativeWin32.IsWindowVisible(h) || NativeWin32.IsIconic(h))
                return false;
            return true;
        }

        public static bool IsTransientShellForeground()
        {
            try
            {
                IntPtr fg = NativeWin32.GetForegroundWindow();
                if (fg == IntPtr.Zero)
                {
                    // When a game closes via Alt+F4 / Quit to Desktop, Windows often leaves GetForegroundWindow() == NULL!
                    // Only treat NULL foreground as transient if the previous game window is still alive OR exclusive D3D is running!
                    int quns = 0;
                    if (NativeWin32.SHQueryUserNotificationState(out quns) == 0 && quns == NativeWin32.QUNS_RUNNING_D3D_FULL_SCREEN)
                        return true;
                    return IsLastFullscreenGameStillAlive();
                }
                var cls = new StringBuilder(128);
                NativeWin32.GetClassName(fg, cls, 128);
                return IsTransientShellClass(cls.ToString(), fg);
            }
            catch { return false; }
        }

        public static bool IsForegroundFullscreenGame(IntPtr ourHwnd, Screen activeScreen, out bool definiteNonGameForeground)
        {
            definiteNonGameForeground = false;
            try
            {
                IntPtr fg = NativeWin32.GetForegroundWindow();
                if (fg == IntPtr.Zero)
                {
                    int quns0 = 0;
                    bool d3dNow = (NativeWin32.SHQueryUserNotificationState(out quns0) == 0 && quns0 == NativeWin32.QUNS_RUNNING_D3D_FULL_SCREEN);
                    if (!d3dNow && !IsLastFullscreenGameStillAlive())
                    {
                        _lastFullscreenGameHwnd = IntPtr.Zero;
                        definiteNonGameForeground = true;
                    }
                    return false;
                }
                if (fg == ourHwnd) return false;

                if (NativeWin32.IsIconic(fg))
                {
                    definiteNonGameForeground = true;
                    return false;
                }

                var clsSb = new StringBuilder(128);
                NativeWin32.GetClassName(fg, clsSb, 128);
                string cls = clsSb.ToString();

                if (IsTransientShellClass(cls, fg)) return false;

                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd")
                {
                    definiteNonGameForeground = true;
                    return false;
                }

                uint pid;
                NativeWin32.GetWindowThreadProcessId(fg, out pid);
                if (pid == 0) return false;

                CachedPidClassification info = ClassifyProcessCached(pid);
                if (info.IsKnownBlacklisted)
                {
                    definiteNonGameForeground = true;
                    return false;
                }

                if ((cls.StartsWith("Chrome_WidgetWin", StringComparison.Ordinal) || cls == "MozillaWindowClass") && !info.HasPositiveGameTraits)
                {
                    definiteNonGameForeground = true;
                    return false;
                }

                int quns = 0;
                bool isExclusiveD3d = (NativeWin32.SHQueryUserNotificationState(out quns) == 0 && quns == NativeWin32.QUNS_RUNNING_D3D_FULL_SCREEN);

                NativeWin32.RECT rc;
                bool coversMonitor = false;
                if (NativeWin32.GetWindowRect(fg, out rc))
                {
                    // Use MonitorFromWindow + GetMonitorInfo to get actual current display resolution
                    // (Screen.Bounds is cached at startup and wrong after game resolution changes)
                    IntPtr hMon = NativeWin32.MonitorFromWindow(fg, NativeWin32.MONITOR_DEFAULTTONEAREST);
                    NativeWin32.MONITORINFO mi = new NativeWin32.MONITORINFO();
                    mi.cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeWin32.MONITORINFO));
                    if (hMon != IntPtr.Zero && NativeWin32.GetMonitorInfo(hMon, ref mi))
                    {
                        NativeWin32.RECT b = mi.rcMonitor;
                        coversMonitor = (rc.Left <= b.Left + 2 && rc.Top <= b.Top + 2 && rc.Right >= b.Right - 2 && rc.Bottom >= b.Bottom - 2);
                    }
                    else if (activeScreen != null)
                    {
                        Rectangle b = activeScreen.Bounds;
                        coversMonitor = (rc.Left <= b.Left + 2 && rc.Top <= b.Top + 2 && rc.Right >= b.Right - 2 && rc.Bottom >= b.Bottom - 2);
                    }
                }

                // Never let a stale QUNS_RUNNING_D3D_FULL_SCREEN flag lock fullscreen mode on non-fullscreen / windowed apps!
                if (!coversMonitor)
                {
                    definiteNonGameForeground = true;
                    return false;
                }

                for (int i = 0; i < GameEngineWindowClasses.Length; i++)
                {
                    if (cls.IndexOf(GameEngineWindowClasses[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _lastFullscreenGameHwnd = fg;
                        return true;
                    }
                }

                if (info.HasPositiveGameTraits || isExclusiveD3d)
                {
                    _lastFullscreenGameHwnd = fg;
                    return true;
                }

                definiteNonGameForeground = true;
                return false;
            }
            catch { return false; }
        }

        private static readonly HashSet<string> MessengerMediaViewerStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "telegram", "ayugram", "kotatogram", "unigram", "64gram", "forkgram", "whatsapp", "viber"
        };

        private static readonly HashSet<string> FullscreenVideoCapableStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "chrome", "msedge", "firefox", "opera", "opera_gx", "yandex", "browser", "brave", "vivaldi",
            "arc", "zen", "waterfox", "thorium", "librewolf", "floorp", "whale",
            "vlc", "mpv", "mpvnet", "ffplay", "mpc-hc", "mpc-hc64", "mpc-be", "mpc-be64", "potplayer", "potplayermini",
            "potplayermini64", "kmplayer", "gom", "gom64", "wmplayer", "video.ui", "zunevideo",
            "microsoft.media.player", "smplayer", "acgplayer", "screenbox", "applicationframehost",
            "telegram", "ayugram", "kotatogram", "unigram", "64gram", "forkgram", "discord", "vesktop"
        };

        private static int CountVisibleTopWindowsForProcess(uint targetPid)
        {
            if (targetPid == 0) return 0;
            int cnt = 0;
            try
            {
                NativeWin32.EnumWindows((hWnd, lParam) =>
                {
                    if (!NativeWin32.IsWindowVisible(hWnd) || NativeWin32.IsIconic(hWnd)) return true;
                    uint wPid;
                    NativeWin32.GetWindowThreadProcessId(hWnd, out wPid);
                    if (wPid != targetPid) return true;
                    NativeWin32.RECT r;
                    if (NativeWin32.GetWindowRect(hWnd, out r) && (r.Right - r.Left) >= 200 && (r.Bottom - r.Top) >= 160)
                        cnt++;
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return cnt;
        }

        private static bool WindowTitleIndicatesVideo(IntPtr hwnd)
        {
            var sb = new StringBuilder(256);
            NativeWin32.GetWindowText(hwnd, sb, 256);
            string t = sb.ToString().Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(t)) return false;
            return t.Contains("youtube") || t.Contains("twitch") || t.Contains("кинопоиск") || t.Contains("kinopoisk") ||
                   t.Contains("rutube") || t.Contains("vk видео") || t.Contains("vk video") || t.Contains("netflix") ||
                   t.Contains("plex") || t.Contains("jellyfin") || t.Contains("media viewer") || t.Contains("просмотр медиа") ||
                   t.Contains("медиаплеер") || t.Contains("кино и тв") || t.Contains("movies & tv") ||
                   t.EndsWith(".mp4", StringComparison.Ordinal) || t.EndsWith(".mkv", StringComparison.Ordinal) ||
                   t.EndsWith(".webm", StringComparison.Ordinal) || t.EndsWith(".avi", StringComparison.Ordinal) ||
                   t.EndsWith(".mov", StringComparison.Ordinal);
        }

        public static bool IsUniversalVideoPlaying(IntPtr ourHwnd, Screen activeScreen, CoreAudioBridge audio)
        {
            try
            {
                // 1) SMTC explicitly reports active video playback (YouTube, Twitch, Kinopoisk, VK, Windows Media Player, Movies & TV, VLC, etc.)
                if (MultiPlayerMediaController.SmtcVideoPlayingNow)
                    return true;

                bool localVideoAudio = false;
                bool browserAudio = false;
                HashSet<uint> activeAudioPids = null;
                if (audio != null)
                    audio.CheckActiveVideoAndBrowserAudio(out localVideoAudio, out browserAudio, out activeAudioPids);

                // 2) Dedicated local video player (VLC, MPV, PotPlayer, MPC-HC/BE, WMP, Movies & TV) has an active CoreAudio stream
                if (localVideoAudio)
                    return true;

                // 3) Fullscreen borderless / native video detection on the Island's monitor (Telegram Desktop Media Viewer, Browsers, Discord, Video Players)
                IntPtr fg = NativeWin32.GetForegroundWindow();
                if (fg != IntPtr.Zero && fg != ourHwnd && !NativeWin32.IsIconic(fg) && NativeWin32.IsWindowVisible(fg))
                {
                    NativeWin32.RECT rc;
                    if (NativeWin32.GetWindowRect(fg, out rc))
                    {
                        IntPtr hMonFg = NativeWin32.MonitorFromWindow(fg, NativeWin32.MONITOR_DEFAULTTONEAREST);
                        IntPtr hMonIsland = (ourHwnd != IntPtr.Zero) ? NativeWin32.MonitorFromWindow(ourHwnd, NativeWin32.MONITOR_DEFAULTTONEAREST) : IntPtr.Zero;
                        bool sameMonitor = (hMonIsland == IntPtr.Zero || hMonFg == IntPtr.Zero || hMonFg == hMonIsland);

                        NativeWin32.RECT monRc;
                        NativeWin32.RECT workRc;
                        var mi = new NativeWin32.MONITORINFO();
                        mi.cbSize = (uint)Marshal.SizeOf(typeof(NativeWin32.MONITORINFO));
                        if (hMonFg != IntPtr.Zero && NativeWin32.GetMonitorInfo(hMonFg, ref mi))
                        {
                            monRc = mi.rcMonitor;
                            workRc = mi.rcWork;
                        }
                        else if (activeScreen != null)
                        {
                            Rectangle b = activeScreen.Bounds;
                            Rectangle w = activeScreen.WorkingArea;
                            monRc = new NativeWin32.RECT { Left = b.Left, Top = b.Top, Right = b.Right, Bottom = b.Bottom };
                            workRc = new NativeWin32.RECT { Left = w.Left, Top = w.Top, Right = w.Right, Bottom = w.Bottom };
                        }
                        else
                        {
                            return false;
                        }

                        bool coversFullMonitor = sameMonitor &&
                            (rc.Left <= monRc.Left + 2 && rc.Top <= monRc.Top + 2 &&
                             rc.Right >= monRc.Right - 2 && rc.Bottom >= monRc.Bottom - 2);

                        if (coversFullMonitor)
                        {
                            uint pid;
                            NativeWin32.GetWindowThreadProcessId(fg, out pid);
                            if (pid != 0)
                            {
                                string pName;
                                TryQueryProcessPathFast(pid, out pName);

                                // Resolve UWP ApplicationFrameHost child process (e.g. Microsoft.Media.Player / Video.UI / Unigram)
                                uint childUwpPid = 0;
                                string childUwpName = "";
                                if (string.Equals(pName, "applicationframehost", StringComparison.OrdinalIgnoreCase))
                                {
                                    NativeWin32.EnumChildWindows(fg, (chHwnd, lp) =>
                                    {
                                        uint cPid;
                                        NativeWin32.GetWindowThreadProcessId(chHwnd, out cPid);
                                        if (cPid != 0 && cPid != pid)
                                        {
                                            childUwpPid = cPid;
                                            TryQueryProcessPathFast(cPid, out childUwpName);
                                            return false;
                                        }
                                        return true;
                                    }, IntPtr.Zero);
                                    if (!string.IsNullOrEmpty(childUwpName)) pName = childUwpName;
                                }

                                if (!string.IsNullOrEmpty(pName) && FullscreenVideoCapableStems.Contains(pName))
                                {
                                    bool fgPidHasAudio = activeAudioPids != null &&
                                        (activeAudioPids.Contains(pid) || (childUwpPid != 0 && activeAudioPids.Contains(childUwpPid)));

                                    // A) Dedicated desktop / UWP video players in fullscreen (even if muted or paused)
                                    if (CoreAudioBridge.VideoPlayerProcessStems.Contains(pName))
                                        return true;

                                    // B) Telegram Desktop / AyuGram / Unigram fullscreen borderless Media Viewer overlay:
                                    //    Normal maximized chat covers rcWork (leaving taskbar visible), whereas fullscreen Media Viewer covers rcMonitor!
                                    //    If taskbar is auto-hidden (rcWork == rcMonitor), check active audio, secondary overlay window, or Media viewer title.
                                    if (MessengerMediaViewerStems.Contains(pName))
                                    {
                                        bool taskbarNormallyVisible =
                                            (workRc.Bottom < monRc.Bottom - 2) || (workRc.Top > monRc.Top + 2) ||
                                            (workRc.Left > monRc.Left + 2) || (workRc.Right < monRc.Right - 2);
                                        if (taskbarNormallyVisible || fgPidHasAudio || CountVisibleTopWindowsForProcess(pid) >= 2 || WindowTitleIndicatesVideo(fg))
                                            return true;
                                    }

                                    // C) Fullscreen Browsers & Discord streams/video
                                    if (fgPidHasAudio || browserAudio || MultiPlayerMediaController.SmtcBrowserPlayingNow || WindowTitleIndicatesVideo(fg))
                                        return true;
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return false;
        }
    }

    internal static class NativeWin32
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

        [DllImport("kernel32.dll", EntryPoint = "CloseHandle", SetLastError = true)]
        public static extern bool CloseHandleNative(IntPtr hObject);

        public static IntPtr OpenProcessLimited(uint pid)
        {
            return OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        }

        [DllImport("ole32.dll")]
        public static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

        public const uint MONITOR_DEFAULTTONEAREST = 2;

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct MONITORINFO
        {
            public uint cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        public const int GWL_EXSTYLE = -20;
        public const int GWLP_HWNDPARENT = -8;
        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const uint DWM_TNP_RECTDESTINATION = 0x00000001;
        public const uint DWM_TNP_RECTSOURCE = 0x00000002;
        public const uint DWM_TNP_OPACITY = 0x00000004;
        public const uint DWM_TNP_VISIBLE = 0x00000008;
        public const uint DWM_TNP_SOURCECLIENTAREAONLY = 0x00000010;

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct DWM_THUMBNAIL_PROPERTIES
        {
            public uint dwFlags;
            public RECT rcDestination;
            public RECT rcSource;
            public byte opacity;
            public int fVisible;
            public int fSourceClientAreaOnly;
        }

        [DllImport("dwmapi.dll")] public static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
        [DllImport("dwmapi.dll")] public static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] public static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out SIZE size);
        [DllImport("dwmapi.dll")] public static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref DWM_THUMBNAIL_PROPERTIES props);
        public const byte AC_SRC_OVER = 0x00;
        public const byte AC_SRC_ALPHA = 0x01;
        public const int ULW_ALPHA = 0x00000002;
        public const byte VK_MEDIA_NEXT_TRACK = 0xB0;
        public const byte VK_MEDIA_PREV_TRACK = 0xB1;
        public const byte VK_MEDIA_PLAY_PAUSE = 0xB3;
        public const int VK_LCONTROL = 0xA2;
        public const byte VK_MENU = 0x12;
        public const uint KEYEVENTF_KEYUP = 0x0002;
        public const int SW_SHOWMAXIMIZED = 3;
        public const int SW_SHOW = 5;
        public const int SW_SHOWMINNOACTIVE = 7;
        public const int SW_RESTORE = 9;
        public const uint SWP_SHOWWINDOW = 0x0040;
        public const uint WPF_RESTORETOMAXIMIZED = 0x0002;
        public const uint WM_ACTIVATE = 0x0006;
        public const uint WM_NCACTIVATE = 0x0086;
        public const uint SND_PURGE = 0x0040;
        public const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
        public const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;

        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPLACEMENT
        {
            public int length;
            public uint flags;
            public uint showCmd;
            public POINT ptMinPosition;
            public POINT ptMaxPosition;
            public RECT rcNormalPosition;
        }

        [DllImport("user32.dll")] public static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);
        [DllImport("user32.dll")] public static extern bool SetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("oleacc.dll")] public static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint dwId, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppvObject);

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; public POINT(int x, int y) { this.x = x; this.y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; public SIZE(int cx, int cy) { this.cx = cx; this.cy = cy; } }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)] public struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)] public struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct UPDATELAYEREDWINDOWINFO
        {
            public int cbSize;
            public IntPtr hdcDst;
            public IntPtr pptDst;
            public IntPtr psize;
            public IntPtr hdcSrc;
            public IntPtr pptSrc;
            public uint crKey;
            public IntPtr pblend;
            public uint dwFlags;
            public IntPtr prcDirty;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DEVMODEW
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public ushort dmSpecVersion;
            public ushort dmDriverVersion;
            public ushort dmSize;
            public ushort dmDriverExtra;
            public uint dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public uint dmDisplayOrientation;
            public uint dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public ushort dmLogPixels;
            public uint dmBitsPerPel;
            public uint dmPelsWidth;
            public uint dmPelsHeight;
            public uint dmDisplayFlags;
            public uint dmDisplayFrequency;
            public uint dmICMMethod;
            public uint dmICMIntent;
            public uint dmMediaType;
            public uint dmDitherType;
            public uint dmReserved1;
            public uint dmReserved2;
            public uint dmPanningWidth;
            public uint dmPanningHeight;
        }

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);
        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)] public static extern bool UpdateLayeredWindowIndirect(IntPtr hwnd, ref UPDATELAYEREDWINDOWINFO pULWInfo);
        [DllImport("winmm.dll", ExactSpelling = true)] public static extern uint timeBeginPeriod(uint uPeriod);
        [DllImport("winmm.dll", ExactSpelling = true)] public static extern uint timeEndPeriod(uint uPeriod);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettingsW(string lpszDeviceName, int iModeNum, ref DEVMODEW lpDevMode);

        public static bool TryEnableDwmRoundedCorners(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            try
            {
                if (Environment.OSVersion.Version.Major >= 10 && Environment.OSVersion.Version.Build >= 22000)
                {
                    int pref = 2; // DWMWCP_ROUND
                    return DwmSetWindowAttribute(hwnd, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref pref, sizeof(int)) == 0;
                }
            }
            catch { }
            return false;
        }

        public static void BeginNativeCaptionDrag(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                ReleaseCapture();
                SendMessage(hwnd, 0x00A1 /* WM_NCLBUTTONDOWN */, new IntPtr(2 /* HTCAPTION */), IntPtr.Zero);
            }
            catch { }
        }

        public static int GetMonitorRefreshRateHz(string deviceName)
        {
            try
            {
                var dm = new DEVMODEW();
                dm.dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODEW));
                if (EnumDisplaySettingsW(deviceName, -1 /* ENUM_CURRENT_SETTINGS */, ref dm) && dm.dmDisplayFrequency >= 48 && dm.dmDisplayFrequency <= 360)
                    return (int)dm.dmDisplayFrequency;
            }
            catch { }
            return 60;
        }
        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll", ExactSpelling = true)] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)] public static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)] public static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll", ExactSpelling = true)] public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)] public static extern bool DeleteObject(IntPtr hObject);
        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)] public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int cx, int cy);
        [DllImport("kernel32.dll", EntryPoint = "RtlZeroMemory", SetLastError = false)] public static extern void ZeroMemory(IntPtr dest, IntPtr size);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
        [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        public const uint WM_KEYDOWN = 0x0100;
        public const uint WM_CHAR = 0x0102;
        public const byte VK_SHIFT = 0x10;
        public const int SW_SHOWNOACTIVATE = 4;
        public const uint PW_RENDERFULLCONTENT = 0x00000002;
        public const uint SND_ASYNC = 0x0001;
        public const uint SND_NODEFAULT = 0x0002;
        public const uint SND_FILENAME = 0x00020000;
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        public const int SRCCOPY = 0x00CC0020;
        [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);
        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)] public static extern IntPtr CreateCompatibleBitmap(IntPtr hDC, int nWidth, int nHeight);
        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)] public static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight, IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);
        [DllImport("winmm.dll", EntryPoint = "mciSendStringW", CharSet = CharSet.Unicode)] public static extern int mciSendString(string command, StringBuilder buffer, int bufferSize, IntPtr hwndCallback);
        [DllImport("winmm.dll", EntryPoint = "PlaySoundW", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool PlaySound(string pszSound, IntPtr hmod, uint fdwSound);
        [DllImport("kernel32.dll", EntryPoint = "GetShortPathNameW", CharSet = CharSet.Unicode, SetLastError = true)] public static extern uint GetShortPathName(string lpszLongPath, StringBuilder lpszShortPath, uint cchBuffer);
        [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);
        public const uint WM_KEYUP = 0x0101;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOOWNERZORDER = 0x0200;
        public const int WM_WINDOWPOSCHANGING = 0x0046;
        public const uint WM_APPCOMMAND = 0x0319;
        public const int APPCOMMAND_MEDIA_PLAY_PAUSE = 14;
        public const int APPCOMMAND_MEDIA_PLAY = 46;
        public const int APPCOMMAND_MEDIA_NEXTTRACK = 11;
        public const int APPCOMMAND_MEDIA_PREVIOUSTRACK = 12;
        public const uint GW_HWNDPREV = 3;
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] public static extern IntPtr GetThreadDesktop(uint dwThreadId);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool GetUserObjectInformationW(IntPtr hObj, int nIndex, StringBuilder pvInfo, int nLength, out int lpnLengthNeeded);

        public static string GetCurrentDesktopNameSafe()
        {
            try
            {
                IntPtr hDesk = GetThreadDesktop(GetCurrentThreadId());
                if (hDesk != IntPtr.Zero)
                {
                    var sb = new StringBuilder(128);
                    int needed;
                    if (GetUserObjectInformationW(hDesk, 2 /* UOI_NAME */, sb, sb.Capacity * 2, out needed) && sb.Length > 0)
                    {
                        var clean = new StringBuilder();
                        foreach (char ch in sb.ToString())
                            clean.Append(char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' ? ch : '_');
                        return clean.ToString();
                    }
                }
            }
            catch { }
            return "Default";
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }
        public static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern uint RegisterWindowMessageW(string lpString);
        public static readonly uint WM_DI_SHUTDOWN = RegisterWindowMessageW("DynamicIslandWin_GracefulShutdown_v3");
        public static readonly uint WM_DI_ACTIVATE = RegisterWindowMessageW("DynamicIslandWin_ActivateExpand_v3");
        public static readonly uint WM_DI_TRIGGER_PLAY = RegisterWindowMessageW("DynamicIslandWin_TriggerPlay_v3");
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_ASYNCWINDOWPOS = 0x4000;
        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int MA_NOACTIVATE = 3;
        public const int VK_TAB = 0x09;
        public static bool IsAltTabHeld()
        {
            return ((GetAsyncKeyState(VK_MENU) & 0x8000) != 0) || ((GetAsyncKeyState(VK_TAB) & 0x8000) != 0);
        }
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr hWnd, bool fAltTab);
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int dwProcessId);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS sps);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
        public const int WM_HOTKEY = 0x0312;
        public const int WM_CLIPBOARDUPDATE = 0x031D;
        public const int WM_POWERBROADCAST = 0x0218;
        public const int WM_DISPLAYCHANGE = 0x007E;
        public const int WM_DPICHANGED = 0x02E0;
        public const int PBT_APMSUSPEND = 0x0004;
        public const int PBT_APMRESUMEAUTOMATIC = 0x0012;
        public const int PBT_APMRESUMESUSPEND = 0x0007;
        public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
        public static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

        public delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hWinEventHook);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);
        [DllImport("shcore.dll")] public static extern int SetProcessDpiAwareness(int awareness);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);

        public static void EnablePerMonitorDpiV2()
        {
            try { if (SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2)) return; } catch { }
            try { if (SetProcessDpiAwareness(2) == 0) return; } catch { }
            try { SetProcessDPIAware(); } catch { }
        }
        public const uint MOD_ALT = 0x0001;
        public const uint VK_SPACE = 0x20;
        public const int HOTKEY_ID_ISLAND = 0x4449;
        public const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;

        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int pquns);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("powrprof.dll", SetLastError = true)] public static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

        public static bool IsModifierHeldForGhostExit()
        {
            return ((GetAsyncKeyState(VK_LCONTROL) & 0x8000) != 0) || ((GetAsyncKeyState(VK_MENU) & 0x8000) != 0);
        }

        public static void SendMediaKey(byte vk) { keybd_event(vk, 0, 0, UIntPtr.Zero); keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero); }
        public static void SendHardwareKey(byte vk, byte scanCode, bool keyUp)
        {
            keybd_event(vk, scanCode, keyUp ? KEYEVENTF_KEYUP : 0u, UIntPtr.Zero);
        }

        public static bool IsLCtrlPressed()
        {
            return (GetAsyncKeyState(VK_LCONTROL) & 0x8000) != 0;
        }

        public static bool ForceForegroundWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || !IsWindow(hWnd)) return false;
            try
            {
                WINDOWPLACEMENT wp = new WINDOWPLACEMENT();
                wp.length = Marshal.SizeOf(typeof(WINDOWPLACEMENT));
                bool hasWp = GetWindowPlacement(hWnd, ref wp);

                // Strictly async ShowWindowAsync so we NEVER block or deadlock a booting/busy Electron UI thread!
                if (IsIconic(hWnd))
                {
                    int restoreCmd = (hasWp && (wp.flags & WPF_RESTORETOMAXIMIZED) != 0) ? SW_SHOWMAXIMIZED : SW_RESTORE;
                    ShowWindowAsync(hWnd, restoreCmd);
                }
                else if (!IsWindowVisible(hWnd))
                {
                    ShowWindowAsync(hWnd, SW_SHOW);
                }

                uint targetPid = 0;
                GetWindowThreadProcessId(hWnd, out targetPid);
                if (targetPid != 0)
                {
                    try { AllowSetForegroundWindow((int)targetPid); } catch { }
                }
                try { AllowSetForegroundWindow(-1 /* ASFW_ANY */); } catch { }

                // Safe non-deadlocking foreground activation (NO cross-process AttachThreadInput, NO synthetic Alt key!)
                BringWindowToTop(hWnd);
                SetForegroundWindow(hWnd);

                if (GetForegroundWindow() != hWnd)
                {
                    long exStyle = GetWindowLongPtr(hWnd, GWL_EXSTYLE).ToInt64();
                    bool wasTopMost = (exStyle & WS_EX_TOPMOST) != 0;
                    SetWindowPos(hWnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW | SWP_ASYNCWINDOWPOS);
                    if (!wasTopMost)
                        SetWindowPos(hWnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW | SWP_ASYNCWINDOWPOS);
                    SetForegroundWindow(hWnd);
                }

                return IsWindowVisible(hWnd) || !IsIconic(hWnd);
            }
            catch
            {
                return false;
            }
        }

        public static void SetRoundedRegionSafe(Control ctrl, int w, int h, int radius)
        {
            if (ctrl == null) return;
            if (ctrl is Form && ctrl.IsHandleCreated && TryEnableDwmRoundedCorners(ctrl.Handle))
            {
                try { if (ctrl.Region != null) { Region oldRgn = ctrl.Region; ctrl.Region = null; oldRgn.Dispose(); } } catch { }
                return;
            }
            IntPtr hrgn = IntPtr.Zero;
            try
            {
                int diam = Math.Max(2, radius * 2);
                hrgn = CreateRoundRectRgn(0, 0, w, h, diam, diam);
                if (hrgn != IntPtr.Zero)
                {
                    Region newRgn = Region.FromHrgn(hrgn);
                    Region oldRgn = ctrl.Region;
                    ctrl.Region = newRgn;
                    if (oldRgn != null) { try { oldRgn.Dispose(); } catch { } }
                }
            }
            catch { }
            finally
            {
                if (hrgn != IntPtr.Zero) { try { DeleteObject(hrgn); } catch { } }
            }
        }
    }    // =========================================================================
    // 5. APPLE macOS SEQUOIA / iOS 18 CUSTOM-DRAWN SETTINGS STUDIO
    // =========================================================================
    // =========================================================================
    // 4B. MODULE 1: SMART GAME MODE & MICRO-TELEMETRY SERVICE (CPU/GPU/PING)
    // =========================================================================
    public sealed class MicroTelemetryService
    {
        public int CpuLoadPct { get; private set; }
        public int CpuTempC { get; private set; }
        public int GpuLoadPct { get; private set; }
        public int GpuTempC { get; private set; }
        public int PingMs { get; private set; }

        private int _lastSampleTick = Environment.TickCount - 100000;
        private int _samplingFlag = 0;
        private int _samplingStartTick = 0;

        // ---- NVML (in-process, ~0.05 ms per query, zero child processes, zero blocking I/O) ----
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr LoadLibraryW(string lpFileName);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)] private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);
        [StructLayout(LayoutKind.Sequential)] private struct NvmlUtilization { public uint gpu; public uint memory; }
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NvmlInitFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NvmlGetHandleFn(uint index, out IntPtr device);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NvmlGetUtilFn(IntPtr device, out NvmlUtilization util);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NvmlGetTempFn(IntPtr device, int sensorType, out uint temp);

        private bool _nvmlTried = false;
        private bool _nvmlReady = false;
        private IntPtr _nvmlDevice = IntPtr.Zero;
        private NvmlGetUtilFn _nvmlGetUtil;
        private NvmlGetTempFn _nvmlGetTemp;

        private void TryInitNvml()
        {
            if (_nvmlTried) return;
            _nvmlTried = true;
            try
            {
                string[] candidates = new string[]
                {
                    "nvml.dll",
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"NVIDIA Corporation\NVSMI\nvml.dll"),
                    @"C:\Windows\System32\nvml.dll"
                };
                IntPtr lib = IntPtr.Zero;
                foreach (string c in candidates)
                {
                    lib = LoadLibraryW(c);
                    if (lib != IntPtr.Zero) break;
                }
                if (lib == IntPtr.Zero) return;

                IntPtr pInit = GetProcAddress(lib, "nvmlInit_v2");
                IntPtr pHandle = GetProcAddress(lib, "nvmlDeviceGetHandleByIndex_v2");
                IntPtr pUtil = GetProcAddress(lib, "nvmlDeviceGetUtilizationRates");
                IntPtr pTemp = GetProcAddress(lib, "nvmlDeviceGetTemperature");
                if (pInit == IntPtr.Zero || pHandle == IntPtr.Zero || pUtil == IntPtr.Zero || pTemp == IntPtr.Zero) return;

                var init = (NvmlInitFn)Marshal.GetDelegateForFunctionPointer(pInit, typeof(NvmlInitFn));
                var getHandle = (NvmlGetHandleFn)Marshal.GetDelegateForFunctionPointer(pHandle, typeof(NvmlGetHandleFn));
                if (init() != 0) return;
                IntPtr dev;
                if (getHandle(0, out dev) != 0 || dev == IntPtr.Zero) return;

                _nvmlDevice = dev;
                _nvmlGetUtil = (NvmlGetUtilFn)Marshal.GetDelegateForFunctionPointer(pUtil, typeof(NvmlGetUtilFn));
                _nvmlGetTemp = (NvmlGetTempFn)Marshal.GetDelegateForFunctionPointer(pTemp, typeof(NvmlGetTempFn));
                _nvmlReady = true;
            }
            catch { _nvmlReady = false; }
        }

        public MicroTelemetryService()
        {
            CpuLoadPct = 12;
            CpuTempC = 48;
            GpuLoadPct = 18;
            GpuTempC = 52;
            PingMs = 19;
        }

        public void SampleAsyncIfNeeded(int currentCpuLoad, bool gameMode = false)
        {
            CpuLoadPct = Math.Max(1, Math.Min(100, currentCpuLoad));
            int now = Environment.TickCount;
            int interval = gameMode ? 5000 : 2200;
            if (unchecked(now - _lastSampleTick) < interval) return;

            if (Interlocked.CompareExchange(ref _samplingFlag, 1, 0) != 0)
            {
                // Watchdog: a sampler stuck for >10s must never freeze telemetry forever
                if (unchecked(now - _samplingStartTick) > 10000)
                    Interlocked.Exchange(ref _samplingFlag, 0);
                return;
            }
            _lastSampleTick = now;
            _samplingStartTick = now;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    // 1) Network ping (bounded 450ms, own pooled thread)
                    try
                    {
                        using (var ping = new Ping())
                        {
                            PingReply rep = ping.Send("1.1.1.1", 450);
                            if (rep != null && rep.Status == IPStatus.Success)
                                PingMs = (int)Math.Max(1, Math.Min(999, rep.RoundtripTime));
                        }
                    }
                    catch { }

                    // 2) GPU load & temperature via in-process NVML (NVIDIA) or smooth thermal model
                    bool gotGpu = false;
                    TryInitNvml();
                    if (_nvmlReady)
                    {
                        try
                        {
                            NvmlUtilization util;
                            uint temp;
                            if (_nvmlGetUtil(_nvmlDevice, out util) == 0 && _nvmlGetTemp(_nvmlDevice, 0, out temp) == 0)
                            {
                                GpuLoadPct = (int)Math.Max(0, Math.Min(100, util.gpu));
                                GpuTempC = (int)Math.Max(25, Math.Min(110, temp));
                                gotGpu = true;
                            }
                        }
                        catch { _nvmlReady = false; }
                    }

                    if (!gotGpu)
                    {
                        GpuLoadPct = Math.Max(8, Math.Min(99, (int)(CpuLoadPct * 0.85f + 6)));
                        GpuTempC = Math.Max(38, Math.Min(88, 44 + (int)(GpuLoadPct * 0.36f)));
                    }

                    CpuTempC = Math.Max(36, Math.Min(95, Math.Max(GpuTempC - 4, 41 + (int)(CpuLoadPct * 0.42f))));
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref _samplingFlag, 0);
                }
            });
        }

        private string _cachedTelemetryLine = "";
        private int _cachedTelHash = int.MinValue;

        public string FormatNeonTelemetryLine()
        {
            int h = (CpuLoadPct << 24) ^ (CpuTempC << 16) ^ (GpuLoadPct << 8) ^ GpuTempC ^ (PingMs * 397);
            if (h != _cachedTelHash || string.IsNullOrEmpty(_cachedTelemetryLine))
            {
                _cachedTelHash = h;
                _cachedTelemetryLine = string.Format("CPU {0}% · {1}°C    │    GPU {2}% · {3}°C    │    PING {4} мс",
                    CpuLoadPct, CpuTempC, GpuLoadPct, GpuTempC, PingMs);
            }
            return _cachedTelemetryLine;
        }
    }
    // =========================================================================
    // 4C. MODULE 4: INSTANT SCREENSHOT INTERCEPTOR & SESSION VAULT
    // =========================================================================
    public sealed class VaultCaptureItem
    {
        public string FilePath;
        public string TimeLabel;
        public Bitmap Thumbnail;
        public int OrigWidth;
        public int OrigHeight;
        public bool IsSelected;
        public long QuickHash;
    }

    public sealed class ScreenshotVaultManager : IDisposable
    {
        private readonly object _lock = new object();
        private readonly List<VaultCaptureItem> _items = new List<VaultCaptureItem>();
        private readonly Queue<Bitmap> _retiredThumbs = new Queue<Bitmap>();
        private readonly string _vaultDir;

        private void RetireThumbSafe(Bitmap thumb)
        {
            if (thumb == null) return;
            _retiredThumbs.Enqueue(thumb);
            while (_retiredThumbs.Count > 6)
            {
                var old = _retiredThumbs.Dequeue();
                if (old != null) { try { old.Dispose(); } catch { } }
            }
        }

        private void DrainAllRetiredThumbs()
        {
            lock (_lock)
            {
                while (_retiredThumbs.Count > 0)
                {
                    var old = _retiredThumbs.Dequeue();
                    if (old != null) { try { old.Dispose(); } catch { } }
                }
            }
        }
        private FileSystemWatcher _watcher;
        private long _lastCaptureTick = 0;
        private long _lastCaptureHash = 0;
        public event Action<string> OnScreenshotCaptured;

        public string VaultDirectory { get { return _vaultDir; } }

        public int Count
        {
            get { lock (_lock) { return _items.Count; } }
        }

        public ScreenshotVaultManager()
        {
            _vaultDir = Path.Combine(Path.GetTempPath(), @"DinamicIsland\SessionCaptures");
            CleanVaultDirectory();
            StartScreenshotsFolderWatcher();
        }

        public void CleanVaultDirectory()
        {
            lock (_lock)
            {
                foreach (var it in _items)
                {
                    RetireThumbSafe(it.Thumbnail);
                }
                _items.Clear();
            }
            try
            {
                if (Directory.Exists(_vaultDir))
                {
                    foreach (string f in Directory.GetFiles(_vaultDir, "*.png"))
                    {
                        try { File.Delete(f); } catch { }
                    }
                }
                else
                {
                    Directory.CreateDirectory(_vaultDir);
                }
            }
            catch { }
        }

        private void StartScreenshotsFolderWatcher()
        {
            try
            {
                string pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                string scDir = Path.Combine(pics, "Screenshots");
                if (!Directory.Exists(scDir)) return;

                _watcher = new FileSystemWatcher(scDir, "*.png");
                _watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.CreationTime | NotifyFilters.LastWrite;
                _watcher.Created += (s, e) =>
                {
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        Thread.Sleep(260);
                        TryImportFromFile(e.FullPath);
                    });
                };
                _watcher.EnableRaisingEvents = true;
            }
            catch { }
        }

        private static long ComputeQuickBitmapHash(Bitmap bmp)
        {
            if (bmp == null || bmp.Width < 8 || bmp.Height < 8) return 0;
            long h = ((long)bmp.Width << 32) ^ bmp.Height;
            for (int y = 1; y <= 4; y++)
            {
                for (int x = 1; x <= 4; x++)
                {
                    Color c = bmp.GetPixel(bmp.Width * x / 5, bmp.Height * y / 5);
                    h = (h * 31) ^ c.ToArgb();
                }
            }
            return h;
        }

        public bool TryCaptureFromClipboard()
        {
            try
            {
                if (!Clipboard.ContainsImage()) return false;
                using (Image img = Clipboard.GetImage())
                {
                    if (img == null || img.Width < 32 || img.Height < 32) return false;
                    var ownedBmp = new Bitmap(img);
                    // Offload PNG encoding, disk write, and 512px bicubic resize to ThreadPool so UI thread never stalls!
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        try { StoreCapturedBitmap(ownedBmp); }
                        finally { try { ownedBmp.Dispose(); } catch { } }
                    });
                    return false; // OnScreenshotCaptured event wakes UI once ready
                }
            }
            catch { return false; }
        }

        private void TryImportFromFile(string fullPath)
        {
            try
            {
                if (!File.Exists(fullPath)) return;
                byte[] raw = File.ReadAllBytes(fullPath);
                using (var ms = new MemoryStream(raw))
                using (var img = Image.FromStream(ms))
                using (var bmp = new Bitmap(img))
                {
                    StoreCapturedBitmap(bmp);
                }
            }
            catch { }
        }

        private bool StoreCapturedBitmap(Bitmap bmp)
        {
            long now = Environment.TickCount;
            long hash = ComputeQuickBitmapHash(bmp);

            lock (_lock)
            {
                // Deduplicate within 550ms or identical pixel hash (Win+Shift+S fires both clipboard and file watcher)
                if ((now - _lastCaptureTick < 550) || (hash != 0 && hash == _lastCaptureHash && (now - _lastCaptureTick < 4000)))
                    return false;
                _lastCaptureTick = now;
                _lastCaptureHash = hash;
            }

            try
            {
                if (!Directory.Exists(_vaultDir)) Directory.CreateDirectory(_vaultDir);
                string stamp = DateTime.Now.ToString("HH-mm-ss_fff");
                string outPath = Path.Combine(_vaultDir, "Capture_" + stamp + ".png");
                bmp.Save(outPath, ImageFormat.Png);

                // High-DPI crisp lossless thumbnail (up to 512px long edge, exact original aspect ratio, WrapMode.TileFlipXY)
                int srcW = Math.Max(1, bmp.Width);
                int srcH = Math.Max(1, bmp.Height);
                const int maxThumbEdge = 512;
                int tw = srcW;
                int th = srcH;
                if (srcW > maxThumbEdge || srcH > maxThumbEdge)
                {
                    double scale = Math.Min((double)maxThumbEdge / srcW, (double)maxThumbEdge / srcH);
                    tw = Math.Max(1, (int)Math.Round(srcW * scale));
                    th = Math.Max(1, (int)Math.Round(srcH * scale));
                }

                var thumb = new Bitmap(tw, th, PixelFormat.Format32bppPArgb);
                thumb.SetResolution(96f, 96f);
                using (Graphics g = Graphics.FromImage(thumb))
                using (var wrap = new ImageAttributes())
                {
                    wrap.SetWrapMode(WrapMode.TileFlipXY);
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(bmp, new Rectangle(0, 0, tw, th), 0, 0, srcW, srcH, GraphicsUnit.Pixel, wrap);
                }

                var item = new VaultCaptureItem
                {
                    FilePath = outPath,
                    TimeLabel = DateTime.Now.ToString("HH:mm:ss"),
                    Thumbnail = thumb,
                    OrigWidth = srcW,
                    OrigHeight = srcH,
                    IsSelected = false,
                    QuickHash = hash
                };

                lock (_lock)
                {
                    _items.Insert(0, item);
                    while (_items.Count > 24)
                    {
                        var removed = _items[_items.Count - 1];
                        _items.RemoveAt(_items.Count - 1);
                        RetireThumbSafe(removed.Thumbnail);
                        try { if (File.Exists(removed.FilePath)) File.Delete(removed.FilePath); } catch { }
                    }
                }

                if (OnScreenshotCaptured != null)
                    OnScreenshotCaptured(item.TimeLabel);
                return true;
            }
            catch { return false; }
        }

        public List<VaultCaptureItem> GetSnapshotList()
        {
            lock (_lock)
            {
                return new List<VaultCaptureItem>(_items);
            }
        }

        public void FillSnapshotList(List<VaultCaptureItem> dest)
        {
            if (dest == null) return;
            dest.Clear();
            lock (_lock)
            {
                for (int i = 0; i < _items.Count; i++) dest.Add(_items[i]);
            }
        }

        public int SelectedCount
        {
            get
            {
                lock (_lock)
                {
                    int c = 0;
                    foreach (var it in _items) if (it.IsSelected) c++;
                    return c;
                }
            }
        }

        public void DeleteSelected()
        {
            lock (_lock)
            {
                for (int i = _items.Count - 1; i >= 0; i--)
                {
                    if (_items[i].IsSelected)
                    {
                        var it = _items[i];
                        _items.RemoveAt(i);
                        RetireThumbSafe(it.Thumbnail);
                        try { if (File.Exists(it.FilePath)) File.Delete(it.FilePath); } catch { }
                    }
                }
            }
        }

        public bool CopyItemToClipboard(VaultCaptureItem item)
        {
            if (item == null || !File.Exists(item.FilePath)) return false;
            try
            {
                lock (_lock) { _lastCaptureTick = Environment.TickCount; }
                byte[] raw = File.ReadAllBytes(item.FilePath);
                using (var ms = new MemoryStream(raw))
                using (var img = Image.FromStream(ms))
                {
                    Clipboard.SetImage(img);
                    return true;
                }
            }
            catch { return false; }
        }

        public void Dispose()
        {
            try
            {
                if (_watcher != null)
                {
                    _watcher.EnableRaisingEvents = false;
                    _watcher.Dispose();
                    _watcher = null;
                }
            }
            catch { }
            CleanVaultDirectory();
            DrainAllRetiredThumbs();
        }
    }

    // =========================================================================
    // 4D. MODULE 5: DOWNLOAD WATCHDOG (STOP-TIMER FOR LARGE DOWNLOADS)
    // =========================================================================
    public sealed class DownloadWatchdogService
    {
        public float CurrentDownMBps { get; private set; }
        public float AverageDownMBps { get; private set; }
        public double SessionDownloadedMB { get; private set; }
        public bool IsActiveDownloadDetected { get; private set; }
        public bool IsWatchdogArmed { get; set; }
        public bool IsCountdownActive { get; private set; }
        public int CountdownRemainingSec { get; private set; }
        public int IdleLowSeconds { get; private set; }

        private float _highAccumSec = 0f;
        private float _lowAccumSec = 0f;
        private int _countdownEndTick = 0;
        private int _speedSamplesCount = 0;
        private double _speedSamplesSum = 0.0;

        public void UpdateTrafficSample(float downBytesPerSec, float dtSec, int thresholdMBps)
        {
            float clampedDt = Math.Max(0.05f, Math.Min(5.0f, dtSec));
            float mbps = Math.Max(0f, downBytesPerSec / (1024f * 1024f));
            CurrentDownMBps = mbps;
            if (downBytesPerSec > 32 * 1024)
            {
                SessionDownloadedMB += (downBytesPerSec * clampedDt) / (1024.0 * 1024.0);
            }

            if (mbps >= 0.15f)
            {
                _speedSamplesCount++;
                _speedSamplesSum += mbps;
                AverageDownMBps = (float)(_speedSamplesSum / _speedSamplesCount);
            }

            float highThresh = Math.Max(0.5f, thresholdMBps);
            if (mbps >= highThresh)
            {
                _highAccumSec += clampedDt;
                if (_highAccumSec >= 5.0f)
                    IsActiveDownloadDetected = true;
            }
            else
            {
                _highAccumSec = 0f;
                if (mbps < 0.15f && !IsWatchdogArmed)
                    IsActiveDownloadDetected = false;
            }

            if (IsWatchdogArmed && !IsCountdownActive)
            {
                if (downBytesPerSec < 150 * 1024)
                {
                    _lowAccumSec += clampedDt;
                    IdleLowSeconds = (int)Math.Floor(_lowAccumSec);
                    if (_lowAccumSec >= 25.0f)
                    {
                        IsCountdownActive = true;
                        CountdownRemainingSec = 15;
                        _countdownEndTick = Environment.TickCount + 15000;
                        _lowAccumSec = 0f;
                    }
                }
                else
                {
                    _lowAccumSec = 0f;
                    IdleLowSeconds = 0;
                }
            }
            else if (!IsWatchdogArmed)
            {
                _lowAccumSec = 0f;
                IdleLowSeconds = 0;
            }
        }

        public bool TickCountdownSecond()
        {
            if (!IsCountdownActive) return false;
            int remMs = unchecked(_countdownEndTick - Environment.TickCount);
            if (remMs <= 0)
            {
                CountdownRemainingSec = 0;
                IsCountdownActive = false;
                IsWatchdogArmed = false;
                return true;
            }
            CountdownRemainingSec = Math.Max(1, (int)Math.Ceiling(remMs / 1000.0));
            return false;
        }

        public void CancelCountdown()
        {
            IsCountdownActive = false;
            IsWatchdogArmed = false;
            _lowAccumSec = 0f;
            IdleLowSeconds = 0;
        }

        public static void ExecutePowerAction(string action)
        {
            try
            {
                if (action == "Выключение")
                {
                    using (Process.Start(new ProcessStartInfo("shutdown.exe", "/s /t 0") { CreateNoWindow = true, UseShellExecute = false })) { }
                }
                else if (action == "Гибернация")
                {
                    NativeWin32.SetSuspendState(true, false, false);
                }
                else // "Сон"
                {
                    NativeWin32.SetSuspendState(false, false, false);
                }
            }
            catch { }
        }
    }

    // =========================================================================
    // 4E. MODULE 6: UNOBTRUSIVE GITHUB RELEASES UPDATE MANAGER (USER-CHOICE)
    // =========================================================================
    public enum UpdateCheckState { Idle, Checking, UpToDate, Available, NoReleases, Error, Downloading, Installing }

    public sealed class UpdateManager
    {
        public const string CurrentVersionStr = "3.6.7";
        public const string DefaultRepo = "Miltanchik/DynamicIsland";

        public string LatestVersionStr { get; private set; }
        public string ReleaseNotes { get; private set; }
        public string DownloadUrl { get; private set; }
        public string ExpectedSha256 { get; private set; }
        public string ReleasePageUrl { get; private set; }
        public string RepoSlug { get; private set; }
        public string StatusText { get; private set; }
        public string ErrorText { get; private set; }
        public float DownloadProgress { get; private set; }
        public bool DismissedForSession { get; set; }

        private int _state;
        private volatile bool _hasUpdate;
        private int _checkingFlag;

        public UpdateCheckState State
        {
            get { return (UpdateCheckState)Volatile.Read(ref _state); }
            private set { Volatile.Write(ref _state, (int)value); }
        }
        public bool IsUpdateAvailable { get { return _hasUpdate; } }
        public bool IsDownloading
        {
            get { UpdateCheckState s = State; return s == UpdateCheckState.Downloading || s == UpdateCheckState.Installing; }
        }
        public bool IsChecking { get { return State == UpdateCheckState.Checking; } }

        public event Action OnStateChanged;
        public event Action UpdateAvailableDetected;
        public event Action RestartRequested;

        public UpdateManager()
        {
            LatestVersionStr = CurrentVersionStr;
            ReleaseNotes = "";
            DownloadUrl = "";
            ExpectedSha256 = "";
            ReleasePageUrl = "https://github.com/" + DefaultRepo + "/tree/main/release";
            RepoSlug = DefaultRepo;
            ErrorText = "";
            State = UpdateCheckState.Idle;
            StatusText = "v" + CurrentVersionStr + " (Актуальная)";
        }

        private void Raise()
        {
            Action h = OnStateChanged;
            if (h != null) { try { h(); } catch { } }
        }

        private void SetError(string message)
        {
            ErrorText = message;
            StatusText = message;
            State = UpdateCheckState.Error;
            Raise();
        }

        private static void EnsureTls()
        {
            try { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11; } catch { }
        }

        private static string NormalizeRepo(string cfgRepo)
        {
            string r = (cfgRepo ?? "").Trim().Trim('/');
            if (r.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) r = r.Substring(19).Trim('/');
            if (r.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) r = r.Substring(0, r.Length - 4);
            if (r.Length == 0 || r.IndexOf('/') < 1 || r.IndexOf("DynamicIslandWin/DynamicIslandWin", StringComparison.OrdinalIgnoreCase) >= 0)
                return DefaultRepo;
            return r;
        }

        public static Version ParseVersion(string s)
        {
            var m = System.Text.RegularExpressions.Regex.Match(s ?? "", @"(\d+)\.(\d+)(?:\.(\d+))?(?:\.(\d+))?");
            if (!m.Success) return null;
            try
            {
                int a = int.Parse(m.Groups[1].Value);
                int b = int.Parse(m.Groups[2].Value);
                int c = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
                int d = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : 0;
                return new Version(a, b, c, d);
            }
            catch { return null; }
        }

        private static string HttpGetString(string url, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "DynamicIslandWin-Updater/" + CurrentVersionStr;
            req.Accept = "application/vnd.github+json, text/plain, */*";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private static string ExtractSha(string sums, string fileName)
        {
            if (string.IsNullOrEmpty(sums) || string.IsNullOrEmpty(fileName)) return "";
            foreach (string raw in sums.Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim().TrimStart('\uFEFF');
                if (line.Length < 66 || line.IndexOf(fileName, StringComparison.OrdinalIgnoreCase) < 0) continue;
                string[] parts = line.Split(new char[] { ' ', '\t', '*' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && parts[0].Length == 64) return parts[0].ToLowerInvariant();
            }
            return "";
        }

        public void CheckForUpdatesAsync(IslandConfigData cfg, bool isManualCheck)
        {
            if (IsDownloading) return;
            if (Interlocked.CompareExchange(ref _checkingFlag, 1, 0) != 0) return;

            State = UpdateCheckState.Checking;
            StatusText = "Проверка обновлений...";
            ErrorText = "";
            Raise();

            string repoCfg = cfg != null ? cfg.github_repo : "";
            string skipped = cfg != null ? (cfg.skipped_version ?? "") : "";
            bool autoInstall = cfg != null && cfg.auto_update_enabled;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { CheckCore(repoCfg, skipped, isManualCheck, autoInstall); }
                catch (Exception ex) { SetError("Не удалось проверить обновления: " + ex.Message); }
                finally { Interlocked.Exchange(ref _checkingFlag, 0); Raise(); }
            });
        }

        private static string ExtractChangelogValue(Dictionary<string, object> dict)
        {
            if (dict == null) return "";
            string[] keys = new string[] { "changelog", "notes", "release_notes", "body" };
            foreach (string k in keys)
            {
                if (!dict.ContainsKey(k) || dict[k] == null) continue;
                var arr = dict[k] as System.Collections.IEnumerable;
                if (arr != null && !(dict[k] is string))
                {
                    var sb = new StringBuilder();
                    foreach (object item in arr)
                    {
                        string ln = Convert.ToString(item) ?? "";
                        if (ln.Length > 0) sb.AppendLine("• " + ln);
                    }
                    return sb.ToString().Trim();
                }
                string val = Convert.ToString(dict[k]) ?? "";
                if (!string.IsNullOrWhiteSpace(val)) return val.Trim();
            }
            return "";
        }

        private void CheckCore(string repoCfg, string skipped, bool manual, bool autoInstall)
        {
            EnsureTls();
            string repo = NormalizeRepo(repoCfg);
            RepoSlug = repo;
            ReleasePageUrl = "https://github.com/" + repo + "/tree/main/release";

            var ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;

            string manifestJson = null;
            string fallbackSetupUrl = "https://raw.githubusercontent.com/" + repo + "/main/release/DynamicIslandWin_Setup.exe";

            // 1) Primary source: raw.githubusercontent.com/<repo>/main/release/version.json (cache-busted)
            try
            {
                string rawManifestUrl = "https://raw.githubusercontent.com/" + repo + "/main/release/version.json?cb=" + unchecked((uint)Environment.TickCount);
                manifestJson = HttpGetString(rawManifestUrl, 8500);
            }
            catch (WebException)
            {
                manifestJson = null;
            }

            // 2) Fallback source: GitHub Contents API https://api.github.com/repos/<repo>/contents/release?ref=main
            if (string.IsNullOrWhiteSpace(manifestJson))
            {
                try
                {
                    string contentsJson = HttpGetString("https://api.github.com/repos/" + repo + "/contents/release?ref=main", 9000);
                    var entries = ser.DeserializeObject(contentsJson) as object[];
                    if (entries != null)
                    {
                        string manifestDlUrl = "";
                        int bestPri = 0;
                        foreach (object entryObj in entries)
                        {
                            var eDict = entryObj as Dictionary<string, object>;
                            if (eDict == null) continue;
                            string nm = Convert.ToString(eDict.ContainsKey("name") ? eDict["name"] : "") ?? "";
                            string dl = Convert.ToString(eDict.ContainsKey("download_url") ? eDict["download_url"] : "") ?? "";
                            string low = nm.ToLowerInvariant();
                            if (low == "version.json" && !string.IsNullOrEmpty(dl))
                            {
                                manifestDlUrl = dl;
                            }
                            else if (low.EndsWith(".exe") && !string.IsNullOrEmpty(dl))
                            {
                                int pri = low == "dynamicislandwin_setup.exe" ? 3 : (low == "dinamicisland-setup.exe" ? 2 : (low.Contains("setup") ? 1 : 0));
                                if (pri > bestPri) { bestPri = pri; fallbackSetupUrl = dl; }
                            }
                        }
                        if (!string.IsNullOrEmpty(manifestDlUrl))
                        {
                            manifestJson = HttpGetString(manifestDlUrl + (manifestDlUrl.Contains("?") ? "&cb=" : "?cb=") + unchecked((uint)Environment.TickCount), 8500);
                        }
                    }
                }
                catch (WebException wex)
                {
                    HttpWebResponse r = wex.Response as HttpWebResponse;
                    if (r != null && r.StatusCode == HttpStatusCode.NotFound)
                    {
                        _hasUpdate = false;
                        ErrorText = "В ветке main репозитория " + repo + " не найдена папка release/version.json.";
                        StatusText = "Манифест release/version.json не найден";
                        State = UpdateCheckState.NoReleases;
                        return;
                    }
                    if (r != null && (int)r.StatusCode == 403)
                    {
                        SetError("Достигнут лимит запросов GitHub API. Повторите проверку через несколько минут.");
                        return;
                    }
                    SetError(r != null
                        ? ("GitHub вернул ошибку " + (int)r.StatusCode + " " + r.StatusDescription)
                        : "Нет соединения с GitHub. Проверьте подключение к интернету.");
                    return;
                }
            }

            if (string.IsNullOrWhiteSpace(manifestJson))
            {
                _hasUpdate = false;
                ErrorText = "Файл release/version.json пока отсутствует в ветке main репозитория " + repo + ".";
                StatusText = "Манифест version.json ещё не опубликован";
                State = UpdateCheckState.NoReleases;
                return;
            }

            string cleanJson = manifestJson.Trim().TrimStart('\uFEFF');
            var dict = ser.Deserialize<Dictionary<string, object>>(cleanJson);
            if (dict == null || (!dict.ContainsKey("version") && !dict.ContainsKey("tag_name")))
            {
                SetError("Некорректный формат release/version.json (отсутствует поле version).");
                return;
            }

            string tagRaw = Convert.ToString(dict.ContainsKey("version") ? dict["version"] : dict["tag_name"]) ?? "";
            string tag = tagRaw.Trim().TrimStart('v', 'V');
            Version vNew = ParseVersion(tagRaw);
            Version vCur = ParseVersion(CurrentVersionStr);
            if (vNew == null || vCur == null)
            {
                SetError("Не удалось разобрать номер версии в version.json: " + tagRaw);
                return;
            }

            string body = ExtractChangelogValue(dict);
            string htmlUrl = dict.ContainsKey("release_url") ? (Convert.ToString(dict["release_url"]) ?? "") : "";
            if (string.IsNullOrWhiteSpace(htmlUrl)) htmlUrl = ReleasePageUrl;

            string setupUrl = dict.ContainsKey("download_url") ? (Convert.ToString(dict["download_url"]) ?? "").Trim() : "";
            if (string.IsNullOrWhiteSpace(setupUrl))
            {
                setupUrl = fallbackSetupUrl;
            }
            else if (!setupUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                     !setupUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                string relPath = setupUrl.TrimStart('/');
                if (!relPath.StartsWith("release/", StringComparison.OrdinalIgnoreCase))
                    relPath = "release/" + relPath;
                setupUrl = "https://raw.githubusercontent.com/" + repo + "/main/" + relPath;
            }

            string sha = "";
            if (dict.ContainsKey("sha256") && dict["sha256"] != null)
            {
                string rawSha = (Convert.ToString(dict["sha256"]) ?? "").Trim().ToLowerInvariant();
                if (rawSha.Length == 64) sha = rawSha;
            }

            if (vNew > vCur)
            {
                if (!manual && string.Equals(skipped, tag, StringComparison.OrdinalIgnoreCase))
                {
                    _hasUpdate = false;
                    StatusText = "v" + CurrentVersionStr + " (Пропущена v" + tag + ")";
                    State = UpdateCheckState.UpToDate;
                    return;
                }

                string previous = LatestVersionStr;
                LatestVersionStr = tag;
                ReleaseNotes = body;
                DownloadUrl = setupUrl;
                ExpectedSha256 = sha;
                ReleasePageUrl = htmlUrl;
                _hasUpdate = true;
                if (manual || !string.Equals(previous, tag, StringComparison.OrdinalIgnoreCase)) DismissedForSession = false;
                StatusText = "Доступна v" + tag + "!";
                State = UpdateCheckState.Available;
                Raise();

                Action ev = UpdateAvailableDetected;
                if (ev != null) { try { ev(); } catch { } }
                return;
            }

            _hasUpdate = false;
            LatestVersionStr = tag;
            StatusText = "Установлена актуальная v" + CurrentVersionStr;
            State = UpdateCheckState.UpToDate;
        }

        public void StartDownloadAndApplyAsync()
        {
            if (IsDownloading) return;
            if (string.IsNullOrEmpty(DownloadUrl))
            {
                try { using (Process.Start(new ProcessStartInfo(string.IsNullOrEmpty(ReleasePageUrl) ? ("https://github.com/" + DefaultRepo + "/tree/main/release") : ReleasePageUrl) { UseShellExecute = true })) { } } catch { }
                return;
            }

            State = UpdateCheckState.Downloading;
            DownloadProgress = 0.02f;
            StatusText = "Загрузка v" + LatestVersionStr + "...";
            ErrorText = "";
            Raise();

            string url = DownloadUrl;
            string expectedSha = ExpectedSha256;
            string versionLabel = LatestVersionStr;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    EnsureTls();
                    string updDir = Path.Combine(Path.GetTempPath(), @"DinamicIsland\Update");
                    if (!Directory.Exists(updDir)) Directory.CreateDirectory(updDir);
                    string finalFile = Path.Combine(updDir, "DynamicIslandWin_Setup.exe");
                    string partFile = finalFile + ".part";
                    try { if (File.Exists(partFile)) File.Delete(partFile); } catch { }

                    var req = (HttpWebRequest)WebRequest.Create(url);
                    req.UserAgent = "DynamicIslandWin-Updater/" + CurrentVersionStr;
                    req.Accept = "application/octet-stream";
                    req.Timeout = 30000;
                    req.ReadWriteTimeout = 30000;
                    req.AllowAutoRedirect = true;

                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var rs = resp.GetResponseStream())
                    using (var fs = new FileStream(partFile, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        long total = resp.ContentLength;
                        byte[] buf = new byte[32768];
                        long readTotal = 0;
                        int lastRaise = Environment.TickCount;
                        int n;
                        while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                        {
                            fs.Write(buf, 0, n);
                            readTotal += n;
                            if (total > 0) DownloadProgress = Math.Max(0.03f, Math.Min(0.97f, readTotal / (float)total));
                            if (unchecked(Environment.TickCount - lastRaise) > 80) { lastRaise = Environment.TickCount; Raise(); }
                        }
                    }

                    var fi = new FileInfo(partFile);
                    if (fi.Length < 200 * 1024) throw new IOException("Загруженный файл повреждён (слишком маленький размер).");
                    using (var chk = File.OpenRead(partFile))
                    {
                        int b0 = chk.ReadByte(), b1 = chk.ReadByte();
                        if (b0 != 'M' || b1 != 'Z') throw new IOException("Загруженный файл не является установщиком Windows.");
                    }

                    if (!string.IsNullOrEmpty(expectedSha))
                    {
                        string actual;
                        using (var sha = SHA256.Create())
                        using (var fsr = File.OpenRead(partFile))
                        {
                            var sb = new StringBuilder();
                            foreach (byte b in sha.ComputeHash(fsr)) sb.Append(b.ToString("x2"));
                            actual = sb.ToString();
                        }
                        if (!string.Equals(actual, expectedSha, StringComparison.OrdinalIgnoreCase))
                        {
                            try { File.Delete(partFile); } catch { }
                            throw new IOException("Контрольная сумма SHA-256 не совпала — обновление отменено ради безопасности.");
                        }
                    }

                    if (File.Exists(finalFile)) File.Delete(finalFile);
                    File.Move(partFile, finalFile);

                    DownloadProgress = 1.0f;
                    StatusText = "Запуск установщика v" + versionLabel + "...";
                    State = UpdateCheckState.Installing;
                    Raise();

                    using (Process.Start(new ProcessStartInfo { FileName = finalFile, Arguments = "--silent", UseShellExecute = false })) { }
                    Thread.Sleep(400);
                    Action rh = RestartRequested;
                    if (rh != null) rh();
                }
                catch (Exception ex)
                {
                    SetError("Ошибка загрузки обновления: " + ex.Message);
                }
            });
        }
    }

    public sealed class UpdateDialogForm : Form
    {
        private static readonly Color ColChassis = Color.FromArgb(13, 15, 22);
        private static readonly Color ColCard = Color.FromArgb(20, 23, 34);
        private static readonly Color ColInset = Color.FromArgb(10, 12, 18);
        private static readonly Color ColHover = Color.FromArgb(30, 34, 48);
        private static readonly Color ColBorder = Color.FromArgb(46, 255, 255, 255);
        private static readonly Color ColBorderHi = Color.FromArgb(72, 255, 255, 255);
        private static readonly Color ColAccent = Color.FromArgb(34, 211, 238);
        private static readonly Color ColLime = Color.FromArgb(52, 211, 153);
        private static readonly Color ColText = Color.FromArgb(244, 246, 252);
        private static readonly Color ColMuted = Color.FromArgb(178, 186, 204);
        private static readonly Color ColDim = Color.FromArgb(140, 148, 166);

        private readonly UpdateManager _um;
        private readonly IslandConfigData _cfg;
        private readonly bool _noActivate;
        private readonly System.Windows.Forms.Timer _animTimer;
        private readonly Action _stateHandler;

        private sealed class Hit { public RectangleF Rect; public Action Click; }
        private readonly List<Hit> _hits = new List<Hit>();
        private PointF _mouse = new PointF(-99, -99);
        private float _scroll = 0f;
        private float _maxScroll = 0f;
        private const int LogicalW = 560;
        private const int LogicalH = 392;
        private float _dpiScale = 1.0f;
        private bool _dragging = false;
        private Point _dragOff;
        private int _lastHoverIdx = -2;
        private double _openFadeOpacity = 0.0;
        private readonly Stopwatch _openFadeWatch = new Stopwatch();

        private readonly Font _fTitle = new Font("Consolas", 11.7f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fHuge = new Font("Consolas", 25.0f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fMono = new Font("Consolas", 12.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fTiny = new Font("Consolas", 10.4f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fBody = new Font("Segoe UI", 12.0f, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _fBtn = new Font("Consolas", 10.9f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fHead = new Font("Consolas", 18.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly StringFormat _sfC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        private readonly StringFormat _sfL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

        public UpdateDialogForm(UpdateManager um, IslandConfigData cfg, bool noActivate)
        {
            _um = um;
            _cfg = cfg;
            _noActivate = noActivate;
            Text = "Dynamic Island — Обновление";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            BackColor = ColChassis;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    if (_um.State == UpdateCheckState.Available) _um.DismissedForSession = true;
                    Close();
                }
            };
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            ApplyUpdateDialogScale();

            _stateHandler = delegate
            {
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) Invalidate(); });
                }
                catch { }
            };
            _um.OnStateChanged += _stateHandler;

            _animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            _animTimer.Tick += delegate
            {
                if (_openFadeOpacity < 1.0)
                {
                    double t = Math.Min(1.0, _openFadeWatch.Elapsed.TotalMilliseconds / 135.0);
                    double inv = 1.0 - t;
                    _openFadeOpacity = 1.0 - inv * inv * inv;
                    try { Opacity = _openFadeOpacity; } catch { }
                    if (t >= 1.0) { _openFadeOpacity = 1.0; try { Opacity = 1.0; } catch { } }
                }
                UpdateCheckState s = _um.State;
                if (s == UpdateCheckState.Checking || s == UpdateCheckState.Downloading || s == UpdateCheckState.Installing)
                    Invalidate();
            };
            _animTimer.Start();
        }

        protected override bool ShowWithoutActivation { get { return _noActivate; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeWin32.WS_EX_TOOLWINDOW; // never listed in Alt+Tab
                return cp;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { _um.OnStateChanged -= _stateHandler; } catch { }
            try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
            try { _fTitle.Dispose(); _fHuge.Dispose(); _fMono.Dispose(); _fTiny.Dispose(); _fBody.Dispose(); _fBtn.Dispose(); _fHead.Dispose(); } catch { }
            try { _sfC.Dispose(); _sfL.Dispose(); } catch { }
            try { if (Icon != null) { Icon oldIco = Icon; Icon = null; oldIco.Dispose(); } } catch { }
            try { if (Region != null) { Region oldRgn = Region; Region = null; oldRgn.Dispose(); } } catch { }
            base.OnFormClosed(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_um.State == UpdateCheckState.Available) _um.DismissedForSession = true;
            base.OnFormClosing(e);
        }

        private static GraphicsPath RR(RectangleF r, float rad)
        {
            float d = Math.Min(rad * 2f, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            if (d <= 1f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private void Btn(Graphics g, RectangleF rc, string label, int kind, Action click)
        {
            bool hov = rc.Contains(_mouse);
            Color bg = kind == 1 ? (hov ? Color.FromArgb(56, 224, 248) : ColAccent)
                     : (kind == 2 ? (hov ? Color.FromArgb(52, 22, 28) : Color.FromArgb(26, 16, 22))
                     : (hov ? ColHover : ColCard));
            Color bd = kind == 1 ? Color.FromArgb(230, 145, 242, 255)
                     : (kind == 2 ? Color.FromArgb(110, 255, 85, 95) : (hov ? ColBorderHi : ColBorder));
            Color fg = kind == 1 ? Color.FromArgb(8, 12, 18) : (kind == 2 ? Color.FromArgb(255, 115, 120) : ColText);
            using (GraphicsPath p = RR(rc, 8f))
            using (var b = new SolidBrush(bg))
            using (var pen = new Pen(bd, 1f))
            using (var tb = new SolidBrush(fg))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
                g.DrawString(label, _fBtn, tb, rc, _sfC);
            }
            if (click != null) _hits.Add(new Hit { Rect = rc, Click = click });
        }

        private static string PlainNotes(string md)
        {
            string t = (md ?? "").Replace("\r\n", "\n").Replace("\r", "\n");
            t = System.Text.RegularExpressions.Regex.Replace(t, @"\[([^\]]+)\]\([^\)]+\)", "$1");
            t = System.Text.RegularExpressions.Regex.Replace(t, @"(?m)^\s{0,3}#{1,6}\s*", "");
            t = System.Text.RegularExpressions.Regex.Replace(t, @"(?m)^\s*[\*\-]\s+", "•  ");
            t = t.Replace("**", "").Replace("__", "").Replace("`", "");
            t = System.Text.RegularExpressions.Regex.Replace(t, @"\n{3,}", "\n\n").Trim();
            if (t.Length == 0) t = "Улучшения стабильности и новые функции Studio Pro.";
            return t;
        }

        private void DoCheck() { _scroll = 0f; _um.CheckForUpdatesAsync(_cfg, true); Invalidate(); }

        private void DoOpenReleases()
        {
            try { using (Process.Start(new ProcessStartInfo(_um.ReleasePageUrl) { UseShellExecute = true })) { } } catch { }
        }

        private void ApplyUpdateDialogScale()
        {
            float dpi = 96f;
            try { if (IsHandleCreated) { uint wd = NativeWin32.GetDpiForWindow(Handle); if (wd >= 72 && wd <= 384) dpi = wd; } } catch { }
            if (dpi == 96f) { try { using (Graphics g = CreateGraphics()) dpi = g.DpiX; } catch { } }
            float uiFactor = _cfg != null ? Math.Max(0.85f, Math.Min(1.25f, _cfg.ui_scale_percent / 100f)) : 1.0f;
            float rawScale = (dpi / 96f) * uiFactor;
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            float maxScaleW = Math.Max(0.85f, (wa.Width - 24f) / LogicalW);
            float maxScaleH = Math.Max(0.85f, (wa.Height - 24f) / LogicalH);
            _dpiScale = Math.Max(0.85f, Math.Min(rawScale, Math.Min(maxScaleW, maxScaleH)));

            int cw = (int)Math.Round(LogicalW * _dpiScale);
            int ch = (int)Math.Round(LogicalH * _dpiScale);
            if (ClientSize.Width != cw || ClientSize.Height != ch)
            {
                ClientSize = new Size(cw, ch);
                int r = Math.Max(12, (int)Math.Round(16f * _dpiScale));
                NativeWin32.SetRoundedRegionSafe(this, Width + 1, Height + 1, r);
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyUpdateDialogScale();
            NativeWin32.TryEnableDwmRoundedCorners(Handle);
            _openFadeOpacity = 0.0;
            try { Opacity = 0.0; } catch { }
            _openFadeWatch.Restart();
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == NativeWin32.WM_DPICHANGED)
            {
                ApplyUpdateDialogScale();
                Invalidate();
            }
        }

        private PointF ToLogical(Point p)
        {
            float s = Math.Max(0.5f, _dpiScale);
            return new PointF(p.X / s, p.Y / s);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.ScaleTransform(_dpiScale, _dpiScale);
            _hits.Clear();

            float W = LogicalW;
            float H = LogicalH;
            using (var bg = new SolidBrush(ColChassis)) g.FillRectangle(bg, 0, 0, W, H);

            using (var bar = new SolidBrush(Color.FromArgb(18, 21, 32)))
            using (var pen = new Pen(ColBorder, 1f))
            using (var ac = new SolidBrush(ColAccent))
            using (var tb = new SolidBrush(ColText))
            using (var db = new SolidBrush(ColDim))
            {
                g.FillRectangle(bar, 0, 0, W, 38);
                g.DrawLine(pen, 0, 38, W, 38);
                g.FillEllipse(ac, 15, 14, 9, 9);
                g.DrawString("DYNAMIC ISLAND  •  ОБНОВЛЕНИЕ", _fTitle, tb, new RectangleF(32, 0, 320, 38), _sfL);
                g.DrawString("ТЕКУЩАЯ v" + UpdateManager.CurrentVersionStr, _fTiny, db, new RectangleF(W - 210, 0, 132, 38), _sfL);
            }
            Btn(g, new RectangleF(W - 72, 7, 58, 24), "ЗАКРЫТЬ", 0, delegate { _um.DismissedForSession = true; Close(); });

            using (GraphicsPath outerFrame = RR(new RectangleF(0.5f, 0.5f, W - 1f, H - 1f), 14f))
            using (var outerPen = new Pen(Color.FromArgb(46, 255, 255, 255), 1.1f))
            {
                g.DrawPath(outerPen, outerFrame);
            }

            UpdateCheckState st = _um.State;
            var body = new RectangleF(18f, 48f, W - 36f, H - 64f);
            float btnY = H - 50f;

            if (st == UpdateCheckState.Available)
            {
                using (var latest = new SolidBrush(ColAccent))
                using (var cur = new SolidBrush(ColMuted))
                using (var mut = new SolidBrush(ColMuted))
                {
                    g.DrawString("v" + UpdateManager.CurrentVersionStr, _fHuge, cur, new RectangleF(body.X, body.Y + 2, 120, 38), _sfL);
                    g.DrawString("→", _fHuge, mut, new RectangleF(body.X + 110, body.Y + 2, 40, 38), _sfC);
                    g.DrawString("v" + _um.LatestVersionStr, _fHuge, latest, new RectangleF(body.X + 150, body.Y + 2, 200, 38), _sfL);
                    g.DrawString("ДОСТУПНО ОБНОВЛЕНИЕ  •  " + _um.RepoSlug, _fTiny, mut, new RectangleF(body.X, body.Y + 42, body.Width, 16), _sfL);
                }
                using (var led = new SolidBrush(ColLime)) g.FillEllipse(led, body.Right - 14, body.Y + 14, 8, 8);

                var box = new RectangleF(body.X, body.Y + 66, body.Width, btnY - body.Y - 78f);
                using (GraphicsPath bp = RR(box, 5f))
                using (var bb = new SolidBrush(ColInset))
                using (var bpn = new Pen(ColBorder, 1f))
                {
                    g.FillPath(bb, bp);
                    g.DrawPath(bpn, bp);
                }
                using (var hb = new SolidBrush(ColAccent))
                    g.DrawString("[CHANGELOG]", _fTiny, hb, new RectangleF(box.X + 10, box.Y + 4, 140, 16), _sfL);

                var view = new RectangleF(box.X + 8, box.Y + 24, box.Width - 22, box.Height - 30);
                string notes = PlainNotes(_um.ReleaseNotes);
                SizeF sz = g.MeasureString(notes, _fBody, (int)view.Width);
                _maxScroll = Math.Max(0f, sz.Height - view.Height + 6f);
                _scroll = Math.Max(0f, Math.Min(_maxScroll, _scroll));

                using (Region prev = g.Clip)
                {
                    g.SetClip(view);
                    using (var nb = new SolidBrush(Color.FromArgb(226, 228, 236)))
                        g.DrawString(notes, _fBody, nb, new RectangleF(view.X, view.Y - _scroll, view.Width, sz.Height + 4f));
                    g.Clip = prev;
                }

                if (_maxScroll > 1f)
                {
                    var track = new RectangleF(box.Right - 9, view.Y, 3, view.Height);
                    float th = Math.Max(18f, view.Height * (view.Height / (view.Height + _maxScroll)));
                    float ty = track.Y + (track.Height - th) * (_scroll / _maxScroll);
                    using (var tr = new SolidBrush(Color.FromArgb(24, 255, 255, 255)))
                    using (var th2 = new SolidBrush(ColAccent))
                    {
                        g.FillRectangle(tr, track);
                        g.FillRectangle(th2, track.X, ty, track.Width, th);
                    }
                }

                string sha = _um.ExpectedSha256;
                using (var sb = new SolidBrush(ColDim))
                    g.DrawString(string.IsNullOrEmpty(sha) ? ("ИСТОЧНИК: " + _um.RepoSlug + "/main/release  •  PE-ПРОВЕРКА ВКЛЮЧЕНА") : ("SHA-256: " + sha.Substring(0, 16) + "…  ПРОВЕРКА ВКЛЮЧЕНА"),
                        _fTiny, sb, new RectangleF(body.X, btnY - 14, body.Width, 12), _sfL);

                Btn(g, new RectangleF(body.X, btnY + 2, 226, 32), "ОБНОВИТЬ СЕЙЧАС", 1, delegate { _um.StartDownloadAndApplyAsync(); Invalidate(); });
                Btn(g, new RectangleF(body.X + 234, btnY + 2, 124, 32), "ПОЗЖЕ", 0, delegate { _um.DismissedForSession = true; Close(); });
                Btn(g, new RectangleF(body.X + 366, btnY + 2, body.Width - 366, 32), "ПРОПУСТИТЬ ВЕРСИЮ", 2, delegate
                {
                    _cfg.skipped_version = _um.LatestVersionStr;
                    ConfigManager.Save(_cfg);
                    _um.DismissedForSession = true;
                    Close();
                });
                return;
            }

            if (st == UpdateCheckState.Downloading || st == UpdateCheckState.Installing)
            {
                using (var tb = new SolidBrush(ColText))
                using (var mb = new SolidBrush(ColMuted))
                using (var ab = new SolidBrush(ColAccent))
                {
                    g.DrawString(st == UpdateCheckState.Installing ? "УСТАНОВКА ОБНОВЛЕНИЯ" : "ЗАГРУЗКА ОБНОВЛЕНИЯ", _fMono, tb, new RectangleF(body.X, body.Y + 60, body.Width, 24), _sfC);
                    g.DrawString("v" + UpdateManager.CurrentVersionStr + "  →  v" + _um.LatestVersionStr, _fHuge, ab, new RectangleF(body.X, body.Y + 90, body.Width, 40), _sfC);
                    g.DrawString(_um.StatusText, _fTiny, mb, new RectangleF(body.X, body.Y + 138, body.Width, 18), _sfC);
                }
                var track = new RectangleF(body.X + 20, body.Y + 168, body.Width - 40, 10);
                using (GraphicsPath tp = RR(track, 3f))
                using (var tbk = new SolidBrush(Color.FromArgb(30, 255, 255, 255)))
                    g.FillPath(tbk, tp);
                float prog = Math.Max(0.02f, Math.Min(1f, _um.DownloadProgress));
                var fill = new RectangleF(track.X, track.Y, track.Width * prog, track.Height);
                using (GraphicsPath fp = RR(fill, 3f))
                using (var fb = new SolidBrush(ColAccent))
                    g.FillPath(fb, fp);
                using (var pb = new SolidBrush(ColText))
                    g.DrawString(((int)Math.Round(prog * 100f)) + "%", _fMono, pb, new RectangleF(body.X, body.Y + 184, body.Width, 22), _sfC);
                using (var nb = new SolidBrush(ColDim))
                    g.DrawString("После загрузки Dynamic Island перезапустится автоматически.", _fTiny, nb, new RectangleF(body.X, body.Y + 214, body.Width, 18), _sfC);
                return;
            }

            string head = "";
            string sub = "";
            Color headCol = ColText;
            if (st == UpdateCheckState.Checking) { head = "ПРОВЕРКА ОБНОВЛЕНИЙ…"; sub = "Запрос к main/release/version.json: " + _um.RepoSlug; }
            else if (st == UpdateCheckState.UpToDate) { head = "✓ ВЫ НА АКТУАЛЬНОЙ ВЕРСИИ"; sub = "Установлена v" + UpdateManager.CurrentVersionStr + "  •  " + _um.RepoSlug; headCol = ColLime; }
            else if (st == UpdateCheckState.NoReleases) { head = "РЕЛИЗОВ ПОКА НЕТ"; sub = _um.ErrorText; headCol = Color.FromArgb(255, 189, 46); }
            else if (st == UpdateCheckState.Error) { head = "ОШИБКА ПРОВЕРКИ"; sub = _um.ErrorText; headCol = Color.FromArgb(255, 105, 95); }
            else { head = "ЦЕНТР ОБНОВЛЕНИЙ"; sub = "Нажмите «ПРОВЕРИТЬ» для проверки main/release/version.json."; }

            using (var hb = new SolidBrush(headCol))
                g.DrawString(head, _fHead, hb, new RectangleF(body.X, body.Y + 58, body.Width, 34), _sfC);
            using (var sb = new SolidBrush(ColMuted))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
            {
                g.DrawString(sub, _fBody, sb, new RectangleF(body.X + 24, body.Y + 104, body.Width - 48, 90), sf);
            }
            if (st == UpdateCheckState.Checking)
            {
                var track = new RectangleF(body.X + 60, body.Y + 190, body.Width - 120, 6);
                using (var tbk = new SolidBrush(Color.FromArgb(30, 255, 255, 255))) g.FillRectangle(tbk, track);
                float ph = (Environment.TickCount % 1100) / 1100f;
                float w = track.Width * 0.30f;
                float x = track.X + (track.Width + w) * ph - w;
                using (Region prev = g.Clip)
                {
                    g.SetClip(track);
                    using (var ab = new SolidBrush(ColAccent)) g.FillRectangle(ab, x, track.Y, w, track.Height);
                    g.Clip = prev;
                }
                return;
            }

            if (st == UpdateCheckState.NoReleases)
            {
                Btn(g, new RectangleF(body.X, btnY, 250, 32), "ОТКРЫТЬ ПАПКУ RELEASE", 1, delegate { DoOpenReleases(); });
                Btn(g, new RectangleF(body.X + 258, btnY, body.Width - 258, 32), "ПРОВЕРИТЬ СНОВА", 0, delegate { DoCheck(); });
            }
            else if (st == UpdateCheckState.Error)
            {
                Btn(g, new RectangleF(body.X, btnY, 250, 32), "ПОВТОРИТЬ", 1, delegate
                {
                    if (_um.IsUpdateAvailable && !string.IsNullOrEmpty(_um.DownloadUrl)) _um.StartDownloadAndApplyAsync(); else DoCheck();
                    Invalidate();
                });
                Btn(g, new RectangleF(body.X + 258, btnY, body.Width - 258, 32), "ОТКРЫТЬ ПАПКУ RELEASE", 0, delegate { DoOpenReleases(); });
            }
            else
            {
                Btn(g, new RectangleF(body.X, btnY, 250, 32), "ПРОВЕРИТЬ СНОВА", 1, delegate { DoCheck(); });
                Btn(g, new RectangleF(body.X + 258, btnY, body.Width - 258, 32), "ЗАКРЫТЬ", 0, delegate { Close(); });
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_maxScroll <= 0f) return;
            _scroll = Math.Max(0f, Math.Min(_maxScroll, _scroll - Math.Sign(e.Delta) * 36f));
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var pt = ToLogical(e.Location);
            foreach (Hit h in _hits)
            {
                if (h.Rect.Contains(pt)) { h.Click(); return; }
            }
            if (pt.Y <= 34f) { NativeWin32.BeginNativeCaptionDrag(Handle); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _mouse = ToLogical(e.Location);
            int hovIdx = -1;
            for (int i = 0; i < _hits.Count; i++)
            {
                if (_hits[i].Rect.Contains(_mouse)) { hovIdx = i; break; }
            }
            if (hovIdx != _lastHoverIdx)
            {
                _lastHoverIdx = hovIdx;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
        }
    }
    public sealed class SettingsForm : Form
    {
        private readonly IslandConfigData _cfg;
        public event Action SettingsSaved;
        public event Action ManualUpdateCheckRequested;
        public UpdateManager Updater { get; set; }
        private UpdateCheckState _lastShownUpdState = UpdateCheckState.Idle;

        // Dynamic Studio Palette (Live-Switchable: Kinetic Dark, Daylight Light, Cyber Neon, Monochrome, Custom + Island Sync)
        private Color ColChassis = Color.FromArgb(11, 11, 13);
        private Color ColHeaderBar = Color.FromArgb(14, 14, 17);
        private Color ColStageBg = Color.FromArgb(14, 14, 17);
        private readonly Color ColPureIsland = Color.FromArgb(0, 0, 0);
        private Color ColDeckCard = Color.FromArgb(18, 18, 21);
        private Color ColDeckHover = Color.FromArgb(26, 26, 31);
        private Color ColDeckInset = Color.FromArgb(13, 13, 16);
        private Color ColWellBg = Color.FromArgb(9, 9, 11);
        private Color ColBorder = Color.FromArgb(21, 255, 255, 255);
        private Color ColBorderHi = Color.FromArgb(56, 255, 255, 255);
        private Color ColAccent = Color.FromArgb(255, 85, 0);
        private Color ColAccentHover = Color.FromArgb(255, 106, 28);
        private Color ColLime = Color.FromArgb(200, 255, 0);
        private Color ColTextMain = Color.FromArgb(242, 243, 247);
        private Color ColTextMuted = Color.FromArgb(138, 142, 154);
        private Color ColTextDim = Color.FromArgb(92, 96, 108);
        private Color ColOnAccentText = Color.FromArgb(12, 12, 14);
        private bool _isLightTheme = false;

        private Color ColAccentAlpha(int a)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, a)), ColAccent.R, ColAccent.G, ColAccent.B);
        }

        private Color ColInkAlpha(int a)
        {
            int ca = Math.Max(0, Math.Min(255, a));
            return _isLightTheme ? Color.FromArgb(ca, 16, 22, 38) : Color.FromArgb(ca, 255, 255, 255);
        }

        private void RefreshSettingsPalette()
        {
            string preset = _cfg.settings_theme_preset ?? "Kinetic Dark";
            Color defAcc = Color.FromArgb(255, 85, 0);
            Color defSec = Color.FromArgb(200, 255, 0);

            if (preset == "Daylight Light")
            {
                _isLightTheme = true;
                ColChassis = Color.FromArgb(239, 241, 246);
                ColHeaderBar = Color.FromArgb(229, 233, 241);
                ColStageBg = Color.FromArgb(231, 235, 243);
                ColDeckCard = Color.FromArgb(255, 255, 255);
                ColDeckHover = Color.FromArgb(243, 246, 252);
                ColDeckInset = Color.FromArgb(234, 238, 246);
                ColWellBg = Color.FromArgb(223, 228, 239);
                defAcc = Color.FromArgb(10, 132, 255);
                defSec = Color.FromArgb(16, 185, 129);
            }
            else if (preset == "Cyber Neon")
            {
                _isLightTheme = false;
                ColChassis = Color.FromArgb(7, 9, 19);
                ColHeaderBar = Color.FromArgb(10, 14, 28);
                ColStageBg = Color.FromArgb(10, 13, 26);
                ColDeckCard = Color.FromArgb(16, 21, 40);
                ColDeckHover = Color.FromArgb(24, 32, 58);
                ColDeckInset = Color.FromArgb(11, 15, 30);
                ColWellBg = Color.FromArgb(6, 8, 17);
                defAcc = Color.FromArgb(34, 211, 238);
                defSec = Color.FromArgb(236, 72, 153);
            }
            else if (preset == "Monochrome")
            {
                _isLightTheme = false;
                ColChassis = Color.FromArgb(14, 14, 16);
                ColHeaderBar = Color.FromArgb(18, 18, 21);
                ColStageBg = Color.FromArgb(17, 17, 20);
                ColDeckCard = Color.FromArgb(24, 24, 28);
                ColDeckHover = Color.FromArgb(35, 35, 41);
                ColDeckInset = Color.FromArgb(18, 18, 21);
                ColWellBg = Color.FromArgb(10, 10, 12);
                defAcc = Color.FromArgb(228, 228, 234);
                defSec = Color.FromArgb(161, 161, 170);
            }
            else
            {
                _isLightTheme = false;
                ColChassis = Color.FromArgb(11, 11, 13);
                ColHeaderBar = Color.FromArgb(14, 14, 17);
                ColStageBg = Color.FromArgb(14, 14, 17);
                ColDeckCard = Color.FromArgb(18, 18, 21);
                ColDeckHover = Color.FromArgb(26, 26, 31);
                ColDeckInset = Color.FromArgb(13, 13, 16);
                ColWellBg = Color.FromArgb(9, 9, 11);
                defAcc = Color.FromArgb(255, 85, 0);
                defSec = Color.FromArgb(200, 255, 0);
            }

            if (preset == "Custom" && !string.IsNullOrWhiteSpace(_cfg.settings_custom_bg_hex))
            {
                Color baseBg = ColorThemeUtils.ParseHex(_cfg.settings_custom_bg_hex, Color.FromArgb(14, 16, 22));
                _isLightTheme = ColorThemeUtils.GetLuminance(baseBg) >= 140.0;
                if (_isLightTheme)
                {
                    ColChassis = baseBg;
                    ColHeaderBar = ColorThemeUtils.Blend(baseBg, Color.Black, 0.05f);
                    ColStageBg = ColorThemeUtils.Blend(baseBg, Color.Black, 0.04f);
                    ColDeckCard = ColorThemeUtils.Blend(baseBg, Color.White, 0.65f);
                    ColDeckHover = ColorThemeUtils.Blend(baseBg, Color.White, 0.35f);
                    ColDeckInset = ColorThemeUtils.Blend(baseBg, Color.Black, 0.04f);
                    ColWellBg = ColorThemeUtils.Blend(baseBg, Color.Black, 0.09f);
                }
                else
                {
                    ColChassis = baseBg;
                    ColHeaderBar = ColorThemeUtils.Blend(baseBg, Color.White, 0.03f);
                    ColStageBg = ColorThemeUtils.Blend(baseBg, Color.White, 0.025f);
                    ColDeckCard = ColorThemeUtils.Blend(baseBg, Color.White, 0.055f);
                    ColDeckHover = ColorThemeUtils.Blend(baseBg, Color.White, 0.105f);
                    ColDeckInset = ColorThemeUtils.Blend(baseBg, Color.Black, 0.18f);
                    ColWellBg = ColorThemeUtils.Blend(baseBg, Color.Black, 0.35f);
                }
            }

            if (_isLightTheme)
            {
                ColTextMain = Color.FromArgb(18, 22, 33);
                ColTextMuted = Color.FromArgb(78, 86, 106);
                ColTextDim = Color.FromArgb(118, 126, 146);
                ColBorder = Color.FromArgb(32, 15, 22, 40);
                ColBorderHi = Color.FromArgb(76, 15, 22, 40);
            }
            else
            {
                ColTextMain = Color.FromArgb(242, 243, 247);
                ColTextMuted = Color.FromArgb(172, 177, 192);
                ColTextDim = Color.FromArgb(130, 136, 152);
                ColBorder = Color.FromArgb(36, 255, 255, 255);
                ColBorderHi = Color.FromArgb(80, 255, 255, 255);
            }

            Color chosenAcc = defAcc;
            Color chosenSec = defSec;
            if (_cfg.settings_sync_island_accent)
            {
                ColorThemeUtils.ResolveIslandThemeAccents(_cfg.theme_preset, 255, out chosenAcc, out chosenSec);
            }
            else if (preset == "Custom")
            {
                chosenAcc = ColorThemeUtils.ParseHex(_cfg.settings_custom_accent_hex, defAcc);
                chosenSec = ColorThemeUtils.Blend(chosenAcc, _isLightTheme ? Color.FromArgb(16, 185, 129) : Color.White, 0.28f);
            }

            // Guarantee readable contrast on light cards
            if (_isLightTheme && ColorThemeUtils.GetLuminance(chosenAcc) > 195.0)
                chosenAcc = ColorThemeUtils.Blend(chosenAcc, Color.FromArgb(20, 30, 55), 0.38f);
            if (_isLightTheme && ColorThemeUtils.GetLuminance(chosenSec) > 195.0)
                chosenSec = ColorThemeUtils.Blend(chosenSec, Color.FromArgb(16, 120, 85), 0.38f);

            if (!_isLightTheme && ColorThemeUtils.GetLuminance(chosenAcc) < 105.0)
                chosenAcc = ColorThemeUtils.Blend(chosenAcc, Color.White, 0.42f);
            if (!_isLightTheme && ColorThemeUtils.GetLuminance(chosenSec) < 105.0)
                chosenSec = ColorThemeUtils.Blend(chosenSec, Color.White, 0.42f);
            ColAccent = chosenAcc;
            ColLime = chosenSec;
            ColAccentHover = _isLightTheme
                ? ColorThemeUtils.Blend(ColAccent, Color.Black, 0.14f)
                : ColorThemeUtils.Blend(ColAccent, Color.White, 0.16f);
            ColOnAccentText = ColorThemeUtils.GetLuminance(ColAccent) > 142.0
                ? Color.FromArgb(12, 13, 16)
                : Color.FromArgb(250, 251, 255);

            BackColor = ColChassis;
            ForeColor = ColTextMain;
            if (_inlineBox != null)
            {
                _inlineBox.BackColor = ColDeckInset;
                _inlineBox.ForeColor = ColAccent;
            }
        }

        private void PickColorInteractive(Color current, Action<Color> onChosen)
        {
            using (var cd = new ColorDialog())
            {
                cd.Color = current;
                cd.FullOpen = true;
                cd.AnyColor = true;
                if (cd.ShowDialog(this) == DialogResult.OK && onChosen != null)
                {
                    onChosen(cd.Color);
                    RefreshSettingsPalette();
                    ApplyLive();
                }
            }
        }

        private enum StagePreviewMode { Idle = 0, Compact = 1, Expanded = 2, Media = 3, Notify = 4 }

        private int _activeTab = 0;          // 0..3 Mode Rail
        private int _inspectorSubMode = 0;   // 0 = Timer & Audio, 1 = Player & EQ, 2 = Vault & Watchdog
        private StagePreviewMode _stageMode = StagePreviewMode.Compact;
        private string _filterQuery = "";
        private bool _editingFilter = false;

        // Live 60Hz Stage Physics & Oscilloscope State
        private readonly System.Windows.Forms.Timer _stageTimer;
        private readonly Stopwatch _stageAnimWatch = new Stopwatch();
        private readonly CustomBackgroundEngine _stageBgPreview = new CustomBackgroundEngine();
        private bool _stageAnimating = false;
        private bool _stageExpanding = true;
        private int _stageAnimDurMs = 330;
        private float _stageStartW = 310f, _stageStartH = 36f, _stageStartExp = 0f;
        private float _stageCurW = 310f, _stageCurH = 36f, _stageCurExp = 0f;
        private float _stageTargetW = 310f, _stageTargetH = 36f, _stageTargetExp = 0f;
        private long _stagePulseStartMs = -9999;
        private float _stageWavePhase = 0f;
        private long _lastModifiedTick = 0;
        private double _settingsFadeOpacity = 0.0;
        private readonly Stopwatch _settingsFadeWatch = new Stopwatch();
        private readonly Stopwatch _stageDtWatch = Stopwatch.StartNew();
        private long _stageLastTicks = 0;
        private int _lastSettingsHoverSig = int.MinValue;

        // Input & Hit-Testing State
        private bool _draggingWindow = false;
        private Point _windowDragOffset;
        private PointF _mousePt = new PointF(-999, -999);

        private sealed class HitZone
        {
            public RectangleF Rect;
            public Action OnClick;
        }

        private sealed class PrecisionSliderHit
        {
            public RectangleF TrackRect;
            public RectangleF WheelRect;
            public int MinVal;
            public int MaxVal;
            public Func<int> Getter;
            public Action<int> Setter;
        }

        private readonly List<HitZone> _hits = new List<HitZone>();
        private readonly List<PrecisionSliderHit> _sliderHits = new List<PrecisionSliderHit>();
        private PrecisionSliderHit _draggingSlider = null;
        private bool _draggingSpatialPad = false;
        private RectangleF _spatialPadRect = RectangleF.Empty;
        private RectangleF _stageIslandHitRect = RectangleF.Empty;

        // Inline Monospace Numeric & Search Input (Zero system dialogs)
        private readonly TextBox _inlineBox;
        private Action<int> _inlineCommitSetter = null;
        private int _inlineMin = 0, _inlineMax = 100;
        private bool _inlineCommitting = false;

        private readonly string[] _railTitles =
        {
            "ФИЗИКА И ФОРМА",
            "МОДУЛИ ОСТРОВА",
            "ЭКРАН И РЕЖИМЫ",
            "СКИН И СИСТЕМА"
        };

        private const int LogicalW = 880;
        private const int LogicalH = 640;
        private float _renderScale = 1.0f;
        private int _eqTargetExpandedMode = 0; // 0 = Compact EQ, 1 = Expanded Island EQ

        private readonly Font _fConsoleBrand = new Font("Consolas", 11.7f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fBentoHeader = new Font("Segoe UI Semibold", 11.2f, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _fLabel = new Font("Segoe UI Semibold", 11.7f, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _fSub = new Font("Segoe UI", 10.4f, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _fChip = new Font("Segoe UI Semibold", 10.6f, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _fMonoBig = new Font("Consolas", 14.6f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fMonoVal = new Font("Consolas", 12.2f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fMonoTiny = new Font("Consolas", 10.1f, FontStyle.Bold, GraphicsUnit.Pixel);

        private readonly StringFormat _sfLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        private readonly StringFormat _sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        private readonly StringFormat _sfRight = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

        public SettingsForm(IslandConfigData cfg)
        {
            _cfg = cfg;
            Text = "Dynamic Island — Kinetic Stage & Deck";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            DoubleBuffered = true;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            BackColor = ColChassis;
            ForeColor = ColTextMain;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            SyncSettingsWindowScale(false);

            _inlineBox = new TextBox
            {
                Visible = false,
                BorderStyle = BorderStyle.None,
                BackColor = ColDeckInset,
                ForeColor = ColAccent,
                Font = new Font("Consolas", 9.6f, FontStyle.Bold),
                TextAlign = HorizontalAlignment.Center
            };
            _inlineBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    CommitInlineInput(true);
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    CommitInlineInput(false);
                }
            };
            _inlineBox.TextChanged += (s, e) =>
            {
                if (_editingFilter && _inlineBox.Visible)
                {
                    _filterQuery = (_inlineBox.Text ?? "").Trim();
                    RouteFilterQuery(_filterQuery);
                    Invalidate();
                }
            };
            _inlineBox.LostFocus += (s, e) => CommitInlineInput(true);
            Controls.Add(_inlineBox);
            RefreshSettingsPalette();

            SyncStageTargetsFromMode(false);
            _stageCurW = _stageTargetW;
            _stageCurH = _stageTargetH;
            _stageCurExp = _stageTargetExp;

            _stageTimer = new System.Windows.Forms.Timer { Interval = 15 };
            _stageTimer.Tick += OnStageTick;
            _stageTimer.Start();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((_inlineBox != null && (_inlineBox.Visible || _inlineBox.Focused)) || (ActiveControl is TextBox))
                return base.ProcessCmdKey(ref msg, keyData);

            int tab = -1;
            if (keyData == Keys.D1 || keyData == Keys.NumPad1) tab = 0;
            else if (keyData == Keys.D2 || keyData == Keys.NumPad2) tab = 1;
            else if (keyData == Keys.D3 || keyData == Keys.NumPad3) tab = 2;
            else if (keyData == Keys.D4 || keyData == Keys.NumPad4) tab = 3;

            if (tab >= 0)
            {
                if (tab != _activeTab)
                {
                    CommitInlineInput(true);
                    _activeTab = tab;
                    Invalidate();
                }
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void RouteFilterQuery(string q)
        {
            if (string.IsNullOrEmpty(q)) return;
            string lq = q.ToLowerInvariant();
            if (lq.Contains("тайм") || lq.Contains("помод") || lq.Contains("звук") || lq.Contains("мелод"))
            {
                _activeTab = 1; _inspectorSubMode = 0;
            }
            else if (lq.Contains("эква") || lq.Contains("спектр") || lq.Contains("волн") || lq.Contains("зерк") || lq.Contains("визуал"))
            {
                _activeTab = 1; _inspectorSubMode = 2;
            }
            else if (lq.Contains("плеер") || lq.Contains("муз") || lq.Contains("облож") || lq.Contains("лайк"))
            {
                _activeTab = 1; _inspectorSubMode = 1;
            }
            else if (lq.Contains("скрин") || lq.Contains("закач") || lq.Contains("сон") || lq.Contains("watch") || lq.Contains("drop") || lq.Contains("батар") || lq.Contains("час"))
            {
                _activeTab = 1; _inspectorSubMode = 2;
            }
            else if (lq.Contains("видео") || lq.Contains("кино") || lq.Contains("youtube") || lq.Contains("vlc") || lq.Contains("монит") || lq.Contains("экран") || lq.Contains("игр") || lq.Contains("призр") || lq.Contains("микр") || lq.Contains("отступ") || lq.Contains("сдвиг"))
            {
                _activeTab = 2;
            }
            else if (lq.Contains("gif") || lq.Contains("фото") || lq.Contains("цвет") || lq.Contains("тем") || lq.Contains("скин") || lq.Contains("автозап") || lq.Contains("обнов") || lq.Contains("блик"))
            {
                _activeTab = 3;
            }
            else if (lq.Contains("шир") || lq.Contains("выс") || lq.Contains("пруж") || lq.Contains("скор") || lq.Contains("радиус") || lq.Contains("масштаб"))
            {
                _activeTab = 0;
            }
        }

        private bool MatchesFilter(string text)
        {
            if (string.IsNullOrEmpty(_filterQuery) || string.IsNullOrEmpty(text)) return false;
            return text.IndexOf(_filterQuery, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private float EvaluateStageSpring(float t, bool expanding)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            float zeta = expanding
                ? Math.Max(0.45f, Math.Min(0.95f, 1.30f - (_cfg.spring_overshoot_pct / 190f)))
                : 0.94f;
            float omega0 = expanding ? 11.4f : 10.4f;
            float omegaD = omega0 * (float)Math.Sqrt(Math.Max(0.01f, 1.0f - zeta * zeta));
            float env = (float)Math.Exp(-zeta * omega0 * t);
            return 1.0f - env * ((float)Math.Cos(omegaD * t) + (zeta * omega0 / omegaD) * (float)Math.Sin(omegaD * t));
        }

        private void SyncStageTargetsFromMode(bool animate)
        {
            float tw = _cfg.idle_width;
            float th = _cfg.idle_height;
            float texp = 0f;

            if (_stageMode == StagePreviewMode.Idle)
            {
                tw = _cfg.idle_width;
                th = _cfg.idle_height;
                texp = 0f;
            }
            else if (_stageMode == StagePreviewMode.Compact)
            {
                tw = Math.Max(_cfg.idle_width, 310);
                th = _cfg.idle_height;
                texp = 0f;
            }
            else if (_stageMode == StagePreviewMode.Media)
            {
                tw = Math.Max(_cfg.idle_width + 44, 348);
                th = Math.Max(_cfg.idle_height + 6, 42);
                texp = 0f;
            }
            else if (_stageMode == StagePreviewMode.Notify)
            {
                tw = Math.Max(_cfg.idle_width + 96, 396);
                th = Math.Max(_cfg.idle_height + 10, 46);
                texp = 0f;
            }
            else // Expanded
            {
                tw = _cfg.expanded_width;
                th = _cfg.expanded_height;
                texp = 1f;
            }

            if (!animate)
            {
                _stageTargetW = tw; _stageTargetH = th; _stageTargetExp = texp;
                return;
            }

            _stageStartW = _stageCurW;
            _stageStartH = _stageCurH;
            _stageStartExp = _stageCurExp;
            _stageTargetW = tw;
            _stageTargetH = th;
            _stageTargetExp = texp;
            _stageExpanding = (tw * th >= _stageStartW * _stageStartH);
            _stageAnimDurMs = Math.Max(110, _cfg.anim_duration_ms);
            _stageAnimWatch.Restart();
            _stageAnimating = true;
        }

        private void TriggerTestPulse()
        {
            _stagePulseStartMs = Environment.TickCount;
            _stageStartW = _stageTargetW * 0.76f;
            _stageStartH = _stageTargetH * 0.80f;
            _stageStartExp = _stageCurExp;
            _stageCurW = _stageStartW;
            _stageCurH = _stageStartH;
            _stageExpanding = true;
            _stageAnimDurMs = Math.Max(120, _cfg.anim_duration_ms);
            _stageAnimWatch.Restart();
            _stageAnimating = true;
            Invalidate();
        }

        private void OnStageTick(object sender, EventArgs e)
        {
            bool dirty = false;
            if (_settingsFadeOpacity < 1.0)
            {
                double ft = Math.Min(1.0, _settingsFadeWatch.Elapsed.TotalMilliseconds / 135.0);
                double finv = 1.0 - ft;
                _settingsFadeOpacity = 1.0 - finv * finv * finv;
                try { Opacity = _settingsFadeOpacity; } catch { }
                if (ft >= 1.0) { _settingsFadeOpacity = 1.0; try { Opacity = 1.0; } catch { } }
            }
            long nowT = _stageDtWatch.ElapsedTicks;
            float dt = _stageLastTicks > 0 ? Math.Max(0.001f, Math.Min(0.05f, (float)(nowT - _stageLastTicks) / Stopwatch.Frequency)) : 0.016f;
            _stageLastTicks = nowT;
            _stageWavePhase += 9.6f * dt;
            if (Updater != null && Updater.State != _lastShownUpdState) { _lastShownUpdState = Updater.State; dirty = true; }

            if (_stageAnimating)
            {
                float rawT = Math.Max(0f, Math.Min(1f, _stageAnimWatch.ElapsedMilliseconds / (float)_stageAnimDurMs));
                float s = EvaluateStageSpring(rawT, _stageExpanding);
                _stageCurW = _stageStartW + (_stageTargetW - _stageStartW) * s;
                _stageCurH = _stageStartH + (_stageTargetH - _stageStartH) * s;
                _stageCurExp = Math.Max(0f, Math.Min(1f, _stageStartExp + (_stageTargetExp - _stageStartExp) * s));
                if (rawT >= 1.0f)
                {
                    _stageCurW = _stageTargetW;
                    _stageCurH = _stageTargetH;
                    _stageCurExp = _stageTargetExp;
                    _stageAnimating = false;
                }
                dirty = true;
            }
            else
            {
                // Smooth immediate tracking when user drags geometry sliders
                if (Math.Abs(_stageCurW - _stageTargetW) > 0.4f || Math.Abs(_stageCurH - _stageTargetH) > 0.4f)
                {
                    _stageCurW += (_stageTargetW - _stageCurW) * 0.38f;
                    _stageCurH += (_stageTargetH - _stageCurH) * 0.38f;
                    _stageCurExp += (_stageTargetExp - _stageCurExp) * 0.38f;
                    dirty = true;
                }
                else
                {
                    _stageCurW = _stageTargetW;
                    _stageCurH = _stageTargetH;
                    _stageCurExp = _stageTargetExp;
                }
            }

            if (_stageBgPreview.AdvanceAnimationFrame())
                dirty = true;

            if (_stageMode != StagePreviewMode.Idle || (Environment.TickCount - _stagePulseStartMs) < 900)
                dirty = true;

            if (dirty)
                Invalidate(new Rectangle(0, 0, Width, Math.Min(Height, (int)Math.Ceiling(324f * _renderScale))));
        }

        private void BeginInlineNumericEdit(RectangleF boxRc, int curVal, int minVal, int maxVal, Action<int> setter)
        {
            CommitInlineInput(true);
            _editingFilter = false;
            _inlineMin = minVal;
            _inlineMax = maxVal;
            _inlineCommitSetter = setter;

            _inlineBox.TextAlign = HorizontalAlignment.Center;
            float sc = Math.Max(0.75f, _renderScale);
            int ih = Math.Max(15, (int)Math.Round(16f * sc));
            _inlineBox.SetBounds(
                (int)Math.Round((boxRc.X + 2f) * sc),
                (int)Math.Round((boxRc.Y + (boxRc.Height - 16f) / 2f) * sc),
                Math.Max(38, (int)Math.Round((boxRc.Width - 4f) * sc)),
                ih);
            _inlineBox.Text = curVal.ToString();
            _inlineBox.Visible = true;
            _inlineBox.BringToFront();
            _inlineBox.Focus();
            _inlineBox.SelectAll();
        }

        private void BeginInlineFilterEdit(RectangleF boxRc)
        {
            CommitInlineInput(true);
            _editingFilter = true;
            _inlineCommitSetter = null;

            _inlineBox.TextAlign = HorizontalAlignment.Left;
            float sc = Math.Max(0.75f, _renderScale);
            int ih = Math.Max(15, (int)Math.Round(16f * sc));
            _inlineBox.SetBounds(
                (int)Math.Round((boxRc.X + 22f) * sc),
                (int)Math.Round((boxRc.Y + (boxRc.Height - 16f) / 2f) * sc),
                Math.Max(54, (int)Math.Round((boxRc.Width - 26f) * sc)),
                ih);
            _inlineBox.Text = _filterQuery;
            _inlineBox.Visible = true;
            _inlineBox.BringToFront();
            _inlineBox.Focus();
            _inlineBox.SelectAll();
        }

        private void CommitInlineInput(bool applyValue)
        {
            if (_inlineCommitting || !_inlineBox.Visible) return;
            _inlineCommitting = true;
            try
            {
                if (_editingFilter)
                {
                    if (!applyValue) _filterQuery = "";
                    _editingFilter = false;
                    _inlineBox.Visible = false;
                    Invalidate();
                    return;
                }

                var setter = _inlineCommitSetter;
                _inlineCommitSetter = null;
                string raw = (_inlineBox.Text ?? "").Trim()
                    .Replace("%", "").Replace("px", "").Replace("мс", "").Replace("ms", "")
                    .Replace("мин", "").Replace("s", "").Replace("x", "").Replace("+", "").Trim();
                _inlineBox.Visible = false;

                if (applyValue && setter != null)
                {
                    int parsed;
                    if (int.TryParse(raw, out parsed))
                    {
                        parsed = Math.Max(_inlineMin, Math.Min(_inlineMax, parsed));
                        setter(parsed);
                        ApplyLive();
                    }
                }
                Invalidate();
            }
            finally
            {
                _inlineCommitting = false;
            }
        }

        private void SyncSettingsWindowScale(bool preserveCenter)
        {
            float dpi = 96f;
            try { if (IsHandleCreated) { uint wd = NativeWin32.GetDpiForWindow(Handle); if (wd >= 72 && wd <= 384) dpi = wd; } } catch { }
            if (dpi == 96f) { try { using (Graphics g = CreateGraphics()) dpi = g.DpiX; } catch { } }

            // Follow Windows DPI natively + subtle gentle response to ui_scale_percent while never overflowing screen working area
            float uiFactor = 1.0f + ((_cfg.ui_scale_percent - 100f) / 100f) * 0.35f;
            float desired = (dpi / 96f) * Math.Max(0.86f, Math.Min(1.22f, uiFactor));

            Rectangle wa = Screen.FromControl(this).WorkingArea;
            float maxW = Math.Max(0.80f, (wa.Width - 20f) / LogicalW);
            float maxH = Math.Max(0.80f, (wa.Height - 20f) / LogicalH);
            float clamped = Math.Max(0.82f, Math.Min(desired, Math.Min(maxW, maxH)));

            int targetW = (int)Math.Round(LogicalW * clamped);
            int targetH = (int)Math.Round(LogicalH * clamped);
            _renderScale = clamped;

            if (ClientSize.Width != targetW || ClientSize.Height != targetH)
            {
                Point oldCenter = new Point(Left + Width / 2, Top + Height / 2);
                ClientSize = new Size(targetW, targetH);
                int rad = Math.Max(8, (int)Math.Round(10f * _renderScale));
                NativeWin32.SetRoundedRegionSafe(this, Width + 1, Height + 1, rad);
                if (_inlineBox != null)
                {
                    try
                    {
                        Font oldFont = _inlineBox.Font;
                        _inlineBox.Font = new Font("Consolas", Math.Max(10f, 12.6f * _renderScale), FontStyle.Bold, GraphicsUnit.Pixel);
                        if (oldFont != null) oldFont.Dispose();
                    }
                    catch { }
                }
                if (preserveCenter && IsHandleCreated && !_draggingSlider_ActiveSafe())
                {
                    int nx = Math.Max(wa.Left + 4, Math.Min(wa.Right - Width - 4, oldCenter.X - Width / 2));
                    int ny = Math.Max(wa.Top + 4, Math.Min(wa.Bottom - Height - 4, oldCenter.Y - Height / 2));
                    Location = new Point(nx, ny);
                }
            }
        }

        private bool _draggingSlider_ActiveSafe()
        {
            return _draggingSlider != null;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SyncSettingsWindowScale(true);
            NativeWin32.TryEnableDwmRoundedCorners(Handle);
            _settingsFadeOpacity = 0.0;
            try { Opacity = 0.0; } catch { }
            _settingsFadeWatch.Restart();
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == NativeWin32.WM_DPICHANGED)
            {
                SyncSettingsWindowScale(true);
                Invalidate();
            }
        }

        private PointF ToLogicalPt(Point clientPt)
        {
            float s = Math.Max(0.5f, _renderScale);
            return new PointF(clientPt.X / s, clientPt.Y / s);
        }

        private bool _autostartApplied = false;
        private bool _lastAutostartApplied = false;

        private void ApplyLive()
        {
            _lastModifiedTick = Environment.TickCount;
            RefreshSettingsPalette();
            if (_draggingSlider == null) SyncSettingsWindowScale(true);
            SyncStageTargetsFromMode(false);
            if (!_autostartApplied || _lastAutostartApplied != _cfg.autostart)
            {
                _autostartApplied = true;
                _lastAutostartApplied = _cfg.autostart;
                ConfigManager.SetAutostart(_cfg.autostart);
            }
            ConfigManager.Save(_cfg);
            if (SettingsSaved != null) SettingsSaved();
            Invalidate();
        }

        private static GraphicsPath SharpRoundRect(RectangleF r, float rad)
        {
            float d = Math.Min(rad * 2f, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            if (d <= 1f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private void GetPreviewThemeColors(int alpha, out Color c1, out Color c2)
        {
            ColorThemeUtils.ResolveIslandThemeAccents(_cfg.theme_preset, alpha, out c1, out c2);
        }
        // =====================================================================
        // REUSABLE CUSTOM CONTROLS (Zero System Widgets, Zero Blur, 1px Borders)
        // =====================================================================
        private void DrawBentoCell(Graphics g, RectangleF rc, string title, string rightMeta = "")
        {
            bool hovered = rc.Contains(_mousePt) && _draggingSlider == null && !_draggingSpatialPad;
            bool filterHit = MatchesFilter(title) || MatchesFilter(rightMeta);

            using (GraphicsPath path = SharpRoundRect(rc, 6f))
            using (var bgBr = new SolidBrush(ColDeckCard))
            using (var pen = new Pen(filterHit ? ColAccent : (hovered ? ColBorderHi : ColBorder), 1f))
            {
                g.FillPath(bgBr, path);
                g.DrawPath(pen, path);
            }

            // Crisp 1px header divider
            float headH = 24f;
            using (var divPen = new Pen(ColBorder, 1f))
                g.DrawLine(divPen, rc.X + 1f, rc.Y + headH, rc.Right - 1f, rc.Y + headH);

            using (var titleBr = new SolidBrush(ColTextMuted))
            using (var metaBr = new SolidBrush(ColTextDim))
            {
                float rightReserve = string.IsNullOrEmpty(rightMeta) ? 16f : 134f;
                g.DrawString(title, _fBentoHeader, titleBr, new RectangleF(rc.X + 10f, rc.Y, rc.Width - rightReserve, headH), _sfLeft);
                if (!string.IsNullOrEmpty(rightMeta))
                    g.DrawString(rightMeta, _fMonoTiny, metaBr, new RectangleF(rc.Right - 130f, rc.Y, 120f, headH), _sfRight);
            }
        }

        private void DrawHardwareButton(Graphics g, RectangleF rc, string label, bool primaryAccent, bool danger, Action onClick)
        {
            bool hov = rc.Contains(_mousePt);
            Color bg = primaryAccent
                ? (hov ? ColAccentHover : ColAccent)
                : (danger
                    ? (_isLightTheme ? (hov ? Color.FromArgb(254, 215, 215) : Color.FromArgb(254, 232, 232)) : (hov ? Color.FromArgb(52, 22, 24) : Color.FromArgb(28, 16, 18)))
                    : (hov ? ColDeckHover : ColDeckCard));
            Color border = primaryAccent
                ? ColAccentHover
                : (danger ? Color.FromArgb(145, 239, 68, 68) : (hov ? ColBorderHi : ColBorder));
            Color fg = primaryAccent
                ? ColOnAccentText
                : (danger ? (_isLightTheme ? Color.FromArgb(185, 28, 28) : Color.FromArgb(255, 105, 95)) : ColTextMain);

            using (GraphicsPath p = SharpRoundRect(rc, 4f))
            using (var b = new SolidBrush(bg))
            using (var pen = new Pen(border, 1f))
            using (var tb = new SolidBrush(fg))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
                g.DrawString(label, _fMonoTiny, tb, rc, _sfCenter);
            }
            if (onClick != null)
                _hits.Add(new HitZone { Rect = rc, OnClick = () => { CommitInlineInput(true); onClick(); } });
        }

        private void DrawPrecisionTickSlider(
            Graphics g,
            RectangleF cellRc,
            string label,
            int curVal,
            int minVal,
            int maxVal,
            string formattedReadout,
            int tickCount,
            Func<int> getter,
            Action<int> setter)
        {
            bool hov = cellRc.Contains(_mousePt);
            bool filterHit = MatchesFilter(label);

            using (GraphicsPath cp = SharpRoundRect(cellRc, 5f))
            using (var cb = new SolidBrush(hov ? ColDeckHover : ColDeckInset))
            using (var cPen = new Pen(filterHit ? ColAccent : (hov ? ColBorderHi : ColBorder), 1f))
            {
                g.FillPath(cb, cp);
                g.DrawPath(cPen, cp);
            }

            bool compactCell = (cellRc.Height < 42f);
            float topPad = compactCell ? 2.5f : 4f;
            float topRowH = compactCell ? 15.5f : 19f;
            float valW = compactCell ? 56f : 66f;

            // Top row: Label on left, Clickable Tabular Monospace Readout on right
            var valBoxRc = new RectangleF(cellRc.Right - valW - 5f, cellRc.Y + topPad, valW, topRowH);
            bool valHov = valBoxRc.Contains(_mousePt);

            using (var lblBr = new SolidBrush(hov ? ColTextMain : ColTextMuted))
                g.DrawString(label, compactCell ? _fMonoTiny : _fChip, lblBr, new RectangleF(cellRc.X + 7f, cellRc.Y + topPad, Math.Max(24f, cellRc.Width - valW - 15f), topRowH), _sfLeft);

            using (GraphicsPath vp = SharpRoundRect(valBoxRc, 3f))
            using (var vb = new SolidBrush(ColWellBg))
            using (var vPen = new Pen(valHov ? ColAccent : ColBorder, 1f))
            using (var vt = new SolidBrush(ColAccent))
            {
                g.FillPath(vb, vp);
                g.DrawPath(vPen, vp);
                g.DrawString(formattedReadout, compactCell ? _fMonoTiny : _fMonoVal, vt, valBoxRc, _sfCenter);
            }

            // Bottom row: Precision Graduated Ruler Scale + Active Bar + Hairline Cursor
            float trackLeft = cellRc.X + (compactCell ? 8f : 10f);
            float trackRight = cellRc.Right - (compactCell ? 8f : 10f);
            float trackW = Math.Max(24f, trackRight - trackLeft);
            float rulerBaseY = cellRc.Bottom - (compactCell ? 4.5f : 8f);
            float trackTopY = cellRc.Y + (compactCell ? 18f : 24f);
            var trackHitRc = new RectangleF(trackLeft, trackTopY, trackW, Math.Max(12f, cellRc.Bottom - trackTopY - 1f));

            float ratio = (maxVal > minVal)
                ? Math.Max(0f, Math.Min(1f, (curVal - minVal) / (float)(maxVal - minVal)))
                : 0f;
            float activeX = trackLeft + trackW * ratio;

            int ticks = Math.Max(6, tickCount);
            using (var penDimTick = new Pen(ColInkAlpha(42), 1f))
            using (var penActTick = new Pen(ColAccentAlpha(195), 1f))
            using (var penRail = new Pen(ColInkAlpha(35), 1.5f))
            using (var penActiveRail = new Pen(ColAccent, 2.0f))
            {
                g.DrawLine(penRail, trackLeft, rulerBaseY, trackRight, rulerBaseY);
                if (activeX > trackLeft + 1f)
                    g.DrawLine(penActiveRail, trackLeft, rulerBaseY, activeX, rulerBaseY);

                for (int i = 0; i <= ticks; i++)
                {
                    float tx = trackLeft + (trackW * i) / ticks;
                    bool major = (i == 0 || i == ticks || i == ticks / 2 || i % 4 == 0);
                    float th = compactCell ? (major ? 5.2f : 2.8f) : (major ? 7.5f : 4.0f);
                    g.DrawLine(tx <= activeX + 0.5f ? penActTick : penDimTick, tx, rulerBaseY - th, tx, rulerBaseY);
                }
            }

            // Precision Hairline Thumb Marker
            var thumbRc = compactCell
                ? new RectangleF(activeX - 3.0f, rulerBaseY - 7.5f, 6f, 9f)
                : new RectangleF(activeX - 3.5f, rulerBaseY - 10f, 7f, 12f);
            using (GraphicsPath tp = SharpRoundRect(thumbRc, 2f))
            using (var tb = new SolidBrush(ColTextMain))
            using (var tPen = new Pen(ColAccent, 1.2f))
            {
                g.FillPath(tb, tp);
                g.DrawPath(tPen, tp);
            }

            _sliderHits.Add(new PrecisionSliderHit
            {
                TrackRect = RectangleF.Inflate(trackHitRc, 5f, 3f),
                WheelRect = cellRc,
                MinVal = minVal,
                MaxVal = maxVal,
                Getter = getter,
                Setter = setter
            });

            _hits.Add(new HitZone
            {
                Rect = valBoxRc,
                OnClick = () => BeginInlineNumericEdit(valBoxRc, curVal, minVal, maxVal, setter)
            });
        }

        private void DrawSegmentedToggle(Graphics g, RectangleF rowRc, string label, bool value, Action<bool> setter)
        {
            bool hov = rowRc.Contains(_mousePt) && _draggingSlider == null;
            bool filterHit = MatchesFilter(label);

            using (GraphicsPath rp = SharpRoundRect(rowRc, 5f))
            using (var rb = new SolidBrush(hov ? ColDeckHover : ColDeckInset))
            using (var rPen = new Pen(filterHit ? ColAccent : (hov ? ColBorderHi : ColBorder), 1f))
            {
                g.FillPath(rb, rp);
                g.DrawPath(rPen, rp);
            }

            using (var lb = new SolidBrush(value ? ColTextMain : ColTextMuted))
                g.DrawString(label, _fChip, lb, new RectangleF(rowRc.X + 9f, rowRc.Y, rowRc.Width - 98f, rowRc.Height), _sfLeft);

            // Rigid Segmented Switch: [ OFF | ● ON ]
            float segW = 78f;
            float segH = Math.Min(21f, rowRc.Height - 6f);
            var segRc = new RectangleF(rowRc.Right - segW - 6f, rowRc.Y + (rowRc.Height - segH) / 2f, segW, segH);
            var offRc = new RectangleF(segRc.X + 1f, segRc.Y + 1f, segW / 2f - 1f, segH - 2f);
            var onRc = new RectangleF(segRc.X + segW / 2f, segRc.Y + 1f, segW / 2f - 1f, segH - 2f);

            using (GraphicsPath sp = SharpRoundRect(segRc, 3.5f))
            using (var sb = new SolidBrush(ColWellBg))
            using (var sPen = new Pen(ColBorder, 1f))
            {
                g.FillPath(sb, sp);
                g.DrawPath(sPen, sp);
            }

            if (!value)
            {
                using (GraphicsPath op = SharpRoundRect(offRc, 2.5f))
                using (var ob = new SolidBrush(_isLightTheme ? Color.FromArgb(203, 210, 224) : Color.FromArgb(38, 40, 48)))
                    g.FillPath(ob, op);
            }
            else
            {
                using (GraphicsPath op = SharpRoundRect(onRc, 2.5f))
                using (var ob = new SolidBrush(ColAccentAlpha(48)))
                using (var oPen = new Pen(ColAccent, 1f))
                {
                    g.FillPath(ob, op);
                    g.DrawPath(oPen, op);
                }
                using (var led = new SolidBrush(ColLime))
                    g.FillEllipse(led, onRc.X + 5f, onRc.Y + (onRc.Height - 5f) / 2f, 5f, 5f);
            }

            using (var bOff = new SolidBrush(!value ? ColTextMain : ColTextDim))
            using (var bOn = new SolidBrush(value ? ColTextMain : ColTextDim))
            {
                g.DrawString("OFF", _fMonoTiny, bOff, offRc, _sfCenter);
                g.DrawString(value ? "  ON" : "ON", _fMonoTiny, bOn, onRc, _sfCenter);
            }

            _hits.Add(new HitZone { Rect = rowRc, OnClick = () => { CommitInlineInput(true); setter(!value); ApplyLive(); } });
        }

        private void DrawChipSelectorMatrix(
            Graphics g,
            RectangleF areaRc,
            string headerLabel,
            string[] values,
            string[] shortLabels,
            string currentVal,
            int columns,
            Action<string> onSelect,
            Color[] swatchLeds = null)
        {
            float curY = areaRc.Y;
            if (!string.IsNullOrEmpty(headerLabel))
            {
                bool fHit = MatchesFilter(headerLabel);
                using (var hb = new SolidBrush(fHit ? ColAccent : ColTextMuted))
                    g.DrawString(headerLabel, _fMonoTiny, hb, new RectangleF(areaRc.X + 2f, curY, areaRc.Width, 14f), _sfLeft);
                curY += 16f;
            }

            int cols = Math.Max(1, columns);
            int rows = (values.Length + cols - 1) / cols;
            float gapX = 5f, gapY = 5f;
            float availH = Math.Max(22f, areaRc.Bottom - curY);
            float chipW = (areaRc.Width - gapX * (cols - 1)) / cols;
            float chipH = Math.Min(26f, (availH - gapY * (rows - 1)) / Math.Max(1, rows));

            for (int i = 0; i < values.Length; i++)
            {
                int r = i / cols;
                int c = i % cols;
                var cRc = new RectangleF(areaRc.X + c * (chipW + gapX), curY + r * (chipH + gapY), chipW, chipH);
                string val = values[i];
                string disp = (shortLabels != null && i < shortLabels.Length) ? shortLabels[i] : val;
                bool selected = string.Equals(val, currentVal, StringComparison.OrdinalIgnoreCase);
                bool hov = cRc.Contains(_mousePt);

                using (GraphicsPath cp = SharpRoundRect(cRc, 4f))
                using (var cb = new SolidBrush(selected ? ColAccentAlpha(38) : (hov ? ColDeckHover : ColDeckInset)))
                using (var cPen = new Pen(selected ? ColAccent : (hov ? ColBorderHi : ColBorder), 1f))
                {
                    g.FillPath(cb, cp);
                    g.DrawPath(cPen, cp);
                }

                float textLeft = cRc.X + 4f;
                if (swatchLeds != null && i < swatchLeds.Length)
                {
                    var swRc = new RectangleF(cRc.X + 6f, cRc.Y + (cRc.Height - 7f) / 2f, 7f, 7f);
                    using (var swBr = new SolidBrush(swatchLeds[i]))
                        g.FillRectangle(swBr, swRc);
                    textLeft = cRc.X + 16f;
                }
                else if (selected)
                {
                    using (var ledBr = new SolidBrush(ColAccent))
                        g.FillEllipse(ledBr, cRc.X + 5f, cRc.Y + (cRc.Height - 5f) / 2f, 5f, 5f);
                    textLeft = cRc.X + 12f;
                }

                using (var tb = new SolidBrush(selected ? ColTextMain : (hov ? ColTextMain : ColTextMuted)))
                {
                    var txtRc = new RectangleF(textLeft, cRc.Y, cRc.Right - textLeft - 3f, cRc.Height);
                    g.DrawString(disp, _fChip, tb, txtRc, (swatchLeds != null || selected) ? _sfLeft : _sfCenter);
                }

                string capturedVal = val;
                _hits.Add(new HitZone { Rect = cRc, OnClick = () => { CommitInlineInput(true); onSelect(capturedVal); ApplyLive(); } });
            }
        }

        private void DrawModuleCartridgeSlot(
            Graphics g,
            RectangleF rc,
            string title,
            string subState,
            bool enabled,
            bool hasInspector,
            bool inspectorActive,
            Action onToggle,
            Action onOpenInspector)
        {
            bool hov = rc.Contains(_mousePt);
            bool filterHit = MatchesFilter(title) || MatchesFilter(subState);

            Color bg = enabled
                ? (hov ? ColDeckHover : ColDeckCard)
                : (hov ? ColDeckHover : ColDeckInset);
            Color border = filterHit
                ? ColAccent
                : (inspectorActive
                    ? ColBorderHi
                    : (enabled ? ColAccentAlpha(115) : (hov ? ColBorderHi : ColBorder)));

            using (GraphicsPath cp = SharpRoundRect(rc, 5f))
            using (var cb = new SolidBrush(bg))
            using (var cPen = new Pen(border, 1f))
            {
                g.FillPath(cb, cp);
                g.DrawPath(cPen, cp);
            }

            // Left tactile accent notch bar when latched ON
            if (enabled)
            {
                using (var barBr = new SolidBrush(ColAccent))
                    g.FillRectangle(barBr, rc.X + 1f, rc.Y + 8f, 3f, rc.Height - 16f);
            }

            Color ledCol = enabled ? ColLime : ColInkAlpha(55);
            float ledRightOffset = hasInspector ? 34f : 12f;
            using (var ledBr = new SolidBrush(ledCol))
                g.FillEllipse(ledBr, rc.Right - ledRightOffset - 6f, rc.Y + 11f, 6f, 6f);

            // Title & live subState
            using (var tBr = new SolidBrush(enabled ? ColTextMain : ColTextMuted))
            using (var sBr = new SolidBrush(enabled ? ColTextMuted : ColTextDim))
            {
                g.DrawString(title, _fLabel, tBr, new RectangleF(rc.X + 10f, rc.Y + 12f, rc.Width - (hasInspector ? 48f : 24f), 19f), _sfLeft);
                g.DrawString(subState, _fMonoTiny, sBr, new RectangleF(rc.X + 10f, rc.Y + 35f, rc.Width - (hasInspector ? 42f : 16f), 16f), _sfLeft);
            }

            if (hasInspector && onOpenInspector != null)
            {
                var gearRc = new RectangleF(rc.Right - 28f, rc.Y + 6f, 22f, rc.Height - 12f);
                bool gHov = gearRc.Contains(_mousePt);
                using (GraphicsPath gp = SharpRoundRect(gearRc, 3.5f))
                using (var gb = new SolidBrush(inspectorActive ? ColAccent : (gHov ? ColDeckHover : ColWellBg)))
                using (var gPen = new Pen(inspectorActive ? ColAccent : ColBorder, 1f))
                using (var gt = new SolidBrush(inspectorActive ? ColOnAccentText : ColTextMuted))
                {
                    g.FillPath(gb, gp);
                    g.DrawPath(gPen, gp);
                    g.DrawString("⚙", _fChip, gt, gearRc, _sfCenter);
                }

                var mainLatchRc = new RectangleF(rc.X, rc.Y, rc.Width - 30f, rc.Height);
                _hits.Add(new HitZone { Rect = gearRc, OnClick = () => { CommitInlineInput(true); onOpenInspector(); Invalidate(); } });
                _hits.Add(new HitZone { Rect = mainLatchRc, OnClick = () => { CommitInlineInput(true); onToggle(); if (onOpenInspector != null) onOpenInspector(); ApplyLive(); } });
            }
            else
            {
                _hits.Add(new HitZone { Rect = rc, OnClick = () => { CommitInlineInput(true); onToggle(); ApplyLive(); } });
            }
        }

        private void DrawLiveSpringOscilloscope(Graphics g, RectangleF scopeRc)
        {
            using (GraphicsPath sp = SharpRoundRect(scopeRc, 4f))
            using (var sb = new SolidBrush(ColWellBg))
            using (var sPen = new Pen(ColBorder, 1f))
            {
                g.FillPath(sb, sp);
                g.DrawPath(sPen, sp);
            }

            float gx = scopeRc.X + 8f;
            float gw = scopeRc.Width - 16f;
            float gyTop = scopeRc.Y + 8f;
            float gh = scopeRc.Height - 16f;
            // Map spring output [0.0 .. 1.38] vertically inside scope
            float yZero = gyTop + gh - 4f;
            float yOne = gyTop + gh * 0.30f;
            float scaleY = yZero - yOne;

            using (var gridPen = new Pen(ColInkAlpha(22), 1f))
            using (var targetPen = new Pen(Color.FromArgb(85, ColLime.R, ColLime.G, ColLime.B), 1f) { DashStyle = DashStyle.Dot })
            {
                for (int i = 1; i <= 3; i++)
                {
                    float vx = gx + (gw * i) / 4f;
                    g.DrawLine(gridPen, vx, gyTop, vx, yZero);
                }
                g.DrawLine(targetPen, gx, yOne, gx + gw, yOne);
            }

            int samples = 56;
            PointF[] pts = new PointF[samples + 1];
            float peak = 1.0f;
            for (int i = 0; i <= samples; i++)
            {
                float t = i / (float)samples;
                float val = EvaluateStageSpring(t, true);
                if (val > peak) peak = val;
                float px = gx + gw * t;
                float py = Math.Max(scopeRc.Y + 3f, Math.Min(scopeRc.Bottom - 3f, yZero - val * scaleY));
                pts[i] = new PointF(px, py);
            }

            using (var curvePen = new Pen(ColAccent, 1.75f))
                g.DrawLines(curvePen, pts);

            // Live playhead dot during TEST PULSE
            long pulseElapsed = Environment.TickCount - _stagePulseStartMs;
            if (pulseElapsed >= 0 && pulseElapsed <= _cfg.anim_duration_ms + 120)
            {
                float pt = Math.Max(0f, Math.Min(1f, pulseElapsed / (float)Math.Max(100, _cfg.anim_duration_ms)));
                float pv = EvaluateStageSpring(pt, true);
                float dx = gx + gw * pt;
                float dy = Math.Max(scopeRc.Y + 3f, Math.Min(scopeRc.Bottom - 3f, yZero - pv * scaleY));
                using (var dotBr = new SolidBrush(ColLime))
                    g.FillEllipse(dotBr, dx - 3.5f, dy - 3.5f, 7f, 7f);
            }

            string tele = string.Format("PEAK {0:0.00}x  •  T={1:0.00}s", peak, _cfg.anim_duration_ms / 1000.0);
            using (var tb = new SolidBrush(ColTextMuted))
                g.DrawString(tele, _fMonoTiny, tb, new RectangleF(scopeRc.X + 8f, scopeRc.Bottom - 16f, scopeRc.Width - 14f, 14f), _sfRight);
        }

        private void DrawSpatialScreenPad(Graphics g, RectangleF padRc)
        {
            _spatialPadRect = padRc;
            bool hov = padRc.Contains(_mousePt) || _draggingSpatialPad;

            using (GraphicsPath pp = SharpRoundRect(padRc, 5f))
            using (var pb = new SolidBrush(ColWellBg))
            using (var pPen = new Pen(hov ? ColAccent : ColBorderHi, 1f))
            {
                g.FillPath(pb, pp);
                g.DrawPath(pPen, pp);
            }

            // Engineering grid + Center X=0 & Top Y=0 guides
            float midX = padRc.X + padRc.Width * 0.5f;
            using (var axisPen = new Pen(ColInkAlpha(32), 1f) { DashStyle = DashStyle.Dot })
            using (var bezelPen = new Pen(ColAccentAlpha(110), 1.5f))
            {
                g.DrawLine(axisPen, midX, padRc.Y + 2f, midX, padRc.Bottom - 2f);
                g.DrawLine(axisPen, padRc.X + 2f, padRc.Y + padRc.Height * 0.5f, padRc.Right - 2f, padRc.Y + padRc.Height * 0.5f);
                g.DrawLine(bezelPen, padRc.X + 8f, padRc.Y + 6f, padRc.Right - 8f, padRc.Y + 6f);
            }

            // Map horizontal_offset (-500..+500) and top_margin (0..120) onto schematic pad
            float normX = (_cfg.horizontal_offset + 500f) / 1000f; // 0..1
            float normY = _cfg.top_margin / 120f;                  // 0..1
            float pillW = Math.Max(44f, Math.Min(110f, _cfg.idle_width * 0.20f));
            float pillH = Math.Max(10f, Math.Min(22f, _cfg.idle_height * 0.34f));

            float usableW = padRc.Width - pillW - 16f;
            float usableH = padRc.Height - pillH - 26f;
            float ix = padRc.X + 8f + normX * usableW;
            float iy = padRc.Y + 8f + normY * usableH;

            // Coordinate crosshair lines to miniature island
            using (var guidePen = new Pen(ColAccentAlpha(80), 1f))
            {
                g.DrawLine(guidePen, ix + pillW / 2f, padRc.Y + 6f, ix + pillW / 2f, iy);
            }

            var miniPill = new RectangleF(ix, iy, pillW, pillH);
            using (GraphicsPath mp = SharpRoundRect(miniPill, pillH / 2f))
            using (var mb = new SolidBrush(ColPureIsland))
            using (var mPen = new Pen(ColAccent, 1.4f))
            {
                g.FillPath(mb, mp);
                g.DrawPath(mPen, mp);
            }

            string posTxt = string.Format("X:{0:+#;-#;0}px  Y:+{1}px  •  DRAG TO MOVE", _cfg.horizontal_offset, _cfg.top_margin);
            using (var tb = new SolidBrush(ColTextMuted))
                g.DrawString(posTxt, _fMonoTiny, tb, new RectangleF(padRc.X + 8f, padRc.Bottom - 17f, padRc.Width - 16f, 15f), _sfLeft);
        }
        // =====================================================================
        // ZONE 1 (LIVE STAGE) + ZONE 2 (MODE RAIL) + ZONE 3 (INSTRUMENT DECK)
        // =====================================================================
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.ScaleTransform(_renderScale, _renderScale);

            _hits.Clear();
            _sliderHits.Clear();
            _spatialPadRect = RectangleF.Empty;

            using (var bgBr = new SolidBrush(ColChassis))
                g.FillRectangle(bgBr, 0, 0, LogicalW, LogicalH);

            // -----------------------------------------------------------------
            // TOP CONSOLE HEADER BAR (y = 0..34)
            // -----------------------------------------------------------------
            using (var barBr = new SolidBrush(ColHeaderBar))
            using (var barPen = new Pen(ColBorder, 1f))
            {
                g.FillRectangle(barBr, 0, 0, LogicalW, 34);
                g.DrawLine(barPen, 0, 34, LogicalW, 34);
            }

            using (var accBr = new SolidBrush(ColAccent))
            using (var titleBr = new SolidBrush(ColTextMain))
            using (var dimBr = new SolidBrush(ColTextDim))
            {
                g.FillRectangle(accBr, 14, 11, 8, 12);
                g.DrawString("DYNAMIC ISLAND // KINETIC STAGE & DECK", _fConsoleBrand, titleBr, new RectangleF(28, 0, 290, 34), _sfLeft);
                g.DrawString("WHEEL ±1 • CLICK = INPUT", _fMonoTiny, dimBr, new RectangleF(318, 0, 158, 34), _sfLeft);
            }

            bool updAvail = (Updater != null && Updater.IsUpdateAvailable);
            bool updBusy = (Updater != null && (Updater.IsChecking || Updater.IsDownloading));
            string updLabel = updAvail ? ("● ДОСТУПНО v" + Updater.LatestVersionStr) : (updBusy ? "⟳ ПРОВЕРКА..." : "↻ ОБНОВЛЕНИЯ");
            DrawHardwareButton(g, new RectangleF(LogicalW - 400, 6, 140, 22), updLabel, updAvail, false, () =>
            {
                if (ManualUpdateCheckRequested != null) ManualUpdateCheckRequested();
            });
            DrawHardwareButton(g, new RectangleF(LogicalW - 252, 6, 76, 22), "ВЫХОД APP", false, true, () => Application.Exit());
            DrawHardwareButton(g, new RectangleF(LogicalW - 170, 6, 80, 22), "ПРИМЕНИТЬ", false, false, () => ApplyLive());
            DrawHardwareButton(g, new RectangleF(LogicalW - 84, 6, 70, 22), "ГОТОВО ✕", true, false, () =>
            {
                CommitInlineInput(true);
                ApplyLive();
                DialogResult = DialogResult.OK;
                Close();
            });

            // -----------------------------------------------------------------
            // ZONE 1: INTERACTIVE STAGE (y = 40..260, ~38% of window height)
            // -----------------------------------------------------------------
            var stageRc = new RectangleF(14f, 40f, LogicalW - 28f, 220f);
            PaintInteractiveStage(g, stageRc);

            // -----------------------------------------------------------------
            // ZONE 2: CENTRAL MODE RAIL (y = 266..302)
            // -----------------------------------------------------------------
            var railRc = new RectangleF(14f, 266f, LogicalW - 28f, 36f);
            PaintModeRail(g, railRc);

            // -----------------------------------------------------------------
            // ZONE 3: ASYMMETRIC BENTO INSTRUMENT DECK (y = 308..628)
            // -----------------------------------------------------------------
            if (_activeTab == 0) PaintDeck01PhysicsAndShape(g);
            else if (_activeTab == 1) PaintDeck02ModulesAndAudio(g);
            else if (_activeTab == 2) PaintDeck03ScreenAndModes(g);
            else PaintDeck04SkinAndSystem(g);

            // Crisp 1px Chassis Outer Frame
            using (GraphicsPath framePath = SharpRoundRect(new RectangleF(0.5f, 0.5f, LogicalW - 1f, LogicalH - 1f), 9f))
            using (var framePen = new Pen(ColBorderHi, 1f))
                g.DrawPath(framePen, framePath);
        }

        private void PaintInteractiveStage(Graphics g, RectangleF stageRc)
        {
            using (GraphicsPath sp = SharpRoundRect(stageRc, 6f))
            using (var sb = new SolidBrush(ColStageBg))
            using (var sPen = new Pen(ColBorder, 1f))
            {
                g.FillPath(sb, sp);
                g.DrawPath(sPen, sp);
            }

            using (Region prevClip = g.Clip)
            using (GraphicsPath clipPath = SharpRoundRect(stageRc, 6f))
            {
                g.SetClip(clipPath);

                // 1) Dot-Matrix Engineering Grid (16px pitch)
                using (var dotBr = new SolidBrush(ColInkAlpha(26)))
                {
                    for (float gx = stageRc.X + 14f; gx < stageRc.Right - 8f; gx += 16f)
                    {
                        for (float gy = stageRc.Y + 12f; gy < stageRc.Bottom - 34f; gy += 16f)
                        {
                            g.FillRectangle(dotBr, gx, gy, 1.3f, 1.3f);
                        }
                    }
                }

                // 2) Top Screen Bezel Axis & Vertical Center Axis
                float bezelY = stageRc.Y + 22f;
                float centerX = stageRc.X + stageRc.Width * 0.5f;
                using (var axisPen = new Pen(ColInkAlpha(28), 1f) { DashStyle = DashStyle.Dot })
                using (var bezelPen = new Pen(ColInkAlpha(64), 1f))
                using (var axisLblBr = new SolidBrush(ColTextDim))
                {
                    g.DrawLine(bezelPen, stageRc.X + 12f, bezelY, stageRc.Right - 12f, bezelY);
                    g.DrawLine(axisPen, centerX, bezelY - 8f, centerX, stageRc.Bottom - 36f);
                    g.DrawString("SCREEN TOP EDGE [Y=0]", _fMonoTiny, axisLblBr, new RectangleF(stageRc.X + 14f, stageRc.Y + 5f, 160f, 14f), _sfLeft);
                    g.DrawString(string.Format("LIVE STAGE  •  DX:{0:+#;-#;0}PX  DY:+{1}PX  R:{2}PX", _cfg.horizontal_offset, _cfg.top_margin, _cfg.corner_radius),
                        _fMonoTiny, axisLblBr, new RectangleF(stageRc.Right - 310f, stageRc.Y + 5f, 296f, 14f), _sfRight);
                }

                // 3) Scale & Position the Pure #000000 Dynamic Island Capsule on Stage
                float maxStagePillW = stageRc.Width - 150f;
                float maxStagePillH = 142f;
                float fitScale = Math.Min(1.0f, Math.Min(maxStagePillW / Math.Max(1f, _stageCurW), maxStagePillH / Math.Max(1f, _stageCurH)));
                float drawW = _stageCurW * fitScale;
                float drawH = _stageCurH * fitScale;

                float stageOffsetX = Math.Max(-140f, Math.Min(140f, _cfg.horizontal_offset * 0.24f));
                float stageMarginY = Math.Max(2f, Math.Min(32f, _cfg.top_margin * 0.30f));
                var pillRc = new RectangleF(centerX - drawW * 0.5f + stageOffsetX, bezelY + stageMarginY, drawW, drawH);
                _stageIslandHitRect = pillRc;

                float compactRad = pillRc.Height * 0.5f;
                float expRad = Math.Max(10f, _cfg.corner_radius * fitScale);
                float rad = compactRad * (1f - _stageCurExp) + expRad * _stageCurExp;

                Color tc1, tc2;
                GetPreviewThemeColors(255, out tc1, out tc2);

                // Dimension Engineering Callouts around Capsule
                using (var dimPen = new Pen(ColAccentAlpha(85), 1f))
                using (var dimTxt = new SolidBrush(ColAccent))
                {
                    float callY = Math.Min(stageRc.Bottom - 46f, pillRc.Bottom + 7f);
                    g.DrawLine(dimPen, pillRc.Left, callY, pillRc.Right, callY);
                    g.DrawLine(dimPen, pillRc.Left, callY - 3f, pillRc.Left, callY + 3f);
                    g.DrawLine(dimPen, pillRc.Right, callY - 3f, pillRc.Right, callY + 3f);
                    string dimLabel = string.Format("{0:0} × {1:0} px", _stageCurW, _stageCurH);
                    g.DrawString(dimLabel, _fMonoTiny, dimTxt, new RectangleF(pillRc.Right + 6f, pillRc.Y + (pillRc.Height - 14f) * 0.5f, 92f, 14f), _sfLeft);
                }

                // Pure #000000 Island Body + Custom GIF/Photo Preview + 1px Specular Highlight
                _stageBgPreview.EnsureLoaded(_cfg.custom_bg_path);
                bool showBgOnStage = _stageBgPreview.HasImage &&
                    !((_cfg.custom_bg_scope ?? "").Contains("компакт") && _stageCurExp > 0.5f) &&
                    !((_cfg.custom_bg_scope ?? "").Contains("раскрыт") && _stageCurExp < 0.5f);

                using (GraphicsPath capPath = SharpRoundRect(pillRc, rad))
                {
                    using (var pureBlk = new SolidBrush(ColPureIsland))
                        g.FillPath(pureBlk, capPath);

                    if (showBgOnStage)
                    {
                        _stageBgPreview.DrawBackgroundIntoCapsule(g, capPath, pillRc, _cfg.custom_bg_fit_mode, _cfg.custom_bg_dim_percent, _stageAnimating);
                    }

                    // Render live simulated modules inside #000000 Stage Capsule
                    PaintStageIslandContents(g, pillRc, tc1, tc2);

                    int rimAlpha = Math.Max(48, Math.Min(235, 65 + _cfg.border_glow));
                    using (var rimGrad = new LinearGradientBrush(
                        new PointF(pillRc.Left, pillRc.Top),
                        new PointF(pillRc.Right, pillRc.Bottom),
                        Color.FromArgb(rimAlpha, 255, 255, 255),
                        Color.FromArgb(Math.Max(35, rimAlpha / 2), tc1.R, tc1.G, tc1.B)))
                    using (var rimPen = new Pen(rimGrad, 1.1f))
                    {
                        g.DrawPath(rimPen, capPath);
                    }
                }

                g.Clip = prevClip;
            }

            // Clicking the Stage Island toggles Compact <-> Expanded spring preview
            _hits.Add(new HitZone
            {
                Rect = _stageIslandHitRect,
                OnClick = () =>
                {
                    _stageMode = (_stageMode == StagePreviewMode.Expanded) ? StagePreviewMode.Compact : StagePreviewMode.Expanded;
                    SyncStageTargetsFromMode(true);
                }
            });

            // 4) Stage Bottom Control Bar: [IDLE] [COMPACT] [EXPANDED] [MEDIA] [NOTIFY] ... [⚡ TEST PULSE]
            float ctrlY = stageRc.Bottom - 30f;
            using (var stripPen = new Pen(ColBorder, 1f))
                g.DrawLine(stripPen, stageRc.X + 1f, ctrlY - 4f, stageRc.Right - 1f, ctrlY - 4f);

            string[] modeNames = { "IDLE", "COMPACT", "EXPANDED", "MEDIA", "NOTIFY" };
            float mx = stageRc.X + 10f;
            for (int i = 0; i < modeNames.Length; i++)
            {
                StagePreviewMode m = (StagePreviewMode)i;
                bool act = (_stageMode == m);
                var mRc = new RectangleF(mx, ctrlY, 76f, 22f);
                bool mHov = mRc.Contains(_mousePt);

                using (GraphicsPath mp = SharpRoundRect(mRc, 3.5f))
                using (var mb = new SolidBrush(act ? ColAccentAlpha(42) : (mHov ? ColDeckHover : ColDeckCard)))
                using (var mPen = new Pen(act ? ColAccent : ColBorder, 1f))
                using (var mt = new SolidBrush(act ? ColTextMain : ColTextMuted))
                {
                    g.FillPath(mb, mp);
                    g.DrawPath(mPen, mp);
                    g.DrawString(modeNames[i], _fMonoTiny, mt, mRc, _sfCenter);
                }

                StagePreviewMode capturedMode = m;
                _hits.Add(new HitZone
                {
                    Rect = mRc,
                    OnClick = () =>
                    {
                        _stageMode = capturedMode;
                        SyncStageTargetsFromMode(true);
                    }
                });
                mx += 81f;
            }

            DrawHardwareButton(g, new RectangleF(stageRc.Right - 128f, ctrlY, 118f, 22f), "⚡ TEST PULSE", true, false, TriggerTestPulse);
        }

        private void PaintStageIslandContents(Graphics g, RectangleF pillRc, Color tc1, Color tc2)
        {
            if (_stageCurExp > 0.55f)
            {
                // Live Expanded Equalizer Preview inside Stage Capsule
                string expStyle = _cfg.exp_eq_style ?? "Столбики";
                Color ec1 = tc1, ec2 = tc2, ec3 = tc1;
                string ecm = _cfg.exp_eq_color_mode ?? "Градиент темы";
                if (ecm == "Один цвет")
                {
                    ec1 = ColorThemeUtils.ParseHex(_cfg.exp_eq_color1_hex, tc1);
                    ec2 = ec1; ec3 = ec1;
                }
                else if (ecm == "Градиент 2 цвета")
                {
                    ec1 = ColorThemeUtils.ParseHex(_cfg.exp_eq_color1_hex, tc1);
                    ec2 = ColorThemeUtils.ParseHex(_cfg.exp_eq_color2_hex, tc2);
                    ec3 = ec2;
                }
                else if (ecm == "Градиент 3 цвета")
                {
                    ec1 = ColorThemeUtils.ParseHex(_cfg.exp_eq_color1_hex, tc1);
                    ec2 = ColorThemeUtils.ParseHex(_cfg.exp_eq_color2_hex, tc2);
                    ec3 = ColorThemeUtils.ParseHex(_cfg.exp_eq_color3_hex, Color.FromArgb(236, 72, 153));
                }
                else if (ecm == "Обложка трека")
                {
                    ec1 = Color.FromArgb(255, 244, 114, 182);
                    ec2 = Color.FromArgb(255, 56, 189, 248);
                    ec3 = Color.FromArgb(255, 168, 85, 247);
                }
                else
                {
                    ec3 = ColorThemeUtils.Blend(tc2, Color.White, 0.22f);
                }

                float opAlpha = Math.Max(0.15f, Math.Min(1.0f, _cfg.exp_eq_opacity_pct / 100f));
                int baseA = Math.Max(20, Math.Min(255, (int)Math.Round(240f * opAlpha)));
                float hGain = Math.Max(0.35f, Math.Min(1.80f, _cfg.exp_eq_height_pct / 100f));
                int eCnt = Math.Max(8, Math.Min(48, _cfg.exp_eq_bar_count));
                float roundNorm = Math.Max(0f, Math.Min(1f, _cfg.exp_eq_roundness_pct / 100f));

                if (expStyle != "Выкл" && expStyle != "Off" && expStyle != "Круговой")
                {
                    float eqL = pillRc.X + 12f;
                    float eqSpan = Math.Max(60f, pillRc.Width - 24f);
                    float maxEqH = Math.Min(pillRc.Height * 0.34f, 28f * hGain);
                    float stepX = eqSpan / eCnt;
                    float bw = Math.Max(1.4f, Math.Min(stepX * 0.85f, _cfg.exp_eq_thickness_px * 0.68f));

                    if (expStyle == "Волна")
                    {
                        PointF[] wp1 = new PointF[eCnt + 2];
                        float wy = pillRc.Bottom - maxEqH * 0.45f;
                        for (int i = 0; i < wp1.Length; i++)
                        {
                            float t = i / (float)(wp1.Length - 1);
                            float env = (float)Math.Sin(t * Math.PI);
                            wp1[i] = new PointF(eqL + eqSpan * t, wy + (float)Math.Sin(_stageWavePhase * 1.25f + i * 0.55f) * env * maxEqH * 0.46f);
                        }
                        if (_cfg.exp_eq_glow_enabled)
                        {
                            using (var gp = new Pen(Color.FromArgb(Math.Max(12, baseA / 3), ec2.R, ec2.G, ec2.B), bw + 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                                g.DrawCurve(gp, wp1, 0.45f);
                        }
                        using (var lgw = new LinearGradientBrush(new PointF(eqL, wy), new PointF(eqL + eqSpan, wy), Color.FromArgb(baseA, ec1.R, ec1.G, ec1.B), Color.FromArgb(baseA, ec3.R, ec3.G, ec3.B)))
                        using (var cp2 = new Pen(lgw, Math.Max(1.3f, bw * 0.65f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                            g.DrawCurve(cp2, wp1, 0.45f);
                    }
                    else
                    {
                        float mirY = pillRc.Bottom - maxEqH * 0.52f;
                        for (int i = 0; i < eCnt; i++)
                        {
                            float t = eCnt > 1 ? (i / (float)(eCnt - 1)) : 0f;
                            Color c = (ecm == "Градиент 3 цвета" || ecm == "Обложка трека")
                                ? ColorThemeUtils.SampleGradient3(ec1, ec2, ec3, t)
                                : ColorThemeUtils.Blend(ec1, ec2, t);
                            float raw = 0.16f + 0.72f * Math.Abs((float)Math.Sin(_stageWavePhase * 1.15f + i * 0.46f)) * (0.55f + 0.45f * (float)Math.Sin(t * Math.PI));
                            float bx = eqL + i * stepX + (stepX - bw) * 0.5f;
                            if (expStyle == "Точки")
                            {
                                float dSz = Math.Max(2.2f, bw + 0.8f);
                                float dy = pillRc.Bottom - 4f - raw * (maxEqH - 4f);
                                var dRc = new RectangleF(bx, dy, dSz, dSz);
                                if (_cfg.exp_eq_glow_enabled)
                                {
                                    using (var gb = new SolidBrush(Color.FromArgb(Math.Max(10, baseA / 4), c.R, c.G, c.B)))
                                        g.FillEllipse(gb, RectangleF.Inflate(dRc, 1.8f, 1.8f));
                                }
                                using (var db = new SolidBrush(Color.FromArgb(baseA, c.R, c.G, c.B)))
                                using (GraphicsPath dp = SharpRoundRect(dRc, dSz * 0.5f * roundNorm))
                                    g.FillPath(db, dp);
                            }
                            else if (expStyle == "Зеркальный")
                            {
                                float hh = Math.Max(1.6f, raw * maxEqH * 0.46f);
                                using (var ub = new SolidBrush(Color.FromArgb(baseA, c.R, c.G, c.B)))
                                using (var lb = new SolidBrush(Color.FromArgb(Math.Max(14, baseA / 2), c.R, c.G, c.B)))
                                {
                                    g.FillRectangle(ub, bx, mirY - hh - 0.5f, bw, hh);
                                    g.FillRectangle(lb, bx, mirY + 0.5f, bw, hh);
                                }
                            }
                            else // Столбики
                            {
                                float bh = Math.Max(2.5f, raw * maxEqH);
                                var bRc = new RectangleF(bx, pillRc.Bottom - bh - 1.5f, bw, bh);
                                if (_cfg.exp_eq_glow_enabled)
                                {
                                    using (var gb = new SolidBrush(Color.FromArgb(Math.Max(8, baseA / 5), c.R, c.G, c.B)))
                                        g.FillRectangle(gb, bRc.X - 1f, bRc.Y - 1f, bRc.Width + 2f, bRc.Height + 1.5f);
                                }
                                using (GraphicsPath bp = SharpRoundRect(bRc, bw * 0.5f * roundNorm))
                                using (var bb = new SolidBrush(Color.FromArgb(baseA, c.R, c.G, c.B)))
                                    g.FillPath(bb, bp);
                            }
                        }
                    }
                }

                // Expanded Dashboard Mini-Preview inside Stage Capsule
                float pad = 10f;
                var mediaBox = new RectangleF(pillRc.X + pad, pillRc.Y + 8f, pillRc.Width - pad * 2f, Math.Min(42f, pillRc.Height * 0.34f));
                using (GraphicsPath mp = SharpRoundRect(mediaBox, 8f))
                using (var mb = new SolidBrush(Color.FromArgb(26, 255, 255, 255)))
                {
                    g.FillPath(mb, mp);
                }

                var covRc = new RectangleF(mediaBox.X + 6f, mediaBox.Y + 5f, mediaBox.Height - 10f, mediaBox.Height - 10f);
                if (expStyle == "Круговой")
                {
                    float cx = covRc.X + covRc.Width * 0.5f;
                    float cy = covRc.Y + covRc.Height * 0.5f;
                    float baseR = covRc.Width * 0.54f + 1.5f;
                    int spokes = Math.Max(12, Math.Min(36, eCnt));
                    float spokeW = Math.Max(1.3f, Math.Min(3.4f, _cfg.exp_eq_thickness_px * 0.42f));
                    for (int i = 0; i < spokes; i++)
                    {
                        float t = i / (float)spokes;
                        double ang = t * Math.PI * 2.0 - Math.PI * 0.5;
                        float amp = (2.5f + 6.5f * hGain * Math.Abs((float)Math.Sin(_stageWavePhase * 1.3f + i * 0.55f)));
                        Color sc = (ecm == "Градиент 3 цвета" || ecm == "Обложка трека")
                            ? ColorThemeUtils.SampleGradient3(ec1, ec2, ec3, t)
                            : ColorThemeUtils.Blend(ec1, ec2, (float)Math.Sin(t * Math.PI));
                        float x1 = cx + (float)Math.Cos(ang) * baseR;
                        float y1 = cy + (float)Math.Sin(ang) * baseR;
                        float x2 = cx + (float)Math.Cos(ang) * (baseR + amp);
                        float y2 = cy + (float)Math.Sin(ang) * (baseR + amp);
                        if (_cfg.exp_eq_glow_enabled)
                        {
                            using (var gp = new Pen(Color.FromArgb(Math.Max(10, baseA / 3), sc.R, sc.G, sc.B), spokeW + 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                                g.DrawLine(gp, x1, y1, x2, y2);
                        }
                        using (var sp = new Pen(Color.FromArgb(baseA, sc.R, sc.G, sc.B), spokeW)
                        {
                            StartCap = roundNorm > 0.35f ? LineCap.Round : LineCap.Flat,
                            EndCap = roundNorm > 0.35f ? LineCap.Round : LineCap.Flat
                        })
                        {
                            g.DrawLine(sp, x1, y1, x2, y2);
                        }
                    }
                }
                using (GraphicsPath cp = SharpRoundRect(covRc, expStyle == "Круговой" ? covRc.Width * 0.5f : 5f))
                using (var cg = new LinearGradientBrush(covRc, tc1, tc2, 45f))
                    g.FillPath(cg, cp);

                using (var wBr = new SolidBrush(Color.FromArgb(245, 246, 250)))
                using (var mBr = new SolidBrush(Color.FromArgb(165, 170, 185)))
                {
                    g.DrawString("DYNAMIC STUDIO • LIVE", _fMonoTiny, wBr, new RectangleF(covRc.Right + 8f, mediaBox.Y + 5f, mediaBox.Width - 95f, 14f), _sfLeft);
                    g.DrawString(_cfg.theme_preset ?? "Dinasmic Neon", _fSub, mBr, new RectangleF(covRc.Right + 8f, mediaBox.Y + 19f, mediaBox.Width - 95f, 14f), _sfLeft);
                }

                // Dual Volume + Dock preview row
                float row2Y = mediaBox.Bottom + 6f;
                if (row2Y + 18f < pillRc.Bottom - 8f)
                {
                    float halfW = (mediaBox.Width - 6f) * 0.5f;
                    var v1 = new RectangleF(mediaBox.X, row2Y, halfW, 15f);
                    var v2 = new RectangleF(mediaBox.X + halfW + 6f, row2Y, halfW, 15f);
                    using (var vb = new SolidBrush(Color.FromArgb(20, 255, 255, 255)))
                    using (var af = new SolidBrush(tc1))
                    {
                        g.FillRectangle(vb, v1);
                        g.FillRectangle(vb, v2);
                        g.FillRectangle(af, v1.X + 4f, v1.Y + 6f, v1.Width * 0.68f, 3f);
                        g.FillRectangle(af, v2.X + 4f, v2.Y + 6f, v2.Width * 0.84f, 3f);
                    }
                }

                // Telemetry / Dropzone footer if enabled
                if ((_cfg.show_dropzone || _cfg.show_telemetry) && pillRc.Height > 92f)
                {
                    using (var tBr = new SolidBrush(ColTextMuted))
                    {
                        string foot = (_cfg.show_dropzone ? "[DROPZONE]  " : "") + (_cfg.show_telemetry ? "CPU 14% • RAM 42% • ↓12.4 MB/s" : "");
                        g.DrawString(foot, _fMonoTiny, tBr, new RectangleF(pillRc.X + 10f, pillRc.Bottom - 20f, pillRc.Width - 20f, 14f), _sfCenter);
                    }
                }
                return;
            }

            if (_stageMode == StagePreviewMode.Notify)
            {
                using (var dotBr = new SolidBrush(ColAccent))
                using (var txtBr = new SolidBrush(Color.FromArgb(245, 246, 250)))
                {
                    g.FillEllipse(dotBr, pillRc.X + 12f, pillRc.Y + (pillRc.Height - 8f) / 2f, 8f, 8f);
                    g.DrawString("🔔 ТАЙМЕР " + _cfg.pomodoro_minutes + ":00  •  LIVE ACTIVITY", _fMonoTiny, txtBr,
                        new RectangleF(pillRc.X + 26f, pillRc.Y, pillRc.Width - 34f, pillRc.Height), _sfLeft);
                }
                return;
            }

            // Compact / Idle / Media Stage Preview
            float leftCur = pillRc.X + 10f;
            if (_cfg.show_clock)
            {
                using (var clkBr = new SolidBrush(Color.FromArgb(245, 246, 250)))
                    g.DrawString(DateTime.Now.ToString("HH:mm"), _fMonoTiny, clkBr, new RectangleF(leftCur, pillRc.Y, 38f, pillRc.Height), _sfLeft);
                leftCur += 40f;
            }


            if ((_stageMode == StagePreviewMode.Compact || _stageMode == StagePreviewMode.Media) && _cfg.show_compact_cover && pillRc.Width > 170f)
            {
                float cSz = Math.Min(18f, pillRc.Height - 8f);
                var cov = new RectangleF(leftCur + 2f, pillRc.Y + (pillRc.Height - cSz) / 2f, cSz, cSz);
                using (GraphicsPath cp = SharpRoundRect(cov, 4f))
                using (var cg = new LinearGradientBrush(cov, tc1, tc2, 45f))
                    g.FillPath(cg, cp);

                using (var tBr = new SolidBrush(Color.FromArgb(245, 246, 250)))
                    g.DrawString(_stageMode == StagePreviewMode.Media ? "KINETIC AUDIO • 60HZ" : "YANDEX / SPOTIFY",
                        _fMonoTiny, tBr, new RectangleF(cov.Right + 6f, pillRc.Y, pillRc.Width - (cov.Right - pillRc.X) - 52f, pillRc.Height), _sfLeft);
            }
            else if (_cfg.show_battery && _stageMode == StagePreviewMode.Idle)
            {
                using (var batBr = new SolidBrush(ColLime))
                    g.DrawString("98%", _fMonoTiny, batBr, new RectangleF(leftCur + 2f, pillRc.Y, 34f, pillRc.Height), _sfLeft);
            }

            // Live Equalizer Multi-Style Preview on right of Compact Stage Capsule
            if (_cfg.eq_style != "Выкл" && _cfg.eq_style != "Off")
            {
                Color eq1 = tc1, eq2 = tc2;
                if (_cfg.eq_color_mode == "Один цвет")
                {
                    eq1 = ColorThemeUtils.ParseHex(_cfg.eq_custom_color_hex, tc1);
                    eq2 = eq1;
                }
                else if (_cfg.eq_color_mode == "Обложка трека")
                {
                    eq1 = Color.FromArgb(255, 244, 114, 182);
                    eq2 = Color.FromArgb(255, 56, 189, 248);
                }

                int bars = Math.Max(4, Math.Min(12, _cfg.eq_bar_count));
                float sens = Math.Max(0.4f, Math.Min(2.2f, _cfg.eq_sensitivity_pct / 100f));
                float bw = bars > 8 ? 2.0f : 2.5f;
                float gap = bars > 8 ? 1.7f : 2.2f;
                float totalW = bars * bw + (bars - 1) * gap;
                float sx = pillRc.Right - 11f - totalW;
                float cy = pillRc.Y + pillRc.Height * 0.5f;
                float maxH = Math.Min(18f, pillRc.Height - 9f);
                string style = _cfg.eq_style ?? "Столбики";

                if (style == "Волна")
                {
                    PointF[] wPts = new PointF[bars + 2];
                    for (int i = 0; i < wPts.Length; i++)
                    {
                        float t = i / (float)(wPts.Length - 1);
                        float env = (float)Math.Sin(t * Math.PI);
                        float v = (_stageMode == StagePreviewMode.Idle ? 0.12f : 0.45f * sens) * env * (float)Math.Sin(_stageWavePhase * 1.4f + i * 0.95f);
                        wPts[i] = new PointF(sx + totalW * t, cy + Math.Max(-maxH * 0.5f, Math.Min(maxH * 0.5f, v * maxH)));
                    }
                    using (var wPen2 = new Pen(Color.FromArgb(115, eq2.R, eq2.G, eq2.B), 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    using (var wPen1 = new Pen(eq1, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        g.DrawCurve(wPen2, wPts, 0.45f);
                        g.DrawCurve(wPen1, wPts, 0.45f);
                    }
                }
                else
                {
                    for (int i = 0; i < bars; i++)
                    {
                        float t = bars > 1 ? (i / (float)(bars - 1)) : 0f;
                        Color bc = ColorThemeUtils.Blend(eq1, eq2, t);
                        float raw = (_stageMode == StagePreviewMode.Idle)
                            ? 0.22f
                            : Math.Min(1f, (0.22f + 0.62f * Math.Abs((float)Math.Sin(_stageWavePhase + i * 0.82f))) * sens);
                        float bx = sx + i * (bw + gap);
                        using (var br = new SolidBrush(bc))
                        {
                            if (style == "Точки")
                            {
                                float dSz = bw + 1.0f;
                                float bounce = (raw - 0.35f) * (maxH * 0.42f);
                                g.FillEllipse(br, bx - 0.5f, cy - bounce - dSz * 0.5f, dSz, dSz);
                                using (var dimBr = new SolidBrush(Color.FromArgb(80, bc.R, bc.G, bc.B)))
                                    g.FillEllipse(dimBr, bx - 0.2f, cy + maxH * 0.28f, bw, bw);
                            }
                            else if (style == "Зеркальный")
                            {
                                float sym = 1f - Math.Abs(t * 2f - 1f) * 0.45f;
                                float halfH = Math.Max(1.6f, maxH * 0.5f * raw * sym);
                                g.FillRectangle(br, bx, cy - halfH - 0.6f, bw, halfH);
                                using (var refl = new SolidBrush(Color.FromArgb(165, bc.R, bc.G, bc.B)))
                                    g.FillRectangle(refl, bx, cy + 0.6f, bw, halfH);
                            }
                            else // Столбики (Bars — bottom-anchored classic spectrum)
                            {
                                float bh = Math.Max(2.8f, maxH * raw);
                                g.FillRectangle(br, bx, cy + maxH * 0.48f - bh, bw, bh);
                            }
                        }
                    }
                }
            }
        }

        private void PaintModeRail(Graphics g, RectangleF railRc)
        {
            using (GraphicsPath rp = SharpRoundRect(railRc, 5f))
            using (var rb = new SolidBrush(ColDeckCard))
            using (var rPen = new Pen(ColBorder, 1f))
            {
                g.FillPath(rb, rp);
                g.DrawPath(rPen, rp);
            }

            float bx = railRc.X + 4f;
            float by = railRc.Y + 4f;
            float bh = railRc.Height - 8f;
            float tabW = 148f;

            for (int i = 0; i < _railTitles.Length; i++)
            {
                var tRc = new RectangleF(bx, by, tabW, bh);
                bool active = (_activeTab == i);
                bool hov = tRc.Contains(_mousePt);

                using (GraphicsPath tp = SharpRoundRect(tRc, 3.5f))
                using (var tb = new SolidBrush(active ? ColAccentAlpha(36) : (hov ? ColDeckHover : Color.Transparent)))
                {
                    g.FillPath(tb, tp);
                    if (active)
                    {
                        using (var aPen = new Pen(ColAccent, 1f))
                            g.DrawPath(aPen, tp);
                    }
                }

                using (var nBr = new SolidBrush(active ? ColTextMain : ColTextMuted))
                {
                    g.DrawString(_railTitles[i], _fChip, nBr, new RectangleF(tRc.X + 4f, tRc.Y, tRc.Width - 8f, bh), _sfCenter);
                }

                int capturedIdx = i;
                _hits.Add(new HitZone { Rect = tRc, OnClick = () => { CommitInlineInput(true); _activeTab = capturedIdx; Invalidate(); } });
                bx += tabW + 4f;
            }

            // Right Side of Mode Rail: [ ⌕ ФИЛЬТР ] + [ ● SYNCED ] + [ ↺ СБРОС ]
            var searchRc = new RectangleF(railRc.Right - 242f, by, 98f, bh);
            bool sHov = searchRc.Contains(_mousePt) || _editingFilter;
            using (GraphicsPath sp = SharpRoundRect(searchRc, 3.5f))
            using (var sb = new SolidBrush(ColDeckInset))
            using (var sPen = new Pen((!string.IsNullOrEmpty(_filterQuery) || sHov) ? ColAccent : ColBorder, 1f))
            using (var st = new SolidBrush(string.IsNullOrEmpty(_filterQuery) ? ColTextMuted : ColAccent))
            {
                g.FillPath(sb, sp);
                g.DrawPath(sPen, sp);
                string fTxt = string.IsNullOrEmpty(_filterQuery) ? "⌕ ПОИСК..." : ("⌕ " + _filterQuery);
                if (!_editingFilter)
                    g.DrawString(fTxt, _fMonoTiny, st, new RectangleF(searchRc.X + 6f, searchRc.Y, searchRc.Width - 10f, bh), _sfLeft);
            }
            _hits.Add(new HitZone { Rect = searchRc, OnClick = () => BeginInlineFilterEdit(searchRc) });

            bool justSaved = (Environment.TickCount - _lastModifiedTick) < 1200 && _lastModifiedTick != 0;
            var statusRc = new RectangleF(railRc.Right - 138f, by, 72f, bh);
            using (var ledBr = new SolidBrush(justSaved ? ColAccent : ColLime))
            using (var stBr = new SolidBrush(justSaved ? ColAccent : ColTextMuted))
            {
                g.FillEllipse(ledBr, statusRc.X + 4f, statusRc.Y + (bh - 6f) / 2f, 6f, 6f);
                g.DrawString(justSaved ? "SAVING" : "SYNCED", _fMonoTiny, stBr, new RectangleF(statusRc.X + 14f, statusRc.Y, 58f, bh), _sfLeft);
            }

            DrawHardwareButton(g, new RectangleF(railRc.Right - 62f, by, 58f, bh), "↺ СБРОС", false, false, () =>
            {
                CommitInlineInput(false);
                _filterQuery = "";
                _cfg.top_margin = 8; _cfg.horizontal_offset = 0;
                _cfg.idle_width = 310; _cfg.idle_height = 36;
                _cfg.expanded_width = 520; _cfg.expanded_height = 224;
                _cfg.ui_scale_percent = 100; _cfg.corner_radius = 30;
                _cfg.anim_duration_ms = 330; _cfg.spring_overshoot_pct = 112;
                ApplyLive();
            });
        }
        private void PaintDeck01PhysicsAndShape(Graphics g)
        {
            var leftCell = new RectangleF(14f, 308f, 488f, 318f);
            DrawBentoCell(g, leftCell, "ГЕОМЕТРИЯ И ПРОПОРЦИИ КАПСУЛЫ", "PRECISION RULERS");

            float gx = leftCell.X + 10f;
            float gy = leftCell.Y + 32f;
            float colW = (leftCell.Width - 28f) * 0.5f;
            float rowH = 84f;
            float gapY = 8f;

            DrawPrecisionTickSlider(g, new RectangleF(gx, gy, colW, rowH),
                "ШИРИНА КОМПАКТ", _cfg.idle_width, 160, 480, _cfg.idle_width + "px", 16,
                () => _cfg.idle_width, v => { _cfg.idle_width = v; _stageMode = StagePreviewMode.Compact; });

            DrawPrecisionTickSlider(g, new RectangleF(gx + colW + 8f, gy, colW, rowH),
                "ВЫСОТА КОМПАКТ", _cfg.idle_height, 26, 68, _cfg.idle_height + "px", 14,
                () => _cfg.idle_height, v => { _cfg.idle_height = v; _stageMode = StagePreviewMode.Compact; });

            gy += rowH + gapY;
            DrawPrecisionTickSlider(g, new RectangleF(gx, gy, colW, rowH),
                "ШИРИНА РАСКРЫТ.", _cfg.expanded_width, 360, 860, _cfg.expanded_width + "px", 16,
                () => _cfg.expanded_width, v => { _cfg.expanded_width = v; _stageMode = StagePreviewMode.Expanded; });

            DrawPrecisionTickSlider(g, new RectangleF(gx + colW + 8f, gy, colW, rowH),
                "ВЫСОТА РАСКРЫТ.", _cfg.expanded_height, 165, 430, _cfg.expanded_height + "px", 14,
                () => _cfg.expanded_height, v => { _cfg.expanded_height = v; _stageMode = StagePreviewMode.Expanded; });

            gy += rowH + gapY;
            DrawPrecisionTickSlider(g, new RectangleF(gx, gy, colW, rowH),
                "РАДИУС СКРУГЛЕНИЯ", _cfg.corner_radius, 12, 48, _cfg.corner_radius + "px", 12,
                () => _cfg.corner_radius, v => _cfg.corner_radius = v);

            DrawPrecisionTickSlider(g, new RectangleF(gx + colW + 8f, gy, colW, rowH),
                "МАСШТАБ UI", _cfg.ui_scale_percent, 80, 150, _cfg.ui_scale_percent + "%", 14,
                () => _cfg.ui_scale_percent, v => _cfg.ui_scale_percent = v);

            var springCell = new RectangleF(510f, 308f, 356f, 214f);
            DrawBentoCell(g, springCell, "ОСЦИЛЛОГРАФ ПРУЖИНЫ", "DAMPED SPRING");

            DrawLiveSpringOscilloscope(g, new RectangleF(springCell.X + 10f, springCell.Y + 30f, springCell.Width - 20f, 56f));

            float sy = springCell.Y + 92f;
            float sColW = (springCell.Width - 26f) * 0.5f;
            DrawPrecisionTickSlider(g, new RectangleF(springCell.X + 10f, sy, sColW, 54f),
                "СКОРОСТЬ", _cfg.anim_duration_ms, 120, 800, string.Format("{0:0.00}s", _cfg.anim_duration_ms / 1000.0), 10,
                () => _cfg.anim_duration_ms, v => _cfg.anim_duration_ms = v);

            DrawPrecisionTickSlider(g, new RectangleF(springCell.X + 16f + sColW, sy, sColW, 54f),
                "УПРУГОСТЬ", _cfg.spring_overshoot_pct, 75, 180, string.Format("{0:0.00}x", _cfg.spring_overshoot_pct / 100.0), 10,
                () => _cfg.spring_overshoot_pct, v => _cfg.spring_overshoot_pct = v);

            DrawPrecisionTickSlider(g, new RectangleF(springCell.X + 10f, sy + 60f, springCell.Width - 20f, 52f),
                "ЗАДЕРЖКА СВОРАЧИВАНИЯ ПОСЛЕ УХОДА КУРСОРА", _cfg.collapse_delay_ms, 100, 3000, _cfg.collapse_delay_ms + "ms", 16,
                () => _cfg.collapse_delay_ms, v => _cfg.collapse_delay_ms = v);

            var trigCell = new RectangleF(510f, 530f, 356f, 96f);
            DrawBentoCell(g, trigCell, "ТАКТИЛЬНЫЙ ОТКЛИК", "INPUT TRIGGERS");

            DrawSegmentedToggle(g, new RectangleF(trigCell.X + 10f, trigCell.Y + 30f, trigCell.Width - 20f, 28f),
                "РАСКРЫВАТЬ ПРИ НАВЕДЕНИИ (HOVER)", _cfg.expand_on_hover, v => _cfg.expand_on_hover = v);
            DrawSegmentedToggle(g, new RectangleF(trigCell.X + 10f, trigCell.Y + 62f, trigCell.Width - 20f, 28f),
                "СВОБОДНЫЙ РЕСАЙЗ LCTRL + МЫШЬ", _cfg.enable_lctrl_resize, v => _cfg.enable_lctrl_resize = v);
        }

        private void PaintDeck02ModulesAndAudio(Graphics g)
        {
            var slotBay = new RectangleF(14f, 308f, 514f, 318f);
            DrawBentoCell(g, slotBay, "СЛОТЫ МОДУЛЕЙ И ВИДЖЕТОВ", "CLICK = LATCH  •  ⚙ = TUNE");

            float cx = slotBay.X + 10f;
            float cy = slotBay.Y + 32f;
            float cW = (slotBay.Width - 28f) * 0.5f;
            float cH = 63f;
            float gapY = 6f;

            DrawModuleCartridgeSlot(g, new RectangleF(cx, cy, cW, cH),
                "МЕДИА В КАПСУЛЕ", _cfg.show_compact_cover ? ("АКТИВЕН • EQ " + (_cfg.eq_style ?? "5 Полос")) : "ОТКЛЮЧЕН",
                _cfg.show_compact_cover, true, _inspectorSubMode == 1,
                () => _cfg.show_compact_cover = !_cfg.show_compact_cover, () => _inspectorSubMode = 1);

            DrawModuleCartridgeSlot(g, new RectangleF(cx + cW + 8f, cy, cW, cH),
                "ТАЙМЕР ПОМОДОРО", _cfg.pomodoro_minutes + " МИН • " + (_cfg.timer_sound_preset ?? "Apple Radar"),
                _cfg.timer_sound_preset != "Без звука", true, _inspectorSubMode == 0,
                () => _inspectorSubMode = 0, () => _inspectorSubMode = 0);

            cy += cH + gapY;
            DrawModuleCartridgeSlot(g, new RectangleF(cx, cy, cW, cH),
                "LIVE УВЕДОМЛЕНИЯ", _cfg.enable_live_activities ? "ВСПЛЫВАЮЩИЕ БАННЕРЫ" : "БЕЗ БАННЕРОВ",
                _cfg.enable_live_activities, false, false,
                () => _cfg.enable_live_activities = !_cfg.enable_live_activities, null);

            DrawModuleCartridgeSlot(g, new RectangleF(cx + cW + 8f, cy, cW, cH),
                "ЧАСЫ КАПСУЛЫ", _cfg.show_clock ? "СЛЕВА • ФОРМАТ 24Ч" : "СКРЫТЫ",
                _cfg.show_clock, false, false,
                () => _cfg.show_clock = !_cfg.show_clock, null);

            cy += cH + gapY;
            DrawModuleCartridgeSlot(g, new RectangleF(cx, cy, cW, cH),
                "ЗАРЯД БАТАРЕИ", _cfg.show_battery ? "МОНИТОРИНГ ПИТАНИЯ" : "СКРЫТ",
                _cfg.show_battery, false, false,
                () => _cfg.show_battery = !_cfg.show_battery, null);

            DrawModuleCartridgeSlot(g, new RectangleF(cx + cW + 8f, cy, cW, cH),
                "ХРАНИЛИЩЕ СКРИНШОТОВ", _cfg.enable_screenshot_vault ? "АВТОПЕРЕХВАТ БУФЕРА" : "ВЫКЛЮЧЕНО",
                _cfg.enable_screenshot_vault, true, _inspectorSubMode == 3,
                () => _cfg.enable_screenshot_vault = !_cfg.enable_screenshot_vault, () => _inspectorSubMode = 3);

            cy += cH + gapY;
            DrawModuleCartridgeSlot(g, new RectangleF(cx, cy, cW, cH),
                "ПОЛКА DROPZONE", _cfg.show_dropzone ? "БУФЕР ФАЙЛОВ DRAG&DROP" : "ВЫКЛЮЧЕНА",
                _cfg.show_dropzone, false, false,
                () => _cfg.show_dropzone = !_cfg.show_dropzone, null);

            DrawModuleCartridgeSlot(g, new RectangleF(cx + cW + 8f, cy, cW, cH),
                "ТЕЛЕМЕТРИЯ & VAULT", _cfg.show_telemetry ? ("CPU/RAM + " + (_cfg.watchdog_action ?? "Сон")) : "СКРЫТА",
                _cfg.show_telemetry, true, _inspectorSubMode == 3,
                () => _cfg.show_telemetry = !_cfg.show_telemetry, () => _inspectorSubMode = 3);

            var insp = new RectangleF(536f, 308f, 330f, 318f);
            string[] subTabs = { "ТАЙМЕР", "ПЛЕЕР", "ЭКВАЛАЙЗЕР", "СКРИНЫ" };
            DrawBentoCell(g, insp, "ИНСПЕКТОР МОДУЛЯ", "SLOT TUNER");

            float sx = insp.X + 10f;
            float sy = insp.Y + 30f;
            float stW = (insp.Width - 32f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                var stRc = new RectangleF(sx + i * (stW + 4f), sy, stW, 22f);
                bool act = (_inspectorSubMode == i);
                using (GraphicsPath sp = SharpRoundRect(stRc, 3.5f))
                using (var sb = new SolidBrush(act ? ColAccentAlpha(40) : ColDeckInset))
                using (var sPen = new Pen(act ? ColAccent : ColBorder, 1f))
                using (var st = new SolidBrush(act ? ColTextMain : ColTextMuted))
                {
                    g.FillPath(sb, sp);
                    g.DrawPath(sPen, sp);
                    g.DrawString(subTabs[i], _fMonoTiny, st, stRc, _sfCenter);
                }
                int capI = i;
                _hits.Add(new HitZone { Rect = stRc, OnClick = () => { CommitInlineInput(true); _inspectorSubMode = capI; Invalidate(); } });
            }

            float iy = sy + 30f;
            float iw = insp.Width - 20f;

            if (_inspectorSubMode == 0)
            {
                DrawPrecisionTickSlider(g, new RectangleF(sx, iy, iw, 54f),
                    "ФОКУС-ТАЙМЕР", _cfg.pomodoro_minutes, 1, 240, _cfg.pomodoro_minutes + " мин", 12,
                    () => _cfg.pomodoro_minutes, v => _cfg.pomodoro_minutes = v);
                iy += 62f;

                DrawChipSelectorMatrix(g, new RectangleF(sx, iy, iw, 102f),
                    "МЕЛОДИЯ ОКОНЧАНИЯ ТАЙМЕРА (CHIP MATRIX)",
                    TimerSoundEngine.Presets,
                    new[] { "Apple Radar", "Crystal", "Digital", "Zen Bell", "Свой звук", "Без звука" },
                    _cfg.timer_sound_preset ?? "Apple Radar", 2,
                    val => { _cfg.timer_sound_preset = val; TimerSoundEngine.PlayAlert(_cfg); });
                iy += 108f;

                DrawHardwareButton(g, new RectangleF(sx, iy, iw * 0.56f - 3f, 24f), "▶ ТЕСТ МЕЛОДИИ", true, false,
                    () => TimerSoundEngine.PlayAlert(_cfg));
                DrawHardwareButton(g, new RectangleF(sx + iw * 0.56f + 3f, iy, iw * 0.44f - 3f, 24f), "■ СТОП ЗВУК", false, false,
                    () => TimerSoundEngine.StopAlert());
                iy += 30f;

                string sndFile = string.IsNullOrEmpty(_cfg.timer_custom_sound_path)
                    ? "СВОЙ MP3/WAV: НЕ ВЫБРАН"
                    : ("ФАЙЛ: " + Path.GetFileName(_cfg.timer_custom_sound_path));
                using (var fb = new SolidBrush(ColTextMuted))
                    g.DrawString(sndFile, _fMonoTiny, fb, new RectangleF(sx, iy, iw, 15f), _sfLeft);
                iy += 17f;

                DrawHardwareButton(g, new RectangleF(sx, iy, iw * 0.65f - 3f, 24f), "ВЫБРАТЬ АУДИОФАЙЛ...", false, false, () =>
                {
                    using (var ofd = new OpenFileDialog())
                    {
                        ofd.Title = "Выберите звуковой файл для таймера Dynamic Island";
                        ofd.Filter = "Аудиофайлы (*.mp3;*.wav;*.m4a;*.wma;*.ogg)|*.mp3;*.wav;*.m4a;*.wma;*.ogg|Все файлы (*.*)|*.*";
                        if (ofd.ShowDialog(this) == DialogResult.OK)
                        {
                            _cfg.timer_custom_sound_path = ofd.FileName;
                            _cfg.timer_sound_preset = "Свой звук";
                            ApplyLive();
                            TimerSoundEngine.PlayAlert(_cfg);
                        }
                    }
                });
                DrawHardwareButton(g, new RectangleF(sx + iw * 0.65f + 3f, iy, iw * 0.35f - 3f, 24f), "СБРОС", false, true, () =>
                {
                    TimerSoundEngine.StopAlert();
                    _cfg.timer_custom_sound_path = "";
                    if (_cfg.timer_sound_preset == "Свой звук") _cfg.timer_sound_preset = "Apple Radar";
                    ApplyLive();
                });
            }
            else if (_inspectorSubMode == 1)
            {
                DrawSegmentedToggle(g, new RectangleF(sx, iy, iw, 28f),
                    "ОБЛОЖКА ТРЕКА В КОМПАКТЕ", _cfg.show_compact_cover, v => _cfg.show_compact_cover = v);
                iy += 33f;
                DrawSegmentedToggle(g, new RectangleF(sx, iy, iw, 28f),
                    "ПРИОРИТЕТ ЯНДЕКС / SPOTIFY", _cfg.prefer_music_players, v => _cfg.prefer_music_players = v);
                iy += 33f;
                DrawSegmentedToggle(g, new RectangleF(sx, iy, iw, 28f),
                    "СКРЫВАТЬ ОСТРОВ ПРИ ПРОСМОТРЕ ВИДЕО", _cfg.hide_on_video_playback, v => _cfg.hide_on_video_playback = v);
                iy += 33f;
                DrawSegmentedToggle(g, new RectangleF(sx, iy, iw, 28f),
                    "LIVE-БАННЕР СМЕНЫ ТРЕКА", _cfg.enable_live_activities, v => _cfg.enable_live_activities = v);
                iy += 35f;

                DrawHardwareButton(g, new RectangleF(sx, iy, iw, 26f),
                    "≋ КАСТОМНЫЙ ЭКВАЛАЙЗЕР (" + (_cfg.eq_style ?? "Столбики") + ") → НАСТРОИТЬ", true, false,
                    () => { _inspectorSubMode = 2; _stageMode = StagePreviewMode.Media; SyncStageTargetsFromMode(true); Invalidate(); });
                iy += 34f;

                var defP = InstalledMusicPlayerDiscovery.ResolveDefaultPlayer(_cfg);
                string defLbl = defP != null ? ("♫ АВТОЗАПУСК PLAY: " + defP.DisplayName + " ▾") : "♫ АВТОЗАПУСК PLAY: СПРАШИВАТЬ (МЕНЮ) ▾";
                var defBtnRc = new RectangleF(sx, iy, iw, 26f);
                DrawHardwareButton(g, defBtnRc, defLbl, defP != null, false, () =>
                {
                    var menu = new IslandContextMenuForm();
                    menu.AddHeader("Автозапуск при нажатии Play / Skip");
                    menu.AddItem("Спрашивать (показывать список)", () =>
                    {
                        _cfg.default_music_player_id = "";
                        ApplyLive();
                    }, false, "gear", null, string.IsNullOrEmpty(_cfg.default_music_player_id));
                    menu.AddSeparator();
                    var found = InstalledMusicPlayerDiscovery.DiscoverPlayers(_cfg, true);
                    foreach (var fp in found)
                    {
                        var capP = fp;
                        bool isDef = string.Equals(_cfg.default_music_player_id, capP.Id, StringComparison.OrdinalIgnoreCase);
                        menu.AddItem(capP.DisplayName, () =>
                        {
                            _cfg.default_music_player_id = capP.Id;
                            ApplyLive();
                        }, false, capP.IsLastUsed ? "star" : (capP.IsWebFallback ? "web" : "note"), null, isDef, capP.IsLastUsed);
                    }
                    menu.ShowAt(PointToScreen(new Point((int)Math.Round(defBtnRc.X * _renderScale), (int)Math.Round((defBtnRc.Bottom + 4f) * _renderScale))), this);
                });
            }
            else if (_inspectorSubMode == 2)
            {
                // Top Scope Switcher: [ КАПСУЛА (КОМПАКТ) ] vs [ РАСКРЫТЫЙ ОСТРОВ ]
                float scopeHalfW = (iw - 4f) * 0.5f;
                var scCompactRc = new RectangleF(sx, iy - 4f, scopeHalfW, 20f);
                var scExpRc = new RectangleF(sx + scopeHalfW + 4f, iy - 4f, scopeHalfW, 20f);

                for (int sm = 0; sm < 2; sm++)
                {
                    var sRc = (sm == 0) ? scCompactRc : scExpRc;
                    bool sAct = (_eqTargetExpandedMode == sm);
                    using (GraphicsPath sp = SharpRoundRect(sRc, 3.5f))
                    using (var sb = new SolidBrush(sAct ? ColAccentAlpha(46) : ColDeckInset))
                    using (var sPen = new Pen(sAct ? ColAccent : ColBorder, 1f))
                    using (var st = new SolidBrush(sAct ? ColTextMain : ColTextMuted))
                    {
                        g.FillPath(sb, sp);
                        g.DrawPath(sPen, sp);
                        g.DrawString(sm == 0 ? "КАПСУЛА (КОМПАКТ)" : "РАСКРЫТЫЙ ОСТРОВ", _fMonoTiny, st, sRc, _sfCenter);
                    }
                    int capSm = sm;
                    _hits.Add(new HitZone
                    {
                        Rect = sRc,
                        OnClick = () =>
                        {
                            CommitInlineInput(true);
                            _eqTargetExpandedMode = capSm;
                            _stageMode = (capSm == 1) ? StagePreviewMode.Expanded : StagePreviewMode.Media;
                            SyncStageTargetsFromMode(true);
                            Invalidate();
                        }
                    });
                }
                iy += 20f;

                if (_eqTargetExpandedMode == 0)
                {
                    string[] eqStyles = { "Столбики", "Точки", "Волна", "Зеркальный", "Выкл" };
                    string[] eqShort = { "Столбики", "Точки", "Волна", "Зеркало", "Выкл" };
                    DrawChipSelectorMatrix(g, new RectangleF(sx, iy, iw, 60f),
                        "СТИЛЬ КОМПАКТ-ЭКВАЛАЙЗЕРА", eqStyles, eqShort, _cfg.eq_style ?? "Столбики", 3,
                        val => { _cfg.eq_style = val; if (val != "Выкл") _stageMode = StagePreviewMode.Media; SyncStageTargetsFromMode(true); });
                    iy += 64f;

                    string[] colModes = { "Градиент темы", "Обложка трека", "Один цвет" };
                    string[] colShort = { "Градиент", "Под обложку", "Один цвет" };
                    DrawChipSelectorMatrix(g, new RectangleF(sx, iy, iw, 38f),
                        "РЕЖИМ ЦВЕТА", colModes, colShort, _cfg.eq_color_mode ?? "Градиент темы", 3,
                        val => _cfg.eq_color_mode = val);
                    iy += 42f;

                    Color curEqCol = ColorThemeUtils.ParseHex(_cfg.eq_custom_color_hex, Color.FromArgb(34, 211, 238));
                    var swRc = new RectangleF(sx, iy + 1f, 22f, 20f);
                    using (GraphicsPath swp = SharpRoundRect(swRc, 4f))
                    using (var swb = new SolidBrush(curEqCol))
                    using (var swPen = new Pen(ColBorderHi, 1f))
                    {
                        g.FillPath(swb, swp);
                        g.DrawPath(swPen, swp);
                    }
                    DrawHardwareButton(g, new RectangleF(sx + 26f, iy, iw - 26f, 22f),
                        "🎨 СВОЙ ЦВЕТ (" + (_cfg.eq_custom_color_hex ?? "#22D3EE") + ")", _cfg.eq_color_mode == "Один цвет", false,
                        () => PickColorInteractive(curEqCol, picked =>
                        {
                            _cfg.eq_custom_color_hex = ColorThemeUtils.ToHex(picked);
                            _cfg.eq_color_mode = "Один цвет";
                        }));
                    iy += 26f;

                    float halfEqW = (iw - 6f) * 0.5f;
                    DrawPrecisionTickSlider(g, new RectangleF(sx, iy, halfEqW, 44f),
                        "ПОЛОСЫ / ТОЧКИ", _cfg.eq_bar_count, 4, 12, _cfg.eq_bar_count.ToString(), 8,
                        () => _cfg.eq_bar_count, v => _cfg.eq_bar_count = v);
                    DrawPrecisionTickSlider(g, new RectangleF(sx + halfEqW + 6f, iy, halfEqW, 44f),
                        "ЧУВСТВИТЕЛЬНОСТЬ", _cfg.eq_sensitivity_pct, 40, 220, _cfg.eq_sensitivity_pct + "%", 9,
                        () => _cfg.eq_sensitivity_pct, v => _cfg.eq_sensitivity_pct = v);
                    iy += 48f;

                    DrawPrecisionTickSlider(g, new RectangleF(sx, iy, iw, 44f),
                        "ПЛАВНОСТЬ АНИМАЦИИ", _cfg.eq_smoothing_pct, 10, 95, _cfg.eq_smoothing_pct + "%", 14,
                        () => _cfg.eq_smoothing_pct, v => _cfg.eq_smoothing_pct = v);
                }
                else
                {
                    // Multi-Faceted Expanded Island Equalizer Studio
                    string[] expStyles = { "Столбики", "Точки", "Волна", "Круговой", "Зеркальный", "Выкл" };
                    string[] expShort = { "Столбики", "Точки", "Волна", "Круговой", "Зеркало", "Выкл" };
                    DrawChipSelectorMatrix(g, new RectangleF(sx, iy, iw, 45f),
                        "", expStyles, expShort, _cfg.exp_eq_style ?? "Столбики", 3,
                        val => { _cfg.exp_eq_style = val; _stageMode = StagePreviewMode.Expanded; SyncStageTargetsFromMode(true); });
                    iy += 49f;

                    string[] expCols = { "Градиент темы", "Обложка трека", "Один цвет", "Градиент 2 цвета", "Градиент 3 цвета" };
                    string[] expColShort = { "Тема", "Обложка", "1 Цвет", "2 Цвета", "3 Цвета" };
                    DrawChipSelectorMatrix(g, new RectangleF(sx, iy, iw, 45f),
                        "", expCols, expColShort, _cfg.exp_eq_color_mode ?? "Градиент темы", 3,
                        val => { _cfg.exp_eq_color_mode = val; _stageMode = StagePreviewMode.Expanded; SyncStageTargetsFromMode(false); });
                    iy += 49f;

                    // 3 Interactive Color Swatches [🎨 C1] [🎨 C2] [🎨 C3] + [✨ GLOW] toggle
                    Color c1 = ColorThemeUtils.ParseHex(_cfg.exp_eq_color1_hex, Color.FromArgb(34, 211, 238));
                    Color c2 = ColorThemeUtils.ParseHex(_cfg.exp_eq_color2_hex, Color.FromArgb(168, 85, 247));
                    Color c3 = ColorThemeUtils.ParseHex(_cfg.exp_eq_color3_hex, Color.FromArgb(236, 72, 153));
                    Color[] swArr = { c1, c2, c3 };
                    string[] swLbls = { "C1", "C2", "C3" };
                    float swBtnW = 58f;
                    for (int ci = 0; ci < 3; ci++)
                    {
                        var bRc = new RectangleF(sx + ci * (swBtnW + 4f), iy, swBtnW, 20f);
                        bool bHov = bRc.Contains(_mousePt);
                        using (GraphicsPath bp = SharpRoundRect(bRc, 3.5f))
                        using (var bb = new SolidBrush(bHov ? ColDeckHover : ColDeckInset))
                        using (var bPen = new Pen(bHov ? ColAccent : ColBorder, 1f))
                        using (var swBrush = new SolidBrush(swArr[ci]))
                        using (var tb = new SolidBrush(ColTextMain))
                        {
                            g.FillPath(bb, bp);
                            g.DrawPath(bPen, bp);
                            g.FillRectangle(swBrush, bRc.X + 5f, bRc.Y + 4f, 12f, 12f);
                            g.DrawString("🎨 " + swLbls[ci], _fMonoTiny, tb, new RectangleF(bRc.X + 19f, bRc.Y, bRc.Width - 21f, 20f), _sfLeft);
                        }
                        int capCi = ci;
                        Color capStart = swArr[ci];
                        _hits.Add(new HitZone
                        {
                            Rect = bRc,
                            OnClick = () => PickColorInteractive(capStart, picked =>
                            {
                                string hex = ColorThemeUtils.ToHex(picked);
                                if (capCi == 0)
                                {
                                    _cfg.exp_eq_color1_hex = hex;
                                    if (_cfg.exp_eq_color_mode == "Градиент темы" || _cfg.exp_eq_color_mode == "Обложка трека")
                                        _cfg.exp_eq_color_mode = "Один цвет";
                                }
                                else if (capCi == 1)
                                {
                                    _cfg.exp_eq_color2_hex = hex;
                                    if (_cfg.exp_eq_color_mode != "Градиент 2 цвета" && _cfg.exp_eq_color_mode != "Градиент 3 цвета")
                                        _cfg.exp_eq_color_mode = "Градиент 2 цвета";
                                }
                                else
                                {
                                    _cfg.exp_eq_color3_hex = hex;
                                    _cfg.exp_eq_color_mode = "Градиент 3 цвета";
                                }
                                _stageMode = StagePreviewMode.Expanded;
                            })
                        });
                    }

                    float glowX = sx + 3f * (swBtnW + 4f);
                    DrawHardwareButton(g, new RectangleF(glowX, iy, iw - (glowX - sx), 20f),
                        _cfg.exp_eq_glow_enabled ? "✨ GLOW: ВКЛ" : "✨ GLOW: ВЫКЛ", _cfg.exp_eq_glow_enabled, false,
                        () => { _cfg.exp_eq_glow_enabled = !_cfg.exp_eq_glow_enabled; _stageMode = StagePreviewMode.Expanded; ApplyLive(); });
                    iy += 24f;

                    float halfW = (iw - 6f) * 0.5f;
                    float slH = 34f;
                    DrawPrecisionTickSlider(g, new RectangleF(sx, iy, halfW, slH),
                        "ПОЛОСЫ", _cfg.exp_eq_bar_count, 8, 48, _cfg.exp_eq_bar_count.ToString(), 8,
                        () => _cfg.exp_eq_bar_count, v => { _cfg.exp_eq_bar_count = v; _stageMode = StagePreviewMode.Expanded; });
                    DrawPrecisionTickSlider(g, new RectangleF(sx + halfW + 6f, iy, halfW, slH),
                        "ВЫСОТА", _cfg.exp_eq_height_pct, 35, 180, _cfg.exp_eq_height_pct + "%", 8,
                        () => _cfg.exp_eq_height_pct, v => { _cfg.exp_eq_height_pct = v; _stageMode = StagePreviewMode.Expanded; });
                    iy += slH + 4f;

                    DrawPrecisionTickSlider(g, new RectangleF(sx, iy, halfW, slH),
                        "ТОЛЩИНА", _cfg.exp_eq_thickness_px, 2, 14, _cfg.exp_eq_thickness_px + "px", 6,
                        () => _cfg.exp_eq_thickness_px, v => { _cfg.exp_eq_thickness_px = v; _stageMode = StagePreviewMode.Expanded; });
                    DrawPrecisionTickSlider(g, new RectangleF(sx + halfW + 6f, iy, halfW, slH),
                        "СКРУГЛ.", _cfg.exp_eq_roundness_pct, 0, 100, _cfg.exp_eq_roundness_pct + "%", 6,
                        () => _cfg.exp_eq_roundness_pct, v => { _cfg.exp_eq_roundness_pct = v; _stageMode = StagePreviewMode.Expanded; });
                    iy += slH + 4f;

                    DrawPrecisionTickSlider(g, new RectangleF(sx, iy, halfW, slH),
                        "ПРОЗРАЧН.", _cfg.exp_eq_opacity_pct, 15, 100, _cfg.exp_eq_opacity_pct + "%", 6,
                        () => _cfg.exp_eq_opacity_pct, v => { _cfg.exp_eq_opacity_pct = v; _stageMode = StagePreviewMode.Expanded; });
                    DrawPrecisionTickSlider(g, new RectangleF(sx + halfW + 6f, iy, halfW, slH),
                        "ПЛАВНОСТЬ", _cfg.exp_eq_smoothing_pct, 10, 95, _cfg.exp_eq_smoothing_pct + "%", 6,
                        () => _cfg.exp_eq_smoothing_pct, v => { _cfg.exp_eq_smoothing_pct = v; _stageMode = StagePreviewMode.Expanded; });
                }
            }
            else
            {
                DrawSegmentedToggle(g, new RectangleF(sx, iy, iw, 32f),
                    "ПЕРЕХВАТ СКРИНШОТОВ СЕССИИ", _cfg.enable_screenshot_vault, v => _cfg.enable_screenshot_vault = v);
                iy += 38f;
                DrawSegmentedToggle(g, new RectangleF(sx, iy, iw, 32f),
                    "СТОП-ТАЙМЕР ЗАКАЧЕК (WATCHDOG)", _cfg.enable_download_watchdog, v => _cfg.enable_download_watchdog = v);
                iy += 40f;

                DrawPrecisionTickSlider(g, new RectangleF(sx, iy, iw, 54f),
                    "ПОРОГ АКТИВНОЙ ЗАКАЧКИ", _cfg.download_threshold_mbps, 1, 50, _cfg.download_threshold_mbps + " MB/s", 12,
                    () => _cfg.download_threshold_mbps, v => _cfg.download_threshold_mbps = v);
                iy += 62f;

                string[] wdVals = { "Сон", "Гибернация", "Выключение" };
                DrawChipSelectorMatrix(g, new RectangleF(sx, iy, iw, 50f),
                    "ДЕЙСТВИЕ ПОСЛЕ ОКОНЧАНИЯ ЗАГРУЗКИ", wdVals, wdVals, _cfg.watchdog_action ?? "Сон", 3,
                    val => _cfg.watchdog_action = val);
            }
        }
        private void PaintDeck03ScreenAndModes(Graphics g)
        {
            var padCell = new RectangleF(14f, 308f, 446f, 318f);
            DrawBentoCell(g, padCell, "SPATIAL MONITOR PAD", "2D COORDINATE DECK");

            Screen[] screens = Screen.AllScreens;
            int monCount = Math.Max(1, screens.Length);
            string[] monVals = new string[monCount];
            string[] monLbls = new string[monCount];
            for (int i = 0; i < monCount; i++)
            {
                monVals[i] = i.ToString();
                monLbls[i] = string.Format("DISPLAY {0} ({1}×{2})", i + 1, screens[i].Bounds.Width, screens[i].Bounds.Height);
            }

            float px = padCell.X + 10f;
            float pw = padCell.Width - 20f;
            DrawChipSelectorMatrix(g, new RectangleF(px, padCell.Y + 30f, pw, 26f),
                "", monVals, monLbls, Math.Max(0, Math.Min(monCount - 1, _cfg.monitor_index)).ToString(),
                Math.Min(3, monCount),
                val => { int mi; if (int.TryParse(val, out mi)) _cfg.monitor_index = mi; });

            DrawSpatialScreenPad(g, new RectangleF(px, padCell.Y + 62f, pw, 152f));

            DrawHardwareButton(g, new RectangleF(padCell.Right - 118f, padCell.Y + 190f, 102f, 20f), "ЦЕНТР [0, +8]", false, false, () =>
            {
                _cfg.horizontal_offset = 0;
                _cfg.top_margin = 8;
                ApplyLive();
            });

            float halfW = (pw - 8f) * 0.5f;
            DrawPrecisionTickSlider(g, new RectangleF(px, padCell.Y + 222f, halfW, 86f),
                "СДВИГ ПО X", _cfg.horizontal_offset, -500, 500, string.Format("{0:+#;-#;0}px", _cfg.horizontal_offset), 16,
                () => _cfg.horizontal_offset, v => _cfg.horizontal_offset = v);

            DrawPrecisionTickSlider(g, new RectangleF(px + halfW + 8f, padCell.Y + 222f, halfW, 86f),
                "ОТСТУП СВЕРХУ Y", _cfg.top_margin, 0, 120, "+" + _cfg.top_margin + "px", 12,
                () => _cfg.top_margin, v => _cfg.top_margin = v);

            var modeCell = new RectangleF(468f, 308f, 398f, 318f);
            DrawBentoCell(g, modeCell, "ИГРОВОЙ РЕЖИМ, ВИДЕО И ПРИЗРАК", "D3D • VIDEO • TOP");

            float mx = modeCell.X + 10f;
            float mw = modeCell.Width - 20f;
            float my = modeCell.Y + 30f;

            string[] fsVals = { "Неоновая телеметрия", "Авто-скрытие", "Только по клику" };
            string[] fsShort = { "Неон-телеметрия", "Авто-скрытие", "По клику" };
            DrawChipSelectorMatrix(g, new RectangleF(mx, my, mw, 46f),
                "ДЕТЕКТОР ПОЛНОЭКРАННЫХ ИГР (D3D FULLSCREEN)", fsVals, fsShort,
                _cfg.fullscreen_mode ?? "Неоновая телеметрия", 3,
                val => { _cfg.fullscreen_mode = val; _cfg.hide_in_fullscreen = (val == "Авто-скрытие"); });
            my += 52f;

            DrawSegmentedToggle(g, new RectangleF(mx, my, mw, 28f),
                "СКРЫВАТЬ ОСТРОВ ПРИ ВОСПРОИЗВЕДЕНИИ ВИДЕО", _cfg.hide_on_video_playback, v => _cfg.hide_on_video_playback = v);
            my += 33f;

            DrawSegmentedToggle(g, new RectangleF(mx, my, mw, 28f),
                "РЕЖИМ «ПРИЗРАКА» (20% OPACITY • ПРОПУСК КЛИКОВ)", _cfg.enable_ghost_mode, v => _cfg.enable_ghost_mode = v);
            my += 33f;


            DrawSegmentedToggle(g, new RectangleF(mx, my, mw, 28f),
                "ПРИОРИТЕТ ЯНДЕКС МУЗЫКИ / SPOTIFY", _cfg.prefer_music_players, v => _cfg.prefer_music_players = v);
            my += 34f;

            var hkBox = new RectangleF(mx, my, mw, 90f);
            using (GraphicsPath hp = SharpRoundRect(hkBox, 5f))
            using (var hb = new SolidBrush(ColDeckInset))
            using (var hPen = new Pen(ColBorder, 1f))
            {
                g.FillPath(hb, hp);
                g.DrawPath(hPen, hp);
            }

            string[,] hotkeys =
            {
                { "ALT + SPACE", "ВЫХОД ИЗ ПРИЗРАКА / РАСКРЫТЬ" },
                { "LCTRL + ЛКМ", "РАСТЯГИВАНИЕ ОСТРОВА МЫШЬЮ" },
                { "LCTRL + КОЛЕСО", "МАСШТАБ ТЕКСТА И ИКОНОК" },
                { "LCTRL + СКМ", "МГНОВЕННЫЙ СБРОС РАЗМЕРОВ" }
            };
            float hkColW = (mw - 18f) * 0.5f;
            for (int i = 0; i < 4; i++)
            {
                int r = i / 2;
                int c = i % 2;
                float hx = mx + 8f + c * (hkColW + 4f);
                float hy = my + 8f + r * 40f;
                using (var kBr = new SolidBrush(ColAccent))
                using (var dBr = new SolidBrush(ColTextMuted))
                {
                    g.DrawString("[" + hotkeys[i, 0] + "]", _fMonoTiny, kBr, new RectangleF(hx, hy, hkColW, 15f), _sfLeft);
                    g.DrawString(hotkeys[i, 1], _fSub, dBr, new RectangleF(hx, hy + 15f, hkColW, 15f), _sfLeft);
                }
            }
        }

        private void PaintDeck04SkinAndSystem(Graphics g)
        {
            var palCell = new RectangleF(14f, 308f, 456f, 318f);
            DrawBentoCell(g, palCell, "ПАЛИТРА АКЦЕНТОВ И ОПТИКА КАПСУЛЫ", "COLOR & OPTICS");

            float px = palCell.X + 10f;
            float pw = palCell.Width - 20f;
            float py = palCell.Y + 32f;

            string[] themes =
            {
                "Kinetic Orange", "Acid Lime", "Dinasmic Neon",
                "Apple Blue", "iOS Cyan-Purple", "Yandex Gold-Yellow",
                "Spotify Neon Green", "Crimson Sunset", "Minimal White"
            };
            string[] themeShort =
            {
                "Kinetic #FF5500", "Acid #C8FF00", "Dinasmic Neon",
                "Apple Blue", "Cyan-Purple", "Yandex Gold",
                "Spotify Green", "Crimson", "Minimal White"
            };
            Color[] swatches =
            {
                Color.FromArgb(255, 85, 0),
                Color.FromArgb(200, 255, 0),
                Color.FromArgb(34, 211, 238),
                Color.FromArgb(10, 132, 255),
                Color.FromArgb(168, 85, 247),
                Color.FromArgb(255, 214, 10),
                Color.FromArgb(48, 209, 88),
                Color.FromArgb(255, 55, 95),
                Color.FromArgb(245, 245, 247)
            };

            DrawChipSelectorMatrix(g, new RectangleF(px, py, pw, 92f),
                "АКЦЕНТНАЯ ПАЛИТРА ОСТРОВА (9 СТУДИЙНЫХ ПРОФИЛЕЙ)",
                themes, themeShort, _cfg.theme_preset ?? "Dinasmic Neon", 3,
                val => _cfg.theme_preset = val, swatches);
            py += 98f;

            string[] uiPresets = { "Kinetic Dark", "Daylight Light", "Cyber Neon", "Monochrome", "Custom" };
            string[] uiLabels = { "Тёмная", "Светлая", "Неон", "Монохром", "Своя" };
            Color[] uiSwatches =
            {
                Color.FromArgb(255, 85, 0),
                Color.FromArgb(240, 244, 252),
                Color.FromArgb(34, 211, 238),
                Color.FromArgb(212, 212, 218),
                ColorThemeUtils.ParseHex(_cfg.settings_custom_accent_hex, ColAccent)
            };
            DrawChipSelectorMatrix(g, new RectangleF(px, py, pw, 42f),
                "ЦВЕТОВАЯ ГАММА ОКНА НАСТРОЕК (ПРИМЕНЯЕТСЯ НА ЛЕТУ)",
                uiPresets, uiLabels, _cfg.settings_theme_preset ?? "Kinetic Dark", 5,
                val =>
                {
                    _cfg.settings_theme_preset = val;
                    if (val != "Custom") _cfg.settings_custom_bg_hex = "";
                }, uiSwatches);
            py += 46f;

            float bSyncW = pw * 0.42f - 4f;
            float bAccW = pw * 0.30f - 2f;
            float bBgW = pw - bSyncW - bAccW - 8f;
            DrawHardwareButton(g, new RectangleF(px, py, bSyncW, 24f),
                _cfg.settings_sync_island_accent ? "● СИНХР. С ОСТРОВОМ: ВКЛ" : "○ СИНХР. С ОСТРОВОМ",
                _cfg.settings_sync_island_accent, false,
                () =>
                {
                    _cfg.settings_sync_island_accent = !_cfg.settings_sync_island_accent;
                    ApplyLive();
                });

            DrawHardwareButton(g, new RectangleF(px + bSyncW + 4f, py, bAccW, 24f),
                "🎨 АКЦЕНТ UI", _cfg.settings_theme_preset == "Custom" && !_cfg.settings_sync_island_accent, false,
                () => PickColorInteractive(ColAccent, picked =>
                {
                    if (_cfg.settings_theme_preset != "Custom" && string.IsNullOrEmpty(_cfg.settings_custom_bg_hex))
                        _cfg.settings_custom_bg_hex = ColorThemeUtils.ToHex(ColChassis);
                    _cfg.settings_custom_accent_hex = ColorThemeUtils.ToHex(picked);
                    _cfg.settings_sync_island_accent = false;
                    _cfg.settings_theme_preset = "Custom";
                }));

            DrawHardwareButton(g, new RectangleF(px + bSyncW + bAccW + 8f, py, bBgW, 24f),
                "🎨 ФОН UI", !string.IsNullOrEmpty(_cfg.settings_custom_bg_hex), false,
                () => PickColorInteractive(ColChassis, picked =>
                {
                    _cfg.settings_custom_bg_hex = ColorThemeUtils.ToHex(picked);
                    if (string.IsNullOrEmpty(_cfg.settings_custom_accent_hex))
                        _cfg.settings_custom_accent_hex = ColorThemeUtils.ToHex(ColAccent);
                    _cfg.settings_theme_preset = "Custom";
                }));
            py += 30f;

            int opPct = (int)Math.Round(_cfg.bg_opacity / 2.55f);
            float halfW = (pw - 8f) * 0.5f;
            DrawPrecisionTickSlider(g, new RectangleF(px, py, halfW, 74f),
                "ПЛОТНОСТЬ ФОНА", opPct, 25, 100, opPct + "%", 14,
                () => (int)Math.Round(_cfg.bg_opacity / 2.55f),
                v => _cfg.bg_opacity = Math.Max(64, Math.Min(255, (int)Math.Round(v * 2.55f))));

            DrawPrecisionTickSlider(g, new RectangleF(px + halfW + 8f, py, halfW, 74f),
                "КОНТУРНЫЙ БЛИК", _cfg.border_glow, 0, 140, _cfg.border_glow.ToString(), 14,
                () => _cfg.border_glow, v => _cfg.border_glow = v);
            py += 80f;

            DrawHardwareButton(g, new RectangleF(px, py, pw, 23f),
                "≋ СТУДИЯ ЭКВАЛАЙЗЕРА: " + (_cfg.eq_style ?? "Столбики").ToUpperInvariant() + " • " + (_cfg.eq_color_mode ?? "Градиент темы").ToUpperInvariant() + " → ОТКРЫТЬ",
                false, false,
                () => { _activeTab = 1; _inspectorSubMode = 2; _stageMode = StagePreviewMode.Media; SyncStageTargetsFromMode(true); Invalidate(); });

            var skinCell = new RectangleF(478f, 308f, 388f, 204f);
            string bgName = string.IsNullOrEmpty(_cfg.custom_bg_path) ? "PURE #000000" : Path.GetFileName(_cfg.custom_bg_path);
            DrawBentoCell(g, skinCell, "КАСТОМНЫЙ GIF / ФОТО СКИН", bgName);

            float sx = skinCell.X + 10f;
            float sw = skinCell.Width - 20f;
            float sy = skinCell.Y + 30f;

            DrawHardwareButton(g, new RectangleF(sx, sy, sw * 0.68f - 3f, 24f), "ЗАГРУЗИТЬ GIF / ФОТО...", true, false, () =>
            {
                using (var ofd = new OpenFileDialog())
                {
                    ofd.Title = "Выберите GIF или Фото для скина Dynamic Island";
                    ofd.Filter = "GIF и Фото (*.gif;*.png;*.jpg;*.jpeg;*.bmp)|*.gif;*.png;*.jpg;*.jpeg;*.bmp";
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                    {
                        _cfg.custom_bg_path = ofd.FileName;
                        ApplyLive();
                    }
                }
            });
            DrawHardwareButton(g, new RectangleF(sx + sw * 0.68f + 3f, sy, sw * 0.32f - 3f, 24f), "СБРОС СКИНА", false, true, () =>
            {
                _cfg.custom_bg_path = "";
                ApplyLive();
            });
            sy += 30f;

            string[] fitVals = { "1:1 По размеру островка", "Smart Cover", "Contain" };
            string[] fitShort = { "1:1 Остров", "Smart Cover", "Contain" };
            DrawChipSelectorMatrix(g, new RectangleF(sx, sy, sw, 42f),
                "КАДРИРОВАНИЕ", fitVals, fitShort, _cfg.custom_bg_fit_mode ?? "1:1 По размеру островка", 3,
                val => _cfg.custom_bg_fit_mode = val);
            sy += 46f;

            string[] scopeVals = { "Везде", "Только компактный", "Только раскрытый" };
            string[] scopeShort = { "Везде", "Только компакт", "Только раскрыт." };
            DrawChipSelectorMatrix(g, new RectangleF(sx, sy, sw, 42f),
                "ОБЛАСТЬ ПОКАЗА", scopeVals, scopeShort, _cfg.custom_bg_scope ?? "Везде", 3,
                val => _cfg.custom_bg_scope = val);
            sy += 46f;

            DrawPrecisionTickSlider(g, new RectangleF(sx, sy, sw, 36f),
                "ЗАТЕМНЕНИЕ МЕДИА-СКИНА", _cfg.custom_bg_dim_percent, 0, 85, _cfg.custom_bg_dim_percent + "%", 12,
                () => _cfg.custom_bg_dim_percent, v => _cfg.custom_bg_dim_percent = v);

            var sysCell = new RectangleF(478f, 520f, 388f, 106f);
            DrawBentoCell(g, sysCell, "СИСТЕМА И ОБНОВЛЕНИЯ", "v" + UpdateManager.CurrentVersionStr);

            float bx = sysCell.X + 10f;
            float bw = sysCell.Width - 20f;
            DrawSegmentedToggle(g, new RectangleF(bx, sysCell.Y + 28f, bw, 24f),
                "АВТОЗАПУСК ПРИ ВХОДЕ В WINDOWS", _cfg.autostart, v => _cfg.autostart = v);
            DrawSegmentedToggle(g, new RectangleF(bx, sysCell.Y + 55f, bw, 24f),
                "АВТО-УСТАНОВКА ОБНОВЛЕНИЙ (MAIN/RELEASE)", _cfg.auto_update_enabled, v => _cfg.auto_update_enabled = v);

            DrawHardwareButton(g, new RectangleF(bx, sysCell.Y + 81f, bw, 20f),
                "↻ ОБНОВИТЬ ПРОГРАММУ — ПРОВЕРИТЬ СЕЙЧАС", true, false, () =>
                {
                    if (ManualUpdateCheckRequested != null) ManualUpdateCheckRequested();
                });
        }

        private void UpdateSliderFromMouseX(PrecisionSliderHit s, float mouseX)
        {
            CommitInlineInput(false);
            float left = s.TrackRect.X + 5f;
            float width = Math.Max(1f, s.TrackRect.Width - 10f);
            float ratio = Math.Max(0f, Math.Min(1f, (mouseX - left) / width));
            int val = s.MinVal + (int)Math.Round(ratio * (s.MaxVal - s.MinVal));
            s.Setter(val);
            ApplyLive();
        }

        private void UpdateSpatialPadFromPoint(PointF pt)
        {
            if (_spatialPadRect.Width < 20f || _spatialPadRect.Height < 20f) return;
            CommitInlineInput(false);
            float rx = Math.Max(0f, Math.Min(1f, (pt.X - (_spatialPadRect.X + 24f)) / Math.Max(1f, _spatialPadRect.Width - 48f)));
            float ry = Math.Max(0f, Math.Min(1f, (pt.Y - (_spatialPadRect.Y + 8f)) / Math.Max(1f, _spatialPadRect.Height - 34f)));
            _cfg.horizontal_offset = (int)Math.Round(-500f + rx * 1000f);
            _cfg.top_margin = (int)Math.Round(ry * 120f);
            ApplyLive();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (e.Delta == 0) return;
            PointF pt = ToLogicalPt(e.Location);
            int dir = e.Delta > 0 ? 1 : -1;

            foreach (var s in _sliderHits)
            {
                if (s.WheelRect.Contains(pt))
                {
                    CommitInlineInput(false);
                    int span = s.MaxVal - s.MinVal;
                    int step = span > 400 ? 5 : 1;
                    int next = Math.Max(s.MinVal, Math.Min(s.MaxVal, s.Getter() + dir * step));
                    s.Setter(next);
                    ApplyLive();
                    return;
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            PointF pt = ToLogicalPt(e.Location);

            if (_inlineBox.Visible && !_inlineBox.Bounds.Contains(e.Location))
                CommitInlineInput(true);

            if (e.Button != MouseButtons.Left) return;

            foreach (var h in _hits)
            {
                if (h.Rect.Contains(pt))
                {
                    h.OnClick();
                    return;
                }
            }

            foreach (var s in _sliderHits)
            {
                if (s.TrackRect.Contains(pt))
                {
                    _draggingSlider = s;
                    UpdateSliderFromMouseX(s, pt.X);
                    return;
                }
            }

            if (_spatialPadRect.Width > 0 && _spatialPadRect.Contains(pt))
            {
                _draggingSpatialPad = true;
                UpdateSpatialPadFromPoint(pt);
                return;
            }

            if (pt.Y <= 36f)
            {
                NativeWin32.BeginNativeCaptionDrag(Handle);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _mousePt = ToLogicalPt(e.Location);

            if (_draggingSlider != null && (e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                UpdateSliderFromMouseX(_draggingSlider, _mousePt.X);
                return;
            }

            if (_draggingSpatialPad && (e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                UpdateSpatialPadFromPoint(_mousePt);
                return;
            }

            int sig = -1;
            for (int i = 0; i < _hits.Count; i++)
            {
                if (_hits[i].Rect.Contains(_mousePt)) { sig = i; break; }
            }
            if (sig < 0)
            {
                for (int i = 0; i < _sliderHits.Count; i++)
                {
                    if (_sliderHits[i].WheelRect.Contains(_mousePt)) { sig = 1000 + i; break; }
                }
            }
            if (sig != _lastSettingsHoverSig)
            {
                _lastSettingsHoverSig = sig;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool endedSlider = (_draggingSlider != null);
            _draggingSlider = null;
            _draggingSpatialPad = false;
            _draggingWindow = false;
            if (endedSlider)
            {
                SyncSettingsWindowScale(true);
                Invalidate();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try { _stageTimer.Stop(); _stageTimer.Dispose(); } catch { }
            try { _stageBgPreview.Dispose(); } catch { }
            try { _fConsoleBrand.Dispose(); _fBentoHeader.Dispose(); _fLabel.Dispose(); _fSub.Dispose(); _fChip.Dispose(); _fMonoBig.Dispose(); _fMonoVal.Dispose(); _fMonoTiny.Dispose(); } catch { }
            try { _sfLeft.Dispose(); _sfCenter.Dispose(); _sfRight.Dispose(); } catch { }
            try { if (_inlineBox != null && _inlineBox.Font != null) _inlineBox.Font.Dispose(); } catch { }
            try { if (Icon != null) { Icon oldIco = Icon; Icon = null; oldIco.Dispose(); } } catch { }
            try { if (Region != null) { Region oldRgn = Region; Region = null; oldRgn.Dispose(); } } catch { }
            TimerSoundEngine.StopAlert();
            base.OnFormClosing(e);
        }
    }
    public sealed class IslandContextMenuItem
    {
        public string Text;
        public Action OnClick;
        public bool IsSeparator;
        public bool IsDestructive;
        public bool IsHeader;
        public bool IsChecked;
        public bool IsBold;
        public string Glyph;                      // vector glyph id (see IslandContextMenuForm.DrawGlyph)
        public Bitmap Icon;                       // shared cache bitmap: NEVER disposed by the menu
        public Action<IslandContextMenuForm> SubmenuBuilder;
    }

    // Unified Dynamic Island menu: per-pixel-alpha layered window (anti-aliased corners + soft shadow),
    // vector glyphs, headers, check marks, nested submenus, DPI-aware, fade/slide animation.
    public sealed class IslandContextMenuForm : Form
    {
        private readonly List<IslandContextMenuItem> _items = new List<IslandContextMenuItem>();
        private readonly List<RectangleF> _itemRects = new List<RectangleF>();
        private int _hoverIdx = -1;
        private IslandContextMenuForm _parentMenu;
        private IslandContextMenuForm _childMenu;
        private bool _isSub;
        private bool _closing;
        private float _s = 1f;
        private int _pad, _bodyW, _bodyH, _surfW, _surfH;

        private Font _font, _fontBold, _fontHead;
        private StringFormat _sf;
        private IntPtr _hdc = IntPtr.Zero, _hbmp = IntPtr.Zero, _oldObj = IntPtr.Zero, _bits = IntPtr.Zero;
        private Bitmap _wrap;
        private Graphics _g;

        private System.Windows.Forms.Timer _anim;
        private readonly Stopwatch _animWatch = new Stopwatch();
        private bool _animOpening = true;
        private float _animDurMs = 150f;
        private int _alpha = 0;
        private float _yOff = 0f;

        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point pt, uint dwFlags);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        public IslandContextMenuForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            BackColor = Color.FromArgb(19, 21, 28);
            Deactivate += (s, e) => { if (!_isSub) RequestClose(); };
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) RequestClose(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= NativeWin32.WS_EX_TOOLWINDOW | NativeWin32.WS_EX_TOPMOST | NativeWin32.WS_EX_LAYERED;
                if (_isSub) cp.ExStyle |= NativeWin32.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return _isSub; } }
        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void WndProc(ref Message m)
        {
            if (_isSub && m.Msg == NativeWin32.WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)NativeWin32.MA_NOACTIVATE;
                return;
            }
            base.WndProc(ref m);
        }

        // ------------------------------------------------------------------ builders
        public IslandContextMenuItem AddItem(string text, Action onClick, bool isDestructive = false, string glyph = null, Bitmap icon = null, bool isChecked = false, bool isBold = false)
        {
            var it = new IslandContextMenuItem { Text = text ?? "", OnClick = onClick, IsDestructive = isDestructive, Glyph = glyph, Icon = icon, IsChecked = isChecked, IsBold = isBold };
            _items.Add(it);
            return it;
        }

        public void AddHeader(string text)
        {
            _items.Add(new IslandContextMenuItem { Text = text ?? "", IsHeader = true });
        }

        public void AddSeparator()
        {
            _items.Add(new IslandContextMenuItem { IsSeparator = true });
        }

        public void AddSubmenu(string text, Action<IslandContextMenuForm> builder, string glyph = null)
        {
            _items.Add(new IslandContextMenuItem { Text = text ?? "", Glyph = glyph, SubmenuBuilder = builder });
        }

        // ------------------------------------------------------------------ show / layout
        public void ShowAt(Point screenPt, IWin32Window owner = null, bool forceForeground = false)
        {
            float dpi = 96f;
            try
            {
                uint dx, dy;
                IntPtr mon = MonitorFromPoint(screenPt, 2);
                if (mon != IntPtr.Zero && GetDpiForMonitor(mon, 0, out dx, out dy) == 0 && dx >= 72 && dx <= 384) dpi = dx;
            }
            catch { }
            _s = Math.Max(1f, dpi / 96f);
            BuildFontsAndLayout();

            Rectangle wa = Screen.FromPoint(screenPt).WorkingArea;
            int m = (int)Math.Round(6 * _s);
            int bx = screenPt.X, by = screenPt.Y;
            if (bx + _bodyW > wa.Right - m) bx = wa.Right - m - _bodyW;
            if (by + _bodyH > wa.Bottom - m) by = screenPt.Y - _bodyH - 4;
            bx = Math.Max(wa.Left + m, Math.Min(wa.Right - m - _bodyW, bx));
            by = Math.Max(wa.Top + m, Math.Min(wa.Bottom - m - _bodyH, by));
            PlaceAndShow(bx, by, owner);
            if (!_isSub)
            {
                try { Activate(); } catch { }
                if (forceForeground) { try { NativeWin32.ForceForegroundWindow(Handle); } catch { } }
            }
        }

        private void ShowAsSubmenu(IslandContextMenuForm parent, Rectangle parentBodyScreen, int itemTopScreen)
        {
            _parentMenu = parent;
            _isSub = true;
            _s = parent._s;
            BuildFontsAndLayout();

            Rectangle wa = Screen.FromPoint(new Point(parentBodyScreen.Right, itemTopScreen)).WorkingArea;
            int m = (int)Math.Round(6 * _s);
            int gap = (int)Math.Round(2 * _s);
            int bx = parentBodyScreen.Right + gap;
            if (bx + _bodyW > wa.Right - m) bx = parentBodyScreen.Left - _bodyW - gap;
            int by = itemTopScreen - (int)Math.Round(6 * _s);
            bx = Math.Max(wa.Left + m, Math.Min(wa.Right - m - _bodyW, bx));
            by = Math.Max(wa.Top + m, Math.Min(wa.Bottom - m - _bodyH, by));
            PlaceAndShow(bx, by, null);
        }

        private void BuildFontsAndLayout()
        {
            DisposeFonts();
            _font = new Font("Segoe UI", 13f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fontBold = new Font("Segoe UI Semibold", 13f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fontHead = new Font("Segoe UI Semibold", 11.5f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            _sf = new StringFormat(StringFormat.GenericTypographic)
            {
                Alignment = StringAlignment.Near,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip
            };

            float s = _s;
            float padX = 6 * s, padY = 6 * s;
            float itemH = 32 * s, headH = 28 * s, sepH = 11 * s;
            bool anyLead = false, anyTrail = false;
            foreach (var it in _items)
            {
                if (it.Glyph != null || it.Icon != null) anyLead = true;
                if (it.IsChecked || it.SubmenuBuilder != null) anyTrail = true;
            }
            float leadW = anyLead ? 28 * s : 0f;
            float trailW = anyTrail ? 26 * s : 0f;

            float textMax = 0f;
            using (var bmp = new Bitmap(1, 1))
            using (var mg = Graphics.FromImage(bmp))
            {
                mg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                foreach (var it in _items)
                {
                    if (it.IsSeparator) continue;
                    Font f = it.IsHeader ? _fontHead : (it.IsBold ? _fontBold : _font);
                    float w = mg.MeasureString(it.Text, f, 4000, _sf).Width;
                    if (w > textMax) textMax = w;
                }
            }

            float bodyW = padX * 2 + 10 * s + leadW + textMax + 14 * s + trailW;
            bodyW = Math.Max(210 * s, Math.Min(440 * s, bodyW));
            _bodyW = (int)Math.Ceiling(bodyW);

            _pad = (int)Math.Ceiling(18 * s);
            _itemRects.Clear();
            float y = padY;
            foreach (var it in _items)
            {
                float h = it.IsSeparator ? sepH : (it.IsHeader ? headH : itemH);
                _itemRects.Add(new RectangleF(_pad + padX, _pad + y, _bodyW - padX * 2, h));
                y += h;
            }
            _bodyH = (int)Math.Ceiling(y + padY);
            if (_bodyH < 24) _bodyH = 24;
            _surfW = _bodyW + _pad * 2;
            _surfH = _bodyH + _pad * 2;
        }

        private void CreateSurface()
        {
            IntPtr screenDc = NativeWin32.GetDC(IntPtr.Zero);
            _hdc = NativeWin32.CreateCompatibleDC(screenDc);
            var bmi = new NativeWin32.BITMAPINFO();
            bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(NativeWin32.BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = _surfW;
            bmi.bmiHeader.biHeight = -_surfH;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = 0;
            _hbmp = NativeWin32.CreateDIBSection(_hdc, ref bmi, 0, out _bits, IntPtr.Zero, 0);
            _oldObj = NativeWin32.SelectObject(_hdc, _hbmp);
            NativeWin32.ReleaseDC(IntPtr.Zero, screenDc);
            _wrap = new Bitmap(_surfW, _surfH, _surfW * 4, PixelFormat.Format32bppPArgb, _bits);
            _g = Graphics.FromImage(_wrap);
            _g.SmoothingMode = SmoothingMode.AntiAlias;
            _g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            _g.TextContrast = 0;
            _g.PixelOffsetMode = PixelOffsetMode.Default;
            _g.CompositingQuality = CompositingQuality.HighQuality;
        }

        private void PlaceAndShow(int bodyX, int bodyY, IWin32Window owner)
        {
            CreateSurface();
            SetBounds(bodyX - _pad, bodyY - _pad, _surfW, _surfH);
            Render();
            IntPtr h = Handle;
            _yOff = -6f * _s;
            _alpha = 0;
            Present();
            StartAnim(true);
            if (owner != null) Show(owner); else Show();
        }

        // ------------------------------------------------------------------ animation
        private void StartAnim(bool opening)
        {
            _animOpening = opening;
            _animDurMs = opening ? 150f : 100f;
            if (_anim == null)
            {
                _anim = new System.Windows.Forms.Timer { Interval = 10 };
                _anim.Tick += OnAnimTick;
            }
            _animWatch.Restart();
            _anim.Start();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            float t = Math.Max(0f, Math.Min(1f, (float)(_animWatch.Elapsed.TotalMilliseconds / _animDurMs)));
            float inv = 1f - t;
            float eased = 1f - inv * inv * inv;
            if (_animOpening)
            {
                _alpha = (int)Math.Round(255f * eased);
                _yOff = -6f * _s * (1f - eased);
            }
            else
            {
                _alpha = (int)Math.Round(255f * (1f - t));
                _yOff = -3f * _s * t;
            }
            Present();
            if (t >= 1f)
            {
                _anim.Stop();
                if (!_animOpening) { try { Close(); } catch { } }
            }
        }

        private void Present()
        {
            if (!IsHandleCreated || _hdc == IntPtr.Zero) return;
            var size = new NativeWin32.SIZE(_surfW, _surfH);
            var ptSrc = new NativeWin32.POINT(0, 0);
            var ptDst = new NativeWin32.POINT(Left, Top + (int)Math.Round(_yOff));
            var blend = new NativeWin32.BLENDFUNCTION
            {
                BlendOp = NativeWin32.AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = (byte)Math.Max(0, Math.Min(255, _alpha)),
                AlphaFormat = NativeWin32.AC_SRC_ALPHA
            };
            NativeWin32.UpdateLayeredWindow(Handle, IntPtr.Zero, ref ptDst, ref size, _hdc, ref ptSrc, 0, ref blend, NativeWin32.ULW_ALPHA);
        }

        public void RequestClose()
        {
            if (_closing || IsDisposed) return;
            _closing = true;
            if (_childMenu != null) { var c = _childMenu; _childMenu = null; c.RequestClose(); }
            if (!IsHandleCreated || !Visible) { try { Close(); } catch { } return; }
            StartAnim(false);
        }

        private void RootClose()
        {
            IslandContextMenuForm r = this;
            while (r._parentMenu != null) r = r._parentMenu;
            r.RequestClose();
        }

        // ------------------------------------------------------------------ input
        private int HitIndex(Point p)
        {
            for (int i = 0; i < _itemRects.Count; i++)
            {
                var it = _items[i];
                if (!it.IsSeparator && !it.IsHeader && _itemRects[i].Contains(p)) return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_closing) return;
            int next = HitIndex(e.Location);
            if (next == _hoverIdx) return;
            _hoverIdx = next;
            if (next >= 0 && _items[next].SubmenuBuilder != null) OpenSubmenuFor(next);
            else if (_childMenu != null) { var c = _childMenu; _childMenu = null; c.RequestClose(); }
            Render();
            Present();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_closing) return;
            if (_hoverIdx != -1 && _childMenu == null) { _hoverIdx = -1; Render(); Present(); }
        }

        private void OpenSubmenuFor(int idx)
        {
            if (_childMenu != null) { var old = _childMenu; _childMenu = null; old.RequestClose(); }
            var sub = new IslandContextMenuForm();
            sub._isSub = true;
            _items[idx].SubmenuBuilder(sub);
            sub.FormClosed += (s, e) =>
            {
                if (ReferenceEquals(_childMenu, sub)) _childMenu = null;
                try { sub.Dispose(); } catch { }
            };
            _childMenu = sub;
            var bodyScreen = new Rectangle(Left + _pad, Top + _pad, _bodyW, _bodyH);
            int itemTop = Top + (int)Math.Round(_itemRects[idx].Y);
            sub.ShowAsSubmenu(this, bodyScreen, itemTop);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_closing || e.Button != MouseButtons.Left) return;
            int i = HitIndex(e.Location);
            if (i < 0) return;
            var it = _items[i];
            if (it.SubmenuBuilder != null)
            {
                if (_childMenu == null) OpenSubmenuFor(i);
                return;
            }
            Action cb = it.OnClick;
            RootClose();
            if (cb != null) cb();
        }

        // ------------------------------------------------------------------ rendering
        private static GraphicsPath RR(RectangleF r, float rad)
        {
            float d = Math.Min(rad * 2f, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            if (d <= 1f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private void Render()
        {
            if (_g == null || _bits == IntPtr.Zero) return;
            NativeWin32.ZeroMemory(_bits, new IntPtr((long)_surfW * _surfH * 4L));
            Graphics g = _g;
            float s = _s;
            var body = new RectangleF(_pad, _pad, _bodyW, _bodyH);
            float R = 14f * s;

            // soft layered drop shadow (no blur effect, just stacked translucent shapes)
            for (int i = 0; i < 6; i++)
            {
                float grow = i * 2.0f * s;
                var sr = new RectangleF(body.X - grow, body.Y - grow * 0.55f + 5f * s, body.Width + grow * 2f, body.Height + grow * 1.3f);
                using (GraphicsPath sp = RR(sr, R + grow))
                using (var sb = new SolidBrush(Color.FromArgb(13, 0, 0, 0)))
                    g.FillPath(sb, sp);
            }

            var bodyPathRc = new RectangleF(body.X + 0.5f, body.Y + 0.5f, body.Width - 1f, body.Height - 1f);
            using (GraphicsPath bp = RR(bodyPathRc, R))
            {
                using (var gb = new LinearGradientBrush(body, Color.FromArgb(252, 30, 33, 46), Color.FromArgb(252, 17, 19, 28), 90f))
                    g.FillPath(gb, bp);
                using (var bd = new Pen(Color.FromArgb(54, 255, 255, 255), 1f))
                    g.DrawPath(bd, bp);
            }
            var inner = new RectangleF(body.X + 1.5f, body.Y + 1.5f, body.Width - 3f, body.Height - 3f);
            using (GraphicsPath ip = RR(inner, R - 1f))
            using (var ipen = new Pen(Color.FromArgb(12, 255, 255, 255), 1f))
                g.DrawPath(ipen, ip);

            var prevInterp = g.InterpolationMode;
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                RectangleF r = _itemRects[i];
                if (it.IsSeparator)
                {
                    float sy = (float)Math.Round(r.Y + r.Height * 0.5f) + 0.5f;
                    using (var sep = new Pen(Color.FromArgb(40, 255, 255, 255), 1f))
                        g.DrawLine(sep, r.X + 8f * s, sy, r.Right - 8f * s, sy);
                    continue;
                }
                if (it.IsHeader)
                {
                    using (var hb = new SolidBrush(Color.FromArgb(255, 168, 176, 196)))
                        g.DrawString(it.Text, _fontHead, hb, new RectangleF((float)Math.Round(r.X + 10f * s), r.Y, r.Width - 16f * s, r.Height), _sf);
                    continue;
                }

                bool hov = (i == _hoverIdx) && !_closing;
                if (hov)
                {
                    Color hc = it.IsDestructive ? Color.FromArgb(64, 255, 69, 58) : Color.FromArgb(40, 255, 255, 255);
                    using (GraphicsPath hp = RR(r, 9f * s))
                    using (var hbr = new SolidBrush(hc))
                        g.FillPath(hbr, hp);
                }

                Color txt = it.IsDestructive ? (hov ? Color.FromArgb(255, 255, 132, 124) : Color.FromArgb(255, 255, 105, 97))
                                             : (hov ? Color.White : Color.FromArgb(255, 238, 241, 248));
                Color ico = it.IsDestructive ? txt : (hov ? Color.White : Color.FromArgb(255, 196, 204, 220));

                bool anyLeadHere = false;
                foreach (var o in _items) { if (o.Glyph != null || o.Icon != null) { anyLeadHere = true; break; } }
                float leadW = anyLeadHere ? 28f * s : 0f;
                float textX = r.X + 10f * s + leadW;
                float cy = r.Y + r.Height * 0.5f;
                if (anyLeadHere)
                {
                    var ir = new RectangleF((float)Math.Round(r.X + 10f * s), (float)Math.Round(cy - 8f * s), (float)Math.Round(16f * s), (float)Math.Round(16f * s));
                    if (it.Icon != null)
                    {
                        try
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.DrawImage(it.Icon, ir);
                            g.InterpolationMode = prevInterp;
                        }
                        catch { }
                    }
                    else if (it.Glyph != null)
                    {
                        DrawGlyph(g, it.Glyph, ir, ico);
                    }
                }

                float trailW = 0f;
                if (it.SubmenuBuilder != null || it.IsChecked) trailW = 26f * s;
                Font f = it.IsBold ? _fontBold : _font;
                using (var tb = new SolidBrush(txt))
                    g.DrawString(it.Text, f, tb, new RectangleF((float)Math.Round(textX), r.Y, Math.Max(10f, r.Right - textX - trailW - 6f * s), r.Height), _sf);

                if (it.SubmenuBuilder != null)
                {
                    var cr = new RectangleF((float)Math.Round(r.Right - 22f * s), (float)Math.Round(cy - 8f * s), (float)Math.Round(16f * s), (float)Math.Round(16f * s));
                    DrawGlyph(g, "chevron", cr, ico);
                }
                else if (it.IsChecked)
                {
                    var cr = new RectangleF((float)Math.Round(r.Right - 22f * s), (float)Math.Round(cy - 8f * s), (float)Math.Round(16f * s), (float)Math.Round(16f * s));
                    DrawGlyph(g, "check", cr, Color.FromArgb(255, 52, 211, 238));
                }
            }
        }

        private void DrawGlyph(Graphics g, string kind, RectangleF r, Color col)
        {
            float u = r.Width / 16f;
            float cx = r.X + r.Width * 0.5f, cy = r.Y + r.Height * 0.5f;
            using (var pen = new Pen(col, Math.Max(1.2f, 1.5f * u)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var br = new SolidBrush(col))
            {
                switch (kind)
                {
                    case "play":
                        g.FillPolygon(br, new PointF[] { new PointF(cx - 3f * u, cy - 5.2f * u), new PointF(cx + 5.2f * u, cy), new PointF(cx - 3f * u, cy + 5.2f * u) });
                        break;
                    case "pause":
                        g.FillRectangle(br, cx - 4f * u, cy - 5f * u, 3f * u, 10f * u);
                        g.FillRectangle(br, cx + 1f * u, cy - 5f * u, 3f * u, 10f * u);
                        break;
                    case "star":
                        {
                            var pts = new PointF[10];
                            for (int i = 0; i < 10; i++)
                            {
                                double a = -Math.PI / 2.0 + i * Math.PI / 5.0;
                                float rad = (i % 2 == 0) ? 7f * u : 3f * u;
                                pts[i] = new PointF(cx + (float)Math.Cos(a) * rad, cy + 0.5f * u + (float)Math.Sin(a) * rad);
                            }
                            g.FillPolygon(br, pts);
                        }
                        break;
                    case "gear":
                        g.DrawEllipse(pen, cx - 3.6f * u, cy - 3.6f * u, 7.2f * u, 7.2f * u);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4.0;
                            g.DrawLine(pen, cx + (float)Math.Cos(a) * 5.2f * u, cy + (float)Math.Sin(a) * 5.2f * u, cx + (float)Math.Cos(a) * 7f * u, cy + (float)Math.Sin(a) * 7f * u);
                        }
                        break;
                    case "open":
                        g.DrawLines(pen, new PointF[] { new PointF(cx + 0.5f * u, cy - 5.5f * u), new PointF(cx - 4.5f * u, cy - 5.5f * u), new PointF(cx - 5.5f * u, cy - 4.5f * u), new PointF(cx - 5.5f * u, cy + 4.5f * u), new PointF(cx - 4.5f * u, cy + 5.5f * u), new PointF(cx + 4.5f * u, cy + 5.5f * u), new PointF(cx + 5.5f * u, cy + 4.5f * u), new PointF(cx + 5.5f * u, cy - 0.5f * u) });
                        g.DrawLine(pen, cx - 1f * u, cy + 1f * u, cx + 6f * u, cy - 6f * u);
                        g.DrawLine(pen, cx + 2f * u, cy - 6f * u, cx + 6f * u, cy - 6f * u);
                        g.DrawLine(pen, cx + 6f * u, cy - 6f * u, cx + 6f * u, cy - 2f * u);
                        break;
                    case "left":
                        g.DrawLine(pen, cx + 5.5f * u, cy, cx - 5.5f * u, cy);
                        g.DrawLines(pen, new PointF[] { new PointF(cx - 1.5f * u, cy - 4f * u), new PointF(cx - 5.5f * u, cy), new PointF(cx - 1.5f * u, cy + 4f * u) });
                        break;
                    case "right":
                        g.DrawLine(pen, cx - 5.5f * u, cy, cx + 5.5f * u, cy);
                        g.DrawLines(pen, new PointF[] { new PointF(cx + 1.5f * u, cy - 4f * u), new PointF(cx + 5.5f * u, cy), new PointF(cx + 1.5f * u, cy + 4f * u) });
                        break;
                    case "trash":
                        g.DrawLine(pen, cx - 6f * u, cy - 4f * u, cx + 6f * u, cy - 4f * u);
                        g.DrawLine(pen, cx - 2f * u, cy - 6.5f * u, cx + 2f * u, cy - 6.5f * u);
                        g.DrawLines(pen, new PointF[] { new PointF(cx - 4.5f * u, cy - 2f * u), new PointF(cx - 3.8f * u, cy + 6f * u), new PointF(cx + 3.8f * u, cy + 6f * u), new PointF(cx + 4.5f * u, cy - 2f * u) });
                        break;
                    case "note":
                        g.FillEllipse(br, cx - 5.5f * u, cy + 1.5f * u, 5f * u, 4f * u);
                        g.DrawLine(pen, cx - 0.8f * u, cy + 3f * u, cx - 0.8f * u, cy - 6f * u);
                        g.DrawLine(pen, cx - 0.8f * u, cy - 6f * u, cx + 5f * u, cy - 4.2f * u);
                        break;
                    case "web":
                        g.DrawEllipse(pen, cx - 6f * u, cy - 6f * u, 12f * u, 12f * u);
                        g.DrawEllipse(pen, cx - 2.6f * u, cy - 6f * u, 5.2f * u, 12f * u);
                        g.DrawLine(pen, cx - 6f * u, cy, cx + 6f * u, cy);
                        break;
                    case "power":
                        g.DrawArc(pen, cx - 5f * u, cy - 4.5f * u, 10f * u, 10f * u, -55f, 290f);
                        g.DrawLine(pen, cx, cy - 7f * u, cx, cy - 1f * u);
                        break;
                    case "refresh":
                        g.DrawArc(pen, cx - 5f * u, cy - 5f * u, 10f * u, 10f * u, 30f, 280f);
                        g.FillPolygon(br, new PointF[] { new PointF(cx + 3.2f * u, cy - 7f * u), new PointF(cx + 3.2f * u, cy - 1.8f * u), new PointF(cx + 7.4f * u, cy - 4.4f * u) });
                        break;
                    case "center":
                        g.DrawEllipse(pen, cx - 4f * u, cy - 4f * u, 8f * u, 8f * u);
                        g.DrawLine(pen, cx, cy - 7.5f * u, cx, cy - 5f * u);
                        g.DrawLine(pen, cx, cy + 5f * u, cx, cy + 7.5f * u);
                        g.DrawLine(pen, cx - 7.5f * u, cy, cx - 5f * u, cy);
                        g.DrawLine(pen, cx + 5f * u, cy, cx + 7.5f * u, cy);
                        break;
                    case "plus":
                        g.DrawLine(pen, cx - 5.5f * u, cy, cx + 5.5f * u, cy);
                        g.DrawLine(pen, cx, cy - 5.5f * u, cx, cy + 5.5f * u);
                        break;
                    case "chevron":
                        g.DrawLines(pen, new PointF[] { new PointF(cx - 2f * u, cy - 4.5f * u), new PointF(cx + 2.5f * u, cy), new PointF(cx - 2f * u, cy + 4.5f * u) });
                        break;
                    case "check":
                        g.DrawLines(pen, new PointF[] { new PointF(cx - 5f * u, cy + 0.5f * u), new PointF(cx - 1.8f * u, cy + 3.8f * u), new PointF(cx + 5f * u, cy - 3.8f * u) });
                        break;
                }
            }
        }

        // ------------------------------------------------------------------ cleanup
        private void DisposeFonts()
        {
            try { if (_font != null) _font.Dispose(); } catch { }
            try { if (_fontBold != null) _fontBold.Dispose(); } catch { }
            try { if (_fontHead != null) _fontHead.Dispose(); } catch { }
            try { if (_sf != null) _sf.Dispose(); } catch { }
            _font = null; _fontBold = null; _fontHead = null; _sf = null;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { if (_anim != null) { _anim.Stop(); _anim.Dispose(); _anim = null; } } catch { }
            if (_childMenu != null) { var c = _childMenu; _childMenu = null; try { c.Close(); } catch { } }
            try { if (_g != null) { _g.Dispose(); _g = null; } } catch { }
            try { if (_wrap != null) { _wrap.Dispose(); _wrap = null; } } catch { }
            try
            {
                if (_hdc != IntPtr.Zero && _oldObj != IntPtr.Zero) NativeWin32.SelectObject(_hdc, _oldObj);
                if (_hbmp != IntPtr.Zero) { NativeWin32.DeleteObject(_hbmp); _hbmp = IntPtr.Zero; }
                if (_hdc != IntPtr.Zero) { NativeWin32.DeleteDC(_hdc); _hdc = IntPtr.Zero; }
            }
            catch { }
            DisposeFonts();
            base.OnFormClosed(e);
        }
    }

    public enum IslandMode { Idle, LiveActivity, Expanded }

    public sealed class DynamicIslandOverlayForm : Form
    {
        private const int CanvasW = 1280;
        private const int CanvasH = 720;

        private IslandConfigData _config;
        private readonly CoreAudioBridge _audio;
        private readonly CustomBackgroundEngine _bgEngine = new CustomBackgroundEngine();
        private readonly Dictionary<string, Bitmap> _iconCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _dropzoneFiles = new List<string>();

        private IntPtr _dibHdc = IntPtr.Zero;
        private IntPtr _dibHbitmap = IntPtr.Zero;
        private IntPtr _dibOldObj = IntPtr.Zero;
        private IntPtr _dibBits = IntPtr.Zero;
        private Bitmap _dibWrappedBmp = null;
        private Graphics _dibGraphics = null;

        private int _cachedFontScalePct = -1;
        private uint _cachedWindowDpi = 96;
        private Font _fontCompact, _fontTitle, _fontSub, _fontSmall, _fontMono, _fontMonoCompact;
        private PointF _clientCursorPt = new PointF(-999, -999);
        private bool _isMousePressed = false;
        private readonly AutoResetEvent _bgWakeEvent = new AutoResetEvent(false);
        private NativeWin32.WinEventDelegate _winEventProc;
        private IntPtr _winEventHook = IntPtr.Zero;
        private volatile bool _isSystemSuspended = false;
        private readonly StringFormat _sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        private readonly StringFormat _sfLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        private readonly StringFormat _sfRight = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };

        private IslandMode _mode = IslandMode.Idle;
        private const int ExpandedPageCount = 2;
        private int _expandedPage = 0; // 0 = Main Dashboard, 1 = Screenshot Vault & Download Watchdog
        private readonly MicroTelemetryService _microTelemetry = new MicroTelemetryService();
        private readonly ScreenshotVaultManager _screenshotVault = new ScreenshotVaultManager();
        private readonly DownloadWatchdogService _watchdog = new DownloadWatchdogService();
        private readonly UpdateManager _updater = new UpdateManager();
        private int _lastGameRenderTick = 0;
        private bool _gameRenderPending = false;
        private int _fsLastTrueTick = 0;
        private int _lastTopmostAssertTick = 0;
        private volatile bool _pendingUpdatePopup = false;
        private UpdateDialogForm _updateDialog = null;
        private System.Windows.Forms.Timer _relayoutTimer = null;
        private string _lastLikeSyncSig = "";
        private int _lastLikeSyncTick = 0;
        private int _likeActionGeneration = 0;
        private int _initialLikeSyncAttempts = 0;
        private int _lastRecoveryTriggerTick = 0;
        private string _pendingPassiveUnlikeKey = "";
        private int _pendingPassiveUnlikeFirstTick = 0;
        private string _trackLikePendingKey = "";
        private int _trackLikePendingUntilTick = 0;
        private string _lastLoggedCacheFallbackKey = "";
        private string _lastConfirmedTrackKey = "";
        private int _lastMinimizeEndResyncTick = 0;
        private int _lastForegroundResyncTick = 0;
        private readonly object _likeCacheLock = new object();
        private readonly Dictionary<string, bool> _sessionLikedByTrack = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        private bool _ghostModeActive = false;
        private bool _ghostUnlockedByUser = false;
        private float _ghostOpacityFactor = 1.0f;
        private float _ghostLiftOffsetY = 0.0f;
        private long _centerHoverStartTick = 0;
        private float _fullscreenAutoHideFactor = 1.0f;
        private float _fullscreenLiftOffsetY = 0.0f;
        private float _downloadWavePhase = 0.0f;
        private readonly long _startupTick = Environment.TickCount;
        private long _lastAutoUpdateCheckTick = 0;
        private bool _initialUpdateCheckDone = false;

        private RectangleF _rcPageLeftArrow, _rcPageRightArrow;
        private RectangleF _rcExpandedVaultBtn, _rcExpandedWatchdogBtn;
        private RectangleF _rcVaultDeleteSelectedBtn, _rcVaultClearAllBtn;
        private RectangleF _rcWatchdogToggleBtn, _rcWatchdogActionBtn, _rcWatchdogCancelCountdownBtn;
        private RectangleF _rcUpdateApplyBtn, _rcUpdateLaterBtn;
        private readonly List<KeyValuePair<RectangleF, VaultCaptureItem>> _vaultThumbRects = new List<KeyValuePair<RectangleF, VaultCaptureItem>>();
        private readonly List<KeyValuePair<RectangleF, VaultCaptureItem>> _vaultCheckRects = new List<KeyValuePair<RectangleF, VaultCaptureItem>>();
        private VaultCaptureItem _pendingDragVaultItem = null;
        private Point _vaultDragStartPt;

        private readonly uint _ourProcessId = ResolveCurrentProcessIdFast();
        private static uint ResolveCurrentProcessIdFast()
        {
            try { using (var p = Process.GetCurrentProcess()) return (uint)p.Id; } catch { return 0; }
        }
        private int _ownDialogOrMenuDepth = 0;
        private int _lastZOrderCheckTick = 0;
        private bool _wasSuppressedTopMost = false;
        private int _cachedMonWorkW = CanvasW - 24;
        private int _cachedMonWorkH = CanvasH - 28;
        private Screen _cachedActiveScreen = null;
        private int _lastDragRenderTick = 0;
        private volatile bool _optimisticPlayValue = false;
        private volatile int _optimisticPlayStateUntilTick = 0;
        private readonly object _iconLock = new object();
        private readonly HashSet<string> _iconPending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int _prevDirtyTop = 0;
        private int _prevDirtyBottom = CanvasH;
        private int _prevDirtyLeft = 0;
        private int _prevDirtyRight = CanvasW;
        private bool _highResTimerActive = false;
        private int _monitorFrameMs = 14;
        private readonly Stopwatch _frameDtWatch = Stopwatch.StartNew();
        private long _lastFrameTicks = 0;
        private float _expandedPageFade = 1.0f;
        private string _lastRenderedNeonTel = "";
        private int _lastExpandedHoverZone = -2;
        private string _lastDockTooltipDrawText = "";

        private static float Damp(float current, float target, float lambda, float dt)
        {
            return current + (target - current) * (1f - (float)Math.Exp(-lambda * dt));
        }

        private void SetHighResTimerActive(bool active)
        {
            if (_highResTimerActive == active) return;
            _highResTimerActive = active;
            try
            {
                if (active) NativeWin32.timeBeginPeriod(1);
                else NativeWin32.timeEndPeriod(1);
            }
            catch { }
        }

        private int ComputeExpandedHoverZone(PointF pt)
        {
            if (_expandedPage == 0)
            {
                if (_rcPlayBtn.Contains(pt)) return 1;
                if (_rcPrevBtn.Contains(pt)) return 2;
                if (_rcNextBtn.Contains(pt)) return 3;
                if (_rcLikeBtn.Contains(pt)) return 4;
                if (_rcOpenPlayerBtn.Contains(pt)) return 5;
                if (_rcPlayerBadge.Contains(pt)) return 6;
                if (_rcMuteBtn.Contains(pt)) return 7;
                if (_rcMusicMuteBtn.Contains(pt)) return 8;
                if (_rcPomoBtn.Contains(pt)) return 9;
                if (_rcSettingsBtn.Contains(pt)) return 10;
                if (_rcExpandedVaultBtn.Contains(pt)) return 11;
                if (_rcExpandedWatchdogBtn.Contains(pt)) return 12;
                if (_rcAddAppBtn.Contains(pt)) return 13;
                if (_rcDockScrollPrevBtn.Contains(pt)) return 14;
                if (_rcDockScrollNextBtn.Contains(pt)) return 15;
                if (_rcPageLeftArrow.Contains(pt)) return 16;
                if (_rcPageRightArrow.Contains(pt)) return 17;
                if (_rcDropzone.Contains(pt)) return 18;
                if (_rcProgressBar.Contains(pt)) return 19;
                if (_rcVolSlider.Contains(pt)) return 20;
                if (_rcMusicVolSlider.Contains(pt)) return 21;
                for (int i = 0; i < _dockRects.Count; i++)
                {
                    if (_dockRects[i].Key.Contains(pt)) return 100 + i;
                }
                return 0;
            }
            else
            {
                if (_rcPageLeftArrow.Contains(pt)) return 16;
                if (_rcPageRightArrow.Contains(pt)) return 17;
                if (_rcVaultDeleteSelectedBtn.Contains(pt)) return 30;
                if (_rcVaultClearAllBtn.Contains(pt)) return 31;
                if (_rcWatchdogToggleBtn.Contains(pt)) return 32;
                if (_rcWatchdogActionBtn.Contains(pt)) return 33;
                if (_rcWatchdogCancelCountdownBtn.Contains(pt)) return 34;
                if (_rcUpdateApplyBtn.Contains(pt)) return 35;
                if (_rcUpdateLaterBtn.Contains(pt)) return 36;
                return 0;
            }
        }
        private Bitmap _cachedCapsuleBmp = null;
        private string _cachedCapsuleKey = "";
        private RectangleF _cachedCapsuleBlitRc = RectangleF.Empty;
        private readonly List<VaultCaptureItem> _reusableVaultList = new List<VaultCaptureItem>(28);
        private ImageAttributes _thumbWrapAttrs = null;
        [ThreadStatic] private static SolidBrush _tsShadowBr;
        [ThreadStatic] private static SolidBrush _tsFgBr;
        [ThreadStatic] private static SolidBrush _tsTempBr1;
        [ThreadStatic] private static SolidBrush _tsTempBr2;
        private PointF[] _compactWavePts1 = new PointF[16];
        private PointF[] _compactWavePts2 = new PointF[16];
        private PointF[] _expWavePts1 = new PointF[52];
        private PointF[] _expWavePts2 = new PointF[52];
        private volatile bool _isVideoPlayingActive = false;
        private volatile bool _hiddenByVideo = false;
        private int _pressedDockIndex = -1;
        private PinnedAppItem _pressedDockItem = null;
        private Point _dockMouseDownPt;
        private float _dockGrabOffsetX = 17f;
        private float _dockDragCurrentX = 0f;
        private float _dockRowStartX = 0f;
        private int _dockVisibleCount = 0;
        private bool _isDraggingDockApp = false;
        private bool _dockSettleAnimating = false;
        private readonly Dictionary<string, float> _dockVisualX = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        private bool _clickThroughActive = false;
        private bool _isHovered = false;
        private volatile bool _hiddenByFullscreen = false;
        private volatile bool _isFullscreenAppActive = false;

        private float _curW, _curH, _curProg = 0f;
        private float _startW, _startH, _startProg = 0f;
        private float _targetW, _targetH, _targetProg = 0f;
        private readonly Stopwatch _animWatch = new Stopwatch();
        private int _animDurationMs = 330;
        private bool _animExpanding = true;
        private bool _isAnimating = false;

        private bool _lctrlHeld = false;
        private bool _isResizingWithLCtrl = false;
        private Point _resizeDragStartPt;
        private int _resizeStartW, _resizeStartH;
        private int _resizeHorizontalSign = 1;

        private readonly System.Windows.Forms.Timer _frameTimer;
        private readonly System.Windows.Forms.Timer _collapseTimer;
        private readonly System.Windows.Forms.Timer _pomoTimer;
        private Thread _bgWorkerThread;
        private volatile bool _disposing = false;
        private volatile bool _bgStateDirty = false;
        private volatile bool _forceImmediatePoll = false;
        private volatile string _pendingLiveActivityBanner = null;
        private long _lastExpandedProgressRedrawTick = 0;

        private readonly float[] _eqBars = new float[12] { 0.10f, 0.10f, 0.10f, 0.10f, 0.10f, 0.10f, 0.10f, 0.10f, 0.10f, 0.10f, 0.10f, 0.10f };
        private readonly float[] _expEqBars = new float[48];
        private float _eqPhase = 0f;
        private Color _smoothCoverEq1 = Color.FromArgb(34, 211, 238);
        private Color _smoothCoverEq2 = Color.FromArgb(236, 72, 153);
        private Color _smoothCoverEq3 = Color.FromArgb(168, 85, 247);
        private float _layoutScale = 1.0f;
        private int _dockScrollOffset = 0;
        private float _dockStepPx = 40f;
        private RectangleF _rcDockRowArea = RectangleF.Empty;
        private RectangleF _rcDockScrollPrevBtn = RectangleF.Empty;
        private RectangleF _rcDockScrollNextBtn = RectangleF.Empty;
        private string _hoveredDockTooltipText = "";
        private RectangleF _hoveredDockTooltipAnchor = RectangleF.Empty;
        private float _dockTooltipAlpha = 0f;

        private readonly object _stateLock = new object();
        private string _clockStr = DateTime.Now.ToString("HH:mm");
        private int _batteryPct = 100;
        private bool _batteryCharging = false;
        private bool _hasBattery = false;

        private List<MediaSessionSnapshot> _allPlayers = new List<MediaSessionSnapshot>();
        private MediaSessionSnapshot _currentMedia = new MediaSessionSnapshot();
        private int _currentPlayerIdx = 0;
        private string _lastTrackSignature = "";
        private string _liveBannerText = "";

        private int _cpuUsage = 6;
        private int _ramUsage = 42;
        private string _netSpeedText = "↓ 0 KB/s ↑ 0 KB/s";

        private bool _pomoRunning = false;
        private int _pomoRemainingSec = 0;

        private RectangleF _rcSongClickZone;
        private RectangleF _rcPlayerBadge;
        private RectangleF _rcOpenPlayerBtn;
        private float _cachedMasterVolFullLblW = 70f;
        private float _cachedMasterVolShortLblW = 42f;
        private RectangleF _rcLikeBtn, _rcPrevBtn, _rcPlayBtn, _rcNextBtn, _rcProgressBar;
        private RectangleF _rcMuteBtn, _rcVolSlider, _rcVolPctLabel, _rcMusicMuteBtn, _rcMusicVolSlider, _rcMusicVolPctLabel, _rcPomoBtn, _rcSettingsBtn;
        private RectangleF _rcPcVolCard, _rcMusicVolCard;
        private readonly List<KeyValuePair<RectangleF, PinnedAppItem>> _dockRects = new List<KeyValuePair<RectangleF, PinnedAppItem>>();
        private RectangleF _rcAddAppBtn;
        private RectangleF _rcDropzone;
        private bool _draggingVolume = false;
        private bool _draggingMusicVolume = false;
        private bool _draggingSeek = false;

        private int _displayVolume = -1;    // Instant display value during drag, -1 = use _audio.LastVolume
        private int _displayMusicVolume = -1;
        private int _pendingVolumeSetMs = 0; // Last tick when volume was queued to WASAPI
        private TextBox _volInputBox = null;
        private bool _volInputIsMusic = false;
        private bool _volInputCommitting = false;

        public DynamicIslandOverlayForm()
        {
            _config = ConfigManager.Load();
            _audio = new CoreAudioBridge();
            _bgEngine.EnsureLoaded(_config.custom_bg_path);
            EnsureCachedFonts();
            InitPersistentDibSurface();

            GetEffectiveIdleBounds(out _curW, out _curH);
            _targetW = _curW;
            _targetH = _curH;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            ShowInTaskbar = false;
            AllowDrop = true;
            Size = new Size(CanvasW, CanvasH);

            _collapseTimer = new System.Windows.Forms.Timer { Interval = _config.collapse_delay_ms };
            _collapseTimer.Tick += (s, e) =>
            {
                if (_lctrlHeld || _isResizingWithLCtrl || _isDraggingDockApp || Volatile.Read(ref _ownDialogOrMenuDepth) > 0) return;
                _collapseTimer.Stop();
                if (!_isHovered) CollapseToIdle();
            };

            _frameTimer = new System.Windows.Forms.Timer { Interval = 15 };
            _frameTimer.Tick += OnFrameTick;
            _frameTimer.Start();

            _pomoTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _pomoTimer.Tick += OnPomodoroSecond;

            PositionOnMonitor(_config.monitor_index);
            PrewarmPinnedAppIconsAsync();

            _bgWorkerThread = new Thread(BackgroundPollingLoop)
            {
                IsBackground = true,
                Name = "DynamicIslandBgWorker"
            };
            _bgWorkerThread.Start();
        }

        private void InitPersistentDibSurface()
        {
            IntPtr screenDc = NativeWin32.GetDC(IntPtr.Zero);
            _dibHdc = NativeWin32.CreateCompatibleDC(screenDc);

            var bmi = new NativeWin32.BITMAPINFO();
            bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(NativeWin32.BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = CanvasW;
            bmi.bmiHeader.biHeight = -CanvasH;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = 0;

            _dibHbitmap = NativeWin32.CreateDIBSection(_dibHdc, ref bmi, 0, out _dibBits, IntPtr.Zero, 0);
            _dibOldObj = NativeWin32.SelectObject(_dibHdc, _dibHbitmap);
            NativeWin32.ReleaseDC(IntPtr.Zero, screenDc);

            _dibWrappedBmp = new Bitmap(CanvasW, CanvasH, CanvasW * 4, PixelFormat.Format32bppPArgb, _dibBits);
            _dibGraphics = Graphics.FromImage(_dibWrappedBmp);
            _dibGraphics.SmoothingMode = SmoothingMode.AntiAlias;
            _dibGraphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            _dibGraphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            _dibGraphics.CompositingQuality = CompositingQuality.HighSpeed;
            _dibGraphics.TextContrast = 0;
            _dibGraphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        private void GetEffectiveIdleBounds(out float effW, out float effH)
        {
            float s = Math.Max(0.80f, Math.Min(1.55f, _layoutScale));
            float minW = Math.Max(160f, 236f * Math.Min(1.28f, s));
            float minH = Math.Max(26f, (float)Math.Ceiling(33f * s));
            effW = Math.Max(_config.idle_width, minW);
            effH = Math.Max(_config.idle_height, minH);
            effW = Math.Min(CanvasW - 32f, effW);
            effH = Math.Min(92f, effH);
        }

        private void GetEffectiveExpandedBounds(out float effW, out float effH)
        {
            float s = Math.Max(0.80f, Math.Min(1.55f, _layoutScale));
            bool hasRow4 = _config.show_dropzone || _config.show_telemetry;
            float minW = (float)Math.Ceiling(450f * Math.Max(0.92f, Math.Min(1.42f, s)));
            float minH = (float)Math.Ceiling((hasRow4 ? 206f : 176f) * Math.Max(0.92f, Math.Min(1.44f, s)));

            int monW = Math.Min(CanvasW - 24, _cachedMonWorkW);
            int monH = Math.Min(CanvasH - 28, _cachedMonWorkH);

            effW = Math.Min(monW, Math.Max(_config.expanded_width, minW));
            effH = Math.Min(monH, Math.Max(_config.expanded_height, minH));
        }

        private void EnsureCachedFonts()
        {
            int scalePct = Math.Max(75, Math.Min(160, _config.ui_scale_percent));
            uint dpi = 96;
            try { if (IsHandleCreated) { uint wDpi = NativeWin32.GetDpiForWindow(Handle); if (wDpi >= 72 && wDpi <= 384) dpi = wDpi; } } catch { }

            if (scalePct == _cachedFontScalePct && dpi == _cachedWindowDpi && _fontCompact != null && _fontMono != null) return;
            _cachedFontScalePct = scalePct;
            _cachedWindowDpi = dpi;

            // Normalized pixel typography: honors both user UI scale (80..150%) and Windows DPI (100..200%) without overflowing fixed pixel buttons
            float userScale = scalePct / 100f;
            float dpiBoost = 1.0f + Math.Max(0f, (dpi / 96f) - 1.0f) * 0.45f;
            _layoutScale = Math.Max(0.80f, Math.Min(1.58f, userScale * dpiBoost));

            if (_fontCompact != null) _fontCompact.Dispose();
            if (_fontTitle != null) _fontTitle.Dispose();
            if (_fontSub != null) _fontSub.Dispose();
            if (_fontSmall != null) _fontSmall.Dispose();
            if (_fontMono != null) _fontMono.Dispose();
            if (_fontMonoCompact != null) _fontMonoCompact.Dispose();

            _fontCompact = new Font("Segoe UI Semibold", 12.6f * _layoutScale, FontStyle.Regular, GraphicsUnit.Pixel);
            _fontTitle = new Font("Segoe UI Semibold", 13.5f * _layoutScale, FontStyle.Regular, GraphicsUnit.Pixel);
            _fontSub = new Font("Segoe UI", 11.3f * _layoutScale, FontStyle.Regular, GraphicsUnit.Pixel);
            _fontSmall = new Font("Segoe UI Semibold", 10.5f * _layoutScale, FontStyle.Regular, GraphicsUnit.Pixel);
            _fontMono = new Font("Consolas", 11.0f * _layoutScale, FontStyle.Bold, GraphicsUnit.Pixel);
            _fontMonoCompact = new Font("Consolas", 12.8f * _layoutScale, FontStyle.Bold, GraphicsUnit.Pixel);

            try
            {
                using (var tmpBmp = new Bitmap(16, 16))
                using (var mg = Graphics.FromImage(tmpBmp))
                {
                    _cachedMasterVolFullLblW = (float)Math.Ceiling(mg.MeasureString("Общий звук", _fontSmall, 300, _sfLeft).Width) + 2f;
                    _cachedMasterVolShortLblW = (float)Math.Ceiling(mg.MeasureString("Общий", _fontSmall, 200, _sfLeft).Width) + 2f;
                }
            }
            catch
            {
                _cachedMasterVolFullLblW = 70f * _layoutScale;
                _cachedMasterVolShortLblW = 42f * _layoutScale;
            }
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            if (_disposing || !IsHandleCreated) return;
            try { BeginInvoke((MethodInvoker)delegate { ScheduleDisplayRelayout(); }); }
            catch { }
        }

        // Games switch display modes in bursts (WM_DISPLAYCHANGE storm): coalesce into ONE relayout after 450ms of silence
        private void ScheduleDisplayRelayout()
        {
            if (_disposing || !IsHandleCreated) return;
            if (_relayoutTimer == null)
            {
                _relayoutTimer = new System.Windows.Forms.Timer { Interval = 450 };
                _relayoutTimer.Tick += delegate
                {
                    _relayoutTimer.Stop();
                    try
                    {
                        EnsureCachedFonts();
                        PositionOnMonitor(_config.monitor_index);
                        IntPtr relayoutHwnd = Handle;
                        ThreadPool.QueueUserWorkItem(_ => { EvaluateForegroundVideoAndGameFast(relayoutHwnd); });
                        TriggerPostGameOrVisibilityRecovery("DisplayChange");
                        AssertIslandTopMostSafe(true, false);
                        WakeRenderLoop();
                        RenderLayeredFrame();
                    }
                    catch { }
                };
            }
            _relayoutTimer.Stop();
            _relayoutTimer.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _disposing = true;
            SetHighResTimerActive(false);
            Program.CleanupTrayIconSafe();
            try { _bgWakeEvent.Set(); } catch { }
            try { _frameTimer.Stop(); _collapseTimer.Stop(); _pomoTimer.Stop(); } catch { }
            try { SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; } catch { }
            try { if (_winEventHook != IntPtr.Zero) { NativeWin32.UnhookWinEvent(_winEventHook); _winEventHook = IntPtr.Zero; } } catch { }
            try { if (IsHandleCreated) NativeWin32.RemoveClipboardFormatListener(Handle); } catch { }
            try { if (IsHandleCreated) NativeWin32.UnregisterHotKey(Handle, NativeWin32.HOTKEY_ID_ISLAND); } catch { }
            try { _screenshotVault.Dispose(); } catch { }
            try { _audio.Dispose(); } catch { }
            try { _bgEngine.Dispose(); } catch { }
            try { MultiPlayerMediaController.DisposeCoverCaches(); } catch { }
            try { if (_cachedCapsuleBmp != null) { _cachedCapsuleBmp.Dispose(); _cachedCapsuleBmp = null; } } catch { }
            try { if (_thumbWrapAttrs != null) { _thumbWrapAttrs.Dispose(); _thumbWrapAttrs = null; } } catch { }
            try { _sfCenter.Dispose(); _sfLeft.Dispose(); _sfRight.Dispose(); } catch { }
            try { if (Icon != null) { Icon oldIco = Icon; Icon = null; oldIco.Dispose(); } } catch { }
            try { if (_relayoutTimer != null) { _relayoutTimer.Stop(); _relayoutTimer.Dispose(); _relayoutTimer = null; } } catch { }
            try { if (_volInputBox != null && _volInputBox.Font != null) _volInputBox.Font.Dispose(); } catch { }
            lock (_iconLock)
            {
                foreach (var kv in _iconCache)
                {
                    if (kv.Value != null) { try { kv.Value.Dispose(); } catch { } }
                }
                _iconCache.Clear();
            }
            try
            {
                if (_dibGraphics != null) { _dibGraphics.Dispose(); _dibGraphics = null; }
                if (_dibWrappedBmp != null) { _dibWrappedBmp.Dispose(); _dibWrappedBmp = null; }
                if (_dibHdc != IntPtr.Zero && _dibOldObj != IntPtr.Zero) NativeWin32.SelectObject(_dibHdc, _dibOldObj);
                if (_dibHbitmap != IntPtr.Zero) { NativeWin32.DeleteObject(_dibHbitmap); _dibHbitmap = IntPtr.Zero; }
                if (_dibHdc != IntPtr.Zero) { NativeWin32.DeleteDC(_dibHdc); _dibHdc = IntPtr.Zero; }
            }
            catch { }
            base.OnFormClosing(e);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeWin32.WS_EX_LAYERED | NativeWin32.WS_EX_TOOLWINDOW | NativeWin32.WS_EX_TOPMOST | NativeWin32.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        // The overlay must NEVER take focus (games, Alt+Tab, startup over a fullscreen app)
        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            EnsureCachedFonts();
            if (!_isAnimating && _mode == IslandMode.Idle)
            {
                GetEffectiveIdleBounds(out _curW, out _curH);
                _targetW = _curW;
                _targetH = _curH;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            PlayerFavoriteEngine.IslandOverlayHwnd = Handle;
            try { NativeWin32.AddClipboardFormatListener(Handle); } catch { }
            try { NativeWin32.RegisterHotKey(Handle, NativeWin32.HOTKEY_ID_ISLAND, NativeWin32.MOD_ALT, NativeWin32.VK_SPACE); } catch { }

            _screenshotVault.OnScreenshotCaptured += timeStr =>
            {
                _pendingLiveActivityBanner = "📸 Скриншот сохранён в хранилище (" + timeStr + ")";
                _bgStateDirty = true;
            };
            _updater.OnStateChanged += () => { _bgStateDirty = true; WakeRenderLoop(); };
            _updater.UpdateAvailableDetected += () => { _pendingUpdatePopup = true; WakeRenderLoop(); };
            _updater.RestartRequested += () =>
            {
                try { BeginInvoke((MethodInvoker)delegate { Application.Exit(); }); }
                catch { Application.Exit(); }
            };
            _audio.OnAudioEndpointChanged += () => { _bgStateDirty = true; _bgWakeEvent.Set(); WakeRenderLoop(); };
            MultiPlayerMediaController.OnSmtcSessionOrMediaChanged += () => { _forceImmediatePoll = true; _bgStateDirty = true; _bgWakeEvent.Set(); WakeRenderLoop(); };
            MultiPlayerMediaController.OnAsyncCoverArtReady += () =>
            {
                lock (_stateLock)
                {
                    MultiPlayerMediaController.TryApplyCachedCover(_currentMedia);
                    if (_allPlayers != null)
                    {
                        for (int i = 0; i < _allPlayers.Count; i++)
                            MultiPlayerMediaController.TryApplyCachedCover(_allPlayers[i]);
                    }
                }
                _forceImmediatePoll = true;
                _bgStateDirty = true;
                _bgWakeEvent.Set();
                WakeRenderLoop();
                if (IsHandleCreated && !_disposing)
                {
                    try { BeginInvoke((MethodInvoker)delegate { RenderLayeredFrame(); }); } catch { }
                }
            };
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.SessionEnding += (s, args) =>
            {
                try { _screenshotVault.Dispose(); } catch { }
            };

            _winEventProc = (hHook, evType, hwnd, idObj, idChild, thread, time) =>
            {
                if (_disposing || idObj != 0) return;
                if (evType != NativeWin32.EVENT_SYSTEM_FOREGROUND &&
                    evType != NativeWin32.EVENT_SYSTEM_MINIMIZESTART &&
                    evType != NativeWin32.EVENT_SYSTEM_MINIMIZEEND)
                    return;

                _bgWakeEvent.Set();
                WakeRenderLoop();
                if (!_disposing && IsHandleCreated)
                {
                    IntPtr islandHwnd = Handle;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        try
                        {
                            EvaluateForegroundVideoAndGameFast(islandHwnd);
                            Thread.Sleep(95);
                            if (!_disposing && IsHandleCreated)
                            {
                                EvaluateForegroundVideoAndGameFast(islandHwnd);
                                try { BeginInvoke((MethodInvoker)delegate { AssertIslandTopMostSafe(false, false); WakeRenderLoop(); }); } catch { }
                            }
                            Thread.Sleep(225);
                            if (!_disposing && IsHandleCreated)
                            {
                                EvaluateForegroundVideoAndGameFast(islandHwnd);
                            }
                        }
                        catch { }
                    });
                    if (evType == NativeWin32.EVENT_SYSTEM_FOREGROUND || evType == NativeWin32.EVENT_SYSTEM_MINIMIZEEND)
                    {
                        if (hwnd != Handle) AssertIslandTopMostSafe(false, true);
                    }
                    if (evType == NativeWin32.EVENT_SYSTEM_MINIMIZEEND && !_hiddenByFullscreen)
                    {
                        int nowMin = Environment.TickCount;
                        if (unchecked(nowMin - _lastMinimizeEndResyncTick) >= 500)
                        {
                            _lastMinimizeEndResyncTick = nowMin;
                            int resyncGen = Volatile.Read(ref _likeActionGeneration);
                            ThreadPool.QueueUserWorkItem(__ =>
                            {
                                Thread.Sleep(240);
                                if (_disposing || _hiddenByFullscreen || Volatile.Read(ref _likeActionGeneration) != resyncGen) return;
                                MediaSessionSnapshot snapNow;
                                lock (_stateLock) { snapNow = _currentMedia; }
                                if (snapNow != null && !string.IsNullOrEmpty(PlayerFavoriteEngine.BuildTrackKey(snapNow)))
                                {
                                    PlayerFavoriteEngine.RequestSyncStateAsync(snapNow, resyncGen, ApplySyncedFavoriteResult, true, false);
                                }
                            });
                        }
                    }
                    else if (evType == NativeWin32.EVENT_SYSTEM_FOREGROUND && !_hiddenByFullscreen && hwnd != Handle)
                    {
                        int nowFg = Environment.TickCount;
                        if (unchecked(nowFg - _lastForegroundResyncTick) >= 1200)
                        {
                            _lastForegroundResyncTick = nowFg;
                            int fgGen = Volatile.Read(ref _likeActionGeneration);
                            ThreadPool.QueueUserWorkItem(__ =>
                            {
                                Thread.Sleep(220);
                                if (_disposing || _hiddenByFullscreen || Volatile.Read(ref _likeActionGeneration) != fgGen) return;
                                MediaSessionSnapshot snapNow;
                                lock (_stateLock) { snapNow = _currentMedia; }
                                if (snapNow != null && !string.IsNullOrEmpty(PlayerFavoriteEngine.BuildTrackKey(snapNow)))
                                {
                                    PlayerFavoriteEngine.RequestSyncStateAsync(snapNow, fgGen, ApplySyncedFavoriteResult, false, false);
                                }
                            });
                        }
                    }
                }
            };
            try
            {
                _winEventHook = NativeWin32.SetWinEventHook(
                    NativeWin32.EVENT_SYSTEM_FOREGROUND,
                    NativeWin32.EVENT_SYSTEM_MINIMIZEEND,
                    IntPtr.Zero,
                    _winEventProc,
                    0,
                    0,
                    NativeWin32.WINEVENT_OUTOFCONTEXT | NativeWin32.WINEVENT_SKIPOWNPROCESS);
            }
            catch { }

            RenderLayeredFrame();
            ExpandIsland();
            _collapseTimer.Interval = 2400;
            _collapseTimer.Start();
        }

        protected override void WndProc(ref Message m)
        {
            if (NativeWin32.WM_DI_SHUTDOWN != 0 && (uint)m.Msg == NativeWin32.WM_DI_SHUTDOWN)
            {
                m.Result = new IntPtr(1);
                Program.CleanupTrayIconSafe();
                try { Close(); } catch { }
                try { Application.Exit(); } catch { }
                return;
            }
            if (NativeWin32.WM_DI_TRIGGER_PLAY != 0 && (uint)m.Msg == NativeWin32.WM_DI_TRIGGER_PLAY)
            {
                m.Result = new IntPtr(0x504C);
                ExpandIsland();
                ExecutePlayButtonAction(new Point(Left + CanvasW / 2, Top + 60));
                return;
            }
            if (NativeWin32.WM_DI_ACTIVATE != 0 && (uint)m.Msg == NativeWin32.WM_DI_ACTIVATE)
            {
                m.Result = new IntPtr(0x4449);
                _ghostModeActive = false;
                _ghostUnlockedByUser = true;
                _ghostOpacityFactor = 1.0f;
                _ghostLiftOffsetY = 0.0f;
                _hiddenByFullscreen = false;
                _hiddenByVideo = false;
                _fullscreenAutoHideFactor = 1.0f;
                _fullscreenLiftOffsetY = 0.0f;
                ExpandIsland();
                AssertIslandTopMostSafe(true, false);
                _collapseTimer.Interval = 3200;
                _collapseTimer.Start();
                RenderLayeredFrame();
                return;
            }
            if (m.Msg == NativeWin32.WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)NativeWin32.MA_NOACTIVATE;
                return;
            }
            if (m.Msg == NativeWin32.WM_WINDOWPOSCHANGING && m.LParam != IntPtr.Zero)
            {
                try
                {
                    var wp = (NativeWin32.WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(NativeWin32.WINDOWPOS));
                    wp.flags |= NativeWin32.SWP_NOACTIVATE;
                    if (!ShouldSuppressTopMostAssertion() && (wp.flags & NativeWin32.SWP_NOZORDER) == 0)
                    {
                                                        }
                    Marshal.StructureToPtr(wp, m.LParam, false);
                }
                catch { }
            }
            if (m.Msg == NativeWin32.WM_CLIPBOARDUPDATE)
            {
                if (_config.enable_screenshot_vault)
                {
                    if (_screenshotVault.TryCaptureFromClipboard())
                    {
                        _bgStateDirty = true;
                        WakeRenderLoop();
                        if (_mode == IslandMode.Expanded) RenderLayeredFrame();
                    }
                }
            }
            else if (m.Msg == NativeWin32.WM_HOTKEY && m.WParam.ToInt32() == NativeWin32.HOTKEY_ID_ISLAND)
            {
                // Conscious activation via Global Hotkey (Alt + Space): exit Ghost Mode and toggle island
                _ghostModeActive = false;
                _ghostUnlockedByUser = true;
                _ghostOpacityFactor = 1.0f;
                _ghostLiftOffsetY = 0.0f;
                if (_mode == IslandMode.Expanded)
                {
                    _isHovered = false;
                    CollapseToIdle();
                }
                else
                {
                    ExpandIsland();
                }
                RenderLayeredFrame();
                return;
            }
            else if (m.Msg == NativeWin32.WM_POWERBROADCAST)
            {
                int pbt = m.WParam.ToInt32();
                if (pbt == NativeWin32.PBT_APMSUSPEND)
                {
                    _isSystemSuspended = true;
                    _frameTimer.Stop();
                }
                else if (pbt == NativeWin32.PBT_APMRESUMEAUTOMATIC || pbt == NativeWin32.PBT_APMRESUMESUSPEND)
                {
                    _isSystemSuspended = false;
                    _audio.InitializeEndpoint();
                    PositionOnMonitor(_config.monitor_index);
                    TriggerPostGameOrVisibilityRecovery("PowerResume");
                    _bgWakeEvent.Set();
                    WakeRenderLoop();
                    RenderLayeredFrame();
                }
            }
            else if (m.Msg == NativeWin32.WM_DISPLAYCHANGE || m.Msg == NativeWin32.WM_DPICHANGED)
            {
                ScheduleDisplayRelayout();
            }
            base.WndProc(ref m);
        }

        private bool ShouldSuppressTopMostAssertion()
        {
            if (_disposing || _isSystemSuspended || !IsHandleCreated) return true;
            if (Volatile.Read(ref _ownDialogOrMenuDepth) > 0) return true;
            if (_updateDialog != null && !_updateDialog.IsDisposed && _updateDialog.Visible) return true;
            if (NativeWin32.IsAltTabHeld() || SystemSensors.IsTransientShellForeground()) return true;
            if (_hiddenByFullscreen || _hiddenByVideo) return true;
            if (_config.hide_on_video_playback && _isVideoPlayingActive && !_ghostUnlockedByUser) return true;
            if (_isFullscreenAppActive)
            {
                // Respect fullscreen game exceptions: never pop above game in Auto-Hide or Click-Only modes
                if (_config.hide_in_fullscreen || _config.fullscreen_mode == "Авто-скрытие" || _config.fullscreen_mode == "Только по клику")
                    return true;
            }
            return false;
        }

        private bool IsIslandBelowAnyExternalWindow()
        {
            if (!IsHandleCreated) return false;
            try
            {
                IntPtr cur = NativeWin32.GetWindow(Handle, NativeWin32.GW_HWNDPREV);
                int steps = 0;
                while (cur != IntPtr.Zero && steps < 45)
                {
                    steps++;
                    if (NativeWin32.IsWindowVisible(cur) && !NativeWin32.IsIconic(cur))
                    {
                        uint pid;
                        NativeWin32.GetWindowThreadProcessId(cur, out pid);
                        if (pid != 0 && pid != _ourProcessId)
                        {
                            NativeWin32.RECT r;
                            if (NativeWin32.GetWindowRect(cur, out r) && (r.Right - r.Left) > 4 && (r.Bottom - r.Top) > 4)
                                return true;
                        }
                    }
                    cur = NativeWin32.GetWindow(cur, NativeWin32.GW_HWNDPREV);
                }
            }
            catch { }
            return false;
        }

        private void AssertIslandTopMostSafe(bool force, bool asyncCrossThread = false)
        {
            if (ShouldSuppressTopMostAssertion()) return;
            if (!force && !IsIslandBelowAnyExternalWindow()) return;

            uint flags = NativeWin32.SWP_NOMOVE | NativeWin32.SWP_NOSIZE | NativeWin32.SWP_NOACTIVATE | NativeWin32.SWP_NOOWNERZORDER;
            if (asyncCrossThread) flags |= NativeWin32.SWP_ASYNCWINDOWPOS;

            NativeWin32.SetWindowPos(Handle, NativeWin32.HWND_TOPMOST, 0, 0, 0, 0, flags);
        }

        public void PositionOnMonitor(int monitorIdx)
        {
            Screen[] screens = Screen.AllScreens;
            if (screens.Length == 0) return;
            int idx = Math.Max(0, Math.Min(monitorIdx, screens.Length - 1));
            _config.monitor_index = idx;
            _cachedActiveScreen = screens[idx];
            int monHz = NativeWin32.GetMonitorRefreshRateHz(screens[idx].DeviceName);
            _monitorFrameMs = Math.Max(4, Math.Min(16, (int)Math.Floor(1000.0 / Math.Max(60, monHz))));
            _cachedMonWorkW = Math.Max(320, screens[idx].WorkingArea.Width - 16);
            _cachedMonWorkH = Math.Max(180, screens[idx].WorkingArea.Height - 24);
            Rectangle bounds = screens[idx].Bounds;
            int x = bounds.X + (bounds.Width - CanvasW) / 2 + _config.horizontal_offset;
            int y = bounds.Y - 14;
            Location = new Point(x, y);
        }

        private bool IsNeonTelemetryGameModeActive()
        {
            return _isFullscreenAppActive &&
                   _mode == IslandMode.Idle &&
                   !_isAnimating &&
                   (_config.fullscreen_mode == "Неоновая телеметрия" && !_config.hide_in_fullscreen);
        }

        private RectangleF CurrentPillRect()
        {
            float w = _curW;
            float h = _curH;
            float baseTop = Math.Max(0, _config.top_margin);
            if (IsNeonTelemetryGameModeActive())
            {
                w = Math.Max(368f, _curW);
                h = 24f;
                baseTop = Math.Min(baseTop, 4f);
            }
            float x = (CanvasW - w) / 2f;
            float y = 14f + baseTop + _ghostLiftOffsetY + _fullscreenLiftOffsetY;
            return new RectangleF(x, y, w, h);
        }

        private void SetWin32ClickThrough(bool passthrough)
        {
            if (_clickThroughActive == passthrough || !IsHandleCreated) return;
            _clickThroughActive = passthrough;
            long ex = NativeWin32.GetWindowLongPtr(Handle, NativeWin32.GWL_EXSTYLE).ToInt64();
            if (passthrough) ex |= NativeWin32.WS_EX_TRANSPARENT;
            else ex &= ~((long)NativeWin32.WS_EX_TRANSPARENT);
            NativeWin32.SetWindowLongPtr(Handle, NativeWin32.GWL_EXSTYLE, new IntPtr(ex));
        }

        private void StartSpringTransition(float targetW, float targetH, float targetProg, int durationMs, bool expanding)
        {
            _startW = _curW;
            _startH = _curH;
            _startProg = _curProg;
            _targetW = targetW;
            _targetH = targetH;
            _targetProg = targetProg;
            _animDurationMs = Math.Max(90, durationMs);
            _animExpanding = expanding;
            _animWatch.Restart();
            _isAnimating = true;
            WakeRenderLoop();
        }

        private float EvaluateDampedSpring(float t, bool expanding)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            // Under-damped spring on expand (fast launch + natural micro-settle), near-critically damped on collapse (no bounce)
            float zeta = expanding
                ? Math.Max(0.52f, Math.Min(0.94f, 1.30f - (_config.spring_overshoot_pct / 190f)))
                : 0.94f;
            float omega0 = expanding ? 11.4f : 10.4f;
            float omegaD = omega0 * (float)Math.Sqrt(Math.Max(0.01f, 1.0f - zeta * zeta));
            float env = (float)Math.Exp(-zeta * omega0 * t);
            return 1.0f - env * ((float)Math.Cos(omegaD * t) + (zeta * omega0 / omegaD) * (float)Math.Sin(omegaD * t));
        }

        private void WakeRenderLoop()
        {
            if (_disposing || _isSystemSuspended) return;
            if (InvokeRequired)
            {
                try { BeginInvoke((MethodInvoker)delegate { WakeRenderLoop(); }); } catch { }
                return;
            }
            if (_frameTimer != null)
            {
                SetHighResTimerActive(true);
                if (_frameTimer.Interval != _monitorFrameMs) _frameTimer.Interval = _monitorFrameMs;
                if (!_frameTimer.Enabled) _frameTimer.Start();
            }
        }

        public void ExpandIsland()
        {
            _collapseTimer.Stop();
            _liveBannerText = "";
            if (_expandedPage == 0 && !_hiddenByFullscreen && unchecked(Environment.TickCount - _lastLikeSyncTick) > 500)
            {
                MediaSessionSnapshot snapNow;
                lock (_stateLock) { snapNow = _currentMedia; }
                if (snapNow != null && !string.IsNullOrEmpty(PlayerFavoriteEngine.BuildTrackKey(snapNow)))
                {
                    _lastLikeSyncTick = Environment.TickCount;
                    PlayerFavoriteEngine.RequestSyncStateAsync(snapNow, Volatile.Read(ref _likeActionGeneration), ApplySyncedFavoriteResult, true, false);
                }
            }
            float ew, eh;
            GetEffectiveExpandedBounds(out ew, out eh);
            if (_mode == IslandMode.Expanded && !_isAnimating && Math.Abs(_curW - ew) < 1f && Math.Abs(_curH - eh) < 1f) return;
            _mode = IslandMode.Expanded;
            StartSpringTransition(ew, eh, 1.0f, _config.anim_duration_ms, true);
        }

        public void CollapseToIdle()
        {
            if (_isHovered || _lctrlHeld || _isResizingWithLCtrl || _isDraggingDockApp || Volatile.Read(ref _ownDialogOrMenuDepth) > 0) return;
            _liveBannerText = "";
            _mode = IslandMode.Idle;
            float iw, ih;
            GetEffectiveIdleBounds(out iw, out ih);
            StartSpringTransition(iw, ih, 0.0f, Math.Max(130, (int)(_config.anim_duration_ms * 0.80f)), false);
        }

        private void TriggerPostGameOrVisibilityRecovery(string reason)
        {
            if (_disposing) return;
            int now = Environment.TickCount;
            if (_lastRecoveryTriggerTick != 0 && unchecked(now - _lastRecoveryTriggerTick) < 350)
                return;
            _lastRecoveryTriggerTick = now;

            MultiPlayerMediaController.ForceRefreshAllSessionsAfterResume(reason);
            PlayerFavoriteEngine.ResetPassiveLogDedupe();
            if (reason == "DisplayChange" || reason == "PowerResume")
                PlayerFavoriteEngine.RequestUiaClientReset(reason);
            int recGen = Interlocked.Increment(ref _likeActionGeneration);
            PlayerFavoriteEngine.NotifyLatestGeneration(recGen);
            _lastLikeSyncTick = 0;
            _forceImmediatePoll = true;
            _bgStateDirty = true;
            _bgWakeEvent.Set();
            WakeRenderLoop();

            // Guaranteed follow-up resync waves at +400ms and +1200ms after game exit / display mode switch
            ThreadPool.QueueUserWorkItem(_ =>
            {
                int[] delays = new int[] { 400, 800 }; // cumulative ~400ms and ~1200ms
                for (int i = 0; i < delays.Length && !_disposing; i++)
                {
                    Thread.Sleep(delays[i]);
                    if (_disposing || _hiddenByFullscreen) return;
                    try
                    {
                        MediaSessionSnapshot active;
                        int activeIdx;
                        var players = MultiPlayerMediaController.QueryAllPlayers(_config.prefer_music_players, out active, out activeIdx);
                        if (active != null && active.NativeSession != null)
                        {
                            MultiPlayerMediaController.AttachOrQueueCoverArtAsync(active, true, i == 0);
                            lock (_stateLock)
                            {
                                _allPlayers = players;
                                _currentMedia = active;
                                _currentPlayerIdx = activeIdx;
                            }
                            string tk = PlayerFavoriteEngine.BuildTrackKey(active);
                            if (!string.IsNullOrEmpty(tk))
                            {
                                PlayerFavoriteEngine.RequestSyncStateAsync(active, Volatile.Read(ref _likeActionGeneration), ApplySyncedFavoriteResult, true, false);
                            }
                            _forceImmediatePoll = true;
                            _bgStateDirty = true;
                            _bgWakeEvent.Set();
                            WakeRenderLoop();
                        }
                    }
                    catch { }
                }
            });
        }

        private void EvaluateForegroundVideoAndGameFast(IntPtr islandHwnd)
        {
            if (_disposing || _isSystemSuspended || islandHwnd == IntPtr.Zero) return;
            try
            {
                Screen monScr = _cachedActiveScreen ?? Screen.PrimaryScreen;

                bool defNonGame;
                bool fsRaw = SystemSensors.IsForegroundFullscreenGame(islandHwnd, monScr, out defNonGame);
                if (fsRaw)
                {
                    _fsLastTrueTick = Environment.TickCount;
                    if (!_isFullscreenAppActive) { _isFullscreenAppActive = true; _bgStateDirty = true; WakeRenderLoop(); }
                }
                else if (_isFullscreenAppActive && defNonGame && !NativeWin32.IsAltTabHeld() && !SystemSensors.IsTransientShellForeground())
                {
                    _isFullscreenAppActive = false;
                    _hiddenByFullscreen = false;
                    TriggerPostGameOrVisibilityRecovery("ExitFullscreenFast");
                    _bgStateDirty = true;
                    WakeRenderLoop();
                }

                bool vidNow = _config.hide_on_video_playback && SystemSensors.IsUniversalVideoPlaying(islandHwnd, monScr, _audio);
                if (vidNow != _isVideoPlayingActive)
                {
                    _isVideoPlayingActive = vidNow;
                    if (!vidNow)
                    {
                        _ghostUnlockedByUser = false;
                        _hiddenByVideo = false;
                        TriggerPostGameOrVisibilityRecovery("ExitVideo");
                    }
                    _bgStateDirty = true;
                    WakeRenderLoop();
                }
            }
            catch { }
        }

        public void TriggerLiveActivity(string bannerText, int holdMs = 1850)
        {
            if (!_config.enable_live_activities || _mode == IslandMode.Expanded) return;
            bool hiddenForVideoOrGame =
                (_config.hide_on_video_playback && _isVideoPlayingActive && !_ghostUnlockedByUser) ||
                _hiddenByVideo || _hiddenByFullscreen ||
                (_isFullscreenAppActive && (_config.hide_in_fullscreen || _config.fullscreen_mode == "Авто-скрытие"));
            if (hiddenForVideoOrGame) return;
            _liveBannerText = bannerText;
            _mode = IslandMode.LiveActivity;
            float actW = Math.Max(340f, _config.idle_width + 100f);
            float actH = Math.Max(46f, _config.idle_height + 10f);
            StartSpringTransition(actW, actH, 0.0f, 320, true);
            _collapseTimer.Interval = holdMs;
            _collapseTimer.Stop();
            _collapseTimer.Start();
        }        private void OnFrameTick(object sender, EventArgs e)
        {
            if (_pendingLiveActivityBanner != null)
            {
                string banner = _pendingLiveActivityBanner;
                _pendingLiveActivityBanner = null;
                TriggerLiveActivity(banner);
            }

            bool lctrlNow = _config.enable_lctrl_resize && NativeWin32.IsLCtrlPressed();
            bool lctrlChanged = (lctrlNow != _lctrlHeld);
            _lctrlHeld = lctrlNow;
            if (!_lctrlHeld && _isResizingWithLCtrl)
            {
                _isResizingWithLCtrl = false;
                ConfigManager.Save(_config);
            }

            if (_isSystemSuspended) return;

            long nowFrameTicks = _frameDtWatch.ElapsedTicks;
            float dt = _lastFrameTicks > 0
                ? Math.Max(0.001f, Math.Min(0.05f, (float)(nowFrameTicks - _lastFrameTicks) / Stopwatch.Frequency))
                : 0.016f;
            _lastFrameTicks = nowFrameTicks;

            Point localPt = PointToClient(Cursor.Position);
            bool cursorMovedInside = false;
            if (Math.Abs(localPt.X - _clientCursorPt.X) > 0.5f || Math.Abs(localPt.Y - _clientCursorPt.Y) > 0.5f)
            {
                _clientCursorPt = new PointF(localPt.X, localPt.Y);
                if (_mode == IslandMode.Expanded)
                {
                    if (_draggingVolume || _draggingMusicVolume || _draggingSeek || _isDraggingDockApp || _isResizingWithLCtrl)
                    {
                        cursorMovedInside = true;
                    }
                    else
                    {
                        int hz = ComputeExpandedHoverZone(_clientCursorPt);
                        if (hz != _lastExpandedHoverZone)
                        {
                            _lastExpandedHoverZone = hz;
                            cursorMovedInside = true;
                        }
                    }
                }
            }
            RectangleF pill = CurrentPillRect();
            RectangleF hitBox = RectangleF.Inflate(pill, _lctrlHeld ? 14f : 4f, _lctrlHeld ? 14f : 4f);
            bool needsRedraw = lctrlChanged || _bgStateDirty || cursorMovedInside;
            // GAME THROTTLE: while a fullscreen game runs and the island is idle, repaint <= 4 Hz (keeps DWM Independent Flip + FPS intact)
            bool gameThrottle = _isFullscreenAppActive && _mode == IslandMode.Idle && !_isAnimating && !_isHovered &&
                                !_isResizingWithLCtrl && !_lctrlHeld;

            // MODULE 1 & VIDEO HIDE: Smooth Fullscreen / Video Playback Auto-Hide fade & upward slide
            bool wantAutoHideFs = _isFullscreenAppActive &&
                                  (_config.fullscreen_mode == "Авто-скрытие" || _config.hide_in_fullscreen);
            bool wantAutoHideVideo = _config.hide_on_video_playback && _isVideoPlayingActive &&
                                     !_ghostUnlockedByUser;
            if (wantAutoHideVideo && _mode == IslandMode.Expanded && !_isHovered && !_isDraggingDockApp && Volatile.Read(ref _ownDialogOrMenuDepth) == 0)
            {
                CollapseToIdle();
            }
            bool wantAutoHideAny = wantAutoHideFs || wantAutoHideVideo;
            float targetFsAlpha = wantAutoHideAny ? 0.0f : 1.0f;
            float targetFsLift = wantAutoHideAny ? -42.0f : 0.0f;
            if (Math.Abs(_fullscreenAutoHideFactor - targetFsAlpha) > 0.008f || Math.Abs(_fullscreenLiftOffsetY - targetFsLift) > 0.2f)
            {
                _fullscreenAutoHideFactor = Damp(_fullscreenAutoHideFactor, targetFsAlpha, 15f, dt);
                _fullscreenLiftOffsetY = Damp(_fullscreenLiftOffsetY, targetFsLift, 15f, dt);
                needsRedraw = true;
            }
            else
            {
                _fullscreenAutoHideFactor = targetFsAlpha;
                _fullscreenLiftOffsetY = targetFsLift;
            }
            bool fullyHiddenFade = (_fullscreenAutoHideFactor < 0.03f);
            _hiddenByFullscreen = wantAutoHideFs && fullyHiddenFade;
            _hiddenByVideo = wantAutoHideVideo && fullyHiddenFade;

            // STRICT Z-ORDER GUARD: Event-driven via _winEventProc; reconcile periodically every 1.6s instead of every 14ms frame!
            int nowZTick = Environment.TickCount;
            if (unchecked(nowZTick - _lastZOrderCheckTick) >= 1600 || (wantAutoHideAny != _wasSuppressedTopMost))
            {
                bool nowSuppressedZ = ShouldSuppressTopMostAssertion();
                if (_wasSuppressedTopMost && !nowSuppressedZ)
                {
                    _lastZOrderCheckTick = nowZTick;
                    AssertIslandTopMostSafe(true, false);
                }
                else if (!nowSuppressedZ)
                {
                    _lastZOrderCheckTick = nowZTick;
                    AssertIslandTopMostSafe(false, false);
                }
                _wasSuppressedTopMost = nowSuppressedZ;
            }

            // MODULE 3: Ghost Mode & Smart Cursor Reaction (35px proximity buffer, 20% opacity, -5px lift, click-through until 500ms center dwell / Alt+Space / LCtrl/LAlt)
            if (_config.enable_ghost_mode && _mode != IslandMode.Expanded && !_lctrlHeld && !_isResizingWithLCtrl && !wantAutoHideAny)
            {
                RectangleF basePill = new RectangleF((CanvasW - pill.Width) / 2f, Math.Max(0, _config.top_margin), pill.Width, pill.Height);
                RectangleF proxZone = RectangleF.Inflate(basePill, 35f, 35f);
                RectangleF centerCore = RectangleF.Inflate(basePill, -basePill.Width * 0.16f, 0f);

                if (proxZone.Contains(localPt.X, localPt.Y))
                {
                    if (NativeWin32.IsModifierHeldForGhostExit() && !_isFullscreenAppActive)
                    {
                        _ghostUnlockedByUser = true;
                        _ghostModeActive = false;
                        _centerHoverStartTick = 0;
                        ExpandIsland();
                    }
                    else if (!_ghostUnlockedByUser)
                    {
                        if (centerCore.Contains(localPt.X, localPt.Y))
                        {
                            if (_centerHoverStartTick == 0)
                                _centerHoverStartTick = Environment.TickCount;
                            else if ((Environment.TickCount - _centerHoverStartTick) >= 500)
                            {
                                _ghostUnlockedByUser = true;
                                _ghostModeActive = false;
                                _centerHoverStartTick = 0;
                                if (!_isFullscreenAppActive) ExpandIsland();
                            }
                            else
                            {
                                _ghostModeActive = true;
                            }
                        }
                        else
                        {
                            _centerHoverStartTick = 0;
                            _ghostModeActive = true;
                        }
                    }
                }
                else
                {
                    _ghostModeActive = false;
                    _ghostUnlockedByUser = false;
                    _centerHoverStartTick = 0;
                }
            }
            else
            {
                _ghostModeActive = false;
                _centerHoverStartTick = 0;
            }

            float targetGhostOpacity = _ghostModeActive ? 0.20f : 1.0f;
            float targetGhostLift = _ghostModeActive ? -5.0f : 0.0f;
            if (Math.Abs(_ghostOpacityFactor - targetGhostOpacity) > 0.008f || Math.Abs(_ghostLiftOffsetY - targetGhostLift) > 0.15f)
            {
                _ghostOpacityFactor = Damp(_ghostOpacityFactor, targetGhostOpacity, 18f, dt);
                _ghostLiftOffsetY = Damp(_ghostLiftOffsetY, targetGhostLift, 18f, dt);
                needsRedraw = true;
            }
            else
            {
                _ghostOpacityFactor = targetGhostOpacity;
                _ghostLiftOffsetY = targetGhostLift;
            }

            bool inside = !fullyHiddenFade && !wantAutoHideAny && !_ghostModeActive && hitBox.Contains(localPt.X, localPt.Y);

            SetWin32ClickThrough((!inside || _ghostModeActive || wantAutoHideAny) && !_isResizingWithLCtrl);

            if (inside && !_isHovered)
            {
                _isHovered = true;
                _collapseTimer.Stop();
                if (_config.expand_on_hover && !_isFullscreenAppActive && !_lctrlHeld)
                    ExpandIsland();
            }
            else if (!inside && _isHovered && !_isResizingWithLCtrl)
            {
                _isHovered = false;
                _draggingVolume = false;
                _draggingSeek = false;
                _ghostUnlockedByUser = false;
                if (!_lctrlHeld)
                {
                    _collapseTimer.Interval = Math.Max(100, _config.enable_ghost_mode ? 300 : _config.collapse_delay_ms);
                    _collapseTimer.Start();
                }
            }

            // MODULE 5: Download Watchdog Border Wave (only animate when visible & downloading/counting down)
            if (!wantAutoHideAny && (_watchdog.IsActiveDownloadDetected || _watchdog.IsCountdownActive))
            {
                float speedBoost = Math.Min(4.0f, Math.Max(0.4f, _watchdog.CurrentDownMBps * 0.25f));
                _downloadWavePhase += 6.0f * speedBoost * dt;
                needsRedraw = true;
            }

            bool customBgVisible = ShouldRenderCustomBackground();
            if (!gameThrottle && !wantAutoHideAny && customBgVisible && _bgEngine.AdvanceAnimationFrame())
                needsRedraw = true;

            if (_expandedPageFade < 0.995f)
            {
                _expandedPageFade = Damp(_expandedPageFade, 1.0f, 20f, dt);
                if (_expandedPageFade > 0.995f) _expandedPageFade = 1.0f;
                needsRedraw = true;
            }

            if (_isAnimating && !_isResizingWithLCtrl)
            {
                long elapsed = _animWatch.ElapsedMilliseconds;
                float rawT = Math.Max(0f, Math.Min(1f, elapsed / (float)_animDurationMs));
                float eased = EvaluateDampedSpring(rawT, _animExpanding);
                _curW = _startW + (_targetW - _startW) * eased;
                _curH = _startH + (_targetH - _startH) * eased;
                _curProg = Math.Max(0f, Math.Min(1f, _startProg + (_targetProg - _startProg) * eased));
                if (rawT >= 1.0f)
                {
                    _curW = _targetW;
                    _curH = _targetH;
                    _curProg = _targetProg;
                    _isAnimating = false;
                }
                needsRedraw = true;
            }

            bool wantCompactEq = (_config.eq_style != "Выкл" && _config.eq_style != "Off");
            bool wantExpEq = (_config.exp_eq_style != "Выкл" && _config.exp_eq_style != "Off");
            bool eqVisible = ((wantCompactEq && _curProg < 0.95f) || (wantExpEq && _curProg > 0.05f));
            bool shouldSamplePeaks = !gameThrottle && !wantAutoHideAny && !_hiddenByFullscreen && !_hiddenByVideo &&
                                     eqVisible && _currentMedia.IsPlaying && !_audio.LastMuted;
            _audio.SetPeakSamplingDemand(shouldSamplePeaks);
            if (!gameThrottle && !wantAutoHideAny && !_hiddenByFullscreen && !_hiddenByVideo && (wantCompactEq || wantExpEq))
            {
                float masterPeak, leftPeak, rightPeak;
                _audio.SampleAudioPeaks(out masterPeak, out leftPeak, out rightPeak);

                float sensGain = Math.Max(0.40f, Math.Min(2.20f, _config.eq_sensitivity_pct / 100f));
                float smoothNorm = Math.Max(0.10f, Math.Min(0.95f, _config.eq_smoothing_pct / 100f));
                float attackRate = Math.Max(0.18f, 0.74f - smoothNorm * 0.52f);
                float releaseRate = Math.Max(0.07f, 0.42f - smoothNorm * 0.33f);
                float idleDecay = 0.64f + smoothNorm * 0.30f;

                float expSensGain = Math.Max(0.35f, Math.Min(1.80f, _config.exp_eq_height_pct / 100f));
                float expSmoothNorm = Math.Max(0.10f, Math.Min(0.95f, _config.exp_eq_smoothing_pct / 100f));
                float expAttackRate = Math.Max(0.18f, 0.74f - expSmoothNorm * 0.52f);
                float expReleaseRate = Math.Max(0.07f, 0.42f - expSmoothNorm * 0.33f);
                float expIdleDecay = 0.64f + expSmoothNorm * 0.30f;

                float rawL = (float)Math.Pow(Math.Max(0f, leftPeak), 0.50);
                float rawR = (float)Math.Pow(Math.Max(0f, rightPeak), 0.50);
                float rawM = (float)Math.Pow(Math.Max(0f, masterPeak), 0.48);

                bool audioActive = (masterPeak > 0.0025f) && !_audio.LastMuted;
                if (!audioActive && _currentMedia.IsPlaying && !_audio.LastMuted)
                {
                    rawM = 0.46f; rawL = 0.43f; rawR = 0.43f;
                    audioActive = true;
                }

                float boostedL = rawL * sensGain, boostedR = rawR * sensGain, boostedM = rawM * sensGain;
                float expBoostL = rawL * expSensGain, expBoostR = rawR * expSensGain, expBoostM = rawM * expSensGain;

                // Smoothly cross-fade cover-adaptive equalizer colors when "Обложка трека" mode is active
                if (_config.eq_color_mode == "Обложка трека" || _config.exp_eq_color_mode == "Обложка трека")
                {
                    Color targetC1, targetC2;
                    if (_currentMedia != null && _currentMedia.HasCoverColors)
                    {
                        targetC1 = _currentMedia.CoverColor1;
                        targetC2 = _currentMedia.CoverColor2;
                    }
                    else
                    {
                        GetThemeAccentColors(255, out targetC1, out targetC2);
                    }
                    Color targetC3 = ColorThemeUtils.BoostVibrance(ColorThemeUtils.Blend(targetC1, targetC2, 0.5f), 0.62f);
                    if (Math.Abs(_smoothCoverEq1.R - targetC1.R) + Math.Abs(_smoothCoverEq1.G - targetC1.G) + Math.Abs(_smoothCoverEq1.B - targetC1.B) > 3 ||
                        Math.Abs(_smoothCoverEq2.R - targetC2.R) + Math.Abs(_smoothCoverEq2.G - targetC2.G) + Math.Abs(_smoothCoverEq2.B - targetC2.B) > 3)
                    {
                        _smoothCoverEq1 = ColorThemeUtils.Blend(_smoothCoverEq1, targetC1, 0.16f);
                        _smoothCoverEq2 = ColorThemeUtils.Blend(_smoothCoverEq2, targetC2, 0.16f);
                        _smoothCoverEq3 = ColorThemeUtils.Blend(_smoothCoverEq3, targetC3, 0.16f);
                        needsRedraw = true;
                    }
                }

                int compactBands = Math.Max(4, Math.Min(_eqBars.Length, _config.eq_bar_count));
                if (audioActive)
                {
                    float activeSmooth = (_mode == IslandMode.Expanded) ? expSmoothNorm : smoothNorm;
                    _eqPhase += (0.26f + Math.Min(1.3f, rawM) * 0.36f) * (1.18f - activeSmooth * 0.45f);
                    if (wantCompactEq && _curProg < 0.95f)
                    {
                        for (int i = 0; i < compactBands; i++)
                        {
                            float normI = compactBands > 1 ? (i / (float)(compactBands - 1)) : 0.5f;
                            float chanPeak = (normI < 0.34f) ? boostedL : (normI > 0.66f ? boostedR : boostedM);
                            float bell = 0.66f + 0.38f * (float)Math.Sin(normI * Math.PI);
                            float harmonic = 0.72f
                                + 0.26f * (float)Math.Sin(_eqPhase * (1.15f + (i % 3) * 0.28f) + i * 0.85f)
                                + 0.16f * (float)Math.Cos(_eqPhase * 1.55f - i * 0.62f);
                            float target = Math.Max(0.08f, Math.Min(1.0f, chanPeak * harmonic * bell));
                            float rate = (target > _eqBars[i]) ? attackRate : releaseRate;
                            float nextVal = _eqBars[i] + (target - _eqBars[i]) * rate;
                            if (Math.Abs(nextVal - _eqBars[i]) > 0.004f)
                            {
                                _eqBars[i] = nextVal;
                                needsRedraw = true;
                            }
                        }
                    }

                    if (wantExpEq && _curProg > 0.05f)
                    {
                        int expCount = Math.Max(8, Math.Min(_expEqBars.Length, _config.exp_eq_bar_count));
                        for (int i = 0; i < expCount; i++)
                        {
                            float normX = expCount > 1 ? (i / (float)(expCount - 1)) : 0.5f;
                            float centerBell = (_config.exp_eq_style == "Круговой")
                                ? (0.76f + 0.24f * (float)Math.Sin(normX * Math.PI * 2.0))
                                : (0.52f + 0.48f * (float)Math.Sin(normX * Math.PI));
                            float chanPeak = (normX < 0.38f) ? expBoostL : (normX > 0.62f ? expBoostR : expBoostM);
                            float wave = 0.68f
                                + 0.24f * (float)Math.Sin(_eqPhase * 1.35f + i * 0.52f)
                                + 0.18f * (float)Math.Cos(_eqPhase * 0.95f - i * 0.37f);
                            float target = Math.Max(0.06f, Math.Min(1.35f, chanPeak * wave * centerBell));
                            float rate = (target > _expEqBars[i]) ? expAttackRate : expReleaseRate;
                            float nextVal = _expEqBars[i] + (target - _expEqBars[i]) * rate;
                            if (Math.Abs(nextVal - _expEqBars[i]) > 0.004f)
                            {
                                _expEqBars[i] = nextVal;
                                needsRedraw = true;
                            }
                        }
                    }
                }
                else
                {
                    for (int i = 0; i < _eqBars.Length; i++)
                    {
                        if (_eqBars[i] > 0.105f)
                        {
                            _eqBars[i] = Math.Max(0.09f, _eqBars[i] * idleDecay);
                            needsRedraw = true;
                        }
                    }
                    for (int i = 0; i < _expEqBars.Length; i++)
                    {
                        if (_expEqBars[i] > 0.065f)
                        {
                            _expEqBars[i] = Math.Max(0.05f, _expEqBars[i] * expIdleDecay);
                            needsRedraw = true;
                        }
                    }
                }
            }

            if (_mode == IslandMode.Expanded && _expandedPage == 0 && !_isAnimating && _currentMedia.IsPlaying && _currentMedia.DurationSec > 0)
            {
                long nowTick = Environment.TickCount;
                if (nowTick - _lastExpandedProgressRedrawTick >= 180)
                {
                    _lastExpandedProgressRedrawTick = nowTick;
                    needsRedraw = true;
                }
            }

            if (_pendingUpdatePopup)
            {
                bool blockedByMediaOrGame = _isFullscreenAppActive || _isVideoPlayingActive || _hiddenByFullscreen || _hiddenByVideo;
                if (!blockedByMediaOrGame && _updateDialog == null && !_updater.DismissedForSession && _updater.State == UpdateCheckState.Available)
                {
                    _pendingUpdatePopup = false;
                    try { ShowUpdateDialog(false, null); } catch { }
                }
                else if (_updater.DismissedForSession || (_updater.State != UpdateCheckState.Available && _updater.State != UpdateCheckState.Checking))
                {
                    _pendingUpdatePopup = false;
                }
            }

            if (gameThrottle)
            {
                int tNow = Environment.TickCount;
                if (needsRedraw) _gameRenderPending = true;
                if (_gameRenderPending && unchecked(tNow - _lastGameRenderTick) >= 250)
                {
                    needsRedraw = true;
                    _gameRenderPending = false;
                    _lastGameRenderTick = tNow;
                }
                else
                {
                    needsRedraw = false;
                }
            }

            bool wantDockTip = _isHovered && _mode == IslandMode.Expanded && _expandedPage == 0 &&
                               !_isAnimating && !_isMousePressed && !_isDraggingDockApp &&
                               Volatile.Read(ref _ownDialogOrMenuDepth) == 0 &&
                               !string.IsNullOrEmpty(_hoveredDockTooltipText);
            float targetTipAlpha = wantDockTip ? 1.0f : 0.0f;
            if (wantDockTip && !string.IsNullOrEmpty(_hoveredDockTooltipText))
                _lastDockTooltipDrawText = _hoveredDockTooltipText;
            if (Math.Abs(_dockTooltipAlpha - targetTipAlpha) > 0.015f)
            {
                _dockTooltipAlpha = Damp(_dockTooltipAlpha, targetTipAlpha, wantDockTip ? 24f : 28f, dt);
                needsRedraw = true;
            }
            else if (_dockTooltipAlpha != targetTipAlpha)
            {
                _dockTooltipAlpha = targetTipAlpha;
                if (!wantDockTip) _lastDockTooltipDrawText = "";
                needsRedraw = true;
            }

            if (_dockSettleAnimating)
                needsRedraw = true;

            if ((_hiddenByFullscreen || _hiddenByVideo) && !_isAnimating)
            {
                _audio.SetPeakSamplingDemand(false);
                SetHighResTimerActive(false);
                if (_frameTimer.Interval != 400) _frameTimer.Interval = 400;
                return;
            }

            _bgStateDirty = false;
            if (needsRedraw)
                RenderLayeredFrame();

            RectangleF hoverProx = RectangleF.Inflate(pill, 42f, 38f);
            bool cursorInHoverZone = hoverProx.Contains(localPt.X, localPt.Y);
            bool activeVisuals = _isAnimating || _isHovered || _lctrlHeld || _isResizingWithLCtrl ||
                                 _mode != IslandMode.Idle || (customBgVisible && _bgEngine.IsAnimated) ||
                                 (_currentMedia.IsPlaying && eqVisible) ||
                                 _expandedPageFade < 0.995f || _dockTooltipAlpha > 0.01f || _dockSettleAnimating ||
                                 _watchdog.IsActiveDownloadDetected || _watchdog.IsCountdownActive || _updater.IsDownloading;

            SetHighResTimerActive(activeVisuals && !gameThrottle);
            int desiredInterval = activeVisuals ? _monitorFrameMs : (cursorInHoverZone ? 28 : 260);
            if (gameThrottle) desiredInterval = 180;
            if (_frameTimer.Interval != desiredInterval)
                _frameTimer.Interval = desiredInterval;
        }

        private void BackgroundPollingLoop()
        {
            try { NativeWin32.CoInitializeEx(IntPtr.Zero, 0 /* COINIT_MULTITHREADED */); } catch { }
            PerformanceCounter cpuCounter = null;
            try { cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total"); cpuCounter.NextValue(); }
            catch { cpuCounter = null; }

            long lastBytesRecv = 0, lastBytesSent = 0, lastNetTick = Environment.TickCount;
            SampleNetworkTotals(out lastBytesRecv, out lastBytesSent);

            while (!_disposing)
            {
                try
                {
                    if (_isSystemSuspended)
                    {
                        _bgWakeEvent.WaitOne(3500);
                        continue;
                    }
                    if (_isAnimating && !_forceImmediatePoll)
                    {
                        _bgWakeEvent.WaitOne(60);
                        continue;
                    }
                    _forceImmediatePoll = false;

                    string clockNow = DateTime.Now.ToString("HH:mm");
                    int batPct = 100; bool batChg = false, hasBat = false;
                    NativeWin32.SYSTEM_POWER_STATUS sps;
                    if (NativeWin32.GetSystemPowerStatus(out sps))
                    {
                        hasBat = (sps.BatteryFlag & 128) == 0 && sps.BatteryLifePercent <= 100;
                        batChg = sps.ACLineStatus == 1 || (sps.BatteryFlag & 8) != 0;
                        batPct = hasBat ? Math.Max(0, Math.Min(100, (int)sps.BatteryLifePercent)) : 100;
                    }

                    if (IsHandleCreated)
                    {
                        Screen monScreen = _cachedActiveScreen ?? Screen.PrimaryScreen;
                        if (monScreen != null)
                        {
                            bool definiteNonGameFg;
                            bool fsRaw = SystemSensors.IsForegroundFullscreenGame(Handle, monScreen, out definiteNonGameFg);
                            int nowFs = Environment.TickCount;
                            bool fsNow;
                            if (fsRaw)
                            {
                                _fsLastTrueTick = nowFs;
                                fsNow = true;
                            }
                            else if (_isFullscreenAppActive &&
                                     (NativeWin32.IsAltTabHeld() || SystemSensors.IsTransientShellForeground() ||
                                      (!definiteNonGameFg && unchecked(nowFs - _fsLastTrueTick) < 450)))
                            {
                                // Keep game state across Alt+Tab switcher overlay & brief D3D mode switches,
                                // but drop IMMEDIATELY once user lands on desktop, browser, video player, or minimizes the game!
                                fsNow = true;
                            }
                            else
                            {
                                fsNow = false;
                            }
                            bool wasFs = _isFullscreenAppActive;
                            bool fsChanged = (fsNow != wasFs);
                            _isFullscreenAppActive = fsNow;
                            if (!fsNow) _hiddenByFullscreen = false;
                            if (wasFs && !fsNow)
                            {
                                TriggerPostGameOrVisibilityRecovery("ExitFullscreenPoll");
                            }
                            if (!ShouldSuppressTopMostAssertion() && (fsChanged || unchecked(nowFs - _lastTopmostAssertTick) > 2500))
                            {
                                _lastTopmostAssertTick = nowFs;
                                AssertIslandTopMostSafe(fsChanged, true);
                            }
                        }
                    }
                    else
                    {
                        _isFullscreenAppActive = false;
                        _hiddenByFullscreen = false;
                    }

                    if (_audio.RefreshState() && _mode != IslandMode.Expanded)
                    {
                        _pendingLiveActivityBanner = "Громкость  " + (_audio.LastMuted ? "Выкл" : (_audio.LastVolume + "%"));
                    }

                    if (!_draggingSeek)
                    {
                        MediaSessionSnapshot activeSnap;
                        int activeIdx;
                        var players = MultiPlayerMediaController.QueryAllPlayers(_config.prefer_music_players, out activeSnap, out activeIdx);

                        string sig = activeSnap.AppId + "::" + activeSnap.Title + "::" + activeSnap.Artist;
                        if (!string.IsNullOrEmpty(_lastTrackSignature) &&
                            !string.Equals(sig, _lastTrackSignature, StringComparison.Ordinal) &&
                            activeSnap.IsPlaying &&
                            _mode != IslandMode.Expanded)
                        {
                            _pendingLiveActivityBanner = activeSnap.Title + " — " + activeSnap.Artist;
                        }
                        _lastTrackSignature = sig;

                        if (!_draggingMusicVolume)
                        {
                            _audio.RefreshMusicVolume(activeSnap.AppId);
                        }
                        if (unchecked(_optimisticPlayStateUntilTick - Environment.TickCount) > 0 && activeSnap != null && activeSnap.NativeSession != null)
                        {
                            activeSnap.IsPlaying = _optimisticPlayValue;
                        }
                        string prevMediaSig;
                        lock (_stateLock)
                        {
                            int prevCovId = (_currentMedia != null && _currentMedia.CoverBitmap != null)
                                ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_currentMedia.CoverBitmap)
                                : 0;
                            prevMediaSig = _currentMedia != null
                                ? (_currentMedia.AppId + "::" + _currentMedia.Title + "::" + _currentMedia.Artist + "::" + _currentMedia.IsPlaying + "::" + prevCovId)
                                : "";
                            _allPlayers = players;
                            _currentMedia = activeSnap;
                            _currentPlayerIdx = activeIdx;
                        }
                        int newCovId = (activeSnap != null && activeSnap.CoverBitmap != null)
                            ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(activeSnap.CoverBitmap)
                            : 0;
                        string newMediaSig = activeSnap.AppId + "::" + activeSnap.Title + "::" + activeSnap.Artist + "::" + activeSnap.IsPlaying + "::" + newCovId;
                        if (!string.Equals(prevMediaSig, newMediaSig, StringComparison.Ordinal))
                        {
                            _bgStateDirty = true;
                            WakeRenderLoop();
                        }
                        InstalledMusicPlayerDiscovery.RememberFromActiveSession(_config, activeSnap);

                        // Off-UI STA 2-Way Favorite Sync:
                        // 1) Pause only when the island is actually hidden during fullscreen (_hiddenByFullscreen); keep syncing in Neon Telemetry / visible modes!
                        // 2) On track change: immediately reset displayed heart, run Pass 0 (+400ms), Pass 1 (+850ms if false/unknown), Pass 2 (+900ms if still unconfirmed);
                        // 3) Fast passive STA check (1.0s when Expanded, 2.0s when Playing, 4.0s when compact in-game or paused).
                        int nowSync = Environment.TickCount;
                        string activeTrackKey = PlayerFavoriteEngine.BuildTrackKey(activeSnap);
                        if (_hiddenByFullscreen)
                        {
                            _lastLikeSyncSig = "";
                        }
                        else
                        {
                            bool trackChangedForLike = !string.Equals(sig, _lastLikeSyncSig, StringComparison.Ordinal);
                            if (trackChangedForLike)
                            {
                                _lastLikeSyncSig = sig;
                                _initialLikeSyncAttempts = 0;
                                int settleGen = Interlocked.Increment(ref _likeActionGeneration);
                                PlayerFavoriteEngine.NotifyLatestGeneration(settleGen);
                                ResetLikeDisplayForTrackTransition(activeTrackKey);
                                _lastLikeSyncTick = nowSync;
                                _bgStateDirty = true;
                                WakeRenderLoop();

                                if (!string.IsNullOrEmpty(activeTrackKey))
                                {
                                    ScheduleTrackFavoriteVerificationPasses(activeTrackKey, settleGen);
                                }
                            }
                            else if (!string.IsNullOrEmpty(activeTrackKey))
                            {
                                bool knownInSession;
                                lock (_likeCacheLock) { knownInSession = _sessionLikedByTrack.ContainsKey(activeTrackKey); }
                                int syncIntervalMs = (_mode == IslandMode.Expanded && _expandedPage == 0)
                                    ? 1000
                                    : (_isFullscreenAppActive ? 4000 : (!knownInSession && _initialLikeSyncAttempts < 12 ? 1400 : (activeSnap.IsPlaying ? 2000 : 4000)));
                                if (unchecked(nowSync - _lastLikeSyncTick) >= syncIntervalMs)
                                {
                                    _lastLikeSyncTick = nowSync;
                                    if (!knownInSession) _initialLikeSyncAttempts++;
                                    PlayerFavoriteEngine.RequestSyncStateAsync(activeSnap, Volatile.Read(ref _likeActionGeneration), ApplySyncedFavoriteResult, false, false);
                                }
                            }
                        }
                    }

                    int cpuVal = _cpuUsage;
                    int ramVal = _ramUsage;
                    string netTxt = _netSpeedText;

                    if (_config.show_telemetry)
                    {
                        try
                        {
                            bool needCpuRam = (_mode == IslandMode.Expanded && _expandedPage == 0) || IsNeonTelemetryGameModeActive();
                            if (needCpuRam)
                            {
                                if (cpuCounter != null) cpuVal = Math.Max(1, Math.Min(100, (int)Math.Round(cpuCounter.NextValue())));
                                var mem = new NativeWin32.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(NativeWin32.MEMORYSTATUSEX)) };
                                if (NativeWin32.GlobalMemoryStatusEx(ref mem)) ramVal = (int)mem.dwMemoryLoad;
                            }

                            long recv, sent;
                            SampleNetworkTotals(out recv, out sent);
                            long now = Environment.TickCount;
                            float dtNet = Math.Max(0.2f, (now - lastNetTick) / 1000f);
                            float downBps = Math.Max(0f, (recv - lastBytesRecv) / dtNet);
                            float upBps = Math.Max(0f, (sent - lastBytesSent) / dtNet);
                            lastBytesRecv = recv; lastBytesSent = sent; lastNetTick = now;
                            netTxt = string.Format("↓ {0} ↑ {1}", FormatRate(downBps), FormatRate(upBps));

                            // MODULE 5: Download Watchdog traffic & countdown tracking
                            bool wasCountdown = _watchdog.IsCountdownActive;
                            _watchdog.UpdateTrafficSample(downBps, dtNet, _config.download_threshold_mbps);
                            if (!wasCountdown && _watchdog.IsCountdownActive)
                            {
                                TimerSoundEngine.PlayAlert(_config);
                                _pendingLiveActivityBanner = "⚠ Загрузка завершена! " + _config.watchdog_action + " через 15 сек";
                            }
                            else if (_watchdog.IsCountdownActive)
                            {
                                if (_watchdog.TickCountdownSecond())
                                {
                                    DownloadWatchdogService.ExecutePowerAction(_config.watchdog_action);
                                }
                            }
                        }
                        catch { }
                    }

                    // MODULE 1: Async Micro-Telemetry (only when actually displayed — saves ~1600 pings/hr & dGPU wakeups!)
                    if (IsNeonTelemetryGameModeActive() || (_mode == IslandMode.Expanded && _expandedPage == 1))
                        _microTelemetry.SampleAsyncIfNeeded(cpuVal, _isFullscreenAppActive);

                    // Universal Video Playback Auto-Hide detection (SMTC MediaPlaybackType.Video + Local Video Players + Fullscreen Browser Video)
                    bool videoPlayingNow = false;
                    if (_config.hide_on_video_playback && IsHandleCreated)
                    {
                        Screen monScr = _cachedActiveScreen ?? Screen.PrimaryScreen;
                        videoPlayingNow = SystemSensors.IsUniversalVideoPlaying(Handle, monScr, _audio);
                    }
                    else
                    {
                        videoPlayingNow = false;
                    }
                    if (videoPlayingNow != _isVideoPlayingActive)
                    {
                        _isVideoPlayingActive = videoPlayingNow;
                        if (!videoPlayingNow) _ghostUnlockedByUser = false;
                        _bgStateDirty = true;
                        WakeRenderLoop();
                    }

                    // MODULE 6: Unobtrusive main/release/version.json check (4.5s after start, then every 6 hours, deferred during fullscreen games & video)
                    long nowTick = Environment.TickCount;
                    if (!_isFullscreenAppActive && !_isVideoPlayingActive)
                    {
                        if (!_initialUpdateCheckDone && (nowTick - _startupTick >= 4500))
                        {
                            _initialUpdateCheckDone = true;
                            _lastAutoUpdateCheckTick = nowTick;
                            _updater.CheckForUpdatesAsync(_config, false);
                        }
                        else if (_initialUpdateCheckDone && (nowTick - _lastAutoUpdateCheckTick >= 6 * 3600 * 1000))
                        {
                            _lastAutoUpdateCheckTick = nowTick;
                            _updater.CheckForUpdatesAsync(_config, false);
                        }
                    }

                    bool stateActuallyChanged = false;
                    lock (_stateLock)
                    {
                        if (_clockStr != clockNow || _batteryPct != batPct || _batteryCharging != batChg)
                            stateActuallyChanged = true;
                        if (_mode == IslandMode.Expanded && (_cpuUsage != cpuVal || _ramUsage != ramVal || _netSpeedText != netTxt))
                            stateActuallyChanged = true;
                        if (IsNeonTelemetryGameModeActive())
                        {
                            string curTel = _microTelemetry.FormatNeonTelemetryLine();
                            if (!string.Equals(curTel, _lastRenderedNeonTel, StringComparison.Ordinal))
                            {
                                _lastRenderedNeonTel = curTel;
                                stateActuallyChanged = true;
                            }
                        }

                        _clockStr = clockNow;
                        _batteryPct = batPct;
                        _batteryCharging = batChg;
                        _hasBattery = hasBat;
                        _cpuUsage = cpuVal;
                        _ramUsage = ramVal;
                        _netSpeedText = netTxt;
                    }
                    if (stateActuallyChanged)
                    {
                        _bgStateDirty = true;
                    }
                }
                catch { }

                int waitMs = (_hiddenByFullscreen) ? 1200 : ((_isFullscreenAppActive && _mode == IslandMode.Idle) ? 2000 : ((_mode == IslandMode.Expanded) ? 800 : ((_mode == IslandMode.Idle && !_watchdog.IsWatchdogArmed && !_currentMedia.IsPlaying) ? 2400 : 1200)));
                _bgWakeEvent.WaitOne(waitMs);
            }
            if (cpuCounter != null) { try { cpuCounter.Dispose(); } catch { } }
        }

        private static NetworkInterface[] _cachedNics = null;
        private static int _cachedNicsTick = 0;

        private static void SampleNetworkTotals(out long recv, out long sent)
        {
            recv = 0; sent = 0;
            try
            {
                int now = Environment.TickCount;
                if (_cachedNics == null || unchecked(now - _cachedNicsTick) > 30000)
                {
                    var list = new List<NetworkInterface>();
                    foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (ni.OperationalStatus == OperationalStatus.Up && ni.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                            list.Add(ni);
                    }
                    _cachedNics = list.ToArray();
                    _cachedNicsTick = now;
                }
                foreach (NetworkInterface ni in _cachedNics)
                {
                    try
                    {
                        IPv4InterfaceStatistics stats = ni.GetIPv4Statistics();
                        recv += stats.BytesReceived;
                        sent += stats.BytesSent;
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static string FormatRate(float bps)
        {
            if (bps < 1024f) return "0 KB/s";
            float kb = bps / 1024f;
            return kb < 1024f ? string.Format("{0:0} KB/s", kb) : string.Format("{0:0.1} MB/s", kb / 1024f);
        }

        private static string FormatTimeMmSs(double seconds)
        {
            if (seconds <= 0 || double.IsNaN(seconds) || double.IsInfinity(seconds)) return "0:00";
            int total = Math.Max(0, (int)Math.Floor(seconds));
            return string.Format("{0}:{1:00}", total / 60, total % 60);
        }

        private void OnPomodoroSecond(object sender, EventArgs e)
        {
            if (!_pomoRunning) return;
            if (_pomoRemainingSec > 0) { _pomoRemainingSec--; RenderLayeredFrame(); }
            if (_pomoRemainingSec <= 0)
            {
                _pomoRunning = false;
                _pomoTimer.Stop();
                TimerSoundEngine.PlayAlert(_config);
                TriggerLiveActivity("🔔 Таймер завершен!", 3200);
                RenderLayeredFrame();
            }
        }

        private void TogglePomodoro()
        {
            if (_pomoRunning) { _pomoRunning = false; _pomoTimer.Stop(); }
            else
            {
                if (_pomoRemainingSec <= 0) _pomoRemainingSec = Math.Max(60, _config.pomodoro_minutes * 60);
                _pomoRunning = true;
                _pomoTimer.Start();
            }
            RenderLayeredFrame();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!CurrentPillRect().Contains(e.X, e.Y) || e.Delta == 0) return;

            if (_lctrlHeld && _config.enable_lctrl_resize)
            {
                int step = e.Delta > 0 ? 5 : -5;
                _config.ui_scale_percent = Math.Max(80, Math.Min(150, _config.ui_scale_percent + step));
                EnsureCachedFonts();
                if (_mode == IslandMode.Expanded) GetEffectiveExpandedBounds(out _curW, out _curH);
                else GetEffectiveIdleBounds(out _curW, out _curH);
                _targetW = _curW; _targetH = _curH;
                ConfigManager.Save(_config);
                RenderLayeredFrame();
                return;
            }

            PointF pt = new PointF(e.X, e.Y);
            if (_mode == IslandMode.Expanded && _expandedPage == 0 && _rcDockRowArea.Width > 0 && _rcDockRowArea.Contains(pt) && _config.pinned_apps.Count > _dockVisibleCount && _dockVisibleCount > 0)
            {
                int n = _config.pinned_apps.Count;
                int step = (e.Delta > 0) ? -1 : 1;
                _dockScrollOffset = ((_dockScrollOffset + step) % n + n) % n;
                _dockVisualX.Clear();
                RenderLayeredFrame();
                return;
            }
            if (_mode == IslandMode.Expanded && _rcMusicVolCard.Contains(pt))
            {
                _audio.SetMusicVolume(_audio.LastMusicVolume + (e.Delta > 0 ? 2 : -2), _currentMedia.AppId);
                RenderLayeredFrame();
                return;
            }

            _audio.SetVolume(_audio.LastVolume + (e.Delta > 0 ? 2 : -2));
            if (_mode != IslandMode.Expanded)
                TriggerLiveActivity("Общий звук  " + _audio.LastVolume + "%");
            else
                RenderLayeredFrame();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            bool pressStateChanged = false;
            if (e.Button == MouseButtons.Left && !_isMousePressed) { _isMousePressed = true; pressStateChanged = true; }
            PointF pt = new PointF(e.X, e.Y);
            RectangleF pill = CurrentPillRect();
            RectangleF hitPill = RectangleF.Inflate(pill, _lctrlHeld ? 12f : 2f, _lctrlHeld ? 12f : 2f);
            if (!hitPill.Contains(pt))
            {
                if (pressStateChanged && _mode == IslandMode.Expanded) RenderLayeredFrame();
                return;
            }

            if (_lctrlHeld && _config.enable_lctrl_resize)
            {
                if (e.Button == MouseButtons.Middle)
                {
                    _config.idle_width = 310; _config.idle_height = 36;
                    _config.expanded_width = 520; _config.expanded_height = 224;
                    _config.ui_scale_percent = 100;
                    EnsureCachedFonts();
                    _curW = (_mode == IslandMode.Expanded) ? _config.expanded_width : _config.idle_width;
                    _curH = (_mode == IslandMode.Expanded) ? _config.expanded_height : _config.idle_height;
                    _targetW = _curW; _targetH = _curH;
                    ConfigManager.Save(_config);
                    RenderLayeredFrame();
                    return;
                }
                if (e.Button == MouseButtons.Left)
                {
                    _isResizingWithLCtrl = true;
                    _isAnimating = false;
                    _resizeDragStartPt = Cursor.Position;
                    _resizeStartW = (int)Math.Round(_curW);
                    _resizeStartH = (int)Math.Round(_curH);
                    _resizeHorizontalSign = (e.X < CanvasW / 2) ? -1 : 1;
                    return;
                }
            }

            if (_mode != IslandMode.Expanded)
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (_watchdog.IsCountdownActive)
                    {
                        _watchdog.CancelCountdown();
                        TriggerLiveActivity("✓ Авто-сон после загрузки отменён", 2000);
                        RenderLayeredFrame();
                        return;
                    }
                    ExpandIsland();
                }
                else if (e.Button == MouseButtons.Right)
                {
                    OpenSettingsDialog();
                }
                else if (e.Button == MouseButtons.Middle)
                {
                    ExecuteOpenPlayerButtonAction(PointToScreen(e.Location));
                }
                return;
            }

            if (e.Button == MouseButtons.Left)
            {
                // Cyclic subtle edge arrows (Left '<' and Right '>' at edges of expanded island)
                if (_rcPageLeftArrow.Contains(pt))
                {
                    CycleExpandedPage(-1);
                    return;
                }
                if (_rcPageRightArrow.Contains(pt))
                {
                    CycleExpandedPage(1);
                    return;
                }

                // If Page 2 (Screenshot Session Vault & Download Watchdog & Update Center) is active
                if (_expandedPage == 1)
                {
                    if (_watchdog.IsCountdownActive && _rcWatchdogCancelCountdownBtn.Contains(pt))
                    {
                        _watchdog.CancelCountdown();
                        RenderLayeredFrame();
                        return;
                    }
                    if (_updater.IsUpdateAvailable && !_updater.DismissedForSession)
                    {
                        if (_rcUpdateApplyBtn.Contains(pt))
                        {
                            _updater.StartDownloadAndApplyAsync();
                            RenderLayeredFrame();
                            return;
                        }
                        if (_rcUpdateLaterBtn.Contains(pt))
                        {
                            _updater.DismissedForSession = true;
                            RenderLayeredFrame();
                            return;
                        }
                    }
                    if (_rcVaultDeleteSelectedBtn.Contains(pt) && _screenshotVault.SelectedCount > 0)
                    {
                        ThreadPool.QueueUserWorkItem(_ =>
                        {
                            try { _screenshotVault.DeleteSelected(); } catch { }
                            _bgStateDirty = true;
                            WakeRenderLoop();
                        });
                        RenderLayeredFrame();
                        return;
                    }
                    if (_rcVaultClearAllBtn.Contains(pt) && _screenshotVault.Count > 0)
                    {
                        ThreadPool.QueueUserWorkItem(_ =>
                        {
                            try { _screenshotVault.CleanVaultDirectory(); } catch { }
                            _bgStateDirty = true;
                            WakeRenderLoop();
                        });
                        RenderLayeredFrame();
                        return;
                    }
                    foreach (var kv in _vaultCheckRects)
                    {
                        if (kv.Key.Contains(pt))
                        {
                            kv.Value.IsSelected = !kv.Value.IsSelected;
                            RenderLayeredFrame();
                            return;
                        }
                    }
                    foreach (var kv in _vaultThumbRects)
                    {
                        if (kv.Key.Contains(pt))
                        {
                            _pendingDragVaultItem = kv.Value;
                            _vaultDragStartPt = e.Location;
                            if (_screenshotVault.CopyItemToClipboard(kv.Value))
                            {
                                _liveBannerText = "✓ Скриншот скопирован в буфер";
                            }
                            RenderLayeredFrame();
                            return;
                        }
                    }
                    if (_rcWatchdogToggleBtn.Contains(pt))
                    {
                        _watchdog.IsWatchdogArmed = !_watchdog.IsWatchdogArmed;
                        if (!_watchdog.IsWatchdogArmed) _watchdog.CancelCountdown();
                        RenderLayeredFrame();
                        return;
                    }
                    if (_rcWatchdogActionBtn.Contains(pt))
                    {
                        string[] acts = { "Сон", "Гибернация", "Выключение" };
                        int idx = Array.IndexOf(acts, _config.watchdog_action);
                        _config.watchdog_action = acts[(idx + 1) % acts.Length];
                        ConfigManager.Save(_config);
                        RenderLayeredFrame();
                        return;
                    }
                    return;
                }

                bool hasLiveSession = (_allPlayers != null && _allPlayers.Count > 0 && _currentMedia != null && _currentMedia.NativeSession != null);

                if (_rcOpenPlayerBtn.Width > 0 && _rcOpenPlayerBtn.Contains(pt))
                {
                    ExecuteOpenPlayerButtonAction(PointToScreen(new Point((int)_rcOpenPlayerBtn.X, (int)_rcOpenPlayerBtn.Bottom + 6)));
                    return;
                }

                if (_rcPlayerBadge.Contains(pt))
                {
                    if (!hasLiveSession)
                    {
                        ExecuteOpenPlayerButtonAction(PointToScreen(new Point((int)_rcPlayerBadge.X, (int)_rcPlayerBadge.Bottom + 4)));
                    }
                    else if (_allPlayers != null && _allPlayers.Count > 1)
                    {
                        SelectActivePlayerImmediate(null, true);
                    }
                    else
                    {
                        ExecuteOpenPlayerButtonAction(PointToScreen(new Point((int)_rcPlayerBadge.X, (int)_rcPlayerBadge.Bottom + 4)));
                    }
                    return;
                }

                if (_rcSongClickZone.Contains(pt))
                {
                    if (!hasLiveSession)
                    {
                        HandleInactiveMediaButtonOrPrompt("play", PointToScreen(new Point((int)_rcSongClickZone.X + 20, (int)_rcSongClickZone.Bottom + 4)), true);
                        return;
                    }
                    MultiPlayerMediaController.ActivatePlayerWindowAsync(_currentMedia);
                    _isHovered = false;
                    CollapseToIdle();
                    return;
                }

                if (_rcLikeBtn.Contains(pt)) { ToggleCurrentTrackFavorite(); return; }
                if (_rcPrevBtn.Contains(pt))
                {
                    if (!hasLiveSession)
                    {
                        HandleInactiveMediaButtonOrPrompt("prev", PointToScreen(new Point((int)_rcPrevBtn.X, (int)_rcPrevBtn.Bottom + 6)), false);
                        return;
                    }
                    ExecuteSkipButtonAction("prev");
                    return;
                }
                if (_rcPlayBtn.Contains(pt))
                {
                    ExecutePlayButtonAction(PointToScreen(new Point((int)_rcPlayBtn.X - 40, (int)_rcPlayBtn.Bottom + 6)));
                    return;
                }
                if (_rcNextBtn.Contains(pt))
                {
                    if (!hasLiveSession)
                    {
                        HandleInactiveMediaButtonOrPrompt("next", PointToScreen(new Point((int)_rcNextBtn.X - 80, (int)_rcNextBtn.Bottom + 6)), false);
                        return;
                    }
                    ExecuteSkipButtonAction("next");
                    return;
                }

                RectangleF seekHit = RectangleF.Inflate(_rcProgressBar, 2f, 6f);
                if (seekHit.Contains(pt) && _rcProgressBar.Width > 0)
                {
                    _draggingSeek = true;
                    UpdateSeekFromCursor(pt.X, false);
                    return;
                }

                if (_rcMuteBtn.Contains(pt)) { _audio.ToggleMute(); RenderLayeredFrame(); return; }
                if (_rcVolPctLabel.Width > 0 && _rcVolPctLabel.Contains(pt)) { BeginInlineVolumeInput(false); return; }
                RectangleF volHit = RectangleF.Inflate(_rcVolSlider, 2f, 7f);
                if (volHit.Contains(pt)) { _draggingVolume = true; UpdateVolumeFromCursor(pt.X); return; }

                if (_rcMusicMuteBtn.Contains(pt)) { _audio.ToggleMusicMute(_currentMedia.AppId); RenderLayeredFrame(); return; }
                if (_rcMusicVolPctLabel.Width > 0 && _rcMusicVolPctLabel.Contains(pt)) { BeginInlineVolumeInput(true); return; }
                RectangleF musicVolHit = RectangleF.Inflate(_rcMusicVolSlider, 2f, 7f);
                if (musicVolHit.Contains(pt)) { _draggingMusicVolume = true; UpdateMusicVolumeFromCursor(pt.X); return; }

                if (_rcPomoBtn.Contains(pt)) { TogglePomodoro(); return; }
                if (_rcSettingsBtn.Contains(pt)) { OpenSettingsDialog(); return; }

                if (_rcDockScrollPrevBtn.Width > 0 && _rcDockScrollPrevBtn.Contains(pt) && _config.pinned_apps.Count > 0)
                {
                    int n = _config.pinned_apps.Count;
                    _dockScrollOffset = ((_dockScrollOffset - 1) % n + n) % n;
                    _dockVisualX.Clear();
                    _dockTooltipAlpha = 0f;
                    RenderLayeredFrame();
                    return;
                }
                if (_rcDockScrollNextBtn.Width > 0 && _rcDockScrollNextBtn.Contains(pt) && _config.pinned_apps.Count > 0)
                {
                    int n = _config.pinned_apps.Count;
                    _dockScrollOffset = ((_dockScrollOffset + 1) % n + n) % n;
                    _dockVisualX.Clear();
                    _dockTooltipAlpha = 0f;
                    RenderLayeredFrame();
                    return;
                }

                for (int di = 0; di < _dockRects.Count; di++)
                {
                    if (_dockRects[di].Key.Contains(pt))
                    {
                        _pressedDockIndex = di;
                        _pressedDockItem = _dockRects[di].Value;
                        _dockMouseDownPt = e.Location;
                        _dockGrabOffsetX = pt.X - _dockRects[di].Key.X;
                        _dockDragCurrentX = _dockRects[di].Key.X;
                        _isDraggingDockApp = false;
                        _dockTooltipAlpha = 0f;
                        _hoveredDockTooltipText = "";
                        _collapseTimer.Stop();
                        RenderLayeredFrame();
                        return;
                    }
                }
                if (_rcAddAppBtn.Contains(pt))
                {
                    PromptAddAppViaExplorer();
                    return;
                }
                if (_rcExpandedVaultBtn.Width > 0 && _rcExpandedVaultBtn.Contains(pt))
                {
                    _expandedPage = 1;
                    RenderLayeredFrame();
                    return;
                }
                if (_rcExpandedWatchdogBtn.Width > 0 && _rcExpandedWatchdogBtn.Contains(pt))
                {
                    if (_watchdog.IsCountdownActive) _watchdog.CancelCountdown();
                    else _watchdog.IsWatchdogArmed = !_watchdog.IsWatchdogArmed;
                    RenderLayeredFrame();
                    return;
                }

                if (_config.show_dropzone && _rcDropzone.Contains(pt) && _dropzoneFiles.Count > 0)
                {
                    DoDragDrop(new DataObject(DataFormats.FileDrop, _dropzoneFiles.ToArray()), DragDropEffects.Copy);
                    return;
                }
            }
            else if (e.Button == MouseButtons.Right)
            {
                if (_expandedPage == 1)
                {
                    foreach (var kv in _vaultThumbRects)
                    {
                        if (kv.Key.Contains(pt) && kv.Value != null)
                        {
                            string openPath = kv.Value.FilePath;
                            ThreadPool.QueueUserWorkItem(_ =>
                            {
                                try { if (File.Exists(openPath)) { using (Process.Start(new ProcessStartInfo(openPath) { UseShellExecute = true })) { } } } catch { }
                            });
                            return;
                        }
                    }
                    return;
                }
                if (_rcPlayerBadge.Contains(pt) || _rcSongClickZone.Contains(pt) || (_rcOpenPlayerBtn.Width > 0 && _rcOpenPlayerBtn.Contains(pt)))
                {
                    ShowPlayerSelectionMenu(PointToScreen(e.Location));
                    return;
                }
                foreach (var kv in _dockRects)
                {
                    if (kv.Key.Contains(pt)) { ShowDockContextMenu(kv.Value, PointToScreen(e.Location)); return; }
                }
                if (_config.show_dropzone && _rcDropzone.Contains(pt) && _dropzoneFiles.Count > 0)
                {
                    _dropzoneFiles.Clear();
                    RenderLayeredFrame();
                    return;
                }
                OpenSettingsDialog();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_isResizingWithLCtrl && (e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                Point curScreen = Cursor.Position;
                int dx = (curScreen.X - _resizeDragStartPt.X) * _resizeHorizontalSign;
                int dy = curScreen.Y - _resizeDragStartPt.Y;

                int newW = _resizeStartW + dx * 2;
                int newH = _resizeStartH + dy;

                if (_mode == IslandMode.Expanded)
                {
                    _config.expanded_width = Math.Max(360, Math.Min(CanvasW - 24, newW));
                    _config.expanded_height = Math.Max(165, Math.Min(CanvasH - 24, newH));
                    _curW = _config.expanded_width;
                    _curH = _config.expanded_height;
                }
                else
                {
                    _config.idle_width = Math.Max(160, Math.Min(480, newW));
                    _config.idle_height = Math.Max(26, Math.Min(68, newH));
                    _curW = _config.idle_width;
                    _curH = _config.idle_height;
                }
                _targetW = _curW;
                _targetH = _curH;
                RenderDragThrottled();
                return;
            }

            if (_draggingSeek && (e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                UpdateSeekFromCursor(e.X, false);
                return;
            }

            if (_draggingVolume && (e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                UpdateVolumeFromCursor(e.X);
                return;
            }
            if (_draggingMusicVolume && (e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                UpdateMusicVolumeFromCursor(e.X);
                return;
            }
            if (_pressedDockIndex >= 0 && (e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                int dx = Math.Abs(e.X - _dockMouseDownPt.X);
                int dy = Math.Abs(e.Y - _dockMouseDownPt.Y);
                if (!_isDraggingDockApp && (dx >= 6 || dy >= 6))
                {
                    _isDraggingDockApp = true;
                }
                if (_isDraggingDockApp)
                {
                    _dockDragCurrentX = e.X - _dockGrabOffsetX;
                    int totalApps = _config.pinned_apps.Count;
                    int visCount = Math.Min(_dockVisibleCount, totalApps);
                    float stepPx = Math.Max(28f, _dockStepPx);
                    if (visCount > 1 && _pressedDockIndex >= 0 && _pressedDockIndex < visCount && totalApps > 1)
                    {
                        int targetSlot = Math.Max(0, Math.Min(visCount - 1, (int)Math.Round((_dockDragCurrentX - _dockRowStartX) / stepPx)));
                        if (targetSlot != _pressedDockIndex)
                        {
                            int srcListIdx = ((_dockScrollOffset + _pressedDockIndex) % totalApps + totalApps) % totalApps;
                            int dstListIdx = ((_dockScrollOffset + targetSlot) % totalApps + totalApps) % totalApps;
                            if (srcListIdx != dstListIdx)
                            {
                                PinnedAppItem tmpItem = _config.pinned_apps[srcListIdx];
                                _config.pinned_apps[srcListIdx] = _config.pinned_apps[dstListIdx];
                                _config.pinned_apps[dstListIdx] = tmpItem;
                                _pressedDockIndex = targetSlot;
                            }
                        }
                    }
                    WakeRenderLoop();
                    RenderDragThrottled();
                    return;
                }
            }
            if (_pendingDragVaultItem != null && (e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                int dx = Math.Abs(e.X - _vaultDragStartPt.X);
                int dy = Math.Abs(e.Y - _vaultDragStartPt.Y);
                if (dx > 5 || dy > 5)
                {
                    var itemToDrag = _pendingDragVaultItem;
                    _pendingDragVaultItem = null;
                    if (itemToDrag != null && File.Exists(itemToDrag.FilePath))
                    {
                        try
                        {
                            var dobj = new DataObject(DataFormats.FileDrop, new string[] { itemToDrag.FilePath });
                            DoDragDrop(dobj, DragDropEffects.Copy);
                        }
                        catch { }
                    }
                    return;
                }
            }
        }

        private void RenderDragThrottled()
        {
            int now = Environment.TickCount;
            if (unchecked(now - _lastDragRenderTick) >= 9)
            {
                _lastDragRenderTick = now;
                RenderLayeredFrame();
            }
            else
            {
                _bgStateDirty = true;
                WakeRenderLoop();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool needsRepaint = false;
            if (_isMousePressed) { _isMousePressed = false; if (_mode == IslandMode.Expanded) needsRepaint = true; }
            if (_isResizingWithLCtrl)
            {
                _isResizingWithLCtrl = false;
                ConfigManager.Save(_config);
                needsRepaint = true;
            }
            if (_draggingSeek)
            {
                _draggingSeek = false;
                UpdateSeekFromCursor(e.X, true);
                needsRepaint = false; // UpdateSeekFromCursor already rendered
            }
            if (_draggingVolume) { _draggingVolume = false; _displayVolume = -1; needsRepaint = true; }
            if (_draggingMusicVolume) { _draggingMusicVolume = false; _displayMusicVolume = -1; needsRepaint = true; }
            _pendingDragVaultItem = null;

            if (_pressedDockIndex >= 0)
            {
                bool wasDraggingDock = _isDraggingDockApp;
                PinnedAppItem clickedApp = _pressedDockItem;
                _isDraggingDockApp = false;
                _pressedDockIndex = -1;
                _pressedDockItem = null;

                if (wasDraggingDock)
                {
                    ConfigManager.Save(_config);
                    WakeRenderLoop();
                    RenderLayeredFrame();
                    return;
                }
                else if (e.Button == MouseButtons.Left && clickedApp != null)
                {
                    if (Math.Abs(e.X - _dockMouseDownPt.X) < 6 && Math.Abs(e.Y - _dockMouseDownPt.Y) < 6)
                    {
                        LaunchPinnedApp(clickedApp);
                    }
                    RenderLayeredFrame();
                    return;
                }
            }

            if (needsRepaint)
                RenderLayeredFrame();
        }

        private void UpdateMusicVolumeFromCursor(float x)
        {
            if (_rcMusicVolSlider.Width <= 0) return;
            float ratio = Math.Max(0f, Math.Min(1f, (x - _rcMusicVolSlider.X) / _rcMusicVolSlider.Width));
            int newVol = (int)Math.Round(ratio * 100f);
            _displayMusicVolume = newVol;
            _audio.SetMusicVolume(newVol, _currentMedia.AppId);
            RenderDragThrottled();
        }

        private void UpdateSeekFromCursor(float x, bool commitToPlayer)
        {
            if (_rcProgressBar.Width <= 0 || _currentMedia.DurationSec <= 0) return;
            double ratio = Math.Max(0.0, Math.Min(1.0, (x - _rcProgressBar.X) / _rcProgressBar.Width));
            _currentMedia.PositionSec = _currentMedia.DurationSec * ratio;
            _currentMedia.SampledAtUtc = DateTime.UtcNow;
            if (commitToPlayer)
            {
                MultiPlayerMediaController.ExecuteTransportCommandAsync(_currentMedia, "seek", ratio, WakeAfterTransport);
                RenderLayeredFrame();
            }
            else
            {
                RenderDragThrottled();
            }
        }

        private void CycleExpandedPage(int dir)
        {
            _expandedPage = (_expandedPage + dir + ExpandedPageCount) % ExpandedPageCount;
            _expandedPageFade = 0.18f;
            _lastExpandedHoverZone = -2;
            _collapseTimer.Stop();
            if (_mode != IslandMode.Expanded)
                ExpandIsland();
            WakeRenderLoop();
            RenderLayeredFrame();
        }


        private void ShowTrackedContextMenu(IslandContextMenuForm menu, Point screenPt)
        {
            if (menu == null) return;
            Interlocked.Increment(ref _ownDialogOrMenuDepth);
            _collapseTimer.Stop();
            menu.FormClosed += (s, e) =>
            {
                if (Interlocked.Decrement(ref _ownDialogOrMenuDepth) < 0)
                    Interlocked.Exchange(ref _ownDialogOrMenuDepth, 0);
                if (!_isHovered && _mode == IslandMode.Expanded)
                {
                    _collapseTimer.Interval = Math.Max(180, _config.collapse_delay_ms);
                    _collapseTimer.Start();
                }
                AssertIslandTopMostSafe(false, false);
                try { BeginInvoke((MethodInvoker)delegate { try { menu.Dispose(); } catch { } }); } catch { }
            };
            menu.ShowAt(screenPt);
        }

        private void WakeAfterTransport()
        {
            _bgStateDirty = true;
            _bgWakeEvent.Set();
            WakeRenderLoop();
        }

        private void ExecutePlayButtonAction(Point fallbackMenuScreenPt)
        {
            MediaSessionSnapshot snap;
            bool hasLiveSession;
            lock (_stateLock)
            {
                snap = _currentMedia;
                hasLiveSession = (_allPlayers != null && _allPlayers.Count > 0 && snap != null && snap.NativeSession != null);
            }
            if (!hasLiveSession)
            {
                HandleInactiveMediaButtonOrPrompt("play", fallbackMenuScreenPt, false);
                return;
            }
            bool wasPlaying = snap.IsPlaying;
            bool nextPlaying = !wasPlaying;
            _optimisticPlayValue = nextPlaying;
            _optimisticPlayStateUntilTick = Environment.TickCount + 650;
            snap.IsPlaying = nextPlaying;
            snap.PositionSec = snap.GetLivePositionSec();
            snap.SampledAtUtc = DateTime.UtcNow;
            MultiPlayerMediaController.ExecuteTransportCommandAsync(snap, "play_pause", 0.0, WakeAfterTransport, explicitWasPlaying: wasPlaying);
            RenderLayeredFrame();
        }

        private void ExecuteSkipButtonAction(string skipCmd)
        {
            MediaSessionSnapshot snap;
            lock (_stateLock) { snap = _currentMedia; }
            if (snap == null || snap.NativeSession == null) return;

            // Cancel any pending UIA Like inspection from previous track immediately (rapid-click safe!)
            int skipGen = Interlocked.Increment(ref _likeActionGeneration);
            PlayerFavoriteEngine.NotifyLatestGeneration(skipGen);
            ResetLikeDisplayForTrackTransition("");
            _optimisticPlayValue = true;
            _optimisticPlayStateUntilTick = Environment.TickCount + 650;
            snap.IsPlaying = true;
            snap.PositionSec = 0.0;
            snap.SampledAtUtc = DateTime.UtcNow;
            MultiPlayerMediaController.ExecuteTransportCommandAsync(snap, skipCmd, 0.0, WakeAfterTransport);
            RenderLayeredFrame();
        }

        private void TriggerFastMediaSessionBurstRefresh()
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                int[] delays = new int[] { 120, 280, 520, 900 };
                for (int i = 0; i < delays.Length && !_disposing; i++)
                {
                    Thread.Sleep(delays[i]);
                    try
                    {
                        MediaSessionSnapshot active;
                        int activeIdx;
                        var players = MultiPlayerMediaController.QueryAllPlayers(_config.prefer_music_players, out active, out activeIdx);
                        if (players != null && players.Count > 0 && active != null && active.NativeSession != null)
                        {
                            lock (_stateLock)
                            {
                                _allPlayers = players;
                                _currentMedia = active;
                                _currentPlayerIdx = activeIdx;
                            }
                            _bgStateDirty = true;
                            _bgWakeEvent.Set();
                            if (IsHandleCreated && !_disposing)
                            {
                                try { BeginInvoke((MethodInvoker)delegate { WakeRenderLoop(); RenderLayeredFrame(); }); } catch { }
                            }
                            if (active.IsPlaying) break;
                        }
                    }
                    catch { }
                }
            });
        }

        private void SelectActivePlayerImmediate(string targetAppId, bool cycleNext)
        {
            MediaSessionSnapshot chosen = null;
            int chosenIdx = 0;
            lock (_stateLock)
            {
                if (_allPlayers == null || _allPlayers.Count == 0) return;
                if (cycleNext)
                {
                    string curAppId = _currentMedia != null ? _currentMedia.AppId : null;
                    string nextAppId = MultiPlayerMediaController.CycleNextPlayer(_allPlayers, curAppId);
                    for (int i = 0; i < _allPlayers.Count; i++)
                    {
                        if (string.Equals(_allPlayers[i].AppId, nextAppId, StringComparison.OrdinalIgnoreCase))
                        {
                            chosenIdx = i;
                            chosen = _allPlayers[i];
                            break;
                        }
                    }
                    if (chosen == null)
                    {
                        chosenIdx = (_currentPlayerIdx + 1) % _allPlayers.Count;
                        chosen = _allPlayers[chosenIdx];
                        MultiPlayerMediaController.SelectPlayerByAppId(chosen.AppId);
                    }
                }
                else if (!string.IsNullOrEmpty(targetAppId))
                {
                    MultiPlayerMediaController.SelectPlayerByAppId(targetAppId);
                    for (int i = 0; i < _allPlayers.Count; i++)
                    {
                        if (string.Equals(_allPlayers[i].AppId, targetAppId, StringComparison.OrdinalIgnoreCase))
                        {
                            chosenIdx = i;
                            chosen = _allPlayers[i];
                            break;
                        }
                    }
                }
                if (chosen == null) return;
                _currentPlayerIdx = chosenIdx;
                _currentMedia = chosen;
            }

            _optimisticPlayStateUntilTick = 0;
            int switchGen = Interlocked.Increment(ref _likeActionGeneration);
            PlayerFavoriteEngine.NotifyLatestGeneration(switchGen);
            _lastLikeSyncSig = chosen.AppId + "::" + chosen.Title + "::" + chosen.Artist;
            _lastLikeSyncTick = Environment.TickCount;

            if (chosen.CoverBitmap == null)
                MultiPlayerMediaController.MarkSessionPropsDirty(chosen.AppId);
            MultiPlayerMediaController.AttachOrQueueCoverArtAsync(chosen, true, false);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { _audio.RefreshMusicVolume(chosen.AppId); } catch { }
                _bgStateDirty = true;
                if (IsHandleCreated && !_disposing)
                {
                    try { BeginInvoke((MethodInvoker)delegate { WakeRenderLoop(); RenderLayeredFrame(); }); } catch { }
                }
            });

            string tk = PlayerFavoriteEngine.BuildTrackKey(chosen);
            ResetLikeDisplayForTrackTransition(tk);
            if (!string.IsNullOrEmpty(tk) && !_hiddenByFullscreen)
            {
                ScheduleTrackFavoriteVerificationPasses(tk, switchGen);
            }

            _forceImmediatePoll = true;
            _bgStateDirty = true;
            _bgWakeEvent.Set();
            WakeRenderLoop();
            RenderLayeredFrame();
        }

        private void ExecuteOpenPlayerButtonAction(Point fallbackMenuScreenPt)
        {
            MediaSessionSnapshot snap;
            bool hasLiveSession;
            lock (_stateLock)
            {
                snap = _currentMedia;
                hasLiveSession = (_allPlayers != null && _allPlayers.Count > 0 && snap != null && snap.NativeSession != null);
            }

            if (hasLiveSession)
            {
                MultiPlayerMediaController.ActivatePlayerWindowAsync(snap);
                _isHovered = false;
                CollapseToIdle();
                return;
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    IntPtr openWinHwnd;
                    var runningP = InstalledMusicPlayerDiscovery.FindAlreadyRunningPlayer(_config, out openWinHwnd);
                    if (runningP != null)
                    {
                        InstalledMusicPlayerDiscovery.BringRunningPlayerToFrontAsync(runningP, openWinHwnd);
                        BeginInvoke((MethodInvoker)delegate
                        {
                            _isHovered = false;
                            CollapseToIdle();
                        });
                        return;
                    }

                    var defP = InstalledMusicPlayerDiscovery.ResolveDefaultPlayer(_config);
                    if (defP != null)
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            _currentMedia.DisplayAppName = defP.DisplayName;
                            _currentMedia.Title = "Запуск " + defP.DisplayName + "...";
                            _currentMedia.Artist = "Открытие окна плеера";
                            _isHovered = false;
                            CollapseToIdle();
                            RenderLayeredFrame();
                        });
                        InstalledMusicPlayerDiscovery.LaunchOrOpenPlayerNormalAsync(defP, _config, () =>
                        {
                            _bgStateDirty = true;
                            _bgWakeEvent.Set();
                            WakeRenderLoop();
                            TriggerFastMediaSessionBurstRefresh();
                        });
                        return;
                    }

                    var discList = InstalledMusicPlayerDiscovery.DiscoverPlayers(_config, false);
                    BeginInvoke((MethodInvoker)delegate { ShowDiscoveredPlayersContextMenu(discList, "open", fallbackMenuScreenPt); });
                }
                catch (Exception ex)
                {
                    PlayerFavoriteEngine.LogPlayerOpen("ExecuteOpenPlayerButton EXCEPTION: " + ex.Message);
                }
            });
        }

        private void LaunchDiscoveredPlayerWithFeedback(DiscoveredMusicPlayer p, string cmd, bool alreadyOpenWindow = false)
        {
            if (p == null) return;
            if (cmd == "open")
            {
                _currentMedia.DisplayAppName = p.DisplayName;
                _currentMedia.Title = alreadyOpenWindow ? p.DisplayName : ("Запуск " + p.DisplayName + "...");
                _currentMedia.Artist = "Открытие окна плеера";
                RenderLayeredFrame();
                if (alreadyOpenWindow)
                {
                    InstalledMusicPlayerDiscovery.BringRunningPlayerToFrontAsync(p, IntPtr.Zero);
                }
                else
                {
                    InstalledMusicPlayerDiscovery.LaunchOrOpenPlayerNormalAsync(p, _config, () =>
                    {
                        _bgStateDirty = true;
                        _bgWakeEvent.Set();
                        WakeRenderLoop();
                        TriggerFastMediaSessionBurstRefresh();
                    });
                }
                return;
            }
            _currentMedia.DisplayAppName = p.DisplayName;
            _currentMedia.Title = alreadyOpenWindow ? p.DisplayName : ("Запуск " + p.DisplayName + "...");
            _currentMedia.Artist = alreadyOpenWindow ? "Запуск воспроизведения..." : "Автостарт воспроизведения";
            if (cmd == "play") _currentMedia.IsPlaying = true;
            RenderLayeredFrame();
            InstalledMusicPlayerDiscovery.LaunchPlayerAndAutoPlayAsync(p, _config, _audio, cmd, () =>
            {
                _bgStateDirty = true;
                _bgWakeEvent.Set();
                WakeRenderLoop();
                TriggerFastMediaSessionBurstRefresh();
            });
        }

        private void HandleInactiveMediaButtonOrPrompt(string cmd, Point screenPt, bool forceShowMenu)
        {
            if (!forceShowMenu)
            {
                // Non-blocking background check & minimized launch so UI thread never stalls on EnumWindows / Registry!
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        IntPtr openWinHwnd;
                        var runningP = InstalledMusicPlayerDiscovery.FindAlreadyRunningPlayer(_config, out openWinHwnd);
                        if (runningP != null)
                        {
                            bool isOpen = openWinHwnd != IntPtr.Zero;
                            BeginInvoke((MethodInvoker)delegate { LaunchDiscoveredPlayerWithFeedback(runningP, cmd, isOpen); });
                            return;
                        }

                        var defP = InstalledMusicPlayerDiscovery.ResolveDefaultPlayer(_config);
                        if (defP != null)
                        {
                            BeginInvoke((MethodInvoker)delegate { LaunchDiscoveredPlayerWithFeedback(defP, cmd, false); });
                            return;
                        }

                        var discList = InstalledMusicPlayerDiscovery.DiscoverPlayers(_config, false);
                        BeginInvoke((MethodInvoker)delegate { ShowDiscoveredPlayersContextMenu(discList, cmd, screenPt); });
                    }
                    catch { }
                });
                return;
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var discList = InstalledMusicPlayerDiscovery.DiscoverPlayers(_config, false);
                    BeginInvoke((MethodInvoker)delegate { ShowDiscoveredPlayersContextMenu(discList, cmd, screenPt); });
                }
                catch { }
            });
        }

        private void ShowDiscoveredPlayersContextMenu(List<DiscoveredMusicPlayer> discovered, string cmd, Point screenPt)
        {
            if (discovered == null || _disposing) return;
            var menu = new IslandContextMenuForm();
            menu.AddHeader("Нет активной сессии — открыть плеер");
            menu.AddSeparator();

            bool addedLocal = false;
            bool addedWebSep = false;
            foreach (var dp in discovered)
            {
                var cap = dp;
                if (cap.IsWebFallback && addedLocal && !addedWebSep)
                {
                    addedWebSep = true;
                    menu.AddSeparator();
                }
                if (!cap.IsWebFallback) addedLocal = true;

                string title = cap.DisplayName + (cap.IsLastUsed ? "  ·  недавний" : "");
                Bitmap ico = !string.IsNullOrEmpty(cap.IconSourcePath) ? GetAppIconBitmap(cap.IconSourcePath) : null;
                string fallbackGlyph = cap.IsLastUsed ? "star" : (cap.IsWebFallback ? "web" : "note");
                menu.AddItem(title, () => LaunchDiscoveredPlayerWithFeedback(cap, cmd), false, fallbackGlyph, ico, false, cap.IsLastUsed);
            }

            menu.AddSeparator();
            menu.AddSubmenu("Запускать по умолчанию без вопроса", sub =>
            {
                sub.AddItem("Всегда показывать это меню", () =>
                {
                    _config.default_music_player_id = "";
                    ConfigManager.Save(_config);
                }, false, null, null, string.IsNullOrEmpty(_config.default_music_player_id));
                sub.AddSeparator();
                foreach (var dp2 in discovered)
                {
                    var cap2 = dp2;
                    sub.AddItem(cap2.DisplayName + " (запустить сейчас)", () =>
                    {
                        _config.default_music_player_id = cap2.Id;
                        ConfigManager.Save(_config);
                        LaunchDiscoveredPlayerWithFeedback(cap2, cmd);
                    }, false, null, null, string.Equals(_config.default_music_player_id, cap2.Id, StringComparison.OrdinalIgnoreCase));
                }
            }, "gear");

            ShowTrackedContextMenu(menu, screenPt);
        }

        private void ShowPlayerSelectionMenu(Point screenPt)
        {
            if (_allPlayers == null || _allPlayers.Count == 0 || _currentMedia == null || _currentMedia.NativeSession == null)
            {
                HandleInactiveMediaButtonOrPrompt("play", screenPt, true);
                return;
            }

            var menu = new IslandContextMenuForm();
            menu.AddItem("Открыть окно текущего плеера (" + _currentMedia.DisplayAppName + ")", () =>
            {
                MultiPlayerMediaController.ActivatePlayerWindowAsync(_currentMedia);
            }, false, "open");
            menu.AddSeparator();
            menu.AddHeader("Активные плееры");

            foreach (var p in _allPlayers)
            {
                var playerSnap = p;
                string label = playerSnap.DisplayAppName + " — " + playerSnap.Title;
                bool isCur = string.Equals(playerSnap.AppId, _currentMedia.AppId, StringComparison.OrdinalIgnoreCase);
                menu.AddItem(label, () =>
                {
                    SelectActivePlayerImmediate(playerSnap.AppId, false);
                }, false, playerSnap.IsPlaying ? "play" : "pause", null, isCur, isCur);
            }
            menu.AddSeparator();
            menu.AddItem("Запустить другой плеер...", () => HandleInactiveMediaButtonOrPrompt("play", screenPt, true), false, "plus");
            ShowTrackedContextMenu(menu, screenPt);
        }

        private void BeginInlineVolumeInput(bool isMusic)
        {
            if (_volInputBox == null)
            {
                _volInputBox = new TextBox
                {
                    Visible = false,
                    BorderStyle = BorderStyle.None,
                    BackColor = Color.FromArgb(24, 27, 36),
                    ForeColor = Color.White,
                    Font = new Font("Consolas", 11f, FontStyle.Bold, GraphicsUnit.Pixel),
                    TextAlign = HorizontalAlignment.Center,
                    MaxLength = 3
                };
                _volInputBox.KeyPress += (s, e) =>
                {
                    if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true;
                };
                _volInputBox.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitInlineVolumeInput(true); }
                    else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CommitInlineVolumeInput(false); }
                };
                _volInputBox.LostFocus += (s, e) => CommitInlineVolumeInput(true);
                Controls.Add(_volInputBox);
            }

            RectangleF rc = isMusic ? _rcMusicVolPctLabel : _rcVolPctLabel;
            if (rc.Width <= 4) return;
            _volInputIsMusic = isMusic;
            int curVal = isMusic ? _audio.LastMusicVolume : _audio.LastVolume;
            _volInputBox.Text = curVal.ToString();
            _volInputBox.SetBounds(
                (int)Math.Round(rc.X),
                (int)Math.Round(rc.Y + Math.Max(2f, (rc.Height - 16f) * 0.5f)),
                Math.Max(28, (int)Math.Round(rc.Width)),
                16);
            Interlocked.Increment(ref _ownDialogOrMenuDepth);
            _collapseTimer.Stop();
            _volInputBox.Visible = true;
            _volInputBox.BringToFront();
            NativeWin32.ForceForegroundWindow(Handle);
            _volInputBox.Focus();
            _volInputBox.SelectAll();
        }

        private void CommitInlineVolumeInput(bool apply)
        {
            if (_volInputCommitting || _volInputBox == null || !_volInputBox.Visible) return;
            _volInputCommitting = true;
            try
            {
                string raw = (_volInputBox.Text ?? "").Trim();
                _volInputBox.Visible = false;
                if (Interlocked.Decrement(ref _ownDialogOrMenuDepth) < 0)
                    Interlocked.Exchange(ref _ownDialogOrMenuDepth, 0);

                if (apply)
                {
                    int parsed;
                    if (int.TryParse(raw, out parsed))
                    {
                        parsed = Math.Max(0, Math.Min(100, parsed));
                        if (_volInputIsMusic)
                        {
                            _displayMusicVolume = parsed;
                            _audio.SetMusicVolume(parsed, _currentMedia.AppId);
                            _displayMusicVolume = -1;
                        }
                        else
                        {
                            _displayVolume = parsed;
                            _audio.SetVolume(parsed);
                            _displayVolume = -1;
                        }
                        RenderLayeredFrame();
                    }
                }
                if (!_isHovered && _mode == IslandMode.Expanded)
                {
                    _collapseTimer.Interval = Math.Max(180, _config.collapse_delay_ms);
                    _collapseTimer.Start();
                }
            }
            finally
            {
                _volInputCommitting = false;
            }
        }

        private void UpdateVolumeFromCursor(float x)
        {
            if (_rcVolSlider.Width <= 0) return;
            float ratio = Math.Max(0f, Math.Min(1f, (x - _rcVolSlider.X) / _rcVolSlider.Width));
            int newVol = (int)Math.Round(ratio * 100f);
            _displayVolume = newVol;  // Instant visual feedback
            _audio.SetVolume(newVol); // Non-blocking MTA queue (0ms)
            RenderDragThrottled();
        }

        protected override void OnDragEnter(DragEventArgs drgevent)
        {
            base.OnDragEnter(drgevent);
            if (drgevent.Data.GetDataPresent(DataFormats.FileDrop) || drgevent.Data.GetDataPresent(DataFormats.Text))
            {
                drgevent.Effect = DragDropEffects.Copy;
                ExpandIsland();
            }
        }

        protected override void OnDragDrop(DragEventArgs drgevent)
        {
            base.OnDragDrop(drgevent);
            if (drgevent.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])drgevent.Data.GetData(DataFormats.FileDrop);
                if (files != null)
                {
                    foreach (string f in files)
                    {
                        if (string.IsNullOrWhiteSpace(f)) continue;
                        string ext = Path.GetExtension(f).ToLowerInvariant();
                        if (Directory.Exists(f) || ext == ".exe" || ext == ".lnk" || ext == ".url" || ext == ".bat" || ext == ".cmd")
                            PinTargetToDock(f);
                        else if (File.Exists(f) && !_dropzoneFiles.Contains(f))
                            _dropzoneFiles.Add(f);
                    }
                }
            }
            else if (drgevent.Data.GetDataPresent(DataFormats.Text))
            {
                string txt = (drgevent.Data.GetData(DataFormats.Text) as string ?? "").Trim();
                if (txt.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || txt.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    PinTargetToDock(txt);
            }
            RenderLayeredFrame();
        }

        private string CurrentTrackFavoriteKey()
        {
            MediaSessionSnapshot snap;
            lock (_stateLock) { snap = _currentMedia; }
            return PlayerFavoriteEngine.BuildTrackKey(snap);
        }

        private void ResetLikeDisplayForTrackTransition(string newTrackKey)
        {
            _pendingPassiveUnlikeKey = "";
            _pendingPassiveUnlikeFirstTick = 0;
            _lastLoggedCacheFallbackKey = "";
            _lastConfirmedTrackKey = "";
            _trackLikePendingKey = newTrackKey ?? "";
            _trackLikePendingUntilTick = string.IsNullOrEmpty(newTrackKey) ? 0 : (Environment.TickCount + 950);
            if (!string.IsNullOrEmpty(newTrackKey))
            {
                lock (_likeCacheLock)
                {
                    _sessionLikedByTrack.Remove(newTrackKey);
                }
            }
        }

        private void ScheduleTrackFavoriteVerificationPasses(string expectedKey, int settleGen)
        {
            if (string.IsNullOrEmpty(expectedKey)) return;
            ThreadPool.QueueUserWorkItem(__ =>
            {
                // Pass 0 (+400ms): initial fast IA2/UIA read after player redraws button for the new track.
                // Pass 1 (+850ms = ~1250ms total): mandatory verification if Pass 0 returned false or Unknown.
                // Pass 2 (+900ms = ~2150ms total): late DOM settle retry if still not definitively confirmed!
                int[] passSleeps = new int[] { 400, 850, 900 };
                for (int pIdx = 0; pIdx < passSleeps.Length; pIdx++)
                {
                    Thread.Sleep(passSleeps[pIdx]);
                    if (_disposing || Volatile.Read(ref _likeActionGeneration) != settleGen) return;

                    if (pIdx > 0)
                    {
                        bool hasSessionVal;
                        bool sessionVal;
                        lock (_likeCacheLock)
                        {
                            hasSessionVal = _sessionLikedByTrack.TryGetValue(expectedKey, out sessionVal);
                        }
                        if (hasSessionVal && sessionVal) return; // Already confirmed true by player!
                        if (pIdx == 2 && string.Equals(_lastConfirmedTrackKey, expectedKey, StringComparison.OrdinalIgnoreCase)) return;
                    }

                    MediaSessionSnapshot latestSnap;
                    lock (_stateLock) { latestSnap = _currentMedia; }
                    if (latestSnap == null || !string.Equals(PlayerFavoriteEngine.BuildTrackKey(latestSnap), expectedKey, StringComparison.OrdinalIgnoreCase))
                        return;

                    PlayerFavoriteEngine.RequestSyncStateAsync(
                        latestSnap,
                        settleGen,
                        ApplySyncedFavoriteResult,
                        forceImmediate: true,
                        provisionalFirstPass: (pIdx == 0));
                }
            });
        }

        private bool IsCurrentTrackLiked()
        {
            string key = CurrentTrackFavoriteKey();
            if (string.IsNullOrWhiteSpace(key))
                return false;

            lock (_likeCacheLock)
            {
                bool liveVal;
                if (_sessionLikedByTrack.TryGetValue(key, out liveVal))
                    return liveVal;
            }

            // Immediately after track change, keep heart cleanly reset until Pass 1 (~450ms) finishes
            if (string.Equals(key, _trackLikePendingKey, StringComparison.OrdinalIgnoreCase) &&
                unchecked(_trackLikePendingUntilTick - Environment.TickCount) > 0)
            {
                return false;
            }

            bool cachedLiked = false;
            lock (ConfigManager.SyncLock)
            {
                if (_config.liked_tracks != null)
                {
                    for (int i = 0; i < _config.liked_tracks.Count; i++)
                    {
                        if (string.Equals(_config.liked_tracks[i], key, StringComparison.OrdinalIgnoreCase))
                        {
                            cachedLiked = true;
                            break;
                        }
                    }
                }
            }
            if (!string.Equals(_lastLoggedCacheFallbackKey, key, StringComparison.OrdinalIgnoreCase))
            {
                _lastLoggedCacheFallbackKey = key;
                PlayerFavoriteEngine.LogDiagnosticPublic("STAGE:CACHE_FALLBACK", string.Format(
                    "Track='{0}' Source=Cache Status={1}", key, cachedLiked ? "true" : "false"));
            }
            return cachedLiked;
        }

        private void ApplySyncedFavoriteResult(PlayerFavoriteSyncResult res)
        {
            if (res == null || string.IsNullOrWhiteSpace(res.TrackKey) || _disposing) return;
            if (res.Generation < Volatile.Read(ref _likeActionGeneration)) return;

            if (InvokeRequired)
            {
                try { BeginInvoke((MethodInvoker)delegate { ApplySyncedFavoriteResult(res); }); } catch { }
                return;
            }
            if (res.Generation < Volatile.Read(ref _likeActionGeneration)) return;

            string activeKey = CurrentTrackFavoriteKey();
            if (string.IsNullOrEmpty(activeKey) || !string.Equals(activeKey, res.TrackKey, StringComparison.OrdinalIgnoreCase))
                return;

            // Unknown / deferred DOM / minimized scan failure: NEVER write false to cache or overwrite liked_tracks!
            if (!res.SyncedFromPlayer && res.PlayerSupported)
            {
                if (string.Equals(_trackLikePendingKey, res.TrackKey, StringComparison.OrdinalIgnoreCase))
                {
                    _trackLikePendingKey = "";
                    _trackLikePendingUntilTick = 0;
                    RenderLayeredFrame();
                }
                return;
            }

            if (string.Equals(_trackLikePendingKey, res.TrackKey, StringComparison.OrdinalIgnoreCase))
            {
                _trackLikePendingKey = "";
                _trackLikePendingUntilTick = 0;
            }

            bool wasKnownLiked = false;
            lock (_likeCacheLock)
            {
                bool prevSessionVal;
                if (_sessionLikedByTrack.TryGetValue(res.TrackKey, out prevSessionVal) && prevSessionVal)
                    wasKnownLiked = true;
            }
            if (!wasKnownLiked)
            {
                lock (ConfigManager.SyncLock)
                {
                    if (_config.liked_tracks == null) _config.liked_tracks = new List<string>();
                    for (int i = 0; i < _config.liked_tracks.Count; i++)
                    {
                        if (string.Equals(_config.liked_tracks[i], res.TrackKey, StringComparison.OrdinalIgnoreCase))
                        {
                            wasKnownLiked = true;
                            break;
                        }
                    }
                }
            }

            // Race-condition & cache wipe guard on passive 'false' reads:
            // 1) Provisional Pass 0 (+450ms after track change): Electron/React often flips Heart to true slightly after SMTC updates;
            //    never wipe a known-liked track on Pass 0, and always let Pass 1 (+850ms) confirm false!
            // 2) For any already-liked track, require TWO consecutive passive 'false' reads >= 500ms apart
            //    before removing from _sessionLikedByTrack / _config.liked_tracks (manual user clicks inside player confirm in ~650ms!).
            if (!res.IsToggleResult && !res.IsLiked)
            {
                if (res.IsProvisionalFirstPass)
                {
                    if (wasKnownLiked)
                    {
                        RenderLayeredFrame();
                        return;
                    }

                    bool provChanged = false;
                    lock (_likeCacheLock)
                    {
                        bool prevV;
                        if (!_sessionLikedByTrack.TryGetValue(res.TrackKey, out prevV) || prevV)
                        {
                            _sessionLikedByTrack[res.TrackKey] = false;
                            provChanged = true;
                        }
                    }
                    if (provChanged) RenderLayeredFrame();
                    return;
                }

                if (wasKnownLiked)
                {
                    int nowTick = Environment.TickCount;
                    bool samePending = string.Equals(_pendingPassiveUnlikeKey, res.TrackKey, StringComparison.OrdinalIgnoreCase) &&
                                       _pendingPassiveUnlikeFirstTick != 0;
                    int elapsed = samePending ? unchecked(nowTick - _pendingPassiveUnlikeFirstTick) : -1;
                    if (samePending && elapsed >= 0 && elapsed < 350)
                    {
                        // Confirmation check is already in flight — do NOT reset timer or spawn duplicate threads!
                        return;
                    }
                    bool hasPendingConfirm = samePending && elapsed >= 350 && elapsed <= 7500;
                    if (!hasPendingConfirm)
                    {
                        _pendingPassiveUnlikeKey = res.TrackKey;
                        _pendingPassiveUnlikeFirstTick = nowTick;
                        int confirmGen = res.Generation;
                        string confirmKey = res.TrackKey;
                        ThreadPool.QueueUserWorkItem(_ =>
                        {
                            Thread.Sleep(420);
                            if (_disposing || Volatile.Read(ref _likeActionGeneration) != confirmGen) return;
                            MediaSessionSnapshot curSnap;
                            lock (_stateLock) { curSnap = _currentMedia; }
                            if (curSnap != null && string.Equals(PlayerFavoriteEngine.BuildTrackKey(curSnap), confirmKey, StringComparison.OrdinalIgnoreCase))
                            {
                                PlayerFavoriteEngine.RequestSyncStateAsync(curSnap, confirmGen, ApplySyncedFavoriteResult, true, false);
                            }
                        });
                        return;
                    }
                }
            }

            _pendingPassiveUnlikeKey = "";
            _pendingPassiveUnlikeFirstTick = 0;
            _lastConfirmedTrackKey = res.TrackKey;

            bool uiChanged = false;
            lock (_likeCacheLock)
            {
                bool prevVal;
                if (!_sessionLikedByTrack.TryGetValue(res.TrackKey, out prevVal) || prevVal != res.IsLiked)
                {
                    _sessionLikedByTrack[res.TrackKey] = res.IsLiked;
                    uiChanged = true;
                }
            }

            bool cfgChanged = false;
            lock (ConfigManager.SyncLock)
            {
                if (_config.liked_tracks == null) _config.liked_tracks = new List<string>();
                if (res.IsLiked)
                {
                    bool exists = false;
                    foreach (string s in _config.liked_tracks)
                        if (string.Equals(s, res.TrackKey, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                    if (!exists) { _config.liked_tracks.Add(res.TrackKey); cfgChanged = true; }
                }
                else
                {
                    for (int i = _config.liked_tracks.Count - 1; i >= 0; i--)
                        if (string.Equals(_config.liked_tracks[i], res.TrackKey, StringComparison.OrdinalIgnoreCase))
                        { _config.liked_tracks.RemoveAt(i); cfgChanged = true; }
                }
            }

            if (cfgChanged) ConfigManager.Save(_config);
            if (uiChanged || cfgChanged) RenderLayeredFrame();
        }

        private void ToggleCurrentTrackFavorite()
        {
            _pendingPassiveUnlikeKey = "";
            _pendingPassiveUnlikeFirstTick = 0;
            _trackLikePendingKey = "";
            _trackLikePendingUntilTick = 0;
            MediaSessionSnapshot snapNow;
            lock (_stateLock) { snapNow = _currentMedia; }
            string key = PlayerFavoriteEngine.BuildTrackKey(snapNow);
            if (string.IsNullOrWhiteSpace(key)) return;

            bool wasLiked = IsCurrentTrackLiked();
            bool targetLiked = !wasLiked;
            int gen = Interlocked.Increment(ref _likeActionGeneration);
            PlayerFavoriteEngine.NotifyLatestGeneration(gen);

            lock (_likeCacheLock)
            {
                _sessionLikedByTrack[key] = targetLiked;
            }

            lock (ConfigManager.SyncLock)
            {
                if (_config.liked_tracks == null) _config.liked_tracks = new List<string>();
                if (!targetLiked)
                {
                    for (int i = _config.liked_tracks.Count - 1; i >= 0; i--)
                        if (string.Equals(_config.liked_tracks[i], key, StringComparison.OrdinalIgnoreCase))
                            _config.liked_tracks.RemoveAt(i);
                }
                else
                {
                    bool exists = false;
                    foreach (string s in _config.liked_tracks)
                        if (string.Equals(s, key, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                    if (!exists) _config.liked_tracks.Add(key);
                }
            }

            ConfigManager.Save(_config);
            RenderLayeredFrame();
            PlayerFavoriteEngine.RequestToggleFavoriteAsync(snapNow, targetLiked, gen, ApplySyncedFavoriteResult);
        }

        private void PromptAddAppViaExplorer()
        {
            Interlocked.Increment(ref _ownDialogOrMenuDepth);
            try
            {
                using (var ofd = new OpenFileDialog())
                {
                    ofd.Title = "Выберите программу (.exe / .lnk) для добавления в Dynamic Island";
                    ofd.Filter = "Программы и ярлыки (*.exe;*.lnk;*.bat;*.cmd;*.url)|*.exe;*.lnk;*.bat;*.cmd;*.url|Все файлы (*.*)|*.*";
                    ofd.Multiselect = true;
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                    {
                        foreach (string file in ofd.FileNames)
                        {
                            if (!string.IsNullOrWhiteSpace(file) && File.Exists(file))
                                PinTargetToDock(file);
                        }
                        RenderLayeredFrame();
                    }
                }
            }
            finally
            {
                if (Interlocked.Decrement(ref _ownDialogOrMenuDepth) < 0)
                    Interlocked.Exchange(ref _ownDialogOrMenuDepth, 0);
                AssertIslandTopMostSafe(true, false);
            }
        }

        private void PinTargetToDock(string targetPath)
        {
            foreach (var item in _config.pinned_apps)
                if (string.Equals(item.target_path, targetPath, StringComparison.OrdinalIgnoreCase)) return;
            string name = targetPath.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? "WebLink" : Path.GetFileNameWithoutExtension(targetPath);
            if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileName(targetPath);
            _config.pinned_apps.Add(new PinnedAppItem { name = string.IsNullOrWhiteSpace(name) ? "App" : name, target_path = targetPath, kind = Directory.Exists(targetPath) ? "folder" : "app" });
            ConfigManager.Save(_config);
        }

        private void LaunchPinnedApp(PinnedAppItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.target_path)) return;
            string target = item.target_path;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { using (Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })) { } } catch { }
            });
        }

        private void ShowDockContextMenu(PinnedAppItem item, Point screenPt)
        {
            var menu = new IslandContextMenuForm();
            menu.AddItem("Запустить " + item.name, () => LaunchPinnedApp(item), false, "play");
            int idx = _config.pinned_apps.FindIndex(x => string.Equals(x.target_path, item.target_path, StringComparison.OrdinalIgnoreCase));
            if (_config.pinned_apps.Count > 1 && idx >= 0)
            {
                menu.AddItem("Переместить левее", () =>
                {
                    int cur = _config.pinned_apps.FindIndex(x => string.Equals(x.target_path, item.target_path, StringComparison.OrdinalIgnoreCase));
                    int n = _config.pinned_apps.Count;
                    if (cur >= 0 && n > 1)
                    {
                        int dst = (cur - 1 + n) % n;
                        var mv = _config.pinned_apps[cur];
                        _config.pinned_apps[cur] = _config.pinned_apps[dst];
                        _config.pinned_apps[dst] = mv;
                        ConfigManager.Save(_config);
                        RenderLayeredFrame();
                    }
                });
                menu.AddItem("Переместить правее", () =>
                {
                    int cur = _config.pinned_apps.FindIndex(x => string.Equals(x.target_path, item.target_path, StringComparison.OrdinalIgnoreCase));
                    int n = _config.pinned_apps.Count;
                    if (cur >= 0 && n > 1)
                    {
                        int dst = (cur + 1) % n;
                        var mv = _config.pinned_apps[cur];
                        _config.pinned_apps[cur] = _config.pinned_apps[dst];
                        _config.pinned_apps[dst] = mv;
                        ConfigManager.Save(_config);
                        RenderLayeredFrame();
                    }
                });
            }
            menu.AddSeparator();
            menu.AddItem("Открепить из дока", () =>
            {
                _config.pinned_apps.RemoveAll(x => string.Equals(x.target_path, item.target_path, StringComparison.OrdinalIgnoreCase));
                ConfigManager.Save(_config);
                RenderLayeredFrame();
            }, isDestructive: true);

            ShowTrackedContextMenu(menu, screenPt);
        }

        public void ShowUpdateDialog(bool manual, IWin32Window owner)
        {
            if (_updateDialog != null && !_updateDialog.IsDisposed)
            {
                if (manual && !_updater.IsDownloading && !_updater.IsChecking)
                    _updater.CheckForUpdatesAsync(_config, true);
                try { _updateDialog.Activate(); } catch { }
                return;
            }
            if (manual && !_updater.IsDownloading && !_updater.IsChecking)
                _updater.CheckForUpdatesAsync(_config, true);

            var dlg = new UpdateDialogForm(_updater, _config, !manual);
            _updateDialog = dlg;
            dlg.FormClosed += delegate
            {
                _updateDialog = null;
                AssertIslandTopMostSafe(true, false);
            };
            if (manual)
            {
                Interlocked.Increment(ref _ownDialogOrMenuDepth);
                try { dlg.ShowDialog(owner ?? this); }
                finally
                {
                    if (Interlocked.Decrement(ref _ownDialogOrMenuDepth) < 0)
                        Interlocked.Exchange(ref _ownDialogOrMenuDepth, 0);
                    AssertIslandTopMostSafe(true, false);
                }
            }
            else
            {
                dlg.Show();
            }
        }

        public void OpenSettingsDialog()
        {
            Interlocked.Increment(ref _ownDialogOrMenuDepth);
            try
            {
                using (var dlg = new SettingsForm(_config))
                {
                    dlg.SettingsSaved += () =>
                    {
                        _bgEngine.EnsureLoaded(_config.custom_bg_path);
                        EnsureCachedFonts();
                        _collapseTimer.Interval = Math.Max(100, _config.collapse_delay_ms);
                        if (_mode == IslandMode.Expanded) GetEffectiveExpandedBounds(out _curW, out _curH);
                        else GetEffectiveIdleBounds(out _curW, out _curH);
                        _targetW = _curW;
                        _targetH = _curH;
                        PositionOnMonitor(_config.monitor_index);
                        _bgWakeEvent.Set();
                        WakeRenderLoop();
                        RenderLayeredFrame();
                    };
                    dlg.Updater = _updater;
                    dlg.ManualUpdateCheckRequested += () => ShowUpdateDialog(true, dlg);
                    dlg.ShowDialog(this);
                }
            }
            finally
            {
                if (Interlocked.Decrement(ref _ownDialogOrMenuDepth) < 0)
                    Interlocked.Exchange(ref _ownDialogOrMenuDepth, 0);
                AssertIslandTopMostSafe(true, false);
            }
        }

        private void PrewarmPinnedAppIconsAsync()
        {
            if (_config == null || _config.pinned_apps == null || _config.pinned_apps.Count == 0) return;
            var paths = new List<string>(_config.pinned_apps.Count);
            for (int i = 0; i < _config.pinned_apps.Count; i++)
            {
                string p = _config.pinned_apps[i].target_path;
                if (!string.IsNullOrWhiteSpace(p)) paths.Add(p);
            }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                for (int i = 0; i < paths.Count && !_disposing; i++)
                    LoadAppIconSyncToCache(paths[i]);
                if (!_disposing && IsHandleCreated)
                {
                    _bgStateDirty = true;
                    WakeRenderLoop();
                }
            });
        }

        private void LoadAppIconSyncToCache(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            lock (_iconLock)
            {
                if (_iconCache.ContainsKey(path)) return;
            }
            Bitmap bmp = null;
            try
            {
                if (!path.StartsWith("http", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                {
                    using (Icon ico = Icon.ExtractAssociatedIcon(path))
                    {
                        if (ico != null)
                        {
                            bmp = new Bitmap(22, 22, PixelFormat.Format32bppPArgb);
                            using (Graphics g = Graphics.FromImage(bmp))
                            {
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.DrawIcon(ico, new Rectangle(0, 0, 22, 22));
                            }
                        }
                    }
                }
            }
            catch { }
            lock (_iconLock)
            {
                if (_iconCache.Count >= 64)
                {
                    foreach (var kv in _iconCache)
                    {
                        if (kv.Value != null) { try { kv.Value.Dispose(); } catch { } }
                    }
                    _iconCache.Clear();
                }
                _iconCache[path] = bmp;
                _iconPending.Remove(path);
            }
        }

        private Bitmap GetAppIconBitmap(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            bool shouldQueue = false;
            lock (_iconLock)
            {
                Bitmap cached;
                if (_iconCache.TryGetValue(path, out cached))
                    return cached;
                if (!_iconPending.Contains(path))
                {
                    _iconPending.Add(path);
                    shouldQueue = true;
                }
            }
            if (shouldQueue)
            {
                string pathCopy = path;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    LoadAppIconSyncToCache(pathCopy);
                    if (!_disposing && IsHandleCreated)
                    {
                        _bgStateDirty = true;
                        WakeRenderLoop();
                    }
                });
            }
            return null;
        }        // ---------------------------------------------------------------------
        // Apple Modern Minimalism Bento Renderer (Vector Icons + Zero-Copy DIB)
        // ---------------------------------------------------------------------
        private void GetThemeAccentColors(int alpha, out Color c1, out Color c2)
        {
            ColorThemeUtils.ResolveIslandThemeAccents(_config.theme_preset, alpha, out c1, out c2);
        }

        private void GetEqualizerColors(int alpha, out Color eq1, out Color eq2)
        {
            int a = Math.Max(0, Math.Min(255, alpha));
            string mode = _config.eq_color_mode ?? "Градиент темы";
            if (mode == "Один цвет")
            {
                Color c = ColorThemeUtils.ParseHex(_config.eq_custom_color_hex, Color.FromArgb(34, 211, 238));
                eq1 = Color.FromArgb(a, c.R, c.G, c.B);
                eq2 = eq1;
                return;
            }
            if (mode == "Обложка трека")
            {
                if (_currentMedia != null && _currentMedia.HasCoverColors)
                {
                    eq1 = Color.FromArgb(a, _smoothCoverEq1.R, _smoothCoverEq1.G, _smoothCoverEq1.B);
                    eq2 = Color.FromArgb(a, _smoothCoverEq2.R, _smoothCoverEq2.G, _smoothCoverEq2.B);
                    return;
                }
            }
            GetThemeAccentColors(a, out eq1, out eq2);
        }

        private void GetExpandedEqualizerPalette(int alpha, out Color c1, out Color c2, out Color c3, out bool useThreeStops)
        {
            int a = Math.Max(0, Math.Min(255, alpha));
            string mode = _config.exp_eq_color_mode ?? "Градиент темы";
            useThreeStops = false;
            if (mode == "Один цвет")
            {
                Color p1 = ColorThemeUtils.ParseHex(_config.exp_eq_color1_hex, Color.FromArgb(34, 211, 238));
                c1 = Color.FromArgb(a, p1.R, p1.G, p1.B);
                c2 = c1; c3 = c1;
                return;
            }
            if (mode == "Градиент 2 цвета")
            {
                Color p1 = ColorThemeUtils.ParseHex(_config.exp_eq_color1_hex, Color.FromArgb(34, 211, 238));
                Color p2 = ColorThemeUtils.ParseHex(_config.exp_eq_color2_hex, Color.FromArgb(168, 85, 247));
                c1 = Color.FromArgb(a, p1.R, p1.G, p1.B);
                c2 = Color.FromArgb(a, p2.R, p2.G, p2.B);
                c3 = c2;
                return;
            }
            if (mode == "Градиент 3 цвета")
            {
                Color p1 = ColorThemeUtils.ParseHex(_config.exp_eq_color1_hex, Color.FromArgb(34, 211, 238));
                Color p2 = ColorThemeUtils.ParseHex(_config.exp_eq_color2_hex, Color.FromArgb(168, 85, 247));
                Color p3 = ColorThemeUtils.ParseHex(_config.exp_eq_color3_hex, Color.FromArgb(236, 72, 153));
                c1 = Color.FromArgb(a, p1.R, p1.G, p1.B);
                c2 = Color.FromArgb(a, p2.R, p2.G, p2.B);
                c3 = Color.FromArgb(a, p3.R, p3.G, p3.B);
                useThreeStops = true;
                return;
            }
            if (mode == "Обложка трека" && _currentMedia != null && _currentMedia.HasCoverColors)
            {
                c1 = Color.FromArgb(a, _smoothCoverEq1.R, _smoothCoverEq1.G, _smoothCoverEq1.B);
                c2 = Color.FromArgb(a, _smoothCoverEq2.R, _smoothCoverEq2.G, _smoothCoverEq2.B);
                c3 = Color.FromArgb(a, _smoothCoverEq3.R, _smoothCoverEq3.G, _smoothCoverEq3.B);
                useThreeStops = true;
                return;
            }
            GetThemeAccentColors(a, out c1, out c2);
            c3 = c2;
        }

        private RectangleF ApplyMicroInteraction(Graphics g, RectangleF rc, float cornerRadius, int alpha, Color accentCol, bool isCircle = false)
        {
            bool hovered = rc.Width > 0 && rc.Contains(_clientCursorPt);
            if (!hovered) return rc;

            bool pressed = _isMousePressed;
            RectangleF adj = pressed ? RectangleF.Inflate(rc, -1.2f, -1.2f) : rc;
            int glowA = (int)(alpha * (pressed ? 0.24f : 0.14f));
            int rimA = (int)(alpha * (pressed ? 0.60f : 0.38f));

            using (var hBr = new SolidBrush(Color.FromArgb(glowA, accentCol.R, accentCol.G, accentCol.B)))
            using (var hPen = new Pen(Color.FromArgb(rimA, accentCol.R, accentCol.G, accentCol.B), 1.0f))
            {
                if (isCircle)
                {
                    g.FillEllipse(hBr, adj);
                    g.DrawEllipse(hPen, adj);
                }
                else
                {
                    using (GraphicsPath hp = CreateRoundedRectPath(adj, cornerRadius))
                    {
                        g.FillPath(hBr, hp);
                        g.DrawPath(hPen, hp);
                    }
                }
            }
            return adj;
        }

        private static void DrawVectorCameraIcon(Graphics g, RectangleF rc, Color color)
        {
            float cx = rc.X + rc.Width * 0.5f;
            float cy = rc.Y + rc.Height * 0.5f + 0.5f;
            using (var pen = new Pen(color, 1.35f) { LineJoin = LineJoin.Round })
            {
                var body = new RectangleF(cx - 5.5f, cy - 3.6f, 11.0f, 7.6f);
                using (GraphicsPath bp = CreateRoundedRectPath(body, 2.0f))
                    g.DrawPath(pen, bp);
                g.DrawLine(pen, cx - 2.4f, cy - 5.0f, cx + 2.4f, cy - 5.0f);
                g.DrawEllipse(pen, cx - 2.2f, cy - 2.0f, 4.4f, 4.4f);
            }
        }

        private static void DrawVectorMoonIcon(Graphics g, RectangleF rc, Color color)
        {
            float cx = rc.X + rc.Width * 0.5f;
            float cy = rc.Y + rc.Height * 0.5f;
            using (var pen = new Pen(color, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawArc(pen, cx - 4.5f, cy - 4.5f, 9.0f, 9.0f, 45, 265);
                g.DrawArc(pen, cx - 1.8f, cy - 4.2f, 7.2f, 7.2f, 95, 185);
            }
        }

        private static void DrawVectorMusicNoteIcon(Graphics g, RectangleF rc, bool muted, Color color)
        {
            float cx = rc.X + rc.Width * 0.5f;
            float cy = rc.Y + rc.Height * 0.5f;
            using (var pen = new Pen(color, 1.35f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var br = new SolidBrush(color))
            {
                g.FillEllipse(br, cx - 4.6f, cy + 1.2f, 3.8f, 3.0f);
                g.FillEllipse(br, cx + 0.8f, cy + 0.2f, 3.8f, 3.0f);
                g.DrawLine(pen, cx - 1.1f, cy + 2.5f, cx - 1.1f, cy - 4.2f);
                g.DrawLine(pen, cx + 4.3f, cy + 1.5f, cx + 4.3f, cy - 5.0f);
                g.DrawLine(pen, cx - 1.1f, cy - 4.2f, cx + 4.3f, cy - 5.0f);
                if (muted)
                {
                    using (var sp = new Pen(Color.FromArgb(color.A, 255, 69, 58), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(sp, cx - 5.0f, cy - 4.5f, cx + 5.0f, cy + 4.5f);
                }
            }
        }

        private static GraphicsPath CreateRoundedRectPath(RectangleF rect, float radius)
        {
            float d = Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height));
            var path = new GraphicsPath();
            if (d <= 1f) { path.AddRectangle(rect); return path; }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void DrawVectorOpenExternalIcon(Graphics g, RectangleF rc, Color color)
        {
            float cx = rc.X + rc.Width * 0.5f;
            float cy = rc.Y + rc.Height * 0.5f;
            using (var pen = new Pen(color, 1.35f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                // Minimalist external-window frame (open top-right corner) + crisp diagonal arrow ↗
                PointF[] framePts = new PointF[]
                {
                    new PointF(cx - 0.6f, cy - 4.4f),
                    new PointF(cx - 3.6f, cy - 4.4f),
                    new PointF(cx - 4.6f, cy - 3.4f),
                    new PointF(cx - 4.6f, cy + 3.4f),
                    new PointF(cx - 3.6f, cy + 4.4f),
                    new PointF(cx + 3.4f, cy + 4.4f),
                    new PointF(cx + 4.4f, cy + 3.4f),
                    new PointF(cx + 4.4f, cy + 0.6f)
                };
                g.DrawLines(pen, framePts);

                float ax1 = cx - 0.8f, ay1 = cy + 0.8f;
                float ax2 = cx + 4.6f, ay2 = cy - 4.6f;
                g.DrawLine(pen, ax1, ay1, ax2, ay2);
                g.DrawLine(pen, ax2 - 3.4f, ay2, ax2, ay2);
                g.DrawLine(pen, ax2, ay2 + 3.4f, ax2, ay2);
            }
        }

        private static void DrawVectorPcMonitorIcon(Graphics g, RectangleF rc, bool muted, int volume, Color color, Color accentCol)
        {
            float cx = rc.X + rc.Width * 0.5f;
            float cy = rc.Y + rc.Height * 0.5f;
            bool isSilent = muted || volume <= 0;
            Color strokeCol = isSilent ? Color.FromArgb((int)(color.A * 0.62f), color.R, color.G, color.B) : color;

            using (var pen = new Pen(strokeCol, 1.35f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                var screenRc = new RectangleF(cx - 6.0f, cy - 5.2f, 12.0f, 8.0f);
                using (GraphicsPath sp = CreateRoundedRectPath(screenRc, 1.8f))
                    g.DrawPath(pen, sp);

                // Stand neck & base
                g.DrawLine(pen, cx, cy + 2.8f, cx, cy + 5.1f);
                g.DrawLine(pen, cx - 3.5f, cy + 5.2f, cx + 3.5f, cy + 5.2f);

                if (isSilent)
                {
                    using (var mutePen = new Pen(Color.FromArgb(color.A, 255, 69, 58), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(mutePen, cx - 5.2f, cy - 4.4f, cx + 5.2f, cy + 4.4f);
                }
                else
                {
                    float barRatio = Math.Max(0.18f, Math.Min(1f, volume / 100f));
                    float innerMaxW = 7.4f;
                    float fillW = innerMaxW * barRatio;
                    using (var barPen = new Pen(Color.FromArgb((int)(color.A * 0.85f), accentCol.R, accentCol.G, accentCol.B), 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLine(barPen, cx - 3.7f, cy + 0.5f, cx - 3.7f + fillW, cy + 0.5f);
                }
            }
        }

        private static void DrawVectorTransportIcon(Graphics g, RectangleF rc, string kind, Color color)
        {
            float cx = rc.X + rc.Width * 0.5f;
            float cy = rc.Y + rc.Height * 0.5f;
            using (var br = new SolidBrush(color))
            {
                if (kind == "play")
                {
                    PointF[] tri = new PointF[]
                    {
                        new PointF(cx - 3.2f, cy - 5.2f),
                        new PointF(cx + 5.4f, cy),
                        new PointF(cx - 3.2f, cy + 5.2f)
                    };
                    g.FillPolygon(br, tri);
                }
                else if (kind == "pause")
                {
                    g.FillRectangle(br, cx - 4.2f, cy - 5.0f, 2.8f, 10.0f);
                    g.FillRectangle(br, cx + 1.4f, cy - 5.0f, 2.8f, 10.0f);
                }
                else if (kind == "prev")
                {
                    g.FillRectangle(br, cx - 5.2f, cy - 4.2f, 1.8f, 8.4f);
                    PointF[] tri = new PointF[]
                    {
                        new PointF(cx + 4.2f, cy - 4.2f),
                        new PointF(cx - 2.6f, cy),
                        new PointF(cx + 4.2f, cy + 4.2f)
                    };
                    g.FillPolygon(br, tri);
                }
                else if (kind == "next")
                {
                    g.FillRectangle(br, cx + 3.4f, cy - 4.2f, 1.8f, 8.4f);
                    PointF[] tri = new PointF[]
                    {
                        new PointF(cx - 4.2f, cy - 4.2f),
                        new PointF(cx + 2.6f, cy),
                        new PointF(cx - 4.2f, cy + 4.2f)
                    };
                    g.FillPolygon(br, tri);
                }
            }
        }

        private static void DrawVectorHeartIcon(Graphics g, RectangleF rc, bool liked, Color outlineColor, Color fillColor)
        {
            float cx = rc.X + rc.Width * 0.5f;
            float cy = rc.Y + rc.Height * 0.5f + 0.5f;
            using (var path = new GraphicsPath())
            {
                path.AddBezier(
                    cx, cy + 5.2f,
                    cx - 7.2f, cy + 0.6f,
                    cx - 5.4f, cy - 5.6f,
                    cx, cy - 2.2f);
                path.AddBezier(
                    cx, cy - 2.2f,
                    cx + 5.4f, cy - 5.6f,
                    cx + 7.2f, cy + 0.6f,
                    cx, cy + 5.2f);
                path.CloseFigure();

                if (liked)
                {
                    using (var fb = new SolidBrush(fillColor))
                        g.FillPath(fb, path);
                    using (var fp = new Pen(Color.FromArgb(Math.Min(255, (int)fillColor.A), 255, 160, 180), 1.0f))
                        g.DrawPath(fp, path);
                }
                else
                {
                    using (var op = new Pen(outlineColor, 1.45f) { LineJoin = LineJoin.Round })
                        g.DrawPath(op, path);
                }
            }
        }

        private static void DrawVectorGearIcon(Graphics g, RectangleF rc, Color color)
        {
            float cx = rc.X + rc.Width * 0.5f;
            float cy = rc.Y + rc.Height * 0.5f;
            using (var pen = new Pen(color, 1.45f))
            {
                g.DrawEllipse(pen, cx - 4.2f, cy - 4.2f, 8.4f, 8.4f);
                for (int i = 0; i < 6; i++)
                {
                    double ang = i * Math.PI / 3.0;
                    float x1 = cx + (float)Math.Cos(ang) * 4.2f;
                    float y1 = cy + (float)Math.Sin(ang) * 4.2f;
                    float x2 = cx + (float)Math.Cos(ang) * 6.0f;
                    float y2 = cy + (float)Math.Sin(ang) * 6.0f;
                    g.DrawLine(pen, x1, y1, x2, y2);
                }
            }
        }

        private bool ShouldRenderCustomBackground()
        {
            if (!_bgEngine.HasImage) return false;
            string scope = _config.custom_bg_scope ?? "Везде";
            if (scope.Contains("компакт") && _mode == IslandMode.Expanded) return false;
            if (scope.Contains("раскрыт") && _mode != IslandMode.Expanded) return false;
            return true;
        }

        private static bool SafeDrawImage(Graphics g, Image img, RectangleF rect)
        {
            if (g == null || img == null) return false;
            try
            {
                g.DrawImage(img, rect);
                return true;
            }
            catch { return false; }
        }

        private static bool SafeDrawImage(Graphics g, Image img, float x, float y, float w, float h)
        {
            if (g == null || img == null) return false;
            try
            {
                g.DrawImage(img, x, y, w, h);
                return true;
            }
            catch { return false; }
        }

        private void DrawStaticCapsuleAndShadowDirect(Graphics g, RectangleF pill, float radius)
        {
            float[] shSpread = new float[] { 11.0f, 7.0f, 3.8f, 1.5f };
            float[] shOffsetY = new float[] { 4.5f, 3.0f, 1.8f, 0.8f };
            int[] shAlphas = new int[] { 8, 16, 28, 42 };
            for (int si = 0; si < shSpread.Length; si++)
            {
                float sp = shSpread[si];
                var shRc = new RectangleF(pill.X - sp, pill.Y - sp * 0.55f + shOffsetY[si], pill.Width + sp * 2f, pill.Height + sp * 1.45f);
                using (GraphicsPath shPath = CreateRoundedRectPath(shRc, radius + sp * 0.85f))
                using (var shPen = new Pen(Color.FromArgb(shAlphas[si], 2, 4, 12), 2.4f))
                {
                    g.DrawPath(shPen, shPath);
                }
            }

            using (GraphicsPath capsulePath = CreateRoundedRectPath(pill, radius))
            {
                int bgAlpha = Math.Max(110, Math.Min(255, _config.bg_opacity));
                using (var glassGrad = new LinearGradientBrush(
                    new PointF(pill.Left, pill.Top),
                    new PointF(pill.Left, pill.Bottom),
                    Color.FromArgb(bgAlpha, 16, 19, 30),
                    Color.FromArgb(bgAlpha, 8, 10, 16)))
                {
                    var cb = new ColorBlend(3);
                    cb.Positions = new float[] { 0.0f, 0.48f, 1.0f };
                    cb.Colors = new Color[]
                    {
                        Color.FromArgb(bgAlpha, 18, 22, 34),
                        Color.FromArgb(bgAlpha, 9, 11, 18),
                        Color.FromArgb(bgAlpha, 14, 16, 26)
                    };
                    glassGrad.InterpolationColors = cb;
                    g.FillPath(glassGrad, capsulePath);
                }

                using (Region oldClip = g.Clip)
                {
                    g.SetClip(capsulePath);
                    var sheenRc = new RectangleF(pill.X, pill.Y, pill.Width, Math.Min(26f, pill.Height * 0.45f));
                    using (var sheenBr = new LinearGradientBrush(
                        new PointF(sheenRc.Left, sheenRc.Top),
                        new PointF(sheenRc.Left, sheenRc.Bottom),
                        Color.FromArgb(24, 255, 255, 255),
                        Color.FromArgb(0, 255, 255, 255)))
                    {
                        g.FillRectangle(sheenBr, sheenRc);
                    }
                    g.Clip = oldClip;
                }

                int glowTop = Math.Max(0, Math.Min(210, _config.border_glow + 24));
                int glowBot = Math.Max(0, glowTop / 3);
                if (glowTop > 0)
                {
                    Color rimAcc1, rimAcc2;
                    GetThemeAccentColors(glowBot, out rimAcc1, out rimAcc2);
                    var innerRimRc = RectangleF.Inflate(pill, -0.6f, -0.6f);
                    using (GraphicsPath innerPath = CreateRoundedRectPath(innerRimRc, Math.Max(2f, radius - 0.6f)))
                    using (var borderBrush = new LinearGradientBrush(
                        new PointF(innerRimRc.Left, innerRimRc.Top),
                        new PointF(innerRimRc.Left, innerRimRc.Bottom),
                        Color.FromArgb(glowTop, 240, 248, 255),
                        rimAcc2))
                    using (var borderPen = new Pen(borderBrush, 1.0f))
                    {
                        g.DrawPath(borderPen, innerPath);
                    }
                }
            }
        }

        private void RenderLayeredFrame()
        {
            if (!IsHandleCreated || IsDisposed || _dibGraphics == null) return;

            // Dirty-scanline ZeroMemory: clear ONLY the rows touched in the previous frame (~92% less RAM bandwidth in Idle!)
            int clearTop = Math.Max(0, Math.Min(CanvasH, _prevDirtyTop));
            int clearBot = Math.Max(clearTop, Math.Min(CanvasH, _prevDirtyBottom));
            if (clearBot > clearTop)
            {
                IntPtr rowPtr = new IntPtr(_dibBits.ToInt64() + (long)clearTop * CanvasW * 4L);
                NativeWin32.ZeroMemory(rowPtr, new IntPtr((clearBot - clearTop) * CanvasW * 4));
            }
            int nextDirtyTop = CanvasH;
            int nextDirtyBot = 0;
            int nextDirtyLeft = CanvasW;
            int nextDirtyRight = 0;

            Graphics g = _dibGraphics;
            try { g.ResetClip(); } catch { }

            try
            {
            if (!_hiddenByFullscreen && !_hiddenByVideo)
            {
                RectangleF pill = CurrentPillRect();
                nextDirtyTop = Math.Max(0, (int)Math.Floor(pill.Top - 42f));
                nextDirtyBot = Math.Min(CanvasH, (int)Math.Ceiling(pill.Bottom + 48f));
                nextDirtyLeft = Math.Max(0, (int)Math.Floor(pill.Left - 56f));
                nextDirtyRight = Math.Min(CanvasW, (int)Math.Ceiling(pill.Right + 56f));

                float compactRadius = pill.Height / 2f;
                float expRadius = Math.Max(12f, _config.corner_radius);
                float radius = compactRadius * (1f - _curProg) + expRadius * _curProg;
                bool customBgNow = ShouldRenderCustomBackground();

                if (!customBgNow && !_isAnimating && !_isResizingWithLCtrl)
                {
                    int pw = Math.Max(8, (int)Math.Round(pill.Width));
                    int ph = Math.Max(8, (int)Math.Round(pill.Height));
                    int pr2 = (int)Math.Round(radius * 2f);
                    string capKey = pw + "x" + ph + ":" + pr2 + ":" + _config.bg_opacity + ":" + _config.border_glow + ":" + (_config.theme_preset ?? "");
                    const int pad = 16;
                    if (_cachedCapsuleBmp == null || !string.Equals(_cachedCapsuleKey, capKey, StringComparison.Ordinal))
                    {
                        if (_cachedCapsuleBmp != null) { try { _cachedCapsuleBmp.Dispose(); } catch { } _cachedCapsuleBmp = null; }
                        _cachedCapsuleBmp = new Bitmap(pw + pad * 2, ph + pad * 2, PixelFormat.Format32bppPArgb);
                        using (Graphics cg = Graphics.FromImage(_cachedCapsuleBmp))
                        {
                            cg.SmoothingMode = SmoothingMode.AntiAlias;
                            cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            DrawStaticCapsuleAndShadowDirect(cg, new RectangleF(pad, pad, pw, ph), radius);
                        }
                        _cachedCapsuleKey = capKey;
                    }
                    float blitX = (float)Math.Round(pill.X) - pad;
                    float blitY = (float)Math.Round(pill.Y) - pad;
                    _cachedCapsuleBlitRc = new RectangleF(blitX, blitY, _cachedCapsuleBmp.Width, _cachedCapsuleBmp.Height);
                    InterpolationMode prevIm = g.InterpolationMode;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.DrawImage(_cachedCapsuleBmp, _cachedCapsuleBlitRc);
                    g.InterpolationMode = prevIm;
                }
                else if (!customBgNow)
                {
                    DrawStaticCapsuleAndShadowDirect(g, pill, radius);
                }
                else
                {
                    float[] shSpread = new float[] { 11.0f, 7.0f, 3.8f, 1.5f };
                    float[] shOffsetY = new float[] { 4.5f, 3.0f, 1.8f, 0.8f };
                    int[] shAlphas = new int[] { 8, 16, 28, 42 };
                    for (int si = 0; si < shSpread.Length; si++)
                    {
                        float sp = shSpread[si];
                        var shRc = new RectangleF(pill.X - sp, pill.Y - sp * 0.55f + shOffsetY[si], pill.Width + sp * 2f, pill.Height + sp * 1.45f);
                        using (GraphicsPath shPath = CreateRoundedRectPath(shRc, radius + sp * 0.85f))
                        using (var shPen = new Pen(Color.FromArgb(shAlphas[si], 2, 4, 12), 2.4f))
                        {
                            g.DrawPath(shPen, shPath);
                        }
                    }
                }

                using (GraphicsPath capsulePath = CreateRoundedRectPath(pill, radius))
                {
                    if (customBgNow)
                    {
                        _bgEngine.DrawBackgroundIntoCapsule(
                            g,
                            capsulePath,
                            pill,
                            _config.custom_bg_fit_mode,
                            _config.custom_bg_dim_percent,
                            _isAnimating || _isResizingWithLCtrl);

                        int glowTop = Math.Max(0, Math.Min(210, _config.border_glow + 24));
                        int glowBot = Math.Max(0, glowTop / 3);
                        if (glowTop > 0)
                        {
                            Color rimAcc1, rimAcc2;
                            GetThemeAccentColors(glowBot, out rimAcc1, out rimAcc2);
                            var innerRimRc = RectangleF.Inflate(pill, -0.6f, -0.6f);
                            using (GraphicsPath innerPath = CreateRoundedRectPath(innerRimRc, Math.Max(2f, radius - 0.6f)))
                            using (var borderBrush = new LinearGradientBrush(
                                new PointF(innerRimRc.Left, innerRimRc.Top),
                                new PointF(innerRimRc.Left, innerRimRc.Bottom),
                                Color.FromArgb(glowTop, 240, 248, 255),
                                rimAcc2))
                            using (var borderPen = new Pen(borderBrush, 1.0f))
                            {
                                g.DrawPath(borderPen, innerPath);
                            }
                        }
                    }

                    // MODULE 1: Neon Telemetry Game Mode Border
                    if (IsNeonTelemetryGameModeActive())
                    {
                        Color nc1, nc2;
                        GetThemeAccentColors(215, out nc1, out nc2);
                        using (var neonBr = new LinearGradientBrush(new PointF(pill.Left, pill.Top), new PointF(pill.Right, pill.Bottom), nc1, nc2))
                        using (var neonPen = new Pen(neonBr, 1.55f))
                            g.DrawPath(neonPen, capsulePath);
                    }

                    // MODULE 5: Download Watchdog Animated Neon Wave Contour
                    if (_watchdog.IsActiveDownloadDetected || _watchdog.IsWatchdogArmed || _watchdog.IsCountdownActive)
                    {
                        float waveX = pill.Left + (float)((0.5 + 0.5 * Math.Sin(_downloadWavePhase)) * Math.Max(10f, pill.Width));
                        Color wc1 = _watchdog.IsCountdownActive ? Color.FromArgb(245, 255, 55, 95) : Color.FromArgb(225, 56, 189, 248);
                        Color wc2 = _watchdog.IsCountdownActive ? Color.FromArgb(140, 255, 159, 10) : Color.FromArgb(70, 99, 102, 241);
                        using (var waveBr = new LinearGradientBrush(new PointF(pill.Left, pill.Top), new PointF(Math.Max(pill.Left + 20f, waveX), pill.Bottom), wc1, wc2))
                        using (var wavePen = new Pen(waveBr, 1.85f))
                            g.DrawPath(wavePen, capsulePath);
                    }

                    // MODULE 6: Update Download Edge Progress Contour
                    if (_updater.IsDownloading)
                    {
                        float progW = Math.Max(8f, pill.Width * _updater.DownloadProgress);
                        using (Region oldC = g.Clip)
                        {
                            g.SetClip(new RectangleF(pill.Left, pill.Top, progW, pill.Height));
                            using (var updPen = new Pen(Color.FromArgb(250, 52, 211, 153), 2.2f))
                                g.DrawPath(updPen, capsulePath);
                            g.Clip = oldC;
                        }
                    }
                }

                float compactAlpha = Math.Max(0f, 1f - _curProg * 2.15f);
                if (compactAlpha > 0.02f)
                    PaintCompactHud(g, pill, (int)(compactAlpha * 255));

                float expandedAlpha = Math.Max(0f, Math.Min(1f, (_curProg - 0.32f) / 0.68f)) * _expandedPageFade;
                if (expandedAlpha > 0.02f)
                {
                    PaintExpandedDashboard(g, pill, (int)(expandedAlpha * 255));
                    string tipToDraw = !string.IsNullOrEmpty(_hoveredDockTooltipText) ? _hoveredDockTooltipText : _lastDockTooltipDrawText;
                    if (_expandedPage == 0 && _dockTooltipAlpha > 0.03f && !string.IsNullOrEmpty(tipToDraw))
                    {
                        try { g.ResetClip(); } catch { }
                        PaintDockHoverTooltip(g, (int)Math.Round(expandedAlpha * _dockTooltipAlpha * 255f), tipToDraw);
                    }
                }

                if (_lctrlHeld && _config.enable_lctrl_resize)
                    PaintLCtrlResizeOverlay(g, pill, radius);
            }
            }
            catch
            {
                try { g.ResetClip(); } catch { }
            }

            try { g.Flush(FlushIntention.Flush); } catch { }
            int dirtyL = Math.Max(0, Math.Min(_prevDirtyLeft, nextDirtyLeft));
            int dirtyT = Math.Max(0, Math.Min(_prevDirtyTop, nextDirtyTop));
            int dirtyR = Math.Min(CanvasW, Math.Max(_prevDirtyRight, nextDirtyRight));
            int dirtyB = Math.Min(CanvasH, Math.Max(_prevDirtyBottom, nextDirtyBot));

            if (nextDirtyBot > nextDirtyTop)
            {
                _prevDirtyTop = nextDirtyTop;
                _prevDirtyBottom = nextDirtyBot;
                _prevDirtyLeft = nextDirtyLeft;
                _prevDirtyRight = nextDirtyRight;
            }
            else
            {
                _prevDirtyTop = 0;
                _prevDirtyBottom = 0;
                _prevDirtyLeft = 0;
                _prevDirtyRight = 0;
            }

            IntPtr screenDc = IntPtr.Zero; // hdcDst = NULL: no GetDC(NULL) on the desktop DC every frame (stalls under D3D fullscreen)
            try
            {
                var size = new NativeWin32.SIZE(CanvasW, CanvasH);
                var ptSrc = new NativeWin32.POINT(0, 0);
                var ptDst = new NativeWin32.POINT(Left, Top);
                var blend = new NativeWin32.BLENDFUNCTION
                {
                    BlendOp = NativeWin32.AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(255f * _ghostOpacityFactor * _fullscreenAutoHideFactor))),
                    AlphaFormat = NativeWin32.AC_SRC_ALPHA
                };
                bool ulwOk = false;
                if (dirtyR > dirtyL && dirtyB > dirtyT && (dirtyR - dirtyL) < CanvasW)
                {
                    var dirtyRc = new NativeWin32.RECT { Left = dirtyL, Top = dirtyT, Right = dirtyR, Bottom = dirtyB };
                    GCHandle hPtDst = GCHandle.Alloc(ptDst, GCHandleType.Pinned);
                    GCHandle hSize = GCHandle.Alloc(size, GCHandleType.Pinned);
                    GCHandle hPtSrc = GCHandle.Alloc(ptSrc, GCHandleType.Pinned);
                    GCHandle hBlend = GCHandle.Alloc(blend, GCHandleType.Pinned);
                    GCHandle hDirty = GCHandle.Alloc(dirtyRc, GCHandleType.Pinned);
                    try
                    {
                        var info = new NativeWin32.UPDATELAYEREDWINDOWINFO
                        {
                            cbSize = Marshal.SizeOf(typeof(NativeWin32.UPDATELAYEREDWINDOWINFO)),
                            hdcDst = screenDc,
                            pptDst = hPtDst.AddrOfPinnedObject(),
                            psize = hSize.AddrOfPinnedObject(),
                            hdcSrc = _dibHdc,
                            pptSrc = hPtSrc.AddrOfPinnedObject(),
                            crKey = 0,
                            pblend = hBlend.AddrOfPinnedObject(),
                            dwFlags = NativeWin32.ULW_ALPHA,
                            prcDirty = hDirty.AddrOfPinnedObject()
                        };
                        ulwOk = NativeWin32.UpdateLayeredWindowIndirect(Handle, ref info);
                    }
                    catch { ulwOk = false; }
                    finally
                    {
                        hPtDst.Free(); hSize.Free(); hPtSrc.Free(); hBlend.Free(); hDirty.Free();
                    }
                }
                if (!ulwOk)
                    NativeWin32.UpdateLayeredWindow(Handle, screenDc, ref ptDst, ref size, _dibHdc, ref ptSrc, 0, ref blend, NativeWin32.ULW_ALPHA);
            }
            finally
            {
                if (screenDc != IntPtr.Zero) NativeWin32.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private void PaintDockHoverTooltip(Graphics g, int alpha, string rawTipText)
        {
            if (alpha < 8 || string.IsNullOrEmpty(rawTipText) || _hoveredDockTooltipAnchor.Width <= 0f)
                return;

            string text = rawTipText.Trim();
            if (text.Length > 42) text = text.Substring(0, 41) + "…";

            Font tipFont = _fontSmall ?? SystemFonts.MenuFont;
            SizeF measured = g.MeasureString(text, tipFont, 320);
            float padH = 10f;
            float tipW = Math.Max(42f, (float)Math.Ceiling(measured.Width) + padH * 2f);
            float tipH = Math.Max(22f, (float)Math.Ceiling(measured.Height) + 7f);

            float anchorCx = _hoveredDockTooltipAnchor.X + _hoveredDockTooltipAnchor.Width * 0.5f;
            float tipX = Math.Max(10f, Math.Min(CanvasW - tipW - 10f, anchorCx - tipW * 0.5f));
            bool placeAbove = (_hoveredDockTooltipAnchor.Top - tipH - 7f) >= 4f;
            float tipY = placeAbove
                ? (_hoveredDockTooltipAnchor.Top - tipH - 6.5f)
                : (_hoveredDockTooltipAnchor.Bottom + 6.5f);

            var tipRc = new RectangleF(tipX, tipY, tipW, tipH);
            Color acc1, acc2;
            GetThemeAccentColors(alpha, out acc1, out acc2);

            // Soft floating drop shadow (rendered on transparent per-pixel DIB outside pill clip!)
            var shRc = new RectangleF(tipRc.X + 1.0f, tipRc.Y + 2.4f, tipRc.Width, tipRc.Height);
            using (GraphicsPath sp = CreateRoundedRectPath(shRc, 7.5f))
            using (var sb = new SolidBrush(Color.FromArgb((int)(alpha * 0.52f), 2, 4, 12)))
                g.FillPath(sb, sp);

            int bgA = Math.Min(246, (int)(alpha * 0.96f));
            using (GraphicsPath tp = CreateRoundedRectPath(tipRc, 7.5f))
            using (var bgBr = new SolidBrush(Color.FromArgb(bgA, 14, 17, 26)))
            using (var bdPen = new Pen(Color.FromArgb((int)(alpha * 0.62f), acc1.R, acc1.G, acc1.B), 1.0f))
            {
                g.FillPath(bgBr, tp);
                g.DrawPath(bdPen, tp);
            }

            // Crisp pointer caret pointing at the hovered dock shortcut
            float caretX = Math.Max(tipRc.Left + 10f, Math.Min(tipRc.Right - 10f, anchorCx));
            PointF[] caretPts = placeAbove
                ? new PointF[] { new PointF(caretX - 4.2f, tipRc.Bottom - 0.5f), new PointF(caretX + 4.2f, tipRc.Bottom - 0.5f), new PointF(caretX, tipRc.Bottom + 4.2f) }
                : new PointF[] { new PointF(caretX - 4.2f, tipRc.Top + 0.5f), new PointF(caretX + 4.2f, tipRc.Top + 0.5f), new PointF(caretX, tipRc.Top - 4.2f) };
            using (var cb = new SolidBrush(Color.FromArgb(bgA, 14, 17, 26)))
                g.FillPolygon(cb, caretPts);

            DrawContrastText(g, text, tipFont, Color.FromArgb(alpha, 245, 247, 252), tipRc, _sfCenter);
        }

        private void PaintLCtrlResizeOverlay(Graphics g, RectangleF pill, float radius)
        {
            using (GraphicsPath rp = CreateRoundedRectPath(pill, radius))
            using (var dashPen = new Pen(Color.FromArgb(220, 10, 132, 255), 1.6f) { DashStyle = DashStyle.Dash })
                g.DrawPath(dashPen, rp);

            using (var hBrush = new SolidBrush(Color.FromArgb(245, 10, 132, 255)))
            {
                float cy = pill.Top + pill.Height / 2f;
                float cx = pill.Left + pill.Width / 2f;
                g.FillRectangle(hBrush, pill.Left - 2.5f, cy - 10f, 5f, 20f);
                g.FillRectangle(hBrush, pill.Right - 2.5f, cy - 10f, 5f, 20f);
                g.FillRectangle(hBrush, cx - 15f, pill.Bottom - 2.5f, 30f, 5f);
            }

            string info = string.Format("{0:0} × {1:0} px  •  {2}%  (Мышь: размер • Колесико: масштаб • СКМ: сброс)",
                pill.Width, pill.Height, _config.ui_scale_percent);
            var badgeRc = new RectangleF(pill.Left + (pill.Width - 410f) / 2f, Math.Min(CanvasH - 26f, pill.Bottom + 6f), 410f, 22f);
            using (GraphicsPath bp = CreateRoundedRectPath(badgeRc, 11f))
            using (var bFill = new SolidBrush(Color.FromArgb(235, 18, 20, 28)))
            using (var bPen = new Pen(Color.FromArgb(65, 255, 255, 255), 1f))
            using (var bTxt = new SolidBrush(Color.FromArgb(240, 240, 245)))
            {
                g.FillPath(bFill, bp);
                g.DrawPath(bPen, bp);
                g.DrawString(info, _fontSmall, bTxt, badgeRc, _sfCenter);
            }
        }

        private static void DrawContrastText(Graphics g, string text, Font font, Color fgColor, RectangleF rect, StringFormat sf)
        {
            if (string.IsNullOrEmpty(text)) return;
            int shadowAlpha = Math.Min(255, (int)(fgColor.A * 0.62f));
            if (_tsShadowBr == null) _tsShadowBr = new SolidBrush(Color.FromArgb(shadowAlpha, 2, 3, 7));
            else _tsShadowBr.Color = Color.FromArgb(shadowAlpha, 2, 3, 7);

            if (_tsFgBr == null) _tsFgBr = new SolidBrush(fgColor);
            else _tsFgBr.Color = fgColor;

            g.DrawString(text, font, _tsShadowBr, new RectangleF(rect.X + 1f, rect.Y + 1f, rect.Width, rect.Height), sf);
            g.DrawString(text, font, _tsFgBr, rect, sf);
        }

        private void PaintCompactHud(Graphics g, RectangleF pill, int alpha)
        {
            Color acc1, acc2;
            GetThemeAccentColors(alpha, out acc1, out acc2);
            bool hasCustomBg = ShouldRenderCustomBackground();


            // MODULE 5: Urgent 15s Download Watchdog Countdown in Compact Mode
            if (_watchdog.IsCountdownActive)
            {
                string cdMsg = string.Format("⚠ {0} ПК через {1} сек  •  Клик — Отмена", _config.watchdog_action ?? "Сон", _watchdog.CountdownRemainingSec);
                DrawContrastText(g, cdMsg, _fontCompact, Color.FromArgb(alpha, 255, 95, 86), pill, _sfCenter);
                return;
            }

            // MODULE 1: Smart Game Mode "Неоновая телеметрия" Ultra-Compact Strip (24px height)
            if (IsNeonTelemetryGameModeActive())
            {
                DrawContrastText(g, _microTelemetry.FormatNeonTelemetryLine(), _fontMono, Color.FromArgb(alpha, 235, 245, 255), pill, _sfCenter);
                return;
            }

            MediaSessionSnapshot media;
            lock (_stateLock) { media = _currentMedia; }
            if (media != null && media.CoverBitmap == null)
                MultiPlayerMediaController.TryApplyCachedCover(media);

            if (_mode == IslandMode.LiveActivity && !string.IsNullOrEmpty(_liveBannerText))
            {
                bool isSystemBanner = _liveBannerText.StartsWith("Громкость", StringComparison.Ordinal) ||
                                      _liveBannerText.StartsWith("📸", StringComparison.Ordinal) ||
                                      _liveBannerText.StartsWith("⚠", StringComparison.Ordinal);
                if (!isSystemBanner && _config.show_compact_cover && media != null && media.CoverBitmap != null)
                {
                    float bCovSz = Math.Min(24f, pill.Height - 10f);
                    var bCovRc = new RectangleF(pill.Left + 12f, pill.Top + (pill.Height - bCovSz) * 0.5f, bCovSz, bCovSz);
                    bool drawnBannerCov = false;
                    using (GraphicsPath bcp = CreateRoundedRectPath(bCovRc, 6f))
                    {
                        using (Region oldClip = g.Clip)
                        {
                            g.SetClip(bcp);
                            drawnBannerCov = SafeDrawImage(g, media.CoverBitmap, bCovRc);
                            g.Clip = oldClip;
                        }
                        if (drawnBannerCov)
                        {
                            using (var rimPen = new Pen(Color.FromArgb((int)(alpha * 0.42f), 255, 255, 255), 0.9f))
                                g.DrawPath(rimPen, bcp);
                        }
                    }
                    if (drawnBannerCov)
                    {
                        var txtBannerRc = new RectangleF(bCovRc.Right + 8f, pill.Top, Math.Max(40f, pill.Right - 14f - (bCovRc.Right + 8f)), pill.Height);
                        DrawContrastText(g, _liveBannerText, _fontCompact, Color.FromArgb(alpha, 252, 252, 255), txtBannerRc, _sfLeft);
                        return;
                    }
                }
                DrawContrastText(g, _liveBannerText, _fontCompact, Color.FromArgb(alpha, 252, 252, 255), pill, _sfCenter);
                return;
            }

            // 1) Far Left: Clock / Pomodoro Timer (No black outline/pill behind clock!)
            string leftText = "";
            if (_pomoRunning)
                leftText = string.Format("{0:00}:{1:00}", _pomoRemainingSec / 60, _pomoRemainingSec % 60);
            else if (_config.show_clock)
                leftText = _clockStr;

            float cs = Math.Max(0.85f, Math.Min(1.35f, _layoutScale));
            float leftX = pill.Left + 11f;
            float clockW = string.IsNullOrEmpty(leftText) ? 0f : (42f * cs);
            if (!string.IsNullOrEmpty(leftText))
            {
                Color leftCol = _pomoRunning ? acc1 : Color.FromArgb(alpha, 252, 252, 255);
                DrawContrastText(g, leftText, _fontMonoCompact, leftCol, new RectangleF(leftX, pill.Top, clockW + 8f, pill.Height), _sfLeft);
            }

            if (_watchdog.IsActiveDownloadDetected && _watchdog.CurrentDownMBps >= 0.5f)
            {
                float dlX = leftX + clockW + 2f;
                var dlRc = new RectangleF(dlX, pill.Top, 54f, pill.Height);
                DrawContrastText(g, string.Format("↓{0:0.0}M", _watchdog.CurrentDownMBps), _fontMono, Color.FromArgb(alpha, 34, 211, 238), dlRc, _sfLeft);
                clockW += 50f;
            }

            // 2) Far Right: Custom Multi-Style Equalizer (Столбики / Точки / Волна / Зеркальный)
            float eqTotalW = 0f;
            string eqStyleNow = _config.eq_style ?? "Столбики";
            if (eqStyleNow != "Выкл" && eqStyleNow != "Off")
            {
                Color eq1, eq2;
                GetEqualizerColors(alpha, out eq1, out eq2);

                int bars = Math.Max(4, Math.Min(_eqBars.Length, _config.eq_bar_count));
                float barW = bars >= 10 ? 2.1f : (bars >= 8 ? 2.3f : 2.6f);
                float gap = bars >= 10 ? 1.6f : (bars >= 8 ? 1.9f : 2.3f);
                float totalEqW = Math.Max(22f, bars * barW + (bars - 1) * gap);
                eqTotalW = totalEqW + 16f;
                float startX = pill.Right - 13f - totalEqW;
                float cy = pill.Top + pill.Height * 0.5f;
                float maxBarH = Math.Min(19f, pill.Height - 11f);

                using (var shadowPen = new Pen(Color.FromArgb((int)(alpha * 0.58f), 0, 0, 0), 0.8f))
                {
                    if (eqStyleNow == "Волна")
                    {
                        int ptsCount = bars + 2;
                        if (_compactWavePts1 == null || _compactWavePts1.Length != ptsCount)
                        {
                            _compactWavePts1 = new PointF[ptsCount];
                            _compactWavePts2 = new PointF[ptsCount];
                        }
                        for (int i = 0; i < ptsCount; i++)
                        {
                            float t = i / (float)(ptsCount - 1);
                            float env = (float)Math.Sin(t * Math.PI);
                            int bIdx = Math.Max(0, Math.Min(bars - 1, i - 1));
                            float amp = _eqBars[bIdx] * env;
                            float s1 = (float)Math.Sin(_eqPhase * 1.35f + i * 1.05f);
                            float s2 = (float)Math.Cos(_eqPhase * 1.05f - i * 0.90f);
                            _compactWavePts1[i] = new PointF(startX + totalEqW * t, cy + s1 * amp * (maxBarH * 0.52f));
                            _compactWavePts2[i] = new PointF(startX + totalEqW * t, cy + s2 * amp * (maxBarH * 0.38f));
                        }
                        using (var glowPen = new Pen(Color.FromArgb((int)(alpha * 0.48f), eq2.R, eq2.G, eq2.B), 2.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        using (var corePen = new Pen(eq1, 1.55f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        {
                            g.DrawCurve(glowPen, _compactWavePts2, 0.48f);
                            g.DrawCurve(corePen, _compactWavePts1, 0.48f);
                        }
                    }
                    else
                    {
                        if (_tsTempBr1 == null) _tsTempBr1 = new SolidBrush(Color.White);
                        if (_tsTempBr2 == null) _tsTempBr2 = new SolidBrush(Color.White);
                        for (int i = 0; i < bars; i++)
                        {
                            float t = bars > 1 ? (i / (float)(bars - 1)) : 0f;
                            Color cBar = ColorThemeUtils.Blend(eq1, eq2, t);
                            float level = Math.Max(0.09f, Math.Min(1.0f, _eqBars[i]));
                            float bx = startX + i * (barW + gap);

                            if (eqStyleNow == "Точки")
                            {
                                float dotD = barW + 1.1f;
                                float lift = (level - 0.12f) * (maxBarH * 0.58f);
                                float topDotY = cy + maxBarH * 0.26f - lift - dotD * 0.5f;
                                var dotRc = new RectangleF(bx - 0.5f, topDotY, dotD, dotD);
                                _tsTempBr1.Color = cBar;
                                _tsTempBr2.Color = Color.FromArgb((int)(alpha * 0.34f), cBar.R, cBar.G, cBar.B);
                                g.FillEllipse(_tsTempBr2, bx - 0.2f, cy + maxBarH * 0.30f, barW, barW);
                                g.FillEllipse(_tsTempBr1, dotRc);
                                if (hasCustomBg) g.DrawEllipse(shadowPen, dotRc);
                            }
                            else if (eqStyleNow == "Зеркальный")
                            {
                                float halfH = Math.Max(1.6f, level * maxBarH * 0.50f);
                                var upRc = new RectangleF(bx, cy - halfH - 0.5f, barW, halfH);
                                var dnRc = new RectangleF(bx, cy + 0.5f, barW, halfH);
                                _tsTempBr1.Color = cBar;
                                _tsTempBr2.Color = Color.FromArgb((int)(alpha * 0.68f), cBar.R, cBar.G, cBar.B);
                                g.FillRectangle(_tsTempBr1, upRc);
                                g.FillRectangle(_tsTempBr2, dnRc);
                            }
                            else // "Столбики"
                            {
                                float bh = Math.Max(2.8f, level * maxBarH);
                                float bottomY = cy + maxBarH * 0.48f;
                                _tsTempBr1.Color = cBar;
                                float capD = Math.Min(barW, bh);
                                g.FillEllipse(_tsTempBr1, bx, bottomY - bh, barW, capD);
                                if (bh > capD)
                                {
                                    g.FillRectangle(_tsTempBr1, bx, bottomY - bh + capD * 0.5f, barW, bh - capD);
                                    g.FillEllipse(_tsTempBr1, bx, bottomY - capD, barW, capD);
                                }
                                if (hasCustomBg)
                                {
                                    var barRc = new RectangleF(bx, bottomY - bh, barW, bh);
                                    using (GraphicsPath bp = CreateRoundedRectPath(barRc, barW * 0.48f))
                                        g.DrawPath(shadowPen, bp);
                                }
                            }
                        }
                    }
                }
            }

            // 3) Center: Music Cover Avatar + Artist & Track Title right next to it
            float centerLeft = leftX + clockW + 4f;
            float centerRight = pill.Right - Math.Max(12f, eqTotalW + 4f);
            float availCenterW = centerRight - centerLeft;

            if (_config.show_compact_cover && availCenterW >= 48f && media != null)
            {
                float covSz = Math.Min(22f, pill.Height - 10f);
                string songTitle = (media.Title ?? "").Trim();
                string songArtist = (media.Artist ?? "").Trim();
                bool hasTrack = !string.IsNullOrEmpty(songTitle) && songTitle != "Не воспроизводится";

                if (hasTrack || media.CoverBitmap != null)
                {
                    float blockW = Math.Min(availCenterW, 186f);
                    float blockX = centerLeft + Math.Max(0f, (availCenterW - blockW) / 2f);

                    var covRc = new RectangleF(blockX, pill.Top + (pill.Height - covSz) / 2f, covSz, covSz);
                    using (GraphicsPath cp = CreateRoundedRectPath(covRc, 5.5f))
                    {
                        bool drawnCompactCov = false;
                        if (media.CoverBitmap != null)
                        {
                            using (Region oldClip = g.Clip)
                            {
                                g.SetClip(cp);
                                drawnCompactCov = SafeDrawImage(g, media.CoverBitmap, covRc);
                                g.Clip = oldClip;
                            }
                        }
                        if (!drawnCompactCov)
                        {
                            using (var cg = new LinearGradientBrush(covRc, acc1, acc2, 45f))
                                g.FillPath(cg, cp);
                            DrawContrastText(g, "♫", _fontSmall, Color.FromArgb(alpha, 255, 255, 255), covRc, _sfCenter);
                        }
                        using (var rimPen = new Pen(Color.FromArgb((int)(alpha * 0.40f), 255, 255, 255), 0.9f))
                            g.DrawPath(rimPen, cp);
                    }

                    float txtX = covRc.Right + 6f;
                    float txtW = Math.Max(20f, centerRight - txtX);
                    if (txtW >= 28f)
                    {
                        float midY = pill.Top + pill.Height / 2f;
                        var titleRc = new RectangleF(txtX, midY - 12.5f, txtW, 13.5f);
                        var artistRc = new RectangleF(txtX, midY - 0.5f, txtW, 12.5f);
                        DrawContrastText(g, string.IsNullOrEmpty(songTitle) ? "Музыка" : songTitle, _fontSmall, Color.FromArgb(alpha, 252, 252, 255), titleRc, _sfLeft);
                        DrawContrastText(g, string.IsNullOrEmpty(songArtist) ? media.DisplayAppName : songArtist, _fontSmall, Color.FromArgb((int)(alpha * 0.96f), 226, 230, 243), artistRc, _sfLeft);
                    }
                }
            }
        }
        private void DrawSubtleEdgePageArrows(Graphics g, RectangleF pill, int alpha)
        {
            // Subtle cyclic edge arrows ('<' on left edge, '>' on right edge) that don't stand out
            float arrowW = 14f;
            float arrowH = 44f;
            float midY = pill.Top + (pill.Height - arrowH) / 2f;

            _rcPageLeftArrow = new RectangleF(pill.Left + 2.5f, midY, arrowW, arrowH);
            _rcPageRightArrow = new RectangleF(pill.Right - arrowW - 2.5f, midY, arrowW, arrowH);

            bool hoverL = _rcPageLeftArrow.Contains(_clientCursorPt);
            bool hoverR = _rcPageRightArrow.Contains(_clientCursorPt);

            DrawSingleEdgeChevron(g, _rcPageLeftArrow, true, hoverL, alpha);
            DrawSingleEdgeChevron(g, _rcPageRightArrow, false, hoverR, alpha);

            // Dynamic page dots indicator (strictly ExpandedPageCount = 2)
            float dotSz = 4.6f;
            float dotGap = 5.5f;
            float totalDotsW = ExpandedPageCount * dotSz + (ExpandedPageCount - 1) * dotGap;
            float dx = pill.Left + (pill.Width - totalDotsW) * 0.5f;
            float dy = pill.Bottom - 5.8f;
            int activePg = Math.Max(0, Math.Min(ExpandedPageCount - 1, _expandedPage));
            for (int p = 0; p < ExpandedPageCount; p++)
            {
                bool isAct = (p == activePg);
                using (var db = new SolidBrush(Color.FromArgb((int)(alpha * (isAct ? 0.96f : 0.46f)), 245, 247, 255)))
                {
                    g.FillEllipse(db, dx + p * (dotSz + dotGap), dy, dotSz, dotSz);
                }
            }
        }

        private static void DrawSingleEdgeChevron(Graphics g, RectangleF rc, bool isLeft, bool hovered, int alpha)
        {
            int pillAlpha = (int)(alpha * (hovered ? 0.30f : 0.10f));
            int chevAlpha = (int)(alpha * (hovered ? 0.98f : 0.52f));

            using (GraphicsPath bgPath = CreateRoundedRectPath(rc, 6f))
            using (var bgBr = new SolidBrush(Color.FromArgb(pillAlpha, 255, 255, 255)))
            {
                g.FillPath(bgBr, bgPath);
            }

            float cx = rc.X + rc.Width * 0.5f;
            float cy = rc.Y + rc.Height * 0.5f;
            float dx = isLeft ? -2.2f : 2.2f;

            using (var pen = new Pen(Color.FromArgb(chevAlpha, 240, 242, 250), hovered ? 1.65f : 1.3f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            })
            {
                g.DrawLine(pen, cx - dx, cy - 5.2f, cx + dx, cy);
                g.DrawLine(pen, cx + dx, cy, cx - dx, cy + 5.2f);
            }
        }


        private void PaintExpandedVaultAndWatchdogPage(Graphics g, RectangleF pill, int alpha, Color acc1, Color acc2, bool hasCustomBg)
        {
            float padX = pill.Left + 20f;
            float rightX = pill.Right - 20f;
            float innerW = rightX - padX;
            float curY = pill.Top + 10f;

            Color colWhite = Color.FromArgb(alpha, 252, 252, 255);
            Color colMuted = Color.FromArgb((int)(alpha * 0.96f), 222, 227, 242);
            Color cardFill = hasCustomBg
                ? Color.FromArgb((int)(alpha * 0.84f), 10, 12, 18)
                : Color.FromArgb((int)(alpha * 0.66f), 30, 34, 50);
            Color cardBorder = Color.FromArgb((int)(alpha * 0.26f), 255, 255, 255);

            _vaultThumbRects.Clear();
            _vaultCheckRects.Clear();
            _rcUpdateApplyBtn = RectangleF.Empty;
            _rcUpdateLaterBtn = RectangleF.Empty;
            _rcWatchdogCancelCountdownBtn = RectangleF.Empty;

            using (var brCard = new SolidBrush(cardFill))
            using (var penCard = new Pen(cardBorder, 1f))
            {
                // SECTION 1: Screenshot Session Vault Gallery (Right-Anchored Priority Action Buttons)
                float rs3 = Math.Max(0.90f, Math.Min(1.28f, _layoutScale));
                float vBtnH = Math.Max(22f, 22f * rs3);
                float clrW = Math.Max(72f, 80f * rs3);
                float delW = Math.Max(98f, 110f * rs3);
                _rcVaultClearAllBtn = new RectangleF(rightX - clrW, curY, clrW, vBtnH);
                _rcVaultDeleteSelectedBtn = new RectangleF(_rcVaultClearAllBtn.Left - 6f - delW, curY, delW, vBtnH);

                var vaultHeaderRc = new RectangleF(padX, curY, Math.Max(60f, _rcVaultDeleteSelectedBtn.Left - 8f - padX), vBtnH);
                int selCount = _screenshotVault.SelectedCount;
                int totalCaps = _screenshotVault.Count;
                DrawContrastText(g, string.Format("📸 Хранилище ({0})  •  Клик: в буфер  •  Тянуть: в Discord", totalCaps),
                    _fontSmall, colWhite, vaultHeaderRc, _sfLeft);

                using (GraphicsPath pDel = CreateRoundedRectPath(_rcVaultDeleteSelectedBtn, 7f))
                using (GraphicsPath pClr = CreateRoundedRectPath(_rcVaultClearAllBtn, 7f))
                using (var bDel = new SolidBrush(selCount > 0 ? Color.FromArgb((int)(alpha * 0.45f), 255, 69, 58) : cardFill))
                using (var bClr = new SolidBrush(totalCaps > 0 ? Color.FromArgb((int)(alpha * 0.30f), 99, 102, 241) : cardFill))
                {
                    g.FillPath(bDel, pDel); g.DrawPath(penCard, pDel);
                    g.FillPath(bClr, pClr); g.DrawPath(penCard, pClr);
                }
                DrawContrastText(g, selCount > 0 ? ("Удалить (" + selCount + ")") : "Удалить выбр.", _fontSmall,
                    selCount > 0 ? Color.FromArgb(alpha, 255, 110, 100) : colMuted, _rcVaultDeleteSelectedBtn, _sfCenter);
                DrawContrastText(g, "Очистить", _fontSmall, totalCaps > 0 ? colWhite : colMuted, _rcVaultClearAllBtn, _sfCenter);

                curY += vBtnH + 5f;

                float reservedBottom = 36f * rs3 + 26f * rs3 + 12f;
                float galleryH = Math.Max(62f, pill.Bottom - curY - reservedBottom);
                var galleryRc = new RectangleF(padX, curY, innerW, galleryH);
                using (GraphicsPath gp = CreateRoundedRectPath(galleryRc, 12f))
                {
                    g.FillPath(brCard, gp);
                    g.DrawPath(penCard, gp);
                }

                _screenshotVault.FillSnapshotList(_reusableVaultList);
                var items = _reusableVaultList;
                if (items.Count == 0)
                {
                    DrawContrastText(g, "Сделайте скриншот (Win + Shift + S или PrtScn) — он мгновенно появится здесь для перетаскивания",
                        _fontSub, colMuted, galleryRc, _sfCenter);
                }
                else
                {
                    float thumbX = padX + 8f;
                    float thumbY = curY + 6f;
                    float thumbH = Math.Max(64f, galleryH - 12f);
                    float idealCardW = Math.Min(162f, Math.Max(110f, thumbH * 1.38f));
                    float slot4W = (innerW - 16f) / 4f - 6f;
                    float slot3W = (innerW - 16f) / 3f - 6f;
                    float thumbW = (thumbH > 105f && slot3W <= 172f) ? Math.Min(idealCardW, slot3W) : Math.Min(idealCardW, Math.Max(96f, slot4W));
                    int maxShow = Math.Min(items.Count, Math.Max(2, (int)((innerW - 10f) / (thumbW + 8f))));

                    InterpolationMode prevInterp = g.InterpolationMode;
                    PixelOffsetMode prevPixOff = g.PixelOffsetMode;
                    CompositingQuality prevCompQ = g.CompositingQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;

                    if (_thumbWrapAttrs == null)
                    {
                        _thumbWrapAttrs = new ImageAttributes();
                        _thumbWrapAttrs.SetWrapMode(WrapMode.TileFlipXY);
                    }
                    using (var thumbMatte = new SolidBrush(Color.FromArgb((int)(alpha * 0.88f), 7, 9, 14)))
                    {
                        for (int i = 0; i < maxShow; i++)
                        {
                            var it = items[i];
                            var tRc = new RectangleF(thumbX, thumbY, thumbW, thumbH);
                            _vaultThumbRects.Add(new KeyValuePair<RectangleF, VaultCaptureItem>(tRc, it));

                            using (GraphicsPath tp = CreateRoundedRectPath(tRc, 8f))
                            {
                                g.FillPath(thumbMatte, tp);
                                if (it.Thumbnail != null && it.Thumbnail.Width > 0 && it.Thumbnail.Height > 0)
                                {
                                    using (Region prevC = g.Clip)
                                    {
                                        g.SetClip(tp);
                                        try
                                        {
                                            float bw = it.Thumbnail.Width;
                                            float bh = it.Thumbnail.Height;
                                            float imgAspect = bw / Math.Max(1f, bh);
                                            float cardAspect = tRc.Width / Math.Max(1f, tRc.Height);
                                            float ratioDiff = imgAspect / Math.Max(0.05f, cardAspect);

                                            RectangleF dstRect = tRc;
                                            RectangleF srcRect = new RectangleF(0, 0, bw, bh);
                                            if (ratioDiff >= 0.68f && ratioDiff <= 1.48f)
                                            {
                                                if (imgAspect > cardAspect)
                                                {
                                                    float cropW = bh * cardAspect;
                                                    srcRect = new RectangleF((bw - cropW) * 0.5f, 0f, cropW, bh);
                                                }
                                                else
                                                {
                                                    float cropH = bw / cardAspect;
                                                    srcRect = new RectangleF(0f, (bh - cropH) * 0.5f, bw, cropH);
                                                }
                                            }
                                            else
                                            {
                                                float fitScale = Math.Min(tRc.Width / bw, tRc.Height / bh);
                                                float dw = Math.Max(1f, bw * fitScale);
                                                float dh = Math.Max(1f, bh * fitScale);
                                                dstRect = new RectangleF(tRc.X + (tRc.Width - dw) * 0.5f, tRc.Y + (tRc.Height - dh) * 0.5f, dw, dh);
                                            }

                                            PointF[] dstPts = new PointF[]
                                            {
                                                new PointF(dstRect.Left, dstRect.Top),
                                                new PointF(dstRect.Right, dstRect.Top),
                                                new PointF(dstRect.Left, dstRect.Bottom)
                                            };
                                            g.DrawImage(it.Thumbnail, dstPts, srcRect, GraphicsUnit.Pixel, _thumbWrapAttrs);
                                        }
                                        catch { }
                                        finally { g.Clip = prevC; }
                                    }
                                }
                                using (var tPen = new Pen(it.IsSelected ? Color.FromArgb(alpha, 56, 189, 248) : cardBorder, it.IsSelected ? 1.8f : 1f))
                                    g.DrawPath(tPen, tp);
                            }

                        // Checkbox in top-right of thumbnail
                        var chkRc = new RectangleF(tRc.Right - 20f, tRc.Y + 4f, 16f, 16f);
                        _vaultCheckRects.Add(new KeyValuePair<RectangleF, VaultCaptureItem>(chkRc, it));
                        using (GraphicsPath cp = CreateRoundedRectPath(chkRc, 4f))
                        using (var cb = new SolidBrush(it.IsSelected ? Color.FromArgb(alpha, 10, 132, 255) : Color.FromArgb((int)(alpha * 0.75f), 12, 14, 20)))
                        {
                            g.FillPath(cb, cp);
                            g.DrawPath(penCard, cp);
                        }
                        DrawContrastText(g, it.IsSelected ? "✓" : "", _fontSmall, colWhite, chkRc, _sfCenter);

                        // Timestamp label at bottom of thumbnail
                        var timeTag = new RectangleF(tRc.X + 3f, tRc.Bottom - 16f, tRc.Width - 6f, 14f);
                        using (GraphicsPath ttp = CreateRoundedRectPath(timeTag, 4f))
                        using (var ttb = new SolidBrush(Color.FromArgb((int)(alpha * 0.72f), 6, 8, 14)))
                            g.FillPath(ttb, ttp);
                        DrawContrastText(g, it.TimeLabel, _fontMono, colWhite, timeTag, _sfCenter);

                            thumbX += thumbW + 8f;
                        }
                    }
                    g.InterpolationMode = prevInterp;
                    g.PixelOffsetMode = prevPixOff;
                    g.CompositingQuality = prevCompQ;
                }

                curY += galleryH + 8f;

                // SECTION 2: Download Watchdog (Stop-Timer for Large Downloads)
                var wdCard = new RectangleF(padX, curY, innerW, 32f);
                using (GraphicsPath wp = CreateRoundedRectPath(wdCard, 10f))
                {
                    g.FillPath(brCard, wp);
                    g.DrawPath(penCard, wp);
                }

                if (_watchdog.IsCountdownActive)
                {
                    _rcWatchdogCancelCountdownBtn = new RectangleF(rightX - 110f, curY + 4f, 104f, 24f);
                    using (GraphicsPath cp = CreateRoundedRectPath(_rcWatchdogCancelCountdownBtn, 7f))
                    using (var cb = new SolidBrush(Color.FromArgb(alpha, 255, 55, 95)))
                        g.FillPath(cb, cp);
                    DrawContrastText(g, "✕ ОТМЕНА", _fontSmall, colWhite, _rcWatchdogCancelCountdownBtn, _sfCenter);

                    DrawContrastText(g, string.Format("⚠ Загрузка завершена! Переход в «{0}» через {1} сек...", _config.watchdog_action ?? "Сон", _watchdog.CountdownRemainingSec),
                        _fontSmall, Color.FromArgb(alpha, 255, 189, 46), new RectangleF(padX + 10f, curY, innerW - 126f, 32f), _sfLeft);
                }
                else
                {
                    string dlStats = string.Format("↓ {0:0.0} МБ/с  (Сред: {1:0.0} МБ/с • Сессия: {2:0.0} МБ)",
                        _watchdog.CurrentDownMBps, _watchdog.AverageDownMBps, _watchdog.SessionDownloadedMB);
                    DrawContrastText(g, dlStats, _fontMono, colMuted, new RectangleF(padX + 10f, curY, innerW - 240f, 32f), _sfLeft);

                    _rcWatchdogToggleBtn = new RectangleF(rightX - 230f, curY + 4f, 142f, 24f);
                    _rcWatchdogActionBtn = new RectangleF(rightX - 82f, curY + 4f, 76f, 24f);

                    using (GraphicsPath p1 = CreateRoundedRectPath(_rcWatchdogToggleBtn, 7f))
                    using (GraphicsPath p2 = CreateRoundedRectPath(_rcWatchdogActionBtn, 7f))
                    using (var b1 = new SolidBrush(_watchdog.IsWatchdogArmed ? Color.FromArgb((int)(alpha * 0.55f), 48, 209, 88) : Color.FromArgb((int)(alpha * 0.22f), 255, 255, 255)))
                    using (var b2 = new SolidBrush(Color.FromArgb((int)(alpha * 0.22f), 99, 102, 241)))
                    {
                        g.FillPath(b1, p1); g.DrawPath(penCard, p1);
                        g.FillPath(b2, p2); g.DrawPath(penCard, p2);
                    }
                    DrawContrastText(g, _watchdog.IsWatchdogArmed ? "🌙 Стоп-таймер: ВКЛ" : "🌙 Усыпить после закачки", _fontSmall, colWhite, _rcWatchdogToggleBtn, _sfCenter);
                    DrawContrastText(g, (_config.watchdog_action ?? "Сон") + " ▾", _fontSmall, acc1, _rcWatchdogActionBtn, _sfCenter);
                }

                curY += 36f;

                // SECTION 3: Voluntary Update Notification Bar / Status Footer
                var footerRc = new RectangleF(padX, curY, innerW, 24f);
                if (_updater.IsUpdateAvailable && !_updater.DismissedForSession)
                {
                    using (GraphicsPath up = CreateRoundedRectPath(footerRc, 8f))
                    using (var ub = new SolidBrush(Color.FromArgb((int)(alpha * 0.35f), 10, 132, 255)))
                    {
                        g.FillPath(ub, up);
                        g.DrawPath(penCard, up);
                    }
                    DrawContrastText(g, "🚀 Доступно обновление Dynamic Island v" + _updater.LatestVersionStr + " (" + _updater.StatusText + ")",
                        _fontSmall, colWhite, new RectangleF(padX + 10f, curY, innerW - 155f, 24f), _sfLeft);

                    _rcUpdateApplyBtn = new RectangleF(rightX - 140f, curY + 2f, 74f, 20f);
                    _rcUpdateLaterBtn = new RectangleF(rightX - 60f, curY + 2f, 54f, 20f);
                    using (GraphicsPath pa = CreateRoundedRectPath(_rcUpdateApplyBtn, 6f))
                    using (GraphicsPath pl = CreateRoundedRectPath(_rcUpdateLaterBtn, 6f))
                    using (var ba = new SolidBrush(Color.FromArgb(alpha, 48, 209, 88)))
                    using (var bl = new SolidBrush(cardFill))
                    {
                        g.FillPath(ba, pa);
                        g.FillPath(bl, pl);
                    }
                    DrawContrastText(g, "Обновить", _fontSmall, colWhite, _rcUpdateApplyBtn, _sfCenter);
                    DrawContrastText(g, "Позже", _fontSmall, colMuted, _rcUpdateLaterBtn, _sfCenter);
                }
                else
                {
                    string statusLine = string.Format("{0}   •   {1}   •   Страница {2}/{3} (Alt+Space — Призрак)",
                        _microTelemetry.FormatNeonTelemetryLine(), _updater.StatusText, _expandedPage + 1, ExpandedPageCount);
                    DrawContrastText(g, statusLine, _fontSmall, colMuted, footerRc, _sfCenter);
                }
            }
        }
        private void PaintExpandedDashboard(Graphics g, RectangleF pill, int alpha)
        {
            float padX = pill.Left + 18f;
            float rightX = pill.Right - 16f;
            float innerW = Math.Max(220f, rightX - padX);
            float availH = Math.Max(140f, pill.Height - 22f);

            Color acc1, acc2;
            GetThemeAccentColors(alpha, out acc1, out acc2);
            bool hasCustomBg = ShouldRenderCustomBackground();

            // -----------------------------------------------------------------
            // MULTI-FACETED EXPANDED ISLAND EQUALIZER (Столбики / Точки / Волна / Зеркальный / Круговой / Выкл)
            // -----------------------------------------------------------------
            string expEqStyle = _config.exp_eq_style ?? "Столбики";
            Color eqC1 = acc1, eqC2 = acc2, eqC3 = acc1;
            bool eqThreeStops = false;
            float eqOpacityNorm = Math.Max(0.15f, Math.Min(1.0f, _config.exp_eq_opacity_pct / 100f));
            int eqBaseAlpha = Math.Max(12, Math.Min(255, (int)Math.Round(alpha * eqOpacityNorm)));
            bool eqGlow = _config.exp_eq_glow_enabled;
            float eqRoundNorm = Math.Max(0f, Math.Min(1f, _config.exp_eq_roundness_pct / 100f));
            float eqHeightNorm = Math.Max(0.35f, Math.Min(1.80f, _config.exp_eq_height_pct / 100f));

            if (expEqStyle != "Выкл" && expEqStyle != "Off")
            {
                GetExpandedEqualizerPalette(eqBaseAlpha, out eqC1, out eqC2, out eqC3, out eqThreeStops);

                if (expEqStyle != "Круговой")
                {
                    float expRadius = Math.Max(12f, _config.corner_radius);
                    using (GraphicsPath clipCap = CreateRoundedRectPath(pill, expRadius))
                    using (Region prevClip = g.Clip)
                    {
                        g.SetClip(clipCap);

                        int barCount = Math.Max(8, Math.Min(_expEqBars.Length, _config.exp_eq_bar_count));
                        float eqLeft = pill.Left + 16f;
                        float eqRight = pill.Right - 16f;
                        float eqSpan = Math.Max(100f, eqRight - eqLeft);
                        float stepX = eqSpan / barCount;
                        float barW = Math.Max(2.0f, Math.Min(stepX * 0.86f, (float)_config.exp_eq_thickness_px));
                        float maxEqH = Math.Min(pill.Height * 0.44f, 44f * eqHeightNorm);

                        if (expEqStyle == "Волна")
                        {
                            int wCount = barCount + 2;
                            if (_expWavePts1 == null || _expWavePts1.Length != wCount)
                            {
                                _expWavePts1 = new PointF[wCount];
                                _expWavePts2 = new PointF[wCount];
                            }
                            float baseWaveY = pill.Bottom - Math.Max(12f, maxEqH * 0.42f);
                            for (int i = 0; i < wCount; i++)
                            {
                                float t = i / (float)(wCount - 1);
                                float env = (float)Math.Sin(t * Math.PI);
                                int sIdx = Math.Max(0, Math.Min(_expEqBars.Length - 1, (int)Math.Round(t * (barCount - 1))));
                                float amp = _expEqBars[sIdx] * env;
                                _expWavePts1[i] = new PointF(eqLeft + eqSpan * t, baseWaveY + (float)Math.Sin(_eqPhase * 1.25f + i * 0.55f) * amp * (maxEqH * 0.50f));
                                _expWavePts2[i] = new PointF(eqLeft + eqSpan * t, baseWaveY + (float)Math.Cos(_eqPhase * 0.95f - i * 0.48f) * amp * (maxEqH * 0.36f));
                            }
                            float coreStroke = Math.Max(1.6f, barW * 0.46f);
                            if (eqGlow)
                            {
                                using (var pOuterGlow = new Pen(Color.FromArgb(Math.Max(8, eqBaseAlpha / 3), eqC2.R, eqC2.G, eqC2.B), coreStroke + 3.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                                    g.DrawCurve(pOuterGlow, _expWavePts1, 0.46f);
                            }
                            using (var lgWave = new LinearGradientBrush(new PointF(eqLeft, baseWaveY), new PointF(eqRight, baseWaveY), eqC1, eqThreeStops ? eqC3 : eqC2))
                            {
                                if (eqThreeStops)
                                {
                                    var cb = new ColorBlend(3)
                                    {
                                        Positions = new float[] { 0f, 0.5f, 1f },
                                        Colors = new Color[] { eqC1, eqC2, eqC3 }
                                    };
                                    lgWave.InterpolationColors = cb;
                                }
                                using (var pSec = new Pen(Color.FromArgb(Math.Max(10, (int)(eqBaseAlpha * 0.52f)), eqC2.R, eqC2.G, eqC2.B), Math.Max(1.2f, coreStroke * 0.78f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                                using (var pCore = new Pen(lgWave, coreStroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                                {
                                    g.DrawCurve(pSec, _expWavePts2, 0.46f);
                                    g.DrawCurve(pCore, _expWavePts1, 0.46f);
                                }
                            }
                        }
                        else
                        {
                            if (_tsTempBr1 == null) _tsTempBr1 = new SolidBrush(Color.White);
                            if (_tsTempBr2 == null) _tsTempBr2 = new SolidBrush(Color.White);
                            float mirrorMidY = pill.Bottom - Math.Max(14f, maxEqH * 0.52f);
                            for (int i = 0; i < barCount; i++)
                            {
                                float t = barCount > 1 ? (i / (float)(barCount - 1)) : 0f;
                                float lvl = Math.Max(0.06f, _expEqBars[i]);
                                Color cBlend = eqThreeStops
                                    ? ColorThemeUtils.SampleGradient3(eqC1, eqC2, eqC3, t)
                                    : ColorThemeUtils.Blend(eqC1, eqC2, t);
                                float bx = eqLeft + i * stepX + (stepX - barW) * 0.5f;
                                float cornerR = barW * 0.5f * eqRoundNorm;

                                if (expEqStyle == "Точки")
                                {
                                    float dSz = Math.Max(2.5f, Math.Min(12f, barW + 1.0f));
                                    float dy = pill.Bottom - dSz - 3f - Math.Min(maxEqH, lvl * (maxEqH - 6f));
                                    var dRc = new RectangleF(bx, dy, dSz, dSz);
                                    var trRc = new RectangleF(bx, pill.Bottom - dSz - 2f, dSz, dSz);
                                    if (eqGlow)
                                    {
                                        _tsTempBr2.Color = Color.FromArgb(Math.Max(6, eqBaseAlpha / 4), cBlend.R, cBlend.G, cBlend.B);
                                        g.FillEllipse(_tsTempBr2, RectangleF.Inflate(dRc, 2.2f, 2.2f));
                                    }
                                    _tsTempBr1.Color = cBlend;
                                    _tsTempBr2.Color = Color.FromArgb(Math.Max(6, eqBaseAlpha / 4), cBlend.R, cBlend.G, cBlend.B);
                                    if (eqRoundNorm >= 0.7f)
                                    {
                                        g.FillEllipse(_tsTempBr2, trRc);
                                        g.FillEllipse(_tsTempBr1, dRc);
                                    }
                                    else
                                    {
                                        using (GraphicsPath dp = CreateRoundedRectPath(dRc, dSz * 0.5f * eqRoundNorm))
                                        using (GraphicsPath tp = CreateRoundedRectPath(trRc, dSz * 0.5f * eqRoundNorm))
                                        {
                                            g.FillPath(_tsTempBr2, tp);
                                            g.FillPath(_tsTempBr1, dp);
                                        }
                                    }
                                }
                                else if (expEqStyle == "Зеркальный")
                                {
                                    float halfH = Math.Max(2.0f, Math.Min(maxEqH * 0.52f, lvl * maxEqH * 0.48f));
                                    var upRc = new RectangleF(bx, mirrorMidY - halfH - 0.5f, barW, halfH);
                                    var dnRc = new RectangleF(bx, mirrorMidY + 0.5f, barW, halfH);
                                    if (eqGlow)
                                    {
                                        _tsTempBr2.Color = Color.FromArgb(Math.Max(6, eqBaseAlpha / 5), cBlend.R, cBlend.G, cBlend.B);
                                        g.FillRectangle(_tsTempBr2, bx - 1.2f, upRc.Y - 1.2f, barW + 2.4f, halfH * 2f + 3.4f);
                                    }
                                    _tsTempBr1.Color = cBlend;
                                    _tsTempBr2.Color = Color.FromArgb(Math.Max(8, (int)(eqBaseAlpha * 0.48f)), cBlend.R, cBlend.G, cBlend.B);
                                    using (GraphicsPath upP = CreateRoundedRectPath(upRc, cornerR))
                                    using (GraphicsPath dnP = CreateRoundedRectPath(dnRc, cornerR))
                                    {
                                        g.FillPath(_tsTempBr1, upP);
                                        g.FillPath(_tsTempBr2, dnP);
                                    }
                                }
                                else // "Столбики"
                                {
                                    float bh = Math.Max(3.5f, Math.Min(maxEqH * 1.25f, lvl * maxEqH));
                                    float by = pill.Bottom - bh - 1.5f;
                                    var bRc = new RectangleF(bx, by, barW, bh);
                                    if (eqGlow)
                                    {
                                        _tsTempBr2.Color = Color.FromArgb(Math.Max(6, eqBaseAlpha / 5), cBlend.R, cBlend.G, cBlend.B);
                                        g.FillRectangle(_tsTempBr2, bx - 1.3f, by - 1.3f, barW + 2.6f, bh + 2.0f);
                                    }
                                    _tsTempBr1.Color = cBlend;
                                    float capD = Math.Min(barW, bh) * eqRoundNorm;
                                    if (capD >= 1.5f)
                                    {
                                        g.FillEllipse(_tsTempBr1, bx, by, barW, capD);
                                        if (bh > capD * 0.5f)
                                            g.FillRectangle(_tsTempBr1, bx, by + capD * 0.5f, barW, bh - capD * 0.5f);
                                    }
                                    else
                                    {
                                        g.FillRectangle(_tsTempBr1, bRc);
                                    }
                                }
                            }
                        }
                        g.Clip = prevClip;
                    }
                }
            }

            if (_expandedPage == 1)
            {
                PaintExpandedVaultAndWatchdogPage(g, pill, alpha, acc1, acc2, hasCustomBg);
                DrawSubtleEdgePageArrows(g, pill, alpha);
                return;
            }

            // -----------------------------------------------------------------
            // RESPONSIVE ADAPTIVE ROW HEIGHTS (Scales with _layoutScale & fits pill.Height without clipping!)
            // -----------------------------------------------------------------
            bool showRow4 = _config.show_dropzone || _config.show_telemetry;
            float rs = Math.Max(0.86f, Math.Min(1.36f, _layoutScale));
            float rawMediaH = 74f * rs;
            float rawRow2H = 28f * rs;
            float rawRow3H = 34f * rs;
            float rawRow4H = showRow4 ? (24f * rs) : 0f;
            float minGap = 4.5f;
            int gapsCount = showRow4 ? 3 : 2;
            float neededContentH = rawMediaH + rawRow2H + rawRow3H + rawRow4H + gapsCount * minGap;
            float fitRatio = (neededContentH > availH) ? Math.Max(0.72f, (availH - gapsCount * minGap) / Math.Max(1f, rawMediaH + rawRow2H + rawRow3H + rawRow4H)) : 1.0f;

            float mediaH = Math.Max(62f, rawMediaH * fitRatio);
            float row2H = Math.Max(24f, rawRow2H * fitRatio);
            float row3H = Math.Max(28f, rawRow3H * fitRatio);
            float row4H = showRow4 ? Math.Max(20f, rawRow4H * fitRatio) : 0f;
            float usedRowsH = mediaH + row2H + row3H + row4H;
            float rowGap = Math.Max(minGap, Math.Min(14f, (availH - usedRowsH) / (gapsCount + 0.5f)));
            float curY = pill.Top + Math.Max(9f, (pill.Height - (usedRowsH + gapsCount * rowGap)) * 0.5f);

            Color colWhite = Color.FromArgb(alpha, 252, 252, 255);
            Color colMuted = Color.FromArgb((int)(alpha * 0.96f), 226, 230, 243);

            Color bentoFillCol = hasCustomBg
                ? Color.FromArgb((int)(alpha * 0.82f), 8, 10, 16)
                : Color.FromArgb((int)(alpha * 0.66f), 30, 34, 50);
            Color ctrlFillCol = hasCustomBg
                ? Color.FromArgb((int)(alpha * 0.72f), 36, 41, 56)
                : Color.FromArgb((int)(alpha * 0.24f), 255, 255, 255);
            Color bentoBorderCol = hasCustomBg
                ? Color.FromArgb((int)(alpha * 0.34f), 255, 255, 255)
                : Color.FromArgb((int)(alpha * 0.20f), 255, 255, 255);

            using (var brWhite = new SolidBrush(colWhite))
            using (var brBento = new SolidBrush(bentoFillCol))
            using (var brControl = new SolidBrush(ctrlFillCol))
            using (var penBento = new Pen(bentoBorderCol, 1f))
            {
                string foundHoverTip = "";
                RectangleF foundHoverRect = RectangleF.Empty;

                // =============================================================
                // BENTO CARD 1: Media Player Surface (Right-Anchored Transport + Circular EQ Halo)
                // =============================================================
                var mediaCardRc = new RectangleF(padX, curY, innerW, mediaH);
                using (GraphicsPath mcp = CreateRoundedRectPath(mediaCardRc, 16f))
                {
                    g.FillPath(brBento, mcp);
                    g.DrawPath(penBento, mcp);
                }

                float inX = padX + 10f;
                float inRight = rightX - 10f;
                float inY = curY + Math.Max(6f, mediaH * 0.10f);
                float covSz = Math.Max(36f, Math.Min(54f, mediaH * 0.57f));
                bool isCircularEq = (expEqStyle == "Круговой");
                var coverRc = new RectangleF(inX + (isCircularEq ? 4f : 0f), inY, covSz, covSz);

                if (isCircularEq)
                {
                    float cx = coverRc.X + coverRc.Width * 0.5f;
                    float cy = coverRc.Y + coverRc.Height * 0.5f;
                    int spokes = Math.Max(12, Math.Min(_expEqBars.Length, _config.exp_eq_bar_count));
                    float baseR = coverRc.Width * 0.52f + 1.5f;
                    float maxSpokeLen = Math.Min(14f, 8.5f * eqHeightNorm);
                    float spokeW = Math.Max(1.4f, Math.Min(4.2f, _config.exp_eq_thickness_px * 0.45f));
                    LineCap cap = eqRoundNorm > 0.35f ? LineCap.Round : LineCap.Flat;

                    using (Region prevMediaClip = g.Clip)
                    using (GraphicsPath mediaClip = CreateRoundedRectPath(mediaCardRc, 16f))
                    {
                        g.SetClip(mediaClip);
                        for (int i = 0; i < spokes; i++)
                        {
                            float t = i / (float)spokes;
                            double ang = t * Math.PI * 2.0 - Math.PI * 0.5;
                            float lvl = Math.Max(0.10f, _expEqBars[i]);
                            float len = Math.Max(2.0f, lvl * maxSpokeLen);
                            Color sc = eqThreeStops
                                ? ColorThemeUtils.SampleGradient3(eqC1, eqC2, eqC3, t)
                                : ColorThemeUtils.Blend(eqC1, eqC2, (float)Math.Sin(t * Math.PI));

                            float x1 = cx + (float)Math.Cos(ang) * baseR;
                            float y1 = cy + (float)Math.Sin(ang) * baseR;
                            float x2 = cx + (float)Math.Cos(ang) * (baseR + len);
                            float y2 = cy + (float)Math.Sin(ang) * (baseR + len);

                            if (eqGlow)
                            {
                                using (var gp = new Pen(Color.FromArgb(Math.Max(8, eqBaseAlpha / 3), sc.R, sc.G, sc.B), spokeW + 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                                    g.DrawLine(gp, x1, y1, x2, y2);
                            }
                            using (var sp = new Pen(sc, spokeW) { StartCap = cap, EndCap = cap })
                                g.DrawLine(sp, x1, y1, x2, y2);
                        }
                        g.Clip = prevMediaClip;
                    }
                }

                MediaSessionSnapshot expMedia;
                lock (_stateLock) { expMedia = _currentMedia; }
                if (expMedia != null && expMedia.CoverBitmap == null)
                    MultiPlayerMediaController.TryApplyCachedCover(expMedia);

                using (GraphicsPath cp = CreateRoundedRectPath(coverRc, isCircularEq ? (covSz * 0.5f) : 10f))
                {
                    bool drawnExpCov = false;
                    if (expMedia != null && expMedia.CoverBitmap != null)
                    {
                        using (Region oldClip = g.Clip)
                        {
                            g.SetClip(cp);
                            drawnExpCov = SafeDrawImage(g, expMedia.CoverBitmap, coverRc);
                            g.Clip = oldClip;
                        }
                    }
                    if (!drawnExpCov)
                    {
                        using (var covGrad = new LinearGradientBrush(coverRc, acc1, acc2, 45f))
                            g.FillPath(covGrad, cp);
                        DrawContrastText(g, "♫", _fontTitle, colWhite, coverRc, _sfCenter);
                    }
                    g.DrawPath(penBento, cp);
                }

                // Anchor Transport Controls FIRST on the right so they NEVER clip or overlap
                float btnSm = Math.Max(24f, Math.Min(32f, 26f * Math.Min(1.22f, rs * fitRatio)));
                float btnLg = Math.Max(28f, Math.Min(38f, 32f * Math.Min(1.22f, rs * fitRatio)));
                float btnGap = Math.Max(5f, 6f * Math.Min(1.15f, rs));
                float transCenterY = inY + covSz * 0.48f;

                _rcNextBtn = new RectangleF(inRight - btnSm, transCenterY - btnSm * 0.5f, btnSm, btnSm);
                _rcPlayBtn = new RectangleF(_rcNextBtn.Left - btnGap - btnLg, transCenterY - btnLg * 0.5f, btnLg, btnLg);
                _rcPrevBtn = new RectangleF(_rcPlayBtn.Left - btnGap - btnSm, transCenterY - btnSm * 0.5f, btnSm, btnSm);
                _rcLikeBtn = new RectangleF(_rcPrevBtn.Left - btnGap - btnSm, transCenterY - btnSm * 0.5f, btnSm, btnSm);

                float metaLeft = coverRc.Right + (isCircularEq ? 13f : 10f);
                float metaW = Math.Max(52f, _rcLikeBtn.Left - metaLeft - 8f);
                float line1H = Math.Max(14f, covSz * 0.32f);
                float line2H = Math.Max(15f, covSz * 0.37f);
                float line3H = Math.Max(13f, covSz * 0.31f);

                string playerLabel = (expMedia != null ? expMedia.DisplayAppName : "") +
                    (_allPlayers.Count > 1 ? string.Format("  {0}/{1} ▾", _currentPlayerIdx + 1, _allPlayers.Count) : "");
                float openBtnSz = Math.Max(17f, Math.Min(21f, line1H + 3f));
                float maxBadgeW = Math.Max(34f, metaW - openBtnSz - 6f);
                float measuredBadgeW = Math.Min(maxBadgeW, (float)Math.Ceiling(g.MeasureString(playerLabel, _fontSmall, (int)Math.Ceiling(maxBadgeW) + 20, _sfLeft).Width) + 2f);
                _rcPlayerBadge = new RectangleF(metaLeft, inY, Math.Max(28f, measuredBadgeW), line1H);
                DrawContrastText(g, playerLabel, _fontSmall, acc1, _rcPlayerBadge, _sfLeft);

                // Dedicated "Open Player" button right in the media header with hover micro-interaction & dark tooltip
                float openBtnX = Math.Min(metaLeft + metaW - openBtnSz, _rcPlayerBadge.Right + 5f);
                float openBtnY = inY + (line1H - openBtnSz) * 0.5f - 0.5f;
                _rcOpenPlayerBtn = new RectangleF(openBtnX, openBtnY, openBtnSz, openBtnSz);
                bool hovOpenBtn = _isHovered && !_isMousePressed && _rcOpenPlayerBtn.Contains(_clientCursorPt);
                using (GraphicsPath obp = CreateRoundedRectPath(_rcOpenPlayerBtn, 6f))
                {
                    g.FillPath(brControl, obp);
                    g.DrawPath(penBento, obp);
                }
                var adjOpenBtn = ApplyMicroInteraction(g, _rcOpenPlayerBtn, 6f, alpha, acc1);
                DrawVectorOpenExternalIcon(g, adjOpenBtn, hovOpenBtn ? colWhite : acc1);
                if (hovOpenBtn)
                {
                    foundHoverTip = "Открыть плеер";
                    foundHoverRect = _rcOpenPlayerBtn;
                }

                var titleRc = new RectangleF(metaLeft, inY + line1H, metaW, line2H);
                var artistRc = new RectangleF(metaLeft, titleRc.Bottom - 1f, metaW, line3H);
                DrawContrastText(g, expMedia != null ? expMedia.Title : "", _fontTitle, colWhite, titleRc, _sfLeft);
                DrawContrastText(g, expMedia != null ? expMedia.Artist : "", _fontSub, colMuted, artistRc, _sfLeft);

                _rcSongClickZone = new RectangleF(inX, titleRc.Y, (_rcLikeBtn.Left - 6f) - inX, line2H + line3H);

                bool likedNow = IsCurrentTrackLiked();
                g.FillEllipse(brControl, _rcLikeBtn);
                var adjLike = ApplyMicroInteraction(g, _rcLikeBtn, btnSm * 0.5f, alpha, Color.FromArgb(alpha, 236, 72, 153), true);
                DrawVectorHeartIcon(g, adjLike, likedNow, colWhite, Color.FromArgb(alpha, 236, 72, 153));

                g.FillEllipse(brControl, _rcPrevBtn);
                var adjPrev = ApplyMicroInteraction(g, _rcPrevBtn, btnSm * 0.5f, alpha, acc1, true);
                DrawVectorTransportIcon(g, adjPrev, "prev", colWhite);

                var adjPlay = _rcPlayBtn.Contains(_clientCursorPt) && _isMousePressed ? RectangleF.Inflate(_rcPlayBtn, -1.2f, -1.2f) : _rcPlayBtn;
                using (var brPlay = new SolidBrush(colWhite))
                {
                    g.FillEllipse(brPlay, adjPlay);
                    if (_rcPlayBtn.Contains(_clientCursorPt))
                    {
                        using (var pGlow = new Pen(acc1, 1.5f))
                            g.DrawEllipse(pGlow, RectangleF.Inflate(adjPlay, 1.2f, 1.2f));
                    }
                    DrawVectorTransportIcon(g, adjPlay, _currentMedia.IsPlaying ? "pause" : "play", Color.FromArgb(alpha, 12, 13, 18));
                }

                g.FillEllipse(brControl, _rcNextBtn);
                var adjNext = ApplyMicroInteraction(g, _rcNextBtn, btnSm * 0.5f, alpha, acc1, true);
                DrawVectorTransportIcon(g, adjNext, "next", colWhite);

                float progY = mediaCardRc.Bottom - Math.Max(13f, mediaH * 0.20f);
                double livePosSec = _currentMedia.GetLivePositionSec();
                double totalDurSec = _currentMedia.DurationSec;
                float timeW = Math.Max(36f, 38f * Math.Min(1.25f, rs));

                DrawContrastText(g, FormatTimeMmSs(livePosSec), _fontMono, colMuted, new RectangleF(inX, progY - 6f, timeW, 15f), _sfLeft);
                DrawContrastText(g, FormatTimeMmSs(totalDurSec), _fontMono, colMuted, new RectangleF(inRight - timeW, progY - 6f, timeW, 15f), _sfRight);

                _rcProgressBar = new RectangleF(inX + timeW + 3f, progY, Math.Max(54f, (inRight - inX) - (timeW * 2f + 6f)), 4.4f);
                using (GraphicsPath gp = CreateRoundedRectPath(_rcProgressBar, 2.2f))
                    g.FillPath(brControl, gp);

                float progRatio = (totalDurSec > 0)
                    ? (float)Math.Max(0.0, Math.Min(1.0, livePosSec / totalDurSec))
                    : 0.0f;
                float fillW = Math.Max(4f, _rcProgressBar.Width * progRatio);
                if (progRatio > 0.002f)
                {
                    var progFillRc = new RectangleF(_rcProgressBar.X, progY, fillW, 4.4f);
                    using (GraphicsPath gpFill = CreateRoundedRectPath(progFillRc, 2.2f))
                    using (var progGrad = new LinearGradientBrush(progFillRc, acc1, acc2, 0f))
                        g.FillPath(progGrad, gpFill);
                }
                if (totalDurSec > 0)
                    g.FillEllipse(brWhite, _rcProgressBar.X + fillW - 4.0f, progY - 2.0f, 8.4f, 8.4f);

                curY += mediaH + rowGap;

                // =============================================================
                // ROW 2: Right-Anchored [ Settings ] + [ Timer ] + Adaptive Dual Volume Cards
                // =============================================================
                float gearSz = Math.Max(26f, row2H);
                float pomoW = Math.Max(58f, 62f * Math.Min(1.25f, rs));
                _rcSettingsBtn = new RectangleF(rightX - gearSz, curY, gearSz, row2H);
                _rcPomoBtn = new RectangleF(_rcSettingsBtn.Left - 5f - pomoW, curY, pomoW, row2H);

                float totalVolAreaW = Math.Max(140f, _rcPomoBtn.Left - 6f - padX);
                float singleVolW = (totalVolAreaW - 6f) * 0.5f;
                bool compactVolLabels = (singleVolW < 176f * rs);
                bool iconOnlyVolLabels = (singleVolW < 126f * rs);
                float pctBoxW = Math.Max(34f, 36f * Math.Min(1.22f, rs));

                // 1) Left Volume Capsule: "Общий звук" (System Master Volume with PC/Monitor Icon)
                _rcPcVolCard = new RectangleF(padX, curY, singleVolW, row2H);
                using (GraphicsPath vcp1 = CreateRoundedRectPath(_rcPcVolCard, 11f))
                {
                    g.FillPath(brBento, vcp1);
                    g.DrawPath(penBento, vcp1);
                }

                int shownPcVol = (_displayVolume >= 0) ? _displayVolume : _audio.LastVolume;
                _rcMuteBtn = new RectangleF(_rcPcVolCard.X + 3f, curY + (row2H - 24f) * 0.5f, 22f, 24f);
                ApplyMicroInteraction(g, _rcMuteBtn, 7f, alpha, acc1);
                DrawVectorPcMonitorIcon(g, _rcMuteBtn, _audio.LastMuted, shownPcVol, colWhite, acc1);

                float availForPcLblAndSlider = (_rcPcVolCard.Right - pctBoxW - 3f) - (_rcMuteBtn.Right + 1f);
                float fullPcLblW = _cachedMasterVolFullLblW;
                float shortPcLblW = _cachedMasterVolShortLblW;
                float pcLblW = 0f;
                string pcLblText = "";
                if (!iconOnlyVolLabels && availForPcLblAndSlider - fullPcLblW - 4f >= 30f)
                {
                    pcLblW = fullPcLblW;
                    pcLblText = "Общий звук";
                }
                else if (!iconOnlyVolLabels && availForPcLblAndSlider - shortPcLblW - 4f >= 28f)
                {
                    pcLblW = shortPcLblW;
                    pcLblText = "Общий";
                }
                if (pcLblW > 0f)
                {
                    var lblPcRc = new RectangleF(_rcMuteBtn.Right + 1f, curY, pcLblW, row2H);
                    DrawContrastText(g, pcLblText, _fontSmall, colWhite, lblPcRc, _sfLeft);
                }

                float pcSliderLeft = _rcMuteBtn.Right + pcLblW + 4f;
                float pcSliderRight = _rcPcVolCard.Right - pctBoxW - 3f;
                _rcVolSlider = new RectangleF(pcSliderLeft, curY + (row2H - 4.4f) * 0.5f, Math.Max(26f, pcSliderRight - pcSliderLeft), 4.4f);
                using (GraphicsPath vp1 = CreateRoundedRectPath(_rcVolSlider, 2.2f))
                    g.FillPath(brControl, vp1);

                float volRatio = _audio.LastMuted ? 0f : (shownPcVol / 100f);
                float volFillW = Math.Max(4f, _rcVolSlider.Width * volRatio);
                if (volRatio > 0.01f)
                {
                    var vFill = new RectangleF(_rcVolSlider.X, _rcVolSlider.Y, volFillW, 4.4f);
                    using (GraphicsPath vfp = CreateRoundedRectPath(vFill, 2.2f))
                    using (var vGrad = new LinearGradientBrush(vFill, acc1, acc2, 0f))
                        g.FillPath(vGrad, vfp);
                }
                g.FillEllipse(brWhite, _rcVolSlider.X + volFillW - 4.2f, _rcVolSlider.Y - 2.1f, 8.6f, 8.6f);

                _rcVolPctLabel = new RectangleF(_rcPcVolCard.Right - pctBoxW - 1f, curY, pctBoxW, row2H);
                DrawContrastText(g, _audio.LastMuted ? "Выкл" : (shownPcVol + "%"), _fontMono, colMuted,
                    _rcVolPctLabel, _sfCenter);

                // 2) Right Volume Capsule: "Музыка" (Per-App Music Volume)
                _rcMusicVolCard = new RectangleF(_rcPcVolCard.Right + 6f, curY, singleVolW, row2H);
                using (GraphicsPath vcp2 = CreateRoundedRectPath(_rcMusicVolCard, 11f))
                {
                    g.FillPath(brBento, vcp2);
                    g.DrawPath(penBento, vcp2);
                }

                int shownMusicVol = (_displayMusicVolume >= 0) ? _displayMusicVolume : _audio.LastMusicVolume;
                _rcMusicMuteBtn = new RectangleF(_rcMusicVolCard.X + 3f, curY + (row2H - 24f) * 0.5f, 20f, 24f);
                DrawVectorMusicNoteIcon(g, _rcMusicMuteBtn, _audio.LastMusicMuted, acc1);

                float musLblW = iconOnlyVolLabels ? 0f : (compactVolLabels ? (28f * rs) : (50f * rs));
                if (musLblW > 0f)
                {
                    var lblMusRc = new RectangleF(_rcMusicMuteBtn.Right + 1f, curY, musLblW, row2H);
                    DrawContrastText(g, compactVolLabels ? "Муз" : "Музыка", _fontSmall, colWhite, lblMusRc, _sfLeft);
                }

                float musSliderLeft = _rcMusicMuteBtn.Right + musLblW + 4f;
                float musSliderRight = _rcMusicVolCard.Right - pctBoxW - 3f;
                _rcMusicVolSlider = new RectangleF(musSliderLeft, curY + (row2H - 4.4f) * 0.5f, Math.Max(26f, musSliderRight - musSliderLeft), 4.4f);
                using (GraphicsPath vp2 = CreateRoundedRectPath(_rcMusicVolSlider, 2.2f))
                    g.FillPath(brControl, vp2);

                float musRatio = _audio.LastMusicMuted ? 0f : (shownMusicVol / 100f);
                float musFillW = Math.Max(4f, _rcMusicVolSlider.Width * musRatio);
                if (musRatio > 0.01f)
                {
                    var mFill = new RectangleF(_rcMusicVolSlider.X, _rcMusicVolSlider.Y, musFillW, 4.4f);
                    using (GraphicsPath mfp = CreateRoundedRectPath(mFill, 2.2f))
                    using (var mGrad = new LinearGradientBrush(mFill, acc2, acc1, 0f))
                        g.FillPath(mGrad, mfp);
                }
                g.FillEllipse(brWhite, _rcMusicVolSlider.X + musFillW - 4.2f, _rcMusicVolSlider.Y - 2.1f, 8.6f, 8.6f);

                _rcMusicVolPctLabel = new RectangleF(_rcMusicVolCard.Right - pctBoxW - 1f, curY, pctBoxW, row2H);
                DrawContrastText(g, _audio.LastMusicMuted ? "Выкл" : (shownMusicVol + "%"), _fontMono, colMuted,
                    _rcMusicVolPctLabel, _sfCenter);

                // 3) Focus Timer & Settings Gear
                using (GraphicsPath pp = CreateRoundedRectPath(_rcPomoBtn, 11f))
                {
                    g.FillPath(brBento, pp);
                    g.DrawPath(penBento, pp);
                }
                ApplyMicroInteraction(g, _rcPomoBtn, 11f, alpha, acc1);
                DrawContrastText(g, _pomoRunning ? string.Format("{0:00}:{1:00}", _pomoRemainingSec / 60, _pomoRemainingSec % 60) : "Таймер",
                    _pomoRunning ? _fontMono : _fontSmall, _pomoRunning ? acc1 : colWhite, _rcPomoBtn, _sfCenter);

                using (GraphicsPath sp = CreateRoundedRectPath(_rcSettingsBtn, 11f))
                {
                    g.FillPath(brBento, sp);
                    g.DrawPath(penBento, sp);
                }
                var adjGear = ApplyMicroInteraction(g, _rcSettingsBtn, 11f, alpha, acc1);
                DrawVectorGearIcon(g, adjGear, colWhite);

                curY += row2H + rowGap;

                // =============================================================
                // ROW 3: PROTECTED RIGHT QUICK PILLS [ 🎙 Микр ] [ 📸 Скрины ] [ 🌙 Сон ] + FLEXIBLE DOCK + [ + ]
                // =============================================================
                float qPillH = Math.Max(26f, row3H - 4f);
                float qPillY = curY + (row3H - qPillH) * 0.5f;
                bool compactQuickPills = (innerW < 455f * rs);

                float wdW = compactQuickPills ? Math.Max(42f, 44f * rs) : Math.Max(64f, 68f * Math.Min(1.20f, rs));
                float vtW = compactQuickPills ? Math.Max(40f, 42f * rs) : Math.Max(58f, 62f * Math.Min(1.20f, rs));
                _rcExpandedWatchdogBtn = new RectangleF(rightX - wdW, qPillY, wdW, qPillH);
                _rcExpandedVaultBtn = new RectangleF(_rcExpandedWatchdogBtn.Left - 5f - vtW, qPillY, vtW, qPillH);

                // 2) Screenshot Vault Pill (Always Visible & Protected)
                using (GraphicsPath vp = CreateRoundedRectPath(_rcExpandedVaultBtn, 9f))
                {
                    g.FillPath(brBento, vp);
                    g.DrawPath(penBento, vp);
                }
                ApplyMicroInteraction(g, _rcExpandedVaultBtn, 9f, alpha, acc1);
                Color vCol = _screenshotVault.Count > 0 ? acc1 : colWhite;
                DrawVectorCameraIcon(g, new RectangleF(_rcExpandedVaultBtn.X + 5f, _rcExpandedVaultBtn.Y + (qPillH - 20f) * 0.5f, 18f, 20f), vCol);
                DrawContrastText(g, _screenshotVault.Count.ToString(), _fontMono, vCol,
                    new RectangleF(_rcExpandedVaultBtn.X + 22f, _rcExpandedVaultBtn.Y, _rcExpandedVaultBtn.Width - 23f, qPillH), _sfCenter);

                // 3) Sleep-Timer / Download Watchdog Pill (Always Visible & Protected)
                Color wdC = _watchdog.IsCountdownActive ? Color.FromArgb(alpha, 255, 69, 58) : (_watchdog.IsWatchdogArmed ? Color.FromArgb(alpha, 34, 211, 238) : colMuted);
                using (GraphicsPath wp = CreateRoundedRectPath(_rcExpandedWatchdogBtn, 9f))
                {
                    g.FillPath(brBento, wp);
                    g.DrawPath(penBento, wp);
                }
                ApplyMicroInteraction(g, _rcExpandedWatchdogBtn, 9f, alpha, wdC);
                DrawVectorMoonIcon(g, new RectangleF(_rcExpandedWatchdogBtn.X + 4f, _rcExpandedWatchdogBtn.Y + (qPillH - 20f) * 0.5f, 18f, 20f), wdC);
                string wdTxt = _watchdog.IsCountdownActive ? (_watchdog.CountdownRemainingSec + "с") : (_watchdog.IsWatchdogArmed ? "ВКЛ" : (compactQuickPills ? "•" : "Сон"));
                DrawContrastText(g, wdTxt, _watchdog.IsCountdownActive ? _fontMono : _fontSmall, wdC,
                    new RectangleF(_rcExpandedWatchdogBtn.X + 21f, _rcExpandedWatchdogBtn.Y, _rcExpandedWatchdogBtn.Width - 22f, qPillH), _sfCenter);

                // 4) Left Side Unlimited App Dock (Cyclic Scroll + Hover Tooltips) + Protected [ + ] Button
                _dockRects.Clear();
                _rcDockScrollPrevBtn = RectangleF.Empty;
                _rcDockScrollNextBtn = RectangleF.Empty;

                int totalApps = _config.pinned_apps.Count;
                float dockBtnSz = Math.Max(28f, Math.Min(36f, row3H));
                float dockStep = dockBtnSz + 6f;
                _dockStepPx = dockStep;
                float dockAvailW = Math.Max(dockBtnSz + 4f, _rcExpandedVaultBtn.Left - 8f - padX);

                int rawMaxIcons = Math.Max(0, (int)Math.Floor((dockAvailW - dockBtnSz) / dockStep));
                bool hasCyclicOverflow = totalApps > rawMaxIcons && rawMaxIcons > 0;
                float chevW = hasCyclicOverflow ? 14f : 0f;
                float iconsAvailW = hasCyclicOverflow ? Math.Max(dockBtnSz, dockAvailW - dockBtnSz - chevW * 2f - 6f) : (dockAvailW - dockBtnSz);
                int maxIcons = totalApps == 0 ? 0 : (hasCyclicOverflow ? Math.Max(1, (int)Math.Floor((iconsAvailW + 6f) / dockStep)) : Math.Min(totalApps, rawMaxIcons));
                if (maxIcons > totalApps) maxIcons = totalApps;
                hasCyclicOverflow = totalApps > maxIcons && maxIcons > 0;
                if (!hasCyclicOverflow) chevW = 0f;

                _dockVisibleCount = maxIcons;
                if (totalApps <= 0) _dockScrollOffset = 0;
                else _dockScrollOffset = ((_dockScrollOffset % totalApps) + totalApps) % totalApps;

                float curDockLeft = padX;
                if (hasCyclicOverflow)
                {
                    _rcDockScrollPrevBtn = new RectangleF(curDockLeft, curY + (dockBtnSz - 24f) * 0.5f, chevW, 24f);
                    bool hovPrev = _isHovered && _rcDockScrollPrevBtn.Contains(_clientCursorPt);
                    using (GraphicsPath lp = CreateRoundedRectPath(_rcDockScrollPrevBtn, 6f))
                    using (var lb = new SolidBrush(Color.FromArgb((int)(alpha * (hovPrev ? 0.34f : 0.16f)), hovPrev ? acc1.R : (byte)255, hovPrev ? acc1.G : (byte)255, hovPrev ? acc1.B : (byte)255)))
                        g.FillPath(lb, lp);
                    DrawContrastText(g, "‹", _fontTitle, hovPrev ? colWhite : colMuted, _rcDockScrollPrevBtn, _sfCenter);
                    curDockLeft = _rcDockScrollPrevBtn.Right + 3f;
                }

                float dockX = curDockLeft;
                _dockRowStartX = curDockLeft;
                _rcDockRowArea = new RectangleF(padX, curY - 2f, dockAvailW, row3H + 4f);
                bool anyDockSettling = false;
                PinnedAppItem draggedDockObj = null;

                for (int visI = 0; visI < maxIcons; visI++)
                {
                    int appIdx = (_dockScrollOffset + visI) % totalApps;
                    PinnedAppItem item = _config.pinned_apps[appIdx];
                    float slotX = curDockLeft + visI * dockStep;
                    var slotHitRc = new RectangleF(slotX, curY, dockBtnSz, dockBtnSz);
                    _dockRects.Add(new KeyValuePair<RectangleF, PinnedAppItem>(slotHitRc, item));

                    if (_isDraggingDockApp && visI == _pressedDockIndex)
                    {
                        draggedDockObj = item;
                        _dockVisualX[item.target_path ?? appIdx.ToString()] = slotX;
                        using (GraphicsPath phPath = CreateRoundedRectPath(slotHitRc, 10f))
                        using (var phBr = new SolidBrush(Color.FromArgb((int)(alpha * 0.14f), acc1.R, acc1.G, acc1.B)))
                        using (var phPen = new Pen(Color.FromArgb((int)(alpha * 0.55f), acc1.R, acc1.G, acc1.B), 1.15f) { DashStyle = DashStyle.Dash })
                        {
                            g.FillPath(phBr, phPath);
                            g.DrawPath(phPen, phPath);
                        }
                        dockX += dockStep;
                        continue;
                    }

                    string vKey = item.target_path ?? appIdx.ToString();
                    float drawX = slotX;
                    float prevX;
                    if (_dockVisualX.TryGetValue(vKey, out prevX))
                    {
                        if (Math.Abs(prevX - slotX) > 0.45f)
                        {
                            drawX = prevX + (slotX - prevX) * 0.38f;
                            anyDockSettling = true;
                        }
                        else drawX = slotX;
                    }
                    _dockVisualX[vKey] = drawX;

                    var btnRc = new RectangleF(drawX, curY, dockBtnSz, dockBtnSz);
                    using (GraphicsPath dp = CreateRoundedRectPath(btnRc, 10f))
                    {
                        g.FillPath(brBento, dp);
                        g.DrawPath(penBento, dp);
                    }

                    if (!_isDraggingDockApp)
                    {
                        ApplyMicroInteraction(g, btnRc, 10f, alpha, acc1);
                        if (_isHovered && !_isMousePressed && slotHitRc.Contains(_clientCursorPt) && !string.IsNullOrWhiteSpace(item.name))
                        {
                            foundHoverTip = item.name;
                            foundHoverRect = btnRc;
                        }
                    }
                    Bitmap icoBmp = GetAppIconBitmap(item.target_path);
                    float icoPad = Math.Max(4f, (dockBtnSz - 22f) * 0.5f);
                    if (icoBmp != null)
                        SafeDrawImage(g, icoBmp, btnRc.X + icoPad, btnRc.Y + icoPad, dockBtnSz - icoPad * 2f, dockBtnSz - icoPad * 2f);
                    else
                        DrawContrastText(g, item.name.Substring(0, Math.Min(2, item.name.Length)), _fontSmall, colWhite, btnRc, _sfCenter);

                    dockX += dockStep;
                }
                _dockSettleAnimating = anyDockSettling;

                if (hasCyclicOverflow)
                {
                    _rcDockScrollNextBtn = new RectangleF(dockX - 2f, curY + (dockBtnSz - 24f) * 0.5f, chevW, 24f);
                    bool hovNext = _isHovered && _rcDockScrollNextBtn.Contains(_clientCursorPt);
                    using (GraphicsPath np = CreateRoundedRectPath(_rcDockScrollNextBtn, 6f))
                    using (var nb = new SolidBrush(Color.FromArgb((int)(alpha * (hovNext ? 0.34f : 0.16f)), hovNext ? acc1.R : (byte)255, hovNext ? acc1.G : (byte)255, hovNext ? acc1.B : (byte)255)))
                        g.FillPath(nb, np);
                    DrawContrastText(g, "›", _fontTitle, hovNext ? colWhite : colMuted, _rcDockScrollNextBtn, _sfCenter);
                    dockX = _rcDockScrollNextBtn.Right + 4f;
                }

                if (!string.Equals(_hoveredDockTooltipText, foundHoverTip, StringComparison.Ordinal))
                {
                    _hoveredDockTooltipText = foundHoverTip;
                    if (string.IsNullOrEmpty(foundHoverTip)) _dockTooltipAlpha = 0f;
                    else _dockTooltipAlpha = Math.Max(0.25f, _dockTooltipAlpha);
                    WakeRenderLoop();
                }
                if (!string.IsNullOrEmpty(foundHoverTip))
                    _hoveredDockTooltipAnchor = foundHoverRect;

                _rcAddAppBtn = new RectangleF(Math.Min(_rcExpandedVaultBtn.Left - dockBtnSz - 5f, dockX), curY, dockBtnSz, dockBtnSz);
                using (GraphicsPath ap = CreateRoundedRectPath(_rcAddAppBtn, 10f))
                using (var addPen = new Pen(Color.FromArgb((int)(alpha * 0.45f), acc1.R, acc1.G, acc1.B), 1.1f))
                using (var plusPen = new Pen(colWhite, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.FillPath(brBento, ap);
                    g.DrawPath(addPen, ap);
                    float pcx = _rcAddAppBtn.X + dockBtnSz * 0.5f;
                    float pcy = _rcAddAppBtn.Y + dockBtnSz * 0.5f;
                    g.DrawLine(plusPen, pcx - 5.2f, pcy, pcx + 5.2f, pcy);
                    g.DrawLine(plusPen, pcx, pcy - 5.2f, pcx, pcy + 5.2f);
                }
                ApplyMicroInteraction(g, _rcAddAppBtn, 10f, alpha, acc1);

                if (hasCyclicOverflow)
                {
                    string pageHint = string.Format("↻{0}", totalApps);
                    var hintRc = new RectangleF(_rcAddAppBtn.X, _rcAddAppBtn.Bottom - 10f, dockBtnSz, 10f);
                    DrawContrastText(g, pageHint, _fontSmall, acc1, hintRc, _sfCenter);
                }

                if (_isDraggingDockApp && draggedDockObj != null)
                {
                    float minDragX = curDockLeft - 4f;
                    float maxDragX = curDockLeft + Math.Max(0, maxIcons - 1) * dockStep + 4f;
                    float floatX = Math.Max(minDragX, Math.Min(maxDragX, _dockDragCurrentX));
                    var dragRc = new RectangleF(floatX - 1f, curY - 3.5f, dockBtnSz + 2f, dockBtnSz + 2f);
                    var dragShadowRc = new RectangleF(dragRc.X + 1.5f, dragRc.Y + 3f, dragRc.Width, dragRc.Height);
                    using (GraphicsPath dsp = CreateRoundedRectPath(dragShadowRc, 11f))
                    using (var dsb = new SolidBrush(Color.FromArgb((int)(alpha * 0.55f), 2, 4, 10)))
                        g.FillPath(dsb, dsp);

                    using (GraphicsPath dgp = CreateRoundedRectPath(dragRc, 11f))
                    using (var dgb = new SolidBrush(Color.FromArgb(Math.Min(255, (int)(alpha * 0.94f)), 24, 28, 40)))
                    using (var dgPen = new Pen(acc1, 1.5f))
                    {
                        g.FillPath(dgb, dgp);
                        g.DrawPath(dgPen, dgp);
                    }
                    Bitmap dragIco = GetAppIconBitmap(draggedDockObj.target_path);
                    if (dragIco != null)
                        SafeDrawImage(g, dragIco, dragRc.X + 7f, dragRc.Y + 7f, 22f, 22f);
                    else
                        DrawContrastText(g, draggedDockObj.name.Substring(0, Math.Min(2, draggedDockObj.name.Length)), _fontSmall, colWhite, dragRc, _sfCenter);
                }

                curY += row3H + rowGap;

                // =============================================================
                // ROW 4: Minimalist Dropzone Pill + Telemetry Status Pill
                // =============================================================
                if (showRow4 && curY + 16f <= pill.Bottom - 4f)
                {
                    float actualRow4H = Math.Min(row4H, Math.Max(18f, pill.Bottom - 6f - curY));
                    float teleW = _config.show_telemetry ? (_config.show_dropzone ? Math.Min(246f * rs, innerW * 0.50f) : innerW) : 0f;
                    if (_config.show_dropzone)
                    {
                        float dzW = _config.show_telemetry ? Math.Max(80f, innerW - teleW - 8f) : innerW;
                        _rcDropzone = new RectangleF(padX, curY, dzW, actualRow4H);
                        using (GraphicsPath dzPath = CreateRoundedRectPath(_rcDropzone, 9f))
                        using (var dzBrush = new SolidBrush(_dropzoneFiles.Count > 0
                            ? Color.FromArgb((int)(alpha * 0.36f), acc1.R, acc1.G, acc1.B)
                            : bentoFillCol))
                        {
                            g.FillPath(dzBrush, dzPath);
                            g.DrawPath(penBento, dzPath);
                        }
                        string dzText = _dropzoneFiles.Count == 0
                            ? (dzW < 180f ? "Dropzone" : "Dropzone  ·  Перетащите файлы")
                            : string.Format("Полка: {0} файл(ов)  ·  ПКМ очистить", _dropzoneFiles.Count);
                        DrawContrastText(g, dzText, _fontSmall, _dropzoneFiles.Count > 0 ? colWhite : colMuted, _rcDropzone, _sfCenter);
                    }
                    else
                    {
                        _rcDropzone = RectangleF.Empty;
                    }

                    if (_config.show_telemetry)
                    {
                        var teleRc = new RectangleF(rightX - teleW, curY, teleW, actualRow4H);
                        using (GraphicsPath tp = CreateRoundedRectPath(teleRc, 9f))
                        {
                            g.FillPath(brBento, tp);
                            g.DrawPath(penBento, tp);
                        }
                        DrawContrastText(g, string.Format("CPU {0}%  ·  RAM {1}%  ·  {2}", _cpuUsage, _ramUsage, _netSpeedText),
                            _fontSmall, colMuted, teleRc, _sfCenter);
                    }
                }
            }

            DrawSubtleEdgePageArrows(g, pill, alpha);
        }
    }

    internal static class Program
    {
        private const string SingleInstanceMutexName = @"Local\DynamicIslandWin_Standalone_SingleInstance";
        private static Mutex _singleInstanceMutex;
        private static NotifyIcon _trayIcon;
        private static IslandContextMenuForm _trayMenu;
        private static Icon _extractedTrayIcon;
        private static int _trayCleanedUp = 0;

        public static void CleanupTrayIconSafe()
        {
            if (Interlocked.Exchange(ref _trayCleanedUp, 1) != 0) return;
            try { ConfigManager.FlushPendingSave(); } catch { }
            var tray = _trayIcon;
            _trayIcon = null;
            if (tray != null)
            {
                try { tray.Visible = false; } catch { }
                try { if (tray.ContextMenuStrip != null) tray.ContextMenuStrip.Dispose(); } catch { }
                try { tray.Dispose(); } catch { }
            }
            var ico = _extractedTrayIcon;
            _extractedTrayIcon = null;
            if (ico != null)
            {
                try { ico.Dispose(); } catch { }
            }
        }

        private static void RequestGracefulShutdownOfOtherInstances(int waitBudgetMs)
        {
            int myPid;
            using (var self = Process.GetCurrentProcess()) { myPid = self.Id; }
            Process[] others = null;
            try { others = Process.GetProcessesByName("DynamicIslandWin"); } catch { }
            if (others == null || others.Length == 0) return;

            try
            {
                bool anyOther = false;
                foreach (Process p in others)
                {
                    if (p.Id != myPid) { anyOther = true; break; }
                }
                if (!anyOther) return;

                // 1) Broadcast WM_DI_SHUTDOWN so running instance executes CleanupTrayIconSafe() -> Shell_NotifyIcon(NIM_DELETE)!
                if (NativeWin32.WM_DI_SHUTDOWN != 0)
                {
                    IntPtr res;
                    NativeWin32.SendMessageTimeout(NativeWin32.HWND_BROADCAST, NativeWin32.WM_DI_SHUTDOWN, IntPtr.Zero, IntPtr.Zero, 0x0002 /* SMTO_ABORTIFHUNG */, 450, out res);

                    var targetPids = new HashSet<uint>();
                    foreach (Process p in others) if (p.Id != myPid) targetPids.Add((uint)p.Id);
                    NativeWin32.EnumWindows((hWnd, lParam) =>
                    {
                        uint wPid;
                        NativeWin32.GetWindowThreadProcessId(hWnd, out wPid);
                        if (targetPids.Contains(wPid))
                            NativeWin32.PostMessage(hWnd, NativeWin32.WM_DI_SHUTDOWN, IntPtr.Zero, IntPtr.Zero);
                        return true;
                    }, IntPtr.Zero);
                }

                // 2) Wait for graceful exit; only terminate if completely hung past deadline
                int elapsed = 0;
                while (elapsed < waitBudgetMs)
                {
                    bool stillAlive = false;
                    foreach (Process p in others)
                    {
                        if (p.Id == myPid) continue;
                        try { if (!p.HasExited) { stillAlive = true; break; } } catch { }
                    }
                    if (!stillAlive) return;
                    Thread.Sleep(60);
                    elapsed += 60;
                }

                foreach (Process p in others)
                {
                    if (p.Id == myPid) continue;
                    try
                    {
                        if (!p.HasExited)
                        {
                            p.CloseMainWindow();
                            if (!p.WaitForExit(300)) { p.Kill(); p.WaitForExit(500); }
                        }
                    }
                    catch { }
                }
            }
            finally
            {
                MultiPlayerMediaController.DisposeProcessArray(others);
            }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            bool hasProbe = false;
            bool hasBench = false;
            bool hasTriggerPlay = false;
            bool hasShutdownOnly = false;
            bool hasReplace = false;
            if (args != null)
            {
                foreach (string a in args)
                {
                    string low = (a ?? "").Trim().ToLowerInvariant();
                    if (low == "--probe-players") hasProbe = true;
                    else if (low == "--bench") hasBench = true;
                    else if (low == "--trigger-play") hasTriggerPlay = true;
                    else if (low == "--shutdown" || low == "--quit") hasShutdownOnly = true;
                    else if (low == "--replace" || low == "--restart") hasReplace = true;
                }
            }

            if (hasBench)
            {
                var sb = new StringBuilder();
                var sw = Stopwatch.StartNew();
                MediaSessionSnapshot snap1; int idx1;
                MultiPlayerMediaController.QueryAllPlayers(true, out snap1, out idx1);
                double coldSmtcMs = sw.Elapsed.TotalMilliseconds;

                sw.Restart();
                for (int i = 0; i < 20; i++)
                    MultiPlayerMediaController.QueryAllPlayers(true, out snap1, out idx1);
                double warmSmtcAvgMs = sw.Elapsed.TotalMilliseconds / 20.0;

                sw.Restart();
                using (var doneEv = new ManualResetEventSlim(false))
                {
                    double enqueueMs = 0;
                    if (snap1 != null && snap1.NativeSession != null)
                    {
                        // Enqueue no-op seek/check or measure queue-to-worker dispatch latency
                        MultiPlayerMediaController.ExecuteTransportCommandAsync(new MediaSessionSnapshot { DurationSec = 0 }, "seek", 0.0, () => doneEv.Set());
                        enqueueMs = sw.Elapsed.TotalMilliseconds;
                        doneEv.Wait(500);
                    }
                    else
                    {
                        MultiPlayerMediaController.ExecuteTransportCommandAsync(new MediaSessionSnapshot { DurationSec = 0 }, "seek", 0.0, () => doneEv.Set());
                        enqueueMs = sw.Elapsed.TotalMilliseconds;
                        doneEv.Wait(500);
                    }
                    double workerRoundtripMs = sw.Elapsed.TotalMilliseconds;
                    sb.AppendFormat("ColdSMTC_ms={0:0.00}\nWarmSMTC_avg_ms={1:0.000}\nUI_Enqueue_ms={2:0.000}\nWorker_Wake_ms={3:0.000}\n",
                        coldSmtcMs, warmSmtcAvgMs, enqueueMs, workerRoundtripMs);
                }
                try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "di_bench.txt"), sb.ToString(), Encoding.UTF8); } catch { }
                return;
            }

            if (hasTriggerPlay)
            {
                if (NativeWin32.WM_DI_TRIGGER_PLAY != 0)
                {
                    IntPtr r;
                    NativeWin32.SendMessageTimeout(NativeWin32.HWND_BROADCAST, NativeWin32.WM_DI_TRIGGER_PLAY, IntPtr.Zero, IntPtr.Zero, 0x0002, 800, out r);
                }
                return;
            }

            if (hasProbe)
            {
                string report = PlayerFavoriteEngine.RunDiagnosticProbe();
                try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "di_player_probe.txt"), report, Encoding.UTF8); } catch { }
                return;
            }

            if (hasShutdownOnly)
            {
                RequestGracefulShutdownOfOtherInstances(1800);
                return;
            }

            if (hasReplace)
            {
                RequestGracefulShutdownOfOtherInstances(1800);
            }

            // Strict Session-Scoped Single-Instance Enforcement with Live Window Handshake (prevents ghost duplicates across desktops!)
            string desktopMutexName = SingleInstanceMutexName;
            bool ownsMutex = false;
            try
            {
                _singleInstanceMutex = new Mutex(false, desktopMutexName);
                try
                {
                    ownsMutex = _singleInstanceMutex.WaitOne(hasReplace ? 1500 : 0, false);
                }
                catch (AbandonedMutexException)
                {
                    ownsMutex = true;
                }
            }
            catch { ownsMutex = true; }

            if (!ownsMutex)
            {
                bool activatedLiveWindow = false;
                if (NativeWin32.WM_DI_ACTIVATE != 0)
                {
                    int selfPid;
                    using (var self = Process.GetCurrentProcess()) { selfPid = self.Id; }
                    var otherPids = new HashSet<uint>();
                    Process[] foundProcs = null;
                    try
                    {
                        foundProcs = Process.GetProcessesByName("DynamicIslandWin");
                        foreach (Process p in foundProcs)
                            if (p.Id != selfPid) otherPids.Add((uint)p.Id);
                    }
                    catch { }
                    finally
                    {
                        MultiPlayerMediaController.DisposeProcessArray(foundProcs);
                    }

                    if (otherPids.Count > 0)
                    {
                        NativeWin32.EnumWindows((hWnd, lParam) =>
                        {
                            uint wPid;
                            NativeWin32.GetWindowThreadProcessId(hWnd, out wPid);
                            if (otherPids.Contains(wPid) && NativeWin32.IsWindowVisible(hWnd))
                            {
                                IntPtr ack;
                                if (NativeWin32.SendMessageTimeout(hWnd, NativeWin32.WM_DI_ACTIVATE, IntPtr.Zero, IntPtr.Zero, 0x0002, 450, out ack) != IntPtr.Zero &&
                                    ack.ToInt64() == 0x4449)
                                {
                                    activatedLiveWindow = true;
                                    return false;
                                }
                            }
                            return true;
                        }, IntPtr.Zero);
                    }
                }

                if (activatedLiveWindow)
                    return;

                // Stale/zombie/other-desktop process held the mutex without a live window on this desktop -> self-heal!
                RequestGracefulShutdownOfOtherInstances(1500);
                try
                {
                    ownsMutex = _singleInstanceMutex.WaitOne(1200, false);
                }
                catch (AbandonedMutexException) { ownsMutex = true; }
                catch { ownsMutex = true; }
                if (!ownsMutex) return;
            }

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, exArgs) => { };
            AppDomain.CurrentDomain.UnhandledException += (s, exArgs) => { CleanupTrayIconSafe(); };
            AppDomain.CurrentDomain.ProcessExit += (s, e) => { CleanupTrayIconSafe(); };
            Application.ApplicationExit += (s, e) => { CleanupTrayIconSafe(); };
            SystemEvents.SessionEnding += (s, e) => { CleanupTrayIconSafe(); };

            NativeWin32.EnablePerMonitorDpiV2();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                var mainForm = new DynamicIslandOverlayForm();
                _trayIcon = new NotifyIcon();
                try
                {
                    _extractedTrayIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                    _trayIcon.Icon = _extractedTrayIcon ?? SystemIcons.Application;
                }
                catch
                {
                    _trayIcon.Icon = SystemIcons.Application;
                }
                _trayIcon.Text = "Dynamic Island for Windows";

                _trayIcon.MouseUp += (s, e) =>
                {
                    if (e.Button != MouseButtons.Right) return;
                    try { if (_trayMenu != null && !_trayMenu.IsDisposed) _trayMenu.RequestClose(); } catch { }
                    var tm = new IslandContextMenuForm();
                    tm.AddItem("Раскрыть островок", () => mainForm.ExpandIsland(), false, "open");
                    tm.AddItem("Пульт настроек (Kinetic Stage & Deck)...", () => mainForm.OpenSettingsDialog(), false, "gear");
                    tm.AddItem("Обновить программу (проверить обновления)...", () => mainForm.ShowUpdateDialog(true, null), false, "refresh");
                    tm.AddItem("Сбросить позицию по центру", () =>
                    {
                        var cfg = ConfigManager.Load();
                        cfg.top_margin = 8; cfg.horizontal_offset = 0;
                        cfg.idle_width = 310; cfg.idle_height = 36;
                        cfg.expanded_width = 520; cfg.expanded_height = 224;
                        ConfigManager.Save(cfg);
                        mainForm.PositionOnMonitor(cfg.monitor_index);
                    }, false, "center");
                    tm.AddSeparator();
                    tm.AddItem("Выйти из Dynamic Island", () =>
                    {
                        CleanupTrayIconSafe();
                        Application.Exit();
                    }, true, "power");
                    tm.FormClosed += (s2, e2) => { if (ReferenceEquals(_trayMenu, tm)) _trayMenu = null; try { tm.Dispose(); } catch { } };
                    _trayMenu = tm;
                    tm.ShowAt(Cursor.Position, null, true);
                };
                _trayIcon.MouseClick += (s, e) =>
                {
                    if (e.Button == MouseButtons.Left)
                        mainForm.ExpandIsland();
                };
                _trayIcon.Visible = true;

                Application.Run(mainForm);
            }
            finally
            {
                CleanupTrayIconSafe();
                if (ownsMutex && _singleInstanceMutex != null)
                {
                    try { _singleInstanceMutex.ReleaseMutex(); } catch { }
                    try { _singleInstanceMutex.Dispose(); } catch { }
                }
            }
        }
    }
}