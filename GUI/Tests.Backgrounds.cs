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
internal partial class GuiTests {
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
}
