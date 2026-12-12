using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using System.IO;
public class JunctionVerge{
[CommandMethod("JUNCTIONVERGE")]public void Edit(){
using var f=new StreamWriter(Path.Combine(Path.GetDirectoryName(typeof(JunctionVerge).Assembly.Location),"verge.txt"));f.AutoFlush=true;
try{
var db=Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;using var tr=db.TransactionManager.StartTransaction();var cd=CivilDocument.GetCivilDocument(db);var c=(Corridor)tr.GetObject(cd.CorridorCollection.Cast<ObjectId>().Single(),OpenMode.ForWrite);
var ms=(BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db),OpenMode.ForWrite);
var borders=ms.Cast<ObjectId>().Select(id=>tr.GetObject(id,OpenMode.ForRead)).OfType<Polyline>().Where(pl=>pl.Layer=="0"||pl.Layer.Contains("LeDuong")).ToArray();
var red=(Polyline)tr.GetObject(db.GetObjectId(false,new Handle(0xadc5),0),OpenMode.ForRead);
foreach(var bl in c.Baselines.Cast<Baseline>().Where(b=>b.Name.StartsWith("BL DL-R "))){
var a=(Alignment)tr.GetObject(bl.AlignmentId,OpenMode.ForRead);var r=bl.BaselineRegions[0];
double expectedWidth(ObjectId id){var name=((Alignment)tr.GetObject(id,OpenMode.ForRead)).Name;return name switch{"TỈNH LỘ 2"=>6,"D6"=>4,"KN"=>5,_=>3};}
var info=a.ConnectedAlignmentInfo;double left=expectedWidth(info.IncomingParentAlignmentId),right=expectedWidth(info.OutgoingParentAlignmentId);
var path=new Polyline();int k=(int)Math.Ceiling((r.EndStation-r.StartStation)/0.4),hits=0;
for(int i=0;i<=k;i++){
double u=(double)i/k,s=r.StartStation+(r.EndStation-r.StartStation)*u,x=0,y=0,x1=0,y1=0;a.PointLocation(s,0,ref x,ref y);a.PointLocation(s,18,ref x1,ref y1);
var p=new Point3d(x,y,0);using var ray=new Line(p,new Point3d(x1,y1,0));
double expected=left*(1-u)+right*u;var found=new List<double>();
foreach(var b in borders){var ext=b.GeometricExtents;if(x<ext.MinPoint.X-18||x>ext.MaxPoint.X+18||y<ext.MinPoint.Y-18||y>ext.MaxPoint.Y+18)continue;
var pts=new Point3dCollection();b.IntersectWith(ray,Intersect.OnBothOperands,pts,IntPtr.Zero,IntPtr.Zero);foreach(Point3d q in pts){double d=q.DistanceTo(p);if(d>.35&&d<14)found.Add(d);}}
double width=found.Count>0?found.MinBy(d=>Math.Abs(d-expected)):expected;if(found.Count>0)hits++;
var rim=new Point3dCollection();red.IntersectWith(ray,Intersect.OnBothOperands,rim,IntPtr.Zero,IntPtr.Zero);foreach(Point3d q in rim){var d=q.DistanceTo(p);if(d>.35)width=Math.Min(width,d);}
a.PointLocation(s,width,ref x1,ref y1);path.AddVertexAt(i,new Point2d(x1,y1),0,0,0);
}
ms.AppendEntity(path);tr.AddNewlyCreatedDBObject(path,true);path.Layer="DL-Target-D6-TL2";
var ts=r.GetTargets();var tar=ts.Cast<SubassemblyTargetInfo>().Single(t=>t.LogicalName=="OffsetMepLe");tar.TargetIds=new ObjectIdCollection(new[]{path.ObjectId});r.SetTargets(ts);
f.WriteLine($"{a.Name}: sampled {hits}/{k+1} from plan");}
c.Rebuild();tr.Commit();f.WriteLine("OK");
}catch(System.Exception e){f.WriteLine(e);}
}}
