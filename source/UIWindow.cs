using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

internal sealed partial class BridgeWindow : Form
{
    const int Width96 = 520, Height96 = 500;
    readonly AppModel model;
    readonly Action changed;
    readonly Dictionary<int, Font> fonts = new Dictionary<int, Font>();
    readonly float scale;
    readonly Panel body;
    bool started, dark, busy;
    Color ink, subtle, accent, tint, paper, edge;
    Label state, hint, percent, gain, apo;
    Panel level;
    Button muteButton;
    string dashboardMode;

    public BridgeWindow(AppModel model, bool resident, Action changed)
    {
        this.model = model;
        this.changed = changed;
        Text = "TempoTec Volume Bridge" + (Setup.Portable ? " · Portable" : "");
        Icon = Program.Icon;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        using (Graphics canvas = CreateGraphics()) scale = canvas.DpiX / 96f;
        Font = Face(14);
        var area = Screen.FromControl(this).WorkingArea;
        ClientSize = new Size(Math.Min(U(Width96), area.Width - U(40)),
                              Math.Min(U(Height96), area.Height - U(56)));
        AutoScroll = true;
        body = new Panel { Size = new Size(U(Width96), U(Height96)) };
        Controls.Add(body);
        KeyDown += delegate(object sender, KeyEventArgs e) {
            if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Close(); }
        };
        FormClosing += delegate(object sender, FormClosingEventArgs e) {
            if (e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            if (busy) return;
            if (resident && model.Installed) {
                Program.SetLanguage(model.Options.Language);
                Hide();
                started = false;
                changed();
            }
            else Run(model.Quit);
        };
        Palette(model.Options.Dark);
    }

