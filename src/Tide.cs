using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace Shengyu;

internal sealed class Tide : FrameworkElement
{
    static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    static SolidColorBrush Ink(string hex) => new(C(hex));
    static Point Pt(double x,double y) => new(x,y);
    static double Bell(double x, double at, double scale) => Math.Exp(-Math.Pow((x-at)/scale,2));
    protected override void OnRender(DrawingContext d)
    {
        base.OnRender(d);
        double w=ActualWidth, h=ActualHeight;
        if (w==0 || h==0) return;
        d.PushClip(new RectangleGeometry(new Rect(0,0,w,h)));
        d.PushTransform(new ScaleTransform(w/736,h/185));
        var sky = new LinearGradientBrush(C("#0B283F"),C("#0A4460"),12);
        sky.GradientStops.Insert(1,new(C("#0A354F"),.55));
        d.DrawRectangle(sky,null,new Rect(0,0,736,185));
        var glow = new RadialGradientBrush(C("#BC288D9D"),C("#00288D9D"));
        d.DrawEllipse(glow,null,Pt(561,108),231,155);
        var rng=new Random(84);
        for (int i=0;i<94;i++)
        {
            var p=Pt(280+rng.NextDouble()*483,rng.NextDouble()*128);
            double r=.28+rng.NextDouble()*.7;
            d.DrawEllipse(Ink(i%4==0?"#ADC9F8F8":"#51AEF0F7"),null,p,r,r);
        }
        // A tiny moon floats between the two sound ridges.
        for(int i=0;i<3;i++) d.DrawEllipse(null,new Pen(Ink("#2592F8EF"),.85),Pt(557,77),43+i*19,43+i*19);
        d.DrawEllipse(new LinearGradientBrush(C("#FFF8D0"),C("#FFB483"),90),null,Pt(557,77),31,31);
        for(int i=0;i<9;i++)
        {
            double dy=i*3+2;
            double dx=Math.Sqrt(31*31-dy*dy);
            d.DrawLine(new Pen(Ink("#740A5668"),.5+i*.19),Pt(557-dx,77+dy),Pt(557+dx,77+dy));
        }
        for(int j=0;j<3;j++)
        {
            double X=595+j*12, Y=50+Math.Sin(j*4)*6;
            d.DrawGeometry(null,new Pen(Ink("#C1F9F8EF"),1.15),Geometry.Parse(FormattableString.Invariant($"M{X},{Y} q4,0 5,3 q1,-4 5,-5")));
        }
        // Each contour is sampled from the same continuous wave with a different phase.
        for (int layer=0;layer<3;layer++)
        {
            int count=layer==2?26:18;
            for (int line=0;line<count;line++)
            {
                var path = new StreamGeometry();
                double t=(double)line/count;
                using(var g=path.Open())
                {
                    g.BeginFigure(Pt(240,187),true,false);
                    for(int x=240;x<=740;x+=2)
                    {
                        double f= x+34*t;
                        double y=layer switch
                        {
                            0 => 148-59*Bell(f,457,49)-83*Bell(f,728,77)-43*Bell(f,628,28)+5*Math.Sin(f*.049+t*2)+t*53,
                            1 => 155-(77-17*t)*Bell(x-44*t,481,40)-36*Bell(f,406,41)-81*Bell(f,683,43)+t*45+4*Math.Sin(.068*f+t*2),
                            _ => 164-38*Bell(f,390,56)-21*Bell(f,522,75)-60*Bell(x-20*t,640,46)-41*Bell(f,753,49)+t*59+8*Math.Sin(f*.043-2*t)
                        };
                        y+=.87*Math.Sin(x*.26+t*3.1)*Math.Sin(x*.02);
                        g.LineTo(Pt(x,y),true,true);
                    }
                    g.LineTo(Pt(740,210),false,false);
                    g.LineTo(Pt(240,210),false,false);
                }
                path.Freeze();
                var fill=layer switch {0=>"#105269",1=>"#0A435F",_=>"#0B304C"};
                var shade= layer switch {0 => "#93DDF0",1=>"#70F5CF",_=>"#50E8DE"};
                var c=C(shade);
                c.A=(byte)((layer==0 ? 106 : 219)*(1-t*.83));
                var pen = new Pen(new SolidColorBrush(c),line==0?1.55:.79);
                d.DrawGeometry(line==0?Ink(fill):null,pen,path);
            }
        }
        var shadow = new LinearGradientBrush(C("#0B2A43"),C("#000B2A43"),0);
        shadow.GradientStops.Insert(1,new(C("#FF0B2A43"),.56));
        shadow.GradientStops.Insert(2,new(C("#EE0B2A43"),.66));
        d.DrawRectangle(shadow,null,new Rect(0,0,465,185));
        d.Pop(); d.Pop();
    }
}

