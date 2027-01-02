using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Platform.Windows;

/// <summary>
/// A window's UIA provider (design §4.4.1, "The shape of P02g"): AccessKit's Windows adapter, which the window gives its
/// <c>WM_GETOBJECT</c> and its keyboard focus. The first <c>WM_GETOBJECT</c> makes the tree's accessibility tree and hands AccessKit
/// all of it; then each frame hands it the nodes that changed. Until then neither tree is made. The nodes are written in AccessKit's
/// form: each node's transform is a move to its own origin in its parent's coordinates (plus the scroll offset, for a box that
/// scrolls), and its bounds are in its own coordinates, so that a move or a scroll changes that node alone; the window's node scales
/// by the window's DPI, as AccessKit takes physical pixels.
/// </summary>
internal sealed unsafe partial class Win32Accessibility : IAccessibilityBridge, IDisposable
{
    // The name of the toolkit the tree comes from, which UIA reads as its framework (UTF-8).
    private static ReadOnlySpan<byte> ToolkitName => "XylemUI"u8;

    // The id of the node that holds the window's own content (MakeContentNode), which no node of the tree has: they count
    // up from 1.
    private const ulong ContentId = ulong.MaxValue - 1;

    // The id of the window's node in an update that failed before the tree had one: no node of the tree has it (they count up
    // from 1).
    private const ulong FallbackRootId = ulong.MaxValue;

    // The window, or null for the tests with none, whose updates _taken gets in AccessKit's place.
    private readonly Win32Window? _window;
    private readonly Action<nint>? _taken;
    private readonly UiWindow _uiWindow;
    private readonly UiTree _tree;
    private readonly nint _id;
    private readonly List<AccessibilityNodeId> _pending = [];

    // The nodes AccessKit last had as expanded, and the node it last had as focused: an update that moves the focus and opens or
    // closes a node is handed in two (Push).
    private readonly HashSet<ulong> _expanded = [];
    private ulong _focus;
    private bool _holdExpanded;
    private nint _adapter;
    private ulong _rootId;
    private bool _activating;
    private bool _asked;
    private bool _whole;
    private byte[] _text = new byte[256];
    private ulong[] _children = new ulong[16];
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32Accessibility"/> class: the adapter of a window and its tree.
    /// </summary>
    /// <param name="window">The window, made and not yet destroyed.</param>
    /// <param name="uiWindow">The window's part of the tree.</param>
    public Win32Accessibility(Win32Window window, UiWindow uiWindow)
    {
        _window = window;
        _uiWindow = uiWindow;
        _tree = uiWindow.Tree;
        _id = NativeHandleTable.Register(this);
        byte focused = GetFocus() == window.Hwnd ? (byte)1 : (byte)0;
        _adapter = AccessKit.WindowsAdapterNew((nint)window.Hwnd, focused, &OnAction, (nint)window.Hwnd);
        window.ScaleChanged += OnScaleChanged;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Win32Accessibility"/> class with no window and no adapter, for the tests: the
    /// next <see cref="StartIfAsked"/> makes the trees.
    /// </summary>
    /// <param name="uiWindow">The window's part of the tree.</param>
    /// <param name="taken">What takes each update and frees it, at the moment the adapter's events of the update are raised.</param>
    internal Win32Accessibility(UiWindow uiWindow, Action<nint> taken)
    {
        _uiWindow = uiWindow;
        _tree = uiWindow.Tree;
        _taken = taken;
        _asked = true;
    }

    /// <summary>
    /// Gets the number of nodes the last update after the first handed AccessKit: the nodes that changed.
    /// </summary>
    internal int LastUpdateNodes { get; private set; }

    /// <summary>
    /// Gets or sets the window's input, which routes the clicks of assistive technology as a key's click on a button is routed.
    /// </summary>
    internal WindowInput? Input { get; set; }

    /// <summary>
    /// Answers the window's <c>WM_GETOBJECT</c>; the first that asks for the UIA provider makes the trees.
    /// </summary>
    /// <param name="wParam">The message's <c>wParam</c>.</param>
    /// <param name="lParam">The message's <c>lParam</c>.</param>
    /// <param name="result">The answer to return, when there is one.</param>
    /// <returns><see langword="true"/> when the adapter answered.</returns>
    public bool HandleGetObject(WPARAM wParam, LPARAM lParam, out LRESULT result)
    {
        result = 0;
        if (_adapter == 0)
        {
            return false;
        }

        // A tree that AccessKit has only as its placeholder, or that an update that failed left as one node, is given whole first:
        // outside AccessKit's handling of the message, which must not be entered again from inside it.
        StartIfAsked();
        if (_whole)
        {
            Push();
        }

        AccessKit.OptionalLresult answer = AccessKit.WindowsAdapterHandleWmGetObject(_adapter, (nuint)wParam, (nint)lParam, &OnActivate, _id);
        if (!answer.HasValue)
        {
            return false;
        }

        result = answer.Value;
        return true;
    }

    /// <summary>
    /// Makes the trees and hands AccessKit the whole tree when assistive technology asked for it before the tree had a root, which
    /// AccessKit then answered with a placeholder. The window calls it once its tree has a root.
    /// </summary>
    public void StartIfAsked()
    {
        if (_asked && HasTaker && !_uiWindow.Root.IsNone)
        {
            _asked = false;
            _ = StartTree();
            _whole = true;
            Push();
        }
    }

    /// <summary>
    /// Tells the adapter that the window took or lost the keyboard focus (<c>WM_SETFOCUS</c>, <c>WM_KILLFOCUS</c>).
    /// </summary>
    /// <param name="focused">Whether the window has the focus now.</param>
    public void WindowFocusChanged(bool focused)
    {
        if (_adapter != 0)
        {
            Raise(AccessKit.WindowsAdapterUpdateWindowFocusState(_adapter, focused ? (byte)1 : (byte)0));
        }
    }

    /// <inheritdoc/>
    public void NodesChanged(ReadOnlySpan<AccessibilityChange> changes)
    {
        // The activation hands AccessKit the whole tree that the start just made.
        if (_activating)
        {
            return;
        }

        AddPending(changes);
        Push();
    }

    /// <summary>
    /// Frees the adapter: assistive technology that asks the window again gets no provider.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _messageTimer?.Dispose();
        _window?.ScaleChanged -= OnScaleChanged;
        if (_uiWindow.HasAccessibilityTree && ReferenceEquals(_uiWindow.Accessibility.Bridge, this))
        {
            _uiWindow.Accessibility.Bridge = null;
        }

        if (_adapter != 0)
        {
            AccessKit.WindowsAdapterFree(_adapter);
            _adapter = 0;
        }

        // The requests posted and not yet delivered are freed: no action comes once the adapter is freed.
        if (_window is not null)
        {
            FreePostedActions(_window.Hwnd);
            NativeHandleTable.Release(_id);
        }
    }

