using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Reflection;
internal class GuiTests {
    static string root=Path.GetFullPath(Path.Combine(Package.Home,@"..\obj\Game Test"));
    static string output=Path.GetDirectoryName(root);
    static void Log(string x){File.AppendAllText(Path.Combine(output,"test.log"),x+"\r\n");}
    static void Assert(bool ok,string msg){if(!ok)throw new Exception(msg);Log("PASS "+msg);}
    static void Shot(Mikohime app,string name,int width=950,int height=696){
        var grid=(Grid)app.w.Content;
        grid.Measure(new Size(width,height));grid.Arrange(new Rect(0,0,width,height));grid.UpdateLayout();
        var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bmp.Render(grid);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create(Path.Combine(output,name+".png")))encoder.Save(f);
    }
    static async Task TestTheme(string data){
        var gui=new Mikohime(data);
        Assert(gui.w.Title=="Mikohime v"+typeof(Mikohime).Assembly.GetName().Version.ToString(3),"window title uses the release version");
        int calls=0;
        gui.releases.Read=url=>{calls++;return Task.FromResult("1.0.10");};
        foreach(var name in new[]{"Fox","Orbit","Sky"})
            Assert(((Image)gui.w.FindName(name)).Source!=null,"embedded artwork loaded for "+name);
        var grid=(Grid)gui.w.Content;
        var page=(StackPanel)gui.w.FindName("Page");
        var profile=(ScrollViewer)gui.w.FindName("Scroll");
        var theme=(Button)gui.w.FindName("Theme");
        var internet=(Button)gui.w.FindName("Internet");
        Action change=()=>{
            grid.UpdateLayout();
            theme.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        var choice=Path.Combine(data,@"Mikohime\theme.txt");
        Action<string> checkLabel=style=>{
            var label=(TextBlock)gui.w.FindName(style+"Version");
            var side=(Border)gui.w.FindName("Sidebar");
            string version=typeof(Mikohime).Assembly.GetName().Version.ToString(3);
            Assert(label.Text=="GUI v"+version+" - Gaius Cassius"&&label.ActualWidth>0&&
                label.TranslatePoint(new Point(label.ActualWidth,0),side).X<=side.ActualWidth,
                style+" version and author fit inside the sidebar");
        };
        gui.Show(0);Shot(gui,"setup",1024,748);
        checkLabel("Classic");
        var credit=(TextBlock)gui.w.FindName("PerfCredit");
        Assert(credit.Visibility==Visibility.Collapsed,"credit stays off Home");
        gui.Show(Mikohime.PerfPage);Shot(gui,"perf-credit-classic",1024,748);
        var creditText=String.Concat(credit.Inlines.OfType<System.Windows.Documents.Run>().Select(r=>r.Text));
        Assert(credit.Visibility==Visibility.Visible&&creditText=="Thank you to TIDAL for the code and assistance to get this going.","Perf Test credits TIDAL");
        gui.Show(0);
        Assert(theme.Parent==internet.Parent&&theme.Content as string=="Orbital theme"&&!File.Exists(choice)&&
            ((Image)gui.w.FindName("Orbit")).Visibility==Visibility.Collapsed,"new profiles default to Classic without writing a preference");
        change();Shot(gui,"orbital",1024,748);
        checkLabel("Orbital");
        var links=Children<System.Windows.Controls.Primitives.UniformGrid>(page).Single();
        var destinations=new[]{1,2,3,6,7};
        var shortcuts=links.Children.OfType<Button>().ToArray();
        Assert(shortcuts.Length==destinations.Length,"all Home shortcuts available");
        for(int i=0;i<shortcuts.Length;i++){
            shortcuts[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(gui.page==destinations[i],"Home shortcut opens page "+gui.page);
        }
        for(int i=0;i<Mikohime.ReviewStep;i++){
            gui.Show(i);
            Shot(gui,"small-"+i,754,493);
            Assert((credit.Visibility==Visibility.Visible)==(i==Mikohime.PerfPage),"Orbital theme shows the credit only on Perf Test "+i);
            Assert(profile.ExtentWidth<=profile.ViewportWidth+1 && profile.ViewportHeight>=185 &&
                ((Grid)gui.w.FindName("Masthead")).ActualHeight<=134,
                "compact layout keeps controls reachable on page "+i);
        }
        gui.Show(6);Shot(gui,"wide-background",1450,820);
        Assert(((Image)gui.w.FindName("Orbit")).ActualWidth<=910,"wide window caps the banner size");
        gui.Show(0);Shot(gui,"small-setup",754,493);
        Assert(Children<Button>(page).Any(b=>b.Content as string=="Choose game file"&&b.IsEnabled),"compact setup can choose a local game");
        Assert(theme.Content as string=="Classic theme"&&File.ReadAllText(choice)=="Orbital","Orbital available by explicit selection");
        var pref=new InternetPreference(data);
        pref.Save(false);
        await gui.LoadInternet();
        change();Shot(gui,"classic",1024,748);
        Assert(theme.Content as string=="Orbital theme"&&File.ReadAllText(choice)=="Classic"&&pref.Read()==false,"Classic selected without altering offline choice");
        Assert(((Image)gui.w.FindName("Orbit")).Visibility==Visibility.Collapsed&&((StackPanel)((Image)gui.w.FindName("Fox")).Parent).Visibility==Visibility.Collapsed,"original plain header and M branding selected");
        Assert(Children<Border>(page).Any(b=>b.CornerRadius.TopLeft==9),"Classic rounded panels");
        var next=new Mikohime(data);
        await next.LoadInternet();
        Assert(((Button)next.w.FindName("Theme")).Content as string=="Orbital theme"&&!next.releases.Allowed,"reopened app uses saved Classic theme and offline mode");
        var prompt=next.AskInternet();
        Shot(next,"classic-consent");
        ((Button)next.w.FindName("StayOffline")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await prompt;next.w.Close();
        for(int i=0;i<Mikohime.ReviewStep;i++){
            gui.Show(i);Shot(gui,"classic-small-"+i,754,493);
            Assert(profile.ExtentWidth<=profile.ViewportWidth+1&&profile.ViewportHeight>=170&&theme.IsEnabled,
                "compact Classic controls reachable on page "+i);
        }
        gui.Show(1);Shot(gui,"classic-java");
        var heap=Children<TextBox>(page).First();heap.Text="7424";
        change();Shot(gui,"orbital-java");
        Assert(gui.page==1&&Children<TextBox>(page).First()==heap&&gui.Prepare()["MIKO_HEAP_MIB"]=="7424","theme switch preserves memory edit and page");
        gui.Show(4);Shot(gui,"orbital-afap");
        var compression=Children<TextBox>(page).First();
        var overlay=Children<CheckBox>(page).Skip(1).First();
        compression.Text="16";overlay.IsChecked=false;
        change();Shot(gui,"classic-afap");
        Assert(gui.page==4&&Children<TextBox>(page).First().Text=="16"&&Children<CheckBox>(page).Skip(1).First().IsChecked==false,"unsaved AFAP controls retained");
        gui.proof="unchanged";gui.Show(Mikohime.ReviewStep);change();Shot(gui,"orbital-review");
        Assert(gui.proof=="unchanged"&&gui.page==Mikohime.ReviewStep&&calls==0&&!gui.releases.Allowed,"theme preserves review and makes no requests");
        Assert(File.ReadAllText(choice)=="Orbital"&&((Button)new Mikohime(data).w.FindName("Theme")).Content as string=="Classic theme","restoring Orbital also persists");
        gui.game=root;gui.SetInternet(true);await gui.homeReady;
        gui.Show(0);await gui.homeReady;
        int before=calls;
        gui.releases.Clear();
        change();
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Shot(gui,"classic-connected");
        var primary=(Button)gui.w.FindName("Primary");
        Assert(primary.ActualWidth>175&&primary.Content as string=="Review and Apply Settings","review action fits after changing themes");
        Assert(gui.releases.Allowed&&calls==before&&before>0,"connected Home does not restart release checks on theme change");
        gui.Show(7);await gui.versionsReady;
        Shot(gui,"classic-downloads");
        before=calls;
        change();Shot(gui,"orbital-downloads");
        Assert(calls==before&&gui.page==7,"Downloads keeps version results");
        File.WriteAllText(choice,"other");
        Assert(((Button)new Mikohime(data).w.FindName("Theme")).Content as string=="Orbital theme","unknown theme falls back to Classic");
    }
    static IEnumerable<T> Children<T>(DependencyObject elem) where T:DependencyObject{
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(elem);i++){
            var c=VisualTreeHelper.GetChild(elem,i);
            if(c is T)yield return (T)c;
            foreach(var j in Children<T>(c))yield return j;
        }
    }
    static async Task TestConsent(){
        var profile=Directory.CreateDirectory(Path.Combine(output,"Profile "+Guid.NewGuid().ToString("N"))).FullName;
        var gui=new Mikohime(profile);
        var preference=Path.Combine(profile,@"Mikohime\internet-access.txt");
        int calls=0;
        gui.releases.Read=url=>{calls++;return Task.FromResult("1.0.50");};
        var area=(StackPanel)gui.w.FindName("Page");
        Func<string,Button> named=id=>(Button)gui.w.FindName(id);
        Func<string,Button> find=label=>Children<Button>(area).First(b=>(b.Content as string)==label);
        bool first=true;
        Func<bool,Task> answer=async yes=>{
            var prompt=first?gui.LoadInternet():gui.AskInternet();
            Assert(!prompt.IsCompleted&&!((Grid)gui.w.FindName("ContentArea")).IsEnabled&&
                !((Border)gui.w.FindName("Sidebar")).IsEnabled,"consent blocks page and sidebar until answered");
            if(first)Shot(gui,"internet-consent");
            first=false;
            named(yes?"AllowInternet":"StayOffline").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await prompt;
            Assert(gui.releases.Allowed==yes&&named("Internet").Content.ToString()==(yes?"Internet on":"Internet off"),"choice reflected in header "+yes);
            Assert(File.ReadAllText(preference)==(yes?"Yes":"No"),"only the choice is saved "+yes);
            var reopened=new Mikohime(profile);
            int attempts=0;
            reopened.releases.Read=url=>{attempts++;return Task.FromResult("1.0.50");};
            Assert(reopened.LoadInternet().IsCompleted && reopened.releases.Allowed==yes &&
                ((Border)reopened.w.FindName("Consent")).Visibility==Visibility.Collapsed &&
                ((Button)reopened.w.FindName("Internet")).Content.ToString()==(yes?"Internet on":"Internet off"),
                "fresh window restores choice without a popup "+yes);
            await reopened.releases.Latest("mock");
            Assert(attempts==(yes?1:0),"restored preference gates the first request "+yes);
            reopened.w.Close();
        };
        Assert(!gui.releases.Allowed&&await gui.releases.Latest("unused")==null&&calls==0,"no connections possible before consent");
        await answer(false);
        var fixture=Path.Combine(output,"Offline "+Guid.NewGuid().ToString("N").Substring(0,8));
        Directory.CreateDirectory(Path.Combine(fixture,"starsector-core"));
        File.WriteAllText(Path.Combine(fixture,"starsector.exe"),"");
        Package.Install(fixture,Package.Changes(fixture));
        // Trap attempts at the PowerShell HTTP boundary, even if an AFAP scan
        // handles the resulting exception by marking the candidate invalid.
        var scripts=Path.Combine(fixture,@"mikohime\configurator\windows");
        File.AppendAllText(Path.Combine(scripts,"Release.ps1"),"\r\nfunction Invoke-RestMethod { [IO.File]::WriteAllText((Join-Path $PWD.Path 'request.txt'),'attempted');throw 'HTTP sentinel' }\r\n");
        var version=Path.Combine(fixture,@"mods\Unfamiliar AFAP");
        var agent=Directory.CreateDirectory(Path.Combine(version,"agent")).FullName;
        File.WriteAllText(Path.Combine(version,"mod_info.json"),"{\"id\":\"afap\",\"version\":\"79.22.23\"}");
        File.WriteAllText(Path.Combine(agent,"AFAPAgent.jar"),"untrusted");
        var fields=new Fields{{"GUI_NETWORK_CONSENT","Yes"}};
        var data=new Snapshot(await Engine.Run(fixture,"scan",fields));
        var marker=Path.Combine(fixture,"request.txt");
        Assert(data.Number("InvalidAfap")==1&&!File.Exists(marker),"offline scan refuses unrecognized AFAP locally despite supplied consent field");
        foreach(var action in new[]{"Download_FastRendering","Download_Prepatcher","Download_VramOptimizer","Download_AFAP","cache","InstallOpenAlAddon","jdk27","jdk28"}){
            try{await Engine.Run(fixture,action,fields);throw new Exception("Allowed "+action);}
            catch(IOException e){Assert(e.Message.Contains("Internet access is off"),"offline backend blocks "+action);}
        }
        var unknown=Path.Combine(fixture,"unknown.zip");
        File.WriteAllText(unknown,"unrecognized archive");
        try{await Engine.Run(fixture,"Import_FastRendering",new Fields{{"GUI_ARCHIVE",unknown}});throw new Exception("Unknown ZIP accepted");}
        catch(IOException e){Assert(e.Message.Contains("Internet access is off")&&!File.Exists(marker),"offline ZIP verification does not fall back to GitHub");}
        gui.game=fixture;gui.scan=Snapshot.Preview();gui.scan["FastRenderingVersion"]="v1.0.10";gui.scan["ResourceCacheVersion"]="v0.6.1";
        gui.Reset();gui.Show(0);await gui.homeReady;
        Shot(gui,"offline-home");
        Assert(!find("Download and install all").IsEnabled&&!find("Refresh").IsEnabled,"offline Home shows local information only");
        string result=await gui.InstallComponents((a,b,switchSource)=>{throw new Exception("Attempted batch");},gui.RunComponent);
        Assert(result=="","no offline batch requests");
        gui.Show(7);await gui.versionsReady;
        Shot(gui,"offline-downloads");
        foreach(string label in new[]{"Download","Refresh versions","Install or repair","Download in browser","Fast Rendering","VRAM Optimizer"})
            Assert(!find(label).IsEnabled,"offline control disabled "+label);
        Assert(!Children<Button>(area).Any(b=>b.IsEnabled&&b.Content.ToString().StartsWith("Install Java"))&&
            find("Import ZIP").IsEnabled&&find("Reset cache").IsEnabled,"Java downloads off, local imports and cache management on");
        gui.Show(4);Assert(!find("Download latest").IsEnabled&&find("Import ZIP").IsEnabled&&calls==0,"AFAP offline without version requests");
        await answer(true);
        Assert(find("Download latest").IsEnabled,"explicit opt-in enables download controls");
        gui.Show(7);await gui.versionsReady;
        Assert(calls==4&&find("Download").IsEnabled,"mock version checks begin only after opt-in");
        await answer(false);
        gui.Show(0);await gui.homeReady;
        Assert(calls==4&&!find("Download and install all").IsEnabled,"revocation stops checks");
        File.WriteAllText(preference,"Yes extra");
        var corrupt=new Mikohime(profile);
        var pending=corrupt.LoadInternet();
        Assert(!pending.IsCompleted&&!corrupt.releases.Allowed,"invalid preference asks again while offline");
        ((Button)corrupt.w.FindName("StayOffline")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await pending;
        Assert(new InternetPreference(profile).Read()==false,"new answer repairs the saved preference");
        Assert(new InternetPreference(Path.Combine(profile,"another user")).Read()==null,"other users have no inherited choice");
        using(var locked=File.Open(preference,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
            Assert(new InternetPreference(profile).Read()==null,"unreadable choice does not grant permission");
        }
        // Scanning installed agents stays local even if online features are enabled.
        await Engine.Run(fixture,"scan",new Fields(),online:true);
        Assert(!File.Exists(marker),"installed AFAP discovery never requests release metadata");
        // Simulate v1.0.10 appearing after the GUI prepared a fresh install.
        FixtureJar(Path.Combine(fixture,@"starsector-core\fr.jar"),"1.0.10","com.genir.renderer.agent.Agent");
        File.WriteAllText(Path.Combine(fixture,@"starsector-core\fr.version.txt"),"v1.0.10");
        try{await Engine.Run(fixture,"Download_FastRendering",new Fields(),online:true);throw new Exception("Unapproved switch");}
        catch(IOException ex){Assert(ex.Message.Contains("new download source")&&!File.Exists(marker),"installer rejects a stale renderer scan before contacting GitHub");}
        try{await Engine.Run(fixture,"Download_FastRendering",new Fields{{"GUI_FR_SWITCH","1"}},online:true);}
        catch(IOException){}
        Assert(File.Exists(marker),"approved renderer update reaches the simulated release check");
        File.Delete(marker);
        try{await Engine.Run(fixture,"Download_AFAP",new Fields(),online:true);}
        catch(IOException){}
        Assert(File.Exists(marker),"explicit AFAP downloads still reach the release verification sentinel");
    }
    static string RendererArchive(string releases){
        return Directory.GetFiles(releases,"FastRendering-v*.zip")
            .OrderByDescending(p=>new Version(Path.GetFileNameWithoutExtension(p).Substring("FastRendering-v".Length))).FirstOrDefault()
            ?? Directory.GetFiles(releases,"fast_rendering_v*.zip").Single();
    }
    static async Task TestVersions(Mikohime gui,bool live){
        gui.game=root;
        gui.scan=Snapshot.Preview();
        gui.scan["FastRenderingVersion"]="v1.0.10";
        gui.scan.Patch[0][2]="0.24.1";
        gui.scan["VramOptimizerAvailable"]="Yes";
        gui.scan["VramOptimizerVersion"]="v1.0.51";
        gui.scan["ResourceCacheVersion"]="v0.6.1";
        gui.Reset();
        var urls=new List<string>();
        var gate=new TaskCompletionSource<bool>();
        gui.releases.Read=async url=>{
            urls.Add(url);
            if(live)return await gui.releases.Fetch(url);
            await gate.Task;
            if(url.Contains("AFAP"))return "0.4.2";
            if(url.Contains("Prepatcher"))return "0.24.2";
            if(url.Contains("Resource-Cache"))return "0.6.1";
            if(url.Contains("VramOptimizer"))return "1.0.51";
            return "1.0.10";
        };
        gui.Show(7);
        Assert(urls.Distinct().Count()==5 && urls.Any(u=>u.Contains("/cyrrp/AFAP/")),"five distinct endpoints, including AFAP");
        Assert(urls.Contains("https://api.github.com/repos/cyrrp/starsector-render/releases/latest") &&
            Package.Settings()["FastRenderingReleasesUrl"]=="https://github.com/cyrrp/starsector-render/releases/latest" &&
            ReleaseChecks.Compare("v1.0.10","1.1.1")=="Update","Fast Rendering checks and links follow cyrrp releases");
        if(!live){
            Assert(!gui.busy&&!gui.versionsReady.IsCompleted,"release checks do not block navigation");
            gui.Show(1);gui.Show(7);
            Assert(urls.Count==5,"in-flight requests shared");
            gate.SetResult(true);
        }
        await gui.versionsReady;
        Shot(gui,live?"versions-live":"versions");
        var area=(StackPanel)gui.w.FindName("Page");
        Func<string[]> labels=()=>Children<TextBlock>(area).Select(b=>new System.Windows.Documents.TextRange(b.ContentStart,b.ContentEnd).Text).Where(x=>x.Contains("•")).ToArray();
        foreach(var label in labels())Log(label);
        Assert(labels().Count(x=>x.Contains("Latest")||x.Contains("Update")||x.Contains("Newer than release"))==5,"all release statuses shown");
        if(live)return;
        Assert(labels().Count(x=>x.Contains("Latest"))==4 && labels().Any(x=>x.Contains("v0.24.1")&&x.Contains("Update")&&x.Contains("v0.24.2")),"four latest and one update");
        Assert(Children<Button>(area).Count(b=>b.IsEnabled && (b.Content as string)=="Update")==1,"only outdated component offers Update");
        gui.Show(0);gui.Show(7);await gui.versionsReady;
        Assert(urls.Count==5,"navigation uses cached release tags");
        gui.scan.Afap[0][2]="0.4.1";
        gui.Show(7);await gui.versionsReady;
        Assert(labels().Any(x=>x.Contains("v0.4.1")&&x.Contains("Update")),"AFAP uses numeric release comparison");
        gui.releases.Read=u=>{if(u.Contains("/AFAP/"))throw new IOException("offline");return Task.FromResult("1.0.10");};
        Children<Button>(area).First(b=>(b.Content as string)=="Refresh versions").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await gui.versionsReady;
        Assert(labels().Any(x=>x.Contains("v0.4.1")&&x.Contains("Unknown"))&&labels().Any(x=>x.Contains("v1.0.10")&&x.Contains("Latest")),"offline check isolated");
        gui.releases.Read=u=>Task.FromResult("0.4.1");
        Children<Button>(area).First(b=>(b.Content as string)=="Retry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await gui.versionsReady;
        Assert(labels().Any(x=>x.Contains("v0.4.1")&&x.Contains("Latest")),"Retry does not install");
        gui.scan.Afap.Clear();gui.scan["InvalidAfap"]="1";gui.Show(7);await gui.versionsReady;
        Assert(Children<TextBlock>(area).Any(b=>b.Text=="Unreadable agent"),"invalid AFAP cannot show Latest");
        Assert(ReleaseChecks.Compare("v1.0.9","1.0.10")=="Update"&&ReleaseChecks.Compare("v1.0.10-rc1","1.0.10")=="Update"&&
            ReleaseChecks.Compare("v1.0.11","1.0.10")=="Newer than release"&&ReleaseChecks.Compare("unknown","1.0.10")=="Unknown","numeric, prerelease, ahead and unknown");
    }
    static void FixtureJar(string path,string version,string agent){
        using(var zip=System.IO.Compression.ZipFile.Open(path,System.IO.Compression.ZipArchiveMode.Create)){
            using(var writer=new StreamWriter(zip.CreateEntry("META-INF/MANIFEST.MF").Open()))
                writer.Write("Manifest-Version: 1.0\r\nImplementation-Version: "+version+"\r\nPremain-Class: "+agent+"\r\n\r\n");
            using(var stream=zip.CreateEntry(agent.Replace('.','/')+".class").Open()){
                var header=new byte[]{202,254,186,190,0,0,0,61,0,1};
                stream.Write(header,0,header.Length);
            }
        }
    }
    static async Task TestHomeUpdates(Mikohime gui,bool live){
        var fixture=Path.Combine(output,"Updates "+Guid.NewGuid().ToString("N").Substring(0,8));
        Log("Fixture "+fixture);
        var core=Directory.CreateDirectory(Path.Combine(fixture,"starsector-core")).FullName;
        var mods=Directory.CreateDirectory(Path.Combine(fixture,"mods")).FullName;
        File.WriteAllText(Path.Combine(fixture,"starsector.exe"),"");
        Package.Install(fixture,Package.Changes(fixture));
        gui.game=fixture;
        var area=(StackPanel)gui.w.FindName("Page");
        Func<Button> install=()=>Children<Button>(area).Single(b=>(b.Content as string)=="Download and install all");
        Func<string> labels=()=>String.Join("\n",Children<TextBlock>(area).Select(t=>t.Text));
        var cacheJar=Path.Combine(core,"fr-resource-cache-agent.jar");
        FixtureJar(cacheJar,"0.6.0","dev.frresourcecache.FrResourceCacheAgent");
        var oldCache=File.ReadAllBytes(cacheJar);
        string fr=live?"1.0.9":"1.0.10";
        FixtureJar(Path.Combine(core,"fr.jar"),fr,"com.genir.renderer.agent.Agent");
        File.WriteAllText(Path.Combine(core,"fr.version.txt"),"v"+fr);
        var patch=Directory.CreateDirectory(Path.Combine(mods,"StarsectorPrepatcher-0.24.1")).FullName;
        FixtureJar(Path.Combine(Directory.CreateDirectory(Path.Combine(patch,"agent")).FullName,"StarsectorPrepatcherAgent.jar"),"0.24.1","com.starsector.prepatcher.agent.PrepatcherAgent");
        File.WriteAllText(Path.Combine(patch,"mod_info.json"),"{\"id\":\"starsector_prepatcher\",\"version\":\"0.24.1\"}");
        var config=Path.Combine(patch,"prepatcher.properties");
        File.WriteAllText(config,"keep this setting");
        string generated=Path.Combine(Directory.CreateDirectory(Path.Combine(fixture,"fr-resource-cache")).FullName,"resources.pack");
        File.WriteAllText(generated,"cached data");
        if(live){
            var oldAfap=Environment.GetEnvironmentVariable("MIKO_TEST_OLD_AFAP");
            if(!String.IsNullOrEmpty(oldAfap))await Engine.Run(fixture,"Import_AFAP",new Fields{{"GUI_ARCHIVE",oldAfap}});
            var vram=Directory.CreateDirectory(Path.Combine(mods,"VRAM Optimizer-Old")).FullName;
            const string version="{\"major\":1,\"minor\":0,\"patch\":50}";
            File.WriteAllText(Path.Combine(vram,"mod_info.json"),"{\"id\":\"VramOptimizer\",\"version\":"+version+"}");
            File.WriteAllText(Path.Combine(vram,"VOpt.version"),"{\"modVersion\":"+version+"}");
            VramPayload(vram);
        }else gui.releases.Read=u=>Task.FromResult(u.Contains("Resource-Cache")?"0.6.1":u.Contains("Prepatcher")?"0.24.2":"1.0.10");
        await gui.Refresh();gui.Show(0);await gui.homeReady;
        Shot(gui,"home-updates");
        Assert((string)((Button)gui.w.FindName("Primary")).Content=="Review and Apply Settings","footer leads to review and apply");
        Assert(install().IsEnabled&&labels().Contains("Updates")&&labels().Contains("v0.6.0  →  v0.6.1")&&labels().Contains("v0.24.1  →  v0.24.2"),"updates show installed and available versions");
        if(!live){
            Assert(labels().Contains("Missing")&&labels().Contains("AFAP startup cache, VRAM Optimizer")&&!labels().Contains("v1.0.10  →"),"missing and latest are distinguished");
            gui.releases.Clear();
            gui.releases.Read=u=>{if(u.Contains("Resource-Cache"))throw new IOException("offline");return Task.FromResult("0.0.1");};
            gui.Show(0);await gui.homeReady;
            Assert(labels().Contains("Couldn’t check FR Resource Cache")&&labels().Contains("Missing")&&!labels().Contains("Updates"),"offline and newer versions are excluded without hiding missing mods");
            gui.releases.Read=u=>Task.FromResult(u.Contains("Resource-Cache")?"0.6.1":u.Contains("Prepatcher")?"0.24.2":"1.0.10");
            Children<Button>(area).Single(b=>(b.Content as string)=="Refresh").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await gui.homeReady;
            Assert(labels().Contains("v0.6.0  →  v0.6.1"),"Home refresh retries version checks");
        }
        gui.draft["MIKO_FAST_RENDERING"]="0";gui.draft["MIKO_PREPATCHER"]="0";gui.draft["MIKO_RESOURCE_CACHE"]="0";
        var calls=new List<string>();
        var report=await gui.InstallComponents((title,prompt,switchSource)=>{
            Log(prompt);
            Assert(!switchSource,"updates without an original 1.0.10 handoff use the usual confirmation");
            Assert(prompt.Contains("Update\n")&&prompt.Contains("v0.24.1  →  v0.24.2")&&(live||prompt.Contains("Install\n")),"confirmation distinguishes installs and versioned updates");
            return true;
        },(action,values,stop)=>{
            calls.Add(action);
            if(live)return gui.RunComponent(action,values,stop);
            bool update=action=="cache"||action=="Download_Prepatcher";
            Assert(update?values.Get("GUI_UPDATE_FROM")!=""&&values.Get("GUI_UPDATE_TO")!=""&&values.Get("GUI_MISSING_ONLY")=="":values.Get("GUI_MISSING_ONLY")=="1","correct installation mode for "+action);
            return Task.FromResult("@PRESENT");
        });
        Log(report);await gui.homeReady;
        Assert(gui.draft.Get("MIKO_FAST_RENDERING")=="0"&&gui.draft.Get("MIKO_PREPATCHER")=="0"&&gui.draft.Get("MIKO_RESOURCE_CACHE")=="0","updating preserves disabled agents");
        Assert(File.ReadAllText(generated)=="cached data"&&File.ReadAllText(config)=="keep this setting","cache data and preferences survive");
        if(live){
            Assert(calls.Count==5&&!report.Contains("Needs attention")&&!install().IsEnabled&&labels().Contains("No updates available"),"all five actions verified and no updates remain");
            Assert(Directory.GetFiles(BackupHistory.Folder(fixture,"Components"),"fr-resource-cache-agent-*.jar",SearchOption.AllDirectories).Any(p=>File.ReadAllBytes(p).SequenceEqual(oldCache)),"old cache agent backed up intact");
        }else Assert(calls.SequenceEqual(new[]{"cache","Download_AFAP","Download_Prepatcher","Download_VramOptimizer"}),"mixed plan skips current Fast Rendering");
        if(!live){
            gui.releases.Clear();
            gui.releases.Read=u=>Task.FromResult(u.Contains("/starsector-render/")?"1.1.1":"0.0.1");
            calls.Clear();
            int asked=0;
            var cancelled=await gui.InstallComponents((title,message,switchSource)=>{
                asked++;
                Assert(switchSource&&message.Contains("v1.0.10  →  v1.1.1"),"Home includes the handoff before any downloads");
                return false;
            },(action,values,stop)=>{throw new Exception("Install after cancel");});
            Assert(asked==1&&cancelled=="","cancelling the handoff stops the entire batch");
            gui.Show(7);await gui.versionsReady;
            await TestRendererNotice(gui,area);
            await gui.InstallComponents((title,message,switchSource)=>switchSource,(action,values,stop)=>{
                calls.Add(action);
                Assert((values.Get("GUI_FR_SWITCH")=="1")==(action=="Download_FastRendering"),"approval scoped to renderer for "+action);
                return Task.FromResult("@PRESENT");
            });
            Assert(calls.Contains("Download_FastRendering"),"approved source change proceeds with the update");
        }
    }
    static async Task TestRendererNotice(Mikohime gui,Panel area){
        const string action="Download_FastRendering";
        Assert(Mikohime.SwitchesRendererSource(action,"v1.0.10")&&Mikohime.SwitchesRendererSource(action,"1.0.10"),"legacy renderer detected");
        Assert(new[]{"","1.0.9","1.0.10-cyrrp-rc1","v1.1.0","1.0.100"}.All(v=>!Mikohime.SwitchesRendererSource(action,v))&&
            !Mikohime.SwitchesRendererSource("Import_FastRendering","1.0.10")&&!Mikohime.SwitchesRendererSource("Download_AFAP","1.0.10"),
            "fresh installs, imports, other components and fork versions keep normal confirmation");
        string opened=null;bool? decision=null;
        var content=gui.RendererNotice("Example update",url=>opened=url,yes=>decision=yes);
        content.Resources=gui.w.Resources;
        content.Measure(new Size(546,600));content.Arrange(new Rect(0,0,546,content.DesiredSize.Height));content.UpdateLayout();
        var link=Children<TextBlock>(content).SelectMany(t=>t.Inlines.OfType<System.Windows.Documents.Hyperlink>()).Single();
        link.RaiseEvent(new RoutedEventArgs(System.Windows.Documents.Hyperlink.ClickEvent));
        Assert(opened=="https://github.com/cyrrp/starsector-render"&&decision==null,"review opens the repository without accepting");
        Children<Button>(content).Single(b=>(string)b.Content=="Continue download").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(decision==true,"explicit continue approves the download");

        gui.w.WindowStartupLocation=WindowStartupLocation.Manual;
        gui.w.ShowInTaskbar=false;gui.w.ShowActivated=false;
        gui.w.Left=-30000;gui.w.Top=-30000;gui.w.Show();
        await gui.w.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var update=Children<Button>(area).Single(b=>AutomationProperties.GetName(b)=="Update Fast Rendering");
        bool shown=false;
        var dismiss=gui.w.Dispatcher.InvokeAsync(()=>{
            var dialog=gui.w.OwnedWindows.Cast<Window>().FirstOrDefault();
            if(dialog==null)return;
            try{
                var text=String.Join(" ",Children<TextBlock>(dialog).Select(t=>t.Text));
                shown=text.Contains("Genir")&&text.Contains("Kirril")&&text.Contains("Starsector Prepatcher")&&text.Contains("fr.vmparams");
                var bmp=new RenderTargetBitmap((int)dialog.ActualWidth,(int)dialog.ActualHeight,96,96,PixelFormats.Pbgra32);
                bmp.Render(dialog);
                var image=new PngBitmapEncoder();image.Frames.Add(BitmapFrame.Create(bmp));
                using(var file=File.Create(Path.Combine(output,"renderer-notice.png")))image.Save(file);
                var cancel=Children<Button>(dialog).Single(b=>b.IsCancel);
                cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }finally{if(dialog.IsVisible)dialog.Close();}
        },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        update.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await dismiss;
        Assert(shown&&!gui.busy,"Downloads shows the themed handoff and Cancel leaves the installer idle");
        gui.w.Hide();
    }
    static async Task TestJavaBatch(Mikohime gui,string fixture){
        Assert(Path.GetFullPath(fixture).StartsWith(output+@"\Java batch ",StringComparison.OrdinalIgnoreCase)&&
            new FileInfo(Path.Combine(fixture,"starsector.exe")).Length==0&&
            File.ReadAllText(Path.Combine(fixture,@"mikohime\configurator\windows\Configurator.Helpers.ps1")).Contains(@"..\local.zip"),
            "isolated game and local Java archive");
        var area=(StackPanel)gui.w.FindName("Page");
        Func<Button> all=()=>Children<Button>(area).Single(b=>(b.Content as string)=="Download and install all");
        Func<string> labels=()=>String.Join("\n",Children<TextBlock>(area).Select(x=>x.Text));
        string saved=Path.Combine(fixture,"Miko_Simple.txt"),target=Path.Combine(fixture,"jdk-28+29");
        const string original="-Xmx4096m -XX:TieredStopAtLevel=4";
        File.WriteAllText(saved,original);
        await gui.LoadGame(fixture,"");
        await gui.homeReady;
        Assert(Mikohime.OnlyBundledJava17(gui.scan)&&gui.draft.Get("MIKO_JAVA")=="jre","real bundled Java 17 is the only runtime");
        Assert(labels().Contains("Java 28+29-ea")&&!all().IsEnabled,"Java is listed offline without enabling downloads");
        gui.SetInternet(true);await gui.homeReady;
        Assert(all().IsEnabled&&labels().Contains("Java 28+29-ea, Fast Rendering"),"Home includes Java in the missing list");
        Shot(gui,"java-batch-before");
        var before=gui.draft.ToArray();
        Func<string,Fields,Action,Task<string>> never=(a,f,c)=>{throw new Exception("Unexpected action "+a);};
        var declined=await gui.InstallComponents((title,prompt,switchSource)=>{
            Assert(prompt.Contains("Java 28+29-ea")&&prompt.Contains("Java 17")&&prompt.Contains("draft")&&prompt.Contains("AFAP"),"single confirmation explains the Java change");
            return false;
        },never);
        Assert(declined==""&&!Directory.Exists(target)&&before.SequenceEqual(gui.draft),"decline leaves Java files and draft unchanged");
        int calls=0;
        var report=await gui.InstallComponents((title,prompt,switchSource)=>true,async(action,fields,cancel)=>{
            Assert(++calls==1&&action=="jdk28"&&fields.Get("GUI_MISSING_ONLY")=="1","verified Java installer first in batch");
            var result=await gui.RunComponent(action,fields,cancel);
            cancel(); // Stop before any of the five live mod actions.
            return result;
        });
        Log(report);
        Assert(calls==1&&report.Contains("Java 28+29-ea is selected")&&!report.Contains("Needs attention"),"Java install confirmed after rescan");
        Assert(gui.scan.Java.Count==2&&gui.draft.Get("MIKO_JAVA")=="jdk-28+29"&&gui.draft.Get("MIKO_JAVA_VERSION")=="28","new Java 28 selected for review");
        Assert(gui.draft.Get("MIKO_HEAP_MIB")=="4096"&&File.ReadAllText(saved)==original&&File.Exists(Path.Combine(fixture,@"jre\bin\java.exe")),"saved profile, manual heap and bundled Java retained");
        Shot(gui,"java-batch-after");
        var late=await gui.RunComponent("jdk28",new Fields{{"GUI_MISSING_ONLY","1"}});
        Assert(late.Contains("@JAVA_SKIPPED"),"backend rechecks late runtime changes under the installer lock");
        await gui.LoadGame(fixture,"");
        Assert(gui.draft.Get("MIKO_JAVA")=="jre"&&!Mikohime.OnlyBundledJava17(gui.scan),"saved Java 17 can coexist with installed Java 28");
        await gui.InstallComponents((title,prompt,switchSource)=>{
            Assert(!prompt.Contains("Java 28"),"repeat run excludes installed Java even with Java 17 selected");
            return false;
        },never);
        // Exercise Java as the only missing item, independently of mod release versions.
        gui.scan=Snapshot.Preview();
        gui.scan["JavaVersion"]="17";gui.scan["JavaPath"]="jre";
        gui.scan["VramOptimizerAvailable"]="Yes";
        foreach(var key in new[]{"FastRenderingVersion","ResourceCacheVersion","VramOptimizerVersion"})gui.scan[key]="1.0.0";
        gui.releases.Read=u=>Task.FromResult("0.0.1");
        gui.scan.Java.RemoveAll(j=>j[2]=="28");
        Assert(!Mikohime.OnlyBundledJava17(gui.scan),"detected Java 27 excludes the automatic Java 28 download");
        gui.scan.Java.RemoveAll(j=>j[2]=="27");
        gui.Show(0);await gui.homeReady;
        Assert(!all().IsEnabled&&labels().Contains("jdk-28+29 already exists"),"unrecognized destination is listed for review and protected");
        gui.game=Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(fixture),"Empty target")).FullName;
        gui.Show(0);await gui.homeReady;
        Assert(all().IsEnabled&&labels().Contains("Java 28+29-ea"),"Java alone enables the Home batch when all five mods are current");
        gui.scan.Java[0][1]="Custom Java 17";
        Assert(!Mikohime.OnlyBundledJava17(gui.scan),"custom Java 17 alone does not trigger the bundled-runtime offer");
        gui.scan.Java.Clear();
        Assert(!Mikohime.OnlyBundledJava17(gui.scan),"empty inventory does not imply a bundled runtime");
    }
    static async Task TestInstallAll(Mikohime gui,bool live){
        var area=(StackPanel)gui.w.FindName("Page");
        Func<Button> button=()=>Children<Button>(area).Single(b=>(b.Content as string)=="Download and install all");
        Assert(!button().IsEnabled,"preview cannot install all");
        string fixture=Path.Combine(output,"Install All "+Guid.NewGuid().ToString("N").Substring(0,8));
        Log("Fixture "+fixture);
        string core=Directory.CreateDirectory(Path.Combine(fixture,"starsector-core")).FullName;
        string mods=Directory.CreateDirectory(Path.Combine(fixture,"mods")).FullName;
        File.WriteAllText(Path.Combine(fixture,"starsector.exe"),"");
        var enabled=Path.Combine(mods,"enabled_mods.json");
        var saved=Path.Combine(fixture,"Miko_Simple.txt");
        File.WriteAllText(enabled,"{\"enabledMods\":[]}");
        File.WriteAllText(saved,"keep my arguments");
        var dep=Directory.CreateDirectory(Path.Combine(mods,"A dependency")).FullName;
        File.WriteAllText(Path.Combine(dep,"mod_info.json"),"{\"id\":\"other\",\"dependencies\":[{\"id\":\"VramOptimizer\"},{\"id\":\"starsector_prepatcher\"},{\"id\":\"afap\"}]}");
        Package.Install(fixture,Package.Changes(fixture));
        gui.game=fixture;
        gui.draft["MIKO_LOGGING"]="Minimal";
        var expected=new[]{"Download_FastRendering","cache","Download_AFAP","Download_Prepatcher","Download_VramOptimizer"};
        int calls=0;
        Func<string,Fields,Action,Task<string>> never=(action,fields,stop)=>{throw new Exception("Unexpected download "+action);};
        var draftBeforePlan=gui.draft.ToArray();
        gui.scan.Afap.Clear();
        gui.scan.Afap.Add(new[]{"AFAP","AFAP one","1.0.0","true","true","false","false","1","revisionA"});
        gui.scan.Afap.Add(new[]{"AFAP","AFAP two","1.0.0","true","true","false","false","1","revisionB"});
        gui.afapIndex=1;
        gui.Show(4);
        Children<TextBox>(area).Single().Text="17";
        Children<CheckBox>(area).First().IsChecked=false;
        gui.Show(3);gui.Show(4);
        Assert(Children<TextBox>(area).Single().Text=="17"&&Children<CheckBox>(area).First().IsChecked==false,"AFAP options survive navigation");
        gui.afapIndex=0;gui.Show(4);
        Assert(Children<TextBox>(area).Single().Text=="1","AFAP drafts belong to individual installations");
        gui.afapIndex=1;gui.scan.Afap[1][8]="changed";gui.Show(4);
        Assert(Children<TextBox>(area).Single().Text=="17"&&!Children<Button>(area).Single(b=>(b.Content as string)=="Save AFAP settings").IsEnabled,"stale AFAP draft retained without accepting a new revision");
        var text=await gui.InstallComponents((title,message,switchSource)=>{
            calls++;
            Assert(!switchSource,"a fresh install does not show a maintainer change");
            Assert(message.Contains(fixture)&&new[]{"Fast Rendering","FR Resource Cache","AFAP","Prepatcher","VRAM Optimizer"}.All(message.Contains),"one confirmation covers five missing add-ons and ignores dependency ids");
            return false;
        },never);
        Assert(text==""&&calls==1&&button().IsEnabled,"declining makes no installations");
        Assert(gui.draft.SequenceEqual(draftBeforePlan),"planning an installation leaves every draft setting intact");
        gui.Show(4);
        Assert(gui.afapIndex==0&&gui.scan.Afap.Count==0,"cancel after AFAP removal leaves a valid selection");
        gui.Show(0);await gui.homeReady;
        Shot(gui,"all-missing");
        GameActivity.Track(fixture,true);
        try{
            gui.Show(0);Assert(!button().IsEnabled,"playing blocks the Home installer");
            try{await gui.InstallComponents((a,b,switchSource)=>true,never);throw new Exception("Running game accepted install all");}
            catch(IOException){Log("PASS running game blocked before scan");}
        }finally{GameActivity.Track(fixture,false);}
        var requested=new List<string>();
        if(live){
            text=await gui.InstallComponents((a,b,switchSource)=>true,(action,values,stop)=>{
                requested.Add(action);
                return gui.RunComponent(action,values,stop);
            });
            Log(text);
            Assert(requested.SequenceEqual(expected),"all five official download actions in order");
            Assert(gui.scan.Yes("FastRenderingAvailable")&&gui.scan.Yes("ResourceCacheAvailable")&&gui.scan.Patch.Count==1&&gui.scan.Afap.Count==1&&gui.scan.DdsCreatorPath(fixture)!="","all live packages verified, installed and detected");
            Assert(gui.draft.Get("MIKO_FAST_RENDERING")=="1"&&gui.draft.Get("MIKO_PREPATCHER")=="1"&&gui.draft.Get("MIKO_RESOURCE_CACHE")=="1","new agents ready for review");
        }else{
            text=await gui.InstallComponents((a,b,switchSource)=>true,(action,values,stop)=>{
                requested.Add(action);
                Assert(values.Get("GUI_MISSING_ONLY")=="1","missing-only guard for "+action);
                if(action=="Download_FastRendering")throw new IOException("test download error");
                if(action=="cache"){
                    File.WriteAllText(Path.Combine(core,"fr-resource-cache-agent.jar"),"test");
                    return Task.FromResult("installed");
                }
                stop();throw new IOException("cancelled");
            });
            Log(text);
            Assert(requested.SequenceEqual(expected.Take(3))&&text.Contains("test download error")&&text.Contains("Cancelled during AFAP")&&text.Contains("Not started"),"failure continues, cancellation stops queue and reports unfinished items");
            requested.Clear();
            File.WriteAllText(Path.Combine(core,"fr.jar"),"partial");
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(mods,"Renamed AFAP","agent")).FullName,"AFAPAgent.jar"),"unverified");
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(mods,"Old patch")).FullName,"mod_info.json"),"{\"id\":\"starsector_prepatcher\"}");
            text=await gui.InstallComponents((a,b,switchSource)=>{
                Assert(b.Contains("VRAM Optimizer")&&!b.Contains("Fast Rendering")&&!b.Contains("Prepatcher")&&!b.Contains("AFAP")&&!b.Contains("FR Resource Cache"),"rescan excludes incomplete, incompatible and unverified installs");
                File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(mods,"New VRAM")).FullName,"mod_info.json"),"{\"id\":\"VramOptimizer\"}");
                return true;
            },(action,values,stop)=>{requested.Add(action);return gui.RunComponent(action,values,stop);});
            Assert(requested.SequenceEqual(expected.Skip(4))&&text.Contains("Already present")&&!text.Contains("Needs attention"),"late installation is skipped at the installer");
        }
        await gui.homeReady;Assert(!button().IsEnabled,"all present disables Home action");
        Shot(gui,"all-present");
        gui.draft["MIKO_FAST_RENDERING"]="0";
        text=await gui.InstallComponents((a,b,switchSource)=>{throw new Exception("Unexpected confirmation");},never);
        Assert(text.Contains("No missing")&&gui.draft.Get("MIKO_FAST_RENDERING")=="0","second run does not install or re-enable anything");
        foreach(var action in expected){
            string result=await Engine.Run(fixture,action,new Fields{{"GUI_MISSING_ONLY","1"}},online:true);
            Assert(result.Contains("@PRESENT"),"existing files protected at write time for "+action);
        }
        Assert(File.ReadAllText(enabled)=="{\"enabledMods\":[]}"&&File.ReadAllText(saved)=="keep my arguments"&&gui.draft.Get("MIKO_LOGGING")=="Minimal","saved launcher, mod list and draft preferences unchanged");
    }
    static async Task TestCacheReset(Mikohime gui){
        string root=Path.Combine(output,"FR Test "+Guid.NewGuid().ToString("N"));
        string core=Directory.CreateDirectory(Path.Combine(root,"starsector-core")).FullName;
        File.WriteAllText(Path.Combine(root,"starsector.exe"),"");
        string cache=Path.Combine(root,"fr-resource-cache");
        string agent=Path.Combine(core,"fr-resource-cache-agent.jar");
        File.WriteAllText(agent,"original");
        var area=(StackPanel)gui.w.FindName("Page");
        Func<Button> reset=()=>Children<Button>(area).Single(b=>(b.Content as string)=="Reset cache");
        gui.Show(7);
        Assert(!reset().IsEnabled,"preview blocks reset");
        Assert(((TextBlock)gui.w.FindName("Footer")).Text=="Preview only","Downloads preview does not report game activity");
        gui.game=root;
        gui.releases.Read=url=>Task.FromResult("0.6.1");
        gui.scan["ResourceCacheVersion"]="v0.6.1";
        gui.Show(7);await gui.versionsReady;
        Assert(reset().IsEnabled&&FrResourceCache.Reset(root)==0&&!Directory.Exists(cache),"missing cache is a no-op");
        Directory.CreateDirectory(cache);
        string[] names={"resources.pack","resources.index","resources.order","resources.index.tmp","resources.order.tmp",
            "resources.compact.marker","resources.index.bak","resources.pack.bak","resources.pack.compact.tmp","resources.index.compact.tmp","cache.lock"};
        var paths=names.Select(n=>Path.Combine(cache,n)).ToArray();
        foreach(var file in paths)File.WriteAllText(file,"cache");
        var other=Path.Combine(cache,"resources.keep");
        var nested=Directory.CreateDirectory(Path.Combine(cache,"other")).FullName;
        var outside=Path.Combine(root,"resources.pack");
        foreach(var file in new[]{other,outside,Path.Combine(nested,"resources.pack")})File.WriteAllText(file,"keep");
        var status=new TextBlock();
        string asked="";
        await gui.ResetResourceCache(status,(title,message)=>{asked=message;return false;});
        Assert(asked.Contains(cache)&&paths.All(File.Exists),"cancel preserves all files and prompt identifies the chosen game");
        Action<string> blocked=why=>{
            try{FrResourceCache.Reset(root);throw new Exception("Reset allowed during "+why);}
            catch(IOException){Assert(paths.Take(10).All(File.Exists),"cache data preserved during "+why);}
        };
        GameActivity.Track(root,true);
        try{
            gui.Show(7);
            Assert(!reset().IsEnabled,"running game disables reset");
            blocked("gameplay");
        }finally{GameActivity.Track(root,false);}
        using(File.Open(paths.Last(),FileMode.Open,FileAccess.ReadWrite,FileShare.None))blocked("agent lock");
        using(File.Open(paths.First(),FileMode.Open,FileAccess.ReadWrite,FileShare.None))blocked("locked pack");
        File.WriteAllText(paths.Last(),"");
        gui.Show(7);await gui.versionsReady;
        ((ScrollViewer)gui.w.FindName("Scroll")).ScrollToVerticalOffset(408);
        Shot(gui,"cache-reset");
        Assert(FrResourceCache.Reset(root)==paths.Length&&paths.All(p=>!File.Exists(p)),"clears agent data, temporary files, backups and stale lock");
        Assert(Directory.Exists(cache)&&File.ReadAllText(other)=="keep"&&File.ReadAllText(outside)=="keep"&&
            File.ReadAllText(Path.Combine(nested,"resources.pack"))=="keep"&&File.ReadAllText(agent)=="original","preserves unrelated files, subfolders, cache directory and agent");
        File.WriteAllText(paths[0],"rebuilt");
        await gui.ResetResourceCache(status,(title,message)=>true);
        Assert(!File.Exists(paths[0])&&status.Text.Contains("Cache cleared")&&!gui.busy,"confirmed reset reports success");
        await gui.ResetResourceCache(status,(title,message)=>true);
        Assert(status.Text.Contains("No cache"),"repeated reset reports empty cache");
        gui.Show(9);
        ((ScrollViewer)gui.w.FindName("Scroll")).ScrollToBottom();
        Shot(gui,"about-thanks");
        Assert(Children<TextBlock>(area).Any(t=>t.Text==Mikohime.GuiLabel)&&
            Children<Button>(area).Any(b=>b.Content as string=="Changelog"),"About shows the release label and changelog");
        Assert(Children<TextBlock>(area).Last().Text=="~ Gaius Cassius"&&Children<TextBlock>(area).Any(x=>x.Text.Contains("Yue")&&x.Text.Contains("Wow, you really suck.")),"signed thank-you ends the About page");
    }
    static async Task TestDdsCreator(Mikohime gui){
        string name="VRAM Optimizer (Test)!";
        var folder=Path.Combine(output,"DDS Test "+Guid.NewGuid().ToString("N"));
        var bin=Directory.CreateDirectory(Path.Combine(folder,"mods",name,"bin")).FullName;
        var probe=Path.Combine(bin,"probe.txt");
        gui.game=folder;
        gui.releases.Read=url=>Task.FromResult("1.0.51");
        gui.scan["VramOptimizerAvailable"]="Yes";
        gui.scan["VramOptimizerVersion"]="v1.0.51";
        gui.scan["VramOptimizerFolder64"]=Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(name));
        var area=(StackPanel)gui.w.FindName("Page");
        Func<Button> button=()=>Children<Button>(area).Single(b=>(b.Content as string)=="Open DDSCreator");
        var pages=new Dictionary<int,string>{{3,"Mods & agents"},{7,"Downloads"}};
        foreach(var page in pages){
            gui.Show(page.Key);
            Assert(!button().IsEnabled,page.Value+" disables DDSCreator when the executable is missing");
        }
        File.Copy(Package.Exe,Path.Combine(bin,"DDSCreator.exe"));
        foreach(var page in pages){
            GameActivity.Track(folder,true);
            try{
                gui.Show(page.Key);
                Assert(!button().IsEnabled,page.Value+" disables DDSCreator while the game is running");
            }finally{GameActivity.Track(folder,false);}
            gui.Show(page.Key);
            if(page.Key==3)((ScrollViewer)gui.w.FindName("Scroll")).ScrollToBottom();
            Shot(gui,"dds-page-"+page.Key);
            Assert(button().IsEnabled&&!File.Exists(probe),page.Value+" waits for a click to launch DDSCreator");
            button().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<100&&!File.Exists(probe);i++)await Task.Delay(50);
            Assert(File.Exists(probe)&&File.ReadAllText(probe)==bin,page.Value+" starts DDSCreator in its bin folder without arguments");
            File.Move(probe,probe+"."+page.Key);
        }
        gui.scan["VramOptimizerFolder64"]=Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(@"..\other"));
        Assert(gui.scan.DdsCreatorPath(folder)=="","DDSCreator rejects a path in place of a folder name");
    }
    static async Task DuringModBuild(string runtime,Func<Task> run){
        var info=new System.Diagnostics.ProcessStartInfo(Path.Combine(runtime,"bin","java.exe"),
            "-Dproject=Starsector -classpath . ModBuild"){
            WorkingDirectory=output,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true
        };
        using(var worker=System.Diagnostics.Process.Start(info)){
            try{
                Assert(await worker.StandardOutput.ReadLineAsync()=="ready"&&!worker.HasExited,"unrelated Java build active in game JDK");
                await run();
                Assert(!worker.HasExited,"unrelated Java process remained running");
            }finally{
                worker.StandardInput.Close();
                if(!worker.WaitForExit(5000))throw new Exception("Build fixture did not exit.");
            }
        }
    }
    static async Task WaitForGameExit(string root){
        for(int i=0;i<100&&GameActivity.IsRunning(root);i++)await Task.Delay(100);
        if(GameActivity.IsRunning(root))throw new Exception("Game did not exit");
    }
    static void SelectDirectLaunch(Mikohime gui,bool value){
        var check=(CheckBox)gui.w.FindName("DirectLaunch");
        check.IsChecked=value;
        check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    // Exercise the installed generator, including its batch variable escaping.
    static void GenerateLaunchers(string folder,string runtime){
        foreach(var action in new[]{"WriteLauncherPending","WriteSilentLauncherPending"}){
            var info=new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"),
                @"/d /v:on /c mikohime\configurator\windows\Configurator.Generation.cmd "+action){
                WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true};
            info.EnvironmentVariables["JavaPath"]=runtime;
            info.EnvironmentVariables["JavaHomeLaunch"]=@"..\"+runtime;
            info.EnvironmentVariables["LauncherOutputFile"]="Miko_Rouge.bat";
            info.EnvironmentVariables["SilentLauncherOutputFile"]="Miko_Silent.bat";
            using(var process=System.Diagnostics.Process.Start(info)){
                process.WaitForExit();
                if(process.ExitCode!=0)throw new Exception("Failed to generate test launchers: "+action);
            }
        }
    }
    static async Task TestLaunchMenu(Mikohime gui){
        var folder=Directory.CreateDirectory(Path.Combine(output,"Vanilla "+Guid.NewGuid().ToString("N"))).FullName;
        Directory.CreateDirectory(Path.Combine(folder,"starsector-core"));
        File.WriteAllText(Path.Combine(folder,"starsector.exe"),"");
        Package.Install(folder,Package.Changes(folder));
        var bin=Directory.CreateDirectory(Path.Combine(folder,"Test Java 28","bin")).FullName;
        File.Copy(Package.Exe,Path.Combine(bin,"java.exe"));
        File.WriteAllText(Path.Combine(folder,"Miko_Simple.txt"),"com.fs.starfarer.StarfarerLauncher\r\n");
        GenerateLaunchers(folder,"Test Java 28");
        Assert(gui.SavedLaunch(folder).Arguments.EndsWith(@".\Miko_Silent.bat"),"standard launch uses Silent even on a runtime without javaw");
        SelectDirectLaunch(gui,true);
        var fallback=gui.SavedLaunch(folder);
        Assert(fallback.CreateNoWindow&&fallback.FileName.EndsWith(@"\bin\java.exe"),"silent launch stays hidden when javaw is missing");
        SelectDirectLaunch(gui,false);
        Assert(gui.VanillaLaunch(folder).Arguments.Contains("Miko_Rouge.bat --launcher"),"dropdown targets the generated Rouge batch");
        gui.game=folder;
        var popup=(System.Windows.Controls.Primitives.Popup)gui.w.FindName("LaunchMenu");
        var item=(Button)gui.w.FindName("Vanilla");
        // WPF coerces Popup.IsOpen to false until its owning window is loaded.
        gui.w.WindowStartupLocation=WindowStartupLocation.Manual;
        gui.w.ShowInTaskbar=false;gui.w.ShowActivated=false;
        gui.w.Left=-30000;gui.w.Top=-30000;
        gui.w.Show();
        await gui.w.Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        foreach(int page in new[]{0,Mikohime.DoneStep}){
            gui.Show(page);
            Shot(gui,"menu-"+page);
            var arrow=(Button)gui.w.FindName(page==0?"LaunchArrow":"PrimaryArrow");
            arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(popup.IsOpen&&arrow.IsEnabled&&item.IsEnabled,"vanilla dropdown opens on page "+page);
            var marker=Path.Combine(folder,"starsector-core","vanilla.txt");
            item.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<100&&!File.Exists(marker);i++)await Task.Delay(50);
            await WaitForGameExit(folder);
            Assert(!popup.IsOpen&&File.ReadAllText(marker)==@"@..\Miko_Simple.txt","dropdown launches with saved Mikohime settings on page "+page);
            File.Delete(marker);
            ((Button)gui.w.FindName("Theme")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        gui.w.Close();
    }
    static void TestSilentMode(string fixture){
        var profile=Path.Combine(output,"Console "+Guid.NewGuid().ToString("N"));
        var path=Path.Combine(profile,@"Mikohime\silent-mode.txt");
        var app=new Mikohime(profile){game=fixture};
        Func<CheckBox> setting=()=>Children<CheckBox>((StackPanel)app.w.FindName("Page"))
            .Single(c=>((TextBlock)c.Content).Text=="Run game in silent mode");
        Action<bool> choose=value=>{
            var box=setting();
            box.IsChecked=value;
            box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        app.Show(5);Shot(app,"logging-classic");
        var preference=Path.Combine(profile,@"Mikohime\direct-launch.txt");
        var normal=app.SavedLaunch(fixture);
        Assert(!File.Exists(preference)&&((CheckBox)app.w.FindName("DirectLaunch")).IsChecked==false&&
            normal.FileName.EndsWith(@"\cmd.exe")&&normal.Arguments==@"/d /v:off /c .\Miko_Silent.bat"&&
            normal.WorkingDirectory==fixture&&normal.CreateNoWindow&&!normal.UseShellExecute,
            "default Launch runs Miko_Silent.bat from the game folder without parameters");
        app.proof="reviewed";
        var original=app.draft.ToArray();
        SelectDirectLaunch(app,true);
        Assert(File.ReadAllText(preference)=="Yes"&&app.proof=="reviewed"&&app.draft.SequenceEqual(original),
            "Direct launch is saved immediately without changing the draft or invalidating Review");
        var hidden=app.SavedLaunch(fixture);
        Assert(setting().IsChecked==true&&!File.Exists(path)&&hidden.CreateNoWindow&&hidden.FileName.EndsWith(@"\bin\javaw.exe")&&
            app.VanillaLaunch(fixture).CreateNoWindow,"silent mode defaults on for both launches without creating a preference");
        choose(false);
        ((Button)app.w.FindName("Theme")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Shot(app,"logging-orbital");
        var visible=app.SavedLaunch(fixture);
        var vanilla=app.VanillaLaunch(fixture);
        Assert(setting().IsChecked==false&&visible.FileName.EndsWith(@"\bin\java.exe")&&!visible.CreateNoWindow&&
            visible.Arguments==hidden.Arguments&&visible.WorkingDirectory==hidden.WorkingDirectory,
            "unchecking silent mode selects console Java and preserves direct launch arguments");
        Assert(!vanilla.CreateNoWindow&&vanilla.Arguments.Contains("Miko_Rouge.bat --launcher")&&
            app.proof=="reviewed"&&app.draft.SequenceEqual(original),"console mode keeps Rouge and leaves the reviewed settings intact");
        app=new Mikohime(profile){game=fixture};
        app.draft["MIKO_JAVA_VERSION"]="17";
        app.Show(5);
        Assert(setting().IsChecked==false&&setting().IsEnabled&&!app.SavedLaunch(fixture).CreateNoWindow,
            "console preference survives a restart and remains available with Java 17");
        Assert(((CheckBox)app.w.FindName("DirectLaunch")).IsChecked==true&&app.SavedLaunch(fixture).Arguments.StartsWith("-DlaunchDirect=true "),
            "Direct launch survives theme changes and restarts");
        SelectDirectLaunch(app,false);
        Assert(new Mikohime(profile).SavedLaunch(fixture).Arguments==normal.Arguments&&app.SavedLaunch(fixture).CreateNoWindow,
            "turning off Direct launch restores the original Silent batch independently of the console preference");
        File.WriteAllText(preference,"?");
        Assert(new Mikohime(profile).SavedLaunch(fixture).Arguments==normal.Arguments,"invalid launch choice defaults to Silent");
        SelectDirectLaunch(app,true);
        choose(true);
        app=new Mikohime(profile){game=fixture};
        app.Show(5);
        Assert(setting().IsChecked==true&&app.SavedLaunch(fixture).CreateNoWindow&&app.VanillaLaunch(fixture).CreateNoWindow,
            "rechecking silent mode persists for direct and vanilla launches");
        File.WriteAllText(path,"?");
        Assert(new Mikohime(profile).SavedLaunch(fixture).CreateNoWindow,"invalid preferences fall back to silent mode");
    }
    static async Task TestLaunch(Mikohime gui){
        string fixture=Path.Combine(output,"Launch Test"),core=Path.Combine(fixture,"starsector-core");
        var launch=(Button)gui.w.FindName("Launch");
        Assert(!launch.IsEnabled,"preview cannot launch");
        Assert(new FileInfo(Path.Combine(fixture,"starsector.exe")).Length==0,"isolated launch fixture");
        var picker=Mikohime.GamePicker();
        Assert(picker.Filter.Split('|')[1]=="starsector.exe;fr.bat;fr.exe"&&picker.CheckFileExists&&String.IsNullOrEmpty(picker.FileName),
            "game picker lists all three launchers without preselecting a filename");
        string frBat=Path.Combine(core,"fr.bat"),frExe=Path.Combine(core,"fr.exe");
        if(!File.Exists(frBat))File.WriteAllBytes(frBat,new byte[0]);
        if(!File.Exists(frExe))File.WriteAllBytes(frExe,new byte[0]);
        Assert(Package.GameFolderForLauncher(Path.Combine(fixture,"Starsector.EXE"))==fixture&&
            Package.GameFolderForLauncher(frBat)==fixture&&Package.GameFolderForLauncher(frExe)==fixture,
            "Starsector and both Fast Rendering launchers resolve to the same installation");
        Assert(Package.GameFolderForLauncher(Path.Combine(fixture,"Starsector-CORE","FR.BAT"))==fixture&&
            Package.GameFolderForLauncher(Path.Combine(fixture,"Fr.Exe"))==fixture,"launcher matching handles filename case and game-root launchers");
        Assert(Package.GameFolderForLauncher(Path.Combine(fixture,"unrelated.bat"))==null&&
            Package.GameFolderForLauncher(Path.Combine(core,"fr.exe.bak"))==null&&
            !Package.Game(Package.GameFolderForLauncher(Path.Combine(fixture,"mods","fr.exe"))),
            "unrelated files and launchers outside the game layout are rejected");
        gui.game=fixture;gui.Show(0);
        Assert(!launch.IsEnabled&&!((Button)gui.w.FindName("LaunchArrow")).IsEnabled,"first setup needs Apply for both launch modes");
        Assert(Mikohime.DisplayOptions("2560x1600","true","false")=="-DstartRes=2560x1600 -DstartFS=true -DstartSound=false"&&
            Mikohime.DisplayOptions("1920x1080 & echo x","true","bad")=="-DstartRes=1280x720 -DstartFS=false -DstartSound=true","remembered display settings and safe defaults");
        Package.Install(fixture,Package.Changes(fixture));
        var first=new Mikohime(Path.Combine(output,"Test Preferences"));
        await first.Connect(Package.GameFolderForLauncher(frBat));
        var recommendations=(Button)first.w.FindName("AcceptScan");
        Assert(first.game==null&&recommendations.Visibility==Visibility.Visible&&
            (string)recommendations.Content=="Use recommendations","first-time setup still waits for confirmation");
        recommendations.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(first.game==fixture&&!((Button)first.w.FindName("Launch")).IsEnabled,"first-time setup still requires Review and Apply");
        var simple=Path.Combine(fixture,"Miko_Simple.txt");
        string initial="-Xmx768m\r\n-Dprobe=saved-settings\r\n-classpath .\r\ncom.fs.starfarer.StarfarerLauncher\r\n";
        File.WriteAllText(simple,initial);
        GenerateLaunchers(fixture,"Test Java 28");
        TestSilentMode(fixture);
        var silent=Path.Combine(fixture,"Miko_Silent.bat");
        var launcher=File.ReadAllText(silent);
        var rouge=Path.Combine(fixture,"Miko_Rouge.bat");
        var rougeScript=File.ReadAllText(rouge);
        string header=File.ReadAllText(Path.Combine(fixture,"mikohime","DefaultPath"));
        Assert(launcher==header+"\r\nstart \"\" \"..\\Test Java 28\\bin\\javaw.exe\" @..\\Miko_Simple.txt\r\nexit /b\r\n"&&
            !launcher.Contains("Mikohime.exe")&&!launcher.Contains("launchDirect")&&!launcher.Contains("MIKO_START"),
            "Silent uses the original standalone header, javaw and only the saved arguments");
        File.WriteAllText(silent,launcher+"echo unexpected\r\n");
        try{gui.SavedLaunch(fixture);throw new Exception("Accepted an altered Silent batch");}
        catch(IOException ex){Assert(ex.Message.Contains("differs"),"standard launch refuses edited Silent commands");}
        File.WriteAllText(silent,rougeScript.Substring(0,rougeScript.IndexOf("\"..\\Test Java 28",StringComparison.Ordinal))+
            "start \"\" \"..\\Test Java 28\\bin\\javaw.exe\" %MIKO_START% @..\\Miko_Simple.txt\r\nexit /b\r\n");
        Assert(gui.SavedLaunch(fixture).Arguments.EndsWith(@"Miko_Silent.bat --launcher"),"older dual-mode Silent opens the launcher before regeneration");
        File.WriteAllText(silent,"start \"\" \"..\\Test Java 28\\bin\\javaw.exe\" -DlaunchDirect=true %MIKO_VIDEO% @..\\Miko_Simple.txt\r\n");
        Assert(gui.SavedLaunch(fixture).Arguments==@"@..\Miko_Simple.txt","older direct-only Silent uses saved Java without bypassing the launcher");
        SelectDirectLaunch(gui,true);
        Assert(gui.SavedLaunch(fixture).Arguments.StartsWith("-DlaunchDirect=true "),"Direct launch can read an older Silent batch");
        SelectDirectLaunch(gui,false);
        File.WriteAllText(silent,launcher.Replace("Test Java 28","Missing Java"));
        File.WriteAllText(rouge, "\"..\\Test Java 28\\bin\\java.exe\" -DlaunchDirect=true %MIKO_VIDEO% @..\\Miko_Simple.txt\r\n");
        var legacy=gui.VanillaLaunch(fixture);
        Assert(legacy.FileName.EndsWith(@"\Test Java 28\bin\java.exe")&&legacy.Arguments==@"@..\Miko_Simple.txt"&&legacy.WorkingDirectory==core,
            "older Rouge launchers use saved Java and arguments without direct mode");
        File.WriteAllText(rouge,rougeScript+"\r\nrem unexpected command\r\n");
        try{gui.VanillaLaunch(fixture);throw new Exception("Accepted an altered batch file");}
        catch(IOException ex){Assert(ex.Message.Contains("differs"),"custom batch commands are not executed");}
        File.WriteAllText(rouge,rougeScript);
        var vanilla=gui.VanillaLaunch(fixture);
        Assert(vanilla.WorkingDirectory==fixture&&vanilla.Arguments.Contains("Miko_Rouge.bat --launcher")&&vanilla.CreateNoWindow&&!vanilla.UseShellExecute,
            "vanilla launcher selects Rouge even if Silent points to another runtime");
        File.WriteAllText(silent,launcher);
        var opening=new Mikohime(Path.Combine(output,"Test Preferences"));
        var startup=opening.Connect(Package.GameFolderForLauncher(frExe));
        var play=(Button)opening.w.FindName("Launch");
        var draft=opening.draft;
        Assert(!opening.busy&&!startup.IsCompleted&&play.IsEnabled&&((Grid)opening.w.FindName("ContentArea")).IsEnabled,"startup scan leaves navigation and launch enabled");
        Shot(opening,"scanning");
        ((Button)opening.w.FindName("Theme")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(play.IsEnabled,"theme switch during startup preserves the active launcher");
        play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(GameActivity.IsRunning(fixture)&&play.IsEnabled,"launch during startup scan");
        await startup;
        Assert(opening.game==fixture&&opening.draft!=draft&&opening.draft.Get("MIKO_HEAP_MIB")=="768"&&
            opening.page==0&&((Border)opening.w.FindName("ScanBar")).Visibility==Visibility.Collapsed,
            "saved settings automatically open on Home without a confirmation click");
        Assert(play.IsEnabled&&File.ReadAllText(simple)==initial&&File.ReadAllText(silent)==launcher,
            "automatic load preserves saved launcher files");
        Shot(opening,"scan-ready");
        var previous=opening.scan;
        var rescan=opening.RescanGame();
        opening.Show(1);
        opening.draft["MIKO_HEAP_MIB"]="3840";
        await Task.Delay(500);
        Assert(!Directory.Exists(Path.Combine(fixture,".configure_me.lock")),"read scan does not take the writer lock");
        await rescan;
        Assert(opening.scan==previous&&opening.page==1&&opening.draft.Get("MIKO_HEAP_MIB")=="3840","rescan does not overwrite in-progress edits");
        ((Button)opening.w.FindName("DismissScan")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(opening.scan==previous&&opening.draft.Get("MIKO_HEAP_MIB")=="3840","dismiss keeps the current draft");
        await WaitForGameExit(fixture);
        Assert(File.ReadAllText(Path.Combine(core,"launcher.txt"))=="saved-settings"&&!File.Exists(Path.Combine(core,"probe.txt")),
            "default launch during scan opens the vanilla launcher with the saved profile");
        File.Delete(Path.Combine(core,"launcher.txt"));
        var large=initial.Replace("-Xmx768m","-Xmx16384m\r\n-XX:+UseShenandoahGC");
        File.WriteAllText(simple,large);
        try{
            var editor=new Mikohime(Path.Combine(output,"Test Preferences"));
            var reading=editor.Connect(fixture);
            editor.Show(1);
            await reading;
            var form=(StackPanel)editor.w.FindName("Page");
            Assert(editor.page==1&&editor.game==fixture&&Children<TextBox>(form).First().Text=="16384"&&
                editor.draft.Get("MIKO_GC")=="shenandoah"&&File.ReadAllText(simple)==large,
                "automatic loading keeps the selected page, saved 16384 MiB heap and collector");
            Shot(editor,"auto-loaded-heap");
            var edited=new Mikohime(Path.Combine(output,"Test Preferences"));
            reading=edited.Connect(fixture);
            edited.Show(1);
            Children<TextBox>((StackPanel)edited.w.FindName("Page")).First().Text="5120";
            await reading;
            var accept=(Button)edited.w.FindName("AcceptScan");
            Assert(edited.game==null&&edited.draft.Get("MIKO_HEAP_MIB")=="5120"&&(string)accept.Content=="Load saved settings",
                "startup protects edits made during the scan");
            accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(edited.game==fixture&&edited.page==1&&edited.draft.Get("MIKO_HEAP_MIB")=="16384",
                "explicitly replacing preview edits opens the saved profile on the same page");
        }finally{File.WriteAllText(simple,initial);}
        using(var process=System.Diagnostics.Process.Start(vanilla)){
            await Task.Run(()=>process.WaitForExit());
            Assert(process.ExitCode==0&&File.ReadAllText(Path.Combine(core,"launcher.txt"))=="saved-settings",
                "Rouge --launcher passes saved settings to Java without any direct launch flags");
        }
        foreach(string file in new[]{rouge,silent}){
            int probes=Directory.GetFiles(core,"direct-*.txt").Length;
            string marker=Path.Combine(core,"launcher.txt");
            File.Delete(marker);
            var cmd=new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"),"/d /c "+Path.GetFileName(file)){
                WorkingDirectory=fixture,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true};
            using(var process=System.Diagnostics.Process.Start(cmd)){
                process.StandardInput.Close();
                await Task.Run(()=>process.WaitForExit());
                for(int i=0;i<80&&!File.Exists(marker)&&Directory.GetFiles(core,"direct-*.txt").Length==probes;i++)await Task.Delay(100);
                int direct=Directory.GetFiles(core,"direct-*.txt").Length-probes;
                if(file==silent)
                    Assert(process.ExitCode==0&&direct==0&&File.Exists(marker)&&File.ReadAllText(marker)=="saved-settings",
                        "Silent opens the vanilla launcher with saved settings and no direct, video or sound flags");
                else
                    Assert(process.ExitCode==0&&direct==1&&!File.Exists(marker),"Rouge passes direct launch, video and sound arguments");
            }
            await WaitForGameExit(fixture);
        }
        SelectDirectLaunch(gui,true);
        gui.draft["MIKO_JAVA"]="Unsaved choice";
        await DuringModBuild(Path.Combine(fixture,"Test Java 28"),async ()=>{
            gui.Show(Mikohime.ReviewStep);
            Assert(launch.IsEnabled&&((Button)gui.w.FindName("Primary")).IsEnabled&&!GameActivity.IsRunning(fixture),
                "same-JDK mod build allows Apply and launch with a draft");
            GameActivity.RequireClosed(fixture);
            gui.Show(7);
            var footer=(TextBlock)gui.w.FindName("Footer");
            var area=(StackPanel)gui.w.FindName("Page");
            var import=Children<Button>(area).First(b=>b.Content as string=="Import ZIP");
            Assert(launch.IsEnabled&&import.IsEnabled&&footer.Text=="Rescan to detect manual installs."&&
                !Children<TextBlock>(area).Any(t=>t.Text.Contains("Close Starsector")),
                "Downloads shows no close-game warning with only a mod build running");
            Shot(gui,"downloads-idle");
            launch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(launch.IsEnabled&&GameActivity.IsRunning(fixture),"game identified while both Java processes run");
            Assert(!import.IsEnabled&&footer.Text.Contains("Starsector is running")&&((Button)gui.w.FindName("LaunchArrow")).IsEnabled,
                "launching from Downloads warns about installations and keeps both launch options available");
            Shot(gui,"downloads-running");
            await WaitForGameExit(fixture);
            Assert(footer.Text=="Rescan to detect manual installs."&&import.IsEnabled&&gui.page==7,
                "Downloads clears the warning and enables installs on exit without navigation");
            Assert(launch.IsEnabled&&!GameActivity.IsRunning(fixture)&&File.ReadAllText(Path.Combine(core,"probe.txt"))=="saved-settings"&&
                gui.draft.Get("MIKO_JAVA")=="Unsaved choice","game exited, IDE build continues, saved launch and draft both preserved");
        });
        gui.Show(0);Shot(gui,"launch-home");
        Assert(launch.IsEnabled,"launch available on home with saved settings");
        var start=gui.SavedLaunch(fixture);
        Assert(start.WorkingDirectory==core && start.Arguments.StartsWith("-DlaunchDirect=true -DstartRes=")&&start.Arguments.EndsWith(@" @..\Miko_Simple.txt") && start.CreateNoWindow && !start.UseShellExecute && start.FileName.EndsWith(@"\Test Java 28\bin\javaw.exe"),"saved Java, arguments, working directory and silent launch");
        gui.Show(2);Assert(launch.IsEnabled,"sidebar launch from another page");
        launch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(launch.IsEnabled,"launch remains enabled during gameplay");
        int before=Directory.GetFiles(core,"direct-*.txt").Length;
        launch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        launch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for(int i=0;i<50&&Directory.GetFiles(core,"direct-*.txt").Length<before+2;i++)await Task.Delay(50);
        Assert(Directory.GetFiles(core,"direct-*.txt").Length>=before+2,"additional concurrent launches use direct mode");
        Assert(GameActivity.IsRunning(fixture)&&!GameActivity.IsRunning(root),"running state applies only to this installation");
        Func<string> gameArgs=()=>"\""+start.FileName+"\" "+start.Arguments;
        Func<string> unrelated=()=>{throw new Exception("Unrelated command line queried");};
        Assert(GameActivity.Matches(fixture,start.FileName,gameArgs)&&!GameActivity.Matches(root,start.FileName,gameArgs)&&
            !GameActivity.Matches(Path.Combine(fixture,"unconfigured"),start.FileName,unrelated),"external runtime path matching");
        Assert(GameActivity.Matches(fixture,Path.Combine(fixture,"starsector.exe"),unrelated)&&
            GameActivity.Matches(fixture,Path.Combine(core,"fr.exe"),unrelated),"native launchers identified without Java command lines");
        Assert(!GameActivity.Matches(fixture,start.FileName,()=>null)&&
            !GameActivity.GameCommand(fixture,@"java.exe -Dname=com.fs.starfarer.StarfarerLauncher org.gradle.launcher.daemon.bootstrap.GradleDaemon")&&
            !GameActivity.GameCommand(fixture,@"java.exe -classpath ""C:\Games\Starsector\starfarer.api.jar"" org.jetbrains.jps.cmdline.Launcher com.fs.starfarer.StarfarerLauncher")&&
            !GameActivity.GameCommand(fixture,@"java.exe @C:\Other\Miko_Simple.txt")&&
            !GameActivity.GameCommand(fixture,@"java.exe -jar mod-builder.jar @..\Miko_Simple.txt")&&
            !GameActivity.GameCommand(fixture,@"java.exe @idea_arg_file org.example.Compiler"),
            "IDE workers, Gradle, unrelated argument files and inaccessible commands are not games");
        File.WriteAllText(Path.Combine(fixture,"vmparams"),"-cp . org.gradle.Main");
        Assert(!GameActivity.GameCommand(fixture,"java.exe @vmparams"),"unrelated vmparams file does not count as Starsector");
        File.WriteAllText(Path.Combine(core,"fr.vmparams"),"-cp . com.fs.starfarer.StarfarerLauncher");
        Assert(GameActivity.GameCommand(fixture,"java.exe @\""+simple+"\"")&&
            GameActivity.GameCommand(fixture,@"javaw.exe ""@..\Miko_Simple.txt""")&&
            GameActivity.GameCommand(fixture,@"javaw.exe @fr.vmparams")&&
            GameActivity.GameCommand(fixture,@"java.exe -cp ""C:\Game Files\core.jar"" com.fs.starfarer.StarfarerLauncher"),
            "quoted, absolute, FR and direct Java game launches detected");
        gui.Show(Mikohime.ReviewStep);Assert(((Button)gui.w.FindName("Primary")).IsEnabled,"Apply enabled while game runs");
        gui.Show(4);
        Assert(Children<Button>((StackPanel)gui.w.FindName("Page")).Single(b=>(string)b.Content=="Save AFAP settings").IsEnabled,"AFAP settings enabled while running");
        foreach(string action in new[]{"Import_Prepatcher"}){
            try{await Engine.Run(fixture,action,new Fields());throw new Exception("Running game accepted "+action);}
            catch(IOException ex){Assert(ex.Message.Contains("Close Starsector"),"backend blocked "+action+" while running");}
        }
        try{Package.Install(fixture,new List<string>());throw new Exception("Package install accepted");}
        catch(IOException ex){Assert(ex.Message.Contains("Close Starsector"),"package writes blocked while game runs");}
        gui.Show(7);Assert(launch.IsEnabled,"launch stays available across navigation");
        var downloadsHint=(TextBlock)gui.w.FindName("Footer");
        Assert(downloadsHint.Text.Contains("Starsector is running"),"Downloads detects active concurrent instances on page entry");
        await WaitForGameExit(fixture);
        Assert(downloadsHint.Text=="Rescan to detect manual installs.","Downloads returns to idle after concurrent instances exit");
        Assert(launch.IsEnabled&&File.ReadAllText(Path.Combine(core,"probe.txt"))=="saved-settings","Java started with saved arguments and exited");
        Assert(File.ReadAllText(simple)==initial&&gui.draft.Get("MIKO_JAVA")=="Unsaved choice","saved files and draft retained");
        gui.Show(Mikohime.ReviewStep);Assert(((Button)gui.w.FindName("Primary")).IsEnabled,"Apply enabled after process exits");
        launch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(launch.IsEnabled&&GameActivity.IsRunning(fixture),"relaunch starts after exit");
        await WaitForGameExit(fixture);
        Assert(launch.IsEnabled&&!GameActivity.IsRunning(fixture),"relaunch releases write guard");
        using(var external=System.Diagnostics.Process.Start(start)){
            await Task.Delay(200);
            gui.Show(Mikohime.ReviewStep);
            Assert(!external.HasExited&&GameActivity.IsRunning(fixture)&&((Button)gui.w.FindName("Primary")).IsEnabled&&
                !GameActivity.IsRunning(root),"independently started game Java is detected by installation");
            await Task.Run(()=>external.WaitForExit());
        }
        Assert(!GameActivity.IsRunning(fixture),"external process exit clears write guard");
        gui.Show(Mikohime.DoneStep);
        var primary=(Button)gui.w.FindName("Primary");
        Assert(primary.IsEnabled&&primary.Content.ToString()=="Launch Starsector"&&((Grid)gui.w.FindName("PrimarySplit")).Visibility==Visibility.Visible,"split launch available after apply");
        SelectDirectLaunch(gui,false);
        Shot(gui,"launch-after-apply");
        Assert(((CheckBox)gui.w.FindName("DirectLaunch")).Visibility==Visibility.Visible,"Direct launch stays available after applying");
        var markerAfterApply=Path.Combine(core,"launcher.txt");
        File.Delete(markerAfterApply);
        primary.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for(int i=0;i<100&&!File.Exists(markerAfterApply);i++)await Task.Delay(50);
        await WaitForGameExit(fixture);
        Assert(File.ReadAllText(markerAfterApply)=="saved-settings","post-apply button also launches through Silent by default");
        File.WriteAllText(silent,launcher.Replace("Test Java 28","Missing Java"));
        try{gui.SavedLaunch(fixture);throw new Exception("Missing runtime accepted");}
        catch(IOException ex){Assert(ex.Message.Contains("missing"),"missing runtime detected");}
        File.WriteAllText(silent,launcher.Replace("Test Java 28",@"..\Other"));
        try{gui.SavedLaunch(fixture);throw new Exception("Unexpected path accepted");}
        catch(IOException ex){Assert(ex.Message.Contains("unrecognized"),"unexpected launcher rejected");}
    }
    static void TestImport(){
        var folder=Directory.CreateDirectory(Path.Combine(output,"Importer "+Guid.NewGuid().ToString("N"))).FullName;
        var file=Path.Combine(folder,"miko_simple.txt");
        Assert(!SavedConfig.Read(folder).Usable,"new game has no saved settings");
        File.WriteAllText(file,"# -Xmx8192m\nnot a configuration");
        Assert(!SavedConfig.Read(folder).Usable&&SavedConfig.Read(folder).Notes.Count>0,"bad file falls back with warning");
        File.WriteAllText(file,@"#-Xmx16384m
-Xmx2g -Xms896m -Xmx6G # user comment
-XX:+UseZGC -XX:+AlwaysPreTouch -XX:UseAVX=0 -XX:+UseLargePages
-XX:CompilerDirectivesFile=../mikohime/configurator/shared/java28/combat.json
-javaagent:fr.jar -javaagent:fr-resource-cache-agent.jar=gameRoot=.
""-javaagent:../mods/AFAP/agent/AFAPAgent.jar""
""-javaagent:../mods/Patch With Spaces/agent/StarsectorPrepatcherAgent.jar""
#-javaagent:../mikohime/configurator/shared/java28/logging.jar");
        var gui=new Mikohime(Path.Combine(output,"Test Preferences"));
        gui.scan.Patch.Add(new[]{"@PATCH","Patch With Spaces","0.24.2"});
        gui.scan["LargePagesPrivilegeStatus"]="Assigned";
        var saved=SavedConfig.Read(folder);gui.Restore(saved);
        var d=gui.Prepare();
        Assert(d.Get("MIKO_HEAP_MIB")=="6144"&&d.Get("MIKO_INITIAL_MIB")=="896"&&d.Get("MIKO_PRETOUCH")=="1","file-only import, quoted options, units, comments and last value");
        Assert(d.Get("MIKO_GC")=="zgc"&&!d.ContainsKey("MIKO_COMPILER")&&d.Get("MIKO_ASYNC")=="0"&&d.Get("MIKO_DIAGNOSTICS")=="0","ZGC and logging restored without the retired compiler option");
        Assert(d.Get("MIKO_OLD_CPU")=="1"&&d.Get("MIKO_LOW_CORE")=="1"&&d.Get("MIKO_LARGE_PAGES")=="1","CPU and large pages restored");
        Assert(d.Get("MIKO_AFAP_FOLDER")=="AFAP"&&d.Get("MIKO_RESOURCE_CACHE")=="1"&&d.Get("GUI_PATCH")=="Patch With Spaces","saved agents matched to live scan");
        gui.scan.Patch.RemoveAt(0);
        gui.scan.Patch[0][1]="Prepatcher RC";
        gui.scan.Afap[0][1]="AFAP RC";
        gui.Reset();gui.Restore(SavedConfig.Read(folder));d=gui.Prepare();
        Assert(d.Get("MIKO_AFAP_FOLDER")=="AFAP RC"&&d.Get("GUI_PATCH")=="Prepatcher RC","moved agent paths rebind to unique installs");
        gui.scan.Afap[0][3]="false";
        gui.Reset();gui.Restore(SavedConfig.Read(folder));
        Assert(gui.Prepare().Get("MIKO_AFAP")=="0","do not enable an AFAP installation disabled in properties");
        gui.scan.Afap[0][3]="true";
        gui.scan.Patch.Add(new[]{"@PATCH","Another patch","0.25.0"});
        gui.scan.Afap.Add(new[]{"@AFAP","Another cache","0.5.0","true"});
        gui.Reset();gui.Restore(SavedConfig.Read(folder));d=gui.Prepare();
        Assert(d.Get("MIKO_AFAP")=="0"&&d.Get("MIKO_PREPATCHER")=="0","ambiguous agent replacements are never guessed");
        gui.scan.Patch.Clear();gui.scan.Afap.Clear();gui.scan["LargePagesPrivilegeStatus"]="Not assigned";
        gui.Reset();gui.Restore(saved);d=gui.Prepare();
        Assert(d.Get("MIKO_AFAP")=="0"&&d.Get("MIKO_PREPATCHER")=="0"&&d.Get("MIKO_LARGE_PAGES")=="0"&&saved.Notes.Count>=3,"unavailable options disabled with warnings");
        File.WriteAllText(file,"-Xmx8192m -Xms1024m --enable-final-field-mutation=ALL-UNNAMED");
        gui.scan=Snapshot.Preview();gui.Reset();gui.Restore(SavedConfig.Read(folder));d=gui.Prepare();
        Assert(d.Get("MIKO_GC")=="shenandoah","Java 28 profile without a saved collector uses the new default");
        Assert(d.Get("MIKO_MEMORY_MODE")=="efficient"&&d.Get("MIKO_FAST_RENDERING")=="0"&&d.Get("MIKO_PREPATCHER")=="0"&&d.Get("MIKO_AFAP")=="0","inferred memory profile and installed but disabled agents");
        File.WriteAllText(file,"-Xmx3g -XX:+UseG1GC --enable-final-field-mutation=ALL-UNNAMED");
        gui.Reset();gui.Restore(SavedConfig.Read(folder));
        Assert(gui.Prepare().Get("MIKO_GC")=="g1","existing Java 28 G1 selection overrides the new default");
        File.WriteAllText(file,"-Xmx3g -XX:+UseG1GC -XX:+ExplicitGCInvokesConcurrent -XX:MaxGCPauseMillis=20 --enable-final-field-mutation=ALL-UNNAMED");
        gui.Reset();var legacyG1=SavedConfig.Read(folder);gui.Restore(legacyG1);
        Assert(gui.Prepare().Get("MIKO_GC")=="g1"&&legacyG1.Notes.Any(x=>x.Contains("standard G1"))&&File.ReadAllText(file).Contains("MaxGCPauseMillis=20"),"legacy tuning maps to G1 without rewriting the saved launcher");
        File.WriteAllText(file,"-Xmx3g -XX:+UseShenandoahGC --enable-final-field-mutation=ALL-UNNAMED");
        saved=SavedConfig.Read(folder);gui.Reset();gui.Restore(saved);
        Assert(saved.Major=="28"&&gui.Prepare().Get("MIKO_GC")=="shenandoah","Java 28 Shenandoah imports without companion files");
        File.WriteAllText(file,"-Xmx3g -XX:+UseShenandoahGC");
        Assert(SavedConfig.Read(folder).Major=="27","recognize Java 27 profile");
        File.WriteAllText(file,"-Xmx3g -XX:+UseShenandoahGC -XX:+DisableExplicitGC -XX:+ZeroTLAB -XX:ShenandoahGuaranteedGCInterval=0");
        gui.Reset();gui.draft["MIKO_JAVA_VERSION"]="27";gui.Restore(SavedConfig.Read(folder));
        Assert(!gui.Prepare().ContainsKey("GUI_JVM_FLAGS"),"Java 27 preset entries do not become manual overrides");
        File.WriteAllText(file,"-Xmx3g -XX:TieredStopAtLevel=4");
        Assert(SavedConfig.Read(folder).Major=="17","recognize Java 17 profile");
        File.WriteAllText(file,"-Xmx3g -XX:FreqInlineSize=300 -XX:FreqInlineSize=500 -XX:+UseSuperWord -XX:-UseSuperWord # -XX:MaxInlineLevel=7\n"+
            "-XX:MaxInlineSize=11x -XX:UnknownFlag=100 com.fs.starfarer.StarfarerLauncher -XX:MaxInlineLevel=8");
        saved=SavedConfig.Read(folder);gui.Reset();gui.Restore(saved);
        Assert(gui.Prepare().Get("GUI_JVM_FLAGS")=="-XX:FreqInlineSize=500 -XX:-UseSuperWord"&&saved.Notes.Any(x=>x.Contains("MaxInlineSize")),
            "restore only valid JVM overrides before the game class, using the last value");
    }
    static void ClickFlag(Panel area,string name){
        var check=Children<CheckBox>(area).Single(c=>AutomationProperties.GetName(c)=="Override "+name);
        check.IsChecked=check.IsChecked!=true;
        check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    const string recordingFlag=@"-XX:StartFlightRecording=filename=profiles\starsector-fast_rendering_starsector.jfr,settings=profile,dumponexit=true";
    static void TestFlagScrolling(Mikohime gui,Panel area,string shot){
        var editor=Children<TextBox>(area).Single(c=>AutomationProperties.GetName(c)=="Custom JVM flags");
        editor.Text=recordingFlag+"\r\n"+String.Join("\r\n",Enumerable.Range(1,16).Select(i=>"# "+i));
        ((ScrollViewer)gui.w.FindName("Scroll")).ScrollToBottom();
        Shot(gui,shot,754,493);
        var bars=Children<ScrollBar>(editor).ToList();
        var horizontal=bars.Single(b=>b.Orientation==Orientation.Horizontal);
        var vertical=bars.Single(b=>b.Orientation==Orientation.Vertical);
        var track=Children<Track>(horizontal).Single();
        Assert(horizontal.ActualWidth>200&&horizontal.ActualHeight>=10&&horizontal.ActualHeight<24&&
            track.Orientation==Orientation.Horizontal&&!track.IsDirectionReversed&&
            track.DecreaseRepeatButton.Command==ScrollBar.PageLeftCommand&&track.IncreaseRepeatButton.Command==ScrollBar.PageRightCommand,
            shot+" has a horizontal track and left/right paging for long flags");
        Assert(vertical.ActualHeight>60&&vertical.ActualWidth<24&&Children<Track>(vertical).Single().IsDirectionReversed,
            shot+" keeps vertical scrolling for multiline input");
        editor.ScrollToHorizontalOffset(editor.ExtentWidth);
        editor.UpdateLayout();
        Assert(editor.HorizontalOffset>0&&horizontal.Value>0&&editor.VerticalOffset==0,shot+" can scroll right without moving down");
    }
    static void TestJvmFlags(Mikohime gui,Panel area){
        Assert(Children<TextBlock>(area).Any(t=>t.Text=="Compiler   /   Advanced")&&
            Children<TextBlock>(area).Any(t=>t.Text.StartsWith("Leave these settings unchanged")),"compiler section identifies advanced flags");
        var size=Children<TextBox>(area).Single(c=>AutomationProperties.GetName(c)=="FreqInlineSize value");
        var vector=Children<ComboBox>(area).Single(c=>AutomationProperties.GetName(c)=="UseSuperWord value");
        Assert(!size.IsEnabled&&!vector.IsEnabled&&!gui.Prepare().ContainsKey("GUI_JVM_FLAGS"),"JVM flags start unchecked and omitted");
        gui.proof="stale";
        ClickFlag(area,"FreqInlineSize");ClickFlag(area,"UseSuperWord");
        Assert(gui.proof==""&&size.IsEnabled&&vector.IsEnabled,"checking a flag enables its editor and invalidates the preview");
        foreach(var bad in new[]{"","-1","1.5","2147483648","500 -javaagent:other.jar"}){
            size.Text=bad;
            bool caught=false;
            try{gui.Prepare();}catch(IOException ex){caught=ex.Message.Contains("FreqInlineSize");}
            Assert(caught,"invalid JVM number blocked ["+bad+"]");
        }
        ClickFlag(area,"FreqInlineSize");
        Assert(gui.Prepare().Get("GUI_JVM_FLAGS")=="-XX:+UseSuperWord","unchecked fields are ignored even after an invalid edit");
        ClickFlag(area,"FreqInlineSize");size.Text="500";vector.SelectedIndex=1;
        ClickFlag(area,"MaxInlineLevel");
        var values=gui.Prepare();
        Assert(values["GUI_JVM_FLAGS"]=="-XX:FreqInlineSize=500 -XX:MaxInlineLevel=15 -XX:-UseSuperWord"&&
            !values.Keys.Any(k=>k.StartsWith("MIKO_FLAG_")),"only typed JVM arguments reach the backend");
        var scroll=(ScrollViewer)gui.w.FindName("Scroll");
        Children<Button>(area).Single(b=>Equals(b.Content,"Edit custom flags")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Shot(gui,"jvm-flags",1040,790);
        Assert(scroll.ScrollableHeight>0&&scroll.VerticalOffset==scroll.ScrollableHeight,"custom flags shortcut reaches the editor");
        TestFlagScrolling(gui,area,"custom-scroll-classic");
        var theme=(Button)gui.w.FindName("Theme");
        theme.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        scroll.ScrollToBottom();Shot(gui,"jvm-flags-small",754,493);
        TestFlagScrolling(gui,area,"custom-scroll-orbital");
        theme.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        gui.Show(1);gui.Show(2);
        Assert(gui.Prepare()["GUI_JVM_FLAGS"]==values["GUI_JVM_FLAGS"],"JVM overrides survive theme and page changes");
        gui.Reset();gui.Show(2);
        Assert(!gui.Prepare().ContainsKey("GUI_JVM_FLAGS"),"reset draft removes overrides");
        gui.draft["MIKO_LOW_CORE"]="0";gui.Show(2);
        foreach(var name in new[]{"ConcGCThreads","ParallelGCThreads","ShenandoahInitFreeThreshold"})ClickFlag(area,name);
        Func<string,TextBox> field=name=>Children<TextBox>(area).Single(c=>AutomationProperties.GetName(c)==name+" value");
        foreach(string name in new[]{"ConcGCThreads","ShenandoahInitFreeThreshold"}){
            field(name).Text=name=="ConcGCThreads"?"4":"101";
            bool failed=false;
            try{gui.Prepare();}catch(IOException){failed=true;}
            Assert(failed,"reject invalid "+name);
            field(name).Text=name=="ConcGCThreads"?"1":"70";
        }
        Children<ComboBox>(area).First().SelectedIndex=0;
        Assert(!gui.Prepare()["GUI_JVM_FLAGS"].Contains("Shenandoah")&&!Children<TextBox>(area).Any(t=>AutomationProperties.GetName(t).Contains("Shenandoah")),"switching collector hides and omits Shenandoah flags");
        gui.draft["MIKO_LOW_CORE"]="1";gui.Show(2);
        Assert(gui.Prepare()["GUI_JVM_FLAGS"]=="-XX:ParallelGCThreads=3","low-core owns concurrent workers");
        Children<Button>(area).First(b=>b.Content as string=="Reset JVM flags to defaults").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(!gui.Prepare().ContainsKey("GUI_JVM_FLAGS")&&gui.Prepare()["MIKO_LOW_CORE"]=="1"&&gui.Prepare()["MIKO_GC"]=="g1","flag reset preserves CPU mode and collector");
        gui.Reset();gui.Show(2);
    }
    static async Task TestCustomFlags(Mikohime gui,string path){
        const string main="com.fs.starfarer.StarfarerLauncher";
        const string start="# ----- Custom JVM flags -----",end="# ----- End custom JVM flags -----";
        const string custom="-XX:MaxGCPauseMillis=10",prop="-Dexample.note=\"test #1 & more\"";
        var area=(StackPanel)gui.w.FindName("Page");
        Func<CheckBox> toggle=()=>Children<CheckBox>(area).Single(c=>
            c.Content is TextBlock&&((TextBlock)c.Content).Text.StartsWith("Keep custom flags"));
        Func<TextBox> editor=()=>Children<TextBox>(area).Single(c=>AutomationProperties.GetName(c)=="Custom JVM flags");
        Action flip=()=>{var box=toggle();box.IsChecked=box.IsChecked!=true;box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));};
        string original=File.ReadAllText(path);
        const string gcLog="-Xlog:gc=info:file=miko-heap.log:uptime:filecount=";
        var edited=original.Replace(gcLog+"2,",gcLog+"1,").Replace(main,custom+" "+prop+" # -XX:+Ignored\r\n-XX:FreqInlineSize=500\r\n-javaagent:extra.jar\r\n"+main+"\r\n-Dafter=game");
        File.WriteAllText(path,edited);
        await gui.LoadGame(root,"");
        gui.Show(2);
        Assert(toggle().IsChecked==false,"custom JVM flag retention is opt-in");
        await gui.BuildReview();
        Assert(!SavedConfig.Arguments(gui.args).Contains(custom)&&!gui.args.Contains(start),"default preview omits unmanaged JVM arguments");
        flip();
        Assert(gui.proof==""&&gui.Prepare()["MIKO_KEEP_CUSTOM_FLAGS"]=="1","retention toggle invalidates the previous review");
        ClickFlag(area,"FreqInlineSize");
        gui.draft["MIKO_HEAP_MIB"]="5120";
        gui.draft["MIKO_GC"]="shenandoah";
        Shot(gui,"custom-flags");
        await gui.BuildReview();
        gui.Show(Mikohime.ReviewStep);
        Shot(gui,"custom-flags-review");
        Assert(edited.Contains(gcLog+"1,")&&gui.args.Contains(gcLog+"2,")&&!gui.args.Contains(gcLog+"1,"),
            "older GC log rotation is upgraded once when custom flags are kept");
        Assert(File.ReadAllText(path)==edited&&gui.args.EndsWith(start+"\n"+custom+"\n"+prop+"\n"+end+"\n"+main),
            "review migrates quoted and numeric JVM flags before the game class without changing the saved file");
        Assert(gui.args.Contains("-Xmx5120m")&&!gui.args.Contains("-Xmx4096m")&&!gui.args.Contains("UseG1GC")&&
            !gui.args.Contains("FreqInlineSize")&&!gui.args.Contains("extra.jar")&&!gui.args.Contains("Ignored")&&!gui.args.Contains("after=game"),
            "preservation excludes managed flags, unchecked overrides, comments, agents and game arguments");
        Assert(Children<TextBlock>(area).Any(t=>t.Text=="Custom flags being kept"),"review identifies retained custom flags");
        await gui.Save();
        var saved=File.ReadAllText(path);
        Assert(saved.Replace("\r","").Trim()==gui.args,"the applied file matches the custom flag preview");
        string note="  # My settings\r\n\r\n    -XX:+UseNUMA  # tuning\r\n";
        File.WriteAllText(path,saved.Replace(end,note+end));
        await gui.LoadGame(root,"");
        gui.Show(2);
        Assert(toggle().IsChecked==true,"keep custom flags is remembered for this game");
        gui.draft["MIKO_HEAP_MIB"]="4096";
        gui.draft["MIKO_GC"]="g1";
        await gui.BuildReview();
        var disk=File.ReadAllText(path);
        File.WriteAllText(path,disk.Replace("UseNUMA","UseOther"));
        try{await gui.Save();throw new Exception("stale custom flags were accepted");}
        catch(SettingsChangedException){Assert(File.ReadAllText(path).Contains("UseOther"),"an outside edit blocks Apply with preservation enabled");}
        File.WriteAllText(path,disk);
        await gui.BuildReview();await gui.Save();
        var second=File.ReadAllText(path);
        Assert(second.Contains(note+end)&&second.Contains("-Xmx4096m")&&SavedConfig.Arguments(second).Count(s=>s==custom)==1,
            "applying a heap change keeps custom comments, indentation and flags exactly once");
        await gui.LoadGame(root,"");await gui.BuildReview();
        Assert(second.Replace("\r","").Trim()==gui.args,"repeated reviews keep the custom section stable");
        foreach(var bad in new[]{second.Replace(end,"-Xmx8g\r\n"+end),second.Replace(end,"")}){
            File.WriteAllText(path,bad);await gui.LoadGame(root,"");
            try{await gui.BuildReview();throw new Exception("invalid custom section accepted");}
            catch(IOException ex){Assert(ex.Message.Contains("custom JVM flag")&&File.ReadAllText(path)==bad,"conflicts and damaged markers stop review without overwriting edits");}
        }
        File.WriteAllText(path,second);await gui.LoadGame(root,"");gui.Show(2);flip();
        await gui.BuildReview();
        Assert(!SavedConfig.Arguments(gui.args).Contains(custom)&&!gui.args.Contains(start)&&File.ReadAllText(path)==second,"opting out previews removal without writing");
        await gui.Save();
        var disabled=SavedConfig.Read(root);
        Assert(!disabled.Info.Yes("Keep custom JVM flags")&&!disabled.Has(custom)&&
            Directory.GetDirectories(BackupHistory.Folder(root,"Settings")).Any(dir=>File.ReadAllText(Path.Combine(dir,"Miko_Simple.txt"))==second),
            "opting out saves a recoverable backup and clears the preference");
        gui.Show(2);
        Assert(editor().AcceptsReturn&&editor().Text==""&&!toggle().IsChecked.Value,"empty custom editor after opting out");
        string typed="# Test & 100% !\r\n"+prop+"\r\n"+custom;
        editor().Text=typed;
        Assert(toggle().IsChecked==true&&!gui.Prepare().ContainsKey("MIKO_CUSTOM_TEXT")&&gui.Prepare().Get("GUI_JVM_FLAGS")=="",
            "typing opts in and keeps custom text out of CMD variables and JVM probes");
        gui.Show(1);gui.Show(2);
        Assert(editor().Text==typed,"custom text survives navigation");
        ((ScrollViewer)gui.w.FindName("Scroll")).ScrollToBottom();Shot(gui,"custom-editor");
        await gui.BuildReview();
        Assert(gui.args.Contains(typed.Replace("\r",""))&&!SavedConfig.Read(root).Has(custom),"typed flags are previewed before saving");
        editor().Text="-Xmx8192m";
        Assert(gui.proof=="","text edits invalidate review");
        try{await gui.BuildReview();throw new Exception("heap through editor accepted");}
        catch(IOException ex){Assert(ex.Message.Contains("-Xmx8192m")&&!Directory.GetFiles(root,"Miko_Custom.*.pending").Any(),
            "managed flag rejected and temporary editor file cleaned up");}
        editor().Text=typed;
        await gui.BuildReview();await gui.Save();await gui.LoadGame(root,"");gui.Show(2);
        Assert(editor().Text==typed&&toggle().IsChecked==true&&File.ReadAllText(path).Contains(start+"\r\n"+typed+"\r\n"+end),
            "editor round trips quoted flags and comments inside markers");
        editor().Clear();
        await gui.BuildReview();await gui.Save();await gui.LoadGame(root,"");gui.Show(2);
        Assert(toggle().IsChecked==true&&editor().Text==""&&File.ReadAllText(path).Contains(start+"\r\n"+end)&&
            !SavedConfig.Read(root).Has(custom)&&!Directory.GetFiles(root,"*.pending").Any(),"clearing removes previous flags and leaves reusable markers");

        string profiles=Path.Combine(root,@"starsector-core\profiles");
        bool existed=Directory.Exists(profiles);
        string beforeRecording=File.ReadAllText(path);
        Func<string[]> recordings=()=>SavedConfig.Arguments(gui.args).Where(x=>x.StartsWith("-XX:StartFlightRecording")).ToArray();
        gui.draft["MIKO_DIAGNOSTICS"]="0";
        await gui.BuildReview();
        Assert(recordings().Length==0,"disabling diagnostics does not migrate the built-in recording to custom flags");
        editor().Text=recordingFlag;
        await gui.BuildReview();
        gui.Show(Mikohime.ReviewStep);
        Assert(recordings().SequenceEqual(new[]{recordingFlag})&&!gui.args.Contains("diagnostics.jar")&&
            Directory.Exists(profiles)==existed&&File.ReadAllText(path)==beforeRecording&&
            Children<TextBlock>(area).Any(t=>t.Text.Contains(@"starsector-core\profiles")),
            "custom JFR path is explained in Review without writing files or enabling frame diagnostics");
        await gui.Save();await gui.LoadGame(root,"");gui.Show(2);
        Assert(Directory.Exists(profiles)&&editor().Text==recordingFlag&&gui.Prepare()["MIKO_DIAGNOSTICS"]=="0",
            "Apply creates the profiles folder and a custom JFR flag reopens independently of diagnostics");
        gui.draft["MIKO_DIAGNOSTICS"]="1";
        await gui.BuildReview();
        Assert(gui.args.Contains("diagnostics.jar")&&recordings().SequenceEqual(new[]{recordingFlag}),
            "frame and OpenAL diagnostics use one custom recording");
        await gui.Save();await gui.LoadGame(root,"");gui.Show(2);
        Assert(gui.Prepare()["MIKO_DIAGNOSTICS"]=="1"&&editor().Text==recordingFlag,"reopening retains both diagnostics and custom output");
        editor().Text=recordingFlag+"\r\n"+recordingFlag;
        try{await gui.BuildReview();throw new Exception("duplicate JFR accepted");}
        catch(IOException ex){Assert(ex.Message.Contains("only one custom"),"duplicate custom recording settings have a clear error");}
        editor().Clear();
        await gui.BuildReview();
        Assert(recordings().Length==1&&recordings()[0].Contains("jdk.Compilation#threshold")&&!gui.args.Contains(recordingFlag),
            "clearing custom JFR restores the built-in recording when diagnostics are on");
        await gui.Save();
    }
    static async Task TestShenandoah(Mikohime gui,string path){
        var area=(StackPanel)gui.w.FindName("Page");
        gui.Show(2);
        var collector=Children<ComboBox>(area).First();
        collector.SelectedIndex=2;
        Assert(gui.Prepare().Get("MIKO_GC")=="shenandoah","choose Shenandoah for the existing G1 profile");
        foreach(var name in new[]{"FreqInlineSize","MaxInlineSize","MaxInlineLevel","UseSuperWord","DoEscapeAnalysis","UseLoopPredicate"})ClickFlag(area,name);
        Children<ComboBox>(area).Single(c=>AutomationProperties.GetName(c)=="DoEscapeAnalysis value").SelectedIndex=1;
        var flags=gui.Prepare()["GUI_JVM_FLAGS"];
        var previous=File.ReadAllBytes(path);
        await gui.BuildReview();
        var options=SavedConfig.Arguments(gui.args);
        Assert(flags.Split(' ').All(f=>options.Count(x=>x==f)==1&&Array.IndexOf(options,f)<Array.IndexOf(options,"-classpath"))&&
            gui.summary.Contains(flags),"all six flags appear once before the classpath and in the summary");
        Assert(previous.SequenceEqual(File.ReadAllBytes(path))&&gui.summary.Contains("shenandoah"),"Shenandoah review names the collector without writing the launcher");
        Assert(options.Count(a=>a=="-XX:+UseShenandoahGC")==1&&!options.Contains("-XX:+UseG1GC")&&!options.Contains("-XX:+UseZGC")&&
            !options.Contains("-XX:+ExplicitGCInvokesConcurrent")&&!options.Contains("-XX:MaxGCPauseMillis=20")&&
            !options.Any(a=>a.StartsWith("-XX:Shenandoah")),"Java 28 uses one collector without tuned G1 or Java 27 tuning");
        await gui.Save();
        var saved=SavedConfig.Read(root);
        Assert(saved.Info.Get("Garbage collector")=="shenandoah"&&saved.Has("-XX:+UseShenandoahGC")&&saved.Major=="28","Shenandoah persisted in saved arguments and configuration summary");
        await gui.LoadGame(root,"");
        gui.Show(2);
        Assert(Children<ComboBox>(area).First().SelectedIndex==2&&gui.Prepare().Get("MIKO_GC")=="shenandoah","reopening Java 28 selects Shenandoah");
        Assert(gui.Prepare()["GUI_JVM_FLAGS"]==flags&&flags.Contains("-XX:FreqInlineSize=500")&&flags.Contains("-XX:-DoEscapeAnalysis"),"Java 28 restores numeric and boolean flag overrides");
        await gui.BuildReview();
        Assert(gui.args==File.ReadAllText(path).Replace("\r","").Trim(),"reopening and reviewing Shenandoah reproduces the same JVM arguments");
        ClickFlag(area,"FreqInlineSize");await gui.BuildReview();
        Assert(!gui.args.Contains("FreqInlineSize")&&gui.args.Contains("-XX:-DoEscapeAnalysis")&&File.ReadAllText(path).Contains("-XX:FreqInlineSize=500"),"unchecking removes only that flag on review and leaves saved settings intact");
        await gui.Save();
        Assert(!SavedConfig.Read(root).Options.Any(x=>x.Contains("FreqInlineSize")),"applying removes unchecked flag from disk");
        gui.draft["MIKO_LOW_CORE"]="0";gui.Show(2);await gui.flagReady;
        Assert(Children<TextBlock>(area).Any(t=>t.Text.Contains("JVM default 70")),"runtime defaults queried for selected Shenandoah JVM");
        foreach(string name in new[]{"EliminateAllocationArraySizeLimit","MaxRecursiveInlineLevel","LoopUnrollLimit","TypeProfileWidth","InlineSmallCode",
            "ConcGCThreads","ParallelGCThreads","DisableExplicitGC","ShenandoahGuaranteedGCInterval","ShenandoahInitFreeThreshold","ShenandoahMinFreeThreshold",
            "ZeroTLAB","DontCompileHugeMethods","ForceTimeHighResolution"})ClickFlag(area,name);
        flags=gui.Prepare()["GUI_JVM_FLAGS"];
        await gui.BuildReview();
        options=SavedConfig.Arguments(gui.args);
        Assert(flags.Split(' ').All(f=>options.Count(x=>x==f)==1)&&flags.Contains("-XX:-DontCompileHugeMethods"),"all trial flags validated and emitted once");
        await gui.Save();await gui.LoadGame(root,"");
        Assert(gui.Prepare()["GUI_JVM_FLAGS"]==flags&&gui.Prepare()["MIKO_LOW_CORE"]=="0","explicit one-worker override survives save and reload");
        gui.Show(2);
        Children<Button>(area).First(b=>b.Content as string=="Reset JVM flags to defaults").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await gui.BuildReview();
        Assert(!gui.args.Contains("-XX:ConcGCThreads=")&&!gui.args.Contains("-XX:ShenandoahMinFreeThreshold=")&&!gui.args.Contains("-XX:+ZeroTLAB"),"trial reset removes experimental switches from preview");
        await gui.Save();
    }
    static void TestArtworkPicker(Mikohime gui){
        gui.Show(6);
        var area=(StackPanel)gui.w.FindName("Page");
        Func<ComboBox> menu=()=>Children<ComboBox>(area).Single();
        Assert(SavedConfig.Art.Length==12&&menu().Items.Count==13,"twelve packaged backgrounds and Keep current, without duplicates");
        foreach(var art in SavedConfig.Art){
            menu().SelectedItem=art.Label;
            Assert(gui.draft.Get("MIKO_BACKGROUND")==art.Id&&Children<Image>(area).Any(x=>x.Source!=null),
                "preview "+art.File);
        }
        Shot(gui,gui.game==null?"preview-background":"installed-background");
    }
    static async Task TestInstalledArtwork(Mikohime gui){
        string current=Path.Combine(root,"mikohime","launcher_bg.jpg");
        var before=File.ReadAllBytes(current);
        await gui.LoadGame(root,"");
        TestArtworkPicker(gui);
        var snowy=SavedConfig.Art.Single(a=>a.File.Contains("(Custom)"));
        Assert(gui.draft.Get("MIKO_BACKGROUND")==snowy.Id,"snowy courtyard can be selected by its original filename");
        await gui.BuildReview();
        Assert(File.ReadAllBytes(current).SequenceEqual(before)&&gui.summary.Contains(snowy.File),"review preserves the existing artwork");
        await gui.Save();
        var selected=Path.Combine(root,"mikohime","bg",snowy.File);
        Assert(File.ReadAllBytes(current).SequenceEqual(File.ReadAllBytes(selected)),"apply copies the exact courtyard JPEG");
        await gui.LoadGame(root,"");
        Assert(gui.draft.Get("MIKO_BACKGROUND")==snowy.Id,"saved courtyard choice restored after reopen");
    }
    static async Task TestBackups(){
        string game=Path.Combine(output,"Backups "+Guid.NewGuid().ToString("N").Substring(0,8));
        Action<string,string> write=(relative,content)=>{
            string path=Path.Combine(game,relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path,content);
        };
        Directory.CreateDirectory(Path.Combine(game,"starsector-core"));
        write("starsector.exe","");
        var gui=BackupHistory.Folder(game,"GUI");
        var settings=BackupHistory.Folder(game,"Settings");
        var components=BackupHistory.Folder(game,"Components");
        const string old="Miko component backups";
        for(int i=1;i<=4;i++){
            string stamp="2026010"+i+"-154500-";
            write("Miko GUI backup "+stamp+@"abcde\Configure_Me.cmd","old "+i);
            write("Miko settings backup "+stamp+@"1234abcd\Miko_Simple.txt","old "+i);
        }
        write(old+@"\FastRendering-20260101-120000-12345678\starsector-core\fr.bat","one");
        write(old+@"\Prepatcher-20260102-120000-12345678\mods\StarsectorPrepatcher\mod_info.json","two");
        write(old+@"\VramOptimizer-20260103-120000-12345678\mods\VramOptimizer\mod_info.json","three");
        const string jar="fr-resource-cache-agent-0.5.0-12345678.jar";
        write(Path.Combine(old,jar),"old agent");
        File.SetCreationTime(Path.Combine(game,old,jar),new DateTime(2026,1,4));
        write(old+@"\notes.txt","mine");
        write(@"Miko settings backup 20250101-000000-12345678\notes.txt","mine");
        write(@"mikohime\backups\Settings\20240101-120000-123-12345678.pending\Miko_Simple.txt","in progress");
        var changes=Package.Changes(game);
        Assert(!Directory.Exists(gui)&&!Directory.Exists(components),"inspection leaves legacy backups alone");
        Assert(Package.Install(game,changes)==""&&!Directory.GetDirectories(game,"Miko GUI backup *").Any(),"first install migrates existing history without creating a new copy");
        const string al32="mikohime/windows/OpenAL32.dll",al64="mikohime/windows/OpenAL64.dll";
        var stock32=File.ReadAllBytes(Path.Combine(game,al32));
        Assert(stock32.Length>0&&new FileInfo(Path.Combine(game,al64)).Length>0,"fresh setup supplies both OpenAL DLLs");
        write(al64,"custom x64");
        File.Delete(Path.Combine(game,al32));
        var missing=Package.Changes(game);
        Assert(missing.SequenceEqual(new[]{al32}),"setup only proposes the missing DLL alongside a manual OpenAL replacement");
        write(al32,"new x86");
        bool stale=false;
        try{Package.Install(game,missing);}catch(IOException){stale=true;}
        Assert(stale&&File.ReadAllText(Path.Combine(game,al32))=="new x86","a newly installed OpenAL DLL survives a stale setup request");
        File.Delete(Path.Combine(game,al32));
        Package.Install(game,Package.Changes(game));
        Assert(File.ReadAllBytes(Path.Combine(game,al32)).SequenceEqual(stock32)&&File.ReadAllText(Path.Combine(game,al64))=="custom x64",
            "repairing a missing OpenAL DLL preserves its customized sibling");
        write(al32,"custom x86");
        write(@"mikohime\windows\alsoft.ini","audio preferences");
        write(@"mikohime\openal\install-state.json","audio state");
        write(@"mikohime\openal\DLLBK\mikohime\windows\OpenAL64.dll","original audio");
        Assert(Package.Changes(game).Count==0,"custom OpenAL DLLs alone never prompt another GUI install");
        Assert(Directory.GetDirectories(gui).Length==3&&!Directory.GetDirectories(gui,"20260101*").Any(),"GUI keeps the newest three by timestamp");
        Assert(Directory.GetDirectories(settings).Length==4&&!Directory.GetDirectories(settings,"20260101*").Any()&&
            File.ReadAllText(Path.Combine(settings,@"20260102-154500-1234abcd\Miko_Simple.txt"))=="old 2","three settings backups plus interrupted work preserved");
        Assert(Directory.GetFileSystemEntries(components).Length==3&&!Directory.GetDirectories(components,"FastRendering-*").Any()&&
            File.ReadAllText(Path.Combine(components,jar))=="old agent","one shared component history includes legacy cache JARs");
        Assert(File.Exists(Path.Combine(game,old,"notes.txt"))&&File.Exists(Path.Combine(game,@"Miko settings backup 20250101-000000-12345678\notes.txt")),"unrelated folders and files stay in place");
        for(int i=1;i<=4;i++){
            write("Configure_Me.cmd","previous "+i);
            string saved=Package.Install(game,Package.Changes(game));
            Assert(!File.Exists(Path.Combine(saved,al32))&&!File.Exists(Path.Combine(saved,al64))&&
                File.ReadAllText(Path.Combine(game,al32))=="custom x86"&&File.ReadAllText(Path.Combine(game,al64))=="custom x64"&&
                File.ReadAllText(Path.Combine(game,@"mikohime\windows\alsoft.ini"))=="audio preferences"&&
                File.ReadAllText(Path.Combine(game,@"mikohime\openal\install-state.json"))=="audio state"&&
                File.ReadAllText(Path.Combine(game,@"mikohime\openal\DLLBK\mikohime\windows\OpenAL64.dll"))=="original audio",
                "GUI upgrade "+i+" leaves OpenAL DLLs, preferences, state and backups intact");
            Assert(Path.GetDirectoryName(saved)==gui&&File.ReadAllText(Path.Combine(saved,"Configure_Me.cmd"))=="previous "+i&&
                Directory.GetDirectories(gui).Length==3,"installation backup "+i+" is accessible and rotated");
        }
        Assert(Package.Changes(game).Count==0&&Directory.GetDirectories(gui).Select(p=>File.ReadAllText(Path.Combine(p,"Configure_Me.cmd"))).OrderBy(v=>v)
            .SequenceEqual(new[]{"previous 2","previous 3","previous 4"}),"rotation preserves the last three real package replacements");
        string releases=Environment.GetEnvironmentVariable("MIKO_TEST_RELEASES");
        if(String.IsNullOrEmpty(releases))return;
        var zip=RendererArchive(releases);
        var legacy=Path.Combine(releases,"fast_rendering_v1.0.10.zip");
        bool upgrade=File.Exists(legacy)&&Path.GetFileName(zip).StartsWith("FastRendering-v");
        var fields=new Fields{{"GUI_ARCHIVE",upgrade?legacy:zip}};
        await Engine.Run(game,"Import_FastRendering",fields);
        Assert(Directory.GetFileSystemEntries(components).Length==3&&!Directory.GetDirectories(components,"FastRendering-*").Any(),"new component installation makes no backup");
        write(@"starsector-core\fr.bat","previous launcher");
        if(upgrade){
            // Home sends the native scan's version to a second, independent PowerShell scan.
            const string marker=@"starsector-core\fr.version.txt";
            write(marker,"v1.0.10-cyrrp-rc1");
            var before=new Snapshot(await Engine.Run(game,"scan",new Fields()));
            fields["GUI_ARCHIVE"]=zip;
            fields["GUI_UPDATE_FROM"]=before.Get("FastRenderingVersion").TrimStart('v');
            fields["GUI_UPDATE_TO"]=Path.GetFileNameWithoutExtension(zip).Substring("FastRendering-v".Length);
            Assert(fields["GUI_UPDATE_FROM"]=="1.0.10-cyrrp-rc1","Home passes the full renderer version");
            write(marker,"v1.0.10-cyrrp-rc2");
            try{await Engine.Run(game,"Import_FastRendering",fields);throw new Exception("stale renderer update accepted");}
            catch(IOException ex){Assert(ex.Message.Contains("Fast Rendering changed")&&File.ReadAllText(Path.Combine(game,marker))=="v1.0.10-cyrrp-rc2","changed renderer qualifier blocks update");}
            write(marker,"v1.0.10-cyrrp-rc1");
        }
        string result=await Engine.Run(game,"Import_FastRendering",fields);
        if(upgrade){
            var after=new Snapshot(await Engine.Run(game,"scan",new Fields()));
            Assert(ReleaseChecks.Compare(after.Get("FastRenderingVersion"),fields["GUI_UPDATE_TO"])=="Latest","qualified renderer updates once and rescans as Latest");
        }
        string renderer=Directory.GetDirectories(components,"FastRendering-*").Single();
        Assert(!renderer.EndsWith(".pending")&&result.Contains(renderer)&&File.ReadAllText(Path.Combine(renderer,@"starsector-core\fr.bat"))=="previous launcher"&&
            Directory.GetFileSystemEntries(components).Length==3&&!Directory.GetDirectories(components,"Prepatcher-*").Any(),"successful component import rotates the shared history and reports the final path");
    }
    static async Task TestReopen(string path){
        var content=File.ReadAllBytes(path);
        var reopened=new Mikohime(Path.Combine(output,"Test Preferences"));await reopened.Connect(root);Shot(reopened,"restored");
        Assert(reopened.game==root&&((Border)reopened.w.FindName("ScanBar")).Visibility==Visibility.Collapsed,
            "reopening a generated profile goes directly to the saved settings");
        var d=reopened.Prepare();
        Assert(d.Get("MIKO_JAVA")=="jdk-28+29"&&d.Get("MIKO_HEAP_MIB")=="4096"&&d.Get("MIKO_INITIAL_MIB")=="1024"&&d.Get("MIKO_PRETOUCH")=="0","saved Java and explicit memory overrides");
        Assert(d.Get("MIKO_GC")=="g1"&&!d.ContainsKey("MIKO_COMPILER")&&d.Get("MIKO_ASYNC")=="1"&&d.Get("MIKO_DIAGNOSTICS")=="1","restored collector and diagnostics with JVM compiler defaults");
        Assert(d.Get("MIKO_LOGGING")=="Reduced"&&d.Get("MIKO_BACKGROUND")=="gamma","saved logging and artwork");
        string history=BackupHistory.Folder(root,"Settings");
        Func<string[]> copies=()=>Directory.Exists(history)?Directory.GetDirectories(history).OrderBy(s=>s).ToArray():new string[0];
        var before=copies();
        await reopened.Refresh();
        await reopened.BuildReview();
        Assert(content.SequenceEqual(File.ReadAllBytes(path))&&File.ReadAllText(path).Replace("\r","").Trim()==reopened.args,"reopen, rescan and review reproduce all arguments");
        await reopened.Save();
        Assert(content.SequenceEqual(File.ReadAllBytes(path)),"unchanged Apply preserves Miko_Simple.txt byte for byte");
        Assert(before.SequenceEqual(copies()),"rescan, review and unchanged Apply leave backup history alone");
        await reopened.BuildReview();
        string background=Path.Combine(root,@"mikohime\launcher_bg.jpg");
        byte[] art=File.ReadAllBytes(background);
        try{
            File.AppendAllText(background,"outside edit");
            try{await reopened.Save();throw new Exception("artwork was overwritten");}
            catch(SettingsChangedException ex){Assert(ex.Message.Contains("launcher_bg.jpg")&&File.ReadAllBytes(background).Length>art.Length,"external artwork edit after review preserved");}
        }finally{File.WriteAllBytes(background,art);}
        try{
            File.AppendAllText(path,"\r\n# external edit\r\n");
            try{await reopened.Save();throw new Exception("stale apply accepted");}
            catch(IOException ex){Assert(ex.Message.Contains("changed since review"),"external edit after review is protected");}
            try{await reopened.BuildReview();throw new Exception("stale draft accepted");}
            catch(IOException ex){Assert(ex.Message.Contains("changed since loading"),"external edit before review is protected");}
        }finally{File.WriteAllBytes(path,content);}
        foreach(string target in new[]{@"mikohime\mikohime.properties","Miko_Rouge.bat","Miko_Silent.bat","Miko_Info.txt"}){
            string other=Path.Combine(root,target);
            var bytes=File.ReadAllBytes(other);
            try{
                if(target=="Miko_Rouge.bat")File.Delete(other);
                else File.AppendAllText(other,"\r\n# external change\r\n");
                try{await reopened.BuildReview();throw new Exception("stale review accepted "+target);}
                catch(SettingsChangedException ex){Assert(ex.Message.Contains(target)&&reopened.proof=="","outside change protected for "+target);}
                if(target=="Miko_Rouge.bat"){
                    var missing=SavedConfig.Read(root);File.WriteAllBytes(other,bytes);
                    Assert(missing.Digest!=SavedConfig.Read(root).Digest,"missing and recreated files have different fingerprints");
                }
            }finally{File.WriteAllBytes(other,bytes);}
        }
        reopened.draft["MIKO_LOGGING"]="Minimal";
        await reopened.BuildReview();reopened.Show(Mikohime.ReviewStep);Shot(reopened,"restored-review");
        var old=copies();
        await reopened.Save();Shot(reopened,"restored-done");
        var backup=copies().Except(old).Single();
        Assert(!backup.EndsWith(".pending")&&copies().Length<=3&&Children<Button>((StackPanel)reopened.w.FindName("Page")).Any(b=>b.Content as string=="Open settings backup"),"saved settings button opens the completed nested backup");
        Assert(File.ReadAllBytes(Path.Combine(backup,"Miko_Simple.txt")).SequenceEqual(content)&&File.Exists(Path.Combine(backup,"mikohime","mikohime.properties")),"original settings backed up intact");
        var reloaded=SavedConfig.Read(root);
        Assert(reloaded.Logging=="Minimal"&&reloaded.Heap("-Xmx")==4096&&reloaded.Background=="gamma","one-setting edit persisted without resetting others");
    }
    static bool ValidTrial(PerfProbe.Sample s){
        bool valid=s.Rate>0&&s.P99>0&&s.P999>=s.P99&&s.PeakHeap>0&&
            (Double.IsNaN(s.Cycles)||s.Cycles>0)&&
            (Double.IsNaN(s.Pause)?Double.IsNaN(s.PauseTotal):s.Pause>=0&&s.PauseTotal>=s.Pause&&s.Cycles>0);
        if(!valid||Double.IsNaN(s.Pause))Log("Trial diagnostic\r\n"+s.Diagnostic);
        return valid;
    }
    static async Task TestPerf(Mikohime gui,string session){
        var folder=Path.Combine(output,"Perf Test");
        var core=Path.Combine(folder,"starsector-core",session);
        Assert(new FileInfo(Path.Combine(folder,"starsector.exe")).Length==0,"isolated perf fixture");
        var area=(StackPanel)gui.w.FindName("Page");
        var action=(Button)gui.w.FindName("Primary");
        Func<string,Button> button=name=>Children<Button>(area).First(b=>b.Content as string==name);
        Action<Button> click=b=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Func<int,ComboBox> choice=n=>Children<ComboBox>(area).ElementAt(n);
        Action<int,bool> check=(n,on)=>{
            var box=Children<CheckBox>(area).ElementAt(n);
            box.IsChecked=on;box.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        gui.Show(Mikohime.PerfPage);
        Assert(action.Content as string=="Choose game","preview cannot measure the sample runtime");
        gui.Show(8);
        Assert(button("Read recording").IsEnabled&&String.IsNullOrEmpty(gui.RecordingPicker(false).InitialDirectory),"standalone recording viewer does not require a game folder");
        gui.game=folder;
        gui.scan=new Snapshot("@DATA|JavaPath|Test Java 28\n@DATA|JavaVersion|28\n@JAVA|Test Java 28|28|28-test");
        gui.Reset();gui.Show(Mikohime.PerfPage);
        gui.draft["MIKO_GC"]="g1";gui.draft["MIKO_LOW_CORE"]="1";
        gui.draft["MIKO_FLAG_ShenandoahMinFreeThreshold"]="1";gui.draft["MIKO_FLAG_ShenandoahMinFreeThreshold_VALUE"]="25";
        gui.draft["MIKO_FLAG_ConcGCThreads"]="1";gui.draft["MIKO_FLAG_ConcGCThreads_VALUE"]="2";
        string validation;
        Assert(gui.ProfileOverrides("g1",true,out validation)==""&&gui.ProfileOverrides("shenandoah",true,out validation)=="-XX:ShenandoahMinFreeThreshold=25"&&
            gui.ProfileOverrides("g1",false,out validation)=="-XX:ConcGCThreads=2","candidate GC and CPU profiles include dormant overrides exactly when enabled");
        gui.Reset();gui.Show(Mikohime.PerfPage);
        var original=gui.draft.ToArray();
        var files=Directory.GetFiles(folder,"*",SearchOption.AllDirectories).ToArray();
        gui.proof="reviewed";
        Shot(gui,"perf-classic");
        Assert(Children<CheckBox>(area).Count()==3&&action.IsEnabled,"three Java 28 collector choices");
        check(1,false);check(2,false);
        Assert(!action.IsEnabled,"at least two collectors required");
        check(1,true);check(2,true);
        var sample=PerfProbe.Parse("GC(1) Pause Full 45ms\nMIKO_BEGIN\nGC(2) Pause Young 3.125ms\nGC(3) Y: Pause Mark Start 0.100ms\nMIKO_END\nGC(4) Pause 50ms\nMIKO_RESULT 1000 2000000000 3000000 5000000\n");
        Assert(sample.Rate==500&&sample.P99==3&&sample.Pause==3.125&&sample.Worst==5,"warm-up and shutdown pauses excluded, units correct");
        var stats=PerfProbe.Parse("MIKO_BEGIN\nGC(2) Pause First 2.500ms\nGC(2) Pause Second 0.500ms\nMIKO_END\nMIKO_RESULT 1000 2000000000 3000000 5000000\nMIKO_METRICS 4000000 4194304 5242880 15\n");
        Assert(stats.Cycles==0.5&&stats.PauseTotal==3&&stats.P999==4&&stats.Allocation==2&&stats.PeakHeap==5&&stats.Compilation==15,"distinct GC cycles, total pauses and extended metric units");
        Assert(Double.IsNaN(sample.Allocation)&&Double.IsNaN(sample.Compilation),"unavailable counters stay unavailable");
        Assert(Double.IsNaN(PerfProbe.Parse("MIKO_BEGIN\nMIKO_END\nMIKO_RESULT 1000 2000000000 3000000 5000000\n").Pause),"missing pause data is not a zero");
        Assert(!PerfProbe.Arguments("28","g1",false,false).Contains("-XX:MaxGCPauseMillis=20")&&
            PerfProbe.Arguments("27","shenandoah",true,true).Contains("-XX:UseAVX=0")&&
            !PerfProbe.Arguments("28","shenandoah",true,false).Contains("CICompilerCount")&&
            !PerfProbe.Arguments("17","g1",true,false).Contains("CompactObjectHeaders"),"profile flags and legacy Java compatibility");
        click(action);
        Assert(gui.busy&&!gui.perfReady.IsCompleted,"test starts asynchronously");
        await Task.Delay(300);
        Shot(gui,"perf-running");
        click((Button)gui.w.FindName("Cancel"));
        await gui.perfReady;
        Assert(!gui.busy&&gui.perfResults.Count==0&&gui.proof=="reviewed","cancel discards unfinished results");
        click(action);await gui.perfReady;
        foreach(var row in gui.perfResults){
            Assert(row.Error==null&&row.Runs.Count==1&&ValidTrial(row.Runs[0]),"measured "+row.Key+" with valid timing and GC counters "+row.Error);
        }
        Assert(gui.perfResults.Count==3&&gui.draft.SequenceEqual(original)&&gui.proof=="reviewed","measurements never alter the draft");
        Shot(gui,"perf-results");
        click((Button)gui.w.FindName("Theme"));Shot(gui,"perf-results-orbital");
        Shot(gui,"perf-results-small",754,493);
        Assert(Children<Button>(area).Any(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Shenandoah In draft"),"Perf Test marks the default Shenandoah row");
        click(Children<Button>(area).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="G1 Use in draft"));
        Assert(gui.draft.Get("MIKO_GC")=="g1"&&gui.proof==""&&original.Count(p=>gui.draft[p.Key]!=p.Value)==1,"explicit selection changes only collector and invalidates review");
        Assert(action.Content as string=="Review and Apply Settings","draft selection offers explicit review");
        gui.Show(2);gui.Show(Mikohime.PerfPage);
        Assert(gui.perfResults.Count==3,"results retained while navigating");
        choice(0).SelectedIndex=1;
        choice(1).SelectedIndex=1;
        Assert(gui.perfResults.Count==0&&action.IsEnabled,"changing comparisons clears stale scores");
        click(action);await gui.perfReady;
        Assert(gui.perfResults.Count==2&&gui.perfResults.All(r=>r.Error==null&&r.Runs.Count==3),"three rotated passes for each CPU mode");
        Shot(gui,"perf-cpu");
        click(button("Use in draft"));
        Assert(gui.draft.Get("MIKO_LOW_CORE")=="1"&&gui.draft.Get("MIKO_GC")=="g1","CPU choice keeps collector");
        gui.Show(2);await gui.flagReady;
        ClickFlag(area,"LoopUnrollLimit");ClickFlag(area,"EliminateAllocationArraySizeLimit");
        var draftFlags=gui.Prepare()["GUI_JVM_FLAGS"];
        click(button("Compare JVM flags"));
        choice(1).SelectedIndex=0;
        click(action);await gui.perfReady;
        foreach(var row in gui.perfResults){
            if(row.Error!=null)Log("Flag trial error "+row.Error);
            foreach(var s in row.Runs)Log(String.Format("Flag metrics p99={0} p999={1} cycles={2} peakPause={3} totalPause={4} heap={5}",s.P99,s.P999,s.Cycles,s.Pause,s.PauseTotal,s.PeakHeap));
        }
        Assert(gui.perfResults.Count==4&&gui.perfResults.All(r=>r.Error==null&&r.Runs.Count==1&&ValidTrial(r.Runs[0])),
            "measured baseline, combined and separate flags with extended metrics");
        Assert(gui.Prepare()["GUI_JVM_FLAGS"]==draftFlags,"flag trials leave draft alone");
        Shot(gui,"perf-flags",1060,980);
        click(Children<Button>(area).Single(b=>AutomationProperties.GetName(b)=="LoopUnrollLimit=120 Use in draft"));
        Assert(gui.Prepare()["GUI_JVM_FLAGS"]=="-XX:LoopUnrollLimit=120"&&gui.perfResults.Count==4,"single flag selection preserves trial results");
        click(Children<Button>(area).Single(b=>AutomationProperties.GetName(b)=="No overrides Use in draft"));
        Assert(!gui.Prepare().ContainsKey("GUI_JVM_FLAGS")&&gui.draft.Get("MIKO_LOW_CORE")=="1","baseline clears overrides only");
        choice(0).SelectedItem="Game recordings";
        string[] paths=new[]{"tuned test.jfr","incomplete.jfr","broken.jfr"}.Select(f=>Path.Combine(core,f)).ToArray();
        var before=paths.Select(File.GetLastWriteTimeUtc).ToArray();
        await gui.CompareRecordings(paths);
        Shot(gui,"perf-recordings");
        var details=String.Join("\n",Children<TextBlock>(area).Select(t=>t.Text));
        Assert(details.Contains("G1 (legacy tuning)")&&details.Contains("ZGC")&&details.Contains("12.00 ms")&&details.Contains("18.00 ms"),"real JFR metadata and phase p99 exclude paused frames");
        Assert((details.Contains("(thread)")||details.Contains("(frames)"))&&details.Contains("To title   —")&&details.Contains("Could not read this recording"),"matched markers, missing title and bad input handled separately");
        Assert(before.SequenceEqual(paths.Select(File.GetLastWriteTimeUtc))&&files.SequenceEqual(Directory.GetFiles(folder,"*",SearchOption.AllDirectories)),
            "no game files or recordings written and no history.csv created");
        string java=Path.Combine(folder,@"Test Java 28\bin\java.exe");
        var stop=System.Threading.CancellationToken.None;
        string report=await Task.Run(()=>PerfProbe.RecordingReport(java,paths[0],stop));
        Assert(report.Contains("combat (100 intervals)")&&report.Contains("campaign (100 intervals)")&&report.Contains("OpenAL data unavailable"),"full report works on a minimal runtime without javac or frame CPU data");
        bool invalid=false;
        try{await Task.Run(()=>PerfProbe.RecordingReport(java,paths[2],stop));}
        catch(IOException ex){invalid=ex.Message.Contains("Could not read this recording");}
        Assert(invalid,"invalid recording returns a readable error instead of a partial report");
        gui.draft["MIKO_COMPAT"]="1";gui.Show(8);
        Assert(button("Read recording").IsEnabled,"Java 28 compatibility profile can read recordings");
        gui.draft["MIKO_COMPAT"]="0";
        gui.draft["MIKO_JAVA_VERSION"]="27";gui.scan.Java[0][2]="27";gui.Show(8);
        Assert(button("Read recording").IsEnabled,"Java 27 enables the report");
        gui.Show(Mikohime.PerfPage);
        Assert(choice(0).SelectedItem as string=="Game recordings"&&action.Content as string=="Choose recordings","Java 27 keeps recording comparison available");
        gui.draft["MIKO_JAVA_VERSION"]="17";
        gui.scan.Java[0][2]="17";
        bool has17=File.Exists(Path.Combine(folder,@"Test Java 17\bin\java.exe"));
        if(has17){
            gui.draft["MIKO_JAVA"]="Test Java 17";
            gui.scan.Java[0][1]="Test Java 17";
            java=Path.Combine(folder,@"Test Java 17\bin\java.exe");
        }
        gui.Show(8);
        Assert(button("Read recording").IsEnabled&&gui.RecordingPicker(false).InitialDirectory==Path.Combine(folder,"starsector-core"),"Java 17 enables the report and defaults to the game folder");
        gui.Show(Mikohime.PerfPage);
        Assert(choice(0).IsEnabled&&choice(0).Items.Count==7&&choice(0).SelectedItem as string=="Game recordings"&&action.IsEnabled,"Java 17 offers CPU tests, flags and recordings");
        var plain=Path.Combine(output,session+" plain.JFR");
        var stamp=File.GetLastWriteTimeUtc(plain);
        var draftBefore=gui.draft.ToArray();
        report=await Task.Run(()=>PerfProbe.RecordingReport(java,plain,stop));
        Assert(report.Contains("events recorded")&&report.Contains("Frame timing unavailable")&&report.Contains("OpenAL data unavailable")&&!report.Contains("OpenAL calls:"),"a standard recording outside Starsector shows available data without invented audio counts");
        if(has17){
            report=await Task.Run(()=>PerfProbe.RecordingReport(java,paths[0],stop));
            Assert(report.Contains("combat (100 intervals)"),"Java 17 reads a Java 28 Mikohime recording");
        }
        await gui.CompareRecordings(new[]{plain});
        details=String.Join("\n",Children<TextBlock>(area).Select(t=>t.Text));
        Assert(details.Contains(Path.GetFileName(plain))&&details.Contains("To title   —")&&!details.Contains("Could not read"),"standard recording compares without a Java 28 preset");
        Assert(gui.draft.SequenceEqual(draftBefore)&&File.GetLastWriteTimeUtc(plain)==stamp,"opening a recording leaves the profile and file unchanged");
        choice(0).SelectedIndex=0;
        Assert(choice(0).SelectedItem as string=="CPU modes"&&action.IsEnabled,"Java 17 keeps CPU benchmarking available");
        if(has17){
            choice(1).SelectedIndex=0;
            click(action);await gui.perfReady;
            Assert(gui.perfResults.Count==2&&gui.perfResults.All(r=>r.Error==null&&r.Runs.Count==1),
                "both CPU modes run with the game Java 17 runtime "+String.Join(", ",gui.perfResults.Select(r=>r.Key+" "+r.Runs.Count+" "+r.Error)));
        }
        await TestProfiles(session);
        gui.draft["MIKO_JAVA"]=@"..\untrusted";gui.Show(Mikohime.PerfPage);
        Assert(action.Content as string=="Java & memory","unverified Java cannot run");
    }
    static async Task TestProfiles(string session){
        var prefs=Path.Combine(output,"Profile "+Guid.NewGuid().ToString("N"));
        string game=Path.Combine(output,"Perf Test");
        string dir=Path.Combine(game,"starsector-core",session);
        string plain=Path.Combine(output,session+" plain.JFR");
        var gui=new Mikohime(prefs);
        gui.releases.Read=url=>Task.FromResult<string>(null);
        gui.game=game;
        gui.scan=new Snapshot("@DATA|JavaPath|Test Java 28\n@DATA|JavaVersion|28\n@JAVA|Test Java 28|28|28-test");
        gui.Reset();
        var area=(StackPanel)gui.w.FindName("Page");
        Func<string> text=()=>String.Join("\n",Children<TextBlock>(area).Select(t=>t.Text));
        Action<string> click=name=>Children<Button>(area).First(b=>b.Content as string==name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        gui.Show(Mikohime.PerfPage);
        click("Loading analysis");
        var original=gui.draft.ToArray();
        var files=Mikohime.ProfileFiles(dir);
        Assert(files.Length==3,"folder analysis discovers local JFRs only");
        var times=files.Select(File.GetLastWriteTimeUtc).ToArray();
        string valid=Path.Combine(dir,"tuned test.jfr");
        var run=PerfProbe.AnalyzeLoading(Path.Combine(game,@"Test Java 28\bin\java.exe"),valid,System.Threading.CancellationToken.None);
        var early=PerfProbe.AnalyzeLoading(Path.Combine(game,@"Test Java 28\bin\java.exe"),Path.Combine(output,session+" before.jfr"),System.Threading.CancellationToken.None);
        Assert(early.Get("reachedTitle")=="true"&&early.Get("gcPauseMs")==""&&early.Get("heapPeak")=="","GC before the loading marker excluded from startup measurements");
        Assert(early.Number("throwables")>=17&&early.Number("throwables")<2000,"startup exceptions measured from in-window samples only");
        Assert(run.Get("reachedTitle")=="true"&&ProfileHistory.Value(run,"total")>0&&ProfileHistory.Value(run,"mods")>0,"startup and plugin elapsed time preserved independently");
        Assert(run.Get("plugin0")=="testmod.ExamplePlugin"&&run.Number("pluginSamples")>0&&run.Get("plugins").Contains("ExamplePlugin"),"plugin outside com.tidal identified from actual JFR CPU samples");
        Assert(run.Get("advanced").Contains("LOCK CONTENTION")&&run.Get("advanced").Contains("GC, JIT")&&run.Get("loading").Contains("SOUND DECODE"),"all report sections available");
        var history=ProfileHistory.Location(prefs);
        await gui.AnalyzeProfiles(new[]{valid,plain}.Concat(files).ToArray());
        Assert(text().Contains("Time to title")&&Children<Button>(area).Any(b=>Convert.ToString(b.Content).StartsWith("2 skipped"))&&!File.Exists(history),"unrelated and broken JFRs isolated without writing history");
        Shot(gui,"profile-loading");
        click("Mod performance");
        Assert(text().Contains("testmod.ExamplePlugin"),"plugin ranking visible");
        Shot(gui,"profile-mods");
        click("Advanced diagnostics");
        Shot(gui,"profile-advanced");
        Assert(text().Contains("Longest GC")&&text().Contains("Slow reads"),"advanced metrics visible");
        click("Save all 2 runs");
        var saved=ProfileHistory.Read(history);
        Assert(saved.Count==2&&saved.Count(r=>r.Get("reachedTitle")=="false")==1,"duplicate files skipped and partial startup kept");
        Assert(ProfileHistory.Exclusion(saved.First(r=>r.Get("reachedTitle")=="false"),25)=="No title","missing title is not classified as finished");
        var first=saved.First(r=>r.Get("reachedTitle")=="true");
        first["file"]="name, with \"quotes\".jfr";first["otherCpuPct"]="2";
        first["build"]="A";first["total"]="10";
        var second=new Fields();foreach(var pair in first)second[pair.Key]=pair.Value;
        second["key"]="second";second["build"]="B";second["total"]="12";
        var third=new Fields();foreach(var pair in second)third[pair.Key]=pair.Value;
        third["key"]="third";third["total"]="16";
        var noisy=new Fields();foreach(var pair in second)noisy[pair.Key]=pair.Value;
        noisy["key"]="noisy";noisy["total"]="95";noisy["otherCpuPct"]="30";
        ProfileHistory.Merge(prefs,new[]{first,second,third,noisy,second});
        var reopened=ProfileHistory.Read(history);
        Assert(reopened.Count==5&&reopened.Any(r=>r.Get("file")==first.Get("file")),"quoted CSV round trip and updates by recording key");
        Assert(ProfileHistory.Median(reopened.Where(r=>r.Get("build")=="B"&&ProfileHistory.Exclusion(r,25)==""),"total")==14&&
            ProfileHistory.Exclusion(noisy,35)==""&&Double.IsNaN(ProfileHistory.Median(reopened,"absent")),"noise threshold, even median and unavailable data");
        gui.Show(Mikohime.PerfPage);
        Shot(gui,"profile-history");
        Assert(text().Contains("Medians")&&text().Contains("High background CPU"),"history groups and excluded runs visible");
        Assert(text().Contains("40")&&text().Contains("%"),"display baseline-relative percentage change");
        Children<TextBox>(area).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Background CPU limit (%)").Text="35";
        click("Apply limit");
        Assert(!text().Contains("High background CPU"),"changing the interference threshold redraws group comparisons");
        var legacy=Path.Combine(prefs,"legacy.csv");
        File.WriteAllLines(legacy,new[]{"key,file,recorded,list,build,reachedTitle,otherCpuPct,total,window,specs,rules,textures,mods,waitStreamer,soundEnd,throwables,allocGiB,gcPauseMs,myCodePct",
            "old,old.jfr,2026-01-01,default,patched,true,10,12,1,2,3,4,5,0,7,8,9,10,11"});
        Assert(ProfileHistory.Read(legacy).Single().Get("markers")=="legacy","import original LoadProfile columns as a separate marker group");
        foreach(var prefix in new[]{"-","+","=","@","'=","  -"}){
            var item=new Fields{{"key",prefix+"run@1"},{"file",prefix+"run.jfr"},{"list",prefix+"list"},{"build","+old"}};
            ProfileHistory.Merge(prefs,new[]{item});
            item["build"]="=new";
            ProfileHistory.Merge(prefs,new[]{item});
            var row=ProfileHistory.Read(history).Single(x=>x.Get("list")==item.Get("list"));
            Assert(item.All(k=>row.Get(k.Key)==k.Value),"spreadsheet escaping preserves recording identity for "+prefix);
        }
        Assert(gui.draft.SequenceEqual(original)&&times.SequenceEqual(files.Select(File.GetLastWriteTimeUtc))&&!File.Exists(Path.Combine(dir,"history.csv")),"profiling and history leave game settings and recordings untouched");
    }
    static async Task TestCustomJava(Mikohime gui,string exe,string major){
        var folder=Directory.CreateDirectory(Path.Combine(output,"Custom JVM "+Guid.NewGuid().ToString("N"))).FullName;
        Directory.CreateDirectory(Path.Combine(folder,"starsector-core"));
        Directory.CreateDirectory(Path.Combine(folder,"mods"));
        File.WriteAllText(Path.Combine(folder,"starsector.exe"),"");
        Package.Install(folder,Package.Changes(folder));
        var opening=gui.Connect(folder);
        gui.Show(1);
        var preview=(StackPanel)gui.w.FindName("Page");
        Assert(Children<Button>(preview).Single(b=>b.Content as string=="Browse for java.exe").IsEnabled,"Java picker enabled while scanning");
        Children<TextBox>(preview).First().Text="3072";
        await gui.UseJavaFile(exe);
        await opening;
        Assert(gui.game==folder&&gui.draft.Get("MIKO_HEAP_MIB")=="3072"&&!File.Exists(Path.Combine(folder,"Miko_Simple.txt")),"choosing Java during first setup preserves the draft and writes no launcher");
        string home=gui.draft.Get("MIKO_JAVA");
        Assert(Path.IsPathRooted(home)&&Engine.JavaHome(home),"external Java selected from a local path");
        foreach(string invalid in new[]{@"..\Other",@"\\host\jdk",@"C:\Java\..\bin",@"C:\%TEMP%\jdk",@"C:\jdk&cmd",@"C:relative","."})
            Assert(!Engine.JavaHome(invalid),"invalid Java path rejected "+invalid);
        gui.Show(1);
        Shot(gui,"custom-jdk");
        Assert(gui.draft.Get("MIKO_JAVA_VERSION")==major&&gui.draft.Get("MIKO_JAVA")==home,"detected Java "+major);
        gui.draft["MIKO_HEAP_MIB"]="1024";
        if(new[]{"17","27","28"}.Contains(major))gui.draft["MIKO_COMPAT"]="1";
        gui.draft["MIKO_LOW_CORE"]="0";
        Assert(gui.Prepare().Get("MIKO_GC")=="default"&&gui.Prepare().Get("MIKO_AFAP")=="0","runtime defaults and no version-specific agents");
        await gui.BuildReview();
        Assert(!gui.args.Contains("-XX:")&&!gui.args.Contains("java28/")&&gui.summary.Contains("Compatibility profile"),"portable VM defaults");
        Assert(!gui.warnings.Contains("FINDSTR")&&!gui.warnings.Contains(".pending:"),"external Java launcher validation stays quiet");
        gui.Show(2);ClickFlag(preview,"FreqInlineSize");
        gui.Show(Mikohime.PerfPage);
        var area=(StackPanel)gui.w.FindName("Page");
        var check=Children<CheckBox>(area).ToArray();
        Assert(check.Length==4,"collector tests include runtime default");
        foreach(var c in check.Skip(2)){c.IsChecked=false;c.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
        ((Button)gui.w.FindName("Primary")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await gui.perfReady;
        Assert(gui.perfResults.Count==2&&gui.perfResults.All(r=>r.Error==null&&r.Runs.Count==1),"JDK default and G1 measured on Java "+major);
        Assert(Children<TextBlock>(area).Any(x=>x.Text.Contains("-XX:FreqInlineSize=500")),"Perf Test shows the override used in every run");
        Shot(gui,"custom-jdk-perf");
        Children<Button>(area).First(b=>b.Content as string=="Use in draft").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(gui.Prepare().Get("MIKO_GC")=="g1"&&gui.proof=="","explicit benchmark selection for custom Java");
        gui.Show(2);ClickFlag(area,"MaxInlineLevel");gui.Show(Mikohime.PerfPage);
        Assert(gui.perfResults.Count==0,"a change to JVM flags invalidates previous benchmark results");
        gui.draft["MIKO_LOW_CORE"]="1";
        await gui.BuildReview();
        Assert(gui.args.Contains("-XX:FreqInlineSize=500")&&gui.args.Contains("-XX:MaxInlineLevel=15"),"compatibility profile accepts JVM overrides");
        Assert(gui.args.Contains("-XX:+UseG1GC")&&gui.args.Contains("-XX:ConcGCThreads=1")&&!gui.args.Contains("CICompilerCount")&&!gui.args.Contains("CompactObjectHeaders"),"compatibility flags validated");
        await gui.Save();
        var saved=SavedConfig.Read(folder);
        Assert(saved.Runtime==home&&saved.Major==major&&saved.FromLauncher,"saved external runtime and actual major");
        var reopened=new Mikohime(Path.Combine(output,"Test Preferences"));
        await reopened.LoadGame(folder,"");
        Assert(reopened.draft.Get("MIKO_JAVA")==home&&reopened.Prepare().Get("MIKO_GC")=="g1","restore selected runtime and collector on reopen");
        Assert(reopened.SavedLaunch(folder).Arguments.EndsWith(@"Miko_Silent.bat"),"default Silent batch supports an approved external JDK");
        SelectDirectLaunch(reopened,true);
        Assert(reopened.SavedLaunch(folder).FileName.StartsWith(home+"\\bin\\")&&reopened.VanillaLaunch(folder).Arguments.Contains("--launcher"),"both launch paths accept the external Java selection");
        var start=reopened.SavedLaunch(folder);
        SelectDirectLaunch(reopened,false);
        Assert(GameActivity.Matches(folder,start.FileName,()=>"\""+start.FileName+"\" "+start.Arguments)&&
            !GameActivity.Matches(folder,start.FileName,()=>@"java.exe @C:\Other\Miko_Simple.txt")&&
            !GameActivity.Matches(folder,start.FileName,()=>@"java.exe -cp idea.jar org.jetbrains.jps.cmdline.Launcher"),"shared Java process detection requires this game’s argument file");
        await reopened.BuildReview();
        Assert(reopened.args==gui.args,"review round trip on external Java");
        var edited=new Mikohime(Path.Combine(output,"Test Preferences"));
        var reading=edited.Connect(folder);
        edited.Show(1);
        var form=(StackPanel)edited.w.FindName("Page");
        Children<TextBox>(form).First().Text="16384";
        await reading;
        Assert(edited.game==null&&Children<Button>(form).Single(b=>b.Content as string=="Browse for java.exe").IsEnabled,"Browse remains enabled with pending saved settings and preview edits");
        try{await edited.UseJavaFile(Path.Combine(folder,"starsector.exe"));throw new Exception("Invalid Java selection accepted");}
        catch(IOException){Assert(edited.game==null&&edited.draft.Get("MIKO_HEAP_MIB")=="16384","invalid Java selection keeps the pending draft");}
        var original=File.ReadAllBytes(Path.Combine(folder,"Miko_Simple.txt"));
        await edited.UseJavaFile(exe);
        Assert(edited.game==folder&&edited.draft.Get("MIKO_JAVA")==home&&edited.draft.Get("MIKO_HEAP_MIB")=="16384"&&
            edited.Prepare().Get("MIKO_GC")=="g1"&&original.SequenceEqual(File.ReadAllBytes(Path.Combine(folder,"Miko_Simple.txt"))),
            "Browse merges the selected JDK and preview heap with saved settings without applying");
        var unknown=new Mikohime(Path.Combine(folder,"Other user"));
        await unknown.LoadGame(folder,"");
        Assert(unknown.scan.Java.Count==0,"a copied launcher does not probe an external executable");
        bool refused=false;
        try{unknown.SavedLaunch(folder);}catch(IOException){refused=true;}
        Assert(refused,"an unfamiliar external Java must be chosen first");
        var changed=reopened.Prepare();
        changed["GUI_EXPECTED_JAVA"]="999";
        refused=false;
        try{await Engine.Run(folder,"review",changed);}catch(IOException e){refused=e.Message.Contains("version changed");}
        Assert(refused,"a runtime changed since scan requires a new review");
        changed=reopened.Prepare();
        changed["MIKO_GC"]="unsupported";
        refused=false;
        try{await Engine.Run(folder,"review",changed);}catch(IOException e){refused=e.Message.Contains("Unknown collector");}
        Assert(refused&&SavedConfig.Read(folder).Digest==saved.Digest,"invalid collector rejected without changing the saved profile");
        changed=reopened.Prepare();
        changed["GUI_JVM_FLAGS"]="-XX:FreqInlineSize=500 -javaagent:unknown.jar";
        refused=false;
        try{await Engine.Run(folder,"review",changed);}catch(IOException e){refused=e.Message.Contains("Unexpected or duplicate JVM flag");}
        Assert(refused&&SavedConfig.Read(folder).Digest==saved.Digest,"backend refuses a flag outside the override list");
    }
    // Integration fixture with a saved launcher and a single renamed copy of
    // each agent. Neither agent is executed during discovery or validation.
    static async Task TestLocalAgents(Mikohime gui){
        string folder=Path.GetFullPath(Path.Combine(output,"Agent Game"));
        var marker=new FileInfo(Path.Combine(folder,"starsector.exe"));
        Assert(marker.Exists&&marker.Length==0&&marker.DirectoryName==folder&&
            (marker.Directory.Attributes&FileAttributes.ReparsePoint)==0,"isolated local agent fixture");
        Package.Install(folder,Package.Changes(folder));
        var before=SavedConfig.Read(folder);
        await gui.LoadGame(folder,"");
        gui.Show(0);Shot(gui,"local-agents-home",1040,790);
        var area=(StackPanel)gui.w.FindName("Page");
        Assert(Children<TextBlock>(area).Any(t=>t.Text.Contains("save the new paths")),"home shows a single prompt to apply updated paths");
        Assert(gui.scan.Afap.Count==1&&gui.scan.Patch.Count==1&&gui.scan.Number("InvalidAfap")==0,"offline scan recognizes both local agents");
        string afap=gui.scan.Afap.Single()[1],patch=gui.scan.Patch.Single()[1];
        var draft=gui.Prepare();
        Assert(draft.Get("MIKO_PREPATCHER")=="1"&&draft.Get("GUI_PATCH")==patch&&
            (draft.Get("MIKO_AFAP")=="auto"||draft.Get("MIKO_AFAP_FOLDER")==afap),"updated folders selected in draft");
        gui.Show(3);Shot(gui,"local-agents",1040,900);
        gui.Show(2);await gui.flagReady;
        var heading=Children<TextBlock>(area).First(t=>t.Text=="Compiler   /   Advanced");
        Shot(gui,"local-agent-overview",1040,790);
        heading.BringIntoView();await Task.Delay(60);
        var scroll=(ScrollViewer)gui.w.FindName("Scroll");
        scroll.ScrollToVerticalOffset(scroll.VerticalOffset+heading.TranslatePoint(new Point(),scroll).Y-20);
        Shot(gui,"compiler-warning",1040,790);
        ((Button)gui.w.FindName("Theme")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await gui.flagReady;
        heading=Children<TextBlock>(area).First(t=>t.Text=="Compiler   /   Advanced");
        Shot(gui,"local-agent-theme",1040,790);
        scroll.ScrollToVerticalOffset(scroll.VerticalOffset+heading.TranslatePoint(new Point(),scroll).Y-20);
        Shot(gui,"compiler-warning-alternate",1040,790);
        await gui.BuildReview();
        Assert(SavedConfig.Read(folder).Digest==before.Digest,"scan and preview preserve all launcher settings");
        var proposed=new SavedConfig{Options=SavedConfig.Arguments(gui.args)};
        Assert(proposed.Agent("AFAPAgent.jar")==afap&&proposed.Agent("StarsectorPrepatcherAgent.jar")==patch&&
            gui.args.IndexOf("-javaagent:fr.jar")<gui.args.IndexOf("AFAPAgent.jar")&&gui.args.IndexOf("AFAPAgent.jar")<gui.args.IndexOf("StarsectorPrepatcherAgent.jar"),"preview uses the detected folders in FR, AFAP, Prepatcher order");
        await gui.Save();await gui.LoadGame(folder,"");
        var saved=SavedConfig.Read(folder);
        Assert(saved.Agent("AFAPAgent.jar")==afap&&saved.Agent("StarsectorPrepatcherAgent.jar")==patch&&
            saved.Heap("-Xmx")==before.Heap("-Xmx")&&saved.Logging==before.Logging,"new paths saved without changing the heap or logging");
        await gui.BuildReview();
        gui.Show(0);
        Assert(!Children<TextBlock>(area).Any(t=>t.Text.Contains("save the new paths"))&&!gui.warnings.Contains("missing or")&&
            gui.args==File.ReadAllText(Path.Combine(folder,"Miko_Simple.txt")).Replace("\r","").Trim(),"reopen reproduces saved launcher without stale warnings");
    }
    static void TestPrepatcher(Mikohime gui,string fixture){
        string game=Directory.CreateDirectory(Path.Combine(output,"PP-"+Guid.NewGuid().ToString("N").Substring(0,8))).FullName;
        string folder=fixture==null?"Prepatcher test":"StarsectorPrepatcher-0.25.0-rc1";
        string mod=Path.Combine(game,"mods",folder),path=Path.Combine(mod,"prepatcher.properties");
        Directory.CreateDirectory(Path.Combine(mod,"profiles"));
        string baseText="# user settings\r\nenabled=true\r\n  patch.followDefaultAudioDevice = true   # audio\npatch.zstdSaveCompression=true\r\nsaveLoad.progressHz=15\r\npatch.marketScheduler=true\r\n";
        if(fixture==null){
            File.WriteAllText(path,baseText,new System.Text.UTF8Encoding(true));
            File.WriteAllText(Path.Combine(mod,"profiles","aggressive.properties"),baseText);
            File.WriteAllText(Path.Combine(mod,"profiles","safe.properties"),baseText.Replace("patch.marketScheduler=true","patch.marketScheduler=false"));
            File.WriteAllText(Path.Combine(mod,"profiles","debug.properties"),baseText+"fastForward.metrics=true\n");
        }else{
            // Only read the four input files. All saves target a fresh, isolated copy.
            File.Copy(Path.Combine(fixture,"prepatcher.properties"),path);
            foreach(string preset in PrepatcherConfig.Presets){
                string relative=@"profiles\"+preset.ToLowerInvariant()+".properties";
                File.Copy(Path.Combine(fixture,relative),Path.Combine(mod,relative));
            }
        }
        byte[] original=File.ReadAllBytes(path);
        var config=new PrepatcherConfig(game,folder);
        Assert(config.Profile=="Aggressive"&&!config.Dirty&&config.Profiles.Count==3,"installed profile matches the file contents");
        Assert(config.Save()==""&&!Directory.Exists(Path.Combine(game,"mikohime")),"unchanged settings do not create backups");
        foreach(string preset in new[]{"Debug","Safe","Aggressive"}){
            config.Choose(preset);
            Assert(config.Profile==preset&&config.Values.Count==config.Profiles[preset].Values.Count,"profile matches its own keys "+preset);
            if(fixture!=null)Assert(config.Values.Keys.All(PrepatcherHelp.Known),"labels for every installed "+preset+" option");
            Assert(original.SequenceEqual(File.ReadAllBytes(path)),"profile changes are drafts "+preset);
        }
        Assert(!config.Dirty,"returning to original preset clears pending changes");
        var area=(StackPanel)gui.w.FindName("Page");
        var save=(Button)gui.w.FindName("Primary");
        gui.game=game;gui.scan.Patch.Clear();
        gui.Show(Mikohime.PrepatcherPage);Shot(gui,"prepatcher-missing");
        Assert(Children<TextBlock>(area).Any(t=>t.Text=="No usable Prepatcher installation"),"missing installation opens Downloads guidance");
        gui.scan.Patch.Add(new[]{"@PATCH",folder,"0.25.0"});
        gui.draft["MIKO_PREPATCHER"]="1";gui.draft["GUI_PATCH"]=folder;
        Action<string> click=label=>Children<Button>(area).Single(b=>Equals(b.Content,label)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        gui.Show(3);Shot(gui,"prepatcher-shortcut");
        click("Prepatcher settings");Shot(gui,"prepatcher",995,834);
        Assert(gui.page==Mikohime.PrepatcherPage&&!save.IsEnabled,"Mods shortcut opens clean file");
        Func<string,TextBox> input=key=>Children<TextBox>(area).Single(b=>AutomationProperties.GetName(b)==key);
        Func<string,CheckBox> toggle=key=>Children<CheckBox>(area).Single(b=>AutomationProperties.GetName(b)==key);
        click("Debug");Shot(gui,"prepatcher-debug",954,718);
        Assert(save.IsEnabled&&original.SequenceEqual(File.ReadAllBytes(path)),"profile in GUI enables explicit save only");
        string search="Search Prepatcher settings";
        input(search).Text="fastForward.metrics";Shot(gui,"prepatcher-match",954,740);
        Assert(toggle("fastForward.metrics").IsChecked==true,"search finds Debug toggles");
        input(search).Text="SaveLoad.progressHz";Shot(gui,"prepatcher-number",754,493);
        input("saveLoad.progressHz").Text="bad";
        Assert(!save.IsEnabled,"invalid numeric entry blocks saving");
        input("saveLoad.progressHz").Text="24";Assert(save.IsEnabled,"valid numeric entry accepted");
        click("Clear");Shot(gui,"prepatcher-general",1024,840);
        var audio=toggle("patch.followDefaultAudioDevice");
        audio.IsChecked=false;audio.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        gui.Show(1);gui.Show(Mikohime.PrepatcherPage);Shot(gui,"prepatcher-custom",1024,850);
        Assert(toggle("patch.followDefaultAudioDevice").IsChecked==false&&input("saveLoad.progressHz").Text=="24"&&
            original.SequenceEqual(File.ReadAllBytes(path)),"manual edits survive navigation without saving");
        ((Button)gui.w.FindName("Theme")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Shot(gui,"prepatcher-orbital",940,800);
        var scroll=(ScrollViewer)gui.w.FindName("Scroll");
        scroll.ScrollToBottom();Shot(gui,"prepatcher-tools",754,493);
        Assert(scroll.ExtentWidth<=scroll.ViewportWidth+1,"compact controls fit the editor");
        config.Values["patch.followDefaultAudioDevice"]="false";
        string backup=config.Save();
        Assert(File.ReadAllBytes(Path.Combine(backup,"prepatcher.properties")).SequenceEqual(original),"backup is byte identical to original");
        if(fixture==null)Assert(File.ReadAllText(path)==baseText.Replace(" = true"," = false")&&File.ReadAllBytes(path)[0]==239,
            "editing preserves comments, whitespace, mixed line endings and BOM");
        var edited=File.ReadAllBytes(path);
        config=new PrepatcherConfig(game,folder);config.Restore(config.Backups().First());
        Assert(config.Dirty&&edited.SequenceEqual(File.ReadAllBytes(path)),"restore is a draft");
        config.Save();
        Assert(original.SequenceEqual(File.ReadAllBytes(path))&&config.Backups().Length==2,"restore is exact and recoverable");
        File.AppendAllText(path,"\r\n# preserve this\r\nfuture.testKey=true\r\ncustom.path=two\\\r\n  lines\r\n");
        config.Values["enabled"]="false";
        try{config.Save();throw new Exception("overwrote outside change");}
        catch(IOException ex){Assert(ex.Message.Contains("outside Mikohime")&&config.Backups().Length==2,"external edit blocks save without a new backup");}
        foreach(string name in new[]{"Debug","Safe","Aggressive"}){
            config=new PrepatcherConfig(game,folder);
            config.Choose(name);config.Save();
            var read=new PrepatcherConfig(game,folder);
            Assert(read.Values.Count==read.Profiles[name].Values.Count+1&&read.Values["future.testKey"]=="true"&&
                read.Profiles[name].Values.All(p=>read.Values[p.Key]==p.Value)&&File.ReadAllText(path).Contains("custom.path=two\\\r\n  lines"),
                name+" saved with only its own preset fields plus unmanaged settings");
        }
        Assert(config.Backups().Length==3&&!Directory.GetFiles(mod,"*.pending").Any(),"three backups retained and no pending files");
        Directory.CreateDirectory(Path.Combine(mod,"logs"));
        File.WriteAllText(Path.Combine(mod,"logs","prepatcher.log"),"fixture log");
        Assert(config.ReadLog()=="fixture log","reads the selected installation log");
        string other=Path.Combine(game,"mods","Second");
        Directory.CreateDirectory(other);File.WriteAllText(Path.Combine(other,"prepatcher.properties"),"enabled=false\nother.flag=5\n");
        gui.scan.Patch.Add(new[]{"@PATCH","Second","0.24.1"});
        gui.Show(Mikohime.PrepatcherPage);Shot(gui,"prepatcher-multiple");
        Children<ComboBox>(area).First().SelectedIndex=2;Shot(gui,"prepatcher-second");
        Assert(toggle("enabled").IsChecked==false&&gui.draft["GUI_PATCH"]==folder,"switching installations leaves the launch selection untouched");
        var second=new PrepatcherConfig(game,"Second");
        Assert(second.Profiles.Count==0&&second.Backups().Length==0&&second.Kind("other.flag")=="integer","older or unofficial install without profiles stays editable and isolated");
        second.Values["enabled"]="true";second.Save();
        gui.Show(Mikohime.PrepatcherPage);Shot(gui,"prepatcher-restore-menu");
        click("Restore backup");Shot(gui,"prepatcher-restore-preview");
        Assert(toggle("enabled").IsChecked==false&&save.IsEnabled&&new PrepatcherConfig(game,"Second").Values["enabled"]=="true",
            "restoring through the GUI previews the selected backup without writing it");
        gui.Show(7);Shot(gui,"prepatcher-downloads");click("Prepatcher settings");
        Assert(gui.page==Mikohime.PrepatcherPage,"Downloads links to Prepatcher settings");
        var plain=new PatchDocument(System.Text.Encoding.UTF8.GetBytes("# Preserve formatting\nalpha : 1\nbeta value\n"));
        Assert(plain.Values["alpha"]=="1"&&plain.Values["beta"]=="value"&&plain.Render(plain.Values).SequenceEqual(plain.Bytes),
            "colon and whitespace properties round trip intact");
        try{new PatchDocument(System.Text.Encoding.UTF8.GetBytes("duplicate=true\nduplicate=false\n"));throw new Exception("ambiguous options accepted");}
        catch(IOException){Assert(true,"duplicate keys cannot silently overwrite one another");}
        try{new PrepatcherConfig(game,"..");throw new Exception("bad folder accepted");}
        catch(IOException){Assert(true,"rejects paths outside mods");}
    }
    static string FixtureHash(string path){
        using(var sha=System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","");
    }
    static void TestRecovery(string root){
        string dir=Directory.CreateDirectory(Path.Combine(root,".configure_me.lock")).FullName;
        var owner=Path.Combine(dir,"owner.pid");
        File.WriteAllText(Path.Combine(dir,"owner.txt"),"legacy lock");
        try{Recovery.Run(root);throw new Exception("initializing lock removed");}
        catch(IOException){Assert(Directory.Exists(dir),"recent lock without a PID retained");}
        Directory.SetLastWriteTimeUtc(dir,DateTime.UtcNow.AddMinutes(-5));
        Assert(Recovery.Needed(root),"old PID-less lock offers recovery");
        Recovery.Run(root);
        Assert(File.ReadAllText(Path.Combine(Directory.GetDirectories(root,".miko-abandoned-*").Single(),"owner.txt"))=="legacy lock","legacy lock preserved outside active setup path");
        Directory.CreateDirectory(dir);
        File.WriteAllText(owner,System.Diagnostics.Process.GetCurrentProcess().Id.ToString());
        try{Recovery.Run(root);throw new Exception("active owner removed");}
        catch(IOException){Assert(File.Exists(owner),"active setup lock retained");}
        File.WriteAllText(owner,Int32.MaxValue.ToString());
        string journal=Directory.CreateDirectory(Path.Combine(root,".miko-recovery")).FullName;
        var simple=Path.Combine(root,"Miko_Simple.txt");
        string prior=Path.Combine(journal,"0.old"),rouge=Path.Combine(root,"Miko_Rouge.bat");
        File.WriteAllText(prior,"prior launcher");
        string hash=FixtureHash(simple);
        File.WriteAllLines(Path.Combine(journal,"ready"),new[]{FixtureHash(prior)+" "+hash,"- "+hash,"- "+hash,"- "+hash,"- "+hash});
        File.WriteAllText(rouge,"unreviewed edit");
        Assert(Recovery.Needed(root),"abandoned writer and interrupted save offer recovery");
        try{Recovery.Run(root);throw new Exception("rollback overwrote an external edit");}
        catch(IOException){Assert(File.ReadAllText(rouge)=="unreviewed edit"&&FixtureHash(simple)==hash&&Directory.Exists(journal)&&!Directory.Exists(dir),"recovery preflights every target before rollback");}
        File.Delete(rouge);
        Recovery.Run(root);
        Assert(!Recovery.Needed(root)&&File.ReadAllText(simple)=="prior launcher","embedded recovery restores prior bytes and releases locks without installed scripts");
    }
    static void VramPayload(string folder){
        foreach(string name in new[]{@"jars\VOpt.jar",@"jars\GameFunctions.jar",@"bin\DDSCreator.exe"}){
            var path=Path.Combine(folder,name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path,"fixture");
        }
    }
    static async Task TestNative(){
        string folder=Directory.CreateDirectory(Path.Combine(output,"Native-"+Guid.NewGuid().ToString("N"))).FullName;
        File.WriteAllText(Path.Combine(folder,"starsector.exe"),"");
        string core=Directory.CreateDirectory(Path.Combine(folder,"starsector-core")).FullName;
        string mods=Directory.CreateDirectory(Path.Combine(folder,"mods")).FullName;
        string dep=Directory.CreateDirectory(Path.Combine(mods,"Dependent")).FullName;
        File.WriteAllText(Path.Combine(mods,"enabled_mods.json"),"{\"enabledMods\":[\"dep\",\"dep\",\"missing\"]}");
        File.WriteAllText(Path.Combine(dep,"mod_info.json"),"{\"id\":\"dep\",\"dependencies\":[{\"id\":\"starsector_prepatcher\"},{\"id\":\"afap\"},{\"id\":\"VramOptimizer\"}]}");
        var cache=Directory.CreateDirectory(Path.Combine(dep,"cache")).FullName;
        File.WriteAllBytes(Path.Combine(cache,"generated"),new byte[1048576]);
        File.WriteAllBytes(Path.Combine(dep,"asset"),new byte[1048576]);
        File.WriteAllBytes(Path.Combine(dep,"mod.log.1"),new byte[1048576]);
        File.WriteAllText(Path.Combine(core,"miko-heap.log"),"4096M->2048M 3G->2G");
        string jdk=Environment.GetEnvironmentVariable("MIKO_JDK28");
        var args=new Fields{{"GUI_EXTRA",jdk},{"GUI_SELECTED",jdk}};
        var first=new Snapshot(await Engine.Run(folder,"scan",args));
        string renderer=Path.Combine(core,"fr.jar"),marker=Path.Combine(core,"fr.version.txt");
        FixtureJar(renderer,"1.0.10","com.genir.renderer.agent.Agent");
        File.WriteAllText(marker,"v1.0.10-cyrrp-rc1\r\n");
        var qualified=new Snapshot(await Engine.Run(folder,"scan",args));
        Assert(qualified.Get("FastRenderingVersion")=="v1.0.10-cyrrp-rc1"&&
            ReleaseChecks.Compare(qualified.Get("FastRenderingVersion"),"1.0.10")=="Update","renderer keeps a matching prerelease qualifier");
        foreach(string invalid in new[]{"v1.0.11-cyrrp-rc1","v1.0.10-rc1|invalid"}){
            File.WriteAllText(marker,invalid);
            var mismatched=new Snapshot(await Engine.Run(folder,"scan",args));
            Assert(mismatched.Get("FastRenderingVersion")=="v1.0.10","renderer ignores unrelated or malformed marker "+invalid);
        }
        File.Delete(renderer);File.Delete(marker);
        var brokenJar=Path.Combine(core,"fr-resource-cache-agent.jar");
        File.WriteAllText(brokenJar,"incomplete");
        var broken=new Snapshot(await Engine.Run(folder,"scan",args));
        Assert(!broken.Yes("ResourceCacheAvailable")&&broken.Yes("ResourceCacheFilesPresent")&&broken.Get("ResourceCacheRepair")==FixtureHash(brokenJar).ToUpperInvariant(),"broken cache excluded and fingerprinted for repair");
        File.Delete(brokenJar);
        FixtureJar(brokenJar,"0.6.1","unrelated.Agent");
        Assert(!NativeScan.CacheAgent(brokenJar),"unrelated JAR cannot be enabled as FR Resource Cache");
        File.Delete(brokenJar);
        Assert(first.Java.Count==1&&first.Get("JavaVersion")=="28","native offline scan finds selected JDK without a CMD or helper script");
        Assert(!first.Yes("AFAPFilesPresent")&&!first.Yes("PrepatcherFilesPresent")&&!first.Yes("VramOptimizerFilesPresent"),"only the root ID counts as an installed component");
        Assert(first.Get("HeapEvidence").Contains("mods 2 matched 1, assets 1 MiB, demand 3136 MiB")&&first.Get("HeapHistory").Contains("4096 MiB"),"native heap demand excludes caches and GC peaks and deduplicates IDs");
        var heapMods=new ModAssets("{\"enabledMods\":[\"example\"]}");
        var highFree=new Fields();var lowFree=new Fields();
        Hardware.RecommendJava28(highFree,16384,14336,"dedicated",heapMods);
        Hardware.RecommendJava28(lowFree,16384,1024,"dedicated",heapMods);
        Assert(highFree.Number("RecommendedHeapMiB")==3328&&lowFree.Get("RecommendedHeapMiB")==highFree.Get("RecommendedHeapMiB")&&
            Mikohime.AvailableMemoryWarning(highFree,3328)==""&&Mikohime.AvailableMemoryWarning(lowFree,3328).Contains("1024 MiB"),"free RAM changes only the warning");
        heapMods.Bytes=3072L<<20;
        Hardware.RecommendJava28(lowFree,16384,1024,"dedicated",heapMods);
        Assert(lowFree.Number("RecommendedHeapMiB")==4352,"mod asset changes recalculate the baseline");
        Hardware.RecommendJava28(lowFree,4096,1024,"integrated",heapMods);
        Assert(lowFree.Number("RecommendedHeapMiB")==1024,"small systems reserve space for integrated graphics");
        var hardware=Hardware.Session.Value;
        var log=Path.Combine(core,"miko-heap.log");
        File.WriteAllText(log+".0","[0.01s] Using G1\n1G->10M");
        File.SetLastWriteTimeUtc(log+".0",DateTime.UtcNow.AddDays(-1));
        File.WriteAllText(log+".1","[0.02s] Using G1\n2G->10M");
        File.WriteAllText(log,"[0.01s] Using Shenandoah\n6G->1G");
        var history=new Snapshot(await Engine.Run(folder,"scan",args));
        Assert(history.Get("RecommendedHeapMiB")==first.Get("RecommendedHeapMiB")&&history.Get("HeapHistory").Contains("3072 MiB across 3"),"recent session peaks are informational");
        File.WriteAllText(log,"[720s] GC(8) 8G->1G");
        Assert(Hardware.RecentPeaks(log).SequenceEqual(new long[]{1024,8192}),"size rotation does not double count a session");
        File.Delete(log+".0");File.Delete(log+".1");File.WriteAllText(log,"");
        File.WriteAllBytes(Path.Combine(dep,"asset"),new byte[2097152]);
        var second=new Snapshot(await Engine.Run(folder,"scan",args));
        Assert(Object.ReferenceEquals(hardware,Hardware.Session.Value)&&second.Get("HeapEvidence").Contains("assets 2 MiB")&&second.Get("HeapHistory")==""&&second.Get("RecommendedHeapMiB")==first.Get("RecommendedHeapMiB"),"rescans refresh files and retain the same baseline without GC history");
        Assert(!File.Exists(Path.Combine(folder,"Miko_Simple.txt"))&&!Directory.Exists(Path.Combine(folder,"mikohime")),"scans do not provision anything");
        Directory.CreateDirectory(Path.Combine(folder,".configure_me.lock"));
        try{await Engine.Run(folder,"scan",args);throw new Exception("ignored active writer");}
        catch(IOException){Assert(Directory.Exists(Path.Combine(folder,".configure_me.lock")),"an active writer blocks discovery without losing its lock");}
        Directory.Delete(Path.Combine(folder,".configure_me.lock"));
        string partial=Directory.CreateDirectory(Path.Combine(mods,"A incomplete")).FullName;
        string valid=Directory.CreateDirectory(Path.Combine(mods,"Z complete")).FullName;
        File.WriteAllText(Path.Combine(partial,"mod_info.json"),"{\"id\":\"VramOptimizer\"}");
        var snapshot=new Snapshot(await Engine.Run(folder,"scan",args));
        Assert(!snapshot.Yes("VramOptimizerAvailable")&&snapshot.Yes("VramOptimizerFilesPresent"),"VRAM metadata alone needs review");
        File.Copy(Path.Combine(partial,"mod_info.json"),Path.Combine(valid,"mod_info.json"));
        VramPayload(valid);
        snapshot=new Snapshot(await Engine.Run(folder,"scan",args));
        Assert(snapshot.DdsCreatorPath(folder)==Path.Combine(valid,@"bin\DDSCreator.exe"),"an incomplete folder cannot mask DDSCreator");
        VramPayload(partial);
        snapshot=new Snapshot(await Engine.Run(folder,"scan",args));
        Assert(snapshot.Number("VramOptimizerCandidates")==2&&!snapshot.Yes("VramOptimizerAvailable")&&snapshot.DdsCreatorPath(folder)=="","duplicate installations do not select an arbitrary DDSCreator");
        string simple=Path.Combine(folder,"Miko_Simple.txt");
        File.WriteAllText(simple,"com.fs.starfarer.StarfarerLauncher");
        const string external=@"C:\Old JDK\bin\javaw.exe";
        Assert(GameActivity.Matches(folder,external,()=>"javaw.exe \"@"+simple+"\"")&&
            !GameActivity.Matches(folder,external,()=>"javaw.exe @Miko_Simple.txt")&&
            !GameActivity.Matches(folder,external,()=>"javaw.exe -jar idea.jar \"@"+simple+"\"")&&
            !GameActivity.Matches(folder,external,()=>"javaw.exe \"@"+simple+".other\""),"external JDK detection follows exact absolute game arguments after switching Java");
        TestRecovery(folder);
        string file=Path.Combine(dep,"afap.properties");
        File.WriteAllText(file,"# preserve this\r\nenabled=false\r\nenabled=true\r\ncompressionLevel=22\r\n");
        var row=AfapSettings.Row(dep,"Dependent","dev").Split('|');
        Assert(row[3]=="true"&&row[7]=="22","AFAP reads the last duplicate key and maximum compression level");
        var initial=File.ReadAllBytes(file);
        File.AppendAllText(file,"# external change");
        try{AgentSettings.Commit(folder,file,initial,new byte[0],file+".bak","conflict");throw new Exception("stale agent settings accepted");}
        catch(IOException e){Assert(e.Message=="conflict"&&!File.Exists(file+".bak")&&File.ReadAllText(file).Contains("# external change"),"external agent edits survive a stale save");}
        var current=File.ReadAllBytes(file);
        AgentSettings.Commit(folder,file,current,current,file+".bak","conflict");
        Assert(!File.Exists(file+".bak"),"unchanged agent settings create no backup");
        AgentSettings.Commit(folder,file,current,initial,file+".bak","conflict");
        Assert(File.ReadAllBytes(file+".bak").SequenceEqual(current)&&File.ReadAllBytes(file).SequenceEqual(initial),"agent replacement preserves exact previous bytes");
        var options=JvmOptions.Catalog();
        Assert(options.Length==20&&options.Select(x=>x.Name).Distinct().Count()==20&&options.All(x=>x.Argument(x.Example)!=null),"shared JVM catalog has valid examples and unique switches");
    }
    static async Task Test(){
        var argv=Environment.GetCommandLineArgs();
        if(argv.Contains("--native")){await TestNative();return;}
        if(argv.Contains("--consent")){await TestConsent();return;}
        if(argv.Contains("--theme")){await TestTheme(Path.Combine(output,"Theme "+Guid.NewGuid().ToString("N")));return;}
        var gui=new Mikohime(Path.Combine(output,"Test Preferences"));var screen=(Grid)gui.w.Content;
        if(argv.Contains("--prepatcher")){TestPrepatcher(gui,argv.Length>2?argv.Last():null);return;}
        // Consent is local to this test window. Only the explicit live tests use HTTP.
        if(!argv.Any(a=>a=="--updates-live"||a=="--all-live"||a=="--live-versions"))
            gui.releases.Read=url=>Task.FromResult<string>(null);
        if(argv.Any(a=>new[]{"--updates","--updates-live","--all","--all-live","--versions","--live-versions"}.Contains(a)))
            gui.SetInternet(true);
        if(argv.Contains("--updates")||argv.Contains("--updates-live")){await TestHomeUpdates(gui,argv.Contains("--updates-live"));return;}
        if(argv.Contains("--java-batch")){await TestJavaBatch(gui,argv.Last());return;}
        if(argv.Contains("--all")||argv.Contains("--all-live")){await TestInstallAll(gui,argv.Contains("--all-live"));return;}
        if(argv.Contains("--cache")){await TestCacheReset(gui);return;}
        if(argv.Contains("--backups")){await TestBackups();return;}
        if(argv.Contains("--dds")){await TestDdsCreator(gui);return;}
        if(argv.Contains("--perf")){await TestPerf(gui,argv.Last());return;}
        if(argv.Contains("--local-agents")){await TestLocalAgents(gui);return;}
        if(argv.Contains("--profile")){await TestProfiles(argv.Last());return;}
        if(argv.Contains("--custom-java")){await TestCustomJava(gui,argv[2],argv[3]);return;}
        if(argv.Contains("--launch")){await TestLaunch(gui);return;}
        if(argv.Contains("--launch-menu")){await TestLaunchMenu(gui);return;}
        if(argv.Contains("--versions")||argv.Contains("--live-versions")){await TestVersions(gui,argv.Contains("--live-versions"));return;}
        gui.releases.Read=u=>Task.FromResult("1.0.0");
        for(int i=0;i<Mikohime.ReviewStep;i++){
            gui.Show(i);Shot(gui,"view"+i);
            if(i==6)Assert(Children<Image>((StackPanel)gui.w.FindName("Page")).Any(x=>x.Source!=null),"launcher background renders independently of header art");
        }
        TestArtworkPicker(gui);
        gui.Show(1);Shot(gui,"edit");
        var area=(StackPanel)gui.w.FindName("Page");
        Children<TextBox>(area).First().Text="256";
        bool caught=false;
        try{gui.Prepare();}catch(IOException){caught=true;}
        Assert(caught,"invalid heap blocked");
        gui.Reset();gui.Show(2);Shot(gui,"performance");
        Assert(!gui.Prepare().ContainsKey("MIKO_COMPILER"),"Performance omits retired compiler profiles");
        TestJvmFlags(gui,area);
        Assert(gui.Prepare()["MIKO_GC"]=="shenandoah"&&Children<ComboBox>(area).First().SelectedItem.ToString().StartsWith("Shenandoah"),"Shenandoah selected by default on Java 28");
        Children<ComboBox>(area).First().SelectedIndex=0;
        Assert(gui.Prepare()["MIKO_GC"]=="g1","G1 is still selectable");
        Children<ComboBox>(area).First().SelectedIndex=1;
        Assert(gui.Prepare()["MIKO_GC"]=="zgc","collector selection");
        var collector=Children<ComboBox>(area).First();
        collector.SelectedIndex=2;
        Assert(collector.SelectedItem.ToString().Contains("Recommended")&&gui.Prepare()["MIKO_GC"]=="shenandoah","Shenandoah is recommended on Java 28");
        Shot(gui,"shenandoah");
        gui.Show(3);Shot(gui,"agents");
        var fr=Children<CheckBox>(area).First();
        fr.IsChecked=false;fr.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(gui.Prepare()["MIKO_RESOURCE_CACHE"]=="0"&&gui.Prepare()["MIKO_AFAP"]=="0","rendering dependencies");
        gui.Show(1);Shot(gui,"edit");Children<ComboBox>(area).First().SelectedIndex=1;
        Assert(!gui.Prepare().ContainsKey("MIKO_GC"),"Java 27 keeps its own collector preset");
        Children<ComboBox>(area).First().SelectedIndex=2;
        Assert(!gui.Prepare().ContainsKey("MIKO_GC"),"Java 17 ignores Java 28 options");
        gui.Show(0);Shot(gui,"home");Log("PASS all WPF pages");
        var quoted=SavedConfig.Arguments("-Xmx4g -Dnote='my -Xmx8g # example' -Dother=\"a \\\" -Xmx1g b\"");
        Assert(quoted.Length==3&&new SavedConfig{Options=quoted}.Heap("-Xmx")==4096,
            "quoted custom property values cannot change the detected heap");
        if(Environment.GetCommandLineArgs().Contains("--views"))return;
        TestImport();
        Assert(Path.GetFileName(root)=="Game Test" && new FileInfo(Path.Combine(root,"starsector.exe")).Length==0,"isolated fixture");
        var changes=Package.Changes(root);
        var artwork=Path.Combine(root,"mikohime","launcher_bg.jpg");
        var before=File.Exists(artwork)?File.ReadAllBytes(artwork):null;
        if(changes.Count>0)Package.Install(root,changes);
        Assert(Package.Changes(root).Count==0,"embedded installer in path with spaces");
        Assert(before==null?File.Exists(artwork):before.SequenceEqual(File.ReadAllBytes(artwork)),"installer creates or preserves background");
        if(argv.Contains("--backgrounds")){await TestInstalledArtwork(gui);return;}
        var data=await Engine.Run(root,"scan",new Fields());
        Log(data);
        gui.game=root;gui.scan=new Snapshot(data);gui.Reset();gui.Show(0);Shot(gui,"live");
        Assert(gui.draft.Get("MIKO_JAVA_VERSION")=="28","Java 28 detected");
        var path=Path.Combine(root,"Miko_Simple.txt");
        string existing=File.Exists(path)?File.ReadAllText(path):null;
        gui.draft["MIKO_HEAP_MIB"]="4096";gui.draft["MIKO_GC"]="g1";
        gui.draft["MIKO_INITIAL_MIB"]="1024";gui.draft["MIKO_PRETOUCH"]="0";gui.draft["MIKO_DIAGNOSTICS"]="1";
        gui.draft["MIKO_BACKGROUND"]="gamma";gui.draft["MIKO_LOGGING"]="Reduced";
        await gui.BuildReview();gui.Show(Mikohime.ReviewStep);Shot(gui,"review");
        Assert(!gui.warnings.Contains("FINDSTR")&&!gui.warnings.Contains(".pending:"),"local Java launcher validation stays quiet");
        Assert((File.Exists(path)?File.ReadAllText(path):null)==existing,"review non-destructive");
        Assert(gui.args.Contains("-Xmx4096m") && gui.args.Contains("-Xms1024m") && !gui.args.Contains("CompilerDirectivesFile")&&!gui.args.Contains("CICompilerCount"),"preview heap with default compiler settings");
        string proof=gui.proof;
        gui.proof="different";
        try{await gui.Save();throw new Exception("Mismatch should fail");}catch(IOException ex){Assert(ex.Message.Contains("changed since review"),"stale review refused: "+ex.Message);}
        gui.proof=proof;
        await DuringModBuild(Path.Combine(root,"jdk-28+29"),async ()=>{
            gui.Show(Mikohime.ReviewStep);
            Assert(((Button)gui.w.FindName("Primary")).IsEnabled,"mod build leaves Apply enabled for the first save");
            GameActivity.Track(root,true);
            try{
                gui.Show(Mikohime.ReviewStep);
                Assert(((Button)gui.w.FindName("Primary")).IsEnabled,"Apply stays enabled during gameplay");
                await gui.Save();
                Assert(File.Exists(path)&&gui.page==Mikohime.DoneStep,"settings saved with both a game and unrelated Java build running");
            }finally{GameActivity.Track(root,false);}
        });
        Assert(File.ReadAllText(path).Replace("\r","").Trim()==gui.args,"review equals saved arguments");
        Assert(File.ReadAllText(path).Contains("-XX:+UseG1GC")&&!File.ReadAllText(path).Contains("MaxGCPauseMillis=20")&&!File.ReadAllText(path).Contains("+ExplicitGCInvokesConcurrent"),"G1 output has no old overrides");
        Assert(File.ReadAllBytes(Path.Combine(root,"mikohime","launcher_bg.jpg")).SequenceEqual(File.ReadAllBytes(Path.Combine(root,"mikohime","bg","gamma_bg.jpg"))),"artwork applied");
        Assert(File.Exists(Path.Combine(root,"Miko_Silent.bat"))&&File.Exists(Path.Combine(root,"Miko_Rouge.bat")),"both launchers");
        Assert(!Directory.Exists(Path.Combine(root,".configure_me.lock"))&&!Directory.GetFiles(root,"*.pending").Any(),"transaction cleanup");
        Shot(gui,"complete");
        await TestReopen(path);
        await TestCustomFlags(gui,path);
        await gui.LoadGame(root,"");
        await TestShenandoah(gui,path);
        string releases=Environment.GetEnvironmentVariable("MIKO_TEST_RELEASES");
        if(!String.IsNullOrEmpty(releases)){
            gui.Show(7);Shot(gui,"downloads-before");
            foreach(var item in new Dictionary<string,string>{{"FastRendering",Path.GetFileName(RendererArchive(releases))},{"Prepatcher","StarsectorPrepatcher-*.zip"},{"VramOptimizer","VramOptimizer-win-x64-sc.zip"}}){
                string action="Import_"+item.Key;
                var fields=new Fields{{"GUI_ARCHIVE",Directory.GetFiles(releases,item.Value).Single()}};
                string result=await Engine.Run(root,action,fields);
                await gui.RefreshInstalled(action);
                Assert(result.Contains("installed")||result.Contains("Installed"),item.Key+" ZIP installed and detected");
            }
            gui.Show(7);Shot(gui,"downloads-after");
            Assert(gui.scan.Yes("VramOptimizerAvailable") && gui.scan.Get("VramOptimizerVersion").StartsWith("v1."),"VRAM Optimizer version detection");
            Assert(gui.draft.Get("MIKO_FAST_RENDERING")=="1" && gui.draft.Get("MIKO_PREPATCHER")=="1","both agents selected in draft");
            Assert(File.ReadAllText(path).Replace("\r","").Trim()==gui.args,"install leaves launcher alone");
            await gui.BuildReview();
            Assert(gui.args.Contains("-javaagent:fr.jar") && gui.args.Contains("StarsectorPrepatcherAgent.jar") && gui.args.IndexOf("-javaagent:fr.jar")<gui.args.IndexOf("StarsectorPrepatcherAgent.jar"),"both agents in launcher order");
            string vram=Path.Combine(root,@"mods\VramOptimizer"),renamed=Path.Combine(root,@"mods\VRAM Optimizer (Test)!");
            if(Directory.Exists(vram))Directory.Move(vram,renamed);
            try{
                var dependency=Directory.CreateDirectory(Path.Combine(root,@"mods\A Dependency")).FullName;
                File.WriteAllText(Path.Combine(dependency,"mod_info.json"),"{\"id\":\"a\",\"dependencies\":[{\"id\":\"VramOptimizer\"}]}");
                await gui.Refresh();
                gui.Show(7);
                Assert(gui.scan.DdsCreatorPath(root)==Path.Combine(renamed,"bin","DDSCreator.exe")&&Children<Button>(area).Any(b=>(b.Content as string)=="Open DDSCreator"&&b.IsEnabled),"DDSCreator follows the actual VRAM Optimizer folder");
            }finally{Directory.Move(renamed,vram);}
            await Engine.Run(root,"Import_AFAP",new Fields{{"GUI_ARCHIVE",Directory.GetFiles(releases,"AFAP-*.zip").Single()}});
            await Engine.Run(root,"Import_AFAP",new Fields{{"GUI_ARCHIVE",Directory.GetFiles(releases,"AFAP-*.zip").Single()}});
            string history=BackupHistory.Folder(root,"Components");
            Assert(Directory.GetDirectories(history,"AFAP-*").Any(dir=>!dir.EndsWith(".pending")&&File.Exists(Path.Combine(dir,@"mods\AFAP\agent\AFAPAgent.jar")))&&
                !Directory.GetDirectories(root,"afap-backup-*").Any(),"AFAP upgrades use managed component history");
            await gui.RefreshInstalled("Import_AFAP");
            var afap=gui.scan.Afap.Single();
            if(afap[3]!="true"){
                await Engine.Run(root,"Options_AFAP",new Fields{{"GUI_FOLDER",afap[1]},{"GUI_REVISION",afap[8]},{"GUI_OPTIONS","true,true,false,false,1"}});
                await gui.Refresh();afap=gui.scan.Afap.Single();
            }
            gui.draft["MIKO_AFAP"]="1";gui.draft["MIKO_AFAP_FOLDER"]=afap[1];
            await gui.BuildReview();await gui.Save();await gui.LoadGame(root,"");
            Assert(gui.draft.Get("MIKO_AFAP")=="1"&&gui.draft.Get("MIKO_AFAP_FOLDER")==afap[1],"explicit AFAP choice restored");
            await Engine.Run(root,"Options_AFAP",new Fields{{"GUI_FOLDER",afap[1]},{"GUI_REVISION",afap[8]},{"GUI_OPTIONS","false,true,false,false,1"}});
            var hint=await gui.RefreshInstalled("Options_AFAP");
            gui.Show(3);Shot(gui,"disabled-afap");
            Assert(gui.draft.Get("MIKO_AFAP")=="0"&&gui.draft.Get("MIKO_AFAP_FOLDER")==""&&hint.Contains("turned off"),"disabled AFAP clears explicit selection with a reason");
            Assert(Children<ComboBox>(area).First().Items.Count==2,"disabled AFAP cannot be selected");
            await gui.BuildReview();await gui.Save();
            Assert(!File.ReadAllText(path).Contains("AFAPAgent.jar"),"review and apply succeed after disabling AFAP");
        }
        bool rejected=false;
        try{await Engine.Run(root,"Import_AFAP",new Fields{{"GUI_ARCHIVE",Path.Combine(root,"starsector.exe")}});}
        catch(IOException){rejected=true;}
        Assert(rejected && !Directory.Exists(Path.Combine(root,".configure_me.lock")),"invalid ZIP rejected and lock released");
        var noJava=Path.Combine(output,"No Java");
        Directory.CreateDirectory(Path.Combine(noJava,"starsector-core"));
        if(!File.Exists(Path.Combine(noJava,"starsector.exe")))File.WriteAllBytes(Path.Combine(noJava,"starsector.exe"),new byte[0]);
        Assert(new FileInfo(Path.Combine(noJava,"starsector.exe")).Length==0,"isolated empty fixture");
        Package.Install(noJava,Package.Changes(noJava));
        await gui.LoadGame(noJava,"");
        Shot(gui,"empty");
        Assert(gui.draft.Get("MIKO_LOGGING")=="Full"&&gui.draft.Get("MIKO_BACKGROUND")==""&&gui.draft.Get("MIKO_INITIAL_MIB")=="","switching to a fresh game clears the previous draft");
        Assert(gui.scan.Java.Count==0 && gui.draft.Get("MIKO_JAVA")=="","missing runtime detected");
        try{gui.Prepare();throw new Exception("Should require Java");}catch(IOException){Log("PASS missing Java blocked");}
    }
    [STAThread]static void Main(){
        if(Mikohime.PrintLaunchOptions())return;
        if(Path.GetFileName(Package.Exe)=="java.exe"){
            if(Path.GetFileName(Environment.CurrentDirectory)=="starsector-core"&&
                Path.GetFileName(Path.GetDirectoryName(Environment.CurrentDirectory)).StartsWith("Vanilla "))
                File.WriteAllText("vanilla.txt",String.Join(" ",Environment.GetCommandLineArgs().Skip(1)));
            return;
        }
        // The --dds fixture launches a copy of this test binary in place of the real utility.
        if(Path.GetFileName(Package.Exe)=="DDSCreator.exe"){
            if(Environment.GetCommandLineArgs().Length==1){
                var file=Path.Combine(Package.Home,"probe.txt");
                File.WriteAllText(file+".tmp",Environment.CurrentDirectory);
                File.Move(file+".tmp",file);
            }
            return;
        }
        try{
            File.WriteAllText(Path.Combine(output,"test.log"),"");
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Startup+=async(s,e)=>{
                try{await Test();Log("DONE");app.Shutdown(0);}
                catch(Exception ex){Log(ex.ToString());app.Shutdown(1);}
            };
            Environment.ExitCode=app.Run();
        }catch(Exception ex){Log(ex.ToString());Environment.ExitCode=1;}
    }
}
