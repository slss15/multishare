using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MultiShare
{
    public class MainForm : Form
    {
        // ---- 骨架 ----
        private Panel header, nav, content;
        private FlowLayoutPanel navList, pillBar;
        private StatusPill pillFtp, pillWeb;
        private NavButton[] navs;
        private Panel[] pages;

        // ---- 概览 ----
        private StatusCard cardFtp, cardWeb, cardSmb, cardRole;
        private NumericUpDown numFtp, numHttp;
        private ComboBox cmbFtpIp, cmbHttpIp;
        private readonly List<string> _bindIps = new List<string>();
        private FlatButton btnApplyPort, tabFtp, tabWeb;
        private string _portTab = "ftp";
        private InputShell shFtpPort;
        private InputShell shHttpPort;
        private InputShell shFtpIp;
        private InputShell shHttpIp;
        private TextBox txtAddrWeb;
        private TextBox txtAddrFtp;
        private TextBox txtAddrSmb;
        private Label lblPortHint;
        private FlatButton btnFtpToggle, btnWebToggle, btnSmbToggle;
        private FlatButton btnStart, btnStop, btnSync, btnOpenWeb, btnOpenLogs;
        private CheckBox chkAutoStart;

        // ---- 共享 / 账号 ----
        private DataGridView gridShares, gridUsers;

        // ---- 当前共享 ----
        private DataGridView gridLive;
        private StatusPill pillLiveFtp, pillLiveWeb, pillLiveSmb;
        private Label lblLiveCount;
        private List<string> _smbNames;          // 系统里实际存在的共享名；null = 没读到
        private bool _smbLoading;
        private DateTime _smbAt = DateTime.MinValue;

        // ---- 日志 ----
        private TextBox txtLog;

        private Timer tmr;

        public MainForm()
        {
            DpiFit.Begin(this);   // 先定好缩放系数，字体会按它创建
            BuildUi();
            DpiFit.Apply(this, new Size(1040, 690), new Size(960, 560));
            Load += OnLoadUi;
            FormClosing += OnClosing;
        }

        // ================= 骨架 =================
        private void BuildUi()
        {
            Text = "多协议共享工具";
            // 缩放全部自己做（字体 × Ui.K、几何 × Scale），关掉 WinForms 自带的两套缩放
            AutoScaleMode = AutoScaleMode.None;
            Font = Ui.F(9f);
            BackColor = Ui.Bg;
            ClientSize = new Size(1040, 690);
            MinimumSize = new Size(960, 560);
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;

            content = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Bg, Padding = new Padding(20, 18, 20, 18) };
            nav = new Panel { Dock = DockStyle.Left, Width = 198, BackColor = Ui.Card, Padding = new Padding(13, 16, 13, 12) };
            header = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = Ui.Card };
            header.Paint += (s, e) =>
            {
                using (var pen = new Pen(Ui.Border))
                    e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            nav.Paint += (s, e) =>
            {
                using (var pen = new Pen(Ui.Border))
                    e.Graphics.DrawLine(pen, nav.Width - 1, 0, nav.Width - 1, nav.Height);
            };

            BuildHeader();
            BuildNav();
            BuildPages();

            tmr = new Timer { Interval = 2000 };
            tmr.Tick += (s, e) =>
            {
                RefreshStatus();
                if (pages[4].Visible)
                {
                    string t = Logger.ReadTail(200 * 1024);
                    if (txtLog.Text != t)
                    {
                        txtLog.Text = t;
                        txtLog.SelectionStart = txtLog.TextLength;
                        txtLog.ScrollToCaret();
                    }
                }
            };

            Controls.Add(content);
            Controls.Add(nav);
            Controls.Add(header);
        }

        private void BuildHeader()
        {
            var title = new Label
            {
                Text = "多协议共享工具",
                Font = Ui.F(14f, FontStyle.Bold),
                ForeColor = Ui.TextMain,
                AutoSize = true,
                Location = new Point(20, 11),
                BackColor = Color.Transparent
            };
            var sub = new Label
            {
                Text = "Windows 服务端 · SMB / FTP / HTTP + WebDAV",
                Font = Ui.F(8.5f),
                ForeColor = Ui.TextMuted,
                AutoSize = true,
                Location = new Point(22, 38),
                BackColor = Color.Transparent
            };

            pillBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                AutoSize = true,
                Padding = new Padding(0, 18, 20, 0),
                BackColor = Color.Transparent
            };
            pillWeb = new StatusPill { Caption = "网页 已停止" };
            pillFtp = new StatusPill { Caption = "FTP 已停止" };
            pillBar.Controls.Add(pillWeb);
            pillBar.Controls.Add(pillFtp);

            header.Controls.Add(title);
            header.Controls.Add(sub);
            header.Controls.Add(pillBar);

            // 窗口拉窄时标题不会钻到右上角状态胶囊底下
            header.Layout += (s, e) =>
            {
                int limit = header.Width - pillBar.Width - 40;
                if (limit > 80)
                {
                    title.MaximumSize = new Size(limit, 0);
                    sub.MaximumSize = new Size(limit, 0);
                }
            };
        }

        private void BuildNav()
        {
            navList = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = false,
                Height = 5 * 50 + 6,
                BackColor = Color.Transparent,
                Padding = new Padding(0)
            };

            navs = new NavButton[]
            {
                new NavButton { Text = "概览", Glyph = "\uE80F", Width = 172, Margin = new Padding(0, 0, 0, 6) },
                new NavButton { Text = "当前共享", Glyph = "\uE774", Width = 172, Margin = new Padding(0, 0, 0, 6) },
                new NavButton { Text = "共享管理", Glyph = "\uE8B7", Width = 172, Margin = new Padding(0, 0, 0, 6) },
                new NavButton { Text = "账号管理", Glyph = "\uE77B", Width = 172, Margin = new Padding(0, 0, 0, 6) },
                new NavButton { Text = "运行日志", Glyph = "\uE7C3", Width = 172, Margin = new Padding(0, 0, 0, 6) }
            };
            for (int i = 0; i < navs.Length; i++)
            {
                int idx = i;
                navs[i].Click += (s, e) => ShowPage(idx);
                navList.Controls.Add(navs[i]);
            }

            var tip = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 58,
                Text = "配置：data\\config.json\n日志：logs\\app.log",
                Font = Ui.F(8f),
                ForeColor = Ui.TextMuted,
                TextAlign = ContentAlignment.BottomLeft,
                BackColor = Color.Transparent
            };

            nav.Controls.Add(navList);
            nav.Controls.Add(tip);
        }

        private void BuildPages()
        {
            pages = new Panel[5];
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i] = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Bg, Visible = false };
                content.Controls.Add(pages[i]);
            }
            BuildOverview(pages[0]);
            BuildLive(pages[1]);
            BuildShares(pages[2]);
            BuildUsers(pages[3]);
            BuildLogs(pages[4]);

            // 超宽屏（最大化 / 2K / 4K）不让内容无限拉扁：内容最宽 1400，多出来的空间两边留白居中
            foreach (var pg in pages)
            {
                if (pg.Controls.Count != 1) continue;
                Control root = pg.Controls[0];
                pg.Controls.Remove(root);
                var host = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Bg };
                root.Dock = DockStyle.None;
                host.Controls.Add(root);
                host.Layout += (s, e) =>
                {
                    int maxW = Ui.S(1400);
                    int w = Math.Min(host.ClientSize.Width, maxW);
                    int h = host.ClientSize.Height;
                    root.SetBounds((host.ClientSize.Width - w) / 2, 0, w, h);
                };
                pg.Controls.Add(host);
            }
        }

        private void ShowPage(int idx)
        {
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i].Visible = (i == idx);
                navs[i].Selected = (i == idx);
            }
            if (idx == 1) RefreshLive();
            if (idx == 4 && txtLog != null)
            {
                txtLog.Text = Logger.ReadTail(200 * 1024);
                txtLog.SelectionStart = txtLog.TextLength;
                txtLog.ScrollToCaret();
            }
        }

        // ================= 概览页 =================
        private void BuildOverview(Panel p)
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Ui.Bg };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 114));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 128));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));

            // 四张状态卡：FTP / 网页 / SMB 原生共享 / 当前权限，各自带一个独立开关
            var cards = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                BackColor = Ui.Bg,
                Margin = new Padding(0, 0, 0, 14)
            };
            for (int i = 0; i < 4; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            cardFtp = new StatusCard { Text = "FTP 服务", Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 0) };
            cardWeb = new StatusCard { Text = "网页 / WebDAV", Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 0) };
            cardSmb = new StatusCard { Text = "SMB 共享", Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 0) };
            cardRole = new StatusCard { Text = "当前权限", Dock = DockStyle.Fill, Margin = new Padding(0) };
            cards.Controls.Add(cardFtp, 0, 0);
            cards.Controls.Add(cardWeb, 1, 0);
            cards.Controls.Add(cardSmb, 2, 0);
            cards.Controls.Add(cardRole, 3, 0);

            // 每张状态卡右上角一个独立启停按钮：可以只开 FTP、或只开网页
            btnFtpToggle = cardFtp.Action;
            btnFtpToggle.Visible = true;
            btnFtpToggle.Click += (s, e) => ToggleFtp();
            btnWebToggle = cardWeb.Action;
            btnWebToggle.Visible = true;
            btnWebToggle.Click += (s, e) => ToggleWeb();
            // SMB 没有端口可监听，「开」＝把共享发布到系统，「关」＝从系统移除
            btnSmbToggle = cardSmb.Action;
            btnSmbToggle.Visible = true;
            btnSmbToggle.Click += (s, e) => ToggleSmb();

            // 端口卡
            var portCard = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 14) };
            portCard.Controls.Add(new Label
            {
                Text = "端口设置",
                Font = Ui.F(10f, FontStyle.Bold),
                ForeColor = Ui.TextMain,
                AutoSize = true,
                Location = new Point(18, 12),
                BackColor = Color.Transparent
            });
            // 协议选择：手动点一个协议，下面只显示它的端口和监听 IP
            tabFtp = new FlatButton { Text = "FTP", Location = new Point(18, 40), Size = new Size(76, 30) };
            tabWeb = new FlatButton { Text = "网页 / WebDAV", Location = new Point(100, 40), Size = new Size(128, 30) };
            tabFtp.Click += (s, e) => SetPortTab("ftp");
            tabWeb.Click += (s, e) => SetPortTab("web");
            portCard.Controls.Add(tabFtp);
            portCard.Controls.Add(tabWeb);

            portCard.Controls.Add(new Label
            {
                Text = "端口",
                Font = Ui.F(9f),
                ForeColor = Ui.TextMuted,
                AutoSize = true,
                Location = new Point(18, 86),
                BackColor = Color.Transparent
            });
            numFtp = new NumericUpDown
            {
                Minimum = 1024,
                Maximum = 65535,
                Value = 2121,
                Font = Ui.F(9.5f)
            };
            numHttp = new NumericUpDown
            {
                Minimum = 1024,
                Maximum = 65535,
                Value = 8080,
                Font = Ui.F(9.5f)
            };
            shFtpPort = new InputShell(numFtp) { Location = new Point(58, 80), Size = new Size(104, 30) };
            shHttpPort = new InputShell(numHttp) { Location = new Point(58, 80), Size = new Size(104, 30), Visible = false };
            portCard.Controls.Add(new Label
            {
                Text = "监听 IP",
                Font = Ui.F(9f),
                ForeColor = Ui.TextMuted,
                AutoSize = true,
                Location = new Point(178, 86),
                BackColor = Color.Transparent
            });
            cmbFtpIp = NewBindCombo();
            cmbHttpIp = NewBindCombo();
            shFtpIp = new InputShell(cmbFtpIp) { Location = new Point(234, 80), Size = new Size(190, 30) };
            shHttpIp = new InputShell(cmbHttpIp) { Location = new Point(234, 80), Size = new Size(190, 30), Visible = false };
            portCard.Controls.Add(shFtpPort);
            portCard.Controls.Add(shHttpPort);
            portCard.Controls.Add(shFtpIp);
            portCard.Controls.Add(shHttpIp);

            btnApplyPort = new FlatButton { Text = "保存并重启 FTP", Location = new Point(416, 78), Size = new Size(148, 32) };
            btnApplyPort.Click += BtnApplyPort_Click;
            // 说明文字贴在卡片右上角，窗口变窄时自动跟着右侧移动，不会溢出卡片
            lblPortHint = new Label
            {
                Text = "端口都在 1024 以上，不用管理员权限",
                Font = Ui.F(8.5f),
                ForeColor = Ui.TextMuted,
                Size = new Size(230, 20),
                Location = new Point(570, 15),
                TextAlign = ContentAlignment.TopRight,
                BackColor = Color.Transparent
            };
            portCard.Controls.Add(lblPortHint);
            // Layout 在每次布局（含 DPI 缩放、窗口改变）后都触发，比 Resize 更可靠
            portCard.Layout += (s, e) => PlacePortHint();
            portCard.Controls.Add(btnApplyPort);
            SetPortTab("ftp");

            // 访问地址卡
            var addrCard = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 14),
                Padding = new Padding(18, 46, 18, 16)
            };
            addrCard.Controls.Add(new Label
            {
                Text = "本机访问地址",
                Font = Ui.F(10f, FontStyle.Bold),
                ForeColor = Ui.TextMain,
                AutoSize = true,
                Location = new Point(18, 13),
                BackColor = Color.Transparent
            });
            addrCard.Controls.Add(new Label
            {
                Text = "把 IP 换成下面任意一个，发给要访问的设备",
                Font = Ui.F(8.5f),
                ForeColor = Ui.TextMuted,
                AutoSize = true,
                Location = new Point(122, 16),
                BackColor = Color.Transparent
            });
            // 地址按协议分三列，比一整段长文字更好找
            var addrCols = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 2,
                BackColor = Ui.Card,
                Margin = new Padding(0)
            };
            for (int i = 0; i < 3; i++) addrCols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));
            addrCols.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            addrCols.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            txtAddrWeb = NewAddrBox(false);
            txtAddrFtp = NewAddrBox(false);
            txtAddrSmb = NewAddrBox(true);
            AddAddrCol(addrCols, 0, "网页 / WebDAV", "手机、电脑浏览器直接打开", txtAddrWeb, true);
            AddAddrCol(addrCols, 1, "FTP 客户端", "FileZilla / 手机文件管理器", txtAddrFtp, true);
            AddAddrCol(addrCols, 2, "Windows 原生共享", "资源管理器地址栏或映射驱动器", txtAddrSmb, false);
            addrCard.Controls.Add(addrCols);

            // 底部操作条
            var bar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Ui.Bg,
                Margin = new Padding(0),
                Padding = new Padding(0, 4, 0, 0)
            };
            btnStart = new FlatButton { Text = "全部启动", Style = FlatButton.Kind.Primary, Size = new Size(108, 34), Margin = new Padding(0, 0, 8, 0) };
            btnStop = new FlatButton { Text = "全部停止", Size = new Size(100, 34), Margin = new Padding(0, 0, 8, 0) };
            btnSync = new FlatButton { Text = "同步到 SMB 共享", Size = new Size(148, 34), Margin = new Padding(10, 0, 8, 0) };
            btnOpenWeb = new FlatButton { Text = "打开网页", Size = new Size(96, 34), Margin = new Padding(0, 0, 8, 0) };
            btnOpenLogs = new FlatButton { Text = "日志目录", Size = new Size(92, 34), Margin = new Padding(0, 0, 16, 0) };
            chkAutoStart = new CheckBox
            {
                Text = "开机自启动",
                AutoSize = true,
                Font = Ui.F(9f),
                ForeColor = Ui.TextMuted,
                Margin = new Padding(0, 9, 0, 0),
                BackColor = Color.Transparent
            };

            btnStart.Click += (s, e) => { StartServers(); };
            btnStop.Click += (s, e) => { Host.Stop(); RefreshStatus(); UpdateAddr(); };
            btnSync.Click += BtnSync_Click;
            btnOpenWeb.Click += (s, e) => OpenUrl("http://127.0.0.1:" + Core.Data.Settings.HttpPort + "/");
            btnOpenLogs.Click += (s, e) => OpenFolder(AppPaths.LogDir);
            chkAutoStart.CheckedChanged += (s, e) => { StartupHelper.Set(chkAutoStart.Checked); };

            bar.Controls.Add(btnStart);
            bar.Controls.Add(btnStop);
            bar.Controls.Add(btnSync);
            bar.Controls.Add(btnOpenWeb);
            bar.Controls.Add(btnOpenLogs);
            bar.Controls.Add(chkAutoStart);

            root.Controls.Add(cards, 0, 0);
            root.Controls.Add(portCard, 0, 1);
            root.Controls.Add(addrCard, 0, 2);
            root.Controls.Add(bar, 0, 3);
            p.Controls.Add(root);
        }

        private static TextBox NewAddrBox(bool wrap)
        {
            return new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Ui.Card,
                ForeColor = Color.FromArgb(55, 65, 81),
                Font = new Font("Consolas", 9.5f),
                ScrollBars = ScrollBars.Vertical,
                WordWrap = wrap,
                Margin = new Padding(0, 0, 12, 0)
            };
        }

        private static void AddAddrCol(TableLayoutPanel t, int col, string title, string sub, TextBox box, bool gap)
        {
            var head = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, gap ? 12 : 0, 6) };
            head.Controls.Add(new Label
            {
                Text = title,
                Font = Ui.F(9.5f, FontStyle.Bold),
                ForeColor = Ui.TextMain,
                AutoSize = true,
                Location = new Point(0, 0),
                BackColor = Color.Transparent
            });
            head.Controls.Add(new Label
            {
                Text = sub,
                Font = Ui.F(8.5f),
                ForeColor = Ui.TextMuted,
                AutoSize = true,
                Location = new Point(0, 21),
                BackColor = Color.Transparent
            });
            t.Controls.Add(head, col, 0);
            if (!gap) box.Margin = new Padding(0);
            t.Controls.Add(box, col, 1);
        }

        private static ComboBox NewBindCombo()
        {
            return new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                Font = Ui.F(9f)
            };
        }

        /// <summary>把本机可用的 IPv4 地址填进两个下拉框，并选回配置里保存的值</summary>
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
                ftpIp = NetUtil.BindText(Core.Data.Settings.FtpBindIp);
                webIp = NetUtil.BindText(Core.Data.Settings.HttpBindIp);
            }
            // BindText 会把 0.0.0.0 变成“全部网卡”，这里换回原始值
            if (ftpIp == "全部网卡") ftpIp = "0.0.0.0";
            if (webIp == "全部网卡") webIp = "0.0.0.0";

            FillOne(cmbFtpIp, ftpIp);
            FillOne(cmbHttpIp, webIp);
        }

        private void FillOne(ComboBox cmb, string selected)
        {
            cmb.Items.Clear();
            for (int i = 0; i < _bindIps.Count; i++)
            {
                string ip = _bindIps[i];
                string text = i == 0 ? "全部网卡（0.0.0.0）" : (i == 1 ? "仅本机（127.0.0.1）" : ip);
                cmb.Items.Add(text);
            }
            int idx = _bindIps.IndexOf(selected);
            if (idx < 0)
            {
                // 配置里存的 IP 当前不在本机（换过网络），保留一项并标出来，免得静默改成别的地址
                _bindIps.Add(selected);
                cmb.Items.Add(selected + "（当前不可用）");
                idx = _bindIps.Count - 1;
            }
            cmb.SelectedIndex = idx;
        }

        private string ComboIp(ComboBox cmb)
        {
            int i = cmb.SelectedIndex;
            if (i < 0) return "0.0.0.0";
            if (i < _bindIps.Count) return _bindIps[i];
            return "0.0.0.0";
        }

        private void PlacePortHint()
        {
            if (btnApplyPort == null || btnApplyPort.Parent == null) return;
            CardPanel card = btnApplyPort.Parent as CardPanel;
            int w = card != null ? card.Width : btnApplyPort.Parent.Width;

            if (lblPortHint != null && lblPortHint.Parent != null)
                lblPortHint.Left = Math.Max(Ui.S(140), w - lblPortHint.Width - Ui.S(18));

            // 保存按钮贴右；同时保证它不会压到「监听 IP」下拉框（窄窗口 / 高缩放下常见）
            int btnLeft = Math.Max(Ui.S(420), w - btnApplyPort.Width - Ui.S(18));
            if (shFtpIp != null)
            {
                int minLeft = shFtpIp.Right + Ui.S(14);
                if (btnLeft < minLeft)
                {
                    // 空间不够就让下拉框收窄，按钮始终完整可见
                    int avail = Math.Max(Ui.S(120), btnLeft - Ui.S(14) - shFtpIp.Left);
                    shFtpIp.Width = avail;
                    shHttpIp.Width = avail;
                    btnLeft = Math.Max(shFtpIp.Right + Ui.S(14), w - btnApplyPort.Width - Ui.S(18));
                }
            }
            btnApplyPort.Left = btnLeft;
        }

        // ================= 当前共享（本机现在真实对外开着什么） =================
        private void BuildLive(Panel p)
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Ui.Bg };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            root.Controls.Add(NewPageHead("当前共享", "本机此刻真实对外开着什么：SMB 读的是系统里实际存在的共享，FTP / 网页看的是服务有没有在跑"), 0, 0);

            // 顶部一条状态带
            var stateCard = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 14), Padding = new Padding(14, 0, 14, 0) };
            var st = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Ui.Card };
            st.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            st.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 186));
            st.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Ui.Card,
                Padding = new Padding(0, 14, 0, 0),
                Margin = new Padding(0)
            };
            pillLiveFtp = new StatusPill { Width = 150, Margin = new Padding(0, 0, 6, 0) };
            pillLiveWeb = new StatusPill { Width = 150, Margin = new Padding(0, 0, 6, 0) };
            pillLiveSmb = new StatusPill { Width = 150, Margin = new Padding(0, 0, 0, 0) };
            flow.Controls.Add(pillLiveFtp);
            flow.Controls.Add(pillLiveWeb);
            flow.Controls.Add(pillLiveSmb);
            lblLiveCount = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                Font = Ui.F(9f),
                ForeColor = Color.FromArgb(75, 85, 99),
                BackColor = Ui.Card,
                Text = ""
            };
            st.Controls.Add(flow, 0, 0);
            st.Controls.Add(lblLiveCount, 1, 0);
            stateCard.Controls.Add(st);

            var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1), Margin = new Padding(0, 0, 0, 14) };
            gridLive = NewGrid();
            gridLive.Columns.Add(Col("共享名", 18, 96));
            gridLive.Columns.Add(Col("协议", 20, 146));
            gridLive.Columns.Add(Col("SMB", 11, 74));
            gridLive.Columns.Add(Col("FTP", 11, 74));
            gridLive.Columns.Add(Col("网页", 11, 74));
            gridLive.Columns.Add(Col("对外地址", 40, 200));
            gridLive.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) OpenLiveAddr(); };
            card.Controls.Add(gridLive);

            var bar = NewBar();
            var b1 = new FlatButton { Text = "立即刷新", Size = new Size(104, 34), Margin = new Padding(0, 0, 8, 0) };
            var b2 = new FlatButton { Text = "复制所选地址", Size = new Size(128, 34), Margin = new Padding(0, 0, 8, 0) };
            var b3 = new FlatButton { Text = "打开所选地址", Size = new Size(128, 34), Margin = new Padding(0, 0, 8, 0) };
            var b4 = new FlatButton { Text = "去共享管理", Size = new Size(112, 34), Margin = new Padding(10, 0, 0, 0) };

            b1.Click += (s, e) => { _smbAt = DateTime.MinValue; RefreshLive(); };
            b2.Click += (s, e) => CopyLiveAddr();
            b3.Click += (s, e) => OpenLiveAddr();
            b4.Click += (s, e) => ShowPage(2);

            bar.Controls.Add(b1);
            bar.Controls.Add(b2);
            bar.Controls.Add(b3);
            bar.Controls.Add(b4);

            root.Controls.Add(stateCard, 0, 1);
            root.Controls.Add(card, 0, 2);
            root.Controls.Add(bar, 0, 3);
            p.Controls.Add(root);
        }

        private void RefreshLive()
        {
            if (gridLive == null) return;

            LoadSmbNames(false);

            List<Share> shares;
            AppSettings st;
            lock (Core.SyncRoot)
            {
                shares = Core.GetShares();
                st = Core.Data.Settings;
            }
            bool ftp = Host.Ftp.Running, web = Host.Web.Running;
            string ftpIp = PickIp(st.FtpBindIp), webIp = PickIp(st.HttpBindIp);
            string smbIp = PickIp("0.0.0.0");

            int enabled = 0, live = 0, smbLiveCount = 0;
            gridLive.Rows.Clear();
            foreach (var s in shares)
            {
                if (s.Enabled) enabled++;
                bool smbOn = (s.Protos & Proto.SMB) != 0;
                bool ftpOn = (s.Protos & Proto.FTP) != 0;
                bool webOn = (s.Protos & Proto.WEB) != 0;
                bool hasFolder = Directory.Exists(s.Path);

                bool smbLive = smbOn && _smbNames != null && HasName(_smbNames, s.Name);
                if (s.Enabled && smbLive) smbLiveCount++;

                string smbCell, ftpCell, webCell;
                Color smbColor, ftpColor, webColor;
                if (!s.Enabled)
                {
                    smbCell = ftpCell = webCell = "已关闭";
                    smbColor = ftpColor = webColor = Ui.TextMuted;
                }
                else
                {
                    if (!smbOn) { smbCell = "-"; smbColor = Ui.TextMuted; }
                    else if (_smbNames == null) { smbCell = "读取中"; smbColor = Ui.TextMuted; }
                    else if (smbLive) { smbCell = "已开启"; smbColor = Ui.Green; }
                    else { smbCell = "未开启"; smbColor = Ui.Red; }

                    if (!ftpOn) { ftpCell = "-"; ftpColor = Ui.TextMuted; }
                    else if (ftp) { ftpCell = "可用"; ftpColor = Ui.Green; }
                    else { ftpCell = "未启动"; ftpColor = Ui.Red; }

                    if (!webOn) { webCell = "-"; webColor = Ui.TextMuted; }
                    else if (web) { webCell = "可用"; webColor = Ui.Green; }
                    else { webCell = "未启动"; webColor = Ui.Red; }
                }

                bool ok = s.Enabled && hasFolder &&
                          (!smbOn || smbLive) && (!ftpOn || ftp) && (!webOn || web);

                string addr = "-";
                if (s.Enabled && hasFolder)
                {
                    if (smbLive) addr = "\\\\" + smbIp + "\\" + s.Name;
                    else if (ftpOn && ftp) addr = "ftp://" + ftpIp + ":" + st.FtpPort + "/" + s.Name;
                    else if (webOn && web) addr = "http://" + webIp + ":" + st.HttpPort + "/" + s.Name;
                    if (ok && addr != "-") live++;
                }
                else if (s.Enabled && !hasFolder) addr = "文件夹不存在";

                int r = gridLive.Rows.Add(s.Name, Core.ProtoText(s.Protos), smbCell, ftpCell, webCell, addr);
                var row = gridLive.Rows[r];
                row.Cells[2].Style.ForeColor = smbColor;
                row.Cells[3].Style.ForeColor = ftpColor;
                row.Cells[4].Style.ForeColor = webColor;
                row.Cells[5].Style.ForeColor = addr == "-" || addr == "文件夹不存在" ? Ui.TextMuted : Ui.TextMain;
                row.Cells[5].ToolTipText = addr;
                if (!s.Enabled) row.Cells[0].Style.ForeColor = Ui.TextMuted;
            }

            lblLiveCount.Text = "共 " + shares.Count + " 个 · 启用 " + enabled + " · 可连 " + live;
            gridLive.ClearSelection();
            gridLive.CurrentCell = null;

            pillLiveFtp.Ok = ftp;
            pillLiveFtp.Caption = ftp ? "FTP 运行中 · " + st.FtpPort : "FTP 已停止";
            pillLiveWeb.Ok = web;
            pillLiveWeb.Caption = web ? "网页 运行中 · " + st.HttpPort : "网页 已停止";
            // 这里只数本工具管理、且已经在系统里开启的共享；系统自带的 ADMIN$、C$、IPC$ 等不算
            pillLiveSmb.Ok = smbLiveCount > 0;
            pillLiveSmb.Caption = _smbNames == null
                ? (_smbLoading ? "SMB 读取中…" : "SMB 读取失败")
                : (smbLiveCount == 0 ? "SMB 已关闭" : "SMB 已开启 " + smbLiveCount + " 个");
        }

        private static bool HasName(List<string> names, string n)
        {
            foreach (var x in names)
                if (string.Equals(x, n, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>绑定 0.0.0.0 时拿第一个局域网 IP 当展示地址</summary>
        private static string PickIp(string bind)
        {
            string s = (bind ?? "").Trim();
            if (s.Length > 0 && s != "0.0.0.0" && s != "*" && s != "+") return s;
            var ips = NetUtil.GetLocalIps();
            return ips.Count > 0 ? ips[0] : "127.0.0.1";
        }

        /// <summary>「对外地址」是第 6 列（0 起算的 5）：0 共享名 / 1 协议 / 2 SMB / 3 FTP / 4 网页 / 5 对外地址</summary>
        private const int LiveAddrCol = 5;

        private string SelectedLiveAddr()
        {
            if (gridLive == null || gridLive.SelectedRows.Count == 0) return null;
            string a = gridLive.SelectedRows[0].Cells[LiveAddrCol].Value as string;
            if (string.IsNullOrEmpty(a)) return null;
            a = a.Trim();
            // 只接受真正的地址，避免把「可用 / 未启动 / -」这种状态文字当成程序去启动
            if (a.StartsWith("http://") || a.StartsWith("ftp://") || a.StartsWith("\\\\")) return a;
            return null;
        }

        private void CopyLiveAddr()
        {
            string a = SelectedLiveAddr();
            if (a == null) { MessageBox.Show(this, "先选一行有对外地址的共享。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            try { Clipboard.SetText(a); Logger.Log("INFO", "复制共享地址: " + a); }
            catch (Exception ex) { MessageBox.Show(this, "复制失败：" + ex.Message); }
        }

        private void OpenLiveAddr()
        {
            string a = SelectedLiveAddr();
            if (a == null) { MessageBox.Show(this, "这一行现在没有可用的对外地址（共享关闭、协议没开或服务没启动）。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            OpenUrl(a);
        }

        /// <summary>异步读系统 SMB 共享名（Get-SmbShare 普通权限也能读，约 0.3~1.5 秒，所以放后台）</summary>
        private void LoadSmbNames(bool force)
        {
            if (_smbLoading) return;
            if (!force && _smbNames != null && (DateTime.Now - _smbAt).TotalSeconds < 15) return;
            _smbLoading = true;
            Task.Run(() => ReadSystemSmbShares()).ContinueWith(t =>
            {
                _smbLoading = false;
                _smbNames = t.Result;
                _smbAt = DateTime.Now;
                try
                {
                    if (!IsDisposed && IsHandleCreated)
                        BeginInvoke(new Action(RefreshLive));
                }
                catch { }
            });
        }

        private static List<string> ReadSystemSmbShares()
        {
            try
            {
                var psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -NonInteractive -Command \"[Console]::OutputEncoding=[System.Text.Encoding]::UTF8; Get-SmbShare -ErrorAction Stop | Select-Object -ExpandProperty Name\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8
                };
                using (var pr = Process.Start(psi))
                {
                    string outp = pr.StandardOutput.ReadToEnd();
                    pr.WaitForExit(8000);
                    if (pr.ExitCode != 0) return null;
                    var list = new List<string>();
                    foreach (var line in outp.Replace("\r", "").Split('\n'))
                    {
                        string v = line.Trim();
                        if (v.Length > 0) list.Add(v);
                    }
                    return list;
                }
            }
            catch { return null; }
        }

        /// <summary>配置里「已启用 + 勾了 SMB」的共享名，就是本工具应该发布到系统的那些</summary>
        private static List<string> ConfigSmbShares()
        {
            var list = new List<string>();
            lock (Core.SyncRoot)
            {
                foreach (var s in Core.Data.Shares)
                    if (s.Enabled && (s.Protos & Proto.SMB) != 0) list.Add(s.Name);
            }
            return list;
        }

        /// <summary>
        /// SMB 卡上的开关。SMB 没有服务可停，「关闭」= 把系统里的共享移除并记住名单，
        /// 「开启」= 把配置里勾了 SMB 的共享和上次关闭时记住的共享一起重新发布回系统。
        /// </summary>
        private void ToggleSmb()
        {
            if (_smbNames == null)
            {
                MessageBox.Show(this, "还没读到系统里的共享状态，请稍等几秒再点。",
                    "SMB 共享", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            List<string> want = ConfigSmbShares();
            int have = 0;
            foreach (string n in want) if (HasName(_smbNames, n)) have++;

            if (have > 0)
            {
                // 关闭：只动系统里确实存在的这些共享，关掉哪些就记住哪些
                var names = new List<string>();
                foreach (string n in want) if (HasName(_smbNames, n)) names.Add(n);
                var r = MessageBox.Show(this,
                    "要关闭这 " + names.Count + " 个 SMB 共享吗？\n\n" + string.Join("、", names) +
                    "\n\n关闭后其他电脑立刻连不上。本机文件夹和本工具里的配置都保留，\n下次点“开启”会把它们自动加回来。",
                    "关闭 SMB 共享", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning);
                if (r != DialogResult.OK) return;

                List<string> closed;
                string msg = SmbSync.RemoveShares(names, out closed);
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
                MessageBox.Show(this, msg, "关闭 SMB 共享", MessageBoxButtons.OK,
                    msg.Contains("失败") ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                return;
            }

            // 开启：配置里勾了 SMB 的共享 + 上次关闭时记住的共享（配置里已经删掉的不恢复）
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
                MessageBox.Show(this, "还没有共享勾选 SMB。\n\n先到【共享管理】编辑一个共享，勾上“SMB（Windows 原生共享）”，再回来点这个开关。",
                    "还没有可开启的 SMB 共享", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            RunSmbJob("开启 SMB 共享", () => SmbSync.Sync(targets));
        }

        /// <summary>后台执行一次 SMB 发布，完成后刷新状态；全部成功时清掉「上次关闭的名单」</summary>
        private void RunSmbJob(string title, Func<string> work)
        {
            btnSync.Enabled = false;
            if (btnSmbToggle != null) btnSmbToggle.Enabled = false;
            Cursor = Cursors.WaitCursor;
            Task.Run(work).ContinueWith(t =>
            {
                if (IsDisposed) return;
                Invoke(new Action(() =>
                {
                    btnSync.Enabled = true;
                    Cursor = Cursors.Default;
                    string msg = t.IsFaulted
                        ? "操作出错：" + (t.Exception != null ? t.Exception.GetBaseException().Message : "未知错误")
                        : t.Result;
                    bool bad = t.IsFaulted || msg.Contains("失败") || msg.Contains("取消") || msg.Contains("出错");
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
                    MessageBox.Show(this, msg, title, MessageBoxButtons.OK, bad ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                }));
            });
        }

        // ================= 共享页 =================
        private void BuildShares(Panel p)
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Ui.Bg };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            root.Controls.Add(NewPageHead("共享管理", "把本机文件夹挂成共享，SMB、FTP、网页三种方式同时对外开放"), 0, 0);

            var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1), Margin = new Padding(0, 0, 0, 14) };
            gridShares = NewGrid();
            gridShares.Columns.Add(Col("共享名", 18, 100));
            gridShares.Columns.Add(Col("文件夹路径", 38, 170));
            gridShares.Columns.Add(Col("说明", 10, 76));
            gridShares.Columns.Add(Col("已开放协议", 24, 150));
            gridShares.Columns.Add(Col("状态", 10, 62));
            gridShares.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) EditShare(); };
            card.Controls.Add(gridShares);

            var bar = NewBar();
            var b1 = new FlatButton { Text = "添加共享", Style = FlatButton.Kind.Primary, Size = new Size(108, 34), Margin = new Padding(0, 0, 8, 0) };
            var b2 = new FlatButton { Text = "编辑", Size = new Size(84, 34), Margin = new Padding(0, 0, 8, 0) };
            var b3 = new FlatButton { Text = "删除", Style = FlatButton.Kind.Danger, Size = new Size(84, 34), Margin = new Padding(0, 0, 8, 0) };
            var b4 = new FlatButton { Text = "打开文件夹", Size = new Size(108, 34), Margin = new Padding(0, 0, 8, 0) };
            var b5 = new FlatButton { Text = "同步到 SMB 共享", Size = new Size(148, 34), Margin = new Padding(10, 0, 0, 0) };

            b1.Click += (s, e) => AddShare();
            b2.Click += (s, e) => EditShare();
            b3.Click += (s, e) => DeleteShare();
            b4.Click += (s, e) => { var sh = SelectedShare(); if (sh != null) OpenFolder(sh.Path); };
            b5.Click += BtnSync_Click;

            bar.Controls.Add(b1);
            bar.Controls.Add(b2);
            bar.Controls.Add(b3);
            bar.Controls.Add(b4);
            bar.Controls.Add(b5);

            root.Controls.Add(card, 0, 1);
            root.Controls.Add(bar, 0, 2);
            p.Controls.Add(root);
        }

        // ================= 账号页 =================
        private void BuildUsers(Panel p)
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Ui.Bg };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            root.Controls.Add(NewPageHead("账号管理", "每个账号可以针对不同共享，单独设置只读或读写"), 0, 0);

            var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(1), Margin = new Padding(0, 0, 0, 14) };
            gridUsers = NewGrid();
            gridUsers.Columns.Add(Col("用户名", 14, 90));
            gridUsers.Columns.Add(Col("显示名", 14, 88));
            gridUsers.Columns.Add(Col("角色", 10, 84));
            gridUsers.Columns.Add(Col("状态", 8, 64));
            gridUsers.Columns.Add(Col("各共享权限", 54, 200));
            gridUsers.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0) EditUser(); };
            card.Controls.Add(gridUsers);

            var bar = NewBar();
            var b1 = new FlatButton { Text = "添加账号", Style = FlatButton.Kind.Primary, Size = new Size(108, 34), Margin = new Padding(0, 0, 8, 0) };
            var b2 = new FlatButton { Text = "编辑", Size = new Size(84, 34), Margin = new Padding(0, 0, 8, 0) };
            var b3 = new FlatButton { Text = "删除", Style = FlatButton.Kind.Danger, Size = new Size(84, 34), Margin = new Padding(0, 0, 8, 0) };
            var b4 = new FlatButton { Text = "修改密码 / 权限", Size = new Size(140, 34), Margin = new Padding(10, 0, 0, 0) };

            b1.Click += (s, e) => AddUser();
            b2.Click += (s, e) => EditUser();
            b3.Click += (s, e) => DeleteUser();
            b4.Click += (s, e) => ChangeAdminPassword();

            bar.Controls.Add(b1);
            bar.Controls.Add(b2);
            bar.Controls.Add(b3);
            bar.Controls.Add(b4);

            root.Controls.Add(card, 0, 1);
            root.Controls.Add(bar, 0, 2);
            p.Controls.Add(root);
        }

        // ================= 日志页 =================
        private void BuildLogs(Panel p)
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Ui.Bg };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            root.Controls.Add(NewPageHead("运行日志", "记录登录、上传、删除等操作，出问题时先看这里"), 0, 0);

            var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(14, 14, 14, 14), Margin = new Padding(0, 0, 0, 14) };
            txtLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = false,
                BackColor = Ui.Card,
                ForeColor = Color.FromArgb(55, 65, 81),
                Font = new Font("Consolas", 9f)
            };
            card.Controls.Add(txtLog);

            var bar = NewBar();
            var b1 = new FlatButton { Text = "立即刷新", Size = new Size(100, 34), Margin = new Padding(0, 0, 8, 0) };
            var b2 = new FlatButton { Text = "清空日志", Size = new Size(100, 34), Margin = new Padding(0, 0, 8, 0) };
            var b3 = new FlatButton { Text = "打开日志文件", Size = new Size(120, 34), Margin = new Padding(0, 0, 0, 0) };

            b1.Click += (s, e) =>
            {
                txtLog.Text = Logger.ReadTail(200 * 1024);
                txtLog.SelectionStart = txtLog.TextLength;
                txtLog.ScrollToCaret();
            };
            b2.Click += (s, e) =>
            {
                if (MessageBox.Show(this, "确定清空日志？", "确认", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
                {
                    Logger.Clear();
                    txtLog.Text = "";
                }
            };
            b3.Click += (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo { FileName = AppPaths.LogPath, UseShellExecute = true }); }
                catch { }
            };

            bar.Controls.Add(b1);
            bar.Controls.Add(b2);
            bar.Controls.Add(b3);

            root.Controls.Add(card, 0, 1);
            root.Controls.Add(bar, 0, 2);
            p.Controls.Add(root);
        }

        // ================= 通用控件工厂 =================
        private static FlowLayoutPanel NewBar()
        {
            return new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Ui.Bg,
                Margin = new Padding(0),
                Padding = new Padding(0, 4, 0, 0)
            };
        }

        private static DataGridViewTextBoxColumn Col(string header, int weight, int minWidth = 0)
        {
            return new DataGridViewTextBoxColumn
            {
                HeaderText = header,
                FillWeight = weight,
                MinimumWidth = minWidth,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                ReadOnly = true
            };
        }

        private static Panel NewPageHead(string title, string note)
        {
            var head = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Bg, Margin = new Padding(0, 0, 0, 10) };
            var t = new Label
            {
                Text = title,
                AutoSize = true,
                Location = new Point(2, 0),
                Font = Ui.F(15f, FontStyle.Bold),
                ForeColor = Ui.TextMain,
                BackColor = Ui.Bg
            };
            head.Controls.Add(t);
            var n = new Label
            {
                Text = note,
                AutoSize = true,
                Location = new Point(4 + TextRenderer.MeasureText(title, t.Font).Width, 13),
                Font = Ui.F(9f),
                ForeColor = Ui.TextMuted,
                BackColor = Ui.Bg
            };
            head.Controls.Add(n);
            return head;
        }

        private static DataGridView NewGrid()
        {
            var g = Ui.CreateGrid();
            g.ReadOnly = true;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            return g;
        }

        // ================= 生命周期 =================
        private void OnLoadUi(object sender, EventArgs e)
        {
            AppSettings st;
            lock (Core.SyncRoot) st = Core.Data.Settings;

            numFtp.Value = Math.Min(65535, Math.Max(1024, st.FtpPort));
            numHttp.Value = Math.Min(65535, Math.Max(1024, st.HttpPort));
            FillBindCombos();
            chkAutoStart.Checked = StartupHelper.IsEnabled();

            ShowPage(0);
            RefreshStatus();
            RefreshShares();
            RefreshUsers();
            UpdateAddr();
            PlacePortHint();
            txtLog.Text = Logger.ReadTail(200 * 1024);

            tmr.Start();

            if (st.StartServicesOnLaunch) StartServers();
        }

        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            tmr.Stop();
            try { Core.Save(); } catch { }
            Host.Stop();
        }

        /// <summary>把界面上填的端口/监听 IP 写回配置（启动服务前先调一次，免得界面显示与实际监听不一致）</summary>
        private void CommitPorts(bool ftp, bool web)
        {
            lock (Core.SyncRoot)
            {
                if (ftp)
                {
                    Core.Data.Settings.FtpPort = (int)numFtp.Value;
                    Core.Data.Settings.FtpBindIp = ComboIp(cmbFtpIp);
                }
                if (web)
                {
                    Core.Data.Settings.HttpPort = (int)numHttp.Value;
                    Core.Data.Settings.HttpBindIp = ComboIp(cmbHttpIp);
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
                MessageBox.Show(this, err + "\n\n常见原因：端口已被其它程序占用（可换个端口），监听 IP 不在本机，或防火墙拦截（首次运行要点“允许访问”）。",
                    "服务启动失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                    MessageBox.Show(this, err + "\n\n常见原因：端口已被其它程序占用（可换个端口），监听 IP 不在本机，或防火墙拦截（首次运行要点“允许访问”）。",
                        "FTP 启动失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                    MessageBox.Show(this, err + "\n\n常见原因：端口已被其它程序占用（可换个端口），监听 IP 不在本机，或防火墙拦截（首次运行要点“允许访问”）。",
                        "网页服务启动失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            RefreshStatus();
            UpdateAddr();
        }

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

            cardFtp.Ok = ftp;
            cardFtp.Value = ftp ? "运行中" : "已停止";
            cardFtp.Sub = ftpBind + " : " + ftpPort;

            cardWeb.Ok = web;
            cardWeb.Value = web ? "运行中" : "已停止";
            cardWeb.Sub = webBind + " : " + webPort;

            // SMB：没有端口可监听，状态 = 配置里勾了 SMB 的共享，有几个真的出现在系统共享列表里
            LoadSmbNames(false);                 // 15 秒内复用上次结果，不会反复拉 PowerShell
            List<string> smbWant = ConfigSmbShares();
            int smbHave = 0;
            foreach (string n in smbWant) if (_smbNames != null && HasName(_smbNames, n)) smbHave++;
            bool smbAll = smbWant.Count > 0 && smbHave == smbWant.Count;
            if (smbWant.Count == 0)
            {
                cardSmb.Ok = false;
                cardSmb.Value = "未配置";
                cardSmb.Sub = "还没有共享勾选 SMB";
                if (btnSmbToggle != null) btnSmbToggle.Visible = false;
            }
            else if (_smbNames == null)
            {
                cardSmb.Ok = false;
                cardSmb.Value = _smbLoading ? "读取中" : "读取失败";
                cardSmb.Sub = smbWant.Count + " 个共享等着开启";
                if (btnSmbToggle != null)
                {
                    btnSmbToggle.Visible = true;
                    btnSmbToggle.Text = "开启";
                    btnSmbToggle.Style = FlatButton.Kind.Primary;
                    btnSmbToggle.Enabled = !_smbLoading;
                }
            }
            else
            {
                cardSmb.Ok = smbAll;
                cardSmb.Value = smbAll ? "已开启" : (smbHave == 0 ? "已关闭" : "部分开启");
                cardSmb.Sub = smbAll ? "\\\\本机IP\\共享名 可直接访问"
                    : (smbHave == 0 ? "其他电脑现在看不到这些共享"
                        : "已开启 " + smbHave + "/" + smbWant.Count + "，还差 " + (smbWant.Count - smbHave) + " 个");
                if (btnSmbToggle != null)
                {
                    btnSmbToggle.Visible = true;
                    btnSmbToggle.Text = smbAll ? "关闭" : "开启";
                    btnSmbToggle.Style = smbAll ? FlatButton.Kind.Danger : FlatButton.Kind.Primary;
                    btnSmbToggle.Enabled = true;
                }
            }

            cardRole.Ok = admin;
            cardRole.Value = admin ? "管理员" : "普通用户";
            cardRole.Sub = admin ? "可直接创建系统账户与共享" : "开启/关闭 SMB 时会弹 UAC 授权";

            pillFtp.Ok = ftp;
            pillFtp.Caption = "FTP " + (ftp ? "运行中 · " + ftpPort : "已停止");
            pillWeb.Ok = web;
            pillWeb.Caption = "网页 " + (web ? "运行中 · " + webPort : "已停止");

            // 卡片上的按钮跟着状态变成「启动」或「停止」
            if (btnFtpToggle != null)
            {
                btnFtpToggle.Text = ftp ? "停止" : "启动";
                btnFtpToggle.Style = ftp ? FlatButton.Kind.Normal : FlatButton.Kind.Primary;
                btnFtpToggle.Enabled = true;
            }
            if (btnWebToggle != null)
            {
                btnWebToggle.Text = web ? "停止" : "启动";
                btnWebToggle.Style = web ? FlatButton.Kind.Normal : FlatButton.Kind.Primary;
                btnWebToggle.Enabled = true;
            }
        }

        private void UpdateAddr()
        {
            var all = NetUtil.GetLocalIps();
            string ftpBind = "0.0.0.0", webBind = "0.0.0.0";
            int ftpPort = 2121, webPort = 8080;
            lock (Core.SyncRoot)
            {
                ftpBind = Core.Data.Settings.FtpBindIp ?? "0.0.0.0";
                webBind = Core.Data.Settings.HttpBindIp ?? "0.0.0.0";
                ftpPort = Core.Data.Settings.FtpPort;
                webPort = Core.Data.Settings.HttpPort;
            }
            List<string> webIps = BindIpList(webBind, all);
            List<string> ftpIps = BindIpList(ftpBind, all);

            var sw = new System.Text.StringBuilder();
            if (webIps.Count == 0) sw.AppendLine("未检测到局域网 IP");
            foreach (var ip in webIps) sw.AppendLine("http://" + ip + ":" + webPort + "/");
            if (webIps.Count > 0) { sw.AppendLine(); sw.AppendLine("映射网络驱动器也填这个地址" + BindNote(webBind) + "。"); }
            txtAddrWeb.Text = sw.ToString();

            var sf = new System.Text.StringBuilder();
            if (ftpIps.Count == 0) sf.AppendLine("未检测到局域网 IP");
            foreach (var ip in ftpIps) sf.AppendLine("ftp://" + ip + ":" + ftpPort);
            if (ftpIps.Count > 0) { sf.AppendLine(); sf.AppendLine("用户名密码用这里建的账号" + BindNote(ftpBind) + "。"); }
            txtAddrFtp.Text = sf.ToString();

            var ss = new System.Text.StringBuilder();
            var smbIps = all.Count == 0 ? new List<string> { "127.0.0.1" } : all;
            foreach (var ip in smbIps) ss.AppendLine("\\\\" + ip + "\\共享名");
            ss.AppendLine();
            List<string> smbWant2 = ConfigSmbShares();
            int smbHave2 = 0;
            foreach (string n in smbWant2) if (_smbNames != null && HasName(_smbNames, n)) smbHave2++;
            if (smbWant2.Count == 0) ss.AppendLine("还没有共享勾选 SMB。先到「共享管理」里编辑共享并勾上 SMB，再回概览页点「开启」。");
            else if (smbHave2 == 0) ss.AppendLine("SMB 当前是关闭状态。回到概览页点 SMB 卡上的「开启」，这些共享就会出现在网络里。");
            else if (smbHave2 < smbWant2.Count) ss.AppendLine("还有 " + (smbWant2.Count - smbHave2) + " 个共享没开启。点底部的「同步到 SMB 共享」补齐。");
            else ss.AppendLine("SMB 已开启，其他电脑在地址栏输入 \\\\本机IP\\共享名 即可访问。");
            txtAddrSmb.Text = ss.ToString();
        }

        /// <summary>某个协议实际对外可用的 IP 列表：绑全部网卡就是全部本机 IP，绑具体 IP 就只有那一个</summary>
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

        /// <summary>切换端口设置里正在编辑的协议：只显示这个协议的端口与监听 IP</summary>
        private void SetPortTab(string tab)
        {
            _portTab = (tab == "web") ? "web" : "ftp";
            bool ftp = _portTab == "ftp";
            if (shFtpPort != null)
            {
                shFtpPort.Visible = ftp;
                shFtpIp.Visible = ftp;
                shHttpPort.Visible = !ftp;
                shHttpIp.Visible = !ftp;
            }
            if (tabFtp != null)
            {
                tabFtp.Style = ftp ? FlatButton.Kind.Primary : FlatButton.Kind.Normal;
                tabWeb.Style = ftp ? FlatButton.Kind.Normal : FlatButton.Kind.Primary;
            }
            if (btnApplyPort != null) btnApplyPort.Text = ftp ? "保存并重启 FTP" : "保存并重启网页";
        }

        private void BtnApplyPort_Click(object sender, EventArgs e)
        {
            bool isFtp = _portTab == "ftp";
            string bindIp = isFtp ? ComboIp(cmbFtpIp) : ComboIp(cmbHttpIp);
            int port = isFtp ? (int)numFtp.Value : (int)numHttp.Value;

            // 另一个协议此刻若正监听同一个 IP + 端口，会撞车（不同 IP 允许同端口）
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
                MessageBox.Show(this, (isFtp ? "网页" : "FTP") + " 正在 " + NetUtil.BindText(otherIp) + ":" + otherPort + " 上监听，\n同一个 IP 和端口不能同时被两种协议占用。\n换个端口，或者给两种协议选不同的监听 IP。",
                    "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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

            // 只重启当前这个协议，另一个不动
            if (isFtp && Host.Ftp.Running)
            {
                Host.StopFtp();
                string err = Host.StartFtp(bindIp, port);
                if (err != null) MessageBox.Show(this, err, "FTP 重启失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else if (!isFtp && Host.Web.Running)
            {
                Host.StopWeb();
                string err = Host.StartWeb(bindIp, port);
                if (err != null) MessageBox.Show(this, err, "网页重启失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            Logger.Log("INFO", (isFtp ? "FTP" : "网页") + " 端口/监听地址改为 " + NetUtil.BindText(bindIp) + ":" + port);
            PlacePortHint();
            RefreshStatus();
            UpdateAddr();
            if (pages[1].Visible) RefreshLive();
        }

        private void BtnSync_Click(object sender, EventArgs e)
        {
            RunSmbJob("SMB 同步结果", () => SmbSync.Sync());
        }

        // ================= 共享管理 =================
        private void RefreshShares()
        {
            string keep = SelectedShareName();
            gridShares.Rows.Clear();
            foreach (var sh in Core.GetShares())
            {
                int i = gridShares.Rows.Add(sh.Name, sh.Path, sh.Comment, Core.ProtoText(sh.Protos), sh.Enabled ? "启用" : "已停用");
                DataGridViewRow row = gridShares.Rows[i];
                row.Cells[1].ToolTipText = sh.Path;
                row.Cells[4].Style.ForeColor = sh.Enabled ? Ui.Green : Ui.TextMuted;
                if (!sh.Enabled) row.Cells[0].Style.ForeColor = Ui.TextMuted;
                if (keep != null && string.Equals(keep, sh.Name, StringComparison.OrdinalIgnoreCase))
                {
                    row.Selected = true;
                    gridShares.CurrentCell = row.Cells[0];
                }
            }
            if (keep == null)
            {
                gridShares.ClearSelection();
                gridShares.CurrentCell = null;
            }
        }

        private string SelectedShareName()
        {
            if (gridShares.SelectedRows.Count == 0) return null;
            return gridShares.SelectedRows[0].Cells[0].Value as string;
        }

        private Share SelectedShare()
        {
            string n = SelectedShareName();
            if (n == null) return null;
            foreach (var s in Core.GetShares())
                if (string.Equals(s.Name, n, StringComparison.OrdinalIgnoreCase)) return s;
            return null;
        }

        private void AddShare()
        {
            using (var f = new ShareEditForm(null))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                lock (Core.SyncRoot) Core.Data.Shares.Add(f.Result);
                Core.Save();
                Logger.Log("INFO", "新增共享: " + f.Result.Name + " -> " + f.Result.Path);
                RefreshShares();
                RefreshUsers();
            }
        }

        private void EditShare()
        {
            var sh = SelectedShare();
            if (sh == null)
            {
                MessageBox.Show(this, "请先在列表里选中一个共享。", "提示");
                return;
            }
            string oldName = sh.Name;
            using (var f = new ShareEditForm(sh))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                lock (Core.SyncRoot)
                {
                    var target = Core.FindShareNoLock(oldName);
                    if (target == null) return;
                    target.Name = f.Result.Name;
                    target.Path = f.Result.Path;
                    target.Comment = f.Result.Comment;
                    target.Protos = f.Result.Protos;
                    target.Enabled = f.Result.Enabled;

                    if (!string.Equals(oldName, f.Result.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var u in Core.Data.Users)
                            foreach (var pe in u.Perms)
                                if (string.Equals(pe.Share, oldName, StringComparison.OrdinalIgnoreCase)) pe.Share = f.Result.Name;
                    }
                }
                Core.Save();
                Logger.Log("INFO", "修改共享: " + oldName + " -> " + f.Result.Name);
                RefreshShares();
                RefreshUsers();
            }
        }

        private void DeleteShare()
        {
            var sh = SelectedShare();
            if (sh == null)
            {
                MessageBox.Show(this, "请先在列表里选中一个共享。", "提示");
                return;
            }
            if (MessageBox.Show(this, "确定删除共享“" + sh.Name + "”？\n（只从本程序中移除，不会删除磁盘上的文件夹）",
                    "确认删除", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;

            lock (Core.SyncRoot)
            {
                var target = Core.FindShareNoLock(sh.Name);
                if (target != null) Core.Data.Shares.Remove(target);
                foreach (var u in Core.Data.Users)
                    u.Perms.RemoveAll(p => string.Equals(p.Share, sh.Name, StringComparison.OrdinalIgnoreCase));
            }
            Core.Save();
            Logger.Log("INFO", "删除共享: " + sh.Name);
            RefreshShares();
            RefreshUsers();

            if ((sh.Protos & Proto.SMB) != 0)
            {
                string name = sh.Name;
                Task.Run(() => SmbSync.RemoveShare(name));
            }
        }

        // ================= 账号管理 =================
        private void RefreshUsers()
        {
            var shares = Core.GetShares();
            gridUsers.Rows.Clear();
            foreach (var u in Core.GetUsers())
            {
                string perms;
                if (u.IsAdmin) perms = "全部共享：读写（管理员）";
                else
                {
                    var parts = new List<string>();
                    foreach (var s in shares)
                    {
                        int lv = Core.GetPerm(u, s.Name);
                        if (lv > Perm.None) parts.Add(s.Name + "：" + Perm.Text(lv));
                    }
                    perms = parts.Count == 0 ? "（没有任何共享权限）" : string.Join("，", parts);
                }

                int i = gridUsers.Rows.Add(u.Name, u.Display, u.IsAdmin ? "管理员" : "普通用户",
                                             u.Enabled ? "启用" : "已停用", perms);
                DataGridViewRow row = gridUsers.Rows[i];
                row.Cells[3].Style.ForeColor = u.Enabled ? Ui.Green : Ui.TextMuted;
                if (!u.Enabled)
                {
                    row.Cells[0].Style.ForeColor = Ui.TextMuted;
                    row.Cells[4].Style.ForeColor = Ui.TextMuted;
                }
                else if (perms.StartsWith("（没有"))
                {
                    row.Cells[4].Style.ForeColor = Ui.TextMuted;
                }
            }
            gridUsers.ClearSelection();
            gridUsers.CurrentCell = null;
        }

        private UserInfo SelectedUser()
        {
            if (gridUsers.SelectedRows.Count == 0) return null;
            string n = gridUsers.SelectedRows[0].Cells[0].Value as string;
            foreach (var u in Core.GetUsers())
                if (string.Equals(u.Name, n, StringComparison.OrdinalIgnoreCase)) return u;
            return null;
        }

        private void AddUser()
        {
            using (var f = new UserEditForm(null))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                lock (Core.SyncRoot) Core.Data.Users.Add(f.Result);
                Core.Save();
                Logger.Log("INFO", "新增账号: " + f.Result.Name);
                RefreshUsers();
                CheckSmbNeed(f.Result);
            }
        }

        private void EditUser()
        {
            var u = SelectedUser();
            if (u == null)
            {
                MessageBox.Show(this, "请先在列表里选中一个账号。", "提示");
                return;
            }
            using (var f = new UserEditForm(u))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                lock (Core.SyncRoot)
                {
                    var t = Core.FindUserNoLock(u.Name);
                    if (t == null) return;
                    t.Display = f.Result.Display;
                    t.IsAdmin = f.Result.IsAdmin;
                    t.Enabled = f.Result.Enabled;
                    t.Perms = f.Result.Perms;
                    if (!string.IsNullOrEmpty(f.Result.PwHex)) t.PwHex = f.Result.PwHex;
                }
                Core.Save();
                Logger.Log("INFO", "修改账号: " + u.Name);
                RefreshUsers();
            }
        }

        private void DeleteUser()
        {
            var u = SelectedUser();
            if (u == null)
            {
                MessageBox.Show(this, "请先在列表里选中一个账号。", "提示");
                return;
            }

            int admins = 0;
            foreach (var x in Core.GetUsers()) if (x.IsAdmin) admins++;
            if (u.IsAdmin && admins <= 1)
            {
                MessageBox.Show(this, "这是最后一个管理员账号，不能删除。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.Equals(u.Name, "admin", StringComparison.OrdinalIgnoreCase))
            {
                if (MessageBox.Show(this, "admin 是默认账号，确定删除？\n（Windows 系统里的同名账户不会被删除）",
                        "确认", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            }
            else if (MessageBox.Show(this, "确定删除账号“" + u.Name + "”？\n（Windows 系统里的同名账户不会被删除，如需清理请到“本机用户和组”里手工删除）",
                    "确认删除", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;

            lock (Core.SyncRoot)
            {
                var t = Core.FindUserNoLock(u.Name);
                if (t != null) Core.Data.Users.Remove(t);
            }
            Core.Save();
            Logger.Log("INFO", "删除账号: " + u.Name);
            RefreshUsers();
        }

        private void ChangeAdminPassword()
        {
            var u = SelectedUser();
            string me = u != null ? u.Name : "admin";
            UserInfo target = Core.GetUserCopy(me);
            if (target == null) return;
            using (var f = new UserEditForm(target))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                lock (Core.SyncRoot)
                {
                    var t = Core.FindUserNoLock(me);
                    if (t == null) return;
                    t.Display = f.Result.Display;
                    t.IsAdmin = f.Result.IsAdmin;
                    t.Perms = f.Result.Perms;
                    if (!string.IsNullOrEmpty(f.Result.PwHex)) t.PwHex = f.Result.PwHex;
                }
                Core.Save();
                MessageBox.Show(this, "账号已更新。如果该账号同时用于 SMB，请再点一次“同步到 SMB 共享”让系统账户密码保持一致。", "完成");
                RefreshUsers();
            }
        }

        private void CheckSmbNeed(UserInfo u)
        {
            foreach (var sh in Core.GetShares())
            {
                if ((sh.Protos & Proto.SMB) == 0) continue;
                if (Core.GetPerm(u, sh.Name) > Perm.None)
                {
                    Logger.Log("INFO", "提示: 账号 " + u.Name + " 有 SMB 共享权限，需点“同步到 SMB 共享”才会创建系统账户");
                    return;
                }
            }
        }

        // ================= 小工具 =================
        private static void OpenFolder(string path)
        {
            try
            {
                if (Directory.Exists(path)) Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
                else MessageBox.Show("目录不存在：" + path);
            }
            catch (Exception ex) { MessageBox.Show("打开失败：" + ex.Message); }
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show("打开失败：" + ex.Message); }
        }
    }
}






