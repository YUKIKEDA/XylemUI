[assembly: XylemUI.Messages("XylemUI.E2E.BenchFormats", Template = "en", Directory = "l10n-formats")]

namespace XylemUI.E2E;

// The time of a placeholder written with its format in a generated message (row LC3's third pull request, design §4.11, "数値の書式",
// "日付の書式"), next to the same format written without the message, with no window.
// messages-format [--calls N] [--direct-first]: each case runs its calls once unmeasured, then 7 batches of N calls, as
// messages-offset does (MessagesOffsetCost.Time: the same figures, and the bytes that must be 0 on NativeAOT). Each message case
// runs right before its direct case, or right after it with --direct-first; benchmarks/compare/messages-format.ps1 gives the flag
// to half of the runs, in a balanced order, so that each side runs first as often as second (.cursor/rules/bench.mdc).
//   number, currency, date   a generated member in its writer form, of BenchFormats (l10n-formats): number writes an int with no
//                            format (the tables' decimal format), price a num in the currency EUR, and meeting a DateTime of yMd+jm,
//                            with 1,000 to 2,023, the same plus 0.25, and 2026-03-04 13:05 plus 0 to 1,023 minutes in turn.
//   greeting, total          "Hello, {name}!" with a name of 8 letters, and "Total: {n}" with the ints of number: a value beside
//                            text, which may need marks around it to keep its place (design §4.2).
//   number_direct, currency_direct, date_direct, greeting_direct, total_direct  the same values written into the same writer with the same formats, made once
//                            outside the batches: what the message adds is the difference.
internal static class MessagesFormatCost
{
    private static readonly string[] Names = ["Annelise", "Benjamin", "Caroline", "Dorothea"];
    private static readonly char[] Buffer = new char[64];
    private static readonly TextRangeWriter Ranges = new();
    private static readonly DateTime Start = new(2026, 3, 4, 13, 5, 0);

    public static int Run(int calls, bool directFirst)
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
        report.Number("direct_first", directFirst ? 1 : 0);
        Pair(report, directFirst, "number", calls, n => Number(strings, n), n => NumberDirect(number, n));
        Pair(report, directFirst, "currency", calls, n => Currency(strings, n), n => CurrencyDirect(currency, n));
        Pair(report, directFirst, "date", calls, n => Date(strings, n), n => DateDirect(date, n));
        Pair(report, directFirst, "greeting", calls, n => Greeting(strings, n), GreetingDirect);
        Pair(report, directFirst, "total", calls, n => Total(strings, n), n => TotalDirect(number, n));
        MessagesOffsetCost.ReportSink(report);
        return 0;
    }

    // A message case and its direct case, one right after the other, in the run's order.
    private static void Pair(Report report, bool directFirst, string name, int calls, Func<int, long> message, Func<int, long> direct)
    {
        if (directFirst)
        {
            MessagesOffsetCost.Time(report, name + "_direct", calls, direct);
            MessagesOffsetCost.Time(report, name, calls, message);
        }
        else
        {
            MessagesOffsetCost.Time(report, name, calls, message);
            MessagesOffsetCost.Time(report, name + "_direct", calls, direct);
        }
    }

    // The object of the en tables with the 12-hour setting, read as an app reads it.
    private static BenchFormats English()
    {
        BenchFormats? strings = null;
        ScopeHandle scope = Scope.Create(() =>
            _ = Localization.Use24HourFormat.Provide(Signal.Create(false), () =>
                Localization.Provide(Signal.Create(CldrLocales.En), () =>
                {
                    strings = BenchFormats.Use().Get();
                    return default;
                })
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

    private static long Greeting(BenchFormats strings, int calls)
    {
        long sum = 0;
        for (int i = 0; i < calls; i++)
        {
            var writer = new NodeTextWriter(Buffer, Ranges);
            strings.Greeting(ref writer, Names[i & 3]);
            sum += writer.Length;
        }

        return sum;
    }

    private static long GreetingDirect(int calls)
    {
        long sum = 0;
        for (int i = 0; i < calls; i++)
        {
            var writer = new NodeTextWriter(Buffer, Ranges);
            writer.Append("Hello, ");
            writer.Append(Names[i & 3]);
            writer.Append("!");
            sum += writer.Length;
        }

        return sum;
    }

    private static long Total(BenchFormats strings, int calls)
    {
        long sum = 0;
        for (int i = 0; i < calls; i++)
        {
            var writer = new NodeTextWriter(Buffer, Ranges);
            strings.Total(ref writer, 1_000 + (i & 1_023));
            sum += writer.Length;
        }

        return sum;
    }

    private static long TotalDirect(NumberFormatter format, int calls)
    {
        long sum = 0;
        for (int i = 0; i < calls; i++)
        {
            var writer = new NodeTextWriter(Buffer, Ranges);
            writer.Append("Total: ");
            writer.Write(format.Of(1_000L + (i & 1_023)));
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
