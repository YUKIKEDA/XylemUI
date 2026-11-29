using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace XylemUI.TestSupport;

/// <summary>
/// Checks that every record of a shipped assembly has the <c>ToString</c> of design §0.1 ("record の文字"): the compiler's text of
/// the values while the switch <c>XylemUI.RecordValueText.IsSupported</c> is on, and the type's name when it is off. Every test
/// project links this file; the test project of each shipped assembly calls <see cref="Check"/> on its own assembly, in a test of
/// <see cref="RecordTextGroup"/>, since the checks turn the process's switch off for a while.
/// </summary>
internal static class RecordTextChecks
{
    /// <summary>
    /// The name of the switch that each shipped assembly's <c>RecordText</c> reads.
    /// </summary>
    internal const string SwitchName = "XylemUI.RecordValueText.IsSupported";

    private const BindingFlags Declared =
        BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>
    /// Gets the assemblies an app ships whose records have the form, each with its <c>RecordText</c>.
    /// </summary>
    internal static IReadOnlyList<string> Shipped { get; } =
    ["XylemUI.Core", "XylemUI.Text", "XylemUI.Imaging", "XylemUI.Primitives", "XylemUI.Desktop", "XylemUI.Platform.Windows", "XylemUI.Theme.Fluent"];

    /// <summary>
    /// Gets the assemblies whose records keep the compiler's <c>ToString</c>: those that run inside the compiler, and those only
    /// tests use.
    /// </summary>
    internal static IReadOnlyList<string> Excluded { get; } =
    ["XylemUI.Generators", "XylemUI.Analyzers", "XylemUI.Analyzers.CodeFixes", "XylemUI.Testing", "XylemUI.Testing.D3D11", "XylemUI.Testing.XUnit"];

    /// <summary>
    /// Checks a shipped assembly: its records, its switch, and the records of the <c>XylemUI.*</c> assemblies it references that
    /// neither list names.
    /// </summary>
    /// <param name="assembly">The shipped assembly.</param>
    /// <param name="closedTypes">
    /// One closed type of each open generic record of the assembly (<c>typeof(Handle&lt;int&gt;)</c>), whose two texts are checked
    /// in its place.
    /// </param>
    /// <param name="values">
    /// A function that makes a value of each record whose value text throws on a value made without its constructor.
    /// </param>
    internal static void Check(Assembly assembly, IEnumerable<Type> closedTypes, IReadOnlyDictionary<Type, Func<object>>? values = null)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        string name = assembly.GetName().Name!;
        var failures = new List<string>();
        if (!Shipped.Contains(name))
        {
            failures.Add(name + " is not in the list of shipped assemblies.");
        }

        failures.AddRange(RecordFailures(assembly.GetTypes(), closedTypes, values ?? new Dictionary<Type, Func<object>>()));

