// (C) Copyright 2026 by T27
// MCP Bridge — Trợ giúp đọc từng miền đối tượng Civil 3D & tra cứu hình học/tuyến/bề mặt
using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Shared.Mcp;
using CivSurface = Autodesk.Civil.DatabaseServices.Surface;
using CivilTinSurface = Autodesk.Civil.DatabaseServices.TinSurface;
using CivilGridSurface = Autodesk.Civil.DatabaseServices.GridSurface;
using CivilVolumeSurface = Autodesk.Civil.DatabaseServices.TinVolumeSurface;
using CivilParcel = Autodesk.Civil.DatabaseServices.Parcel;

namespace Civil3DCsharp
{
    public partial class AT_McpBridgeServer
    {
        private sealed record CivilInspectSummaryCounts(
            int AlignmentCount,
            int SurfaceCount,
            int CorridorCount,
            int SampleLineGroupCount,
            int ParcelCount,
            int PipeNetworkCount,
            int CogoPointCount,
            int AssemblyCount);

        private sealed class StakeRowItem
        {
            public int Index { get; set; }
            public string StakeName { get; set; } = "";
            public double Station { get; set; }
            public string StationFormatted { get; set; } = "";
            public double Easting { get; set; }
            public double Northing { get; set; }
            public double LeftWidth { get; set; }
            public double RightWidth { get; set; }
            public double? NaturalElevation { get; set; }
            public double? DesignElevation { get; set; }
            public double? CutFill { get; set; }
        }

        private static CivilInspectSummaryCounts CollectCivilSummaryCounts(
            CivilDocument cdoc, Transaction tr, CivilInspectNameCache nameCache)
        {
            int totalAlignments = cdoc.GetAlignmentIds().Count;
            int totalSurfaces = cdoc.GetSurfaceIds().Count;
            int totalCorridors = cdoc.CorridorCollection.Count;
            int totalPipeNetworks = cdoc.GetPipeNetworkIds().Count;
            int totalAssemblies = 0;
            try { totalAssemblies = cdoc.AssemblyCollection.Count; } catch { }
            int totalCogoPoints = 0;
            try { totalCogoPoints = (int)cdoc.CogoPoints.Count; } catch { }

            int totalParcels = 0;
            try
            {
                foreach (ObjectId sId in cdoc.GetSiteIds())
                {
                    if (!sId.IsNull && !sId.IsErased && tr.GetObject(sId, OpenMode.ForRead) is Site st)
                        totalParcels += st.GetParcelIds().Count;
                }
            }
            catch { }

            int totalSampleLineGroups = 0;
            try
            {
                foreach (ObjectId aId in cdoc.GetAlignmentIds())
                {
                    if (!aId.IsNull && !aId.IsErased && tr.GetObject(aId, OpenMode.ForRead) is Alignment al)
                    {
                        nameCache.Alignments[aId] = al.Name ?? "";
                        totalSampleLineGroups += al.GetSampleLineGroupIds().Count;
                    }
                }
            }
            catch { }

            return new CivilInspectSummaryCounts(
                totalAlignments, totalSurfaces, totalCorridors, totalSampleLineGroups,
                totalParcels, totalPipeNetworks, totalCogoPoints, totalAssemblies);
        }

