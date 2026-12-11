using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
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

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllowSetForegroundWindow(uint dwProcessId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsIconic(IntPtr hWnd);

        private const uint AsfwAny = 0xFFFFFFFFu;
        private const int SwRestore = 9;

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
                var dirs = new List<string>
                {
                    Path.Combine(local, "Programs", "antigravity"),
                    Path.Combine(local, "Programs", "Antigravity"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Antigravity"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Antigravity")
                };
                foreach (string entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
                {
                    string dir = Environment.ExpandEnvironmentVariables(entry.Trim().Trim('"'));
                    if (string.IsNullOrWhiteSpace(dir) || !Path.IsPathRooted(dir))
                        continue;
                    dirs.Add(dir);
                    try
                    {
                        string parent = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                        if (!string.IsNullOrWhiteSpace(parent))
                            dirs.Add(parent);
                    }
                    catch (ArgumentException) { }
                }
                foreach (string directory in dirs)
                {
                    try
                    {
                        string candidate = Path.Combine(directory, "Antigravity.exe");
                        if (!File.Exists(candidate))
                            continue;
                        path = candidate;
                        break;
                    }
                    catch (ArgumentException) { }
                }
            }
            if (ShouldAddPowertoolsDebugPort() && !capturedArgs.Exists(delegate(string value) {
                return value.StartsWith("--remote-debugging-port=", StringComparison.OrdinalIgnoreCase);
            }))
                capturedArgs.Add("--remote-debugging-port=0");
            return path;
        }

        private static bool MatchesTargetExe(Process process, string targetExePath)
        {
            if (string.IsNullOrWhiteSpace(targetExePath))
                return true;
            try
            {
                string procPath = process.MainModule.FileName;
                if (string.IsNullOrWhiteSpace(procPath))
                    return false;
                return string.Equals(Path.GetFullPath(procPath), Path.GetFullPath(targetExePath), StringComparison.OrdinalIgnoreCase);
            }
            catch (System.ComponentModel.Win32Exception) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        private static bool IsRunning()
        {
            return IsRunning(null);
        }

        private static bool IsRunning(string targetExePath)
        {
            Process[] processes = Process.GetProcessesByName("Antigravity");
            bool found = false;
            foreach (Process process in processes)
            {
                using (process)
                {
                    if (!found && MatchesTargetExe(process, targetExePath))
                        found = true;
                }
            }
            return found;
        }

        private static void KillProcess(Process process)
        {
            try { process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        public static bool QuitAntigravityCleanly()
        {
            bool stoppedAny;
            return QuitAntigravityCleanly(null, out stoppedAny);
        }

        public static bool QuitAntigravityCleanly(string targetExePath)
        {
            bool stoppedAny;
            return QuitAntigravityCleanly(targetExePath, out stoppedAny);
        }

        private static bool IsTargetLanguageServerRunning(string targetInstallDir)
        {
            foreach (Process process in Process.GetProcesses())
            {
                using (process)
                {
                    try
                    {
                        if (!process.ProcessName.StartsWith("language_server", StringComparison.OrdinalIgnoreCase))
                            continue;
                        string lsPath = Path.GetFullPath(process.MainModule.FileName);
                        bool matchLs = targetInstallDir != null
                            ? lsPath.StartsWith(targetInstallDir, StringComparison.OrdinalIgnoreCase)
                            : lsPath.IndexOf("antigravity", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (matchLs)
                            return true;
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                    catch (ArgumentException) { }
                }
            }
            return false;
        }

        private static bool TryBringAntigravityToForeground(string targetExePath)
        {
            IntPtr foundHwnd = IntPtr.Zero;
            foreach (Process process in Process.GetProcessesByName("Antigravity"))
            {
                using (process)
                {
                    if (foundHwnd != IntPtr.Zero)
                        continue;
                    if (!MatchesTargetExe(process, targetExePath))
                        continue;
                    try
                    {
                        process.Refresh();
                        if (process.MainWindowHandle != IntPtr.Zero)
                            foundHwnd = process.MainWindowHandle;
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
            if (foundHwnd == IntPtr.Zero)
                return false;
            try
            {
                if (IsIconic(foundHwnd))
                    ShowWindow(foundHwnd, SwRestore);
                SetForegroundWindow(foundHwnd);
            }
            catch (Exception) { }
            return true;
        }

        internal static string FormatLaunchArgument(string arg)
        {
            if (string.IsNullOrEmpty(arg))
                return "\"\"";
            bool needsQuotes = false;
            for (int i = 0; i < arg.Length; i++)
            {
                char c = arg[i];
                if (char.IsWhiteSpace(c) || c == '"' || c == '\\')
                {
                    needsQuotes = true;
                    break;
                }
            }
            return needsQuotes ? QuotaService.QuoteArgument(arg) : arg;
        }

        internal static bool QuitAntigravityCleanly(string targetExePath, out bool stoppedAny)
        {
            stoppedAny = false;
            Process[] running = Process.GetProcessesByName("Antigravity");
            string targetInstallDir = null;
            if (!string.IsNullOrWhiteSpace(targetExePath))
            {
                try
                {
                    string dir = Path.GetDirectoryName(Path.GetFullPath(targetExePath));
                    if (!string.IsNullOrWhiteSpace(dir))
                        targetInstallDir = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                }
                catch (ArgumentException) { }
            }
            try
            {
                bool sentClose = false;
                foreach (Process process in running)
                {
                    if (!MatchesTargetExe(process, targetExePath))
                        continue;
                    stoppedAny = true;
                    try
                    {
                        if (process.MainWindowHandle != IntPtr.Zero)
                        {
                            if (process.CloseMainWindow())
                                sentClose = true;
                        }
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
                var timer = Stopwatch.StartNew();
                if (sentClose)
                {
                    while (timer.ElapsedMilliseconds < 4000 && IsRunning(targetExePath))
                        Thread.Sleep(80);
                }
                foreach (Process process in Process.GetProcessesByName("Antigravity"))
                {
                    using (process)
                    {
                        if (MatchesTargetExe(process, targetExePath))
                        {
                            stoppedAny = true;
                            KillProcess(process);
                        }
                    }
                }
                foreach (Process process in Process.GetProcesses())
                {
                    using (process)
                    {
                        try
                        {
                            if (!process.ProcessName.StartsWith("language_server", StringComparison.OrdinalIgnoreCase))
                                continue;
                            string lsPath = Path.GetFullPath(process.MainModule.FileName);
                            bool matchLs = targetInstallDir != null
                                ? lsPath.StartsWith(targetInstallDir, StringComparison.OrdinalIgnoreCase)
                                : lsPath.IndexOf("antigravity", StringComparison.OrdinalIgnoreCase) >= 0;
                            if (matchLs)
                                KillProcess(process);
                        }
                        catch (InvalidOperationException) { }
                        catch (System.ComponentModel.Win32Exception) { }
                        catch (ArgumentException) { }
                    }
                }
                timer.Restart();
                while (timer.ElapsedMilliseconds < 2500 &&
                    (IsRunning(targetExePath) || IsTargetLanguageServerRunning(targetInstallDir) || File.Exists(AppPaths.AntigravityLockfilePath)))
                {
                    Thread.Sleep(80);
                }
                Thread.Sleep(400);
                return !IsRunning(targetExePath);
            }
            finally
            {
                foreach (Process process in running)
                    process.Dispose();
            }
        }

        public static bool LaunchAntigravity(string exePath, List<string> args)
        {
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                return false;
            var formatted = new List<string>();
            if (args != null)
            {
                foreach (string arg in args)
                {
                    if (!string.IsNullOrWhiteSpace(arg))
                        formatted.Add(FormatLaunchArgument(arg));
                }
            }
            var info = new ProcessStartInfo(exePath, string.Join(" ", formatted));
            info.UseShellExecute = true;
            info.WindowStyle = ProcessWindowStyle.Normal;
            info.WorkingDirectory = Path.GetDirectoryName(exePath);
            try
            {
                AllowSetForegroundWindow(AsfwAny);
                Process launched = Process.Start(info);
                try
                {
                    int launchedPid = 0;
                    if (launched != null)
                    {
                        try { launchedPid = launched.Id; }
                        catch (InvalidOperationException) { }
                    }
                    DiagnosticLogger.LogSwitch("relaunch started via shell (pid=" +
                        launchedPid.ToString(CultureInfo.InvariantCulture) + ", args=" +
                        formatted.Count.ToString(CultureInfo.InvariantCulture) + ")");

                    var timer = Stopwatch.StartNew();
                    while (timer.ElapsedMilliseconds < 5000)
                    {
                        if (TryBringAntigravityToForeground(exePath))
                        {
                            DiagnosticLogger.LogSwitch("relaunch main window ready and focused");
                            return true;
                        }
                        if (launched != null && timer.ElapsedMilliseconds > 800)
                        {
                            bool exited = false;
                            int code = 0;
                            try
                            {
                                exited = launched.HasExited;
                                if (exited) code = launched.ExitCode;
                            }
                            catch (InvalidOperationException) { }
                            catch (System.ComponentModel.Win32Exception) { }
                            if (exited && !IsRunning(exePath))
                            {
                                DiagnosticLogger.LogSwitch("relaunch exited early (code=" + code.ToString(CultureInfo.InvariantCulture) + ")");
                                return false;
                            }
                        }
                        Thread.Sleep(100);
                    }
                    bool alive = IsRunning(exePath);
                    DiagnosticLogger.LogSwitch(alive ? "relaunch running (main window pending)" : "relaunch did not stay alive");
                    return alive;
                }
                finally
                {
                    if (launched != null)
                        launched.Dispose();
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                DiagnosticLogger.LogSwitch("relaunch shell error: " + DiagnosticLogger.Redact(ex.Message));
                return false;
            }
            catch (InvalidOperationException ex)
            {
                DiagnosticLogger.LogSwitch("relaunch invalid op: " + DiagnosticLogger.Redact(ex.Message));
                return false;
            }
        }

        internal struct LoginHintSnapshot
        {
            public bool FileExisted;
            public bool KeyExisted;
            public object OriginalValue;
        }

        internal static LoginHintSnapshot CaptureAppStorageLoginHint()
        {
            var snap = new LoginHintSnapshot();
            var storage = ReadConfiguration(AppPaths.AppStoragePath);
            if (storage == null)
                return snap;
            snap.FileExisted = true;
            object val;
            if (storage.TryGetValue("agy.onboarding.lastLoginUsername", out val))
            {
                snap.KeyExisted = true;
                snap.OriginalValue = val;
            }
            return snap;
        }

        internal static void RestoreAppStorageLoginHint(LoginHintSnapshot snap)
        {
            if (!snap.FileExisted)
                return;
            var storage = ReadConfiguration(AppPaths.AppStoragePath);
            if (storage == null)
                return;
            if (snap.KeyExisted)
                storage["agy.onboarding.lastLoginUsername"] = snap.OriginalValue;
            else
                storage.Remove("agy.onboarding.lastLoginUsername");
            AtomicFs.WriteAllTextAtomic(AppPaths.AppStoragePath, JsonHelper.Serialize(storage));
        }

        public static string ReadAppStorageEmail()
        {
            var storage = ReadConfiguration(AppPaths.AppStoragePath);
            if (storage == null)
                return null;
            string email = JsonHelper.GetString(storage, "agy.onboarding.lastLoginUsername");
            return string.IsNullOrWhiteSpace(email) ? null : email.Trim();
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
            {
                TryBringAntigravityToForeground(null);
                return true;
            }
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

        internal static bool TryRunWithSwitchLock(Action operation)
        {
            using (var mutex = AcquireSwitchMutex())
            {
                if (mutex == null)
                    return false;
                try
                {
                    operation();
                    return true;
                }
                finally
                {
                    mutex.ReleaseMutex();
                }
            }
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
                LoginHintSnapshot originalLoginHint = CaptureAppStorageLoginHint();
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
                bool stoppedAny = false;
                SwitchResult failureResult = null;
                try
                {
                    quit = QuitAntigravityCleanly(exe, out stoppedAny);
                    Task.WaitAll(snapshot, refresh);
                    if (!quit)
                    {
                        failureResult = Result(false, "Antigravity 仍在运行，请手动关闭后重试");
                        return failureResult;
                    }
                    DiagnosticLogger.LogSwitch("Antigravity stopped and preflight finished");

                    string finalOutgoing = WinCredManager.GetActiveToken();
                    if (!string.IsNullOrEmpty(finalOutgoing))
                        outgoing = finalOutgoing;
                    string previousKey = QuotaService.MatchSavedAccount(outgoing, manifest);
                    if (previousKey != null && previousKey != AppConstants.UnsavedAccountKey)
                    {
                        AccountManifestEntry prevEntry;
                        manifest.TryGetValue(previousKey, out prevEntry);
                        WriteSavedTokenPath(QuotaService.ResolveTokenFilePath(previousKey, prevEntry), outgoing);
                    }
                    if (refresh.Result != targetToken)
                        WriteSavedTokenPath(QuotaService.ResolveTokenFilePath(accountKey, target), refresh.Result);

                    string error;
                    if (!WinCredManager.SetActiveToken(refresh.Result, out error))
                    {
                        failureResult = Result(false, "无法写入 Windows 凭据管理器。 " + error);
                        return failureResult;
                    }
                    wroteCredential = true;
                    DiagnosticLogger.LogSwitch("active credential updated");
                    SyncAppStorageEmail(email);
                    if (!LaunchAntigravity(exe, args))
                    {
                        failureResult = Result(false, "无法启动 Antigravity");
                        return failureResult;
                    }

                    committed = true;
                    DiagnosticLogger.LogSwitch("switch completed");
                    return Result(true, "已切换到 " + email);
                }
                finally
                {
                    try { Task.WaitAll(snapshot, refresh); }
                    catch (AggregateException) { }
                    if (!committed && (quit || stoppedAny))
                    {
                        string rollbackWarn = RestoreSession(exe, args, outgoing, originalLoginHint, wroteCredential);
                        if (!string.IsNullOrEmpty(rollbackWarn) && failureResult != null)
                            failureResult.Message = failureResult.Message + "（回滚警告: " + rollbackWarn + "）";
                    }
                }
            });
        }

        private static string RestoreSession(string exe, List<string> args, string token, LoginHintSnapshot originalHint, bool restoreCredential)
        {
            var issues = new List<string>();
            if (restoreCredential)
            {
                string error;
                bool restored = string.IsNullOrEmpty(token) ? WinCredManager.DeleteActiveToken() :
                    WinCredManager.SetActiveToken(token, out error);
                if (!restored)
                {
                    DiagnosticLogger.LogSwitch("previous credential could not be restored");
                    issues.Add("原凭据未能恢复");
                }
                try
                {
                    RestoreAppStorageLoginHint(originalHint);
                }
                catch (Exception)
                {
                    DiagnosticLogger.LogSwitch("previous login hint could not be restored");
                    issues.Add("原登录提示未能恢复");
                }
            }
            if (!IsRunning(exe) && !LaunchAntigravity(exe, args))
            {
                DiagnosticLogger.LogSwitch("previous session could not be relaunched");
                issues.Add("未能重新启动 Antigravity");
            }
            return issues.Count == 0 ? null : string.Join("；", issues.ToArray());
        }

        private static void WriteSavedTokenPath(string path, string token)
        {
            if (string.IsNullOrEmpty(path) || !QuotaService.IsPathInsideDirectory(path, AppPaths.AccountsDir))
                throw new IOException("账号凭据路径无效");
            AtomicFs.WriteAllTextAtomic(path, token);
        }

        private static bool HasOtherEntryWithTokenPath(string key, string candidateFullPath, Dictionary<string, AccountManifestEntry> manifest)
        {
            foreach (var pair in manifest)
            {
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
                    continue;
                string other = QuotaService.ResolveTokenFilePath(pair.Key, pair.Value);
                if (!string.IsNullOrEmpty(other) && string.Equals(other, candidateFullPath, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        internal static string AllocateTokenFilePath(string key, Dictionary<string, AccountManifestEntry> manifest, string accountsDir)
        {
            string baseCandidate = Path.GetFullPath(Path.Combine(accountsDir, Path.GetFileName(AppPaths.SafeTokenFilePath(key))));
            if (!HasOtherEntryWithTokenPath(key, baseCandidate, manifest) && !File.Exists(baseCandidate))
                return baseCandidate;

            string baseName = Path.GetFileNameWithoutExtension(baseCandidate);
            string hashPrefix;
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(key ?? ""));
                var sb = new StringBuilder(8);
                for (int i = 0; i < 4; i++)
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                hashPrefix = sb.ToString();
            }
            for (int attempt = 0; attempt < 1000; attempt++)
            {
                string suffix = attempt == 0 ? hashPrefix : hashPrefix + "-" + attempt.ToString(CultureInfo.InvariantCulture);
                string candidate = Path.GetFullPath(Path.Combine(accountsDir, baseName + "-" + suffix + ".token"));
                if (!HasOtherEntryWithTokenPath(key, candidate, manifest) && !File.Exists(candidate))
                    return candidate;
            }
            for (int attempt = 0; attempt < 100; attempt++)
            {
                string candidate = Path.GetFullPath(Path.Combine(accountsDir, baseName + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".token"));
                if (!HasOtherEntryWithTokenPath(key, candidate, manifest) && !File.Exists(candidate))
                    return candidate;
            }
            throw new IOException("无法分配唯一的账号凭据文件路径");
        }

        private static string ResolveEmail(string token, Func<string, string, string> promptFallback, out bool cancelled)
        {
            cancelled = false;
            string email = WinCredManager.TokenEmail(token);
            if (string.IsNullOrWhiteSpace(email))
                email = WinCredManager.ExtractEmailFromGoogleApi(token);
            if (string.IsNullOrWhiteSpace(email) && promptFallback != null)
            {
                string suggested = ReadAppStorageEmail();
                email = promptFallback("暂时无法自动读取当前账号邮箱，请确认或输入账号邮箱：", suggested ?? "");
                if (string.IsNullOrWhiteSpace(email))
                {
                    cancelled = true;
                    return null;
                }
            }
            return string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        }

        private static SwitchResult SaveToken(string token, string customLabel, Func<string, string, string> promptFallback)
        {
            if (string.IsNullOrWhiteSpace(token))
                return Result(false, "请先登录 Antigravity");
            var manifest = QuotaService.LoadManifestStrict();
            string key = QuotaService.MatchSavedAccount(token, manifest);
            bool newAccount = key == null || key == AppConstants.UnsavedAccountKey;
            bool cancelled = false;
            string email = newAccount ? ResolveEmail(token, promptFallback, out cancelled) : QuotaService.ManifestEmail(manifest[key]);
            if (email == null)
                return Result(false, cancelled ? "已取消保存" : "无法确定当前账号邮箱");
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
            {
                key = string.IsNullOrWhiteSpace(customLabel) ? email : customLabel.Trim();
                if (manifest.ContainsKey(key))
                    return Result(false, "标签名称已被其他账号使用，请更换名称");
            }
            AccountManifestEntry existingEntry = newAccount ? default(AccountManifestEntry) : manifest[key];
            string tokenPath = newAccount
                ? AllocateTokenFilePath(key, manifest, AppPaths.AccountsDir)
                : QuotaService.ResolveTokenFilePath(key, existingEntry);
            if (HasOtherEntryWithTokenPath(key, tokenPath, manifest))
                return Result(false, "检测到两个已保存账号共用同一凭据文件路径，已中止写入以防覆盖");
            string oldToken = File.Exists(tokenPath) ? AtomicFs.ReadAllTextSafe(tokenPath) : null;
            try
            {
                WriteSavedTokenPath(tokenPath, token);
                AccountManifestEntry updatedEntry = QuotaService.CreateManifestEntry(key, email, customLabel, existingEntry);
                updatedEntry.TokenFile = tokenPath;
                manifest[key] = updatedEntry;
                QuotaService.SaveManifest(manifest);
            }
            catch
            {
                try
                {
                    if (oldToken != null)
                        WriteSavedTokenPath(tokenPath, oldToken);
                    else if (File.Exists(tokenPath))
                        File.Delete(tokenPath);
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
            Func<string, string, string> adapter = promptFallback == null ? null :
                (Func<string, string, string>)delegate(string msg, string def) { return promptFallback(msg); };
            return SaveCurrentAccount(customLabel, adapter);
        }

        internal static SwitchResult SaveCurrentAccount(string customLabel, Func<string, string, string> promptFallback)
        {
            return WithSwitchLock(delegate { return SaveToken(WinCredManager.GetActiveToken(), customLabel, promptFallback); });
        }

        public static SwitchResult DeleteSavedAccount(string key)
        {
            return WithSwitchLock(delegate
            {
                if (string.IsNullOrWhiteSpace(key) || key == AppConstants.UnsavedAccountKey)
                    return Result(false, "账号无效");
                var manifest = QuotaService.LoadManifestStrict();
                AccountManifestEntry removed;
                if (!manifest.TryGetValue(key, out removed))
                    return Result(false, "找不到已保存的账号");
                string path = QuotaService.ResolveTokenFilePath(key, removed);
                if (string.IsNullOrEmpty(path) || !QuotaService.IsPathInsideDirectory(path, AppPaths.AccountsDir))
                    return Result(false, "账号凭据路径无效");
                if (HasOtherEntryWithTokenPath(key, path, manifest))
                    return Result(false, "检测到其他账号共用同一凭据文件路径，已中止删除以防误删");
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
            return LogoutAndRelaunch((Func<string, string, string>)null);
        }

        internal static SwitchResult LogoutAndRelaunch(Func<string, string> promptFallback)
        {
            Func<string, string, string> adapter = promptFallback == null ? null :
                (Func<string, string, string>)delegate(string msg, string def) { return promptFallback(msg); };
            return LogoutAndRelaunch(adapter);
        }

        internal static SwitchResult LogoutAndRelaunch(Func<string, string, string> promptFallback)
        {
            return WithSwitchLock(delegate
            {
                List<string> args;
                string exe = ResolveAntigravityExe(out args);
                if (exe == null)
                    return Result(false, "找不到 Antigravity.exe");
                string token = WinCredManager.GetActiveToken();
                LoginHintSnapshot originalLoginHint = CaptureAppStorageLoginHint();
                if (!string.IsNullOrWhiteSpace(token))
                {
                    var saved = SaveToken(token, null, promptFallback);
                    if (!ResultSucceeded(saved))
                        return saved;
                }

                bool stoppedAny;
                if (!QuitAntigravityCleanly(exe, out stoppedAny))
                {
                    if (stoppedAny && !IsRunning(exe))
                        LaunchAntigravity(exe, args);
                    return Result(false, "Antigravity 仍在运行，请手动关闭后重试");
                }
                bool relaunched = false;
                SwitchResult failureResult = null;
                try
                {
                    if (!WinCredManager.DeleteActiveToken())
                    {
                        failureResult = Result(false, "无法清除当前 Windows 凭据");
                        return failureResult;
                    }
                    SyncAppStorageEmail("");
                    relaunched = LaunchAntigravity(exe, args);
                    if (relaunched)
                        return Result(true, "请在 Antigravity 登录新账号");
                    failureResult = Result(false, "无法启动 Antigravity");
                    return failureResult;
                }
                finally
                {
                    if (!relaunched)
                    {
                        string rollbackWarn = RestoreSession(exe, args, token, originalLoginHint, true);
                        if (!string.IsNullOrEmpty(rollbackWarn) && failureResult != null)
                            failureResult.Message = failureResult.Message + "（回滚警告: " + rollbackWarn + "）";
                    }
                }
            });
        }

        public static int RunSelfTest(string outFile)
        {
            var report = new StringBuilder();
            int total = 0;
            int errors = 0;
            RecordTest(report, ref total, ref errors, "CountdownHelper", delegate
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
            RecordTest(report, ref total, ref errors, "ParseTokenIdentity / TokensSameAccount", delegate
            {
                string first = DummyToken("first", "test@example.invalid", "old");
                string same = DummyToken("first", "test@example.invalid", "new");
                string rawSame = DummyRawToken("first", "test@example.invalid", "raw-access");
                string rawRotated = DummyRawToken("second", "test@example.invalid", "raw-new");
                string rotated = DummyToken("second", "test@example.invalid", "new");
                string other = DummyToken("third", "other@example.invalid", "new");
                if (object.Equals(WinCredManager.ParseTokenIdentity(first), default(TokenIdentity)) ||
                    WinCredManager.TokenEmail(first) != "test@example.invalid" ||
                    WinCredManager.AccessToken(first) != "old" ||
                    WinCredManager.TokenEmail(rawSame) != "test@example.invalid" ||
                    WinCredManager.AccessToken(rawSame) != "raw-access" ||
                    !WinCredManager.TokensSameAccount(first, same, null) ||
                    !WinCredManager.TokensSameAccount(first, rawSame, null) ||
                    !WinCredManager.TokensSameAccount(rawSame, rawRotated, "test@example.invalid") ||
                    !WinCredManager.TokensSameAccount(first, rotated, "test@example.invalid") ||
                    !WinCredManager.TokensSameAccount(rawSame, rotated, "test@example.invalid") ||
                    WinCredManager.TokensSameAccount(first, other, "test@example.invalid") ||
                    WinCredManager.TokensSameAccount(rawSame, other, "test@example.invalid") ||
                    !WinCredManager.TokensSameAccount("opaque", "opaque", null))
                    throw new InvalidOperationException("Offline credential identity did not match the fixtures");
            });
            RecordTest(report, ref total, ref errors, "DecodeCredentialBytes & format preservation", delegate
            {
                string rawJson = DummyRawToken("rf-raw", "win@example.invalid", "acc-raw");
                string prefixed = DummyToken("rf-b64", "mac@example.invalid", "acc-b64");
                string decUtf8Raw = WinCredManager.DecodeCredentialBytes(Encoding.UTF8.GetBytes(rawJson));
                string decUtf16Raw = WinCredManager.DecodeCredentialBytes(Encoding.Unicode.GetBytes(rawJson));
                byte[] bomUtf16 = new byte[2 + Encoding.Unicode.GetByteCount(rawJson)];
                bomUtf16[0] = 0xFF; bomUtf16[1] = 0xFE;
                Encoding.Unicode.GetBytes(rawJson, 0, rawJson.Length, bomUtf16, 2);
                string decUtf16Bom = WinCredManager.DecodeCredentialBytes(bomUtf16);
                string decUtf16Prefixed = WinCredManager.DecodeCredentialBytes(Encoding.Unicode.GetBytes(prefixed));
                if (WinCredManager.TokenEmail(decUtf8Raw) != "win@example.invalid" ||
                    WinCredManager.TokenEmail(decUtf16Raw) != "win@example.invalid" ||
                    WinCredManager.TokenEmail(decUtf16Bom) != "win@example.invalid" ||
                    WinCredManager.TokenEmail(decUtf16Prefixed) != "mac@example.invalid")
                    throw new InvalidOperationException("Byte-level credential decoding failed for raw or UTF-16 payloads");
                bool wasPrefixedRaw;
                var rawDict = WinCredManager.DecodePayload(rawJson, out wasPrefixedRaw);
                bool wasPrefixedB64;
                var b64Dict = WinCredManager.DecodePayload(prefixed, out wasPrefixedB64);
                string reRaw = WinCredManager.EncodePayload(rawDict, wasPrefixedRaw);
                string reB64 = WinCredManager.EncodePayload(b64Dict, wasPrefixedB64);
                if (wasPrefixedRaw || reRaw.StartsWith(AppConstants.GoKeyringPrefix, StringComparison.Ordinal) ||
                    WinCredManager.TokenEmail(reRaw) != "win@example.invalid" ||
                    !wasPrefixedB64 || !reB64.StartsWith(AppConstants.GoKeyringPrefix, StringComparison.Ordinal) ||
                    WinCredManager.TokenEmail(reB64) != "mac@example.invalid")
                    throw new InvalidOperationException("Payload format preservation check failed");
            });
            RecordTest(report, ref total, ref errors, "PreserveGeminiWeekly", delegate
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
            RecordTest(report, ref total, ref errors, "DiagnosticLogger.Redact", delegate
            {
                string token = DummyToken("redaction", "test@example.invalid", "dummy");
                string rawJson = DummyRawToken("rf-secret-999", "test@example.invalid", "ya29.secret-abc");
                string escapedJson = "{\"access_token\":\"part1\\\"secret-tail\",\"refresh_token\":\"rf\\\"tail2\"}";
                string form = "access_token=ya29.formsecret&refresh_token=1//rfsecret";
                string bearer = "Authorization: Bearer ya29.bearersecret";
                if (DiagnosticLogger.Redact("credential=" + token).Contains(token) ||
                    DiagnosticLogger.Redact(rawJson).Contains("rf-secret-999") ||
                    DiagnosticLogger.Redact(rawJson).Contains("ya29.secret-abc") ||
                    DiagnosticLogger.Redact(escapedJson).Contains("secret-tail") ||
                    DiagnosticLogger.Redact(escapedJson).Contains("tail2") ||
                    DiagnosticLogger.Redact(form).Contains("ya29.formsecret") ||
                    DiagnosticLogger.Redact(form).Contains("1//rfsecret") ||
                    DiagnosticLogger.Redact(bearer).Contains("ya29.bearersecret"))
                    throw new InvalidOperationException("A credential was visible in sanitized text");
            });
            RecordTest(report, ref total, ref errors, "Manifest strictness & token collision allocation", delegate
            {
                string tmpDir = Path.Combine(Path.GetTempPath(), "agy_selftest_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tmpDir);
                try
                {
                    string emptyFile = Path.Combine(tmpDir, "empty.json");
                    File.WriteAllText(emptyFile, "   ", Encoding.UTF8);
                    bool threwEmpty = false;
                    try { bool ex; QuotaService.ReadJsonStrict(emptyFile, out ex); }
                    catch (IOException) { threwEmpty = true; }
                    if (!threwEmpty)
                        throw new InvalidOperationException("Empty existing manifest did not fail strict read");

                    bool threwBadAccounts = false;
                    try
                    {
                        var bad = new Dictionary<string, object> { { "accounts", "not-an-object" } };
                        QuotaService.ParseManifestDict(bad, true);
                    }
                    catch (IOException) { threwBadAccounts = true; }
                    if (!threwBadAccounts)
                        throw new InvalidOperationException("Malformed accounts property did not fail strict parse");

                    var fakeManifest = new Dictionary<string, AccountManifestEntry>(StringComparer.OrdinalIgnoreCase);
                    string p1 = AllocateTokenFilePath("a/b", fakeManifest, tmpDir);
                    File.WriteAllText(p1, "dummy", Encoding.UTF8);
                    string p2 = AllocateTokenFilePath("a\\b", fakeManifest, tmpDir);
                    if (string.Equals(p1, p2, StringComparison.OrdinalIgnoreCase) || File.Exists(p2))
                        throw new InvalidOperationException("Token path allocation collided with an existing file");
                }
                finally
                {
                    try { Directory.Delete(tmpDir, true); } catch { }
                }
            });
            RecordTest(report, ref total, ref errors, "Token path containment", delegate
            {
                string inside = Path.Combine(AppPaths.AccountsDir, "user@example.com.token");
                string outside = Path.Combine(AppPaths.GeminiDir, "outside.token");
                string sibling = AppPaths.AccountsDir + "2\\evil.token";
                if (!QuotaService.IsPathInsideDirectory(inside, AppPaths.AccountsDir) ||
                    QuotaService.IsPathInsideDirectory(outside, AppPaths.AccountsDir) ||
                    QuotaService.IsPathInsideDirectory(sibling, AppPaths.AccountsDir))
                    throw new InvalidOperationException("Token path containment check failed");
            });
            RecordTest(report, ref total, ref errors, "Launch argument formatting", delegate
            {
                if (FormatLaunchArgument("--remote-debugging-port=0") != "--remote-debugging-port=0")
                    throw new InvalidOperationException("Simple flag should remain unquoted");
                if (FormatLaunchArgument("--user-data-dir=C:\\My Folder\\App") != "\"--user-data-dir=C:\\My Folder\\App\"")
                    throw new InvalidOperationException("Argument with spaces/backslashes was not quoted properly");
            });
            RecordTest(report, ref total, ref errors, "Windows Credential Manager round-trip", TestCredentialRoundTrip);
            report.AppendLine(errors == 0
                ? "PASS (" + total.ToString(CultureInfo.InvariantCulture) + "/" + total.ToString(CultureInfo.InvariantCulture) + ")"
                : "FAIL (" + errors.ToString(CultureInfo.InvariantCulture) + "/" + total.ToString(CultureInfo.InvariantCulture) + " failed)");
            AtomicFs.WriteAllTextAtomic(Path.GetFullPath(outFile), report.ToString());
            return errors == 0 ? 0 : 1;
        }

        private static string DummyRawToken(string refresh, string email, string access)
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
            return JsonHelper.Serialize(payload);
        }

        private static string DummyToken(string refresh, string email, string access)
        {
            return AppConstants.GoKeyringPrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(DummyRawToken(refresh, email, access)));
        }

        private static void RecordTest(StringBuilder report, ref int total, ref int errors, string label, Action test)
        {
            total++;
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
                    string rawJsonSecret = DummyRawToken("rf-roundtrip", "roundtrip@example.invalid", "acc-roundtrip");
                    try
                    {
                        string error;
                        if (!WinCredManager.WriteCredential(target, "self-test", secret, out error))
                            throw new InvalidOperationException("CredWriteW failed: " + error);
                        if (WinCredManager.ReadCredential(target) != secret)
                            throw new InvalidOperationException("CredReadW did not return the original UTF-8 value");
                        if (!WinCredManager.WriteCredential(target, "self-test", rawJsonSecret, out error))
                            throw new InvalidOperationException("CredWriteW (raw JSON) failed: " + error);
                        string readBackJson = WinCredManager.ReadCredential(target);
                        if (readBackJson != rawJsonSecret || WinCredManager.TokenEmail(readBackJson) != "roundtrip@example.invalid")
                            throw new InvalidOperationException("CredReadW did not preserve raw UTF-8 JSON credential");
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
