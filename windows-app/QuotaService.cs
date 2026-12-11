using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AntigravitySwitcher
{
    internal static class QuotaService
    {
        private const int CacheVersion = 2;
        private const int LocalCacheAgeSeconds = 45;
        private const int FiveHourWindowMaxSeconds = 19800;
        private const string CodeAssistUrl = "https://daily-cloudcode-pa.googleapis.com/v1internal:";
        private const string CacheMutex = @"Local\AntigravitySwitcherCN_UsageCache";

        private static Dictionary<string, object> ReadJson(string path)
        {
            try
            {
                return JsonHelper.DeserializeDict(AtomicFs.ReadAllTextSafe(path)) ??
                    new Dictionary<string, object>();
            }
            catch (ArgumentException)
            {
                return new Dictionary<string, object>();
            }
            catch (InvalidOperationException)
            {
                return new Dictionary<string, object>();
            }
        }

        private static Dictionary<string, object> Dictionary(object value)
        {
            return value as Dictionary<string, object>;
        }

        private static Dictionary<string, object> Child(Dictionary<string, object> source, string key)
        {
            object value;
            return source != null && source.TryGetValue(key, out value) ? Dictionary(value) : null;
        }

        private static string FirstString(Dictionary<string, object> source, params string[] keys)
        {
            foreach (string key in keys)
            {
                string value = JsonHelper.GetString(source, key);
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }
            return "";
        }

        private static bool TryNumber(Dictionary<string, object> source, string key, out double value)
        {
            object raw;
            value = 0;
            if (!source.TryGetValue(key, out raw) || raw == null)
                return false;
            return double.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture).TrimEnd('%'),
                NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                !double.IsNaN(value) && !double.IsInfinity(value);
        }

        public static AppSettings LoadSettings()
        {
            var data = ReadJson(AppPaths.SettingsPath);
            object settings = Activator.CreateInstance(typeof(AppSettings), true);
            ModelValues.Write(settings, ReadFlag(data, true, "auto_refresh", "auto_refresh_enabled", "autoRefresh"),
                "AutoRefresh", "AutoRefreshEnabled");
            ModelValues.Write(settings, ReadFlag(data, true, "low_risk_mode", "low_risk", "lowRiskMode"),
                "LowRiskMode", "LowRisk", "LowRiskEnabled");
            string backdrop = NormalizeBackdropStyle(FirstString(data, "backdrop_style", "backdropStyle", "material"));
            string theme = NormalizeThemeMode(FirstString(data, "theme_mode", "themeMode", "theme"));
            ModelValues.Write(settings, backdrop, "BackdropStyle");
            ModelValues.Write(settings, theme, "ThemeMode");
            return (AppSettings)settings;
        }

        internal static string NormalizeBackdropStyle(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "liquid";
            string s = raw.Trim().ToLowerInvariant();
            if (s == "frosted" || s == "acrylic" || s == "blur")
                return "frosted";
            if (s == "opaque" || s == "solid")
                return "opaque";
            return "liquid";
        }

        internal static string NormalizeThemeMode(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "dark";
            string s = raw.Trim().ToLowerInvariant();
            return s == "light" ? "light" : "dark";
        }

        private static bool ReadFlag(Dictionary<string, object> data, bool fallback, params string[] keys)
        {
            foreach (string key in keys)
            {
                object raw;
                if (data.TryGetValue(key, out raw))
                {
                    bool flag;
                    if (bool.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), out flag))
                        return flag;
                }
            }
            return fallback;
        }

        public static void SaveSettings(AppSettings settings)
        {
            var data = ReadJson(AppPaths.SettingsPath);
            data["auto_refresh"] = AutoRefreshEnabled(settings);
            data["low_risk_mode"] = LowRiskEnabled(settings);
            data["backdrop_style"] = BackdropStyleOf(settings);
            data["theme_mode"] = ThemeModeOf(settings);
            if (data.ContainsKey("auto_refresh_enabled"))
                data["auto_refresh_enabled"] = data["auto_refresh"];
            if (data.ContainsKey("low_risk"))
                data["low_risk"] = data["low_risk_mode"];
            AtomicFs.WriteAllTextAtomic(AppPaths.SettingsPath, JsonHelper.Serialize(data));
        }

        internal static bool AutoRefreshEnabled(AppSettings settings)
        {
            return ModelValues.Read(settings, true, "AutoRefresh", "AutoRefreshEnabled");
        }

        internal static bool LowRiskEnabled(AppSettings settings)
        {
            return ModelValues.Read(settings, true, "LowRiskMode", "LowRisk", "LowRiskEnabled");
        }

        internal static string BackdropStyleOf(AppSettings settings)
        {
            return NormalizeBackdropStyle(ModelValues.Read(settings, "liquid", "BackdropStyle"));
        }

        internal static string ThemeModeOf(AppSettings settings)
        {
            return NormalizeThemeMode(ModelValues.Read(settings, "dark", "ThemeMode"));
        }

        internal static AppSettings UpdatePreferences(bool autoRefresh, bool lowRisk)
        {
            object settings = LoadSettings();
            ModelValues.Write(settings, autoRefresh, "AutoRefresh", "AutoRefreshEnabled");
            ModelValues.Write(settings, lowRisk, "LowRiskMode", "LowRisk", "LowRiskEnabled");
            SaveSettings((AppSettings)settings);
            return (AppSettings)settings;
        }

        internal static AppSettings UpdateAppearance(string backdropStyle, string themeMode)
        {
            object settings = LoadSettings();
            ModelValues.Write(settings, NormalizeBackdropStyle(backdropStyle), "BackdropStyle");
            ModelValues.Write(settings, NormalizeThemeMode(themeMode), "ThemeMode");
            SaveSettings((AppSettings)settings);
            return (AppSettings)settings;
        }

        internal static Dictionary<string, object> ReadJsonStrict(string path, out bool existed)
        {
            string text;
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs, Encoding.UTF8, true))
                {
                    text = sr.ReadToEnd();
                }
                existed = true;
            }
            catch (FileNotFoundException)
            {
                existed = false;
                return new Dictionary<string, object>();
            }
            catch (DirectoryNotFoundException)
            {
                existed = false;
                return new Dictionary<string, object>();
            }
            catch (Exception ex)
            {
                throw new IOException("无法读取配置文件: " + Path.GetFileName(path) + " (" + ex.Message + ")", ex);
            }

            if (string.IsNullOrWhiteSpace(text))
                throw new IOException("配置文件内容为空，已中止写入以防覆盖数据: " + Path.GetFileName(path));
            var parsed = JsonHelper.DeserializeDict(text);
            if (parsed == null)
                throw new IOException("配置文件格式损坏，已中止写入以防覆盖数据: " + Path.GetFileName(path));
            return parsed;
        }

        internal static bool IsPathInsideDirectory(string filePath, string directoryPath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(directoryPath))
                return false;
            try
            {
                string rootDir = Path.GetFullPath(directoryPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string fullDir = rootDir + Path.DirectorySeparatorChar;
                string fullFile = Path.GetFullPath(filePath);
                if (!fullFile.StartsWith(fullDir, StringComparison.OrdinalIgnoreCase))
                    return false;
                if (Directory.Exists(rootDir) && (File.GetAttributes(rootDir) & FileAttributes.ReparsePoint) != 0)
                    return false;
                string cursor = fullFile;
                while (!string.IsNullOrEmpty(cursor) && cursor.Length > rootDir.Length)
                {
                    if (File.Exists(cursor) || Directory.Exists(cursor))
                    {
                        if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0)
                            return false;
                    }
                    cursor = Path.GetDirectoryName(cursor);
                }
                return true;
            }
            catch (ArgumentException) { return false; }
            catch (NotSupportedException) { return false; }
            catch (PathTooLongException) { return false; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        internal static string ResolveTokenFilePath(string key, AccountManifestEntry entry)
        {
            if (string.IsNullOrWhiteSpace(key) || key == AppConstants.UnsavedAccountKey)
                return null;
            string explicitPath = entry != null ? entry.TokenFile : null;
            if (!string.IsNullOrWhiteSpace(explicitPath) && IsPathInsideDirectory(explicitPath, AppPaths.AccountsDir))
                return Path.GetFullPath(explicitPath);
            string derived = AppPaths.SafeTokenFilePath(key);
            return string.IsNullOrWhiteSpace(derived) ? null : Path.GetFullPath(derived);
        }

        public static Dictionary<string, AccountManifestEntry> LoadManifest()
        {
            try { return ParseManifestDict(ReadJson(AppPaths.ManifestPath), false); }
            catch (IOException) { return new Dictionary<string, AccountManifestEntry>(StringComparer.OrdinalIgnoreCase); }
        }

        internal static Dictionary<string, AccountManifestEntry> LoadManifestStrict()
        {
            bool existed;
            return ParseManifestDict(ReadJsonStrict(AppPaths.ManifestPath, out existed), true);
        }

        internal static Dictionary<string, AccountManifestEntry> ParseManifestDict(Dictionary<string, object> root, bool strict)
        {
            object rawAccounts;
            Dictionary<string, object> data;
            if (root.TryGetValue("accounts", out rawAccounts))
            {
                data = Dictionary(rawAccounts);
                if (data == null)
                {
                    if (strict)
                        throw new IOException("manifest.json 中 accounts 字段格式无效，已中止写入以防覆盖数据");
                    return new Dictionary<string, AccountManifestEntry>(StringComparer.OrdinalIgnoreCase);
                }
            }
            else
            {
                data = root;
            }
            var manifest = new Dictionary<string, AccountManifestEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in data)
            {
                if (pair.Key == AppConstants.UnsavedAccountKey)
                    continue;
                var entry = Dictionary(pair.Value);
                string email = entry == null ? pair.Value as string : FirstString(entry, "email", "Email", "account_email");
                if (string.IsNullOrWhiteSpace(email) && pair.Key.IndexOf('@') > 0)
                    email = pair.Key;
                if (entry == null && (string.IsNullOrWhiteSpace(email) || email.IndexOf('@') < 0))
                    continue;
                object model = CreateManifestEntry(pair.Key, email,
                    entry == null ? null : FirstString(entry, "label", "Label", "custom_label"), default(AccountManifestEntry));
                if (entry != null)
                {
                    ModelValues.Write(model, FirstString(entry, "token_file", "TokenFile"), "TokenFile");
                    ModelValues.Write(model, FirstString(entry, "saved_at", "created_at", "SavedAt"),
                        "SavedAt", "CreatedAt", "SavedAtIso");
                    ModelValues.Write(model, FirstString(entry, "updated_at", "UpdatedAt"), "UpdatedAt", "UpdatedAtIso");
                }
                if (string.IsNullOrWhiteSpace(((AccountManifestEntry)model).TokenFile) ||
                    !IsPathInsideDirectory(((AccountManifestEntry)model).TokenFile, AppPaths.AccountsDir))
                {
                    ((AccountManifestEntry)model).TokenFile = AppPaths.SafeTokenFilePath(pair.Key);
                }
                manifest[pair.Key] = (AccountManifestEntry)model;
            }
            return manifest;
        }

        internal static AccountManifestEntry CreateManifestEntry(string key, string email, string label, AccountManifestEntry previous)
        {
            object entry = Activator.CreateInstance(typeof(AccountManifestEntry), true);
            string timestamp = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            string savedAt = ModelValues.Read(previous, timestamp, "SavedAt", "CreatedAt", "SavedAtIso");
            string previousLabel = ModelValues.Read(previous, "", "Label", "CustomLabel", "DisplayName");
            string previousTokenFile = ModelValues.Read<string>(previous, null, "TokenFile");
            ModelValues.Write(entry, key, "Key", "AccountKey");
            ModelValues.Write(entry, email, "Email", "AccountEmail");
            ModelValues.Write(entry, string.IsNullOrWhiteSpace(label) ? previousLabel : label.Trim(),
                "Label", "CustomLabel", "DisplayName");
            if (!string.IsNullOrWhiteSpace(previousTokenFile) && IsPathInsideDirectory(previousTokenFile, AppPaths.AccountsDir))
                ModelValues.Write(entry, Path.GetFullPath(previousTokenFile), "TokenFile");
            ModelValues.Write(entry, savedAt, "SavedAt", "CreatedAt", "SavedAtIso");
            ModelValues.Write(entry, timestamp, "UpdatedAt", "UpdatedAtIso");
            return (AccountManifestEntry)entry;
        }

        internal static string ManifestEmail(AccountManifestEntry entry)
        {
            return ModelValues.Read<string>(entry, null, "Email", "AccountEmail");
        }

        public static void SaveManifest(Dictionary<string, AccountManifestEntry> manifest)
        {
            bool existed;
            var root = ReadJsonStrict(AppPaths.ManifestPath, out existed);
            object rawAccounts;
            Dictionary<string, object> wrapped = null;
            if (root.TryGetValue("accounts", out rawAccounts))
            {
                wrapped = Dictionary(rawAccounts);
                if (wrapped == null)
                    throw new IOException("manifest.json 中 accounts 字段格式无效，已中止写入以防覆盖数据");
            }
            var old = wrapped ?? root;
            var output = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in manifest)
            {
                var entry = Child(old, pair.Key) ?? new Dictionary<string, object>();
                entry["email"] = ManifestEmail(pair.Value);
                entry["label"] = ModelValues.Read(pair.Value, "", "Label", "CustomLabel", "DisplayName");
                string tokenFile = ModelValues.Read<string>(pair.Value, null, "TokenFile");
                entry["token_file"] = string.IsNullOrWhiteSpace(tokenFile) ? AppPaths.SafeTokenFilePath(pair.Key) : tokenFile;
                string savedAt = ModelValues.Read<string>(pair.Value, null, "SavedAt", "CreatedAt", "SavedAtIso");
                string updatedAt = ModelValues.Read<string>(pair.Value, null, "UpdatedAt", "UpdatedAtIso");
                if (!string.IsNullOrEmpty(savedAt))
                    entry["saved_at"] = savedAt;
                if (!string.IsNullOrEmpty(updatedAt))
                    entry["updated_at"] = updatedAt;
                output[pair.Key] = entry;
            }
            if (wrapped != null)
                root["accounts"] = output;
            else
                root = output;
            AtomicFs.WriteAllTextAtomic(AppPaths.ManifestPath, JsonHelper.Serialize(root));
        }

        public static Dictionary<string, object> ReadUsageCacheDict()
        {
            return ReadJson(AppPaths.UsageCachePath);
        }

        public static void MergeUsageCache(Dictionary<string, AccountUsage> updates, string activeKey)
        {
            UpdateCache(delegate(Dictionary<string, object> cache)
            {
                var accounts = Child(cache, "accounts") ?? new Dictionary<string, object>();
                var fetchedAt = Child(cache, "fetched_at") ?? new Dictionary<string, object>();
                double nowUnix = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
                foreach (var pair in updates)
                {
                    if (pair.Value == null || !pair.Value.HasAnyQuota)
                        continue;
                    var entry = pair.Value.ToCacheDict();
                    entry["updated_at"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                    accounts[pair.Key] = entry;
                    fetchedAt[pair.Key] = nowUnix;
                }
                cache["quota_summary_version"] = CacheVersion;
                if (!string.IsNullOrEmpty(activeKey))
                    cache["active_key"] = activeKey;
                cache["active_checked_at"] = nowUnix;
                cache["updated_at"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                cache["accounts"] = accounts;
                cache["fetched_at"] = fetchedAt;
                return true;
            });
        }

        public static void MergeUsageCache(Dictionary<string, AccountUsage> updates)
        {
            MergeUsageCache(updates, null);
        }

        internal static void RemoveUsageCacheEntry(string key)
        {
            UpdateCache(delegate(Dictionary<string, object> cache)
            {
                var accounts = Child(cache, "accounts");
                return accounts != null && accounts.Remove(key);
            });
        }

        internal static void MoveUnsavedUsage(string key, string email)
        {
            UpdateCache(delegate(Dictionary<string, object> cache)
            {
                var accounts = Child(cache, "accounts");
                var unsaved = Child(accounts, AppConstants.UnsavedAccountKey);
                if (unsaved == null)
                    return false;
                string savedEmail = FirstString(unsaved, "email");
                if (!string.IsNullOrEmpty(savedEmail) && savedEmail != "未保存的账号" &&
                    !string.Equals(email, savedEmail, StringComparison.OrdinalIgnoreCase))
                    return false;
                if (!accounts.ContainsKey(key))
                {
                    unsaved["email"] = email;
                    accounts[key] = unsaved;
                }
                accounts.Remove(AppConstants.UnsavedAccountKey);
                return true;
            });
        }

        private static void UpdateCache(Func<Dictionary<string, object>, bool> update)
        {
            using (var mutex = new Mutex(false, CacheMutex))
            {
                try { mutex.WaitOne(); }
                catch (AbandonedMutexException) { }
                try
                {
                    var cache = ReadUsageCacheDict();
                    if (update(cache))
                        AtomicFs.WriteAllTextAtomic(AppPaths.UsageCachePath, JsonHelper.Serialize(cache));
                }
                finally
                {
                    mutex.ReleaseMutex();
                }
            }
        }

        private static void RecalculateMetric(QuotaMetric metric, DateTime now)
        {
            if (metric == null || string.IsNullOrEmpty(metric.ResetIso))
                return;
            DateTimeOffset reset;
            if (!WinCredManager.TryParseTime(metric.ResetIso, out reset))
                return;
            if (reset <= new DateTimeOffset(now))
            {
                metric.UsedPct = 0;
                metric.RemainingPct = 100;
                metric.ResetSecs = 0;
                metric.ResetIso = "";
                metric.ResetTime = "";
                metric.ResetsIn = "已重置";
                return;
            }
            string countdown;
            string localReset;
            string cleanIso;
            int seconds;
            CountdownHelper.FormatCountdown(metric.ResetIso, now, out countdown, out localReset, out seconds, out cleanIso);
            metric.ResetsIn = countdown;
            metric.ResetTime = localReset;
            metric.ResetSecs = seconds;
            metric.ResetIso = cleanIso;
        }

        private static bool IsWeeklyResetHorizon(string resetIso, DateTimeOffset now)
        {
            DateTimeOffset reset;
            if (string.IsNullOrWhiteSpace(resetIso) || !WinCredManager.TryParseTime(resetIso, out reset))
                return false;
            return reset.Year > 1971 && (reset - now).TotalSeconds > FiveHourWindowMaxSeconds;
        }

        private static bool SameResetTime(string isoA, string isoB, double toleranceSeconds)
        {
            DateTimeOffset a;
            DateTimeOffset b;
            if (string.IsNullOrWhiteSpace(isoA) || string.IsNullOrWhiteSpace(isoB))
                return false;
            if (!WinCredManager.TryParseTime(isoA, out a) || !WinCredManager.TryParseTime(isoB, out b))
                return false;
            return a.Year > 1971 && b.Year > 1971 && Math.Abs((a - b).TotalSeconds) <= toleranceSeconds;
        }

        internal static void SanitizeUsageWindows(AccountUsage usage, DateTime now)
        {
            if (usage == null)
                return;
            var nowOffset = new DateTimeOffset(now);
            if (usage.Gemini5h != null && IsWeeklyResetHorizon(usage.Gemini5h.ResetIso, nowOffset))
            {
                if (usage.GeminiWeekly == null)
                {
                    var promoted = usage.Gemini5h.Clone();
                    promoted.Name = "Gemini Weekly";
                    usage.GeminiWeekly = promoted;
                }
                usage.Gemini5h = null;
                usage.Gemini5hFromModelFallback = false;
            }
            if (usage.Claude5h != null && IsWeeklyResetHorizon(usage.Claude5h.ResetIso, nowOffset))
            {
                if (usage.ClaudeWeekly == null)
                {
                    var promoted = usage.Claude5h.Clone();
                    promoted.Name = "Claude & GPT Weekly";
                    usage.ClaudeWeekly = promoted;
                }
                usage.Claude5h = null;
                usage.Claude5hFromModelFallback = false;
            }
        }

        private static void Recalculate(AccountUsage usage, DateTime now)
        {
            SanitizeUsageWindows(usage, now);
            RecalculateMetric(usage.Gemini5h, now);
            RecalculateMetric(usage.GeminiWeekly, now);
            RecalculateMetric(usage.Claude5h, now);
            RecalculateMetric(usage.ClaudeWeekly, now);
            usage.SyncCompatibilityQuotas();
        }

        public static string FindAgyBin()
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var paths = new List<string>((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator));
            paths.Add(Path.Combine(profile, ".local", "bin"));
            paths.Add(Path.Combine(profile, ".gemini", "bin"));
            paths.Add(Path.Combine(profile, ".gemini", "antigravity", "bin"));
            paths.Add(Path.Combine(local, "agy", "bin"));
            paths.Add(Path.Combine(local, "Programs", "Antigravity", "bin"));
            paths.Add(Path.Combine(local, "Programs", "antigravity", "bin"));
            paths.Add(Path.Combine(roaming, "Antigravity", "bin"));
            foreach (string entry in paths)
            {
                string directory = Environment.ExpandEnvironmentVariables(entry.Trim().Trim('"'));
                if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathRooted(directory))
                    continue;
                foreach (string file in new[] { "agy.exe", "agy.cmd" })
                {
                    try
                    {
                        string candidate = Path.Combine(directory, file);
                        if (File.Exists(candidate))
                            return candidate;
                    }
                    catch (ArgumentException)
                    {
                    }
                }
            }
            return null;
        }

        internal static string QuoteArgument(string value)
        {
            var result = new StringBuilder("\"");
            int backslashes = 0;
            foreach (char c in value)
            {
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }
                result.Append('\\', c == '"' ? (backslashes * 2) + 1 : backslashes);
                result.Append(c);
                backslashes = 0;
            }
            result.Append('\\', backslashes * 2);
            return result.Append('"').ToString();
        }

        public static AccountUsage FetchActiveUsageViaCli(string knownEmail)
        {
            string agy = FindAgyBin();
            if (agy == null)
                return null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(AppPaths.UsageProbeLogPath));
                var info = new ProcessStartInfo(agy,
                    "-p /usage --output-format json --log-file " + QuoteArgument(AppPaths.UsageProbeLogPath));
                if (agy.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
                    agy.EndsWith(".bat", StringComparison.OrdinalIgnoreCase))
                {
                    info.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
                    info.UseShellExecute = false;
                    info.EnvironmentVariables["ANTIGRAVITY_SWITCHER_AGY_PATH"] = agy;
                    info.EnvironmentVariables["ANTIGRAVITY_SWITCHER_USAGE_LOG"] = AppPaths.UsageProbeLogPath;
                    info.Arguments = "/d /v:off /s /c \"\"%ANTIGRAVITY_SWITCHER_AGY_PATH%\" " +
                        "-p /usage --output-format json --log-file \"%ANTIGRAVITY_SWITCHER_USAGE_LOG%\"\"";
                }
                info.CreateNoWindow = true;
                info.UseShellExecute = false;
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;
                info.StandardOutputEncoding = Encoding.UTF8;
                using (var process = Process.Start(info))
                {
                    if (process == null)
                        return null;
                    Task<string> stdout = process.StandardOutput.ReadToEndAsync();
                    Task<string> stderr = process.StandardError.ReadToEndAsync();
                    var elapsed = Stopwatch.StartNew();
                    if (!process.WaitForExit(25000))
                    {
                        try { process.Kill(); }
                        catch (InvalidOperationException) { }
                        return null;
                    }
                    int remaining = Math.Max(0, 25000 - (int)elapsed.ElapsedMilliseconds);
                    if (!Task.WaitAll(new Task[] { stdout, stderr }, remaining) || process.ExitCode != 0)
                        return null;
                    var root = JsonHelper.DeserializeDict(stdout.Result);
                    var data = Child(Child(root, "command"), "data");
                    if (data == null)
                        return null;
                    var usage = new AccountUsage
                    {
                        Email = FirstString(data, "email", "accountEmail"),
                        Tier = FirstString(data, "tier", "plan", "subscriptionTier")
                    };
                    if (string.IsNullOrWhiteSpace(usage.Email))
                        usage.Email = knownEmail;
                    var groups = JsonHelper.GetArray(data, "groups");
                    if (groups != null)
                    {
                        foreach (object value in groups)
                        {
                            var group = Dictionary(value);
                            if (group == null)
                                continue;
                            string hint = FirstString(group, "id", "name", "label", "title", "modelFamily", "groupId");
                            ApplyBuckets(usage, group, hint);
                        }
                    }
                    return FinishUsage(usage);
                }
            }
            catch (System.ComponentModel.Win32Exception) { return null; }
            catch (IOException) { return null; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (AggregateException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        private static AccountUsage FinishUsage(AccountUsage usage)
        {
            Recalculate(usage, DateTime.UtcNow);
            return usage.HasAnyQuota ? usage : null;
        }

        private static void ApplyBuckets(AccountUsage usage, Dictionary<string, object> source, string hint)
        {
            var buckets = JsonHelper.GetArray(source, "buckets") ?? JsonHelper.GetArray(source, "quotaBuckets");
            if (buckets == null)
                return;
            foreach (object value in buckets)
            {
                var bucket = Dictionary(value);
                if (bucket != null)
                    ApplyBucket(usage, bucket, hint, false);
            }
        }

        private static void ApplyBucket(AccountUsage usage, Dictionary<string, object> bucket, string hint, bool fromModelFallback)
        {
            if (fromModelFallback && ReadFlag(bucket, false, "isInternal"))
                return;
            string name = FirstString(bucket, "displayName", "label", "name", "title", "bucketId", "id", "modelId");
            string bucketId = FirstString(bucket, "bucketId", "id", "modelId").ToLowerInvariant();
            string family = (hint + " " + name + " " + bucketId + " " + FirstString(bucket, "model", "modelFamily")).ToLowerInvariant();
            bool claude = family.Contains("claude") || family.Contains("anthropic") || bucketId.Contains("3p") || family.Contains("gpt");
            if (!claude && !family.Contains("gemini") && !family.Contains("flash") && !family.Contains("pro"))
                return;
            string window = (FirstString(bucket, "window", "windowType", "windowLabel", "period", "duration", "tokenType") +
                " " + bucketId + " " + name + " " + hint).ToLowerInvariant();
            bool weekly = window.Contains("week") || window.Contains("7d") || window.Contains("7-day") ||
                window.Contains("168h") || window.Contains("周");
            double duration;
            if (!weekly && (TryNumber(bucket, "windowSeconds", out duration) ||
                TryNumber(bucket, "durationSeconds", out duration)))
                weekly = duration >= 7 * 24 * 3600;
            var details = Child(bucket, "quotaInfo") ?? Child(bucket, "quota") ?? bucket;
            double remaining;
            if (TryNumber(details, "remainingFraction", out remaining) ||
                TryNumber(details, "remaining_fraction", out remaining))
                remaining *= 100;
            else if (!(TryNumber(details, "remainingPercent", out remaining) ||
                TryNumber(details, "remainingPercentage", out remaining) ||
                TryNumber(details, "remainingPct", out remaining) ||
                TryNumber(details, "remaining_pct", out remaining) ||
                TryNumber(details, "percentRemaining", out remaining) ||
                TryNumber(details, "remaining", out remaining)))
            {
                if (TryNumber(details, "usedFraction", out remaining) ||
                    TryNumber(details, "used_fraction", out remaining))
                    remaining *= 100;
                else if (!(TryNumber(details, "usedPercent", out remaining) ||
                    TryNumber(details, "usedPercentage", out remaining) ||
                    TryNumber(details, "used_pct", out remaining)))
                    return;
                remaining = 100 - remaining;
            }
            string resetIso = FirstString(details, "resetTime", "resetAt", "resetIso", "reset_iso", "reset_time");
            if (string.IsNullOrEmpty(resetIso))
                resetIso = FirstString(bucket, "resetTime", "resetAt", "resetIso", "reset_iso", "reset_time");
            if (fromModelFallback)
            {
                string modelKey = (hint ?? "").ToLowerInvariant();
                if ((modelKey.Contains("preview") || modelKey.Contains("tab_")) &&
                    remaining >= 99.9 && string.IsNullOrEmpty(resetIso))
                    return;
                if (!weekly && IsWeeklyResetHorizon(resetIso, DateTimeOffset.UtcNow))
                    weekly = true;
            }
            var metric = new QuotaMetric
            {
                Name = claude ? (weekly ? "Claude & GPT Weekly" : "Claude & GPT 5h")
                    : (weekly ? "Gemini Weekly" : "Gemini 5h"),
                RemainingPct = (int)Math.Round(Math.Max(0, Math.Min(100, remaining))),
                ResetIso = resetIso
            };
            metric.UsedPct = 100 - metric.RemainingPct;

            QuotaMetric old = claude ? (weekly ? usage.ClaudeWeekly : usage.Claude5h) :
                (weekly ? usage.GeminiWeekly : usage.Gemini5h);
            if (old != null)
            {
                double oldPct = old.RemainingPct.HasValue ? old.RemainingPct.Value : 100.0;
                double newPct = metric.RemainingPct.HasValue ? metric.RemainingPct.Value : 100.0;
                if (oldPct < newPct || (Math.Abs(oldPct - newPct) < 0.001 &&
                    (!string.IsNullOrEmpty(old.ResetIso) || string.IsNullOrEmpty(metric.ResetIso))))
                    return;
            }
            if (claude && weekly)
                usage.ClaudeWeekly = metric;
            else if (claude)
            {
                usage.Claude5h = metric;
                if (fromModelFallback)
                    usage.Claude5hFromModelFallback = true;
            }
            else if (weekly)
                usage.GeminiWeekly = metric;
            else
            {
                usage.Gemini5h = metric;
                if (fromModelFallback)
                    usage.Gemini5hFromModelFallback = true;
            }
        }

        private static Dictionary<string, object> PostJson(string action, string accessToken, int timeoutMs,
            Dictionary<string, object> body, out HttpStatusCode status)
        {
            status = 0;
            if (string.IsNullOrEmpty(accessToken))
                return null;
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(CodeAssistUrl + action);
                request.Method = "POST";
                request.Timeout = Math.Max(1, timeoutMs);
                request.ReadWriteTimeout = request.Timeout;
                request.ContentType = "application/json";
                request.UserAgent = "antigravity";
                request.AllowAutoRedirect = false;
                request.Headers[HttpRequestHeader.Authorization] = "Bearer " + accessToken;
                byte[] bytes = Encoding.UTF8.GetBytes(JsonHelper.Serialize(body));
                request.ContentLength = bytes.Length;
                using (var stream = request.GetRequestStream())
                    stream.Write(bytes, 0, bytes.Length);
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    status = response.StatusCode;
                    return JsonHelper.DeserializeDict(reader.ReadToEnd());
                }
            }
            catch (WebException ex)
            {
                using (var response = ex.Response as HttpWebResponse)
                {
                    if (response != null)
                        status = response.StatusCode;
                }
                return null;
            }
            catch (IOException) { return null; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        public static AccountUsage FetchAntigravityUsageHttp(string tokenStr, string knownEmail, int timeoutMs)
        {
            string updatedToken;
            return FetchAntigravityUsageHttp(tokenStr, knownEmail, timeoutMs, out updatedToken);
        }

        internal static AccountUsage FetchAntigravityUsageHttp(string tokenStr, string knownEmail, int timeoutMs, out string updatedToken)
        {
            updatedToken = null;
            string workingToken = tokenStr;
            string accessToken = WinCredManager.AccessToken(workingToken);
            var request = new Dictionary<string, object>();
            HttpStatusCode status;
            var models = PostJson("fetchAvailableModels", accessToken, timeoutMs, request, out status);
            bool attemptedRefresh = status == HttpStatusCode.Unauthorized || status == HttpStatusCode.Forbidden ||
                string.IsNullOrEmpty(accessToken);
            if (attemptedRefresh)
            {
                bool refreshed;
                string updated = WinCredManager.RefreshTokenPayloadIfNeeded(workingToken, int.MaxValue, out refreshed);
                if (refreshed)
                {
                    workingToken = updated;
                    updatedToken = updated;
                    accessToken = WinCredManager.AccessToken(updated);
                    models = PostJson("fetchAvailableModels", accessToken, timeoutMs, request, out status);
                }
            }

            string project = models == null ? "" : FirstString(models, "project", "cloudaicompanionProject");
            if (!string.IsNullOrEmpty(project))
                request["project"] = project;
            var summary = PostJson("retrieveUserQuotaSummary", accessToken, timeoutMs, request, out status);
            if (!attemptedRefresh && (status == HttpStatusCode.Unauthorized || status == HttpStatusCode.Forbidden))
            {
                bool refreshed;
                string updated = WinCredManager.RefreshTokenPayloadIfNeeded(workingToken, int.MaxValue, out refreshed);
                if (refreshed)
                {
                    updatedToken = updated;
                    summary = PostJson("retrieveUserQuotaSummary", WinCredManager.AccessToken(updated),
                        timeoutMs, request, out status);
                }
            }
            var usage = new AccountUsage { Email = knownEmail };
            if (summary != null)
            {
                var data = Child(summary, "quotaSummary") ?? Child(summary, "data") ?? summary;
                usage.Tier = FirstString(data, "tier", "plan", "subscriptionTier");
                ApplyBuckets(usage, data, "");
                var groups = JsonHelper.GetArray(data, "groups");
                if (groups != null)
                {
                    foreach (object value in groups)
                    {
                        var group = Dictionary(value);
                        if (group != null)
                            ApplyBuckets(usage, group, FirstString(group, "id", "name", "label", "title", "modelFamily"));
                    }
                }
                foreach (string key in new[] { "gemini_5h", "gemini_weekly", "claude_5h", "claude_weekly" })
                {
                    var bucket = Child(data, key);
                    if (bucket != null)
                        ApplyBucket(usage, bucket, key, false);
                }
            }
            var modelMap = Child(models, "models");
            if (modelMap != null)
            {
                var modelUsage = new AccountUsage { Email = knownEmail };
                foreach (var pair in modelMap)
                {
                    var model = Dictionary(pair.Value);
                    if (model != null && Child(model, "quotaInfo") != null)
                        ApplyBucket(modelUsage, model, pair.Key, true);
                }
                usage = MergeWindows(usage, modelUsage);
            }
            if (string.IsNullOrEmpty(usage.Tier) && models != null)
                usage.Tier = FirstString(models, "tier", "plan", "subscriptionTier");
            return FinishUsage(usage);
        }

        private static QuotaMetric PreserveWindowFromCache(QuotaMetric cachedMetric, QuotaMetric sibling5h, bool isWeekly, DateTime now)
        {
            if (cachedMetric == null || !cachedMetric.RemainingPct.HasValue)
                return null;
            var copy = cachedMetric.Clone();
            DateTimeOffset cachedReset;
            bool hasReset = WinCredManager.TryParseTime(copy.ResetIso, out cachedReset) && cachedReset.Year > 1971;
            if (hasReset)
            {
                if (cachedReset > new DateTimeOffset(now))
                {
                    RecalculateMetric(copy, now);
                    return copy;
                }
                if (!isWeekly || sibling5h == null || !sibling5h.RemainingPct.HasValue || sibling5h.RemainingPct.Value >= 100)
                {
                    RecalculateMetric(copy, now);
                    return copy;
                }
                return null;
            }
            if (cachedMetric.RemainingPct.Value >= 100 &&
                (!isWeekly || sibling5h == null || !sibling5h.RemainingPct.HasValue || sibling5h.RemainingPct.Value >= 100))
                return copy;
            return null;
        }

        public static void PreserveGeminiWeekly(AccountUsage fresh, AccountUsage cached)
        {
            if (fresh == null)
                return;
            DateTime now = DateTime.UtcNow;
            SanitizeUsageWindows(fresh, now);
            if (cached == null)
            {
                fresh.SyncCompatibilityQuotas();
                return;
            }
            var cachedClean = new AccountUsage
            {
                Email = cached.Email,
                Gemini5h = cached.Gemini5h != null ? cached.Gemini5h.Clone() : null,
                GeminiWeekly = cached.GeminiWeekly != null ? cached.GeminiWeekly.Clone() : null,
                Claude5h = cached.Claude5h != null ? cached.Claude5h.Clone() : null,
                ClaudeWeekly = cached.ClaudeWeekly != null ? cached.ClaudeWeekly.Clone() : null
            };
            SanitizeUsageWindows(cachedClean, now);

            // Last-5h-of-week guard: route model-fallback <=5.5h reset to weekly if it matches cached weekly timestamp.
            if (fresh.Gemini5hFromModelFallback && fresh.Gemini5h != null && fresh.GeminiWeekly == null &&
                cachedClean.GeminiWeekly != null &&
                SameResetTime(fresh.Gemini5h.ResetIso, cachedClean.GeminiWeekly.ResetIso, 120) &&
                !SameResetTime(fresh.Gemini5h.ResetIso, cachedClean.Gemini5h != null ? cachedClean.Gemini5h.ResetIso : null, 120))
            {
                var moved = fresh.Gemini5h.Clone();
                moved.Name = "Gemini Weekly";
                fresh.GeminiWeekly = moved;
                fresh.Gemini5h = null;
                fresh.Gemini5hFromModelFallback = false;
            }
            if (fresh.Claude5hFromModelFallback && fresh.Claude5h != null && fresh.ClaudeWeekly == null &&
                cachedClean.ClaudeWeekly != null &&
                SameResetTime(fresh.Claude5h.ResetIso, cachedClean.ClaudeWeekly.ResetIso, 120) &&
                !SameResetTime(fresh.Claude5h.ResetIso, cachedClean.Claude5h != null ? cachedClean.Claude5h.ResetIso : null, 120))
            {
                var moved = fresh.Claude5h.Clone();
                moved.Name = "Claude & GPT Weekly";
                fresh.ClaudeWeekly = moved;
                fresh.Claude5h = null;
                fresh.Claude5hFromModelFallback = false;
            }

            if (fresh.GeminiWeekly == null)
                fresh.GeminiWeekly = PreserveWindowFromCache(cachedClean.GeminiWeekly, fresh.Gemini5h, true, now);
            if (fresh.Gemini5h == null)
                fresh.Gemini5h = PreserveWindowFromCache(cachedClean.Gemini5h, null, false, now);
            if (fresh.ClaudeWeekly == null)
                fresh.ClaudeWeekly = PreserveWindowFromCache(cachedClean.ClaudeWeekly, fresh.Claude5h, true, now);
            if (fresh.Claude5h == null)
                fresh.Claude5h = PreserveWindowFromCache(cachedClean.Claude5h, null, false, now);

            fresh.SyncCompatibilityQuotas();
        }

        private static AccountUsage CachedUsage(Dictionary<string, object> accounts, string key, string email, DateTime now)
        {
            var data = Child(accounts, key);
            if (data == null)
                return new AccountUsage { Email = email, IsSnapshot = true };
            string cachedEmail = FirstString(data, "email");
            if (key == AppConstants.UnsavedAccountKey && !string.IsNullOrWhiteSpace(cachedEmail) &&
                !string.Equals(email, cachedEmail, StringComparison.OrdinalIgnoreCase))
                return new AccountUsage { Email = email, IsSnapshot = true };
            var usage = AccountUsage.FromCacheDict(data, email);
            if (usage == null)
                return new AccountUsage { Email = email, IsSnapshot = true };
            usage.IsSnapshot = true;
            Recalculate(usage, now);
            return usage;
        }

        private static bool IsRecent(Dictionary<string, object> cache, Dictionary<string, object> accounts, string key, DateTime now, int maxAgeSecs)
        {
            var fetchedAt = Child(cache, "fetched_at");
            double? unixTs = JsonHelper.GetDouble(fetchedAt, key);
            if (unixTs.HasValue && unixTs.Value > 0)
            {
                DateTimeOffset fetched = new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(unixTs.Value);
                double unixAge = (new DateTimeOffset(now) - fetched).TotalSeconds;
                if (unixAge >= 0 && unixAge < maxAgeSecs)
                    return true;
            }
            var entry = Child(accounts, key);
            DateTimeOffset updated;
            if (entry == null || !WinCredManager.TryParseTime(
                FirstString(entry, "updated_at", "fetched_at", "timestamp"), out updated))
                return false;
            double age = (new DateTimeOffset(now) - updated).TotalSeconds;
            return age >= 0 && age < maxAgeSecs;
        }

        internal static string MatchSavedAccount(string activeToken, Dictionary<string, AccountManifestEntry> manifest)
        {
            if (string.IsNullOrWhiteSpace(activeToken))
                return null;
            foreach (var pair in manifest)
            {
                string saved = ReadSavedToken(pair.Key, pair.Value);
                if (!string.IsNullOrWhiteSpace(saved) &&
                    WinCredManager.TokensSameAccount(activeToken, saved, ManifestEmail(pair.Value)))
                    return pair.Key;
            }
            return AppConstants.UnsavedAccountKey;
        }

        internal static string ReadSavedToken(string key)
        {
            return ReadSavedToken(key, null);
        }

        internal static string ReadSavedToken(string key, AccountManifestEntry entry)
        {
            string path = ResolveTokenFilePath(key, entry);
            if (string.IsNullOrEmpty(path))
                return null;
            string token = AtomicFs.ReadAllTextSafe(path);
            return token == null ? null : token.Trim();
        }

        private static void PersistRefreshedTokenSafely(string key, AccountManifestEntry entry, string originalToken, string updatedToken, bool isActive)
        {
            if (string.IsNullOrWhiteSpace(updatedToken) || string.Equals(updatedToken, originalToken, StringComparison.Ordinal))
                return;
            try
            {
                SwitcherEngine.TryRunWithSwitchLock(delegate
                {
                    if (!string.IsNullOrWhiteSpace(key) && key != AppConstants.UnsavedAccountKey)
                    {
                        string path = ResolveTokenFilePath(key, entry);
                        if (!string.IsNullOrEmpty(path) && IsPathInsideDirectory(path, AppPaths.AccountsDir) && File.Exists(path))
                        {
                            string currentOnDisk = AtomicFs.ReadAllTextSafe(path);
                            if (currentOnDisk != null && string.Equals(currentOnDisk, originalToken, StringComparison.Ordinal))
                                AtomicFs.WriteAllTextAtomic(path, updatedToken);
                        }
                    }
                    if (isActive)
                    {
                        string currentActive = WinCredManager.GetActiveToken();
                        if (string.Equals(currentActive, originalToken, StringComparison.Ordinal))
                        {
                            string err;
                            WinCredManager.SetActiveToken(updatedToken, out err);
                        }
                    }
                });
            }
            catch (Exception)
            {
                DiagnosticLogger.LogSwitch("could not persist refreshed token after quota query");
            }
        }

        private static string AccountEmail(string key, string token, Dictionary<string, AccountManifestEntry> manifest)
        {
            AccountManifestEntry entry;
            string email = key != null && manifest.TryGetValue(key, out entry) ? ManifestEmail(entry) : null;
            if (!string.IsNullOrWhiteSpace(email))
                return email;
            email = WinCredManager.TokenEmail(token);
            return string.IsNullOrWhiteSpace(email) ? (key == AppConstants.UnsavedAccountKey ? "未保存的账号" : key) : email;
        }

        private static QuotaAccountView MakeView(string key, AccountUsage usage, bool active)
        {
            return new QuotaAccountView
            {
                Key = key,
                Email = usage.Email,
                IsActive = active,
                IsSnapshot = usage.IsSnapshot && usage.HasAnyQuota,
                Gemini5h = usage.Gemini5h,
                GeminiWeekly = usage.GeminiWeekly,
                Claude5h = usage.Claude5h,
                ClaudeWeekly = usage.ClaudeWeekly
            };
        }

        private static UsageSnapshot MakeSnapshot(string activeKey, bool lowRisk, IEnumerable<string> keys,
            Dictionary<string, AccountUsage> usages)
        {
            var snapshot = new UsageSnapshot { ActiveKey = activeKey, LowRiskMode = lowRisk };
            if (activeKey != null)
                snapshot.Accounts.Add(MakeView(activeKey, usages[activeKey], true));
            foreach (string key in keys)
            {
                if (key != activeKey)
                    snapshot.Accounts.Add(MakeView(key, usages[key], false));
            }
            return snapshot;
        }

        public static UsageSnapshot LoadLocalSnapshot(out bool needsRefresh)
        {
            return LoadSnapshot(false, false, null, out needsRefresh);
        }

        public static UsageSnapshot CollectAllAccountsUsage(bool forceRefresh, bool? lowRiskOverride)
        {
            bool needsRefresh;
            return LoadSnapshot(true, forceRefresh, lowRiskOverride, out needsRefresh);
        }

        private static UsageSnapshot LoadSnapshot(bool network, bool force, bool? lowRiskOverride, out bool needsRefresh)
        {
            DateTime now = DateTime.UtcNow;
            bool lowRisk = lowRiskOverride ?? LowRiskEnabled(LoadSettings());
            var manifest = LoadManifest();
            var keys = new List<string>(manifest.Keys);
            keys.Sort(StringComparer.OrdinalIgnoreCase);
            string token = WinCredManager.GetActiveToken();
            string activeKey = MatchSavedAccount(token, manifest);
            var cache = ReadUsageCacheDict();
            var cachedAccounts = Child(cache, "accounts") ?? new Dictionary<string, object>();
            var usages = new Dictionary<string, AccountUsage>(StringComparer.OrdinalIgnoreCase);
            var fresh = new Dictionary<string, AccountUsage>(StringComparer.OrdinalIgnoreCase);
            needsRefresh = activeKey != null && !IsRecent(cache, cachedAccounts, activeKey, now, LocalCacheAgeSeconds);
            if (activeKey != null)
            {
                string email = AccountEmail(activeKey, token, manifest);
                AccountUsage cached = CachedUsage(cachedAccounts, activeKey, email, now);
                needsRefresh = needsRefresh || !cached.HasAnyQuota;
                AccountUsage result = null;
                if (network && (force || needsRefresh || !cached.HasAnyQuota))
                {
                    result = FetchActiveUsageViaCli(email);
                    if (result == null || !result.HasAllFourWindows)
                    {
                        string refreshedToken;
                        result = MergeWindows(result, FetchAntigravityUsageHttp(token, email, 3000, out refreshedToken));
                        AccountManifestEntry activeEntry;
                        manifest.TryGetValue(activeKey, out activeEntry);
                        PersistRefreshedTokenSafely(activeKey, activeEntry, token, refreshedToken, true);
                    }
                    if (!WinCredManager.TokensSameAccount(WinCredManager.GetActiveToken(), token, null))
                        return LoadLocalSnapshot(out needsRefresh);
                }
                if (result != null)
                {
                    PreserveGeminiWeekly(result, cached);
                    fresh[activeKey] = result;
                }
                usages[activeKey] = result ?? cached;
            }
            foreach (string key in keys)
            {
                if (key == activeKey)
                    continue;
                string email = AccountEmail(key, null, manifest);
                AccountUsage cached = CachedUsage(cachedAccounts, key, email, now);
                AccountUsage result = null;
                if (network && !lowRisk && (force || !IsRecent(cache, cachedAccounts, key, now, LocalCacheAgeSeconds)))
                {
                    AccountManifestEntry mfEntry;
                    manifest.TryGetValue(key, out mfEntry);
                    string saved = ReadSavedToken(key, mfEntry);
                    if (!string.IsNullOrWhiteSpace(saved))
                    {
                        string refreshedToken;
                        result = FetchAntigravityUsageHttp(saved, email, 3000, out refreshedToken);
                        PersistRefreshedTokenSafely(key, mfEntry, saved, refreshedToken, false);
                    }
                }
                if (result != null)
                {
                    PreserveGeminiWeekly(result, cached);
                    fresh[key] = result;
                }
                usages[key] = result ?? cached;
            }
            if (fresh.Count != 0)
                MergeUsageCache(fresh, activeKey);
            return MakeSnapshot(activeKey, lowRisk, keys, usages);
        }

        private static AccountUsage MergeWindows(AccountUsage usage, AccountUsage additional)
        {
            if (usage == null || additional == null)
                return usage ?? additional;
            if (usage.Gemini5h == null && additional.Gemini5h != null)
            {
                usage.Gemini5h = additional.Gemini5h;
                usage.Gemini5hFromModelFallback = additional.Gemini5hFromModelFallback;
            }
            usage.GeminiWeekly = usage.GeminiWeekly ?? additional.GeminiWeekly;
            if (usage.Claude5h == null && additional.Claude5h != null)
            {
                usage.Claude5h = additional.Claude5h;
                usage.Claude5hFromModelFallback = additional.Claude5hFromModelFallback;
            }
            usage.ClaudeWeekly = usage.ClaudeWeekly ?? additional.ClaudeWeekly;
            if (string.IsNullOrWhiteSpace(usage.Tier))
                usage.Tier = additional.Tier;
            usage.SyncCompatibilityQuotas();
            return usage;
        }

        public static AccountUsage SnapshotActiveAccount(bool allowCli, int maxAgeSecs, int httpTimeoutMs)
        {
            string token = WinCredManager.GetActiveToken();
            var manifest = LoadManifest();
            string key = MatchSavedAccount(token, manifest);
            if (key == null)
                return null;
            string email = AccountEmail(key, token, manifest);
            var cache = ReadUsageCacheDict();
            var accounts = Child(cache, "accounts") ?? new Dictionary<string, object>();
            var now = DateTime.UtcNow;
            var cached = CachedUsage(accounts, key, email, now);
            if (cached.HasAnyQuota && IsRecent(cache, accounts, key, now, maxAgeSecs))
                return cached;
            AccountUsage fresh = allowCli ? FetchActiveUsageViaCli(email) : null;
            if (fresh == null || !fresh.HasAllFourWindows)
            {
                string refreshedToken;
                fresh = MergeWindows(fresh, FetchAntigravityUsageHttp(token, email, httpTimeoutMs, out refreshedToken));
                AccountManifestEntry activeEntry;
                manifest.TryGetValue(key, out activeEntry);
                PersistRefreshedTokenSafely(key, activeEntry, token, refreshedToken, true);
            }
            if (fresh == null || !WinCredManager.TokensSameAccount(WinCredManager.GetActiveToken(), token, null))
                return cached;
            PreserveGeminiWeekly(fresh, cached);
            MergeUsageCache(new Dictionary<string, AccountUsage> { { key, fresh } });
            return fresh;
        }

        internal static Dictionary<string, object> SnapshotToJson(UsageSnapshot snapshot, bool activeOnly)
        {
            var accounts = new List<Dictionary<string, object>>();
            foreach (var view in snapshot.Accounts)
            {
                if (activeOnly && !view.IsActive)
                    continue;
                var usage = new AccountUsage
                {
                    Email = view.Email,
                    IsSnapshot = view.IsSnapshot,
                    Gemini5h = view.Gemini5h,
                    GeminiWeekly = view.GeminiWeekly,
                    Claude5h = view.Claude5h,
                    ClaudeWeekly = view.ClaudeWeekly
                };
                usage.SyncCompatibilityQuotas();
                var account = usage.ToCacheDict();
                account["key"] = view.Key;
                account["is_active"] = view.IsActive;
                account["is_snapshot"] = view.IsSnapshot;
                accounts.Add(account);
            }
            return new Dictionary<string, object>
            {
                { "quota_summary_version", CacheVersion }, { "active_key", snapshot.ActiveKey },
                { "low_risk_mode", snapshot.LowRiskMode }, { "accounts", accounts }
            };
        }

        public static void GenerateHtmlDashboard(UsageSnapshot snapshot, string activeKey)
        {
            var settings = LoadSettings();
            string theme = ThemeModeOf(settings);
            string material = BackdropStyleOf(settings);
            var html = new StringBuilder();
            html.Append("<!doctype html><html lang=\"zh-CN\" data-theme=\"").Append(theme)
                .Append("\" data-material=\"").Append(material).Append("\"><head><meta charset=\"utf-8\">");
            html.Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
            html.Append("<title>Antigravity 账号额度</title><style>");
            html.Append(":root{color-scheme:dark;--bg:#0a0b10;--bg-accent-1:rgba(10,132,255,.32);--bg-accent-2:rgba(48,209,88,.24);--bg-accent-3:rgba(191,90,242,.26);--surface:rgba(20,22,30,.36);--surface-solid:#1e1e22;--chrome:rgba(18,20,28,.44);--border:rgba(255,255,255,.22);--border-top:rgba(255,255,255,.55);--border-active:rgba(76,232,120,.58);--text:#f8f8fa;--text-2:#dfdfe6;--text-3:#a8a8b2;--track:rgba(255,255,255,.12);--green:#30d158;--orange:#ff9f0a;--red:#ff453a;--blue:#0a84ff;--badge-active-bg:rgba(48,209,88,.18);--badge-bg:rgba(255,255,255,.12);--blur:6px;--sat:200%;--shadow:0 14px 40px rgba(0,0,0,.38),inset 1px 1px 0 rgba(255,255,255,.36),inset -1px -1px 0 rgba(160,210,255,.18)}");
            html.Append("html[data-theme='light']{color-scheme:light;--bg:#dce6f7;--bg-accent-1:rgba(0,122,255,.28);--bg-accent-2:rgba(52,199,89,.24);--bg-accent-3:rgba(175,82,222,.22);--surface:rgba(255,255,255,.42);--surface-solid:#ffffff;--chrome:rgba(255,255,255,.48);--border:rgba(60,60,67,.16);--border-top:rgba(255,255,255,.95);--border-active:rgba(30,130,56,.46);--text:#161618;--text-2:#323238;--text-3:#52525c;--track:rgba(120,120,128,.20);--green:#1e8238;--orange:#d26c00;--red:#d70015;--blue:#0071ec;--badge-active-bg:rgba(30,130,56,.15);--badge-bg:rgba(120,120,128,.14);--shadow:0 12px 34px rgba(0,0,0,.10),inset 1px 1px 0 rgba(255,255,255,.92),inset -1px -1px 0 rgba(120,180,255,.26)}");
            html.Append("html[data-material='frosted']{--blur:32px;--sat:135%;--surface:rgba(28,28,34,.76);--chrome:rgba(24,24,30,.78);--border-top:rgba(255,255,255,.20);--shadow:0 10px 30px rgba(0,0,0,.28)}");
            html.Append("html[data-theme='light'][data-material='frosted']{--surface:rgba(255,255,255,.80);--chrome:rgba(248,248,252,.82);--shadow:0 8px 26px rgba(0,0,0,.08)}");
            html.Append("html[data-material='opaque']{--blur:0px;--sat:100%;--surface:var(--surface-solid);--chrome:var(--surface-solid);--border-top:var(--border);--shadow:0 6px 20px rgba(0,0,0,.14)}");
            html.Append("*{box-sizing:border-box}body{margin:0;min-height:100vh;background:var(--bg);color:var(--text);font:400 15px/1.45 -apple-system,BlinkMacSystemFont,'Segoe UI Variable Text','Microsoft YaHei UI',system-ui,sans-serif;-webkit-font-smoothing:antialiased;font-variant-numeric:tabular-nums;transition:background .28s ease,color .22s ease}");
            html.Append("html:not([data-material='opaque']) body{background-image:radial-gradient(660px 400px at 14% 8%,var(--bg-accent-1),transparent 65%),radial-gradient(580px 380px at 86% 18%,var(--bg-accent-2),transparent 65%),radial-gradient(620px 440px at 50% 92%,var(--bg-accent-3),transparent 68%)}");
            html.Append(".topbar{position:sticky;top:0;z-index:10;background:var(--chrome);backdrop-filter:blur(var(--blur)) saturate(var(--sat));-webkit-backdrop-filter:blur(var(--blur)) saturate(var(--sat));border-bottom:1px solid var(--border);padding:14px 24px;transition:background .25s ease,backdrop-filter .25s ease}");
            html.Append(".topbar-inner{max-width:780px;margin:0 auto;display:flex;align-items:center;justify-content:space-between;gap:12px;flex-wrap:wrap}");
            html.Append(".brand{display:flex;align-items:center;gap:12px}.brand-mark{width:32px;height:32px;border-radius:50%;background:linear-gradient(180deg,rgba(255,255,255,.22),rgba(255,255,255,.04));border:1px solid var(--border-top);display:grid;place-items:center;font-weight:700;font-size:15px}");
            html.Append("h1{margin:0;font-size:19px;font-weight:650;letter-spacing:-0.02em;line-height:1.2}.subtitle{font-size:12px;color:var(--text-3);margin-top:2px}");
            html.Append(".controls{display:flex;align-items:center;gap:8px;flex-wrap:wrap}.seg{display:inline-flex;padding:3px;border-radius:999px;background:var(--badge-bg);border:1px solid var(--border);box-shadow:inset 0 1px 0 rgba(255,255,255,.18)}.seg button{position:relative;overflow:hidden;appearance:none;border:0;background:transparent;color:var(--text-3);font:500 12px/1 inherit;padding:6px 12px;border-radius:999px;cursor:pointer;transition:background 220ms cubic-bezier(.32,.72,0,1),color 180ms ease,transform 260ms cubic-bezier(.34,1.56,.64,1)}.seg button.on{background:var(--surface);color:var(--text);box-shadow:0 2px 8px rgba(0,0,0,.22),inset 0 1px 0 var(--border-top)}.seg button:active{transform:scale(.92)}");
            html.Append(".pill-btn{position:relative;overflow:hidden;appearance:none;border:1px solid var(--border);border-top-color:var(--border-top);background:var(--badge-bg);color:var(--text);font:500 12.5px/1 inherit;padding:8px 14px;border-radius:999px;cursor:pointer;transition:transform 320ms cubic-bezier(.34,1.56,.64,1),background 180ms ease,box-shadow 180ms ease}.pill-btn:hover{background:rgba(120,120,128,.24);box-shadow:0 4px 16px rgba(0,0,0,.18)}.pill-btn:active{transform:scale(.91)}");
            html.Append(".ripple{position:absolute;border-radius:50%;pointer-events:none;background:radial-gradient(circle,rgba(255,255,255,.55) 0%,rgba(255,255,255,.18) 55%,transparent 72%);transform:translate(-50%,-50%) scale(0);animation:lgRipple 440ms cubic-bezier(.22,1,.36,1) forwards}@keyframes lgRipple{to{transform:translate(-50%,-50%) scale(2.8);opacity:0}}");
            html.Append("main{max-width:780px;margin:24px auto 48px;padding:0 20px;display:grid;gap:14px}");
            html.Append(".card{position:relative;overflow:hidden;background:var(--surface);backdrop-filter:blur(var(--blur)) saturate(var(--sat));-webkit-backdrop-filter:blur(var(--blur)) saturate(var(--sat));border:1px solid var(--border);border-top-color:var(--border-top);border-radius:18px;padding:18px 20px;box-shadow:var(--shadow);transition:transform 340ms cubic-bezier(.34,1.45,.64,1),border-color 200ms ease,background .25s ease}");
            html.Append(".card::before{content:'';position:absolute;inset:0;pointer-events:none;background:radial-gradient(280px circle at var(--mx,50%) var(--my,0%),rgba(255,255,255,.18),transparent 65%);opacity:var(--mo,0);transition:opacity 200ms ease}");
            html.Append("html[data-material='liquid'] .card{backdrop-filter:url(#lg-refract) blur(5px) saturate(210%);-webkit-backdrop-filter:blur(6px) saturate(210%)}");
            html.Append(".card.active{border-color:var(--border-active)}.card-head{display:flex;align-items:center;justify-content:space-between;gap:12px;padding-bottom:14px;border-bottom:1px solid var(--border)}");
            html.Append(".acct{display:flex;align-items:center;gap:10px;min-width:0}.dot{width:9px;height:9px;border-radius:50%;background:var(--green);box-shadow:0 0 0 4px var(--badge-active-bg);flex:0 0 auto}");
            html.Append("h2{margin:0;font-size:15px;font-weight:600;letter-spacing:-0.01em;overflow-wrap:anywhere}");
            html.Append(".badge{font-size:12px;font-weight:600;padding:4px 10px;border-radius:999px;background:var(--badge-bg);color:var(--text-3);white-space:nowrap}.badge.active{background:var(--badge-active-bg);color:var(--green)}");
            html.Append(".rows{display:grid;gap:14px;padding-top:16px}.row{display:grid;grid-template-columns:92px 1fr 1fr;align-items:center;gap:14px}");
            html.Append(".family{display:flex;align-items:center;gap:8px;font-size:14px;font-weight:600;color:var(--text-2)}.fdot{width:7px;height:7px;border-radius:50%}.fdot.g{background:#64d2ff}.fdot.c{background:#e0a86e}");
            html.Append(".metric{display:flex;align-items:center;gap:12px}.ring-wrap{position:relative;width:48px;height:48px;flex:0 0 auto}.ring-wrap svg{width:48px;height:48px;transform:rotate(-90deg)}");
            html.Append(".ring-track{fill:none;stroke:var(--track);stroke-width:4.5}.ring-val{fill:none;stroke-width:4.5;stroke-linecap:round;transition:stroke-dashoffset 520ms cubic-bezier(.32,.72,0,1)}");
            html.Append(".ring-pct{position:absolute;inset:0;display:grid;place-items:center;font-size:12px;font-weight:650}");
            html.Append(".m-label{font-size:13px;font-weight:600;color:var(--text-2)}.m-sub{font-size:12px;color:var(--text-3);margin-top:2px}.m-sub.reset{color:var(--green)}");
            html.Append("@media(max-width:560px){.row{grid-template-columns:1fr;gap:10px}}");
            html.Append("@media(prefers-reduced-motion:reduce){*{transition:none!important;animation:none!important}}");
            html.Append("@media(prefers-reduced-transparency:reduce){.topbar,.card{backdrop-filter:none;-webkit-backdrop-filter:none;background:var(--surface-solid)}}");
            html.Append("</style></head><body><svg width=\"0\" height=\"0\" style=\"position:absolute\"><defs><filter id=\"lg-refract\"><feTurbulence type=\"fractalNoise\" baseFrequency=\"0.012\" numOctaves=\"2\" result=\"n\"/><feDisplacementMap in=\"SourceGraphic\" in2=\"n\" scale=\"10\" xChannelSelector=\"R\" yChannelSelector=\"G\"/></filter></defs></svg>");
            html.Append("<header class=\"topbar\"><div class=\"topbar-inner\"><div class=\"brand\"><div class=\"brand-mark\">A</div><div><h1>Antigravity 账号额度</h1><div class=\"subtitle\">更新于 ");
            html.Append(WebUtility.HtmlEncode(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)));
            html.Append("</div></div></div><div class=\"controls\"><div class=\"seg\" id=\"matSeg\"><button data-m=\"liquid\">液态玻璃</button><button data-m=\"frosted\">毛玻璃</button><button data-m=\"opaque\">不透明</button></div><button class=\"pill-btn\" id=\"themeBtn\"></button><button class=\"pill-btn\" onclick=\"location.reload()\">刷新</button></div></div></header><main>");
            foreach (var account in snapshot.Accounts)
            {
                bool isActive = account.Key == activeKey;
                html.Append("<article class=\"card").Append(isActive ? " active" : "").Append("\"><div class=\"card-head\"><div class=\"acct\">");
                if (isActive)
                    html.Append("<span class=\"dot\"></span>");
                html.Append("<h2>").Append(WebUtility.HtmlEncode(account.Email)).Append("</h2></div>");
                if (isActive)
                    html.Append("<span class=\"badge active\">当前使用</span>");
                else if (account.IsSnapshot)
                    html.Append("<span class=\"badge\">快照</span>");
                html.Append("</div><div class=\"rows\">");
                WriteDashboardRow(html, "Gemini", "g", account.Gemini5h, account.GeminiWeekly);
                WriteDashboardRow(html, "Claude", "c", account.Claude5h, account.ClaudeWeekly);
                html.Append("</div></article>");
            }
            html.Append("</main><script>(function(){var r=document.documentElement,tb=document.getElementById('themeBtn'),bs=document.querySelectorAll('#matSeg button');function sync(){var t=r.getAttribute('data-theme'),m=r.getAttribute('data-material');tb.textContent=t==='light'?'暗色':'亮色';bs.forEach(function(b){b.classList.toggle('on',b.getAttribute('data-m')===m)})}function spawnRipple(el,ev){var rc=el.getBoundingClientRect(),sp=document.createElement('span');sp.className='ripple';var sz=Math.max(rc.width,rc.height);sp.style.width=sp.style.height=sz+'px';sp.style.left=(ev.clientX-rc.left)+'px';sp.style.top=(ev.clientY-rc.top)+'px';el.appendChild(sp);setTimeout(function(){sp.remove()},460)}document.querySelectorAll('button').forEach(function(b){b.addEventListener('pointerdown',function(ev){spawnRipple(b,ev)})});document.querySelectorAll('.card').forEach(function(c){c.addEventListener('pointermove',function(ev){var rc=c.getBoundingClientRect();c.style.setProperty('--mx',(ev.clientX-rc.left)+'px');c.style.setProperty('--my',(ev.clientY-rc.top)+'px');c.style.setProperty('--mo','1')});c.addEventListener('pointerleave',function(){c.style.setProperty('--mo','0')})});bs.forEach(function(b){b.onclick=function(){r.setAttribute('data-material',b.getAttribute('data-m'));sync()}});tb.onclick=function(){r.setAttribute('data-theme',r.getAttribute('data-theme')==='light'?'dark':'light');sync()};sync()})();</script></body></html>");
            AtomicFs.WriteAllTextAtomic(AppPaths.DashboardPath, html.ToString());
        }

        private static void WriteDashboardRow(StringBuilder html, string family, string dotClass, QuotaMetric fiveHours, QuotaMetric week)
        {
            html.Append("<div class=\"row\"><div class=\"family\"><span class=\"fdot ").Append(dotClass).Append("\"></span>")
                .Append(WebUtility.HtmlEncode(family)).Append("</div>");
            WriteDashboardCell(html, "5 小时", fiveHours);
            WriteDashboardCell(html, "周限额", week);
            html.Append("</div>");
        }

        private static void WriteDashboardCell(StringBuilder html, string windowLabel, QuotaMetric quota)
        {
            double pct = (quota != null && quota.RemainingPct.HasValue) ? Math.Max(0, Math.Min(100, quota.RemainingPct.Value)) : -1;
            string pctText = pct >= 0 ? pct.ToString("0", CultureInfo.InvariantCulture) + "%" : "—";
            string sub = (quota != null && !string.IsNullOrWhiteSpace(quota.ResetsIn) && quota.ResetsIn != "--") ? quota.ResetsIn : "—";
            string color = pct > 50 ? "var(--green)" : pct >= 20 ? "var(--orange)" : pct >= 0 ? "var(--red)" : "var(--track)";
            double circum = 2.0 * Math.PI * 19.0;
            double offset = pct >= 0 ? circum * (1.0 - pct / 100.0) : circum;
            string titleAttr = (quota != null && !string.IsNullOrEmpty(quota.ResetIso)) ? " title=\"" + WebUtility.HtmlEncode(quota.ResetIso) + "\"" : "";
            html.Append("<div class=\"metric\"").Append(titleAttr).Append("><div class=\"ring-wrap\"><svg viewBox=\"0 0 48 48\"><circle class=\"ring-track\" cx=\"24\" cy=\"24\" r=\"19\"/><circle class=\"ring-val\" cx=\"24\" cy=\"24\" r=\"19\" stroke=\"")
                .Append(color).Append("\" stroke-dasharray=\"").Append(circum.ToString("0.00", CultureInfo.InvariantCulture))
                .Append("\" stroke-dashoffset=\"").Append(offset.ToString("0.00", CultureInfo.InvariantCulture))
                .Append("\"/></svg><div class=\"ring-pct\">").Append(pctText).Append("</div></div><div><div class=\"m-label\">")
                .Append(WebUtility.HtmlEncode(windowLabel)).Append("</div><div class=\"m-sub").Append(sub == "已重置" ? " reset" : "").Append("\">")
                .Append(WebUtility.HtmlEncode(sub)).Append("</div></div></div>");
        }
    }

    // Keeps persisted field names independent of the model's CLR member names.
    internal static class ModelValues
    {
        private const BindingFlags MemberFlags = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance | BindingFlags.IgnoreCase;

        internal static T Read<T>(object model, T fallback, params string[] names)
        {
            if (model == null)
                return fallback;
            Type type = model.GetType();
            foreach (string name in names)
            {
                var property = type.GetProperty(name, MemberFlags);
                var field = type.GetField(name, MemberFlags);
                object value = property != null && property.CanRead ? property.GetValue(model, null) :
                    field == null ? null : field.GetValue(model);
                if (value is T)
                    return (T)value;
                if (typeof(T) == typeof(string) && value != null)
                {
                    if (value is DateTime)
                        return (T)(object)((DateTime)value).ToString("o", CultureInfo.InvariantCulture);
                    if (value is DateTimeOffset)
                        return (T)(object)((DateTimeOffset)value).ToString("o", CultureInfo.InvariantCulture);
                }
            }
            return fallback;
        }

        internal static void Write(object model, object value, params string[] names)
        {
            if (model == null)
                return;
            Type type = model.GetType();
            foreach (string name in names)
            {
                var property = type.GetProperty(name, MemberFlags);
                var field = type.GetField(name, MemberFlags);
                Type target = property != null && property.CanWrite ? property.PropertyType :
                    field != null && !field.IsInitOnly ? field.FieldType : null;
                if (target == null)
                    continue;
                object converted = value;
                if (value != null && !target.IsInstanceOfType(value))
                {
                    Type underlying = Nullable.GetUnderlyingType(target) ?? target;
                    DateTimeOffset expiry;
                    if (underlying != typeof(DateTime) && underlying != typeof(DateTimeOffset))
                        continue;
                    if (!WinCredManager.TryParseTime(value as string, out expiry))
                        continue;
                    converted = underlying == typeof(DateTime) ? (object)expiry.UtcDateTime : expiry;
                }
                if (property != null && property.CanWrite)
                    property.SetValue(model, converted, null);
                else
                    field.SetValue(model, converted);
                return;
            }
        }
    }
}
