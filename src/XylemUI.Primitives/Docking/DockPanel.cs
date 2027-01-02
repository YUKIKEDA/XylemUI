using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// What a dock knows of one panel (design §13.1, "ドッキング"): its title, its content, its kind, and what the user may do with it.
/// The app returns one from the function it gives <see cref="DockLayout.Create"/> and <see cref="DockLayout.FromJson"/>.
/// </summary>
/// <param name="Title">The title, which the panel's tab shows; a signal, so that "main.cs ●" changes only the tab (answer 2-4).</param>
/// <param name="Content">
/// Makes the content; the dock calls it once, when it first puts the panel (design §13.1, "中身"). The content gets the size of its
/// group, whatever size it needs. A column or a row that needs more shrinks its children, those with a set size too: put it in a
/// <see cref="Elements.ScrollView"/>, or give the children a <see cref="ElementExtensions.FlexShrink(Element, float)"/> of 0. What does
/// not fit then is cut off at the group's edge.
/// </param>
public sealed record DockPanel(IReadOnlySignal<string> Title, Func<Element> Content)
{
    private readonly DockPlaces? _places;

    /// <summary>
    /// Gets whether the panel is a document or a tool; <see cref="DockPanelKind.Document"/> by default.
    /// </summary>
    public DockPanelKind Kind { get; init; }

    /// <summary>
    /// Gets the icon shown before the title on the tab and on a folded edge; <see langword="null"/>, the default, shows none.
    /// </summary>
    public Func<Element>? Icon { get; init; }

    /// <summary>
    /// Gets the edge a tool goes to when it is first shown, and when a tool that was alone in a floating window is shown again;
    /// <see cref="DockSide.Bottom"/> by default.
    /// </summary>
    public DockSide DefaultPlace { get; init; } = DockSide.Bottom;

    /// <summary>
    /// Gets the places the panel may be put. By default every place for a tool, and the documents' area and floating windows for a
    /// document; a document's places may not include an edge, and the layout's methods throw <see cref="ArgumentException"/> for one
    /// that does.
    /// </summary>
    public DockPlaces Places
    {
        get => _places ?? (Kind == DockPanelKind.Tool ? DockPlaces.All : DockPlaces.Documents | DockPlaces.Floating);
        init => _places = value;
    }

    /// <summary>
    /// Gets the smallest size of the panel's group, in logical pixels; 100 by 100 by default. A group takes the largest of its
    /// panels' (answer 2-29), and a new edge is at least this large.
    /// </summary>
    public Size MinimumSize { get; init; } = new(100, 100);

    /// <summary>Gets a value indicating whether the user may close the panel; <see langword="true"/> by default.</summary>
    public bool CanClose { get; init; } = true;

    /// <summary>Gets a value indicating whether the user may move the panel; <see langword="true"/> by default.</summary>
    public bool CanMove { get; init; } = true;

    /// <summary>Gets a value indicating whether the user may float the panel; <see langword="true"/> by default.</summary>
    public bool CanFloat { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the user may fold the panel to its edge; <see langword="true"/> by default. Only a tool folds.
    /// </summary>
    public bool CanAutoHide { get; init; } = true;

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "DockPanel";
        }

        var text = RecordText.Begin("DockPanel");
        return RecordText.End(text, PrintMembers(text));
    }
}
