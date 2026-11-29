using System.Diagnostics.CodeAnalysis;
using System.Text;
using XylemUI.RecordTextSwitches.Core;

namespace XylemUI.Tests;

// The shared check of the records' text (tests/Shared/RecordTextChecks.cs, design §0.1, "抜けを止める") finds each kind of gap it
// is there for. Its probes are records of this file; the check of the shipped assemblies themselves is each RecordTextTests.
[Collection(RecordTextGroup.Name)]
public sealed class RecordTextChecksTests
{
    private static readonly Dictionary<Type, Func<object>> NoValues = [];

    /// <summary>
    /// A record with the form passes checks (1) and (2), and a type that is not a record is left out.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A record class and a record struct with the form, and a class with a ToString and a PrintMembers of its own.
    ///
    /// Steps:
    /// - Run the record checks on the three.
    ///
    /// Expected:
    /// - No failure.
    /// </remarks>
    [Fact]
    public void RecordFailures_RecordsWithTheForm_FindNothing() =>
        Assert.Empty(RecordTextChecks.RecordFailures([typeof(Good), typeof(GoodStruct), typeof(NotARecord)], [], NoValues));

    /// <summary>
    /// Check (1) finds a record that keeps the compiler's ToString, an abstract one included.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A record and an abstract record without a ToString of their own.
    ///
    /// Steps:
    /// - Run the record checks on them.
    ///
    /// Expected:
    /// - One failure for each, naming it and the compiler's ToString.
    /// </remarks>
    [Fact]
    public void RecordFailures_CompilersToString_NamesEachRecord()
    {
        List<string> failures = RecordTextChecks.RecordFailures([typeof(CompilerText), typeof(CompilerBase)], [], NoValues);

        Assert.Equal(
            [typeof(CompilerText).FullName + " has the compiler's ToString.", typeof(CompilerBase).FullName + " has the compiler's ToString."],
            failures
        );
    }

    /// <summary>
    /// Check (2) finds a ToString that does not read the switch, one that keeps the switch in a static field, and one whose value
    /// text is not the compiler's.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A record that always writes its values, one that read the switch once into a static field, and one that always writes its
    ///   name.
    ///
    /// Steps:
    /// - Run the record checks on each alone.
    ///
    /// Expected:
    /// - The first two fail on the text with the switch off, the third on the text with it on; each failure names its record.
    /// </remarks>
    [Fact]
    public void RecordFailures_BranchesThatDoNotFollowTheSwitch_FailOnTheirBranch()
    {
        Assert.Equal(
            [typeof(IgnoresSwitch).FullName + ": with the switch off, the text is \"IgnoresSwitch { A = 0 }\", not \"IgnoresSwitch\"."],
            RecordTextChecks.RecordFailures([typeof(IgnoresSwitch)], [], NoValues)
        );
        Assert.Equal(
            [typeof(KeepsSwitch).FullName + ": with the switch off, the text is \"KeepsSwitch { A = 0 }\", not \"KeepsSwitch\"."],
            RecordTextChecks.RecordFailures([typeof(KeepsSwitch)], [], NoValues)
        );
        Assert.Equal(
            [typeof(NameOnly).FullName + ": with the switch on, the text is \"NameOnly\", which does not start with \"NameOnly { \"."],
            RecordTextChecks.RecordFailures([typeof(NameOnly)], [], NoValues)
        );
    }

    /// <summary>
    /// An abstract record makes no value, so check (2) leaves it out and checks its derived records.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An abstract record with the form, and a derived record whose ToString always writes its values.
    ///
    /// Steps:
    /// - Run the record checks on the two.
    ///
    /// Expected:
    /// - One failure, the derived record's text with the switch off.
    /// </remarks>
    [Fact]
    public void RecordFailures_AbstractRecord_ChecksItsDerivedRecordsOnly()
    {
        Assert.Equal(
            [typeof(WrongDerived).FullName + ": with the switch off, the text is \"WrongDerived { A = 0 }\", not \"WrongDerived\"."],
            RecordTextChecks.RecordFailures([typeof(Base), typeof(WrongDerived)], [], NoValues)
        );
    }

