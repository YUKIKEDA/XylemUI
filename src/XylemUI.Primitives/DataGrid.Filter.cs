using System.Globalization;
using static XylemUI.Elements;
using NodeHandle = XylemUI.Handle<XylemUI.UiNode>;

namespace XylemUI.Primitives;

/// <content>
/// The filter of a data grid's rows (design §13.1, "絞り込みの形").
/// </content>
public static partial class Primitive
{
    // A signal's value, read without making the running computation depend on it.
    private static TValue PeekOf<TValue>(IReadOnlySignal<TValue> signal)
    {
        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        try
        {
            return signal.Get();
        }
        finally
        {
            ReactiveRuntime.Current = running;
        }
    }

    private sealed partial class DataGridState<T, TKey, TColumnKey>
    {
        // The open state of each made header's filter flyout, by its column's key.
        private readonly Dictionary<TColumnKey, Signal<bool>> _filterOpen = [];

        // What tells assistive technology how many rows show after the filter changed; none in a tree with no window.
        private BurstAnnouncer? _countAnnouncer;

        // The column of a key that can filter; null for none.
        private IDataGridColumn<T, TColumnKey>? FilterColumn(TColumnKey columnKey)
        {
            foreach (IDataGridColumn<T, TColumnKey> column in PeekOf(_columns))
            {
                if (ColumnKeys.Equals(column.Key, columnKey))
                {
                    return column.CanFilter ? column : null;
                }
            }

            return null;
        }

        // The grid's parts of the filter: the text that shows while the filter leaves none of the items, and the announcer.
        private void BuildFilter(Element root)
        {
            IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
            Computed<bool> none = Computed.Create(() => _order.Rows.Get().Count == 0 && _order.Filters);
            Element message = Show(none, () => Elements.Text(() => strings.Get().NoMatchingRowsLabel));
            Element overlay = Column(message).Absolute(0, 0, 0, 0).AlignItems(AlignItems.Center).JustifyContent(JustifyContent.Center);
            _ = overlay.HitTestVisible(false);
            Tree.AppendChild(root.Node, overlay.Node);
            _countAnnouncer = BurstAnnouncer.Use(Tree, AnnouncePriority.Normal, s =>
            {
                int shown = PeekOf(_order.Rows).Count;
                return s.FilteredRowsAnnouncement(shown, _order.ItemCount);
            });

            // The count of rows an answer of the app's FilterRows that came later shows is told then; the grid's removal cancels
            // what is awaited.
            _order.RowsAnswered = () => _countAnnouncer?.Changed();
            RowOrder<T, TColumnKey> order = _order;
            Scope.OnCleanup(order.Dispose);
        }

        // The button of a header whose column can filter, which opens the column's filter; a press on it sorts nothing.
        private Element MakeFilterButton(TColumnKey columnKey)
        {
            if (FilterColumn(columnKey) is null)
            {
                return default;
            }

            IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
            Element content = _options.FilterButtonContent?.Invoke(_order.FiltersBy(columnKey)) ?? Box();
            ErrorNode.Verify(Tree, content, "The content a data grid's FilterButtonContent makes must be a node of the same window with no parent.");
            Element button = Button(content.HitTestVisible(false), () => OpenFilter(columnKey)).TabStop(false);

            // The name is the part's, as the button's role is, and not the app's (Accessible): with the app's as well, every scroll
            // across allocated 336 B (PR #2509's CI), as UiTree.AccessibilityInfoOf joins the two into a new record.
            NodeHandle node = button.Node;
            _ = Effect.Create(() => Tree.SetPartAccessibility(node, Roles.Button with { Name = strings.Get().FilterButtonLabel }));
            return button;
        }

        // A made header of a column that can filter holds its flyout.
        private void FilterFlyout(TColumnKey columnKey, Element header)
        {
            if (FilterColumn(columnKey) is null)
            {
                return;
            }

            Signal<bool> open = Signal.Create(false);
            _filterOpen[columnKey] = open;
            _ = header.Flyout(open, () => FilterPanel(columnKey, open));
            Scope.OnCleanup(() =>
            {
                if (_filterOpen.TryGetValue(columnKey, out Signal<bool>? kept) && kept == open)
                {
                    _ = _filterOpen.Remove(columnKey);
                }
            });
        }

