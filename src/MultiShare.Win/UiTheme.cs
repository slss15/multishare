using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MultiShare
{
    /// <summary>统一的配色、字体和绘制工具（全部自绘，不依赖第三方 UI 库）</summary>
    internal static class Ui
    {
        public static readonly Color Primary = Color.FromArgb(31, 111, 235);
        public static readonly Color PrimaryDeep = Color.FromArgb(24, 92, 205);
        public static readonly Color PrimarySoft = Color.FromArgb(234, 243, 255);
        public static readonly Color Bg = Color.FromArgb(243, 244, 246);
        public static readonly Color Card = Color.White;
        public static readonly Color Border = Color.FromArgb(226, 229, 234);
        public static readonly Color BorderSoft = Color.FromArgb(238, 240, 243);
        public static readonly Color TextMain = Color.FromArgb(31, 35, 40);
        public static readonly Color TextMuted = Color.FromArgb(107, 114, 128);
        public static readonly Color Green = Color.FromArgb(22, 163, 74);
        public static readonly Color GreenSoft = Color.FromArgb(235, 248, 240);
        public static readonly Color Red = Color.FromArgb(200, 40, 40);
        public static readonly Color RedSoft = Color.FromArgb(253, 242, 242);
        public static readonly Color Hover = Color.FromArgb(245, 246, 248);

        /// <summary>
        /// 界面几何缩放系数（= 屏幕 DPI / 96：100% → 1，125% → 1.25，150% → 1.5）。
        /// 控件尺寸、坐标、内边距都乘它放大一次。
        /// </summary>
        public static float K = 1f;

        /// <summary>
        /// 字体的额外系数。正常情况下恒为 1：WinForms 的字号是「磅」，GDI 会按屏幕 DPI 自动放大，
        /// 所以 150% 下 9pt 本来就是 1.5 倍像素；如果这里再乘一次 K 就成了 2.25 倍，文字会撑破控件。
        /// 只有在用 MULTISHARE_UI_SCALE 在 100% 屏幕上强制模拟高 DPI 时，它才等于 K。
        /// </summary>
        public static float FontK = 1f;

        public static int S(float v)
        {
            return (int)Math.Round(v * K);
        }

        public static Font F(float size, FontStyle style = FontStyle.Regular)
        {
            return new Font("Microsoft YaHei UI", size * FontK, style);
        }

        /// <summary>
        /// 取控件真正该铺的底色的：控件自己是透明（或半透明）就往上找父容器。
        /// 自绘控件在 125% / 150% 缩放下如果直接画在半透明背景上，边缘会漏出黑底，
        /// 这就是「按钮出现黑边框」的来源，所以统一用它铺底。
        /// </summary>
        public static Color EffectiveBack(Control c)
        {
            while (c != null)
            {
                Color b = c.BackColor;
                if (b.A == 255) return b;
                c = c.Parent;
            }
            return Bg;
        }

        public static Font Glyph(float size)
        {
            return new Font("Segoe MDL2 Assets", size * FontK);
        }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = radius * 2;
            if (d <= 0 || r.Width <= d || r.Height <= d)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public const TextFormatFlags LeftCenter = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        public const TextFormatFlags CenterAll = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;

        /// <summary>统一的表格外观（扁平、交替行、行高 34）</summary>
        public static DataGridView CreateGrid()
        {
            var g = new DataGridView
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackgroundColor = Card,
                GridColor = BorderSoft,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single,
                EnableHeadersVisualStyles = false,
                RowHeadersVisible = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AllowUserToOrderColumns = false,
                MultiSelect = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ColumnHeadersHeight = S(40),
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                Font = F(9.5f)
            };
            g.RowTemplate.Height = S(34);
            g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(250, 251, 252),
                ForeColor = TextMuted,
                Font = F(9f, FontStyle.Bold),
                SelectionBackColor = Color.FromArgb(250, 251, 252),
                SelectionForeColor = TextMuted,
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 0)
            };
            g.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Card,
                ForeColor = TextMain,
                Font = F(9.5f),
                SelectionBackColor = PrimarySoft,
                SelectionForeColor = TextMain,
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 0)
            };
            g.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(250, 251, 253),
                ForeColor = TextMain,
                SelectionBackColor = PrimarySoft,
                SelectionForeColor = TextMain,
                Padding = new Padding(10, 0, 0, 0)
            };
            return g;
        }

        /// <summary>统一的输入框</summary>
        public static TextBox CreateInput()
        {
            return new TextBox
            {
                BorderStyle = BorderStyle.FixedSingle,
                Font = F(9.5f),
                BackColor = Card,
                ForeColor = TextMain
            };
        }

        /// <summary>字段上方的小标签</summary>
        public static Label CreateFieldLabel(string text, int x, int y)
        {
            return new Label
            {
                Text = text,
                Font = F(8.5f),
                ForeColor = TextMuted,
                AutoSize = true,
                Location = new Point(x, y),
                BackColor = Color.Transparent
            };
        }
    }

    /// <summary>扁平圆角按钮：普通 / 主色 / 危险 三种（纯自绘，配色与卡片完全一致）</summary>
    public class FlatButton : Button
    {
        public enum Kind { Normal, Primary, Danger }

        private Kind _kind = Kind.Normal;
        private bool _hover, _press;
        public int Radius = 6;

        /// <summary>圆角半径跟随 DPI 缩放（150% 下 6 → 9），描边和圆角才不会显得偏小</summary>
        private int ScaledRadius { get { return Math.Max(1, Ui.S(Radius)); } }

        public Kind Style
        {
            get { return _kind; }
            set { _kind = value; Invalidate(); }
        }

        public FlatButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            FlatAppearance.MouseOverBackColor = Color.Transparent;
            FlatAppearance.MouseDownBackColor = Color.Transparent;
            UseVisualStyleBackColor = false;
            BackColor = Color.Transparent;
            Font = Ui.F(9f);
            Size = new Size(96, 34);
            Cursor = Cursors.Hand;
        }

        /// <summary>
        /// 把按钮窗口本身裁成圆角。系统会在按钮窗口的外沿（上边和左边）画一圈深色细线，
        /// 这部分不属于自绘内容，只能靠裁掉窗口外形来去掉。必须和 OnPaint 里的铺底一起用。
        /// </summary>
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width <= 0 || Height <= 0) return;
            var old = Region;
            using (var p = Ui.Round(new Rectangle(0, 0, Width, Height), ScaledRadius))
                Region = new Region(p);
            if (old != null) old.Dispose();
        }

        /// <summary>自己铺底：透明背景在高 DPI 下不铺底会漏出黑边，这就是「按钮有黑框」的来源</summary>
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (var b = new SolidBrush(Ui.EffectiveBack(Parent))) e.Graphics.FillRectangle(b, ClientRectangle);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _press = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _press = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _press = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 圆角的抗锯齿边缘会和「这一层底下的像素」混合；如果底下没铺满就是黑色。
            // 所以在画圆角的同一块画布上先铺一遍父容器底色，边缘过渡色才正确。
            using (var bg = new SolidBrush(Ui.EffectiveBack(Parent))) g.FillRectangle(bg, ClientRectangle);

            Color fill, border, fore;
            if (!Enabled)
            {
                fill = Color.FromArgb(247, 248, 250);
                border = Ui.BorderSoft;
                fore = Color.FromArgb(166, 172, 181);
            }
            else if (_kind == Kind.Primary)
            {
                fill = _press ? Ui.PrimaryDeep : (_hover ? Color.FromArgb(28, 102, 216) : Ui.Primary);
                border = fill;
                fore = Color.White;
            }
            else if (_kind == Kind.Danger)
            {
                fill = _hover ? Ui.RedSoft : Ui.Card;
                border = Color.FromArgb(248, 204, 204);
                fore = Ui.Red;
            }
            else
            {
                fill = _press ? Color.FromArgb(233, 236, 239) : (_hover ? Ui.Hover : Ui.Card);
                border = Ui.Border;
                fore = Ui.TextMain;
            }

            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Ui.Round(r, ScaledRadius))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                using (var p = new Pen(border)) g.DrawPath(p, path);
            }
            TextRenderer.DrawText(g, Text, Font, r, fore, Ui.CenterAll);
        }
    }

    /// <summary>圆角白色卡片容器</summary>
    public class CardPanel : Panel
    {
        public int Radius = 10;
        private bool _noBorder;

        public bool NoBorder
        {
            get { return _noBorder; }
            set { _noBorder = value; Invalidate(); }
        }

        public CardPanel()
        {
            DoubleBuffered = true;
            BackColor = Ui.Card;
            Padding = new Padding(16);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ApplyRegion();
        }

        private void ApplyRegion()
        {
            if (Width <= 0 || Height <= 0) return;
            using (var p = Ui.Round(new Rectangle(0, 0, Width, Height), Radius))
            {
                var old = Region;
                Region = new Region(p);
                if (old != null) old.Dispose();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_noBorder) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Ui.Round(new Rectangle(0, 0, Width - 1, Height - 1), Radius))
            using (var pen = new Pen(Ui.Border)) e.Graphics.DrawPath(pen, p);
        }
    }

    /// <summary>概览页的状态卡：标题 + 圆点状态 + 副说明</summary>
    public class StatusCard : CardPanel
    {
        private bool _ok;
        private string _value = "已停止";
        private string _sub = "";

        public bool Ok { get { return _ok; } set { _ok = value; Invalidate(); } }
        public string Value { get { return _value; } set { _value = value; Invalidate(); } }
        public string Sub { get { return _sub; } set { _sub = value; Invalidate(); } }

        /// <summary>卡片右上角的操作按钮（可按卡片需要显示/隐藏）</summary>
        public FlatButton Action { get; private set; }

        public StatusCard()
        {
            Padding = new Padding(18);
            Action = new FlatButton
            {
                Size = new Size(64, 28),
                Font = Ui.F(8.5f),
                Text = "启动",
                Visible = false
            };
            Controls.Add(Action);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (Action != null && Action.Visible)
            {
                float k = Ui.K;
                // 按钮放到「状态值」这一行的右端，标题就能用满整卡宽度，窄卡片也不会被省略号切掉
                Action.Left = Width - Action.Width - (int)Math.Round(14 * k);
                Action.Top = (int)Math.Round(38 * k);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 按当前 DPI 缩放绘制坐标，125% / 150% 缩放下文字与圆点位置才不会错位
            float k = Ui.K;
            Func<float, int> S = v => (int)Math.Round(v * k);

            // 标题铺满整卡宽度（按钮已经让到下面一行，不再抢标题位置）
            TextRenderer.DrawText(g, Text, Ui.F(9f), new Rectangle(S(18), S(14), Math.Max(S(40), Width - S(36)), S(20)),
                Ui.TextMuted, Ui.LeftCenter | TextFormatFlags.EndEllipsis);

            using (var b = new SolidBrush(_ok ? Ui.Green : Color.FromArgb(158, 160, 165)))
                g.FillEllipse(b, S(18), S(49), S(9), S(9));

            int valueW = Width - S(52);
            if (Action != null && Action.Visible) valueW = Math.Max(S(40), Action.Left - S(8) - S(34));
            TextRenderer.DrawText(g, _value, Ui.F(12.5f, FontStyle.Bold),
                new Rectangle(S(34), S(40), valueW, S(28)), _ok ? Ui.TextMain : Ui.TextMuted,
                Ui.LeftCenter | TextFormatFlags.EndEllipsis);

            if (!string.IsNullOrEmpty(_sub))
                TextRenderer.DrawText(g, _sub, Ui.F(8.5f), new Rectangle(S(18), S(70), Width - S(36), S(20)), Ui.TextMuted,
                    Ui.LeftCenter | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>左侧导航按钮</summary>
    public class NavButton : Control
    {
        public string Glyph = "";
        private bool _selected, _hover;

        public bool Selected
        {
            get { return _selected; }
            set { _selected = value; Invalidate(); }
        }

        public NavButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            Height = 44;
            Font = Ui.F(10f);
            Cursor = Cursors.Hand;
            BackColor = Color.Transparent;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (var b = new SolidBrush(Ui.EffectiveBack(Parent))) e.Graphics.FillRectangle(b, ClientRectangle);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float k = Ui.K;
            Func<float, int> S = v => (int)Math.Round(v * k);

            if (_selected)
            {
                var r = new Rectangle(0, 0, Width - 1, Height - 1);
                using (var path = Ui.Round(r, S(8)))
                using (var b = new SolidBrush(Ui.PrimarySoft)) g.FillPath(b, path);
                using (var b = new SolidBrush(Ui.Primary)) g.FillRectangle(b, 0, S(10), S(3), Height - S(20));
            }
            else if (_hover)
            {
                var r = new Rectangle(0, 0, Width - 1, Height - 1);
                using (var path = Ui.Round(r, S(8)))
                using (var b = new SolidBrush(Ui.Hover)) g.FillPath(b, path);
            }

            Color fore = _selected ? Ui.Primary : Ui.TextMuted;
            if (!string.IsNullOrEmpty(Glyph))
                TextRenderer.DrawText(g, Glyph, Ui.Glyph(12.5f), new Rectangle(S(14), 0, S(26), Height), fore,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            TextRenderer.DrawText(g, Text, Font, new Rectangle(S(46), 0, Width - S(54), Height),
                _selected ? Ui.TextMain : Ui.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>
    /// 统一缩放：不再依赖 WinForms 的 AutoScaleMode（它会把「控件尺寸」和「字体」分开处理，
    /// 高 DPI 下容易出现字变大、框没变大，于是文字压住、按钮被切）。
    /// 这里改成：窗体 AutoScaleMode = None，字体统一按 Ui.K 放大，几何统一由 Scale() 放大一次，
    /// 最后把窗口夹到屏幕可用区域内并居中。三个窗体尺寸就完全可预测。
    /// </summary>
    public static class DpiFit
    {
        /// <summary>按当前屏幕 DPI 设置 Ui.K（必须在开始建控件之前调用，字体才会按同一系数创建）</summary>
        public static float Begin(Form f)
        {
            float real = f.DeviceDpi / 96f;
            if (real < 1f) real = 1f;
            float k = real;
            // 调试用：设 环境变量 MULTISHARE_UI_SCALE=1.25 就强制按该比例渲染，方便在 100% 屏幕上验证
            string forced = Environment.GetEnvironmentVariable("MULTISHARE_UI_SCALE");
            float fv = 0f;
            bool isForced = !string.IsNullOrEmpty(forced) &&
                float.TryParse(forced, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out fv) && fv >= 1f;
            if (isForced) k = fv;
            Ui.K = k;
            // 正常情况字体交给系统 DPI 放大（FontK=1）；强制模拟时本机 DPI 不够，才把差额补到字号上
            Ui.FontK = isForced ? k / real : 1f;
            return k;
        }

        public static void Apply(Form f, Size baseClient, Size? minClient)
        {
            Apply(f, baseClient, minClient, Ui.K);
        }

        public static void Apply(Form f, Size baseClient, Size? minClient, float k)
        {
            if (k <= 0f) k = 1f;

            // 几何整体放大一次（Control.Scale 只动位置和大小，字体已由 Ui.F 放大过，不会重复放大）
            if (k > 1.001f && f.Tag as string != "dpifit")
            {
                f.Tag = "dpifit";
                f.SuspendLayout();
                f.Scale(new SizeF(k, k));
                f.ResumeLayout(true);
            }

            var wa = Screen.FromControl(f).WorkingArea;
            int borderW = f.Width - f.ClientSize.Width;
            int borderH = f.Height - f.ClientSize.Height;
            int maxW = Math.Max(320, wa.Width - 16 - borderW);
            int maxH = Math.Max(240, wa.Height - 16 - borderH);

            int cw = Math.Min(f.ClientSize.Width, maxW);
            int ch = Math.Min(f.ClientSize.Height, maxH);

            if (minClient.HasValue)
            {
                int mw = Math.Min((int)Math.Round(minClient.Value.Width * k), maxW);
                int mh = Math.Min((int)Math.Round(minClient.Value.Height * k), maxH);
                f.MinimumSize = new Size(mw + borderW, mh + borderH);
                cw = Math.Max(cw, mw);
                ch = Math.Max(ch, mh);
            }

            f.ClientSize = new Size(cw, ch);
            f.Location = new Point(wa.Left + Math.Max(0, (wa.Width - f.Width) / 2),
                                   wa.Top + Math.Max(0, (wa.Height - f.Height) / 2));
        }
    }

    /// <summary>顶栏状态胶囊</summary>
    public class StatusPill : Control
    {
        private bool _ok;
        private string _caption = "";

        public bool Ok { get { return _ok; } set { _ok = value; Invalidate(); } }
        public string Caption { get { return _caption; } set { _caption = value; Invalidate(); } }

        public StatusPill()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(148, 28);
            Margin = new Padding(8, 0, 0, 0);
            Font = Ui.F(8.8f);
            BackColor = Color.Transparent;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (var b = new SolidBrush(Ui.EffectiveBack(Parent))) e.Graphics.FillRectangle(b, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float k = Ui.K;
            Func<float, int> S = v => (int)Math.Round(v * k);

            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Ui.Round(r, Height / 2))
            using (var b = new SolidBrush(_ok ? Ui.GreenSoft : Ui.RedSoft)) g.FillPath(b, path);

            using (var b = new SolidBrush(_ok ? Ui.Green : Ui.Red))
                g.FillEllipse(b, S(12), Height / 2 - S(4), S(8), S(8));

            TextRenderer.DrawText(g, _caption, Font, new Rectangle(S(26), 0, Width - S(34), Height),
                _ok ? Color.FromArgb(21, 115, 71) : Color.FromArgb(160, 50, 50),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>
    /// 输入框外壳：白底圆角 + 1px 浅灰边框，里面放一个 BorderStyle=None 的输入控件。
    /// 系统自带的 NumericUpDown / ComboBox / TextBox 边框是深灰近黑色，高 DPI 下会变粗，
    /// 看起来就像「黑边框」，所以统一改成自绘外壳。
    /// </summary>
    public class InputShell : Panel
    {
        private readonly Control _inner;
        public int Radius = 6;
        public int PadLeft = 9;

        public Control Inner { get { return _inner; } }

        public InputShell(Control inner)
        {
            _inner = inner;
            DoubleBuffered = true;
            BackColor = Ui.Card;
            Padding = new Padding(0);
            Controls.Add(inner);
            var tb = inner as TextBox;
            if (tb != null) tb.BorderStyle = BorderStyle.None;
            var nu = inner as NumericUpDown;
            if (nu != null) nu.BorderStyle = BorderStyle.None;
            var cb = inner as ComboBox;
            if (cb != null) { cb.FlatStyle = FlatStyle.Flat; }
            Height = 30;
            Resize += (s, e) => PlaceInner();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            PlaceInner();
        }

        private void PlaceInner()
        {
            if (_inner == null) return;
            int pad = Ui.S(PadLeft);
            int h = _inner.PreferredSize.Height;
            if (h <= 0) h = _inner.Height;
            h = Math.Min(h, Height - Ui.S(4));
            _inner.SetBounds(pad, (Height - h) / 2, Math.Max(Ui.S(24), Width - pad - Ui.S(8)), h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Ui.Round(new Rectangle(0, 0, Width - 1, Height - 1), Radius))
            using (var pen = new Pen(Ui.Border)) e.Graphics.DrawPath(pen, p);
        }
    }
}



