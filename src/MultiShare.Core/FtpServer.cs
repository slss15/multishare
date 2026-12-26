using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace MultiShare
{
    /// <summary>FTP 服务端（被动模式 PASV / EPSV，UTF-8 文件名，支持断点续传、被动端口段与显式 FTPS）</summary>
    public class FtpServer
    {
        private TcpListener _listener;
        private volatile bool _running;
        private Thread _acceptThread;
        private X509Certificate2 _cert;
        private int _pasvMin;
        private int _pasvMax;
        private string _pasvPublicIp = "";
        private int _nextPasvPort;

        public bool Running { get { return _running; } }
        public bool UsingFtps { get { return _cert != null; } }
        public int ListenPort { get; private set; }

        public void Start(int port)
        {
            Start("0.0.0.0", port);
        }

        public void Start(string bindIp, int port, bool? enableFtps = null, int? pasvMin = null, int? pasvMax = null, string pasvPublicIp = null, X509Certificate2 cert = null)
        {
            if (_running) return;
            var st = Core.Data?.Settings;
            bool ftps = enableFtps ?? (st?.EnableFtps ?? false);
            _cert = ftps ? (cert ?? TlsCert.GetDefault()) : null;
            _pasvMin = pasvMin ?? (st?.FtpPasvMinPort ?? 0);
            _pasvMax = pasvMax ?? (st?.FtpPasvMaxPort ?? 0);
            _pasvPublicIp = (pasvPublicIp ?? st?.FtpPasvPublicIp ?? "").Trim();
            _nextPasvPort = _pasvMin;

            IPAddress addr = NetUtil.ResolveBind(bindIp);
            _listener = new TcpListener(addr, port);
            // 允许端口快速重用：刚停止再启动时，旧连接处于 TIME_WAIT 会让监听直接失败
            try { _listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true); } catch { }
            Exception last = null;
            for (int i = 0; i < 5; i++)
            {
                try
                {
                    _listener.Start();
                    last = null;
                    break;
                }
                catch (Exception ex)
                {
                    last = ex;
                    Thread.Sleep(300);
                }
            }
            if (last != null)
            {
                _cert = null;
                throw new Exception("无法在 " + NetUtil.BindText(bindIp) + ":" + port + " 上监听（本机可能没有这个 IP，或端口已被占用）：" + last.Message);
            }
            ListenPort = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _running = true;
            _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "FTP-Accept" };
            _acceptThread.Start();
            Logger.Log("INFO", "FTP 服务已启动" + (_cert != null ? "（支持 FTPS）" : "") + "：" + NetUtil.BindText(bindIp) + ":" + ListenPort);
        }

        public void Stop()
        {
            if (!_running) return;
            _running = false;
            try { _listener.Stop(); } catch { }
            Logger.Log("INFO", "FTP 服务已停止");
        }

        internal TcpListener OpenPasvListener(IPAddress bindAddr)
        {
            if (_pasvMin > 0 && _pasvMax >= _pasvMin && _pasvMax <= 65535)
            {
                int span = _pasvMax - _pasvMin + 1;
                int start = Interlocked.Increment(ref _nextPasvPort);
                for (int i = 0; i < span; i++)
                {
                    int p = _pasvMin + ((Math.Abs(start) + i) % span);
                    var l = new TcpListener(bindAddr, p);
                    try
                    {
                        l.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                        l.Start();
                        return l;
                    }
                    catch { try { l.Stop(); } catch { } }
                }
                throw new Exception("被动端口范围 " + _pasvMin + "-" + _pasvMax + " 已全部被占用");
            }
            var auto = new TcpListener(bindAddr, 0);
            auto.Start();
            return auto;
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient c = _listener.AcceptTcpClient();
                    c.NoDelay = true;
                    var s = new FtpSession(c, this, _cert, _pasvPublicIp);
                    ThreadPool.QueueUserWorkItem(_ => s.Run());
                }
                catch
                {
                    if (!_running) break;
                    Thread.Sleep(50);
                }
            }
        }
    }

    internal class FtpSession
    {
        private readonly TcpClient _ctrl;
        private readonly FtpServer _server;
        private readonly X509Certificate2 _cert;
        private readonly string _pasvPublicIp;
        private Stream _ns;
        private StreamReader _rd;
        private StreamWriter _wr;
        private TcpListener _pasv;
        private bool _ctrlTls;
        private bool _dataTls;
        private string _remoteIp = "unknown";
        private UserInfo _user;
        private bool _loggedIn;
        private string _pendingUser = "";
        private string _cwd = "/";
        private long _rest;
        private string _rnfr;

        public FtpSession(TcpClient ctrl, FtpServer server, X509Certificate2 cert, string pasvPublicIp)
        {
            _ctrl = ctrl;
            _server = server;
            _cert = cert;
            _pasvPublicIp = pasvPublicIp ?? "";
        }

        private void Reply(string s)
        {
            try { _wr.WriteLine(s); _wr.Flush(); } catch { }
        }

        public void Run()
        {
            try
            {
                _remoteIp = LoginGuard.ExtractIp(_ctrl.Client.RemoteEndPoint);
                _ctrl.Client.ReceiveTimeout = 30 * 60 * 1000;
                _ctrl.Client.SendTimeout = 5 * 60 * 1000;
                _ns = _ctrl.GetStream();
                _rd = new StreamReader(_ns, new UTF8Encoding(false), false, 4096, true);
                _wr = new StreamWriter(_ns, new UTF8Encoding(false), 4096, true) { NewLine = "\r\n", AutoFlush = true };
                Reply("220 多协议共享工具 FTP 服务已就绪");
                while (true)
                {
                    string line;
                    try { line = _rd.ReadLine(); } catch { break; }
                    if (line == null) break;
                    if (!Dispatch(line)) break;
                }
            }
            catch (Exception ex)
            {
                Logger.Log("WARN", "FTP 会话异常: " + ex.Message);
            }
            finally
            {
                ClosePasv();
                try { _ctrl.Close(); } catch { }
            }
        }

        private bool Dispatch(string line)
        {
            if (line.Length == 0) return true;
            string cmd, arg;
            int sp = line.IndexOf(' ');
            if (sp < 0) { cmd = line.ToUpperInvariant(); arg = ""; }
            else { cmd = line.Substring(0, sp).ToUpperInvariant(); arg = line.Substring(sp + 1); }

            if (!_loggedIn && cmd != "USER" && cmd != "PASS" && cmd != "QUIT" && cmd != "NOOP" &&
                cmd != "FEAT" && cmd != "OPTS" && cmd != "SYST" && cmd != "HELP" && cmd != "AUTH" &&
                cmd != "PBSZ" && cmd != "PROT")
            {
                Reply("530 请先使用 USER / PASS 登录");
                return true;
            }

            switch (cmd)
            {
                case "USER":
                    _pendingUser = arg.Trim();
                    _loggedIn = false;
                    _user = null;
                    Reply("331 需要密码");
                    return true;
                case "PASS":
                    int remainSec;
                    if (LoginGuard.IsBlocked(_remoteIp, out remainSec))
                    {
                        Reply("421 登录失败次数过多，请 " + remainSec + " 秒后再试");
                        return false;
                    }
                    if (Core.CheckLogin(_pendingUser, arg))
                    {
                        LoginGuard.RecordSuccess(_remoteIp);
                        _user = Core.GetUserCopy(_pendingUser);
                        _loggedIn = _user != null;
                        _cwd = "/";
                        Reply("230 登录成功");
                        Logger.Log("INFO", "FTP 登录成功: " + _pendingUser + " 来自 " + _remoteIp);
                    }
                    else
                    {
                        bool locked = LoginGuard.RecordFailure(_remoteIp);
                        Reply(locked ? "421 登录失败次数过多，连接将关闭" : "530 用户名或密码错误");
                        Logger.Log("WARN", "FTP 登录失败: " + _pendingUser + " 来自 " + _remoteIp + (locked ? "（已触发限流锁定）" : ""));
                        if (locked) return false;
                    }
                    return true;
                case "QUIT": Reply("221 再见"); return false;
                case "NOOP": Reply("200 OK"); return true;
                case "SYST": Reply("215 Windows_NT"); return true;
                case "FEAT":
                    if (_cert != null)
                        Reply("211-Features:\r\n UTF8\r\n PASV\r\n EPSV\r\n SIZE\r\n MDTM\r\n REST STREAM\r\n AUTH TLS\r\n PBSZ\r\n PROT\r\n211 End");
                    else
                        Reply("211-Features:\r\n UTF8\r\n PASV\r\n EPSV\r\n SIZE\r\n MDTM\r\n REST STREAM\r\n211 End");
                    return true;
                case "OPTS":
                    if (arg.Trim().ToUpperInvariant().StartsWith("UTF8")) Reply("200 已启用 UTF8 模式");
                    else Reply("501 不支持的选项");
                    return true;
                case "AUTH":
                    if (_cert == null) { Reply("502 未启用 FTPS"); return true; }
                    if (!string.Equals(arg.Trim(), "TLS", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(arg.Trim(), "SSL", StringComparison.OrdinalIgnoreCase))
                    { Reply("504 不支持的 AUTH 类型"); return true; }
                    if (_ctrlTls) { Reply("503 已经处于 TLS 模式"); return true; }
                    Reply("234 正在启用 TLS 加密");
                    try
                    {
                        var ssl = new SslStream(_ns, false);
                        ssl.AuthenticateAsServer(_cert, false, SslProtocols.Tls12 | SslProtocols.Tls13, false);
                        _ns = ssl;
                        _rd = new StreamReader(_ns, new UTF8Encoding(false), false, 4096, true);
                        _wr = new StreamWriter(_ns, new UTF8Encoding(false), 4096, true) { NewLine = "\r\n", AutoFlush = true };
                        _ctrlTls = true;
                    }
                    catch (Exception ex)
                    {
                        Logger.Log("WARN", "FTP TLS 握手失败: " + ex.Message);
                        return false;
                    }
                    return true;
                case "PBSZ":
                    if (!_ctrlTls) Reply("503 请先执行 AUTH TLS");
                    else Reply("200 PBSZ=0");
                    return true;
                case "PROT":
                    if (!_ctrlTls) { Reply("503 请先执行 AUTH TLS"); return true; }
                    string p = arg.Trim().ToUpperInvariant();
                    if (p == "P") { _dataTls = true; Reply("200 数据通道已启用 TLS 保护"); }
                    else if (p == "C") { _dataTls = false; Reply("200 数据通道使用明文"); }
                    else Reply("536 不支持的 PROT 级别");
                    return true;
                case "HELP": Reply("214 支持: USER PASS QUIT PWD CWD CDUP TYPE PASV EPSV LIST NLST SIZE MDTM RETR STOR DELE MKD RMD RNFR RNTO REST"); return true;
                case "MODE": Reply("200 模式: Stream"); return true;
                case "STRU": Reply("200 结构: File"); return true;
                case "TYPE": Reply("200 类型已设置"); return true;
                case "ALLO": Reply("202 已忽略"); return true;
                case "ABOR": Reply("226 已中止"); return true;
                case "PWD": case "XPWD": Reply("257 \"" + _cwd + "\" 是当前目录"); return true;
                case "CWD": case "XCWD": DoCwd(arg); return true;
                case "CDUP": case "XCUP": DoCwd(".."); return true;
                case "PASV": DoPasv(false); return true;
                case "EPSV": DoPasv(true); return true;
                case "PORT": case "EPRT": Reply("502 不支持主动模式，请使用 PASV 或 EPSV"); return true;
                case "LIST": DoList(arg, 1); return true;
                case "NLST": DoList(arg, 2); return true;
                case "SIZE": DoSize(arg); return true;
                case "MDTM": DoMdtm(arg); return true;
                case "REST": DoRest(arg); return true;
                case "RETR": DoRetr(arg); return true;
                case "STOR": DoStor(arg); return true;
                case "DELE": DoDele(arg); return true;
                case "MKD": case "XMKD": DoMkd(arg); return true;
                case "RMD": case "XRMD": DoRmd(arg); return true;
                case "RNFR": DoRnfr(arg); return true;
                case "RNTO": DoRnto(arg); return true;
                case "SITE": Reply("200 SITE OK"); return true;
                default: Reply("502 未实现的命令"); return true;
            }
        }

        // ---------- 路径 ----------
        private string Combine(string arg)
        {
            if (string.IsNullOrEmpty(arg)) return _cwd;
            string a = arg.Replace('\\', '/');
            if (a.StartsWith("/")) return WPath.Normalize(a);
            return WPath.Normalize(_cwd + "/" + a);
        }

        private void DoCwd(string arg)
        {
            string vp = Combine(arg);
            if (vp == "/") { _cwd = "/"; Reply("250 目录已切换"); return; }
            var hit = Core.Resolve(_user, vp, Proto.FTP);
            if (hit == null || hit.IsRoot || !Directory.Exists(hit.FullPath)) { Reply("550 无法进入该目录"); return; }
            _cwd = vp;
            Reply("250 目录已切换");
        }

        // ---------- 被动模式 ----------
        private void ClosePasv()
        {
            if (_pasv != null) { try { _pasv.Stop(); } catch { } _pasv = null; }
        }

        private void DoPasv(bool epsv)
        {
            ClosePasv();
            try
            {
                IPAddress localAddr = ((IPEndPoint)_ctrl.Client.LocalEndPoint).Address;
                IPAddress bindAddr = localAddr.AddressFamily == AddressFamily.InterNetworkV6 && !localAddr.IsIPv4MappedToIPv6
                    ? IPAddress.IPv6Any
                    : IPAddress.Any;
                _pasv = _server.OpenPasvListener(bindAddr);
                int port = ((IPEndPoint)_pasv.LocalEndpoint).Port;
                if (epsv)
                {
                    Reply("229 进入扩展被动模式 (|||" + port + "|)");
                    return;
                }

                IPAddress ipv4 = null;
                if (!string.IsNullOrEmpty(_pasvPublicIp))
                {
                    IPAddress pub;
                    if (IPAddress.TryParse(_pasvPublicIp, out pub) && pub.AddressFamily == AddressFamily.InterNetwork)
                        ipv4 = pub;
                }
                if (ipv4 == null)
                {
                    if (localAddr.AddressFamily == AddressFamily.InterNetwork) ipv4 = localAddr;
                    else if (localAddr.IsIPv4MappedToIPv6) ipv4 = localAddr.MapToIPv4();
                    else if (IPAddress.IsLoopback(localAddr)) ipv4 = IPAddress.Loopback;
                    else
                    {
                        var locals = NetUtil.GetLocalIps();
                        if (locals.Count > 0) IPAddress.TryParse(locals[0], out ipv4);
                    }
                }
                if (ipv4 == null || ipv4.AddressFamily != AddressFamily.InterNetwork)
                {
                    ClosePasv();
                    Reply("522 当前为纯 IPv6 连接，请使用 EPSV");
                    return;
                }
                byte[] b = ipv4.GetAddressBytes();
                Reply("227 进入被动模式 (" + b[0] + "," + b[1] + "," + b[2] + "," + b[3] + "," + (port / 256) + "," + (port % 256) + ")");
            }
            catch (Exception ex)
            {
                ClosePasv();
                Logger.Log("ERROR", "FTP PASV 失败: " + ex.Message);
                Reply("425 无法打开被动连接");
            }
        }

        private Stream OpenDataStream(out TcpClient client)
        {
            client = null;
            if (_pasv == null) { Reply("425 请先发送 PASV 或 EPSV"); return null; }
            try
            {
                var task = _pasv.AcceptTcpClientAsync();
                if (!task.Wait(30000)) { Reply("425 数据连接超时"); return null; }
                client = task.Result;
                Stream ds = client.GetStream();
                if (_dataTls && _cert != null)
                {
                    var ssl = new SslStream(ds, false);
                    ssl.AuthenticateAsServer(_cert, false, SslProtocols.Tls12 | SslProtocols.Tls13, false);
                    return ssl;
                }
                return ds;
            }
            catch
            {
                if (client != null) { try { client.Close(); } catch { } client = null; }
                Reply("425 数据连接建立失败");
                return null;
            }
            finally { ClosePasv(); }
        }

        // ---------- 列表 ----------
        private static string FormatListLine(FileSystemInfo e, bool isDir)
        {
            long size = isDir ? 0 : ((FileInfo)e).Length;
            DateTime dt = e.LastWriteTime;
            string date = dt.ToString("MMM", CultureInfo.InvariantCulture) + " " + dt.Day.ToString("00") + " " + dt.Hour.ToString("00") + ":" + dt.Minute.ToString("00");
            return (isDir ? "drwxr-xr-x" : "-rw-r--r--") + " 1 ftp ftp " + size + " " + date + " " + e.Name;
        }

        private void DoList(string arg, int mode) // 1=LIST 2=NLST
        {
            string a = (arg ?? "").Trim();
            if (a.StartsWith("-"))
            {
                int sp = a.IndexOf(' ');
                a = sp >= 0 ? a.Substring(sp + 1).Trim() : "";
            }
            string vp = Combine(a);
            string target = null;
            if (vp != "/")
            {
                var hit = Core.Resolve(_user, vp, Proto.FTP);
                if (hit == null || hit.IsRoot) { Reply("550 没有该文件或目录"); return; }
                if (!Directory.Exists(hit.FullPath) && !File.Exists(hit.FullPath)) { Reply("550 没有该文件或目录"); return; }
                target = hit.FullPath;
            }
            Reply("150 正在打开目录列表");
            TcpClient data;
            Stream ds = OpenDataStream(out data);
            if (ds == null) return;
            try
            {
                using (ds)
                using (var sw = new StreamWriter(ds, new UTF8Encoding(false), 8192, true) { NewLine = "\r\n" })
                {
                    if (target == null)
                    {
                        List<Share> shares;
                        lock (Core.SyncRoot) shares = Core.GetVisibleSharesNoLock(_user, Proto.FTP);
                        foreach (var sh in shares)
                        {
                            if (mode == 2) sw.WriteLine(sh.Name);
                            else sw.WriteLine("drwxr-xr-x 1 ftp ftp 0 Jan  1 00:00 " + sh.Name);
                        }
                    }
                    else if (File.Exists(target))
                    {
                        var fi = new FileInfo(target);
                        sw.WriteLine(mode == 2 ? fi.Name : FormatListLine(fi, false));
                    }
                    else
                    {
                        var di = new DirectoryInfo(target);
                        foreach (var e in di.EnumerateFileSystemInfos())
                            sw.WriteLine(mode == 2 ? e.Name : FormatListLine(e, e is DirectoryInfo));
                    }
                }
                Reply("226 传输完成");
            }
            catch (Exception ex)
            {
                Logger.Log("WARN", "FTP LIST 失败: " + ex.Message);
                Reply("426 连接关闭，传输中止");
            }
            finally { try { data.Close(); } catch { } }
        }

        // ---------- 元信息 ----------
        private void DoSize(string arg)
        {
            var hit = Core.Resolve(_user, Combine(arg.Trim()), Proto.FTP);
            if (hit == null || hit.IsRoot || !File.Exists(hit.FullPath)) { Reply("550 没有该文件"); return; }
            Reply("213 " + new FileInfo(hit.FullPath).Length);
        }

        private void DoMdtm(string arg)
        {
            var hit = Core.Resolve(_user, Combine(arg.Trim()), Proto.FTP);
            if (hit == null || hit.IsRoot || !File.Exists(hit.FullPath)) { Reply("550 没有该文件"); return; }
            Reply("213 " + File.GetLastWriteTimeUtc(hit.FullPath).ToString("yyyyMMddHHmmss"));
        }

        private void DoRest(string arg)
        {
            long v;
            if (long.TryParse(arg.Trim(), out v) && v >= 0) { _rest = v; Reply("350 从 " + v + " 字节处继续"); }
            else Reply("501 无效的断点位置");
        }

        // ---------- 下载 ----------
        private void DoRetr(string arg)
        {
            string vp = Combine(arg.Trim());
            var hit = Core.Resolve(_user, vp, Proto.FTP);
            if (hit == null || hit.IsRoot || !File.Exists(hit.FullPath)) { Reply("550 没有该文件"); return; }
            FileStream fs;
            try { fs = new FileStream(hit.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
            catch { Reply("550 无法打开文件"); return; }
            long rest = _rest; _rest = 0;
            using (fs)
            {
                if (rest > 0)
                {
                    if (rest > fs.Length) rest = fs.Length;
                    fs.Seek(rest, SeekOrigin.Begin);
                }
                Reply("150 正在打开二进制数据传输");
                TcpClient data;
                Stream ds = OpenDataStream(out data);
                if (ds == null) return;
                try
                {
                    using (ds)
                    {
                        byte[] buf = new byte[65536];
                        int n;
                        while ((n = fs.Read(buf, 0, buf.Length)) > 0) ds.Write(buf, 0, n);
                    }
                    Reply("226 传输完成");
                    Logger.Log("INFO", "FTP 下载: " + _user.Name + " <- " + vp);
                }
                catch (Exception ex)
                {
                    Logger.Log("WARN", "FTP RETR 失败: " + ex.Message);
                    Reply("426 连接关闭，传输中止");
                }
                finally { try { data.Close(); } catch { } }
            }
        }

        // ---------- 上传 ----------
        private void DoStor(string arg)
        {
            string vp = Combine(arg.Trim());
            var hit = Core.Resolve(_user, vp, Proto.FTP);
            if (hit == null || hit.IsRoot) { Reply("550 无权限或路径非法"); return; }
            if (hit.Level < Perm.ReadWrite) { Reply("550 该账号在此共享为只读权限"); return; }
            if (Directory.Exists(hit.FullPath)) { Reply("550 目标是目录"); return; }
            string parent = Path.GetDirectoryName(hit.FullPath);
            if (parent == null || !Directory.Exists(parent)) { Reply("550 上级目录不存在"); return; }
            long rest = _rest; _rest = 0;
            FileStream fs;
            try
            {
                if (rest > 0 && File.Exists(hit.FullPath))
                {
                    fs = new FileStream(hit.FullPath, FileMode.Open, FileAccess.Write, FileShare.Read);
                    if (rest > fs.Length) rest = fs.Length;
                    fs.Seek(rest, SeekOrigin.Begin);
                }
                else
                {
                    fs = new FileStream(hit.FullPath, FileMode.Create, FileAccess.Write, FileShare.Read);
                }
            }
            catch { Reply("550 无法创建文件"); return; }

            using (fs)
            {
                Reply("150 可以发送数据");
                TcpClient data;
                Stream ds = OpenDataStream(out data);
                if (ds == null) return;
                try
                {
                    using (ds)
                    {
                        byte[] buf = new byte[65536];
                        int n;
                        while ((n = ds.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, n);
                    }
                    Reply("226 传输完成");
                    Logger.Log("INFO", "FTP 上传: " + _user.Name + " -> " + vp);
                }
                catch (Exception ex)
                {
                    Logger.Log("WARN", "FTP STOR 失败: " + ex.Message);
                    Reply("426 连接关闭，传输中止");
                }
                finally { try { data.Close(); } catch { } }
            }
        }

        // ---------- 删除 / 目录 / 重命名 ----------
        private void DoDele(string arg)
        {
            string vp = Combine(arg.Trim());
            var hit = Core.Resolve(_user, vp, Proto.FTP);
            if (hit == null || hit.IsRoot || !File.Exists(hit.FullPath)) { Reply("550 没有该文件"); return; }
            if (hit.Level < Perm.ReadWrite) { Reply("550 该账号在此共享为只读权限"); return; }
            try { File.Delete(hit.FullPath); Reply("250 文件已删除"); Logger.Log("INFO", "FTP 删除: " + _user.Name + " x " + vp); }
            catch (Exception ex) { Reply("550 删除失败: " + ex.Message); }
        }

        private void DoMkd(string arg)
        {
            string vp = Combine(arg.Trim());
            if (vp == "/") { Reply("550 目录名无效"); return; }
            var hit = Core.Resolve(_user, vp, Proto.FTP);
            if (hit == null || hit.IsRoot) { Reply("550 无权限或路径非法"); return; }
            if (hit.Level < Perm.ReadWrite) { Reply("550 该账号在此共享为只读权限"); return; }
            if (Directory.Exists(hit.FullPath) || File.Exists(hit.FullPath)) { Reply("550 已存在"); return; }
            string parent = Path.GetDirectoryName(hit.FullPath);
            if (parent == null || !Directory.Exists(parent)) { Reply("550 上级目录不存在"); return; }
            try { Directory.CreateDirectory(hit.FullPath); Reply("257 \"" + vp + "\" 已创建"); Logger.Log("INFO", "FTP 新建目录: " + _user.Name + " + " + vp); }
            catch (Exception ex) { Reply("550 创建失败: " + ex.Message); }
        }

        private void DoRmd(string arg)
        {
            string vp = Combine(arg.Trim());
            var hit = Core.Resolve(_user, vp, Proto.FTP);
            if (hit == null || hit.IsRoot || !Directory.Exists(hit.FullPath)) { Reply("550 没有该目录"); return; }
            if (hit.Level < Perm.ReadWrite) { Reply("550 该账号在此共享为只读权限"); return; }
            if (Core.IsShareRootPath(hit)) { Reply("550 不能删除共享根目录"); return; }
            try { Directory.Delete(hit.FullPath, false); Reply("250 目录已删除"); Logger.Log("INFO", "FTP 删除目录: " + _user.Name + " x " + vp); }
            catch (Exception ex) { Reply("550 删除失败: " + ex.Message); }
        }

        private void DoRnfr(string arg)
        {
            string vp = Combine(arg.Trim());
            var hit = Core.Resolve(_user, vp, Proto.FTP);
            if (hit == null || hit.IsRoot || (!File.Exists(hit.FullPath) && !Directory.Exists(hit.FullPath))) { Reply("550 没有该文件或目录"); return; }
            if (hit.Level < Perm.ReadWrite) { Reply("550 该账号在此共享为只读权限"); return; }
            _rnfr = vp;
            Reply("350 请发送 RNTO");
        }

        private void DoRnto(string arg)
        {
            if (_rnfr == null) { Reply("503 请先发送 RNFR"); return; }
            string srcVp = _rnfr;
            _rnfr = null;
            string dstVp = Combine(arg.Trim());
            var src = Core.Resolve(_user, srcVp, Proto.FTP);
            var dst = Core.Resolve(_user, dstVp, Proto.FTP);
            if (src == null || src.IsRoot || dst == null || dst.IsRoot || Core.IsShareRootPath(dst)) { Reply("550 无权限或路径非法"); return; }
            if (src.Level < Perm.ReadWrite || dst.Level < Perm.ReadWrite) { Reply("550 该账号在此共享为只读权限"); return; }
            if (File.Exists(dst.FullPath) || Directory.Exists(dst.FullPath)) { Reply("550 目标已存在"); return; }
            try
            {
                if (Directory.Exists(src.FullPath)) Directory.Move(src.FullPath, dst.FullPath);
                else File.Move(src.FullPath, dst.FullPath);
                Reply("250 重命名成功");
                Logger.Log("INFO", "FTP 重命名: " + _user.Name + " " + srcVp + " -> " + dstVp);
            }
            catch (Exception ex) { Reply("550 重命名失败: " + ex.Message); }
        }
    }
}