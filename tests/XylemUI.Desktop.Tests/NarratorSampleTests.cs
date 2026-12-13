using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace XylemUI.Desktop.Tests;

/// <summary>
/// The samples a person checks with a screen reader on a Japanese system (docs/conventions.md: samples/Buttons,
/// samples/Selection, and samples/Status) declare Japanese, so that their windows give UIA the parts' words in Japanese.
/// </summary>
public sealed class NarratorSampleTests
{
    /// <summary>
    /// Each sample checked with Narrator declares ja in its <see cref="MessageLocalesAttribute"/>: without it, the window gives UIA
    /// the English words, which Narrator on a Japanese system read as "レーティング スライダー" (issue #1043, item 6).
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - Buttons.dll, Selection.dll, and Status.dll beside the tests, read as files: loading them would run their module initializers, which
    ///   set the windows' root wrapper once in a process.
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
