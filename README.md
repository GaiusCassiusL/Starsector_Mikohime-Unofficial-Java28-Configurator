# Mikohime v1.1.5 Unofficial Java 28 Configurator

An unofficial, source-reconstructed Mikohime distribution and configurator for
Starsector. The original mod author approved redistribution of the Mikohime files.

## Choose a package

- **Windows GUI** — Extract the Windows GUI ZIP and open `Mikohime.exe`. It embeds
  the setup files. See the [player guide](GUI/Start%20here.txt) for details.
  The GUI accepts local x64 Java 17 or newer. Java 17, 27 and 28 have dedicated
  profiles. Other versions use the compatibility profile. Individual JVM
  options, agents and mods can have stricter requirements.
- **Windows command line** — Use `Configure_Me.cmd` from the standalone Windows ZIP.
- **Linux command line** — Extract the Linux ZIP or tarball into your Starsector folder and run `bash Configure_Me.sh`.

The two standalone packages support Java 17, 27 and 28. The standalone instructions
below describe those packages. For the GUI see [GUI notes](GUI/README.md).
For a complete Windows build see [Building](#building).

With internet access enabled, the Windows GUI checks for newer stable versions
of Mikohime at startup. Choose **About → Check for updates** to check again.
On Home, **Install and restart** updates the running copy of `Mikohime.exe`
after you confirm. See the [changelog](CHANGELOG.md#v115) for changes in v1.1.5.

## Windows GUI preview

![Mikohime Home in the Orbital theme showing Java settings, mod updates and the Launch Starsector button](docs/images/mikohime-home.png)

*The v1.1.1 Test 21 preview shows sample settings and simulated mod updates.*

## Standalone configurator v1.1.5

Windows x64 with Java 28 and modern Fast Rendering (fr.jar) supports the optional AFAP startup cache. Extract Mikohime into the game folder and run Configure_Me.cmd. Get Mods and Java > F imports official ZIPs or downloads the latest stable cyrrp/AFAP release on request. For an unfamiliar installed release, setup fetches the matching official release ZIP once, verifies the GitHub SHA-256 digest and checks the installed agent against it. Verified hashes are cached per Windows user for offline reuse. New releases must retain the vX.Y.Z tag, AFAP-X.Y.Z.zip asset, supported layout and agent entry point. If verification fails, reconnect and retry or explicitly disable AFAP. The updater keeps your existing folder, settings and cache. AFAP is distributed separately. Its own installer is unnecessary.

Quick setup automatically enables a single verified compatible AFAP installation unless enabled=false in afap.properties. Rerun setup after manually replacing a versioned folder. In Advanced setup, enable Fast Rendering and use A to select one AFAP folder or turn the agent off. Save the configuration. The agent loads immediately after fr.jar and before optional Prepatcher. Check Miko_Simple.txt after saving. Allow one full startup to populate the cache before comparing subsequent launches.

For unattended setup MIKO_AFAP=auto enables a detected compatible installation, 0 omits it and 1 requires it. Set MIKO_FAST_RENDERING=1 when enabling AFAP. Resolve duplicate installations with MIKO_AFAP_FOLDER set to the exact directory name inside mods. Only known agent hashes are accepted. Linux does not include the AFAP manager.

## Collector settings

Existing Tuned G1 launchers continue to work. The GUI selects standard G1 when
loading them. Review and apply to drop the previous pause target. Standalone
automation should use `MIKO_GC=g1` for standard G1.

The Java 28 preset defaults to Shenandoah. In Windows Advanced Setup or the Linux Java 28 review menu, press G to change the collector. For unattended setup, `MIKO_GC` accepts `shenandoah`, `g1` or `zgc`. Choose G1 if your runtime does not support Shenandoah. ZGC is experimental. Compare the same save and workload before keeping a change. The Java 28 report counts slow intervals with and without a GC pause by thread and phase. Overlap alone does not establish causation.

## Custom Miko JDKs

Selecting a JDK folder ending in Miko (case-insensitive), such as jdk-28+29Miko, adds -XX:+AllowUnverifiedAgentClasses immediately after -XX:+UnlockDiagnosticVMOptions in Miko_Simple.txt. Use this suffix only for custom JVMs that support the option. Selecting a standard JDK and saving again removes the custom option.

## Windows startup

The main window opens while the configurator checks installed components and estimates memory. Apply becomes available once checks finish. Selecting a different menu during the scan queues it. The console interface prints its options before detection. Java 28 uses a precompiled heap helper in Windows packages, with a source fallback for development.

The configurator reuses recommendations for the selected Java folder within the session. Component refreshes invalidate the estimate. Rescan after changing enabled mods or installing new assets. The scan skips generated cache, log and temporary directories and files, including AFAP cached resources.

## Windows setup

Open Configure_Me.cmd. **Apply recommended settings** updates the launchers immediately using the displayed Java and heap selection and detected enhancements. It never downloads missing mods. **Advanced setup** opens a console editor starting from recommended values. Choose settings in any order, then S to review and Y to save. R resets the draft and X discards it. Run Configure_Me.cmd --console for keyboard-only use.

**Get mods and Java** shows component status. J installs Java, R installs FR Resource Cache, A manages OpenAL Soft and D opens download pages for Fast Rendering, FR Resource Cache, StarsectorPrepatcher or VRAM Optimizer. Installations and background changes are separate from the setup draft. Reopen the configurator after installing mods manually.

## Java 28 settings

Extract the complete package and rerun the configurator. Old launchers keep their
previous arguments until regenerated. Keep the bundled game runtime. Java 17
and Java 27 retain their previous heap and logging behavior.

Mikohime leaves JIT compilation to the selected JVM. Regenerate existing
launchers to remove compiler directives from earlier versions.

### Automatic maximum heap

Run the configurator with the game closed. Java 28 estimates a maximum when
you select the recommended amount or omit the heap in non-interactive mode.
Use R in the custom memory screen, or select a preset or custom amount to
override it. A manual `MIKO_HEAP_MIB` takes priority. See `Miko_Info.txt` for
the inputs when using the estimate. Regenerate after changing the mod list.

The estimator starts at 3072 MiB plus 32 MiB per enabled mod and one third
of matched mod file sizes. Matching uses enabled_mods.json and mod_info.json.
The scan counts regular files up to depth 12 and 50,000 entries per mod.
Disk size is a proxy for demand. Missing or unmatched mods reduce accuracy.

The Java heap uses system RAM. The estimate is capped at 60% of installed
RAM and leaves at least 1536 MiB or 10% for the OS, whichever is greater.
Integrated graphics reserve another 1536 MiB and unknown graphics reserve
768 MiB. On hybrid machines the standalone configurators accept
`MIKO_GPU=integrated` or `dedicated`. Automatic values use 256 MiB steps
between 512 MiB and 32 GiB. The fallback is 2048 MiB if the selected JDK
cannot run the estimator.

Available RAM affects warnings only. Close other apps and rescan if the
budget is low. The warning allows up to 70% of available RAM after checking
OS and graphics headroom. Below 20% available RAM or during Linux memory
stalls the allowance drops to 45%.

Java 28 writes `miko-heap.log` in `starsector-core` on Windows or the game
root on Linux. Newly generated launchers keep up to two rotated backups
of the 1 MiB log. Diagnostics averages the observed pre-GC peaks from up
to three recent sessions. Rotation can shorten this history. These samples
are for reference only and have no effect on the recommended heap.

### Java 28 JVM defaults

All profiles require `-XX:-BytecodeVerificationLocal` and `-XX:-BytecodeVerificationRemote`.
These disable bytecode checks. Use trusted mods only.
HotSpot selects pointer compression, tiered compilation and
code cache settings. Compact headers, string deduplication, legacy object
sorting and the 4 MiB thread stack remain enabled for this release.
The Performance memory mode still enables stack pre-touch. JVM startup
diagnostic output is off unless D is enabled with Full or Reduced logging.
Application logging is separate.

### Memory settings

The memory selection is the **maximum** heap. On the Java 28 review screen,
choose an initial allocation. The minimum is 512 MiB.

| Key | Mode | Initial allocation | At 8 GiB maximum | Heap and stack pre-touch |
| --- | --- | --- | --- | --- |
| B | Balanced (recommended starting point) | 25% | 2 GiB | Off |
| E | Efficient | 12.5% | 1 GiB | Off |
| P | Performance (previous allocation behavior) | 100% | 8 GiB | On |

A smaller initial heap can reduce startup memory use. Growth during play can
cause pauses. The Performance label does not guarantee better frame times.

In Windows Advanced setup or the Linux memory menu, press **L** to toggle asynchronous logging or **D**
to toggle diagnostics. These choices become part of the generated launcher.
Java 28 uses a small startup agent to select a single async Log4j context
with Disruptor 3.4.4. If initialization fails the agent restores the normal
logger factory. Choose synchronous logging to omit the agent and use the
original Disruptor 4.0.0 classpath, especially when troubleshooting mods.
Both LWJGL and Disruptor 3.4.4 may emit Java memory-access deprecation warnings.

When generating launchers, the configurator checks optional Java 28 libraries
against the packaged checksums. Missing or damaged files disable the affected
feature. After replacing damaged files, rerun the configurator. Launchers do
not repeat the checks at startup.

If configuration is interrupted, rerun the configurator to restore the
previous files. If it reports conflicting changes, preserve the entire
`.miko-recovery` directory and copy your edits elsewhere before resolving
the conflict. Recovery only replaces files matching the interrupted write
or restores missing originals.

The following environment variables work with non-interactive generation.
Explicit initial memory and pre-touch values override the mode.

| Variable | Values |
| --- | --- |
| `MIKO_MEMORY_MODE` | `balanced` (default), `efficient`, `performance` |
| `MIKO_INITIAL_MIB` | Whole MiB from 512 through the selected maximum |
| `MIKO_PRETOUCH` | 0 off, 1 on |
| `MIKO_ASYNC` | 1 async (default), 0 synchronous |
| `MIKO_DIAGNOSTICS` | 0 off (default), 1 record JFR |

### Investigating frame stalls and audio memory

Enable D, choose a mode, apply the configuration and run a reproducible scenario.
Exit normally. A HotSpot recording ending in `.jfr` is saved in
`starsector-core` on Windows or beside `starsector.sh` on Linux. Each
recording retains up to roughly 256 MiB of recent events. Repeated runs
create separate files. Disable D and regenerate after testing. Recordings
may include local paths, JVM arguments and environment details. Review them
before sharing.

From the game root, run one of these commands, replacing the recording name.

```bat
jdk-28+29\bin\java.exe mikohime\configurator\shared\java28\Report.java starsector-core\recording.jfr
```

```bash
./jdk-28+29/bin/java mikohime/configurator/shared/java28/Report.java recording.jfr
```

New recordings group display swaps by Java thread ID and sampled phase.
Phase detection checks the window, loading call stack and public game API
about every 200 ms. It labels launcher, loading, menu, campaign, combat,
paused and background activity where detectable. Unknown states and
transitions stay separate. Brief changes can escape sampling. Older captures
lack phase labels and the report discards cross-thread handoffs.

Average swap FPS is the reciprocal of mean interval. The 1% and 0.1% lows
use the slowest fraction's mean interval and require 100 and 1000 intervals.
Variance is in squared milliseconds. Render CPU is measured against one core.
JVM main CPU uses machine-wide samples and may describe another thread.
NMT tracks JVM committed memory, excluding some third-party native allocations.
Direct buffers are sampled separately. Window timings cover LWJGL message
processing and cursor calls. GC overhead is pause time over the event span.
JIT counts reflect recorded events. Diagnostics add measurement overhead.

Pass multiple recordings to compare runs. The report calculates intervals
between completed LWJGL Display swaps, the five slowest intervals, GC pause
overlap and OpenAL activity. View the matching timestamps in JDK Mission
Control to inspect thread stalls, allocations, compilation and CPU samples.
Swap intervals include menus, loading and frame limits. They do not measure
GPU presentation. Mods that bypass Display or AL10 can bypass these probes.

The report includes CPU samples, estimated allocation rate, pause durations
and counts above three frame-time thresholds when the recording contains
those events. Overlap with a pause alone cannot establish causation.

Audio events count calls without consuming OpenAL error state. The report
groups IDs by observed context and assumes successful calls. Check the final outstanding buffer
count after repeated music changes and a cooldown. A buffer losing its last
observed source may be reused or freed later. The probes never free game
resources. Rollover, context destruction or dropped events can skew estimates.

For comparisons keep hardware, resolution, camera, save, mods and recording
settings identical. Warm up first, then alternate modes for at least ten
runs per scenario at 60 FPS, 120 FPS and uncapped. Include combat, campaign
acceleration, repeated transitions and an extended session. Compare p95/p99,
working set and CPU at matched caps before drawing conclusions.

### Developer checks with JDK 28

After the JDK 21 build, run `java src/tooling/verification/CheckPackage.java`
from the repository root with the target JDK 28 on PATH. This uses an isolated
fixture under `src/build`, the host distribution and a silent OpenAL driver.
It validates async and sync logging, fallback with unsafe access denied,
missing and damaged libraries, recovery after interruption, buffer offsets,
synthetic frame and audio events and JFR reporting. It checks that the
generated arguments leave compilation settings at their JVM defaults.
The fixture requires no Starsector files. A clean Gradle build clears old fixtures.

## License

Mikohime project-specific materials are available for noncommercial use and
redistribution under the [PolyForm Noncommercial License 1.0.0](LICENSE).
Sale or other commercial use of project-licensed materials is not authorized.
The original Mikohime work is by Yue (Himemiko) and is included with his
permission. Third-party components and assets retain their own licenses; see
[Third-party notices](THIRD_PARTY_NOTICES.md).

## Released platform

| Platform | Configurator | Generated launcher |
| --- | --- | --- |
| Windows x64 | `Configure_Me.cmd` | `Miko_Rouge.bat` |
| Linux x64 | `Configure_Me.sh` | `Miko_Rouge.sh` |

Extract the package into the Starsector installation directory. Keep
Starsector's bundled Java runtime; the configurator can also use a supported
local or system Java installation.

### Windows

1. Confirm `Configure_Me.cmd` and `mikohime` folder are inside the same directory as
   `starsector.exe`.
2. Run `Configure_Me.cmd`. If Starsector is under `Program Files` or
   `Program Files (x86)`, right-click it and select **Run as administrator**.
3. Apply recommended settings or choose Advanced setup to edit individual options.
4. Launch with `Miko_Rouge.bat`, or use `Miko_Silent.bat` to launch without a
   terminal window. If Starsector is under `Program Files` or
   `Program Files (x86)`, right-click the selected launcher and choose
   **Run as administrator**.
5. To use a custom launcher background, place a `.jpg` image in
   `mikohime\bg` and select **Custom JPG** from **Change launcher background**.

If an automatic Java download fails, the configurator displays the trusted
Adoptium URL and can open it in your browser for manual installation.
Use Get mods and Java, then R to install FR Resource Cache separately.
For Resource Cache 0.6.0 and newer, the configurator uses the agent's default
memory cache setting; older or unrecognized versions retain the 128 MiB setting.

For a manual Windows installation, download the
[Fast Rendering release](https://github.com/cyrrp/starsector-render/releases/latest)
and copy the contents of its `Windows` folder into `starsector-core`. Keep
your existing `fr.vmparams` if you customized it. For Fast Rendering 1.0.0
and newer, the configurator uses `fr.jar` as both the agent and a classpath entry. Older versions
also require `fr.agent.jar` in that directory. The configurator writes the
selected agent to `Miko_Simple.txt`.

The Windows configurator can download the optional OpenAL Soft 1.25.1 audio
add-on from its pinned GitHub release. Manage it from **Manage Java and optional
components**. The archive checksum and contents are validated before
installation. Installation backs up replaced files under
`mikohime\openal\DLLBK`; uninstall restores those originals while retaining
the downloaded add-on for later use.
`oalinst.exe` is copied for optional manual use but is never run automatically.
Its system-wide changes are outside the Mikohime uninstaller's scope.

Windows automation and regression tests can generate a configuration without
menu input by setting `MIKO_JAVA` to a Java folder beside `starsector.exe` and
running:

```bat
Configure_Me.cmd --non-interactive
```

`MIKO_JAVA_VERSION` can explicitly provide the Java major for isolated
automation fixtures. `MIKO_HEAP_MIB`, `MIKO_FAST_RENDERING`, `MIKO_RESOURCE_CACHE`,
`MIKO_PREPATCHER`, `MIKO_LOW_CORE`, `MIKO_OLD_CPU`, `MIKO_LARGE_PAGES`,
`MIKO_LOGGING`, and `MIKO_BACKGROUND` override the corresponding defaults.
Supported background values include `default`, `pather`, `mimikko`,
`gamma`, `toadsector`, and `custom:<jpg-filename>` for a JPG in `mikohime\bg`.
For Windows non-interactive runs, custom filenames may contain only letters,
numbers, spaces, periods, underscores, and hyphens.

### Linux

1. Confirm `Configure_Me.sh` and `mikohime` are in the Starsector installation
   directory beside `starsector.sh`.
2. Open a terminal in the Starsector installation directory and run
   `./Configure_Me.sh`.
3. Launch the generated `Miko_Rouge.sh`.
4. To use a custom launcher background, place a `.jpg` image in
   `mikohime/bg` and select **Custom JPG** from **Change launcher background**.

The Linux configurator offers a guided menu and a seven-step flow with
back/cancel like the Windows configurator. It detects Java 17/27/28 installations, memory,
CPU cores, and huge-page capability; selects a memory preset or custom heap;
detects Fast Rendering, FR Resource Cache, and VRAM Optimizer; tunes low-core
and old-CPU options; picks a logging mode and launcher
background; and writes Linux-native paths and `:`-separated classpaths. All
outputs are validated and committed transactionally with rollback. It can
install the pinned Adoptium builds with checksum validation:

```bash
./Configure_Me.sh --install-java 27
./Configure_Me.sh --install-java 28
```

Non-interactive runs are deterministic through `MIKO_*` environment variables
(for example `MIKO_JAVA`, `MIKO_HEAP_MIB`, `MIKO_FAST_RENDERING`,
`MIKO_RESOURCE_CACHE`, `MIKO_PREPATCHER`, `MIKO_LOW_CORE`, `MIKO_OLD_CPU`,
`MIKO_LARGE_PAGES`, `MIKO_LOGGING`, and `MIKO_BACKGROUND`):

```bash
MIKO_JAVA=jdk-28+29/bin/java MIKO_HEAP_MIB=8192 ./Configure_Me.sh --non-interactive
```

Use `MIKO_BACKGROUND=custom:<jpg-filename>` to select a custom JPG from
`mikohime/bg` in a non-interactive run.

Linux uses Starsector's native flat installation layout. Do not create a
`starsector-core` directory. To use Fast Rendering, download the
[Fast Rendering release](https://github.com/cyrrp/starsector-render/releases/latest)
and place the contents of the `Linux` folder beside `starsector.sh`. Keep
the filename `fr-linux.jar`. Mikohime uses it as both the agent and the
first classpath entry. It also supports older installations with `fr.jar`
alone or paired with `fr.agent.jar`. Detection requires `unzip` and does
not enforce a checksum.

FR Resource Cache requires Fast Rendering. Place
`fr-resource-cache-agent.jar` beside `starsector.sh`; after Fast Rendering is
enabled, the configurator offers a separate Resource Cache option. Its runtime
data is written to `fr-resource-cache/` in the same directory.

StarsectorPrepatcher is not compatible with native Linux and is not detected,
offered, downloaded, or added to Linux launch configurations.

Linux requires the normal Starsector desktop runtime libraries (X11, XRandR,
XCursor, XF86VidMode, OpenAL, and ALSA). Mods that use OpenCL, such as BoxUtil,
also require a working vendor or Mesa OpenCL ICD. `libOpenCL.so` is intentionally
not bundled because it must match the installed GPU driver.

## Java downloads

| Version | Windows | Linux |
| --- | --- | --- |
| Java 27 (`27+22-ea`) | [ZIP](https://github.com/adoptium/temurin27-binaries/releases/download/jdk-27%2B22-ea-beta/OpenJDK-jdk_x64_windows_hotspot_27_22-ea.zip) | [tar.gz](https://github.com/adoptium/temurin27-binaries/releases/download/jdk-27%2B22-ea-beta/OpenJDK-jdk_x64_linux_hotspot_27_22-ea.tar.gz) |
| Java 28 (`28+29-ea`) | [ZIP](https://github.com/adoptium/temurin28-binaries/releases/download/jdk-28%2B29-ea-beta/OpenJDK28U-jdk_x64_windows_hotspot_28_29-ea.zip) | [tar.gz](https://github.com/adoptium/temurin28-binaries/releases/download/jdk-28%2B29-ea-beta/OpenJDK28U-jdk_x64_linux_hotspot_28_29.tar.gz) |

## Building

### Full Windows build

Run the following from this checkout in 64-bit PowerShell 7.2 or newer on
Windows with the .NET Framework 4.8 compiler and WPF installed.

```powershell
.\Build-Windows.ps1 -Jdk21 C:\Java\jdk-21 -Jdk28 C:\Java\jdk-28 -Java17 C:\Java\jdk-17
```

JDK 21 builds the runtime. A full JDK 28 runs the launcher and GUI checks.
Java 17 enables additional tests and is supplied in CI. The equivalent
environment variables are `JAVA_HOME`, `MIKO_JDK28` and `MIKO_JAVA17_HOME`.
Add `-Offline` to use an existing Gradle installation in the wrapper cache
with cached dependencies. Optionally set `MIKO_TEST_RELEASES` to a directory
containing the four local ZIP fixtures listed in [GUI notes](GUI/README.md).
The checks use temporary game directories.

The script rebuilds and verifies the Windows runtime from this checkout,
compiles the GUI, runs regression tests and compares the embedded files with
the tested build. The verified GUI ZIP and SHA-256 file go to `build/release/`.
GUI check logs go to `build/reports/`. The standalone Windows ZIP and its
checksum go to `src/build/packages/`. CI uploads these packages separately.

### Standalone packages

JDK 21 is required. Run `src\build.cmd` on Windows or `bash src/build.sh` on Linux.
Platform build roots are generated under:

```text
src/build/dist/windows/
src/build/dist/linux/
```

To produce Windows and Linux standalone ZIPs plus the Linux tarball under `src/build/packages/`, run
`gradlew.bat packageWindowsDistribution packageLinuxDistribution --no-daemon`
from `src` on Windows, or run the same tasks with `./gradlew` on Linux.

The Gradle build reconstructs 15 JARs, verifies the Windows-equivalent output,
and assembles platform-specific native libraries. Linux natives are
checksum-verified Maven artifacts:

- LWJGL/OpenAL: `org.jmonkeyengine:lwjgl-platform:2.9.5:natives-linux`
- JInput: `net.java.jinput:jinput:2.0.10:natives-all`

Packaged configurator metadata is kept under `mikohime/configurator/shared` to
avoid adding another directory to the Starsector installation root.

Linux CI loads both the reconstructed JARs and packaged JNI libraries to catch
ABI or native-loading failures. This is a development check and does not prove
that Starsector or third-party mods work correctly on Linux.

## Repository layout

```text
Build-Windows.ps1   Windows release build, tests and packaging
GUI/                Windows launcher, embedded resources and tests
configurator/
  shared/       Declarative classpath, memory, component, and Java data
  windows/      CMD entry point/modules and focused PowerShell helper
  linux/        Bash configurator
distribution/
  shared/       Shared Mikohime configuration and resources
  windows/      Windows templates and DLL inputs
  linux/        Linux templates; native .so files are resolved by Gradle
src/            Reconstructed Java modules, references, build, and verification
```

## Disclaimer

This community package is not affiliated with Starsector, Fractal Softworks,
Adoptium, or the authors of optional third-party mods. Recovered source is not
the original authored source; original comments, formatting, and some local
names cannot be recovered.

The included Mikohime files are redistributed with permission from the mod author. Credit remains with the original modders and maintainers.

![Cane Toad (*Rhinella marina*), Border Ranges National Park](https://media.australian.museum/media/dd/images/Rhinella_marina_Border_Ranges_NP.width-1200.a2aaf34.jpg)
*“Cane Toad (Rhinella marina), Border Ranges NP” by Jodi Rowley / [Australian Museum](https://australian.museum/), used under its [Educational & Non-Commercial Terms](https://australian.museum/copyright/).*
