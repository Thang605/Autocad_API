using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using System.IO;
public class Portable{
[CommandMethod("MOVEREFS")]public void Edit()=>Run(true);
[CommandMethod("CHECKPORTABLE")]public void Check()=>Run(false);
void Run(bool edit){
using var log=new StreamWriter(Path.Combine(Path.GetDirectoryName(typeof(Portable).Assembly.Location),edit?"changes.txt":"portable.txt"));log.AutoFlush=true;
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
if(edit){
var aux=main.BaselineRegions.Cast<BaselineRegion>().Single(r=>r.Name=="Chuyen tiep N5-2 P");
var k=bs.Single(b=>b.Name=="BL KN N5-2 DN2 A");var reg=k.BaselineRegions[0];
var profile=(Profile)tr.GetObject(k.ProfileId,OpenMode.ForWrite);double newEnd=reg.EndStation+target-aux.StartStation;
var z=profile.ElevationAt(reg.EndStation);
profile.PVIs.AddPVI(newEnd,z);reg.EndStation=newEnd;
main.BaselineRegions.Remove(aux);
c.Rebuild();
}else{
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
