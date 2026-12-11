using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WallPenetration
{
    /// <summary>Draws the ribbon icon in code, so no image files need to ship.</summary>
    internal static class Icons
    {
        public static BitmapSource Sleeve(int size)
        {
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                double s = size;
                var wall = new SolidColorBrush(Color.FromRgb(0x9E, 0x9E, 0x9E));
                var sleeve = new Pen(new SolidColorBrush(Color.FromRgb(0xD3, 0x2F, 0x2F)), s / 12);
                var duct = new SolidColorBrush(Color.FromRgb(0x19, 0x76, 0xD2));

                dc.DrawRectangle(wall, null, new Rect(s * 0.38, 0, s * 0.24, s));                    // wall
                dc.DrawRectangle(duct, null, new Rect(0, s * 0.36, s, s * 0.28));                     // duct
                dc.DrawRectangle(null, sleeve, new Rect(s * 0.34, s * 0.26, s * 0.32, s * 0.48));      // sleeve
            }
            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            bmp.Freeze();
            return bmp;
        }
    }
}
