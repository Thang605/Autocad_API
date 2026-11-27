using System;
using System.Collections.Generic;
using Autodesk.Aec.PropertyData.DatabaseServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Commands.AT.XuatSolidBodyRaIfc.Core;
using AcadFace = Autodesk.AutoCAD.DatabaseServices.Face;
using AcadSurface = Autodesk.AutoCAD.DatabaseServices.Surface;
using CadBody = Autodesk.AutoCAD.DatabaseServices.Body;
using CadColor = Autodesk.AutoCAD.Colors.Color;
using Entity = Autodesk.AutoCAD.DatabaseServices.Entity;

namespace MyFirstProject.Commands.AT.XuatSolidBodyRaIfc
{
    internal static partial class XuatSolidBodyRaIfcService
    {
        private sealed class LayerVisualInfo
        {
            public string Name { get; set; } = "0";
            public bool IsHidden { get; set; }
            public CadColor? Color { get; set; }
            public double Transparency { get; set; }
        }

        private static void ExtractFromEntity(
            Transaction tr,
            Database hostDb,
            Dictionary<Database, Transaction> extraTrs,
            Entity ent,
            Matrix3d transform,
            CadColor? parentBlockColor,
            double parentBlockTransparency,
            List<BlockReference> parentBlockRefs,
            Dictionary<ObjectId, LayerVisualInfo> layerCache,
            Dictionary<ObjectId, PropertySetDefinition?> defCache,
            HashSet<ObjectId> visitedBlocks,
            double unitScale,
            XuatSolidBodyRaIfcOptions options,
            List<IfcExportItem> items,
            IfcExportResult result)
        {
            if (ent == null || ent.IsErased) return;

            LayerVisualInfo layerInfo = GetLayerInfo(tr, ent.LayerId, ent.Layer, layerCache);
            if (options.SkipHiddenLayers && (!ent.Visible || layerInfo.IsHidden))
            {
                result.SkippedCount++;
                return;
            }

            if (ent is BlockReference br)
            {
                if (!options.IncludeBlockReferences) return;
                ExtractBlockReference(
                    tr, hostDb, extraTrs, br, transform, parentBlockColor, parentBlockTransparency,
                    parentBlockRefs, layerInfo, layerCache, defCache, visitedBlocks, unitScale, options, items, result);
                return;
            }

            if (!IsSupportedGeometry(ent, options, out string entityType))
                return;

            IfcMeshData? mesh = TessellateEntity(ent, transform, unitScale, options.MeshQuality);
            if (mesh == null || mesh.Vertices.Count < 3 || mesh.Triangles.Count == 0)
            {
                result.SkippedCount++;
                result.Warnings.Add($"Không thể lưới hóa đối tượng {entityType} (Handle {ent.Handle}, Layer {layerInfo.Name}).");
                return;
            }

            IfcColorRgba? color = options.ExportColors
                ? ResolveEffectiveColor(ent, layerInfo, parentBlockColor, parentBlockTransparency)
                : null;

            var item = new IfcExportItem
            {
                GlobalId = IfcGuid.NewGuid(),
                LayerName = layerInfo.Name,
                EntityType = entityType,
                IfcClass = options.DefaultIfcClass,
                Tag = ent.Handle.ToString(),
                Mesh = mesh,
                Color = color
            };

            PopulatePropertySets(
                tr, hostDb, extraTrs, ent, parentBlockRefs, entityType, layerInfo.Name,
                mesh, unitScale, options, defCache, item, result.Warnings, out string? preferredName, out int aecPsetCount);
            item.Name = !string.IsNullOrWhiteSpace(preferredName)
                ? preferredName!
                : $"{layerInfo.Name}_{ent.Handle}";
            item.Description = $"{entityType} (Layer: {layerInfo.Name})";

            items.Add(item);
            result.TotalTriangles += mesh.Triangles.Count;
            if (entityType == "Solid3d") result.SolidCount++;
            else if (entityType == "Body") result.BodyCount++;
            else if (entityType == "Surface") result.SurfaceCount++;
            else result.OtherCount++;

            if (aecPsetCount > 0)
            {
                result.ItemsWithAecPsets++;
                result.TotalAecPsets += aecPsetCount;
            }
            else
            {
                result.ItemsWithoutAecPsets++;
            }
        }

