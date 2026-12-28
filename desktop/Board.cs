using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Windows.Markup;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;

namespace SwarmDesktop
{
    sealed partial class Board : Window
    {
        void RenderInline(TextBlock view, string text)
        {
            text=Regex.Replace(text,@"(?m)^[ \t]*[-+*][ \t]+","  •   ");
            text=Regex.Replace(text,@"\*\*(\[.+?\]\((?:<[^>\n]+>|[^\s)]+)\))\*\*","$1");
            text=Regex.Replace(text,@"(?m)^#{1,5} (.+)$","**$1**");
            var matches = Regex.Matches(text, @"(!)?\[([^\]\n]+)\]\((<[^>\n]+>|[^\s)]+)\)|\*\*([^*\n]+)\*\*|`([^`\n]+)`");
            var last = 0;
            foreach (Match item in matches)
            {
                view.Inlines.Add(new Run(text.Substring(last, item.Index - last)));
                if (item.Groups[2].Success)
                {
                    var caption = (item.Groups[1].Success ? "附件 · " : "") + item.Groups[2].Value;
                    var target = item.Groups[3].Value.Trim('<', '>');
                    var link = new Hyperlink(new Run(caption)) { Foreground = Palette.Blue, ToolTip = target };
                    link.Click += delegate
                    {
                        try
                        {
                            Uri url;
                            if (Uri.TryCreate(target, UriKind.Absolute, out url) && (url.Scheme == "https" || url.Scheme == "http"))
                                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
                            else if (File.Exists(target)) runtime.OpenFolder(target);
                            else Alert("这个链接在本机不可用。");
                        }
                        catch (Exception error) { Alert(ActionError(error)); }
                    };
                    view.Inlines.Add(link);
                }
                else if (item.Groups[4].Success) view.Inlines.Add(new Run(item.Groups[4].Value){FontWeight=FontWeights.SemiBold,Foreground=Palette.White});
                else view.Inlines.Add(new Run(item.Groups[5].Value) { FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"), Foreground = Palette.Accent });
                last = item.Index + item.Length;
            }
            view.Inlines.Add(new Run(text.Substring(last)));
        }

        StackPanel Management()
        {
            var list=Palette.Stack();
            var addDevice=TitleAction(Ui.T("邀请电脑","Invite device"),"M1.5,2.5 H12.5 V9 H1.5 Z M7,9 V11.5 M4.5,11.5 H9.5",delegate{Observe(AddDevice);});
            var joinHost=TitleAction(Ui.T("加入主机","Join host"),"M7.5,2 H12.5 V12 H7.5 M1.5,7 H9.5 M6.5,4 L9.5,7 L6.5,10",delegate{Observe(JoinHost);});
            var addAccount=CreateButton(Ui.T("添加账号","Add account"),delegate{Observe(AddAgent);});
            var restore=Tool("恢复隐藏的聊天和任务","\uE777",delegate{hidden.RemoveWhere(k=>k.StartsWith("chat/")||k.StartsWith("task/"));HideItem("",false);});
            restore.Visibility=hidden.Any(k=>k.StartsWith("chat/")||k.StartsWith("task/"))?Visibility.Visible:Visibility.Collapsed;
            toolbar.Content=Toolbar(Ui.T("设备与账号","Devices & accounts"),Horizontal(restore,addDevice,joinHost,addAccount));
            if(runtime.HasJoinedHost){
                var live=runtime.JoinedWorkerRunning;
                var signal=OneLine(live?Ui.T("已连上主机，可以接任务","Connected and ready for tasks"):Ui.T("已暂停接任务","Worker paused"),13,Palette.Muted);
                var toggle=Small(live?Ui.T("停止接单","Stop accepting jobs"):Ui.T("恢复连接","Reconnect"),delegate{
                    try{
                        if(runtime.JoinedWorkerRunning)runtime.PauseJoinedWorker();
                        else runtime.StartJoinedWorker();
                        RenderBoard();
                    }catch(Exception error){Alert(ActionError(error));}
                });
                var shortcuts=Horizontal(toggle);
                if(live)shortcuts.Children.Add(Small(Ui.T("查看任务","View tasks"),delegate{
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("http://127.0.0.1:4383"){UseShellExecute=true});
                }));
                var summary=Palette.Pair(signal,shortcuts);
                summary.Margin=new Thickness(0,0,0,12);
                list.Children.Add(summary);
            }
            foreach(var item in Devices.Values.Select(Data.Map).OrderBy(d=>Data.Flag(d,"local")?0:1)){
                var id=Data.Text(item,"id");
                var device=ManagementRow(DeviceTitle(id),DeviceStatus(item),DeviceBadge(),delegate{return DevicePreview(item);});
                device.ContextMenu=Menu(Option(Ui.T("设备详情","Device details"),delegate{OpenFlyout(device,DevicePreview(item));}),Option(Ui.T("编辑名称","Rename"),delegate{Rename("device",id,"设备名称","留空恢复系统名称。");}),id=="local"?null:Removal("devices",id,DeviceTitle(id)));
                var section=Palette.Stack(device);
                var accounts=Agents.Values.Select(Data.Map).Where(a=>Data.Text(a,"device")==id)
                    .Select(a=>Data.Text(a,"id")).Where(a=>a!="local-main" && (a!="local-b"||Data.Flag(Identity(a),"authenticated")) && (id=="local"||Data.Flag(Data.Map(Data.Get(Workers,a)),"healthy")));
                if(id=="local")accounts=new[]{"manager"}.Concat(accounts)
                    .Where(a=>Data.Flag(Identity(a),"authenticated") || External(a))
                    .GroupBy(LoginInstance).Select(g=>g.First());
                foreach(var account in accounts){
                    var name=AccountName(account);
                    var client=TeamTitle(account).Length>0?ShortIdentity(Data.Text(Identity(account),"identity")):ClientName(account);
                    var detail=name==client||String.IsNullOrWhiteSpace(client)?AccountStatus(account):client+" · "+AccountStatus(account);
                    var row=ManagementRow(name,detail,ProviderBadge(account),delegate{return AccountPreview(account);});
                    row.ContextMenu=Menu(Option(Ui.T("账号详情","Account details"),delegate{OpenFlyout(row,AccountPreview(account));}),Option(Ui.T("编辑名称","Rename"),delegate{ConfigureAccount(account);}),Removal("agents",account,AccountName(account)));
                    row.Margin=new Thickness(28,0,0,0);
                    section.Children.Add(row);
                }
                var block=Palette.Box(section,CardGlass(),Palette.Border,11,6);
                block.Margin=new Thickness(0,0,0,13);
                list.Children.Add(block);
            }
            return list;
        }

        FrameworkElement ManagementRow(string name, string status, FrameworkElement badge, Func<FrameworkElement> content)
        {
            var title = Palette.Text(name, 14, Palette.White);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.TextWrapping = TextWrapping.NoWrap;
            var text = Palette.Pair(title, OneLine(status, 13, Palette.Muted));
            text.VerticalAlignment=VerticalAlignment.Center;
            text.Margin = new Thickness(9, 0, 5, 0);
            var label = new Grid();
            label.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            label.ColumnDefinitions.Add(new ColumnDefinition());
            label.Children.Add(badge);
            label.Children.Add(text);
            Grid.SetColumn(text, 1);
            var settings = Tool("更多操作","\uE712",delegate{});
            settings.Width = 31;
            settings.Background = Brushes.Transparent;
            settings.BorderBrush = Brushes.Transparent;
            System.Windows.Automation.AutomationProperties.SetName(settings, name + "的设置");
            var row = Palette.Box(Palette.Pair(label, settings), Brushes.Transparent, Brushes.Transparent, 7, 7);
            row.MouseEnter+=delegate{row.Background=Palette.Inset;};row.MouseLeave+=delegate{row.Background=Brushes.Transparent;};
            row.Margin = new Thickness(0);
            settings.Click += delegate {
                CloseFlyout();
                if(row.ContextMenu==null)return;
                row.ContextMenu.PlacementTarget=settings;
                row.ContextMenu.Placement=PlacementMode.Bottom;
                row.ContextMenu.IsOpen=true;
            };
            AttachFlyout(row, content, true);
            return row;
        }

        FrameworkElement DeviceBadge()
        {
            var icon = new System.Windows.Shapes.Path { Width = 15, Height = 13, Stretch = Stretch.Uniform,
                Stroke = Palette.Muted, StrokeThickness = 1.5, Data = Geometry.Parse("M 1,1 L 16,1 16,11 1,11 Z M 8.5,11 L 8.5,14 M 5,14 L 12,14"),
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            return new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(8), Background = Palette.Panel, Child = icon,
                VerticalAlignment = VerticalAlignment.Center };
        }

        string DeviceStatus(IDictionary<string, object> device)
        {
            var id = Data.Text(device, "id");
            if (!Data.Flag(device, "enabled")) return Ui.T("已停用","Disabled");
            if (Data.Flag(device, "local")) return Ui.T("此电脑","This PC");
            var slots = Agents.Values.Select(Data.Map).Where(slot => Data.Text(slot, "device") == id);
            if (slots.Any(slot => Data.Online(Worker(slot)))) return Ui.T("已连接","Connected");
            return MachineName(id).Length > 0 ? Ui.T("离线","Offline") : Ui.T("等待配对","Waiting to pair");
        }

        FrameworkElement DevicePreview(IDictionary<string, object> item)
        {
            var id = Data.Text(item, "id");
            var name = MachineName(id);
            var actions = Horizontal(Small("改显示名称", delegate {
                Rename("device", id, "电脑", name.Length > 0 ? "系统名称 " + name + "。留空会恢复系统名称。" : "设备上线后会自动显示系统名称。");
            }));
            var local = Data.Flag(item, "local");
            if (!local)
            {
                var slot = Agents.Values.Select(Data.Map).FirstOrDefault(agent => Data.Text(agent, "device") == id);
                if (slot != null) actions.Children.Add(PairingAction(Data.Text(slot, "id")));
            }
            actions.Children.Add(Toggle("devices", id, Data.Flag(item, "enabled")));
            return Palette.Stack(Palette.Text(DeviceTitle(id), 14, Palette.White, false),
                Palette.Text(name.Length > 0 ? name + " · " + DeviceStatus(item) : "尚未收到系统名称 · " + DeviceStatus(item), 12, Palette.Muted),
                new Border { Height = 9 }, actions);
        }

        Button PairingAction(string id)
        {
            return Small(Ui.T("配对包","Pairing kit"), async delegate {
                CloseFlyout();
                await Act(async delegate { runtime.OpenFolder(await runtime.PairingKit(id)); });
            });
        }

        void ConfigureAccount(string id)
        {
            var identity = Data.Text(Identity(id), "identity");
            var detail = identity.Length > 0 ? ClientName(id)+" 登录标识 " + ShortIdentity(identity) + "。留空会恢复自动名称。"
                : "为这个 "+ClientName(id)+" 账号设置便于辨认的名称。";
            Rename("account", id, Ui.T("账号名称","Account name"), detail);
        }

        Button Toggle(string kind, string id, bool enabled)
        {
            var button = Small(enabled ? Ui.T("停用","Disable") : Ui.T("启用","Enable"), async delegate {
                CloseFlyout();
                await Act(async delegate { await runtime.Admin("/api/roster", new { kind = kind, id = id, action = enabled ? "disable" : "enable" }); });
            });
            button.ToolTip = enabled ? "停止接收新任务" : "恢复接收新任务";
            return button;
        }
        async Task AddDevice()
        {
            if(!await EnsureLocalSetup(true))return;
            var info=await runtime.Admin("/api/lan-info",new{});
            var hosts=Data.List(info,"addresses").Select(Convert.ToString).ToArray();
            var active=Data.Text(info,"url");
            if(active.Length==0&&hosts.Length==0){
                Alert(Ui.T("还没找到可用的网络地址。把两台电脑连到同一个局域网或私网，再试一次。","No network address found. Put both PCs on the same LAN or private network and try again."));
                return;
            }
            string host=active.Length>0?new Uri(active).Host:hosts[0];
            if(active.Length==0&&hosts.Length>1){
                var addresses=new ComboBox{ItemsSource=hosts,SelectedIndex=0,MinWidth=200};
                if(!Sheet(Ui.T("邀请电脑","Invite device"),
                    Ui.T("选一个另一台电脑能访问的地址。","Pick an address the other computer can reach."),null,
                    Field(Ui.T("连接地址","Network address"),addresses),Ui.T("生成连接码","Generate code")))return;
                host=Convert.ToString(addresses.SelectedItem);
            }
            var result=await runtime.Admin("/api/lan-invite",new{host});
            var value=Data.Text(result,"code");
            if(InviteCodeSheet(value,Data.Text(result,"url"),Data.Number(result,"maxJoins")??1)){
                Notify(Ui.T("连接码已复制","Connection code copied"));
            }
        }

        bool InviteCodeSheet(string value,string address,long maxJoins,Action<string> copyCode=null)
        {
            var code=Input(false);code.Text=value;code.IsReadOnly=true;
            code.FontFamily=new FontFamily("Consolas");
            code.TextWrapping=TextWrapping.Wrap;
            code.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
            var detail=Ui.T("在要加入的电脑上打开 MergeBees，点「加入主机」。这串码 5 分钟内最多可邀请 "+maxJoins+" 台电脑。",
                "Open MergeBees on the other PCs and choose Join host. This code can connect up to "+maxJoins+" computers within 5 minutes.");
            var hint=OneLine(address,12,Palette.Muted);hint.Margin=new Thickness(0,8,0,0);
            var form=Palette.Stack(Field(Ui.T("连接码","Connection code"),RoundedInput(code,"SW1-…")),hint);
            var button=Ui.T("复制连接码","Copy code");
            return Sheet(Ui.T("邀请电脑","Invite device"),detail,null,form,button,delegate{
                if(!TryCopyText(value,copyCode)){
                    code.Focus();code.SelectAll();
                    return Ui.T("剪贴板正在被占用。连接码已选中，稍后点「复制连接码」重试。",
                        "The clipboard is busy. The code is selected. Try Copy code again in a moment.");
                }
                return "";
            },delegate(Button copy){System.Windows.Automation.AutomationProperties.SetName(copy,button);});
        }

        sealed class LanTarget {
            internal string Id, Driver, Label, Profile;
        }

        LanTarget[] LocalLanTargets()
        {
            var ready=ConnectedAccounts().Where(id=>!IsRemote(id))
                .Select(id=>new LanTarget{Id=id,Driver=Driver(id),Label=AccountName(id),Profile=AccountProfile(id)}).ToList();
            foreach(var driver in new[]{"codex","claude","cursor","trae","agy"}){
                if(!ready.Any(item=>item.Driver==driver))
                    ready.Add(new LanTarget{Driver=driver,Label=Ui.T("待连接","Connect first")});
            }
            return ready.ToArray();
        }

        bool JoinHostSheet(LanTarget[] targets,TextBox code,ref LanTarget selection)
        {
            var selected=selection??targets[0];
            var selectedName=OneLine("",13);
            var stateHint=OneLine("",12,Palette.Muted);
            var icon=new ContentControl{Margin=new Thickness(0,0,9,0)};
            var chevron=LineIcon("M4,6 L8,10 L12,6",Palette.Muted);
            Action paint=delegate{
                selectedName.Text=ProviderTitle(selected.Driver);
                stateHint.Text=selected.Label;
                icon.Content=ProviderBadge("manager",selected.Driver);
            };
            paint();
            var identity=Horizontal(icon,Palette.Stack(selectedName,stateHint));
            var picker=Surface(Palette.Pair(identity,chevron),null,10);
            picker.Padding=new Thickness(10,6,10,6);
            picker.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            System.Windows.Automation.AutomationProperties.SetName(picker,Ui.T("选择本机执行端","Choose local worker"));
            picker.Click+=delegate{
                Choose(picker,targets.Select(target=>Option(ProviderTitle(target.Driver)+"  ·  "+target.Label,
                    delegate{selected=target;paint();})).ToArray());
            };
            var form=Palette.Stack(Field(Ui.T("连接码","Connection code"),RoundedInput(code,"SW1-…")),
                Field(Ui.T("这台电脑用谁接任务","Who will work on this PC?"),picker));
            var ok=Sheet(Ui.T("加入主机","Join host"),
                Ui.T("贴上主机发来的连接码，再挑个账号或模型帮忙。","Paste the invite code, then pick an account or model."),
                null,form,Ui.T("连接","Connect"),
                delegate{return code.Text.Trim().StartsWith("SW1-",StringComparison.Ordinal)?"":Ui.T("连接码从 SW1- 开头。把整串码复制过来即可。","Paste the full code, starting with SW1-.");});
            selection=selected;
            return ok;
        }

        string pendingLanCode="";
        async Task JoinHost()
        {
            var code=Input(false);code.MaxLength=410;code.Text=pendingLanCode;
            var targets=LocalLanTargets();
            LanTarget selected=targets.FirstOrDefault(t=>t.Id!=null)??targets[0];
            if(!JoinHostSheet(targets,code,ref selected)){pendingLanCode="";return;}
            var invite=code.Text.Trim();
            pendingLanCode=invite;
            if(!await EnsureLocalSetup(true))return;
            if(selected.Id==null){
                await ConnectLocalApp(selected.Driver);
                var ready=LocalLanTargets().FirstOrDefault(t=>t.Driver==selected.Driver&&t.Id!=null);
                if(ready==null)return;
                selected=ready;
            }
            await runtime.JoinLan(invite,selected.Driver,selected.Id,selected.Profile);
            if(pendingLanCode==invite)pendingLanCode="";
            RenderBoard();
            Notify(ProviderTitle(selected.Driver)+Ui.T(" 已就位，主机现在可以给它派任务。"," is ready. Start a task from the host when you’re set."));
        }

        async Task ManualAgent()
        {
            var targets=Devices.Values.Select(Data.Map).Where(unit=>Data.Flag(unit,"enabled")).Select(d=>Data.Text(d,"id")).OrderBy(k=>k!="local").ToList();
            if(targets.Count==0){Alert(Ui.T("请先启用一台设备。","Enable a device first."));return;}
            string device=targets[0], provider="Codex";
            var name=Input(false);
            name.MaxLength=60;
            var location=Small(DeviceTitle(device)+"  ▾",null);
            location.Margin=new Thickness(0);
            location.HorizontalAlignment=HorizontalAlignment.Left;
            location.Click+=delegate{
                Choose(location,targets.Select(key=>Option(DeviceTitle(key),delegate{device=key;location.Content=DeviceTitle(key)+"  ▾";})).ToArray());
            };
            var providers=new WrapPanel();
            var settings=Palette.Stack(Field(Ui.T("设备","Device"),location),Field(Ui.T("显示名称","Display name"),RoundedInput(name,Ui.T("可留空，自动使用账号名称","Optional display name"))));
            var note=Palette.Text("",13,Palette.Muted);
            note.Margin=new Thickness(0,14,0,8);
            var options=new Dictionary<string,Button>();
            Action select=delegate{
                foreach(var item in options){
                    item.Value.Background=item.Key==provider?Palette.AccentBack:Brushes.Transparent;
                    item.Value.BorderBrush=item.Key==provider?Palette.HoverStroke:Brushes.Transparent;
                }
                settings.Visibility=provider=="Codex"?Visibility.Visible:Visibility.Collapsed;
                note.Visibility=provider!="Codex"?Visibility.Visible:Visibility.Collapsed;
                note.Text=Ui.T("选择本机已登录的 CLI。多个账号使用独立配置。","Connect a signed-in CLI. Use separate profiles for multiple accounts.");
            };
            foreach(var title in new[]{"Codex","Claude Code","Cursor","Antigravity","TRAE"}){
                var choice=Small(title,delegate{provider=title;select();});
                choice.Padding=new Thickness(8,6,8,6);choice.Margin=new Thickness(0,0,3,0);
                options[title]=choice;providers.Children.Add(choice);
            }
            select();
            var fields=Palette.Stack(providers,settings,note);
            if(!Prompt(Ui.T("添加账号","Add account"),Ui.T("选择要连接的客户端。","Choose your client."),null,fields,Ui.T("继续","Continue")))return;
            var driver=provider=="Claude Code"?"claude":provider=="Cursor"?"cursor":provider=="Antigravity"?"agy":provider=="TRAE"?"trae":"codex";
            if(driver!="codex"){
                if(Agents.Keys.Any(k=>Driver(k)==driver))await AddClientProfile(driver);
                else await ConnectLocalApp(driver);
                return;
            }
            var id="agent-"+Guid.NewGuid().ToString("N").Substring(0,7);
            var profile="local-"+id.Substring(6);
            var label=String.IsNullOrWhiteSpace(name.Text)?"Codex "+(Agents.Count+1):name.Text.Trim();
            if(driver=="codex"&&device=="local"){await RegisterAfterLogin(id,profile,label);return;}
            await Act(async delegate {
                await runtime.Admin("/api/roster",new {action="add",kind="agents",id=id,label=label,device=device,profile=profile,driver=driver});
                runtime.OpenFolder(await runtime.PairingKit(id));
            });
        }

        static string ClientPath(string name) {
            var program=name=="TRAE"?"traecli":name=="Claude Code"?"claude":name=="Cursor"?"cursor-agent":"agy";
            var folders=(Environment.GetEnvironmentVariable("PATH")??"").Split(';').Concat(new[]{System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".local","bin")});
            foreach(var folder in folders.Where(x=>System.IO.Path.IsPathRooted(x))){
                var file=System.IO.Path.Combine(folder,program+".exe");
                if(File.Exists(file))return file;
            }
            return null;
        }

