using System;
using System.Collections.Generic;
using System.Linq;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

using MyFirstProject.Shared.Cad;
using MyFirstProject.Shared.UI;

using CadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;
using CivAlignment = Autodesk.Civil.DatabaseServices.Alignment;
using CivProfile = Autodesk.Civil.DatabaseServices.Profile;
using CivProfileView = Autodesk.Civil.DatabaseServices.ProfileView;

namespace MyFirstProject.Shared.Civil
{
    /// <summary>
    /// Helper dùng chung cho Civil 3D Alignment / Profile / ProfileView.
    /// Chỉ đọc (OpenMode.ForRead) trong OpenCloseTransaction ngắn.
    /// </summary>
    public static class AlignmentHelpers
    {
        /// <summary>
        /// Suy ra <see cref="ObjectId"/> của Alignment từ Alignment, ProfileView hoặc Profile.
        /// Trả về <see cref="ObjectId.Null"/> nếu đối tượng không liên kết với Alignment nào.
        /// </summary>
        public static ObjectId TryResolveAlignmentId(DBObject? obj) => obj switch
        {
            CivAlignment al => al.ObjectId,
            CivProfileView pv => pv.AlignmentId,
            CivProfile prof => prof.AlignmentId,
            _ => ObjectId.Null
        };

        /// <summary>
        /// Lấy khung bao của Alignment; nếu Bounds trả về null thì lấy mẫu 100 điểm dọc theo tuyến.
        /// </summary>
        public static Extents3d? TryGetAlignmentExtents(CivAlignment alignment)
        {
            if (alignment == null) return null;
            Extents3d? bounds = alignment.Bounds;
            if (bounds.HasValue && IsValidExtents(bounds.Value))
            {
                return bounds.Value;
            }

            double start = alignment.StartingStation;
            double end = alignment.EndingStation;
            if (end <= start + 1e-6)
            {
                return null;
            }

            const int samples = 100;
            var extents = new Extents3d();
            bool hasPoint = false;

            for (int i = 0; i <= samples; i++)
            {
                double station = start + (end - start) * i / samples;
                double easting = 0.0;
                double northing = 0.0;
                try
                {
                    alignment.PointLocation(station, 0.0, ref easting, ref northing);
                    if (double.IsNaN(easting) || double.IsNaN(northing) ||
                        double.IsInfinity(easting) || double.IsInfinity(northing))
                    {
                        continue;
                    }

                    extents.AddPoint(new Point3d(easting, northing, 0.0));
                    hasPoint = true;
                }
                catch
                {
                    // Bỏ qua lý trình cục bộ nếu tuyến có station equation không liên tục.
                }
            }

            return hasPoint ? extents : null;
        }

        /// <summary>
        /// Lấy khung bao an toàn cho Entity (hỗ trợ Alignment dùng fallback lấy mẫu dọc tuyến).
        /// </summary>
        public static Extents3d? TryGetEntityExtents(CadEntity entity)
        {
            if (entity == null) return null;
            if (entity is CivAlignment al)
            {
                return TryGetAlignmentExtents(al);
            }

            Extents3d? bounds = entity.Bounds;
            if (bounds.HasValue && IsValidExtents(bounds.Value))
            {
                return bounds.Value;
            }

            try
            {
                Extents3d geomExt = entity.GeometricExtents;
                if (IsValidExtents(geomExt))
                {
                    return geomExt;
                }
            }
            catch
            {
                // Entity không có khung bao hình học.
            }

            return null;
        }

        /// <summary>
        /// Zoom tới tập đối tượng an toàn (kèm fallback cho Alignment) và tùy chọn đánh dấu chọn (highlight).
        /// </summary>
        public static bool ZoomToEntitiesSafe(
            Database db,
            Editor ed,
            IEnumerable<ObjectId> ids,
            double margin = 1.25,
            bool selectEntities = true)
        {
            if (db == null || ed == null || ids == null) return false;
            if (margin <= 0 || double.IsNaN(margin) || double.IsInfinity(margin)) margin = 1.25;

            List<ObjectId> aliveIds = PersistentState.FilterAlive(ids, db);
            if (aliveIds.Count == 0) return false;

            var total = new Extents3d();
            bool hasAny = false;

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (ObjectId id in aliveIds)
                {
                    if (tr.GetObject(id, OpenMode.ForRead) is not CadEntity ent) continue;

                    Extents3d? ext = TryGetEntityExtents(ent);
                    if (!ext.HasValue) continue;

                    if (hasAny)
                    {
                        total.AddExtents(ext.Value);
                    }
                    else
                    {
                        total = ext.Value;
                        hasAny = true;
                    }
                }
                tr.Commit();
            }

            if (!hasAny) return false;

            ZoomHelper.ZoomToExtents(ed, total, margin);

            if (selectEntities)
            {
                try
                {
                    ed.SetImpliedSelection(aliveIds.ToArray());
                }
                catch
                {
                    // Bỏ qua nếu ngữ cảnh editor hiện tại không nhận implied selection.
                }
            }

            ed.UpdateScreen();
            return true;
        }

        private static bool IsValidExtents(Extents3d ext)
        {
            return IsFinite(ext.MinPoint) && IsFinite(ext.MaxPoint);
        }

        private static bool IsFinite(Point3d p)
        {
            return !double.IsNaN(p.X) && !double.IsNaN(p.Y) && !double.IsNaN(p.Z) &&
                   !double.IsInfinity(p.X) && !double.IsInfinity(p.Y) && !double.IsInfinity(p.Z);
        }
    }
}