    /// <summary>
    /// Frees the requests for actions posted to a window and not yet delivered (<see cref="Win32Window.WmAccessKitAction"/>).
    /// </summary>
    /// <param name="hwnd">The window.</param>
    internal static void FreePostedActions(HWND hwnd)
    {
        MSG message;
        while (PeekMessageW(&message, hwnd, Win32Window.WmAccessKitAction, Win32Window.WmAccessKitAction, (uint)PM.PM_REMOVE) != BOOL.FALSE)
        {
            AccessKit.ActionRequestFree(message.lParam);
        }
    }

    /// <summary>
    /// Carries out a request for an action on the UI thread, posted by <see cref="OnAction"/>, and frees it (design §4.4.1,
    /// "States and actions"). A request for a node no longer in the tree, or one the node does not take, does nothing.
    /// </summary>
    /// <param name="request">The request; it is freed whatever happens.</param>
    public void Perform(nint request)
    {
        try
        {
            Perform((AccessKit.ActionRequest*)request);
        }
        finally
        {
            AccessKit.ActionRequestFree(request);
        }
    }

    // AccessKit asks for the tree for the first time, on the window's thread, inside WM_GETOBJECT: the tree is made and given whole.
    // A null update tells AccessKit that the tree is not ready: it answers with a placeholder and does not call this again, so a
    // failure is recorded as a question, which the next WM_GETOBJECT answers with the whole tree (StartIfAsked).
    [UnmanagedCallersOnly]
    private static nint OnActivate(nint userData)
    {
        Win32Accessibility? self = null;
        try
        {
            return NativeHandleTable.TryResolve(userData, out self) ? self.Activate() : 0;
        }
        catch (Exception exception)
        {
            ErrorReporting.Report(exception, ExceptionSource.Window);
            if (self is not null)
            {
                self._asked = true;
            }

            return 0;
        }
    }

    // AccessKit asks for the update that NodesChanged gives it, only once it is active or has its placeholder. It must not return
    // null, and an update it cannot take ends the process in its Rust code: an update that fails is the tree's information and the
    // window's node alone, valid in either state, and the next update gives the whole tree again.
    [UnmanagedCallersOnly]
    private static nint OnUpdate(nint userData)
    {
        Win32Accessibility? self = null;
        try
        {
            return NativeHandleTable.TryResolve(userData, out self) ? self.MakeUpdate() : OneNodeTree(FallbackRootId);
        }
        catch (Exception exception)
        {
            ErrorReporting.Report(exception, ExceptionSource.Window);
            if (self is null)
            {
                return OneNodeTree(FallbackRootId);
            }

            self._whole = true;
            return OneNodeTree(self._rootId != 0 ? self._rootId : FallbackRootId);
        }
    }

    // A tree of the window's node alone, with its information: an update AccessKit takes whatever it had before.
    private static nint OneNodeTree(ulong root)
    {
        nint update = AccessKit.TreeUpdateWithCapacityAndFocus(1, root);
        AccessKit.TreeUpdateSetTreeInfo(update, AccessKit.TreeInfoNew(root));
        AccessKit.TreeUpdatePushNode(update, root, AccessKit.NodeNew(AccessKit.RoleWindow));
        return update;
    }

    // A request for an action, on the thread UIA calls on, which may not be the UI thread: the handle table has no lock, so the
    // request goes to the window's queue as it is (userData is the window), and the window procedure carries it out on the UI
    // thread. A request the window cannot take is freed here. Nothing here throws a managed exception.
    [UnmanagedCallersOnly]
    private static void OnAction(nint request, nint userData)
    {
        if (PostMessageW((HWND)userData, Win32Window.WmAccessKitAction, 0, request) == BOOL.FALSE)
        {
            AccessKit.ActionRequestFree(request);
        }
    }

    /// <summary>
    /// Returns whether AccessKit was last handed a node as expanded, for the tests.
    /// </summary>
    /// <param name="id">The node's id.</param>
    /// <returns><see langword="true"/> when it was.</returns>
    internal bool SentExpanded(AccessibilityNodeId id) => _expanded.Contains(id.Value);

    /// <summary>
    /// Returns AccessKit's role of a node (design §4.4.1, the table of roles); <see cref="AccessKit.RoleUnknown"/> for a role with no
    /// mapping, which only <see cref="SemanticsRole.None"/> is.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>The role.</returns>
    internal static byte RoleOf(AccessibilityNode node) =>
        node.TextPart switch
        {
            TextRunPart.Container or TextRunPart.Group => AccessKit.RoleGenericContainer,
            TextRunPart.Run => AccessKit.RoleTextRun,
            _ => RoleOfRole(node),
        };

    private static byte RoleOfRole(AccessibilityNode node) =>
        node.Role switch
        {
            SemanticsRole.Window => AccessKit.RoleWindow,
            SemanticsRole.Dialog => AccessKit.RoleDialog,
            SemanticsRole.Group => AccessKit.RoleGroup,
            SemanticsRole.Text => AccessKit.RoleLabel,
            SemanticsRole.Hyperlink => AccessKit.RoleLink,
            SemanticsRole.Image => AccessKit.RoleImage,
            SemanticsRole.Button => AccessKit.RoleButton,
            SemanticsRole.CheckBox => AccessKit.RoleCheckBox,
            SemanticsRole.RadioButton => AccessKit.RoleRadioButton,
            SemanticsRole.ComboBox when (node.States & AccessibilityStates.Editable) != 0 => AccessKit.RoleEditableComboBox,
            SemanticsRole.ComboBox => AccessKit.RoleComboBox,
            SemanticsRole.Edit when (node.States & AccessibilityStates.Password) != 0 => AccessKit.RolePasswordInput,
            SemanticsRole.Edit when (node.States & AccessibilityStates.Multiline) != 0 => AccessKit.RoleMultilineTextInput,
            SemanticsRole.Edit => AccessKit.RoleTextInput,
            SemanticsRole.List => AccessKit.RoleList,
            SemanticsRole.ListItem => AccessKit.RoleListItem,
            SemanticsRole.Menu => AccessKit.RoleMenu,
            SemanticsRole.MenuBar => AccessKit.RoleMenuBar,
            SemanticsRole.MenuItem => AccessKit.RoleMenuItem,
            SemanticsRole.Slider => AccessKit.RoleSlider,
            SemanticsRole.ProgressBar => AccessKit.RoleProgressIndicator,
            SemanticsRole.ScrollViewer => AccessKit.RoleScrollView,
            SemanticsRole.Tab => AccessKit.RoleTabList,
            SemanticsRole.TabItem => AccessKit.RoleTab,
            SemanticsRole.ToolTip => AccessKit.RoleTooltip,
            SemanticsRole.Separator => AccessKit.RoleSplitter,
            SemanticsRole.Navigation => AccessKit.RoleNavigation,
            SemanticsRole.TitleBar => AccessKit.RoleTitleBar,
            SemanticsRole.TabPanel => AccessKit.RoleTabPanel,
            SemanticsRole.Toolbar => AccessKit.RoleToolbar,
            SemanticsRole.Region => AccessKit.RoleRegion,
            SemanticsRole.Status => AccessKit.RoleStatus,
            SemanticsRole.Alert => AccessKit.RoleAlert,
            SemanticsRole.AlertDialog => AccessKit.RoleAlertDialog,
            SemanticsRole.Meter => AccessKit.RoleMeter,
            SemanticsRole.Switch => AccessKit.RoleSwitch,
            SemanticsRole.RadioGroup => AccessKit.RoleRadioGroup,
            SemanticsRole.SpinButton => AccessKit.RoleSpinButton,
            SemanticsRole.SearchBox => AccessKit.RoleSearchInput,
            SemanticsRole.ScrollBar => AccessKit.RoleScrollBar,
            SemanticsRole.MenuItemCheckBox => AccessKit.RoleMenuItemCheckBox,
            SemanticsRole.MenuItemRadio => AccessKit.RoleMenuItemRadio,
            SemanticsRole.ListBox => AccessKit.RoleListBox,
            SemanticsRole.ListBoxItem => AccessKit.RoleListBoxOption,
            SemanticsRole.Tree => AccessKit.RoleTree,
            SemanticsRole.TreeItem => AccessKit.RoleTreeItem,
            SemanticsRole.TreeGrid => AccessKit.RoleTreeGrid,
            SemanticsRole.Table => AccessKit.RoleTable,
            SemanticsRole.Grid => AccessKit.RoleGrid,
            SemanticsRole.Row => AccessKit.RoleRow,
            SemanticsRole.Cell => AccessKit.RoleCell,
            SemanticsRole.GridCell => AccessKit.RoleGridCell,
            SemanticsRole.ColumnHeader => AccessKit.RoleColumnHeader,
            SemanticsRole.RowHeader => AccessKit.RoleRowHeader,
            SemanticsRole.Heading => AccessKit.RoleHeading,
            SemanticsRole.Disclosure => AccessKit.RoleDisclosureTriangle,
            SemanticsRole.DateInput => AccessKit.RoleDateInput,
            SemanticsRole.TimeInput => AccessKit.RoleTimeInput,
            SemanticsRole.DateTimeInput => AccessKit.RoleDateTimeInput,
            SemanticsRole.Log => AccessKit.RoleLog,
            SemanticsRole.Feed => AccessKit.RoleFeed,
            SemanticsRole.Article => AccessKit.RoleArticle,
            SemanticsRole.Document => AccessKit.RoleDocument,
            SemanticsRole.Paragraph => AccessKit.RoleParagraph,
            SemanticsRole.Code => AccessKit.RoleCode,
            SemanticsRole.Figure => AccessKit.RoleFigure,
            SemanticsRole.Pane => AccessKit.RolePane,
            SemanticsRole.Blockquote => AccessKit.RoleBlockquote,
            SemanticsRole.RowGroup => AccessKit.RoleRowGroup,
            _ => AccessKit.RoleUnknown,
        };

