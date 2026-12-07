using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using System.IO;
public class GripFix{
[CommandMethod("GRIPFIX")]public void Edit()=>Run(true);
[CommandMethod("GRIPCHECK")]public void Check()=>Run(false);
void Run(bool edit){
using var log=new StreamWriter(Path.Combine(Path.GetDirectoryName(typeof(GripFix).Assembly.Location),edit?"changes.txt":"portable.txt"));log.AutoFlush=true;
try{
var db=Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;
using var tr=db.TransactionManager.StartTransaction();
var cd=CivilDocument.GetCivilDocument(db);
var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);
var files=new[]{"ACAD-1.BD-DIEN LAC-v2-TIM-BO VIA.dwg","ACAD-2B.BD-PHAN LO-DIEN LAC.dwg"};
int count=0;
foreach(ObjectId id in bt){
var b=(BlockTableRecord)tr.GetObject(id,OpenMode.ForRead);
if(!b.IsFromExternalReference)continue;
var fname=Path.GetFileName(b.PathName);if(!files.Contains(fname,StringComparer.OrdinalIgnoreCase))continue;
count++;
if(edit){b.UpgradeOpen();b.PathName=@".\"+fname;}
log.WriteLine($"{b.Name} {b.PathName} {b.XrefStatus}");
if(!edit&&(Path.IsPathRooted(b.PathName)||Path.GetDirectoryName(b.PathName) is not ("." or "" )||b.XrefStatus!=XrefStatus.Resolved))throw new InvalidOperationException("ref");
}
if(count!=2)throw new InvalidOperationException("count refs");
var c=(Corridor)tr.GetObject(cd.CorridorCollection.Cast<ObjectId>().Single(),edit?OpenMode.ForWrite:OpenMode.ForRead);
var bs=c.Baselines.Cast<Baseline>().ToArray();
var main=bs.Single(b=>b.Name=="BL N5-2");
var a=(Alignment)tr.GetObject(main.AlignmentId,OpenMode.ForRead);
var target=main.BaselineRegions.Cast<BaselineRegion>().Single(r=>r.Name=="RG N5-2 MC13").StartStation;
var d=bs.Single(b=>b.Name=="BL-DN2-DN2");var dn=(Alignment)tr.GetObject(d.AlignmentId,OpenMode.ForRead);
var dp=(Profile)tr.GetObject(d.ProfileId,OpenMode.ForRead);
foreach(bool north in new[]{true,false}){
var k=bs.Single(b=>b.Name=="BL KN N5-2 DN2 "+(north?"A":"B"));
var kn=(Alignment)tr.GetObject(k.AlignmentId,OpenMode.ForRead);
var reg=k.BaselineRegions[0];var p=(Profile)tr.GetObject(k.ProfileId,edit?OpenMode.ForWrite:OpenMode.ForRead);
var through=d.BaselineRegions.Cast<BaselineRegion>().Single(r=>north?Math.Abs(r.EndStation-196.82184)<0.001:Math.Abs(r.StartStation-225.84441)<0.001);
double goal=north?through.EndStation:through.StartStation;
double x=0,y=0;dn.PointLocation(goal,3.5,ref x,ref y);
double s=0,o=0;kn.StationOffset(x,y,ref s,ref o);
if(Math.Abs(o)>0.002)throw new InvalidOperationException("Target not on connection: "+o);
if(edit){
var half=d.BaselineRegions.Cast<BaselineRegion>().Single(r=>r.Name==(north?"Chuyen tiep DN2 P truoc N5-2":"Chuyen tiep DN2 P sau N5-2"));
p.PVIs.AddPVI(s,dp.ElevationAt(goal)-0.077);
if(north)reg.StartStation=s;else reg.EndStation=s;
d.BaselineRegions.Remove(half);
}else{
double xx=0,yy=0;double actual=north?reg.StartStation:reg.EndStation;kn.PointLocation(actual,0,ref xx,ref yy);
double delta=Math.Sqrt(Math.Pow(xx-x,2)+Math.Pow(yy-y,2));double dz=p.ElevationAt(actual)-(dp.ElevationAt(goal)-0.077);
var ap=north?reg.AppliedAssemblies.Cast<AppliedAssembly>().First():reg.AppliedAssemblies.Cast<AppliedAssembly>().Last();
var other=north?through.AppliedAssemblies.Cast<AppliedAssembly>().Last():through.AppliedAssemblies.Cast<AppliedAssembly>().First();
var pts=ap.GetAppliedSubassemblies().Cast<AppliedSubassembly>().SelectMany(v=>v.Points.Cast<CalculatedPoint>()).Select(v=>v.XYZ).ToArray();
var pts2=other.GetAppliedSubassemblies().Cast<AppliedSubassembly>().SelectMany(v=>v.Points.Cast<CalculatedPoint>()).Select(v=>v.XYZ).ToArray();
var curb=new Point3d(x,y,p.ElevationAt(actual));log.WriteLine($"Built curb {kn.Name}: {pts.Min(v=>v.DistanceTo(curb))} / {pts2.Min(v=>v.DistanceTo(curb))}, coincident points {pts.Count(pt=>pts2.Min(v=>v.DistanceTo(pt))<0.002)}/{pts.Length}");
log.WriteLine($"{kn.Name} DN2={goal:F6} xy error={delta:F8} z error={dz:F8}");
if(delta>0.001||Math.Abs(dz)>0.001||!reg.SortedStations().Any(v=>Math.Abs(v-actual)<0.001))throw new InvalidOperationException("Endpoint mismatch");
}
}
if(edit)c.Rebuild();else{
foreach(var bl in bs.Where(b=>b.Name.StartsWith("BL KN N"))){
var ca=(Alignment)tr.GetObject(bl.AlignmentId,OpenMode.ForRead);
var branch=bs.Single(b=>b.Name=="BL "+ca.Name.Split(' ')[1]);
var ba=(Alignment)tr.GetObject(branch.AlignmentId,OpenMode.ForRead);
var r=bl.BaselineRegions[0];bool incoming=ca.ConnectedAlignmentInfo.IncomingParentAlignmentId==ba.ObjectId;
double x=0,y=0,s=0,o=0;ca.PointLocation(incoming?r.StartStation:r.EndStation,0,ref x,ref y);ba.StationOffset(x,y,ref s,ref o);
var start=branch.BaselineRegions.Cast<BaselineRegion>().Single().StartStation;
log.WriteLine($"{ca.Name} join {s:F6} straight {start:F6} offset {o:F6}");
if(Math.Abs(s-start)>0.001||!r.AppliedAssemblies.Cast<AppliedAssembly>().All(aa=>aa.GetAppliedSubassemblies().Cast<AppliedSubassembly>().All(sa=>sa.Points.Count>0)))throw new InvalidOperationException("join");
}
if(c.IsOutOfDate)throw new InvalidOperationException("out of date");
}
tr.Commit();log.WriteLine("OK");
}catch(System.Exception e){log.WriteLine(e);}
}}
