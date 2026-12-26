using System.Runtime.InteropServices;

namespace NativeViews;

/// <summary>
/// Raw COM and WinRT calls that TerraFX does not declare: the Windows.Graphics.Capture interfaces (vtable order from the
/// Windows SDK 10.0.26100.0 header winrt/windows.graphics.capture.h) and the activation functions of combase.dll.
/// </summary>
internal static unsafe partial class Native
{
    public const int S_OK = 0;
    public const int E_NOINTERFACE = unchecked((int)0x80004002);

    public static readonly Guid IID_IUnknown = new("00000000-0000-0000-C000-000000000046");
    public static readonly Guid IID_IGraphicsCaptureItemInterop = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
    public static readonly Guid IID_IGraphicsCaptureItem = new("79c3f95b-31f7-4ec2-a464-632ef5d30760");
    public static readonly Guid IID_IDirect3D11CaptureFramePoolStatics2 = new("589b103f-6bbc-5df5-a991-02e28b3b66d5");
    public static readonly Guid IID_IGraphicsCaptureSession3 = new("f2cdd966-22ae-5ea1-9596-3a289344c3be");
    public static readonly Guid IID_IDirect3DDxgiInterfaceAccess = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");

    /// <summary>Slot <paramref name="slot"/> of the vtable of <paramref name="self"/>.</summary>
    public static void* Slot(void* self, int slot) => (*(void***)self)[slot];

    public static uint Release(void* self) => self == null ? 0 : ((delegate* unmanaged<void*, uint>)Slot(self, 2))(self);

    public static int QueryInterface(void* self, Guid iid, void** result) =>
        ((delegate* unmanaged<void*, Guid*, void**, int>)Slot(self, 0))(self, &iid, result);

    public static void Check(int hr, string what)
    {
        if (hr < 0)
        {
            throw new InvalidOperationException($"{what} failed: 0x{hr:X8}");
        }
    }

    [LibraryImport("combase.dll")]
    public static partial int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)] string source, uint length, out nint hstring);

    [LibraryImport("combase.dll")]
    public static partial int WindowsDeleteString(nint hstring);

    [LibraryImport("combase.dll")]
    public static partial int RoGetActivationFactory(nint activatableClassId, Guid* iid, void** factory);

    [LibraryImport("d3d11.dll")]
    public static partial int CreateDirect3D11DeviceFromDXGIDevice(void* dxgiDevice, void** graphicsDevice);

    /// <summary>The activation factory of a WinRT class, as the interface <paramref name="iid"/>.</summary>
    public static void* Factory(string className, Guid iid)
    {
        Check(WindowsCreateString(className, (uint)className.Length, out nint name), "WindowsCreateString");
        try
        {
            void* factory;
            Check(RoGetActivationFactory(name, &iid, &factory), "RoGetActivationFactory " + className);
            return factory;
        }
        finally
        {
            _ = WindowsDeleteString(name);
        }
    }
}