    // Whether something takes the updates: the adapter, or a test.
    private bool HasTaker => _adapter != 0 || _taken is not null;

    // Hands the adapter the update, when it is active, and returns the events to raise for it.
    private nint HandUpdate() => _taken is null ? AccessKit.WindowsAdapterUpdateIfActive(_adapter, &OnUpdate, _id) : MakeUpdate();

    // Raises the events of an update. Clients may answer them before this returns: the window may get WM_GETOBJECT, or another message,
    // that comes back to Push.
    private void Raise(nint events)
    {
        if (_taken is { } taken)
        {
            taken(events);
        }
        else if (events != 0)
        {
            AccessKit.WindowsQueuedEventsRaise(events);
        }
    }

    // The window can be asked before its tree has a root: the Windows host opens it hidden and shows it only after the core mounts
    // it, but WM_GETOBJECT reaches a hidden window too, and Windows' own clients send it for the window's client area. The answer is
    // then that the tree is not ready, and AccessKit gives a placeholder; StartIfAsked hands it the whole tree once the root is there.
    private nint Activate()
    {
        if (_uiWindow.Root.IsNone)
        {
            _asked = true;
            return 0;
        }

        return MakeWholeTree(StartTree());
    }

    /// <summary>
    /// Makes the update that gives AccessKit the whole tree. The caller owns the update.
    /// </summary>
    /// <returns>The update.</returns>
    internal nint MakeWholeUpdate() => MakeWholeTree(_uiWindow.Accessibility.Root!);

    private void AddPending(ReadOnlySpan<AccessibilityChange> changes)
    {
        foreach (AccessibilityChange change in changes)
        {
            if (change.Kind != AccessibilityChangeKind.Removed)
            {
                _pending.Add(change.Id);
            }
            else
            {
                _ = _expanded.Remove(change.Id.Value);
            }
        }
    }

    private AccessibilityNode StartTree()
    {
        AccessibilityTree accessibility = _uiWindow.Accessibility;
        accessibility.Bridge = this;
        _activating = true;
        try
        {
            accessibility.Start();
        }
        finally
        {
            _activating = false;
        }

        return accessibility.Root!;
    }

    private nint MakeWholeTree(AccessibilityNode root)
    {
        AccessibilityTree accessibility = _uiWindow.Accessibility;
        _rootId = root.Id.Value;
        _focus = FocusId(accessibility, root);
        _expanded.Clear();
        nint update = AccessKit.TreeUpdateWithCapacityAndFocus(0, _focus);
        nint info = AccessKit.TreeInfoNew(_rootId);

        // The name is a constant in the image: its address does not move.
        fixed (byte* name = ToolkitName)
        {
            AccessKit.TreeInfoSetToolkitName(info, name, (nuint)ToolkitName.Length);
        }

        AccessKit.TreeUpdateSetTreeInfo(update, info);
        PushTree(update, root);
        PushMessageNodes(update);
        _pending.Clear();
        return update;
    }

    // Hands AccessKit the nodes that changed and the focus; AccessKit calls back for the update only while it is active. An update
    // that moves the focus and opens or closes a node goes in two: first the focus, with the node as it was, then the node opened or
    // closed. AccessKit raises a node's changes before the focus's in one update (accesskit_consumer 0.39.1's
    // `accesskit_consumer/src/tree.rs`, lines 640 to 672), and WinUI moves the focus into a flyout before the split button raises
    // its expand state (microsoft-ui-xaml `63a885f`, `dxaml/xcp/dxaml/lib/FlyoutBase_partial.cpp`, lines 2298 to 2317, and
    // `controls/dev/SplitButton/SplitButton.cpp`, lines 252 to 263): a screen reader hears the focus first, as in WinUI (design
    // §13.1, "SplitButton and ToggleSplitButton's a11y").
    private void Push()
    {
        if (HasTaker)
        {
            if (!_whole && FocusMovesAsOneOpens())
            {
                nint moved;
                _holdExpanded = true;
                try
                {
                    moved = HandUpdate();
                }
                finally
                {
                    _holdExpanded = false;
                }

                Raise(moved);
            }

            // Another Push can come in while events are raised (Raise). The nodes held back above are still pending, so it hands them
            // on with its own; the ones handed here are not, so its own are the only ones left for it.
            nint events = HandUpdate();
            _pending.Clear();
            Raise(events);
            return;
        }

        _pending.Clear();
    }

