// Language: C# (.NET 4.8 / Standalone Setup with Native GDI+ Island UI & IShellLinkW)
// File: dynamic_island/NativeInstaller.cs -> Compiles to DynamicIslandSetup.exe

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Dynamic Island for Windows — Setup")]
[assembly: AssemblyDescription("Installer for Dynamic Island desktop overlay on Windows 10 and Windows 11")]
[assembly: AssemblyConfiguration("Release")]
[assembly: AssemblyCompany("Miltanchik & Kayot (DynamicIslandWin)")]
[assembly: AssemblyProduct("Dynamic Island for Windows")]
[assembly: AssemblyCopyright("Copyright © 2026 Miltanchik & Kayot")]
[assembly: AssemblyTrademark("Dynamic Island for Windows")]
[assembly: AssemblyVersion("4.1.0.0")]
[assembly: AssemblyFileVersion("4.1.0.0")]
[assembly: AssemblyInformationalVersion("4.1.0")]

namespace DynamicIslandSetup
{
    internal static class NativeWin32
    {
        public const int WM_DPICHANGED = 0x02E0;
        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public const int HTCAPTION = 2;

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int cx, int cy);
        [DllImport("gdi32.dll", ExactSpelling = true)]
        public static extern bool DeleteObject(IntPtr hObject);
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);
        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("shell32.dll")]
        public static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessageW(string lpString);
        [DllImport("user32.dll")]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        public static bool IsWindows11OrNewer()
        {
            try { return Environment.OSVersion.Version.Major >= 10 && Environment.OSVersion.Version.Build >= 22000; }
            catch { return false; }
        }

        public static void EnablePerMonitorDpiV2()
        {
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch { }
            try { SetProcessDPIAware(); } catch { }
        }

        public static void BeginNativeCaptionDrag(IntPtr hwnd)
        {
            try
            {
                ReleaseCapture();
                SendMessage(hwnd, WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), IntPtr.Zero);
            }
            catch { }
        }

        public static float GetEffectiveBorderRadius(Form form, float win10Fallback)
        {
            if (IsWindows11OrNewer()) return 8.0f;
            return win10Fallback;
        }

        public static void ApplySmoothRoundedWindow(Form form, int radiusPx)
        {
            if (form == null || form.IsDisposed) return;
            try
            {
                if (IsWindows11OrNewer() && form.IsHandleCreated)
                {
                    int pref = 2; // DWMWCP_ROUND
                    if (DwmSetWindowAttribute(form.Handle, 33, ref pref, sizeof(int)) == 0)
                    {
                        if (form.Region != null)
                        {
                            Region oldRgn = form.Region;
                            form.Region = null;
                            try { oldRgn.Dispose(); } catch { }
                        }
                        return;
                    }
                }
            }
            catch { }

            IntPtr hrgn = IntPtr.Zero;
            try
            {
                hrgn = CreateRoundRectRgn(0, 0, form.Width + 1, form.Height + 1, radiusPx * 2, radiusPx * 2);
                if (hrgn != IntPtr.Zero)
                {
                    Region oldRgn = form.Region;
                    form.Region = Region.FromHrgn(hrgn);
                    if (oldRgn != null) { try { oldRgn.Dispose(); } catch { } }
                }
            }
            catch { }
            finally { if (hrgn != IntPtr.Zero) { try { DeleteObject(hrgn); } catch { } } }
        }

        public static void GracefulStopRunningApp()
        {
            int myPid = Process.GetCurrentProcess().Id;
            uint msg = RegisterWindowMessageW("DynamicIslandWin_GracefulShutdown_v3");
            if (msg != 0)
            {
                IntPtr res;
                SendMessageTimeout(new IntPtr(0xFFFF), msg, IntPtr.Zero, IntPtr.Zero, 0x0002, 500, out res);
            }
            int waited = 0;
            while (waited < 1600)
            {
                bool alive = false;
                Process[] procs = Process.GetProcessesByName("DynamicIslandWin");
                try
                {
                    for (int i = 0; i < procs.Length; i++)
                    {
                        try { if (procs[i].Id != myPid && !procs[i].HasExited) alive = true; } catch { }
                    }
                }
                finally
                {
                    for (int i = 0; i < procs.Length; i++) { try { procs[i].Dispose(); } catch { } }
                }
                if (!alive) return;
                Thread.Sleep(80);
                waited += 80;
            }
            Process[] killProcs = Process.GetProcessesByName("DynamicIslandWin");
            try
            {
                for (int i = 0; i < killProcs.Length; i++)
                {
                    try
                    {
                        if (killProcs[i].Id != myPid && !killProcs[i].HasExited)
                        {
                            killProcs[i].Kill();
                            killProcs[i].WaitForExit(800);
                        }
                    }
                    catch { }
                }
            }
            finally
            {
                for (int i = 0; i < killProcs.Length; i++) { try { killProcs[i].Dispose(); } catch { } }
            }
        }

        // Native Shell32 IShellLinkW COM Interface
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        internal class ShellLinkComObject { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        internal interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
            void Resolve(IntPtr hwnd, int fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        public static void CreateNativeShortcut(string lnkPath, string targetExe, string workDir, string iconPath, string description)
        {
            try
            {
                IShellLinkW link = (IShellLinkW)(new ShellLinkComObject());
                link.SetPath(targetExe);
                link.SetWorkingDirectory(workDir);
                link.SetIconLocation(iconPath, 0);
                link.SetDescription(description);
                IPersistFile file = (IPersistFile)link;
                file.Save(lnkPath, false);
            }
            catch { }
        }
    }

    public sealed class AppleInstallerForm : Form
    {
        private const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\DynamicIslandWin";
        private const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppRegName = "DynamicIslandWin";

        private const int LogicalW = 560;
        private const int LogicalH = 478;
        private float _dpiScale = 1.0f;

        private enum ConfirmMode { None = 0, UpdateExisting = 1, Uninstall = 2 }

        private string _installDir;
        private bool _optDesktopShortcut = true;
        private bool _optStartMenuShortcut = true;
        private bool _optAutostart = true;
        private bool _optLaunchNow = true;

        private float _installProgress = 0.0f;
        private bool _isInstalled = false;
        private bool _isInstalling = false;
        private bool _hasError = false;
        private ConfirmMode _confirmMode = ConfirmMode.None;
        private string _detectedOldVer = "";
        private string _statusMessage = "Автономный пакет установки • ваши настройки config.json сохраняются";

        private readonly List<KeyValuePair<RectangleF, Action>> _hits = new List<KeyValuePair<RectangleF, Action>>();
        private PointF _mousePt = new PointF(-999f, -999f);
        private int _lastHoverIdx = -1;
        private Bitmap _cachedIconBmp = null;

        // Island Obsidian + Cyan Glassmorphism Palette
        private static readonly Color ColChassis = Color.FromArgb(13, 15, 22);
        private static readonly Color ColHeader = Color.FromArgb(18, 21, 32);
        private static readonly Color ColCard = Color.FromArgb(20, 24, 36);
        private static readonly Color ColCardHover = Color.FromArgb(28, 34, 50);
        private static readonly Color ColBtnIdle = Color.FromArgb(26, 31, 46);
        private static readonly Color ColBtnHover = Color.FromArgb(38, 46, 68);
        private static readonly Color ColAccent = Color.FromArgb(34, 211, 238);
        private static readonly Color ColAccentHover = Color.FromArgb(72, 226, 250);
        private static readonly Color ColSuccess = Color.FromArgb(52, 211, 153);
        private static readonly Color ColSuccessHover = Color.FromArgb(74, 228, 172);
        private static readonly Color ColDangerBg = Color.FromArgb(62, 26, 34);
        private static readonly Color ColDangerHover = Color.FromArgb(98, 36, 46);
        private static readonly Color ColDangerFg = Color.FromArgb(255, 118, 128);
        private static readonly Color ColTextMain = Color.FromArgb(246, 248, 255);
        private static readonly Color ColTextSub = Color.FromArgb(166, 178, 202);
        private static readonly Color ColBorder = Color.FromArgb(46, 255, 255, 255);

        private readonly Font _fHeader = new Font("Consolas", 11.4f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fTitle = new Font("Segoe UI Semibold", 18.0f, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _fSub = new Font("Segoe UI", 12.0f, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _fRow = new Font("Segoe UI", 12.4f, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _fBtn = new Font("Consolas", 11.2f, FontStyle.Bold, GraphicsUnit.Pixel);
        private readonly Font _fSmall = new Font("Segoe UI", 11.0f, FontStyle.Regular, GraphicsUnit.Pixel);
        private readonly Font _fMonoSmall = new Font("Consolas", 10.6f, FontStyle.Bold, GraphicsUnit.Pixel);

        private readonly StringFormat _sfLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        private readonly StringFormat _sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        private readonly StringFormat _sfCenterWrap = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };

        public AppleInstallerForm()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _installDir = Path.Combine(localAppData, @"Programs\DynamicIslandWin");

            Text = "Установка Dynamic Island for Windows v" + GetInstallerVersionShort();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            KeyPreview = true;
            BackColor = ColChassis;
            ForeColor = ColTextMain;

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (Icon != null) _cachedIconBmp = Icon.ToBitmap();
            }
            catch { }

            ApplyDpiScale();
        }

        private void ApplyDpiScale()
        {
            float dpi = 96f;
            try
            {
                if (IsHandleCreated)
                {
                    uint d = NativeWin32.GetDpiForWindow(Handle);
                    if (d >= 72 && d <= 384) dpi = d;
                }
            }
            catch { }
            if (dpi == 96f)
            {
                try { using (Graphics g = CreateGraphics()) dpi = g.DpiX; } catch { }
            }
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            float s = Math.Max(0.85f, Math.Min(dpi / 96f, Math.Min((wa.Width - 28f) / LogicalW, (wa.Height - 28f) / LogicalH)));
            _dpiScale = s;
            ClientSize = new Size((int)Math.Round(LogicalW * s), (int)Math.Round(LogicalH * s));
            NativeWin32.ApplySmoothRoundedWindow(this, (int)Math.Round(14f * s));
        }

        private PointF ToLogical(Point p)
        {
            float s = Math.Max(0.5f, _dpiScale);
            return new PointF(p.X / s, p.Y / s);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyDpiScale();
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(
                wa.X + Math.Max(12, (wa.Width - Width) / 2),
                wa.Y + Math.Max(12, (wa.Height - Height) / 2));
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == NativeWin32.WM_DPICHANGED)
            {
                ApplyDpiScale();
                Invalidate();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                if (_confirmMode != ConfirmMode.None) { _confirmMode = ConfirmMode.None; Invalidate(); }
                else if (!_isInstalling) Close();
                return;
            }
            if (e.KeyCode == Keys.Enter && !_isInstalling)
            {
                e.Handled = true;
                if (_confirmMode == ConfirmMode.UpdateExisting) { _confirmMode = ConfirmMode.None; PerformInstall(false, true); }
                else if (_confirmMode == ConfirmMode.Uninstall) { _confirmMode = ConfirmMode.None; PerformUninstall(false, true); }
                else if (_isInstalled) Close();
                else PerformInstall(false, false);
                return;
            }
            base.OnKeyDown(e);
        }

        private static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            float d = Math.Max(2f, Math.Min(rad * 2f, Math.Min(r.Width, r.Height)));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private void DrawActionButton(Graphics g, RectangleF rc, string label, int style, bool enabled, Action onClick)
        {
            // style: 0 = neutral, 1 = cyan primary, 2 = emerald success, 3 = danger
            bool hov = enabled && rc.Contains(_mousePt);
            Color fill;
            Color border;
            Color fg;
            if (!enabled)
            {
                fill = Color.FromArgb(24, 28, 40);
                border = Color.FromArgb(30, 255, 255, 255);
                fg = Color.FromArgb(110, 120, 140);
            }
            else if (style == 1)
            {
                fill = hov ? ColAccentHover : ColAccent;
                border = Color.FromArgb(215, 255, 255, 255);
                fg = Color.FromArgb(10, 14, 22);
            }
            else if (style == 2)
            {
                fill = hov ? ColSuccessHover : ColSuccess;
                border = Color.FromArgb(215, 255, 255, 255);
                fg = Color.FromArgb(10, 18, 16);
            }
            else if (style == 3)
            {
                fill = hov ? ColDangerHover : ColDangerBg;
                border = Color.FromArgb(hov ? 185 : 115, 248, 113, 113);
                fg = ColDangerFg;
            }
            else
            {
                fill = hov ? ColBtnHover : ColBtnIdle;
                border = Color.FromArgb(hov ? 110 : 54, 255, 255, 255);
                fg = ColTextMain;
            }

            using (GraphicsPath p = RoundRect(rc, 8f))
            using (var br = new SolidBrush(fill))
            using (var pen = new Pen(border, 1f))
            using (var tb = new SolidBrush(fg))
            {
                g.FillPath(br, p);
                g.DrawPath(pen, p);
                g.DrawString(label, _fBtn, tb, rc, _sfCenter);
            }
            if (enabled && onClick != null)
                _hits.Add(new KeyValuePair<RectangleF, Action>(rc, onClick));
        }

        private void DrawToggleRow(Graphics g, float x, float y, float w, float h, string label, bool checkedVal, Action onToggle)
        {
            var rowRc = new RectangleF(x, y, w, h);
            bool hov = !_isInstalling && _confirmMode == ConfirmMode.None && rowRc.Contains(_mousePt);
            if (hov)
            {
                using (var hb = new SolidBrush(Color.FromArgb(16, 255, 255, 255)))
                    g.FillRectangle(hb, x + 2f, y + 1f, w - 4f, h - 2f);
            }

            using (var tb = new SolidBrush(ColTextMain))
                g.DrawString(label, _fRow, tb, new RectangleF(x + 14f, y, w - 76f, h), _sfLeft);

            var swRc = new RectangleF(x + w - 54f, y + (h - 22f) / 2f, 40f, 22f);
            using (GraphicsPath sp = RoundRect(swRc, 11f))
            using (var sb = new SolidBrush(checkedVal ? ColAccent : Color.FromArgb(46, 52, 68)))
            using (var spen = new Pen(Color.FromArgb(checkedVal ? 160 : 48, 255, 255, 255), 1f))
            {
                g.FillPath(sb, sp);
                g.DrawPath(spen, sp);
            }

            float knobX = checkedVal ? (swRc.Right - 20f) : (swRc.X + 2f);
            using (var kb = new SolidBrush(checkedVal ? Color.FromArgb(10, 14, 22) : Color.FromArgb(228, 232, 242)))
                g.FillEllipse(kb, knobX, swRc.Y + 2f, 18f, 18f);

            if (!_isInstalling && _confirmMode == ConfirmMode.None && onToggle != null)
                _hits.Add(new KeyValuePair<RectangleF, Action>(rowRc, onToggle));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform(_dpiScale, _dpiScale);
            _hits.Clear();

            float W = LogicalW;
            float H = LogicalH;
            string ver = GetInstallerVersionShort();

            using (var bg = new SolidBrush(ColChassis))
                g.FillRectangle(bg, 0f, 0f, W, H);

            // Ambient cyan top sheen matching island dialogs
            using (var sheen = new LinearGradientBrush(new RectangleF(0f, 0f, W, 110f),
                Color.FromArgb(24, ColAccent.R, ColAccent.G, ColAccent.B),
                Color.FromArgb(0, ColAccent.R, ColAccent.G, ColAccent.B),
                LinearGradientMode.Vertical))
                g.FillRectangle(sheen, 0f, 0f, W, 110f);

            // Header bar (y = 0..44)
            using (var hb = new SolidBrush(ColHeader))
            using (var hpen = new Pen(ColBorder, 1f))
            {
                g.FillRectangle(hb, 0f, 0f, W, 44f);
                g.DrawLine(hpen, 0f, 44f, W, 44f);
            }

            // Island live badge in header
            using (var dotBr = new SolidBrush(ColAccent))
                g.FillEllipse(dotBr, 16f, 17f, 10f, 10f);

            using (var ht = new SolidBrush(ColTextMain))
            using (var hv = new SolidBrush(ColTextSub))
            {
                g.DrawString("DYNAMIC ISLAND  •  УСТАНОВЩИК", _fHeader, ht, new RectangleF(34f, 0f, 280f, 44f), _sfLeft);
                g.DrawString("v" + ver, _fMonoSmall, hv, new RectangleF(W - 178f, 0f, 70f, 44f), _sfCenter);
            }
            DrawActionButton(g, new RectangleF(W - 102f, 9f, 88f, 26f), "ЗАКРЫТЬ ✕", 0, !_isInstalling, () => Close());

            // Hero preview capsule + subtitle
            var previewPill = new RectangleF((W - 246f) / 2f, 56f, 246f, 34f);
            using (GraphicsPath pp = RoundRect(previewPill, 17f))
            using (var pb = new SolidBrush(Color.FromArgb(250, 7, 9, 14)))
            using (var pPen = new Pen(Color.FromArgb(145, ColAccent.R, ColAccent.G, ColAccent.B), 1.3f))
            using (var txtBr = new SolidBrush(ColTextMain))
            {
                g.FillPath(pb, pp);
                g.DrawPath(pPen, pp);
                if (_cachedIconBmp != null)
                    g.DrawImage(_cachedIconBmp, new RectangleF(previewPill.X + 8f, previewPill.Y + 5f, 24f, 24f));
                g.DrawString("Dynamic Island  •  v" + ver, _fMonoSmall, txtBr,
                    new RectangleF(previewPill.X + 34f, previewPill.Y, previewPill.Width - 42f, previewPill.Height), _sfCenter);
            }

            using (var brWhite = new SolidBrush(ColTextMain))
            using (var brMuted = new SolidBrush(ColTextSub))
            {
                g.DrawString("Установка Dynamic Island", _fTitle, brWhite, new RectangleF(24f, 96f, W - 48f, 26f), _sfCenter);
                g.DrawString("Нативный оверлей для Windows 10 / 11 (64-bit)  •  by Miltanchik & Kayot", _fSub, brMuted, new RectangleF(24f, 122f, W - 48f, 18f), _sfCenter);
            }

            float cardX = 24f;
            float cardW = W - 48f;
            float curY = 150f;

            // Install path card
            var pathCard = new RectangleF(cardX, curY, cardW, 44f);
            using (GraphicsPath cp = RoundRect(pathCard, 10f))
            using (var cb = new SolidBrush(ColCard))
            using (var cPen = new Pen(ColBorder, 1f))
            {
                g.FillPath(cb, cp);
                g.DrawPath(cPen, cp);
            }
            using (var lblBr = new SolidBrush(ColTextSub))
            using (var valBr = new SolidBrush(ColTextMain))
            {
                g.DrawString("ПАПКА:", _fMonoSmall, lblBr, new RectangleF(cardX + 12f, curY, 52f, 44f), _sfLeft);
                g.DrawString(_installDir, _fSmall, valBr, new RectangleF(cardX + 64f, curY, cardW - 178f, 44f), _sfLeft);
            }
            DrawActionButton(g, new RectangleF(cardX + cardW - 104f, curY + 8f, 94f, 28f), "ОБЗОР…", 0, !_isInstalling && _confirmMode == ConfirmMode.None, () =>
            {
                using (var fbd = new FolderBrowserDialog())
                {
                    fbd.Description = "Выберите папку для установки Dynamic Island";
                    fbd.SelectedPath = _installDir;
                    if (fbd.ShowDialog(this) == DialogResult.OK)
                    {
                        _installDir = fbd.SelectedPath;
                        _isInstalled = false;
                        _hasError = false;
                        Invalidate();
                    }
                }
            });

            curY += 54f;

            // Options card OR Inline dark confirmation card (zero light MessageBox!)
            float rowH = 38f;
            var optCard = new RectangleF(cardX, curY, cardW, rowH * 4f);
            using (GraphicsPath op = RoundRect(optCard, 10f))
            using (var ob = new SolidBrush(ColCard))
            using (var oPen = new Pen(_confirmMode != ConfirmMode.None
                ? Color.FromArgb(140, _confirmMode == ConfirmMode.Uninstall ? ColDangerFg.R : ColAccent.R, _confirmMode == ConfirmMode.Uninstall ? ColDangerFg.G : ColAccent.G, _confirmMode == ConfirmMode.Uninstall ? ColDangerFg.B : ColAccent.B)
                : ColBorder, 1f))
            {
                g.FillPath(ob, op);
                g.DrawPath(oPen, op);
            }

            if (_confirmMode == ConfirmMode.UpdateExisting)
            {
                using (var tBr = new SolidBrush(ColAccent))
                using (var bBr = new SolidBrush(ColTextMain))
                using (var sBr = new SolidBrush(ColTextSub))
                {
                    g.DrawString("ОБНАРУЖЕНА УСТАНОВЛЕННАЯ ВЕРСИЯ v" + _detectedOldVer, _fHeader, tBr, new RectangleF(optCard.X + 16f, optCard.Y + 18f, optCard.Width - 32f, 22f), _sfCenter);
                    g.DrawString(string.Format("Обновить Dynamic Island с v{0} до v{1}?\nВсе ваши настройки, закреплённый док, профили игр и заметки сохранятся.", _detectedOldVer, ver),
                        _fRow, bBr, new RectangleF(optCard.X + 20f, optCard.Y + 46f, optCard.Width - 40f, 48f), _sfCenterWrap);
                    g.DrawString("Enter — обновить  •  Esc — отмена", _fSmall, sBr, new RectangleF(optCard.X + 16f, optCard.Y + 96f, optCard.Width - 32f, 18f), _sfCenter);
                }
                DrawActionButton(g, new RectangleF(optCard.X + 68f, optCard.Bottom - 40f, 200f, 30f), "ОБНОВИТЬ ДО v" + ver, 1, true, () =>
                {
                    _confirmMode = ConfirmMode.None;
                    PerformInstall(false, true);
                });
                DrawActionButton(g, new RectangleF(optCard.X + 280f, optCard.Bottom - 40f, 164f, 30f), "ОТМЕНА", 0, true, () =>
                {
                    _confirmMode = ConfirmMode.None;
                    Invalidate();
                });
            }
            else if (_confirmMode == ConfirmMode.Uninstall)
            {
                using (var tBr = new SolidBrush(ColDangerFg))
                using (var bBr = new SolidBrush(ColTextMain))
                using (var sBr = new SolidBrush(ColTextSub))
                {
                    g.DrawString("ПОДТВЕРЖДЕНИЕ УДАЛЕНИЯ", _fHeader, tBr, new RectangleF(optCard.X + 16f, optCard.Y + 18f, optCard.Width - 32f, 22f), _sfCenter);
                    g.DrawString("Удалить Dynamic Island, ярлыки и запись из автозагрузки Windows?\nФайл настроек в %AppData% останется нетронутым.",
                        _fRow, bBr, new RectangleF(optCard.X + 20f, optCard.Y + 46f, optCard.Width - 40f, 48f), _sfCenterWrap);
                    g.DrawString("Enter — удалить  •  Esc — отмена", _fSmall, sBr, new RectangleF(optCard.X + 16f, optCard.Y + 96f, optCard.Width - 32f, 18f), _sfCenter);
                }
                DrawActionButton(g, new RectangleF(optCard.X + 68f, optCard.Bottom - 40f, 200f, 30f), "ДА, УДАЛИТЬ", 3, true, () =>
                {
                    _confirmMode = ConfirmMode.None;
                    PerformUninstall(false, true);
                });
                DrawActionButton(g, new RectangleF(optCard.X + 280f, optCard.Bottom - 40f, 164f, 30f), "ОТМЕНА", 0, true, () =>
                {
                    _confirmMode = ConfirmMode.None;
                    Invalidate();
                });
            }
            else
            {
                using (var linePen = new Pen(Color.FromArgb(20, 255, 255, 255), 1f))
                {
                    for (int i = 1; i < 4; i++)
                        g.DrawLine(linePen, cardX + 14f, curY + i * rowH, cardX + cardW - 14f, curY + i * rowH);
                }

                DrawToggleRow(g, cardX, curY + 0f * rowH, cardW, rowH, "Создать ярлык «Dynamic Island» на Рабочем столе", _optDesktopShortcut, () => { _optDesktopShortcut = !_optDesktopShortcut; Invalidate(); });
                DrawToggleRow(g, cardX, curY + 1f * rowH, cardW, rowH, "Добавить в меню «Пуск» и список программ Windows", _optStartMenuShortcut, () => { _optStartMenuShortcut = !_optStartMenuShortcut; Invalidate(); });
                DrawToggleRow(g, cardX, curY + 2f * rowH, cardW, rowH, "Запускать автоматически при входе в Windows", _optAutostart, () => { _optAutostart = !_optAutostart; Invalidate(); });
                DrawToggleRow(g, cardX, curY + 3f * rowH, cardW, rowH, "Запустить Dynamic Island сразу после установки", _optLaunchNow, () => { _optLaunchNow = !_optLaunchNow; Invalidate(); });
            }

            curY += rowH * 4f + 16f;

            // Progress track
            var progGroove = new RectangleF(cardX, curY, cardW, 7f);
            using (GraphicsPath pg = RoundRect(progGroove, 3.5f))
            using (var pgb = new SolidBrush(Color.FromArgb(30, 36, 52)))
                g.FillPath(pgb, pg);

            if (_installProgress > 0.01f)
            {
                var progFill = new RectangleF(cardX, curY, Math.Max(10f, cardW * _installProgress), 7f);
                using (GraphicsPath pf = RoundRect(progFill, 3.5f))
                using (var pfb = new LinearGradientBrush(progFill, ColAccent, ColSuccess, 0f))
                    g.FillPath(pfb, pf);
            }

            // Status text
            Color stColor = _hasError ? ColDangerFg : (_isInstalled ? ColSuccess : ColTextSub);
            using (var stBr = new SolidBrush(stColor))
                g.DrawString(_statusMessage, _fSmall, stBr, new RectangleF(cardX, curY + 12f, cardW, 28f), _sfCenterWrap);

            // Bottom action buttons
            float btnY = H - 56f;
            float uninstW = 124f;
            float primaryW = cardW - uninstW - 10f;
            string primaryLbl = _isInstalling ? "УСТАНОВКА…"
                : (_isInstalled ? "✓ ГОТОВО (ЗАКРЫТЬ)" : ("УСТАНОВИТЬ DYNAMIC ISLAND v" + ver));
            int primaryStyle = _isInstalled ? 2 : 1;

            DrawActionButton(g, new RectangleF(cardX, btnY, primaryW, 38f), primaryLbl, primaryStyle, !_isInstalling && _confirmMode == ConfirmMode.None, () =>
            {
                if (_isInstalled) Close();
                else PerformInstall(false, false);
            });
            DrawActionButton(g, new RectangleF(cardX + primaryW + 10f, btnY, uninstW, 38f), "УДАЛИТЬ", 3, !_isInstalling && _confirmMode == ConfirmMode.None, () =>
            {
                PerformUninstall(false, false);
            });

            // Aligned outer window border (8px on Win11 DWM, 14px on Win10)
            float outerRad = NativeWin32.GetEffectiveBorderRadius(this, 14f);
            using (GraphicsPath wp = RoundRect(new RectangleF(0.6f, 0.6f, W - 1.2f, H - 1.2f), outerRad))
            using (var wPen = new Pen(Color.FromArgb(62, 255, 255, 255), 1.2f))
                g.DrawPath(wPen, wp);
        }

        private void StepProgress(float target, string msg, int sleepMs = 90)
        {
            _statusMessage = msg;
            _installProgress = target;
            _hasError = false;
            Invalidate();
            Update();
            Application.DoEvents();
            if (sleepMs > 0) Thread.Sleep(sleepMs);
        }

        public void PerformInstall(bool silent = false, bool skipConfirm = false)
        {
            if (_isInstalling) return;

            string appVer = GetInstallerVersionShort();
            string existingExe = Path.Combine(_installDir, "DynamicIslandWin.exe");
            if (!silent && !skipConfirm && File.Exists(existingExe))
            {
                string oldVer = "";
                try
                {
                    var fvi = FileVersionInfo.GetVersionInfo(existingExe);
                    if (fvi != null && !string.IsNullOrEmpty(fvi.FileVersion))
                    {
                        oldVer = fvi.FileVersion;
                        if (oldVer.EndsWith(".0")) oldVer = oldVer.Substring(0, oldVer.Length - 2);
                    }
                }
                catch { }

                if (!string.IsNullOrEmpty(oldVer) && !string.Equals(oldVer, appVer, StringComparison.OrdinalIgnoreCase))
                {
                    _detectedOldVer = oldVer;
                    _confirmMode = ConfirmMode.UpdateExisting;
                    Invalidate();
                    return;
                }
            }

            _isInstalling = true;
            _hasError = false;
            _confirmMode = ConfirmMode.None;
            try
            {
                StepProgress(0.20f, "Остановка запущенных экземпляров…", silent ? 5 : 80);

                NativeWin32.GracefulStopRunningApp();

                if (!Directory.Exists(_installDir))
                    Directory.CreateDirectory(_installDir);

                foreach (string oldFile in Directory.GetFiles(_installDir, "*.old"))
                {
                    try { File.Delete(oldFile); } catch { }
                }

                StepProgress(0.55f, "Распаковка DynamicIslandWin.exe v" + appVer + "…", silent ? 5 : 100);

                string targetExe = Path.Combine(_installDir, "DynamicIslandWin.exe");
                string targetIco = Path.Combine(_installDir, "DynamicIslandWin.ico");
                string targetUninst = Path.Combine(_installDir, "Uninstall.exe");

                SafeExtractEmbeddedResource("DynamicIslandWin.App.bin", targetExe);
                SafeExtractEmbeddedResource("DynamicIslandWin.App.ico", targetIco);

                if (!string.Equals(Application.ExecutablePath, targetUninst, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        if (File.Exists(targetUninst))
                        {
                            try { File.Delete(targetUninst); }
                            catch { File.Move(targetUninst, targetUninst + "." + Environment.TickCount + ".old"); }
                        }
                        File.Copy(Application.ExecutablePath, targetUninst, true);
                    }
                    catch { }
                }

                StepProgress(0.82f, "Создание ярлыков и регистрация в Windows…", silent ? 5 : 100);

                if (_optDesktopShortcut)
                {
                    string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    string dLnk = Path.Combine(desktopDir, "Dynamic Island.lnk");
                    if (File.Exists(dLnk)) { try { File.Delete(dLnk); } catch { } }
                    NativeWin32.CreateNativeShortcut(dLnk, targetExe, _installDir, targetIco, "Dynamic Island for Windows 10/11");
                }

                if (_optStartMenuShortcut)
                {
                    string startMenuDir = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                    string sLnk = Path.Combine(startMenuDir, "Dynamic Island.lnk");
                    if (File.Exists(sLnk)) { try { File.Delete(sLnk); } catch { } }
                    NativeWin32.CreateNativeShortcut(sLnk, targetExe, _installDir, targetIco, "Dynamic Island for Windows 10/11");
                }

                try { NativeWin32.SHChangeNotify(0x08000000, 0x0000, IntPtr.Zero, IntPtr.Zero); } catch { }

                try
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallRegPath))
                    {
                        if (k != null)
                        {
                            k.SetValue("DisplayName", "Dynamic Island for Windows 10/11");
                            k.SetValue("DisplayVersion", appVer);
                            k.SetValue("Publisher", "Miltanchik & Kayot (DynamicIslandWin)");
                            k.SetValue("DisplayIcon", targetExe);
                            k.SetValue("InstallLocation", _installDir);
                            k.SetValue("UninstallString", "\"" + targetUninst + "\" --uninstall");
                            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                            k.SetValue("EstimatedSize", 1200, RegistryValueKind.DWord);
                        }
                    }
                }
                catch { }

                try
                {
                    using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(RunRegPath, true))
                    {
                        if (rk != null)
                        {
                            if (_optAutostart) rk.SetValue(AppRegName, "\"" + targetExe + "\"");
                            else rk.DeleteValue(AppRegName, false);
                        }
                    }
                }
                catch { }

                _isInstalled = true;
                StepProgress(1.0f, "✓ Установлено! Dynamic Island v" + appVer + (_optLaunchNow ? " запущен вверху экрана." : " готов к запуску."), silent ? 5 : 80);

                if (_optLaunchNow && File.Exists(targetExe))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = targetExe,
                        Arguments = "--replace",
                        WorkingDirectory = _installDir,
                        UseShellExecute = false
                    });
                }

                if (!silent)
                {
                    TopMost = false;
                    Invalidate();
                }
            }
            catch (Exception ex)
            {
                _hasError = true;
                _isInstalled = false;
                _statusMessage = "Ошибка установки: " + ex.Message;
                Invalidate();
            }
            finally
            {
                _isInstalling = false;
                Invalidate();
            }
        }

        public void PerformUninstall(bool silent = false, bool skipConfirm = false)
        {
            if (_isInstalling) return;
            if (!silent && !skipConfirm)
            {
                _confirmMode = ConfirmMode.Uninstall;
                Invalidate();
                return;
            }
            try
            {
                _hasError = false;
                _confirmMode = ConfirmMode.None;
                NativeWin32.GracefulStopRunningApp();

                string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Dynamic Island.lnk");
                string startLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Dynamic Island.lnk");
                if (File.Exists(desktopLnk)) File.Delete(desktopLnk);
                if (File.Exists(startLnk)) File.Delete(startLnk);

                try { Registry.CurrentUser.DeleteSubKeyTree(UninstallRegPath, false); } catch { }
                try
                {
                    using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(RunRegPath, true))
                    {
                        if (rk != null) rk.DeleteValue(AppRegName, false);
                    }
                }
                catch { }

                string targetExe = Path.Combine(_installDir, "DynamicIslandWin.exe");
                if (File.Exists(targetExe))
                {
                    try { File.Delete(targetExe); } catch { }
                }

                _installProgress = 0.0f;
                _isInstalled = false;
                _statusMessage = "✓ Dynamic Island полностью удалён из системы и автозагрузки.";
                Invalidate();
            }
            catch (Exception ex)
            {
                _hasError = true;
                _statusMessage = "Ошибка удаления: " + ex.Message;
                Invalidate();
            }
        }

        private static string GetInstallerVersionShort()
        {
            try
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                if (v != null) return v.Major + "." + v.Minor + "." + v.Build;
            }
            catch { }
            return "4.1.0";
        }

        private static void SafeExtractEmbeddedResource(string resourceName, string outPath)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (s == null) throw new InvalidOperationException("Встроенный ресурс не найден: " + resourceName);

                for (int attempt = 0; attempt < 6; attempt++)
                {
                    try
                    {
                        if (File.Exists(outPath))
                        {
                            try { File.Delete(outPath); }
                            catch
                            {
                                string bak = outPath + "." + Environment.TickCount + ".old";
                                File.Move(outPath, bak);
                            }
                        }
                        using (FileStream fs = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.Read))
                        {
                            s.Position = 0;
                            s.CopyTo(fs);
                        }
                        return;
                    }
                    catch
                    {
                        if (attempt == 5) throw;
                        Thread.Sleep(150);
                    }
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _mousePt = ToLogical(e.Location);
            int hitIdx = -1;
            for (int i = 0; i < _hits.Count; i++)
            {
                if (_hits[i].Key.Contains(_mousePt)) { hitIdx = i; break; }
            }
            Cursor = hitIdx >= 0 ? Cursors.Hand : Cursors.Default;
            if (hitIdx != _lastHoverIdx)
            {
                _lastHoverIdx = hitIdx;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _mousePt = new PointF(-999f, -999f);
            if (_lastHoverIdx != -1) { _lastHoverIdx = -1; Invalidate(); }
            Cursor = Cursors.Default;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            PointF pt = ToLogical(e.Location);
            for (int i = _hits.Count - 1; i >= 0; i--)
            {
                if (_hits[i].Key.Contains(pt))
                {
                    _hits[i].Value();
                    return;
                }
            }
            if (pt.Y < 48f)
                NativeWin32.BeginNativeCaptionDrag(Handle);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (Region != null) { Region r = Region; Region = null; r.Dispose(); } } catch { }
                try { if (Icon != null) { Icon ic = Icon; Icon = null; ic.Dispose(); } } catch { }
                try { if (_cachedIconBmp != null) { _cachedIconBmp.Dispose(); _cachedIconBmp = null; } } catch { }
                try { _fHeader.Dispose(); _fTitle.Dispose(); _fSub.Dispose(); _fRow.Dispose(); _fBtn.Dispose(); _fSmall.Dispose(); _fMonoSmall.Dispose(); } catch { }
                try { _sfLeft.Dispose(); _sfCenter.Dispose(); _sfCenterWrap.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            try { NativeWin32.EnablePerMonitorDpiV2(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            using (var form = new AppleInstallerForm())
            {
                if (args != null && args.Length > 0)
                {
                    foreach (string a in args)
                    {
                        string low = (a ?? "").ToLowerInvariant();
                        if (low == "--silent" || low == "/verysilent" || low == "/silent")
                        {
                            form.PerformInstall(true, true);
                            return;
                        }
                        if (low == "--uninstall" || low == "/uninstall")
                        {
                            form.PerformUninstall(false, false);
                            Application.Run(form);
                            return;
                        }
                    }
                }
                Application.Run(form);
            }
        }
    }
}
