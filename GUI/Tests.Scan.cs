using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

internal partial class GuiTests
{
    // Use the same inputs as the Java helper, including the exact boundary for low available RAM.
    static void TestHeapPolicy()
    {
        using (var reader = new StreamReader(typeof(GuiTests).Assembly.GetManifestResourceStream("HeapCases")))
        {
            reader.ReadLine();
            string line;
            int count = 0;
            while ((line = reader.ReadLine()) != null)
            {
                string[] c = line.Split('\t');
                var ids = Enumerable.Range(0, int.Parse(c[3])).Select(i => "\"mod" + i + "\"");
                var mods = new ModAssets("{\"enabledMods\":[" + string.Join(",", ids) + "]}");
                mods.Bytes = long.Parse(c[4]) << 20;
                var result = new Fields();
                Hardware.RecommendJava28(result, long.Parse(c[0]), long.Parse(c[1]), c[2], mods);
                Assert(result.Get("RecommendedHeapMiB") == c[5] && result.Get("AvailableHeapBudgetMiB") == c[6],
                    "shared Java 28 heap and warning budget " + line);
                count++;
            }

            Assert(count > 0, "heap policy cases loaded");
        }
    }

    static async Task TestNative()
    {
        TestHeapPolicy();
        string folder = Directory.CreateDirectory(Path.Combine(output, "Native-" + Guid.NewGuid().ToString("N"))).FullName;
        File.WriteAllText(Path.Combine(folder, "starsector.exe"), "");
        string core = Directory.CreateDirectory(Path.Combine(folder, "starsector-core")).FullName;
        string mods = Directory.CreateDirectory(Path.Combine(folder, "mods")).FullName;
        string dep = Directory.CreateDirectory(Path.Combine(mods, "Dependent")).FullName;
        File.WriteAllText(Path.Combine(mods, "enabled_mods.json"), "{\"enabledMods\":[\"dep\",\"dep\",\"missing\"]}");
        File.WriteAllText(Path.Combine(dep, "mod_info.json"), "{\"id\":\"dep\",\"dependencies\":[{\"id\":\"starsector_prepatcher\"},{\"id\":\"afap\"},{\"id\":\"VramOptimizer\"}]}");
        var cache = Directory.CreateDirectory(Path.Combine(dep, "cache")).FullName;
        File.WriteAllBytes(Path.Combine(cache, "generated"), new byte[1048576]);
        File.WriteAllBytes(Path.Combine(dep, "asset"), new byte[1048576]);
        File.WriteAllBytes(Path.Combine(dep, "mod.log.1"), new byte[1048576]);
        File.WriteAllText(Path.Combine(core, "miko-heap.log"), "4096M->2048M 3G->2G");
        string jdk = Environment.GetEnvironmentVariable("MIKO_JDK28");
        var args = new Fields
        {
            {
                "GUI_EXTRA",
                jdk
            },
            {
                "GUI_SELECTED",
                jdk
            }
        };
        var first = new Snapshot(await Engine.Run(folder, "scan", args));
        string renderer = Path.Combine(core, "fr.jar"), marker = Path.Combine(core, "fr.version.txt");
        FixtureJar(renderer, "1.0.10", "com.genir.renderer.agent.Agent");
        File.WriteAllText(marker, "v1.0.10-cyrrp-rc1\r\n");
        var qualified = new Snapshot(await Engine.Run(folder, "scan", args));
        Assert(qualified.Get("FastRenderingVersion") == "v1.0.10-cyrrp-rc1" &&
            ReleaseChecks.Compare(qualified.Get("FastRenderingVersion"), "1.0.10") == "Update", "renderer keeps a matching prerelease qualifier");
        foreach (string invalid in new[] { "v1.0.11-cyrrp-rc1", "v1.0.10-rc1|invalid" })
        {
            File.WriteAllText(marker, invalid);
            var mismatched = new Snapshot(await Engine.Run(folder, "scan", args));
            Assert(mismatched.Get("FastRenderingVersion") == "v1.0.10", "renderer ignores unrelated or malformed marker " + invalid);
        }

        File.Delete(renderer);
        File.Delete(marker);
        var brokenJar = Path.Combine(core, "fr-resource-cache-agent.jar");
        File.WriteAllText(brokenJar, "incomplete");
        var broken = new Snapshot(await Engine.Run(folder, "scan", args));
        Assert(!broken.Yes("ResourceCacheAvailable") && broken.Yes("ResourceCacheFilesPresent") && broken.Get("ResourceCacheRepair") == FixtureHash(brokenJar).ToUpperInvariant(), "broken cache excluded and fingerprinted for repair");
        File.Delete(brokenJar);
        FixtureJar(brokenJar, "0.6.1", "unrelated.Agent");
        Assert(!NativeScan.CacheAgent(brokenJar), "unrelated JAR cannot be enabled as FR Resource Cache");
        File.Delete(brokenJar);
        Assert(first.Java.Count == 1 && first.Get("JavaVersion") == "28", "native offline scan finds selected JDK without a CMD or helper script");
        Assert(!first.Yes("AFAPFilesPresent") && !first.Yes("PrepatcherFilesPresent") && !first.Yes("VramOptimizerFilesPresent"), "only the root ID counts as an installed component");
        Assert(first.Get("HeapEvidence").Contains("mods 2 matched 1, assets 1 MiB, demand 3136 MiB") && first.Get("HeapHistory").Contains("4096 MiB"), "native heap demand excludes caches and GC peaks and deduplicates IDs");
        var heapMods = new ModAssets("{\"enabledMods\":[\"example\"]}");
        var highFree = new Fields();
        var lowFree = new Fields();
        Hardware.RecommendJava28(highFree, 16384, 14336, "dedicated", heapMods);
        Hardware.RecommendJava28(lowFree, 16384, 1024, "dedicated", heapMods);
        Assert(highFree.Number("RecommendedHeapMiB") == 3328 && lowFree.Get("RecommendedHeapMiB") == highFree.Get("RecommendedHeapMiB") &&
            Mikohime.AvailableMemoryWarning(highFree, 3328) == "" && Mikohime.AvailableMemoryWarning(lowFree, 3328).Contains("1024 MiB"), "free RAM changes only the warning");
        heapMods.Bytes = 3072L << 20;
        Hardware.RecommendJava28(lowFree, 16384, 1024, "dedicated", heapMods);
        Assert(lowFree.Number("RecommendedHeapMiB") == 4352, "mod asset changes recalculate the baseline");
        Hardware.RecommendJava28(lowFree, 4096, 1024, "integrated", heapMods);
        Assert(lowFree.Number("RecommendedHeapMiB") == 1024, "small systems reserve space for integrated graphics");
        var hardware = Hardware.Session.Value;
        var log = Path.Combine(core, "miko-heap.log");
        File.WriteAllText(log + ".0", "[0.01s] Using G1\n1G->10M");
        File.SetLastWriteTimeUtc(log + ".0", DateTime.UtcNow.AddDays(-1));
        File.WriteAllText(log + ".1", "[0.02s] Using G1\n2G->10M");
        File.WriteAllText(log, "[0.01s] Using Shenandoah\n6G->1G");
        var history = new Snapshot(await Engine.Run(folder, "scan", args));
        Assert(history.Get("RecommendedHeapMiB") == first.Get("RecommendedHeapMiB") && history.Get("HeapHistory").Contains("3072 MiB across 3"), "recent session peaks are informational");
        File.WriteAllText(log, "[720s] GC(8) 8G->1G");
        Assert(Hardware.RecentPeaks(log).SequenceEqual(new long[] { 1024, 8192 }), "size rotation does not double count a session");
        File.Delete(log + ".0");
        File.Delete(log + ".1");
        File.WriteAllText(log, "");
        File.WriteAllBytes(Path.Combine(dep, "asset"), new byte[2097152]);
        var second = new Snapshot(await Engine.Run(folder, "scan", args));
        Assert(Object.ReferenceEquals(hardware, Hardware.Session.Value) && second.Get("HeapEvidence").Contains("assets 2 MiB") && second.Get("HeapHistory") == "" && second.Get("RecommendedHeapMiB") == first.Get("RecommendedHeapMiB"), "rescans refresh files and retain the same baseline without GC history");
        Assert(!File.Exists(Path.Combine(folder, "Miko_Simple.txt")) && !Directory.Exists(Path.Combine(folder, "mikohime")), "scans do not provision anything");
        Directory.CreateDirectory(Path.Combine(folder, ".configure_me.lock"));
        try
        {
            await Engine.Run(folder, "scan", args);
            throw new Exception("ignored active writer");
        }
        catch (IOException)
        {
            Assert(Directory.Exists(Path.Combine(folder, ".configure_me.lock")), "an active writer blocks discovery without losing its lock");
        }

        Directory.Delete(Path.Combine(folder, ".configure_me.lock"));
        string partial = Directory.CreateDirectory(Path.Combine(mods, "A incomplete")).FullName;
        string valid = Directory.CreateDirectory(Path.Combine(mods, "Z complete")).FullName;
        File.WriteAllText(Path.Combine(partial, "mod_info.json"), "{\"id\":\"VramOptimizer\"}");
        var snapshot = new Snapshot(await Engine.Run(folder, "scan", args));
        Assert(!snapshot.Yes("VramOptimizerAvailable") && snapshot.Yes("VramOptimizerFilesPresent"), "VRAM metadata alone needs review");
        File.Copy(Path.Combine(partial, "mod_info.json"), Path.Combine(valid, "mod_info.json"));
        VramPayload(valid);
        snapshot = new Snapshot(await Engine.Run(folder, "scan", args));
        Assert(snapshot.DdsCreatorPath(folder) == Path.Combine(valid, @"bin\DDSCreator.exe"), "an incomplete folder cannot mask DDSCreator");
        VramPayload(partial);
        snapshot = new Snapshot(await Engine.Run(folder, "scan", args));
        Assert(snapshot.Number("VramOptimizerCandidates") == 2 && !snapshot.Yes("VramOptimizerAvailable") && snapshot.DdsCreatorPath(folder) == "", "duplicate installations do not select an arbitrary DDSCreator");
        string simple = Path.Combine(folder, "Miko_Simple.txt");
        File.WriteAllText(simple, "com.fs.starfarer.StarfarerLauncher");
        const string external = @"C:\Old JDK\bin\javaw.exe";
        Assert(GameActivity.Matches(folder, external, () => "javaw.exe \"@" + simple + "\"") &&
            !GameActivity.Matches(folder, external, () => "javaw.exe @Miko_Simple.txt") &&
            !GameActivity.Matches(folder, external, () => "javaw.exe -jar idea.jar \"@" + simple + "\"") &&
            !GameActivity.Matches(folder, external, () => "javaw.exe \"@" + simple + ".other\""), "external JDK detection follows exact absolute game arguments after switching Java");
        TestRecovery(folder);
        string file = Path.Combine(dep, "afap.properties");
        File.WriteAllText(file, "# preserve this\r\nenabled=false\r\nenabled=true\r\ncompressionLevel=22\r\n");
        var row = AfapSettings.Row(dep, "Dependent", "dev").Split('|');
        Assert(row[3] == "true" && row[7] == "22", "AFAP reads the last duplicate key and maximum compression level");
        var initial = File.ReadAllBytes(file);
        File.AppendAllText(file, "# external change");
        try
        {
            AgentSettings.Commit(folder, file, initial, new byte[0], file + ".bak", "conflict");
            throw new Exception("stale agent settings accepted");
        }
        catch (IOException e)
        {
            Assert(e.Message == "conflict" && !File.Exists(file + ".bak") && File.ReadAllText(file).Contains("# external change"), "external agent edits survive a stale save");
        }

        var current = File.ReadAllBytes(file);
        AgentSettings.Commit(folder, file, current, current, file + ".bak", "conflict");
        Assert(!File.Exists(file + ".bak"), "unchanged agent settings create no backup");
        AgentSettings.Commit(folder, file, current, initial, file + ".bak", "conflict");
        Assert(File.ReadAllBytes(file + ".bak").SequenceEqual(current) && File.ReadAllBytes(file).SequenceEqual(initial), "agent replacement preserves exact previous bytes");
        var options = JvmOptions.Catalog();
        Assert(options.Length == 20 && options.Select(x => x.Name).Distinct().Count() == 20 && options.All(x => x.Argument(x.Example) != null), "shared JVM catalog has valid examples and unique switches");
    }
}