    // Whether the update moves the focus and changes whether a node is expanded.
    private bool FocusMovesAsOneOpens()
    {
        AccessibilityTree accessibility = _uiWindow.Accessibility;
        if (accessibility.Root is not { } root || FocusId(accessibility, root) == _focus)
        {
            return false;
        }

        foreach (AccessibilityNodeId id in _pending)
        {
            if (
                accessibility.Find(id) is { } node
                && (node.States & AccessibilityStates.Expandable) != 0
                && ((node.States & AccessibilityStates.Expanded) != 0) != _expanded.Contains(id.Value)
            )
            {
                return true;
            }
        }

        return false;
    }

    private nint MakeUpdate()
    {
        // The first update after a placeholder is the whole tree, with the tree's information.
        if (_whole)
        {
            _whole = false;
            return MakeWholeTree(_uiWindow.Accessibility.Root!);
        }

        if (_handsMessages)
        {
            return MakeMessagesUpdate();
        }

        AccessibilityTree accessibility = _uiWindow.Accessibility;
        AccessibilityNode? root = accessibility.Root;
        _focus = root is null ? 0 : FocusId(accessibility, root);
        nint update = AccessKit.TreeUpdateWithCapacityAndFocus((nuint)_pending.Count, _focus);
        int pushed = 0;
        foreach (AccessibilityNodeId id in _pending)
        {
            if (accessibility.Find(id) is { } node)
            {
                PushNode(update, node);
                pushed++;
            }
        }

        LastUpdateNodes = pushed;
        return update;
    }

    private static ulong FocusId(AccessibilityTree accessibility, AccessibilityNode root) => (accessibility.FocusNode() ?? root).Id.Value;

    private void PushTree(nint update, AccessibilityNode node)
    {
        PushNode(update, node);
        int count = node.SentCount;
        for (int i = 0; i < count; i++)
        {
            PushTree(update, node.SentAt(i));
        }
    }

    private void PushNode(nint update, AccessibilityNode node)
    {
        AccessKit.TreeUpdatePushNode(update, node.Id.Value, MakeSentNode(node));
        if (IsWindow(node))
        {
            AccessKit.TreeUpdatePushNode(update, ContentId, MakeContentNode(node));
        }
    }

    // The node that holds the window's own content, which a modal popup hides as one (design §4.4.1, "Behind a modal popup"). Its
    // role is one AccessKit leaves out, putting the children under the window's node. Hiding each child instead would have the live
    // regions among them read out again when the popup closes: the adapter raises LiveRegionChanged for a node that was hidden
    // itself (accesskit_windows 0.35.1's `adapters/windows/src/adapter.rs`, lines 313 to 326).
    private nint MakeContentNode(AccessibilityNode root)
    {
        nint made = AccessKit.NodeNew(AccessKit.RoleGenericContainer);
        if (_uiWindow.Accessibility.HidesContent)
        {
            AccessKit.NodeSetHidden(made);
        }

        SetChildren(made, root, _uiWindow.Accessibility.ContentCount);
        return made;
    }

    private bool IsWindow(AccessibilityNode node) => _uiWindow.HasAccessibilityTree && ReferenceEquals(node, _uiWindow.Accessibility.Root);

    // Makes the node an update hands AccessKit, and notes whether AccessKit has it as expanded; the first of an update handed in two
    // keeps the expanded state AccessKit had.
    private nint MakeSentNode(AccessibilityNode node)
    {
        nint made = MakeNode(node);
        if ((node.States & AccessibilityStates.Expandable) == 0)
        {
            _ = _expanded.Remove(node.Id.Value);
        }
        else if (_holdExpanded)
        {
            AccessKit.NodeSetExpanded(made, _expanded.Contains(node.Id.Value) ? (byte)1 : (byte)0);
        }
        else if ((node.States & AccessibilityStates.Expanded) != 0)
        {
            _ = _expanded.Add(node.Id.Value);
        }
        else
        {
            _ = _expanded.Remove(node.Id.Value);
        }

        return made;
    }

    /// <summary>
    /// Makes AccessKit's node of a node of the tree, which a tree update then owns, or the caller frees (the tests read it back).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>AccessKit's node.</returns>
    internal nint MakeNode(AccessibilityNode node)
    {
        nint made = AccessKit.NodeNew(RoleOf(node));

        // The name is read from its buffer, so that a name the tree built makes no string here (design §4.4.1, "The buffer of a
        // name").
        if (node.HasName)
        {
            SetText(made, node.NameText, TextProperty.Label);
        }

        SetText(made, node.Description, TextProperty.Description);

        // AccessKit names a Label (a Text node) by its value, not its label (accesskit_consumer 0.39.1's
        // `accesskit_consumer/src/node.rs`, lines 744 to 746, and accesskit_windows's `adapters/windows/src/node.rs`, lines 404 to
        // 413): a text's node gives its name as its value too.
        if (node.Role == SemanticsRole.Text && node.Value is null)
        {
            if (node.HasName)
            {
                SetText(made, node.NameText, TextProperty.Value);
            }
        }
        else if (node.Value is { } value && node.Role == SemanticsRole.Edit && (node.States & AccessibilityStates.Password) != 0)
        {
            SetPasswordValue(made, value);
        }
        else
        {
            SetText(made, node.Value, TextProperty.Value);
        }

        SetText(made, node.AutomationId, TextProperty.AuthorId);
        SetText(made, node.Placeholder, TextProperty.Placeholder);
        SetText(made, node.Url, TextProperty.Url);
        SetStates(made, node);
        if (node.Range is { } range)
        {
            AccessKit.NodeSetNumericValue(made, range.Value);
            AccessKit.NodeSetMinNumericValue(made, range.Minimum);
            AccessKit.NodeSetMaxNumericValue(made, range.Maximum);
        }

        // A node with none of the values row AX1 added has no side object and makes no call for them.
        if (node.More is { } more)
        {
            SetMore(made, more);

            // The adapter gives it to UIA as the LocalizedControlType (accesskit_windows 0.35.1's `adapters/windows/src/node.rs`,
            // lines 267 to 271): a rating's "Rating Slider" (design §13.1, "The selection group", "Rating").
            SetText(made, more.RoleDescription, TextProperty.RoleDescription);

            // Row AX4 (design §4.4.1, "The shape of AX4"): no adapter of the bundled AccessKit reads the keys yet.
            SetText(made, more.KeyboardShortcut, TextProperty.KeyboardShortcut);
        }

        if ((node.States & AccessibilityStates.ClipsChildren) != 0)
        {
            Size max = node.ScrollRange;
            AccessKit.NodeSetClipsChildren(made);
            AccessKit.NodeSetScrollX(made, -node.ChildOffset.X);
            AccessKit.NodeSetScrollXMin(made, 0);
            AccessKit.NodeSetScrollXMax(made, max.Width);
            AccessKit.NodeSetScrollY(made, -node.ChildOffset.Y);
            AccessKit.NodeSetScrollYMin(made, 0);
            AccessKit.NodeSetScrollYMax(made, max.Height);
        }

        if (node.PositionInSet >= 0)
        {
            AccessKit.NodeSetPositionInSet(made, (nuint)node.PositionInSet);
        }

        if (node.SizeOfSet >= 0)
        {
            AccessKit.NodeSetSizeOfSet(made, (nuint)node.SizeOfSet);
        }

        if (node.RowIndex >= 0)
        {
            AccessKit.NodeSetRowIndex(made, (nuint)node.RowIndex);
        }

        SetActions(made, node);
        SetPlace(made, node);
        if (IsWindow(node))
        {
            SetWindowChildren(made, node);
            return made;
        }

        if (_uiWindow.HasAccessibilityTree && _uiWindow.Accessibility.HidesItself(node))
        {
            AccessKit.NodeSetHidden(made);
        }

        SetChildren(made, node, node.Children.Count);
        SetTextRuns(made, node);
        return made;
    }

