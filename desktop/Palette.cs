using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Frame = System.Windows.Controls.Border;

namespace SwarmDesktop
{
    static class Ui {
        internal static bool English;
        internal static string T(string zh,string en){return English?en:zh;}
    }
    static class Palette
    {
        static readonly System.Collections.Generic.List<Action<bool>> colors = new System.Collections.Generic.List<Action<bool>>();
        internal static bool Dark {get; private set;}
        static Brush PairColor(string light,string dark)
        {
            var a=(Color)ColorConverter.ConvertFromString(light);
            var b=(Color)ColorConverter.ConvertFromString(dark);
            var brush=new SolidColorBrush(a);
            // A bound brush stays live when a WPF template seals its resources.
            var tone=new SolidColorBrush(a);
            BindingOperations.SetBinding(brush,SolidColorBrush.ColorProperty,new Binding("Color"){Source=tone,Mode=BindingMode.OneWay});
            colors.Add(on=>{
                var next=on?b:a;
                var current=tone.Color;
                tone.BeginAnimation(SolidColorBrush.ColorProperty,null);
                tone.Color=next;
                if(Application.Current.MainWindow!=null && Application.Current.MainWindow.IsLoaded && SystemParameters.ClientAreaAnimation)
                    tone.BeginAnimation(SolidColorBrush.ColorProperty,new System.Windows.Media.Animation.ColorAnimation(current,next,TimeSpan.FromMilliseconds(155)){FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop});
            });
            return brush;
        }
        internal static void Apply(bool dark){
            Dark=dark;
            foreach(var change in colors) change(dark);
            var r=Application.Current.Resources;
            r["Surface"]=Panel;r["Stroke"]=Border;r["Over"]=Hover;r["StrongOver"]=StrongHover;
            r["FocusStroke"]=Mint;
        }
        internal static readonly Brush Background=PairColor("#FDFAF5","#191816");
        internal static readonly Brush Rail=PairColor("#F6EBDD","#25221F");
        internal static readonly Brush RailEnd=PairColor("#F2EEE6","#1F1E1C");
        internal static readonly Brush Panel=PairColor("#FFFFFE","#272522");
        internal static readonly Brush Inset=PairColor("#F6F2EB","#332F2A");
        internal static readonly Brush Border=PairColor("#E9E2D8","#3F3B35");
        internal static readonly Brush White=PairColor("#352F29","#F0EAE2");
        internal static readonly Brush Body=PairColor("#534D45","#DCD5CB");
        internal static readonly Brush Muted=PairColor("#6C635A","#C4B9AD");
        internal static readonly Brush Faint=PairColor("#82766A","#AD9F90");
        internal static readonly Brush Accent=PairColor("#352F29","#F3EADB");
        internal static readonly Brush OnAccent=PairColor("#FFFCF5","#25211D");
        internal static readonly Brush AccentBack=PairColor("#FFFDF9","#403931");
        internal static readonly Brush Mint=PairColor("#388566","#77CFA6");
        internal static readonly Brush MintBack=PairColor("#E5F2E9","#253F35");
        internal static readonly Brush Blue=PairColor("#496F89","#9EC4DC");
        internal static readonly Brush BlueBack=PairColor("#E9F1F6","#273844");
        internal static readonly Brush Amber=PairColor("#9A621C","#F0B967");
        internal static readonly Brush AmberBack=PairColor("#FBEAC9","#503D26");
        internal static readonly Brush Honey=PairColor("#EDA43C","#FFC36D");
        internal static readonly Brush Danger=PairColor("#A1433F","#F28D89");
        internal static readonly Brush DangerBack=PairColor("#FCEAE8","#442525");
        internal static readonly Brush GlassRail=PairColor("#B6F5E8D6","#BD211F1C");
        internal static readonly Brush GlassRailEnd=PairColor("#8FECE5D7","#AF282620");
        internal static readonly Brush Ice=PairColor("#BAFFFFFE","#CA363130");
        internal static readonly Brush Silk=PairColor("#8EFFF9EE","#AB201F1C");
        internal static readonly Brush Mist=PairColor("#E6FFFEFB","#DD191816");
        internal static readonly Brush EdgeLight=PairColor("#DAFFFFFF","#DC393634");
        internal static readonly Brush Frost=PairColor("#ADFFFAEF","#D82C2925");
        internal static readonly Brush HoverStroke=PairColor("#DDCAAC","#71614B");
        internal static readonly Brush Hover=PairColor("#F1EADE","#39352F");
        internal static readonly Brush StrongHover=PairColor("#524739","#E1D6C7");
        internal static readonly Brush Teal=PairColor("#297868","#76D4B3");
        internal static readonly Brush TealWash=PairColor("#DFF1EA","#25443A");
        internal static readonly Brush Lilac=PairColor("#7757A3","#CFACFA");
        internal static readonly Brush LilacWash=PairColor("#EEE9FB","#41344C");
        internal static readonly Brush Coral=PairColor("#AF5933","#FFAA80");
        internal static readonly Brush CoralWash=PairColor("#F9E6DC","#51372F");
        internal static readonly Brush TileShade=PairColor("#FCF9F4","#2C2924");
        internal static LinearGradientBrush Wash(Brush start,Brush end,double angle){
            var wash=new LinearGradientBrush(Colors.Transparent,Colors.Transparent,angle);
            BindingOperations.SetBinding(wash.GradientStops[0],GradientStop.ColorProperty,new Binding("Color"){Source=start});
            BindingOperations.SetBinding(wash.GradientStops[1],GradientStop.ColorProperty,new Binding("Color"){Source=end});
            return wash;
        }
        internal static readonly FontFamily Family = new FontFamily(new Uri(AppDomain.CurrentDomain.BaseDirectory), "./.swarm/fonts/#Swarm Sans SC, Microsoft YaHei UI, Segoe UI");

