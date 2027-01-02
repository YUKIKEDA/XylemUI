namespace XylemUI.WebView;

/// <summary>
/// What a page asks to use (<see cref="WebPermissionRequest.Kind"/>): the values of WebView2's <c>COREWEBVIEW2_PERMISSION_KIND</c>
/// (<c>WebView2.h</c> 1.0.4402.50, line 2722), one for one (design §5.0.6, "導いた").
/// </summary>
public enum WebPermissionKind
{
    /// <summary>A permission WebView2 does not name.</summary>
    Unknown,

    /// <summary>The microphone.</summary>
    Microphone,

    /// <summary>The camera.</summary>
    Camera,

    /// <summary>The position of the device.</summary>
    Geolocation,

    /// <summary>Notifications of the page.</summary>
    Notifications,

    /// <summary>Other sensors, such as the accelerometer.</summary>
    OtherSensors,

    /// <summary>Reading the clipboard.</summary>
    ClipboardRead,

    /// <summary>Several downloads that start without the user's action.</summary>
    MultipleAutomaticDownloads,

    /// <summary>Reading and writing files the user picked.</summary>
    FileReadWrite,

    /// <summary>Playing sound without the user's action.</summary>
    Autoplay,

    /// <summary>The fonts installed on the device.</summary>
    LocalFonts,

    /// <summary>MIDI's system exclusive messages.</summary>
    MidiSystemExclusiveMessages,

    /// <summary>Placing windows on the screens.</summary>
    WindowManagement,

    /// <summary>Storage the browser does not clear by itself.</summary>
    PersistentStorage,

    /// <summary>Devices of the local network.</summary>
    LocalNetwork,

    /// <summary>Servers of the device itself (the loopback address).</summary>
    LoopbackNetwork,
}
