using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
namespace Gp200.Replica;
public sealed partial class EditorWindow
{
    readonly TextBlock connectionBadge=new(){FontSize=11,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,0,0)};
    readonly StackPanel patchOverview=new();
    Button? nativeNamButton,fxLabButton;
    Action<double>? applyInterfaceScale;
    Tone3000Workspace? toneWorkspace;
    Grid? toneEditorBody;
    ScrollViewer? rigChainViewport;
    TabControl? rigInspector;
    bool toneWorkspaceActive;
    Action? syncToneToolbar;
    static Border Card(UIElement child,int padding=12)=>new(){Child=child,Padding=new Thickness(padding),Background=PanelBrush,BorderBrush=Brush("#3B3935"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(3)};
    Grid BuildModernShell()
    {
        InstallModernStyles();
        var root=new Grid{Margin=new Thickness(8),Background=BackgroundBrush};root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new());root.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var header=new Grid();header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});header.ColumnDefinitions.Add(new());header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});var brand=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};brand.Children.Add(Text("GP-200",21,FontWeights.Bold));brand.Children.Add(connectionBadge);
        var tools=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        liveButton.Click+=async(_,_)=>await ToggleLive();tools.Children.Add(liveButton);
        tools.Children.Add(Button(UiText.T("Deshacer"),()=>History(false)));tools.Children.Add(Button(UiText.T("Rehacer"),()=>History(true)));
        var irButton=Button("Load IR",()=>OpenDevicePanel(()=>new IrImportWindow(()=>DeviceMidi.ReadCatalogAsync(0x1009),async record=>{var response=await DeviceMidi.SendIrAsync(record);if(response.CleanupErrors.Count!=0)throw new IOException(UiText.T("El driver MIDI no se liberó correctamente."));})));tools.Children.Add(irButton);
        tools.Children.Add(Button("Load SnapTone",()=>OpenDevicePanel(()=>new SnapToneImportWindow())));
        var toneButton=Button("TONE3000",()=>SwitchTone3000());tools.Children.Add(toneButton);
        nativeNamButton=Button("Load NAM",()=>{OpenDevicePanel(()=>new Mx42NamWindow());});nativeNamButton.Content="Load NAM";nativeNamButton.Visibility=catalog.IsMx42?Visibility.Visible:Visibility.Collapsed;tools.Children.Add(nativeNamButton);
        fxLabButton=Button("Load FX Lab",()=>OpenDevicePanel(()=>new FxLabWindow()));
        fxLabButton.Visibility=nativeNamButton.Visibility;
        tools.Children.Add(fxLabButton);
        var settingsButton=Button("Settings",()=>{if(toneWorkspaceActive)OpenTone3000Settings();else OpenDevicePanel(()=>new SettingsWindow());});tools.Children.Add(settingsButton);
        foreach(Button action in tools.Children)action.Padding=new Thickness(8,5,8,5);
        Grid.SetColumn(tools,2);header.Children.Add(tools);header.Children.Add(brand);
        sceneToolbar.Toggle.Style=(Style)FindResource("ChainToggle");sceneToolbar.Toggle.FontSize=12;
        sceneToolbar.Execute=ExecuteToolbarScene;sceneToolbar.Failed=e=>{status.Text=e.Message;UiDialogs.Show(this,e.Message,"Scenes");};
        SetupChainControls();var featureSwitches=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,6,0)};featureSwitches.Children.Add(sceneToolbar);featureSwitches.Children.Add(enableChain);Grid.SetColumn(featureSwitches,1);header.Children.Add(featureSwitches);sceneToolbar.Session(catalog.IsMx42,false,null);
        header.RowDefinitions.Add(new(){Height=GridLength.Auto});
        header.RowDefinitions.Add(new(){Height=GridLength.Auto});
        void FitHeader()
        {
            if(header.ActualWidth<=0)return;
            int padding=header.ActualWidth<1290?5:8;
            foreach(Button action in tools.Children)
                if(action.Padding.Left!=padding)action.Padding=new Thickness(padding,5,padding,5);
            bool narrow=header.ActualWidth<brand.DesiredSize.Width+tools.DesiredSize.Width+Math.Max(12,featureSwitches.DesiredSize.Width+12);
            Grid.SetRow(tools,narrow?1:0);
            Grid.SetColumn(tools,narrow?0:2);
            Grid.SetColumnSpan(tools,narrow?3:1);
            tools.Margin=new Thickness(0,narrow?4:0,0,0);
        }
        header.SizeChanged+=(_,_)=>FitHeader();
        featureSwitches.SizeChanged+=(_,_)=>FitHeader();
        tools.SizeChanged+=(_,_)=>FitHeader();
        brand.SizeChanged+=(_,_)=>FitHeader();
        var top=Card(header,7);top.Margin=new Thickness(0,0,0,6);root.Children.Add(top);
        // Rig is the primary workspace: the signal path spans the full editor.
        // Existing editor controls are reparented once, not duplicated.
        var body=new Grid();
        details.RowDefinitions.Add(new(){Height=GridLength.Auto});
        details.RowDefinitions.Add(new());
        var rigHeader=new Grid{Margin=new Thickness(2,0,2,5)};
        rigHeader.ColumnDefinitions.Add(new());
        rigHeader.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        var rigIdentity=new StackPanel();
        title.FontSize=22;title.FontWeight=FontWeights.SemiBold;title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
        subtitle.FontSize=11;subtitle.Foreground=Muted;subtitle.TextWrapping=TextWrapping.NoWrap;subtitle.TextTrimming=TextTrimming.CharacterEllipsis;subtitle.Margin=new Thickness(0,3,0,0);
        rigIdentity.Children.Add(title);rigIdentity.Children.Add(subtitle);rigHeader.Children.Add(rigIdentity);
        var rigActions=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        rigActions.Children.Add(Button("‹",()=>NavigatePreset(-1)));rigActions.Children.Add(Button("›",()=>NavigatePreset(1)));
        var saveRig=Button(UiText.T("Guardar"),SaveRig);saveRig.Background=Brush("#5A482F");saveRig.BorderBrush=Accent;saveRig.ToolTip="Save (Ctrl+S)";rigActions.Children.Add(saveRig);
        rigActions.Children.Add(Button("Patch Settings",OpenPatchSettings));
        Grid.SetColumn(rigActions,1);rigHeader.Children.Add(rigActions);
        var chainHost=rigChainViewport=new ScrollViewer{Content=chain,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
        var chainContents=new StackPanel();chainContents.Children.Add(rigHeader);chainContents.Children.Add(chainOptions);
        chainContents.Children.Add(new Border{Background=Brush("#1B1B19"),BorderBrush=Brush("#36342F"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(3),Padding=new Thickness(4,5,4,4),Child=chainHost});
        var chainCard=Card(chainContents,7);chainCard.Margin=new Thickness(0,0,0,6);details.Children.Add(chainCard);
        chainHost.SizeChanged+=(_,e)=>ResizeChain(e.NewSize.Width);

        var workspace=new Grid();
        workspace.ColumnDefinitions.Add(new(){Width=new GridLength(210)});
        workspace.ColumnDefinitions.Add(new(){Width=new GridLength(6)});
        workspace.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star),MinWidth=280});
        workspace.ColumnDefinitions.Add(new(){Width=new GridLength(6)});
        workspace.ColumnDefinitions.Add(new(){Width=new GridLength(224)});
        var sidebar=Card(BuildWorkspaceSidebar(),0);workspace.Children.Add(sidebar);
        tabs.Background=PanelBrush;tabs.Foreground=TextBrush;tabs.BorderThickness=new Thickness(0);
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));presenter.SetBinding(ContentPresenter.ContentProperty,new System.Windows.Data.Binding("SelectedContent"){RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});tabs.Template=new ControlTemplate(typeof(TabControl)){VisualTree=presenter};
        var effect=Card(tabs,0);Grid.SetColumn(effect,2);workspace.Children.Add(effect);
        var inspector=rigInspector=new TabControl{Background=PanelBrush,BorderThickness=new Thickness(0),Padding=new Thickness(0)};
        var algorithmTab=new TabItem{Header="Models",MinWidth=0,Content=algorithmHost};
        var patch=new StackPanel{Margin=new Thickness(6)};
        patch.Children.Add(presetSummary);
        patch.Children.Add(patchOverview);
        var patchTab=new TabItem{Header="Patch",MinWidth=0,Content=new ScrollViewer{Content=patch,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
        inspector.Items.Add(algorithmTab);inspector.Items.Add(patchTab);
        var inspectorCard=Card(inspector,6);Grid.SetColumn(inspectorCard,4);workspace.Children.Add(inspectorCard);
        Grid.SetRow(workspace,1);details.Children.Add(workspace);body.Children.Add(details);Grid.SetRow(body,1);root.Children.Add(body);
        toneEditorBody=body;
        toneWorkspace=new Tone3000Workspace(OpenTone3000Settings,names=>catalog.UpdateSnapToneNames(names),names=>catalog.UpdateUserIrNames(names)){Visibility=Visibility.Collapsed};
        Grid.SetRow(toneWorkspace,1);root.Children.Add(toneWorkspace);
        syncToneToolbar=()=>{
            bool idle=toneWorkspace?.IsBusy!=true;
            toneButton.Content=toneWorkspaceActive?"Back to Editor":"TONE3000";
            foreach(Button action in tools.Children)
                action.IsEnabled=(!toneWorkspaceActive||(idle&&(action==toneButton||action==settingsButton)))&&(!DemoMode.Enabled||(action!=liveButton&&action!=irButton&&action!=nativeNamButton&&action!=fxLabButton));
            featureSwitches.IsEnabled=!toneWorkspaceActive;
        };
        toneWorkspace.BusyChanged+=()=>syncToneToolbar?.Invoke();
        Closing+=(_,e)=>{if(toneWorkspace.IsBusy){e.Cancel=true;status.Text="Wait for the TONE3000 operation to finish.";return;}};
        Closed+=(_,_)=>toneWorkspace.Dispose();
        status.Foreground=Muted;status.FontSize=11;status.Margin=new Thickness(4,4,0,0);status.Text=UiText.T("Abre tus presets para explorar bloques, parámetros y asignaciones.");Grid.SetRow(status,2);root.Children.Add(status);UpdateModernConnection();syncToneToolbar?.Invoke();return root;
    }
    void SwitchTone3000()
    {
        if(toneWorkspace==null||toneEditorBody==null)return;
        if(toneWorkspace.IsBusy){status.Text="Wait for the TONE3000 operation to finish.";return;}
        if(!toneWorkspaceActive)
        {
            if(liveBusy||livePump||polling||sceneStatusPolling||loadingLibrary||pendingLive!=null||devicePanelOpen){status.Text="Wait for device communication or editing to finish.";return;}
            // Same exclusion as existing device import windows: no background device polling or live writes.
            devicePanelOpen=true;live=null;liveEntry=null;
            liveButton.Content=UiText.T("Conectar · edición en vivo");Title=UiText.T("GP200 Replica · Editor local");
            toneWorkspaceActive=true;toneEditorBody.Visibility=Visibility.Collapsed;toneWorkspace.Visibility=Visibility.Visible;
            syncToneToolbar?.Invoke();_=toneWorkspace.ActivateAsync();
        }
        else
        {
            toneWorkspaceActive=false;toneWorkspace.Visibility=Visibility.Collapsed;toneEditorBody.Visibility=Visibility.Visible;
            devicePanelOpen=false;syncToneToolbar?.Invoke();Render();if(autoConnect)_=TryAutoConnect();
        }
    }
    void OpenTone3000Settings()
    {
        if(toneWorkspace?.IsBusy==true)return;
        OpenDevicePanel(()=>new SettingsWindow(openTone3000:true));
        if(toneWorkspaceActive&&toneWorkspace!=null)_=toneWorkspace.ActivateAsync();
    }
    void UpdateModernConnection(){if(DemoMode.Enabled){connectionBadge.Text="DEMO · offline";connectionBadge.Foreground=Brush("#C6A16B");liveButton.Content="Offline";connectionBadge.ToolTip="Real MIDI communication disabled.";liveButton.IsEnabled=false;UpdateChainInteraction();return;}connectionBadge.Text=(live!=null?"●  GP-200 USB":"○  GP-200 USB")+" · "+(catalog.IsMx42?"Custom":"Stock")+(catalog.IsMx42&&live!=null?" · live":"");connectionBadge.Foreground=live!=null?Brush("#91B29B"):Muted;liveButton.Content=live!=null?"Disconnect":"Connect";liveButton.ToolTip=live!=null?"Disconnect live editing":"Connect GP-200 by USB";connectionBadge.ToolTip=catalog.ProfileStatus;if(nativeNamButton!=null){nativeNamButton.Content="Load NAM";nativeNamButton.Visibility=catalog.IsMx42?Visibility.Visible:Visibility.Collapsed;if(fxLabButton!=null)fxLabButton.Visibility=nativeNamButton.Visibility;}UpdateChainInteraction();}
    void ResizeChain(double width)
    {
        foreach(var ribbon in chain.Children.OfType<ParallelChainRibbon>())ribbon.Resize(width);
        if(width<=0)return;
        var gaps=chain.Children.OfType<StackPanel>().Where(p=>p.Tag is string tag&&tag.StartsWith("chain-gap-")).ToArray();
        var blocks=chain.Children.OfType<StackPanel>().Where(p=>p.Tag is string tag&&tag.StartsWith("chain-module-")).ToArray();
        if(blocks.Length==0)return;
        double gapTotal=0;
        foreach(var gap in gaps){gap.Width=gap.Children.OfType<ChainEndpointHandle>().Any()?22:12;gapTotal+=gap.Width;}
        double blockWidth=Math.Max(56,Math.Floor((width-gapTotal-2)/blocks.Length));
        foreach(var block in blocks)
        {
            block.Width=blockWidth;
            foreach(var selector in block.Children.OfType<ComboBox>())selector.Width=blockWidth;
            foreach(var button in block.Children.OfType<Button>())
            {
                button.Width=blockWidth;
                if(button.Content is StackPanel content)
                    foreach(var icon in content.Children.OfType<Image>())icon.Width=Math.Max(16,blockWidth-8);
            }
        }
    }
    void SaveRig(){if(current==null)return;if(current!=liveEntry&&!current.IsDemo)Export();else _=SaveDevice();}
    void RigShortcuts(object sender,System.Windows.Input.KeyEventArgs e)
    {
        if(toneWorkspaceActive||liveBusy||livePump||loadingLibrary||devicePanelOpen)return;
        var modifiers=System.Windows.Input.Keyboard.Modifiers;
        if(!modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control))return;
        bool typing=e.OriginalSource is System.Windows.Controls.Primitives.TextBoxBase;
        switch(e.Key)
        {
            case System.Windows.Input.Key.F:search.Focus();search.SelectAll();break;
            case System.Windows.Input.Key.Z when !typing:Guard(()=>History(false));break;
            case System.Windows.Input.Key.Y when !typing:Guard(()=>History(true));break;
            case System.Windows.Input.Key.S when modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift):Export();break;
            case System.Windows.Input.Key.S:SaveRig();break;
            default:return;
        }
        e.Handled=true;
    }
    void ScrollActivePresetToTop()
    {
        var entry=current;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>
        {
            if(entry==null||current!=entry||!library.Items.Contains(entry))return;
            library.ScrollIntoView(entry);library.UpdateLayout();
            ScrollViewer? FindScroll(DependencyObject node)
            {
                if(node is ScrollViewer scroll)return scroll;
                for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                    if(FindScroll(VisualTreeHelper.GetChild(node,i)) is ScrollViewer found)return found;
                return null;
            }
            var viewer=FindScroll(library);if(viewer==null)return;
            if(viewer.CanContentScroll)viewer.ScrollToVerticalOffset(library.Items.IndexOf(entry));
            else if(library.ItemContainerGenerator.ContainerFromItem(entry) is FrameworkElement item)
                viewer.ScrollToVerticalOffset(viewer.VerticalOffset+item.TranslatePoint(new Point(),viewer).Y);
        }));
    }
    void InstallModernStyles()
    {
        StyleDialog(this);
    }
    internal static void StyleDialog(Window window)
    {
        window.Background=BackgroundBrush;window.Foreground=TextBrush;window.FontFamily=new FontFamily("Segoe UI");
        var styles=(ResourceDictionary)XamlReader.Parse(EditorTheme.Apply(ModernStyles));foreach(object key in styles.Keys)window.Resources[key]=styles[key];
        if(window is not EditorWindow)CompactDialogStyles(window);
    }
    internal static ContextMenu DarkContextMenu(Window owner)
    {
        var menu=new ContextMenu();foreach(object key in owner.Resources.Keys)menu.Resources[key]=owner.Resources[key];return menu;
    }
    const string ModernStyles="""
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
<SolidColorBrush x:Key="{x:Static SystemColors.WindowBrushKey}" Color="#171716"/>
<SolidColorBrush x:Key="{x:Static SystemColors.WindowTextBrushKey}" Color="#EDECE8"/>
<SolidColorBrush x:Key="{x:Static SystemColors.ControlBrushKey}" Color="#2A2926"/>
<SolidColorBrush x:Key="{x:Static SystemColors.ControlTextBrushKey}" Color="#EDECE8"/>
<SolidColorBrush x:Key="{x:Static SystemColors.MenuBrushKey}" Color="#282724"/>
<SolidColorBrush x:Key="{x:Static SystemColors.MenuTextBrushKey}" Color="#EDECE8"/>
<SolidColorBrush x:Key="{x:Static SystemColors.GrayTextBrushKey}" Color="#A5A39D"/>
<SolidColorBrush x:Key="{x:Static SystemColors.HighlightBrushKey}" Color="#44382A"/>
<SolidColorBrush x:Key="{x:Static SystemColors.HighlightTextBrushKey}" Color="#F5EFE4"/>
<Style TargetType="ScrollBar">
  <Setter Property="Background" Value="#252421"/>
  <Setter Property="Width" Value="10"/>
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="ScrollBar">
        <Border Background="{TemplateBinding Background}" Padding="1">
          <Track x:Name="PART_Track" IsDirectionReversed="True" Orientation="{TemplateBinding Orientation}" Minimum="{TemplateBinding Minimum}" Maximum="{TemplateBinding Maximum}" Value="{TemplateBinding Value}" ViewportSize="{TemplateBinding ViewportSize}">
            <Track.DecreaseRepeatButton>
              <RepeatButton x:Name="back" Command="ScrollBar.PageUpCommand"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template></RepeatButton>
            </Track.DecreaseRepeatButton>
            <Track.Thumb>
              <Thumb><Thumb.Template><ControlTemplate TargetType="Thumb"><Border x:Name="thumb" Background="#69655C" CornerRadius="2"/><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="thumb" Property="Background" Value="#9D9380"/></Trigger><Trigger Property="IsDragging" Value="True"><Setter TargetName="thumb" Property="Background" Value="#C6A16B"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb>
            </Track.Thumb>
            <Track.IncreaseRepeatButton>
              <RepeatButton x:Name="forward" Command="ScrollBar.PageDownCommand"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template></RepeatButton>
            </Track.IncreaseRepeatButton>
          </Track>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property="Orientation" Value="Horizontal"><Setter TargetName="PART_Track" Property="IsDirectionReversed" Value="False"/><Setter TargetName="back" Property="Command" Value="ScrollBar.PageLeftCommand"/><Setter TargetName="forward" Property="Command" Value="ScrollBar.PageRightCommand"/></Trigger>
          <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.35"/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
  <Style.Triggers><Trigger Property="Orientation" Value="Horizontal"><Setter Property="Width" Value="Auto"/><Setter Property="Height" Value="10"/></Trigger></Style.Triggers>
</Style>
<Style TargetType="ListBox"><Setter Property="Background" Value="#222220"/><Setter Property="Foreground" Value="#EDECE8"/><Setter Property="BorderBrush" Value="#45423C"/><Setter Property="BorderThickness" Value="1"/><Setter Property="ScrollViewer.VerticalScrollBarVisibility" Value="Auto"/><Setter Property="ScrollViewer.HorizontalScrollBarVisibility" Value="Disabled"/><Setter Property="ScrollViewer.CanContentScroll" Value="True"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ListBox"><Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}"><ScrollViewer Focusable="False" Padding="{TemplateBinding Padding}"><ItemsPresenter/></ScrollViewer></Border></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType="Button"><Setter Property="Background" Value="#2E2D2A"/><Setter Property="BorderBrush" Value="#44413A"/><Setter Property="Foreground" Value="#EDECE8"/><Setter Property="Padding" Value="10,6"/><Setter Property="Margin" Value="0,0,4,0"/><Setter Property="Cursor" Value="Hand"/><Setter Property="FontSize" Value="12"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border x:Name="b" CornerRadius="3" BorderThickness="1" BorderBrush="{TemplateBinding BorderBrush}" Background="{TemplateBinding Background}" Padding="{TemplateBinding Padding}"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="#9B8C72"/></Trigger><Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="#C6A16B"/></Trigger><Trigger Property="IsPressed" Value="True"><Setter TargetName="b" Property="Background" Value="#54442F"/></Trigger><Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.4"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType="TextBox"><Setter Property="Foreground" Value="#EDECE8"/><Setter Property="Background" Value="#1B1B19"/><Setter Property="CaretBrush" Value="#C6A16B"/><Setter Property="SelectionBrush" Value="#5B4931"/><Setter Property="BorderBrush" Value="#45423C"/><Setter Property="BorderThickness" Value="1"/><Setter Property="Padding" Value="6,4"/><Setter Property="FontSize" Value="12"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="TextBox"><Border x:Name="b" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="3" Padding="{TemplateBinding Padding}"><ScrollViewer x:Name="PART_ContentHost"/></Border><ControlTemplate.Triggers><Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="b" Property="BorderBrush" Value="#C6A16B"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType="ComboBox"><Setter Property="Foreground" Value="#EDECE8"/><Setter Property="Background" Value="#2A2926"/><Setter Property="FontSize" Value="11"/><Setter Property="Padding" Value="7,5"/><Setter Property="MinHeight" Value="26"/><Setter Property="ScrollViewer.HorizontalScrollBarVisibility" Value="Disabled"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ComboBox"><Grid><ToggleButton Focusable="False" IsChecked="{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}"><ToggleButton.Template><ControlTemplate TargetType="ToggleButton"><Border Background="#2A2926" BorderBrush="#45423C" BorderThickness="1" CornerRadius="3"/></ControlTemplate></ToggleButton.Template></ToggleButton><Grid IsHitTestVisible="False" Margin="7,4"><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width="12"/></Grid.ColumnDefinitions><ContentPresenter Content="{TemplateBinding SelectionBoxItem}" ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}" ContentTemplateSelector="{TemplateBinding ItemTemplateSelector}" ContentStringFormat="{TemplateBinding SelectionBoxItemStringFormat}" VerticalAlignment="Center"/><TextBlock Grid.Column="1" Text="⌄" Foreground="#A9A69E"/></Grid><Popup x:Name="PART_Popup" IsOpen="{TemplateBinding IsDropDownOpen}" Placement="Bottom" AllowsTransparency="True" Focusable="False"><Border Background="#282724" BorderBrush="#504C44" BorderThickness="1" CornerRadius="3" MinWidth="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}" MaxHeight="320"><ScrollViewer><ItemsPresenter/></ScrollViewer></Border></Popup></Grid><ControlTemplate.Triggers><Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.4"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType="ComboBoxItem"><Setter Property="Foreground" Value="#EDECE8"/><Setter Property="Padding" Value="8,5"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ComboBoxItem"><Border x:Name="b" Background="Transparent" CornerRadius="3" Padding="{TemplateBinding Padding}"><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property="IsHighlighted" Value="True"><Setter TargetName="b" Property="Background" Value="#4D4232"/></Trigger><Trigger Property="IsSelected" Value="True"><Setter TargetName="b" Property="Background" Value="#4D4232"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<DataTemplate x:Key="AlgorithmChoice">
  <DockPanel ToolTip="{Binding Name}">
    <TextBlock x:Name="origin" DockPanel.Dock="Right" Text="FX LAB" Visibility="Collapsed"
               Margin="8,0,0,0" VerticalAlignment="Center" FontSize="10" FontWeight="SemiBold" Foreground="#C6A16B"/>
    <TextBlock Text="{Binding Name}" VerticalAlignment="Center" TextTrimming="CharacterEllipsis"/>
  </DockPanel>
  <DataTemplate.Triggers>
    <DataTrigger Binding="{Binding IsFxLab}" Value="True">
      <Setter TargetName="origin" Property="Visibility" Value="Visible"/>
    </DataTrigger>
  </DataTemplate.Triggers>
</DataTemplate>
<Style TargetType="ListBoxItem"><Setter Property="Foreground" Value="#DAD8D1"/><Setter Property="Padding" Value="7,5"/><Setter Property="Margin" Value="0,1"/><Setter Property="HorizontalContentAlignment" Value="Stretch"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ListBoxItem"><Border x:Name="b" Background="Transparent" CornerRadius="2" BorderThickness="1" BorderBrush="Transparent" Padding="{TemplateBinding Padding}"><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Background" Value="#35332F"/></Trigger><Trigger Property="IsSelected" Value="True"><Setter TargetName="b" Property="Background" Value="#44382A"/><Setter TargetName="b" Property="BorderBrush" Value="#AE8956"/><Setter Property="Foreground" Value="#F5EFE4"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key="ChainToggle" TargetType="CheckBox"><Setter Property="Foreground" Value="#BDB9B0"/><Setter Property="FontSize" Value="10"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="CheckBox"><StackPanel Orientation="Horizontal"><Border x:Name="b" Width="28" Height="15" CornerRadius="7" Background="#44413A"><Ellipse x:Name="dot" Width="9" Height="9" Margin="3" HorizontalAlignment="Left" Fill="#BDB9B0"/></Border><ContentPresenter Margin="5,0,0,0" VerticalAlignment="Center"/></StackPanel><ControlTemplate.Triggers><Trigger Property="IsChecked" Value="True"><Setter TargetName="b" Property="Background" Value="#826740"/><Setter TargetName="dot" Property="HorizontalAlignment" Value="Right"/><Setter TargetName="dot" Property="Fill" Value="#F3E9D5"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType="Slider"><Setter Property="MinHeight" Value="20"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Slider"><Grid Background="Transparent" MinHeight="20"><Track x:Name="PART_Track" Minimum="{TemplateBinding Minimum}" Maximum="{TemplateBinding Maximum}" Value="{TemplateBinding Value}" IsDirectionReversed="{TemplateBinding IsDirectionReversed}"><Track.DecreaseRepeatButton><RepeatButton Command="Slider.DecreaseLarge"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="#B49462" Height="4" CornerRadius="2"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton><Track.Thumb><Thumb Width="12" Height="12"><Thumb.Template><ControlTemplate TargetType="Thumb"><Ellipse Fill="#DDD9CD" Stroke="#B08C58" StrokeThickness="1"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Command="Slider.IncreaseLarge"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="#45413A" Height="4" CornerRadius="2"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton></Track></Grid></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType="ContextMenu"><Setter Property="Background" Value="#282724"/><Setter Property="Foreground" Value="#EDECE8"/><Setter Property="BorderBrush" Value="#504C44"/></Style>
<Style TargetType="MenuItem"><Setter Property="Foreground" Value="#EDECE8"/><Setter Property="Background" Value="Transparent"/><Setter Property="Padding" Value="8,6"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="MenuItem"><Border x:Name="item" Background="{TemplateBinding Background}" CornerRadius="3" Padding="{TemplateBinding Padding}"><Grid><Grid.ColumnDefinitions><ColumnDefinition Width="18"/><ColumnDefinition Width="*"/><ColumnDefinition Width="18"/></Grid.ColumnDefinitions><TextBlock x:Name="check" Text="✓" Visibility="Collapsed" Foreground="#C6A16B"/><ContentPresenter Grid.Column="1" ContentSource="Header" RecognizesAccessKey="True" VerticalAlignment="Center" Margin="2,0,12,0"/><TextBlock x:Name="arrow" Grid.Column="2" Text="›" Visibility="Collapsed" Foreground="#BDB9B0"/><Popup x:Name="PART_Popup" IsOpen="{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}" Placement="Right" AllowsTransparency="True" Focusable="False" PopupAnimation="None"><Border Background="#282724" BorderBrush="#504C44" BorderThickness="1" CornerRadius="3" Padding="3"><ScrollViewer MaxHeight="600" VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled"><ItemsPresenter KeyboardNavigation.DirectionalNavigation="Cycle"/></ScrollViewer></Border></Popup></Grid></Border><ControlTemplate.Triggers><Trigger Property="HasItems" Value="True"><Setter TargetName="arrow" Property="Visibility" Value="Visible"/></Trigger><Trigger Property="IsHighlighted" Value="True"><Setter TargetName="item" Property="Background" Value="#4D4232"/></Trigger><Trigger Property="IsSubmenuOpen" Value="True"><Setter TargetName="item" Property="Background" Value="#4D4232"/></Trigger><Trigger Property="IsChecked" Value="True"><Setter TargetName="check" Property="Visibility" Value="Visible"/></Trigger><Trigger Property="IsEnabled" Value="False"><Setter Property="Foreground" Value="#A5A39D"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType="Separator"><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Separator"><Border Background="#504C44" Height="1" Margin="6,4"/></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType="TabControl"><Setter Property="Background" Value="#222220"/><Setter Property="Foreground" Value="#EDECE8"/><Setter Property="BorderThickness" Value="0"/></Style>
<Style TargetType="TabItem"><Setter Property="Foreground" Value="#B6B2AA"/><Setter Property="Padding" Value="10,6"/><Setter Property="Margin" Value="3,2"/><Setter Property="MinWidth" Value="125"/><Setter Property="FontSize" Value="12"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="TabItem"><Border x:Name="b" Background="#272622" CornerRadius="3" Padding="{TemplateBinding Padding}"><ContentPresenter ContentSource="Header"/></Border><ControlTemplate.Triggers><Trigger Property="IsSelected" Value="True"><Setter TargetName="b" Property="Background" Value="#494033"/><Setter Property="Foreground" Value="#F2EBDE"/></Trigger><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Background" Value="#37342E"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>
""";
}
