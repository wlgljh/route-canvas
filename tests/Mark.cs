using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RouteCanvas
{
    internal static partial class Probe
    {
        private static void Icon()
        {
            int[] sizes={16,24,32,48,64,128,256};
            byte[][] images=new byte[sizes.Length][];
            for(int i=0;i<sizes.Length;i++)
            {
                int size=sizes[i];
                var v=new DrawingVisual();
                using(var d=v.RenderOpen())
                {
                    d.PushTransform(new ScaleTransform(size/32.0,size/32.0));
                    d.DrawRoundedRectangle(Ui.B("#0C1B2A"),null,new Rect(0,0,32,32),7,7);
                    d.PushTransform(new TranslateTransform(4,4));
                    d.DrawGeometry(Ui.B("#12303E"),new Pen(Ui.B(Ui.Aqua),2.25) {LineJoin=PenLineJoin.Round},Geometry.Parse(Ui.Glyphs["mark"]));
                    d.DrawEllipse(Ui.B(Ui.Gold),null,new Point(12,12),2.4,2.4);
                    d.Pop();d.Pop();
                }
                var bmp=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);bmp.Render(v);
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
                using(var stream=new MemoryStream()){png.Save(stream);images[i]=stream.ToArray();}
            }
            using(var w=new BinaryWriter(File.Create("out/mark.ico")))
            {
                w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)sizes.Length);
                int offset=6+16*sizes.Length;
                for(int i=0;i<sizes.Length;i++)
                {
                    w.Write((byte)(sizes[i]%256));w.Write((byte)(sizes[i]%256));w.Write((ushort)0);
                    w.Write((ushort)1);w.Write((ushort)32);w.Write(images[i].Length);w.Write(offset);offset+=images[i].Length;
                }
                foreach(var bytes in images)w.Write(bytes);
            }
            Check(new FileInfo("out/mark.ico").Length>1200,"multi-resolution application icon");
        }
    }
}
