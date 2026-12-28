using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SwarmDesktop
{
    static class Data
    {
        internal static IDictionary<string, object> Map(object value)
        {
            return value as IDictionary<string, object> ?? new Dictionary<string, object>();
        }

        internal static object Get(IDictionary<string, object> data, string key)
        {
            object value;
            return data.TryGetValue(key, out value) ? value : null;
        }

        internal static string Text(IDictionary<string, object> data, string key, string fallback = "")
        {
            var value = Get(data, key);
            return value == null ? fallback : Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        internal static long? Number(IDictionary<string, object> data, string key)
        {
            long value;
            return long.TryParse(Text(data, key), out value) ? (long?)value : null;
        }

        internal static bool Flag(IDictionary<string, object> data, string key)
        {
            return object.Equals(Get(data, key), true);
        }

        internal static object[] List(IDictionary<string, object> data, string key)
        {
            return Get(data, key) as object[] ?? new object[0];
        }

        internal static DateTimeOffset? Time(IDictionary<string, object> data, string key)
        {
            DateTimeOffset value;
            return DateTimeOffset.TryParse(Text(data, key), out value) ? (DateTimeOffset?)value : null;
        }

        internal static bool Online(IDictionary<string, object> device)
        {
            var timestamp = Time(device, "lastAt");
            return timestamp.HasValue && (DateTimeOffset.UtcNow - timestamp.Value).TotalSeconds < 35;
        }
    }

    sealed class Runtime : IDisposable
    {
        readonly HttpClient http = new HttpClient(new HttpClientHandler { UseProxy = false });
        readonly HttpClient pairingHttp = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout=TimeSpan.FromSeconds(20) };
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 4000000 };
        readonly string root;
        readonly bool autoStart;
        DateTimeOffset lastLaunch;
        Process hub;
        readonly Dictionary<string, Process> workers = new Dictionary<string, Process>();

        internal Runtime(string workspace, bool autoStart)
        {
            root = Path.GetFullPath(workspace);
            this.autoStart = autoStart;
            http.Timeout = TimeSpan.FromSeconds(2.5);
        }

        internal string PairingPath { get { return Path.Combine(root, "Swarm-PC2.zip"); } }
        internal string Root { get { return root; } }
        string JoinedHostFile { get { return Path.Combine(root,".swarm","joined-host.dat"); } }
        Process joinedWorker;
        bool joinedPause;
        internal bool HasJoinedHost { get { return File.Exists(JoinedHostFile); } }
        internal bool JoinedWorkerRunning { get { return joinedWorker!=null&&!joinedWorker.HasExited&&!joinedPause; } }

        internal async Task JoinLan(string code,string driver,string slot,string codexProfile)
        {
            if(joinedWorker!=null&&!joinedWorker.HasExited)throw new InvalidOperationException(
                Ui.T("先停止当前执行端，等已领取的任务结束后再加入其他主机。","Stop the current worker and let it finish active tasks before joining another host."));
            var identity=driver=="codex"?await Identity(codexProfile,true):await ClientCheck(driver,slot);
            if(!Data.Flag(identity,"authenticated"))throw new InvalidOperationException(
                Ui.T("这个账号还没连上。先在这台电脑登录，再用连接码加入。","This account isn’t connected yet. Sign in on this PC, then try the code again."));
            var connection=await Codex("join-lan",null,null,json.Serialize(new{code,driver,loginKey=Data.Text(identity,"loginKey")}));
            connection["driver"]=driver;
            connection["slot"]=slot;
            connection["profile"]=codexProfile;
            Directory.CreateDirectory(Path.GetDirectoryName(JoinedHostFile));
            var bytes=Encoding.UTF8.GetBytes(json.Serialize(connection));
            var protectedData=System.Security.Cryptography.ProtectedData.Protect(bytes,null,System.Security.Cryptography.DataProtectionScope.CurrentUser);
            var staged=JoinedHostFile+".tmp";
            File.WriteAllBytes(staged,protectedData);
            if(File.Exists(JoinedHostFile))File.Replace(staged,JoinedHostFile,null);else File.Move(staged,JoinedHostFile);
            StartJoinedWorker();
        }

        internal void StartJoinedWorker()
        {
            if(!HasJoinedHost||joinedWorker!=null&&!joinedWorker.HasExited)return;
            var decrypted=System.Security.Cryptography.ProtectedData.Unprotect(File.ReadAllBytes(JoinedHostFile),null,
                System.Security.Cryptography.DataProtectionScope.CurrentUser);
            var profile=Data.Map(json.DeserializeObject(Encoding.UTF8.GetString(decrypted)));
            var id=Data.Text(profile,"id");
            var driver=Data.Text(profile,"driver","codex");
            var slot=Data.Text(profile,"slot","manager");
            if(!new[]{"codex","claude","cursor","agy","trae","deepseek","openai","compatible"}.Contains(driver)||
                !System.Text.RegularExpressions.Regex.IsMatch(slot,"^[a-z0-9-]{1,40}$"))
                throw new InvalidOperationException("无效的本机执行端配置");
            Uri url;
            var secret=Data.Text(profile,"key");
            if(!System.Text.RegularExpressions.Regex.IsMatch(id,"^pc-[a-f0-9-]{36}$")||
                !Uri.TryCreate(Data.Text(profile,"url"),UriKind.Absolute,out url)||url.Scheme!="https"||
                !System.Text.RegularExpressions.Regex.IsMatch(secret,"^[a-f0-9]{48}$"))throw new InvalidOperationException("无效的本机连接配置");
            var area=Path.Combine(root,".swarm","lan-worker",id);
            Directory.CreateDirectory(area);
            var trust=Path.Combine(area,"host.pem");
            File.WriteAllText(trust,Data.Text(profile,"cert"),new UTF8Encoding(false));
            var args=Quoted(Path.Combine(root,"cli.mjs"))+" worker --id "+id+" --url "+Quoted(url.AbsoluteUri)+
                " --driver "+driver+" --account "+Quoted(Providers.Name(driver))+" --desktop-session yes --viewer-port 4383";
            if(driver=="codex"){
                var selected=Data.Text(profile,"profile");
                var location=selected.Length==0?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"):Profile(selected);
                args+=" --codex "+Quoted(CodexBinary())+" --codex-home "+Quoted(location);
            }
            var start=new ProcessStartInfo("node.exe",args){
                WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true
            };
            foreach(var key in new[]{"OPENAI_API_KEY","DEEPSEEK_API_KEY","SWARM_API_KEY","SWARM_API_BASE"})start.EnvironmentVariables.Remove(key);
            if(Providers.Api(driver)){
                var config=Providers.Read(driver,slot);
                foreach(var pair in config)start.EnvironmentVariables[pair.Key]=pair.Value;
            }else if(driver!="codex")SetClient(start,driver,slot);
            start.EnvironmentVariables["SWARM_HOME"]=area;
            start.EnvironmentVariables["SWARM_JOINED_WORKER_KEY"]=secret;
            start.EnvironmentVariables["NODE_EXTRA_CA_CERTS"]=trust;
            joinedWorker=Process.Start(start);
            joinedPause=false;
        }

        internal void PauseJoinedWorker()
        {
            if(joinedWorker!=null&&!joinedWorker.HasExited&&!joinedPause){
                joinedPause=true;
                joinedWorker.StandardInput.Close();
            }
        }

        internal async Task<IDictionary<string, object>> Admin(string path, object payload)
        {
            var config = Data.Map(json.DeserializeObject(File.ReadAllText(Path.Combine(root, ".swarm", "access.json"))));
            using (var request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:4381" + path))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Data.Text(config, "admin"));
                request.Content = new StringContent(json.Serialize(payload), Encoding.UTF8, "application/json");
                using (var response = await (path=="/api/lan-invite"?pairingHttp:http).SendAsync(request))
                {
                    var result = Data.Map(json.DeserializeObject(await response.Content.ReadAsStringAsync()));
                    if (!response.IsSuccessStatusCode) throw new InvalidOperationException(Data.Text(result, "error", "操作未完成"));
                    return result;
                }
            }
        }

        internal Task<IDictionary<string, object>> Manager(string thread, string message = null, string profile = null)
        {
            return Codex(message == null ? "manager-history" : "manager-send", thread, profile, message);
        }

        internal Task<IDictionary<string, object>> Sessions(string profile, string start = null)
        {
            return Codex("manager-list", start, profile, null);
        }

        internal Task<IDictionary<string,object>> RestoreTeam(string profile,string expected,string target)
        {
            if(!System.Text.RegularExpressions.Regex.IsMatch(expected+"-"+target,"^[a-f0-9]{64}-[a-f0-9]{64}$"))throw new ArgumentException("无效工作区");
            return Codex("restore-team --expected "+expected+" --target "+target,null,profile,null);
        }
        internal bool LocalWorkerRunning(string id)
        {
            Process worker;
            return workers.TryGetValue(id,out worker)&&!worker.HasExited;
        }
        internal Task<IDictionary<string,object>> ClientCheck(string driver,string id=null)
        {
            if(Providers.Api(driver))return Task.FromResult(Providers.Status(driver,id));
            if(!new[]{"claude","cursor","agy","trae"}.Contains(driver)) throw new ArgumentException("未知客户端");
            return Codex("client-check --driver "+driver,null,null,null,id);
        }

        internal async Task InstallClientTool(string driver)
        {
            ProcessStartInfo start;
            if(driver=="claude"){
                var alias=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","WindowsApps","winget.exe");
                start=new ProcessStartInfo(File.Exists(alias)?alias:"winget.exe",
                    "install --id Anthropic.ClaudeCode --exact --source winget --accept-source-agreements --accept-package-agreements --disable-interactivity");
            }else if(driver=="cursor"){
                const string command="$ErrorActionPreference='Stop'; $response=Invoke-WebRequest -UseBasicParsing -Uri 'https://cursor.com/install?win32=true'; & ([ScriptBlock]::Create($response.Content))";
                var argument=Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
                start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
                    "-NoProfile -NonInteractive -EncodedCommand "+argument);
            }else throw new ArgumentException("Unsupported installer");
            start.WorkingDirectory=root;
            start.UseShellExecute=false;
            start.CreateNoWindow=true;
            using(var process=Process.Start(start)){
                await Task.Run(()=>process.WaitForExit());
                if(process.ExitCode!=0)throw new InvalidOperationException(
                    Ui.T("安装未完成，退出码 ","Installation failed with exit code ")+process.ExitCode);
            }
        }

        internal async Task LoginClientTool(string driver,bool useConsole=false)
        {
            if(driver!="claude"&&driver!="cursor")throw new ArgumentException("Unsupported login");
            var start=new ProcessStartInfo("node.exe",Quoted(Path.Combine(root,"cli.mjs"))+" client-login --driver "+driver+
                (driver=="claude"&&useConsole?" --console yes":"")){
                WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=false
            };
            foreach(var key in new[]{"SWARM_CLIENT_EXECUTABLE","SWARM_CLAUDE_DIR"})start.EnvironmentVariables.Remove(key);
            using(var process=Process.Start(start)){
                await Task.Run(()=>process.WaitForExit());
                if(process.ExitCode!=0)throw new InvalidOperationException(Ui.T("登录未完成，可以重新连接。","Sign-in did not finish. Try connecting again."));
            }
        }

        internal Task<IDictionary<string, object>> Identity(string profile, bool quick = false)
        {
            return Codex(quick ? "manager-identity --quick 1" : "manager-identity", null, profile, null);
        }

        internal Task<IDictionary<string,object>> Models(string profile){
            return Codex("chat-models",null,profile,null);
        }

        internal async Task<IDictionary<string,object>> Turn(string thread,string profile,object request,Func<IDictionary<string,object>,bool> ask,Action<string> opened,Action<string> delta,Action<string> activity){
            var args=Quoted(Path.Combine(root,"cli.mjs"))+" chat-turn --codex "+Quoted(CodexBinary());
            if(!String.IsNullOrEmpty(thread)){
                if(!System.Text.RegularExpressions.Regex.IsMatch(thread,"^[a-fA-F0-9-]{36}$"))throw new InvalidOperationException("会话标识无效");
                args+=" --thread "+thread;
            }
            if(!String.IsNullOrEmpty(profile))args+=" --codex-home "+Quoted(Profile(profile));
            var info=new ProcessStartInfo("node.exe",args){WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
            info.EnvironmentVariables["SWARM_HOME"]=Path.Combine(root,".swarm");
            using(var proc=Process.Start(info)){
                var error=proc.StandardError.ReadToEndAsync();
                using(var input=new StreamWriter(proc.StandardInput.BaseStream,new UTF8Encoding(false)){AutoFlush=true}){
                    await input.WriteLineAsync(json.Serialize(request));
                    string line;
                    while((line=await proc.StandardOutput.ReadLineAsync())!=null){
                        var data=Data.Map(json.DeserializeObject(line));
                        if(Data.Flag(data,"ask"))await input.WriteLineAsync(ask(data)?"approve":"decline");
                        else if(data.ContainsKey("activity"))activity(Data.Text(data,"activity"));
                        else if(data.ContainsKey("delta"))delta(Data.Text(data,"delta"));
                        else if(data.ContainsKey("opened"))opened(Data.Text(data,"opened"));
                        else if(data.ContainsKey("thread"))return data;
                    }
                }
                var message=(await error).Trim();
                throw new InvalidOperationException(message.Length>0?message:"Codex 未返回回答，请检查当前会话。");
            }
        }

        internal Task<IDictionary<string, object>> NewChat(string profile, string text)
        {
            return Codex("manager-start", null, profile, text);
        }

        async Task<IDictionary<string, object>> Codex(string operation, string thread, string profile, string message,string clientId=null)
        {
            if ((operation == "manager-history" || operation == "manager-send" || !String.IsNullOrEmpty(thread)) &&
                !System.Text.RegularExpressions.Regex.IsMatch(thread ?? "", @"^[a-f0-9-]{36}$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                throw new InvalidOperationException("工作区尚未绑定原对话。");
            var args = Quoted(Path.Combine(root, "cli.mjs")) + " " + operation;
            if(!operation.StartsWith("client-check"))args+=" --codex "+Quoted(CodexBinary());
            if (!String.IsNullOrEmpty(thread)) args += " --thread " + thread;
            if (!String.IsNullOrEmpty(profile)) args += " --codex-home " + Quoted(Profile(profile));
            var info = new ProcessStartInfo("node.exe", args)
            {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            info.EnvironmentVariables["SWARM_HOME"] = Path.Combine(root, ".swarm");
            if(clientId!=null)SetClient(info,operation.Split(' ').Last(),clientId);
            using (var proc = Process.Start(info))
            {
                if (message != null)
                {
                    var bytes = Encoding.UTF8.GetBytes(message);
                    await proc.StandardInput.BaseStream.WriteAsync(bytes, 0, bytes.Length);
                }
                proc.StandardInput.Close();
                var stdout = proc.StandardOutput.ReadToEndAsync();
                var stderr = proc.StandardError.ReadToEndAsync();
                var io = Task.WhenAll(stdout, stderr);
                if (await Task.WhenAny(io, Task.Delay(TimeSpan.FromSeconds(operation == "manager-start" ? 580 : 29))).ConfigureAwait(false) != io)
                {
                    if (!proc.HasExited) proc.Kill();
                    throw new InvalidOperationException("Codex 没有确认状态。请先在原对话检查，再重试。");
                }
                proc.WaitForExit();
                if (proc.ExitCode != 0) throw new InvalidOperationException(stderr.Result.Trim());
                return Data.Map(new JavaScriptSerializer{MaxJsonLength=4000000}.DeserializeObject(stdout.Result));
            }
        }

        internal async Task<IDictionary<string, object>> Read()
        {
            try
            {
                return Data.Map(json.DeserializeObject(await http.GetStringAsync("http://127.0.0.1:4381/api/state")));
            }
            catch (HttpRequestException)
            {
                if (autoStart) StartHub();
                throw;
            }
        }

        static string Quoted(string value) { return "\"" + value + "\""; }

        static void SetClient(ProcessStartInfo start,string driver,string id){
            var config=Providers.Read(driver,id);
            foreach(var k in new[]{"SWARM_CLIENT_EXECUTABLE","SWARM_CLAUDE_DIR"}){
                start.EnvironmentVariables.Remove(k);
                if(config.ContainsKey(k))start.EnvironmentVariables[k]=config[k];
            }
        }
        Process StartCli(string arguments,string driver=null,string slot=null)
        {
            var cli = Path.Combine(root, "cli.mjs");
            if (!File.Exists(cli)) throw new InvalidOperationException("请将 Swarm.exe 放在 Swarm 项目目录。");
            var settings = new ProcessStartInfo("node.exe", Quoted(cli) + " " + arguments)
            {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true
            };
            settings.EnvironmentVariables["SWARM_HOME"] = Path.Combine(root, ".swarm");
            foreach(var k in new[]{"OPENAI_API_KEY","DEEPSEEK_API_KEY","SWARM_API_KEY","SWARM_API_BASE"})settings.EnvironmentVariables.Remove(k);
            if(Providers.Api(driver)){
                var cfg=Providers.Read(driver,slot);
                foreach(var k in new[]{Providers.Model(driver),Providers.Key(driver),"SWARM_API_BASE"})settings.EnvironmentVariables[k]=cfg[k];
            }else if(driver!=null&&driver!="codex")SetClient(settings,driver,slot);
            return Process.Start(settings);
        }

        void StartHub()
        {
            if (hub != null && !hub.HasExited) return;
            if (DateTimeOffset.UtcNow - lastLaunch < TimeSpan.FromSeconds(12)) return;
            lastLaunch = DateTimeOffset.UtcNow;
            var state = Path.Combine(root, ".swarm");
            var cert = Path.Combine(state, "tls", "hub.pem");
            var key = Path.Combine(state, "tls", "hub.key");
            var pair = Path.Combine(state, "remote-kit", "pairing.json");
            if (File.Exists(cert) && File.Exists(key) && File.Exists(pair))
            {
                var config = Data.Map(json.DeserializeObject(File.ReadAllText(pair)));
                Uri url;
                if (Uri.TryCreate(Data.Text(config, "url"), UriKind.Absolute, out url) && url.Scheme == "https" && HasAddress(url.Host))
                {
                    hub = StartCli("hub --bind " + url.Host + " --port " + url.Port + " --local-port 4381 --cert " + Quoted(cert) + " --key " + Quoted(key));
                    return;
                }
            }
            hub = StartCli("hub");
        }

        static bool HasAddress(string host)
        {
            return NetworkInterface.GetAllNetworkInterfaces().SelectMany(item => item.GetIPProperties().UnicastAddresses)
                .Any(item => item.Address.ToString() == host);
        }

        string CodexBinary()
        {
            var standalone = Path.Combine(root, ".swarm", "runtime", "node_modules", "@openai", "codex-win32-x64", "vendor", "x86_64-pc-windows-msvc", "bin", "codex.exe");
            if(File.Exists(standalone))return standalone;
            var search=(Environment.GetEnvironmentVariable("PATH")??"").Split(';');
            foreach(var bin in search.Where(Path.IsPathRooted)){
                var exe=Path.Combine(bin,"codex.exe");
                if(File.Exists(exe))return exe;
            }
            // The Store client ships the same app-server entry point. Use it when
            // the desktop app is running and a standalone installation is absent.
            foreach(var process in Process.GetProcessesByName("codex")){
                using(process){
                    try{
                        var path=process.MainModule.FileName;
                        var store=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps")+Path.DirectorySeparatorChar;
                        if(path.StartsWith(store+"OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)&&
                            path.EndsWith(@"\app\resources\codex.exe",StringComparison.OrdinalIgnoreCase)&&File.Exists(path))return path;
                    }catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
                }
            }
            var npm=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"npm","node_modules","@openai");
            foreach(var basePath in new[]{npm,Path.Combine(npm,"codex","node_modules","@openai")}){
                var exe=Path.Combine(basePath,"codex-win32-x64","vendor","x86_64-pc-windows-msvc","bin","codex.exe");
                if(File.Exists(exe))return exe;
            }
            return "codex.exe";
        }

        static string Profile(string profile)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(profile, "^[a-zA-Z0-9-]{1,24}$")) throw new InvalidOperationException("无效的账号代号");
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Swarm", "codex-" + profile);
        }

        internal Process Login(string profile)
        {
            var folder = Profile(profile);
            Directory.CreateDirectory(folder);
            var config = new ProcessStartInfo(CodexBinary(), "login") { WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = false };
            config.EnvironmentVariables["CODEX_HOME"] = folder;
            return Process.Start(config);
        }

        internal async Task<string> StartAgent(IDictionary<string, object> snapshot, IDictionary<string, object> slot)
        {
            var id = Data.Text(slot, "id");
            var agents = Data.Map(Data.Get(snapshot, "agents"));
            Process process;
            if (Data.Online(Data.Map(Data.Get(agents, id))) || (workers.TryGetValue(id, out process) && !process.HasExited)) return "本机执行端已在运行。";
            var label = Data.Text(slot, "profile");
            var profile = id == "local-main" ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex") : Profile(label);
            var driver=Data.Text(slot,"driver","codex");
            if(!new[]{"codex","claude","cursor","agy","trae","openai","deepseek","compatible"}.Contains(driver))throw new InvalidOperationException("未知执行端");
            if (driver=="codex" && !Directory.Exists(profile)) { Login(label); return "请先完成该账号的 Codex 登录。"; }
            var args = "worker --id " + id + " --account " + (id == "local-main" ? "desktop" : label) + " --codex-home " + Quoted(profile) + " --codex " + Quoted(CodexBinary());
            if(driver!="codex")args="worker --id "+id+" --account "+driver+" --driver "+driver;
            if (id != "local-b")
            {
                var issued = await Admin("/api/worker-key", new { id = id });
                var directory = Path.Combine(root, ".swarm", "local-agent-keys");
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, id + ".key");
                File.WriteAllText(path, Data.Text(issued, "key"));
                args += " --key-file " + Quoted(path);
            }
            workers[id] = StartCli(args,driver,id);
            return "正在启动本机执行端。";
        }

        internal async Task<string> PairingKit(string id)
        {
            var state = Path.Combine(root, ".swarm");
            var pair = Path.Combine(state, "remote-kit", "pairing.json");
            var cert = Path.Combine(state, "tls", "hub.pem");
            if (!File.Exists(pair) || !File.Exists(cert)) throw new InvalidOperationException("当前主机还没有局域网证书和可连接地址。");
            var target = Data.Map(json.DeserializeObject(File.ReadAllText(pair)));
            var url = Data.Text(target, "url");
            var issued = await Admin("/api/worker-key", new { id = id });
            var folder = Path.Combine(state, "pairings");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "Swarm-" + id + ".zip");
            using (var stream = File.Create(path))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (var filename in new[] { "cli.mjs", "package.json", "Connect-Worker.ps1", "Connect-Codex.ps1" })
                    AddFile(zip, Path.Combine(root, filename), filename);
                foreach (var directory in new[] { "lib", "demo", "public" })
                    foreach (var filename in Directory.GetFiles(Path.Combine(root, directory), "*", SearchOption.AllDirectories))
                        AddFile(zip, filename, filename.Substring(root.Length + 1).Replace('\\', '/'));
                AddFile(zip, cert, "hub.pem");
                AddText(zip, "worker.key", Data.Text(issued, "key"));
                AddText(zip, "pairing.json", json.Serialize(new { id = id, url = url }));
            }
            return path;
        }

        static void AddFile(ZipArchive zip, string path, string name)
        {
            using (var target = zip.CreateEntry(name).Open())
            using (var source = File.OpenRead(path)) source.CopyTo(target);
        }

        static void AddText(ZipArchive zip, string name, string value)
        {
            using (var output = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false))) output.Write(value);
        }

        internal void OpenFolder(string item)
        {
            if (File.Exists(item)) Process.Start("explorer.exe", "/select," + Quoted(item));
            else Process.Start("explorer.exe", Quoted(root));
        }

        public void Dispose() { PauseJoinedWorker();http.Dispose();pairingHttp.Dispose(); }
    }
}
