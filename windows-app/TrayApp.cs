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
                return PrintResult(SwitcherEngine.SaveCurrentAccount(args.Length > 1 ? args[1] : null, null));
            if (command.StartsWith("--switch=", StringComparison.Ordinal))
                return PrintResult(SwitcherEngine.SwitchToAccount(command.Substring("--switch=".Length)));
            if (command == "--switch" && args.Length == 2)
                return PrintResult(SwitcherEngine.SwitchToAccount(args[1]));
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
            settings = QuotaService.LoadSettings();
            bool stale;
            snapshot = QuotaService.LoadLocalSnapshot(out stale);

            menu.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors());
            menu.BackColor = QuotaPopupForm.Card;
            menu.ForeColor = Color.White;
            menu.Items.Add("打开额度面板", null, delegate { OpenPopup(); });
            menu.Items.Add("立即全量刷新", null, delegate { RefreshUsage(false, true, true); });
            menu.Items.Add("打开 Antigravity", null, delegate { OpenAntigravity(); });
            startup = new ToolStripMenuItem("开机自启");
            startup.Click += delegate { ToggleStartup(); };
            menu.Items.Add(startup);
            menu.Items.Add("退出", null, delegate { ExitThread(); });
            menu.Opening += delegate { startup.Checked = IsStartupEnabled(); };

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
            using (var fill = new Pen(AccountCardPanel.QuotaColor(percent), 2.5f))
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

        private bool IsStartupEnabled()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && key.GetValue(AppConstants.StartupRegistryValueName) != null;
        }

        private void ToggleStartup()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (IsStartupEnabled())
                        key.DeleteValue(AppConstants.StartupRegistryValueName, false);
                    else
                        key.SetValue(AppConstants.StartupRegistryValueName, QuotaService.QuoteArgument(Application.ExecutablePath));
                }
            }
            catch (Exception error) { ShowError(error.Message); }
            startup.Checked = IsStartupEnabled();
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

        internal void SetPreference(bool auto, bool activeOnly)
        {
            try
            {
                settings = QuotaService.UpdatePreferences(auto, activeOnly);
                ConfigureAutoRefresh();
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
                    ScheduleRefresh(6000);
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

        private string PromptEmailOnUi(string message)
        {
            try
            {
                return (string)dispatcher.Invoke((Func<string>)delegate { return PromptEmail(message); });
            }
            catch (ObjectDisposedException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        private static string PromptEmail(string message)
        {
            string value = Microsoft.VisualBasic.Interaction.InputBox(message, "保存 Antigravity 账号", "", -1, -1);
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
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

    internal sealed class DarkMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return QuotaPopupForm.Card; } }
        public override Color ImageMarginGradientBegin { get { return QuotaPopupForm.Card; } }
        public override Color ImageMarginGradientMiddle { get { return QuotaPopupForm.Card; } }
        public override Color ImageMarginGradientEnd { get { return QuotaPopupForm.Card; } }
        public override Color MenuItemSelected { get { return QuotaPopupForm.Border; } }
        public override Color MenuItemBorder { get { return QuotaPopupForm.Border; } }
        public override Color MenuBorder { get { return QuotaPopupForm.Border; } }
    }

    internal sealed class QuotaPopupForm : Form
    {
        internal static readonly Color Background = Color.FromArgb(0x14, 0x18, 0x21);
        internal static readonly Color Card = Color.FromArgb(0x1B, 0x22, 0x32);
        internal static readonly Color Border = Color.FromArgb(0x2A, 0x35, 0x4D);
        internal static readonly Color Muted = Color.FromArgb(0xB0, 0xBE, 0xD0);
        private readonly TrayApplicationContext app;
        private readonly FlowLayoutPanel list = new FlowLayoutPanel();
        private readonly Point anchor;
        private readonly Rectangle work;
        private readonly CheckBox lowRisk;
        private readonly Button refreshButton;
        private readonly ToolTip tips = new ToolTip();
        private readonly ContextMenuStrip cardMenu = new ContextMenuStrip();
        private readonly Font titleFont = new Font("Segoe UI", 12f, FontStyle.Bold);
        private readonly Font controlFont = new Font("Segoe UI", 9f);
        private readonly int cardHeight;
        private readonly int gap;
        private readonly Panel header = new Panel();
        private readonly Panel footer = new Panel();
        private string contextKey;
        private string lastSignature;
        private bool showingDialog;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        public QuotaPopupForm(TrayApplicationContext app, UsageSnapshot snapshot, AppSettings settings, Point anchor)
        {
            this.app = app;
            this.anchor = anchor;
            work = Screen.FromPoint(anchor).WorkingArea;
            StartPosition = FormStartPosition.Manual;
            Location = anchor;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            KeyPreview = true;
            BackColor = Background;
            ForeColor = Color.White;
            Font = controlFont;
            Padding = new Padding(1);
            IntPtr window = Handle;
            gap = ScalePx(12);
            cardHeight = ScalePx(163);

            header.Height = ScalePx(52);
            header.Dock = DockStyle.Top;
            var title = new Label { Text = "Antigravity 账号额度", Font = titleFont, AutoSize = true };
            title.Location = new Point(gap, ScalePx(16));
            header.Controls.Add(title);
            var auto = MakeCheck("自动刷新", QuotaService.AutoRefreshEnabled(settings));
            lowRisk = MakeCheck("低风险", QuotaService.LowRiskEnabled(settings));
            refreshButton = MakeButton("🔄 刷新", delegate { app.RefreshUsage(false, true, true); });
            var headerActions = new FlowLayoutPanel
            {
                Dock = DockStyle.Right, WrapContents = false, AutoSize = true, FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(0, ScalePx(9), gap, 0)
            };
            headerActions.Controls.Add(auto);
            headerActions.Controls.Add(lowRisk);
            headerActions.Controls.Add(refreshButton);
            header.Controls.Add(headerActions);
            auto.CheckedChanged += delegate { app.SetPreference(auto.Checked, lowRisk.Checked); };
            lowRisk.CheckedChanged += delegate { app.SetPreference(auto.Checked, lowRisk.Checked); };

            footer.Height = ScalePx(52);
            footer.Dock = DockStyle.Bottom;
            var footerActions = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1, Padding = new Padding(gap, 0, gap, gap)
            };
            for (int column = 0; column < 5; column++)
                footerActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
            footerActions.Controls.Add(MakeButton("➕ 添加账号", delegate
            {
                showingDialog = true;
                try { app.AddAccount(this); }
                finally { showingDialog = false; }
            }), 0, 0);
            footerActions.Controls.Add(MakeButton("💾 保存当前", app.SaveAccount), 1, 0);
            footerActions.Controls.Add(MakeButton("📊 详情", app.OpenDashboard), 2, 0);
            footerActions.Controls.Add(MakeButton("🚀 打开", app.OpenAntigravity), 3, 0);
            footerActions.Controls.Add(MakeButton("退出", delegate { app.ExitThread(); }), 4, 0);
            foreach (Control button in footerActions.Controls)
                button.Dock = DockStyle.Fill;
            footer.Controls.Add(footerActions);

            list.Dock = DockStyle.Fill;
            list.AutoScroll = true;
            list.FlowDirection = FlowDirection.TopDown;
            list.WrapContents = false;
            list.Padding = new Padding(gap, 0, gap, 0);
            Controls.Add(list);
            Controls.Add(footer);
            Controls.Add(header);
            cardMenu.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors());
            cardMenu.ForeColor = Color.White;
            cardMenu.BackColor = Card;
            cardMenu.Items.Add("移除此账号", null, delegate
            {
                if (!string.IsNullOrEmpty(contextKey))
                    app.DeleteAccount(contextKey);
            });
            Render(snapshot);
        }

        private int ScalePx(int value)
        {
            return (int)Math.Round(value * DeviceDpi / 96f);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int rounded = 2;
            try { DwmSetWindowAttribute(Handle, 33, ref rounded, sizeof(int)); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (!showingDialog && !cardMenu.Visible)
                Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != Keys.Escape)
                return base.ProcessCmdKey(ref msg, keyData);
            Close();
            return true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var outline = new Pen(Border))
                e.Graphics.DrawRectangle(outline, 0, 0, Width - 1, Height - 1);
        }

        private Button MakeButton(string text, Action action)
        {
            var button = new Button
            {
                Text = text, Width = ScalePx(78), Height = ScalePx(32),
                FlatStyle = FlatStyle.Flat, BackColor = Card, ForeColor = Color.White,
                Margin = new Padding(ScalePx(3)), UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderColor = Border;
            button.FlatAppearance.MouseOverBackColor = Border;
            button.Click += delegate { action(); };
            return button;
        }

        private CheckBox MakeCheck(string text, bool check)
        {
            return new CheckBox
            {
                Text = text, Checked = check, ForeColor = Muted, AutoSize = true,
                Margin = new Padding(ScalePx(5), ScalePx(11), ScalePx(4), 0)
            };
        }

        internal void SetRefreshing(bool busy)
        {
            if (refreshButton == null || refreshButton.IsDisposed)
                return;
            refreshButton.Text = busy ? "刷新中..." : "🔄 刷新";
            refreshButton.Enabled = !busy;
        }

        internal void Render(UsageSnapshot snapshot)
        {
            string sig = snapshot.ContentSignature();
            if (lastSignature != null && sig == lastSignature)
                return;
            lastSignature = sig;
            int scrolled = -list.AutoScrollPosition.Y;
            int count = 0;
            foreach (var account in snapshot.Accounts)
                count++;
            int width = Math.Min(ScalePx(540), work.Width - gap * 2);
            int fixedHeight = header.Height + footer.Height + 2;
            int listHeight = Math.Max(1, count) * (cardHeight + gap);
            int height = Math.Min(fixedHeight + listHeight, work.Height - gap * 2);
            int cardWidth = width - gap * 2 - 2;
            if (height < fixedHeight + listHeight)
                cardWidth -= SystemInformation.VerticalScrollBarWidth;

            list.SuspendLayout();
            tips.RemoveAll();
            while (list.Controls.Count > 0)
                list.Controls[0].Dispose();
            foreach (var account in snapshot.Accounts)
            {
                var panel = new AccountCardPanel(account)
                {
                    Width = cardWidth, Height = cardHeight,
                    Margin = new Padding(0, 0, 0, gap)
                };
                tips.SetToolTip(panel, panel.FullTooltip());
                if (!string.IsNullOrEmpty(account.Key) && account.Key != AppConstants.UnsavedAccountKey)
                {
                    panel.MouseClick += delegate(object sender, MouseEventArgs e)
                    {
                        if (e.Button == MouseButtons.Left && !account.IsActive)
                            app.SwitchAccount(account.Key);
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
                list.Controls.Add(new Label
                {
                    Size = new Size(cardWidth, cardHeight), TextAlign = ContentAlignment.MiddleCenter,
                    Text = "登录 Antigravity 后，点击「保存当前」保存账号。", ForeColor = Muted, BackColor = Card
                });
            ClientSize = new Size(width, height);
            int x = Math.Max(work.Left + gap, Math.Min(anchor.X - width / 2, work.Right - width - gap));
            int y = anchor.Y >= work.Top + work.Height / 2 ? anchor.Y - height - gap : anchor.Y + gap;
            Location = new Point(x, Math.Max(work.Top + gap, Math.Min(y, work.Bottom - height - gap)));
            list.ResumeLayout(true);
            list.AutoScrollPosition = new Point(0, scrolled);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tips.Dispose();
                cardMenu.Dispose();
            }
            base.Dispose(disposing);
            if (disposing)
            {
                titleFont.Dispose();
                controlFont.Dispose();
            }
        }
    }

    internal sealed class AccountCardPanel : Control
    {
        private static readonly Color Green = Color.FromArgb(0x22, 0xC5, 0x5E);
        private static readonly Color Amber = Color.FromArgb(0xF5, 0x9E, 0x0B);
        private static readonly Color Red = Color.FromArgb(0xEF, 0x44, 0x44);
        private readonly QuotaAccountView account;
        private readonly Font emailFont = new Font("Segoe UI", 10f, FontStyle.Bold);
        private readonly Font valueFont = new Font("Segoe UI", 8f, FontStyle.Bold);
        private readonly Font captionFont = new Font("Segoe UI", 8f);
        private bool hovered;

        public AccountCardPanel(QuotaAccountView account)
        {
            this.account = account;
            DoubleBuffered = true;
            ResizeRedraw = true;
            Cursor = account.IsActive ? Cursors.Default : Cursors.Hand;
            AccessibleName = account.Email;
        }

        internal static Color QuotaColor(double percent)
        {
            return percent > 50 ? Green : percent >= 20 ? Amber : Red;
        }

        private int Px(int value)
        {
            return (int)Math.Round(value * DeviceDpi / 96f);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            Invalidate();
        }

        private static GraphicsPath RoundedCard(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            int diameter = radius * 2;
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width <= Px(20) || Height <= Px(20))
                return;
            var g = e.Graphics;
            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(QuotaPopupForm.Background);
            using (var outline = RoundedCard(bounds, Px(10)))
            using (var surface = new SolidBrush(hovered && !account.IsActive ? Color.FromArgb(0x22, 0x2C, 0x41) : QuotaPopupForm.Card))
            using (var border = new Pen(account.IsActive ? Color.FromArgb(0x2B, 0x60, 0x4A) : QuotaPopupForm.Border))
            using (var dot = new SolidBrush(Green))
            {
                g.FillPath(surface, outline);
                g.DrawPath(border, outline);
                if (account.IsActive)
                    g.FillEllipse(dot, Px(14), Px(16), Px(8), Px(8));
            }
            string badge = account.IsActive ? "当前使用" : account.IsSnapshot ? "快照" : "";
            int start = Px(account.IsActive ? 28 : 14);
            TextRenderer.DrawText(g, account.Email, emailFont, new Rectangle(start, Px(9), Width - start - Px(90), Px(22)),
                Color.White, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, badge, captionFont, new Rectangle(Width - Px(86), Px(9), Px(72), Px(22)),
                account.IsActive ? Green : QuotaPopupForm.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

            int first = Px(76);
            int second = first + (Width - first - Px(12)) / 2;
            DrawText(g, "Gemini", valueFont, Px(14), Px(54), Px(60), Px(32), Color.White);
            DrawText(g, "Claude", valueFont, Px(14), Px(109), Px(60), Px(32), Color.White);
            DrawMetric(g, account.Gemini5h, "5h", first, Px(48), second - first);
            DrawMetric(g, account.GeminiWeekly, "周", second, Px(48), Width - second - Px(10));
            DrawMetric(g, account.Claude5h, "5h", first, Px(103), second - first);
            DrawMetric(g, account.ClaudeWeekly, "周", second, Px(103), Width - second - Px(10));
        }

        private static void DrawText(Graphics g, string text, Font font, int x, int y, int width, int height, Color color)
        {
            if (width > 0)
                TextRenderer.DrawText(g, text, font, new Rectangle(x, y, width, height), color,
                    TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
        }

        private void DrawMetric(Graphics g, QuotaMetric metric, string label, int x, int y, int width)
        {
            int diameter = Px(41);
            var circle = new Rectangle(x, y, diameter, diameter);
            string value = "—";
            string countdown = "—";
            double percent = 0;
            if (metric != null && metric.RemainingPct.HasValue)
            {
                percent = Math.Max(0, Math.Min(100, metric.RemainingPct.Value));
                value = percent.ToString("0", CultureInfo.InvariantCulture) + "%";
                if (!string.IsNullOrWhiteSpace(metric.ResetsIn))
                    countdown = metric.ResetsIn;
            }
            using (var background = new Pen(QuotaPopupForm.Border, Px(3)))
            using (var progress = new Pen(QuotaColor(percent), Px(3)))
            {
                g.DrawEllipse(background, circle);
                if (percent > 0)
                    g.DrawArc(progress, circle, -90, (float)(3.6 * percent));
            }
            TextRenderer.DrawText(g, value, valueFont, circle, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            int offset = diameter + Px(9);
            DrawText(g, label, valueFont, x + offset, y + Px(2), width - offset, Px(18), Color.White);
            DrawText(g, countdown, captionFont, x + offset, y + Px(21), width - offset, Px(17), QuotaPopupForm.Muted);
        }

        internal string FullTooltip()
        {
            return account.Email + "\nGemini 5h  " + ResetTime(account.Gemini5h) +
                "\nGemini 周  " + ResetTime(account.GeminiWeekly) +
                "\nClaude 5h  " + ResetTime(account.Claude5h) + "\nClaude 周  " + ResetTime(account.ClaudeWeekly);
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
                emailFont.Dispose();
                valueFont.Dispose();
                captionFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