        private static void InspectAlignments(
            CivilDocument cdoc, Transaction tr, McpCivilInspectOptions opt, CivilInspectNameCache nameCache,
            List<object> alignments, List<object> sampleLineGroups)
        {
            foreach (ObjectId aId in cdoc.GetAlignmentIds())
            {
                if (aId.IsNull || aId.IsErased) continue;
                if (tr.GetObject(aId, OpenMode.ForRead) is not Alignment al) continue;
                nameCache.Alignments[aId] = al.Name ?? "";
                if (!string.IsNullOrWhiteSpace(opt.TargetName) &&
                    !al.Name.Contains(opt.TargetName, StringComparison.OrdinalIgnoreCase))
                    continue;

                List<object> profList = InspectAlignmentProfiles(al, tr, opt, nameCache);
                List<object> pvList = InspectAlignmentProfileViews(al, tr);
                List<string> slgNames = InspectAlignmentSampleLineGroups(al, tr, opt, sampleLineGroups);

                double startX = 0, startY = 0, endX = 0, endY = 0;
                try { al.PointLocation(al.StartingStation, 0, ref startX, ref startY); } catch { }
                try { al.PointLocation(al.EndingStation, 0, ref endX, ref endY); } catch { }

                alignments.Add(new
                {
                    name = al.Name,
                    handle = al.Handle.ToString(),
                    alignment_type = al.AlignmentType.ToString(),
                    layer = SafeGet(() => al.Layer, ""),
                    style = SafeGet(() => al.StyleName, ""),
                    site_name = SafeGet(() => al.SiteName, ""),
                    starting_station = Math.Round(al.StartingStation, 3),
                    ending_station = Math.Round(al.EndingStation, 3),
                    length = Math.Round(al.Length, 3),
                    start_point = new[] { Math.Round(startX, 3), Math.Round(startY, 3) },
                    end_point = new[] { Math.Round(endX, 3), Math.Round(endY, 3) },
                    profile_count = profList.Count,
                    profiles = profList,
                    profile_view_count = pvList.Count,
                    profile_views = pvList,
                    sample_line_groups = slgNames
                });
            }
        }

        private static List<object> InspectAlignmentProfiles(
            Alignment al, Transaction tr, McpCivilInspectOptions opt, CivilInspectNameCache nameCache)
        {
            var profList = new List<object>();
            foreach (ObjectId pId in al.GetProfileIds())
            {
                if (pId.IsNull || pId.IsErased) continue;
                if (tr.GetObject(pId, OpenMode.ForRead) is not Profile prof) continue;
                nameCache.Profiles[pId] = prof.Name ?? "";

                int totalPvis = SafeGet(() => prof.PVIs.Count, 0);
                double minElev = 0, maxElev = 0, startSta = 0, endSta = 0;
                try { minElev = Math.Round(prof.ElevationMin, 3); } catch { }
                try { maxElev = Math.Round(prof.ElevationMax, 3); } catch { }
                try { startSta = Math.Round(prof.StartingStation, 3); } catch { }
                try { endSta = Math.Round(prof.EndingStation, 3); } catch { }

                if (opt.SummaryOnly)
                {
                    profList.Add(new
                    {
                        name = prof.Name,
                        handle = prof.Handle.ToString(),
                        profile_type = prof.ProfileType.ToString(),
                        style = SafeGet(() => prof.StyleName, ""),
                        layer = SafeGet(() => prof.Layer, ""),
                        starting_station = startSta,
                        ending_station = endSta,
                        elevation_min = minElev,
                        elevation_max = maxElev,
                        pvi_count = totalPvis
                    });
                    continue;
                }

                var pvis = ReadProfilePviSlice(prof, totalPvis, opt);
                profList.Add(new
                {
                    name = prof.Name,
                    handle = prof.Handle.ToString(),
                    profile_type = prof.ProfileType.ToString(),
                    style = SafeGet(() => prof.StyleName, ""),
                    layer = SafeGet(() => prof.Layer, ""),
                    starting_station = startSta,
                    ending_station = endSta,
                    elevation_min = minElev,
                    elevation_max = maxElev,
                    pvi_count = totalPvis,
                    pvi_page = opt.Page,
                    pvi_page_size = opt.PageSize,
                    pvis = pvis
                });
            }
            return profList;
        }

        private static List<object> ReadProfilePviSlice(Profile prof, int totalPvis, McpCivilInspectOptions opt)
        {
            var pvis = new List<object>();
            try
            {
                int pviStart = Math.Max(0, (opt.Page - 1) * opt.PageSize);
                int pviEnd = Math.Min(totalPvis, pviStart + Math.Min(opt.PageSize, opt.MaxItems));
                for (int i = pviStart; i < pviEnd; i++)
                {
                    ProfilePVI pvi = prof.PVIs[i];
                    double gIn = 0, gOut = 0;
                    try { gIn = Math.Round(pvi.GradeIn * 100.0, 3); } catch { }
                    try { gOut = Math.Round(pvi.GradeOut * 100.0, 3); } catch { }
                    pvis.Add(new
                    {
                        index = i,
                        station = Math.Round(pvi.RawStation, 3),
                        elevation = Math.Round(pvi.Elevation, 3),
                        grade_in_pct = gIn,
                        grade_out_pct = gOut
                    });
                }
            }
            catch { }
            return pvis;
        }

