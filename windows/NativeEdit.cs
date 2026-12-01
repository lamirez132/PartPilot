using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using Data=System.Collections.Generic.Dictionary<string,object>;

namespace PartPilot {
static class NativeEdit {
 internal static bool Supports(Data data){return new[]{"draft","offsetSurface","subtractBodies","combineAdd","combineIntersect","sketchLoft","sketchSweep","reorder","thicken","profileExtrude","rib","weldMember"}.Contains(data["op"] as string);}
 static double Numeric(object value,double limit){
  if(!(value is int||value is decimal||value is long||value is double))throw new InvalidDataException("数值类型无效");
  double number=Convert.ToDouble(value);if(!(Math.Abs(number)<=limit))throw new InvalidDataException("尺寸超出范围");return number;
 }
 static Face2 Face(ModelDoc2 doc,object point){
  var coords=Step.Items(point);if(coords==null||coords.Length!=3)throw new InvalidDataException("选面需要 XYZ 三个全局坐标");
  var p=coords.Select(x=>Numeric(x,10000)*.001).ToArray();var hits=new List<Face2>();
  foreach(Body2 b in ((PartDoc)doc).GetBodies2(0,false) as object[]??new object[0]){
   foreach(Face2 f in (object[])b.GetFaces()){
    var q=(double[])f.GetClosestPointOn(p[0],p[1],p[2]);if(Enumerable.Range(0,3).Sum(k=>Math.Pow(p[k]-q[k],2))<1e-12)hits.Add(f);
   }
  }
  if(hits.Count!=1)throw new InvalidDataException("选面点必须唯一落在实体面内部");return hits[0];
 }
 static void Select(ModelDoc2 doc,Face2 face,int mark,bool append){
  var sel=((SelectionMgr)doc.SelectionManager).CreateSelectData();sel.Mark=mark;
  if(!((Entity)face).Select4(append,sel))throw new InvalidOperationException("选择实体面失败");
 }
 internal static string Apply(ModelDoc2 doc,Data data,IWin32Window owner){
  var fm=doc.FeatureManager;var part=(PartDoc)doc;Feature result=null;doc.ClearSelection2(true);
  string op=(string)data["op"];
  if(op=="reorder"){
   string moving=(string)data["moving"],target=(string)data["target"];
   if(moving==target||part.FeatureByName(moving)==null||part.FeatureByName(target)==null||!doc.Extension.ReorderFeature(moving,target,(bool)data["before"]?2:3))throw new InvalidOperationException("特征依赖或名称不允许调整顺序");
   return moving;
  }
  if(op=="sketchLoft"||op=="sketchSweep"){
   bool loft=op=="sketchLoft";
   var first=part.FeatureByName((string)data["first"]) as Feature;var second=part.FeatureByName((string)data["second"]) as Feature;
   if(first==null||second==null||first.Name==second.Name||first.GetTypeName2()!="ProfileFeature"||!(second.GetSpecificFeature2() is Sketch)||
    !first.Select2(false,1)||!second.Select2(true,loft?1:4))throw new InvalidDataException("无法选择指定的两个草图");
   result=loft?fm.InsertProtrusionBlend2(false,false,false,1,0,0,1,1,true,true,false,0,0,0,true,true,true,0):
    fm.InsertProtrusionSwept4(false,false,0,false,false,0,0,false,0,0,0,0,true,true,true,0,false,false,0,0);
  }else if(op=="draft"){
   var neutral=Face(doc,data["neutralPoint"]);var target=Face(doc,data["targetPoint"]);
   double angle=Numeric(data["angle"],89);if(angle==0||!((Surface)neutral.GetSurface()).IsPlane())throw new InvalidDataException("拔模需要中性平面和非零角度");
   Select(doc,neutral,1,false);Select(doc,target,2,true);result=fm.InsertMultiFaceDraft(Math.Abs(angle)*Math.PI/180,angle<0,false,0,false,false);
  }else if(op=="offsetSurface"){
   var face=Face(doc,data["targetPoint"]);double offset=Numeric(data["offset"],10000);
   Select(doc,face,0,false);int before=(part.GetBodies2(1,false) as object[]??new object[0]).Length;
   doc.InsertOffsetSurface(Math.Abs(offset)*.001,offset<0);
   if((part.GetBodies2(1,false) as object[]??new object[0]).Length!=before+1)throw new InvalidOperationException("未生成偏移曲面体");
   result=doc.FeatureByPositionReverse(0) as Feature;
  }else if(op=="thicken"){
   double thickness=Numeric(data["thickness"],10000);
   var surface=part.FeatureByName((string)data["surface"]) as Feature;
   if(thickness<=0||surface==null||!surface.Select2(false,1))throw new InvalidDataException("曲面特征或厚度无效");
   result=fm.FeatureBossThicken(thickness*.001,(bool)data["reverse"]?1:0,0,false,false,true,true);
  }else if(op=="subtractBodies"||op=="combineAdd"||op=="combineIntersect"){
   var bodies=(part.GetBodies2(0,false) as object[]??new object[0]).Cast<Body2>().ToArray();
   var main=bodies.SingleOrDefault(b=>b.Name==(string)data["mainBody"]);var tool=bodies.SingleOrDefault(b=>b.Name==(string)data["toolBody"]);
   if(main==null||tool==null||main.Name==tool.Name)throw new InvalidDataException("找不到两个不同的具名实体");
   result=op=="subtractBodies"?fm.InsertCombineFeature(15902,main,new object[]{tool}):fm.InsertCombineFeature(op=="combineAdd"?15903:15901,null,new object[]{main,tool});
  }else{
   var profile=part.FeatureByName((string)data["sketch"]) as Feature;
   if(profile==null||profile.GetTypeName2()!="ProfileFeature")throw new InvalidDataException("未找到指定的二维草图");
   var sketch=(Sketch)profile.GetSpecificFeature2();
   if(op=="profileExtrude"){
    double depth=Numeric(data["depth"],10000);
    if(depth==0||sketch.GetSketchRegionCount()==0||!profile.Select2(false,0))throw new InvalidDataException("闭合草图或拉伸深度无效");
    int end=(bool)data["symmetric"]?6:0;double h=Math.Abs(depth)*.001;
    result=(bool)data["cut"]?fm.FeatureCut3(true,false,depth<0,end,0,h,0,false,false,false,false,0,0,false,false,false,false,false,true,true,false,false,false,0,0,false):
     fm.FeatureExtrusion2(true,false,depth<0,end,0,h,0,false,false,false,false,0,0,false,false,false,false,(bool)data["merge"],true,true,0,0,false);
   }else if(op=="rib"){
    double thickness=Numeric(data["thickness"],10000);if(thickness<=0||!profile.Select2(false,0))throw new InvalidDataException("筋厚或草图选择无效");
    fm.InsertRib(true,false,thickness*.001,0,(bool)data["reverse"],false,false,0,false,false);
    result=doc.FeatureByPositionReverse(0) as Feature;if(result==null||result.GetTypeName2()!="Rib")throw new InvalidOperationException("筋特征未生成");
   }else{
    var segments=sketch.GetSketchSegments() as object[];
    if(segments==null||segments.Length!=1||!(segments[0] is SketchLine))throw new InvalidDataException("本版结构构件需要单直线草图");
    using(var picker=new OpenFileDialog{Title="选择焊件型材："+(string)data["profile"],Filter="SolidWorks 焊件轮廓|*.sldlfp"}){
     if(picker.ShowDialog(owner)!=DialogResult.OK)throw new OperationCanceledException("已取消选择型材");
     bool weldment=false;for(Feature f=doc.IFirstFeature();f!=null;f=f.GetNextFeature() as Feature)if(f.GetTypeName2()=="WeldmentFeature")weldment=true;
     if(!weldment&&fm.InsertWeldmentFeature()==null)throw new InvalidOperationException("无法初始化焊件");
     var group=fm.CreateStructuralMemberGroup();group.Segments=new object[]{segments[0]};
     result=fm.InsertStructuralWeldment4(picker.FileName,0,false,new object[]{group});
    }
   }
  }
  if(result==null)throw new InvalidOperationException("SolidWorks 无法建立 "+op);
  bool warning;if(result.GetErrorCode2(out warning)!=0&&!warning)throw new InvalidOperationException("新增特征出现重建错误");
  result.Name="追加_"+Guid.NewGuid().ToString("N").Substring(0,8);return result.Name;
 }
}
}
