using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace SwarmDesktop
{
    sealed partial class Board
    {
        readonly Dictionary<string, IDictionary<string, object>> identities = new Dictionary<string, IDictionary<string, object>>();
        readonly Dictionary<string, string> displayNames = new Dictionary<string, string>();
        readonly Canvas flyoutLayer = new Canvas();
        readonly DispatcherTimer hoverDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(210) };
        readonly DispatcherTimer dismissDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        FrameworkElement hoverTarget, openTarget, firstPreview;
        Func<FrameworkElement> hoverContent;
        DateTimeOffset nextIdentities;
        bool loadingIdentities, appearanceDirty, previewingHover, identityReadFailed;

        string DisplayNamesPath { get { return Path.Combine(runtime.Root, ".swarm", "display-names.json"); } }
        IDictionary<string, object> Identity(string id)
        {
            IDictionary<string, object> account;
            return identities.TryGetValue(id, out account) ? account : Data.Map(null);
        }

        int zoom=100;
        string ThemePath { get{return Path.Combine(runtime.Root,".swarm","appearance.json");} }
        void LoadTheme(string pageName){
            bool dark=false;
            try{
                if(File.Exists(ThemePath)){
                    var values=json.Deserialize<int[]>(File.ReadAllText(ThemePath));
                    if(values!=null && values.Length>=2){dark=values[0]==1;zoom=values[1];Ui.English=values.Length>2&&values[2]==1;}
                }
            }catch(Exception){zoom=100;}
            if(screenshot!=null){dark=pageName.EndsWith("-dark");zoom=100;Ui.English=pageName.Contains("-en");}
            Palette.Apply(dark);
        }
        void SaveTheme(){
            if(screenshot!=null)return;
            try{File.WriteAllText(ThemePath,json.Serialize(new[]{Palette.Dark?1:0,zoom,Ui.English?1:0}));}
            catch(IOException){Notify("当前显示设置未能保存");}
            catch(UnauthorizedAccessException){Notify("没有权限保存显示设置");}
        }
        Button zoomReset,smaller,larger,themeToggle;
        static readonly DependencyProperty NominalSize=DependencyProperty.RegisterAttached("NominalSize",typeof(double),typeof(Board),new PropertyMetadata(0.0));
        void SizeText(FrameworkElement element){
            var text=element as TextBlock;
            var control=element as Control;
            if(text==null && !(control is Button) && !(control is TextBox))return;
            if(text!=null && text.FontFamily.Source.Contains("Fluent Icons"))return;
            var property=text!=null?TextBlock.FontSizeProperty:Control.FontSizeProperty;
            double baseline=(double)element.GetValue(NominalSize);
            if(baseline==0){
                if(element.ReadLocalValue(property)==DependencyProperty.UnsetValue)return;
                baseline=(double)element.GetValue(property);
                element.SetValue(NominalSize,baseline);
            }
            double size=zoom>=100?baseline:Math.Max(12,Math.Round(baseline*zoom/100.0,MidpointRounding.AwayFromZero));
            element.SetCurrentValue(property,size);
        }
        void ResizeTextTree(DependencyObject parent){
            var el=parent as FrameworkElement;
            if(el!=null)SizeText(el);
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)ResizeTextTree(VisualTreeHelper.GetChild(parent,i));
        }
        void ZoomTo(int value,bool save=true){
            zoom=Math.Min(125,Math.Max(90,value));
            double k=Math.Max(1,zoom/100.0);
            stage.LayoutTransform=k==1?Transform.Identity:new ScaleTransform(k,k);
            ResizeTextTree(stage);
            MinWidth=690*Math.Max(k,1);MinHeight=390*Math.Max(k,1);
            if(zoomReset!=null){
                zoomReset.Content=zoom+"%";
                smaller.IsEnabled=zoom>90;larger.IsEnabled=zoom<125;
                smaller.Opacity=smaller.IsEnabled?1:.35;larger.Opacity=larger.IsEnabled?1:.35;
            }
            if(save)SaveTheme();
        }
        FrameworkElement DisplayTools(){
            themeToggle=Tool(Ui.T("切换主题","Theme"),"\uE708",delegate{});
            var toggle=themeToggle;
            Action update=delegate{
                toggle.Content=Glyph(Palette.Dark?"\uE706":"\uE708",15);
                toggle.ToolTip=Palette.Dark?Ui.T("切换到浅色","Light mode"):Ui.T("切换到深色","Dark mode");
            };
            toggle.Click+=delegate{CloseFlyout();Palette.Apply(!Palette.Dark);update();SaveTheme();};
            update();
            smaller=Tool(Ui.T("减小字号","Smaller text"),"\uE738",delegate{ZoomTo(zoom-5);});
            larger=Tool(Ui.T("增大字号","Larger text"),"\uE710",delegate{ZoomTo(zoom+5);});
            zoomReset=Small(zoom+"%",delegate{ZoomTo(100);});
            zoomReset.Width=50;zoomReset.Height=29;zoomReset.Padding=new Thickness(0);zoomReset.Margin=new Thickness(0);
            zoomReset.Background=Brushes.Transparent;zoomReset.BorderThickness=new Thickness(0);
            zoomReset.ToolTip="恢复默认字号   Ctrl + 0";
            smaller.ToolTip="减小字号   Ctrl + -";larger.ToolTip="增大字号   Ctrl + +";
            smaller.IsEnabled=zoom>90;larger.IsEnabled=zoom<125;
            var tools=collapsed?Palette.Stack(toggle):Horizontal(toggle,new Border{Width=1,Height=14,Background=Palette.Border,Margin=new Thickness(8,0,8,0)},smaller,zoomReset,larger);
            tools.HorizontalAlignment=HorizontalAlignment.Center;
            return tools;
        }

        void InitAppearance()
        {
            try{if(File.Exists(IdentityStore))foreach(var e in json.Deserialize<Dictionary<string,string>>(File.ReadAllText(IdentityStore)))remembered[e.Key]=e.Value;}catch(Exception){}
            EventManager.RegisterClassHandler(typeof(FrameworkElement),FrameworkElement.LoadedEvent,new RoutedEventHandler(delegate(object sender,RoutedEventArgs args){
                if(zoom<100)SizeText((FrameworkElement)sender);
            }));
            try
            {
                if (File.Exists(DisplayNamesPath))
                    foreach (var item in json.Deserialize<Dictionary<string, string>>(File.ReadAllText(DisplayNamesPath))) displayNames[item.Key] = item.Value;
            }
            catch (IOException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }

            Panel.SetZIndex(flyoutLayer, 20);
            Grid.SetColumnSpan(flyoutLayer, 2);
            body.Children.Add(flyoutLayer);
            hoverDelay.Tick += delegate {
                hoverDelay.Stop();
                if (hoverTarget != null && hoverContent != null && (hoverTarget.IsMouseOver || hoverTarget.IsKeyboardFocused || screenshot != null)) OpenFlyout(hoverTarget, hoverContent(),flyoutOrigin);
            };
            dismissDelay.Tick += delegate { dismissDelay.Stop(); CloseFlyout(); };
            body.SizeChanged += delegate { CloseFlyout(); };
            Deactivated += delegate { CloseFlyout(); };
        }

        async Task RefreshIdentities()
        {
            if (loadingIdentities || DateTimeOffset.UtcNow < nextIdentities) return;
            loadingIdentities = true;
            nextIdentities = DateTimeOffset.UtcNow.AddSeconds(35);
            try
            {
                var local = new[] { "manager" }.Concat(Agents.Values.Select(Data.Map).Select(slot => Data.Text(slot, "id")).Where(id => id != "local-main" && !IsRemote(id)));
                var slots=local.Distinct().Where(id=>!idleProfiles.ContainsKey(id)||idleProfiles[id]<DateTime.UtcNow).ToArray();
                // Probe signed profiles first. Do not spawn an app-server for every empty slot at once.
                var pending=slots.OrderByDescending(id=>id=="manager"||Data.Flag(Identity(id),"authenticated")).ToArray();
                for(int n=0;n<pending.Length;n+=2)await Task.WhenAll(pending.Skip(n).Take(2).Select(RefreshAccount));
                await ReconcileCodexWorkspaces();
            }
            finally { loadingIdentities = false; }
        }

        readonly HashSet<string> quotaReads=new HashSet<string>(),quotaErrors=new HashSet<string>(),quotaStale=new HashSet<string>();
        readonly Dictionary<string,DateTime> idleProfiles=new Dictionary<string,DateTime>();
        string quotaOwner;
        // Only numeric limit windows, keyed by the verified account and workspace.
        void SavedLimits(string id,IDictionary<string,object> account,bool write){
            var key=Data.Text(account,"loginKey");
            if(key.Length!=64||!key.All(Uri.IsHexDigit)||!Data.Flag(account,"authenticated"))return;
            var file=Path.Combine(runtime.Root,".swarm","quota-"+key+".json");
            try{
                if(write){
                    if(screenshot!=null)return;
                    var limits=Data.List(account,"limits").Select(Data.Map).Select(l=>new{minutes=Data.Number(l,"minutes"),used=Data.Number(l,"used"),resetsAt=Data.Number(l,"resetsAt")}).ToArray();
                    File.WriteAllText(file,json.Serialize(new {limits,synced=Data.Text(account,"synced")}));
                }else if(File.Exists(file) && DateTime.UtcNow-File.GetLastWriteTimeUtc(file)<TimeSpan.FromHours(6)){
                    var cache=Data.Map(json.DeserializeObject(File.ReadAllText(file)));
                    var limits=Data.List(cache,"limits").Where(v=>Data.Number(Data.Map(v),"resetsAt")>DateTimeOffset.UtcNow.ToUnixTimeSeconds()).ToArray();
                    if(limits.Length==0)return;
                    account["limits"]=limits;account["synced"]=Data.Text(cache,"synced");quotaStale.Add(id);
                }
            }catch(Exception){ /* Optional cache. Never affect authentication. */ }
        }
        async void RefreshQuotaOnly(string id){await RefreshAccount(id);}
        void UpdateQuotaPopup(string id){
            if(openTarget==null||quotaOwner!="limits/"+id||!body.IsAncestorOf(openTarget))return;
            OpenFlyout(openTarget,AccountPreview(id),flyoutOrigin);
        }
        async Task RefreshAccount(string id)
        {
            if(!quotaReads.Add(id))return;
            try{
                UpdateQuotaPopup(id);
                await ReadAccount(id);
            }finally{
                quotaReads.Remove(id);
                UpdateQuotaPopup(id);
            }
        }
        async Task ReadAccount(string id)
        {
            var profile = AccountProfile(id);
            try
            {
                if(External(id)){PublishIdentity(id,await runtime.ClientCheck(Driver(id),id));return;}
                if (!identities.ContainsKey(id)||!Data.Flag(Identity(id),"authenticated"))
                {
                    var basic = await runtime.Identity(profile, true);
                    SavedLimits(id,basic,false);
                    PublishIdentity(id, basic);
                    if (!Data.Flag(basic, "authenticated")) {if(id!="manager")idleProfiles[id]=DateTime.UtcNow.AddMinutes(4);return;}
                    idleProfiles.Remove(id);
                }
                var snapshot=await runtime.Identity(profile);
                var last=Identity(id);
                quotaErrors.Remove(id);quotaStale.Remove(id);
                if(Data.List(snapshot,"limits").Length>0){
                    snapshot["synced"]=DateTime.Now.ToString("M/d HH:mm");
                    SavedLimits(id,snapshot,true);
                }
                else if(LoginKey(snapshot).Length>0&&LoginKey(snapshot)==LoginKey(last)&&Data.List(last,"limits").Length>0){
                    snapshot["limits"]=Data.List(last,"limits").Where(v=>(Data.Number(Data.Map(v),"resetsAt")??Int64.MaxValue)>DateTimeOffset.UtcNow.ToUnixTimeSeconds()).ToArray();snapshot["synced"]=Data.Text(last,"synced");quotaStale.Add(id);
                }
                else SavedLimits(id,snapshot,false);
                PublishIdentity(id,snapshot);
                return;
            }
            catch (Exception)
            {
                quotaErrors.Add(id);if(Data.List(Identity(id),"limits").Length>0)quotaStale.Add(id);
                nextIdentities = DateTimeOffset.UtcNow.AddSeconds(10);
            }
            if (!External(id) && !identities.ContainsKey(id))
            {
                try { var basic=await runtime.Identity(profile,true);SavedLimits(id,basic,false);PublishIdentity(id,basic); }
                catch (Exception) { if(id!="manager")return;identityReadFailed=true; if(page=="accounts" && dismiss==null)RenderBoard(); }
            }
        }

        void PublishIdentity(string id, IDictionary<string, object> account)
        {
            if(id=="manager")identityReadFailed=false;
            var old=Identity(id);
            if (json.Serialize(old) == json.Serialize(account)) return;
            if(old.ContainsKey("synced") && account.ContainsKey("synced")){
                old["synced"]=account["synced"];
                if(json.Serialize(old)==json.Serialize(account))return;
            }
            if(id!="manager" && LoginKey(old)!=LoginKey(account)){
                if(LoginKey(old).Length>0)profileVersion++;
                histories.Remove(id);recentRead.Remove(id);models.Remove(id);
                if(conversation!=null&&Chat(conversation).Account==id){CloseChat();page="accounts";RenderTabs();}
            }
            if(id=="manager")RememberLogin(account);
            else if(!IsRemote(id)&&!External(id)&&Data.Flag(account,"authenticated"))RememberWorkspace(account);
            identities[id] = account;
            if (page != "accounts" && page != "devices" && page != "sessions") return;
            if (openTarget == null && hoverTarget == null && !recents.IsKeyboardFocusWithin && dismiss==null) RenderBoard();
            else appearanceDirty = true;
        }

        string DisplayName(string kind, string id)
        {
            string name;
            return displayNames.TryGetValue(kind + "/" + (kind=="account"&&id=="manager"&&currentLogin.Length>0?currentLogin:id), out name) ? name : "";
        }

        static string ShortIdentity(string email)
        {
            var separator = email.IndexOf('@');
            if (separator < 0) return email;
            var name = email.Substring(0, Math.Min(separator, 3));
            var suffix = separator >= 8 ? email.Substring(separator - 2, 2) : "";
            return name + "…" + suffix + email.Substring(separator);
        }

        string MachineName(string id)
        {
            if (id == "local") return Environment.MachineName;
            var host = Agents.Values.Select(Data.Map).Where(slot => Data.Text(slot, "device") == id).Select(Worker)
                .Where(worker => !String.IsNullOrEmpty(Data.Text(worker, "machine"))).OrderByDescending(worker => Data.Time(worker, "lastAt")).FirstOrDefault();
            return host == null ? "" : Data.Text(host, "machine");
        }

        string DeviceTitle(string id)
        {
            var alias = DisplayName("device", id);
            if (alias.Length > 0) return alias;
            var name = MachineName(id);
            if (name.Length > 0) return name;
            var assigned = Data.Text(Data.Map(Data.Get(Devices, id)), "label");
            return assigned == "第二台电脑" || assigned.Length == 0 ? Ui.T("远程电脑","Remote PC") : assigned;
        }

        void Rename(string kind, string id, string title, string source)
        {
            CloseFlyout();
            var entry = Input(false);
            entry.MaxLength = 60;
            entry.Text = DisplayName(kind, id);
            if (!Prompt("编辑" + title, source, "显示名称", entry, Ui.T("保存","Save"))) return;
            try
            {
                var updated = new Dictionary<string, string>(displayNames);
                var key = kind + "/" + (kind=="account"&&id=="manager"&&currentLogin.Length>0?currentLogin:id);
                var name = entry.Text.Trim();
                if (name.Length == 0) updated.Remove(key); else updated[key] = name;
                var path = DisplayNamesPath;
                var temp = path + ".new";
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temp, json.Serialize(updated));
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
                displayNames.Clear();
                foreach (var pair in updated) displayNames[pair.Key] = pair.Value;
                RenderBoard();
            }
            catch (Exception error) { Alert(ActionError(error)); }
        }

        FrameworkElement pinnedPreview,flyoutOrigin;
        void AttachFlyout(FrameworkElement anchor, Func<FrameworkElement> content, bool previewAnchor = false, FrameworkElement placement=null)
        {
            Action schedule = delegate {
                dismissDelay.Stop();
                if (pinnedPreview!=null || openTarget == anchor) return;
                flyoutOrigin=placement??anchor;
                hoverTarget = anchor;
                hoverContent = content;
                hoverDelay.Stop();
                hoverDelay.Start();
            };
            anchor.MouseEnter += delegate { if (screenshot == null || previewingHover) schedule(); };
            anchor.MouseLeave += delegate { if (screenshot == null && hoverTarget == anchor) { hoverDelay.Stop(); ScheduleDismiss(); } };
            anchor.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.F2) { OpenFlyout(anchor, content()); e.Handled = true; }
            };
            anchor.LostKeyboardFocus += delegate { if (!anchor.IsMouseOver && openTarget == anchor) ScheduleDismiss(); };
            if (previewAnchor && firstPreview == null) firstPreview = anchor;
        }

        void ScheduleDismiss() { dismissDelay.Stop(); if(pinnedPreview==null)dismissDelay.Start(); }

        void CloseFlyout()
        {
            hoverDelay.Stop();
            dismissDelay.Stop();
            flyoutLayer.Children.Clear();
            quotaOwner=null;openTarget = pinnedPreview = flyoutOrigin = null;
            hoverTarget = null;
            hoverContent = null;
        }

        void OpenFlyout(FrameworkElement anchor, FrameworkElement content,FrameworkElement placement=null)
        {
            if (!anchor.IsVisible || !body.IsAncestorOf(anchor)) return;
            bool replacing=openTarget==anchor;
            quotaOwner=content.Tag as string;
            placement=placement??anchor;
            var origin = placement.TransformToAncestor(body).Transform(new Point());
            var width = Math.Min(content.MinWidth>254?content.MinWidth:254, body.ActualWidth - 28);
            content.MinWidth=0;
            var shell = Palette.Box(content,Palette.Wash(Palette.Ice,Palette.Frost,68),Palette.EdgeLight,15,13);
            shell.SnapsToDevicePixels=true;
            var card = new Grid { Width = width, Background = Brushes.Transparent, Focusable = false };
            card.Children.Add(shell);
            card.Measure(new Size(width, Double.PositiveInfinity));
            var height = Math.Ceiling(card.DesiredSize.Height);
            var x = anchor.ActualWidth > width ? origin.X + anchor.ActualWidth - width - 8 : origin.X;
            var left = Math.Max(14, Math.Min(x, body.ActualWidth - width - 14));
            var top = origin.Y + placement.ActualHeight + 5;
            if(page=="swarm" && origin.X>width+20){
                left=origin.X-width-6;
                top=Math.Max(12,Math.Min(origin.Y,body.ActualHeight-height-12));
            }
            if (top + height + 12 > body.ActualHeight)
            {
                if (origin.X + anchor.ActualWidth + width + 22 <= body.ActualWidth || origin.X >= width + 22)
                {
                    left = origin.X >= width + 22 ? origin.X - width - 8 : origin.X + anchor.ActualWidth + 8;
                    top = Math.Max(10, Math.Min(origin.Y, body.ActualHeight - height - 12));
                }
                else top = Math.Max(12, origin.Y >= height + 16 ? origin.Y - height - 7 : body.ActualHeight - height - 12);
            }
            flyoutLayer.Children.Clear();
            left=Math.Round(left);top=Math.Round(top);
            var area=new Rect(left-14,top-14,width+28,height+28);
            var brush=new VisualBrush(body){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=area,Stretch=Stretch.Fill,AutoLayoutContent=false};
            var local=new DrawingVisual();
            using(var dc=local.RenderOpen())dc.DrawRectangle(brush,null,new Rect(0,0,area.Width,area.Height));
            var surface=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(area.Width),(int)Math.Ceiling(area.Height),96,96,PixelFormats.Pbgra32);
            surface.Render(local);surface.Freeze();brush.Visual=null;
            var backdrop=new Border{Margin=new Thickness(-14),Background=new ImageBrush(surface),Effect=new BlurEffect{Radius=20,RenderingBias=RenderingBias.Performance}};
            var clipped=new Grid{Background=Palette.Silk,Clip=new RectangleGeometry(new Rect(0,0,width,height),15,15),IsHitTestVisible=false};
            clipped.Children.Add(backdrop);
            card.Children.Insert(0,clipped);
            var shadow=new Border{CornerRadius=new CornerRadius(15),BorderThickness=new Thickness(5),BorderBrush=Palette.Muted,IsHitTestVisible=false};
            shadow.Effect=new DropShadowEffect{BlurRadius=18,ShadowDepth=4,Opacity=.24,Color=Color.FromRgb(60,44,24)};
            shadow.Opacity=.26;
            card.Children.Insert(0,shadow);
            card.MouseEnter += delegate {
                hoverDelay.Stop();
                dismissDelay.Stop();
                hoverTarget = anchor;
            };
            card.MouseLeave += delegate { if (!anchor.IsMouseOver && !card.IsKeyboardFocusWithin) ScheduleDismiss(); };
            flyoutLayer.Children.Clear();
            Canvas.SetLeft(card, left);
            Canvas.SetTop(card, top);
            flyoutLayer.Children.Add(card);
            openTarget = anchor;
            hoverTarget = anchor;
            if (screenshot == null && SystemParameters.ClientAreaAnimation && !replacing)
            {
                Reveal(card);
            }
        }

        void PreviewFlyout()
        {
            if (firstPreview == null) return;
            previewingHover = true;
            try { firstPreview.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = MouseEnterEvent }); }
            finally { previewingHover = false; }
        }
    }
}
