using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Gp200.Replica;
public static class EffectArtwork
{
    static readonly Dictionary<(string Path,int Height),BitmapSource> cache=[];
    public static string Root=>ArtworkPreferences.Root;
    internal static void ClearCache()=>cache.Clear();
    static string LocalPath(params string[] parts)
    {
        if(string.IsNullOrEmpty(Root))return "";
        try
        {
            string root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(Root))+Path.DirectorySeparatorChar;
            string path=Path.GetFullPath(Path.Combine(new[]{root}.Concat(parts).ToArray()));
            return path.StartsWith(root,StringComparison.OrdinalIgnoreCase)?path:"";
        }
        catch(Exception error) when(error is ArgumentException or IOException or NotSupportedException){return "";}
    }
    public static string EffectPath(AlgorithmInfo algorithm)=>algorithm.Module=="NAM"
        ?LocalPath("effects_bg","NAM","NAM_"+algorithm.ResourceName+".png")
        :LocalPath("effects_bg",algorithm.Module,algorithm.ResourceName+".png");
    public static string ChainPath(string module,bool enabled,bool selected)=>LocalPath("Background",$"chain_icon_{module}_{(enabled?"on":"off")}{(selected?"_selected":"")}.png");
    public static Image? Load(string path,double height)
    {
        if(!File.Exists(path))return null;
        try{return LoadCore(path,height);}
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or NotSupportedException or FormatException or InvalidOperationException or ArgumentException){return null;}
    }
    static Image LoadCore(string path,double height)
    {
        int decodeHeight=height<=64?128:height<=128?256:height<=256?512:768;
        var key=(path,decodeHeight);
        if(!cache.TryGetValue(key,out var source))
        {
            if(cache.Count>=128)cache.Clear();
            var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.DecodePixelHeight=decodeHeight;bitmap.UriSource=new Uri(path);bitmap.EndInit();bitmap.Freeze();source=bitmap;
            if(path.EndsWith(".png",StringComparison.OrdinalIgnoreCase))
            {
                // Local model and chain assets can include a generous transparent canvas.
                // Fit the artwork itself to the card, preserving aspect ratio.
                var pixels=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);int w=pixels.PixelWidth,h=pixels.PixelHeight,stride=w*4;
                byte[] bytes=new byte[stride*h];pixels.CopyPixels(bytes,stride,0);int left=w,top=h,right=-1,bottom=-1;
                for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(bytes[y*stride+x*4+3]>16){left=Math.Min(left,x);top=Math.Min(top,y);right=Math.Max(right,x);bottom=Math.Max(bottom,y);}
                if(right>=left){source=new CroppedBitmap(bitmap,new Int32Rect(left,top,right-left+1,bottom-top+1));source.Freeze();}
            }
            cache[key]=source;
        }
        return new Image{Source=source,Height=height,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,8)};
    }
}
