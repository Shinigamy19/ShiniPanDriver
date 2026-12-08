using System;
using System.Windows.Forms;
using PanelKit.Config;

namespace PanelKit;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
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