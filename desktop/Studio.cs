using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Automation;
using System.Threading.Tasks;

namespace SwarmDesktop
{
    sealed partial class Board
    {
        static TextBlock OneLine(string title, double size, Brush color = null)
        {
            var label = Palette.Text(title, size, color);
            label.TextWrapping = TextWrapping.NoWrap;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.VerticalAlignment = VerticalAlignment.Center;
            return label;
        }

        sealed class TitleCaption : FrameworkElement
        {
            readonly FormattedText text;
            readonly double inkCenter;

            internal TitleCaption(string title, Brush color)
            {
                text = new FormattedText(title, System.Globalization.CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight, new Typeface(Palette.Family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                    13, color, 1);
                var ink = text.BuildGeometry(new Point()).Bounds;
                inkCenter = ink.IsEmpty ? text.Height / 2 : ink.Top + ink.Height / 2;
                VerticalAlignment = VerticalAlignment.Center;
            }

            protected override Size MeasureOverride(Size available)
            {
                return new Size(Math.Ceiling(text.WidthIncludingTrailingWhitespace), TitleControlHeight);
            }

            protected override void OnRender(DrawingContext drawing)
            {
                text.PixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                drawing.DrawText(text, new Point(0, RenderSize.Height / 2 - inkCenter));
            }
        }

        static Canvas TitleIcon(string geometry, Brush foreground)
        {
            var icon = LineIcon(geometry, foreground);
            var path = (System.Windows.Shapes.Path)icon.Children[0];
            var ink = path.Data.Bounds;
            path.RenderTransform = new TranslateTransform(
                (icon.Width - ink.Width) / 2 - ink.Left, (icon.Height - ink.Height) / 2 - ink.Top);
            return icon;
        }

        static TextBlock Glyph(string character, double size)
        {
            return new TextBlock { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                Text = character, FontSize = size, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center };
        }

        static Canvas Brand()
        {
            var brand = Hive(23,0,0,false);
            brand.HorizontalAlignment=HorizontalAlignment.Left;
            brand.Margin=new Thickness(18,0,0,0);
            brand.ToolTip = Ui.T("MergeBees（开工蜂）","MergeBees");
            return brand;
        }

