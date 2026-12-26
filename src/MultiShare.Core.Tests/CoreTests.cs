using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using Xunit;

namespace MultiShare.Tests
{
    [Collection("CoreState")]
    public class CoreTests : IDisposable
    {
        private readonly string _tempRoot;

        public CoreTests()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "multishare_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
            AppPaths.Init(_tempRoot);
            LoginGuard.Reset();
            lock (Core.SyncRoot)
            {
                Core.Data = new ConfigData();
            }
        }

        public void Dispose()
        {
            LoginGuard.Reset();
            try { Directory.Delete(_tempRoot, true); } catch { }
        }

        [Theory]
        [InlineData("/", "/")]
        [InlineData("", "/")]
        [InlineData("/a/b/c", "/a/b/c")]
        [InlineData("/a/../b/./c", "/b/c")]
        [InlineData("\\a\\b\\..", "/a")]
        [InlineData("/../../etc/passwd", "/etc/passwd")]
        public void WPath_Normalize_HandlesDotsAndSlashes(string input, string expected)
        {
            Assert.Equal(expected, WPath.Normalize(input));
        }

        [Fact]
        public void Core_Resolve_EnforcesPermissionsAndPreventsTraversal()
        {
            string shareDir = Path.Combine(_tempRoot, "docs");
            Directory.CreateDirectory(shareDir);

            var user = new UserInfo
            {
                Name = "alice",
                Enabled = true,
                IsAdmin = false,
                Perms = new List<PermEntry> { new PermEntry { Share = "docs", Level = Perm.ReadOnly } }
            };

            lock (Core.SyncRoot)
            {
                Core.Data.Shares.Add(new Share { Name = "docs", Path = shareDir, Protos = Proto.WEB | Proto.FTP, Enabled = true });
                Core.Data.Shares.Add(new Share { Name = "secret", Path = shareDir, Protos = Proto.WEB, Enabled = true });
                Core.Data.Users.Add(user);
            }

            var hit = Core.Resolve(user, "/docs/sub/file.txt", Proto.WEB);
            Assert.NotNull(hit);
            Assert.Equal(Perm.ReadOnly, hit.Level);
            Assert.Equal(Path.Combine(shareDir, "sub", "file.txt"), hit.FullPath);

            // 未授权共享
            Assert.Null(Core.Resolve(user, "/secret/file.txt", Proto.WEB));
            // 未开启协议
            Assert.Null(Core.Resolve(user, "/docs/file.txt", Proto.SMB));
            // 含盘符冒号
            Assert.Null(Core.Resolve(user, "/docs/C:/Windows", Proto.WEB));
            // 根目录
            var rootHit = Core.Resolve(user, "/", Proto.WEB);
            Assert.NotNull(rootHit);
            Assert.True(rootHit.IsRoot);
        }

        [Fact]
        public void Core_ApplyShareEdit_And_NormalizePerms_MigrateAndClean()
        {
            string shareDir = Path.Combine(_tempRoot, "s1");
            Directory.CreateDirectory(shareDir);

            lock (Core.SyncRoot)
            {
                Core.Data.Shares.Add(new Share { Name = "OldName", Path = shareDir, Protos = Proto.SMB | Proto.WEB, Enabled = true });
                Core.Data.Settings.SmbClosed.Add("OldName");
                Core.Data.Users.Add(new UserInfo
                {
                    Name = "bob",
                    Perms = new List<PermEntry>
                    {
                        new PermEntry { Share = "OldName", Level = Perm.ReadWrite },
                        new PermEntry { Share = "OldName", Level = Perm.ReadOnly }, // 重复项
                        new PermEntry { Share = "GhostShare", Level = Perm.ReadOnly } // 孤儿项
                    }
                });
            }

            int moved;
            bool ok = Core.ApplyShareEdit("OldName", new Share { Name = "NewName", Path = shareDir, Protos = Proto.WEB, Enabled = true }, out moved);
            Assert.True(ok);
            Assert.Equal(2, moved);

            var bob = Core.GetUserCopy("bob");
            Assert.Single(bob.Perms);
            Assert.Equal("NewName", bob.Perms[0].Share);
            Assert.Equal(Perm.ReadWrite, bob.Perms[0].Level);
            Assert.Contains("NewName", Core.Data.Settings.SmbClosed);

            int cleared = Core.DeleteShare("NewName");
            Assert.Equal(1, cleared);
            Assert.Empty(Core.GetUserCopy("bob").Perms);
        }

        [Fact]
        public void LoginGuard_BlocksAfterThresholdAndResetsOnSuccess()
        {
            int oldMax = LoginGuard.MaxFailures;
            int oldLock = LoginGuard.LockSeconds;
            try
            {
                LoginGuard.MaxFailures = 3;
                LoginGuard.LockSeconds = 30;
                LoginGuard.Reset();

                string ip = "192.168.1.99";
                int remain;
                Assert.False(LoginGuard.IsBlocked(ip, out remain));
                Assert.False(LoginGuard.RecordFailure(ip));
                Assert.False(LoginGuard.RecordFailure(ip));
                Assert.True(LoginGuard.RecordFailure(ip));
                Assert.True(LoginGuard.IsBlocked(ip, out remain));
                Assert.True(remain > 0);

                LoginGuard.RecordSuccess(ip);
                Assert.False(LoginGuard.IsBlocked(ip, out remain));
            }
            finally
            {
                LoginGuard.MaxFailures = oldMax;
                LoginGuard.LockSeconds = oldLock;
                LoginGuard.Reset();
            }
        }

        [Fact]
        public void TlsCert_CreateSelfSigned_HasPrivateKey()
        {
            using (var cert = TlsCert.CreateSelfSigned())
            {
                Assert.True(cert.HasPrivateKey);
                Assert.True(cert.NotAfter > DateTime.UtcNow.AddYears(1));
            }
        }
    }
}
