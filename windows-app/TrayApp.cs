using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AntigravitySwitcher
{
    internal static class Program
    {
        private const string TrayMutex = @"Local\AntigravitySwitcherCN_Tray";
        private const string ActivateEvent = @"Local\AntigravitySwitcherCN_Tray_Activate";

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(uint processId);

        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length != 0)
            {
                if (args[0] != "--self-test")
                    AttachConsole(uint.MaxValue);
                try { return RunCommand(args); }
                catch (Exception error)
                {
                    Console.Error.WriteLine(DiagnosticLogger.Redact(error.Message));
                    return 1;
                }
            }

            using (var activate = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEvent))
            using (var mutex = new Mutex(false, TrayMutex))
            {
                bool ownsMutex;
                try { ownsMutex = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { ownsMutex = true; }
                if (!ownsMutex)
                {
                    activate.Set();
                    return 0;
                }
                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (var app = new TrayApplicationContext(activate))
                        Application.Run(app);
                    return 0;
                }
                finally
                {
                    mutex.ReleaseMutex();
                }
            }
        }

        private static int RunCommand(string[] args)
        {
            string command = args[0];
            if (command == "--self-test")
            {
                string output = Path.Combine(Path.GetDirectoryName(AppPaths.SwitchDebugLogPath), "windows-self-test.txt");
                if (args.Length > 1)
                {
                    if (args.Length != 3 || args[1] != "--self-test-out")
                        return 2;
                    output = args[2];
                }
                return SwitcherEngine.RunSelfTest(output);
            }
            if (command == "--usage-json")
            {
                bool force = Array.IndexOf(args, "--force") >= 0;
                bool all = Array.IndexOf(args, "--all") >= 0;
                bool active = Array.IndexOf(args, "--active-only") >= 0;
                if (active && all)
                    return 2;
                var snapshot = QuotaService.CollectAllAccountsUsage(force, active ? (bool?)true : all ? (bool?)false : null);
                Console.WriteLine(JsonHelper.Serialize(QuotaService.SnapshotToJson(snapshot, active)));
                return 0;
            }
            if (command == "--list")
            {
                foreach (var pair in QuotaService.LoadManifest())
                    Console.WriteLine("{0}\t{1}", pair.Key, QuotaService.ManifestEmail(pair.Value));
                return 0;
            }
            if (command == "--save")
                return PrintResult(SwitcherEngine.SaveCurrentAccount(args.Length > 1 ? args[1] : null, (Func<string, string, string>)null));
            if (command.StartsWith("--switch=", StringComparison.Ordinal))
                return PrintResult(SwitcherEngine.SwitchToAccount(command.Substring("--switch=".Length)));
            if (command == "--switch" && args.Length == 2)
                return PrintResult(SwitcherEngine.SwitchToAccount(args[1]));
            if (command == "--render-preview" && args.Length >= 2)
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                bool stale;
                var snap = QuotaService.LoadLocalSnapshot(out stale);
                var cfg = QuotaService.LoadSettings();
                if (args.Length >= 3)
                    cfg.BackdropStyle = QuotaService.NormalizeBackdropStyle(args[2]);
                if (args.Length >= 4)
                    cfg.ThemeMode = QuotaService.NormalizeThemeMode(args[3]);
                bool showClickPreview = args.Length >= 5 && args[4] == "click";
                bool showSettingsPreview = args.Length >= 5 && args[4] == "settings";
                using (var form = new QuotaPopupForm(null, snap, cfg, new Point(400, 400), true))
                {
                    if (showSettingsPreview)
                        form.SetSettingsOpen(true, false);
                    else if (showClickPreview)
                        form.SetPreviewButtonClick();
                    form.Opacity = 0.01;
                    form.Show();
                    form.Location = new Point(-30000, -30000);
                    form.Opacity = 1.0;
                    form.Refresh();
                    Application.DoEvents();
                    using (var bmp = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                        bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                    }
                    form.Close();
                }
                return 0;
            }
            Console.Error.WriteLine("--self-test [--self-test-out <path>] | --usage-json [--force] [--all | --active-only] | --switch <key> | --save [label] | --list");
            return 2;
        }

        private static int PrintResult(SwitchResult result)
        {
            Console.WriteLine(SwitcherEngine.ResultMessage(result));
            return SwitcherEngine.ResultSucceeded(result) ? 0 : 1;
        }
    }

    internal sealed class TrayApplicationContext : ApplicationContext
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ThemeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private readonly Control dispatcher = new Control();
        private readonly NotifyIcon notify = new NotifyIcon();
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly System.Windows.Forms.Timer autoRefresh = new System.Windows.Forms.Timer();
        private readonly System.Windows.Forms.Timer delayedRefresh = new System.Windows.Forms.Timer();
        private readonly RegisteredWaitHandle activation;
        private readonly ToolStripMenuItem startup;
        private readonly ToolStripMenuItem miLiquid;
        private readonly ToolStripMenuItem miFrosted;
        private readonly ToolStripMenuItem miOpaque;
        private readonly ToolStripMenuItem miDark;
        private readonly ToolStripMenuItem miLight;
        private UsageSnapshot snapshot;
        private AppSettings settings;
        private Icon image;
        private QuotaPopupForm popup;
        private bool refreshing;
        private bool isSwitching;
        private bool suspended;
        private bool exiting;
        private bool refreshAfterBusy;
        private bool runSwitchAfterRefresh;
        private Func<SwitchResult> queuedSwitch;
        private bool queuedReopen;

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr icon);

        public TrayApplicationContext(EventWaitHandle activate)
        {
            dispatcher.CreateControl();
            IntPtr ensureHandle = dispatcher.Handle;
            if (ensureHandle == IntPtr.Zero)
                throw new InvalidOperationException("无法初始化托盘消息窗口");
            settings = QuotaService.LoadSettings();
            bool stale;
            snapshot = QuotaService.LoadLocalSnapshot(out stale);

            menu.Font = AppleTheme.CreateTextFont(9f, FontStyle.Regular);
            menu.Items.Add("打开额度面板", null, delegate { OpenPopup(); });
            menu.Items.Add("立即全量刷新", null, delegate { RefreshUsage(false, true, true); });
            menu.Items.Add("打开 Antigravity", null, delegate { OpenAntigravity(); });

            var appearanceMenu = new ToolStripMenuItem("外观与材质");
            miLiquid = new ToolStripMenuItem("液态玻璃", null, delegate { SetAppearance(BackdropMaterial.Liquid, AppleTheme.ParseTheme(QuotaService.ThemeModeOf(settings))); });
            miFrosted = new ToolStripMenuItem("毛玻璃", null, delegate { SetAppearance(BackdropMaterial.Frosted, AppleTheme.ParseTheme(QuotaService.ThemeModeOf(settings))); });
            miOpaque = new ToolStripMenuItem("不透明", null, delegate { SetAppearance(BackdropMaterial.Opaque, AppleTheme.ParseTheme(QuotaService.ThemeModeOf(settings))); });
            miDark = new ToolStripMenuItem("深色模式", null, delegate { SetAppearance(AppleTheme.ParseMaterial(QuotaService.BackdropStyleOf(settings)), ThemeAppearance.Dark); });
            miLight = new ToolStripMenuItem("浅色模式", null, delegate { SetAppearance(AppleTheme.ParseMaterial(QuotaService.BackdropStyleOf(settings)), ThemeAppearance.Light); });
            appearanceMenu.DropDownItems.AddRange(new ToolStripItem[]
            {
                miLiquid, miFrosted, miOpaque, new ToolStripSeparator(), miDark, miLight
            });
            menu.Items.Add(appearanceMenu);

            startup = new ToolStripMenuItem("开机自启");
            startup.Click += delegate { ToggleStartup(); };
            menu.Items.Add(startup);
            menu.Items.Add("退出", null, delegate { ExitThread(); });
            menu.Opening += delegate
            {
                startup.Checked = IsStartupEnabled();
                SyncAppearanceMenuChecks();
            };
            ApplyMenuPalette(menu, CurrentPalette());

            notify.ContextMenuStrip = menu;
            notify.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (popup != null && !popup.IsDisposed && popup.Visible)
                        popup.Close();
                    else
                        OpenPopup();
                }
            };
            UpdateTray();
            notify.Visible = true;

            autoRefresh.Interval = 60000;
            autoRefresh.Tick += delegate { RefreshUsage(true, true, false); };
            delayedRefresh.Tick += delegate
            {
                delayedRefresh.Stop();
                if (refreshing || isSwitching)
                    refreshAfterBusy = true;
                else
                    RefreshUsage(true, true, false);
            };
            ConfigureAutoRefresh();
            if (stale)
                ScheduleRefresh(2000);
            activation = ThreadPool.RegisterWaitForSingleObject(activate,
                delegate { Post(delegate { OpenPopup(); }); }, null, Timeout.Infinite, false);
            SystemEvents.PowerModeChanged += PowerModeChanged;
            SystemEvents.UserPreferenceChanged += UserPreferenceChanged;
        }

        private void Post(Action action)
        {
            try
            {
                dispatcher.BeginInvoke((Action)delegate
                {
                    if (!exiting)
                        action();
                });
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        private void ScheduleRefresh(int delay)
        {
            delayedRefresh.Stop();
            if (!suspended)
            {
                delayedRefresh.Interval = delay;
                delayedRefresh.Start();
            }
        }

        private void ConfigureAutoRefresh()
        {
            autoRefresh.Enabled = !suspended && QuotaService.AutoRefreshEnabled(settings);
        }

        private void PowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            Post(delegate
            {
                if (e.Mode == PowerModes.Suspend)
                {
                    suspended = true;
                    delayedRefresh.Stop();
                }
                else if (e.Mode == PowerModes.Resume)
                {
                    suspended = false;
                    if (QuotaService.AutoRefreshEnabled(settings))
                        ScheduleRefresh(5000);
                }
                ConfigureAutoRefresh();
            });
        }

        private void UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            Post(UpdateTray);
        }

        private static bool LightTaskbar()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(ThemeKey))
                return key != null && object.Equals(key.GetValue("SystemUsesLightTheme"), 1);
        }

        private static Icon BuildTrayIcon(double percent)
        {
            using (var bitmap = new Bitmap(32, 32))
            using (var graphics = Graphics.FromImage(bitmap))
            using (var border = new Pen(LightTaskbar() ? Color.FromArgb(115, 31, 41, 55) : Color.FromArgb(125, 229, 231, 235), 2.5f))
            using (var fill = new Pen(ApplePalette.Create(BackdropMaterial.Opaque, LightTaskbar() ? ThemeAppearance.Light : ThemeAppearance.Dark).QuotaColor(percent), 2.5f))
            using (var glyph = new Pen(LightTaskbar() ? Color.FromArgb(25, 33, 46) : Color.White, 2.2f))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.DrawEllipse(border, 2, 2, 28, 28);
                if (percent > 0)
                    graphics.DrawArc(fill, 2, 2, 28, 28, -90, (float)(Math.Min(100, percent) * 3.6));
                glyph.StartCap = LineCap.Round;
                glyph.EndCap = LineCap.Round;
                graphics.DrawBezier(glyph, 9, 22, 12, 14, 14, 9, 16, 9);
                graphics.DrawBezier(glyph, 16, 9, 18, 9, 20, 14, 23, 22);
                graphics.DrawLine(glyph, 12, 18, 20, 18);
                IntPtr handle = bitmap.GetHicon();
                try
                {
                    using (var inherited = Icon.FromHandle(handle))
                        return (Icon)inherited.Clone();
                }
                finally
                {
                    DestroyIcon(handle);
                }
            }
        }

        private void UpdateTray()
        {
            double? activePct = snapshot.ActiveGemini5hPct();
            double percent = activePct.HasValue ? activePct.Value : 100.0;
            Icon replacement = BuildTrayIcon(percent);
            Icon old = image;
            image = replacement;
            notify.Icon = replacement;
            if (old != null)
                old.Dispose();
            string tooltip = snapshot.BuildStatusTooltip();
            if (string.IsNullOrEmpty(tooltip))
                tooltip = AppConstants.AppTitle;
            int limit = Math.Min(63, tooltip.Length);
            if (limit < tooltip.Length && char.IsHighSurrogate(tooltip[limit - 1]))
                limit--;
            notify.Text = tooltip.Substring(0, limit);
        }

        internal bool IsStartupEnabled()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && key.GetValue(AppConstants.StartupRegistryValueName) != null;
        }

        internal void SetStartupEnabled(bool enabled)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (!enabled)
                        key.DeleteValue(AppConstants.StartupRegistryValueName, false);
                    else
                        key.SetValue(AppConstants.StartupRegistryValueName, QuotaService.QuoteArgument(Application.ExecutablePath));
                }
            }
            catch (Exception error) { ShowError(error.Message); }
            startup.Checked = IsStartupEnabled();
        }

        private void ToggleStartup()
        {
            SetStartupEnabled(!IsStartupEnabled());
        }

        private void OpenPopup()
        {
            if (popup != null && !popup.IsDisposed)
            {
                popup.Activate();
                return;
            }
            Point anchor = Cursor.Position;
            bool stale;
            snapshot = QuotaService.LoadLocalSnapshot(out stale);
            UpdateTray();
            popup = new QuotaPopupForm(this, snapshot, settings, anchor);
            popup.SetRefreshing(refreshing);
            popup.FormClosed += delegate { popup = null; };
            popup.Show();
            popup.Activate();
            if (stale)
                RefreshUsage(QuotaService.LowRiskEnabled(settings), false, false);
        }

        private void ApplySnapshot(UsageSnapshot updated)
        {
            snapshot = updated;
            UpdateTray();
            if (popup != null && !popup.IsDisposed)
                popup.Render(updated);
        }

        private ApplePalette CurrentPalette()
        {
            return ApplePalette.Create(
                AppleTheme.ParseMaterial(QuotaService.BackdropStyleOf(settings)),
                AppleTheme.ParseTheme(QuotaService.ThemeModeOf(settings)));
        }

        internal static void ApplyMenuPalette(ToolStripDropDown menuStrip, ApplePalette pal)
        {
            menuStrip.Renderer = new ToolStripProfessionalRenderer(new AppleMenuColors(pal));
            menuStrip.BackColor = pal.MenuBg;
            menuStrip.ForeColor = pal.MenuText;
            foreach (ToolStripItem item in menuStrip.Items)
            {
                item.ForeColor = pal.MenuText;
                var dd = item as ToolStripMenuItem;
                if (dd != null && dd.HasDropDownItems)
                    ApplyMenuPalette(dd.DropDown, pal);
            }
        }

        private void SyncAppearanceMenuChecks()
        {
            string m = QuotaService.BackdropStyleOf(settings);
            string t = QuotaService.ThemeModeOf(settings);
            miLiquid.Checked = m == "liquid";
            miFrosted.Checked = m == "frosted";
            miOpaque.Checked = m == "opaque";
            miDark.Checked = t == "dark";
            miLight.Checked = t == "light";
            ApplyMenuPalette(menu, CurrentPalette());
        }

        internal void SetPreference(bool auto, bool activeOnly)
        {
            try
            {
                settings = QuotaService.UpdatePreferences(auto, activeOnly);
                ConfigureAutoRefresh();
            }
            catch (Exception error) { ShowError(error.Message); }
        }

        internal void SetAppearance(BackdropMaterial material, ThemeAppearance theme)
        {
            try
            {
                settings = QuotaService.UpdateAppearance(AppleTheme.MaterialToString(material), AppleTheme.ThemeToString(theme));
                ApplyMenuPalette(menu, CurrentPalette());
                if (popup != null && !popup.IsDisposed)
                    popup.ApplyAppearance(material, theme);
            }
            catch (Exception error) { ShowError(error.Message); }
        }

        internal void RefreshUsage(bool activeOnly, bool force, bool explicitAll)
        {
            if (refreshing || isSwitching || suspended)
                return;
            refreshing = true;
            if (popup != null && !popup.IsDisposed)
                popup.SetRefreshing(true);
            bool? risk = activeOnly ? (bool?)true : explicitAll ? (bool?)false : null;
            Task.Run(delegate { return QuotaService.CollectAllAccountsUsage(force, risk); })
                .ContinueWith(delegate(Task<UsageSnapshot> task)
                {
                    Exception failure = task.Exception;
                    Post(delegate
                    {
                        refreshing = false;
                        if (popup != null && !popup.IsDisposed)
                            popup.SetRefreshing(false);
                        if (task.Status == TaskStatus.RanToCompletion)
                        {
                            task.Result.LowRiskMode = QuotaService.LowRiskEnabled(settings);
                            ApplySnapshot(task.Result);
                        }
                        else if (!activeOnly && failure != null)
                            ShowError(failure.GetBaseException().Message);
                        if (runSwitchAfterRefresh)
                        {
                            runSwitchAfterRefresh = false;
                            var action = queuedSwitch;
                            queuedSwitch = null;
                            RunSwitch(action, queuedReopen);
                        }
                        else if (refreshAfterBusy)
                        {
                            refreshAfterBusy = false;
                            ScheduleRefresh(100);
                        }
                    });
                });
        }

        private void RunSwitch(Func<SwitchResult> action, bool reopen)
        {
            if (isSwitching)
                return;
            if (refreshing)
            {
                if (!runSwitchAfterRefresh)
                {
                    runSwitchAfterRefresh = true;
                    queuedSwitch = action;
                    queuedReopen = reopen;
                }
                return;
            }
            isSwitching = true;
            Task.Run(action).ContinueWith(delegate(Task<SwitchResult> task)
            {
                Exception failure = task.Exception;
                Post(delegate
                {
                    isSwitching = false;
                    var result = task.Status == TaskStatus.RanToCompletion ? task.Result : default(SwitchResult);
                    if (task.Status != TaskStatus.RanToCompletion)
                        ShowError(failure == null ? "操作已取消" : failure.GetBaseException().Message);
                    else if (!SwitcherEngine.ResultSucceeded(result))
                        ShowError(SwitcherEngine.ResultMessage(result));
                    bool stale;
                    ApplySnapshot(QuotaService.LoadLocalSnapshot(out stale));
                    if (reopen && popup == null)
                        OpenPopup();
                    refreshAfterBusy = false;
                    ScheduleRefresh(12000);
                });
            });
        }

        internal void SwitchAccount(string key)
        {
            RunSwitch(delegate { return SwitcherEngine.SwitchToAccount(key); }, false);
        }

        internal void DeleteAccount(string key)
        {
            RunSwitch(delegate { return SwitcherEngine.DeleteSavedAccount(key); }, false);
        }

        internal void SaveAccount()
        {
            if (isSwitching || runSwitchAfterRefresh)
                return;
            RunSwitch(delegate { return SwitcherEngine.SaveCurrentAccount(null, PromptEmailOnUi); }, true);
        }

        private string PromptEmailOnUi(string message, string suggestedEmail)
        {
            try
            {
                return (string)dispatcher.Invoke((Func<string>)delegate
                {
                    QuotaPopupForm activePopup = (popup != null && !popup.IsDisposed && popup.Visible) ? popup : null;
                    if (activePopup != null)
                        activePopup.SetShowingDialog(true);
                    try
                    {
                        return PromptEmail(activePopup, message, suggestedEmail, CurrentPalette());
                    }
                    finally
                    {
                        if (activePopup != null && !activePopup.IsDisposed)
                            activePopup.SetShowingDialog(false);
                    }
                });
            }
            catch (ObjectDisposedException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static string PromptEmail(IWin32Window owner, string message, string suggestedEmail, ApplePalette pal)
        {
            if (pal == null)
                pal = ApplePalette.Create(BackdropMaterial.Opaque, ThemeAppearance.Dark);
            using (var dialog = new ApplePromptDialog(pal))
            using (var promptLabel = new Label())
            using (var inputFrame = new Panel())
            using (var input = new TextBox())
            using (var font = AppleTheme.CreateTextFont(9.5f, FontStyle.Regular))
            {
                dialog.Text = "保存 Antigravity 账号";
                dialog.Font = font;
                dialog.BackColor = pal.WindowBg;
                dialog.ForeColor = pal.LabelPrimary;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MaximizeBox = false;
                dialog.MinimizeBox = false;
                dialog.ShowInTaskbar = false;
                dialog.TopMost = true;
                dialog.StartPosition = FormStartPosition.CenterScreen;
                dialog.AutoScaleMode = AutoScaleMode.Dpi;
                dialog.ClientSize = new Size(416, 162);
                dialog.HandleCreated += delegate { AppleTheme.ApplyAppleWindowChrome(dialog.Handle, pal); };

                promptLabel.Text = message;
                promptLabel.ForeColor = pal.LabelSecondary;
                promptLabel.Font = font;
                promptLabel.SetBounds(18, 16, 380, 40);

                inputFrame.BackColor = pal.CardBg;
                inputFrame.SetBounds(18, 62, 380, 34);
                inputFrame.Paint += delegate(object s, PaintEventArgs pe)
                {
                    pe.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var path = AppleTheme.RoundedRect(new RectangleF(0.5f, 0.5f, inputFrame.Width - 1.5f, inputFrame.Height - 1.5f), 8f))
                    using (var pen = new Pen(input.Focused ? pal.SystemBlue : pal.CardBorder, 1f))
                    {
                        pe.Graphics.DrawPath(pen, path);
                    }
                };

                input.Text = suggestedEmail ?? "";
                input.BackColor = pal.CardBg;
                input.ForeColor = pal.LabelPrimary;
                input.BorderStyle = BorderStyle.None;
                input.Font = font;
                input.SetBounds(10, 8, 360, 20);
                input.GotFocus += delegate { inputFrame.Invalidate(); };
                input.LostFocus += delegate { inputFrame.Invalidate(); };
                inputFrame.Controls.Add(input);

                var okButton = new ApplePillButton("确定", AppleIconKind.None, AppleButtonTone.Accent, delegate
                {
                    dialog.DialogResult = DialogResult.OK;
                    dialog.Close();
                });
                okButton.Font = font;
                okButton.SetBounds(226, 112, 82, 34);

                var cancelButton = new ApplePillButton("取消", AppleIconKind.None, AppleButtonTone.Neutral, delegate
                {
                    dialog.DialogResult = DialogResult.Cancel;
                    dialog.Close();
                });
                cancelButton.Font = font;
                cancelButton.SetBounds(316, 112, 82, 34);

                dialog.KeyPreview = true;
                dialog.KeyDown += delegate(object s, KeyEventArgs ke)
                {
                    if (ke.KeyCode == Keys.Enter)
                    {
                        dialog.DialogResult = DialogResult.OK;
                        dialog.Close();
                    }
                    else if (ke.KeyCode == Keys.Escape)
                    {
                        dialog.DialogResult = DialogResult.Cancel;
                        dialog.Close();
                    }
                };

                dialog.Controls.AddRange(new Control[] { promptLabel, inputFrame, okButton, cancelButton });
                dialog.Shown += delegate
                {
                    dialog.Activate();
                    input.Focus();
                    input.SelectAll();
                };

                DialogResult dr = owner != null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
                if (dr != DialogResult.OK)
                    return null;
                string value = input.Text;
                return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            }
        }

        internal void AddAccount(IWin32Window owner)
        {
            if (isSwitching || runSwitchAfterRefresh)
                return;
            var choice = MessageBox.Show(owner, "先保存当前账号，再退出 Antigravity 并重新打开。请在 Antigravity 登录新账号，完成后回到托盘点击「保存当前」。",
                "添加 Antigravity 账号", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
            if (choice == DialogResult.OK)
                RunSwitch(delegate { return SwitcherEngine.LogoutAndRelaunch(PromptEmailOnUi); }, false);
        }

        internal void OpenAntigravity()
        {
            Task.Run(delegate
            {
                try
                {
                    if (!SwitcherEngine.OpenAntigravity())
                        Post(delegate { ShowError("无法启动 Antigravity"); });
                }
                catch (Exception ex) { Post(delegate { ShowError(ex.Message); }); }
            });
        }

        internal void OpenDashboard()
        {
            try
            {
                QuotaService.GenerateHtmlDashboard(snapshot, snapshot.ActiveKey);
                string uri = new Uri(Path.GetFullPath(AppPaths.DashboardPath)).AbsoluteUri;
                string edge = FindEdge();
                var start = edge == null ? new ProcessStartInfo(uri) { UseShellExecute = true } :
                    new ProcessStartInfo(edge, QuotaService.QuoteArgument("--app=" + uri))
                    { UseShellExecute = false, CreateNoWindow = true };
                using (Process.Start(start)) { }
            }
            catch (Exception error) { ShowError(error.Message); }
        }

        private static string FindEdge()
        {
            foreach (RegistryKey scope in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                using (var key = scope.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe"))
                {
                    string path = key == null ? null : key.GetValue("") as string;
                    if (File.Exists(path))
                        return path;
                }
            }
            foreach (var folder in new[]
            {
                Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.LocalApplicationData
            })
            {
                string path = Path.Combine(Environment.GetFolderPath(folder), "Microsoft", "Edge", "Application", "msedge.exe");
                if (File.Exists(path))
                    return path;
            }
            return null;
        }

        private void ShowError(string message)
        {
            notify.ShowBalloonTip(3500, AppConstants.AppTitle, DiagnosticLogger.Redact(message), ToolTipIcon.Warning);
        }

        protected override void ExitThreadCore()
        {
            exiting = true;
            if (popup != null)
                popup.Close();
            base.ExitThreadCore();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                exiting = true;
                SystemEvents.PowerModeChanged -= PowerModeChanged;
                SystemEvents.UserPreferenceChanged -= UserPreferenceChanged;
                if (activation != null)
                    activation.Unregister(null);
                autoRefresh.Dispose();
                delayedRefresh.Dispose();
                notify.Visible = false;
                notify.Dispose();
                if (image != null)
                    image.Dispose();
                menu.Dispose();
                dispatcher.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class ApplePromptDialog : Form, IBackdropHost
    {
        private readonly ApplePalette palette;
        public ApplePromptDialog(ApplePalette palette)
        {
            this.palette = ApplePalette.Create(BackdropMaterial.Opaque, palette.IsDark ? ThemeAppearance.Dark : ThemeAppearance.Light);
        }
        public Bitmap CurrentBackdrop { get { return null; } }
        public Bitmap RawBackdrop { get { return null; } }
        public ApplePalette CurrentPalette { get { return palette; } }
    }

    internal sealed class AppleMenuColors : ProfessionalColorTable
    {
        private readonly ApplePalette pal;
        public AppleMenuColors(ApplePalette palette)
        {
            pal = palette ?? ApplePalette.Create(BackdropMaterial.Opaque, ThemeAppearance.Dark);
        }
        public override Color ToolStripDropDownBackground { get { return pal.MenuBg; } }
        public override Color ImageMarginGradientBegin { get { return pal.MenuBg; } }
        public override Color ImageMarginGradientMiddle { get { return pal.MenuBg; } }
        public override Color ImageMarginGradientEnd { get { return pal.MenuBg; } }
        public override Color MenuItemSelected { get { return pal.MenuHover; } }
        public override Color MenuItemBorder { get { return pal.MenuBorder; } }
        public override Color MenuBorder { get { return pal.MenuBorder; } }
        public override Color SeparatorDark { get { return pal.MenuBorder; } }
        public override Color SeparatorLight { get { return pal.MenuBg; } }
    }

    internal sealed class QuotaPopupForm : Form, IBackdropHost
    {
        private readonly TrayApplicationContext app;
        private readonly bool previewMode;
        private readonly BackdropFlowPanel list = new BackdropFlowPanel();
        private readonly BackdropPanel settingsPanel = new BackdropPanel();
        private Point anchor;
        private Rectangle work;
        private BackdropMaterial material;
        private ThemeAppearance theme;
        private ApplePalette palette;
        private Bitmap screenBuffer;
        private Rectangle screenBufferRect;
        private Bitmap backdropImage;
        private Bitmap transitionFromBackdrop;
        private Bitmap transitionTargetBackdrop;
        private float transitionProgress = 1f;
        private readonly System.Windows.Forms.Timer transitionTimer = new System.Windows.Forms.Timer();
        private long transitionLastTickMs;

        private readonly ApplePillButton backButton;
        private readonly AppleIconButton settingsButton;
        private readonly AppleIconButton themeButton;
        private readonly AppleIconButton refreshButton;

        // Settings controls (moved out of main view for Apple simplicity!)
        private readonly AppleSegmentedControl materialSegment;
        private readonly AppleToggleSwitch autoSwitch;
        private readonly AppleToggleSwitch lowRiskSwitch;
        private readonly AppleToggleSwitch startupSwitch;
        private readonly ApplePillButton settingsDoneButton;

        private readonly ToolTip tips = new ToolTip();
        private readonly ContextMenuStrip cardMenu = new ContextMenuStrip();
        private readonly Font titleFont = AppleTheme.CreateDisplayFont(11.5f, FontStyle.Bold);
        private readonly Font subtitleFont = AppleTheme.CreateTextFont(8.8f, FontStyle.Regular);
        private readonly Font segmentFont = AppleTheme.CreateTextFont(8.6f, FontStyle.Bold);
        private readonly Font sectionFont = AppleTheme.CreateTextFont(9.4f, FontStyle.Bold);
        private readonly Font rowTitleFont = AppleTheme.CreateTextFont(9.2f, FontStyle.Bold);
        private readonly Font rowDescFont = AppleTheme.CreateTextFont(8.0f, FontStyle.Regular);
        private readonly Font controlFont = AppleTheme.CreateTextFont(8.8f, FontStyle.Regular);
        private readonly Font buttonFont = AppleTheme.CreateTextFont(8.8f, FontStyle.Regular);
        private readonly Font statusFont = AppleTheme.CreateTextFont(8.2f, FontStyle.Regular);

        private int cardHeight;
        private int gap;
        private int padX;
        private int settingsCard1Height;
        private int settingsCard2Height;
        private int settingsRowHeight;
        private bool fromBottomAnchor;
        private int anchorEdgeY;

        private readonly BackdropPanel header = new BackdropPanel();
        private readonly BackdropPanel footer = new BackdropPanel();
        private readonly ApplePillButton[] footerButtons;
        private readonly ApplePillButton saveButton;
        private UsageSnapshot lastSnapshot;
        private string contextKey;
        private string lastSignature;
        private bool showingDialog;
        private bool isRefreshing;
        private bool inSettings;
        private bool syncingControls;
        private int targetTopY;
        private int slideFromDelta;
        private SpringValue enterSpring;
        private readonly System.Windows.Forms.Timer enterTimer = new System.Windows.Forms.Timer();
        private long enterLastTickMs;
        private const int WmDpiChanged = 0x02E0;

        public Bitmap CurrentBackdrop { get { return backdropImage; } }
        public Bitmap RawBackdrop { get { return screenBuffer; } }
        public ApplePalette CurrentPalette { get { return palette; } }

        public QuotaPopupForm(TrayApplicationContext app, UsageSnapshot snapshot, AppSettings settings, Point anchor)
            : this(app, snapshot, settings, anchor, false)
        {
        }

        internal QuotaPopupForm(TrayApplicationContext app, UsageSnapshot snapshot, AppSettings settings, Point anchor, bool previewMode)
        {
            this.app = app;
            this.previewMode = previewMode;
            this.anchor = anchor;
            work = Screen.FromPoint(anchor).WorkingArea;
            material = AppleTheme.ParseMaterial(QuotaService.BackdropStyleOf(settings));
            theme = AppleTheme.ParseTheme(QuotaService.ThemeModeOf(settings));
            palette = ApplePalette.Create(material, theme);

            StartPosition = FormStartPosition.Manual;
            Location = anchor;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = !previewMode;
            DoubleBuffered = true;
            KeyPreview = true;
            BackColor = palette.WindowBg;
            ForeColor = palette.LabelPrimary;
            Font = controlFont;
            Padding = new Padding(1);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            IntPtr window = Handle;

            // === Header ===
            header.Dock = DockStyle.Top;
            header.Paint += PaintHeader;

            backButton = new ApplePillButton("返回", AppleIconKind.ChevronLeft, AppleButtonTone.Neutral, delegate
            {
                SetSettingsOpen(false, true);
            }) { Font = buttonFont, Visible = false };

            settingsButton = new AppleIconButton(AppleIconKind.Gear, "打开设置", delegate
            {
                settingsButton.TriggerFlipSpin();
                SetSettingsOpen(true, true);
            });
            tips.SetToolTip(settingsButton, "设置（背板材质、自动刷新、低风险、开机自启）");

            // Light / Dark theme button stays in its original position!
            themeButton = new AppleIconButton(theme == ThemeAppearance.Dark ? AppleIconKind.Sun : AppleIconKind.Moon, "切换亮暗主题", delegate
            {
                var next = theme == ThemeAppearance.Dark ? ThemeAppearance.Light : ThemeAppearance.Dark;
                themeButton.TriggerFlipSpin();
                ApplyAppearance(material, next);
                if (this.app != null)
                    this.app.SetAppearance(material, next);
            });
            tips.SetToolTip(themeButton, theme == ThemeAppearance.Dark ? "切换到亮色模式" : "切换到暗色模式");

            refreshButton = new AppleIconButton(AppleIconKind.Refresh, "立即全量刷新", delegate
            {
                if (this.app != null)
                    this.app.RefreshUsage(false, true, true);
            });
            tips.SetToolTip(refreshButton, "立即全量刷新全部账号额度");

            header.Controls.Add(backButton);
            header.Controls.Add(settingsButton);
            header.Controls.Add(themeButton);
            header.Controls.Add(refreshButton);

            // === Settings Panel (in-place Apple System Settings view) ===
            settingsPanel.Dock = DockStyle.Fill;
            settingsPanel.Visible = false;
            settingsPanel.Paint += PaintSettingsPanel;
            settingsPanel.MouseClick += OnSettingsPanelClick;

            materialSegment = new AppleSegmentedControl(new[] { "液态玻璃", "毛玻璃", "不透明" }, MaterialToIndex(material)) { Font = segmentFont, HostedOnCard = true };
            materialSegment.SelectedIndexChanged += delegate
            {
                if (syncingControls)
                    return;
                var next = IndexToMaterial(materialSegment.SelectedIndex);
                ApplyAppearance(next, theme);
                if (this.app != null)
                    this.app.SetAppearance(next, theme);
            };
            tips.SetToolTip(materialSegment, "切换背板材质：液态玻璃 / 毛玻璃 / 不透明");

            autoSwitch = new AppleToggleSwitch("", QuotaService.AutoRefreshEnabled(settings)) { HostedOnCard = true, AccessibleName = "每分钟自动刷新" };
            lowRiskSwitch = new AppleToggleSwitch("", QuotaService.LowRiskEnabled(settings)) { HostedOnCard = true, AccessibleName = "低风险模式" };
            startupSwitch = new AppleToggleSwitch("", this.app != null && this.app.IsStartupEnabled()) { HostedOnCard = true, AccessibleName = "开机自动启动" };

            autoSwitch.CheckedChanged += delegate
            {
                if (!syncingControls && this.app != null)
                    this.app.SetPreference(autoSwitch.Checked, lowRiskSwitch.Checked);
            };
            lowRiskSwitch.CheckedChanged += delegate
            {
                if (!syncingControls && this.app != null)
                    this.app.SetPreference(autoSwitch.Checked, lowRiskSwitch.Checked);
            };
            startupSwitch.CheckedChanged += delegate
            {
                if (!syncingControls && this.app != null)
                    this.app.SetStartupEnabled(startupSwitch.Checked);
            };

            settingsPanel.Controls.Add(materialSegment);
            settingsPanel.Controls.Add(autoSwitch);
            settingsPanel.Controls.Add(lowRiskSwitch);
            settingsPanel.Controls.Add(startupSwitch);

            // === Footer ===
            footer.Dock = DockStyle.Bottom;
            footer.Paint += PaintFooter;

            saveButton = new ApplePillButton("保存当前", AppleIconKind.Save, AppleButtonTone.Neutral, delegate
            {
                if (this.app != null)
                    this.app.SaveAccount();
            }) { Font = buttonFont };

            footerButtons = new[]
            {
                new ApplePillButton("添加账号", AppleIconKind.Plus, AppleButtonTone.Neutral, delegate
                {
                    if (this.app == null) return;
                    showingDialog = true;
                    try { this.app.AddAccount(this); }
                    finally { showingDialog = false; }
                }) { Font = buttonFont },
                saveButton,
                new ApplePillButton("详情", AppleIconKind.Chart, AppleButtonTone.Neutral, delegate
                {
                    if (this.app != null)
                        this.app.OpenDashboard();
                }) { Font = buttonFont },
                new ApplePillButton("打开", AppleIconKind.Launch, AppleButtonTone.Neutral, delegate
                {
                    if (this.app != null)
                        this.app.OpenAntigravity();
                }) { Font = buttonFont },
                new ApplePillButton("退出", AppleIconKind.Power, AppleButtonTone.GhostDanger, delegate
                {
                    if (this.app != null)
                        this.app.ExitThread();
                }) { Font = buttonFont }
            };
            for (int i = 0; i < footerButtons.Length; i++)
                footer.Controls.Add(footerButtons[i]);

            settingsDoneButton = new ApplePillButton("完成", AppleIconKind.None, AppleButtonTone.Accent, delegate
            {
                SetSettingsOpen(false, true);
            }) { Font = buttonFont, Visible = false };
            footer.Controls.Add(settingsDoneButton);

            // === Main Account List ===
            list.Dock = DockStyle.Fill;
            list.AutoScroll = true;
            list.FlowDirection = FlowDirection.TopDown;
            list.WrapContents = false;

            Controls.Add(list);
            Controls.Add(settingsPanel);
            Controls.Add(footer);
            Controls.Add(header);

            cardMenu.Font = controlFont;
            cardMenu.Items.Add("移除此账号", null, delegate
            {
                if (!string.IsNullOrEmpty(contextKey) && this.app != null)
                    this.app.DeleteAccount(contextKey);
            });
            TrayApplicationContext.ApplyMenuPalette(cardMenu, palette);

            enterTimer.Interval = 16;
            enterTimer.Tick += OnEnterAnimTick;
            enterSpring = new SpringValue(1f);

            transitionTimer.Interval = 16;
            transitionTimer.Tick += OnTransitionTick;

            ApplyMetricsForDpi();
            Render(snapshot);
            CaptureUnderlyingScreenBuffer(true);
            RebuildBackdrop(false);
        }

        internal void SetPreviewButtonClick()
        {
            if (footerButtons != null && footerButtons.Length > 1)
                footerButtons[1].SetPreviewInteractiveState(true, 0.42f);
        }

        internal void SetSettingsOpen(bool open, bool animate)
        {
            if (inSettings == open)
                return;
            inSettings = open;
            if (inSettings && app != null)
            {
                syncingControls = true;
                try { startupSwitch.SetCheckedSilent(app.IsStartupEnabled()); }
                finally { syncingControls = false; }
            }

            SuspendLayout();
            list.Visible = !inSettings;
            settingsPanel.Visible = inSettings;
            backButton.Visible = inSettings;
            settingsButton.Visible = !inSettings;
            refreshButton.Visible = !inSettings;
            for (int i = 0; i < footerButtons.Length; i++)
                footerButtons[i].Visible = !inSettings;
            settingsDoneButton.Visible = inSettings;

            UpdateWindowBoundsForCurrentView();
            ResumeLayout(true);

            RebuildBackdrop(animate && !previewMode && Visible && AppleTheme.AnimationsEnabled);
            Invalidate(true);
        }

        private static int MaterialToIndex(BackdropMaterial m)
        {
            if (m == BackdropMaterial.Frosted) return 1;
            if (m == BackdropMaterial.Opaque) return 2;
            return 0;
        }

        private static BackdropMaterial IndexToMaterial(int idx)
        {
            if (idx == 1) return BackdropMaterial.Frosted;
            if (idx == 2) return BackdropMaterial.Opaque;
            return BackdropMaterial.Liquid;
        }

        internal void ApplyAppearance(BackdropMaterial nextMaterial, ThemeAppearance nextTheme)
        {
            if (material == nextMaterial && theme == nextTheme && backdropImage != null)
                return;
            bool themeChanged = theme != nextTheme;
            material = nextMaterial;
            theme = nextTheme;
            palette = ApplePalette.Create(material, theme);
            BackColor = palette.WindowBg;
            ForeColor = palette.LabelPrimary;

            syncingControls = true;
            try
            {
                materialSegment.SetIndexImmediate(MaterialToIndex(material));
                themeButton.IconKind = theme == ThemeAppearance.Dark ? AppleIconKind.Sun : AppleIconKind.Moon;
                tips.SetToolTip(themeButton, theme == ThemeAppearance.Dark ? "切换到亮色模式" : "切换到暗色模式");
            }
            finally
            {
                syncingControls = false;
            }

            if (previewMode && themeChanged)
                CaptureUnderlyingScreenBuffer(true);
            else if (screenBuffer == null && !Visible)
                CaptureUnderlyingScreenBuffer(false);

            AppleTheme.ApplyAppleWindowChrome(Handle, palette);
            TrayApplicationContext.ApplyMenuPalette(cardMenu, palette);
            RebuildBackdrop(!previewMode && Visible && AppleTheme.AnimationsEnabled);
            Invalidate(true);
        }

        private int ComputeMainViewHeight(int accountCount)
        {
            int fixedH = header.Height + footer.Height + 2;
            int listH = Math.Max(1, accountCount) * (cardHeight + gap) + ScalePx(2);
            return Math.Min(fixedH + listH, work.Height - padX * 2);
        }

        private int ComputeSettingsViewHeight()
        {
            int contentH = settingsCard1Height + gap + settingsCard2Height + gap + ScalePx(4);
            return Math.Min(header.Height + contentH + footer.Height + 2, work.Height - padX * 2);
        }

        // Captures a vertical desktop slice tall enough to cover BOTH Main View and Settings View
        // BEFORE the window is ever shown, so resizing between views keeps pixel-perfect live glass!
        private void CaptureUnderlyingScreenBuffer(bool force)
        {
            int count = lastSnapshot != null ? lastSnapshot.Accounts.Count : 1;
            int w = Math.Max(2, Width);
            int maxH = Math.Max(Height, Math.Max(ComputeMainViewHeight(count), ComputeSettingsViewHeight()));
            int bufTop = fromBottomAnchor ? Math.Max(work.Top, anchorEdgeY - maxH) : targetTopY;
            int bufBottom = fromBottomAnchor ? anchorEdgeY : Math.Min(work.Bottom, targetTopY + maxH);
            int bufH = Math.Max(Height, bufBottom - bufTop);
            var rect = new Rectangle(Location.X, bufTop, w, bufH);

            if (!force && screenBuffer != null && screenBufferRect.Contains(new Rectangle(Location.X, targetTopY, w, Height)))
                return;

            Bitmap next;
            if (previewMode)
            {
                next = AppleBackdropRenderer.CreateSyntheticPreviewBackground(rect.Width, rect.Height, theme == ThemeAppearance.Dark);
            }
            else if (!Visible)
            {
                next = AppleBackdropRenderer.CaptureScreenRegion(rect);
            }
            else
            {
                return;
            }
            if (screenBuffer != null)
                screenBuffer.Dispose();
            screenBuffer = next;
            screenBufferRect = rect;
        }

        private Bitmap SliceCurrentScreenBehind()
        {
            if (screenBuffer == null)
                return null;
            int w = Math.Max(2, Width);
            int h = Math.Max(2, Height);
            int sx = Math.Max(0, Math.Min(screenBuffer.Width - 1, Location.X - screenBufferRect.X));
            int sy = Math.Max(0, Math.Min(screenBuffer.Height - 1, targetTopY - screenBufferRect.Y));
            int sw = Math.Min(w, screenBuffer.Width - sx);
            int sh = Math.Min(h, screenBuffer.Height - sy);
            var slice = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(slice))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(screenBuffer, new Rectangle(0, 0, w, h), new Rectangle(sx, sy, Math.Max(1, sw), Math.Max(1, sh)), GraphicsUnit.Pixel);
            }
            return slice;
        }

        private void RebuildBackdrop(bool animate)
        {
            Bitmap slice = SliceCurrentScreenBehind();
            Bitmap target;
            try
            {
                target = AppleBackdropRenderer.RenderBackdrop(slice, Math.Max(2, Width), Math.Max(2, Height), material, theme);
            }
            finally
            {
                if (slice != null)
                    slice.Dispose();
            }

            if (!animate || backdropImage == null || backdropImage.Width != target.Width || backdropImage.Height != target.Height)
            {
                transitionTimer.Stop();
                if (transitionFromBackdrop != null) { transitionFromBackdrop.Dispose(); transitionFromBackdrop = null; }
                if (transitionTargetBackdrop != null) { transitionTargetBackdrop.Dispose(); transitionTargetBackdrop = null; }
                if (backdropImage != null)
                    backdropImage.Dispose();
                backdropImage = target;
                transitionProgress = 1f;
                return;
            }

            if (transitionFromBackdrop != null)
                transitionFromBackdrop.Dispose();
            transitionFromBackdrop = (Bitmap)backdropImage.Clone();
            if (transitionTargetBackdrop != null)
                transitionTargetBackdrop.Dispose();
            transitionTargetBackdrop = target;
            transitionProgress = 0f;
            transitionLastTickMs = Environment.TickCount;
            if (!transitionTimer.Enabled)
                transitionTimer.Start();
        }

        private void OnTransitionTick(object sender, EventArgs e)
        {
            if (transitionFromBackdrop == null || transitionTargetBackdrop == null)
            {
                transitionTimer.Stop();
                return;
            }
            long now = Environment.TickCount;
            float dt = Math.Max(0.004f, Math.Min(0.04f, (now - transitionLastTickMs) / 1000f));
            transitionLastTickMs = now;
            transitionProgress = Math.Min(1f, transitionProgress + dt / 0.22f);
            float t = 1f - (1f - transitionProgress) * (1f - transitionProgress) * (1f - transitionProgress);

            int w = transitionTargetBackdrop.Width;
            int h = transitionTargetBackdrop.Height;
            var blended = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(blended))
            {
                g.DrawImageUnscaled(transitionFromBackdrop, 0, 0);
                using (var attrs = new System.Drawing.Imaging.ImageAttributes())
                {
                    var cm = new System.Drawing.Imaging.ColorMatrix();
                    cm.Matrix33 = t;
                    attrs.SetColorMatrix(cm, System.Drawing.Imaging.ColorMatrixFlag.Default, System.Drawing.Imaging.ColorAdjustType.Bitmap);
                    g.DrawImage(transitionTargetBackdrop, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel, attrs);
                }
            }
            if (backdropImage != null)
                backdropImage.Dispose();
            backdropImage = blended;
            Invalidate(true);

            if (transitionProgress >= 1f)
            {
                transitionTimer.Stop();
                if (backdropImage != null)
                    backdropImage.Dispose();
                backdropImage = transitionTargetBackdrop;
                transitionTargetBackdrop = null;
                if (transitionFromBackdrop != null)
                {
                    transitionFromBackdrop.Dispose();
                    transitionFromBackdrop = null;
                }
                Invalidate(true);
            }
        }

        private void PaintHeader(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            if (inSettings)
            {
                int titleLeft = backButton.Right + ScalePx(10);
                int titleRight = themeButton.Left - ScalePx(10);
                if (titleRight > titleLeft + ScalePx(20))
                {
                    TextRenderer.DrawText(g, "设置", titleFont,
                        new Rectangle(titleLeft, 0, titleRight - titleLeft, header.Height),
                        palette.LabelPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                }
                return;
            }

            int emblemSize = ScalePx(24);
            int emblemY = (header.Height - emblemSize) / 2;
            AppleTheme.DrawAntigravityEmblem(g, new RectangleF(padX, emblemY, emblemSize, emblemSize), palette);

            int textX = padX + emblemSize + ScalePx(8);
            Size titleSize = TextRenderer.MeasureText("Antigravity", titleFont, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "Antigravity", titleFont,
                new Rectangle(textX, 0, titleSize.Width + ScalePx(4), header.Height),
                palette.LabelPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

            int subX = textX + titleSize.Width + ScalePx(8);
            int subRight = settingsButton.Left - ScalePx(10);
            if (subRight > subX + ScalePx(28))
            {
                string subText = isRefreshing ? "刷新中..." : "账号额度";
                Color subColor = isRefreshing ? palette.SystemBlueLight : palette.LabelTertiary;
                TextRenderer.DrawText(g, subText, subtitleFont,
                    new Rectangle(subX, ScalePx(1), subRight - subX, header.Height),
                    subColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
        }

        private void DrawGlassSettingsCard(Graphics g, RectangleF rect)
        {
            float radius = ScalePx(14);
            using (var outline = AppleTheme.RoundedRect(rect, radius))
            using (var fill = new SolidBrush(palette.CardBg))
            {
                AppleTheme.PaintLiquidLensRefraction(settingsPanel, g, outline, rect, 1.03f);
                g.FillPath(fill, outline);
                if (palette.CardInnerSheen.A > 0)
                {
                    GraphicsState clipState = g.Save();
                    try
                    {
                        g.SetClip(outline);
                        var sheenRect = new RectangleF(rect.X, rect.Y, rect.Width, ScalePx(14));
                        using (var sheen = new LinearGradientBrush(sheenRect, palette.CardInnerSheen, Color.FromArgb(0, palette.CardInnerSheen), 90f))
                            g.FillRectangle(sheen, sheenRect);
                    }
                    finally { g.Restore(clipState); }
                }
                if (palette.Material == BackdropMaterial.Liquid)
                    AppleBackdropRenderer.DrawCornerFresnelRim(g, rect, radius, palette.SpecularCornerLight, palette.SpecularBounceLight, 1.3f);
                else
                {
                    using (var borderBrush = new LinearGradientBrush(rect, palette.CardBorderTop, palette.CardBorder, 90f))
                    using (var borderPen = new Pen(borderBrush, 1f))
                        g.DrawPath(borderPen, outline);
                }
            }
        }

        private void PaintSettingsPanel(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            int innerW = settingsPanel.Width - padX * 2;
            if (innerW <= ScalePx(40))
                return;

            // Card 1: 背板材质 (液态玻璃 / 毛玻璃 / 不透明)
            var card1 = new RectangleF(padX + 0.5f, ScalePx(2) + 0.5f, innerW - 1.5f, settingsCard1Height - 1f);
            DrawGlassSettingsCard(g, card1);

            int cPad = ScalePx(15);
            int c1TopY = (int)card1.Top + ScalePx(12);
            TextRenderer.DrawText(g, "背板材质", sectionFont,
                new Rectangle((int)card1.Left + cPad, c1TopY, innerW - cPad * 2 - ScalePx(80), ScalePx(20)),
                palette.LabelPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "即时生效", rowDescFont,
                new Rectangle((int)card1.Right - cPad - ScalePx(80), c1TopY, ScalePx(80), ScalePx(20)),
                palette.LabelTertiary, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

            // Card 2: 基础设置 (自动刷新 / 低风险 / 开机自启)
            float card2Top = card1.Bottom + gap;
            var card2 = new RectangleF(padX + 0.5f, card2Top + 0.5f, innerW - 1.5f, settingsCard2Height - 1f);
            DrawGlassSettingsCard(g, card2);

            string[] rowTitles = { "每分钟自动刷新", "低风险模式", "开机自动启动" };
            string[] rowDescs =
            {
                "后台每 60 秒静默更新当前登录账号额度",
                "自动刷新时仅查当前账号，避免多号轮询风控",
                "登录 Windows 时在系统托盘静默运行"
            };
            int textW = innerW - cPad * 2 - ScalePx(52);
            for (int i = 0; i < 3; i++)
            {
                int ry = (int)card2.Top + i * settingsRowHeight;
                if (i > 0)
                {
                    using (var sep = new Pen(palette.Hairline, 1f))
                        g.DrawLine(sep, (int)card2.Left + cPad, ry, (int)card2.Right - cPad, ry);
                }
                TextRenderer.DrawText(g, rowTitles[i], rowTitleFont,
                    new Rectangle((int)card2.Left + cPad, ry + ScalePx(10), textW, ScalePx(20)),
                    palette.LabelPrimary, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, rowDescs[i], rowDescFont,
                    new Rectangle((int)card2.Left + cPad, ry + ScalePx(30), textW, ScalePx(18)),
                    palette.LabelTertiary, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }

        private void OnSettingsPanelClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
                return;
            int card2Top = ScalePx(2) + settingsCard1Height + gap;
            if (e.X < padX || e.X > settingsPanel.Width - padX || e.Y < card2Top || e.Y >= card2Top + settingsCard2Height)
                return;
            int row = (e.Y - card2Top) / Math.Max(1, settingsRowHeight);
            if (row == 0) autoSwitch.Checked = !autoSwitch.Checked;
            else if (row == 1) lowRiskSwitch.Checked = !lowRiskSwitch.Checked;
            else if (row == 2) startupSwitch.Checked = !startupSwitch.Checked;
        }

        private void PaintFooter(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var pen = new Pen(palette.Hairline, 1f))
                g.DrawLine(pen, padX, 0, Math.Max(padX, footer.Width - padX), 0);
            if (inSettings)
            {
                string meta = "Antigravity Switcher · v" + AppConstants.AppVersion;
                TextRenderer.DrawText(g, meta, statusFont,
                    new Rectangle(padX, 0, Math.Max(0, settingsDoneButton.Left - padX - ScalePx(10)), footer.Height),
                    palette.LabelTertiary, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }

        internal void SetShowingDialog(bool active)
        {
            showingDialog = active;
        }

        private int ComputeMinPopupWidth()
        {
            int btnGap = ScalePx(7);
            int footerWidth = padX * 2 + 2 + btnGap * (footerButtons.Length - 1);
            for (int i = 0; i < footerButtons.Length; i++)
                footerWidth += footerButtons[i].MeasureIdealWidth(buttonFont);
            return Math.Max(ScalePx(512), footerWidth);
        }

        private void ApplyMetricsForDpi()
        {
            padX = ScalePx(14);
            gap = ScalePx(10);
            cardHeight = ScalePx(176);
            settingsCard1Height = ScalePx(92);
            settingsRowHeight = ScalePx(58);
            settingsCard2Height = settingsRowHeight * 3;

            header.Height = ScalePx(52);
            int iconBtnSz = ScalePx(28);
            settingsButton.Size = new Size(iconBtnSz, iconBtnSz);
            themeButton.Size = new Size(iconBtnSz, iconBtnSz);
            refreshButton.Size = new Size(iconBtnSz, iconBtnSz);
            backButton.Size = new Size(backButton.MeasureIdealWidth(buttonFont), ScalePx(28));

            footer.Height = ScalePx(58);
            settingsDoneButton.Size = new Size(ScalePx(76), ScalePx(32));
            list.Padding = new Padding(padX, 0, padX, 0);
        }

        private void LayoutHeaderFooterAndSettings(int innerWidth)
        {
            int btnGapHdr = ScalePx(6);
            int rx = innerWidth - padX - refreshButton.Width;
            refreshButton.Location = new Point(rx, (header.Height - refreshButton.Height) / 2);

            // Light / Dark theme toggle stays in its original spot on main view, and aligns flush right in Settings
            int tx = inSettings ? rx : (rx - btnGapHdr - themeButton.Width);
            themeButton.Location = new Point(tx, (header.Height - themeButton.Height) / 2);

            int gx = tx - btnGapHdr - settingsButton.Width;
            settingsButton.Location = new Point(gx, (header.Height - settingsButton.Height) / 2);

            backButton.Location = new Point(padX, (header.Height - backButton.Height) / 2);

            // Layout Settings controls inside settingsPanel
            int cPad = ScalePx(15);
            int cardW = innerWidth - padX * 2;
            int segH = ScalePx(32);
            materialSegment.SetBounds(padX + cPad, ScalePx(2) + ScalePx(44), Math.Max(ScalePx(180), cardW - cPad * 2), segH);

            int card2Top = ScalePx(2) + settingsCard1Height + gap;
            Size swSz = autoSwitch.MeasureIdealSize(controlFont);
            int swX = innerWidth - padX - cPad - swSz.Width;
            autoSwitch.SetBounds(swX, card2Top + (settingsRowHeight - swSz.Height) / 2, swSz.Width, swSz.Height);
            lowRiskSwitch.SetBounds(swX, card2Top + settingsRowHeight + (settingsRowHeight - swSz.Height) / 2, swSz.Width, swSz.Height);
            startupSwitch.SetBounds(swX, card2Top + settingsRowHeight * 2 + (settingsRowHeight - swSz.Height) / 2, swSz.Width, swSz.Height);

            // Layout Main footer dock
            int btnGap = ScalePx(7);
            int avail = Math.Max(ScalePx(200), innerWidth - padX * 2 - btnGap * (footerButtons.Length - 1));
            int[] ideal = new int[footerButtons.Length];
            int totalIdeal = 0;
            for (int i = 0; i < footerButtons.Length; i++)
            {
                ideal[i] = footerButtons[i].MeasureIdealWidth(buttonFont);
                totalIdeal += ideal[i];
            }
            int btnH = ScalePx(34);
            int btnY = (footer.Height - btnH) / 2 + ScalePx(1);
            int x = padX;
            int remaining = avail;
            for (int i = 0; i < footerButtons.Length; i++)
            {
                int w = i == footerButtons.Length - 1
                    ? remaining
                    : Math.Max(ScalePx(48), (int)Math.Round(avail * (double)ideal[i] / Math.Max(1, totalIdeal)));
                footerButtons[i].SetBounds(x, btnY, w, btnH);
                x += w + btnGap;
                remaining -= w;
            }
            settingsDoneButton.Location = new Point(innerWidth - padX - settingsDoneButton.Width, (footer.Height - settingsDoneButton.Height) / 2 + ScalePx(1));
        }

        private void UpdateWindowBoundsForCurrentView()
        {
            int count = lastSnapshot != null ? lastSnapshot.Accounts.Count : 0;
            int width = Math.Min(ComputeMinPopupWidth(), work.Width - padX * 2);
            int height = inSettings ? ComputeSettingsViewHeight() : ComputeMainViewHeight(count);

            ClientSize = new Size(width, height);
            LayoutHeaderFooterAndSettings(width - 2);

            int x = Math.Max(work.Left + padX, Math.Min(anchor.X - width / 2, work.Right - width - padX));
            fromBottomAnchor = anchor.Y >= work.Top + work.Height / 2;
            if (anchorEdgeY == 0)
                anchorEdgeY = fromBottomAnchor ? Math.Min(work.Bottom - padX, anchor.Y - gap) : Math.Max(work.Top + padX, anchor.Y + gap);
            int y = fromBottomAnchor ? anchorEdgeY - height : anchorEdgeY;
            targetTopY = Math.Max(work.Top + padX, Math.Min(y, work.Bottom - height - padX));
            slideFromDelta = fromBottomAnchor ? ScalePx(11) : -ScalePx(11);
            Location = new Point(x, targetTopY);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WmDpiChanged && lastSnapshot != null && !IsDisposed)
            {
                work = Screen.FromHandle(Handle).WorkingArea;
                anchor = new Point(Location.X + Width / 2, Location.Y + Height / 2);
                anchorEdgeY = 0;
                ApplyMetricsForDpi();
                lastSignature = null;
                Render(lastSnapshot);
                RebuildBackdrop(false);
                Invalidate(true);
            }
        }

        private int ScalePx(int value)
        {
            return (int)Math.Round(value * DeviceDpi / 96f);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            AppleTheme.ApplyAppleWindowChrome(Handle, palette);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!previewMode && AppleTheme.AnimationsEnabled)
            {
                enterSpring = new SpringValue(0f);
                enterSpring.Target = 1f;
                Opacity = 0.0;
                Location = new Point(Location.X, targetTopY + slideFromDelta);
                enterLastTickMs = Environment.TickCount;
                enterTimer.Start();
            }
            else
            {
                Opacity = 1.0;
            }
        }

        private void OnEnterAnimTick(object sender, EventArgs e)
        {
            long now = Environment.TickCount;
            float dt = Math.Max(0.004f, Math.Min(0.04f, (now - enterLastTickMs) / 1000f));
            enterLastTickMs = now;
            bool active = enterSpring.Step(dt, 0.27f, 0.84f);
            float p = Math.Max(0f, Math.Min(1f, enterSpring.Value));
            Opacity = Math.Min(1f, p * 1.15f);
            Location = new Point(Location.X, targetTopY + (int)Math.Round(slideFromDelta * (1f - enterSpring.Value)));
            if (!active)
            {
                Opacity = 1.0;
                Location = new Point(Location.X, targetTopY);
                enterTimer.Stop();
            }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (!previewMode && !showingDialog && !cardMenu.Visible)
                Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != Keys.Escape)
                return base.ProcessCmdKey(ref msg, keyData);
            if (inSettings)
            {
                SetSettingsOpen(false, true);
                return true;
            }
            Close();
            return true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (backdropImage != null)
                e.Graphics.DrawImageUnscaled(backdropImage, 0, 0);
            else
                e.Graphics.Clear(palette.WindowBg);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            using (var outline = new Pen(palette.WindowBorder, 1f))
                g.DrawRectangle(outline, 0, 0, Width - 1, Height - 1);
            if (material == BackdropMaterial.Liquid)
            {
                Color rimLight = palette.IsDark ? Color.FromArgb(64, 255, 255, 255) : Color.FromArgb(200, 255, 255, 255);
                using (var innerRim = new Pen(rimLight, 1f))
                {
                    g.DrawLine(innerRim, 1, 1, Width - 2, 1);
                    g.DrawLine(innerRim, 1, 1, 1, Height - 2);
                }
            }
        }

        internal void SetRefreshing(bool busy)
        {
            isRefreshing = busy;
            if (refreshButton != null && !refreshButton.IsDisposed)
                refreshButton.SetSpinning(busy);
            if (header != null && !header.IsDisposed)
                header.Invalidate();
        }

        internal void Render(UsageSnapshot snapshot)
        {
            lastSnapshot = snapshot;
            string sig = snapshot.ContentSignature();
            if (lastSignature != null && sig == lastSignature)
                return;
            lastSignature = sig;

            bool activeUnsaved = snapshot.ActiveKey == AppConstants.UnsavedAccountKey;
            saveButton.Tone = activeUnsaved ? AppleButtonTone.Accent : AppleButtonTone.Neutral;

            int scrolled = -list.AutoScrollPosition.Y;
            int count = snapshot.Accounts.Count;
            int width = Math.Min(ComputeMinPopupWidth(), work.Width - padX * 2);
            int mainHeight = ComputeMainViewHeight(count);
            int fixedHeight = header.Height + footer.Height + 2;
            int listHeight = Math.Max(1, count) * (cardHeight + gap) + ScalePx(2);
            int cardWidth = width - padX * 2 - 2;
            if (mainHeight < fixedHeight + listHeight)
                cardWidth -= SystemInformation.VerticalScrollBarWidth;

            list.SuspendLayout();
            tips.RemoveAll();
            tips.SetToolTip(settingsButton, "设置（背板材质、自动刷新、低风险、开机自启）");
            tips.SetToolTip(materialSegment, "切换背板材质：液态玻璃 / 毛玻璃 / 不透明");
            tips.SetToolTip(themeButton, theme == ThemeAppearance.Dark ? "切换到亮色模式" : "切换到暗色模式");
            tips.SetToolTip(refreshButton, "立即全量刷新全部账号额度");
            while (list.Controls.Count > 0)
                list.Controls[0].Dispose();
            foreach (var account in snapshot.Accounts)
            {
                var panel = new AccountCardPanel(account, previewMode)
                {
                    Width = cardWidth, Height = cardHeight,
                    Margin = new Padding(0, 0, 0, gap)
                };
                tips.SetToolTip(panel, panel.FullTooltip());
                if (!string.IsNullOrEmpty(account.Key) && account.Key != AppConstants.UnsavedAccountKey)
                {
                    panel.MouseClick += delegate(object sender, MouseEventArgs e)
                    {
                        if (this.app == null)
                            return;
                        if (e.Button == MouseButtons.Left && !account.IsActive)
                            this.app.SwitchAccount(account.Key);
                        else if (e.Button == MouseButtons.Right)
                        {
                            contextKey = account.Key;
                            cardMenu.Show(panel, e.Location);
                        }
                    };
                }
                list.Controls.Add(panel);
            }
            if (count == 0)
            {
                var empty = new BackdropPanel { Size = new Size(cardWidth, cardHeight) };
                empty.Paint += delegate(object s, PaintEventArgs pe)
                {
                    var pal = CurrentPalette;
                    pe.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var p = AppleTheme.RoundedRect(new RectangleF(0.5f, 0.5f, empty.Width - 1.5f, empty.Height - 1.5f), ScalePx(12)))
                    using (var fill = new SolidBrush(pal.CardBg))
                    using (var pen = new Pen(pal.CardBorder, 1f))
                    {
                        pe.Graphics.FillPath(fill, p);
                        pe.Graphics.DrawPath(pen, p);
                    }
                    TextRenderer.DrawText(pe.Graphics, "登录 Antigravity 后，点击「保存当前」即可开始监控与切号",
                        controlFont, empty.ClientRectangle, pal.LabelTertiary,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                };
                list.Controls.Add(empty);
            }

            int prevW = ClientSize.Width;
            int prevH = ClientSize.Height;
            UpdateWindowBoundsForCurrentView();
            if ((prevW != ClientSize.Width || prevH != ClientSize.Height) && backdropImage != null)
            {
                CaptureUnderlyingScreenBuffer(false);
                RebuildBackdrop(false);
            }
            list.ResumeLayout(true);
            list.AutoScrollPosition = new Point(0, scrolled);
            Invalidate(true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                enterTimer.Dispose();
                transitionTimer.Dispose();
                tips.Dispose();
                cardMenu.Dispose();
                if (backdropImage != null)
                    backdropImage.Dispose();
                if (transitionFromBackdrop != null)
                    transitionFromBackdrop.Dispose();
                if (transitionTargetBackdrop != null)
                    transitionTargetBackdrop.Dispose();
                if (screenBuffer != null)
                    screenBuffer.Dispose();
            }
            base.Dispose(disposing);
            if (disposing)
            {
                titleFont.Dispose();
                subtitleFont.Dispose();
                segmentFont.Dispose();
                sectionFont.Dispose();
                rowTitleFont.Dispose();
                rowDescFont.Dispose();
                controlFont.Dispose();
                buttonFont.Dispose();
                statusFont.Dispose();
            }
        }
    }

    internal sealed class AccountCardPanel : Control
    {
        private readonly QuotaAccountView account;
        private readonly Font emailFont = AppleTheme.CreateTextFont(10f, FontStyle.Bold);
        private readonly Font familyFont = AppleTheme.CreateTextFont(9.2f, FontStyle.Bold);
        private readonly Font pctFont = AppleTheme.CreateTextFont(8.0f, FontStyle.Bold);
        private readonly Font labelFont = AppleTheme.CreateTextFont(8.5f, FontStyle.Bold);
        private readonly Font captionFont = AppleTheme.CreateTextFont(8.0f, FontStyle.Regular);
        private readonly Font badgeFont = AppleTheme.CreateTextFont(7.6f, FontStyle.Bold);
        private bool hovered;
        private bool pressed;
        private SpringValue hoverSpring;
        private SpringValue scaleSpring;
        private SpringValue pressFlashSpring;
        private readonly SpringValue[] ringSprings = new SpringValue[4];
        private float elapsedSinceOpen;
        private PointF pointerPt;
        private PointF ripplePt;
        private float rippleProgress = 1f;
        private readonly System.Windows.Forms.Timer animTimer = new System.Windows.Forms.Timer();
        private long lastTickMs;

        public AccountCardPanel(QuotaAccountView account)
            : this(account, false)
        {
        }

        internal AccountCardPanel(QuotaAccountView account, bool instant)
        {
            this.account = account;
            hoverSpring = new SpringValue(0f);
            scaleSpring = new SpringValue(1f);
            pressFlashSpring = new SpringValue(0f);
            bool settled = instant || !AppleTheme.AnimationsEnabled;
            for (int i = 0; i < 4; i++)
            {
                ringSprings[i] = new SpringValue(settled ? 1f : 0f);
                ringSprings[i].Target = 1f;
            }
            elapsedSinceOpen = settled ? 1f : 0f;
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = account.IsActive ? Cursors.Default : Cursors.Hand;
            AccessibleName = account.Email;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            animTimer.Interval = 16;
            animTimer.Tick += OnAnimTick;
            if (!settled)
                StartAnim();
        }

        private int Px(int value)
        {
            return (int)Math.Round(value * DeviceDpi / 96f);
        }

        private void StartAnim()
        {
            lastTickMs = Environment.TickCount;
            if (!animTimer.Enabled)
                animTimer.Start();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            long now = Environment.TickCount;
            float dt = Math.Max(0.004f, Math.Min(0.04f, (now - lastTickMs) / 1000f));
            lastTickMs = now;
            elapsedSinceOpen += dt;
            bool active = hoverSpring.Step(dt, 0.16f, 1.0f);
            active |= scaleSpring.Step(dt, 0.25f, 0.68f);
            active |= pressFlashSpring.Step(dt, 0.20f, 1.0f);
            for (int i = 0; i < 4; i++)
            {
                float delay = i * 0.045f; // staggered Apple Watch-style Activity ring cascade!
                if (elapsedSinceOpen >= delay)
                    active |= ringSprings[i].Step(dt, 0.44f, 0.84f);
                else
                    active = true;
            }
            if (rippleProgress < 1f)
            {
                rippleProgress = Math.Min(1f, rippleProgress + dt / 0.44f);
                if (rippleProgress < 1f)
                    active = true;
            }
            Invalidate();
            if (!active)
                animTimer.Stop();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            hoverSpring.Target = 1f;
            StartAnim();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            pointerPt = e.Location;
            if (hoverSpring.Target < 1f)
                hoverSpring.Target = 1f;
            StartAnim();
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            pressed = false;
            hoverSpring.Target = 0f;
            scaleSpring.Target = 1f;
            pressFlashSpring.Target = 0f;
            StartAnim();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!account.IsActive && e.Button == MouseButtons.Left)
            {
                pressed = true;
                pointerPt = e.Location;
                ripplePt = e.Location;
                scaleSpring.Target = 0.982f;
                pressFlashSpring.Target = 1f;
                StartAnim();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (pressed)
            {
                pressed = false;
                scaleSpring.Target = 1f;
                scaleSpring.Velocity = 0.9f;
                pressFlashSpring.Target = 0f;
                if (ClientRectangle.Contains(e.Location))
                {
                    ripplePt = e.Location;
                    rippleProgress = 0.01f;
                }
                StartAnim();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            AppleTheme.PaintHostBackdrop(this, e.Graphics);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width <= Px(24) || Height <= Px(24))
                return;
            var g = e.Graphics;
            var pal = AppleTheme.ResolvePalette(this);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float scale = Math.Max(0.95f, Math.Min(1.03f, scaleSpring.Value));
            float insetX = Math.Max(0.5f, Width * (1f - scale) * 0.5f + 0.5f);
            float insetY = Math.Max(0.5f, Height * (1f - scale) * 0.5f + 0.5f);
            var bounds = new RectangleF(insetX, insetY, Math.Max(10f, Width - insetX * 2f - 1f), Math.Max(10f, Height - insetY * 2f - 1f));
            float radius = Px(14);
            float h = hoverSpring.Value;
            float pFlash = pressFlashSpring.Value;

            Color surfaceColor = account.IsActive
                ? pal.CardBgActive
                : AppleTheme.Blend(AppleTheme.Blend(pal.CardBg, pal.CardBgHover, h), pal.CardBgPressed, pFlash);
            Color borderTop = account.IsActive
                ? pal.CardBorderActive
                : AppleTheme.Blend(pal.CardBorderTop, pal.PillBorderHover, h);
            Color borderBottom = account.IsActive
                ? pal.CardBorderActiveBottom
                : AppleTheme.Blend(pal.CardBorder, pal.PillBorder, h);

            using (var outline = AppleTheme.RoundedRect(bounds, radius))
            using (var surface = new SolidBrush(surfaceColor))
            {
                // Subtle optical glass swell inside the card in Liquid Glass mode
                AppleTheme.PaintLiquidLensRefraction(this, g, outline, bounds, 1.03f);
                g.FillPath(surface, outline);
                if (pal.CardInnerSheen.A > 0)
                {
                    GraphicsState clipState = g.Save();
                    try
                    {
                        g.SetClip(outline);
                        var sheenRect = new RectangleF(bounds.X, bounds.Y, bounds.Width, Math.Max(20f, bounds.Height * 0.36f));
                        using (var sheen = new LinearGradientBrush(sheenRect, pal.CardInnerSheen, Color.FromArgb(0, pal.CardInnerSheen), 90f))
                            g.FillRectangle(sheen, sheenRect);
                    }
                    finally { g.Restore(clipState); }
                }

                // Pointer-tracking caustic glass light & click ripple across the card!
                AppleTheme.DrawInteractiveGlassEffects(g, outline, bounds, pal, pointerPt, h * (account.IsActive ? 0.45f : 0.85f), ripplePt, rippleProgress, pFlash);

                if (pal.Material == BackdropMaterial.Liquid)
                {
                    Color cA = account.IsActive ? pal.CardBorderActive : pal.SpecularCornerLight;
                    Color cB = account.IsActive ? pal.CardBorderActiveBottom : pal.SpecularBounceLight;
                    AppleBackdropRenderer.DrawCornerFresnelRim(g, bounds, radius, cA, cB, 1.3f);
                }
                else
                {
                    using (var borderBrush = new LinearGradientBrush(bounds, borderTop, borderBottom, 90f))
                    using (var borderPen = new Pen(borderBrush, 1f))
                        g.DrawPath(borderPen, outline);
                }
            }

            // Card Header
            int pad = Px(15);
            int headerH = Px(44);
            int emailStart = pad;
            if (account.IsActive)
            {
                int glowSize = Px(16);
                int dotSize = Px(8);
                float glowX = pad - Px(2);
                float glowY = (headerH - glowSize) / 2f;
                using (var glow = new SolidBrush(pal.ActiveDotGlow))
                    g.FillEllipse(glow, glowX, glowY, glowSize, glowSize);
                using (var dot = new SolidBrush(pal.SystemGreen))
                    g.FillEllipse(dot, glowX + (glowSize - dotSize) / 2f, glowY + (glowSize - dotSize) / 2f, dotSize, dotSize);
                emailStart = pad + Px(18);
            }

            string badgeText = account.IsActive
                ? "当前使用"
                : (hovered && !string.IsNullOrEmpty(account.Key) && account.Key != AppConstants.UnsavedAccountKey ? "点击切换" : (account.IsSnapshot ? "快照" : ""));
            int badgeRightPad = pad;
            int badgeReserved = pad;
            if (!string.IsNullOrEmpty(badgeText))
            {
                Size bSize = TextRenderer.MeasureText(badgeText, badgeFont, new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                int pillW = bSize.Width + Px(18);
                int pillH = Px(23);
                var pillRect = new RectangleF(Width - badgeRightPad - pillW, (headerH - pillH) / 2f, pillW, pillH);
                Color badgeBg = account.IsActive ? pal.BadgeActiveBg : (hovered ? pal.BadgeSwitchBg : pal.BadgeNeutralBg);
                Color badgeFg = account.IsActive ? pal.SystemGreen : (hovered ? pal.AccentPillText : pal.LabelTertiary);
                using (var bPath = AppleTheme.RoundedRect(pillRect, pillH / 2f))
                using (var bFill = new SolidBrush(badgeBg))
                {
                    g.FillPath(bFill, bPath);
                    if (account.IsActive)
                    {
                        using (var bPen = new Pen(pal.BadgeActiveBorder, 1f))
                            g.DrawPath(bPen, bPath);
                    }
                }
                TextRenderer.DrawText(g, badgeText, badgeFont, Rectangle.Round(pillRect), badgeFg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                badgeReserved = badgeRightPad + pillW + Px(10);
            }

            TextRenderer.DrawText(g, account.Email, emailFont,
                new Rectangle(emailStart, 0, Math.Max(0, Width - emailStart - badgeReserved), headerH),
                pal.LabelPrimary, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

            // Subtle inset hairline divider
            using (var sep = new Pen(pal.Hairline, 1f))
                g.DrawLine(sep, pad, headerH, Width - pad, headerH);

            // Quota rows (Gemini & Claude)
            int firstCol = Px(94);
            int secondCol = firstCol + (Width - firstCol - pad) / 2;
            int row1Y = headerH + Px(13);
            int row2Y = headerH + Px(71);
            int rowH = Px(46);

            DrawFamilyLabel(g, pal, "Gemini", pal.SystemCyan, pad, row1Y, firstCol - pad - Px(6), rowH);
            DrawFamilyLabel(g, pal, "Claude", pal.SystemAmberSoft, pad, row2Y, firstCol - pad - Px(6), rowH);

            DrawMetric(g, pal, account.Gemini5h, "5 小时", firstCol, row1Y, secondCol - firstCol - Px(8), ringSprings[0].Value);
            DrawMetric(g, pal, account.GeminiWeekly, "周限额", secondCol, row1Y, Width - secondCol - pad, ringSprings[1].Value);
            DrawMetric(g, pal, account.Claude5h, "5 小时", firstCol, row2Y, secondCol - firstCol - Px(8), ringSprings[2].Value);
            DrawMetric(g, pal, account.ClaudeWeekly, "周限额", secondCol, row2Y, Width - secondCol - pad, ringSprings[3].Value);
        }

        private void DrawFamilyLabel(Graphics g, ApplePalette pal, string text, Color dotColor, int x, int y, int width, int height)
        {
            int dotSize = Px(6);
            float dotY = y + (height - dotSize) / 2f;
            using (var b = new SolidBrush(dotColor))
                g.FillEllipse(b, x, dotY, dotSize, dotSize);
            int textX = x + dotSize + Px(7);
            DrawText(g, text, familyFont, textX, y, Math.Max(0, width - dotSize - Px(7)), height, pal.LabelSecondary);
        }

        private static void DrawText(Graphics g, string text, Font font, int x, int y, int width, int height, Color color)
        {
            if (width > 0)
                TextRenderer.DrawText(g, text, font, new Rectangle(x, y, width, height), color,
                    TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        private void DrawMetric(Graphics g, ApplePalette pal, QuotaMetric metric, string label, int x, int y, int width, float springVal)
        {
            int diameter = Px(46);
            var circle = new RectangleF(x + 1.5f, y + 1.5f, diameter - 3f, diameter - 3f);
            string value = "—";
            string countdown = "—";
            double percent = 0;
            bool hasVal = false;
            if (metric != null && metric.RemainingPct.HasValue)
            {
                hasVal = true;
                percent = Math.Max(0, Math.Min(100, metric.RemainingPct.Value));
                value = percent.ToString("0", CultureInfo.InvariantCulture) + "%";
                if (!string.IsNullOrWhiteSpace(metric.ResetsIn) && metric.ResetsIn != "--")
                    countdown = metric.ResetsIn;
            }
            float stroke = Math.Max(2.8f, DeviceDpi / 96f * 3.4f);
            using (var trackPen = new Pen(pal.RingTrack, stroke))
            {
                g.DrawEllipse(trackPen, circle);
            }
            double animatedPct = Math.Max(0, Math.Min(100, percent * Math.Max(0f, springVal)));
            if (hasVal && animatedPct > 0.2)
            {
                using (var arcPen = new Pen(pal.QuotaColor(percent), stroke))
                {
                    arcPen.StartCap = LineCap.Round;
                    arcPen.EndCap = LineCap.Round;
                    float sweep = animatedPct >= 99.5 ? 360f : (float)(3.6 * animatedPct);
                    g.DrawArc(arcPen, circle, -90f, sweep);
                }
            }
            TextRenderer.DrawText(g, value, pctFont, new Rectangle(x, y, diameter, diameter),
                hasVal ? pal.LabelPrimary : pal.LabelQuaternary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

            int offset = diameter + Px(11);
            int textW = Math.Max(0, width - offset);
            DrawText(g, label, labelFont, x + offset, y + Px(5), textW, Px(18), pal.LabelSecondary);
            Color subColor = countdown == "已重置" ? pal.SystemGreen : (countdown == "—" ? pal.LabelQuaternary : pal.LabelTertiary);
            DrawText(g, countdown, captionFont, x + offset, y + Px(25), textW, Px(17), subColor);
        }

        internal string FullTooltip()
        {
            return account.Email + "\nGemini 5小时  " + ResetTime(account.Gemini5h) +
                "\nGemini 周限额  " + ResetTime(account.GeminiWeekly) +
                "\nClaude 5小时  " + ResetTime(account.Claude5h) + "\nClaude 周限额  " + ResetTime(account.ClaudeWeekly);
        }

        private static string ResetTime(QuotaMetric metric)
        {
            if (metric == null)
                return "—";
            if (string.IsNullOrEmpty(metric.ResetTime))
                return string.IsNullOrEmpty(metric.ResetIso) ? "—" : metric.ResetIso;
            return string.IsNullOrEmpty(metric.ResetIso) ? metric.ResetTime : metric.ResetTime + " (" + metric.ResetIso + ")";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animTimer.Dispose();
                emailFont.Dispose();
                familyFont.Dispose();
                pctFont.Dispose();
                labelFont.Dispose();
                captionFont.Dispose();
                badgeFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
