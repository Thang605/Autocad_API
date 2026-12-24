// (C) Copyright 2026 by T27
// MCP Bridge — Đọc chuẩn trắc dọc của bản vẽ & chi tiết tuyến (Style, BandSet, khung mẫu, cong nằm + cọc phân giác P, cọc, Profile)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DatabaseServices.Styles;
using MyFirstProject.Commands.CT.ThongKeStyle;
using CivSurface = Autodesk.Civil.DatabaseServices.TinSurface;

namespace Civil3DCsharp;

public partial class AT_McpBridgeServer
{
    private static object ReadAssistantProfileCatalog(Document doc, JsonElement root)
    {
        Database db = doc.Database;
        string alignHandle = GetStr(root, "alignment_handle", "").Trim();
        string alignName = GetStr(root, "alignment_name", "").Trim();

        using Transaction tr = db.TransactionManager.StartTransaction();
        CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
        string civilUnits = cdoc.Settings.DrawingSettings.UnitZoneSettings.DrawingUnits.ToString();

        var layers = ReadUsableLocalLayers(db, tr);
        var profileStyles = ReadStyleNames(tr, cdoc.Styles.ProfileStyles);
        var profileLabelSets = ReadStyleNames(tr, cdoc.Styles.LabelSetStyles.ProfileLabelSetStyles);
        var viewStyles = ReadStyleNames(tr, cdoc.Styles.ProfileViewStyles);
        var bandSets = ReadBandSetCatalog(tr, cdoc.Styles.ProfileViewBandSetStyles);
        var surfaces = ReadTinSurfacesSummary(tr, cdoc);

        var space = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
        var viewDependents = CountProfileViewDependents(tr, space);
        var exemplars = ReadExemplarProfileViews(tr, cdoc, viewDependents);
        var alignments = ReadCatalogAlignments(db, tr, cdoc, alignHandle, alignName, viewDependents);

        tr.Commit();
        return new
        {
            status = "ok",
            document_name = doc.Name,
            is_template_protected = StyleRow.IsTemplate(doc.Name) || StyleRow.IsTemplate(db.Filename),
            insertion_units = db.Insunits.ToString(),
            civil_units = civilUnits,
            layers,
            profile_styles = profileStyles,
            profile_label_sets = profileLabelSets,
            profile_view_styles = viewStyles,
            profile_view_band_sets = bandSets,
            surfaces,
            exemplar_profile_views = exemplars,
            alignments
        };
    }

    private static List<string> ReadUsableLocalLayers(Database db, Transaction tr)
    {
        var list = new List<string>();
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        foreach (ObjectId id in lt)
        {
            if (id.IsNull || id.IsErased || tr.GetObject(id, OpenMode.ForRead) is not LayerTableRecord ltr) continue;
            if (ltr.IsDependent || ltr.IsLocked || ltr.IsFrozen || ltr.IsOff) continue;
            list.Add(ltr.Name);
        }
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return list;
    }

    private static List<string> ReadStyleNames(Transaction tr, StyleCollectionBase collection)
    {
        var names = new List<string>();
        foreach (ObjectId id in collection)
            if (!id.IsNull && !id.IsErased && tr.GetObject(id, OpenMode.ForRead) is StyleBase st) names.Add(st.Name);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return names;
    }

    private static List<object> ReadBandSetCatalog(Transaction tr, ProfileViewBandSetStyleCollection collection)
    {
        var list = new List<object>();
        foreach (ObjectId id in collection)
        {
            if (id.IsNull || id.IsErased || tr.GetObject(id, OpenMode.ForRead) is not ProfileViewBandSetStyle set) continue;
            var top = ReadBandSetSide(tr, set.GetTopBandSetItems(), "top");
            var bottom = ReadBandSetSide(tr, set.GetBottomBandSetItems(), "bottom");
            list.Add(new { name = set.Name, top_bands = top, bottom_bands = bottom });
        }
        return list;
    }

    private static List<object> ReadBandSetSide(Transaction tr, ProfileViewBandSetItemCollection items, string side)
    {
        var rows = new List<object>(items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            string styleName = (!item.BandStyleId.IsNull && !item.BandStyleId.IsErased &&
                tr.GetObject(item.BandStyleId, OpenMode.ForRead) is StyleBase st) ? st.Name : "";
            rows.Add(new
            {
                side, index = i, band_type = item.BandType.ToString(),
                band_style = styleName, show_labels = item.ShowLabels
            });
        }
        return rows;
    }

