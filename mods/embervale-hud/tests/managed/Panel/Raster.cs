// Screenshot adapter for the isolated Windows test host. Commands come from Kiln.Ui.
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Color = System.Drawing.Color;

internal sealed partial class Raster : IDisposable
{
    public readonly Bitmap Image;
    private readonly Graphics g;
    private readonly Dictionary<float, Font> fonts=new();
    private readonly StringFormat format = new(StringFormat.GenericTypographic);
    internal Raster(int w,int h)
    {
        Image=new Bitmap(w,h,PixelFormat.Format32bppArgb);
        g=Graphics.FromImage(Image);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        g.PageUnit=GraphicsUnit.Pixel;
    }
    static Color Ink(uint u)=>Color.FromArgb((int)(u&255),(int)(u>>24),(int)((u>>16)&255),(int)((u>>8)&255));
    Font FontFor(float size)
    {
        if(!fonts.TryGetValue(size,out var font))fonts.Add(size,font=new Font("Georgia",size*.9f,FontStyle.Regular,GraphicsUnit.Pixel));
        return font;
    }
    internal SizeF Size(string text,float size)=>g.MeasureString(text,FontFor(size),new PointF(0,0),format);
    internal void DrawText(string s,float x,float y,uint color,float size)
    {
        using var brush=new SolidBrush(Ink(color));
        g.DrawString(s,FontFor(size),brush,x,y,format);
    }
    internal void Box(float x,float y,float right,float bottom,uint color,float round,float line)
    {
        float width=right-x,height=bottom-y;
        if(width<=0||height<=0)return;
        using var path=new GraphicsPath();
        var d=Math.Min(round*2,Math.Min(width,height));
        if(d<=0)path.AddRectangle(new RectangleF(x,y,width,height));
        else
        {
            path.AddArc(x,y,d,d,180,90);
            path.AddArc(right-d,y,d,d,270,90);
            path.AddArc(right-d,bottom-d,d,d,0,90);
            path.AddArc(x,bottom-d,d,d,90,90);
            path.CloseFigure();
        }
        if(line>0){using var pen=new Pen(Ink(color),line);g.DrawPath(pen,path);}
        else {using var brush=new SolidBrush(Ink(color));g.FillPath(brush,path);}
    }
    internal void Save(string file)=>Image.Save(file,ImageFormat.Png);
    public void Dispose(){g.Dispose();Image.Dispose();format.Dispose();foreach(var f in fonts.Values)f.Dispose();}
}
