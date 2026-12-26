using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// Only benchmark arguments are passed to the VM. Never start Starsector, load
// mods or execute a user's argument file as part of a measurement.
internal static class PerfProbe {
    internal static readonly string[] Collectors={"g1","tuned","zgc","shenandoah"};
    internal static string Label(string key){
        switch(key){
            case "default":return "JDK default";
            case "g1":return "G1";
            case "tuned":return "Tuned G1";
            case "zgc":return "ZGC";
            case "shenandoah":return "Shenandoah";
            case "0":return "Standard";
            case "1":return "Low-core";
            default:throw new ArgumentException("Unknown performance profile.");
        }
    }
    internal sealed class Sample {
        internal double Rate,P99,Worst,Pause;
    }
    internal sealed class Result {
        internal readonly string Key;
        internal readonly List<Sample> Runs=new List<Sample>();
        internal string Error;
        internal Result(string key){Key=key;}
        // Only full sets of one or three runs have a score.
        internal double Median(Func<Sample,double> metric){
            var values=Runs.Select(metric).OrderBy(n=>n).ToArray();
            return values.Any(Double.IsNaN)?Double.NaN:values[values.Length/2];
        }
    }
    internal static string Arguments(string version,string collector,bool lowCore,bool oldCpu,bool compatibility=false){
        int major;
        if(!Int32.TryParse(version,out major)||major<17||major.ToString()!=version)throw new IOException("Select Java 17 or newer.");
        string flags="-Xms256m -Xmx512m";
        if(!compatibility&&(major==17||major==27||major==28)){
            flags+=" -XX:+UnlockExperimentalVMOptions";
            if(major!=17)flags+=" -XX:+UseCompactObjectHeaders";
            if(major!=27)flags+=" -XX:+UseStringDeduplication";
        }
        switch(collector){
            case "default":break;
            case "tuned":flags+=" -XX:+UseG1GC -XX:+ExplicitGCInvokesConcurrent -XX:MaxGCPauseMillis=20";break;
            case "g1":flags+=" -XX:+UseG1GC";break;
            case "zgc":flags+=" -XX:+UseZGC";break;
            case "shenandoah":flags+=" -XX:+UseShenandoahGC";break;
            default:throw new IOException("Select a supported collector.");
        }
        if(lowCore)flags+=" -XX:ConcGCThreads=1"+(oldCpu?" -XX:UseAVX=0":"");
        return flags+" -Xlog:gc=info,gc+phases=info:stdout:uptime,level,tags -cp . MikoPerf "+version;
    }
    internal static Sample Parse(string output){
        int begin=output.IndexOf("MIKO_BEGIN",StringComparison.Ordinal);
        int end=output.IndexOf("MIKO_END",StringComparison.Ordinal);
        var result=Regex.Match(output,@"(?m)^MIKO_RESULT (\d+) (\d+) (\d+) (\d+)\r?$");
        if(begin<0||end<=begin||!result.Success||result.Index<end)
            throw new IOException("Incomplete result. Try again with fewer programs running.");
        var data=result.Groups.Cast<Group>().Skip(1).Select(g=>Int64.Parse(g.Value,CultureInfo.InvariantCulture)).ToArray();
        if(data[0]<100||data[1]<=0||data[2]<=0||data[3]<data[2])throw new IOException("Invalid benchmark timing.");
        // G1 and Shenandoah report pauses under gc. ZGC reports gc,phases.
        // Keep unrecognized formats unavailable instead of reporting zero.
        double peak=Double.NaN;
        foreach(Match m in Regex.Matches(output.Substring(begin,end-begin),
            @"(?m)GC\(\d+\) [^\r\n]*?\bPause [^\r\n]*? ([0-9]+(?:[.,][0-9]+)?)ms\r?$")){
            double pause=Double.Parse(m.Groups[1].Value.Replace(',','.'),CultureInfo.InvariantCulture);
            if(Double.IsNaN(peak)||pause>peak)peak=pause;
        }
        return new Sample{Rate=data[0]*1e9/data[1],P99=data[2]/1e6,Worst=data[3]/1e6,Pause=peak};
    }
    internal static Sample Measure(string java,string arguments,CancellationToken stop){
        return Parse(Execute(java,"MikoPerf",arguments,30,stop));
    }
    internal static string[] ReadRecording(string java,string path,CancellationToken stop){
        if(!Package.LocalPath(path)||!String.Equals(Path.GetExtension(path),".jfr",StringComparison.OrdinalIgnoreCase)
            ||!File.Exists(path)||path.Contains("\""))
            throw new IOException("Select a local .jfr file.");
        string output=Execute(java,"MikoRecording","-Xmx512m -cp . MikoRecording \""+path+"\"",90,stop);
        var line=output.Split('\n').FirstOrDefault(l=>l.StartsWith("MIKO_JFR|",StringComparison.Ordinal));
        if(line==null||line.Split('|').Length!=9)throw new IOException("Recording could not be read.");
        return line.TrimEnd().Split('|');
    }
    static string Execute(string java,string probe,string arguments,int timeout,CancellationToken stop){
        stop.ThrowIfCancellationRequested();
        string root=Path.GetTempPath();
        if(!Package.LocalPath(root))throw new IOException("Choose a local Windows temporary folder for the test.");
        string dir=Path.Combine(root,"Mikohime-Perf-"+Guid.NewGuid().ToString("N"));
        string file=Path.Combine(dir,probe+".class");
        Directory.CreateDirectory(dir);
        try{
            using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream(probe))
            using(var target=new FileStream(file,FileMode.CreateNew,FileAccess.Write))source.CopyTo(target);
            var info=new ProcessStartInfo(java,arguments){
                WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=System.Text.Encoding.UTF8
            };
            foreach(string key in new[]{"CLASSPATH","JAVA_TOOL_OPTIONS","_JAVA_OPTIONS","JDK_JAVA_OPTIONS"})
                info.EnvironmentVariables.Remove(key);
            using(var proc=Process.Start(info)){
                var stdout=proc.StandardOutput.ReadToEndAsync();
                var stderr=proc.StandardError.ReadToEndAsync();
                var clock=Stopwatch.StartNew();
                while(!proc.WaitForExit(100)){
                    if(!stop.IsCancellationRequested&&clock.Elapsed.TotalSeconds<timeout)continue;
                    try{proc.Kill();}catch(InvalidOperationException){}
                    proc.WaitForExit();
                    stop.ThrowIfCancellationRequested();
                    throw new IOException("Java timed out after "+timeout+" seconds.");
                }
                stop.ThrowIfCancellationRequested();
                var output=stdout.GetAwaiter().GetResult();
                var errors=stderr.GetAwaiter().GetResult();
                if(proc.ExitCode!=0){
                    if(probe=="MikoRecording"){
                        if(errors.Contains("NoClassDefFoundError"))throw new IOException("Select a JDK with Flight Recorder support.");
                        throw new IOException("Could not read this recording. Exit the game normally and choose a complete .jfr file.");
                    }
                    var reason=(errors+"\n"+output).Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)
                        .FirstOrDefault(line=>!line.StartsWith("[")&&!line.StartsWith("\tat "));
                    throw new IOException(reason==null?"Java could not run this profile.":reason.Substring(0,Math.Min(180,reason.Length)));
                }
                return output;
            }
        }finally{
            // Remove only the probe we created. Leave any JVM crash report intact.
            try{File.Delete(file);Directory.Delete(dir);}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}

