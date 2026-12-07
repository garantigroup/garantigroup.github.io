using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Garanti.Admin;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\Garanti.Admin.Desktop", out bool first);
        if (!first) { MessageBox.Show("Garanti Admin უკვე გაშვებულია."); return; }
        ApplicationConfiguration.Initialize();
        Application.Run(new AdminWindow(args.Contains("--background")));
    }
}

sealed class Profile
{
    public string Token { get; set; } = "";
    public string Salt { get; set; } = "";
    public string Hash { get; set; } = "";
    public int Failed { get; set; }
    public DateTime BlockedUntil { get; set; }
    public int PendingOrderAlerts { get; set; }
    public bool OrdersInitialized { get; set; }
    public bool PhonesInitialized { get; set; }
    public HashSet<string> Orders { get; set; } = new();
    public HashSet<string> Phones { get; set; } = new();
}

sealed class AdminWindow : Form
{
    const string AdminUrl = "https://garantigroup.github.io/admin.html";
    const string Api = "https://garanti-api.sulikoananidze999.workers.dev/api/";
    static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Garanti", "AdminDesktop");
    static readonly string ProfilePath = Path.Combine(Root, "profile.dpapi");
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Garanti.Admin.Desktop.Profile.v1");
    readonly WebView2 web = new() { Dock = DockStyle.Fill, Visible = false };
    readonly LockBackdrop shield = new() { Dock = DockStyle.Fill };
    readonly Label heading = new() { TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.FromArgb(76, 226, 207), Font = new Font("Segoe UI", 28, FontStyle.Bold), BackColor = Color.Transparent };
    readonly Label note = new() { TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.FromArgb(219, 235, 235), Font = new Font("Segoe UI", 13), BackColor = Color.Transparent };
    readonly PatternPad pad = new();
    readonly Button reset = new GlassButton("ანგარიშის თავიდან დაკავშირება", true);
    readonly Button quit = new GlassButton("აპის დახურვა", false);
    readonly NotifyIcon tray = new() { Icon = SystemIcons.Application, Text = "Garanti Admin", Visible = true };
    readonly System.Windows.Forms.Timer clock = new() { Interval = 1000 };
    readonly System.Windows.Forms.Timer poll = new() { Interval = 30000 };
    readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(15) };
    readonly Stopwatch unlockedFor = new();
    Profile? profile;
    string? pendingPattern;
    string? pendingToken;
    string? activeToken;
    string? restoreScript;
    bool locked = true, polling, enrolling, opening, closed;
    int epoch;
    bool exitRequested, initialized, alertShowing;
    bool orderPagePending, openingOrders, savingPhoto;
    DateTime nextAlert = DateTime.MinValue;
    bool autoOpenOrders;
    readonly ToolStripMenuItem notifyOnly = new("მხოლოდ შეტყობინება");
    readonly ToolStripMenuItem notifyAndOpen = new("აპის ავტომატურად გახსნა + ხმა");
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public AdminWindow(bool startHidden)
    {
        Text = "Garanti Admin";
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(640, 480);
        Directory.CreateDirectory(Root);
        var stack = new GlassCard();
        stack.Controls.Add(heading); stack.Controls.Add(note); stack.Controls.Add(pad); stack.Controls.Add(reset); stack.Controls.Add(quit);
        shield.Controls.Add(stack);
        void LayoutLock()
        {
            float scale = Math.Min(1.25f, Math.Min((shield.ClientSize.Width - 24) / 590f, (shield.ClientSize.Height - 20) / 690f));
            if (scale <= 0) return;
            int S(float n) => Math.Max(1, (int)Math.Round(n * scale));
            stack.Size = new Size(S(590), S(690));
            stack.Location = new Point((shield.ClientSize.Width - stack.Width) / 2, (shield.ClientSize.Height - stack.Height) / 2);
            heading.SetBounds(S(20), S(32), S(550), S(65));
            note.SetBounds(S(35), S(104), S(520), S(65));
            pad.SetBounds(S(125), S(177), S(340), S(340));
            reset.SetBounds(S(65), S(535), S(460), S(53));
            quit.SetBounds(S(65), S(602), S(460), S(53));
            heading.Font = new Font("Segoe UI", S(28), FontStyle.Bold, GraphicsUnit.Pixel);
            note.Font = new Font("Segoe UI", S(19), FontStyle.Regular, GraphicsUnit.Pixel);
            reset.Font = quit.Font = new Font("Segoe UI", S(19), FontStyle.Bold, GraphicsUnit.Pixel);
            stack.UpdateShape();
        }
        shield.Resize += (_, _) => LayoutLock();
        Shown += async (_, _) => { LayoutLock(); await shield.LoadPhotoAsync(); };
        Controls.Add(web); Controls.Add(shield); shield.BringToFront();
        pad.Completed += async pattern => await HandlePattern(pattern);
        reset.Click += async (_, _) => { if (GarantiDialog.Show(this, "ანგარიშის თავიდან დაკავშირება", "ამ Windows პროფილში შენახული პატერნი და სესია წაიშლება.", "დადასტურება", "გაუქმება", "reset") == DialogResult.OK) await ResetLogin(); };
        quit.Click += (_, _) => HideToTray();
        quit.Text = "ფონურ რეჟიმში გადატანა";
        var menu = new ContextMenuStrip();
        menu.Items.Add("გახსნა", null, (_, _) => Reveal());
        var startup = new ToolStripMenuItem("Windows-თან ერთად გაშვება") { CheckOnClick = true };
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
            key.SetValue("GarantiAdmin", "\"" + Environment.ProcessPath + "\" --background");
            startup.Checked = true;
        }
        catch { startup.Checked = false; }
        startup.Click += (_, _) =>
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
                if (startup.Checked) key.SetValue("GarantiAdmin", "\"" + Environment.ProcessPath + "\" --background");
                else key.DeleteValue("GarantiAdmin", false);
            }
            catch { startup.Checked = !startup.Checked; }
        };
        menu.Items.Add(startup);
        var settings = new ToolStripMenuItem("პარამეტრები");
        var orderMode = new ToolStripMenuItem("ახალი შეკვეთის რეჟიმი");
        orderMode.DropDownItems.Add(notifyOnly);
        orderMode.DropDownItems.Add(notifyAndOpen);
        settings.DropDownItems.Add(orderMode);
        menu.Items.Add(settings);
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Garanti\AdminDesktop");
            autoOpenOrders = key?.GetValue("AutoOpenOrders") is int mode && mode == 1;
        }
        catch { autoOpenOrders = false; }
        notifyOnly.Checked = !autoOpenOrders;
        notifyAndOpen.Checked = autoOpenOrders;
        notifyOnly.Click += (_, _) => SetOrderMode(false);
        notifyAndOpen.Click += (_, _) => SetOrderMode(true);
        menu.Items.Add("სრულად გათიშვა", null, (_, _) => { exitRequested = true; Close(); });
        tray.ContextMenuStrip = menu;
        FormClosing += (_, e) =>
        {
            if (!exitRequested && e.CloseReason == CloseReason.UserClosing)
            { e.Cancel = true; HideToTray(); }
        };
        clock.Tick += async (_, _) => { if (!locked && unlockedFor.IsRunning && unlockedFor.Elapsed >= TimeSpan.FromHours(1)) Lock(); if (orderPagePending && !locked) await OpenOrdersWhenReady(); };
        poll.Tick += async (_, _) => await Poll();
        tray.DoubleClick += (_, _) => Reveal();
        tray.BalloonTipClicked += (_, _) => Reveal();
        FormClosed += (_, _) => { closed = true; clock.Stop(); poll.Stop(); tray.Dispose(); http.Dispose(); };
        Shown += async (_, _) =>
        {
            try
            {
                profile = ReadProfile();
                if (startHidden && profile != null) { ShowInTaskbar = false; Hide(); }
                var env = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(Root, "WebView2"));
                await web.EnsureCoreWebView2Async(env);
                var core = web.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsPasswordAutosaveEnabled = false;
                core.Settings.IsGeneralAutofillEnabled = false;
                core.DownloadStarting += (_, e) =>
                {
                    e.Handled = true;
                    if (locked || savingPhoto || !IsAdmin(core.Source)) { e.Cancel = true; return; }
                    savingPhoto = true;
                    var deferral = e.GetDeferral();
                    try
                    {
                        // Defer while the user selects a location; never silently save to Downloads.
                        BeginInvoke(new Action(() =>
                        {
                            try
                            {
                                if (closed || locked) { e.Cancel = true; return; }
                                var name = Path.GetFileName(e.ResultFilePath);
                                var ext = Path.GetExtension(name).ToLowerInvariant();
                                if (ext != ".jpg" && ext != ".jpeg" && ext != ".png" && ext != ".webp")
                                { e.Cancel = true; return; }
                                using var picker = new SaveFileDialog
                                {
                                    Title = "ფოტოს შენახვა",
                                    FileName = name,
                                    Filter = ext == ".png" ? "PNG (*.png)|*.png" : ext == ".webp" ? "WebP (*.webp)|*.webp" : "JPEG (*.jpg;*.jpeg)|*.jpg;*.jpeg",
                                    DefaultExt = ext.TrimStart('.'),
                                    AddExtension = true,
                                    OverwritePrompt = true,
                                    RestoreDirectory = true,
                                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
                                };
                                if (picker.ShowDialog(this) == DialogResult.OK && !locked)
                                    e.ResultFilePath = picker.FileName;
                                else e.Cancel = true;
                            }
                            catch { e.Cancel = true; }
                            finally { savingPhoto = false; deferral.Complete(); }
                        }));
                    }
                    catch { savingPhoto = false; e.Cancel = true; deferral.Complete(); }
                };
                core.NavigationStarting += (_, e) => { if (e.Uri != "about:blank" && (!IsAdmin(e.Uri) || locked)) e.Cancel = true; };
                core.NewWindowRequested += (_, e) => { e.Handled = true; if (!locked && Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && u.Scheme == "https") { try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch { } } };
                core.WebMessageReceived += async (_, e) => await OnWebMessage(e);
                core.NavigationCompleted += (_, _) => { if (restoreScript != null) { core.RemoveScriptToExecuteOnDocumentCreated(restoreScript); restoreScript = null; } };
                await core.AddScriptToExecuteOnDocumentCreatedAsync("""
                    (() => {
                      if (location.origin !== 'https://garantigroup.github.io' || location.pathname !== '/admin.html' || window.top !== window) return;
                      // The desktop app uses its local pattern lock instead of routine web logout.
                      const hideLogout = () => {
                        if (!document.documentElement) return;
                        if (!document.getElementById('gg-desktop-logout-style')) {
                          const style = document.createElement('style');
                          style.id = 'gg-desktop-logout-style';
                          style.textContent = '#logout { display: none !important; }';
                          (document.head || document.documentElement).appendChild(style);
                        }
                        const button = document.getElementById('logout');
                        if (button) { button.hidden = true; button.disabled = true; button.tabIndex = -1; }
                      };
                      hideLogout();
                      document.addEventListener('DOMContentLoaded', hideLogout, {once:true});
                      let previous = '';
                      const send = (type, token = '') => window.chrome.webview.postMessage({type, token});
                      setInterval(() => {
                        const token = sessionStorage.getItem('gg-session') || '';
                        const dashboard = document.getElementById('dashboard');
                        if (token && dashboard && !dashboard.hidden && token !== previous) {
                          previous = token; send('session', token);
                        }
                        if (previous && !token) { previous = ''; send('logout'); }
                      }, 500);
                      document.addEventListener('click', e => {
                        if (e.target.closest?.('#logout')) send('logout');
                      }, true);
                    })();
                    """);
                clock.Start(); poll.Start();
                initialized = true;
                if (profile == null) await OpenAdmin(null);
                else
                {
                    Lock();
                    activeToken = profile.Token;
                    await Poll();
                }
            }
            catch (Exception) { ShowShield("Garanti Admin", "WebView2 ან პროფილი ვერ ჩაიტვირთა. გადაამოწმეთ Microsoft Edge WebView2 Runtime.", false); reset.Enabled = false; }
        };
    }

    void HideToTray()
    {
        if (initialized && profile != null) Lock();
        ShowInTaskbar = false;
        Hide();
    }

    void Reveal()
    {
        ShowInTaskbar = true;
        Show();
        WindowState = FormWindowState.Maximized;
        Activate();
    }

    void SetOrderMode(bool autoOpen)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Garanti\AdminDesktop");
            key.SetValue("AutoOpenOrders", autoOpen ? 1 : 0, Microsoft.Win32.RegistryValueKind.DWord);
            autoOpenOrders = autoOpen;
            notifyOnly.Checked = !autoOpenOrders;
            notifyAndOpen.Checked = autoOpenOrders;
            if (!autoOpenOrders && profile != null && profile.PendingOrderAlerts > 0)
            {
                tray.ShowBalloonTip(6000, "Garanti Admin", "ახალი შეკვეთა: " + profile.PendingOrderAlerts, ToolTipIcon.Info);
                profile.PendingOrderAlerts = 0;
                SaveProfile(profile);
            }
        }
        catch { GarantiDialog.Show(this, "შეცდომა", "პარამეტრი ვერ შეინახა.", "გასაგებია", "დახურვა", "info"); }
    }

    void ShowOrderAlert()
    {
        if (!autoOpenOrders || closed || alertShowing || savingPhoto || profile == null || profile.PendingOrderAlerts <= 0 || DateTime.UtcNow < nextAlert) return;
        alertShowing = true;
        var current = profile;
        int count = current.PendingOrderAlerts;
        // Queue outside the polling continuation and avoid a nested modal message loop.
        try
        {
            BeginInvoke(new Action(() =>
            {
                if (closed || savingPhoto || !autoOpenOrders || !ReferenceEquals(profile, current))
                { alertShowing = false; return; }
                try
                {
                    Reveal();
                    System.Media.SystemSounds.Exclamation.Play();
                    var dialog = new GarantiDialog("ახალი შეკვეთა", "შემოსულია " + count + " ახალი შეკვეთა.", "შეკვეთების ნახვა", "მოგვიანებით", "bell", true);
                    dialog.FormClosed += (_, _) =>
                    {
                        alertShowing = false;
                        nextAlert = DateTime.UtcNow.AddMinutes(5);
                        if (dialog.DialogResult == DialogResult.OK && ReferenceEquals(profile, current) && !closed)
                        {
                            try
                            {
                                current.PendingOrderAlerts = Math.Max(0, current.PendingOrderAlerts - count);
                                SaveProfile(current);
                                orderPagePending = true;
                                _ = OpenOrdersWhenReady();
                            }
                            catch { }
                        }
                    };
                    dialog.Show(this);
                    dialog.Activate();
                }
                catch { alertShowing = false; nextAlert = DateTime.UtcNow.AddMinutes(5); }
            }));
        }
        catch { alertShowing = false; }
    }

    async Task OpenOrdersWhenReady()
    {
        if (!orderPagePending || openingOrders || locked || web.CoreWebView2 == null) return;
        openingOrders = true;
        try
        {
            if (!IsAdmin(web.CoreWebView2.Source)) return;
            var result = await web.CoreWebView2.ExecuteScriptAsync("""
                (() => {
                  const dashboard = document.getElementById('dashboard');
                  if (!dashboard || dashboard.hidden) return false;
                  const button = document.querySelector('[data-page="orders"]');
                  const refresh = document.getElementById('refresh-orders');
                  if (!button || !refresh) return false;
                  button.click(); refresh.click(); return true;
                })()
                """);
            if (result == "true") orderPagePending = false;
        }
        catch { }
        finally { openingOrders = false; }
    }

    static bool IsAdmin(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) &&
        u.Scheme == "https" && u.Host == "garantigroup.github.io" && u.IsDefaultPort &&
        u.AbsolutePath == "/admin.html" && string.IsNullOrEmpty(u.UserInfo);

    static byte[] Derive(string pattern, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(pattern, salt, 600000, HashAlgorithmName.SHA256, 32);

    static Profile? ReadProfile()
    {
        if (!File.Exists(ProfilePath)) return null;
        var bytes = ProtectedData.Unprotect(File.ReadAllBytes(ProfilePath), Entropy, DataProtectionScope.CurrentUser);
        return JsonSerializer.Deserialize<Profile>(bytes) ?? throw new InvalidDataException();
    }

    static void SaveProfile(Profile p)
    {
        var bytes = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(p), Entropy, DataProtectionScope.CurrentUser);
        var temp = ProfilePath + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, ProfilePath, true);
    }

    void ShowShield(string title, string message, bool showPad = true)
    {
        heading.Text = title; note.Text = message;
        pad.Visible = showPad; pad.Reset();
        web.Visible = false; shield.Visible = true; shield.BringToFront();
    }

    void Lock()
    {
        epoch++;
        locked = true; unlockedFor.Reset(); enrolling = false; pendingPattern = null; pendingToken = null;
        ShowShield("GARANTI  •  ADMIN", "დახაზეთ თქვენი პატერნი");
        if (web.CoreWebView2 != null) web.CoreWebView2.Navigate("about:blank");
    }

    async Task OpenAdmin(string? token)
    {
        if (opening || closed) return;
        opening = true;
        try
        {
            if (web.CoreWebView2 == null) return;
            if (restoreScript != null) { web.CoreWebView2.RemoveScriptToExecuteOnDocumentCreated(restoreScript); restoreScript = null; }
            // This runs before the site's upgrade.js reads sessionStorage.
            string value = token == null ? "null" : JsonSerializer.Serialize(token);
            restoreScript = await web.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                "if(location.origin==='https://garantigroup.github.io'&&location.pathname==='/admin.html'&&window.top===window){const t=" + value + ";if(t===null)sessionStorage.removeItem('gg-session');else sessionStorage.setItem('gg-session',t);}");
            locked = false; shield.Visible = false; web.Visible = true;
            web.CoreWebView2.Navigate(AdminUrl);
            if (token != null) unlockedFor.Restart();
        }
        finally { opening = false; }
    }

    async Task OnWebMessage(CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (locked || !IsAdmin(e.Source)) return;
        try
        {
            using var msg = JsonDocument.Parse(e.WebMessageAsJson);
            var type = msg.RootElement.GetProperty("type").GetString();
            if (type == "logout") { await ResetLogin(); return; }
            if (type != "session" || enrolling) return;
            var token = msg.RootElement.GetProperty("token").GetString();
            if (string.IsNullOrEmpty(token) || token.Length > 8192) return;
            int version = epoch;
            var valid = await ValidateSession(token);
            if (version != epoch || locked || closed) return;
            if (valid != true) { if (valid == false) await ResetLogin(); return; }
            if (profile == null)
            {
                pendingToken = token; pendingPattern = null; enrolling = true; locked = true;
                ShowShield("შექმენით პატერნი", "დააკავშირეთ მინიმუმ 5 სხვადასხვა წერტილი.");
                return;
            }
            if (token != profile.Token) { profile.Token = token; SaveProfile(profile); }
            activeToken = token;
            if (!unlockedFor.IsRunning) unlockedFor.Restart();
            await Poll();
        }
        catch { if (!closed) note.Text = "სესიის დამუშავება ვერ მოხერხდა."; }
    }

    async Task HandlePattern(string pattern)
    {
        if (opening || closed) return;
        if (enrolling)
        {
            if (pattern.Length < 5) { note.Text = "მინიმუმ 5 წერტილია საჭირო."; return; }
            if (pendingPattern == null) { pendingPattern = pattern; note.Text = "გაიმეორეთ იგივე პატერნი."; return; }
            if (pendingPattern != pattern) { pendingPattern = null; note.Text = "პატერნები არ ემთხვევა. დაიწყეთ თავიდან."; return; }
            if (pendingToken == null) { await ResetLogin(); return; }
            try
            {
                var salt = RandomNumberGenerator.GetBytes(32);
                var p = new Profile { Token = pendingToken, Salt = Convert.ToBase64String(salt), Hash = Convert.ToBase64String(Derive(pattern, salt)) };
                SaveProfile(p); profile = p; activeToken = p.Token;
                pendingPattern = null; pendingToken = null; enrolling = false; locked = false;
                shield.Visible = false; web.Visible = true; unlockedFor.Restart();
                await Poll();
            }
            catch { note.Text = "პატერნის შენახვა ვერ მოხერხდა."; }
            return;
        }
        if (!locked || profile == null) return;
        if (profile.BlockedUntil > DateTime.UtcNow) { note.Text = "დროებით დაბლოკილია. სცადეთ " + profile.BlockedUntil.ToLocalTime().ToString("HH:mm:ss") + "-ის შემდეგ."; return; }
        if (!CryptographicOperations.FixedTimeEquals(Derive(pattern, Convert.FromBase64String(profile.Salt)), Convert.FromBase64String(profile.Hash)))
        {
            profile.Failed++;
            if (profile.Failed >= 5) { profile.Failed = 0; profile.BlockedUntil = DateTime.UtcNow.AddMinutes(5); }
            SaveProfile(profile);
            note.Text = profile.BlockedUntil > DateTime.UtcNow ? "5 არასწორი მცდელობა — 5 წუთით დაიბლოკა." : "არასწორი პატერნი.";
            return;
        }
        pad.Enabled = false;
        int version = epoch;
        try
        {
            var valid = await ValidateSession(profile.Token);
            if (version != epoch || closed) return;
            if (valid == false) { await ResetLogin(); return; }
            if (valid == null) { note.Text = "სერვერთან კავშირი ვერ დადასტურდა. სცადეთ ხელახლა."; return; }
            profile.Failed = 0; profile.BlockedUntil = DateTime.MinValue; SaveProfile(profile);
            activeToken = profile.Token;
            await OpenAdmin(activeToken);
            await Poll();
        }
        catch { note.Text = "განბლოკვა ვერ მოხერხდა."; }
        finally { pad.Enabled = true; }
    }

    async Task ResetLogin()
    {
        epoch++; activeToken = null; pendingToken = null; pendingPattern = null; enrolling = false; orderPagePending = false;
        unlockedFor.Reset(); locked = true;
        if (File.Exists(ProfilePath)) File.Delete(ProfilePath);
        profile = null;
        await OpenAdmin(null);
    }

    async Task<HttpResponseMessage> Request(string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Api + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await http.SendAsync(request);
    }

    async Task<bool?> ValidateSession(string token)
    {
        try
        {
            using var result = await Request("session", token);
            if (result.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return false;
            return result.IsSuccessStatusCode ? true : null;
        }
        catch { return null; }
    }

    async Task<JsonDocument?> GetJson(string path, string token)
    {
        using var result = await Request(path, token);
        if (!result.IsSuccessStatusCode) return null;
        return JsonDocument.Parse(await result.Content.ReadAsStringAsync());
    }

    static string Field(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
        && v.ValueKind is JsonValueKind.String or JsonValueKind.Number ? v.ToString() : "";
    static string Digest(string input) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));

    async Task Poll()
    {
        if (closed || polling || activeToken == null || profile == null) return;
        polling = true;
        string token = activeToken;
        Profile p = profile;
        bool Current() => !closed && ReferenceEquals(profile, p) && activeToken == token;
        try
        {
            var valid = await ValidateSession(token);
            if (!Current()) return;
            if (valid == false) { await ResetLogin(); return; }
            if (valid != true) return;
            if (p.PendingOrderAlerts > 0)
            {
                if (autoOpenOrders) ShowOrderAlert();
                else
                {
                    tray.ShowBalloonTip(6000, "Garanti Admin", "ახალი შეკვეთა: " + p.PendingOrderAlerts, ToolTipIcon.Info);
                    p.PendingOrderAlerts = 0;
                    SaveProfile(p);
                }
            }
            using var orders = await GetJson("orders", token);
            if (!Current()) return;
            int newOrders = 0, newPhones = 0;
            if (orders?.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in orders.RootElement.EnumerateArray())
                {
                    string id = Field(item, "id");
                    if (id.Length == 0 || Field(item, "status") == "მზადდება") continue;
                    if (p.Orders.Add(Digest(id)) && p.OrdersInitialized) newOrders++;
                }
                p.OrdersInitialized = true;
                if (autoOpenOrders) p.PendingOrderAlerts += newOrders;
                SaveProfile(p);
                if (newOrders > 0)
                {
                    if (autoOpenOrders) ShowOrderAlert();
                    else tray.ShowBalloonTip(6000, "Garanti Admin", "ახალი შეკვეთა: " + newOrders, ToolTipIcon.Info);
                }
            }
            using var inquiries = await GetJson("ai-requests", token);
            if (!Current()) return;
            if (inquiries != null && inquiries.RootElement.TryGetProperty("requests", out var rows) && rows.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in rows.EnumerateArray())
                {
                    string id = Field(item, "id");
                    string phone = new string(Field(item, "phone").Where(char.IsDigit).ToArray());
                    if (id.Length == 0 || phone.Length < 7) continue;
                    if (p.Phones.Add(Digest(id + ":" + phone)) && p.PhonesInitialized) newPhones++;
                }
                p.PhonesInitialized = true;
                SaveProfile(p);
            }
            if (newPhones > 0)
            {
                var parts = new List<string>();
                if (newPhones > 0) parts.Add("ჩატში მიღებული ნომერი: " + newPhones);
                tray.ShowBalloonTip(6000, "Garanti Admin", string.Join(" • ", parts), ToolTipIcon.Info);
            }
        }
        catch { /* Transient API failures are retried on the next poll; no credentials are logged. */ }
        finally { polling = false; }
    }
}

