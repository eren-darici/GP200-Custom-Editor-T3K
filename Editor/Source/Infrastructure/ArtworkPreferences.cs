namespace Gp200.Replica;

// Artwork is supplied by the owner of this installation, never redistributed
// with the fork. Do not confuse the upstream generated assets with Valeton originals.
internal static class ArtworkPreferences
{
    static string FilePath=>Path.Combine(AppPaths.Root,"Preferences","artwork-folder.txt");
    internal static string Root {get;private set;}=Load();
    static string Load()
    {
        try{string path=File.ReadAllText(FilePath).Trim();return path.Length==0?"":Normalize(path);}
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){return "";}
    }
    internal static string Normalize(string path)
    {
        string root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string leaf=Path.GetFileName(root);
        if(leaf.Equals("effects_bg",StringComparison.OrdinalIgnoreCase)||leaf.Equals("Background",StringComparison.OrdinalIgnoreCase))
            root=Path.GetDirectoryName(root)??root;
        // The installed Valeton GP-200 editor stores its original graphics in
        // Resource/GP-200. Also accept the Resource or GP-200 folder itself.
        // Read directly from that installation; never copy or bundle its assets.
        string[] candidates=[
            Path.Combine(root,"Resource","GP-200"),
            Path.Combine(root,"GP-200"),
            Path.Combine(root,"Resource"),
            root,
            Path.Combine(root,"Data","OfficialImages"),
            Path.Combine(root,"OfficialImages")
        ];
        root=candidates.FirstOrDefault(HasArtwork)
            ??throw new ArgumentException("Select the installed GP-200 editor folder (containing Resource\\GP-200), or its Resource / GP-200 artwork folder.");
        // The old distributed folder and the checkout's generated illustrations
        // are not official artwork. Select a separate local folder instead.
        string bundled=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"Data","OfficialImages"));
        string? parent=Path.GetDirectoryName(root), project=parent==null?null:Path.GetDirectoryName(parent);
        if(root.Equals(bundled,StringComparison.OrdinalIgnoreCase)||
            (Path.GetFileName(root).Equals("OfficialImages",StringComparison.OrdinalIgnoreCase)&&
             project!=null&&File.Exists(Path.Combine(project,"Gp200.Replica.csproj"))))
            throw new ArgumentException("This is the upstream project's generated artwork directory, not a separate local Valeton artwork source.");
        return root;
    }
    static bool HasArtwork(string root)
    {
        string models=Path.Combine(root,"effects_bg"),chain=Path.Combine(root,"Background");
        return (Directory.Exists(models)&&Directory.EnumerateDirectories(models)
                    .Any(module=>Directory.EnumerateFiles(module,"*.png").Any()))
            || (Directory.Exists(chain)&&Directory.EnumerateFiles(chain,"chain_icon_*.png").Any());
    }
    internal static void Save(string? selected)
    {
        string root=string.IsNullOrWhiteSpace(selected)?"":Normalize(selected);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string temp=FilePath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(temp,root);File.Move(temp,FilePath,true);Root=root;}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
