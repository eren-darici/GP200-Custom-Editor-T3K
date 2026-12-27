using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
namespace Gp200.Replica;
/// <summary>Presentation-only rotary Slider; existing value and live-edit handlers are reused.</summary>
public sealed class RotaryKnob:RangeBase
{
    public double TickFrequency {get;set;}=1;
    internal int? PeqWord {get;init;}
    public bool IsSnapToTickEnabled {get;set;}=true;
    Point origin;double initial;bool dragging;
    static readonly Brush Ring=new SolidColorBrush(Color.FromRgb(78,75,69)),Accent=new SolidColorBrush(Color.FromRgb(198,161,107));
    public RotaryKnob()
    {
        Width=64;Height=64;Focusable=true;Cursor=Cursors.SizeNS;Template=new ControlTemplate(typeof(RotaryKnob)){VisualTree=new FrameworkElementFactory(typeof(Border))};
        ValueChanged+=(_,_)=>InvalidateVisual();IsEnabledChanged+=(_,_)=>InvalidateVisual();
    }
    internal double Constrain(double value)
    {
        if(IsSnapToTickEnabled&&TickFrequency>0){
            double start=PeqWord.HasValue?(dragging?initial:Value):Minimum;
            value=start+Math.Round((value-start)/TickFrequency)*TickFrequency;
        }
        return Math.Clamp(value,Minimum,Maximum);
    }
    internal void BeginDrag(Point point){origin=point;initial=Value;dragging=true;}
    internal void DragTo(Point point)
    {
        if(dragging&&PeqWord is int word){
            int d=(int)(origin.Y-point.Y+(point.X-origin.X)*.25);
            if(d!=0){Value=Catalog.PeqStep(word,Value,d);origin=point;}
            return;
        }
        if(dragging)Value=Constrain(initial+(origin.Y-point.Y+(point.X-origin.X)*.25)*(Maximum-Minimum)/180);
    }
    internal void EndDrag()=>dragging=false;
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){Focus();BeginDrag(e.GetPosition(this));if(!CaptureMouse())EndDrag();e.Handled=true;}
    protected override void OnMouseMove(MouseEventArgs e){if(!dragging)return;DragTo(e.GetPosition(this));e.Handled=true;}
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){EndDrag();ReleaseMouseCapture();e.Handled=true;}
    protected override void OnLostMouseCapture(MouseEventArgs e){dragging=false;base.OnLostMouseCapture(e);}
    protected override void OnMouseWheel(MouseWheelEventArgs e){Value=PeqWord is int word?Catalog.PeqStep(word,Value,Math.Abs(e.Delta)<120?Math.Sign(e.Delta):e.Delta/120):Constrain(Value+Math.Sign(e.Delta)*(TickFrequency>0?TickFrequency:1));e.Handled=true;}
    protected override void OnKeyDown(KeyEventArgs e)
    {
        double step=TickFrequency>0?TickFrequency:1;
        if(e.Key==Key.Home)Value=Minimum;else if(e.Key==Key.End)Value=Maximum;
        else if(e.Key is Key.Up or Key.Right)Value=Constrain(Value+step);else if(e.Key is Key.Down or Key.Left)Value=Constrain(Value-step);else{base.OnKeyDown(e);return;}e.Handled=true;
    }
    protected override void OnRender(DrawingContext dc)
    {
        double size=Math.Min(ActualWidth,ActualHeight);
        if(size<10)return;
        var center=new Point(ActualWidth/2,ActualHeight/2);double r=size*.33;
        double unit=size/64;
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
        for(int i=0;i<=10;i++){double a=(135+i*27)*Math.PI/180;dc.DrawLine(new Pen(Ring,Math.Max(.6,unit)),At(r+5*unit,a),At(r+8*unit,a));}
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(17,17,16)),null,new Point(center.X,center.Y+2*unit),r+2*unit,r+2*unit);
        dc.DrawEllipse(new LinearGradientBrush(Color.FromRgb(88,85,77),Color.FromRgb(38,37,34),90),new Pen(Ring,Math.Max(.7,unit)),center,r,r);
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(48,47,43)),new Pen(new SolidColorBrush(Color.FromRgb(32,32,30)),Math.Max(.6,unit)),center,r*.77,r*.77);
        double fraction=Maximum>Minimum?Math.Clamp((Value-Minimum)/(Maximum-Minimum),0,1):0;
        double arcRadius=r+3*unit;
        var arc=new StreamGeometry();using(var context=arc.Open()){context.BeginFigure(At(arcRadius,135*Math.PI/180),false,false);context.ArcTo(At(arcRadius,(135+fraction*270)*Math.PI/180),new Size(arcRadius,arcRadius),0,fraction*270>180,SweepDirection.Clockwise,true,false);}
        if(fraction>0)dc.DrawGeometry(null,new Pen(IsEnabled?Accent:Ring,Math.Max(1,2*unit)),arc);
        double angle=(135+fraction*270)*Math.PI/180;dc.DrawLine(new Pen(IsEnabled?Brushes.WhiteSmoke:Ring,Math.Max(1,2*unit)){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},At(r*.40,angle),At(r*.80,angle));
        if(IsKeyboardFocused)dc.DrawEllipse(null,new Pen(Accent,1),center,r+10*unit,r+10*unit);
        Point At(double radius,double angle)=>new(center.X+Math.Cos(angle)*radius,center.Y+Math.Sin(angle)*radius);
    }
}
