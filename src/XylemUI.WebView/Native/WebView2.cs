namespace XylemUI.WebView.Native;

/// <summary>
/// The IIDs and vtable slots of the WebView2 interfaces XylemUI calls (design §5.0.6, 11). Each is read from <c>WebView2.h</c> of
/// Microsoft.Web.WebView2 1.0.4402.50: the IID from its <c>IID_</c> constant, the slot from its place in the C <c>Vtbl</c> struct,
/// counted from 0 (<c>QueryInterface</c>). A later interface repeats the slots of the one it extends.
/// </summary>
internal static class WebView2
{
    /// <summary><c>ICoreWebView2</c>.</summary>
    public static class WebView
    {
        /// <summary>The slot of <c>get_Settings</c>.</summary>
        public const int GetSettings = 3;

        /// <summary>The slot of <c>get_Source</c>.</summary>
        public const int GetSource = 4;

        /// <summary>The slot of <c>Navigate</c>.</summary>
        public const int Navigate = 5;

        /// <summary>The slot of <c>NavigateToString</c>.</summary>
        public const int NavigateToString = 6;

        /// <summary>The slot of <c>add_NavigationStarting</c>.</summary>
        public const int AddNavigationStarting = 7;

        /// <summary>The slot of <c>add_SourceChanged</c>.</summary>
        public const int AddSourceChanged = 11;

        /// <summary>The slot of <c>add_HistoryChanged</c>.</summary>
        public const int AddHistoryChanged = 13;

        /// <summary>The slot of <c>add_NavigationCompleted</c>.</summary>
        public const int AddNavigationCompleted = 15;

        /// <summary>The slot of <c>add_PermissionRequested</c>.</summary>
        public const int AddPermissionRequested = 23;

        /// <summary>The slot of <c>add_ProcessFailed</c>.</summary>
        public const int AddProcessFailed = 25;

        /// <summary>The slot of <c>AddScriptToExecuteOnDocumentCreated</c>.</summary>
        public const int AddScriptToExecuteOnDocumentCreated = 27;

        /// <summary>The slot of <c>RemoveScriptToExecuteOnDocumentCreated</c>.</summary>
        public const int RemoveScriptToExecuteOnDocumentCreated = 28;

        /// <summary>The slot of <c>ExecuteScript</c>.</summary>
        public const int ExecuteScript = 29;

        /// <summary>The slot of <c>Reload</c>.</summary>
        public const int Reload = 31;

        /// <summary>The slot of <c>PostWebMessageAsJson</c>.</summary>
        public const int PostWebMessageAsJson = 32;

        /// <summary>The slot of <c>PostWebMessageAsString</c>.</summary>
        public const int PostWebMessageAsString = 33;

        /// <summary>The slot of <c>add_WebMessageReceived</c>.</summary>
        public const int AddWebMessageReceived = 34;

        /// <summary>The slot of <c>get_CanGoBack</c>.</summary>
        public const int GetCanGoBack = 38;

        /// <summary>The slot of <c>get_CanGoForward</c>.</summary>
        public const int GetCanGoForward = 39;

        /// <summary>The slot of <c>GoBack</c>.</summary>
        public const int GoBack = 40;

        /// <summary>The slot of <c>GoForward</c>.</summary>
        public const int GoForward = 41;

        /// <summary>The slot of <c>Stop</c>.</summary>
        public const int Stop = 43;

        /// <summary>The slot of <c>add_NewWindowRequested</c>.</summary>
        public const int AddNewWindowRequested = 44;

        /// <summary>The slot of <c>add_DocumentTitleChanged</c>.</summary>
        public const int AddDocumentTitleChanged = 46;

        /// <summary>The slot of <c>get_DocumentTitle</c>.</summary>
        public const int GetDocumentTitle = 48;
    }

    /// <summary><c>ICoreWebView2_4</c>.</summary>
    public static class WebView4
    {
        /// <summary>The slot of <c>add_DownloadStarting</c>.</summary>
        public const int AddDownloadStarting = 75;

        /// <summary>The IID of <c>Iid</c>.</summary>
        public static readonly Guid Iid = new("20d02d59-6df2-42dc-bd06-f98a694b1302");
    }

