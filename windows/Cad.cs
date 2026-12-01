using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
namespace PartPilot {
class Cad {
 ModelDoc2 doc;
 SldWorks sw;
 Feature plane;
 Action<string> log;
 Action checkpoint;
 Job job;
 static void Need(bool ok,string msg){if(!ok)throw new InvalidOperationException(msg);}
 Feature PlaneXY(){
  for(Feature f=doc.IFirstFeature();f!=null;f=f.GetNextFeature() as Feature){
   if(f.GetTypeName2()!="RefPlane")continue;
   var p=(RefPlane)f.GetSpecificFeature2();var a=(double[])p.Transform.ArrayData;
   if(Math.Abs(a[0]-1)<1e-8&&Math.Abs(a[4]-1)<1e-8&&Math.Abs(a[8]-1)<1e-8&&Math.Abs(a[11])<1e-8)return f;
  }throw new InvalidOperationException("找不到原点 XY 基准面，请选择标准空白零件模板");
 }
 void BeginSketch(Face2 support=null){checkpoint();doc.ClearSelection2(true);Need(support==null?plane.Select2(false,0):((Entity)support).Select4(false,null),"无法选取草图支撑面");doc.SketchManager.InsertSketch(true);Need(doc.SketchManager.ActiveSketch!=null,"无法进入草图");}
 SketchSegment Circle(double x,double y,double d){var s=doc.SketchManager.CreateCircleByRadius(x*.001,y*.001,0,d*.0005);Need(s!=null,"无法建立圆轮廓");return s;}
 Feature CloseProfile(string name,bool open=false){
  var sm=doc.SketchManager;var sketch=sm.ActiveSketch;doc.ClearSelection2(true);
  int before=sketch.GetConstrainedStatus();
  // Add driving dimensions to remaining degrees of freedom. Extra inferred
  // relations can change an already correct contour (especially a square).
  if(before==2 || before==1){
   object datum=null;
   for(Feature origin=doc.IFirstFeature();origin!=null;origin=origin.GetNextFeature() as Feature){
    if(origin.GetTypeName2()!="OriginProfileFeature")continue;
    var originSketch=origin.GetSpecificFeature2() as Sketch;
    var pts=originSketch==null?null:originSketch.GetSketchPoints2() as object[];
    if(pts!=null&&pts.Length>0)datum=pts[0];break;
   }
   int result=sm.FullyDefineSketch(true,true,2|4|512,true,1,datum,1,datum,0,0);
   if(sketch.GetConstrainedStatus()==2)sm.FullyDefineSketch(true,false,0,true,0,datum,0,datum,0,0);
   log(name+" 自动标注返回 "+result);
  }
  var sf=(Feature)sketch;sm.InsertSketch(true);
  int state=sketch.GetConstrainedStatus(),regions=sketch.GetSketchRegionCount();
  log(name+" 草图约束状态 "+before+" → "+state+"，封闭区域数 "+regions);
  Need(state!=4&&state!=5&&state!=6,name+" 草图约束冲突或无解，状态 "+state);
  Need(open||regions>0,name+" 草图未形成封闭区域，请检查相邻端点和相交边");
  Need(state==3,name+" 草图未达到完全定义，停止生成。状态 "+state);
  return sf;
 }
 void Finish(bool cut,double depth,string name,bool positiveNormal=true,bool blindCut=false,SketchSegment revolutionAxis=null,double startOffset=0,double angle=360){
  var sf=CloseProfile(name);doc.ClearSelection2(true);Need(sf.Select2(false,0),"无法选取草图："+name);
  var fm=doc.FeatureManager;
  Feature feature;
  if(revolutionAxis!=null){
   var data=((SelectionMgr)doc.SelectionManager).CreateSelectData();data.Mark=16;
   Need(revolutionAxis.Select4(true,data),"无法选取旋转中心线："+name);
   feature=fm.FeatureRevolve2(true,true,false,cut,false,false,0,0,angle*Math.PI/180,0,false,false,0,0,0,0,0,true,true,true);
  }else feature=cut?fm.FeatureCut3(true,false,positiveNormal,blindCut?0:1,0,blindCut?depth*.001:.001,0,false,false,false,false,0,0,false,false,false,false,false,true,true,false,false,false,startOffset==0?0:3,Math.Abs(startOffset),startOffset<0):
   fm.FeatureExtrusion2(true,false,!positiveNormal,0,0,depth*.001,0,false,false,false,false,0,0,false,false,false,false,true,true,true,startOffset==0?0:3,Math.Abs(startOffset),startOffset<0);
  Need(feature!=null,"建立特征失败："+name);feature.Name=name;bool warning;Need(feature.GetErrorCode2(out warning)==0,"特征重建出现问题："+name);log("已建立 "+name);
 }
 Face2 SupportFace(Step step){
  var bodies=((PartDoc)doc).GetBodies2(0,false) as object[];
  if(bodies==null||bodies.Length!=1)return null;
  Face2 best=null;double area=0;int hits=0;
  foreach(Face2 face in (object[])((Body2)bodies[0]).GetFaces()){
   var surface=(Surface)face.GetSurface();if(!surface.IsPlane())continue;
   var p=(double[])surface.PlaneParams;
   if(Math.Abs(p[step.Axis])<.999999999||Math.Abs(p[3+step.Axis]*1000-step.Start)>1e-6)continue;
   if(step.FacePoint!=null){
    var t=step.FacePoint;var q=face.GetClosestPointOn(t[0]*.001,t[1]*.001,t[2]*.001) as double[];
    if(q==null||Enumerable.Range(0,3).Sum(k=>Math.Pow(q[k]*1000-t[k],2))>1e-6)continue;
   }hits++;
   double candidate=face.GetArea();if(candidate>area){best=face;area=candidate;}
  }if(step.FacePoint!=null)Need(hits==1,"指定面匹配数 "+hits+"，请重新选择实体面的内部");return best;
 }
 Feature StepPlane(Step step){
  for(Feature f=doc.IFirstFeature();f!=null;f=f.GetNextFeature() as Feature){
   if(f.GetTypeName2()!="RefPlane")continue;
   var a=(double[])((RefPlane)f.GetSpecificFeature2()).Transform.ArrayData;
   if(Math.Abs(a[6+step.Axis])>.999999999&&Math.Abs(a[9+step.Axis]*1000-step.Start)<1e-6)return f;
  }
  for(Feature f=doc.IFirstFeature();f!=null;f=f.GetNextFeature() as Feature){
   if(f.GetTypeName2()!="RefPlane")continue;
   var basis=(double[])((RefPlane)f.GetSpecificFeature2()).Transform.ArrayData;int axis=step.Axis;
   if(Math.Abs(basis[6+axis])<.999999||Math.Abs(basis[9+axis])>1e-8)continue;
   if(step.Start==0)return f;
   doc.ClearSelection2(true);Need(f.Select2(false,0),"无法选取草图基准面");
   int distance=8,flip=256;
   var offset=doc.FeatureManager.InsertRefPlane(distance|(basis[6+axis]*step.Start<0?flip:0),Math.Abs(step.Start)*.001,0,0,0,0) as RefPlane;
   Need(offset!=null,"无法建立偏置基准面");
   var transform=(double[])offset.Transform.ArrayData;
   Need(Math.Abs(transform[9+axis]*1000-step.Start)<=.01,"偏置基准面位置不符");
   return (Feature)offset;
  }throw new InvalidOperationException("找不到 "+step.Plane+" 基准面");
 }
 internal static bool IsRectangle(double[][] points){
  if(points.Length!=4)return false;
  const double tolerance=1e-10; // sketch coordinates use metres
  bool previousHorizontal=false;
  for(int i=0;i<4;i++){
   var a=points[i];var b=points[(i+1)%4];
   bool horizontal=Math.Abs(a[1]-b[1])<tolerance;
   bool vertical=Math.Abs(a[0]-b[0])<tolerance;
   if(horizontal==vertical || (i>0 && horizontal==previousHorizontal))return false;
   previousHorizontal=horizontal;
  }
  return true;
 }
 static string StepName(Step step,int index){
  string action=step.Op=="bentSheet"?"折弯基体法兰":step.Op=="gridPattern"?"双向阵列":step.Op=="sweep"?"扫描":step.Op=="sheetBase"?"基体法兰":step.Op=="loft"?"圆截面放样":step.Op=="shell"?"抽壳":step.Op=="circularPattern"?"圆周阵列":step.Op=="holeWizard"?"GB异形孔_"+step.Fastener:step.Op=="linearPattern"?"线性阵列":step.Op=="mirror"?"镜像":step.Op=="fillet"?"圆角":step.Op=="chamfer"?"倒角":step.Op=="revolve"?"旋转凸台":step.Op=="revolveCut"?"旋转切除":step.Op=="add"?"拉伸凸台":"拉伸切除";
  return "F"+(index+1).ToString("D2")+"_"+action;
 }
 void FinishEdges(Step step,string name){
  var bodies=((PartDoc)doc).GetBodies2(0,false) as object[];Need(bodies!=null&&bodies.Length==1,"选边需要一个实体");
  var edges=((object[])((Body2)bodies[0]).GetEdges()).Cast<Edge>().ToArray();
  var selected=new HashSet<int>();doc.ClearSelection2(true);
  foreach(var p in step.Anchors){
   var hits=new List<int>();
   for(int i=0;i<edges.Length;i++){
    var q=edges[i].GetClosestPointOn(p[0]*.001,p[1]*.001,p[2]*.001) as double[];
    if(q!=null&&q.Length>=3&&Enumerable.Range(0,3).Sum(k=>Math.Pow(q[k]*1000-p[k],2))<=1e-6)hits.Add(i);
   }
   Need(hits.Count==1&&selected.Add(hits[0]),name+" 选边不唯一或重复。匹配数 "+hits.Count);
   var data=((SelectionMgr)doc.SelectionManager).CreateSelectData();data.Mark=step.Op=="fillet"?1:0;
   Need(((Entity)edges[hits[0]]).Select4(true,data),name+" 边选择失败");
  }
  double size=step.Size*.001;var fm=doc.FeatureManager;
  Feature f=step.Op=="chamfer"?fm.InsertFeatureChamfer(0,16,size,0,size,0,0,0):fm.FeatureFillet3(2,size,0,0,0,0,0,null,null,null,null,null,null,null);
  Need(f!=null,name+" 建立失败，请检查边和尺寸");f.Name=name;bool warning;Need(f.GetErrorCode2(out warning)==0,name+" 重建失败");
 }
 void Repeat(Step step,string name){
  var seed=((PartDoc)doc).FeatureByName(StepName(job.Steps[step.Seed-1],step.Seed-1));Need(seed!=null,"未找到种子特征");
  Feature result;doc.ClearSelection2(true);
  if(step.Op=="circularPattern"){
   Face2 axisFace=null;var bodies=(object[])((PartDoc)doc).GetBodies2(0,false);
   foreach(Face2 face in (object[])((Body2)bodies[0]).GetFaces()){
    var surface=(Surface)face.GetSurface();if(!surface.IsCylinder())continue;
    var c=(double[])surface.CylinderParams;
    if(Math.Abs(c[3+step.Direction])>.999999&&Enumerable.Range(0,3).Where(k=>k!=step.Direction).All(k=>Math.Abs(c[k]*1000-step.AxisPoint[k])<.001)){axisFace=face;break;}
   }
   Need(axisFace!=null,"圆周阵列需要与指定轴同轴的圆柱面");
   var selection=((SelectionMgr)doc.SelectionManager).CreateSelectData();selection.Mark=1;
   Need(((Entity)axisFace).Select4(false,selection)&&seed.Select2(true,4),"圆周阵列选轴或选种子失败");
   result=doc.FeatureManager.FeatureCircularPattern4(step.Count,2*Math.PI,false,"",false,true,false);
  }else if(step.Op=="mirror"){
   var face=SupportFace(step);var data=((SelectionMgr)doc.SelectionManager).CreateSelectData();data.Mark=2;
   bool ok=face!=null?((Entity)face).Select4(false,data):StepPlane(step).Select2(false,2);
   Need(ok&&seed.Select2(true,1),"镜像参考选择失败");result=doc.FeatureManager.InsertMirrorFeature2(false,true,true,false,0);
  }else{
   var body=(Body2)((object[])((PartDoc)doc).GetBodies2(0,false))[0];
   Func<int,int,double,bool> direction=(axis,mark,pitch)=>{
    foreach(Edge e in (object[])body.GetEdges()){
     var curve=(Curve)e.GetCurve();if(!curve.IsLine())continue;
     var line=(double[])curve.LineParams;if(Math.Abs(line[3+axis])<.999999999)continue;
     var data=((SelectionMgr)doc.SelectionManager).CreateSelectData();data.Mark=mark;
     Need(((Entity)e).Select4(mark!=1,data),"阵列方向选择失败");return line[3+axis]*pitch<0;
    }throw new InvalidOperationException("阵列需要与指定方向平行的直边");
   };
   bool flip=direction(step.Direction,1,step.Pitch);
   bool flip2=step.Count2>1&&direction(step.Direction2,2,step.Pitch2);
   Need(seed.Select2(true,4),"阵列种子选择失败");
   result=doc.FeatureManager.FeatureLinearPattern3(step.Count,Math.Abs(step.Pitch)*.001,step.Count2,Math.Abs(step.Pitch2)*.001,flip,flip2,"","",true,false);
  }
  Need(result!=null,name+" 建立失败");result.Name=name;bool warning;Need(result.GetErrorCode2(out warning)==0,name+" 重建失败");
 }
 void Wizard(Step s,string name){
  var face=SupportFace(s);Need(face!=null,"孔向导需要已有平面");
  var pt=s.World(s.Points[0]).Select(v=>v*.001).ToArray();
  var closest=(double[])face.GetClosestPointOn(pt[0],pt[1],pt[2]);
  Need(closest!=null&&Enumerable.Range(0,3).All(k=>Math.Abs(closest[k]-pt[k])<1e-6),"孔心未落在所选面");
  doc.ClearSelection2(true);
  Need(doc.Extension.SelectByID2("","FACE",pt[0],pt[1],pt[2],false,0,null,0),"无法定位孔心");
  bool tap=s.HoleType=="bottomTap",cone=s.HoleType=="countersink";
  int family=tap?358:cone?362:361; // GB bottoming tap, lobular countersunk, socket head cap screw
  double drill=118*Math.PI/180;
  var feature=doc.FeatureManager.HoleWizard5(tap?4:cone?1:0,13,family,s.Fastener,(short)(s.Through?1:0),s.Diameter*.001,s.Depth*.001,-1,
   (tap?s.ThreadDepth:s.HeadDiameter)*.001,tap?-1:cone?s.HeadAngle*Math.PI/180:s.HeadDepth*.001,tap?-1:0,-1,s.Through||tap?-1:drill,tap?drill:-1,tap?1:-1,-1,-1,-1,-1,-1,
   tap?"6H":"",false,true,true,false,false,false);
  Need(feature!=null,name+" 创建失败，请核对本机异形孔向导 GB 库和规格 "+s.Fastener);
  feature.Name=name;
  var def=feature.GetDefinition() as WizardHoleFeatureData2;
  Need(def!=null&&def.Standard2==13&&def.FastenerType2==family,"孔向导标准或紧固件类型不符");
  if(tap)Need(Math.Abs(def.ThreadDepth*1000-s.ThreadDepth)<.01,"螺纹深度不符");
  for(Feature sub=feature.GetFirstSubFeature() as Feature;sub!=null;sub=sub.GetNextSubFeature() as Feature){
   if(sub.GetTypeName2()!="ProfileFeature")continue;
   var sk=sub.GetSpecificFeature2() as Sketch;
   if(sk==null||sk.GetConstrainedStatus()==3||sk.GetSketchSegments()!=null&&((object[])sk.GetSketchSegments()).Length>0)continue;
   doc.ClearSelection2(true);Need(sub.Select2(false,0),"无法定位孔位草图");doc.EditSketch();
   Need(doc.SketchManager.ActiveSketch!=null,"无法编辑孔位草图");
   doc.ClearSelection2(true);doc.SketchManager.FullyDefineSketch(true,false,0,true,0,null,0,null,0,0);
   doc.SketchManager.InsertSketch(true);break;
  }
 }
 Feature RoundSection(string basis,double height,double[] uv,double diameter,string label){
  var section=new Step{Plane=basis,Start=height};
  plane=StepPlane(section);BeginSketch();
  var m=(double[])doc.SketchManager.ActiveSketch.ModelToSketchTransform.ArrayData;var pt=section.World(uv);
  Func<int,double> local=j=>(pt[0]*m[j]+pt[1]*m[3+j]+pt[2]*m[6+j])*m[12]+1000*m[9+j];
  Circle(local(0),local(1),diameter);return CloseProfile(label);
 }
 void Shell(Step step,string name){
   var face=SupportFace(step);doc.ClearSelection2(true);Need(face!=null&&((Entity)face).Select4(false,null),"抽壳开口面选择失败");
   doc.InsertFeatureShell(step.Thickness*.001,false);
   var feature=doc.FeatureByPositionReverse(0) as Feature;Need(feature!=null&&feature.GetTypeName2()=="Shell","抽壳失败，请检查壁厚与面");feature.Name=name;
 }
 public string Append(ModelDoc2 model,Step step,Action<string> logger){
  doc=model;log=logger;checkpoint=()=>{};
  string name="追加_"+Guid.NewGuid().ToString("N").Substring(0,8);
  Func<double> volume=()=>{
   var bodies=((PartDoc)doc).GetBodies2(0,false) as object[];Need(bodies!=null&&bodies.Length==1,"追加加工要求单实体实心零件");
   return ((double[])((Body2)bodies[0]).GetMassProperties(1))[3];
  };
  double before=volume();
  if(step.Op=="shell")Shell(step,name);
  else if(step.Op=="holeWizard")Wizard(step,name);
  else FinishEdges(step,name);
  Need(doc.ForceRebuild3(false),"追加特征重建失败");
  double after=volume();Need(step.Op=="fillet"||step.Op=="chamfer"?Math.Abs(before-after)>1e-18:before>after,"追加特征没有产生预期体积变化");
  var feature=((PartDoc)doc).FeatureByName(name);Need(feature!=null,"未找到新增特征");
  for(Feature sub=feature.GetFirstSubFeature() as Feature;sub!=null;sub=sub.GetNextSubFeature() as Feature)CheckSketch(sub);
  log("已追加 "+step.Label);return name;
 }
 void FlipSheet(Feature feature,bool length){
  var definition=feature.GetDefinition() as BaseFlangeFeatureData;
  Need(definition!=null&&definition.AccessSelections(doc,null),"无法读取钣金方向");
  if(length)definition.ReverseDirection=!definition.ReverseDirection;else definition.ReverseThickness=!definition.ReverseThickness;
  Need(feature.ModifyDefinition(definition,doc,null),"调整折弯方向失败");
 }
 void BuildStep(Step step,int index){
  checkpoint();string name=StepName(step,index);log(name+" "+step.Label);
  if(step.Op=="shell"){
   Shell(step,name);VerifyStep(step);return;
  }
  if(step.Op=="loft"){
   var first=RoundSection(step.Plane,step.Start,step.Points[0],step.Diameter,name);
   var last=RoundSection(step.Plane,step.End,step.TopCenter,step.TopDiameter,name);
   doc.ClearSelection2(true);Need(first.Select2(false,1)&&last.Select2(true,1),"放样截面选择失败");
   var feature=doc.FeatureManager.InsertProtrusionBlend2(false,false,false,1,0,0,1,1,true,true,false,0,0,0,true,true,true,0);
   Need(feature!=null,"放样失败");feature.Name=name;VerifyStep(step);return;
  }
  if(step.Op=="holeWizard"){Wizard(step,name);VerifyStep(step);return;}
  if(step.Seed>0){Repeat(step,name);VerifyStep(step);return;}
  if(step.Anchors!=null){FinishEdges(step,name);VerifyStep(step);return;}
  var support=SupportFace(step);if(step.FacePoint!=null)Need(support!=null,"指定实体面未找到");bool offsetExtrude=step.Op!="bentSheet"&&step.Op!="sweep"&&step.Op!="sheetBase"&&support==null&&step.Start!=0&&step.AxisLine==null;
  if(support==null)plane=StepPlane(offsetExtrude?new Step{Plane=step.Plane,Start=0}:step);BeginSketch(support);
  var matrix=(double[])doc.SketchManager.ActiveSketch.ModelToSketchTransform.ArrayData;
  Func<double[],double[]> local=uv=>{
   var w=step.World(uv);if(offsetExtrude)w[step.Axis]=0;var q=new double[3];
   for(int j=0;j<3;j++)q[j]=(w[0]*matrix[j]+w[1]*matrix[3+j]+w[2]*matrix[6+j])*matrix[12]*.001+matrix[9+j];
   Need(Math.Abs(q[2])<.00001,"草图坐标系与计划不一致");return q;
  };
  var pts=step.Points.Select(local).ToArray();
  if(step.Op=="bentSheet"){
   Need(index==0,"折弯基体必须是第一步");
   for(int i=1;i<pts.Length;i++)Need(doc.SketchManager.CreateLine(pts[i-1][0],pts[i-1][1],0,pts[i][0],pts[i][1],0)!=null,"折弯截面直线创建失败");
   var outline=CloseProfile(name,true);doc.ClearSelection2(true);Need(outline.Select2(false,0),"折弯截面选择失败");
   var feature=doc.FeatureManager.InsertSheetMetalBaseFlange2(step.Thickness*.001,false,step.Size*.001,step.Depth*.001,0,matrix[3*step.Axis+2]<0,0,0,0,null,true,0,0,0,.5,true,true,true,true);
   Need(feature!=null,"原生折弯基体创建失败，请检查直段长度和内弯半径");
   feature.Name=name;
   // Sheet thickness and extrusion directions depend on sketch orientation.
   // Resolve against model coordinates rather than relying on a template's axes.
   var body=(Body2)((object[])((PartDoc)doc).GetBodies2(0,false))[0];double x,y,z;
   Need(body.GetExtremePoint(step.Axis==0?1:0,step.Axis==1?1:0,step.Axis==2?1:0,out x,out y,out z),"折弯宽度读取失败");
   bool flipLength=Math.Abs(new[]{x,y,z}[step.Axis]*1000-step.Start)<.01*step.Depth;
   if(flipLength)FlipSheet(feature,true);
   try{VerifyStep(step);}catch(InvalidOperationException){FlipSheet(feature,false);VerifyStep(step);}
   return;
  }
  if(step.Op=="sweep"){
   for(int i=1;i<pts.Length;i++)Need(doc.SketchManager.CreateLine(pts[i-1][0],pts[i-1][1],0,pts[i][0],pts[i][1],0)!=null,"扫描路径失败");
   var path=CloseProfile(name,true);doc.ClearSelection2(true);Need(path.Select2(false,4),"扫描路径选择失败");
   var feature=doc.FeatureManager.InsertProtrusionSwept4(false,false,0,false,false,0,0,false,0,0,0,0,true,true,true,0,false,true,step.Diameter*.001,0);
   Need(feature!=null,"圆截面扫描失败");feature.Name=name;VerifyStep(step);return;
  }
  if(step.Profile=="circle"){Circle(pts[0][0]*1000,pts[0][1]*1000,step.Diameter);}
  else if(IsRectangle(pts)){
   var a=pts[0];var b=pts[2];
   Need(doc.SketchManager.CreateCornerRectangle(a[0],a[1],0,b[0],b[1],0)!=null,"建立矩形草图失败："+name);
   log(name+" 已创建原生矩形轮廓");
  }
  else{for(int i=0;i<pts.Length;i++){var a=pts[i];var b=pts[(i+1)%pts.Length];Need(doc.SketchManager.CreateLine(a[0],a[1],0,b[0],b[1],0)!=null,"无法绘制轮廓边");}}
  if(step.Op=="sheetBase"){
   Need(index==0,"基体法兰必须为第一步");var outline=CloseProfile(name);doc.ClearSelection2(true);Need(outline.Select2(false,0),"基体轮廓选择失败");
   var feature=doc.FeatureManager.InsertSheetMetalBaseFlange2(step.Depth*.001,matrix[3*step.Axis+2]<0,step.Depth*.001,0,0,false,0,0,0,null,true,0,0,0,.5,true,true,true,true);
   Need(feature!=null,"钣金基体法兰失败");feature.Name=name;VerifyStep(step);return;
  }
  SketchSegment axis=null;
  if(step.AxisLine!=null){var a=local(step.AxisLine[0]);var b=local(step.AxisLine[1]);axis=doc.SketchManager.CreateCenterLine(a[0],a[1],0,b[0],b[1],0);Need(axis!=null,"创建旋转轴失败");}
  Finish(step.Op=="cut"||step.Op=="revolveCut",Math.Abs(step.Depth),name,(matrix[3*step.Axis+2]>0)^(step.Depth<0),true,axis,offsetExtrude?step.Start*.001*Math.Sign(matrix[3*step.Axis+2]):0,step.Angle);
  VerifyStep(step);
 }
 double VerifyStep(Step step){
  Need(doc.ForceRebuild3(false),"特征重建失败");var bodies=((PartDoc)doc).GetBodies2(0,false) as object[];Need(bodies!=null&&bodies.Length==1,"预期一个实体");
  var body=(Body2)bodies[0];var mass=(double[])body.GetMassProperties(1);double v=mass[3]*1e9;
  if(step.Center!=null)for(int axis=0;axis<3;axis++)Need(Math.Abs(mass[axis]*1000-step.Center[axis])<=.01,"实体质心不符，请检查特征位置与方向："+step.Label);
  Need(Math.Abs(v-step.Volume)<=Math.Max(.001,step.Volume*.0001),"特征体积与 Mac 不符："+step.Label);
  for(int i=0;i<3;i++)for(int k=0;k<2;k++){double x,y,z;int dir=k==0?-1:1;
   Need(body.GetExtremePoint(i==0?dir:0,i==1?dir:0,i==2?dir:0,out x,out y,out z),"读取边界失败");
   Need(Math.Abs(new[]{x,y,z}[i]*1000-step.Bounds[k][i])<=.01,"特征位置或方向不符："+step.Label);
  }return v;
 }
 void AuditSketches(){
  for(Feature f=doc.IFirstFeature();f!=null;f=f.GetNextFeature() as Feature){
   CheckSketch(f);
   for(Feature sub=f.GetFirstSubFeature() as Feature;sub!=null;sub=sub.GetNextSubFeature() as Feature)CheckSketch(sub);
  }
 }
 static void CheckSketch(Feature f){
  if(f.GetTypeName2()=="ProfileFeature"){
   var sketch=(Sketch)f.GetSpecificFeature2();Need(sketch.GetConstrainedStatus()==3,"草图未完全定义："+f.Name);
  }
 }
 double Verify(){
  if(job.Kind=="free")return VerifyStep(job.Steps.Last());
  Need(doc.ForceRebuild3(false),"强制重建失败");var bodies=((PartDoc)doc).GetBodies2(0,false) as object[];Need(bodies!=null&&bodies.Length==1,"预期一个实心实体");
  var body=(Body2)bodies[0];var mass=(double[])body.GetMassProperties(1);double v=mass[3]*1e9;Need(job.Matches(v),"体积与 Mac 不一致，测得 "+v+" mm³");
  double[] low=job.Kind=="plate"?new[]{0d,0d,0d}:new[]{-job.Outer/2,-job.Outer/2,0d};
  double[] high=job.Kind=="plate"?new[]{job.L,job.W,job.T}:new[]{job.Outer/2,job.Outer/2,job.L};
  for(int i=0;i<3;i++)foreach(int sign in new[]{-1,1}){double x,y,z;Need(body.GetExtremePoint(i==0?sign:0,i==1?sign:0,i==2?sign:0,out x,out y,out z),"读取边界失败");Need(Math.Abs(new[]{x,y,z}[i]*1000-(sign==1?high[i]:low[i]))<=.01,"实际外形或方向不符");}
  var cylinders=new List<double[]>();foreach(Face2 f in (object[])body.GetFaces()){var s=(Surface)f.GetSurface();if(s.IsCylinder())cylinders.Add((double[])s.CylinderParams);}
  var targets=new List<double[]>();if(job.Kind=="sleeve"){targets.Add(new[]{0d,0d,job.Inner});targets.Add(new[]{0d,0d,job.Outer});}else if(job.Holes==4){foreach(double x in new[]{job.X,job.L-job.X})foreach(double y in new[]{job.Y,job.W-job.Y})targets.Add(new[]{x,y,job.D});}
  foreach(var t in targets)Need(cylinders.Any(c=>Math.Abs(c[5])>.999999&&Math.Abs(c[0]*1000-t[0])<=.01&&Math.Abs(c[1]*1000-t[1])<=.01&&Math.Abs(c[6]*2000-t[2])<=.01),"圆柱面的位置或直径与设计不符");
  return v;
 }
 // Exercise the editable depth on our new, unsaved document before publishing it.
 void CheckDepthEdit(){
  bool plate=job.Kind=="plate";double old=plate?job.T:job.L;
  var feature=((PartDoc)doc).FeatureByName(plate?"底板拉伸":"套筒拉伸");
  var display=feature.GetFirstDisplayDimension() as DisplayDimension;
  Need(display!=null,"未找到拉伸的驱动尺寸");var dim=display.GetDimension2(0);
  Need(dim!=null&&Math.Abs(dim.SystemValue*1000-old)<.01,"拉伸深度参数与设计不一致");
  double volume=job.Expected,changed=old*1.2;
  try{dim.SystemValue=changed*.001;if(plate)job.T=changed;else job.L=changed;
   job.Expected=volume*1.2;Verify();
  }finally{job.Expected=volume;if(plate)job.T=old;else job.L=old;dim.SystemValue=old*.001;}
  Verify();log("拉伸深度修改、通孔重建及原尺寸恢复已检查");
 }
 public void Run(Job j,string template,string folder,Action<string> logger,Action cancel){
  job=j;log=logger;checkpoint=cancel;
  string runDir=Path.Combine(folder,"零件_"+j.Revision.Substring(0,8)+"_"+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(runDir);
  string path=Path.Combine(runDir,(j.Kind=="free"?"零件":j.Kind=="plate"?"安装板":"轴套")+"_"+j.Revision.Substring(0,8)+".sldprt");
  var report=new Dictionary<string,object>{{"project",j.Project},{"revision",j.Revision},{"planHash",j.Hash},{"verified",false}};
  try{
   try{sw=(SldWorks)Marshal.GetActiveObject("SldWorks.Application");}catch(COMException ex){throw new InvalidOperationException("未能连接到 SolidWorks。请先打开 SolidWorks 2021 并关闭启动对话框，再重新运行。",ex);}string version=sw.RevisionNumber();Need(version.StartsWith("29."),"请打开 SolidWorks 2021，当前 API "+version);report["solidWorks"]=version;log("SolidWorks 2021 · "+version);sw.UserControl=true;
   doc=sw.NewDocument(template,0,0,0) as ModelDoc2;Need(doc!=null&&doc.GetType()==1,"新建零件失败，请检查模板");
   Need((((PartDoc)doc).GetBodies2(0,false) as object[] ?? new object[0]).Length==0,"模板需要是空白零件");doc.SetUnits(0,0,0,3,false);if(j.Kind=="free"){for(int i=0;i<j.Steps.Length;i++)BuildStep(j.Steps[i],i);}
   else{plane=PlaneXY();BeginSketch();
   if(j.Kind=="plate"){Need(doc.SketchManager.CreateCornerRectangle(0,0,0,j.L*.001,j.W*.001,0)!=null,"建立矩形失败");Finish(false,j.T,"底板拉伸");
    if(j.Holes==4){BeginSketch();var circles=new List<SketchSegment>();foreach(double x in new[]{j.X,j.L-j.X})foreach(double y in new[]{j.Y,j.W-j.Y})circles.Add(Circle(x,y,j.D));
     doc.ClearSelection2(true);foreach(var c in circles)c.Select4(true,null);doc.SketchAddConstraints("sgSAMELENGTH");Finish(true,0,"四角通孔");}
   }else{Circle(0,0,j.Outer);Finish(false,j.L,"套筒拉伸");BeginSketch();Circle(0,0,j.Inner);Finish(true,0,"同轴内孔");}
   CheckDepthEdit();report["depthEditChecked"]=true;}
   cancel();Verify();AuditSketches();int errors=0,warnings=0;Need(doc.Extension.SaveAs(path,0,1,null,ref errors,ref warnings)&&errors==0,"保存失败，错误码 "+errors);report["saveWarnings"]=warnings;
   sw.CloseDoc(doc.GetTitle());doc=null;cancel();doc=sw.OpenDoc6(path,1,1,"",ref errors,ref warnings);Need(doc!=null&&errors==0,"重新打开失败");report["volumeMM3"]=Verify();AuditSketches();report["sketchesFullyDefined"]=true;
   if(j.Kind=="free"){for(int i=0;i<j.Steps.Length;i++)Need(((PartDoc)doc).FeatureByName(StepName(j.Steps[i],i))!=null,"重开后缺少设计特征");}else {Need(((PartDoc)doc).FeatureByName(j.Kind=="plate"?"底板拉伸":"套筒拉伸")!=null,"重开后缺少拉伸特征");if(j.Kind=="sleeve"||j.Holes==4)Need(((PartDoc)doc).FeatureByName(j.Kind=="plate"?"四角通孔":"同轴内孔")!=null,"重开后缺少切除特征");}
   report["verified"]=true;report["output"]=path;doc.ViewZoomtofit2();log("已保存并重新打开 "+path);
  }catch(Exception e){report["error"]=e.Message;throw;}
  finally{File.WriteAllText(Path.Combine(runDir,"result.json"),Job.Json.Serialize(report));log("结果报告 "+Path.Combine(runDir,"result.json"));}
 }
}
}
