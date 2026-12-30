using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

internal partial class Mikohime {
    void QuickSetup(Panel panel){
        if(classic){
            var row=Row(panel);
            foreach(int id in new[]{1,2,3,6,7})Btn(row,names[id],()=>Show(id));
            return;
        }
        var links=new System.Windows.Controls.Primitives.UniformGrid{Columns=5,Margin=new Thickness(0,12,0,0)};
        panel.Children.Add(links);
        foreach(int id in new[]{1,2,3,6,7}){
            var tile=Btn(links,names[id],()=>Show(id));
            System.Windows.Automation.AutomationProperties.SetName(tile,names[id]);
            tile.Margin=new Thickness(0);
            tile.Padding=new Thickness(1,11,1,10);
            tile.Background=ColorOf("#22232E");
            tile.BorderThickness=new Thickness(id==1?1:0,1,1,1);
            var icon=Glyph(id,21,(Brush)w.FindResource("Accent"));
            var label=new TextBlock{Text=names[id],FontSize=13,Margin=new Thickness(0,7,0,0),HorizontalAlignment=HorizontalAlignment.Center};
            tile.Content=new StackPanel{Children={icon,new Viewbox{StretchDirection=StretchDirection.DownOnly,Child=label}}};
        }
    }
    void GameSummary(Panel box){
        if(classic){
            Text(box,"Java "+Tx("JAVA_VERSION")+"     /     "+Tx("HEAP_MIB")+" MiB maximum     /     "+Tx("LOGGING")+" logging",16,mint,true,14);
            Text(box,Tx("JAVA")+"   •   "+(Tx("FAST_RENDERING")=="1"?"Fast Rendering on":"Standard rendering"),14,soft,false,6);
            return;
        }
        var stats=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,14,0,0)};
        box.Children.Add(stats);
        var values=new[]{Tx("JAVA_VERSION"),Tx("HEAP_MIB")+" MiB",Tx("LOGGING")};
        var labels=new[]{"JAVA","MAXIMUM HEAP","LOGGING"};
        for(int i=0;i<labels.Length;i++){
            var column=new StackPanel();
            stats.Children.Add(new Border{Child=column,BorderBrush=rule,BorderThickness=new Thickness(i==0?0:1,0,0,0),Padding=new Thickness(i==0?0:18,0,0,0)});
            Text(column,labels[i],12,soft).FontFamily=new FontFamily("Consolas");
            Text(column,values[i],18,ivory,true,2).FontFamily=(FontFamily)w.FindResource("Display");
        }
        Text(box,Tx("JAVA")+"   •   "+(Tx("FAST_RENDERING")=="1"?"Fast Rendering on":"Standard rendering"),13,soft,false,9);
    }
    StackPanel homePanel;
    void Home(){
        homePanel=new StackPanel();body.Children.Add(homePanel);
        HomeSetup();
        HomeDownloads();
    }
    void HomeSetup(){
        homePanel.Children.Clear();
        Header("Set up Starsector",demo?"Try the menus or choose your game.":game);
        bool missing=Tx("JAVA")=="";
        var box=demo?Card("",parent:homePanel):Card(missing?"Choose a Java runtime":fromDisk?"Saved settings loaded":"Draft settings",
            missing?"Use a local Java folder or install a supported JDK from Downloads.":
            fromDisk?"Started from Miko_Simple.txt. Your edits stay in this window until you apply them.":"Review your settings before creating the launchers.",homePanel);
        if(loadNotes!="")Text(box,loadNotes,14,amber,false,10);
        string paths=AgentPathNotice();
        if(paths!="")Text(box,paths,14,mint,false,10);
        bool saved=!demo&&File.Exists(Path.Combine(game,"Miko_Simple.txt"));
        if(demo&&classic){
            SectionTitle(box,"Connect your game");
            Text(box,Package.GameSelectionHelp,14,soft,false,6);
            Btn(box,"Choose game file",Choose,true).Margin=new Thickness(0,17,0,1);
        }else if(demo){
            var setup=new DockPanel{Margin=new Thickness(0,5,0,5)};
            box.Children.Add(setup);
            var pick=Btn(setup,"Choose game file",Choose,true);
            DockPanel.SetDock(pick,Dock.Right);pick.VerticalAlignment=VerticalAlignment.Center;
            pick.Margin=new Thickness(18,0,0,0);pick.Padding=new Thickness(18,10,18,10);
            var info=new StackPanel();setup.Children.Add(info);
            SectionTitle(info,"Connect your game");
            Text(info,Package.GameSelectionHelp,14,soft,false,6);
        }
        else if(missing){
            var actions=Row(box);
            Btn(actions,"Get Java",()=>Show(7),true);
            if(saved)Btn(actions,"Reload saved settings",ReloadSaved);
        }
        else {
            GameSummary(box);
            if(receipt!="")Text(box,receipt,13,mint,false,10);
            var actions=Row(box);
            Btn(actions,"Edit settings",()=>Show(1),classic);
            if(saved)Btn(actions,"Reload saved settings",ReloadSaved);
            Btn(actions,"Use recommendations",()=>{if(Confirm("Use recommendations","Replace this draft with the recommended settings?")){Reset();Show(0);}});
        }
        var choices=Card("Advanced setup",parent:homePanel);
        QuickSetup(choices);
        if(!demo){
            if(lastBackup!="")Btn(Row(choices),"Open installation backup",()=>Open(lastBackup));
            Footer("Applied settings take effect on your next launch.","Review and Apply Settings",Review,"Rescan",Rescan);
        }else Footer("Sample values only. Saving and installation tools are disabled.","Explore advanced setup",()=>Show(1));
    }
    void Java(){
        Header("Java & memory","Choose the Java runtime and memory limit.");
        var box=Card("Java runtime");
        var versions=scan.Java;
        if(versions.Count==0)Text(box,"No supported Java installation found.",14,amber);
        else Select(box,versions.Select(x=>"Java "+x[3]+"    /    "+x[1]).ToArray(),versions.FindIndex(x=>x[1]==Tx("JAVA")),i=>{
            var j=versions[i];
            if(demo){Set("JAVA",j[1]);Set("JAVA_VERSION",j[2]);Show(1);}
            else ChangeJava(j[1],null);
        });
        var row=Row(box);Btn(row,"Browse for java.exe",BrowseJava);Btn(row,"Get Java",()=>Show(7));
        Text(box,"Choose bin\\java.exe from a trusted local Windows x64 JDK, Java 17 or newer.",13,soft,false,10);
        if(dedicated)Toggle(box,"Use compatibility profile instead of the Java "+Tx("JAVA_VERSION")+" preset","COMPAT",true,true);
        if(compatibility)Text(box,"Compatibility profile uses your JVM’s default collector unless you choose one in Performance. Java 28 agents are off.",13,soft,false,6);
        var mem=Card("Maximum heap","Java uses system RAM. Enter a whole number of MiB. 1 GiB equals 1,024 MiB.");
        if(scan.Number("RecommendedHeapMiB")>0)
            Text(mem,"Recommended RAM (Java heap)    "+scan.Get("RecommendedHeapMiB")+" MiB",15,mint,true,10);
        var input=Entry(mem,Tx("HEAP_MIB"),v=>{manualHeap=true;Set("HEAP_MIB",v);});
        row=Row(mem);
        if(scan.Number("RecommendedHeapMiB")>0)Btn(row,"Use recommended",()=>input.Text=scan.Get("RecommendedHeapMiB"),true);
        foreach(int gb in new[]{4,6,8,12,16})Btn(row,gb+" GiB",()=>input.Text=(gb*1024).ToString());
        var hint=Text(mem,"",13,soft,false,10);
        Action update=()=>{string issue=MemoryWarning();hint.Text=issue!=""?issue:scan.Get("HeapEvidence","Adjust the limit to leave memory for Windows and other applications.");hint.Foreground=issue==""?soft:amber;};
        input.TextChanged+=(s,e)=>update();update();
        if(modern){
            box=Card("Starting heap","Balanced starts at 25%, efficient at 12.5%. Performance allocates the full heap and pre-touches memory.");
            Choice(box,"MEMORY_MODE",new[]{"balanced","efficient","performance"},new[]{"Balanced","Efficient","Performance"});
            Text(box,"Custom starting heap in MiB   •   leave blank for automatic",13,soft,false,9);
            Entry(box,Tx("INITIAL_MIB"),v=>Set("INITIAL_MIB",v));
            Choice(box,"PRETOUCH",new[]{"","1","0"},new[]{"Pre-touch • follow profile","Pre-touch • on","Pre-touch • off"});
        }
    }
    async void ChangeJava(string name,string custom){
        await Work("Checking Java","Updating memory advice for the selected runtime.",async()=>{await Refresh(name,custom);});
        Show(1);
    }
    async void BrowseJava(){
        var dialog=new OpenFileDialog{Title="Choose the runtime's bin\\java.exe",Filter="Java executable|java.exe",InitialDirectory=game??pendingRoot??Package.Home};
        if(dialog.ShowDialog(w)!=true)return;
        try{
            if(demo&&pendingRoot==null){
                var pick=GamePicker();
                pick.Title="Choose the Starsector installation for this JDK";
                if(pick.ShowDialog(w)!=true)return;
                await Connect(Package.GameFolderForLauncher(pick.FileName));
                if(demo&&pendingRoot==null)return;
            }
            await UseJavaFile(dialog.FileName);
        }catch(Exception ex){Error(ex.Message);}
    }
    internal async Task UseJavaFile(string path){
        if(pendingRoot!=null&&scanning)await connecting;
        if(!demo){
            if(pendingRoot!=null){
                if(!Confirm("Keep current game","Cancel the game switch and use this JDK for "+game+"?"))return;
                ClearScan();
            }
            string selected=SelectJavaFile(path);
            await Work("Checking Java","Updating memory advice for the selected runtime.",()=>Refresh(selected,selected));
            Show(1);
            return;
        }
        if(openingScan==null)throw new IOException("Complete the game scan before selecting a JDK.");
        // The preview contains sample data. Keep only edits the player made.
        // Probe first so an invalid selection leaves the preview and scan intact.
        string home=SelectJavaFile(path);
        var edits=draft.Except(previewDefaults).ToArray();
        bool heapEdited=manualHeap;
        string heap=Tx("HEAP_MIB");
        Waiting(true,"Checking Java","Updating memory advice for the selected runtime.");
        try{
            var data=await ProbeJava(pendingRoot,home,home);
            var result=openingScan;
            ClearScan(restorePage:false);
            result.Load(1);
            foreach(var pair in edits)draft[pair.Key]=pair.Value;
            if(heapEdited){manualHeap=true;Set("HEAP_MIB",heap);}
            UseSnapshot(data,home);
            Show(1);
        }finally{Waiting(false);}
    }
    internal string SelectJavaFile(string path){
        string root=game??pendingRoot;
        if(root==null)throw new IOException("Choose a game before selecting a launcher runtime.");
        string folder=JavaFolder(path,root);
        if(Path.IsPathRooted(folder))JavaApproval(folder).Save(true);
        return folder;
    }
    static string JavaFolder(string path,string root){
        if(!Package.LocalPath(path))throw new IOException("Select a JDK on a local drive.");
        var file=new FileInfo(path);
        var home=file.Directory.Parent;
        if(!file.Name.Equals("java.exe",StringComparison.OrdinalIgnoreCase)||home==null||home.Parent==null||
           !file.Directory.Name.Equals("bin",StringComparison.OrdinalIgnoreCase))
            throw new IOException("Select the JDK’s bin\\java.exe file.");
        string folder=home.Parent.FullName.Equals(root,StringComparison.OrdinalIgnoreCase)?home.Name:home.FullName;
        if(!Engine.JavaFiles(root,folder))throw new IOException("Select a local JDK without folder links or shell special characters in its path.");
        return folder;
    }
    internal static string AvailableMemoryWarning(Fields data,int heap){
        if(!data.ContainsKey("AvailableHeapBudgetMiB")||heap<=data.Number("AvailableHeapBudgetMiB"))return "";
        return "Low available RAM at last scan ("+data.Get("AvailableMemoryMiB")+" MiB). Close other apps and rescan before launching.";
    }
    string MemoryWarning(){
        int n=draft.Number("MIKO_HEAP_MIB");
        if(n<512||n>1048576)return "Enter a maximum from 512 to 1,048,576 MiB.";
        if(scan.Number("SafeHeapMiB")>0 && n>scan.Number("SafeHeapMiB") || scan.Number("PhysicalMemoryMiB")>0 && n>=scan.Number("PhysicalMemoryMiB"))return "This exceeds the available RAM budget. Lower the limit to avoid paging or startup failure.";
        if(Regex.IsMatch(scan.Get("HeapEvidence"),"fallback|INSUFFICIENT RAM",RegexOptions.IgnoreCase))return "The automatic budget could not be confirmed. Check available RAM before applying.";
        string warning=AvailableMemoryWarning(scan,n);
        if(warning!="")return warning;
        if(n>scan.Number("RecommendedHeapMiB"))return "Above the recommended "+scan.Get("RecommendedHeapMiB")+" MiB. Leave enough memory for Windows.";
        return "";
    }
    void Performance(){
        Header("Performance","Tune CPU use and Java’s memory management.");
        if(modern){
            var box=Card("Garbage collector","Shenandoah is the Java 28 default. If your runtime does not support it, choose G1.");
            CollectorChoice(box,new[]{"g1","zgc","shenandoah"},new[]{"G1","ZGC   •   Experimental","Shenandoah   •   Recommended"});
        }else if(compatibility){
            var box=Card("Garbage collector","Choose the JDK default for maximum compatibility. Review checks whether this runtime accepts your selection.");
            CollectorChoice(box,new[]{"default","g1","zgc","shenandoah"},new[]{"JDK default","G1","ZGC","Shenandoah"});
        }else Card("Java preset","Enable the compatibility profile in Java & memory to choose a collector.");
        var cpu=Card("CPU & system memory",scan.Get("LogicalProcessorCount","Unknown")+" logical processors detected.");
        Toggle(cpu,"Low-core mode","LOW_CORE",true,true);
        Toggle(cpu,"Older CPU compatibility   •   disable AVX","OLD_CPU",Tx("LOW_CORE")=="1");
        Toggle(cpu,"Windows large pages","LARGE_PAGES",scan.Get("LargePagesPrivilegeStatus").StartsWith("Assigned"));
        Text(cpu,"Lock pages in memory privilege    /    "+scan.Get("LargePagesPrivilegeStatus","Unknown"),13,soft,false,6);
        JvmFlagControls();
    }
    string Installed(string id){
        if(id=="ResourceCache"&&!scan.Yes(id+"Available")&&scan.Yes(id+"FilesPresent"))return "Invalid agent. Check Downloads.";
        if(id=="VramOptimizer"){
            if(scan.Number("VramOptimizerCandidates")>1)return "Multiple folders found. Keep one complete installation.";
            if(!scan.Yes(id+"Available")&&scan.Yes(id+"FilesPresent"))return "Incomplete installation";
        }
        return scan.Yes(id+"Available")?scan.Get(id+"Version","Installed"):"Not installed";
    }
    void Mods(){
        Header("Mods & agents","Choose which components to load at launch.");
        var box=Card("Rendering");
        Toggle(box,"Fast Rendering    /    "+Installed("FastRendering"),"FAST_RENDERING",hasFR,true);
        Toggle(box,"FR Resource Cache    /    "+Installed("ResourceCache"),"RESOURCE_CACHE",Tx("FAST_RENDERING")=="1"&&scan.Yes("ResourceCacheAvailable"));
        Text(box,"Resource Cache requires Fast Rendering.",13,soft,false,6);
        var af=Card("AFAP startup cache",canAfap?"Automatic uses the installed AFAP agent if it is enabled in afap.properties.":"Requires Java 28 and modern Fast Rendering (fr.jar).");
        if(scan.Afap.Count==1)Text(af,"Installed    /    "+scan.Afap[0][1],13,mint,false,6);
        else if(scan.Afap.Count>1)Text(af,"Multiple installations found. Choose one folder or select Off.",13,amber,false,6);
        var entries=scan.Afap.Where(x=>x[3]=="true").ToList();
        Select(af,new[]{"Off","Automatic"}.Concat(entries.Select(x=>x[1]+"   /   "+x[2])).ToArray(),
            !canAfap||Tx("AFAP")=="0"?0:Tx("AFAP")=="auto"?1:2+entries.FindIndex(x=>x[1]==Tx("AFAP_FOLDER")),
            i=>{afapNotice="";Set("AFAP",i==0?"0":i==1?"auto":"1");Set("AFAP_FOLDER",i>=2?entries[i-2][1]:"");Show(3,true);},canAfap);
        if(afapNotice!="")Text(af,afapNotice,13,amber,false,8);
        else if(entries.Count<scan.Afap.Count)Text(af,"Only enabled installations appear here. Use Manage AFAP to enable another.",13,soft,false,8);
        if(scan.Number("InvalidAfap")>0)Text(af,"An AFAP installation has missing or unreadable files. Check its mod_info.json and agent folder.",13,amber,false,8);
        Btn(Row(af),"Manage AFAP",()=>Show(4));
        var patch=Card("StarsectorPrepatcher",scan.Patch.Count+" detected   /   "+scan.Get("IncompatiblePrepatcherCount","0")+" unreadable");
        if(scan.Patch.Count>1)Text(patch,"Multiple installations found. Choose one folder or select Off.",13,amber,false,6);
        Select(patch,new[]{"Off"}.Concat(scan.Patch.Select(x=>x[1]+"    /    "+x[2])).ToArray(),
            Tx("PREPATCHER")=="1"?scan.Patch.FindIndex(x=>x[1]==draft.Get("GUI_PATCH"))+1:0,
            i=>{Set("PREPATCHER",i>0?"1":"0");draft["GUI_PATCH"]=i>0?scan.Patch[i-1][1]:"";},scan.Patch.Count>0);
        if(scan.Patch.Count>0)Text(patch,"Zstandard saves require the agent. Resave those campaigns without Zstandard before disabling it.",13,amber,false,6);
        Btn(Row(patch),"Prepatcher settings",()=>Show(PrepatcherPage));
        var tools=Card("Additional components","VRAM Optimizer    /    "+Installed("VramOptimizer")+"\nOpenAL Soft    /    "+scan.Get("OpenAlAddonStatus"));
        var row=Row(tools);
        Btn(row,"Get mods and Java",()=>Show(7));
        DdsCreatorControls(tools,row);
    }
    void DdsCreatorControls(Panel box,Panel row){
        if(demo||!scan.Yes("VramOptimizerAvailable"))return;
        bool available=scan.DdsCreatorPath(game)!="";
        Btn(row,"Open DDSCreator",OpenDdsCreator,enabled:available,writes:true);
        Text(box,available?"Choose ProcessMods in DDSCreator, then enable VRAM Optimizer in the game launcher.":
            "DDSCreator.exe is missing. Rescan the game or use Import ZIP in Downloads to reinstall VRAM Optimizer.",13,available?soft:amber,false,10);
    }
    Button afapDownload;
    readonly Dictionary<string,string[]> afapEdits=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
    string AfapKey(string folder){return Path.Combine(game??"","mods",folder);}
    void Afap(){
        Header("AFAP settings","Saving changes updates afap.properties immediately.");
        var entries=scan.Afap;
        if(entries.Count>0){
            if(afapIndex<0||afapIndex>=entries.Count)afapIndex=0;
            var af=Card("Installation");
            Select(af,entries.Select(x=>x[1]+"    /    "+x[2]).ToArray(),afapIndex,i=>{afapIndex=i;Show(4);});
            var original=entries[afapIndex];
            string key=AfapKey(original[1]);
            string[] item;
            if(!afapEdits.TryGetValue(key,out item))item=(string[])original.Clone();
            // Keep the original revision with each draft so a rescan never
            // authorizes overwriting someone else's changes to the file.
            Action remember=()=>{
                if(item.SequenceEqual(original))afapEdits.Remove(key);
                else afapEdits[key]=item;
            };
            var box=Card("Cache options","Rebuild stays enabled until switched off. Existing cache paths and custom keys are preserved.");
            bool conflict=item[8]!=original[8];
            if(conflict)Text(box,"AFAP settings changed on disk. Reload the file before saving.",13,soft,false,9);
            var labels=new[]{"Enable AFAP","Show overlay","Force rebuild on every launch","Verbose logging"};
            var toggles=labels.Select((name,i)=>{
                var toggle=Switch(box,name,item[i+3]=="true",b=>{});
                RoutedEventHandler changed=(s,e)=>{item[i+3]=toggle.IsChecked==true?"true":"false";remember();};
                toggle.Checked+=changed;toggle.Unchecked+=changed;
                return toggle;
            }).ToList();
            Text(box,"Compression level   /   1 to 22",13,soft,false,9);
            var level=Entry(box,item[7],s=>{item[7]=s;remember();});
            var row=Row(box);
            Btn(row,"Save AFAP settings",()=>{
                if(!Regex.IsMatch(level.Text,"^([1-9]|1[0-9]|2[0-2])$")){Error("Compression must be between 1 and 22.");return;}
                var fields=new Fields{{"GUI_FOLDER",item[1]},{"GUI_REVISION",item[8]},{"GUI_OPTIONS",String.Join(",",toggles.Select(t=>t.IsChecked==true?"true":"false"))+","+level.Text}};
                Tool("Options_AFAP","Update settings for "+item[1]+" now?",fields);
            },true,!demo&&!conflict);
            Btn(row,"Restore defaults",()=>{for(int i=0;i<4;i++)toggles[i].IsChecked=i<2;level.Text="1";});
            Btn(row,"Reload from disk",async()=>{
                if(afapEdits.ContainsKey(key)&&!Confirm("Reload AFAP settings","Discard unsaved changes for "+item[1]+"?"))return;
                await Work("Reading AFAP settings","Checking installed agents.",async()=>{
                    await Refresh();
                    afapEdits.Remove(key);
                    Show(4,true);
                });
            },false,!demo);
            row=Row(box);
            Btn(row,"Recent log",()=>Tool("Log_AFAP","",new Fields{{"GUI_FOLDER",item[1]}}),false,!demo);
            Btn(row,"Open cache",()=>Tool("CacheFolder_AFAP","",new Fields{{"GUI_FOLDER",item[1]}}),false,!demo);
        }else Card("No usable AFAP installation","Check the agent in the mods folder or install AFAP from Downloads.");
        var dl=Card("Install or update","AFAP is distributed separately. Close Starsector before making changes.");
        var r=Row(dl);afapDownload=Btn(r,"Download latest",DownloadAfap,false,Online&&!demo,writes:true);Btn(r,"Import ZIP",ImportAfap,false,!demo,writes:true);
        Footer("Launch preferences are set under Mods & agents.","Mods & agents",()=>Show(3));
    }
    void Logging(){
        Header("Logging","Choose log detail and console visibility.");
        var log=Card("Log detail","Full retains the most troubleshooting information. Reduced and minimal limit output.");
        Choice(log,"LOGGING",new[]{"Full","Reduced","Minimal"});
        Switch(log,"Run game in silent mode",silentMode,SetSilentMode).Margin=new Thickness(0,15,0,0);
        Text(log,"Uncheck to show the console for Direct launch or the arrow menu. Miko_Silent.bat always runs without a console.",13,soft,false,6);
        if(notice=="")Find<TextBlock>("Footer").Text=demo?"Preview only. Silent mode is saved locally.":"Silent mode is saved automatically.";
        var box=Card("Java 28 logging",modern?"Asynchronous logging uses the packaged logging agent.":"Choose Java 28 to use these options.");
        Toggle(box,"Asynchronous logging","ASYNC",modern);
        Toggle(box,"Record frame and OpenAL events with Java Flight Recorder","DIAGNOSTICS",modern);
        Text(box,"Exit the game normally to finish recording. Open existing .jfr files in Diagnostics with any Java 17+ runtime that includes Flight Recorder.",13,soft,false,8);
        Btn(Row(box),"Diagnostics",()=>Show(8));
    }
    void Background(){
        Header("Launcher background","Preview the artwork before applying your settings.");
        var choices=SavedConfig.Backgrounds(game).ToList();
        choices.Insert(0,new SavedConfig.Artwork(demo?"default_bg.jpg":"..\\launcher_bg.jpg","Keep current background",""));
        var box=Card("Artwork");
        int selected=choices.FindIndex(art=>art.Id==Tx("BACKGROUND"));
        Select(box,choices.Select(art=>art.Label).ToArray(),selected,i=>{Set("BACKGROUND",choices[i].Id);Show(6);});
        try{
            if(selected<0)throw new IOException("Select an available background.");
            box.Children.Add(new Image{Source=Package.Art(game,choices[selected].File),MaxHeight=305,Stretch=Stretch.Uniform,Margin=new Thickness(0,15,0,0)});
        }catch(Exception ex){Text(box,"Unable to preview this image. "+ex.Message,13,amber,false,10);}
        Text(box,"For custom artwork, put a JPG with a simple filename in mikohime\\bg and refresh.",13,soft,false,10);
        var row=Row(box);Btn(row,"Open artwork folder",()=>Open(Path.Combine(game,"mikohime","bg")),false,!demo);Btn(row,"Refresh",()=>Show(6));
    }

    void ComponentRow(Panel into,string key,string name,string[] versions,Action download,Action import,string missing="Not installed",string extra=""){
        into.Children.Add(new Border{Height=1,Background=rule,Margin=new Thickness(0,12,0,0)});
        var row=new DockPanel{Margin=new Thickness(0,9,0,0)};
        into.Children.Add(row);
        var tools=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        DockPanel.SetDock(tools,Dock.Right);row.Children.Add(tools);
        Button action=null;
        action=Btn(tools,versions.Length>0?"Installed":"Download",()=>{
            if((string)action.Tag=="retry")RetryVersion(key);else download();
        },false,!demo,writes:true);
        action.Width=107;action.ToolTip="Download and install the latest stable release of "+name;
        System.Windows.Automation.AutomationProperties.SetName(action,action.Content+" "+name);
        var local=Btn(tools,"Import ZIP",import,false,!demo,writes:true);
        local.Margin=new Thickness(0,5,0,0);
        System.Windows.Automation.AutomationProperties.SetName(local,"Import "+name+" ZIP");
        var title=new StackPanel{Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center};
        row.Children.Add(title);
        Text(title,name,15,Brushes.White,true);
        VersionLine(title,key,versions,missing,action,name,extra);
    }
    internal static bool SwitchesRendererSource(string action,string installed){
        // A qualified build such as 1.0.10-cyrrp-rc1 is already on the fork.
        return action=="Download_FastRendering" && (installed??"").Trim().TrimStart('v','V')=="1.0.10";
    }
    bool ConfirmDownload(string title,string question,bool switchSource){
        if(!switchSource)return Confirm(title,question);
        if(!Online)return false;
        var dialog=new Window{
            Owner=w,Title="Mikohime   /   "+title,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Background=w.Background,Foreground=w.Foreground,Resources=w.Resources,FontFamily=w.FontFamily,
            Width=Math.Min(560,SystemParameters.WorkArea.Width-24),MaxHeight=Math.Min(650,SystemParameters.WorkArea.Height-32),
            SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false
        };
        dialog.Content=RendererNotice(question,Open,accepted=>dialog.DialogResult=accepted);
        return dialog.ShowDialog()==true && Online;
    }
    internal DockPanel RendererNotice(string question,Action<string> review,Action<bool> finish){
        var panel=new DockPanel{Margin=new Thickness(22)};
        var actions=Row(panel);
        actions.HorizontalAlignment=HorizontalAlignment.Right;
        DockPanel.SetDock(actions,Dock.Bottom);
        var cancel=Btn(actions,"Cancel",()=>finish(false));
        cancel.IsCancel=true;
        System.Windows.Input.FocusManager.SetFocusedElement(panel,cancel);
        Btn(actions,"Continue download",()=>finish(true),true,Online).Margin=new Thickness(0,5,0,0);
        var body=new StackPanel();
        panel.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        Text(body,"Fast Rendering has a new maintainer",20,Brushes.White,true);
        Text(body,"You have Fast Rendering v1.0.10. Genir, the original author, no longer maintains the version Mikohime downloads. Kirril (cyrrp), who also develops Starsector Prepatcher, now maintains this fork.",14,soft,false,10);
        var repo=meta["FastRenderingReleasesUrl"].Replace("/releases/latest","");
        Text(body,"Review the new repository in your browser before deciding.",14,soft,false,10);
        var link=new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(repo)){
            Foreground=mint,ToolTip=repo,IsEnabled=Online
        };
        link.Click+=(s,e)=>{
            if(!Online)return;
            try{review(repo);}
            catch(Exception ex){MessageBox.Show(Window.GetWindow(panel),ex.Message,"Could not open GitHub",MessageBoxButton.OK,MessageBoxImage.Warning);}
        };
        Text(body,"",14,mint,false,4).Inlines.Add(link);
        body.Children.Add(new Border{Height=1,Background=rule,Margin=new Thickness(0,16,0,14)});
        Text(body,question,14,soft);
        return panel;
    }
    void ModInstall(string key,string name,bool local){
        if(demo)return;
        var fields=new Fields();
        string source="Download and install the latest stable release of "+name+"?";
        if(local){
            var pick=new OpenFileDialog{Filter="Official release ZIP|*.zip",Title="Import "+name+" release ZIP"};
            if(pick.ShowDialog(w)!=true)return;
            fields["GUI_ARCHIVE"]=pick.FileName;
            source="Verify and install "+Path.GetFileName(pick.FileName)+" as "+name+"? Use the official Windows x64 ZIP."+
                (Online?" Verification may contact GitHub.":" Only locally verifiable releases can be imported offline.");
        }
        string note=key=="FastRendering"?"Installs the renderer and standalone launcher files in starsector-core. Keeps fr.vmparams.":
            key=="Prepatcher"?"Installs the mod and Java agent in mods. Keeps prepatcher.properties. No external agent installer is run.":
            "Installs the self-contained Windows x64 mod in mods. Keeps data/config/settings.json. Texture processing is a separate step.";
        Tool((local?"Import_":"Download_")+key,source+"\n\n"+note+"\n\nClose Starsector first. The last three component backups are kept in mikohime\\backups\\Components. No downloaded programs will run during installation.",fields);
    }
    void Downloads(){
        checks.Clear();
        Header("Downloads",Online?"Mikohime verifies each GitHub download before installation.":
            "Offline. You can import ZIPs that Mikohime can verify locally.");
        if(demo)Text(body,"Choose a game installation to enable downloads.\n",13,amber,false,14);
        var box=Card("Mods & agents","Use the latest stable release or import an official ZIP.");
        var none=new string[0];
        ComponentRow(box,"FastRendering","Fast Rendering",hasFR?new[]{Installed("FastRendering")}:none,
            ()=>ModInstall("FastRendering","Fast Rendering",false),()=>ModInstall("FastRendering","Fast Rendering",true));
        ComponentRow(box,"Prepatcher","Starsector Prepatcher",scan.Patch.Select(x=>"v"+x[2]).ToArray(),
            ()=>ModInstall("Prepatcher","Starsector Prepatcher",false),()=>ModInstall("Prepatcher","Starsector Prepatcher",true),
            scan.Number("IncompatiblePrepatcherCount")>0?"Unreadable agent":"Not installed");
        if(scan.Number("VramOptimizerCandidates")>1)
            Text(box,"VRAM Optimizer    /    "+Installed("VramOptimizer"),14,amber,true,10);
        else ComponentRow(box,"VramOptimizer","VRAM Optimizer",scan.Yes("VramOptimizerAvailable")?new[]{Installed("VramOptimizer")}:none,
            ()=>ModInstall("VramOptimizer","VRAM Optimizer",false),()=>ModInstall("VramOptimizer","VRAM Optimizer",true),missing:Installed("VramOptimizer"),extra:"   /   Windows x64");
        ComponentRow(box,"AFAP","AFAP startup cache",scan.Afap.Select(x=>"v"+x[2]).ToArray(),DownloadAfap,ImportAfap,
            scan.Number("InvalidAfap")>0?"Unreadable agent":"Not installed");
        if(scan.Afap.Count>0&&scan.Number("InvalidAfap")>0)Text(box,"Another AFAP installation has unreadable files.",13,amber,false,6);
        var row=Row(box);
        var refresh=Btn(row,"Refresh versions",RefreshVersions,false,false);
        Btn(row,"AFAP settings",()=>Show(4));
        Btn(row,"Prepatcher settings",()=>Show(PrepatcherPage));
        DdsCreatorControls(box,row);
        box=Card("FR Resource Cache");
        bool cacheInstalled=scan.Yes("ResourceCacheAvailable");
        bool broken=!cacheInstalled&&scan.Yes("ResourceCacheFilesPresent");
        string repair=scan.Get("ResourceCacheRepair");
        var cacheLine=new StackPanel();
        box.Children.Add(cacheLine);
        var cacheActions=Row(box);
        Button cacheButton=null;
        cacheButton=Btn(cacheActions,broken?"Repair agent":"Install FR Resource Cache",()=>{
            if(broken)Tool("cache","Download the latest FR Resource Cache agent and replace the unreadable JAR? Mikohime will back up the old file and keep generated cache data.",
                new Fields{{"GUI_CACHE_REPAIR",repair}});
            else if((string)cacheButton.Tag=="retry")RetryVersion("ResourceCache");
            else if(cacheInstalled){
                string latest=cacheButton.Tag as string;
                if(String.IsNullOrEmpty(latest))return;
                Tool("cache","Update FR Resource Cache to v"+latest+"? The previous agent will be backed up. Generated cache files will stay in place.",
                    new Fields{{"GUI_UPDATE_FROM",scan.Get("ResourceCacheVersion").TrimStart('v','V')},{"GUI_UPDATE_TO",latest}});
            }
            else Tool("cache","Download and verify the latest FR Resource Cache agent and install it into starsector-core?");
        },false,!demo&&!cacheInstalled&&Online&&(!broken||repair!=""),writes:true);
        if(cacheInstalled||(!demo&&Directory.Exists(FrResourceCache.Folder(game)))){
            var statusLine=Text(box,"",13,mint,false,10);
            statusLine.Visibility=Visibility.Collapsed;
            Btn(cacheActions,"Reset cache",async()=>await ResetResourceCache(statusLine,Confirm),enabled:!demo,writes:true)
                .ToolTip="Clear generated files in fr-resource-cache. The next launch with the agent enabled rebuilds them.";
        }
        if(broken)Text(cacheLine,"Invalid agent. "+(repair==""?"Check access to starsector-core and rescan.":Online?"Repair the agent before enabling it.":"Enable internet access to repair it."),13,soft,false,6);
        else VersionLine(cacheLine,"ResourceCache",cacheInstalled?new[]{Installed("ResourceCache")}:none,"Not installed   /   Requires Fast Rendering",cacheButton,"FR Resource Cache","   /   Requires Fast Rendering");
        versionsReady=FinishVersions(refresh);
        var java=Card("Java for Windows x64","Mikohime verifies the archive before installing beside the game. Your system Java stays unchanged.");
        foreach(string ver in new[]{"28","27"}){
            var k="Jdk"+ver;
            bool exists=!demo&&Directory.Exists(Path.Combine(game,meta[k+"Folder"]));
            var r=Row(java);
            Btn(r,(exists?"Folder present   /   ":"Install Java ")+meta[k+"Version"],()=>Tool("jdk"+ver,"Download Java "+meta[k+"Version"]+" and install it in "+meta[k+"Folder"]+"?"),false,Online&&!demo&&!exists,writes:true);
            Btn(r,"Download in browser",()=>Open(meta[k+"WindowsUrl"]),enabled:Online);
        }
        box=Card("Official release pages","These links open your browser. Rescan after installing a component manually.");
        row=Row(box);
        foreach(var kv in new Dictionary<string,string>{{"FastRendering","Fast Rendering"},{"ResourceCache","Resource Cache"},{"Prepatcher","Prepatcher"},{"VramOptimizer","VRAM Optimizer"}})
            Btn(row,kv.Value,()=>Open(meta[kv.Key+"ReleasesUrl"]),enabled:Online);
        string status=scan.Get("OpenAlAddonStatus");
        var audio=Card("OpenAL Soft   /   "+meta["OpenAlAddonDownloadVersion"],"Status    /    "+status+"\nMikohime setup keeps existing audio DLLs. Installing or repairing OpenAL Soft replaces them and keeps the originals in DLLBK.");
        row=Row(audio);
        Btn(row,"Install or repair",()=>Tool("InstallOpenAlAddon","Install or repair OpenAL Soft? Modified add-on files may be replaced. Original backups will be retained."),false,Online&&!demo && status!="Incomplete installation" && status!="Different version",writes:true);
        Btn(row,"Recover",()=>Tool("RecoverOpenAlAddon","Restore original files from the incomplete installation?"),false,!demo&&status=="Incomplete installation",writes:true);
        Btn(row,"Uninstall",()=>Tool("UninstallOpenAlAddon","Restore original audio files and remove the add-on? This replaces any modified add-on files."),false,!demo&&new[]{"Installed","Modified","Different version"}.Contains(status),writes:true);
        Btn(row,"Audio utility",()=>Tool("OpenAudioConfigurator",""),false,!demo,writes:true);
        Text(audio,"For high quality, use 32-bit float playback and maximum resampler quality. HRTF is most useful with headphones.",13,soft,false,12);
        // UpdateLaunch keeps the hint in sync with the install buttons.
        Footer(demo?"Preview only":"","Mods & agents",()=>Show(3),demo?"Choose game":"Rescan",Rescan);
    }
    void DownloadAfap(){Tool("Download_AFAP","Download and install the latest stable cyrrp/AFAP release? An existing installation will be updated, keeping settings and cache.");}
    void ImportAfap(){
        var pick=new OpenFileDialog{Filter="AFAP ZIP|*.zip",Title="Select an official AFAP release"};
        if(pick.ShowDialog(w)==true)Tool("Import_AFAP","Verify and install "+Path.GetFileName(pick.FileName)+"? This may update an existing AFAP installation.",new Fields{{"GUI_ARCHIVE",pick.FileName}});
    }
    void Results(string title,string text){
        var dialog=new Window{Owner=w,Title=title,Width=Math.Min(660,w.ActualWidth),Height=Math.Min(490,w.ActualHeight),WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=w.Background,Foreground=w.Foreground};
        var panel=new DockPanel{Margin=new Thickness(22)};
        var close=new Button{Content="Close",IsCancel=true,Padding=new Thickness(18,7,18,7),Margin=new Thickness(0,14,0,0),HorizontalAlignment=HorizontalAlignment.Right};
        DockPanel.SetDock(close,Dock.Bottom);panel.Children.Add(close);
        dialog.Resources=w.Resources;
        panel.Children.Add(new TextBox{IsReadOnly=true,Text=text.Trim(),TextWrapping=TextWrapping.Wrap,FontFamily=new FontFamily("Consolas"),FontSize=14,Padding=new Thickness(14),Background=(Brush)w.FindResource("Field"),Foreground=Brushes.White,BorderThickness=new Thickness(0),VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        dialog.Content=panel;dialog.ShowDialog();
    }
    internal async Task<string> RunComponent(string action,Fields values,Action cancelRemaining=null){
        string channel="Miko-"+Guid.NewGuid().ToString("N");
        using(var signal=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.ManualReset,channel)){
            var cancel=Find<Button>("Cancel");
            var bar=Find<ProgressBar>("Progress");
            var detail=Find<TextBlock>("BusyDetail");
            bool batch=cancelRemaining!=null;
            RoutedEventHandler stop=(s,e)=>{
                if(batch)cancelRemaining();
                signal.Set();cancel.IsEnabled=false;
                detail.Text=batch?"Stopping after the current download or installation step…":"Cancelling download…";
            };
            if(batch){cancel.Content="Cancel";cancel.Visibility=Visibility.Visible;}
            cancel.Click+=stop;cancel.IsEnabled=true;
            values["GUI_TRANSFER"]=channel;
            try{
                return await RunSetup(game,action,values,line=>{
                    var part=line.Split('|');
                    if(part[1]=="done"){
                        if(!batch)cancel.Visibility=Visibility.Collapsed;
                        bar.IsIndeterminate=true;
                        if(cancel.IsEnabled)detail.Text="Checking download integrity and finalizing the installation.";
                        return;
                    }
                    long count,total;
                    if(part.Length!=3||!Int64.TryParse(part[1],out count)||!Int64.TryParse(part[2],out total))return;
                    cancel.Visibility=Visibility.Visible;
                    bar.IsIndeterminate=total<=0;
                    if(total>0)bar.Value=Math.Min(100,100.0*count/total);
                    if(cancel.IsEnabled)detail.Text=String.Format("Downloaded {0:F1} MiB",count/1048576.0)+(total>0?String.Format(" of {0:F1} MiB   /   {1:F0}%",total/1048576.0,bar.Value):"");
                });
            }finally{cancel.Click-=stop;cancel.Visibility=Visibility.Collapsed;cancel.Content="Cancel download";}
        }
    }
    async void Tool(string action,string question,Fields fields=null){
        if(demo||(!Online&&Engine.NeedsInternet(action)))return;
        bool write=question!="";
        bool switchSource=hasFR&&SwitchesRendererSource(action,scan.Get("FastRenderingVersion"));
        if((write||switchSource)&&!ConfirmDownload("Component manager",question,switchSource))return;
        if(fields==null)fields=new Fields();
        if(switchSource)fields["GUI_FR_SWITCH"]="1";
        await Work(write?"Updating components":"Checking components",write?"Downloading if required, verifying files and refreshing your installation. This may take a few minutes.":"Reading component information. Please keep this window open.",async()=>{
            string result=await RunComponent(action,fields);
            if(action=="Options_AFAP")afapEdits.Remove(AfapKey(fields.Get("GUI_FOLDER")));
            result=Regex.Replace(result,@"(?m)^Skipped GetSystemInfo.*\n?","").Trim();
            if(write){
                string hint;
                try{hint=await RefreshInstalled(action);}
                catch(Exception ex){
                    proof="";
                    Results("Mikohime   /   Rescan needed",result+"\n\nFiles were installed, but the scan failed. Rescan before configuring your launcher.\n"+ex.Message);
                    return;
                }
                notice="Component changes saved.";Show(page,true);
                Results("Mikohime   /   Component updated",result+"\n\n"+hint);
            }else if(action=="Log_AFAP")Results("Recent AFAP log",result==""?"No details available.":result);
        });
    }
    internal async Task<string> RefreshInstalled(string action){
        bool existingFR=hasFR,existingPatch=scan.Patch.Count>0;
        bool selectedAfap=Tx("AFAP")=="1";
        RefreshAfterInstall(action);
        await Refresh();
        if(selectedAfap&&Tx("AFAP")=="0")return afapNotice+" Review and apply to update your launcher.";
        if(action.EndsWith("_FastRendering")){
            if(!hasFR||scan.Get("FastRenderingAgent")!="-javaagent:fr.jar")throw new IOException("Modern Fast Rendering was not detected.");
            if(!existingFR)Set("FAST_RENDERING","1");
        }else if(action.EndsWith("_Prepatcher")){
            if(scan.Patch.Count!=1)throw new IOException("Expected one compatible Prepatcher installation.");
            if(!existingPatch){Set("PREPATCHER","1");draft["GUI_PATCH"]=scan.Patch[0][1];}
        }else if(action.EndsWith("_VramOptimizer")){
            if(!scan.Yes("VramOptimizerAvailable"))throw new IOException("VRAM Optimizer was not detected.");
            return "Select Open DDSCreator in Mods & agents or Downloads and choose ProcessMods to generate textures. Enable VRAM Optimizer in the Starsector launcher.";
        }
        return "Check your choices in Mods & agents, then review and apply the launcher settings."+
            (action.EndsWith("_Prepatcher")?" You can also enable Prepatcher in the Starsector launcher for patch status.":"");
    }
    void Diagnostics(){
        Header("Diagnostics","Inspect saved settings, scans and performance recordings.");
        var box=Card("System information",scan.Get("PhysicalMemoryMiB","Unknown")+" MiB RAM     /     "+scan.Get("PhysicalCoreCount","Unknown")+" physical cores     /     "+scan.Get("LogicalProcessorCount","Unknown")+" logical processors");
        Text(box,"Recommended RAM (Java heap)    /    "+scan.Get("RecommendedHeapMiB","Unknown")+" MiB",15,mint,true,10);
        if(scan.Get("HeapEvidence")!="")Text(box,scan.Get("HeapEvidence"),13,soft,false,9);
        if(scan.ContainsKey("AvailableMemoryMiB")){
            string warning=AvailableMemoryWarning(scan,draft.Number("MIKO_HEAP_MIB"));
            Text(box,warning==""?"Available RAM at last scan    "+scan.Get("AvailableMemoryMiB")+" MiB":warning,13,warning==""?soft:amber,false,8);
        }
        if(scan.Get("HeapHistory")!="")Text(box,scan.Get("HeapHistory")+" For reference only.",13,soft,false,8);
        if(!String.IsNullOrEmpty(scan.Notes))Text(box,scan.Notes.Trim(),13,amber,false,8);
        if(scan.Yes("UnsafeComponentNamesFound"))Text(box,"Some folders have unsupported characters. Rename them before scanning again.",13,amber,false,8);
        if(!demo)Btn(Row(box),"Rescan installation",Rescan);
        box=Card("Saved files","Inspect the last configuration applied to this game.");
        var row=Row(box);
        foreach(string f in new[]{"Miko_Info.txt","Miko_Simple.txt"})Btn(row,f,()=>Results(f,File.ReadAllText(Path.Combine(game,f))),false,!demo&&File.Exists(Path.Combine(game,f)));
        Btn(row,"Open game folder",()=>Open(game),false,!demo);
        box=Card("Flight Recorder report","Open a local .jfr file from any folder. The report shows CPU, memory and garbage collection data, plus frame and audio events when recorded.");
        row=Row(box);Btn(row,"Read recording",Report);Btn(row,"Logging settings",()=>Show(5));
        Btn(row,"Loading analysis",()=>ProfileView(3));
    }
    internal OpenFileDialog RecordingPicker(bool multiple){
        var pick=new OpenFileDialog{Multiselect=multiple,Filter="Java Flight Recorder (*.jfr)|*.jfr"};
        if(!demo)pick.InitialDirectory=Path.Combine(game,"starsector-core");
        return pick;
    }
    string RecordingRuntime(){
        var java=PerfRuntime();
        if(java!=null)return java;
        // A one-off reader in preview must not approve a launcher JVM or alter the draft.
        var pick=new OpenFileDialog{Title="Choose a trusted Java 17+ runtime with Flight Recorder for this report",Filter="Java executable|java.exe"};
        if(pick.ShowDialog(w)!=true)return null;
        try{return Path.Combine(JavaFolder(pick.FileName,""),"bin","java.exe");}
        catch(IOException ex){Error(ex.Message);return null;}
    }
    async void Report(){
        var pick=RecordingPicker(false);
        if(pick.ShowDialog(w)!=true)return;
        var java=RecordingRuntime();
        if(java==null)return;
        string path=pick.FileName;
        await Work("Reading recording","Processing the recorded events locally.",async()=>{
            var report=await Task.Run(()=>PerfProbe.RecordingReport(java,path,System.Threading.CancellationToken.None));
            Results("Flight Recorder report",report);
        });
    }
    void About(){
        Header("About Mikohime","Unofficial Java configurator for Starsector.");
        Card(GuiLabel,"Original Mikohime work by Yue (Himemiko). This community project is independent of Fractal Softworks.");
        var box=Card("Runtime and licensing","The Java 28 preset uses experimental options and disables Java bytecode verification. Use trusted runtimes, mods and agents.");
        var row=Row(box);
        foreach(string file in new[]{"LICENSE","THIRD_PARTY_NOTICES.md","CHANGELOG.md"})
            Btn(row,file=="LICENSE"?"License":file.StartsWith("THIRD")?"Third-party notices":"Changelog",()=>{using(var r=new StreamReader(Package.Read("mikohime/"+file)))Results(file,r.ReadToEnd());});
        Card("Command-line support","For automation, Configure_Me.cmd still accepts --non-interactive and the existing MIKO_ variables. Use --console to explicitly open the legacy menu.");
        var thanks=Card("Thank you","Thank you, Yue, for creating the original mod. Thank you to everyone who’s tested it and shared feedback. And thank you to everyone who uses it and doesn’t DM me saying, “Wow, you really suck.”");
        Text(thanks,"I love you guys.",14,Brushes.White,false,10);
        Text(thanks,"~ Gaius Cassius",14,mint,true,4);
    }
    internal Fields Prepare(){
        if(Tx("JAVA")=="")throw new IOException("Select a runtime in Java & memory or install one in Downloads.");
        int max=draft.Number("MIKO_HEAP_MIB");
        if(!Regex.IsMatch(Tx("HEAP_MIB"),"^[1-9][0-9]{0,6}$")||max<512||max>1048576)throw new IOException("Enter a whole maximum heap from 512 to 1,048,576 MiB in Java & memory.");
        if(modern&&Tx("INITIAL_MIB")!="" && (!Regex.IsMatch(Tx("INITIAL_MIB"),"^[1-9][0-9]{0,6}$")|| draft.Number("MIKO_INITIAL_MIB")<512 || draft.Number("MIKO_INITIAL_MIB")>max))throw new IOException("The starting heap must be at least 512 MiB and no larger than the maximum.");
        var values=new Fields();
        foreach(var kv in draft)if(kv.Key!="MIKO_CUSTOM_TEXT"&&!kv.Key.StartsWith("MIKO_FLAG_",StringComparison.Ordinal))values[kv.Key]=kv.Value;
        string error;
        string flags=JvmOverrides(out error);
        if(error!="")throw new IOException(error);
        if(flags!="")values["GUI_JVM_FLAGS"]=flags;
        // Reserve every GUI control, including ones that were just unchecked.
        if(Tx("KEEP_CUSTOM_FLAGS")=="1"){
            values["GUI_MANAGED_XX"]=String.Join(" ",jvmFlags.Select(f=>f.Name));
            if(baseline!=null&&!baseline.Info.Get("VM tuning").StartsWith("Compatibility profile"))
                values["GUI_SAVED_PROFILE"]=baseline.Major;
        }
        if(Tx("LOW_CORE")!="1")values["MIKO_OLD_CPU"]="0";
        if(Tx("FAST_RENDERING")!="1")values["MIKO_RESOURCE_CACHE"]="0";
        if(!canAfap){values["MIKO_AFAP"]="0";values.Remove("MIKO_AFAP_FOLDER");}
        if(!modern)foreach(var key in new[]{"MIKO_ASYNC","MIKO_GC","MIKO_INITIAL_MIB","MIKO_MEMORY_MODE","MIKO_PRETOUCH","MIKO_DIAGNOSTICS"})values.Remove(key);
        values.Remove("MIKO_COMPAT_GC");
        values.Remove("MIKO_COMPAT");
        if(compatibility){
            values["MIKO_COMPAT"]="1";
            values["MIKO_GC"]=Tx(gcKey);
            values["MIKO_AFAP"]="0";
        }
        values["GUI_EXPECTED_JAVA"]=Tx("JAVA_VERSION");
        // Re-probe the selected runtime, including user-supplied folders.
        values.Remove("MIKO_JAVA_VERSION");
        if(baseline!=null)values["GUI_ORIGINAL"]=baseline.Digest;
        return values;
    }
    async void Review(){
        previous=page;
        if(demo){
            try{
                var settings=Prepare();
                var labels=new Dictionary<string,string>{
                    {"JAVA","Java installation"},{"HEAP_MIB","Maximum heap (MiB)"},{"MEMORY_MODE","Starting heap profile"},
                    {"INITIAL_MIB","Initial heap (MiB)"},{"PRETOUCH","Pre-touch memory"},{"GC","Garbage collector"},
                    {"FAST_RENDERING","Fast Rendering"},{"RESOURCE_CACHE","FR Resource Cache"},
                    {"AFAP","AFAP startup cache"},{"AFAP_FOLDER","AFAP installation"},{"PREPATCHER","Prepatcher"},
                    {"LOW_CORE","Low-core mode"},{"OLD_CPU","Older CPU mode"},{"LARGE_PAGES","Large pages"},
                    {"LOGGING","Logging detail"},{"ASYNC","Asynchronous logging"},{"DIAGNOSTICS","Diagnostics"},{"BACKGROUND","Background"}
                };
                summary=String.Join("\n",labels.Where(kv=>settings.Get("MIKO_"+kv.Key)!="").Select(kv=>{
                    var v=settings.Get("MIKO_"+kv.Key);
                    return kv.Value.PadRight(25)+(v=="1"?"Enabled":v=="0"?"Disabled":v);
                }));
                if(settings.Get("GUI_JVM_FLAGS")!="")summary+="\nJVM flags\n"+settings["GUI_JVM_FLAGS"].Replace(' ','\n');
                args="";warnings=MemoryWarning();Show(ReviewStep);
            }catch(Exception ex){Error(ex.Message);}
            return;
        }
        await Work("Reviewing settings","Validating components and generating a temporary set of launcher files.",async()=>{await BuildReview();Show(ReviewStep);});
    }
    // The draft can contain quotes, shell characters and multiple lines.
    // Pass only a random file ID to CMD. Never put the text in its environment.
    async Task<string> RunSettings(string action,Fields values){
        string text=Tx("CUSTOM_TEXT");
        if(Tx("KEEP_CUSTOM_FLAGS")!="1"||text==(baseline==null?"":baseline.CustomFlags))
            return await RunSetup(game,action,values);
        string id=Guid.NewGuid().ToString("N");
        string path=Path.Combine(game,"Miko_Custom."+id+".pending");
        using(var draftFile=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read,4096,FileOptions.DeleteOnClose)){
            byte[] data=new System.Text.UTF8Encoding(false,true).GetBytes(text.Replace("\n","\r\n"));
            draftFile.Write(data,0,data.Length);
            draftFile.Flush();
            values["GUI_CUSTOM_ID"]=id;
            return await RunSetup(game,action,values);
        }
    }
    internal async Task BuildReview(){
        proof="";
        var output=await RunSettings("review",Prepare());
        int p=output.IndexOf("@PROOF|",StringComparison.Ordinal),i=output.IndexOf("@INFO\n",StringComparison.Ordinal),a=output.IndexOf("@ARGS\n",StringComparison.Ordinal);
        if(p<0||i<=p||a<=i)throw new IOException("Could not read the generated launcher preview.");
        summary=output.Substring(i+6,a-i-6).Trim();args=output.Substring(a+6).Trim();
        warnings=(loadNotes+"\n"+MemoryWarning()+"\n"+Regex.Replace(output.Substring(0,p),@"(?m)^Skipped GetSystemInfo.*\n?","")).Trim();
        changedArgs=baseline==null?"":String.Join("\n",baseline.Options.Except(SavedConfig.Arguments(args),StringComparer.Ordinal));
        proof=output.Substring(p+7,i-p-7).Trim();
    }
    void ReviewPage(){
        Header("Review settings",demo?"Choose your game to validate the launcher files.":"Check the generated configuration before saving to "+game);
        if(warnings!="")Text(body,warnings+"\n",14,amber,false,14);
        if(modern)Text(body,"Java 28 disables bytecode verification. Use only trusted mods and agents.\n",13,amber,false,warnings==""?14:0);
        if(Tx("KEEP_CUSTOM_FLAGS")=="1"){
            string kept=SavedConfig.CustomSection(args);
            if(!String.IsNullOrWhiteSpace(kept))Code(Card("Custom flags being kept","Review does not test these flags. Check that your Java version supports them."),kept,120);
            else Card("Custom JVM flags","Apply creates an empty section in Miko_Simple.txt. Add your flags between the two comment lines.");
            var recording=SavedConfig.Arguments(kept).FirstOrDefault(x=>x.StartsWith("-XX:StartFlightRecording",StringComparison.Ordinal));
            if(recording!=null){
                string note=modern&&Tx("DIAGNOSTICS")=="1"?
                    "Frame and OpenAL events will use your custom recording settings.":"Your custom flag starts Java Flight Recorder independently of the Logging checkbox.";
                if(Regex.IsMatch(recording,@"(?:=|,)filename=(?:\.[\\/])?profiles[\\/]",RegexOptions.IgnoreCase))
                    note+=@" Apply creates starsector-core\profiles if needed.";
                Text(body,note+" Exit the game normally to finish recording.\n",13,soft,false,8);
            }
        }else if(baseline!=null&&(baseline.Info.Yes("Keep custom JVM flags")||baseline.CustomFlags!="")){
            Text(body,"Applying will remove the custom JVM flags section, including its comments. Go back to Performance to keep it.\n",14,amber,false,8);
        }
        if(changedArgs!="")Code(Card("Saved arguments being replaced","These options will change or be removed. Applying saves a backup of the previous files."),changedArgs,120);
        Code(Card(demo?"Sample configuration":"Launcher configuration"),summary,415);
        if(!demo)Code(Card("JVM arguments","Miko_Simple.txt"),args,280);
        Footer(demo?"No game files selected.":"Applies the reviewed files to the selected game.",demo?"Choose game":"Apply settings",demo?(Action)Choose:Apply,"Back to edit",()=>Show(previous));
    }
    internal async Task Save(){
        if(demo||String.IsNullOrEmpty(proof))throw new IOException("Review the configuration before saving.");
        var values=Prepare();values["GUI_PROOF"]=proof;
        var result=await RunSettings("apply",values);
        var backup=result.Split('\n').FirstOrDefault(line=>line.StartsWith("@BACKUP|"));
        settingsBackup=backup==null?"":Path.Combine(BackupHistory.Folder(game,"Settings"),Path.GetFileName(backup.Substring(8)));
        baseline=await Task.Run(()=>SavedConfig.Read(game));
        Set("CUSTOM_TEXT",baseline.CustomFlags);
        loadNotes=String.Join("\n",baseline.Notes);fromDisk=baseline.Usable;manualHeap=true;changedArgs="";
        proof="";receipt="Saved at "+DateTime.Now.ToShortTimeString();notice="";Show(DoneStep);
    }
    async void Apply(){
        await Work("Applying settings","Rechecking the reviewed files and installing your launchers.",Save);
    }
    void Done(){
        Header("Starsector is configured","Your launchers and settings have been saved in "+game);
        var box=Card("Ready to play","Launch Starsector opens the vanilla launcher through Miko_Silent.bat by default. Check Direct launch in the sidebar to skip it.");
        var row=Row(box);
        Btn(row,"Open game folder",()=>Open(game));
        if(Directory.Exists(settingsBackup))Btn(row,"Open settings backup",()=>Open(settingsBackup));
        Code(Card("Saved settings"),summary,270);
        Footer("You can close this window at any time.","Launch Starsector",LaunchGame,"Home",()=>Show(0));
    }
}