    /// <summary><c>ICoreWebView2Settings</c>.</summary>
    public static class Settings
    {
        /// <summary>The slot of <c>put_IsWebMessageEnabled</c>.</summary>
        public const int PutIsWebMessageEnabled = 6;

        /// <summary>The slot of <c>put_AreDevToolsEnabled</c>.</summary>
        public const int PutAreDevToolsEnabled = 12;

        /// <summary>The slot of <c>put_AreHostObjectsAllowed</c>.</summary>
        public const int PutAreHostObjectsAllowed = 16;
    }

    /// <summary><c>ICoreWebView2Controller</c> and <c>ICoreWebView2Controller2</c>.</summary>
    public static class Controller
    {
        /// <summary>The slot of <c>put_IsVisible</c>.</summary>
        public const int PutIsVisible = 4;

        /// <summary>The slot of <c>put_Bounds</c>.</summary>
        public const int PutBounds = 6;

        /// <summary>The slot of <c>put_ParentWindow</c>, after the focus and key events' slots (13 to 20) and <c>get_ParentWindow</c>.</summary>
        public const int PutParentWindow = 22;

        /// <summary>The slot of <c>get_ZoomFactor</c>.</summary>
        public const int GetZoomFactor = 7;

        /// <summary>The slot of <c>put_ZoomFactor</c>.</summary>
        public const int PutZoomFactor = 8;

        /// <summary>The slot of <c>add_ZoomFactorChanged</c>.</summary>
        public const int AddZoomFactorChanged = 9;

        /// <summary>The slot of <c>MoveFocus</c>.</summary>
        public const int MoveFocus = 12;

        /// <summary>The slot of <c>add_MoveFocusRequested</c>.</summary>
        public const int AddMoveFocusRequested = 13;

        /// <summary>The slot of <c>add_GotFocus</c>.</summary>
        public const int AddGotFocus = 15;

        /// <summary>The slot of <c>add_AcceleratorKeyPressed</c>.</summary>
        public const int AddAcceleratorKeyPressed = 19;

        /// <summary>The slot of <c>Close</c>.</summary>
        public const int Close = 24;

        /// <summary>The slot of <c>get_CoreWebView2</c>.</summary>
        public const int GetCoreWebView2 = 25;

        /// <summary>The slot of <c>put_DefaultBackgroundColor</c>.</summary>
        public const int PutDefaultBackgroundColor = 27;

        /// <summary>The IID of <c>Iid</c>.</summary>
        public static readonly Guid Iid = new("4d00c0d1-9434-4eb6-8078-8697a560334f");

        /// <summary>The IID of <c>Iid2</c>.</summary>
        public static readonly Guid Iid2 = new("c979903e-d4ca-4228-92eb-47ee3fa96eab");
    }

    /// <summary><c>ICoreWebView2CompositionController</c>.</summary>
    public static class CompositionController
    {
        /// <summary>The slot of <c>put_RootVisualTarget</c>.</summary>
        public const int PutRootVisualTarget = 4;

        /// <summary>The slot of <c>SendMouseInput</c>.</summary>
        public const int SendMouseInput = 5;

        /// <summary>The slot of <c>SendPointerInput</c>.</summary>
        public const int SendPointerInput = 6;

        /// <summary>The slot of <c>get_Cursor</c>.</summary>
        public const int GetCursor = 7;

        /// <summary>The slot of <c>add_CursorChanged</c>.</summary>
        public const int AddCursorChanged = 9;

        /// <summary>The slot of <c>DragEnter</c> (<c>ICoreWebView2CompositionController3</c>).</summary>
        public const int DragEnter = 12;

        /// <summary>The slot of <c>DragLeave</c>.</summary>
        public const int DragLeave = 13;

        /// <summary>The slot of <c>DragOver</c>.</summary>
        public const int DragOver = 14;

        /// <summary>The slot of <c>Drop</c>.</summary>
        public const int Drop = 15;

