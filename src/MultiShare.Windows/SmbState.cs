using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace MultiShare
{
    /// <summary>
    /// 读系统里实际存在的 SMB 共享名。Get-SmbShare 普通权限也能读，
    /// 但一次要 0.3~1.5 秒，所以界面层必须在后台线程调用它。
    /// </summary>
    public static class SmbState
    {
        public static List<string> ReadSystemShares()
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
                    StandardOutputEncoding = Encoding.UTF8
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
        public static List<string> ConfigShares()
        {
            var list = new List<string>();
            lock (Core.SyncRoot)
            {
                foreach (var s in Core.Data.Shares)
                    if (s.Enabled && (s.Protos & Proto.SMB) != 0) list.Add(s.Name);
            }
            return list;
        }

        public static bool Has(List<string> names, string n)
        {
            if (names == null) return false;
            foreach (var x in names)
                if (string.Equals(x, n, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>配置里勾了 SMB 的共享中，已经真的出现在系统共享列表里的个数</summary>
        public static int CountOpen(List<string> system, List<string> want)
        {
            int n = 0;
            foreach (string x in want) if (Has(system, x)) n++;
            return n;
        }
    }
}
