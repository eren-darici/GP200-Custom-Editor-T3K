using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Gp200.Replica;

public sealed class LibraryEntry:System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    string displayLabel="";
    public string DisplayLabel=>displayLabel;
    internal void RefreshDisplayLabel(){string next=ToString();if(next==displayLabel)return;displayLabel=next;PropertyChanged?.Invoke(this,new(nameof(DisplayLabel)));}
    public required string Path {get;init;}
    public required byte[] Original {get;set;}
    public required PresetDocument Document {get;set;}
    internal LocalSceneFile? SceneFile {get;init;}
    internal Catalog? PresetCatalog {get;init;}
    public byte[]? EditingBaseline {get;set;}
    public Stack<byte[]> Undo {get;}=new();
    public Stack<byte[]> Redo {get;}=new();
    internal bool AcceptStoredSnapshot(PresetDocument stored,Catalog catalog)
    {
        if(LoopDraft.HasValue||PanDirty||ScenesDirty||DeviceSlot!=stored.Index||!PresetComparison.EquivalentFunctional(Document,stored,catalog))return false;
        Original=stored.ToBytes();EditingBaseline=stored.ToBytes();return true;
    }
    public bool IsDemo {get;init;}
    public bool DeviceSnapshot {get;init;}
    public int? DeviceSlot {get;init;}
    public bool ScenesDirty {get;private set;}
    public void MarkSceneCaptured()=>ScenesDirty=true;
    internal (uint Original,uint Desired)? LoopDraft {get;private set;}
    internal uint DisplayLoopWord=>LoopDraft?.Desired??Document.RoutingWord(1);
    internal void StageEndpoint(uint desired){
        uint original=LoopDraft?.Original??Document.RoutingWord(1);
        LoopDraft=desired==original?null:(original,desired);
    }
    internal PresetDocument WorkingCopy(){
        var copy=new PresetDocument(Document.ToBytes());
        if(LoopDraft is {} draft)copy.SetRoutingWord(1,draft.Desired);
        return copy;
    }
    internal bool PanDirty {get;set;}
    public void ConfirmSceneStore(){ScenesDirty=false;PanDirty=false;LoopDraft=null;}
    public void DiscardSceneChanges(){ScenesDirty=false;PanDirty=false;LoopDraft=null;}
    public bool Dirty=>LoopDraft.HasValue||PanDirty||ScenesDirty||PresetDirty;
    bool PresetDirty=>Undo.Count==0&&Document.ToBytes().AsSpan().SequenceEqual(DeviceSlot.HasValue?EditingBaseline??Original:Original)?false:DeviceSlot.HasValue?
        !PresetComparison.EquivalentStoredSettings(Document,new PresetDocument(EditingBaseline??Original),SharedCatalog)||Undo.Count>0&&!PresetComparison.EquivalentFunctional(Document,new PresetDocument(EditingBaseline??Original),SharedCatalog):
        !Document.ToBytes().SequenceEqual(Original);
    static Catalog SharedCatalog=>CatalogRuntime.Current;
    public string LibraryName=>DeviceSlot.HasValue?new PresetDocument(Original).Name:Document.Name;
    public override string ToString()=>$"{BankService.Position(DeviceSlot??Document.Index)}   {LibraryName}{(Dirty?DeviceSlot.HasValue?UiText.T("  • en edición"):"  •":"")}";
}

public sealed partial class EditorWindow:Window
{
    static readonly Brush BackgroundBrush=Brush("#171716"),PanelBrush=Brush("#222220"),TextBrush=Brush("#EDECE8"),Muted=Brush("#A5A39D"),Accent=Brush("#C6A16B");
    Catalog catalog=>current?.SceneFile?.Catalog??current?.PresetCatalog??CatalogRuntime.Current;
    readonly List<LibraryEntry> entries=[];
    readonly ListBox library=new();
    readonly TextBox search=new();
    readonly TextBlock title=new(),subtitle=new(),status=new();
    readonly StackPanel chain=new(){Orientation=Orientation.Horizontal};
    readonly StackPanel parameterPanel=new();
    readonly TabControl tabs=new();
    readonly Grid details=new();
    readonly ContentControl presetSummary=new();
    readonly TextBox name=new(),volume=new(),tempo=new();
    LibraryEntry? current;
    int selectedModule=3;
    bool updating;
    LiveEditing? live;
    LibraryEntry? liveEntry;
    bool liveBusy;
    readonly LiveEditCoordinator liveEdits=new();
    PresetDocument? pendingLive {get=>liveEdits.Pending;set=>liveEdits.Pending=value;}
    PresetDocument? desiredLive {get=>liveEdits.Desired;set=>liveEdits.Desired=value;}
    bool livePump=>liveEdits.Running;
    bool polling;
    DateTime nextStoredCheck;
    readonly DevicePollSchedule devicePollSchedule=new();
    bool sliderGesture;
    bool chainGesture;
    bool renderQueued;
    readonly System.Windows.Threading.DispatcherTimer refreshTimer=new(){Interval=TimeSpan.FromMilliseconds(150)};
    readonly Button liveButton=new(){Content=UiText.T("Conectar · edición en vivo")};