        // Alt+Down, the column menu's "絞り込み…", and the button open the column's filter, from its header, which has the focus, so
        // that the focus comes back to it when the flyout closes.
        private bool OpenFilter(TColumnKey columnKey)
        {
            if (FilterColumn(columnKey) is null || !_filterOpen.TryGetValue(columnKey, out Signal<bool>? open))
            {
                return false;
            }

            if (_grid.HeaderNode(columnKey) is { IsNone: false } header && Tree.WindowOfPart(BoxNode).Focus.Focused != header)
            {
                _ = Tree.WindowOfPart(BoxNode).Focus.Focus(header);
            }

            open.Set(true);
            return true;
        }

        // The column menu's "絞り込みを解除" and "すべての絞り込みを解除": an editing cell commits first, as for a sort.
        private bool ClearFilterBy(TColumnKey columnKey) => End(commit: true) && Filtered(_order.ClearFilter(columnKey));

        private bool ClearFilters() => End(commit: true) && Filtered(_order.ClearFilters());

        // Tells assistive technology how many rows show, when the filter changed, or when the app's FilterRows answers it.
        private bool Filtered(bool changed)
        {
            if (changed)
            {
                // Reading the rows filters them, or asks the app's FilterRows.
                _ = PeekOf(_order.Rows);
                if (!_order.AwaitsRows)
                {
                    _countAnnouncer?.Changed();
                }
            }

            return changed;
        }

