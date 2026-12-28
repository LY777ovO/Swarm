using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace SwarmDesktop {
 sealed partial class Board {
    const string PromptExampleField="Swarm dispatch prompt";
    static Canvas LineIcon(string path,Brush color,Brush fill=null) {
        var box=new Canvas{Width=14,Height=14,VerticalAlignment=VerticalAlignment.Center};
        box.Children.Add(new Path{Data=Geometry.Parse(path),Stroke=color,Fill=fill,StrokeThickness=1.23,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round});
        return box;
    }

    // One amber core, six cells. Only active tasks keep pulsing.
    static Canvas Hive(double size,int done,int total,bool active) {
        var box=new Canvas{Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};

        double r=size*.155, step=size*.317;
        for(int i=0;i<7;i++){
            double angle=(i*60-90)*Math.PI/180;
            double x=size/2+(i==6?0:step*Math.Cos(angle)),y=size/2+(i==6?0:step*Math.Sin(angle));
            var points=new PointCollection();
            for(int n=0;n<6;n++)points.Add(new Point(x+Math.Cos(n*Math.PI/3)*r,y+Math.Sin(n*Math.PI/3)*r));
            var brush=i==6?Palette.Honey:total==0?(i==2?Palette.Honey:Palette.White):i*total<done*6?Palette.Mint:active?Palette.Amber:Palette.HoverStroke;
            var cell=new Polygon{Points=points,Stroke=brush,Fill=brush,StrokeThickness=size*.033,StrokeLineJoin=PenLineJoin.Round};
            if(i<6 && active && SystemParameters.ClientAreaAnimation) {
                var glow=new DoubleAnimation(.32,1,TimeSpan.FromMilliseconds(490)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,BeginTime=TimeSpan.FromMilliseconds(110*i)};
                cell.BeginAnimation(OpacityProperty,glow);
            }
            box.Children.Add(cell);
        }
        return box;
    }


    static Canvas Flight() {
        var icon=Hive(34,0,0,false);
        icon.HorizontalAlignment=HorizontalAlignment.Center;
        return icon;
    }
    bool showHiddenTasks;
    FrameworkElement TaskActions() {
        var chat=CodexDispatchShortcut();
        var create=CreateButton(Ui.T("新建任务","New task"),async delegate{await PickConversation();});
        if(Swarms.Length==0){showHiddenTasks=false;return Horizontal(chat,create);}
        var count=Swarms.Count(item=>hidden.Contains("task/"+Data.Text(item,"id")));
        if(count==0){showHiddenTasks=false;return Horizontal(chat,create);}
        var label=showHiddenTasks?Ui.T("返回列表","Back to tasks"):Ui.T("已隐藏","Hidden")+" "+count;
        var toggle=Palette.Button("",delegate{showHiddenTasks=!showHiddenTasks;RenderBoard();},Brushes.Transparent,Palette.Muted,8);
        toggle.Content=new TitleCaption(label,Palette.Muted);
        toggle.BorderThickness=new Thickness(0);
        toggle.Padding=new Thickness(8,0,8,0);
        toggle.Margin=new Thickness(0,0,8,0);
        AutomationProperties.SetName(toggle,label);
        return Horizontal(toggle,chat,create);
    }

    Button CodexDispatchShortcut(){
        return TitleAction(Ui.T("Codex 派工","Dispatch from Codex"),"M1.5,2.5 H12.5 V10 H7 L3.5,12 V10 H1.5 Z M4,6.2 H10",
            delegate{Observe(SetUpCodexDispatch);},true);
    }

    async Task SetUpCodexDispatch(){
        if(!Sheet(Ui.T("Codex 派工","Dispatch from Codex"),
            Ui.T("在 Codex 对话里输入 $swarm，接着写任务。",
                 "Connect once, then start a message in your existing Codex chat with $swarm to dispatch work."),
            null,DispatchPromptGuide(),Ui.T("连接 Codex","Connect Codex")))return;
        if(!await PrepareCodex())return;
        await runtime.ConnectCodexChat();
        Notify(Ui.T("已连接。重新打开 Codex 的原对话，即可用 $swarm 派工。","Connected. Reopen your Codex chat and dispatch with $swarm."));
    }

    FrameworkElement DispatchPromptGuide(){
        var placeholder=Ui.T("给订单列表加筛选，补上分页测试。","Add order filters and test pagination.");
        var drafts=new[]{
            Ui.T("$swarm 用本机的可用账号分工协作。\n","$swarm Split this work across available local accounts.\n")+placeholder,
            Ui.T("$swarm 让本机和已连接的电脑分工协作。\n","$swarm Split this work across this PC and connected computers.\n")+placeholder,
            Ui.T("$swarm 让 Claude Code 改接口，DeepSeek API 写测试。\n","$swarm Have Claude Code update the API and DeepSeek API write tests.\n")+placeholder
        };
        var entry=Input(true);
        entry.AcceptsReturn=true;
        entry.Height=78;
        entry.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        entry.Text=drafts[0];
        ToolTipService.SetShowDuration(entry,10000);
        entry.ToolTip=Ui.T("这里可以直接编辑。也可以复制到 Codex 后再改。","Edit here, or paste into Codex and edit there.");
        var tabs=Horizontal();
        var active=0;
        var tabButtons=new List<Button>();
        Button copy=null;
        copy=Small(Ui.T("复制提示词","Copy prompt"),delegate{
            var value=entry.Text.Trim();
            var ok=value.StartsWith("$swarm",StringComparison.Ordinal)&&(value.Length==6||Char.IsWhiteSpace(value[6]));
            if(!ok)value="$swarm "+value;
            if(TryCopyText(value)){
                copy.Content=Ui.T("已复制","Copied");
            }else{
                copy.Content=Ui.T("剪贴板忙，重试","Clipboard busy. Retry");
            }
        });
        copy.Margin=new Thickness(0);
        copy.HorizontalAlignment=HorizontalAlignment.Right;
        entry.TextChanged+=delegate{
            copy.Content=Ui.T("复制提示词","Copy prompt");
            copy.IsEnabled=!String.IsNullOrWhiteSpace(entry.Text);
        };
        var tabLabels=new[]{Ui.T("本机多账号","Local accounts"),Ui.T("多台电脑","Computers"),Ui.T("多模型","Models")};
        Action paint=delegate{
            for(int i=0;i<tabButtons.Count;i++){
                tabButtons[i].Background=i==active?Palette.AmberBack:Brushes.Transparent;
                tabButtons[i].Foreground=i==active?Palette.Amber:Palette.Muted;
            }
        };
        for(int i=0;i<tabLabels.Length;i++){
            int index=i;
            var button=Small(tabLabels[i],delegate{
                if(active!=index){drafts[active]=entry.Text;active=index;entry.Text=drafts[active];paint();}
                var marker=entry.Text.IndexOf(placeholder,StringComparison.Ordinal);
                entry.Focus();
                if(marker>=0)entry.Select(marker,placeholder.Length);
            });
            button.Height=30;button.Padding=new Thickness(10,0,10,0);
            button.Margin=new Thickness(0,0,5,0);
            button.BorderBrush=Brushes.Transparent;
            AutomationProperties.SetName(button,tabLabels[i]);
            tabs.Children.Add(button);tabButtons.Add(button);
        }
        paint();
        var hint=Palette.Text(Ui.T("可指定账号、电脑、模型和并行数量。",
            "Name accounts, computers or models and set agent limits."),13,Palette.Muted);
        hint.Margin=new Thickness(0,8,8,0);
        var editor=RoundedInput(entry,Ui.T("填写要交给 MergeBees 的任务","Describe what MergeBees should do"));
        AutomationProperties.SetName(entry,Ui.T("派工提示词",PromptExampleField));
        editor.Margin=new Thickness(0,8,0,8);
        return Palette.Stack(tabs,editor,copy,hint);
    }

    Button DispatchExample(){
        var example=Ui.T("$swarm 用本机的可用账号一起做","$swarm Use available accounts on this PC");
        var action=Palette.Button("",delegate{Observe(SetUpCodexDispatch);},Palette.Inset,Palette.Muted,10);
        var title=OneLine(example,13,Palette.Body);
        var edit=LineIcon("M2,9.5 L9.5,2 L12,4.5 L4.5,12 L2,12 Z M8,3.5 L10.5,6",Palette.Amber);
        edit.Margin=new Thickness(12,0,0,0);
        action.Content=Horizontal(title,edit);
        action.Height=34;
        action.Padding=new Thickness(10,0,9,0);
        action.ToolTip=Ui.T("打开派工教程和可编辑模板","Open the editable dispatch templates");
        AutomationProperties.SetName(action,action.ToolTip.ToString());
        return action;
    }
    static Button CreateButton(string text,RoutedEventHandler onClick) {
        var action=Palette.Button("",onClick,Palette.Accent,Palette.OnAccent,10);
        var plus=TitleIcon("M2.5,7 H11.5 M7,2.5 V11.5",Palette.OnAccent);
        plus.Margin=new Thickness(0,0,5,0);
        action.Content=Horizontal(plus,new TitleCaption(text,Palette.OnAccent));
        action.Height=TitleControlHeight;action.BorderThickness=new Thickness(0);
        action.Padding=new Thickness(11,0,12,0);
        AutomationProperties.SetName(action,text);
        return action;
    }

    static Border FindBox(TextBox field,string hint) {
        var lens=LineIcon("M10,6 A4.2,4.2 0 1 0 1.6,6 A4.2,4.2 0 1 0 10,6 M9,9 L12.6,12.6",Palette.Faint);
        lens.Margin=new Thickness(10,0,1,0);
        var dock=new DockPanel();
        dock.Children.Add(lens);
        field.VerticalContentAlignment=VerticalAlignment.Center;
        field.Padding=new Thickness(6,0,3,0);
        field.Background=Brushes.Transparent;
        field.BorderThickness=new Thickness(0);
        var placeholder=OneLine(hint,12.5,Palette.Faint);
        placeholder.IsHitTestVisible=false;
        placeholder.Margin=new Thickness(8,0,0,0);
        QuietHint(field,placeholder);
        var grid=new Grid();grid.Children.Add(field);grid.Children.Add(placeholder);dock.Children.Add(grid);
        var frame=Palette.Box(dock,Palette.Panel,Palette.Border,10,0);
        frame.Height=34;
        frame.MouseLeftButtonDown+=delegate{field.Focus();};
        field.GotKeyboardFocus+=delegate{frame.BorderBrush=Palette.Mint;frame.Background=Palette.Panel;};
        field.LostKeyboardFocus+=delegate{frame.BorderBrush=Palette.Border;frame.Background=Palette.Panel;};
        AutomationProperties.SetName(field,hint);
        return frame;
    }

    static FrameworkElement LoadingThreads() {
        var list=Palette.Stack();
        AutomationProperties.SetName(list,"正在读取对话");
        for(int i=0;i<4;i++){
            var row=new Border{Height=10,CornerRadius=new CornerRadius(5),Background=Palette.Faint,Margin=new Thickness(8,12,14+((i*31)%61),10),Opacity=.12};
            if(SystemParameters.ClientAreaAnimation)row.BeginAnimation(OpacityProperty,new DoubleAnimation(.08,.23,TimeSpan.FromMilliseconds(610)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,BeginTime=TimeSpan.FromMilliseconds(i*110)});
            list.Children.Add(row);
        }
        return list;
    }

    bool picking;
    async Task PickConversation() {
        if(picking)return;
        picking=true;
        try{
            if(!identities.ContainsKey("manager")){
                Notify("正在读取账号…");
                try {PublishIdentity("manager",await runtime.Identity(null,true));}
                catch(Exception error){ Alert(ActionError(error));return; }
                CloseNotice();
                if(page!="swarms")return;
            }
            bool again;
            var draft=new TaskDraft();
            do{
                again=false;
                await ChooseSource(draft,delegate{again=true;});
            }while(again && IsVisible);
        } finally{picking=false;}
    }
    sealed class TaskDraft { public string Goal="",Name="",Path="",Source="";public Dictionary<string,int> Limits=new Dictionary<string,int>(); }
    async Task ChooseSource(TaskDraft draft,Action previous) {
        var accounts=ConnectedAccounts().Where(id=>!IsRemote(id)&&!External(id)).ToArray();
        if(accounts.Length==0){
            if(Confirm(Ui.T("先连一个 Codex 账号","Connect a Codex account"),Ui.T("登录后，挑一条对话来带队。","Sign in, then pick a chat to lead the task."),Ui.T("添加账号","Add account")))await AddAgent();
            return;
        }
        string account=null;
        int generation=profileVersion;
        var picker=new WrapPanel();
        var buttons=new Dictionary<string,Button>();
        var hint=OneLine("选择账号后，查看对应的聊天记录",13,Palette.Faint);
        hint.Margin=new Thickness(3,16,0,10);
        var snippet=Palette.Stack();
        var field=Input(false);
        var filter=FindBox(field,Ui.T("搜索已有对话","Search chats"));
        var createNew=false;
        var fresh=CreateButton(Ui.T("新建会话","New chat"),delegate{
            createNew=true;
            if(dismiss!=null)dismiss();
        });
        fresh.Height=filter.Height=32;fresh.Margin=new Thickness(8,0,0,0);fresh.IsEnabled=false;
        var searchRow=Palette.Pair(filter,fresh);searchRow.Margin=new Thickness(0,10,0,6);
        var list=Palette.Stack();
        var scroll=Scroll(list);
        scroll.MinHeight=88;
        scroll.MaxHeight=Math.Max(96,Math.Min(155,ActualHeight-346));
        ChatLink selected=null;
        Button next=null;
        Action sync=delegate{if(next!=null){next.IsEnabled=selected!=null;next.Opacity=next.IsEnabled?1:.38;}};
        var panel=Palette.Stack(picker,hint,searchRow,scroll,snippet);
        searchRow.Visibility=scroll.Visibility=Visibility.Collapsed;
        bool closed=false;
        string busy=null;
        int request=0;
        Action draw=delegate{
            list.Children.Clear();
            scroll.ScrollToTop();
            if(busy==account){list.Children.Add(LoadingThreads());return;}
            object[] entries;
            entries=AccountHistory(account);
            foreach(var record in entries.Select(Data.Map)){
                var owner=Data.Text(record,"_origin",account);
                var thread=Data.Text(record,"id");
                var title=Data.Text(record,"title","未命名对话");
                var path=Data.Text(record,"cwd");
                if(thread.Length==0||hidden.Contains("chat/"+owner+"/"+thread)||(title+" "+path).IndexOf(field.Text.Trim(),StringComparison.OrdinalIgnoreCase)<0)continue;
                var chat=new ChatLink{Account=owner,Thread=thread,Cwd=path,Title=title};
                if(path.IndexOf("\\Swarm\\benchmarks\\",StringComparison.OrdinalIgnoreCase)>=0||
                   path.IndexOf("\\Swarm\\.swarm\\",StringComparison.OrdinalIgnoreCase)>=0)continue;
                var caption=OneLine(title,13);
                var folder=OneLine(System.IO.Path.GetFileName(path.TrimEnd((char)92,(char)47)),11,Palette.Faint);
                folder.MaxWidth=98;folder.Margin=new Thickness(12,0,0,0);
                var mark=Glyph("\uE73E",14);
                mark.Foreground=Palette.Mint;
                mark.Margin=new Thickness(10,0,2,0);
                mark.Visibility=selected!=null&&thread==selected.Thread?Visibility.Visible:Visibility.Hidden;
                var row=Surface(Palette.Pair(Palette.Pair(caption,folder),mark),null,9);
                row.Background=mark.Visibility==Visibility.Visible?Palette.AccentBack:Brushes.Transparent;
                row.BorderThickness=new Thickness(0);
                row.ToolTip=title+"\n"+path;row.Padding=new Thickness(8,0,6,0);row.Height=31;
                AutomationProperties.SetName(row,"选择对话 "+title);
                row.Click+=async delegate{
                    if(generation!=profileVersion){Notify("登录已变化，请重新选择账号");return;}
                    selected=chat;sync();
                    foreach(Button other in list.Children){
                        other.Background=Brushes.Transparent;
                        ((Grid)other.Content).Children[1].Visibility=Visibility.Hidden;
                    }
                    mark.Visibility=Visibility.Visible;row.Background=Palette.AmberBack;
                    snippet.Children.Clear();snippet.Children.Add(OneLine("正在读取对话…",13,Palette.Faint));
                    try{
                        var info=await runtime.Manager(thread,null,AccountProfile(chat.Account));
                        if(selected!=chat||closed||generation!=profileVersion)return;
                        snippet.Children.Clear();
                        var turns=Data.List(info,"messages").Select(Data.Map).Where(m=>Data.Text(m,"text").Length>0).Reverse().Take(2).Reverse();
                        foreach(var turn in turns)snippet.Children.Add(OneLine((Data.Text(turn,"role")=="user"?"你   ":"Codex   ")+Data.Text(turn,"text").Replace("\n"," ").Replace("\r"," "),13,Palette.Muted));
                        if(snippet.Children.Count==0)snippet.Children.Add(OneLine("暂无公开消息",12,Palette.Faint));
                    }catch(Exception){if(selected==chat&&!closed){snippet.Children.Clear();snippet.Children.Add(OneLine("暂时无法预览这条对话",12,Palette.Faint));}}
                };
                list.Children.Add(row);
            }
            if(list.Children.Count==0)list.Children.Add(Palette.Text(entries.Length==0?"暂无记录，点击「新建会话」即可开始。":"没有匹配的对话",13,Palette.Faint));
        };
        Action<string> load=null;
        load=async delegate(string id) {
            var number=++request;
            account=id;selected=null;sync();field.Clear();fresh.IsEnabled=true;
            hint.Visibility=Visibility.Collapsed;
            searchRow.Visibility=scroll.Visibility=Visibility.Visible;
            foreach(var pair in buttons){
                pair.Value.Background=pair.Key==id?Palette.AmberBack:Brushes.Transparent;
                pair.Value.BorderBrush=Brushes.Transparent;
            }
            snippet.Children.Clear();
            busy=id;draw();
            try {
                foreach(var source in LocalSources(id).ToArray())if(!histories.ContainsKey(source)){
                    var response=await runtime.Sessions(AccountProfile(source));
                    if(closed||number!=request||generation!=profileVersion)return;
                    histories[source]=Data.List(response,"sessions");
                }
                busy=null;draw();
            } catch(Exception ex) {
                if(closed||number!=request)return;
                busy=null;list.Children.Clear();
                var retry=Small("重新读取",delegate{load(id);});
                retry.HorizontalAlignment=HorizontalAlignment.Left;
                list.Children.Add(Palette.Stack(Palette.Text(Human(ex.Message),12,Palette.Danger),retry));
            }
        };
        foreach(var id in accounts){
            var badge=ProviderBadge(id);badge.Margin=new Thickness(0,0,8,0);
            var line=new DockPanel();line.Children.Add(badge);
            line.Children.Add(OneLine(AccountName(id),13));
            var btn=Surface(line,delegate{load(id);},9);btn.Padding=new Thickness(9,4,12,4);
            btn.MinWidth=83;btn.Margin=new Thickness(0,0,6,4);btn.Background=Brushes.Transparent;
            btn.BorderBrush=Brushes.Transparent;
            AutomationProperties.SetName(btn,"选择账号 "+AccountName(id));
            buttons[id]=btn;picker.Children.Add(btn);
        }
        field.TextChanged+=delegate{selected=null;snippet.Children.Clear();sync();if(account!=null)draw();};
        if(draft.Source!=null)foreach(var id in accounts)if(draft.Source.StartsWith(id+"/")){load(id);break;}
        if(account==null)load(accounts[0]);
        var accept=Sheet(Ui.T("新建协作任务","New task"),Ui.T("选择主账号，开始新会话或继续之前的对话。","Start fresh or continue a conversation."),null,panel,Ui.T("下一步","Next"),delegate{return selected==null?Ui.T("先挑一条对话。","Pick a chat to get started."):"";},delegate(Button btn){next=btn;sync();});
        closed=true;
        if(generation!=profileVersion){Notify("账号已切换，请重新发起协作");return;}
        if(createNew&&account!=null){await CreateSwarm(new ChatLink{Account=account,Thread="",Title="",Cwd=""},draft,previous);return;}
        if(accept && selected!=null)await CreateSwarm(selected,draft,previous);
    }

    static Brush StateColor(string phase){
        switch(phase){
            case "running":return Palette.Amber;
            case "failed":return Palette.Danger;
            case "done":return Palette.Mint;
            default:return Palette.Muted;
        }
    }
    static FrameworkElement Bits(IDictionary<string,object>[] tasks) {
        var bar=new Grid{Height=4,Margin=new Thickness(0,9,0,0)};
        var count=Math.Max(1,tasks.Length);
        for(int n=0;n<count;n++){
            var status=tasks.Length>0?Data.Text(tasks[n],"status"):"";
            bar.ColumnDefinitions.Add(new ColumnDefinition());
            var part=new Border{CornerRadius=new CornerRadius(2),Background=status=="queued"||status==""?Palette.Border:StateColor(status),Margin=new Thickness(n==0?0:1,0,n==count-1?0:1,0)};
            if(status=="running"&&SystemParameters.ClientAreaAnimation)part.BeginAnimation(OpacityProperty,new DoubleAnimation(.4,1,TimeSpan.FromMilliseconds(640)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
            Grid.SetColumn(part,n);
            bar.Children.Add(part);
        }
        return bar;
    }
    FrameworkElement Fleet(IDictionary<string,object> group,IDictionary<string,object>[] tasks,bool compact) {
        int done=tasks.Count(t=>Data.Text(t,"status")=="done");
        int active=tasks.Count(t=>Data.Text(t,"status")=="running");
        var hue=active>0?Palette.Amber:Palette.Muted;
        var stat=OneLine(active>0?active+" 个运行中":NeedsRecovery(group)?Ui.T("协作已暂停","Paused"):Stage(group),12,hue);
        var total=OneLine(done+" / "+tasks.Length,12,Palette.Faint);
        total.Margin=new Thickness(5,0,0,0);
        var labels=Palette.Stack(Palette.Pair(stat,total),Bits(tasks));
        labels.VerticalAlignment=VerticalAlignment.Center;
        var hive=Hive(compact?25:30,done,tasks.Length,active>0);
        hive.Margin=new Thickness(0,0,11,0);
        var row=new DockPanel();row.Children.Add(hive);row.Children.Add(labels);
        if(compact)return row;
        var wash=Palette.Panel;
        var tile=Palette.Box(row,wash,Palette.Border,14,11);
        tile.Margin=new Thickness(0,0,0,13);
        tile.ToolTip=done+" 项已交付，共 "+tasks.Length+" 项";
        return tile;
    }

    void TaskLog(StackPanel content,IDictionary<string,object> group) {
        var entries=Data.List(group,"events").Reverse().Select(Data.Map).Where(e=>{
            var title=Data.Text(e,"title");
            return Data.Text(e,"task")!=""||title.Contains("需求")||title.Contains("验收")||title.Contains("已更新分工")||title.Contains("绑定负责人")||title.Contains("负责人消息");
        }).Take(3).ToArray();
        if(entries.Length==0)return;
        var head=OneLine("任务轨迹",12,Palette.Faint);
        head.Margin=new Thickness(2,15,0,10);
        content.Children.Add(head);
        for(int i=0;i<entries.Length;i++){
            var e=entries[i];
            var at=Data.Time(e,"at");
            var when=at.HasValue?at.Value.ToLocalTime().ToString("HH:mm"):"";
            var title=Data.Text(e,"title").Replace("已绑定负责人会话","已关联对话").Replace("负责人更新需求","需求已更新").Replace("负责人消息已入队","已发送目标").Replace("已更新分工","派发已更新").Replace("会话开始执行","开始执行");
            var detail=Human(Data.Text(e,"detail")).Replace("\n"," ").Replace("\r"," ");
            var track=new Grid{Width=20,Margin=new Thickness(0,0,7,0)};
            if(i+1<entries.Length)track.Children.Add(new Border{Width=1,Background=Palette.Border,Margin=new Thickness(0,10,0,-10)});
            var point=new Ellipse{Width=8,Height=8,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,6,0,0),Fill=title.Contains("失败")?Palette.Danger:i==0?Palette.Mint:Palette.HoverStroke};
            track.Children.Add(point);
            var row=new DockPanel();
            row.Children.Add(track);
            var time=OneLine(when,11,Palette.Faint);
            time.Margin=new Thickness(4,0,0,0);
            var caption=Palette.Stack(Palette.Pair(OneLine(title,12),time));
            if(detail.Length>0)caption.Children.Add(OneLine(detail,11.5,Palette.Faint));
            caption.Margin=new Thickness(0,0,0,11);
            row.Children.Add(caption);
            row.ToolTip=(at.HasValue?at.Value.ToLocalTime().ToString("M/d HH:mm")+"  ":"")+title+"\n"+detail;
            content.Children.Add(row);
        }
    }

    void InspectAssignment(string title,Func<FrameworkElement> details){
        CloseFlyout();
        if(Sheet(Ui.T("任务详情","Task details"),title,null,details(),Ui.T("追问进展","Ask for update")) && composer!=null){
            if(composer.Text.Length>0)composer.AppendText("\n");
            composer.AppendText("「"+title+"」现在进展如何？");
            composer.CaretIndex=composer.Text.Length;
            composer.Focus();
        }
    }
 }
}