    // A text field's selection in its runs and the action that sets it, and a run's text, characters, words, and line (design §4.4.1,
    // "The shape P02g2 adds"). AccessKit copies each array before it returns.
    private static void SetTextRuns(nint made, AccessibilityNode node)
    {
        if (node.TextRuns is { } field)
        {
            TextRunSelection selection = field.Selection;
            AccessKit.NodeSetTextSelection(
                made,
                new AccessKit.TextSelection(
                    new AccessKit.TextPosition(selection.Anchor.Value, (nuint)selection.AnchorCharacter),
                    new AccessKit.TextPosition(selection.Focus.Value, (nuint)selection.FocusCharacter)
                )
            );
            AccessKit.NodeAddAction(made, AccessKit.ActionSetTextSelection);

            // The runs left to right take it from the field; the others have their own. Without it, AccessKit gives no boxes for their
            // characters and finds none at a point (accesskit_consumer's `text.rs`, lines 761 to 766 and 957 to 962).
            AccessKit.NodeSetTextDirection(made, AccessKit.TextDirectionLeftToRight);
            return;
        }

        if (node.TextPart != TextRunPart.Run || node.RunsOfField is not { } runs)
        {
            return;
        }

        TextRuns built = runs.Builder;
        int index = node.TextRunIndex;
        TextRuns.Run run = built[index];
        if (run.RightToLeft)
        {
            AccessKit.NodeSetTextDirection(made, AccessKit.TextDirectionRightToLeft);
        }

        ReadOnlySpan<byte> value = built.Value(run);
        ReadOnlySpan<byte> lengths = built.CharacterLengths(run);
        ReadOnlySpan<byte> words = built.WordStarts(run);
        ReadOnlySpan<float> positions = built.CharacterPositions(run);
        ReadOnlySpan<float> widths = built.CharacterWidths(run);

        // The references, not the spans, are pinned: an empty span pins to null, and Rust takes no null slice, also of no length; the
        // builder's spans all point into its buffers.
        fixed (byte* text = &MemoryMarshal.GetReference(value))
        {
            AccessKit.NodeSetValue(made, text, (nuint)value.Length);
        }

        fixed (byte* length = &MemoryMarshal.GetReference(lengths))
        {
            AccessKit.NodeSetCharacterLengths(made, (nuint)lengths.Length, length);
        }

        fixed (byte* word = &MemoryMarshal.GetReference(words))
        {
            AccessKit.NodeSetWordStarts(made, (nuint)words.Length, word);
        }

        // A password field's runs give no characters' places: their widths would tell the characters a shown text has. A line that has
        // not been on the screen has none.
        if (!built.Masked && run.Placed)
        {
            fixed (float* position = &MemoryMarshal.GetReference(positions))
            {
                AccessKit.NodeSetCharacterPositions(made, (nuint)positions.Length, position);
            }

            fixed (float* width = &MemoryMarshal.GetReference(widths))
            {
                AccessKit.NodeSetCharacterWidths(made, (nuint)widths.Length, width);
            }
        }

        if (run.ContinuesOnNext && index + 1 < runs.Nodes.Count)
        {
            AccessKit.NodeSetNextOnLine(made, runs.Nodes[index + 1].Id.Value);
        }

        if (index > 0 && built[index - 1].ContinuesOnNext)
        {
            AccessKit.NodeSetPreviousOnLine(made, runs.Nodes[index - 1].Id.Value);
        }
    }

    // The actions a node takes (design §4.4.1, "States and actions"): Focus for a node that takes the focus, Click for one with
    // a click handler of its own and for a link, ScrollIntoView for every node, and the scrolling a node can do now or has a handler
    // of (design §4.4.1, "The shape of AX4"), which only AccessKit's adapters of Android and iOS send yet. AccessKit's Windows adapter sends SetValue,
    // Expand, and Collapse without the node declaring them (accesskit_windows 0.35.1's `adapters/windows/src/node.rs`, lines 956
    // to 978 and 1349 to 1353): they are declared with the adapters of macOS and Linux, which read the declarations (rows P06 and
    // P04).
    private static void SetActions(nint made, AccessibilityNode node)
    {
        AccessibilityStates states = node.States;
        if ((states & AccessibilityStates.Focusable) != 0)
        {
            AccessKit.NodeAddAction(made, AccessKit.ActionFocus);
        }

        if ((states & AccessibilityStates.Clickable) != 0)
        {
            AccessKit.NodeAddAction(made, AccessKit.ActionClick);
        }

        AccessKit.NodeAddAction(made, AccessKit.ActionScrollIntoView);

        // One test for the nodes that do not scroll.
        const AccessibilityStates Scrolls =
            AccessibilityStates.ScrollsUp
            | AccessibilityStates.ScrollsDown
            | AccessibilityStates.ScrollsLeft
            | AccessibilityStates.ScrollsRight
            | AccessibilityStates.SetsScrollOffset;
        if ((states & Scrolls) != 0)
        {
            AddScrollActions(made, states);
        }
    }

    private static void AddScrollActions(nint made, AccessibilityStates states)
    {
        if ((states & AccessibilityStates.ScrollsUp) != 0)
        {
            AccessKit.NodeAddAction(made, AccessKit.ActionScrollUp);
        }

        if ((states & AccessibilityStates.ScrollsDown) != 0)
        {
            AccessKit.NodeAddAction(made, AccessKit.ActionScrollDown);
        }

        if ((states & AccessibilityStates.ScrollsLeft) != 0)
        {
            AccessKit.NodeAddAction(made, AccessKit.ActionScrollLeft);
        }

        if ((states & AccessibilityStates.ScrollsRight) != 0)
        {
            AccessKit.NodeAddAction(made, AccessKit.ActionScrollRight);
        }

        if ((states & AccessibilityStates.SetsScrollOffset) != 0)
        {
            AccessKit.NodeAddAction(made, AccessKit.ActionSetScrollOffset);
        }
    }

