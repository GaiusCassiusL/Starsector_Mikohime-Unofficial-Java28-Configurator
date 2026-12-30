using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

// Load the shipping WPF image without showing a window or triggering its internet prompt.
// Each invocation starts a new process. Every pass opens the same copied local installation.
class Startup {
    [STAThread] static int Main(string[] args){
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        var game=Path.GetFullPath(args[1]);
        if(!game.StartsWith(Path.GetFullPath("build") + "\\",StringComparison.OrdinalIgnoreCase)
            ||new FileInfo(Path.Combine(game,"starsector.exe")).Length!=0)
            throw new IOException("Use an isolated game fixture under build.");
        var sw=Stopwatch.StartNew();
        var image=Assembly.LoadFile(Path.GetFullPath(args[0]));
        var ui=image.GetType("Mikohime");
        var package=image.GetType("Package");
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.Startup+=async(sender,e)=>{
            try{
                var controller=Activator.CreateInstance(ui,new object[]{Path.Combine(game,"test-preferences")});
                long shell=sw.ElapsedMilliseconds;
                var read=ui.GetMethod("ReadGame",BindingFlags.NonPublic|BindingFlags.Instance);
                // The first total includes window construction. Later totals reuse the process and measure a rescan.
                for(int i=0;i<3;i++){
                    if(i>0)sw.Restart();
                    long start=sw.ElapsedMilliseconds;
                    var diff=await Task.Run(()=>(System.Collections.IList)package.GetMethod("Changes").Invoke(null,new object[]{game}));
                    if(diff.Count!=0)throw new IOException("Unexpected package change: "+diff[0]);
                    long ready=sw.ElapsedMilliseconds;
                    var scan=(Task)read.Invoke(controller,new object[]{game,""});
                    await scan;
                    long finish=sw.ElapsedMilliseconds;
                    object result=scan.GetType().GetProperty("Result").GetValue(scan,null);
                    ((Action<int>)result.GetType().GetField("Load").GetValue(result))(0);
                    long done=sw.ElapsedMilliseconds;
                    var data=(System.Collections.IDictionary)result.GetType().GetField("Data").GetValue(result);
                    if((string)data["JavaVersion"]!="28")throw new IOException("JDK detection failed.");
                    using(var process=Process.GetCurrentProcess()){
                        Console.WriteLine("{0},{1},{2},{3},{4},{5},{6},{7:F2},{8:F2},{9}",
                            image.GetName().Version,i+1,i==0?shell:0,ready-start,finish-ready,done-finish,done,
                            process.WorkingSet64/1048576.0,process.PrivateMemorySize64/1048576.0,data["RecommendedHeapMiB"]);
                    }
                }
                app.Shutdown(0);
            }catch(Exception ex){Console.Error.WriteLine(ex);app.Shutdown(1);}
        };
        return app.Run();
    }
}
