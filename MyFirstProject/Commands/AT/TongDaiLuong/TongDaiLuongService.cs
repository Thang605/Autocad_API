using System;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Extensions;
using MyFirstProject.Shared.UI;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MyFirstProject.Commands.AT.TongDaiLuong;

/// <summary>Executes existing totals with one transaction and shared field composition.</summary>
public static class TongDaiLuongService
{
    /// <summary>Validates drawing ownership before preserving the selected legacy output path.</summary>
    public static void Execute(Document document, TongDaiLuongOptions options)
    {
        var db = document.Database;
        if (Application.DocumentManager.MdiActiveDocument?.Database.BlockTableId != db.BlockTableId)
            throw new InvalidOperationException("Bản vẽ đã thay đổi. Hãy mở lại lệnh.");
        if (options.SourceIds.Length == 0 || options.SourceIds.Any(id => !PersistentState.IsAlive(id, db)))
            throw new InvalidOperationException("Đối tượng nguồn không còn hợp lệ.");
        var preset = options.Preset;
        using Transaction tr = db.TransactionManager.StartTransaction();
        foreach (var id in options.SourceIds)
        {
            var source = tr.GetObject(id, OpenMode.ForRead);
            if (preset.SourceFilter != null && source is not Dimension)
                throw new InvalidOperationException("Chế độ Measurement chỉ nhận Dimension.");
        }
        DBObject? target = null;
        if (!preset.CreateText)
        {
            if (!PersistentState.IsAlive(options.TargetId, db))
                throw new InvalidOperationException("Text/MText đích không còn hợp lệ.");
            target = tr.GetObject(options.TargetId, OpenMode.ForWrite);
            if (target is not DBText && target is not MText)
                throw new InvalidOperationException("Đích phải là Text hoặc MText.");
        }
        string existing = target switch { DBText text => text.TextString, MText text => text.Contents, _ => "" };
        string field = TongDaiLuongCore.Build(preset, options.SourceIds.Select(id => id.OldIdPtr.ToString()).ToArray(), existing);
        if (preset.CreateText)
            CreateLegacyText(options, field);
        else
        {
            if (target is DBText text) text.TextString = field;
            else if (target is MText mtext) mtext.Contents = field;
            document.Editor.Command("_UPDATEFIELD", options.TargetId);
        }
        tr.Commit();
    }

    /// <summary>Retains the original text helper, field update order and clipboard side effect.</summary>
    private static void CreateLegacyText(TongDaiLuongOptions options, string field)
    {
        UtilitiesCAD.CCreateLayer("TinhTong");
        if (options.Preset.CopyToClipboard)
        {
            UtilitiesCAD.CCreateText2(options.Point, 2, field, "TinhTong", "Standard");
            Clipboard.SetText(field);
        }
        else UtilitiesCAD.CCreateText(options.Point, 2, field, "TinhTong", "Standard");
    }
}