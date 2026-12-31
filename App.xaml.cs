using System.Configuration;
using System.Data;
using System.Windows;

namespace WeighDesktop;

public partial class App : Application
{
    public App()
    {
        System.IO.File.WriteAllText("C:\\Temp\\app_ctor.log", "App ctor called\n");
        AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
        {
            System.IO.File.WriteAllText("C:\\Temp\\wpf_error.log", $"Unhandled exception:\n{args.ExceptionObject}");
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        System.IO.File.WriteAllText("C:\\Temp\\wpf_startup.log", "OnStartup called\n");
        try
        {
            base.OnStartup(e);
            System.IO.File.WriteAllText("C:\\Temp\\wpf_startup.log", "OnStartup base complete\n");
        }
        catch (Exception ex)
        {
            System.IO.File.WriteAllText("C:\\Temp\\wpf_error.log", $"OnStartup error:\n{ex}");
            throw;
        }
    }
}
