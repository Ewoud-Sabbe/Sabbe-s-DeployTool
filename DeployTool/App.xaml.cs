using System.Windows;
using DeployTool.Core.Services;

namespace DeployTool;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Order: DEPLOYTOOL_ROOT, then a first command-line argument (e.g. a UNC share),
        // then the folder next to the app itself.
        var root = Environment.GetEnvironmentVariable(DeployRoot.EnvironmentVariable)
                   ?? e.Args.FirstOrDefault()
                   ?? DeployRoot.FindNextToApp(AppDomain.CurrentDomain.BaseDirectory);

        var window = new MainWindow(root);
        window.Show();
    }
}