    private static List<object> ReadTinSurfacesSummary(Transaction tr, CivilDocument cdoc)
    {
        var list = new List<object>();
        foreach (ObjectId id in cdoc.GetSurfaceIds())
        {
            if (id.IsNull || id.IsErased || tr.GetObject(id, OpenMode.ForRead) is not CivSurface surf) continue;
            list.Add(new
            {
                handle = surf.Handle.ToString(), name = surf.Name,
                style = SafeGet(() => surf.StyleName, ""),
                layer = SafeGet(() => surf.Layer, ""),
                is_reference = surf.IsReferenceObject
            });
        }
        return list;
    }

    internal static Dictionary<ObjectId, (int StandardLabels, int CustomDependents)> CountProfileViewDependents(
        Transaction tr, BlockTableRecord space)
    {
        var counts = new Dictionary<ObjectId, (int Standard, int Custom)>();
        foreach (ObjectId id in space)
        {
            if (id.IsNull || id.IsErased) continue;
            string dxf = id.ObjectClass.DxfName;
            if (!dxf.StartsWith("AECC_", StringComparison.Ordinal)) continue;
            if (tr.GetObject(id, OpenMode.ForRead) is LabelGroup lg && !lg.ViewId.IsNull)
            {
                counts.TryGetValue(lg.ViewId, out var c);
                bool autoBandOrProfile = dxf.Contains("VALIGNMENT", StringComparison.Ordinal) || dxf.Contains("BAND", StringComparison.Ordinal);
                counts[lg.ViewId] = autoBandOrProfile ? (c.Standard + 1, c.Custom) : (c.Standard, c.Custom + 1);
            }
            else if (dxf.Contains("PROFILE_PROJECTION", StringComparison.Ordinal))
            {
                var entity = tr.GetObject(id, OpenMode.ForRead);
                if (entity?.GetType().GetProperty("ProfileViewId")?.GetValue(entity) is ObjectId viewId && !viewId.IsNull)
                {
                    counts.TryGetValue(viewId, out var c);
                    counts[viewId] = (c.Standard, c.Custom + 1);
                }
            }
        }
        return counts;
    }

    private static List<object> ReadExemplarProfileViews(
        Transaction tr, CivilDocument cdoc, Dictionary<ObjectId, (int Standard, int Custom)> dependents)
    {
        var list = new List<object>();
        foreach (ObjectId aId in cdoc.GetAlignmentIds())
        {
            if (aId.IsNull || aId.IsErased || tr.GetObject(aId, OpenMode.ForRead) is not Alignment al) continue;
            foreach (ObjectId pvId in al.GetProfileViewIds())
            {
                if (list.Count >= 10) return list;
                if (pvId.IsNull || pvId.IsErased || tr.GetObject(pvId, OpenMode.ForRead) is not ProfileView pv) continue;
                list.Add(InspectSingleProfileView(tr, al, pv, dependents));
            }
        }
        return list;
    }

    private static List<object> ReadCatalogAlignments(
        Database db, Transaction tr, CivilDocument cdoc, string alignHandle, string alignName,
        Dictionary<ObjectId, (int Standard, int Custom)> dependents)
    {
        var list = new List<object>();
        ObjectId targetId = string.IsNullOrWhiteSpace(alignHandle) ? ObjectId.Null : ResolveHandleOrThrow(db, alignHandle);
        bool detailed = !targetId.IsNull || !string.IsNullOrWhiteSpace(alignName) || cdoc.GetAlignmentIds().Count <= 5;

        foreach (ObjectId aId in cdoc.GetAlignmentIds())
        {
            if (aId.IsNull || aId.IsErased || tr.GetObject(aId, OpenMode.ForRead) is not Alignment al) continue;
            if (al.AlignmentType != AlignmentType.Centerline) continue;
            if (!targetId.IsNull && aId != targetId) continue;
            if (targetId.IsNull && !string.IsNullOrWhiteSpace(alignName) &&
                !al.Name.Contains(alignName, StringComparison.OrdinalIgnoreCase)) continue;

            list.Add(new
            {
                handle = al.Handle.ToString(),
                name = al.Name,
                layer = SafeGet(() => al.Layer, ""),
                style = SafeGet(() => al.StyleName, ""),
                is_reference = al.IsReferenceObject,
                has_station_equations = al.StationEquations.Count != 0,
                starting_station = Math.Round(al.StartingStation, 4),
                ending_station = Math.Round(al.EndingStation, 4),
                length = Math.Round(al.Length, 4),
                horizontal_curves = ExtractHorizontalCurves(al),
                sample_line_groups = InspectCatalogSampleGroups(tr, al),
                profiles = InspectCatalogProfiles(tr, al, detailed),
                profile_views = al.GetProfileViewIds().Cast<ObjectId>()
                    .Where(id => !id.IsNull && !id.IsErased)
                    .Select(id => tr.GetObject(id, OpenMode.ForRead) as ProfileView)
                    .Where(pv => pv != null)
                    .Select(pv => InspectSingleProfileView(tr, al, pv!, dependents))
                    .ToList()
            });
        }
        return list;
    }

