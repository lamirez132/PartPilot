import AppKit
import WebKit
let app=NSApplication.shared
let resources=URL(fileURLWithPath:CommandLine.arguments[1],isDirectory:true)
final class Probe:NSObject,WKScriptMessageHandlerWithReply,WKNavigationDelegate{
 var web:WKWebView!,window:NSWindow!,stage=0,aiCalls=0
 func start(){let c=WKWebViewConfiguration();c.userContentController.addScriptMessageHandler(self,contentWorld:.page,name:"app");web=WKWebView(frame:NSRect(x:0,y:0,width:1050,height:650),configuration:c);window=NSWindow(contentRect:web.frame,styleMask:[.titled],backing:.buffered,defer:false);window.contentView=web;window.orderBack(nil);web.loadFileURL(resources.appendingPathComponent("index.html"),allowingReadAccessTo:resources);DispatchQueue.main.asyncAfter(deadline:.now()+55){self.web.evaluateJavaScript("document.body.innerText"){v,e in print(v ?? "timeout",e ?? "");exit(1)}}}
 func run(_ js:String){web.evaluateJavaScript(js){_,e in if let e=e{print(e);exit(1)}}}
 func userContentController(_ u:WKUserContentController,didReceive msg:WKScriptMessage,replyHandler reply:@escaping(Any?,String?)->Void){let a=msg.body as! [String:Any];let cmd=a["cmd"] as! String
 if cmd=="ai"{
  aiCalls+=1;guard (a["images"] as? [String])?.count==1 else{print("图像没有传入模型请求");exit(1)}
  let ready=aiCalls==2
  var obj:[String:Any]=["status":ready ? "ready":"question","note":ready ? "检查 L 形角座和侧孔":"侧孔直径是多少？","name":"L形角座","features":[
   ["label":"L形截面拉伸","profile":"polygon","op":"add","plane":"XY","start":0,"depth":20,"points":[[0,0],[60,0],[60,10],[10,10],[10,40],[0,40]],"diameter":NSNull()] as [String:Any],
   ["label":"侧向孔","profile":"circle","op":"cut","plane":"YZ","start":0,"depth":10,"points":[[25,10]],"diameter":6] as [String:Any]]]
  if ready,CommandLine.arguments.count>3 {obj=try! JSONSerialization.jsonObject(with:Data(contentsOf:URL(fileURLWithPath:CommandLine.arguments[3]))) as! [String:Any];precondition(obj["status"] as? String=="ready")}
  func json(_ o:[String:Any])->String{String(data:try! JSONSerialization.data(withJSONObject:o),encoding:.utf8)!}
  reply(json(["text":json(obj),"tokens":88,"calls":aiCalls,"limit":30]),nil)
  if !ready{run("setTimeout(()=>{if(!document.getElementById('export').disabled){throw Error('不完整需求可以导出')};document.getElementById('prompt').value='侧孔直径 6 毫米';document.getElementById('analyze').click()},120)")}
  return
 };reply("",nil)
 if cmd=="ready"{run("if(!document.getElementById('design').hidden || document.getElementById('fields').children.length)throw Error('新项目不应预选形体');document.getElementById('sample').value='plate';document.getElementById('sample').dispatchEvent(new Event('change'))")}
 if cmd=="persist", let data=a["data"] as? String,let state=(try? JSONSerialization.jsonObject(with:Data(data.utf8))) as? [String:Any],let list=state["versions"] as? [[String:Any]],!list.isEmpty{run("let t=setInterval(()=>{if(!document.getElementById('export').disabled){clearInterval(t); document.getElementById('export').click()}},100)".replacingOccurrences(of:"let t=",with:"var t="))}
 if cmd=="save"{let d=Data(base64Encoded:a["data"] as! String)!;if stage==3 {try! d.write(to:URL(fileURLWithPath:CommandLine.arguments[2]).appendingPathComponent("angle-bracket.partjob"));print("图文输入、追问、参数确认及任务导出界面检查通过（模拟模型回复）");exit(0)}
 let name=["plate","plate-d8","sleeve"][stage];try! d.write(to:URL(fileURLWithPath:CommandLine.arguments[2]).appendingPathComponent(name+".partjob"));print("Verified",name,d.count);stage+=1;if stage==3{run("""
 document.getElementById('project').click();
 var fileInput=document.getElementById('files'),bag=new DataTransfer();
 bag.items.add(new File([Uint8Array.from(atob('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/aioAAAAASUVORK5CYII='),c=>c.charCodeAt(0))],'尺寸图.png',{type:'image/png'}));
 fileInput.files=bag.files;fileInput.dispatchEvent(new Event('change'));
 document.getElementById('prompt').value='做一个 L 形角座并从侧面钻孔';setTimeout(()=>document.getElementById('analyze').click(),200)
 """);return};if stage==1{run("document.getElementById('p_diameter').value=8; document.getElementById('p_diameter').dispatchEvent(new Event('input'));document.getElementById('apply').click()");return};run("document.getElementById('sample').value='sleeve';document.getElementById('sample').dispatchEvent(new Event('change'))")}
 }
}
let probe=Probe();probe.start();app.run()
