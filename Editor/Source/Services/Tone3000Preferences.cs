using System.Text.Json;

namespace Gp200.Replica;

internal sealed record Tone3000Preferences(string ClientId,string RedirectUri)
{
    static string SettingsPath=>Path.Combine(AppPaths.Root,"Preferences","tone3000.json");
    internal static Tone3000Preferences Load()
    {
        if(!File.Exists(SettingsPath))return new(Environment.GetEnvironmentVariable("TONE3000_CLIENT_ID")??"",Tone3000OAuth.DefaultRedirect);
        return JsonSerializer.Deserialize<Tone3000Preferences>(File.ReadAllText(SettingsPath))??throw new InvalidDataException("Invalid TONE3000 settings.");
    }
    internal void Save()
    {
        var id=ClientId.Trim();var redirect=RedirectUri.Trim();
        _=new Tone3000OAuth(id.Length==0?"validation-only":id,redirect,new("nam","2","A2"));
        var normalized=new Tone3000Preferences(id,redirect);
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        string temp=SettingsPath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(temp,JsonSerializer.Serialize(normalized,new JsonSerializerOptions{WriteIndented=true}));File.Move(temp,SettingsPath,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
