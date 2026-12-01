using System;
using System.IO;
using System.Linq;
using Data=System.Collections.Generic.Dictionary<string,object>;
namespace PartPilot {
class Step {
 public string Label, Op, Plane, Profile;
 public int Count2=1,Direction2;public double Pitch2;
 public double Angle=360,End,TopDiameter,Thickness; public double[] TopCenter,AxisPoint;
 public double Start,Depth,Diameter,Volume;
 public double[][] Points,Bounds;
 static void Require(bool condition,string problem){if(!condition)throw new InvalidDataException(problem);}
 static double Number(object value,double limit){
  Require(value is int||value is long||value is decimal||value is double,"参数类型错误");
  double result=Convert.ToDouble(value);Require(Math.Abs(result)<=limit,"数值超出范围");return result;
 }
 internal static object[] Items(object value){
  var list=value as System.Collections.IList;
  return list==null?null:list.Cast<object>().ToArray();
 }
 static double[][] Coordinates(object data,int columns,int min,int max,double limit){
  var rows=Items(data);Require(rows!=null&&rows.Length>=min&&rows.Length<=max,"坐标数量错误");
  return rows.Select(row=>{var coords=Items(row);Require(coords!=null&&coords.Length==columns,"坐标维数错误");return coords.Select(v=>Number(v,limit)).ToArray();}).ToArray();
 }
 public static Step ForExisting(Data data){
  Require(new[]{"holeWizard","shell","chamfer","fillet"}.Contains(data["op"] as string),"旧件追加命令无效");
  return Parse(data,null,6);
 }
 public static Step Parse(Data data,Data check,int version){
  var s=new Step{Label=data["label"] as string,Op=data["op"] as string};
  Require(!String.IsNullOrWhiteSpace(s.Label)&&s.Label.Length<=80,"无效特征名称");
  if(s.Op=="linearPattern"||s.Op=="gridPattern"||s.Op=="mirror"||s.Op=="circularPattern"){
   Require(version>=4&&data["seed"] is int,"无效种子编号");s.Seed=(int)data["seed"];
   if(s.Op=="circularPattern"){
    Require(version>=6&&data["count"] is int,"圆周阵列需要 v6");s.Count=(int)data["count"];s.Direction=Array.IndexOf(new[]{"X","Y","Z"},data["direction"] as string);s.AxisPoint=Coordinates(new object[]{data["axisPoint"]},3,1,1,10000)[0];Require(s.Count>=2&&s.Count<=50&&s.Direction>=0,"阵列参数错误");
   }else if(s.Op=="linearPattern"||s.Op=="gridPattern"){
    Require(data["count"] is int,"实例数无效");s.Count=(int)data["count"];s.Pitch=Number(data["pitch"],10000);s.Direction=Array.IndexOf(new[]{"X","Y","Z"},data["direction"] as string);
    Require(s.Count>=2&&s.Count<=50&&Math.Abs(s.Pitch)>=.01&&s.Direction>=0,"阵列参数无效");
    if(s.Op=="gridPattern"){
     Require(version>=6&&data["count2"] is int,"二维阵列需要 v6");s.Count2=(int)data["count2"];s.Pitch2=Number(data["pitch2"],10000);s.Direction2=Array.IndexOf(new[]{"X","Y","Z"},data["direction2"] as string);
     Require(s.Count2>=2&&s.Count2<=100/s.Count&&s.Direction2>=0&&s.Direction2!=s.Direction&&Math.Abs(s.Pitch2)>=.01,"第二方向无效");
    }
   }else{s.Plane=data["plane"] as string;s.Start=Number(data["start"],10000);Require(new[]{"XY","YZ","ZX"}.Contains(s.Plane),"镜像面无效");}
  }else if(s.Op=="fillet"||s.Op=="chamfer"){
   Require(version>=3,"边特征要求格式 v3");s.Size=Number(data["size"],10000);
   Require(s.Size>=.01,"倒角或圆角过小");s.Anchors=Coordinates(data["anchors"],3,1,64,10000);
  }else{
   s.Plane=data["plane"] as string;Require(new[]{"XY","YZ","ZX"}.Contains(s.Plane),"未知基准面");
   s.Start=Number(data["start"],10000);
   if(s.Op=="bentSheet"){
    Require(version>=7,"折弯基体需要 v7");s.Depth=Number(data["width"],10000);s.Thickness=Number(data["thickness"],10000);s.Size=Number(data["innerRadius"],10000);
    Require(Math.Min(s.Depth,Math.Min(s.Size,s.Thickness))>=.01&&Math.Abs(s.Start+s.Depth)<=10000,"板厚、宽度或内弯半径无效");s.Points=Coordinates(data["points"],2,3,24,10000);
   }else if(s.Op=="sweep"||s.Op=="sheetBase"){
    Require(version>=6,"需要 v6");bool sheet=s.Op=="sheetBase";s.Points=Coordinates(data["points"],2,sheet?3:2,64,10000);
    if(sheet)s.Depth=Number(data["depth"],10000);else s.Diameter=Number(data["diameter"],10000);
    Require((sheet?s.Depth:s.Diameter)>=.01,"扫描直径或板厚无效");
   }else if(s.Op=="shell"){
    Require(version>=6&&data["facePoint"]!=null,"抽壳需要开口面");s.Thickness=Number(data["thickness"],10000);Require(s.Thickness>=.01,"壁厚无效");
   }else if(s.Op=="loft"){
    Require(version>=6,"放样需要 v6");s.End=Number(data["end"],10000);s.Diameter=Number(data["diameter"],10000);s.TopDiameter=Number(data["topDiameter"],10000);
    s.Points=Coordinates(new object[]{data["center"]},2,1,1,10000);s.TopCenter=Coordinates(new object[]{data["topCenter"]},2,1,1,10000)[0];
    Require(Math.Min(s.Diameter,s.TopDiameter)>=.01&&Math.Abs(s.Start-s.End)>=.01,"放样截面无效");
   }else if(s.Op=="holeWizard"){
    Require(version>=5 && data["facePoint"]!=null,"孔向导需要 v5 和支撑面");
    s.HoleType=data["holeType"] as string;s.Fastener=data["size"] as string;
    Require(new[]{"bottomTap","counterbore","countersink"}.Contains(s.HoleType)&&s.Fastener!=null&&s.Fastener.Length<=32&&System.Text.RegularExpressions.Regex.IsMatch(s.Fastener,@"^M[0-9]+(?:[.][0-9]+)?(?: *[xX×] *[0-9]+(?:[.][0-9]+)?)?$"),"无效 GB 孔型或规格");
    s.Points=Coordinates(new object[]{data["center"]},2,1,1,10000);s.Through=(bool)data["through"];
    Func<string,bool,double> length=(key,used)=>{if(!used){Require(data[key]==null,"多余参数 "+key);return 0;}double v=Number(data[key],10000);Require(v>=.01,"尺寸无效 "+key);return v;};
    bool tap=s.HoleType=="bottomTap",cone=s.HoleType=="countersink";
    s.Diameter=length("diameter",true);s.Depth=length("depth",!s.Through);s.ThreadDepth=length("threadDepth",tap);
    s.HeadDiameter=length("headDiameter",!tap);s.HeadAngle=length("headAngle",cone);s.HeadDepth=length("headDepth",s.HoleType=="counterbore");
    Require(tap?(!s.Through&&s.ThreadDepth<=s.Depth):(s.HeadDiameter>s.Diameter&&s.HeadAngle<180&&(s.Through||(cone?(s.HeadDiameter-s.Diameter)/2/Math.Tan(s.HeadAngle*Math.PI/360):s.HeadDepth)<s.Depth)),"孔尺寸不符");
   }else if(s.Op=="revolve"||s.Op=="revolveCut"){
    object angle;if(data.TryGetValue("angle",out angle)&&angle!=null){s.Angle=Number(angle,360);Require(version>=6&&s.Angle>0,"旋转角度无效");}
    Require(version>=3,"旋转特征要求格式 v3");s.AxisLine=Coordinates(data["axis"],2,2,2,10000);s.Points=Coordinates(data["points"],2,3,64,10000);
    var a=s.AxisLine[0];var b=s.AxisLine[1];double dx=b[0]-a[0],dy=b[1]-a[1],len=Math.Sqrt(dx*dx+dy*dy);Require(len>=.01,"旋转轴过短");
    var side=s.Points.Select(pt=>(dx*(pt[1]-a[1])-dy*(pt[0]-a[0]))/len).ToArray();Require(side.Min()>=-1e-7||side.Max()<=1e-7,"旋转轮廓跨轴");
   }else{
    Require(s.Op=="add"||s.Op=="cut","未知操作");s.Profile=data["profile"] as string;
    s.Depth=Number(data["depth"],10000);Require((version>=4?Math.Abs(s.Depth):s.Depth)>=.01&&Math.Abs(s.Start+s.Depth)<=10000,"拉伸范围无效");
    if(s.Profile=="circle"){s.Diameter=Number(data["diameter"],10000);Require(s.Diameter>=.01,"圆的直径无效");s.Points=Coordinates(data["points"],2,1,1,10000);}
    else{Require(s.Profile=="polygon"&&data["diameter"]==null,"未知轮廓");s.Points=Coordinates(data["points"],2,3,64,10000);}
   }
  }
  object fp;if(data.TryGetValue("facePoint",out fp)&&fp!=null){Require(version>=4,"指定实体面需要 v4");s.FacePoint=Coordinates(new object[]{fp},3,1,1,10000)[0];Require(Math.Abs(s.Start-s.FacePoint[s.Axis])<=.001,"所选面高度不符");}
  if(check==null)return s;
  if(version>=4)s.Center=Coordinates(new object[]{check["center"]},3,1,1,20000)[0];
  s.Volume=Number(check["volume"],1e14);Require(s.Volume>0,"体积无效");
  s.Bounds=Coordinates(check["bounds"],3,2,2,20000);return s;
 }
 public string HoleType,Fastener; public bool Through; public double ThreadDepth,HeadDiameter,HeadDepth,HeadAngle;
 public double[][] AxisLine,Anchors;
 public double Size,Pitch;public int Seed,Count,Direction;public double[] FacePoint,Center;
 public int Axis {get{return Plane=="XY"?2:Plane=="YZ"?0:1;}}
 public double[] World(double[] uv){return Plane=="XY"?new[]{uv[0],uv[1],Start}:Plane=="YZ"?new[]{Start,uv[0],uv[1]}:new[]{uv[1],Start,uv[0]};}
}
}
