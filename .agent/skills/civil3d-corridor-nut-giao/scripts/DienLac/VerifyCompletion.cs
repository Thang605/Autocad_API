using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using System.IO;
public class VerifyCompletion {
[CommandMethod("ROADREPORT")]public void Report(){
using var f=new StreamWriter(Path.Combine(Path.GetDirectoryName(typeof(VerifyCompletion).Assembly.Location),"report.txt"));f.AutoFlush=true;
try{
var db=Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;using var tr=db.TransactionManager.StartTransaction();var cd=CivilDocument.GetCivilDocument(db);
var c=(Corridor)tr.GetObject(cd.CorridorCollection.Cast<ObjectId>().Single(),OpenMode.ForRead);
int turns=0,straight=0;var top=cd.GetSurfaceIds().Cast<ObjectId>().Select(id=>(Autodesk.Civil.DatabaseServices.Surface)tr.GetObject(id,OpenMode.ForRead)).Single(s=>s.Name=="MoHinh-L_top");
foreach(var b in c.Baselines.Cast<Baseline>().Where(b=>b.Name.StartsWith("BL DL-R ")||b.Name.StartsWith("DL-BL "))){
var a=(Alignment)tr.GetObject(b.AlignmentId,OpenMode.ForRead);var p=(Profile)tr.GetObject(b.ProfileId,OpenMode.ForRead);
foreach(BaselineRegion r in b.BaselineRegions){var rs=r.AppliedAssemblies.Cast<AppliedAssembly>().ToArray();var sta=r.SortedStations();int empty=0;double worst=0;int missing=0;
foreach(var sec in rs)foreach(var sa in sec.GetAppliedSubassemblies().Cast<AppliedSubassembly>())if(sa.Points.Count==0)empty++;
if(a.IsConnectedAlignment)turns++;else straight++;
foreach(double s in sta){double x=0,y=0;a.PointLocation(s,0,ref x,ref y);try{double z=top.FindElevationAtXY(x,y);worst=Math.Max(worst,Math.Abs(z-p.ElevationAt(s)));}catch{missing++;}}
f.WriteLine($"{a.Name} {r.StartStation:F4}..{r.EndStation:F4} Sections={rs.Length} Empty={empty} MissingTop={missing} AxisDiff={worst:F5}");if(rs.Length<2||empty!=0)throw new InvalidOperationException("Geometry failed");
}}
f.WriteLine($"turns={turns} straights={straight} stale={c.IsOutOfDate}");if(turns!=8||straight!=10||c.IsOutOfDate)throw new InvalidOperationException("Totals");
f.WriteLine("OK");
}catch(System.Exception e){f.WriteLine(e);}
}}