        private static List<object> InspectAlignmentProfileViews(Alignment al, Transaction tr)
        {
            var pvList = new List<object>();
            foreach (ObjectId pvId in al.GetProfileViewIds())
            {
                if (pvId.IsNull || pvId.IsErased) continue;
                if (tr.GetObject(pvId, OpenMode.ForRead) is ProfileView pv)
                {
                    pvList.Add(new
                    {
                        name = pv.Name,
                        handle = pv.Handle.ToString(),
                        layer = SafeGet(() => pv.Layer, ""),
                        station_start = SafeGet(() => Math.Round(pv.StationStart, 3), 0.0),
                        station_end = SafeGet(() => Math.Round(pv.StationEnd, 3), 0.0),
                        elevation_min = SafeGet(() => Math.Round(pv.ElevationMin, 3), 0.0),
                        elevation_max = SafeGet(() => Math.Round(pv.ElevationMax, 3), 0.0),
                        location = new[] { Math.Round(pv.Location.X, 3), Math.Round(pv.Location.Y, 3) }
                    });
                }
            }
            return pvList;
        }

        private static List<string> InspectAlignmentSampleLineGroups(
            Alignment al, Transaction tr, McpCivilInspectOptions opt, List<object> sampleLineGroups)
        {
            var slgNames = new List<string>();
            foreach (ObjectId gId in al.GetSampleLineGroupIds())
            {
                if (gId.IsNull || gId.IsErased) continue;
                if (tr.GetObject(gId, OpenMode.ForRead) is not SampleLineGroup grp) continue;
                slgNames.Add(grp.Name);

                var svgList = new List<object>();
                foreach (SectionViewGroup svg in grp.SectionViewGroups)
                    svgList.Add(new { name = svg.Name, section_view_count = svg.GetSectionViewIds().Count });

                ObjectIdCollection slIds = grp.GetSampleLineIds();
                int totalSl = slIds.Count;
                if (opt.SummaryOnly)
                {
                    sampleLineGroups.Add(new
                    {
                        alignment_name = al.Name,
                        group_name = grp.Name,
                        handle = grp.Handle.ToString(),
                        sample_line_count = totalSl,
                        section_view_groups = svgList
                    });
                    continue;
                }

                var slItems = ReadSampleLineSlice(al, slIds, totalSl, tr, opt);
                sampleLineGroups.Add(new
                {
                    alignment_name = al.Name,
                    group_name = grp.Name,
                    handle = grp.Handle.ToString(),
                    sample_line_count = totalSl,
                    sample_lines_page = opt.Page,
                    sample_lines_page_size = opt.PageSize,
                    section_view_groups = svgList,
                    sample_lines = slItems
                });
            }
            return slgNames;
        }

        private static List<object> ReadSampleLineSlice(
            Alignment al, ObjectIdCollection slIds, int totalSl, Transaction tr, McpCivilInspectOptions opt)
        {
            var slItems = new List<object>();
            int slStart = Math.Max(0, (opt.Page - 1) * opt.PageSize);
            int slEnd = Math.Min(totalSl, slStart + Math.Min(opt.PageSize, opt.MaxItems));
            for (int i = slStart; i < slEnd; i++)
            {
                if (tr.GetObject(slIds[i], OpenMode.ForRead) is not SampleLine sl) continue;
                double cx = 0, cy = 0;
                try { al.PointLocation(sl.Station, 0, ref cx, ref cy); } catch { }
                GetSampleLineOffsets(sl, al, out double leftW, out double rightW);
                slItems.Add(new
                {
                    name = sl.Name,
                    number = sl.Number,
                    station = Math.Round(sl.Station, 3),
                    easting = Math.Round(cx, 3),
                    northing = Math.Round(cy, 3),
                    left_width = Math.Round(leftW, 2),
                    right_width = Math.Round(rightW, 2)
                });
            }
            return slItems;
        }

