using System.Runtime.InteropServices;
using System.Text;
using TerraFX.Interop.Windows;
using XylemUI.Platform.Windows;
using XylemUI.Testing.XUnit;
using static TerraFX.Interop.Windows.Windows;
using static XylemUI.Elements;

namespace XylemUI.Desktop.Tests;

// A key binding written with a symbol, from the window's key message to its action (Issue #1661; design §7, "The keymap"): the message
// goes through a hidden Win32 window, whose input is given to a headless app's keymap. The keyboard's state is set for the test's
// thread alone, and the layout is loaded for the test, so the test does not depend on the machine's keyboard.
public sealed class WindowKeySymbolTests
{
    private const uint KlfNoTellShell = 0x80;

    /// <summary>
    /// A binding of Control and a symbol acts on the key that types the symbol without Control, in each layout; the key handlers still
    /// read no character from it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A layout; a hidden window whose keys go to a headless app with a focused box. A binding of <c>ctrl-</c> and each symbol that the
    ///   layout types with Shift at most, each with its own action.
    ///
    /// Steps:
    /// - For each symbol, set Control, and Shift when the layout needs it, down in the keyboard's state, and send WM_KEYDOWN of its key.
    ///   Send Control and F12, which no row has.
    ///
    /// Expected:
    /// - The actions of the symbols, in order; at least five of them. The handler got F12 alone, with no character.
    /// </remarks>
    /// <param name="layout">The layout's identifier: Japanese, English (United States), German.</param>
    /// <returns>A task that completes when the test ends.</returns>
    [UiTheory]
    [InlineData("00000411")]
    [InlineData("00000409")]
    [InlineData("00000407")]
    public async Task ControlAndASymbol_ActsInEachLayout(string layout)
    {
        var picked = new List<string>();
        var keys = new List<string>();
        await using HeadlessApp app = await StartAsync(picked, keys);
        using var window = new Win32Window("symbols", 200, 100);
        window.KeyInputReceived = (in KeyInput input) => app.Input.Handle(input);
        using var keyboard = new Keyboard(layout);
        var symbols = new List<string>();
        foreach (char symbol in "/=-,.;[]?+")
        {
            if (keyboard.KeyOf(symbol) is not { AltGr: false })
            {
                continue;
            }

            symbols.Add($"{symbol}");
            _ = app.Keymap.Bind($"ctrl-{symbol}", new Pick($"{symbol}"));
        }

        foreach (string symbol in symbols)
        {
            keyboard.Press(window, keyboard.KeyOf(symbol[0])!.Value, control: true, alt: false);
        }

        keyboard.Press(window, new SymbolKey(VK.VK_F12, Shift: false, AltGr: false), control: true, alt: false);

        // The app's frame ends before the assertions: one left would throw from the app's disposal in the place of theirs.
        _ = app.PumpAndSettle();

        Assert.True(symbols.Count >= 5, $"The layout types {symbols.Count} of the symbols.");
        Assert.Equal(symbols, picked);
        Assert.Equal(["F12 "], keys);
    }

    /// <summary>
    /// In a layout with AltGr, a key that types a character with Control and Alt is that character, which it prefers to type; one that
    /// types none with them acts for a binding of Control, Alt, and its symbol.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The German layout, where AltGr and Q type "@" and AltGr and "-" type nothing; the window and the app of the test above. A binding
    ///   of <c>ctrl-alt--</c>.
    ///
    /// Steps:
    /// - With Control and Alt down, send WM_KEYDOWN of the key of "@", then of the key of "-".
    ///
    /// Expected:
    /// - The key of "@" reaches the handler with "@", and prefers its character. The key of "-" acts.
    /// </remarks>
    /// <returns>A task that completes when the test ends.</returns>
    [UiFact]
    public async Task AltGr_TypesItsCharacter_AndActsWhereItTypesNone()
    {
        var picked = new List<string>();
        var keys = new List<string>();
        await using HeadlessApp app = await StartAsync(picked, keys);
        using var window = new Win32Window("symbols", 200, 100);
        var prefers = new List<bool>();
        window.KeyInputReceived = (in KeyInput input) =>
        {
            prefers.Add(input.PrefersCharacter);
            return app.Input.Handle(input);
        };
        using var keyboard = new Keyboard("00000407");
        _ = app.Keymap.Bind("ctrl-alt--", new Pick("-"));
        SymbolKey at = keyboard.KeyOf('@')!.Value;
        Assert.True(at.AltGr);

        keyboard.Press(window, at, control: true, alt: true);
        keyboard.Press(window, keyboard.KeyOf('-')!.Value, control: true, alt: true);

        // The app's frame ends before the assertions: one left would throw from the app's disposal in the place of theirs.
        _ = app.PumpAndSettle();

        Assert.Equal(["Q @"], keys);
        Assert.Equal([true, false], prefers);
        Assert.Equal(["-"], picked);
    }

