using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using static System.Math;
using var atlas=new Bitmap(2048,1536,PixelFormat.Format32bppArgb);
using var g=Graphics.FromImage(atlas);
g.SmoothingMode=SmoothingMode.AntiAlias;
g.InterpolationMode=InterpolationMode.HighQualityBicubic;
g.PixelOffsetMode=PixelOffsetMode.HighQuality;
for(int bank=0;bank<2;bank++)
{
 using var original=new Bitmap(bank==0?"atlas-source.png":"atlas-two.png");
 int[] y=bank==0?[0,317,621,940,1254]:[0,314,621,930,1254];
 int[] x=[0,314,626,943,1254];
 for(int i=0;i<16;i++)
 {
  int c=i%4,r=i/4;
  var cell=new Rectangle(x[c],y[r],x[c+1]-x[c],y[r+1]-y[r]);
  using var img=original.Clone(cell,PixelFormat.Format32bppArgb);
  int w=img.Width,h=img.Height;
  for(int a=0;a<w;a++)for(int b=0;b<h;b++)
  {
   var p=img.GetPixel(a,b);
   if(p.A<10 || (a<3||b<2||a>w-4||b>h-3)&&p.A<100)img.SetPixel(a,b,Color.Transparent);
  }
  g.DrawImage(img,i%8*256+6,(i/8+bank*2)*256+6,244,244);
 }
}
Color C(string s)=>ColorTranslator.FromHtml("#"+s);
Brush bronze=new LinearGradientBrush(new Point(0,0),new Point(0,95),C("edc478"),C("854b24"));
void Poly(string fill,params PointF[] pts){using var b=new SolidBrush(C(fill));g.FillPolygon(b,pts);}
void Line(string ink,float width,params PointF[] pts){using var pen=new Pen(C(ink),width){LineJoin=LineJoin.Round};g.DrawLines(pen,pts);}
PointF[] Shape(float a,float h=96,float w=1024)=>[new(a, a),new(w-73-a,a),new(w-a-4,h*.5f),new(w-73-a,h-a),new(a,h-a)];
g.TranslateTransform(0,1024);
Poly("0d0a08",Shape(3));g.FillPolygon(bronze,Shape(7));Poly("281e18",Shape(11));
Poly("171212",Shape(15));
g.ResetTransform();
var rng=new Random(79);
for(int y=4;y<92;y++)for(int x=1;x<1023;x++)
{
 double m=y/96.0;
 int lum=(int)Clamp(161+66*Sin(PI*(m+.13))+15*Exp(-Pow((m-.23)/.15,2))+9*Sin(x/50.0)+4*Sin(x*.051+y*.18)+rng.Next(-12,12),65,255);
 atlas.SetPixel(x,1120+y,Color.FromArgb(lum,lum,lum));
}
g.TranslateTransform(0,1216);
var outer=Shape(7);
g.DrawPolygon(new Pen(C("321e10"),9),outer);g.DrawPolygon(new Pen(bronze,5),outer);
g.DrawPolygon(new Pen(C("1e120d"),4),Shape(12));
Line("ffe29c",2,new(4,6),new(945,6),new(1012,48));
Line("ebae61",1.5f,new(5,87),new(945,87),new(1012,48));
Poly("130f0c",new(950,12),new(1010,48),new(950,84));
Line("8a5929",3,new(955,17),new(1000,48),new(955,79));
Poly("bd8342",new(963,48),new(974,42),new(986,48),new(974,54));
Line("ffedae",2,new(967,46),new(975,43),new(982,47));
for(int k=0;k<2;k++) {
 g.ResetTransform();g.TranslateTransform(k==0?0:1024,1312);g.ScaleTransform(k==0?1:-1,1);
 Poly("211109",new(4,4),new(63,26),new(184,32),new(506,56),new(126,65),new(167,104),new(46,66));
 Poly("99612e",new(8,9),new(65,30),new(288,45),new(505,56),new(90,58),new(135,89),new(47,61));
 Line("ffdc8b",3,new(9,10),new(67,31),new(464,55));Line("351810",5,new(25,27),new(72,48),new(330,55));
 for(int i=0;i<4;i++){int u=48+i*32;Poly("6b371c",new(u,48),new(u+26,14),new(u+18,47),new(u+22,68));Line("f7ca79",2,new(u,48),new(u+26,14));}
}
g.ResetTransform();
for(int j=0;j<112;j++)for(int i=1;i<1023;i++){
 double x=i/1024.0, y=j/112.0;
 int a=(int)(235*Min(1,Min(x,1-x)*6)*Min(1,Min(y,1-y)*8));
 atlas.SetPixel(i,1424+j,Color.FromArgb(a,24,17,13));
}
for(int k=0;k<4;k++)
{
 g.ResetTransform();g.TranslateTransform(1024+256*k,1024);
 if(k==0){
  g.FillEllipse(Brushes.Black,6,6,244,244);
  g.FillEllipse(new LinearGradientBrush(new Point(0,0),new Point(0,244),C("ffe695"),C("926027")),12,12,232,232);
  g.FillEllipse(new LinearGradientBrush(new Point(0,0),new Point(0,250),C("aa682b"),C("301705")),21,21,214,214);
  g.DrawEllipse(new Pen(C("4d250d"),4),20,20,216,216);continue;
 }
 string edge=k==2?"db5f54":k==3?"8dceaa":"d8a764";
 PointF[] Oct(int a)=>[new(a,33),new(33,a),new(223,a),new(256-a,33),new(256-a,223),new(223,256-a),new(33,256-a),new(a,223)];
 g.FillPolygon(new SolidBrush(Color.FromArgb(205,21,12,8)),Oct(9));
 g.DrawPolygon(new Pen(C("1e1008"),14),Oct(9));g.DrawPolygon(new Pen(C(edge),5),Oct(9));
 g.DrawPolygon(new Pen(C("875e38"),2),Oct(16));
 for(int j=0;j<4;j++){
  Poly("6a4529",new(3,32),new(32,3),new(57,3),new(23,23),new(3,57));Line(edge,4,new(3,32),new(32,3),new(57,3));g.TranslateTransform(256,0);g.RotateTransform(90);
 }
}
g.ResetTransform();g.TranslateTransform(1024,1280);
PointF[] Plank(int a)=>[new(a,10+a),new(430,10+a),new(471-a,52),new(508-a,80),new(471-a,108),new(430,150-a),new(a,150-a)];
g.FillPolygon(new SolidBrush(Color.FromArgb(217,26,17,10)),Plank(6));
g.DrawPolygon(new Pen(C("1b1007"),12),Plank(6));
g.DrawPolygon(new Pen(C("ba8847"),4),Plank(6));
g.DrawPolygon(new Pen(C("664426"),2),Plank(13));
Poly("c09052",new(446,80),new(460,65),new(474,80),new(460,95));
g.ResetTransform();
for(int j=0;j<248;j++)for(int i=0;i<248;i++)
{
 double rr=Sqrt(Pow((i-124)/124d,2)+Pow((j-124)/124d,2));
 atlas.SetPixel(1540+i,1284+j,Color.FromArgb((int)(210*Pow(Max(0,1-rr),1.6)),255,221,128));
}
g.TranslateTransform(1792,1280);
Poly("6b2813",new(128,12),new(246,227),new(10,227));Poly("ffb34b",new(128,25),new(233,218),new(23,218));
Poly("401d10",new(116,85),new(140,85),new(135,167),new(121,167));g.FillEllipse(new SolidBrush(C("401d10")),115,179,26,26);
g.ResetTransform();
if (args.Length != 1) throw new ArgumentException("Supply a fresh output directory.");
Directory.CreateDirectory(args[0]);
atlas.Save(Path.Combine(args[0], "embervale.png"), ImageFormat.Png);
using var sheet=new Bitmap(1120,895);using var page=Graphics.FromImage(sheet);
page.Clear(C("181613"));page.InterpolationMode=InterpolationMode.HighQualityBicubic;
page.DrawString("EMBERVALE     /     THE FOUNDRY                                     32 ILLUSTRATIONS    +    11 SURFACES",new Font("Georgia",15),Brushes.Wheat,34,20);
page.DrawImage(atlas,25,72,1070,803);sheet.Save(Path.Combine(args[0], "FOUNDRY.png"), ImageFormat.Png);
