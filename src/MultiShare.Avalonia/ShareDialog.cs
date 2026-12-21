using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace MultiShare
{
    /// <summary>添加 / 编辑共享</summary>
    public class ShareDialog : Window
    {
        private readonly bool _isNew;
        private readonly string _originName;
        private readonly TextBox _txtName, _txtComment, _txtPath;
        private readonly CheckBox _chkSmb, _chkFtp, _chkWeb, _chkEnabled;

        public Share Result { get; private set; }

        public ShareDialog(Share existing)
        {
            _isNew = existing == null;
            _originName = existing != null ? existing.Name : null;
            Result = existing != null ? existing.Clone() : new Share { Protos = Proto.SMB | Proto.FTP | Proto.WEB, Enabled = true };

            Title = _isNew ? "添加共享" : "编辑共享";
            Width = 640;
            Height = 500;
            CanResize = false;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Ui.CardBg;

            var root = new Grid { Margin = new Thickness(24, 20, 24, 20) };
            root.RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*,Auto");

            var title = new StackPanel { Orientation = Orientation.Vertical, Spacing = 4 };
            title.Children.Add(Ui.Bold(_isNew ? "添加共享" : "编辑共享", 18));
            title.Children.Add(Ui.Text("选一个文件夹，再决定它通过哪几种协议对外开放", 12, Ui.TextMuted));
            root.Children.Add(title);

            var row1 = new Grid { ColumnDefinitions = new ColumnDefinitions("1.1*,*"), Margin = new Thickness(0, 18, 0, 0) };
            _txtName = Ui.Input("例如：共享文件");
            _txtComment = Ui.Input("可留空");
            var c1 = Ui.Field("共享名（不能有空格和 \\ / : * ? \" < > |）", _txtName);
            var c2 = Ui.Field("说明（可留空）", _txtComment);
            Grid.SetColumn(c2, 1);
            c2.Margin = new Thickness(14, 0, 0, 0);
            row1.Children.Add(c1);
            row1.Children.Add(c2);
            Grid.SetRow(row1, 1);
            root.Children.Add(row1);

            var row2 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 14, 0, 0) };
            _txtPath = Ui.Input(@"D:\要共享的文件夹");
            var browse = Ui.Btn("浏览...", BtnKind.Normal, 96);
            browse.Margin = new Thickness(10, 22, 0, 0);
            browse.VerticalAlignment = VerticalAlignment.Top;
            browse.Click += async (s, e) =>
            {
                var res = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = "选择要共享的文件夹",
                    AllowMultiple = false
                });
                if (res != null && res.Count > 0)
                {
                    string p = res[0].TryGetLocalPath();
                    if (!string.IsNullOrEmpty(p)) _txtPath.Text = p;
                }
            };
            var c3 = Ui.Field("文件夹", _txtPath);
            Grid.SetColumn(browse, 1);
            row2.Children.Add(c3);
            row2.Children.Add(browse);
            Grid.SetRow(row2, 2);
            root.Children.Add(row2);

            // 协议与启用
            var card = new StackPanel { Orientation = Orientation.Vertical, Spacing = 12 };
            card.Children.Add(Ui.Bold("通过哪些协议开放", 13));
            _chkSmb = Chk("SMB　Windows 原生共享　\\\\IP\\共享名");
            _chkFtp = Chk("FTP　老设备、电视盒子兼容好");
            _chkWeb = Chk("HTTP 网页 + WebDAV　浏览器可直连");
            _chkEnabled = Chk("启用这个共享");
            card.Children.Add(_chkSmb);
            card.Children.Add(_chkFtp);
            card.Children.Add(_chkWeb);
            card.Children.Add(_chkEnabled);
            var box = Ui.Card(card, new Thickness(16, 14, 16, 14), 8);
            box.Margin = new Thickness(0, 16, 0, 0);
            Grid.SetRow(box, 3);
            root.Children.Add(box);

            var hint = Ui.Text("勾了 SMB 的话，保存后回主界面点一次「同步到 SMB 共享」才会真正生效（会弹一次管理员授权）。",
                               11.5, Ui.TextMuted, FontWeight.Normal, TextWrapping.Wrap);
            hint.Margin = new Thickness(2, 14, 0, 0);
            Grid.SetRow(hint, 4);
            root.Children.Add(hint);

            var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = Ui.Btn("取消", BtnKind.Normal, 92);
            var ok = Ui.Btn("确定", BtnKind.Primary, 92);
            cancel.Click += (s, e) => Close(false);
            ok.Click += async (s, e) => await Save();
            bar.Children.Add(cancel);
            bar.Children.Add(ok);
            Grid.SetRow(bar, 5);
            root.Children.Add(bar);

            Content = root;

            _txtName.Text = Result.Name;
            _txtComment.Text = Result.Comment;
            _txtPath.Text = Result.Path;
            _chkSmb.IsChecked = (Result.Protos & Proto.SMB) != 0;
            _chkFtp.IsChecked = (Result.Protos & Proto.FTP) != 0;
            _chkWeb.IsChecked = (Result.Protos & Proto.WEB) != 0;
            _chkEnabled.IsChecked = Result.Enabled;
        }

        private static CheckBox Chk(string text)
        {
            return new CheckBox { Content = text, FontSize = 12.5, Foreground = Ui.TextMain };
        }

        private async System.Threading.Tasks.Task Save()
        {
            string name = (_txtName.Text ?? "").Trim();
            string path = (_txtPath.Text ?? "").Trim();

            if (name.Length == 0) { await Msg.Info(this, "请填写共享名。"); return; }
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOf(' ') >= 0)
            {
                await Msg.Info(this, "共享名不能包含空格和 \\ / : * ? \" < > | 等符号。\n建议用中文或英文数字，例如：共享文件。");
                return;
            }
            if (name == "." || name == "..") { await Msg.Info(this, "共享名不合法。"); return; }

            foreach (var s in Core.GetShares())
                if (!string.Equals(name, _originName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    await Msg.Info(this, "已经有一个叫“" + name + "”的共享了，换个名字吧。");
                    return;
                }

            if (path.Length == 0) { await Msg.Info(this, "请选择要共享的文件夹。"); return; }
            if (!Directory.Exists(path))
            {
                if (!await Msg.Confirm(this, "文件夹不存在：\n" + path + "\n\n要现在创建它吗？", "文件夹不存在", "创建")) return;
                try { Directory.CreateDirectory(path); }
                catch (Exception ex) { await Msg.Info(this, "创建失败：" + ex.Message); return; }
            }

            int protos = 0;
            if (_chkSmb.IsChecked == true) protos |= Proto.SMB;
            if (_chkFtp.IsChecked == true) protos |= Proto.FTP;
            if (_chkWeb.IsChecked == true) protos |= Proto.WEB;
            if (protos == 0) { await Msg.Info(this, "至少要勾选一种协议，否则谁也用不了。"); return; }

            Result.Name = name;
            Result.Path = path.TrimEnd('\\', '/');
            Result.Comment = (_txtComment.Text ?? "").Trim();
            Result.Protos = protos;
            Result.Enabled = _chkEnabled.IsChecked == true;
            Close(true);
        }
    }
}