sealed class PatternPad : Control
{
    readonly List<int> points = new();
    bool dragging;
    Point cursor;
    public event Action<string>? Completed;
    public PatternPad()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Cross;
    }
    Point Center(int n) => new((n % 3 + 1) * Width / 4, (n / 3 + 1) * Height / 4);
    int Hit(Point p)
    {
        int radius = Math.Min(Width, Height) / 11;
        for (int n = 0; n < 9; n++)
        {
            var c = Center(n);
            if ((c.X - p.X) * (c.X - p.X) + (c.Y - p.Y) * (c.Y - p.Y) <= radius * radius) return n;
        }
        return -1;
    }
    void Add(int n)
    {
        if (n < 0 || points.Contains(n)) return;
        if (points.Count > 0)
        {
            int a = points[^1], dx = n % 3 - a % 3, dy = n / 3 - a / 3;
            if (dx % 2 == 0 && dy % 2 == 0)
            {
                int mid = (a / 3 + dy / 2) * 3 + a % 3 + dx / 2;
                if (!points.Contains(mid)) points.Add(mid);
            }
        }
        points.Add(n);
    }
    public void Reset() { dragging = false; points.Clear(); Capture = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || Hit(e.Location) < 0) return;
        points.Clear(); dragging = true; Capture = true; cursor = e.Location; Add(Hit(cursor)); Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging) return;
        // Sample the segment so fast mouse strokes do not skip points.
        int steps = Math.Max(1, (int)(Math.Sqrt(Math.Pow(e.X - cursor.X, 2) + Math.Pow(e.Y - cursor.Y, 2)) / 5));
        for (int i = 1; i <= steps; i++) Add(Hit(new Point(cursor.X + (e.X - cursor.X) * i / steps, cursor.Y + (e.Y - cursor.Y) * i / steps)));
        cursor = e.Location; Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!dragging) return;
        Add(Hit(e.Location));
        string pattern = string.Concat(points.Select(n => n.ToString()));
        Reset(); if (pattern.Length > 0) Completed?.Invoke(pattern);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var line = new Pen(Color.FromArgb(65, 235, 212), Math.Max(4, Width / 55)) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
        for (int i = 1; i < points.Count; i++) e.Graphics.DrawLine(line, Center(points[i - 1]), Center(points[i]));
        if (dragging && points.Count > 0) e.Graphics.DrawLine(line, Center(points[^1]), cursor);
        for (int i = 0; i < 9; i++)
        {
            var c = Center(i);
            bool selected = points.Contains(i);
            int outer = Math.Max(12, Width / 11), inner = Math.Max(7, Width / 19);
            using var halo = new SolidBrush(selected ? Color.FromArgb(65, 37, 225, 198) : Color.FromArgb(28, 213, 250, 247));
            using var ring = new Pen(selected ? Color.FromArgb(72, 242, 218) : Color.FromArgb(115, 180, 218, 218), 2);
            using var fill = new SolidBrush(selected ? Color.FromArgb(95, 255, 225) : Color.FromArgb(190, 215, 218));
            e.Graphics.FillEllipse(halo, c.X - outer, c.Y - outer, outer * 2, outer * 2);
            e.Graphics.DrawEllipse(ring, c.X - outer, c.Y - outer, outer * 2, outer * 2);
            e.Graphics.FillEllipse(fill, c.X - inner, c.Y - inner, inner * 2, inner * 2);
        }
    }
}

