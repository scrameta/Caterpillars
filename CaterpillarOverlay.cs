#pragma warning disable 618
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using Drawing2D = System.Drawing.Drawing2D;
using Forms = System.Windows.Forms;

namespace CaterpillarOverlay
{
    [Flags]
    public enum TraitFlags
    {
        None        = 0,
        Fearless    = 1 << 0,   // Calm near edges, bolder jumps
        Slow        = 1 << 1,   // Slower walking & jumps
        Sleepy      = 1 << 2,   // Takes naps with Zzz
        FleesMouse  = 1 << 3,   // Runs away from your mouse
        Zoomy       = 1 << 4,   // Fast & energetic
        CursorBuddy = 1 << 5,   // Follows your mouse
        Foodie      = 1 << 6,   // Sprints to snacks & eats fast
        Climber     = 1 << 7,   // Loves high windows & toolbars
        CloudHopper = 1 << 8,   // Floaty low-gravity jumps, soft landings
        Clumsy      = 1 << 9,   // Trips & tumbles easily
        Social      = 1 << 10,  // Likes hanging out with other caterpillars
        Child       = 1 << 11,  // Smaller child caterpillar with quicker steps
        Bouncy      = 1 << 12,  // Extra little bounces on landing
        Crybaby     = 1 << 13,  // Cries easily & sheds extra tears
        Sparkly     = 1 << 14   // Shimmers with twinkling star sparkles
    }

    public class MonsterPreset
    {
        public string Key;
        public TraitFlags Traits;
        public string Name;
        public string Desc;
        public Color BodyColor;
        public Color BorderColor;
        public bool DefaultOn;
        public bool IsCustom;
        public Brush PictureBrush;                 // the body with a picture on it, or null for a plain colour

        public MonsterPreset(string key, TraitFlags traits, string name, string desc, Color bodyColor, Color borderColor, bool defaultOn, bool isCustom)
        {
            Key = key;
            Traits = traits;
            Name = name;
            Desc = desc;
            BodyColor = bodyColor;
            BorderColor = borderColor;
            DefaultOn = defaultOn;
            IsCustom = isCustom;
        }

        public static Color ComputeDarkerBorder(Color body)
        {
            byte r = (byte)Math.Max(0, (int)(body.R * 0.80) - 10);
            byte g = (byte)Math.Max(0, (int)(body.G * 0.80) - 10);
            byte b = (byte)Math.Max(0, (int)(body.B * 0.80) - 10);
            return Color.FromRgb(r, g, b);
        }
    }

    public class Platform
    {
        public long Id;
        public IntPtr Hwnd;
        public double Left;
        public double Right;
        public double Y;
        public bool IsFloor;
        public bool IsWindowTop;

        public double Width { get { return Right - Left; } }
        public double CenterX { get { return 0.5 * (Left + Right); } }
    }

    public class LegState
    {
        public double Ph;
        public double Sp;
        public double Lx;
        public double Ty;
        public double Dx;
        public double Lift;
    }

    public class FoodItem
    {
        public bool IsSub;
        public Platform Plat;
        public double U;
        public double X;
        public double Y;
        public double Vy;
        public bool Falling;
        public int Bites;
        public double Sc;
        public double Sy;
        public double Flip;
        public Monster Eater;                      // apple: the caterpillar eating it
        // A sandwich can be shared: up to two caterpillars, one at each end. Each end keeps its own
        // bites and progress, so the next caterpillar carries on where the last one stopped.
        public List<Monster> Eaters = new List<Monster>(2);
        public int BitesL;                         // bites taken from the left end (Bites counts the right end)
        public double ProgR;
        public double ProgL;
    }

    public enum DrinkPhase
    {
        Falling,    // the glass is dropping in
        Fetch,      // the caterpillar leaves the screen to get its ramp
        PushRamp,   // it pushes the ramp up to the glass with its head
        Climb,      // it walks up the ramp
        Sip,        // it drinks through the straw
        Hop,        // it hops over the glass to the other side
        PushRampAway, // it pushes the ramp back off the screen
        PushOut     // it comes back and pushes the empty glass off too
    }

    // One "embeverage" drink, from the glass falling to it being pushed off the screen
    public class DrinkScene
    {
        public DrinkPhase Phase = DrinkPhase.Falling;
        public Monster Drinker;
        public bool Engaged;        // the drinker is in position for this phase (false again if it gets interrupted)
        public int Side;            // screen edge the ramp comes from and the glass leaves by: -1 left, 1 right
        public double X, Y, Vy;     // centre of the glass base
        public double Sy = 1.0;
        public double Level = 1.0;  // how full the glass is, 0 to 1
        public double RampX;        // upright face of the ramp, next to the glass
        public double RampH;
        public bool RampOut;        // the ramp has been fetched
        public Platform Ground;     // the taskbar, or null for the bottom of the screen
        public double GroundY;
        public double T;
        public bool Napping;        // the drinker dozed off where it stands and will carry on from there
        public double BreakT;       // time left before the drinker comes back from a break
        public int Breaks;          // breaks taken to visit the cursor
        public bool Tripped;        // a clumsy drinker only falls off the ramp once
        public double MoveSpd;      // how fast the drinker is walking, for its legs
    }

    public class Particle
    {
        public double X, Y, Vx, Vy, Gy, Life, MaxLife, Phase, Size, Rot, RotSpd;
        public Color Color;
        public int Kind;    // 0 = tear, 1 = crumb, 2 = Zzz, 3 = sparkle
        public int SubKind; // for sparkle: 0 = 4-point star + halo, 1 = diamond glint
    }

    public class Monster
    {
        public MonsterPreset Preset;
        public TraitFlags Traits { get { return Preset.Traits; } }
        public Brush BodyBrush;
        public Pen BorderPen;

        public LegState[] Legs;
        public List<long> RecentIds = new List<long>();

        public double X, Y, Vx, Vy;
        public int Dir = 1;
        public int VDir = -1;
        public string State = "walk"; // walk, idle, jump, cry, eat, drag, sleep, drink
        public string Mood = "happy"; // happy, pleased, meh, sad, eat, sleep, sip
        public double Timer;
        public Platform Plat;
        public Platform Target;
        public Platform RouteHop;
        public double TargetX;
        public bool Trip;
        public bool IsBounceHop;
        public double Rot;
        public double Sy = 1.0;
        public double FallStartY;
        public double TearCd;
        public double Speed = 1.35;
        public int Turns;
        public double AirT;
        public long FromPlatId;
        public bool LookDown;
        public double EatT;
        public int EatSide = 1;
        public double FetchCd;
        public double FoodT;
        public bool ToFloor;
        public double FearT;
        public double SleepCd;
        public double ZTimer;
        public double JumpGrav = 0.42;
        public int BouncesLeft;
        public double SparkleCd;
        public bool FeetOnFloor;    // leaning, but every foot still reaches the floor (pushing the ramp)

        public bool Has(TraitFlags f) { return (Traits & f) != 0; }
        public double SizeScale { get { return Has(TraitFlags.Child) ? 0.72 : 1.0; } }

        public Monster(MonsterPreset preset, int seedIndex, Platform startPlat, double startX, double screenH, Random rng)
        {
            Preset = preset;
            BodyBrush = preset.PictureBrush ?? new SolidColorBrush(preset.BodyColor);
            BodyBrush.Freeze();
            BorderPen = new Pen(new SolidColorBrush(preset.BorderColor), 2.6);
            BorderPen.LineJoin = PenLineJoin.Round;
            BorderPen.StartLineCap = PenLineCap.Round;
            BorderPen.EndLineCap = PenLineCap.Round;
            BorderPen.Freeze();

            Legs = new LegState[11];
            for (int i = 0; i < 11; i++)
            {
                double yt = (37 * i - 11 * Math.Floor(37.0 * i / 11.0)) / 11.0;
                double mt = 0.37 * i + 0.45 * yt + 0.23 * seedIndex;
                Legs[i] = new LegState
                {
                    Ph = mt - Math.Floor(mt),
                    Sp = 0.84 + 0.34 * yt,
                    Lx = 5.15 * i - 22.5,
                    Ty = 0.36 * i - 9.2
                };
            }

            Plat = startPlat;
            X = startX;
            Y = startPlat != null ? startPlat.Y : screenH - 4;
            FallStartY = Y;
            Dir = rng.NextDouble() < 0.5 ? -1 : 1;
            VDir = (startPlat != null && Y > 0.55 * screenH) ? -1 : 1;
            Timer = 40 + rng.Next(55);
            Speed = 1.15 + 0.4 * rng.NextDouble();
            SleepCd = 180 + rng.Next(260);
            if (startPlat != null) RecentIds.Add(startPlat.Id);
        }
    }

    internal static class NativeMethods
    {
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WM_NCHITTEST = 0x0084;
        public const int HTTRANSPARENT = -1;
        public const int HTCLIENT = 1;
        public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        public const int DWMWA_CLOAKED = 14;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_SHOWWINDOW = 0x0040;

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        public static extern uint GetPixel(IntPtr hdc, int x, int y);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X, Y;
        }

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetProp(IntPtr hWnd, string lpString, IntPtr hData);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        // Windows assumes that any window covering a whole monitor is a full-screen app and drops the
        // taskbar behind it. This documented property says the window is not one. The shell reads it
        // when the window is shown, so call this after the handle exists but before the first show.
        public static void KeepTaskbarVisible(IntPtr hWnd)
        {
            SetProp(hWnd, "NonRudeHWND", new IntPtr(1));
        }