        internal static TextBlock Text(string value, double size = 14, Brush color = null, bool strong = false)
        {
            return new TextBlock
            {
                Text = value, FontFamily = Family, FontSize = Math.Max(13,size), LineHeight = Math.Ceiling(Math.Max(13,size) * 1.5),
                Foreground = color ?? White, FontWeight = strong?FontWeights.SemiBold:FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap
            };
        }

        internal static Border Box(UIElement content, Brush fill = null, Brush stroke = null, double radius = 13, double padding = 16)
        {
            return new Border
            {
                Child = content, Background = fill ?? Panel, BorderBrush = stroke ?? Border,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(radius), Padding = new Thickness(padding)
            };
        }

        internal static Border Tag(string text, Brush foreground = null, Brush background = null)
        {
            var tag = Box(Text(text, 11, foreground ?? Mint, true), background ?? MintBack, Brushes.Transparent, 7, 0);
            tag.Padding = new Thickness(9, 3, 9, 3);
            tag.VerticalAlignment = VerticalAlignment.Center;
            tag.HorizontalAlignment = HorizontalAlignment.Left;
            return tag;
        }

        internal static StackPanel Stack(params UIElement[] items)
        {
            var panel = new StackPanel();
            foreach (var item in items) panel.Children.Add(item);
            return panel;
        }

        internal static Grid Pair(UIElement left, UIElement right)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(left);
            grid.Children.Add(right);
            Grid.SetColumn(right, 1);
            return grid;
        }

        internal static Button Button(string text, RoutedEventHandler action, Brush fill = null, Brush color = null, double radius = 12)
        {
            var button = new Button
            {
                Content = text, Foreground = color ?? White, Background = fill ?? Panel, BorderBrush = Border,
                BorderThickness = new Thickness(1), Padding = new Thickness(12, 7, 12, 7),
                FontFamily = Family, FontSize = 14, FontWeight = FontWeights.Normal,
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center
            };
            var shell = new FrameworkElementFactory(typeof(Frame));
            shell.Name = "Face";
            shell.SetValue(Frame.CornerRadiusProperty, new CornerRadius(radius));
            foreach (var property in new[] { Frame.BackgroundProperty, Frame.BorderBrushProperty, Frame.BorderThicknessProperty, Frame.PaddingProperty })
                shell.SetBinding(property, new Binding(property.Name) { RelativeSource = RelativeSource.TemplatedParent });
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetBinding(ContentPresenter.VerticalAlignmentProperty, new Binding("VerticalContentAlignment") { RelativeSource = RelativeSource.TemplatedParent });
            presenter.SetBinding(ContentPresenter.HorizontalAlignmentProperty, new Binding("HorizontalContentAlignment") { RelativeSource = RelativeSource.TemplatedParent });
            shell.AppendChild(presenter);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = shell };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Frame.BackgroundProperty, new DynamicResourceExtension(fill==Accent?"StrongOver":"Over"), "Face"));
            template.Triggers.Add(hover);
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("FocusStroke")));
            template.Triggers.Add(focus);
            button.Template = template;
            if (SystemParameters.ClientAreaAnimation) {
                var push=new TranslateTransform();
                button.RenderTransform=push;
                button.PreviewMouseLeftButtonDown+=delegate{
                    push.BeginAnimation(TranslateTransform.YProperty,new System.Windows.Media.Animation.DoubleAnimation(1.4,TimeSpan.FromMilliseconds(65)));
                };
                Action settle=delegate{
                    if(push.Y==0 && !push.HasAnimatedProperties)return;
                    push.BeginAnimation(TranslateTransform.YProperty,new System.Windows.Media.Animation.DoubleAnimation(0,TimeSpan.FromMilliseconds(160)){
                        EasingFunction=new System.Windows.Media.Animation.CubicEase{EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut},
                        FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop});
                };
                button.PreviewMouseLeftButtonUp+=delegate{settle();};
                button.LostMouseCapture+=delegate{settle();};
            }
            if (action != null) button.Click += action;
            return button;
        }
    }
}
