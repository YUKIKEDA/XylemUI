using System.Runtime.InteropServices;

namespace XylemUI.WebView.Native;

/// <summary>
/// Calls of COM objects by vtable slot (design §5.0.6, 11). The slots are those of the C <c>Vtbl</c> structs of <c>WebView2.h</c> of
/// Microsoft.Web.WebView2 1.0.4402.50 (<see cref="WebView2"/>).
/// </summary>
internal static unsafe class Com
{
    /// <summary>The HRESULT of an interface an object does not have.</summary>
    public const int E_NOINTERFACE = unchecked((int)0x80004002);

    /// <summary>The IID of <c>IUnknown</c>.</summary>
    public static readonly Guid IID_IUnknown = new("00000000-0000-0000-C000-000000000046");

    /// <summary>Gets the function in a slot of an object's vtable.</summary>
    /// <param name="self">The object.</param>
    /// <param name="slot">The slot, counted from 0 (<c>QueryInterface</c>).</param>
    /// <returns>The function.</returns>
    public static void* Slot(void* self, int slot) => (*(void***)self)[slot];

    /// <summary>Takes a reference of an object.</summary>
    /// <param name="self">The object.</param>
    public static void AddRef(void* self) => _ = ((delegate* unmanaged<void*, uint>)Slot(self, 1))(self);

    /// <summary>Lets go of a reference of an object, when there is one.</summary>
    /// <param name="self">The object, or <see langword="null"/>.</param>
    public static void Release(void* self)
    {
        if (self != null)
        {
            _ = ((delegate* unmanaged<void*, uint>)Slot(self, 2))(self);
        }
    }

    /// <summary>Asks an object for another of its interfaces.</summary>
    /// <param name="self">The object.</param>
    /// <param name="iid">The interface's IID.</param>
    /// <returns>The interface, with a reference the caller lets go; <see langword="null"/> when the object does not have it.</returns>
    public static void* Query(void* self, in Guid iid)
    {
        void* result;
        Guid copy = iid;
        return ((delegate* unmanaged<void*, Guid*, void**, int>)Slot(self, 0))(self, &copy, &result) >= 0 ? result : null;
    }

    /// <summary>Throws when an HRESULT is a failure.</summary>
    /// <param name="hr">The HRESULT.</param>
    /// <param name="what">The call, for the message.</param>
    /// <exception cref="InvalidOperationException">The HRESULT is a failure; the inner exception is the HRESULT's.</exception>
    public static void Check(int hr, string what)
    {
        if (hr < 0)
        {
            throw Failure(hr, what);
        }
    }

    /// <summary>Makes the exception of a failed call, whose inner exception is the HRESULT's (<see cref="Marshal.GetExceptionForHR(int)"/>).</summary>
    /// <param name="hr">The HRESULT.</param>
    /// <param name="what">The call, for the message.</param>
    /// <returns>The exception.</returns>
    public static InvalidOperationException Failure(int hr, string what) => new($"{what} failed with 0x{hr:X8}.", Marshal.GetExceptionForHR(hr));

    /// <summary>Reads a string a getter returned, and frees it as the caller of WebView2 must (<c>CoTaskMemFree</c>).</summary>
    /// <param name="text">The string, or <see langword="null"/>.</param>
    /// <returns>The string; <see langword="null"/> for none.</returns>
    public static string? TakeString(char* text)
    {
        if (text == null)
        {
            return null;
        }

        try
        {
            return new string(text);
        }
        finally
        {
            Marshal.FreeCoTaskMem((nint)text);
        }
    }

    /// <summary>Calls a getter of a string.</summary>
    /// <param name="self">The object.</param>
    /// <param name="slot">The getter's slot.</param>
    /// <returns>The string; <see langword="null"/> when the getter failed or gave none.</returns>
    public static string? GetString(void* self, int slot)
    {
        char* text = null;
        return ((delegate* unmanaged<void*, char**, int>)Slot(self, slot))(self, &text) >= 0 ? TakeString(text) : null;
    }

    /// <summary>Calls a getter of a <c>BOOL</c>.</summary>
    /// <param name="self">The object.</param>
    /// <param name="slot">The getter's slot.</param>
    /// <returns>The value; <see langword="false"/> when the getter failed.</returns>
    public static bool GetBool(void* self, int slot)
    {
        int value = 0;
        return ((delegate* unmanaged<void*, int*, int>)Slot(self, slot))(self, &value) >= 0 && value != 0;
    }

    /// <summary>Calls a getter of a 32-bit integer or an enumeration.</summary>
    /// <param name="self">The object.</param>
    /// <param name="slot">The getter's slot.</param>
    /// <returns>The value; 0 when the getter failed.</returns>
    public static int GetInt(void* self, int slot)
    {
        int value = 0;
        return ((delegate* unmanaged<void*, int*, int>)Slot(self, slot))(self, &value) >= 0 ? value : 0;
    }

    /// <summary>Calls a setter of a <c>BOOL</c>.</summary>
    /// <param name="self">The object.</param>
    /// <param name="slot">The setter's slot.</param>
    /// <param name="value">The value.</param>
    /// <returns>An HRESULT.</returns>
    public static int PutBool(void* self, int slot, bool value) => ((delegate* unmanaged<void*, int, int>)Slot(self, slot))(self, value ? 1 : 0);

    /// <summary>Calls a setter of a 32-bit integer or an enumeration.</summary>
    /// <param name="self">The object.</param>
    /// <param name="slot">The setter's slot.</param>
    /// <param name="value">The value.</param>
    /// <returns>An HRESULT.</returns>
    public static int PutInt(void* self, int slot, int value) => ((delegate* unmanaged<void*, int, int>)Slot(self, slot))(self, value);

    /// <summary>Calls a method that takes a string.</summary>
    /// <param name="self">The object.</param>
    /// <param name="slot">The method's slot.</param>
    /// <param name="value">The string.</param>
    /// <returns>An HRESULT.</returns>
    public static int PutString(void* self, int slot, string value)
    {
        fixed (char* text = value)
        {
            return ((delegate* unmanaged<void*, char*, int>)Slot(self, slot))(self, text);
        }
    }

    /// <summary>Calls a method with no argument.</summary>
    /// <param name="self">The object.</param>
    /// <param name="slot">The method's slot.</param>
    /// <returns>An HRESULT.</returns>
    public static int Call(void* self, int slot) => ((delegate* unmanaged<void*, int>)Slot(self, slot))(self);

    /// <summary>Adds a handler to an event (<c>add_</c>), and lets go of the caller's reference of the handler.</summary>
    /// <param name="self">The object of the event.</param>
    /// <param name="slot">The <c>add_</c> method's slot.</param>
    /// <param name="handler">A handler of <see cref="ComHandler.Create"/>.</param>
    /// <param name="what">The event, for the message.</param>
    /// <exception cref="InvalidOperationException">WebView2 refused the handler.</exception>
    public static void AddHandler(void* self, int slot, void* handler, string what)
    {
        long token;
        int hr = ((delegate* unmanaged<void*, void*, long*, int>)Slot(self, slot))(self, handler, &token);
        Release(handler);
        Check(hr, what);
    }
}