        // The namespace of an assembly's switch is its name without "XylemUI." and the dots (XylemUI.RecordTextSwitches.PlatformWindows).
        string switchNamespace = "XylemUI.RecordTextSwitches." + name["XylemUI.".Length..].Replace(".", string.Empty, StringComparison.Ordinal);
        failures.AddRange(SwitchFailures(assembly.GetType(switchNamespace + ".RecordText")));
        failures.AddRange(ReferenceFailures(assembly, Shipped, Excluded));
        if (failures.Count > 0)
        {
            Assert.Fail(string.Join(Environment.NewLine, failures));
        }
    }

    /// <summary>
    /// Returns whether a type is a record: it has the compiler's <c>PrintMembers</c>, which takes a <see cref="StringBuilder"/>.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> for a record.</returns>
    internal static bool IsRecord(Type type) =>
        type.GetMethod("PrintMembers", Declared, [typeof(StringBuilder)]) is { } method
        && method.IsDefined(typeof(CompilerGeneratedAttribute), false);

    /// <summary>
    /// Returns the failures of checks (1) and (2) of design §0.1 over the records among some types.
    /// </summary>
    /// <param name="types">The types; those that are not records are left out.</param>
    /// <param name="closedTypes">One closed type of each open generic record among the types.</param>
    /// <param name="values">A function that makes a value of a record whose value text throws on a value made without its constructor.</param>
    /// <returns>One line for each failure, naming the type.</returns>
    internal static List<string> RecordFailures(
        IEnumerable<Type> types,
        IEnumerable<Type> closedTypes,
        IReadOnlyDictionary<Type, Func<object>> values
    )
    {
        var failures = new List<string>();
        var closed = closedTypes.ToList();
        foreach (Type type in types)
        {
            if (!IsRecord(type))
            {
                continue;
            }

            // (1) The record declares its ToString: open generic definitions and abstract records too.
            MethodInfo? toString = type.GetMethod("ToString", Declared, Type.EmptyTypes);
            if (toString is null || toString.IsDefined(typeof(CompilerGeneratedAttribute), false))
            {
                failures.Add(type.FullName + " has the compiler's ToString.");
                continue;
            }

            // (2) The two texts. An abstract record makes no value; its derived records are checked as records of their own.
            if (type.IsAbstract)
            {
                continue;
            }

            if (type.IsGenericTypeDefinition)
            {
                List<Type> given = closed.FindAll(candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == type);
                if (given.Count == 0)
                {
                    failures.Add(type.FullName + " is an open generic record, and no closed type of it was passed.");
                }

                foreach (Type closedType in given)
                {
                    TextFailure(closedType, values, failures);
                }

                continue;
            }

            TextFailure(type, values, failures);
        }

        foreach (Type closedType in closed)
        {
            if (!closedType.IsGenericType || closedType.ContainsGenericParameters || !types.Contains(closedType.GetGenericTypeDefinition()))
            {
                failures.Add(closedType + " was passed as a closed type, and is not one of an open generic record among the types.");
            }
        }

        return failures;
    }

    /// <summary>
    /// Returns the failures of check (3) of design §0.1: the class <c>RecordText</c> of an assembly, and the attribute that lets
    /// NativeAOT take its <c>IsEnabled</c> as a constant.
    /// </summary>
    /// <param name="recordText">The class, or <see langword="null"/> when the assembly has none.</param>
    /// <returns>One line for each failure.</returns>
    internal static List<string> SwitchFailures(Type? recordText)
    {
        if (recordText is null)
        {
            return ["The assembly has no XylemUI.RecordTextSwitches.<assembly>.RecordText."];
        }

        PropertyInfo? enabled = recordText.GetProperty("IsEnabled", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (enabled is null)
        {
            return [recordText.FullName + " has no static IsEnabled."];
        }

        FeatureSwitchDefinitionAttribute? attribute = enabled.GetCustomAttribute<FeatureSwitchDefinitionAttribute>();
        return attribute?.SwitchName == SwitchName
            ? []
            : [recordText.FullName + ".IsEnabled has no [FeatureSwitchDefinition(\"" + SwitchName + "\")]."];
    }

    /// <summary>
    /// Returns a failure for each <c>XylemUI.*</c> assembly that an assembly references, that neither list names, and that has a
    /// record.
    /// </summary>
    /// <param name="assembly">The assembly.</param>
    /// <param name="shipped">The shipped assemblies.</param>
    /// <param name="excluded">The assemblies whose records keep the compiler's ToString.</param>
    /// <returns>One line for each such assembly.</returns>
    internal static List<string> ReferenceFailures(Assembly assembly, IReadOnlyList<string> shipped, IReadOnlyList<string> excluded)
    {
        var failures = new List<string>();
        foreach (AssemblyName reference in assembly.GetReferencedAssemblies())
        {
            string name = reference.Name!;
            if (!name.StartsWith("XylemUI.", StringComparison.Ordinal) || shipped.Contains(name) || excluded.Contains(name))
            {
                continue;
            }

            Type? record = Assembly.Load(reference).GetTypes().FirstOrDefault(IsRecord);
            if (record is not null)
            {
                failures.Add(
                    name + " has records (" + record.FullName + "), and is in neither the list of shipped assemblies nor the one of excluded ones."
                );
            }
        }

        return failures;
    }

    // Reads the value text with the switch on, then the text with it off, and puts the switch back as it was.
    private static void TextFailure(Type type, IReadOnlyDictionary<Type, Func<object>> values, List<string> failures)
    {
        string name = type.Name;
        int tick = name.IndexOf('`', StringComparison.Ordinal);
        if (tick >= 0)
        {
            name = name[..tick];
        }

        object value;
        try
        {
            value = values.TryGetValue(type, out Func<object>? make) ? make() : RuntimeHelpers.GetUninitializedObject(type);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            failures.Add(type.FullName + ": making a value threw " + exception.GetType().Name + ": " + exception.Message);
            return;
        }

        bool restore = !AppContext.TryGetSwitch(SwitchName, out bool before) || before;
        try
        {
            AppContext.SetSwitch(SwitchName, true);
            string on;
            try
            {
                on = value.ToString()!;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                failures.Add(
                    type.FullName
                        + ": the value text threw "
                        + exception.GetType().Name
                        + " on a value made without its constructor; pass a function that makes one."
                );
                return;
            }

            if (!on.StartsWith(name + " { ", StringComparison.Ordinal))
            {
                failures.Add(type.FullName + ": with the switch on, the text is \"" + on + "\", which does not start with \"" + name + " { \".");
            }

            AppContext.SetSwitch(SwitchName, false);
            string off = value.ToString()!;
            if (off != name)
            {
                failures.Add(type.FullName + ": with the switch off, the text is \"" + off + "\", not \"" + name + "\".");
            }
        }
        finally
        {
            AppContext.SetSwitch(SwitchName, restore);
        }
    }
}

/// <summary>
/// The tests that check the text of records, or turn its switch off; they run one after another and beside no other test of the
/// project, since the switch is one for the process (design §0.1, "record の文字").
/// </summary>
#pragma warning disable xUnit1073 // Every test project links this file; only those of the shipped assemblies have its tests.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RecordTextGroup
#pragma warning restore xUnit1073
{
    /// <summary>
    /// The collection's name.
    /// </summary>
    public const string Name = "Record text";
}