    public void Present()
    {
        if (!started) {
            started = true;
            if (model.ActiveInstall && model.Installed) Home(); else Devices();
        }
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    public void Run(Action operation)
    {
        if (busy || IsDisposed) return;
        busy = true;
        try {
            operation();
            if (!IsDisposed) changed();
        }
        catch (Exception ex) {
            if (Program.Demo) throw;
            if (IsDisposed) return;
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            UpdateStatus();
        }
        finally { busy = false; }
    }

    static string T(string en, string ru) { return Program.T(en, ru); }
    bool Ask(string text)
    {
        return MessageBox.Show(this, text, Text, MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    int U(int n) { return (int)Math.Round(scale * n); }
    Font Face(int size, bool bold = false)
    {
        int key = bold ? -size : size;
        Font font;
        if (!fonts.TryGetValue(key, out font)) {
            font = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            fonts.Add(key, font);
        }
        return font;
    }

    static Color C(int rgb) { return Color.FromArgb(unchecked((int)0xff000000) | rgb); }
    internal static Color StatusColor(string state, bool dark)
    {
        switch (state) {
            case "error": return C(dark ? 0xff9892 : 0xb02f35);
            case "muted":
            case "windows": return C(dark ? 0xffce81 : 0x91510c);
            case "active": return C(dark ? 0x65e5c4 : 0x086c5b);
            default: return C(dark ? 0xb1bec9 : 0x566776);
        }
    }

    void Palette(bool night)
    {
        dark = night;
        BackColor = body.BackColor = C(dark ? 0x141d25 : 0xf0f4f6);
        paper = C(dark ? 0x1e2c36 : 0xffffff);
        ink = C(dark ? 0xf2f7fa : 0x142937);
        subtle = C(dark ? 0xadc2ce : 0x4e6370);
        edge = C(dark ? 0x394954 : 0xd4e0e5);
        accent = StatusColor("active", dark);
        tint = C(dark ? 0x193e3e : 0xd9f3ea);
    }

    TControl Add<TControl>(Control parent, TControl item, int x, int y, int w, int h) where TControl : Control
    {
        item.SetBounds(U(x), U(y), U(w), U(h));
        parent.Controls.Add(item);
        return item;
    }

    Panel Card(int top, int height)
    {
        return Add(body, new Panel { BackColor = paper }, 20, top, 480, height);
    }

    Label Caption(Control parent, string text, int x, int y, int width, int height,
                  int size = 14, bool bold = false, bool quiet = false, bool right = false)
    {
        return Add(parent, new Label {
            Text = text, AutoEllipsis = true, UseMnemonic = false,
            ForeColor = quiet ? subtle : ink, Font = Face(size, bold),
            TextAlign = right ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft
        }, x, y, width, height);
    }

    sealed class CommandButton : Button
    {
        public Color DisabledFill, DisabledInk, Border;

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled || SystemInformation.HighContrast) { base.OnPaint(e); return; }
            // The default disabled text is almost black on a dark WinForms
            // background. Keep blocked actions legible in either palette.
            e.Graphics.Clear(DisabledFill);
            ControlPaint.DrawBorder(e.Graphics, ClientRectangle, Border, ButtonBorderStyle.Dashed);
            TextRenderer.DrawText(e.Graphics, "⊘  " + Text, Font, ClientRectangle, DisabledInk,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }

    Button Command(Control parent, string text, int x, int y, int width, Action action,
                   bool primary = false, int height = 36)
    {
        var b = new CommandButton {
            Text = text, UseMnemonic = false, FlatStyle = FlatStyle.Flat,
            BackColor = primary ? accent : paper, ForeColor = primary ? paper : ink,
            Font = Face(14, true), Cursor = Cursors.Hand, Border = edge,
            DisabledFill = BackColor, DisabledInk = dark ? C(0x899ca8) : C(0x677c88)
        };
        b.FlatAppearance.BorderSize = primary ? 0 : Math.Max(1, U(1));
        b.FlatAppearance.BorderColor = edge;
        b.FlatAppearance.MouseOverBackColor = primary ? C(dark ? 0x98f3d9 : 0x095347) : tint;
        b.Click += delegate { Run(action); };
        return Add(parent, b, x, y, width, height);
    }

    CheckBox Toggle(Control parent, string text, int x, int y, int width, bool value)
    {
        return Add(parent, new CheckBox {
            Text = text, ForeColor = ink, Checked = value, UseMnemonic = false,
            Cursor = Cursors.Hand, Font = Face(14)
        }, x, y, width, 30);
    }

    sealed class ChoiceBox : ComboBox
    {
        // Windows sometimes omits the selected text from WM_PRINTCLIENT on
        // hidden drop-downs. Use the same DrawItem handler as the live view.
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if ((m.Msg == 0x318 || m.Msg == 0x317) && m.WParam != IntPtr.Zero)
            {
                var area = new Rectangle(3, 3, Width - SystemInformation.VerticalScrollBarWidth - 6, Height - 6);
                using (Graphics canvas = Graphics.FromHdc(m.WParam))
                    OnDrawItem(new DrawItemEventArgs(canvas, Font, area, SelectedIndex, DrawItemState.ComboBoxEdit));
            }
        }
    }

    ComboBox Choice(Control parent, string name, int x, int y, int width, params string[] choices)
    {
        var box = new ChoiceBox {
            DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
            BackColor = BackColor, ForeColor = ink, Font = Face(15), AccessibleName = name,
            IntegralHeight = false, DropDownHeight = U(180), DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = U(23)
        };
        box.DrawItem += delegate(object sender, DrawItemEventArgs e) {
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var fill = new SolidBrush(selected ? accent : box.BackColor))
                e.Graphics.FillRectangle(fill, e.Bounds);
            var bounds = e.Bounds;
            bounds.Inflate(-U(4), 0);
            string value = e.Index < 0 ? T("Choose…", "Выберите…") : box.Items[e.Index].ToString();
            TextRenderer.DrawText(e.Graphics, value, box.Font, bounds, selected ? paper : ink,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                TextFormatFlags.VerticalCenter);
        };
        box.Items.AddRange(choices);
        return Add(parent, box, x, y, width, 30);
    }

    void BeginPage(int active)
    {
        body.SuspendLayout();
        state = null;
        dashboardMode = null;
        while (body.Controls.Count > 0) body.Controls[0].Dispose();
        AutoScrollPosition = Point.Empty;
        Palette(model.Options.Dark);
        if (active < 0) return;
        string[] tabs = { T("Overview", "Обзор"), T("Settings", "Настройки"), T("Diagnostics", "Диагностика") };
        Action[] pages = { Home, Preferences, Diagnostics };
        for (int i = 0; i < tabs.Length; i++) {
            var tab = Command(body, tabs[i], 20 + i * 160, 12, 160, pages[i], false, 38);
            tab.ForeColor = i == active ? accent : subtle;
            tab.FlatAppearance.BorderSize = 0;
            tab.BackColor = i == active ? tint : BackColor;
            if (i == active)
                Add(body, new Panel { BackColor = accent }, 20 + i * 160, 50, 160, 2);
        }
    }

    void EndPage() { body.ResumeLayout(true); }

    public string DisplayState { get { return !model.Running ? "stopped" : model.State; } }
    public string StateName
    {
        get {
            switch (DisplayState) {
                case "active": return T("Following Windows volume", "Громкость по шкале Windows");
                case "waiting": return T("Waiting for DAC", "Ожидание ЦАПа");
                case "muted": return T("Muted", "Звук выключен");
                case "windows": return T("Check Windows volume", "Проверьте громкость Windows");
                case "stopped": return T("Bridge stopped", "Управление остановлено");
                default: return T("Check connection", "Проверьте подключение");
            }
        }
    }

    public string GainText
    {
        get {
            var culture = System.Globalization.CultureInfo.GetCultureInfo(T("en-US", "ru-RU"));
            return model.Gain.ToString("0.00", culture).Replace("-", "−") + T(" dB", " дБ");
        }
    }

    string Mode
    {
        get {
            if (model.UpdateAvailable) return "update";
            if (model.State == "error" || (!model.ApoOK && model.State!="waiting")) return "repair";
            return model.Running ? "on" : "off";
        }
    }

    public void Home()
    {
        if (!model.ActiveInstall) { Devices(); return; }
        BeginPage(0);
        dashboardMode = Mode;
        var card = Card(66, 131);
        state = Caption(card, "", 18, 8, 295, 26, 14, true);
        apo = Caption(card, "", 307, 8, 155, 26, 13, true, true, true);
        Caption(card, model.Options.DeviceName, 18, 36, 321, 32, 19, true);
        Command(card, T("Select DAC", "Выбрать ЦАП"), 344, 36, 118, Devices, false, 33);
        hint = Caption(card, "", 18, 70, 444, 54, 13, false, true);

        var volume = Card(209, 157);
        Caption(volume, "Windows", 18, 10, 190, 22, 13, true, true);
        Caption(volume, T("APO gain", "Ослабление APO"), 270, 10, 192, 22, 13, true, true, true);
        percent = Caption(volume, "", 16, 29, 180, 47, 32, true);
        gain = Caption(volume, "", 202, 29, 260, 47, 28, true, false, true);
        var track = Add(volume, new Panel { BackColor = edge }, 18, 82, 444, 6);
        level = Add(track, new Panel { BackColor = accent }, 0, 0, 0, 6);
        var s = model.Options;
        Caption(volume, s.LimitEnabled ? T("Limit  ", "Предел  ") + s.Limit + "%" :
            T("No volume limit", "Без ограничения громкости"), 18, 101, 240, 40, 14, false, true);
        muteButton = Command(volume, "", 270, 104, 192, ToggleMute, true);
        Caption(body, T("ASIO and WASAPI exclusive may bypass Equalizer APO. Lower the DAC volume before playback.",
            "ASIO и WASAPI Exclusive могут обходить Equalizer APO. Перед воспроизведением убавьте громкость ЦАПа."),
            22, 370, 474, 62, 13, false, true);

        bool update = dashboardMode == "update", repair = dashboardMode == "repair";
        Command(body, update ? T("Update…", "Обновить…") : repair ? T("Repair APO…", "Восстановить APO…") :
                model.Running ? T("Disable…", "Остановить…") : T("Enable", "Включить"),
            20, 444, 220, delegate {
                if (update || repair) ExactInstall();
                else ChangePower();
            }, update || repair);
        Command(body, T("Exit and keep gain", "Выйти и сохранить уровень"), 252, 444, 248, model.Quit);
        EndPage();
        UpdateStatus();
    }

    public void UpdateStatus()
    {
        if (state == null || IsDisposed || !model.Installed) return;
        if (dashboardMode != Mode) { Home(); return; }
        string code = DisplayState;
        state.Text = "●   " + StateName;
        state.ForeColor = StatusColor(code, dark);
        apo.Text = model.ApoOK ? T("APO checked", "APO проверен") : T("Check APO", "Проверьте APO");
        apo.ForeColor = model.ApoOK ? accent : StatusColor("error", dark);
        hint.Text = model.Message;
        bool display = code == "active" || code == "muted";
        percent.Text = display ? model.Percent + "%" : "—";
        gain.Text = code == "active" ? GainText : code == "muted" ? T("Mute", "Тишина") : "—";
        level.Width = U(444) * (display ? Math.Max(0, Math.Min(100, model.Percent)) : 0) / 100;
        level.BackColor = StatusColor(code, dark);
        muteButton.Enabled = model.Running && code != "waiting";
        muteButton.Text = code == "muted" ? T("Resume sound…", "Включить звук…") : T("Mute DAC", "Заглушить ЦАП");
    }

    void ToggleMute()
    {
        if (DisplayState != "muted") { model.Mute(); return; }
        if (Ask(T("Stop playback and lower the physical volume first. Resume this DAC at the current Windows setting?",
                  "Остановите воспроизведение и убавьте аппаратную громкость. Включить ЦАП с текущим уровнем Windows?"))
            && DisplayState == "muted") model.Resume();
    }

    public void SwitchPower() { Run(ChangePower); }
    void ChangePower()
    {
        if (model.Running) {
            if (!Ask(T("Stop following Windows and remove startup? The last APO gain stays in effect.",
                       "Остановить управление и убрать автозапуск? Последнее ослабление APO сохранится."))) return;
            model.Disable();
        } else model.Enable();
        if (!IsDisposed) Home();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) {
            foreach (Font font in fonts.Values) font.Dispose();
            fonts.Clear();
        }
    }

