using System.Runtime.InteropServices;
using System.Text.Json;

// Carries out the mouse and keyboard actions Claude asks for while "Control" is on.
static class ScreenControl
{
    [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int X, Y; public int Data; public uint Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] struct KeyInput { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Explicit)] struct Either { [FieldOffset(0)] public MouseInput Mouse; [FieldOffset(0)] public KeyInput Key; }
    [StructLayout(LayoutKind.Sequential)] struct Input { public uint Type; public Either Data; }
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short VkKeyScan(char c);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    const uint LeftDown = 0x2, LeftUp = 0x4, RightDown = 0x8, RightUp = 0x10, Wheel = 0x800, WheelSideways = 0x1000;
    const uint Extended = 0x1, KeyUp = 0x2, Unicode = 0x4;

    // Claude's names for keys that differ from the C# Keys enum. Anything else (F5, Tab, Home...) is looked up there.
    static readonly Dictionary<string, Keys> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ctrl"] = Keys.ControlKey,
        ["control"] = Keys.ControlKey,
        ["shift"] = Keys.ShiftKey,
        ["alt"] = Keys.Menu,
        ["super"] = Keys.LWin,
        ["win"] = Keys.LWin,
        ["windows"] = Keys.LWin,
        ["cmd"] = Keys.LWin,
        ["meta"] = Keys.LWin,
        ["esc"] = Keys.Escape,
        ["backspace"] = Keys.Back,
        ["del"] = Keys.Delete,
        ["ins"] = Keys.Insert,
        ["page_up"] = Keys.PageUp,
        ["page_down"] = Keys.PageDown,
        ["prior"] = Keys.PageUp,
        ["next"] = Keys.PageDown,
        ["caps_lock"] = Keys.CapsLock,
        ["print"] = Keys.PrintScreen,
        ["menu"] = Keys.Apps,
        ["plus"] = Keys.Oemplus,
        ["equal"] = Keys.Oemplus,
        ["minus"] = Keys.OemMinus,
        ["comma"] = Keys.Oemcomma,
        ["period"] = Keys.OemPeriod,
    };

    // Runs one action. Returns a PNG for the two actions that look at the screen, null for the rest.
    public static async Task<byte[]?> Run(string action, IReadOnlyDictionary<string, JsonElement> input, Rectangle screen, CancellationToken stop)
    {
        string? text = input.TryGetValue("text", out var t) ? t.GetString() : null;
        void MoveTo(string name) { if (input.TryGetValue(name, out var c)) Move(ToScreen(c[0].GetDouble(), c[1].GetDouble(), screen)); }

        switch (action)
        {
            case "screenshot": return ScreenChat.Screenshot(screen);
            case "zoom":
                var r = input["region"];
                Point a = ToScreen(r[0].GetDouble(), r[1].GetDouble(), screen), b = ToScreen(r[2].GetDouble(), r[3].GetDouble(), screen);
                if (b.X <= a.X || b.Y <= a.Y) throw new ArgumentException("The zoom region is empty.");
                return ScreenChat.Screenshot(Rectangle.FromLTRB(a.X, a.Y, b.X, b.Y));
            case "left_click": MoveTo("coordinate"); Click(LeftDown, LeftUp, 1, text); break;
            case "double_click": MoveTo("coordinate"); Click(LeftDown, LeftUp, 2, text); break;
            case "triple_click": MoveTo("coordinate"); Click(LeftDown, LeftUp, 3, text); break;
            case "right_click": MoveTo("coordinate"); Click(RightDown, RightUp, 1, text); break;
            case "mouse_move": MoveTo("coordinate"); break;
            case "left_click_drag":
                var held = Combo(text);
                MoveTo("start_coordinate");
                Send([.. held.Select(k => Key(k, false)), Mouse(LeftDown)]);
                try
                {
                    await Task.Delay(100, stop); // apps ignore a drag that happens in a single instant
                    MoveTo("coordinate");
                    await Task.Delay(100, stop);
                }
                finally { Send([Mouse(LeftUp), .. held.Reverse().Select(k => Key(k, true))]); } // never leave the button stuck down
                break;
            case "scroll":
                MoveTo("coordinate");
                int notches = (int)Math.Clamp(input["scroll_amount"].GetDouble(), 0, 100) * 120;
                var mods = Combo(text);
                Send([.. mods.Select(k => Key(k, false)), input["scroll_direction"].GetString() switch
                {
                    "up" => Mouse(Wheel, notches),
                    "down" => Mouse(Wheel, -notches),
                    "left" => Mouse(WheelSideways, -notches),
                    "right" => Mouse(WheelSideways, notches),
                    var other => throw new ArgumentException($"Unknown scroll direction: {other}"),
                }, .. mods.Reverse().Select(k => Key(k, true))]);
                break;
            case "type":
                foreach (var part in (text ?? "").Replace("\r\n", "\n").Chunk(20))
                {
                    Send([.. part.SelectMany(Type)]);
                    await Task.Delay(20, stop); // lets slow apps keep up, and lets the stop hotkey interrupt long text
                }
                break;
            case "key":
                var keys = Combo(text);
                if (keys.Length == 0) throw new ArgumentException("No key given.");
                int times = input.TryGetValue("repeat", out var n) ? Math.Clamp(n.GetInt32(), 1, 100) : 1;
                for (int i = 0; i < times; i++)
                {
                    Send([.. keys.Select(k => Key(k, false)), .. keys.Reverse().Select(k => Key(k, true))]);
                    await Task.Delay(20, stop);
                }
                break;
            case "wait": await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(input["duration"].GetDouble(), 0, 30)), stop); break;
            default: throw new NotSupportedException($"This app can't do {action}.");
        }
        await Task.Delay(200, stop); // give the app a moment to react before the next action
        return null;
    }

    public static Screen FindScreen(int number) => number >= 1 && number <= Screen.AllScreens.Length
        ? Screen.AllScreens[number - 1]
        : throw new ArgumentException($"There is no screen {number}. The screens are 1 to {Screen.AllScreens.Length}.");

    public static string DescribeScreens(Screen start) =>
        $" The user has {Screen.AllScreens.Length} screens. You see and control one at a time, starting on screen {Number(start)}; use switch_screen to change. " +
        "New windows often open on another screen, so if something you opened isn't visible, look there before trying again. " +
        string.Join(" ", Screen.AllScreens.Select(s => $"Screen {Number(s)}: {s.Bounds.Width}x{s.Bounds.Height} with its top left corner at ({s.Bounds.X}, {s.Bounds.Y}){(s.Primary ? ", the main screen" : "")}."));

    // Without this Claude can't tell that the window it just opened landed on a screen it isn't looking at.
    public static string ActiveWindowNote(Screen looking)
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero) return "";
        var screen = Screen.FromHandle(window);
        return screen.Equals(looking) ? "" : $". The active window is on screen {Number(screen)}, but you are looking at screen {Number(looking)}.";
    }

    static int Number(Screen s) => Array.IndexOf(Screen.AllScreens, s) + 1;

    // Claude's coordinates are pixels in the shrunken screenshot; turn them back into real screen pixels.
    public static Point ToScreen(double x, double y, Rectangle screen)
    {
        var shot = ScreenChat.Fit(screen.Size);
        return new Point(
            screen.Left + (int)Math.Clamp(x * screen.Width / shot.Width, 0, screen.Width - 1),
            screen.Top + (int)Math.Clamp(y * screen.Height / shot.Height, 0, screen.Height - 1));
    }

    // "ctrl+shift+t" -> the three keys to press, in order.
    public static Keys[] Combo(string? text)
    {
        var parts = (text ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return [.. parts.SelectMany(p => Find(parts.Length > 1 ? p.ToLowerInvariant() : p))]; // "ctrl+S" means Ctrl+S, not Ctrl+Shift+S
    }

    static Keys[] Find(string name)
    {
        if (Names.TryGetValue(name, out var key)) return [key];
        if (name.Length == 1 && VkKeyScan(name[0]) is var scan and not -1)
            return (scan & 0x100) != 0 ? [Keys.ShiftKey, (Keys)(scan & 0xFF)] : [(Keys)(scan & 0xFF)]; // "?" needs Shift
        if (name.Length > 1 && !char.IsDigit(name[0]) && Enum.TryParse(name, true, out key)) return [key];
        throw new ArgumentException($"Unknown key: {name}");
    }

    static void Move(Point p)
    {
        if (!SetCursorPos(p.X, p.Y)) throw new InvalidOperationException("Windows blocked the mouse move.");
    }

    static void Click(uint down, uint up, int times, string? modifiers)
    {
        var held = Combo(modifiers);
        Send([.. held.Select(k => Key(k, false)),
              .. Enumerable.Range(0, times).SelectMany(_ => new[] { Mouse(down), Mouse(up) }),
              .. held.Reverse().Select(k => Key(k, true))]);
    }

    static Input[] Type(char c) => c switch
    {
        '\n' => [Key(Keys.Enter, false), Key(Keys.Enter, true)],
        '\t' => [Key(Keys.Tab, false), Key(Keys.Tab, true)],
        _ => [Letter(c, 0), Letter(c, KeyUp)],
    };

    static Input Letter(char c, uint flags) => new() { Type = 1, Data = new() { Key = new() { Scan = c, Flags = Unicode | flags } } };

    static Input Mouse(uint flags, int data = 0) => new() { Type = 0, Data = new() { Mouse = new() { Flags = flags, Data = data } } };

    static Input Key(Keys key, bool up)
    {
        bool extended = key is >= Keys.PageUp and <= Keys.Down or Keys.Insert or Keys.Delete or Keys.LWin or Keys.Apps;
        return new() { Type = 1, Data = new() { Key = new() { Vk = (ushort)key, Scan = (ushort)MapVirtualKey((uint)key, 0), Flags = (extended ? Extended : 0) | (up ? KeyUp : 0) } } };
    }

    static void Send(Input[] inputs)
    {
        if (inputs.Length > 0 && SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) != inputs.Length)
            throw new InvalidOperationException("Windows blocked the input. The app in front may be running as administrator.");
    }
}

// The "Claude is using your PC" bar at the top of the screen. Clicks pass through it, and it is left out of screenshots.
class ControlBar : Form
{
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);
    const uint WDA_EXCLUDEFROMCAPTURE = 0x11;

    public ControlBar(Screen screen, string text)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        BackColor = Color.FromArgb(59, 111, 212);
        Opacity = 0.95;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Controls.Add(new Label { Text = text, AutoSize = true, ForeColor = Color.White, Font = new Font("Segoe UI", 11), Padding = new Padding(16, 8, 16, 8) });
        Location = screen.WorkingArea.Location;
        Load += (_, _) => Left = screen.WorkingArea.Left + (screen.WorkingArea.Width - Width) / 2;
        HandleCreated += (_, _) => SetWindowDisplayAffinity(Handle, WDA_EXCLUDEFROMCAPTURE);
    }

    protected override bool ShowWithoutActivation => true; // don't steal focus from the app Claude is working in

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x8 | 0x20 | 0x80 | 0x08000000; // topmost, click-through, no Alt+Tab entry, never active
            return p;
        }
    }
}
