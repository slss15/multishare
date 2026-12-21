using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MultiShare
{
    public class UserEditForm : Form
    {
        private readonly bool _isNew;
        private readonly string _originPwHex;

        private TextBox txtName, txtDisplay, txtPw, txtPw2;
        private CheckBox chkAdmin, chkEnabled;
        private DataGridView grid;
        private Label lblHint;

        public UserInfo Result { get; private set; }

        public UserEditForm(UserInfo existing)
        {
            _isNew = existing == null;
            _originPwHex = existing != null ? existing.PwHex : null;
            Result = existing != null ? existing.Clone() : new UserInfo();

            Text = _isNew ? "添加账号" : "编辑账号";
            Font = Ui.F(9f);
            DpiFit.Begin(this);
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Ui.Card;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(608, 518);

            var title = new Label
            {
                Text = _isNew ? "添加账号" : "编辑账号",
                Font = Ui.F(14f, FontStyle.Bold),
                ForeColor = Ui.TextMain,
                AutoSize = true,
                Location = new Point(24, 18),
                BackColor = Color.Transparent
            };
            var subtitle = new Label
            {
                Text = "同一个账号对不同的共享可以给不同权限",
                Font = Ui.F(8.5f),
                ForeColor = Ui.TextMuted,
                AutoSize = true,
                Location = new Point(26, 46),
                BackColor = Color.Transparent
            };

            txtName = Ui.CreateInput();
            txtName.Location = new Point(24, 104);
            txtName.Size = new Size(248, 30);

            txtDisplay = Ui.CreateInput();
            txtDisplay.Location = new Point(296, 104);
            txtDisplay.Size = new Size(288, 30);

            txtPw = Ui.CreateInput();
            txtPw.Location = new Point(24, 170);
            txtPw.Size = new Size(248, 30);
            txtPw.UseSystemPasswordChar = true;

            txtPw2 = Ui.CreateInput();
            txtPw2.Location = new Point(296, 170);
            txtPw2.Size = new Size(288, 30);
            txtPw2.UseSystemPasswordChar = true;

            chkAdmin = new CheckBox
            {
                Text = "管理员（自动拥有全部共享的读写权限）",
                Location = new Point(24, 208),
                AutoSize = true,
                Font = Ui.F(9f),
                ForeColor = Ui.TextMain,
                BackColor = Color.Transparent
            };
            chkEnabled = new CheckBox
            {
                Text = "启用该账号",
                Location = new Point(296, 208),
                AutoSize = true,
                Font = Ui.F(9f),
                ForeColor = Ui.TextMain,
                BackColor = Color.Transparent
            };

            var card = new CardPanel { Location = new Point(24, 268), Size = new Size(560, 160), Radius = 8, Padding = new Padding(1) };
            grid = Ui.CreateGrid();
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.MultiSelect = false;
            grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            grid.EditMode = DataGridViewEditMode.EditOnEnter;
            grid.BackgroundColor = Ui.Card;

            var colShare = new DataGridViewTextBoxColumn { HeaderText = "共享名", Name = "colShare", ReadOnly = true, FillWeight = 64 };
            var colPerm = new DataGridViewComboBoxColumn
            {
                HeaderText = "权限",
                Name = "colPerm",
                FillWeight = 36,
                FlatStyle = FlatStyle.Flat,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.ComboBox
            };
            colPerm.Items.AddRange(new object[] { "无权限", "只读", "读写" });
            grid.Columns.Add(colShare);
            grid.Columns.Add(colPerm);
            card.Controls.Add(grid);

            lblHint = new Label
            {
                Text = "只读：能看能下载，不能上传、修改、删除。　　读写：全部操作都允许。",
                Font = Ui.F(8.5f),
                ForeColor = Ui.TextMuted,
                AutoSize = true,
                Location = new Point(26, 436),
                BackColor = Color.Transparent
            };

            var btnOk = new FlatButton { Text = "确定", Style = FlatButton.Kind.Primary, Location = new Point(384, 470), Size = new Size(96, 36) };
            var btnCancel = new FlatButton { Text = "取消", Location = new Point(488, 470), Size = new Size(96, 36), DialogResult = DialogResult.Cancel };
            btnOk.Click += BtnOk_Click;
            AcceptButton = btnOk;
            CancelButton = btnCancel;

            chkAdmin.CheckedChanged += (s, e) => grid.Enabled = !chkAdmin.Checked;

            Controls.Add(title);
            Controls.Add(subtitle);
            Controls.Add(Ui.CreateFieldLabel("用户名", 24, 82));
            Controls.Add(Ui.CreateFieldLabel("显示名（可留空）", 296, 82));
            Controls.Add(Ui.CreateFieldLabel("密码（至少 6 位）", 24, 148));
            Controls.Add(Ui.CreateFieldLabel(_isNew ? "确认密码" : "确认密码（不改密码就都留空）", 296, 148));
            Controls.Add(txtName);
            Controls.Add(txtDisplay);
            Controls.Add(txtPw);
            Controls.Add(txtPw2);
            Controls.Add(chkAdmin);
            Controls.Add(chkEnabled);
            Controls.Add(new Label
            {
                Text = "各共享权限",
                Font = Ui.F(9f, FontStyle.Bold),
                ForeColor = Ui.TextMain,
                AutoSize = true,
                Location = new Point(26, 242),
                BackColor = Color.Transparent
            });
            Controls.Add(card);
            Controls.Add(lblHint);
            Controls.Add(btnOk);
            Controls.Add(btnCancel);

            var shares = Core.GetShares();
            foreach (var sh in shares)
            {
                int lv = Result.IsAdmin ? Perm.ReadWrite : GetLevel(Result, sh.Name);
                string text = lv == Perm.ReadWrite ? "读写" : (lv == Perm.ReadOnly ? "只读" : "无权限");
                grid.Rows.Add(sh.Name, text);
            }
            if (shares.Count == 0)
                lblHint.Text = "还没有任何共享。先去【共享管理】添加共享，再回来分配权限。";

            grid.ClearSelection();
            grid.CurrentCell = null;

            txtName.Text = Result.Name;
            txtName.ReadOnly = !_isNew;
            txtName.SelectionStart = 0;
            txtName.SelectionLength = 0;
            txtDisplay.Text = Result.Display;
            chkAdmin.Checked = Result.IsAdmin;
            chkEnabled.Checked = Result.Enabled;
            grid.Enabled = !Result.IsAdmin;
            DpiFit.Apply(this, new Size(608, 518), null);
        }

        private static int GetLevel(UserInfo u, string shareName)
        {
            foreach (var p in u.Perms)
                if (string.Equals(p.Share, shareName, StringComparison.OrdinalIgnoreCase)) return p.Level;
            return Perm.None;
        }

        private void BtnOk_Click(object sender, EventArgs e)
        {
            // 权限表格用的是 EditOnEnter：下拉框还停在编辑状态时点“确定”，
            // 单元格里的新值还没写回行，会被读成旧值。先把编辑提交掉再往下走。
            try
            {
                if (grid.IsCurrentCellInEditMode) grid.EndEdit();
                grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
                grid.EndEdit();
            }
            catch { }

            string name = (txtName.Text ?? "").Trim();
            if (name.Length == 0)
            {
                MessageBox.Show(this, "请填写用户名。");
                return;
            }
            if (name.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|', ' ' }) >= 0)
            {
                MessageBox.Show(this, "用户名不能包含空格和 \\ / : * ? \" < > | 等符号（这个名字要同时作为 Windows 账户名使用）。");
                return;
            }
            if (name.Length > 20)
            {
                MessageBox.Show(this, "用户名不要超过 20 个字符（Windows 账户名限制）。");
                return;
            }

            if (_isNew)
            {
                foreach (var u in Core.GetUsers())
                    if (string.Equals(u.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show(this, "账号“" + name + "”已经存在了。");
                        return;
                    }
            }

            string pw = txtPw.Text ?? "";
            if (_isNew || pw.Length > 0)
            {
                if (pw.Length < 6)
                {
                    MessageBox.Show(this, "密码至少 6 位（Windows 本地账户也有长度要求）。");
                    return;
                }
                if (pw != (txtPw2.Text ?? ""))
                {
                    MessageBox.Show(this, "两次输入的密码不一致。");
                    return;
                }
            }

            var perms = new List<PermEntry>();
            foreach (DataGridViewRow row in grid.Rows)
            {
                string shName = row.Cells[0].Value as string;
                string pv = row.Cells[1].Value as string;
                int lv = pv == "读写" ? Perm.ReadWrite : (pv == "只读" ? Perm.ReadOnly : Perm.None);
                if (lv > Perm.None && shName != null) perms.Add(new PermEntry { Share = shName, Level = lv });
            }

            Result.Name = name;
            Result.Display = (txtDisplay.Text ?? "").Trim();
            Result.IsAdmin = chkAdmin.Checked;
            Result.Enabled = chkEnabled.Checked;
            Result.Perms = perms;
            Result.PwHex = pw.Length > 0 ? Secrets.Protector.Protect(pw) : (_originPwHex ?? "");

            if (string.IsNullOrEmpty(Result.PwHex))
            {
                MessageBox.Show(this, "请设置密码。");
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