        // The panel of a column's filter (design §13.1, "絞り込みの形"): the search field, "(Select All)", the list of the texts of
        // the column's cells in the rows the other columns leave, each checked while its rows show, and OK and Cancel. While the
        // search has text, the list shows the texts that contain it, all checked; with none again, the checks from before it.
        private Element FilterPanel(TColumnKey columnKey, Signal<bool> open)
        {
            IReadOnlySignal<PrimitiveStrings> strings = PrimitiveStrings.Use();
            if (FilterColumn(columnKey) is not { } column)
            {
                return Box();
            }

            IReadOnlySet<string>? hidden = RowOrder<T, TColumnKey>.HiddenOf(PeekOf(_order.Filter), columnKey);
            Signal<string> query = Signal.Create(string.Empty);

            // Every value is checked but those the column hides.
            var checks = new SelectionModel<string>(SelectionMode.Multiple);
            void CheckShown()
            {
                checks.SelectAll();
                if (hidden is not null)
                {
                    foreach (string value in hidden)
                    {
                        checks.Deselect(value);
                    }
                }
            }

            CheckShown();

            // The texts the list offers; while the app's answer is awaited, none, and the loading row from LoadingDelay on. The list
            // dropped the unchecked values while it offered none, so the answer checks them again, with the list, in one batch.
            Signal<List<string>> listed = Signal.Create(new List<string>());
            Signal<bool> loading = Signal.Create(false);
            ITimer? wait = null;
            bool now = _order.Values(
                column,
                later =>
                {
                    wait?.Dispose();
                    ReactiveRuntime.Batch(() =>
                    {
                        loading.Set(false);
                        listed.Set(later);
                        CheckShown();
                    });
                },
                out List<string> values
            );
            if (now)
            {
                listed.Set(values);
            }
            else
            {
                SynchronizationContext? ui = SynchronizationContext.Current;
                void Elapsed()
                {
                    if (_order.AwaitsValues)
                    {
                        loading.Set(true);
                    }
                }

                wait = Tree.WindowOfPart(BoxNode)
                    .Time.CreateTimer(
                        _ =>
                        {
                            if (SynchronizationContext.Current == ui)
                            {
                                Elapsed();
                            }
                            else
                            {
                                ui!.Post(_ => Elapsed(), null);
                            }
                        },
                        null,
                        LoadingDelay,
                        Timeout.InfiniteTimeSpan
                    );
            }

            Scope.OnCleanup(() =>
            {
                wait?.Dispose();
                if (!now)
                {
                    _order.CancelValues();
                }
            });
            string Label(string text) => text.Length == 0 ? PeekOf(strings).FilterBlankLabel : text;
            Computed<IReadOnlyList<string>> shown = Computed.Create<IReadOnlyList<string>>(() =>
            {
                string text = query.Get();
                List<string> all = listed.Get();
                if (text.Length == 0)
                {
                    return all;
                }

                CompareInfo compare = CultureInfo.CurrentCulture.CompareInfo;
                var found = new List<string>();
                foreach (string value in all)
                {
                    if (compare.IndexOf(Label(value), text, CompareOptions.IgnoreCase) >= 0)
                    {
                        found.Add(value);
                    }
                }

                return found;
            });

            // The values unchecked while the search is empty, which come back when its text is emptied: the list drops the checks of
            // the values it does not show, so they are kept here, and a search starts with all it shows checked.
            var off = new List<string>();
            bool searched = false;
            _ = Effect.Create(() =>
            {
                bool searching = query.Get().Length > 0;
                _ = checks.Count;
                Computation? running = ReactiveRuntime.Current;
                ReactiveRuntime.Current = null;
                try
                {
                    if (searching == searched)
                    {
                        if (!searching)
                        {
                            off.Clear();
                            foreach (string value in listed.Peek())
                            {
                                if (!checks.PeekSelected(value))
                                {
                                    off.Add(value);
                                }
                            }
                        }

                        return;
                    }

                    searched = searching;
                    ReactiveRuntime.Batch(() =>
                    {
                        checks.SelectAll();
                        if (!searching)
                        {
                            foreach (string value in off)
                            {
                                checks.Deselect(value);
                            }
                        }
                    });
                }
                finally
                {
                    ReactiveRuntime.Current = running;
                }
            });

            Computed<bool> canApply = Computed.Create(() => checks.Count > 0 && shown.Get().Count > 0);
            Func<Signal<bool?>, CheckboxOptions, Element>? mark = _options.CheckCell;
            Element list = ListBox(
                    shown,
                    static value => value,
                    checks,
                    look => FilterRow(look, mark, Label),
                    new ListBoxOptions<string, string> { TextOf = Label, ScrollBars = _options.ScrollBars }
                )
                .FlexGrow(1)
                .MinHeight(0)
                .Accessible(Computed.Create(() => new AccessibilityInfo { Name = strings.Get().FilterButtonLabel }));
            Element selectAll = SelectAllRow(checks, shown, mark, strings);
            var search = new TextFieldOptions { Placeholder = PeekOf(strings).FilterSearchHint };
            DialogButton<bool>[] buttons =
            [
                new(PeekOf(strings).OkButtonLabel, true) { IsDefault = true, Enabled = canApply },
                new(PeekOf(strings).CancelButtonLabel, false, DialogButtonKind.Cancel),
            ];
            void Choose(bool apply)
            {
                if (apply && PeekOf(canApply))
                {
                    ApplyFilter(columnKey, listed.Peek(), hidden, PeekOf(shown), checks, PeekOf(query).Length > 0);
                }

                open.Set(false);
            }

            if (_options.FilterPanel is { } arrange)
            {
                Element made = arrange(new DataGridFilterLook(query, search, selectAll, list, buttons, Choose));
                ErrorNode.Verify(Tree, made, "The panel a data grid's FilterPanel makes must be a node of the same window with no parent.");
                return Loading(made);
            }

            Element field = TextField(query, search)
                .Accessible(Computed.Create(() => new AccessibilityInfo { Name = strings.Get().FilterSearchHint }));
            return Loading(Column(field, selectAll, list.Height(240), DialogButtons(buttons, Choose)));

            // A panel whose list is awaited shows the loading row's text over it, as a list that loads does (design §13.1, "文字の入力の
            // 組", "読み込み中"), until the answer comes.
            Element Loading(Element panel)
            {
                if (!now)
                {
                    Element row = Show(loading, () => Elements.Text(() => strings.Get().AutoCompleteLoading));
                    Element overlay = Column(row).Absolute(0, 0, 0, 0).AlignItems(AlignItems.Center).JustifyContent(JustifyContent.Center);
                    _ = overlay.HitTestVisible(false);
                    Tree.AppendChild(panel.Node, overlay.Node);
                }

                return panel;
            }
        }

