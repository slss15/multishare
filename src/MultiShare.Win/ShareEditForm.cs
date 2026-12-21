using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace MultiShare
{
    public class ShareEditForm : Form
    {
        private readonly bool _isNew;
        private readonly string _originName;

        private TextBox txtName, txtPath, txtComment;
        private CheckBox chkSmb, chkFtp, chkWeb, chkEnabled;
        private FlatButton btnOk, btnCancel;

        public Share Result { get; private set; }

        public ShareEditForm(Share existing)
        {
            _isNew = existing == null;
            _originName = existing != null ? existing.Name : null;
            Result = existing != null ? existing.Clone() : new Share();

            Text = _isNew ? "添加共享" : "编辑共享";
            Font = Ui.F(9f);
            DpiFit.Begin(this);
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Ui.Card;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(588, 408);

            var title = new Label
            {
                Text = _isNew ? "添加共享" : "编辑共享",
                Font = Ui.F(14f, FontStyle.Bold),
                ForeColor = Ui.TextMain,
                AutoSize = true,
                Location = new Point(24, 18),
                BackColor = Color.Transparent
            };
            var subtitle = new Label
            {
                Text = "选一个文件夹，再决定它通过哪几种协议对外开放",
                Font = Ui.F(8.5f),
                ForeColor = Ui.TextMuted,
                AutoSize = true,
                Location = new Point(26, 46),
                BackColor = Color.Transparent
            };

            txtName = Ui.CreateInput();
            txtName.Location = new Point(24, 104);
            txtName.Size = new Size(240, 30);

            txtComment = Ui.CreateInput();
            txtComment.Location = new Point(288, 104);
            txtComment.Size = new Size(276, 30);

            txtPath = Ui.CreateInput();
            txtPath.Location = new Point(24, 170);
            txtPath.Size = new Size(408, 30);

            var btnBrowse = new FlatButton { Text = "浏览...", Location = new Point(444, 168), Size = new Size(120, 34) };
            btnBrowse.Click += (s, e) =>
            {
                using (var d = new FolderBrowserDialog())
                {
                    d.Description = "选择要共享的文件夹";
                    if (Directory.Exists(txtPath.Text)) d.SelectedPath = txtPath.Text;
                    if (d.ShowDialog(this) == DialogResult.OK) txtPath.Text = d.SelectedPath;
                }
            };

            var card = new CardPanel { Location = new Point(24, 214), Size = new Size(540, 118), Radius = 8, Padding = new Padding(0) };
            card.Controls.Add(new Label
            {
                Text = "通过哪些协议开放",
                Font = Ui.F(9f, FontStyle.Bold),
                ForeColor = Ui.TextMain,
                AutoSize = true,
                Location = new Point(16, 12),
                BackColor = Color.Transparent
            });

            chkSmb = NewCheck("SMB　Windows 原生共享　\\\\IP\\共享名", 16, 44);
            chkFtp = NewCheck("FTP　老设备、电视盒子兼容好", 16, 78);
            chkWeb = NewCheck("HTTP 网页 + WebDAV　浏览器可直连", 274, 44);
            chkEnabled = NewCheck("启用这个共享", 274, 78);
            card.Controls.Add(chkSmb);
            card.Controls.Add(chkFtp);
            card.Controls.Add(chkWeb);
            card.Controls.Add(chkEnabled);

            btnOk = new FlatButton { Text = "确定", Style = FlatButton.Kind.Primary, Location = new Point(364, 350), Size = new Size(96, 36) };
            btnCancel = new FlatButton { Text = "取消", Location = new Point(468, 350), Size = new Size(96, 36), DialogResult = DialogResult.Cancel };
            btnOk.Click += BtnOk_Click;
            AcceptButton = btnOk;
            CancelButton = btnCancel;

            Controls.Add(title);
            Controls.Add(subtitle);
            Controls.Add(Ui.CreateFieldLabel("共享名", 24, 82));
            Controls.Add(Ui.CreateFieldLabel("说明（可留空）", 288, 82));
            Controls.Add(Ui.CreateFieldLabel("文件夹", 24, 148));
            Controls.Add(txtName);
            Controls.Add(txtComment);
            Controls.Add(txtPath);
            Controls.Add(btnBrowse);
            Controls.Add(card);
            Controls.Add(btnOk);
            Controls.Add(btnCancel);

            txtName.Text = Result.Name;
            txtPath.Text = Result.Path;
            txtComment.Text = Result.Comment;
            chkSmb.Checked = (Result.Protos & Proto.SMB) != 0;
            chkFtp.Checked = (Result.Protos & Proto.FTP) != 0;
            chkWeb.Checked = (Result.Protos & Proto.WEB) != 0;
            chkEnabled.Checked = Result.Enabled;
            DpiFit.Apply(this, new Size(588, 408), null);
        }

        private static CheckBox NewCheck(string text, int x, int y)
        {
            return new CheckBox
            {
                Text = text,
                Location = new Point(x, y),
                AutoSize = true,
                Font = Ui.F(9f),
                ForeColor = Ui.TextMain,
                BackColor = Color.Transparent
            };
        }

        private void BtnOk_Click(object sender, EventArgs e)
        {
            string name = (txtName.Text ?? "").Trim();
            string path = (txtPath.Text ?? "").Trim();

            if (name.Length == 0)
            {
                MessageBox.Show(this, "请填写共享名。");
                return;
            }
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOf(' ') >= 0)
            {
                MessageBox.Show(this, "共享名不能包含空格和 \\ / : * ? \" < > | 等符号。\n建议用中文或英文数字，例如：共享文件。");
                return;
            }
            if (name == "." || name == "..")
            {
                MessageBox.Show(this, "共享名不合法。");
                return;
            }

            if (!string.Equals(name, _originName, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var s in Core.GetShares())
                    if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show(this, "已经有一个叫“" + name + "”的共享了，换个名字吧。");
                        return;
                    }
            }

            if (path.Length == 0)
            {
                MessageBox.Show(this, "请选择要共享的文件夹。");
                return;
            }
            if (!Directory.Exists(path))
            {
                if (MessageBox.Show(this, "文件夹不存在：\n" + path + "\n\n要现在创建它吗？", "文件夹不存在",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                try { Directory.CreateDirectory(path); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "创建失败：" + ex.Message);
                    return;
                }
            }

            int protos = 0;
            if (chkSmb.Checked) protos |= Proto.SMB;
            if (chkFtp.Checked) protos |= Proto.FTP;
            if (chkWeb.Checked) protos |= Proto.WEB;
            if (protos == 0)
            {
                MessageBox.Show(this, "至少要勾选一种协议，否则谁也用不了。");
                return;
            }

            Result.Name = name;
            Result.Path = path.TrimEnd('\\', '/');
            Result.Comment = (txtComment.Text ?? "").Trim();
            Result.Protos = protos;
            Result.Enabled = chkEnabled.Checked;

            if (chkSmb.Checked && !_isNew)
                MessageBox.Show(this, "提示：勾选了 SMB 的话，记得回主界面点一次“同步到 SMB 共享”才会真正生效（会弹一次管理员授权）。",
                    "关于 SMB", MessageBoxButtons.OK, MessageBoxIcon.Information);

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
