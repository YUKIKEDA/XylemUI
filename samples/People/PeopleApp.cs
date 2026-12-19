using XylemUI;
using XylemUI.Primitives;
using XylemUI.Theme.Fluent;
using static XylemUI.Elements;

namespace People;

/// <summary>
/// The app of the real-machine check of row B11's people parts (design §13.1, "そのほかの組"): an avatar whose presence and activity
/// buttons change, a presence badge alone, a persona, and avatar groups spread, stacked, and as a pie, with a line of text that
/// says the avatar's state, so that what a screen reader reads can be compared.
/// </summary>
public static class PeopleApp
{
    private static readonly string[] Names =
    [
        "Kat Larrson",
        "Ada Lovelace",
        "Grace Hopper",
        "Mona Kane",
        "Alan Turing",
        "Edsger Dijkstra",
        "Barbara Liskov",
    ];

    /// <summary>
    /// Makes the root: the line of the state, the avatar and its buttons, the presence badge, the persona, then the three groups.
    /// </summary>
    /// <returns>The column.</returns>
    public static Element Root()
    {
        var presence = Signal.Create(PresenceStatus.Available);
        var activity = Signal.Create(AvatarActivity.Active);
        var away = Signal.Create(false);

        return Column(
                Text(
                    (ref text) =>
                    {
                        text.Write($"presence {presence.Get()}, out of office {(away.Get() ? "yes" : "no")}, activity {activity.Get()}");
                    }
                ),
                Fluent.Avatar(
                    new AvatarOptions
                    {
                        Name = "Mona Kane",
                        Size = 48,
                        Color = AvatarColor.Colorful,
                        Presence = presence,
                        OutOfOffice = away,
                        Activity = activity,
                    }
                ),
                Row(
                        Fluent.Button(Text("Available"), () => presence.Set(PresenceStatus.Available)),
                        Fluent.Button(Text("Busy"), () => presence.Set(PresenceStatus.Busy)),
                        Fluent.Button(Text("Away"), () => presence.Set(PresenceStatus.Away)),
                        Fluent.Button(Text("Out of office"), () => away.Set(!away.Get())),
                        Fluent.Button(Text("Active"), () =>
                            activity.Set(activity.Get() == AvatarActivity.Active ? AvatarActivity.Inactive : AvatarActivity.Active)
                        )
                    )
                    .Gap(8),
                Fluent.PresenceBadge(Signal.Create(PresenceStatus.DoNotDisturb)),
                Fluent.Persona(
                    new PersonaOptions
                    {
                        Name = "Kat Larrson",
                        SecondaryText = "Designer",
                        Presence = Signal.Create(PresenceStatus.Away),
                    }
                ),
                Fluent.AvatarGroup(People(7)),
                Fluent.AvatarGroup(People(7), new AvatarGroupOptions { Layout = AvatarGroupLayout.Stack }),
                Fluent.AvatarGroup(People(4), new AvatarGroupOptions { Layout = AvatarGroupLayout.Pie, Size = 56 })
            )
            .Gap(16)
            .Padding(16);
    }

    // The first people of the names, with no settings but the name.
    private static AvatarOptions[] People(int count) => [.. Names.Take(count).Select(static name => new AvatarOptions { Name = name })];
}
