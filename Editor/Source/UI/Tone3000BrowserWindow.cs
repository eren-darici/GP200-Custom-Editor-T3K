using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Gp200.Replica;

internal sealed class Tone3000BrowserWindow:Window
{
    readonly WebView2 web=new();
    internal Uri? Callback {get;private set;}
    internal string? Failure {get;private set;}
    bool closed;
    internal Tone3000BrowserWindow(Tone3000OAuth flow)
    {
        Title="Browse TONE3000";Width=1050;Height=750;MinWidth=650;MinHeight=500;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Content=web;
        Loaded+=async(_,_)=>{
            try
            {
                var environment=await CoreWebView2Environment.CreateAsync(userDataFolder:Path.Combine(AppPaths.Root,"TONE3000","WebView2"));
                if(closed)return;
                await web.EnsureCoreWebView2Async(environment);
                if(closed)return;
                web.CoreWebView2.Settings.IsWebMessageEnabled=false;
                web.CoreWebView2.Settings.AreDevToolsEnabled=false;
                web.CoreWebView2.NavigationStarting+=(_,args)=>{
                    if(Uri.TryCreate(args.Uri,UriKind.Absolute,out var uri)&&flow.IsCallback(uri))
                    {
                        args.Cancel=true;
                        Callback=uri;
                        Dispatcher.BeginInvoke(new Action(()=>{if(!closed)Close();}));
                    }
                };
                web.CoreWebView2.DownloadStarting+=(_,args)=>args.Cancel=true;
                web.Source=flow.Authorize;
            }
            catch(Exception){if(!closed){Failure="Could not initialize the TONE3000 browser. Install or update the Microsoft Edge WebView2 Runtime.";Close();}}
        };
        Closed+=(_,_)=>{closed=true;web.Dispose();};
    }
}

