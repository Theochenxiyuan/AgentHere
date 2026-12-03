using AgentHere.Core.Config;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--register-explorer", StringComparer.OrdinalIgnoreCase))
        {
            if (args.Contains("--enable-autostart", StringComparer.OrdinalIgnoreCase))
            {
                EnableAutoStartPreference();
            }

            var result = ExplorerIntegrationService.RepairAsync().GetAwaiter().GetResult();
            if (!result.Success)
            {
                AppLogStore.WriteLog(
                    "installer-register-error.log",
                    $"{result.ErrorCode}: {result.ErrorDetail}");
                return 1;
            }

            return 0;
        }

        if (args.Contains("--unregister-explorer", StringComparer.OrdinalIgnoreCase))
        {
            AutoStartRegistration.Sync(false);
            var result = ExplorerIntegrationService.UnregisterAsync().GetAwaiter().GetResult();
            if (!result.Success)
            {
                AppLogStore.WriteLog(
                    "installer-unregister-error.log",
                    $"{result.ErrorCode}: {result.ErrorDetail}");
                return 1;
            }

            return 0;
        }

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }

    private static void EnableAutoStartPreference()
    {
        try
        {
            var store = new LauncherConfigStore();
            var snapshot = store.Load();
            if (!snapshot.Settings.AutoStart)
            {
                store.SaveSettings(snapshot.Settings with { AutoStart = true });
            }

            AutoStartRegistration.Sync(true);
        }
        catch (Exception exception)
        {
            AppLogStore.WriteLog("installer-autostart-error.log", exception.ToString());
        }
    }
}