        /// <summary>The IID of <c>ICoreWebView2CompositionController3</c>, which takes a drag of the OS.</summary>
        public static readonly Guid Iid3 = new("9570570e-4d76-4361-9ee1-f04d0dbdfb1e");
    }

    /// <summary><c>ICoreWebView2PointerInfo</c>: the slots of its setters.</summary>
    public static class PointerInfo
    {
        /// <summary>The slot of <c>put_PointerKind</c>.</summary>
        public const int PutPointerKind = 4;

        /// <summary>The slot of <c>put_PointerId</c>.</summary>
        public const int PutPointerId = 6;

        /// <summary>The slot of <c>put_FrameId</c>.</summary>
        public const int PutFrameId = 8;

        /// <summary>The slot of <c>put_PointerFlags</c>.</summary>
        public const int PutPointerFlags = 10;

        /// <summary>The slot of <c>put_PixelLocation</c>.</summary>
        public const int PutPixelLocation = 16;

        /// <summary>The slot of <c>put_PixelLocationRaw</c>.</summary>
        public const int PutPixelLocationRaw = 20;

        /// <summary>The slot of <c>put_Time</c>.</summary>
        public const int PutTime = 24;

        /// <summary>The slot of <c>put_HistoryCount</c>.</summary>
        public const int PutHistoryCount = 26;

        /// <summary>The slot of <c>put_PerformanceCount</c>.</summary>
        public const int PutPerformanceCount = 32;

        /// <summary>The slot of <c>put_ButtonChangeKind</c>.</summary>
        public const int PutButtonChangeKind = 34;

        /// <summary>The slot of <c>put_PenFlags</c>.</summary>
        public const int PutPenFlags = 36;

        /// <summary>The slot of <c>put_PenMask</c>.</summary>
        public const int PutPenMask = 38;

        /// <summary>The slot of <c>put_PenPressure</c>.</summary>
        public const int PutPenPressure = 40;

        /// <summary>The slot of <c>put_PenRotation</c>.</summary>
        public const int PutPenRotation = 42;

        /// <summary>The slot of <c>put_PenTiltX</c>.</summary>
        public const int PutPenTiltX = 44;

        /// <summary>The slot of <c>put_PenTiltY</c>.</summary>
        public const int PutPenTiltY = 46;

        /// <summary>The slot of <c>put_TouchFlags</c>.</summary>
        public const int PutTouchFlags = 48;

        /// <summary>The slot of <c>put_TouchMask</c>.</summary>
        public const int PutTouchMask = 50;

        /// <summary>The slot of <c>put_TouchPressure</c>.</summary>
        public const int PutTouchPressure = 58;
    }

    /// <summary><c>ICoreWebView2Environment3</c>.</summary>
    public static class Environment3
    {
        /// <summary>The slot of <c>CreateCoreWebView2CompositionController</c>.</summary>
        public const int CreateCoreWebView2CompositionController = 9;

        /// <summary>The slot of <c>CreateCoreWebView2PointerInfo</c>.</summary>
        public const int CreateCoreWebView2PointerInfo = 10;

        /// <summary>The IID of <c>Iid</c>.</summary>
        public static readonly Guid Iid = new("80a22ae3-be7c-4ce2-afe1-5a50056cdeeb");
    }

    /// <summary><c>ICoreWebView2EnvironmentOptions</c>, which <see cref="EnvironmentOptions"/> makes.</summary>
    public static class Options
    {
        /// <summary>The IID of <c>Iid</c>.</summary>
        public static readonly Guid Iid = new("2fde08a8-1e9a-4766-8c05-95a9ceb9d1c5");
    }

    /// <summary>The arguments of the events.</summary>
    public static class Args
    {
        /// <summary>The slot of <c>NavigationStartingUri</c>.</summary>
        public const int NavigationStartingUri = 3;

        /// <summary>The slot of <c>NavigationStartingIsUserInitiated</c>.</summary>
        public const int NavigationStartingIsUserInitiated = 4;

        /// <summary>The slot of <c>NavigationStartingPutCancel</c>.</summary>
        public const int NavigationStartingPutCancel = 8;

        /// <summary>The slot of <c>NavigationCompletedIsSuccess</c>.</summary>
        public const int NavigationCompletedIsSuccess = 3;