    // The values row AX1 added (design §4.4.1, "The shape AX1 adds"), of a node that has its side object.
    private static void SetMore(nint made, AccessibilityNodeMore more)
    {
        // A step of 0 is none: the adapter gives UIA the small step as the large one when the large one is none.
        if (more.Step > 0)
        {
            AccessKit.NodeSetNumericValueStep(made, more.Step);
        }

        if (more.LargeStep > 0)
        {
            AccessKit.NodeSetNumericValueJump(made, more.LargeStep);
        }

        // AccessKit counts the level from 0, and the adapter adds 1 for UIA's Level (design §4.4.1, "Level, place, and count").
        if (more.Level >= 0)
        {
            AccessKit.NodeSetLevel(made, (nuint)more.Level);
        }

        if (more.Live != SemanticsLive.Inherit)
        {
            AccessKit.NodeSetLive(made, (byte)(AccessKit.LiveOff + (more.Live - SemanticsLive.Off)));
        }

        if (more.Orientation != SemanticsOrientation.None)
        {
            AccessKit.NodeSetOrientation(made, (byte)(AccessKit.OrientationHorizontal + (more.Orientation - SemanticsOrientation.Horizontal)));
        }

        // AccessKit's False is None, which is not written (design §4.4.1, "Row exceptions").
        if (more.Current != SemanticsCurrent.None)
        {
            AccessKit.NodeSetAriaCurrent(made, (byte)(AccessKit.AriaCurrentTrue + (more.Current - SemanticsCurrent.True)));
        }

        if (more.Popup != SemanticsPopup.None)
        {
            AccessKit.NodeSetHasPopup(made, (byte)(AccessKit.HasPopupMenu + (more.Popup - SemanticsPopup.Menu)));
        }

        SetTable(made, more);
        SetRelations(made, more);
    }

    // A table's numbers, its sort, and the access key (design §4.4.1, "The shape of AX4"): the indices are from 0, as the tree holds
    // them; none is written for none. Only the sort reaches UIA yet, as AriaProperties' sort.
    private static void SetTable(nint made, AccessibilityNodeMore more)
    {
        if (more.ColumnIndex >= 0)
        {
            AccessKit.NodeSetColumnIndex(made, (nuint)more.ColumnIndex);
        }

        if (more.RowCount > 0)
        {
            AccessKit.NodeSetRowCount(made, (nuint)more.RowCount);
        }

        if (more.ColumnCount > 0)
        {
            AccessKit.NodeSetColumnCount(made, (nuint)more.ColumnCount);
        }

        if (more.RowSpan > 0)
        {
            AccessKit.NodeSetRowSpan(made, (nuint)more.RowSpan);
        }

        if (more.ColumnSpan > 0)
        {
            AccessKit.NodeSetColumnSpan(made, (nuint)more.ColumnSpan);
        }

        if (more.SortDirection != SemanticsSortDirection.None)
        {
            AccessKit.NodeSetSortDirection(made, (byte)(AccessKit.SortDirectionAscending + (more.SortDirection - SemanticsSortDirection.Ascending)));
        }

        // One character, in UTF-8 on the stack: a frame allocates nothing.
        if (more.AccessKey is { } key)
        {
            Span<byte> bytes = stackalloc byte[4];
            int length = Encoding.UTF8.GetBytes(new ReadOnlySpan<char>(in key), bytes);
            fixed (byte* text = bytes)
            {
                AccessKit.NodeSetAccessKey(made, text, (nuint)length);
            }
        }
    }

    // The relations, also for macOS and Linux (design §4.4.1, "Folding on Windows"): the Windows adapter reads only the controlled
    // nodes and the active descendant, and the tree folds the others into the name and the description.
    private static void SetRelations(nint made, AccessibilityNodeMore node)
    {
        if (node.LabelledBy is { } labels)
        {
            foreach (AccessibilityNodeId id in labels)
            {
                AccessKit.NodePushLabelledBy(made, id.Value);
            }
        }

        if (node.DescribedBy is { } descriptions)
        {
            foreach (AccessibilityNodeId id in descriptions)
            {
                AccessKit.NodePushDescribedBy(made, id.Value);
            }
        }

        if (node.Controls is { } controlled)
        {
            foreach (AccessibilityNodeId id in controlled)
            {
                AccessKit.NodePushControlled(made, id.Value);
            }
        }

        if (node.ErrorMessage.Value != 0)
        {
            AccessKit.NodeSetErrorMessage(made, node.ErrorMessage.Value);
        }

        if (node.ActiveDescendant.Value != 0)
        {
            AccessKit.NodeSetActiveDescendant(made, node.ActiveDescendant.Value);
        }
    }

    /// <summary>
    /// Carries out a request for an action that the caller owns and frees (<see cref="Perform(nint)"/> frees AccessKit's).
    /// </summary>
    /// <param name="request">The request.</param>
    internal void Perform(AccessKit.ActionRequest* request)
    {
        if (!_uiWindow.HasAccessibilityTree || _uiWindow.Accessibility.Find(new AccessibilityNodeId(request->TargetNode)) is not { } node)
        {
            return;
        }

        NodeHandle handle = node.Node;

        // Nothing reaches what is behind a modal popup (design §7.2, IsModal), also not a request made with a node read before.
        if (_uiWindow.Popups.IsBehindModal(handle))
        {
            return;
        }

        // A node a draw function added takes no action but ScrollIntoView, which shows the node that draws it.
        if (!_tree.Nodes.IsAlive(handle) || (node.ChildKey is not null && request->Action != AccessKit.ActionScrollIntoView))
        {
            return;
        }

        AccessibilityTree accessibility = _uiWindow.Accessibility;

        // The window's clock, which the pointer's and the keys' input carries: a click of assistive technology after a pointer's
        // click measures the interval on one clock.
        TimeSpan now = _window?.Now() ?? default;
        switch (request->Action)
        {
            case AccessKit.ActionClick when node.LinkIndex >= 0:
                Input?.ClickLinkFromOutside(handle, node.LinkIndex, now);
                break;
            case AccessKit.ActionClick
                when (node.States & (AccessibilityStates.Clickable | AccessibilityStates.Disabled)) == AccessibilityStates.Clickable:
                Input?.ClickFromKey(handle, now);
                break;
            case AccessKit.ActionFocus when node.LinkIndex >= 0:
                // The node of a link that takes the focus gives the focus to the link, not to the leaf's first (design §13.1,
                // "文書の表示", "読み上げのフォーカス").
                if (_tree.Nodes.GetRef(handle).Text?.Ranges is { IsLinkStop: true })
                {
                    _ = _uiWindow.Focus.FocusLink(handle, node.LinkIndex);
                }

                break;
            case AccessKit.ActionFocus:
                _ = _uiWindow.Focus.Focus(handle);
                break;
            case AccessKit.ActionExpand:
                accessibility.SetExpanded(node, open: true);
                break;
            case AccessKit.ActionCollapse:
                accessibility.SetExpanded(node, open: false);
                break;
            case AccessKit.ActionIncrement:
                accessibility.Increment(node);
                break;
            case AccessKit.ActionDecrement:
                accessibility.Decrement(node);
                break;
            case AccessKit.ActionScrollIntoView:
                accessibility.ScrollToRun(node);
                _uiWindow.Focus.BringIntoView(handle, link: node.LinkIndex);
                break;
            case AccessKit.ActionScrollUp:
                accessibility.Scroll(node, ScrollStep.LineUp, UnitOf(request), Input);
                break;
            case AccessKit.ActionScrollDown:
                accessibility.Scroll(node, ScrollStep.LineDown, UnitOf(request), Input);
                break;
            case AccessKit.ActionScrollLeft:
                accessibility.Scroll(node, ScrollStep.LineLeft, UnitOf(request), Input);
                break;
            case AccessKit.ActionScrollRight:
                accessibility.Scroll(node, ScrollStep.LineRight, UnitOf(request), Input);
                break;
            case AccessKit.ActionSetTextSelection when request->Data.HasValue != 0 && request->Data.Value.Tag == AccessKit.ActionDataSetTextSelection:
                AccessKit.TextSelection selection = request->Data.Value.Value.Selection;
                _ = accessibility.SelectText(
                    node,
                    new AccessibilityNodeId(selection.Anchor.Node),
                    (int)Math.Min(selection.Anchor.CharacterIndex, int.MaxValue),
                    new AccessibilityNodeId(selection.Focus.Node),
                    (int)Math.Min(selection.Focus.CharacterIndex, int.MaxValue)
                );
                break;
            case AccessKit.ActionSetScrollOffset when request->Data.HasValue != 0 && request->Data.Value.Tag == AccessKit.ActionDataSetScrollOffset:
                // The point is in the node's logical coordinates, as its scroll_x and scroll_y are written.
                accessibility.SetScrollOffset(node, new Vector2((float)request->Data.Value.Value.X, (float)request->Data.Value.Value.Y), Input);
                break;
            case AccessKit.ActionSetValue when request->Data.HasValue != 0 && request->Data.Value.Tag == AccessKit.ActionDataNumericValue:
                // UIA's RangeValue.SetValue (accesskit_windows 0.35.1's `adapters/windows/src/node.rs`, lines 1364 to 1368), which the
                // adapter sends whatever the node declares.
                accessibility.SetRangeValue(node, request->Data.Value.Value.Number);
                break;
            case AccessKit.ActionSetValue when request->Data.HasValue != 0 && request->Data.Value.Tag == AccessKit.ActionDataValue:
                if (TakesText(node) && (node.States & (AccessibilityStates.ReadOnly | AccessibilityStates.Disabled)) == 0)
                {
                    string value = Marshal.PtrToStringUTF8((nint)request->Data.Value.Value.Text) ?? string.Empty;
                    _ = _tree.SetAccessibilityValueFromOutside(handle, value);
                }

                break;
            default:
                break;
        }
    }

