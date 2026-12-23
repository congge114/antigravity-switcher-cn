using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace AntigravitySwitcher
{
    public static class AppConstants
    {
        public const string AppVersion = "1.2.2";
        public const string AppTitle = "Antigravity 账号切换器";
        public const string GitHubRepoUrl = "https://github.com/congge114/antigravity-switcher-cn";
        public const string UpstreamAuthor = "Rick Sanchez (@m4tinbeigi-official)";
        public const string ActiveCredTarget = "gemini:antigravity";
        public const string LegacyCredTarget = "gemini";
        public const string ActiveCredUser = "antigravity";
        public const string GoKeyringPrefix = "go-keyring-base64:";
        public const string UnsavedAccountKey = "当前账号";
        public const string StartupRegistryValueName = "AntigravitySwitcherCN";

        private static readonly int[] CidCodes = new int[] {
            49, 48, 55, 49, 48, 48, 54, 48, 54, 48, 53, 57, 49, 45, 116, 109, 104, 115,
            115, 105, 110, 50, 104, 50, 49, 108, 99, 114, 101, 50, 51, 53, 118, 116, 111,
            108, 111, 106, 104, 52, 103, 52, 48, 51, 101, 112, 46, 97, 112, 112, 115, 46,
            103, 111, 111, 103, 108, 101, 117, 115, 101, 114, 99, 111, 110, 116, 101, 110,
            116, 46, 99, 111, 109
        };

        private static readonly int[] SecCodes = new int[] {
            71, 79, 67, 83, 80, 88, 45, 75, 53, 56, 70, 87, 82, 52, 56, 54, 76, 100,
            76, 74, 49, 109, 76, 66, 56, 115, 88, 67, 52, 122, 54, 113, 68, 65, 102
        };

        public static string OAuthClientId
        {
            get { return DecodeAscii(CidCodes); }
        }

        public static string OAuthClientSecret
        {
            get { return DecodeAscii(SecCodes); }
        }

        private static string DecodeAscii(int[] codes)
        {
            char[] chars = new char[codes.Length];
            for (int i = 0; i < codes.Length; i++)
            {
                chars[i] = (char)codes[i];
            }
            return new string(chars);
        }
    }

    public static class AppPaths
    {
        public static string UserProfileDir
        {
            get
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (string.IsNullOrEmpty(home))
                {
                    home = Environment.GetEnvironmentVariable("USERPROFILE") ?? "";
                }
                return home;
            }
        }

        public static string GeminiDir
        {
            get { return Path.Combine(UserProfileDir, ".gemini"); }
        }

        public static string AccountsDir
        {
            get { return Path.Combine(GeminiDir, "accounts"); }
        }

        public static string ManifestPath
        {
            get { return Path.Combine(AccountsDir, "manifest.json"); }
        }

        public static string UsageCachePath
        {
            get { return Path.Combine(AccountsDir, "usage_cache.json"); }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(AccountsDir, "settings.json"); }
        }

        public static string DashboardPath
        {
            get { return Path.Combine(AccountsDir, "usage_dashboard.html"); }
        }

        public static string SwitchDebugLogPath
        {
            get { return Path.Combine(AccountsDir, "switch_debug.log"); }
        }

        public static string UsageProbeLogPath
        {
            get { return Path.Combine(Path.GetTempPath(), "agy_usage_probe.log"); }
        }

        public static string AntigravityUserDataDir
        {
            get
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (string.IsNullOrEmpty(appData))
                {
                    appData = Path.Combine(UserProfileDir, "AppData", "Roaming");
                }
                return Path.Combine(appData, "Antigravity");
            }
        }

        public static string AppStoragePath
        {
            get { return Path.Combine(AntigravityUserDataDir, "app_storage.json"); }
        }

        public static string AntigravityLockfilePath
        {
            get { return Path.Combine(AntigravityUserDataDir, "lockfile"); }
        }

        public static string PowertoolsPluginManifest
        {
            get { return Path.Combine(GeminiDir, "config", "plugins", "agy-powertools", "plugin.json"); }
        }

        public static string GeminiConfigPath
        {
            get { return Path.Combine(GeminiDir, "config", "config.json"); }
        }

        public static string PowertoolsSettingsPath
        {
            get { return Path.Combine(GeminiDir, "antigravity", "plugin_data", "agy-powertools", "settings.json"); }
        }

        public static string SafeTokenFilePath(string accountKey)
        {
            string safe = accountKey ?? "account";
            char[] invalid = Path.GetInvalidFileNameChars();
            for (int i = 0; i < invalid.Length; i++)
            {
                safe = safe.Replace(invalid[i], '_');
            }
            safe = safe.Replace('/', '_').Replace('\\', '_').Trim();
            if (safe.Length == 0) safe = "account";
            return Path.Combine(AccountsDir, safe + ".token");
        }
    }

    public sealed class QuotaMetric
    {
        public string Name { get; set; }
        public double? UsedPct { get; set; }
        public double? RemainingPct { get; set; }
        public string ResetsIn { get; set; }
        public string ResetTime { get; set; }
        public int ResetSecs { get; set; }
        public string ResetIso { get; set; }

        public QuotaMetric()
        {
            Name = "";
            ResetsIn = "--";
            ResetTime = null;
            ResetIso = "";
        }

        public QuotaMetric Clone()
        {
            QuotaMetric copy = new QuotaMetric();
            copy.Name = Name;
            copy.UsedPct = UsedPct;
            copy.RemainingPct = RemainingPct;
            copy.ResetsIn = ResetsIn;
            copy.ResetTime = ResetTime;
            copy.ResetSecs = ResetSecs;
            copy.ResetIso = ResetIso;
            return copy;
        }

        public Dictionary<string, object> ToCacheDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["name"] = Name ?? "";
            if (UsedPct.HasValue) d["used_pct"] = UsedPct.Value;
            if (RemainingPct.HasValue) d["remaining_pct"] = RemainingPct.Value;
            d["resets_in"] = string.IsNullOrEmpty(ResetsIn) ? "N/A" : ResetsIn;
            d["reset_time"] = string.IsNullOrEmpty(ResetTime) ? "N/A" : ResetTime;
            d["reset_secs"] = ResetSecs;
            d["reset_iso"] = ResetIso ?? "";
            return d;
        }

        public static QuotaMetric FromCacheDict(Dictionary<string, object> d)
        {
            if (d == null) return null;
            double? pct = JsonHelper.GetDouble(d, "remaining_pct");
            if (!pct.HasValue) return null;
            QuotaMetric m = new QuotaMetric();
            m.Name = JsonHelper.GetString(d, "name", "");
            m.RemainingPct = pct.Value;
            double? used = JsonHelper.GetDouble(d, "used_pct");
            m.UsedPct = used.HasValue ? used.Value : (100.0 - pct.Value);
            string resetsIn = JsonHelper.GetString(d, "resets_in", "--");
            m.ResetsIn = (string.IsNullOrEmpty(resetsIn) || resetsIn == "N/A") ? "--" : resetsIn;
            string resetTime = JsonHelper.GetString(d, "reset_time", null);
            m.ResetTime = (string.IsNullOrEmpty(resetTime) || resetTime == "N/A") ? null : resetTime;
            double? secs = JsonHelper.GetDouble(d, "reset_secs");
            m.ResetSecs = secs.HasValue ? (int)Math.Max(0, Math.Round(secs.Value)) : 0;
            m.ResetIso = JsonHelper.GetString(d, "reset_iso", "");
            return m;
        }
    }

    public sealed class AccountUsage
    {
        public string Email { get; set; }
        public string Tier { get; set; }
        public QuotaMetric Gemini5h { get; set; }
        public QuotaMetric GeminiWeekly { get; set; }
        public QuotaMetric Claude5h { get; set; }
        public QuotaMetric ClaudeWeekly { get; set; }
        public QuotaMetric Daily { get; set; }
        public QuotaMetric Weekly { get; set; }
        public QuotaMetric Session { get; set; }
        public bool IsSnapshot { get; set; }
        internal bool Gemini5hFromModelFallback { get; set; }
        internal bool Claude5hFromModelFallback { get; set; }

        public AccountUsage()
        {
            Email = "";
            Tier = "Antigravity Free";
        }

        public bool HasAnyQuota
        {
            get
            {
                return (Gemini5h != null && Gemini5h.RemainingPct.HasValue)
                    || (GeminiWeekly != null && GeminiWeekly.RemainingPct.HasValue)
                    || (Claude5h != null && Claude5h.RemainingPct.HasValue)
                    || (ClaudeWeekly != null && ClaudeWeekly.RemainingPct.HasValue)
                    || (Daily != null && Daily.RemainingPct.HasValue && Daily.Name != "Daily Limit (Gemini)")
                    || (Weekly != null && Weekly.RemainingPct.HasValue && Weekly.Name != "Weekly Limit (Claude & GPT)");
            }
        }

        public bool HasAllFourWindows
        {
            get
            {
                return Gemini5h != null && Gemini5h.RemainingPct.HasValue
                    && GeminiWeekly != null && GeminiWeekly.RemainingPct.HasValue
                    && Claude5h != null && Claude5h.RemainingPct.HasValue
                    && ClaudeWeekly != null && ClaudeWeekly.RemainingPct.HasValue;
            }
        }

        public void SyncCompatibilityQuotas()
        {
            if (Gemini5h != null)
            {
                Daily = Gemini5h.Clone();
                Session = Gemini5h.Clone();
            }
            else if (Daily != null && Daily.ResetSecs > 19800)
            {
                Daily = null;
                Session = null;
            }
            QuotaMetric bestWeekly = null;
            if (GeminiWeekly != null && ClaudeWeekly != null)
            {
                double gp = GeminiWeekly.RemainingPct.HasValue ? GeminiWeekly.RemainingPct.Value : 100.0;
                double cp = ClaudeWeekly.RemainingPct.HasValue ? ClaudeWeekly.RemainingPct.Value : 100.0;
                if (gp < cp || (Math.Abs(gp - cp) < 0.001 && !string.IsNullOrEmpty(GeminiWeekly.ResetIso)))
                {
                    bestWeekly = GeminiWeekly;
                }
                else
                {
                    bestWeekly = ClaudeWeekly;
                }
            }
            else if (GeminiWeekly != null)
            {
                bestWeekly = GeminiWeekly;
            }
            else if (ClaudeWeekly != null)
            {
                bestWeekly = ClaudeWeekly;
            }
            if (bestWeekly != null)
            {
                Weekly = bestWeekly.Clone();
            }
        }

        public Dictionary<string, object> ToCacheDict()
        {
            SyncCompatibilityQuotas();
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["email"] = Email ?? "";
            d["tier"] = string.IsNullOrEmpty(Tier) ? "Antigravity Free" : Tier;
            if (Gemini5h != null) d["gemini_5h"] = Gemini5h.ToCacheDict();
            if (GeminiWeekly != null) d["gemini_weekly"] = GeminiWeekly.ToCacheDict();
            if (Claude5h != null) d["claude_5h"] = Claude5h.ToCacheDict();
            if (ClaudeWeekly != null) d["claude_weekly"] = ClaudeWeekly.ToCacheDict();
            if (Daily != null) d["daily"] = Daily.ToCacheDict();
            if (Weekly != null) d["weekly"] = Weekly.ToCacheDict();
            if (Session != null) d["session"] = Session.ToCacheDict();
            List<object> pools = new List<object>();
            if (Gemini5h != null) pools.Add(Gemini5h.ToCacheDict());
            if (GeminiWeekly != null) pools.Add(GeminiWeekly.ToCacheDict());
            if (Claude5h != null) pools.Add(Claude5h.ToCacheDict());
            if (ClaudeWeekly != null) pools.Add(ClaudeWeekly.ToCacheDict());
            d["pools"] = pools;
            return d;
        }

        public static AccountUsage FromCacheDict(Dictionary<string, object> d, string fallbackEmail)
        {
            AccountUsage u = new AccountUsage();
            if (d == null)
            {
                u.Email = fallbackEmail ?? "";
                return u;
            }
            string email = JsonHelper.GetString(d, "email", "");
            u.Email = string.IsNullOrEmpty(email) ? (fallbackEmail ?? "") : email;
            u.Tier = JsonHelper.GetString(d, "tier", "Antigravity Free");
            u.Gemini5h = QuotaMetric.FromCacheDict(JsonHelper.GetDict(d, "gemini_5h"));
            u.GeminiWeekly = QuotaMetric.FromCacheDict(JsonHelper.GetDict(d, "gemini_weekly"));
            u.Claude5h = QuotaMetric.FromCacheDict(JsonHelper.GetDict(d, "claude_5h"));
            u.ClaudeWeekly = QuotaMetric.FromCacheDict(JsonHelper.GetDict(d, "claude_weekly"));
            u.Daily = QuotaMetric.FromCacheDict(JsonHelper.GetDict(d, "daily"));
            u.Weekly = QuotaMetric.FromCacheDict(JsonHelper.GetDict(d, "weekly"));
            u.Session = QuotaMetric.FromCacheDict(JsonHelper.GetDict(d, "session"));
            return u;
        }
    }

    public sealed class AccountManifestEntry
    {
        public string Key { get; set; }
        public string Label { get; set; }
        public string Email { get; set; }
        public string TokenFile { get; set; }
        public string SavedAt { get; set; }

        public AccountManifestEntry()
        {
            Key = "";
            Label = "";
            Email = "";
            TokenFile = "";
            SavedAt = "";
        }
    }

    public sealed class AppSettings
    {
        public bool LowRiskMode { get; set; }
        public bool AutoRefresh { get; set; }
        public string BackdropStyle { get; set; }
        public string ThemeMode { get; set; }

        public AppSettings()
        {
            LowRiskMode = true;
            AutoRefresh = true;
            BackdropStyle = "liquid";
            ThemeMode = "dark";
        }
    }

    public sealed class QuotaAccountView
    {
        public string Key { get; set; }
        public string Email { get; set; }
        public bool IsActive { get; set; }
        public bool IsSnapshot { get; set; }
        public QuotaMetric Gemini5h { get; set; }
        public QuotaMetric GeminiWeekly { get; set; }
        public QuotaMetric Claude5h { get; set; }
        public QuotaMetric ClaudeWeekly { get; set; }

        public QuotaAccountView()
        {
            Key = "";
            Email = "";
        }

        public bool HasQuota
        {
            get
            {
                return (Gemini5h != null && Gemini5h.RemainingPct.HasValue)
                    || (GeminiWeekly != null && GeminiWeekly.RemainingPct.HasValue)
                    || (Claude5h != null && Claude5h.RemainingPct.HasValue)
                    || (ClaudeWeekly != null && ClaudeWeekly.RemainingPct.HasValue);
            }
        }

        public double? Min5hRemainingPct()
        {
            double? g = (Gemini5h != null) ? Gemini5h.RemainingPct : null;
            double? c = (Claude5h != null) ? Claude5h.RemainingPct : null;
            if (g.HasValue && c.HasValue) return Math.Min(g.Value, c.Value);
            return g.HasValue ? g : c;
        }

        public string ContentSignature()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(Key).Append('|').Append(Email).Append('|')
              .Append(IsActive ? '1' : '0').Append('|').Append(IsSnapshot ? '1' : '0');
            AppendMetricSig(sb, Gemini5h);
            AppendMetricSig(sb, GeminiWeekly);
            AppendMetricSig(sb, Claude5h);
            AppendMetricSig(sb, ClaudeWeekly);
            return sb.ToString();
        }

        private static void AppendMetricSig(StringBuilder sb, QuotaMetric m)
        {
            sb.Append('|');
            if (m == null || !m.RemainingPct.HasValue)
            {
                sb.Append("-");
                return;
            }
            sb.Append(Math.Round(m.RemainingPct.Value, 1).ToString(CultureInfo.InvariantCulture))
              .Append(':').Append(m.ResetsIn ?? "")
              .Append(':').Append(m.ResetTime ?? "");
        }
    }

    public sealed class UsageSnapshot
    {
        public bool LowRiskMode { get; set; }
        public string ActiveKey { get; set; }
        public List<QuotaAccountView> Accounts { get; set; }

        public UsageSnapshot()
        {
            LowRiskMode = true;
            ActiveKey = null;
            Accounts = new List<QuotaAccountView>();
        }

        public double? ActiveGemini5hPct()
        {
            for (int i = 0; i < Accounts.Count; i++)
            {
                if (Accounts[i].IsActive)
                {
                    return Accounts[i].Gemini5h != null ? Accounts[i].Gemini5h.RemainingPct : null;
                }
            }
            return null;
        }

        public double? ActiveMin5hPct()
        {
            for (int i = 0; i < Accounts.Count; i++)
            {
                if (Accounts[i].IsActive)
                {
                    return Accounts[i].Min5hRemainingPct();
                }
            }
            return null;
        }

        public string BuildStatusTooltip()
        {
            if (string.IsNullOrEmpty(ActiveKey))
            {
                return AppConstants.AppTitle;
            }
            QuotaAccountView active = null;
            for (int i = 0; i < Accounts.Count; i++)
            {
                if (Accounts[i].IsActive)
                {
                    active = Accounts[i];
                    break;
                }
            }
            string shortName = ActiveKey;
            int at = shortName.IndexOf('@');
            if (at > 0 && shortName.Length > 20)
            {
                shortName = shortName.Substring(0, at);
            }
            StringBuilder sb = new StringBuilder();
            sb.Append("Antigravity [").Append(shortName).Append(']');
            if (active != null)
            {
                List<string> parts = new List<string>();
                if (active.Gemini5h != null && active.Gemini5h.RemainingPct.HasValue)
                {
                    parts.Add("G " + ((int)Math.Round(active.Gemini5h.RemainingPct.Value)).ToString(CultureInfo.InvariantCulture) + "%");
                }
                if (active.Claude5h != null && active.Claude5h.RemainingPct.HasValue)
                {
                    parts.Add("C " + ((int)Math.Round(active.Claude5h.RemainingPct.Value)).ToString(CultureInfo.InvariantCulture) + "%");
                }
                if (parts.Count > 0)
                {
                    sb.Append(" • ").Append(string.Join(" / ", parts.ToArray()));
                }
            }
            string text = sb.ToString();
            // NotifyIcon.Text limit on Windows is 63 chars in WinForms (.NET Framework 4.x)
            if (text.Length > 63)
            {
                text = text.Substring(0, 62) + "…";
            }
            return text;
        }

        public string ContentSignature()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(LowRiskMode ? '1' : '0').Append('|').Append(ActiveKey ?? "");
            for (int i = 0; i < Accounts.Count; i++)
            {
                sb.Append('\n').Append(Accounts[i].ContentSignature());
            }
            return sb.ToString();
        }
    }

    public sealed class TokenIdentity
    {
        public string RefreshToken { get; set; }
        public string IdTokenEmail { get; set; }
        public string AccessToken { get; set; }
        public string ExpiryIso { get; set; }
    }

    public sealed class SwitchResult
    {
        public bool Ok { get; set; }
        public string Message { get; set; }
        public string ErrorDetail { get; set; }

        public SwitchResult()
        {
            Message = "";
            ErrorDetail = "";
        }

        public SwitchResult(bool ok, string message, string errorDetail)
        {
            Ok = ok;
            Message = message ?? "";
            ErrorDetail = errorDetail ?? "";
        }
    }

    public static class JsonHelper
    {
        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;
            return ser;
        }

        public static string Serialize(object obj)
        {
            return CreateSerializer().Serialize(obj);
        }

        public static Dictionary<string, object> DeserializeDict(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                object obj = CreateSerializer().DeserializeObject(json.TrimStart('\uFEFF'));
                return obj as Dictionary<string, object>;
            }
            catch
            {
                return null;
            }
        }

        public static string GetString(Dictionary<string, object> dict, string key)
        {
            return GetString(dict, key, "");
        }

        public static string GetString(Dictionary<string, object> dict, string key, string fallback)
        {
            if (dict == null) return fallback;
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return fallback;
            string s = val as string;
            return s != null ? s : Convert.ToString(val, CultureInfo.InvariantCulture);
        }

        public static bool GetBool(Dictionary<string, object> dict, string key, bool fallback)
        {
            if (dict == null) return fallback;
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return fallback;
            if (val is bool) return (bool)val;
            bool parsed;
            if (bool.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), out parsed)) return parsed;
            return fallback;
        }

        public static double? GetDouble(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return null;
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return null;
            try
            {
                double d = Convert.ToDouble(val, CultureInfo.InvariantCulture);
                if (double.IsNaN(d) || double.IsInfinity(d)) return null;
                return d;
            }
            catch
            {
                return null;
            }
        }

        public static Dictionary<string, object> GetDict(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return null;
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return null;
            return val as Dictionary<string, object>;
        }

        public static object[] GetArray(Dictionary<string, object> dict, string key)
        {
            if (dict == null) return null;
            object val;
            if (!dict.TryGetValue(key, out val) || val == null) return null;
            object[] arr = val as object[];
            if (arr != null) return arr;
            ArrayList al = val as ArrayList;
            if (al != null) return al.ToArray();
            return null;
        }
    }

    public static class AtomicFs
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static string ReadAllTextSafe(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8, true))
                {
                    return sr.ReadToEnd();
                }
            }
            catch
            {
                return null;
            }
        }

        public static void WriteAllTextAtomic(string path, string content)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            string tmp = Path.Combine(
                string.IsNullOrEmpty(dir) ? "." : dir,
                "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp"
            );
            try
            {
                File.WriteAllText(tmp, content ?? "", Utf8NoBom);
                Exception lastErr = null;
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    try
                    {
                        if (File.Exists(path))
                        {
                            File.Replace(tmp, path, null, true);
                        }
                        else
                        {
                            File.Move(tmp, path);
                        }
                        tmp = null;
                        return;
                    }
                    catch (IOException ex)
                    {
                        lastErr = ex;
                        Thread.Sleep(50 * (attempt + 1));
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        lastErr = ex;
                        Thread.Sleep(50 * (attempt + 1));
                    }
                }
                if (lastErr != null)
                {
                    throw lastErr;
                }
            }
            finally
            {
                if (tmp != null)
                {
                    try { File.Delete(tmp); } catch { }
                }
            }
        }
    }

    public static class CountdownHelper
    {
        public static void FormatCountdown(
            string isoStr,
            DateTimeOffset nowUtc,
            out string countdown,
            out string localReset,
            out int secs,
            out string cleanIso)
        {
            countdown = "N/A";
            localReset = "N/A";
            secs = 0;
            cleanIso = "";

            if (string.IsNullOrWhiteSpace(isoStr))
            {
                return;
            }

            DateTimeOffset dt;
            if (!DateTimeOffset.TryParse(
                isoStr.Trim(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out dt))
            {
                return;
            }

            cleanIso = dt.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
            DateTimeOffset localDt = dt.ToLocalTime();
            localReset = localDt.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture);

            int diff = (int)Math.Floor((dt.ToUniversalTime() - nowUtc.ToUniversalTime()).TotalSeconds);
            if (diff <= 0)
            {
                countdown = "已重置";
                secs = 0;
                return;
            }

            secs = diff;
            int days = diff / 86400;
            int rem = diff % 86400;
            int hours = rem / 3600;
            int mins = (rem % 3600) / 60;

            if (days > 0)
            {
                countdown = string.Format(CultureInfo.InvariantCulture, "{0}天{1}小时", days, hours);
            }
            else if (hours > 0)
            {
                countdown = string.Format(CultureInfo.InvariantCulture, "{0}小时{1}分钟", hours, mins);
            }
            else
            {
                countdown = string.Format(CultureInfo.InvariantCulture, "{0}分钟", Math.Max(1, mins));
            }
        }
    }

    public static class DiagnosticLogger
    {
        private static readonly object LogLock = new object();
        private static readonly Regex JsonSecretRegex = new Regex(
            @"(""(?:access_token|refresh_token|id_token|client_secret)""\s*:\s*"")(?:\\.|[^""\\])*("")",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex FormSecretRegex = new Regex(
            @"((?:access_token|refresh_token|id_token|client_secret)=)[^&\s""']+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex BearerAndKeyringRegex = new Regex(
            @"(Bearer\s+|go-keyring-base64:)[^\s""'&]+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string Redact(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string result = JsonSecretRegex.Replace(text, "$1[REDACTED]$2");
            result = FormSecretRegex.Replace(result, "$1[REDACTED]");
            result = BearerAndKeyringRegex.Replace(result, "$1[REDACTED]");
            return result;
        }

        public static void LogSwitch(string message)
        {
            try
            {
                lock (LogLock)
                {
                    string path = AppPaths.SwitchDebugLogPath;
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                    if (File.Exists(path))
                    {
                        FileInfo fi = new FileInfo(path);
                        if (fi.Length > 65536)
                        {
                            string all = AtomicFs.ReadAllTextSafe(path) ?? "";
                            if (all.Length > 24576)
                            {
                                all = all.Substring(all.Length - 24576);
                            }
                            AtomicFs.WriteAllTextAtomic(path, all);
                        }
                    }
                    string ts = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
                    File.AppendAllText(path, "[" + ts + "] " + Redact(message) + Environment.NewLine, new UTF8Encoding(false));
                }
            }
            catch
            {
            }
        }
    }
}
