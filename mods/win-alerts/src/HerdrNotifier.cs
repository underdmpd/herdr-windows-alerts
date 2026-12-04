using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace HerdrNotifier
{
    internal static class Program
    {
        private const string Scheme = "herdr-alert";
        private const string Aumid = "Herdr.Desktop.Alerts";
        private const int SW_SHOW = 5;
        private const int SW_SHOWNOACTIVATE = 4;
        private const int SW_RESTORE = 9;
        private const uint GW_OWNER = 4;
        private const byte VK_MENU = 0x12;
        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int dwProcessId);

        [DllImport("user32.dll")]
        private static extern void SwitchToThisWindow(IntPtr hWnd, bool fAltTab);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("ntdll.dll")]
        private static extern int NtQueryWnfStateData(
            ref ulong StateName,
            IntPtr TypeId,
            IntPtr ExplicitScope,
            out uint ChangeStamp,
            byte[] Buffer,
            ref uint BufferSize);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

        private static float GetSystemDpiScale()
        {
            IntPtr dc = IntPtr.Zero;
            try
            {
                dc = GetDC(IntPtr.Zero);
                if (dc != IntPtr.Zero)
                {
                    int dpiX = GetDeviceCaps(dc, 88); // LOGPIXELSX
                    if (dpiX >= 96 && dpiX <= 480)
                    {
                        return dpiX / 96.0f;
                    }
                }
            }
            catch { }
            finally
            {
                if (dc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, dc);
            }
            return 1.0f;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }

            if (args == null || args.Length == 0)
            {
                return 0;
            }

            string cmd = (args[0] ?? "").Trim().ToLowerInvariant();
            try
            {
                if (cmd == "register")
                {
                    RegisterProtocol();
                    return 0;
                }
                if (cmd == "post")
                {
                    if (args.Length < 2)
                    {
                        LogError("post: missing payload json path");
                        return 2;
                    }
                    PostToast(args[1]);
                    return 0;
                }
                if (cmd == "popup")
                {
                    if (args.Length < 2)
                    {
                        LogError("popup: missing payload json path");
                        return 2;
                    }
                    ShowFloatingBanner(args[1]);
                    return 0;
                }
                if (cmd == "open")
                {
                    string rawUri = args.Length >= 2 ? args[1] : "";
                    OpenFocus(rawUri);
                    return 0;
                }
                LogError("unknown command: " + cmd);
                return 2;
            }
            catch (Exception ex)
            {
                LogError(cmd + ": " + ex.ToString());
                return 1;
            }
        }

        private static string GetAppHome()
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(profile, ".config", "herdr-app");
        }

        private static string GetHerdrExePath()
        {
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string installed = Path.Combine(localApp, "Programs", "herdr-app", "herdr-app.exe");
            if (File.Exists(installed))
            {
                return installed;
            }
            try
            {
                foreach (Process p in Process.GetProcessesByName("herdr-app"))
                {
                    try
                    {
                        string pPath = p.MainModule != null ? p.MainModule.FileName : null;
                        if (!string.IsNullOrEmpty(pPath) && File.Exists(pPath))
                        {
                            return pPath;
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            return installed;
        }

        private static void LogError(string message)
        {
            try
            {
                string logPath = Path.Combine(GetAppHome(), ".win-alerts-last.log");
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message + Environment.NewLine;
                File.AppendAllText(logPath, line, Encoding.UTF8);
            }
            catch { }
        }

        private static void RegisterProtocol()
        {
            string exePath = Process.GetCurrentProcess().MainModule.FileName;
            string rootKey = @"Software\Classes\" + Scheme;

            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(rootKey))
            {
                if (key == null) throw new InvalidOperationException("Cannot create HKCU\\" + rootKey);
                key.SetValue("", "URL:Herdr Alert Protocol");
                key.SetValue("URL Protocol", "");
            }

            using (RegistryKey iconKey = Registry.CurrentUser.CreateSubKey(rootKey + @"\DefaultIcon"))
            {
                if (iconKey != null)
                {
                    iconKey.SetValue("", "\"" + GetHerdrExePath() + "\",0");
                }
            }

            using (RegistryKey cmdKey = Registry.CurrentUser.CreateSubKey(rootKey + @"\shell\open\command"))
            {
                if (cmdKey == null) throw new InvalidOperationException("Cannot create protocol open command key");
                cmdKey.SetValue("", "\"" + exePath + "\" open \"%1\"");
            }

            // Register a clean WinRT AppUserModelId (no backslashes!) so Windows 11 Settings -> Notifications
            // lists "Herdr" properly and can add it to Do Not Disturb Priority list.
            try
            {
                string iconPng = EnsureHerdrIconPng(Path.GetDirectoryName(exePath));
                using (RegistryKey aumidKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + Aumid))
                {
                    if (aumidKey != null)
                    {
                        aumidKey.SetValue("DisplayName", "Herdr");
                        if (!string.IsNullOrEmpty(iconPng) && File.Exists(iconPng))
                        {
                            aumidKey.SetValue("IconUri", iconPng);
                            aumidKey.SetValue("IconBackgroundColor", "FF1E1E2E");
                        }
                    }
                }
            }
            catch { }
        }

        private static string EnsureHerdrIconPng(string binDir)
        {
            try
            {
                string pngPath = Path.Combine(binDir ?? "", "herdr-icon.png");
                if (File.Exists(pngPath)) return pngPath;
                string exe = GetHerdrExePath();
                if (!File.Exists(exe)) return "";
                using (Icon ic = Icon.ExtractAssociatedIcon(exe))
                {
                    if (ic == null) return "";
                    using (Bitmap bmp = ic.ToBitmap())
                    {
                        bmp.Save(pngPath, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                return pngPath;
            }
            catch
            {
                return "";
            }
        }

        // Check Windows 11 Do Not Disturb / Focus Assist state via WNF_SHEL_QUIETHOURS_ACTIVE_PROFILE_CHANGED.
        // Returns true when DND is active (1 = PriorityOnly, 2 = AlarmsOnly), meaning Windows will hide normal
        // toast banners silently in Action Center unless we also show our non-intrusive floating popup card.
        private static bool IsWindowsDndActive()
        {
            try
            {
                ulong state = 0x0D83063EA3BF1C75UL;
                uint stamp = 0;
                byte[] buf = new byte[64];
                uint size = (uint)buf.Length;
                int status = NtQueryWnfStateData(ref state, IntPtr.Zero, IntPtr.Zero, out stamp, buf, ref size);
                if (status == 0 && size >= 4)
                {
                    int val = BitConverter.ToInt32(buf, 0);
                    return val != 0;
                }
            }
            catch { }
            return false;
        }

        private static int GetInt(Dictionary<string, object> dict, string key, int fallback)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                int parsed;
                if (int.TryParse(Convert.ToString(val), out parsed)) return parsed;
            }
            return fallback;
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                return Convert.ToString(val) ?? "";
            }
            return "";
        }

        private static bool GetBool(Dictionary<string, object> dict, string key, bool fallback)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                if (val is bool) return (bool)val;
                bool parsed;
                if (bool.TryParse(Convert.ToString(val), out parsed)) return parsed;
            }
            return fallback;
        }

        private static string SanitizeId(string value, int maxLen)
        {
            if (string.IsNullOrEmpty(value)) return "";
            StringBuilder sb = new StringBuilder(maxLen);
            for (int i = 0; i < value.Length && sb.Length < maxLen; i++)
            {
                char c = value[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_')
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static void PlayWindowsAlertSound(string kind)
        {
            try
            {
                string mediaDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    "Media");
                string[] candidates = kind == "blocked"
                    ? new[] { "Windows Notify Messaging.wav", "Windows Notify Calendar.wav", "Windows Notify System Generic.wav", "notify.wav" }
                    : new[] { "Windows Notify System Generic.wav", "Windows Notify.wav", "Windows Foreground.wav", "notify.wav" };
                foreach (string name in candidates)
                {
                    string path = Path.Combine(mediaDir, name);
                    if (File.Exists(path))
                    {
                        using (SoundPlayer player = new SoundPlayer(path))
                        {
                            player.Play(); // Async playback synchronized right when the card renders
                        }
                        return;
                    }
                }
                SystemSounds.Asterisk.Play();
            }
            catch { }
        }

        private static void PostToast(string jsonPath)
        {
            string raw;
            try
            {
                raw = File.ReadAllText(jsonPath, Encoding.UTF8);
            }
            finally
            {
                try { File.Delete(jsonPath); } catch { }
            }

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            Dictionary<string, object> data = serializer.Deserialize<Dictionary<string, object>>(raw);
            if (data == null)
            {
                throw new InvalidOperationException("Invalid toast JSON payload");
            }

            string title = GetString(data, "title").Trim();
            string tab = GetString(data, "tab").Trim();
            string message = GetString(data, "message").Trim();
            string terminal = GetString(data, "terminal").Trim();
            string pane = GetString(data, "pane").Trim();
            string tabId = GetString(data, "tabId").Trim();
            string tag = SanitizeId(GetString(data, "tag"), 16);
            string group = SanitizeId(GetString(data, "group"), 16);
            string kind = GetString(data, "kind").Trim().ToLowerInvariant();
            bool silent = GetBool(data, "silent", false);
            string appId = GetString(data, "appId").Trim();
            if (string.IsNullOrEmpty(appId))
            {
                appId = Aumid;
            }
            string popupMode = GetString(data, "popup").Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(popupMode))
            {
                popupMode = "auto";
            }

            if (string.IsNullOrEmpty(title))
            {
                title = "Herdr";
            }

            List<string> queryParts = new List<string>();
            if (!string.IsNullOrEmpty(terminal)) queryParts.Add("terminal=" + Uri.EscapeDataString(terminal));
            if (!string.IsNullOrEmpty(pane)) queryParts.Add("pane=" + Uri.EscapeDataString(pane));
            if (!string.IsNullOrEmpty(tabId)) queryParts.Add("tab=" + Uri.EscapeDataString(tabId));
            string launchUri = Scheme + "://focus" + (queryParts.Count > 0 ? "?" + string.Join("&", queryParts.ToArray()) : "");

            // Decide up front whether our floating desktop card will handle presentation (e.g. when Windows DND hides banners).
            // If the floating card will show, keep the WinRT toast silent so there is NEVER a double sound!
            bool shouldShowPopup = popupMode == "always" || (popupMode == "auto" && IsWindowsDndActive());
            bool toastSilent = silent || shouldShowPopup;

            // 1. Always post to Windows 11 Notification Center (so it's saved in history and clickable later).
            try
            {
                StringBuilder xml = new StringBuilder();
                xml.Append("<toast activationType=\"protocol\" launch=\"");
                xml.Append(SecurityElement.Escape(launchUri));
                xml.Append("\"><visual><binding template=\"ToastGeneric\">");
                xml.Append("<text>");
                xml.Append(SecurityElement.Escape(title));
                xml.Append("</text>");
                if (!string.IsNullOrEmpty(tab))
                {
                    xml.Append("<text>");
                    xml.Append(SecurityElement.Escape(tab));
                    xml.Append("</text>");
                }
                if (!string.IsNullOrEmpty(message))
                {
                    xml.Append("<text>");
                    xml.Append(SecurityElement.Escape(message));
                    xml.Append("</text>");
                }
                xml.Append("</binding></visual>");
                if (toastSilent)
                {
                    xml.Append("<audio silent=\"true\"/>");
                }
                else if (kind == "blocked")
                {
                    xml.Append("<audio src=\"ms-winsoundevent:Notification.Reminder\"/>");
                }
                else
                {
                    xml.Append("<audio src=\"ms-winsoundevent:Notification.Default\"/>");
                }
                xml.Append("</toast>");

                XmlDocument doc = new XmlDocument();
                doc.LoadXml(xml.ToString());

                ToastNotification toast = new ToastNotification(doc);
                if (!string.IsNullOrEmpty(tag))
                {
                    toast.Tag = tag;
                }
                if (!string.IsNullOrEmpty(group))
                {
                    toast.Group = group;
                }

                ToastNotifier notifier = ToastNotificationManager.CreateToastNotifier(appId);
                notifier.Show(toast);
            }
            catch (Exception ex)
            {
                LogError("WinRT Toast failed (continuing with popup if enabled): " + ex.Message);
            }

            // 2. If Windows Do Not Disturb / Focus Assist is ON (or popup="always"), spawn a detached
            //    native bottom-right floating banner that plays the Windows notification sound on OnShown!
            if (shouldShowPopup)
            {
                try
                {
                    string popupFile = Path.Combine(GetAppHome(), ".win-popup-" + Guid.NewGuid().ToString("N") + ".json");
                    File.WriteAllText(popupFile, raw, Encoding.UTF8);
                    string selfExe = Process.GetCurrentProcess().MainModule.FileName;
                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = selfExe,
                        Arguments = "popup " + QuoteArg(popupFile),
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    Process.Start(psi);
                }
                catch (Exception ex)
                {
                    LogError("Spawn popup failed: " + ex.Message);
                }
            }
        }

        private sealed class FloatingAlertForm : Form
        {
            private readonly string _title;
            private readonly string _tab;
            private readonly string _message;
            private readonly string _launchUri;
            private readonly string _kind;
            private readonly int _durationMs;
            private readonly bool _playSound;
            private readonly Image _iconImg;
            private readonly float _scale;
            private readonly System.Windows.Forms.Timer _closeTimer;
            private readonly System.Windows.Forms.Timer _animTimer;
            private bool _hovered;
            private bool _closeHover;
            private Rectangle _closeRect;
            private int _targetY;

            private int S(float dip)
            {
                return (int)Math.Round(dip * _scale);
            }

            public FloatingAlertForm(string title, string tab, string message, string launchUri, string kind, int durationMs, bool playSound, Image iconImg)
            {
                _title = title;
                _tab = tab;
                _message = message;
                _launchUri = launchUri;
                _kind = kind;
                _durationMs = durationMs;
                _playSound = playSound;
                _iconImg = iconImg;
                _scale = Math.Max(1.0f, Math.Min(3.0f, GetSystemDpiScale()));

                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                TopMost = true;
                StartPosition = FormStartPosition.Manual;
                DoubleBuffered = true;
                BackColor = Color.FromArgb(28, 30, 40);
                // Larger logical DIP size (580 x 214) scaled cleanly to primary monitor DPI!
                Width = S(580);
                Height = S(string.IsNullOrEmpty(tab) ? 178 : 214);
                Cursor = Cursors.Hand;
                Opacity = 0.0;

                // Apply DPI-scaled rounded corners region
                SetRoundedRegion(S(16));

                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                int margin = S(24);
                int gap = S(14);
                int slot = AcquireSlot();
                int x = wa.Right - Width - margin;
                _targetY = wa.Bottom - Height - margin - slot * (Height + gap);
                if (_targetY < wa.Top + margin) _targetY = wa.Top + margin;
                Location = new Point(x, _targetY + S(26));

                int closeSize = S(32);
                _closeRect = new Rectangle(Width - closeSize - S(14), S(14), closeSize, closeSize);

                int stepY = Math.Max(3, S(4));
                _animTimer = new System.Windows.Forms.Timer { Interval = 16 };
                _animTimer.Tick += delegate
                {
                    if (Opacity < 0.98)
                    {
                        Opacity = Math.Min(0.98, Opacity + 0.14);
                    }
                    if (Top > _targetY)
                    {
                        Top = Math.Max(_targetY, Top - stepY);
                    }
                    if (Opacity >= 0.98 && Top <= _targetY)
                    {
                        _animTimer.Stop();
                    }
                };

                _closeTimer = new System.Windows.Forms.Timer { Interval = Math.Max(3000, _durationMs) };
                _closeTimer.Tick += delegate
                {
                    if (!_hovered)
                    {
                        _closeTimer.Stop();
                        Close();
                    }
                };
            }

            protected override bool ShowWithoutActivation
            {
                get { return true; }
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= 0x00000008; // WS_EX_TOPMOST
                    cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW (hide from Alt+Tab)
                    cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE (never steal focus)
                    return cp;
                }
            }

            private void SetRoundedRegion(int radius)
            {
                using (GraphicsPath path = new GraphicsPath())
                {
                    int d = Math.Max(4, radius * 2);
                    path.AddArc(0, 0, d, d, 180, 90);
                    path.AddArc(Width - d, 0, d, d, 270, 90);
                    path.AddArc(Width - d, Height - d, d, d, 0, 90);
                    path.AddArc(0, Height - d, d, d, 90, 90);
                    path.CloseFigure();
                    Region = new Region(path);
                }
            }

            private static int AcquireSlot()
            {
                try
                {
                    Process[] procs = Process.GetProcessesByName("HerdrNotifier");
                    int count = Math.Max(0, procs.Length - 1);
                    foreach (Process p in procs) { try { p.Dispose(); } catch { } }
                    return Math.Min(count, 4);
                }
                catch
                {
                    return 0;
                }
            }

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                SetWindowPos(Handle, HWND_TOPMOST, Left, Top, Width, Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
                if (_playSound)
                {
                    PlayWindowsAlertSound(_kind);
                }
                _animTimer.Start();
                _closeTimer.Start();
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                _hovered = true;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hovered = false;
                _closeHover = false;
                Invalidate();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                bool overClose = _closeRect.Contains(e.Location);
                if (overClose != _closeHover)
                {
                    _closeHover = overClose;
                    Invalidate();
                }
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                if (_closeRect.Contains(e.Location))
                {
                    Close();
                    return;
                }
                string uri = _launchUri;
                Hide();
                try
                {
                    OpenFocus(uri);
                }
                catch (Exception ex)
                {
                    LogError("Popup click OpenFocus failed: " + ex.Message);
                }
                Close();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

                Color bg = _hovered ? Color.FromArgb(38, 42, 58) : Color.FromArgb(26, 28, 38);
                Color accent = _kind == "blocked"
                    ? Color.FromArgb(245, 166, 35)
                    : Color.FromArgb(92, 168, 255);
                Color border = _hovered ? accent : Color.FromArgb(68, 76, 102);

                using (SolidBrush br = new SolidBrush(bg))
                {
                    g.FillRectangle(br, 0, 0, Width, Height);
                }

                // Left accent bar
                using (SolidBrush ab = new SolidBrush(accent))
                {
                    g.FillRectangle(ab, 0, 0, S(6), Height);
                }

                // Subtle rounded outer border
                int borderInset = Math.Max(1, S(1));
                int arcD = S(30);
                using (Pen pen = new Pen(border, Math.Max(1.5f, 1.5f * _scale)))
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddArc(borderInset, borderInset, arcD, arcD, 180, 90);
                    path.AddArc(Width - arcD - borderInset * 2, borderInset, arcD, arcD, 270, 90);
                    path.AddArc(Width - arcD - borderInset * 2, Height - arcD - borderInset * 2, arcD, arcD, 0, 90);
                    path.AddArc(borderInset, Height - arcD - borderInset * 2, arcD, arcD, 90, 90);
                    path.CloseFigure();
                    g.DrawPath(pen, path);
                }

                // App icon
                int textLeft = S(22);
                if (_iconImg != null)
                {
                    int iconSize = S(44);
                    g.DrawImage(_iconImg, new Rectangle(S(20), S(22), iconSize, iconSize));
                    textLeft = S(76);
                }

                int rightPad = S(54);
                int textWidth = Math.Max(S(160), Width - textLeft - rightPad);
                int y = S(18);

                // Use GraphicsUnit.Pixel multiplied by DPI scale so fonts always scale
                // 1:1 with the window on 125%/150%/175%/200% displays.
                using (Font fTitle = new Font("Microsoft YaHei UI", S(24), FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    int titleH = S(36);
                    TextRenderer.DrawText(
                        g,
                        _title,
                        fTitle,
                        new Rectangle(textLeft, y, textWidth, titleH),
                        Color.FromArgb(245, 247, 252),
                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
                    y += titleH + S(4);
                }

                if (!string.IsNullOrEmpty(_tab))
                {
                    using (Font fTab = new Font("Microsoft YaHei UI", S(19), FontStyle.Bold, GraphicsUnit.Pixel))
                    {
                        int tabH = S(30);
                        TextRenderer.DrawText(
                            g,
                            _tab,
                            fTab,
                            new Rectangle(textLeft, y, textWidth, tabH),
                            accent,
                            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
                        y += tabH + S(6);
                    }
                }

                int footerH = S(28);
                if (!string.IsNullOrEmpty(_message))
                {
                    using (Font fMsg = new Font("Microsoft YaHei UI", S(18), FontStyle.Regular, GraphicsUnit.Pixel))
                    {
                        int msgH = Math.Max(S(46), Height - y - footerH - S(10));
                        TextRenderer.DrawText(
                            g,
                            _message,
                            fMsg,
                            new Rectangle(textLeft, y, Width - textLeft - S(22), msgH),
                            Color.FromArgb(218, 224, 240),
                            TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    }
                }

                // Bottom-right subtle action cue
                using (Font fHint = new Font("Microsoft YaHei UI", S(15), FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    Rectangle hintRect = new Rectangle(textLeft, Height - footerH - S(10), Width - textLeft - S(20), footerH);
                    TextRenderer.DrawText(
                        g,
                        _hovered ? "点击立即跳回 Herdr 对应 Tab ↗" : "点击跳回 Herdr ↗",
                        fHint,
                        hintRect,
                        _hovered ? accent : Color.FromArgb(156, 164, 188),
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }

                // Close "×" button
                if (_closeHover)
                {
                    using (SolidBrush cb = new SolidBrush(Color.FromArgb(72, 78, 102)))
                    {
                        g.FillEllipse(cb, _closeRect);
                    }
                }
                using (Font fClose = new Font("Segoe UI", S(22), FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    TextRenderer.DrawText(
                        g,
                        "×",
                        fClose,
                        _closeRect,
                        _closeHover ? Color.White : Color.FromArgb(168, 176, 198),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    try { _closeTimer.Dispose(); } catch { }
                    try { _animTimer.Dispose(); } catch { }
                }
                base.Dispose(disposing);
            }
        }

        private static void ShowFloatingBanner(string jsonPath)
        {
            string raw;
            try
            {
                raw = File.ReadAllText(jsonPath, Encoding.UTF8);
            }
            finally
            {
                try { File.Delete(jsonPath); } catch { }
            }

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            Dictionary<string, object> data = serializer.Deserialize<Dictionary<string, object>>(raw);
            if (data == null) return;

            string title = GetString(data, "title").Trim();
            string tab = GetString(data, "tab").Trim();
            string message = GetString(data, "message").Trim();
            string terminal = GetString(data, "terminal").Trim();
            string pane = GetString(data, "pane").Trim();
            string tabId = GetString(data, "tabId").Trim();
            string kind = GetString(data, "kind").Trim().ToLowerInvariant();
            int durationMs = GetInt(data, "durationMs", 9000);
            bool silent = GetBool(data, "silent", false);

            List<string> queryParts = new List<string>();
            if (!string.IsNullOrEmpty(terminal)) queryParts.Add("terminal=" + Uri.EscapeDataString(terminal));
            if (!string.IsNullOrEmpty(pane)) queryParts.Add("pane=" + Uri.EscapeDataString(pane));
            if (!string.IsNullOrEmpty(tabId)) queryParts.Add("tab=" + Uri.EscapeDataString(tabId));
            string launchUri = Scheme + "://focus" + (queryParts.Count > 0 ? "?" + string.Join("&", queryParts.ToArray()) : "");

            Image iconImg = null;
            try
            {
                string selfDir = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName);
                string pngPath = EnsureHerdrIconPng(selfDir);
                if (!string.IsNullOrEmpty(pngPath) && File.Exists(pngPath))
                {
                    using (FileStream fs = new FileStream(pngPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        iconImg = Image.FromStream(fs);
                    }
                }
            }
            catch { }

            try
            {
                Application.EnableVisualStyles();
                using (FloatingAlertForm form = new FloatingAlertForm(
                    string.IsNullOrEmpty(title) ? "Herdr" : title,
                    tab,
                    message,
                    launchUri,
                    kind,
                    durationMs,
                    !silent,
                    iconImg))
                {
                    Application.Run(form);
                }
            }
            finally
            {
                if (iconImg != null) { try { iconImg.Dispose(); } catch { } }
            }
        }

        private static Dictionary<string, string> ParseQuery(string rawUri)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(rawUri)) return result;

            int qIdx = rawUri.IndexOf('?');
            if (qIdx < 0 || qIdx + 1 >= rawUri.Length) return result;
            string query = rawUri.Substring(qIdx + 1);
            int hashIdx = query.IndexOf('#');
            if (hashIdx >= 0) query = query.Substring(0, hashIdx);

            foreach (string part in query.Split('&'))
            {
                if (string.IsNullOrEmpty(part)) continue;
                int eq = part.IndexOf('=');
                string k = eq >= 0 ? part.Substring(0, eq) : part;
                string v = eq >= 0 ? part.Substring(eq + 1) : "";
                k = Uri.UnescapeDataString(k.Replace('+', ' ')).Trim();
                v = Uri.UnescapeDataString(v.Replace('+', ' ')).Trim();
                if (!string.IsNullOrEmpty(k))
                {
                    result[k] = v;
                }
            }
            return result;
        }

        private static string QuoteArg(string value)
        {
            if (string.IsNullOrEmpty(value)) return "\"\"";
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        private static bool RunHerdrCommand(string herdrExe, string arguments)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = herdrExe,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                using (Process proc = Process.Start(psi))
                {
                    if (proc == null) return false;
                    string stdout = proc.StandardOutput.ReadToEnd();
                    string stderr = proc.StandardError.ReadToEnd();
                    bool exited = proc.WaitForExit(3000);
                    if (!exited)
                    {
                        try { proc.Kill(); } catch { }
                        return false;
                    }
                    if (proc.ExitCode != 0)
                    {
                        LogError("herdr-app failed (" + proc.ExitCode + "): " + arguments + " | out=" + stdout.Trim() + " | err=" + stderr.Trim());
                        return false;
                    }
                    if (stdout.IndexOf("\"error\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        LogError("herdr-app error response: " + arguments + " | out=" + stdout.Trim());
                        return false;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                LogError("RunHerdrCommand exception: " + ex.Message);
                return false;
            }
        }

        private static IntPtr FindHerdrWindow(out int pid)
        {
            pid = 0;
            HashSet<uint> pids = new HashSet<uint>();
            Process[] procs = Process.GetProcessesByName("herdr-app");
            foreach (Process p in procs)
            {
                try { pids.Add((uint)p.Id); } catch { }
                finally { p.Dispose(); }
            }
            if (pids.Count == 0) return IntPtr.Zero;

            IntPtr found = IntPtr.Zero;
            uint foundPid = 0;
            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                uint winPid;
                GetWindowThreadProcessId(hWnd, out winPid);
                if (!pids.Contains(winPid)) return true;
                if (GetWindow(hWnd, GW_OWNER) != IntPtr.Zero) return true;
                if (!IsWindowVisible(hWnd) && !IsIconic(hWnd)) return true;
                found = hWnd;
                foundPid = winPid;
                return false;
            }, IntPtr.Zero);

            pid = (int)foundPid;
            return found;
        }

        private static void BringHerdrToFront()
        {
            int targetPid;
            IntPtr hWnd = FindHerdrWindow(out targetPid);
            if (hWnd == IntPtr.Zero) return;

            if (targetPid > 0)
            {
                AllowSetForegroundWindow(targetPid);
            }

            if (IsIconic(hWnd))
            {
                ShowWindow(hWnd, SW_RESTORE);
            }
            else
            {
                ShowWindow(hWnd, SW_SHOW);
            }

            IntPtr fgWnd = GetForegroundWindow();
            uint unusedPid;
            uint fgThread = fgWnd != IntPtr.Zero ? GetWindowThreadProcessId(fgWnd, out unusedPid) : 0;
            uint targetThread = GetWindowThreadProcessId(hWnd, out unusedPid);
            uint curThread = GetCurrentThreadId();

            bool attachedFg = false;
            bool attachedTarget = false;
            try
            {
                if (fgThread != 0 && fgThread != curThread)
                {
                    attachedFg = AttachThreadInput(curThread, fgThread, true);
                }
                if (targetThread != 0 && targetThread != curThread)
                {
                    attachedTarget = AttachThreadInput(curThread, targetThread, true);
                }

                BringWindowToTop(hWnd);
                if (!SetForegroundWindow(hWnd))
                {
                    // Windows foreground-lock fallback: tap Alt then retry SetForegroundWindow.
                    keybd_event(VK_MENU, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
                    keybd_event(VK_MENU, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
                    BringWindowToTop(hWnd);
                    SetForegroundWindow(hWnd);
                }
                SwitchToThisWindow(hWnd, true);
            }
            finally
            {
                if (attachedTarget) AttachThreadInput(curThread, targetThread, false);
                if (attachedFg) AttachThreadInput(curThread, fgThread, false);
            }
        }

        private static void OpenFocus(string rawUri)
        {
            Dictionary<string, string> q = ParseQuery(rawUri);
            string terminal = q.ContainsKey("terminal") ? q["terminal"] : "";
            string pane = q.ContainsKey("pane") ? q["pane"] : "";
            string tabId = q.ContainsKey("tab") ? q["tab"] : "";

            string herdrExe = GetHerdrExePath();
            bool focused = false;

            if (!string.IsNullOrEmpty(terminal))
            {
                focused = RunHerdrCommand(herdrExe, "do agent.focus --terminal " + QuoteArg(terminal));
            }
            if (!focused && !string.IsNullOrEmpty(pane))
            {
                focused = RunHerdrCommand(herdrExe, "do pane.focus --pane " + QuoteArg(pane));
            }
            if (!focused && !string.IsNullOrEmpty(tabId))
            {
                focused = RunHerdrCommand(herdrExe, "do tab.select --id " + QuoteArg(tabId));
            }

            BringHerdrToFront();
        }
    }
}
