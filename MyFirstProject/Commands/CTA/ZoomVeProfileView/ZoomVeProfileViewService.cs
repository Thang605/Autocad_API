using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.Civil;
using MyFirstProject.Shared.UI;

using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;

namespace MyFirstProject.Commands.CTA.ZoomVeProfileView
{
    /// <summary>
    /// Nghiệp vụ đọc danh sách ProfileView của Alignment và zoom tới đối tượng.
    /// </summary>
    internal static class ZoomVeProfileViewService
    {
        public static ObjectId TryGetPreselectedAlignmentId(Database db, Editor ed)
        {
            PromptSelectionResult implied = ed.SelectImplied();
            if (implied.Status != PromptStatus.OK || implied.Value == null)
            {
                return ObjectId.Null;
            }

            ObjectId resolvedId = ObjectId.Null;
            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (ObjectId id in implied.Value.GetObjectIds())
                {
                    if (!PersistentState.IsAlive(id, db)) continue;

                    DBObject obj = tr.GetObject(id, OpenMode.ForRead);
                    ObjectId alignId = AlignmentHelpers.TryResolveAlignmentId(obj);
                    if (PersistentState.IsAlive(alignId, db))
                    {
                        resolvedId = alignId;
                        break;
                    }
                }
                tr.Commit();
            }

            return resolvedId;
        }

        public static (string Name, double Length, List<ProfileViewInfo> Views) LoadAlignmentProfileViews(
            Database db,
            ObjectId alignmentId)
        {
            var views = new List<ProfileViewInfo>();
            if (!PersistentState.IsAlive(alignmentId, db))
            {
                return (string.Empty, 0.0, views);
            }

            string alignName = string.Empty;
            double alignLength = 0.0;

            using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                if (tr.GetObject(alignmentId, OpenMode.ForRead) is Alignment alignment)
                {
                    alignName = alignment.Name ?? string.Empty;
                    alignLength = SafeGet(() => alignment.Length, 0.0);

                    foreach (ObjectId pvId in alignment.GetProfileViewIds())
                    {
                        if (!PersistentState.IsAlive(pvId, db)) continue;
                        if (tr.GetObject(pvId, OpenMode.ForRead) is not ProfileView pv) continue;

                        views.Add(new ProfileViewInfo
                        {
                            Id = pvId,
                            Name = pv.Name ?? string.Empty,
                            StationStart = SafeGet(() => pv.StationStart, 0.0),
                            StationEnd = SafeGet(() => pv.StationEnd, 0.0),
                            ElevationMin = SafeGet(() => pv.ElevationMin, 0.0),
                            ElevationMax = SafeGet(() => pv.ElevationMax, 0.0)
                        });
                    }
                }
                tr.Commit();
            }

            views = views
                .OrderBy(v => v.StationStart)
                .ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return (alignName, alignLength, views);
        }

        public static bool ZoomToProfileView(
            Database db,
            Editor ed,
            ObjectId pvId,
            double margin,
            bool selectAfterZoom)
        {
            return AlignmentHelpers.ZoomToEntitiesSafe(db, ed, new[] { pvId }, margin, selectAfterZoom);
        }

        public static bool ZoomToAllProfileViews(
            Database db,
            Editor ed,
            IEnumerable<ProfileViewInfo> views,
            double margin,
            bool selectAfterZoom)
        {
            return AlignmentHelpers.ZoomToEntitiesSafe(
                db, ed, views.Select(v => v.Id), margin, selectAfterZoom);
        }

        public static bool ZoomToAlignment(
            Database db,
            Editor ed,
            ObjectId alignmentId,
            double margin,
            bool selectAfterZoom)
        {
            return AlignmentHelpers.ZoomToEntitiesSafe(
                db, ed, new[] { alignmentId }, margin, selectAfterZoom);
        }

        public static string FormatStation(double station)
        {
            if (double.IsNaN(station) || double.IsInfinity(station))
            {
                return "0+000.00";
            }

            string sign = station < 0 ? "-" : string.Empty;
            double abs = Math.Abs(station);
            int km = (int)Math.Floor(abs / 1000.0);
            double meters = abs - km * 1000.0;
            if (meters >= 999.995)
            {
                km++;
                meters = 0.0;
            }

            return string.Create(CultureInfo.InvariantCulture, $"{sign}{km}+{meters:000.00}");
        }

        private static T SafeGet<T>(Func<T> getter, T fallback)
        {
            try
            {
                return getter();
            }
            catch
            {
                return fallback;
            }
        }
    }
}
