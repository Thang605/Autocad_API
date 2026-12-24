using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Autodesk.Windows;
using Media = System.Windows.Media;

namespace MyFirstProject;

/// <summary>Chỉ tạo giao diện; không mở Bridge hoặc thay đổi quyền khi nạp Ribbon.</summary>
internal static class McpBridgeRibbonPanel
{
    private const string PanelId = "Civil3DTools_McpBridgePanel";
    private const string ButtonId = "Civil3DTools_McpBridgeButton";

    internal static RibbonTab? Attach(IEnumerable<RibbonTab> tabs, ICommand command)
    {
        // UID gốc của C3D.cuix, acad.cuix và bí danh dùng chung trong 2027.
        var tab = tabs.FirstOrDefault(t => IsAddIns(t.Id) || IsAddIns(t.UID))
               ?? tabs.FirstOrDefault(t => string.Equals(t.Title, "Add-ins", StringComparison.OrdinalIgnoreCase));
        if (tab == null) return null;

        var source = tab.Panels.FirstOrDefault(p => p.Source?.Id == PanelId)?.Source;
        var button = source?.Items.OfType<RibbonButton>().FirstOrDefault(b => b.Id == ButtonId);
        if (button != null)
        {
            button.CommandHandler = command;
            return tab;
        }

        var icon = CreateIcon();
        var target = source ?? new RibbonPanelSource { Id = PanelId, Title = "Civil 3D Tools" };
        target.Items.Add(new RibbonButton
        {
            Id = ButtonId,
            Text = "MCP Bridge",
            ShowText = true,
            ShowImage = true,
            Image = icon,
            LargeImage = icon,
            Orientation = System.Windows.Controls.Orientation.Vertical,
            Size = RibbonItemSize.Large,
            ToolTip = "Khởi động hoặc mở bảng điều khiển MCP Bridge để xem trạng thái và quyền kết nối.",
            CommandHandler = command
        });
        if (source == null) tab.Panels.Add(new RibbonPanel { Source = target });
        return tab;
    }

    internal static void Detach(RibbonTab tab)
    {
        var panel = tab.Panels.FirstOrDefault(p => p.Source?.Id == PanelId);
        if (panel != null) tab.Panels.Remove(panel);
    }

    private static bool IsAddIns(string? id) =>
        string.Equals(id, "ID_Civil3DAddins", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(id, "ID_ADDINSTAB", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(id, "RBN_00012112", StringComparison.OrdinalIgnoreCase);

    private static Media.DrawingImage CreateIcon()
    {
        // Hai mắt xích trên nền xanh, giữ nét ở các tỷ lệ hiển thị khác nhau.
        var group = new Media.DrawingGroup();
        using (var dc = group.Open())
        {
            var blue = new Media.SolidColorBrush(Media.Color.FromRgb(23, 103, 171));
            dc.DrawRoundedRectangle(blue, null, new System.Windows.Rect(0, 0, 32, 32), 6, 6);
            var pen = new Media.Pen(Media.Brushes.White, 2.6)
            {
                StartLineCap = Media.PenLineCap.Round, EndLineCap = Media.PenLineCap.Round
            };
            dc.DrawGeometry(null, pen, Media.Geometry.Parse(
                "M 13,12 L 17,8 A 5,5 0 0 1 24,15 L 20,19 M 19,20 L 15,24 A 5,5 0 0 1 8,17 L 12,13 M 12,20 L 20,12"));
        }
        var image = new Media.DrawingImage(group);
        image.Freeze();
        return image;
    }
}
