using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using System.IO;
public class StraightEdge{
[CommandMethod("FIXEDGE")]public void Fix()=>Run(true);
[CommandMethod("READWIDTH")]public void Verify()=>Run(false);
void Run(bool edit){
using var f=new StreamWriter(Path.Combine(Path.GetDirectoryName(typeof(StraightEdge).Assembly.Location),edit?"change.txt":"width.txt"));f.AutoFlush=true;
try{
var db=Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;
using var tr=db.TransactionManager.StartTransaction();var cd=CivilDocument.GetCivilDocument(db);var c=(Corridor)tr.GetObject(cd.CorridorCollection.Cast<ObjectId>().Single(),edit?OpenMode.ForWrite:OpenMode.ForRead);
var red=(Polyline)tr.GetObject(db.GetObjectId(false,new Handle(0xadc5),0),OpenMode.ForRead);
foreach(var bl in c.Baselines.Cast<Baseline>().Where(b=>b.Name=="BL N4-2"||b.Name=="BL N5-2")){
var a=(Alignment)tr.GetObject(bl.AlignmentId,OpenMode.ForRead);var r=bl.BaselineRegions.Cast<BaselineRegion>().Single();var ts=r.GetTargets();
var limits=new List<double>();
foreach(var side in new[]{"Left","Right"}){
double sign=side=="Right"?1:-1;
double xx=0,yy=0;a.PointLocation((r.StartStation+r.EndStation)/2,sign*15,ref xx,ref yy);
double cx=0,cy=0;a.PointLocation((r.StartStation+r.EndStation)/2,0,ref cx,ref cy);
using var ray=new Line(new Point3d(cx,cy,0),new Point3d(xx,yy,0));var hits=new Point3dCollection();red.IntersectWith(ray,Intersect.OnBothOperands,hits,IntPtr.Zero,IntPtr.Zero);
if(hits.Count!=1)throw new InvalidOperationException("Boundary");
double st=0,of=0;a.StationOffset(hits[0].X,hits[0].Y,ref st,ref of);limits.Add(of);
var t=ts.Cast<SubassemblyTargetInfo>().Single(t=>t.LogicalName=="OffsetMepLe"&&t.AssemblyGroupName==side);
if(edit){
var pts=new Point2d[2];int i=0;foreach(var s in new[]{r.StartStation,r.EndStation}){
 double x=0,y=0;a.PointLocation(s,of,ref x,ref y);
 if(red.GetClosestPointTo(new Point3d(x,y,0),false).DistanceTo(new Point3d(x,y,0))>0.001)throw new InvalidOperationException("Edge endpoint");
 pts[i++]=new Point2d(x,y);}
var ms=(BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db),OpenMode.ForWrite);
var guide=new Polyline(2);guide.AddVertexAt(0,pts[0],0,0,0);guide.AddVertexAt(1,pts[1],0,0,0);ms.AppendEntity(guide);tr.AddNewlyCreatedDBObject(guide,true);
var lt=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);const string ln="C3D-Target-RanhDo";if(!lt.Has(ln)){lt.UpgradeOpen();var layer=new LayerTableRecord{Name=ln,IsOff=true,IsPlottable=false};lt.Add(layer);tr.AddNewlyCreatedDBObject(layer,true);}guide.Layer=ln;
t.TargetIds=new ObjectIdCollection(new[]{guide.ObjectId});
}
}
double worst=0;var sts=r.SortedStations();int idx=0;
foreach(AppliedAssembly aa in r.AppliedAssemblies){
var vals=new List<double>();
foreach(AppliedSubassembly sub in aa.GetAppliedSubassemblies()){
var offs=sub.Points.Cast<CalculatedPoint>().Select(pt=>{double s=0,o=0;var v=pt.XYZ;a.StationOffset(v.X,v.Y,ref s,ref o);return o;}).ToArray();vals.AddRange(offs);
}
double lo=vals.Min(),hi=vals.Max();worst=Math.Max(worst,Math.Max(Math.Abs(lo-limits[0]),Math.Abs(hi-limits[1])));
f.WriteLine($"{a.Name} st={sts[idx++]:F3} extents {lo:F6} {hi:F6} boundary {limits[0]:F6} {limits[1]:F6}");}
if(edit)r.SetTargets(ts);else if(worst>0.001)throw new InvalidOperationException("width mismatch "+worst);
}
if(edit)c.Rebuild();else if(c.IsOutOfDate)throw new InvalidOperationException("out of date");
tr.Commit();f.WriteLine("OK");
}catch(System.Exception ex){f.WriteLine(ex);}
}}
