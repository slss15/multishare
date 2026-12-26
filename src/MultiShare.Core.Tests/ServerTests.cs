using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using Xunit;

namespace MultiShare.Tests
{
    [Collection("CoreState")]
    public class ServerTests : IDisposable
    {
        private readonly string _tempRoot;
        private readonly string _shareDir;

        public ServerTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "multishare_srv_" + Guid.NewGuid().ToString("N"));
            _shareDir = Path.Combine(_tempRoot, "pub");
            Directory.CreateDirectory(_shareDir);
            File.WriteAllText(Path.Combine(_shareDir, "hello.txt"), "HelloMultiShare!", new UTF8Encoding(false));

            AppPaths.Init(_tempRoot);
            LoginGuard.Reset();
            lock (Core.SyncRoot)
            {
                Core.Data = new ConfigData();
                Core.Data.Shares.Add(new Share { Name = "pub", Path = _shareDir, Protos = Proto.WEB | Proto.FTP, Enabled = true });
                Core.Data.Users.Add(new UserInfo
                {
                    Name = "tester",
                    IsAdmin = true,
                    Enabled = true,
                    PwHex = Secrets.Protector.Protect("pass123")
                });
            }
        }

        public void Dispose()
        {
            LoginGuard.Reset();
            try { Directory.Delete(_tempRoot, true); } catch { }
        }

        private static string AuthHeader(string user, string pw)
        {
            return "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + pw));
        }

        private static (int status, Dictionary<string, string> headers, byte[] body) ReadHttpResponse(Stream s)
        {
            var headMs = new MemoryStream();
            int state = 0;
            while (true)
            {
                int b = s.ReadByte();
                if (b < 0) break;
                headMs.WriteByte((byte)b);
                if (state == 0 && b == '\r') state = 1;
                else if (state == 1 && b == '\n') state = 2;
                else if (state == 2 && b == '\r') state = 3;
                else if (state == 3 && b == '\n') break;
                else state = (b == '\r') ? 1 : 0;
            }
            string headText = Encoding.UTF8.GetString(headMs.ToArray());
            string[] lines = headText.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            int status = int.Parse(lines[0].Split(' ')[1]);
            var hdrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length; i++)
            {
                int c = lines[i].IndexOf(':');
                if (c > 0) hdrs[lines[i].Substring(0, c).Trim()] = lines[i].Substring(c + 1).Trim();
            }
            int len = hdrs.ContainsKey("Content-Length") ? int.Parse(hdrs["Content-Length"]) : 0;
            byte[] body = new byte[len];
            int off = 0;
            while (off < len)
            {
                int n = s.Read(body, off, len - off);
                if (n <= 0) break;
                off += n;
            }
            return (status, hdrs, body);
        }

        [Fact]
        public void WebServer_SupportsKeepAlive_Range_And_ZipDownload()
        {
            var srv = new WebServer();
            srv.Start("127.0.0.1", 0, enableHttps: false);
            try
            {
                using (var client = new TcpClient("127.0.0.1", srv.ListenPort))
                using (var ns = client.GetStream())
                {
                    string auth = AuthHeader("tester", "pass123");

                    // 1) 第一次请求：Range 断点下载
                    string req1 = "GET /pub/hello.txt HTTP/1.1\r\nHost: localhost\r\nAuthorization: " + auth + "\r\nRange: bytes=0-4\r\n\r\n";
                    byte[] r1b = Encoding.UTF8.GetBytes(req1);
                    ns.Write(r1b, 0, r1b.Length);
                    var res1 = ReadHttpResponse(ns);
                    Assert.Equal(206, res1.status);
                    Assert.Equal("keep-alive", res1.headers["Connection"]);
                    Assert.Equal("Hello", Encoding.UTF8.GetString(res1.body));

                    // 2) 同一条 TCP 连接上的第二次请求：批量打包下载 ZIP
                    string body = "items=hello.txt";
                    string req2 = "POST /pub/?action=zip HTTP/1.1\r\nHost: localhost\r\nAuthorization: " + auth +
                                  "\r\nContent-Type: application/x-www-form-urlencoded\r\nContent-Length: " + Encoding.UTF8.GetByteCount(body) +
                                  "\r\nConnection: close\r\n\r\n" + body;
                    byte[] r2b = Encoding.UTF8.GetBytes(req2);
                    ns.Write(r2b, 0, r2b.Length);
                    var res2 = ReadHttpResponse(ns);
                    Assert.Equal(200, res2.status);
                    Assert.Equal("application/zip", res2.headers["Content-Type"]);
                    using (var ms = new MemoryStream(res2.body))
                    using (var za = new ZipArchive(ms, ZipArchiveMode.Read))
                    {
                        var entry = za.GetEntry("hello.txt");
                        Assert.NotNull(entry);
                        using (var sr = new StreamReader(entry.Open(), Encoding.UTF8))
                            Assert.Equal("HelloMultiShare!", sr.ReadToEnd());
                    }
                }
            }
            finally { srv.Stop(); }
        }

        [Fact]
        public void WebServer_SupportsHttps_WithSelfSignedCert()
        {
            using (var cert = TlsCert.CreateSelfSigned())
            {
                var srv = new WebServer();
                srv.Start("127.0.0.1", 0, enableHttps: true, cert: cert);
                try
                {
                    Assert.True(srv.UsingHttps);
                    using (var client = new TcpClient("127.0.0.1", srv.ListenPort))
                    using (var ssl = new SslStream(client.GetStream(), false, (_, __, ___, ____) => true))
                    {
                        ssl.AuthenticateAsClient("localhost");
                        string req = "GET /pub/hello.txt HTTP/1.1\r\nHost: localhost\r\nAuthorization: " + AuthHeader("tester", "pass123") + "\r\nConnection: close\r\n\r\n";
                        byte[] rb = Encoding.UTF8.GetBytes(req);
                        ssl.Write(rb, 0, rb.Length);
                        ssl.Flush();
                        var res = ReadHttpResponse(ssl);
                        Assert.Equal(200, res.status);
                        Assert.Equal("HelloMultiShare!", Encoding.UTF8.GetString(res.body));
                    }
                }
                finally { srv.Stop(); }
            }
        }

        [Fact]
        public void FtpServer_SupportsPasv_And_ExplicitFtps()
        {
            using (var cert = TlsCert.CreateSelfSigned())
            {
                var ftp = new FtpServer();
                ftp.Start("127.0.0.1", 0, enableFtps: true, pasvMin: 45100, pasvMax: 45110, cert: cert);
                try
                {
                    Assert.True(ftp.UsingFtps);
                    using (var ctrl = new TcpClient("127.0.0.1", ftp.ListenPort))
                    {
                        Stream s = ctrl.GetStream();
                        var rd = new StreamReader(s, new UTF8Encoding(false), false, 4096, true);
                        var wr = new StreamWriter(s, new UTF8Encoding(false), 4096, true) { NewLine = "\r\n", AutoFlush = true };

                        Assert.StartsWith("220", rd.ReadLine());
                        wr.WriteLine("AUTH TLS");
                        Assert.StartsWith("234", rd.ReadLine());

                        var ssl = new SslStream(s, false, (_, __, ___, ____) => true);
                        ssl.AuthenticateAsClient("localhost");
                        rd = new StreamReader(ssl, new UTF8Encoding(false), false, 4096, true);
                        wr = new StreamWriter(ssl, new UTF8Encoding(false), 4096, true) { NewLine = "\r\n", AutoFlush = true };

                        wr.WriteLine("USER tester");
                        Assert.StartsWith("331", rd.ReadLine());
                        wr.WriteLine("PASS pass123");
                        Assert.StartsWith("230", rd.ReadLine());
                        wr.WriteLine("PBSZ 0");
                        Assert.StartsWith("200", rd.ReadLine());
                        wr.WriteLine("PROT P");
                        Assert.StartsWith("200", rd.ReadLine());

                        wr.WriteLine("PASV");
                        string pasvLine = rd.ReadLine();
                        Assert.StartsWith("227", pasvLine);
                        int lpar = pasvLine.IndexOf('(');
                        int rpar = pasvLine.IndexOf(')');
                        string[] parts = pasvLine.Substring(lpar + 1, rpar - lpar - 1).Split(',');
                        int dataPort = int.Parse(parts[4]) * 256 + int.Parse(parts[5]);
                        Assert.InRange(dataPort, 45100, 45110);

                        wr.WriteLine("RETR /pub/hello.txt");
                        using (var data = new TcpClient("127.0.0.1", dataPort))
                        using (var dssl = new SslStream(data.GetStream(), false, (_, __, ___, ____) => true))
                        {
                            dssl.AuthenticateAsClient("localhost");
                            Assert.StartsWith("150", rd.ReadLine());
                            using (var dr = new StreamReader(dssl, Encoding.UTF8))
                            {
                                Assert.Equal("HelloMultiShare!", dr.ReadToEnd());
                            }
                        }
                        Assert.StartsWith("226", rd.ReadLine());
                        wr.WriteLine("QUIT");
                        Assert.StartsWith("221", rd.ReadLine());
                    }
                }
                finally { ftp.Stop(); }
            }
        }
    }
}
