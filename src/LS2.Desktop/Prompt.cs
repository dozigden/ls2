using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace LS2.Desktop;

internal enum Choice { Cancel, Accept, Discard }

internal static class Prompt
{
    public static Task<Choice> Ask(Window owner, string title, string message, string primary, bool allowDiscard)
    {
        var dialog = new Window
        {
            Title = title, Width = 440, SizeToContent = SizeToContent.Height, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false
        };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8
        };
        void Add(string text, Choice choice)
        {
            var button = new Button { Content = text, IsCancel = choice == Choice.Cancel };
            if (choice == Choice.Accept) button.Classes.Add("accent");
            button.Click += (_, _) => dialog.Close(choice);
            buttons.Children.Add(button);
        }
        Add("Cancel", Choice.Cancel);
        if (allowDiscard) Add("Discard", Choice.Discard);
        Add(primary, Choice.Accept);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(22), Spacing = 22,
            Children = { new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap }, buttons }
        };
        return dialog.ShowDialog<Choice>(owner);
    }
}