        // A row of the list: the check, which the row's selection shows, and the text; the row is the list's option, whose selection
        // assistive technology reads, so the check is no node of its own.
        private static Element FilterRow(ListRowLook<string> look, Func<Signal<bool?>, CheckboxOptions, Element>? mark, Func<string, string> label)
        {
            Signal<bool?> state = Signal.Create<bool?>(false);
            IReadOnlySignal<bool> selected = look.IsSelected;
            _ = Effect.Create(() => state.Set(selected.Get()));
            Element box = mark?.Invoke(state, new CheckboxOptions()) ?? Checkbox(Box(), state);
            Element check = Box(box.HitTestVisible(false).TabStop(false)).Accessible(new AccessibilityInfo { Excluded = true });
            IReadOnlySignal<string> item = look.Item;
            return Elements.Row(check, Elements.Text(() => label(item.Get()))).AlignItems(AlignItems.Center);
        }

        // "(Select All)": a check box that is mixed while some of the values the list shows are checked, checked while all are, and
        // that checks them all, from mixed too, or unchecks them all.
        private static Element SelectAllRow(
            SelectionModel<string> checks,
            Computed<IReadOnlyList<string>> shown,
            Func<Signal<bool?>, CheckboxOptions, Element>? mark,
            IReadOnlySignal<PrimitiveStrings> strings
        )
        {
            Computed<bool?> all = Computed.Create<bool?>(() =>
            {
                int count = checks.Count;
                int total = shown.Get().Count;
                return count == 0 ? false
                    : count >= total ? true
                    : null;
            });
            Signal<bool?> box = Signal.Create(PeekOf(all));
            _ = Effect.Create(() => box.Set(all.Get()));
            _ = Effect.Create(() =>
            {
                bool? pressed = box.Get();
                Computation? running = ReactiveRuntime.Current;
                ReactiveRuntime.Current = null;
                try
                {
                    bool? now = all.Get();
                    if (pressed == now)
                    {
                        return;
                    }

                    if (pressed == true)
                    {
                        checks.SelectAll();
                    }
                    else if (pressed == false)
                    {
                        checks.Clear();
                    }

                    box.Set(all.Get());
                }
                finally
                {
                    ReactiveRuntime.Current = running;
                }
            });
            var options = new CheckboxOptions();
            Element made = mark?.Invoke(box, options) ?? Checkbox(Box(), box, options);
            _ = made.Accessible(Computed.Create(() => new AccessibilityInfo { Name = strings.Get().FilterSelectAllLabel }));

            // A press on the words turns the check as a press on the check does: from mixed or unchecked it checks, from checked it
            // unchecks.
            UiTree tree = made.Tree!;
            NodeHandle check = made.Node;
            return Elements
                .Row(made, Elements.Text(() => strings.Get().FilterSelectAllLabel))
                .AlignItems(AlignItems.Center)
                .On(PointerEventKind.Click, EventPhase.Bubble, (in PointerEvent e) =>
                {
                    for (NodeHandle at = e.TargetNode; !at.IsNone; at = tree.Nodes.GetRef(at).Parent)
                    {
                        if (at == check)
                        {
                            return;
                        }
                    }

                    box.Set(box.Peek() != true);
                });
        }

        // OK: the texts the column hides become those the list leaves unchecked, or while the search has text, all but the ones it shows
        // checked; the texts hidden before that the list does not offer stay hidden. An editing cell commits first, and a commit the
        // column refuses keeps the filter (the owner's decision on Issue #1822's comment 8016203920).
        private void ApplyFilter(
            TColumnKey columnKey,
            List<string> listed,
            IReadOnlySet<string>? hidden,
            IReadOnlyList<string> shown,
            SelectionModel<string> checks,
            bool searching
        )
        {
            var next = new HashSet<string>(StringComparer.Ordinal);
            if (hidden is not null)
            {
                var offered = new HashSet<string>(listed, StringComparer.Ordinal);
                foreach (string value in hidden)
                {
                    if (!offered.Contains(value))
                    {
                        _ = next.Add(value);
                    }
                }
            }

            HashSet<string>? found = searching ? new HashSet<string>(shown, StringComparer.Ordinal) : null;
            foreach (string value in listed)
            {
                if (!(checks.PeekSelected(value) && (found is null || found.Contains(value))))
                {
                    _ = next.Add(value);
                }
            }

            if (End(commit: true))
            {
                _ = Filtered(_order.SetFilter(columnKey, next));
            }
        }
    }
}
