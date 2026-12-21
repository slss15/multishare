using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace MultiShare
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Secrets.Protector = new DpapiProtector();
            Core.Init(AppContext.BaseDirectory);
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    /// <summary>Windows 数据保护 API：密码以当前用户身份加密存储，配置文件被拷走也读不出明文</summary>
    public class DpapiProtector : ISecretProtector
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct DATA_BLOB
        {
            public int cbData;
            public IntPtr pbData;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(ref DATA_BLOB pDataIn, string szDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DATA_BLOB pDataOut);

        [DllImport("crypt32.dll", SetLastError = true)]
        private static extern bool CryptUnprotectData(ref DATA_BLOB pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DATA_BLOB pDataOut);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        private const int CRYPTPROTECT_UI_FORBIDDEN = 1;

        public string Protect(string plain)
        {
            byte[] data = Encoding.Unicode.GetBytes(plain ?? "");
            GCHandle h = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                DATA_BLOB inb = new DATA_BLOB { cbData = data.Length, pbData = h.AddrOfPinnedObject() };
                DATA_BLOB outb;
                if (!CryptProtectData(ref inb, "MultiShare", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out outb))
                    throw new Exception("CryptProtectData 失败: " + Marshal.GetLastWin32Error());
                try
                {
                    byte[] outData = new byte[outb.cbData];
                    Marshal.Copy(outb.pbData, outData, 0, outb.cbData);
                    return Hex.Encode(outData);
                }
                finally { LocalFree(outb.pbData); }
            }
            finally { h.Free(); }
        }

        public string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return null;
            if (stored.StartsWith("b64:")) return new FallbackProtector().Unprotect(stored);
            byte[] data = Hex.Decode(stored);
            if (data.Length == 0) return null;
            GCHandle h = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                DATA_BLOB inb = new DATA_BLOB { cbData = data.Length, pbData = h.AddrOfPinnedObject() };
                DATA_BLOB outb;
                if (!CryptUnprotectData(ref inb, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out outb))
                    return null;
                try
                {
                    byte[] outData = new byte[outb.cbData];
                    Marshal.Copy(outb.pbData, outData, 0, outb.cbData);
                    return Encoding.Unicode.GetString(outData);
                }
                finally { LocalFree(outb.pbData); }
            }
            finally { h.Free(); }
        }
    }

    /// <summary>服务实例的统一入口</summary>
    public static class Host
    {
        public static readonly FtpServer Ftp = new FtpServer();
        public static readonly WebServer Web = new WebServer();

        public static bool AnyRunning { get { return Ftp.Running || Web.Running; } }

        /// <summary>单独启动 FTP；已在运行则直接返回 null</summary>
        public static string StartFtp(string bindIp, int port)
        {
            if (Ftp.Running) return null;
            try
            {
                Ftp.Start(bindIp, port);
                return null;
            }
            catch (Exception ex)
            {
                Logger.Log("ERROR", "FTP 启动失败: " + ex.Message);
                return "FTP 启动失败：" + ex.Message;
            }
        }

        public static void StopFtp()
        {
            try
            {
                if (!Ftp.Running) return;
                Ftp.Stop();
                Logger.Log("INFO", "FTP 服务已停止");
            }
            catch (Exception ex) { Logger.Log("WARN", "停止 FTP 失败: " + ex.Message); }
        }

        /// <summary>单独启动网页 / WebDAV；已在运行则直接返回 null</summary>
        public static string StartWeb(string bindIp, int port)
        {
            if (Web.Running) return null;
            try
            {
                Web.Start(bindIp, port);
                return null;
            }
            catch (Exception ex)
            {
                Logger.Log("ERROR", "网页服务启动失败: " + ex.Message);
                return "网页服务启动失败：" + ex.Message;
            }
        }

        public static void StopWeb()
        {
            try
            {
                if (!Web.Running) return;
                Web.Stop();
                Logger.Log("INFO", "网页/WebDAV 服务已停止");
            }
            catch (Exception ex) { Logger.Log("WARN", "停止网页服务失败: " + ex.Message); }
        }

        public static string Start(string ftpIp, int ftpPort, string webIp, int httpPort)
        {
            var errs = new System.Collections.Generic.List<string>();
            string e1 = StartFtp(ftpIp, ftpPort);
            if (e1 != null) errs.Add(e1);
            string e2 = StartWeb(webIp, httpPort);
            if (e2 != null) errs.Add(e2);
            return errs.Count == 0 ? null : string.Join("\r\n", errs.ToArray());
        }

        public static void Stop()
        {
            StopFtp();
            StopWeb();
        }
    }

    /// <summary>开机自启（写 HKCU 的 Run 项，不需要管理员权限）</summary>
    public static class StartupHelper
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "MultiShare";

        public static bool IsEnabled()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue(ValueName) != null;
            }
            catch { return false; }
        }

        public static void Set(bool on)
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (k == null) return;
                    if (on) k.SetValue(ValueName, "\"" + System.Windows.Forms.Application.ExecutablePath + "\"");
                    else k.DeleteValue(ValueName, false);
                }
            }
            catch (Exception ex) { Logger.Log("WARN", "设置开机自启失败: " + ex.Message); }
        }
    }

    public static class AdminCheck
    {
        public static bool IsAdmin()
        {
            try
            {
                using (var id = System.Security.Principal.WindowsIdentity.GetCurrent())
                    return new System.Security.Principal.WindowsPrincipal(id)
                        .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }
    }
}