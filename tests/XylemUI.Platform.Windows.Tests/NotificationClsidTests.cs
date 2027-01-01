namespace XylemUI.Platform.Windows.Tests;

// The CLSID of the notification activator (row D6, design §6.0.3, "HKCU に書く物"): a name-based UUID of version 5.
public sealed class NotificationClsidTests
{
    /// <summary>
    /// The UUID of a name is RFC 9562's version 5, and the CLSID of an app's ID is the same at every call and differs between IDs
    /// (design §6.0.3, "HKCU に書く物").
    /// </summary>
    /// <remarks>
    /// Preconditions:
    /// - None.
    ///
    /// Steps:
    /// - Make the UUID of "www.example.com" in the DNS namespace; make the CLSID of "Contoso.Notes" twice and of "Contoso.Mail".
    ///
    /// Expected:
    /// - The first is 2ed6657d-e927-568b-95e1-2665a8aea6a2, as Python's <c>uuid.uuid5</c> gives it.
    /// - The two CLSIDs of "Contoso.Notes" are equal, of version 5, and differ from that of "Contoso.Mail".
    /// </remarks>
    [Fact]
    public void NameBased_IsVersion5_AndTheSameForTheSameId()
    {
        var dns = new Guid("6ba7b810-9dad-11d1-80b4-00c04fd430c8");

        Guid example = NotificationClsid.NameBased(dns, "www.example.com");
        Guid notes = NotificationClsid.Of("Contoso.Notes");

        Assert.Equal(new Guid("2ed6657d-e927-568b-95e1-2665a8aea6a2"), example);
        Assert.Equal(notes, NotificationClsid.Of("Contoso.Notes"));
        Assert.Equal('5', notes.ToString()[14]);
        Assert.NotEqual(notes, NotificationClsid.Of("Contoso.Mail"));
    }
}
