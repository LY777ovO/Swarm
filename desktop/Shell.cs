using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace SwarmDesktop {
 sealed partial class Board {
    const string Presentation = " xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' ";
    static readonly ControlTemplate MenuShell=(ControlTemplate)XamlReader.Parse("<ControlTemplate "+Presentation+@" TargetType='ContextMenu'>
        <Border Margin='7' Padding='5' MinWidth='144' CornerRadius='13' BorderThickness='1' BorderBrush='{DynamicResource Stroke}' Background='{DynamicResource Surface}'>
          <Border.Effect><DropShadowEffect BlurRadius='12' ShadowDepth='2' Color='#30283C' Opacity='.14'/></Border.Effect>
          <ScrollViewer VerticalScrollBarVisibility='Auto' MaxHeight='390'><ItemsPresenter/></ScrollViewer>
        </Border></ControlTemplate>");
    static readonly ControlTemplate MenuRow=(ControlTemplate)XamlReader.Parse("<ControlTemplate "+Presentation+@" TargetType='MenuItem'>
        <Border x:Name='Row' Background='Transparent' Padding='11,7,14,7' CornerRadius='8'>
          <ContentPresenter ContentSource='Header' VerticalAlignment='Center' RecognizesAccessKey='True'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Row' Property='Background' Value='{DynamicResource Over}'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter TargetName='Row' Property='Opacity' Value='.4'/></Trigger>
        </ControlTemplate.Triggers></ControlTemplate>");
    internal static void StyleTooltips(Application app){
        var style=(Style)XamlReader.Parse("<Style "+Presentation+@" TargetType='ToolTip'>
            <Setter Property='Foreground' Value='#FCFCFD'/><Setter Property='FontSize' Value='12'/>
            <Setter Property='HasDropShadow' Value='False'/>
            <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToolTip'>
                <Border CornerRadius='8' Background='#F22F3035' Padding='10,6' MaxWidth='310'>
                    <TextBlock Text='{TemplateBinding Content}' TextWrapping='Wrap' LineHeight='18'/>
                </Border>
            </ControlTemplate></Setter.Value></Setter></Style>");
        style.Setters.Add(new Setter(Control.FontFamilyProperty,Palette.Family));
        app.Resources[typeof(ToolTip)]=style;
    }
    bool collapsed;
    readonly Grid stage = new Grid();
    readonly Grid layer = new Grid();
    readonly StackPanel railMenu = Palette.Stack();
    readonly HashSet<string> hidden = new HashSet<string>();
    Action dismiss;
    readonly HashSet<string> removing=new HashSet<string>();
    Border notice;
    readonly DispatcherTimer noticeClock=new DispatcherTimer();
    void CloseNotice(){
        noticeClock.Stop();
        if(notice!=null)stage.Children.Remove(notice);
        notice=null;
    }
    void Notify(string message,bool error=false,bool persistent=false){
        CloseNotice();
        var text=Human(message??"").Trim();
        if(text.Length==0)text="操作未完成，请重试";
        var line=new DockPanel{LastChildFill=true};
        var icon=Glyph(error?"\uE7BA":persistent?"\uE895":"\uE73E",14);
        icon.Foreground=error?Palette.Amber:Palette.Mint;
        icon.Margin=new Thickness(7,0,10,0);
        line.Children.Add(icon);
        var close=Tool("关闭提示","\uE711",CloseNotice);
        ((TextBlock)close.Content).FontSize=11;
        DockPanel.SetDock(close,Dock.Right);
        line.Children.Add(close);
        var label=Palette.Text(text.Length>96?text.Substring(0,94)+"…":text,13,Palette.White);
        label.Margin=new Thickness(0,3,8,3);
        label.VerticalAlignment=VerticalAlignment.Center;
        line.Children.Add(label);
        var toast=Palette.Box(line,Palette.Panel,Palette.Border,14,6);
        toast.MaxWidth=410;
        toast.HorizontalAlignment=HorizontalAlignment.Center;
        toast.VerticalAlignment=VerticalAlignment.Bottom;
        toast.Margin=new Thickness(0,0,0,22);
        toast.Effect=new DropShadowEffect{Color=Color.FromRgb(39,36,52),BlurRadius=22,ShadowDepth=4,Opacity=.14};
        toast.ContextMenu=Menu(Option("复制提示",delegate{CopyText(text);}),
            text.Length>96?Option("查看完整提示",delegate{Sheet("操作详情",text,null,new Border(),"完成");}):null);
        AutomationProperties.SetName(toast,text);
        toast.MouseEnter+=delegate{noticeClock.Stop();};
        toast.MouseLeave+=delegate{if(notice==toast&&!persistent)noticeClock.Start();};
        notice=toast;
        stage.Children.Add(toast);
        if(screenshot==null) Reveal(toast);
        noticeClock.Interval=TimeSpan.FromSeconds(error?7:3);
        if(!persistent)noticeClock.Start();
    }
    string HiddenFile {get {return Path.Combine(runtime.Root,".swarm","hidden.json");}}
    void HideItem(string item, bool hide=true) {
        if (hide) hidden.Add(item); else hidden.Remove(item);
        Directory.CreateDirectory(Path.GetDirectoryName(HiddenFile));
        File.WriteAllText(HiddenFile,json.Serialize(hidden.ToArray()));
        CloseFlyout();
        RenderBoard();
    }
    static Brush Ink(string color) { return (Brush)new BrushConverter().ConvertFromString(color); }
    static void Reveal(FrameworkElement item) {
        if(!SystemParameters.ClientAreaAnimation) return;
        var shift=new TranslateTransform();
        item.RenderTransform=shift;
        var move = new DoubleAnimation(6,0,TimeSpan.FromMilliseconds(190)) { FillBehavior=FillBehavior.Stop, EasingFunction=new CubicEase { EasingMode=EasingMode.EaseOut }};
        shift.BeginAnimation(TranslateTransform.YProperty,move);
        item.BeginAnimation(OpacityProperty,new DoubleAnimation(.35,1,TimeSpan.FromMilliseconds(145)));
    }
    static Button Tool(string label,string glyph,Action click) {
        var b=Palette.Button("",delegate{click();},Brushes.Transparent,null,8);
        b.Content=Glyph(glyph,15);
        b.ToolTip=label;
        b.Width=b.Height=29;
        b.Padding=new Thickness(0);
        b.BorderThickness=new Thickness(0);
        AutomationProperties.SetName(b,label);
        WindowChrome.SetIsHitTestVisibleInChrome(b,true);
        return b;
    }
    static MenuItem Option(string label,Action action) {
        var m=new MenuItem{Header=label,FontFamily=Palette.Family,FontSize=13,Template=MenuRow,
            Foreground=label.StartsWith(Ui.T("删除","Delete"))?Palette.Danger:Palette.White};
        m.Click+=delegate{action();};
        return m;
    }
    ContextMenu Menu(params MenuItem[] items) {
        var menu=new ContextMenu { Background=Palette.Panel,BorderBrush=Palette.Border,Padding=new Thickness(4),HasDropShadow=false };
        menu.Template=MenuShell;
        foreach(var item in items)if(item!=null)menu.Items.Add(item);
        menu.Opened+=delegate{CloseFlyout();};
        return menu;
    }
    void Choose(FrameworkElement anchor,params MenuItem[] items) {
        var m=Menu(items);
#if SWARM_PREVIEW
        if(preview=="teamcheck")anchor.ContextMenu=m;
#endif
        m.PlacementTarget=anchor;
        m.Placement=PlacementMode.Bottom;
        m.IsOpen=true;
    }
    void ToggleRail() {
        collapsed=!collapsed;
        BuildRail();
        RenderTabs(); RenderBoard();
        if (!collapsed && page=="sessions") Reveal(recents);
    }
    void Back() {
        if(page=="swarm") Navigate("swarms");
        else if(page=="sessions") Navigate("accounts");

    }
    void SetupSurface(DockPanel root, DockPanel main) {
        noticeClock.Tick+=delegate{CloseNotice();};
        Closed+=delegate{CloseNotice();};
        if(File.Exists(HiddenFile))try{hidden.UnionWith(json.Deserialize<string[]>(File.ReadAllText(HiddenFile)));}catch(Exception){}
        stage.Background=Palette.Wash(Palette.Rail,Palette.RailEnd,78);
        SourceInitialized+=delegate{ApplyAcrylic();};
        layer.Children.Add(root);
        stage.Children.Add(layer);
        Content=new Border{Child=stage,BorderThickness=new Thickness(1),BorderBrush=Palette.Border};
        PreviewMouseDown+=delegate(object sender,MouseButtonEventArgs e){
            if (dismiss!=null) return;
            if(e.ChangedButton==MouseButton.XButton1 && (page=="swarm" || page=="sessions")){ Back(); e.Handled=true;return;}
            if(openTarget!=null && !flyoutLayer.IsMouseOver && !openTarget.IsMouseOver) CloseFlyout();
        };
        PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
            if(dismiss!=null){ if(e.Key==Key.Escape){dismiss();e.Handled=true;}return; }
            if(e.Key==Key.B && Keyboard.Modifiers==ModifierKeys.Control){ToggleRail();e.Handled=true;}
            if(e.SystemKey==Key.Left && Keyboard.Modifiers==ModifierKeys.Alt && (page=="sessions" || page=="swarm")){Back();e.Handled=true;}
        };
        Closed+=delegate{if(dismiss!=null)dismiss();};
    }
    bool Sheet(string title,string detail,string field,UIElement form,string confirm,Func<string> validate=null,Action<Button> prepare=null,Action previous=null) {
        if(dismiss!=null)return false;
        CloseNotice();
        CloseFlyout();
        bool result=false;
        var prior=Keyboard.FocusedElement;
        var frame=new DispatcherFrame();
        var overlay=new Grid{Background=Ink("#24291D13")};
        WindowChrome.SetIsHitTestVisibleInChrome(overlay,true);
        var wizard=title==Ui.T("设置协作任务","Set up your team") || title==Ui.T("新建协作任务","New task");
        var warning=Palette.Text("",14,Palette.Danger);
        warning.Visibility=Visibility.Collapsed;
        var cancel=Small(Ui.T("取消","Cancel"),delegate{if(dismiss!=null)dismiss();});
        var primary=Palette.Button(confirm,delegate{
            warning.Text=validate==null?"":validate();
            if(warning.Text.Length==0){result=true;dismiss();}
            else {warning.Visibility=Visibility.Visible;warning.BringIntoView();}
        },Palette.Accent,Palette.OnAccent,14);
        if(prepare!=null)prepare(primary);
        var controls=Horizontal(cancel,primary);
        Button previousButton=null;
        if(previous!=null){
            var back=Small(Ui.T("上一步","Back"),delegate{previous();dismiss();});
            back.Height=32;back.Padding=new Thickness(14,0,14,0);
            previousButton=back;
        }
        primary.Height=cancel.Height=34;
        primary.FontSize=cancel.FontSize=14;
        primary.VerticalContentAlignment=cancel.VerticalContentAlignment=VerticalAlignment.Center;
        primary.Padding=cancel.Padding=new Thickness(15,0,15,0);
        controls.HorizontalAlignment=HorizontalAlignment.Right;
        controls.Margin=new Thickness(0,16,0,0);
        primary.Margin=new Thickness(7,0,0,0);
        var footer=Palette.Pair(previousButton==null?(UIElement)new Border():previousButton,controls);
        if(previousButton!=null){previousButton.HorizontalAlignment=HorizontalAlignment.Left;previousButton.Margin=new Thickness(0,16,0,0);previousButton.BorderThickness=new Thickness(0);previousButton.Background=Brushes.Transparent;}
        if(wizard){
            primary.FontSize=cancel.FontSize=13;
            primary.Height=cancel.Height=32;
            primary.Padding=cancel.Padding=new Thickness(18,0,18,0);
            if(previousButton!=null){previousButton.FontSize=13;previousButton.Height=32;}
        }
        var info=Palette.Text(detail,14,Palette.Muted);
        info.Margin=new Thickness(0,5,0,14);
        var box=wizard?Palette.Stack(Steps(title,detail,title==Ui.T("设置协作任务","Set up your team")),form,warning)
            :Palette.Stack(AccentText(title,18),info,field==null?form:Field(field,form is TextBox ? (UIElement)RoundedInput((TextBox)form,field) :form),warning);
        var pane=new DockPanel();
        DockPanel.SetDock(footer,Dock.Bottom);
        pane.Children.Add(footer);pane.Children.Add(Scroll(box));
        var panel=Palette.Box(pane,Palette.Panel,Palette.Border,15,20);
        panel.Width=wizard?452:448;
        panel.MaxHeight=Math.Max(280,stage.ActualHeight-28);
        panel.Margin=new Thickness(12);
        panel.VerticalAlignment=VerticalAlignment.Center;
        panel.HorizontalAlignment=HorizontalAlignment.Center;
        AutomationProperties.SetName(panel,title);
        var shade=new Border{CornerRadius=panel.CornerRadius,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
            Background=Palette.Panel,IsHitTestVisible=false,Width=panel.Width,Height=0,
            Effect=new DropShadowEffect{BlurRadius=38,ShadowDepth=9,Color=Color.FromRgb(60,47,26),Opacity=.16}};
        panel.SizeChanged+=delegate{shade.Height=panel.ActualHeight;};
        overlay.Children.Add(shade);
        overlay.Children.Add(panel);
        dismiss=delegate{frame.Continue=false;};
        if(!wizard)overlay.PreviewMouseDown+=delegate(object sender,MouseButtonEventArgs e){ if(!panel.IsMouseOver){e.Handled=true;dismiss();} };
        if(wizard){
            panel.MaxHeight=Math.Max(280,stage.ActualHeight-28);
            var grip=new System.Windows.Controls.Primitives.Thumb{
                Width=18,Height=18,Cursor=Cursors.SizeNWSE,Opacity=.55,
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom
            };
            grip.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(
                @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Thumb'><Grid Background='Transparent'><Path Data='M5,15 L15,5 M10,15 L15,10' Stroke='{DynamicResource Stroke}' StrokeThickness='1.4' /></Grid></ControlTemplate>");
            grip.DragDelta+=delegate(object sender,System.Windows.Controls.Primitives.DragDeltaEventArgs change){
                panel.Width=Math.Max(420,Math.Min(stage.ActualWidth-28,panel.ActualWidth+change.HorizontalChange));
                panel.Height=Math.Max(270,Math.Min(panel.MaxHeight,panel.ActualHeight+change.VerticalChange));
            };
            var surface=new Grid();
            overlay.Children.Remove(panel);
            panel.HorizontalAlignment=HorizontalAlignment.Stretch;panel.VerticalAlignment=VerticalAlignment.Stretch;
            surface.HorizontalAlignment=HorizontalAlignment.Center;surface.VerticalAlignment=VerticalAlignment.Center;
            surface.Children.Add(panel);
            grip.Margin=new Thickness(0,0,15,15);surface.Children.Add(grip);
            overlay.Children.Add(surface);
        }
        layer.IsEnabled=false;
        layer.Effect=new BlurEffect{Radius=9};
        stage.Children.Add(overlay);
        Reveal(panel);
        KeyboardNavigation.SetTabNavigation(panel,KeyboardNavigationMode.Cycle);
        panel.Loaded+=delegate{if(form is TextBox)form.Focus();else if(!panel.IsKeyboardFocusWithin)cancel.Focus();};
        try{Dispatcher.PushFrame(frame);}finally{
            dismiss=null; stage.Children.Remove(overlay);layer.Effect=null;layer.IsEnabled=true;
            if(prior!=null)Keyboard.Focus(prior);
        }
        return result;
    }
    bool Confirm(string title,string detail,string button) { return Sheet(title,detail,null,new Border(),button); }
    async void RemoveItem(string kind,string id,string label) {
        CloseFlyout();
        if(id=="local" || id=="manager" || id=="local-b"){
            if(!Confirm("从 MergeBees 移除",label+" 将从账号页隐藏，可在设备与账号中恢复。保留原客户端登录和会话。",Ui.T("移除","Remove")))return;
            if(id!="manager")await Act(async delegate{await runtime.Admin("/api/roster",new{kind=kind,id=id,action="disable"});});
            HideItem(kind+"/"+id);
            return;
        }
        var key=kind+"/"+id;
        if(!removing.Add(key))return;
        try{
            var entries=kind=="devices"?Devices:Agents;
            if(!entries.ContainsKey(id)){
                await Refresh(true);
                Notify("连接已移除");
                return;
            }
            var workers=kind=="devices"?Agents.Values.Select(Data.Map).Where(a=>Data.Text(a,"device")==id).Select(a=>Data.Text(a,"id")).ToArray():new[]{id};
            var affected=(from scopeItem in Swarms
                          from task in Data.Map(Data.Get(scopeItem,"tasks")).Values.Select(Data.Map)
                          where workers.Contains(Data.Text(task,"target")) && new[]{"queued","running"}.Contains(Data.Text(task,"status"))
                          select new{scope=Data.Text(scopeItem,"id"),project=Data.Text(Data.Map(Data.Get(scopeItem,"project")),"title"),task}).ToArray();
            var active=affected.FirstOrDefault(a=>Data.Text(a.task,"status")=="running");
            if(active!=null){
                if(Confirm("正在执行任务",active.project+" · "+Data.Text(active.task,"title")+"\n等这项工作结束后即可移除连接。","查看任务"))OpenProject(active.scope);
                return;
            }
            var summary="断开配对，保留客户端的登录与对话。";
            if(affected.Length>0){
                summary+="\n\n以下任务将退回待分配，已保存的进度会保留。\n"+
                    String.Join("\n",affected.Select(a=>"• "+a.project+" / "+Data.Text(a.task,"title")+(hidden.Contains("task/"+a.scope)?"（已隐藏）":"")));
            }
            if(!Confirm("移除 "+label+"？",summary,affected.Length==0?"移除连接":"保留任务并移除"))return;
            var release=affected.Select(a=>String.Join("/",a.scope,Data.Text(a.task,"id"),Data.Text(a.task,"target"),Data.Text(a.task,"queuedAt"))).ToArray();
            var result=await runtime.Admin("/api/roster",new{kind=kind,id=id,action="remove",releaseQueued=release});
            foreach(string removed in Data.List(result,"removed").Select(Convert.ToString)){
                if(External(removed))Providers.Delete(Driver(removed),removed);
                if(removed.StartsWith("auto-",StringComparison.Ordinal))HideItem("auto/"+Driver(removed),true);
                identities.Remove(removed); histories.Remove(removed);models.Remove(removed);
            }
            await Refresh(true);
            Notify(affected.Length>0?"已移除连接。可在协作任务中重新分配。":Data.Flag(result,"alreadyRemoved")?"连接已移除，列表已更新":"已移除 "+label);
        }catch(Exception ex){refreshPending=true; Alert(ActionError(ex));}
        finally{removing.Remove(key);}
    }
    MenuItem Removal(string kind,string id,string label) {
        var key=kind+"/"+id;
        if(hidden.Contains(key))return Option(Ui.T("恢复显示","Show"),delegate{HideItem(key,false);});
        return Option(id=="manager"||id=="local-b"?"从 MergeBees 移除":"删除连接",delegate{RemoveItem(kind,id,label);});
    }
    void SkillPreview(string name,string path) {
        try{
            var text=new TextBox{Text=File.ReadAllText(path),IsReadOnly=true,Foreground=Palette.White,TextWrapping=TextWrapping.Wrap,Height=278,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontSize=13,Background=Brushes.Transparent,BorderThickness=new Thickness(0)};
            Prompt(name,Path.GetDirectoryName(path),null,text,"完成");
        }catch(Exception ex){Alert(ActionError(ex));}
    }
    void RemoveSkill(string name,string path) {
        if(!Confirm("移除 "+name,"从 MergeBees 技能库移除。保留源文件，不影响其他客户端使用。",Ui.T("移除","Remove")))return;
        HideItem("skills/"+name);
    }
    void ChangeSkillFile(string name,string path,bool restore) {
        var original=Path.Combine(Path.GetDirectoryName(path),"SKILL.md");
        var backup=original+".swarm-removed";
        if(!restore && !Confirm("删除本机技能？",name+" 将从所有使用该目录的客户端中移除。保留可恢复的本地备份。\n"+original,"删除"))return;
        try {
            if((File.GetAttributes(Path.GetDirectoryName(original))&FileAttributes.ReparsePoint)!=0 ||
               (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("链接目录只支持从 MergeBees 移除。");
            File.Move(restore?backup:original,restore?original:backup);
            HideItem("skills/"+name,!restore);
        }catch(Exception e){ Alert(ActionError(e)); }
    }
 }
}
