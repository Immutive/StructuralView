using System.Drawing;
using System.Windows.Forms;

namespace Immutive.StructuralView.WinForms;

public sealed partial class StructureEditor : UserControl
{
    private readonly FlowLayoutPanel content = new()
    {
        Dock = DockStyle.Fill, AutoScroll = true, WrapContents = false, FlowDirection = FlowDirection.TopDown
    };

    private readonly Label summary = new() { AutoSize = true, Visible = false, UseMnemonic = false };

    private StructureEditor()
    {
        Controls.Add(content);
        content.Controls.Add(summary);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing) Detach();
        base.Dispose(disposing);
    }

    private void ShowSummary(string? message)
    {
        summary.Text = message ?? "";
        summary.Visible = message != null;
    }

    private void ReplaceLines()
    {
        content.SuspendLayout();
        try
        {
            while (content.Controls.Count > 1) content.Controls[1].Dispose();
            string group = "";
            foreach (var line in lines)
            {
                if (line.Entry.Group != group)
                {
                    group = line.Entry.Group;
                    if (group.Length != 0) content.Controls.Add(new Label
                    {
                        Text = group, AutoSize = true, UseMnemonic = false, ForeColor = SystemColors.HotTrack
                    });
                }
                content.Controls.Add(line.Panel);
            }
        }
        finally { content.ResumeLayout(); }
    }

    private sealed class GuardedTextBox(Func<bool> copy) : TextBox
    {
        protected override void WndProc(ref Message m)
        {
            if (m.Msg is 0x0300 or 0x0301 && !copy()) return; // WM_CUT, WM_COPY
            base.WndProc(ref m);
        }
    }

    private sealed class Line
    {
        internal Entry Entry;
        internal readonly FlowLayoutPanel Panel = new() { AutoSize = true, WrapContents = false };
        private readonly Label label = new() { Width = 116, AutoEllipsis = true, UseMnemonic = false };
        private readonly Label detail = new() { AutoSize = true, UseMnemonic = false };
        private readonly Button undo = new() { AutoSize = true };
        private readonly TextBox? text;
        private readonly CheckBox? check;

        internal void Reveal()
        {
            Control input = (Control?)text ?? check!;
            if (Panel.Parent is ScrollableControl container) container.ScrollControlIntoView(Panel);
            input.Focus();
        }

        internal Line(StructureEditor owner, Entry entry)
        {
            Entry = entry;
            Panel.Controls.Add(label);
            if (entry.Boolean)
            {
                check = new() { Width = 145, AccessibleName = entry.Label };
                check.CheckedChanged += (_, _) => owner.Input(this, check.Checked.ToString());
                Panel.Controls.Add(check);
            }
            else
            {
                text = new GuardedTextBox(() => Entry.Access.CanCopy) { Width = 145, AccessibleName = entry.Label };
                text.TextChanged += (_, _) => owner.Input(this, text.Text);
                text.Leave += (_, _) => owner.RenderCurrent(this);
                Panel.Controls.Add(text);
            }
            undo.Click += (_, _) => owner.Undo(this);
            Panel.Controls.Add(undo);
            Panel.Controls.Add(detail);
        }

        internal void ShowValue(bool update)
        {
            label.Text = Entry.Caption;
            detail.Text = Entry.Detail;
            undo.Text = Entry.Undo;
            undo.AccessibleName = Entry.Label + " · " + Entry.Undo;
            undo.Enabled = Entry.Access.CanEdit;
            undo.Visible = Entry.Original != null || Entry.Cell?.IsInvalid == true;
            if (text != null)
            {
                text.Enabled = Entry.Access.Focusable;
                text.ReadOnly = !Entry.Access.CanEdit;
                if (update && text.Text != Entry.Text) text.Text = Entry.Text;
            }
            if (check != null)
            {
                check.Enabled = Entry.Access.CanEdit;
                if (update) check.Checked = bool.TryParse(Entry.Text, out var value) && value;
            }
        }
    }
}