    // An app with a focused box that logs its keys, as "<key> <character>", and the actions the keymap gives it.
    private static async Task<HeadlessApp> StartAsync(List<string> picked, List<string> keys)
    {
        Element box = default;
        HeadlessApp app = await HeadlessApp.StartAsync(() =>
            box = Box()
                .Width(50)
                .Height(20)
                .Focusable()
                .On(KeyEventKind.Down, EventPhase.Bubble, (in KeyEvent e) => keys.Add($"{e.Key} {(e.KeyChar == default ? string.Empty : e.KeyChar)}"))
                .OnAction((in ActionEvent<Pick> e) => picked.Add(e.Action.Symbol))
        );
        _ = app.PumpAndSettle();
        _ = app.Focus(box);
        return app;
    }

    private sealed class Pick(string symbol) : IAction
    {
        public string Symbol { get; } = symbol;
    }

    // The key that types a character: its virtual-key code, and whether the layout needs Shift, or Control and Alt.
    private readonly record struct SymbolKey(int VirtualKey, bool Shift, bool AltGr);

    // A layout made the thread's, and the keyboard's state of the thread; both are put back, and a layout the test loaded is unloaded.
    private sealed unsafe class Keyboard : IDisposable
    {
        private readonly byte[] _saved = new byte[256];
        private readonly HKL _before = GetKeyboardLayout(0);
        private readonly HKL _layout;
        private readonly bool _loaded;

        public Keyboard(string layout)
        {
            // The name lives in the pinned string during the call, and the lists are as long as the counts given.
            int count = GetKeyboardLayoutList(0, null);
            HKL* list = stackalloc HKL[count];
            var known = new ReadOnlySpan<HKL>(list, GetKeyboardLayoutList(count, list));
            fixed (char* name = layout)
            {
                _layout = LoadKeyboardLayoutW(name, KlfNoTellShell);
            }

            _loaded = !known.Contains(_layout);
            Assert.Equal(Convert.ToInt32(layout, 16), (int)((nint)_layout & 0xFFFF));
            _ = ActivateKeyboardLayout(_layout, 0);
            Assert.Equal(_layout, GetKeyboardLayout(0));
            fixed (byte* saved = _saved)
            {
                _ = GetKeyboardState(saved);
            }
        }

        // The key of a character, or none when the layout types it with no key.
        public SymbolKey? KeyOf(char character)
        {
            short found = VkKeyScanExW(character, _layout);
            return found == -1 ? null : new SymbolKey(found & 0xFF, (found & 0x100) != 0, (found & 0x600) == 0x600);
        }

        // Sends a key's down with the modifiers held.
        public void Press(Win32Window window, SymbolKey key, bool control, bool alt)
        {
            byte* state = stackalloc byte[256];
            new Span<byte>(state, 256).Clear();
            if (control)
            {
                state[VK.VK_CONTROL] = state[VK.VK_LCONTROL] = 0x80;
            }

            if (alt)
            {
                state[VK.VK_MENU] = state[VK.VK_RMENU] = 0x80;
            }

            if (key.Shift)
            {
                state[VK.VK_SHIFT] = state[VK.VK_LSHIFT] = 0x80;
            }

            _ = SetKeyboardState(state);
            try
            {
                // 0 is MAPVK_VK_TO_VSC.
                uint scan = MapVirtualKeyExW((uint)key.VirtualKey, 0, _layout);
                _ = SendMessageW(window.Hwnd, WM.WM_KEYDOWN, (nuint)key.VirtualKey, (nint)((scan << 16) | 1));
            }
            finally
            {
                Restore();
            }
        }

        public void Dispose()
        {
            Restore();
            _ = ActivateKeyboardLayout(_before, 0);
            if (_loaded)
            {
                _ = UnloadKeyboardLayout(_layout);
            }
        }

        private void Restore()
        {
            fixed (byte* saved = _saved)
            {
                _ = SetKeyboardState(saved);
            }
        }
    }
}
