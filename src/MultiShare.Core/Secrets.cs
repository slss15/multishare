using System;
using System.Text;

namespace MultiShare
{
    /// <summary>密码保护抽象：Windows 端用 DPAPI 实现，其他平台可用内置混淆实现</summary>
    public interface ISecretProtector
    {
        string Protect(string plain);
        string Unprotect(string stored);
    }

    public static class Secrets
    {
        public static ISecretProtector Protector = new FallbackProtector();
    }

    /// <summary>
    /// 无 DPAPI 时的兜底：先做简单异或混淆再 Base64，仅防止配置文件里出现明文。
    /// </summary>
    public class FallbackProtector : ISecretProtector
    {
        private static readonly byte[] Key = { 0x4D, 0x75, 0x6C, 0x74, 0x69, 0x53, 0x68, 0x61, 0x72, 0x65, 0x21, 0x40 };

        public string Protect(string plain)
        {
            byte[] data = Encoding.UTF8.GetBytes(plain ?? "");
            for (int i = 0; i < data.Length; i++) data[i] = (byte)(data[i] ^ Key[i % Key.Length]);
            return "b64:" + Convert.ToBase64String(data);
        }

        public string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return null;
            if (!stored.StartsWith("b64:")) return null;
            try
            {
                byte[] data = Convert.FromBase64String(stored.Substring(4));
                for (int i = 0; i < data.Length; i++) data[i] = (byte)(data[i] ^ Key[i % Key.Length]);
                return Encoding.UTF8.GetString(data);
            }
            catch { return null; }
        }
    }
}