    // How far a scrolling request moves: an item when its data says so, else a page, also for a request with no data, which iOS's
    // adapter sends for its page-sized scroll (design §4.4.1, "The shape of AX4", question P3).
    private static SemanticsScrollUnit UnitOf(AccessKit.ActionRequest* request) =>
        request->Data.HasValue != 0
        && request->Data.Value.Tag == AccessKit.ActionDataScrollUnit
        && request->Data.Value.Value.ScrollUnit != AccessKit.ScrollUnitPage
            ? SemanticsScrollUnit.Item
            : SemanticsScrollUnit.Page;

    private static void SetStates(nint made, AccessibilityNode node)
    {
        AccessibilityStates states = node.States;
        if ((states & AccessibilityStates.Disabled) != 0)
        {
            AccessKit.NodeSetDisabled(made);
        }

        if ((states & AccessibilityStates.ReadOnly) != 0)
        {
            AccessKit.NodeSetReadOnly(made);
        }

        if ((states & AccessibilityStates.Required) != 0)
        {
            AccessKit.NodeSetRequired(made);
        }

        // The states row AX1 added: one test for a node with none of them.
        if (
            (states & (AccessibilityStates.Invalid | AccessibilityStates.Multiselectable | AccessibilityStates.Busy | AccessibilityStates.Modal)) != 0
        )
        {
            SetAddedStates(made, states);
        }

        // The roles that toggle are toggled either way, or the adapter gives them no Toggle (SelectionItem for the radio roles);
        // another role when it says it is checked, or that it can be (a toggle button that is off, design §13.1, "The state that
        // can be checked"), so that it has Toggle and not Invoke while it is off.
        bool toggles =
            (states & AccessibilityStates.Checkable) != 0
            || node.Role
                is SemanticsRole.CheckBox
                    or SemanticsRole.RadioButton
                    or SemanticsRole.Switch
                    or SemanticsRole.MenuItemCheckBox
                    or SemanticsRole.MenuItemRadio;
        if ((states & AccessibilityStates.Mixed) != 0)
        {
            AccessKit.NodeSetToggled(made, AccessKit.ToggledMixed);
        }
        else if ((states & AccessibilityStates.Checked) != 0)
        {
            AccessKit.NodeSetToggled(made, AccessKit.ToggledTrue);
        }
        else if (toggles)
        {
            AccessKit.NodeSetToggled(made, AccessKit.ToggledFalse);
        }

        if ((states & AccessibilityStates.Expandable) != 0)
        {
            AccessKit.NodeSetExpanded(made, (states & AccessibilityStates.Expanded) != 0 ? (byte)1 : (byte)0);
        }

        // An item that can be selected is selected or not, so that UIA gives it SelectionItem while it is not selected too; an item
        // of a list that selects nothing has no selected state, and no SelectionItem (design §4.4.1, "The state that can be
        // selected": WinUI's ListViewBase_Partial_Selection.cpp lines 599 to 607).
        if ((states & AccessibilityStates.Selected) != 0)
        {
            AccessKit.NodeSetSelected(made, 1);
        }
        else if ((states & AccessibilityStates.Selectable) != 0)
        {
            AccessKit.NodeSetSelected(made, 0);
        }
    }

    private static void SetAddedStates(nint made, AccessibilityStates states)
    {
        // Written for macOS and Linux: no adapter reads it (design §4.4.1, "Values no adapter reads"); on Windows the description
        // carries the error message.
        if ((states & AccessibilityStates.Invalid) != 0)
        {
            AccessKit.NodeSetInvalid(made, AccessKit.InvalidTrue);
        }

        if ((states & AccessibilityStates.Multiselectable) != 0)
        {
            AccessKit.NodeSetMultiselectable(made);
        }

        if ((states & AccessibilityStates.Busy) != 0)
        {
            AccessKit.NodeSetBusy(made);
        }

        if ((states & AccessibilityStates.Modal) != 0)
        {
            AccessKit.NodeSetModal(made);
        }
    }

    /// <summary>
    /// Whether the node's value is text that SetValue replaces: an edit, a search box, a date or time input, or a combo box the
    /// user types in (design §4.4.1, "The SetValue action").
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns>Whether SetValue writes its text.</returns>
    internal static bool TakesText(AccessibilityNode node) =>
        node.Role
            is SemanticsRole.Edit
                or SemanticsRole.SearchBox
                or SemanticsRole.DateInput
                or SemanticsRole.TimeInput
                or SemanticsRole.DateTimeInput
        || (node.Role == SemanticsRole.ComboBox && (node.States & AccessibilityStates.Editable) != 0);

