using System.IO;
using System.Windows.Media.Imaging;

namespace YhLibrary.Wpf.Imaging;

public static class ImageHelper
{
    /// <summary>파일을 잠그지 않고 이미지를 읽는다(OnLoad 캐시).</summary>
    public static BitmapImage? LoadUnlocked(string path, int decodeWidth = 0)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            if (decodeWidth > 0) bmp.DecodePixelWidth = decodeWidth;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}
