import Foundation
import CFNetwork

/// Use the installed client's login and keep this request in a private temporary directory.
final class LocalCodex {
    static var executable: URL? {
        let paths = ["/Applications/ChatGPT.app/Contents/Resources/codex-cli/CodexCLI.app/Contents/MacOS/codex",
                     "/Applications/Codex.app/Contents/Resources/codex","/opt/homebrew/bin/codex","/usr/local/bin/codex"]
        return paths.first(where: FileManager.default.isExecutableFile(atPath:)).map { URL(fileURLWithPath:$0) }
    }
    private var active: Process?
    func cancel() { if let p=active,p.isRunning { p.terminate() } }
    func start(executable:URL, schema:URL, prompt:String, images:[String], completion:@escaping(Result<String,Error>)->Void)throws {
        guard active == nil else {throw Problem("模型仍在处理上一条描述")}
        let fm=FileManager.default,dir=fm.temporaryDirectory.appendingPathComponent(UUID().uuidString,isDirectory:true)
        try fm.createDirectory(at:dir,withIntermediateDirectories:false,attributes:[.posixPermissions:0o700])
        do {
            let out=dir.appendingPathComponent("answer.json"),input=dir.appendingPathComponent("request.txt")
            try Data(prompt.utf8).write(to:input)
            let process=Process()
            var args=["-a","never","exec","--ignore-user-config","--ignore-rules","--ephemeral","--skip-git-repo-check","--sandbox","read-only","--disable","shell_tool","--disable","unified_exec","--disable","apps","-c","web_search=\"disabled\"","-C",dir.path,"--output-schema",schema.path,"-o",out.path]
            for (i,image) in images.enumerated() {
                let pieces=image.split(separator:",",maxSplits:1)
                guard i<3,pieces.count==2,["data:image/png;base64","data:image/jpeg;base64"].contains(String(pieces[0])),let data=Data(base64Encoded:String(pieces[1])),data.count<=5*1024*1024 else {throw Problem("参考图格式或大小超出范围")}
                let url=dir.appendingPathComponent("image-\(i)."+(pieces[0].contains("png") ? "png":"jpg"))
                try data.write(to:url);args += ["-i",url.path]
            }
            process.executableURL=executable;process.arguments=args+["-"];process.currentDirectoryURL=dir
            var env=ProcessInfo.processInfo.environment
            // Command-line HTTP clients may not inherit the macOS network service proxy.
            if env["HTTPS_PROXY"] == nil && env["https_proxy"] == nil,
               let settings=CFNetworkCopySystemProxySettings()?.takeRetainedValue(),
               let proxies=CFNetworkCopyProxiesForURL(URL(string:"https://chatgpt.com")! as CFURL,settings).takeRetainedValue() as? [[String:Any]],
               let proxy=proxies.first,let kind=proxy[kCFProxyTypeKey as String] as? String,
               [kCFProxyTypeHTTP as String,kCFProxyTypeHTTPS as String].contains(kind),
               let host=proxy[kCFProxyHostNameKey as String] as? String,let port=proxy[kCFProxyPortNumberKey as String] as? Int {
                var address=URLComponents();address.scheme="http";address.host=host;address.port=port
                if let url=address.url {env["HTTPS_PROXY"]=url.absoluteString}
            }
            process.environment=env
            process.standardInput=try FileHandle(forReadingFrom:input);process.standardOutput=FileHandle.nullDevice
            let diagnostics=dir.appendingPathComponent("network.log")
            fm.createFile(atPath:diagnostics.path,contents:nil,attributes:[.posixPermissions:0o600])
            process.standardError=try FileHandle(forWritingTo:diagnostics)
            process.terminationHandler={ p in DispatchQueue.main.async {
                defer { try? fm.removeItem(at:dir) }
                self.active=nil
                do {
                    guard p.terminationStatus==0 else {
                        let log=(try? String(contentsOf:diagnostics,encoding:.utf8))?.lowercased() ?? ""
                        let hint:String
                        if log.contains("401") || log.contains("unauthorized"){hint="请在 Codex 中重新登录"}
                        else if log.contains("429") || log.contains("usage limit"){hint="请检查账户使用额度"}
                        else if log.contains("schema"){hint="请检查模型输出格式和客户端版本"}
                        else if log.contains("not supported") || log.contains("not found"){hint="请检查 Codex 客户端或模型可用性"}
                        else{hint="请检查 Codex 网络连接或系统代理"}
                        throw Problem("Codex 调用未完成（\(p.terminationStatus)）。"+hint)
                    }
                    completion(.success(try String(contentsOf:out,encoding:.utf8)))
                } catch {completion(.failure(error))}
            }}
            try process.run();active=process
            DispatchQueue.main.asyncAfter(deadline:.now()+150){[weak self,weak process] in
                if let p=process,self?.active === p,p.isRunning {p.terminate()}
            }
        } catch {try? fm.removeItem(at:dir);throw error}
    }
}
