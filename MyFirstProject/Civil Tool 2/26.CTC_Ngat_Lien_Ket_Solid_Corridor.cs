using System;
using System.Collections.Generic;
using System.Windows.Forms;

using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Aec.PropertyData.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;

using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using CadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;
using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;
using Exception = System.Exception;

[assembly: CommandClass(typeof(Civil3DCsharp.CTC_Ngat_Lien_Ket_Solid_Corridor_Command))]

namespace Civil3DCsharp
{
    public class CTC_Ngat_Lien_Ket_Solid_Corridor_Command
    {
        [CommandMethod("CTC_Ngat_Lien_Ket_Solid_Corridor")]
        public static void Execute()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            var db = doc.Database;
            var ed = doc.Editor;

            ed.WriteMessage("\n=======================================================");
            ed.WriteMessage("\n [CTC] NGẮT LIÊN KẾT ĐỘNG & DỌN DẸP 3D SOLID / BODY CORRIDOR");
            ed.WriteMessage("\n=======================================================\n");

            using (var form = new MyFirstProject.Civil_Tool_2.NgatLienKetSolidCorridorForm(db, ed))
            {
                var dialogResult = Application.ShowModalDialog(form);
                if (dialogResult != DialogResult.OK || !form.FormAccepted)
                {
                    ed.WriteMessage("\nĐã hủy lệnh.");
                    return;
                }

                bool breakDynamicLink = form.BreakDynamicLink;
                bool deleteEntities = form.DeleteSelectedEntities;
                bool cleanPropertySets = form.CleanPropertySets;
                bool purgePropertySetDefs = form.PurgePropertySetDefs;
                bool autoRebuild = form.AutoRebuild;
                bool scanAllCorridors = form.ScanAllCorridors;
                ObjectId selectedCorridorId = form.SelectedCorridorId;
                List<ObjectId> targetEntityIds = form.SelectedEntityIdsToProcess;

                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    try
                    {
                        int removedMgrCount = 0;
                        int deletedSolidCount = 0;
                        int deletedBodyCount = 0;
                        int cleanedEntityCount = 0;
                        int purgedDefCount = 0;
                        int rebuiltCorridorCount = 0;

                        var removedDefinitionIds = new HashSet<ObjectId>();
                        // 1. Ngắt liên kết động (Xóa AeccDbCorridorSolidMgr trong Named Objects Dictionary)
                        if (breakDynamicLink)
                        {
                            removedMgrCount = RemoveCorridorSolidDynamicLinkManager(db, tr, ed, scanAllCorridors);
                        }

                        // 2. Xóa hoặc làm sạch Property Sets trên các đối tượng 3DSOLID / BODY đã chọn
                        if (targetEntityIds != null && targetEntityIds.Count > 0)
                        {
                            foreach (ObjectId entId in targetEntityIds)
                            {
                                if (entId.IsNull || !entId.IsValid || entId.IsErased) continue;

                                var ent = tr.GetObject(entId, OpenMode.ForWrite) as CadEntity;
                                if (ent == null || ent.IsErased) continue;

                                if (deleteEntities)
                                {
                                    bool isSolid = ent is Solid3d;
                                    bool isBody = ent is Body;

                                    ent.Erase(true);

                                    if (isSolid) deletedSolidCount++;
                                    else if (isBody) deletedBodyCount++;
                                }
                                else if (cleanPropertySets)
                                {
                                    if (RemoveCorridorPropertySetsFromEntity(ent, tr, selectedCorridorId, scanAllCorridors, removedDefinitionIds))
                                    {
                                        cleanedEntityCount++;
                                    }
                                }
                            }
                        }

                        if (cleanPropertySets)
                            ed.WriteMessage("\nChỉ gỡ Property Set xác nhận được definition và CorridorHandle; giữ nguyên các Property Set/extension chưa xác định.");

                        // 3. Xóa các định nghĩa PropertySetDefinition của Corridor nếu được chọn
                        if (purgePropertySetDefs)
                        {
                            purgedDefCount = PurgeUnusedCorridorPropertySetDefinitions(db, tr, removedDefinitionIds);
                        }

                        // 4. Tự động Rebuild Corridor nếu được chọn
                        if (autoRebuild)
                        {
                            var civilDoc = CivilDocument.GetCivilDocument(db);
                            if (scanAllCorridors || selectedCorridorId.IsNull)
                            {
                                foreach (ObjectId corrId in civilDoc.CorridorCollection)
                                {
                                    if (!corrId.IsValid || corrId.IsErased) continue;
                                    if (tr.GetObject(corrId, OpenMode.ForWrite) is Corridor corr)
                                    {
                                        try
                                        {
                                            ed.WriteMessage($"\n🔄 Đang Rebuild Corridor '{corr.Name}'...");
                                            corr.Rebuild();
                                            rebuiltCorridorCount++;
                                        }
                                        catch (Exception exReb)
                                        {
                                            ed.WriteMessage($"\n⚠ Cảnh báo Rebuild Corridor '{corr.Name}': {exReb.Message}");
                                        }
                                    }
                                }
                            }
                            else if (selectedCorridorId.IsValid && !selectedCorridorId.IsErased)
                            {
                                if (tr.GetObject(selectedCorridorId, OpenMode.ForWrite) is Corridor corr)
                                {
                                    try
                                    {
                                        ed.WriteMessage($"\n🔄 Đang Rebuild Corridor '{corr.Name}'...");
                                        corr.Rebuild();
                                        rebuiltCorridorCount++;
                                    }
                                    catch (Exception exReb)
                                    {
                                        ed.WriteMessage($"\n⚠ Cảnh báo Rebuild Corridor '{corr.Name}': {exReb.Message}");
                                    }
                                }
                            }
                        }

                        tr.Commit();

                        ed.WriteMessage("\n-------------------------------------------------------");
                        if (breakDynamicLink)
                        {
                            if (removedMgrCount > 0)
                                ed.WriteMessage($"\n✅ Đã ngắt liên kết động và xóa {removedMgrCount} bộ quản lý AeccDbCorridorSolidMgr.");
                            else
                                ed.WriteMessage("\nℹ Bản vẽ không còn bộ quản lý liên kết động AeccDbCorridorSolidMgr.");
                        }

                        if (deleteEntities && (deletedSolidCount > 0 || deletedBodyCount > 0))
                        {
                            ed.WriteMessage($"\n🗑 Đã xóa: {deletedSolidCount} đối tượng 3DSOLID + {deletedBodyCount} đối tượng BODY (Tổng: {deletedSolidCount + deletedBodyCount}).");
                        }
                        else if (cleanPropertySets && cleanedEntityCount > 0)
                        {
                            ed.WriteMessage($"\n🧹 Đã gỡ bỏ Property Sets của Corridor khỏi {cleanedEntityCount} đối tượng.");
                        }

                        if (purgedDefCount > 0)
                        {
                            ed.WriteMessage($"\n🧹 Đã dọn sạch {purgedDefCount} định nghĩa Property Set Corridor.");
                        }

                        if (rebuiltCorridorCount > 0)
                        {
                            ed.WriteMessage($"\n🔄 Đã Rebuild kiểm chứng {rebuiltCorridorCount} Corridor thành công.");
                        }
                        ed.WriteMessage("\n=======================================================\n");
                    }
                    catch (Autodesk.AutoCAD.Runtime.Exception aEx)
                    {
                        ed.WriteMessage($"\n❌ Lỗi AutoCAD: {aEx.Message}");
                        tr.Abort();
                    }
                    catch (Exception ex)
                    {
                        ed.WriteMessage($"\n❌ Lỗi hệ thống: {ex.Message}");
                        tr.Abort();
                    }
                }
            }
        }

        /// <summary>
        /// Tìm và xóa đối tượng quản lý liên kết động AeccDbCorridorSolidMgr trong Named Objects Dictionary
        /// </summary>
        private static int RemoveCorridorSolidDynamicLinkManager(Database db, Transaction tr, Editor ed, bool allCorridors)
        {
            var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForRead);
            const string key = "AeccDbCorridorSolidMgr";
            if (!nod.Contains(key)) return 0;
            if (!allCorridors)
                throw new InvalidOperationException("Bộ quản lý liên kết dùng chung toàn bản vẽ. Không thể ngắt riêng Corridor đã chọn bằng API hiện có; không thay đổi dữ liệu.");
            ObjectId managerId = nod.GetAt(key);
            if (!string.Equals(managerId.ObjectClass.Name, key, StringComparison.Ordinal))
                throw new InvalidOperationException("Không xác nhận được identity bộ quản lý Corridor; giữ nguyên dữ liệu.");
            // All-corridor mode only; never delete similarly named NOD entries or invoke COM fallback.
            var manager = tr.GetObject(managerId, OpenMode.ForWrite);
            manager.Erase(true);
            nod.UpgradeOpen();
            nod.Remove(key);
            return 1;
        }

        /// <summary>
        /// Gỡ bỏ Property Sets của Corridor khỏi đối tượng Solid / Body
        /// </summary>
        private static bool RemoveCorridorPropertySetsFromEntity(CadEntity ent, Transaction tr,
            ObjectId selectedCorridorId, bool allCorridors, HashSet<ObjectId> removedDefinitions)
        {
            bool removed = false;
            foreach (ObjectId id in PropertyDataServices.GetPropertySets(ent))
            {
                if (!id.IsValid || id.IsErased) continue;
                if (tr.GetObject(id, OpenMode.ForRead) is not PropertySet set) continue;
                if (tr.GetObject(set.PropertySetDefinition, OpenMode.ForRead) is not PropertySetDefinition definition) continue;
                // Exact known definition AND an actual corridor handle, not a substring match.
                if (!string.Equals(definition.Name, "Corridor Property Data", StringComparison.OrdinalIgnoreCase)) continue;
                string handle;
                try { handle = Convert.ToString(set.GetAt(set.PropertyNameToId("CorridorHandle"))) ?? ""; }
                catch { continue; }
                if (!long.TryParse(handle, System.Globalization.NumberStyles.HexNumber,
                        System.Globalization.CultureInfo.InvariantCulture, out long value)) continue;
                ObjectId corridorId;
                try { corridorId = ent.Database.GetObjectId(false, new Handle(value), 0); }
                catch { continue; }
                if (corridorId.IsNull || corridorId.IsErased ||
                    tr.GetObject(corridorId, OpenMode.ForRead) is not Corridor ||
                    (!allCorridors && corridorId != selectedCorridorId)) continue;
                ObjectId definitionId = set.PropertySetDefinition;
                PropertyDataServices.RemovePropertySet(ent, definitionId);
                removedDefinitions.Add(definitionId);
                removed = true;
            }
            return removed;
        }

        private static int PurgeUnusedCorridorPropertySetDefinitions(Database db, Transaction tr,
            HashSet<ObjectId> removedDefinitions)
        {
            // Only definitions actually detached in this operation may be considered.
            var candidates = new ObjectIdCollection();
            foreach (ObjectId id in removedDefinitions)
                if (id.IsValid && !id.IsErased) candidates.Add(id);
            db.Purge(candidates); // AutoCAD filters out every definition still referenced elsewhere.
            foreach (ObjectId id in candidates) tr.GetObject(id, OpenMode.ForWrite).Erase(true);
            return candidates.Count;
        }
    }
}
