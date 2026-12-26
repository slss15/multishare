using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    public partial class MainWindow : Window
    {
        // ---- 骨架 ----
        private Grid _host;
        private Control[] _pages;
        private Button[] _navBtns;
        private Border[] _navBars;
        private TextBlock[] _navTexts;
        private Pill _pillFtp, _pillWeb;

        // ---- 概览 ----
        private StatusCard _cardFtp, _cardWeb, _cardSmb, _cardRole;
        private Button _btnFtpToggle, _btnWebToggle, _btnSmbToggle;
        private NumericUpDown _numFtp, _numHttp;
        private ComboBox _cmbFtpIp, _cmbHttpIp;
        private readonly List<string> _bindIps = new List<string>();
        private Control _ftpPortPair, _ftpIpPair, _webPortPair, _webIpPair;
        private CheckBox _chkFtps, _chkHttps;
        private Button _tabFtp, _tabWeb, _btnApplyPort;
        private string _portTab = "ftp";
        private TextBox _txtAddrWeb, _txtAddrFtp, _txtAddrSmb;
        private Button _btnStart, _btnStop, _btnSync;
        private CheckBox _chkAuto;

        // ---- 当前共享 ----
        private Table<LiveRow> _tblLive;
        private Pill _pillLiveFtp, _pillLiveWeb, _pillLiveSmb;
        private TextBlock _lblLiveCount;
        private List<string> _smbNames;      // 系统里实际存在的共享名；null = 还没读到
        private bool _smbLoading;
        private DateTime _smbAt = DateTime.MinValue;

        // ---- 共享 / 账号 / 日志 ----
        private Table<ShareRow> _tblShares;
        private Table<UserRow> _tblUsers;
        private SelectableTextBlock _logText;
        private ScrollViewer _logScroll;

        private DispatcherTimer _tmr;
        private int _page;

        public MainWindow()
        {
            Title = "多协议共享工具";
            Width = 1100;
            Height = 720;
            MinWidth = 980;
            MinHeight = 600;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Ui.Bg;

            BuildUi();

            Opened += (s, e) => OnOpened();
            Closing += (s, e) => OnClosing();

            _tmr = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _tmr.Tick += (s, e) =>
            {
                RefreshStatus();
                if (_page == 4) RefreshLog(false);
            };
        }

        // ================= 骨架 =================
        private void BuildUi()
        {
            var root = new Grid();
            root.RowDefinitions = new RowDefinitions("64,*");

            root.Children.Add(BuildHeader());

            var body = new Grid();
            body.ColumnDefinitions = new ColumnDefinitions("206,*");
            Grid.SetRow(body, 1);

            body.Children.Add(BuildNav());

            _host = new Grid { Margin = new Thickness(20, 16, 20, 16), Background = Ui.Bg };
            Grid.SetColumn(_host, 1);
            body.Children.Add(_host);

            root.Children.Add(body);
            Content = root;

            BuildPages();
        }

        private Control BuildHeader()
        {
            var b = new Border
            {
                Background = Ui.CardBg,
                BorderBrush = Ui.BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            var g = new Grid { Margin = new Thickness(22, 0, 22, 0) };
            g.ColumnDefinitions = new ColumnDefinitions("*,Auto");

            var left = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
            left.Children.Add(Ui.Bold("多协议共享工具", 17));
            left.Children.Add(Ui.Text("Windows 服务端 · SMB / FTP / HTTP + WebDAV", 11.5, Ui.TextMuted));
            g.Children.Add(left);

            var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            _pillFtp = new Pill("FTP 已停止");
            _pillWeb = new Pill("网页 已停止");
            right.Children.Add(_pillWeb);
            right.Children.Add(_pillFtp);
            Grid.SetColumn(right, 1);
            g.Children.Add(right);

            b.Child = g;
            return b;
        }

        private Control BuildNav()
        {
            var b = new Border
            {
                Background = Ui.CardBg,
                BorderBrush = Ui.BorderBrush,
                BorderThickness = new Thickness(0, 0, 1, 0)
            };
            var outer = new DockPanel { Margin = new Thickness(13, 16, 13, 12) };

            var tip = Ui.Text("配置：data\\config.json\n日志：logs\\app.log", 11, Ui.TextMuted, FontWeight.Normal, TextWrapping.Wrap);
            tip.VerticalAlignment = VerticalAlignment.Bottom;
            DockPanel.SetDock(tip, Dock.Bottom);
            outer.Children.Add(tip);

            var list = new StackPanel { Orientation = Orientation.Vertical, Spacing = 4 };
            string[] names = { "概览", "当前共享", "共享管理", "账号管理", "运行日志" };
            _navBtns = new Button[names.Length];
            _navBars = new Border[names.Length];
            _navTexts = new TextBlock[names.Length];

            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                var bar = new Border
                {
                    Width = 3,
                    Height = 16,
                    CornerRadius = new CornerRadius(2),
                    Background = Brushes.Transparent,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var tb = Ui.Text(names[i], 13.5, Ui.TextSoft, FontWeight.Medium);
                var sp = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 10,
                    Margin = new Thickness(11, 0, 0, 0)
                };
                sp.Children.Add(bar);
                sp.Children.Add(tb);

                var btn = new Button
                {
                    Content = sp,
                    Height = 40,
                    Padding = new Thickness(0),
                    Background = Brushes.Transparent,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Template = Ui.FlatTemplate()
                };
                btn.Click += (s, e) => ShowPage(idx);

                _navBtns[i] = btn;
                _navBars[i] = bar;
                _navTexts[i] = tb;
                list.Children.Add(btn);
            }

            outer.Children.Add(list);
            b.Child = outer;
            return b;
        }

        private void BuildPages()
        {
            _pages = new Control[5];
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i] = new Grid { IsVisible = false };
                _host.Children.Add(_pages[i]);
            }
            BuildOverview((Grid)_pages[0]);
            BuildLive((Grid)_pages[1]);
            BuildShares((Grid)_pages[2]);
            BuildUsers((Grid)_pages[3]);
            BuildLogs((Grid)_pages[4]);
        }

        private void ShowPage(int idx)
        {
            _page = idx;
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i].IsVisible = (i == idx);
                bool sel = (i == idx);
                _navBars[i].Background = sel ? Ui.Primary : Brushes.Transparent;
                _navTexts[i].Foreground = sel ? Ui.Primary : Ui.TextSoft;
                _navTexts[i].FontWeight = sel ? FontWeight.SemiBold : FontWeight.Medium;
                _navBtns[i].Background = sel ? Ui.PrimarySoft : Brushes.Transparent;
            }
            if (idx == 1) { _smbAt = DateTime.MinValue; RefreshLive(); }
            if (idx == 4) RefreshLog(true);
        }

        // ================= 概览页 =================
        private void BuildOverview(Grid p)
        {
            p.RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto");

            // 四张状态卡
            var cards = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*"), Margin = new Thickness(0, 0, 0, 14) };
            _cardFtp = new StatusCard("FTP 服务");
            _cardWeb = new StatusCard("网页 / WebDAV");
            _cardSmb = new StatusCard("SMB 共享");
            _cardRole = new StatusCard("当前权限");
            _cardFtp.Margin = new Thickness(0, 0, 12, 0);
            _cardWeb.Margin = new Thickness(0, 0, 12, 0);
            _cardSmb.Margin = new Thickness(0, 0, 12, 0);
            _cardFtp.MinHeight = 116;
            _cardWeb.MinHeight = 116;
            _cardSmb.MinHeight = 116;
            _cardRole.MinHeight = 116;
            for (int i = 0; i < 4; i++) Grid.SetColumn(i == 0 ? _cardFtp : i == 1 ? _cardWeb : i == 2 ? (Control)_cardSmb : _cardRole, i);
            cards.Children.Add(_cardFtp);
            cards.Children.Add(_cardWeb);
            cards.Children.Add(_cardSmb);
            cards.Children.Add(_cardRole);

            _btnFtpToggle = _cardFtp.Action;
            _btnFtpToggle.IsVisible = true;
            _btnFtpToggle.Click += (s, e) => ToggleFtp();
            _btnWebToggle = _cardWeb.Action;
            _btnWebToggle.IsVisible = true;
            _btnWebToggle.Click += (s, e) => ToggleWeb();
            _btnSmbToggle = _cardSmb.Action;
            _btnSmbToggle.IsVisible = true;
            _btnSmbToggle.Click += (s, e) => ToggleSmb();

            p.Children.Add(cards);

            // 端口卡
            var portInner = new Grid();
            portInner.RowDefinitions = new RowDefinitions("Auto,Auto");
            var ph = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            ph.Children.Add(Ui.Bold("端口设置", 13.5));
            var hint = Ui.Text("两种服务的端口都在 1024 以上，不需要管理员权限", 11.5, Ui.TextMuted);
            hint.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(hint, 1);
            ph.Children.Add(hint);
            portInner.Children.Add(ph);

            var prow = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = false };
            _btnApplyPort = Ui.Btn("保存并重启 FTP", BtnKind.Primary, 152, 34);
            _btnApplyPort.VerticalAlignment = VerticalAlignment.Center;
            _btnApplyPort.Click += (s, e) => BtnApplyPort_Click();
            DockPanel.SetDock(_btnApplyPort, Dock.Right);
            prow.Children.Add(_btnApplyPort);

            var leftWrap = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            _tabFtp = Ui.Btn("FTP", BtnKind.Primary, 76, 34);
            _tabWeb = Ui.Btn("网页 / WebDAV", BtnKind.Normal, 124, 34);
            _tabFtp.Click += (s, e) => SetPortTab("ftp");
            _tabWeb.Click += (s, e) => SetPortTab("web");
            leftWrap.Children.Add(_tabFtp);
            leftWrap.Children.Add(_tabWeb);

            _numFtp = new NumericUpDown { Minimum = 1024, Maximum = 65535, Value = 2121, Increment = 1, FormatString = "0", Width = 112, Height = 34, FontSize = 13 };
            _numHttp = new NumericUpDown { Minimum = 1024, Maximum = 65535, Value = 8080, Increment = 1, FormatString = "0", Width = 112, Height = 34, FontSize = 13 };
            _ftpPortPair = Pair("端口", _numFtp);
            _webPortPair = Pair("端口", _numHttp);
            _webPortPair.IsVisible = false;
            leftWrap.Children.Add(_ftpPortPair);
            leftWrap.Children.Add(_webPortPair);

            _cmbFtpIp = new ComboBox { Width = 208, Height = 34, FontSize = 13 };
            _cmbHttpIp = new ComboBox { Width = 208, Height = 34, FontSize = 13 };
            _ftpIpPair = Pair("监听 IP", _cmbFtpIp);
            _webIpPair = Pair("监听 IP", _cmbHttpIp);
            _webIpPair.IsVisible = false;
            leftWrap.Children.Add(_ftpIpPair);
            leftWrap.Children.Add(_webIpPair);

            _chkFtps = new CheckBox { Content = "启用 FTPS (TLS)", FontSize = 12.5, Foreground = Ui.TextMuted, VerticalAlignment = VerticalAlignment.Center };
            _chkHttps = new CheckBox { Content = "启用 HTTPS (自签证书)", FontSize = 12.5, Foreground = Ui.TextMuted, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
            leftWrap.Children.Add(_chkFtps);
            leftWrap.Children.Add(_chkHttps);

            prow.Children.Add(leftWrap);
            Grid.SetRow(prow, 1);
            portInner.Children.Add(prow);
            var portCard = Ui.Card(portInner, new Thickness(18, 14, 18, 16));
            portCard.Margin = new Thickness(0, 0, 0, 14);
            Grid.SetRow(portCard, 1);
            p.Children.Add(portCard);

            // 访问地址卡
            var addrInner = new Grid();
            addrInner.RowDefinitions = new RowDefinitions("Auto,*");
            var ah = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            ah.Children.Add(Ui.Bold("本机访问地址", 13.5));
            ah.Children.Add(Ui.Text("把 IP 换成下面任意一个，发给要访问的设备", 11.5, Ui.TextMuted));
            addrInner.Children.Add(ah);

            var cols = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), Margin = new Thickness(0, 10, 0, 0) };
            _txtAddrWeb = AddrBox(false);
            _txtAddrFtp = AddrBox(false);
            _txtAddrSmb = AddrBox(true);
            cols.Children.Add(AddrCol(0, "网页 / WebDAV", "手机、电脑浏览器直接打开", _txtAddrWeb));
            var c1 = AddrCol(1, "FTP 客户端", "FileZilla / 手机文件管理器", _txtAddrFtp);
            c1.Margin = new Thickness(14, 0, 14, 0);
            cols.Children.Add(c1);
            cols.Children.Add(AddrCol(2, "Windows 原生共享", "资源管理器地址栏或映射驱动器", _txtAddrSmb));
            Grid.SetRow(cols, 1);
            addrInner.Children.Add(cols);
            var addrCard = Ui.Card(addrInner, new Thickness(18, 14, 18, 16));
            addrCard.Margin = new Thickness(0, 0, 0, 14);
            Grid.SetRow(addrCard, 2);
            p.Children.Add(addrCard);

            // 底部操作条
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            _btnStart = Ui.Btn("全部启动", BtnKind.Primary, 106);
            _btnStop = Ui.Btn("全部停止", BtnKind.Normal, 100);
            _btnSync = Ui.Btn("同步到 SMB 共享", BtnKind.Normal, 148);
            var btnOpenWeb = Ui.Btn("打开网页", BtnKind.Normal, 96);
            var btnOpenLogs = Ui.Btn("日志目录", BtnKind.Normal, 92);
            _chkAuto = new CheckBox { Content = "开机自启动", FontSize = 12.5, Foreground = Ui.TextMuted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };

            _btnStart.Click += (s, e) => StartServers();
            _btnStop.Click += (s, e) => { Host.Stop(); RefreshStatus(); UpdateAddr(); };
            _btnSync.Click += async (s, e) => await RunSmbJob("SMB 同步结果", () => SmbSync.Sync());
            btnOpenWeb.Click += (s, e) =>
            {
                bool https;
                lock (Core.SyncRoot) https = Core.Data.Settings.EnableHttps;
                OpenUrl((https ? "https" : "http") + "://127.0.0.1:" + Ports().http + "/");
            };
            btnOpenLogs.Click += (s, e) => OpenFolder(AppPaths.LogDir);
            _chkAuto.IsCheckedChanged += (s, e) => StartupHelper.Set(_chkAuto.IsChecked == true);

            bar.Children.Add(_btnStart);
            bar.Children.Add(_btnStop);
            bar.Children.Add(_btnSync);
            bar.Children.Add(btnOpenWeb);
            bar.Children.Add(btnOpenLogs);
            bar.Children.Add(_chkAuto);
            Grid.SetRow(bar, 3);
            p.Children.Add(bar);
        }

        private static Control Pair(string label, Control input)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            var t = Ui.Text(label, 12, Ui.TextMuted);
            sp.Children.Add(t);
            sp.Children.Add(input);
            return sp;
        }

        private static TextBox AddrBox(bool wrap)
        {
            return new TextBox
            {
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                FontFamily = Ui.Mono,
                FontSize = 12,
                Background = Ui.CardBg,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                MinHeight = 96
            };
        }

        private static Control AddrCol(int col, string title, string sub, TextBox box)
        {
            var g = new Grid();
            g.RowDefinitions = new RowDefinitions("Auto,*");
            var head = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2, Margin = new Thickness(0, 0, 0, 6) };
            head.Children.Add(Ui.Text(title, 12.5, Ui.TextMain, FontWeight.SemiBold));
            head.Children.Add(Ui.Text(sub, 11, Ui.TextMuted));
            g.Children.Add(head);
            Grid.SetRow(box, 1);
            g.Children.Add(box);
            Grid.SetColumn(g, col);
            return g;
        }

        // ================= 端口与绑定 =================
        private (int ftp, int http) Ports()
        {
            lock (Core.SyncRoot) return (Core.Data.Settings.FtpPort, Core.Data.Settings.HttpPort);
        }

        private void FillBindCombos()
        {
            _bindIps.Clear();
            _bindIps.Add("0.0.0.0");
            _bindIps.Add("127.0.0.1");
            foreach (var ip in NetUtil.GetLocalIps())
                if (!_bindIps.Contains(ip)) _bindIps.Add(ip);

            string ftpIp, webIp;
            lock (Core.SyncRoot)
            {
                ftpIp = Core.Data.Settings.FtpBindIp ?? "0.0.0.0";
                webIp = Core.Data.Settings.HttpBindIp ?? "0.0.0.0";
            }
            FillOne(_cmbFtpIp, ftpIp);
            FillOne(_cmbHttpIp, webIp);
        }

        private void FillOne(ComboBox cmb, string selected)
        {
            var items = new List<string>();
            for (int i = 0; i < _bindIps.Count; i++)
            {
                string ip = _bindIps[i];
                items.Add(i == 0 ? "全部网卡（0.0.0.0）" : (i == 1 ? "仅本机（127.0.0.1）" : ip));
            }
            int idx = _bindIps.IndexOf(selected);
            if (idx < 0)
            {
                // 配置里的 IP 现在不在本机（换过网络），保留一项并标出来，不静默改地址
                _bindIps.Add(selected);
                items.Add(selected + "（当前不可用）");
                idx = _bindIps.Count - 1;
            }
            cmb.ItemsSource = items;
            cmb.SelectedIndex = idx;
        }

        private string ComboIp(ComboBox cmb)
        {
            int i = cmb.SelectedIndex;
            if (i < 0) return "0.0.0.0";
            if (i < _bindIps.Count) return _bindIps[i];
            return "0.0.0.0";
        }

        private void SetPortTab(string tab)
        {
            _portTab = (tab == "web") ? "web" : "ftp";
            bool ftp = _portTab == "ftp";
            _ftpPortPair.IsVisible = ftp;
            _ftpIpPair.IsVisible = ftp;
            _chkFtps.IsVisible = ftp;
            _webPortPair.IsVisible = !ftp;
            _webIpPair.IsVisible = !ftp;
            _chkHttps.IsVisible = !ftp;
            SetKind(_tabFtp, ftp ? BtnKind.Primary : BtnKind.Normal);
            SetKind(_tabWeb, ftp ? BtnKind.Normal : BtnKind.Primary);
            SetText(_btnApplyPort, ftp ? "保存并重启 FTP" : "保存并重启网页");
        }

        private static void SetKind(Button b, BtnKind kind)
        {
            IBrush bg = Brushes.Transparent, fg = Ui.TextMain;
            if (kind == BtnKind.Primary) { bg = Ui.Primary; fg = Brushes.White; }
            else if (kind == BtnKind.Danger) { bg = Ui.RedSoft; fg = Ui.Red; }
            else { bg = Ui.Hover; fg = Ui.TextMain; }
            b.Background = bg;
            if (b.Content is TextBlock tb) tb.Foreground = fg;
        }

        private static void SetText(Button b, string text)
        {
            if (b.Content is TextBlock tb) tb.Text = text;
            else b.Content = text;
        }

        private void CommitPorts(bool ftp, bool web)
        {
            lock (Core.SyncRoot)
            {
                if (ftp)
                {
                    Core.Data.Settings.FtpPort = (int)(_numFtp.Value ?? 2121m);
                    Core.Data.Settings.FtpBindIp = ComboIp(_cmbFtpIp);
                    Core.Data.Settings.EnableFtps = _chkFtps.IsChecked == true;
                }
                if (web)
                {
                    Core.Data.Settings.HttpPort = (int)(_numHttp.Value ?? 8080m);
                    Core.Data.Settings.HttpBindIp = ComboIp(_cmbHttpIp);
                    Core.Data.Settings.EnableHttps = _chkHttps.IsChecked == true;
                }
            }
            try { Core.Save(); } catch { }
        }

        private void StartServers()
        {
            CommitPorts(true, true);
            string ftpIp, webIp;
            int ftpPort, webPort;
            lock (Core.SyncRoot)
            {
                ftpIp = Core.Data.Settings.FtpBindIp;
                webIp = Core.Data.Settings.HttpBindIp;
                ftpPort = Core.Data.Settings.FtpPort;
                webPort = Core.Data.Settings.HttpPort;
            }
            string err = Host.Start(ftpIp, ftpPort, webIp, webPort);
            if (err != null)
                _ = Msg.Info(this, err + "\n\n常见原因：端口已被其它程序占用（可换个端口），监听 IP 不在本机，或防火墙拦截（首次运行要点“允许访问”）。", "服务启动失败");
            RefreshStatus();
            UpdateAddr();
        }

        private void ToggleFtp()
        {
            if (Host.Ftp.Running)
            {
                Host.StopFtp();
            }
            else
            {
                CommitPorts(true, false);
                string ip; int port;
                lock (Core.SyncRoot) { ip = Core.Data.Settings.FtpBindIp; port = Core.Data.Settings.FtpPort; }
                string err = Host.StartFtp(ip, port);
                if (err != null)
                    _ = Msg.Info(this, err + "\n\n常见原因：端口已被其它程序占用（可换个端口），监听 IP 不在本机，或防火墙拦截（首次运行要点“允许访问”）。", "FTP 启动失败");
            }
            RefreshStatus();
            UpdateAddr();
        }

        private void ToggleWeb()
        {
            if (Host.Web.Running)
            {
                Host.StopWeb();
            }
            else
            {
                CommitPorts(false, true);
                string ip; int port;
                lock (Core.SyncRoot) { ip = Core.Data.Settings.HttpBindIp; port = Core.Data.Settings.HttpPort; }
                string err = Host.StartWeb(ip, port);
                if (err != null)
                    _ = Msg.Info(this, err + "\n\n常见原因：端口已被其它程序占用（可换个端口），监听 IP 不在本机，或防火墙拦截（首次运行要点“允许访问”）。", "网页服务启动失败");
            }
            RefreshStatus();
            UpdateAddr();
        }

        private void BtnApplyPort_Click()
        {
            bool isFtp = _portTab == "ftp";
            string bindIp = isFtp ? ComboIp(_cmbFtpIp) : ComboIp(_cmbHttpIp);
            int port = isFtp ? (int)(_numFtp.Value ?? 2121m) : (int)(_numHttp.Value ?? 8080m);

            string otherIp;
            int otherPort;
            lock (Core.SyncRoot)
            {
                otherIp = isFtp ? (Core.Data.Settings.HttpBindIp ?? "0.0.0.0") : (Core.Data.Settings.FtpBindIp ?? "0.0.0.0");
                otherPort = isFtp ? Core.Data.Settings.HttpPort : Core.Data.Settings.FtpPort;
            }
            bool otherRunning = isFtp ? Host.Web.Running : Host.Ftp.Running;
            if (otherRunning && otherPort == port && string.Equals(otherIp, bindIp, StringComparison.OrdinalIgnoreCase))
            {
                _ = Msg.Info(this, (isFtp ? "网页" : "FTP") + " 正在 " + NetUtil.BindText(otherIp) + ":" + otherPort + " 上监听，\n同一个 IP 和端口不能同时被两种协议占用。\n换个端口，或者给两种协议选不同的监听 IP。", "提示");
                return;
            }

            lock (Core.SyncRoot)
            {
                if (isFtp)
                {
                    Core.Data.Settings.FtpPort = port;
                    Core.Data.Settings.FtpBindIp = bindIp;
                }
                else
                {
                    Core.Data.Settings.HttpPort = port;
                    Core.Data.Settings.HttpBindIp = bindIp;
                }
            }
            Core.Save();

            // 只重启当前这个协议
            if (isFtp && Host.Ftp.Running)
            {
                Host.StopFtp();
                string err = Host.StartFtp(bindIp, port);
                if (err != null) _ = Msg.Info(this, err, "FTP 重启失败");
            }
            else if (!isFtp && Host.Web.Running)
            {
                Host.StopWeb();
                string err = Host.StartWeb(bindIp, port);
                if (err != null) _ = Msg.Info(this, err, "网页重启失败");
            }

            Logger.Log("INFO", (isFtp ? "FTP" : "网页") + " 端口/监听地址改为 " + NetUtil.BindText(bindIp) + ":" + port);
            RefreshStatus();
            UpdateAddr();
            if (_page == 1) RefreshLive();
        }

        // ================= 状态刷新 =================
        private void RefreshStatus()
        {
            bool ftp = Host.Ftp.Running;
            bool web = Host.Web.Running;
            bool admin = AdminCheck.IsAdmin();

            string ftpBind, webBind;
            int ftpPort, webPort;
            lock (Core.SyncRoot)
            {
                ftpBind = NetUtil.BindText(Core.Data.Settings.FtpBindIp);
                webBind = NetUtil.BindText(Core.Data.Settings.HttpBindIp);
                ftpPort = Core.Data.Settings.FtpPort;
                webPort = Core.Data.Settings.HttpPort;
            }

            _cardFtp.Ok = ftp;
            _cardFtp.Value = ftp ? "运行中" : "已停止";
            _cardFtp.Sub = ftpBind + " : " + ftpPort;

            _cardWeb.Ok = web;
            _cardWeb.Value = web ? "运行中" : "已停止";
            _cardWeb.Sub = webBind + " : " + webPort;

            LoadSmbNames(false);
            List<string> want = SmbState.ConfigShares();
            int have = _smbNames == null ? 0 : SmbState.CountOpen(_smbNames, want);
            bool all = want.Count > 0 && have == want.Count;

            if (want.Count == 0)
            {
                _cardSmb.Ok = false;
                _cardSmb.Value = "未配置";
                _cardSmb.Sub = "还没有共享勾选 SMB";
                _btnSmbToggle.IsVisible = false;
            }
            else if (_smbNames == null)
            {
                _cardSmb.Ok = false;
                _cardSmb.Value = _smbLoading ? "读取中" : "读取失败";
                _cardSmb.Sub = want.Count + " 个共享等着开启";
                _btnSmbToggle.IsVisible = true;
                _cardSmb.ActionText = "开启";
                _cardSmb.ActionKind = BtnKind.Primary;
                _btnSmbToggle.IsEnabled = !_smbLoading;
            }
            else
            {
                _cardSmb.Ok = all;
                _cardSmb.Value = all ? "已开启" : (have == 0 ? "已关闭" : "部分开启");
                _cardSmb.Sub = all ? "\\\\本机IP\\共享名 可直接访问"
                    : (have == 0 ? "其他电脑现在看不到这些共享"
                        : "已开启 " + have + "/" + want.Count + "，还差 " + (want.Count - have) + " 个");
                _btnSmbToggle.IsVisible = true;
                _cardSmb.ActionText = all ? "关闭" : "开启";
                _cardSmb.ActionKind = all ? BtnKind.Danger : BtnKind.Primary;
                _btnSmbToggle.IsEnabled = true;
            }

            _cardRole.Ok = admin;
            _cardRole.Value = admin ? "管理员" : "普通用户";
            _cardRole.Sub = admin ? "可直接创建系统账户与共享" : "开启/关闭 SMB 时会弹 UAC 授权";

            _pillFtp.Ok = ftp;
            _pillFtp.Caption = "FTP " + (ftp ? "运行中 · " + ftpPort : "已停止");
            _pillWeb.Ok = web;
            _pillWeb.Caption = "网页 " + (web ? "运行中 · " + webPort : "已停止");

            _cardFtp.ActionText = ftp ? "停止" : "启动";
            _cardFtp.ActionKind = ftp ? BtnKind.Normal : BtnKind.Primary;
            _btnFtpToggle.IsEnabled = true;
            _cardWeb.ActionText = web ? "停止" : "启动";
            _cardWeb.ActionKind = web ? BtnKind.Normal : BtnKind.Primary;
            _btnWebToggle.IsEnabled = true;
        }

        private void UpdateAddr()
        {
            var all = NetUtil.GetLocalIps();
            string ftpBind = "0.0.0.0", webBind = "0.0.0.0";
            int ftpPort = 2121, webPort = 8080;
            bool https = false;
            lock (Core.SyncRoot)
            {
                ftpBind = Core.Data.Settings.FtpBindIp ?? "0.0.0.0";
                webBind = Core.Data.Settings.HttpBindIp ?? "0.0.0.0";
                ftpPort = Core.Data.Settings.FtpPort;
                webPort = Core.Data.Settings.HttpPort;
                https = Core.Data.Settings.EnableHttps;
            }
            var webIps = BindIpList(webBind, all);
            var ftpIps = BindIpList(ftpBind, all);

            var sw = new System.Text.StringBuilder();
            if (webIps.Count == 0) sw.AppendLine("未检测到局域网 IP");
            foreach (var ip in webIps) sw.AppendLine((https ? "https://" : "http://") + ip + ":" + webPort + "/");
            if (webIps.Count > 0) { sw.AppendLine(); sw.AppendLine("映射网络驱动器也填这个地址" + BindNote(webBind) + "。"); }
            _txtAddrWeb.Text = sw.ToString();

            var sf = new System.Text.StringBuilder();
            if (ftpIps.Count == 0) sf.AppendLine("未检测到局域网 IP");
            foreach (var ip in ftpIps) sf.AppendLine("ftp://" + ip + ":" + ftpPort);
            if (ftpIps.Count > 0) { sf.AppendLine(); sf.AppendLine("用户名密码用这里建的账号" + BindNote(ftpBind) + "。"); }
            _txtAddrFtp.Text = sf.ToString();

            var ss = new System.Text.StringBuilder();
            var smbIps = all.Count == 0 ? new List<string> { "127.0.0.1" } : all;
            foreach (var ip in smbIps) ss.AppendLine("\\\\" + ip + "\\共享名");
            ss.AppendLine();
            List<string> want = SmbState.ConfigShares();
            int have = _smbNames == null ? 0 : SmbState.CountOpen(_smbNames, want);
            if (want.Count == 0) ss.AppendLine("还没有共享勾选 SMB。先到「共享管理」里编辑共享并勾上 SMB，再回概览页点「开启」。");
            else if (have == 0) ss.AppendLine("SMB 当前是关闭状态。回到概览页点 SMB 卡上的「开启」，这些共享就会出现在网络里。");
            else if (have < want.Count) ss.AppendLine("还有 " + (want.Count - have) + " 个共享没开启。点底部的「同步到 SMB 共享」补齐。");
            else ss.AppendLine("SMB 已开启，其他电脑在地址栏输入 \\\\本机IP\\共享名 即可访问。");
            _txtAddrSmb.Text = ss.ToString();
        }

        private static List<string> BindIpList(string bind, List<string> all)
        {
            string s = (bind ?? "").Trim();
            if (s.Length == 0 || s == "0.0.0.0" || s == "*" || s == "+")
                return all.Count == 0 ? new List<string>() : all;
            return new List<string> { s };
        }

        private static string BindNote(string bind)
        {
            string s = (bind ?? "").Trim();
            if (s.Length == 0 || s == "0.0.0.0" || s == "*" || s == "+") return "";
            return "（只监听 " + s + "）";
        }

        // ================= SMB =================
        private void LoadSmbNames(bool force)
        {
            if (_smbLoading) return;
            if (!force && _smbNames != null && (DateTime.Now - _smbAt).TotalSeconds < 15) return;
            _smbLoading = true;
            Task.Run(() => SmbState.ReadSystemShares()).ContinueWith(t =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _smbLoading = false;
                    _smbNames = t.IsFaulted ? null : t.Result;
                    _smbAt = DateTime.Now;
                    RefreshStatus();
                });
            });
        }

        private void ToggleSmb()
        {
            if (_smbNames == null)
            {
                _ = Msg.Info(this, "还没读到系统里的共享状态，请稍等几秒再点。", "SMB 共享");
                return;
            }

            List<string> want = SmbState.ConfigShares();
            var present = new List<string>();
            foreach (string n in want) if (SmbState.Has(_smbNames, n)) present.Add(n);

            if (present.Count > 0)
            {
                _ = ToggleSmbCloseAsync(present);
                return;
            }

            // 开启：配置里勾了 SMB 的 + 上次关闭时记住的（配置里已删掉的不恢复）
            var targets = new List<string>(want);
            lock (Core.SyncRoot)
            {
                foreach (string n in Core.Data.Settings.SmbClosed)
                    if (!targets.Exists(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase)) &&
                        Core.Data.Shares.Exists(s => string.Equals(s.Name, n, StringComparison.OrdinalIgnoreCase)))
                        targets.Add(n);
            }
            if (targets.Count == 0)
            {
                _ = Msg.Info(this, "还没有共享勾选 SMB。\n\n先到【共享管理】编辑一个共享，勾上“SMB（Windows 原生共享）”，再回来点这个开关。", "还没有可开启的 SMB 共享");
                return;
            }
            _ = RunSmbJob("开启 SMB 共享", () => SmbSync.Sync(targets));
        }

        private async Task ToggleSmbCloseAsync(List<string> present)
        {
            bool ok = await Msg.Confirm(this,
                "要关闭这 " + present.Count + " 个 SMB 共享吗？\n\n" + string.Join("、", present) +
                "\n\n关闭后其他电脑立刻连不上。本机文件夹和本工具里的配置都保留，下次点“开启”会把它们自动加回来。",
                "关闭 SMB 共享", "关闭");
            if (!ok) return;

            string msg = "";
            List<string> closed = null;
            try
            {
                msg = await Task.Run(() =>
                {
                    List<string> c;
                    string r = SmbSync.RemoveShares(present, out c);
                    return r + "\u0001" + string.Join("|", c);
                });
            }
            catch (Exception ex)
            {
                msg = "操作出错：" + ex.Message + "\u0001";
            }
            int cut = msg.LastIndexOf('\u0001');
            string text = cut >= 0 ? msg.Substring(0, cut) : msg;
            string listPart = cut >= 0 ? msg.Substring(cut + 1) : "";
            closed = new List<string>(listPart.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));

            if (closed.Count > 0)
            {
                lock (Core.SyncRoot)
                {
                    foreach (string n in closed)
                        if (!Core.Data.Settings.SmbClosed.Exists(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase)))
                            Core.Data.Settings.SmbClosed.Add(n);
                    Core.Save();
                }
            }
            LoadSmbNames(true);
            RefreshStatus();
            await Msg.Info(this, text, "关闭 SMB 共享");
        }

        private async Task RunSmbJob(string title, Func<string> work)
        {
            _btnSync.IsEnabled = false;
            _btnSmbToggle.IsEnabled = false;
            string msg = "";
            try { msg = await Task.Run(work); }
            catch (Exception ex) { msg = "操作出错：" + ex.Message; }
            _btnSync.IsEnabled = true;
            _btnSmbToggle.IsEnabled = true;

            bool bad = msg.Contains("失败") || msg.Contains("取消") || msg.Contains("出错");
            if (!bad)
            {
                lock (Core.SyncRoot)
                {
                    Core.Data.Settings.SmbClosed.Clear();
                    Core.Save();
                }
            }
            LoadSmbNames(true);
            RefreshStatus();
            UpdateAddr();
            await Msg.Info(this, msg, title);
        }

        // 窗口开出来以后才知道屏幕有多大：比设计尺寸还小的屏幕（小笔记本 / 高缩放）就把窗口缩进去
        private void ClampToScreen()
        {
            try
            {
                var scr = Screens.ScreenFromWindow(this) ?? Screens.Primary;
                if (scr == null) return;
                double k = scr.Scaling <= 0 ? 1 : scr.Scaling;
                double maxW = scr.WorkingArea.Width / k - 30;
                double maxH = scr.WorkingArea.Height / k - 30;
                if (maxW > 700 && Width > maxW) Width = maxW;
                if (maxH > 480 && Height > maxH) Height = maxH;
                if (MinWidth > Width) MinWidth = Math.Max(700, Width);
                if (MinHeight > Height) MinHeight = Math.Max(480, Height);
                Position = new PixelPoint(
                    scr.WorkingArea.X + (int)((scr.WorkingArea.Width - Width * k) / 2),
                    scr.WorkingArea.Y + (int)((scr.WorkingArea.Height - Height * k) / 2));
            }
            catch { }
        }

        // ================= 生命周期 =================
        private void OnOpened()
        {
            ClampToScreen();

            AppSettings st;
            lock (Core.SyncRoot) st = Core.Data.Settings;

            _numFtp.Value = Math.Min(65535, Math.Max(1024, st.FtpPort));
            _numHttp.Value = Math.Min(65535, Math.Max(1024, st.HttpPort));
            _chkFtps.IsChecked = st.EnableFtps;
            _chkHttps.IsChecked = st.EnableHttps;
            FillBindCombos();
            _chkAuto.IsChecked = StartupHelper.IsEnabled();

            SetPortTab("ftp");
            ShowPage(0);
            RefreshStatus();
            RefreshShares();
            RefreshUsers();
            UpdateAddr();
            RefreshLog(true);
            _tmr.Start();

            if (st.StartServicesOnLaunch) StartServers();
            else UpdateAddr();
        }

        private void OnClosing()
        {
            _tmr.Stop();
            try { Core.Save(); } catch { }
            Host.Stop();
        }

        // ================= 小工具 =================
        private static void OpenFolder(string path)
        {
            try
            {
                if (Directory.Exists(path)) Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
                else _ = Msg.Info(null, "目录不存在：" + path);
            }
            catch (Exception ex) { _ = Msg.Info(null, "打开失败：" + ex.Message); }
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); }
            catch (Exception ex) { _ = Msg.Info(null, "打开失败：" + ex.Message); }
        }
    }
}
