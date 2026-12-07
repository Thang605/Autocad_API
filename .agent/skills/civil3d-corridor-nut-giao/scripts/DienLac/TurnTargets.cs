using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using System.IO;
public class TurnTargets {
[CommandMethod("SETTURNS")]public void Edit()=>Run(true);
[CommandMethod("VERIFYTURNS")]public void Verify()=>Run(false);
void Run(bool edit){
using var f=new StreamWriter(Path.Combine(Path.GetDirectoryName(typeof(TurnTargets).Assembly.Location),edit?"set.txt":"checked.txt"));f.AutoFlush=true;
try{
var db=Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;
using var tr=db.TransactionManager.StartTransaction();var cd=CivilDocument.GetCivilDocument(db);
var c=(Corridor)tr.GetObject(cd.CorridorCollection.Cast<ObjectId>().Single(),edit?OpenMode.ForWrite:OpenMode.ForRead);
var bls=c.Baselines.Cast<Baseline>().ToArray();
var dn=bls.Single(b=>b.Name=="BL-DN2-DN2");var asms=cd.AssemblyCollection.Cast<ObjectId>().Select(id=>(Autodesk.Civil.DatabaseServices.Assembly)tr.GetObject(id,OpenMode.ForRead)).ToDictionary(a=>a.Name);
var curb=bls.Where(b=>b.Name.StartsWith("BL KN N")).ToArray();if(curb.Length!=4)throw new InvalidOperationException("count");
var pId=db.GetObjectId(false,new Handle(0xadc5),0);
foreach(var bl in curb){
var a=(Alignment)tr.GetObject(bl.AlignmentId,OpenMode.ForRead);var arc=a.Entities.Cast<AlignmentEntity>().OfType<AlignmentArc>().Single();
var branch=bls.Single(b=>b.Name=="BL "+a.Name.Split(' ')[1]);var r=bl.BaselineRegions[0];
if(!arc.Clockwise || !a.IsConnectedAlignment || Math.Abs(r.StartStation-arc.StartStation)>0.001 || Math.Abs(r.EndStation-arc.EndStation)>0.001)throw new InvalidOperationException("arc");
var targets=r.GetTargets();
foreach(SubassemblyTargetInfo t in targets){
ObjectId[] ids=t.LogicalName switch{"MepDuong"=>new[]{dn.AlignmentId,branch.AlignmentId},"CaoDoMepDuong"=>new[]{dn.ProfileId,branch.ProfileId},"OffsetMepLe"=>new[]{pId},_=>Array.Empty<ObjectId>()};
if(edit && ids.Length>0){t.TargetIds=new ObjectIdCollection(ids);}
if(!edit && ids.Except(t.TargetIds.Cast<ObjectId>()).Any())throw new InvalidOperationException("Missing target "+t.LogicalName);
}
if(edit){r.SetTargets(targets);for(double s=r.StartStation+1;s<r.EndStation-0.05;s+=1)r.AddStation(s,"Cung re");}
else{
foreach(AppliedAssembly aa in r.AppliedAssemblies){if(aa.GetAppliedSubassemblies().Cast<AppliedSubassembly>().Any(sub=>sub.Points.Count==0))throw new InvalidOperationException("empty shape");}
f.WriteLine($"{a.Name} R={arc.Radius} stations={r.AppliedAssemblies.Count} targets={targets.Count}");}
}
var n5=bls.Single(b=>b.Name=="BL N5-2");
var halves=new[]{(n5,"Chuyen tiep N5-2 P",11.740962305846953,13.500000000031799),(dn,"Chuyen tiep DN2 P truoc N5-2",dn.BaselineRegions.Cast<BaselineRegion>().Single(r=>Math.Abs(r.EndStation-196.82)<0.02).EndStation,198.58087457716465),(dn,"Chuyen tiep DN2 P sau N5-2",223.8218368831326,dn.BaselineRegions.Cast<BaselineRegion>().Single(r=>Math.Abs(r.StartStation-225.84)<0.02).StartStation)};
foreach(var (bl,n,lo,hi) in halves){
var r=edit?bl.BaselineRegions.Add(n,asms["MC13 P"].ObjectId,lo,hi):bl.BaselineRegions.Cast<BaselineRegion>().Single(r=>r.Name==n);
if(!edit)f.WriteLine($"{n} {r.StartStation} {r.EndStation} sections={r.AppliedAssemblies.Count}");
}
if(edit)c.Rebuild();else if(c.IsOutOfDate)throw new InvalidOperationException("out of date");
tr.Commit();f.WriteLine("OK");
}catch(System.Exception e){f.WriteLine(e);}
}}
