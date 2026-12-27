using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

internal partial class Mikohime {
    // Only these options can enter a launcher or benchmark. The draft keeps
    // the value separately so unchecking a row doesn't erase an edit.
    sealed class JvmFlag {
        internal readonly string Name,Help,Example,Group;
        internal readonly int Min,Max;
        internal bool Numeric {get{return Example!="+"&&Example!="-";}}
        internal bool ShenOnly {get{return Name.StartsWith("Shenandoah",StringComparison.Ordinal);}}
        internal string Key {get{return "FLAG_"+Name;}}
        internal string ValueKey {get{return Key+"_VALUE";}}
        internal JvmFlag(string name,string help,string example="+",string group="Compiler",int min=0,int max=Int32.MaxValue){
            Name=name;Help=help;Example=example;Group=group;Min=min;Max=max;
        }
        internal string Value(Fields fields){
            string value;
            return fields.TryGetValue("MIKO_"+ValueKey,out value)?value:Example;
        }
        internal string Argument(string value){
            if(!Numeric)return value=="+"||value=="-"?"-XX:"+value+Name:null;
            int n;
            if(value.Length>10||value.Any(c=>c<'0'||c>'9')||
                !Int32.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out n)||n<Min||n>Max)return null;
            return "-XX:"+Name+"="+n.ToString(CultureInfo.InvariantCulture);
        }
        internal string Invalid {get{return Numeric?"Enter a whole number from "+Min+" to "+Max+".":"Choose On or Off.";}}
        internal string Read(string arg){
            string prefix="-XX:"+Name+"=";
            if(Numeric)return arg.StartsWith(prefix,StringComparison.Ordinal)?arg.Substring(prefix.Length):null;
            return arg=="-XX:+"+Name?"+":arg=="-XX:-"+Name?"-":null;
        }
    }
    const string gcGroup="Advanced garbage collection",experimentalGroup="Experimental options";
    static readonly JvmFlag[] jvmFlags={
        new JvmFlag("FreqInlineSize","Inline hot methods up to this many bytecode bytes. Higher limits can grow compiled code.","500"),
        new JvmFlag("MaxInlineSize","Inline other methods up to this bytecode size. Larger limits cost compiler time.","35"),
        new JvmFlag("MaxInlineLevel","Limit nested inlining. Deeper chains can increase compilation time.","15"),
        new JvmFlag("DoEscapeAnalysis","Find objects that stay local. Turning this off can increase allocations."),
        new JvmFlag("UseSuperWord","Combine loop operations into vector instructions. Gains depend on the CPU."),
        new JvmFlag("UseLoopPredicate","Move eligible checks outside loops. Extra checks up front can cost time in short loops."),
        new JvmFlag("EliminateAllocationArraySizeLimit","Allow the compiler to replace local arrays up to this many elements. Higher limits cost compiler time.","128"),
        new JvmFlag("MaxRecursiveInlineLevel","Inline recursive calls up to this depth. Deep inlining can bloat compiled code.","2"),
        new JvmFlag("LoopUnrollLimit","Allow larger loops to unroll. A higher compiler node limit can increase code size.","120"),
        new JvmFlag("TypeProfileWidth","Track more receiver types at each call site. Wider profiles take more memory.","3"),
        new JvmFlag("InlineSmallCode","Raise the compiled method size limit for inlining, in bytes. Higher limits use more code cache.","3000"),
        new JvmFlag("ConcGCThreads","Background collection workers. Too few may fall behind allocations.","1",gcGroup,1,256),
        new JvmFlag("ParallelGCThreads","Workers for parallel collection tasks. Too few can lengthen pauses.","3",gcGroup,1,256),
        new JvmFlag("DisableExplicitGC","Ignore requests such as System.gc(). This may delay native buffer cleanup.","+",gcGroup),
        new JvmFlag("ShenandoahGuaranteedGCInterval","Periodic collection interval in milliseconds. Zero removes the periodic trigger.","0",gcGroup),
        new JvmFlag("ShenandoahInitFreeThreshold","Free heap percentage that triggers early learning cycles. Higher values can collect sooner.","70",gcGroup,0,100),
        new JvmFlag("ShenandoahMinFreeThreshold","Free heap percentage that triggers collection under pressure. Low values leave less headroom.","10",gcGroup,0,100),
        new JvmFlag("ZeroTLAB","Clear new thread allocation buffers up front. This can add memory traffic.","+",experimentalGroup),
        new JvmFlag("DontCompileHugeMethods","Turn off to allow very large methods to compile. This can slow startup and use more memory.","-",experimentalGroup),
        new JvmFlag("ForceTimeHighResolution","Request high resolution Windows timing. This can increase power use.","+",experimentalGroup)
    };
    bool Inactive(JvmFlag option){
        return option.ShenOnly&&ActiveCollector!="shenandoah"||option.Name=="ConcGCThreads"&&Tx("LOW_CORE")=="1";
    }
    string PresetFlag(JvmFlag option){
        if(compatibility||Tx("JAVA_VERSION")!="27")return null;
        if(option.Name=="ZeroTLAB"||option.Name=="DisableExplicitGC")return "+";
        return option.Name=="ShenandoahGuaranteedGCInterval"?"0":null;
    }
    string JvmOverrides(out string error){
        var flags=new List<string>();
        int concurrent=0,parallel=0;
        error="";
        foreach(var option in jvmFlags){
            if(Tx(option.Key)!="1"||Inactive(option))continue;
            string arg=option.Argument(option.Value(draft));
            if(arg==null){
                error="Check "+option.Name+" in Performance. "+option.Invalid;
                return "";
            }
            flags.Add(arg);
            if(option.Name=="ConcGCThreads")concurrent=Int32.Parse(option.Value(draft),CultureInfo.InvariantCulture);
            if(option.Name=="ParallelGCThreads")parallel=Int32.Parse(option.Value(draft),CultureInfo.InvariantCulture);
        }
        if(parallel>0&&concurrent>parallel){
            error="Concurrent GC threads cannot exceed parallel GC threads.";
            return "";
        }
        return String.Join(" ",flags);
    }
    void RestoreJvmFlags(SavedConfig saved){
        var args=saved.Options.TakeWhile(s=>s!="com.fs.starfarer.StarfarerLauncher").ToArray();
        foreach(var option in jvmFlags){
            string arg=args.LastOrDefault(s=>option.Read(s)!=null);
            if(arg==null)continue;
            string value=option.Read(arg);
            if(option.Name=="ConcGCThreads"&&Tx("LOW_CORE")=="1")continue;
            if(PresetFlag(option)==value&&!saved.Info.Get("JVM flags").Split(' ').Contains(arg))continue;
            if(option.Argument(value)==null){
                saved.Notes.Add("Check "+option.Name+" in Performance. Its saved value could not be loaded.");
                continue;
            }
            Set(option.Key,"1");Set(option.ValueKey,value);
        }
    }
    void CollectorChoice(Panel box,string[] keys,string[] labels){
        Select(box,labels,Array.IndexOf(keys,Tx(gcKey)),i=>{Set(gcKey,keys[i]);Show(2,true);});
    }
    void ClearJvmFlags(){
        foreach(var option in jvmFlags){
            draft.Remove("MIKO_"+option.Key);
            draft.Remove("MIKO_"+option.ValueKey);
        }
        proof="";notice="";
    }
    static string DisplayFlag(string value){
        return value=="+"||value=="true"?"On":value=="-"||value=="false"?"Off":value;
    }
    // Query a clean, local JVM with the selected collector. Never evaluate saved arguments.
    internal Task flagReady=Task.CompletedTask;
    string probeKey;
    Task<Fields> pendingFlags;
    static Fields ReadDefaults(string java,string collector,bool unlock){
        var result=new Fields();
        string output=PerfProbe.Defaults(java,collector,unlock);
        foreach(Match m in Regex.Matches(output,@"(?m)^[ \t]*\w+[ \t]+(\w+)[ \t]+:?=[ \t]+(\S+)[ \t]+\{")){
            result[m.Groups[1].Value]=m.Groups[2].Value;
        }
        return result;
    }
    async Task DescribeJvmFlags(List<Action<Fields>> updates,TextBlock status){
        string java=PerfRuntime(),collector=ActiveCollector;
        if(java==null){
            status.Text="Select a scanned Java runtime to see supported flags and defaults.";
            return;
        }
        try{
            bool unlock=!compatibility||collector=="shenandoah";
            string key=java+"|"+System.IO.File.GetLastWriteTimeUtc(java).Ticks+"|"+collector+"|"+unlock;
            if(probeKey!=key||pendingFlags==null||pendingFlags.IsFaulted){
                probeKey=key;
                pendingFlags=Task.Run(()=>ReadDefaults(java,collector,unlock));
            }
            var values=await pendingFlags;
            if(values.Count==0)throw new System.IO.IOException("The VM did not list its flags.");
            status.Text="Java "+Tx("JAVA_VERSION")+"   /   "+PerfProbe.Label(collector)+"   •   Defaults from a small test JVM. Automatic values can vary with heap size.";
            foreach(var update in updates)update(values);
        }catch(Exception ex){
            status.Text="Defaults unavailable. Review will check your settings. "+ex.Message;
            status.Foreground=amber;
        }
    }
    void JvmFlagControls(){
        var intro=Card("JVM flags   /   Test build","Check a flag to override its value. Unchecked flags follow the current profile. Try one change at a time.");
        var status=Text(intro,"Checking the selected Java runtime…",13,mint,false,7);
        var buttons=Row(intro);
        Btn(buttons,"Compare JVM flags",()=>{perfKind=FlagComparison;Show(PerfPage);});
        Btn(buttons,"Reset JVM flags to defaults",()=>{ClearJvmFlags();Show(2,true);});
        var updates=new List<Action<Fields>>();
        string group="";
        StackPanel box=null;
        foreach(var option in jvmFlags){
            if(option.ShenOnly&&ActiveCollector!="shenandoah")continue;
            if(group!=option.Group){
                group=option.Group;
                box=Card(group=="Compiler"?"Compiler   /   Advanced":group,group==gcGroup?"Leave worker counts unchecked for automatic sizing. Low-core mode sets one concurrent worker.":
                    group==experimentalGroup?"These switches can increase resource use. Test them before applying.":"");
                if(group=="Compiler")Text(box,"Leave these settings unchanged unless you understand what each flag does.",14,amber,false,5);
            }
            bool inactive=Inactive(option);
            var row=new Grid{Margin=new Thickness(0,10,0,0)};
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(122)});
            var label=new StackPanel{Margin=new Thickness(0,0,12,0)};
            var field=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            Grid.SetColumn(field,1);
            row.Children.Add(label);row.Children.Add(field);box.Children.Add(row);
            Action refresh=null;
            bool supported=true;
            var check=Switch(label,option.Name,Tx(option.Key)=="1",on=>{Set(option.Key,on?"1":"0");refresh();},!inactive);
            check.Margin=new Thickness(0);
            AutomationProperties.SetName(check,"Override "+option.Name);
            var help=Text(label,option.Help,13);
            string preset=PresetFlag(option);
            string detail=(preset==null?"":"Preset "+DisplayFlag(preset)+"    •    ")+"Trial "+DisplayFlag(option.Example);
            var info=Text(label,inactive?"Managed by Low-core mode":detail,12,inactive?amber:mint,false,3);
            Action<string> edit=value=>{Set(option.ValueKey,value);refresh();};
            Control input;
            if(option.Numeric){
                var number=Entry(field,option.Value(draft),edit);
                // Validate the entire paste instead of truncating it to a different number.
                number.MaxLength=0;
                check.Click+=(s,e)=>{if(number.IsEnabled){number.Focus();number.SelectAll();}};
                input=number;
            }else input=Select(field,new[]{"On","Off"},option.Value(draft)=="+"?0:1,i=>edit(i==0?"+":"-"));
            input.Margin=new Thickness(0);
            AutomationProperties.SetName(input,option.Name+" value");
            refresh=()=>{
                bool on=check.IsChecked==true;
                check.IsEnabled=!inactive&&(supported||on);
                input.IsEnabled=on&&!inactive&&supported;
                input.Opacity=input.IsEnabled?1:0.55;
                string arg=on?option.Argument(option.Value(draft)):"";
                ((TextBlock)check.Content).Text=String.IsNullOrEmpty(arg)?option.Name:arg;
                help.Text=arg==null?option.Invalid:option.Help;
                help.Foreground=arg==null?amber:soft;
            };
            updates.Add(values=>{
                supported=values.ContainsKey(option.Name);
                info.Text=(supported?"JVM default "+DisplayFlag(values[option.Name]):"Unavailable on this JVM")+
                    "    •    "+(inactive?"Low-core mode uses 1":detail);
                info.Foreground=supported&&!inactive?mint:amber;
                refresh();
            });
            refresh();
        }
        flagReady=DescribeJvmFlags(updates,status);
    }
}
