using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// The samples a person checks with a screen reader on a Japanese system (docs/conventions.md: samples/Buttons,
/// samples/Selection, samples/Status, samples/Containers, samples/PageStack, samples/Commands, samples/Columns,
/// samples/Navigation, samples/TabOverview, samples/Dialogs, samples/People, samples/Calendar, samples/TitleBar, samples/Todo,
/// samples/TextInput, and samples/Colors) declare Japanese, so that their windows give UIA the parts' words and the dates in Japanese.
/// </summary>
public sealed class NarratorSampleTests
{
    /// <summary>
    /// Each sample checked with Narrator declares ja in its <see cref="MessageLocalesAttribute"/>: without it, the window gives UIA
    /// the English words, which Narrator on a Japanese system read as "レーティング スライダー" (issue #1043, item 6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Buttons.dll, Selection.dll, Status.dll, Containers.dll, PageStack.dll, Commands.dll, Columns.dll, Navigation.dll,
    ///   TabOverview.dll, Dialogs.dll, Docking.dll, People.dll, Calendar.dll, TitleBar.dll, TextInput.dll, Todo.dll, and Colors.dll beside the tests,
    ///   read as files: loading them would run their module initializers, which set the windows' root wrapper once in a process.
    ///
    /// Steps:
    /// - Decode the arguments of each assembly's MessageLocales attribute from its metadata.
    ///
    /// Expected:
    /// - Each holds "ja".
    /// </remarks>
    /// <param name="sample">The sample's assembly file.</param>
    [Theory]
    [InlineData("Buttons.dll")]
    [InlineData("Selection.dll")]
    [InlineData("Status.dll")]
    [InlineData("Containers.dll")]
    [InlineData("Colors.dll")]
    [InlineData("Commands.dll")]
    [InlineData("Columns.dll")]
    [InlineData("Navigation.dll")]
    [InlineData("TabOverview.dll")]
    [InlineData("PageStack.dll")]
    [InlineData("Dialogs.dll")]
    [InlineData("Docking.dll")]
    [InlineData("People.dll")]
    [InlineData("Calendar.dll")]
    [InlineData("TitleBar.dll")]
    [InlineData("Todo.dll")]
    [InlineData("TextInput.dll")]
    public void NarratorSample_DeclaresJapanese(string sample)
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, sample));
        using var pe = new PEReader(file);
        MetadataReader metadata = pe.GetMetadataReader();
        var locales = new List<string>();
        foreach (CustomAttributeHandle handle in metadata.GetAssemblyDefinition().GetCustomAttributes())
        {
            CustomAttribute attribute = metadata.GetCustomAttribute(handle);
            if (attribute.Constructor.Kind != HandleKind.MemberReference)
            {
                continue;
            }

            MemberReference constructor = metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
            if (constructor.Parent.Kind != HandleKind.TypeReference)
            {
                continue;
            }

            TypeReference type = metadata.GetTypeReference((TypeReferenceHandle)constructor.Parent);
            if (metadata.GetString(type.Name) != nameof(MessageLocalesAttribute))
            {
                continue;
            }

            CustomAttributeValue<string> value = attribute.DecodeValue(new StringsOnly());
            var arguments = (ImmutableArray<CustomAttributeTypedArgument<string>>)value.FixedArguments[0].Value!;
            locales.AddRange(arguments.Select(argument => (string)argument.Value!));
        }

        Assert.Contains("ja", locales);
    }

    /// <summary>
    /// Each sample checked with Narrator also gives its window <see cref="CldrLocales.Ja"/> among the supported locales: without it,
    /// the window picks English from a Japanese system's languages, though the assembly declares the Japanese words.
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Buttons.dll, Selection.dll, Status.dll, Containers.dll, PageStack.dll, Commands.dll, Columns.dll, Navigation.dll,
    ///   TabOverview.dll, Dialogs.dll, Docking.dll, People.dll, Calendar.dll, TitleBar.dll, TextInput.dll, Todo.dll, and Colors.dll beside the tests,
    ///   read as files, as above.
    ///
    /// Steps:
    /// - In each method body of the assembly, find the call of <c>CldrLocales.get_Ja</c> and of <c>WindowOptions.set_SupportedLocales</c>
    ///   by their tokens in the IL.
    ///
    /// Expected:
    /// - One method reads <see cref="CldrLocales.Ja"/> before it sets <see cref="WindowOptions.SupportedLocales"/>, as the
    ///   collection expression <c>[CldrLocales.En, CldrLocales.Ja]</c> given to the property compiles.
    /// </remarks>
    /// <param name="sample">The sample's assembly file.</param>
    [Theory]
    [InlineData("Buttons.dll")]
    [InlineData("Selection.dll")]
    [InlineData("Status.dll")]
    [InlineData("Containers.dll")]
    [InlineData("Colors.dll")]
    [InlineData("Commands.dll")]
    [InlineData("Columns.dll")]
    [InlineData("Navigation.dll")]
    [InlineData("TabOverview.dll")]
    [InlineData("PageStack.dll")]
    [InlineData("Dialogs.dll")]
    [InlineData("Docking.dll")]
    [InlineData("People.dll")]
    [InlineData("Calendar.dll")]
    [InlineData("TitleBar.dll")]
    [InlineData("Todo.dll")]
    [InlineData("TextInput.dll")]
    public void NarratorSample_SupportsJapanese(string sample)
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, sample));
        using var pe = new PEReader(file);
        MetadataReader metadata = pe.GetMetadataReader();
        int ja = TokenOf(metadata, nameof(CldrLocales), "get_Ja");
        int supported = TokenOf(metadata, nameof(WindowOptions), "set_SupportedLocales");
        Assert.NotEqual(0, ja);
        Assert.NotEqual(0, supported);

        bool found = false;
        foreach (MethodDefinitionHandle handle in metadata.MethodDefinitions)
        {
            int rva = metadata.GetMethodDefinition(handle).RelativeVirtualAddress;
            if (rva == 0)
            {
                continue;
            }

            byte[] il = pe.GetMethodBody(rva).GetILBytes()!;
            int read = IndexOfCall(il, ja);
            found |= read >= 0 && IndexOfCall(il, supported) > read;
        }

        Assert.True(found, $"{sample} sets no SupportedLocales with CldrLocales.Ja.");
    }

    // The token of the member reference with the type's and the member's names, or 0.
    private static int TokenOf(MetadataReader metadata, string typeName, string memberName)
    {
        foreach (MemberReferenceHandle handle in metadata.MemberReferences)
        {
            MemberReference member = metadata.GetMemberReference(handle);
            if (
                member.Parent.Kind == HandleKind.TypeReference
                && metadata.GetString(member.Name) == memberName
                && metadata.GetString(metadata.GetTypeReference((TypeReferenceHandle)member.Parent).Name) == typeName
            )
            {
                return MetadataTokens.GetToken(handle);
            }
        }

        return 0;
    }

    // The index of the first call or callvirt (0x28, 0x6F) of the token in the IL, or -1.
    private static int IndexOfCall(byte[] il, int token)
    {
        for (int i = 0; i + 4 < il.Length; i++)
        {
            if ((il[i] == 0x28 || il[i] == 0x6F) && BitConverter.ToInt32(il, i + 1) == token)
            {
                return i;
            }
        }

        return -1;
    }

    // Decodes the argument of MessageLocalesAttribute(params string[]): a string array, and nothing else.
    private sealed class StringsOnly : ICustomAttributeTypeProvider<string>
    {
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();

        public string GetSZArrayType(string elementType) => elementType + "[]";

        public string GetSystemType() => "Type";

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) =>
            throw new NotSupportedException();

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => throw new NotSupportedException();

        public string GetTypeFromSerializedName(string name) => name;

        public PrimitiveTypeCode GetUnderlyingEnumType(string type) => throw new NotSupportedException();

        public bool IsSystemType(string type) => type == "Type";
    }
}
