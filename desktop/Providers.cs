using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Web.Script.Serialization;

namespace SwarmDesktop {
 static class Providers {
    internal static bool Api(string id){return id=="deepseek"||id=="openai"||id=="compatible";}
    internal static string Name(string id){
        switch(id){
            case "deepseek":return "DeepSeek";
            case "openai":return "OpenAI";
            case "compatible":return Ui.T("兼容 API","Custom API");
            case "trae":return "TRAE";
            case "claude":return "Claude Code";
            case "cursor":return "Cursor";
            case "agy":return "Antigravity";
            default:return "Codex";
        }
    }
    static string FileName(string id,string slot=null){
        if(!Api(id)&&!new[]{"claude","cursor","trae","agy"}.Contains(id))throw new ArgumentException();
        if(slot!=null&&!System.Text.RegularExpressions.Regex.IsMatch(slot,"^[a-z0-9-]{1,40}$"))throw new ArgumentException();
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Swarm","endpoint-"+id+(slot==null?"":"-"+slot)+".dat");
    }
    internal static void Delete(string id,string slot){if(id!="codex")File.Delete(FileName(id,slot));}
    internal static void Save(string id,Dictionary<string,string> values,string slot){
        string target=FileName(id,slot);
        Directory.CreateDirectory(Path.GetDirectoryName(target));
        var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(values));
        File.WriteAllBytes(target,ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser));
    }
    internal static string Key(string id){return id=="compatible"?"SWARM_API_KEY":id.ToUpperInvariant()+"_API_KEY";}
    internal static string Model(string id){return "SWARM_"+id.ToUpperInvariant()+"_MODEL";}
    internal static bool IsLocalModel(Uri url){
        return (url.Scheme=="http"||url.Scheme=="https")&&
            (url.Host=="127.0.0.1"||url.Host=="localhost"||url.Host=="[::1]");
    }
    internal static Dictionary<string,string> Read(string id,string slot=null,bool creating=false){
        string target=FileName(id,slot);
        if(!creating&&slot!=null&&Api(id)&&!File.Exists(target)&&File.Exists(FileName(id))){
            File.Move(FileName(id),target);
        }
        if(File.Exists(target)){
            var bytes=ProtectedData.Unprotect(File.ReadAllBytes(target),null,DataProtectionScope.CurrentUser);
            return new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(Encoding.UTF8.GetString(bytes));
        }
        if(!Api(id))return new Dictionary<string,string>();
        return new Dictionary<string,string>{
            {Key(id),Environment.GetEnvironmentVariable(Key(id))??""},
            {Model(id),Environment.GetEnvironmentVariable(Model(id))??(id=="deepseek"?"deepseek-flash":id=="openai"?"gpt-4.1-mini":"")},
            {"SWARM_API_BASE",Environment.GetEnvironmentVariable("SWARM_API_BASE")??""}};
    }
    internal static IDictionary<string,object> Status(string id,string slot){
        var result=Data.Map(null);
        try{
            var settings=Read(id,slot);
            result["identity"]=settings[Model(id)];
            Uri endpoint;
            var local=id=="compatible"&&Uri.TryCreate(settings["SWARM_API_BASE"],UriKind.Absolute,out endpoint)&&IsLocalModel(endpoint);
            result["localModel"]=local;
            result["authenticated"]=settings[Model(id)].Length>0 && (settings[Key(id)].Length>0||local);
        }catch(Exception){result["authenticated"]=false;}
        return result;
    }
    static readonly Dictionary<string,ImageSource> icons=new Dictionary<string,ImageSource>();
    internal static Border Icon(string driver,double size){
        var file=driver=="agy"?"antigravity":driver;
        if(file=="compatible"){var badge=Palette.Box(new TextBlock{Text="{}",FontFamily=new FontFamily("Consolas"),FontSize=12,Foreground=Palette.Teal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center},Palette.TealWash,Brushes.Transparent,8,0);badge.Width=badge.Height=26;badge.VerticalAlignment=VerticalAlignment.Center;return badge;}
        if(!new[]{"codex","openai","trae","deepseek","cursor","claude","antigravity"}.Contains(file))file="codex";
        if(!icons.ContainsKey(file)){
            var resource="Swarm."+file+".png";
            using(var stream=typeof(Providers).Assembly.GetManifestResourceStream(resource)){
                var bmp=new BitmapImage();bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth=64;bmp.StreamSource=stream;bmp.EndInit();bmp.Freeze();icons[file]=bmp;
            }
        }
        var image=new Image{Source=icons[file],Width=size,Height=size};
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        return new Border{Width=26,Height=26,CornerRadius=new CornerRadius(9),Child=image,Background=Brushes.WhiteSmoke,VerticalAlignment=VerticalAlignment.Center};
    }
 }
 sealed partial class Board {
    async Task ConfigureApi(string driver,string slotId=null){
        if(!await EnsureLocalSetup())return;
        var existing=slotId==null?null:Data.Map(Data.Get(Agents,slotId));
        var id=existing==null?"agent-"+Guid.NewGuid().ToString("N").Substring(0,7):Data.Text(existing,"id");
        if(existing!=null&&Data.Online(Worker(existing))){Notify("执行端在线，请先停止该执行端再修改配置");return;}
        var saved=Providers.Read(driver,id,existing==null);
        if(existing==null && Agents.Keys.Any(k=>Driver(k)==driver))saved[Providers.Key(driver)]="";
        var alias=Input(false);
        alias.Text=existing==null?Providers.Name(driver)+" "+(1+Agents.Values.Select(Data.Map).Count(a=>Data.Text(a,"driver")==driver)):Data.Text(existing,"label");
        var endpoint=Input(false);endpoint.Text=saved["SWARM_API_BASE"];
        var model=Input(false);model.Text=saved[Providers.Model(driver)];
        var secret=new PasswordBox{Padding=new Thickness(9,7,9,7),Foreground=Palette.Body,Background=Palette.Panel,BorderBrush=Palette.Border};
        var panel=Palette.Stack();
        if(existing==null)panel.Children.Add(Field(Ui.T("账号名称","Account name"),alias));
        if(driver=="compatible")panel.Children.Add(Field(Ui.T("服务地址 · 填到 /v1，不含 /chat/completions","Base URL · through /v1"),endpoint));
        panel.Children.Add(Field(Ui.T("模型 ID","Model ID"),model));
        panel.Children.Add(Field(saved[Providers.Key(driver)].Length>0?Ui.T("API Key · 留空沿用上次配置","API key · Leave blank to keep existing key"):"API Key",secret));
        panel.Children.Add(Palette.Text(Ui.T("仅在本机加密保存。选中此工蜂后，任务说明和分配范围内的文本将发送给模型服务。","Keys are encrypted locally. Selected services receive task instructions and scoped files."),12,Palette.Muted));
        if(!Sheet(Providers.Name(driver),Ui.T("连接模型服务","Connect a model"),null,panel,Ui.T("保存配置","Save"),delegate{
            if(String.IsNullOrWhiteSpace(alias.Text)||alias.Text.Length>50)return Ui.T("请输入账号名称","Enter an account name");
            if(model.Text.Trim().Length==0||model.Text.Length>120)return Ui.T("请输入模型 ID","Enter model ID");
            bool local=false;
            if(driver=="compatible"){
                Uri url;
                if(!Uri.TryCreate(endpoint.Text.Trim(),UriKind.Absolute,out url)||url.UserInfo!=""||url.Query!=""||url.Fragment!="")return "请输入有效的服务地址";
                local=Providers.IsLocalModel(url);
                if(!local&&url.Scheme!="https")return "远程服务需要 HTTPS";
                if(endpoint.Text.Trim()!=saved["SWARM_API_BASE"]&&secret.Password.Length==0&&saved[Providers.Key(driver)].Length>0)return "更换地址时请重新填写密钥";
            }
            return !local&&secret.Password.Trim().Length==0&&saved[Providers.Key(driver)].Length==0?Ui.T("请输入 API Key","Enter API key"):"";
        }))return;
        saved[Providers.Model(driver)]=model.Text.Trim();
        if(driver=="compatible")saved["SWARM_API_BASE"]=endpoint.Text.Trim();
        if(secret.Password.Length>0)saved[Providers.Key(driver)]=secret.Password.Trim();
        secret.Clear();
        Providers.Save(driver,saved,id);
        if(existing==null)await runtime.Admin("/api/roster",new{action="add",kind="agents",id,label=alias.Text.Trim(),device="local",profile="api-"+id.Substring(6),driver});
        identities[id]=Providers.Status(driver,id);nextIdentities=DateTimeOffset.MinValue;
        await Refresh(true);
        Notify(Ui.T("已配置 · 实际请求在派发时发出","Saved. Requests start on dispatch."));
    }
 }
}
