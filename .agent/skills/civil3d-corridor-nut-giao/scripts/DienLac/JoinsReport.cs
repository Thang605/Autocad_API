using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using System.IO;
public class JoinsReport{
[CommandMethod("CHECKNEWJOINS")]public void Run(){
using var f=new StreamWriter(Path.Combine(Path.GetDirectoryName(typeof(JoinsReport).Assembly.Location),"joins.txt"));f.AutoFlush=true;
var db=Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;using var tr=db.TransactionManager.StartTransaction();var cd=CivilDocument.GetCivilDocument(db);var c=(Corridor)tr.GetObject(cd.CorridorCollection.Cast<ObjectId>().Single(),OpenMode.ForRead);
var red=(Polyline)tr.GetObject(db.GetObjectId(false,new Handle(0xadc5),0),OpenMode.ForRead);var bs=c.Baselines.Cast<Baseline>().ToArray();
foreach(var b in bs.Where(b=>b.Name.StartsWith("BL DL-R "))){
var a=(Alignment)tr.GetObject(b.AlignmentId,OpenMode.ForRead);
var refs=new[]{a.ConnectedAlignmentInfo.IncomingParentAlignmentId,a.ConnectedAlignmentInfo.OutgoingParentAlignmentId}.Select(id=>(Alignment)tr.GetObject(id,OpenMode.ForRead)).ToArray();
var br=refs.Single(o=>a.Name.EndsWith(o.Name+" A")||a.Name.EndsWith(o.Name+" B"));var h=refs.Single(o=>o!=br);var hp=(Profile)tr.GetObject(bs.First(v=>v.AlignmentId==h.ObjectId).ProfileId,OpenMode.ForRead);
double x=0,y=0,s=0,o=0;br.PointLocation(br.Name=="N2"?br.EndingStation:br.StartingStation,0,ref x,ref y);if(br.Name=="KN"){
double dx=0,dy=0;br.PointLocation(0.5,0,ref dx,ref dy);var v=new Vector2d(dx-x,dy-y).GetNormal();double basex=x,basey=y;
double Off(double st){double sx=basex+v.X*st,sy=basey+v.Y*st,hs=0,ho=0;if(st>=0)br.PointLocation(st,0,ref sx,ref sy);h.StationOffset(sx,sy,ref hs,ref ho);return ho;}
double lo=-0.25,hi=0.25;for(int j=0;j<45;j++){double m=(lo+hi)/2;if(Math.Sign(Off(lo))==Math.Sign(Off(m)))lo=m;else hi=m;}
double sv=(lo+hi)/2;if(sv>=0)br.PointLocation(sv,0,ref x,ref y);else{x+=v.X*sv;y+=v.Y*sv;}
}
h.StationOffset(x,y,ref s,ref o);double z=hp.ElevationAt(s);a.StationOffset(x,y,ref s,ref o);
var rr=b.BaselineRegions[0];var stations=rr.SortedStations();int i=Array.IndexOf(stations,stations.MinBy(v=>Math.Abs(v-s)));
var sec=rr.AppliedAssemblies.Cast<AppliedAssembly>().ElementAt(i);
var pt=sec.GetAppliedSubassemblies().Cast<AppliedSubassembly>().SelectMany(v=>v.Points.Cast<CalculatedPoint>()).Select(v=>v.XYZ).MinBy(v=>v.DistanceTo(new Point3d(x,y,z)));
f.WriteLine($"{a.Name}: DeltaStation {Math.Abs(stations[i]-s):F8} nodeXYZ {pt.DistanceTo(new Point3d(x,y,z)):F6}");
}
foreach(var b in bs.Where(b=>b.Name.StartsWith("DL-BL "))){
var a=(Alignment)tr.GetObject(b.AlignmentId,OpenMode.ForRead);var pts=new Point3dCollection();a.IntersectWith(red,Intersect.OnBothOperands,pts,IntPtr.Zero,IntPtr.Zero);
foreach(Point3d pt in pts){double s=0,o=0;a.StationOffset(pt.X,pt.Y,ref s,ref o);f.WriteLine($"Red {a.Name} station={s:F5}");}
}
f.WriteLine("END");}}
