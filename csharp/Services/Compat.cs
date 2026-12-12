// Lớp tương thích cho bản Win7 SP1 (.NET Framework 4.8): bù các API chỉ có trên .NET hiện đại.
using System.Diagnostics;
using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Modes;
using Org.BouncyCastle.Crypto.Parameters;

namespace ClaudeUsageTracker.Services
{
    internal static class Compat
    {
        public static string? ProcessPath
        {
            get
            {
                try { using var p = Process.GetCurrentProcess(); return p.MainModule?.FileName; }
                catch { return null; }
            }
        }

        // File.Move(overwrite) không có trên net48. File.Replace giữ nguyên tính nguyên tử khi đích đã tồn tại.
        public static void MoveOverwrite(string source, string dest)
        {
            if (File.Exists(dest)) File.Replace(source, dest, null);
            else File.Move(source, dest);
        }

        public static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
        public static double Clamp(double v, double min, double max) => v < min ? min : v > max ? max : v;

        public static string[] SplitTrim(string s, char sep) =>
            s.Split(new[] { sep }, StringSplitOptions.RemoveEmptyEntries)
             .Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();

        public static TV GetValueOrDefault<TK, TV>(this IDictionary<TK, TV> d, TK key) =>
            d.TryGetValue(key, out var v) ? v : default!;

        public static bool IsPathFullyQualified(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (path.StartsWith(@"\\") || path.StartsWith("//")) return true; // UNC: caller tự chặn
            return path.Length >= 3 && char.IsLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/');
        }

        public static string ToHex(byte[] data) => BitConverter.ToString(data).Replace("-", "");

        public static byte[] Sha256(byte[] data) { using var s = SHA256.Create(); return s.ComputeHash(data); }
        public static byte[] Sha256(Stream data) { using var s = SHA256.Create(); return s.ComputeHash(data); }

        public static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        // AES-256-GCM (net48 không có AesGcm). Blob = cipher || tag, như Chromium lưu cookie.
        public static byte[] AesGcmDecrypt(byte[] key, byte[] nonce, byte[] cipherAndTag)
        {
            var gcm = new GcmBlockCipher(new AesEngine());
            gcm.Init(false, new AeadParameters(new KeyParameter(key), 128, nonce));
            var output = new byte[gcm.GetOutputSize(cipherAndTag.Length)];
            int len;
            try
            {
                len = gcm.ProcessBytes(cipherAndTag, 0, cipherAndTag.Length, output, 0);
                len += gcm.DoFinal(output, len);
            }
            catch (Org.BouncyCastle.Crypto.InvalidCipherTextException ex)
            {
                // Giữ hành vi như AesGcm của .NET: tag sai → CryptographicException.
                throw new CryptographicException("Giải mã AES-GCM thất bại (tag không khớp).", ex);
            }
            if (len == output.Length) return output;
            var trimmed = new byte[len];
            Array.Copy(output, trimmed, len);
            return trimmed;
        }

        public static async Task<T> WaitAsync<T>(this Task<T> task, CancellationToken ct)
        {
            var tcs = new TaskCompletionSource<bool>();
            using (ct.Register(() => tcs.TrySetResult(true)))
            {
                if (task != await Task.WhenAny(task, tcs.Task).ConfigureAwait(false))
                    throw new OperationCanceledException(ct);
            }
            return await task.ConfigureAwait(false);
        }

        public static async Task WaitForExitAsync(this Process proc, CancellationToken ct)
        {
            var tcs = new TaskCompletionSource<bool>();
            proc.EnableRaisingEvents = true;
            proc.Exited += (_, __) => tcs.TrySetResult(true);
            if (proc.HasExited) return;
            await tcs.Task.WaitAsync(ct).ConfigureAwait(false);
        }
    }
}
