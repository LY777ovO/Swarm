using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace SwarmDesktop
{
    sealed partial class Board
    {
        readonly Dictionary<string, ChatLink> chats = new Dictionary<string, ChatLink>();
        readonly Dictionary<string, object[]> histories = new Dictionary<string, object[]>();
        readonly Dictionary<string, string> historyErrors = new Dictionary<string, string>();
        readonly HashSet<string> historyLoading = new HashSet<string>();


        sealed class ChatLink
        {
            internal string Account, Thread, Title, Cwd, Attempt;
            internal bool Remote, IsManager;
        }

        ChatLink Chat(string key) { return chats[key]; }
        string AccountProfile(string id) { return id == "manager" ? null : Data.Text(Data.Map(Data.Get(Agents, id)), "profile"); }
        static string CompactTeam(string name,string key){
            if(String.IsNullOrWhiteSpace(name))return "";
            string code=key.Length>=4?key.Substring(0,4).ToUpperInvariant():"";
            if(name.Equals("Business Workspace",StringComparison.OrdinalIgnoreCase)||name.Equals("Team Workspace",StringComparison.OrdinalIgnoreCase))name="Team";
            if(name.EndsWith(" Workspace",StringComparison.OrdinalIgnoreCase))name=name.Substring(0,name.Length-10);
            if(name.Length>11)name=name.Substring(0,10)+"…";
            return name+(code.Length>0?" · "+code:"");
        }

        string TeamTitle(string id){
            var info=Identity(id=="local-main"?"manager":id);
            var label=CompactTeam(Data.Text(info,"workspace"),"");
            if(label.Length==0)return "";
            var unique=identities.Where(x=>!External(x.Key)&&Data.Flag(x.Value,"authenticated")&&CompactTeam(Data.Text(x.Value,"workspace"),"")==label)
                .Select(x=>LoginKey(x.Value)).Distinct().Count();
            return unique>1?CompactTeam(Data.Text(info,"workspace"),LoginKey(info)):label;
        }

        string AccountName(string id)
        {
            if (id == "local-main") id = "manager";
            var alias = DisplayName("account", id);
            if(External(id)&&alias.Length==0)return Data.Text(Data.Map(Data.Get(Agents,id)),"label",ClientName(id));
            if (alias.Length > 0) return alias;
            var team=TeamTitle(id);
            if(team.Length>0)return team;
            var email = ShortIdentity(Data.Text(Identity(id), "identity"));
            if (email.Length > 0) return email;
            var configured = Data.Text(Data.Map(Data.Get(Agents, id)), "label");
            return configured.Length > 0 && configured != "Codex B" && configured != "Codex" ? configured
                : IsRemote(id) ? DeviceName(id) : id == "manager" ? "Codex" : Ui.T("Codex · 待登录","Codex · Sign in");
        }
        string Driver(string id){return Data.Text(Data.Map(Data.Get(Agents,id)),"driver","codex");}
        bool External(string id){return Driver(id)!="codex";}
        string ClientName(string id){return Providers.Name(Driver(id));}
        bool IsRemote(string id) { return id != "manager" && id != "local-main" && String.IsNullOrEmpty(AccountProfile(id)); }
        string DeviceName(string id)
        {
            var slot = Data.Map(Data.Get(Agents, id));
            return DeviceTitle(id == "manager" ? "local" : Data.Text(slot, "device"));
        }

        string LoginSource(string id)
        {
            var email = Data.Text(Identity(id), "identity");
            if (TeamTitle(id).Length>0 || email.Length == 0 || !identities.Any(entry => entry.Key != id && String.Equals(email, Data.Text(entry.Value, "identity"), StringComparison.OrdinalIgnoreCase))) return "";
            return id == "manager" ? " · 桌面会话" : " · 独立执行端";
        }

        string RegisterManager(IDictionary<string, object> group)
        {
            var item = Data.Map(Data.Get(group, "project"));
            var key = "manager/" + Data.Text(group, "id");
            chats[key] = new ChatLink { Account = Data.Text(item, "manager", "manager"), Thread = Data.Text(item, "thread"),
                Title = Data.Text(item, "title", "MergeBees 任务"), Cwd = Data.Text(item,"cwd"), IsManager = true };
            return key;
        }

        string expandedActivity;
        void RenderBoard()
        {
            var before=board.Content as ScrollViewer;
            var scrollId=page=="swarm"?"swarm/"+selectedSwarm:page;
            var offset=before!=null && (string)before.Tag==scrollId?before.VerticalOffset:0;
            CloseFlyout();
            appearanceDirty = false;
            firstPreview = null;
            recents.Content = null;
            rail.Width = collapsed ? 55 : 201;
            recents.Visibility=collapsed?Visibility.Collapsed:Visibility.Visible;
            toolbar.Content = null;
            if(page=="skills"){board.Content=SkillPage();return;}
            var content = page == "devices" ? Management() : page == "sessions" ? SessionPage() : page == "swarms" ? SwarmCards() : page == "swarm" ? SwarmDetails() : AccountCards();
            content.MaxWidth = page=="devices"?690:880;
            content.Margin = page=="swarm"?new Thickness(12,10,12,16):new Thickness(21,10,21,18);
            var scrollbar = Scroll(content);
            scrollbar.ScrollChanged += delegate(object sender, ScrollChangedEventArgs e) { if (e.VerticalChange != 0 || e.HorizontalChange != 0) CloseFlyout(); };
            scrollbar.Tag=scrollId;board.Content = scrollbar;
            if(offset>0)scrollbar.ScrollToVerticalOffset(offset);
        }

        FrameworkElement ProviderBadge(string accountId="manager",string provider=null)
        {
            return Providers.Icon(provider??Driver(accountId),17);
        }

        IDictionary<string, object> AccountData(string id) { return Data.Map(Data.Get(Data.Map(Data.Get(state, "accounts")), id)); }

        object[] AccountLimits(string id)
        {
            var live = Data.List(Identity(id), "limits");
            if(!IsRemote(id))return live.Where(l=>(Data.Number(Data.Map(l),"resetsAt")??Int64.MaxValue)>DateTimeOffset.UtcNow.ToUnixTimeSeconds()).ToArray();
            return live.Length>0?live:Data.List(AccountData(id),"limits");
        }

        string AccountStatus(string id)
        {
            if(!IsRemote(id)&&Providers.Api(Driver(id)))return Data.Flag(Identity(id),"authenticated")?Ui.T("已配置","Configured"):Ui.T("未配置","Not set");
            if (id == "manager") return Data.Flag(Identity(id), "authenticated") ? Ui.T("已登录","Signed in") : Ui.T("等待登录状态","Checking sign-in");
            if (id == "local-main") return AccountStatus("manager");
            var slot = Data.Map(Data.Get(Agents, id));
            var worker = Worker(slot);
            if (!Available(slot)) return Ui.T("已停用","Disabled");
            if (Data.Online(worker)) return Data.Flag(worker, "quotaBlocked") ? Ui.T("额度已用完","Limit reached") : Data.Flag(worker, "healthy") ? Ui.T("可接单","Ready") : Ui.T("等待登录","Sign-in required");
            return Data.Flag(Identity(id), "authenticated") ? Ui.T("已登录","Signed in") : IsRemote(id) ? Ui.T("等待设备连接","Waiting for device") : Ui.T("未登录","Signed out");
        }

        FrameworkElement AccountPreview(string id)
        {
            var local=!External(id)&&!IsRemote(id);
            var loading=quotaReads.Contains(id);
            var workspace=Data.Text(Identity(id),"workspace");
            var name=OneLine(workspace.Length>0?workspace:ClientName(id),14);
            var head=Horizontal();
            if(local&&Data.Flag(Identity(id),"authenticated")){
                var refresh=Tool(Ui.T("刷新额度","Refresh usage"),"\uE72C",delegate{RefreshQuotaOnly(id);});
                refresh.IsEnabled=!loading;head.Children.Add(refresh);
            }
            var view=Palette.Stack(Palette.Pair(name,head));
            if(local && LoginKey(Identity(id)).Length==64){
                var count=identities.Count(row=>!External(row.Key)&&row.Key!="local-main"&&LoginKey(row.Value)==LoginKey(Identity(id)));
                if(count>1)view.Children.Add(OneLine(count+" 份登录指向同一工作区 · 共用额度",12,Palette.Muted));
            }
            view.Tag="limits/"+id;
            var quota = Palette.Stack();
            quota.Margin = new Thickness(0, 10, 0, 4);
            if (IsRemote(id) || Data.Flag(Identity(id), "authenticated"))
                foreach (var item in AccountLimits(id).Select(Data.Map)) {
                    quota.Children.Add(QuotaLine(item,true));
                }
            if (quota.Children.Count == 0){
                string hint=Providers.Api(Driver(id))?Data.Text(Identity(id),"identity",Ui.T("未配置模型","No model selected")):External(id)?Ui.T("请在原客户端查看额度","Check limits in the original app"):IsRemote(id)?Ui.T("等待设备上报额度","Waiting for device"):!Data.Flag(Identity(id),"authenticated")?Ui.T("登录后显示额度","Sign in to check limits"):loading?Ui.T("正在同步额度…","Checking limits…"):quotaErrors.Contains(id)?Ui.T("额度暂未返回，将自动重试","Limits unavailable. Retrying…"):Ui.T("Codex 未返回额度窗口","No limit data from Codex");
                quota.Children.Add(Palette.Text(hint,13,Palette.Faint));
            }
            else if(quotaStale.Contains(id)){
                quota.Children.Add(Palette.Text("上次更新  "+Data.Text(Identity(id),"synced"),12,Palette.Faint));
            }
            else if (Data.List(Identity(id), "limits").Length == 0 && (!IsRemote(id) || !Data.Online(Data.Map(Data.Get(Workers, id)))))
            {
                var synced = Data.Time(AccountData(id), "at");
                quota.Children.Add(Palette.Text(synced.HasValue ? "上次同步 " + synced.Value.ToLocalTime().ToString("M/d HH:mm") : "上次同步的额度", 11, Palette.Faint));
            }
            view.Children.Add(quota);
            var signed=Data.Flag(Identity(id),"authenticated");
            var actions=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
            actions.Children.Add(Small(Ui.T("账号设置","Settings"), delegate { ConfigureAccount(id); }));
            if(signed||IsRemote(id))actions.Children.Add(Small(Ui.T("聊天记录  ↗","Chats  ↗"), delegate { OpenAccount(id); }));
            if(page=="devices" && id!="manager"){
                var slot=Data.Map(Data.Get(Agents,id));
                if(IsRemote(id))actions.Children.Add(PairingAction(id));
                else if(!signed)actions.Children.Add(Small(Ui.T("登录","Sign in"),delegate{
                    CloseFlyout();
                    if(Providers.Api(Driver(id)))Observe(delegate{return ConfigureApi(Driver(id),id);});
                    else if(External(id))Observe(delegate{return ConnectLocalApp(Driver(id));});
                    else Observe(delegate{return SignInAgain(id);});
                }));
                else if(Data.Online(Worker(slot)))actions.Children.Add(OneLine("执行端在线",12,Palette.Mint));
                else actions.Children.Add(Small(Ui.T("启动执行端","Start worker"),async delegate{
                    CloseFlyout();await Act(async delegate{Notify(await runtime.StartAgent(state,slot));});
                }));
                actions.Children.Add(Toggle("agents",id,Data.Flag(slot,"enabled")));
            }
            foreach(FrameworkElement a in actions.Children){
                a.HorizontalAlignment=HorizontalAlignment.Stretch;a.Margin=new Thickness(3);
                a.Height=30;
                var button=a as Button;
                if(button!=null){button.Padding=new Thickness(3,0,3,0);button.FontSize=13;}
            }
            actions.Margin=new Thickness(-3,4,-3,-3);
            view.Children.Add(actions);
            return view;
        }

        static StackPanel QuotaLine(IDictionary<string, object> limit, bool showReset = false)
        {
            var minutes = Data.Number(limit, "minutes") ?? 0;
            var used = Data.Number(limit, "used");
            var remaining = used.HasValue ? (long?)Math.Max(0, Math.Min(100, 100 - used.Value)) : null;
            var label = minutes == 0 ? Ui.T("额度","Usage") : minutes % 1440 == 0 ? minutes / 1440 + Ui.T(" 天额度","-day limit") : minutes / 60 + Ui.T(" 小时额度","-hour limit");
            var time = Data.Number(limit, "resetsAt");
            var tooltip = time > 0 ? Ui.T("重置于 ","Resets  ") + DateTimeOffset.FromUnixTimeSeconds(time.Value).ToLocalTime().ToString("M/d HH:mm") : Ui.T("暂无重置时间","No reset time");
            var row = Palette.Stack(Palette.Pair(Palette.Text(label, 12, Palette.Muted), Palette.Text(remaining.HasValue ? Ui.T("剩余 ","Left  ") + remaining + "%" : "—", 12, remaining == 0 ? Palette.Amber : Palette.White)), Bar(remaining));
            row.Margin = new Thickness(0, 0, 0, 7);
            if (showReset) row.Children.Add(Palette.Text(tooltip, 11, Palette.Faint));
            return row;
        }

        static Grid Bar(long? remaining)
        {
            var track = new Grid { Height = 4, Margin = new Thickness(0, 3, 0, 0) };
            var background = new Border { CornerRadius = new CornerRadius(3), Background = Palette.Inset };
            track.Children.Add(background);
            if (remaining > 0)
            {
                track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(remaining.Value, GridUnitType.Star) });
                track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 - remaining.Value, GridUnitType.Star) });
                Grid.SetColumnSpan(background, 2);
                track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = remaining < 15 ? Palette.Amber : Palette.Mint });
            }
            return track;
        }

        void OpenAccount(string id)
        {
            selectedAccount = id;
            Navigate("sessions");
            if (!histories.ContainsKey(id)) ObserveSession(id);
            else ShowRecent(id);
        }

        async void ObserveSession(string id) { await LoadSessions(id); }

        void ShowRecent(string account)
        {
            object[] entries;
            if (page != "sessions" || selectedAccount != account || conversation != null) return;
            entries=AccountHistory(account);
            if (entries.Length > 0)
            {
                var key = entries.Select(row=>Data.Text(Data.Map(row),"_origin",account)+"/"+Data.Text(Data.Map(row),"id")).FirstOrDefault(k=>chats.ContainsKey(k)&&!hidden.Contains("chat/"+k));
                if(key!=null && Chat(key).Account==account)OpenChat(key,false);
                else if(key!=null)NewSolo(account);
                else if(!IsRemote(account)&&!External(account))NewSolo(account);
            }
            else if (!IsRemote(account) && !External(account)) NewSolo(account);
        }

        async Task LoadSessions(string id)
        {
            int generation=profileVersion;
            if (!historyLoading.Add(id)) return;
            if (page == "sessions" && selectedAccount == id) RenderBoard();
            try
            {
                historyErrors.Remove(id);
                if (IsRemote(id) || External(id))
                {
                    histories[id] = Swarms.SelectMany(group => Data.Map(Data.Get(group, "runs")).Values.Select(Data.Map).Select(run => new { group, run }))
                        .Where(item => Data.Text(item.run, "worker") == id && Data.Text(item.run, "thread").Length > 0)
                        .GroupBy(item => Data.Text(item.run, "thread")).Select(items => items.Last()).Select(item => (object)new Dictionary<string, object> {
                            { "id", Data.Text(item.run, "thread") }, { "attempt", Data.Text(item.run, "id") }, { "title", Data.Text(Data.Map(Data.Get(Data.Map(Data.Get(item.group, "tasks")), Data.Text(item.run, "task"))), "title", "MergeBees 执行会话") }
                        }).ToArray();
                    return;
                }
                var pinned = Swarms.Select(group => Data.Map(Data.Get(group, "project"))).FirstOrDefault(item => Data.Text(item, "manager", "manager") == id);
                var current = await runtime.Sessions(AccountProfile(id), pinned == null ? null : Data.Text(pinned, "thread"));
                if(generation!=profileVersion)return;
                histories[id] = Data.List(current, "sessions");
            }
            catch (Exception error) { historyErrors[id] = error.Message; }
            finally
            {
                historyLoading.Remove(id);
                if(generation==profileVersion)recentRead[id]=DateTime.UtcNow;
                if (page=="accounts" && dismiss==null && openTarget==null && hoverTarget==null) RenderBoard();
                else if(page=="accounts")appearanceDirty=true;
                if (page == "sessions" && LocalSources(selectedAccount).Contains(id)) RenderBoard();
                ShowRecent(id);
            }
        }

        readonly Dictionary<string,string> sessionSearch=new Dictionary<string,string>();
        StackPanel SessionPage()
        {
            var account = selectedAccount;
            var controls = Horizontal(Tool(Ui.T("刷新","Refresh"),"\uE72C",async delegate { await Task.WhenAll(LocalSources(account).Select(LoadSessions)); }));
            if(!IsRemote(account)&&Providers.Api(Driver(account)))controls.Children.Add(Small(Ui.T("模型配置","Settings"),delegate{Observe(delegate{return ConfigureApi(Driver(account),account);});}));
            else if (!IsRemote(account)&&External(account)) controls.Children.Add(Small("打开 "+ClientName(account),delegate{var file=ClientPath(ClientName(account));if(file!=null)System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file){UseShellExecute=true,WorkingDirectory=runtime.Root});else OpenClient(ClientName(account));}));
            else if (!IsRemote(account)) controls.Children.Add(CreateButton(Ui.T("新聊天","New chat"), delegate { NewSolo(account); }));
            toolbar.Content = Toolbar(AccountName(account), controls);
            var intro = Palette.Stack();
            var search = Input(false);
            string priorQuery;
            if(sessionSearch.TryGetValue(account,out priorQuery))search.Text=priorQuery;
            var box=FindBox(search,Ui.T("搜索历史对话","Search chats"));
            var list=Palette.Stack();
            list.Margin = new Thickness(0,6,0,0);
            intro.Children.Add(list);
            object[] records;
            records=AccountHistory(account);
            Action filter = delegate {
                sessionSearch[account]=search.Text;
                list.Children.Clear();
                if (records == null || records.Length == 0)
                {
                    if(historyLoading.Contains(account))list.Children.Add(LoadingThreads());
                    else {
                        var captionEmpty=Palette.Text(historyErrors.ContainsKey(account)?Ui.T("对话没加载出来，点刷新再试一次。","The chats didn’t load. Try refreshing."):Ui.T("还没聊过，开个新聊天吧。","No chats yet. Start one when you’re ready."),12,Palette.Faint);
                        captionEmpty.Margin=new Thickness(9,8,0,0);list.Children.Add(captionEmpty);
                    }
                    return;
                }
                var section = "";
                var sources=records.Select(r=>Data.Text(Data.Map(r),"_origin",account)).Distinct().ToArray();
                if(sources.Length==1&&sources[0]!=account){
                    var label=OneLine("来自 "+AccountName(sources[0]),13,Palette.Teal);label.Margin=new Thickness(9,6,0,0);list.Children.Add(label);
                }
                foreach (var item in records.Select(Data.Map))
                {
                    var title = Data.Text(item, "title", "未命名会话");
                    if (title.IndexOf(search.Text.Trim(), StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var id = Data.Text(item, "id");
                    var owner=Data.Text(item,"_origin",account);
                    var key = owner + "/" + id;
                    if(hidden.Contains("chat/"+key)) continue;
                    var path = Data.Text(item, "cwd");
                    chats[key] = new ChatLink { Account = owner, Thread = id, Title = title, Cwd = path, Attempt = Data.Text(item, "attempt"), Remote = IsRemote(account)||External(account) };
                    var stamp = Data.Number(item, "updatedAt") ?? 0;
                    var date = stamp > 0 ? DateTimeOffset.FromUnixTimeSeconds(stamp).LocalDateTime : DateTime.MinValue;
                    var days = (DateTime.Today - date.Date).TotalDays;
                    var group = days < 1 ? Ui.T("今天","Today") : days < 2 ? Ui.T("昨天","Yesterday") : days < 7 ? Ui.T("近七天","Past week") : Ui.T("更早","Earlier");
                    if (section != group)
                    {
                        section = group;
                        var label = Palette.Text(group, 12, Palette.Faint);
                        label.Margin = new Thickness(9, 10, 0, 4);
                        list.Children.Add(label);
                    }
                    var time = Palette.Text(stamp == 0 ? "" : date.ToString(days < 2 ? "HH:mm" : "M/d"), 12, Palette.Faint);
                    var caption = OneLine(title, 13);
                    if(sources.Length>1&&owner!=account){time.Text=AccountName(owner);time.Foreground=Palette.Muted;}
                    caption.Margin = new Thickness(0, 0, 6, 0);
                    var row = Surface(Palette.Pair(caption, time), delegate { if(owner!=account)ResumeRecord(owner,id);else OpenChat(key,false); }, 9);
                    row.Padding = new Thickness(8, 6, 8, 6);
                    row.Background = conversation == key ? Palette.AccentBack : Brushes.Transparent;
                    row.Tag = key;
                    row.ContextMenu=Menu(Option("继续聊天",delegate{OpenChat(key,false);}),
                        (IsRemote(account)||External(account))?null:Option(Ui.T("发起协作","Start task"),delegate{Observe(delegate{return CreateSwarm(Chat(key));});}),
                        Option("复制标题",delegate{CopyText(title);}),
                        Option(Ui.T("从列表移除","Remove from list"),delegate{if(conversation==key)CloseChat();HideItem("chat/"+key);}));
                    row.BorderBrush = Brushes.Transparent;
                    row.ToolTip = title + (path.Length > 0 ? "\n" + path : "");
                    System.Windows.Automation.AutomationProperties.SetName(row, "打开会话 " + title);
                    DoubleChat(row, key);
                    list.Children.Add(row);
                }
                if (list.Children.Count == 0) list.Children.Add(Palette.Text("没有匹配的对话", 13, Palette.Faint));
            };
            search.TextChanged += delegate { filter(); };
            filter();

            if(External(account) && (records==null||records.Length==0))return Palette.Stack(Palette.Text("此账号还没有协作记录。可在新建任务时选择它参与执行。",13,Palette.Faint));
            var history = Scroll(intro);
            var dock=new DockPanel{Margin=new Thickness(11,10,11,0)};
            DockPanel.SetDock(box,Dock.Top);dock.Children.Add(box);dock.Children.Add(history);
            recents.Content = dock;
            return Palette.Stack();
        }

        void NewSolo(string account)
        {
            var key = "solo/" + Guid.NewGuid().ToString("N");
            chats[key] = new ChatLink { Account = account, Thread = "", Title = "独立聊天", Cwd = runtime.Root };
            OpenChat(key, false);
            composer.Focus();
        }

        StackPanel SwarmCards()
        {
            toolbar.Content = Toolbar(Ui.T("协作任务","Tasks"), TaskActions());
            var body = Palette.Stack();
            var grid = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var group in Swarms)
            {
                var id = Data.Text(group, "id");
                var project = Data.Map(Data.Get(group, "project"));
                var children = Data.Map(Data.Get(group, "tasks")).Values.Select(Data.Map).ToArray();
                var completed = children.Count(item => Data.Text(item, "status") == "done");
                var running = children.Count(item => Data.Text(item, "status") == "running");
                if(hidden.Contains("task/"+id)!=showHiddenTasks)continue;
                var title=Data.Text(project,"title");
                var name=AccentText(title,14);
                name.Margin=new Thickness(0,0,0,9);
                var main=Palette.Stack(name,Fleet(group,children,true));
                var card=Surface(main,delegate{OpenProject(id);},10);
                card.Width=222;card.Height=92;card.Background=CardGlass();
                card.Padding=new Thickness(14,10,14,11);
                card.Margin=new Thickness(0,0,11,10);
                card.ContextMenu=showHiddenTasks?Menu(Option("打开任务",delegate{OpenProject(id);}),Option("恢复到列表",delegate{HideItem("task/"+id,false);})):Menu(Option("打开任务",delegate{OpenProject(id);}),Option("复制名称",delegate{CopyText(title);}),
                    Option(Ui.T("从列表移除","Remove from list"),delegate{if(Confirm(Ui.T("从列表移除","Remove from list"),title+" 的工作记录和代码将保留。",Ui.T("移除","Remove")))HideItem("task/"+id);}));
                AttachFlyout(card, delegate { return ActivityPreview(group, children, completed, running); }, true);
                System.Windows.Automation.AutomationProperties.SetName(card, "打开任务 " + Data.Text(project, "title"));
                grid.Children.Add(card);
            }
            if (grid.Children.Count == 0 && !showHiddenTasks) {
                var example=DispatchExample();
                var empty=Palette.Stack(Flight(),OneLine(Ui.T("把对话变成协作","Start working together"),18),example,
                    OneLine(Ui.T("在 Codex 的消息前加 $swarm，就能从原对话派工。","Start a message with $swarm to dispatch from Codex."),13,Palette.Faint));
                foreach(FrameworkElement element in empty.Children){element.HorizontalAlignment=HorizontalAlignment.Center;element.Margin=new Thickness(0,0,0,9);}
                example.Margin=new Thickness(0,4,0,8);
                empty.Margin=new Thickness(0,Math.Max(0,(ActualHeight-410)*.38),0,0);body.Children.Add(empty);
            }
            body.Children.Add(grid);
            return body;
        }

        FrameworkElement ActivityPreview(IDictionary<string, object> group, IDictionary<string, object>[] children, int completed, int running)
        {
            var panel = Palette.Stack(Palette.Pair(Palette.Text(NeedsRecovery(group)?Ui.T("协作已暂停","Paused"):Stage(group), 13, Palette.White, true), Ring(completed, children.Length, running > 0, 31)));
            foreach (var item in children.Take(4))
            {
                var row = Palette.Stack(Palette.Text(Data.Text(item, "title"), 12, Palette.White, true), Palette.Text(ChildStatus(group, item), 11, Palette.Muted));
                row.Margin = new Thickness(0, 7, 0, 0);
                panel.Children.Add(row);
            }
            return panel;
        }

        StackPanel SwarmDetails()
        {
            var group = Swarms.FirstOrDefault(item => Data.Text(item, "id") == selectedSwarm);
            if (group == null) return SwarmCards();
            var project = Data.Map(Data.Get(group, "project"));
            toolbar.Content=Toolbar(Data.Text(project,"title"),new Border());
            var children=Data.Map(Data.Get(group,"tasks")).Values.Select(Data.Map).ToArray();
            var lanes=children.Select((item,i)=>ChildActivity(group,item,i)).ToArray();
            var content=Palette.Stack(DispatchMap(group,children,lanes));
            
            if(children.Length==0)content.Children.Add(Palette.Text(Ui.T("分好的任务会出现在这里。","Tasks will show up here as they’re assigned."),13,Palette.Faint));
            var log=Palette.Stack();TaskLog(log,group);
            if(log.Children.Count>0){
                log.Children.RemoveAt(0);
                var expand=Small(Ui.T("查看活动记录","Activity log"),null);
                expand.HorizontalAlignment=HorizontalAlignment.Left;
                expand.Background=Brushes.Transparent;expand.BorderThickness=new Thickness(0);expand.FontSize=12;expand.Foreground=Palette.Faint;
                log.Visibility=expandedActivity==selectedSwarm?Visibility.Visible:Visibility.Collapsed;
                if(log.Visibility==Visibility.Visible)expand.Content=Ui.T("收起活动记录","Hide activity");
                expand.Click+=delegate{
                    log.Visibility=log.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
                    expandedActivity=log.Visibility==Visibility.Visible?selectedSwarm:null;
                    expand.Content=log.Visibility==Visibility.Visible?Ui.T("收起活动记录","Hide activity"):Ui.T("查看活动记录","Activity log");
                };
                content.Children.Add(expand);content.Children.Add(log);
            }
            return content;
        }

        FrameworkElement ChildActivity(IDictionary<string, object> group, IDictionary<string, object> item,int index)
        {
            var status = Data.Text(item, "status");
            var title=Data.Text(item,"title");
            var slot=Data.Text(item,"target");
            bool stale=slot.Length==0||!Agents.ContainsKey(slot)||!LoginMatches(group,slot)||(NeedsRecovery(group)&&!ReadyWorker(slot)&&status!="done"&&status!="running");
            var assigned=stale?(slot.Length==0?Ui.T("原连接已移除","Removed"):Ui.T("原连接已失效","Offline")):AccountName(slot);
            var row=Surface(WorkerLeaf(slot,status,title,stale),null,12);
            row.Height=79;row.Padding=new Thickness(1,0,1,0);
            row.BorderThickness=new Thickness(0);row.Background=Brushes.Transparent;
            System.Windows.Automation.AutomationProperties.SetName(row,"查看任务 "+title);
            Func<bool,FrameworkElement> details=delegate(bool full){
                var history=Data.List(item,"history");
                var run=Data.Map(Data.Get(Data.Map(Data.Get(group,"runs")),history.Length>0?Convert.ToString(history.Last()):""));
                var description=Data.Text(item,"brief");
                if(!full && description.Length>110)description=description.Substring(0,110)+"…";
                var model=Data.Text(run,"model");
                var value=Palette.Stack();
                var head=new DockPanel();
                if(!stale){var logoMark=ProviderBadge(slot);logoMark.Margin=new Thickness(0,0,9,0);head.Children.Add(logoMark);}
                head.Children.Add(Palette.Stack(OneLine(assigned,13),OneLine(stale?Ui.T("恢复后由主会话重新派发","Resume to let the lead reassign this task"):ClientName(slot)+" · "+Data.Text(run,"machine",DeviceName(slot)),12,Palette.Faint)));
                head.Margin=new Thickness(0,0,0,8);value.Children.Add(head);
                if(model.Length>0)value.Children.Add(Palette.Text(model+(Data.Text(run,"effort").Length>0?" · "+Data.Text(run,"effort"):""),12,Palette.Muted));
                value.Children.Add(Palette.Text(title,13,Palette.Body));
                if(full && description.Length>0)value.Children.Add(Palette.Text(description,12,Palette.Muted));
                if(Data.Number(run,"revision")==Data.Number(item,"revision")){
                    foreach(var upstream in Data.List(run,"dependencies").Select(Data.Map)){
                        var commit=Data.Text(upstream,"commit");
                        if(commit.Length>=8)value.Children.Add(OneLine(Ui.T("已接收 ","Received ")+Data.Text(upstream,"title",Data.Text(upstream,"task"))+" · "+commit.Substring(0,8),12,Palette.Muted));
                    }
                }
                var action=Data.Text(run,"activity");
                var currentActivity=action.Length>0 && Data.Number(run,"revision")==Data.Number(item,"revision") &&
                    (status=="running"||status=="failed") && Data.Text(item,"handoffError").Length==0;
                if(!stale||Data.List(item,"dependsOn").Length>0)value.Children.Add(Palette.Text(currentActivity?Human(action):ChildStatus(group,item),12,StateColor(status)));
                return value;
            };
            row.Click+=delegate{InspectAssignment(title,delegate{return details(true);});};
            AttachFlyout(row,delegate{return details(false);},true);
            row.ContextMenu=Menu(Option("复制任务说明",delegate{CopyText(Data.Text(item,"brief",Data.Text(item,"title")));}));
            return row;
        }

        static Grid Ring(int completed, int total, bool active, double size, bool number = true)
        {
            var root = new Grid { Width = size, Height = size };
            var stroke = size <= 34 ? 2 : 3.2;
            root.Children.Add(new Ellipse { Stroke = Palette.Border, StrokeThickness = stroke });
            var center = size / 2;
            var radius = (size - stroke) / 2;
            var angle = active ? 86 : total == 0 ? 0 : 359.99 * Math.Min(1, (double)completed / total);
            if (angle > 0)
            {
                var rad = angle * Math.PI / 180;
                var figure = new PathFigure { StartPoint = new Point(center, stroke / 2), IsFilled = false };
                figure.Segments.Add(new ArcSegment(new Point(center + radius * Math.Sin(rad), center - radius * Math.Cos(rad)), new Size(radius, radius), 0, angle > 180, SweepDirection.Clockwise, true));
                var geometry = new PathGeometry();
                geometry.Figures.Add(figure);
                var path = new System.Windows.Shapes.Path { Data = geometry, Stroke = active ? Palette.Accent : Palette.Mint, StrokeThickness = stroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransformOrigin = new Point(.5, .5) };
                root.Children.Add(path);
                if (active && SystemParameters.ClientAreaAnimation)
                {
                    var spin = new RotateTransform();
                    path.RenderTransform = spin;
                    spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.6)) { RepeatBehavior = RepeatBehavior.Forever });
                }
            }
            if (number)
            {
                var label = Palette.Text(total == 0 ? "—" : completed + "/" + total, size <= 32 ? 9 : 11, Palette.White, true);
                label.HorizontalAlignment = HorizontalAlignment.Center;
                label.VerticalAlignment = VerticalAlignment.Center;
                root.Children.Add(label);
            }
            return root;
        }

        string ChildStatus(IDictionary<string, object> group, IDictionary<string, object> child)
        {
            var status=Data.Text(child,"status");
            var error=Data.Text(child,"handoffError");
            if(error.Length>0)return error;
            if(status=="planned"||status=="queued"){
                var tasks=Data.Map(Data.Get(group,"tasks"));
                var waiting=Data.List(child,"dependsOn").Select(id=>Data.Map(Data.Get(tasks,Convert.ToString(id))))
                    .Where(task=>Data.Text(task,"status")!="done"||Data.Text(task,"head").Length==0)
                    .Select(task=>Data.Text(task,"title",Data.Text(task,"id"))).ToArray();
                if(waiting.Length>0)return Ui.T("等待交付 · ","Waiting for · ")+string.Join(" / ",waiting);
            }
            if (status == "running")
            {
                var history = Data.List(child, "history");
                if (history.Length > 0)
                {
                    var run = Data.Map(Data.Get(Data.Map(Data.Get(group, "runs")), Convert.ToString(history.Last())));
                    var active=Data.Text(run,"activity");
                    if(active.Length>0)return Human(active);
                }
            }
            return TaskStatus(child);
        }

        static string Stage(IDictionary<string, object> group)
        {
            var children = Data.Map(Data.Get(group, "tasks")).Values.Select(Data.Map).ToArray();
            var merge = Data.Map(Data.Get(group, "integration"));
            if (!Data.Flag(merge, "stale") && Data.Flag(merge, "ok")) return Ui.T("已验收","Verified");
            if (!Data.Flag(merge, "stale") && Data.Flag(merge, "review")) return Ui.T("已合并，待验收","In review");
            if (children.Length == 0) return Ui.T("等待派发","Planning");
            if (children.Any(item => Data.Text(item, "status") == "running")) return Ui.T("执行中","Running");
            if (children.All(item => Data.Text(item, "status") == "done")) return Ui.T("待合并","Ready to merge");
            if (children.Any(item => Data.Text(item, "status") == "failed")) return Ui.T("需要处理","Needs attention");
            return Ui.T("等待执行","Queued");
        }

        async Task CreateSwarm(ChatLink reference,TaskDraft draft=null,Action previous=null)
        {
            if (reference.Remote) return;
            bool fresh=String.IsNullOrEmpty(reference.Thread);
            var generation=profileVersion;
            var name = Input(false);
            name.Text = reference.Title.Length <= 80 ? reference.Title : reference.Title.Substring(0, 80);
            var path = Input(false);
            path.Text = fresh ? "" : String.IsNullOrWhiteSpace(reference.Cwd) ? runtime.Root : reference.Cwd;
            var intent = Input(true);
            if(draft!=null){
                intent.Text=draft.Goal;
                if(draft.Source==reference.Account+"/"+reference.Thread){name.Text=draft.Name;path.Text=draft.Path;}
            }
            intent.AcceptsReturn = true;
            intent.Height = 62;
            intent.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            intent.Loaded += delegate { intent.Focus(); };
            var options = new Dictionary<string,int>();
            var fields=OrderForm(intent,name,path,options,draft,reference.Account);
            var skills=SkillsForManager();

            if (!Sheet(Ui.T("设置协作任务","Set up your team"), fresh?AccountName(reference.Account)+Ui.T("  ·  新建会话","  ·  New chat"):Ui.T("继续  ·  ","Continue  ·  ")+(reference.Title.Length>32?reference.Title.Substring(0,32)+"…":reference.Title), null, fields, Ui.T("开始协作","Start"), delegate {
                if (!options.Values.Any(n => n > 0)) return Ui.T("先勾一个能接任务的帮手。","Pick at least one available worker.");
                if(fresh && String.IsNullOrWhiteSpace(name.Text)) name.Text=new string(intent.Text.Trim().Take(42).ToArray()).Replace("\n"," ").Replace("\r"," ");
                if (String.IsNullOrWhiteSpace(intent.Text) || String.IsNullOrWhiteSpace(name.Text)) return Ui.T("给任务起个名字，再说说这次要做什么。","Name the task and describe what you want to do.");
                if (name.Text.Trim().Length>90)return Ui.T("任务名太长了，缩到 90 字以内就行。","Keep the task name to 90 characters or fewer.");
                if (!System.IO.Directory.Exists(path.Text.Trim())||!System.IO.Path.IsPathRooted(path.Text.Trim()))return Ui.T("用「浏览」选一个已有的 Git 项目。","Use Browse to choose an existing Git project.");
                var repo=new System.IO.DirectoryInfo(path.Text.Trim());
                while(repo!=null && !System.IO.Directory.Exists(System.IO.Path.Combine(repo.FullName,".git")) && !System.IO.File.Exists(System.IO.Path.Combine(repo.FullName,".git")))repo=repo.Parent;
                if(repo==null)return Ui.T("这里没找到 Git 仓库。换一个有提交记录的项目目录。","There’s no Git repository here. Choose a project with at least one commit.");
                if (intent.Text.Length + path.Text.Length + skills.Length > 2350) return "目标和选中的技能超过单条消息长度，请精简后重试。";
                return "";
            },null,previous==null?null:(Action)delegate{
                draft.Source=reference.Account+"/"+reference.Thread;
                draft.Limits=options;draft.Goal=intent.Text;draft.Name=name.Text;draft.Path=path.Text;previous();
            })) return;
            var pool = options.Where(item => item.Value > 0).ToDictionary(item => item.Key, item => item.Value);
            try
            {
                if(generation!=profileVersion)throw new InvalidOperationException("账号已切换，请重新确认主会话和执行账号。");
                await VerifyLogin(reference.Account);
                foreach(var worker in pool.Keys){var login=worker=="local-main"?"manager":worker;if(login!=reference.Account)await VerifyLogin(login);}
                if (pool.ContainsKey("local-main")) await runtime.Admin("/api/primary-worker", new {});
                var snapshot = await runtime.Read();
                var slots = Data.Map(Data.Get(Data.Map(Data.Get(snapshot, "roster")), "agents"));
                var bindings=new Dictionary<string,string>();
                foreach(var key in pool.Keys.Concat(new[]{reference.Account})){
                    var account=key=="local-main"?"manager":key;
                    var fingerprint=Data.Text(Identity(account),"loginKey");
                    if(!IsRemote(account)&&fingerprint.Length==64)bindings[key]=fingerprint;
                }
                if(fresh){
                    Notify(Ui.T("正在创建项目会话…","Creating project chat…"),false,true);
                    try {
                        var opened=await runtime.NewChat(AccountProfile(reference.Account), "建立项目会话「"+name.Text.Trim()+"」。只确认项目路径，等待后续派工，不要修改文件。",path.Text.Trim());
                        reference.Thread=Data.Text(opened,"thread");
                        if(String.IsNullOrWhiteSpace(reference.Thread))throw new InvalidOperationException(Ui.T("新会话未创建，请检查账号状态。","Chat creation failed. Check your account."));
                        if(generation!=profileVersion)throw new InvalidOperationException(Ui.T("账号已切换，请重新选择。","Account changed. Select it again."));
                    } finally { CloseNotice(); }
                }
                var result = await runtime.Admin("/api/swarm-create", new { title = name.Text.Trim(), requirement = intent.Text.Trim(), cwd = path.Text.Trim(), thread = reference.Thread, manager = reference.Account, pool,bindings });
                var created = Data.Text(result, "id");
                showHiddenTasks=false;
                state = await runtime.Read();
                OpenProject(created);
                foreach (var worker in pool.Keys)
                {
                    var slot = Data.Map(Data.Get(slots, worker));
                    if (Data.Text(slot, "device") == "local") await runtime.StartAgent(snapshot, slot);
                }

                var command = "node \"" + System.IO.Path.Combine(runtime.Root, "cli.mjs") + "\" swarm-plan --workspace " + created + " --file <计划.json>";
                var crew=string.Join("、",pool.Keys.Select(key=>key+" ("+Driver(key=="local-main"?"manager":key)+", 最多 "+pool[key]+" 个 Agent)"));
                var instruction = "请负责 MergeBees 协作任务 " + created + "，项目 " + path.Text.Trim() + "，目标：" + intent.Text.Trim() +
                    "\n根据已有对话和仓库，拆分修改范围互不冲突的工作，最多同时使用 " + pool.Values.Sum() + " 个 Agent。请实际调用 swarm_plan 或运行 " +
                    command + "。tasks 每项提供 id、title、brief 和 scope（相对路径数组，目录以 / 结尾）。需要使用另一任务产出的代码时，用 dependsOn 填它的任务 ID，例如测试依赖接口。保留独立工作并行。执行端为 "+crew+"。可为合适的执行端指定 worker，省略则由 MergeBees 按负载派发。按工作量决定任务数。Codex 的 effort 可选 low、medium、high，重复测试用 low，复杂实现视需要提高。跟进状态，全部交付后调用 swarm_integrate 并检查结果。没有 MCP 时用同一 cli.mjs 的 status 查进度，integrate --workspace "+created+" 合并。仅操作上述任务。" + skills;
                await runtime.Manager(reference.Thread, instruction, AccountProfile(reference.Account));
                await runtime.Admin("/api/swarm-brief", new { workspace = created });
            }
            catch (Exception error) { Alert(ActionError(error)); }
            await Refresh(true);
        }

        static Button Surface(UIElement content, RoutedEventHandler action, double radius = 12)
        {
            var button = Palette.Button("", action, Palette.Panel, null, radius);
            button.Content = content;
            button.Padding = new Thickness(13);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            return button;
        }

        static FrameworkElement Heading(string title, UIElement controls)
        {
            var row = Palette.Pair(Palette.Text(title, 24, Palette.White, true), controls);
            row.Margin = new Thickness(0, 0, 0, 12);
            return row;
        }

        static Button Breadcrumb(string title, RoutedEventHandler back)
        {
            var button = Small("‹  " + title, back);
            button.HorizontalAlignment = HorizontalAlignment.Left;
            button.Margin = new Thickness(0, 0, 0, 6);
            return button;
        }
    }
}
