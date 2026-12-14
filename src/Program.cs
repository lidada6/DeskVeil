// DeskVeil · 桌面纱 - 一键隐去桌面图标的小工具
// 编译：.NET Framework 4.x csc（C# 5 语法），无外部依赖
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeskVeil
{
    internal static class Native
    {
        internal const int SW_HIDE = 0;
        internal const int SW_SHOW = 5;

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        internal static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        internal static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        internal static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        internal static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool PostMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);
    }

    /// <summary>控制桌面图标（SysListView32）的显示与隐藏</summary>
    internal static class DesktopIcons
    {
        internal static IntPtr GetDefView()
        {
            IntPtr progman = Native.FindWindow("Progman", null);
            IntPtr defView = Native.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (defView != IntPtr.Zero) return defView;

            // Win10/11 壁纸层：DefView 可能挂在某个 WorkerW 下
            IntPtr worker = IntPtr.Zero;
            while ((worker = Native.FindWindowEx(IntPtr.Zero, worker, "WorkerW", null)) != IntPtr.Zero)
            {
                defView = Native.FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (defView != IntPtr.Zero) return defView;
            }
            return IntPtr.Zero;
        }

        internal static IntPtr GetListView()
        {
            IntPtr defView = GetDefView();
            if (defView == IntPtr.Zero) return IntPtr.Zero;
            return Native.FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
        }

        internal static bool IsVisible()
        {
            IntPtr listView = GetListView();
            if (listView == IntPtr.Zero) return true;
            return Native.IsWindowVisible(listView);
        }

        internal static void SetVisible(bool visible)
        {
            IntPtr listView = GetListView();
            if (listView != IntPtr.Zero)
            {
                Native.ShowWindow(listView, visible ? Native.SW_SHOW : Native.SW_HIDE);
            }
        }
    }

    internal static class Settings
    {
        private static string DirPath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskVeil");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        private static string FilePath
        {
            get { return Path.Combine(DirPath, "settings.ini"); }
        }

        internal static Dictionary<string, string> Load()
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (string line in File.ReadAllLines(FilePath))
                    {
                        int idx = line.IndexOf('=');
                        if (idx <= 0) continue;
                        map[line.Substring(0, idx).Trim()] = line.Substring(idx + 1).Trim();
                    }
                }
            }
            catch { }
            return map;
        }

        internal static bool GetBool(string key, bool fallback)
        {
            Dictionary<string, string> map = Load();
            string value;
            if (!map.TryGetValue(key, out value)) return fallback;
            return value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        internal static void SetBool(string key, bool value)
        {
            Dictionary<string, string> map = Load();
            map[key] = value ? "1" : "0";
            try
            {
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<string, string> kv in map) sb.AppendLine(kv.Key + "=" + kv.Value);
                File.WriteAllText(FilePath, sb.ToString());
            }
            catch { }
        }
    }

    internal static class AutoStart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "DeskVeil";

        internal static bool IsEnabled
        {
            get
            {
                try
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                    {
                        return key != null && key.GetValue(ValueName) != null;
                    }
                }
                catch { return false; }
            }
        }

        internal static void Enable()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    key.SetValue(ValueName, "\"" + Application.ExecutablePath + "\" --silent");
                }
            }
            catch { }
        }

        internal static void Disable()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key != null) key.DeleteValue(ValueName, false);
                }
            }
            catch { }
        }
    }

    /// <summary>零尺寸隐藏窗口：接受全局热键与来自其它实例的指令</summary>
    internal class MessageWindow : NativeWindow
    {
        internal const string Caption = "DeskVeil.MessageWindow.5C21";
        internal const int WM_HOTKEY = 0x0312;
        internal const int WM_APP_TOGGLE = 0x8001;
        internal const int WM_APP_SHOW = 0x8002;
        internal const int WM_APP_HIDE = 0x8003;
        internal const int HotkeyId = 0x4B01;
        internal const uint MOD_ALT = 0x0001;
        internal const uint MOD_CONTROL = 0x0002;
        internal const uint MOD_SHIFT = 0x0004;

        internal event EventHandler ToggleRequested;
        internal event EventHandler ShowRequested;
        internal event EventHandler HideRequested;

        internal string HotkeyLabel = "";
        internal bool HotkeyRegistered;

        internal MessageWindow()
        {
            CreateParams cp = new CreateParams();
            cp.Caption = Caption;
            cp.X = 0;
            cp.Y = 0;
            cp.Width = 0;
            cp.Height = 0;
            cp.Style = 0;
            CreateHandle(cp);
            HotkeyRegistered = Register();
        }

        private bool Register()
        {
            if (Native.RegisterHotKey(Handle, HotkeyId, MOD_CONTROL | MOD_ALT, 0x44)) { HotkeyLabel = "Ctrl+Alt+D"; return true; }
            if (Native.RegisterHotKey(Handle, HotkeyId, MOD_CONTROL | MOD_ALT | MOD_SHIFT, 0x44)) { HotkeyLabel = "Ctrl+Alt+Shift+D"; return true; }
            if (Native.RegisterHotKey(Handle, HotkeyId, MOD_CONTROL | MOD_ALT, 0x48)) { HotkeyLabel = "Ctrl+Alt+H"; return true; }
            HotkeyLabel = "无";
            return false;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            {
                Raise(ToggleRequested);
                return;
            }
            if (m.Msg == WM_APP_TOGGLE)
            {
                Raise(ToggleRequested);
                return;
            }
            if (m.Msg == WM_APP_SHOW)
            {
                Raise(ShowRequested);
                return;
            }
            if (m.Msg == WM_APP_HIDE)
            {
                Raise(HideRequested);
                return;
            }
            base.WndProc(ref m);
        }

        private void Raise(EventHandler handler)
        {
            if (handler != null) handler(this, EventArgs.Empty);
        }

        internal void Cleanup()
        {
            try
            {
                if (HotkeyRegistered) Native.UnregisterHotKey(Handle, HotkeyId);
                DestroyHandle();
            }
            catch { }
        }
    }

    internal class TrayContext : ApplicationContext
    {
        private readonly NotifyIcon trayIcon;
        private readonly MessageWindow window;
        private readonly System.Windows.Forms.Timer watchdog;
        private readonly MenuItem miToggle;
        private readonly MenuItem miTemp;
        private readonly MenuItem miStartup;
        private readonly MenuItem miDefault;

        private bool hidden;                       // 默认状态：是否隐藏
        private DateTime tempUntil = DateTime.MinValue;

        internal TrayContext()
        {
            hidden = Settings.GetBool("default_hidden", true);

            miToggle = new MenuItem("隐藏桌面图标", OnToggleClick);
            miToggle.DefaultItem = true;
            miTemp = new MenuItem("临时显示 5 分钟", OnTempClick);
            miStartup = new MenuItem("开机自动启动", OnStartupClick);
            miDefault = new MenuItem("开机后默认隐藏（推荐）", OnDefaultClick);
            MenuItem miHotkey = new MenuItem("快捷键：Ctrl+Alt+D", OnNoop);
            miHotkey.Enabled = false;
            MenuItem miExit = new MenuItem("退出", OnExitClick);

            ContextMenu menu = new ContextMenu(new MenuItem[]
            {
                miToggle, miTemp, new MenuItem("-"),
                miStartup, miDefault, miHotkey, new MenuItem("-"), miExit
            });

            Icon icon = null;
            try { icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }
            if (icon == null) icon = SystemIcons.Application;

            trayIcon = new NotifyIcon();
            trayIcon.Icon = icon;
            trayIcon.Text = "DeskVeil · 桌面纱";
            trayIcon.ContextMenu = menu;
            trayIcon.DoubleClick += OnToggleClick;
            trayIcon.Visible = true;

            window = new MessageWindow();
            window.ToggleRequested += OnToggleClick;
            window.ShowRequested += OnShowRequest;
            window.HideRequested += OnHideRequest;
            if (window.HotkeyRegistered) miHotkey.Text = "快捷键：" + window.HotkeyLabel;
            else miHotkey.Text = "快捷键注册失败，请用托盘菜单";

            watchdog = new System.Windows.Forms.Timer();
            watchdog.Interval = 1000;
            watchdog.Tick += OnTick;
            watchdog.Start();

            Apply();
        }

        private bool IsShowing
        {
            get { return (!hidden) || (DateTime.Now < tempUntil); }
        }

        private void Apply()
        {
            bool shouldShow = IsShowing;
            if (DesktopIcons.IsVisible() != shouldShow) DesktopIcons.SetVisible(shouldShow);
            UpdateUi();
        }

        private void UpdateUi()
        {
            bool showing = IsShowing;
            miToggle.Text = showing ? "隐藏桌面图标" : "显示桌面图标";
            miTemp.Enabled = showing ? false : true;
            miStartup.Checked = AutoStart.IsEnabled;
            miDefault.Checked = Settings.GetBool("default_hidden", true);
            trayIcon.Text = showing ? "桌面图标：显示中（双击隐藏）" : "桌面图标：已隐藏（双击显示）";
            if (trayIcon.Text.Length > 63) trayIcon.Text = trayIcon.Text.Substring(0, 63);
        }

        private void OnToggleClick(object sender, EventArgs e)
        {
            if (IsShowing)
            {
                hidden = true;
                tempUntil = DateTime.MinValue;
            }
            else
            {
                hidden = false;
                tempUntil = DateTime.MinValue;
            }
            Apply();
        }

        private void OnShowRequest(object sender, EventArgs e)
        {
            hidden = false;
            tempUntil = DateTime.MinValue;
            Apply();
        }

        private void OnHideRequest(object sender, EventArgs e)
        {
            hidden = true;
            tempUntil = DateTime.MinValue;
            Apply();
        }

        private void OnTempClick(object sender, EventArgs e)
        {
            hidden = true;
            tempUntil = DateTime.Now.AddMinutes(5);
            Apply();
            trayIcon.ShowBalloonTip(2000, "桌面图标已临时显示", "5 分钟后会自动隐藏，Ctrl+Alt+D 可随时切换。", ToolTipIcon.Info);
        }

        private void OnStartupClick(object sender, EventArgs e)
        {
            if (AutoStart.IsEnabled) AutoStart.Disable();
            else AutoStart.Enable();
            UpdateUi();
        }

        private void OnDefaultClick(object sender, EventArgs e)
        {
            Settings.SetBool("default_hidden", !Settings.GetBool("default_hidden", true));
            UpdateUi();
        }

        private void OnNoop(object sender, EventArgs e)
        {
        }

        private void OnTick(object sender, EventArgs e)
        {
            // 桌面刷新、资源管理器重启后图标会自己冒出来，这里把它按回设定状态
            bool shouldShow = IsShowing;
            if (DesktopIcons.IsVisible() != shouldShow)
            {
                DesktopIcons.SetVisible(shouldShow);
                UpdateUi();
            }
        }

        private void OnExitClick(object sender, EventArgs e)
        {
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try
                {
                    if (watchdog != null) { watchdog.Stop(); watchdog.Dispose(); }
                    if (window != null) window.Cleanup();
                    if (trayIcon != null) { trayIcon.Visible = false; trayIcon.Dispose(); }
                }
                catch { }
            }
            base.Dispose(disposing);
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string arg = args.Length > 0 ? args[0].ToLowerInvariant() : "";

            // 一次性命令：改完状态就退出，不常驻；若托盘端在跑则交给它统一处理（否则会被守护逻辑改回去）
            if (arg == "--hide")
            {
                IntPtr existing = Native.FindWindow(null, MessageWindow.Caption);
                if (existing != IntPtr.Zero) Native.PostMessage(existing, MessageWindow.WM_APP_HIDE, IntPtr.Zero, IntPtr.Zero);
                else DesktopIcons.SetVisible(false);
                return;
            }
            if (arg == "--show")
            {
                IntPtr existing = Native.FindWindow(null, MessageWindow.Caption);
                if (existing != IntPtr.Zero) Native.PostMessage(existing, MessageWindow.WM_APP_SHOW, IntPtr.Zero, IntPtr.Zero);
                else DesktopIcons.SetVisible(true);
                return;
            }
            if (arg == "--toggle")
            {
                IntPtr existing = Native.FindWindow(null, MessageWindow.Caption);
                if (existing != IntPtr.Zero)
                {
                    Native.PostMessage(existing, MessageWindow.WM_APP_TOGGLE, IntPtr.Zero, IntPtr.Zero);
                    return;
                }
                DesktopIcons.SetVisible(!DesktopIcons.IsVisible());
                return;
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Global\\DeskVeil.SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    // 已经在托盘运行：把这次启动当成一次切换请求
                    IntPtr existing = Native.FindWindow(null, MessageWindow.Caption);
                    if (existing != IntPtr.Zero)
                    {
                        Native.PostMessage(existing, MessageWindow.WM_APP_TOGGLE, IntPtr.Zero, IntPtr.Zero);
                    }
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayContext());
            }
        }
    }
}
