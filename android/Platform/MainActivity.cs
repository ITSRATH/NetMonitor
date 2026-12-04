// NetMonitor (Android) – Einstieg: Application und Activity.
using Android.App;
using Android.Content.PM;
using Android.Runtime;
using Android.Views;
using Avalonia;
using Avalonia.Android;
using Avalonia.Media;

namespace NetMonitor;

[Application(Label = "NetMonitor", Icon = "@mipmap/ic_launcher", RoundIcon = "@mipmap/ic_launcher_round", AllowBackup = true)]
public class AndroidApp : AvaloniaAndroidApplication<App>
{
    protected AndroidApp(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer) { }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder)
            .WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" });

    public override void OnCreate()
    {
        Mobile.Platform = new AndroidPlatform(this);
        base.OnCreate();
    }
}

// Drehen, Größenänderung (Tablet-Fenster, Klapphandys) und Dunkelmodus werden selbst behandelt, damit eine laufende Messung nicht neu startet.
[Activity(Label = "NetMonitor", Theme = "@style/NetMonitorTheme", Icon = "@mipmap/ic_launcher", MainLauncher = true, Exported = true,
          LaunchMode = LaunchMode.SingleTask, WindowSoftInputMode = SoftInput.AdjustResize,
          ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode | ConfigChanges.ScreenLayout |
                                 ConfigChanges.SmallestScreenSize | ConfigChanges.Density | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden |
                                 ConfigChanges.Navigation | ConfigChanges.Locale | ConfigChanges.LayoutDirection)]
public class MainActivity : AvaloniaMainActivity
{
    public static MainActivity Current;

    protected override void OnCreate(Android.OS.Bundle savedInstanceState)
    {
        Current = this;
        base.OnCreate(savedInstanceState);
    }

    protected override void OnDestroy()
    {
        if (Current == this) Current = null;
        base.OnDestroy();
    }
}
