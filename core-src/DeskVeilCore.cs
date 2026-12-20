// DeskVeilCore · 原生内核（扫描 / 图标提取 / 启动 / 桌面图标显隐）
// 编译：csc /target:exe /codepage:65001 ...
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace DeskVeilCore
{
    [DataContract]
    internal class Item
    {
        [DataMember(Name = "id")] public string Id;
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "target")] public string Target;
        [DataMember(Name = "kind")] public string Kind;
        [DataMember(Name = "args")] public string Args;

        public Item Copy()
        {
            Item i = new Item();
            i.Id = Id; i.Name = Name; i.Target = Target; i.Kind = Kind; i.Args = Args;
            return i;
        }
    }

    [DataContract]
    internal class Cat
    {
        [DataMember(Name = "id")] public string Id;
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "items")] public List<Item> Items = new List<Item>();

        public Cat Copy()
        {
            Cat c = new Cat();
            c.Id = Id; c.Name = Name;
            foreach (Item i in Items) c.Items.Add(i.Copy());
            return c;
        }
    }

    [DataContract]
    internal class Store
    {
        [DataMember(Name = "categories")] public List<Cat> Categories = new List<Cat>();
    }

    internal static class Paths
    {
        internal static string Home
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskVeilLauncher");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }
        internal static string DataFile { get { return Path.Combine(Home, "data.json"); } }
        internal static string StateFile { get { return Path.Combine(Home, "state.ini"); } }
        internal static string IconDir
        {
            get
            {
                string dir = Path.Combine(Home, "icons");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }
    }

    internal static class Json
    {
        internal static string Esc(string s)
        {
            if (s == null) return "null";
            StringBuilder sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append("\"").ToString();
        }

        internal static Store LoadStore()
        {
            try
            {
                if (File.Exists(Paths.DataFile))
                {
                    using (FileStream fs = File.OpenRead(Paths.DataFile))
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(Store));
                        Store s = ser.ReadObject(fs) as Store;
                        if (s != null)
                        {
                            if (s.Categories == null) s.Categories = new List<Cat>();
                            foreach (Cat c in s.Categories)
                            {
                                if (c.Items == null) c.Items = new List<Item>();
                                foreach (Item i in c.Items)
                                {
                                    i.Target = Environment.ExpandEnvironmentVariables(i.Target == null ? "" : i.Target);
                                }
                            }
                            return s;
                        }
                    }
                }
            }
            catch { }
            return new Store();
        }

        internal static void SaveStore(Store s)
        {
            using (FileStream fs = File.Create(Paths.DataFile))
            {
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(Store));
                ser.WriteObject(fs, s);
            }
        }
    }

    // ---------- 图标提取（Shell 大图标，保证清晰） ----------

    [StructLayout(LayoutKind.Sequential)]
    internal struct SIZE { public int cx; public int cy; }

    [Flags]
    internal enum SIIGBF
    {
        RESIZETOFIT = 0x00,
        BIGGERSIZEOK = 0x01,
        ICONONLY = 0x04,
        THUMBNAILONLY = 0x08,
        INCACHEONLY = 0x10
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IShellItemImageFactory
    {
        void GetImage(SIZE size, SIIGBF flags, out IntPtr phbm);
    }

    internal static class Icons
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszPath, IntPtr pbc,
            [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out object ppv);

        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);
        [DllImport("gdi32.dll")] private static extern int GetObject(IntPtr h, int size, out BITMAP bm);
        [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint lines, byte[] bits, ref BITMAPINFO bmi, uint usage);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr hdc);

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight;
            public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public int bmiColors0, bmiColors1, bmiColors2;
        }

        private const int ICON_SIZE = 128;

        internal static string CacheName(string target, string kind)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes((target ?? "") + "|" + (kind ?? "") + "|v2"));
                StringBuilder sb = new StringBuilder();
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return Path.Combine(Paths.IconDir, sb.ToString() + ".png");
            }
        }

        internal static string Export(string target, string kind)
        {
            string file = CacheName(target, kind);
            try
            {
                if (File.Exists(file) && new FileInfo(file).Length > 0) return file;
            }
            catch { }

            Bitmap bmp = null;
            try { bmp = FromShell(target ?? ""); }
            catch { }

            if (bmp == null)
            {
                try
                {
                    Icon ico = Icon.ExtractAssociatedIcon(target);
                    if (ico != null) bmp = NormalizeAlpha(ico.ToBitmap());
                }
                catch { }
            }

            if (bmp == null) return "";

            try
            {
                Bitmap square = new Bitmap(ICON_SIZE, ICON_SIZE, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(square))
                {
                    g.Clear(Color.Transparent);
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    int w = bmp.Width, h = bmp.Height;
                    float scale = Math.Min((float)ICON_SIZE / w, (float)ICON_SIZE / h);
                    int dw = (int)(w * scale), dh = (int)(h * scale);
                    g.DrawImage(bmp, (ICON_SIZE - dw) / 2, (ICON_SIZE - dh) / 2, dw, dh);
                }
                square.Save(file, ImageFormat.Png);
                square.Dispose();
                return file;
            }
            catch { return ""; }
            finally { if (bmp != null) bmp.Dispose(); }
        }

        private static Bitmap FromShell(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
            object factory;
            SHCreateItemFromParsingName(path, IntPtr.Zero, iid, out factory);
            IShellItemImageFactory f = factory as IShellItemImageFactory;
            if (f == null) return null;
            IntPtr hbm;
            SIZE size;
            size.cx = ICON_SIZE; size.cy = ICON_SIZE;
            f.GetImage(size, SIIGBF.ICONONLY | SIIGBF.BIGGERSIZEOK, out hbm);
            if (hbm == IntPtr.Zero) return null;
            try { return FromHBitmap(hbm); }
            finally { DeleteObject(hbm); }
        }

        /// 从 HBITMAP 还原带 alpha 的位图（GetDIBits 走 32bpp，避免 Image.FromHbitmap 丢透明通道）
        private static Bitmap FromHBitmap(IntPtr hbm)
        {
            BITMAP bm;
            if (GetObject(hbm, Marshal.SizeOf(typeof(BITMAP)), out bm) == 0) return null;
            int w = bm.bmWidth;
            int h = Math.Abs(bm.bmHeight);
            if (w <= 0 || h <= 0) return null;

            BITMAPINFO bmi = new BITMAPINFO();
            bmi.bmiHeader.biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = w;
            bmi.bmiHeader.biHeight = -h;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = 0;

            byte[] buf = new byte[w * h * 4];
            IntPtr screen = GetDC(IntPtr.Zero);
            int copied = GetDIBits(screen, hbm, 0, (uint)h, buf, ref bmi, 0);
            ReleaseDC(IntPtr.Zero, screen);
            if (copied == 0) return null;

            bool hasAlpha = false;
            for (int i = 3; i < buf.Length; i += 4)
            {
                if (buf[i] != 0) { hasAlpha = true; break; }
            }

            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(buf, 0, data.Scan0, buf.Length);
            bmp.UnlockBits(data);

            if (!hasAlpha) bmp = NormalizeAlpha(bmp);
            return bmp;
        }

        /// Shell 有时返回不带透明通道的位图：黑底就抠成透明，否则补满不透明
        private static Bitmap NormalizeAlpha(Bitmap source)
        {
            Bitmap dst = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dst)) g.DrawImageUnscaled(source, 0, 0);

            Color corner = dst.GetPixel(0, 0);
            bool blackBack = corner.R < 26 && corner.G < 26 && corner.B < 26;

            Rectangle rect = new Rectangle(0, 0, dst.Width, dst.Height);
            BitmapData data = dst.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            int bytes = Math.Abs(data.Stride) * dst.Height;
            byte[] buffer = new byte[bytes];
            Marshal.Copy(data.Scan0, buffer, 0, bytes);

            for (int y = 0; y < dst.Height; y++)
            {
                int row = y * data.Stride;
                for (int x = 0; x < dst.Width; x++)
                {
                    int i = row + x * 4;
                    byte b = buffer[i], gr = buffer[i + 1], r = buffer[i + 2];
                    if (blackBack && r < 26 && gr < 26 && b < 26) buffer[i + 3] = 0;
                    else buffer[i + 3] = 255;
                }
            }
            Marshal.Copy(buffer, 0, data.Scan0, bytes);
            dst.UnlockBits(data);
            return dst;
        }
    }

    // ---------- 桌面图标显隐 ----------

    internal static class Desktop
    {
        [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern IntPtr FindWindow(string cls, string win);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr child, string cls, string win);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);

        internal static IntPtr ListView()
        {
            IntPtr progman = FindWindow("Progman", null);
            IntPtr view = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view == IntPtr.Zero)
            {
                IntPtr worker = IntPtr.Zero;
                while ((worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null)) != IntPtr.Zero)
                {
                    view = FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (view != IntPtr.Zero) break;
                }
            }
            if (view == IntPtr.Zero) return IntPtr.Zero;
            return FindWindowEx(view, IntPtr.Zero, "SysListView32", null);
        }

        internal static bool Visible()
        {
            IntPtr lv = ListView();
            return lv != IntPtr.Zero && IsWindowVisible(lv);
        }

        internal static void Set(bool visible)
        {
            IntPtr lv = ListView();
            if (lv != IntPtr.Zero) ShowWindow(lv, visible ? 5 : 0);
        }

        internal static void WriteState(bool hidden)
        {
            try { File.WriteAllText(Paths.StateFile, "hidden=" + (hidden ? "1" : "0")); }
            catch { }
        }

        internal static bool ReadState()
        {
            try
            {
                if (File.Exists(Paths.StateFile))
                {
                    string text = File.ReadAllText(Paths.StateFile);
                    return text.IndexOf("hidden=1") >= 0;
                }
            }
            catch { }
            return false;
        }
    }

    // ---------- 扫描桌面 ----------

    internal static class Scanner
    {
        private static readonly string[] Exts = new string[] { ".lnk", ".url", ".exe", ".bat", ".cmd", ".msc", ".ps1" };

        internal static List<Item> ScanDesktop()
        {
            List<Item> list = new List<Item>();
            List<string> dirs = new List<string>();
            dirs.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            dirs.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));

            foreach (string dir in dirs)
            {
                if (!Directory.Exists(dir)) continue;
                foreach (string path in Directory.GetFileSystemEntries(dir))
                {
                    string name = Path.GetFileName(path);
                    if (name.StartsWith("~$") || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    string ext = Path.GetExtension(path).ToLowerInvariant();
                    bool isDir = Directory.Exists(path);
                    if (!isDir && Array.IndexOf(Exts, ext) < 0) continue;

                    Item item = new Item();
                    item.Target = path;
                    item.Kind = isDir ? "folder" : (ext == ".url" ? "url" : ext == ".lnk" ? "shortcut" : "file");
                    item.Name = isDir ? name : Path.GetFileNameWithoutExtension(path);
                    item.Id = MakeId(path);
                    if (FindSame(list, path) != null) continue;
                    list.Add(item);
                }
            }
            return list;
        }

        internal static Item FindSame(List<Item> list, string target)
        {
            foreach (Item i in list)
                if (string.Equals(i.Target, target, StringComparison.OrdinalIgnoreCase)) return i;
            return null;
        }

        internal static string MakeId(string target)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes((target ?? "").ToLowerInvariant()));
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < 8; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        /// 用桌面现状刷新「桌面」分类：保留用户改名/排序，补充新增，移除已消失
        internal static Cat SyncDesktopCategory(Store store)
        {
            Cat desktop = null;
            foreach (Cat c in store.Categories) if (c.Id == "desktop") { desktop = c; break; }
            if (desktop == null)
            {
                desktop = new Cat();
                desktop.Id = "desktop";
                desktop.Name = "桌面";
                store.Categories.Insert(0, desktop);
            }

            List<Item> scanned = ScanDesktop();
            List<Item> merged = new List<Item>();
            foreach (Item old in desktop.Items)
            {
                Item hit = FindSame(scanned, old.Target);
                if (hit != null) merged.Add(old);
            }
            foreach (Item fresh in scanned)
            {
                Item existed = FindSame(merged, fresh.Target);
                if (existed == null) merged.Add(fresh);
            }
            desktop.Items = merged;
            return desktop;
        }
    }

    // ---------- 窗口亚克力/圆角（给 Electron 窗口加磨砂） ----------

    internal static class WindowFx
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct AccentPolicy
        {
            public int AccentState;
            public int AccentFlags;
            public int GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WindowCompositionAttributeData
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        [DllImport("user32.dll")]
        private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private const int WCA_ACCENT_POLICY = 19;
        private const int ACCENT_ENABLE_BLURBEHIND = 3;
        private const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

        internal static void Apply(IntPtr hwnd, string argb, string style)
        {
            int gradient = unchecked((int)0x99201820);
            try
            {
                if (!string.IsNullOrEmpty(argb))
                {
                    int value = unchecked((int)Convert.ToUInt32(argb, 16));
                    // 输入 AARRGGBB -> AccentPolicy 需要 AABBGGRR
                    int a = (value >> 24) & 0xFF;
                    int r = (value >> 16) & 0xFF;
                    int gg = (value >> 8) & 0xFF;
                    int b = value & 0xFF;
                    gradient = unchecked((a << 24) | (b << 16) | (gg << 8) | r);
                }
            }
            catch { }

            AccentPolicy policy = new AccentPolicy();
            policy.AccentState = (style == "blur") ? ACCENT_ENABLE_BLURBEHIND : ACCENT_ENABLE_ACRYLICBLURBEHIND;
            policy.AccentFlags = 2;
            policy.GradientColor = gradient;
            policy.AnimationId = 0;

            int size = Marshal.SizeOf(policy);
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(policy, ptr, false);
                WindowCompositionAttributeData data = new WindowCompositionAttributeData();
                data.Attribute = WCA_ACCENT_POLICY;
                data.Data = ptr;
                data.SizeOfData = size;
                SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally { Marshal.FreeHGlobal(ptr); }

            int dark = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            int round = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            try { Console.OutputEncoding = Encoding.UTF8; }
            catch { }

            string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "state";

            try
            {
                switch (cmd)
                {
                    case "state":
                        EmitState(SyncSafe());
                        break;
                    case "rescan":
                        {
                            Store s = SyncSafe();
                            Json.SaveStore(s);
                            EmitState(s);
                            break;
                        }
                    case "icons":
                        {
                            string action = args.Length > 1 ? args[1].ToLowerInvariant() : "status";
                            if (action == "hide") { Desktop.Set(false); Desktop.WriteState(true); }
                            else if (action == "show") { Desktop.Set(true); Desktop.WriteState(false); }
                            else if (action == "toggle")
                            {
                                bool next = Desktop.Visible();
                                Desktop.Set(!next);
                                Desktop.WriteState(next);
                            }
                            EmitState(SyncSafe());
                            break;
                        }
                    case "acrylic":
                        {
                            if (args.Length > 1)
                            {
                                IntPtr hwnd = new IntPtr(long.Parse(args[1]));
                                WindowFx.Apply(hwnd, args.Length > 2 ? args[2] : null, args.Length > 3 ? args[3] : "acrylic");
                                Console.WriteLine("{\"ok\":true}");
                            }
                            break;
                        }
                    case "guard":
                        Guard();
                        break;
                    case "launch":
                        Launch(args);
                        break;
                    case "reveal":
                        if (args.Length > 1) Process.Start("explorer.exe", "/select,\"" + args[1] + "\"");
                        break;
                    case "add":
                        // add <catId> <path>
                        {
                            Store s = SyncSafe();
                            Cat c = FindCat(s, args[1]);
                            if (c != null && args.Length > 2 && File.Exists(args[2]) || (args.Length > 2 && Directory.Exists(args[2])))
                            {
                                AddPath(c, args[2]);
                                Json.SaveStore(s);
                            }
                            EmitState(s);
                            break;
                        }
                    case "remove":
                        {
                            Store s = SyncSafe();
                            foreach (Cat c in s.Categories) RemoveItem(c, args[1]);
                            Json.SaveStore(s);
                            EmitState(s);
                            break;
                        }
                    case "rename":
                        {
                            Store s = SyncSafe();
                            foreach (Cat c in s.Categories)
                                foreach (Item i in c.Items)
                                    if (i.Id == args[1]) i.Name = args.Length > 2 ? args[2] : i.Name;
                            Json.SaveStore(s);
                            EmitState(s);
                            break;
                        }
                    case "move":
                        {
                            Store s = SyncSafe();
                            Item moving = null;
                            foreach (Cat c in s.Categories)
                                foreach (Item i in c.Items)
                                    if (i.Id == args[1]) { moving = i; break; }
                            if (moving != null)
                            {
                                foreach (Cat c in s.Categories) c.Items.Remove(moving);
                                Cat target = FindCat(s, args[2]);
                                if (target != null) target.Items.Add(moving);
                            }
                            Json.SaveStore(s);
                            EmitState(s);
                            break;
                        }
                    case "catadd":
                        {
                            Store s = SyncSafe();
                            Cat c = new Cat();
                            c.Id = "c" + DateTime.Now.Ticks.ToString("x");
                            c.Name = args.Length > 1 ? args[1] : "新分类";
                            s.Categories.Add(c);
                            Json.SaveStore(s);
                            EmitState(s);
                            break;
                        }
                    case "catrename":
                        {
                            Store s = SyncSafe();
                            Cat c = FindCat(s, args[1]);
                            if (c != null && args.Length > 2) c.Name = args[2];
                            Json.SaveStore(s);
                            EmitState(s);
                            break;
                        }
                    case "catdel":
                        {
                            Store s = SyncSafe();
                            string id = args[1];
                            if (id != "desktop")
                            {
                                for (int i = s.Categories.Count - 1; i >= 0; i--)
                                    if (s.Categories[i].Id == id) s.Categories.RemoveAt(i);
                            }
                            Json.SaveStore(s);
                            EmitState(s);
                            break;
                        }
                    default:
                        Console.WriteLine("{\"ok\":false,\"error\":\"unknown command\"}");
                        break;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("{\"ok\":false,\"error\":" + Json.Esc(ex.Message) + "}");
            }
        }

        private static Store SyncSafe()
        {
            Store s = Json.LoadStore();
            Scanner.SyncDesktopCategory(s);
            if (s.Categories.Count == 1 && s.Categories[0].Items.Count == 0)
            {
                // 空的就再试一次，避免首次启动没数据
                Scanner.SyncDesktopCategory(s);
            }
            return s;
        }

        private static Cat FindCat(Store s, string id)
        {
            foreach (Cat c in s.Categories) if (c.Id == id) return c;
            return null;
        }

        private static void RemoveItem(Cat c, string id)
        {
            for (int i = c.Items.Count - 1; i >= 0; i--) if (c.Items[i].Id == id) c.Items.RemoveAt(i);
        }

        private static void AddPath(Cat c, string path)
        {
            Item item = new Item();
            item.Target = path;
            bool isDir = Directory.Exists(path);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            item.Kind = isDir ? "folder" : (ext == ".url" ? "url" : ext == ".lnk" ? "shortcut" : "file");
            item.Name = isDir ? new DirectoryInfo(path).Name : Path.GetFileNameWithoutExtension(path);
            item.Id = Scanner.MakeId(path + "|" + DateTime.Now.Ticks);
            c.Items.Add(item);
        }

        private static void Launch(string[] args)
        {
            if (args.Length < 2) return;
            string target = args[1];
            string arguments = args.Length > 2 ? args[2] : null;
            if (!File.Exists(target) && !Directory.Exists(target))
            {
                Console.WriteLine("{\"ok\":false,\"error\":\"文件不存在\"}");
                return;
            }
            ProcessStartInfo psi = new ProcessStartInfo(target);
            psi.UseShellExecute = true;
            if (!string.IsNullOrEmpty(arguments)) psi.Arguments = arguments;
            try
            {
                Process.Start(psi);
                Console.WriteLine("{\"ok\":true}");
            }
            catch (Exception ex)
            {
                Console.WriteLine("{\"ok\":false,\"error\":" + Json.Esc(ex.Message) + "}");
            }
        }

        private static void Guard()
        {
            // 常驻：按状态文件把桌面图标钉在该在的状态（F5 / 重启 explorer 后自动复位）
            string last = null;
            while (true)
            {
                try
                {
                    bool hidden = Desktop.ReadState();
                    bool visible = Desktop.Visible();
                    if (visible == hidden) Desktop.Set(!hidden);

                    string stamp = Path.Combine(Paths.Home, "guard.pid");
                    if (last == null)
                    {
                        File.WriteAllText(stamp, Process.GetCurrentProcess().Id.ToString());
                        last = "1";
                    }
                }
                catch { }
                Thread.Sleep(1200);
            }
        }

        private static void EmitState(Store s)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"ok\":true,\"iconsHidden\":").Append(Desktop.Visible() ? "false" : "true");
            sb.Append(",\"categories\":[");
            bool firstCat = true;
            foreach (Cat c in s.Categories)
            {
                if (!firstCat) sb.Append(',');
                firstCat = false;
                sb.Append("{\"id\":").Append(Json.Esc(c.Id));
                sb.Append(",\"name\":").Append(Json.Esc(c.Name));
                sb.Append(",\"items\":[");
                bool firstItem = true;
                foreach (Item i in c.Items)
                {
                    if (!firstItem) sb.Append(',');
                    firstItem = false;
                    string icon = "";
                    try { icon = Icons.Export(i.Target, i.Kind); }
                    catch { }
                    sb.Append("{\"id\":").Append(Json.Esc(i.Id));
                    sb.Append(",\"name\":").Append(Json.Esc(i.Name));
                    sb.Append(",\"target\":").Append(Json.Esc(i.Target));
                    sb.Append(",\"kind\":").Append(Json.Esc(i.Kind));
                    sb.Append(",\"icon\":").Append(Json.Esc(icon));
                    sb.Append(",\"missing\":").Append(File.Exists(i.Target) || Directory.Exists(i.Target) ? "false" : "true");
                    sb.Append('}');
                }
                sb.Append("]}");
            }
            sb.Append("]}");
            Console.WriteLine(sb.ToString());
        }
    }
}
