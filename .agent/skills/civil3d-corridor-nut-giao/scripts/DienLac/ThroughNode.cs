using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using System.IO;
public class ThroughNode{
[CommandMethod("ADDNODESECTION")]public void Add()=>Run(true);
[CommandMethod("CHECKNODESECTION")]public void Check()=>Run(false);
void Run(bool edit){
using var f=new StreamWriter(Path.Combine(Path.GetDirectoryName(typeof(ThroughNode).Assembly.Location),edit?"added.txt":"nodes.txt"));f.AutoFlush=true;
try{
var db=Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;
using var tr=db.TransactionManager.StartTransaction();var cd=CivilDocument.GetCivilDocument(db);
var c=(Corridor)tr.GetObject(cd.CorridorCollection.Cast<ObjectId>().Single(),edit?OpenMode.ForWrite:OpenMode.ForRead);
var bs=c.Baselines.Cast<Baseline>().ToArray();var dn=(Alignment)tr.GetObject(bs.Single(b=>b.Name=="BL-DN2-DN2").AlignmentId,OpenMode.ForRead);
var turns=bs.Where(b=>b.Name.StartsWith("BL KN N")).ToArray();if(turns.Length!=4)throw new InvalidOperationException("count");
foreach(var b in turns){
var br=bs.Single(k=>k.Name=="BL "+b.Name.Split(' ')[2]);var axis=(Alignment)tr.GetObject(br.AlignmentId,OpenMode.ForRead);
double x=0,y=0,ds=0,od=0;axis.PointLocation(axis.StartingStation,0,ref x,ref y);dn.StationOffset(x,y,ref ds,ref od);
if(Math.Abs(od)>0.001)throw new InvalidOperationException("axis intersection mismatch");
var a=(Alignment)tr.GetObject(b.AlignmentId,OpenMode.ForRead);double s=0,o=0;a.StationOffset(x,y,ref s,ref o);
var r=b.BaselineRegions[0];if(s<=r.StartStation||s>=r.EndStation)throw new InvalidOperationException("outside");
if(edit){if(!r.SortedStations().Any(v=>Math.Abs(v-s)<0.00001))r.AddStation(s,"Mat cat qua giao tim "+axis.Name+" - DN2");}
else{
var near=r.AppliedAssemblies.Cast<AppliedAssembly>().SelectMany(aa=>aa.GetAppliedSubassemblies().Cast<AppliedSubassembly>()).SelectMany(sa=>sa.Points.Cast<CalculatedPoint>()).Select(pt=>pt.XYZ).OrderBy(pt=>Math.Pow(pt.X-x,2)+Math.Pow(pt.Y-y,2)).First();
var err=Math.Sqrt(Math.Pow(near.X-x,2)+Math.Pow(near.Y-y,2));
if(!r.SortedStations().Any(v=>Math.Abs(v-s)<0.00001)||err>0.001)throw new InvalidOperationException("missing section "+err);
f.WriteLine($"{a.Name} station={s:F6} DN2={ds:F6} XY error={err:F8}");
}}
if(edit)c.Rebuild();else if(c.IsOutOfDate)throw new InvalidOperationException("requires rebuild");
tr.Commit();f.WriteLine("OK");
}catch(System.Exception e){f.WriteLine(e);}
}}
