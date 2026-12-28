using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;

namespace SwarmDesktop {
 sealed partial class Board {
    readonly Dictionary<string,string> remembered=new Dictionary<string,string>();
    readonly Dictionary<string,string> desktopApps=new Dictionary<string,string>();
    readonly Dictionary<string,IDictionary<string,object>> detected=new Dictionary<string,IDictionary<string,object>>();
    string IdentityStore {get{return Path.Combine(runtime.Root,".swarm","known-clients.json");}}
    string currentLogin="", previousDesktopLogin="";
    int profileVersion;
    static string LoginKey(IDictionary<string,object> identity){
        var fingerprint=Data.Text(identity,"loginKey");
        if(Data.Flag(identity,"authenticated") && fingerprint.Length==64)return fingerprint;
        var email=Data.Text(identity,"identity").Trim().ToLowerInvariant();
        if(!Data.Flag(identity,"authenticated")||email.Length==0)return "";
        using(var digest=System.Security.Cryptography.SHA256.Create()){
            return BitConverter.ToString(digest.ComputeHash(System.Text.Encoding.UTF8.GetBytes(email))).Replace("-","");
        }
    }
    void SaveDirectory(){
        if(screenshot!=null)return;
        try{
            var file=IdentityStore;
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file+".tmp",json.Serialize(remembered));
            if(File.Exists(file))File.Replace(file+".tmp",file,null);else File.Move(file+".tmp",file);
        }catch(IOException){Notify("无法保存本机账号列表");}catch(UnauthorizedAccessException){Notify("没有权限保存账号列表");}
    }
    void RememberLogin(IDictionary<string,object> account){
        var next=LoginKey(account);
        if(currentLogin!=next){
            if(currentLogin.Length>0){
                previousDesktopLogin=currentLogin;
                SaveDraft();
                profileVersion++;
                if(conversation!=null && Chat(conversation).Account=="manager"){
                    CloseChat();page="accounts";RenderTabs();
                }
                foreach(var k in chats.Where(c=>c.Value.Account=="manager").Select(c=>c.Key).ToArray()){
                    preferences.Remove(k);pending.Remove(k);chats.Remove(k);
                }
                histories.Remove("manager");recentRead.Remove("manager");models.Remove("manager");
                sessionSearch.Remove("manager");expandedAccount=null;CloseFlyout();
                Notify(Ui.T("已切换工作区。正在做的任务继续由原账号处理。","Workspace switched. Existing tasks stay with their original account."));
            }
            currentLogin=next;
        }
        RememberWorkspace(account);
    }
    void RememberWorkspace(IDictionary<string,object> account){
        var next=LoginKey(account);
        var label=ShortIdentity(Data.Text(account,"identity"));
        if(Data.Text(account,"workspace").Length>0)label+=" · "+Data.Text(account,"workspace");
        if(next.Length>0&&(!remembered.ContainsKey(next)||remembered[next]!=label)){
            remembered[next]=label;SaveDirectory();
        }
    }
    async Task VerifyLogin(string id){
        if(IsRemote(id)||External(id))return;
        var expected=LoginKey(Identity(id));
        if(expected.Length==0){if(!Data.Flag(Identity(id),"authenticated"))throw new InvalidOperationException(Ui.T("请先确认登录状态。","Check your sign-in first."));return;}
        var account=await runtime.Identity(AccountProfile(id),true);
        if(expected!=LoginKey(account)){
            PublishIdentity(id,account);
            throw new InvalidOperationException(Ui.T("登录账号已变化，请在目标账号中重新选择对话。","Account changed. Select the conversation again."));
        }
    }
    bool discoveryBusy;
    async Task Discover(){
        if(discoveryBusy)return;
        discoveryBusy=true;
        try{
            var apps=await Task.Run(delegate{
                var found=new Dictionary<string,string>();
                try{
                    var ps=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
                        "-NoProfile -NonInteractive -Command \"Get-StartApps | Where-Object { $_.Name -in 'Codex','Claude','Cursor','Antigravity','Google Antigravity','TRAE','TRAE CN' -or $_.AppID -like 'OpenAI.Codex_*!App' } | ForEach-Object { $_.Name+'|'+$_.AppID }\""){
                        UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
                    using(var process=Process.Start(ps)){
                        var output=process.StandardOutput.ReadToEndAsync();process.StandardError.ReadToEndAsync();
                        if(process.WaitForExit(9000)){
                            foreach(var row in output.Result.Split('\n')){
                                var parts=row.Trim().Split('|');
                                if(parts.Length==2 && System.Text.RegularExpressions.Regex.IsMatch(parts[1],@"^[\w.!-]+$"))
                                    found[parts[0]=="Codex"||parts[1].StartsWith("OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)?"codex":
                                        parts[0]=="Claude"?"claude":parts[0]=="Cursor"?"cursor":parts[0].StartsWith("TRAE")?"trae":"agy"]=parts[1];
                            }
                        }else process.Kill();
                    }
                }catch(Exception){}
                return found;
            });
            desktopApps.Clear();foreach(var item in apps)desktopApps[item.Key]=item.Value;
            if(page=="accounts"&&dismiss==null&&openTarget==null&&hoverTarget==null)RenderBoard();
            detected.Clear();
            foreach(var driver in new[]{"claude","cursor","agy","trae"}){
                try{
                    var info=await runtime.ClientCheck(driver);
                    detected[driver]=info;
                    if(screenshot==null&&Data.Flag(info,"authenticated")&&!hidden.Contains("app/"+driver)&&
                        !hidden.Contains("auto/"+driver)&&!settingUp.Contains(driver))
                        await RegisterLocalClient(driver,info);
                }catch(Exception error){
                    Notify(Ui.T("连接检查未完成 · ","Connection check failed · ")+ProviderTitle(driver)+" · "+error.Message,true);
                }
            }
            if(page=="accounts"&&dismiss==null&&openTarget==null&&hoverTarget==null)RenderBoard();
        }finally{discoveryBusy=false;}
    }
    static string ProviderTitle(string driver){return Providers.Name(driver);}
    static string AppTitle(string driver){return driver=="claude"?"Claude":ProviderTitle(driver);}
    string LocalClient(string driver){
        return ConnectedAccounts().FirstOrDefault(id=>!IsRemote(id)&&Driver(id)==driver);
    }
    IEnumerable<string> VisibleDesktopApps(){
        return desktopApps.Keys.Concat(detected.Where(row=>Data.Flag(row.Value,"installed")).Select(row=>row.Key))
            .Concat(Data.Flag(Identity("manager"),"authenticated")?new[]{"codex"}:new string[0])
            .Distinct().Where(driver=>!hidden.Contains("app/"+driver))
            .OrderBy(driver=>driver!="codex").ThenBy(AppTitle);
    }
    readonly HashSet<string> settingUp=new HashSet<string>();
    bool configuringWindows;

    async Task<bool> EnsureLocalSetup(bool needsGit=false)
    {
        try{runtime.CheckPackage();}
        catch(InvalidOperationException error){
            if(Confirm(Ui.T("安装文件不完整","MergeBees files are missing"),error.Message,Ui.T("重新下载","Download MergeBees")))
                OpenSetupLink("https://github.com/SwarmOvo/MergeBees/releases/latest/download/MergeBees-Windows-x64.zip");
            return false;
        }
        var missing=runtime.MissingWindowsTools(needsGit);
        if(missing.Length==0){await runtime.WaitForHub();return true;}
        if(configuringWindows)return false;
        var names=string.Join(" · ",missing);
        if(!runtime.CanInstallWindowsTools){
            if(Confirm(Ui.T("先准备这台电脑","Set up this PC"),
                Ui.T("缺少 ","Missing ")+names+Ui.T("。安装或更新微软的「应用安装程序」，回来就能一键配置。",". Install or update Microsoft App Installer to enable one-click setup."),
                Ui.T("打开微软商店","Open Microsoft Store")))
                OpenSetupLink("https://apps.microsoft.com/detail/9nblggh4nns1");
            return false;
        }
        if(!Confirm(Ui.T("先准备这台电脑","Set up this PC"),
            Ui.T("MergeBees 会安装 ","MergeBees will install ")+names+Ui.T("，装好后继续刚才的操作。",", then continue where you left off."),
            Ui.T("安装并继续","Install and continue")))return false;
        configuringWindows=true;
        Notify(Ui.T("正在配置 ","Setting up ")+names+"…",persistent:true);
        var setupNotice=notice;
        try{
            await runtime.InstallWindowsTools(needsGit);
            await runtime.WaitForHub();
            return true;
        }finally{
            configuringWindows=false;
            if(notice==setupNotice)CloseNotice();
        }
    }

    void OpenSetupLink(string url)
    {
        try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
        catch(System.ComponentModel.Win32Exception){
            Notify(Ui.T("浏览器没有打开。请访问 ","Could not open the browser. Visit ")+url,true);
        }
    }

    static bool HasSetupInstaller(string driver){return driver=="claude"||driver=="cursor";}
    IDictionary<string,object> LocalProbe(string driver){
        IDictionary<string,object> info;
        return detected.TryGetValue(driver,out info)?info:Data.Map(null);
    }
    async Task RegisterLocalClient(string driver,IDictionary<string,object> login){
        if(!Data.Flag(login,"authenticated"))return;
        var snapshot=await runtime.Read();
        var roster=Data.Map(Data.Get(Data.Map(Data.Get(snapshot,"roster")),"agents"));
        if(roster.Values.Select(Data.Map).Any(a=>Data.Text(a,"driver")==driver))return;
        string id="auto-"+driver;
        await runtime.Admin("/api/roster",new{action="add",kind="agents",id,label=ProviderTitle(driver),device="local",profile=id,driver});
        identities[id]=login;
        await Refresh(true);
    }
    async Task ConnectLocalApp(string driver){
        var connected=LocalClient(driver);
        if(connected!=null){OpenAccount(connected);return;}
        if(driver=="codex"){await AddCodexProfile("Codex",false);return;}
        if(!settingUp.Add(driver))return;
        try{
            if(!await EnsureLocalSetup())return;
            var login=await runtime.ClientCheck(driver);
            if(!Data.Flag(login,"installed")){
                if(!HasSetupInstaller(driver)){OpenClient(ProviderTitle(driver));return;}
                var provider=ProviderTitle(driver);
                var intro=desktopApps.ContainsKey(driver)
                    ? Ui.T("已识别到 "+AppTitle(driver)+" 桌面应用。","The "+AppTitle(driver)+" desktop app was detected.")
                    : "";
                var detail=intro+Ui.T("委派代码任务需要 "+provider+" 的本机执行组件。配置完成后会继续连接。",
                    "To delegate coding tasks, MergeBees needs the local "+provider+" worker. Setup will continue the connection.");
                if(!Confirm(Ui.T("连接 ","Connect ")+AppTitle(driver),detail,Ui.T("配置执行组件","Set up worker")))return;
                Notify(Ui.T("正在安装执行组件 · ","Installing worker · ")+ProviderTitle(driver));
                await runtime.InstallClientTool(driver);
                login=await runtime.ClientCheck(driver);
                if(!Data.Flag(login,"installed"))throw new InvalidOperationException(
                    Ui.T("安装结束，但没有找到执行组件。请检查安装结果后重试。","Installer finished, but the worker was not found. Check the install and retry."));
            }
            if(!Data.Flag(login,"authenticated")){
                if(!HasSetupInstaller(driver)){OpenClient(ProviderTitle(driver));return;}
                var console=new CheckBox{
                    Content=Ui.T("使用 Anthropic Console（按用量计费）","Use Anthropic Console (usage-based billing)"),
                    Foreground=Palette.Body,FontSize=13,Margin=new Thickness(0,0,0,10)
                };
                if(driver=="claude"&&!Sheet(Ui.T("连接 Claude Code","Connect Claude Code"),
                    Ui.T("Claude 免费版不含 Claude Code。支持的 Claude 订阅可继续通过官网登录。已有 Console 账号也可以选择按用量计费。",
                         "Claude Free does not include Claude Code. Use an eligible Claude subscription, or select usage-based billing with an existing Console account."),
                    null,console,Ui.T("继续登录","Continue to sign-in")))return;
                Notify(Ui.T("请在官方登录窗口完成授权 · ","Complete sign-in in the provider window · ")+ProviderTitle(driver));
                await runtime.LoginClientTool(driver,console.IsChecked==true);
                login=await runtime.ClientCheck(driver);
            }
            if(!Data.Flag(login,"authenticated"))throw new InvalidOperationException(
                Ui.T("未确认登录。完成官方授权后点击重试。","Sign-in was not verified. Complete provider authorization and retry."));
            detected[driver]=login;
            if(hidden.Contains("auto/"+driver))HideItem("auto/"+driver,false);
            if(Agents.Keys.Any(k=>Driver(k)==driver)){nextIdentities=DateTimeOffset.MinValue;await RefreshIdentities();return;}
            await RegisterLocalClient(driver,login);
            Notify(ProviderTitle(driver)+Ui.T(" 已连接"," connected"));
        }finally{
            settingUp.Remove(driver);
            if(page=="accounts"&&dismiss==null)RenderBoard();
        }
    }
    void LaunchDesktop(string driver){
        string app;
        if(!desktopApps.TryGetValue(driver,out app)){Alert(Ui.T("未找到应用，请重新检测","App not found. Try scanning again."));return;}
        try{Process.Start(new ProcessStartInfo("explorer.exe",@"shell:AppsFolder\"+app){UseShellExecute=true});}
        catch(Exception e){Alert(ActionError(e));}
    }
    bool restoringWorkspace;
    DateTime nextWorkspaceRecovery;
    string RedundantProfile(){
        if(currentLogin.Length!=64)return null;
        return Agents.Values.Select(Data.Map).Where(Available).Select(slot=>Data.Text(slot,"id"))
            .FirstOrDefault(id=>id!="local-main"&&!External(id)&&!IsRemote(id)&&
                LoginKey(Identity(id))==currentLogin&&!runtime.LocalWorkerRunning(id)&&
                !Data.Online(Worker(Data.Map(Data.Get(Agents,id)))));
    }
    IEnumerable<KeyValuePair<string,string>> MissingWorkspaces(){
        var present=new HashSet<string>(identities.Where(a=>!External(a.Key)&&!IsRemote(a.Key)&&Data.Flag(a.Value,"authenticated"))
            .Select(a=>LoginKey(a.Value)));
        return remembered.Where(item=>System.Text.RegularExpressions.Regex.IsMatch(item.Key,"^[a-f0-9]{64}$")&&!present.Contains(item.Key));
    }
    async Task<bool> RestoreDuplicate(string id,string target){
        if(restoringWorkspace||id==null)return false;
        restoringWorkspace=true;
        var current=currentLogin;
        try{
            await VerifyLogin("manager");
            await VerifyLogin(id);
            var snapshot=await runtime.Read();
            var inUse=Data.List(snapshot,"swarmTasks").Select(Data.Map).SelectMany(Units)
                .Any(task=>Data.Text(task,"target")==id&&new[]{"running","queued"}.Contains(Data.Text(task,"status")));
            if(inUse||sending||current!=currentLogin||RedundantProfile()!=id)return false;
            await runtime.RestoreTeam(AccountProfile(id),current,target);
            var info=await runtime.Identity(AccountProfile(id),true);
            if(LoginKey(info)!=target)throw new InvalidOperationException(Ui.T("工作区验证失败","Could not verify workspace"));
            PublishIdentity(id,info);
            nextIdentities=DateTimeOffset.MinValue;
            Notify(Ui.T("已恢复独立工作区","Separate workspace restored"));
            return true;
        }finally{restoringWorkspace=false;}
    }
    async Task ReconcileCodexWorkspaces(){
        if(screenshot!=null||sending||dismiss!=null||restoringWorkspace||DateTime.UtcNow<nextWorkspaceRecovery)return;
        var candidate=RedundantProfile();
        if(candidate==null)return;
        var missing=MissingWorkspaces().Select(item=>item.Key).ToArray();
        var target=missing.Contains(previousDesktopLogin)?previousDesktopLogin:missing.Length==1?missing[0]:null;
        if(target==null)return;
        nextWorkspaceRecovery=DateTime.UtcNow.AddMinutes(2);
        try{
            if(await RestoreDuplicate(candidate,target))nextWorkspaceRecovery=DateTime.MinValue;
        }catch(Exception){
            // Leave accounts and jobs intact if the provider cannot use this workspace without sign-in.
        }
    }
    async Task RestoreSavedTeam(string target,string label){
        try{if(await RestoreDuplicate(RedundantProfile(),target))return;}catch(Exception){}
        if(Confirm(Ui.T("需要独立登录","Separate sign-in required"),
            Ui.T("当前没有可用于恢复此工作区的空闲授权。可通过 Codex 登录添加。","No idle profile can restore this workspace. Add it through Codex sign-in."),
            Ui.T("继续","Continue")))await AddCodexProfile(label);
    }
    async Task AddClientProfile(string driver){
        var name=ProviderTitle(driver);
        var id="agent-"+Guid.NewGuid().ToString("N").Substring(0,7);
        var alias=Input(false);alias.Text=name+" "+(1+Agents.Values.Select(Data.Map).Count(a=>Data.Text(a,"driver")==driver));
        var file=Input(false);file.Text=ClientPath(name)??"";
        var pick=Small(Ui.T("浏览","Browse"),delegate{
            var open=new Microsoft.Win32.OpenFileDialog{Filter="CLI (*.exe)|*.exe"};
            if(open.ShowDialog(this)==true)file.Text=open.FileName;
        });
        var folder=Input(false);
        var form=Palette.Stack(Field(Ui.T("账号名称","Account name"),alias),Field(Ui.T("独立 CLI 路径","Separate CLI executable"),Palette.Pair(file,pick)));
        if(driver=="claude")form.Children.Add(Field("CLAUDE_CONFIG_DIR",folder));
        form.Children.Add(Palette.Text(Ui.T("选择已登录的独立 CLI。MergeBees 将运行它读取登录状态，仅在返回不同账号时添加。","Use a trusted CLI with its own login. MergeBees checks its account before adding it."),12,Palette.Muted));
        if(!Sheet(Ui.T("连接 ","Connect ")+name,"",null,form,Ui.T("验证并添加","Verify and add"),delegate{
            if(String.IsNullOrWhiteSpace(alias.Text)||alias.Text.Length>50)return Ui.T("请输入账号名称","Enter an account name");
            if(!Path.IsPathRooted(file.Text)||!File.Exists(file.Text)||!file.Text.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return Ui.T("请选择有效的 CLI","Choose a CLI executable");
            if(folder.Text.Length>0&&(!Path.IsPathRooted(folder.Text)||!Directory.Exists(folder.Text)))return Ui.T("请选择有效的配置目录","Choose a profile folder");
            return "";
        }))return;
        var cfg=new Dictionary<string,string>{{"SWARM_CLIENT_EXECUTABLE",file.Text}};
        if(folder.Text.Length>0)cfg["SWARM_CLAUDE_DIR"]=folder.Text;
        Providers.Save(driver,cfg,id);
        bool added=false;
        try{
            var info=await runtime.ClientCheck(driver,id);
            var email=Data.Text(info,"identity");
            var peers=Agents.Keys.Where(k=>Driver(k)==driver).ToArray();
            if(!Data.Flag(info,"authenticated")||!email.Contains("@"))throw new InvalidOperationException(Ui.T("CLI 未返回可核对的登录邮箱，请在客户端完成登录。","CLI email unavailable. Sign in to the client first."));
            foreach(var peer in peers){
                var other=await runtime.ClientCheck(driver,peer);
                var known=Data.Text(other,"identity");
                if(!known.Contains("@")||known.Equals(email,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException(Ui.T("无法区分这两个登录。请使用不同账号，或在任务中增加并行数。","These logins cannot be distinguished. Use a different account or increase concurrency."));
            }
            await runtime.Admin("/api/roster",new{action="add",kind="agents",id,label=alias.Text.Trim(),device="local",profile="cli-"+id.Substring(6),driver});
            added=true;identities[id]=info;await Refresh(true);
        }finally{if(!added)Providers.Delete(driver,id);}
    }
    void AppendSavedAccounts(StackPanel root){
        var saved=identities.ContainsKey("manager")?MissingWorkspaces().ToArray():new KeyValuePair<string,string>[0];
        if(saved.Length==0)return;
        var list=new WrapPanel();
        foreach(var slot in saved){
            var label=slot.Value.Split(new[]{" · "},2,StringSplitOptions.None);
                var sub=RedundantProfile()!=null?Ui.T("恢复到独立配置","Restore separate login"):Ui.T("使用独立登录","Sign in separately");
            var title=CompactTeam(label.Length==2?label[1]:"Codex",slot.Key);
            if(displayNames.ContainsKey("account/"+slot.Key))title=displayNames["account/"+slot.Key];
            var icon=ProviderBadge();
            icon.Margin=new Thickness(0,0,9,0);
            var block=new DockPanel();block.Children.Add(icon);block.Children.Add(Palette.Stack(OneLine(title,14),OneLine(sub,12,Palette.Muted)));
            var button=Surface(block,delegate{
                Observe(delegate{return RestoreSavedTeam(slot.Key,slot.Value);});
            },11);
            button.ToolTip=slot.Value;
            button.Width=214;button.Margin=new Thickness(0,0,10,10);
            button.ContextMenu=Menu(Option(Ui.T("从列表移除","Remove from list"),delegate{remembered.Remove(slot.Key);SaveDirectory();RenderBoard();}));
            list.Children.Add(button);
        }
        var header=OneLine(Ui.T("历史工作区","Past workspaces"),13,Palette.Faint);header.Margin=new Thickness(2,9,0,10);
        root.Children.Add(header);root.Children.Add(list);
    }
    void AppendDesktopApps(StackPanel root){
        var apps=VisibleDesktopApps().ToArray();
        if(apps.Length==0)return;
        var heading=OneLine(Ui.T("本机应用","On this computer"),13,Palette.Muted);
        heading.Margin=new Thickness(2,15,0,10);
        var list=new WrapPanel();
        foreach(var driver in apps){
            var mark=ProviderBadge("manager",driver);
            mark.Margin=new Thickness(0,0,9,0);
            var connected=LocalClient(driver);
            var busy=settingUp.Contains(driver);
            var action=busy?Ui.T("正在连接…","Connecting…"):connected!=null?Ui.T("已连接","Connected"):Ui.T("连接","Connect");
            var label=Palette.Stack(OneLine(AppTitle(driver),14),OneLine(action,12,connected!=null?Palette.Mint:Palette.Muted));
            var card=Surface(Horizontal(mark,label),delegate{Observe(delegate{return ConnectLocalApp(driver);});},12);
            card.Width=214;
            card.Margin=new Thickness(0,0,10,9);
            card.Padding=new Thickness(10,9,10,9);
            card.HorizontalContentAlignment=HorizontalAlignment.Left;
            card.IsEnabled=!busy;
            card.ToolTip=action+" · "+AppTitle(driver);
            AutomationProperties.SetName(card,action+" "+AppTitle(driver));
            card.ContextMenu=Menu(desktopApps.ContainsKey(driver)?Option(Ui.T("打开桌面应用","Open desktop app"),delegate{LaunchDesktop(driver);}):null,
                Option(Ui.T("隐藏快捷入口","Hide shortcut"),delegate{HideItem("app/"+driver);}));
            list.Children.Add(card);
        }
        root.Children.Add(heading);
        root.Children.Add(list);
    }
    async Task AddCodexProfile(string label,bool saved=true){
        if(settingUp.Contains("codex"))return;
        if(runtime.HasCodex&&!Confirm(Ui.T("添加 Codex 账号","Add a Codex account"),saved?Ui.T("请在登录页选 ","On the sign-in page, select ")+label+Ui.T("。手头这个账号会继续在线。",". Your current workspace stays connected."):Ui.T("在登录页选账号和工作区。","Pick an account and workspace on the sign-in page."),Ui.T("前往登录","Sign in")))return;
        var id="agent-"+Guid.NewGuid().ToString("N").Substring(0,7);
        var profile="local-"+id.Substring(6);
        await RegisterAfterLogin(id,profile,label);
    }

    async Task<bool> PrepareCodex()
    {
        if(!await EnsureLocalSetup())return false;
        if(runtime.HasCodex)return true;
        if(!Confirm(Ui.T("设置 Codex","Set up Codex"),
            Ui.T("这台电脑还没有 Codex CLI。MergeBees 会从官方 npm 源下载到自己的目录，然后打开登录。",
                "Codex CLI is missing. MergeBees will install it from the official npm registry into its own folder, then open sign-in."),
            Ui.T("安装并登录","Install and sign in")))return false;
        Notify(Ui.T("正在下载并安装 Codex CLI，完成后会打开登录。","Downloading Codex CLI. Sign-in will open when setup finishes."),persistent:true);
        var setupNotice=notice;
        try{await runtime.InstallCodex();}
        finally{if(notice==setupNotice)CloseNotice();}
        return true;
    }

    async Task SignInAgain(string id)
    {
        if(!settingUp.Add("codex"))return;
        try{
            if(!await PrepareCodex())return;
            using(var login=runtime.Login(AccountProfile(id))){
                await Task.Run(()=>login.WaitForExit());
                if(login.ExitCode!=0)throw new InvalidOperationException(Ui.T(
                    "Codex 登录没有完成。请重新打开官方登录窗口再试。",
                    "Codex sign-in did not finish. Reopen the provider sign-in window and try again."));
            }
            nextIdentities=DateTimeOffset.MinValue;
            await RefreshIdentities();
        }finally{settingUp.Remove("codex");}
    }

    async Task RegisterAfterLogin(string id,string profile,string label){
        if(!settingUp.Add("codex"))return;
        try{
            await Act(async delegate{
                if(!await PrepareCodex())return;
                using(var login=runtime.Login(profile)){
                    Notify(Ui.T("请在 Codex 中选择工作区，登录后会自动添加","Choose a workspace in Codex. It will be added after sign-in."));
                    await Task.Run(()=>login.WaitForExit());
                    if(login.ExitCode!=0){Notify(Ui.T("登录未完成，未添加账号","Sign-in cancelled. No account was added."));return;}
                }
                var info=await runtime.Identity(profile,true);
                if(!Data.Flag(info,"authenticated"))throw new InvalidOperationException(Ui.T("未确认登录，未添加账号","Could not confirm sign-in. No account was added."));
                if(Data.Text(info,"loginKey").Length==64&&identities.Values.Any(v=>LoginKey(v)==LoginKey(info))){
                    Notify(Ui.T("已连接相同工作区。添加其他 Team 时，请在登录页切换工作区。","Already connected. Select a different workspace at sign-in."));return;
                }
                await runtime.Admin("/api/roster",new{action="add",kind="agents",id,label=label.Length>50?label.Substring(0,50):label,device="local",profile,driver="codex"});
                identities[id]=info;nextIdentities=DateTimeOffset.MinValue;
            });
            await RefreshIdentities();
        }finally{settingUp.Remove("codex");}
    }
    async Task AddAgent(){
        var panel=Palette.Stack();
        var rows=Palette.Stack();
        string choice=null;
        Action draw=delegate{
            rows.Children.Clear();
            foreach(var driver in new[]{"codex","claude","cursor","agy","trae","deepseek","openai","compatible"}){
                var codex=driver=="codex";
                var cli=codex || Data.Flag(LocalProbe(driver),"installed");
                var info=codex?Identity("manager"):detected.ContainsKey(driver)?detected[driver]:Data.Map(null);
                var name=codex?"Codex":cli?ProviderTitle(driver):AppTitle(driver);
                var ready=Data.Flag(info,"authenticated");
                var saved=cli&&!codex&&Agents.Values.Select(Data.Map).Any(a=>Data.Text(a,"driver")==driver);
                var restore=codex&&ready&&hidden.Contains("agents/manager");
                var note=codex?(ready?Ui.T("已连接 · ","Connected · ")+AccountName("manager"):Ui.T("可登录其他账号或工作区","Connect another account or workspace")):
                    ready?ShortIdentity(Data.Text(info,"identity",name)):cli?Ui.T("等待授权","Ready for sign-in"):
                    desktopApps.ContainsKey(driver)?Ui.T("已检测到桌面应用","Desktop app detected"):Ui.T("尚未配置执行组件","Worker setup available");
                var label=restore?Ui.T("恢复显示","Show"):codex||saved?Ui.T("添加账号","Add account"):
                    desktopApps.ContainsKey(driver)||cli||HasSetupInstaller(driver)?Ui.T("连接","Connect"):Ui.T("配置连接","Set up connection");
                if(Providers.Api(driver)){
                    name=Providers.Name(driver);note=driver=="compatible"?Ui.T("Chat Completions · 自定义地址","Chat Completions · Custom URL"):"API · "+(driver=="deepseek"?"DeepSeek":"GPT");
                    label=Agents.Values.Select(Data.Map).Any(a=>Data.Text(a,"driver")==driver)?Ui.T("添加账号","Add account"):Ui.T("配置","Set up");
                    if(driver=="deepseek"){var sep=OneLine(Ui.T("模型服务","Model APIs"),12,Palette.Faint);sep.Margin=new Thickness(4,7,0,2);rows.Children.Add(sep);}
                }
                var btn=Small(label,delegate{choice=driver;if(dismiss!=null)dismiss();});
                btn.IsEnabled=!settingUp.Contains(driver);btn.Opacity=btn.IsEnabled?1:.65;
                btn.MinWidth=95;btn.Height=28;btn.Padding=new Thickness(10,0,10,0);
                AutomationProperties.SetName(btn,label+" "+name);
                var logoMark=ProviderBadge("manager",driver);logoMark.Margin=new Thickness(0,0,11,0);
                var appLine=new DockPanel();appLine.Children.Add(logoMark);
                appLine.Children.Add(Palette.Stack(OneLine(name,13),OneLine(note,12,Palette.Faint)));
                var row=Palette.Pair(appLine,btn);
                row.Margin=new Thickness(4,3,3,4);
                rows.Children.Add(row);
            }
            if(discoveryBusy)rows.Children.Add(OneLine("正在检测本机应用…",13,Palette.Faint));
        };
        panel.Children.Add(rows);draw();
        bool closed=false;
        panel.Loaded+=async delegate{
            if(screenshot==null&&!discoveryBusy)await Discover();
            while(discoveryBusy&&!closed)await Task.Delay(150);
            if(!closed)draw();
        };
        var manual=Sheet(Ui.T("添加账号","Add account"),Ui.T("客户端与工作区","Apps and workspaces"),null,panel,Ui.T("手动添加","Manual setup"));
        closed=true;
        if(manual){await ManualAgent();return;}
        if(choice==null)return;
        if(Providers.Api(choice)){await ConfigureApi(choice);return;}
        if(choice=="codex"){
            if(Data.Flag(Identity("manager"),"authenticated")&&hidden.Contains("agents/manager"))HideItem("agents/manager",false);
            else await AddCodexProfile("Codex",false);
            return;
        }
        if(Agents.Keys.Any(k=>Driver(k)==choice)){await AddClientProfile(choice);return;}
        if(hidden.Contains("app/"+choice))HideItem("app/"+choice,false);
        await ConnectLocalApp(choice);
    }
 }
}
