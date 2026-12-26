using System.Collections.Generic;

namespace MultiShare
{
    /// <summary>协议位掩码：一个共享可以同时通过多种协议开放</summary>
    public static class Proto
    {
        public const int SMB = 1;   // Windows 原生共享
        public const int FTP = 2;
        public const int WEB = 4;   // HTTP 网页 + WebDAV
    }

    public static class Perm
    {
        public const int None = 0;
        public const int ReadOnly = 1;
        public const int ReadWrite = 2;

        public static string Text(int level)
        {
            switch (level)
            {
                case ReadOnly: return "只读";
                case ReadWrite: return "读写";
                default: return "无权限";
            }
        }
    }

    public class Share
    {
        public string Name { get; set; } = "";
        public string Path { get; set; } = "";
        public string Comment { get; set; } = "";
        public int Protos { get; set; } = Proto.SMB | Proto.FTP | Proto.WEB;
        public bool Enabled { get; set; } = true;

        public Share Clone()
        {
            return new Share { Name = Name, Path = Path, Comment = Comment, Protos = Protos, Enabled = Enabled };
        }
    }

    public class PermEntry
    {
        public string Share { get; set; } = "";
        public int Level { get; set; }
    }

    public class UserInfo
    {
        public string Name { get; set; } = "";
        public string Display { get; set; } = "";
        public bool IsAdmin { get; set; }
        public bool Enabled { get; set; } = true;
        public string PwHex { get; set; } = "";
        public List<PermEntry> Perms { get; set; } = new List<PermEntry>();

        public UserInfo Clone()
        {
            var c = new UserInfo { Name = Name, Display = Display, IsAdmin = IsAdmin, Enabled = Enabled, PwHex = PwHex };
            c.Perms = new List<PermEntry>();
            foreach (var p in Perms) c.Perms.Add(new PermEntry { Share = p.Share, Level = p.Level });
            return c;
        }
    }

    public class AppSettings
    {
        public int FtpPort { get; set; } = 2121;
        public int HttpPort { get; set; } = 8080;
        /// <summary>FTP 监听的网卡 IP；0.0.0.0 表示全部网卡</summary>
        public string FtpBindIp { get; set; } = "0.0.0.0";
        /// <summary>网页 / WebDAV 监听的网卡 IP；0.0.0.0 表示全部网卡</summary>
        public string HttpBindIp { get; set; } = "0.0.0.0";
        public bool AutoStart { get; set; } = true;
        public bool StartServicesOnLaunch { get; set; } = true;
        /// <summary>是否启用 HTTPS（网页 / WebDAV 使用自签证书加密）</summary>
        public bool EnableHttps { get; set; } = false;
        /// <summary>是否启用显式 FTPS（AUTH TLS）</summary>
        public bool EnableFtps { get; set; } = false;
        /// <summary>FTP 被动模式端口范围下限（0 表示自动分配）</summary>
        public int FtpPasvMinPort { get; set; } = 0;
        /// <summary>FTP 被动模式端口范围上限（0 表示自动分配）</summary>
        public int FtpPasvMaxPort { get; set; } = 0;
        /// <summary>FTP 被动模式对外宣告的 IP（NAT 穿透时填写，留空则自动取连接本机 IP）</summary>
        public string FtpPasvPublicIp { get; set; } = "";
        /// <summary>点「关闭 SMB」时从系统移除的共享名；下次点「开启 SMB」时原样加回来</summary>
        public List<string> SmbClosed { get; set; } = new List<string>();
    }

    public class ConfigData
    {
        public AppSettings Settings { get; set; } = new AppSettings();
        public List<Share> Shares { get; set; } = new List<Share>();
        public List<UserInfo> Users { get; set; } = new List<UserInfo>();
    }
}