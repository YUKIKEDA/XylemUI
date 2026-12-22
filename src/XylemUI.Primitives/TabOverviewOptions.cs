using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The button of a tab overview that makes a tab, which of its tabs can be closed, and what is asked to close one (design §13.1,
/// "タブの一覧").
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
public sealed record TabOverviewOptions<T>
{
    /// <summary>
    /// Gets what makes a tab; <see langword="null"/>, the default, makes no button for it. The app adds the item and selects it; the
    /// overview closes after it.
    /// </summary>
    public Action? CreateTab { get; init; }

    /// <summary>
    /// Gets the content of the button that makes a tab (its icon), which is named for assistive technology;
    /// <see langword="null"/>, the default, leaves the button empty.
    /// </summary>
    public Func<Element>? CreateTabIcon { get; init; }

    /// <summary>
    /// Gets whether an item's tab can be closed; <see langword="null"/>, the default, closes no tab. A tab closes only with
    /// <see cref="CloseRequested"/> too: its card's close button, Delete on the card, and a press and a release of the middle button
    /// on it then ask for its close.
    /// </summary>
    public Func<T, bool>? IsClosable { get; init; }

    /// <summary>
    /// Gets what is asked to close an item's tab; <see langword="null"/>, the default, closes no tab. The overview removes nothing: the
    /// app takes the item out of the items. A card that had the focus gives it to the card of the tab selected then.
    /// </summary>
    public Action<T>? CloseRequested { get; init; }

    /// <summary>
    /// Gets the content of each card's close button (its icon); <see langword="null"/>, the default, makes no close button. With
    /// <see cref="IsClosable"/> and <see cref="CloseRequested"/>, each card gets a button, which the look places from
    /// <see cref="TabCardLook{T}.CloseButton"/>: it is not a Tab stop, is hidden while its tab cannot be closed, and is named for
    /// assistive technology.
    /// </summary>
    public Func<Element>? CloseButton { get; init; }

    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TabOverviewOptions";
        }

        var text = RecordText.Begin("TabOverviewOptions");
        return RecordText.End(text, PrintMembers(text));
    }
}

/// <summary>
/// What the function that makes a card's look sees of it (design §13.1, "タブの一覧"): the item, whether its tab is selected, its
/// picture, whether the tab can be closed, and its close button. A selected card also has the pseudo-state <c>Selected</c>, which a
/// look shows with <see cref="ElementExtensions.Selected"/>.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
/// <param name="Item">The item, written again when the item of the tab's key changes.</param>
/// <param name="IsSelected">Whether the tab is selected.</param>
/// <param name="Thumbnail">The picture of the tab's content, which the look places in the card. As wide as it is put, it has the
/// ratio of the content; in a box of another ratio, it covers the box from the top left and is cut. Assistive technology does not
/// see it.</param>
/// <param name="HasThumbnail">Whether the picture was drawn. Until then the picture is empty, and the look shows the title in its
/// place; a tab that was never selected has no content to draw, so it stays <see langword="false"/>.</param>
/// <param name="IsClosable">Whether the tab can be closed (<see cref="TabOverviewOptions{T}.IsClosable"/> with
/// <see cref="TabOverviewOptions{T}.CloseRequested"/>).</param>
/// <param name="CloseButton">The card's close button, which the look places in the card; <see langword="null"/> when the overview
/// makes none (<see cref="TabOverviewOptions{T}.CloseButton"/>).</param>
public readonly record struct TabCardLook<T>(
    IReadOnlySignal<T> Item,
    IReadOnlySignal<bool> IsSelected,
    Element Thumbnail,
    IReadOnlySignal<bool> HasThumbnail,
    IReadOnlySignal<bool> IsClosable,
    Element? CloseButton
)
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "TabCardLook";
        }

        var text = RecordText.Begin("TabCardLook");
        return RecordText.End(text, PrintMembers(text));
    }
}
