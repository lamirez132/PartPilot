using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
namespace PartPilot {
class Window:Form {
 TextBox job=new TextBox(),template=new TextBox(),folder=new TextBox(),log=new TextBox();
 Button run=new Button(),stop=new Button();
 volatile bool cancel;bool busy;
 public Window(){
  Text="零件建模助手 0.15 · SolidWorks 2021";ClientSize=new Size(910,500);MinimumSize=new Size(840,420);Font=new Font("Microsoft YaHei UI",10);
  var table=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=6,Padding=new Padding(16)};Controls.Add(table);
  table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,100));table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,85));
  Row(table,0,"建模任务",job,"任务包|*.partjob");Row(table,1,"零件模板",template,"零件模板|*.prtdot");Row(table,2,"输出文件夹",folder,null);
  var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true};table.Controls.Add(buttons,0,3);table.SetColumnSpan(buttons,3);
  var inspect=new Button{Text="检查任务包",AutoSize=true};buttons.Controls.Add(inspect);
  inspect.Click+=(s,e)=>{try{var j=Job.Load(job.Text);Write("任务包检查通过 · 格式 v"+j.FormatVersion+" · mm · "+Path.GetFileName(job.Text));}catch(Exception ex){Write("任务包检查失败 · "+ex.Message);}};
  run.Text="生成 SLDPRT";run.AutoSize=true;stop.Text="取消";stop.Enabled=false;buttons.Controls.Add(run);buttons.Controls.Add(stop);
  var openFolder=new Button{Text="打开输出目录",AutoSize=true};buttons.Controls.Add(openFolder);openFolder.Click+=(s,e)=>{if(Directory.Exists(folder.Text))System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.GetFullPath(folder.Text)){UseShellExecute=true});};
  var exportLog=new Button{Text="导出日志",AutoSize=true};buttons.Controls.Add(exportLog);exportLog.Click+=(s,e)=>{using(var d=new SaveFileDialog{Filter="文本日志|*.txt",FileName="PartPilot-log.txt"})if(d.ShowDialog()==DialogResult.OK){try{File.WriteAllText(d.FileName,log.Text,System.Text.Encoding.UTF8);}catch(Exception ex){Write(ex.Message);}}};
  var edit=new Button{Text="修改已有零件",AutoSize=true};buttons.Controls.Add(edit);edit.Click+=(s,e)=>{if(busy)return;try{ExistingPart.Run(this,Write);}catch(Exception ex){Write("修改未完成 · "+ex.Message);}};
  foreach(var mode in new[]{"index","apply"}){var action=new Button{Text=mode=="index"?"导出尺寸清单":"执行 Mac 修改",AutoSize=true};buttons.Controls.Add(action);action.Click+=(s,e)=>{if(busy)return;try{ExistingPart.Run(this,Write,mode);}catch(Exception ex){Write("未完成 · "+ex.Message);}};}
  run.Click+=(s,e)=>Start();stop.Click+=(s,e)=>{cancel=true;Write("将在下一步停止");};
  log.Multiline=true;log.ReadOnly=true;log.ScrollBars=ScrollBars.Vertical;log.Dock=DockStyle.Fill;table.Controls.Add(log,0,4);table.SetColumnSpan(log,3);table.RowStyles.Add(new RowStyle(SizeType.Absolute,42));table.RowStyles.Add(new RowStyle(SizeType.Absolute,42));table.RowStyles.Add(new RowStyle(SizeType.Absolute,42));table.RowStyles.Add(new RowStyle(SizeType.Absolute,86));table.RowStyles.Add(new RowStyle(SizeType.Percent,100));
  FormClosing+=(s,e)=>{if(busy){cancel=true;e.Cancel=true;Write("等待当前建模步骤结束");}};
  Write("Windows 助手 0.15 · 支持任务格式 v1 至 v7。选择 .partjob 后可先点“检查任务包”。");
 }
 void Row(TableLayoutPanel t,int i,string name,TextBox box,string filter){t.Controls.Add(new Label{Text=name,AutoSize=true,Anchor=AnchorStyles.Left},0,i);box.Dock=DockStyle.Fill;t.Controls.Add(box,1,i);var b=new Button{Text="选择…",Dock=DockStyle.Top};t.Controls.Add(b,2,i);b.Click+=(s,e)=>{if(filter==null){using(var d=new FolderBrowserDialog())if(d.ShowDialog()==DialogResult.OK)box.Text=d.SelectedPath;}else{using(var d=new OpenFileDialog{Filter=filter})if(d.ShowDialog()==DialogResult.OK)box.Text=d.FileName;}};}
 void Write(string msg){if(InvokeRequired){BeginInvoke(new Action<string>(Write),msg);return;}log.AppendText(DateTime.Now.ToString("HH:mm:ss")+"  "+msg+Environment.NewLine);}
 void Start(){string input=job.Text,tmpl=template.Text,output=folder.Text;if(!File.Exists(input)||!File.Exists(tmpl)||!Path.GetExtension(tmpl).Equals(".prtdot",StringComparison.OrdinalIgnoreCase)||!Directory.Exists(output)){Write("请检查三个文件位置");return;}
  busy=true;cancel=false;run.Enabled=false;stop.Enabled=true;
  var thread=new Thread(()=>{using(var context=new ApplicationContext())using(var control=new Control()){control.CreateControl();var handle=control.Handle;control.BeginInvoke(new Action(()=>{try{var j=Job.Load(input);new Cad().Run(j,tmpl,output,Write,()=>{if(cancel)throw new OperationCanceledException("已取消");});}catch(Exception e){Write("未完成 · "+e.Message+" (0x"+e.HResult.ToString("X8")+")");}finally{BeginInvoke(new Action(()=>{busy=false;run.Enabled=true;stop.Enabled=false;}));context.ExitThread();}}));Application.Run(context);}});thread.SetApartmentState(ApartmentState.STA);thread.Start();
 }
 [STAThread] static void Main(){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new Window());}
}
}
