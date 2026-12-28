using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
namespace SwarmDesktop {
 sealed partial class Board {
    bool refreshingRoutes;
    DateTime retryRoute;
    DateTime nextChatRoster;
    readonly Dictionary<string,DateTime> nextChatWorkerStart=new Dictionary<string,DateTime>();
    static IDictionary<string,object> Capacity(IDictionary<string,object> group){
        return Data.Map(Data.Get(Data.Map(Data.Get(group,"project")),"pool"));
    }
    static IEnumerable<IDictionary<string,object>> Units(IDictionary<string,object> group){
        return Data.Map(Data.Get(group,"tasks")).Values.Select(Data.Map);
    }
    bool ReadyWorker(string id){
        var device=Data.Map(Data.Get(Workers,id));
        return Available(Data.Map(Data.Get(Agents,id))) && Data.Online(device) && Data.Flag(device,"healthy") && !Data.Flag(device,"quotaBlocked");
    }
    bool LoginMatches(IDictionary<string,object> group,string key){
        var bound=Data.Text(Data.Map(Data.Get(Data.Map(Data.Get(group,"project")),"bindings")),key);
        return bound.Length==0||bound==LoginKey(Identity(key=="local-main"?"manager":key));
    }
    bool NeedsRecovery(IDictionary<string,object> group){
        var pool=Capacity(group);
        if(pool.Keys.Any(k=>ReadyWorker(k)&&LoginMatches(group,k)))return false;
        return Units(group).Any(t=>Data.Text(t,"status")=="planned" && Data.Text(t,"target")=="" ||
            Data.Text(t,"status")=="queued" && (!ReadyWorker(Data.Text(t,"target"))||!LoginMatches(group,Data.Text(t,"target"))) &&
            (DateTimeOffset.UtcNow-(Data.Time(t,"queuedAt")??DateTimeOffset.MinValue)).TotalSeconds>35);
    }
    // Preserve running attempts, finished work and explicitly failed jobs.
    static Dictionary<string,string> Routes(IDictionary<string,object> group,Dictionary<string,int> workers,bool resume){
        var result=new Dictionary<string,string>();
        if(workers.Count==0)return result;
        var jobs=Units(group).ToArray();
        var load=workers.Keys.ToDictionary(k=>k,k=>jobs.Count(j=>Data.Text(j,"target")==k &&
            (Data.Text(j,"status")=="running"||Data.Text(j,"status")=="queued")));
        foreach(var job in jobs){
            var target=Data.Text(job,"target");
            var phase=Data.Text(job,"status");
            if(phase=="queued"){
                if(workers.ContainsKey(target))continue;
                if(!resume && (DateTimeOffset.UtcNow-(Data.Time(job,"queuedAt")??DateTimeOffset.UtcNow)).TotalSeconds<35)continue;
            }else if(phase!="planned"||target.Length>0)continue;
            var winner=workers.Keys.OrderBy(k=>(double)load[k]/Math.Max(1,workers[k])).ThenBy(k=>k,StringComparer.Ordinal).First();
            result.Add(Data.Text(job,"id"),winner);
            load[winner]++;
        }
        return result;
    }
    async Task SendRoutes(IDictionary<string,object> group,Dictionary<string,int> workers,bool resume){
        var jobs=Data.Map(Data.Get(group,"tasks"));
        foreach(var pair in Routes(group,workers,resume)){
            var item=Data.Map(Data.Get(jobs,pair.Key));
            await runtime.Admin("/api/dispatch",new{workspace=Data.Text(group,"id"), task=pair.Key,worker=pair.Value,
                assignUnclaimed=Data.Text(item,"status")=="planned",addToTeam=resume});
        }
    }
    async Task AutoRoute(){
        if(refreshingRoutes||DateTime.UtcNow<retryRoute)return;
        refreshingRoutes=true;
        try{
            await PublishChatRoster();
            await StartChatWorkers();
            foreach(var group in Swarms){
                var pool=Capacity(group);
                var available=pool.Keys.Where(k=>ReadyWorker(k)&&LoginMatches(group,k)).ToDictionary(k=>k,k=>(int)(Data.Number(pool,k)??1));
                if(available.Count>0)await SendRoutes(group,available,false);
            }
        }catch(Exception ex){retryRoute=DateTime.UtcNow.AddSeconds(30);Notify("自动派发将重试 · "+ex.Message,true);}
        finally{refreshingRoutes=false;}
    }
    async Task PublishChatRoster(){
        if(DateTime.UtcNow<nextChatRoster||identities.Count==0)return;
        nextChatRoster=DateTime.UtcNow.AddSeconds(12);
        var localAccounts=ConnectedAccounts().Where(id=>!IsRemote(id)&&Data.Flag(Identity(id),"authenticated"))
            .Select(id=>new{
                id=id=="manager"?"local-main":id,
                label=AccountName(id),
                key=Driver(id)=="codex"?LoginKey(Identity(id)):"",
                external=External(id),
                ready=!AccountLimits(id).Select(Data.Map).Any(limit=>Data.Number(limit,"used")>=100 &&
                    (Data.Number(limit,"resetsAt")??Int64.MaxValue)>DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            }).Where(entry=>entry.external||entry.key.Length==64).ToArray();
        try{await runtime.Admin("/api/chat-workers",new{localAccounts});}
        catch(InvalidOperationException){/* A prior hub version may still be running. */}
        catch(System.Net.Http.HttpRequestException){/* Retry on the next roster refresh. */}
        catch(TaskCanceledException){/* Retry on the next roster refresh. */}
    }
    async Task StartChatWorkers(){
        var targets=Swarms.Where(group=>Data.Text(Data.Map(Data.Get(group,"project")),"origin")=="codex-chat")
            .SelectMany(group=>Units(group).Where(task=>Data.Text(task,"status")=="queued" && LoginMatches(group,Data.Text(task,"target"))))
            .Select(task=>Data.Text(task,"target")).Where(id=>id.Length>0).Distinct().ToArray();
        foreach(var id in targets){
            var slot=Data.Map(Data.Get(Agents,id));
            if(Data.Text(slot,"device")!="local"||!Available(slot)||runtime.LocalWorkerRunning(id)||Data.Online(Worker(slot)))continue;
            var account=id=="local-main"?"manager":id;
            if(!Data.Flag(Identity(account),"authenticated"))continue;
            DateTime next;
            if(nextChatWorkerStart.TryGetValue(id,out next)&&DateTime.UtcNow<next)continue;
            nextChatWorkerStart[id]=DateTime.UtcNow.AddSeconds(30);
            await runtime.StartAgent(state,slot);
        }
    }
    FrameworkElement RecoveryAction(IDictionary<string,object> group){
        var action=Small(Ui.T("恢复协作","Resume"),delegate{
            var pool=Capacity(group);
            var choices=ConnectedAccounts().Where(id=>{
                var key=id=="manager"?"local-main":id;
                return (pool.Count==0||pool.ContainsKey(key)) && LoginMatches(group,key) && (!IsRemote(id)||ReadyWorker(key)) &&
                  !AccountLimits(id).Select(Data.Map).Any(l=>Data.Number(l,"used")>=100 && (Data.Number(l,"resetsAt")??Int64.MaxValue)>DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            }).ToArray();
            if(choices.Length==0){Notify(Ui.T("请先连接任务使用的账号或设备","Connect the original account or device first"));return;}
            var enabled=new Dictionary<string,CheckBox>();
            var list=Palette.Stack();
            foreach(var id in choices){
                var box=new CheckBox{Content=AccountName(id)+"  ·  "+(Providers.Api(Driver(id))?"API · 发送分配范围内的代码":DeviceName(id)),IsChecked=!Providers.Api(Driver(id)),Margin=new Thickness(4,6,4,6),Foreground=Palette.Body,FontFamily=Palette.Family,FontSize=14};
                list.Children.Add(box);enabled.Add(id,box);
            }
            if(!Sheet(Ui.T("恢复协作","Resume"),Ui.T("启动所选执行端，自动接手尚未开始的任务。","Selected workers will pick up pending tasks."),null,list,Ui.T("恢复并派发","Resume"),delegate{return enabled.Values.Any(b=>b.IsChecked==true)?"":Ui.T("请至少选择一个账号","Choose at least one account");}))return;
            Observe(delegate{return ResumeGroup(group,enabled.Where(x=>x.Value.IsChecked==true).Select(x=>x.Key).ToArray());});
        });
        action.HorizontalAlignment=HorizontalAlignment.Stretch;action.Margin=new Thickness(3,0,3,6);
        return action;
    }
    async Task ResumeGroup(IDictionary<string,object> group,string[] accounts){
        if(refreshingRoutes)return;
        refreshingRoutes=true;
        try{
            var pool=Capacity(group);
            var workers=new Dictionary<string,int>();
            foreach(var id in accounts){
                if(!External(id))await VerifyLogin(id);
                var key=id=="manager"?"local-main":id;
                if(key=="local-main")await runtime.Admin("/api/primary-worker",new{});
                workers.Add(key,(int)(Data.Number(pool,key)??1));
            }
            state=await runtime.Read();
            group=Swarms.First(g=>Data.Text(g,"id")==Data.Text(group,"id"));
            var slots=workers.Keys.Select(key=>Data.Map(Data.Get(Agents,key))).ToArray();
            if(slots.Any(slot=>!Available(slot)))throw new InvalidOperationException("所选账号已停用，请先在设备页启用。");
            await SendRoutes(group,workers,true);
            foreach(var slot in slots)if(Data.Text(slot,"device")=="local")await runtime.StartAgent(state,slot);
        }finally{refreshingRoutes=false;}
    }
 }
}
