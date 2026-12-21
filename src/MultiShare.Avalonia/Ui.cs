using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace MultiShare
{
    public enum BtnKind { Normal, Primary, Danger }

    /// <summary>统一的配色与控件工厂。界面全部用 Avalonia 原生控件 + 一层薄样式，不再手写绘制</summary>
    public static class Ui
    {
        public static readonly IBrush Primary = new SolidColorBrush(Color.Parse("#1F6FEB"));
        public static readonly IBrush PrimaryDeep = new SolidColorBrush(Color.Parse("#185CCD"));
        public static readonly IBrush PrimarySoft = new SolidColorBrush(Color.Parse("#EAF3FF"));
        public static readonly IBrush Bg = new SolidColorBrush(Color.Parse("#F3F4F6"));
        public static readonly IBrush CardBg = Brushes.White;
        public static readonly IBrush BorderBrush = new SolidColorBrush(Color.Parse("#E2E5EA"));
        public static readonly IBrush BorderSoft = new SolidColorBrush(Color.Parse("#EEF0F3"));
        public static readonly IBrush TextMain = new SolidColorBrush(Color.Parse("#1F2328"));
        public static readonly IBrush TextMuted = new SolidColorBrush(Color.Parse("#6B7280"));
        public static readonly IBrush TextSoft = new SolidColorBrush(Color.Parse("#374151"));
        public static readonly IBrush Green = new SolidColorBrush(Color.Parse("#16A34A"));
        public static readonly IBrush GreenSoft = new SolidColorBrush(Color.Parse("#EBF8F0"));
        public static readonly IBrush Red = new SolidColorBrush(Color.Parse("#C82828"));
        public static readonly IBrush RedSoft = new SolidColorBrush(Color.Parse("#FDF2F2"));
        public static readonly IBrush Hover = new SolidColorBrush(Color.Parse("#F5F6F8"));

        public static readonly FontFamily Mono = new FontFamily("Consolas");

        public static TextBlock Text(string s, double size = 13, IBrush fg = null, FontWeight weight = FontWeight.Normal,
                                     TextWrapping wrap = TextWrapping.NoWrap, TextTrimming trim = null)
        {
            return new TextBlock
            {
                Text = s ?? "",
                FontSize = size,
                Foreground = fg ?? TextMain,
                FontWeight = weight,
                TextWrapping = wrap,
                TextTrimming = trim ?? TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static TextBlock Bold(string s, double size = 13, IBrush fg = null)
        {
            return Text(s, size, fg, FontWeight.SemiBold);
        }

        /// <summary>扁平按钮：外观全由自己的模板决定，不受系统主题影响，也不会出现黑边/灰底</summary>
        public static Button Btn(string text, BtnKind kind = BtnKind.Normal, double width = 0, double height = 34, double fontSize = 13)
        {
            IBrush bg = Brushes.Transparent, fg = TextMain;
            if (kind == BtnKind.Primary) { bg = Primary; fg = Brushes.White; }
            else if (kind == BtnKind.Danger) { bg = RedSoft; fg = Red; }

            var label = new TextBlock
            {
                Text = text,
                FontSize = fontSize,
                FontWeight = FontWeight.Medium,
                Foreground = fg,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            var btn = new Button
            {
                Content = label,
                Background = bg,
                Foreground = fg,
                Height = height,
                Padding = new Thickness(16, 0, 16, 0),
                BorderThickness = new Thickness(0),
                Cursor = new Cursor(StandardCursorType.Hand),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Template = FlatTemplate()
            };
            if (width > 0) btn.Width = width;
            return btn;
        }

        /// <summary>给按钮套一层自己的模板：一个圆角 Border + 内容，hover 只改透明度</summary>
        public static FuncControlTemplate<Button> FlatTemplate()
        {
            var tpl = new FuncControlTemplate<Button>((btn, scope) =>
            {
                var inner = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(0),
                    ClipToBounds = true
                };
                inner.Bind(Border.BackgroundProperty, btn.GetObservable(Button.BackgroundProperty));
                inner.Bind(Border.BorderBrushProperty, btn.GetObservable(Button.BorderBrushProperty));
                inner.Bind(Border.BorderThicknessProperty, btn.GetObservable(Button.BorderThicknessProperty));
                inner.Bind(Border.CornerRadiusProperty, btn.GetObservable(Button.CornerRadiusProperty));

                var cp = new ContentPresenter
                {
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                cp.Bind(ContentPresenter.ContentProperty, btn.GetObservable(Button.ContentProperty));
                cp.Bind(ContentPresenter.ContentTemplateProperty, btn.GetObservable(Button.ContentTemplateProperty));
                cp.Bind(ContentPresenter.PaddingProperty, btn.GetObservable(Button.PaddingProperty));
                inner.Child = cp;

                btn.PointerEntered += (s, e) => inner.Opacity = 0.88;
                btn.PointerExited += (s, e) => inner.Opacity = 1.0;
                btn.PointerPressed += (s, e) => inner.Opacity = 0.72;
                btn.PointerReleased += (s, e) => inner.Opacity = 0.88;
                return inner;
            });
            return tpl;
        }

        /// <summary>白底圆角卡片</summary>
        public static Border Card(Control child, Thickness? pad = null, double radius = 10)
        {
            return new Border
            {
                Background = CardBg,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(radius),
                Padding = pad ?? new Thickness(18, 16, 18, 16),
                Child = child,
                ClipToBounds = true
            };
        }

        /// <summary>页面标题 + 说明（标题粗体，说明跟在右边并自动截断）</summary>
        public static Control PageHead(string title, string note)
        {
            var g = new Grid { Margin = new Thickness(2, 0, 0, 12) };
            g.ColumnDefinitions = new ColumnDefinitions("Auto,*");
            g.Children.Add(Bold(title, 19));
            var n = Text(note, 13, TextMuted);
            n.Margin = new Thickness(10, 4, 0, 0);
            n.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(n, 1);
            g.Children.Add(n);
            return g;
        }

        public static Control Sub(string s)
        {
            return Text(s, 12, TextMuted, FontWeight.Normal, TextWrapping.Wrap);
        }

        /// <summary>表单里的小标题</summary>
        public static Control FieldLabel(string s)
        {
            var t = Text(s, 12, TextMuted, FontWeight.Medium);
            t.Margin = new Thickness(0, 0, 0, 6);
            return t;
        }

        /// <summary>竖排表单项：标题 + 控件</summary>
        public static Control Field(string label, Control input, double topGap = 0)
        {
            var sp = new StackPanel { Orientation = Orientation.Vertical };
            if (topGap > 0) sp.Margin = new Thickness(0, topGap, 0, 0);
            sp.Children.Add(FieldLabel(label));
            input.Height = input.Height > 0 ? input.Height : 34;
            sp.Children.Add(input);
            return sp;
        }

        public static TextBox Input(string watermark = "", char? pw = null)
        {
            var tb = new TextBox
            {
                Height = 34,
                FontSize = 13,
                Watermark = watermark,
                Padding = new Thickness(10, 0, 10, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(8)
            };
            if (pw.HasValue) tb.PasswordChar = pw.Value;
            return tb;
        }

        public static Control Spacer()
        {
            return new Border { Width = 10, Height = 1 };
        }

        /// <summary>一行按钮，左侧排列</summary>
        public static Control Bar(params Control[] items)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
            foreach (var i in items) sp.Children.Add(i);
            return sp;
        }

        public static Border Divider()
        {
            return new Border { Height = 1, Background = BorderSoft, Margin = new Thickness(0, 12, 0, 12) };
        }
    }

    /// <summary>表格：表头 + 可选中列表，列宽用星号比例，随窗口自适应</summary>
    public class Table<T> : Grid where T : class
    {
        public readonly ListBox List;
        private readonly string[] _weights;

        public Table(string[] headers, string[] weights, double rowHeight = 38)
        {
            _weights = weights;
            RowDefinitions = new RowDefinitions("40,*");

            var head = new Grid { Background = new SolidColorBrush(Color.Parse("#FAFBFC")) };
            head.ColumnDefinitions = new ColumnDefinitions(string.Join(",", weights));
            for (int i = 0; i < headers.Length; i++)
            {
                var t = Ui.Text(headers[i], 12, Ui.TextMuted, FontWeight.Medium);
                t.Margin = new Thickness(12, 0, 8, 0);
                Grid.SetColumn(t, i);
                head.Children.Add(t);
            }
            Children.Add(head);

            List = new ListBox
            {
                Background = Ui.CardBg,
                BorderThickness = new Thickness(0),
                SelectionMode = SelectionMode.Single
            };
            List.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
            {
                Setters =
                {
                    new Setter(Layoutable.MinHeightProperty, rowHeight),
                    new Setter(TemplatedControl.PaddingProperty, new Thickness(0)),
                    new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch)
                }
            });
            Grid.SetRow(List, 1);
            Children.Add(List);
        }

        public void SetRows(IEnumerable<T> rows, Func<T, Control> factory)
        {
            List.ItemsSource = rows;
            List.ItemTemplate = new FuncDataTemplate<T>((item, ns) => factory(item));
        }

        /// <summary>一行单元格：按权重分列，返回的 Grid 可直接当行内容</summary>
        public Control Row(params Control[] cells)
        {
            var g = new Grid { Height = 38 };
            g.ColumnDefinitions = new ColumnDefinitions(string.Join(",", _weights));
            for (int i = 0; i < cells.Length; i++)
            {
                var c = cells[i];
                c.Margin = new Thickness(12, 0, 8, 0);
                c.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(c, i);
                g.Children.Add(c);
            }
            return g;
        }

        public T Selected { get { return List.SelectedItem as T; } }
    }

    /// <summary>状态圆点胶囊</summary>
    public class Pill : Border
    {
        private readonly Border _dot;
        private readonly TextBlock _text;

        public Pill(string caption, double width = 0)
        {
            Background = Ui.Hover;
            CornerRadius = new CornerRadius(14);
            Padding = new Thickness(12, 6, 14, 6);
            if (width > 0) Width = width;

            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            _dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Ui.TextMuted, VerticalAlignment = VerticalAlignment.Center };
            _text = Ui.Text(caption, 12, Ui.TextSoft);
            sp.Children.Add(_dot);
            sp.Children.Add(_text);
            Child = sp;
        }

        public bool Ok
        {
            set
            {
                _dot.Background = value ? Ui.Green : Ui.Red;
                Background = value ? Ui.GreenSoft : Ui.RedSoft;
            }
        }

        public bool Neutral
        {
            set
            {
                _dot.Background = Ui.TextMuted;
                Background = Ui.Hover;
            }
        }

        public string Caption { set { _text.Text = value; } }
    }

    /// <summary>概览页的状态卡：标题 + 右上角开关 + 大状态值 + 说明</summary>
    public class StatusCard : Border
    {
        private readonly Border _dot;
        private readonly TextBlock _value;
        private readonly TextBlock _sub;
        public readonly Button Action;

        public StatusCard(string title)
        {
            Background = Ui.CardBg;
            BorderBrush = Ui.BorderBrush;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(10);
            Padding = new Thickness(18, 14, 14, 14);

            var g = new Grid();
            g.RowDefinitions = new RowDefinitions("Auto,Auto,Auto");

            var top = new Grid();
            top.ColumnDefinitions = new ColumnDefinitions("*,Auto");
            top.Children.Add(Ui.Text(title, 13, Ui.TextMuted, FontWeight.Medium));
            Action = Ui.Btn("启动", BtnKind.Primary, 0, 26, 12);
            Action.Padding = new Thickness(12, 0, 12, 0);
            Action.IsVisible = false;
            Action.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(Action, 1);
            top.Children.Add(Action);
            g.Children.Add(top);

            var mid = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 10, 0, 0) };
            _dot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Ui.TextMuted, VerticalAlignment = VerticalAlignment.Center };
            _value = Ui.Text("—", 21, Ui.TextMain, FontWeight.SemiBold);
            mid.Children.Add(_dot);
            mid.Children.Add(_value);
            Grid.SetRow(mid, 1);
            g.Children.Add(mid);

            _sub = Ui.Text("", 12, Ui.TextMuted, FontWeight.Normal, TextWrapping.NoWrap);
            _sub.Margin = new Thickness(0, 4, 0, 0);
            Grid.SetRow(_sub, 2);
            g.Children.Add(_sub);

            Child = g;
        }

        public bool Ok { set { _dot.Background = value ? Ui.Green : Ui.Red; } }

        public string Value
        {
            set { _value.Text = value; }
        }

        public string Sub
        {
            set
            {
                _sub.Text = value;
                ToolTip.SetTip(_sub, value);
            }
        }

        public string ActionText
        {
            set
            {
                if (Action.Content is TextBlock tb) tb.Text = value;
                else Action.Content = value;
            }
        }

        public BtnKind ActionKind
        {
            set
            {
                IBrush bg = Brushes.Transparent, fg = Ui.TextMain;
                if (value == BtnKind.Primary) { bg = Ui.Primary; fg = Brushes.White; }
                else if (value == BtnKind.Danger) { bg = Ui.RedSoft; fg = Ui.Red; }
                else { bg = Ui.Hover; fg = Ui.TextMain; }
                Action.Background = bg;
                if (Action.Content is TextBlock tb) tb.Foreground = fg;
            }
        }
    }

    /// <summary>Avalonia 没有系统 MessageBox，这里做一个自己的轻量弹窗（异步，不阻塞 UI 线程）</summary>
    public static class Msg
    {
        private static Window Build(string title, string text, bool confirm, string okText, string cancelText)
        {
            var w = new Window
            {
                Title = title,
                Width = 480,
                SizeToContent = SizeToContent.Height,
                MinHeight = 160,
                Background = Ui.CardBg,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                CanResize = false,
                ShowInTaskbar = false
            };
            var root = new Grid { Margin = new Thickness(24, 22, 24, 20) };
            root.RowDefinitions = new RowDefinitions("Auto,Auto");

            var body = new SelectableTextBlock
            {
                Text = text ?? "",
                FontSize = 13,
                Foreground = Ui.TextMain,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 430
            };
            root.Children.Add(body);

            var bar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 22, 0, 0)
            };
            if (confirm)
            {
                var no = Ui.Btn(cancelText ?? "取消", BtnKind.Normal, 88);
                no.Click += (s, e) => w.Close(false);
                bar.Children.Add(no);
            }
            var ok = Ui.Btn(okText ?? "知道了", BtnKind.Primary, confirm ? 88 : 96);
            ok.Click += (s, e) => w.Close(true);
            bar.Children.Add(ok);
            Grid.SetRow(bar, 1);
            root.Children.Add(bar);

            w.Content = root;
            return w;
        }

        public static async System.Threading.Tasks.Task Info(Window owner, string text, string title = "提示")
        {
            var w = Build(title, text, false, "知道了", null);
            if (owner != null) await w.ShowDialog(owner);
            else w.Show();
        }

        public static async System.Threading.Tasks.Task<bool> Confirm(Window owner, string text, string title = "确认", string okText = "确定")
        {
            var w = Build(title, text, true, okText, "取消");
            if (owner == null) return false;
            return await w.ShowDialog<bool>(owner);
        }
    }
}
