param([switch]$Pending,[switch]$Publish)
$ErrorActionPreference='Stop'
# The batch controller owns the lock. One unique, short-lived mailbox per menu.
$base=Join-Path $PWD ('.miko-home.'+$env:TransactionId)
function Send-MenuData($suffix,$value){
    # Publish by rename so the menu cannot read a partial result while setup is scanning.
    [IO.File]::WriteAllText("$base.$suffix.tmp",$value)
    [IO.File]::Move("$base.$suffix.tmp","$base.$suffix")
}
if($Publish){
    $deadline=[DateTime]::UtcNow.AddSeconds(10)
    while(![IO.File]::Exists("$base.pid")){
        if([DateTime]::UtcNow -gt $deadline){exit 1}
        Start-Sleep -Milliseconds 50
    }
    $ui=Get-Process -Id ([int][IO.File]::ReadAllText("$base.pid")) -ErrorAction SilentlyContinue
    $data=@{}
    foreach($key in 'SetupSummary','SetupDetails','SetupHint','SetupBlocked','AfapMessage'){
        $data[$key]=[Environment]::GetEnvironmentVariable($key)
    }
    Send-MenuData ready ($data|ConvertTo-Json -Compress)
    if($ui){$ui.WaitForExit()}
    if([IO.File]::Exists("$base.choice")){
        $result=[IO.File]::ReadAllText("$base.choice")
        if($result -match '^[1-6]0$'){exit ([int]$result)}
    }
    exit 1
}
if($Pending){Send-MenuData pid "$PID"}
Add-Type -AssemblyName PresentationFramework
[xml]$xaml=@"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Title="Mikohime | Windows v1.1.5" Width="586" SizeToContent="Height" ResizeMode="CanMinimize" WindowStartupLocation="CenterScreen" Background="#101D29" FontFamily="Segoe UI" Foreground="#F1F6FA" FontSize="15">
 <Window.Resources>
  <Style TargetType="Button">
   <Setter Property="Foreground" Value="White"/><Setter Property="Background" Value="#294258"/>
   <Setter Property="Cursor" Value="Hand"/><Setter Property="Padding" Value="14,9"/>
   <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
    <Border Name="Edge" BorderThickness="2" BorderBrush="Transparent" CornerRadius="6" Background="{TemplateBinding Background}" Padding="{TemplateBinding Padding}">
     <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
    </Border>
    <ControlTemplate.Triggers>
     <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Edge" Property="BorderBrush" Value="White"/></Trigger>
     <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Edge" Property="BorderBrush" Value="#FFCE78"/></Trigger>
     <Trigger Property="IsPressed" Value="True"><Setter TargetName="Edge" Property="Opacity" Value="0.75"/></Trigger>
    </ControlTemplate.Triggers>
   </ControlTemplate></Setter.Value></Setter>
  </Style>
 </Window.Resources>
 <StackPanel Margin="30,24">
  <TextBlock Text="MIKOHIME    /    1.1.5" Foreground="#78DCCC" FontSize="12" FontWeight="Bold"/>
  <TextBlock Text="Set up Starsector" FontSize="29" FontWeight="SemiBold" Margin="0,4,0,18"/>
  <Border CornerRadius="8" Background="#192E40" Padding="18,15">
   <StackPanel>
    <TextBlock Name="Summary" FontSize="18" FontWeight="SemiBold" TextWrapping="Wrap"/>
    <TextBlock Name="Details" Foreground="#BCD0DE" TextWrapping="Wrap" Margin="0,6,0,14"/>
    <TextBlock Name="Afap" Foreground="#78DCCC" TextWrapping="Wrap" Margin="0,0,0,12"/>
    <Button Name="Quick" Tag="10" Foreground="#10262B" Background="#79DFCD" FontWeight="SemiBold" Content="Apply recommended settings"/>
    <TextBlock Name="Hint" Foreground="#B5C9D7" TextWrapping="Wrap" FontSize="13" Margin="0,9,0,0"/>
   </StackPanel>
  </Border>
  <Button Name="Advanced" Tag="20" Content="Advanced setup" Margin="0,14,0,6"/>
  <TextBlock Text="Edit individual settings in the console and review before saving." Foreground="#B5C9D7" FontSize="13" HorizontalAlignment="Center"/>
  <Separator Margin="0,20,0,14" Background="#345069"/>
  <DockPanel LastChildFill="False">
   <Button Name="Tools" Tag="30" Content="Get mods and Java" ToolTip="Install or manage AFAP with F"/>
   <Button Name="Art" Tag="40" Content="Background" Margin="8,0,0,0"/>
   <Button Name="Exit" Tag="50" Content="Exit" DockPanel.Dock="Right"/>
  </DockPanel>
 </StackPanel>
</Window>
"@
$window=[Windows.Markup.XamlReader]::Load([Xml.XmlNodeReader]::new($xaml))
$window.Tag=50
$quick=$window.FindName('Quick')
function Show-Result {
    $window.FindName('Afap').Text="AFAP   /   "+$env:AfapMessage
    $window.FindName('Summary').Text=$env:SetupSummary
    $window.FindName('Details').Text=$env:SetupDetails
    $window.FindName('Hint').Text=$env:SetupHint
    if($env:SetupBlocked -eq 'java'){
        $quick.Content='Choose a Java download'
        $quick.Tag=60
    } elseif($env:SetupBlocked -eq 'memory'){
        $quick.Content='Review memory settings'
        $quick.Tag=20
    }
    $quick.IsEnabled=$true
}
$script:waiting=$Pending.IsPresent
if($Pending){
    $window.FindName('Summary').Text='Calculating recommended settings...'
    $window.FindName('Details').Text='Checking Java, installed components and enabled mods.'
    $window.FindName('Hint').Text='You can select a menu now. Setup waits for the results.'
    $quick.IsEnabled=$false
    $timer=[Windows.Threading.DispatcherTimer]::new()
    $timer.Interval=[TimeSpan]::FromMilliseconds(100)
    $started=[DateTime]::UtcNow
    $timer.Add_Tick({
        if(([DateTime]::UtcNow-$started).TotalMinutes -gt 3){$window.Close();return}
        if(![IO.File]::Exists("$base.ready")){return}
        $timer.Stop()
        $data=[IO.File]::ReadAllText("$base.ready")|ConvertFrom-Json
        foreach($key in 'SetupSummary','SetupDetails','SetupHint','SetupBlocked','AfapMessage'){
            [Environment]::SetEnvironmentVariable($key,$data.$key)
        }
        $script:waiting=$false
        Show-Result
        if($script:requested){$window.Tag=$script:requested;$window.Close()}
    })
    $timer.Start()
}else{Show-Result}
foreach($name in 'Quick','Advanced','Tools','Art','Exit'){
    $window.FindName($name).Add_Click({
        param($sender,$eventArgs)
        if($script:waiting -and $sender.Tag -ne '50'){
            $script:requested=[int]$sender.Tag
            $window.FindName('Hint').Text="Opening $($sender.Content) when checks finish..."
            return
        }
        $window.Tag=[int]$sender.Tag
        $window.Close()
    })
}
$window.Add_PreviewKeyDown({param($sender,$key) if($key.Key -eq 'Escape'){ $window.Close() }})
[void]$window.ShowDialog()
if($Pending){$timer.Stop();Send-MenuData choice "$($window.Tag)"}
exit ([int]$window.Tag)