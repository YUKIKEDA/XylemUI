using XylemUI;

namespace Gallery.Samples;

/// <summary>
/// Gives the parts of the samples their names in the Gallery's language.
/// </summary>
internal static class SampleNames
{
    /// <summary>
    /// Gives the part the name that assistive technology reads, from the Gallery's words, again each time the language changes.
    /// </summary>
    /// <param name="element">The part.</param>
    /// <param name="name">Which of the Gallery's words is the name.</param>
    /// <returns>The same part, for the next call of the chain.</returns>
    public static Element Named(this Element element, Func<GalleryStrings, string> name)
    {
        IReadOnlySignal<GalleryStrings> strings = GalleryStrings.Use();
        return element.Accessible(Computed.Create(() => new AccessibilityInfo { Name = name(strings.Get()) }));
    }

    /// <summary>
    /// Gives a skeleton the name that assistive technology reads, as <see cref="Named"/> does. The skeleton's role and state are
    /// what the app sets, so they are given again with the name (Issue #2527).
    /// </summary>
    /// <param name="skeleton">The skeleton.</param>
    /// <param name="name">Which of the Gallery's words is the name.</param>
    /// <returns>The same skeleton, for the next call of the chain.</returns>
    public static Element NamedSkeleton(this Element skeleton, Func<GalleryStrings, string> name)
    {
        IReadOnlySignal<GalleryStrings> strings = GalleryStrings.Use();
        return skeleton.Accessible(
            Computed.Create(() =>
                new AccessibilityInfo
                {
                    Role = SemanticsRole.ProgressBar,
                    States = SemanticsStates.Busy,
                    Name = name(strings.Get()),
                }
            )
        );
    }

    /// <summary>
    /// Makes a line of the Gallery's words, as a label beside a part.
    /// </summary>
    /// <param name="words">Which of the Gallery's words.</param>
    /// <returns>The text.</returns>
    public static Element Words(Func<GalleryStrings, string> words)
    {
        IReadOnlySignal<GalleryStrings> strings = GalleryStrings.Use();
        return Elements.Text(() => words(strings.Get()));
    }
}