        private static void ExtractBlockReference(
            Transaction tr,
            Database hostDb,
            Dictionary<Database, Transaction> extraTrs,
            BlockReference br,
            Matrix3d parentTransform,
            CadColor? parentBlockColor,
            double parentBlockTransparency,
            List<BlockReference> parentBlockRefs,
            LayerVisualInfo brLayerInfo,
            Dictionary<ObjectId, LayerVisualInfo> layerCache,
            Dictionary<ObjectId, PropertySetDefinition?> defCache,
            HashSet<ObjectId> visitedBlocks,
            double unitScale,
            XuatSolidBodyRaIfcOptions options,
            List<IfcExportItem> items,
            IfcExportResult result)
        {
            ObjectId btrId = br.BlockTableRecord;
            if (!btrId.IsValid || btrId.IsErased || !visitedBlocks.Add(btrId)) return;

            parentBlockRefs.Add(br);
            try
            {
                Transaction btrTr = GetTransactionForId(btrId, tr, hostDb, extraTrs);
                if (btrTr.GetObject(btrId, OpenMode.ForRead) is not BlockTableRecord btr) return;

                CadColor? blockColor = ResolveBlockEntityColor(br, brLayerInfo, parentBlockColor);
                double blockTransp = ResolveEntityTransparency(br, brLayerInfo, parentBlockTransparency);
                Matrix3d nextTransform = parentTransform * br.BlockTransform;

                foreach (ObjectId childId in btr)
                {
                    if (!childId.IsValid || childId.IsErased) continue;
                    Transaction childTr = GetTransactionForId(childId, tr, hostDb, extraTrs);
                    if (childTr.GetObject(childId, OpenMode.ForRead) is not Entity childEnt) continue;

                    ExtractFromEntity(
                        tr, hostDb, extraTrs, childEnt, nextTransform, blockColor, blockTransp,
                        parentBlockRefs, layerCache, defCache, visitedBlocks, unitScale, options, items, result);
                }
            }
            finally
            {
                parentBlockRefs.RemoveAt(parentBlockRefs.Count - 1);
                visitedBlocks.Remove(btrId);
            }
        }

        private static bool IsSupportedGeometry(Entity ent, XuatSolidBodyRaIfcOptions options, out string entityType)
        {
            if (ent is Solid3d)
            {
                entityType = "Solid3d";
                return options.IncludeSolid3d;
            }
            if (ent is CadBody)
            {
                entityType = "Body";
                return options.IncludeBody;
            }
            if (ent is AcadSurface)
            {
                entityType = "Surface";
                return options.IncludeSurface;
            }
            if (ent is SubDMesh)
            {
                entityType = "SubDMesh";
                return options.IncludeOtherMeshes;
            }
            if (ent is PolyFaceMesh)
            {
                entityType = "PolyFaceMesh";
                return options.IncludeOtherMeshes;
            }
            if (ent is AcadFace)
            {
                entityType = "3DFace";
                return options.IncludeOtherMeshes;
            }

            entityType = "";
            return false;
        }

        private static LayerVisualInfo GetLayerInfo(
            Transaction tr,
            ObjectId layerId,
            string fallbackName,
            Dictionary<ObjectId, LayerVisualInfo> cache)
        {
            if (cache.TryGetValue(layerId, out LayerVisualInfo? info)) return info;

            info = new LayerVisualInfo { Name = string.IsNullOrWhiteSpace(fallbackName) ? "0" : fallbackName };
            if (layerId.IsValid && !layerId.IsErased && tr.GetObject(layerId, OpenMode.ForRead) is LayerTableRecord ltr)
            {
                info.Name = ltr.Name;
                info.IsHidden = ltr.IsOff || ltr.IsFrozen;
                info.Color = ltr.Color;
                info.Transparency = ltr.Transparency.IsByAlpha
                    ? (255 - ltr.Transparency.Alpha) / 255.0
                    : 0.0;
            }
            cache[layerId] = info;
            return info;
        }

        private static CadColor? ResolveBlockEntityColor(Entity ent, LayerVisualInfo layerInfo, CadColor? parentBlockColor)
        {
            if (ent.Color.IsByLayer) return layerInfo.Color;
            if (ent.Color.IsByBlock) return parentBlockColor;
            return ent.Color;
        }

        private static double ResolveEntityTransparency(Entity ent, LayerVisualInfo layerInfo, double parentBlockTransparency)
        {
            if (ent.Transparency.IsByAlpha) return (255 - ent.Transparency.Alpha) / 255.0;
            if (ent.Transparency.IsByBlock) return parentBlockTransparency;
            return layerInfo.Transparency;
        }

        private static IfcColorRgba? ResolveEffectiveColor(
            Entity ent,
            LayerVisualInfo layerInfo,
            CadColor? parentBlockColor,
            double parentBlockTransparency)
        {
            CadColor? cadColor = ent.Color;
            if (cadColor.IsByLayer) cadColor = layerInfo.Color;
            else if (cadColor.IsByBlock) cadColor = parentBlockColor ?? layerInfo.Color;

            if (cadColor == null) return null;

            System.Drawing.Color rgb = cadColor.ColorValue;
            double transp = ResolveEntityTransparency(ent, layerInfo, parentBlockTransparency);
            return new IfcColorRgba(rgb.R, rgb.G, rgb.B, transp);
        }
    }
}
