using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace SwarmDesktop {
 sealed partial class Board {
    FrameworkElement WorkerLeaf(string slot,string status,string title,bool stale){
        var cell=Palette.Stack();
        var body=new Grid{Width=39,Height=39,HorizontalAlignment=HorizontalAlignment.Center};
        var icon=stale?Palette.Box(Hive(18,0,1,false),Palette.Inset,Palette.Border,15,0):(Border)ProviderBadge(slot);
        icon.Width=icon.Height=30;icon.CornerRadius=new CornerRadius(15);
        body.Children.Add(icon);
        var color=StateColor(status);
        if(status=="running"){
            var halo=Ring(0,1,true,38,false);
            foreach(var path in halo.Children.OfType<Path>())path.Stroke=Palette.Honey;
            body.Children.Add(halo);
        }else{
            var mark=new Border{Width=14,Height=14,CornerRadius=new CornerRadius(8),BorderBrush=Palette.Panel,BorderThickness=new Thickness(1.5),
                Background=stale?Palette.Faint:status=="queued"?Palette.HoverStroke:color,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom};
            if(status=="done"||status=="failed")mark.Child=new Viewbox{Child=LineIcon(status=="done"?"M2,7 L5,10 L12,3":"M7,2 V8 M7,10 V12",Palette.Panel),Margin=new Thickness(1)};
            body.Children.Add(mark);
        }
        cell.Children.Add(body);
        var caption=title.StartsWith("实现")&&title.Length>6?title.Substring(2):title;
        var label=OneLine(caption,12,Palette.Body);label.FontSize=12;label.LineHeight=18;label.TextAlignment=TextAlignment.Center;
        label.Margin=new Thickness(4,3,4,0);cell.Children.Add(label);
        return cell;
    }
    FrameworkElement DispatchMap(IDictionary<string,object> group,IDictionary<string,object>[] jobs,FrameworkElement[] lanes){
        int active=jobs.Count(t=>Data.Text(t,"status")=="running"),done=jobs.Count(t=>Data.Text(t,"status")=="done");
        int blocked=jobs.Count(t=>Data.Text(t,"status")=="failed");
        bool paused=NeedsRecovery(group);
        var phase=paused?Ui.T("协作已暂停","Paused"):blocked>0?blocked+Ui.T(" 项异常"," failed"):active>0?active+Ui.T(" 路执行中"," running"):Stage(group);
        var title=Palette.Pair(OneLine(phase,13,blocked>0?Palette.Danger:active>0?Palette.Amber:Palette.Muted),OneLine(done+" / "+jobs.Length+Ui.T(" 交付"," done"),12,Palette.Muted));
        var map=new Grid{Margin=new Thickness(0,12,0,3)};
        var paths=new Canvas{IsHitTestVisible=false};
        map.Children.Add(paths);
        var manager=Data.Text(Data.Map(Data.Get(group,"project")),"manager","manager");
        var lead=new DockPanel{LastChildFill=false};
        var logo=ProviderBadge(manager);logo.Margin=new Thickness(0,0,6,0);
        lead.Children.Add(logo);lead.Children.Add(OneLine(ClientName(manager),13));
        var root=Palette.Box(lead,Palette.Panel,Palette.Border,19,4);
        root.Padding=new Thickness(6,4,12,4);root.HorizontalAlignment=HorizontalAlignment.Center;root.VerticalAlignment=VerticalAlignment.Top;
        root.ToolTip=Ui.T("主会话 · ","Lead · ")+AccountName(manager);
        var cols=jobs.Length<2?1:2;
        var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=cols,Margin=new Thickness(0,60,0,0)};
        foreach(var lane in lanes)grid.Children.Add(lane);
        map.Children.Add(grid);map.Children.Add(root);
        map.SizeChanged+=delegate{
            paths.Children.Clear();
            double center=map.ActualWidth*.5;
            for(int i=0;i<lanes.Length;i++){
                double x=cols==1?center:(i%2==0?.25:.75)*map.ActualWidth;
                double y=60+(i/cols)*79+22;
                var geometry=new PathGeometry();
                var f=new PathFigure{StartPoint=new Point(center,33)};
                var bend=y-23;
                f.Segments.Add(new LineSegment(new Point(center,bend),true));
                f.Segments.Add(new BezierSegment(new Point(center,bend+15),new Point(x,bend+1),new Point(x,y),true));
                geometry.Figures.Add(f);geometry.Freeze();
                var status=Data.Text(jobs[i],"status");
                var ink=status=="running"?Palette.Honey:status=="done"?Palette.Mint:status=="failed"?Palette.Danger:Palette.HoverStroke;
                var path=new Path{Data=geometry,Stroke=ink,StrokeThickness=1.2,Opacity=.55};
                if(status=="planned"||status=="queued")path.StrokeDashArray=new DoubleCollection{2,3};
                paths.Children.Add(path);
                if(status!="running"||!SystemParameters.ClientAreaAnimation)continue;
                var dot=new Ellipse{Width=5,Height=5,Fill=ink,Margin=new Thickness(-2.5,-2.5,0,0)};
                var point=new TranslateTransform(center,33);dot.RenderTransform=point;paths.Children.Add(dot);
                foreach(var horizontal in new[]{true,false})point.BeginAnimation(horizontal?TranslateTransform.XProperty:TranslateTransform.YProperty,
                    new DoubleAnimationUsingPath{PathGeometry=geometry,Source=horizontal?PathAnimationSource.X:PathAnimationSource.Y,Duration=TimeSpan.FromSeconds(1.25+.25*(i/cols)),BeginTime=TimeSpan.FromMilliseconds(170*i),RepeatBehavior=RepeatBehavior.Forever});
            }
        };
        var stack=Palette.Stack(title,map);
        if(paused)stack.Children.Add(RecoveryAction(group));
        return Palette.Box(stack,CardGlass(),Palette.Border,16,10);
    }
 }
}
