using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace MultiShare
{
    /// <summary>权限矩阵：账号 × 共享，一眼看清谁能读谁的什么</summary>
    public class PermMatrixDialog : Window
    {
        public PermMatrixDialog()
        {
            Title = "权限矩阵";
            Width = 940;
            Height = 620;
            MinWidth = 720;
            MinHeight = 460;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Ui.CardBg;

            var users = Core.GetUsers();
            var shares = Core.GetShares();

            var root = new Grid { Margin = new Thickness(24, 20, 24, 18) };
            root.RowDefinitions = new RowDefinitions("Auto,*,Auto");

            var head = new StackPanel { Orientation = Orientation.Vertical, Spacing = 4 };
            head.Children.Add(Ui.Bold("权限矩阵", 18));
            head.Children.Add(Ui.Text("行是账号，列是共享。绿色＝读写，蓝色＝只读，灰色＝没有权限。共享改名或删除时，这里的数据会自动跟着变。", 12, Ui.TextMuted));
            root.Children.Add(head);

            var cols = new List<string> { "220" };
            foreach (var s in shares) cols.Add("*,*,*,*,*");   // 占位，下面按数量重排
            var colSpec = "220";
            for (int i = 0; i < Math.Max(1, shares.Count); i++) colSpec += ",*";
            var rowSpec = "40";
            for (int i = 0; i < Math.Max(1, users.Count); i++) rowSpec += ",Auto";

            var grid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions(colSpec),
                RowDefinitions = new RowDefinitions(rowSpec),
                Background = Ui.CardBg
            };

            // 表头
            var corner = new Border { Background = new SolidColorBrush(Color.Parse("#FAFBFC")), Child = Pad(Ui.Text("账号 \\ 共享", 12, Ui.TextMuted, FontWeight.Medium)) };
            grid.Children.Add(corner);

            for (int c = 0; c < shares.Count; c++)
            {
                var sh = shares[c];
                var sp = new StackPanel { Orientation = Orientation.Vertical, Spacing = 1 };
                sp.Children.Add(Ui.Text(sh.Name, 12.5, Ui.TextMain, FontWeight.SemiBold));
                sp.Children.Add(Ui.Text(Core.ProtoText(sh.Protos) + (sh.Enabled ? "" : " · 已停用"), 10.5, Ui.TextMuted));
                var cell = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#FAFBFC")),
                    BorderBrush = Ui.BorderSoft,
                    BorderThickness = new Thickness(1, 1, 0, 1),
                    Child = Pad(sp)
                };
                Grid.SetColumn(cell, c + 1);
                grid.Children.Add(cell);
            }

            // 数据行
            for (int r = 0; r < users.Count; r++)
            {
                var u = users[r];
                var nameBox = new StackPanel { Orientation = Orientation.Vertical, Spacing = 1 };
                nameBox.Children.Add(Ui.Text(u.Name, 13, u.Enabled ? Ui.TextMain : Ui.TextMuted, FontWeight.Medium));
                nameBox.Children.Add(Ui.Text(u.IsAdmin ? "管理员" : (u.Enabled ? "普通用户" : "已停用"), 10.5, u.IsAdmin ? Ui.Primary : Ui.TextMuted));
                var nameCell = new Border
                {
                    BorderBrush = Ui.BorderSoft,
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Child = Pad(nameBox)
                };
                Grid.SetRow(nameCell, r + 1);
                grid.Children.Add(nameCell);

                for (int c = 0; c < shares.Count; c++)
                {
                    int lv = Core.GetPerm(u, shares[c].Name);
                    string text = lv == Perm.ReadWrite ? "读写" : (lv == Perm.ReadOnly ? "只读" : "—");
                    IBrush fg = lv == Perm.ReadWrite ? Ui.Green : (lv == Perm.ReadOnly ? Ui.Primary : Ui.TextMuted);
                    var t = Ui.Text(text, 12.5, fg, lv == Perm.None ? FontWeight.Normal : FontWeight.SemiBold);
                    var cell = new Border
                    {
                        BorderBrush = Ui.BorderSoft,
                        BorderThickness = new Thickness(1, 0, 0, 1),
                        Child = Pad(t)
                    };
                    Grid.SetRow(cell, r + 1);
                    Grid.SetColumn(cell, c + 1);
                    grid.Children.Add(cell);
                }
            }

            var scroll = new ScrollViewer
            {
                Content = grid,
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                Margin = new Thickness(0, 16, 0, 0)
            };
            var card = Ui.Card(scroll, new Thickness(1), 8);
            Grid.SetRow(card, 1);
            root.Children.Add(card);

            // 汇总 + 关闭
            var foot = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 14, 0, 0) };
            int orphans = 0;
            foreach (var u in users) if (!u.IsAdmin) orphans += Math.Max(0, Core.PermCount(u) - shares.Count);
            string sum = "共 " + users.Count + " 个账号 · " + shares.Count + " 个共享";
            foot.Children.Add(Ui.Text(sum, 12, Ui.TextMuted));
            var close = Ui.Btn("关闭", BtnKind.Normal, 92);
            close.Click += (s, e) => Close();
            Grid.SetColumn(close, 1);
            foot.Children.Add(close);
            Grid.SetRow(foot, 2);
            root.Children.Add(foot);

            Content = root;
        }

        private static Control Pad(Control c)
        {
            c.Margin = new Thickness(12, 8, 10, 8);
            return c;
        }
    }
}
