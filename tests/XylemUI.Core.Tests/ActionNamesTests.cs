namespace XylemUI.Core.Tests;

// The readable form of an action's name (design §13.1, "The command palette", "The title"), with the rules of zed's
// humanize_action_name (crates/command_palette/src/command_palette.rs from line 867, v1.25.3).
public sealed class ActionNamesTests
{
    /// <summary>
    /// A name is made readable by zed's rules: colons, underscores, single capitals, runs of capitals, and digits.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make each name readable.
    ///
    /// Expected:
    /// - The text given with it. The first two are zed's own tests; the others follow zed's code, read for this row. A name that
    ///   starts with a capital does not start with a space, where zed puts one.
    /// </remarks>
    /// <param name="name">The name.</param>
    /// <param name="expected">The readable form.</param>
    [Theory]
    [InlineData("editor::GoToDefinition", "editor: go to definition")]
    [InlineData("editor::OpenURL", "editor: open URL")]
    [InlineData("editor::SelectAll", "editor: select all")]
    [InlineData("zed::OpenURLInBrowser", "zed: open URL in browser")]
    [InlineData("lsp::RestartLSPServer", "lsp: restart LSP server")]
    [InlineData("a::ABC", "a: ABC")]
    [InlineData("a::Go2Line", "a: go2 line")]
    [InlineData("a::already_snake", "a: already snake")]
    [InlineData("vim::PushG", "vim: push g")]
    [InlineData("a::b::C", "a: b: c")]
    [InlineData("a::_b", "a:  b")]
    [InlineData("Foo::Bar", "foo: bar")]
    [InlineData("", "")]
    public void Humanize_GivesZedsReadableForm(string name, string expected) => Assert.Equal(expected, ActionNames.Humanize(name));
}
