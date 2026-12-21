using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace MultiShare
{
    /// <summary>虚拟路径工具：统一为 "/共享名/子目录/文件" 形式，处理 . 和 ..</summary>
    public static class WPath
    {
        public static string Normalize(string input)
        {
            var segs = new List<string>();
            if (input != null)
            {
                foreach (var raw in input.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (raw == ".") continue;
                    if (raw == "..") { if (segs.Count > 0) segs.RemoveAt(segs.Count - 1); continue; }
                    segs.Add(raw);
                }
            }
            if (segs.Count == 0) return "/";
            return "/" + string.Join("/", segs);
        }

        public static string[] Segments(string norm)
        {
            string t = (norm ?? "").Trim('/');
            if (t.Length == 0) return new string[0];
            return t.Split('/');
        }

        public static string Encode(string norm)
        {
            return TextUtil.UrlEncodeKeepSlash(norm);
        }
    }

    public class VfsHit
    {
        public Share Share;
        public string FullPath;
        public int Level;
        public bool IsRoot;
    }

    public static class Core
    {
        public static readonly object SyncRoot = new object();
        public static ConfigData Data = new ConfigData();

        public static void Init(string exeDir)
        {
            AppPaths.Init(exeDir);
            Load();
            // 每次启动自检一次权限绑定：共享被删掉、改过名、手改 json 都会留下对不上的权限项
            int cleaned = NormalizePerms();
            if (cleaned > 0)
            {
                Logger.Log("INFO", "权限表自检：清理 " + cleaned + " 条失效或重复的权限项");
                Save();
            }
            if (Data.Users.Count == 0)
            {
                Data.Users.Add(new UserInfo { Name = "admin", Display = "管理员", IsAdmin = true, Enabled = true, PwHex = Secrets.Protector.Protect("admin123") });
                Save();
                Logger.Log("INFO", "已创建默认管理员账号 admin / admin123");
            }
        }

        public static void Load()
        {
            try
            {
                if (File.Exists(AppPaths.ConfigPath))
                {
                    string json = File.ReadAllText(AppPaths.ConfigPath, Encoding.UTF8);
                    var d = JsonSerializer.Deserialize<ConfigData>(json);
                    if (d != null) Data = d;
                }
            }
            catch (Exception ex) { Logger.Log("ERROR", "读取配置失败: " + ex.Message); }

            if (Data == null) Data = new ConfigData();
            if (Data.Settings == null) Data.Settings = new AppSettings();
            if (Data.Shares == null) Data.Shares = new List<Share>();
            if (Data.Users == null) Data.Users = new List<UserInfo>();
            foreach (var u in Data.Users) if (u.Perms == null) u.Perms = new List<PermEntry>();
        }

        public static void Save()
        {
            try
            {
                lock (SyncRoot)
                {
                    var opt = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
                    string tmp = AppPaths.ConfigPath + ".tmp";
                    File.WriteAllText(tmp, JsonSerializer.Serialize(Data, opt), new UTF8Encoding(false));
                    File.Copy(tmp, AppPaths.ConfigPath, true);
                    File.Delete(tmp);
                }
            }
            catch (Exception ex) { Logger.Log("ERROR", "保存配置失败: " + ex.Message); }
        }

        // ---------- 以下 NoLock 方法要求调用方已持有 SyncRoot ----------
        public static Share FindShareNoLock(string name)
        {
            foreach (var s in Data.Shares)
                if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) return s;
            return null;
        }

        public static UserInfo FindUserNoLock(string name)
        {
            foreach (var u in Data.Users)
                if (string.Equals(u.Name, name, StringComparison.OrdinalIgnoreCase)) return u;
            return null;
        }

        public static int GetPermNoLock(UserInfo u, string shareName)
        {
            if (u.IsAdmin) return Perm.ReadWrite;
            foreach (var p in u.Perms)
                if (string.Equals(p.Share, shareName, StringComparison.OrdinalIgnoreCase)) return p.Level;
            return Perm.None;
        }

        public static int GetPerm(UserInfo u, string shareName)
        {
            lock (SyncRoot) return GetPermNoLock(u, shareName);
        }

        public static List<Share> GetShares()
        {
            lock (SyncRoot)
            {
                var list = new List<Share>();
                foreach (var s in Data.Shares) list.Add(s.Clone());
                return list;
            }
        }

        public static List<UserInfo> GetUsers()
        {
            lock (SyncRoot)
            {
                var list = new List<UserInfo>();
                foreach (var u in Data.Users) list.Add(u.Clone());
                return list;
            }
        }

        public static UserInfo GetUserCopy(string name)
        {
            lock (SyncRoot)
            {
                var u = FindUserNoLock(name);
                return u == null ? null : u.Clone();
            }
        }

        public static bool CheckLogin(string name, string pw)
        {
            UserInfo u = GetUserCopy(name);
            if (u == null || !u.Enabled) return false;
            string real = null;
            try { real = Secrets.Protector.Unprotect(u.PwHex); } catch { }
            if (real == null) return false;
            return string.Equals(real, pw ?? "", StringComparison.Ordinal);
        }

        public static List<Share> GetVisibleSharesNoLock(UserInfo u, int proto)
        {
            var list = new List<Share>();
            foreach (var s in Data.Shares)
            {
                if (!s.Enabled) continue;
                if ((s.Protos & proto) == 0) continue;
                if (GetPermNoLock(u, s.Name) > Perm.None) list.Add(s);
            }
            return list;
        }

        public static string NormalizeFsPath(string p)
        {
            string full = Path.GetFullPath(p);
            if (full.Length > 3) full = full.TrimEnd('\\', '/');
            return full;
        }

        /// <summary>
        /// 把虚拟路径解析为磁盘路径，同时校验：共享存在且启用、协议已开启、用户有权限、不越出共享目录。
        /// 返回 null 表示无权访问或路径非法。
        /// </summary>
        public static VfsHit Resolve(UserInfo u, string vpath, int proto)
        {
            if (u == null) return null;
            string norm = WPath.Normalize(vpath);
            string[] segs = WPath.Segments(norm);
            if (segs.Length == 0) return new VfsHit { IsRoot = true, Level = Perm.ReadWrite };

            foreach (var s in segs) if (s.IndexOf(':') >= 0) return null;

            Share sh;
            int level;
            lock (SyncRoot)
            {
                var s = FindShareNoLock(segs[0]);
                if (s == null || !s.Enabled || (s.Protos & proto) == 0) return null;
                level = GetPermNoLock(u, s.Name);
                if (level <= Perm.None) return null;
                sh = s.Clone();
            }

            string rootFull;
            try { rootFull = NormalizeFsPath(sh.Path); } catch { return null; }

            string rel = segs.Length > 1 ? string.Join("\\", segs, 1, segs.Length - 1) : "";
            string joined = rel.Length > 0 ? Path.Combine(rootFull, rel) : rootFull;
            string full;
            try { full = Path.GetFullPath(joined); } catch { return null; }
            if (full.Length > 3) full = full.TrimEnd('\\', '/');

            if (!string.Equals(full, rootFull, StringComparison.OrdinalIgnoreCase) &&
                !full.StartsWith(rootFull + "\\", StringComparison.OrdinalIgnoreCase))
                return null;

            return new VfsHit { Share = sh, FullPath = full, Level = level, IsRoot = false };
        }

        public static bool IsShareRootPath(VfsHit hit)
        {
            if (hit == null || hit.IsRoot || hit.Share == null) return false;
            try { return string.Equals(NormalizeFsPath(hit.FullPath), NormalizeFsPath(hit.Share.Path), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        public static string ProtoText(int protos)
        {
            var parts = new List<string>();
            if ((protos & Proto.SMB) != 0) parts.Add("SMB");
            if ((protos & Proto.FTP) != 0) parts.Add("FTP");
            if ((protos & Proto.WEB) != 0) parts.Add("WebDAV");
            if (parts.Count == 0) return "未开启";
            return string.Join(" + ", parts);
        }

        // ===================== 权限绑定 =====================
        // 账号权限是用「共享名」作为键存下来的字符串（PermEntry.Share），
        // 所以共享改名、删共享、手改 json 都会让权限变成悬空的孤儿项。
        // 下面几个方法把这些动作收口到一处，两个界面都只能通过它们改权限。

        private static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 整理权限表：丢弃指向已不存在共享的孤儿项、同共享只留第一条、去掉非法等级与空项。
        /// 返回被清理掉的条目数。
        /// </summary>
        public static int NormalizePerms()
        {
            int removed = 0;
            lock (SyncRoot)
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var s in Data.Shares) if (!string.IsNullOrWhiteSpace(s.Name)) names.Add(s.Name.Trim());

                foreach (var u in Data.Users)
                {
                    if (u.Perms == null) { u.Perms = new List<PermEntry>(); continue; }
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var keep = new List<PermEntry>();
                    foreach (var p in u.Perms)
                    {
                        if (p == null || string.IsNullOrWhiteSpace(p.Share)) { removed++; continue; }
                        p.Share = p.Share.Trim();
                        if (!names.Contains(p.Share)) { removed++; continue; }
                        if (p.Level < Perm.None || p.Level > Perm.ReadWrite) { p.Level = Perm.None; }
                        if (p.Level == Perm.None) { removed++; continue; }
                        if (!seen.Add(p.Share)) { removed++; continue; }
                        keep.Add(p);
                    }
                    u.Perms = keep;
                }
            }
            return removed;
        }

        /// <summary>共享改名后把所有人指向它的权限一起搬过去，返回搬动的条目数</summary>
        public static int RenameSharePerms(string oldName, string newName)
        {
            if (string.IsNullOrEmpty(oldName) || string.IsNullOrEmpty(newName)) return 0;
            if (Same(oldName, newName)) return 0;
            int n = 0;
            lock (SyncRoot)
            {
                foreach (var u in Data.Users)
                {
                    if (u.Perms == null) continue;
                    foreach (var p in u.Perms)
                        if (p != null && Same(p.Share, oldName)) { p.Share = newName; n++; }
                }
                // 「上次关闭的 SMB 共享」名单也跟着改名，否则开启时找不回这个共享
                if (Data.Settings != null && Data.Settings.SmbClosed != null)
                {
                    for (int i = 0; i < Data.Settings.SmbClosed.Count; i++)
                        if (Same(Data.Settings.SmbClosed[i], oldName)) Data.Settings.SmbClosed[i] = newName;
                }
            }
            return n;
        }

        /// <summary>删共享时清掉所有人对它的权限，返回清掉的条目数</summary>
        public static int RemoveSharePerms(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            int n = 0;
            lock (SyncRoot)
            {
                foreach (var u in Data.Users)
                {
                    if (u.Perms == null) continue;
                    n += u.Perms.RemoveAll(p => p != null && Same(p.Share, name));
                }
                if (Data.Settings != null && Data.Settings.SmbClosed != null)
                    Data.Settings.SmbClosed.RemoveAll(x => Same(x, name));
            }
            return n;
        }

        /// <summary>
        /// 保存一次共享编辑：改名时同步迁移权限与 SMB 关闭名单。
        /// 返回 (是否改名, 迁移的权限条目数)。
        /// </summary>
        public static bool ApplyShareEdit(string oldName, Share edited, out int movedPerms)
        {
            movedPerms = 0;
            if (edited == null) return false;
            lock (SyncRoot)
            {
                var t = FindShareNoLock(oldName);
                if (t == null) return false;
                bool renamed = !Same(oldName, edited.Name);
                if (renamed) movedPerms = RenameSharePerms(oldName, edited.Name);
                t.Name = edited.Name;
                t.Path = edited.Path;
                t.Comment = edited.Comment;
                t.Protos = edited.Protos;
                t.Enabled = edited.Enabled;
            }
            NormalizePerms();
            return true;
        }

        /// <summary>删除共享：先清权限再删共享，避免留下指向空气的权限项</summary>
        public static int DeleteShare(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            int cleared = RemoveSharePerms(name);
            lock (SyncRoot)
            {
                var t = FindShareNoLock(name);
                if (t != null) Data.Shares.Remove(t);
            }
            return cleared;
        }

        /// <summary>某个账号的权限条数（管理员按全部共享算）</summary>
        public static int PermCount(UserInfo u)
        {
            if (u == null) return 0;
            if (u.IsAdmin) return GetShares().Count;
            int n = 0;
            foreach (var p in u.Perms) if (p != null && p.Level > Perm.None) n++;
            return n;
        }
    }
}