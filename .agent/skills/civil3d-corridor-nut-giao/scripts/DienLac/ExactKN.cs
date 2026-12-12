using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using System.IO;
public class ExactKN{
[CommandMethod("EXACTKN")]public void Run(){
using var f=new StreamWriter(Path.Combine(Path.GetDirectoryName(typeof(ExactKN).Assembly.Location),"exact.txt"));f.AutoFlush=true;
try{
var db=Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;using var tr=db.TransactionManager.StartTransaction();var cd=CivilDocument.GetCivilDocument(db);var c=(Corridor)tr.GetObject(cd.CorridorCollection.Cast<ObjectId>().Single(),OpenMode.ForWrite);var bs=c.Baselines.Cast<Baseline>().ToArray();
var h=(Alignment)tr.GetObject(bs.Single(b=>b.Name=="DL-BL TỈNH LỘ 2").AlignmentId,OpenMode.ForRead);var b=bs.Single(b=>b.Name=="BL - KN - (15)");var br=(Alignment)tr.GetObject(b.AlignmentId,OpenMode.ForRead);
Point2d XY(Alignment a,double s){double x=0,y=0;a.PointLocation(s,0,ref x,ref y);return new(x,y);}
(double s,double o) SO(Alignment a,Point2d p){double st=0,off=0;a.StationOffset(p.X,p.Y,ref st,ref off);return(st,off);}
var start=XY(br,0);var next=XY(br,0.5);var dir=(next-start).GetNormal();
Point2d BranchAt(double s)=>s<0?start+dir*s:XY(br,s);
double lo=-0.25,hi=0.25;for(int i=0;i<45;i++){double mid=(lo+hi)/2;if(Math.Sign(SO(h,BranchAt(lo)).o)==Math.Sign(SO(h,BranchAt(mid)).o))lo=mid;else hi=mid;}
var q=BranchAt((lo+hi)/2);var hs=SO(h,q);if(Math.Abs(hs.o)>.0001)throw new InvalidOperationException("No intersection");var hp=(Profile)tr.GetObject(bs.Single(b=>b.AlignmentId==h.ObjectId).ProfileId,OpenMode.ForRead);
double z=hp.ElevationAt(hs.s);f.WriteLine($"TRUE XY {q.X:R} {q.Y:R} z={z} KN station={(lo+hi)/2} TL={hs.s}");
foreach(var bl in bs.Where(v=>v.Name.StartsWith("BL DL-R TỈNH LỘ 2 KN "))){
var a=(Alignment)tr.GetObject(bl.AlignmentId,OpenMode.ForRead);var r=bl.BaselineRegions[0];var ts=r.GetTargets();var elev=ts.Cast<SubassemblyTargetInfo>().Single(t=>t.LogicalName=="CaoDoMepDuong");
var rail=(Polyline3d)tr.GetObject(elev.TargetIds[0],OpenMode.ForRead);
var vs=rail.Cast<ObjectId>().Select(id=>(PolylineVertex3d)tr.GetObject(id,OpenMode.ForRead)).ToArray();var v=vs.MinBy(v=>v.Position.DistanceTo(new Point3d(q.X,q.Y,z)));f.WriteLine($"vertex delta {v.Position.DistanceTo(new Point3d(q.X,q.Y,z))}");v.UpgradeOpen();v.Position=new Point3d(q.X,q.Y,z);
var s=SO(a,q).s;var near=r.SortedStations().MinBy(v=>Math.Abs(v-s));f.WriteLine($"station delta {s-near}");
if(Math.Abs(s-near)>1e-6)r.AddStation(s,"Giao tim chinh xac");
}
c.Rebuild();tr.Commit();f.WriteLine("OK");
}catch(System.Exception e){f.WriteLine(e);}
}}
