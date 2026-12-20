using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.UI;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MyFirstProject.Commands.CT.TaoCongTrinh;

internal static class TaoCongTrinhService
{
    // Chạy đồng bộ trên luồng CAD. Không sửa DWG; không mang DBObject sang luồng xử lý tệp.
    public static void CheckDrawing(ObjectId drawing, TaoCongTrinhOptions? options)
    {
        var documents = Application.DocumentManager;
        var doc = documents.MdiActiveDocument;
        if (doc == null || doc.IsDisposed || !PersistentState.IsAlive(drawing, doc.Database))
            throw new InvalidOperationException("Bản vẽ đã đổi hoặc đóng. Hãy mở lại lệnh.");
        using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            if (tr.GetObject(drawing, OpenMode.ForRead) is not BlockTable)
                throw new InvalidOperationException("Không kiểm tra được bản vẽ hiện thời.");
            tr.Commit();
        }
        if (options == null || options.Project.Files.Count == 0) return;
        var open = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Document active in documents)
            if (!active.IsDisposed && Path.IsPathFullyQualified(active.Name)) open.Add(Path.GetFullPath(active.Name));
        int row = 0;
        foreach (var file in options.Project.Files)
        {
            row++;
            if (open.Contains(Path.GetFullPath(file.Source)))
                throw new IOException($"Tệp {row}: hãy lưu và đóng bản vẽ trước khi sao chép: {file.Source}");
        }
    }

    public static ProjectPlan Preview(TaoCongTrinhOptions options) => Preview(options, CancellationToken.None);

    public static ProjectPlan Preview(TaoCongTrinhOptions options, CancellationToken token) =>
        RoadProject.Preview(options.Project, token);

    public static ProjectResult Apply(ProjectPlan plan, CancellationToken token) => RoadProject.Apply(plan, token);
}
