using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RouteCanvas
{
    internal static partial class Probe
    {
        private static int count;
        private static void Check(bool pass, string name)
        {
            if (!pass) throw new Exception("Failed: " + name);
            count++;
        }
        private static void Draw(FrameworkElement view, int w, int h, string path)
        {
            view.Measure(new Size(w, h));
            view.Arrange(new Rect(0, 0, w, h));
            view.UpdateLayout();
            RenderTargetBitmap surface = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            surface.Render(view);
            PngBitmapEncoder encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(surface));
            using (FileStream file = File.Create(path)) encoder.Save(file);
            Check(new FileInfo(path).Length > 1000, "raster output");
        }
        [STAThread]
        private static int Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            try
            {
                Directory.CreateDirectory("out");
                Icon();
                TestStore();
                TestRoutes();
                TestFlow();
                TestWires();
                using (var model=new Workbench())
                {
                    var graph=new Graph(model,(message,fn)=>fn(),n=>{},(message,error)=>{});
                    Draw(new Border{Child=graph,Background=Ui.B(Ui.Back)},1032,456,"out/graph.png");
                    var desktop=new Desktop(model);
                    Draw(desktop,1440,888,"out/desktop.png");
                    desktop.Exercise();
                    desktop.Go(0);
                    Draw(desktop,1250,720,"out/compact.png");
                    Draw(desktop,1000,614,"out/small.png");
                    for(int page=1;page<=4;page++)
                    {
                        desktop.Go(page);
                        Draw(desktop,1250,720,"out/page"+page+".png");
                        if(page==2) Draw(desktop,1000,614,"out/code-compact.png");
                    }
                }
                Draw(new Border { Background = Brushes.MidnightBlue, Child = new TextBlock {
                  Text = "Route Canvas   /   路由工作台", Foreground=Brushes.White, Margin=new Thickness(16), FontSize=22
                } }, 440, 66, "out/probe.png");
                Console.WriteLine("{0} checks passed",count);
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
