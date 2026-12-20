using System;
using System.Windows.Forms;
using PanelKit.Config;

namespace PanelKit;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // One instance only: several would fight over COM8/HID and lock the exe against rebuilds.
        using var single = new System.Threading.Mutex(true, "PanelKit.SingleInstance", out bool first);
        if (!first)
        {
            // "Reiniciar como administrador" starts the new instance before the old
            // one exits: wait for the handover instead of failing with the message.
            first = single.WaitOne(TimeSpan.FromSeconds(8));
            if (!first)
            {
                MessageBox.Show("ShiniPanDriver ya está abierto (mirá el ícono en la bandeja).", "ShiniPanDriver");
                return;
            }
        }
        try
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var configPath = GetConfigPath(args);
            var app = new TrayApp(configPath);
            app.Show();
            app.Activate();
            Application.Run(app);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.ToString(), "Error");
        }
    }

    private static string GetConfigPath(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "--config") return args[i + 1];
        return AppConfig.DefaultPath;
    }
}