static class LockArt
{
    public static System.Drawing.Drawing2D.GraphicsPath Round(RectangleF r, float radius)
    {
        var path = new System.Drawing.Drawing2D.GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) return path;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right-d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right-d, r.Bottom-d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom-d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
sealed class LockBackdrop : Panel
{
    Image? photo;
    public LockBackdrop() { DoubleBuffered = true; ResizeRedraw = true; BackColor = Color.FromArgb(14, 36, 40); }
    public async Task LoadPhotoAsync()
    {
        try
        {
            // The build includes a JPEG converted from the existing website hero.
            using var stream = typeof(LockBackdrop).Assembly.GetManifestResourceStream("Garanti.LockBackground.jpg");
            if (stream == null) return;
            using var source = Image.FromStream(stream);
            photo = new Bitmap(source);
            if (!IsDisposed) Invalidate(true);
        }
        catch { /* Keep the gradient fallback if the image cannot load. */ }
        await Task.CompletedTask;
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var r = ClientRectangle;
        if (r.Width <= 0 || r.Height <= 0) return;
        using var gradient = new System.Drawing.Drawing2D.LinearGradientBrush(r, Color.FromArgb(12, 32, 36), Color.FromArgb(42, 91, 92), 35f);
        e.Graphics.FillRectangle(gradient, r);
        if (photo != null)
        {
            float scale = Math.Max(r.Width / (float)photo.Width, r.Height / (float)photo.Height);
            float w = photo.Width * scale, h = photo.Height * scale;
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(photo, (r.Width-w)/2, (r.Height-h)/2, w, h);
            using var dim = new SolidBrush(Color.FromArgb(95, 5, 20, 25));
            e.Graphics.FillRectangle(dim, r);
        }
    }
    protected override void Dispose(bool disposing) { if (disposing) photo?.Dispose(); base.Dispose(disposing); }
}
sealed class GlassCard : Panel
{
    public GlassCard()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }
    public void UpdateShape()
    {
        using var shape = LockArt.Round(new RectangleF(0, 0, Width, Height), 30);
        var previous = Region;
        Region = new Region(shape);
        previous?.Dispose();
        Invalidate(true);
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        if (Width < 2 || Height < 2) return;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var path = LockArt.Round(new RectangleF(1, 1, Width-2, Height-2), 30);
        using var fill = new System.Drawing.Drawing2D.LinearGradientBrush(ClientRectangle, Color.FromArgb(228, 22, 55, 59), Color.FromArgb(241, 9, 30, 34), 70f);
        using var border = new Pen(Color.FromArgb(145, 172, 223, 219), 1.8f);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(border, path);
        using var accent = new Pen(Color.FromArgb(42, 213, 191), 4) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
        e.Graphics.DrawLine(accent, Width * .44f, Height * .247f, Width * .56f, Height * .247f);
    }
}
sealed class GlassButton : Button
{
    readonly bool primary;
    bool hover;
    public GlassButton(string text, bool primary)
    {
        this.primary = primary;
        Text = text;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        ForeColor = Color.White;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 2 || Height < 2) return;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var shape = LockArt.Round(new RectangleF(1, 1, Width-2, Height-2), 15);
        using var fill = new System.Drawing.Drawing2D.LinearGradientBrush(ClientRectangle,
            primary ? (hover ? Color.FromArgb(24, 175, 158) : Color.FromArgb(9, 145, 134)) : Color.FromArgb(35, 76, 78),
            primary ? Color.FromArgb(0, 91, 88) : Color.FromArgb(16, 42, 47), 90f);
        using var border = new Pen(primary ? Color.FromArgb(39, 212, 193) : Color.FromArgb(135, 172, 176), Focused ? 2.5f : 1.3f);
        e.Graphics.FillPath(fill, shape); e.Graphics.DrawPath(border, shape);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? Color.White : Color.Gray,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }
}