    public void Preview(string folder)
    {
        if (!Program.Demo || Program.Root == null) throw new InvalidOperationException();
        started = true;
        var options = model.Options;
        string original = options.Language;
        bool night = options.Dark;
        // A hidden form also hides its children in WM_PRINT. Render the
        // detached panel so no desktop window or notification icon is needed.
        body.Parent = null;
        try {
            PreviewPages(folder);
            options.Language = "en";
            options.Dark = true;
            Program.SetLanguage("en");
            model.Poll();
            PreviewPages(Path.Combine(folder, "en-dark"));
        }
        finally {
            options.Language = original;
            options.Dark = night;
            Program.SetLanguage(original);
            model.Poll();
            body.Parent = this;
        }
        Home();
    }

    void PreviewPages(string folder)
    {
        Directory.CreateDirectory(folder);
        if (!model.Installed) {
            Devices();
            Snapshot(folder, "preflight");
            if (!proceed.Enabled) throw new InvalidOperationException("Ready fixture was blocked.");
            ChecksPage(new Preflight {
                Message = T("Install Equalizer APO and run this check again.",
                            "Установите Equalizer APO и повторите проверку.")
            }, false);
            if (proceed.Enabled || selectorButton.Enabled || editorButton.Enabled)
                throw new InvalidOperationException("Missing APO did not block setup.");
            Snapshot(folder, "missing-apo");
            var fixtures = Program.FakeDevices;
            try {
                Program.FakeDevices = new List<Dac>();
                DevicePage();
                if (selected != null || proceed.Enabled) throw new InvalidOperationException("No-DAC setup was allowed.");
            }
            finally { Program.FakeDevices = fixtures; }
            SetupChecks();
            proceed.PerformClick();
            if (!portable || startup || modeSelector.SelectedIndex != 0 || deviceSelector.SelectedIndex != -1)
                throw new InvalidOperationException("Unexpected first-run defaults");
            deviceSelector.SelectedIndex=0;
            Snapshot(folder,"portable");
            modeSelector.SelectedIndex=1;
            if(portable) throw new InvalidOperationException("Install mode not selected");
            Snapshot(folder,"install");
            modeSelector.SelectedIndex=0;
            proceed.PerformClick();
            if (!proceed.Enabled || selected == null) throw new InvalidOperationException("APO preview unavailable.");
            Snapshot(folder, "fragment");
            proceed.PerformClick(); Snapshot(folder,"confirm");
            return;
        }
        Home(); Snapshot(folder, "dashboard");
        Preferences(); Snapshot(folder, "settings");
        Diagnostics(); Snapshot(folder, "diagnostics");
        DiagnosticChecks(); Snapshot(folder, "checks");
        DiagnosticBlock(); Snapshot(folder, "block");
        Devices(); Snapshot(folder, "devices");
        var picker = deviceSelector;
        int initial = picker.SelectedIndex;
        if (selected == null || selected.Id != model.Options.Endpoint)
            throw new InvalidOperationException("The selected fixture DAC was lost.");
        picker.SelectedIndex = -1;
        if (selected != null) throw new InvalidOperationException("Stale DAC selection.");
        if (picker.Items.Count > 1) {
            picker.SelectedIndex = initial == 0 ? 1 : 0;
            if (selected == null || selected.Id == model.Options.Endpoint)
                throw new InvalidOperationException("The second fixture DAC was not selected.");
            Review(); Snapshot(folder, "switch");
            Devices();
        } else picker.SelectedIndex = initial;
        Review(); Snapshot(folder, "wizard");
    }

    void Snapshot(string folder, string name)
    {
        body.CreateControl();
        body.PerformLayout();
        using (var bitmap = new Bitmap(body.Width, body.Height)) {
            body.DrawToBitmap(bitmap, new Rectangle(0, 0, body.Width, body.Height));
            bitmap.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
        }
    }
}