    bool autoConnect;
    bool devicePanelOpen;
    DateTime nextConnect;
    public EditorWindow(string[] paths,bool autoConnect=true)
    {
        this.autoConnect=autoConnect;
        Loaded+=async(_,_)=>{if(DemoMode.Enabled)return;if(AppPreferences.ProfileSelectionRequired){status.Text=AppPreferences.LoadWarning??"Select device profile.";UiDialogs.Show(this,status.Text,"Device profile");}else await TryAutoConnect();};
        Title=UiText.T("GP200 Replica · Editor local");Width=1380;Height=930;MinWidth=1080;MinHeight=760;
        Background=BackgroundBrush;Foreground=TextBrush;FontFamily=new FontFamily("Segoe UI");FontSize=14;
        Resources.Add(typeof(Button),ButtonStyle());
        Resources.Add(typeof(TextBox),InputStyle());
        Resources.Add(typeof(ComboBox),ComboStyle());
        Resources.Add(typeof(TabItem),TabStyle());
        var root=BuildModernShell();
        Content=root;
        PreviewKeyDown+=RigShortcuts;
        void ApplyScale(double scale){root.LayoutTransform=new ScaleTransform(scale,scale);Width=Math.Min(1380*scale,SystemParameters.WorkArea.Width);Height=Math.Min(930*scale,SystemParameters.WorkArea.Height);}
        applyInterfaceScale=ApplyScale;
        ApplyScale(AppPreferences.Load().ScalePercent/100.0);
        refreshTimer.Tick+=async(_,_)=>{if(live==null)await TryAutoConnect();else await PollDevice();UpdateModernConnection();await RefreshSceneToolbar();if(renderQueued&&!sliderGesture&&!liveBusy&&!livePump)Render();};refreshTimer.Start();Closed+=(_,_)=>refreshTimer.Stop();
        Closing+=(_,eventArgs)=>{if(liveBusy||loadingLibrary){eventArgs.Cancel=true;return;}if(entries.Any(e=>e.Dirty)&&UiDialogs.Show(this,UiText.T("Hay cambios locales sin exportar. ¿Cerrar?"),UiText.T("Cambios locales"),MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)eventArgs.Cancel=true;};
        foreach(string path in paths)Load(path);
        if(DemoMode.Enabled){ApplyDemoMode();return;}
        RefreshLibrary();if(entries.Count>0){library.SelectedItem=entries[0];status.Text=UiText.T($"{entries.Count} presets abiertos. Los originales se conservan.");}else RenderEmpty();
    }
    static Brush Brush(string color)=>EditorTheme.Brush(color);
    static TextBlock Text(string value,double size=14,FontWeight? weight=null,Brush? brush=null)=>new(){Text=value,FontSize=size,FontWeight=weight??FontWeights.Normal,Foreground=brush??TextBrush,TextWrapping=TextWrapping.Wrap};
    static Style ButtonStyle()
    {
        var style=new Style(typeof(Button));style.Setters.Add(new Setter(Control.BackgroundProperty,Brush("#273647")));style.Setters.Add(new Setter(Control.ForegroundProperty,TextBrush));style.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(0)));style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(15,10,15,10)));style.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(0,0,8,0)));style.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Left));style.Setters.Add(new Setter(Control.CursorProperty,System.Windows.Input.Cursors.Hand));return style;
    }
    static Style InputStyle()
    {
        var style=new Style(typeof(TextBox));style.Setters.Add(new Setter(Control.BackgroundProperty,BackgroundBrush));style.Setters.Add(new Setter(Control.ForegroundProperty,TextBrush));style.Setters.Add(new Setter(Control.BorderBrushProperty,Brush("#354456")));style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(9,7,9,7)));style.Setters.Add(new Setter(Control.FontSizeProperty,14d));return style;
    }
    static Style ComboStyle()
    {
        var style=new Style(typeof(ComboBox));style.Setters.Add(new Setter(Control.ForegroundProperty,Brushes.Black));style.Setters.Add(new Setter(Control.FontSizeProperty,14d));style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8,5,8,5)));return style;
    }
    static Style TabStyle()
    {
        var style=new Style(typeof(TabItem));
        style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(18,12,18,12)));
        style.Setters.Add(new Setter(Control.ForegroundProperty,Muted));
        style.Setters.Add(new Setter(Control.BackgroundProperty,BackgroundBrush));
        var border=new FrameworkElementFactory(typeof(Border));
        border.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
        border.SetBinding(Border.PaddingProperty,new System.Windows.Data.Binding("Padding"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));presenter.SetValue(ContentPresenter.ContentSourceProperty,"Header");border.AppendChild(presenter);
        style.Setters.Add(new Setter(Control.TemplateProperty,new ControlTemplate(typeof(TabItem)){VisualTree=border}));
        var selected=new Trigger{Property=TabItem.IsSelectedProperty,Value=true};selected.Setters.Add(new Setter(Control.BackgroundProperty,PanelBrush));selected.Setters.Add(new Setter(Control.ForegroundProperty,Accent));style.Triggers.Add(selected);return style;
    }
    Button Button(string label,Action action)
    {
        var button=new Button{Content=label};button.Click+=(_,_)=>Guard(action);return button;
    }
    void Guard(Action action)
    {
        try{action();}catch(Exception error){status.Text=error.Message;UiDialogs.Show(this,error.Message,UiText.T("GP200 Replica"),MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    void Open()
    {
        var dialog=new OpenFileDialog{Filter=catalog.IsMx42?"GP-200 presets and Scenes|*.prst;*.gpscene":UiText.Filter("GP-200 preset (*.prst)|*.prst"),Multiselect=true};
        if(dialog.ShowDialog(this)!=true)return;
        var failures=new List<string>();
        foreach(string path in dialog.FileNames){try{Load(path);}catch(Exception e){failures.Add($"{Path.GetFileName(path)}: {e.Message}");}}
        librarySource.SelectedIndex=0;RefreshLibrary();if(entries.Any(e=>!e.DeviceSlot.HasValue&&!e.IsDemo))library.SelectedItem=entries.Last(e=>!e.DeviceSlot.HasValue&&!e.IsDemo);
        status.Text=failures.Count==0?UiText.T($"{entries.Count} presets abiertos. Sin cambios en el equipo."):string.Join(" | ",failures);
    }
    void Load(string path)
    {
        path=Path.GetFullPath(path);if(entries.Any(e=>StringComparer.OrdinalIgnoreCase.Equals(e.Path,path)))return;
        if(Path.GetExtension(path).Equals(".gpscene",StringComparison.OrdinalIgnoreCase))
        {
            var file=new LocalSceneFile(path);
            var document=file.Document;
            entries.Add(new(){Path=path,Original=document.ToBytes(),Document=document,SceneFile=file});
            return;
        }
        byte[] data=File.ReadAllBytes(path);var preset=new PresetDocument(data);
        entries.Add(new(){Path=path,Original=data,Document=preset,PresetCatalog=Catalog.LocalInputCatalog(preset)});
    }
    void OpenSnapshot(PresetDocument document)
    {
        var entry=entries.FirstOrDefault(e=>e.DeviceSlot==document.Index);
        if(entry==null){entry=new LibraryEntry{Path=$"GP-200 · {BankService.Position(document.Index)}",Original=document.ToBytes(),Document=document,DeviceSnapshot=true,DeviceSlot=document.Index};entries.Add(entry);}else entry.Document=document;
        if(librarySource.Items.Count>0)librarySource.SelectedIndex=1;
        entry.EditingBaseline??=document.ToBytes();current=entry;RefreshLibrary();library.SelectedItem=entry;Render();
    }
    void OpenDevicePanel(Func<Window> create)
    {
        if(liveBusy||livePump||polling||sceneStatusPolling)throw new InvalidOperationException(UiText.T("Espera a que se confirme la edición pendiente."));
        live=null;liveEntry=null;liveButton.Content=UiText.T("Conectar · edición en vivo");Title=UiText.T("GP200 Replica · Editor local");
        bool patchRequested=false;
        bool previousPanelOpen=devicePanelOpen;
        devicePanelOpen=true;try{var window=create();if(window is SettingsWindow settings){settings.PatchSettingsRequested+=()=>patchRequested=true;}if(window is SnapToneImportWindow snap)snap.CatalogRead+=catalog.UpdateSnapToneNames;window.Owner=this;window.ShowDialog();}finally{devicePanelOpen=previousPanelOpen;}ApplyDemoMode();Render();
        if(patchRequested)_=OpenPatchAfterSettings();else if(autoConnect)_=TryAutoConnect();
    }
    internal static string MissingFx(LibraryEntry entry,Catalog catalog)
    {
        if(entry.DeviceSlot==null||!catalog.IsMx42)return "";
        var stored=new PresetDocument(entry.Original);
        var missing=Enumerable.Range(0,11).Where(i=>
        {
            uint code=stored.GetEffect(i).Code;
            return code>>24==0xeb&&code!=entry.Document.GetEffect(i).Code&&catalog.Fx.ByCode(code)==null;
        });
        return string.Join(", ",missing.Select(i=>(i+1).ToString("00")));
    }
    bool ConfirmFxReplacement(LibraryEntry entry)
    {
        string slots=MissingFx(entry,CatalogRuntime.Current);
        if(slots.Length==0)return true;
        string message=UiText.Language=="es"?
            $"Falta el efecto FX Lab guardado en el bloque {slots}. Guardar ahora sustituirá su referencia por el contenido actual y puede perder las escenas anteriores. ¿Continuar?":
            $"The saved FX Lab effect is unavailable in block {slots}. Saving now replaces its reference with the current block and may discard previous Scenes. Continue?";
        return MessageBox.Show(this,message,"FX Lab",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
    async Task SaveDevice(int? destination=null)
    {
        var entry=current;
        if(DemoMode.Enabled){
            if(entry?.IsDemo==true){entry.Original=entry.Document.ToBytes();RefreshLibrary();Render();status.Text="Demo preset saved for this session. Export to keep a PRST file.";}
            else status.Text="Demo Mode: use Export to save local presets.";
            return;
        }
        if(liveBusy||livePump){status.Text=UiText.T("Espera a que termine la edición pendiente.");return;}
        if(live==null||entry==null||entry!=liveEntry){status.Text=UiText.T("Conecta primero la edición en vivo del preset activo. Para importar una copia local usa Importar.");return;}
        liveBusy=true;IsEnabled=false;
        try
        {
            int target=destination??entry.Document.Index;
            if(target==entry.DeviceSlot&&!ConfirmFxReplacement(entry))return;
            bool nativeStore=catalog.IsMx42&&target==entry.DeviceSlot&&entry.LoopDraft==null;
            var service=new BankService();var saved=await service.SaveActiveAsync(target,entry.DeviceSlot,entry.LoopDraft);
            if(target==entry.Document.Index)
            {entry.ConfirmSceneStore();entry.Original=saved.ToBytes();entry.EditingBaseline=saved.ToBytes();entry.Document=saved;live?.AcceptSnapshot(saved);}
            else
            {
                var stored=entries.FirstOrDefault(e=>e.DeviceSlot==target);
                if(stored==null){stored=new LibraryEntry{Path=$"GP-200 · {BankService.Position(target)}",Original=saved.ToBytes(),Document=saved,DeviceSnapshot=true,DeviceSlot=target};entries.Add(stored);}
                stored.Original=saved.ToBytes();stored.EditingBaseline=saved.ToBytes();stored.Document=saved;stored.Undo.Clear();stored.Redo.Clear();stored.ConfirmSceneStore();
            }
            RefreshLibrary();Render();
            string result=nativeStore
                ?(UiText.Language=="es"?"PRST verificado. Persistencia de Scenes sin verificar hasta recargar. ":"PRST verified. Scene persistence unverified without reload. ")
                :UiText.T("Guardado y verificado en GP-200. ");
            status.Text=result+BankService.Position(target)+UiText.T(". Copia anterior: ")+service.LastBackupDirectory;
        }
        catch(Exception error){status.Text=error.Message;UiDialogs.Show(this,error.Message,UiText.T("Guardar GP-200"));}
        finally{liveBusy=false;IsEnabled=true;}
    }
    async Task PollDevice()
    {
        if(polling||sceneStatusPolling||liveBusy||livePump||loadingLibrary||sliderGesture||chainGesture||devicePanelOpen||live==null||liveEntry==null||!devicePollSchedule.Due(DateTime.UtcNow))return;
        polling=true;bool changed=false;var session=live;var entry=liveEntry;
        try
        {
            var actual=await session.ReadCurrentAsync();
            BranchPan? pan=null;
            if(ChainRouting.Enabled(actual.FxLoopMode)&&Mx42Integration.Supports(Mx42Capability.BranchPan)){
                pan=await session.ReadBranchPanAsync();
                if(pan!=null&&pan.Slot!=actual.Index)return;
            }
            if(live!=session||liveEntry!=entry||liveBusy||livePump||pendingLive!=null||sliderGesture)return;
            bool panChanged=pan!=branchPan||panSession!=session;
            branchPan=pan;panSession=session;
            session.AcceptSnapshot(actual);lastPolledSnapshotUtc=DateTime.UtcNow;
            if(entry.Document.Index!=actual.Index||!PresetComparison.EquivalentFunctional(actual,entry.Document,catalog))
            {
                changed=true;
                session.AcceptSnapshot(actual);
                if(entry.Document.Index!=actual.Index)
                {
                    if(entry.Dirty)
                    {
                        string backup=Path.Combine(AppPaths.Backups,"departed-working");Directory.CreateDirectory(backup);
                        File.WriteAllBytes(Path.Combine(backup,$"{BankService.Position(entry.Document.Index)}-{DateTime.UtcNow:yyyyMMdd-HHmmssfff}.prst"),entry.WorkingCopy().ToBytes());
                    }
                    entry.DiscardSceneChanges();entry.Document=new PresetDocument(entry.Original);entry.EditingBaseline=null;entry.Undo.Clear();entry.Redo.Clear();
                    OpenSnapshot(actual);liveEntry=current;liveEntry!.Undo.Clear();liveEntry.Redo.Clear();Render();
                }
                else{entry.Document=actual;RefreshLibrary();if(current==entry)Render();}
                status.Text=UiText.T("GP-200 · Estado actualizado desde la pedalera.");
            }
            else if(panChanged&&current==entry)RenderChainControls();
            // A physical STORE does not change the active sound, so comparing
            // active snapshots alone can never acknowledge that save.
            if(live==session&&liveEntry==entry&&entry.Dirty&&DateTime.UtcNow>=nextStoredCheck)
            {
                nextStoredCheck=DateTime.UtcNow.AddSeconds(2);
                PresetDocument stored;
                await DeviceMidi.OperationGate.WaitAsync();
                try{stored=await new BankService().ReadAsync(entry.Document.Index);}
                finally{DeviceMidi.OperationGate.Release();}
                if(live==session&&liveEntry==entry&&!liveBusy&&!livePump&&pendingLive==null&&
                    entry.AcceptStoredSnapshot(stored,CatalogRuntime.Current))
                {
                    RefreshLibrary();if(current==entry)Render();
                    status.Text=UiText.T("Guardado y verificado en GP-200.");
                }
                else if(live==session&&liveEntry==entry&&entry.ScenesDirty&&
                    PresetComparison.EquivalentFunctional(entry.Document,stored,catalog))
                    status.Text=UiText.T("PRST guardado; persistencia de Scenes sin verificar. La captura sigue pendiente.");
            }
        }
        catch(Exception error){if(live==session){DeviceSession.Current.Reset();live=null;liveEntry=null;liveButton.Content=UiText.T("Conectar · edición en vivo");Title=UiText.T("GP200 Replica · Editor local");status.Text=UiText.T("Conexión interrumpida: ")+error.Message;}}
        finally{devicePollSchedule.Complete(DateTime.UtcNow,changed);polling=false;}
    }
    void RefreshLibrary()
    {
        if(pressedDevicePreset!=null)return;
        updating=true;
        try
        {
            var rows=VisibleEntries().ToList();foreach(var row in rows)row.RefreshDisplayLabel();
            rows=rows.Where(e=>e.DisplayLabel.Contains(search.Text,StringComparison.OrdinalIgnoreCase)).ToList();
            library.DisplayMemberPath=nameof(LibraryEntry.DisplayLabel);
            if(library.ItemsSource is not List<LibraryEntry> old||!old.SequenceEqual(rows))library.ItemsSource=rows;
            if(current!=null&&library.Items.Contains(current))library.SelectedItem=current;
        }
        finally{updating=false;}
    }
    void SelectEntry(){if(updating)return;var selected=library.SelectedItem as LibraryEntry;if(selected==null)return;if(selected.DeviceSlot.HasValue)return;current=selected;Render();}
    void RenderEmpty(){title.Text=UiText.T("Un espacio para tu sonido");subtitle.Text=UiText.T("Abre tus presets para explorar bloques, parámetros y asignaciones.");tabs.Items.Clear();chain.Children.Clear();algorithmHost.Children.Clear();patchOverview.Children.Clear();presetSummary.Visibility=Visibility.Collapsed;metadataHost.Visibility=Visibility.Collapsed;RenderChainControls();}
    void Render()
    {
        if(chainGesture){renderQueued=true;return;}
        if(current==null)return;renderQueued=false;presetSummary.Visibility=Visibility.Visible;metadataHost.Visibility=Visibility.Visible;
        int tab=tabs.SelectedIndex;var doc=current.Document;title.Text=doc.Name+(current.Dirty?"  •":"");
        subtitle.Text=UiText.T($"{(current.IsDemo?"DEMO · ":current==liveEntry&&live!=null?UiText.T("EN VIVO · "):"LOCAL · ")}{doc.Index/4+1:00}-{(char)('A'+doc.Index%4)}    ·    {doc.Tempo} BPM    ·    {Path.GetFileName(current.Path)}");
        if(current==liveEntry&&live!=null&&MissingFx(current,catalog) is {Length:>0} slots)
            subtitle.Text+=UiText.Language=="es"?$"  ·  Falta FX Lab en {slots}":$"  ·  Missing FX Lab in {slots}";
        chain.Children.Clear();
        double available=rigChainViewport is {ActualWidth:>0} viewport?viewport.ActualWidth:Math.Max(780,details.ActualWidth-36);
        double blockWidth=Math.Max(56,(available-12*16-4)/11);
        int chainPosition=0;
        bool parallel=catalog.IsMx42&&ChainRouting.Enabled(doc.FxLoopMode);
        if(parallel)chain.Children.Add(BuildParallelChain(doc,available));
        foreach(byte module in parallel?Array.Empty<byte>():doc.Chain)
        {
            AddGap(chainPosition++);
            if(module>=11){chain.Children.Add(Text(UiText.T($"Módulo {module}")));continue;}
            var effect=doc.GetEffect(module);var algorithm=catalog.Find(module,effect.Code);
            var color=RigBlockColor(module);var text=new StackPanel();
            text.Children.Add(new Border{Height=3,Background=effect.Enabled?color:Muted,CornerRadius=new CornerRadius(2),Margin=new Thickness(3,0,3,3)});
            var icon=ChainVisual(doc,module,48);
            if(icon!=null){icon.HorizontalAlignment=HorizontalAlignment.Stretch;icon.Width=blockWidth-10;icon.Margin=new Thickness(0);icon.Opacity=effect.Enabled?1:0.48;text.Children.Add(icon);}else text.Children.Add(Text(EffectLabel(doc,module),12,FontWeights.Bold,effect.Enabled?Accent:Muted));
            var button=new Button{Content=text,Width=blockWidth,Height=66,Margin=new Thickness(0),Background=module==selectedModule?Brush("#4A3C2B"):Brush("#272725"),BorderBrush=module==selectedModule?Accent:Brush("#44423E"),Padding=new Thickness(2)};
            button.ToolTip=UiText.T($"{EffectLabel(doc,module)} · {algorithm?.Name}\nArrastra el bloque a otra posición.");
            button.AllowDrop=true;Point? dragStart=null;
            button.LostMouseCapture+=(_,_)=>dragStart=null;
            button.PreviewMouseLeftButtonUp+=(_,_)=>dragStart=null;
            button.PreviewMouseLeftButtonDown+=(_,args)=>dragStart=args.GetPosition(button);
            button.PreviewMouseMove+=(_,args)=>
            {
                if(dragStart is not Point origin||args.LeftButton!=System.Windows.Input.MouseButtonState.Pressed)return;
                var point=args.GetPosition(button);if(Math.Abs(point.X-origin.X)+Math.Abs(point.Y-origin.Y)<8)return;
                dragStart=null;
                StartChainDrag(button,new DataObject("GP200.Module",module));
            };
            int blockPosition=chainPosition-1;
            ConfigureChainDrop(button,args=>blockPosition+(args.GetPosition(button).X>button.ActualWidth/2?1:0));
            button.Click+=(_,_)=>{selectedModule=module;algorithmFilter="";Render();tabs.SelectedIndex=0;if(rigInspector!=null)rigInspector.SelectedIndex=0;};
            var block=new StackPanel{Tag=$"chain-module-{module}",Width=blockWidth,VerticalAlignment=VerticalAlignment.Center};var bypass=new CheckBox{Style=(Style)Resources["ChainToggle"],Content=EffectLabel(doc,module),IsChecked=algorithm?.IsNone==true?false:effect.Enabled,IsEnabled=algorithm?.IsNone!=true,Foreground=TextBrush,Margin=new Thickness(2,1,0,3)};
            if(catalog.IsMx42&&ChainRouting.Enabled(doc.FxLoopMode)){string group=blockPosition<doc.RoutingRaw[0]?"IN":blockPosition<ChainRouting.Boundary(doc)?"A":blockPosition<doc.RoutingRaw[1]?"B":"OUT";block.Children.Add(Text(group,10,FontWeights.Bold,group=="A"?Accent:group=="B"?Brush("#BD9EFF"):Muted));}
            bypass.Click+=(_,_)=>Guard(()=>Edit(d=>{var e=d.GetEffect(module);d.SetEffect(module,bypass.IsChecked==true,e.Parameters);}));block.Children.Add(bypass);block.Children.Add(button);
            var modelText=new FrameworkElementFactory(typeof(TextBlock));
            modelText.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Name"));
            modelText.SetValue(TextBlock.TextWrappingProperty,TextWrapping.NoWrap);
            modelText.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
            var choices=new ComboBox{Tag=$"chain-model-{module}",ItemsSource=catalog.ForEffect(module,effect.Code),ItemTemplate=new DataTemplate{VisualTree=modelText},SelectedValuePath=nameof(AlgorithmInfo.Code),SelectedValue=effect.Code,Width=blockWidth,MinHeight=26,Margin=new Thickness(0,3,0,0),ToolTip=algorithm?.Name};
            choices.SelectionChanged+=(_,_)=>{if(ReferenceEquals(block.Parent,chain)&&choices.SelectedItem is AlgorithmInfo choice&&current!=null){selectedModule=module;algorithmFilter="";var editable=current==liveEntry&&desiredLive!=null?desiredLive:current.Document;if(editable.GetEffect(module).Code!=choice.Code)Guard(()=>Edit(d=>d.SetAlgorithm(module,choice)));if(!sliderGesture)Render();else renderQueued=true;}};block.Children.Add(choices);chain.Children.Add(block);
        }
        if(!parallel)AddGap(chainPosition);
        void AddGap(int position)
        {
            var gap=new StackPanel{Tag=$"chain-gap-{position}",MinWidth=0,MinHeight=74,VerticalAlignment=VerticalAlignment.Center,Background=Brushes.Transparent,AllowDrop=true};
            foreach(bool returnNode in new[]{false,true})
                if(doc.RoutingRaw[returnNode?1:0]==position)
                {
                    var node=new ChainEndpointHandle(returnNode,22,source=>StartChainDrag(source,new DataObject("GP200.Loop",returnNode)));
                    gap.Children.Add(node);
                }
            if(catalog.IsMx42&&ChainRouting.Enabled(doc.FxLoopMode)&&ChainRouting.Boundary(doc)==position)
            {
                var split=new Border{Tag="chain-split",Width=18,Height=22,CornerRadius=new CornerRadius(5),Background=Brush("#137F77"),Cursor=System.Windows.Input.Cursors.SizeAll,Child=new TextBlock{Text="◆",Foreground=TextBrush,HorizontalAlignment=HorizontalAlignment.Center},ToolTip="Split A/B · drag between Send and Return"};Point start=default;
                split.PreviewMouseLeftButtonDown+=(_,e)=>start=e.GetPosition(split);split.MouseMove+=(_,e)=>{if(e.LeftButton==System.Windows.Input.MouseButtonState.Pressed&&(e.GetPosition(split)-start).Length>5)StartChainDrag(split,new DataObject("GP200.Split",true));};gap.Children.Add(split);
            }
            if(gap.Children.Count==0)gap.Children.Add(new Border{Height=2,HorizontalAlignment=HorizontalAlignment.Stretch,Background=Brush("#66625A"),CornerRadius=new CornerRadius(1),Margin=new Thickness(0,35,0,0)});
            ConfigureChainDrop(gap,_=>position);chain.Children.Add(gap);
        }
        ResizeChain(available);
        UpdateModernConnection();
        tabs.Items.Clear();AddTab(UiText.T("Bloque"),EffectPanel());
        tabs.SelectedIndex=tab>=0&&tab<tabs.Items.Count?tab:0;
        RenderWorkspacePanels();
        RenderChainControls();
    }
    static Brush RigBlockColor(int module)=>Brush(module switch
    {
        0=>"#8D9C7E",1=>"#8D9C7E",2=>"#B77E67",3=>"#BB9963",4=>"#90958A",
        5=>"#BB9963",6=>"#8D9C7E",7=>"#8586A0",8=>"#708E9D",9=>"#708E9D",
        _=>"#98978F"
    });
    void AddTab(string title,UIElement content)=>tabs.Items.Add(new TabItem{Header=UiText.T(title),Content=new Border{Child=content,Padding=new Thickness(10)}});
    StackPanel Section(string title,string description)
    {
        var p=new StackPanel();p.Children.Add(Text(title,22,FontWeights.SemiBold));var descriptionLabel=Text(description,13,FontWeights.Normal,Muted);descriptionLabel.Margin=new Thickness(0,7,0,22);p.Children.Add(descriptionLabel);return p;
    }
    void Labelled(StackPanel host,string label,Control control)
    {
        var row=new Grid{Margin=new Thickness(0,0,0,14)};row.ColumnDefinitions.Add(new(){Width=new GridLength(175)});row.ColumnDefinitions.Add(new(){Width=new GridLength(260)});
        var title=Text(label);title.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(title);Grid.SetColumn(control,1);row.Children.Add(control);host.Children.Add(row);
    }
    UIElement General()
    {
        var doc=current!.Document;var p=Section(UiText.T("Tu preset"),current==liveEntry&&live!=null?UiText.T("Edición en tiempo real del preset activo. Guardar en GP-200 conserva los cambios en esta posición."):UiText.T("Edita una copia local. Exporta el resultado a un archivo nuevo cuando quieras conservarlo."));
        var n=new TextBox{Text=doc.Name,MaxLength=16,Tag="preset-name"};var v=new TextBox{Text=doc.Volume.ToString()};var t=new TextBox{Text=doc.Tempo.ToString()};
        Labelled(p,UiText.T("Nombre"),n);Labelled(p,UiText.T("Volumen · 0–100"),v);Labelled(p,"Tempo · BPM",t);
        var volumeSlider=new Slider{Minimum=0,Maximum=100,Value=doc.Volume,TickFrequency=1,IsSnapToTickEnabled=true,Width=260,HorizontalAlignment=HorizontalAlignment.Left};
        AddDelayedSlider(volumeSlider,value=>Edit(d=>d.SetGeneral(d.Name,(int)value,d.Tempo)));Labelled(p,UiText.T("Volumen en tiempo real"),volumeSlider);
        var tempoSlider=new Slider{Minimum=40,Maximum=250,Value=doc.Tempo,TickFrequency=1,IsSnapToTickEnabled=true,Width=260,HorizontalAlignment=HorizontalAlignment.Left};
        AddDelayedSlider(tempoSlider,value=>Edit(d=>d.SetGeneral(d.Name,d.Volume,(int)value)));Labelled(p,UiText.T("Tempo en tiempo real"),tempoSlider);
        var panSlider=new Slider{Minimum=-100,Maximum=100,Value=doc.Pan,TickFrequency=1,IsSnapToTickEnabled=true,Width=260,HorizontalAlignment=HorizontalAlignment.Left};
        AddDelayedSlider(panSlider,value=>Edit(d=>d.SetPatchOptions(pan:(int)value)));Labelled(p,UiText.T("Pan · −100…100"),panSlider);
        var apply=Button(current==liveEntry&&live!=null?UiText.T("Aplicar a GP-200"):UiText.T("Aplicar al archivo local"),()=>Edit(d=>d.SetGeneral(n.Text,int.Parse(v.Text),int.Parse(t.Text))));apply.Tag="apply-general";p.Children.Add(apply);apply.Visibility=Visibility.Collapsed;
        AutoText(n,()=>Edit(d=>d.SetGeneral(n.Text,d.Volume,d.Tempo)));
        AutoText(v,()=>Edit(d=>d.SetGeneral(d.Name,int.Parse(v.Text),d.Tempo)));
        AutoText(t,()=>Edit(d=>d.SetGeneral(d.Name,d.Volume,int.Parse(t.Text))));
        var metadata=new StackPanel{Margin=new Thickness(0,28,0,0)};
        var author=new TextBox{Text=doc.Author,MaxLength=16};var notes=new TextBox{Text=doc.Notes,MaxLength=40};
        Labelled(metadata,UiText.T("Autor"),author);Labelled(metadata,UiText.T("Notas"),notes);
        AutoText(author,()=>Edit(d=>d.SetMetadata(author.Text,d.Notes)));AutoText(notes,()=>Edit(d=>d.SetMetadata(d.Author,notes.Text)));p.Children.Add(metadata);
        var style=new ComboBox{ItemsSource=Enumerable.Range(0,20).Select(i=>UiText.T($"Tipo {i+1:00}")).ToArray(),SelectedIndex=doc.PatchStyle};Labelled(metadata,UiText.T("Tipo de preset"),style);
        style.SelectionChanged+=(_,_)=>Guard(()=>Edit(d=>d.SetPatchStyle(style.SelectedIndex)));
        var move=new StackPanel{Margin=new Thickness(0,30,0,0)};move.Children.Add(Text(UiText.T("Orden de bloques"),18,FontWeights.SemiBold));
        var hint=Text(UiText.T("Arrastra un bloque en la cadena superior hasta otro bloque o hueco. También puedes seleccionarlo y usar estas flechas."),13,FontWeights.Normal,Muted);hint.Margin=new Thickness(0,8,0,14);move.Children.Add(hint);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal};buttons.Children.Add(Button(UiText.T("← Mover bloque"),()=>Move(-1)));buttons.Children.Add(Button(UiText.T("Mover bloque →"),()=>Move(1)));move.Children.Add(buttons);p.Children.Add(move);
        var loop=new StackPanel{Margin=new Thickness(0,28,0,0)};loop.Children.Add(Text(UiText.T("Nodos de FX loop"),18,FontWeights.SemiBold));
        var send=new TextBox{Text=doc.RoutingRaw[0].ToString()};var ret=new TextBox{Text=doc.RoutingRaw[1].ToString()};
        Labelled(loop,UiText.T("Send · hueco 0–11"),send);Labelled(loop,UiText.T("Return · hueco 0–11"),ret);
        var loopButtons=new StackPanel{Orientation=Orientation.Horizontal};loopButtons.Children.Add(Button(UiText.T("Mover send"),()=>Edit(d=>d.SetLoopNode(false,int.Parse(send.Text)))));loopButtons.Children.Add(Button(UiText.T("Mover return"),()=>Edit(d=>d.SetLoopNode(true,int.Parse(ret.Text)))));loopButtons.Visibility=Visibility.Collapsed;loop.Children.Add(loopButtons);AutoText(send,()=>Edit(d=>d.SetLoopNode(false,int.Parse(send.Text))));AutoText(ret,()=>Edit(d=>d.SetLoopNode(true,int.Parse(ret.Text))));
        var sendLevel=new TextBox{Text=doc.FxSendLevel.ToString()};var returnLevel=new TextBox{Text=doc.FxReturnLevel.ToString()};
        var mode=new ComboBox{ItemsSource=new[]{"Parallel","Series"},SelectedIndex=doc.FxLoopMode};
        Labelled(loop,"Send Level · 0–100",sendLevel);Labelled(loop,"Return Level · 0–100",returnLevel);Labelled(loop,UiText.T("FX loop · modo"),mode);
        AutoText(sendLevel,()=>Edit(d=>d.SetPatchOptions(sendLevel:int.Parse(sendLevel.Text))));AutoText(returnLevel,()=>Edit(d=>d.SetPatchOptions(returnLevel:int.Parse(returnLevel.Text))));mode.SelectionChanged+=(_,_)=>Guard(()=>Edit(d=>d.SetPatchOptions(loopMode:mode.SelectedIndex)));
        p.Children.Add(loop);return p;
    }
    void Move(int direction)
    {
        byte[] order=current!.Document.Chain;int position=Array.IndexOf(order,(byte)selectedModule),target=position+direction;
        if(position<0||target<0||target>=order.Length)return;(order[position],order[target])=(order[target],order[position]);Edit(d=>d.SetChain(order));
    }
    UIElement EffectPanel()
    {
        var effect=current!.Document.GetEffect(selectedModule);var algorithm=catalog.Find(selectedModule,effect.Code);
        // A centered product stage pairs the actual Valeton artwork with
        // its controls. The stage shrinks as the viewport gets smaller.
        var p=new Grid();p.RowDefinitions.Add(new(){Height=GridLength.Auto});p.RowDefinitions.Add(new());
        var header=new Grid{Margin=new Thickness(6,2,6,4)};
        header.ColumnDefinitions.Add(new());header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        var identity=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
        identity.Children.Add(Text(EffectLabel(current.Document,selectedModule)+(algorithm?.IsFxLab==true?"  /  FX LAB":""),11,FontWeights.SemiBold,Muted));
        var heading=Text(algorithm?.Name??UiText.T("Algoritmo desconocido"),22,FontWeights.SemiBold);
        heading.TextWrapping=TextWrapping.NoWrap;heading.TextTrimming=TextTrimming.CharacterEllipsis;heading.ToolTip=heading.Text;identity.Children.Add(heading);
        if(catalog.IsMx42&&algorithm?.ParametersKnown!=true)identity.Children.Add(Text("Parameter metadata unavailable. Check Device profile or installed FX Lab.",11,FontWeights.Normal,Muted));
        if(algorithm?.IsNone==true)identity.Children.Add(Text("Choose a model to add this block.",11,FontWeights.Normal,Muted));
        header.Children.Add(identity);
        int module=selectedModule;
        if(algorithm?.IsNone!=true)
        {
            var power=new CheckBox{Content=effect.Enabled?"Active":"Bypassed",Style=(Style)FindResource("ChainToggle"),FontSize=12,IsChecked=effect.Enabled,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)};
            power.Click+=(_,_)=>Guard(()=>Edit(d=>{var active=d.GetEffect(module);d.SetEffect(module,power.IsChecked==true,active.Parameters);}));
            Grid.SetColumn(power,1);header.Children.Add(power);
        }
        p.Children.Add(header);
        var stage=new Grid{Margin=new Thickness(2,2,2,2)};
        var stageContent=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        stage.Children.Add(stageContent);Grid.SetRow(stage,1);p.Children.Add(stage);
        FrameworkElement? artwork=algorithm?.IsNone==true?null:
            (algorithm!=null?EffectArtwork.Load(EffectArtwork.EffectPath(algorithm),260):null)
            ??EffectArtwork.Load(EffectArtwork.ChainPath(EffectIcon(current.Document,module),effect.Enabled,true),160);
        if(artwork!=null)
        {
            artwork.Width=340;artwork.Height=150;artwork.HorizontalAlignment=HorizontalAlignment.Center;
            artwork.Margin=new Thickness(0,0,0,9);artwork.ToolTip=algorithm?.Name;
            if(artwork is Image image)image.Stretch=Stretch.Uniform;
            else if(artwork is TextBlock placeholder){placeholder.TextAlignment=TextAlignment.Center;placeholder.VerticalAlignment=VerticalAlignment.Center;}
            stageContent.Children.Add(artwork);
        }
        var inputs=new TextBox[15];
        var visible=new System.Windows.Controls.Primitives.UniformGrid{Columns=4,HorizontalAlignment=HorizontalAlignment.Center};
        stageContent.Children.Add(visible);
        void FitStage()
        {
            double w=stage.ActualWidth,h=stage.ActualHeight;
            if(w<=0||h<=0)return;
            int count=visible.Children.Count;
            int limit=Math.Clamp((int)(w/76),1,8);
            int targetRows=count<=6?1:count<=12?2:3;
            int columns=count==0?1:Math.Clamp((count+targetRows-1)/targetRows,1,Math.Min(count,limit));
            int roomRows=Math.Max(1,(int)((h-Math.Min(100,h*.35))/88));
            if(count>0)columns=Math.Clamp(Math.Max(columns,(count+roomRows-1)/roomRows),1,Math.Min(count,limit));
            int rows=count==0?0:(count+columns-1)/columns;
            double gap=artwork!=null&&count>0?9:0;
            double hero=artwork==null?0:Math.Min(250,Math.Min(h*.55,Math.Max(0,h-rows*90-gap)));
            if(artwork!=null&&count==0)hero=Math.Min(300,h);
            if(hero<24){hero=0;gap=0;}
            double controls=Math.Max(0,Math.Min(rows*112.0,h-hero-gap));
            if(artwork!=null)
            {
                artwork.Width=Math.Max(0,Math.Min(550,w-10));artwork.Height=hero;
                artwork.Margin=new Thickness(0,0,0,gap);
            }
            visible.Columns=columns;
            visible.Width=Math.Max(0,Math.Min(w,columns*116.0));visible.Height=controls;
        }
        stage.SizeChanged+=(_,_)=>FitStage();stage.Loaded+=(_,_)=>FitStage();
        // Render in display order while indexing values and edits by physical word.
        foreach(int i in algorithm is {FamilyId:11,Parameters.Count:5} or {IsPeq:true} or {FamilyId:8,Ordinal:8,IsNone:false}
            ? algorithm.Parameters.Select(p=>p.Slot).Union(Enumerable.Range(0,15))
            : Enumerable.Range(0,15))
        {
            var parameter=algorithm?.Parameters.FirstOrDefault(x=>x.Slot==i);
            inputs[i]=new TextBox{Text=parameter?.EditText(effect.Parameters[i])??effect.Parameters[i].ToString("R",CultureInfo.InvariantCulture),Tag=$"parameter-{i}",ToolTip=parameter==null?UiText.T("Parámetro conservado sin etiqueta"):UiText.T($"{parameter.Kind} · rango visual: {parameter.Range} {parameter.Unit}")};
            if(parameter==null)continue; // Preserve unknown values in the document without exposing internal controls.
            var card=new Grid{Margin=new Thickness(3,2,3,3),IsEnabled=!(catalog.IsMx42&&current==liveEntry&&live!=null&&module==10&&i==12&&!Mx42Integration.Supports(Mx42Capability.SlotElevenParameter12))};
            card.RowDefinitions.Add(new(){Height=GridLength.Auto});card.RowDefinitions.Add(new());card.RowDefinitions.Add(new(){Height=GridLength.Auto});
            var label=Text(parameter.Name,12,FontWeights.Normal,TextBrush);label.TextAlignment=TextAlignment.Center;label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;label.ToolTip=parameter.Name;label.Margin=new Thickness(0,0,0,1);card.Children.Add(label);
            int slot=i;
            card.ToolTip=card.IsEnabled?"Double-click to restore the default value.":"MX42 legacy USB receiver reserves this word in slot 11. Read-only control.";
            card.PreviewMouseLeftButtonDown+=(_,args)=>
            {
                if(args.ClickCount!=2)return;
                args.Handled=true;
                Guard(()=>Edit(d=>
                {
                    var active=d.GetEffect(module);
                    float value=!parameter.Power&&parameter.Bind>=0&&parameter.Bind<15&&active.Parameters[parameter.Bind]>0?4:Catalog.DefaultValue(parameter.Default);
                    d.SetParameter(module,slot,value,catalog);
                }));
            };
            if(parameter.Kind=="Switch")
            {
                var toggle=new CheckBox{Content=effect.Parameters[i]>0?"On":"Off",Style=(Style)FindResource("ChainToggle"),IsChecked=effect.Parameters[i]>0,Foreground=TextBrush,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};Grid.SetRow(toggle,1);
                toggle.Click+=(_,_)=>Guard(()=>Edit(d=>d.SetParameter(module,slot,toggle.IsChecked==true?1:0,catalog)));card.Children.Add(toggle);
            }
            else if(parameter.Kind=="Combox"&&parameter.Menus.Count>0)
            {
                var menu=new ComboBox{ItemsSource=parameter.Menus,DisplayMemberPath="Name",SelectedItem=parameter.Menus.FirstOrDefault(m=>m.Value==effect.Parameters[slot]),Margin=new Thickness(1,0,1,0),VerticalAlignment=VerticalAlignment.Center};Grid.SetRow(menu,1);
                menu.SelectionChanged+=(_,_)=>{if(menu.SelectedItem is ParameterMenu choice)Guard(()=>Edit(d=>d.SetParameter(module,slot,choice.Value,catalog)));};card.Children.Add(menu);
                if(algorithm is {FamilyId:8}&&algorithm.StereoSlot==slot)
                {
                    menu.ToolTip=UiText.Language=="es"?
                        "L usa la entrada izquierda. L+R usa la media de ambas entradas para generar las repeticiones.":
                        "L uses the left input. L+R averages both inputs to feed the repeats.";
                    visible.Children.Add(card);
                    continue;
                }
            }
            else
            {
                var (low,high)=parameter.Bounds(effect);
                if(float.IsFinite(effect.Parameters[i])&&high>low&&effect.Parameters[i]>=low&&effect.Parameters[i]<=high)
                {
                    double step=parameter.Bind>=0&&parameter.Bind<15&&effect.Parameters[parameter.Bind]>0?1:Math.Max(parameter.Number("step",1),.0001f);
                    var slider=new RotaryKnob{Tag=$"knob-{module}-{slot}",Minimum=low,Maximum=high,Value=effect.Parameters[i],TickFrequency=step,PeqWord=parameter.IsPeq?slot:null,IsSnapToTickEnabled=true,Margin=new Thickness(0),Width=double.NaN,Height=double.NaN,MaxWidth=76,MaxHeight=76,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch,ToolTip=parameter.Name+" · "+UiText.T("Arrastra verticalmente o usa la rueda; también puedes escribir el valor.")};
                    slider.ValueChanged+=(_,args)=>inputs[slot].Text=parameter.EditText((float)args.NewValue);
                    AddDelayedSlider(slider,value=>Edit(d=>d.SetParameter(module,slot,(float)value,catalog)));Grid.SetRow(slider,1);card.Children.Add(slider);
                }
            }
            inputs[i].Width=double.NaN;inputs[i].MaxWidth=76;inputs[i].MinWidth=42;inputs[i].Height=24;inputs[i].Padding=new Thickness(3,1,3,1);inputs[i].FontSize=11;inputs[i].VerticalContentAlignment=VerticalAlignment.Center;inputs[i].HorizontalAlignment=HorizontalAlignment.Center;inputs[i].TextAlignment=TextAlignment.Center;
            AutoText(inputs[i],()=>Edit(d=>{
                string text=inputs[slot].Text.Trim();
                if(parameter.IsPeq&&text==parameter.EditText(effect.Parameters[slot]))return;
                float value=parameter.IsPeq&&slot is 0 or 13&&text.Equals("OFF",StringComparison.OrdinalIgnoreCase)
                    ?(slot==0?19:20001):ParseNumber(text);
                d.SetParameter(module,slot,value,catalog);
            }));Grid.SetRow(inputs[i],2);card.Children.Add(inputs[i]);
            if(parameter.Kind=="Switch")inputs[i].Visibility=Visibility.Collapsed;
            if(!parameter.IsPeq)inputs[i].KeyDown+=(_,args)=>{if(args.Key==System.Windows.Input.Key.Enter)Guard(()=>Edit(d=>d.SetParameter(module,slot,ParseNumber(inputs[slot].Text),catalog)));};
            visible.Children.Add(card);
        }
        var applyParameters=Button(UiText.T("Aplicar parámetros"),()=>{var values=inputs.Select(x=>ParseNumber(x.Text)).ToArray();Edit(d=>d.SetEffect(selectedModule,d.GetEffect(selectedModule).Enabled,values));});applyParameters.Tag="apply-parameters";applyParameters.Visibility=Visibility.Collapsed;p.Children.Add(applyParameters);
        return p;
    }
    void AutoText(TextBox box,Action commit,bool reusable=false,Func<bool>? suppress=null)
    {
        // Text commits on Enter or leaving the field; sliders and choices send
        // immediately. Never send an incomplete number on each keystroke.
        bool changed=false;var entry=current;
        box.TextChanged+=(_,_)=>{if(suppress?.Invoke()==true){changed=false;return;}if(box.IsKeyboardFocusWithin){changed=true;if(reusable)entry=current;}};
        void Apply(){if(!changed||current!=entry)return;changed=false;Guard(commit);}
        box.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){Apply();e.Handled=true;}};
        box.LostKeyboardFocus+=(_,_)=>{if(box.IsLoaded)Apply();};
    }
    static float ParseNumber(string text)=>float.Parse(text.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture);
    void AddDelayedSlider(System.Windows.Controls.Primitives.RangeBase slider,Action<double> change,bool reusable=false,Func<bool>? suppress=null)
    {
        CancellationTokenSource? pending=null;var entry=current;bool hasPending=false,gesture=false;double latest=slider.Value;
        void Flush()
        {
            pending?.Cancel();if(!hasPending)return;hasPending=false;
            if(current==entry)Guard(()=>change(latest));
        }
        void FinishGesture()
        {
            if(!gesture)return;gesture=false;sliderGesture=false;Flush();
            // A stationary first click must keep the same knob alive so WPF
            // can recognize the second click as a double-click.
            if(current==entry&&renderQueued){if(!livePump&&!liveBusy)Render();else renderQueued=true;}
        }
        slider.PreviewMouseLeftButtonDown+=(_,_)=>{gesture=true;sliderGesture=true;};
        slider.AddHandler(System.Windows.Input.Mouse.PreviewMouseUpEvent,new System.Windows.Input.MouseButtonEventHandler((_,_)=>FinishGesture()),true);
        slider.LostMouseCapture+=(_,_)=>FinishGesture();
        slider.Unloaded+=(_,_)=>{pending?.Cancel();hasPending=false;if(gesture){gesture=false;sliderGesture=false;renderQueued=true;}};
        slider.ValueChanged+=async(_,args)=>
        {
            if(suppress?.Invoke()==true){pending?.Cancel();hasPending=false;return;}
            if(reusable)entry=current;var pendingEntry=entry;
            pending?.Cancel();pending=new();var token=pending.Token;latest=args.NewValue;hasPending=true;
            try
            {
                await Task.Delay(45,token);
                if(!token.IsCancellationRequested&&current==pendingEntry&&entry==pendingEntry){hasPending=false;Guard(()=>change(latest));}
            }
            catch(OperationCanceledException){}
        };
    }
    UIElement Expressions()
    {
        var p=Section(UiText.T("Expresión"),UiText.T("Asignaciones existentes y sus extremos. Los valores internos se conservan sin suponer unidades."));
        foreach(var assignment in current!.Document.Expression)
        {
            string bank=(assignment.Slot>>4) switch{0=>"EXP A",1=>"EXP B",2=>UiText.T("EXP externo"),_=>"EXP"};
            var box=new StackPanel{Margin=new Thickness(0,0,0,22)};box.Children.Add(Text(UiText.T($"{bank} · destino {(assignment.Slot&15)+1}"),16,FontWeights.SemiBold));
            box.Children.Add(Text(UiText.T($"{ModuleName(assignment.Module)} · parámetro {assignment.Parameter}"),13,FontWeights.Normal,Muted));
            box.Children.Add(Destination(false,assignment));
            var a=new TextBox{Text=assignment.End1.ToString("R",CultureInfo.InvariantCulture)};
            var b=new TextBox{Text=assignment.End0.ToString("R",CultureInfo.InvariantCulture)};
            Labelled(box,UiText.T("Extremo 1"),a);Labelled(box,UiText.T("Extremo 0"),b);
            AutoText(a,()=>Edit(d=>d.SetExpression(assignment.Slot,ParseNumber(a.Text),ParseNumber(b.Text))));AutoText(b,()=>Edit(d=>d.SetExpression(assignment.Slot,ParseNumber(a.Text),ParseNumber(b.Text))));p.Children.Add(box);
        }
        p.Children.Add(Text(UiText.T("Acceso rápido"),18,FontWeights.SemiBold));foreach(var q in current.Document.Quick){p.Children.Add(Text(UiText.T($"Acceso {q.Slot+1}"),15,FontWeights.SemiBold));p.Children.Add(Destination(true,q));}return p;
    }
    UIElement Destination(bool quick,Assignment assignment)
    {
        var panel=new StackPanel{Margin=new Thickness(0,8,0,12)};
        var module=new ComboBox{ItemsSource=Enumerable.Range(0,11).Select(i=>EffectLabel(current!.Document,i)).Concat(new[]{UiText.T("Sin asignar")}).ToArray(),SelectedIndex=assignment.Module==255?11:assignment.Module,Width=260,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,8)};
        var parameter=new ComboBox{Width=260,HorizontalAlignment=HorizontalAlignment.Left,SelectedValuePath="Tag",Margin=new Thickness(0,0,0,8)};
        void RefreshParameters(ushort selected)
        {
            var algorithm=module.SelectedIndex is >=0 and <11?catalog.Find(module.SelectedIndex,current!.Document.GetEffect(module.SelectedIndex).Code):null;
            parameter.ItemsSource=(catalog.IsMx42?(algorithm?.Parameters.Select(algorithm.AssignmentIndex)??Enumerable.Empty<int>()):Enumerable.Range(0,15)).Select(i=>new ComboBoxItem{Tag=(ushort)i,Content=UiText.T($"{i} · {algorithm?.Assignment(i)?.Name??UiText.T("Parámetro interno")}")}).ToArray();parameter.SelectedValue=selected;
        }
        RefreshParameters(assignment.Parameter);
        bool refreshing=false;
        void CommitDestination(){if(!refreshing&&module.SelectedIndex>=0&&parameter.SelectedValue is ushort value)Guard(()=>Edit(d=>d.SetDestination(quick,assignment.Slot,module.SelectedIndex==11?(byte)255:(byte)module.SelectedIndex,value,catalog)));}
        module.SelectionChanged+=(_,_)=>{refreshing=true;RefreshParameters(0);refreshing=false;CommitDestination();};
        parameter.SelectionChanged+=(_,_)=>CommitDestination();
        panel.Children.Add(module);panel.Children.Add(parameter);
        return panel;
    }
    static string ModuleName(byte value)=>value==255?UiText.T("Sin asignar"):value<11?PresetDocument.Modules[value]:UiText.T($"Módulo {value}");
    UIElement Controls()
    {
        var p=Section(UiText.T("Asignaciones CTRL"),UiText.T("Elige los bloques afectados por cada asignación. Se conservan los bits adicionales del archivo."));
        foreach(var ctrl in current!.Document.Controls)
        {
            var block=new StackPanel{Margin=new Thickness(0,0,0,24)};block.Children.Add(Text(UiText.T($"CTRL {ctrl.Slot+1}"),17,FontWeights.SemiBold));
            var flow=new WrapPanel{Margin=new Thickness(0,10,0,12)};
            var document=current.Document;
            for(int visual=0;visual<document.Chain.Length;visual++)
            {
                int owner=CtrlAssignmentView.OwnerAt(document,visual);
                var check=new CheckBox{Content=CtrlAssignmentView.CardLabel(catalog,document,visual,owner),Tag=owner,IsChecked=CtrlAssignmentView.IsAssigned(ctrl.Mask,owner),Foreground=TextBrush,Margin=new Thickness(0,0,16,10)};
                check.Click+=(_,_)=>Guard(()=>Edit(d=>CtrlAssignmentView.SetAssigned(d,ctrl.Slot,owner,check.IsChecked==true)));
                flow.Children.Add(check);
            }
            block.Children.Add(flow);p.Children.Add(block);
        }
        return p;
    }
    UIElement Comparison()
    {
        var p=Section(UiText.T("Cambios locales"),UiText.T("Comparación con el archivo abierto originalmente."));var original=new PresetDocument(current!.Original);var doc=current.Document;
        var lines=new List<string>();if(original.Name!=doc.Name)lines.Add(UiText.T($"Nombre: {original.Name} → {doc.Name}"));if(original.Volume!=doc.Volume)lines.Add(UiText.T($"Volumen: {original.Volume} → {doc.Volume}"));if(original.Tempo!=doc.Tempo)lines.Add($"Tempo: {original.Tempo} → {doc.Tempo}");
        if(!original.Chain.SequenceEqual(doc.Chain))lines.Add(UiText.T("Orden de bloques modificado"));
        if(original.Author!=doc.Author)lines.Add(UiText.T($"Autor: {original.Author} → {doc.Author}"));if(original.Notes!=doc.Notes)lines.Add(UiText.T($"Notas: {original.Notes} → {doc.Notes}"));
        if(!original.RoutingRaw.SequenceEqual(doc.RoutingRaw))lines.Add($"Send/return: {original.RoutingRaw[0]}/{original.RoutingRaw[1]} → {doc.RoutingRaw[0]}/{doc.RoutingRaw[1]}");
        for(int i=0;i<11;i++){var a=original.GetEffect(i);var b=doc.GetEffect(i);if(a.Enabled!=b.Enabled)lines.Add($"{PresetDocument.Modules[i]}: {(b.Enabled?UiText.T("activado"):UiText.T("desactivado"))}");for(int n=0;n<15;n++)if(BitConverter.SingleToInt32Bits(a.Parameters[n])!=BitConverter.SingleToInt32Bits(b.Parameters[n]))lines.Add(UiText.T($"{PresetDocument.Modules[i]} · parámetro {n+1}: {a.Parameters[n]:R} → {b.Parameters[n]:R}"));}
        byte[] bytes=doc.ToBytes();int count=Enumerable.Range(0,bytes.Length-4).Count(i=>bytes[i]!=current.Original[i]);
        if(count==0)lines.Add(UiText.T("Sin cambios."));else lines.Add(UiText.T($"\n{count} bytes de contenido modificados. Checksum actualizado al exportar."));
        if(lines.Count==1&&count>0)lines.Insert(0,UiText.T("Cambios en asignaciones u otros campos conocidos."));
        foreach(string line in lines){var item=Text(line);item.Margin=new Thickness(0,0,0,9);p.Children.Add(item);}return p;
    }
    UIElement Info()
    {
        var p=Section(UiText.T("Detalles del archivo"),UiText.T("Los datos desconocidos se preservan. El tamaño no se utiliza para decidir si un preset es de fábrica o de usuario."));
        p.Children.Add(Text(current!.Path,13,FontWeights.Normal,Muted));p.Children.Add(Text(UiText.T($"\n{current.Original.Length} bytes · {current.Document.Records.Count} registros · checksum válido")));
        if(current.DeviceSnapshot)p.Children.Add(Text(UiText.T("\nArchivo local generado desde una lectura MIDI. No es una exportación realizada por el editor oficial."),13,FontWeights.Normal,Muted));
        p.Children.Add(Text(UiText.T($"\nSend/return: bytes conservados {Convert.ToHexString(current.Document.RoutingRaw)}"),13,FontWeights.Normal,Muted));
        p.Children.Add(Text(UiText.T("\nEditor Stock / MX42. Las operaciones en vivo se verifican por lectura. Guardar conserva el preset y sus Scenes en la GP-200."),13,FontWeights.Normal,Muted));
        return p;
    }
    void Edit(Action<PresetDocument> action)
    {
        if(current==null||loadingLibrary)return;byte[] before=(current==liveEntry&&desiredLive!=null?desiredLive:current.Document).ToBytes();var candidate=new PresetDocument(before);action(candidate);Mx42NamLimit.Validate(candidate);if(catalog.IsMx42&&current==liveEntry&&live!=null)Mx42Policy.RequireTransition(new PresetDocument(before),candidate);
        if(candidate.ToBytes().SequenceEqual(before))return;
        if(current==liveEntry&&live!=null){QueueLive(candidate);return;}
        current.Undo.Push(before);current.Redo.Clear();current.Document=candidate;RefreshLibrary();if(!sliderGesture)Render();else renderQueued=true;status.Text=UiText.T("Cambio aplicado a la copia local. Puedes deshacerlo o exportar otro archivo.");
    }
    void History(bool redo)
    {
        if(current==null)return;var from=redo?current.Redo:current.Undo;var to=redo?current.Undo:current.Redo;if(from.Count==0)return;
        if(current==liveEntry&&live!=null){_=CommitLive(current,new PresetDocument(from.Peek()),redo);return;}
        Mx42NamLimit.Validate(new PresetDocument(from.Peek()));
        to.Push(current.Document.ToBytes());current.Document=new(from.Pop());RefreshLibrary();Render();status.Text=redo?UiText.T("Cambio rehecho."):UiText.T("Cambio deshecho.");
    }
    async Task TryAutoConnect()
    {
        if(DemoMode.Enabled||AppPreferences.ProfileSelectionRequired||!autoConnect||devicePanelOpen||live!=null||liveBusy||livePump||DateTime.UtcNow<nextConnect)return;
        nextConnect=DateTime.UtcNow.AddSeconds(3);
        if(ReadOnlyMidi.IsDeviceAvailable())await ToggleLive(true);
    }
    async Task ToggleLive(bool automatic=false)
    {
        if(DemoMode.Enabled){status.Text="Demo Mode is on. Disable it in Settings to connect.";return;}
        if(liveBusy)return;
        if(live!=null){autoConnect=false;DeviceSession.Current.Reset();live=null;liveEntry=null;liveButton.Content=UiText.T("Conectar · edición en vivo");Title=UiText.T("GP200 Replica · Editor local");status.Text=UiText.T("Edición en vivo desconectada. Los cambios del preset activo permanecen en la pedalera; no se han guardado en memoria.");return;}
        liveBusy=true;IsEnabled=false;status.Text=UiText.T("Conectando y leyendo el preset activo…");
        try
        {
            live=await LiveEditing.ConnectAsync();autoConnect=true;OpenSnapshot(live.Baseline);liveEntry=current;liveEntry!.Undo.Clear();liveEntry.Redo.Clear();
            catalog.UpdateUserIrNames(IrService.Catalog(await DeviceMidi.ReadCatalogAsync(0x1009)));
            catalog.UpdateSnapToneNames(SnapToneSlots.Catalog(await DeviceMidi.ReadCatalogAsync(0x1012)));
            Render();
            liveButton.Content=UiText.T("Desconectar edición en vivo");Title=UiText.T("GP200 Replica · GP-200 conectada");
            await LoadDeviceLibrary();
            ScrollActivePresetToTop();
            status.Text=catalog.IsMx42?"MX42 · Live edits use negotiated USB capabilities and readback. Local inventory alone does not identify installed models. STORE is separate.":UiText.T("EN VIVO · Parámetros, bloques, cadena y asignaciones se envían y se verifican. Guardar en GP-200 es una acción separada.");
        }
        catch(Exception error){live=null;liveEntry=null;status.Text=error.Message;if(!automatic)UiDialogs.Show(this,error.Message,UiText.T("Conexión GP-200"));}
        finally{liveBusy=false;IsEnabled=true;}
    }
    void QueueLive(PresetDocument candidate)
    {
        devicePollSchedule.Activity(DateTime.UtcNow);
        liveEdits.Validate(live!,candidate);liveEdits.Queue(candidate);if(!livePump)_=PumpLive();
    }
    async Task PumpLive()
    {
        liveBusy=true;var entry=liveEntry!;
        try
        {
            await liveEdits.RunAsync(live!,entry,
                ()=>status.Text=UiText.T("Enviando edición en tiempo real…"),
                ()=>status.Text=UiText.T("GP-200 · Edición confirmada por lectura. Pendiente de guardar en memoria."));
            desiredLive=null;RefreshLibrary();if(current==entry){if(!sliderGesture)Render();else renderQueued=true;}
        }
        catch(Exception error){pendingLive=desiredLive=null;live=null;liveEntry=null;liveButton.Content=UiText.T("Conectar · edición en vivo");Title=UiText.T("GP200 Replica · Editor local");status.Text=error.Message;UiDialogs.Show(this,error.Message,UiText.T("Edición interrumpida · vuelve a conectar"));}
        finally{liveBusy=false;}
    }
    async Task CommitLive(LibraryEntry entry,PresetDocument candidate,bool? redo)
    {
        if(liveBusy)return;
        // Validate the whole change before disabling the UI or sending anything.
        try{liveEdits.Validate(live!,candidate);}catch(Exception e){status.Text=e.Message;UiDialogs.Show(this,e.Message,UiText.T("Edición en vivo"));return;}
        liveBusy=true;IsEnabled=false;status.Text=UiText.T("Enviando y verificando edición en GP-200…");
        try
        {
            await liveEdits.CommitAsync(live!,entry,candidate,redo);RefreshLibrary();Render();status.Text=UiText.T("GP-200 · Edición confirmada por lectura del preset activo. Sin guardar en memoria.");
        }
        catch(Exception error)
        {
            live=null;liveEntry=null;liveButton.Content=UiText.T("Conectar · edición en vivo");Title=UiText.T("GP200 Replica · Editor local");
            status.Text=error.Message;UiDialogs.Show(this,error.Message,UiText.T("Edición interrumpida · vuelve a conectar"));
        }
        finally{liveBusy=false;IsEnabled=true;}
    }
    async void Export()
    {
        if(current==null)return;
        try{Mx42NamLimit.Validate(current.Document);}catch(Exception e){UiDialogs.Show(this,e.Message,"Export");return;}
        if(CatalogRuntime.Current.IsMx42&&(!catalog.IsMx42||Mx42Integration.Supports(Mx42Capability.SceneSnapshot|Mx42Capability.SceneRestore|Mx42Capability.PresetAdmission))&&current.DeviceSlot is int slot)
        {
            if(liveBusy||livePump||loadingLibrary)return;
            var sceneDialog=new SaveFileDialog{Filter="Custom preset with Scenes|*.gpscene",FileName=BankService.Position(slot)+".gpscene"};
            if(sceneDialog.ShowDialog(this)!=true)return;
            liveBusy=true;IsEnabled=false;
            try{var bundle=await new Mx42PresetTransactions("export").ExportAsync(slot,true);bundle.Save(sceneDialog.FileName);status.Text="Preset and Scenes exported: "+sceneDialog.FileName;}
            catch(Exception e){status.Text=e.Message;UiDialogs.Show(this,e.Message,"Export Scenes");}
            finally{liveBusy=false;IsEnabled=true;}return;
        }
        string baseName=current.DeviceSnapshot?string.Concat(current.Document.Name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c)):Path.GetFileNameWithoutExtension(current.Path);
        var entry=current;
        var dialog=new SaveFileDialog{Filter=entry.SceneFile!=null?"Custom preset with Scenes|*.gpscene|PRST (without Scenes)|*.prst":UiText.Filter("GP-200 preset (*.prst)|*.prst"),FileName=baseName+"-replica",OverwritePrompt=true,AddExtension=true};
        if(dialog.ShowDialog(this)!=true)return;
        try
        {
            if(File.Exists(dialog.FileName))throw new IOException(UiText.T("Elige un nombre nuevo para conservar los archivos existentes."));
            if(entry.SceneFile!=null&&dialog.FilterIndex==1)
            {
                if(!dialog.FileName.EndsWith(".gpscene",StringComparison.OrdinalIgnoreCase))throw new IOException("Use .gpscene for a preset with Scenes.");
                entry.SceneFile.Export(entry.Document,dialog.FileName);
                status.Text="Preset and Scenes exported: "+dialog.FileName;
                return;
            }
            if(!dialog.FileName.EndsWith(".prst",StringComparison.OrdinalIgnoreCase))throw new IOException("Use .prst for a preset without Scenes.");
            byte[] bytes=entry.Document.ToBytes();using(var stream=new FileStream(dialog.FileName,FileMode.CreateNew,FileAccess.Write,FileShare.None))stream.Write(bytes);
            status.Text=catalog.IsMx42?"MX42 current snapshot exported WITHOUT SC10/Scenes/BASE bank: "+dialog.FileName:UiText.T($"Copia exportada: {dialog.FileName}");
        }
        catch(Exception e){status.Text=e.Message;UiDialogs.Show(this,e.Message,"Export");}
    }
}