internal sealed class Tone3000Window:Window
{
    readonly TextBox clientId=new(){MinWidth=300};
    readonly TextBox redirect=new(){Text=Tone3000OAuth.DefaultRedirect,MinWidth=300};
    readonly ComboBox kind=new(){ItemsSource=new Tone3000Selection[]{
        new("nam","2","NAM · A2"),new("nam","1","NAM · A1"),new("nam","custom","NAM · custom"),new("ir","","Cabinet / IR")},SelectedIndex=0};
    readonly ComboBox models=new(){MinWidth=300};
    readonly TextBlock toneLabel=new(){Text="Select a tone from TONE3000.",TextWrapping=TextWrapping.Wrap};
    readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap};
    readonly Button browse=new(){Content="Browse TONE3000"},download=new(){Content="Download selected model",IsEnabled=false};
    readonly Button native=new(){Content="Open native NAM loader",IsEnabled=false},snap=new(){Content="Open SnapTone / convert offline",IsEnabled=false},ir=new(){Content="Open IR loader",IsEnabled=false};
    readonly Tone3000Client api=new();
    readonly Action<Window,string> openNative,openSnap,openIr;
    readonly CancellationTokenSource lifetime=new();
    Tone3000Tone? tone;
    Tone3000Download? downloaded;
    bool busy;

    internal Tone3000Window(Action<Window,string> openNative,Action<Window,string> openSnap,Action<Window,string> openIr)
    {
        this.openNative=openNative;this.openSnap=openSnap;this.openIr=openIr;
        EditorWindow.StyleDialog(this);Title="TONE3000 · GP-200";Width=700;SizeToContent=SizeToContent.Height;MaxHeight=850;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var panel=new StackPanel{Margin=new Thickness(18)};Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        panel.Children.Add(new TextBlock{Text="TONE3000",FontSize=24,FontWeight=FontWeights.SemiBold});
        panel.Children.Add(new TextBlock{Text="Browse the TONE3000 community catalog, select a capture, then prepare it for your GP-200. This is an independent integration prototype.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,12)});
        var keyHint=new TextBlock{Text="Publishable key (client_id)",TextWrapping=TextWrapping.Wrap};panel.Children.Add(keyHint);panel.Children.Add(clientId);
        panel.Children.Add(new TextBlock{Text="OAuth callback (must match your TONE3000 API settings)",Margin=new Thickness(0,8,0,4)});panel.Children.Add(redirect);
        clientId.Text=Environment.GetEnvironmentVariable("TONE3000_CLIENT_ID")??"";
        panel.Children.Add(new TextBlock{Text="Capture format",Margin=new Thickness(0,8,0,4)});panel.Children.Add(kind);
        var browseRow=new WrapPanel{Margin=new Thickness(0,8,0,8)};browseRow.Children.Add(browse);
        var settings=new Button{Content="TONE3000 API documentation"};settings.Click+=(_,_)=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://www.tone3000.com/api"){UseShellExecute=true});browseRow.Children.Add(settings);panel.Children.Add(browseRow);
        panel.Children.Add(new Separator());panel.Children.Add(toneLabel);panel.Children.Add(models);panel.Children.Add(download);
        var importRow=new WrapPanel{Margin=new Thickness(0,10,0,4)};importRow.Children.Add(native);importRow.Children.Add(snap);importRow.Children.Add(ir);panel.Children.Add(importRow);panel.Children.Add(status);
        browse.Click+=async(_,_)=>await Work(BrowseAsync);download.Click+=async(_,_)=>await Work(DownloadAsync);
        models.SelectionChanged+=(_,_)=>{downloaded=null;UpdateButtons();};
        native.Click+=(_,_)=>Import(openNative);snap.Click+=(_,_)=>Import(openSnap);ir.Click+=(_,_)=>Import(openIr);
        Closing+=(_,e)=>{if(busy){e.Cancel=true;status.Text="Wait for the current TONE3000 operation to finish.";return;}lifetime.Cancel();};Closed+=(_,_)=>{api.Clear();lifetime.Dispose();};
    }
    async Task BrowseAsync()
    {
        if(kind.SelectedItem is not Tone3000Selection selection)return;
        var flow=new Tone3000OAuth(clientId.Text,redirect.Text,selection);
        var browser=new Tone3000BrowserWindow(flow){Owner=this};browser.ShowDialog();
        if(browser.Failure!=null)throw new InvalidOperationException(browser.Failure);
        if(browser.Callback==null){status.Text="Selection cancelled.";return;}
        var (code,id)=flow.ReadCallback(browser.Callback);
        tone=null;downloaded=null;models.ItemsSource=null;toneLabel.Text="Loading selected tone…";
        await api.AuthorizeAsync(flow,code,lifetime.Token);
        var selectedTone=await api.ToneAsync(id,lifetime.Token);
        if(selectedTone.Format!=selection.Format)throw new InvalidDataException("Unexpected tone format returned by TONE3000.");
        var selectedModels=await api.ModelsAsync(id,selection,lifetime.Token);
        tone=selectedTone;
        toneLabel.Text=$"{tone.Title} · @{tone.Creator} · {tone.Gear} · {tone.Format.ToUpperInvariant()}";
        models.ItemsSource=selectedModels;models.SelectedIndex=selectedModels.Count>0?0:-1;
        status.Text=selectedModels.Count==0?"No models for this format / architecture.":"Select a model to download.";
    }
    async Task DownloadAsync()
    {
        if(tone==null||models.SelectedItem is not Tone3000Model model)return;
        downloaded=null;status.Text="Downloading selected model…";
        downloaded=await api.DownloadAsync(tone,model,lifetime.Token);
        status.Text=$"Downloaded: {Path.GetFileName(downloaded.Path)}\nRoute: {downloaded.Route}\nSaved locally. No device write was performed.";
    }
    void Import(Action<Window,string> open)
    {
        if(busy||downloaded==null)return;
        try{open(this,downloaded.Path);}catch(Exception error){status.Text=error.Message;}
    }
    async Task Work(Func<Task> action)
    {
        if(busy)return;busy=true;UpdateButtons();
        try{await action();}catch(OperationCanceledException){status.Text="Cancelled.";}catch(Exception error){status.Text=error.Message;}
        finally{busy=false;if(IsLoaded)UpdateButtons();}
    }
    void UpdateButtons()
    {
        browse.IsEnabled=kind.IsEnabled=clientId.IsEnabled=redirect.IsEnabled=models.IsEnabled=!busy;
        download.IsEnabled=!busy&&tone!=null&&models.SelectedItem is Tone3000Model;
        bool nam=downloaded!=null&&Path.GetExtension(downloaded.Path)==".nam";
        snap.IsEnabled=!busy&&nam;
        native.IsEnabled=!busy&&nam&&downloaded!.NativeCompatible;
        ir.IsEnabled=!busy&&downloaded!=null&&Path.GetExtension(downloaded.Path)==".wav";
    }
}
