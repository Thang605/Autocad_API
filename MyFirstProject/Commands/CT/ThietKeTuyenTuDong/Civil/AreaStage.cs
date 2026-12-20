using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using MyFirstProject.Shared.Civil;
using C = Autodesk.Civil.DatabaseServices;

namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;
internal static class AreaStage
{
    internal static SectionArea[] Read(Database db, RouteSpec r)
    {
        using var tr=db.TransactionManager.StartTransaction();
        T Get<T>(ObjectId id) where T:DBObject => !id.IsNull && tr.GetObject(id,OpenMode.ForRead) is T obj ? obj :
            throw new InvalidOperationException("Không có đối tượng: "+typeof(T).Name);
        var axis=Get<C.Alignment>(SurfaceHelpers.FindAlignmentByName(db,tr,r.Axis.Alignment));
        var eg=Get<C.TinSurface>(SurfaceHelpers.FindSurfaceByName(db,tr,r.Axis.Surface));
        var road=CivilDocument.GetCivilDocument(db).CorridorCollection.Cast<ObjectId>().Select(Get<C.Corridor>).Single(t=>t.Name==r.Model.Corridor);
        var group=axis.GetSampleLineGroupIds().Cast<ObjectId>().Select(Get<C.SampleLineGroup>).Single(g=>g.Name==r.Model.SampleGroup);
        if(road.IsOutOfDate || eg.IsOutOfDate || road.Baselines.Count!=1 || road.Baselines[0].AlignmentId!=axis.ObjectId)
            throw new InvalidOperationException("Mô hình chưa cập nhật hoặc sai tim.");
        var datum=road.CorridorSurfaces[r.Model.DatumSurface].SurfaceId;
        var layers=r.Quantities.Layers.ToDictionary(l=>l.Shape,StringComparer.OrdinalIgnoreCase);
        if(!new HashSet<string>(r.Model.ShapeCodes,StringComparer.OrdinalIgnoreCase).SetEquals(layers.Keys))
            throw new InvalidOperationException("Danh sách Shape không khớp các lớp vật liệu cần tính.");
        var result=new List<SectionArea>();
        foreach(var sl in group.GetSampleLineIds().Cast<ObjectId>().Select(Get<C.SampleLine>).OrderBy(l=>l.Station))
        {
            double s=sl.Station;
            try
            {
                var sections=sl.GetSectionIds().Cast<ObjectId>().Select(Get<C.Section>).ToArray();
                (double X,double Z)[] Points(ObjectId source, C.SectionSourceType type)
                {
                    var section=sections.Single(x=>x.SourceType==type && (x.SourceId==source || type==C.SectionSourceType.CorridorSurface && x.CorridorSurfaceId==source));
                    if(Math.Abs(section.Station-s)>1e-6 || section.UpdateMode!=C.SectionUpdateType.Dynamic)
                        throw new InvalidOperationException("Sai lý trình hoặc nguồn tĩnh.");
                    return section.SectionPoints.Cast<C.SectionPoint>().Select(p=>(p.Location.X,p.Location.Y)).ToArray();
                }
                var (cut,fill)=Quantities.Compare(Points(eg.ObjectId,C.SectionSourceType.TinSurface),Points(datum,C.SectionSourceType.CorridorSurface));
                result.Add(new(s,"DAO",cut)); result.Add(new(s,"DAP",fill));
                var applied=road.Baselines[0].GetAppliedAssemblyAtStation(s);
                var sums=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
                foreach(C.CalculatedShape shape in applied.Shapes)
                {
                    string? key=shape.CorridorCodes.Cast<string>().Where(layers.ContainsKey).Distinct(StringComparer.OrdinalIgnoreCase).SingleOrDefault();
                    if(key==null) continue;
                    double area=shape.Area;
                    if(!(area>0 && double.IsFinite(area))) throw new InvalidOperationException("Diện tích Shape sai: "+key);
                    sums[key]=sums.GetValueOrDefault(key)+area;
                }
                foreach(var (key,layer) in layers)
                    result.Add(new(s,layer.Code,sums.TryGetValue(key,out double a)?a:throw new InvalidOperationException("Thiếu Shape "+key)));
            }
            catch(Exception e) {throw new InvalidOperationException($"Cọc {s} m: {e.Message}",e);}
        }
        tr.Commit();
        return result.ToArray();
    }
}