        private static List<object> InspectSurfaces(CivilDocument cdoc, Transaction tr, McpCivilInspectOptions opt)
        {
            var surfaces = new List<object>();
            foreach (ObjectId sId in cdoc.GetSurfaceIds())
            {
                if (sId.IsNull || sId.IsErased) continue;
                if (tr.GetObject(sId, OpenMode.ForRead) is not CivSurface surf) continue;
                if (!string.IsNullOrWhiteSpace(opt.TargetName) &&
                    !surf.Name.Contains(opt.TargetName, StringComparison.OrdinalIgnoreCase))
                    continue;

                double minZ = 0, maxZ = 0, meanZ = 0, area2d = 0, area3d = 0;
                int numPts = 0, numTris = 0;
                double cutVol = 0, fillVol = 0, netVol = 0;
                try
                {
                    var gen = surf.GetGeneralProperties();
                    minZ = Math.Round(gen.MinimumElevation, 3);
                    maxZ = Math.Round(gen.MaximumElevation, 3);
                    meanZ = Math.Round(gen.MeanElevation, 3);
                    numPts = gen.NumberOfPoints;
                }
                catch { }

                if (surf is CivilTinSurface tinSurf)
                {
                    try { var tp = tinSurf.GetTerrainProperties(); area2d = Math.Round(tp.SurfaceArea2D, 2); area3d = Math.Round(tp.SurfaceArea3D, 2); } catch { }
                    try { numTris = tinSurf.GetTinProperties().NumberOfTriangles; } catch { }
                }
                else if (surf is CivilGridSurface gridSurf)
                {
                    try { var tp = gridSurf.GetTerrainProperties(); area2d = Math.Round(tp.SurfaceArea2D, 2); area3d = Math.Round(tp.SurfaceArea3D, 2); } catch { }
                }
                else if (surf is CivilVolumeSurface volSurf)
                {
                    try { var vp = volSurf.GetVolumeProperties(); cutVol = Math.Round(vp.AdjustedCutVolume, 2); fillVol = Math.Round(vp.AdjustedFillVolume, 2); netVol = Math.Round(vp.AdjustedNetVolume, 2); } catch { }
                }

                surfaces.Add(new
                {
                    name = surf.Name,
                    handle = surf.Handle.ToString(),
                    type = surf.GetType().Name,
                    layer = SafeGet(() => surf.Layer, ""),
                    style = SafeGet(() => surf.StyleName, ""),
                    is_out_of_date = SafeGet(() => surf.IsOutOfDate, false),
                    min_elevation = minZ,
                    max_elevation = maxZ,
                    mean_elevation = meanZ,
                    number_of_points = numPts,
                    number_of_triangles = numTris,
                    area_2d_m2 = area2d,
                    area_3d_m2 = area3d,
                    volume_cut_m3 = cutVol,
                    volume_fill_m3 = fillVol,
                    volume_net_m3 = netVol
                });
            }
            return surfaces;
        }

        private static List<object> InspectCorridors(
            CivilDocument cdoc, Transaction tr, McpCivilInspectOptions opt, CivilInspectNameCache nameCache)
        {
            var corridors = new List<object>();
            foreach (ObjectId cId in cdoc.CorridorCollection)
            {
                if (cId.IsNull || cId.IsErased) continue;
                if (tr.GetObject(cId, OpenMode.ForRead) is not Corridor corr) continue;
                if (!string.IsNullOrWhiteSpace(opt.TargetName) &&
                    !corr.Name.Contains(opt.TargetName, StringComparison.OrdinalIgnoreCase))
                    continue;

                var baselines = ReadCorridorBaselines(corr, tr, opt.SummaryOnly, nameCache);
                corridors.Add(new
                {
                    name = corr.Name,
                    handle = corr.Handle.ToString(),
                    layer = SafeGet(() => corr.Layer, ""),
                    is_out_of_date = SafeGet(() => corr.IsOutOfDate, false),
                    baseline_count = baselines.Count,
                    baselines = baselines
                });
            }
            return corridors;
        }