sealed class GarantiDialog : Form
{
    public GarantiDialog(string title, string message, string accept, string cancel, string symbol, bool modeless = false)
    {
        Text = "Garanti Admin";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        BackColor = Color.FromArgb(14, 34, 43);
        ClientSize = new Size(520, 340);
        AutoScaleMode = AutoScaleMode.Dpi;
        Padding = new Padding(24);
        var brand = new Label { Text = "G A R A N T I   /   A D M I N", ForeColor = Color.FromArgb(80, 220, 201), Font = new Font("Segoe UI", 10, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Top, Height = 35 };
        var icon = new AlertSymbol(symbol) { Size = new Size(82, 82), Location = new Point(219, 55) };
        var heading = new Label { Text = title, ForeColor = Color.White, Font = new Font("Segoe UI", 21, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter, Location = new Point(24, 142), Size = new Size(472, 44) };
        var body = new Label { Text = message, ForeColor = Color.FromArgb(184, 211, 218), Font = new Font("Segoe UI", 12), TextAlign = ContentAlignment.MiddleCenter, Location = new Point(28, 190), Size = new Size(464, 62) };
        var later = new GlassButton(cancel, false) { Location = new Point(24, 267), Size = new Size(226, 49), Font = new Font("Segoe UI", 12, FontStyle.Bold), DialogResult = DialogResult.Cancel };
        var confirm = new GlassButton(accept, true) { Location = new Point(262, 267), Size = new Size(234, 49), Font = new Font("Segoe UI", 12, FontStyle.Bold), DialogResult = DialogResult.OK };
        Controls.AddRange(new Control[] { brand, icon, heading, body, later, confirm });
        if (modeless)
        {
            later.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
            confirm.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        }
        CancelButton = later;
        AcceptButton = confirm;
        ActiveControl = later;
        DoubleBuffered = true;
        Resize += (_, _) => ApplyShape();
        ApplyShape();
    }
    void ApplyShape()
    {
        using var shape = LockArt.Round(new RectangleF(0, 0, Width, Height), 26);
        var old = Region; Region = new Region(shape); old?.Dispose();
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
        using var gradient = new System.Drawing.Drawing2D.LinearGradientBrush(ClientRectangle, Color.FromArgb(24, 65, 70), Color.FromArgb(10, 22, 34), 65f);
        e.Graphics.FillRectangle(gradient, ClientRectangle);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var border = new Pen(Color.FromArgb(82, 166, 165), 2);
        using var shape = LockArt.Round(new RectangleF(1, 1, Width-2, Height-2), 25);
        e.Graphics.DrawPath(border, shape);
    }
    public static DialogResult Show(Form owner, string title, string message, string accept, string cancel, string symbol)
    {
        using var d = new GarantiDialog(title, message, accept, cancel, symbol);
        return d.ShowDialog(owner);
    }
}
sealed class AlertSymbol : Control
{
    readonly string symbol;
    public AlertSymbol(string symbol)
    {
        this.symbol = symbol;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Color.Transparent;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        e.Graphics.ScaleTransform(Width / 82f, Height / 82f);
        using var halo = new SolidBrush(Color.FromArgb(34, 47, 232, 199));
        using var disk = new SolidBrush(Color.FromArgb(21, 74, 77));
        using var ring = new Pen(Color.FromArgb(75, 221, 198), 1.5f);
        using var line = new Pen(Color.FromArgb(133, 255, 230), 3.2f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
        e.Graphics.FillEllipse(halo, 0, 0, 82, 82);
        e.Graphics.FillEllipse(disk, 7, 7, 68, 68);
        e.Graphics.DrawEllipse(ring, 7, 7, 68, 68);
        if (symbol == "bell")
        {
            using var bell = new System.Drawing.Drawing2D.GraphicsPath();
            bell.StartFigure(); bell.AddBezier(26, 51, 31, 46, 31, 43, 31, 34);
            bell.AddBezier(31, 34, 31, 20, 51, 20, 51, 34);
            bell.AddBezier(51, 34, 51, 43, 51, 46, 56, 51);
            bell.AddLine(56, 51, 26, 51); bell.CloseFigure();
            e.Graphics.DrawPath(line, bell);
            e.Graphics.DrawArc(line, 36, 51, 10, 10, 0, 180);
        }
        else if (symbol == "reset")
        {
            e.Graphics.DrawArc(line, 25, 25, 32, 32, 35, 285);
            e.Graphics.DrawLines(line, new PointF[] { new(48, 23), new(57, 29), new(58, 18) });
        }
        else
        {
            e.Graphics.DrawLine(line, 41, 37, 41, 53);
            e.Graphics.DrawEllipse(line, 40, 27, 2, 2);
        }
    }
}
