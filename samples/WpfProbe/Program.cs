// The comparison of row AX5's probe (Issue #1768), not to be merged: a WPF window whose buttons raise UIA notification events from
// their own automation peers, a form a screen reader is known to take.
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace WpfProbe;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var panel = new StackPanel();
        panel.Children.Add(Make("one", b => Raise(b, "Whale one", AutomationNotificationProcessing.All)));
        panel.Children.Add(Make("same", b => Raise(b, "Whale one", AutomationNotificationProcessing.All)));
        panel.Children.Add(Make("two", b =>
            {
                Raise(b, "Whale first", AutomationNotificationProcessing.All);
                Raise(b, "Whale second", AutomationNotificationProcessing.All);
            }));
        panel.Children.Add(Make("important", b => Raise(b, "Whale important", AutomationNotificationProcessing.ImportantAll)));
        panel.Children.Add(Make("two ids", b =>
            {
                Raise(b, "Whale third", AutomationNotificationProcessing.All, "one");
                Raise(b, "Whale fourth", AutomationNotificationProcessing.All, "two");
            }));
        panel.Children.Add(Make("two empty", b =>
            {
                Raise(b, "Whale fifth", AutomationNotificationProcessing.All, "");
                Raise(b, "Whale sixth", AutomationNotificationProcessing.All, "");
            }));
        panel.Children.Add(Make("two later", async b =>
            {
                Raise(b, "Whale seventh", AutomationNotificationProcessing.All);
                await Task.Delay(300);
                Raise(b, "Whale eighth", AutomationNotificationProcessing.All);
            }));
        var window = new Window
        {
            Title = "WpfProbe",
            Width = 420,
            Height = 320,
            Content = panel,
        };
        window.Loaded += (_, _) => ((UIElement)panel.Children[0]).Focus();
        new Application().Run(window);
    }

    private static Button Make(string name, Action<Button> click)
    {
        var button = new Button { Content = name };
        button.Click += (_, _) => click(button);
        return button;
    }

    private static void Raise(Button button, string text, AutomationNotificationProcessing processing, string id = "probe") =>
        UIElementAutomationPeer.CreatePeerForElement(button).RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted, processing, text, id);
}
