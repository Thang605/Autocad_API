using System;
using System.Windows.Input;
using Autodesk.AutoCAD.Ribbon;
using Autodesk.Windows;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MyFirstProject;

/// <summary>Gắn nút khi Ribbon sẵn sàng, kể cả sau khi đổi workspace hoặc nạp lại DLL.</summary>
internal static class McpBridgeRibbon
{
    private const string CleanupKey = "Civil3DTools.McpBridgeRibbon.Cleanup";
    private static readonly Action Cleanup = Unregister;
    private static RibbonPaletteSet? _palette;
    private static RibbonTab? _tab;

    internal static void Register()
    {
        try
        {
            // Mỗi DLL nạp lại có static riêng, còn AppDomain dùng chung trong tiến trình CAD.
            var domain = AppDomain.CurrentDomain;
            (domain.GetData(CleanupKey) as Action)?.Invoke();
            domain.SetData(CleanupKey, Cleanup);
            RibbonServices.RibbonPaletteSetCreated += OnRibbonCreated;
            OnRibbonCreated(null, EventArgs.Empty);
        }
        catch (Exception ex) { Report(ex); }
    }

    private static void OnRibbonCreated(object? sender, EventArgs args)
    {
        try
        {
            if (_palette != null) _palette.WorkspaceLoaded -= ScheduleAttach;
            _palette = RibbonServices.RibbonPaletteSet;
            if (_palette == null) return;
            _palette.WorkspaceLoaded += ScheduleAttach;
            ScheduleAttach(sender, args);
        }
        catch (Exception ex) { Report(ex); }
    }

    private static void ScheduleAttach(object? sender, EventArgs args)
    {
        // Không sửa danh sách panel trong lúc AutoCAD đang dựng lại giao diện.
        AcadApp.Idle -= OnIdle;
        AcadApp.Idle += OnIdle;
    }

    private static void OnIdle(object? sender, EventArgs args)
    {
        AcadApp.Idle -= OnIdle;
        try
        {
            var ribbon = _palette?.RibbonControl;
            if (ribbon == null) return;
            var previous = _tab;
            _tab = McpBridgeRibbonPanel.Attach(ribbon.Tabs, new OpenBridgeCommand());
            if (previous != null && previous != _tab) McpBridgeRibbonPanel.Detach(previous);
        }
        catch (Exception ex) { Report(ex); }
    }

    internal static void Unregister()
    {
        var domain = AppDomain.CurrentDomain;
        if (!ReferenceEquals(domain.GetData(CleanupKey), Cleanup)) return;
        domain.SetData(CleanupKey, null);
        try
        {
            AcadApp.Idle -= OnIdle;
            RibbonServices.RibbonPaletteSetCreated -= OnRibbonCreated;
            if (_palette != null) _palette.WorkspaceLoaded -= ScheduleAttach;
            if (_tab != null) McpBridgeRibbonPanel.Detach(_tab);
        }
        catch (Exception ex) { Report(ex); }
        finally { _palette = null; _tab = null; }
    }

    private static void Report(Exception ex)
    {
        System.Diagnostics.Trace.TraceWarning("MCP Bridge (Ribbon): {0}", ex.Message);
    }

    private sealed class OpenBridgeCommand : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }

        public bool CanExecute(object? parameter) => AcadApp.DocumentManager.MdiActiveDocument != null;

        public void Execute(object? parameter)
        {
            try
            {
                var doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                if (!doc.Editor.IsQuiescent || !string.IsNullOrEmpty(doc.CommandInProgress))
                {
                    doc.Editor.WriteMessage("\nHãy kết thúc lệnh hiện tại trước khi mở MCP Bridge.");
                    return;
                }
                doc.SendStringToExecute("AT_Khoi_Dong_Mcp_Bridge\n", false, false, true);
            }
            catch (Exception ex) { Report(ex); }
        }
    }
}
