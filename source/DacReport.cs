using System;
using System.Windows.Forms;

internal static class DacReport
{
    internal static string Snapshot(Dac selected)
    {
        try
        {
            using(var endpoint=new EndpointVolume(selected)) return endpoint.Inspect();
        }
        catch(Exception) { return "Endpoint unavailable\r\n"; }
    }

    internal static string Standalone()
    {
        var devices=Audio.Devices();
        if(devices.Count!=1) return Program.T(
            "Connect exactly one compatible Sonata BHD Pro and try again.",
            "Подключите ровно один совместимый Sonata BHD Pro и повторите проверку.");
        return "TempoTec Volume Bridge "+Program.Version+"\r\n"+Snapshot(devices[0])+
            Program.T("Reported settings only. No signal test.","Только показания Windows. Сигнал не измерялся.");
    }

    internal static void Show()
    {
        using(var form=new Form {
            Text=Program.T("DAC report","Отчёт о ЦАП")+" · Ctrl+A, Ctrl+C",
            Icon=Program.Icon, StartPosition=FormStartPosition.CenterScreen,
            ClientSize=new System.Drawing.Size(510,310), AutoScaleMode=AutoScaleMode.Font })
        {
            var report=new TextBox { Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,
                ScrollBars=ScrollBars.Vertical,Text=Standalone() };
            form.Controls.Add(report);
            if(!Program.Demo) form.ShowDialog();
        }
    }
}
