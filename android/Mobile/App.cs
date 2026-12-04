// NetMonitor (Android) – Avalonia-Anwendung: dunkles Fluent-Design, eine Ansicht (Shell) für Handy und Tablet.
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace NetMonitor;

public class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // Android kann die Activity neu erzeugen – die Shell (und damit eine laufende Messung) bleibt dabei erhalten.
        if (ApplicationLifetime is IActivityApplicationLifetime activity)
            activity.MainViewFactory = () => Shell.Instance ?? new Shell();
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single)
            single.MainView = Shell.Instance ?? new Shell();
        base.OnFrameworkInitializationCompleted();
    }
}
