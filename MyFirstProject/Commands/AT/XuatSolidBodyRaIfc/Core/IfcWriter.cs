using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MyFirstProject.Commands.AT.XuatSolidBodyRaIfc.Core
{
    /// <summary>
    /// Ghi file STEP Physical File (.ifc) theo chuẩn IFC4, IFC4X3_ADD2 hoặc IFC2X3.
    /// Ghi trực tiếp qua StreamWriter để tối ưu bộ nhớ với mô hình lớn.
    /// </summary>
    internal sealed partial class IfcWriter : IDisposable
    {
        private readonly StreamWriter _writer;
        private readonly XuatSolidBodyRaIfcOptions _options;
        private readonly bool _outputInMeters;
        private readonly Vec3 _offset;

        private int _nextId = 1;
        private int _ownerHistoryId;
        private int _bodySubContextId;
        private int _originAxisId;
        private int _sitePlacementId;
        private int _buildingPlacementId;
        private int _siteId;
        private int _buildingId;

        private readonly Dictionary<IfcColorRgba, int> _surfaceStyleCache = new Dictionary<IfcColorRgba, int>();
        private readonly Dictionary<int, int> _psaCache = new Dictionary<int, int>();

        public IfcWriter(string outputPath, XuatSolidBodyRaIfcOptions options, bool outputInMeters, Vec3 offset)
        {
            string? dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            _writer = new StreamWriter(outputPath, append: false, encoding: Encoding.ASCII, bufferSize: 65536);
            _options = options;
            _outputInMeters = outputInMeters;
            _offset = offset;
        }

        public void WriteAll(IReadOnlyList<IfcExportItem> items)
        {
            WriteHeader();
            WriteCoreContext();

            // Tạo danh sách các Storey và gom item theo Storey
            var storeyGroups = BuildStoreyBuckets(items);
            var storeyIds = new List<int>(storeyGroups.Count);
            var layerBuckets = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);

            foreach (var bucket in storeyGroups)
            {
                int storeyId = WriteStorey(bucket.StoreyName, out int storeyPlacementId);
                storeyIds.Add(storeyId);

                var productIdsInStorey = new List<int>(bucket.Items.Count);
                foreach (IfcExportItem item in bucket.Items)
                {
                    if (item.Mesh.Vertices.Count == 0 || item.Mesh.Triangles.Count == 0) continue;

                    int productId = WriteExportItem(item, storeyPlacementId);
                    productIdsInStorey.Add(productId);

                    if (!layerBuckets.TryGetValue(item.LayerName, out var layerList))
                    {
                        layerList = new List<int>();
                        layerBuckets[item.LayerName] = layerList;
                    }
                    layerList.Add(productId);
                }

                if (productIdsInStorey.Count > 0)
                {
                    WriteEntity(
                        $"IFCRELCONTAINEDINSPATIALSTRUCTURE({Q(IfcGuid.NewGuid())},#{_ownerHistoryId},'SpatialContainer',$,({IdList(productIdsInStorey)}),#{storeyId})");
                }
            }

            WriteEntity($"IFCRELAGGREGATES({Q(IfcGuid.NewGuid())},#{_ownerHistoryId},'BuildingContainer',$,#{_buildingId},({IdList(storeyIds)}))");

            if (_options.GroupingMode == IfcGroupingMode.SingleStoreyWithLayerGroups)
            {
                WriteLayerGroups(layerBuckets);
            }

            _writer.WriteLine("ENDSEC;");
            _writer.WriteLine("END-ISO-10303-21;");
            _writer.Flush();
        }

        private void WriteHeader()
        {
            string fileName = Path.GetFileName(_options.OutputFilePath);
            string timestamp = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
            string author = string.IsNullOrWhiteSpace(_options.AuthorName) ? Environment.UserName : _options.AuthorName;
            string viewDef = IfcStepFormatter.GetViewDefinition(_options.SchemaVersion);
            string schema = IfcStepFormatter.GetSchemaHeaderName(_options.SchemaVersion);

            _writer.WriteLine("ISO-10303-21;");
            _writer.WriteLine("HEADER;");
            _writer.WriteLine($"FILE_DESCRIPTION(({Q(viewDef)}),'2;1');");
            _writer.WriteLine($"FILE_NAME({Q(fileName)},{Q(timestamp)},({Q(author)}),('T27'),'Civil3D_Tools IFC Exporter','AutoCAD / Civil 3D','');");
            _writer.WriteLine($"FILE_SCHEMA(({Q(schema)}));");
            _writer.WriteLine("ENDSEC;");
            _writer.WriteLine("DATA;");
        }

        private void WriteCoreContext()
        {
            string author = string.IsNullOrWhiteSpace(_options.AuthorName) ? Environment.UserName : _options.AuthorName;
            int personId = WriteEntity($"IFCPERSON($,$,{Q(author)},$,$,$,$,$)");
            int orgId = WriteEntity("IFCORGANIZATION($,'T27',$,$,$)");
            int paoId = WriteEntity($"IFCPERSONANDORGANIZATION(#{personId},#{orgId},$)");
            int appId = WriteEntity($"IFCAPPLICATION(#{orgId},'1.0','Civil3D_Tools IFC Exporter','Civil3D_Tools')");
            long unixTs = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            _ownerHistoryId = WriteEntity($"IFCOWNERHISTORY(#{paoId},#{appId},$,.ADDED.,$,$,$,{unixTs})");

            int lengthUnitId = _outputInMeters
                ? WriteEntity("IFCSIUNIT(*,.LENGTHUNIT.,$,.METRE.)")
                : WriteEntity("IFCSIUNIT(*,.LENGTHUNIT.,.MILLI.,.METRE.)");
            int areaUnitId = WriteEntity("IFCSIUNIT(*,.AREAUNIT.,$,.SQUARE_METRE.)");
            int volUnitId = WriteEntity("IFCSIUNIT(*,.VOLUMEUNIT.,$,.CUBIC_METRE.)");
            int radianUnitId = WriteEntity("IFCSIUNIT(*,.PLANEANGLEUNIT.,$,.RADIAN.)");
            int dimExpId = WriteEntity("IFCDIMENSIONALEXPONENTS(0,0,0,0,0,0,0)");
            int degMeasureId = WriteEntity($"IFCMEASUREWITHUNIT(IFCREAL(0.0174532925199433),#{radianUnitId})");
            int angleUnitId = WriteEntity($"IFCCONVERSIONBASEDUNIT(#{dimExpId},.PLANEANGLEUNIT.,'degree',#{degMeasureId})");
            int timeUnitId = WriteEntity("IFCSIUNIT(*,.TIMEUNIT.,$,.SECOND.)");
            int massUnitId = WriteEntity("IFCSIUNIT(*,.MASSUNIT.,$,.GRAM.)");
            int unitAssignId = WriteEntity($"IFCUNITASSIGNMENT((#{lengthUnitId},#{areaUnitId},#{volUnitId},#{angleUnitId},#{timeUnitId},#{massUnitId}))");

            int originPtId = WriteEntity("IFCCARTESIANPOINT((0.,0.,0.))");
            int dirZId = WriteEntity("IFCDIRECTION((0.,0.,1.))");
            int dirXId = WriteEntity("IFCDIRECTION((1.,0.,0.))");
            _originAxisId = WriteEntity($"IFCAXIS2PLACEMENT3D(#{originPtId},#{dirZId},#{dirXId})");

            int ctxId = WriteEntity($"IFCGEOMETRICREPRESENTATIONCONTEXT($,'Model',3,1.E-05,#{_originAxisId},$)");
            _bodySubContextId = WriteEntity($"IFCGEOMETRICREPRESENTATIONSUBCONTEXT('Body','Model',*,*,*,*,#{ctxId},$,.MODEL_VIEW.,$)");

            bool hasOffset = Math.Abs(_offset.X) > 1e-6 || Math.Abs(_offset.Y) > 1e-6 || Math.Abs(_offset.Z) > 1e-6;
            _sitePlacementId = WriteEntity($"IFCLOCALPLACEMENT($,#{_originAxisId})");

            if (hasOffset && _options.CoordinateMode == IfcCoordinateMode.SiteLocalPlacement)
            {
                int sitePtId = WriteEntity(
                    $"IFCCARTESIANPOINT(({IfcStepFormatter.NumHighPrecision(_offset.X)},{IfcStepFormatter.NumHighPrecision(_offset.Y)},{IfcStepFormatter.NumHighPrecision(_offset.Z)}))");
                int siteAxisId = WriteEntity($"IFCAXIS2PLACEMENT3D(#{sitePtId},#{dirZId},#{dirXId})");
                _sitePlacementId = WriteEntity($"IFCLOCALPLACEMENT($,#{siteAxisId})");
            }
            else if (hasOffset && _options.CoordinateMode == IfcCoordinateMode.ShiftWithMapConversion)
            {
                if (_options.SchemaVersion == IfcSchemaVersion.Ifc2x3)
                {
                    int sitePtId = WriteEntity(
                        $"IFCCARTESIANPOINT(({IfcStepFormatter.NumHighPrecision(_offset.X)},{IfcStepFormatter.NumHighPrecision(_offset.Y)},{IfcStepFormatter.NumHighPrecision(_offset.Z)}))");
                    int siteAxisId = WriteEntity($"IFCAXIS2PLACEMENT3D(#{sitePtId},#{dirZId},#{dirXId})");
                    _sitePlacementId = WriteEntity($"IFCLOCALPLACEMENT($,#{siteAxisId})");
                }
                else
                {
                    int crsId = WriteEntity($"IFCPROJECTEDCRS('VN-2000 / Local CAD','AutoCAD World Coordinates',$,$,$,$,#{lengthUnitId})");
                    WriteEntity(
                        $"IFCMAPCONVERSION(#{ctxId},#{crsId},{IfcStepFormatter.NumHighPrecision(_offset.X)},{IfcStepFormatter.NumHighPrecision(_offset.Y)},{IfcStepFormatter.NumHighPrecision(_offset.Z)},1.,0.,1.)");
                }
            }

            _buildingPlacementId = WriteEntity($"IFCLOCALPLACEMENT(#{_sitePlacementId},#{_originAxisId})");

            string projName = string.IsNullOrWhiteSpace(_options.ProjectName) ? "CAD Export Project" : _options.ProjectName;
            string siteName = string.IsNullOrWhiteSpace(_options.SiteName) ? "Site" : _options.SiteName;
            string bldName = string.IsNullOrWhiteSpace(_options.BuildingName) ? "Model" : _options.BuildingName;

            int projectId = WriteEntity($"IFCPROJECT({Q(IfcGuid.NewGuid())},#{_ownerHistoryId},{Q(projName)},$,$,$,$,(#{ctxId}),#{unitAssignId})");
            _siteId = WriteEntity($"IFCSITE({Q(IfcGuid.NewGuid())},#{_ownerHistoryId},{Q(siteName)},$,$,#{_sitePlacementId},$,$,.ELEMENT.,$,$,$,$,$)");
            _buildingId = WriteEntity($"IFCBUILDING({Q(IfcGuid.NewGuid())},#{_ownerHistoryId},{Q(bldName)},$,$,#{_buildingPlacementId},$,$,.ELEMENT.,$,$,$)");

            WriteEntity($"IFCRELAGGREGATES({Q(IfcGuid.NewGuid())},#{_ownerHistoryId},'ProjectContainer',$,#{projectId},(#{_siteId}))");
            WriteEntity($"IFCRELAGGREGATES({Q(IfcGuid.NewGuid())},#{_ownerHistoryId},'SiteContainer',$,#{_siteId},(#{_buildingId}))");
        }

        private List<(string StoreyName, List<IfcExportItem> Items)> BuildStoreyBuckets(IReadOnlyList<IfcExportItem> items)
        {
            if (_options.GroupingMode == IfcGroupingMode.StoreyPerLayer)
            {
                return items
                    .GroupBy(i => string.IsNullOrWhiteSpace(i.LayerName) ? "0" : i.LayerName, StringComparer.OrdinalIgnoreCase)
                    .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(g => (g.Key, g.ToList()))
                    .ToList();
            }

            return new List<(string, List<IfcExportItem>)>
            {
                ("Default Storey", items.ToList())
            };
        }

        private int WriteStorey(string storeyName, out int storeyPlacementId)
        {
            storeyPlacementId = WriteEntity($"IFCLOCALPLACEMENT(#{_buildingPlacementId},#{_originAxisId})");
            return WriteEntity($"IFCBUILDINGSTOREY({Q(IfcGuid.NewGuid())},#{_ownerHistoryId},{Q(storeyName)},$,$,#{storeyPlacementId},$,$,.ELEMENT.,0.)");
        }

        private void WriteLayerGroups(Dictionary<string, List<int>> layerBuckets)
        {
            foreach (var kvp in layerBuckets.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (kvp.Value.Count == 0) continue;
                int groupId = WriteEntity($"IFCGROUP({Q(IfcGuid.NewGuid())},#{_ownerHistoryId},{Q(kvp.Key)},'CAD Layer','Layer')");
                WriteEntity($"IFCRELASSIGNSTOGROUP({Q(IfcGuid.NewGuid())},#{_ownerHistoryId},{Q(kvp.Key)},$,({IdList(kvp.Value)}),$,#{groupId})");
            }
        }

        private int WriteEntity(string body)
        {
            int id = _nextId++;
            _writer.Write('#');
            _writer.Write(id);
            _writer.Write('=');
            _writer.Write(body);
            _writer.WriteLine(';');
            return id;
        }

        private static string Q(string? s) => IfcStepFormatter.Quote(s);

        private static string IdList(IEnumerable<int> ids) => string.Join(",", ids.Select(id => "#" + id));

        public void Dispose()
        {
            _writer.Dispose();
        }
    }
}
