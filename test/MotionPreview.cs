using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwarmDesktop {
 sealed partial class Board {
    // Compiled only for desktop\Build.cmd ... preview. No OS input or live task submission.
    Button DemoButton(DependencyObject parent,string name){
        var button=parent as Button;
        if(button!=null&&AutomationProperties.GetName(button).StartsWith(name,StringComparison.Ordinal))return button;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
            var found=DemoButton(VisualTreeHelper.GetChild(parent,i),name);
            if(found!=null)return found;
        }
        return null;
    }
    TextBox DemoEditor(DependencyObject parent,string name){
        var editor=parent as TextBox;
        if(editor!=null&&AutomationProperties.GetName(editor)==name)return editor;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
            var found=DemoEditor(VisualTreeHelper.GetChild(parent,i),name);
            if(found!=null)return found;
        }
        return null;
    }
    async void AuditTeamSetup(){
        PreviewAccounts();Navigate("swarms");
        Width=920;Height=600;ZoomTo(100,false);
        var dest=System.IO.Path.ChangeExtension(screenshot,null);
        var title=Ui.T("工作账号","Work");
        foreach(var driver in new[]{"deepseek","compatible"}){
            var id="demo-"+driver;
            Agents[id]=new Dictionary<string,object>{{"id",id},{"device","local"},{"profile",id},{"driver",driver},{"enabled",true}};
            identities[id]=new Dictionary<string,object>{{"authenticated",true},{"localModel",driver=="compatible"}};
            displayNames["account/"+id]=driver=="compatible"?"Ollama":"DeepSeek";
        }
        histories["manager"]=Enumerable.Range(0,7).Select(i=>(object)new Dictionary<string,object>{{"title",new[]{"订单筛选与分页","合并搜索结果","更新接口文档","改进登录流程","检查页面布局","补充测试","导出记录"}[i]},{"cwd",@"C:\Projects\Storefront"},{"id","chat"+i}}).ToArray();
        var tick=0;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(385)};
        Action<string> click=key=>{
            var b=DemoButton(stage,key);
            if(b==null||!b.IsEnabled)throw new Exception("Missing "+key);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        var limit=Ui.T("并行数量 ","Agent limit ")+title;
        timer.Tick+=delegate{
            try{
                tick++;
                if(tick==1){Capture(dest+"-history.png");click(Ui.T("新建会话","New chat"));}
                if(tick==2){
                    click(Ui.T("选择执行端 ","Select worker ")+Ui.T("开发组","Studio CLI"));
                    click(limit);
                    var b=DemoButton(stage,limit);
                    if(b.ContextMenu.Items.Count!=8)throw new Exception("Expected 8 choices");
                    ((MenuItem)b.ContextMenu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    b.ContextMenu.IsOpen=false;
                    if(!b.Content.ToString().StartsWith("2 "))throw new Exception("Agent limit failed");
                    click(Ui.T("选择执行端 ","Select worker ")+title);
                    click(Ui.T("选择执行端 ","Select worker ")+title);
                    if(!b.Content.ToString().StartsWith("2 "))throw new Exception("Limit reset");
                }
                if(tick==3){Capture(dest+"-crew.png");timer.Stop();dismiss();}
            }catch(Exception ex){File.WriteAllText(dest+".error",ex.ToString());timer.Stop();if(dismiss!=null)dismiss();}
        };
        timer.Start();await PickConversation();timer.Stop();Close();
    }
    void AuditTitleBars(){
        PreviewAccounts();
        state["swarmTasks"]=new object[]{new Dictionary<string,object>{
            {"id","header-demo"},{"project",new Dictionary<string,object>{{"title","Hidden demo task"}}}
        }};
        hidden.Add("task/header-demo");
        foreach(var width in new[]{920,690}){
            Width=width;
            ZoomTo(width==920?100:120,false);
            foreach(var route in new[]{"accounts","swarms","devices","skills","sessions"}){
                if(route=="skills")skillSource=sources.Length-1;
                Navigate(route);
                if(route=="sessions")NewSolo("manager");
                UpdateLayout();
                var window=windowControls.Children.OfType<Button>().First();
                var center=window.TranslatePoint(new Point(0,window.ActualHeight/2),titleBar).Y;
                var header=(Grid)toolbar.Content;
                var actions=header.Children[1] as StackPanel;
                var buttons=actions==null?new[]{header.Children[1] as Button}:actions.Children.OfType<Button>().ToArray();
                var captionLeft=windowControls.TranslatePoint(new Point(0,0),titleBar).X;
                var name=System.IO.Path.GetFileNameWithoutExtension(screenshot);
                var output=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(screenshot),name+"-"+route+"-"+width+".png");
                Capture(output);
                foreach(var button in buttons.Where(x=>x!=null&&x.IsVisible)){
                    var y=button.TranslatePoint(new Point(0,button.ActualHeight/2),titleBar).Y;
                    var x=button.TranslatePoint(new Point(button.ActualWidth,0),titleBar).X;
                    if(Math.Abs(y-center)>.6||x>=captionLeft||button.ActualHeight<TitleControlHeight-.6){
                        var error=route+" title bar is misaligned at "+width+" ("+x+","+y+" / "+captionLeft+","+center+")";
                        File.WriteAllText(output+".error",error);
                        throw new Exception(error);
                    }
                }
                if(route=="swarms"){
                    if(buttons.Length!=3 || buttons.Any(button=>!button.IsVisible))
                        throw new Exception("Hidden tasks, Codex dispatch and New task must share the toolbar");
                    var canvas=(FrameworkElement)Content;
                    Func<FrameworkElement,Rect> bounds=element=>element.TransformToVisual(canvas)
                        .TransformBounds(new Rect(new Size(element.ActualWidth,element.ActualHeight)));
                    File.WriteAllText(output+".json",json.Serialize(buttons.Select(button=>{
                        var line=button.Content as StackPanel;
                        return new{
                            name=AutomationProperties.GetName(button),button=bounds(button),
                            text=bounds(line==null?(FrameworkElement)button.Content:(FrameworkElement)line.Children[1]),
                            icon=line==null?(Rect?)null:bounds((FrameworkElement)line.Children[0])
                        };
                    }).ToArray()));
                }
                if(route=="swarms"&&width==920){
                    var dispatch=DemoButton(header,Ui.T("Codex 派工","Dispatch from Codex"));
                    if(dispatch==null)throw new Exception("Codex dispatch entry is missing");
                    var opened=false;
                    var guide=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(260)};
                    guide.Tick+=delegate{
                        guide.Stop();
                        if(dismiss==null)return;
                        var field=DemoEditor(stage,Ui.T("派工提示词",PromptExampleField));
                        var locals=DemoButton(stage,Ui.T("本机多账号","Local accounts"));
                        var pcs=DemoButton(stage,Ui.T("多台电脑","Computers"));
                        if(field==null||field.IsReadOnly||locals==null||pcs==null)throw new Exception("Prompt guide cannot be edited");
                        field.Text="$swarm Keep this edit";
                        pcs.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if(!field.Text.Contains(Ui.T("已连接的电脑","connected computers")))throw new Exception("Two-PC prompt missing");
                        locals.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if(field.Text!="$swarm Keep this edit")throw new Exception("Switching templates lost edited text");
                        pcs.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        var models=DemoButton(stage,Ui.T("多模型","Models"));
                        models.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if(!field.Text.Contains("DeepSeek API"))throw new Exception("No mixed-provider template");
                        opened=true;
                        Capture(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(screenshot),name+"-dispatch-setup.png"));
                        dismiss();
                    };
                    guide.Start();
                    dispatch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if(!opened||dismiss!=null){
                        guide.Stop();
                        Capture(output+".failed.png");
                        var message=notice==null?"No toast":AutomationProperties.GetName(notice);
                        File.WriteAllText(output+".error","Codex prompt guide did not open and close. "+message);
                        throw new Exception("Codex dispatch setup did not open and close");
                    }
                }
            }
        }
        Close();
    }
    // In-memory UI fixture. No accounts, pairings, or transcripts are written to disk.
    void PreviewAccounts(){
        connection.Text=Ui.T("演示模式","Demo mode");
        connection.Foreground=Palette.Honey;
        currentLogin="";remembered.Clear();hidden.Clear();histories.Clear();identities.Clear();displayNames.Clear();
        state=Data.Map(json.DeserializeObject(@"{""roster"":{""devices"":{""local"":{""id"":""local"",""local"":true,""enabled"":true},""studio"":{""id"":""studio"",""enabled"":true}},""agents"":{}},""agents"":{}}"));
        displayNames["device/local"]="Studio PC";
        displayNames["device/studio"]="ThinkPad";
        var names=new[]{Ui.T("工作账号","Work"),Ui.T("开发组","Studio CLI"),Ui.T("个人账号","Personal"),Ui.T("研发环境","Sandbox"),Ui.T("审查账号","Review")};
        var drivers=new[]{"codex","claude","codex","cursor","codex"};
        var titles=new[]{Ui.T("为搜索结果增加筛选条件","Filter search results"),Ui.T("检查侧边栏在窄窗口的表现","Test narrow sidebar"),Ui.T("为搜索结果增加筛选条件","Filter search results"),Ui.T("实现分页接口","Pagination API"),Ui.T("测试国际化下较长的项目名称会不会撑开账户卡片","Check long project titles")};
        for(int i=0;i<names.Length;i++){
            var id=i==0?"manager":"demo-"+i;
            string pc=i<3?"local":"studio";
            if(i>0)Agents[id]=new Dictionary<string,object>{{"id",id},{"device",pc},{"profile",i<3?id:null},{"driver",drivers[i]},{"enabled",true}};
            Workers[id]=new Dictionary<string,object>{{"id",id},{"healthy",true},{"lastAt",DateTimeOffset.UtcNow.ToString("o")}};
            identities[id]=new Dictionary<string,object>{{"authenticated",true}};
            displayNames["account/"+id]=names[i];
            histories[id]=new object[]{new Dictionary<string,object>{{"title",titles[i]},{"id","same-id"}}};
        }
        RenderBoard();
    }
    void PreviewSwitch(){
        // Two workspaces sharing one login. Never read or write real credentials.
        currentLogin="";remembered.Clear();hidden.Clear();histories.Clear();identities.Clear();
        state=Data.Map(json.DeserializeObject(@"{""roster"":{""devices"":{""local"":{""enabled"":true}},""agents"":{}},""agents"":{}}"));
        Func<char,string,IDictionary<string,object>> identity=(key,team)=>new Dictionary<string,object>{
            {"identity","demo@example.org"},{"authenticated",true},{"loginKey",new string(key,64)},{"workspace",team}};
        PublishIdentity("manager",identity('a',"Studio"));
        histories["manager"]=new object[]{new Dictionary<string,object>{{"id","sample-id"},{"title","测试项目"}}};
        Navigate("sessions");NewSolo("manager");
        composer.Text="保留这条草稿";
        var scoped=DraftId(conversation);
        PublishIdentity("manager",identity('b',"Research"));
        if(remembered.Count!=2 || histories.ContainsKey("manager") || conversation!=null ||
            !drafts.ContainsKey(scoped) || drafts[scoped]!="保留这条草稿")throw new Exception("Workspace isolation check failed");
        RenderBoard();
    }
    void VerifySharedHistoryAndRoutes(){
        foreach(var acct in identities.Values)acct["identity"]="shared@example.org";
        histories["manager"]=new object[]{
          new Dictionary<string,object>{{"id","same-id"},{"updatedAt",10}},
          new Dictionary<string,object>{{"id","work"},{"updatedAt",20}}
        };
        var entries=AccountHistory("demo-2");
        if(entries.Length!=2||Data.Text(Data.Map(entries[0]),"_origin")!="manager")throw new Exception("local team source");
        if(AccountHistory("demo-4").Length!=1||AccountHistory("demo-1").Length!=1)throw new Exception("remote/provider boundary");
        identities["demo-2"]["identity"]="other@example.org";
        if(AccountHistory("demo-2").Length!=1)throw new Exception("different local identity");
        var slots=new Dictionary<string,int>{{"a",1},{"b",2}};
        var tasks=new Dictionary<string,object>();
        var group=new Dictionary<string,object>{{"tasks",tasks}};
        Action<string,string,string> job=(id,status,target)=>tasks[id]=new Dictionary<string,object>{{"id",id},{"status",status},{"target",target},{"queuedAt","2024-01-01T00:00:00Z"}};
        job("orphan","planned",null);job("offline","queued","old");job("new","planned",null);
        job("ok","done","old");job("error","failed","old");job("busy","running","old");
        job("starting","queued","waiting");
        Data.Map(tasks["starting"])["queuedAt"]=DateTimeOffset.UtcNow.ToString("o");
        var routes=Routes(group,slots,false);
        if(routes.Count!=3||routes.Values.Count(k=>k=="b")!=2||!routes.ContainsKey("offline")||!routes.ContainsKey("orphan")||!routes.ContainsKey("new"))throw new Exception("capacity routing");
        if(Routes(group,slots,true).Count!=4||Routes(group,new Dictionary<string,int>(),false).Count!=0)throw new Exception("resume, empty pool");
        foreach(var p in routes)job(p.Key,"queued",p.Value);
        if(Routes(group,slots,false).Count!=0)throw new Exception("double dispatch");
    }
    void RecordAccounts(){
        PreviewAccounts();
        displayNames["device/local"]="Studio PC";
        foreach(string id in new[]{"manager","demo-2"}){
            bool main=id=="manager";
            displayNames.Remove("account/"+id);
            identities[id]=new Dictionary<string,object>{{"authenticated",true},{"identity","demo@example.com"},{"plan","team"},
                {"workspace",main?"Studio Workspace":"Lab Workspace"},{"loginKey",new string(main?'a':'b',64)},
                {"limits",new object[]{
                new Dictionary<string,object>{{"minutes",300},{"used",main?24:38},{"resetsAt",DateTimeOffset.UtcNow.AddHours(3).ToUnixTimeSeconds()}},
                new Dictionary<string,object>{{"minutes",10080},{"used",main?41:23},{"resetsAt",DateTimeOffset.UtcNow.AddDays(4).ToUnixTimeSeconds()}}}}};
        }
        histories["manager"]=new[]{Ui.T("订单列表的组合筛选","Order filters"),Ui.T("检查分页状态","Check pagination"),Ui.T("统一搜索框的快捷键","Search shortcuts")}.Select((t,i)=>(object)new Dictionary<string,object>{{"id","sample-"+i},{"title",t},{"cwd","swarm-demo"}}).ToArray();
        histories["demo-2"]=new object[0];
        firstPreview=null;
        Navigate("accounts");
        RecordPreview(delegate(int i,Action<string> click){
            if(i==8||i==99)PreviewFlyout();
            if(i==42||i==126)CloseFlyout();
            if(i==49||i==88)click("展开对话 ");
        });
    }
    void RecordDispatch(){
        PreviewAccounts();
        VerifySharedHistoryAndRoutes();
        PreviewAccounts();
        var jobs=Data.Map(json.DeserializeObject("{}"));
        var runs=Data.Map(json.DeserializeObject("{}"));
        var group=new Dictionary<string,object>{{"id","sim"},{"tasks",jobs},{"runs",runs},
          {"project",new Dictionary<string,object>{{"title",Ui.T("订单检索  ·  模拟协作","Order filters  ·  Demo")},{"manager","manager"},{"thread","mock-only"}}}};
        state["swarmTasks"]=new object[]{group};
        var titles=new[]{Ui.T("订单接口","Orders API"),Ui.T("筛选面板","Filters"),Ui.T("搜索索引","Index"),Ui.T("回归测试","Tests")};
        Data.Map(Agents["demo-2"])["driver"]="deepseek";
        Data.Map(Agents["demo-3"])["driver"]="trae";
        Data.Map(Agents["demo-3"])["device"]="local";
        Data.Map(Agents["demo-3"])["profile"]="demo-3";
        displayNames["account/demo-2"]="DeepSeek";
        displayNames["account/demo-3"]="TRAE";
        var briefs=new[]{Ui.T("支持按下单时间与订单状态过滤。","Filter by order date and status."),Ui.T("增加多选标签，保留翻页选择。","Keep filters across pages."),Ui.T("给历史订单添加组合索引。","Add a composite index."),Ui.T("验证多个状态、空结果与分页。","Test status filters, empty results and pagination.")};
        var actions=new[]{Ui.T("修改查询条件","Updating query filters"),Ui.T("绘制多选标签","Building multi-select"),Ui.T("构建索引","Building the index"),Ui.T("运行分页测试","Testing pagination")};
        for(int j=0;j<4;j++){
            var id="t"+j;
            jobs[id]=new Dictionary<string,object>{{"id",id},{"title",titles[j]},{"brief",briefs[j]},{"target","demo-"+(j+1)},{"history",new object[]{id}},{"status","queued"}};
            runs[id]=new Dictionary<string,object>{{"id",id},{"worker","demo-"+(j+1)},{"model",new[]{"Claude Sonnet","deepseek-flash","TRAE CLI","Codex"}[j]},{"effort",j==3?Ui.T("高","High"):""},{"machine",j<3?Ui.T("开发主机","Studio PC"):"ThinkPad"}};
        }
        firstPreview=null;
        Navigate("swarms");
        RecordPreview(delegate(int i,Action<string> click){
            if(i==9)click("打开任务 ");
            if(i==36)PreviewFlyout();
            if(i==56)CloseFlyout();
            if(i==62)Dispatcher.BeginInvoke(new Action(delegate{click("查看任务 "+titles[3]);}));
            if(i==72&&dismiss!=null)dismiss();
            if(i!=9&&i!=18&&i!=26&&i!=58&&i!=73&&i!=88&&i!=103&&i!=116)return;
            var stage=i<18?Ui.T("排队中","Queued"):i<58?(i<26?Ui.T("接口、筛选面板和索引正在并行开发。","The API, filters and index are running in parallel."):Ui.T("测试已启动，四项任务同时进行中。","Tests started. All four agents are working.")):i<73?Ui.T("分页测试发现第二页有重复订单，已定位到排序字段。","Tests found duplicate orders on page two. The sort key is ambiguous."):i<88?Ui.T("已加上订单 ID 作为次级排序条件，正在重跑测试。","I added the order ID as a tie-breaker. Tests are running again."):i<103?Ui.T("筛选与分页测试通过，等待交付。","Filter and pagination tests passed."):i<116?Ui.T("四项均已交付，正在合并并验收。","Four changes delivered. Checking the merge."):Ui.T("已合并。翻到第二页时筛选条件保留，同一订单只出现一次。","Merged. Page two keeps the filters and each order appears once.");
            for(int j=0;j<4;j++){
                string status=i<18||j==3&&i<26?"queued":i>=103||i>=88&&j<3||i>=58&&(j==1||j==2)?"done":i>=58&&i<73&&j==3?"failed":"running";
                Data.Map(jobs["t"+j])["status"]=status;
                Data.Map(runs["t"+j])["activity"]=status=="running"?(i>=73&&j==0?Ui.T("修正分页顺序","Fixing sort order"):i>=88?Ui.T("检查空结果","Testing empty results"):actions[j]):status=="failed"?Ui.T("分页断言失败","Pagination test failed"):"";
            }
            if(i==116)group["integration"]=new Dictionary<string,object>{{"ok",true}};
            RenderBoard();
            ShowTranscript(new object[]{
              new Dictionary<string,object>{{"role","user"},{"text",Ui.T("给订单页加一个状态筛选，翻页时也要保留筛选条件。","Add a status filter to the orders page. Keep it when I switch pages.")}},
              new Dictionary<string,object>{{"role","assistant"},{"text",Ui.T("我把查询接口、筛选面板和搜索索引分开做。测试会用同一批订单核对每一页，检查有没有重复或遗漏。","I’ll split the API, filter panel and search index across three agents. A fourth will check every page for missing or duplicate orders.")}},
              new Dictionary<string,object>{{"role",i>=116?"assistant":"update"},{"text",stage}}},"");
        });
    }
    void RecordPairing(){
        PreviewAccounts();
        state=Data.Map(json.DeserializeObject(@"{""roster"":{""devices"":{""local"":{""id"":""local"",""enabled"":true,""local"":true}},""agents"":{}},""agents"":{}}"));
        displayNames["device/local"]="Studio PC";
        Navigate("devices");
        const string sample="SW1-DEMO-CONNECTION-CODE";
        var code=Input(false);
        var targets=new[]{
            new LanTarget{Id="manager",Driver="codex",Label=Ui.T("已连接","Signed in")},
            new LanTarget{Id="local-claude",Driver="claude",Label=Ui.T("已连接","Signed in")},
            new LanTarget{Id="local-cursor",Driver="cursor",Label=Ui.T("已连接","Signed in")}
        };
        var selected=targets[1];
        var copies=0;
        RecordPreview(delegate(int frame,Action<string> click){
            if(frame==9)Dispatcher.BeginInvoke(new Action(delegate{
                InviteCodeSheet(sample,"https://192.168.1.10:4382",8,delegate(string value){
                    if(value!=sample)throw new Exception("Invite code changed while copying");
                    if(++copies==1)throw new System.Runtime.InteropServices.ExternalException("Clipboard busy",unchecked((int)0x800401D0));
                });
            }));
            if(frame==21 || frame==37)click(Ui.T("复制连接码","Copy code"));
            if(frame==22 && (dismiss==null || copies!=1))throw new Exception("The invite sheet did not survive a busy clipboard");
            if(frame==40 && (dismiss!=null || copies!=2))throw new Exception("The invite sheet did not close after retry");
            if(frame==44){
                displayNames["device/local"]="Notebook";
                RenderBoard();
                Dispatcher.BeginInvoke(new Action(delegate{JoinHostSheet(targets,code,ref selected);}));
            }
            if(frame>=54&&frame<54+sample.Length){
                code.Text=sample.Substring(0,frame-53);
                code.CaretIndex=code.Text.Length;
            }
            if(frame==92&&dismiss!=null)dismiss();
            if(frame==96){
                displayNames["device/local"]="Studio PC";
                Devices["notebook"]=new Dictionary<string,object>{{"id","notebook"},{"label","Notebook"},{"enabled",true}};
                Agents["notebook"]=new Dictionary<string,object>{{"id","notebook"},{"device","notebook"},{"driver","claude"},{"enabled",true}};
                Workers["notebook"]=new Dictionary<string,object>{
                    {"id","notebook"},{"healthy",true},{"machine","Notebook"},{"lastAt",DateTimeOffset.UtcNow.ToString("o")}};
                RenderBoard();
                if(board.Content is FrameworkElement)Reveal((FrameworkElement)board.Content);
                Notify(Ui.T("Notebook 已上线，Claude Code 可接单","Notebook joined. Claude Code is ready."));
            }
        });
    }
    void RecordPreview(Action<int,Action<string>> simulate=null) {
        var view=(FrameworkElement)Content;
        var timer=new DispatcherTimer(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(simulate==null?49:75)};
        var frames=new List<BitmapSource>();
        var index=0;
        Action<string> click=delegate(string label){
            var button=DemoButton(view,label);
            if(button!=null&&button.IsEnabled)button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        timer.Tick+=delegate{
            int i=index++;
            if(simulate!=null)simulate(i,click);
            else {
            if(i==7 && firstPreview!=null) firstPreview.Focus();
            if(i==27)Navigate("skills");
            if(i==42)click("筛选开发");
            if(i==54)click("筛选写作");
            if(i==68)Navigate("swarms");
            if(i==80)Dispatcher.BeginInvoke(new Action(delegate{click(Ui.T("新建任务","New task"));}));
            if(i==87)click("选择账号 ");
            if(i==95)click("选择对话 ");
            if(i==106)Dispatcher.BeginInvoke(new Action(delegate{
                var next=DemoNext(view);
                if(next!=null)next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            if(i==120||i==145)click(Ui.T("选择执行端 ","Select worker "));
            }
            if(i>=(simulate==null?160:131)){
                timer.Stop();
                if(dismiss!=null)dismiss();
                Dispatcher.BeginInvoke(new Action(delegate{
                    var gif=new GifBitmapEncoder();
                    foreach(var frame in frames){
                        var meta=new BitmapMetadata("gif");
                        meta.SetQuery("/grctlext/Delay",(ushort)(simulate==null?6:8));
                        var indexed=FlatFrame(frame);
                        gif.Frames.Add(BitmapFrame.Create(indexed,null,meta,null));
                    }
                    using(var raw=new MemoryStream()){
                        gif.Save(raw);
                        WriteTimedGif(raw.ToArray(),(byte)(simulate==null?6:8),frames.Count);
                    }
                    Close();
                }),DispatcherPriority.ContextIdle);
                return;
            }
            view.UpdateLayout();
            var target=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
            target.Render(view);
            target.Freeze();
            frames.Add(target);
            if(i==139||simulate!=null && Array.IndexOf(new[]{4,15,30,34,48,66,79,99,122},i)>=0){
                var png=new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(target));
                using(var stream=File.Create(simulate==null?Path.ChangeExtension(screenshot,"png"):Path.Combine(Path.GetDirectoryName(screenshot),preview+(Ui.English?"-en":"")+"-f"+i+".png")))png.Save(stream);
            }
        };
        timer.Start();
    }

    void RecordCrew(){
        PreviewAccounts();
        foreach(var driver in new[]{"deepseek","compatible","openai","trae","agy"}){
            var id="demo-"+driver;
            Agents[id]=new Dictionary<string,object>{{"id",id},{"device","local"},{"profile",id},{"driver",driver},{"enabled",true}};
            identities[id]=new Dictionary<string,object>{{"authenticated",true},{"localModel",driver=="compatible"}};
            displayNames["account/"+id]=driver=="compatible"?"Ollama":Providers.Name(driver);
        }
        Navigate("swarms");
        var reference=new ChatLink{Account="manager",Thread="demo",Cwd=@"C:\Projects\Storefront",Title="Add order filters"};
        RecordPreview(delegate(int i,Action<string> click){
            if(i==7)Dispatcher.BeginInvoke(new Action(async delegate{await CreateSwarm(reference);}));
            if(i==20)click(Ui.T("选择执行端 ","Select worker ")+Ui.T("开发组","Studio CLI"));
            if(i==28||i==38||i==67){
                var prefix=Ui.T("选择执行端 ","Select worker ")+(i==38?"DeepSeek":"Ollama");
                var item=DemoButton(Content as DependencyObject,prefix);
                if(item==null)throw new Exception("Missing worker "+prefix);
                item.BringIntoView();
                if(i!=67)click(prefix);
            }
        });
    }

    void CaptureQuota(){
        PreviewAccounts();
        Navigate("sessions");
        NewSolo("manager");
        Dispatcher.BeginInvoke(new Action(delegate{
            chatStatus.Text=FailureStatus("manager","usageLimitExceeded");
            chatStatus.Foreground=Palette.Danger;
            if(!QuotaFailure("usageLimitExceeded")||chatStatus.Text=="usageLimitExceeded")
                throw new Exception("Quota error was not translated");
            Capture();
            Close();
        }),DispatcherPriority.ContextIdle);
    }
    // Preserve flat UI fills and type. WIC's default error diffusion adds noise to cream backgrounds.
    static BitmapSource FlatFrame(BitmapSource frame){
        int w=frame.PixelWidth,h=frame.PixelHeight;
        var pixels=new int[w*h];frame.CopyPixels(pixels,w*4,0);
        var histogram=new Dictionary<int,int>();
        for(int i=0;i<pixels.Length;i++){
            int n=0,color=pixels[i];histogram.TryGetValue(color,out n);histogram[color]=n+1;
        }
        var swatches=histogram.OrderByDescending(p=>p.Value).Take(256).Select(p=>p.Key).ToArray();
        var palette=new BitmapPalette(swatches.Select(k=>Color.FromRgb((byte)(k>>16),(byte)(k>>8),(byte)k)).ToList());
        var lookup=new Dictionary<int,byte>();
        foreach(var c in histogram.Keys){
            int best=int.MaxValue;
            for(int k=0;k<swatches.Length;k++){
                int other=swatches[k],r=((other>>16)&255)-((c>>16)&255),g=((other>>8)&255)-((c>>8)&255),b=(other&255)-(c&255);
                int diff=r*r+g*g+b*b;
                if(diff<best){lookup[c]=(byte)k;best=diff;}
                if(diff==0)break;
            }
        }
        var output=new byte[pixels.Length];
        for(int i=0;i<output.Length;i++)output[i]=lookup[pixels[i]];
        return BitmapSource.Create(w,h,96,96,PixelFormats.Indexed8,palette,output,w);
    }
    // Windows' WIC encoder can omit GIF frame timing. Keep the encoded image data intact.
    void WriteTimedGif(byte[] raw,byte delay,int expected){
        int i=13+((raw[10]&128)!=0?(6<<(raw[10]&7)):0),count=0;
        using(var file=File.Create(screenshot)){
            file.Write(System.Text.Encoding.ASCII.GetBytes("GIF89a"),0,6);
            file.Write(raw,6,i-6);
            var loop=new byte[]{33,255,11,78,69,84,83,67,65,80,69,50,46,48,3,1,0,0,0};
            file.Write(loop,0,loop.Length);
            while(i<raw.Length && raw[i]!=59){
                int start=i;
                if(raw[i]==44){
                    int flags=raw[i+9];i+=11+((flags&128)!=0?(6<<(flags&7)):0);
                    var gce=new byte[]{33,249,4,4,delay,0,0,0};
                    file.Write(gce,0,gce.Length);count++;
                }else if(raw[i]==33)i+=2;
                else throw new InvalidDataException("Invalid GIF block");
                while(raw[i]!=0)i+=1+raw[i];
                i++;
                if(raw[start]==44)file.Write(raw,start,i-start);
            }
            file.WriteByte(59);
        }
        if(count!=expected)throw new InvalidDataException("Missing animation frames");
    }
    Button DemoNext(DependencyObject parent){
        var button=parent as Button;
        if(button!=null && button.IsEnabled && (button.Content as string)==Ui.T("下一步","Next"))return button;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
            var found=DemoNext(VisualTreeHelper.GetChild(parent,i));
            if(found!=null)return found;
        }
        return null;
    }
 }
}
