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
    static void Main()
    {
        using var mutex = new Mutex(true, @"Local\Garanti.Admin.Desktop", out bool first);
        if (!first) { MessageBox.Show("Garanti Admin უკვე გაშვებულია."); return; }
        ApplicationConfiguration.Initialize();
        Application.Run(new AdminWindow());
    }
}

sealed class Profile
{
    public string Token { get; set; } = "";
    public string Salt { get; set; } = "";
    public string Hash { get; set; } = "";
    public int Failed { get; set; }
    public DateTime BlockedUntil { get; set; }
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
    readonly Panel shield = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(12, 25, 40) };
    readonly Label heading = new() { AutoSize = true, ForeColor = Color.White, Font = new Font("Segoe UI", 20, FontStyle.Bold) };
    readonly Label note = new() { AutoSize = true, ForeColor = Color.LightGray, MaximumSize = new Size(430, 0) };
    readonly PatternPad pad = new() { Width = 270, Height = 270 };
    readonly Button reset = new() { Text = "ანგარიშის თავიდან დაკავშირება", AutoSize = true };
    readonly Button quit = new() { Text = "აპის დახურვა", AutoSize = true };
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

    public AdminWindow()
    {
        Text = "Garanti Admin";
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(640, 480);
        Directory.CreateDirectory(Root);
        var stack = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = shield.BackColor };
        stack.Controls.Add(heading); stack.Controls.Add(note); stack.Controls.Add(pad); stack.Controls.Add(reset); stack.Controls.Add(quit);
        shield.Controls.Add(stack);
        shield.Resize += (_, _) => stack.Location = new Point(Math.Max(0, (shield.Width - stack.Width) / 2), Math.Max(0, (shield.Height - stack.Height) / 2));
        stack.SizeChanged += (_, _) => stack.Location = new Point(Math.Max(0, (shield.Width - stack.Width) / 2), Math.Max(0, (shield.Height - stack.Height) / 2));
        Controls.Add(web); Controls.Add(shield); shield.BringToFront();
        pad.Completed += async pattern => await HandlePattern(pattern);
        reset.Click += async (_, _) => { if (MessageBox.Show("წაიშალოს ამ Windows პროფილში შენახული პატერნი და სესია?", "Garanti", MessageBoxButtons.YesNo) == DialogResult.Yes) await ResetLogin(); };
        quit.Click += (_, _) => Close();
        clock.Tick += (_, _) => { if (!locked && unlockedFor.IsRunning && unlockedFor.Elapsed >= TimeSpan.FromHours(1)) Lock(); };
        poll.Tick += async (_, _) => await Poll();
        tray.DoubleClick += (_, _) => { Show(); WindowState = FormWindowState.Maximized; Activate(); };
        tray.BalloonTipClicked += (_, _) => { Show(); WindowState = FormWindowState.Maximized; Activate(); };
        FormClosed += (_, _) => { closed = true; clock.Stop(); poll.Stop(); tray.Dispose(); http.Dispose(); };
        Shown += async (_, _) =>
        {
            try
            {
                profile = ReadProfile();
                var env = await CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(Root, "WebView2"));
                await web.EnsureCoreWebView2Async(env);
                var core = web.CoreWebView2;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsPasswordAutosaveEnabled = false;
                core.Settings.IsGeneralAutofillEnabled = false;
                core.NavigationStarting += (_, e) => { if (e.Uri != "about:blank" && (!IsAdmin(e.Uri) || locked)) e.Cancel = true; };
                core.NewWindowRequested += (_, e) => { e.Handled = true; if (!locked && Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && u.Scheme == "https") { try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch { } } };
                core.WebMessageReceived += async (_, e) => await OnWebMessage(e);
                core.NavigationCompleted += (_, _) => { if (restoreScript != null) { core.RemoveScriptToExecuteOnDocumentCreated(restoreScript); restoreScript = null; } };
                await core.AddScriptToExecuteOnDocumentCreatedAsync("""
                    (() => {
                      if (location.origin !== 'https://garantigroup.github.io' || location.pathname !== '/admin.html' || window.top !== window) return;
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
                if (profile == null) await OpenAdmin(null); else Lock();
            }
            catch (Exception) { ShowShield("Garanti Admin", "WebView2 ან პროფილი ვერ ჩაიტვირთა. გადაამოწმეთ Microsoft Edge WebView2 Runtime.", false); reset.Enabled = false; }
        };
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
        epoch++; activeToken = null; pendingToken = null; pendingPattern = null; enrolling = false;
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
                SaveProfile(p);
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
            if (newOrders + newPhones > 0)
            {
                var parts = new List<string>();
                if (newOrders > 0) parts.Add("ახალი შეკვეთა: " + newOrders);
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
        BackColor = Color.FromArgb(12, 25, 40);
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
        using var line = new Pen(Color.MediumTurquoise, 5);
        for (int i = 1; i < points.Count; i++) e.Graphics.DrawLine(line, Center(points[i - 1]), Center(points[i]));
        if (dragging && points.Count > 0) e.Graphics.DrawLine(line, Center(points[^1]), cursor);
        for (int i = 0; i < 9; i++)
        {
            var c = Center(i);
            using var fill = new SolidBrush(points.Contains(i) ? Color.MediumTurquoise : Color.FromArgb(100, 125, 145));
            e.Graphics.FillEllipse(fill, c.X - 10, c.Y - 10, 20, 20);
        }
    }
}