    /// <summary>
    /// An open generic record is checked through the closed type a test passes, and fails by name when none is passed; a passed
    /// type that closes no record among the types fails too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - An open generic record with the form, and a generic record whose ToString always writes its values.
    ///
    /// Steps:
    /// - Run the record checks on the first with no closed type, then with its closed type over int; run them on the second with
    ///   its closed type; run them on the first with the second's closed type.
    ///
    /// Expected:
    /// - The first run names the open record; the second finds nothing; the third fails on the closed type's text with the switch
    ///   off; the fourth names the open record and the closed type passed.
    /// </remarks>
    [Fact]
    public void RecordFailures_OpenGenericRecord_TakesTheClosedTypeTheTestPasses()
    {
        Assert.Equal(
            [typeof(Generic<>).FullName + " is an open generic record, and no closed type of it was passed."],
            RecordTextChecks.RecordFailures([typeof(Generic<>)], [], NoValues)
        );
        Assert.Empty(RecordTextChecks.RecordFailures([typeof(Generic<>)], [typeof(Generic<int>)], NoValues));
        Assert.Equal(
            [typeof(WrongGeneric<int>).FullName + ": with the switch off, the text is \"WrongGeneric { A = 0 }\", not \"WrongGeneric\"."],
            RecordTextChecks.RecordFailures([typeof(WrongGeneric<>)], [typeof(WrongGeneric<int>)], NoValues)
        );
        Assert.Equal(
            [
                typeof(Generic<>).FullName + " is an open generic record, and no closed type of it was passed.",
                typeof(WrongGeneric<int>) + " was passed as a closed type, and is not one of an open generic record among the types.",
            ],
            RecordTextChecks.RecordFailures([typeof(Generic<>)], [typeof(WrongGeneric<int>)], NoValues)
        );
    }

    /// <summary>
    /// A value text that throws on a value made without its constructor is reported by name, and passes with a value the test
    /// makes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - A record with a computed property that reads a member a value made without its constructor leaves null.
    ///
    /// Steps:
    /// - Run the record checks on it with no function, then with a function that makes a value with its constructor.
    ///
    /// Expected:
    /// - The first names the record and the exception; the second finds nothing.
    /// </remarks>
    [Fact]
    public void RecordFailures_ValueTextThatThrows_IsReportedAndTakesAMadeValue()
    {
        Assert.Equal(
            [
                typeof(Throws).FullName
                    + ": the value text threw NullReferenceException on a value made without its constructor; pass a function that makes one.",
            ],
            RecordTextChecks.RecordFailures([typeof(Throws)], [], NoValues)
        );
        Assert.Empty(
            RecordTextChecks.RecordFailures([typeof(Throws)], [], new Dictionary<Type, Func<object>> { [typeof(Throws)] = () => new Throws("ab") })
        );
    }

    /// <summary>
    /// The record checks put the process's switch back as it was, after a failure and after a text that throws too.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - The switch set off, then set on.
    ///
    /// Steps:
    /// - Each time, run the record checks on a record with the form, one that fails, and one whose value text throws; read the
    ///   switch.
    ///
    /// Expected:
    /// - The switch reads off after the first run and on after the second.
    /// </remarks>
    [Fact]
    public void RecordFailures_EachRun_PutsTheSwitchBack()
    {
        Type[] types = [typeof(Good), typeof(IgnoresSwitch), typeof(Throws)];
        AppContext.SetSwitch(RecordTextChecks.SwitchName, false);
        try
        {
            Assert.Equal(2, RecordTextChecks.RecordFailures(types, [], NoValues).Count);
            Assert.True(AppContext.TryGetSwitch(RecordTextChecks.SwitchName, out bool off));
            Assert.False(off);
        }
        finally
        {
            AppContext.SetSwitch(RecordTextChecks.SwitchName, true);
        }

        Assert.Equal(2, RecordTextChecks.RecordFailures(types, [], NoValues).Count);
        Assert.True(AppContext.TryGetSwitch(RecordTextChecks.SwitchName, out bool on));
        Assert.True(on);
    }

    /// <summary>
    /// Check (3) finds an assembly with no switch class, a switch without the attribute, and one whose attribute names another
    /// switch; Core's switch passes.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Core's RecordText, and two classes of this file whose IsEnabled has no attribute and an attribute with another name.
    ///
    /// Steps:
    /// - Run the switch check on Core's class, on no class, and on the two classes.
    ///
    /// Expected:
    /// - Nothing for Core's; one failure for each of the other three, naming the class when there is one.
    /// </remarks>
    [Fact]
    public void SwitchFailures_MissingClassOrAttribute_FailsAndCoresPasses()
    {
        Assert.Empty(RecordTextChecks.SwitchFailures(typeof(RecordText)));
        Assert.Equal(["The assembly has no XylemUI.RecordTextSwitches.<assembly>.RecordText."], RecordTextChecks.SwitchFailures(null));
        Assert.Equal(
            [typeof(NoAttribute).FullName + ".IsEnabled has no [FeatureSwitchDefinition(\"XylemUI.RecordValueText.IsSupported\")]."],
            RecordTextChecks.SwitchFailures(typeof(NoAttribute))
        );
        Assert.Equal(
            [typeof(OtherSwitch).FullName + ".IsEnabled has no [FeatureSwitchDefinition(\"XylemUI.RecordValueText.IsSupported\")]."],
            RecordTextChecks.SwitchFailures(typeof(OtherSwitch))
        );
    }

