using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class BridgeWindow
{
    Button proceed, selectorButton, editorButton;
    Dac BoundOutput()
    {
        Settings s = model.Options;
        return new Dac { Id = s.Endpoint, Guid = s.EndpointGuid, Name = s.DeviceName };
    }

    // Before installation there is deliberately no implicit endpoint. Test
    // attachment only once the user selects one, then again before committing.
    void SetupChecks() { ChecksPage(Preflight.Check(null), false); }
    void DiagnosticChecks() { ChecksPage(Preflight.Check(BoundOutput()), true); }

    void CheckLine(Panel card, int top, string label, string result, bool? ok)
    {
        Caption(card, label, 14, top, 210, 28);
        string mark = ok == null ? "" : ok.Value ? "✓   " : "!   ";
        Caption(card, mark + result, 222, top, 243, 28, 14, true, false, true).ForeColor =
            ok == null ? subtle : ok.Value ? accent : StatusColor("muted", dark);
    }

    static string PeaceStatus(Preflight report)
    {
        if (!report.Installed) return "—";
        if (report.PeaceIncluded) return T("Include found", "Есть строка Include");
        return report.Peace ? T("Found", "Обнаружен") : T("Not detected", "Не обнаружен");
    }

    void ChecksPage(Preflight report, bool diagnostic)
    {
        bool ok = report.Installed && report.Valid && report.Writable;
        Action repeat = diagnostic ? (Action)DiagnosticChecks : SetupChecks;
        WizardHeader(T("Check Equalizer APO", "Проверка Equalizer APO"),
            diagnostic ? T("DIAGNOSTICS", "ДИАГНОСТИКА") : T("1 / 4    PREPARATION", "1 / 4    ПОДГОТОВКА"),
            diagnostic ? null : repeat);
        var card = Card(83, 198);
        string version = String.IsNullOrEmpty(report.Version) ? T("Found", "Обнаружен") : report.Version;
        CheckLine(card, 8, "Equalizer APO", report.Installed ? version : T("Not detected", "Не обнаружен"), report.Installed);
        CheckLine(card, 36, "config.txt", !report.Installed ? "—" :
            !report.Valid ? T("Check configuration", "Проверьте конфигурацию") :
            !report.Writable ? T("Write access required", "Нужны права записи") :
            T("Write permission found", "Есть права на запись"), report.Installed ? (bool?)ok : null);
        CheckLine(card, 64, T("Peace (optional)", "Peace (необязательно)"), PeaceStatus(report), null);
        CheckLine(card, 92, T("APO on this DAC", "APO на ЦАПе"),
            !report.Installed ? "—" : !diagnostic ? T("Check in step 2", "Проверим на шаге 2") :
            !report.TargetConnected ? T("DAC offline", "ЦАП отключён") :
            report.Attached ? T("Detected", "Обнаружен") : T("Check ", "Проверьте ") + report.SelectorName,
            diagnostic && report.Installed ? (bool?)(report.TargetConnected && report.Attached) : null);
        Add(card, new Panel { BackColor = edge }, 16, 124, 448, 1);
        Caption(card, report.Message, 14, 129, 452, 64, 13, true).ForeColor =
            (diagnostic ? report.Ready : ok) ? subtle : StatusColor("muted", dark);

        Command(body, T("Download APO ↗", "Скачать APO ↗"), 20, 294, 233, Program.DownloadApo, !report.Installed);
        Command(body, T("Setup guide", "Инструкция"), 267, 294, 233, Program.OpenGuide);
        selectorButton = Command(body, String.IsNullOrEmpty(report.SelectorName) ? "Device Selector" :
            report.SelectorName, 20, 338, 233, Preflight.OpenSelector);
        selectorButton.Enabled = report.SelectorAvailable;
        editorButton = Command(body, T("APO editor", "Редактор APO"), 267, 338, 233, Preflight.OpenEditor);
        editorButton.Enabled = report.EditorAvailable;
        Command(body, T("Backups", "Резервные копии"), 20, 382, 233, Preflight.OpenBackups)
            .Enabled = report.BackupAvailable;
        Command(body, T("Check again", "Проверить снова"), 267, 382, 233, repeat, report.Installed && !ok);

        Command(body, diagnostic ? T("Back", "Назад") : T("Cancel", "Отмена"), 20, 444, 148,
            diagnostic ? (Action)Diagnostics : LeaveWizard);
        proceed = Command(body, diagnostic ? T("Preview APO block", "Посмотреть блок APO") :
            T("Select DAC", "Выбрать ЦАП"), 228, 444, 272,
            diagnostic ? (Action)DiagnosticBlock : DevicePage, ok);
        proceed.Enabled = diagnostic || ok;
        EndPage();
    }

    void DiagnosticBlock() { BlockPage(Preflight.Check(BoundOutput()), true); }
    void PlannedBlock()
    {
        if (selected == null) { DevicePage(); return; }
        BlockPage(Preflight.Check(selected), false);
    }

    void BlockPage(Preflight report, bool diagnostic)
    {
        WizardHeader(diagnostic ? T("Expected APO block", "Ожидаемый блок APO") :
            T("What will change", "Что изменится в APO"),
            diagnostic ? T("DIAGNOSTICS", "ДИАГНОСТИКА") : T("3 / 4    PREVIEW", "3 / 4    ПРЕДПРОСМОТР"),
            diagnostic ? null : (Action)PlannedBlock);
        var card = Card(83, 203);
        Caption(card, "config.txt", 16, 8, 92, 26, 15, true);
        Caption(card, diagnostic ? model.Options.DeviceName : selected.Name, 112, 8, 352, 26, 13, true, true, true);
        var block = Add(card, new TextBox {
            Multiline = true, ReadOnly = true, Font = Face(14), ForeColor = ink, BackColor = paper,
            BorderStyle = BorderStyle.None, ScrollBars = ScrollBars.Vertical, WordWrap = true,
            AccessibleName = T("Expected Equalizer APO lines", "Ожидаемые строки Equalizer APO"),
            Text = String.IsNullOrWhiteSpace(report.Fragment) ?
                T("Preview unavailable. Check the APO configuration first.",
                  "Предпросмотр недоступен. Сначала проверьте конфигурацию APO.") : report.Fragment.TrimEnd()
        }, 19, 46, 445, 143);
        block.Select(0, 0);
        var notes = Card(296, 130);
        Caption(notes, "Peace", 16, 5, 107, 24, 13, true);
        Caption(notes, PeaceStatus(report), 129, 5, 335, 24, 13, true, true, true);
        var explanation = diagnostic ?
            T("These are the expected lines for the saved DAC. The editor shows the actual configuration. File checks cannot verify audible attenuation.",
              "Здесь показан образец для сохранённого ЦАПа. Текущую конфигурацию можно посмотреть в редакторе. Проверка файлов не подтверждает ослабление звука.") :
            T("Bridge saves a backup and adds or replaces this block. It writes the muted level to tempotec-volume.txt. Other blocks and Peace profiles are kept.",
              "Bridge сохранит копию и добавит или заменит этот блок. В tempotec-volume.txt будет записана тишина. Остальные блоки и профили Peace сохранятся.");
        Caption(notes, report.Ready ? explanation : report.Message, 16, 30, 448, 91, 14).ForeColor =
            report.Ready ? ink : StatusColor("muted", dark);

        Command(body, T("Back", "Назад"), 20, 444, 125, diagnostic ? (Action)Diagnostics : DevicePage);
        if (diagnostic) {
            Command(body, T("APO editor", "Редактор APO"), 155, 444, 151, Preflight.OpenEditor)
                .Enabled = report.EditorAvailable;
            Command(body, T("APO checks", "Проверка APO"), 316, 444, 184, DiagnosticChecks, true);
        } else {
            Command(body, T("Check again", "Повторить"), 155, 444, 142, PlannedBlock);
            proceed = Command(body, T("Review setup", "К подтверждению"), 307, 444, 193, Review, report.Ready);
            proceed.Enabled = report.Ready;
        }
        EndPage();
    }
}
