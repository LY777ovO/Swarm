using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

namespace SwarmDesktop
{
    sealed partial class Board : Window
    {
        readonly Runtime runtime;
        readonly string screenshot;
        readonly string preview;
        readonly DispatcherTimer timer;
        readonly DispatcherTimer clickTimer;
        readonly Grid body = new Grid();
        readonly ContentControl board = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        readonly TextBlock connection = Palette.Text(Ui.T("等待连接","Connecting"), 12, Palette.Faint);
        readonly StackPanel tabs = Palette.Stack();
        readonly DockPanel rail = new DockPanel();
        readonly ContentControl recents = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        readonly ContentControl toolbar = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center };
        const double TitleBarHeight = 48;
        const double TitleControlHeight = 30;
        Grid titleBar;
        StackPanel windowControls;
        readonly GridSplitter splitter = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Stretch, Background = Brushes.Transparent, ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.CurrentAndNext, ShowsPreview = true };
        readonly Dictionary<string, string> drafts = new Dictionary<string, string>();
        readonly Dictionary<string, string> pending = new Dictionary<string, string>();
        readonly HashSet<string> expandedMessages = new HashSet<string>();
        readonly JavaScriptSerializer json = new JavaScriptSerializer();

        IDictionary<string, object> state = Data.Map(null);
        string page = "accounts", selectedAccount = "manager", selectedSwarm, conversation, stamp;
        bool docked, refreshing, sending, reading;
        double dockWidth = 410;
        int chatVersion;
        string clickTarget;
        DateTimeOffset historyAt;
        ScrollViewer chatScroll;
        StackPanel transcript;
        TextBox composer;
        TextBlock chatStatus;
        string workStatus="",lastTranscript="";
        Button send;
        Button pinButton;
        Button startSwarm;
        Border chatPanel;

        [DllImport("user32.dll")]
        static extern uint GetDoubleClickTime();

        internal Board(Runtime runtime, string screenshot, string initialPage)
        {
            this.runtime = runtime;
            this.screenshot = screenshot;
            initialPage=initialPage??"";
            LoadTheme(initialPage);
            preview = initialPage=initialPage.Replace("-dark","").Replace("-light","").Replace("-en","");
            if (initialPage == "devices" || initialPage == "devices-hover") page = "devices";
            if (initialPage == "events") page = initialPage;

            Title = Ui.T("MergeBees（开工蜂）","MergeBees");
            MinWidth = 690;
            MinHeight = 390;
            RestoreSize();
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            Background = Palette.Background;
            Language=System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN");
            FontFamily = Palette.Family;
            FontSize = 14;
            UseLayoutRounding = true;
            ShowInTaskbar = screenshot == null;
            ShowActivated = screenshot == null;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
            TextOptions.SetTextHintingMode(this, TextHintingMode.Animated);
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = TitleBarHeight, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(14) });

            windowControls = Horizontal(
                Chrome("M2,7 L12,7", Ui.T("最小化","Minimize"), delegate { SystemCommands.MinimizeWindow(this); }),
                Chrome("M2,2 H12 V12 H2 Z", Ui.T("最大化或还原","Maximize or restore"), delegate { if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this); else SystemCommands.MaximizeWindow(this); },true),
                Chrome("M2,2 L12,12 M2,12 L12,2", Ui.T("关闭","Close"), delegate { Close(); }));
            windowControls.VerticalAlignment=VerticalAlignment.Center;
            var divider=new Border{Width=1,Height=15,Background=Palette.Border,Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center};
            var chrome=Horizontal(divider,windowControls);
            chrome.VerticalAlignment=VerticalAlignment.Center;
            chrome.Margin=new Thickness(0,0,9,0);
            titleBar=Palette.Pair(toolbar,chrome);
            titleBar.Height=TitleBarHeight;
            var top=new Border{Child=titleBar,BorderThickness=new Thickness(0,0,0,1),BorderBrush=Palette.Border};
            var main = new DockPanel();
            DockPanel.SetDock(top, Dock.Top);
            main.Children.Add(top);
            body.ColumnDefinitions.Add(new ColumnDefinition());
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
            body.Children.Add(board);
            Grid.SetColumnSpan(board, 2);
            InitAppearance();
            splitter.DragCompleted += delegate { dockWidth = body.ColumnDefinitions[1].ActualWidth; };
            System.Windows.Automation.AutomationProperties.SetName(splitter, "调整聊天区宽度");
            main.Children.Add(body);
            var root = new DockPanel();
            BuildRail();
            DockPanel.SetDock(rail, Dock.Left);
            root.Children.Add(rail);
            root.Children.Add(new Border{Child=main,Background=WorkspaceGlass(),BorderBrush=Palette.Border,BorderThickness=new Thickness(1,0,0,0)});
            SetupSurface(root,main);
            ZoomTo(zoom,false);
            body.SizeChanged += delegate { FitTaskPane(); };
            Closing += delegate { SaveSize(); };
            clickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(GetDoubleClickTime()) };
            clickTimer.Tick += delegate { clickTimer.Stop(); if (clickTarget != null) OpenChat(clickTarget, docked); };
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            timer.Tick += async delegate { await Refresh(false); await RefreshIdentities(); };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (dismiss != null) return;
                if(Keyboard.Modifiers==ModifierKeys.Control){
                    if(e.Key==Key.OemPlus||e.Key==Key.Add){ZoomTo(zoom+5);e.Handled=true;}
                    if(e.Key==Key.OemMinus||e.Key==Key.Subtract){ZoomTo(zoom-5);e.Handled=true;}
                    if(e.Key==Key.D0){ZoomTo(100);e.Handled=true;}
                }
                if (e.Key == Key.Escape && openTarget != null) { CloseFlyout(); e.Handled = true; }
                else if (e.Key == Key.Escape && conversation != null && !docked && page != "sessions") { CloseChat(); e.Handled = true; }
            };
            RenderTabs();
            RenderBoard();
            Loaded += async delegate
            {
#if SWARM_PREVIEW
                if(screenshot!=null && preview=="dispatch"){RecordDispatch();return;}
                if(screenshot!=null && preview=="title-audit"){AuditTitleBars();return;}
                if(screenshot!=null && preview=="showcase"){RecordAccounts();return;}
                if(screenshot!=null && preview=="pairing"){RecordPairing();return;}
                if(screenshot!=null && preview=="teamcheck"){AuditTeamSetup();return;}
                if(screenshot!=null && preview=="crew"){RecordCrew();return;}
                if(screenshot!=null && preview=="quota"){CaptureQuota();return;}
#endif
                await Refresh(true);
                if (screenshot == null) {
                    timer.Start();Observe(Discover);
                    try{runtime.StartJoinedWorker();}catch(Exception error){Notify(ActionError(error),true);}
                }else if(preview=="add")await Discover();
                await RefreshIdentities();
                if (screenshot != null)
                {
                    if(preview=="small"){ZoomTo(90,false);Navigate("sessions");await LoadSessions("manager");NewSolo("manager");}
                    if(preview=="workspace" || preview=="workspace-hover" || preview=="appearance" || preview=="history-hover" || preview=="drawer")await LoadSessions("manager");
                    if(preview=="drawer"){expandedAccount=ConnectedAccounts().Where(i=>!External(i)&&!IsRemote(i)).LastOrDefault()??"manager";RenderBoard();}
                    if(preview=="appearance"){
                        await Dispatcher.InvokeAsync(delegate{themeToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));ZoomTo(110);},DispatcherPriority.ContextIdle);
                        await Task.Delay(250);
                    }