    internal static System.Text.Json.Nodes.JsonArray ExtractHorizontalCurvesJson(Alignment al) =>
        System.Text.Json.JsonSerializer.SerializeToNode(ExtractHorizontalCurves(al))!.AsArray();

    internal static List<object> ExtractHorizontalCurves(Alignment al)
    {
        var curves = new List<object>();
        int idx = 0;
        for (int i = 0; i < al.Entities.Count; i++)
        {
            var ent = al.Entities.GetEntityByOrder(i);
            if (ent is AlignmentSCS scs)
            {
                idx++;
                double arcStart = scs.Arc.StartStation, arcEnd = scs.Arc.EndStation;
                curves.Add(new
                {
                    index = idx, kind = "SCS", radius = Math.Round(scs.Arc.Radius, 4),
                    spiral_in_length = Math.Round(scs.SpiralIn.Length, 4), spiral_out_length = Math.Round(scs.SpiralOut.Length, 4),
                    start_station = Math.Round(scs.SpiralIn.StartStation, 4), end_station = Math.Round(scs.SpiralOut.EndStation, 4),
                    arc_start_station = Math.Round(arcStart, 4), arc_end_station = Math.Round(arcEnd, 4),
                    bisector_p_station = Math.Round((arcStart + arcEnd) / 2.0, 4)
                });
            }
            else if (ent is AlignmentArc arc)
            {
                idx++;
                double start = (i > 0 && al.Entities.GetEntityByOrder(i - 1) is AlignmentSpiral lead) ? lead.StartStation : arc.StartStation;
                double end = (i + 1 < al.Entities.Count && al.Entities.GetEntityByOrder(i + 1) is AlignmentSpiral trail) ? trail.EndStation : arc.EndStation;
                curves.Add(new
                {
                    index = idx, kind = start < arc.StartStation || end > arc.EndStation ? "Spiral-Arc" : "Arc",
                    radius = Math.Round(arc.Radius, 4),
                    start_station = Math.Round(start, 4), end_station = Math.Round(end, 4),
                    arc_start_station = Math.Round(arc.StartStation, 4), arc_end_station = Math.Round(arc.EndStation, 4),
                    bisector_p_station = Math.Round((arc.StartStation + arc.EndStation) / 2.0, 4)
                });
            }
        }
        return curves;
    }

    private static List<object> InspectCatalogSampleGroups(Transaction tr, Alignment al)
    {
        var list = new List<object>();
        foreach (ObjectId gId in al.GetSampleLineGroupIds())
        {
            if (gId.IsNull || gId.IsErased || tr.GetObject(gId, OpenMode.ForRead) is not SampleLineGroup grp) continue;
            var stations = grp.GetSampleLineIds().Cast<ObjectId>()
                .Where(id => !id.IsNull && !id.IsErased)
                .Select(id => tr.GetObject(id, OpenMode.ForRead) as SampleLine)
                .Where(sl => sl != null)
                .Select(sl => sl!.Station)
                .ToArray();
            list.Add(new
            {
                handle = grp.Handle.ToString(), name = grp.Name, sample_line_count = stations.Length,
                min_station = stations.Length > 0 ? Math.Round(stations.Min(), 4) : (double?)null,
                max_station = stations.Length > 0 ? Math.Round(stations.Max(), 4) : (double?)null
            });
        }
        return list;
    }

