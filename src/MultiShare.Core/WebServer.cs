using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace MultiShare
{
    /// <summary>同一端口同时提供：浏览器网页浏览 + WebDAV（可被 Windows 映射为网络驱动器）</summary>
    public class WebServer
    {
        private TcpListener _listener;
        private volatile bool _running;
        private Thread _acceptThread;

        public bool Running { get { return _running; } }

        public void Start(int port)
        {
            Start("0.0.0.0", port);
        }

        public void Start(string bindIp, int port)
        {
            if (_running) return;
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
                throw new Exception("无法在 " + NetUtil.BindText(bindIp) + ":" + port + " 上监听（本机可能没有这个 IP，或端口已被占用）：" + last.Message);
            }
            _running = true;
            _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "WEB-Accept" };
            _acceptThread.Start();
            Logger.Log("INFO", "网页 / WebDAV 服务已启动：" + NetUtil.BindText(bindIp) + ":" + port);
        }

        public void Stop()
        {
            if (!_running) return;
            _running = false;
            try { _listener.Stop(); } catch { }
            Logger.Log("INFO", "网页 / WebDAV 服务已停止");
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient c = _listener.AcceptTcpClient();
                    c.NoDelay = true;
                    c.ReceiveTimeout = 10 * 60 * 1000;
                    c.SendTimeout = 10 * 60 * 1000;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        try { new WebSession(c).Run(); }
                        catch (Exception ex) { Logger.Log("WARN", "WEB 会话异常: " + ex.Message); }
                        finally { try { c.Close(); } catch { } }
                    });
                }
                catch
                {
                    if (!_running) break;
                    Thread.Sleep(50);
                }
            }
        }
    }

    internal class WebSession
    {
        private readonly TcpClient _client;
        private NetworkStream _ns;
        private string _method = "";
        private string _rawTarget = "/";
        private string _vpath = "/";
        private bool _dirSlash;
        private readonly Dictionary<string, string> _headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private UserInfo _user;

        public WebSession(TcpClient c) { _client = c; }

        // ================= 入口 =================
        public void Run()
        {
            _ns = _client.GetStream();
            byte[] head = ReadHeaderBlock();
            if (head == null) return;
            string text = Encoding.UTF8.GetString(head);
            string[] lines = text.Split(new[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0) return;

            string[] first = lines[0].Split(' ');
            if (first.Length < 2) return;
            _method = first[0].ToUpperInvariant();
            _rawTarget = first[1];

            for (int i = 1; i < lines.Length; i++)
            {
                string ln = lines[i];
                if (ln.Length == 0) continue;
                int c = ln.IndexOf(':');
                if (c <= 0) continue;
                string k = ln.Substring(0, c).Trim();
                string v = ln.Substring(c + 1).Trim();
                _headers[k] = v;
            }

            string target = _rawTarget;
            if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                int p = target.IndexOf('/', 8);
                target = p >= 0 ? target.Substring(p) : "/";
            }
            int q = target.IndexOf('?');
            string pathPart = q >= 0 ? target.Substring(0, q) : target;
            _dirSlash = pathPart.EndsWith("/", StringComparison.Ordinal);
            _vpath = WPath.Normalize(TextUtil.UrlDecode(pathPart));

            if (string.Equals(_headers.GetValueOrDefault("Expect", ""), "100-continue", StringComparison.OrdinalIgnoreCase))
                WriteRaw("HTTP/1.1 100 Continue\r\n\r\n");

            // 认证
            if (!Auth())
            {
                var h = new Dictionary<string, string>();
                h["WWW-Authenticate"] = "Basic realm=\"多协议共享工具\", charset=\"UTF-8\"";
                h["Content-Type"] = "text/html; charset=utf-8";
                Send(401, "Unauthorized", h, Encoding.UTF8.GetBytes("<h3>401 需要登录</h3>"));
                return;
            }

            try { Dispatch(); }
            catch (Exception ex)
            {
                Logger.Log("ERROR", "WEB " + _method + " " + _vpath + " 出错: " + ex.Message);
                try { SendText(500, "Internal Server Error", "服务器内部错误: " + TextUtil.HtmlEscape(ex.Message)); } catch { }
            }
        }

        // ================= 基础 IO =================
        private byte[] ReadHeaderBlock()
        {
            var buf = new List<byte>(1024);
            var one = new byte[1];
            int state = 0;
            while (buf.Count < 65536)
            {
                int n = _ns.Read(one, 0, 1);
                if (n <= 0) return buf.Count > 0 ? buf.ToArray() : null;
                byte b = one[0];
                buf.Add(b);
                if (state == 0 && b == '\r') state = 1;
                else if (state == 1 && b == '\n') state = 2;
                else if (state == 2 && b == '\r') state = 3;
                else if (state == 3 && b == '\n') break;
                else state = 0;
            }
            return buf.ToArray();
        }

        private void WriteRaw(string s)
        {
            byte[] b = Encoding.UTF8.GetBytes(s);
            _ns.Write(b, 0, b.Length);
            _ns.Flush();
        }

        private string StatusText(int code)
        {
            switch (code)
            {
                case 200: return "OK";
                case 201: return "Created";
                case 204: return "No Content";
                case 206: return "Partial Content";
                case 207: return "Multi-Status";
                case 301: return "Moved Permanently";
                case 302: return "Found";
                case 400: return "Bad Request";
                case 401: return "Unauthorized";
                case 403: return "Forbidden";
                case 404: return "Not Found";
                case 405: return "Method Not Allowed";
                case 409: return "Conflict";
                case 412: return "Precondition Failed";
                case 416: return "Range Not Satisfiable";
                case 423: return "Locked";
                case 507: return "Insufficient Storage";
                default: return "Error";
            }
        }

        private Dictionary<string, string> BaseHeaders()
        {
            var h = new Dictionary<string, string>();
            h["Date"] = DateTime.UtcNow.ToString("r", CultureInfo.InvariantCulture);
            h["Server"] = "MultiShare/0.1";
            h["Connection"] = "close";
            h["Accept-Ranges"] = "bytes";
            h["DAV"] = "1, 2";
            h["MS-Author-Via"] = "DAV";
            h["X-Frame-Options"] = "SAMEORIGIN";
            return h;
        }

        private void Send(int code, string reason, Dictionary<string, string> headers, byte[] body)
        {
            var sb = new StringBuilder();
            sb.Append("HTTP/1.1 ").Append(code).Append(' ').Append(reason).Append("\r\n");
            var all = BaseHeaders();
            foreach (var kv in headers) all[kv.Key] = kv.Value;
            all["Content-Length"] = (body == null ? 0 : body.Length).ToString();
            foreach (var kv in all) sb.Append(kv.Key).Append(": ").Append(kv.Value).Append("\r\n");
            sb.Append("\r\n");
            byte[] head = Encoding.UTF8.GetBytes(sb.ToString());
            _ns.Write(head, 0, head.Length);
            if (body != null && body.Length > 0 && _method != "HEAD") _ns.Write(body, 0, body.Length);
            _ns.Flush();
        }

        private void SendEmpty(int code)
        {
            Send(code, StatusText(code), new Dictionary<string, string>(), null);
        }

        private void SendText(int code, string reason, string text)
        {
            var h = new Dictionary<string, string>();
            h["Content-Type"] = "text/html; charset=utf-8";
            Send(code, reason, h, Encoding.UTF8.GetBytes(text ?? ""));
        }

        private void SendRedirect(string location)
        {
            var h = new Dictionary<string, string>();
            h["Location"] = location;
            Send(302, "Found", h, Encoding.UTF8.GetBytes("<a href=\"" + TextUtil.HtmlEscape(location) + "\">跳转</a>"));
        }

        // ================= 认证 =================
        private bool Auth()
        {
            string auth;
            if (!_headers.TryGetValue("Authorization", out auth) || auth == null) return false;
            if (!auth.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase)) return false;
            byte[] raw = TextUtil.B64Decode(auth.Substring(6).Trim());
            if (raw == null) return false;
            string s = Encoding.UTF8.GetString(raw);
            int c = s.IndexOf(':');
            if (c < 0) return false;
            string name = s.Substring(0, c);
            string pw = s.Substring(c + 1);
            if (!Core.CheckLogin(name, pw)) return false;
            _user = Core.GetUserCopy(name);
            return _user != null;
        }

        // ================= 请求体 =================
        private Stream OpenBodyStream()
        {
            string te;
            if (_headers.TryGetValue("Transfer-Encoding", out te) && te != null &&
                te.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0)
                return new ChunkedStream(_ns);

            string cl;
            long len = 0;
            if (_headers.TryGetValue("Content-Length", out cl) && cl != null) long.TryParse(cl.Trim(), out len);
            return new LimitedStream(_ns, len);
        }

        private byte[] ReadBodyBytes(long maxBytes)
        {
            using (Stream s = OpenBodyStream())
            using (var ms = new MemoryStream())
            {
                byte[] buf = new byte[16384];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    ms.Write(buf, 0, n);
                    if (ms.Length > maxBytes) throw new IOException("请求体过大");
                }
                return ms.ToArray();
            }
        }

        // ================= 路由 =================
        private void Dispatch()
        {
            switch (_method)
            {
                case "OPTIONS": DoOptions(); return;
                case "PROPFIND": DoPropfind(); return;
                case "PROPPATCH": DoProppatch(); return;
                case "LOCK": DoLock(); return;
                case "UNLOCK": SendEmpty(204); return;
                case "GET": case "HEAD": DoGet(); return;
                case "PUT": DoPut(); return;
                case "DELETE": DoDelete(); return;
                case "MKCOL": DoMkcol(); return;
                case "COPY": DoCopyMove(false); return;
                case "MOVE": DoCopyMove(true); return;
                default: SendText(405, "Method Not Allowed", "<h3>405 不支持的方法</h3>"); return;
            }
        }

        private void DoOptions()
        {
            var h = new Dictionary<string, string>();
            h["Allow"] = "OPTIONS, GET, HEAD, PUT, DELETE, PROPFIND, PROPPATCH, MKCOL, COPY, MOVE, LOCK, UNLOCK";
            h["Content-Length"] = "0";
            Send(200, "OK", h, null);
        }

        // ---------- 列表 ----------
        private VfsHit Vfs() { return Core.Resolve(_user, _vpath, Proto.WEB); }

        private void DoGet()
        {
            var hit = Vfs();
            if (hit == null) { SendText(404, "Not Found", "<h3>404 没有这个共享或没有访问权限</h3>"); return; }
            if (hit.IsRoot)
            {
                SendHtml(RenderPage("/", null, _user.IsAdmin ? Perm.ReadWrite : Perm.ReadOnly));
                return;
            }
            if (Directory.Exists(hit.FullPath))
            {
                if (!_dirSlash) { SendRedirect(WPath.Encode(_vpath) + "/"); return; }
                SendHtml(RenderPage(_vpath, new DirectoryInfo(hit.FullPath), hit.Level));
                return;
            }
            if (!File.Exists(hit.FullPath)) { SendText(404, "Not Found", "<h3>404 文件不存在</h3>"); return; }
            SendFile(hit.FullPath);
        }

        private void SendFile(string path)
        {
            long total = new FileInfo(path).Length;
            long start = 0, end = total - 1;
            bool partial = false;

            string range;
            if (_headers.TryGetValue("Range", out range) && !string.IsNullOrEmpty(range) && range.StartsWith("bytes="))
            {
                string r = range.Substring(6).Trim();
                int dash = r.IndexOf('-');
                if (dash >= 0)
                {
                    string a = r.Substring(0, dash).Trim();
                    string b = r.Substring(dash + 1).Trim();
                    if (a.Length == 0 && b.Length > 0)
                    {
                        long tail;
                        if (long.TryParse(b, out tail)) { start = Math.Max(0, total - tail); end = total - 1; partial = true; }
                    }
                    else
                    {
                        if (!long.TryParse(a, out start)) start = 0;
                        if (b.Length > 0) long.TryParse(b, out end); else end = total - 1;
                        if (end >= total) end = total - 1;
                        partial = true;
                    }
                }
            }
            if (total == 0) { start = 0; end = -1; }
            if (start > end && total > 0) { SendEmpty(416); return; }

            var h = new Dictionary<string, string>();
            h["Content-Type"] = TextUtil.GuessContentType(path);
            h["Last-Modified"] = File.GetLastWriteTimeUtc(path).ToString("r", CultureInfo.InvariantCulture);
            long len = end - start + 1;
            if (len < 0) len = 0;
            h["Content-Length"] = len.ToString();
            if (partial) h["Content-Range"] = "bytes " + start + "-" + end + "/" + total;

            int code = partial ? 206 : 200;
            var sb = new StringBuilder();
            sb.Append("HTTP/1.1 ").Append(code).Append(' ').Append(StatusText(code)).Append("\r\n");
            var all = BaseHeaders();
            foreach (var kv in h) all[kv.Key] = kv.Value;
            foreach (var kv in all) sb.Append(kv.Key).Append(": ").Append(kv.Value).Append("\r\n");
            sb.Append("\r\n");
            byte[] headb = Encoding.UTF8.GetBytes(sb.ToString());
            _ns.Write(headb, 0, headb.Length);

            if (_method == "HEAD" || len == 0) { _ns.Flush(); return; }

            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                fs.Seek(start, SeekOrigin.Begin);
                byte[] buf = new byte[65536];
                long remain = len;
                while (remain > 0)
                {
                    int n = fs.Read(buf, 0, (int)Math.Min(buf.Length, remain));
                    if (n <= 0) break;
                    _ns.Write(buf, 0, n);
                    remain -= n;
                }
            }
            _ns.Flush();
        }

        private void SendHtml(string html)
        {
            var h = new Dictionary<string, string>();
            h["Content-Type"] = "text/html; charset=utf-8";
            h["Cache-Control"] = "no-cache";
            Send(200, "OK", h, Encoding.UTF8.GetBytes(html));
        }

        // ---------- 上传 ----------
        private void DoPut()
        {
            var hit = Vfs();
            if (hit == null || hit.IsRoot) { SendText(403, "Forbidden", "<h3>403 无权限或路径非法</h3>"); return; }
            if (hit.Level < Perm.ReadWrite) { SendText(403, "Forbidden", "<h3>403 该账号在此共享为只读权限</h3>"); return; }
            if (Directory.Exists(hit.FullPath)) { SendText(409, "Conflict", "<h3>409 目标是目录</h3>"); return; }
            string parent = Path.GetDirectoryName(hit.FullPath);
            if (parent == null || !Directory.Exists(parent)) { SendText(409, "Conflict", "<h3>409 上级目录不存在</h3>"); return; }

            bool existed = File.Exists(hit.FullPath);
            try
            {
                using (Stream body = OpenBodyStream())
                using (var fs = new FileStream(hit.FullPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buf = new byte[65536];
                    int n;
                    while ((n = body.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, n);
                }
            }
            catch (Exception ex)
            {
                Logger.Log("WARN", "WEB 上传失败: " + ex.Message);
                SendText(500, "Internal Server Error", "<h3>500 上传失败: " + TextUtil.HtmlEscape(ex.Message) + "</h3>");
                return;
            }
            Logger.Log("INFO", "网页上传: " + _user.Name + " -> " + _vpath);
            SendEmpty(existed ? 204 : 201);
        }

        private void DoDelete()
        {
            var hit = Vfs();
            if (hit == null || hit.IsRoot) { SendText(403, "Forbidden", "<h3>403 无权限或路径非法</h3>"); return; }
            if (hit.Level < Perm.ReadWrite) { SendText(403, "Forbidden", "<h3>403 只读权限，不能删除</h3>"); return; }
            if (Core.IsShareRootPath(hit)) { SendText(403, "Forbidden", "<h3>403 不能删除共享根目录</h3>"); return; }
            try
            {
                if (Directory.Exists(hit.FullPath)) Directory.Delete(hit.FullPath, true);
                else if (File.Exists(hit.FullPath)) File.Delete(hit.FullPath);
                else { SendEmpty(404); return; }
                Logger.Log("INFO", "网页删除: " + _user.Name + " x " + _vpath);
                SendEmpty(204);
            }
            catch (Exception ex) { SendText(500, "Internal Server Error", "<h3>删除失败: " + TextUtil.HtmlEscape(ex.Message) + "</h3>"); }
        }

        private void DoMkcol()
        {
            var hit = Vfs();
            if (hit == null || hit.IsRoot) { SendText(403, "Forbidden", "<h3>403 无权限或路径非法</h3>"); return; }
            if (hit.Level < Perm.ReadWrite) { SendText(403, "Forbidden", "<h3>403 只读权限，不能新建目录</h3>"); return; }
            if (Directory.Exists(hit.FullPath) || File.Exists(hit.FullPath)) { SendEmpty(405); return; }
            string parent = Path.GetDirectoryName(hit.FullPath);
            if (parent == null || !Directory.Exists(parent)) { SendEmpty(409); return; }
            try
            {
                Directory.CreateDirectory(hit.FullPath);
                Logger.Log("INFO", "网页新建目录: " + _user.Name + " + " + _vpath);
                SendEmpty(201);
            }
            catch (Exception ex) { SendText(500, "Internal Server Error", "<h3>新建目录失败: " + TextUtil.HtmlEscape(ex.Message) + "</h3>"); }
        }

        private void DoCopyMove(bool isMove)
        {
            string dest;
            if (!_headers.TryGetValue("Destination", out dest) || string.IsNullOrEmpty(dest)) { SendEmpty(400); return; }
            if (dest.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || dest.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                int p = dest.IndexOf('/', 8);
                dest = p >= 0 ? dest.Substring(p) : "/";
            }
            int q = dest.IndexOf('?');
            if (q >= 0) dest = dest.Substring(0, q);
            string dstVp = WPath.Normalize(TextUtil.UrlDecode(dest));

            var src = Vfs();
            var dst = Core.Resolve(_user, dstVp, Proto.WEB);
            if (src == null || src.IsRoot || dst == null || dst.IsRoot || Core.IsShareRootPath(dst)) { SendEmpty(403); return; }
            if (src.Level < Perm.ReadWrite || dst.Level < Perm.ReadWrite) { SendEmpty(403); return; }
            if (!File.Exists(src.FullPath) && !Directory.Exists(src.FullPath)) { SendEmpty(404); return; }
            if (File.Exists(dst.FullPath) || Directory.Exists(dst.FullPath)) { SendEmpty(412); return; }

            bool isDir = Directory.Exists(src.FullPath);
            try
            {
                if (isDir)
                {
                    if (isMove) Directory.Move(src.FullPath, dst.FullPath);
                    else CopyDir(src.FullPath, dst.FullPath);
                }
                else
                {
                    if (isMove) File.Move(src.FullPath, dst.FullPath);
                    else File.Copy(src.FullPath, dst.FullPath);
                }
                Logger.Log("INFO", (isMove ? "网页重命名: " : "网页复制: ") + _user.Name + " " + _vpath + " -> " + dstVp);
                SendEmpty(201);
            }
            catch (Exception ex) { SendText(500, "Internal Server Error", "<h3>操作失败: " + TextUtil.HtmlEscape(ex.Message) + "</h3>"); }
        }

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)));
            foreach (var d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        // ================= WebDAV =================
        private void DoPropfind()
        {
            var hit = Vfs();
            if (hit == null) { SendText(404, "Not Found", "<h3>404 没有这个共享或没有访问权限</h3>"); return; }

            string depth;
            _headers.TryGetValue("Depth", out depth);
            bool deep = !(depth == null || depth == "0");

            var items = new List<DavItem>();
            if (hit.IsRoot)
            {
                items.Add(new DavItem { VPath = "/", IsDir = true });
                if (deep)
                {
                    List<Share> shares;
                    lock (Core.SyncRoot) shares = Core.GetVisibleSharesNoLock(_user, Proto.WEB);
                    foreach (var sh in shares)
                        items.Add(new DavItem { VPath = "/" + sh.Name + "/", IsDir = true, Name = sh.Name });
                }
            }
            else if (!Directory.Exists(hit.FullPath) && !File.Exists(hit.FullPath))
            {
                SendEmpty(404);
                return;
            }
            else
            {
                var fd = new DirectoryInfo(hit.FullPath);
                string normBase = _vpath == "/" ? "/" : _vpath;
                if (!normBase.EndsWith("/")) normBase += "/";
                items.Add(new DavItem
                {
                    VPath = normBase,
                    IsDir = Directory.Exists(hit.FullPath),
                    FullPath = hit.FullPath,
                    Name = Core.IsShareRootPath(hit) ? hit.Share.Name : fd.Name,
                    Modified = fd.LastWriteTimeUtc
                });
                if (deep && Directory.Exists(hit.FullPath))
                {
                    foreach (var e in fd.EnumerateFileSystemInfos())
                    {
                        var sub = e is DirectoryInfo;
                        items.Add(new DavItem
                        {
                            VPath = normBase + e.Name + (sub ? "/" : ""),
                            IsDir = sub,
                            FullPath = e.FullName,
                            Name = e.Name,
                            Modified = e.LastWriteTimeUtc,
                            Size = sub ? 0 : ((FileInfo)e).Length
                        });
                    }
                }
            }

            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n");
            sb.Append("<D:multistatus xmlns:D=\"DAV:\">\r\n");
            foreach (var it in items)
            {
                string href = WPath.Encode(it.VPath);
                DateTime created = it.Modified;
                if (!string.IsNullOrEmpty(it.FullPath) && (Directory.Exists(it.FullPath) || File.Exists(it.FullPath)))
                    created = Directory.Exists(it.FullPath) ? Directory.GetCreationTimeUtc(it.FullPath) : File.GetCreationTimeUtc(it.FullPath);

                sb.Append("  <D:response>\r\n");
                sb.Append("    <D:href>").Append(TextUtil.XmlEscape(href)).Append("</D:href>\r\n");
                sb.Append("    <D:propstat><D:prop>\r\n");
                sb.Append("      <D:displayname>").Append(TextUtil.XmlEscape(it.Name ?? "")).Append("</D:displayname>\r\n");
                sb.Append("      <D:creationdate>").Append(created.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)).Append("</D:creationdate>\r\n");
                sb.Append("      <D:getlastmodified>").Append(it.Modified.ToString("r", CultureInfo.InvariantCulture)).Append("</D:getlastmodified>\r\n");
                if (it.IsDir)
                {
                    sb.Append("      <D:resourcetype><D:collection/></D:resourcetype>\r\n");
                }
                else
                {
                    sb.Append("      <D:resourcetype/>\r\n");
                    sb.Append("      <D:getcontentlength>").Append(it.Size).Append("</D:getcontentlength>\r\n");
                    sb.Append("      <D:getcontenttype>").Append(TextUtil.XmlEscape(TextUtil.GuessContentType(it.Name ?? ""))).Append("</D:getcontenttype>\r\n");
                }
                sb.Append("      <D:supportedlock><D:lockentry><D:lockscope><D:exclusive/></D:lockscope><D:locktype><D:write/></D:locktype></D:lockentry></D:supportedlock>\r\n");
                sb.Append("      <D:lockdiscovery/>\r\n");
                sb.Append("    </D:prop><D:status>HTTP/1.1 200 OK</D:status></D:propstat>\r\n");
                sb.Append("  </D:response>\r\n");
            }
            sb.Append("</D:multistatus>");

            var h = new Dictionary<string, string>();
            h["Content-Type"] = "application/xml; charset=utf-8";
            Send(207, "Multi-Status", h, Encoding.UTF8.GetBytes(sb.ToString()));
        }

        private void DoProppatch()
        {
            ReadBodyBytes(1024 * 1024);
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n");
            sb.Append("<D:multistatus xmlns:D=\"DAV:\"><D:response><D:href>")
              .Append(TextUtil.XmlEscape(WPath.Encode(_vpath))).Append("</D:href>");
            sb.Append("<D:propstat><D:prop/><D:status>HTTP/1.1 200 OK</D:status></D:propstat></D:response></D:multistatus>");
            var h = new Dictionary<string, string>();
            h["Content-Type"] = "application/xml; charset=utf-8";
            Send(207, "Multi-Status", h, Encoding.UTF8.GetBytes(sb.ToString()));
        }

        private void DoLock()
        {
            ReadBodyBytes(1024 * 1024);
            string token = "opaquelocktoken:" + Guid.NewGuid().ToString("D");
            var h = new Dictionary<string, string>();
            h["Content-Type"] = "application/xml; charset=utf-8";
            h["Lock-Token"] = "<" + token + ">";
            string body = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                "<D:prop xmlns:D=\"DAV:\"><D:lockdiscovery><D:activelock>" +
                "<D:locktype><D:write/></D:locktype>" +
                "<D:lockscope><D:exclusive/></D:lockscope>" +
                "<D:depth>infinity</D:depth>" +
                "<D:timeout>Second-3600</D:timeout>" +
                "<D:locktoken><D:href>" + token + "</D:href></D:locktoken>" +
                "</D:activelock></D:lockdiscovery></D:prop>";
            Send(200, "OK", h, Encoding.UTF8.GetBytes(body));
        }

        // ================= 网页界面 =================
        private class DavItem
        {
            public string VPath;
            public string FullPath;
            public string Name;
            public bool IsDir;
            public long Size;
            public DateTime Modified;
        }

        private string RenderPage(string vpath, DirectoryInfo dir, int level)
        {
            var sb = new StringBuilder();
            bool isRoot = dir == null;
            string title = isRoot ? "全部共享" : (dir.Name.Length > 0 ? dir.Name : "共享");

            sb.Append("<!DOCTYPE html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\">");
            sb.Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
            sb.Append("<title>").Append(TextUtil.HtmlEscape(title)).Append(" - 多协议共享工具</title>");
            sb.Append("<style>");
            sb.Append("*{box-sizing:border-box}body{margin:0;font-family:'Microsoft YaHei UI','Segoe UI',sans-serif;background:#f5f6f8;color:#24292f}");
            sb.Append("header{background:#1f6feb;color:#fff;padding:14px 20px;font-size:16px;display:flex;justify-content:space-between;align-items:center}");
            sb.Append("header .u{font-size:13px;opacity:.9}");
            sb.Append(".wrap{max-width:1080px;margin:0 auto;padding:18px}");
            sb.Append(".crumb{margin-bottom:14px;font-size:14px}.crumb a{color:#1f6feb;text-decoration:none}.crumb a:hover{text-decoration:underline}.crumb span{color:#8b949e}");
            sb.Append(".bar{display:flex;gap:10px;flex-wrap:wrap;margin-bottom:14px}");
            sb.Append(".btn{border:1px solid #d0d7de;background:#fff;border-radius:6px;padding:7px 14px;font-size:13px;cursor:pointer;color:#24292f}");
            sb.Append(".btn:hover{background:#f3f4f6}.btn.primary{background:#1f6feb;border-color:#1f6feb;color:#fff}.btn.primary:hover{background:#1a5fd0}");
            sb.Append(".btn.danger{color:#c62828;border-color:#f0c0c0}");
            sb.Append("table{width:100%;border-collapse:collapse;background:#fff;border:1px solid #e1e4e8;border-radius:8px;overflow:hidden}");
            sb.Append("th,td{padding:10px 12px;text-align:left;font-size:14px;border-bottom:1px solid #eef0f3}");
            sb.Append("th{background:#fafbfc;color:#57606a;font-weight:600;font-size:13px}");
            sb.Append("tr:last-child td{border-bottom:none}tr:hover td{background:#fafbfc}");
            sb.Append("td a{color:#0969da;text-decoration:none}td a:hover{text-decoration:underline}");
            sb.Append(".ico{display:inline-block;width:20px;text-align:center;margin-right:6px}");
            sb.Append(".muted{color:#8b949e;font-size:13px}.empty{padding:36px;text-align:center;color:#8b949e}");
            sb.Append(".tag{font-size:11px;background:#eaf3ff;color:#1f6feb;border-radius:4px;padding:2px 6px;margin-left:8px}");
            sb.Append("footer{text-align:center;color:#8b949e;font-size:12px;padding:24px 0}");
            sb.Append(".op a{margin-right:10px;font-size:13px}.op a.d{color:#c62828}");
            sb.Append("#prog{display:none;margin-bottom:12px;background:#fff;border:1px solid #e1e4e8;border-radius:6px;padding:10px;font-size:13px}");
            sb.Append("</style></head><body>");
            sb.Append("<header><div>多协议共享工具</div><div class=\"u\">").Append(TextUtil.HtmlEscape(_user.Name)).Append(" · ").Append(level >= Perm.ReadWrite ? "读写" : "只读").Append("</div></header>");
            sb.Append("<div class=\"wrap\">");

            // 面包屑
            sb.Append("<div class=\"crumb\">");
            sb.Append("<a href=\"/\">全部共享</a>");
            string[] segs = WPath.Segments(vpath);
            string acc = "";
            for (int i = 0; i < segs.Length; i++)
            {
                acc += "/" + segs[i];
                sb.Append(" <span>/</span> ");
                if (i == segs.Length - 1) sb.Append("<b>").Append(TextUtil.HtmlEscape(segs[i])).Append("</b>");
                else sb.Append("<a href=\"").Append(TextUtil.HtmlEscape(WPath.Encode(acc))).Append("/\">").Append(TextUtil.HtmlEscape(segs[i])).Append("</a>");
            }
            sb.Append("</div>");

            // 工具条
            string baseUrl = TextUtil.HtmlEscape(WPath.Encode(vpath.EndsWith("/") ? vpath : vpath + "/"));
            sb.Append("<div class=\"bar\">");
            if (level >= Perm.ReadWrite && !isRoot)
            {
                sb.Append("<button class=\"btn primary\" onclick=\"pick()\">上传文件</button>");
                sb.Append("<input id=\"file\" type=\"file\" multiple style=\"display:none\" onchange=\"upload(this.files)\">");
                sb.Append("<button class=\"btn\" onclick=\"mkdir()\">新建文件夹</button>");
            }
            sb.Append("<button class=\"btn\" onclick=\"location.reload()\">刷新</button>");
            sb.Append("</div>");
            sb.Append("<div id=\"prog\"></div>");

            // 列表
            sb.Append("<table><thead><tr><th style=\"width:55%\">名称</th><th>大小</th><th>修改时间</th><th style=\"width:150px\">操作</th></tr></thead><tbody>");

            if (isRoot)
            {
                List<Share> shares;
                lock (Core.SyncRoot) shares = Core.GetVisibleSharesNoLock(_user, Proto.WEB);
                if (shares.Count == 0)
                    sb.Append("<tr><td colspan=\"4\" class=\"empty\">当前账号没有可访问的共享</td></tr>");
                foreach (var sh in shares)
                {
                    int lv = Core.GetPerm(_user, sh.Name);
                    sb.Append("<tr><td><span class=\"ico\">📁</span><a href=\"/").Append(TextUtil.HtmlEscape(WPath.Encode("/" + sh.Name) .TrimStart('/'))).Append("/\">")
                      .Append(TextUtil.HtmlEscape(sh.Name)).Append("</a>");
                    if (!string.IsNullOrEmpty(sh.Comment)) sb.Append("<span class=\"muted\"> · ").Append(TextUtil.HtmlEscape(sh.Comment)).Append("</span>");
                    sb.Append("<span class=\"tag\">").Append(lv >= Perm.ReadWrite ? "读写" : "只读").Append("</span></td>");
                    sb.Append("<td class=\"muted\">—</td><td class=\"muted\">—</td><td class=\"op\"><a href=\"/").Append(TextUtil.HtmlEscape(WPath.Encode("/" + sh.Name).TrimStart('/'))).Append("/\">打开</a></td></tr>");
                }
            }
            else
            {
                if (vpath != "/")
                {
                    string up = vpath.Remove(vpath.LastIndexOf('/'));
                    if (up.Length == 0) up = "/";
                    sb.Append("<tr><td><span class=\"ico\">↩</span><a href=\"").Append(TextUtil.HtmlEscape(WPath.Encode(up))).Append(up == "/" ? "" : "/").Append("\">返回上一级</a></td><td class=\"muted\">—</td><td class=\"muted\">—</td><td class=\"op\"></td></tr>");
                }

                var dirs = new List<FileSystemInfo>();
                var files = new List<FileSystemInfo>();
                foreach (var e in dir.EnumerateFileSystemInfos())
                {
                    if (e is DirectoryInfo) dirs.Add(e); else files.Add(e);
                }
                dirs.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
                files.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

                if (dirs.Count + files.Count == 0)
                    sb.Append("<tr><td colspan=\"4\" class=\"empty\">这个文件夹是空的</td></tr>");

                foreach (var d in dirs)
                {
                    string u = WPath.Encode(vpath.EndsWith("/") ? vpath + d.Name : vpath + "/" + d.Name);
                    sb.Append("<tr><td><span class=\"ico\">📁</span><a href=\"").Append(TextUtil.HtmlEscape(u)).Append("/\">").Append(TextUtil.HtmlEscape(d.Name)).Append("</a></td>");
                    sb.Append("<td class=\"muted\">—</td><td class=\"muted\">").Append(d.LastWriteTime.ToString("yyyy-MM-dd HH:mm")).Append("</td>");
                    sb.Append("<td class=\"op\">");
                    if (level >= Perm.ReadWrite)
                        sb.Append("<a href=\"javascript:void(0)\" onclick=\"rename('").Append(TextUtil.HtmlEscape(u)).Append("/','").Append(TextUtil.HtmlEscape(TextUtil.HtmlEscape(d.Name))).Append("')\">重命名</a>")
                          .Append("<a class=\"d\" href=\"javascript:void(0)\" onclick=\"del('").Append(TextUtil.HtmlEscape(u)).Append("/')\">删除</a>");
                    sb.Append("</td></tr>");
                }

                foreach (var f in files)
                {
                    long size = ((FileInfo)f).Length;
                    string u = WPath.Encode(vpath.EndsWith("/") ? vpath + f.Name : vpath + "/" + f.Name);
                    sb.Append("<tr><td><span class=\"ico\">").Append(Icon(f.Name)).Append("</span><a href=\"").Append(TextUtil.HtmlEscape(u)).Append("\" target=\"_blank\">").Append(TextUtil.HtmlEscape(f.Name)).Append("</a></td>");
                    sb.Append("<td class=\"muted\">").Append(TextUtil.HumanSize(size)).Append("</td>");
                    sb.Append("<td class=\"muted\">").Append(f.LastWriteTime.ToString("yyyy-MM-dd HH:mm")).Append("</td>");
                    sb.Append("<td class=\"op\"><a href=\"").Append(TextUtil.HtmlEscape(u)).Append("\" download>下载</a>");
                    if (level >= Perm.ReadWrite)
                        sb.Append("<a href=\"javascript:void(0)\" onclick=\"rename('").Append(TextUtil.HtmlEscape(u)).Append("','").Append(TextUtil.HtmlEscape(TextUtil.HtmlEscape(f.Name))).Append("')\">重命名</a>")
                          .Append("<a class=\"d\" href=\"javascript:void(0)\" onclick=\"del('").Append(TextUtil.HtmlEscape(u)).Append("')\">删除</a>");
                    sb.Append("</td></tr>");
                }
            }

            sb.Append("</tbody></table>");
            sb.Append("<footer>可用 FTP、WebDAV 访问同一批文件 · 端口与账号在客户端程序里管理</footer>");
            sb.Append("</div>");

            // 脚本
            sb.Append("<script>");
            sb.Append("const BASE=").Append("\"").Append(baseUrl).Append("\";");
            sb.Append("function pick(){document.getElementById('file').click()}");
            sb.Append("function say(t){const p=document.getElementById('prog');p.style.display='block';p.textContent=t}");
            sb.Append("async function upload(files){if(!files||!files.length)return;");
            sb.Append("for(let i=0;i<files.length;i++){say('正在上传 ('+(i+1)+'/'+files.length+')：'+files[i].name);");
            sb.Append("const r=await fetch(BASE+encodeURIComponent(files[i].name),{method:'PUT',body:files[i]});");
            sb.Append("if(!r.ok){alert('上传失败：'+files[i].name+'\\n状态码 '+r.status);return}}");
            sb.Append("location.reload()}");
            sb.Append("async function mkdir(){const n=prompt('新建文件夹名称');if(!n)return;");
            sb.Append("const r=await fetch(BASE+encodeURIComponent(n),{method:'MKCOL'});");
            sb.Append("if(r.ok||r.status===405)location.reload();else alert('新建失败，状态码 '+r.status)}");
            sb.Append("async function del(u){if(!confirm('确定删除？删除后不可恢复'))return;");
            sb.Append("const r=await fetch(u,{method:'DELETE'});");
            sb.Append("if(r.ok||r.status===204)location.reload();else alert('删除失败，状态码 '+r.status)}");
            sb.Append("async function rename(u,old){const n=prompt('新的名称',old);if(!n||n===old)return;");
            sb.Append("const dir=BASE;const dst=new URL(dir+encodeURIComponent(n),location.origin).href;");
            sb.Append("const r=await fetch(u,{method:'MOVE',headers:{'Destination':dst}});");
            sb.Append("if(r.ok)location.reload();else alert('重命名失败，状态码 '+r.status)}");
            sb.Append("</script></body></html>");
            return sb.ToString();
        }

        private static string Icon(string name)
        {
            string ext = (Path.GetExtension(name) ?? "").ToLowerInvariant();
            switch (ext)
            {
                case ".jpg": case ".jpeg": case ".png": case ".gif": case ".bmp": case ".webp": case ".svg": return "🖼";
                case ".mp4": case ".mkv": case ".avi": case ".mov": case ".webm": return "🎬";
                case ".mp3": case ".wav": case ".flac": case ".m4a": return "🎵";
                case ".zip": case ".rar": case ".7z": case ".tar": case ".gz": return "🗜";
                case ".pdf": return "📕";
                case ".doc": case ".docx": return "📘";
                case ".xls": case ".xlsx": case ".csv": return "📗";
                case ".ppt": case ".pptx": return "📙";
                case ".txt": case ".md": case ".log": return "📄";
                case ".exe": case ".msi": case ".apk": return "⚙";
                default: return "📃";
            }
        }
    }

    /// <summary>只读取指定长度的流</summary>
    internal class LimitedStream : Stream
    {
        private readonly Stream _inner;
        private long _remain;
        public LimitedStream(Stream inner, long length) { _inner = inner; _remain = length; }
        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { return _remain; } }
        public override long Position { get { return 0; } set { } }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_remain <= 0) return 0;
            int want = (int)Math.Min(count, _remain);
            int n = _inner.Read(buffer, offset, want);
            if (n > 0) _remain -= n;
            return n;
        }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
    }

    /// <summary>分块传输编码（chunked）解码流</summary>
    internal class ChunkedStream : Stream
    {
        private readonly Stream _inner;
        private long _chunkRemain;
        private bool _done;

        public ChunkedStream(Stream inner) { _inner = inner; }
        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { return 0; } }
        public override long Position { get { return 0; } set { } }
        public override void Flush() { }

        private string ReadLine()
        {
            var sb = new StringBuilder();
            while (true)
            {
                int b = _inner.ReadByte();
                if (b < 0) return sb.Length > 0 ? sb.ToString() : null;
                if (b == '\r') continue;
                if (b == '\n') return sb.ToString();
                sb.Append((char)b);
                if (sb.Length > 4096) return sb.ToString();
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_done) return 0;
            if (_chunkRemain == 0)
            {
                string line = ReadLine();
                if (line == null) { _done = true; return 0; }
                line = line.Trim();
                int semi = line.IndexOf(';');
                if (semi >= 0) line = line.Substring(0, semi);
                long size;
                if (!long.TryParse(line, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out size) || size < 0)
                { _done = true; return 0; }
                if (size == 0)
                {
                    // 读取尾部空行
                    while (true)
                    {
                        string t = ReadLine();
                        if (string.IsNullOrEmpty(t)) break;
                    }
                    _done = true;
                    return 0;
                }
                _chunkRemain = size;
            }
            int want = (int)Math.Min(count, _chunkRemain);
            int n = _inner.Read(buffer, offset, want);
            if (n <= 0) { _done = true; return 0; }
            _chunkRemain -= n;
            if (_chunkRemain == 0) ReadLine();
            return n;
        }

        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
    }
}