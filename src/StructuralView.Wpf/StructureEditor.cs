using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Immutive.StructuralView.Wpf;

public sealed partial class StructureEditor : UserControl, IDisposable
{
    private readonly StackPanel panel = new();

    private readonly TextBlock summary = new() { Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap };

    private StructureEditor()
    {
        Content = new ScrollViewer { Content = panel, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(summary);
    }

    /// <summary>Detach this view from its session.</summary>
    public void Dispose()
    {
        Detach();
        IsEnabled = false;
    }

    private void ShowSummary(string? message)
    {
        summary.Text = message ?? "";
        summary.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ReplaceLines()
    {
        panel.Children.Clear();
        panel.Children.Add(summary);
        string group = "";
        foreach (var line in lines)
        {
            if (line.Entry.Group != group)
            {
                group = line.Entry.Group;
                if (group.Length != 0) panel.Children.Add(new TextBlock
                    { Text = group, FontWeight = FontWeights.Bold, Margin = new Thickness(5) });
            }
            panel.Children.Add(line.Panel);
        }
    }

    private sealed class Line
    {
        internal Entry Entry;
        internal readonly StackPanel Panel = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(5) };
        private readonly TextBlock label = new() { Width = 116, TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock detail = new() { Margin = new Thickness(5, 0, 0, 0) };
        private readonly Button undo = new() { MinWidth = 65, Margin = new Thickness(5, 0, 0, 0) };
        private readonly TextBox? text;
        private readonly CheckBox? check;

        internal void Reveal()
        {
            Control input = (Control?)text ?? check!;
            input.BringIntoView();
            input.Focus();
        }

        internal Line(StructureEditor owner, Entry entry)
        {
            Entry = entry;
            Panel.Children.Add(label);
            if (entry.Boolean)
            {
                check = new() { Width = 145 };
                AutomationProperties.SetName(check, entry.Label);
                check.Click += (_, _) => owner.Input(this, (check.IsChecked == true).ToString());
                Panel.Children.Add(check);
            }
            else
            {
                text = new() { Width = 145 };
                AutomationProperties.SetName(text, entry.Label);
                DataObject.AddCopyingHandler(text, (_, e) => { if (!Entry.Access.CanCopy) e.CancelCommand(); });
                text.TextChanged += (_, _) => owner.Input(this, text.Text);
                text.LostKeyboardFocus += (_, _) => owner.RenderCurrent(this);
                Panel.Children.Add(text);
            }
            undo.Click += (_, _) => owner.Undo(this);
            Panel.Children.Add(undo);
            Panel.Children.Add(detail);
        }

        internal void ShowValue(bool update)
        {
            label.Text = Entry.Caption;
            detail.Text = Entry.Detail;
            undo.Content = Entry.Undo;
            System.Windows.Automation.AutomationProperties.SetName(undo, Entry.Label + " · " + Entry.Undo);
            undo.IsEnabled = Entry.Access.CanEdit;
            undo.Visibility = Entry.Original != null || Entry.Cell?.IsInvalid == true ? Visibility.Visible : Visibility.Collapsed;
            if (text != null)
            {
                text.IsEnabled = Entry.Access.Focusable;
                text.IsReadOnly = !Entry.Access.CanEdit;
                if (update && text.Text != Entry.Text) text.Text = Entry.Text;
            }
            if (check != null)
            {
                check.IsEnabled = Entry.Access.CanEdit;
                if (update) check.IsChecked = bool.TryParse(Entry.Text, out var value) && value;
            }
        }
    }
}
