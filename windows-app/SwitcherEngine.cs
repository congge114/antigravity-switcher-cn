using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AntigravitySwitcher
{
    internal static class SwitcherEngine
    {
        private const string SwitchMutexName = @"Local\AntigravitySwitcherCN_Switch";
        private static readonly HashSet<string> FlagsWithValues = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "--remote-debugging-port", "--proxy-server", "--proxy-bypass-list", "--proxy-pac-url",
            "--user-data-dir", "--extensions-dir", "--locale", "--lang", "--ozone-platform",
            "--enable-features", "--disable-features", "--log-level"
        };
        private static readonly HashSet<string> BooleanFlags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "--disable-gpu", "--disable-extensions", "--disable-telemetry", "--disable-updates",
            "--no-proxy-server", "--proxy-auto-detect", "--force-renderer-accessibility"
        };

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CommandLineToArgvW(string commandLine, out int count);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);

        private static List<string> SplitCommandLine(string commandLine)
        {
            var args = new List<string>();
            if (string.IsNullOrWhiteSpace(commandLine))
                return args;
            int count;
            IntPtr pointer = CommandLineToArgvW(commandLine, out count);
            if (pointer == IntPtr.Zero)
                return args;
            try
            {
                for (int i = 1; i < count; i++)
                    args.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(pointer, IntPtr.Size * i)));
                return args;
            }
            finally
            {
                LocalFree(pointer);
            }
        }

        private static Dictionary<string, object> ReadConfiguration(string path)
        {
            try
            {
                if (!File.Exists(path))
                    return null;
                return JsonHelper.DeserializeDict(AtomicFs.ReadAllTextSafe(path));
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static bool HasDisabledSetting(Dictionary<string, object> values, params string[] keys)
        {
            if (values == null)
                return false;
            foreach (string key in keys)
            {
                object value;
                if (values.TryGetValue(key, out value) && value is bool && !(bool)value)
                    return true;
            }
            return false;
        }

        public static bool ShouldAddPowertoolsDebugPort()
        {
            if (!File.Exists(AppPaths.PowertoolsPluginManifest))
                return false;
            var config = ReadConfiguration(AppPaths.GeminiConfigPath);
            var settings = ReadConfiguration(AppPaths.PowertoolsSettingsPath);
            if (HasDisabledSetting(settings, "enabled", "autoDebugPort", "remoteDebugging", "enableRemoteDebugging"))
                return false;
            if (HasDisabledSetting(config, "powertools", "powertoolsEnabled"))
                return false;
            var plugins = config == null ? null : JsonHelper.GetDict(config, "plugins");
            if (HasDisabledSetting(plugins, "agy-powertools", "powertools", "antigravity-powertools"))
                return false;
            var agyPt = plugins == null ? null : JsonHelper.GetDict(plugins, "agy-powertools");
            if (HasDisabledSetting(agyPt, "enabled"))
                return false;
            var plugin = plugins == null ? null : JsonHelper.GetDict(plugins, "powertools");
            return !HasDisabledSetting(plugin, "enabled");
        }

        private static string CaptureRunningExe(List<string> capturedArgs)
        {
            try
            {
                using (var search = new ManagementObjectSearcher(
                    "SELECT ExecutablePath, CommandLine FROM Win32_Process WHERE Name = 'Antigravity.exe'"))
                using (var results = search.Get())
                {
                    foreach (ManagementObject process in results)
                    {
                        using (process)
                        {
                            string path = process["ExecutablePath"] as string;
                            string commandLine = process["CommandLine"] as string;
                            if (string.IsNullOrWhiteSpace(commandLine) || !File.Exists(path))
                                continue;
                            var args = SplitCommandLine(commandLine);
                            if (args.Exists(delegate(string x) {
                                return x.Equals("--type", StringComparison.OrdinalIgnoreCase) ||
                                    x.StartsWith("--type=", StringComparison.OrdinalIgnoreCase);
                            }))
                                continue;
                            for (int i = 0; i < args.Count; i++)
                            {
                                string arg = args[i];
                                int separator = arg.IndexOf('=');
                                string flag = separator < 0 ? arg : arg.Substring(0, separator);
                                if (BooleanFlags.Contains(arg))
                                    capturedArgs.Add(arg);
                                else if (FlagsWithValues.Contains(flag))
                                {
                                    if (separator >= 0)
                                        capturedArgs.Add(arg);
                                    else if (i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                                        capturedArgs.Add(arg + "=" + args[++i]);
                                }
                            }
                            return path;
                        }
                    }
                }
            }
            catch (ManagementException) { }
            catch (COMException) { }
            catch (UnauthorizedAccessException) { }
            catch (InvalidOperationException) { }

            string fallback = null;
            foreach (Process process in Process.GetProcessesByName("Antigravity"))
            {
                using (process)
                {
                    if (fallback != null)
                        continue;
                    try
                    {
                        string path = process.MainModule.FileName;
                        if (File.Exists(path))
                            fallback = path;
                    }
                    catch (System.ComponentModel.Win32Exception) { }
                    catch (InvalidOperationException) { }
                }
            }
            return fallback;
        }

        public static string ResolveAntigravityExe(out List<string> capturedArgs)
        {
            capturedArgs = new List<string>();
            string path = CaptureRunningExe(capturedArgs);
            if (path == null)
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                foreach (string directory in new[]
                {
                    Path.Combine(local, "Programs", "antigravity"),
                    Path.Combine(local, "Programs", "Antigravity"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Antigravity"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Antigravity")
                })
                {
                    string candidate = Path.Combine(directory, "Antigravity.exe");
                    if (!File.Exists(candidate))
                        continue;
                    path = candidate;
                    break;
                }
            }
            if (ShouldAddPowertoolsDebugPort() && !capturedArgs.Exists(delegate(string value) {
                return value.StartsWith("--remote-debugging-port=", StringComparison.OrdinalIgnoreCase);
            }))
                capturedArgs.Add("--remote-debugging-port=0");
            return path;
        }

        private static bool IsRunning()
        {
            Process[] processes = Process.GetProcessesByName("Antigravity");
            foreach (Process process in processes)
                process.Dispose();
            return processes.Length != 0;
        }

        private static void KillProcess(Process process)
        {
            try { process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        public static bool QuitAntigravityCleanly()
        {
            Process[] running = Process.GetProcessesByName("Antigravity");
            var graceful = new List<Process>();
            var taskkill = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "");
            taskkill.CreateNoWindow = true;
            taskkill.UseShellExecute = false;
            try
            {
                foreach (Process process in running)
                {
                    taskkill.Arguments = "/PID " + process.Id.ToString(CultureInfo.InvariantCulture);
                    try
                    {
                        var request = Process.Start(taskkill);
                        if (request != null)
                            graceful.Add(request);
                    }
                    catch (System.ComponentModel.Win32Exception) { }
                }
                var timer = Stopwatch.StartNew();
                while (timer.ElapsedMilliseconds < 3500 && IsRunning())
                    Thread.Sleep(80);
                foreach (Process process in Process.GetProcessesByName("Antigravity"))
                {
                    using (process)
                        KillProcess(process);
                }
                foreach (Process process in Process.GetProcesses())
                {
                    using (process)
                    {
                        try
                        {
                            if (process.ProcessName.StartsWith("language_server", StringComparison.OrdinalIgnoreCase) &&
                                process.MainModule.FileName.IndexOf("antigravity", StringComparison.OrdinalIgnoreCase) >= 0)
                                KillProcess(process);
                        }
                        catch (InvalidOperationException) { }
                        catch (System.ComponentModel.Win32Exception) { }
                    }
                }
                timer.Restart();
                while (timer.ElapsedMilliseconds < 700 && (IsRunning() || File.Exists(AppPaths.AntigravityLockfilePath)))
                    Thread.Sleep(80);
                Thread.Sleep(180);
                return !IsRunning();
            }
            finally
            {
                foreach (Process process in running)
                    process.Dispose();
                foreach (Process process in graceful)
                    process.Dispose();
            }
        }

        public static bool LaunchAntigravity(string exePath, List<string> args)
        {
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                return false;
            var quoted = new List<string>();
            if (args != null)
            {
                foreach (string arg in args)
                    quoted.Add(QuotaService.QuoteArgument(arg));
            }
            var info = new ProcessStartInfo(exePath, string.Join(" ", quoted));
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.WorkingDirectory = Path.GetDirectoryName(exePath);
            try
            {
                using (var launched = Process.Start(info))
                {
                    if (launched == null)
                        return false;
                    var timer = Stopwatch.StartNew();
                    do
                    {
                        if (IsRunning())
                            return true;
                        Thread.Sleep(80);
                    }
                    while (timer.ElapsedMilliseconds < 1200);
                    return IsRunning();
                }
            }
            catch (System.ComponentModel.Win32Exception) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        public static void SyncAppStorageEmail(string email)
        {
            var storage = ReadConfiguration(AppPaths.AppStoragePath);
            if (storage == null)
                return;
            storage["agy.onboarding.lastLoginUsername"] = email ?? "";
            AtomicFs.WriteAllTextAtomic(AppPaths.AppStoragePath, JsonHelper.Serialize(storage));
        }

        public static bool OpenAntigravity()
        {
            if (IsRunning())
                return true;
            List<string> args;
            string exe = ResolveAntigravityExe(out args);
            return LaunchAntigravity(exe, args);
        }

        private static Mutex AcquireSwitchMutex()
        {
            var mutex = new Mutex(false, SwitchMutexName);
            try
            {
                if (mutex.WaitOne(0))
                    return mutex;
            }
            catch (AbandonedMutexException)
            {
                return mutex;
            }
            mutex.Dispose();
            return null;
        }

        private static SwitchResult WithSwitchLock(Func<SwitchResult> operation)
        {
            using (var mutex = AcquireSwitchMutex())
            {
                if (mutex == null)
                    return Result(false, "有另一个账号操作正在进行");
                try
                {
                    return operation();
                }
                catch (Exception error)
                {
                    DiagnosticLogger.LogSwitch("account operation failed: " + DiagnosticLogger.Redact(error.Message));
                    return Result(false, DiagnosticLogger.Redact(error.Message));
                }
                finally
                {
                    mutex.ReleaseMutex();
                }
            }
        }

        private static SwitchResult Result(bool success, string message)
        {
            return new SwitchResult(success, message, "");
        }

        internal static bool ResultSucceeded(SwitchResult result)
        {
            return ModelValues.Read(result, false, "Success", "Ok", "Succeeded", "IsSuccess");
        }

        internal static string ResultMessage(SwitchResult result)
        {
            return ModelValues.Read(result, "", "Message", "Error", "ErrorMessage");
        }

        public static SwitchResult SwitchToAccount(string accountKey)
        {
            return WithSwitchLock(delegate
            {
                if (string.IsNullOrWhiteSpace(accountKey) || accountKey == AppConstants.UnsavedAccountKey)
                    return Result(false, "账号无效");
                var manifest = QuotaService.LoadManifest();
                AccountManifestEntry target;
                if (!manifest.TryGetValue(accountKey, out target))
                    return Result(false, "找不到已保存的账号");
                string targetToken = QuotaService.ReadSavedToken(accountKey, target);
                if (string.IsNullOrWhiteSpace(targetToken))
                    return Result(false, "找不到账号的凭据");
                string outgoing = WinCredManager.GetActiveToken();
                string email = QuotaService.ManifestEmail(target);
                if (WinCredManager.TokensSameAccount(outgoing, targetToken, email))
                    return Result(true, "已在使用该账号");
                List<string> args;
                string exe = ResolveAntigravityExe(out args);
                if (exe == null)
                    return Result(false, "找不到 Antigravity.exe");

                DiagnosticLogger.LogSwitch("switch started");
                var snapshot = Task.Run((Action)delegate
                {
                    try { QuotaService.SnapshotActiveAccount(false, 600, 1200); }
                    catch (Exception) { DiagnosticLogger.LogSwitch("outgoing quota snapshot failed"); }
                });
                var refresh = Task.Run(delegate
                {
                    bool refreshed;
                    return WinCredManager.RefreshTokenPayloadIfNeeded(targetToken, 120, out refreshed);
                });

                bool committed = false;
                bool wroteCredential = false;
                bool quit = false;
                try
                {
                    quit = QuitAntigravityCleanly();
                    Task.WaitAll(snapshot, refresh);
                    if (!quit)
                        return Result(false, "Antigravity 仍在运行");
                    DiagnosticLogger.LogSwitch("Antigravity stopped and preflight finished");

                    string finalOutgoing = WinCredManager.GetActiveToken();
                    if (!string.IsNullOrEmpty(finalOutgoing))
                        outgoing = finalOutgoing;
                    string previousKey = QuotaService.MatchSavedAccount(outgoing, manifest);
                    if (previousKey != null && previousKey != AppConstants.UnsavedAccountKey)
                        WriteSavedToken(previousKey, outgoing);
                    if (refresh.Result != targetToken)
                        WriteSavedToken(accountKey, refresh.Result);

                    string error;
                    if (!WinCredManager.SetActiveToken(refresh.Result, out error))
                        return Result(false, "无法写入 Windows 凭据管理器。 " + error);
                    wroteCredential = true;
                    DiagnosticLogger.LogSwitch("active credential updated");
                    SyncAppStorageEmail(email);
                    if (!LaunchAntigravity(exe, args))
                        return Result(false, "无法启动 Antigravity");

                    committed = true;
                    DiagnosticLogger.LogSwitch("switch completed");
                    return Result(true, "已切换到 " + email);
                }
                finally
                {
                    try { Task.WaitAll(snapshot, refresh); }
                    catch (AggregateException) { }
                    if (!committed && quit)
                        RestoreSession(exe, args, outgoing, wroteCredential);
                }
            });
        }

        private static void RestoreSession(string exe, List<string> args, string token, bool restoreCredential)
        {
            if (restoreCredential)
            {
                string error;
                bool restored = string.IsNullOrEmpty(token) ? WinCredManager.DeleteActiveToken() :
                    WinCredManager.SetActiveToken(token, out error);
                if (!restored)
                    DiagnosticLogger.LogSwitch("previous credential could not be restored");
                try { SyncAppStorageEmail(WinCredManager.TokenEmail(token)); }
                catch (Exception) { DiagnosticLogger.LogSwitch("previous login hint could not be restored"); }
            }
            if (!LaunchAntigravity(exe, args))
                DiagnosticLogger.LogSwitch("previous session could not be relaunched");
        }

        private static void WriteSavedToken(string key, string token)
        {
            string path = AppPaths.SafeTokenFilePath(key);
            if (string.IsNullOrEmpty(path))
                throw new IOException("账号凭据路径无效");
            AtomicFs.WriteAllTextAtomic(path, token);
        }

        private static string ResolveEmail(string token, Func<string, string> promptFallback)
        {
            string email = WinCredManager.TokenEmail(token);
            if (string.IsNullOrWhiteSpace(email))
                email = WinCredManager.ExtractEmailFromGoogleApi(token);
            if (string.IsNullOrWhiteSpace(email) && promptFallback != null)
                email = promptFallback("暂时无法读取当前账号邮箱。请输入账号邮箱。");
            return string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        }

        private static SwitchResult SaveToken(string token, string customLabel, Func<string, string> promptFallback)
        {
            if (string.IsNullOrWhiteSpace(token))
                return Result(false, "请先登录 Antigravity");
            var manifest = QuotaService.LoadManifest();
            string key = QuotaService.MatchSavedAccount(token, manifest);
            bool newAccount = key == null || key == AppConstants.UnsavedAccountKey;
            string email = newAccount ? ResolveEmail(token, promptFallback) : QuotaService.ManifestEmail(manifest[key]);
            if (email == null)
                return Result(false, "无法确定当前账号邮箱");
            if (newAccount)
            {
                foreach (var pair in manifest)
                {
                    if (string.Equals(email, QuotaService.ManifestEmail(pair.Value), StringComparison.OrdinalIgnoreCase))
                    {
                        key = pair.Key;
                        newAccount = false;
                        break;
                    }
                }
            }
            if (newAccount)
                key = string.IsNullOrWhiteSpace(customLabel) ? email : customLabel.Trim();
            string oldToken = QuotaService.ReadSavedToken(key);
            try
            {
                WriteSavedToken(key, token);
                manifest[key] = QuotaService.CreateManifestEntry(key, email, customLabel,
                    newAccount ? default(AccountManifestEntry) : manifest[key]);
                QuotaService.SaveManifest(manifest);
            }
            catch
            {
                try
                {
                    if (oldToken != null)
                        WriteSavedToken(key, oldToken);
                    else
                        File.Delete(AppPaths.SafeTokenFilePath(key));
                }
                catch (Exception) { DiagnosticLogger.LogSwitch("saved credential rollback failed"); }
                throw;
            }
            if (newAccount)
            {
                try { QuotaService.MoveUnsavedUsage(key, email); }
                catch (Exception) { DiagnosticLogger.LogSwitch("could not move the unsaved quota snapshot"); }
            }
            return Result(true, "已保存 " + email);
        }

        public static SwitchResult SaveCurrentAccount(string customLabel, Func<string, string> promptFallback)
        {
            return WithSwitchLock(delegate { return SaveToken(WinCredManager.GetActiveToken(), customLabel, promptFallback); });
        }

        public static SwitchResult DeleteSavedAccount(string key)
        {
            return WithSwitchLock(delegate
            {
                if (string.IsNullOrWhiteSpace(key) || key == AppConstants.UnsavedAccountKey)
                    return Result(false, "账号无效");
                var manifest = QuotaService.LoadManifest();
                AccountManifestEntry removed;
                if (!manifest.TryGetValue(key, out removed))
                    return Result(false, "找不到已保存的账号");
                string path = AppPaths.SafeTokenFilePath(key);
                if (string.IsNullOrEmpty(path))
                    return Result(false, "账号凭据路径无效");
                string staged = path + "." + Guid.NewGuid().ToString("N") + ".deleting";
                bool stagedToken = File.Exists(path);
                if (stagedToken)
                    File.Move(path, staged);
                try
                {
                    manifest.Remove(key);
                    QuotaService.SaveManifest(manifest);
                }
                catch
                {
                    if (stagedToken)
                        File.Move(staged, path);
                    throw;
                }
                if (stagedToken)
                    File.Delete(staged);
                QuotaService.RemoveUsageCacheEntry(key);
                return Result(true, "已移除 " + QuotaService.ManifestEmail(removed));
            });
        }

        public static SwitchResult LogoutAndRelaunch()
        {
            return LogoutAndRelaunch(null);
        }

        internal static SwitchResult LogoutAndRelaunch(Func<string, string> promptFallback)
        {
            return WithSwitchLock(delegate
            {
                List<string> args;
                string exe = ResolveAntigravityExe(out args);
                if (exe == null)
                    return Result(false, "找不到 Antigravity.exe");
                string token = WinCredManager.GetActiveToken();
                if (!string.IsNullOrWhiteSpace(token))
                {
                    var saved = SaveToken(token, null, promptFallback);
                    if (!ResultSucceeded(saved))
                        return saved;
                }

                if (!QuitAntigravityCleanly())
                    return Result(false, "Antigravity 仍在运行");
                bool relaunched = false;
                try
                {
                    if (!WinCredManager.DeleteActiveToken())
                        return Result(false, "无法清除当前 Windows 凭据");
                    SyncAppStorageEmail("");
                    relaunched = LaunchAntigravity(exe, args);
                    return relaunched ? Result(true, "请在 Antigravity 登录新账号") :
                        Result(false, "无法启动 Antigravity");
                }
                finally
                {
                    if (!relaunched)
                        RestoreSession(exe, args, token, true);
                }
            });
        }

        public static int RunSelfTest(string outFile)
        {
            var report = new StringBuilder();
            int errors = 0;
            RecordTest(report, ref errors, "CountdownHelper", delegate
            {
                DateTime now = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                string countdown;
                string local;
                string iso;
                int seconds;
                CountdownHelper.FormatCountdown(now.AddMinutes(90).ToString("o", CultureInfo.InvariantCulture),
                    now, out countdown, out local, out seconds, out iso);
                if (seconds != 5400 || string.IsNullOrWhiteSpace(countdown) ||
                    string.IsNullOrWhiteSpace(local) || string.IsNullOrWhiteSpace(iso))
                    throw new InvalidOperationException("90-minute reset did not produce a valid countdown");
            });
            RecordTest(report, ref errors, "ParseTokenIdentity / TokensSameAccount", delegate
            {
                string first = DummyToken("first", "test@example.invalid", "old");
                string same = DummyToken("first", "test@example.invalid", "new");
                string rotated = DummyToken("second", "test@example.invalid", "new");
                string other = DummyToken("third", "other@example.invalid", "new");
                if (object.Equals(WinCredManager.ParseTokenIdentity(first), default(TokenIdentity)) ||
                    WinCredManager.TokenEmail(first) != "test@example.invalid" ||
                    WinCredManager.AccessToken(first) != "old" ||
                    !WinCredManager.TokensSameAccount(first, same, null) ||
                    !WinCredManager.TokensSameAccount(first, rotated, "test@example.invalid") ||
                    WinCredManager.TokensSameAccount(first, other, "test@example.invalid") ||
                    !WinCredManager.TokensSameAccount("opaque", "opaque", null))
                    throw new InvalidOperationException("Offline credential identity did not match the fixtures");
            });
            RecordTest(report, ref errors, "PreserveGeminiWeekly", delegate
            {
                DateTime utcNow = DateTime.UtcNow;
                string iso2h = utcNow.AddHours(2).ToString("o", CultureInfo.InvariantCulture);
                string iso4h = utcNow.AddHours(4).ToString("o", CultureInfo.InvariantCulture);
                string iso48h = utcNow.AddHours(48).ToString("o", CultureInfo.InvariantCulture);

                var fresh = new AccountUsage { Gemini5h = new QuotaMetric { RemainingPct = 35, ResetIso = iso2h } };
                var cached = new AccountUsage
                {
                    Gemini5h = new QuotaMetric { RemainingPct = 60, ResetIso = iso2h },
                    GeminiWeekly = new QuotaMetric
                    {
                        RemainingPct = 62, ResetIso = utcNow.AddHours(20).ToString("o", CultureInfo.InvariantCulture)
                    }
                };
                QuotaService.PreserveGeminiWeekly(fresh, cached);
                if (fresh.GeminiWeekly == null || fresh.GeminiWeekly.RemainingPct != 62 ||
                    object.ReferenceEquals(fresh.GeminiWeekly, cached.GeminiWeekly))
                    throw new InvalidOperationException("A future cached weekly quota was not carried forward");

                // Poisoned 5h (>5.5h reset) must be promoted to weekly, preserving valid cached 5h.
                var poisoned = new AccountUsage
                {
                    Gemini5h = new QuotaMetric { RemainingPct = 12, ResetIso = iso48h }
                };
                QuotaService.PreserveGeminiWeekly(poisoned, cached);
                if (poisoned.GeminiWeekly == null || poisoned.GeminiWeekly.RemainingPct != 12 ||
                    poisoned.Gemini5h == null || poisoned.Gemini5h.RemainingPct != 60)
                    throw new InvalidOperationException("Weekly horizon leaked into 5h instead of preserving cached 5h");

                // Last-5h-of-week timestamp match must route model-fallback quota to weekly, not 5h.
                var cachedLast5h = new AccountUsage
                {
                    Gemini5h = new QuotaMetric { RemainingPct = 70, ResetIso = iso4h },
                    GeminiWeekly = new QuotaMetric { RemainingPct = 10, ResetIso = iso2h }
                };
                var freshLast5h = new AccountUsage
                {
                    Gemini5h = new QuotaMetric { RemainingPct = 5, ResetIso = iso2h },
                    Gemini5hFromModelFallback = true
                };
                QuotaService.PreserveGeminiWeekly(freshLast5h, cachedLast5h);
                if (freshLast5h.GeminiWeekly == null || freshLast5h.GeminiWeekly.RemainingPct != 5 ||
                    freshLast5h.Gemini5h == null || freshLast5h.Gemini5h.RemainingPct != 70)
                    throw new InvalidOperationException("Last-5h weekly reset was not routed to weekly");

                // Freshly reset 100% weekly (empty ResetIso) must not be overwritten by stale cached weekly.
                var freshReset = new AccountUsage
                {
                    Gemini5h = new QuotaMetric { RemainingPct = 100 },
                    GeminiWeekly = new QuotaMetric { RemainingPct = 100, ResetIso = "" }
                };
                QuotaService.PreserveGeminiWeekly(freshReset, cached);
                if (freshReset.GeminiWeekly == null || freshReset.GeminiWeekly.RemainingPct != 100)
                    throw new InvalidOperationException("Fresh 100% weekly quota was overwritten by stale cache");

                fresh.Gemini5h.RemainingPct = 100;
                fresh.GeminiWeekly = null;
                cached.GeminiWeekly.ResetIso = "";
                cached.GeminiWeekly.RemainingPct = 100;
                QuotaService.PreserveGeminiWeekly(fresh, cached);
                if (fresh.GeminiWeekly == null || fresh.GeminiWeekly.RemainingPct != 100)
                    throw new InvalidOperationException("An unused weekly quota was not carried forward");
            });
            RecordTest(report, ref errors, "DiagnosticLogger.Redact", delegate
            {
                string token = DummyToken("redaction", "test@example.invalid", "dummy");
                if (DiagnosticLogger.Redact("credential=" + token).Contains(token))
                    throw new InvalidOperationException("A credential was visible in sanitized text");
            });
            RecordTest(report, ref errors, "Windows Credential Manager round-trip", TestCredentialRoundTrip);
            report.AppendLine(errors == 0 ? "PASS (5/5)" : "FAIL (" + errors.ToString(CultureInfo.InvariantCulture) + " failed)");
            AtomicFs.WriteAllTextAtomic(Path.GetFullPath(outFile), report.ToString());
            return errors == 0 ? 0 : 1;
        }

        private static string DummyToken(string refresh, string email, string access)
        {
            var payload = new Dictionary<string, object>
            {
                { "id_token_email", email },
                { "token", new Dictionary<string, object>
                    {
                        { "refresh_token", refresh }, { "access_token", access },
                        { "expiry", "2030-01-01T00:00:00Z" }
                    }
                }
            };
            return AppConstants.GoKeyringPrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonHelper.Serialize(payload)));
        }

        private static void RecordTest(StringBuilder report, ref int errors, string label, Action test)
        {
            try
            {
                test();
                report.AppendLine("PASS " + label);
            }
            catch (Exception error)
            {
                errors++;
                report.AppendLine("FAIL " + label + " — " + DiagnosticLogger.Redact(error.Message));
            }
        }

        private static void TestCredentialRoundTrip()
        {
            const string target = "antigravity-switcher-cn-selftest-tmp";
            using (var mutex = new Mutex(false, @"Local\AntigravitySwitcherCN_CredentialSelfTest"))
            {
                try { mutex.WaitOne(); }
                catch (AbandonedMutexException) { }
                try
                {
                    if (WinCredManager.ReadCredential(target) != null)
                        throw new InvalidOperationException("The isolated credential target is already in use");
                    string secret = "test-" + Guid.NewGuid().ToString("N") + "-额度";
                    try
                    {
                        string error;
                        if (!WinCredManager.WriteCredential(target, "self-test", secret, out error))
                            throw new InvalidOperationException("CredWriteW failed: " + error);
                        if (WinCredManager.ReadCredential(target) != secret)
                            throw new InvalidOperationException("CredReadW did not return the original UTF-8 value");
                        if (!WinCredManager.DeleteCredential(target) || WinCredManager.ReadCredential(target) != null)
                            throw new InvalidOperationException("CredDeleteW did not remove the test credential");
                        if (!WinCredManager.DeleteCredential(target))
                            throw new InvalidOperationException("Deleting a missing credential did not succeed");
                    }
                    finally
                    {
                        if (!WinCredManager.DeleteCredential(target))
                            throw new InvalidOperationException("Could not clean up the test credential");
                    }
                }
                finally
                {
                    mutex.ReleaseMutex();
                }
            }
        }
    }
}
