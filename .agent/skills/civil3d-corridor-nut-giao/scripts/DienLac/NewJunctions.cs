using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using System.IO;
using Asm=Autodesk.Civil.DatabaseServices.Assembly;
public class NewJunctions{
const string TL="TỈNH LỘ 2";
record Road(Alignment A,Profile P,double Lane,double Outer);
record Node(string H,string B,double R,bool Back,double Approx);
record Turn(Node N,int Sign,bool FromHost,Alignment A,double Hs,double Bs);
[CommandMethod("BUILDNEWROADS")] public void Build(){
var db=Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;
using var f=new StreamWriter(Path.Combine(Path.GetDirectoryName(typeof(NewJunctions).Assembly.Location),"build.log"));f.AutoFlush=true;
try{
using var tr=db.TransactionManager.StartTransaction();var cd=CivilDocument.GetCivilDocument(db);var c=(Corridor)tr.GetObject(cd.CorridorCollection.Cast<ObjectId>().Single(),OpenMode.ForWrite);
var aa=cd.GetAlignmentIds().Cast<ObjectId>().Select(id=>(Alignment)tr.GetObject(id,OpenMode.ForRead)).ToDictionary(a=>a.Name);
var roads=new Dictionary<string,Road>();foreach(var (n,l,o) in new[]{(TL,6d,12d),("D6",6d,10d),("DN1",3.5,6.5),("N2",3.5,6.5),("KN",13.5,18.5)}){
var a=aa[n];var p=a.GetProfileIds().Cast<ObjectId>().Select(id=>(Profile)tr.GetObject(id,OpenMode.ForRead)).Single(p=>p.Name==n);roads[n]=new(a,p,l,o);}
var asms=cd.AssemblyCollection.Cast<ObjectId>().Select(id=>(Asm)tr.GetObject(id,OpenMode.ForRead)).ToDictionary(a=>a.Name);
var model=aa["Connected Alignment - (8)"];var sampleP=(Profile)tr.GetObject(c.Baselines.Cast<Baseline>().Single(b=>b.AlignmentId==model.ObjectId).ProfileId,OpenMode.ForRead);
var ls=cd.Styles.LabelSetStyles.AlignmentLabelSetStyles[0];var ps=cd.Styles.LabelSetStyles.ProfileLabelSetStyles[0];
var ms=(BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db),OpenMode.ForWrite);
var lt=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForWrite);var layer=new LayerTableRecord{Name="DL-Target-D6-TL2",IsOff=true,IsPlottable=false};lt.Add(layer);tr.AddNewlyCreatedDBObject(layer,true);
var red=(Polyline)tr.GetObject(db.GetObjectId(false,new Handle(0xadc5),0),OpenMode.ForRead);
Point2d XY(Road r,double s,double o=0){double x=0,y=0;r.A.PointLocation(Math.Clamp(s,r.A.StartingStation,r.A.EndingStation),o,ref x,ref y);return new(x,y);}
(double s,double o) SO(Alignment a,Point2d p){double s=0,o=0;a.StationOffset(p.X,p.Y,ref s,ref o);return(s,o);}
var nodes=new[]{new Node(TL,"KN",15,false,302.5),new Node(TL,"DN1",10,false,690.58),new Node(TL,"D6",12,false,759.65),new Node("D6","N2",12,true,135.59)};
var turns=new List<Turn>();var joins=new Dictionary<Node,(double H,double B,double Z)>();
foreach(var n in nodes){
var h=roads[n.H];var b=roads[n.B];double b0=n.Back?b.A.EndingStation:b.A.StartingStation;
var q=XY(b,b0);var (h0,off)=SO(h.A,q);
joins[n]=(h0,b0,h.P.ElevationAt(h0));var v=XY(b,b0+(n.Back?-1:1))-q;
foreach(int sign in new[]{-1,1}){
var u=XY(h,h0+sign)-XY(h,h0);bool fromH=JunctionGeometry.TurnsRightFromHost(u.X,u.Y,v.X,v.Y);
var ai=fromH?h:b;var ao=fromH?b:h;string nm="DL-R "+n.H+" "+n.B+(sign<0?" A":" B");
Alignment? good=null;double hs=0,bs=0;
foreach(var offI in new[]{ai.Lane,-ai.Lane})foreach(var offO in new[]{ao.Lane,-ao.Lane})foreach(var sel in new[]{20d,5d,1d}){
if(good!=null)continue;using var tmp=db.TransactionManager.StartTransaction();
try{
var p=new ConnectedAlignmentParams{IncomingParentAlignmentId=ai.A.ObjectId,OutgoingParentAlignmentId=ao.A.ObjectId,IncomingParentAlignmentStation=fromH?h0+sign*sel:b0+(n.Back?-sel:sel),OutgoingParentAlignmentStation=fromH?b0+(n.Back?-sel:sel):h0+sign*sel,OffsetIn=offI,OffsetOut=offO,ConnectionOverlapLengthIn=10,ConnectionOverlapLengthOut=10,CurveGroupType=CurbReturnCurveGroupType.Arc,CurveRadius=n.R};
var id=Alignment.CreateConnectedAlignment(nm,ObjectId.Null,model.LayerId,model.StyleId,ls,p);var a=(Alignment)tmp.GetObject(id,OpenMode.ForRead);var arc=a.Entities.Cast<AlignmentEntity>().OfType<AlignmentArc>().Single(e=>Math.Abs(e.Radius-n.R)<.01);var hp=SO(h.A,fromH?arc.StartPoint:arc.EndPoint);var bp=SO(b.A,fromH?arc.EndPoint:arc.StartPoint);
if(!arc.Clockwise||sign*(hp.s-h0)<2||(bp.s-b0)*(n.Back?-1:1)<2||Math.Abs(Math.Abs(hp.o)-h.Lane)>.03||Math.Abs(Math.Abs(bp.o)-b.Lane)>.03)continue;
hs=hp.s;bs=bp.s;tmp.Commit();good=(Alignment)tr.GetObject(id,OpenMode.ForRead);
}catch(System.Exception ex){if(sel==20)f.WriteLine("Trial "+nm+" "+ex.Message);}
}
if(good==null)throw new InvalidOperationException("Missing "+nm);
turns.Add(new(n,sign,fromH,good,hs,bs));f.WriteLine($"{nm} tangencies {hs:F4} {bs:F4}");}}
var targets=new List<(BaselineRegion Reg,Dictionary<string,ObjectId[]> Map)>();
ObjectId Guide(List<Point3d> pts){var line=new Polyline3d(Poly3dType.SimplePoly,new Point3dCollection(pts.ToArray()),false);ms.AppendEntity(line);tr.AddNewlyCreatedDBObject(line,true);line.LayerId=layer.ObjectId;return line.ObjectId;}
double Grade(Road r,double s){if(s>=r.P.StartingStation-1e-6&&s<=r.P.EndingStation+1e-6)return r.P.ElevationAt(Math.Clamp(s,r.P.StartingStation,r.P.EndingStation));
if(r.A.Name=="N2"&&s>r.P.EndingStation){var n=nodes.Last();var j=joins[n];double z=r.P.ElevationAt(r.P.EndingStation);return z+(j.Z-z)*(s-r.P.EndingStation)/(j.B-r.P.EndingStation);}
throw new InvalidOperationException($"Missing grade {r.A.Name} {s}");}
ObjectId Rail(Road r,double start,double end,double offset,bool clip=false){
int k=(int)Math.Ceiling(Math.Abs(end-start)/1.0);var pts=new List<Point3d>();for(int i=0;i<=k;i++){double s=start+(end-start)*i/k;double o=offset;
if(clip && i!=k && i!=0){var q=XY(r,s);var p=XY(r,s,offset);using var line=new Line(new Point3d(q.X,q.Y,0),new Point3d(p.X,p.Y,0));var hits=new Point3dCollection();red.IntersectWith(line,Intersect.OnBothOperands,hits,IntPtr.Zero,IntPtr.Zero);var dist=hits.Cast<Point3d>().Select(v=>v.DistanceTo(new Point3d(q.X,q.Y,0))).Where(v=>v>r.Lane).DefaultIfEmpty(Math.Abs(offset)).Min();o=Math.Sign(offset)*Math.Min(dist,Math.Abs(offset));}
var v=XY(r,s,o);pts.Add(new(v.X,v.Y,0));}return Guide(pts);}
var bas=new Dictionary<string,Baseline>();foreach(var n in new[]{TL,"D6"})bas[n]=c.Baselines.Add("DL-BL "+n,roads[n].A.ObjectId,roads[n].P.ObjectId);
var top=cd.GetSurfaceIds().Cast<ObjectId>().Select(id=>(Autodesk.Civil.DatabaseServices.Surface)tr.GetObject(id,OpenMode.ForRead)).Single(s=>s.Name=="MoHinh-L_top");
void AddStraight(string n,double start,double end,string assembly){
if(end-start<.05)return;var r=roads[n];var reg=bas[n].BaselineRegions.Add($"DL {n} {start:F2}-{end:F2}",asms[assembly].ObjectId,start,end);
var m=new Dictionary<string,ObjectId[]>();foreach(var (side,sgn) in new[]{("Left",-1),("Right",1)}){if(assembly=="MC13 P"&&sgn<0||assembly=="MC13 T"&&sgn>0)continue;
m[side+"MepDuong"]=new[]{Rail(r,start,end,sgn*r.Lane)};m[side+"OffsetMepLe"]=new[]{Rail(r,start,end,sgn*r.Outer,true)};}
targets.Add((reg,m));for(double s=start+5;s<end-.05;s+=5)reg.AddStation(s,"Bo sung mat cat");f.WriteLine($"Straight {reg.Name} {assembly}");}
var branchCuts=new Dictionary<Node,double>();
foreach(var n in nodes){
var b=roads[n.B];var pair=turns.Where(t=>t.N==n).ToArray();double cut=JunctionGeometry.CommonCutStation(n.Back,pair.Select(t=>t.Bs));
if(n.B!="D6"){var old=c.Baselines.Cast<Baseline>().First(bl=>bl.AlignmentId==b.A.ObjectId && bl.BaselineRegions.Count>0);var rr=n.Back?old.BaselineRegions.Cast<BaselineRegion>().Last():old.BaselineRegions[0];if(n.Back){cut=Math.Min(cut,rr.EndStation);rr.EndStation=cut;}else{cut=Math.Max(cut,rr.StartStation);rr.StartStation=cut;}}
branchCuts[n]=cut;}
foreach(var n in new[]{TL,"D6"}){var r=roads[n];var junc=nodes.Where(j=>j.H==n).ToArray();
double start=n==TL?r.P.StartingStation:branchCuts[nodes.Single(j=>j.B=="D6")];double end=n==TL?788.75:170.45;
foreach(var j in junc){var pair=turns.Where(t=>t.N==j).OrderBy(t=>t.Hs).ToArray();AddStraight(n,start,pair[0].Hs,"MC13");AddStraight(n,pair[0].Hs,pair[1].Hs,"MC13 P");start=pair[1].Hs;}
AddStraight(n,start,end,"MC13");}
foreach(var t in turns){
var h=roads[t.N.H];var b=roads[t.N.B];var a=t.A;var arc=a.Entities.Cast<AlignmentEntity>().OfType<AlignmentArc>().Single(e=>Math.Abs(e.Radius-t.N.R)<.01);var j=joins[t.N];var cut=branchCuts[t.N];
var delta=Math.Abs(cut-t.Bs);double s1=arc.StartStation-(t.FromHost?0:delta),s2=arc.EndStation+(t.FromHost?delta:0);
double zh=Grade(h,t.Hs)-h.Lane*.022,zb=Grade(b,cut)-b.Lane*.022;
if(t.N.B=="KN"){var edge=SO(b.A,t.FromHost?arc.EndPoint:arc.StartPoint);var v=XY(b,cut,edge.o);try{zb=top.FindElevationAtXY(v.X,v.Y);}catch{}}
var pid=Profile.CreateByLayout("TK "+a.Name,a.ObjectId,sampleP.LayerId,sampleP.StyleId,ps);var p=(Profile)tr.GetObject(pid,OpenMode.ForWrite);p.PVIs.AddPVI(s1,t.FromHost?zh:zb);p.PVIs.AddPVI(s2,t.FromHost?zb:zh);
var bl=c.Baselines.Add("BL "+a.Name,a.ObjectId,pid);var reg=bl.BaselineRegions.Add("RG "+a.Name,asms["duong re phai"].ObjectId,s1,s2);
var pts=new List<Point3d>();void Seg(Road r,double from,double to,bool skip){int k=(int)Math.Ceiling(Math.Abs(to-from));for(int i=skip?1:0;i<=k;i++){double s=from+(to-from)*i/k;var v=XY(r,s);pts.Add(new(v.X,v.Y,Grade(r,s)));}}
Seg(h,t.Hs+t.Sign*1,j.H,false);Seg(b,j.B,cut+(t.N.Back?-1:1),true);
var target=Guide(pts);var map=new Dictionary<string,ObjectId[]>{{"MepDuong",new[]{target}},{"CaoDoMepDuong",new[]{target}}};
var sI=SO(a,XY(b,j.B)).s;if(sI>s1&&sI<s2)reg.AddStation(sI,"Qua giao tim");
for(double s=s1+1;s<s2-.08;s+=1)if(Math.Abs(s-sI)>.01)reg.AddStation(s,"Cung re");
targets.Add((reg,map));}
c.Rebuild();foreach(var (r,m) in targets){var ts=r.GetTargets();int used=0;foreach(SubassemblyTargetInfo ti in ts){if(m.TryGetValue(ti.AssemblyGroupName+ti.LogicalName,out var ids)||m.TryGetValue(ti.LogicalName,out ids)){ti.TargetIds=new ObjectIdCollection(ids);used++;}}if(used!=m.Count)throw new InvalidOperationException($"targets {r.Name} {used}/{m.Count}");r.SetTargets(ts);}
c.Rebuild();tr.Commit();f.WriteLine("OK");
}catch(System.Exception ex){f.WriteLine(ex);}
}}
