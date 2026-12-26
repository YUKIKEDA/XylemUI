using System.Text.Json;
using XylemUI.DevToolsCli;

namespace XylemUI.DevToolsTests;

// The text of the command invalidations (design §12.6), which a person reads.
public sealed class InvalidationsFormatTests
{
    /// <summary>
    /// Each line of the code is one entry with its counts and its nodes under it. A file inside the folder is written from there, another
    /// with its full path.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A folder "app" with a folder "src".
    ///
    /// Steps:
    /// - Write a result with a file in "src", one in a folder "app2" beside "app", a method without a file, and an animation.
    ///
    /// Expected:
    /// - The path from "app"; the full path; the method alone; "(animation)"; and the number of the changes dropped.
    /// </remarks>
    [Fact]
    public void Of_WritesTheLines()
    {
        string root = Path.Combine(Path.GetTempPath(), "work");
        string folder = Path.Combine(root, "app");
        string outside = Path.Combine(root, "app2", "Other.cs");
        using var result = JsonDocument.Parse(
            $$"""
            {"window":1,"seconds":2,"dropped":7,"reasons":[
             {"file":{{JsonSerializer.Serialize(
                Path.Combine(folder, "src", "Todo.cs")
            )}},"line":42,"method":"Todo.Toggle","writes":1,"nodes":200,"frames":1,"changes":{"paint":200,"text":1},
              "examples":[{"id":"4.1","testId":"row"},{"id":"5.1","text":"a\nb"}]},
             {"file":{{JsonSerializer.Serialize(
                outside
            )}},"line":3,"method":"Other.Load","writes":2,"nodes":1,"frames":2,"changes":{"layout":2},"examples":[]},
             {"method":"Todo.Main","writes":1,"nodes":1,"frames":1,"changes":{"children":1},"examples":[]},
             {"source":"animation","writes":9,"nodes":1,"frames":9,"changes":{"paint":9},"examples":[]}]}
            """
        );

        string[] lines = InvalidationsFormat.Of(result.RootElement, folder).ReplaceLineEndings("\n").Split('\n');

        Assert.Equal(
            [
                Path.Combine("src", "Todo.cs") + ":42 Todo.Toggle: 1 write, 200 nodes in 1 frame (paint 200, text 1)",
                "  4.1 #row",
                "  5.1 \"a\\nb\"",
                outside + ":3 Other.Load: 2 writes, 1 node in 2 frames (layout 2)",
                "Todo.Main: 1 write, 1 node in 1 frame (children 1)",
                "(animation): 9 writes, 1 node in 9 frames (paint 9)",
                "Only the last changes are here; 7 before them were dropped.",
            ],
            lines
        );
    }

    /// <summary>
    /// A recording in which nothing changed says so.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Write a result without a reason.
    ///
    /// Expected:
    /// - One line.
    /// </remarks>
    [Fact]
    public void Of_WithoutAReason()
    {
        using var result = JsonDocument.Parse("""{"window":1,"seconds":2,"dropped":0,"reasons":[]}""");

        Assert.Equal("Nothing was drawn again.", InvalidationsFormat.Of(result.RootElement, Path.GetTempPath()));
    }

    /// <summary>
    /// The method of a line is the one its author wrote, not what the compiler made of it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Name a method, a constructor, a lambda, a lambda that captures, a local function, and an asynchronous method.
    ///
    /// Expected:
    /// - The type and the method in which each is written.
    /// </remarks>
    /// <param name="type">The name of the type at run time.</param>
    /// <param name="method">The name of the method at run time.</param>
    /// <param name="name">The name expected.</param>
    [Theory]
    [InlineData("App.Todo", "Load", "App.Todo.Load")]
    [InlineData("App.Todo", ".ctor", "App.Todo..ctor")]
    [InlineData("App.Outer+Todo", "Load", "App.Outer.Todo.Load")]
    [InlineData("App.Todo+<>c", "<Load>b__3_0", "App.Todo.Load")]
    [InlineData("App.Todo+<>c__DisplayClass3_0", "<Load>b__1", "App.Todo.Load")]
    [InlineData("App.Todo", "<Load>g__Next|3_0", "App.Todo.Load")]
    [InlineData("App.Todo+<Load>d__3", "MoveNext", "App.Todo.Load")]
    [InlineData("", "Main", "Main")]
    public void NameOf_IsTheAuthorsName(string type, string method, string name) => Assert.Equal(name, ChangePlace.NameOf(type, method));
}
