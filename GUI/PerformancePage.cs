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
}
