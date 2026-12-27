namespace Gp200.Replica;

public sealed partial class EditorWindow
{
    bool demoApplied;
    void ApplyDemoMode()
    {
        bool enabled=DemoMode.Enabled;
        if(demoApplied==enabled)return;
        demoApplied=enabled;
        if(enabled)
        {
            live=null;liveEntry=null;pendingLive=desiredLive=null;
            DeviceSession.Current.Reset();
            string? generationError=null;
            try{if(!entries.Any(e=>e.IsDemo))entries.AddRange(CreateDemoPresets());}
            catch(Exception error){generationError=error.Message;}
            librarySource.SelectedIndex=0;librarySource.IsEnabled=false;
            bankChoice.SelectedIndex=0;search.Text="";
            current=entries.FirstOrDefault(e=>e.IsDemo)??entries.FirstOrDefault(e=>!e.DeviceSlot.HasValue);
            selectedModule=3;algorithmFilter="";
            Title="GP200 Replica · Demo Mode";
            status.Text=generationError==null?"DEMO MODE · Edit sample presets offline. No GP-200 connected or simulated audio.":"Demo Mode active, but sample presets could not be loaded: "+generationError;
        }
        else
        {
            librarySource.IsEnabled=true;
            if(current?.IsDemo==true)current=entries.FirstOrDefault(e=>!e.IsDemo&&!e.DeviceSlot.HasValue);
            Title=UiText.T("GP200 Replica · Editor local");
            status.Text="Demo Mode off. Connect the GP-200 or open a local preset.";
        }
        liveButton.Content=UiText.T("Conectar · edición en vivo");
        RefreshLibrary();
        if(current!=null){library.SelectedItem=current;Render();}else RenderEmpty();
        UpdateModernConnection();syncToneToolbar?.Invoke();toneWorkspace?.DemoModeChanged();
    }

    static IReadOnlyList<LibraryEntry> CreateDemoPresets()
    {
        // Use the existing bundled clear PRST and genuine stock algorithm
        // metadata, rather than invented wire records or synthetic device state.
        var data=Path.Combine(AppContext.BaseDirectory,"Data");
        byte[] template=File.ReadAllBytes(Path.Combine(data,"clear-default-gp200-1.8.2.prst"));
        var stock=new Catalog(Path.Combine(data,"algorithms.json"));
        (string Name,int Tempo,string Amp,string Cab,string Drive,string Mod,string Delay,string Reverb,int[] Active)[] rigs=
        [
            ("Crystal Clean",110,"J-120 CL","Dark Twin","Green OD","C-Chorus","Tape","Spring",[0,3,5,6,7,9,10]),
            ("Modern Gain",135,"EV 51","EV","Green OD","G-Chorus","Digital Delay S","Room",[2,3,4,5,6,9,10]),
            ("Ambient Space",80,"Dark DLX","DARK LUX","Blues OD","Detune","Dual Echo","Shimmer",[0,3,5,7,8,9,10]),
            ("Bass Punch",120,"Classic Bass","AMPG 1","Bass OD","A-Chorus","Analog","Plate",[0,2,3,4,5,6,10])
        ];
        var result=new List<LibraryEntry>();
        for(int i=0;i<rigs.Length;i++)
        {
            var rig=rigs[i];var doc=new PresetDocument(template);
            doc.SetLocalIndex(i);doc.SetGeneral(rig.Name,75,rig.Tempo);
            doc.SetMetadata("GP200 Demo","Offline example, not a factory preset.");
            string[] choices=["COMP","C-Wah",rig.Drive,rig.Amp,"Gate 1",rig.Cab,"5-Band EQ",rig.Mod,rig.Delay,rig.Reverb,"Volume"];
            for(int module=0;module<11;module++)
            {
                var options=stock.ForModule(module).Where(a=>!a.IsNone&&a.ParametersKnown&&a.Parameters.Count>0).ToArray();
                var pick=options.FirstOrDefault(a=>a.Name.Equals(choices[module],StringComparison.OrdinalIgnoreCase))
                    ??options.FirstOrDefault(a=>a.Name.StartsWith(choices[module],StringComparison.OrdinalIgnoreCase))
                    ??options.FirstOrDefault(a=>!a.Name.Contains("User",StringComparison.OrdinalIgnoreCase));
                if(pick!=null)doc.SetAlgorithm(module,pick);
                var effect=doc.GetEffect(module);
                doc.SetEffect(module,pick!=null&&rig.Active.Contains(module),effect.Parameters);
            }
            result.Add(new LibraryEntry{Path=rig.Name+".prst",Original=doc.ToBytes(),Document=doc,PresetCatalog=stock,IsDemo=true});
        }
        return result;
    }
}
