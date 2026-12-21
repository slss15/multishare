using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace MultiShare
{
    /// <summary>程序目录、数据目录、日志目录</summary>
    public static class AppPaths
    {
        public static string ExeDir { get; private set; }
        public static string DataDir { get; private set; }
        public static string ConfigPath { get; private set; }
        public static string LogDir { get; private set; }
        public static string LogPath { get; private set; }

        public static void Init(string exeDir)
        {
            ExeDir = (exeDir ?? AppContext.BaseDirectory).TrimEnd('\\', '/');
            DataDir = Path.Combine(ExeDir, "data");
            LogDir = Path.Combine(ExeDir, "logs");
            Directory.CreateDirectory(DataDir);
            Directory.CreateDirectory(LogDir);
            ConfigPath = Path.Combine(DataDir, "config.json");
            LogPath = Path.Combine(LogDir, "app.log");
        }
    }

    public static class Logger
    {
        private static readonly object _lock = new object();

        public static void Log(string level, string msg)
        {
            try
            {
                lock (_lock)
                {
                    string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] [" + level + "] " + msg + "\r\n";
                    File.AppendAllText(AppPaths.LogPath, line, new UTF8Encoding(false));
                }
            }
            catch { }
        }

        public static string ReadTail(int maxBytes)
        {
            try
            {
                lock (_lock)
                {
                    if (!File.Exists(AppPaths.LogPath)) return "";
                    using (var fs = new FileStream(AppPaths.LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        long len = fs.Length;
                        long start = Math.Max(0, len - maxBytes);
                        fs.Seek(start, SeekOrigin.Begin);
                        byte[] buf = new byte[len - start];
                        int total = 0;
                        while (total < buf.Length)
                        {
                            int n = fs.Read(buf, total, buf.Length - total);
                            if (n <= 0) break;
                            total += n;
                        }
                        string s = Encoding.UTF8.GetString(buf, 0, total);
                        if (start > 0)
                        {
                            int nl = s.IndexOf('\n');
                            if (nl >= 0) s = s.Substring(nl + 1);
                        }
                        return s;
                    }
                }
            }
            catch { return ""; }
        }

        public static void Clear()
        {
            try { lock (_lock) { if (File.Exists(AppPaths.LogPath)) File.WriteAllText(AppPaths.LogPath, "", new UTF8Encoding(false)); } }
            catch { }
        }
    }

    public static class Hex
    {
        public static string Encode(byte[] data)
        {
            var sb = new StringBuilder(data.Length * 2);
            foreach (byte b in data) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        public static byte[] Decode(string s)
        {
            if (string.IsNullOrEmpty(s)) return new byte[0];
            var list = new List<byte>(s.Length / 2 + 1);
            for (int i = 0; i + 1 < s.Length; i += 2)
            {
                byte v;
                if (!byte.TryParse(s.Substring(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v))
                    return new byte[0];
                list.Add(v);
            }
            return list.ToArray();
        }
    }

    public static class TextUtil
    {
        public static string UrlEncodeKeepSlash(string s)
        {
            var sb = new StringBuilder();
            foreach (byte b in Encoding.UTF8.GetBytes(s ?? ""))
            {
                char c = (char)b;
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_' || c == '.' || c == '~' || c == '/')
                    sb.Append(c);
                else
                    sb.Append('%').Append(b.ToString("X2"));
            }
            return sb.ToString();
        }

        public static string UrlDecode(string s)
        {
            if (s == null) return "";
            var bytes = new List<byte>();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '%' && i + 2 < s.Length && Uri.IsHexDigit(s[i + 1]) && Uri.IsHexDigit(s[i + 2]))
                {
                    bytes.Add(Convert.ToByte(s.Substring(i + 1, 2), 16));
                    i += 2;
                }
                else
                {
                    bytes.AddRange(Encoding.UTF8.GetBytes(c.ToString()));
                }
            }
            return Encoding.UTF8.GetString(bytes.ToArray());
        }

        public static byte[] B64Decode(string s)
        {
            try { return Convert.FromBase64String(s); } catch { return null; }
        }

        public static string XmlEscape(string s)
        {
            return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        public static string HtmlEscape(string s)
        {
            return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        public static string HumanSize(long n)
        {
            if (n < 1024) return n + " B";
            double d = n;
            string[] u = { "KB", "MB", "GB", "TB" };
            int i = -1;
            do { d /= 1024; i++; } while (d >= 1024 && i < 3);
            return d.ToString("0.##") + " " + u[i];
        }

        public static string GuessContentType(string path)
        {
            switch ((Path.GetExtension(path) ?? "").ToLowerInvariant())
            {
                case ".html": case ".htm": return "text/html; charset=utf-8";
                case ".txt": case ".log": case ".md": return "text/plain; charset=utf-8";
                case ".json": return "application/json; charset=utf-8";
                case ".xml": return "application/xml; charset=utf-8";
                case ".css": return "text/css; charset=utf-8";
                case ".js": return "application/javascript; charset=utf-8";
                case ".jpg": case ".jpeg": return "image/jpeg";
                case ".png": return "image/png";
                case ".gif": return "image/gif";
                case ".webp": return "image/webp";
                case ".bmp": return "image/bmp";
                case ".svg": return "image/svg+xml";
                case ".mp4": return "video/mp4";
                case ".webm": return "video/webm";
                case ".mp3": return "audio/mpeg";
                case ".wav": return "audio/wav";
                case ".zip": return "application/zip";
                case ".rar": return "application/vnd.rar";
                case ".7z": return "application/x-7z-compressed";
                case ".pdf": return "application/pdf";
                case ".doc": case ".docx": return "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
                case ".xls": case ".xlsx": return "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
                case ".ppt": case ".pptx": return "application/vnd.openxmlformats-officedocument.presentationml.presentation";
                case ".apk": return "application/vnd.android.package-archive";
                case ".exe": case ".msi": return "application/octet-stream";
                case ".mkv": return "video/x-matroska";
                case ".iso": return "application/octet-stream";
                default: return "application/octet-stream";
            }
        }
    }

    public static class NetUtil
    {
        /// <summary>把配置里的监听地址解析成 IPAddress；空值 / 0.0.0.0 / * 都表示全部网卡</summary>
        public static IPAddress ResolveBind(string bindIp)
        {
            string s = (bindIp ?? "").Trim();
            if (s.Length == 0 || s == "0.0.0.0" || s == "*" || s == "+" || string.Equals(s, "any", StringComparison.OrdinalIgnoreCase))
                return IPAddress.Any;

            IPAddress a;
            if (!IPAddress.TryParse(s, out a))
                throw new Exception("监听地址格式不对：" + s + "（要填类似 192.168.1.5 这样的 IPv4 地址）");
            if (a.AddressFamily != AddressFamily.InterNetwork)
                throw new Exception("目前只支持 IPv4 地址，填的是：" + s);
            return a;
        }

        /// <summary>给界面显示用的绑定描述</summary>
        public static string BindText(string bindIp)
        {
            string s = (bindIp ?? "").Trim();
            if (s.Length == 0 || s == "0.0.0.0" || s == "*" || s == "+") return "全部网卡";
            return s;
        }

        public static List<string> GetLocalIps()
        {
            var list = new List<string>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("169.254.")) continue;
                        if (!list.Contains(ip)) list.Add(ip);
                    }
                }
            }
            catch { }
            return list;
        }
    }
}