        private static List<object> ReadCorridorBaselines(
            Corridor corr, Transaction tr, bool summaryOnly, CivilInspectNameCache nameCache)
        {
            var baselines = new List<object>();
            try
            {
                foreach (Baseline bl in corr.Baselines)
                {
                    string alignName = CivilInspectNameCache.ResolveName<Alignment>(bl.AlignmentId, tr, nameCache.Alignments, a => a.Name);
                    string profName = CivilInspectNameCache.ResolveName<Profile>(bl.ProfileId, tr, nameCache.Profiles, p => p.Name);

                    var regions = new List<object>();
                    if (!summaryOnly)
                    {
                        foreach (BaselineRegion reg in bl.BaselineRegions)
                        {
                            string asmName = CivilInspectNameCache.ResolveName<Assembly>(reg.AssemblyId, tr, nameCache.Assemblies, a => a.Name);
                            regions.Add(new
                            {
                                name = reg.Name,
                                assembly_name = asmName,
                                start_station = Math.Round(reg.StartStation, 3),
                                end_station = Math.Round(reg.EndStation, 3)
                            });
                        }
                    }

                    baselines.Add(new
                    {
                        name = bl.Name,
                        alignment_name = alignName,
                        profile_name = profName,
                        start_station = SafeGet(() => Math.Round(bl.StartStation, 3), 0.0),
                        end_station = SafeGet(() => Math.Round(bl.EndStation, 3), 0.0),
                        region_count = bl.BaselineRegions.Count,
                        regions = regions
                    });
                }
            }
            catch { }
            return baselines;
        }

        private static List<object> InspectParcels(
            Database db, CivilDocument cdoc, Transaction tr, McpCivilInspectOptions opt, List<string> parcelSegments)
        {
            var parcels = new List<object>();
            int parcelSegmentCount = 0;
            try
            {
                var rxParcelSegment = Autodesk.AutoCAD.Runtime.RXClass.GetClass(typeof(ParcelSegment));
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                foreach (ObjectId entId in ms)
                {
                    if (entId.IsNull || entId.IsErased || !entId.ObjectClass.IsDerivedFrom(rxParcelSegment))
                        continue;
                    if (tr.GetObject(entId, OpenMode.ForRead) is ParcelSegment seg)
                    {
                        parcelSegmentCount++;
                        if (!opt.SummaryOnly)
                            parcelSegments.Add(seg.Handle.ToString());
                    }
                }
            }
            catch { }

            foreach (ObjectId siteId in cdoc.GetSiteIds())
            {
                if (siteId.IsNull || siteId.IsErased || tr.GetObject(siteId, OpenMode.ForRead) is not Site site) continue;
                foreach (ObjectId pId in site.GetParcelIds())
                {
                    if (pId.IsNull || pId.IsErased || tr.GetObject(pId, OpenMode.ForRead) is not CivilParcel parcel) continue;
                    if (!string.IsNullOrWhiteSpace(opt.TargetName) &&
                        !parcel.Name.Contains(opt.TargetName, StringComparison.OrdinalIgnoreCase))
                        continue;

                    ReadParcelGeometry(parcel, out double[] pBbox, out double[] pCentroid);
                    parcels.Add(new
                    {
                        site_name = site.Name,
                        site_id = site.Handle.ToString(),
                        name = parcel.Name,
                        number = SafeGet(() => (int)parcel.Number, 0),
                        handle = parcel.Handle.ToString(),
                        tax_id = SafeGet(() => parcel.TaxId, 0).ToString(),
                        layer = SafeGet(() => parcel.Layer, ""),
                        style = SafeGet(() => parcel.StyleName, ""),
                        style_id = SafeGet(() => parcel.StyleId.Handle.ToString(), ""),
                        area_m2 = SafeGet(() => Math.Round(parcel.Area, 2), 0.0),
                        perimeter_m = GetParcelPerimeter(parcel),
                        bounding_box = pBbox,
                        centroid = pCentroid,
                        parcel_segments_count = parcelSegmentCount,
                        description = SafeGet(() => parcel.Description, "")
                    });
                }
            }
            return parcels;
        }