        /// <summary>The slot of <c>NavigationCompletedWebErrorStatus</c>.</summary>
        public const int NavigationCompletedWebErrorStatus = 4;

        /// <summary>The slot of <c>NavigationCompletedHttpStatusCode</c>.</summary>
        public const int NavigationCompletedHttpStatusCode = 6;

        /// <summary>The slot of <c>ICoreWebView2MoveFocusRequestedEventArgs</c>'s <c>get_Reason</c>.</summary>
        public const int MoveFocusReason = 3;

        /// <summary>The slot of <c>ICoreWebView2MoveFocusRequestedEventArgs</c>'s <c>put_Handled</c>.</summary>
        public const int MoveFocusPutHandled = 5;

        /// <summary>The slot of <c>ICoreWebView2AcceleratorKeyPressedEventArgs</c>'s <c>get_KeyEventKind</c>.</summary>
        public const int KeyKind = 3;

        /// <summary>The slot of <c>ICoreWebView2AcceleratorKeyPressedEventArgs</c>'s <c>get_VirtualKey</c>.</summary>
        public const int KeyVirtualKey = 4;

        /// <summary>The slot of <c>ICoreWebView2AcceleratorKeyPressedEventArgs</c>'s <c>get_KeyEventLParam</c>.</summary>
        public const int KeyLParam = 5;

        /// <summary>The slot of <c>ICoreWebView2AcceleratorKeyPressedEventArgs</c>'s <c>put_Handled</c>.</summary>
        public const int KeyPutHandled = 8;

        /// <summary>The slot of <c>MessageSource</c>.</summary>
        public const int MessageSource = 3;

        /// <summary>The slot of <c>MessageAsJson</c>.</summary>
        public const int MessageAsJson = 4;

        /// <summary>The slot of <c>MessageTryGetAsString</c>.</summary>
        public const int MessageTryGetAsString = 5;

        /// <summary>The slot of <c>NewWindowUri</c>.</summary>
        public const int NewWindowUri = 3;

        /// <summary>The slot of <c>NewWindowPutHandled</c>.</summary>
        public const int NewWindowPutHandled = 6;

        /// <summary>The slot of <c>NewWindowIsUserInitiated</c>.</summary>
        public const int NewWindowIsUserInitiated = 8;

        /// <summary>The slot of <c>PermissionUri</c>.</summary>
        public const int PermissionUri = 3;

        /// <summary>The slot of <c>PermissionKind</c>.</summary>
        public const int PermissionKind = 4;

        /// <summary>The slot of <c>PermissionPutState</c>.</summary>
        public const int PermissionPutState = 7;

        /// <summary>The slot of <c>PermissionGetDeferral</c>.</summary>
        public const int PermissionGetDeferral = 8;

        /// <summary>The slot of <c>ProcessFailedKind</c>.</summary>
        public const int ProcessFailedKind = 3;

        /// <summary>The slot of <c>DownloadOperation</c>.</summary>
        public const int DownloadOperation = 3;

        /// <summary>The slot of <c>DownloadPutCancel</c>.</summary>
        public const int DownloadPutCancel = 5;

        /// <summary>The slot of <c>DownloadResultFilePath</c>.</summary>
        public const int DownloadResultFilePath = 6;

        /// <summary>The slot of <c>DownloadPutResultFilePath</c>.</summary>
        public const int DownloadPutResultFilePath = 7;

        /// <summary>The slot of <c>DownloadPutHandled</c>.</summary>
        public const int DownloadPutHandled = 9;

        /// <summary>The slot of <c>DownloadGetDeferral</c>.</summary>
        public const int DownloadGetDeferral = 10;

        /// <summary>The slot of <c>DownloadOperationUri</c>.</summary>
        public const int DownloadOperationUri = 9;

        /// <summary>The slot of <c>DeferralComplete</c>.</summary>
        public const int DeferralComplete = 3;

        /// <summary>The IID of <c>NavigationCompleted2</c>.</summary>
        public static readonly Guid NavigationCompleted2 = new("fdf8b738-ee1e-4db2-a329-8d7d7b74d792");
    }

