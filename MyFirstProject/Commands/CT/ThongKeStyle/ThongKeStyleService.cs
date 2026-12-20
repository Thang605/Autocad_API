using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices.Styles;
using MyFirstProject.Shared.UI;
using System.Reflection;
using System.Text.RegularExpressions;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using Document = Autodesk.AutoCAD.ApplicationServices.Document;

namespace MyFirstProject.Commands.CT.ThongKeStyle;

internal static class ThongKeStyleService
{
    internal static string BlockReason(Document doc)
    {
        if (doc.IsDisposed || doc != Application.DocumentManager.MdiActiveDocument)
            return "Bản vẽ hiện hành đã thay đổi. Hãy chạy lại lệnh.";
        if (StyleRow.IsTemplate(doc.Name) || StyleRow.IsTemplate(doc.Database.Filename))
            return "Tên bản vẽ được bảo vệ. Dùng SAVEAS tạo bản sao khác tên rồi chạy lại lệnh để xóa.";
        return doc.IsReadOnly ? "Bản vẽ chỉ đọc. Hãy tạo bản sao có quyền ghi." : "";
    }

    // Chỉ duyệt các nhánh collection công khai của CivilDocument.Styles, không dò DBObject tùy ý.
    private static void Visit(object node, string path, Action<string, StyleCollectionBase> visit,
        List<string> warnings)
    {
        foreach (var property in node.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            var type = property.PropertyType;
            if (!typeof(StyleCollectionBase).IsAssignableFrom(type) && !typeof(LabelStylesNode).IsAssignableFrom(type)
                && type != typeof(BandStylesRoot) && type != typeof(LabelSetStylesRoot) && type != typeof(TableStylesRoot))
                continue;
            // Các danh mục và tiêu chí cũng kế thừa StyleCollectionBase nhưng không phải kiểu hiển thị.
            if (property.Name is "PartsListSet" or "QuantityTakeoffCriterias" or "GradingCriteriaSets"
                or "AlignmentDesignCheckSets" or "ProfileDesignCheckSets") continue;
            if (property.Name == "GradeBreadLabelStyles") continue; // Alias cũ của GradeBreakLabelStyles.
            string group = path + Regex.Replace(property.Name, "(?<=[a-z])(?=[A-Z])", " ");
            try
            {
                var value = property.GetValue(node) ?? throw new InvalidOperationException("Thiếu nhóm");
                if (value is StyleCollectionBase collection) visit(group, collection);
                else Visit(value, group + " / ", visit, warnings);
            }
            catch (Exception e) { warnings.Add($"{group}: {e.GetBaseException().Message}"); }
        }
        if (node is LabelStylesRoot labels)
        {
            try { Visit(labels.GetSurveyLabelStyles(), path + "Survey / ", visit, warnings); }
            catch (Exception e) { warnings.Add($"Survey: {e.Message}"); }
        }
    }

    private static StyleRow ReadRow(Transaction tr, ObjectId id, string group)
    {
        var style = tr.GetObject(id, OpenMode.ForRead) as StyleBase
            ?? throw new InvalidOperationException("Không phải StyleBase");
        var name = style.Name;
        try
        {
            var label = style as LabelStyle;
            var parent = label?.ParentLabelStyleId ?? ObjectId.Null;
            return new StyleRow(id.Handle.Value, group, name, parent.IsNull ? 0 : parent.Handle.Value,
                style.IsUsed, label is not null && label.ChildrenCount != 0);
        }
        catch (Exception e) { return new StyleRow(id.Handle.Value, group, name, 0, null, false, e.Message); }
    }

    private static IEnumerable<ObjectId> Members(StyleCollectionBase collection)
    {
        foreach (ObjectId id in collection) yield return id;
        if (collection is not LabelStyleCollection labels || labels.Count == 0) yield break;
        using var children = labels.GetDescendantIds();
        foreach (ObjectId id in children) yield return id;
    }

    private static StyleReport Scan(Database db, Transaction tr, Dictionary<string, StyleCollectionBase>? groups = null)
    {
        var rows = new List<StyleRow>();
        var seen = new HashSet<ObjectId>();
        var warnings = new List<string>();
        Visit(CivilDocument.GetCivilDocument(db).Styles, "", (group, collection) =>
        {
            groups?.Add(group, collection);
            foreach (var id in Members(collection))
            {
                if (!seen.Add(id)) continue;
                try
                {
                    if (!PersistentState.IsAlive(id, db)) throw new InvalidOperationException("ID không hợp lệ");
                    rows.Add(ReadRow(tr, id, group));
                }
                catch (Exception e) { warnings.Add($"{group} ({id}): {e.Message}"); }
            }
        }, warnings);
        return new StyleReport(rows.OrderBy(x => x.Group).ThenBy(x => x.Name).ToArray(), warnings.ToArray());
    }

    internal static StyleReport Read(Database db)
    {
        using var tr = db.TransactionManager.StartTransaction();
        var report = Scan(db, tr);
        tr.Commit();
        return report;
    }

    // Cả lô trong một giao dịch. Không dùng Erase, không thay style và không purge dây chuyền.
    internal static void Delete(Document doc, string drawing, StyleRow[] selected)
    {
        string blocked = BlockReason(doc);
        if (blocked.Length > 0) throw new InvalidOperationException(blocked);
        if (doc.Name != drawing || selected.Length == 0) throw new InvalidOperationException("Sai bản vẽ hoặc chưa chọn style.");
        var db = doc.Database;
        using var tr = db.TransactionManager.StartTransaction();
        var groups = new Dictionary<string, StyleCollectionBase>();
        var before = Scan(db, tr, groups);
        if (!before.Complete) throw new InvalidOperationException("Không đọc đủ danh sách style để kiểm tra.");
        var expected = before.Rows.ToDictionary(x => x.Handle);
        foreach (var item in selected)
        {
            try
            {
                if (!expected.Remove(item.Handle, out var row) || !item.CanRemove(row))
                    throw new InvalidOperationException("Style đã thay đổi, đang dùng hoặc bị khóa.");
                var id = db.GetObjectId(false, new Handle(item.Handle), 0);
                if (!PersistentState.IsAlive(id, db) || !item.CanRemove(ReadRow(tr, id, item.Group)))
                    throw new InvalidOperationException("Không xác minh được style.");
                RemoveOne(tr, id, groups[item.Group], item);
            }
            catch (Exception e) { throw new InvalidOperationException($"{item.Group} / {item.Name}: {e.Message}", e); }
        }
        var after = Scan(db, tr);
        if (!after.MatchesRemaining(expected))
            throw new InvalidOperationException("Danh sách sau khi xóa không khớp với các mục đã xác nhận.");
        tr.Commit();
    }

    private static void RemoveOne(Transaction tr, ObjectId id, StyleCollectionBase collection, StyleRow item)
    {
        var style = (StyleBase)tr.GetObject(id, OpenMode.ForWrite);
        if (item.Parent == 0)
        {
            if (!collection.Contains(id) || collection[item.Name] != id)
                throw new InvalidOperationException("Style không đúng nhóm.");
            collection.Remove(item.Name);
            return;
        }
        var label = (LabelStyle)style;
        var parent = (LabelStyle)tr.GetObject(label.ParentLabelStyleId, OpenMode.ForWrite);
        if (parent.Handle.Value != item.Parent || parent[item.Name] != id)
            throw new InvalidOperationException("Nhãn không đúng nhãn cha.");
        parent.RemoveChild(item.Name);
    }
}
