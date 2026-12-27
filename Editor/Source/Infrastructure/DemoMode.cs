namespace Gp200.Replica;

// This preference is independent of device profiles. It is also a transport
// interlock, so the editor cannot accidentally write to a real pedal in demo.
internal static class DemoMode
{
    static string PreferencePath=>Path.Combine(AppPaths.Root,"Preferences","demo-mode.txt");
    static volatile bool enabled=Load();
    internal static bool Enabled=>enabled;
    static bool Load()
    {
        try{return bool.TryParse(File.ReadAllText(PreferencePath),out bool value)&&value;}
        catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }
    internal static void Set(bool value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PreferencePath)!);
        string temporary=PreferencePath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(temporary,value.ToString());File.Move(temporary,PreferencePath,true);enabled=value;}
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    internal static void RequireHardware()
    {
        if(Enabled)throw new InvalidOperationException("Demo Mode: real GP-200 communication is disabled.");
    }
}
