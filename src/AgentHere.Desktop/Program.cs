using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var parsedArgs = LaunchArguments.Parse(args);

        if (parsedArgs.UnregisterExplorer)
        {
            AutoStartRegistration.Sync(false);
            var result = ExplorerIntegrationService.UnregisterAsync(keepCliAlias: false).GetAwaiter().GetResult();
            if (!result.Success)
            {
                AppLogStore.WriteLog(
                    "installer-unregister-error.log",
                    $"{result.ErrorCode}: {result.ErrorDetail}");
                return 1;
            }

            return 0;
        }

        if (parsedArgs.RegisterExplorer ||
            parsedArgs.RefreshExplorer ||
            parsedArgs.SyncCliAlias ||
            parsedArgs.EnableAutoStart)
        {
            if (parsedArgs.EnableAutoStart)
            {
                EnableAutoStartPreference();
            }

            if (parsedArgs.RegisterExplorer)
            {
                var hasExplicitMode = ExplorerIntegrationModeNames.TryParse(
                    parsedArgs.ExplorerMode,
                    out var explicitMode);
                var result = ExplorerIntegrationService.RepairAsync(
                    requestedMode: hasExplicitMode ? explicitMode : null,
                    allowInProcessPackageRemoval: true,
                    allowClassicFallback: !hasExplicitMode).GetAwaiter().GetResult();
                if (!result.Success)
                {
                    AppLogStore.WriteLog(
                        "installer-register-error.log",
                        $"{result.ErrorCode}: {result.ErrorDetail}");
                    return 1;
                }
            }
            else if (parsedArgs.RefreshExplorer)
            {
                var result = ExplorerIntegrationService.RefreshIfRegisteredAsync().GetAwaiter().GetResult();
                if (!result.Success)
                {
                    AppLogStore.WriteLog(
                        "installer-refresh-error.log",
                        $"{result.ErrorCode}: {result.ErrorDetail}");
                    return 1;
                }
            }
            else if (parsedArgs.SyncCliAlias)
            {
                try
                {
                    ExplorerIntegrationService.SyncCliAliasForCurrentDirectory();
                }
                catch (Exception exception)
                {
                    AppLogStore.WriteLog("installer-cli-alias-error.log", exception.ToString());
                    return 1;
                }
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
            if (!System.IO.File.Exists(store.SettingsPath) &&
                OnboardingStateStore.LoadCompletedState() is null)
            {
                OnboardingStateStore.MarkPending();
            }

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
