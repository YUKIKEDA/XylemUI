namespace XylemUI.Primitives;

/// <summary>
/// What the blocks of a document's view share (design §13.1, "文書の表示"): the look, the information of a quote in the window's
/// language, and what a click on a link does.
/// </summary>
internal sealed class DocumentParts
{
    // A link opens nothing of a kind the view does not open by itself; it still shows, and takes the pointer, as a link.
    private static readonly PointerHandler OpensNothing = static (in PointerEvent _) => { };

    // The handler of the view's actions on a text with links, one for every text.
    private static readonly ActionHandler<DocumentViewAction> OpensLink = OpenLink;

    private readonly Action<string>? _linkClicked;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentParts"/> class in the scope of the view, which gives the window's language.
    /// </summary>
    /// <param name="look">The look.</param>
    /// <param name="linkClicked">What a click on a link calls; <see langword="null"/> to open http, https, and mailto alone.</param>
    public DocumentParts(DocumentLook look, Action<string>? linkClicked)
    {
        Look = look;
        _linkClicked = linkClicked;
        IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
        QuoteInfo = Computed.Create(() => new AccessibilityInfo { Role = SemanticsRole.Blockquote, Name = strings.Get().DocumentQuoteLabel });
    }

    /// <summary>
    /// Gets the look.
    /// </summary>
    public DocumentLook Look { get; }

    /// <summary>
    /// Gets the information of a quote: its role, and its name in the window's language, which a screen reader reads where the quote
    /// starts (the owner's decision on Issue #1999).
    /// </summary>
    public IReadOnlySignal<AccessibilityInfo> QuoteInfo { get; }

    /// <summary>
    /// Makes the targets of a text's links, one for each run: a <see cref="Uri"/> the launcher opens, a <see cref="PointerHandler"/>
    /// that calls the app or does nothing, or <see langword="null"/> for a run that is no link.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The targets; <see langword="null"/> when the text has no link.</returns>
    public object?[]? LinkTargets(InlineText text)
    {
        object?[]? targets = null;
        IReadOnlyList<InlineRun> runs = text.Runs;
        for (int i = 0; i < runs.Count; i++)
        {
            if (runs[i].Link is not { } link)
            {
                continue;
            }

            targets ??= new object?[runs.Count];
            targets[i] = TargetOf(link);
        }

        return targets;
    }

    private object TargetOf(string link)
    {
        if (_linkClicked is { } clicked)
        {
            return (PointerHandler)((in PointerEvent _) => clicked(link));
        }

        return Uri.TryCreate(link, UriKind.Absolute, out Uri? uri) && IsOpenedByDefault(uri) ? uri : OpensNothing;
    }

    /// <summary>
    /// Makes a text that holds links the place of the keys of a link that has the focus: Enter, in the context
    /// <see cref="PrimitiveKeyBindings.DocumentLinkContext"/>, opens it (design §13.1, "文書の表示", "キーボード"), and the look's ring
    /// shows it (<see cref="DocumentLook.LinkFocus"/>).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The same text.</returns>
    public Element LinkText(Element text)
    {
        _ = text.PartKeyContext(PrimitiveKeyBindings.DocumentLinkContext).OnActionsOf(OpensLink);
        return Look.LinkFocus is { } ring ? text.FocusVisible(new PaintStyle { InnerRing = ring }) : text;
    }

    // Enter on a link that has the focus clicks it; with none, the key goes on.
    private static void OpenLink(in ActionEvent<DocumentViewAction> e)
    {
        if (!e.CurrentTarget.ClickFocusedLink())
        {
            e.Propagate();
        }
    }

    // The kinds the view opens by itself (design §13.1, "リンク"): a document comes from outside the app, so no other kind opens.
    private static bool IsOpenedByDefault(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeMailto;
}
