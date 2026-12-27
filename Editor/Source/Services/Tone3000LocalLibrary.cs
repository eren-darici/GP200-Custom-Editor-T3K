using System.Security.Cryptography;
using System.Text.Json;

namespace Gp200.Replica;

internal sealed record Tone3000LibraryItem(long ToneId,long ModelId,string Title,string Creator,string Model,string Format,string FilePath,DateTime SavedUtc,bool NativeCompatible,string Hash)
{
    public string Type=>Format switch{"nam"=>NativeCompatible?"Native NAM":"NAM","clo"=>"SnapTone","ir"=>"IR",_=>Format};
    public string Saved=>SavedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
}
internal sealed record Tone3000LibrarySnapshot(IReadOnlyList<Tone3000LibraryItem> Items,int Skipped);

internal static class Tone3000LocalLibrary
{
    internal static string Root=>Path.Combine(AppPaths.Root,"TONE3000");

    internal static Tone3000LibrarySnapshot Scan(string root,string snapRoot)
    {
        var items=new List<Tone3000LibraryItem>();int skipped=0;
        if(Directory.Exists(root))
        {
            // Do not traverse WebView2 browser data or arbitrary directories.
            foreach(string toneDir in Directories(root).Where(d=>long.TryParse(Path.GetFileName(d),out _)))
            foreach(string modelDir in Directories(toneDir).Where(d=>long.TryParse(Path.GetFileName(d),out _)))
            foreach(string folder in Directories(modelDir).Where(d=>Guid.TryParseExact(Path.GetFileName(d),"N",out _)))
            {
                try
                {
                    string meta=Path.Combine(folder,"source.json");if(!File.Exists(meta))continue;
                    using var json=JsonDocument.Parse(File.ReadAllText(meta));var e=json.RootElement;
                    if(Str(e,"provider")!="TONE3000")throw new InvalidDataException("Unrecognized attribution.");
                    long toneId=e.GetProperty("tone_id").GetInt64(),modelId=e.GetProperty("model_id").GetInt64();
                    if(toneId<=0||modelId<=0||toneId!=long.Parse(Path.GetFileName(toneDir))||modelId!=long.Parse(Path.GetFileName(modelDir)))throw new InvalidDataException("Model metadata does not match its local directory.");
                    string format=Str(e,"Format");
                    string extension=format switch{"nam"=>".nam","ir"=>".wav",_=>throw new InvalidDataException("Unsupported format.")};
                    var files=Directory.GetFiles(folder,"*"+extension,SearchOption.TopDirectoryOnly);
                    if(files.Length!=1)throw new InvalidDataException("Expected a single downloaded model.");
                    string file=files[0];ValidateCapture(file,format);
                    bool native=format=="nam"&&Native(file);
                    items.Add(new(toneId,modelId,Str(e,"Title"),Str(e,"Creator"),Str(e,"Name"),format,file,File.GetLastWriteTimeUtc(file),native,Hash(file)));
                }
                catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException or KeyNotFoundException or ArgumentException or OverflowException){skipped++;}
            }
        }

        // Link previous SnapTone conversions to the source capture by content hash,
        // using the converter's existing manifest. Unrelated local jobs are left alone.
        var byHash=items.Where(x=>x.Format=="nam").GroupBy(x=>x.Hash,StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g=>g.Key,g=>g.OrderByDescending(x=>x.SavedUtc).ToArray(),StringComparer.OrdinalIgnoreCase);
        if(byHash.Count>0&&Directory.Exists(snapRoot))
        foreach(string folder in Directories(snapRoot))
        {
            try
            {
                string manifest=Path.Combine(folder,"manifest.json");if(!File.Exists(manifest))continue;
                using var json=JsonDocument.Parse(File.ReadAllText(manifest));var e=json.RootElement;
                if(!byHash.TryGetValue(Str(e,"sourceSha256"),out var origins))continue;
                string cloName=Str(e,"clo");
                if(string.IsNullOrWhiteSpace(cloName)||Path.GetFileName(cloName)!=cloName||!cloName.EndsWith(".clo",StringComparison.OrdinalIgnoreCase))continue;
                string file=Path.Combine(folder,cloName);
                string hash=Hash(file);
                if(!hash.Equals(Str(e,"cloSha256"),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("SnapTone conversion checksum mismatch.");
                _=new CloDocument(File.ReadAllBytes(file));
                foreach(var origin in origins)items.Add(origin with{Format="clo",FilePath=file,SavedUtc=File.GetLastWriteTimeUtc(file),NativeCompatible=false,Hash=hash});
            }
            catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException or KeyNotFoundException or ArgumentException or OverflowException){skipped++;}
        }
        var unique=items.GroupBy(x=>(x.ToneId,x.ModelId,x.Format,x.Hash)).Select(g=>g.OrderByDescending(x=>x.SavedUtc).First()).OrderByDescending(x=>x.SavedUtc).ToArray();
        return new(unique,skipped);
    }
    internal static Tone3000Download Open(Tone3000LibraryItem item)
    {
        if(!Hash(item.FilePath).Equals(item.Hash,StringComparison.OrdinalIgnoreCase))throw new IOException("Library file changed. Refresh the library before loading.");
        ValidateCapture(item.FilePath,item.Format);
        bool native=item.Format=="nam"&&Native(item.FilePath);
        return new(item.FilePath,native,item.Format switch{"ir"=>"User IR","clo"=>"Prepared SnapTone (CLO)",_=>native?"Native NAM or SnapTone":"SnapTone conversion (if supported)"});
    }
    static IEnumerable<string> Directories(string path)
    {
        try{return Directory.GetDirectories(path).Where(d=>(File.GetAttributes(d)&FileAttributes.ReparsePoint)==0).ToArray();}
        catch(IOException){return [];}catch(UnauthorizedAccessException){return [];}
    }
    static void ValidateCapture(string path,string format)
    {
        var info=new FileInfo(path);if(!info.Exists||info.Length<=0||info.Length>32*1024*1024)throw new InvalidDataException("Invalid file length.");
        if((info.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Library links are not supported.");
        if(format=="nam")
        {
            using var json=JsonDocument.Parse(File.ReadAllBytes(path));
            if(json.RootElement.ValueKind!=JsonValueKind.Object||!json.RootElement.TryGetProperty("architecture",out _))throw new InvalidDataException("Invalid NAM model.");
        }
        else if(format=="ir")
        {
            using var stream=File.OpenRead(path);byte[] header=new byte[12];stream.ReadExactly(header);
            if(!header.AsSpan(0,4).SequenceEqual("RIFF"u8)||!header.AsSpan(8,4).SequenceEqual("WAVE"u8))throw new InvalidDataException("Invalid IR file.");
        }
        else if(format=="clo")_=new CloDocument(File.ReadAllBytes(path));
        else throw new InvalidDataException("Unsupported format.");
    }
    static bool Native(string path)
    {
        try{_=A2LiteModel.ReadWeights(path);return true;}
        catch(Exception error) when(error is InvalidDataException or JsonException or InvalidOperationException or FormatException or OverflowException){return false;}
    }
    static string Str(JsonElement e,string key)=>e.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
    static string Hash(string path)
    {
        var info=new FileInfo(path);
        if(!info.Exists||info.Length<=0||info.Length>32*1024*1024||(info.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid library file.");
        using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));
    }
}