    /// <summary>
    /// The check of the references finds a referenced XylemUI assembly with records that neither list names, and leaves out one
    /// that a list names.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - XylemUI.Core, which references XylemUI.Text and XylemUI.Imaging, both with records.
    ///
    /// Steps:
    /// - Run the check with the lists of the file, then with XylemUI.Text taken out of the shipped list.
    ///
    /// Expected:
    /// - Nothing with the lists of the file; one failure naming XylemUI.Text with the shorter list.
    /// </remarks>
    [Fact]
    public void ReferenceFailures_UnlistedAssemblyWithRecords_IsNamed()
    {
        System.Reflection.Assembly core = typeof(Rect).Assembly;
        Assert.Empty(RecordTextChecks.ReferenceFailures(core, RecordTextChecks.Shipped, RecordTextChecks.Excluded));

        List<string> failures = RecordTextChecks.ReferenceFailures(
            core,
            [.. RecordTextChecks.Shipped.Where(static name => name != "XylemUI.Text")],
            RecordTextChecks.Excluded
        );

        Assert.Single(failures);
        Assert.StartsWith("XylemUI.Text has records (", failures[0], StringComparison.Ordinal);
    }

    /// <summary>
    /// The whole check fails on an assembly that is not a shipped one, and names it.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - This test assembly, whose records keep the compiler's ToString and which has no switch class.
    ///
    /// Steps:
    /// - Run <see cref="RecordTextChecks.Check"/> on it.
    ///
    /// Expected:
    /// - It throws xUnit's failure, whose message names the assembly as not shipped, the missing switch class, and a probe of this
    ///   file with the compiler's ToString.
    /// </remarks>
    [Fact]
    public void Check_AssemblyThatIsNotShipped_FailsAndNamesIt()
    {
        Exception failure = Assert.ThrowsAny<Exception>(() => RecordTextChecks.Check(typeof(RecordTextChecksTests).Assembly, []));

        Assert.Contains("XylemUI.Core.Tests is not in the list of shipped assemblies.", failure.Message, StringComparison.Ordinal);
        Assert.Contains("The assembly has no XylemUI.RecordTextSwitches.<assembly>.RecordText.", failure.Message, StringComparison.Ordinal);
        Assert.Contains(typeof(CompilerText).FullName + " has the compiler's ToString.", failure.Message, StringComparison.Ordinal);
    }

    private sealed record Good(int A)
    {
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Good";
            }

            var text = RecordText.Begin("Good");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    private readonly record struct GoodStruct(int A)
    {
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "GoodStruct";
            }

            var text = RecordText.Begin("GoodStruct");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    // A PrintMembers of its own, which the compiler did not write.
    private sealed class NotARecord
    {
        public override string ToString() => PrintMembers(new StringBuilder()) ? "some" : "none";

        private static bool PrintMembers(StringBuilder text) => text.Length > 0;
    }

    private sealed record CompilerText(int A);

    private abstract record CompilerBase(int A);

    private sealed record IgnoresSwitch(int A)
    {
        public override string ToString()
        {
            var text = RecordText.Begin("IgnoresSwitch");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    private sealed record KeepsSwitch(int A)
    {
        private static readonly bool Enabled = RecordText.IsEnabled;

        public override string ToString()
        {
            if (!Enabled)
            {
                return "KeepsSwitch";
            }

            var text = RecordText.Begin("KeepsSwitch");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    private sealed record NameOnly(int A)
    {
        public override string ToString() => "NameOnly";
    }

    private abstract record Base(int A)
    {
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Base";
            }

            var text = RecordText.Begin(GetType().Name);
            return RecordText.End(text, PrintMembers(text));
        }
    }

    private sealed record WrongDerived(int A) : Base(A)
    {
        public override string ToString()
        {
            var text = RecordText.Begin("WrongDerived");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    private sealed record Generic<T>(T A)
    {
        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Generic";
            }

            var text = RecordText.Begin("Generic");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    private sealed record WrongGeneric<T>(T A)
    {
        public override string ToString()
        {
            var text = RecordText.Begin("WrongGeneric");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    private sealed record Throws(string Name)
    {
        public int Length => Name.Length;

        public override string ToString()
        {
            if (!RecordText.IsEnabled)
            {
                return "Throws";
            }

            var text = RecordText.Begin("Throws");
            return RecordText.End(text, PrintMembers(text));
        }
    }

    private static class NoAttribute
    {
        internal static bool IsEnabled => !AppContext.TryGetSwitch(RecordTextChecks.SwitchName, out bool enabled) || enabled;
    }

    private static class OtherSwitch
    {
        [FeatureSwitchDefinition("XylemUI.SomethingElse.IsSupported")]
        internal static bool IsEnabled => AppContext.TryGetSwitch("XylemUI.SomethingElse.IsSupported", out bool enabled) && enabled;
    }
}
