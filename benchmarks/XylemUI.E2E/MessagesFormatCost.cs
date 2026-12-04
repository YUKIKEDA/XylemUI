[assembly: XylemUI.Messages("XylemUI.E2E.BenchFormats", Template = "en", Directory = "l10n-formats")]

namespace XylemUI.E2E;

// The time of a placeholder written with its format in a generated message (row LC3's third pull request, design §4.11, "数値の書式",
// "日付の書式"), next to the same format written without the message, with no window.
// messages-format [--calls N]: each case runs its calls once unmeasured, then 7 batches of N calls, as messages-offset does
// (MessagesOffsetCost.Time: the same figures, and the bytes that must be 0 on NativeAOT).
//   number, currency, date   a generated member in its writer form, of BenchFormats (l10n-formats): number writes an int with no
//                            format (the tables' decimal format), price a num in the currency EUR, and meeting a DateTime of yMd+jm,
//                            with 1,000 to 2,023, the same plus 0.25, and 2026-03-04 13:05 plus 0 to 1,023 minutes in turn.
//   number_direct, currency_direct, date_direct  the same values written into the same writer with the same formats, made once
//                            outside the batches: what the message adds is the difference.
internal static class MessagesFormatCost
{
    private static readonly char[] Buffer = new char[64];
    private static readonly TextRangeWriter Ranges = new();
    private static readonly DateTime Start = new(2026, 3, 4, 13, 5, 0);

    public static int Run(int calls)
    {
        if (calls <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(calls), calls, "The number of calls in a batch must be positive.");
        }

        UiThread.Initialize();
        BenchFormats strings = English();
        LocaleData data = CldrLocales.En;
        NumberFormatter number = data.DecimalFormat;
        NumberFormatter currency = NumberFormatter.Currency(data, "EUR");
        DateFormatter date = DateFormatter.FromSkeletons(data, "yMd", "jm", false);
        using var report = new Report("messages-format");
        report.Number("calls", calls);
        MessagesOffsetCost.Time(report, "number", calls, n => Number(strings, n));
        MessagesOffsetCost.Time(report, "number_direct", calls, n => NumberDirect(number, n));
        MessagesOffsetCost.Time(report, "currency", calls, n => Currency(strings, n));
        MessagesOffsetCost.Time(report, "currency_direct", calls, n => CurrencyDirect(currency, n));
        MessagesOffsetCost.Time(report, "date", calls, n => Date(strings, n));
        MessagesOffsetCost.Time(report, "date_direct", calls, n => DateDirect(date, n));
        MessagesOffsetCost.ReportSink(report);
        return 0;
    }

    // The object of the en tables with the 12-hour setting, read as an app reads it.
    private static BenchFormats English()
    {
        BenchFormats? strings = null;
        ScopeHandle scope = Scope.Create(() =>
            _ = Localization.Use24HourFormat.Provide(
                Signal.Create(false),
                () =>
                    Localization.Provide(
                        Signal.Create(CldrLocales.En),
                        () =>
                        {
                            strings = BenchFormats.Use().Get();
                            return default;
                        }
                    )
            )
        );
        Scope.Dispose(scope);
        return strings!;
    }

    private static long Number(BenchFormats strings, int calls)
    {
        long sum = 0;
        for (int i = 0; i < calls; i++)
        {
            var writer = new NodeTextWriter(Buffer, Ranges);
            strings.Number(ref writer, 1_000 + (i & 1_023));
            sum += writer.Length;
        }

        return sum;
    }

    private static long NumberDirect(NumberFormatter format, int calls)
    {
        long sum = 0;
        for (int i = 0; i < calls; i++)
        {
            var writer = new NodeTextWriter(Buffer, Ranges);
            writer.Write(format.Of(1_000L + (i & 1_023)));
            sum += writer.Length;
        }

        return sum;
    }

    private static long Currency(BenchFormats strings, int calls)
    {
        long sum = 0;
        for (int i = 0; i < calls; i++)
        {
            var writer = new NodeTextWriter(Buffer, Ranges);
            strings.Price(ref writer, 1_000.25m + (i & 1_023));
            sum += writer.Length;
        }

        return sum;
    }

    private static long CurrencyDirect(NumberFormatter format, int calls)
    {
        long sum = 0;
        for (int i = 0; i < calls; i++)
        {
            var writer = new NodeTextWriter(Buffer, Ranges);
            writer.Write(format.Of(1_000.25m + (i & 1_023)));
            sum += writer.Length;
        }

        return sum;
    }

    private static long Date(BenchFormats strings, int calls)
    {
        long sum = 0;
        for (int i = 0; i < calls; i++)
        {
            var writer = new NodeTextWriter(Buffer, Ranges);
            strings.Meeting(ref writer, Start.AddMinutes(i & 1_023));
            sum += writer.Length;
        }

        return sum;
    }

    private static long DateDirect(DateFormatter format, int calls)
    {
        long sum = 0;
        for (int i = 0; i < calls; i++)
        {
            var writer = new NodeTextWriter(Buffer, Ranges);
            writer.Write(format.Of(Start.AddMinutes(i & 1_023)));
            sum += writer.Length;
        }

        return sum;
    }
}
