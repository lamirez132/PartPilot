using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;

namespace PartPilot {
class ExistingPart {
 class Item {
  public string Owner,Key; public double Value,Scale;
  public string Unit {get{return Scale==1000?"mm":"°";}}
  public override string ToString(){return Owner+"    "+Key+"    "+Value.ToString("0.######")+" "+Unit;}
 }
 static List<Item> Read(ModelDoc2 doc){
  var items=new List<Item>();var visited=new HashSet<string>();
  Action<Feature,string> scan=null;
  scan=(f,parent)=>{
   if(!visited.Add(f.Name)||f.IsSuppressed())return;
   string owner=parent+f.Name;
   for(var disp=f.GetFirstDisplayDimension() as DisplayDimension;disp!=null;disp=f.GetNextDisplayDimension(disp) as DisplayDimension){
    var dim=disp.GetDimension2(0);if(dim==null||dim.ReadOnly||dim.DrivenState==1)continue;
    int type=dim.GetType();if(type!=0&&type!=1)continue;
    string key=string.Join("@",dim.FullName.Split('@').Take(2));if(items.Any(x=>x.Key==key))continue;
    double scale=type==0?1000:180/Math.PI;
    items.Add(new Item{Owner=owner,Key=key,Value=dim.SystemValue*scale,Scale=scale});
   }
   for(var child=f.GetFirstSubFeature() as Feature;child!=null;child=child.GetNextSubFeature() as Feature)scan(child,owner+" / ");
  };
  for(Feature f=doc.IFirstFeature();f!=null;f=f.GetNextFeature() as Feature)scan(f,"");
  return items;
 }
 static ModelDoc2 Open(SldWorks sw,string path){
  int errors=0,warnings=0;var doc=sw.OpenDoc6(path,1,1,"",ref errors,ref warnings);
  if(doc==null||errors!=0||!String.Equals(doc.GetPathName(),path,StringComparison.OrdinalIgnoreCase))throw new IOException("无法打开工作副本，错误码 "+errors);
  return doc;
 }
 public static void Run(IWin32Window owner,Action<string> log,string mode="manual"){
  string source,folder;
  using(var d=new OpenFileDialog{Filter="SolidWorks 零件|*.sldprt"}){if(d.ShowDialog(owner)!=DialogResult.OK)return;source=d.FileName;}
  using(var d=new FolderBrowserDialog{Description="选择修改版零件的输出目录",SelectedPath=Path.GetDirectoryName(source)}){if(d.ShowDialog(owner)!=DialogResult.OK)return;folder=d.SelectedPath;}
  var sw=(SldWorks)Marshal.GetActiveObject("SldWorks.Application");if(!sw.RevisionNumber().StartsWith("29."))throw new Exception("请启动 SolidWorks 2021");
  var path=Path.Combine(folder,Path.GetFileNameWithoutExtension(source)+"_修改_"+Guid.NewGuid().ToString("N").Substring(0,10)+".sldprt");
  File.Copy(source,path,false);ModelDoc2 doc=null;bool keep=false;
  try{
   File.SetAttributes(path,File.GetAttributes(path)&~FileAttributes.ReadOnly);doc=Open(sw,path);
   var items=mode=="apply"?new List<Item>():Read(doc);if(mode!="apply"&&items.Count==0)throw new Exception("当前配置没有可编辑的长度或角度尺寸。");
   string hash;using(var stream=File.OpenRead(path))using(var sha=System.Security.Cryptography.SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
   string configuration=doc.ConfigurationManager.ActiveConfiguration.Name;
   Item selected=null;double value=0;string request=null,verifyFeature=null;bool suppressed=false;
   if(mode=="index"){
    using(var d=new SaveFileDialog{Filter="零件尺寸清单|*.partindex",FileName=Path.GetFileNameWithoutExtension(source)+".partindex"}){
     if(d.ShowDialog(owner)==DialogResult.OK){File.WriteAllText(d.FileName,Job.Json.Serialize(new{hash,configuration,items=items.Select(x=>new{x.Owner,x.Key,x.Value,x.Unit}).ToArray()}));log("已导出尺寸清单 "+d.FileName);}
    }return;
   }
   if(mode=="apply"){
    using(var d=new OpenFileDialog{Filter="Mac 修改任务|*.partedit"}){
     if(d.ShowDialog(owner)!=DialogResult.OK)return;
     var edit=Job.Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(d.FileName));
     if(!Equals(edit["hash"],hash))throw new Exception("源零件与 Mac 导入的文件不一致");
     if(edit.ContainsKey("feature")){
      var data=(Dictionary<string,object>)edit["feature"];
      verifyFeature=NativeEdit.Supports(data)?NativeEdit.Apply(doc,data,owner):new Cad().Append(doc,Step.ForExisting(data),log);
     }
     else if(edit.ContainsKey("request")){request=edit["request"] as string;if(String.IsNullOrWhiteSpace(request)||request.Length>4000)throw new Exception("修改描述无效");}
     else {items=Read(doc);if(!Equals(edit["configuration"],configuration))throw new Exception("源文件或配置与 Mac 修改任务不同");
     selected=items.Single(x=>Equals(x.Key,edit["key"]));value=Convert.ToDouble(edit["value"]);
     if(double.IsInfinity(value)||double.IsNaN(value)||Math.Abs(selected.Value-Convert.ToDouble(edit["old"]))>.00001)throw new Exception("尺寸值无效或已改变");}
    }
   }
   if(request!=null){
    var state=Regex.Match(request,@"^(压缩特征|解除压缩特征)[：:]([^\r\n]+)$");
    if(state.Success){
     verifyFeature=state.Groups[2].Value.Trim();suppressed=state.Groups[1].Value=="压缩特征";
     var f=((PartDoc)doc).FeatureByName(verifyFeature);if(f==null)throw new Exception("找不到指定特征："+verifyFeature);
     if(!((Feature)f).SetSuppression2(suppressed?0:1,1,null)||f.IsSuppressed()!=suppressed)throw new Exception("更改特征压缩状态失败");
    }
   }
   string verifyConfig=null;
   if(request!=null&&Regex.IsMatch(request,@"^新建配置[：:]")){
    verifyConfig=request.Substring(5).Trim();
    if(verifyConfig.Length==0||verifyConfig.Length>80||doc.GetConfigurationByName(verifyConfig)!=null||doc.AddConfiguration3(verifyConfig,"","",0)==null||!doc.ShowConfiguration2(verifyConfig))throw new Exception("无法创建新配置");
   }
   if(mode=="apply"&&items.Count==0&&selected==null&&verifyFeature==null&&verifyConfig==null)items=Read(doc);
   if(selected==null&&verifyFeature==null&&verifyConfig==null)using(var form=new Form{Text="修改已有零件 · "+doc.ConfigurationManager.ActiveConfiguration.Name,Width=760,Height=480,StartPosition=FormStartPosition.CenterParent}){
    var prompt=new TextBox{Dock=DockStyle.Top};var list=new ListBox{Dock=DockStyle.Fill,HorizontalScrollbar=true};
    var help=new Label{Text="例如：把拉伸1从 10 mm 改为 14 mm。查找后核对并选中尺寸。",Dock=DockStyle.Top,Height=28};
    var buttons=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=46};var find=new Button{Text="查找尺寸"};var save=new Button{Text="生成修改版",AutoSize=true};
    buttons.Controls.Add(find);buttons.Controls.Add(save);form.Controls.Add(list);form.Controls.Add(prompt);form.Controls.Add(help);form.Controls.Add(buttons);
    foreach(var it in items)list.Items.Add(it);
    string unit="";
    Action search=()=>{
     save.Enabled=false;list.Items.Clear();var match=Regex.Match(prompt.Text,@"(?:改为|改成|改到|改至|调整为|设为|设置为)\s*([-+]?\d+(?:\.\d+)?)\s*(毫米|mm|度|°)?\s*[。！]?\s*$",RegexOptions.IgnoreCase);
     if(!match.Success){help.Text="请输入一个目标值，例如“把草图1从20改为25毫米”。";return;}
     value=double.Parse(match.Groups[1].Value,CultureInfo.InvariantCulture);unit=match.Groups[2].Value;
     string query=prompt.Text.Substring(0,match.Index);
     var old=Regex.Match(query,@"从\s*([-+]?\d+(?:\.\d+)?)");var candidates=items.Where(x=>(!old.Success||Math.Abs(x.Value-double.Parse(old.Groups[1].Value,CultureInfo.InvariantCulture))<.00001)&&(unit==""||(unit=="度"||unit=="°")== (x.Scale!=1000))).ToList();
     var named=candidates.Where(x=>x.Owner.Split(new[]{" / "},StringSplitOptions.None).Any(n=>query.IndexOf(n,StringComparison.OrdinalIgnoreCase)>=0)||query.IndexOf(x.Key,StringComparison.OrdinalIgnoreCase)>=0).ToList();
     var ordinal=Regex.Match(query,@"第([一二三四五六七八九十]|[1-9]\d*)[个次道步]?\s*(拉伸|切除|圆角|倒角|草图)");
     if(ordinal.Success){
      var types=new Dictionary<string,string[]>{{"拉伸",new[]{"Boss","BossThin","BaseBody","Extrusion"}},{"切除",new[]{"Cut","CutThin"}},{"圆角",new[]{"Fillet","Round fillet corner"}},{"倒角",new[]{"Chamfer"}},{"草图",new[]{"ProfileFeature"}}};
      int n;if(!int.TryParse(ordinal.Groups[1].Value,out n))n="一二三四五六七八九十".IndexOf(ordinal.Groups[1].Value)+1;
      var featureNames=new List<string>();
      for(Feature f=doc.IFirstFeature();f!=null;f=f.GetNextFeature() as Feature)
       if(!f.IsSuppressed()&&types[ordinal.Groups[2].Value].Contains(f.GetTypeName2()))featureNames.Add(f.Name);
      named=n<=featureNames.Count?candidates.Where(x=>x.Owner.Split(new[]{" / "},StringSplitOptions.None).Contains(featureNames[n-1])).ToList():new List<Item>();
     }
     foreach(var it in named.Count>0||ordinal.Success?named:candidates)list.Items.Add(it);
     help.Text=(named.Count>0?"按名称匹配":"未匹配到特征名，请手动核对")+" · "+list.Items.Count+" 个候选，请选择要改为 "+value+" 的尺寸";
    };
    save.Enabled=false;prompt.TextChanged+=(s,e)=>{save.Enabled=false;list.Items.Clear();};find.Click+=(s,e)=>search();list.SelectedIndexChanged+=(s,e)=>save.Enabled=list.SelectedItem!=null&&prompt.Text.Length>0;
    save.Click+=(s,e)=>form.DialogResult=DialogResult.OK;
    if(request!=null){prompt.Text=request;search();if(list.Items.Count==1)list.SelectedIndex=0;}
    if(form.ShowDialog(owner)!=DialogResult.OK)return;
    selected=(Item)list.SelectedItem;
   }
   Dimension dim=null;
   if(selected!=null){dim=(Dimension)doc.Parameter(selected.Key);
    if(dim==null||dim.SetSystemValue3(value/selected.Scale,1,null)!=0||!doc.ForceRebuild3(false))throw new Exception("尺寸修改或重建失败，请检查尺寸约束");}
   else if(!doc.ForceRebuild3(false))throw new Exception("特征重建失败");
    for(Feature f=doc.IFirstFeature();f!=null;f=f.GetNextFeature() as Feature){bool warning;if(!f.IsSuppressed()&&f.GetErrorCode2(out warning)!=0&&!warning)throw new Exception("重建失败："+f.Name);}
    int errors=0,warnings=0;if(!doc.Save3(1,ref errors,ref warnings)||errors!=0)throw new IOException("保存失败 "+errors);
    sw.CloseDoc(doc.GetTitle());doc=null;doc=Open(sw,path);if(verifyConfig!=null){if(doc.GetConfigurationByName(verifyConfig)==null)throw new Exception("重开后缺少配置");keep=true;log("配置已验证 "+path);return;}if(verifyFeature!=null){var f=((PartDoc)doc).FeatureByName(verifyFeature);if(f==null||f.IsSuppressed()!=suppressed)throw new Exception("重开后特征状态不符");keep=true;log("已验证并保存 "+path);return;}dim=(Dimension)doc.Parameter(selected.Key);
    if(dim==null||Math.Abs(dim.SystemValue*selected.Scale-value)>.00001)throw new Exception("重开后的尺寸与目标不符");
    keep=true;log(selected.Key+"："+selected.Value+" → "+value+" "+selected.Unit+"，已保存 "+path);
  }finally{if(!keep){if(doc!=null)sw.CloseDoc(doc.GetTitle());File.Delete(path);}}
 }
}
}
