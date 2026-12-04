// NetMonitor (Android) – Router, Verbindungsart und Bildschirm über die Android-APIs
// (/proc/net/route und /sys/class/net sind für Apps ab Android 10 gesperrt).
using Android.Content;
using Android.Net;
using Android.Net.Wifi;
using Android.Views;
using Java.Net;

namespace NetMonitor;

class AndroidPlatform : IMobilePlatform
{
    readonly Context context;

    public AndroidPlatform(Context context) { this.context = context; }

    ConnectivityManager Connectivity => (ConnectivityManager)context.GetSystemService(Context.ConnectivityService);

    public string Gateway()
    {
        try
        {
            var cm = Connectivity;
            var net = cm?.ActiveNetwork;
            var props = net == null ? null : cm.GetLinkProperties(net);
            if (props == null) return null;
            foreach (var route in props.Routes)
                if (route.IsDefaultRoute && route.Gateway is Inet4Address gw && !gw.IsAnyLocalAddress)
                    return gw.HostAddress;
            // Manche Netze melden das Gateway nur über eine nicht-Standard-Route
            foreach (var route in props.Routes)
                if (route.HasGateway && route.Gateway is Inet4Address gw && !gw.IsAnyLocalAddress)
                    return gw.HostAddress;
        }
        catch { }
        return null;
    }

    public ConnInfo Connection()
    {
        var info = new ConnInfo();
        try
        {
            var cm = Connectivity;
            var net = cm?.ActiveNetwork;
            var caps = net == null ? null : cm.GetNetworkCapabilities(net);
            if (caps == null) return info;
            info.Adapter = cm.GetLinkProperties(net)?.InterfaceName ?? "";
            if (caps.HasTransport(TransportType.Vpn)) info.Kind = "VPN";
            else if (caps.HasTransport(TransportType.Ethernet)) info.Kind = "LAN";
            else if (caps.HasTransport(TransportType.Wifi)) info.Kind = "WLAN";
            else if (caps.HasTransport(TransportType.Cellular)) info.Kind = "MOBILE";

            if (info.Kind == "WLAN")
            {
                // Signalstärke und Frequenz brauchen keine Standortberechtigung (anders als der Netzwerkname).
                WifiInfo wifi = null;
                if (OperatingSystem.IsAndroidVersionAtLeast(29)) wifi = caps.TransportInfo as WifiInfo;
                if (wifi == null || wifi.Rssi <= -127)
                    wifi = ((WifiManager)context.ApplicationContext.GetSystemService(Context.WifiService))?.ConnectionInfo;
                if (wifi != null && wifi.Rssi > -127)
                {
                    info.Signal = Math.Clamp(2 * (wifi.Rssi + 100), 0, 100);
                    int f = wifi.Frequency;
                    info.Band = f >= 5925 ? "6 GHz" : f >= 4900 ? "5 GHz" : f >= 2400 ? "2,4 GHz" : "";
                    if (wifi.LinkSpeed > 0) info.LinkMbps = wifi.LinkSpeed;
                }
            }
        }
        catch { }
        return info;
    }

    public void KeepScreenOn(bool on)
    {
        var activity = MainActivity.Current;
        if (activity == null) return;
        activity.RunOnUiThread(() =>
        {
            if (on) activity.Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
            else activity.Window?.ClearFlags(WindowManagerFlags.KeepScreenOn);
        });
    }
}
