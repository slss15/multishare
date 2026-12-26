using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace MultiShare
{
    /// <summary>
    /// 把共享和账号同步为 Windows 原生 SMB 共享：
    /// 调用 PowerShell（非管理员时弹 UAC 提权）创建本地用户、New-SmbShare 共享和 NTFS 权限。
    /// </summary>
    public static class SmbSync
    {
        private static string Ps(string s) { return "'" + (s ?? "").Replace("'", "''") + "'"; }

        /// <summary>
        /// 发布 SMB 共享。onlyNames 为 null 时按配置（已启用且勾了 SMB）发布；
        /// 给定名单时（「开启 SMB」恢复上次关闭的共享）只发布名单里在配置中还能找到的共享。
        /// </summary>
        public static string Sync(List<string> onlyNames = null, bool syncPasswords = true)
        {
            List<Share> shares = new List<Share>();
            List<UserInfo> users = new List<UserInfo>();
            lock (Core.SyncRoot)
            {
                foreach (var s in Core.Data.Shares)
                {
                    if (onlyNames == null)
                    {
                        if (s.Enabled && (s.Protos & Proto.SMB) != 0) shares.Add(s.Clone());
                    }
                    else if (onlyNames.Exists(n => string.Equals(n, s.Name, StringComparison.OrdinalIgnoreCase)))
                        shares.Add(s.Clone());
                }
                foreach (var u in Core.Data.Users)
                    if (u.Enabled) users.Add(u.Clone());
            }

            if (shares.Count == 0)
                return "目前没有启用了 SMB 的共享。\n\n请先到【共享管理】编辑共享，勾选“SMB（Windows 原生共享）”，再点“同步 SMB 共享”。";

            var needUsers = new Dictionary<string, UserInfo>(StringComparer.OrdinalIgnoreCase);
            var grants = new List<Tuple<Share, List<string>, List<string>>>();
            foreach (var sh in shares)
            {
                var ro = new List<string>();
                var rw = new List<string>();
                foreach (var u in users)
                {
                    int level = Core.GetPerm(u, sh.Name);
                    if (level == Perm.ReadWrite) { rw.Add(u.Name); if (!needUsers.ContainsKey(u.Name)) needUsers[u.Name] = u; }
                    else if (level == Perm.ReadOnly) { ro.Add(u.Name); if (!needUsers.ContainsKey(u.Name)) needUsers[u.Name] = u; }
                }
                grants.Add(Tuple.Create(sh, ro, rw));
            }

            string token = Guid.NewGuid().ToString("N");
            string scriptPath = Path.Combine(Path.GetTempPath(), "multishare_smb_" + token + ".ps1");
            string resultPath = Path.Combine(Path.GetTempPath(), "multishare_smb_" + token + ".txt");

            var sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'Continue'");
            sb.AppendLine("$resultFile = " + Ps(resultPath));
            sb.AppendLine("Set-Content -LiteralPath $resultFile -Value '' -Encoding UTF8");
            sb.AppendLine("function Out-Line([string]$m) { Add-Content -LiteralPath $resultFile -Value $m -Encoding UTF8 }");
            sb.AppendLine("try {");

            foreach (var kv in needUsers)
            {
                var u = kv.Value;
                string pw = "";
                try { pw = Secrets.Protector.Unprotect(u.PwHex) ?? ""; } catch { }
                bool isSelf = string.Equals(u.Name, Environment.UserName, StringComparison.OrdinalIgnoreCase);
                sb.AppendLine("  $n = " + Ps(u.Name));
                sb.AppendLine("  $p = " + Ps(pw));
                sb.AppendLine("  try {");
                sb.AppendLine("    $sec = ConvertTo-SecureString $p -AsPlainText -Force;");
                sb.AppendLine("    if (Get-LocalUser -Name $n -ErrorAction SilentlyContinue) {");
                if (syncPasswords && !isSelf)
                {
                    sb.AppendLine("      Set-LocalUser -Name $n -Password $sec -ErrorAction Stop | Out-Null;");
                    sb.AppendLine("      Out-Line ('USER_UPDATED:' + $n)");
                }
                else
                {
                    sb.AppendLine("      Out-Line ('USER_EXISTS:' + $n)");
                }
                sb.AppendLine("    } else {");
                sb.AppendLine("      New-LocalUser -Name $n -Password $sec -FullName $n -PasswordNeverExpires -AccountNeverExpires -UserMayNotChangePassword -ErrorAction Stop | Out-Null;");
                sb.AppendLine("      Out-Line ('USER_CREATED:' + $n)");
                sb.AppendLine("    }");
                sb.AppendLine("  } catch { Out-Line ('USER_FAIL:' + $n + ':' + $_.Exception.Message) }");
            }

            foreach (var g in grants)
            {
                Share sh = g.Item1;
                List<string> ro = g.Item2;
                List<string> rw = g.Item3;
                if (ro.Count == 0 && rw.Count == 0) continue;

                var args = new StringBuilder();
                args.Append("-Name $name -Path $path");
                if (!string.IsNullOrEmpty(sh.Comment)) args.Append(" -Description " + Ps(sh.Comment));
                if (rw.Count > 0) args.Append(" -ChangeAccess @(" + JoinPs(rw) + ")");
                if (ro.Count > 0) args.Append(" -ReadAccess @(" + JoinPs(ro) + ")");

                sb.AppendLine("  $name = " + Ps(sh.Name));
                sb.AppendLine("  $path = " + Ps(sh.Path));
                sb.AppendLine("  try {");
                sb.AppendLine("    if (Get-SmbShare -Name $name -ErrorAction SilentlyContinue) { Remove-SmbShare -Name $name -Force -ErrorAction Stop }");
                sb.AppendLine("    New-SmbShare " + args + " -ErrorAction Stop | Out-Null;");
                foreach (var un in rw) sb.AppendLine("    & icacls.exe $path /grant " + Ps(un + ":(OI)(CI)(M)") + " /Q | Out-Null");
                foreach (var un in ro) sb.AppendLine("    & icacls.exe $path /grant " + Ps(un + ":(OI)(CI)(RX)") + " /Q | Out-Null");
                sb.AppendLine("    Out-Line ('SHARE_OK:' + $name)");
                sb.AppendLine("  } catch { Out-Line ('SHARE_FAIL:' + $name + ':' + $_.Exception.Message) }");
            }

            sb.AppendLine("} catch { Out-Line ('FATAL:' + $_.Exception.Message) }");
            sb.AppendLine("exit 0");

            string raw = "";
            try
            {
                File.WriteAllText(scriptPath, sb.ToString(), new UTF8Encoding(true));

                var psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + scriptPath + "\"";
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                if (AdminCheck.IsAdmin())
                {
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                }
                else
                {
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                }

                try
                {
                    using (var p = Process.Start(psi))
                    {
                        if (p != null) p.WaitForExit();
                    }
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    if (ex.NativeErrorCode == 1223)
                        return "已取消管理员授权。\n\n创建 Windows 原生共享需要管理员权限，请重试并在弹出的提示框里点“是”。";
                    return "启动 PowerShell 失败：" + ex.Message;
                }

                if (File.Exists(resultPath)) raw = File.ReadAllText(resultPath, Encoding.UTF8);
            }
            finally
            {
                try { File.Delete(scriptPath); } catch { }
                try { File.Delete(resultPath); } catch { }
            }

            var okShares = new List<string>();
            var created = new List<string>();
            var updated = new List<string>();
            var existed = new List<string>();
            var fails = new List<string>();
            foreach (var rawLine in raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.Trim('\uFEFF', ' ');
                if (line.Length == 0) continue;
                if (line.StartsWith("SHARE_OK:")) okShares.Add(line.Substring(9));
                else if (line.StartsWith("USER_CREATED:")) created.Add(line.Substring(13));
                else if (line.StartsWith("USER_UPDATED:")) updated.Add(line.Substring(13));
                else if (line.StartsWith("USER_EXISTS:")) existed.Add(line.Substring(12));
                else if (line.StartsWith("USER_FAIL:")) fails.Add("创建系统账户 " + line.Substring(10));
                else if (line.StartsWith("SHARE_FAIL:")) fails.Add("发布共享 " + line.Substring(11));
                else if (line.StartsWith("FATAL:")) fails.Add(line.Substring(6));
            }

            var msg = new StringBuilder();
            if (created.Count > 0) msg.AppendLine("已创建 Windows 系统账户：" + string.Join("、", created));
            if (updated.Count > 0) msg.AppendLine("已同步更新系统账户密码：" + string.Join("、", updated));
            if (existed.Count > 0) msg.AppendLine("系统账户已存在（当前登录账户未改动密码）：" + string.Join("、", existed));
            if (okShares.Count > 0) msg.AppendLine("已发布 SMB 共享：" + string.Join("、", okShares));
            if (fails.Count > 0)
            {
                msg.AppendLine();
                msg.AppendLine("失败项：");
                foreach (var f in fails) msg.AppendLine("  - " + f);
            }
            else
            {
                msg.AppendLine();
                msg.AppendLine("全部成功。其他电脑在资源管理器地址栏输入  \\\\本机IP\\共享名  即可访问。");
            }

            Logger.Log(fails.Count > 0 ? "WARN" : "INFO", "SMB 同步完成：共享 " + okShares.Count + " 个，新建账户 " + created.Count + " 个，失败 " + fails.Count + " 项");
            return msg.ToString();
        }

        /// <summary>移除某个共享对应的系统 SMB 共享</summary>
        public static void RemoveShare(string name)
        {
            try
            {
                var psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"if (Get-SmbShare -Name " + Ps(name) + " -ErrorAction SilentlyContinue) { Remove-SmbShare -Name " + Ps(name) + " -Force }\"";
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                if (AdminCheck.IsAdmin()) { psi.UseShellExecute = false; psi.CreateNoWindow = true; }
                else { psi.UseShellExecute = true; psi.Verb = "runas"; }
                using (var p = Process.Start(psi)) { if (p != null) p.WaitForExit(); }
            }
            catch (Exception ex) { Logger.Log("WARN", "移除 SMB 共享失败: " + ex.Message); }
        }

        /// <summary>批量移除系统 SMB 共享（只删共享定义，不动文件夹、不动本工具配置）</summary>
        public static string RemoveShares(List<string> names)
        {
            List<string> ignored;
            return RemoveShares(names, out ignored);
        }

        /// <summary>批量移除系统 SMB 共享；removed 返回这次真正从系统里移除成功的共享名</summary>
        public static string RemoveShares(List<string> names, out List<string> removed)
        {
            removed = new List<string>();
            if (names == null || names.Count == 0) return "没有需要关闭的共享。";

            string token = Guid.NewGuid().ToString("N");
            string scriptPath = Path.Combine(Path.GetTempPath(), "multishare_smbrm_" + token + ".ps1");
            string resultPath = Path.Combine(Path.GetTempPath(), "multishare_smbrm_" + token + ".txt");

            var sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'Continue'");
            sb.AppendLine("$resultFile = " + Ps(resultPath));
            sb.AppendLine("Set-Content -LiteralPath $resultFile -Value '' -Encoding UTF8");
            sb.AppendLine("function Out-Line([string]$m) { Add-Content -LiteralPath $resultFile -Value $m -Encoding UTF8 }");
            foreach (string n in names)
            {
                sb.AppendLine("$name = " + Ps(n));
                sb.AppendLine("try {");
                sb.AppendLine("  if (Get-SmbShare -Name $name -ErrorAction SilentlyContinue) {");
                sb.AppendLine("    Remove-SmbShare -Name $name -Force -ErrorAction Stop;");
                sb.AppendLine("    Out-Line ('GONE:' + $name)");
                sb.AppendLine("  } else { Out-Line ('NOSHARE:' + $name) }");
                sb.AppendLine("} catch { Out-Line ('FAIL:' + $name + ':' + $_.Exception.Message) }");
            }
            sb.AppendLine("exit 0");

            string raw = "";
            try
            {
                File.WriteAllText(scriptPath, sb.ToString(), new UTF8Encoding(true));
                var psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + scriptPath + "\"";
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                if (AdminCheck.IsAdmin())
                {
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                }
                else
                {
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                }
                try
                {
                    using (var p = Process.Start(psi)) { if (p != null) p.WaitForExit(); }
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    if (ex.NativeErrorCode == 1223) return "已取消管理员授权，共享没有改动。";
                    return "启动 PowerShell 失败：" + ex.Message;
                }
                if (File.Exists(resultPath)) raw = File.ReadAllText(resultPath, Encoding.UTF8);
            }
            finally
            {
                try { File.Delete(scriptPath); } catch { }
                try { File.Delete(resultPath); } catch { }
            }

            var gone = new List<string>();
            var noShare = new List<string>();
            var fails = new List<string>();
            foreach (var rawLine in raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.Trim('\uFEFF', ' ');
                if (line.Length == 0) continue;
                if (line.StartsWith("GONE:")) gone.Add(line.Substring(5));
                else if (line.StartsWith("NOSHARE:")) noShare.Add(line.Substring(8));
                else if (line.StartsWith("FAIL:")) fails.Add(line.Substring(5));
            }

            var msg = new StringBuilder();
            removed = gone;
            if (gone.Count > 0) msg.AppendLine("已关闭：" + string.Join("、", gone));
            if (noShare.Count > 0) msg.AppendLine("系统里本来就没有（跳过）：" + string.Join("、", noShare));
            if (fails.Count > 0)
            {
                msg.AppendLine();
                msg.AppendLine("失败项：");
                foreach (var f in fails) msg.AppendLine("  - " + f);
            }
            else
            {
                msg.AppendLine();
                msg.AppendLine("其他电脑再访问这些共享名会提示找不到网络路径。下次点“开启”，它们会自动加回来。");
            }
            Logger.Log(fails.Count > 0 ? "WARN" : "INFO", "SMB 关闭完成：成功 " + gone.Count + " 个，失败 " + fails.Count + " 项");
            return msg.ToString();
        }

        private static string JoinPs(List<string> items)
        {
            var parts = new List<string>();
            foreach (var i in items) parts.Add(Ps(i));
            return string.Join(",", parts);
        }
    }
}