        readonly Grid tabSurface=new Grid();
        readonly TranslateTransform markerPosition=new TranslateTransform();
        void MoveMarker() {
            int index=page=="swarms"||page=="swarm"?1:page=="skills"?2:page=="devices"?3:0;
            var current=markerPosition.Y;
            var target=index*37.0;
            markerPosition.BeginAnimation(TranslateTransform.YProperty,null);
            markerPosition.Y=target;
            if((screenshot!=null && preview!="motion") || !SystemParameters.ClientAreaAnimation||current==target)return;
            markerPosition.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(current,target,TimeSpan.FromMilliseconds(225)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        }
        void BuildRail()
        {
            rail.Children.Clear();
            railMenu.Children.Clear();
            rail.Background = Brushes.Transparent;
            var collapse=Tool(collapsed?Ui.T("展开侧栏","Expand sidebar"):Ui.T("收起侧栏","Collapse sidebar"),"\uE700",ToggleRail);
            collapse.Margin=collapsed?new Thickness(0):new Thickness(0,0,10,0);
            var brand=Brand();
            var top=collapsed?(FrameworkElement)collapse:Palette.Pair(brand,collapse);
            top.Height=50;
            top.Margin=new Thickness(0,0,0,6);
            railMenu.Children.Add(top);
            if(tabSurface.Children.Count==0){
                var marker=new Border{CornerRadius=new CornerRadius(10),Background=Palette.AccentBack,Height=35,Margin=new Thickness(9,1,9,0),
                    VerticalAlignment=VerticalAlignment.Top,RenderTransform=markerPosition,IsHitTestVisible=false};
                tabSurface.Children.Add(marker);tabSurface.Children.Add(tabs);
            }
            railMenu.Children.Add(tabSurface);
            DockPanel.SetDock(railMenu,Dock.Top);
            rail.Children.Add(railMenu);
            const double footerHeight = 22;
            var status = new System.Windows.Shapes.Ellipse {Width=6, Height=6, Fill=Palette.Mint, VerticalAlignment=VerticalAlignment.Center };
            status.SetBinding(System.Windows.Shapes.Ellipse.FillProperty,new System.Windows.Data.Binding("Foreground"){Source=connection});
            var footer=Horizontal(status);
            footer.Height=footerHeight;
            footer.UseLayoutRounding=true;
            if(!collapsed){
                connection.Margin=new Thickness(7,0,0,0);
                connection.VerticalAlignment=VerticalAlignment.Center;
                if(connection.Parent!=null)((Panel)connection.Parent).Children.Remove(connection);
                footer.Children.Add(connection);
                var language=Small(Ui.English?"中文":"EN",delegate{
                    if(sending||dismiss!=null)return;
                    var key=conversation;var pin=docked;
                    SaveDraft();CloseFlyout();if(key!=null)CloseChat();
                    Ui.English=!Ui.English;Title=Ui.T("MergeBees（开工蜂）","MergeBees");SaveTheme();connection.Text=Ui.T("已连接","Connected");
                    BuildRail();RenderTabs();RenderBoard();
                    if(key!=null)OpenChat(key,pin);
                });
                language.Height=footerHeight;
                language.MinWidth=34;
                language.FontSize=connection.FontSize;
                language.Padding=new Thickness(4,0,4,0);
                language.Margin=new Thickness(8,0,0,0);
                language.VerticalContentAlignment=VerticalAlignment.Center;
                language.ToolTip="English / 简体中文";
                footer.Children.Add(language);
            }
            footer.ToolTip=Ui.T("本机协调器","Local hub");
            footer.Margin=new Thickness(22,12,0,20);
            DockPanel.SetDock(footer,Dock.Bottom);
            rail.Children.Add(footer);
            var controls=DisplayTools();DockPanel.SetDock(controls,Dock.Bottom);
            rail.Children.Add(controls);
            rail.Children.Add(recents);
        }

        FrameworkElement Toolbar(string label, UIElement action)
        {
            var heading = new DockPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
            if(page=="sessions" || page=="swarm"){
                var back=Tool(Ui.T("返回","Back"),"\uE72B",Back);
                back.Margin=new Thickness(-7,0,8,0);
                heading.Children.Add(back);
            }
            if(collapsed && page=="sessions"){
                var recent=Tool("历史对话","\uE81C",ToggleRail);
                heading.Children.Add(recent);
            }
            var headline=AccentText(label,16);
            heading.Children.Add(headline);
            var header = Palette.Pair(heading,action);
            header.Margin = new Thickness(20, 0, 9, 0);
            header.Height = TitleControlHeight;
            var group = action as FrameworkElement;
            if(group!=null)group.VerticalAlignment=VerticalAlignment.Center;
            var actions = action as StackPanel;
            if(actions!=null){
                foreach(var button in actions.Children.OfType<Button>())AlignTitleControl(button);
                Action setCompact=delegate{
                    var width=toolbar.ActualWidth;
                    var compact=width>0 && width<415;
                    headline.Text=compact&&page=="devices"?Ui.T("设备与账号","Devices"):label;
                    headline.ToolTip=headline.Text!=label?label:null;
                    foreach(var button in actions.Children.OfType<Button>()){
                        var title=button.Tag as TitleCaption;
                        if(title!=null)title.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
                    }
                };
                setCompact();
                header.SizeChanged+=delegate{setCompact();};
            }
            var single = action as Button;
            if(single!=null)AlignTitleControl(single);
            WindowChrome.SetIsHitTestVisibleInChrome(action, true);
            return header;
        }

        static void AlignTitleControl(Button button)
        {
            button.Height=TitleControlHeight;
            button.VerticalAlignment=VerticalAlignment.Center;
            button.VerticalContentAlignment=VerticalAlignment.Center;
            button.Padding=new Thickness(button.Padding.Left,0,button.Padding.Right,0);
        }

        static Button TitleAction(string text,string geometry,RoutedEventHandler onClick,bool emphasize=false)
        {
            var foreground=emphasize?Palette.Amber:Palette.Muted;
            var button=Palette.Button("",onClick,emphasize?Palette.AmberBack:Brushes.Transparent,foreground,8);
            var title=new TitleCaption(text,foreground);
            title.Margin=new Thickness(6,0,0,0);
            button.Content=Horizontal(TitleIcon(geometry,foreground),title);
            button.Tag=title;
            button.Margin=new Thickness(0,0,5,0);
            button.Padding=new Thickness(8,0,8,0);
            button.BorderThickness=new Thickness(0);
            button.ToolTip=text;
            AutomationProperties.SetName(button,text);
            AlignTitleControl(button);
            return button;
        }

        Button Nav(string route, string label, string symbol)
        {
            var active = route == page || route == "accounts" && page == "sessions" || route == "swarms" && page == "swarm";
            var button = Palette.Button("", delegate {
                if (page == route && conversation == null) return;
                Navigate(route);
            }, Brushes.Transparent, null, 9);
            button.Height=35;
            var icon = Glyph(symbol, 15);
            icon.Foreground=active?Palette.Amber:Palette.Muted;
            icon.Margin = new Thickness(0, 0, collapsed ? 0 : 11, 0);
            button.Content = collapsed ? (object)icon : Horizontal(icon, OneLine(label, 14));
            if(collapsed)button.ToolTip=label;
            button.Margin = new Thickness(9, 1, 9, 1);
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Padding = new Thickness(10, 7, 6, 7);
            button.BorderThickness = new Thickness(0);
            AutomationProperties.SetName(button, label);
            return button;
        }

        string LoginInstance(string id) {
            var key=Data.Text(Identity(id),"loginKey");
            return IsRemote(id)||key.Length!=64?id:Driver(id)+"/"+key;
        }
        IEnumerable<string> ConnectedAccounts()
        {
            var seen=new HashSet<string>();
            if (!hidden.Contains("agents/manager") && Data.Flag(Identity("manager"), "authenticated") && seen.Add(LoginInstance("manager"))) yield return "manager";
            foreach (var slot in Agents.Values.Select(Data.Map).Where(Available))
            {
                var id = Data.Text(slot, "id");
                if (id == "local-main" || hidden.Contains("agents/"+id)) continue;
                if ((IsRemote(id) ? Data.Flag(Worker(slot), "healthy") && Data.Online(Worker(slot)) : Data.Flag(Identity(id), "authenticated")) && seen.Add(LoginInstance(id))) yield return id;
            }
        }

        void OpenProject(string id)
        {
            var group = Swarms.FirstOrDefault(item => Data.Text(item, "id") == id);
            if (group == null) return;
            selectedSwarm = id;
            Navigate("swarm");
            OpenChat(RegisterManager(group), true,preview!="dispatch");
        }

        sealed class SkillFile {
            internal string Source,Name,Path;
            internal string Key {get{return Source+"/"+Name;}}
        }
        readonly List<SkillFile> catalog=new List<SkillFile>();
        readonly string[] sources={Ui.T("全部来源","Sources"),"Codex","Claude Code","Cursor","Antigravity",Ui.T("共享目录","Shared"),"MergeBees"};
        int skillSource;
        string skillFilter="";
        bool removedSkills;
        string SkillRoot(int i){
            var user=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            switch(i){
                case 1:return Path.Combine(user,".codex","skills");
                case 2:return Path.Combine(user,".claude","skills");
                case 3:return Path.Combine(user,".cursor","skills");
                case 4:return Path.Combine(user,".gemini","config","skills");
                case 5:return Path.Combine(user,".agents","skills");
                default:return Path.Combine(runtime.Root,"skills");
            }
        }
        void ScanSkills(){
            catalog.Clear();
            for(int i=1;i<sources.Length;i++){
                var roots=new List<string>{SkillRoot(i)};
                if(i==4)roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".gemini","antigravity","skills"));
                foreach(var root in roots){
                if(!Directory.Exists(root))continue;
                try{
                    foreach(var folder in Directory.EnumerateDirectories(root)){
                        var filename=Path.Combine(folder,"SKILL.md");
                        if(!File.Exists(filename))filename+=".swarm-removed";
                        if(!File.Exists(filename))continue;
                        if(i==4 && root!=roots[0] && catalog.Any(k=>k.Source==sources[i]&&String.Equals(k.Name,Path.GetFileName(folder),StringComparison.OrdinalIgnoreCase)))continue;
                        var item=new SkillFile{Source=sources[i],Name=Path.GetFileName(folder),Path=filename};
                        if(((i==1||i==5||i==6)&&hidden.Remove("skills/"+item.Name)) || filename.EndsWith(".swarm-removed"))
                            hidden.Add("skills/"+item.Key);
                        catalog.Add(item);
                    }
                }catch(UnauthorizedAccessException){Notify("无权读取 "+sources[i]+" 技能目录");}
                catch(IOException){Notify("读取 "+sources[i]+" 技能目录失败");}
                }
            }
        }