    private static List<object> InspectCatalogProfiles(Transaction tr, Alignment al, bool includePvis)
    {
        var list = new List<object>();
        foreach (ObjectId pId in al.GetProfileIds())
        {
            if (pId.IsNull || pId.IsErased || tr.GetObject(pId, OpenMode.ForRead) is not Profile prof) continue;
            string surfHandle = "", surfName = "";
            if (prof.ProfileType == ProfileType.EG && !prof.DataSourceId.IsNull && !prof.DataSourceId.IsErased &&
                tr.GetObject(prof.DataSourceId, OpenMode.ForRead) is CivSurface surf)
            {
                surfHandle = surf.Handle.ToString(); surfName = surf.Name;
            }
            var pvis = new List<object>();
            if (includePvis && prof.ProfileType == ProfileType.FG && prof.PVIs.Count <= 500)
            {
                for (int i = 0; i < prof.PVIs.Count; i++)
                {
                    var pvi = prof.PVIs[i];
                    pvis.Add(new
                    {
                        index = i, station = Math.Round(pvi.RawStation, 4), elevation = Math.Round(pvi.Elevation, 4),
                        curve_length = Math.Round(SafeGet(() => pvi.VerticalCurve?.Length ?? 0.0, 0.0), 4),
                        grade_in_pct = i == 0 ? 0.0 : Math.Round(SafeGet(() => pvi.GradeIn * 100.0, 0.0), 4),
                        grade_out_pct = i == prof.PVIs.Count - 1 ? 0.0 : Math.Round(SafeGet(() => pvi.GradeOut * 100.0, 0.0), 4)
                    });
                }
            }
            list.Add(new
            {
                handle = prof.Handle.ToString(), name = prof.Name, profile_type = prof.ProfileType.ToString(),
                is_reference = prof.IsReferenceObject, update_mode = prof.UpdateMode.ToString(),
                surface_handle = surfHandle, surface_name = surfName,
                style = SafeGet(() => prof.StyleName, ""), layer = SafeGet(() => prof.Layer, ""),
                starting_station = Math.Round(SafeGet(() => prof.StartingStation, 0.0), 4),
                ending_station = Math.Round(SafeGet(() => prof.EndingStation, 0.0), 4),
                elevation_min = Math.Round(SafeGet(() => prof.ElevationMin, 0.0), 4),
                elevation_max = Math.Round(SafeGet(() => prof.ElevationMax, 0.0), 4),
                pvi_count = SafeGet(() => prof.PVIs.Count, 0), pvis
            });
        }
        return list;
    }

    internal static object InspectSingleProfileView(
        Transaction tr, Alignment al, ProfileView pv, Dictionary<ObjectId, (int Standard, int Custom)> dependents)
    {
        dependents.TryGetValue(pv.ObjectId, out var dep);
        var visible = new List<string>();
        foreach (ProfileOverride ov in pv.GraphOverrides)
            if (ov.Draw && !ov.ProfileId.IsNull && !ov.ProfileId.IsErased)
                visible.Add(ov.ProfileId.Handle.ToString());

        return new
        {
            handle = pv.Handle.ToString(), name = pv.Name,
            alignment_handle = al.Handle.ToString(), alignment_name = al.Name,
            style = SafeGet(() => pv.StyleName, ""), layer = SafeGet(() => pv.Layer, ""),
            location = new[] { Math.Round(pv.Location.X, 4), Math.Round(pv.Location.Y, 4) },
            station_start = Math.Round(SafeGet(() => pv.StationStart, 0.0), 4),
            station_end = Math.Round(SafeGet(() => pv.StationEnd, 0.0), 4),
            elevation_min = Math.Round(SafeGet(() => pv.ElevationMin, 0.0), 4),
            elevation_max = Math.Round(SafeGet(() => pv.ElevationMax, 0.0), 4),
            visible_profiles = visible,
            standard_label_group_count = dep.Standard,
            custom_dependent_count = dep.Custom,
            has_custom_dependents = dep.Custom > 0,
            top_bands = InspectViewBandSide(tr, pv.Bands.GetTopBandItems(), "top"),
            bottom_bands = InspectViewBandSide(tr, pv.Bands.GetBottomBandItems(), "bottom")
        };
    }

    internal static List<object> InspectViewBandSide(Transaction tr, ProfileViewBandItemCollection items, string side)
    {
        var list = new List<object>(items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            var b = items[i];
            string style = (!b.BandStyleId.IsNull && !b.BandStyleId.IsErased && tr.GetObject(b.BandStyleId, OpenMode.ForRead) is StyleBase st) ? st.Name : "";
            var (p1H, p1N, p1T) = ReadBandProfileInfo(tr, b.Profile1Id);
            var (p2H, p2N, p2T) = ReadBandProfileInfo(tr, b.Profile2Id);
            string slgH = "", slgN = "";
            if (!b.DataSourceId.IsNull && !b.DataSourceId.IsErased && tr.GetObject(b.DataSourceId, OpenMode.ForRead) is SampleLineGroup slg)
            {
                slgH = slg.Handle.ToString(); slgN = slg.Name;
            }
            list.Add(new
            {
                side, index = i, band_type = b.BandType.ToString(), band_style = style, show_labels = b.ShowLabels,
                profile1_handle = p1H, profile1_name = p1N, profile1_type = p1T,
                profile2_handle = p2H, profile2_name = p2N, profile2_type = p2T,
                sample_line_group_handle = slgH, sample_line_group_name = slgN
            });
        }
        return list;
    }

    private static (string Handle, string Name, string Type) ReadBandProfileInfo(Transaction tr, ObjectId id) =>
        (!id.IsNull && !id.IsErased && tr.GetObject(id, OpenMode.ForRead) is Profile p)
            ? (p.Handle.ToString(), p.Name, p.ProfileType.ToString()) : ("", "", "");
}
