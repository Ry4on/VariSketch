using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace VariSketch.App
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            Application app = new Application();
            app.DispatcherUnhandledException += (s, e) => { MessageBox.Show(e.Exception.Message, "VariSketch · ошибка", MessageBoxButton.OK, MessageBoxImage.Error); e.Handled = true; };
            MainWindow window = new MainWindow();
            if (args.Length > 0 && args[0] != "--snapshot") window.Loaded += (s, e) => window.OpenPath(args[0]);
            if (args.Length == 2 && args[0] == "--snapshot")
            {
                window.Loaded += (s, e) => window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                {
                    FrameworkElement surface = (FrameworkElement)window.Content;
                    RenderTargetBitmap bitmap = new RenderTargetBitmap((int)surface.ActualWidth, (int)surface.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(surface); PngBitmapEncoder encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using (FileStream f = File.Create(args[1])) encoder.Save(f);
                    app.Shutdown();
                }));
            }
            app.Run(window);
        }
    }
}
