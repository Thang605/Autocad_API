using System;
using System.Linq;
using System.Windows.Input;
using Autodesk.Windows;
using MyFirstProject;

// Chỉ kiểm tra đối tượng giao diện WPF, không đăng ký lệnh hay nạp add-in vào CAD.
internal static class Program
{
    [STAThread]
    private static int Main()
    {
        try { Verify(); return 0; }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static void Verify()
    {
        var other = new RibbonTab { Title = "Home" };
        var command = new Recorder();
        Check(McpBridgeRibbonPanel.Attach(new[] { other }, command) == null && other.Panels.Count == 0,
              "Không thay đổi thẻ khác khi chưa có Add-ins");

        foreach (var tab in new[] {
            new RibbonTab { Id = "ID_Civil3DAddins", Title = "Tiện ích" },
            new RibbonTab { Id = "ID_ADDINSTAB", Title = "Tiện ích" },
            new RibbonTab { Id = "RBN_00012112", Title = "Tiện ích" },
            new RibbonTab { Title = "Add-ins" } })
        {
            var existing = new RibbonPanel { Source = new RibbonPanelSource { Title = "Khác" } };
            tab.Panels.Add(existing);
            var tabs = new[] { other, tab };
            Check(McpBridgeRibbonPanel.Attach(tabs, command) == tab, "Tìm thẻ Add-ins: " + tab.Id);
            var current = new Recorder();
            McpBridgeRibbonPanel.Attach(tabs, current);
            Check(tab.Panels.Count == 2 && other.Panels.Count == 0, "Nạp lại không nhân đôi nhóm");
            var panel = tab.Panels.Single(p => p != existing);
            var button = (RibbonButton)panel.Source.Items.Single();
            Check(button.Text == "MCP Bridge" && button.ShowText && button.LargeImage != null, "Nhãn và biểu tượng");
            Check(command.Count == 0 && current.Count == 0, "Đăng ký không chạy lệnh");
            button.CommandHandler.Execute(button.CommandParameter);
            Check(current.Count == 1 && command.Count == 0, "Một lần bấm chỉ gọi bộ xử lý hiện tại");
            McpBridgeRibbonPanel.Detach(tab);
            Check(tab.Panels.Single() == existing, "Chỉ gỡ nhóm MCP");
        }
        Console.WriteLine("Đạt kiểm tra nút MCP Bridge trên các đối tượng Ribbon độc lập.");
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
    }

    private sealed class Recorder : ICommand
    {
        internal int Count { get; private set; }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => Count++;
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}
