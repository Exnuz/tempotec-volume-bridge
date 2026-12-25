using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// The form and the tray share one model. Only the installed process stays in
// the notification area. A setup window must still be closable without a tray.
internal sealed class BridgeUI : ApplicationContext
{
    readonly AppModel model;
    readonly BridgeWindow window;
    readonly NotifyIcon tray;
    readonly ContextMenuStrip menu;
    ToolStripMenuItem status, mute, power, startup;
    Icon badge;
    string lastState, lastMenu;
    bool closed;

    public BridgeUI(AppModel model, bool show)
    {
        this.model = model;
        if (Program.Root == null && !Program.Demo && model.ActiveInstall)
        {
            menu = new ContextMenuStrip();
            tray = new NotifyIcon { ContextMenuStrip = menu };
            tray.MouseClick += delegate(object sender, MouseEventArgs e) {
                if (e.Button == MouseButtons.Left) Open();
            };
            tray.BalloonTipClicked += delegate { Open(); };
        }
        window = new BridgeWindow(model, tray != null, RefreshState);
        RefreshState();
        if (show) Open();
    }

    public void Open()
    {
        if (closed) return;
        window.Present();
    }

    static string T(string en, string ru) { return Program.T(en, ru); }

    void SetMenu()
    {
        while (menu.Items.Count > 0) {
            var entry = menu.Items[0];
            menu.Items.RemoveAt(0);
            entry.Dispose();
        }
        status = new ToolStripMenuItem { Enabled = false };
        menu.Items.Add(status);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(T("Open Volume Bridge", "Открыть Volume Bridge"), null, delegate { Open(); });
        mute = new ToolStripMenuItem(T("Mute DAC", "Заглушить ЦАП"), null, delegate { window.Run(model.Mute); });
        menu.Items.Add(mute);
        menu.Items.Add(T("Choose DAC…", "Выбрать ЦАП…"), null, delegate { Open(); window.Devices(); });
        menu.Items.Add(new ToolStripSeparator());
        startup = new ToolStripMenuItem(T("Start with Windows", "Запускать с Windows"), null, delegate {
            window.Run(delegate {
                model.Save(model.Options.Clone(), !model.Startup);
                window.Home();
            });
        });
        menu.Items.Add(startup);
        menu.Items.Add(T("Settings", "Настройки"), null, delegate { Open(); window.Preferences(); });
        menu.Items.Add(T("Diagnostics", "Диагностика"), null, delegate { Open(); window.Diagnostics(); });
        menu.Items.Add(T("Open folder", "Открыть папку"), null, delegate { window.Run(model.OpenFolder); });
        menu.Items.Add(new ToolStripSeparator());
        power = new ToolStripMenuItem("", null, delegate { window.SwitchPower(); });
        menu.Items.Add(power);
        menu.Items.Add(T("Exit and keep gain", "Выход с сохранением уровня"), null, delegate { window.Run(model.Quit); });
    }

    public void RefreshState()
    {
        if (closed) return;
        window.UpdateStatus();
        if (tray == null || !model.Installed) return;
        string state = window.DisplayState;
        string locale = T("en", "ru");
        if (locale != lastMenu) { SetMenu(); lastMenu = locale; }
        string line = window.StateName + (state == "active" ? "  " + model.Percent + "% · " + window.GainText : "");
        status.Text = line;
        mute.Enabled = model.Running && state != "waiting";
        mute.ShortcutKeyDisplayString = model.Options.Hotkey ? "Ctrl+Alt+M" : "";
        startup.Checked = model.Startup;
        power.Text = model.Running ? T("Disable and remove startup", "Остановить и убрать автозапуск") :
                                     T("Enable", "Включить");
        string tip = "TempoTec · " + line;
        tray.Text = tip.Substring(0, Math.Min(63, tip.Length));
        if (lastState == state) return;
        Icon next = StateIcon(state);
        tray.Icon = next;
        if (badge != null) badge.Dispose();
        badge = next;
        tray.Visible = true;
        lastState = state;
        if (state == "error" && !window.Visible)
            tray.ShowBalloonTip(6000, "TempoTec Volume Bridge",
                T("Check the DAC and Equalizer APO before playback.", "До воспроизведения проверьте ЦАП и Equalizer APO."),
                ToolTipIcon.Warning);
    }

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

    // Silhouettes remain distinct at 16 px and do not rely solely on colour.
    static Icon StateIcon(string state)
    {
        if (state == "active") return (Icon)Program.Icon.Clone();
        using (var bitmap = new Bitmap(32, 32))
        using (var g = Graphics.FromImage(bitmap))
        using (var fill = new SolidBrush(BridgeWindow.StatusColor(state, false)))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillEllipse(fill, 1, 1, 30, 30);
            if (state == "muted") {
                g.FillRectangle(Brushes.White, 9, 9, 5, 14);
                g.FillRectangle(Brushes.White, 18, 9, 5, 14);
            } else if (state == "error" || state == "windows") {
                g.FillRectangle(Brushes.White, 14, 6, 4, 12);
                g.FillEllipse(Brushes.White, 13, 20, 6, 6);
            } else if (state == "waiting") {
                for (int x = 6; x <= 22; x += 8) g.FillEllipse(Brushes.White, x, 14, 4, 4);
            } else g.FillRectangle(Brushes.White, 8, 14, 16, 4);
            IntPtr h = bitmap.GetHicon();
            try { return (Icon)Icon.FromHandle(h).Clone(); }
            finally { DestroyIcon(h); }
        }
    }

    public void Preview(string folder)
    {
        if (!Program.Demo || Program.Root == null) throw new InvalidOperationException();
        window.Preview(folder);
    }

    public void Shutdown()
    {
        if (closed) return;
        closed = true;
        if (tray != null) tray.Visible = false;
        window.Hide();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) {
            closed = true;
            if (tray != null) tray.Dispose();
            if (menu != null) menu.Dispose();
            if (badge != null) badge.Dispose();
            window.Dispose();
        }
        base.Dispose(disposing);
    }
}
