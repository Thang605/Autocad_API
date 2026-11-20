using System;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.Civil;
using MyFirstProject.Shared.UI;

using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;

namespace MyFirstProject.Commands.CTP.ZoomVeAlignment
{
    /// <summary>
    /// Xử lý chọn ProfileView / Profile và zoom nhanh về Alignment liên kết.
    /// </summary>
    internal static class ZoomVeAlignmentService
    {
        private static ObjectId _lastSourceId = ObjectId.Null;

        public static void Execute(Database db, Editor ed)
        {
            ObjectId sourceId = TryGetPreselectedSource(db, ed);
            if (sourceId.IsNull)
            {
                sourceId = PromptForSource(db, ed);
            }

            if (!PersistentState.IsAlive(sourceId, db))
            {
                return;
            }

            ObjectId alignmentId;
            string alignmentName;
            string sourceName;

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                DBObject obj = tr.GetObject(sourceId, OpenMode.ForRead);
                alignmentId = AlignmentHelpers.TryResolveAlignmentId(obj);
                sourceName = GetDisplayName(obj);

                if (!PersistentState.IsAlive(alignmentId, db) ||
                    tr.GetObject(alignmentId, OpenMode.ForRead) is not Alignment alignment)
                {
                    ed.WriteMessage("\n[CTP_Zoom_Ve_Alignment] Không tìm thấy Alignment liên kết với đối tượng đã chọn.");
                    tr.Commit();
                    return;
                }

                alignmentName = alignment.Name;
                _lastSourceId = sourceId;
                tr.Commit();
            }

            bool zoomed = AlignmentHelpers.ZoomToEntitiesSafe(
                db, ed, new[] { alignmentId }, margin: 1.25, selectEntities: true);

            if (zoomed)
            {
                ed.WriteMessage($"\n[CTP_Zoom_Ve_Alignment] Đã zoom về Alignment '{alignmentName}' (từ '{sourceName}').");
            }
            else
            {
                ed.WriteMessage($"\n[CTP_Zoom_Ve_Alignment] Alignment '{alignmentName}' chưa có khung bao hình học để zoom.");
            }
        }

        private static ObjectId TryGetPreselectedSource(Database db, Editor ed)
        {
            PromptSelectionResult implied = ed.SelectImplied();
            if (implied.Status != PromptStatus.OK || implied.Value == null)
            {
                return ObjectId.Null;
            }

            ObjectId matchedId = ObjectId.Null;
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (ObjectId id in implied.Value.GetObjectIds())
                {
                    if (!PersistentState.IsAlive(id, db)) continue;

                    DBObject obj = tr.GetObject(id, OpenMode.ForRead);
                    if (obj is ProfileView || obj is Profile)
                    {
                        matchedId = id;
                        break;
                    }
                }
                tr.Commit();
            }

            if (!matchedId.IsNull)
            {
                try
                {
                    ed.SetImpliedSelection(Array.Empty<ObjectId>());
                }
                catch
                {
                    // Bỏ qua nếu editor không cho xóa selection hiện tại.
                }
            }

            return matchedId;
        }

        private static ObjectId PromptForSource(Database db, Editor ed)
        {
            string? lastName = PersistentState.IsAlive(_lastSourceId, db)
                ? TryGetSourceDisplayName(db, _lastSourceId)
                : null;

            string prompt = !string.IsNullOrEmpty(lastName)
                ? $"\nChọn ProfileView (hoặc Profile) [Enter để dùng lại '{lastName}']: "
                : "\nChọn ProfileView (hoặc Profile) để zoom về Alignment: ";

            var peo = new PromptEntityOptions(prompt)
            {
                AllowNone = !string.IsNullOrEmpty(lastName)
            };
            peo.SetRejectMessage("\nĐối tượng chọn phải là ProfileView hoặc Profile!");
            peo.AddAllowedClass(typeof(ProfileView), true);
            peo.AddAllowedClass(typeof(Profile), true);

            PromptEntityResult per = ed.GetEntity(peo);
            if (per.Status == PromptStatus.None && !string.IsNullOrEmpty(lastName))
            {
                return _lastSourceId;
            }

            return per.Status == PromptStatus.OK ? per.ObjectId : ObjectId.Null;
        }

        private static string? TryGetSourceDisplayName(Database db, ObjectId id)
        {
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                DBObject obj = tr.GetObject(id, OpenMode.ForRead);
                string name = GetDisplayName(obj);
                tr.Commit();
                return string.IsNullOrEmpty(name) ? null : name;
            }
        }

        private static string GetDisplayName(DBObject obj) => obj switch
        {
            ProfileView pv => pv.Name,
            Profile prof => prof.Name,
            _ => string.Empty
        };
    }
}
