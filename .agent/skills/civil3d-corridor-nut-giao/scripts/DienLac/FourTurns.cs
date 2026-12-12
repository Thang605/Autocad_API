using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using System.IO;
public class FourTurns {
[CommandMethod("FOURTURNS")]public void Make(){
using var log=new StreamWriter(Path.Combine(Path.GetDirectoryName(typeof(FourTurns).Assembly.Location),"turns.txt"));log.AutoFlush=true;
try{
var db=Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;
using var tr=db.TransactionManager.StartTransaction();
var cd=CivilDocument.GetCivilDocument(db);
var c=(Corridor)tr.GetObject(cd.CorridorCollection.Cast<ObjectId>().Single(),OpenMode.ForWrite);
var table=cd.GetAlignmentIds().Cast<ObjectId>().Select(id=>(Alignment)tr.GetObject(id,OpenMode.ForRead)).ToDictionary(a=>a.Name);
var dn=table["DN2"];var model=table["Connected Alignment - (8)"];
var sample=c.Baselines.Cast<Baseline>().Single(b=>b.AlignmentId==model.ObjectId);
var sp=(Profile)tr.GetObject(sample.ProfileId,OpenMode.ForRead);
var roadProfile=(Profile)tr.GetObject(c.Baselines.Cast<Baseline>().First(b=>b.AlignmentId==dn.ObjectId).ProfileId,OpenMode.ForRead);
foreach(var name in new[]{"N4-2","N5-2"}){
var branch=table[name];var straight=c.Baselines.Cast<Baseline>().Single(b=>b.AlignmentId==branch.ObjectId).BaselineRegions[0];
double ix=0,iy=0;branch.PointLocation(0,0,ref ix,ref iy);double center=0,bo=0;dn.StationOffset(ix,iy,ref center,ref bo);
var cuts=new List<double>();
foreach(int sign in new[]{-1,1}){
var nm="KN "+name+" DN2 "+(sign<0?"A":"B");
bool fromDn=sign<0;
var pin=fromDn?dn:branch;var pout=fromDn?branch:dn;
var p=new ConnectedAlignmentParams{IncomingParentAlignmentId=pin.ObjectId,OutgoingParentAlignmentId=pout.ObjectId,IncomingParentAlignmentStation=fromDn?center+sign*20:20,OutgoingParentAlignmentStation=fromDn?20:center+sign*20,OffsetIn=3.5,OffsetOut=3.5,ConnectionOverlapLengthIn=20,ConnectionOverlapLengthOut=20,CurveGroupType=CurbReturnCurveGroupType.Arc,CurveRadius=10};
log.WriteLine($"create {nm} {pin.Name} {p.IncomingParentAlignmentStation} {pout.Name} {p.OutgoingParentAlignmentStation}");
ObjectId id=ObjectId.Null; double u=0,v=0,ds=0,dof=0,s1=0,s2=0;
foreach(double offIn in new[]{3.5,-3.5})foreach(double offOut in new[]{3.5,-3.5})foreach(double select in new[]{18.0,7.0,1.0}) {
if(!id.IsNull)continue;
using var trial=db.TransactionManager.StartTransaction();
try{
p.OffsetIn=offIn;p.OffsetOut=offOut;
p.IncomingParentAlignmentStation=fromDn?center+sign*select:select;
p.OutgoingParentAlignmentStation=fromDn?select:center+sign*select;
var aid=Alignment.CreateConnectedAlignment(nm,ObjectId.Null,model.LayerId,model.StyleId,cd.Styles.LabelSetStyles.AlignmentLabelSetStyles[0],p);
var a=(Alignment)trial.GetObject(aid,OpenMode.ForRead);
var arc=a.Entities.Cast<AlignmentEntity>().OfType<AlignmentArc>().Single();
s1=arc.StartStation;s2=arc.EndStation;
branch.StationOffset(fromDn?arc.EndPoint.X:arc.StartPoint.X,fromDn?arc.EndPoint.Y:arc.StartPoint.Y,ref u,ref v);
dn.StationOffset(fromDn?arc.StartPoint.X:arc.EndPoint.X,fromDn?arc.StartPoint.Y:arc.EndPoint.Y,ref ds,ref dof);
log.WriteLine($"candidate {u} {v} dn {ds} {dof} cw {arc.Clockwise}");
if(u<4||u>30||Math.Abs(Math.Abs(v)-3.5)>0.02||sign*(ds-center)<1||Math.Abs(Math.Abs(dof)-3.5)>0.02||!arc.Clockwise || dof<0)continue;
trial.Commit();id=aid;
}catch(System.Exception ex){log.WriteLine($"try {offIn} {offOut} {select}: {ex.Message}");}
}
if(id.IsNull)throw new InvalidOperationException("No matching connected arc");
cuts.Add(u);
var zBranch=(name=="N4-2"?6.76:7.02)-0.077;
var zDn=roadProfile.ElevationAt(ds)-0.077;
var pid=Profile.CreateByLayout("TK "+nm,id,sp.LayerId,sp.StyleId,cd.Styles.LabelSetStyles.ProfileLabelSetStyles[0]);
var profile=(Profile)tr.GetObject(pid,OpenMode.ForWrite);
profile.PVIs.AddPVI(s1,fromDn?zDn:zBranch);profile.PVIs.AddPVI(s2,fromDn?zBranch:zDn);
var bl=c.Baselines.Add("BL "+nm,id,pid);
bl.BaselineRegions.Add("RG "+nm,sample.BaselineRegions[0].AssemblyId,s1,s2);
}
log.WriteLine($"cuts {name} {string.Join(",",cuts)}");
straight.StartStation=cuts.Max();
}
c.Rebuild();tr.Commit();log.WriteLine("OK");
}catch(System.Exception e){log.WriteLine(e);}
}}