    // The node's transform moves to its origin in its parent's coordinates, plus its children's offset (minus its scroll position),
    // and scales by a zoom, which also moves its own bounds: the bounds take the offset and the scale back. The window's node scales
    // by the window's DPI.
    private void SetPlace(nint made, AccessibilityNode node)
    {
        Rect bounds = node.Bounds;
        if (node.Parent is null)
        {
            double scale = _window?.ScaleFactor ?? 1;
            AccessKit.NodeSetTransform(made, new AccessKit.Affine(scale, 0, 0, scale, 0, 0));
            AccessKit.NodeSetBounds(made, new AccessKit.Rect(0, 0, bounds.Width, bounds.Height));
            return;
        }

        // A button of the window that a modal popup leaves is right under the window's node.
        if (KeptIndex(node) is >= 0 and int kept)
        {
            bounds = _uiWindow.Accessibility.KeptButtons[kept].Bounds;
        }

        // A box that zooms scales its children too (design §7, "Gestures"): its own bounds take the scale back.
        Vector2 offset = node.ChildOffset + node.ChildShift;
        double zoom = node.ChildScale;
        AccessKit.NodeSetTransform(made, new AccessKit.Affine(zoom, 0, 0, zoom, bounds.X + offset.X, bounds.Y + offset.Y));
        AccessKit.NodeSetBounds(
            made,
            new AccessKit.Rect(-offset.X / zoom, -offset.Y / zoom, (bounds.Width - offset.X) / zoom, (bounds.Height - offset.Y) / zoom)
        );
    }

    // The place of a node among the window's buttons that a modal popup leaves, or -1.
    private int KeptIndex(AccessibilityNode node)
    {
        if (_uiWindow.HasAccessibilityTree)
        {
            ReadOnlySpan<AccessibilityTree.KeptNode> kept = _uiWindow.Accessibility.KeptButtons;
            for (int i = 0; i < kept.Length; i++)
            {
                if (ReferenceEquals(kept[i].Node, node))
                {
                    return i;
                }
            }
        }

        return -1;
    }

    // The window's node holds the node of its own content, the window's buttons that a modal popup leaves, and the open popups' nodes.
    private void SetWindowChildren(nint made, AccessibilityNode root)
    {
        ReadOnlySpan<AccessibilityTree.KeptNode> kept = _uiWindow.Accessibility.KeptButtons;
        int content = _uiWindow.Accessibility.ContentCount;
        int count = 2 + kept.Length + root.Children.Count - content;
        GrowChildren(count);
        int at = 0;
        _children[at++] = ContentId;
        foreach (AccessibilityTree.KeptNode button in kept)
        {
            _children[at++] = button.Node.Id.Value;
        }

        for (int i = content; i < root.Children.Count; i++)
        {
            _children[at++] = root.Children[i].Id.Value;
        }

        _children[at] = MessagesId;
        fixed (ulong* ids = _children)
        {
            AccessKit.NodeSetChildren(made, (nuint)count, ids);
        }
    }

    private void GrowChildren(int count)
    {
        if (_children.Length < count)
        {
            _children = new ulong[Math.Max(count, _children.Length * 2)];
        }
    }

    // Gives a node of AccessKit the first children of a node, and all it holds besides its children.
    private void SetChildren(nint made, AccessibilityNode node, int children)
    {
        int first = node.Children.Count;
        int others = node.SentCount - first;
        if (children + others == 0)
        {
            return;
        }

        GrowChildren(children + others);
        bool someKept = _uiWindow.HasAccessibilityTree && _uiWindow.Accessibility.KeptButtons.Length > 0;
        int count = 0;
        for (int i = 0; i < children; i++)
        {
            if (!someKept || KeptIndex(node.Children[i]) < 0)
            {
                _children[count++] = node.Children[i].Id.Value;
            }
        }

        for (int i = 0; i < others; i++)
        {
            _children[count++] = node.SentAt(first + i).Id.Value;
        }

        // AccessKit copies the ids before it returns; the array is pinned for the call.
        fixed (ulong* ids = _children)
        {
            AccessKit.NodeSetChildren(made, (nuint)count, ids);
        }
    }

    // Writes a text property in UTF-8, through a buffer that grows only for a longer text: a frame allocates nothing.
    private void SetText(nint made, string? text, TextProperty property)
    {
        if (text is not null)
        {
            SetText(made, text.AsSpan(), property);
        }
    }

    private void SetText(nint made, ReadOnlySpan<char> text, TextProperty property)
    {
        int most = Encoding.UTF8.GetMaxByteCount(text.Length);
        if (_text.Length < most)
        {
            _text = new byte[Math.Max(most, _text.Length * 2)];
        }

        int length = Encoding.UTF8.GetBytes(text, _text);

        // AccessKit copies the text before it returns, and reads only the length given, which the buffer holds.
        fixed (byte* bytes = _text)
        {
            switch (property)
            {
                case TextProperty.Label:
                    AccessKit.NodeSetLabel(made, bytes, (nuint)length);
                    break;
                case TextProperty.Description:
                    AccessKit.NodeSetDescription(made, bytes, (nuint)length);
                    break;
                case TextProperty.Value:
                    AccessKit.NodeSetValue(made, bytes, (nuint)length);
                    break;
                case TextProperty.Placeholder:
                    AccessKit.NodeSetPlaceholder(made, bytes, (nuint)length);
                    break;
                case TextProperty.Url:
                    AccessKit.NodeSetUrl(made, bytes, (nuint)length);
                    break;
                case TextProperty.RoleDescription:
                    AccessKit.NodeSetRoleDescription(made, bytes, (nuint)length);
                    break;
                case TextProperty.KeyboardShortcut:
                    AccessKit.NodeSetKeyboardShortcut(made, bytes, (nuint)length);
                    break;
                default:
                    AccessKit.NodeSetAuthorId(made, bytes, (nuint)length);
                    break;
            }
        }
    }

    // Writes the value the app gives a password field masked: a value of one repeated character as it is, any other as one U+2022 for
    // each character. AccessKit masks by that rule only while the field has no runs, or runs whose characters differ
    // (accesskit_consumer 0.39.2's `accesskit_consumer/src/node.rs`, lines 873 to 891): beside runs of bullets, or of an empty text, it
    // gives the value as it is.
    private void SetPasswordValue(nint made, string value)
    {
        int count = 0;
        bool differs = false;
        Rune first = default;
        foreach (Rune character in value.EnumerateRunes())
        {
            if (count++ == 0)
            {
                first = character;
            }

            differs |= character != first;
        }

        if (!differs)
        {
            SetText(made, value, TextProperty.Value);
            return;
        }

        ReadOnlySpan<byte> bullet = "\u2022"u8;
        int length = count * bullet.Length;
        if (_text.Length < length)
        {
            _text = new byte[Math.Max(length, _text.Length * 2)];
        }

        for (int i = 0; i < length; i += bullet.Length)
        {
            bullet.CopyTo(_text.AsSpan(i));
        }

        fixed (byte* bytes = _text)
        {
            AccessKit.NodeSetValue(made, bytes, (nuint)length);
        }
    }

    // The window moved to a monitor of another scale: its node, which scales the tree, is given again.
    private void OnScaleChanged(object? sender, EventArgs e)
    {
        if (_uiWindow.HasAccessibilityTree && _uiWindow.Accessibility.Root is { } root)
        {
            _pending.Add(root.Id);
            Push();
        }
    }

    private enum TextProperty
    {
        Label,
        Description,
        Value,
        AuthorId,
        Placeholder,
        Url,
        RoleDescription,
        KeyboardShortcut,
    }
}