internal partial class Mikohime {
    // Test preferences and measurements are window-local. Nothing is added to
    // the launcher draft until the user explicitly selects a measured result.
    readonly HashSet<string> perfCollectors=new HashSet<string>(PerfProbe.Collectors){"default"};
    int perfKind;
    bool perfRepeat;
    string perfContext="",perfMessage="",perfPicked="";
    internal List<PerfProbe.Result> perfResults=new List<PerfProbe.Result>();
    internal Task perfReady=Task.CompletedTask;
    bool ComparingCpu {get{return !canChooseGc||perfKind==1;}}
    string ActiveCollector {get{return canChooseGc?Tx(gcKey):Tx("JAVA_VERSION")=="27"?"shenandoah":"g1";}}
    IEnumerable<string> CollectorChoices {get{return compatibility?new[]{"default"}.Concat(PerfProbe.Collectors):PerfProbe.Collectors;}}
    string[] PerfKeys(){
        return ComparingCpu?new[]{"0","1"}:CollectorChoices.Where(perfCollectors.Contains).ToArray();
    }
    string PerfContext(){
        // A change to the option being compared only moves the "In draft" label.
        return String.Join("|",game,Tx("JAVA"),Tx("JAVA_VERSION"),gcKey,ComparingCpu?"cpu":"gc",
            ComparingCpu?ActiveCollector:Tx("LOW_CORE"),Tx("OLD_CPU"),perfRepeat?"3":"1",String.Join(",",PerfKeys()));
    }
    string PerfRuntime(){
        string folder=Tx("JAVA"),version=Tx("JAVA_VERSION");
        if(demo||!KnownJava(folder)||!Package.LocalPath(game)||!Package.Game(game)||
            !scan.Java.Any(j=>j.Length>=3&&j[1]==folder&&j[2]==version))return null;
        return Engine.JavaFiles(game,folder)?Path.Combine(game,folder,"bin","java.exe"):null;
    }
    void PerfTest(){
        Header("Perf Test","Compare Java settings on this PC.");
        bool recording=canChooseGc&&perfKind==2;
        string context=PerfContext();
        if(!recording&&perfContext!=context){
            perfResults.Clear();perfMessage="";perfPicked="";perfContext=context;
        }
        bool cpu=ComparingCpu;
        var box=Card(recording?"Compare recordings":"Test settings");
        string runtime=Tx("JAVA")==""?"No Java selected":"Java "+Tx("JAVA_VERSION")+"   /   "+Tx("JAVA");
        Text(box,(demo?"Preview":runtime)+(recording?"    •    Local files only":"    •    512 MiB test heap    •    Runs locally"),13,mint,true,4);
        var selectors=new Grid();
        selectors.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(5,GridUnitType.Star)});
        selectors.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(4,GridUnitType.Star)});
        var left=new StackPanel{Margin=new Thickness(0,0,10,0)};
        var right=new StackPanel();Grid.SetColumn(right,1);
        selectors.Children.Add(left);selectors.Children.Add(right);box.Children.Add(selectors);
        var kind=Select(left,new[]{"Garbage collectors","CPU modes","Game recordings"},canChooseGc?perfKind:1,i=>{perfKind=i;perfMessage="";Show(PerfPage);},canChooseGc);
        System.Windows.Automation.AutomationProperties.SetName(kind,"Compare");
        bool ready=PerfRuntime()!=null;
        if(recording){RecordingPage(box,right,ready);return;}
        var length=Select(right,new[]{"Quick   /   1 pass","Repeat   /   3 passes"},perfRepeat?1:0,i=>{perfRepeat=i==1;Show(PerfPage);});
        System.Windows.Automation.AutomationProperties.SetName(length,"Test length");
        if(!cpu){
            var row=Row(box);
            foreach(var key in CollectorChoices){
                string id=key;
                Switch(row,PerfProbe.Label(key),perfCollectors.Contains(key),on=>{
                    if(on)perfCollectors.Add(id);else perfCollectors.Remove(id);
                    Show(PerfPage,true);
                }).Margin=new Thickness(0,4,20,4);
            }
        }else{
            Text(box,"Standard vs low-core mode with "+PerfProbe.Label(ActiveCollector)+"."+
                (Tx("OLD_CPU")=="1"?" Low-core also disables AVX.":"")+
                (canChooseGc?"":" Enable the compatibility profile in Java & memory to compare collectors."),13,soft,false,9);
        }
        int count=PerfKeys().Length;
        string hint=demo?"Choose a game to run a test.":!ready?"Select a local Java runtime in Java & memory.":
            count<2?"Select at least two collectors.":"About "+(count*(perfRepeat?15:5))+" seconds. Close busy apps for consistent results.";
        Text(box,hint,13,ready&&count>=2?soft:amber,false,7);
        if(perfMessage!="")Text(box,perfMessage,13,amber,false,7);
        if(perfResults.Count>0)PerfTable();
        else{
            box=Card("What the test measures","A small Java simulation runs the same CPU and memory workload for each option after a warm-up. It measures throughput, slow steps and garbage collection pauses.");
            Text(box,"The test leaves Starsector and mods unloaded. Actual frame rates depend on your game. Confirm your choice with a game recording.",13,soft,false,9);
            if(canChooseGc)Btn(Row(box),"Compare recordings",()=>{perfKind=2;Show(PerfPage);});
        }
        if(demo)Footer("Preview only","Choose game",Choose);
        else if(!ready)Footer("A scanned Java runtime is required.","Java & memory",()=>Show(1));
        else{
            Action run=()=>{perfReady=RunPerf();};
            if(perfPicked!=""&&perfPicked==Tx(cpu?"LOW_CORE":gcKey))
                Footer(PerfProbe.Label(perfPicked)+" selected in draft.","Review and Apply Settings",Review,"Run again",run);
            else Footer("Synthetic test only. Saved settings stay unchanged.",perfResults.Count==0?"Run test":"Run again",
                run,"Performance",()=>Show(2));
            primary.IsEnabled=count>=2;
        }
    }
    async Task RunPerf(){
        if(busy||demo)return;
        var java=PerfRuntime();
        if(java==null||PerfContext()!=perfContext){Show(PerfPage);return;}
        bool cpu=ComparingCpu;
        var rows=PerfKeys().Select(key=>new PerfProbe.Result(key)).ToList();
        if(rows.Count<2)return;
        int passes=perfRepeat?3:1;
        await PerfWork(async (stop,progress,detail)=>{
            for(int pass=0;pass<passes;pass++){
                for(int i=0;i<rows.Count;i++){
                    // Rotate starting position to spread ordering effects.
                    var row=rows[(pass+i)%rows.Count];
                    int index=pass*rows.Count+i;
                    progress.Value=progress.Maximum*index/(rows.Count*passes);
                    if(row.Error!=null)continue;
                    stop.ThrowIfCancellationRequested();
                    detail.Text=PerfProbe.Label(row.Key)+"    /    Pass "+(pass+1)+" of "+passes+
                        "\nTest "+(index+1)+" of "+(rows.Count*passes)+"    •    Warming up and measuring";
                    string flags=PerfProbe.Arguments(Tx("JAVA_VERSION"),cpu?ActiveCollector:row.Key,
                        (cpu?row.Key:Tx("LOW_CORE"))=="1",Tx("OLD_CPU")=="1",compatibility);
                    try{row.Runs.Add(await Task.Run(()=>PerfProbe.Measure(java,flags,stop)));}
                    catch(IOException ex){row.Error=ex.Message;}
                }
            }
            stop.ThrowIfCancellationRequested();
            perfResults=rows;perfPicked="";
        });
    }
    async Task PerfWork(Func<CancellationToken,ProgressBar,TextBlock,Task> run){
        await Work("Perf Test","Starting Java…",async()=>{
            var cancel=Find<Button>("Cancel");
            var progress=Find<ProgressBar>("Progress");
            var detail=Find<TextBlock>("BusyDetail");
            using(var stop=new CancellationTokenSource()){
                RoutedEventHandler request=(s,e)=>{cancel.IsEnabled=false;detail.Text="Stopping the test…";stop.Cancel();};
                var original=cancel.Content;
                cancel.Visibility=Visibility.Visible;cancel.IsEnabled=true;cancel.Content="Cancel test";
                cancel.Click+=request;
                progress.IsIndeterminate=false;progress.Value=0;
                perfMessage="";
                try{
                    await run(stop.Token,progress,detail);
                }catch(OperationCanceledException){
                    perfMessage="Cancelled. Any previous results are unchanged.";
                }finally{
                    cancel.Click-=request;cancel.Content=original;cancel.IsEnabled=true;
                    progress.Value=0;progress.IsIndeterminate=true;
                }
            }
        });
        Show(PerfPage);
    }
    readonly List<KeyValuePair<string,string[]>> recordings=new List<KeyValuePair<string,string[]>>();
    string recordingContext="";
    void RecordingPage(Panel settings,Panel links,bool ready){
        string context=game+"|"+Tx("JAVA");
        if(recordingContext!=context){
            recordings.Clear();recordingContext=context;
        }
        var buttons=Row(links);
        Btn(buttons,"Logging",()=>Show(5));
        Btn(buttons,"Diagnostics",()=>Show(8));
        Text(settings,modern?"Enable Java Flight Recorder in Logging and apply. Play the same scenario with each setting and exit normally. Select the resulting .jfr files from starsector-core together.":"Select existing .jfr files with a JDK that includes Flight Recorder. To record Mikohime frame events, use the Java 28 preset and enable recording in Logging.",13,soft,false,7);
        if(perfMessage!="")Text(settings,perfMessage,13,amber,false,6);
        var box=Card("Starsector sessions");
        if(recordings.Count==0)Text(box,"Choose up to eight local recordings. Compare similar sessions with the same mods and look for lower frame times and shorter pauses.",14,soft,false,6);
        foreach(var pair in recordings){
            var data=pair.Value;
            Text(box,pair.Key,14,mint,true,10);
            if(data.Length==1){Text(box,data[0],13,amber,false,3);continue;}
            Text(box,data[1]+"    /    To title   "+data[2]+"    /    Peak GC pause   "+data[3],14,ivory,true,4);
            Text(box,"P99 frame time     Combat   "+data[4]+"    /    Campaign   "+data[5]+"    /    Other CPU   "+data[6],13,soft,false,4);
            string issues=String.Join("   •   ",data.Skip(7).Where(s=>s!=""));
            if(issues!="")Text(box,issues,13,amber,false,3);
        }
        Text(box,"Compare title times only when the timing markers match. Frame times require 100 unpaused samples per phase. A dash means missing data. CPU and GC cover the full recording.",13,soft,false,10);
        if(demo)Footer("Preview only","Choose game",Choose);
        else if(!ready)Footer("Select a local Java runtime.","Java & memory",()=>Show(1));
        else Footer("Recordings are read locally and left unchanged.","Choose recordings",PickRecordings,"Clear",recordings.Count==0?(Action)null:()=>{recordings.Clear();perfMessage="";Show(PerfPage);});
    }
    void PickRecordings(){
        var dialog=new Microsoft.Win32.OpenFileDialog{Multiselect=true,Filter="Flight Recorder|*.jfr",InitialDirectory=Path.Combine(game,"starsector-core")};
        if(dialog.ShowDialog(w)==true)perfReady=CompareRecordings(dialog.FileNames);
    }
    internal async Task CompareRecordings(string[] paths){
        if(busy||demo||!canChooseGc)return;
        var java=PerfRuntime();
        if(java==null){Show(PerfPage);return;}
        if(paths.Length>8||paths.Length==0){perfMessage="Select between one and eight recordings.";Show(PerfPage);return;}
        await PerfWork(async (stop,progress,detail)=>{
            var results=new List<KeyValuePair<string,string[]>>();
            for(int i=0;i<paths.Length;i++){
                stop.ThrowIfCancellationRequested();
                var path=paths[i];
                string name=Path.GetFileName(path);
                detail.Text="Reading "+(i+1)+" of "+paths.Length+"    /    "+name;
                progress.Value=progress.Maximum*i/paths.Length;
                string[] values;
                try{values=await Task.Run(()=>PerfProbe.ReadRecording(java,path,stop));}
                catch(IOException ex){values=new[]{ex.Message};}
                results.Add(new KeyValuePair<string,string[]>(name,values));
            }
            stop.ThrowIfCancellationRequested();
            recordings.Clear();recordings.AddRange(results);
        });
    }
    static string Millis(double value){
        return Double.IsNaN(value)?"—":value.ToString("0.000");
    }
    void PerfTable(){
        var completed=perfResults.Where(r=>r.Error==null).ToArray();
        var card=Card(perfRepeat?"Results   /   Median of three passes":"Results   /   Single pass");
        if(completed.Length>=2){
            var rate=completed.OrderByDescending(r=>r.Median(s=>s.Rate)).First();
            var p99=completed.OrderBy(r=>r.Median(s=>s.P99)).First();
            Text(card,"Highest throughput    "+PerfProbe.Label(rate.Key)+"      •      Lowest p99    "+PerfProbe.Label(p99.Key),14,mint,true,5);
        }else Text(card,"At least two profiles must finish to compare results.",13,amber,false,5);
        var grid=new Grid{Margin=new Thickness(0,10,0,0)};
        foreach(double width in new[]{1.3,1,1,1.15})
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(width,GridUnitType.Star)});
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        card.Children.Add(grid);
        Action<int,int,FrameworkElement> place=(r,c,element)=>{
            element.VerticalAlignment=VerticalAlignment.Center;
            Grid.SetRow(element,r);Grid.SetColumn(element,c);grid.Children.Add(element);
        };
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        string[] headers={"Profile","Steps/s ↑","P99 ms ↓","GC peak ms ↓"};
        for(int col=0;col<headers.Length;col++)
            place(0,col,new TextBlock{Text=headers[col],Foreground=soft,FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,3,5)});
        foreach(var result in perfResults){
            int row=grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            string profile=PerfProbe.Label(result.Key);
            place(row,0,new TextBlock{Text=profile,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,4,6)});
            if(result.Error!=null){
                var error=new TextBlock{Text="Skipped • "+result.Error,Foreground=amber,FontSize=12,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,5)};
                Grid.SetColumnSpan(error,4);place(row,1,error);
                continue;
            }
            place(row,1,new TextBlock{Text=result.Median(s=>s.Rate).ToString("N0")});
            place(row,2,new TextBlock{Text=Millis(result.Median(s=>s.P99)),ToolTip="Longest step   "+Millis(result.Median(s=>s.Worst))+" ms"});
            place(row,3,new TextBlock{Text=Millis(result.Median(s=>s.Pause))});
            string key=ComparingCpu?"LOW_CORE":gcKey;
            bool selected=Tx(key)==result.Key;
            var use=new Button{Content=selected?"In draft":"Use in draft",IsEnabled=!selected,FontSize=13,Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,2,0,2)};
            System.Windows.Automation.AutomationProperties.SetName(use,profile+" "+use.Content);
            use.Click+=(s,e)=>{
                if(perfContext!=PerfContext()||PerfRuntime()==null){Show(PerfPage);return;}
                Set(key,result.Key);perfPicked=result.Key;
                perfMessage="";
                Show(PerfPage,true);
            };
            place(row,4,use);
        }
        Text(card,"For smoother timing, look for a low P99 and short GC pauses. P99 is the time 99% of steps finished within. GC peak is the longest logged pause. A dash means no pause was measured.",13,soft,false,8);
        Text(card,"Higher steps/s means more work completed. Repeat close results. Use in draft changes one setting.",13,soft,false,6);
        if(canChooseGc)Btn(Row(card),"Compare recordings",()=>{perfKind=2;Show(PerfPage);});
    }
}
