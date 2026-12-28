using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace SwarmDesktop {
 sealed partial class Board {

    static FrameworkElement Steps(string title,string detail,bool second){
        var track=Horizontal();
        for(int i=0;i<2;i++)track.Children.Add(new Border{Background=i==0||second?Palette.Mint:Palette.Border,Width=26,Height=5,CornerRadius=new CornerRadius(3),Margin=new Thickness(4,0,0,0)});
        var header=Palette.Pair(AccentText(title,17),track);
        var line=OneLine(detail,12,Palette.Muted);
        line.Margin=new Thickness(0,2,0,0);line.ToolTip=detail;
        var top=new DockPanel{Margin=new Thickness(0,0,0,11)};
        top.Children.Add(Palette.Stack(header,line));
        return top;
    }
    FrameworkElement TaskEntry(TextBox field,string label,string tip,string path,bool folder=false){
        var sign=LineIcon(path,Palette.Muted);sign.Margin=new Thickness(0,0,9,0);
        var key=OneLine(label,14,Palette.Muted);
        key.Width=80;
        field.Background=Brushes.Transparent;
        field.BorderThickness=new Thickness(0);
        field.Padding=new Thickness(1,0,3,0);
        field.FontSize=13;
        field.VerticalContentAlignment=VerticalAlignment.Center;
        AutomationProperties.SetName(field,tip);
        var row=new DockPanel{Margin=new Thickness(14,0,10,0),Height=40};
        row.Children.Add(sign);row.Children.Add(key);
        if(folder){
            var browse=Small(Ui.T("浏览…","Browse…"),delegate{
                try{
                    var selected=FolderPicker.Select(this,field.Text.Trim());
                    if(selected!=null){field.Text=selected;field.CaretIndex=selected.Length;field.Focus();}
                }catch(Exception ex){Notify("无法打开目录选择器 · "+ex.Message,true);}
            });
            browse.Height=29;browse.MinWidth=66;browse.Padding=new Thickness(8,0,8,0);
            AutomationProperties.SetName(browse,"选择项目目录");
            DockPanel.SetDock(browse,Dock.Right);row.Children.Add(browse);
        }
        row.Children.Add(field);
        row.MouseLeftButtonDown+=delegate{field.Focus();};
        if(folder){
            field.ToolTip=field.Text;
            field.TextChanged+=delegate{field.ToolTip=field.Text;};
            field.Loaded+=delegate{field.ScrollToEnd();field.ScrollToHorizontalOffset(field.ExtentWidth);};
            field.LostKeyboardFocus+=delegate{field.ScrollToHorizontalOffset(field.ExtentWidth);};
        }else field.ToolTip=tip;
        return row;
    }
    StackPanel OrderForm(TextBox intent,TextBox name,TextBox path,Dictionary<string,int> counts,TaskDraft draft,string leadId) {
        var goal=RoundedInput(intent,Ui.T("这次想完成什么？","What would you like to build?"));
        intent.FontSize=13;intent.Padding=new Thickness(10,8,10,8);
        var prompt=OneLine(Ui.T("这次想完成什么？","What would you like to build?"),13,Palette.Faint);
        prompt.IsHitTestVisible=false;prompt.VerticalAlignment=VerticalAlignment.Top;
        prompt.Margin=new Thickness(16,8,0,0);
        var input=(Grid)goal.Child;
        input.Children.RemoveAt(1);input.Children.Add(prompt);
        intent.TextChanged+=delegate{prompt.Visibility=intent.Text.Length==0?Visibility.Visible:Visibility.Collapsed;};
        prompt.Visibility=intent.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        goal.Background=Palette.Panel;goal.BorderBrush=Palette.Border;
        goal.CornerRadius=new CornerRadius(14);
        intent.GotKeyboardFocus+=delegate{goal.BorderBrush=Palette.Mint;};
        intent.LostKeyboardFocus+=delegate{goal.BorderBrush=Palette.Border;};
        var meta=Palette.Box(Palette.Stack(
            TaskEntry(name,Ui.T("任务名称","Task name"),Ui.T("任务名称","Task name"),"M1,4 V1.5 H6 L13,8.5 L8,13.5 L1,6.5 Z M4,4 H4.5"),
            new Border{Height=1,Margin=new Thickness(14,0,14,0),Background=Palette.Border},
            TaskEntry(path,Ui.T("项目目录","Repository"),Ui.T("Git 仓库路径","Git repository path"),"M1,3 Q1,2 2,2 H5 L7,4 H12 Q13,4 13,5 V11 Q13,12 12,12 H2 Q1,12 1,11 Z",true)),
            Palette.Inset,Brushes.Transparent,14,0);
        meta.Margin=new Thickness(0,9,0,12);
        var total=OneLine("",11,Palette.Muted);
        var header=Palette.Pair(AccentText(Ui.T("协作成员","Workers"),13),total);
        header.Margin=new Thickness(0,0,0,5);
        var pool=ResourcePicker(counts,delegate{
            int n=counts.Values.Sum();
            total.Text=n==0?Ui.T("选择账号或模型","Select workers"):Ui.T("按需分配  ·  最多并行 "+n+" 个 Agent","Auto-assign  ·  Up to "+n+" agents");
        },draft,leadId);
        var scroller=Scroll(pool);scroller.MaxHeight=144;
        return Palette.Stack(goal,meta,header,scroller);
    }
    static void Slots(StackPanel team,int count){
        if(team.Children.Count==0)for(int i=0;i<8;i++)
            team.Children.Add(new Border{Height=5,Width=10,CornerRadius=new CornerRadius(2),Margin=new Thickness(2,0,0,0)});
        for(int i=0;i<8;i++){
            var bar=(Border)team.Children[i];
            var color=i<count?Palette.Mint:Palette.Border;
            if(bar.Background==color)continue;
            bar.Background=color;
            if(team.IsLoaded && SystemParameters.ClientAreaAnimation)
                bar.BeginAnimation(OpacityProperty,new DoubleAnimation(.35,1,TimeSpan.FromMilliseconds(155)));
        }
    }

    static TextBlock AccentText(string title,double size,Brush brush=null) {
        var label=OneLine(title,size,brush);
        label.FontWeight=FontWeights.SemiBold;
        return label;
    }
    string expandedAccount;
    IEnumerable<string> LocalSources(string id){
        yield return id;
        if(IsRemote(id)||External(id)||!Data.Flag(Identity(id),"authenticated"))yield break;
        var mail=Data.Text(Identity(id),"identity").Trim();
        if(!mail.Contains("@"))yield break;
        foreach(var other in ConnectedAccounts())
            if(other!=id&&!IsRemote(other)&&!External(other)&&String.Equals(mail,Data.Text(Identity(other),"identity").Trim(),StringComparison.OrdinalIgnoreCase))
                yield return other;
    }
    object[] AccountHistory(string id){
        var rows=new List<Dictionary<string,object>>();
        foreach(var owner in LocalSources(id)){
            object[] entries;
            if(!histories.TryGetValue(owner,out entries))continue;
            foreach(var entry in entries){
                var row=new Dictionary<string,object>(Data.Map(entry));
                if(hidden.Contains("chat/"+owner+"/"+Data.Text(row,"id")))continue;
                row["_origin"]=owner;
                rows.Add(row);
            }
        }
        return rows.OrderByDescending(x=>Data.Number(x,"updatedAt")??0).GroupBy(x=>Data.Text(x,"id")).Select(g=>g.First()).Cast<object>().ToArray();
    }
    void ResumeRecord(string id,string thread){
        CloseFlyout();
        selectedAccount=id;sessionSearch.Remove(id);
        Navigate("sessions");
        var key=id+"/"+thread;
        if(chats.ContainsKey(key))OpenChat(key,false);else ShowRecent(id);
    }
    FrameworkElement HistoryPanel(string id,bool full){
        var stack=Palette.Stack();
        var head=OneLine(AccountName(id),13,Palette.Muted);
        var all=Small(Ui.T("全部对话  ↗","All chats  ↗"),delegate{sessionSearch.Remove(id);OpenAccount(id);});
        all.Background=Brushes.Transparent;all.BorderThickness=new Thickness(0);
        var actions=Horizontal(all);
        if(full)actions.Children.Add(Tool("收起对话","\uE70E",delegate{expandedAccount=null;RenderBoard();}));
        var top=Palette.Pair(head,actions);
        top.Margin=new Thickness(6,0,0,5);stack.Children.Add(top);
        var history=AccountHistory(id);
        var records=(full?history:history.Take(4)).Select(Data.Map).ToArray();
        var body=Palette.Stack();
        var owners=records.Select(r=>Data.Text(r,"_origin",id)).Distinct().ToArray();
        if(owners.Length==1 && owners[0]!=id)head.Text="来自 "+AccountName(owners[0]);
        foreach(var chat in records){
            var owner=Data.Text(chat,"_origin",id);
            var thread=Data.Text(chat,"id");
            var title=Data.Text(chat,"title","未命名对话");
            var path=Data.Text(chat,"cwd");
            var stamp=Data.Number(chat,"updatedAt")??0;
            var time=DateTimeOffset.FromUnixTimeSeconds(stamp).LocalDateTime;
            var name=OneLine(title,13);
            var date=OneLine(owners.Length>1&&owner!=id?AccountName(owner):stamp==0?"":time.ToString(time.Date==DateTime.Today?"HH:mm":"M/d"),12,owners.Length>1&&owner!=id?Palette.Teal:Palette.Faint);
            date.Margin=new Thickness(9,0,0,0);
            var row=Surface(Palette.Pair(name,date),delegate{ResumeRecord(owner,thread);},7);
            row.Padding=new Thickness(7,6,7,6);row.Background=Brushes.Transparent;row.BorderThickness=new Thickness(0);
            AutomationProperties.SetName(row,"继续对话 "+title+" · "+AccountName(id));
            row.ContextMenu=Menu(IsRemote(id)||External(id)?null:Option(Ui.T("发起协作","Start task"),delegate{
                Observe(delegate{return CreateSwarm(new ChatLink{Account=owner,Title=title,Cwd=path,Thread=thread});});
            }),Option(Ui.T("从列表移除","Remove from list"),delegate{HideItem("chat/"+owner+"/"+thread);}));
            body.Children.Add(row);
        }
        if(records.Length==0)stack.Children.Add(OneLine(historyErrors.ContainsKey(id)?"读取失败，请打开全部对话重试":historyLoading.Contains(id)?"正在读取…":"暂无对话",13,Palette.Faint));
        if(!full){stack.Children.Add(body);stack.MinWidth=310;return stack;}
        var feed=Scroll(body);
        feed.MaxHeight=Math.Max(100,Math.Min(234,ActualHeight-300));
        feed.CanContentScroll=false;
        AutomationProperties.SetName(feed,"最近对话列表");
        feed.PreviewMouseWheel+=delegate(object sender,System.Windows.Input.MouseWheelEventArgs e){
            if(feed.ScrollableHeight<=0)return;
            feed.ScrollToVerticalOffset(Math.Min(feed.ScrollableHeight,Math.Max(0,feed.VerticalOffset-e.Delta*.75)));e.Handled=true;
        };
        stack.Children.Add(feed);
        var panel=Palette.Box(stack,CardGlass(),Palette.Border,14,8);
        panel.Width=332;panel.HorizontalAlignment=HorizontalAlignment.Left;
        panel.Margin=new Thickness(0,0,0,12);
        panel.Loaded+=delegate{if(screenshot==null)Reveal(panel);};
        return panel;
    }
    FrameworkElement RecentShortcut(string id){
        var chat=AccountHistory(id).FirstOrDefault();
        var title=Providers.Api(Driver(id))?Ui.T("协作记录","Task history"):LocalSources(id).Skip(1).Any()?Ui.T("本机对话","Local chats"):chat==null?Ui.T("最近对话","Recent chats"):Data.Text(Data.Map(chat),"title",Ui.T("最近对话","Recent chats"));
        var clock=LineIcon("M13,7 A6,6 0 1 1 7,1 A6,6 0 0 1 13,7 M7,3.5 L7,7 L9.7,8.4",Palette.Faint);
        clock.Margin=new Thickness(0,0,8,0);
        var line=new DockPanel();line.Children.Add(clock);
        var arrow=Glyph(expandedAccount==id?"\uE70E":"\uE70D",10);
        arrow.Margin=new Thickness(6,0,0,0);
        line.Children.Add(Palette.Pair(OneLine(title,12.5,Palette.Muted),arrow));
        var action=Surface(line,delegate{
            CloseFlyout();
            expandedAccount=expandedAccount==id?null:id;
            RenderBoard();
            if(expandedAccount==id && (!histories.ContainsKey(id)||IsRemote(id)||External(id)))ObserveSession(id);
        },7);
        action.Background=expandedAccount==id?Palette.AmberBack:Brushes.Transparent;action.BorderThickness=new Thickness(0);
        action.Padding=new Thickness(8,0,8,0);action.Height=28;
        AutomationProperties.SetName(action,"展开对话 "+AccountName(id));
        if(expandedAccount!=id)AttachFlyout(action,delegate{return HistoryPanel(id,false);},preview=="history-hover");
        return action;
    }
    FrameworkElement AccountTile(string id) {
        var badge=(Border)ProviderBadge(id);
        badge.Margin=new Thickness(0);badge.Width=badge.Height=30;
        badge.CornerRadius=new CornerRadius(10);
        var image=badge.Child as Image;
        if(image!=null)image.Width=image.Height=19;
        bool blocked=AccountLimits(id).Select(Data.Map).Any(l=>Data.Number(l,"used")>=100 &&
            (Data.Number(l,"resetsAt")??Int64.MaxValue)>DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var dot=new Ellipse{Width=6,Height=6,Fill=blocked?Palette.Amber:Palette.Mint,Margin=new Thickness(6,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        var name=AccentText(AccountName(id),14);name.TextWrapping=TextWrapping.NoWrap;name.TextTrimming=TextTrimming.CharacterEllipsis;
        var plan=Data.Text(Identity(id),"plan").Replace('_',' ');
        var subtitle=Providers.Api(Driver(id))?Data.Text(Identity(id),"identity"):ClientName(id)+LoginSource(id);
        var workspaceName=Data.Text(Identity(id),"workspace");
        if(workspaceName.Length>0)subtitle=ShortIdentity(Data.Text(Identity(id),"identity"));
        else if(plan.Length>0 && LoginSource(id).Length==0)subtitle+="  ·  "+System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(plan);
        var line=new DockPanel{VerticalAlignment=VerticalAlignment.Center};
        var emblem=new Grid{Width=34,Height=34,Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center};
        var quota=AccountLimits(id).Select(Data.Map).OrderBy(q=>Data.Number(q,"minutes")??99999).FirstOrDefault();
        if(quota!=null && Data.Number(quota,"used").HasValue){
            var progress=Ring((int)Math.Max(0,100-Data.Number(quota,"used").Value),100,false,34,false);
            badge.CornerRadius=new CornerRadius(15);badge.Width=badge.Height=28;
            progress.Children.Add(badge);
            emblem.Children.Add(progress);
        }else emblem.Children.Add(badge);
        line.Children.Add(emblem);
        line.Children.Add(Palette.Stack(Palette.Pair(name,dot),OneLine(subtitle,12,Palette.Faint)));
        Border tile=null;
        var pass=Surface(line,delegate{
            if(pinnedPreview==tile){CloseFlyout();return;}
            CloseFlyout();OpenFlyout(tile,AccountPreview(id));pinnedPreview=tile;
        },9);
        pass.Height=52;pass.Background=Brushes.Transparent;pass.BorderThickness=new Thickness(0);
        pass.Padding=new Thickness(8,2,9,2);
        pass.ContextMenu=Menu(Option("查看聊天",delegate{OpenAccount(id);}),Option(Ui.T("编辑名称","Rename"),delegate{ConfigureAccount(id);}),Removal("agents",id,AccountName(id)));
        AutomationProperties.SetName(pass,"账号详情 "+AccountName(id));
        var rule=new Border{Height=1,Opacity=.68,Background=Palette.Border,Margin=new Thickness(8,1,8,2)};
        tile=Palette.Box(Palette.Stack(pass,rule,RecentShortcut(id)),CardGlass(),Palette.Border,13,5);
        AttachFlyout(pass,delegate{return AccountPreview(id);},preview!="history-hover",tile);
        tile.Width=214;tile.Margin=new Thickness(0,0,10,12);
        var shade=new System.Windows.Media.Effects.DropShadowEffect{
            BlurRadius=9,ShadowDepth=2,Direction=270,Opacity=.065,Color=Color.FromRgb(74,49,20)};
        var back=new Border{BorderBrush=Palette.Muted,BorderThickness=new Thickness(1),Opacity=.12,CornerRadius=new CornerRadius(13),Effect=shade,Margin=tile.Margin};
        var host=new Grid();
        host.Children.Add(back);host.Children.Add(tile);
        var motion=new TranslateTransform();host.RenderTransform=motion;
        Action<bool> elevate=over=>{
            tile.BorderBrush=over?Palette.HoverStroke:Palette.Border;
            if(!SystemParameters.ClientAreaAnimation)return;
            var span=TimeSpan.FromMilliseconds(155);
            motion.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(over?-2:0,span){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
            shade.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty,new DoubleAnimation(over?.14:.065,span));
        };
        tile.MouseEnter+=delegate{elevate(true);};tile.MouseLeave+=delegate{elevate(false);};
        return host;
    }

    readonly Dictionary<string, DateTime> recentRead=new Dictionary<string,DateTime>();
    StackPanel AccountCards(){
        toolbar.Content=Toolbar(Ui.T("账号","Accounts"),CreateButton(Ui.T("添加账号","Add account"),delegate{Observe(AddAgent);}));
        var slots=ConnectedAccounts().ToArray();
        if(slots.Length==0 && !VisibleDesktopApps().Any() && (remembered.Count==0||!identities.ContainsKey("manager")||remembered.Keys.All(k=>k==currentLogin))){
            if(!identities.ContainsKey("manager")){
                if(identityReadFailed){
                    var retry=Small("重新读取",async delegate{
                        if(loadingIdentities)return;
                        identityReadFailed=false;nextIdentities=DateTimeOffset.MinValue;RenderBoard();await RefreshIdentities();
                    });
                    retry.HorizontalAlignment=HorizontalAlignment.Center;
                    var label=OneLine("暂时无法读取本机账号，稍后会自动重试。",15,Palette.Muted);
                    label.HorizontalAlignment=HorizontalAlignment.Center;label.Margin=new Thickness(0,0,0,12);
                    return Palette.Stack(Flight(),label,retry);
                }
                return Palette.Stack(LoadingThreads());
            }
            return Palette.Stack(Flight(),OneLine("连接账号后，从这里继续对话。",15,Palette.Muted));
        }
        var root=Palette.Stack();
        var local=slots.Where(id=>!IsRemote(id)&&!External(id)).ToArray();
        foreach(var device in slots.GroupBy(id=>id=="manager"?"local":Data.Text(Data.Map(Data.Get(Agents,id)),"device")).OrderBy(g=>g.Key=="local"?0:1)){
            var icon=LineIcon("M1,2 H13 V10 H1 Z M7,10 V12 M4.5,12 H9.5",Palette.Muted);
            icon.Margin=new Thickness(0,0,8,0);
            var label=OneLine(DeviceTitle(device.Key),13,Palette.Muted);
            var heading=new DockPanel{Margin=new Thickness(2,4,0,11)};
            heading.Children.Add(icon);heading.Children.Add(label);
            root.Children.Add(heading);
            var grid=new WrapPanel{Margin=new Thickness(0,0,-6,5)};
            foreach(var slot in device)grid.Children.Add(AccountTile(slot));
            root.Children.Add(grid);
            if(expandedAccount!=null && device.Contains(expandedAccount)){
                var drawer=HistoryPanel(expandedAccount,true);
                int index=device.ToList().IndexOf(expandedAccount);
                Action place=delegate{
                    var left=(index%Math.Max(1,(int)(grid.ActualWidth/224)))*224;
                    drawer.Margin=new Thickness(Math.Max(0,Math.Min(left,grid.ActualWidth-344)),0,0,12);
                };
                grid.SizeChanged+=delegate{place();};
                root.Children.Add(drawer);
            }
        }
        root.Loaded+=delegate{
            foreach(var account in local){
                DateTime last;
                if(screenshot==null && (!recentRead.TryGetValue(account,out last)||(DateTime.UtcNow-last).TotalMinutes>2))ObserveSession(account);
            }
        };
        AppendSavedAccounts(root);
        AppendDesktopApps(root);
        return root;
    }
 }
}