    /// <summary>The handlers XylemUI makes (<see cref="ComHandler"/>).</summary>
    public static class Handlers
    {
        /// <summary>The IID of <c>EnvironmentCompleted</c>.</summary>
        public static readonly Guid EnvironmentCompleted = new("4e8a3389-c9d8-4bd2-b6b5-124fee6cc14d");

        /// <summary>The IID of <c>CompositionControllerCompleted</c>.</summary>
        public static readonly Guid CompositionControllerCompleted = new("02fab84b-1428-4fb7-ad45-1b2e64736184");

        /// <summary>The IID of <c>NavigationStarting</c>.</summary>
        public static readonly Guid NavigationStarting = new("9adbe429-f36d-432b-9ddc-f8881fbd76e3");

        /// <summary>The IID of <c>CursorChanged</c>.</summary>
        public static readonly Guid CursorChanged = new("9da43ccc-26e1-4dad-b56c-d8961c94c571");

        /// <summary>The IID of <c>MoveFocusRequested</c>.</summary>
        public static readonly Guid MoveFocusRequested = new("69035451-6dc7-4cb8-9bce-b2bd70ad289f");

        /// <summary>The IID of <c>FocusChanged</c>, the handler of <c>GotFocus</c> and <c>LostFocus</c>.</summary>
        public static readonly Guid FocusChanged = new("05ea24bd-6452-4926-9014-4b82b498135d");

        /// <summary>The IID of <c>AcceleratorKeyPressed</c>.</summary>
        public static readonly Guid AcceleratorKeyPressed = new("b29c7e28-fa79-41a8-8e44-65811c76dcb2");

        /// <summary>The IID of <c>NavigationCompleted</c>.</summary>
        public static readonly Guid NavigationCompleted = new("d33a35bf-1c49-4f98-93ab-006e0533fe1c");

        /// <summary>The IID of <c>SourceChanged</c>.</summary>
        public static readonly Guid SourceChanged = new("3c067f9f-5388-4772-8b48-79f7ef1ab37c");

        /// <summary>The IID of <c>HistoryChanged</c>.</summary>
        public static readonly Guid HistoryChanged = new("c79a420c-efd9-4058-9295-3e8b4bcab645");

        /// <summary>The IID of <c>DocumentTitleChanged</c>.</summary>
        public static readonly Guid DocumentTitleChanged = new("f5f2b923-953e-4042-9f95-f3a118e1afd4");

        /// <summary>The IID of <c>WebMessageReceived</c>.</summary>
        public static readonly Guid WebMessageReceived = new("57213f19-00e6-49fa-8e07-898ea01ecbd2");

        /// <summary>The IID of <c>NewWindowRequested</c>.</summary>
        public static readonly Guid NewWindowRequested = new("d4c185fe-c81c-4989-97af-2d3fa7ab5651");

        /// <summary>The IID of <c>PermissionRequested</c>.</summary>
        public static readonly Guid PermissionRequested = new("15e1c6a3-c72a-4df3-91d7-d097fbec6bfd");

        /// <summary>The IID of <c>ProcessFailed</c>.</summary>
        public static readonly Guid ProcessFailed = new("79e0aea4-990b-42d9-aa1d-0fcc2e5bc7f1");

        /// <summary>The IID of <c>DownloadStarting</c>.</summary>
        public static readonly Guid DownloadStarting = new("efedc989-c396-41ca-83f7-07f845a55724");

        /// <summary>The IID of <c>ZoomFactorChanged</c>.</summary>
        public static readonly Guid ZoomFactorChanged = new("b52d71d6-c4df-4543-a90c-64a3e60f38cb");

        /// <summary>The IID of <c>ExecuteScriptCompleted</c>.</summary>
        public static readonly Guid ExecuteScriptCompleted = new("49511172-cc67-4bca-9923-137112f4c4cc");

        /// <summary>The IID of <c>AddScriptCompleted</c>.</summary>
        public static readonly Guid AddScriptCompleted = new("b99369f3-9b11-47b5-bc6f-8e7895fcea17");
    }
}
