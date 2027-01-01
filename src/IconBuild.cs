using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
class IconBuild{
    static byte[] Draw(int size){
        using(var b=new Bitmap(size,size))using(var g=Graphics.FromImage(b))using(var mem=new MemoryStream()){
            g.SmoothingMode=SmoothingMode.HighQuality;g.ScaleTransform(size/128f,size/128f);
            var p=new GraphicsPath();
            p.AddPolygon(new Point[]{new Point(64,3),new Point(118,22),new Point(116,68),new Point(108,88),new Point(92,106),new Point(64,125),new Point(36,106),new Point(20,88),new Point(12,68),new Point(10,22)});
            using(var fill=new LinearGradientBrush(new Point(5,0),new Point(108,123),Color.FromArgb(33,207,175),Color.FromArgb(0,108,139)))g.FillPath(fill,p);
            var pen=new Pen(Color.White,10){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round};
            g.DrawLines(pen,new[]{new Point(28,64),new Point(45,64),new Point(56,41),new Point(71,83),new Point(82,60),new Point(99,60)});
            b.Save(mem,ImageFormat.Png);return mem.ToArray();
        }
    }
    static void Main(){
        int[] sizes={16,24,32,48,64,128,256};
        using(var w=new BinaryWriter(File.Create("Rescue.ico"))){
            w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);
            int pos=6+sizes.Length*16;
            foreach(int s in sizes){var bytes=Draw(s);w.Write((byte)s);w.Write((byte)s);w.Write((short)0);w.Write((short)1);w.Write((short)32);w.Write(bytes.Length);w.Write(pos);pos+=bytes.Length;}
            foreach(int s in sizes)w.Write(Draw(s));
        }
    }
}