internal sealed class Pulse : Window
{
    readonly Border[] bars = new Border[9];
    readonly TextBlock label;
    readonly Border body;
    readonly DispatcherTimer timer = new() {Interval = TimeSpan.FromMilliseconds(32)};
    readonly Stopwatch clock = new();
    Func<float>? level;
    nint handle;
    double smoothed;
    bool finishing;
    long until;
    public Pulse()
    {
        WindowStyle=WindowStyle.None;
        ShowInTaskbar=false; ShowActivated=false;
        AllowsTransparency=true;
        Topmost=true;
        IsHitTestVisible=false; Focusable=false;
        ResizeMode=ResizeMode.NoResize;
        Background=Brushes.Transparent;
        Width=98;Height=42;
        Left=-200;Top=-200;
        var row = new StackPanel {Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        for(int i=0;i<bars.Length;i++)
        {
            var color = Color.FromRgb((byte)(90+12*i), (byte)(218+4*i), (byte)(233-i*4));
            bars[i]=new Border {Width=3,Height=4,CornerRadius=new(2),Background=new SolidColorBrush(color),Margin=new Thickness(1.4,0,1.4,0)};
            row.Children.Add(bars[i]);
        }
        label = new TextBlock { FontFamily=new("Microsoft YaHei UI"),Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,FontSize=12,Margin=new Thickness(7,0,0,0)};
        row.Children.Add(label);
        body=new Border {Child=row,CornerRadius=new(18),Background=new SolidColorBrush(Color.FromArgb(246,8,40,60)),BorderThickness=new(1),BorderBrush=new SolidColorBrush(Color.FromArgb(160,147,233,222)),Margin=new Thickness(2)};
        Content=body;
        SourceInitialized += (_,_) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            Desktop.SetWindowLong(handle,-20,Desktop.GetWindowLong(handle,-20)|0x08000000|0x20|0x80);
        };
        timer.Tick+=(_,_)=>Tick();
    }
    public void Begin(Func<float> value)
    {
        level=value; finishing=false; smoothed=0; until=0; clock.Restart();
        Width=88; label.Text=""; label.Visibility=Visibility.Collapsed;
        foreach (var bar in bars) bar.Visibility=Visibility.Visible;
        if(!IsVisible) Show();
        Tick(); timer.Start();
    }
    public void Flush() => finishing=true;
    public void End(string? text=null,int ms=850)
    {
        if (!IsVisible) return;
        if (text==null) {timer.Stop(); Hide();level=null;return;}
        foreach(var bar in bars) bar.Visibility=Visibility.Collapsed;
        label.Margin=new(0); label.Text=text; label.Visibility=Visibility.Visible;
        Width=Math.Max(88,text.Length*14+36);
        until=clock.ElapsedMilliseconds+ms;
        level=null;
        Tick();
    }
    void Tick()
    {
        if(until>0 && clock.ElapsedMilliseconds>=until){End();return;}
        var pos = Forms.Cursor.Position;
        var rect = Forms.Screen.FromPoint(pos).WorkingArea;
        var dpi=VisualTreeHelper.GetDpi(this).DpiScaleX;
        int w=(int)(Width*dpi),h=(int)(Height*dpi);
        int x=Math.Clamp(pos.X+(int)(15*dpi),rect.Left,Math.Max(rect.Left,rect.Right-w));
        int y=pos.Y+(int)(21*dpi);
        if (y+h>rect.Bottom) y=pos.Y-h-8;
        Desktop.SetWindowPos(handle,-1,x,y,0,0,0x11);
        if (level==null) return;
        double t = SystemParameters.ClientAreaAnimation ? clock.Elapsed.TotalSeconds : 0;
        smoothed += (level()-smoothed)*.45;
        for (int i=0;i<bars.Length;i++)
        {
            double e = Math.Sin((i+1)*Math.PI/10);
            double pulse = .5+.5*Math.Cos(t*14-i*1.32);
            bars[i].Height = 3 + (finishing ? pulse*9 : e*(3*pulse+smoothed*(9+pulse*13)));
        }
    }
}