        public static void EnableDpiAwareness()
        {
            try
            {
                SetProcessDpiAwarenessContext(new IntPtr(-4));
            }
            catch
            {
                try { SetProcessDPIAware(); } catch { }
            }
        }
    }

    public class PlatformScanner
    {
        // Window tops are re-read about 60 times a second on a fast thread. Controls inside windows
        // (UI Automation and child windows) are slow to query, so a second thread refreshes those in
        // the background. The fast thread re-applies the cached results relative to wherever each
        // window currently is, so everything follows a window while it is being dragged.
        private const int FastIntervalMs = 12;
        private const int IdleIntervalMs = 30;       // used while nothing on the screen is moving
        private const int DeepMinGapMs = 40;
        private const double MinSurface = 34;        // narrowest edge a caterpillar can stand on
        private const int MaxPlatforms = 300;
        private const int MaxSegs = 300;             // per window
        private const bool WalkOnText = true;        // false: only borders count, never the tops of words
        private const int MaxUiaWindows = 8;
        private const int BackgroundScansPerPass = 2;

        private readonly object _lock = new object();
        private readonly object _winLock = new object();
        private readonly object _cacheLock = new object();
        private List<Platform> _latest = new List<Platform>();
        private List<WinInfo> _windows = new List<WinInfo>();
        private readonly Dictionary<IntPtr, InnerCache> _inner = new Dictionary<IntPtr, InnerCache>();
        private volatile IconSet _iconSet = new IconSet();
        private bool _iconsScanned = false;
        private int _iconsStamp = 0;
        private volatile bool _running = true;
        private volatile bool _enabled = true;
        private IntPtr _overlayHwnd = IntPtr.Zero;
        private double _scaleX = 1.0;
        private double _scaleY = 1.0;
        private double _originX = 0;
        private double _originY = 0;
        private double _screenW = 1920;
        private double _screenH = 1080;
        private volatile Rect[] _ownArt = new Rect[0];   // where the overlay itself is drawing
        private volatile int _innerVersion;          // goes up whenever _inner changes
        private Thread _fastThread;
        private Thread _deepThread;

        // scratch data owned by the fast thread
        private readonly List<Rect> _occluders = new List<Rect>();
        private readonly List<Rect> _noOccluders = new List<Rect>();
        private readonly Dictionary<IntPtr, string> _classCache = new Dictionary<IntPtr, string>();
        private readonly StringBuilder _clsBuf = new StringBuilder(128);
        private int _classCacheStamp = Environment.TickCount;
        private double[] _segAL = new double[64];
        private double[] _segAR = new double[64];
        private double[] _segBL = new double[64];
        private double[] _segBR = new double[64];

        // scratch data owned by the deep thread
        private readonly Dictionary<IntPtr, Rect> _deepLast = new Dictionary<IntPtr, Rect>();

        private static readonly int RectSize = Marshal.SizeOf(typeof(NativeMethods.RECT));

        private static readonly HashSet<int> GoodControlTypes = new HashSet<int>
        {
            ControlType.Button.Id,
            ControlType.Edit.Id,
            ControlType.ComboBox.Id,
            ControlType.Tab.Id,
            ControlType.TabItem.Id,
            ControlType.ToolBar.Id,
            ControlType.MenuBar.Id,
            ControlType.MenuItem.Id,
            ControlType.ListItem.Id,
            ControlType.TreeItem.Id,
            ControlType.DataItem.Id,
            ControlType.Group.Id,
            ControlType.Pane.Id,
            ControlType.Header.Id,
            ControlType.HeaderItem.Id,
            ControlType.Image.Id,
            ControlType.Hyperlink.Id,
            ControlType.Text.Id,
            ControlType.TitleBar.Id,
            ControlType.Slider.Id,
            ControlType.ProgressBar.Id,
            ControlType.Document.Id,
            ControlType.Custom.Id,
            ControlType.CheckBox.Id,
            ControlType.RadioButton.Id,
            ControlType.SplitButton.Id,
            ControlType.List.Id,
            ControlType.Tree.Id,
            ControlType.DataGrid.Id,
            ControlType.Table.Id,
            ControlType.Menu.Id,
            ControlType.StatusBar.Id,
            ControlType.Spinner.Id,
            ControlType.Calendar.Id,
            ControlType.Window.Id
        };

        // Controls whose text or picture can be seen even when they have no border of their own
        private static readonly HashSet<int> InkTypes = new HashSet<int>
        {
            ControlType.Button.Id,
            ControlType.Edit.Id,
            ControlType.ComboBox.Id,
            ControlType.TabItem.Id,
            ControlType.MenuItem.Id,
            ControlType.ListItem.Id,
            ControlType.TreeItem.Id,
            ControlType.DataItem.Id,
            ControlType.Header.Id,
            ControlType.HeaderItem.Id,
            ControlType.Image.Id,
            ControlType.Hyperlink.Id,
            ControlType.Text.Id,
            ControlType.CheckBox.Id,
            ControlType.RadioButton.Id,
            ControlType.SplitButton.Id
        };

        // Containers that hide whatever is scrolled outside them
        private static readonly HashSet<int> ScrollingTypes = new HashSet<int>
        {
            ControlType.List.Id,
            ControlType.Tree.Id,
            ControlType.DataGrid.Id,
            ControlType.Table.Id,
            ControlType.Document.Id
        };

        private class WinInfo
        {
            public IntPtr Hwnd;
            public Rect Bounds;
            public string ClassName;
            public bool IsFullScreen;
            public bool IsTaskbar;
        }

        // A surface found inside a window, stored relative to the window's top-left corner
        private class RelSeg
        {
            public double L, R, Y;
            public Rect Source;      // the control it belongs to, also relative
        }

        // A control that might have an edge worth standing on, in screen coordinates
        private class Candidate
        {
            public Rect Bounds;
            public bool HasInk;      // shows text or a picture, which can be stood on if the control has no visible border
            public bool IsText;      // may hold several lines
        }

        private class InnerCache
        {
            public double Width, Height;
            public int Stamp;
            public bool TopVisible = true;
            public RelSeg[] Segs;
        }

        // A desktop icon surface in screen coordinates
        private class IconSeg
        {
            public double L, R, Y;
        }

        private class IconSet
        {
            public IntPtr ListView = IntPtr.Zero;
            public IconSeg[] Segs = new IconSeg[0];
        }

        private class BfsNode
        {
            public AutomationElement El;
            public int Depth;
            public Rect Clip;     // the part of the screen this element's children can show up in
        }

        public void Start(IntPtr overlayHwnd, double scaleX, double scaleY, double originX, double originY, double screenW, double screenH)
        {
            _overlayHwnd = overlayHwnd;
            _scaleX = scaleX > 0 ? scaleX : 1.0;
            _scaleY = scaleY > 0 ? scaleY : 1.0;
            _originX = originX;
            _originY = originY;
            _screenW = screenW;
            _screenH = screenH;

            _fastThread = new Thread(FastLoop);
            _fastThread.IsBackground = true;
            _fastThread.Start();

            _deepThread = new Thread(DeepLoop);
            _deepThread.SetApartmentState(ApartmentState.MTA);
            _deepThread.IsBackground = true;
            _deepThread.Start();
        }

        public void UpdateScreenBounds(double originX, double originY, double screenW, double screenH)
        {
            _originX = originX;
            _originY = originY;
            _screenW = screenW;
            _screenH = screenH;
        }

        // Tells the scanner where the caterpillars, their food and the menu are, so it never mistakes them for edges
        public void SetOwnArt(Rect[] rects) { _ownArt = rects; }

        public void SetEnabled(bool enabled) { _enabled = enabled; }
        public void Stop() { _running = false; }

        public List<Platform> GetSnapshot()
        {
            lock (_lock) { return _latest; }
        }

        // ---------------------------------------------------------------- fast loop (window tops)

        private void FastLoop()
        {
            Stopwatch sw = new Stopwatch();
            List<WinInfo> built = null;
            IconSet builtIcons = null;
            int builtVersion = 0;
            double builtW = 0, builtH = 0, builtX = 0, builtY = 0;
            int quiet = 0;
            while (_running)
            {
                if (!_enabled)
                {
                    Thread.Sleep(120);
                    continue;
                }

                sw.Reset();
                sw.Start();
                try
                {
                    List<WinInfo> wins = EnumerateWindows();
                    lock (_winLock) { _windows = wins; }
                    int version = _innerVersion;
                    IconSet icons = _iconSet;
                    bool sameWindows = SameWindows(built, wins);
                    quiet = sameWindows ? quiet + 1 : 0;
                    if (!sameWindows || version != builtVersion || icons != builtIcons ||
                        builtW != _screenW || builtH != _screenH || builtX != _originX || builtY != _originY)
                    {
                        builtW = _screenW; builtH = _screenH; builtX = _originX; builtY = _originY;
                        List<Platform> found = BuildPlatforms(wins);
                        lock (_lock) { _latest = found; }
                        built = wins;
                        builtVersion = version;
                        builtIcons = icons;
                    }
                }
                catch { built = null; }

                int wait = (quiet > 80 ? IdleIntervalMs : FastIntervalMs) - (int)sw.ElapsedMilliseconds;
                Thread.Sleep(wait > 1 ? wait : 1);
            }
        }

        private static bool SameWindows(List<WinInfo> a, List<WinInfo> b)
        {
            if (a == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i].Hwnd != b[i].Hwnd || a[i].Bounds != b[i].Bounds) return false;
            }
            return true;
        }

        private bool TryGetWindowBounds(IntPtr hwnd, out Rect dip)
        {
            dip = Rect.Empty;
            NativeMethods.RECT r;
            if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out r, RectSize) != 0)
            {
                if (!NativeMethods.GetWindowRect(hwnd, out r)) return false;
            }

            double sx = _scaleX;
            double sy = _scaleY;
            dip = new Rect(
                r.Left / sx - _originX,
                r.Top / sy - _originY,
                Math.Max(0, (r.Right - r.Left) / sx),
                Math.Max(0, (r.Bottom - r.Top) / sy));
            return true;
        }

        private List<WinInfo> EnumerateWindows()
        {
            double sx = _scaleX;
            double sy = _scaleY;
            double ox = _originX;
            double oy = _originY;
            double W = _screenW;
            double H = _screenH;
            IntPtr overlay = _overlayHwnd;
            List<WinInfo> windows = new List<WinInfo>(32);

            int nowTick = Environment.TickCount;
            if (unchecked(nowTick - _classCacheStamp) > 8000 || _classCache.Count > 600)
            {
                _classCache.Clear();
                _classCacheStamp = nowTick;
            }

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (hWnd == overlay) return true;
                if (!NativeMethods.IsWindowVisible(hWnd)) return true;
                if (NativeMethods.IsIconic(hWnd)) return true;

                // cheap size and position test first, so the slower DWM calls only run for plausible windows
                NativeMethods.RECT raw;
                if (!NativeMethods.GetWindowRect(hWnd, out raw)) return true;
                if ((raw.Right - raw.Left) / sx < 50 || (raw.Bottom - raw.Top) / sy < 20) return true;
                if (raw.Right / sx - ox <= 4 || raw.Left / sx - ox >= W - 4 || raw.Bottom / sy - oy <= 4 || raw.Top / sy - oy >= H - 4) return true;

                int cloaked = 0;
                if (NativeMethods.DwmGetWindowAttribute(hWnd, NativeMethods.DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0)
                    return true;

                string cls;
                if (!_classCache.TryGetValue(hWnd, out cls))
                {
                    _clsBuf.Length = 0;
                    NativeMethods.GetClassName(hWnd, _clsBuf, _clsBuf.Capacity);
                    cls = _clsBuf.ToString();
                    _classCache[hWnd] = cls;
                }
                if (cls == "Progman" || cls == "WorkerW" || cls == "Windows.UI.Core.CoreWindow")
                    return true;

                NativeMethods.RECT r;
                if (NativeMethods.DwmGetWindowAttribute(hWnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out r, RectSize) != 0)
                    r = raw;

                Rect dip = new Rect(
                    r.Left / sx - ox,
                    r.Top / sy - oy,
                    Math.Max(0, (r.Right - r.Left) / sx),
                    Math.Max(0, (r.Bottom - r.Top) / sy));

                if (dip.Width < 50 || dip.Height < 20) return true;
                if (dip.Right <= 4 || dip.Left >= W - 4 || dip.Bottom <= 4 || dip.Top >= H - 4) return true;

                int ex = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
                bool isTaskbar = cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd";
                if (!isTaskbar)
                {
                    // click-through overlays are not something to stand on, and must not hide what is under them
                    if ((ex & NativeMethods.WS_EX_TRANSPARENT) != 0) return true;

                    // a window completely behind another one has no visible edges
                    for (int i = 0; i < windows.Count; i++)
                    {
                        if (windows[i].Bounds.Contains(dip)) return true;
                    }
                }
                if (!isTaskbar && (ex & NativeMethods.WS_EX_TOOLWINDOW) != 0 && dip.Width < 180)
                    return true;

                bool isFs = !isTaskbar && dip.Width >= W * 0.94 && dip.Height >= H * 0.90;
                windows.Add(new WinInfo { Hwnd = hWnd, Bounds = dip, ClassName = cls, IsFullScreen = isFs, IsTaskbar = isTaskbar });
                return windows.Count < 40;
            }, IntPtr.Zero);

            return windows;
        }

        private List<Platform> BuildPlatforms(List<WinInfo> windows)
        {
            double sx = _scaleX;
            double sy = _scaleY;
            double ox = _originX;
            double oy = _originY;
            double W = _screenW;
            double H = _screenH;

            List<Platform> result = new List<Platform>(96);
            List<Rect> occluders = _occluders;
            occluders.Clear();
            bool fullScreenBlocksDesktop = false;

            InnerCache[] caches = new InnerCache[windows.Count];
            lock (_cacheLock)
            {
                for (int i = 0; i < windows.Count; i++)
                {
                    InnerCache found;
                    if (_inner.TryGetValue(windows[i].Hwnd, out found)) caches[i] = found;
                }
            }

            for (int i = 0; i < windows.Count; i++)
            {
                WinInfo w = windows[i];

                InnerCache ic = caches[i];
                if (w.Bounds.Top >= 20 && w.Bounds.Top <= H - 10 && (ic == null || ic.TopVisible))
                {
                    AddClippedSegment(result, occluders, w.Hwnd, Math.Max(2, w.Bounds.Left + 4), Math.Min(W - 2, w.Bounds.Right - 4), w.Bounds.Top, true, w.Bounds.Left, w.Bounds.Top);
                }

                if (ic != null && result.Count < MaxPlatforms &&
                    Math.Abs(ic.Width - w.Bounds.Width) <= 3 && Math.Abs(ic.Height - w.Bounds.Height) <= 3)
                {
                    ApplyInner(ic, w, occluders, result, W, H);
                }

                occluders.Add(w.Bounds);
                if (w.IsFullScreen && i == 0)
                {
                    fullScreenBlocksDesktop = true;
                    break;
                }
            }

            if (!fullScreenBlocksDesktop)
            {
                IntPtr tb = NativeMethods.FindWindow("Shell_TrayWnd", null);
                if (tb != IntPtr.Zero && NativeMethods.IsWindowVisible(tb))
                {
                    NativeMethods.RECT tr;
                    if (NativeMethods.GetWindowRect(tb, out tr))
                    {
                        double ty = tr.Top / sy - oy;
                        if (ty > 40 && ty < H - 4)
                        {
                            AddClippedSegment(result, _noOccluders, tb, Math.Max(2, tr.Left / sx - ox), Math.Min(W - 2, tr.Right / sx - ox), ty, true, tr.Left / sx - ox, ty);
                        }
                    }
                }

                IconSet icons = _iconSet;
                IconSeg[] iconSegs = icons.Segs;
                for (int k = 0; k < iconSegs.Length && result.Count < MaxPlatforms; k++)
                {
                    IconSeg seg = iconSegs[k];
                    double cl = Math.Max(2, seg.L);
                    double cr = Math.Min(W - 2, seg.R);
                    AddClippedSegment(result, occluders, icons.ListView, cl, cr, seg.Y, false, 0, 0);
                }
            }

            if (result.Count < 4)
            {
                double[] ys = { H * 0.24, H * 0.50, H * 0.74 };
                for (int k = 0; k < ys.Length; k++)
                {
                    double lx = (k % 2 == 0) ? W * 0.06 : W * 0.20;
                    double rx = (k % 2 == 0) ? W * 0.80 : W * 0.94;
                    result.Add(new Platform
                    {
                        Id = -100 - k,
                        Hwnd = IntPtr.Zero,
                        Left = lx,
                        Right = rx,
                        Y = ys[k],
                        IsFloor = false,
                        IsWindowTop = (k == 0)
                    });
                }
            }

            return result;
        }

        // Places the cached controls of a window relative to where the window is right now
        private void ApplyInner(InnerCache ic, WinInfo w, List<Rect> occluders, List<Platform> dest, double W, double H)
        {
            double minTop = Math.Max(18, w.Bounds.Top + (w.IsFullScreen ? 18 : 10));
            double maxBot = Math.Min(H - 8, w.Bounds.Bottom - 4);
            double left = w.Bounds.Left;
            double top = w.Bounds.Top;
            RelSeg[] segs = ic.Segs;

            for (int k = 0; k < segs.Length && dest.Count < MaxPlatforms; k++)
            {
                RelSeg s = segs[k];
                double t = top + s.Y;
                if (t < minTop || t > maxBot) continue;

                double cl = Math.Max(2, left + s.L);
                double cr = Math.Min(W - 2, left + s.R);
                AddClippedSegment(dest, occluders, w.Hwnd, cl, cr, t, false, left, top);
            }
        }

        // Adds the parts of a horizontal edge that can really be seen: not behind a window above it, and not
        // doubled up with an edge that is already there. originX/originY is the corner of the window it is in.
        private void AddClippedSegment(List<Platform> dest, List<Rect> occluders, IntPtr hwnd, double l, double r, double y, bool isWinTop, double originX, double originY)
        {
            if (r - l < MinSurface) return;
            if (r < 60 || l > _screenW - 60) return;      // a sliver at the screen side: no room to stay in view
            _segAL[0] = l;
            _segAR[0] = r;
            int n = 1;

            for (int i = 0; i < occluders.Count && n > 0; i++)
            {
                Rect occ = occluders[i];
                if (y >= occ.Top - 2 && y <= occ.Bottom + 2) n = CutSegments(n, occ.Left, occ.Right);
            }
            for (int k = 0; k < dest.Count && n > 0; k++)
            {
                Platform ex = dest[k];
                if (Math.Abs(ex.Y - y) < 11) n = CutSegments(n, ex.Left, ex.Right);
            }

            for (int s = 0; s < n; s++)
            {
                double sl = _segAL[s];
                double sr = _segAR[s];

                // Measured from the window's own corner, so an edge keeps its id while its window is dragged
                long pid = ((long)hwnd.ToInt64() << 21) ^ ((long)Math.Round((y - originY) / 4.0) << 11) ^ (long)Math.Round((sl - originX) / 16.0);
                dest.Add(new Platform
                {
                    Id = pid,
                    Hwnd = hwnd,
                    Left = sl,
                    Right = sr,
                    Y = y,
                    IsFloor = false,
                    IsWindowTop = isWinTop
                });
            }
        }

        // Cuts the range l..r out of the n pieces in _segAL/_segAR and returns how many usable pieces are left
        private int CutSegments(int n, double l, double r)
        {
            int m = 0;
            for (int s = 0; s < n; s++)
            {
                double sl = _segAL[s];
                double sr = _segAR[s];
                if (r <= sl || l >= sr)
                {
                    if (m < _segBL.Length) { _segBL[m] = sl; _segBR[m] = sr; m++; }
                }
                else
                {
                    if (l - sl >= MinSurface && m < _segBL.Length) { _segBL[m] = sl; _segBR[m] = l; m++; }
                    if (sr - r >= MinSurface && m < _segBL.Length) { _segBL[m] = r; _segBR[m] = sr; m++; }
                }
            }
            double[] swapL = _segAL; _segAL = _segBL; _segBL = swapL;
            double[] swapR = _segAR; _segAR = _segBR; _segBR = swapR;
            return m;
        }

        // ---------------------------------------------------------------- deep loop (controls inside windows)

        private void DeepLoop()
        {
            while (_running)
            {
                int wait;
                if (_enabled)
                {
                    Stopwatch sw = Stopwatch.StartNew();
                    try { DeepPass(); }
                    catch { }
                    int spent = (int)sw.ElapsedMilliseconds;
                    // never keep UI Automation busy for more than about half of the time
                    wait = Math.Max(DeepMinGapMs, Math.Min(spent, 400));
                }
                else
                {
                    wait = 250;
                }
                Thread.Sleep(wait);
            }
        }

        private void DeepPass()
        {
            List<WinInfo> wins;
            lock (_winLock) { wins = _windows; }
            if (wins == null || wins.Count == 0) return;

            int uiaCount = 0;
            int backgroundScans = 0;
            List<IntPtr> alive = new List<IntPtr>(8);

            for (int i = 0; i < wins.Count && _running && _enabled; i++)
            {
                WinInfo w = wins[i];
                alive.Add(w.Hwnd);
                bool wantUia = w.IsTaskbar || uiaCount < MaxUiaWindows;
                bool front = w.IsTaskbar || uiaCount == 0;
                if (wantUia && !w.IsTaskbar) uiaCount++;

                // the front window is kept fresh; the ones behind it take turns, a couple in each pass
                if (!front && backgroundScans >= BackgroundScansPerPass) continue;
                if (RefreshInner(wins, i, front && !w.IsTaskbar, wantUia) && !front) backgroundScans++;
                if (w.IsFullScreen && i == 0) break;
            }

            // forget windows that have not been near the top for a while
            int now = Environment.TickCount;
            lock (_cacheLock)
            {
                List<IntPtr> dead = null;
                foreach (KeyValuePair<IntPtr, InnerCache> kv in _inner)
                {
                    if (!alive.Contains(kv.Key) && unchecked(now - kv.Value.Stamp) > 4000)
                    {
                        if (dead == null) dead = new List<IntPtr>();
                        dead.Add(kv.Key);
                    }
                }
                if (dead != null)
                {
                    for (int k = 0; k < dead.Count; k++) _inner.Remove(dead[k]);
                    _innerVersion++;
                }
            }

            List<IntPtr> gone = null;
            foreach (KeyValuePair<IntPtr, Rect> kv in _deepLast)
            {
                if (!alive.Contains(kv.Key))
                {
                    if (gone == null) gone = new List<IntPtr>();
                    gone.Add(kv.Key);
                }
            }
            if (gone != null)
            {
                for (int k = 0; k < gone.Count; k++) _deepLast.Remove(gone[k]);
            }

            if (_running && _enabled && (!_iconsScanned || unchecked(Environment.TickCount - _iconsStamp) > 900))
            {
                RefreshDesktopIcons();
                _iconsScanned = true;
                _iconsStamp = Environment.TickCount;
            }
        }

        // Returns true if the window was scanned
        private bool RefreshInner(List<WinInfo> wins, int index, bool front, bool wantUia)
        {
            WinInfo w = wins[index];
            // A window that is being dragged or resized is left alone until it settles. Its cached
            // controls keep following it in the meantime.
            Rect prev;
            bool moving = false;
            if (_deepLast.TryGetValue(w.Hwnd, out prev))
            {
                moving = Math.Abs(prev.Left - w.Bounds.Left) > 0.5 || Math.Abs(prev.Top - w.Bounds.Top) > 0.5 ||
                         Math.Abs(prev.Width - w.Bounds.Width) > 0.5 || Math.Abs(prev.Height - w.Bounds.Height) > 0.5;
            }
            _deepLast[w.Hwnd] = w.Bounds;
            if (moving) return false;

            InnerCache old;
            lock (_cacheLock) { _inner.TryGetValue(w.Hwnd, out old); }

            int now = Environment.TickCount;
            bool stale = old == null ||
                         Math.Abs(old.Width - w.Bounds.Width) > 3 || Math.Abs(old.Height - w.Bounds.Height) > 3 ||
                         unchecked(now - old.Stamp) > (front ? 250 : 800);
            if (!stale) return false;

            InnerCache fresh = ScanWindowInner(wins, index, old, wantUia, front || w.IsFullScreen);
            if (fresh != null)
            {
                if (old != null && SameSegs(old, fresh))
                {
                    old.Stamp = fresh.Stamp;      // nothing changed, so there is nothing to rebuild
                }
                else
                {
                    lock (_cacheLock) { _inner[w.Hwnd] = fresh; _innerVersion++; }
                }
            }
            else if (old != null)
            {
                old.Stamp = now;
            }
            return true;
        }

        private static bool SameSegs(InnerCache a, InnerCache b)
        {
            if (a.TopVisible != b.TopVisible || a.Width != b.Width || a.Height != b.Height || a.Segs.Length != b.Segs.Length) return false;
            for (int i = 0; i < a.Segs.Length; i++)
            {
                RelSeg p = a.Segs[i];
                RelSeg q = b.Segs[i];
                if (p.L != q.L || p.R != q.R || p.Y != q.Y) return false;
            }
            return true;
        }

        private InnerCache ScanWindowInner(List<WinInfo> wins, int index, InnerCache old, bool wantUia, bool deep)
        {
            WinInfo w = wins[index];
            Rect b0;
            if (!TryGetWindowBounds(w.Hwnd, out b0)) return null;

            List<Candidate> found = new List<Candidate>(128);
            if (wantUia) CollectUia(w, b0, found, deep);
            if (!w.IsTaskbar && _running) CollectChildWindows(w, b0, found);

            Rect[] own = _ownArt;
            ScreenPatch shot = ScreenPatch.Capture(b0, _scaleX, _scaleY, _originX, _originY, _screenW, _screenH);

            // If the window moved while it was being scanned, the positions are not trustworthy
            Rect b1;
            if (!TryGetWindowBounds(w.Hwnd, out b1)) return null;
            if (Math.Abs(b1.Left - b0.Left) > 1.0 || Math.Abs(b1.Top - b0.Top) > 1.0 ||
                Math.Abs(b1.Width - b0.Width) > 1.0 || Math.Abs(b1.Height - b0.Height) > 1.0)
                return null;

            InnerCache cache = new InnerCache();
            cache.Width = b0.Width;
            cache.Height = b0.Height;
            cache.Stamp = Environment.TickCount;
            KeepVisible(cache, found, shot, b0, wins, index, own, old);
            return cache;
        }

        // Apps report plenty of boxes nobody can see. This keeps only the edges that show up in the pixels
        // on the screen: a visible border, or failing that the top of the text or picture inside.
        private void KeepVisible(InnerCache cache, List<Candidate> found, ScreenPatch shot, Rect wb,
                                 List<WinInfo> wins, int index, Rect[] own, InnerCache old)
        {
            List<RelSeg> segs = new List<RelSeg>(64);
            List<Rect> hidden = new List<Rect>(own);
            for (int i = 0; i < index; i++) hidden.Add(wins[i].Bounds);
            HashSet<Rect> done = new HashSet<Rect>();
            List<Rect> near = new List<Rect>();
            List<double[]> edges = new List<double[]>();

            for (int i = 0; i < found.Count && segs.Count < MaxSegs; i++)
            {
                Rect b = found[i].Bounds;
                Rect source = new Rect(b.Left - wb.Left, b.Top - wb.Top, b.Width, b.Height);
                if (!done.Add(source)) continue;

                if (shot == null)
                {
                    AddRelSeg(segs, wb, b.Left, b.Right, b.Top, source);
                    continue;
                }
                // Something of ours is in front of it, so it can't be judged now: go by what was seen before
                if (old != null && Touches(own, b) && ReuseSegs(old, source, segs)) continue;

                near.Clear();
                for (int k = 0; k < hidden.Count; k++)
                {
                    if (hidden[k].IntersectsWith(b)) near.Add(hidden[k]);
                }
                edges.Clear();
                double l, r, y;
                if (shot.FindLine(b, near, 3, 9, 0.6, out l, out r, out y)) edges.Add(new double[] { l, r, y });
                if (WalkOnText && found[i].HasInk && (edges.Count == 0 || found[i].IsText))
                    shot.FindInk(b, near, found[i].IsText ? 12 : 1, MinSurface, edges);
                for (int k = 0; k < edges.Count; k++) AddRelSeg(segs, wb, edges[k][0], edges[k][1], edges[k][2], source);
            }
            cache.Segs = segs.ToArray();

            if (shot != null && wins[index].Bounds.Top >= 20 && !wins[index].IsTaskbar)
            {
                Rect top = new Rect(wb.Left + 8, wb.Top, Math.Max(0, wb.Width - 16), 4);
                if (old != null && Touches(own, top)) cache.TopVisible = old.TopVisible;
                else
                {
                    double l, r, y;
                    cache.TopVisible = shot.VisibleSamples(top, hidden) < 10 || shot.FindLine(top, hidden, 2, 5, 0.5, out l, out r, out y);
                }
            }
        }

        private static bool Touches(Rect[] rects, Rect b)
        {
            for (int i = 0; i < rects.Length; i++)
            {
                if (rects[i].IntersectsWith(b)) return true;
            }
            return false;
        }

        private static bool ReuseSegs(InnerCache old, Rect source, List<RelSeg> segs)
        {
            bool any = false;
            for (int i = 0; i < old.Segs.Length; i++)
            {
                Rect o = old.Segs[i].Source;
                if (Math.Abs(o.Left - source.Left) > 0.6 || Math.Abs(o.Top - source.Top) > 0.6 ||
                    Math.Abs(o.Width - source.Width) > 0.6 || Math.Abs(o.Height - source.Height) > 0.6) continue;
                segs.Add(old.Segs[i]);
                any = true;
            }
            return any;
        }

        // Asks for everything needed about an element in the same call that finds it. Each separate question
        // is a round trip to the other program, so this is several times cheaper than asking one by one.
        private static CacheRequest MakeUiaRequest()
        {
            CacheRequest req = new CacheRequest();
            req.Add(AutomationElement.IsOffscreenProperty);
            req.Add(AutomationElement.BoundingRectangleProperty);
            req.Add(AutomationElement.ControlTypeProperty);
            req.TreeScope = TreeScope.Element;
            return req;
        }

        private bool TryGetCachedBounds(AutomationElement el, out Rect dip)
        {
            dip = Rect.Empty;
            Rect br = el.Cached.BoundingRectangle;
            if (br.IsEmpty || double.IsNaN(br.Left) || double.IsInfinity(br.Left) || double.IsNaN(br.Width) || double.IsInfinity(br.Width))
                return false;
            dip = new Rect(br.Left / _scaleX - _originX, br.Top / _scaleY - _originY, br.Width / _scaleX, br.Height / _scaleY);
            return true;
        }

        private void CollectUia(WinInfo win, Rect wb, List<Candidate> dest, bool deep)
        {
            try
            {
                AutomationElement root = AutomationElement.FromHandle(win.Hwnd);
                if (root == null) return;

                TreeWalker walker = TreeWalker.ControlViewWalker;
                CacheRequest req = MakeUiaRequest();
                Queue<BfsNode> q = new Queue<BfsNode>();
                q.Enqueue(new BfsNode { El = root, Depth = 0, Clip = wb });

                int seen = 0;
                int maxNodes = deep ? 900 : 400;
                int maxDepth = deep ? 24 : 14;
                int sibLimit = deep ? 160 : 80;
                long timeCap = deep ? 260 : 160;
                Stopwatch budget = Stopwatch.StartNew();

                while (q.Count > 0)
                {
                    BfsNode cur = q.Dequeue();
                    try
                    {
                        AutomationElement child = walker.GetFirstChild(cur.El, req);
                        for (int sib = 0; child != null && sib < sibLimit; sib++)
                        {
                            if (++seen > maxNodes || dest.Count >= 2 * MaxSegs || budget.ElapsedMilliseconds >= timeCap || !_running) return;

                            Rect clip = cur.Clip;
                            bool showsChildren = true;
                            Rect b;
                            if (TryGetCachedBounds(child, out b) && b.Width > 0 && b.Height > 0)
                            {
                                ControlType ct = child.Cached.ControlType;
                                if (!child.Cached.IsOffscreen) AddUiaEdge(b, ct, wb, clip, dest);
                                if (ct != null && ScrollingTypes.Contains(ct.Id))
                                {
                                    clip.Intersect(b);
                                    showsChildren = !clip.IsEmpty;
                                }
                            }
                            if (showsChildren && cur.Depth + 1 < maxDepth)
                                q.Enqueue(new BfsNode { El = child, Depth = cur.Depth + 1, Clip = clip });

                            child = walker.GetNextSibling(child, req);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        // Keeps the top edge of a control if it is a kind worth standing on and really in view
        private static void AddUiaEdge(Rect b, ControlType ct, Rect wb, Rect clip, List<Candidate> dest)
        {
            if (ct == null || !GoodControlTypes.Contains(ct.Id)) return;
            if (b.Height < 8 || (b.Width > wb.Width * 0.95 && b.Height > wb.Height * 0.84)) return;
            if (b.Top < clip.Top || b.Top > clip.Bottom) return;     // scrolled out of view
            b.Intersect(clip);
            if (b.IsEmpty || b.Width < MinSurface) return;
            bool text = ct.Id == ControlType.Text.Id || ct.Id == ControlType.Hyperlink.Id;
            dest.Add(new Candidate { Bounds = b, HasInk = InkTypes.Contains(ct.Id), IsText = text });
        }

        private static void AddRelSeg(List<RelSeg> dest, Rect wb, double l, double r, double y, Rect source)
        {
            l = Math.Max(wb.Left + 2, l);
            r = Math.Min(wb.Right - 2, r);
            if (r - l < MinSurface) return;
            dest.Add(new RelSeg { L = l - wb.Left, R = r - wb.Left, Y = y - wb.Top, Source = source });
        }

        private void CollectChildWindows(WinInfo win, Rect wb, List<Candidate> dest)
        {
            double sx = _scaleX;
            double sy = _scaleY;
            double ox = _originX;
            double oy = _originY;
            int count = 0;

            NativeMethods.EnumChildWindows(win.Hwnd, delegate(IntPtr child, IntPtr lp)
            {
                if (++count > 200 || dest.Count >= 2 * MaxSegs) return false;
                if (!NativeMethods.IsWindowVisible(child)) return true;

                NativeMethods.RECT cr;
                if (!NativeMethods.GetWindowRect(child, out cr)) return true;

                double l = cr.Left / sx - ox;
                double t = cr.Top / sy - oy;
                double ri = cr.Right / sx - ox;
                double bt = cr.Bottom / sy - oy;
                double cw = ri - l;
                double chh = bt - t;

                if (chh >= 14 && !(cw > wb.Width * 0.95 && chh > wb.Height * 0.85) && t >= wb.Top && t <= wb.Bottom)
                {
                    Rect b = new Rect(l, t, Math.Max(0, cw), chh);
                    b.Intersect(wb);
                    if (!b.IsEmpty && b.Width >= MinSurface) dest.Add(new Candidate { Bounds = b });
                }
                return true;
            }, IntPtr.Zero);
        }

        private IntPtr FindDesktopListView()
        {
            IntPtr defView = IntPtr.Zero;
            IntPtr progman = NativeMethods.FindWindow("Progman", null);
            if (progman != IntPtr.Zero)
            {
                defView = NativeMethods.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            }

            if (defView == IntPtr.Zero)
            {
                NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    IntPtr child = NativeMethods.FindWindowEx(hWnd, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (child != IntPtr.Zero)
                    {
                        defView = child;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);
            }

            if (defView == IntPtr.Zero) return IntPtr.Zero;
            return NativeMethods.FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
        }

        private void RefreshDesktopIcons()
        {
            double H = _screenH;

            IconSet newSet = new IconSet();
            List<IconSeg> list = new List<IconSeg>();
            try
            {
                IntPtr lv = FindDesktopListView();
                if (lv != IntPtr.Zero && NativeMethods.IsWindowVisible(lv))
                {
                    newSet.ListView = lv;
                    AutomationElement root = AutomationElement.FromHandle(lv);
                    if (root != null)
                    {
                        TreeWalker walker = TreeWalker.ControlViewWalker;
                        CacheRequest req = MakeUiaRequest();
                        AutomationElement item = walker.GetFirstChild(root, req);
                        Stopwatch budget = Stopwatch.StartNew();
                        int scanned = 0;

                        while (item != null && scanned < 250 && list.Count < 200 && budget.ElapsedMilliseconds < 300 && _running)
                        {
                            scanned++;
                            try
                            {
                                Rect b;
                                if (!item.Cached.IsOffscreen && TryGetCachedBounds(item, out b) &&
                                    b.Width >= MinSurface + 8 && b.Width <= 260 && b.Height >= 30 && b.Height <= 220)
                                {
                                    double iconY = b.Top + 4.0;
                                    if (iconY >= 12 && iconY <= H - 14)
                                        {
                                        // the picture in the middle, not the see-through box around it
                                        double half = Math.Min(26, 0.5 * b.Width - 4);
                                        double mid = b.Left + 0.5 * b.Width;
                                        list.Add(new IconSeg { L = mid - half, R = mid + half, Y = iconY });
                                    }
                                }
                            }
                            catch { }

                            try { item = walker.GetNextSibling(item, req); }
                            catch { break; }
                        }
                    }
                }
            }
            catch { }

            newSet.Segs = list.ToArray();
            if (!SameIcons(_iconSet, newSet)) _iconSet = newSet;
        }

        private static bool SameIcons(IconSet a, IconSet b)
        {
            if (a.ListView != b.ListView || a.Segs.Length != b.Segs.Length) return false;
            for (int i = 0; i < a.Segs.Length; i++)
            {
                IconSeg p = a.Segs[i];
                IconSeg q = b.Segs[i];
                if (p.L != q.L || p.R != q.R || p.Y != q.Y) return false;
            }
            return true;
        }
    }

    // A copy of the pixels in part of the screen, for checking which edges can really be seen.
    // Goes in and out in overlay coordinates; works in screen pixels inside.
    internal sealed class ScreenPatch
    {
        private int[] _px;
        private int _x, _y, _w, _h;
        private double _sx, _sy, _ox, _oy;

        public static ScreenPatch Capture(Rect area, double sx, double sy, double ox, double oy, double screenW, double screenH)
        {
            area.Inflate(5, 5);
            area.Intersect(new Rect(0, 0, screenW, screenH));
            if (area.IsEmpty) return null;
            ScreenPatch p = new ScreenPatch { _sx = sx, _sy = sy, _ox = ox, _oy = oy };
            p._x = (int)Math.Floor((area.Left + ox) * sx);
            p._y = (int)Math.Floor((area.Top + oy) * sy);
            p._w = (int)Math.Floor(area.Width * sx);
            p._h = (int)Math.Floor(area.Height * sy);
            if (p._w < 8 || p._h < 8) return null;
            try
            {
                using (Drawing.Bitmap bmp = new Drawing.Bitmap(p._w, p._h, Drawing.Imaging.PixelFormat.Format32bppRgb))
                {
                    using (Drawing.Graphics g = Drawing.Graphics.FromImage(bmp))
                        g.CopyFromScreen(p._x, p._y, 0, 0, bmp.Size);
                    Drawing.Imaging.BitmapData data = bmp.LockBits(new Drawing.Rectangle(0, 0, p._w, p._h),
                        Drawing.Imaging.ImageLockMode.ReadOnly, Drawing.Imaging.PixelFormat.Format32bppRgb);
                    try
                    {
                        p._px = new int[p._w * p._h];
                        Marshal.Copy(data.Scan0, p._px, 0, p._px.Length);
                    }
                    finally { bmp.UnlockBits(data); }
                }
                return p;
            }
            catch { return null; }      // no picture (locked screen, for example): the caller does without
        }

        private int PxX(double x) { return (int)Math.Round((x + _ox) * _sx) - _x; }
        private int PxY(double y) { return (int)Math.Round((y + _oy) * _sy) - _y; }
        private double DipX(int x) { return (x + _x) / _sx - _ox; }
        private double DipY(int y) { return (y + _y) / _sy - _oy; }

        private static int Diff(int a, int b)
        {
            int r = Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255));
            int g = Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255));
            int bl = Math.Abs((a & 255) - (b & 255));
            return Math.Max(r, Math.Max(g, bl));
        }

        // Which pixel columns of a row band are in plain view
        private bool[] OpenColumns(int x0, int x1, double top, double bottom, List<Rect> hidden)
        {
            bool[] open = new bool[x1 - x0];
            for (int i = 0; i < open.Length; i++) open[i] = true;
            for (int k = 0; k < hidden.Count; k++)
            {
                Rect h = hidden[k];
                if (h.Bottom < top || h.Top > bottom) continue;
                int a = Math.Max(0, PxX(h.Left) - x0);
                int b = Math.Min(open.Length, PxX(h.Right) - x0 + 1);
                for (int i = a; i < b; i++) open[i] = false;
            }
            return open;
        }

        public int VisibleSamples(Rect b, List<Rect> hidden)
        {
            int x0 = Math.Max(0, PxX(b.Left));
            int x1 = Math.Min(_w, PxX(b.Right));
            if (x1 <= x0 || PxY(b.Top) < 1) return 0;
            bool[] open = OpenColumns(x0, x1, b.Top - 3, b.Top + 3, hidden);
            int n = 0;
            for (int i = 0; i < open.Length; i++) if (open[i]) n++;
            return n;
        }

        // Looks for a horizontal line or colour change along the top of b, within reach pixels of it
        public bool FindLine(Rect b, List<Rect> hidden, int reach, int contrast, double share, out double l, out double r, out double y)
        {
            l = r = y = 0;
            int x0 = Math.Max(0, PxX(b.Left));
            int x1 = Math.Min(_w, PxX(b.Right));
            if (x1 - x0 < 8) return false;
            bool[] open = OpenColumns(x0, x1, b.Top - reach, b.Top + reach, hidden);
            int step = Math.Max(1, (x1 - x0) / 160);
            int total = 0;
            for (int i = 0; i < open.Length; i += step) if (open[i]) total++;
            if (total < 8) return false;

            int mid = PxY(b.Top);
            int bestHits = 0, bestRow = -1;
            for (int d = 0; d <= 2 * reach; d++)
            {
                int row = mid + ((d & 1) == 0 ? -d / 2 : (d + 1) / 2);      // nearest rows first
                if (row < 1 || row >= _h) continue;
                int hits = 0;
                for (int i = 0; i < open.Length; i += step)
                {
                    int at = row * _w + x0 + i;
                    if (open[i] && Diff(_px[at], _px[at - _w]) >= contrast) hits++;
                }
                if (hits > bestHits) { bestHits = hits; bestRow = row; }
            }
            if (bestRow < 0 || bestHits < share * total) return false;

            int first = -1, last = -1;
            for (int i = 0; i < open.Length; i++)
            {
                int at = bestRow * _w + x0 + i;
                if (!open[i] || Diff(_px[at], _px[at - _w]) < contrast) continue;
                if (first < 0) first = i;
                last = i;
            }
            l = DipX(x0 + first);
            r = DipX(x0 + last + 1);
            y = DipY(bestRow);
            return true;
        }

        // Finds the tops of the lines of text (or of a picture) inside b, as { left, right, top }
        public void FindInk(Rect b, List<Rect> hidden, int maxLines, double minWidth, List<double[]> dest)
        {
            const int Contrast = 40;
            int x0 = Math.Max(0, PxX(b.Left));
            int x1 = Math.Min(_w, PxX(b.Right));
            int y0 = Math.Max(0, PxY(b.Top));
            int y1 = Math.Min(_h, PxY(b.Bottom));
            if (x1 - x0 < 8 || y1 - y0 < 5) return;
            y1 = Math.Min(y1, y0 + 900);
            bool[] open = OpenColumns(x0, x1, b.Top, b.Bottom, hidden);

            // the most common colour in a sprinkling of pixels is the background
            Dictionary<int, int> tally = new Dictionary<int, int>();
            int back = 0, backCount = 0;
            int sx = Math.Max(1, (x1 - x0) / 40);
            int sy = Math.Max(1, (y1 - y0) / 20);
            for (int y = y0; y < y1; y += sy)
            {
                for (int i = 0; i < open.Length; i += sx)
                {
                    if (!open[i]) continue;
                    int c = _px[y * _w + x0 + i] & 0xFFFFFF;
                    int n;
                    tally.TryGetValue(c, out n);
                    tally[c] = ++n;
                    if (n > backCount) { backCount = n; back = c; }
                }
            }
            if (backCount == 0) return;

            int lines = 0;
            int start = -1;
            for (int y = y0; y <= y1 && lines < maxLines; y++)
            {
                bool ink = false;
                for (int i = 0; y < y1 && i < open.Length; i++)
                {
                    if (open[i] && Diff(_px[y * _w + x0 + i], back) >= Contrast) { ink = true; break; }
                }
                if (ink)
                {
                    if (start < 0) start = y;
                }
                else if (start >= 0)
                {
                    if (y - start >= 5)      // thinner than this is an underline, not letters
                    {
                        AddInkRuns(x0, start, y, open, back, Contrast, minWidth, dest);
                        lines++;
                    }
                    start = -1;
                }
            }
        }

        // Splits one line at wide gaps, so there is always something to see underfoot
        private void AddInkRuns(int x0, int top, int bottom, bool[] open, int back, int contrast, double minWidth, List<double[]> dest)
        {
            int gap = (int)(24 * _sx);
            int first = -1, last = -1, runTop = bottom;
            for (int i = 0; i <= open.Length; i++)
            {
                int inkAt = -1;
                if (i < open.Length && open[i])
                {
                    for (int y = top; y < bottom; y++)
                    {
                        if (Diff(_px[y * _w + x0 + i], back) >= contrast) { inkAt = y; break; }
                    }
                }
                if (first >= 0 && (i == open.Length || (inkAt >= 0 && i - last > gap)))
                {
                    double l = DipX(x0 + first);
                    double r = DipX(x0 + last + 1);
                    if (r - l >= minWidth) dest.Add(new double[] { l, r, DipY(runTop) });
                    first = -1;
                    runTop = bottom;
                }
                if (inkAt >= 0)
                {
                    if (first < 0) first = i;
                    last = i;
                    if (inkAt < runTop) runTop = inkAt;
                }
            }
        }
    }

    public class OverlayCanvas : FrameworkElement
    {
        public Action<DrawingContext> RenderCallback;

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            return new PointHitTestResult(this, hitTestParameters.HitPoint);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (RenderCallback != null)
            {
                RenderCallback(drawingContext);
            }
        }
    }

    // ==================== INTERACTIVE HSV COLOR WHEEL ====================

    public class ColorWheelControl : FrameworkElement
    {
        public event EventHandler ColorChanged;

        private const int WheelSize = 148;

        // The middle of the wheel stays white and then eases into colour slowly, so the light pastel
        // shades get a big share of the wheel instead of a tiny dot in the centre.
        private const double LightCore = 0.12;
        private const double LightCurve = 1.8;

        // Darkest brightness the "Light" slider offers
        private const double MinPickBrightness = 0.25;

        private WriteableBitmap _bmp;
        private double _hue = 195.0;
        private double _sat = 0.36;
        private double _radFrac;
        private double _val = 0.98;
        private bool _dragging;

        public ColorWheelControl()
        {
            Width = WheelSize;
            Height = WheelSize;
            Cursor = Cursors.Cross;
            _radFrac = SatToRadius(_sat);
            RebuildBitmap();
        }

        // t is the distance from the centre as a fraction of the wheel radius (0..1)
        public static double RadiusToSat(double t)
        {
            if (t <= LightCore) return 0.0;
            if (t >= 1.0) return 1.0;
            return Math.Pow((t - LightCore) / (1.0 - LightCore), LightCurve);
        }

        public static double SatToRadius(double s)
        {
            if (s <= 0.0) return 0.0;
            if (s >= 1.0) return 1.0;
            return LightCore + (1.0 - LightCore) * Math.Pow(s, 1.0 / LightCurve);
        }

        public Color SelectedColor { get { return HsvToRgb(_hue, _sat, _val); } }

        public double Brightness
        {
            get { return _val; }
            set
            {
                double nv = value < 0.18 ? 0.18 : (value > 1.0 ? 1.0 : value);
                if (Math.Abs(nv - _val) > 0.001)
                {
                    _val = nv;
                    RebuildBitmap();
                    InvalidateVisual();
                    RaiseChanged();
                }
            }
        }

        // Moves the marker (and the brightness) to a colour picked from somewhere else, e.g. the screen
        public void SetColor(Color c)
        {
            double r = c.R / 255.0;
            double g = c.G / 255.0;
            double b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            double delta = max - min;

            double h = _hue;
            if (delta > 0.0001)
            {
                if (max == r) h = 60.0 * (((g - b) / delta) % 6.0);
                else if (max == g) h = 60.0 * (((b - r) / delta) + 2.0);
                else h = 60.0 * (((r - g) / delta) + 4.0);
                if (h < 0) h += 360.0;
            }

            double s = max > 0.0001 ? delta / max : 0.0;
            double v = max < MinPickBrightness ? MinPickBrightness : max;

            bool brightnessChanged = Math.Abs(v - _val) > 0.001;
            _hue = h;
            _sat = s;
            _radFrac = SatToRadius(s);
            _val = v;
            if (brightnessChanged) RebuildBitmap();
            InvalidateVisual();
            RaiseChanged();
        }

        // Lets a live picker put the wheel back exactly as it was if the pick is cancelled
        public double[] SaveState()
        {
            return new double[] { _hue, _radFrac, _val };
        }

        public void RestoreState(double[] state)
        {
            if (state == null || state.Length < 3) return;
            _hue = state[0];
            _radFrac = state[1];
            _sat = RadiusToSat(_radFrac);
            _val = state[2];
            RebuildBitmap();
            InvalidateVisual();
            RaiseChanged();
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            return new PointHitTestResult(this, hitTestParameters.HitPoint);
        }

        private void RebuildBitmap()
        {
            if (_bmp == null)
            {
                _bmp = new WriteableBitmap(WheelSize, WheelSize, 96, 96, PixelFormats.Bgra32, null);
            }

            byte[] pixels = new byte[WheelSize * WheelSize * 4];
            double cx = WheelSize * 0.5;
            double cy = WheelSize * 0.5;
            double rad = WheelSize * 0.5 - 3.0;

            for (int y = 0; y < WheelSize; y++)
            {
                double dy = y - cy;
                for (int x = 0; x < WheelSize; x++)
                {
                    double dx = x - cx;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    if (dist <= rad + 1.0)
                    {
                        double t = dist / rad;
                        if (t > 1.0) t = 1.0;
                        double sat = RadiusToSat(t);
                        double ang = Math.Atan2(dy, dx) * 180.0 / Math.PI;
                        if (ang < 0) ang += 360.0;
                        Color c = HsvToRgb(ang, sat, _val);
                        byte alpha = dist <= rad ? (byte)255 : (byte)Math.Max(0, Math.Min(255, (int)((rad + 1.0 - dist) * 255.0)));

                        int idx = (y * WheelSize + x) * 4;
                        pixels[idx + 0] = c.B;
                        pixels[idx + 1] = c.G;
                        pixels[idx + 2] = c.R;
                        pixels[idx + 3] = alpha;
                    }
                }
            }
            _bmp.WritePixels(new Int32Rect(0, 0, WheelSize, WheelSize), pixels, WheelSize * 4, 0);
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawImage(_bmp, new Rect(0, 0, WheelSize, WheelSize));

            double cx = WheelSize * 0.5;
            double cy = WheelSize * 0.5;
            double rad = WheelSize * 0.5 - 3.0;

            Pen rim = new Pen(new SolidColorBrush(Color.FromRgb(210, 185, 210)), 1.5);
            dc.DrawEllipse(null, rim, new Point(cx, cy), rad + 0.5, rad + 0.5);

            double a = _hue * Math.PI / 180.0;
            double mx = cx + Math.Cos(a) * _radFrac * rad;
            double my = cy + Math.Sin(a) * _radFrac * rad;

            dc.DrawEllipse(new SolidColorBrush(SelectedColor), new Pen(Brushes.Black, 2.8), new Point(mx, my), 6.5, 6.5);
            dc.DrawEllipse(null, new Pen(Brushes.White, 1.6), new Point(mx, my), 5.6, 5.6);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            _dragging = true;
            CaptureMouse();
            UpdateFromPoint(e.GetPosition(this));
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging) UpdateFromPoint(e.GetPosition(this));
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                ReleaseMouseCapture();
                e.Handled = true;
            }
        }

        private void UpdateFromPoint(Point p)
        {
            double cx = WheelSize * 0.5;
            double cy = WheelSize * 0.5;
            double rad = WheelSize * 0.5 - 3.0;
            double dx = p.X - cx;
            double dy = p.Y - cy;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            double t = dist / rad;
            if (t > 1.0) t = 1.0;
            _radFrac = t;
            _sat = RadiusToSat(t);
            double ang = Math.Atan2(dy, dx) * 180.0 / Math.PI;
            if (ang < 0) ang += 360.0;
            _hue = ang;
            InvalidateVisual();
            RaiseChanged();
        }

        private void RaiseChanged()
        {
            if (ColorChanged != null) ColorChanged(this, EventArgs.Empty);
        }

        public static Color HsvToRgb(double h, double s, double v)
        {
            h = ((h % 360.0) + 360.0) % 360.0;
            double c = v * s;
            double x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
            double m = v - c;
            double r1 = 0, g1 = 0, b1 = 0;

            if (h < 60) { r1 = c; g1 = x; }
            else if (h < 120) { r1 = x; g1 = c; }
            else if (h < 180) { g1 = c; b1 = x; }
            else if (h < 240) { g1 = x; b1 = c; }
            else if (h < 300) { r1 = x; b1 = c; }
            else { r1 = c; b1 = x; }

            byte r = (byte)Math.Max(0, Math.Min(255, (int)Math.Round((r1 + m) * 255.0)));
            byte g = (byte)Math.Max(0, Math.Min(255, (int)Math.Round((g1 + m) * 255.0)));
            byte b = (byte)Math.Max(0, Math.Min(255, (int)Math.Round((b1 + m) * 255.0)));
            return Color.FromRgb(r, g, b);
        }
    }

    // ==================== LIVE SCREEN COLOUR PICKER ====================
    // No screenshot and no zoom: while picking, the colour of the real pixel under the pointer is read
    // continuously (so video or animations keep updating), a small swatch follows the pointer, and
    // the click that finishes the pick is caught so it never reaches the program underneath.

    internal sealed class LiveScreenSampler : IDisposable
    {
        private IntPtr _dc;

        public LiveScreenSampler()
        {
            _dc = NativeMethods.GetDC(IntPtr.Zero);
        }

        public bool TryGet(int x, int y, out Color color)
        {
            color = Colors.Black;
            if (_dc == IntPtr.Zero) return false;
            uint cr = NativeMethods.GetPixel(_dc, x, y);
            if (cr == 0xFFFFFFFF) return false;
            color = Color.FromRgb((byte)(cr & 0xFF), (byte)((cr >> 8) & 0xFF), (byte)((cr >> 16) & 0xFF));
            return true;
        }

        public void Dispose()
        {
            if (_dc != IntPtr.Zero)
            {
                NativeMethods.ReleaseDC(IntPtr.Zero, _dc);
                _dc = IntPtr.Zero;
            }
        }
    }

    // Small click-through label that follows the pointer and shows the colour under it
    internal sealed class PickerTipForm : Forms.Form
    {
        private const int TipW = 118;
        private const int TipH = 32;

        private readonly Drawing.Font _font = new Drawing.Font("Consolas", 10f, Drawing.FontStyle.Bold);
        private readonly Drawing.SolidBrush _brush = new Drawing.SolidBrush(Drawing.Color.Black);
        private Drawing.Color _color = Drawing.Color.Black;

        public PickerTipForm()
        {
            AutoScaleMode = Forms.AutoScaleMode.None;
            FormBorderStyle = Forms.FormBorderStyle.None;
            StartPosition = Forms.FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            Size = new Drawing.Size(TipW, TipH);
            BackColor = Drawing.Color.FromArgb(32, 32, 32);
            Opacity = 0.97;
            SetStyle(Forms.ControlStyles.AllPaintingInWmPaint | Forms.ControlStyles.UserPaint | Forms.ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override Forms.CreateParams CreateParams
        {
            get
            {
                Forms.CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000020 | 0x08000000 | 0x00000080;   // transparent to clicks, no activation, tool window
                return cp;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _font.Dispose();
                _brush.Dispose();
            }
            base.Dispose(disposing);
        }

        public void UpdateTip(Drawing.Point pointer, Color color)
        {
            Drawing.Color c = Drawing.Color.FromArgb(color.R, color.G, color.B);
            bool changed = c != _color;
            _color = c;

            Drawing.Rectangle area = Forms.Screen.FromPoint(pointer).Bounds;
            int x = pointer.X + 22;
            int y = pointer.Y + 22;
            if (x + TipW > area.Right) x = pointer.X - 22 - TipW;
            if (y + TipH > area.Bottom) y = pointer.Y - 22 - TipH;

            if (Left != x || Top != y) Location = new Drawing.Point(x, y);
            if (changed) Invalidate();
        }

        protected override void OnPaint(Forms.PaintEventArgs e)
        {
            Drawing.Graphics g = e.Graphics;
            g.Clear(Drawing.Color.FromArgb(32, 32, 32));
            _brush.Color = _color;
            g.FillRectangle(_brush, 5, 5, 22, 22);
            g.DrawRectangle(Drawing.Pens.White, 5, 5, 21, 21);
            string hex = string.Format("#{0:X2}{1:X2}{2:X2}", _color.R, _color.G, _color.B);
            g.DrawString(hex, _font, Drawing.Brushes.White, 32, 7);
            g.DrawRectangle(Drawing.Pens.Gray, 0, 0, TipW - 1, TipH - 1);
        }
    }

    // Practically invisible full-screen window that owns the mouse while picking
    internal sealed class LivePickerForm : Forms.Form
    {
        private readonly Forms.Timer _timer = new Forms.Timer();
        private readonly LiveScreenSampler _sampler = new LiveScreenSampler();
        private readonly PickerTipForm _tip = new PickerTipForm();
        private readonly Action<Color> _onHover;
        private Color _lastColor = Colors.Black;
        private bool _hasColor;

        public bool Picked;
        public Color PickedColor = Colors.White;

        public LivePickerForm(Action<Color> onHover)
        {
            _onHover = onHover;

            AutoScaleMode = Forms.AutoScaleMode.None;
            FormBorderStyle = Forms.FormBorderStyle.None;
            StartPosition = Forms.FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Drawing.Color.Black;
            Opacity = 0.005;
            Cursor = Forms.Cursors.Cross;
            Bounds = Forms.SystemInformation.VirtualScreen;

            _timer.Interval = 15;
            _timer.Tick += OnTick;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            NativeMethods.KeepTaskbarVisible(Handle);
            base.OnHandleCreated(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Stop();
                _timer.Dispose();
                _sampler.Dispose();
                _tip.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            _tip.Show();
            OnTick(this, EventArgs.Empty);
            _timer.Start();
        }

        protected override void OnFormClosing(Forms.FormClosingEventArgs e)
        {
            _timer.Stop();
            _tip.Hide();
            base.OnFormClosing(e);
        }

        private void OnTick(object sender, EventArgs e)
        {
            Drawing.Point p = MousePosition;
            Color c;
            if (_sampler.TryGet(p.X, p.Y, out c))
            {
                if (!_hasColor || c != _lastColor)
                {
                    _lastColor = c;
                    _hasColor = true;
                    if (_onHover != null) _onHover(c);
                }
            }
            if (_hasColor) _tip.UpdateTip(p, _lastColor);
        }

        private void PickHere()
        {
            Drawing.Point p = MousePosition;
            Color c;
            if (_sampler.TryGet(p.X, p.Y, out c))
            {
                PickedColor = c;
                Picked = true;
            }
            else if (_hasColor)
            {
                PickedColor = _lastColor;
                Picked = true;
            }
            Close();
        }

        private void Nudge(int dx, int dy)
        {
            Drawing.Point p = MousePosition;
            Forms.Cursor.Position = new Drawing.Point(p.X + dx, p.Y + dy);
            OnTick(this, EventArgs.Empty);
        }

        protected override void OnMouseDown(Forms.MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == Forms.MouseButtons.Left) PickHere();
            else if (e.Button == Forms.MouseButtons.Right) Close();
        }

        protected override void OnKeyDown(Forms.KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Forms.Keys.Escape) { Close(); e.Handled = true; }
            else if (e.KeyCode == Forms.Keys.Enter || e.KeyCode == Forms.Keys.Space) { PickHere(); e.Handled = true; }
            else if (e.KeyCode == Forms.Keys.Left) { Nudge(-1, 0); e.Handled = true; }
            else if (e.KeyCode == Forms.Keys.Right) { Nudge(1, 0); e.Handled = true; }
            else if (e.KeyCode == Forms.Keys.Up) { Nudge(0, -1); e.Handled = true; }
            else if (e.KeyCode == Forms.Keys.Down) { Nudge(0, 1); e.Handled = true; }
        }
    }

    internal static class ScreenColorPicker
    {
        // Runs the live picker. onHover is called with the colour under the pointer whenever it changes.
        public static bool TryPick(Action<Color> onHover, out Color color)
        {
            color = Colors.White;
            try
            {
                using (LivePickerForm form = new LivePickerForm(onHover))
                {
                    form.ShowDialog();
                    if (form.Picked)
                    {
                        color = form.PickedColor;
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }
    }

    // ==================== PICTURE ON A CATERPILLAR ====================

    // A picture and where it sits on the body. Positions and sizes are in the units the body is drawn in,
    // so the same placement works in the editor, in the preview and on the overlay.
    public class BodyPicture
    {
        public const double MinSize = 0.1;
        public const double MaxSize = 6.0;
        private const int MaxPixels = 1200;         // longest side kept in memory

        public readonly BitmapSource Image;
        public Point Center;
        public double Size = 1.0;                   // 1 = just big enough to cover the body when upright
        public double Angle;                        // degrees, -180 to 180

        private readonly double _coverW, _coverH;

        private BodyPicture(BitmapSource image)
        {
            Image = image;
            Rect body = MainWindow.BodyShape.Bounds;
            double k = Math.Max(body.Width / image.PixelWidth, body.Height / image.PixelHeight);
            _coverW = image.PixelWidth * k;
            _coverH = image.PixelHeight * k;
            Fill();
        }

        public double Width { get { return _coverW * Size; } }
        public double Height { get { return _coverH * Size; } }

        // Covers the whole body
        public void Fill()
        {
            Rect body = MainWindow.BodyShape.Bounds;
            Center = new Point(body.X + body.Width / 2, body.Y + body.Height / 2);
            Size = 1.0;
            Angle = 0;
        }

        // Shows the whole picture inside the body's bounds
        public void Fit()
        {
            Fill();
            Rect body = MainWindow.BodyShape.Bounds;
            SetSize(Math.Min(body.Width / _coverW, body.Height / _coverH));
        }

        public void SetSize(double size) { Size = Math.Max(MinSize, Math.Min(MaxSize, size)); }

        public void SetAngle(double degrees) { Angle = degrees - 360.0 * Math.Round(degrees / 360.0); }

        // The centre stays on the body, so the picture can't get lost
        public void MoveTo(double x, double y)
        {
            Rect body = MainWindow.BodyShape.Bounds;
            Center = new Point(Math.Max(body.Left, Math.Min(body.Right, x)), Math.Max(body.Top, Math.Min(body.Bottom, y)));
        }

        public void Draw(DrawingContext dc)
        {
            dc.PushTransform(new TranslateTransform(Center.X, Center.Y));
            dc.PushTransform(new RotateTransform(Angle));
            dc.DrawImage(Image, new Rect(-Width / 2, -Height / 2, Width, Height));
            dc.Pop();
            dc.Pop();
        }

        // Flattens the body colour and the picture into one small brush, so the overlay draws a body with
        // a picture just like a plain one.
        public Brush MakeBodyBrush(Color bodyColor)
        {
            const double density = 4.0;
            Rect area = MainWindow.BodyShape.Bounds;
            area.Inflate(2, 2);
            int w = (int)Math.Ceiling(area.Width * density);
            int h = (int)Math.Ceiling(area.Height * density);
            area.Width = w / density;
            area.Height = h / density;

            DrawingVisual visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (DrawingContext dc = visual.RenderOpen())
            {
                dc.PushTransform(new MatrixTransform(density, 0, 0, density, -area.X * density, -area.Y * density));
                dc.DrawRectangle(new SolidColorBrush(bodyColor), null, area);
                Draw(dc);
                dc.Pop();
            }
            RenderTargetBitmap bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            bmp.Freeze();

            ImageBrush brush = new ImageBrush(bmp);
            brush.ViewportUnits = BrushMappingMode.Absolute;
            brush.Viewport = area;
            brush.Stretch = Stretch.Fill;
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            brush.Freeze();
            return brush;
        }

        // Throws if the file can't be read as a picture
        public static BodyPicture Load(string path)
        {
            using (System.IO.FileStream file = System.IO.File.OpenRead(path))
            {
                BitmapFrame frame = BitmapFrame.Create(file, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                bool wide = frame.PixelWidth >= frame.PixelHeight;
                bool shrink = Math.Max(frame.PixelWidth, frame.PixelHeight) > MaxPixels;
                Matrix turn = ReadOrientation(frame);

                file.Position = 0;
                BitmapImage img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;     // so the file isn't kept open
                if (shrink && wide) img.DecodePixelWidth = MaxPixels;
                else if (shrink) img.DecodePixelHeight = MaxPixels;
                img.StreamSource = file;
                img.EndInit();
                img.Freeze();

                BitmapSource result = img;
                if (!turn.IsIdentity)
                {
                    result = new TransformedBitmap(img, new MatrixTransform(turn));
                    result.Freeze();
                }
                return new BodyPicture(result);
            }
        }

        // Phone photos are often stored sideways, with a note saying which way up they go
        private static Matrix ReadOrientation(BitmapFrame frame)
        {
            int o = 1;
            try
            {
                BitmapMetadata meta = frame.Metadata as BitmapMetadata;
                object v = meta != null ? meta.GetQuery("System.Photo.Orientation") : null;
                if (v != null) o = Convert.ToInt32(v, CultureInfo.InvariantCulture);
            }
            catch (Exception) { }                   // many formats have no such note

            switch (o)
            {
                case 2: return new Matrix(-1, 0, 0, 1, 0, 0);
                case 3: return new Matrix(-1, 0, 0, -1, 0, 0);
                case 4: return new Matrix(1, 0, 0, -1, 0, 0);
                case 5: return new Matrix(0, 1, 1, 0, 0, 0);
                case 6: return new Matrix(0, 1, -1, 0, 0, 0);
                case 7: return new Matrix(0, -1, -1, 0, 0, 0);
                case 8: return new Matrix(0, -1, 1, 0, 0, 0);
                default: return Matrix.Identity;
            }
        }
    }

    // The caterpillar drawn large with the picture on it. Drag the picture to move it, a corner to resize
    // it, or the round handle to rotate it. What falls outside the outline shows faintly.
    public class PictureEditor : FrameworkElement
    {
        private const double Zoom = 3.4;
        private const double HandleGap = 24;        // from the picture's top edge to the rotate handle
        private const double EdgeInset = 9;         // handles of a big picture stay this far inside the editor

        private enum Grip { None, Move, Resize, Rotate }

        public BodyPicture Picture;
        public Color BodyColor;
        public Color BorderColor;
        public event EventHandler PictureChanged;

        private static readonly Pen LinePen = MakeLinePen(Color.FromRgb(124, 84, 168));
        private Grip _grip = Grip.None;
        private Point _grabAt;
        private Point _startCenter;
        private double _startSize, _startAngle;

        public PictureEditor()
        {
            Width = 340;
            Height = 270;
            ClipToBounds = true;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        }

        private static Pen MakeLinePen(Color c)
        {
            Pen p = new Pen(new SolidColorBrush(c), 1.3);
            p.Freeze();
            return p;
        }

        private Point Origin
        {
            get
            {
                Rect b = MainWindow.BodyShape.Bounds;
                return new Point(Width / 2 - (b.X + b.Width / 2) * Zoom, Height / 2 - (b.Y + b.Height / 2) * Zoom);
            }
        }

        private Point ToScreen(Point body)
        {
            Point o = Origin;
            return new Point(o.X + body.X * Zoom, o.Y + body.Y * Zoom);
        }

        // A point given from the picture's centre, in editor pixels along the picture's own axes
        private Point OnPicture(double x, double y)
        {
            Matrix m = Matrix.Identity;
            m.Rotate(Picture.Angle);
            return ToScreen(Picture.Center) + m.Transform(new Vector(x, y));
        }

        private Point KeepInside(Point p)
        {
            return new Point(Math.Max(EdgeInset, Math.Min(Width - EdgeInset, p.X)), Math.Max(EdgeInset, Math.Min(Height - EdgeInset, p.Y)));
        }

        private Point[] Corners()
        {
            double hw = Picture.Width * Zoom / 2, hh = Picture.Height * Zoom / 2;
            return new Point[] { OnPicture(-hw, -hh), OnPicture(hw, -hh), OnPicture(hw, hh), OnPicture(-hw, hh) };
        }

        private Point RotateHandle() { return KeepInside(OnPicture(0, -Picture.Height * Zoom / 2 - HandleGap)); }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromRgb(252, 246, 252)),
                new Pen(new SolidColorBrush(Color.FromRgb(228, 206, 228)), 1.5),
                new Rect(0, 0, Width, Height), 12, 12);

            Point o = Origin;
            dc.PushTransform(new MatrixTransform(Zoom, 0, 0, Zoom, o.X, o.Y));
            if (Picture != null)
            {
                dc.PushOpacity(0.25);
                Picture.Draw(dc);
                dc.Pop();
            }
            MiniCaterpillarPreview.DrawCaterpillar(dc, BodyColor, BorderColor, Picture);
            dc.Pop();
            if (Picture == null) return;

            Point[] c = Corners();
            for (int i = 0; i < 4; i++) dc.DrawLine(LinePen, c[i], c[(i + 1) % 4]);
            Point r = RotateHandle();
            dc.DrawLine(LinePen, OnPicture(0, -Picture.Height * Zoom / 2), r);
            for (int i = 0; i < 4; i++)
            {
                Point p = KeepInside(c[i]);
                dc.DrawRectangle(Brushes.White, LinePen, new Rect(p.X - 5, p.Y - 5, 10, 10));
            }
            dc.DrawEllipse(LinePen.Brush, new Pen(Brushes.White, 1.5), r, 7, 7);
        }

        private Grip GripAt(Point p)
        {
            if (Picture == null) return Grip.None;
            if ((p - RotateHandle()).Length <= 12) return Grip.Rotate;
            Point[] c = Corners();
            for (int i = 0; i < 4; i++)
            {
                if ((p - KeepInside(c[i])).Length <= 11) return Grip.Resize;
            }
            return Grip.Move;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Point p = e.GetPosition(this);
            Grip grip = GripAt(p);
            if (grip == Grip.None || !CaptureMouse()) return;
            _grip = grip;
            _grabAt = p;
            _startCenter = Picture.Center;
            _startSize = Picture.Size;
            _startAngle = Picture.Angle;
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p = e.GetPosition(this);
            if (_grip == Grip.None)
            {
                Grip over = GripAt(p);
                Cursor = over == Grip.Rotate ? Cursors.Hand : (over == Grip.Resize ? Cursors.SizeNWSE : (over == Grip.Move ? Cursors.SizeAll : null));
                return;
            }

            Vector from = _grabAt - ToScreen(_startCenter);
            Vector to = p - ToScreen(_startCenter);
            if (_grip == Grip.Move)
            {
                Picture.MoveTo(_startCenter.X + (p.X - _grabAt.X) / Zoom, _startCenter.Y + (p.Y - _grabAt.Y) / Zoom);
            }
            else if (_grip == Grip.Resize)
            {
                Picture.SetSize(_startSize * to.Length / Math.Max(1.0, from.Length));
            }
            else if (to.Length > 1)
            {
                double angle = _startAngle + Vector.AngleBetween(from, to);
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) angle = 15.0 * Math.Round(angle / 15.0);
                Picture.SetAngle(angle);
            }
            RaiseChanged();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            ReleaseMouseCapture();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            _grip = Grip.None;
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            if (Picture == null || _grip != Grip.None) return;
            Picture.SetSize(Picture.Size * Math.Pow(1.1, e.Delta / 120.0));
            RaiseChanged();
            e.Handled = true;
        }

        private void RaiseChanged()
        {
            InvalidateVisual();
            if (PictureChanged != null) PictureChanged(this, EventArgs.Empty);
        }
    }

    // ==================== LIVE MINI CATERPILLAR PREVIEW ====================

    public class MiniCaterpillarPreview : FrameworkElement
    {
        public Color BodyColor = Color.FromRgb(165, 228, 250);
        public Color BorderColor = MonsterPreset.ComputeDarkerBorder(Color.FromRgb(165, 228, 250));
        public TraitFlags PreviewTraits = TraitFlags.None;
        public BodyPicture Picture;

        public MiniCaterpillarPreview()
        {
            Width = 140;
            Height = 98;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(
                new SolidColorBrush(Color.FromRgb(252, 246, 252)),
                new Pen(new SolidColorBrush(Color.FromRgb(228, 206, 228)), 1.5),
                new Rect(0, 0, Width, Height), 12, 12);

            double scale = ((PreviewTraits & TraitFlags.Child) != 0) ? 0.80 : 1.12;

            dc.PushTransform(new TranslateTransform(Width * 0.52, Height - 14));
            dc.PushTransform(new ScaleTransform(scale, scale));

            DrawCaterpillar(dc, BodyColor, BorderColor, Picture);

            if ((PreviewTraits & TraitFlags.Sparkly) != 0)
            {
                Pen gold = new Pen(new SolidColorBrush(Color.FromRgb(235, 195, 70)), 1.0);
                DrawPreviewStar(dc, 22, -38, 7.0, Brushes.White, gold);
                DrawPreviewStar(dc, -4, -46, 5.2, new SolidColorBrush(Color.FromRgb(255, 245, 170)), gold);
                DrawPreviewStar(dc, 38, -27, 4.8, Brushes.White, MakeBorderPen(BorderColor));
                DrawPreviewStar(dc, -24, -54, 4.0, new SolidColorBrush(BodyColor), gold);
            }

            dc.Pop();
            dc.Pop();
        }

        private static Pen MakeBorderPen(Color color)
        {
            Pen pen = new Pen(new SolidColorBrush(color), 2.6);
            pen.LineJoin = PenLineJoin.Round;
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;
            return pen;
        }

        // One happy caterpillar standing at the origin, in the same units as BodyShape
        public static void DrawCaterpillar(DrawingContext dc, Color bodyColor, Color borderColor, BodyPicture picture)
        {
            dc.DrawGeometry(new SolidColorBrush(bodyColor), null, MainWindow.BodyShape);
            if (picture != null)
            {
                dc.PushClip(MainWindow.BodyShape);
                picture.Draw(dc);
                dc.Pop();
            }
            dc.DrawGeometry(null, MakeBorderPen(borderColor), MainWindow.BodyShape);

            Pen legPen = new Pen(new SolidColorBrush(Color.FromRgb(86, 76, 86)), 2.2);
            legPen.StartLineCap = PenLineCap.Round;
            legPen.EndLineCap = PenLineCap.Round;
            StreamGeometry legs = new StreamGeometry();
            using (StreamGeometryContext ctx = legs.Open())
            {
                for (int i = 0; i < 11; i++)
                {
                    double lx = 5.15 * i - 22.5;
                    double ty = 0.36 * i - 9.2;
                    double r = lx + ((i % 2 == 0) ? 1.2 : -1.2);
                    double l = -1.2;
                    ctx.BeginFigure(new Point(lx, ty), false, false);
                    ctx.LineTo(new Point(r, l), true, false);
                    ctx.BezierTo(new Point(r - 4.2, l + 0.4), new Point(r - 4.2, l - 3.4), new Point(r - 0.1, l - 2.2), true, false);
                }
            }
            dc.DrawGeometry(null, legPen, legs);

            Pen blk = new Pen(Brushes.Black, 1.9);
            blk.StartLineCap = PenLineCap.Round;
            blk.EndLineCap = PenLineCap.Round;
            StreamGeometry ant = new StreamGeometry();
            using (StreamGeometryContext ctx = ant.Open())
            {
                ctx.BeginFigure(new Point(-32.5, -39.5), false, false);
                ctx.QuadraticBezierTo(new Point(-34, -47), new Point(-26.5, -49.5), true, false);
                ctx.BeginFigure(new Point(-37.5, -31), false, false);
                ctx.QuadraticBezierTo(new Point(-43.5, -35.5), new Point(-46, -28), true, false);
            }
            dc.DrawGeometry(null, blk, ant);
            dc.DrawEllipse(Brushes.Black, null, new Point(-26.5, -49.5), 1.8, 1.8);
            dc.DrawEllipse(Brushes.Black, null, new Point(-46, -28), 1.8, 1.8);

            dc.DrawEllipse(Brushes.White, null, new Point(-33.4, -28.1), 2.4, 2.4);
            dc.DrawEllipse(Brushes.White, null, new Point(-26.0, -32.3), 4.5, 4.5);
            dc.DrawEllipse(Brushes.Black, null, new Point(-32.9, -27.9), 0.95, 0.95);
            dc.DrawEllipse(Brushes.Black, null, new Point(-26.0, -32.2), 1.35, 1.35);

            StreamGeometry smile = new StreamGeometry();
            using (StreamGeometryContext ctx = smile.Open())
            {
                ctx.BeginFigure(new Point(-34.2, -24.2), false, false);
                ctx.QuadraticBezierTo(new Point(-28.8, -20.5), new Point(-24, -27.2), true, false);
            }
            dc.DrawGeometry(null, blk, smile);
        }

        private static void DrawPreviewStar(DrawingContext dc, double cx, double cy, double r, Brush fill, Pen stroke)
        {
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(65, 255, 248, 190)), null, new Point(cx, cy), r * 1.15, r * 1.15);
            double inner = r * 0.28;
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(new Point(cx, cy - r), true, true);
                ctx.LineTo(new Point(cx + inner, cy - inner), true, false);
                ctx.LineTo(new Point(cx + r, cy), true, false);
                ctx.LineTo(new Point(cx + inner, cy + inner), true, false);
                ctx.LineTo(new Point(cx, cy + r), true, false);
                ctx.LineTo(new Point(cx - inner, cy + inner), true, false);
                ctx.LineTo(new Point(cx - r, cy), true, false);
                ctx.LineTo(new Point(cx - inner, cy - inner), true, false);
            }
            dc.DrawGeometry(fill, stroke, g);
        }
    }

    // ==================== CUSTOM CATERPILLAR CONFIGURATOR ====================

    public class CustomCaterpillarDialog : Window
    {
        public MonsterPreset ResultPreset { get; private set; }

        private ColorWheelControl _wheel;
        private Slider _brightSlider;
        private MiniCaterpillarPreview _preview;
        private TextBlock _hexLabel;
        private TextBox _nameBox;
        private readonly List<CheckBox> _traitChecks = new List<CheckBox>();
        private readonly int _customNumber;

        private const double SettingsWidth = 415;
        private Button _pictureBtn, _chooseBtn;
        private StackPanel _picturePanel, _placing;
        private PictureEditor _editor;
        private Slider _sizeSlider, _angleSlider;
        private TextBlock _sizeLabel, _angleLabel;
        private bool _syncingPicture;

        private class TraitOption
        {
            public TraitFlags Flag;
            public string Label;
            public string Tip;
            public TraitOption(TraitFlags f, string l, string t) { Flag = f; Label = l; Tip = t; }
        }

        private static readonly TraitOption[] Options = new TraitOption[]
        {
            new TraitOption(TraitFlags.Fearless,    "Fearless",     "Never worried near ledges, takes bolder jumps"),
            new TraitOption(TraitFlags.Slow,        "Slow",         "Chill walking and slow-motion jumps"),
            new TraitOption(TraitFlags.Sleepy,      "Sleepy",       "Curls up for naps with floating Zzz"),
            new TraitOption(TraitFlags.FleesMouse,  "Mouse-shy",    "Bolts away from your mouse at full speed"),
            new TraitOption(TraitFlags.Zoomy,       "Zoomy",        "Fast runner and energetic jumper"),
            new TraitOption(TraitFlags.CursorBuddy, "Cursor buddy", "Follows and hangs out near your mouse"),
            new TraitOption(TraitFlags.Foodie,      "Foodie",       "Sprints to snacks and eats fast"),
            new TraitOption(TraitFlags.Climber,     "Climber",      "Prefers high toolbars and window tops"),
            new TraitOption(TraitFlags.CloudHopper, "Floaty",       "Low-gravity jumps and soft landings"),
            new TraitOption(TraitFlags.Clumsy,      "Clumsy",       "Trips off edges and tumbles more often"),
            new TraitOption(TraitFlags.Social,      "Friendly",     "Likes hanging out near other caterpillars"),
            new TraitOption(TraitFlags.Child,       "Child",        "Smaller child caterpillar with quicker steps"),
            new TraitOption(TraitFlags.Bouncy,      "Bouncy",       "Does extra little hops when landing"),
            new TraitOption(TraitFlags.Crybaby,     "Dramatic",     "Cries easily from small drops with extra tears"),
            new TraitOption(TraitFlags.Sparkly,     "Sparkly",      "Shimmers with glowing star sparkles")
        };

        public CustomCaterpillarDialog(int customNumber)
        {
            _customNumber = customNumber;
            Title = "Configure Your Own Caterpillar";
            Width = SettingsWidth;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fffaff"));
            FontFamily = new FontFamily("Segoe UI");

            StackPanel root = new StackPanel();
            root.Margin = new Thickness(16);

            TextBlock hdr = new TextBlock();
            hdr.Text = "Configure Your Own Caterpillar";
            hdr.FontSize = 15.5;
            hdr.FontWeight = FontWeights.Bold;
            hdr.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3d2b3d"));
            hdr.Margin = new Thickness(0, 0, 0, 10);
            root.Children.Add(hdr);

            Grid nameRow = new Grid();
            nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            nameRow.Margin = new Thickness(0, 0, 0, 12);

            TextBlock nameLbl = new TextBlock();
            nameLbl.Text = "Name:";
            nameLbl.FontWeight = FontWeights.SemiBold;
            nameLbl.VerticalAlignment = VerticalAlignment.Center;
            nameLbl.Margin = new Thickness(0, 0, 8, 0);
            nameLbl.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4d384d"));
            Grid.SetColumn(nameLbl, 0);
            nameRow.Children.Add(nameLbl);

            _nameBox = new TextBox();
            _nameBox.Text = "Buddy " + customNumber;
            _nameBox.MaxLength = 24;
            _nameBox.FontSize = 13;
            _nameBox.Padding = new Thickness(6, 3, 6, 3);
            Grid.SetColumn(_nameBox, 1);
            nameRow.Children.Add(_nameBox);
            root.Children.Add(nameRow);

            Grid colorSection = new Grid();
            colorSection.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            colorSection.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            colorSection.Margin = new Thickness(0, 0, 0, 12);

            StackPanel wheelCol = new StackPanel();
            wheelCol.HorizontalAlignment = HorizontalAlignment.Center;

            _wheel = new ColorWheelControl();
            _wheel.ColorChanged += delegate(object s, EventArgs e) { RefreshPreview(); };
            wheelCol.Children.Add(_wheel);

            Grid brightRow = new Grid();
            brightRow.Width = 152;
            brightRow.Margin = new Thickness(0, 6, 0, 0);
            brightRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            brightRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock brLbl = new TextBlock();
            brLbl.Text = "Light";
            brLbl.FontSize = 11;
            brLbl.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#5c425b"));
            brLbl.VerticalAlignment = VerticalAlignment.Center;
            brLbl.Margin = new Thickness(0, 0, 6, 0);
            Grid.SetColumn(brLbl, 0);
            brightRow.Children.Add(brLbl);

            _brightSlider = new Slider();
            _brightSlider.Minimum = 0.25;
            _brightSlider.Maximum = 1.0;
            _brightSlider.Value = 0.98;
            _brightSlider.VerticalAlignment = VerticalAlignment.Center;
            _brightSlider.ValueChanged += delegate(object s, RoutedPropertyChangedEventArgs<double> e)
            {
                _wheel.Brightness = _brightSlider.Value;
            };
            Grid.SetColumn(_brightSlider, 1);
            brightRow.Children.Add(_brightSlider);
            wheelCol.Children.Add(brightRow);

            Button pickBtn = new Button();
            pickBtn.Content = "Pick from screen";
            pickBtn.ToolTip = "Move over anything on your screen to preview its colour live, click to use it (Esc or right-click cancels)";
            pickBtn.Width = 152;
            pickBtn.Margin = new Thickness(0, 8, 0, 0);
            pickBtn.Padding = new Thickness(8, 3, 8, 3);
            pickBtn.FontSize = 11;
            pickBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#efe4ff"));
            pickBtn.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#c4aae8"));
            pickBtn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3d2b3d"));
            pickBtn.Click += OnPickFromScreen;
            wheelCol.Children.Add(pickBtn);

            Grid.SetColumn(wheelCol, 0);
            colorSection.Children.Add(wheelCol);

            StackPanel prevCol = new StackPanel();
            prevCol.VerticalAlignment = VerticalAlignment.Center;
            prevCol.HorizontalAlignment = HorizontalAlignment.Center;

            TextBlock prevLbl = new TextBlock();
            prevLbl.Text = "Preview";
            prevLbl.FontSize = 11.5;
            prevLbl.FontWeight = FontWeights.SemiBold;
            prevLbl.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#5c425b"));
            prevLbl.HorizontalAlignment = HorizontalAlignment.Center;
            prevLbl.Margin = new Thickness(0, 0, 0, 5);
            prevCol.Children.Add(prevLbl);

            _preview = new MiniCaterpillarPreview();
            prevCol.Children.Add(_preview);

            _hexLabel = new TextBlock();
            _hexLabel.FontSize = 11.5;
            _hexLabel.FontFamily = new FontFamily("Consolas");
            _hexLabel.HorizontalAlignment = HorizontalAlignment.Center;
            _hexLabel.Margin = new Thickness(0, 5, 0, 0);
            _hexLabel.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#5c425b"));
            prevCol.Children.Add(_hexLabel);

            TextBlock autoNote = new TextBlock();
            autoNote.Text = "Edge darkens automatically";
            autoNote.FontSize = 10;
            autoNote.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8a6e89"));
            autoNote.HorizontalAlignment = HorizontalAlignment.Center;
            prevCol.Children.Add(autoNote);

            _pictureBtn = MakePictureButton("", "Put a picture from your computer on the body", delegate(object s, RoutedEventArgs e)
            {
                ShowPicturePanel(_picturePanel.Visibility != Visibility.Visible);
            });
            _pictureBtn.Width = 140;
            _pictureBtn.Margin = new Thickness(0, 10, 0, 0);
            prevCol.Children.Add(_pictureBtn);

            Grid.SetColumn(prevCol, 1);
            colorSection.Children.Add(prevCol);
            root.Children.Add(colorSection);

            TextBlock trLbl = new TextBlock();
            trLbl.Text = "Characteristics (hover any for info):";
            trLbl.FontWeight = FontWeights.SemiBold;
            trLbl.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4d384d"));
            trLbl.Margin = new Thickness(0, 0, 0, 6);
            root.Children.Add(trLbl);

            UniformGrid grid = new UniformGrid();
            grid.Columns = 2;

            for (int i = 0; i < Options.Length; i++)
            {
                TraitOption opt = Options[i];
                CheckBox cb = new CheckBox();
                cb.Content = opt.Label;
                cb.ToolTip = opt.Tip;
                cb.Tag = opt;
                cb.Margin = new Thickness(2, 3, 6, 3);
                cb.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3d2b3d"));
                cb.Checked += delegate(object s, RoutedEventArgs e) { RefreshPreview(); };
                cb.Unchecked += delegate(object s, RoutedEventArgs e) { RefreshPreview(); };
                _traitChecks.Add(cb);
                grid.Children.Add(cb);
            }
            root.Children.Add(grid);

            StackPanel btnRow = new StackPanel();
            btnRow.Orientation = Orientation.Horizontal;
            btnRow.HorizontalAlignment = HorizontalAlignment.Right;
            btnRow.Margin = new Thickness(0, 14, 0, 0);

            Button cancelBtn = new Button();
            cancelBtn.Content = "Cancel";
            cancelBtn.Padding = new Thickness(14, 6, 14, 6);
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                DialogResult = false;
                Close();
            };
            btnRow.Children.Add(cancelBtn);

            Button spawnBtn = new Button();
            spawnBtn.Content = "Spawn Caterpillar";
            spawnBtn.FontWeight = FontWeights.Bold;
            spawnBtn.Padding = new Thickness(14, 6, 14, 6);
            spawnBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fdd3fb"));
            spawnBtn.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#ddb4dc"));
            spawnBtn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3d2b3d"));
            spawnBtn.Click += OnSpawnClick;
            btnRow.Children.Add(spawnBtn);

            root.Children.Add(btnRow);

            root.Width = SettingsWidth - 48;
            _picturePanel = BuildPicturePanel();
            StackPanel columns = new StackPanel();
            columns.Orientation = Orientation.Horizontal;
            columns.Children.Add(root);
            columns.Children.Add(_picturePanel);
            Content = columns;

            RefreshPreview();
        }

        // The picture column, to the right of the other settings. The Picture button opens and closes it.
        private StackPanel BuildPicturePanel()
        {
            StackPanel col = new StackPanel();
            col.Width = 340;
            col.Margin = new Thickness(0, 16, 16, 16);
            col.Visibility = Visibility.Collapsed;
            _pictureBtn.Content = "Picture \u25BA";

            TextBlock hdr = new TextBlock();
            hdr.Text = "Picture";
            hdr.FontSize = 15.5;
            hdr.FontWeight = FontWeights.Bold;
            hdr.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3d2b3d"));
            hdr.Margin = new Thickness(0, 0, 0, 10);
            col.Children.Add(hdr);

            _chooseBtn = MakePictureButton("Choose a picture...", null, OnChoosePicture);
            _chooseBtn.Margin = new Thickness(0, 0, 0, 8);
            col.Children.Add(_chooseBtn);

            _editor = new PictureEditor();
            _editor.PictureChanged += delegate(object s, EventArgs e) { OnPicturePlaced(); };
            col.Children.Add(_editor);

            // these only work once there is a picture
            _placing = new StackPanel();
            _placing.IsEnabled = false;
            _placing.Opacity = 0.45;
            col.Children.Add(_placing);

            _sizeSlider = AddPictureSlider(_placing, "Size", Math.Log(BodyPicture.MinSize), Math.Log(BodyPicture.MaxSize), out _sizeLabel);
            _sizeSlider.SmallChange = 0.02;
            _sizeSlider.LargeChange = 0.2;
            _sizeSlider.ValueChanged += delegate(object s, RoutedPropertyChangedEventArgs<double> e)
            {
                if (_syncingPicture || _editor.Picture == null) return;
                _editor.Picture.SetSize(Math.Exp(_sizeSlider.Value));
                OnPicturePlaced();
            };

            _angleSlider = AddPictureSlider(_placing, "Rotate", -180, 180, out _angleLabel);
            _angleSlider.SmallChange = 1;
            _angleSlider.LargeChange = 15;
            _angleSlider.ValueChanged += delegate(object s, RoutedPropertyChangedEventArgs<double> e)
            {
                if (_syncingPicture || _editor.Picture == null) return;
                _editor.Picture.SetAngle(_angleSlider.Value);
                OnPicturePlaced();
            };

            UniformGrid buttons = new UniformGrid();
            buttons.Columns = 3;
            buttons.Margin = new Thickness(-3, 10, -3, 0);
            buttons.Children.Add(MakePictureButton("Fill body", "Cover the whole body", delegate(object s, RoutedEventArgs e)
            {
                _editor.Picture.Fill();
                OnPicturePlaced();
            }));
            buttons.Children.Add(MakePictureButton("Show all", "Fit the whole picture on the body", delegate(object s, RoutedEventArgs e)
            {
                _editor.Picture.Fit();
                OnPicturePlaced();
            }));
            buttons.Children.Add(MakePictureButton("Remove", "Go back to a plain colour", delegate(object s, RoutedEventArgs e) { SetPicture(null); }));
            _placing.Children.Add(buttons);

            TextBlock note = new TextBlock();
            note.Text = "Drag the picture to move it, a corner to resize it, or the round handle to rotate it (hold Shift for 15\u00B0 steps). The colour you chose shows wherever the picture doesn't reach.";
            note.TextWrapping = TextWrapping.Wrap;
            note.FontSize = 11;
            note.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8a6e89"));
            note.Margin = new Thickness(0, 10, 0, 0);
            col.Children.Add(note);
            return col;
        }

        private static Slider AddPictureSlider(StackPanel col, string label, double min, double max, out TextBlock value)
        {
            Brush ink = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#5c425b"));
            DockPanel row = new DockPanel();
            row.Margin = new Thickness(0, 8, 0, 0);

            TextBlock name = new TextBlock();
            name.Text = label;
            name.Width = 44;
            name.FontSize = 11;
            name.Foreground = ink;
            name.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(name);

            value = new TextBlock();
            value.Width = 40;
            value.FontSize = 11;
            value.Foreground = ink;
            value.TextAlignment = TextAlignment.Right;
            value.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);

            Slider slider = new Slider();
            slider.Minimum = min;
            slider.Maximum = max;
            slider.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(slider);
            col.Children.Add(row);
            return slider;
        }

        private static Button MakePictureButton(string text, string tip, RoutedEventHandler onClick)
        {
            Button b = new Button();
            b.Content = text;
            b.ToolTip = tip;
            b.FontSize = 11;
            b.Padding = new Thickness(6, 3, 6, 3);
            b.Margin = new Thickness(3, 0, 3, 0);
            b.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#efe4ff"));
            b.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#c4aae8"));
            b.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3d2b3d"));
            b.Click += onClick;
            return b;
        }

        private void OnChoosePicture(object sender, RoutedEventArgs e)
        {
            Microsoft.Win32.OpenFileDialog open = new Microsoft.Win32.OpenFileDialog();
            open.Title = "Choose a picture for your caterpillar";
            open.Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|All files|*.*";
            if (open.ShowDialog(this) != true) return;

            BodyPicture picture;
            try
            {
                picture = BodyPicture.Load(open.FileName);
            }
            catch (Exception)
            {
                MessageBox.Show(this, "That file couldn't be opened as a picture. Try a PNG or JPEG.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            SetPicture(picture);
        }

        private void SetPicture(BodyPicture picture)
        {
            _editor.Picture = picture;
            _placing.IsEnabled = picture != null;
            _placing.Opacity = picture != null ? 1.0 : 0.45;
            _chooseBtn.Content = picture != null ? "Choose another picture..." : "Choose a picture...";
            if (picture != null) OnPicturePlaced();
            else RefreshPreview();
        }

        // Closing the column keeps the picture
        private void ShowPicturePanel(bool show)
        {
            _picturePanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _pictureBtn.Content = show ? "Picture \u25C4" : "Picture \u25BA";
            // grow and shrink around the middle, so the window stays centred
            double extra = _picturePanel.Width + _picturePanel.Margin.Right;
            Width = SettingsWidth + (show ? extra : 0);
            Left += show ? -extra / 2 : extra / 2;
        }

        // Shows the picture's size and angle on the sliders, then redraws
        private void OnPicturePlaced()
        {
            BodyPicture p = _editor.Picture;
            if (p == null) return;
            _syncingPicture = true;
            _sizeSlider.Value = Math.Log(p.Size);
            _angleSlider.Value = p.Angle;
            _syncingPicture = false;
            _sizeLabel.Text = Math.Round(p.Size * 100) + "%";
            _angleLabel.Text = Math.Round(p.Angle) + "\u00B0";
            RefreshPreview();
        }

        // Live screen picker: the colour under the pointer shows on the wheel and the preview as you move
        // around, a click keeps it, Esc or a right-click puts everything back.
        private void OnPickFromScreen(object sender, RoutedEventArgs e)
        {
            double[] saved = _wheel.SaveState();
            Color picked;
            bool ok = ScreenColorPicker.TryPick(delegate(Color live) { ShowPickedColor(live); }, out picked);
            if (ok)
            {
                ShowPickedColor(picked);
            }
            else
            {
                _wheel.RestoreState(saved);
                SyncBrightnessSlider();
            }
            Activate();
        }

        private void ShowPickedColor(Color c)
        {
            _wheel.SetColor(c);
            SyncBrightnessSlider();
        }

        private void SyncBrightnessSlider()
        {
            double v = _wheel.Brightness;
            if (v < _brightSlider.Minimum) v = _brightSlider.Minimum;
            if (v > _brightSlider.Maximum) v = _brightSlider.Maximum;
            if (Math.Abs(_brightSlider.Value - v) > 0.0005) _brightSlider.Value = v;
        }

        private TraitFlags CollectSelectedTraits(out string desc)
        {
            TraitFlags flags = TraitFlags.None;
            List<string> labels = new List<string>();
            for (int i = 0; i < _traitChecks.Count; i++)
            {
                if (_traitChecks[i].IsChecked == true)
                {
                    TraitOption opt = (TraitOption)_traitChecks[i].Tag;
                    flags |= opt.Flag;
                    labels.Add(opt.Label);
                }
            }
            desc = labels.Count > 0 ? string.Join(", ", labels.ToArray()) : "Classic explorer";
            return flags;
        }

        private void RefreshPreview()
        {
            if (_wheel == null || _preview == null) return;
            Color body = _wheel.SelectedColor;
            Color border = MonsterPreset.ComputeDarkerBorder(body);
            string dummy;
            _preview.BodyColor = body;
            _preview.BorderColor = border;
            _preview.PreviewTraits = CollectSelectedTraits(out dummy);
            _preview.Picture = _editor.Picture;
            _preview.InvalidateVisual();
            _editor.BodyColor = body;
            _editor.BorderColor = border;
            _editor.InvalidateVisual();
            _hexLabel.Text = string.Format("#{0:X2}{1:X2}{2:X2}", body.R, body.G, body.B);
        }

        private void OnSpawnClick(object sender, RoutedEventArgs e)
        {
            string name = (_nameBox.Text ?? "").Trim();
            if (name.Length == 0) name = "Buddy " + _customNumber;

            Color body = _wheel.SelectedColor;
            Color border = MonsterPreset.ComputeDarkerBorder(body);
            string desc;
            TraitFlags flags = CollectSelectedTraits(out desc);

            ResultPreset = new MonsterPreset("custom_" + _customNumber, flags, name, desc, body, border, false, true);
            if (_editor.Picture != null) ResultPreset.PictureBrush = _editor.Picture.MakeBodyBrush(body);
            DialogResult = true;
            Close();
        }
    }

    // ==================== MAIN OVERLAY WINDOW ====================

    public class MainWindow : Window
    {
        private readonly MonsterPreset[] _presets = new MonsterPreset[]
        {
            new MonsterPreset("p0", TraitFlags.None,                                             "Pink",   "Classic — slows down & worries near edges",    Hex("#fdd3fb"), Hex("#ddb4dc"), true,  false),
            new MonsterPreset("p1", TraitFlags.Fearless,                                         "Yellow", "Fearless — bold jumps, calm at edges",         Hex("#fef0a0"), Hex("#dfc264"), true,  false),
            new MonsterPreset("p2", TraitFlags.Slow | TraitFlags.Sleepy | TraitFlags.FleesMouse, "Green",  "Slow & sleepy (naps), bolts from mouse",       Hex("#bdf2b5"), Hex("#8ac882"), true,  false),
            new MonsterPreset("p3", TraitFlags.Zoomy,                                            "Blue",   "Zoomy — walks & hops fast, rarely pauses",     Hex("#bce4ff"), Hex("#86b8dc"), false, false),
            new MonsterPreset("p4", TraitFlags.CursorBuddy,                                      "Purple", "Loves you — follows & stays near your mouse",  Hex("#dfc2ff"), Hex("#b08ad9"), false, false),
            new MonsterPreset("p5", TraitFlags.Foodie,                                           "Orange", "Foodie — sprints to snacks & eats fast",       Hex("#ffd2a6"), Hex("#de9e62"), false, false),
            new MonsterPreset("p6", TraitFlags.Climber,                                          "Red",    "Climber — loves high toolbars & window tops",  Hex("#ffb5be"), Hex("#dc7a87"), false, false),
            new MonsterPreset("p7", TraitFlags.CloudHopper | TraitFlags.Fearless,                "White",  "Floaty — low-gravity jumps & soft landings",   Hex("#f2f5fc"), Hex("#bcc6dc"), false, false)
        };

        private readonly Dictionary<string, Monster> _activeByKey = new Dictionary<string, Monster>();
        private readonly Dictionary<string, Button> _swatchButtons = new Dictionary<string, Button>();
        private readonly List<Monster> _monsterList = new List<Monster>();
        private int _customCounter = 0;

        private readonly PlatformScanner _scanner = new PlatformScanner();
        private List<Platform> _platforms = new List<Platform>();
        private readonly Random _rng = new Random();

        private FoodItem _apple;
        private readonly List<FoodItem> _subs = new List<FoodItem>();
        private double _appleTimer = 360;

        private readonly List<Rect> _ownArt = new List<Rect>();
        private DrinkScene _drink;
        private int _drinksWaiting;

        private readonly List<Particle> _particles = new List<Particle>();

        private OverlayCanvas _canvas;
        private Border _hudPanel;
        private StackPanel _hudExtras;
        private WrapPanel _customRow;
        private Button _toggleBtn;
        private TextBlock _traitLabel;

        // Taskbar tray widget
        private Forms.NotifyIcon _trayIcon;
        private IntPtr _trayIconHandle = IntPtr.Zero;
        private Forms.ToolStripMenuItem _trayToggleItem;

        private IntPtr _overlayHwnd = IntPtr.Zero;
        private bool _enabled = true;
        private bool _menuVisible = false;
        private bool _dialogOpen = false;
        private double _originX;
        private double _originY;
        private double _screenW;
        private double _screenH;
        private double _scaleX = 1.0;
        private double _scaleY = 1.0;

        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _lastMs;
        private double _lastTopmostMs;
        private double _tickCount;
        private TimeSpan _lastRenderingTime = TimeSpan.MinValue;

        private double _mouseX = -9999;
        private double _mouseY = -9999;
        private bool _mouseActive;
        private Monster _dragMonster;
        private double _dragOx, _dragOy, _dragVx, _dragVy, _dragLx, _dragLy, _dragLastMs;
        private FoodItem _dragSub;
        private double _dragSubOx, _dragSubOy;

        private bool _draggingHud;
        private Point _hudDragStart;
        private double _hudStartRight, _hudStartBottom;
        private double _hudRight = 14;
        private double _hudBottom = 58;

        private readonly Pen _legPen;
        private readonly Pen _blackPen2;
        private readonly Pen _blackPen19;
        private readonly Pen _eatAntPen;
        private readonly SolidColorBrush _eatAntBrush;
        private readonly SolidColorBrush _tearBrush;
        private readonly SolidColorBrush _mouthDark;
        private readonly SolidColorBrush _tongueBrush;
        private readonly Pen _tongueLinePen;
        private readonly Pen _sleepMouthPen;
        private readonly Pen _sparklePen;
        private readonly SolidColorBrush _sparkleHaloBrush;
        private readonly Typeface _zTypeface;
        private readonly SolidColorBrush _zBrush;
        private readonly Color[] _subCrumbColors;
        private readonly Color[] _appleCrumbColors;
        private readonly Color[] _sparkleGoldColors;
        private readonly Color[] _drinkDropColors;

        private static readonly double[] SubBiteCutX = { 74, 50, 16, -32 };
        private static readonly double[] SubEatOffset = { 86, 74, 50, 16, -28 };
        private static readonly double[] SubBiteTimes = { 54, 116, 178, 240, 302 };
        private static readonly double[] TomatoXs = { -65, -18, 6, 48 };
        private static readonly double[][] CheeseQuads = {
            new double[] { -56,-15.5, -23,-13.5, -29,-9, -52,-11 },
            new double[] { -11,-15.5,  25,-13.5,  19,-9,  -7,-11 },
            new double[] {  21,-15.5,  62,-14,    55,-9.5, 25,-11 }
        };
        private static readonly double[] BunSlices = { -68, -52, -36, -20, -4, 12, 28, 44, 60 };

        private static Color Hex(string h)
        {
            return (Color)ColorConverter.ConvertFromString(h);
        }

        public MainWindow()
        {
            Title = "Caterpillar Overlay";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = null;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;

            SyncScreenBounds();

            _legPen = MakePen("#564c56", 2.2);
            _blackPen2 = MakePen("#000000", 2.0);
            _blackPen19 = MakePen("#000000", 1.9);
            _eatAntPen = MakePen("#420a10", 1.9);
            _eatAntBrush = MakeBrush("#420a10");
            _tearBrush = MakeBrush("#8ed6ec");
            _mouthDark = MakeBrush("#463946");
            _tongueBrush = MakeBrush("#79607b");
            _tongueLinePen = MakePen("#463946", 0.9);
            _sleepMouthPen = MakePen("#000000", 1.6);
            _sparklePen = MakePen("#e6bf40", 0.95);
            _sparkleHaloBrush = new SolidColorBrush(Color.FromArgb(75, 255, 248, 195));
            _sparkleHaloBrush.Freeze();
            _zTypeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            _zBrush = MakeBrush("#5a9a54");

            _subCrumbColors = new Color[]
            {
                Hex("#fce39e"), Hex("#fde0bc"), Hex("#82e224"), Hex("#ec1c30"), Hex("#ffec1c")
            };
            _appleCrumbColors = new Color[]
            {
                Hex("#ee1f25"), Hex("#ffef08"), Hex("#f6e9b2")
            };
            _sparkleGoldColors = new Color[]
            {
                Colors.White, Hex("#fff7b2"), Hex("#ffe680"), Hex("#ffd6f5")
            };
            _drinkDropColors = new Color[]
            {
                Hex("#f0b65a"), Hex("#ead29a"), Hex("#ffcf80")
            };

            BuildUI();
            InitTaskbarWidget();

            SourceInitialized += OnSourceInitialized;
            Loaded += OnLoaded;
            Closed += OnClosed;
            Deactivated += OnDeactivated;
        }

        private void InitTaskbarWidget()
        {
            _trayIcon = new Forms.NotifyIcon();
            _trayIcon.Icon = CreateCaterpillarTrayIcon();
            _trayIcon.Text = "Caterpillars (ON) — Click for menu";
            _trayIcon.Visible = true;

            _trayIcon.MouseClick += delegate(object s, Forms.MouseEventArgs e)
            {
                if (e.Button == Forms.MouseButtons.Left)
                {
                    Dispatcher.BeginInvoke(new Action(ToggleMenuVisibility));
                }
            };

            Forms.ContextMenuStrip cms = new Forms.ContextMenuStrip();

            Forms.ToolStripMenuItem menuToggle = new Forms.ToolStripMenuItem("Show / Hide Menu");
            menuToggle.Click += delegate(object s, EventArgs e)
            {
                Dispatcher.BeginInvoke(new Action(ToggleMenuVisibility));
            };
            cms.Items.Add(menuToggle);

            Forms.ToolStripMenuItem feedItem = new Forms.ToolStripMenuItem("Feed Sandwich");
            feedItem.Click += delegate(object s, EventArgs e)
            {
                Dispatcher.BeginInvoke(new Action(delegate { if (_enabled) SpawnSub(null); }));
            };
            cms.Items.Add(feedItem);

            Forms.ToolStripMenuItem drinkItem = new Forms.ToolStripMenuItem("Embeverage");
            drinkItem.Click += delegate(object s, EventArgs e)
            {
                Dispatcher.BeginInvoke(new Action(OrderDrink));
            };
            cms.Items.Add(drinkItem);

            _trayToggleItem = new Forms.ToolStripMenuItem("Turn OFF");
            _trayToggleItem.Click += delegate(object s, EventArgs e)
            {
                Dispatcher.BeginInvoke(new Action(delegate { SetOverlayEnabled(!_enabled); }));
            };
            cms.Items.Add(_trayToggleItem);

            cms.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem exitItem = new Forms.ToolStripMenuItem("Exit");
            exitItem.Click += delegate(object s, EventArgs e)
            {
                Dispatcher.BeginInvoke(new Action(Close));
            };
            cms.Items.Add(exitItem);

            _trayIcon.ContextMenuStrip = cms;
        }

        private Drawing.Icon CreateCaterpillarTrayIcon()
        {
            using (Drawing.Bitmap bmp = new Drawing.Bitmap(32, 32))
            using (Drawing.Graphics g = Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
                g.PixelOffsetMode = Drawing2D.PixelOffsetMode.HighQuality;
                g.Clear(Drawing.Color.Transparent);

                // Side-profile caterpillar matching the in-app sprite
                g.TranslateTransform(17.5f, 25.0f);
                g.ScaleTransform(0.36f, 0.36f);

                // Little legs underneath
                using (Drawing.Pen legPen = new Drawing.Pen(Drawing.Color.FromArgb(86, 76, 86), 3.6f))
                {
                    legPen.StartCap = Drawing2D.LineCap.Round;
                    legPen.EndCap = Drawing2D.LineCap.Round;
                    for (int i = 0; i < 7; i++)
                    {
                        float lx = -21.0f + i * 8.2f;
                        float ty = -9.5f + i * 0.55f;
                        float dx = (i % 2 == 0) ? 1.8f : -1.8f;
                        g.DrawLine(legPen, lx, ty, lx + dx, -0.5f);
                    }
                }

                // Pink side-view body
                using (Drawing2D.GraphicsPath body = new Drawing2D.GraphicsPath())
                {
                    body.StartFigure();
                    body.AddLine(-32f, -40f, -27f, -40f);
                    body.AddBezier(-27f, -40f, -20f, -39f, -16f, -26f, -11f, -25f);
                    body.AddLine(-11f, -25f, 31f, -22f);
                    body.AddBezier(31f, -22f, 34.67f, -21.33f, 37.0f, -19.17f, 38f, -15.5f);
                    body.AddBezier(38f, -15.5f, 37.67f, -11.83f, 35.0f, -8.5f, 30f, -5.5f);
                    body.AddLine(30f, -5.5f, -21f, -9f);
                    body.AddBezier(-21f, -9f, -30f, -11f, -36f, -18f, -37.5f, -25.5f);
                    body.AddBezier(-37.5f, -25.5f, -37.5f, -34f, -36f, -40f, -32f, -40f);
                    body.CloseFigure();

                    using (Drawing.SolidBrush fill = new Drawing.SolidBrush(Drawing.Color.FromArgb(253, 211, 251)))
                    using (Drawing.Pen border = new Drawing.Pen(Drawing.Color.FromArgb(196, 134, 194), 4.6f))
                    {
                        border.LineJoin = Drawing2D.LineJoin.Round;
                        g.FillPath(fill, body);
                        g.DrawPath(border, body);
                    }
                }

                // Antennae
                using (Drawing.Pen antPen = new Drawing.Pen(Drawing.Color.Black, 3.2f))
                {
                    antPen.StartCap = Drawing2D.LineCap.Round;
                    antPen.EndCap = Drawing2D.LineCap.Round;
                    g.DrawBezier(antPen, -32.5f, -39.5f, -33.5f, -44.5f, -31.5f, -47.8f, -26.5f, -49.5f);
                    g.DrawBezier(antPen, -37.5f, -31f, -41.5f, -34f, -44.3f, -33f, -46f, -28f);
                }
                g.FillEllipse(Drawing.Brushes.Black, -26.5f - 2.6f, -49.5f - 2.6f, 5.2f, 5.2f);
                g.FillEllipse(Drawing.Brushes.Black, -46f - 2.6f, -28f - 2.6f, 5.2f, 5.2f);

                // Eyes
                g.FillEllipse(Drawing.Brushes.White, -33.4f - 3.0f, -28.1f - 3.0f, 6.0f, 6.0f);
                g.FillEllipse(Drawing.Brushes.White, -26.0f - 5.2f, -32.3f - 5.2f, 10.4f, 10.4f);
                g.FillEllipse(Drawing.Brushes.Black, -32.9f - 1.5f, -27.9f - 1.5f, 3.0f, 3.0f);
                g.FillEllipse(Drawing.Brushes.Black, -26.0f - 2.1f, -32.2f - 2.1f, 4.2f, 4.2f);

                // Smile
                using (Drawing.Pen sm = new Drawing.Pen(Drawing.Color.Black, 3.0f))
                {
                    sm.StartCap = Drawing2D.LineCap.Round;
                    sm.EndCap = Drawing2D.LineCap.Round;
                    g.DrawBezier(sm, -34.2f, -24.2f, -30.6f, -21.7f, -27.2f, -22.7f, -24f, -27.2f);
                }

                _trayIconHandle = bmp.GetHicon();
                return Drawing.Icon.FromHandle(_trayIconHandle);
            }
        }

        private void ToggleMenuVisibility()
        {
            _menuVisible = !_menuVisible;
            _hudPanel.Visibility = _menuVisible ? Visibility.Visible : Visibility.Collapsed;
            if (_menuVisible)
            {
                EnsureTopmost();
            }
        }

        private void SyncScreenBounds()
        {
            double vx = SystemParameters.VirtualScreenLeft;
            double vy = SystemParameters.VirtualScreenTop;
            double vw = SystemParameters.VirtualScreenWidth;
            double vh = SystemParameters.VirtualScreenHeight;
            if (vw < 200 || vh < 200)
            {
                vx = 0;
                vy = 0;
                vw = SystemParameters.PrimaryScreenWidth;
                vh = SystemParameters.PrimaryScreenHeight;
            }
            if (Math.Abs(vx - _originX) > 1 || Math.Abs(vy - _originY) > 1 || Math.Abs(vw - _screenW) > 1 || Math.Abs(vh - _screenH) > 1)
            {
                _originX = vx;
                _originY = vy;
                _screenW = vw;
                _screenH = vh;
                Left = _originX;
                Top = _originY;
                Width = _screenW;
                Height = _screenH;
                _scanner.UpdateScreenBounds(_originX, _originY, _screenW, _screenH);
            }
        }

        private void EnsureTopmost()
        {
            if (_overlayHwnd == IntPtr.Zero || _dialogOpen) return;
            if (!_enabled && !_menuVisible) return;
            NativeMethods.SetWindowPos(_overlayHwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
        }

        private void OnDeactivated(object sender, EventArgs e)
        {
            EnsureTopmost();
        }

        private static Pen MakePen(string hex, double width)
        {
            SolidColorBrush b = new SolidColorBrush(Hex(hex));
            b.Freeze();
            Pen p = new Pen(b, width);
            p.LineJoin = PenLineJoin.Round;
            p.StartLineCap = PenLineCap.Round;
            p.EndLineCap = PenLineCap.Round;
            p.Freeze();
            return p;
        }

        private static SolidColorBrush MakeBrush(string hex)
        {
            SolidColorBrush b = new SolidColorBrush(Hex(hex));
            b.Freeze();
            return b;
        }

        private void BuildUI()
        {
            Grid root = new Grid();
            root.Background = null;

            _canvas = new OverlayCanvas();
            _canvas.RenderCallback = RenderFrame;
            _canvas.MouseLeftButtonDown += OnCanvasMouseDown;
            _canvas.MouseMove += OnCanvasMouseMove;
            _canvas.MouseLeftButtonUp += OnCanvasMouseUp;
            _canvas.LostMouseCapture += OnCanvasLostCapture;
            root.Children.Add(_canvas);

            // Taskbar flyout menu (starts hidden; click the taskbar icon to toggle it)
            _hudPanel = new Border();
            _hudPanel.HorizontalAlignment = HorizontalAlignment.Right;
            _hudPanel.VerticalAlignment = VerticalAlignment.Bottom;
            _hudPanel.Margin = new Thickness(0, 0, _hudRight, _hudBottom);
            _hudPanel.CornerRadius = new CornerRadius(16);
            _hudPanel.Background = new SolidColorBrush(Color.FromArgb(240, 255, 250, 255));
            _hudPanel.BorderBrush = MakeBrush("#ddb4dc");
            _hudPanel.BorderThickness = new Thickness(2);
            _hudPanel.Padding = new Thickness(10, 8, 10, 8);
            _hudPanel.Width = 332;
            _hudPanel.Visibility = Visibility.Collapsed;

            StackPanel outer = new StackPanel();
            outer.Orientation = Orientation.Vertical;

            StackPanel topRow = new StackPanel();
            topRow.Orientation = Orientation.Horizontal;
            topRow.HorizontalAlignment = HorizontalAlignment.Center;
            topRow.VerticalAlignment = VerticalAlignment.Center;

            TextBlock grip = new TextBlock();
            grip.Text = "::";
            grip.FontWeight = FontWeights.Bold;
            grip.FontSize = 14;
            grip.Foreground = MakeBrush("#9c7b9b");
            grip.VerticalAlignment = VerticalAlignment.Center;
            grip.Margin = new Thickness(0, 0, 6, 0);
            grip.Cursor = Cursors.SizeAll;
            grip.ToolTip = "Drag panel";
            grip.MouseLeftButtonDown += OnHudDragDown;
            grip.MouseMove += OnHudDragMove;
            grip.MouseLeftButtonUp += OnHudDragUp;
            topRow.Children.Add(grip);

            _toggleBtn = MakePillButton("ON", "#bdf2b5", "#6eb366", "#234a1f");
            _toggleBtn.Height = 28;
            _toggleBtn.Margin = new Thickness(0, 0, 5, 0);
            _toggleBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                SetOverlayEnabled(!_enabled);
            };
            topRow.Children.Add(_toggleBtn);

            Button feedBtn = MakePillButton("Feed", "#fdd3fb", "#ddb4dc", "#3d2b3d");
            feedBtn.Height = 28;
            feedBtn.Margin = new Thickness(0, 0, 5, 0);
            feedBtn.ToolTip = "Drop a sandwich (click multiple times for multiple sandwiches!)";
            feedBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                if (_enabled) SpawnSub(null);
            };
            topRow.Children.Add(feedBtn);

            Button drinkBtn = MakePillButton("Embeverage", "#ffe3b8", "#eeb765", "#5a3a10");
            drinkBtn.Height = 28;
            drinkBtn.Margin = new Thickness(0, 0, 5, 0);
            drinkBtn.ToolTip = "Drop a drink (extra clicks line up more drinks)";
            drinkBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                OrderDrink();
            };
            topRow.Children.Add(drinkBtn);

            // Crisp, centered vector minimize icon button
            Border minBar = new Border();
            minBar.Width = 10;
            minBar.Height = 2.2;
            minBar.CornerRadius = new CornerRadius(1.1);
            minBar.Background = MakeBrush("#5c425b");
            minBar.HorizontalAlignment = HorizontalAlignment.Center;
            minBar.VerticalAlignment = VerticalAlignment.Center;

            Button hideBtn = MakeIconPillButton(minBar, "#f3e6f2", "#d1b8d0");
            hideBtn.Margin = new Thickness(0, 0, 5, 0);
            hideBtn.ToolTip = "Hide menu to taskbar";
            hideBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                _menuVisible = false;
                _hudPanel.Visibility = Visibility.Collapsed;
            };
            topRow.Children.Add(hideBtn);

            // Matching centered vector close (X) icon button
            System.Windows.Shapes.Path xShape = new System.Windows.Shapes.Path();
            xShape.Data = Geometry.Parse("M 0,0 L 8,8 M 8,0 L 0,8");
            xShape.Stroke = MakeBrush("#5c425b");
            xShape.StrokeThickness = 2.0;
            xShape.StrokeStartLineCap = PenLineCap.Round;
            xShape.StrokeEndLineCap = PenLineCap.Round;
            xShape.Width = 8;
            xShape.Height = 8;
            xShape.HorizontalAlignment = HorizontalAlignment.Center;
            xShape.VerticalAlignment = VerticalAlignment.Center;

            Button closeBtn = MakeIconPillButton(xShape, "#f3e6f2", "#d1b8d0");
            closeBtn.ToolTip = "Exit Caterpillar Overlay";
            closeBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                Close();
            };
            topRow.Children.Add(closeBtn);

            outer.Children.Add(topRow);

            _hudExtras = new StackPanel();
            _hudExtras.Orientation = Orientation.Vertical;
            _hudExtras.Margin = new Thickness(0, 7, 0, 0);

            StackPanel swatchRow = new StackPanel();
            swatchRow.Orientation = Orientation.Horizontal;
            swatchRow.HorizontalAlignment = HorizontalAlignment.Center;

            for (int i = 0; i < _presets.Length; i++)
            {
                MonsterPreset preset = _presets[i];
                Button sw = new Button();
                sw.Width = 22;
                sw.Height = 22;
                sw.Margin = new Thickness(2.5, 0, 2.5, 0);
                sw.Cursor = Cursors.Hand;
                sw.Focusable = false;
                sw.ToolTip = preset.Name + ": " + preset.Desc;

                ControlTemplate tpl = new ControlTemplate(typeof(Button));
                FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
                bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
                bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
                bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
                bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
                tpl.VisualTree = bd;
                sw.Template = tpl;

                sw.Background = new SolidColorBrush(preset.BodyColor);
                sw.BorderBrush = new SolidColorBrush(preset.BorderColor);
                sw.BorderThickness = new Thickness(2);

                sw.MouseEnter += delegate(object s, MouseEventArgs e)
                {
                    _traitLabel.Text = preset.Name + ": " + preset.Desc;
                };
                sw.MouseLeave += delegate(object s, MouseEventArgs e)
                {
                    UpdateTraitSummary();
                };
                sw.Click += delegate(object s, RoutedEventArgs e)
                {
                    TogglePresetMonster(preset);
                };

                _swatchButtons[preset.Key] = sw;
                swatchRow.Children.Add(sw);
            }

            _hudExtras.Children.Add(swatchRow);

            Button configBtn = MakePillButton("Configure your own caterpillar", "#efe4ff", "#c4aae8", "#3d2b52");
            configBtn.FontSize = 11.5;
            configBtn.Padding = new Thickness(10, 4, 10, 4);
            configBtn.Margin = new Thickness(0, 6, 0, 0);
            configBtn.HorizontalAlignment = HorizontalAlignment.Center;
            configBtn.Click += OnOpenCustomDialog;
            _hudExtras.Children.Add(configBtn);

            _customRow = new WrapPanel();
            _customRow.HorizontalAlignment = HorizontalAlignment.Center;
            _customRow.Margin = new Thickness(0, 4, 0, 0);
            _customRow.Visibility = Visibility.Collapsed;
            _hudExtras.Children.Add(_customRow);

            _traitLabel = new TextBlock();
            _traitLabel.FontFamily = new FontFamily("Segoe UI");
            _traitLabel.FontSize = 11;
            _traitLabel.LineHeight = 14.5;
            _traitLabel.Height = 30;
            _traitLabel.Foreground = MakeBrush("#6a4f69");
            _traitLabel.HorizontalAlignment = HorizontalAlignment.Stretch;
            _traitLabel.TextAlignment = TextAlignment.Center;
            _traitLabel.TextWrapping = TextWrapping.Wrap;
            _traitLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            _traitLabel.Margin = new Thickness(0, 5, 0, 0);
            _hudExtras.Children.Add(_traitLabel);

            outer.Children.Add(_hudExtras);
            _hudPanel.Child = outer;
            root.Children.Add(_hudPanel);

            Content = root;
        }

        private Button MakePillButton(string text, string bgHex, string bdHex, string fgHex)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.FontFamily = new FontFamily("Segoe UI");
            btn.FontSize = 13;
            btn.FontWeight = FontWeights.Bold;
            btn.Foreground = MakeBrush(fgHex);
            btn.Background = MakeBrush(bgHex);
            btn.BorderBrush = MakeBrush(bdHex);
            btn.BorderThickness = new Thickness(2);
            btn.Padding = new Thickness(11, 3, 11, 3);
            btn.Cursor = Cursors.Hand;
            btn.Focusable = false;

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);

            tpl.VisualTree = bd;
            btn.Template = tpl;
            return btn;
        }

        private Button MakeIconPillButton(UIElement iconVisual, string bgHex, string bdHex)
        {
            Button btn = new Button();
            btn.Content = iconVisual;
            btn.Width = 28;
            btn.Height = 28;
            btn.Background = MakeBrush(bgHex);
            btn.BorderBrush = MakeBrush(bdHex);
            btn.BorderThickness = new Thickness(2);
            btn.Padding = new Thickness(0);
            btn.Cursor = Cursors.Hand;
            btn.Focusable = false;

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);

            tpl.VisualTree = bd;
            btn.Template = tpl;
            return btn;
        }

        private void OnOpenCustomDialog(object sender, RoutedEventArgs e)
        {
            _dialogOpen = true;
            try
            {
                CustomCaterpillarDialog dlg = new CustomCaterpillarDialog(_customCounter + 1);
                dlg.Owner = this;
                bool? ok = dlg.ShowDialog();
                if (ok == true && dlg.ResultPreset != null)
                {
                    _customCounter++;
                    MonsterPreset p = dlg.ResultPreset;
                    SpawnMonster(p, _presets.Length + _customCounter);
                    AddCustomPill(p);
                    UpdateTraitSummary();
                }
            }
            finally
            {
                _dialogOpen = false;
                EnsureTopmost();
            }
        }

        private void AddCustomPill(MonsterPreset preset)
        {
            Button pill = new Button();
            pill.Content = preset.Name + " x";
            pill.FontFamily = new FontFamily("Segoe UI");
            pill.FontSize = 10.5;
            pill.FontWeight = FontWeights.SemiBold;
            pill.Padding = new Thickness(7, 2, 7, 2);
            pill.Margin = new Thickness(2, 2, 2, 2);
            pill.Cursor = Cursors.Hand;
            pill.Focusable = false;
            pill.ToolTip = preset.Name + " (" + preset.Desc + ") - Click to remove";

            double lum = 0.299 * preset.BodyColor.R + 0.587 * preset.BodyColor.G + 0.114 * preset.BodyColor.B;
            pill.Foreground = lum < 130 ? Brushes.White : MakeBrush("#2b1e2b");
            pill.Background = new SolidColorBrush(preset.BodyColor);
            pill.BorderBrush = new SolidColorBrush(preset.BorderColor);
            pill.BorderThickness = new Thickness(1.8);

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);

            tpl.VisualTree = bd;
            pill.Template = tpl;

            pill.MouseEnter += delegate(object s, MouseEventArgs e)
            {
                _traitLabel.Text = preset.Name + ": " + preset.Desc + " (click to remove)";
            };
            pill.MouseLeave += delegate(object s, MouseEventArgs e)
            {
                UpdateTraitSummary();
            };
            pill.Click += delegate(object s, RoutedEventArgs e)
            {
                RemoveMonsterByKey(preset.Key);
                _customRow.Children.Remove(pill);
                if (_customRow.Children.Count == 0) _customRow.Visibility = Visibility.Collapsed;
                UpdateTraitSummary();
            };

            _customRow.Children.Add(pill);
            _customRow.Visibility = Visibility.Visible;
        }

        private void OnHudDragDown(object sender, MouseButtonEventArgs e)
        {
            _draggingHud = true;
            _hudDragStart = e.GetPosition(this);
            _hudStartRight = _hudRight;
            _hudStartBottom = _hudBottom;
            ((UIElement)sender).CaptureMouse();
            e.Handled = true;
        }

        private void OnHudDragMove(object sender, MouseEventArgs e)
        {
            if (!_draggingHud) return;
            Point cur = e.GetPosition(this);
            double dx = cur.X - _hudDragStart.X;
            double dy = cur.Y - _hudDragStart.Y;
            _hudRight = Clamp(_hudStartRight - dx, 4, _screenW - 268);
            _hudBottom = Clamp(_hudStartBottom - dy, 4, _screenH - 120);
            _hudPanel.Margin = new Thickness(0, 0, _hudRight, _hudBottom);
        }

        private void OnHudDragUp(object sender, MouseButtonEventArgs e)
        {
            if (!_draggingHud) return;
            _draggingHud = false;
            ((UIElement)sender).ReleaseMouseCapture();
            e.Handled = true;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _overlayHwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.KeepTaskbarVisible(_overlayHwnd);
            int ex = NativeMethods.GetWindowLong(_overlayHwnd, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLong(_overlayHwnd, NativeMethods.GWL_EXSTYLE,
                ex | NativeMethods.WS_EX_TOPMOST | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);

            HwndSource src = HwndSource.FromHwnd(_overlayHwnd);
            if (src != null)
            {
                if (src.CompositionTarget != null)
                {
                    Matrix m = src.CompositionTarget.TransformToDevice;
                    _scaleX = m.M11;
                    _scaleY = m.M22;
                }
                src.AddHook(WndProc);
            }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _scanner.Start(_overlayHwnd, _scaleX, _scaleY, _originX, _originY, _screenW, _screenH);
            EnsureTopmost();

            for (int i = 0; i < _presets.Length; i++)
            {
                if (_presets[i].DefaultOn)
                {
                    SpawnMonster(_presets[i], i);
                }
                UpdateSwatchVisual(_presets[i]);
            }
            UpdateTraitSummary();

            _lastMs = _clock.Elapsed.TotalMilliseconds;
            _lastTopmostMs = _lastMs;
            CompositionTarget.Rendering += OnCompositionRendering;
        }

        private void OnClosed(object sender, EventArgs e)
        {
            CompositionTarget.Rendering -= OnCompositionRendering;
            _scanner.Stop();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            if (_trayIconHandle != IntPtr.Zero)
            {
                NativeMethods.DestroyIcon(_trayIconHandle);
                _trayIconHandle = IntPtr.Zero;
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_NCHITTEST)
            {
                int lp = unchecked((int)lParam.ToInt64());
                int px = (short)(lp & 0xFFFF);
                int py = (short)((lp >> 16) & 0xFFFF);
                double dipX = px / _scaleX - _originX;
                double dipY = py / _scaleY - _originY;

                if (_draggingHud || _dragMonster != null || _dragSub != null || IsPointInHud(dipX, dipY) ||
                    (_enabled && (HitTestMonster(dipX, dipY) != null || HitTestSub(dipX, dipY) != null)))
                {
                    handled = true;
                    return new IntPtr(NativeMethods.HTCLIENT);
                }

                handled = true;
                return new IntPtr(NativeMethods.HTTRANSPARENT);
            }
            return IntPtr.Zero;
        }

        private bool IsPointInHud(double dipX, double dipY)
        {
            if (_hudPanel == null || _hudPanel.Visibility != Visibility.Visible || _hudPanel.ActualWidth <= 0) return false;
            Point topLeft = _hudPanel.TranslatePoint(new Point(0, 0), this);
            return dipX >= topLeft.X - 2 && dipX <= topLeft.X + _hudPanel.ActualWidth + 2 &&
                   dipY >= topLeft.Y - 2 && dipY <= topLeft.Y + _hudPanel.ActualHeight + 2;
        }

        private Monster HitTestMonster(double x, double y)
        {
            for (int i = _monsterList.Count - 1; i >= 0; i--)
            {
                Monster m = _monsterList[i];
                double s = m.SizeScale;
                if (Math.Abs(x - m.X) <= 46 * s && y >= m.Y - 60 * s && y <= m.Y + 12 * s)
                    return m;
            }
            return null;
        }

        private void SetOverlayEnabled(bool on)
        {
            _enabled = on;
            _scanner.SetEnabled(on);
            if (!on)
            {
                if (_dragMonster != null)
                {
                    _dragMonster = null;
                    _canvas.ReleaseMouseCapture();
                }
                ReleaseDraggedSub();
                _toggleBtn.Content = "OFF";
                _toggleBtn.Background = MakeBrush("#f0dce8");
                _toggleBtn.BorderBrush = MakeBrush("#c9a8c3");
                _toggleBtn.Foreground = MakeBrush("#6e4c6b");
                _hudExtras.Visibility = Visibility.Collapsed;
                if (_trayIcon != null) _trayIcon.Text = "Caterpillars (OFF) — Click for menu";
                if (_trayToggleItem != null) _trayToggleItem.Text = "Turn ON";
                _canvas.InvalidateVisual();
            }
            else
            {
                _toggleBtn.Content = "ON";
                _toggleBtn.Background = MakeBrush("#bdf2b5");
                _toggleBtn.BorderBrush = MakeBrush("#6eb366");
                _toggleBtn.Foreground = MakeBrush("#234a1f");
                _hudExtras.Visibility = Visibility.Visible;
                if (_trayIcon != null) _trayIcon.Text = "Caterpillars (ON) — Click for menu";
                if (_trayToggleItem != null) _trayToggleItem.Text = "Turn OFF";
                _lastMs = _clock.Elapsed.TotalMilliseconds;
                EnsureTopmost();
            }
        }

        private void TogglePresetMonster(MonsterPreset preset)
        {
            if (_activeByKey.ContainsKey(preset.Key))
            {
                RemoveMonsterByKey(preset.Key);
            }
            else
            {
                SpawnMonster(preset, _monsterList.Count);
            }
            UpdateSwatchVisual(preset);
            UpdateTraitSummary();
        }

        private void RemoveMonsterByKey(string key)
        {
            Monster existing;
            if (_activeByKey.TryGetValue(key, out existing))
            {
                if (_dragMonster == existing)
                {
                    _dragMonster = null;
                    _canvas.ReleaseMouseCapture();
                }
                ReleaseFromFood(existing);
                if (_drink != null && _drink.Drinker == existing) _drink.Drinker = null;   // another one takes over
                _activeByKey.Remove(key);
                _monsterList.Remove(existing);
            }
        }

        private void SpawnMonster(MonsterPreset preset, int seedIndex)
        {
            Platform plat = PickDispersedStartPlatform();
            double sx;
            if (plat != null)
            {
                sx = PickDispersedXOnPlatform(plat, null);
            }
            else
            {
                double bestX = _screenW * (0.15 + 0.7 * _rng.NextDouble());
                double bestMinDist = -1;
                for (int t = 0; t < 8; t++)
                {
                    double cx = Clamp(_screenW * (0.08 + 0.84 * _rng.NextDouble()), 60, _screenW - 60);
                    double md = MinDistToOtherMonsters(cx, _screenH - 4, null);
                    if (md > bestMinDist) { bestMinDist = md; bestX = cx; }
                }
                sx = bestX;
            }
            Monster m = new Monster(preset, seedIndex, plat, sx, _screenH, _rng);
            _activeByKey[preset.Key] = m;
            _monsterList.Add(m);
        }

        private double MinDistToOtherMonsters(double x, double y, Monster exclude)
        {
            double best = 1e9;
            for (int i = 0; i < _monsterList.Count; i++)
            {
                Monster o = _monsterList[i];
                if (o == exclude) continue;
                double d = Hypot(x - o.X, y - o.Y);
                if (d < best) best = d;
            }
            return best;
        }

        private Platform PickDispersedStartPlatform()
        {
            List<Platform> good = new List<Platform>();
            for (int i = 0; i < _platforms.Count; i++)
            {
                Platform p = _platforms[i];
                if (p.Width >= 50 && p.Y >= _screenH * 0.12 && p.Y <= _screenH * 0.85)
                    good.Add(p);
            }
            List<Platform> pool = good.Count > 0 ? good : _platforms;
            if (pool.Count == 0) return null;

            Platform best = pool[0];
            double bestScore = -1e9;
            for (int i = 0; i < pool.Count; i++)
            {
                Platform p = pool[i];
                double d = MinDistToOtherMonsters(p.CenterX, p.Y, null);
                double score = Math.Min(d, 500) + _rng.NextDouble() * 90;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = p;
                }
            }
            return best;
        }

        private double PickDispersedXOnPlatform(Platform p, Monster exclude)
        {
            double bestX = Clamp(p.Left + p.Width * (0.2 + 0.6 * _rng.NextDouble()), ScreenPad + 2, _screenW - ScreenPad - 2);
            double bestDist = -1;
            for (int k = 0; k < 4; k++)
            {
                double cx = Clamp(p.Left + p.Width * (0.15 + 0.7 * _rng.NextDouble()), ScreenPad + 2, _screenW - ScreenPad - 2);
                double md = MinDistToOtherMonsters(cx, p.Y, exclude);
                if (md > bestDist) { bestDist = md; bestX = cx; }
            }
            return bestX;
        }

        private void UpdateSwatchVisual(MonsterPreset preset)
        {
            Button sw;
            if (!_swatchButtons.TryGetValue(preset.Key, out sw)) return;
            bool active = _activeByKey.ContainsKey(preset.Key);
            sw.Opacity = active ? 1.0 : 0.36;
            sw.BorderThickness = active ? new Thickness(2.5) : new Thickness(1.5);
            sw.BorderBrush = active ? MakeBrush("#3d2b3d") : new SolidColorBrush(preset.BorderColor);
        }

        private void UpdateTraitSummary()
        {
            int c = _monsterList.Count;
            _traitLabel.Text = c == 0
                ? "Hover colors to see traits — click to spawn"
                : c + (c == 1 ? " caterpillar active (hover colors for traits)" : " caterpillars active (hover colors for traits)");
        }

        // ==================== MOUSE DRAG FOR CATERPILLARS ====================

        private void OnCanvasMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!_enabled) return;
            Point pt = e.GetPosition(this);
            Monster hit = HitTestMonster(pt.X, pt.Y);
            if (hit == null)
            {
                FoodItem subHit = HitTestSub(pt.X, pt.Y);
                if (subHit != null)
                {
                    BeginDragSub(subHit, pt);
                    e.Handled = true;
                }
                return;
            }

            ReleaseFromFood(hit);

            _dragMonster = hit;
            _dragOx = hit.X - pt.X;
            _dragOy = hit.Y - pt.Y;
            _dragLx = pt.X;
            _dragLy = pt.Y;
            _dragVx = 0;
            _dragVy = 0;
            _dragLastMs = _clock.Elapsed.TotalMilliseconds;

            hit.State = "drag";
            hit.Mood = "meh";
            hit.LookDown = true;
            hit.FearT = 0;
            hit.Plat = null;
            hit.Target = null;
            hit.RouteHop = null;
            hit.FromPlatId = 0;
            hit.Trip = false;
            hit.IsBounceHop = false;
            hit.ToFloor = false;
            hit.BouncesLeft = 0;
            hit.Vx = 0;
            hit.Vy = 0;
            hit.Sy = 1.06;

            _canvas.CaptureMouse();
            Mouse.OverrideCursor = Cursors.SizeAll;
            e.Handled = true;
        }

        private void OnCanvasMouseMove(object sender, MouseEventArgs e)
        {
            if (!_enabled) return;
            Point pt = e.GetPosition(this);
            if (_dragSub != null)
            {
                _dragSub.X = Clamp(pt.X + _dragSubOx, 100, _screenW - 100);
                _dragSub.Y = Clamp(pt.Y + _dragSubOy, 52, _screenH - 4);
                return;
            }
            if (_dragMonster == null)
            {
                _canvas.Cursor = (HitTestMonster(pt.X, pt.Y) != null || HitTestSub(pt.X, pt.Y) != null) ? Cursors.Hand : Cursors.Arrow;
                return;
            }

            double now = _clock.Elapsed.TotalMilliseconds;
            double dt = Math.Max(0.25, (now - _dragLastMs) / 16.667);
            _dragVx = 0.5 * _dragVx + 0.5 * ((pt.X - _dragLx) / dt);
            _dragVy = 0.5 * _dragVy + 0.5 * ((pt.Y - _dragLy) / dt);
            _dragLx = pt.X;
            _dragLy = pt.Y;
            _dragLastMs = now;

            _dragMonster.X = Clamp(pt.X + _dragOx, ScreenPad, _screenW - ScreenPad);
            _dragMonster.Y = Clamp(pt.Y + _dragOy, 54, _screenH - 4);
        }

        private void OnCanvasMouseUp(object sender, MouseButtonEventArgs e) { ReleaseDraggedMonster(); ReleaseDraggedSub(); }
        private void OnCanvasLostCapture(object sender, MouseEventArgs e) { ReleaseDraggedMonster(); ReleaseDraggedSub(); }

        // ---------------------------------------------------------------- sandwiches: dragging, sharing, finishing

        private const int MaxSubEaters = 2;            // one caterpillar at each end of a sandwich
        private const double SubMinRemaining = 40.0;   // a sandwich counts as finished when this little is left

        private FoodItem HitTestSub(double x, double y)
        {
            for (int i = _subs.Count - 1; i >= 0; i--)
            {
                FoodItem s = _subs[i];
                double right = s.Bites <= 0 ? 96.0 : SubBiteCutX[Math.Min(s.Bites, SubBiteCutX.Length) - 1] + 14.0;
                double left = s.BitesL <= 0 ? -96.0 : -SubBiteCutX[Math.Min(s.BitesL, SubBiteCutX.Length) - 1] - 14.0;
                if (x >= s.X + left * 1.12 - 4 && x <= s.X + right * 1.12 + 4 && y >= s.Y - 48 && y <= s.Y + 8)
                    return s;
            }
            return null;
        }

        private void BeginDragSub(FoodItem sub, Point pt)
        {
            ReleaseEaters(sub, 30);
            _dragSub = sub;
            _dragSubOx = sub.X - pt.X;
            _dragSubOy = sub.Y - pt.Y;
            sub.Falling = true;      // also keeps hungry caterpillars from heading for it while it is in the air
            sub.Plat = null;
            sub.Vy = 0;
            sub.Sy = 1.06;
            _canvas.CaptureMouse();
            Mouse.OverrideCursor = Cursors.SizeAll;
        }

        private void ReleaseDraggedSub()
        {
            if (_dragSub == null) return;
            FoodItem sub = _dragSub;
            _dragSub = null;
            Mouse.OverrideCursor = null;
            if (_canvas.IsMouseCaptured) _canvas.ReleaseMouseCapture();

            // let go: it drops onto the nearest surface underneath, or the floor
            Platform below = FindPlatformBelow(sub.X, sub.Y);
            sub.Falling = true;
            sub.Vy = 0.5;
            if (below != null)
            {
                sub.Plat = below;
                sub.U = Clamp((sub.X - below.Left) / Math.Max(1.0, below.Width), 0.03, 0.97);
            }
            else
            {
                sub.Plat = null;
            }
        }

        private Platform FindPlatformBelow(double x, double y)
        {
            Platform best = null;
            for (int i = 0; i < _platforms.Count; i++)
            {
                Platform p = _platforms[i];
                if (p.IsFloor || p.Width < 40) continue;
                if (p.Y < y - 26) continue;                       // surface is clearly above the drop point
                if (x < p.Left + 12 || x > p.Right - 12) continue;
                if (best == null || p.Y < best.Y) best = p;
            }
            return best;
        }

        // Takes a caterpillar out of whatever it is eating. The bites stay where they are, so the next
        // caterpillar carries on from there.
        private void ReleaseFromFood(Monster m)
        {
            if (_apple != null && _apple.Eater == m) _apple.Eater = null;
            for (int i = 0; i < _subs.Count; i++) _subs[i].Eaters.Remove(m);
        }

        private void ReleaseEaters(FoodItem sub, double timer)
        {
            for (int i = 0; i < sub.Eaters.Count; i++)
            {
                Monster e = sub.Eaters[i];
                if (e.State == "eat")
                {
                    e.State = "walk";
                    e.Mood = "happy";
                    e.Timer = timer;
                }
            }
            sub.Eaters.Clear();
        }

        private static Monster EaterOnSide(FoodItem food, int side, Monster exclude)
        {
            for (int i = 0; i < food.Eaters.Count; i++)
            {
                Monster e = food.Eaters[i];
                if (e != exclude && e.EatSide == side) return e;
            }
            return null;
        }

        // Which end of a sandwich a caterpillar should eat from
        private int ChooseEatSide(Monster m, FoodItem food, double l, double r)
        {
            if (food.IsSub)
            {
                bool leftFree = EaterOnSide(food, -1, m) == null;
                bool rightFree = EaterOnSide(food, 1, m) == null;
                if (leftFree && !rightFree) return -1;
                if (rightFree && !leftFree) return 1;

                // an end that has already been bitten is picked up where the last caterpillar stopped
                if (food.Bites > food.BitesL) return 1;
                if (food.BitesL > food.Bites) return -1;
            }

            double dl = food.X - l;
            double dr = r - food.X;
            return (dl >= 34 && dr >= 34) ? (m.X < food.X ? -1 : 1) : (dr >= dl ? 1 : -1);
        }

        // How much sandwich is left between the two bitten ends (in sandwich units)
        private static double SubRemaining(FoodItem f)
        {
            double rc = f.Bites <= 0 ? 90.0 : SubBiteCutX[Math.Min(f.Bites, SubBiteCutX.Length) - 1];
            double lc = f.BitesL <= 0 ? -90.0 : -SubBiteCutX[Math.Min(f.BitesL, SubBiteCutX.Length) - 1];
            return rc - lc;
        }

        private void FinishSub(FoodItem food)
        {
            SpawnCrumbs(food.X, food.Y - 14, 12, _subCrumbColors);
            _subs.Remove(food);
            for (int i = 0; i < food.Eaters.Count; i++)
            {
                Monster e = food.Eaters[i];
                if (e.State == "eat")
                {
                    e.State = "idle";
                    e.Mood = "pleased";
                    e.Timer = 75;
                    e.Sy = 1.15;
                }
            }
            food.Eaters.Clear();
            ResetAllFoodTrackers();
        }

        // When the window a caterpillar stands on is dragged sideways, the caterpillar rides along
        private static void CarryWithPlatform(Monster m, Platform oldP, Platform newP)
        {
            if (oldP == null || newP == null || oldP.Hwnd == IntPtr.Zero || oldP.Hwnd != newP.Hwnd) return;
            double dl = newP.Left - oldP.Left;
            double dr = newP.Right - oldP.Right;
            if (Math.Abs(dl - dr) > 2.5 || Math.Abs(dl) < 0.35 || Math.Abs(dl) > 240) return;
            m.X += dl;
        }

        // Cursor-shy caterpillars run faster the closer the cursor gets: 1x at the edge of their
        // comfort zone, up to 2.5x when the cursor is right on top of them
        private static double GetFleeBoost(double mdist, double fleeRadius)
        {
            double closeness = 1.0 - mdist / fleeRadius;
            if (closeness <= 0) return 1.0;
            if (closeness > 1.0) closeness = 1.0;
            return 1.0 + 1.5 * Math.Sqrt(closeness);
        }

        private double GetFleeJumpBoost(Monster m)
        {
            if (!_mouseActive || !m.Has(TraitFlags.FleesMouse)) return 1.0;
            double fleeRadius = FleeRadius(m);
            double dist = Hypot(m.X - _mouseX, (m.Y - 22 * m.SizeScale) - _mouseY);
            return 1.0 + 0.55 * (GetFleeBoost(dist, fleeRadius) - 1.0);
        }

        private void ReleaseDraggedMonster()
        {
            if (_dragMonster == null) return;
            Monster m = _dragMonster;
            _dragMonster = null;
            Mouse.OverrideCursor = null;
            if (_canvas.IsMouseCaptured) _canvas.ReleaseMouseCapture();

            double stale = _clock.Elapsed.TotalMilliseconds - _dragLastMs;
            double vx = stale > 90 ? 0 : _dragVx;
            double vy = stale > 90 ? 0 : _dragVy;

            bool gentle = Hypot(vx, vy) < 8 && vy < 6;
            Platform snap = null;
            double snapX = m.X;
            double bestDist = 36;

            if (gentle)
            {
                for (int i = 0; i < _platforms.Count; i++)
                {
                    Platform p = _platforms[i];
                    if (m.X >= p.Left - 12 && m.X <= p.Right + 12)
                    {
                        double cx = Clamp(m.X, p.Left, p.Right);
                        double dy = p.Y - m.Y;
                        if (dy >= -24 && dy <= 34 && Math.Abs(dy) < bestDist)
                        {
                            bestDist = Math.Abs(dy);
                            snap = p;
                            snapX = cx;
                        }
                    }
                }
            }

            if (snap != null)
            {
                m.X = snapX;
                m.Y = snap.Y;
                m.Plat = snap;
                m.Target = null;
                m.RouteHop = null;
                RememberPlatform(m, snap.Id);
                m.Turns = 0;
                m.Vx = 0;
                m.Vy = 0;
                m.Rot = 0;
                m.Sy = 0.86;
                m.LookDown = false;
                m.Trip = false;
                m.IsBounceHop = false;
                m.State = "idle";
                m.Mood = "happy";
                m.Timer = 45;
            }
            else if (gentle && m.Y >= _screenH - 38)
            {
                m.Y = _screenH - 4;
                m.Plat = null;
                m.Target = null;
                m.RouteHop = null;
                m.Vx = 0;
                m.Vy = 0;
                m.Rot = 0;
                m.Sy = 0.86;
                m.LookDown = false;
                m.Trip = false;
                m.IsBounceHop = false;
                m.State = "idle";
                m.Mood = "happy";
                m.Timer = 45;
            }
            else
            {
                bool cloud = m.Has(TraitFlags.CloudHopper);
                bool dramatic = m.Has(TraitFlags.Crybaby);
                m.Plat = null;
                m.Target = null;
                m.RouteHop = null;
                m.FromPlatId = 0;
                m.ToFloor = false;
                m.IsBounceHop = false;
                m.State = "jump";
                m.JumpGrav = cloud ? 0.18 : 0.42;
                m.Trip = !cloud || (dramatic && Hypot(vx, vy) > 9);
                m.Mood = m.Trip ? "meh" : "pleased";
                m.LookDown = m.Trip;
                m.Vx = Clamp(vx, -14, 14);
                m.Vy = Clamp(vy, -12, 12);
                m.FallStartY = m.Y;
                m.AirT = 0;
            }
        }

        // ==================== MAIN SIMULATION LOOP ====================

        private void OnCompositionRendering(object sender, EventArgs e)
        {
            // WPF can raise this more than once for the same frame; one update and redraw is enough
            RenderingEventArgs re = e as RenderingEventArgs;
            if (re != null)
            {
                if (re.RenderingTime == _lastRenderingTime) return;
                _lastRenderingTime = re.RenderingTime;
            }

            double now = _clock.Elapsed.TotalMilliseconds;
            if (now - _lastTopmostMs > 450 && _overlayHwnd != IntPtr.Zero)
            {
                _lastTopmostMs = now;
                SyncScreenBounds();
                EnsureTopmost();
            }

            if (!_enabled) return;

            double d = Clamp((now - _lastMs) / 16.667, 0.2, 2.0);
            _lastMs = now;
            _tickCount += d;

            NativeMethods.POINT cp;
            if (NativeMethods.GetCursorPos(out cp))
            {
                _mouseX = cp.X / _scaleX - _originX;
                _mouseY = cp.Y / _scaleY - _originY;
                _mouseActive = _mouseX >= 0 && _mouseX <= _screenW && _mouseY >= 0 && _mouseY <= _screenH;
            }

            _platforms = _scanner.GetSnapshot();

            if (_apple != null && _apple.Eater != null && _apple.Eater.State != "eat") _apple.Eater = null;
            for (int i = 0; i < _subs.Count; i++)
            {
                List<Monster> eaters = _subs[i].Eaters;
                for (int k = eaters.Count - 1; k >= 0; k--)
                {
                    if (eaters[k].State != "eat") eaters.RemoveAt(k);
                }
            }

            UpdateSubs(d);
            UpdateApple(d);
            UpdateDrink(d);

            for (int i = 0; i < _monsterList.Count; i++)
            {
                UpdateMonster(_monsterList[i], d);
            }

            UpdateParticles(d);
            ReportOwnArt();
            _canvas.InvalidateVisual();
        }

        // Generous boxes around everything the overlay draws; the scanner ignores the screen under them
        private void ReportOwnArt()
        {
            _ownArt.Clear();
            for (int i = 0; i < _monsterList.Count; i++)
            {
                Monster m = _monsterList[i];
                double reach = 64 * m.SizeScale + 2 * Math.Max(Math.Abs(m.Vx), Math.Abs(m.Vy));
                _ownArt.Add(new Rect(m.X - reach, m.Y - reach - 6, 2 * reach, reach + 6 + (m.State == "jump" || m.State == "drag" ? reach : 10)));
            }
            for (int i = 0; i < _subs.Count; i++)
            {
                double drop = 10 + 2 * _subs[i].Vy;
                _ownArt.Add(new Rect(_subs[i].X - 116, _subs[i].Y - 56 - drop, 232, 66 + 2 * drop));
            }
            if (_apple != null) _ownArt.Add(new Rect(_apple.X - 24, _apple.Y - 34, 48, 42));
            if (_drink != null)
            {
                _ownArt.Add(new Rect(_drink.X - 32, _drink.Y - 110, 64, 146));
                if (_drink.RampOut)
                {
                    double far = _drink.RampX + _drink.Side * (RampLen * DrinkScale + 6);
                    _ownArt.Add(new Rect(Math.Min(_drink.RampX, far) - 6, _drink.Y - 60, Math.Abs(far - _drink.RampX) + 12, 68));
                }
            }
            if (_hudPanel.Visibility == Visibility.Visible)
            {
                Point p = _hudPanel.TranslatePoint(new Point(0, 0), this);
                _ownArt.Add(new Rect(p.X - 4, p.Y - 4, _hudPanel.ActualWidth + 8, _hudPanel.ActualHeight + 8));
            }
            _scanner.SetOwnArt(_ownArt.ToArray());
        }

        private Platform RefreshPlatform(Platform oldPlat)
        {
            if (oldPlat == null) return null;
            Platform best = null;
            double bestScore = 1e9;
            for (int i = 0; i < _platforms.Count; i++)
            {
                Platform p = _platforms[i];
                if (p.Id == oldPlat.Id) return p;
                if (p.Hwnd == oldPlat.Hwnd && Math.Abs(p.Y - oldPlat.Y) <= 18)
                {
                    double ov = Math.Min(p.Right, oldPlat.Right) - Math.Max(p.Left, oldPlat.Left);
                    if (ov > 16)
                    {
                        double sc = Math.Abs(p.Y - oldPlat.Y) + 0.2 * Math.Abs(p.CenterX - oldPlat.CenterX);
                        if (sc < bestScore)
                        {
                            bestScore = sc;
                            best = p;
                        }
                    }
                }
            }
            return best;
        }

        private bool SamePlatform(Platform a, Platform b)
        {
            if (a == null || b == null) return false;
            if (a == b || a.Id == b.Id) return true;
            return a.Hwnd == b.Hwnd && Math.Abs(a.Y - b.Y) < 16 &&
                   (Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left)) > 16;
        }

        private FoodItem GetActiveFood(Monster m)
        {
            for (int i = 0; i < _subs.Count; i++)
            {
                if (!_subs[i].Falling && _subs[i].Eaters.Contains(m)) return _subs[i];
            }
            if (_apple != null && _apple.Eater == m) return _apple;

            FoodItem bestSub = null;
            double bestDist = 1e9;
            for (int i = 0; i < _subs.Count; i++)
            {
                FoodItem s = _subs[i];
                if (!s.Falling && s.Eaters.Count < MaxSubEaters)
                {
                    double dist = Hypot(s.X - m.X, s.Y - m.Y);
                    if (dist < bestDist) { bestDist = dist; bestSub = s; }
                }
            }
            if (bestSub != null) return bestSub;

            if (_apple != null && _apple.Eater == null) return _apple;
            return null;
        }

        private bool OnSameSurfaceAsFood(Monster m, Platform p, FoodItem food)
        {
            if (food == null) return false;
            if (food.Plat != null) return SamePlatform(p, food.Plat);
            return p == null && m.Y >= _screenH - 10;
        }

        private void UpdateSubs(double d)
        {
            for (int i = _subs.Count - 1; i >= 0; i--)
            {
                FoodItem sub = _subs[i];
                sub.Sy += (1.0 - sub.Sy) * Math.Min(1.0, 0.2 * d);
                if (sub == _dragSub) continue;

                if (sub.Falling)
                {
                    sub.Vy = Math.Min(13.0, sub.Vy + 0.46 * d);
                    sub.Y += sub.Vy * d;
                    if (sub.Plat != null)
                    {
                        Platform np = RefreshPlatform(sub.Plat);
                        if (np != null)
                        {
                            sub.Plat = np;
                            sub.X = Clamp(np.Left + np.Width * sub.U, 100, _screenW - 100);
                            if (sub.Y >= np.Y)
                            {
                                sub.Y = np.Y;
                                sub.Falling = false;
                                sub.Vy = 0;
                                sub.Sy = 0.72;
                                SpawnCrumbs(sub.X, sub.Y, 6, _subCrumbColors);
                                ResetAllFoodTrackers();
                            }
                        }
                        else
                        {
                            sub.Plat = null;
                        }
                    }

                    if (sub.Plat == null && sub.Y >= _screenH - 4)
                    {
                        sub.Y = _screenH - 4;
                        sub.Falling = false;
                        sub.Vy = 0;
                        sub.Sy = 0.72;
                        SpawnCrumbs(sub.X, sub.Y, 6, _subCrumbColors);
                        ResetAllFoodTrackers();
                    }
                }
                else if (sub.Plat != null)
                {
                    Platform np = RefreshPlatform(sub.Plat);
                    if (np != null)
                    {
                        sub.Plat = np;
                        sub.X = Clamp(np.Left + np.Width * sub.U, 100, _screenW - 100);
                        sub.Y = np.Y;
                    }
                    else if (sub.Y < 12 || sub.Y > _screenH - 8)
                    {
                        ReleaseEaters(sub, 30);
                        _subs.RemoveAt(i);
                        SpawnSub(sub);
                    }
                    else
                    {
                        sub.Plat = null;
                        sub.Falling = true;
                        sub.Vy = 1.0;
                        ReleaseEaters(sub, 35);
                    }
                }
                else
                {
                    sub.Y = _screenH - 4;
                    sub.X = Clamp(sub.X, 100, _screenW - 100);
                }
            }
        }

        private void UpdateApple(double d)
        {
            if (_apple != null)
            {
                _apple.Sc += (1.0 - _apple.Sc) * Math.Min(1.0, 0.18 * d);
                Platform np = RefreshPlatform(_apple.Plat);
                if (np != null)
                {
                    _apple.Plat = np;
                    _apple.X = np.Left + np.Width * _apple.U;
                    _apple.Y = np.Y;
                }
                else
                {
                    int bites = _apple.Bites;
                    Monster eater = _apple.Eater;
                    _apple = null;
                    SpawnApple(bites);
                    if (_apple == null) _appleTimer = 120;
                    if (eater != null && eater.State == "eat" && _subs.Count == 0)
                    {
                        eater.State = "walk";
                        eater.Mood = "happy";
                        eater.Timer = 40;
                    }
                }
            }
            else if (_subs.Count == 0)
            {
                _appleTimer -= d;
                if (_appleTimer <= 0)
                {
                    SpawnApple(0);
                    if (_apple == null) _appleTimer = 180;
                }
            }
        }

        private void SpawnApple(int bites)
        {
            List<Platform> all = new List<Platform>();
            List<Platform> pref = new List<Platform>();
            for (int i = 0; i < _platforms.Count; i++)
            {
                Platform p = _platforms[i];
                if (p.Width >= 56)
                {
                    all.Add(p);
                    if (p.Y >= 0.14 * _screenH && p.Y <= 0.84 * _screenH && p.CenterX >= 0.08 * _screenW && p.CenterX <= 0.92 * _screenW)
                        pref.Add(p);
                }
            }
            List<Platform> pool = pref.Count > 0 ? pref : all;
            if (pool.Count == 0) return;

            Platform chosen = pool[_rng.Next(pool.Count)];
            double u = 0.28 + 0.44 * _rng.NextDouble();
            _apple = new FoodItem
            {
                IsSub = false,
                Plat = chosen,
                U = u,
                X = chosen.Left + chosen.Width * u,
                Y = chosen.Y,
                Bites = bites,
                Sc = 0.05,
                Sy = 1.0,
                Flip = 1.0
            };
            if (_subs.Count == 0) ResetAllFoodTrackers();
        }

        // carry is null for a brand new sandwich, or an existing one that is being respawned with its bites
        private void SpawnSub(FoodItem carry)
        {
            if (_subs.Count >= 15)
            {
                int ri = (_subs[0] == _dragSub && _subs.Count > 1) ? 1 : 0;
                FoodItem oldest = _subs[ri];
                ReleaseEaters(oldest, 30);
                _subs.RemoveAt(ri);
            }

            List<Platform> wide = new List<Platform>();
            List<Platform> mid = new List<Platform>();
            List<Platform> any = new List<Platform>();
            for (int i = 0; i < _platforms.Count; i++)
            {
                Platform p = _platforms[i];
                if (p.Width >= 60)
                {
                    any.Add(p);
                    if (p.Y >= 0.2 * _screenH && p.Y <= 0.86 * _screenH && p.CenterX >= 0.1 * _screenW && p.CenterX <= 0.9 * _screenW)
                    {
                        mid.Add(p);
                        if (p.Width >= 150) wide.Add(p);
                    }
                }
            }

            List<Platform> pool = wide.Count > 0 ? wide : (mid.Count > 0 ? mid : any);
            List<Platform> freePool = new List<Platform>();
            for (int i = 0; i < pool.Count; i++)
            {
                bool hasSub = false;
                for (int s = 0; s < _subs.Count; s++)
                {
                    if (SamePlatform(_subs[s].Plat, pool[i])) { hasSub = true; break; }
                }
                if (!hasSub) freePool.Add(pool[i]);
            }
            if (freePool.Count > 0) pool = freePool;

            Platform chosen = pool.Count > 0 ? pool[_rng.Next(pool.Count)] : null;
            FoodItem newSub;

            if (chosen != null)
            {
                double u = 0.25 + 0.5 * _rng.NextDouble();
                double x = Clamp(chosen.Left + chosen.Width * u, 100, _screenW - 100);
                u = Clamp((x - chosen.Left) / Math.Max(1.0, chosen.Width), 0.05, 0.95);
                newSub = new FoodItem
                {
                    IsSub = true,
                    Plat = chosen,
                    U = u,
                    X = x,
                    Y = -40,
                    Vy = 1.6,
                    Falling = true,
                    Bites = 0,
                    Sc = 1.0,
                    Sy = 1.0,
                    Flip = 1.0
                };
            }
            else
            {
                newSub = new FoodItem
                {
                    IsSub = true,
                    Plat = null,
                    U = 0.5,
                    X = Clamp(_screenW * (0.15 + 0.7 * _rng.NextDouble()), 100, _screenW - 100),
                    Y = -40,
                    Vy = 1.6,
                    Falling = true,
                    Bites = 0,
                    Sc = 1.0,
                    Sy = 1.0,
                    Flip = 1.0
                };
            }
            if (carry != null)
            {
                newSub.Bites = carry.Bites;
                newSub.BitesL = carry.BitesL;
                newSub.ProgR = carry.ProgR;
                newSub.ProgL = carry.ProgL;
            }
            _subs.Add(newSub);
            ResetAllFoodTrackers();
        }

        // ==================== EMBEVERAGE: THE DRINK AND ITS RAMP ====================

        // Sizes are in art units (multiply by DrinkScale for pixels). Everything is measured outwards
        // from the glass towards the side the ramp is on.
        private const double DrinkScale = 1.08;
        private const double StrawTipX = 18, StrawTipY = 50;
        private const double RampGap = 19;             // glass centre to the upright face of the ramp
        private const double RampLen = 146;
        // Hand-drawn outline of the ramp top: distance from the upright face, and height as a share of RampH
        private static readonly double[] RampTopX = { 0, 16, 36, 52, 73, 96, 112, 128, 143, RampLen };
        private static readonly double[] RampTopY = { 0.98, 1.0, 0.975, 0.995, 1.01, 0.77, 0.60, 0.37, 0.07, 0 };
        private const double SipMouthX = 32.8, SipMouthY = 22;   // mouth position on a sipping caterpillar
        private const int MaxDrinksWaiting = 5;
        private const double DrinkNapChance = 0.002;   // per frame at 60 a second, once a sleepy one is due a nap
        private const double ScreenPad = 42;           // half a caterpillar: keeps all of it on the screen

        private void OrderDrink()
        {
            if (_enabled && _drinksWaiting < MaxDrinksWaiting) _drinksWaiting++;
        }

        private void StartDrink()
        {
            // stay clear of the menu when it is open, because it would hide the whole thing
            int side = _rng.NextDouble() < 0.5 ? -1 : 1;
            if (_menuVisible) side = _screenW - _hudRight - 0.5 * _hudPanel.ActualWidth > 0.5 * _screenW ? -1 : 1;

            double fromEdge = Math.Min(0.45 * _screenW, 240 + 180 * _rng.NextDouble());
            _drink = new DrinkScene
            {
                Side = side,
                X = side > 0 ? _screenW - fromEdge : fromEdge,
                Y = -20,
                Vy = 1.6
            };
            _drink.Ground = FindDrinkGround(side);
            _drink.GroundY = DrinkGroundTarget(_drink);
        }

        // The glass needs a surface that runs right up to the screen edge: the taskbar, or else the floor (null)
        private Platform FindDrinkGround(int side)
        {
            Platform best = null;
            for (int i = 0; i < _platforms.Count; i++)
            {
                Platform p = _platforms[i];
                if (p.Y < 0.8 * _screenH || p.Width < 0.5 * _screenW) continue;
                if (side < 0 ? p.Left > 12 : p.Right < _screenW - 12) continue;
                if (best == null || p.Width > best.Width) best = p;
            }
            return best;
        }

        private double DrinkGroundTarget(DrinkScene s) { return s.Ground != null ? s.Ground.Y : _screenH - 4; }

        private Monster FindDrinker(DrinkScene s)
        {
            Monster best = null;
            double bestScore = 1e9;
            for (int i = 0; i < _monsterList.Count; i++)
            {
                Monster m = _monsterList[i];
                if (m.State == "drag") continue;
                double score = Hypot(m.X - s.X, m.Y - s.Y);
                if (m.State == "eat" || m.State == "sleep" || m.State == "cry") score += 3000;   // busy ones only if they must
                if (score < bestScore) { bestScore = score; best = m; }
            }
            return best;
        }

        // Height of the ramp at x, 0 when x is not on it
        private static double RampHeightAt(DrinkScene s, double x)
        {
            double q = (x - s.RampX) * s.Side / DrinkScale;
            if (q < 0 || q >= RampLen) return 0;
            int i = 1;
            while (q > RampTopX[i]) i++;
            double f = (q - RampTopX[i - 1]) / (RampTopX[i] - RampTopX[i - 1]);
            return s.RampH * (RampTopY[i - 1] + (RampTopY[i] - RampTopY[i - 1]) * f);
        }

        private void UpdateDrink(double d)
        {
            if (_drink == null)
            {
                if (_drinksWaiting == 0) return;
                _drinksWaiting--;
                StartDrink();
            }

            DrinkScene s = _drink;
            s.MoveSpd = 0;
            s.Sy += (1.0 - s.Sy) * Math.Min(1.0, 0.2 * d);

            Platform ground = RefreshPlatform(s.Ground);
            s.Ground = ground ?? FindDrinkGround(s.Side);
            s.GroundY += (DrinkGroundTarget(s) - s.GroundY) * Math.Min(1.0, 0.3 * d);

            if (s.Phase == DrinkPhase.Falling)
            {
                s.Vy = Math.Min(13.0, s.Vy + 0.46 * d);
                s.Y += s.Vy * d;
                if (s.Y < s.GroundY) return;
                s.Y = s.GroundY;
                s.Sy = 0.82;
                SpawnCrumbs(s.X, s.Y - 50 * DrinkScale, s.Vy > 5 ? 8 : 3, _drinkDropColors);
                if (s.Vy > 5) { s.Vy *= -0.3; return; }
                s.Phase = DrinkPhase.Fetch;
            }
            s.Y = s.GroundY;

            // anyone asleep where the ramp is gets woken up
            for (int i = 0; i < _monsterList.Count; i++)
            {
                Monster o = _monsterList[i];
                if (o.State != "sleep" || !TouchesRamp(o)) continue;
                o.State = "walk";
                o.Mood = "happy";
                o.Timer = 40;
                o.SleepCd = 240;
            }

            if (s.Drinker == null)
            {
                s.Engaged = false;
                s.Drinker = FindDrinker(s);
                if (s.Drinker == null) return;     // nobody about: the drink waits
            }

            Monster m = s.Drinker;
            double ms = 1.08 * m.SizeScale;

            // the flat top is just high enough for this caterpillar's mouth to meet the straw
            double rampH = StrawTipY - SipMouthY * ms / DrinkScale;
            s.RampH = s.RampOut ? s.RampH + (rampH - s.RampH) * Math.Min(1.0, 0.1 * d) : rampH;

            if (m.State != "drink" && !TryStartDrinking(s, m, d)) return;
            if (TraitInterrupts(s, m, d)) return;
            UpdateDrinker(s, m, ms, d);
        }

        // Brings the drinker (back) to the drink once it is free, and takes over from its normal behaviour there.
        // The scene itself remembers how far things got, so it carries on from where it stopped.
        private bool TryStartDrinking(DrinkScene s, Monster m, double d)
        {
            bool shy = m.Has(TraitFlags.FleesMouse);
            if (s.Napping)
            {
                if (m.State == "sleep" && !(shy && CursorDistance(m) < FleeRadius(m))) return false;
                s.Napping = false;
                if (m.State == "sleep" || m.State == "idle" || m.State == "walk")
                {
                    m.State = "drink";      // woke up where it was
                    return true;
                }
            }

            s.Engaged = false;
            if (m.State == "drag" || m.State == "jump" || m.State == "cry" || m.State == "sleep") return false;
            if (shy && m.FearT > 0) return false;
            if (s.BreakT > 0) { s.BreakT -= d; return false; }

            ReleaseFromFood(m);
            if (Math.Abs(m.Y - s.GroundY) > 110)
            {
                LaunchJump(m, s.Ground ?? MakeFloorPlatform(), m.X, s.GroundY, m.Has(TraitFlags.Bouncy));
                return false;
            }
            m.State = "drink";
            m.Mood = "pleased";
            m.Plat = null;
            m.Target = null;
            m.RouteHop = null;
            m.LookDown = false;
            m.FearT = 0;
            return true;
        }

        private bool TouchesRamp(Monster m)
        {
            if (_drink == null || !_drink.RampOut || m.Y < _drink.GroundY - 60) return false;
            double q = (m.X - _drink.RampX) * _drink.Side;       // distance outwards from the upright face
            double body = 40 * 1.08 * m.SizeScale;
            return q > -body && q < RampLen * DrinkScale + body;
        }

        private static double FleeRadius(Monster m) { return m.Has(TraitFlags.CursorBuddy) ? 110.0 : 140.0; }

        private double CursorDistance(Monster m)
        {
            return _mouseActive ? Hypot(m.X - _mouseX, (m.Y - 22 * m.SizeScale) - _mouseY) : 1e9;
        }

        // A drinking caterpillar is still itself: shy ones bolt from the cursor, sleepy ones doze off, clumsy
        // ones fall off the ramp and cursor lovers nip off for a visit. Returns true if it stopped what it was doing.
        private bool TraitInterrupts(DrinkScene s, Monster m, double d)
        {
            if (s.Phase == DrinkPhase.Hop || m.X < ScreenPad || m.X > _screenW - ScreenPad) return false;

            if (m.Has(TraitFlags.FleesMouse) && CursorDistance(m) < FleeRadius(m))
            {
                LeaveDrink(s, m, m.X + (m.X >= _mouseX ? 90 : -90));
                m.FearT = 26;
                m.Mood = "meh";
                return true;
            }

            // no likelier than on any other walk, and never on or against the ramp
            if (m.Has(TraitFlags.Sleepy) && m.SleepCd <= 0 && !TouchesRamp(m) && _rng.NextDouble() < DrinkNapChance * d)
            {
                s.Napping = true;
                StartNap(m);
                return true;
            }

            if (m.Has(TraitFlags.Clumsy) && !s.Tripped && s.Phase == DrinkPhase.Climb && s.Engaged &&
                RampHeightAt(s, m.X) > 0.6 * s.RampH && _rng.NextDouble() < 0.03 * d)
            {
                s.Tripped = true;
                s.Engaged = false;
                TripOffLedge(m);
                return true;
            }

            if (m.Has(TraitFlags.CursorBuddy) && s.Phase == DrinkPhase.Sip && s.Breaks < 2 && _mouseActive &&
                s.Level < 0.7 - 0.35 * s.Breaks && s.Level > 0 && CursorDistance(m) > 280)
            {
                s.Breaks++;
                s.BreakT = 240;
                LeaveDrink(s, m, m.X + (_mouseX >= m.X ? 60 : -60));
                return true;
            }
            return false;
        }

        // Hands the drinker back to its normal behaviour, hopping down first if it is up on the ramp
        private void LeaveDrink(DrinkScene s, Monster m, double x)
        {
            s.Engaged = false;
            m.Rot = 0;
            if (s.GroundY - m.Y > 6)
            {
                LaunchJump(m, s.Ground ?? MakeFloorPlatform(), x, s.GroundY, false);
                return;
            }
            m.State = "walk";
            m.Timer = 45;
            m.Plat = s.Ground;
        }

        private void UpdateDrinker(DrinkScene s, Monster m, double ms, double d)
        {
            int side = s.Side;
            double edge = side > 0 ? _screenW : 0;
            double pace = GetWalkMultiplier(m, true);
            double pushSpd = 1.35 * pace;
            double behindRamp = side * (RampLen * DrinkScale + 20 * ms);   // from the ramp face to a caterpillar pushing it
            double tilt = 0;
            bool onRamp = false;

            m.Mood = "pleased";
            m.FeetOnFloor = false;

            switch (s.Phase)
            {
                case DrinkPhase.Fetch:
                    s.RampX = edge + side * 12;
                    if (!WalkDrinker(s, m, s.RampX + behindRamp, pace, d)) break;
                    s.T += d;
                    if (s.T > 20) SetDrinkPhase(s, DrinkPhase.PushRamp, true);
                    break;

                case DrinkPhase.PushRamp:
                    s.RampOut = true;
                    if (!s.Engaged)
                    {
                        s.Engaged = WalkDrinker(s, m, s.RampX + behindRamp, pace, d);
                        break;
                    }
                    double restX = s.X + side * RampGap * DrinkScale;
                    double left = Math.Abs(restX - s.RampX);
                    s.MoveSpd = pushSpd;
                    s.RampX -= side * Math.Min(left, pushSpd * d);
                    m.X = s.RampX + behindRamp;
                    m.Dir = -side;
                    tilt = -side * 0.13;                       // head down, shoving
                    m.FeetOnFloor = true;
                    if (left <= pushSpd * d)
                    {
                        s.Sy = 0.95;
                        SetDrinkPhase(s, DrinkPhase.Climb, true);
                    }
                    break;

                case DrinkPhase.Climb:
                    if (!s.Engaged)
                    {
                        s.Engaged = WalkDrinker(s, m, s.RampX + behindRamp, pace, d);
                        break;
                    }
                    onRamp = true;
                    if (WalkDrinker(s, m, s.X + side * (StrawTipX * DrinkScale + SipMouthX * ms), (m.Has(TraitFlags.Climber) ? 1.2 : 0.7) * pace, d))
                        SetDrinkPhase(s, DrinkPhase.Sip, true);
                    break;

                case DrinkPhase.Sip:
                    if (!s.Engaged) { SetDrinkPhase(s, DrinkPhase.Climb, false); break; }
                    onRamp = true;
                    m.Dir = -side;
                    if (s.Level > 0)
                    {
                        m.Mood = "sip";
                        double gulp = 1.0 + 0.8 * Math.Sin(0.2 * _tickCount);
                        s.Level = Math.Max(0, s.Level - gulp * d / (m.Has(TraitFlags.Foodie) ? 190.0 : 280.0));
                        m.Sy = 1.0 + 0.03 * Math.Sin(0.2 * _tickCount);
                        break;
                    }
                    s.T += d;                                  // a moment to enjoy it, or to cry that it is gone
                    bool upset = m.Has(TraitFlags.Crybaby);
                    if (upset)
                    {
                        m.Mood = "sad";
                        m.TearCd -= d;
                        if (m.TearCd <= 0) SpawnTear(m);
                    }
                    if (s.T > (upset ? 130 : 45))
                    {
                        m.Sy = 1.16;
                        SetDrinkPhase(s, DrinkPhase.Hop, true);
                    }
                    break;

                case DrinkPhase.Hop:
                    if (!s.Engaged) { SetDrinkPhase(s, DrinkPhase.PushRampAway, false); break; }
                    bool floaty = m.Has(TraitFlags.CloudHopper);
                    s.T += d / (floaty ? 95.0 : m.Has(TraitFlags.Zoomy) ? 36.0 : m.Has(TraitFlags.Slow) ? 70.0 : 48.0);
                    double t = Math.Min(1.0, s.T);
                    double fromX = side * (StrawTipX * DrinkScale + SipMouthX * ms);
                    m.X = s.X + fromX + (-side * 76 - fromX) * t;
                    m.Y = s.GroundY - s.RampH * DrinkScale * (1 - t) - (floaty ? 460 : 300) * t * (1 - t);
                    m.Rot = 0;
                    if (t >= 1.0)
                    {
                        m.Sy = 0.78;
                        SetDrinkPhase(s, DrinkPhase.PushRampAway, false);
                        if (m.Has(TraitFlags.Bouncy))
                            LaunchJump(m, s.Ground ?? MakeFloorPlatform(), m.X - side * 24, s.GroundY, true);
                    }
                    return;

                case DrinkPhase.PushRampAway:
                    double faceX = -side * 36.5 * ms;          // head against the upright face
                    if (!s.Engaged)
                    {
                        s.Engaged = WalkDrinker(s, m, s.RampX + faceX, pace, d);
                        break;
                    }
                    s.MoveSpd = pushSpd;
                    s.RampX += side * pushSpd * d;
                    m.X = StayInView(s.RampX + faceX, ms);
                    m.Dir = side;
                    tilt = side * 0.08;
                    m.FeetOnFloor = true;
                    if ((s.RampX - edge) * side > 4)
                    {
                        s.RampOut = false;
                        SetDrinkPhase(s, DrinkPhase.PushOut, false);
                    }
                    break;

                case DrinkPhase.PushOut:
                    double pushX = -side * (12 * DrinkScale + 36.5 * ms);
                    if (!s.Engaged)
                    {
                        s.Engaged = WalkDrinker(s, m, s.X + pushX, pace, d);
                        break;
                    }
                    s.MoveSpd = pushSpd;
                    s.X += side * pushSpd * d;
                    m.X = StayInView(s.X + pushX, ms);
                    m.Dir = side;
                    if ((s.X - edge) * side > 24 * DrinkScale)
                    {
                        _drink = null;
                        m.State = "idle";
                        m.Timer = 55;
                        m.Rot = 0;
                        m.Plat = s.Ground;
                        m.Y = DrinkGroundTarget(s);
                        return;
                    }
                    break;
            }

            // stand on whatever is underfoot, leaning with the slope
            double y = s.GroundY;
            if (onRamp)
            {
                double reach = 26 * ms;
                double hl = RampHeightAt(s, m.X - reach);
                double hr = RampHeightAt(s, m.X + reach);
                y -= Math.Max(0.5 * (hl + hr), RampHeightAt(s, m.X)) * DrinkScale;
                tilt = Math.Atan2((hl - hr) * DrinkScale, 2 * reach);
            }
            double ease = Math.Min(1.0, 0.35 * d);
            m.Y += (y - m.Y) * ease;
            m.Rot += (tilt - m.Rot) * ease;
        }

        // The last shove sends things over the edge; the caterpillar itself stops with its whole body on the screen
        private double StayInView(double x, double ms)
        {
            return Clamp(x, 42 * ms, _screenW - 42 * ms);
        }

        private static void SetDrinkPhase(DrinkScene s, DrinkPhase phase, bool engaged)
        {
            s.Phase = phase;
            s.Engaged = engaged;
            s.T = 0;
        }

        // Walks the drinker towards x (which may be off the screen), hurrying when it is far; true once it is there
        private static bool WalkDrinker(DrinkScene s, Monster m, double x, double pace, double d)
        {
            double dx = x - m.X;
            double dist = Math.Abs(dx);
            if (dist < 0.5) return true;
            m.Dir = dx > 0 ? 1 : -1;
            s.MoveSpd = 1.8 * pace * Clamp(dist / 300.0, 1.0, 2.4);
            double step = s.MoveSpd * d;
            m.X = step >= dist ? x : m.X + m.Dir * step;
            return step >= dist;
        }

        private void ResetAllFoodTrackers()
        {
            for (int i = 0; i < _monsterList.Count; i++)
            {
                Monster m = _monsterList[i];
                m.FoodT = 0;
                m.FetchCd = 0;
                m.RouteHop = null;
                if (m.Has(TraitFlags.Foodie) && m.State == "sleep")
                {
                    m.State = "walk";
                    m.Mood = "pleased";
                    m.Sy = 1.14;
                    m.Timer = 40;
                    m.SleepCd = 240;
                }
            }
        }

        private double GetWalkMultiplier(Monster m, bool hasFood)
        {
            double mult = 1.0;
            bool slow = m.Has(TraitFlags.Slow) && !(m.FearT > 0);
            bool zoom = m.Has(TraitFlags.Zoomy);
            if (slow && zoom) mult *= 1.05;
            else if (slow) mult *= 0.58;
            else if (zoom) mult *= 1.62;

            if (m.Has(TraitFlags.Foodie) && hasFood) mult *= 1.50;
            if (m.Has(TraitFlags.CursorBuddy)) mult *= 1.15;
            if (m.Has(TraitFlags.Child)) mult *= 1.12;
            return mult;
        }

        private double GetJumpGravity(Monster m, bool fleeing)
        {
            double g = 0.42;
            bool slow = m.Has(TraitFlags.Slow) && !fleeing && !(m.FearT > 0);
            bool floaty = m.Has(TraitFlags.CloudHopper);
            bool zoomy = m.Has(TraitFlags.Zoomy);

            if (slow && floaty) g = 0.13;
            else if (slow) g = 0.16;
            else if (floaty) g = 0.18;

            if (zoomy) g = slow || floaty ? Math.Min(0.34, g * 1.45) : 0.54;
            return g;
        }

        private void SpawnSparkles(Monster m, double d)
        {
            if (!m.Has(TraitFlags.Sparkly)) return;
            m.SparkleCd -= d;
            if (m.SparkleCd > 0) return;

            bool activeMove = (m.State == "jump" || m.State == "drag");
            bool walking = (m.State == "walk" || m.State == "drink");
            m.SparkleCd = activeMove ? 2.6 : (walking ? 5.2 : 13.0);

            int count = activeMove ? 2 : 1;
            double sc = m.SizeScale;
            for (int k = 0; k < count; k++)
            {
                bool isStar = _rng.NextDouble() < 0.65;
                Color col = _rng.NextDouble() < 0.35
                    ? m.Preset.BodyColor
                    : _sparkleGoldColors[_rng.Next(_sparkleGoldColors.Length)];

                _particles.Add(new Particle
                {
                    Kind = 3,
                    SubKind = isStar ? 0 : 1,
                    X = m.X + (44 * _rng.NextDouble() - 22) * sc,
                    Y = m.Y - (6 + 34 * _rng.NextDouble()) * sc,
                    Vx = (_rng.NextDouble() - 0.5) * (activeMove ? 0.9 : 0.45),
                    Vy = -0.35 - 0.55 * _rng.NextDouble(),
                    Life = 32 + _rng.Next(22),
                    MaxLife = 54,
                    Phase = 6.283 * _rng.NextDouble(),
                    Size = isStar ? (4.5 + 3.8 * _rng.NextDouble()) : (2.2 + 1.8 * _rng.NextDouble()),
                    Rot = _rng.NextDouble() * Math.PI,
                    RotSpd = (_rng.NextDouble() - 0.5) * 0.08,
                    Color = col
                });
            }
        }

        private void UpdateMonster(Monster m, double d)
        {
            if (m.FetchCd > 0) m.FetchCd -= d;
            if (m.Has(TraitFlags.Sleepy) && m.SleepCd > 0 && m.State != "sleep") m.SleepCd -= d;

            SpawnSparkles(m, d);

            FoodItem food = GetActiveFood(m);
            if (food != null && m.State != "eat") m.FoodT += d;
            else if (food == null) { m.FoodT = 0; m.RouteHop = null; }

            m.Sy += (1.0 - m.Sy) * Math.Min(1.0, 0.18 * d);

            if (m.State == "drink")
            {
                // UpdateDrink moves it; only its legs are left to do here
                AnimateLegs(m, d, _drink != null ? _drink.MoveSpd : 0);
                return;
            }

            double mdx = m.X - _mouseX;
            double mdy = (m.Y - 22 * m.SizeScale) - _mouseY;
            double mdist = _mouseActive ? Hypot(mdx, mdy) : 1e9;

            double fleeRadius = FleeRadius(m);
            double followMinDist = m.Has(TraitFlags.FleesMouse) ? 200.0 : 95.0;

            if (m.Has(TraitFlags.FleesMouse) && m.State != "drag")
            {
                if (mdist < fleeRadius)
                {
                    m.FearT = 26;
                    if (m.State == "sleep")
                    {
                        m.State = "walk";
                        m.Mood = "meh";
                        m.Sy = 1.16;
                        m.Timer = 45;
                        m.SleepCd = 240;
                    }
                    else if (m.State == "idle" || m.State == "cry")
                    {
                        m.State = "walk";
                        m.Mood = "meh";
                        m.Timer = 45;
                    }
                    else if (m.State == "eat" && mdist < fleeRadius - 30)
                    {
                        ReleaseFromFood(m);
                        m.State = "walk";
                        m.Mood = "meh";
                        m.Timer = 45;
                    }
                }
                else if (m.FearT > 0)
                {
                    m.FearT -= d;
                }
            }

            if (m.Has(TraitFlags.CursorBuddy) && m.State == "sleep" && _mouseActive && mdist > 280)
            {
                m.State = "walk";
                m.Mood = "pleased";
                m.Sy = 1.12;
                m.Timer = 40;
                m.SleepCd = 240;
            }

            if (m.Plat != null)
            {
                Platform np = RefreshPlatform(m.Plat);
                if (np != null)
                {
                    if (!ReferenceEquals(np, m.Plat)) CarryWithPlatform(m, m.Plat, np);
                    m.Plat = np;
                    if (m.X < np.Left - 10 || m.X > np.Right + 10)
                    {
                        m.Plat = null;
                        m.RouteHop = null;
                        if (!TryRandomJump(m, m.Y > 0.6 * _screenH, false))
                        {
                            m.State = "jump";
                            m.JumpGrav = GetJumpGravity(m, false);
                            m.Mood = "meh";
                            m.Vy = 0;
                            m.FallStartY = m.Y;
                            m.AirT = 0;
                        }
                    }
                    else
                    {
                        m.Y = np.Y;
                    }
                }
                else
                {
                    m.Plat = null;
                    m.RouteHop = null;
                    if (!TryRandomJump(m, m.Y > 0.6 * _screenH, false))
                    {
                        m.State = "jump";
                        m.JumpGrav = GetJumpGravity(m, false);
                        m.Mood = "meh";
                        m.Vy = 0;
                        m.FallStartY = m.Y;
                        m.AirT = 0;
                    }
                }
            }

            double moveSpd = 0;

            if (m.State == "drag")
            {
                _dragVx *= Math.Pow(0.8, d);
                _dragVy *= Math.Pow(0.8, d);
                m.Mood = "meh";
                m.LookDown = true;
                double tgtRot = Clamp(-0.035 * _dragVx, -0.45, 0.45) + 0.07 * Math.Sin(0.55 * _tickCount);
                m.Rot += (tgtRot - m.Rot) * Math.Min(1.0, 0.25 * d);
            }
            else if (m.State == "sleep")
            {
                m.Rot *= Math.Pow(0.8, d);
                m.Mood = "sleep";
                m.LookDown = false;
                m.Timer -= d;
                m.ZTimer -= d;
                if (m.ZTimer <= 0)
                {
                    m.ZTimer = 44 + _rng.Next(24);
                    double sc = m.SizeScale;
                    _particles.Add(new Particle
                    {
                        Kind = 2,
                        X = m.X + (m.Dir == -1 ? -30 : 30) * sc,
                        Y = m.Y - 38 * sc,
                        Vx = m.Dir == -1 ? -0.25 : 0.25,
                        Vy = -0.48,
                        Life = 88,
                        MaxLife = 88,
                        Phase = 6.283 * _rng.NextDouble(),
                        Size = 11 + _rng.Next(4)
                    });
                }
                if (m.Timer <= 0)
                {
                    m.State = "idle";
                    m.Mood = "happy";
                    m.Timer = 35;
                    m.Sy = 1.12;
                    m.SleepCd = m.Has(TraitFlags.Zoomy) ? (520 + _rng.Next(420)) : (360 + _rng.Next(420));
                }
            }
            else if (m.State == "eat")
            {
                bool canEat = food != null && OnSameSurfaceAsFood(m, m.Plat, food) &&
                              (food.IsSub ? food.Eaters.Contains(m) : (food.Eater == null || food.Eater == m));
                if (canEat && food.IsSub)
                {
                    // Sandwich: up to two caterpillars share it, one at each end, each working on its own end
                    m.Rot *= Math.Pow(0.8, d);
                    int sd = m.EatSide != 0 ? m.EatSide : (m.X < food.X ? -1 : 1);
                    m.Dir = -sd;
                    m.Mood = "eat";
                    m.LookDown = false;

                    double eatPosX = GetEatStandX(m, food, sd);
                    double dx = eatPosX - m.X;
                    if (Math.Abs(dx) > 1.5)
                    {
                        moveSpd = (m.Has(TraitFlags.Slow) && !m.Has(TraitFlags.Zoomy)) ? 0.8 : 1.35;
                        double step = Math.Min(Math.Abs(dx), moveSpd * d);
                        m.X += (dx > 0 ? 1 : -1) * step;
                        m.Y = m.Plat != null ? m.Plat.Y : _screenH - 4;
                    }

                    double eatRate = m.Has(TraitFlags.Foodie) ? 1.45 : 1.0;
                    double prevT = m.EatT;
                    m.EatT += d * eatRate;
                    if (sd > 0) food.ProgR = m.EatT; else food.ProgL = m.EatT;

                    bool finished = false;
                    for (int b = 0; b < 4; b++)
                    {
                        if (prevT < SubBiteTimes[b] && m.EatT >= SubBiteTimes[b])
                        {
                            if (sd > 0) { if (food.Bites < b + 1) food.Bites = b + 1; }
                            else if (food.BitesL < b + 1) food.BitesL = b + 1;
                            m.Sy = m.Has(TraitFlags.Foodie) ? 0.82 : 0.88;
                            SpawnCrumbs(food.X + sd * SubBiteCutX[b], food.Y - 16, 7, _subCrumbColors);
                            if (SubRemaining(food) <= SubMinRemaining) finished = true;
                        }
                    }
                    if (m.EatT >= SubBiteTimes[4]) finished = true;
                    if (finished) FinishSub(food);
                }
                else if (canEat)
                {
                    // Apple: one caterpillar at a time, as before
                    food.Eater = m;
                    m.Rot *= Math.Pow(0.8, d);
                    int sd = m.EatSide != 0 ? m.EatSide : (m.X < food.X ? -1 : 1);
                    m.Dir = -sd;
                    food.Flip = sd;
                    m.Mood = "eat";
                    m.LookDown = false;

                    double eatPosX = GetEatStandX(m, food, sd);
                    double dx = eatPosX - m.X;
                    if (Math.Abs(dx) > 1.5)
                    {
                        moveSpd = (m.Has(TraitFlags.Slow) && !m.Has(TraitFlags.Zoomy)) ? 0.8 : 1.35;
                        double step = Math.Min(Math.Abs(dx), moveSpd * d);
                        m.X += (dx > 0 ? 1 : -1) * step;
                        m.Y = m.Plat != null ? m.Plat.Y : _screenH - 4;
                    }

                    double eatRate = m.Has(TraitFlags.Foodie) ? 1.45 : 1.0;
                    double prevT = m.EatT;
                    m.EatT += d * eatRate;

                    if (prevT < 40 && m.EatT >= 40)
                    {
                        food.Bites = 1;
                        m.Sy = 0.9;
                        SpawnCrumbs(food.X, food.Y, 5, _appleCrumbColors);
                    }
                    else if (prevT < 115 && m.EatT >= 115)
                    {
                        food.Bites = 2;
                        m.Sy = 0.9;
                        SpawnCrumbs(food.X, food.Y, 5, _appleCrumbColors);
                    }
                    else if (m.EatT >= 185)
                    {
                        SpawnCrumbs(food.X, food.Y, 7, _appleCrumbColors);
                        _apple = null;
                        ResetAllFoodTrackers();
                        _appleTimer = 2400 + _rng.Next(2000);
                        m.State = "idle";
                        m.Mood = "pleased";
                        m.Timer = 55;
                        m.Sy = 1.1;
                    }
                }
                else
                {
                    ReleaseFromFood(m);
                    m.State = "walk";
                    m.Mood = "happy";
                    m.Timer = 40;
                }
            }
            else if (m.State == "walk")
            {
                m.Rot *= Math.Pow(0.8, d);
                double mult = GetWalkMultiplier(m, food != null);
                Platform plat = m.Plat;

                if (m.Has(TraitFlags.FleesMouse) && m.FearT > 0)
                {
                    int fd = Math.Abs(m.X - _mouseX) < 4 ? m.Dir : (m.X >= _mouseX ? 1 : -1);
                    m.Dir = fd;
                    m.Mood = "meh";
                    m.LookDown = false;
                    moveSpd = 2.75 * GetFleeBoost(mdist, fleeRadius);
                    m.X += fd * moveSpd * d;

                    if (plat != null)
                    {
                        m.Y = plat.Y;
                        double margin = Math.Min(22, 0.32 * plat.Width);
                        bool atEdge = (fd == -1 && m.X <= plat.Left + margin) || (fd == 1 && m.X >= plat.Right - margin);
                        bool atWall = (fd == -1 && m.X <= ScreenPad) || (fd == 1 && m.X >= _screenW - ScreenPad);
                        Platform adj = atEdge ? FindAdjacentPlatform(plat, fd) : null;
                        if (adj != null)
                        {
                            m.Plat = adj;
                            m.X = Clamp(m.X, adj.Left + 4, adj.Right - 4);
                            m.Y = adj.Y;
                            RememberPlatform(m, adj.Id);
                        }
                        else if (atEdge || atWall)
                        {
                            if (!TryRandomJump(m, m.Y > 0.6 * _screenH, true))
                            {
                                if (atWall)
                                {
                                    m.X = Clamp(m.X, ScreenPad, _screenW - ScreenPad);
                                }
                                else
                                {
                                    m.FromPlatId = plat.Id;
                                    m.Plat = null;
                                    m.Target = null;
                                    m.RouteHop = null;
                                    m.ToFloor = false;
                                    m.IsBounceHop = false;
                                    m.State = "jump";
                                    m.JumpGrav = 0.42;
                                    m.Trip = false;
                                    m.Mood = "meh";
                                    m.Vx = 3.4 * fd;
                                    m.Vy = -5.2;
                                    m.FallStartY = m.Y;
                                    m.AirT = 0;
                                }
                            }
                        }
                    }
                    else
                    {
                        m.Y = _screenH - 4;
                        if (m.X <= ScreenPad + 2 || m.X >= _screenW - ScreenPad - 2 || (mdist < 90 && _platforms.Count > 0))
                        {
                            m.X = Clamp(m.X, ScreenPad, _screenW - ScreenPad);
                            TryRandomJump(m, true, true);
                        }
                    }
                }
                else if (food != null && OnSameSurfaceAsFood(m, plat, food))
                {
                    int sd;
                    double tx = GetEatStandX(m, food, 0, out sd);
                    double dx = tx - m.X;
                    if (Math.Abs(dx) <= 6)
                    {
                        m.X = tx;
                        m.Y = plat != null ? plat.Y : _screenH - 4;
                        m.State = "eat";
                        m.Mood = "eat";
                        m.EatSide = sd;
                        m.Dir = -sd;
                        m.LookDown = false;
                        if (food.IsSub)
                        {
                            // carry on from where the last caterpillar stopped at this end of the sandwich
                            m.EatT = sd > 0 ? food.ProgR : food.ProgL;
                            food.Eaters.Add(m);
                        }
                        else
                        {
                            m.EatT = 0;
                            food.Flip = sd;
                            food.Eater = m;
                        }
                    }
                    else
                    {
                        m.Dir = dx > 0 ? 1 : -1;
                        m.Mood = "pleased";
                        m.LookDown = false;
                        moveSpd = 1.8 * mult;
                        m.X += m.Dir * Math.Min(Math.Abs(dx), moveSpd * d);
                        m.Y = plat != null ? plat.Y : _screenH - 4;
                    }
                }
                else if (food != null)
                {
                    if (plat != null)
                    {
                        if (m.RouteHop == null || (!m.RouteHop.IsFloor && (SamePlatform(m.RouteHop, plat) || RefreshPlatform(m.RouteHop) == null)))
                            m.RouteHop = ComputeNextHopToPoint(m, food.X, food.Y, food.Plat);

                        Platform hop = m.RouteHop ?? food.Plat ?? MakeFloorPlatform();
                        double goalX = (hop.IsFloor || SamePlatform(hop, food.Plat)) ? food.X : hop.CenterX;
                        double pad = Math.Min(20, 0.28 * plat.Width);
                        double standX = goalX < plat.Left ? plat.Left + pad : (goalX > plat.Right ? plat.Right - pad : Clamp(goalX, plat.Left + pad, plat.Right - pad));
                        double dx = standX - m.X;
                        int dir = dx >= 0 ? 1 : -1;

                        Platform adj = Math.Abs(dx) < 36 ? FindAdjacentPlatform(plat, dir) : null;
                        if (adj != null && ((dir == -1 && goalX < plat.Left) || (dir == 1 && goalX > plat.Right)))
                        {
                            m.Dir = dir;
                            m.Mood = "pleased";
                            m.LookDown = false;
                            moveSpd = 1.7 * mult;
                            m.X += dir * moveSpd * d;
                            m.Y = plat.Y;
                            if ((dir == -1 && m.X <= plat.Left) || (dir == 1 && m.X >= plat.Right))
                            {
                                m.Plat = adj;
                                m.X = Clamp(m.X, adj.Left + 4, adj.Right - 4);
                                m.Y = adj.Y;
                                m.RouteHop = null;
                            }
                        }
                        else if (Math.Abs(dx) <= 10 && m.FetchCd <= 0)
                        {
                            JumpToPlatform(m, hop, food);
                        }
                        else
                        {
                            m.Dir = dir;
                            m.Mood = "pleased";
                            m.LookDown = false;
                            moveSpd = Math.Abs(dx) > 1 ? 1.7 * mult : 0;
                            m.X += dir * Math.Min(Math.Abs(dx), moveSpd * d);
                            m.Y = plat.Y;
                        }
                    }
                    else
                    {
                        if (m.FetchCd <= 0)
                        {
                            Platform hop = ComputeNextHopToPoint(m, food.X, food.Y, food.Plat);
                            JumpToPlatform(m, hop, food);
                        }
                    }
                }
                else if (m.Has(TraitFlags.CursorBuddy) && _mouseActive && mdist > followMinDist)
                {
                    Platform cursorPlat = FindPlatformNearPoint(_mouseX, _mouseY + 10);
                    double standOffset = m.Has(TraitFlags.FleesMouse) ? 145.0 : 55.0;
                    if (plat != null && cursorPlat != null && SamePlatform(plat, cursorPlat))
                    {
                        double desiredX = Clamp(_mouseX + (m.X < _mouseX ? -standOffset : standOffset), plat.Left + 18, plat.Right - 18);
                        double dx = desiredX - m.X;
                        if (Math.Abs(dx) <= 10)
                        {
                            m.Dir = _mouseX >= m.X ? 1 : -1;
                            m.State = "idle";
                            m.Mood = "pleased";
                            m.Timer = 45;
                        }
                        else
                        {
                            m.Dir = dx > 0 ? 1 : -1;
                            m.Mood = "pleased";
                            m.LookDown = false;
                            moveSpd = 1.65 * mult;
                            m.X += m.Dir * Math.Min(Math.Abs(dx), moveSpd * d);
                            m.Y = plat.Y;
                        }
                    }
                    else if (m.FetchCd <= 0)
                    {
                        Platform hop = ComputeNextHopToPoint(m, _mouseX, _mouseY + 12, cursorPlat);
                        if (hop != null && !SamePlatform(hop, plat))
                        {
                            if (plat != null)
                            {
                                double pad = Math.Min(20, 0.28 * plat.Width);
                                double sx = Clamp(hop.CenterX, plat.Left + pad, plat.Right - pad);
                                double dx = sx - m.X;
                                if (Math.Abs(dx) <= 14)
                                {
                                    JumpToPlatform(m, hop, null);
                                }
                                else
                                {
                                    m.Dir = dx > 0 ? 1 : -1;
                                    m.Mood = "pleased";
                                    moveSpd = 1.6 * mult;
                                    m.X += m.Dir * Math.Min(Math.Abs(dx), moveSpd * d);
                                    m.Y = plat.Y;
                                }
                            }
                            else
                            {
                                JumpToPlatform(m, hop, null);
                            }
                        }
                        else
                        {
                            WalkNormally(m, plat, d, mult, out moveSpd);
                        }
                    }
                    else
                    {
                        WalkNormally(m, plat, d, mult, out moveSpd);
                    }
                }
                else
                {
                    WalkNormally(m, plat, d, mult, out moveSpd);
                }
            }
            else if (m.State == "idle")
            {
                m.Timer -= d;
                m.Rot *= Math.Pow(0.8, d);
                Platform plat = m.Plat;

                if (food != null && m.FetchCd <= 0)
                {
                    if (plat != null || food.Plat == null)
                    {
                        m.State = "walk";
                        m.Timer = 35;
                    }
                    else
                    {
                        JumpToPlatform(m, ComputeNextHopToPoint(m, food.X, food.Y, food.Plat), food);
                    }
                }

                if (m.State == "idle" && plat != null)
                {
                    double pad = Math.Min(22, 0.32 * plat.Width);
                    double distEdge = m.Dir == -1 ? (m.X - plat.Left - pad) : (plat.Right - m.X - pad);
                    bool atScreenEdge = (m.Dir == -1 && plat.Left <= 12) || (m.Dir == 1 && plat.Right >= _screenW - 12);
                    double edgeWarn = Math.Min(40, Math.Max(16, 0.32 * (plat.Width - 2 * pad)));
                    bool fearless = m.Has(TraitFlags.Fearless) || m.Has(TraitFlags.CloudHopper);

                    if (!fearless && distEdge < edgeWarn && !atScreenEdge && FindAdjacentPlatform(plat, m.Dir) == null)
                    {
                        m.Mood = "meh";
                        m.LookDown = true;
                    }
                    else
                    {
                        m.LookDown = false;
                        if (m.Mood == "meh" || m.Mood == "sad" || m.Mood == "eat" || m.Mood == "sleep")
                            m.Mood = _rng.NextDouble() < 0.35 ? "pleased" : "happy";
                    }
                }

                if (m.State == "idle" && m.Timer <= 0)
                {
                    if (m.Has(TraitFlags.Sleepy) && m.SleepCd <= 0 && food == null && _rng.NextDouble() < 0.5)
                    {
                        StartNap(m);
                    }
                    else if (_rng.NextDouble() < 0.62 && TryRandomJump(m, m.Plat == null || m.Y > 0.76 * _screenH, false))
                    {
                    }
                    else if (m.Plat != null)
                    {
                        m.State = "walk";
                        if (_rng.NextDouble() < 0.5) m.Dir = -m.Dir;
                        m.Speed = 0.95 + 1.35 * _rng.NextDouble();
                        m.Timer = m.Has(TraitFlags.Zoomy) ? (25 + _rng.Next(40)) : (35 + _rng.Next(75));
                    }
                    else if (!TryRandomJump(m, true, false))
                    {
                        m.State = "walk";
                        m.Timer = 35;
                    }
                }
            }
            else if (m.State == "jump")
            {
                double prevY = m.Y;
                double gr = m.JumpGrav > 0 ? m.JumpGrav : 0.42;
                m.AirT += d * (gr < 0.3 ? 0.6 : 1.0);
                m.Vy += gr * d;

                if (!m.Trip && m.Vy > 0)
                {
                    if (m.Target != null)
                    {
                        Platform refreshed = RefreshPlatform(m.Target);
                        if (refreshed != null) m.Target = refreshed;
                        if (m.Y < m.Target.Y)
                        {
                            double dy = m.Target.Y - m.Y;
                            double tRem = (-m.Vy + Math.Sqrt(m.Vy * m.Vy + 2 * gr * dy)) / gr;
                            if (tRem > 1)
                            {
                                double desiredVx = (Clamp(m.TargetX, m.Target.Left + 6, m.Target.Right - 6) - m.X) / tRem;
                                m.Vx += (desiredVx - m.Vx) * Math.Min(1.0, 0.22 * d);
                            }
                        }
                    }
                    else if (m.ToFloor && m.Y < _screenH - 4)
                    {
                        double dy = (_screenH - 4) - m.Y;
                        double tRem = (-m.Vy + Math.Sqrt(m.Vy * m.Vy + 2 * gr * dy)) / gr;
                        if (tRem > 1)
                        {
                            m.Vx += (((m.TargetX - m.X) / tRem) - m.Vx) * Math.Min(1.0, 0.22 * d);
                        }
                    }
                }

                m.X += m.Vx * d;
                m.Y += m.Vy * d;

                if (m.X < ScreenPad) { m.X = ScreenPad; m.Vx = 0.6 * Math.Abs(m.Vx); m.Dir = 1; }
                if (m.X > _screenW - ScreenPad) { m.X = _screenW - ScreenPad; m.Vx = -0.6 * Math.Abs(m.Vx); m.Dir = -1; }

                if (m.Trip) m.Rot += (m.Has(TraitFlags.CloudHopper) ? 0.08 : 0.14) * m.Dir * d;
                else m.Rot *= Math.Pow(0.85, d);

                if (m.Vy > 0 && !m.ToFloor)
                {
                    bool landed = false;
                    if (m.Target != null && !m.Trip)
                    {
                        Platform p = m.Target;
                        if (m.X >= p.Left - 14 && m.X <= p.Right + 14 && prevY <= p.Y + 12 && m.Y >= p.Y - 2)
                        {
                            LandOnPlatform(m, p, false, food);
                            landed = true;
                        }
                    }

                    if (!landed)
                    {
                        Platform hit = null;     // the first edge it falls onto, when it passes several in one step
                        for (int i = 0; i < _platforms.Count; i++)
                        {
                            Platform p = _platforms[i];
                            if (p.Id == m.FromPlatId && m.AirT < 14) continue;
                            if (m.Target != null && !m.Trip && p.Id != m.Target.Id && m.Y < m.Target.Y - 16) continue;
                            if (hit != null && p.Y >= hit.Y) continue;
                            if (m.X >= p.Left && m.X <= p.Right && prevY <= p.Y + 10 && m.Y >= p.Y - 2) hit = p;
                        }
                        if (hit != null)
                        {
                            double fallThreshold = m.Has(TraitFlags.Crybaby) ? 75.0 : 155.0;
                            double vyThreshold = m.Has(TraitFlags.Crybaby) ? 7.5 : 11.5;
                            bool hard = !m.IsBounceHop && (m.Trip || (m.Target == null && m.Y - m.FallStartY > fallThreshold && m.Vy > vyThreshold));
                            LandOnPlatform(m, hit, hard, food);
                        }
                    }
                }

                if (m.Y > _screenH - 4)
                {
                    m.Y = _screenH - 4;
                    m.Plat = null;
                    m.Target = null;
                    m.RouteHop = null;
                    m.Vx = 0;
                    m.Vy = 0;
                    m.Rot = 0;
                    m.Sy = 0.78;
                    m.LookDown = false;

                    bool softFloor = m.ToFloor || m.IsBounceHop || (m.Has(TraitFlags.CloudHopper) && !(m.Has(TraitFlags.Crybaby) && m.Trip));
                    m.IsBounceHop = false;

                    if (softFloor)
                    {
                        bool busy = food != null || (m.Has(TraitFlags.FleesMouse) && m.FearT > 0);
                        if (m.Has(TraitFlags.Bouncy) && m.BouncesLeft > 0 && !busy)
                        {
                            m.BouncesLeft--;
                            m.ToFloor = true;
                            m.IsBounceHop = true;
                            m.TargetX = Clamp(m.X + m.Dir * 24, 40, _screenW - 40);
                            m.Vx = (m.TargetX - m.X) / 20.0;
                            m.Vy = -5.2;
                            m.JumpGrav = GetJumpGravity(m, false);
                            m.Mood = "pleased";
                            m.Sy = 1.18;
                            m.Trip = false;
                        }
                        else
                        {
                            m.ToFloor = false;
                            m.State = "walk";
                            m.Mood = "pleased";
                            m.Timer = 40;
                            m.Trip = false;
                        }
                    }
                    else
                    {
                        m.VDir = -1;
                        m.State = "cry";
                        m.Mood = "sad";
                        m.Timer = m.Has(TraitFlags.Crybaby) ? (155 + _rng.Next(65)) : (85 + _rng.Next(45));
                        m.Trip = false;
                    }
                }
            }
            else if (m.State == "cry")
            {
                m.Rot = 0;
                m.LookDown = false;
                m.Timer -= d;
                m.TearCd -= d;
                if (m.TearCd <= 0)
                {
                    SpawnTear(m);
                }
                if (m.Timer <= 0)
                {
                    if (!(food != null && JumpToPlatform(m, ComputeNextHopToPoint(m, food.X, food.Y, food.Plat), food)) &&
                        !TryRandomJump(m, m.Y > 0.76 * _screenH, false))
                    {
                        m.State = "walk";
                        m.Mood = "happy";
                        m.Timer = 35;
                    }
                }
            }

            AnimateLegs(m, d, moveSpd);
        }

        private void SpawnTear(Monster m)
        {
            m.TearCd = m.Has(TraitFlags.Crybaby) ? (2.5 + _rng.Next(3)) : (5 + _rng.Next(5));
            double sc = m.SizeScale;
            double tx = m.X + (m.Dir == -1 ? -30 : 30) * sc + (10 * _rng.NextDouble() - 5);
            _particles.Add(new Particle
            {
                Kind = 0,
                X = tx,
                Y = m.Y - 33 * sc,
                Gy = m.Y - 1,
                Vx = (m.Dir == -1 ? -1 : 1) * (0.7 + 1.3 * _rng.NextDouble()) + (_rng.NextDouble() - 0.5),
                Vy = -1.3 - 1.4 * _rng.NextDouble(),
                Life = 45,
                MaxLife = 45
            });
        }

        private static void AnimateLegs(Monster m, double d, double moveSpd)
        {
            double legCadence = m.Has(TraitFlags.Child) ? 1.25 : 1.0;
            for (int i = 0; i < 11; i++)
            {
                LegState leg = m.Legs[i];
                if (m.State == "drag")
                {
                    leg.Ph += 0.24 * d * leg.Sp;
                    leg.Ph -= Math.Floor(leg.Ph);
                    leg.Dx = 3.8 * Math.Sin(6.283 * leg.Ph);
                    leg.Lift = 3.2 * Math.Abs(Math.Cos(6.283 * leg.Ph));
                }
                else if (m.State == "walk" || ((m.State == "eat" || m.State == "drink") && moveSpd > 0))
                {
                    leg.Ph += 0.045 * d * moveSpd * leg.Sp * legCadence;
                    leg.Ph -= Math.Floor(leg.Ph);
                    if (leg.Ph < 0.62)
                    {
                        double t = leg.Ph / 0.62;
                        leg.Dx = 1.8 - 3.6 * t;
                        leg.Lift = 0;
                    }
                    else
                    {
                        double t = (leg.Ph - 0.62) / 0.38;
                        leg.Dx = 3.6 * t - 1.8;
                        leg.Lift = 3.2 * Math.Sin(Math.PI * t);
                    }
                }
                else if (m.State == "jump")
                {
                    double rate = m.Trip ? 0.12 : (m.JumpGrav < 0.3 ? 0.018 : 0.03);
                    leg.Ph += d * rate * leg.Sp;
                    leg.Ph -= Math.Floor(leg.Ph);
                    leg.Dx = Math.Sin(6.283 * leg.Ph) * (m.Trip ? 2.8 : 0.9);
                    leg.Lift = m.Trip ? (1.6 * Math.Cos(6.283 * leg.Ph) + 1.6) : 1.1;
                }
                else
                {
                    leg.Dx *= Math.Pow(0.82, d);
                    leg.Lift *= Math.Pow(0.78, d);
                }
            }
        }

        private void StartNap(Monster m)
        {
            if (TouchesRamp(m))
            {
                m.Timer = 40;      // not here; try again further along
                return;
            }
            m.State = "sleep";
            m.Mood = "sleep";
            m.LookDown = false;
            m.Timer = m.Has(TraitFlags.Zoomy) ? (140 + _rng.Next(120)) : (240 + _rng.Next(260));
            m.ZTimer = 18;
        }

        private void WalkNormally(Monster m, Platform plat, double d, double mult, out double moveSpd)
        {
            if (!m.Has(TraitFlags.CursorBuddy) && !m.Has(TraitFlags.Social))
            {
                for (int i = 0; i < _monsterList.Count; i++)
                {
                    Monster o = _monsterList[i];
                    if (o == m || o.State == "drag" || o.State == "jump") continue;
                    if (Math.Abs(o.Y - m.Y) < 20)
                    {
                        double dx = o.X - m.X;
                        if (Math.Abs(dx) < 78 && dx * m.Dir > 0)
                        {
                            if (_rng.NextDouble() < 0.35 && TryRandomJump(m, m.Y > 0.72 * _screenH, false))
                            {
                                moveSpd = 0;
                                return;
                            }
                            m.Dir = -m.Dir;
                            break;
                        }
                    }
                }
            }

            if (plat != null)
            {
                double pad = Math.Min(22, 0.32 * plat.Width);
                bool atScreenEdge = (m.Dir == -1 && plat.Left <= 12) || (m.Dir == 1 && plat.Right >= _screenW - 12);
                double distToEdge = m.Dir == -1 ? (m.X - plat.Left - pad) : (plat.Right - m.X - pad);
                double distFromBack = m.Dir == -1 ? (plat.Right - m.X - pad) : (m.X - plat.Left - pad);
                double warnZone = Math.Min(44, Math.Max(16, 0.35 * (plat.Width - 2 * pad)));
                Platform adj = distToEdge < warnZone ? FindAdjacentPlatform(plat, m.Dir) : null;
                bool highEnoughToTrip = m.Y < 0.76 * _screenH && !atScreenEdge;
                bool fearless = m.Has(TraitFlags.Fearless) || m.Has(TraitFlags.CloudHopper);

                if (!fearless && distToEdge < warnZone && adj == null && !atScreenEdge)
                {
                    m.Mood = "meh";
                    m.LookDown = true;
                    moveSpd = 0.56 * m.Speed * mult;
                }
                else
                {
                    m.LookDown = false;
                    if ((m.Mood == "meh" || m.Mood == "sad" || m.Mood == "eat" || m.Mood == "sleep") && (distFromBack >= 4 || atScreenEdge || fearless))
                        m.Mood = _rng.NextDouble() < 0.35 ? "pleased" : "happy";
                    moveSpd = m.Speed * mult;
                }

                m.X += m.Dir * moveSpd * d;
                m.Y = plat.Y;
                m.Timer -= d;

                if (m.Has(TraitFlags.Clumsy) && highEnoughToTrip && _rng.NextDouble() < 0.0025 * d)
                {
                    TripOffLedge(m);
                    return;
                }

                double postEdge = m.Dir == -1 ? (m.X - plat.Left - pad) : (plat.Right - m.X - pad);
                bool hitWall = atScreenEdge && ((m.Dir == -1 && m.X <= ScreenPad) || (m.Dir == 1 && m.X >= _screenW - ScreenPad));

                if (adj != null)
                {
                    if ((m.Dir == -1 && m.X <= plat.Left) || (m.Dir == 1 && m.X >= plat.Right))
                    {
                        m.Plat = adj;
                        m.X = Clamp(m.X, adj.Left + 4, adj.Right - 4);
                        m.Y = adj.Y;
                        RememberPlatform(m, adj.Id);
                        m.Turns = 0;
                    }
                }
                else if (postEdge <= 0 || hitWall)
                {
                    double r = _rng.NextDouble();
                    bool canTrip = highEnoughToTrip && (!m.Has(TraitFlags.CloudHopper) || m.Has(TraitFlags.Clumsy));
                    double tripChance = m.Has(TraitFlags.Clumsy) ? 0.42 : 0.14;
                    if (atScreenEdge)
                    {
                        if (!((r < 0.35 || m.Turns >= 2) && TryRandomJump(m, m.Y >= 0.76 * _screenH, false)))
                        {
                            m.Dir = -m.Dir;
                            m.Turns++;
                            m.Speed = 0.95 + 1.35 * _rng.NextDouble();
                            m.X = Clamp(m.X, Math.Max(plat.Left + pad + 1, ScreenPad + 1), Math.Min(plat.Right - pad - 1, _screenW - ScreenPad - 1));
                        }
                    }
                    else if (canTrip && r < tripChance)
                    {
                        TripOffLedge(m);
                    }
                    else if (!((r < 0.85 || m.Turns >= 1) && TryRandomJump(m, !highEnoughToTrip, false)))
                    {
                        m.Dir = -m.Dir;
                        m.Turns++;
                        m.Speed = 0.95 + 1.35 * _rng.NextDouble();
                        m.X = Clamp(m.X, plat.Left + pad + 1, plat.Right - pad - 1);
                    }
                }
                else if (m.Timer <= 0)
                {
                    if (m.Has(TraitFlags.Sleepy) && m.SleepCd <= 0 && _rng.NextDouble() < 0.45)
                    {
                        StartNap(m);
                    }
                    else
                    {
                        double r = _rng.NextDouble();
                        double jumpChance = (m.Has(TraitFlags.Zoomy) || m.Has(TraitFlags.Bouncy)) ? 0.76 : (m.Has(TraitFlags.Climber) ? 0.68 : 0.58);
                        double idleChance = m.Has(TraitFlags.Zoomy) ? 0.82 : 0.85;
                        bool canTrip = highEnoughToTrip && (!m.Has(TraitFlags.CloudHopper) || m.Has(TraitFlags.Clumsy));
                        if (r < jumpChance && TryRandomJump(m, !highEnoughToTrip, false))
                        {
                        }
                        else if (canTrip && r < jumpChance + (m.Has(TraitFlags.Clumsy) ? 0.16 : 0.08))
                        {
                            TripOffLedge(m);
                        }
                        else if (r < idleChance)
                        {
                            m.State = "idle";
                            m.Timer = m.Has(TraitFlags.Zoomy) ? (12 + _rng.Next(14)) : (26 + _rng.Next(36));
                        }
                        else
                        {
                            m.Dir = -m.Dir;
                            m.Turns++;
                            m.Speed = 0.95 + 1.35 * _rng.NextDouble();
                            m.Timer = 35 + _rng.Next(65);
                        }
                    }
                }
            }
            else
            {
                if (_platforms.Count > 0 && TryRandomJump(m, true, false))
                {
                    moveSpd = 0;
                    return;
                }

                m.LookDown = false;
                if (m.Mood == "meh" || m.Mood == "sad" || m.Mood == "sleep") m.Mood = "happy";
                moveSpd = m.Speed * mult;
                m.X += m.Dir * moveSpd * d;
                m.Y = _screenH - 4;
                m.Timer -= d;
                if (m.X < ScreenPad) { m.X = ScreenPad; m.Dir = 1; }
                if (m.X > _screenW - ScreenPad) { m.X = _screenW - ScreenPad; m.Dir = -1; }
                if (m.Timer <= 0)
                {
                    if (m.Has(TraitFlags.Sleepy) && m.SleepCd <= 0 && _rng.NextDouble() < 0.35)
                    {
                        StartNap(m);
                    }
                    else
                    {
                        m.Timer = 35;
                        TryRandomJump(m, true, false);
                    }
                }
            }
        }

        private void LandOnPlatform(Monster m, Platform p, bool hardFall, FoodItem food)
        {
            m.X = Clamp(m.X, p.Left, p.Right);
            m.Y = p.Y;
            m.Plat = p;
            m.Target = null;
            m.RouteHop = null;
            RememberPlatform(m, p.Id);
            m.Turns = 0;
            m.Vx = 0;
            m.Vy = 0;
            m.Rot = 0;
            m.Sy = 0.78;
            m.LookDown = false;
            m.IsBounceHop = false;

            bool shouldCry = hardFall && (!m.Has(TraitFlags.CloudHopper) || (m.Has(TraitFlags.Crybaby) && m.Trip));
            bool busy = food != null || (m.Has(TraitFlags.FleesMouse) && m.FearT > 0);

            if (shouldCry)
            {
                m.State = "cry";
                m.Mood = "sad";
                m.Timer = m.Has(TraitFlags.Crybaby) ? (160 + _rng.Next(65)) : (105 + _rng.Next(60));
                m.Trip = false;
                m.BouncesLeft = 0;
            }
            else if (m.Has(TraitFlags.Bouncy) && m.BouncesLeft > 0 && !busy)
            {
                m.BouncesLeft--;
                m.Trip = false;
                m.IsBounceHop = true;
                m.Plat = null;
                m.FromPlatId = 0;
                m.Target = p;
                m.ToFloor = false;
                m.TargetX = Clamp(m.X + m.Dir * (14 + 14 * _rng.NextDouble()), p.Left + 8, p.Right - 8);
                m.JumpGrav = GetJumpGravity(m, false);
                m.Vy = -Math.Sqrt(2 * m.JumpGrav * (26 + 18 * _rng.NextDouble()));
                double tFlight = -2.0 * m.Vy / m.JumpGrav;
                m.Vx = (m.TargetX - m.X) / Math.Max(10.0, tFlight);
                m.State = "jump";
                m.Mood = "pleased";
                m.Sy = 1.20;
                m.FallStartY = m.Y;
                m.AirT = 0;
            }
            else
            {
                m.Trip = false;
                bool skipIdle = busy || m.Has(TraitFlags.Zoomy);
                m.State = (!skipIdle && _rng.NextDouble() < 0.2) ? "idle" : "walk";
                m.Speed = 0.95 + 1.35 * _rng.NextDouble();
                m.Mood = _rng.NextDouble() < 0.5 ? "pleased" : "happy";
                m.Timer = m.Has(TraitFlags.Zoomy) ? (24 + _rng.Next(36)) : (38 + _rng.Next(75));
            }
        }

        private void TripOffLedge(Monster m)
        {
            m.FromPlatId = m.Plat != null ? m.Plat.Id : 0;
            m.Target = null;
            m.ToFloor = false;
            m.IsBounceHop = false;
            m.State = "jump";
            m.JumpGrav = m.Has(TraitFlags.CloudHopper) ? 0.20 : 0.42;
            m.Mood = "meh";
            m.Plat = null;
            m.Trip = true;
            m.BouncesLeft = 0;
            m.Vx = m.Dir * (2.0 + 2.0 * _rng.NextDouble());
            m.Vy = -3.1;
            m.FallStartY = m.Y;
            m.AirT = 0;
            m.LookDown = true;
        }

        private Platform MakeFloorPlatform()
        {
            return new Platform { Id = -1, Left = 20, Right = _screenW - 20, Y = _screenH - 4, IsFloor = true };
        }

        private Platform FindAdjacentPlatform(Platform cur, int dir)
        {
            double edgeX = dir == -1 ? cur.Left : cur.Right;
            for (int i = 0; i < _platforms.Count; i++)
            {
                Platform n = _platforms[i];
                if (n.Id == cur.Id) continue;
                if (Math.Abs(n.Y - cur.Y) <= 10)
                {
                    if (dir == -1 && n.Right <= edgeX + 12 && n.Right >= edgeX - 20 && n.Left < edgeX - 28) return n;
                    if (dir == 1 && n.Left >= edgeX - 12 && n.Left <= edgeX + 20 && n.Right > edgeX + 28) return n;
                }
            }
            return null;
        }

        private Platform FindPlatformNearPoint(double px, double py)
        {
            Platform best = null;
            double bestDist = 180;
            for (int i = 0; i < _platforms.Count; i++)
            {
                Platform p = _platforms[i];
                double cx = Clamp(px, p.Left, p.Right);
                double dist = Hypot(cx - px, p.Y - py);
                if (dist < bestDist) { bestDist = dist; best = p; }
            }
            return best;
        }

        private Platform ComputeNextHopToPoint(Monster m, double gx, double gy, Platform goalPlat)
        {
            Platform cur = m.Plat;
            Platform target = goalPlat ?? MakeFloorPlatform();
            if (SamePlatform(cur, target)) return target;

            double directDist = Hypot(gx - m.X, gy - m.Y);
            if (directDist < 250 || m.FoodT > 600) return target;

            List<Platform> nodes = new List<Platform>();
            nodes.Add(target);
            for (int i = 0; i < _platforms.Count && nodes.Count < 120; i++)
            {
                Platform p = _platforms[i];
                if (!SamePlatform(p, target) && !SamePlatform(p, cur)) nodes.Add(p);
            }

            int n = nodes.Count;
            double[] dist = new double[n];
            int[] prev = new int[n];
            bool[] vis = new bool[n];
            for (int i = 0; i < n; i++) { dist[i] = 1e9; prev[i] = -1; }

            double sl = cur != null ? cur.Left : m.X;
            double sr = cur != null ? cur.Right : m.X;
            double sy = cur != null ? cur.Y : m.Y;

            for (int i = 0; i < n; i++)
            {
                Platform p = nodes[i];
                double dx = Math.Max(0, Math.Max(sl - p.Right, p.Left - sr));
                double dy = p.Y - sy;
                double cost = 1e9;
                if (dx <= 260 && dy >= -230 && dy <= 280) cost = Hypot(dx, dy) + 65;
                else if (dx <= 450 && dy >= -360 && dy <= 400) cost = 1.55 * Hypot(dx, dy) + 210;
                if (cost < dist[i]) { dist[i] = cost; prev[i] = -2; }
            }

            for (int iter = 0; iter < n; iter++)
            {
                int u = -1;
                double best = 1e9;
                for (int i = 0; i < n; i++)
                {
                    if (!vis[i] && dist[i] < best) { best = dist[i]; u = i; }
                }
                if (u < 0 || u == 0) break;
                vis[u] = true;

                Platform pu = nodes[u];
                for (int v = 0; v < n; v++)
                {
                    if (vis[v]) continue;
                    Platform pv = nodes[v];
                    double dx = Math.Max(0, Math.Max(pu.Left - pv.Right, pv.Left - pu.Right));
                    double dy = pv.Y - pu.Y;
                    if (dx > 450 || dy < -360 || dy > 400) continue;
                    double edge = (dx <= 260 && dy >= -230 && dy <= 280)
                        ? Hypot(dx, dy) + 65
                        : 1.55 * Hypot(dx, dy) + 210;
                    if (dist[u] + edge < dist[v])
                    {
                        dist[v] = dist[u] + edge;
                        prev[v] = u;
                    }
                }
            }

            if (dist[0] < 1e8)
            {
                int h = 0;
                for (int step = 0; step < n; step++)
                {
                    if (prev[h] == -2) return nodes[h];
                    if (prev[h] < 0) break;
                    h = prev[h];
                }
            }

            Platform fallback = target;
            double bestD = directDist;
            for (int i = 1; i < n; i++)
            {
                if (dist[i] < 1e8)
                {
                    double dd = Hypot(nodes[i].CenterX - gx, nodes[i].Y - gy);
                    if (dd < bestD - 40) { bestD = dd; fallback = nodes[i]; }
                }
            }
            return fallback;
        }

        private bool JumpToPlatform(Monster m, Platform t, FoodItem food)
        {
            if (t == null) return false;
            double ax, ay;
            if (t.IsFloor)
            {
                int dummy;
                ax = food != null ? GetEatStandX(m, food, 0, out dummy) : 0.5 * _screenW;
                ay = _screenH - 4;
            }
            else
            {
                if (food != null && SamePlatform(t, food.Plat))
                {
                    int dummy;
                    ax = GetEatStandX(m, food, 0, out dummy);
                }
                else
                {
                    ax = PickDispersedXOnPlatform(t, m);
                }
                ay = t.Y;
            }

            LaunchJump(m, t, ax, ay, m.Has(TraitFlags.Bouncy) && food == null);
            return true;
        }

        private void LaunchJump(Monster m, Platform t, double ax, double ay, bool bounce)
        {
            ax = Clamp(ax, ScreenPad + 2, _screenW - ScreenPad - 2);
            double dx = ax - m.X;
            double gr = GetJumpGravity(m, false);
            double arcExtra = m.Has(TraitFlags.CloudHopper) ? (70 + 40 * _rng.NextDouble()) : (36 + 36 * _rng.NextDouble());
            double peakY = Math.Max(24, Math.Min(m.Y, ay) - arcExtra);
            double rise = Math.Max(28, m.Y - peakY);
            double fall = Math.Max(28, ay - peakY);
            double vy0 = -Math.Sqrt(2 * gr * rise);
            double totalT = -vy0 / gr + Math.Sqrt(2 * fall / gr);

            m.JumpGrav = gr;
            m.BouncesLeft = bounce ? (1 + _rng.Next(2)) : 0;
            m.FromPlatId = m.Plat != null ? m.Plat.Id : 0;
            m.Target = t.IsFloor ? null : t;
            m.ToFloor = t.IsFloor;
            m.IsBounceHop = false;
            m.TargetX = ax;
            m.Vx = dx / Math.Max(14.0, totalT);
            m.Vy = vy0;
            m.Dir = m.Vx >= 0 ? 1 : -1;
            m.State = "jump";
            m.Mood = "pleased";
            m.Plat = null;
            m.Trip = false;
            m.FallStartY = m.Y;
            m.Sy = 1.14;
            m.AirT = 0;
            m.LookDown = false;
            m.FetchCd = 22;
            m.RouteHop = null;
        }

        private bool TryRandomJump(Monster m, bool preferUp, bool fleeing)
        {
            FoodItem food = GetActiveFood(m);
            if (!fleeing && food != null && m.FetchCd <= 0)
            {
                if (JumpToPlatform(m, ComputeNextHopToPoint(m, food.X, food.Y, food.Plat), food))
                    return true;
            }

            if (_platforms.Count == 0) return false;

            long curId = m.Plat != null ? m.Plat.Id : 0;
            if (preferUp || m.Plat == null || m.Y > 0.78 * _screenH || (m.Has(TraitFlags.Climber) && m.Y > 0.16 * _screenH))
                m.VDir = -1;
            else if (m.Y < 0.20 * _screenH)
                m.VDir = 1;

            List<Platform> all = new List<Platform>();
            List<Platform> up = new List<Platform>();
            List<Platform> down = new List<Platform>();

            for (int i = 0; i < _platforms.Count; i++)
            {
                Platform p = _platforms[i];
                if (p.Id == curId) continue;
                all.Add(p);
                double dy = p.Y - m.Y;
                if (dy < -24) up.Add(p);
                else if (dy > 24 && p.Y < 0.88 * _screenH) down.Add(p);
            }
            if (fleeing && all.Count == 0) return false;

            List<Platform> dirPool = m.VDir == -1 ? up : down;
            if (dirPool.Count == 0)
            {
                m.VDir = -m.VDir;
                dirPool = m.VDir == -1 ? up : down;
            }
            List<Platform> pool = fleeing ? all : (dirPool.Count > 0 ? dirPool : all);
            if (pool.Count == 0) return false;

            if (!fleeing)
            {
                List<Platform> fresh = new List<Platform>();
                for (int i = 0; i < pool.Count; i++)
                {
                    if (!m.RecentIds.Contains(pool[i].Id)) fresh.Add(pool[i]);
                }
                if (fresh.Count > 0) pool = fresh;
            }

            List<ScoredPlat> scored = new List<ScoredPlat>(pool.Count);
            for (int i = 0; i < pool.Count; i++)
            {
                Platform p = pool[i];
                double cx = p.CenterX;
                double dx = Math.Abs(cx - m.X);
                double dy = Math.Abs(p.Y - m.Y);

                double score = dy + 0.30 * dx + 0.18 * Math.Abs(p.Y - 0.50 * _screenH);

                if (p.Y >= 0.08 * _screenH && p.Y <= 0.90 * _screenH && cx >= 0.03 * _screenW && cx <= 0.97 * _screenW)
                    score -= 120;
                if (preferUp || m.Plat == null)
                {
                    if (dy >= 40 && dy <= 420) score -= 180;
                }
                else if (dy >= 35 && dy <= 320)
                {
                    score -= 140;
                }

                if (m.Has(TraitFlags.Social))
                {
                    double nearest = MinDistToOtherMonsters(cx, p.Y, m);
                    if (nearest < 420) score -= (420 - nearest) * 0.65;
                }
                else if (!m.Has(TraitFlags.CursorBuddy))
                {
                    for (int oi = 0; oi < _monsterList.Count; oi++)
                    {
                        Monster other = _monsterList[oi];
                        if (other == m) continue;
                        if (SamePlatform(p, other.Plat) || SamePlatform(p, other.Target))
                        {
                            score += 460;
                        }
                        double dOther = Hypot(cx - other.X, p.Y - other.Y);
                        if (dOther < 280)
                        {
                            score += (280 - dOther) * 1.45;
                        }
                    }
                }

                if (m.Has(TraitFlags.Climber))
                {
                    score += p.Y * 0.95;
                    if (p.IsWindowTop) score -= 110;
                }
                if (m.Has(TraitFlags.Fearless) && dx > 220 && dx < 580) score -= 110;
                if (m.Has(TraitFlags.CloudHopper) && dx > 180) score -= 90;

                if (fleeing)
                {
                    score -= 1.35 * Hypot(cx - _mouseX, p.Y - _mouseY);
                    if ((cx - m.X) * (m.X - _mouseX) > 0) score -= 120;
                }

                score += _rng.NextDouble() * 85;
                scored.Add(new ScoredPlat { P = p, S = score });
            }

            scored.Sort(delegate(ScoredPlat a, ScoredPlat b) { return a.S.CompareTo(b.S); });
            int topK = Math.Min(scored.Count, fleeing ? 2 : 5);
            Platform chosen = scored[_rng.Next(topK)].P;

            double tx = m.Has(TraitFlags.Social)
                ? Clamp(chosen.Left + chosen.Width * (0.25 + 0.5 * _rng.NextDouble()), ScreenPad + 2, _screenW - ScreenPad - 2)
                : PickDispersedXOnPlatform(chosen, m);
            double ty = chosen.Y;
            double jdx = tx - m.X;
            double gr = GetJumpGravity(m, fleeing);
            if (fleeing) gr *= GetFleeJumpBoost(m);
            double arcExtra = m.Has(TraitFlags.CloudHopper) ? (78 + 44 * _rng.NextDouble()) : (38 + 46 * _rng.NextDouble());
            double peakY = Math.Max(24, Math.Min(m.Y, ty) - arcExtra);
            double rise = Math.Max(28, m.Y - peakY);
            double fall = Math.Max(28, ty - peakY);
            double vy0 = -Math.Sqrt(2 * gr * rise);
            double totalT = -vy0 / gr + Math.Sqrt(2 * fall / gr);

            m.JumpGrav = gr;
            m.BouncesLeft = (m.Has(TraitFlags.Bouncy) && !fleeing) ? (1 + _rng.Next(2)) : 0;
            m.FromPlatId = curId;
            m.Target = chosen;
            m.ToFloor = false;
            m.IsBounceHop = false;
            m.TargetX = tx;
            m.Vx = jdx / Math.Max(14.0, totalT);
            m.Vy = vy0;
            m.Dir = m.Vx >= 0 ? 1 : -1;
            m.State = "jump";
            m.Mood = fleeing ? "meh" : (_rng.NextDouble() < 0.7 ? "pleased" : "happy");
            m.Plat = null;
            m.Trip = false;
            m.FallStartY = m.Y;
            m.Sy = 1.14;
            m.AirT = 0;
            m.LookDown = false;
            return true;
        }

        private class ScoredPlat { public Platform P; public double S; }

        private double GetEatStandX(Monster m, FoodItem food, int forcedSide)
        {
            int dummy;
            return GetEatStandX(m, food, forcedSide, out dummy);
        }

        private double GetEatStandX(Monster m, FoodItem food, int forcedSide, out int side)
        {
            Platform p = food.Plat;
            double l = p != null ? p.Left : 20;
            double r = p != null ? p.Right : _screenW - 20;
            int sd = forcedSide;
            if (sd == 0) sd = ChooseEatSide(m, food, l, r);
            side = sd;
            double off;
            if (food.IsSub)
            {
                int sideBites = sd > 0 ? food.Bites : food.BitesL;
                off = (sideBites < SubEatOffset.Length ? SubEatOffset[sideBites] : 0) + 28;
                // two caterpillars at opposite ends keep a little room between them
                if (EaterOnSide(food, -sd, m) != null && off < 52) off = 52;
            }
            else
            {
                off = 30;
            }
            double pad = p != null ? Math.Min(16, 0.2 * (r - l)) : 34;
            return Clamp(food.X + sd * off, l + pad, r - pad);
        }

        private void RememberPlatform(Monster m, long id)
        {
            if (id == 0) return;
            m.RecentIds.Remove(id);
            m.RecentIds.Add(id);
            if (m.RecentIds.Count > 5) m.RecentIds.RemoveAt(0);
        }

        private void SpawnCrumbs(double x, double y, int count, Color[] pal)
        {
            for (int i = 0; i < count; i++)
            {
                _particles.Add(new Particle
                {
                    Kind = 1,
                    X = x + (12 * _rng.NextDouble() - 6),
                    Y = y - 10 + (8 * _rng.NextDouble() - 4),
                    Vx = 3.8 * (_rng.NextDouble() - 0.5),
                    Vy = -1.5 - 2.5 * _rng.NextDouble(),
                    Color = pal[_rng.Next(pal.Length)],
                    Life = 26 + _rng.Next(18),
                    MaxLife = 44
                });
            }
        }

        private void UpdateParticles(double d)
        {
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                Particle pt = _particles[i];
                if (pt.Kind == 0)
                {
                    pt.Vy += 0.21 * d;
                    pt.X += pt.Vx * d;
                    pt.Y += pt.Vy * d;
                    pt.Life -= d;
                    if (pt.Y >= pt.Gy || pt.Life <= 0) _particles.RemoveAt(i);
                }
                else if (pt.Kind == 1)
                {
                    pt.Vy += 0.22 * d;
                    pt.X += pt.Vx * d;
                    pt.Y += pt.Vy * d;
                    pt.Life -= d;
                    if (pt.Life <= 0 || pt.Y > _screenH) _particles.RemoveAt(i);
                }
                else if (pt.Kind == 2)
                {
                    pt.X += (pt.Vx + 0.22 * Math.Sin(0.08 * _tickCount + pt.Phase)) * d;
                    pt.Y += pt.Vy * d;
                    pt.Life -= d;
                    if (pt.Life <= 0) _particles.RemoveAt(i);
                }
                else
                {
                    pt.X += pt.Vx * d;
                    pt.Y += pt.Vy * d;
                    pt.Rot += pt.RotSpd * d;
                    pt.Life -= d;
                    if (pt.Life <= 0) _particles.RemoveAt(i);
                }
            }
        }

        // ==================== VECTOR RENDERING ====================

        private void RenderFrame(DrawingContext dc)
        {
            if (!_enabled) return;

            if (_apple != null) DrawApple(dc, _apple);
            for (int i = 0; i < _subs.Count; i++)
            {
                DrawSub(dc, _subs[i]);
            }

            if (_drink != null && _drink.RampOut) DrawRamp(dc, _drink);

            for (int i = 0; i < _monsterList.Count; i++)
            {
                DrawMonster(dc, _monsterList[i]);
            }

            if (_drink != null) DrawDrink(dc, _drink);     // in front, so the straw reaches the mouth

            DrawParticles(dc);
        }

        // Builds a frozen shape. Shapes that never change are kept in static fields and reused every frame.
        private static StreamGeometry Shape(Action<StreamGeometryContext> draw)
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open()) draw(ctx);
            g.Freeze();
            return g;
        }

        private static Transform Place(double x, double y, double sx, double sy)
        {
            MatrixTransform t = new MatrixTransform(sx, 0, 0, sy, x, y);
            t.Freeze();
            return t;
        }

        // Frozen brushes by colour, for particles
        private readonly Dictionary<Color, SolidColorBrush> _brushes = new Dictionary<Color, SolidColorBrush>();

        private SolidColorBrush BrushFor(Color c)
        {
            SolidColorBrush b;
            if (!_brushes.TryGetValue(c, out b))
            {
                b = new SolidColorBrush(c);
                b.Freeze();
                _brushes[c] = b;
            }
            return b;
        }

        internal static readonly StreamGeometry BodyShape = Shape(delegate(StreamGeometryContext ctx)
        {
            ctx.BeginFigure(new Point(-32, -40), true, true);
            ctx.LineTo(new Point(-27, -40), true, false);
            ctx.BezierTo(new Point(-20, -39), new Point(-16, -26), new Point(-11, -25), true, false);
            ctx.LineTo(new Point(31, -22), true, false);
            ctx.QuadraticBezierTo(new Point(36.5, -21), new Point(38, -15.5), true, false);
            ctx.QuadraticBezierTo(new Point(37.5, -10), new Point(30, -5.5), true, false);
            ctx.LineTo(new Point(-21, -9), true, false);
            ctx.BezierTo(new Point(-30, -11), new Point(-36, -18), new Point(-37.5, -25.5), true, false);
            ctx.BezierTo(new Point(-37.5, -34), new Point(-36, -40), new Point(-32, -40), true, false);
        });

        private static readonly StreamGeometry HappyMouth = Shape(delegate(StreamGeometryContext ctx)
        {
            ctx.BeginFigure(new Point(-34.2, -24.2), false, false);
            ctx.QuadraticBezierTo(new Point(-28.8, -20.5), new Point(-24, -27.2), true, false);
        });

        private static readonly StreamGeometry MehMouth = Shape(delegate(StreamGeometryContext ctx)
        {
            ctx.BeginFigure(new Point(-33.5, -23.8), false, false);
            ctx.LineTo(new Point(-31.8, -25.4), true, false);
            ctx.LineTo(new Point(-30.5, -24.3), true, false);
            ctx.LineTo(new Point(-28.9, -26.4), true, false);
            ctx.LineTo(new Point(-27.2, -25.3), true, false);
            ctx.LineTo(new Point(-25.5, -27.1), true, false);
            ctx.LineTo(new Point(-23.8, -26.2), true, false);
            ctx.LineTo(new Point(-21.8, -27.9), true, false);
        });

        private static readonly StreamGeometry PleasedMouth = Shape(delegate(StreamGeometryContext ctx)
        {
            ctx.BeginFigure(new Point(-34, -24.5), true, true);
            ctx.LineTo(new Point(-24.2, -28.2), true, false);
            ctx.BezierTo(new Point(-23.8, -20.8), new Point(-31.5, -20), new Point(-34, -24.5), true, false);
        });

        private static readonly StreamGeometry SadMouth = Shape(delegate(StreamGeometryContext ctx)
        {
            ctx.BeginFigure(new Point(-32.8, -21.8), false, false);
            ctx.BezierTo(new Point(-33, -27.5), new Point(-24.2, -27.5), new Point(-24.2, -21.5), true, false);
        });

        private static readonly StreamGeometry SipMouth = Shape(delegate(StreamGeometryContext ctx)
        {
            ctx.BeginFigure(new Point(-32.4, -21.2), false, false);
            ctx.BezierTo(new Point(-29.4, -20.6), new Point(-25.2, -21.6), new Point(-24.2, -27), true, false);
        });

        private static readonly StreamGeometry ClosedEyes = Shape(delegate(StreamGeometryContext ctx)
        {
            ctx.BeginFigure(new Point(-35.6, -28.4), false, false);
            ctx.QuadraticBezierTo(new Point(-33.4, -25.8), new Point(-31.2, -28.2), true, false);
            ctx.BeginFigure(new Point(-30.1, -32.6), false, false);
            ctx.QuadraticBezierTo(new Point(-26, -28.6), new Point(-21.9, -32.4), true, false);
        });

        private static readonly StreamGeometry TearEye1 = MakeArcChord(-33.4, -28.1, 2.35, 2.35, 0.45, 2.7);
        private static readonly StreamGeometry TearEye2 = MakeArcChord(-26.0, -32.3, 4.45, 4.45, 0.25, 2.9);
        private static readonly Transform TongueTilt = MakeTongueTilt();

        private static Transform MakeTongueTilt()
        {
            RotateTransform t = new RotateTransform(-12.6, -28.8, -23.2);
            t.Freeze();
            return t;
        }

        // Antennae only move while eating and sleeping; the other moods share one shape each
        private readonly Dictionary<string, StreamGeometry> _antennae = new Dictionary<string, StreamGeometry>();

        private void DrawMonster(DrawingContext dc, Monster m)
        {
            double shiver = m.State == "cry" ? 1.3 * Math.Sin(0.85 * _tickCount)
                          : (m.State == "drag" ? 0.9 * Math.Sin(1.1 * _tickCount) : 0);
            double breath = m.Mood == "eat" ? Math.Sin(0.36 * _tickCount)
                          : (m.Mood == "sleep" ? Math.Sin(0.07 * _tickCount) : 0);
            double scale = 1.08 * m.SizeScale;
            double sx = m.Dir == -1 ? scale : -scale;
            double sy = scale * m.Sy * (m.Mood == "eat" ? (1 + 0.025 * breath) : (m.Mood == "sleep" ? (1 + 0.035 * breath) : 1.0));

            Matrix place = Matrix.Identity;
            place.Scale(sx, sy);
            place.Rotate(m.Rot * 180.0 / Math.PI);
            place.Translate(m.X + shiver, m.Y);
            MatrixTransform placeTransform = new MatrixTransform(place);
            placeTransform.Freeze();
            dc.PushTransform(placeTransform);

            dc.DrawGeometry(m.BodyBrush, m.BorderPen, BodyShape);

            // when it leans to push, each leg stretches or folds so that its foot stays on the floor
            double lean = m.FeetOnFloor && m.State == "drink" ? -Math.Tan(m.Rot) * sx / sy : 0;

            StreamGeometry legsGeom = new StreamGeometry();
            using (StreamGeometryContext ctx = legsGeom.Open())
            {
                for (int i = 0; i < 11; i++)
                {
                    LegState leg = m.Legs[i];
                    double r = leg.Lx + leg.Dx;
                    double l = -1.2 - leg.Lift + lean * r;
                    ctx.BeginFigure(new Point(leg.Lx, leg.Ty), false, false);
                    ctx.LineTo(new Point(r, l), true, false);
                    ctx.BezierTo(new Point(r - 4.2, l + 0.4), new Point(r - 4.2, l - 3.4), new Point(r - 0.1, l - 2.2), true, false);
                }
            }
            legsGeom.Freeze();
            dc.DrawGeometry(null, _legPen, legsGeom);

            DrawFace(dc, m, breath);

            dc.Pop();
        }

        private void DrawFace(DrawingContext dc, Monster m, double a)
        {
            double ax1 = -32.5, ay1 = -39.5, cx1 = -34, cy1 = -47, ex1 = -26.5, ey1 = -49.5;
            double ax2 = -37.5, ay2 = -31, cx2 = -43.5, cy2 = -35.5, ex2 = -46, ey2 = -28;

            if (m.Mood == "pleased")
            {
                ax1 = -34; ay1 = -40; cx1 = -31; cy1 = -46.5; ex1 = -25; ey1 = -42.5;
                ax2 = -38; ay2 = -35; cx2 = -43; cy2 = -36; ex2 = -45.5; ey2 = -28;
            }
            else if (m.Mood == "meh" || m.Mood == "sip")
            {
                ax1 = -33; ay1 = -40; cx1 = -28; cy1 = -47.5; ex1 = -19.5; ey1 = -40;
                ax2 = -38; ay2 = -32.5; cx2 = -45; cy2 = -34.5; ex2 = -44; ey2 = -22;
            }
            else if (m.Mood == "sad")
            {
                ax1 = -32.5; ay1 = -39; cx1 = -22; cy1 = -49.5; ex1 = -15.5; ey1 = -37;
                ax2 = -36.5; ay2 = -31; cx2 = -45; cy2 = -35; ex2 = -41; ey2 = -17.5;
            }
            else if (m.Mood == "eat")
            {
                ax1 = -32.5; ay1 = -39.5; cx1 = -25.5; cy1 = 0.5 * a - 49.5; ex1 = -18; ey1 = 0.6 * a - 39.5;
                ax2 = -37.5; ay2 = -31.5; cx2 = -44.5; cy2 = -38 - 0.4 * a; ex2 = -47; ey2 = -32 - 0.5 * a;
            }
            else if (m.Mood == "sleep")
            {
                ax1 = -32.5; ay1 = -39; cx1 = -23; cy1 = -47 + 0.5 * a; ex1 = -16.5; ey1 = -38 + 0.6 * a;
                ax2 = -36.5; ay2 = -31; cx2 = -44.5; cy2 = -34 + 0.4 * a; ex2 = -42; ey2 = -20 + 0.6 * a;
            }

            Pen antPen = m.Mood == "eat" ? _eatAntPen : _blackPen19;
            Brush antBrush = m.Mood == "eat" ? _eatAntBrush : Brushes.Black;

            bool moving = m.Mood == "eat" || m.Mood == "sleep";
            StreamGeometry antGeom = null;
            if (moving || !_antennae.TryGetValue(m.Mood, out antGeom))
            {
                antGeom = new StreamGeometry();
                using (StreamGeometryContext ctx = antGeom.Open())
                {
                    ctx.BeginFigure(new Point(ax1, ay1), false, false);
                    ctx.QuadraticBezierTo(new Point(cx1, cy1), new Point(ex1, ey1), true, false);
                    ctx.BeginFigure(new Point(ax2, ay2), false, false);
                    ctx.QuadraticBezierTo(new Point(cx2, cy2), new Point(ex2, ey2), true, false);
                }
                antGeom.Freeze();
                if (!moving) _antennae[m.Mood] = antGeom;
            }
            dc.DrawGeometry(null, antPen, antGeom);
            dc.DrawEllipse(antBrush, null, new Point(ex1, ey1), 1.8, 1.8);
            dc.DrawEllipse(antBrush, null, new Point(ex2, ey2), 1.8, 1.8);

            if (m.Mood == "sleep")
            {
                dc.DrawGeometry(null, _blackPen19, ClosedEyes);
                double mr = 1.55 + 0.45 * a;
                dc.DrawEllipse(_mouthDark, _sleepMouthPen, new Point(-28.4, -24.4), mr, mr);
                return;
            }

            dc.DrawEllipse(Brushes.White, null, new Point(-33.4, -28.1), 2.4, 2.4);
            dc.DrawEllipse(Brushes.White, null, new Point(-26.0, -32.3), 4.5, 4.5);

            if (m.Mood == "sad")
            {
                dc.DrawGeometry(_tearBrush, null, TearEye1);
                dc.DrawGeometry(_tearBrush, null, TearEye2);
            }

            double pyOff = m.Mood == "sad" ? -0.8 : (m.LookDown ? 0.65 : 0);
            dc.DrawEllipse(Brushes.Black, null, new Point(-32.9, -27.9 + pyOff), 0.95, 0.95);
            dc.DrawEllipse(Brushes.Black, null, new Point(-26.0, -32.2 + pyOff), 1.35, 1.35);

            if (m.Mood == "happy")
            {
                dc.DrawGeometry(null, _blackPen2, HappyMouth);
            }
            else if (m.Mood == "meh")
            {
                dc.DrawGeometry(null, _blackPen2, MehMouth);
            }
            else if (m.Mood == "sip")
            {
                dc.DrawGeometry(null, _blackPen2, SipMouth);
                dc.DrawEllipse(_mouthDark, _sleepMouthPen, new Point(-SipMouthX, -SipMouthY), 1.9, 1.9);
            }
            else if (m.Mood == "pleased")
            {
                dc.DrawGeometry(_mouthDark, null, PleasedMouth);

                dc.PushTransform(TongueTilt);
                dc.DrawEllipse(_tongueBrush, null, new Point(-28.8, -23.2), 3.4, 1.4);
                dc.Pop();

                dc.DrawLine(_tongueLinePen, new Point(-29, -24.4), new Point(-28.5, -21.9));
                dc.DrawGeometry(null, _blackPen2, PleasedMouth);
            }
            else if (m.Mood == "eat")
            {
                StreamGeometry g = new StreamGeometry();
                using (StreamGeometryContext ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(-34.2, -24.2), false, false);
                    ctx.QuadraticBezierTo(new Point(-28.8, 0.5 * a - 22.2), new Point(-25.2, 0.4 * a - 26.4), true, false);
                    ctx.QuadraticBezierTo(new Point(-24.8, 0.3 * a - 27.8), new Point(-24.4, 0.3 * a - 28.3), true, false);
                    ctx.BeginFigure(new Point(-25.4, 0.4 * a - 26.3), false, false);
                    ctx.QuadraticBezierTo(new Point(-23.8, 1.0 * a - 23.4), new Point(-21.4, 0.6 * a - 25.6), true, false);
                }
                g.Freeze();
                dc.DrawGeometry(null, _blackPen2, g);
            }
            else
            {
                dc.DrawGeometry(null, _blackPen2, SadMouth);
            }
        }

        // Apple artwork, built once: whole and bitten
        private static readonly DrawingGroup[] _appleArt = new DrawingGroup[2];

        private static DrawingGroup GetAppleArt(bool bitten)
        {
            int index = bitten ? 1 : 0;
            if (_appleArt[index] != null) return _appleArt[index];

            DrawingGroup group = new DrawingGroup();
            using (DrawingContext dc = group.Open())
            {
                StreamGeometry stem = new StreamGeometry();
                using (StreamGeometryContext ctx = stem.Open())
                {
                    ctx.BeginFigure(new Point(-0.5, -17.5), false, false);
                    ctx.QuadraticBezierTo(new Point(-2, -23.5), new Point(-6.8, -24.5), true, false);
                }
                stem.Freeze();
                dc.DrawGeometry(null, MakePen("#a87650", 2.6), stem);

                Brush red = MakeBrush("#ee1f25");
                Pen rim = MakePen("#df6b84", 2.4);

                if (!bitten)
                {
                    StreamGeometry body = new StreamGeometry();
                    using (StreamGeometryContext ctx = body.Open())
                    {
                        ctx.BeginFigure(new Point(0, -17.5), true, true);
                        ctx.BezierTo(new Point(6.5, -22), new Point(12.5, -18), new Point(12, -10), true, false);
                        ctx.BezierTo(new Point(11.5, -2.5), new Point(6.5, 0), new Point(0, -0.5), true, false);
                        ctx.BezierTo(new Point(-6.5, 0), new Point(-11.5, -2.5), new Point(-12, -10), true, false);
                        ctx.BezierTo(new Point(-12.5, -18), new Point(-6.5, -22), new Point(0, -17.5), true, false);
                    }
                    body.Freeze();
                    dc.DrawGeometry(red, rim, body);
                }
                else
                {
                    StreamGeometry body = new StreamGeometry();
                    using (StreamGeometryContext ctx = body.Open())
                    {
                        ctx.BeginFigure(new Point(0, -17.5), true, true);
                        ctx.BezierTo(new Point(4, -20.5), new Point(8.2, -19.5), new Point(9.8, -17.2), true, false);
                        ctx.QuadraticBezierTo(new Point(2.2, -11), new Point(9.2, -4.2), true, false);
                        ctx.BezierTo(new Point(7.2, -1.2), new Point(4, 0), new Point(0, -0.5), true, false);
                        ctx.BezierTo(new Point(-6.5, 0), new Point(-11.8, -2.5), new Point(-12, -10), true, false);
                        ctx.BezierTo(new Point(-12.2, -17.5), new Point(-7, -21), new Point(-5, -19.8), true, false);
                        ctx.QuadraticBezierTo(new Point(-2.5, -18.5), new Point(0, -17.5), true, false);
                    }
                    body.Freeze();
                    dc.DrawGeometry(red, rim, body);

                    StreamGeometry flesh = new StreamGeometry();
                    using (StreamGeometryContext ctx = flesh.Open())
                    {
                        ctx.BeginFigure(new Point(9.4, -16.8), true, true);
                        ctx.QuadraticBezierTo(new Point(2.4, -11), new Point(9, -4.5), true, false);
                        ctx.QuadraticBezierTo(new Point(6.2, -10.8), new Point(9.4, -16.8), true, false);
                    }
                    flesh.Freeze();
                    dc.DrawGeometry(MakeBrush("#ffef08"), MakePen("#f6e9b2", 2.0), flesh);
                }
            }
            group.Freeze();
            _appleArt[index] = group;
            return group;
        }

        private void DrawApple(DrawingContext dc, FoodItem f)
        {
            double sc = f.Sc * (f.Bites == 2 ? 0.74 : 0.92);
            dc.PushTransform(Place(f.X, f.Y, f.Flip * sc, sc));
            dc.DrawDrawing(GetAppleArt(f.Bites != 0));
            dc.Pop();
        }

        // ---------------------------------------------------------------- drink and ramp art

        private const int DrinkLevels = 48;            // liquid heights drawn; the steps are too small to see
        private static readonly DrawingGroup[] _drinkArt = new DrawingGroup[DrinkLevels + 1];
        private static readonly Pen RampPen = MakePen("#880015", 2.7);
        private static readonly SolidColorBrush RampBrush = MakeBrush("#dfbd94");
        private StreamGeometry _rampShape;
        private double _rampShapeH;

        private static double GlassHalfWidth(double height) { return 8.2 + 5.0 * (height - 6) / 52.0; }

        // The glass at a given liquid level, straw bending to the right. Each level is built once.
        private static DrawingGroup GetDrinkArt(int level)
        {
            if (_drinkArt[level] != null) return _drinkArt[level];

            Pen glassPen = MakePen("#c3c3c3", 2.7);
            Pen strawPen = MakePen("#ffcde0", 3.5);
            Point strawRim = new Point(6.4, -58.3);    // on the straight line from the bottom of the glass to the bend
            DrawingGroup group = new DrawingGroup();
            using (DrawingContext dc = group.Open())
            {
                dc.DrawEllipse(MakeBrush("#d2e8e7"), glassPen, new Point(0, -2.9), 12.6, 2.6);
                dc.DrawGeometry(MakeBrush("#dff6f6"), null, Shape(delegate(StreamGeometryContext ctx)
                {
                    ctx.BeginFigure(new Point(-GlassHalfWidth(58), -58), true, true);
                    ctx.LineTo(new Point(GlassHalfWidth(58), -58), true, false);
                    ctx.LineTo(new Point(GlassHalfWidth(6), -6), true, false);
                    ctx.LineTo(new Point(-GlassHalfWidth(6), -6), true, false);
                }));
                dc.DrawLine(strawPen, strawRim, new Point(-4.8, -9.6));

                if (level > 0)
                {
                    double top = 7 + 41 * level / (double)DrinkLevels;
                    double w = GlassHalfWidth(top);
                    SolidColorBrush juice = new SolidColorBrush(Color.FromArgb(120, 246, 168, 50));
                    dc.DrawGeometry(juice, null, Shape(delegate(StreamGeometryContext ctx)
                    {
                        ctx.BeginFigure(new Point(-w, -top), true, true);
                        ctx.QuadraticBezierTo(new Point(-0.5 * w, -top - 2.2), new Point(0, -top), true, false);
                        ctx.QuadraticBezierTo(new Point(0.5 * w, -top + 2.2), new Point(w, -top), true, false);
                        ctx.LineTo(new Point(GlassHalfWidth(7), -7), true, false);
                        ctx.LineTo(new Point(-GlassHalfWidth(7), -7), true, false);
                    }));
                    dc.DrawGeometry(null, MakePen("#efba66", 2.0), Shape(delegate(StreamGeometryContext ctx)
                    {
                        ctx.BeginFigure(new Point(1 - w, -top), false, false);
                        ctx.QuadraticBezierTo(new Point(-0.5 * w, -top - 2.2), new Point(0, -top), true, false);
                        ctx.QuadraticBezierTo(new Point(0.5 * w, -top + 2.2), new Point(w - 1, -top), true, false);
                    }));
                }

                for (int side = -1; side <= 1; side += 2)
                {
                    dc.DrawLine(glassPen, new Point(side * GlassHalfWidth(58), -58), new Point(side * GlassHalfWidth(6), -6));
                }
                dc.DrawEllipse(MakeBrush("#d2e8e7"), glassPen, new Point(0, -58.4), GlassHalfWidth(58), 2.9);

                dc.DrawGeometry(null, strawPen, Shape(delegate(StreamGeometryContext ctx)
                {
                    ctx.BeginFigure(strawRim, false, false);
                    ctx.LineTo(new Point(8.4, -67), true, true);
                    ctx.LineTo(new Point(StrawTipX, -StrawTipY), true, true);
                }));
                dc.DrawEllipse(MakeBrush("#b3909c"), null, new Point(StrawTipX, -StrawTipY), 1.8, 1.8);
            }
            group.Freeze();
            _drinkArt[level] = group;
            return group;
        }

        private static void DrawDrink(DrawingContext dc, DrinkScene s)
        {
            dc.PushTransform(Place(s.X, s.Y, s.Side * DrinkScale, DrinkScale * s.Sy));
            dc.DrawDrawing(GetDrinkArt((int)Math.Ceiling(s.Level * DrinkLevels)));
            dc.Pop();
        }

        private void DrawRamp(DrawingContext dc, DrinkScene s)
        {
            if (_rampShape == null || Math.Abs(_rampShapeH - s.RampH) > 0.05)
            {
                double h = s.RampH;
                _rampShapeH = h;
                _rampShape = Shape(delegate(StreamGeometryContext ctx)
                {
                    ctx.BeginFigure(new Point(1.4, -1.2), true, true);
                    ctx.LineTo(new Point(2.0, -0.5 * h), true, true);
                    for (int i = 0; i < RampTopX.Length - 1; i++)
                        ctx.LineTo(new Point(RampTopX[i], -h * RampTopY[i]), true, true);
                    ctx.LineTo(new Point(RampLen, -0.4), true, true);
                    ctx.LineTo(new Point(118, -1.0), true, true);
                    ctx.LineTo(new Point(62, -0.6), true, true);
                    ctx.LineTo(new Point(26, -1.6), true, true);
                });
            }
            dc.PushTransform(Place(s.RampX, s.GroundY, s.Side * DrinkScale, DrinkScale));
            dc.DrawGeometry(RampBrush, RampPen, _rampShape);
            dc.Pop();
        }

        // The sandwich artwork never changes, so it is built once and reused every frame
        private static DrawingGroup _subArt;
        private static readonly StreamGeometry[,] _subClips = new StreamGeometry[5, 5];

        private static DrawingGroup GetSubArt()
        {
            if (_subArt != null) return _subArt;

            DrawingGroup group = new DrawingGroup();
            using (DrawingContext dc = group.Open())
            {
                StreamGeometry bot = new StreamGeometry();
                using (StreamGeometryContext ctx = bot.Open())
                {
                    ctx.BeginFigure(new Point(-82, -11), true, true);
                    ctx.LineTo(new Point(79, -12), true, false);
                    ctx.QuadraticBezierTo(new Point(84, -6), new Point(74, -2.5), true, false);
                    ctx.QuadraticBezierTo(new Point(0, 1), new Point(-74, -2.5), true, false);
                    ctx.QuadraticBezierTo(new Point(-85, -4.5), new Point(-82, -11), true, false);
                }
                bot.Freeze();
                dc.DrawGeometry(MakeBrush("#fde0bc"), MakePen("#f2c297", 3.4), bot);

                StreamGeometry let = new StreamGeometry();
                using (StreamGeometryContext ctx = let.Open())
                {
                    ctx.BeginFigure(new Point(-83, -14.5), true, true);
                    ctx.BezierTo(new Point(-80, -6), new Point(-72, -3.5), new Point(-66, -9.5), true, false);
                    ctx.BezierTo(new Point(-60, -4.5), new Point(-51, -8.5), new Point(-46, -12), true, false);
                    ctx.BezierTo(new Point(-39, -6.5), new Point(-29, -7), new Point(-22, -11), true, false);
                    ctx.BezierTo(new Point(-14, -6.5), new Point(-2, -7.5), new Point(6, -11), true, false);
                    ctx.BezierTo(new Point(15, -6), new Point(27, -7), new Point(35, -11.5), true, false);
                    ctx.BezierTo(new Point(44, -6), new Point(55, -8), new Point(64, -12), true, false);
                    ctx.BezierTo(new Point(73, -11.5), new Point(82, -4.5), new Point(91, -7.5), true, false);
                    ctx.QuadraticBezierTo(new Point(96, -11), new Point(87, -16), true, false);
                    ctx.LineTo(new Point(-83, -15.5), true, false);
                }
                let.Freeze();
                dc.DrawGeometry(MakeBrush("#82e224"), MakePen("#14a828", 2.6), let);

                Brush tomFill = MakeBrush("#ec1c30");
                Pen tomPen = MakePen("#c91426", 1.8);
                for (int i = 0; i < TomatoXs.Length; i++)
                {
                    dc.DrawGeometry(tomFill, tomPen, MakeArcChord(TomatoXs[i], -14, 9, 4.5, 0, Math.PI));
                }

                Brush chFill = MakeBrush("#ffec1c");
                Pen chPen = MakePen("#e6c814", 1.8);
                for (int i = 0; i < CheeseQuads.Length; i++)
                {
                    double[] q = CheeseQuads[i];
                    StreamGeometry cg = new StreamGeometry();
                    using (StreamGeometryContext ctx = cg.Open())
                    {
                        ctx.BeginFigure(new Point(q[0], q[1]), true, true);
                        ctx.LineTo(new Point(q[2], q[3]), true, false);
                        ctx.LineTo(new Point(q[4], q[5]), true, false);
                        ctx.LineTo(new Point(q[6], q[7]), true, false);
                    }
                    cg.Freeze();
                    dc.DrawGeometry(chFill, chPen, cg);
                }

                StreamGeometry top = new StreamGeometry();
                using (StreamGeometryContext ctx = top.Open())
                {
                    ctx.BeginFigure(new Point(-84, -15.5), true, true);
                    ctx.BezierTo(new Point(-85, -29), new Point(-74, -36.5), new Point(-52, -36.5), true, false);
                    ctx.LineTo(new Point(-37, -36.5), true, false);
                    ctx.QuadraticBezierTo(new Point(-32, -39), new Point(-27, -36.5), true, false);
                    ctx.BezierTo(new Point(4, -37.5), new Point(38, -36.5), new Point(60, -34.5), true, false);
                    ctx.BezierTo(new Point(77, -32.5), new Point(84, -25.5), new Point(83, -16), true, false);
                    ctx.LineTo(new Point(-84, -15.5), true, false);
                }
                top.Freeze();
                dc.DrawGeometry(MakeBrush("#fce39e"), MakePen("#dec07c", 3.2), top);

                Brush scFill = MakeBrush("#fff7d9");
                Pen scPen = MakePen("#d8b770", 2.1);
                for (int i = 0; i < BunSlices.Length; i++)
                {
                    double x = BunSlices[i];
                    StreamGeometry sg = new StreamGeometry();
                    using (StreamGeometryContext ctx = sg.Open())
                    {
                        ctx.BeginFigure(new Point(x, -35.5), true, true);
                        ctx.QuadraticBezierTo(new Point(x + 7.5, -31), new Point(x + 10.5, -22.5), true, false);
                        ctx.QuadraticBezierTo(new Point(x + 3.5, -23.5), new Point(x - 2.5, -33.5), true, false);
                    }
                    sg.Freeze();
                    dc.DrawGeometry(scFill, scPen, sg);
                }
            }
            group.Freeze();
            _subArt = group;
            return group;
        }

        // Outline of what is left of a sandwich once bites have been taken from its left and/or right end
        private static StreamGeometry GetSubClip(int bitesL, int bitesR)
        {
            if (bitesL < 0) bitesL = 0;
            if (bitesL > 4) bitesL = 4;
            if (bitesR < 0) bitesR = 0;
            if (bitesR > 4) bitesR = 4;

            StreamGeometry g = _subClips[bitesL, bitesR];
            if (g != null) return g;

            bool hasL = bitesL > 0;
            bool hasR = bitesR > 0;
            double a = hasL ? -SubBiteCutX[bitesL - 1] : 0;
            double c = hasR ? SubBiteCutX[bitesR - 1] : 0;

            g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                // top-left corner, then across the top to the right-hand side
                ctx.BeginFigure(new Point(hasL ? a - 6 : -104, -50), true, true);
                ctx.LineTo(new Point(hasR ? c + 6 : 104, -50), true, false);

                // down the right-hand side (bitten edge, or straight)
                if (hasR)
                {
                    ctx.LineTo(new Point(c + 4, -35), true, false);
                    ctx.QuadraticBezierTo(new Point(c - 14, -22), new Point(c + 2, -10), true, false);
                    ctx.QuadraticBezierTo(new Point(c + 10, -5), new Point(c + 18, -2), true, false);
                    ctx.LineTo(new Point(c + 20, 6), true, false);
                }
                else
                {
                    ctx.LineTo(new Point(104, 6), true, false);
                }

                // along the bottom, then up the left-hand side (bitten edge, or straight)
                ctx.LineTo(new Point(hasL ? a - 20 : -104, 6), true, false);
                if (hasL)
                {
                    ctx.LineTo(new Point(a - 18, -2), true, false);
                    ctx.QuadraticBezierTo(new Point(a - 10, -5), new Point(a - 2, -10), true, false);
                    ctx.QuadraticBezierTo(new Point(a + 14, -22), new Point(a - 4, -35), true, false);
                }
            }
            g.Freeze();
            _subClips[bitesL, bitesR] = g;
            return g;
        }

        private void DrawSub(DrawingContext dc, FoodItem f)
        {
            dc.PushTransform(Place(f.X, f.Y, 1.12, 1.12 * f.Sy));

            bool clipped = f.Bites > 0 || f.BitesL > 0;
            if (clipped) dc.PushClip(GetSubClip(f.BitesL, f.Bites));
            dc.DrawDrawing(GetSubArt());
            if (clipped) dc.Pop();

            dc.Pop();
        }

        private void DrawParticles(DrawingContext dc)
        {
            for (int i = 0; i < _particles.Count; i++)
            {
                Particle p = _particles[i];
                if (p.Kind == 0)
                {
                    dc.DrawEllipse(_tearBrush, null, new Point(p.X, p.Y), 2.5, 2.5);
                }
                else if (p.Kind == 1)
                {
                    dc.DrawEllipse(BrushFor(p.Color), null, new Point(p.X, p.Y), 2.2, 2.2);
                }
                else if (p.Kind == 2)
                {
                    double prog = 1.0 - p.Life / p.MaxLife;
                    double alpha = prog < 0.2 ? prog / 0.2 : (prog > 0.7 ? (1.0 - prog) / 0.3 : 1.0);
                    double sz = p.Size * (0.7 + 0.5 * prog);
                    dc.PushOpacity(Clamp(alpha, 0, 1));
                    FormattedText ft = new FormattedText("z", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _zTypeface, sz, _zBrush);
                    dc.DrawText(ft, new Point(p.X - ft.Width * 0.5, p.Y - ft.Height * 0.5));
                    dc.Pop();
                }
                else
                {
                    double prog = 1.0 - p.Life / p.MaxLife;
                    double twinkle = 0.72 + 0.28 * Math.Sin(0.32 * _tickCount + p.Phase);
                    double alpha = (prog < 0.18 ? prog / 0.18 : (1.0 - prog) / 0.82) * twinkle;
                    double r = p.Size * (0.55 + 0.7 * Math.Sin(prog * Math.PI));

                    dc.PushOpacity(Clamp(alpha, 0, 1));
                    dc.PushTransform(new TranslateTransform(p.X, p.Y));
                    dc.PushTransform(new RotateTransform(p.Rot * 180.0 / Math.PI));

                    if (p.SubKind == 0)
                    {
                        dc.DrawEllipse(_sparkleHaloBrush, null, new Point(0, 0), r * 1.15, r * 1.15);
                        double inner = r * 0.26;
                        StreamGeometry star = new StreamGeometry();
                        using (StreamGeometryContext ctx = star.Open())
                        {
                            ctx.BeginFigure(new Point(0, -r), true, true);
                            ctx.LineTo(new Point(inner, -inner), true, false);
                            ctx.LineTo(new Point(r, 0), true, false);
                            ctx.LineTo(new Point(inner, inner), true, false);
                            ctx.LineTo(new Point(0, r), true, false);
                            ctx.LineTo(new Point(-inner, inner), true, false);
                            ctx.LineTo(new Point(-r, 0), true, false);
                            ctx.LineTo(new Point(-inner, -inner), true, false);
                        }
                        star.Freeze();
                        dc.DrawGeometry(BrushFor(p.Color), _sparklePen, star);
                    }
                    else
                    {
                        StreamGeometry dia = new StreamGeometry();
                        using (StreamGeometryContext ctx = dia.Open())
                        {
                            ctx.BeginFigure(new Point(0, -r), true, true);
                            ctx.LineTo(new Point(r * 0.65, 0), true, false);
                            ctx.LineTo(new Point(0, r), true, false);
                            ctx.LineTo(new Point(-r * 0.65, 0), true, false);
                        }
                        dia.Freeze();
                        dc.DrawGeometry(BrushFor(p.Color), _sparklePen, dia);
                    }

                    dc.Pop();
                    dc.Pop();
                    dc.Pop();
                }
            }
        }

        private static StreamGeometry MakeArcChord(double cx, double cy, double rx, double ry, double a0, double a1)
        {
            Point p0 = new Point(cx + rx * Math.Cos(a0), cy + ry * Math.Sin(a0));
            Point p1 = new Point(cx + rx * Math.Cos(a1), cy + ry * Math.Sin(a1));
            bool large = (a1 - a0) > Math.PI;
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(p0, true, true);
                ctx.ArcTo(p1, new Size(rx, ry), 0, large, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }

        private static double Hypot(double x, double y) { return Math.Sqrt(x * x + y * y); }
        private static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }
    }

    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            NativeMethods.EnableDpiAwareness();
            Application app = new Application();
            app.Run(new MainWindow());
        }
    }
}