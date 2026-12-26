using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace MultiShare
{
    public partial class MainWindow
    {
        private class LiveRow
        {
            public Share S;
            public string Name, Protos, SmbCell, FtpCell, WebCell, Addr;
            public IBrush SmbColor, FtpColor, WebColor, AddrColor, NameColor;
        }

        private class ShareRow
        {
            public Share S;
        }

        private class UserRow
        {
            public UserInfo U;
        }

        // ================= 当前共享 =================
        private void BuildLive(Grid p)
        {
            p.RowDefinitions = new RowDefinitions("Auto,68,*,Auto");
            var head = Ui.PageHead("当前共享", "本机此刻真实对外开着什么：SMB 读的是系统里实际存在的共享，FTP / 网页看的是服务有没有在跑");
            Grid.SetRow(head, 0);
            p.Children.Add(head);

            var stateInner = new Grid { Margin = new Thickness(16, 0, 16, 0) };
            stateInner.ColumnDefinitions = new ColumnDefinitions("*,Auto");
            var pills = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            _pillLiveFtp = new Pill("FTP 已停止");
            _pillLiveWeb = new Pill("网页 已停止");
            _pillLiveSmb = new Pill("SMB 已关闭");
            pills.Children.Add(_pillLiveFtp);
            pills.Children.Add(_pillLiveWeb);
            pills.Children.Add(_pillLiveSmb);
            stateInner.Children.Add(pills);
            _lblLiveCount = Ui.Text("", 12, Ui.TextSoft);
            _lblLiveCount.HorizontalAlignment = HorizontalAlignment.Right;
            _lblLiveCount.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_lblLiveCount, 1);
            stateInner.Children.Add(_lblLiveCount);

            var stateCard = Ui.Card(stateInner, new Thickness(0), 10);
            stateCard.Margin = new Thickness(0, 0, 0, 14);
            Grid.SetRow(stateCard, 1);
            p.Children.Add(stateCard);

            _tblLive = new Table<LiveRow>(
                new[] { "共享名", "协议", "SMB", "FTP", "网页", "对外地址" },
                new[] { "18*", "20*", "11*", "11*", "11*", "40*" });
            _tblLive.SetRows(new List<LiveRow>(), BuildLiveRow);
            _tblLive.List.DoubleTapped += (s, e) => OpenLiveAddr();
            var card = Ui.Card(_tblLive, new Thickness(1), 10);
            card.Margin = new Thickness(0, 0, 0, 14);
            Grid.SetRow(card, 2);
            p.Children.Add(card);

            var b1 = Ui.Btn("立即刷新", BtnKind.Normal, 106);
            var b2 = Ui.Btn("复制所选地址", BtnKind.Normal, 128);
            var b3 = Ui.Btn("打开所选地址", BtnKind.Normal, 128);
            var b4 = Ui.Btn("去共享管理", BtnKind.Normal, 112);
            b1.Click += (s, e) => { _smbAt = DateTime.MinValue; RefreshLive(); };
            b2.Click += async (s, e) => await CopyLiveAddr();
            b3.Click += (s, e) => OpenLiveAddr();
            b4.Click += (s, e) => ShowPage(2);
            var bar = Ui.Bar(b1, b2, b3, b4);
            Grid.SetRow(bar, 3);
            p.Children.Add(bar);
        }

        private Control BuildLiveRow(LiveRow r)
        {
            var addr = Ui.Text(r.Addr, 12.5, r.AddrColor, FontWeight.Normal, TextWrapping.NoWrap);
            addr.FontFamily = Ui.Mono;
            ToolTip.SetTip(addr, r.Addr);
            return _tblLive.Row(
                Ui.Text(r.Name, 13, r.NameColor, FontWeight.Medium),
                Ui.Text(r.Protos, 12.5, Ui.TextSoft),
                Ui.Text(r.SmbCell, 12.5, r.SmbColor),
                Ui.Text(r.FtpCell, 12.5, r.FtpColor),
                Ui.Text(r.WebCell, 12.5, r.WebColor),
                addr);
        }

        private void RefreshLive()
        {
            if (_tblLive == null) return;
            LoadSmbNames(false);

            List<Share> shares;
            AppSettings st;
            lock (Core.SyncRoot)
            {
                shares = Core.GetShares();
                st = Core.Data.Settings;
            }
            bool ftp = Host.Ftp.Running, web = Host.Web.Running;
            string ftpIp = PickIp(st.FtpBindIp), webIp = PickIp(st.HttpBindIp), smbIp = PickIp("0.0.0.0");

            int enabled = 0, live = 0, smbLiveCount = 0;
            var rows = new List<LiveRow>();
            foreach (var s in shares)
            {
                if (s.Enabled) enabled++;
                bool smbOn = (s.Protos & Proto.SMB) != 0;
                bool ftpOn = (s.Protos & Proto.FTP) != 0;
                bool webOn = (s.Protos & Proto.WEB) != 0;
                bool hasFolder = Directory.Exists(s.Path);
                bool smbLive = smbOn && _smbNames != null && SmbState.Has(_smbNames, s.Name);
                if (s.Enabled && smbLive) smbLiveCount++;

                var r = new LiveRow { S = s, Name = s.Name, Protos = Core.ProtoText(s.Protos), NameColor = Ui.TextMain };
                if (!s.Enabled)
                {
                    r.SmbCell = r.FtpCell = r.WebCell = "已关闭";
                    r.SmbColor = r.FtpColor = r.WebColor = Ui.TextMuted;
                    r.NameColor = Ui.TextMuted;
                }
                else
                {
                    if (!smbOn) { r.SmbCell = "-"; r.SmbColor = Ui.TextMuted; }
                    else if (_smbNames == null) { r.SmbCell = "读取中"; r.SmbColor = Ui.TextMuted; }
                    else if (smbLive) { r.SmbCell = "已开启"; r.SmbColor = Ui.Green; }
                    else { r.SmbCell = "未开启"; r.SmbColor = Ui.Red; }

                    if (!ftpOn) { r.FtpCell = "-"; r.FtpColor = Ui.TextMuted; }
                    else if (ftp) { r.FtpCell = "可用"; r.FtpColor = Ui.Green; }
                    else { r.FtpCell = "未启动"; r.FtpColor = Ui.Red; }

                    if (!webOn) { r.WebCell = "-"; r.WebColor = Ui.TextMuted; }
                    else if (web) { r.WebCell = "可用"; r.WebColor = Ui.Green; }
                    else { r.WebCell = "未启动"; r.WebColor = Ui.Red; }
                }

                bool ok = s.Enabled && hasFolder && (!smbOn || smbLive) && (!ftpOn || ftp) && (!webOn || web);
                string addr = "-";
                if (s.Enabled && hasFolder)
                {
                    if (smbLive) addr = "\\\\" + smbIp + "\\" + s.Name;
                    else if (ftpOn && ftp) addr = "ftp://" + ftpIp + ":" + st.FtpPort + "/" + s.Name;
                    else if (webOn && web) addr = (st.EnableHttps ? "https://" : "http://") + webIp + ":" + st.HttpPort + "/" + s.Name;
                    if (ok && addr != "-") live++;
                }
                else if (s.Enabled && !hasFolder)
                {
                    addr = "文件夹不存在";
                }
                r.Addr = addr;
                r.AddrColor = (addr == "-" || addr == "文件夹不存在") ? Ui.TextMuted : Ui.TextMain;
                rows.Add(r);
            }

            _tblLive.SetRows(rows, BuildLiveRow);
            _lblLiveCount.Text = "共 " + shares.Count + " 个 · 启用 " + enabled + " · 可连 " + live;

            _pillLiveFtp.Ok = ftp;
            _pillLiveFtp.Caption = ftp ? "FTP 运行中 · " + st.FtpPort : "FTP 已停止";
            _pillLiveWeb.Ok = web;
            _pillLiveWeb.Caption = web ? "网页 运行中 · " + st.HttpPort : "网页 已停止";
            if (_smbNames == null)
            {
                if (_smbLoading) { _pillLiveSmb.Neutral = true; _pillLiveSmb.Caption = "SMB 读取中…"; }
                else { _pillLiveSmb.Ok = false; _pillLiveSmb.Caption = "SMB 读取失败"; }
            }
            else
            {
                _pillLiveSmb.Ok = smbLiveCount > 0;
                _pillLiveSmb.Caption = smbLiveCount == 0 ? "SMB 已关闭" : "SMB 已开启 " + smbLiveCount + " 个";
            }
        }

        private static string PickIp(string bind)
        {
            string s = (bind ?? "").Trim();
            if (s.Length > 0 && s != "0.0.0.0" && s != "*" && s != "+") return s;
            var ips = NetUtil.GetLocalIps();
            return ips.Count > 0 ? ips[0] : "127.0.0.1";
        }

        /// <summary>对外地址在第 6 列；只接受真正的地址，避免把「可用 / 未启动」当程序去启动</summary>
        private string SelectedLiveAddr()
        {
            var r = _tblLive == null ? null : _tblLive.Selected;
            if (r == null) return null;
            string a = (r.Addr ?? "").Trim();
            if (a.StartsWith("http://") || a.StartsWith("ftp://") || a.StartsWith("\\\\")) return a;
            return null;
        }

        private async Task CopyLiveAddr()
        {
            string a = SelectedLiveAddr();
            if (a == null)
            {
                await Msg.Info(this, "先选一行有对外地址的共享。", "提示");
                return;
            }
            try
            {
                var clip = TopLevel.GetTopLevel(this)?.Clipboard;
                if (clip != null) await clip.SetTextAsync(a);
                Logger.Log("INFO", "复制共享地址: " + a);
            }
            catch (Exception ex) { await Msg.Info(this, "复制失败：" + ex.Message); }
        }

        private void OpenLiveAddr()
        {
            string a = SelectedLiveAddr();
            if (a == null)
            {
                _ = Msg.Info(this, "这一行现在没有可用的对外地址（共享关闭、协议没开或服务没启动）。", "提示");
                return;
            }
            OpenUrl(a);
        }

        // ================= 共享管理 =================
        private void BuildShares(Grid p)
        {
            p.RowDefinitions = new RowDefinitions("Auto,*,Auto");
            var head = Ui.PageHead("共享管理", "把本机文件夹挂成共享，SMB、FTP、网页三种方式同时对外开放");
            Grid.SetRow(head, 0);
            p.Children.Add(head);

            _tblShares = new Table<ShareRow>(
                new[] { "共享名", "文件夹路径", "说明", "已开放协议", "状态" },
                new[] { "18*", "38*", "10*", "24*", "10*" });
            _tblShares.SetRows(new List<ShareRow>(), BuildShareRow);
            _tblShares.List.DoubleTapped += async (s, e) => await EditShare();
            var card = Ui.Card(_tblShares, new Thickness(1), 10);
            card.Margin = new Thickness(0, 0, 0, 14);
            Grid.SetRow(card, 1);
            p.Children.Add(card);

            var b1 = Ui.Btn("添加共享", BtnKind.Primary, 108);
            var b2 = Ui.Btn("编辑", BtnKind.Normal, 84);
            var b3 = Ui.Btn("删除", BtnKind.Danger, 84);
            var b4 = Ui.Btn("打开文件夹", BtnKind.Normal, 108);
            var b5 = Ui.Btn("同步到 SMB 共享", BtnKind.Normal, 148);
            b1.Click += async (s, e) => await AddShare();
            b2.Click += async (s, e) => await EditShare();
            b3.Click += async (s, e) => await DeleteShare();
            b4.Click += (s, e) => { var r = _tblShares.Selected; if (r != null) OpenFolder(r.S.Path); };
            b5.Click += async (s, e) => await RunSmbJob("SMB 同步结果", () => SmbSync.Sync());
            var bar = Ui.Bar(b1, b2, b3, b4, b5);
            Grid.SetRow(bar, 2);
            p.Children.Add(bar);
        }

        private Control BuildShareRow(ShareRow r)
        {
            var path = Ui.Text(r.S.Path, 12.5, Ui.TextSoft);
            ToolTip.SetTip(path, r.S.Path);
            return _tblShares.Row(
                Ui.Text(r.S.Name, 13, r.S.Enabled ? Ui.TextMain : Ui.TextMuted, FontWeight.Medium),
                path,
                Ui.Text(r.S.Comment, 12.5, Ui.TextMuted),
                Ui.Text(Core.ProtoText(r.S.Protos), 12.5, Ui.TextSoft),
                Ui.Text(r.S.Enabled ? "启用" : "已停用", 12.5, r.S.Enabled ? Ui.Green : Ui.TextMuted));
        }

        private void RefreshShares()
        {
            if (_tblShares == null) return;
            string keep = _tblShares.Selected?.S.Name;
            var rows = new List<ShareRow>();
            foreach (var s in Core.GetShares()) rows.Add(new ShareRow { S = s });
            _tblShares.SetRows(rows, BuildShareRow);
            if (keep != null)
            {
                for (int i = 0; i < rows.Count; i++)
                    if (string.Equals(rows[i].S.Name, keep, StringComparison.OrdinalIgnoreCase)) { _tblShares.List.SelectedIndex = i; break; }
            }
        }

        private async Task AddShare()
        {
            var dlg = new ShareDialog(null);
            if (await dlg.ShowDialog<bool>(this))
            {
                lock (Core.SyncRoot) Core.Data.Shares.Add(dlg.Result);
                Core.Save();
                Logger.Log("INFO", "新增共享: " + dlg.Result.Name + " -> " + dlg.Result.Path);
                RefreshShares();
                RefreshUsers();
                RefreshStatus();
            }
        }

        private async Task EditShare()
        {
            var row = _tblShares.Selected;
            if (row == null)
            {
                await Msg.Info(this, "请先在列表里选中一个共享。", "提示");
                return;
            }
            var dlg = new ShareDialog(row.S);
            if (!await dlg.ShowDialog<bool>(this)) return;

            int moved;
            bool renamed = !string.Equals(row.S.Name, dlg.Result.Name, StringComparison.OrdinalIgnoreCase);
            Core.ApplyShareEdit(row.S.Name, dlg.Result, out moved);
            Core.Save();
            Logger.Log("INFO", "修改共享: " + row.S.Name + " -> " + dlg.Result.Name + (renamed ? "（权限条目同步迁移 " + moved + " 条）" : ""));

            if (renamed && moved > 0)
                await Msg.Info(this, "共享名已经改了，原有 " + moved + " 条账号权限已经跟着迁移到新名字上。", "权限已同步");

            RefreshShares();
            RefreshUsers();
            RefreshLive();
            RefreshStatus();
        }

        private async Task DeleteShare()
        {
            var row = _tblShares.Selected;
            if (row == null)
            {
                await Msg.Info(this, "请先在列表里选中一个共享。", "提示");
                return;
            }
            string name = row.S.Name;
            if (!await Msg.Confirm(this, "确定删除共享“" + name + "”？\n（只从本程序中移除，不会删除磁盘上的文件夹；所有账号对它的权限会一起清掉）", "确认删除", "删除")) return;

            int cleared = Core.DeleteShare(name);
            Core.Save();
            Logger.Log("INFO", "删除共享: " + name + "（同时清理 " + cleared + " 条账号权限）");
            RefreshShares();
            RefreshUsers();
            RefreshLive();
            RefreshStatus();

            if ((row.S.Protos & Proto.SMB) != 0)
            {
                string n = name;
                await Task.Run(() => SmbSync.RemoveShare(n));
                LoadSmbNames(true);
            }
        }

        // ================= 账号管理 =================
        private void BuildUsers(Grid p)
        {
            p.RowDefinitions = new RowDefinitions("Auto,*,Auto");
            var head = Ui.PageHead("账号管理", "每个账号可以针对不同共享，单独设置只读或读写");
            Grid.SetRow(head, 0);
            p.Children.Add(head);

            _tblUsers = new Table<UserRow>(
                new[] { "用户名", "显示名", "角色", "状态", "各共享权限" },
                new[] { "14*", "14*", "10*", "8*", "54*" });
            _tblUsers.SetRows(new List<UserRow>(), BuildUserRow);
            _tblUsers.List.DoubleTapped += async (s, e) => await EditUser();
            var card = Ui.Card(_tblUsers, new Thickness(1), 10);
            card.Margin = new Thickness(0, 0, 0, 14);
            Grid.SetRow(card, 1);
            p.Children.Add(card);

            var b1 = Ui.Btn("添加账号", BtnKind.Primary, 108);
            var b2 = Ui.Btn("编辑", BtnKind.Normal, 84);
            var b3 = Ui.Btn("删除", BtnKind.Danger, 84);
            var b4 = Ui.Btn("修改密码 / 权限", BtnKind.Normal, 140);
            var b5 = Ui.Btn("权限矩阵", BtnKind.Normal, 104);
            b1.Click += async (s, e) => await AddUser();
            b2.Click += async (s, e) => await EditUser();
            b3.Click += async (s, e) => await DeleteUser();
            b4.Click += async (s, e) => await EditUser();
            b5.Click += async (s, e) => await ShowPermMatrix();
            var bar = Ui.Bar(b1, b2, b3, b4, b5);
            Grid.SetRow(bar, 2);
            p.Children.Add(bar);
        }

        private Control BuildUserRow(UserRow r)
        {
            string perms;
            if (r.U.IsAdmin) perms = "全部共享：读写（管理员）";
            else
            {
                var parts = new List<string>();
                foreach (var s in Core.GetShares())
                {
                    int lv = Core.GetPerm(r.U, s.Name);
                    if (lv > Perm.None) parts.Add(s.Name + "：" + Perm.Text(lv));
                }
                perms = parts.Count == 0 ? "（没有任何共享权限）" : string.Join("，", parts);
            }
            IBrush permColor = (!r.U.Enabled || perms.StartsWith("（没有")) ? Ui.TextMuted : Ui.TextSoft;
            var pt = Ui.Text(perms, 12.5, permColor);
            ToolTip.SetTip(pt, perms);
            return _tblUsers.Row(
                Ui.Text(r.U.Name, 13, r.U.Enabled ? Ui.TextMain : Ui.TextMuted, FontWeight.Medium),
                Ui.Text(r.U.Display, 12.5, Ui.TextSoft),
                Ui.Text(r.U.IsAdmin ? "管理员" : "普通用户", 12.5, r.U.IsAdmin ? Ui.Primary : Ui.TextSoft),
                Ui.Text(r.U.Enabled ? "启用" : "已停用", 12.5, r.U.Enabled ? Ui.Green : Ui.TextMuted),
                pt);
        }

        private void RefreshUsers()
        {
            if (_tblUsers == null) return;
            string keep = _tblUsers.Selected?.U.Name;
            var rows = new List<UserRow>();
            foreach (var u in Core.GetUsers()) rows.Add(new UserRow { U = u });
            _tblUsers.SetRows(rows, BuildUserRow);
            if (keep != null)
            {
                for (int i = 0; i < rows.Count; i++)
                    if (string.Equals(rows[i].U.Name, keep, StringComparison.OrdinalIgnoreCase)) { _tblUsers.List.SelectedIndex = i; break; }
            }
        }

        private async Task AddUser()
        {
            var dlg = new UserDialog(null, false, false);
            if (!await dlg.ShowDialog<bool>(this)) return;
            lock (Core.SyncRoot) Core.Data.Users.Add(dlg.Result);
            Core.Save();
            Logger.Log("INFO", "新增账号: " + dlg.Result.Name + "（权限 " + Core.PermCount(dlg.Result) + " 项）");
            RefreshUsers();
            RefreshStatus();
        }

        private async Task EditUser()
        {
            var row = _tblUsers.Selected;
            if (row == null)
            {
                await Msg.Info(this, "请先在列表里选中一个账号。", "提示");
                return;
            }
            var dlg = new UserDialog(row.U, true, false);
            if (!await dlg.ShowDialog<bool>(this)) return;

            lock (Core.SyncRoot)
            {
                var t = Core.FindUserNoLock(row.U.Name);
                if (t == null) return;
                t.Display = dlg.Result.Display;
                t.IsAdmin = dlg.Result.IsAdmin;
                t.Enabled = dlg.Result.Enabled;
                t.Perms = dlg.Result.Perms;
                if (!string.IsNullOrEmpty(dlg.Result.PwHex)) t.PwHex = dlg.Result.PwHex;
            }
            Core.Save();
            Logger.Log("INFO", "修改账号: " + row.U.Name + "（权限 " + Core.PermCount(Core.GetUserCopy(row.U.Name)) + " 项）");
            RefreshUsers();
            RefreshStatus();
        }

        private async Task DeleteUser()
        {
            var row = _tblUsers.Selected;
            if (row == null)
            {
                await Msg.Info(this, "请先在列表里选中一个账号。", "提示");
                return;
            }
            var u = row.U;
            int admins = 0;
            foreach (var x in Core.GetUsers()) if (x.IsAdmin) admins++;
            if (u.IsAdmin && admins <= 1)
            {
                await Msg.Info(this, "这是最后一个管理员账号，不能删除。", "提示");
                return;
            }
            string ask = string.Equals(u.Name, "admin", StringComparison.OrdinalIgnoreCase)
                ? "admin 是默认账号，确定删除？\n（Windows 系统里的同名账户不会被删除）"
                : "确定删除账号“" + u.Name + "”？\n（Windows 系统里的同名账户不会被删除，如需清理请到“本机用户和组”里手工删除）";
            if (!await Msg.Confirm(this, ask, "确认删除", "删除")) return;

            lock (Core.SyncRoot)
            {
                var t = Core.FindUserNoLock(u.Name);
                if (t != null) Core.Data.Users.Remove(t);
            }
            Core.Save();
            Logger.Log("INFO", "删除账号: " + u.Name);
            RefreshUsers();
            RefreshStatus();
        }

        private async Task ShowPermMatrix()
        {
            var dlg = new PermMatrixDialog();
            await dlg.ShowDialog(this);
            RefreshUsers();
        }

        // ================= 日志 =================
        private void BuildLogs(Grid p)
        {
            p.RowDefinitions = new RowDefinitions("Auto,*,Auto");
            var head = Ui.PageHead("运行日志", "记录登录、上传、删除等操作，出问题时先看这里");
            Grid.SetRow(head, 0);
            p.Children.Add(head);

            _logScroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
            };
            _logText = new SelectableTextBlock
            {
                Text = "",
                FontFamily = Ui.Mono,
                FontSize = 12,
                Foreground = Ui.TextSoft,
                TextWrapping = TextWrapping.NoWrap
            };
            _logScroll.Content = _logText;
            var card = Ui.Card(_logScroll, new Thickness(14), 10);
            card.Margin = new Thickness(0, 0, 0, 14);
            Grid.SetRow(card, 1);
            p.Children.Add(card);

            var b1 = Ui.Btn("立即刷新", BtnKind.Normal, 100);
            var b2 = Ui.Btn("清空日志", BtnKind.Normal, 100);
            var b3 = Ui.Btn("打开日志文件", BtnKind.Normal, 120);
            b1.Click += (s, e) => RefreshLog(true);
            b2.Click += async (s, e) =>
            {
                if (!await Msg.Confirm(this, "确定清空日志？", "确认", "清空")) return;
                Logger.Clear();
                _logText.Text = "";
            };
            b3.Click += (s, e) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = AppPaths.LogPath, UseShellExecute = true }); }
                catch { }
            };
            var bar = Ui.Bar(b1, b2, b3);
            Grid.SetRow(bar, 2);
            p.Children.Add(bar);
        }

        private void RefreshLog(bool force)
        {
            if (_logText == null) return;
            string t = Logger.ReadTail(200 * 1024);
            if (!force && _logText.Text == t) return;
            _logText.Text = t;
            Dispatcher.UIThread.Post(() =>
            {
                if (_logScroll != null) _logScroll.Offset = new Vector(0, _logScroll.Extent.Height);
            }, DispatcherPriority.Background);
        }
    }
}
