using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AntigravitySwitcher
{
    internal static class WinCredManager
    {
        private const uint GenericCredential = 1;
        private const uint LocalMachinePersistence = 2;
        private const int ErrorNotFound = 1168;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct CREDENTIAL
        {
            public uint Flags;
            public uint Type;
            public string TargetName;
            public string Comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
            public uint CredentialBlobSize;
            public IntPtr CredentialBlob;
            public uint Persist;
            public uint AttributeCount;
            public IntPtr Attributes;
            public string TargetAlias;
            public string UserName;
        }

        [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CredReadW(string target, uint type, uint flags, out IntPtr credential);

        [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CredWriteW(ref CREDENTIAL credential, uint flags);

        [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CredDeleteW(string target, uint type, uint flags);

        [DllImport("advapi32.dll", ExactSpelling = true)]
        private static extern void CredFree(IntPtr credential);

        static WinCredManager()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static readonly UnicodeEncoding StrictUtf16Le = new UnicodeEncoding(false, false, true);
        private static readonly UnicodeEncoding StrictUtf16Be = new UnicodeEncoding(true, false, true);

        internal static string DecodeCredentialBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
                return "";

            // Respect explicit BOMs first.
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                try { return StrictUtf8.GetString(bytes, 3, bytes.Length - 3).TrimEnd('\0'); }
                catch (DecoderFallbackException) { }
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE && bytes.Length % 2 == 0)
            {
                try { return StrictUtf16Le.GetString(bytes, 2, bytes.Length - 2).TrimEnd('\0'); }
                catch (DecoderFallbackException) { }
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF && bytes.Length % 2 == 0)
            {
                try { return StrictUtf16Be.GetString(bytes, 2, bytes.Length - 2).TrimEnd('\0'); }
                catch (DecoderFallbackException) { }
            }

            string utf8 = null;
            bool utf8HasNull = false;
            try
            {
                utf8 = StrictUtf8.GetString(bytes).TrimStart('\uFEFF').TrimEnd('\0');
                utf8HasNull = utf8.IndexOf('\0') >= 0;
                if (!utf8HasNull && DecodePayload(utf8) != null)
                    return utf8;
            }
            catch (DecoderFallbackException)
            {
                utf8 = null;
            }

            string utf16 = null;
            if (bytes.Length >= 2 && bytes.Length % 2 == 0)
            {
                try
                {
                    utf16 = StrictUtf16Le.GetString(bytes).TrimStart('\uFEFF').TrimEnd('\0');
                    if (utf16.IndexOf('\0') < 0 && DecodePayload(utf16) != null)
                        return utf16;
                }
                catch (DecoderFallbackException)
                {
                    utf16 = null;
                }
            }

            if (utf8 != null && !utf8HasNull)
                return utf8;
            if (utf16 != null && utf16.IndexOf('\0') < 0)
                return utf16;
            return Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF').TrimEnd('\0');
        }

        public static string ReadCredential(string target)
        {
            IntPtr pointer;
            if (!CredReadW(target, GenericCredential, 0, out pointer))
                return null;
            try
            {
                var credential = (CREDENTIAL)Marshal.PtrToStructure(pointer, typeof(CREDENTIAL));
                var bytes = new byte[checked((int)credential.CredentialBlobSize)];
                if (bytes.Length != 0)
                    Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
                try
                {
                    return DecodeCredentialBytes(bytes);
                }
                finally
                {
                    Array.Clear(bytes, 0, bytes.Length);
                }
            }
            finally
            {
                CredFree(pointer);
            }
        }

        public static bool WriteCredential(string target, string username, string secret, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(target) || secret == null)
            {
                error = "凭据目标或内容无效";
                return false;
            }
            byte[] bytes = Encoding.UTF8.GetBytes(secret);
            IntPtr blob = IntPtr.Zero;
            try
            {
                if (bytes.Length != 0)
                {
                    blob = Marshal.AllocHGlobal(bytes.Length);
                    Marshal.Copy(bytes, 0, blob, bytes.Length);
                }
                var credential = new CREDENTIAL
                {
                    Type = GenericCredential,
                    TargetName = target,
                    UserName = username,
                    CredentialBlobSize = (uint)bytes.Length,
                    CredentialBlob = blob,
                    Persist = LocalMachinePersistence
                };
                if (CredWriteW(ref credential, 0))
                    return true;
                error = new Win32Exception(Marshal.GetLastWin32Error()).Message;
                return false;
            }
            finally
            {
                Array.Clear(bytes, 0, bytes.Length);
                if (blob != IntPtr.Zero)
                {
                    Marshal.Copy(bytes, 0, blob, bytes.Length);
                    Marshal.FreeHGlobal(blob);
                }
            }
        }

        public static bool DeleteCredential(string target)
        {
            return CredDeleteW(target, GenericCredential, 0) || Marshal.GetLastWin32Error() == ErrorNotFound;
        }

        public static string GetActiveToken()
        {
            string token = ReadCredential(AppConstants.ActiveCredTarget);
            return string.IsNullOrEmpty(token) ? ReadCredential(AppConstants.LegacyCredTarget) : token;
        }

        public static bool SetActiveToken(string token, out string error)
        {
            return WriteCredential(AppConstants.ActiveCredTarget, AppConstants.ActiveCredUser, token, out error);
        }

        public static bool DeleteActiveToken()
        {
            bool current = DeleteCredential(AppConstants.ActiveCredTarget);
            bool legacy = DeleteCredential(AppConstants.LegacyCredTarget);
            return current && legacy;
        }

        private static Dictionary<string, object> DecodePayload(string tokenStr)
        {
            bool wasPrefixed;
            return DecodePayload(tokenStr, out wasPrefixed);
        }

        internal static Dictionary<string, object> DecodePayload(string tokenStr, out bool wasPrefixed)
        {
            wasPrefixed = false;
            if (string.IsNullOrWhiteSpace(tokenStr))
                return null;
            string trimmed = tokenStr.TrimStart('\uFEFF').Trim();
            if (trimmed.StartsWith(AppConstants.GoKeyringPrefix, StringComparison.Ordinal))
            {
                wasPrefixed = true;
                try
                {
                    byte[] bytes = Convert.FromBase64String(trimmed.Substring(AppConstants.GoKeyringPrefix.Length));
                    return JsonHelper.DeserializeDict(Encoding.UTF8.GetString(bytes));
                }
                catch (FormatException)
                {
                    return null;
                }
                catch (ArgumentException)
                {
                    return null;
                }
                catch (InvalidOperationException)
                {
                    return null;
                }
            }
            if (trimmed.StartsWith("{", StringComparison.Ordinal) && trimmed.EndsWith("}", StringComparison.Ordinal))
            {
                return JsonHelper.DeserializeDict(trimmed);
            }
            return null;
        }

        internal static string EncodePayload(Dictionary<string, object> payload, bool useGoKeyringPrefix)
        {
            string json = JsonHelper.Serialize(payload);
            if (!useGoKeyringPrefix)
                return json;
            return AppConstants.GoKeyringPrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
        }

        internal static bool TryParseTime(string value, out DateTimeOffset time)
        {
            return DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out time);
        }

        internal static string AccessToken(string tokenStr)
        {
            var payload = DecodePayload(tokenStr);
            var token = payload == null ? null : JsonHelper.GetDict(payload, "token");
            return token == null ? null : JsonHelper.GetString(token, "access_token");
        }

        internal static string TokenEmail(string tokenStr)
        {
            var payload = DecodePayload(tokenStr);
            if (payload == null)
                return null;
            string email = JsonHelper.GetString(payload, "id_token_email");
            if (string.IsNullOrWhiteSpace(email))
                email = JsonHelper.GetString(payload, "email");
            if (string.IsNullOrWhiteSpace(email))
                email = JsonHelper.GetString(payload, "account_email");
            return string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        }

        private static string RefreshToken(string tokenStr)
        {
            var payload = DecodePayload(tokenStr);
            var token = payload == null ? null : JsonHelper.GetDict(payload, "token");
            return token == null ? null : JsonHelper.GetString(token, "refresh_token");
        }

        public static TokenIdentity ParseTokenIdentity(string tokenStr)
        {
            var payload = DecodePayload(tokenStr);
            if (payload == null)
                return default(TokenIdentity);
            var token = JsonHelper.GetDict(payload, "token");
            object identity = Activator.CreateInstance(typeof(TokenIdentity), true);
            ModelValues.Write(identity, TokenEmail(tokenStr), "Email", "IdTokenEmail");
            if (token != null)
            {
                ModelValues.Write(identity, JsonHelper.GetString(token, "refresh_token"), "RefreshToken");
                ModelValues.Write(identity, JsonHelper.GetString(token, "access_token"), "AccessToken");
                ModelValues.Write(identity, JsonHelper.GetString(token, "expiry"), "Expiry", "ExpiryIso", "ExpiresAt");
            }
            return (TokenIdentity)identity;
        }

        public static bool TokensSameAccount(string tokA, string tokB, string expectedEmail)
        {
            if (string.IsNullOrWhiteSpace(tokA) || string.IsNullOrWhiteSpace(tokB))
                return false;
            string refreshA = RefreshToken(tokA);
            string refreshB = RefreshToken(tokB);
            if (!string.IsNullOrEmpty(refreshA) && string.Equals(refreshA, refreshB, StringComparison.Ordinal))
                return true;
            string emailA = TokenEmail(tokA);
            string emailB = TokenEmail(tokB);
            if (string.IsNullOrWhiteSpace(emailB))
                emailB = expectedEmail;
            if (!string.IsNullOrWhiteSpace(emailA) && !string.IsNullOrWhiteSpace(emailB) &&
                string.Equals(emailA.Trim(), emailB.Trim(), StringComparison.OrdinalIgnoreCase))
                return true;
            return string.Equals(tokA, tokB, StringComparison.Ordinal);
        }

        public static string ExtractEmailFromGoogleApi(string tokenStr)
        {
            string accessToken = AccessToken(tokenStr);
            if (string.IsNullOrEmpty(accessToken))
                return null;
            try
            {
                var request = (HttpWebRequest)WebRequest.Create("https://www.googleapis.com/oauth2/v3/userinfo");
                request.Timeout = 3000;
                request.ReadWriteTimeout = 3000;
                request.AllowAutoRedirect = false;
                request.Headers[HttpRequestHeader.Authorization] = "Bearer " + accessToken;
                using (var response = request.GetResponse())
                using (var stream = response.GetResponseStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    var result = JsonHelper.DeserializeDict(reader.ReadToEnd());
                    return result == null ? null : JsonHelper.GetString(result, "email");
                }
            }
            catch (WebException ex)
            {
                using (ex.Response) { }
                return null;
            }
            catch (IOException)
            {
                return null;
            }
            catch (ArgumentException)
            {
                return null;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        public static string RefreshTokenPayloadIfNeeded(string tokenStr, int minValidSecs, out bool refreshed)
        {
            refreshed = false;
            bool wasPrefixed;
            var payload = DecodePayload(tokenStr, out wasPrefixed);
            var token = payload == null ? null : JsonHelper.GetDict(payload, "token");
            if (token == null)
                return tokenStr;
            string refreshToken = JsonHelper.GetString(token, "refresh_token");
            if (string.IsNullOrEmpty(refreshToken))
                return tokenStr;
            DateTimeOffset expiry;
            if (!string.IsNullOrEmpty(JsonHelper.GetString(token, "access_token")) &&
                TryParseTime(JsonHelper.GetString(token, "expiry"), out expiry) &&
                (expiry - DateTimeOffset.UtcNow).TotalSeconds > minValidSecs)
                return tokenStr;

            string form = "grant_type=refresh_token&client_id=" + Uri.EscapeDataString(AppConstants.OAuthClientId) +
                "&client_secret=" + Uri.EscapeDataString(AppConstants.OAuthClientSecret) +
                "&refresh_token=" + Uri.EscapeDataString(refreshToken);
            byte[] body = Encoding.UTF8.GetBytes(form);
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    var request = (HttpWebRequest)WebRequest.Create("https://oauth2.googleapis.com/token");
                    request.Method = "POST";
                    request.Timeout = 3000;
                    request.ReadWriteTimeout = 3000;
                    request.AllowAutoRedirect = false;
                    request.ContentType = "application/x-www-form-urlencoded";
                    request.ContentLength = body.Length;
                    using (var stream = request.GetRequestStream())
                        stream.Write(body, 0, body.Length);
                    using (var response = request.GetResponse())
                    using (var stream = response.GetResponseStream())
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        var result = JsonHelper.DeserializeDict(reader.ReadToEnd());
                        if (result == null)
                            break;
                        string accessToken = JsonHelper.GetString(result, "access_token");
                        object rawExpiry;
                        double expiresIn;
                        if (string.IsNullOrEmpty(accessToken) || !result.TryGetValue("expires_in", out rawExpiry) ||
                            !double.TryParse(Convert.ToString(rawExpiry, CultureInfo.InvariantCulture),
                                NumberStyles.Float, CultureInfo.InvariantCulture, out expiresIn) || double.IsNaN(expiresIn) ||
                            expiresIn <= 0 || expiresIn > int.MaxValue)
                            break;
                        token["access_token"] = accessToken;
                        token["expires_in"] = (int)expiresIn;
                        token["expiry"] = DateTime.UtcNow.AddSeconds(expiresIn).ToString("o", CultureInfo.InvariantCulture);
                        string rotated = JsonHelper.GetString(result, "refresh_token");
                        if (!string.IsNullOrEmpty(rotated))
                            token["refresh_token"] = rotated;
                        payload["token"] = token;
                        refreshed = true;
                        return EncodePayload(payload, wasPrefixed);
                    }
                }
                catch (WebException ex)
                {
                    using (var response = ex.Response as HttpWebResponse)
                    {
                        if (response != null && (int)response.StatusCode < 500 &&
                            (int)response.StatusCode != 429)
                            break;
                    }
                }
                catch (IOException)
                {
                }
                catch (ArgumentException)
                {
                    break;
                }
                catch (InvalidOperationException)
                {
                    break;
                }
                if (attempt < 2)
                    Thread.Sleep(100 * (attempt + 1));
            }
            return tokenStr;
        }
    }
}
