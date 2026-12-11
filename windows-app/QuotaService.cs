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
            return (AppSettings)settings;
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

        internal static AppSettings UpdatePreferences(bool autoRefresh, bool lowRisk)
        {
            object settings = LoadSettings();
            ModelValues.Write(settings, autoRefresh, "AutoRefresh", "AutoRefreshEnabled");
            ModelValues.Write(settings, lowRisk, "LowRiskMode", "LowRisk", "LowRiskEnabled");
            SaveSettings((AppSettings)settings);
            return (AppSettings)settings;
        }

        public static Dictionary<string, AccountManifestEntry> LoadManifest()
        {
            var root = ReadJson(AppPaths.ManifestPath);
            var data = Child(root, "accounts") ?? root;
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
                if (string.IsNullOrWhiteSpace(((AccountManifestEntry)model).TokenFile))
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
            ModelValues.Write(entry, key, "Key", "AccountKey");
            ModelValues.Write(entry, email, "Email", "AccountEmail");
            ModelValues.Write(entry, string.IsNullOrWhiteSpace(label) ? previousLabel : label.Trim(),
                "Label", "CustomLabel", "DisplayName");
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
            var root = ReadJson(AppPaths.ManifestPath);
            var wrapped = Child(root, "accounts");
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
            string accessToken = WinCredManager.AccessToken(tokenStr);
            var request = new Dictionary<string, object>();
            HttpStatusCode status;
            var models = PostJson("fetchAvailableModels", accessToken, timeoutMs, request, out status);
            bool attemptedRefresh = status == HttpStatusCode.Unauthorized || status == HttpStatusCode.Forbidden ||
                string.IsNullOrEmpty(accessToken);
            if (attemptedRefresh)
            {
                bool refreshed;
                string updated = WinCredManager.RefreshTokenPayloadIfNeeded(tokenStr, int.MaxValue, out refreshed);
                if (refreshed)
                {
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
                string updated = WinCredManager.RefreshTokenPayloadIfNeeded(tokenStr, int.MaxValue, out refreshed);
                if (refreshed)
                    summary = PostJson("retrieveUserQuotaSummary", WinCredManager.AccessToken(updated),
                        timeoutMs, request, out status);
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
            if (string.IsNullOrWhiteSpace(key) || key == AppConstants.UnsavedAccountKey)
                return null;
            string explicitPath = entry != null ? entry.TokenFile : null;
            if (!string.IsNullOrWhiteSpace(explicitPath) && File.Exists(explicitPath))
            {
                string fromEntry = AtomicFs.ReadAllTextSafe(explicitPath);
                if (fromEntry != null)
                    return fromEntry.Trim();
            }
            string path = AppPaths.SafeTokenFilePath(key);
            if (string.IsNullOrEmpty(path))
                return null;
            string token = AtomicFs.ReadAllTextSafe(path);
            return token == null ? null : token.Trim();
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
                        result = MergeWindows(result, FetchAntigravityUsageHttp(token, email, 3000));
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
                        result = FetchAntigravityUsageHttp(saved, email, 3000);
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
                fresh = MergeWindows(fresh, FetchAntigravityUsageHttp(token, email, httpTimeoutMs));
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
            var html = new StringBuilder("<!doctype html><html lang=\"zh-CN\"><meta charset=\"utf-8\">");
            html.Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
            html.Append("<title>Antigravity 账号额度</title><style>");
            html.Append("body{background:#141821;color:#fff;font:16px system-ui;max-width:900px;margin:4rem auto;padding:0 1rem}");
            html.Append("article{background:#1b2232;border:1px solid #2a354d;border-radius:14px;padding:1rem 1.5rem;margin:1rem 0}");
            html.Append("h1{font-size:1.7rem}h2{font-size:1.15rem;overflow-wrap:anywhere}small{color:#b0bed0}table{width:100%;border-collapse:collapse}");
            html.Append("th,td{text-align:left;padding:.6rem;border-top:1px solid #2a354d}meter{width:6rem;margin-right:.5rem}</style>");
            html.Append("<h1>Antigravity 账号额度</h1>");
            foreach (var account in snapshot.Accounts)
            {
                html.Append("<article><h2>").Append(WebUtility.HtmlEncode(account.Email)).Append(" <small>");
                if (account.Key == activeKey)
                    html.Append("当前使用");
                else if (account.IsSnapshot)
                    html.Append("快照");
                html.Append("</small></h2><table><thead><tr><th>模型</th><th>5h</th><th>周</th></tr></thead><tbody>");
                WriteDashboardRow(html, "Gemini", account.Gemini5h, account.GeminiWeekly);
                WriteDashboardRow(html, "Claude", account.Claude5h, account.ClaudeWeekly);
                html.Append("</tbody></table></article>");
            }
            html.Append("</html>");
            AtomicFs.WriteAllTextAtomic(AppPaths.DashboardPath, html.ToString());
        }

        private static void WriteDashboardRow(StringBuilder html, string family, QuotaMetric fiveHours, QuotaMetric week)
        {
            html.Append("<tr><th>").Append(family).Append("</th>");
            WriteDashboardCell(html, fiveHours);
            WriteDashboardCell(html, week);
            html.Append("</tr>");
        }

        private static void WriteDashboardCell(StringBuilder html, QuotaMetric quota)
        {
            if (quota == null || !quota.RemainingPct.HasValue)
            {
                html.Append("<td>—</td>");
                return;
            }
            string pct = quota.RemainingPct.Value.ToString("0", CultureInfo.InvariantCulture);
            html.Append("<td title=\"").Append(WebUtility.HtmlEncode(quota.ResetIso)).Append("\"><meter min=\"0\" max=\"100\" value=\"")
                .Append(pct).Append("\"></meter>").Append(pct).Append("% <small>")
                .Append(WebUtility.HtmlEncode(quota.ResetsIn)).Append("</small></td>");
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