        void OpenClient(string name) {
            var file=ClientPath(name);
            var args=file==null?"":name=="Claude Code"?"auth login":"login";
            var url=name=="TRAE"?"https://docs.trae.cn/cli_get-started-with-trae-cli":name=="Claude Code"?"https://code.claude.com/docs/en/setup":name=="Cursor"?"https://cursor.com/cli":"https://antigravity.google/download";
            try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file??url,args){UseShellExecute=true,WorkingDirectory=runtime.Root});}
            catch(Exception ex){Alert(ActionError(ex));}
        }

        bool Prompt(string title,string detail,string field,UIElement form,string confirm,Func<string> validate=null){
            return Sheet(title,detail,field,form,confirm,validate);
        }

        static StackPanel Field(string label, UIElement control)
        {
            var header = Palette.Text(label, 12, Palette.White, true);
            header.Margin = new Thickness(0, 9, 0, 4);
            return Palette.Stack(header, control);
        }

        Grid Row(string name, string details, UIElement buttons)
        {
            var info = Palette.Stack(Palette.Text(name, 12, Palette.White, true), Palette.Text(details, 11, Palette.Faint));
            var row = Palette.Pair(info, buttons ?? new Border());
            row.Margin = new Thickness(0, 1, 0, 3);
            return row;
        }

        static Border Group(string name, string actionTitle, RoutedEventHandler action, UIElement content)
        {
            var label = Palette.Text(name, 16, Palette.White, true);
            label.VerticalAlignment = VerticalAlignment.Center;
            var header = Palette.Pair(label, actionTitle == null ? (UIElement)new Border() : Small(actionTitle, action));
            header.Margin = new Thickness(0, 0, 0, 6);
            var panel = Palette.Box(Palette.Stack(header, content), Palette.Panel, Palette.Border, 18, 13);
            panel.Margin = new Thickness(0, 12, 0, 0);
            return panel;
        }

        StackPanel Events()
        {
            var view = Palette.Stack(Palette.Text("执行记录", 26, Palette.White, true));
            view.Margin = new Thickness(27, 22, 27, 22);
            var items = Palette.Stack();
            foreach (var entry in Data.List(state, "events").Reverse().Take(60).Select(Data.Map))
            {
                var at = Data.Time(entry, "at");
                items.Children.Add(Row(Data.Text(entry, "title"), Human(Data.Text(entry, "detail")), Palette.Text(at.HasValue ? at.Value.ToLocalTime().ToString("HH:mm:ss") : "", 11, Palette.Faint)));
            }
            view.Children.Add(Group(Ui.T("任务与会话","Tasks and chats"), null, null, items));
            return view;
        }

        IDictionary<string, object> Worker(IDictionary<string, object> slot) { return Data.Map(Data.Get(Workers, Data.Text(slot, "id"))); }
        bool Available(IDictionary<string, object> slot) { return Data.Flag(slot, "enabled") && Data.Flag(Data.Map(Data.Get(Devices, Data.Text(slot, "device"))), "enabled"); }
        static string Role(string id) { return id == "frontend" ? "前端执行" : id == "backend" ? "后端执行" : id; }

        string TaskStatus(IDictionary<string, object> task)
        {
            var phase = Data.Text(task, "status");
            var target = Data.Text(task, "target");
            if (phase == "running") return Ui.T("执行中","Running");
            if (phase == "done") return Ui.T("已交付","Delivered");
            if (phase == "failed") return "需处理";
            if (phase == "planned" && target.Length==0) return "等待自动派发";
            if (phase != "queued") return "待派发";
            if (!Available(Data.Map(Data.Get(Agents, target)))) return "已暂停派发";
            var worker = Data.Map(Data.Get(Workers, target));
            if (Data.Flag(worker, "quotaBlocked")) return "等待额度";
            return Data.Online(worker) ? "等待领取" : "等待设备连接";
        }

        static TextBox Input(bool multiline)
        {
            return new TextBox { FontFamily = Palette.Family, FontSize = 13, Background = Palette.Panel, Foreground = Palette.White,
                BorderBrush = Palette.Border, Padding = new Thickness(8, 6, 8, 6), TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap };
        }

        static Button Small(string name, RoutedEventHandler action)
        {
            var button = Palette.Button(name, action, Palette.Panel, Palette.Muted);
            button.Padding = new Thickness(8, 4, 8, 4);
            button.Margin = new Thickness(4, 0, 0, 0);
            button.VerticalAlignment = VerticalAlignment.Center;
            return button;
        }

        Button Chrome(string text, string hint, RoutedEventHandler action,bool maximize=false)
        {
            var button = Palette.Button("", action, Brushes.Transparent, Palette.Muted,9);
            button.Width = 32;
            button.Height = TitleControlHeight;
            button.VerticalAlignment=VerticalAlignment.Center;
            button.Padding = new Thickness(0);
            button.Content = LineIcon(text,Palette.Muted);
            System.Windows.Automation.AutomationProperties.SetName(button,hint);
            if(maximize)StateChanged+=delegate{
                button.Content=LineIcon(WindowState==WindowState.Maximized?"M1.5,4 H10 V12.5 H1.5 Z M4,3 V1.5 H12.5 V10 H11":text,Palette.Muted);
            };
            button.BorderThickness = new Thickness(0);
            button.ToolTip = hint;
            WindowChrome.SetIsHitTestVisibleInChrome(button, true);
            return button;
        }

        static StackPanel Horizontal(params UIElement[] items)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var item in items) panel.Children.Add(item);
            return panel;
        }

        static ScrollViewer Scroll(UIElement content)
        {
            var view = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var slim=SlimScrollbar();
            view.Resources[typeof(ScrollBar)]=slim;
            view.Loaded += delegate {
                view.ApplyTemplate();
                var bar = view.Template.FindName("PART_VerticalScrollBar", view) as ScrollBar;
                if (bar != null) { bar.Style = slim; bar.MinWidth = 0; bar.Width = 8; }
            };
            return view;
        }
        static Style SlimScrollbar()
        {
            return (Style)XamlReader.Parse(@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
               <Setter Property='Width' Value='8'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
               <Track x:Name='PART_Track' IsDirectionReversed='True' Minimum='{TemplateBinding Minimum}' Maximum='{TemplateBinding Maximum}' Value='{Binding Value, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}' ViewportSize='{TemplateBinding ViewportSize}'>
                 <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
                 <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
                   <Border Background='Transparent'><Border x:Name='Grip' Width='4' CornerRadius='3' Background='{DynamicResource Stroke}'/></Border>
                   <ControlTemplate.Triggers>
                     <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Grip' Property='Background' Value='#AA99846A'/><Setter TargetName='Grip' Property='Width' Value='6'/></Trigger>
                     <Trigger Property='IsDragging' Value='True'><Setter TargetName='Grip' Property='Background' Value='#AA99846A'/></Trigger>
                   </ControlTemplate.Triggers>
                 </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                 <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
               </Track></ControlTemplate></Setter.Value></Setter></Style>");
        }
        static string Short(string value, bool end) { return value.Length <= 8 ? value : end ? value.Substring(value.Length - 8) : value.Substring(0, 8); }
        static bool QuotaFailure(string value)
        {
            return System.Text.RegularExpressions.Regex.IsMatch(value,
                "out of credits|usage.?limit.?(reached|exceeded)|insufficient.?quota|quota.?(exceeded|exhausted)|hit your usage limit|reached your usage limit",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        static string Human(string value)
        {
            if (value.Contains("workspace routing discovery timed out")) return "Codex 工作区连接超时，请稍后重试。";
            if (value.Contains("model_not_in_accessible_catalog")) return "当前 Codex 客户端无法使用所选模型";
            if (QuotaFailure(value))
                return Ui.T("当前账号的额度已用完。请等待额度重置，或切换到有额度的工作区。",
                    "This account has reached its usage limit. Wait for it to reset or choose a workspace with available quota.");
            if (value.Contains("excludeTurns")) return "旧版 Codex 会话协议不兼容";
            return value;
        }

        async void Observe(Func<Task> action) { await Act(action); }
        async Task Act(Func<Task> action)
        {
            try { await action(); }
            catch (Exception error) { Alert(ActionError(error)); }
            await Refresh(true);
        }
        string ActionError(Exception error)
        {
            var windows=error as System.ComponentModel.Win32Exception;
            if(windows!=null){
                if(windows.NativeErrorCode==2||windows.NativeErrorCode==3)return Ui.T(
                    "这一步需要的程序没有找到。重新打开「添加账号」检查该客户端，或重新解压完整的 MergeBees 安装包。",
                    "A required program was not found. Check the client under Add account, or extract the full MergeBees ZIP again.");
                if(windows.NativeErrorCode==1223)return Ui.T(
                    "Windows 取消了安装授权。要继续配置，请重试并在系统弹窗中允许安装。",
                    "Windows setup was cancelled. To continue, retry and approve the installer when prompted.");
            }
            if(error is FileNotFoundException||error is DirectoryNotFoundException)return Ui.T(
                "这一步需要的文件或目录已不存在。请重新选择项目目录，或者解压完整的 MergeBees 安装包。",
                "A required file or folder is missing. Select the project folder again or extract the full MergeBees ZIP.");
            if(error is UnauthorizedAccessException)return Ui.T(
                "MergeBees 无法写入这个目录。请将安装包解压到自己的文件夹，或为项目选择可写入的目录。",
                "MergeBees cannot write to this folder. Extract MergeBees into a user-owned folder, or choose a writable project directory.");
            return error.Message;
        }
        static bool TryCopyText(string value,Action<string> copy=null)
        {
            try{
                if(copy!=null)copy(value);
                else System.Windows.Forms.Clipboard.SetDataObject(value,true,5,80);
                return true;
            }catch(System.Runtime.InteropServices.ExternalException){return false;}
        }
        void CopyText(string value)
        {
            if(!TryCopyText(value))Notify(Ui.T("剪贴板暂时被占用，请稍后再复制。","The clipboard is busy. Try copying again in a moment."),true);
        }
        void Alert(string text) { Notify(text,true); }

        void Capture(string path=null)
        {
            var element = (FrameworkElement)Content;
            element.UpdateLayout();
            var target = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            target.Render(element);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(target));
            using (var output = File.Create(path??screenshot)) png.Save(output);
        }

        sealed class Choice
        {
            public string Id { get; private set; }
            public string Label { get; private set; }
            internal Choice(string id, string label) { Id = id; Label = label; }
        }
    }
}
