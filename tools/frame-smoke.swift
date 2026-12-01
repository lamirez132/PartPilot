import AppKit
import WebKit

// Drive the actual preview UI with reproducible model replies and real local geometry.
let resources = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
typealias Object = [String: Any]
func json(_ value: Any) -> String {
    String(decoding: try! JSONSerialization.data(withJSONObject: value), as: UTF8.self)
}
func rectangle(_ op: String, _ x: Int, _ y: Int, _ w: Int, _ h: Int, _ z: Int, _ depth: Int) -> Object {
    ["op": op, "profile":"polygon", "label": op=="cut" ? "内窗口" : "矩形拉伸", "plane":"XY", "start":z, "depth":depth, "diameter":NSNull(), "points":[[x,y],[x+w,y],[x+w,y+h],[x,y+h]]]
}
final class Probe:NSObject,WKScriptMessageHandlerWithReply {
    var web:WKWebView!, window:NSWindow!, round=0, stored="", saved=0
    func start() {
        let c=WKWebViewConfiguration()
        c.userContentController.addScriptMessageHandler(self,contentWorld:.page,name:"app")
        web=WKWebView(frame:NSRect(x:0,y:0,width:1100,height:750),configuration:c)
        window=NSWindow(contentRect:web.frame,styleMask:[.titled],backing:.buffered,defer:false)
        window.contentView=web;window.orderBack(nil)
        web.loadFileURL(resources.appendingPathComponent("index.html"),allowingReadAccessTo:resources)
        DispatchQueue.main.asyncAfter(deadline:.now()+100){print("timeout");exit(1)}
    }
    func userContentController(_ u: WKUserContentController,didReceive m: WKScriptMessage,replyHandler reply:@escaping(Any?,String?)->Void) {
        let a=m.body as! Object
        switch a["cmd"] as! String {
        case "ready":
            reply("",nil);web.evaluateJavaScript("window.__shaftTest="+(CommandLine.arguments.count>3 ? "true":"false")+";"+(#"""
            void (async()=>{
              const el=id=>document.getElementById(id),tick=()=>new Promise(r=>setTimeout(r,50));
              const check=(v,m)=>{if(!v)throw Error(m)};
              async function click(id){el(id).click();await tick();for(let i=0;el('analyze').disabled&&i<1200;i++)await tick();check(!el('analyze').disabled,'busy timeout')}
              async function send(s){el('prompt').value=s;await click('analyze')}
              const vol=()=>el('measure').textContent;
              if(window.__shaftTest){
                await send('按测试样件的尺寸和特征建立零件');check(!el('export').disabled,'样件生成失败 '+el('chat').textContent);
              }else{
              await send('做矩形底框，外形200×120，边宽10，高8，中间贯通');check(vol().includes('48000.000'),'底框 '+vol());
              await send('四角各加一根实心立柱');check(vol().includes('48000.000')&&el('chat').textContent.includes('多高'),'追问时底框丢失');
              await click('project');await click('historyBtn');check(el('chat').textContent.includes('多高')&&vol().includes('48000.000'),'重开丢失待答问题');
              await send('四根都是10×10，高80，与外边齐平');check(vol().includes('80000.000')&&el('history').options.length===3,'立柱 '+vol());
              await send('再加一根悬空的立柱');check(vol().includes('80000.000')&&el('chat').textContent.includes('本步未生成'),'失败后旧预览丢失');
              await click('undo');check(vol().includes('48000.000'),'退回版本出错');
              await send('只加一根10×10高40的柱子');check(vol().includes('52000.000'),'分支 '+vol());
              }
              await click('export');await window.webkit.messageHandlers.app.postMessage({cmd:'done'});
            })().catch(e=>window.webkit.messageHandlers.app.postMessage({cmd:'fail',message:e.message,detail:document.getElementById('status').textContent}));
            """#),completionHandler:nil)
        case "persist": stored=a["data"] as! String;reply("",nil)
        case "open":reply(stored,nil)
        case "ai":
            round+=1
            if CommandLine.arguments.count>3{
                let steps=try! JSONSerialization.jsonObject(with:Data(contentsOf:URL(fileURLWithPath:CommandLine.arguments[3])))
                let title=(steps as? [Object])?.first?["label"] as? String ?? "建模试件"
                let a:Object=["mode":"replace","features":steps,"status":"ready","note":title,"name":title]
                reply(json(["text":json(a),"provider":"Codex","calls":round,"limit":30]),nil);return
            }
            let ctx=try! JSONSerialization.jsonObject(with:Data((a["context"] as! String).utf8)) as! Object
            let count=((ctx["currentPlan"] as? Object)?["features"] as? [Object])?.count ?? 0
            precondition(count == [0,2,2,6,2][round-1])
            let posts=[(0,0),(190,0),(0,110),(190,110)].map{rectangle("add",$0.0,$0.1,10,10,8,80)}
            let steps=[[rectangle("add",0,0,200,120,0,8),rectangle("cut",10,10,180,100,0,8)],[],posts,[rectangle("add",500,500,10,10,8,80)],[rectangle("add",0,0,10,10,8,40)]][round-1]
            let a:Object=["mode":round>2 ? "append":"replace","features":steps,"status":round==2 ? "question":"ready","note":round==2 ? "立柱多高，截面多大？":"更新框架","name":"矩形框架"]
            reply(json(["text":json(a),"provider":"Codex","calls":round,"limit":30]),nil)
        case "save": saved+=1;let d=Data(base64Encoded:a["data"] as! String)!;try! d.write(to:URL(fileURLWithPath:CommandLine.arguments[2]));reply("",nil)
        case "done":precondition(saved==1 && round==(CommandLine.arguments.count>3 ? 1:5));print("Frame steps, clarification, reopening, failure recovery, undo, branching and export passed.");exit(0)
        case "fail":print(a);exit(1)
        default:reply("",nil)
        }
    }
}
let application=NSApplication.shared,probe=Probe();probe.start();application.run()
