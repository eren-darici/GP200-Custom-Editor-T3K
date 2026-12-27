using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Data;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Gp200.Replica;

// A persistent editor workspace: official TONE3000 WebView at left,
// selected model and verified existing import services at right.
internal sealed class Tone3000Workspace:Grid,IDisposable
{
    readonly WebView2 web=new(){Visibility=Visibility.Collapsed};
    readonly TextBlock placeholder=new(){Text="Configure your publishable key in Settings → TONE3000.",TextWrapping=TextWrapping.Wrap,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(24)};
    readonly ComboBox kind=new(){ItemsSource=new Tone3000Selection[]{
        new("nam","2","NAM · A2"),new("nam","1","NAM · A1"),new("nam","custom","NAM · custom"),new("ir","","Cabinet / IR")},SelectedIndex=0};
    readonly ComboBox models=new();
    readonly TextBlock toneLabel=new(){Text="Select a tone in the catalog.",TextWrapping=TextWrapping.Wrap};
    readonly TextBlock fileLabel=new(){TextWrapping=TextWrapping.Wrap};
    readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray};
    readonly Button browse=new(){Content="Browse TONE3000"},settings=new(){Content="API settings"},download=new(){Content="Download model"};
    readonly ComboBox route=new(),slots=new();
    readonly TextBox name=new(){MaxLength=16};
    readonly Button readSlots=new(){Content="Read GP-200 slots"},convert=new(){Content="Convert only (offline)"},upload=new(){Content="Load to GP-200"};
    readonly CheckBox confirm=new(){Foreground=Brushes.WhiteSmoke};
    readonly Button catalogTab=new(){Content="Catalog"},libraryTab=new(){Content="My Library"},slotTab=new(){Content="Slot Manager"};
    readonly Button libraryRefresh=new(){Content="Refresh"},libraryUse=new(){Content="Use selected model"},freshDownload=new(){Content="Download fresh"};
    readonly Button inventoryRefresh=new(){Content="Read all GP-200 slots"},inventoryUse=new(){Content="Use selected slot"};
    readonly TextBox librarySearch=new(){MinWidth=170};
    readonly TextBlock libraryStatus=new(){TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray};
    readonly TextBlock inventoryStatus=new(){Text="Connect GP-200 to read its slot inventory.",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightGray};
    readonly DataGrid libraryTable=MakeTable(),inventoryTable=MakeTable();
    Grid? catalogView,libraryView,inventoryView;
    string view="Catalog";
    IReadOnlyList<Tone3000LibraryItem> localItems=[];
    IReadOnlyList<InventoryRow> slotInventory=[];
    sealed record InventoryRow(string Bank,int Position,string Name,string State,bool CanTarget,object Raw)
    {
        public string Slot=>Bank=="SnapTone"?(Position<=5?$"AMP {Position:00}":$"DST {Position-5:00}"):Position.ToString("00");
    }
    readonly Tone3000Client api=new();
    readonly CancellationTokenSource lifetime=new();
    readonly Action openSettings;
    readonly Action<IReadOnlyList<SnapToneSlot>> snapCatalog;
    readonly Action<IReadOnlyList<IrSlot>> irCatalog;
    Tone3000Preferences? preferences;
    Tone3000OAuth? flow;
    Tone3000Selection? flowSelection;
    Tone3000Tone? tone;
    Tone3000Download? downloaded;
    SnapToneJob? job;
    bool initialized,disposed,busy;
    internal bool IsBusy=>busy;
    internal event Action? BusyChanged;

    internal Tone3000Workspace(Action openSettings,Action<IReadOnlyList<SnapToneSlot>> snapCatalog,Action<IReadOnlyList<IrSlot>> irCatalog)
    {
        this.openSettings=openSettings;this.snapCatalog=snapCatalog;this.irCatalog=irCatalog;
        ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star),MinWidth=440});
        ColumnDefinitions.Add(new(){Width=new GridLength(12)});
        ColumnDefinitions.Add(new(){Width=new GridLength(350)});
        var browserHost=new Grid{Background=new SolidColorBrush(Color.FromRgb(25,33,44))};
        browserHost.Children.Add(placeholder);browserHost.Children.Add(web);
        catalogView=browserHost;libraryView=BuildLibraryView();inventoryView=BuildInventoryView();
        var left=new DockPanel();
        var nav=new WrapPanel{Margin=new Thickness(0,0,0,8)};
        nav.Children.Add(catalogTab);nav.Children.Add(libraryTab);nav.Children.Add(slotTab);DockPanel.SetDock(nav,Dock.Top);left.Children.Add(nav);
        var views=new Grid();views.Children.Add(catalogView);views.Children.Add(libraryView);views.Children.Add(inventoryView);left.Children.Add(views);Children.Add(left);
        ShowView("Catalog");
        var side=new StackPanel{Margin=new Thickness(16)};
        var scroll=new ScrollViewer{Content=side,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Background=new SolidColorBrush(Color.FromRgb(25,33,44))};SetColumn(scroll,2);Children.Add(scroll);
        side.Children.Add(new TextBlock{Text="TONE3000",FontSize=23,FontWeight=FontWeights.SemiBold});
        side.Children.Add(new TextBlock{Text="Community captures for GP-200",Foreground=Brushes.LightGray,Margin=new Thickness(0,2,0,12)});
        Label("Capture format");side.Children.Add(kind);
        var actions=new WrapPanel{Margin=new Thickness(0,8,0,12)};actions.Children.Add(browse);actions.Children.Add(settings);side.Children.Add(actions);
        side.Children.Add(new Separator());
        Label("Selected tone");side.Children.Add(toneLabel);
        Label("Model");side.Children.Add(models);side.Children.Add(download);side.Children.Add(freshDownload);
        side.Children.Add(fileLabel);
        side.Children.Add(new Separator{Margin=new Thickness(0,10,0,4)});
        Label("Import route");side.Children.Add(route);
        Label("Slot name (16 ASCII characters)");side.Children.Add(name);
        Label("Destination slot");side.Children.Add(slots);side.Children.Add(readSlots);
        confirm.Content=new TextBlock{Text="Confirm replacement of this global slot and its effect on referencing presets.",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.WhiteSmoke};
        confirm.Margin=new Thickness(0,8,0,8);side.Children.Add(confirm);
        side.Children.Add(upload);side.Children.Add(convert);side.Children.Add(status);
        foreach(var button in new[]{download,freshDownload,readSlots,upload,convert}){button.HorizontalAlignment=HorizontalAlignment.Stretch;button.Margin=new Thickness(0,6,0,0);}
        fileLabel.Margin=new Thickness(0,8,0,0);status.Margin=new Thickness(0,10,0,0);
        browse.Click+=async(_,_)=>await Work(StartBrowseAsync);
        settings.Click+=(_,_)=>{if(!busy)openSettings();};
        download.Content="Download / reuse model";
        download.Click+=async(_,_)=>await Work(()=>DownloadAsync(false));
        freshDownload.Click+=async(_,_)=>await Work(()=>DownloadAsync(true));
        catalogTab.Click+=(_,_)=>ShowView("Catalog");
        libraryTab.Click+=async(_,_)=>{ShowView("My Library");await Work(RefreshLibraryAsync);};
        slotTab.Click+=(_,_)=>ShowView("Slot Manager");
        libraryRefresh.Click+=async(_,_)=>await Work(RefreshLibraryAsync);
        libraryUse.Click+=async(_,_)=>await Work(UseLibraryAsync);
        librarySearch.TextChanged+=(_,_)=>FilterLibrary();
        libraryTable.SelectionChanged+=(_,_)=>UpdateButtons();
        inventoryRefresh.Click+=async(_,_)=>await Work(RefreshInventoryAsync);
        inventoryUse.Click+=(_,_)=>UseInventorySlot();
        inventoryTable.SelectionChanged+=(_,_)=>UpdateButtons();
        readSlots.Click+=async(_,_)=>await Work(ReadSlotsAsync);
        convert.Click+=async(_,_)=>await Work(ConvertAsync);
        upload.Click+=async(_,_)=>await Work(UploadAsync);
        models.SelectionChanged+=(_,_)=>ResetDownload();
        route.SelectionChanged+=(_,_)=>{ClearSlots();UpdateButtons();};
        slots.SelectionChanged+=(_,_)=>{confirm.IsChecked=false;UpdateButtons();};
        name.TextChanged+=(_,_)=>{confirm.IsChecked=false;UpdateButtons();};
        confirm.Checked+=(_,_)=>UpdateButtons();confirm.Unchecked+=(_,_)=>UpdateButtons();
        UpdateButtons();
        void Label(string text)=>side.Children.Add(new TextBlock{Text=text,Foreground=Brushes.LightGray,Margin=new Thickness(0,9,0,4)});
    }
    static DataGrid MakeTable()
    {
        var dark=new SolidColorBrush(Color.FromRgb(25,33,44));var alternate=new SolidColorBrush(Color.FromRgb(32,43,56));
        var headerStyle=new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
        headerStyle.Setters.Add(new Setter(Control.BackgroundProperty,alternate));headerStyle.Setters.Add(new Setter(Control.ForegroundProperty,Brushes.WhiteSmoke));headerStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(7)));
        return new DataGrid{AutoGenerateColumns=false,IsReadOnly=true,CanUserAddRows=false,CanUserDeleteRows=false,SelectionMode=DataGridSelectionMode.Single,
            Background=dark,Foreground=Brushes.WhiteSmoke,RowBackground=dark,AlternatingRowBackground=alternate,
            ColumnHeaderStyle=headerStyle,HeadersVisibility=DataGridHeadersVisibility.Column,GridLinesVisibility=DataGridGridLinesVisibility.Horizontal,HorizontalGridLinesBrush=alternate};
    }
    static void Column(DataGrid table,string label,string property,DataGridLength width)
        =>table.Columns.Add(new DataGridTextColumn{Header=label,Binding=new Binding(property),Width=width});
    Grid BuildLibraryView()
    {
        var root=new Grid{Background=new SolidColorBrush(Color.FromRgb(25,33,44)),Margin=new Thickness(0)};
        root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new());root.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var top=new StackPanel{Margin=new Thickness(12)};
        top.Children.Add(new TextBlock{Text="My Library",FontSize=22,FontWeight=FontWeights.SemiBold});
        var row=new WrapPanel{Margin=new Thickness(0,8,0,0)};row.Children.Add(new TextBlock{Text="Search",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,0)});row.Children.Add(librarySearch);row.Children.Add(libraryRefresh);top.Children.Add(row);root.Children.Add(top);
        Column(libraryTable,"Tone","Title",new DataGridLength(1,DataGridLengthUnitType.Star));Column(libraryTable,"Model","Model",new DataGridLength(1,DataGridLengthUnitType.Star));
        Column(libraryTable,"Type","Type",100);Column(libraryTable,"Creator","Creator",100);Column(libraryTable,"Saved","Saved",132);
        libraryTable.Margin=new Thickness(12,0,12,0);SetRow(libraryTable,1);root.Children.Add(libraryTable);
        var bottom=new StackPanel{Margin=new Thickness(12)};bottom.Children.Add(libraryUse);bottom.Children.Add(libraryStatus);SetRow(bottom,2);root.Children.Add(bottom);return root;
    }
    Grid BuildInventoryView()
    {
        var root=new Grid{Background=new SolidColorBrush(Color.FromRgb(25,33,44))};
        root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new());root.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var top=new StackPanel{Margin=new Thickness(12)};top.Children.Add(new TextBlock{Text="Slot Manager",FontSize=22,FontWeight=FontWeights.SemiBold});top.Children.Add(inventoryRefresh);top.Children.Add(inventoryStatus);root.Children.Add(top);
        Column(inventoryTable,"Bank","Bank",112);Column(inventoryTable,"Slot","Slot",78);Column(inventoryTable,"Name","Name",new DataGridLength(1,DataGridLengthUnitType.Star));Column(inventoryTable,"State","State",142);
        inventoryTable.Margin=new Thickness(12,0,12,0);SetRow(inventoryTable,1);root.Children.Add(inventoryTable);
        var bottom=new StackPanel{Margin=new Thickness(12)};bottom.Children.Add(inventoryUse);bottom.Children.Add(new TextBlock{Text="Select a compatible destination for the loaded library or catalog model. The right panel requires explicit confirmation before any write.",TextWrapping=TextWrapping.Wrap});SetRow(bottom,2);root.Children.Add(bottom);return root;
    }
    void ShowView(string next)
    {
        view=next;
        if(catalogView!=null)catalogView.Visibility=next=="Catalog"?Visibility.Visible:Visibility.Collapsed;
        if(libraryView!=null)libraryView.Visibility=next=="My Library"?Visibility.Visible:Visibility.Collapsed;
        if(inventoryView!=null)inventoryView.Visibility=next=="Slot Manager"?Visibility.Visible:Visibility.Collapsed;
        catalogTab.FontWeight=next=="Catalog"?FontWeights.SemiBold:FontWeights.Normal;
        libraryTab.FontWeight=next=="My Library"?FontWeights.SemiBold:FontWeights.Normal;
        slotTab.FontWeight=next=="Slot Manager"?FontWeights.SemiBold:FontWeights.Normal;
    }
    async Task RefreshLibraryAsync()
    {
        libraryStatus.Text="Scanning local capture files…";
        var snapshot=await Task.Run(()=>Tone3000LocalLibrary.Scan(Tone3000LocalLibrary.Root,SnapToneLibrary.DefaultRoot),lifetime.Token);
        localItems=snapshot.Items;FilterLibrary();
        libraryStatus.Text=$"{localItems.Count} local models · {localItems.Count(x=>x.Format=="nam")} NAM · {localItems.Count(x=>x.Format=="clo")} SnapTone · {localItems.Count(x=>x.Format=="ir")} IR"+(snapshot.Skipped>0?$" · {snapshot.Skipped} unreadable records skipped":"");
    }
    void FilterLibrary()
    {
        string query=librarySearch.Text.Trim();
        libraryTable.ItemsSource=localItems.Where(i=>query.Length==0||new[]{i.Title,i.Model,i.Creator,i.Type}.Any(v=>v.Contains(query,StringComparison.OrdinalIgnoreCase))).ToArray();
        UpdateButtons();
    }
    async Task UseLibraryAsync()
    {
        if(libraryTable.SelectedItem is not Tone3000LibraryItem item)return;
        var local=await Task.Run(()=>Tone3000LocalLibrary.Open(item),lifetime.Token);
        tone=null;models.ItemsSource=null;ResetDownload();
        toneLabel.Text=$"{item.Title}\n@{item.Creator} · {item.Model}";
        SetDownload(local,item.Model);
        status.Text="Loaded from My Library. No network request or device write.";
    }
    static InventoryRow RowFor(string bank,object slot)=>slot switch
    {
        Mx42NamSlot nam=>new(bank,nam.Index+1,nam.Name.Length==0?"Empty":nam.Name,nam.Reason,nam.CanLoad,nam),
        SnapToneSlot snap=>new(bank,snap.Index+1,snap.Name,snap.State==1?"Empty":snap.State==0?"Occupied":"Unavailable",snap.State is 0 or 1,snap),
        IrSlot ir=>new(bank,ir.Index+1,ir.Name,ir.State==1?"Empty":ir.State==0?"Occupied":"Unavailable",ir.State is 0 or 1,ir),
        _=>throw new InvalidOperationException("Unknown slot type.")
    };
    async Task RefreshInventoryAsync()
    {
        ClearSlots();slotInventory=[];inventoryTable.ItemsSource=null;
        if(!ReadOnlyMidi.IsDeviceAvailable()){inventoryStatus.Text="GP-200 not connected. No slot states available.";return;}
        var list=new List<InventoryRow>();var errors=new List<string>();
        foreach(string bank in new[]{"Native NAM","SnapTone","User IR"})
        {
            try{inventoryStatus.Text="Reading "+bank+" slots…";var entries=await ReadBankAsync(bank,false);list.AddRange(entries.Select(x=>RowFor(bank,x)));}
            catch(Exception error){errors.Add(bank+": "+error.Message);}
        }
        slotInventory=list.ToArray();inventoryTable.ItemsSource=slotInventory;
        inventoryStatus.Text=$"{list.Count} slots read"+(errors.Count>0?"\n"+string.Join("\n",errors):".");
    }
    bool CanUseInventory()=>downloaded!=null&&inventoryTable.SelectedItem is InventoryRow row&&row.CanTarget&&route.Items.Contains(row.Bank);
    void UseInventorySlot()
    {
        if(!CanUseInventory()||inventoryTable.SelectedItem is not InventoryRow row)return;
        route.SelectedItem=row.Bank;
        slots.ItemsSource=slotInventory.Where(x=>x.Bank==row.Bank&&x.CanTarget).Select(x=>x.Raw).ToArray();
        slots.SelectedItem=row.Raw;confirm.IsChecked=false;
        status.Text="Destination selected from slot inventory. Confirm replacement in the right panel; the slot is re-read before writing.";
        UpdateButtons();
    }
    internal async Task ActivateAsync()
    {
        if(disposed||busy)return;
        await Work(async()=>{
            var next=Tone3000Preferences.Load();
            if(next==preferences&&(initialized||string.IsNullOrWhiteSpace(next.ClientId)))return;
            preferences=next;flow=null;api.Clear();tone=null;models.ItemsSource=null;ResetDownload();
            if(string.IsNullOrWhiteSpace(next.ClientId)){web.Visibility=Visibility.Collapsed;placeholder.Visibility=Visibility.Visible;placeholder.Text="Configure your publishable key in Settings → TONE3000.";status.Text="API settings required.";return;}
            await StartBrowseAsync();
        });
    }
    async Task EnsureBrowserAsync()
    {
        if(initialized)return;
        var environment=await CoreWebView2Environment.CreateAsync(userDataFolder:Path.Combine(AppPaths.Root,"TONE3000","WebView2"));
        await web.EnsureCoreWebView2Async(environment);
        var core=web.CoreWebView2;
        core.Settings.IsWebMessageEnabled=false;core.Settings.AreDevToolsEnabled=false;
        core.NavigationStarting+=(_,args)=>{
            if(!Uri.TryCreate(args.Uri,UriKind.Absolute,out var uri)||flow is not {} current||!current.IsCallback(uri))return;
            args.Cancel=true;
            var selection=flowSelection;flow=null;flowSelection=null;
            Dispatcher.BeginInvoke(new Action(async()=>{if(disposed||selection==null||view!="Catalog")return;await Work(()=>AcceptCallbackAsync(current,selection,uri));}));
        };
        core.NewWindowRequested+=(_,args)=>{
            args.Handled=true;
            // Stay in the editor. Only the official HTTPS catalog is opened in this view.
            if(Uri.TryCreate(args.Uri,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&(uri.Host=="www.tone3000.com"||uri.Host=="tone3000.com"))core.Navigate(uri.AbsoluteUri);
        };
        core.DownloadStarting+=(_,args)=>args.Cancel=true;
        initialized=true;
    }
    async Task StartBrowseAsync()
    {
        ShowView("Catalog");
        preferences=Tone3000Preferences.Load();
        if(string.IsNullOrWhiteSpace(preferences.ClientId)){status.Text="Enter your publishable key in API settings first.";return;}
        if(kind.SelectedItem is not Tone3000Selection selection)return;
        flow=new Tone3000OAuth(preferences.ClientId,preferences.RedirectUri,selection);
        flowSelection=selection;
        try{await EnsureBrowserAsync();}
        catch(Exception){flow=null;throw new InvalidOperationException("Could not initialize WebView2. Install or update Microsoft Edge WebView2 Runtime.");}
        placeholder.Visibility=Visibility.Collapsed;web.Visibility=Visibility.Visible;
        status.Text="Choose a tone in the embedded catalog.";
        web.Source=flow.Authorize;
    }
    async Task AcceptCallbackAsync(Tone3000OAuth current,Tone3000Selection selection,Uri callback)
    {
        var (code,id)=current.ReadCallback(callback);
        tone=null;models.ItemsSource=null;ResetDownload();toneLabel.Text="Loading tone…";
        await api.AuthorizeAsync(current,code,lifetime.Token);
        var selectedTone=await api.ToneAsync(id,lifetime.Token);
        if(selectedTone.Format!=selection.Format)throw new InvalidDataException("Unexpected tone format returned by TONE3000.");
        var selectedModels=await api.ModelsAsync(id,selection,lifetime.Token);
        tone=selectedTone;
        toneLabel.Text=$"{tone.Title}\n@{tone.Creator} · {tone.Gear} · {tone.Format.ToUpperInvariant()}";
        models.ItemsSource=selectedModels;models.SelectedIndex=selectedModels.Count>0?0:-1;
        status.Text=selectedModels.Count==0?"No models for this format / architecture.":"Select the model variant, then Download model.";
    }
    void ResetDownload()
    {
        downloaded=null;job=null;fileLabel.Text="";route.ItemsSource=null;name.Text="";ClearSlots();UpdateButtons();
    }
    void ClearSlots(){slots.ItemsSource=null;confirm.IsChecked=false;}
    async Task DownloadAsync(bool force)
    {
        if(tone==null||models.SelectedItem is not Tone3000Model model)return;
        var selectedTone=tone;
        ResetDownload();
        if(!force)
        {
            status.Text="Checking My Library…";
            await RefreshLibraryAsync();
            var cached=localItems.FirstOrDefault(x=>x.ToneId==selectedTone.Id&&x.ModelId==model.Id&&x.Format==selectedTone.Format);
            if(cached!=null)
            {
                SetDownload(await Task.Run(()=>Tone3000LocalLibrary.Open(cached),lifetime.Token),model.Name);
                status.Text="Reused local model. Use Download fresh to fetch it again. No device write.";
                return;
            }
        }
        status.Text="Downloading selected model…";
        var result=await api.DownloadAsync(selectedTone,model,lifetime.Token);
        SetDownload(result,model.Name);status.Text="Downloaded locally. Select an import route. No device write was performed.";
    }
    void SetDownload(Tone3000Download result,string modelName)
    {
        downloaded=result;job=null;
        fileLabel.Text=$"{Path.GetFileName(result.Path)}\n{result.Route}";
        string label=new string(modelName.Select(c=>char.IsAsciiLetterOrDigit(c)||c is ' ' or '_' or '-'?c:'_').Take(16).ToArray()).Trim();
        name.Text=label.Length==0?"TONE3000":label;
        route.ItemsSource=Path.GetExtension(result.Path)==".wav"?new[]{"User IR"}:result.NativeCompatible?new[]{"Native NAM","SnapTone"}:new[]{"SnapTone"};
        route.SelectedIndex=0;UpdateButtons();
    }
    string? Route=>route.SelectedItem as string;
    Task<object[]> GetSlotsAsync()=>ReadBankAsync(Route??"",true);
    async Task<object[]> ReadBankAsync(string bank,bool availableOnly)
    {
        if(!ReadOnlyMidi.IsDeviceAvailable())throw new InvalidOperationException("Connect GP-200 first. Download and offline conversion still work.");
        switch(bank)
        {
            case "Native NAM":
                if(!(await Mx42Integration.Probe())||!Mx42Integration.Supports(Mx42Capability.NamUpload|Mx42Capability.NamRecovery))throw new NotSupportedException("Matching native NAM upload and recovery firmware is required.");
                return (await Mx42NamService.Slots()).Where(s=>!availableOnly||s.CanLoad).Cast<object>().ToArray();
            case "SnapTone":
                var sn=SnapToneSlots.Catalog(await DeviceMidi.ReadCatalogAsync(0x1012));
                if(sn.Count!=10)throw new IOException("Incomplete SnapTone slot catalog.");
                snapCatalog(sn);return sn.Where(s=>!availableOnly||s.State is 0 or 1).Cast<object>().ToArray();
            case "User IR":
                var ir=IrService.Catalog(await DeviceMidi.ReadCatalogAsync(0x1009));
                if(ir.Count!=20)throw new IOException("Incomplete IR slot catalog.");
                irCatalog(ir);return ir.Where(s=>!availableOnly||s.State is 0 or 1).Cast<object>().ToArray();
            default:throw new InvalidOperationException("Choose an import route.");
        }
    }
    async Task ReadSlotsAsync()
    {
        ClearSlots();status.Text="Reading GP-200 slots…";
        var values=await GetSlotsAsync();slots.ItemsSource=values;
        status.Text=values.Length==0?"No available slots.":"Choose a destination slot and confirm replacement.";
    }
    async Task ConvertAsync()
    {
        if(downloaded==null||Route!="SnapTone")throw new InvalidOperationException("Choose the SnapTone route.");
        job??=SnapToneLibrary.Archive(SnapToneLibrary.DefaultRoot,downloaded.Path);
        try{if(job.Clo==null)await SnapToneLibrary.ConvertAsync(job,new Progress<string>(x=>status.Text=x),lifetime.Token);}
        catch{if(job?.Clo==null)job=null;throw;}
        status.Text="Conversion complete. Saved to:\n"+job.Directory;
        if(job.Conversion is {} metric&&metric.TryGetProperty("rmseDb",out var rmse))status.Text+=$"\nTone Match RMSE: {rmse.GetDouble():F3} dB";
    }
    async Task UploadAsync()
    {
        if(downloaded==null||slots.SelectedItem is not {} selected||confirm.IsChecked!=true)throw new InvalidOperationException("Choose and confirm a destination.");
        string label=name.Text.Trim();if(label.Length==0||label.Length>16||label.Any(c=>c<32||c>126))throw new ArgumentException("Enter 1–16 ASCII characters.");
        if(Route=="Native NAM")Mx42NamCodec.Name(label);
        // Fresh catalogue before write; if the confirmed entry changed, do not silently overwrite.
        status.Text="Verifying selected slot…";
        if(!(await GetSlotsAsync()).Any(x=>Equals(x,selected))){ClearSlots();throw new IOException("The selected slot changed. Read slots again.");}
        var progress=new Progress<string>(x=>status.Text=x);
        confirm.IsChecked=false;
        switch(selected)
        {
            case Mx42NamSlot nam:
                if(!downloaded.NativeCompatible||!nam.CanLoad)throw new InvalidOperationException("Native NAM is not compatible or the slot is unavailable.");
                await Mx42NamService.Upload(downloaded.Path,nam.Index,label,progress);
                status.Text="Native NAM uploaded and physical readback verified.";break;
            case SnapToneSlot snap:
                await ConvertAsync();
                // Conversion can take time: check the destination a second time immediately before the upload.
                if(!(await GetSlotsAsync()).Any(x=>Equals(x,selected)))throw new IOException("The SnapTone slot changed during conversion. Read slots again.");
                await SnapToneImportService.LoadAsync(job!,snap.Index,label,progress);
                snapCatalog(SnapToneSlots.Catalog(await DeviceMidi.ReadCatalogAsync(0x1012)));
                status.Text="SnapTone upload catalog confirmed.";break;
            case IrSlot ir:
                var prepared=IrService.ReadWav(downloaded.Path,ir.Index,label,useLeftChannelForStereo24:true);
                var response=await DeviceMidi.SendIrAsync(prepared.Record);
                if(response.CleanupErrors.Count!=0)throw new IOException("MIDI ports were not released correctly.");
                _=await IrService.ConfirmImportAsync(()=>DeviceMidi.ReadCatalogAsync(0x1009),ir.Index,label);
                irCatalog(IrService.Catalog(await DeviceMidi.ReadCatalogAsync(0x1009)));
                status.Text="IR upload confirmed by catalog.";break;
            default:throw new InvalidOperationException("Invalid destination slot.");
        }
        ClearSlots();InvalidateInventory();
    }
    void InvalidateInventory(){slotInventory=[];inventoryTable.ItemsSource=null;inventoryStatus.Text="Slot inventory changed. Read slots again.";}
    async Task Work(Func<Task> action)
    {
        if(disposed||busy)return;busy=true;UpdateButtons();BusyChanged?.Invoke();
        try{await action();}catch(OperationCanceledException){status.Text="Cancelled.";}catch(Exception error){status.Text=error.Message;if(action==(Func<Task>)UploadAsync){ClearSlots();InvalidateInventory();}}
        finally{busy=false;if(!disposed){UpdateButtons();BusyChanged?.Invoke();}}
    }
    internal void DemoModeChanged()
    {
        ClearSlots();slotInventory=[];inventoryTable.ItemsSource=null;
        inventoryStatus.Text=DemoMode.Enabled?"Demo Mode — real GP-200 slots are unavailable.":"Connect GP-200 to read its slot inventory.";
        UpdateButtons();
    }
    void UpdateButtons()
    {
        browse.IsEnabled=settings.IsEnabled=kind.IsEnabled=models.IsEnabled=!busy;
        web.IsEnabled=!busy;
        download.IsEnabled=freshDownload.IsEnabled=!busy&&tone!=null&&models.SelectedItem is Tone3000Model;
        catalogTab.IsEnabled=libraryTab.IsEnabled=slotTab.IsEnabled=libraryRefresh.IsEnabled=inventoryRefresh.IsEnabled=librarySearch.IsEnabled=libraryTable.IsEnabled=inventoryTable.IsEnabled=!busy;
        libraryUse.IsEnabled=!busy&&libraryTable.SelectedItem is Tone3000LibraryItem;
        inventoryUse.IsEnabled=!DemoMode.Enabled&&!busy&&CanUseInventory();
        inventoryRefresh.IsEnabled=!DemoMode.Enabled&&!busy;
        route.IsEnabled=name.IsEnabled=!busy&&downloaded!=null;
        readSlots.IsEnabled=!DemoMode.Enabled&&!busy&&downloaded!=null&&Route!=null;
        slots.IsEnabled=!busy&&slots.Items.Count>0;
        confirm.IsEnabled=!DemoMode.Enabled&&!busy&&slots.SelectedItem!=null;
        upload.IsEnabled=!DemoMode.Enabled&&!busy&&downloaded!=null&&slots.SelectedItem!=null&&confirm.IsChecked==true;
        convert.IsEnabled=!busy&&downloaded!=null&&Route=="SnapTone"&&Path.GetExtension(downloaded.Path)!=".clo";
    }
    public void Dispose()
    {
        if(disposed)return;disposed=true;lifetime.Cancel();api.Clear();web.Dispose();lifetime.Dispose();
    }
}
