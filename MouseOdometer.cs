using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Mouse Odometer")]
[assembly: System.Reflection.AssemblyDescription("Mouse travel counter widget")]
[assembly: System.Reflection.AssemblyProduct("Mouse Odometer")]
[assembly: System.Reflection.AssemblyVersion("1.4.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.4.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.4 Beta")]

namespace MouseOdometer
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (System.Threading.Mutex mutex = new System.Threading.Mutex(true, "MouseOdometer.SingleInstance", out created))
            {
                if (!created) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new OdometerForm());
            }
        }
    }

    public class OdometerForm : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE
        {
            public ushort usUsagePage;
            public ushort usUsage;
            public uint dwFlags;
            public IntPtr hwndTarget;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTHEADER
        {
            public uint dwType;
            public uint dwSize;
            public IntPtr hDevice;
            public IntPtr wParam;
        }

        [StructLayout(LayoutKind.Explicit)]
        struct RAWMOUSE
        {
            [FieldOffset(0)] public ushort usFlags;
            [FieldOffset(4)] public uint ulButtons;
            [FieldOffset(4)] public ushort usButtonFlags;
            [FieldOffset(6)] public ushort usButtonData;
            [FieldOffset(8)] public uint ulRawButtons;
            [FieldOffset(12)] public int lLastX;
            [FieldOffset(16)] public int lLastY;
            [FieldOffset(20)] public uint ulExtraInformation;
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);

        [DllImport("user32.dll")]
        static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);

        [StructLayout(LayoutKind.Sequential)]
        struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }

        const uint RIDEV_INPUTSINK = 0x00000100;
        const uint RID_INPUT = 0x10000003;
        const uint RIM_TYPEMOUSE = 0;
        const int WM_INPUT = 0x00FF;
        const int WM_WINDOWPOSCHANGING = 0x0046;
        const uint SWP_NOACTIVATE = 0x0010;
        static readonly IntPtr HWND_BOTTOM = (IntPtr)1;
        const double MoonKm = 384400.0;
        const string VersionLabel = "1.4 Beta";
        const string DonateUrl = "https://www.donationalerts.com/r/otvertka666";

        bool english;
        string T(string ru, string eng) { return english ? eng : ru; }

        double totalMeters;
        int clicksL;
        int clicksR;
        double scrollNotches;
        double dpi = 800.0;
        int savedX = -1;
        int savedY = -1;
        string statePath;
        bool dirty;
        bool tracking;
        bool firstRun;

        Timer uiTimer;
        Timer saveTimer;

        Font fCaption;
        Font fKm;
        Font fValue;
        Font fUnit;
        Font fStat;
        Font fNote;

        class Theme
        {
            public string Id;
            public string NameRu;
            public string NameEn;
            public Color Bg;
            public Color Border;
            public Color Caption;
            public Color Value;
            public Color Unit;
            public Color Km;
            public Color Stat;
            public Color Note;
            public Color Pct;
            public Color Version;
            public Color Link;
            public Color Track;
            public Color Fill;
            public Color Error;

            public Theme(string id, string nameRu, string nameEn, Color bg, Color border, Color caption, Color value, Color unit, Color km, Color stat, Color note, Color pct, Color version, Color link, Color track, Color fill, Color error)
            {
                Id = id;
                NameRu = nameRu;
                NameEn = nameEn;
                Bg = bg;
                Border = border;
                Caption = caption;
                Value = value;
                Unit = unit;
                Km = km;
                Stat = stat;
                Note = note;
                Pct = pct;
                Version = version;
                Link = link;
                Track = track;
                Fill = fill;
                Error = error;
            }
        }

        static readonly Theme[] Themes = new Theme[]
        {
            new Theme("midnight", "Полночь", "Midnight",
                Color.FromArgb(20, 20, 24), Color.FromArgb(44, 46, 56), Color.FromArgb(124, 130, 144),
                Color.FromArgb(242, 244, 249), Color.FromArgb(154, 160, 174), Color.FromArgb(188, 194, 205),
                Color.FromArgb(214, 218, 226), Color.FromArgb(140, 146, 160), Color.FromArgb(150, 156, 170),
                Color.FromArgb(96, 102, 118), Color.FromArgb(140, 170, 255), Color.FromArgb(40, 43, 54),
                Color.FromArgb(108, 140, 255), Color.FromArgb(210, 96, 96)),
            new Theme("oled", "OLED", "OLED",
                Color.FromArgb(0, 0, 0), Color.FromArgb(26, 26, 28), Color.FromArgb(110, 110, 116),
                Color.FromArgb(255, 255, 255), Color.FromArgb(150, 150, 155), Color.FromArgb(225, 225, 230),
                Color.FromArgb(240, 240, 245), Color.FromArgb(130, 130, 136), Color.FromArgb(150, 150, 155),
                Color.FromArgb(80, 80, 84), Color.FromArgb(0, 230, 118), Color.FromArgb(24, 24, 24),
                Color.FromArgb(0, 230, 118), Color.FromArgb(255, 90, 90)),
            new Theme("graphite", "Графит", "Graphite",
                Color.FromArgb(28, 28, 30), Color.FromArgb(58, 58, 60), Color.FromArgb(142, 142, 147),
                Color.FromArgb(245, 245, 247), Color.FromArgb(170, 170, 175), Color.FromArgb(200, 200, 205),
                Color.FromArgb(225, 225, 230), Color.FromArgb(152, 152, 157), Color.FromArgb(160, 160, 165),
                Color.FromArgb(100, 100, 105), Color.FromArgb(10, 132, 255), Color.FromArgb(44, 44, 46),
                Color.FromArgb(10, 132, 255), Color.FromArgb(255, 69, 58)),
            new Theme("nord", "Nord", "Nord",
                Color.FromArgb(46, 52, 64), Color.FromArgb(59, 66, 82), Color.FromArgb(136, 146, 168),
                Color.FromArgb(236, 239, 244), Color.FromArgb(180, 190, 210), Color.FromArgb(200, 208, 220),
                Color.FromArgb(220, 228, 240), Color.FromArgb(150, 160, 180), Color.FromArgb(160, 170, 190),
                Color.FromArgb(100, 110, 130), Color.FromArgb(136, 192, 208), Color.FromArgb(59, 66, 82),
                Color.FromArgb(136, 192, 208), Color.FromArgb(191, 97, 106)),
            new Theme("dracula", "Dracula", "Dracula",
                Color.FromArgb(40, 42, 54), Color.FromArgb(68, 71, 90), Color.FromArgb(147, 153, 178),
                Color.FromArgb(248, 248, 242), Color.FromArgb(180, 185, 205), Color.FromArgb(210, 214, 230),
                Color.FromArgb(230, 234, 244), Color.FromArgb(160, 165, 190), Color.FromArgb(170, 175, 200),
                Color.FromArgb(100, 105, 130), Color.FromArgb(189, 147, 249), Color.FromArgb(68, 71, 90),
                Color.FromArgb(189, 147, 249), Color.FromArgb(255, 85, 85)),
            new Theme("amber", "Янтарь", "Amber",
                Color.FromArgb(26, 20, 14), Color.FromArgb(58, 46, 32), Color.FromArgb(160, 130, 95),
                Color.FromArgb(255, 236, 200), Color.FromArgb(200, 170, 130), Color.FromArgb(230, 200, 160),
                Color.FromArgb(240, 220, 190), Color.FromArgb(170, 140, 105), Color.FromArgb(180, 150, 110),
                Color.FromArgb(110, 85, 60), Color.FromArgb(255, 176, 59), Color.FromArgb(58, 46, 32),
                Color.FromArgb(240, 150, 50), Color.FromArgb(224, 94, 58))
        };

        string themeId = "midnight";

        Color cBg = Color.FromArgb(20, 20, 24);
        Color cBorder = Color.FromArgb(44, 46, 56);
        Color cCaption = Color.FromArgb(124, 130, 144);
        Color cValue = Color.FromArgb(242, 244, 249);
        Color cUnit = Color.FromArgb(154, 160, 174);
        Color cKm = Color.FromArgb(188, 194, 205);
        Color cStat = Color.FromArgb(214, 218, 226);
        Color cNote = Color.FromArgb(140, 146, 160);
        Color cPct = Color.FromArgb(150, 156, 170);
        Color cVersion = Color.FromArgb(96, 102, 118);
        Color cLink = Color.FromArgb(140, 170, 255);
        Color cTrack = Color.FromArgb(40, 43, 54);
        Color cFill = Color.FromArgb(108, 140, 255);
        Color cError = Color.FromArgb(210, 96, 96);

        void ApplyTheme(string id)
        {
            Theme th = Themes[0];
            for (int i = 0; i < Themes.Length; i++)
            {
                if (Themes[i].Id == id) { th = Themes[i]; break; }
            }
            themeId = th.Id;
            cBg = th.Bg;
            cBorder = th.Border;
            cCaption = th.Caption;
            cValue = th.Value;
            cUnit = th.Unit;
            cKm = th.Km;
            cStat = th.Stat;
            cNote = th.Note;
            cPct = th.Pct;
            cVersion = th.Version;
            cLink = th.Link;
            cTrack = th.Track;
            cFill = th.Fill;
            cError = th.Error;
            BackColor = cBg;
            Invalidate();
        }

        string ThemeLabel(Theme th)
        {
            return T(th.NameRu, th.NameEn);
        }

        bool dragging;
        Point dragOffset;
        Rectangle linkRect;

        public OdometerForm()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = false;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(236, 226);
            BackColor = cBg;

            fCaption = new Font("Segoe UI", 7.5f, FontStyle.Regular, GraphicsUnit.Point);
            fKm = new Font("Segoe UI", 10.5f, FontStyle.Regular, GraphicsUnit.Point);
            fValue = new Font("Segoe UI Light", 18f, FontStyle.Regular, GraphicsUnit.Point);
            fUnit = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            fStat = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            fNote = new Font("Segoe UI", 8.5f, FontStyle.Italic, GraphicsUnit.Point);

            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MouseOdometer");
            Directory.CreateDirectory(dir);
            statePath = Path.Combine(dir, "state.txt");
            firstRun = !File.Exists(statePath);
            english = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "ru";
            LoadState();
            ApplyTheme(themeId);
            Text = T("Пробег мыши", "Mouse Odometer");

            int x = Screen.PrimaryScreen.WorkingArea.Right - Width - 24;
            int y = Screen.PrimaryScreen.WorkingArea.Top + 24;
            if (savedX >= 0 && savedY >= 0)
            {
                x = savedX;
                y = savedY;
            }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            if (x + Width > wa.Right - 8) x = wa.Right - Width - 12;
            if (y + Height > wa.Bottom - 8) y = wa.Bottom - Height - 12;
            if (x < wa.Left) x = wa.Left;
            if (y < wa.Top) y = wa.Top;
            Location = new Point(x, y);

            BuildMenu();
            if (firstRun) SetAutoStart(true);
            RefreshAutoStartCheck();

            uiTimer = new Timer();
            uiTimer.Interval = 100;
            uiTimer.Tick += delegate
            {
                if (dirty)
                {
                    dirty = false;
                    Invalidate();
                }
            };
            uiTimer.Start();

            saveTimer = new Timer();
            saveTimer.Interval = 5000;
            saveTimer.Tick += delegate { SaveState(); };
            saveTimer.Start();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateRegion();

            RAWINPUTDEVICE[] rid = new RAWINPUTDEVICE[1];
            rid[0].usUsagePage = 0x01;
            rid[0].usUsage = 0x02;
            rid[0].dwFlags = RIDEV_INPUTSINK;
            rid[0].hwndTarget = Handle;
            tracking = RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
        }

        static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        void UpdateRegion()
        {
            using (GraphicsPath p = RoundedRect(new Rectangle(0, 0, Width, Height), 14))
            {
                Region = new Region(p);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            using (GraphicsPath p = RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), 14))
            {
                using (SolidBrush b = new SolidBrush(cBg)) g.FillPath(b, p);
                using (Pen pen = new Pen(cBorder)) g.DrawPath(pen, p);
            }

            using (SolidBrush bc = new SolidBrush(cCaption))
                g.DrawString(T("ПРОБЕГ КУРСОРА", "MOUSE ODOMETER"), fCaption, bc, 14, 8);

            double mRounded = Math.Round(totalMeters, 2);
            string mValue = mRounded.ToString("0.00");
            string kmValue = (mRounded / 1000.0).ToString("0.#####");

            SizeF ks = g.MeasureString(kmValue, fKm);
            using (SolidBrush bk = new SolidBrush(cKm))
                g.DrawString(kmValue, fKm, bk, 14, 25);
            using (SolidBrush bku = new SolidBrush(cCaption))
                g.DrawString(T("км", "km"), fKm, bku, 14 + ks.Width - 1, 25);

            SizeF ms = g.MeasureString(mValue, fValue);
            using (SolidBrush bv = new SolidBrush(cValue))
                g.DrawString(mValue, fValue, bv, 12, 44);
            using (SolidBrush bmu = new SolidBrush(cUnit))
                g.DrawString(T("м", "m"), fUnit, bmu, 12 + ms.Width - 3, 58);

            using (Pen sep = new Pen(cBorder))
            {
                g.DrawLine(sep, 14, 82, Width - 14, 82);
                g.DrawLine(sep, 14, 120, Width - 14, 120);
            }

            using (SolidBrush bl = new SolidBrush(cCaption))
            {
                g.DrawString(T("КЛИКИ", "CLICKS"), fCaption, bl, 14, 88);
                g.DrawString(T("ПРОКРУТКА", "SCROLL"), fCaption, bl, 14, 104);
                g.DrawString(T("ДОСТИЖЕНИЯ", "ACHIEVEMENTS"), fCaption, bl, 14, 126);
            }

            using (SolidBrush bst = new SolidBrush(cStat))
            {
                g.DrawString(T("ЛКМ ", "LMB ") + clicksL + " · " + T("ПКМ ", "RMB ") + clicksR, fStat, bst, 72, 87);

                double sMeters = Math.Round(Math.Abs(scrollNotches) * 0.05, 2);
                string sKm = (sMeters / 1000.0).ToString("0.#####");
                g.DrawString(sKm + T(" км · ", " km · ") + sMeters.ToString("0.00") + T(" м", " m"), fStat, bst, 72, 103);

                g.DrawString(AchievementText(), fStat, bst, 14, 138);
            }

            if (!tracking)
            {
                using (SolidBrush be = new SolidBrush(cError))
                    g.DrawString(T("нет доступа к мыши", "no mouse access"), fCaption, be, 14, 154);
            }
            else
            {
                using (SolidBrush bn = new SolidBrush(cNote))
                    g.DrawString(ComparisonText(totalMeters), fNote, bn, 14, 152);
            }

            using (Pen sep3 = new Pen(cBorder))
                g.DrawLine(sep3, 14, 166, Width - 14, 166);

            using (SolidBrush bl2 = new SolidBrush(cCaption))
                g.DrawString(T("ДО ЛУНЫ", "TO THE MOON"), fCaption, bl2, 14, 172);

            double moonProgress = totalMeters / 1000.0 / MoonKm;
            if (moonProgress < 0) moonProgress = 0;
            if (moonProgress > 1) moonProgress = 1;
            string moonPct = (moonProgress * 100.0).ToString("0.000000") + "%";

            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Far;
                sf.LineAlignment = StringAlignment.Near;

                using (SolidBrush bp = new SolidBrush(cPct))
                    g.DrawString(moonPct, fCaption, bp, new RectangleF(0, 172, Width - 14, 14), sf);

                using (SolidBrush bver = new SolidBrush(cVersion))
                    g.DrawString(VersionLabel, fCaption, bver, new RectangleF(0, 214, Width - 14, 14), sf);
            }

            string donate = "♥ donationalerts.com/r/otvertka666";
            using (SolidBrush bd = new SolidBrush(cLink))
            {
                g.DrawString(donate, fCaption, bd, 14, 202);
                SizeF ds = g.MeasureString(donate, fCaption);
                linkRect = new Rectangle(14, 201, (int)Math.Ceiling(ds.Width), 14);
            }

            int barX = 14;
            int barY = 186;
            int barW = Width - 28;
            int barH = 5;

            using (GraphicsPath track = RoundedRect(new Rectangle(barX, barY, barW, barH), 2))
            {
                using (SolidBrush tb = new SolidBrush(cTrack))
                    g.FillPath(tb, track);
            }

            int fillW = (int)Math.Round(barW * moonProgress);
            if (fillW < 3 && totalMeters > 0) fillW = 3;
            if (fillW > 0)
            {
                using (GraphicsPath fill = RoundedRect(new Rectangle(barX, barY, fillW, barH), 2))
                {
                    using (SolidBrush fb = new SolidBrush(cFill))
                        g.FillPath(fb, fill);
                }
            }
        }

        static readonly double[] Milestones = { 100, 500, 1000, 5000, 10000, 21100, 42195, 100000 };
        static readonly string[] MilestoneNamesRu = { "100 м", "500 м", "1 км", "5 км", "10 км", "21,1 км", "42,195 км", "100 км" };
        static readonly string[] MilestoneNamesEn = { "100 m", "500 m", "1 km", "5 km", "10 km", "21.1 km", "42.195 km", "100 km" };

        string AchievementText()
        {
            int achieved = 0;
            while (achieved < Milestones.Length && totalMeters >= Milestones[achieved]) achieved++;
            if (achieved >= Milestones.Length) return T("8/8 · марафон пройден", "8/8 · marathon done");
            double next = Milestones[achieved];
            int pct = (int)Math.Round(totalMeters / next * 100.0);
            if (pct > 100) pct = 100;
            if (pct < 0) pct = 0;
            string label = (english ? MilestoneNamesEn : MilestoneNamesRu)[achieved];
            return achieved + "/" + Milestones.Length + T(" · до ", " · next: ") + label + " " + pct + "%";
        }

        string ComparisonText(double m)
        {
            if (english)
            {
                if (m < 12) return "less than a bus";
                if (m < 105) return "like " + (m / 12.0).ToString("0.#") + " buses";
                if (m < 400) return "like " + (m / 105.0).ToString("0.#") + " football fields";
                if (m < 42195) return "like " + (m / 400.0).ToString("0.#") + " laps of a stadium";
                return "like " + (m / 42195.0).ToString("0.#") + " marathons";
            }
            if (m < 12) return "меньше автобуса";
            if (m < 105) return "как " + (m / 12.0).ToString("0.#") + " автобуса";
            if (m < 400) return "как " + (m / 105.0).ToString("0.#") + " футбольных поля";
            if (m < 42195) return "как " + (m / 400.0).ToString("0.#") + " круга по стадиону";
            return "как " + (m / 42195.0).ToString("0.#") + " марафона";
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_INPUT) HandleRawInput(m.LParam);
            if (m.Msg == WM_WINDOWPOSCHANGING)
            {
                WINDOWPOS wp = (WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(WINDOWPOS));
                wp.hwndInsertAfter = HWND_BOTTOM;
                wp.flags |= SWP_NOACTIVATE;
                Marshal.StructureToPtr(wp, m.LParam, false);
            }
            base.WndProc(ref m);
        }

        void HandleRawInput(IntPtr hRawInput)
        {
            uint headerSize = (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER));
            uint size = 0;
            GetRawInputData(hRawInput, RID_INPUT, IntPtr.Zero, ref size, headerSize);
            if (size == 0) return;

            IntPtr buf = Marshal.AllocHGlobal((int)size);
            try
            {
                uint got = GetRawInputData(hRawInput, RID_INPUT, buf, ref size, headerSize);
                if (got != size) return;

                RAWINPUTHEADER hdr = (RAWINPUTHEADER)Marshal.PtrToStructure(buf, typeof(RAWINPUTHEADER));
                if (hdr.dwType != RIM_TYPEMOUSE) return;

                IntPtr pMouse = new IntPtr(buf.ToInt64() + headerSize);
                RAWMOUSE mouse = (RAWMOUSE)Marshal.PtrToStructure(pMouse, typeof(RAWMOUSE));

                if ((mouse.usButtonFlags & 0x0001) != 0) { clicksL++; dirty = true; }
                if ((mouse.usButtonFlags & 0x0004) != 0) { clicksR++; dirty = true; }
                if ((mouse.usButtonFlags & 0x0400) != 0)
                {
                    short delta = (short)mouse.usButtonData;
                    scrollNotches += Math.Abs(delta) / 120.0;
                    dirty = true;
                }

                if ((mouse.usFlags & 0x01) != 0) return; // absolute coordinates: touch/tablet

                double dx = mouse.lLastX;
                double dy = mouse.lLastY;
                double counts = Math.Sqrt(dx * dx + dy * dy);
                if (counts > 0)
                {
                    totalMeters += counts / dpi * 0.0254;
                    dirty = true;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                if (linkRect.Contains(e.Location))
                {
                    OpenDonate();
                    return;
                }
                dragging = true;
                dragOffset = e.Location;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging)
            {
                Location = new Point(Location.X + e.X - dragOffset.X, Location.Y + e.Y - dragOffset.Y);
                Cursor = Cursors.Default;
            }
            else
            {
                Cursor = linkRect.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging)
            {
                dragging = false;
                SaveState();
            }
        }

        ContextMenuStrip menu;

        void BuildMenu()
        {
            menu = new ContextMenuStrip();

            ToolStripMenuItem donate = new ToolStripMenuItem(T("Поддержать проект", "Support the project"));
            donate.Click += delegate { OpenDonate(); };
            menu.Items.Add(donate);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem reset = new ToolStripMenuItem(T("Сбросить пробег", "Reset mileage"));
            reset.Click += delegate
            {
                totalMeters = 0;
                clicksL = 0;
                clicksR = 0;
                scrollNotches = 0;
                dirty = true;
                Invalidate();
                SaveState();
            };

            ToolStripMenuItem auto = new ToolStripMenuItem(T("Автозапуск", "Run at startup"));
            auto.CheckOnClick = true;
            auto.Checked = IsAutoStart();
            auto.CheckedChanged += delegate { SetAutoStart(auto.Checked); };
            auto.Name = "auto";

            ToolStripMenuItem lang = new ToolStripMenuItem(T("Язык: English", "Language: Русский"));
            lang.Click += delegate
            {
                english = !english;
                Text = T("Пробег мыши", "Mouse Odometer");
                dirty = true;
                SaveState();
                BuildMenu();
                Invalidate();
            };

            ToolStripMenuItem theme = new ToolStripMenuItem(T("Тема", "Theme"));
            for (int i = 0; i < Themes.Length; i++)
            {
                Theme th = Themes[i];
                ToolStripMenuItem themeItem = new ToolStripMenuItem(ThemeLabel(th));
                themeItem.Checked = th.Id == themeId;
                string id = th.Id;
                themeItem.Click += delegate
                {
                    ApplyTheme(id);
                    SaveState();
                    BuildMenu();
                };
                theme.DropDownItems.Add(themeItem);
            }

            ToolStripMenuItem exit = new ToolStripMenuItem(T("Выход", "Exit"));
            exit.Click += delegate { SaveState(); Close(); };

            menu.Items.Add(reset);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(auto);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(lang);
            menu.Items.Add(theme);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exit);
            ContextMenuStrip = menu;
        }

        void RefreshAutoStartCheck()
        {
            if (menu == null) return;
            ToolStripItem item = menu.Items["auto"];
            if (item is ToolStripMenuItem) ((ToolStripMenuItem)item).Checked = IsAutoStart();
        }

        static void OpenDonate()
        {
            try { System.Diagnostics.Process.Start(DonateUrl); } catch { }
        }

        const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValueName = "MouseOdometer";

        static bool IsAutoStart()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
            {
                return k != null && k.GetValue(RunValueName) != null;
            }
        }

        static void SetAutoStart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (k == null) return;
                    if (on) k.SetValue(RunValueName, "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue(RunValueName, false);
                }
            }
            catch { }
        }

        void LoadState()
        {
            try
            {
                if (!File.Exists(statePath)) return;
                foreach (string line in File.ReadAllLines(statePath))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim();
                    string v = line.Substring(i + 1).Trim();
                    if (k == "total")
                    {
                        double val;
                        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out val)) totalMeters = val;
                    }
                    else if (k == "dpi")
                    {
                        double val;
                        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out val) && val > 50 && val < 10000) dpi = val;
                    }
                    else if (k == "x")
                    {
                        int val;
                        if (int.TryParse(v, out val)) savedX = val;
                    }
                    else if (k == "y")
                    {
                        int val;
                        if (int.TryParse(v, out val)) savedY = val;
                    }
                    else if (k == "clicks_l")
                    {
                        int val;
                        if (int.TryParse(v, out val)) clicksL = val;
                    }
                    else if (k == "clicks_r")
                    {
                        int val;
                        if (int.TryParse(v, out val)) clicksR = val;
                    }
                    else if (k == "scroll")
                    {
                        double val;
                        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out val)) scrollNotches = Math.Abs(val);
                    }
                    else if (k == "lang")
                    {
                        if (v == "en") english = true;
                        else if (v == "ru") english = false;
                    }
                    else if (k == "theme")
                    {
                        if (v.Length > 0) themeId = v;
                    }
                }
            }
            catch { }
        }

        void SaveState()
        {
            try
            {
                string text =
                    "total=" + totalMeters.ToString("R", CultureInfo.InvariantCulture) + Environment.NewLine +
                    "clicks_l=" + clicksL + Environment.NewLine +
                    "clicks_r=" + clicksR + Environment.NewLine +
                    "scroll=" + scrollNotches.ToString("R", CultureInfo.InvariantCulture) + Environment.NewLine +
                    "dpi=" + dpi.ToString(CultureInfo.InvariantCulture) + Environment.NewLine +
                    "lang=" + (english ? "en" : "ru") + Environment.NewLine +
                    "theme=" + themeId + Environment.NewLine +
                    "x=" + Location.X + Environment.NewLine +
                    "y=" + Location.Y + Environment.NewLine;
                File.WriteAllText(statePath, text);
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveState();
            base.OnFormClosing(e);
        }
    }
}
