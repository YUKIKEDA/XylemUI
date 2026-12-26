using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace Gallery;

/// <summary>
/// A candidate of the search field: a control, or a sample with the name of its control.
/// </summary>
/// <param name="Part">The control whose page the candidate opens.</param>
/// <param name="Label">The text of its row: the control's name, or the sample's title and the control's name.</param>
internal sealed record SearchHit(GalleryPart Part, string Label);

/// <summary>
/// The search of the Gallery (design §13.3, "検索"): what matches a text, as WG's search matches it.
/// </summary>
internal static class GallerySearch
{
    /// <summary>
    /// Returns the candidates of a text: every control whose name, and every sample whose title, holds each word of the text,
    /// ignoring case; those that start with the text first, then in the order of their text. An empty text has none.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="strings">The Gallery's words, in which a sample's title is.</param>
    /// <returns>The candidates.</returns>
    // 決定 (Issue #1795, question 7): the controls and the samples' titles, in WG's matching and order. The owner's answer:
    // https://github.com/YUKIKEDA/XylemUI/pull/1921#issuecomment-8082164568.
    public static IReadOnlyList<SearchHit> Find(string text, GalleryStrings strings)
    {
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0)
        {
            return [];
        }

        var hits = new List<SearchHit>();
        foreach (GalleryPart part in GalleryCatalog.Parts)
        {
            if (Holds(part.Name, words))
            {
                hits.Add(new SearchHit(part, part.Name));
            }

            foreach (GallerySample sample in part.Samples)
            {
                string title = sample.Title(strings);
                if (Holds(title, words))
                {
                    hits.Add(new SearchHit(part, title + " — " + part.Name));
                }
            }
        }

        string start = text.Trim();
        return
        [
            .. hits.OrderBy(h => h.Label.StartsWith(start, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(static h => h.Label, StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>
    /// Returns the controls of a results page: each control that has a candidate of the text, once, in the order of the Gallery.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="strings">The Gallery's words.</param>
    /// <returns>The controls.</returns>
    public static IReadOnlyList<GalleryPart> Parts(string text, GalleryStrings strings)
    {
        var found = new HashSet<GalleryPart>(Find(text, strings).Select(static h => h.Part));
        return [.. GalleryCatalog.Parts.Where(found.Contains)];
    }

    private static bool Holds(string text, string[] words) => words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// The search field of the title bar (design §13.3, "検索"): an auto-complete field whose chosen candidate opens its control's page,
/// and whose Enter opens the results page of its text.
/// </summary>
/// <param name="nav">Where the Gallery is.</param>
internal sealed class GallerySearchField(GalleryNavigation nav)
{
    private readonly Signal<string> _text = Signal.Create(string.Empty);
    private readonly Signal<SearchHit?> _chosen = Signal.Create<SearchHit?>(null);
    private Element _field;

    /// <summary>
    /// Gives the focus to the field.
    /// </summary>
    /// <returns>Whether the field took it.</returns>
    public bool Focus() => !_field.IsNone && _field.Focus();

    /// <summary>
    /// Makes the field. Its placeholder is a fixed text, so the field is made again in a new language; the text stays.
    /// </summary>
    /// <returns>The field's box.</returns>
    public Element Build()
    {
        IReadOnlySignal<GalleryStrings> strings = GalleryStrings.Use();
        Computed<IReadOnlyList<SearchHit>> hits = Computed.Create(() => GallerySearch.Find(_text.Get(), strings.Get()));
        _ = Effect.Create(() =>
        {
            if (_chosen.Get() is { } hit)
            {
                // Open its page, and forget the choice, so that choosing it again opens it again.
                nav.Open(GalleryApp.KeyOf(hit.Part));
                _chosen.Set(null);
            }
        });
        return GalleryPages
            .Localized(s =>
                _field = Fluent.AutoComplete(
                    _text,
                    _chosen,
                    hits,
                    static row => Text(() => row.Get().Label),
                    static hit => hit.Label,
                    new AutoCompleteOptions<SearchHit> { Placeholder = s.SearchPlaceholder, Filter = static (_, _) => true }
                )
            )
            .OnAction<TextActions.Submit>(
                (in ActionEvent<TextActions.Submit> e) =>
                {
                    // Enter with no candidate chosen opens the results page of the text (WG's SearchResultsPage). While the list
                    // shows, the field has chosen its first candidate (design §13.1, "選んでいる候補"), so Enter still opens that one
                    // until a field that chooses none before an arrow key moves comes (Issue #1975).
                    string query = _text.Get().Trim();
                    if (query.Length == 0)
                    {
                        e.Propagate();
                        return;
                    }

                    nav.Query.Set(query);
                }
            );
    }
}
