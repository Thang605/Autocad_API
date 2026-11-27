using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MyFirstProject.Commands.AT.XuatSolidBodyRaIfc.Core
{
    internal sealed partial class IfcWriter
    {
        private int WriteExportItem(IfcExportItem item, int storeyPlacementId)
        {
            int geomId = _options.SchemaVersion == IfcSchemaVersion.Ifc2x3
                ? WriteFacetedBrepGeometry(item.Mesh)
                : WriteTriangulatedFaceSetGeometry(item.Mesh);

            if (_options.ExportColors && item.Color.HasValue)
            {
                AttachColorStyle(geomId, item.Color.Value);
            }

            string repType = _options.SchemaVersion == IfcSchemaVersion.Ifc2x3 ? "Brep" : "Tessellation";
            int shapeRepId = WriteEntity($"IFCSHAPEREPRESENTATION(#{_bodySubContextId},'Body','{repType}',(#{geomId}))");
            int prodShapeId = WriteEntity($"IFCPRODUCTDEFINITIONSHAPE($,$,(#{shapeRepId}))");
            int productPlacementId = WriteEntity($"IFCLOCALPLACEMENT(#{storeyPlacementId},#{_originAxisId})");

            string normalizedClass = ResolveIfcClassName(item.IfcClass, _options.SchemaVersion);
            int productId = WriteProductEntity(normalizedClass, item, productPlacementId, prodShapeId);

            foreach (IfcPropertySetData pset in item.PropertySets)
            {
                if (pset.Properties.Count == 0) continue;
                WritePropertySet(productId, pset);
            }

            return productId;
        }

        private int WriteTriangulatedFaceSetGeometry(IfcMeshData mesh)
        {
            var ptSb = new StringBuilder(mesh.Vertices.Count * 24);
            ptSb.Append("IFCCARTESIANPOINTLIST3D((");
            for (int i = 0; i < mesh.Vertices.Count; i++)
            {
                if (i > 0) ptSb.Append(',');
                Vec3 v = mesh.Vertices[i];
                ptSb.Append('(')
                    .Append(IfcStepFormatter.Num(v.X)).Append(',')
                    .Append(IfcStepFormatter.Num(v.Y)).Append(',')
                    .Append(IfcStepFormatter.Num(v.Z)).Append(')');
            }
            ptSb.Append("))");
            int ptListId = WriteEntity(ptSb.ToString());

            var triSb = new StringBuilder(mesh.Triangles.Count * 16);
            triSb.Append("IFCTRIANGULATEDFACESET(#").Append(ptListId).Append(",$,.T.,(");
            for (int i = 0; i < mesh.Triangles.Count; i++)
            {
                if (i > 0) triSb.Append(',');
                TriIndex t = mesh.Triangles[i];
                triSb.Append('(')
                    .Append(t.A + 1).Append(',')
                    .Append(t.B + 1).Append(',')
                    .Append(t.C + 1).Append(')');
            }
            triSb.Append("),$)");
            return WriteEntity(triSb.ToString());
        }

        private int WriteFacetedBrepGeometry(IfcMeshData mesh)
        {
            var ptIds = new int[mesh.Vertices.Count];
            for (int i = 0; i < mesh.Vertices.Count; i++)
            {
                Vec3 v = mesh.Vertices[i];
                ptIds[i] = WriteEntity(
                    $"IFCCARTESIANPOINT(({IfcStepFormatter.Num(v.X)},{IfcStepFormatter.Num(v.Y)},{IfcStepFormatter.Num(v.Z)}))");
            }

            var faceIds = new int[mesh.Triangles.Count];
            for (int i = 0; i < mesh.Triangles.Count; i++)
            {
                TriIndex t = mesh.Triangles[i];
                int loopId = WriteEntity($"IFCPOLYLOOP((#{ptIds[t.A]},#{ptIds[t.B]},#{ptIds[t.C]}))");
                int boundId = WriteEntity($"IFCFACEOUTERBOUND(#{loopId},.T.)");
                faceIds[i] = WriteEntity($"IFCFACE((#{boundId}))");
            }

            int shellId = WriteEntity($"IFCCLOSEDSHELL(({IdList(faceIds)}))");
            return WriteEntity($"IFCFACETEDBREP(#{shellId})");
        }

        private void AttachColorStyle(int geomId, IfcColorRgba color)
        {
            if (!_surfaceStyleCache.TryGetValue(color, out int surfaceStyleId))
            {
                double r = Math.Round(color.R / 255.0, 4);
                double g = Math.Round(color.G / 255.0, 4);
                double b = Math.Round(color.B / 255.0, 4);

                int rgbId = WriteEntity(
                    $"IFCCOLOURRGB($,{IfcStepFormatter.Num(r)},{IfcStepFormatter.Num(g)},{IfcStepFormatter.Num(b)})");
                int renderingId = WriteEntity(
                    $"IFCSURFACESTYLERENDERING(#{rgbId},{IfcStepFormatter.Num(color.Transparency)},$,$,$,$,$,$,.NOTDEFINED.)");
                string styleName = $"Color_{color.R}_{color.G}_{color.B}";
                surfaceStyleId = WriteEntity(
                    $"IFCSURFACESTYLE({Q(styleName)},.BOTH.,(#{renderingId}))");
                _surfaceStyleCache[color] = surfaceStyleId;
            }

            if (_options.SchemaVersion == IfcSchemaVersion.Ifc2x3)
            {
                if (!_psaCache.TryGetValue(surfaceStyleId, out int psaId))
                {
                    psaId = WriteEntity($"IFCPRESENTATIONSTYLEASSIGNMENT((#{surfaceStyleId}))");
                    _psaCache[surfaceStyleId] = psaId;
                }
                WriteEntity($"IFCSTYLEDITEM(#{geomId},(#{psaId}),$)");
            }
            else
            {
                WriteEntity($"IFCSTYLEDITEM(#{geomId},(#{surfaceStyleId}),$)");
            }
        }

        private static string ResolveIfcClassName(string requestedClass, IfcSchemaVersion schema)
        {
            string upper = string.IsNullOrWhiteSpace(requestedClass)
                ? "IFCBUILDINGELEMENTPROXY"
                : requestedClass.Trim().ToUpperInvariant();

            if (schema == IfcSchemaVersion.Ifc2x3)
            {
                return upper switch
                {
                    "IFCSLAB" or "IFCBEAM" or "IFCCOLUMN" or "IFCWALL" or "IFCFOOTING" or "IFCPILE" => upper,
                    _ => "IFCBUILDINGELEMENTPROXY"
                };
            }

            return upper switch
            {
                "IFCBUILDINGELEMENTPROXY" or "IFCCIVILELEMENT" or "IFCSLAB" or "IFCBEAM" or "IFCCOLUMN"
                    or "IFCWALL" or "IFCFOOTING" or "IFCPILE" or "IFCPIPESEGMENT" or "IFCGEOGRAPHICELEMENT" => upper,
                _ => "IFCBUILDINGELEMENTPROXY"
            };
        }

        private int WriteProductEntity(string upperClass, IfcExportItem item, int productPlacementId, int prodShapeId)
        {
            string guid = Q(item.GlobalId);
            string name = Q(item.Name);
            string desc = IfcStepFormatter.OptionalQuote(item.Description);
            string objType = IfcStepFormatter.OptionalQuote(item.LayerName);
            string tag = IfcStepFormatter.OptionalQuote(item.Tag);

            string baseArgs = $"{guid},#{_ownerHistoryId},{name},{desc},{objType},#{productPlacementId},#{prodShapeId},{tag}";

            if (_options.SchemaVersion == IfcSchemaVersion.Ifc2x3)
            {
                return upperClass switch
                {
                    "IFCWALL" or "IFCBEAM" or "IFCCOLUMN" => WriteEntity($"{upperClass}({baseArgs})"),
                    "IFCSLAB" or "IFCFOOTING" => WriteEntity($"{upperClass}({baseArgs},.NOTDEFINED.)"),
                    "IFCPILE" => WriteEntity($"{upperClass}({baseArgs},.NOTDEFINED.,$)"),
                    _ => WriteEntity($"IFCBUILDINGELEMENTPROXY({baseArgs},.ELEMENT.)")
                };
            }

            return upperClass switch
            {
                "IFCCIVILELEMENT" => WriteEntity($"IFCCIVILELEMENT({baseArgs})"),
                _ => WriteEntity($"{upperClass}({baseArgs},.NOTDEFINED.)")
            };
        }

        private void WritePropertySet(int productId, IfcPropertySetData pset)
        {
            var propIds = new List<int>(pset.Properties.Count);
            foreach (IfcPropertyEntry entry in pset.Properties)
            {
                if (string.IsNullOrWhiteSpace(entry.Name)) continue;

                string nominalValue = FormatNominalValue(entry);
                int propId = WriteEntity($"IFCPROPERTYSINGLEVALUE({Q(entry.Name)},$,{nominalValue},$)");
                propIds.Add(propId);
            }

            if (propIds.Count == 0) return;

            string psetName = FormatPropertySetName(pset.Name, _options.PsetDotMode);
            int psetId = WriteEntity($"IFCPROPERTYSET({Q(IfcGuid.NewGuid())},#{_ownerHistoryId},{Q(psetName)},$,({IdList(propIds)}))");
            WriteEntity($"IFCRELDEFINESBYPROPERTIES({Q(IfcGuid.NewGuid())},#{_ownerHistoryId},$,$,(#{productId}),#{psetId})");
        }

        private static string FormatPropertySetName(string name, IfcPsetDotMode mode)
        {
            if (string.IsNullOrEmpty(name) || mode == IfcPsetDotMode.KeepOriginal || !name.Contains('.'))
                return name;

            return mode switch
            {
                IfcPsetDotMode.ReplaceDotWithDash => Regex.Replace(name, @"\s*\.\s*", " - ").Trim(),
                IfcPsetDotMode.ReplaceDotWithParen => Regex.Replace(name, @"\.\s*", ") ").Trim(),
                IfcPsetDotMode.ReplaceDotWithMiddleDot => name.Replace('.', '\u00B7'),
                _ => name
            };
        }

        private static string FormatNominalValue(IfcPropertyEntry entry)
        {
            if (entry.Value == null)
            {
                return entry.Kind switch
                {
                    IfcPropertyKind.Real => "IFCREAL(0.)",
                    IfcPropertyKind.Integer => "IFCINTEGER(0)",
                    IfcPropertyKind.Boolean => "IFCBOOLEAN(.F.)",
                    _ => "$"
                };
            }

            switch (entry.Kind)
            {
                case IfcPropertyKind.Real:
                    double d = Convert.ToDouble(entry.Value, CultureInfo.InvariantCulture);
                    return $"IFCREAL({IfcStepFormatter.Num(d)})";
                case IfcPropertyKind.Integer:
                    long l = Convert.ToInt64(entry.Value, CultureInfo.InvariantCulture);
                    return $"IFCINTEGER({l})";
                case IfcPropertyKind.Boolean:
                    bool b = Convert.ToBoolean(entry.Value, CultureInfo.InvariantCulture);
                    return $"IFCBOOLEAN({IfcStepFormatter.Bool(b)})";
                default:
                    string textVal = entry.Value.ToString() ?? "";
                    if (textVal.Length == 0) return "$";
                    return textVal.Length <= 255
                        ? $"IFCLABEL({Q(textVal)})"
                        : $"IFCTEXT({Q(textVal)})";
            }
        }
    }
}
