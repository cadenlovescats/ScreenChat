using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;

static class Program
{
    [STAThread] // WebView2 (and WinForms) need a single-threaded apartment
    static void Main()
    {
        Debug.Assert(ScreenChat.Fit(new Size(3840, 2160)) == new Size(1568, 882));
        Debug.Assert(ScreenChat.Cost(1_000_000, 1_000_000) == 0.6m);
        Debug.Assert(ScreenChat.Describe(Keys.Control | Keys.Shift | Keys.Space) == "Ctrl+Shift+Space");
        Debug.Assert(ScreenChat.Modifiers(Keys.Control | Keys.Alt | Keys.A) == 0x3);
        Debug.Assert(Enum.TryParse("Control, Shift, D5", out Keys parsed) && parsed == (Keys.Control | Keys.Shift | Keys.D5)); // format the settings page sends
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); // so the screenshot is in real pixels
        Application.EnableVisualStyles();
        Application.Run(new ScreenChat());
    }
}

class ScreenChat : Form
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr w, IntPtr l);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;
    const int WM_HOTKEY = 0x0312, WM_NCLBUTTONDOWN = 0xA1, HTCAPTION = 2, DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2;

    const string Model = "claude-haiku-5-5";
    // shortcut: prices are for Claude Haiku 5.5 ($ per million tokens, prompts under 100K); update them if you change Model.
    const decimal InputPrice = 0.10m, OutputPrice = 0.50m;
    // Haiku can ask this smarter model for help on hard questions; you only pay Opus prices when it does.
    const string Advisor = "claude-opus-5-5";
    const decimal AdvisorInputPrice = 4m, AdvisorOutputPrice = 20m;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    // Read the saved user setting directly, so a fresh setx works without restarting Visual Studio.
    static string? SavedKey => Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY", EnvironmentVariableTarget.User);
    AnthropicClient client = new() { ApiKey = SavedKey };
    readonly List<BetaMessageParam> history = [];
    List<BetaContentBlockParam>? pending; // a question that failed for lack of a key; sent again once a key is saved
    readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(20, 21, 23) };
    readonly NotifyIcon tray = new() { Icon = MakeIcon(), Visible = true };
    // Small settings files live in %AppData%\ScreenChat so they survive restarts and updates.
    static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScreenChat");
    static readonly string TotalFile = Path.Combine(DataDir, "total-cost.txt"), HotkeyFile = Path.Combine(DataDir, "hotkey.txt");
    Keys hotkey = File.Exists(HotkeyFile) && Enum.TryParse(File.ReadAllText(HotkeyFile), out Keys k) ? k : Keys.Control | Keys.Shift | Keys.Space;
    decimal chatCost, totalCost = File.Exists(TotalFile) && decimal.TryParse(File.ReadAllText(TotalFile), CultureInfo.InvariantCulture, out var t) ? t : 0;

    public ScreenChat()
    {
        Text = "ScreenChat";
        Icon = tray.Icon;
        TopMost = true;
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.None; // the page draws its own title bar
        StartPosition = FormStartPosition.Manual;
        Size = new Size(420, 640);
        BackColor = web.DefaultBackgroundColor;
        Controls.Add(web);
        tray.ContextMenuStrip = new ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("Settings…", null, (_, _) => OpenSettings());
        tray.DoubleClick += (_, _) => OpenSettings();
        tray.ContextMenuStrip.Items.Add("Exit", null, (_, _) => { tray.Visible = false; Application.Exit(); });
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
        CreateHandle(); // start hidden; the handle is needed for the hotkey
        int round = DWMWCP_ROUND;
        DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int)); // rounded corners on Windows 11
        if (!RegisterHotkey(hotkey))
            MessageBox.Show($"{Describe(hotkey)} is already used by another app.\nRight-click the ScreenChat tray icon > Settings to pick another hotkey.", "ScreenChat");
    }

    bool RegisterHotkey(Keys keys)
    {
        tray.Text = $"ScreenChat ({Describe(keys)})";
        return RegisterHotKey(Handle, 1, Modifiers(keys) | MOD_NOREPEAT, (uint)(keys & Keys.KeyCode));
    }

    public static uint Modifiers(Keys keys) =>
        (keys.HasFlag(Keys.Alt) ? MOD_ALT : 0) | (keys.HasFlag(Keys.Control) ? MOD_CONTROL : 0) | (keys.HasFlag(Keys.Shift) ? MOD_SHIFT : 0);

    public static string Describe(Keys keys) => string.Join("+",
        new[] { keys.HasFlag(Keys.Control) ? "Ctrl" : null, keys.HasFlag(Keys.Alt) ? "Alt" : null, keys.HasFlag(Keys.Shift) ? "Shift" : null, (keys & Keys.KeyCode).ToString() }
        .Where(p => p != null));

    bool shown; // stays hidden until the first hotkey press
    protected override void SetVisibleCore(bool value) => base.SetVisibleCore(shown && value);

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == WM_HOTKEY) OnHotkey();
    }

    // The page loads once, the first time the window opens.
    Task? ready;
    readonly TaskCompletionSource loaded = new();
    async Task LoadPage()
    {
        var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(DataDir, "WebView2"));
        await web.EnsureCoreWebView2Async(env);
        var s = web.CoreWebView2.Settings;
        s.AreDevToolsEnabled = s.AreDefaultContextMenusEnabled = s.AreBrowserAcceleratorKeysEnabled = s.IsZoomControlEnabled = s.IsStatusBarEnabled = false;
        web.WebMessageReceived += (_, e) => OnPageMessage(JsonDocument.Parse(e.WebMessageAsJson).RootElement);
        web.CoreWebView2.NavigateToString(Ui.Html);
        await loaded.Task;
        Post(new { type = "hotkey", text = Describe(hotkey) });
        PostCost();
    }

    void Post(object message) => web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(message));
    void PostCost() => Post(new { type = "cost", chat = $"${chatCost:0.000}", total = $"${totalCost:0.000}" });

    async Task<bool> Open(Screen screen)
    {
        Location = new Point(screen.WorkingArea.Right - Width - 12, screen.WorkingArea.Bottom - Height - 12);
        shown = true;
        Show();
        Activate();
        try { await (ready ??= LoadPage()); }
        catch (Exception ex)
        {
            ready = null;
            Hide();
            MessageBox.Show($"ScreenChat couldn't draw its window: {ex.Message}\n\nInstalling the Microsoft Edge WebView2 Runtime usually fixes this.", "ScreenChat");
            return false;
        }
        web.Focus();
        Post(new { type = "focus" });
        return true;
    }

    async void OnHotkey()
    {
        var screen = Screen.FromPoint(Cursor.Position);
        Hide(); // keep our own window out of the screenshot
        var png = Convert.ToBase64String(Screenshot(screen.Bounds));
        history.Clear();
        chatCost = 0;
        pending = null;
        if (!await Open(screen)) return;
        Post(new { type = "reset" });
        Post(new { type = "shot", src = "data:image/png;base64," + png });
        PostCost();
        await Ask([
            new BetaImageBlockParam { Source = new BetaBase64ImageSource { Data = png, MediaType = MediaType.ImagePng } },
            new BetaTextBlockParam { Text = "Here is my screen right now. In one or two sentences, say what you see and offer to help." },
        ]);
    }

    // Camera button: a fresh screenshot added to the same chat, with the typed question if there is one.
    async void Snap(string? question)
    {
        var screen = Screen.FromControl(this);
        Hide();
        await Task.Delay(250); // give Windows a moment to actually remove the window from the screen
        var png = Convert.ToBase64String(Screenshot(screen.Bounds));
        Show();
        Activate();
        Post(new { type = "shot", src = "data:image/png;base64," + png });
        await Ask([
            new BetaImageBlockParam { Source = new BetaBase64ImageSource { Data = png, MediaType = MediaType.ImagePng } },
            new BetaTextBlockParam { Text = string.IsNullOrWhiteSpace(question) ? "Here is my screen now. In one or two sentences, say what you see and offer to help." : question },
        ]);
    }

    async void OpenSettings()
    {
        if (await Open(Screen.FromPoint(Cursor.Position))) PostSettings(welcome: false);
    }

    void PostSettings(bool welcome)
    {
        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        Post(new { type = "settings", hotkey = Describe(hotkey), startup = run.GetValue("ScreenChat") != null, hasKey = !string.IsNullOrWhiteSpace(SavedKey), welcome });
    }

    void OnPageMessage(JsonElement m)
    {
        switch (m.GetProperty("type").GetString())
        {
            case "ready": loaded.TrySetResult(); break;
            case "ask" when m.GetProperty("text").GetString() is { Length: > 0 } q: _ = Ask([new BetaTextBlockParam { Text = q }]); break;
            case "hide": Hide(); break;
            case "snap": Snap(m.GetProperty("text").GetString()); break;
            case "drag": ReleaseCapture(); SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, IntPtr.Zero); break;
            case "settings": PostSettings(welcome: false); break;
            // While the hotkey box is focused, turn the hotkey off so pressing it there doesn't take a screenshot.
            case "capture": if (m.GetProperty("on").GetBoolean()) UnregisterHotKey(Handle, 1); else RegisterHotkey(hotkey); break;
            case "console": Process.Start(new ProcessStartInfo("https://platform.claude.com/settings/keys") { UseShellExecute = true }); break;
            case "save": Save(m); break;
        }
    }

    void Save(JsonElement m)
    {
        // Windows starts every program listed under this registry key when you sign in.
        using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
            if (m.GetProperty("startup").GetBoolean()) run.SetValue("ScreenChat", $"\"{Environment.ProcessPath}\"");
            else run.DeleteValue("ScreenChat", false);
        var key = m.GetProperty("key").GetString()?.Trim();
        if (!string.IsNullOrEmpty(key))
        {
            // Saved the same place setx does, so future runs see it too.
            Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", key, EnvironmentVariableTarget.User);
            client = new() { ApiKey = key };
        }
        if (Enum.TryParse(m.GetProperty("hotkey").GetString(), out Keys chosen) && chosen != hotkey)
        {
            UnregisterHotKey(Handle, 1);
            if (Modifiers(chosen) == 0 || !RegisterHotkey(chosen))
            {
                RegisterHotkey(hotkey);
                Post(new { type = "settings-error", text = $"{Describe(chosen)} is already used by another app. Try a different shortcut." });
                return;
            }
            hotkey = chosen;
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(HotkeyFile, hotkey.ToString());
            Post(new { type = "hotkey", text = Describe(hotkey) });
        }
        Post(new { type = "saved" });
        if (!string.IsNullOrEmpty(key) && pending is { } retry) _ = Ask(retry);
    }

    async Task Ask(List<BetaContentBlockParam> content)
    {
        history.Add(new BetaUserMessageParam { Content = content });
        pending = null;
        Post(new { type = "busy", value = true });
        try
        {
            var resp = await Send();
            history.Add(new BetaAssistantMessageParam { Content = resp.Content.Select(b => new BetaContentBlockParam(b.Json)).ToList() });
            var text = string.Join("\n", resp.Content.Select(b => b.Value).OfType<BetaTextBlock>().Select(t => t.Text));
            var advisorUsage = resp.Usage.Iterations?.Select(i => i.Value).OfType<BetaAdvisorMessageIterationUsage>().ToList() ?? [];
            var cost = Cost(resp.Usage.InputTokens, resp.Usage.OutputTokens)
                + advisorUsage.Sum(a => (a.InputTokens * AdvisorInputPrice + a.OutputTokens * AdvisorOutputPrice) / 1_000_000m);
            chatCost += cost;
            totalCost += cost;
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(TotalFile, totalCost.ToString(CultureInfo.InvariantCulture));
            Post(new { type = "busy", value = false });
            // shortcut: a paused turn (stop reason pause_turn) is shown as-is instead of resumed; resume it if that shows up in practice.
            Post(new { type = "assistant", text = text.Length > 0 ? text : $"(no answer, stop reason: {resp.StopReason})", opus = advisorUsage.Count > 0 });
        }
        catch (Exception ex)
        {
            history.RemoveAt(history.Count - 1); // let the user retry without a dangling turn
            Post(new { type = "busy", value = false });
            if (ex is AnthropicUnauthorizedException)
            {
                // No key, or it was deleted or expired: ask for a new one and resend this question after Save.
                pending = content;
                Post(new { type = "error", text = "Your API key is missing, expired or deleted. Paste a new one in Settings." });
                PostSettings(welcome: true);
            }
            else Post(new { type = "error", text = ex.Message });
        }
        PostCost();
    }

    Task<BetaMessage> Send() => client.Beta.Messages.Create(new MessageCreateParams
    {
        Model = Model,
        MaxTokens = 16000,
        Betas = ["advisor-tool-2026-03-01"],
        Tools = [new BetaAdvisorTool20260301 { Model = Advisor, MaxUses = 1 }],
        System = "You help the user with whatever is on their screen. Be concise; the chat window is small. Reply in plain text without Markdown formatting. " +
            "Answer simple questions yourself. Only if a question is genuinely hard or you are unsure, consult the advisor once before answering.",
        Messages = history,
    });

    // Estimate from token counts; the Console's Usage page has the exact bill.
    public static decimal Cost(long inputTokens, long outputTokens) =>
        (inputTokens * InputPrice + outputTokens * OutputPrice) / 1_000_000m;

    // The tray icon: the same sparkle as the window's logo, drawn in code so no .ico file is needed.
    static Icon MakeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var box = new GraphicsPath();
        box.AddArc(0, 0, 12, 12, 180, 90); box.AddArc(19, 0, 12, 12, 270, 90); box.AddArc(19, 19, 12, 12, 0, 90); box.AddArc(0, 19, 12, 12, 90, 90);
        using var blue = new SolidBrush(Color.FromArgb(59, 111, 212));
        g.FillPath(blue, box);
        using var star = new GraphicsPath();
        star.AddBezier(16, 5, 17, 12, 20, 15, 27, 16); star.AddBezier(27, 16, 20, 17, 17, 20, 16, 27);
        star.AddBezier(16, 27, 15, 20, 12, 17, 5, 16); star.AddBezier(5, 16, 12, 15, 15, 12, 16, 5);
        g.FillPath(Brushes.White, star);
        return Icon.FromHandle(bmp.GetHicon());
    }

    static byte[] Screenshot(Rectangle area)
    {
        using var full = new Bitmap(area.Width, area.Height);
        using (var g = Graphics.FromImage(full)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
        using var small = new Bitmap(full, Fit(area.Size)); // the API downsizes past this anyway; sending less is faster
        using var ms = new MemoryStream();
        small.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    public static Size Fit(Size s, int max = 1568)
    {
        double k = Math.Min(1.0, (double)max / Math.Max(s.Width, s.Height));
        return new Size((int)Math.Round(s.Width * k), (int)Math.Round(s.Height * k));
    }
}
