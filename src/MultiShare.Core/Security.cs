using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace MultiShare
{
    /// <summary>登录防暴力破解限流器：连续失败达到阈值后临时锁定</summary>
    public static class LoginGuard
    {
        private class Entry
        {
            public int Failures;
            public DateTime BlockedUntilUtc;
            public DateTime LastAttemptUtc;
        }

        private static readonly object _lock = new object();
        private static readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

        public static int MaxFailures = 5;
        public static int LockSeconds = 60;

        public static string ExtractIp(EndPoint ep)
        {
            if (ep is IPEndPoint ipep)
            {
                IPAddress addr = ipep.Address;
                if (addr.IsIPv4MappedToIPv6) addr = addr.MapToIPv4();
                return addr.ToString();
            }
            return ep == null ? "unknown" : ep.ToString();
        }

        public static bool IsBlocked(string key, out int remainSeconds)
        {
            remainSeconds = 0;
            if (string.IsNullOrEmpty(key)) return false;
            lock (_lock)
            {
                Entry e;
                if (!_entries.TryGetValue(key, out e)) return false;
                DateTime now = DateTime.UtcNow;
                if (e.BlockedUntilUtc > now)
                {
                    remainSeconds = (int)Math.Ceiling((e.BlockedUntilUtc - now).TotalSeconds);
                    return true;
                }
                // 锁定已过期则重置
                if (e.BlockedUntilUtc != DateTime.MinValue)
                {
                    _entries.Remove(key);
                }
                return false;
            }
        }

        public static bool RecordFailure(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            lock (_lock)
            {
                DateTime now = DateTime.UtcNow;
                Entry e;
                if (!_entries.TryGetValue(key, out e))
                {
                    e = new Entry();
                    _entries[key] = e;
                }
                // 距离上次失败超过 10 分钟则重新计数
                if (e.LastAttemptUtc != DateTime.MinValue && (now - e.LastAttemptUtc).TotalMinutes > 10)
                    e.Failures = 0;
                e.LastAttemptUtc = now;
                e.Failures++;
                if (e.Failures >= MaxFailures)
                {
                    e.BlockedUntilUtc = now.AddSeconds(LockSeconds);
                    return true;
                }
                return false;
            }
        }

        public static void RecordSuccess(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            lock (_lock) { _entries.Remove(key); }
        }

        public static void Reset()
        {
            lock (_lock) { _entries.Clear(); }
        }
    }

    /// <summary>自签 TLS 证书生成与加载（用于 HTTPS 与显式 FTPS）</summary>
    public static class TlsCert
    {
        private static readonly object _lock = new object();
        private static X509Certificate2 _cached;
        private static string _cachedPath;

        public static X509Certificate2 GetDefault()
        {
            string dir = AppPaths.DataDir;
            if (string.IsNullOrEmpty(dir)) return CreateSelfSigned();
            return LoadOrCreate(Path.Combine(dir, "server.pfx"));
        }

        public static X509Certificate2 LoadOrCreate(string pfxPath)
        {
            lock (_lock)
            {
                if (_cached != null && string.Equals(_cachedPath, pfxPath, StringComparison.OrdinalIgnoreCase)
                    && _cached.NotAfter > DateTime.UtcNow.AddDays(7))
                    return _cached;

                if (!string.IsNullOrEmpty(pfxPath) && File.Exists(pfxPath))
                {
                    try
                    {
                        var cert = new X509Certificate2(pfxPath, "", X509KeyStorageFlags.Exportable);
                        if (cert.HasPrivateKey && cert.NotAfter > DateTime.UtcNow.AddDays(7))
                        {
                            _cached = cert;
                            _cachedPath = pfxPath;
                            return cert;
                        }
                        cert.Dispose();
                    }
                    catch (Exception ex)
                    {
                        Logger.Log("WARN", "加载现有 TLS 证书失败，将重新生成: " + ex.Message);
                    }
                }

                var created = CreateSelfSigned();
                if (!string.IsNullOrEmpty(pfxPath))
                {
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(pfxPath));
                        byte[] pfx = created.Export(X509ContentType.Pfx, "");
                        File.WriteAllBytes(pfxPath, pfx);
                        // Windows 上从文件重新加载可确保 SslStream 稳定使用私钥
                        var reloaded = new X509Certificate2(pfxPath, "", X509KeyStorageFlags.Exportable);
                        created.Dispose();
                        created = reloaded;
                    }
                    catch (Exception ex)
                    {
                        Logger.Log("WARN", "保存 TLS 证书到磁盘失败: " + ex.Message);
                    }
                }
                _cached = created;
                _cachedPath = pfxPath;
                return created;
            }
        }

        public static X509Certificate2 CreateSelfSigned()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                var req = new CertificateRequest("CN=MultiShare", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
                req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, false));
                req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));

                var san = new SubjectAlternativeNameBuilder();
                san.AddDnsName("localhost");
                san.AddIpAddress(IPAddress.Loopback);
                san.AddIpAddress(IPAddress.IPv6Loopback);
                foreach (var ipStr in NetUtil.GetLocalIps())
                {
                    IPAddress ip;
                    if (IPAddress.TryParse(ipStr, out ip)) san.AddIpAddress(ip);
                }
                req.CertificateExtensions.Add(san.Build());

                var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(5));
                return new X509Certificate2(cert.Export(X509ContentType.Pfx, ""), "", X509KeyStorageFlags.Exportable);
            }
        }
    }
}