        int skillGroup;
        static int GroupOf(string name){
            var n=name.ToLowerInvariant();
            if(new[]{"writing","write","article","polish","patent","translation","rebuttal","word","latex","paper-to","humaniz","ppt","obsidian","note"}.Any(n.Contains))return 3;
            if(n.StartsWith("ccf-")||n.StartsWith("nature-")||n.Contains("paper")||n.Contains("research")||n.Contains("citation")||n.Contains("sci"))return 2;
            if(n.StartsWith("swarm") || new[]{"code","test","debug","git","tdd","front","interface","implement","prototype","review","bug","refactor","issue","handoff","migrate","architecture","design","qa","domain","scaffold"}.Any(n.Contains))return 1;
            return 4;
        }
        static FrameworkElement SkillIcon(string name){

            int kind=GroupOf(name);
            var shapes=new[]{"","M4,3 L1,7 L4,11 M10,3 L13,7 L10,11 M8.5,1 L5.5,13",
                "M5,1 H9 M6,1 V5 L1.7,11.6 Q1,13 3,13 H11 Q13,13 12.2,11.5 L8,5 V1 M4,8.5 H10",
                "M2,9 L10,1 Q11,0 13,3 L5,11 L1,13 Z M8,3 L11,6 M7,13 H13",
                "M7,1 L13,4.5 L7,8 L1,4.5 Z M1,7 L7,10.5 L13,7 M1,9.5 L7,13 L13,9.5"};
            var ink=new[]{Palette.Amber,Palette.Teal,Palette.Lilac,Palette.Coral,Palette.Amber};
            var fills=new[]{Palette.AmberBack,Palette.TealWash,Palette.LilacWash,Palette.CoralWash,Palette.AmberBack};
            var tile=Palette.Box(name=="swarm-handoff"?Hive(17,0,0,false):LineIcon(shapes[kind],ink[kind]),name=="swarm-handoff"?Palette.AmberBack:fills[kind],Brushes.Transparent,7,0);
            tile.Width=tile.Height=24;
            return tile;
        }
        FrameworkElement TabsForSkills(Action filter){
            var row=Horizontal();
            var labels=new[]{Ui.T("全部","All"),Ui.T("开发","Code"),Ui.T("研究","Research"),Ui.T("写作","Writing"),Ui.T("其他","Other")};
            var buttons=new List<Button>();
            Action sync=delegate{
                for(var index=0; index<buttons.Count;index++){
                    var selected=skillGroup==index;
                    buttons[index].Background=selected?Palette.AmberBack:Brushes.Transparent;
                    buttons[index].Foreground=selected?Palette.Amber:Palette.Muted;
                }
            };
            for(int i=0;i<labels.Length;i++){
                var k=i;
                var chip=Palette.Button(labels[k],delegate{
                    if(skillGroup==k)return;
                    skillGroup=k;sync();filter();
                },Brushes.Transparent,Palette.Muted,10);
                chip.Padding=new Thickness(12,0,12,0);
                chip.Height=30;chip.FontSize=14;
                chip.BorderThickness=new Thickness(0);
                chip.Margin=new Thickness(0,0,3,0);
                AutomationProperties.SetName(chip,"筛选"+labels[k]);
                row.Children.Add(chip);buttons.Add(chip);
            }
            sync();
            return row;
        }
        double skillOffset;
        FrameworkElement SkillPage()
        {
            ScanSkills();
            var selected = Palette.Text("", 13, Palette.Faint);
            selected.VerticalAlignment = VerticalAlignment.Center;
            var switchView=Small(removedSkills?"技能库":Ui.T("已移除","Removed"),delegate{removedSkills=!removedSkills;skillGroup=0;skillFilter="";skillOffset=0;RenderBoard();});
            switchView.BorderThickness=new Thickness(0);switchView.Background=Brushes.Transparent;
            toolbar.Content = Toolbar(removedSkills?"已移除的技能":"Skills", Horizontal(switchView,Tool(Ui.T("刷新","Refresh"),"\uE72C",RenderBoard)));
            var field = Input(false);
            field.Text = skillFilter;
            var search=FindBox(field,"搜索 Skills");
            field.FontSize=15;
            search.Background=Palette.Inset;
            Button source=null;
            source=Small(sources[skillSource]+"  ⌄",delegate{
                var choices=sources.Select((name,index)=>{
                    int count=catalog.Count(k=>(index==0||k.Source==name)&&hidden.Contains("skills/"+k.Key)==removedSkills);
                    var menuItem=Option(name+"    "+count,delegate{skillSource=index;skillOffset=0;RenderBoard();});
                    if(index>0)menuItem.ToolTip=SkillRoot(index);
                    return menuItem;
                }).ToArray();
                Choose(source,choices);
            });
            source.ToolTip=skillSource==0?"按本机技能目录筛选":SkillRoot(skillSource);
            source.Margin=new Thickness(8,0,0,0);source.Height=36;source.MinWidth=116;
            source.Padding=new Thickness(10,0,10,0);
            AutomationProperties.SetName(source,"技能来源 "+sources[skillSource]);
            search.Height=36;
            var list = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
            var scroll=Scroll(list);
            scroll.Margin=new Thickness(14,0,12,13);
            list.VerticalAlignment=VerticalAlignment.Top;
            scroll.SizeChanged += delegate { list.Columns = scroll.ActualWidth < 490 ? 1 : 2; };
            Action filter = delegate {
                skillFilter = field.Text;

                list.Children.Clear();
                foreach(var item in catalog.Where(p=>(skillSource==0||p.Source==sources[skillSource]) &&
                    (skillGroup==0||GroupOf(p.Name)==skillGroup) && hidden.Contains("skills/"+p.Key)==removedSkills &&
                    p.Name.IndexOf(skillFilter.Trim(),StringComparison.OrdinalIgnoreCase)>=0).OrderByDescending(p=>p.Name=="swarm-handoff").ThenBy(p=>p.Name)){
                    var name=item.Name;
                    var icon=SkillIcon(name);
                    icon.Margin=new Thickness(0,0,8,0);
                    var label=OneLine(name,14);
                    label.ToolTip=name+"\n"+item.Path;
                    var wrap=new DockPanel();
                    wrap.Children.Add(icon);wrap.Children.Add(Palette.Stack(label,OneLine(item.Source,12,Palette.Faint)));
                    var inspect=Surface(wrap,delegate{SkillPreview(name,item.Path);},10);
                    inspect.Background=Brushes.Transparent;inspect.BorderThickness=new Thickness(0);inspect.Padding=new Thickness(7,4,1,4);
                    AutomationProperties.SetName(inspect,"查看 "+name);
                    var menu=Menu(Option(Ui.T("查看说明","Details"),delegate{SkillPreview(name,item.Path);}),Option("打开所在文件夹",delegate{runtime.OpenFolder(Path.GetDirectoryName(item.Path));}),
                        removedSkills?Option(Ui.T("恢复","Restore"),delegate{
                            if(item.Path.EndsWith(".swarm-removed"))ChangeSkillFile(item.Key,item.Path,true);
                            else HideItem("skills/"+item.Key,false);
                        }):Option("从技能库移除",delegate{RemoveSkill(item.Key,item.Path);}),
                        removedSkills?null:Option("删除本机技能…",delegate{ChangeSkillFile(item.Key,item.Path,false);}));
                    inspect.ContextMenu=menu;
                    Button more=null;
                    more=Tool("管理 "+name,"\uE712",delegate{menu.PlacementTarget=more;menu.IsOpen=true;});
                    var row=Palette.Pair(inspect,more);
                    row.Margin=new Thickness(0,1,8,1);
                    list.Children.Add(row);
                }
                selected.Text=list.Children.Count+" 项    ";
                if (list.Children.Count == 0) list.Children.Add(Palette.Text(removedSkills && skillFilter.Length==0?"暂时没有移除的技能":"没有匹配的技能", 13, Palette.Faint));
            };
            field.TextChanged += delegate { skillOffset=0; scroll.ScrollToTop(); filter(); };
            scroll.Loaded += delegate { scroll.ScrollToVerticalOffset(skillOffset); };
            scroll.ScrollChanged += delegate(object sender,ScrollChangedEventArgs e) {
                if (scroll.IsLoaded && e.VerticalChange!=0) skillOffset=scroll.VerticalOffset;
            };
            filter();
            var categories=TabsForSkills(delegate{
                skillOffset=0;scroll.ScrollToTop();filter();
                if(screenshot==null||preview=="motion")Reveal(list);
            });
            var controls=Palette.Pair(categories,selected);
            controls.Margin=new Thickness(0,9,0,0);
            var top=Palette.Stack(Palette.Pair(search,source),controls);
            top.Margin=new Thickness(21,5,21,7);
            DockPanel.SetDock(top,Dock.Top);
            var area=new DockPanel{MaxWidth=640};
            area.Children.Add(top);area.Children.Add(scroll);
            return area;
        }

