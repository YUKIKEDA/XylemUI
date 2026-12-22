using XylemUI.RecordTextSwitches.Primitives;

namespace XylemUI.Primitives;

/// <summary>
/// The look of a label's info button and where its flyout goes (design §13.1, "文字の入力の組", "情報ボタン付きのラベル").
/// </summary>
public sealed record InfoLabelOptions
{
    /// <inheritdoc/>
    public override string ToString()
    {
        if (!RecordText.IsEnabled)
        {
            return "InfoLabelOptions";
        }

        var text = RecordText.Begin("InfoLabelOptions");
        return RecordText.End(text, PrintMembers(text));
    }

    /// <summary>
    /// Gets the look of the info button: it takes the button and returns what shows it; <see langword="null"/>, the default, shows
    /// the button as it is.
    /// </summary>
    public Func<Element, Element>? Button { get; init; }

    /// <summary>
    /// Gets where the flyout goes against the button and how it moves; <see langword="null"/>, the default, for the flyout's
    /// defaults, below the button at once. Its <see cref="FlyoutOptions.ShowMode"/> is <see cref="FlyoutShowMode.Standard"/>: the
    /// flyout takes the focus, so that a keyboard's user reaches the information.
    /// </summary>
    public FlyoutOptions? Flyout { get; init; }

    /// <summary>
    /// Gets what makes the info button's content, from whether the flyout is open; <see langword="null"/> for the part's own mark. A
    /// theme gives its icon here.
    /// </summary>
    internal Func<IReadOnlySignal<bool>, Element>? ButtonContent { get; init; }
}
