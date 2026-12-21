using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace MultiShare
{
    /// <summary>添加 / 编辑账号：账号信息 + 每个共享的权限绑定</summary>
    public class UserDialog : Window
    {
        private class PermRow
        {
            public string ShareName;
            public ComboBox Cmb;
        }

        private readonly bool _isNew;
        private readonly string _originPwHex;
        private readonly TextBox _txtName, _txtDisplay, _txtPw, _txtPw2;
        private readonly CheckBox _chkAdmin, _chkEnabled;
        private readonly List<PermRow> _rows = new List<PermRow>();
        private readonly TextBlock _hint;

        public UserInfo Result { get; private set; }

        private static readonly string[] Levels = { "无权限", "只读", "读写" };

        private static int LevelIndex(int level)
        {
            if (level == Perm.ReadWrite) return 2;
            if (level == Perm.ReadOnly) return 1;
            return 0;
        }

        private static int IndexLevel(int idx)
        {
            if (idx == 2) return Perm.ReadWrite;
            if (idx == 1) return Perm.ReadOnly;
            return Perm.None;
        }

        public UserDialog(UserInfo existing, bool isEdit, bool passwordOnly)
        {
            _isNew = existing == null;
            _originPwHex = existing != null ? existing.PwHex : null;
            Result = existing != null ? existing.Clone() : new UserInfo { Enabled = true };

            Title = _isNew ? "添加账号" : "编辑账号";
            Width = 720;
            Height = 660;
            MinHeight = 560;
            CanResize = false;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Ui.CardBg;

            var root = new Grid { Margin = new Thickness(24, 20, 24, 20) };
            root.RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto,*,Auto,Auto");

            var title = new StackPanel { Orientation = Orientation.Vertical, Spacing = 4 };
            title.Children.Add(Ui.Bold(_isNew ? "添加账号" : "编辑账号", 18));
            title.Children.Add(Ui.Text("同一个账号对不同的共享可以给不同权限，权限直接绑在共享上，共享改名会自动跟着走", 12, Ui.TextMuted));
            root.Children.Add(title);

            // 用户名 / 显示名
            var r1 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), Margin = new Thickness(0, 18, 0, 0) };
            _txtName = Ui.Input("例如：zhangsan");
            _txtDisplay = Ui.Input("可留空");
            var f1 = Ui.Field("用户名", _txtName);
            var f2 = Ui.Field("显示名（可留空）", _txtDisplay);
            f2.Margin = new Thickness(14, 0, 0, 0);
            Grid.SetColumn(f2, 1);
            r1.Children.Add(f1);
            r1.Children.Add(f2);
            Grid.SetRow(r1, 1);
            root.Children.Add(r1);

            // 密码
            var r2 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), Margin = new Thickness(0, 14, 0, 0) };
            _txtPw = Ui.Input("至少 6 位", '●');
            _txtPw2 = Ui.Input(isEdit ? "不改密码就都留空" : "再输一次", '●');
            var f3 = Ui.Field(isEdit ? "新密码（不改就留空）" : "密码（至少 6 位）", _txtPw);
            var f4 = Ui.Field("确认密码", _txtPw2);
            f4.Margin = new Thickness(14, 0, 0, 0);
            Grid.SetColumn(f4, 1);
            r2.Children.Add(f3);
            r2.Children.Add(f4);
            Grid.SetRow(r2, 2);
            root.Children.Add(r2);

            // 角色与启用
            var r3 = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Margin = new Thickness(2, 14, 0, 0) };
            _chkAdmin = new CheckBox { Content = "管理员（自动拥有全部共享的读写权限）", FontSize = 12.5, Foreground = Ui.TextMain };
            _chkEnabled = new CheckBox { Content = "启用该账号", FontSize = 12.5, Foreground = Ui.TextMain };
            r3.Children.Add(_chkAdmin);
            r3.Children.Add(_chkEnabled);
            Grid.SetRow(r3, 3);
            root.Children.Add(r3);

            // 权限表
            var permHead = new StackPanel { Orientation = Orientation.Vertical, Spacing = 8, Margin = new Thickness(0, 16, 0, 8) };
            permHead.Children.Add(Ui.Bold("各共享权限", 13));
            var quick = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var q1 = Ui.Btn("全部只读", BtnKind.Normal, 88, 28, 12);
            var q2 = Ui.Btn("全部读写", BtnKind.Normal, 88, 28, 12);
            var q3 = Ui.Btn("全部清空", BtnKind.Normal, 88, 28, 12);
            q1.Click += (s, e) => SetAll(1);
            q2.Click += (s, e) => SetAll(2);
            q3.Click += (s, e) => SetAll(0);
            quick.Children.Add(q1);
            quick.Children.Add(q2);
            quick.Children.Add(q3);
            permHead.Children.Add(quick);
            Grid.SetRow(permHead, 4);
            root.Children.Add(permHead);

            var listHost = new Grid();
            listHost.RowDefinitions = new RowDefinitions("32,*");
            var headRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,240") };
            var h1 = Ui.Text("共享名 / 已开放协议", 12, Ui.TextMuted, FontWeight.Medium);
            h1.Margin = new Thickness(12, 0, 0, 0);
            var h2 = Ui.Text("权限", 12, Ui.TextMuted, FontWeight.Medium);
            h2.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(h2, 1);
            headRow.Children.Add(h1);
            headRow.Children.Add(h2);
            listHost.Children.Add(headRow);

            var sp = new StackPanel { Orientation = Orientation.Vertical, Spacing = 1 };
            var shares = Core.GetShares();
            foreach (var sh in shares)
            {
                int lv = Result.IsAdmin ? Perm.ReadWrite : GetLevel(Result, sh.Name);

                var rowGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,240"), Height = 38 };
                var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 8, 0) };
                left.Children.Add(Ui.Text(sh.Name, 13, Ui.TextMain, FontWeight.Medium));
                left.Children.Add(Ui.Text("· " + Core.ProtoText(sh.Protos) + (sh.Enabled ? "" : "（已停用）"), 11.5, Ui.TextMuted));
                rowGrid.Children.Add(left);

                var cmb = new ComboBox { ItemsSource = Levels, SelectedIndex = LevelIndex(lv), Height = 30, Width = 190, FontSize = 12.5 };
                cmb.HorizontalAlignment = HorizontalAlignment.Left;
                cmb.Margin = new Thickness(12, 0, 0, 0);
                Grid.SetColumn(cmb, 1);
                rowGrid.Children.Add(cmb);

                _rows.Add(new PermRow { ShareName = sh.Name, Cmb = cmb });
                sp.Children.Add(new Border { Background = Ui.CardBg, Child = rowGrid });
            }

            if (shares.Count == 0)
            {
                var empty = Ui.Text("还没有任何共享。先去【共享管理】添加共享，再回来分配权限。", 12.5, Ui.TextMuted, FontWeight.Normal, TextWrapping.Wrap);
                empty.Margin = new Thickness(12, 10, 0, 0);
                sp.Children.Add(empty);
            }

            var scroll = new ScrollViewer { Content = sp, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
            var listCard = Ui.Card(scroll, new Thickness(1), 8);
            Grid.SetRow(listCard, 1);
            listHost.Children.Add(listCard);

            Grid.SetRow(listHost, 6);
            root.Children.Add(listHost);

            _hint = Ui.Text("只读：能看能下载，不能上传、修改、删除。　　读写：全部操作都允许。", 11.5, Ui.TextMuted, FontWeight.Normal, TextWrapping.Wrap);
            _hint.Margin = new Thickness(2, 12, 0, 0);
            Grid.SetRow(_hint, 7);
            root.Children.Add(_hint);

            var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var cancel = Ui.Btn("取消", BtnKind.Normal, 92);
            var ok = Ui.Btn("确定", BtnKind.Primary, 92);
            cancel.Click += (s, e) => Close(false);
            ok.Click += async (s, e) => await Save();
            bar.Children.Add(cancel);
            bar.Children.Add(ok);
            Grid.SetRow(bar, 8);
            root.Children.Add(bar);

            Content = root;

            _txtName.Text = Result.Name;
            _txtName.IsReadOnly = !_isNew;
            _txtDisplay.Text = Result.Display;
            _chkAdmin.IsChecked = Result.IsAdmin;
            _chkEnabled.IsChecked = Result.Enabled;
            _chkAdmin.IsCheckedChanged += (s, e) => ApplyAdmin();
            ApplyAdmin();

            if (passwordOnly) _txtPw.Focus();
            else _txtName.Focus();
        }

        private void ApplyAdmin()
        {
            bool admin = _chkAdmin.IsChecked == true;
            foreach (var r in _rows)
            {
                r.Cmb.IsEnabled = !admin;
                if (admin) r.Cmb.SelectedIndex = 2;
            }
        }

        private void SetAll(int idx)
        {
            if (_chkAdmin.IsChecked == true) return;
            foreach (var r in _rows) r.Cmb.SelectedIndex = idx;
        }

        private static int GetLevel(UserInfo u, string shareName)
        {
            if (u.Perms == null) return Perm.None;
            foreach (var p in u.Perms)
                if (p != null && string.Equals(p.Share, shareName, StringComparison.OrdinalIgnoreCase)) return p.Level;
            return Perm.None;
        }

        private async System.Threading.Tasks.Task Save()
        {
            string name = (_txtName.Text ?? "").Trim();
            if (name.Length == 0) { await Msg.Info(this, "请填写用户名。"); return; }
            if (name.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|', ' ' }) >= 0)
            {
                await Msg.Info(this, "用户名不能包含空格和 \\ / : * ? \" < > | 等符号（这个名字要同时作为 Windows 账户名使用）。");
                return;
            }
            if (name.Length > 20)
            {
                await Msg.Info(this, "用户名不要超过 20 个字符（Windows 账户名限制）。");
                return;
            }
            if (_isNew)
            {
                foreach (var u in Core.GetUsers())
                    if (string.Equals(u.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        await Msg.Info(this, "账号“" + name + "”已经存在了。");
                        return;
                    }
            }

            string pw = _txtPw.Text ?? "";
            if (_isNew || pw.Length > 0)
            {
                if (pw.Length < 6) { await Msg.Info(this, "密码至少 6 位（Windows 本地账户也有长度要求）。"); return; }
                if (pw != (_txtPw2.Text ?? "")) { await Msg.Info(this, "两次输入的密码不一致。"); return; }
            }

            var perms = new List<PermEntry>();
            foreach (var r in _rows)
            {
                int lv = IndexLevel(r.Cmb.SelectedIndex);
                if (lv > Perm.None) perms.Add(new PermEntry { Share = r.ShareName, Level = lv });
            }

            Result.Name = name;
            Result.Display = (_txtDisplay.Text ?? "").Trim();
            Result.IsAdmin = _chkAdmin.IsChecked == true;
            Result.Enabled = _chkEnabled.IsChecked == true;
            Result.Perms = perms;
            Result.PwHex = pw.Length > 0 ? Secrets.Protector.Protect(pw) : (_originPwHex ?? "");

            if (string.IsNullOrEmpty(Result.PwHex)) { await Msg.Info(this, "请设置密码。"); return; }
            Close(true);
        }
    }
}