#if SWARM_PREVIEW
                    if(preview=="switch")PreviewSwitch();
                    if(preview=="tiles")PreviewAccounts();
                    if(preview=="motion"){await LoadSessions("manager");RecordPreview();return;}
#endif
                    if (preview.StartsWith("devices")) Navigate("devices");
                    if (preview=="notice") { Navigate("devices"); Notify("连接已移除，列表已更新"); }
                    if (preview == "account" || preview == "newchat") { Navigate("sessions"); await LoadSessions("manager"); if (preview == "newchat") NewSolo("manager"); else await ReadChat(true); }
                    if (preview=="picker"){Navigate("swarms");await LoadSessions("manager");await CaptureDialog();return;}
                    if (preview == "add"){await CaptureDialog();return;}
                    if (preview == "create" || preview == "models") { Navigate("sessions"); await LoadSessions("manager"); await ReadChat(true); await CaptureDialog(); return; }
                    if (preview == "skills") Navigate("skills");
                    if (preview == "hidden")showHiddenTasks=true;
                    if (preview == "tasks" || preview == "task-hover" || preview=="hidden") Navigate("swarms");
                    if ((preview == "detail" || preview=="agent-hover") && Swarms.Length > 0) { OpenProject(Data.Text(Swarms[0], "id")); await ReadChat(true); }
                    if (preview == "collapsed") { Navigate("sessions"); await LoadSessions("manager"); NewSolo("manager"); ToggleRail(); }
                    if ((preview == "chat" || preview == "pinned") && Swarms.Length > 0) { OpenChat(RegisterManager(Swarms[0]), preview == "pinned", false); await ReadChat(true); }
                    if (preview.EndsWith("-hover", StringComparison.Ordinal))
                    {
                        await Dispatcher.InvokeAsync(PreviewFlyout, DispatcherPriority.ContextIdle);
                        await Task.Delay(340);
                        if (openTarget == null) { Application.Current.Shutdown(2); return; }
                    }
                    await Dispatcher.InvokeAsync(delegate { Capture(); Close(); }, DispatcherPriority.ContextIdle);
                }
            };
            Closed += delegate { clickTimer.Stop(); timer.Stop(); CloseFlyout(); runtime.Dispose(); };
        }

        IDictionary<string, object> Project { get { return Data.Map(Data.Get(state, "project")); } }
        IDictionary<string, object> Tasks { get { return Data.Map(Data.Get(state, "tasks")); } }
        IDictionary<string, object> Workers { get { return Data.Map(Data.Get(state, "agents")); } }
        IDictionary<string, object> Roster { get { return Data.Map(Data.Get(state, "roster")); } }
        IDictionary<string, object> Devices { get { return Data.Map(Data.Get(Roster, "devices")); } }
        IDictionary<string, object> Agents { get { return Data.Map(Data.Get(Roster, "agents")); } }
        IDictionary<string, object>[] Swarms { get { return Data.List(state, "swarmTasks").Select(Data.Map).ToArray(); } }

        bool refreshPending;
        async void ReadLatest(){
            try{await ReadChat(false);}catch(Exception e){Notify(ActionError(e),true);}
        }
        async Task Refresh(bool force)
        {
            if (refreshing || dismiss!=null || sending) { refreshPending |= force; return; }
            force |= refreshPending;
            refreshPending = false;
            refreshing = true;
            try
            {
                state = await runtime.Read();
                connection.Text = Ui.T("已连接","Connected");
                connection.ToolTip = null;
                connection.Foreground = Palette.Mint;
                var agents = Workers.Values.Select(Data.Map).Select(w => new { id = Data.Text(w, "id"), machine = Data.Text(w, "machine"), online = Data.Online(w), blocked = Data.Flag(w, "quotaBlocked"), healthy = Data.Flag(w, "healthy") });
                var limit = Data.Map(Data.Get(state, "accounts")).Values.Select(Data.Map).Select(w => Data.Get(w, "limits"));
                var next = page=="swarm"||page=="swarms"
                    ?json.Serialize(new { Swarms,Roster,agents=agents.ToArray() })
                    :json.Serialize(new { Roster,agents=agents.ToArray(),limits=limit.ToArray() });
                if (force || ((appearanceDirty || next != stamp) && openTarget == null && hoverTarget == null))
                {
                    stamp = next;
                    if (force || appearanceDirty || (page != "sessions" && page != "skills")) RenderBoard();
                }
                if(screenshot==null && !refreshingRoutes)await AutoRoute();
                if(page=="accounts"&&screenshot==null && expandedAccount!=null){
                    foreach(var source in LocalSources(expandedAccount).ToArray()){
                        DateTime last;
                        if(!historyLoading.Contains(source)&&(!recentRead.TryGetValue(source,out last)||(DateTime.UtcNow-last).TotalSeconds>45))ObserveSession(source);
                    }
                }
                if (conversation != null && !reading && !sending && (force || DateTimeOffset.UtcNow - historyAt > TimeSpan.FromSeconds(4))) ReadLatest();
            }
            catch (Exception e)
            {
                connection.Text = Ui.T("○  等待本机","Connecting…");
                connection.Foreground = Palette.Amber;
                connection.ToolTip = e.Message;
            }
            finally { refreshing = false; }
        }

        string SizeFile { get { return Path.Combine(runtime.Root,".swarm","window-size.json"); } }
        void RestoreSize()
        {
            double w=930, h=592;
            if(screenshot==null && File.Exists(SizeFile))
            {
                try {
                    var saved=json.Deserialize<int[]>(File.ReadAllText(SizeFile));
                    if(saved!=null && saved.Length==2 && saved[0]>=MinWidth && saved[1]>=MinHeight){ w=saved[0];h=saved[1]; }
                } catch(Exception) { }
            }
            Width=Math.Min(w,SystemParameters.WorkArea.Width);
            Height=Math.Min(h,SystemParameters.WorkArea.Height);
        }
        void SaveSize()
        {
            if(screenshot!=null) return;
            var bounds=RestoreBounds;
            if(bounds.IsEmpty || bounds.Width<MinWidth || bounds.Height<MinHeight) return;
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(SizeFile));
                File.WriteAllText(SizeFile,json.Serialize(new[]{(int)Math.Round(bounds.Width),(int)Math.Round(bounds.Height)}));
            } catch(IOException) { } catch(UnauthorizedAccessException) { }
        }
        void FitTaskPane()
        {
            if(page!="swarm" || conversation==null || body.ColumnDefinitions.Count!=2)return;
            var space = body.ActualWidth>0?body.ActualWidth:Width-rail.Width-10;
            body.ColumnDefinitions[1].Width=new GridLength(Math.Max(199,Math.Min(264,space*.34)));
        }

        void Navigate(string route)
        {
            CloseFlyout();
            clickTimer.Stop();
            clickTarget = null;
            if (conversation != null) CloseChat();
            CloseNotice();
            page = route;
            RenderTabs();
            RenderBoard();
            if ((screenshot == null || preview=="motion" || preview=="dispatch") && board.Content is FrameworkElement) Reveal((FrameworkElement)board.Content);
        }

        void RenderTabs()
        {
            MoveMarker();
            tabs.Children.Clear();
            tabs.Children.Add(Nav("accounts", Ui.T("账号","Accounts"), "\uE77B"));
            tabs.Children.Add(Nav("swarms", Ui.T("协作任务","Tasks"), "\uE8FD"));
            tabs.Children.Add(Nav("skills", "Skills", "\uE74C"));
            tabs.Children.Add(Nav("devices", Ui.T("设备与账号","Devices & accounts"), "\uE713"));
        }
        void ScheduleChat(string key)
        {
            if (clickTimer.IsEnabled && clickTarget == key)
            {
                clickTimer.Stop();
                OpenChat(key, true);
                return;
            }
            clickTarget = key;
            clickTimer.Stop();
            clickTimer.Start();
        }

        void DoubleChat(Button button, string key)
        {
            button.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs args)
            {
                if (args.ClickCount < 2) return;
                clickTimer.Stop();
                args.Handled = true;
                OpenChat(key, true);
            };
        }

        void OpenChat(string key, bool pin, bool read = true)
        {
            CloseFlyout();
            if(page=="sessions" && chats.ContainsKey(key) && selectedAccount!=Chat(key).Account){selectedAccount=Chat(key).Account;RenderBoard();}
            if (conversation != key)
            {
                SaveDraft();
                if (chatPanel != null) body.Children.Remove(chatPanel);
                conversation = key;
                reading=false;
                workStatus=lastTranscript="";
                chatVersion++;
                chatPanel = ConversationPanel(key);
                ShowTranscript(new object[0], "正在读取会话…");
                var recentView = recents.Content as ScrollViewer;
                if (recentView != null)
                {
                    var panel = (StackPanel)recentView.Content;
                    foreach (var row in panel.Children.OfType<StackPanel>().SelectMany(list => list.Children.OfType<Button>()))
                        row.Background = (string)row.Tag == key ? Palette.AccentBack : Brushes.Transparent;
                }
            }
            docked = pin;
            PositionChat();
            if (read) ObserveChat();
        }

        void PositionChat()
        {
            if (body.Children.Contains(chatPanel)) body.Children.Remove(chatPanel);
            body.Children.Remove(splitter);
            body.ColumnDefinitions[1].MinWidth = docked ? 310 : 0;
            body.ColumnDefinitions[1].Width = new GridLength(docked ? Math.Min(dockWidth, Math.Max(310, ActualWidth - rail.Width - 274)) : 0);
            Grid.SetColumnSpan(board, docked ? 1 : 2);
            chatPanel.Margin = docked ? new Thickness(4, 6, 12, 12) : new Thickness(14, 11, 14, 11);
            chatPanel.Width = docked ? Double.NaN : 426;
            chatPanel.HorizontalAlignment = docked ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
            chatPanel.Effect = docked ? null : new DropShadowEffect { BlurRadius = 23, ShadowDepth = 3, Opacity = .13 };
            if (page == "swarm") {
                body.ColumnDefinitions[1].MinWidth=0;
                FitTaskPane();
                Grid.SetColumn(board,1); Grid.SetColumnSpan(board,1);
                chatPanel.Margin=new Thickness(0); chatPanel.Effect=null;
                chatPanel.BorderThickness=new Thickness(0);chatPanel.CornerRadius=new CornerRadius(0);
                chatPanel.Width=Double.NaN;chatPanel.HorizontalAlignment=HorizontalAlignment.Stretch;
                Grid.SetColumn(chatPanel,0); Grid.SetColumnSpan(chatPanel,1); body.Children.Add(chatPanel);
                if(screenshot==null)Reveal(chatPanel);return;
            }
            if (page == "sessions")
            {
                chatPanel.Margin = new Thickness(0);
                chatPanel.Width = Double.NaN;
                chatPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
                chatPanel.Effect = null;
                chatPanel.BorderThickness = new Thickness(0);
                chatPanel.CornerRadius = new CornerRadius(0);
                body.ColumnDefinitions[1].MinWidth = 0;
                body.ColumnDefinitions[1].Width = new GridLength(0);
                docked = false;
            }
            Grid.SetColumn(chatPanel, docked ? 1 : 0);
            Grid.SetColumnSpan(chatPanel, docked ? 1 : 2);
            body.Children.Add(chatPanel);
            if (SystemParameters.ClientAreaAnimation && screenshot == null)
                chatPanel.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(.3, 1, TimeSpan.FromMilliseconds(140)));
            if (docked) body.Children.Add(splitter);
            pinButton.Content = docked ? "浮动" : "固定右侧";
        }

        string DraftId(string key){return Chat(key).Account=="manager"?currentLogin+"/"+key:key;}
        void SaveDraft() { if (conversation != null && composer != null) drafts[DraftId(conversation)] = composer.Text; }

        void CloseChat()
        {
            clickTimer.Stop();
            clickTarget = null;
            SaveDraft();
            chatVersion++;
            conversation = null;
            if (chatPanel != null) body.Children.Remove(chatPanel);
            body.Children.Remove(splitter);
            body.ColumnDefinitions[1].MinWidth = 0;
            body.ColumnDefinitions[1].Width = new GridLength(0);
            Grid.SetColumn(board,0); Grid.SetColumnSpan(board, 2);
            docked = false;
        }

        Border ConversationPanel(string key)
        {
            var reference = Chat(key);
            var taskChat = reference.IsManager;
            pinButton = Small("固定右侧", delegate { docked = !docked; PositionChat(); });
            pinButton.ToolTip = "固定或还原浮层";
            var close = Small("×", delegate { CloseChat(); });
            System.Windows.Automation.AutomationProperties.SetName(close, "关闭聊天");
            var actions = Horizontal();
            startSwarm = Small(Ui.T("发起协作","Start collaboration"), async delegate { await CreateSwarm(reference); });
            actions.Children.Add(startSwarm);
            if (!taskChat && page != "sessions") { actions.Children.Add(pinButton); actions.Children.Add(close); }
            var bar = Palette.Pair(OneLine(reference.Thread.Length == 0 ? "" : reference.Title, 14), actions);
            if(taskChat) bar.Visibility=Visibility.Collapsed;
            bar.Margin = new Thickness(18, 10, 13, 9);
            var flow = new DockPanel { Background = page=="swarm"?Palette.EdgeLight:Palette.Panel, LastChildFill = true };
            DockPanel.SetDock(bar, Dock.Top);
            flow.Children.Add(bar);

            chatStatus = Palette.Text("", 11, Palette.Faint);
            var style=new Style(typeof(TextBlock));
            var trigger=new Trigger{Property=TextBlock.TextProperty,Value=""};
            trigger.Setters.Add(new Setter(VisibilityProperty,Visibility.Collapsed));
            style.Triggers.Add(trigger);chatStatus.Style=style;
            composer = Input(true);
            composer.AcceptsReturn = true;
            composer.MinHeight = 31;
            composer.MaxHeight = 128;
            composer.MaxLength = 3000;
            composer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            composer.BorderThickness = new Thickness(0);
            composer.Background = Brushes.Transparent;
            composer.ToolTip = "输入消息，Ctrl+Enter 发送";
            System.Windows.Automation.AutomationProperties.SetName(composer, "消息");
            string draft;
            if (drafts.TryGetValue(DraftId(key), out draft)) composer.Text = draft;
            composer.FontSize=13;composer.Padding=new Thickness(6,5,6,4);
            var placeholder = Palette.Text(taskChat ? Ui.T("问问进度，或者说说想改哪里","Ask how it’s going or change the plan") : Ui.T("今天想做点什么？","What are we working on today?"), 13, Palette.Faint);
            placeholder.IsHitTestVisible = false;
            placeholder.Margin = new Thickness(8,5,0,0);placeholder.Opacity=.64;
            QuietHint(composer,placeholder);
            placeholder.Visibility = composer.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var input = new Grid();
            input.Children.Add(composer);
            input.Children.Add(placeholder);
            send = Palette.Button("", async delegate { await Send(); }, Palette.Accent, Palette.OnAccent, 16);
            send.Width = send.Height = 32;
            var arrow=LineIcon("M3,7 L7,3 L11,7 M7,3 V11",Palette.OnAccent);
            send.Content=arrow;
            send.VerticalAlignment=VerticalAlignment.Center;
            send.HorizontalContentAlignment=HorizontalAlignment.Center;
            send.VerticalContentAlignment=VerticalAlignment.Center;
            send.Padding = new Thickness(0);
            send.BorderThickness = new Thickness(0);
            System.Windows.Automation.AutomationProperties.SetName(send, "发送消息");
            composer.TextChanged += delegate { placeholder.Visibility = composer.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; UpdateComposer(); };
            composer.PreviewKeyDown += async delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; await Send(); }
            };
            var footer = Palette.Box(Palette.Stack(ComposerTools(key, input),chatStatus), Palette.Panel, Palette.Border, 16, 7);
            footer.SnapsToDevicePixels=true;
            footer.Margin = new Thickness(20, 8, 20, 18);
            DockPanel.SetDock(footer, Dock.Bottom);
            flow.Children.Add(footer);
            transcript = Palette.Stack();
            transcript.Margin = new Thickness(22, 12, 22, 6);
            chatScroll = Scroll(transcript);
            flow.Children.Add(chatScroll);
            UpdateComposer();
            return Palette.Box(flow, page=="swarm"?Brushes.Transparent:Palette.Panel, Palette.Border, 16, 0);
        }

        void UpdateComposer()
        {
            var current = Chat(conversation);
            var enabled = !current.Remote;
            startSwarm.Visibility = enabled && !current.IsManager && current.Thread.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            composer.IsEnabled = enabled && !sending;
            send.IsEnabled = enabled && !sending && (!String.IsNullOrWhiteSpace(composer.Text) || Settings(conversation).Files.Count > 0);
            send.Opacity = send.IsEnabled ? 1 : .32;
            if (!sending) chatStatus.Text = pending.ContainsKey(conversation) ? Ui.T("已进入 Codex 队列","Queued in Codex") : enabled ? workStatus : Ui.T("远端会话 · 只读","Remote chat · Read only");
        }

        async void ObserveChat() { await ReadChat(true); }

        async Task ReadChat(bool force)
        {
            if (conversation == null || (reading && !force) || sending) return;
            var version = chatVersion;
            var key = conversation;
            var current = Chat(key);
            reading = true;
            historyAt = DateTimeOffset.UtcNow;
            try
            {
                if (current.Thread.Length == 0)
                {
                    if (force && version == chatVersion) ShowTranscript(new object[0], "发送第一条消息，开启独立聊天。");
                    return;
                }
                var data = current.Remote ? await runtime.Admin("/api/transcript", new { attempt = current.Attempt })
                    : await runtime.Manager(current.Thread, null, AccountProfile(current.Account));
                if (version != chatVersion||sending) return;
                var entries = Data.List(data, "messages");
                string queued;
                if (pending.TryGetValue(key, out queued) && entries.Select(Data.Map).Any(item => Data.Text(item, "role") == "user" && Data.Text(item, "text").Trim() == queued)) pending.Remove(key);
                var raw=Data.Text(data,"activity");
                var failed=Data.Flag(data,"failed");
                workStatus=failed?FailureStatus(current.Account,raw):raw;
                chatStatus.Foreground=failed?Palette.Danger:Palette.Faint;
                chatStatus.ToolTip=failed&&raw.Length>0?raw:null;
                var fingerprint=json.Serialize(entries)+workStatus+pending.ContainsKey(key);
                if(force||lastTranscript!=fingerprint){
                    lastTranscript=fingerprint;
                    ShowTranscript(entries,workStatus.Length==0?Ui.T("还没有可见消息","No messages yet"):workStatus+"…");
                }
            }
            catch (Exception)
            {
                if (version == chatVersion && transcript.Children.Count <= 1) ShowTranscript(new object[0], "暂未读取到该会话的消息。关闭后重新打开可重试。");
            }
            finally { if (version == chatVersion) { reading = false; UpdateComposer(); } }
        }

        void ShowTranscript(object[] entries, string empty)
        {
            var atBottom = chatScroll.ScrollableHeight - chatScroll.VerticalOffset < 75;
            transcript.Children.Clear();
            foreach (var item in entries.Select(Data.Map))
            {
                var role=Data.Text(item,"role");
                if(role=="activity"||role=="update"){
                    var detail=Palette.Text(Data.Text(item,"text"),role=="activity"?12:page=="swarm"?13:14,role=="activity"?Palette.Faint:Palette.Muted);
                    var strip=new Border{Child=detail,BorderThickness=new Thickness(2,0,0,0),BorderBrush=role=="activity"?Palette.Border:Palette.Honey,Padding=new Thickness(10,0,0,0),Margin=new Thickness(5,5,5,7)};
                    transcript.Children.Add(strip);
                    continue;
                }
                var user = role=="user";
                var body = Palette.Text("", page=="swarm"?13:14, Palette.Body);
                var text = Data.Text(item, "text").Trim();
                var token = conversation + "/" + Data.Text(item, "id");
                var longInput = user && text.Length > 270;
                var expanded = expandedMessages.Contains(token);
                RenderInline(body, longInput && !expanded ? text.Substring(0, 230) + "…" : text);
                var content = Palette.Stack();
                body.LineHeight = page=="swarm"?21:23;
                body.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                content.Children.Add(body);
                if (longInput)
                {
                    var toggle = Small(expanded ? "收起" : "展开消息", delegate {
                        if (!expandedMessages.Add(token)) expandedMessages.Remove(token);
                        ShowTranscript(entries, empty);
                    });
                    toggle.HorizontalAlignment = HorizontalAlignment.Left;
                    toggle.Background = Palette.Inset;
                    toggle.BorderBrush = Brushes.Transparent;
                    toggle.Foreground = Palette.Accent;
                    toggle.Margin = new Thickness(0, 5, 0, 0);
                    content.Children.Add(toggle);
                }
                var section = Palette.Box(content, user ? Palette.Inset : Brushes.Transparent, Brushes.Transparent, 13, user ? 10 : 2);
                section.Margin = new Thickness(user ? 38 : 0, 0, 0, page=="swarm"?13:18);
                section.HorizontalAlignment = user ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
                section.ContextMenu=Menu(Option("复制消息",delegate{CopyText(text);}));
                transcript.Children.Add(section);
            }
            if (entries.Length == 0 && Chat(conversation).Thread.Length == 0)
            {
                var start = Palette.Stack(Flight(), Palette.Text("想一起做点什么？", 19, Palette.White));
                start.HorizontalAlignment = HorizontalAlignment.Center;
                start.Margin = new Thickness(0, Math.Max(0, (ActualHeight-420)*.37), 0, 0);
                ((FrameworkElement)start.Children[0]).HorizontalAlignment = HorizontalAlignment.Center;
                ((FrameworkElement)start.Children[1]).HorizontalAlignment=HorizontalAlignment.Center;
                transcript.Children.Add(start);
            }
            else if (entries.Length == 0) transcript.Children.Add(Palette.Text(empty, 13, Palette.Faint));
            string queued;
            if (pending.TryGetValue(conversation, out queued)) transcript.Children.Add(Palette.Box(Palette.Stack(Palette.Text("你 · 已入队", 11, Palette.Faint), Palette.Text(queued, 14, Palette.White)), Palette.Inset));
            if (atBottom) Dispatcher.BeginInvoke(new Action(chatScroll.ScrollToEnd), DispatcherPriority.Loaded);
        }

        async Task Send()
        {
            if (conversation == null || sending || !send.IsEnabled) return;
            var key = conversation;
            var current = Chat(key);
            var text = composer.Text.Trim();
            var editor = composer;
            var savedKey=DraftId(key);
            sending = true;
            UpdateComposer();
            chatStatus.Text = "正在交给 Codex…";
            string error = null;
            try
            {
                await VerifyLogin(current.Account);
                if(current.IsManager){
                    var group=Swarms.FirstOrDefault(g=>"manager/"+Data.Text(g,"id")==key);
                    var project=Data.Map(Data.Get(group,"project"));
                    var expected=Data.Text(Data.Map(Data.Get(project,"bindings")),current.Account);
                    if(expected.Length>0 && LoginKey(Identity(current.Account))!=expected)throw new InvalidOperationException(Ui.T("请先切回此任务绑定的工作区","Return to the original workspace to continue"));
                }
                if(conversation!=key||!chats.ContainsKey(key)||DraftId(key)!=savedKey)return;
                var message = current.IsManager ? "关于 MergeBees 任务 " + key.Substring("manager/".Length) + "，请跟进以下消息。如需改需求，对受影响的工作调用 swarm_revise。已声明依赖的下游会自动续跑，给已有任务补依赖可调用 swarm_dependencies。\n" + text : text;
                if (current.Thread.Length == 0 || Settings(key).Custom)
                {
                    await DirectTurn(key,message);
                    if(conversation==key) { editor.Clear(); CloseChat(); OpenChat(key,current.IsManager,false); }
                }
                else
                {
                    await runtime.Manager(current.Thread, message, AccountProfile(current.Account));
                    pending[key] = message;
                }
                drafts.Remove(savedKey);
                if (editor.Text.Trim() == text) editor.Clear();
            }
            catch (Exception e) { error = e.Message; }
            finally
            {
                sending = false;
            }
            if (conversation == null) return;
            UpdateComposer();
            if (conversation != key) return;
            if (error != null) {chatStatus.Text=FailureStatus(current.Account,error);chatStatus.Foreground=Palette.Danger;chatStatus.ToolTip=error;}
            else await ReadChat(true);
        }

        string FailureStatus(string account,string reason){
            var message=Human(reason);
            var now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var blocked=AccountLimits(account).Select(Data.Map).Where(l=>Data.Number(l,"used")>=100)
                .Select(l=>Data.Number(l,"resetsAt")).Where(v=>v.HasValue&&v.Value>now).Select(v=>v.Value).ToArray();
            if(blocked.Length>0 && (QuotaFailure(reason) || String.IsNullOrWhiteSpace(reason))){
                var reset=DateTimeOffset.FromUnixTimeSeconds((long)blocked.Max()).ToLocalTime().ToString("M/d HH:mm");
                return Ui.T("当前账号额度已用完。预计 "+reset+" 恢复。","Usage limit reached. Expected reset "+reset+".");
            }
            return String.IsNullOrWhiteSpace(message)?Ui.T("Codex 未返回失败原因。可以重试，或在原会话查看。","Codex did not return an error reason. Retry or check the original chat."):message;
        }

    }
}
