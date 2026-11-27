using System;
using System.Security.Cryptography;
using System.Text;

namespace MultiLauncher
{
    /// <summary>What actually does the encrypting. Windows DPAPI in the real app; the
    /// tests swap in a stand-in so the logic can be checked off Windows.</summary>
    internal interface IProtector
    {
        byte[] Protect(byte[] data, byte[] entropy);
        byte[] Unprotect(byte[] data, byte[] entropy);
    }

    internal sealed class DpapiProtector : IProtector
    {
        public byte[] Protect(byte[] data, byte[] entropy)
        {
            return ProtectedData.Protect(data, entropy, DataProtectionScope.CurrentUser);
        }

        public byte[] Unprotect(byte[] data, byte[] entropy)
        {
            return ProtectedData.Unprotect(data, entropy, DataProtectionScope.CurrentUser);
        }
    }

    /// <summary>
    /// Protection for everything this app keeps on disk about an account: the email /
    /// login name, the password, and the copies of Blizzard's config. Uses Windows DPAPI
    /// (Data Protection API), CurrentUser scope: a blob can only be read back by the same
    /// Windows user on the same machine. Nothing is ever written in a readable form.
    /// </summary>
    internal static class Crypto
    {
        internal static IProtector Protector = new DpapiProtector();

        // Application-specific extra entropy. Not a secret by itself; it simply means a
        // blob protected by another app can't be decrypted here. This text must never
        // change (not even if the app is renamed): everything already saved depends on it.
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("MultiLauncher::v2");

        // What the app used before it was renamed. Kept so passwords saved by the old
        // version still open; they are re-protected with the current one on first load.
        private static readonly byte[] LegacyEntropy = Encoding.UTF8.GetBytes("Battalion::bnet-multilaunch::v1");

        // Marks a text blob made with the current entropy.
        private const string Prefix = "v2:";

        /// <summary>Encrypt a plaintext string to a text blob. Empty in => empty out.</summary>
        public static string Encrypt(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return string.Empty;
            byte[] data = Encoding.UTF8.GetBytes(plain);
            try { return Prefix + Convert.ToBase64String(Protector.Protect(data, Entropy)); }
            finally { Array.Clear(data, 0, data.Length); }
        }

        /// <summary>True for a non-empty blob written by the old version.</summary>
        public static bool IsLegacy(string encoded)
        {
            return !string.IsNullOrEmpty(encoded) && !encoded.StartsWith(Prefix, StringComparison.Ordinal);
        }

        private static byte[] Open(string encoded)
        {
            if (encoded.StartsWith(Prefix, StringComparison.Ordinal))
                return Protector.Unprotect(Convert.FromBase64String(encoded.Substring(Prefix.Length)), Entropy);
            return Protector.Unprotect(Convert.FromBase64String(encoded), LegacyEntropy);
        }

        /// <summary>
        /// Decrypt a blob back to plaintext. Returns empty string if the input is empty or
        /// cannot be decrypted (e.g. settings copied to another user or PC).
        /// </summary>
        public static string Decrypt(string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return string.Empty;
            byte[] data = null;
            try
            {
                data = Open(encoded);
                return Encoding.UTF8.GetString(data);
            }
            catch { return string.Empty; }
            finally { if (data != null) Array.Clear(data, 0, data.Length); }
        }

        /// <summary>Decrypt to a character buffer the caller wipes when done (so a password
        /// used for typing never has to become a string). Empty array if none.</summary>
        public static char[] DecryptChars(string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return new char[0];
            byte[] data = null;
            try
            {
                data = Open(encoded);
                return Encoding.UTF8.GetChars(data);
            }
            catch { return new char[0]; }
            finally { if (data != null) Array.Clear(data, 0, data.Length); }
        }

        /// <summary>Re-protect a blob written by the old version with the current entropy.
        /// Returns null (leave the blob as it is) if it can't be opened by this user.</summary>
        public static string Upgrade(string legacyBlob)
        {
            if (!IsLegacy(legacyBlob)) return null;
            byte[] data = null;
            try
            {
                data = Open(legacyBlob);
                return Prefix + Convert.ToBase64String(Protector.Protect(data, Entropy));
            }
            catch { return null; }
            finally { if (data != null) Array.Clear(data, 0, data.Length); }
        }

        /// <summary>True if a stored blob can be decrypted by the current user.</summary>
        public static bool CanDecrypt(string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return true; // nothing to decrypt
            byte[] data = null;
            try { data = Open(encoded); return true; }
            catch { return false; }
            finally { if (data != null) Array.Clear(data, 0, data.Length); }
        }

        /// <summary>Encrypt a whole file's bytes (used for the Battle.net config copies).</summary>
        public static byte[] ProtectBytes(byte[] data)
        {
            return Protector.Protect(data ?? new byte[0], Entropy);
        }

        public static byte[] UnprotectBytes(byte[] data)
        {
            return Protector.Unprotect(data, Entropy);
        }
    }
}
