using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using System.IO;
public class NodePlan{
[CommandMethod("NODEPLAN")]public void Run(){
var db=Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;using var tr=db.TransactionManager.StartTransaction();var cd=CivilDocument.GetCivilDocument(db);
using var f=new StreamWriter(Path.Combine(Path.GetDirectoryName(typeof(NodePlan).Assembly.Location),"nodes.txt"));f.AutoFlush=true;
var aa=cd.GetAlignmentIds().Cast<ObjectId>().Select(id=>(Alignment)tr.GetObject(id,OpenMode.ForRead)).ToDictionary(a=>a.Name);
foreach(var (host,branch,cs,bs) in new[]{("TỈNH LỘ 2","D6",759.645,0.0),("TỈNH LỘ 2","DN1",690.577,0.0),("TỈNH LỘ 2","KN",302.507,0.0),("D6","N2",135.592,512.447)}){
var a=aa[host];var b=aa[branch];double qx=0,qy=0;b.PointLocation(bs,0,ref qx,ref qy);var q=new Point2d(qx,qy);
f.WriteLine($"NODE {host} {branch} XY {qx} {qy}");
foreach(var (k,s) in new[]{(a,cs),(b,bs)}){var p=(Profile)tr.GetObject(k.GetProfileIds()[0],OpenMode.ForRead);double at=Math.Clamp(s,p.StartingStation,p.EndingStation);f.WriteLine($"{k.Name} Z={p.ElevationAt(at)} at {at} grade end diff {p.ElevationAt(at)-p.ElevationAt(Math.Max(p.StartingStation,at-1))}");}
foreach(ObjectId bid in (BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead)){
var block=(BlockTableRecord)tr.GetObject(bid,OpenMode.ForRead);if(!block.IsFromExternalReference && block.Name!="*Model_Space")continue;
foreach(ObjectId eid in block){var e=tr.GetObject(eid,OpenMode.ForRead) as Polyline;if(e==null||!e.Layer.Contains("BO VIA"))continue;
for(int i=0;i<e.NumberOfVertices-(e.Closed?0:1);i++){if(e.GetSegmentType(i)!=SegmentType.Arc)continue;var arc=e.GetArcSegment2dAt(i);if(arc.StartPoint.GetDistanceTo(q)>47||arc.EndPoint.GetDistanceTo(q)>47)continue;
string loc(Point2d pt){double s=0,o=0;var parts=new List<string>();foreach(var al in new[]{a,b}){try{al.StationOffset(pt.X,pt.Y,ref s,ref o);parts.Add($"{al.Name}({s:F4},{o:F4})");}catch{parts.Add("beyond");}}return string.Join("/",parts);}
f.WriteLine($"ARC {e.Handle} R{arc.Radius:F3} {loc(arc.StartPoint)} -> {loc(arc.EndPoint)}");
}}}
}}}