        string SkillsForManager()
        {
            ScanSkills();
            var local=catalog.Where(p=>p.Source=="Codex"||p.Source==Ui.T("共享目录","Shared")||p.Source=="MergeBees").ToArray();
            var names=local.Where(p=>!hidden.Contains("skills/"+p.Key)).Select(p=>p.Name).ToArray();
            var blocked=local.Where(p=>hidden.Contains("skills/"+p.Key)).Select(p=>p.Path).ToArray();
            return "\n按需从本机技能库选择与目标直接相关的技能，可不调用。仅阅读匹配的 SKILL.md，勿向其他设备发送本机路径。技能目录包括 ~/.codex/skills、~/.agents/skills 和 "+Path.Combine(runtime.Root,"skills")+"。"+
                 (names.Contains("swarm-handoff")?"多端交接时可参考 swarm-handoff。":"")+
                 (blocked.Length>0?"本任务排除："+String.Join("、",blocked):"");
        }

                static Border RoundedInput(TextBox input, string hint)
        {
            input.Background = Brushes.Transparent;
            input.BorderThickness = new Thickness(0);
            input.Padding = new Thickness(8, 6, 8, 6);
            var grid = new Grid();
            var placeholder = OneLine(hint, 13, Palette.Faint);
            placeholder.VerticalAlignment = VerticalAlignment.Top;
            placeholder.Margin = new Thickness(10, 6, 0, 0);
            placeholder.IsHitTestVisible = false;
            placeholder.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            input.TextChanged += delegate { placeholder.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            QuietHint(input,placeholder);
            grid.Children.Add(input);
            grid.Children.Add(placeholder);
            var box = Palette.Box(grid, Palette.Inset, Brushes.Transparent, 10, 2);
            input.GotKeyboardFocus += delegate { box.BorderBrush = Palette.HoverStroke; };
            input.LostKeyboardFocus += delegate { box.BorderBrush = Brushes.Transparent; };
            AutomationProperties.SetName(input, hint);
            return box;
        }

        StackPanel ResourcePicker(Dictionary<string,int> options,Action changed,TaskDraft draft,string leadId)
        {
            const int defaultLimit=4;
            var list=Palette.Stack();
            foreach(var account in ConnectedAccounts()){
                var worker=account=="manager"?"local-main":account;
                var driver=Driver(account);
                var online=!IsRemote(account)||Data.Online(Data.Map(Data.Get(Workers,account)));
                var exhausted=AccountLimits(account).Select(Data.Map).Any(limit=>Data.Number(limit,"used")>=100 &&
                    (Data.Number(limit,"resetsAt")??Int64.MaxValue)>DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                var enabled=online&&!exhausted;
                var active=enabled&&account==leadId;
                if(draft!=null&&draft.Limits.Count>0)active=enabled&&draft.Limits.ContainsKey(worker)&&draft.Limits[worker]>0;
                int slotsCap=active&&draft!=null&&draft.Limits.ContainsKey(worker)?draft.Limits[worker]:defaultLimit;
                options[worker]=active?slotsCap:0;

                var label=OneLine(AccountName(account),13);
                var endpoint=Providers.Api(driver)?Ui.T("模型 API","Model API"):DeviceName(account);
                if(Data.Flag(Identity(account),"localModel"))endpoint=Ui.T("本地模型","Local model");
                if(exhausted)endpoint=Ui.T("额度用完","Limit reached");
                else if(!online)endpoint=Ui.T("设备离线","Offline");
                var icon=ProviderBadge(account);icon.Margin=new Thickness(0,0,8,0);
                var detail=OneLine(endpoint,11,Palette.Muted);
                detail.MaxWidth=94;detail.Margin=new Thickness(6,0,0,0);
                var team=new DockPanel();team.Children.Add(icon);team.Children.Add(Palette.Pair(label,detail));
                var row=Surface(team,null,8);
                row.Padding=new Thickness(7,0,9,0);row.Height=34;
                row.BorderThickness=new Thickness(0);row.IsEnabled=enabled;row.Opacity=enabled?1:.68;
                row.ToolTip=AccountName(account)+" · "+endpoint;
                var toggle=Small("",null);
                toggle.Height=28;toggle.Width=44;toggle.FontSize=13;
                toggle.Padding=new Thickness(0);toggle.Margin=new Thickness(4,0,0,0);
                var quantity=Small("",null);
                quantity.Height=28;quantity.Width=91;quantity.FontSize=12;
                quantity.Padding=new Thickness(0);quantity.Margin=new Thickness(4,0,0,0);
                quantity.ToolTip=Ui.T("并行 Agent 上限。按任务量自动分工，超出上限的任务排队。","Concurrent agent limit. Extra tasks queue until a slot opens.");
                AutomationProperties.SetName(quantity,Ui.T("并行数量 ","Agent limit ")+AccountName(account));
                Action paint=delegate{
                    bool selected=options[worker]>0;
                    toggle.Content=selected?"✓":"＋";
                    toggle.Foreground=selected?Palette.Mint:Palette.Muted;
                    toggle.Background=selected?Palette.AccentBack:Palette.Panel;
                    toggle.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
                    quantity.Visibility=selected?Visibility.Visible:Visibility.Collapsed;
                    quantity.Content=slotsCap+Ui.T(" 个 Agent  ▾",slotsCap==1?" agent  ▾":" agents  ▾");
                    row.Background=selected?Palette.AccentBack:Brushes.Transparent;
                    changed();
                };
                RoutedEventHandler change=delegate{options[worker]=options[worker]>0?0:slotsCap;paint();};
                row.Click+=change;toggle.Click+=change;
                quantity.Click+=delegate{
                    Choose(quantity,Enumerable.Range(1,8).Select(n=>Option((slotsCap==n?"✓  ":"    ")+n+Ui.T(" 个 Agent",n==1?" agent":" agents"),delegate{
                        slotsCap=n;options[worker]=n;paint();
                    })).ToArray());
                };
                AutomationProperties.SetName(row,Ui.T("选择执行端 ","Select worker ")+AccountName(account));
                AutomationProperties.SetName(toggle,Ui.T("切换成员 ","Toggle worker ")+AccountName(account));
                var line=Palette.Pair(row,Horizontal(quantity,toggle));
                line.Margin=new Thickness(0,1,4,1);
                paint();list.Children.Add(line);
            }
            return list;
        }
    }
}
