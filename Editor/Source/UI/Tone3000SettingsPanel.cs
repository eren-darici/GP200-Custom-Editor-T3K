using System.Windows;
using System.Windows.Controls;

namespace Gp200.Replica;

internal sealed class Tone3000SettingsPanel:StackPanel
{
    internal Tone3000SettingsPanel()
    {
        var key=new TextBox{MinWidth=300};
        var redirect=new TextBox{Text=Tone3000OAuth.DefaultRedirect,MinWidth=300};
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,0)};
        Children.Add(new TextBlock{Text="TONE3000 API",FontSize=20,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,10)});
        Children.Add(new TextBlock{Text="Enter your publishable client ID from your TONE3000 account. Never enter the secret API key. Settings are saved locally.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});
        Children.Add(new TextBlock{Text="Publishable key (client_id)"});Children.Add(key);
        Children.Add(new TextBlock{Text="OAuth callback (match the registered redirect URI)",Margin=new Thickness(0,12,0,4)});Children.Add(redirect);
        var actions=new WrapPanel{Margin=new Thickness(0,12,0,0)};
        var save=new Button{Content="Save TONE3000 settings"};
        save.Click+=(_,_)=>{try{new Tone3000Preferences(key.Text,redirect.Text).Save();status.Text="Saved. Open TONE3000 in the editor to browse.";}catch(Exception error){status.Text=error.Message;}};
        var docs=new Button{Content="TONE3000 API documentation"};
        docs.Click+=(_,_)=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://www.tone3000.com/api"){UseShellExecute=true});
        actions.Children.Add(save);actions.Children.Add(docs);Children.Add(actions);Children.Add(status);
        try{var prefs=Tone3000Preferences.Load();key.Text=prefs.ClientId;redirect.Text=prefs.RedirectUri;}
        catch(Exception){status.Text="Could not read saved settings. Enter the publishable key and save again.";}
    }
}
