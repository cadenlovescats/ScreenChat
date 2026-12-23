using System.Diagnostics;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;

Debug.Assert(ScreenChat.Fit(new Size(3840, 2160)) == new Size(1568, 882));
Debug.Assert(ScreenChat.Cost(1_000_000, 1_000_000) == 0.6m);
Debug.Assert(ScreenChat.Describe(Keys.Control | Keys.Shift | Keys.Space) == "Ctrl+Shift+Space");
Debug.Assert(ScreenChat.Modifiers(Keys.Control | Keys.Alt | Keys.A) == 0x3);
Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); // so the screenshot is in real pixels
Application.EnableVisualStyles();
Application.Run(new ScreenChat());

class ScreenChat : Form
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_NOREPEAT = 0x4000;
    const int WM_HOTKEY = 0x0312, DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    const string Model = "claude-haiku-5-5";
    // shortcut: prices are for Claude Haiku 5.5 ($ per million tokens, prompts under 100K); update them if you change Model.
    const decimal InputPrice = 0.10m, OutputPrice = 0.50m;
    // Haiku can ask this smarter model for help on hard questions; you only pay Opus prices when it does.
    const string Advisor = "claude-opus-5-5";
    const decimal AdvisorInputPrice = 4m, AdvisorOutputPrice = 20m;

    static readonly Color Bg = Color.FromArgb(30, 30, 30), Field = Color.FromArgb(45, 45, 45),
        TextColor = Color.FromArgb(230, 230, 230), Muted = Color.FromArgb(150, 150, 150),
        UserColor = Color.FromArgb(110, 170, 255), AiColor = Color.FromArgb(230, 150, 100);
    static readonly Font Body = new("Segoe UI", 10.5f), Bold = new("Segoe UI", 10.5f, FontStyle.Bold), Small = new("Segoe UI", 9f);

    // Read the saved user setting directly, so a fresh setx works without restarting Visual Studio.
    AnthropicClient client = new() { ApiKey = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY", EnvironmentVariableTarget.User) ?? AskForKey("Paste your Anthropic API key (platform.claude.com > API keys):") };
    readonly List<BetaMessageParam> history = [];
    readonly RichTextBox log = new() { ReadOnly = true, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, BackColor = Bg, ForeColor = TextColor, Font = Body, AccessibleName = "Conversation" };
    readonly TextBox input = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Field, ForeColor = TextColor, Font = Body, PlaceholderText = "Ask about your screen…", AccessibleName = "Your question" };
    readonly Label status = new() { Dock = DockStyle.Bottom, Height = 24, ForeColor = Muted, Font = Small, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(12, 0, 0, 0) };
    readonly NotifyIcon tray = new() { Icon = SystemIcons.Application, Visible = true };
    // Small settings files live in %AppData%\ScreenChat so they survive restarts and updates.
    static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScreenChat");
    static readonly string TotalFile = Path.Combine(DataDir, "total-cost.txt"), HotkeyFile = Path.Combine(DataDir, "hotkey.txt");
    Keys hotkey = File.Exists(HotkeyFile) && Enum.TryParse(File.ReadAllText(HotkeyFile), out Keys k) ? k : Keys.Control | Keys.Shift | Keys.Space;
    decimal chatCost, totalCost = File.Exists(TotalFile) && decimal.TryParse(File.ReadAllText(TotalFile), CultureInfo.InvariantCulture, out var t) ? t : 0;

    public ScreenChat()
    {
        Text = "ScreenChat";
        TopMost = true;
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(440, 560);
        BackColor = Bg;
        KeyPreview = true;
        var logPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 10, 12, 6) };
        logPanel.Controls.Add(log);
        var inputPanel = new Panel { Dock = DockStyle.Bottom, Height = 38, BackColor = Field, Padding = new Padding(10, 9, 10, 6) };
        inputPanel.Controls.Add(input);
        var gear = new Button { Text = "⚙", Dock = DockStyle.Right, Width = 30, FlatStyle = FlatStyle.Flat, ForeColor = Muted, Font = Body, AccessibleName = "Settings", TabStop = false };
        gear.FlatAppearance.BorderSize = 0;
        gear.Click += (_, _) => OpenSettings();
        inputPanel.Controls.Add(gear);
        Controls.Add(logPanel);   // Fill is added first so the docked bottom bars keep their space
        Controls.Add(inputPanel);
        Controls.Add(status);
        tray.ContextMenuStrip = new ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("Settings…", null, (_, _) => OpenSettings());
        tray.DoubleClick += (_, _) => OpenSettings();
        tray.ContextMenuStrip.Items.Add("Exit", null, (_, _) => { tray.Visible = false; Application.Exit(); });
        input.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter && input.Text.Trim() is { Length: > 0 } q) { e.SuppressKeyPress = true; input.Clear(); await Ask([new BetaTextBlockParam { Text = q }], q); } };
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Hide(); };
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
        CreateHandle(); // start hidden; the handle is needed for the hotkey
        int dark = 1;
        DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int)); // dark title bar on Windows 10/11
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

    void OpenSettings()
    {
        var chosen = hotkey;
        var hint = new Label { Text = "Hotkey: click the box, then press your new shortcut\n(use at least one of Ctrl, Alt or Shift)", AutoSize = true, Margin = new Padding(0, 0, 0, 6) };
        var box = new TextBox { Text = Describe(hotkey), ReadOnly = true, Width = 300, BackColor = Field, ForeColor = TextColor, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "Hotkey" };
        box.KeyDown += (_, e) =>
        {
            e.SuppressKeyPress = true;
            if (e.Modifiers != Keys.None && e.KeyCode is not (Keys.ControlKey or Keys.ShiftKey or Keys.Menu))
                box.Text = Describe(chosen = e.KeyData);
        };
        Button Btn(string text) => new() { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Field, Margin = new Padding(0, 12, 8, 0) };
        // Windows starts every program listed under this registry key when you sign in.
        using var run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        var startup = new CheckBox { Text = "Start with Windows", AutoSize = true, Checked = run.GetValue("ScreenChat") != null, Margin = new Padding(0, 12, 0, 0) };
        var apiKey = Btn("Change API key…");
        apiKey.Click += (_, _) => { if (AskForKey("Paste your Anthropic API key (platform.claude.com > API keys):") is { } key) client = new() { ApiKey = key }; };
        var save = Btn("Save");
        save.DialogResult = DialogResult.OK;
        var cancel = Btn("Cancel");
        cancel.DialogResult = DialogResult.Cancel;
        var buttons = new FlowLayoutPanel { AutoSize = true, Controls = { save, cancel } };
        using var dlg = new Form
        {
            Text = "ScreenChat settings",
            FormBorderStyle = FormBorderStyle.FixedToolWindow,
            StartPosition = FormStartPosition.CenterScreen,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Bg,
            ForeColor = TextColor,
            Font = Body,
            TopMost = true,
            AcceptButton = save,
            CancelButton = cancel,
            Controls = { new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Padding = new Padding(14), Controls = { hint, box, startup, apiKey, buttons } } },
        };
        UnregisterHotKey(Handle, 1); // so pressing the current hotkey in the box doesn't take a screenshot
        var ok = dlg.ShowDialog() == DialogResult.OK;
        if (ok && startup.Checked) run.SetValue("ScreenChat", $"\"{Environment.ProcessPath}\"");
        if (ok && !startup.Checked) run.DeleteValue("ScreenChat", false);
        if (ok && chosen != hotkey && RegisterHotkey(chosen))
        {
            hotkey = chosen;
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(HotkeyFile, hotkey.ToString());
            return;
        }
        if (ok && chosen != hotkey) MessageBox.Show($"{Describe(chosen)} is already used by another app. Keeping {Describe(hotkey)}.", "ScreenChat");
        RegisterHotkey(hotkey);
    }

    bool shown; // stays hidden until the first hotkey press
    protected override void SetVisibleCore(bool value) => base.SetVisibleCore(shown && value);

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == WM_HOTKEY) OnHotkey();
    }

    async void OnHotkey()
    {
        var screen = Screen.FromPoint(Cursor.Position);
        Hide(); // keep our own window out of the screenshot
        var png = Screenshot(screen.Bounds);
        history.Clear();
        log.Clear();
        chatCost = 0;
        Location = new Point(screen.WorkingArea.Right - Width - 12, screen.WorkingArea.Bottom - Height - 12);
        shown = true;
        Show();
        Activate();
        input.Focus();
        await Ask([
            new BetaImageBlockParam { Source = new BetaBase64ImageSource { Data = Convert.ToBase64String(png), MediaType = MediaType.ImagePng } },
            new BetaTextBlockParam { Text = "Here is my screen right now. In one or two sentences, say what you see and offer to help." },
        ], "📷 Screenshot sent");
    }

    async Task Ask(List<BetaContentBlockParam> content, string label)
    {
        Append("You", UserColor, label);
        history.Add(new BetaUserMessageParam { Content = content });
        input.Enabled = false;
        status.Text = "Thinking…";
        try
        {
            BetaMessage resp;
            try { resp = await Send(); }
            // No key, or it was deleted or expired: ask for a new one and try once more.
            catch (AnthropicUnauthorizedException) when (AskForKey("Your API key is missing, expired or deleted.\nPaste a new one (platform.claude.com > API keys):") is { } key)
            {
                client = new() { ApiKey = key };
                resp = await Send();
            }
            history.Add(new BetaAssistantMessageParam { Content = resp.Content.Select(b => new BetaContentBlockParam(b.Json)).ToList() });
            var text = string.Join("\n", resp.Content.Select(b => b.Value).OfType<BetaTextBlock>().Select(t => t.Text));
            var advisorUsage = resp.Usage.Iterations?.Select(i => i.Value).OfType<BetaAdvisorMessageIterationUsage>().ToList() ?? [];
            // shortcut: a paused turn (stop reason pause_turn) is shown as-is instead of resumed; resume it if that shows up in practice.
            Append(advisorUsage.Count > 0 ? "Claude (asked Opus for help)" : "Claude", AiColor, text.Length > 0 ? text : $"(no answer, stop reason: {resp.StopReason})");
            var cost = Cost(resp.Usage.InputTokens, resp.Usage.OutputTokens)
                + advisorUsage.Sum(a => (a.InputTokens * AdvisorInputPrice + a.OutputTokens * AdvisorOutputPrice) / 1_000_000m);
            chatCost += cost;
            totalCost += cost;
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(TotalFile, totalCost.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex)
        {
            history.RemoveAt(history.Count - 1); // let the user retry without a dangling turn
            Append("Error", Color.IndianRed, ex.Message);
        }
        finally
        {
            status.Text = $"This chat: ${chatCost:0.000}   ·   All time: ${totalCost:0.000}";
            input.Enabled = true;
            input.Focus();
        }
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

    void Append(string who, Color color, string text)
    {
        log.SelectionStart = log.TextLength;
        log.SelectionFont = Bold;
        log.SelectionColor = color;
        log.AppendText(who + "\n");
        log.SelectionFont = Body;
        log.SelectionColor = TextColor;
        log.AppendText(text + "\n\n");
        log.ScrollToCaret();
    }

    // Saves the key the same place setx does, so future runs see it too.
    static string? AskForKey(string message)
    {
        var key = Microsoft.VisualBasic.Interaction.InputBox(message, "ScreenChat").Trim();
        if (key.Length == 0) return null; // cancelled
        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", key, EnvironmentVariableTarget.User);
        return key;
    }

    // Estimate from token counts; the Console's Usage page has the exact bill.
    public static decimal Cost(long inputTokens, long outputTokens) =>
        (inputTokens * InputPrice + outputTokens * OutputPrice) / 1_000_000m;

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
