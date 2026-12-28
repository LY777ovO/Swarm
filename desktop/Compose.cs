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
using System.Windows.Threading;

namespace SwarmDesktop {
 sealed partial class Board {
    sealed class Preferences {
        public string Model="", Effort="", Approval="read";
        public bool Fast;
        public readonly List<string> Files=new List<string>();
        public bool Custom {get{return Model!=""||Effort!=""||Fast||Approval!="read"||Files.Count>0;}}
    }
    readonly Dictionary<string,Preferences> preferences=new Dictionary<string,Preferences>();
    readonly Dictionary<string,IDictionary<string,object>[]> models=new Dictionary<string,IDictionary<string,object>[]>();
    Preferences Settings(string key){
        if(!preferences.ContainsKey(key))preferences[key]=new Preferences();
        return preferences[key];
    }
    static void QuietHint(TextBox field,TextBlock hint) {
        Action update=delegate{hint.Visibility=!field.IsKeyboardFocusWithin && field.Text.Length==0 ?Visibility.Visible:Visibility.Collapsed;};
        field.GotKeyboardFocus+=delegate{update();};field.LostKeyboardFocus+=delegate{update();};
        field.TextChanged+=delegate{field.Dispatcher.BeginInvoke(update,DispatcherPriority.Input);};
        field.Loaded+=delegate{update();};
    }
    static string Effort(string name){
        switch(name){
            case "low":return Ui.T("低","Low");case "medium":return Ui.T("中","Medium");case "high":return Ui.T("高","High");case "xhigh":return "很高";
            case "max":return Ui.T("最高","Max");case "ultra":return Ui.T("超高","Extra high");case "":return Ui.T("推理","Reasoning");
            default:return name;
        }
    }
    async Task<IDictionary<string,object>[]> Catalog(string account){
        if(!models.ContainsKey(account)){
            var reply=await runtime.Models(AccountProfile(account));
            var result=Data.List(reply,"models").Select(Data.Map).ToArray();
            if(result.Length==0)throw new InvalidOperationException("当前账号未返回可用模型。");
            models[account]=result;
        }
        return models[account];
    }
    FrameworkElement ComposerTools(string key,Grid input) {
        var settings=Settings(key);
        var chat=Chat(key);
        var tray=new WrapPanel();
        var controls=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
        Action render=null;
        render=delegate{
            tray.Children.Clear();
            foreach(var file in settings.Files.ToArray()){
                var chip=Small(Path.GetFileName(file)+"  ×",delegate{settings.Files.Remove(file);render();UpdateComposer();});
                chip.ToolTip=file;
                tray.Children.Add(chip);
            }
        };
        var attach=Tool("添加图片、文本或代码文件","\uE710",delegate{
            var picker=new Microsoft.Win32.OpenFileDialog{Multiselect=true,Filter="图片、文本或代码|*.jpg;*.jpeg;*.webp;*.png;*.txt;*.md;*.json;*.csv;*.py;*.js;*.ts;*.cs;*.rs;*.mjs;*.css;*.html;*.cpp"};
            if(picker.ShowDialog(this)!=true)return;
            var files=settings.Files.Concat(picker.FileNames).Distinct().ToArray();
            if(files.Length>6){Alert("一次最多添加 6 个文件。");return;}
            settings.Files.Clear();settings.Files.AddRange(files);render();UpdateComposer();
        });
        controls.Children.Add(attach);
        var model=Small("模型",null);
        var effort=Small(Ui.T("推理","Reasoning"),null);
        var speed=Small("",null);
        var permission=Small("权限",null);
        foreach(var item in new[]{model,effort,speed,permission}){
            item.FontSize=12;item.BorderThickness=new Thickness(0);item.Padding=new Thickness(5,5,5,5);item.Margin=new Thickness(1,0,1,0);controls.Children.Add(item);
        }
        AutomationProperties.SetName(model,"选择模型");
        AutomationProperties.SetName(effort,"推理强度");
        AutomationProperties.SetName(speed,"响应速度");
        AutomationProperties.SetName(permission,"权限与批准");
        Action refresh=delegate{
            model.Content=(settings.Model!=""?settings.Model:Ui.T("默认模型","Default"))+"  ▾";
            effort.Content=Effort(settings.Effort)+"  ▾";
            speed.Content=LineIcon("M8.4,.6 L1.9,8 H6.2 L5.4,13.4 L12.1,5.7 H7.6 Z",settings.Fast?Ink("#AD6600"):Palette.Muted,settings.Fast?Ink("#FFD66A"):null);
            speed.Width=speed.Height=29;
            speed.Background=settings.Fast?Ink("#FFF0CC"):Brushes.Transparent;
            speed.ToolTip=settings.Fast?"响应速度 · 快速":"响应速度 · 标准";
            permission.Content=settings.Approval=="ask"?Ui.T("请求批准  ▾","Ask  ▾"):Ui.T("只读  ▾","Read only  ▾");
            permission.ToolTip=(!settings.Custom && chat.Thread.Length>0)?"默认通过原会话发送，沿用该会话权限。选择只读后单独限制本轮权限。":"请求批准允许在项目内编辑，超出沙箱时需确认。";
            if(!settings.Custom && chat.Thread.Length>0)permission.Content=Ui.T("沿用会话  ▾","Inherit  ▾");
        };
        model.Click+=async delegate{
            try{
                model.Content=Ui.T("读取中…","Loading…");
                var rows=await Catalog(chat.Account);
                if(conversation!=key)return;
                var choices=rows.Select(m=>Option(Data.Text(m,"model"),delegate{
                    settings.Model=Data.Text(m,"model");settings.Effort=Data.Text(m,"effort");
                    if(!Data.Flag(m,"fast"))settings.Fast=false;refresh();
                })).ToList();
                choices.Insert(0,Option(Ui.T("默认模型","Default"),delegate{settings.Model=settings.Effort="";settings.Fast=false;refresh();}));
                Choose(model,choices.ToArray());
            }catch(Exception ex){Alert(ActionError(ex));}finally{refresh();}
        };
        Func<Task<IDictionary<string,object>>> active=async delegate{
            var rows=await Catalog(chat.Account);
            return rows.FirstOrDefault(row=>settings.Model==""?Data.Flag(row,"default"):Data.Text(row,"model")==settings.Model)??rows[0];
        };
        effort.Click+=async delegate{
            try{
                var m=await active();if(conversation!=key)return;
                Choose(effort,Data.List(m,"efforts").Select(v=>Option(Effort(v.ToString()),delegate{
                    settings.Model=Data.Text(m,"model");settings.Effort=v.ToString();refresh();
                })).ToArray());
            }catch(Exception ex){Alert(ActionError(ex));}
        };
        speed.Click+=async delegate{
            try{
                var m=await active();if(conversation!=key)return;
                var fast=Option("快速 · 可能消耗更多额度",delegate{settings.Fast=true;settings.Model=Data.Text(m,"model");refresh();});
                fast.IsEnabled=Data.Flag(m,"fast");
                Choose(speed,Option(Ui.T("标准","Standard"),delegate{settings.Fast=false;settings.Model=Data.Text(m,"model");refresh();}),fast);
            }catch(Exception ex){Alert(ActionError(ex));}
        };
        permission.Click+=delegate{
            Choose(permission,Option(Ui.T("只读","Read only"),delegate{settings.Approval="explicit-read";refresh();}),
              Option("项目内编辑，越界时请求批准",delegate{settings.Approval="ask";refresh();}),
              chat.Thread.Length==0?null:Option("恢复原会话设置",delegate{settings.Approval="read";settings.Model=settings.Effort="";settings.Fast=false;refresh();}));
        };
        render();refresh();
        if(chat.Remote)controls.Visibility=Visibility.Collapsed;
        input.Margin=new Thickness(0,0,0,6);
        return Palette.Stack(tray,input,Palette.Pair(controls,send));
    }
    async Task DirectTurn(string key,string text){
        var chat=Chat(key);
        int startVersion=profileVersion;
        var pref=Settings(key);
        var request=new{text=text,files=pref.Files.ToArray(),cwd=String.IsNullOrWhiteSpace(chat.Cwd)?runtime.Root:chat.Cwd,model=pref.Model,fast=pref.Fast,effort=pref.Effort,approval=pref.Approval};
        var response=Palette.Text("",14);
        transcript.Children.Add(Palette.Box(Palette.Text(text,14),Palette.Inset,Brushes.Transparent,14,10));
        transcript.Children.Add(response);
        chatScroll.ScrollToEnd();
        var reply=await runtime.Turn(chat.Thread,AccountProfile(chat.Account),request,
            delegate(IDictionary<string,object> data){
                if(conversation!=key || dismiss!=null || !IsVisible)return false;
                var command=Data.Text(data,"command");
                if(command.Length==0)return false;
                return Confirm("允许本次操作？",chat.Title+"\n"+Data.Text(data,"action")+"\n"+command+"\n"+Data.Text(data,"reason"),"允许一次");
            },delegate(string thread){chat.Thread=thread;},delegate(string delta){
                if(conversation!=key)return;
                response.Text+=delta;
                if(chatScroll.ScrollableHeight-chatScroll.VerticalOffset<72)chatScroll.ScrollToEnd();
            },delegate(string action){if(conversation==key)chatStatus.Text=action+"…";});
        if(chat.Account=="manager"&&profileVersion!=startVersion)return;
        chat.Thread=Data.Text(reply,"thread");
        pref.Files.Clear();
        preferences[chat.Account+"/"+chat.Thread]=pref;
        if(page=="sessions" && selectedAccount==chat.Account)await LoadSessions(chat.Account);
    }
    async Task CaptureDialog(){
        await Dispatcher.InvokeAsync(delegate{},DispatcherPriority.ContextIdle);
        if(preview=="models"){Capture();Close();return;}
        var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(420)};
        t.Tick+=delegate{t.Stop();Capture();if(dismiss!=null)dismiss();};
        t.Start();
        if(preview=="add")await AddAgent();
        else if(preview=="picker")await PickConversation();
        else if(conversation!=null)await CreateSwarm(Chat(conversation));
        t.Stop();Close();
    }
 }
}
