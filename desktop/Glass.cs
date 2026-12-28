using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Shell;
using System.Runtime.InteropServices;
namespace SwarmDesktop {
 sealed partial class Board {
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    static Brush WorkspaceGlass(){
        return Palette.Wash(Palette.Silk,Palette.Mist,64);
    }
    static Brush CardGlass(){
        return Palette.Wash(Palette.EdgeLight,Palette.Frost,68);
    }
    void ApplyAcrylic(){
        if(screenshot!=null||SystemParameters.HighContrast)return;
        try{
            var hwnd=new WindowInteropHelper(this).Handle;
            var src=HwndSource.FromHwnd(hwnd);
            int type=3;
            if(src==null||src.CompositionTarget==null||DwmSetWindowAttribute(hwnd,38,ref type,4)!=0)return;
            var chrome=WindowChrome.GetWindowChrome(this);
            chrome.GlassFrameThickness=new Thickness(-1);
            src.CompositionTarget.BackgroundColor=Colors.Transparent;
            Background=Brushes.Transparent;
            stage.Background=Palette.Wash(Palette.GlassRail,Palette.GlassRailEnd,70);
        }catch(ExternalException){}catch(EntryPointNotFoundException){}catch(DllNotFoundException){}
    }
 }
}
