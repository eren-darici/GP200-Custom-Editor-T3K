using System.Text.RegularExpressions;
using System.Windows.Media;

namespace Gp200.Replica;

// Themes are loaded on startup. A restart keeps cached WPF brushes and
// templates consistent; the user's choice is independent of device settings.
internal static class EditorTheme
{
    internal const string Graphite="Graphite / Brass", Sage="Pastel Sage", Lavender="Pastel Lavender";
    internal static readonly string[] Names=[Graphite,Sage,Lavender];
    static string PreferencePath=>Path.Combine(AppPaths.Root,"Preferences","editor-theme.txt");
    static readonly Dictionary<string,string> sage=new(StringComparer.OrdinalIgnoreCase)
    {
        ["#171716"]="#E4EBE1",
        ["#222220"]="#F7F8F3",
        ["#19212C"]="#F7F8F3",
        ["#192634"]="#F7F8F3",
        ["#15202C"]="#F7F8F3",
        ["#1C2733"]="#F7F8F3",
        ["#141D26"]="#F7F8F3",
        ["#17212B"]="#F7F8F3",
        ["#1B1B19"]="#EFF3EC",
        ["#111923"]="#EFF3EC",
        ["#252421"]="#EFF3EC",
        ["#10151C"]="#E4EBE1",
        ["#2A2926"]="#E1E9DE",
        ["#282724"]="#E1E9DE",
        ["#2E2D2A"]="#E1E9DE",
        ["#272622"]="#E1E9DE",
        ["#272725"]="#E1E9DE",
        ["#202D3B"]="#E1E9DE",
        ["#273647"]="#E1E9DE",
        ["#35332F"]="#E1E9DE",
        ["#272623"]="#E1E9DE",
        ["#263442"]="#E1E9DE",
        ["#3B3935"]="#BCC9BA",
        ["#36342F"]="#BCC9BA",
        ["#45423C"]="#BCC9BA",
        ["#44413A"]="#BCC9BA",
        ["#44423E"]="#BCC9BA",
        ["#45413A"]="#BCC9BA",
        ["#504C44"]="#BCC9BA",
        ["#354252"]="#BCC9BA",
        ["#354456"]="#BCC9BA",
        ["#405568"]="#BCC9BA",
        ["#EDECE8"]="#303C35",
        ["#F5EFE4"]="#303C35",
        ["#F2EBDE"]="#303C35",
        ["#DAD8D1"]="#303C35",
        ["#EAF0F7"]="#303C35",
        ["#F1FFFF"]="#303C35",
        ["#E6FFFC"]="#303C35",
        ["#A5A39D"]="#617369",
        ["#A9A69E"]="#617369",
        ["#B6B2AA"]="#617369",
        ["#BDB9B0"]="#617369",
        ["#98978F"]="#617369",
        ["#A1B3C5"]="#617369",
        ["#91A1B4"]="#617369",
        ["#C6A16B"]="#557A65",
        ["#AE8956"]="#557A65",
        ["#B49462"]="#557A65",
        ["#B08C58"]="#557A65",
        ["#9B8C72"]="#557A65",
        ["#9D9380"]="#557A65",
        ["#70E0BA"]="#557A65",
        ["#44382A"]="#D6E7D7",
        ["#4D4232"]="#D6E7D7",
        ["#494033"]="#D6E7D7",
        ["#5A482F"]="#D6E7D7",
        ["#4A3C2B"]="#D6E7D7",
        ["#54442F"]="#D6E7D7",
        ["#5B4931"]="#D6E7D7",
        ["#37342E"]="#D6E7D7",
        ["#40382D"]="#D6E7D7",
        ["#4F4331"]="#D6E7D7",
        ["#195759"]="#D6E7D7",
        ["#1A4B4E"]="#D6E7D7",
        ["#69655C"]="#9BAB9A",
        ["#66625A"]="#9BAB9A",
        ["#68645C"]="#9BAB9A",
        ["#826740"]="#587B65",
        ["#126C69"]="#587B65",
        ["#F3E9D5"]="#F7FBF4",
        ["#DDD9CD"]="#F7FBF4",
        ["#91B29B"]="#40724D",
        ["#BB9963"]="#A77E47",
        ["#B89B69"]="#A77E47",
        ["#B77E67"]="#A36A62",
        ["#8D9C7E"]="#7B9676",
        ["#90958A"]="#8B958B",
        ["#708E9D"]="#718E9A",
        ["#8586A0"]="#9299B0",
        ["#8795AB"]="#9299B0",
        ["#BD9EFF"]="#9299B0",
        ["#137F77"]="#628D70",
        ["#FFBF80"]="#99612C",
        ["#242320"]="#EDF2E8",
    };
    static readonly Dictionary<string,string> lavender=new(StringComparer.OrdinalIgnoreCase)
    {
        ["#171716"]="#EAE5F0",
        ["#222220"]="#F9F6FB",
        ["#19212C"]="#F9F6FB",
        ["#192634"]="#F9F6FB",
        ["#15202C"]="#F9F6FB",
        ["#1C2733"]="#F9F6FB",
        ["#141D26"]="#F9F6FB",
        ["#17212B"]="#F9F6FB",
        ["#1B1B19"]="#F2EDF6",
        ["#111923"]="#F2EDF6",
        ["#252421"]="#F2EDF6",
        ["#10151C"]="#EAE5F0",
        ["#2A2926"]="#EDE6F3",
        ["#282724"]="#EDE6F3",
        ["#2E2D2A"]="#EDE6F3",
        ["#272622"]="#EDE6F3",
        ["#272725"]="#EDE6F3",
        ["#202D3B"]="#EDE6F3",
        ["#273647"]="#EDE6F3",
        ["#35332F"]="#EDE6F3",
        ["#272623"]="#EDE6F3",
        ["#263442"]="#EDE6F3",
        ["#3B3935"]="#CBC0D4",
        ["#36342F"]="#CBC0D4",
        ["#45423C"]="#CBC0D4",
        ["#44413A"]="#CBC0D4",
        ["#44423E"]="#CBC0D4",
        ["#45413A"]="#CBC0D4",
        ["#504C44"]="#CBC0D4",
        ["#354252"]="#CBC0D4",
        ["#354456"]="#CBC0D4",
        ["#405568"]="#CBC0D4",
        ["#EDECE8"]="#3E3448",
        ["#F5EFE4"]="#3E3448",
        ["#F2EBDE"]="#3E3448",
        ["#DAD8D1"]="#3E3448",
        ["#EAF0F7"]="#3E3448",
        ["#F1FFFF"]="#3E3448",
        ["#E6FFFC"]="#3E3448",
        ["#A5A39D"]="#70647D",
        ["#A9A69E"]="#70647D",
        ["#B6B2AA"]="#70647D",
        ["#BDB9B0"]="#70647D",
        ["#98978F"]="#70647D",
        ["#A1B3C5"]="#70647D",
        ["#91A1B4"]="#70647D",
        ["#C6A16B"]="#80659A",
        ["#AE8956"]="#80659A",
        ["#B49462"]="#80659A",
        ["#B08C58"]="#80659A",
        ["#9B8C72"]="#80659A",
        ["#9D9380"]="#80659A",
        ["#70E0BA"]="#80659A",
        ["#44382A"]="#E5D8ED",
        ["#4D4232"]="#E5D8ED",
        ["#494033"]="#E5D8ED",
        ["#5A482F"]="#E5D8ED",
        ["#4A3C2B"]="#E5D8ED",
        ["#54442F"]="#E5D8ED",
        ["#5B4931"]="#E5D8ED",
        ["#37342E"]="#E5D8ED",
        ["#40382D"]="#E5D8ED",
        ["#4F4331"]="#E5D8ED",
        ["#195759"]="#E5D8ED",
        ["#1A4B4E"]="#E5D8ED",
        ["#69655C"]="#ADA0B9",
        ["#66625A"]="#ADA0B9",
        ["#68645C"]="#ADA0B9",
        ["#826740"]="#80659A",
        ["#126C69"]="#80659A",
        ["#F3E9D5"]="#FCF8FF",
        ["#DDD9CD"]="#FCF8FF",
        ["#91B29B"]="#40724D",
        ["#BB9963"]="#A77E47",
        ["#B89B69"]="#A77E47",
        ["#B77E67"]="#B16D80",
        ["#8D9C7E"]="#8F9E7B",
        ["#90958A"]="#97939F",
        ["#708E9D"]="#7792A8",
        ["#8586A0"]="#A48CB9",
        ["#8795AB"]="#A48CB9",
        ["#BD9EFF"]="#A48CB9",
        ["#137F77"]="#80659A",
        ["#FFBF80"]="#99612C",
        ["#242320"]="#F1EBF6",
    };
    internal static string Active {get;}=ReadSaved();
    internal static string Saved=>ReadSaved();
    static string ReadSaved()
    {
        try{var value=File.ReadAllText(PreferencePath).Trim();return Names.Contains(value)?value:Graphite;}
        catch(IOException){return Graphite;}
        catch(UnauthorizedAccessException){return Graphite;}
    }
    internal static void Save(string name)
    {
        if(!Names.Contains(name))throw new ArgumentException("Unknown editor theme.");
        Directory.CreateDirectory(Path.GetDirectoryName(PreferencePath)!);
        string temp=PreferencePath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(temp,name);File.Move(temp,PreferencePath,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static string Map(string color,string? theme=null)
    {
        var palette=(theme??Active) switch{Sage=>sage,Lavender=>lavender,_=>null};
        return palette!=null&&palette.TryGetValue(color,out var mapped)?mapped:color;
    }
    internal static SolidColorBrush Brush(string color,string? theme=null)
    {
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(Map(color,theme)));
        brush.Freeze();return brush;
    }
    internal static string Apply(string xaml)=>Regex.Replace(xaml,@"#[0-9A-Fa-f]{6}",match=>Map(match.Value));
}
