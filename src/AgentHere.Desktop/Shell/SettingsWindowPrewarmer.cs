using System.Windows.Threading;
using AgentHere.Desktop.UI;

namespace AgentHere.Desktop.Shell;

/// <summary>
/// Builds a throwaway settings window once the app is idle so the first real open skips XAML loading and JIT.
/// </summary>
internal static class SettingsWindowPrewarmer
{
    public static void Schedule(Dispatcher dispatcher, TimeSpan delay, Func<SettingsWindow?> createWindow)
    {
        var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle, dispatcher) { Interval = delay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                createWindow()?.PrewarmAndClose();
            }
            catch (Exception exception)
            {
                AppLogStore.WriteLog("settings-prewarm-error.log", exception.ToString());
            }
        };
        timer.Start();
    }
}
