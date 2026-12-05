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
            System.IO.File.WriteAllText(@"C:\Users\erosd\AppData\Local\Temp\main_debug.txt", "Before TrayApp constructor: " + configPath);
            var app = new TrayApp(configPath);
            System.IO.File.WriteAllText(@"C:\Users\erosd\AppData\Local\Temp\main_debug.txt", "After TrayApp constructor");
            app.Show();
            app.Activate();
            System.IO.File.WriteAllText(@"C:\Users\erosd\AppData\Local\Temp\main_debug.txt", "Before Application.Run");
            Application.Run(app);
            System.IO.File.WriteAllText(@"C:\Users\erosd\AppData\Local\Temp\main_debug.txt", "After Application.Run");
        }
        catch (Exception ex)
        {
            System.IO.File.WriteAllText(@"C:\Users\erosd\AppData\Local\Temp\main_debug.txt", "EXCEPTION: " + ex.ToString());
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