using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
        Children.Add(browserHost);
        var side=new StackPanel{Margin=new Thickness(16)};
        var scroll=new ScrollViewer{Content=side,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Background=new SolidColorBrush(Color.FromRgb(25,33,44))};SetColumn(scroll,2);Children.Add(scroll);
        side.Children.Add(new TextBlock{Text="TONE3000",FontSize=23,FontWeight=FontWeights.SemiBold});
        side.Children.Add(new TextBlock{Text="Community captures for GP-200",Foreground=Brushes.LightGray,Margin=new Thickness(0,2,0,12)});
        Label("Capture format");side.Children.Add(kind);
        var actions=new WrapPanel{Margin=new Thickness(0,8,0,12)};actions.Children.Add(browse);actions.Children.Add(settings);side.Children.Add(actions);
        side.Children.Add(new Separator());
        Label("Selected tone");side.Children.Add(toneLabel);
        Label("Model");side.Children.Add(models);side.Children.Add(download);
        side.Children.Add(fileLabel);
        side.Children.Add(new Separator{Margin=new Thickness(0,10,0,4)});
        Label("Import route");side.Children.Add(route);
        Label("Slot name (16 ASCII characters)");side.Children.Add(name);
        Label("Destination slot");side.Children.Add(slots);side.Children.Add(readSlots);
        confirm.Content=new TextBlock{Text="Confirm replacement of this global slot and its effect on referencing presets.",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.WhiteSmoke};
        confirm.Margin=new Thickness(0,8,0,8);side.Children.Add(confirm);
        side.Children.Add(upload);side.Children.Add(convert);side.Children.Add(status);
        foreach(var button in new[]{download,readSlots,upload,convert}){button.HorizontalAlignment=HorizontalAlignment.Stretch;button.Margin=new Thickness(0,6,0,0);}
        fileLabel.Margin=new Thickness(0,8,0,0);status.Margin=new Thickness(0,10,0,0);
        browse.Click+=async(_,_)=>await Work(StartBrowseAsync);
        settings.Click+=(_,_)=>{if(!busy)openSettings();};
        download.Click+=async(_,_)=>await Work(DownloadAsync);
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
            Dispatcher.BeginInvoke(new Action(async()=>{if(disposed||selection==null)return;await Work(()=>AcceptCallbackAsync(current,selection,uri));}));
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
    async Task DownloadAsync()
    {
        if(tone==null||models.SelectedItem is not Tone3000Model model)return;
        ResetDownload();status.Text="Downloading selected model…";
        downloaded=await api.DownloadAsync(tone,model,lifetime.Token);
        fileLabel.Text=$"{Path.GetFileName(downloaded.Path)}\n{downloaded.Route}";
        string label=new string(model.Name.Select(c=>char.IsAsciiLetterOrDigit(c)||c is ' ' or '_' or '-'?c:'_').Take(16).ToArray()).Trim();
        name.Text=label.Length==0?"TONE3000":label;
        route.ItemsSource=Path.GetExtension(downloaded.Path)==".wav"?new[]{"User IR"}:downloaded.NativeCompatible?new[]{"Native NAM","SnapTone"}:new[]{"SnapTone"};
        route.SelectedIndex=0;status.Text="Downloaded locally. Select an import route. No device write was performed.";
    }
    string? Route=>route.SelectedItem as string;
    async Task<object[]> GetSlotsAsync()
    {
        if(!ReadOnlyMidi.IsDeviceAvailable())throw new InvalidOperationException("Connect GP-200 first. Download and offline conversion still work.");
        switch(Route)
        {
            case "Native NAM":
                if(!(await Mx42Integration.Probe())||!Mx42Integration.Supports(Mx42Capability.NamUpload|Mx42Capability.NamRecovery))throw new NotSupportedException("Matching native NAM upload and recovery firmware is required.");
                return (await Mx42NamService.Slots()).Where(s=>s.CanLoad).Cast<object>().ToArray();
            case "SnapTone":
                var sn=SnapToneSlots.Catalog(await DeviceMidi.ReadCatalogAsync(0x1012));
                if(sn.Count!=10)throw new IOException("Incomplete SnapTone slot catalog.");
                snapCatalog(sn);return sn.Cast<object>().ToArray();
            case "User IR":
                var ir=IrService.Catalog(await DeviceMidi.ReadCatalogAsync(0x1009));
                if(ir.Count!=20)throw new IOException("Incomplete IR slot catalog.");
                irCatalog(ir);return ir.Cast<object>().ToArray();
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
        ClearSlots();
    }
    async Task Work(Func<Task> action)
    {
        if(disposed||busy)return;busy=true;UpdateButtons();BusyChanged?.Invoke();
        try{await action();}catch(OperationCanceledException){status.Text="Cancelled.";}catch(Exception error){status.Text=error.Message;if(action==(Func<Task>)UploadAsync)ClearSlots();}
        finally{busy=false;if(!disposed){UpdateButtons();BusyChanged?.Invoke();}}
    }
    void UpdateButtons()
    {
        browse.IsEnabled=settings.IsEnabled=kind.IsEnabled=models.IsEnabled=!busy;
        web.IsEnabled=!busy;
        download.IsEnabled=!busy&&tone!=null&&models.SelectedItem is Tone3000Model;
        route.IsEnabled=name.IsEnabled=!busy&&downloaded!=null;
        readSlots.IsEnabled=!busy&&downloaded!=null&&Route!=null;
        slots.IsEnabled=!busy&&slots.Items.Count>0;
        confirm.IsEnabled=!busy&&slots.SelectedItem!=null;
        upload.IsEnabled=!busy&&downloaded!=null&&slots.SelectedItem!=null&&confirm.IsChecked==true;
        convert.IsEnabled=!busy&&downloaded!=null&&Route=="SnapTone";
    }
    public void Dispose()
    {
        if(disposed)return;disposed=true;lifetime.Cancel();api.Clear();web.Dispose();lifetime.Dispose();
    }
}
