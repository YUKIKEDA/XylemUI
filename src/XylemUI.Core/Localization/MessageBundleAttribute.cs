using System.ComponentModel;

namespace XylemUI;

/// <summary>
/// Names a locale of a message dictionary that a library gives, and the generated method that adds it (design §4.11, "アセンブリを
/// またぐ辞書"). The source generator of <c>XylemUI.Generators</c> writes one for each locale of a library's own dictionaries but
/// their templates, and for each locale of a library's <see cref="MessageTranslationsAttribute"/>; an app's generator reads them
/// from the assemblies the app references and calls the methods of the locales the app declares in its module initializer. Code
/// does not write this attribute.
/// </summary>
/// <param name="dictionary">The dictionary's base class.</param>
/// <param name="locale">The locale's tag, as its ARB file gives it.</param>
/// <param name="registration">The generated class of the method.</param>
/// <param name="method">The name of the public static method of <paramref name="registration"/> that adds the locale to
/// <see cref="MessageBundles"/>.</param>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class MessageBundleAttribute(Type dictionary, string locale, Type registration, string method) : Attribute
{
    /// <summary>
    /// Gets the dictionary's base class.
    /// </summary>
    public Type Dictionary { get; } = dictionary;

    /// <summary>
    /// Gets the locale's tag.
    /// </summary>
    public string Locale { get; } = locale;

    /// <summary>
    /// Gets the generated class of the method.
    /// </summary>
    public Type Registration { get; } = registration;

    /// <summary>
    /// Gets the name of the method that adds the locale.
    /// </summary>
    public string Method { get; } = method;
}
