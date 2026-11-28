using System;
using System.Drawing;
using System.Windows.Forms;
using MyFirstProject.Shared.UI;
using WinFormsButton = System.Windows.Forms.Button;
using WinFormsLabel = System.Windows.Forms.Label;

namespace MyFirstProject.Commands.AT.KiemTraPropertySet
{
    public partial class KiemTraPropertySetForm
    {
        // Nút chỉ lấy chỗ trong hàng chọn, không thu hẹp các ComboBox ở hàng khác.
        private static Control BuildPickRow(WinFormsLabel summary, WinFormsButton pick, ToolTip toolTip, string? pickTooltip = null)
        {
            var row = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2, RowCount = 1, Margin = Padding.Empty
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            summary.AutoSize = false;
            summary.AutoEllipsis = true;
            summary.Dock = DockStyle.Fill;
            summary.TextAlign = ContentAlignment.MiddleLeft;
            toolTip.SetToolTip(summary, summary.Text);
            summary.TextChanged += (_, _) => toolTip.SetToolTip(summary, summary.Text);
            if (!string.IsNullOrWhiteSpace(pickTooltip))
            {
                toolTip.SetToolTip(pick, pickTooltip);
            }
            pick.Margin = new Padding(8, 2, 0, 2);
            row.Controls.Add(summary, 0, 0);
            row.Controls.Add(pick, 1, 0);
            return row;
        }

        private static Control BuildChecklistContainer(string title, CheckedListBox listBox, int listHeight,
            params (string Text, Action OnClick)[] links)
        {
            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1, RowCount = 3, Margin = new Padding(0, 4, 0, 2)
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, listHeight));
            var caption = FormBuilder.Label(title);
            caption.Margin = new Padding(3, 2, 0, 0);
            panel.Controls.Add(caption, 0, 0);

            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true, Margin = Padding.Empty
            };
            foreach (var (text, onClick) in links)
            {
                var link = new LinkLabel
                {
                    Text = text, UseMnemonic = false, AutoSize = true, Margin = new Padding(3, 2, 8, 3)
                };
                link.LinkClicked += (_, _) => onClick();
                actions.Controls.Add(link);
            }
            panel.Controls.Add(actions, 0, 1);
            listBox.HorizontalScrollbar = true;
            listBox.Margin = Padding.Empty;
            panel.Controls.Add(listBox, 0, 2);
            return panel;
        }
    }
}