        private static void ReadParcelGeometry(CivilParcel parcel, out double[] bbox, out double[] centroid)
        {
            bbox = new double[] { 0, 0, 0, 0 };
            centroid = new double[] { 0, 0 };
            try
            {
                Extents3d pExt = parcel.GeometricExtents;
                bbox = new[] { Math.Round(pExt.MinPoint.X, 4), Math.Round(pExt.MinPoint.Y, 4), Math.Round(pExt.MaxPoint.X, 4), Math.Round(pExt.MaxPoint.Y, 4) };
                centroid = new[] { Math.Round(parcel.Centroid.X, 4), Math.Round(parcel.Centroid.Y, 4) };
            }
            catch
            {
                try
                {
                    Extents3d pExt = parcel.GeometricExtents;
                    centroid = new[] { Math.Round((pExt.MinPoint.X + pExt.MaxPoint.X) / 2.0, 4), Math.Round((pExt.MinPoint.Y + pExt.MaxPoint.Y) / 2.0, 4) };
                }
                catch { }
            }
        }

        private static List<object> InspectPipeNetworks(CivilDocument cdoc, Transaction tr, McpCivilInspectOptions opt)
        {
            var pipeNetworks = new List<object>();
            foreach (ObjectId netId in cdoc.GetPipeNetworkIds())
            {
                if (netId.IsNull || netId.IsErased || tr.GetObject(netId, OpenMode.ForRead) is not Network net) continue;
                if (!string.IsNullOrWhiteSpace(opt.TargetName) &&
                    !net.Name.Contains(opt.TargetName, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (opt.SummaryOnly)
                {
                    pipeNetworks.Add(new
                    {
                        name = net.Name,
                        handle = net.Handle.ToString(),
                        pipe_count = net.GetPipeIds().Count,
                        structure_count = net.GetStructureIds().Count
                    });
                    continue;
                }

                var pipes = ReadNetworkPipes(net, tr);
                var structures = ReadNetworkStructures(net, tr);
                pipeNetworks.Add(new
                {
                    name = net.Name,
                    handle = net.Handle.ToString(),
                    pipe_count = pipes.Count,
                    structure_count = structures.Count,
                    pipes = pipes,
                    structures = structures
                });
            }
            return pipeNetworks;
        }

        private static List<object> ReadNetworkPipes(Network net, Transaction tr)
        {
            var pipes = new List<object>();
            foreach (ObjectId pipeId in net.GetPipeIds())
            {
                if (pipeId.IsNull || pipeId.IsErased || tr.GetObject(pipeId, OpenMode.ForRead) is not Pipe pipe) continue;
                pipes.Add(new
                {
                    name = pipe.Name,
                    handle = pipe.Handle.ToString(),
                    inner_diameter_mm = SafeGet(() => Math.Round(pipe.InnerDiameterOrWidth * 1000.0, 1), 0.0),
                    length_2d = SafeGet(() => Math.Round(pipe.Length2DCenterToCenter, 3), 0.0),
                    length_3d = SafeGet(() => Math.Round(pipe.Length3DCenterToCenter, 3), 0.0),
                    slope_pct = SafeGet(() => Math.Round(pipe.Slope * 100.0, 3), 0.0),
                    start_point = new[] { Math.Round(pipe.StartPoint.X, 3), Math.Round(pipe.StartPoint.Y, 3), Math.Round(pipe.StartPoint.Z, 3) },
                    end_point = new[] { Math.Round(pipe.EndPoint.X, 3), Math.Round(pipe.EndPoint.Y, 3), Math.Round(pipe.EndPoint.Z, 3) }
                });
            }
            return pipes;
        }

        private static List<object> ReadNetworkStructures(Network net, Transaction tr)
        {
            var structures = new List<object>();
            foreach (ObjectId stId in net.GetStructureIds())
            {
                if (stId.IsNull || stId.IsErased || tr.GetObject(stId, OpenMode.ForRead) is not Structure st) continue;
                structures.Add(new
                {
                    name = st.Name,
                    handle = st.Handle.ToString(),
                    location = new[] { Math.Round(st.Location.X, 3), Math.Round(st.Location.Y, 3), Math.Round(st.Location.Z, 3) },
                    rim_elevation = SafeGet(() => Math.Round(st.RimElevation, 3), 0.0),
                    sump_elevation = SafeGet(() => Math.Round(st.SumpElevation, 3), 0.0)
                });
            }
            return structures;
        }

        private static List<object> InspectCogoPoints(
            CivilDocument cdoc, Transaction tr, McpCivilInspectOptions opt, int totalCogoPoints)
        {
            var cogoPointsSample = new List<object>();
            try
            {
                int cogoStart = Math.Max(0, (opt.Page - 1) * opt.PageSize);
                int cogoEnd = Math.Min(totalCogoPoints, cogoStart + Math.Min(opt.PageSize, opt.MaxItems));
                int curIdx = 0;
                foreach (ObjectId ptId in cdoc.CogoPoints)
                {
                    if (curIdx >= cogoEnd) break;
                    if (curIdx >= cogoStart && !ptId.IsNull && !ptId.IsErased && tr.GetObject(ptId, OpenMode.ForRead) is CogoPoint cp)
                    {
                        cogoPointsSample.Add(new
                        {
                            point_number = SafeGet(() => (int)cp.PointNumber, 0),
                            point_name = SafeGet(() => cp.PointName, ""),
                            easting = SafeGet(() => Math.Round(cp.Easting, 3), 0.0),
                            northing = SafeGet(() => Math.Round(cp.Northing, 3), 0.0),
                            elevation = SafeGet(() => Math.Round(cp.Elevation, 3), 0.0),
                            description = SafeGet(() => cp.RawDescription, "")
                        });
                    }
                    curIdx++;
                }
            }
            catch { }
            return cogoPointsSample;
        }

        private static List<object> InspectAssemblies(CivilDocument cdoc, Transaction tr, CivilInspectNameCache nameCache)
        {
            var assemblies = new List<object>();
            try
            {
                foreach (ObjectId asmId in cdoc.AssemblyCollection)
                {
                    if (asmId.IsNull || asmId.IsErased) continue;
                    if (tr.GetObject(asmId, OpenMode.ForRead) is Assembly asm)
                    {
                        nameCache.Assemblies[asmId] = asm.Name ?? "";
                        assemblies.Add(new
                        {
                            name = asm.Name,
                            handle = asm.Handle.ToString(),
                            layer = SafeGet(() => asm.Layer, "")
                        });
                    }
                }
            }
            catch { }
            return assemblies;
        }

        private static T SafeGet<T>(Func<T> getter, T fallback)
        {
            try { return getter(); }
            catch { return fallback; }
        }

        private static double GetParcelPerimeter(CivilParcel parcel)
        {
            try
            {
                if (parcel.BaseCurve != null)
                {
                    Curve c = parcel.BaseCurve;
                    return Math.Round(Math.Abs(c.GetDistanceAtParameter(c.EndParam) - c.GetDistanceAtParameter(c.StartParam)), 4);
                }
            }
            catch { }
            try
            {
                Extents3d ext = parcel.GeometricExtents;
                return Math.Round(2 * ((ext.MaxPoint.X - ext.MinPoint.X) + (ext.MaxPoint.Y - ext.MinPoint.Y)), 4);
            }
            catch { }
            return 0.0;
        }

        private static Alignment? FindAlignment(
            CivilDocument cdoc,
            Transaction tr,
            string nameFilter,
            bool requireSampleLines,
            bool strictExactOnly = false,
            OpenMode openMode = OpenMode.ForRead)
        {
            var items = new List<Alignment>();
            foreach (ObjectId aId in cdoc.GetAlignmentIds())
            {
                if (aId.IsNull || aId.IsErased) continue;
                if (tr.GetObject(aId, openMode) is Alignment al)
                {
                    if (string.IsNullOrWhiteSpace(nameFilter) && requireSampleLines && al.GetSampleLineGroupIds().Count == 0)
                        continue;
                    items.Add(al);
                }
            }

            if (items.Count == 0 && string.IsNullOrWhiteSpace(nameFilter))
                return null;

            McpResolveResult<Alignment> res = McpNameResolver.Resolve(
                items, a => a.Name, null, nameFilter,
                strictExactOnly: strictExactOnly, allowDefaultFirstWhenEmpty: true, entityKindLabel: "tuyến (Alignment)");

            if (res.Ok) return res.Value;
            if (res.Status == McpResolveStatus.Ambiguous)
                throw new McpHttpException(409, "ambiguous_alignment", res.ErrorMessage ?? $"Tên Alignment '{nameFilter}' bị mơ hồ.",
                    new Dictionary<string, object?> { ["candidates"] = res.Candidates, ["nothing_ran"] = true });
            if (!string.IsNullOrWhiteSpace(nameFilter))
                throw new McpHttpException(404, "alignment_not_found", res.ErrorMessage ?? $"Không tìm thấy Alignment '{nameFilter}'.",
                    new Dictionary<string, object?> { ["candidates"] = res.Candidates, ["nothing_ran"] = true });
            return null;
        }

        private static CivSurface? FindSurface(
            CivilDocument cdoc,
            Transaction tr,
            string nameFilter,
            bool strictExactOnly = false,
            OpenMode openMode = OpenMode.ForRead)
        {
            var items = new List<CivSurface>();
            foreach (ObjectId sId in cdoc.GetSurfaceIds())
            {
                if (sId.IsNull || sId.IsErased) continue;
                if (tr.GetObject(sId, openMode) is CivSurface surf)
                    items.Add(surf);
            }

            if (items.Count == 0 && string.IsNullOrWhiteSpace(nameFilter))
                return null;

            McpResolveResult<CivSurface> res = McpNameResolver.Resolve(
                items, s => s.Name, null, nameFilter,
                strictExactOnly: strictExactOnly, allowDefaultFirstWhenEmpty: true, entityKindLabel: "bề mặt (Surface)");

            if (res.Ok) return res.Value;
            if (res.Status == McpResolveStatus.Ambiguous)
                throw new McpHttpException(409, "ambiguous_surface", res.ErrorMessage ?? $"Tên Surface '{nameFilter}' bị mơ hồ.",
                    new Dictionary<string, object?> { ["candidates"] = res.Candidates, ["nothing_ran"] = true });
            if (!string.IsNullOrWhiteSpace(nameFilter))
                throw new McpHttpException(404, "surface_not_found", res.ErrorMessage ?? $"Không tìm thấy Surface '{nameFilter}'.",
                    new Dictionary<string, object?> { ["candidates"] = res.Candidates, ["nothing_ran"] = true });
            return null;
        }

        private static void GetSampleLineOffsets(SampleLine sl, Alignment al, out double leftWidth, out double rightWidth)
        {
            leftWidth = 0;
            rightWidth = 0;
            try
            {
                foreach (SampleLineVertex v in sl.Vertices)
                {
                    double s = 0, off = 0;
                    al.StationOffset(v.Location.X, v.Location.Y, ref s, ref off);
                    if (v.Side == SampleLineVertexSideType.Left)
                        leftWidth = Math.Max(leftWidth, Math.Abs(off));
                    else if (v.Side == SampleLineVertexSideType.Right)
                        rightWidth = Math.Max(rightWidth, Math.Abs(off));
                }
            }
            catch { }
        }

        private static double? TryGetProfileElevation(Profile? prof, double station)
        {
            if (prof == null) return null;
            try { return Math.Round(prof.ElevationAt(station), 3); }
            catch { return null; }
        }

        private static double? TryGetElevation(Profile? egProf, CivSurface? egSurf, double station, double x, double y)
        {
            if (egProf != null)
            {
                try { return Math.Round(egProf.ElevationAt(station), 3); }
                catch { }
            }
            if (egSurf != null)
            {
                try { return Math.Round(egSurf.FindElevationAtXY(x, y), 3); }
                catch { }
            }
            return null;
        }

        private static string FormatStationKm(double station)
        {
            int km = (int)Math.Floor(station / 1000.0);
            double rem = station - km * 1000.0;
            return string.Format(CultureInfo.InvariantCulture, "Km{0}+{1:000.00}", km, rem);
        }
    }
}
