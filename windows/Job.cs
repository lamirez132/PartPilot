using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using Data=System.Collections.Generic.Dictionary<string,object>;
namespace PartPilot {
class Job {
 public static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
 public string Project,Revision,Kind,Hash;
 public double L,W,T,D,X,Y,Outer,Inner,Expected;
 public int FormatVersion;
 public int Holes;
 static int Version(Data data,string filename){
  object value;
  Check(data.TryGetValue("schemaVersion",out value),filename+" 缺少任务格式版本；请从 Mac 助手重新导出 .partjob。");
  Check(value is int,filename+" 的任务格式版本无效："+Convert.ToString(value));
  return (int)value;
 }
 public Step[] Steps;
 public static string Digest(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
 static void Check(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
 static double Num(Data p,string key){object v=p[key];Check(v is int || v is decimal || v is double || v is long,"尺寸必须为数字："+key);double d=Convert.ToDouble(v);Check(d>=.01 && d<=10000,"尺寸越界："+key);return d;}
 static Data Parse(byte[] b){return Json.Deserialize<Data>(System.Text.Encoding.UTF8.GetString(b));}
 public static Job Load(string file){
  var expected=new[]{"manifest.json","plan.json","geometry/model.step","preview/model.glb","reports/mac-check.json","requirements.md"};
  Check(new FileInfo(file).Length<=32000000,"任务包过大");
  var parts=new Dictionary<string,byte[]>(); long total=0;
  using(var z=ZipFile.OpenRead(file)){foreach(var e in z.Entries){Check(expected.Contains(e.FullName)&&!parts.ContainsKey(e.FullName),"任务包包含未知或重复文件");total+=e.Length;Check(total<=48000000,"解压大小超限");using(var s=e.Open())using(var m=new MemoryStream()){var buf=new byte[32768];int n;while((n=s.Read(buf,0,buf.Length))>0){Check(m.Length+n<=e.Length,"文件长度异常");m.Write(buf,0,n);}parts.Add(e.FullName,m.ToArray());}}}
  Check(parts.Count==expected.Length,"任务包文件不完整");var mft=Parse(parts["manifest.json"]);var h=(Data)mft["hashes"];
  foreach(var k in expected.Skip(1))Check((string)h[k]==Digest(parts[k]),"文件校验失败："+k);
  var plan=Parse(parts["plan.json"]);int version=Version(plan,"plan.json"),manifestVersion=Version(mft,"manifest.json");
  Check(version==manifestVersion,"任务包内版本不一致：清单 v"+manifestVersion+"，建模计划 v"+version+"。请从 Mac 重新导出。");
  Check(version>=1&&version<=7,"任务格式 v"+version+" 超出 Windows 助手 0.15 支持范围（v1 至 v7）。请使用与导出端配套的 Windows 助手。");
  object units;plan.TryGetValue("units",out units);
  Check(Equals(units,"mm"),"任务单位为 "+(units??"未指定")+"，当前支持毫米 mm。");
  var j=new Job{FormatVersion=version,Project=(string)plan["project"],Revision=(string)plan["revision"],Hash=Digest(parts["plan.json"])};
  Guid id;Check(Guid.TryParse(j.Project,out id)&&Guid.TryParse(j.Revision,out id)&&Equals(mft["project"],j.Project)&&Equals(mft["revision"],j.Revision),"任务标识不一致");
  var p=(Data)plan["parameters"];j.Kind=(string)p["kind"];if(version>=2){
   Check(j.Kind=="free"&&p.Count==3,"未知建模计划");var steps=Step.Items(p["features"]);var metrics=Step.Items(plan["measurements"]);
   Check(steps!=null&&metrics!=null&&steps.Length>=1&&steps.Length<=40&&metrics.Length==steps.Length,"特征数量与校验数据不一致");
   j.Steps=steps.Select((f,i)=>Step.Parse((Data)f,(Data)metrics[i],version)).ToArray();
   for(int i=0;i<j.Steps.Length;i++){var t=j.Steps[i];if(t.Op=="linearPattern"||t.Op=="gridPattern"||t.Op=="mirror"||t.Op=="circularPattern")Check(t.Seed>=2&&t.Seed<=i&&(new[]{"add","cut"}.Contains(j.Steps[t.Seed-1].Op)||version>=6&&j.Steps[t.Seed-1].Op=="holeWizard"),"无效阵列或镜像种子");}
   Check(j.Steps[0].Op=="add"||j.Steps[0].Op=="revolve"||j.Steps[0].Op=="loft"||j.Steps[0].Op=="bentSheet"||j.Steps[0].Op=="sheetBase"||j.Steps[0].Op=="sweep","第一步必须创建实体");j.Expected=j.Steps.Last().Volume;
   Check(j.Matches(Convert.ToDouble(plan["expectedVolume"])),"最终体积不一致");return j;
  }
  j.L=Num(p,"length");
  if(j.Kind=="plate"){Check(p.Count==8,"未知板件参数");j.W=Num(p,"width");j.T=Num(p,"thickness");Check(Equals(p["holes"],0)||Equals(p["holes"],4),"不支持的孔数");j.Holes=(int)p["holes"];j.X=Num(p,"marginX");j.Y=Num(p,"marginY");j.D=Num(p,"diameter");
   Check(j.Holes==0||(Math.Min(j.X,j.Y)>j.D/2 && j.L-2*j.X>j.D && j.W-2*j.Y>j.D),"孔越界或重叠");
   j.Expected=(j.W*j.L-j.Holes*Math.PI*j.D*j.D/4)*j.T;
  }else{Check(j.Kind=="sleeve" && p.Count==4,"未知零件类型或特征");j.Inner=Num(p,"inner");j.Outer=Num(p,"outer");Check(j.Outer>j.Inner,"外径必须大于内径");j.Expected=Math.PI*(j.Outer*j.Outer-j.Inner*j.Inner)*j.L/4;}
  Check(j.Matches(Convert.ToDouble(plan["expectedVolume"])),"参考体积不一致");return j;
 }
 public bool Matches(double v){return Math.Abs(v-Expected)<=Math.Max(.001,.0001*Expected);}
}
}
