using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class BridgeWindow
{
    Settings pending;
    Dac selected;
    ComboBox deviceSelector;
    bool startup, portable;
    ComboBox modeSelector;

    public void Devices()
    {
        pending = model.Options.Clone();
        portable = !model.Installed || Setup.Portable;
        startup = model.Startup;
        selected = null;
        if (model.ActiveInstall && !model.UpdateAvailable) DevicePage();
        else SetupChecks();
    }

    void WizardHeader(string title, string step, Action translatedPage)
    {
        BeginPage(-1);
        Caption(body, step, 22, 14, 340, 24, 13, true, true);
        Caption(body, title, 20, 38, 480, 36, 22, true);
        if (translatedPage == null) return;
        Command(body, T("Русский", "English"), 394, 12, 106, delegate {
            pending.Language = T("ru", "en");
            Program.SetLanguage(pending.Language);
            translatedPage();
        }, false, 29);
    }

    void LeaveWizard()
    {
        Program.SetLanguage(model.Options.Language);
        if (model.ActiveInstall && model.Installed) Home();
        else model.Quit();
    }

    static string ShortId(Dac d)
    {
        string id = d.Guid.Trim('{', '}');
        return id.Length <= 8 ? id : id.Substring(0, 8);
    }

    // Only the stored ID may be preselected. Never act on the first result.
    void DevicePage()
    {
        selected = null;
        WizardHeader(T("Select a TempoTec output", "Выберите выход TempoTec"),
            T("2 / 4    DEVICE", "2 / 4    УСТРОЙСТВО"), DevicePage);
        var card = Card(87, 206);
        Caption(card, T("Connected and saved DACs", "Подключённые и сохранённые ЦАПы"),
            16, 11, 342, 30, 14, true);
        Command(card, T("Refresh", "Обновить"), 367, 11, 97, DevicePage, false, 30);
        var box = deviceSelector = Choice(card, T("Output", "Выход"), 16, 53, 448);
        var guid = Caption(card, "", 16, 85, 448, 32, 13, false, true);
        var readiness = Caption(card, "", 16, 118, 448, 77);
        if (!model.Installed) {
            var mode = Card(305, 121);
            Caption(mode, T("Mode", "Режим"), 16, 11, 94, 31, 14, true);
            modeSelector = Choice(mode, T("Mode", "Режим"), 112, 14, 350,
                T("Portable · this folder", "Portable · в этой папке"),
                T("Install for this user", "Установить для пользователя"));
            var detail = Caption(mode, "", 16, 45, 448, 68, 13, false, true);
            modeSelector.SelectedIndexChanged += delegate {
                portable = modeSelector.SelectedIndex == 0;
                detail.Text = portable
                    ? T("Keep this folder. BridgeData holds settings and backups beside the EXE. Startup is optional. Equalizer APO is required.",
                        "Не удаляйте папку. Настройки и копии хранятся в BridgeData рядом с EXE. Автозапуск по желанию. Нужен Equalizer APO.")
                    : T("Copy the app into LocalAppData and register it in Installed apps. Equalizer APO is required.",
                        "Программа будет скопирована в LocalAppData и появится в списке установленных приложений. Нужен Equalizer APO.");
            };
            modeSelector.SelectedIndex = portable ? 0 : 1;
        } else Caption(body, T("Equalizer APO is required. In Device Selector, enable it for the intended TempoTec output. Confirm the ID if two DACs have the same name.",
            "Нужен Equalizer APO. В его Device Selector включите нужный выход TempoTec. Если у двух ЦАПов совпадают названия, сверьте идентификатор."),
            22, 299, 475, 83, 14, false, true);
        if (model.Installed)
            Caption(body, T("Current ID   ", "Текущий ID   ") + model.Options.EndpointGuid, 22, 382, 475, 35, 13, true);
        Command(body, T("APO checks", "Проверка APO"), 20, 444, 152, SetupChecks);
        Command(body, T("Cancel", "Отмена"), 181, 444, 95, LeaveWizard);
        var next = proceed = Command(body, T("Preview APO block", "Посмотреть блок APO"), 285, 444, 215, PlannedBlock, true);
        next.Enabled = false;
        EndPage();

        List<Dac> choices;
        try { choices = new List<Dac>(model.Devices()); }
        catch (Exception ex) { readiness.Text = ex.Message; return; }
        int connected = choices.Count;
        foreach (Dac saved in pending.Saved)
            if (!choices.Exists(d => d.Id == saved.Id)) choices.Add(saved);
        int current = -1;
        for (int i = 0; i < choices.Count; ++i) {
            var d = choices[i];
            bool known = pending.Saved.Exists(s => s.Id == d.Id);
            string tag = i >= connected ? T("Offline", "Отключён") :
                known ? T("Saved", "Сохранён") : T("Available", "Доступен");
            box.Items.Add(tag + "  ·  " + ShortId(d) + "  ·  " + d.Name);
            if (d.Id == pending.Endpoint) current = i;
        }
        readiness.Text = connected > 0 ?
            T("Choose an output to check Equalizer APO.", "Выберите выход для проверки Equalizer APO.") :
            T("No compatible DAC found. Connect a Sonata BHD Pro and click Refresh.",
              "Совместимый ЦАП не найден. Подключите Sonata BHD Pro и нажмите «Обновить».");
        box.SelectedIndexChanged += delegate {
            int index = box.SelectedIndex;
            next.Enabled = false;
            selected = null;
            if (index < 0) return;
            Dac d = choices[index];
            guid.Text = "GUID   " + d.Guid;
            readiness.ForeColor = StatusColor("muted", dark);
            if (index >= connected) {
                readiness.Text = T("Saved DAC is offline. Reconnect it and refresh the list.",
                                   "Сохранённый ЦАП отключён. Подключите его и обновите список.");
                return;
            }
            try {
                if (!model.Attached(d)) {
                    readiness.Text = T("Equalizer APO was not detected on this output. Check Device Selector.",
                                       "На этом выходе не обнаружен Equalizer APO. Проверьте Device Selector.");
                    return;
                }
                selected = d;
                next.Enabled = true;
                readiness.ForeColor = accent;
                readiness.Text = T("●   Equalizer APO detected on this output", "●   На этом выходе обнаружен Equalizer APO");
            } catch (Exception ex) { readiness.Text = ex.Message; }
        };
        box.SelectedIndex = current;
    }

    void ExactInstall()
    {
        pending = model.Options.Clone();
        startup = model.Startup;
        portable = Setup.Portable;
        selected = model.Devices().Find(d => d.Id == pending.Endpoint);
        if (selected == null)
            throw new InvalidOperationException(T("Reconnect the selected DAC first.", "Сначала подключите выбранный ЦАП."));
        PlannedBlock();
    }

    void Review()
    {
        if (selected == null) return;
        bool switching = model.Installed && selected.Id != pending.Endpoint;
        string title = !model.Installed ? (portable ? T("Set up Portable", "Настройка Portable") : T("Install Volume Bridge", "Установка Volume Bridge")) :
            switching ? T("Switch output", "Смена выхода") :
            model.UpdateAvailable || !model.ActiveInstall ? T("Update Volume Bridge", "Обновление Volume Bridge") :
            T("Repair Volume Bridge", "Восстановление Volume Bridge");
        WizardHeader(title, T("4 / 4    CONFIRM", "4 / 4    ПОДТВЕРЖДЕНИЕ"), Review);
        var card = Card(87, 186);
        Caption(card, selected.Name, 16, 10, 448, 30, 17, true);
        Caption(card, selected.Guid, 16, 43, 448, 24, 13, false, true);
        var start = Toggle(card, T("Start with Windows", "Запускать с Windows"), 16, 78, 450, startup);
        var mute = Toggle(card, T("Keep muted after reconnecting", "Оставлять звук выключенным при подключении"),
            16, 110, 450, pending.MuteOnReconnect);
        var limit = Toggle(card, T("Volume limit", "Ограничить громкость"), 16, 142, 288, pending.LimitEnabled);
        var amount = PercentBox(card, limit, pending.Limit, 344, 144);
        var warning = Caption(body, switching ?
            T("Stop playback. The previous output will lose APO attenuation, even if it is offline. Lower its hardware volume before reconnecting. The new DAC will be muted.",
              "Остановите воспроизведение. Старый выход потеряет ослабление APO, даже если отключён. Убавьте аппаратную громкость до его возврата. Новый ЦАП будет заглушён.") :
            T("Stop playback and lower the physical volume. Setup will mute this DAC, save a backup and connect its volume file in Equalizer APO.",
              "Остановите воспроизведение и убавьте аппаратную громкость. Программа заглушит этот ЦАП, создаст резервную копию и подключит файл громкости в Equalizer APO."),
            22, 278, 476, 100, 14, true);
        warning.ForeColor = StatusColor("muted", dark);
        Caption(body, T("ASIO and WASAPI exclusive can bypass this control.",
                        "ASIO и WASAPI Exclusive могут обходить эту регулировку."),
            22, 379, 476, 40, 13, false, true);
        start.CheckedChanged += delegate { startup = start.Checked; };
        mute.CheckedChanged += delegate { pending.MuteOnReconnect = mute.Checked; };
        limit.CheckedChanged += delegate { pending.LimitEnabled = limit.Checked; };
        amount.ValueChanged += delegate { pending.Limit = (int)amount.Value; };
        Command(body, T("Back", "Назад"), 20, 444, 148, PlannedBlock);
        Command(body, !model.Installed ? (portable ? T("Mute and start", "Заглушить и запустить") : T("Mute and install", "Заглушить и установить")) :
            switching ? T("Mute and switch", "Заглушить и сменить ЦАП") : T("Mute and apply", "Заглушить и применить"),
            206, 444, 294, delegate {
                if (!Preflight.Check(selected).Ready) { PlannedBlock(); return; }
                model.Install(selected, pending.Clone(), startup, portable);
                if (!IsDisposed && model.ActiveInstall) Home();
            }, true);
        EndPage();
    }

    NumericUpDown PercentBox(Control panel, CheckBox enabled, int initial, int x, int y)
    {
        var box = Add(panel, new NumericUpDown {
            Minimum = 1, Maximum = 100, Value = initial, Enabled = enabled.Checked,
            AccessibleName = T("Volume limit, percent", "Ограничение громкости в процентах"),
            BorderStyle = BorderStyle.FixedSingle, BackColor = BackColor, ForeColor = ink, Font = Face(15)
        }, x, y, 85, 27);
        Caption(panel, "%", x + 94, y, 24, 26, 14, true);
        enabled.CheckedChanged += delegate { box.Enabled = enabled.Checked; };
        return box;
    }

    public void Preferences()
    {
        if (!model.ActiveInstall) { Devices(); return; }
        var s = model.Options.Clone();
        BeginPage(1);
        var card = Card(66, 236);
        var start = Toggle(card, T("Start with Windows", "Запускать с Windows"), 16, 8, 448, model.Startup);
        var mute = Toggle(card, T("Keep muted after reconnecting", "Оставлять звук выключенным при подключении"),
            16, 40, 448, s.MuteOnReconnect);
        var keys = Toggle(card, T("Mute DAC with Ctrl+Alt+M", "Заглушать ЦАП по Ctrl+Alt+M"), 16, 72, 448, s.Hotkey);
        var fade = Toggle(card, T("Fade in when resuming sound", "Плавно включать звук"), 16, 104, 448, s.Fade);
        var limit = Toggle(card, T("Volume limit", "Ограничить громкость"), 16, 138, 306, s.LimitEnabled);
        var amount = PercentBox(card, limit, s.Limit, 344, 140);
        string curveTitle = T("Volume curve", "Кривая громкости");
        Caption(card, curveTitle, 16, 184, 188, 31);
        var curve = Choice(card, curveTitle, 206, 187, 256,
            T("Normal   ·   40", "Обычная   ·   40"), T("Gentle   ·   30", "Пологая   ·   30"), T("Steep   ·   50", "Крутая   ·   50"));
        string[] curves = { "normal", "gentle", "steep" };
        curve.SelectedIndex = Array.IndexOf(curves, s.Curve);
        var view = Card(314, 105);
        var night = Toggle(view, T("Dark theme", "Тёмная тема"), 16, 8, 448, s.Dark);
        string languageTitle = T("Language", "Язык");
        Caption(view, languageTitle, 16, 55, 188, 31);
        var lang = Choice(view, languageTitle, 206, 58, 256, T("System", "Системный"), "Русский", "English");
        string[] languages = { "auto", "ru", "en" };
        lang.SelectedIndex = Array.IndexOf(languages, s.Language);
        Command(body, T("Cancel", "Отмена"), 20, 444, 150, Home);
        Command(body, T("Apply", "Применить"), 300, 444, 200, delegate {
            string newCurve = curves[curve.SelectedIndex];
            bool raise = s.LimitEnabled && (!limit.Checked || s.Limit < amount.Value) ||
                         (s.Curve != newCurve && (newCurve == "gentle" || s.Curve == "steep"));
            if ((raise || s.MuteOnReconnect && !mute.Checked) &&
                !Ask(T("Playback may become louder or resume automatically. Stop playback and lower the DAC volume before applying. Continue?",
                       "Звук может стать громче или включиться автоматически. Остановите воспроизведение и убавьте громкость ЦАПа. Продолжить?"))) return;
            s.MuteOnReconnect = mute.Checked;
            s.Fade = fade.Checked;
            s.Hotkey = keys.Checked;
            s.Dark = night.Checked;
            s.LimitEnabled = limit.Checked;
            s.Limit = (int)amount.Value;
            s.Language = languages[lang.SelectedIndex];
            s.Curve = newCurve;
            model.Save(s, start.Checked);
            Home();
        }, true);
        EndPage();
    }

    public void Diagnostics()
    {
        if (!model.ActiveInstall) { Devices(); return; }
        BeginPage(2);
        var card = Card(66, 225);
        Caption(card, "TempoTec Volume Bridge   v" + Program.Version, 16, 8, 448, 35, 17, true);
        var log = Add(card, new TextBox {
            Multiline = true, ReadOnly = true, BackColor = paper, ForeColor = ink,
            BorderStyle = BorderStyle.None, ScrollBars = ScrollBars.Vertical, Font = Face(13),
            AccessibleName = T("Diagnostics", "Диагностика")
        }, 16, 50, 448, 122);
        Action refresh = delegate { log.Text = model.Diagnostics(); log.Select(0, 0); log.ScrollToCaret(); };
        Command(card, T("Refresh", "Обновить"), 16, 180, 122, refresh, false, 32);
        Button copy = null;
        copy = Command(card, T("Copy diagnostics", "Копировать отчёт"), 236, 180, 228, delegate {
            if (!Program.Demo) Clipboard.SetText(model.Diagnostics());
            copy.Text = T("Copied", "Скопировано");
        }, false, 32);

        Command(body, T("APO checks and tools", "Проверка и утилиты APO"), 20, 301, 233, DiagnosticChecks);
        Command(body, T("Preview APO block", "Посмотреть блок APO"), 267, 301, 233, DiagnosticBlock);
        Command(body, T("Repair APO…", "Восстановить APO…"), 20, 345, 233, ExactInstall);
        Command(body, T("Open folder", "Открыть папку"), 267, 345, 233, model.OpenFolder);
        Command(body, T("Releases on GitHub ↗", "Обновления на GitHub ↗"), 20, 389, 233, model.Updates);
        Command(body, Setup.Portable ? T("Detach Portable…", "Отключить Portable…") :
            T("Uninstall…", "Удалить программу…"), 267, 389, 233, model.Uninstall);
        Caption(body, T("The report excludes paths and device IDs. File checks cannot prove that the audio stream passes through APO.",
            "В отчёте нет путей и ID устройств. Проверка файлов не подтверждает, что аудиопоток проходит через APO."),
            22, 430, 476, 60, 13, false, true);
        EndPage();
        refresh();
    }
}
