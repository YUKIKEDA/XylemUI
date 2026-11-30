# Writes the files of the messages-switch scene's dictionary (MessagesCost.cs): l10n/bench_en.arb and l10n/bench_ja.arb with
# message0 to message999 ("Message {i} of the dictionary", "辞書のメッセージ {i}"; ja lists message0 in @@x-xylem-untranslated for
# the map file's check) the plural itemCount of messages-plural, and the messages of messages-offset, and BenchMessageReader.cs, the switch from an index to its member and to its member's delegate. The output
# is committed; run it again after a change, then `dotnet csharpier format benchmarks/XylemUI.E2E`.
#
#   pwsh -NoProfile -File benchmarks/XylemUI.E2E/WriteBenchMessages.ps1
$here = $PSScriptRoot
$count = 1000
$utf8 = New-Object System.Text.UTF8Encoding($false)

$en = New-Object System.Text.StringBuilder
$ja = New-Object System.Text.StringBuilder
[void]$en.Append("{`n  `"@@locale`": `"en`"")
[void]$ja.Append("{`n  `"@@locale`": `"ja`",`n  `"@@x-xylem-untranslated`": [`"message0`"]")
for ($i = 0; $i -lt $count; $i++) {
    [void]$en.Append(",`n  `"message$i`": `"Message $i of the dictionary`"")
    [void]$ja.Append(",`n  `"message$i`": `"辞書のメッセージ $i`"")
}

# The plural message of messages-plural (design §4.11, "決める前に測ること" 2).
[void]$en.Append(",`n  `"itemCount`": `"{count, plural, one {# item} other {# items}}`",`n  `"@itemCount`": { `"placeholders`": { `"count`": { `"type`": `"int`" } } }")
[void]$ja.Append(",`n  `"itemCount`": `"{count, plural, other {# 個の項目}}`"")

# The messages of messages-offset (design §4.11, "offset: の値"), each with offset: and without.
[void]$en.Append(",`n  `"offsetChoice`": `"{n, plural, offset:1 one {a} other {b}}`"")
[void]$ja.Append(",`n  `"offsetChoice`": `"{n, plural, offset:1 other {b}}`"")
[void]$en.Append(",`n  `"offsetOrdinal`": `"{n, selectordinal, offset:1 one {a} two {b} few {c} other {d}}`"")
[void]$ja.Append(",`n  `"offsetOrdinal`": `"{n, selectordinal, offset:1 other {d}}`"")
[void]$en.Append(",`n  `"offsetPound`": `"{n, plural, offset:1 one {#} other {#}}`"")
[void]$ja.Append(",`n  `"offsetPound`": `"{n, plural, offset:1 other {#}}`"")
[void]$en.Append(",`n  `"plainChoice`": `"{n, plural, one {a} other {b}}`"")
[void]$ja.Append(",`n  `"plainChoice`": `"{n, plural, other {b}}`"")
[void]$en.Append(",`n  `"plainOrdinal`": `"{n, selectordinal, one {a} two {b} few {c} other {d}}`"")
[void]$ja.Append(",`n  `"plainOrdinal`": `"{n, selectordinal, other {d}}`"")
[void]$en.Append(",`n  `"plainPound`": `"{n, plural, one {#} other {#}}`"")
[void]$ja.Append(",`n  `"plainPound`": `"{n, plural, other {#}}`"")
[void]$en.Append("`n}`n")
[void]$ja.Append("`n}`n")
[IO.File]::WriteAllText((Join-Path $here 'l10n/bench_en.arb'), $en.ToString(), $utf8)
[IO.File]::WriteAllText((Join-Path $here 'l10n/bench_ja.arb'), $ja.ToString(), $utf8)

$reader = New-Object System.Text.StringBuilder
[void]$reader.Append(@"
namespace XylemUI.E2E;

// The message of each index of the generated dictionary BenchMessages (l10n/bench_en.arb and bench_ja.arb, which hold message0 to
// message999), so that a leaf of messages-switch reads its own member: a switch on the index, then the member's virtual call. The
// ARB files and this switch are written by WriteBenchMessages.ps1; the texts are "Message {i} of the dictionary" and
// "辞書のメッセージ {i}".
internal static class BenchMessageReader
{
    public static string Read(BenchMessages strings, int index) =>
        index switch
        {

"@.Replace("`r`n", "`n"))
for ($i = 0; $i -lt $count; $i++) {
    [void]$reader.Append("            $i => strings.Message$i,`n")
}

[void]$reader.Append("            _ => throw new ArgumentOutOfRangeException(nameof(index)),`n        };`n`n")
[void]$reader.Append("    // The member of an index as a delegate, chosen once when a leaf is made, for messages-switch --reader delegate.`n")
[void]$reader.Append("    public static Func<BenchMessages, string> MemberOf(int index) =>`n        index switch`n        {`n")
for ($i = 0; $i -lt $count; $i++) {
    [void]$reader.Append("            $i => static s => s.Message$i,`n")
}

[void]$reader.Append("            _ => throw new ArgumentOutOfRangeException(nameof(index)),`n        };`n}`n")
[IO.File]::WriteAllText((Join-Path $here 'BenchMessageReader.cs'), $reader.ToString(), $utf8)
