# Changelog

## v1.1.5

### Added

- Mikohime can check for newer stable Windows GUI releases when internet access is enabled. Choose **About → Check for updates** to check again, or **Install and restart** on Home to confirm an update. Mikohime verifies the ZIP against GitHub’s SHA-256 digest and backs up the current EXE before replacing it.
- **Performance** lets you set the FPS cap and select the monitor you play on. Review shows the cap, the monitor’s refresh rate and any change to VSync before you apply.
- Choose from 15 GUI themes or turn on **Randomize** for a different theme at startup.

### Changed

- When you set the FPS cap, Mikohime writes the selected monitor’s current rate to `refreshRateOverride`. A cap above that rate turns VSync off. Lowering the cap leaves VSync as you set it.
- Before updating Fast Rendering 1.0.10, Mikohime explains the change of maintainer and links to the new repository.
- Installing FR Resource Cache from Downloads now enables it in your draft when Fast Rendering is enabled, just like installing from Home. Updates and repairs keep your selection.

### Removed

- Removed repeated **Retry** prompts when Mikohime cannot read a local component version. Downloads now directs you to check the installed files.

### Fixed

- Rescanning picks up display settings changed by tools such as TriOS while keeping pending edits. Turning off VSync alone leaves the refresh rate override untouched.
- Mikohime checks the edited game settings before saving changes to a commented-out refresh rate override.
- Existing flags in the custom section of `Miko_Simple.txt` are preserved by default even if `Miko_Info.txt` is missing.
- When VRAM Optimizer’s version files disagree, Downloads shows both versions and skips the update. DDSCreator remains available.

### Compatibility

- Install v1.1.5 manually if your current version lacks the updater. Future GUI updates require internet permission and your confirmation. **Download and install all** remains separate.
- Both standalone configurators report v1.1.5. Their installation process is unchanged.

## v1.1.0

### Added

- **Prepatcher settings** lets you search settings, preview Safe, Aggressive and Debug profiles, read the log and restore up to three backups per installation.
- **Performance** includes 20 optional JVM controls and a custom flag editor. Turn on **Keep custom flags** to retain additional arguments in `Miko_Simple.txt`.
- **Perf Test** compares individual JVM flags and combinations. Results now include P99.9 step time, allocation rate, heap usage, compilation time and total GC pauses.
- **Loading analysis**, built with help from TIDAL, examines startup phases, mod plugins and Java events. Compare saved summaries by mod list and configuration, or import and export CSV history.
- **Diagnostics** reports average pre-GC peaks from up to three recent sessions. Newly generated Java 28 launchers keep two rotated 1 MiB logs.
- **Repair agent** replaces a damaged FR Resource Cache agent and preserves the generated cache.

### Changed

- **Launch Starsector** opens the game launcher through `Miko_Silent.bat` by default. Select **Direct launch** to skip it. Mikohime remembers your choice.
- The Java 28 heap recommendation uses installed RAM, graphics hardware, enabled mods and asset sizes. Low available RAM triggers a separate warning.
- Startup scans reuse hardware information. Game detection runs in the background.
- Fast Rendering downloads and updates now use [cyrrp's releases](https://github.com/cyrrp/starsector-render/releases/latest). Windows installs the Windows files from the combined ZIP and preserves `fr.vmparams`. Linux prefers `fr-linux.jar` and supports older `fr.jar` installations.
- The GUI recognizes local AFAP and Prepatcher builds, including release candidates. It can follow a renamed folder when there is one matching installation.
- AFAP settings retain a draft for each installation when you switch tabs.
- You can open Flight Recorder files from any local folder using a Java 17 or newer runtime with Flight Recorder support.

### Removed

- Removed Tuned G1. Existing GUI selections load as standard G1. For standalone automation, replace `MIKO_GC=tuned` with `MIKO_GC=g1`.

### Fixed

- Fixed repeated Fast Rendering update prompts for versions such as `1.0.10-cyrrp-rc1`. AFAP downloads now select the Windows ZIP for 0.5.0 and newer.
- Setup preserves existing OpenAL libraries. VRAM Optimizer checks for both JARs and DDSCreator before reporting a complete installation.
- Component installation checks for running game instances again before replacing files. Apply checks for outside edits, and setup offers recovery after interrupted writes.
- Long custom arguments scroll horizontally. Custom `-XX:StartFlightRecording` options work alongside frame and audio recording. Apply creates `starsector-core\profiles` when needed.
- Startup reports exclude pre-launch activity. Saving an existing recording again updates its history entry.

### Compatibility

- The GUI requires Windows x64, .NET Framework 4.8 and Windows PowerShell. It accepts local x64 Java 17 or newer. The standalone configurators support Java 17, 27 and 28.
- Review and apply once to regenerate launchers. Enable **Keep custom flags** first if you need to preserve extra arguments. The standalone tools do not preserve the GUI custom section.
- AFAP requires the Windows Java 28 preset and compatible Fast Rendering.

## Standalone configurators v1.0.0

- Package the Windows and Linux configurators as separate ZIPs. The Linux
  tarball remains available. Each package includes its own mikohime folder.
- Default to Shenandoah for Java 28 on both platforms. G1 and ZGC
  remain available. Use the selected JVM's compiler defaults and ignore
  the retired MIKO_COMPILER setting when regenerating launchers.

## Windows GUI test build 27

- Keep the three newest backups in each of the GUI, Settings and Components
  folders under mikohime\backups. Installing this build moves recognized
  backups from older builds and removes copies beyond the limit.
- Preserve pending backups for recovery and skip linked folders during cleanup.
- Use the selected JVM's compiler defaults for generated launchers and CPU
  benchmarks. Reapply saved settings to drop older compiler overrides.
- Enable Browse for java.exe during startup and while saved settings are
  waiting to load. Choosing a JDK keeps edits made in the preview.

## Windows GUI test build 26

- Choose starsector.exe, fr.bat or fr.exe to locate a game installation.
  A Fast Rendering launcher inside starsector-core selects its parent game folder.

## Windows GUI test build 25

- Default to Shenandoah for Java 28 in the GUI and standalone configurators.
  The GUI keeps saved collector selections. G1, Tuned G1 and ZGC remain available.

## Windows GUI test build 24

- Build the Windows GUI and RC1 runtime from one checkout. Run the launcher
  and GUI tests before packaging, verify embedded files and the player guide,
  and provide separate GUI, Windows console and Linux artifacts with SHA-256 checksums.
- Validate Windows launcher paths literally when a Java directory starts
  with a number. Keep temporary launcher commands out of the review warnings.

## [v0.9.0-rc1]

- Enable verified compatible AFAP installations by default on Windows. Resolve new stable releases through GitHub, cache verified hashes and offer the latest official ZIP in the component manager.

- Open Windows setup during detection, reuse results during navigation, consolidate component probes and package a compiled heap helper. Skip generated cache, log and temporary files in resource estimates.

- Add optional AFAP integration for Windows Java 28 with Fast Rendering, verified ZIP import and download, and launcher order checks.
- Count only AFAP agent files in Java 28 mod resource estimates to avoid counting generated cache data.

## [v0.8.9]

- Add optional tuned G1 and ZGC controls for Java 28 on Windows and Linux. Keep default G1 and the existing one-click setup.
- Count slow display intervals with and without GC pauses by thread and phase.

- Restore mandatory local and remote bytecode verification disable flags for Java 28 across Windows and Linux.

## [v0.8.7] - Development

- Estimate Java 28 maximum heap from memory pressure, graphics, active mods and prior GC observations. Keep manual overrides.
- Restore JVM defaults for verification, tiering, compressed references and code cache sizing. Gate diagnostic output on explicit opt-in.
- Separate swaps by thread and sampled phase. Report low FPS, variance, CPU, native and direct memory, GC, JIT, window and cursor timings.

## [v0.8.6] - Development

- Add Java 28 compiler profile selection to Windows and Linux via C or MIKO_COMPILER.
- Keep Compatibility as the default. Combat lifts only the combat C2 exclusion.
  Adaptive omits the Mikohime compiler directives entirely.
- Check generated profiles against actual Java 28 compilation logs in both launcher tests.

## [v0.8.5] - Development

- Add Java 28 Balanced, Efficient and Performance heap settings with configurable initial memory and pre-touch.
- Start an asynchronous Log4j context with Disruptor 3.4.4 on Java 28. Keep synchronous logging available.
- Add opt-in JFR frame and audio diagnostics, a recording report and Java 28 runtime checks.
- Check Java 28 libraries during generation and fall back if an optional library is missing or damaged.
- Recover interrupted configuration writes and retain backups when edits conflict.
- Support absolute Windows JDK paths and run generated launchers in both platform test jobs.
- Preserve Java 17 and 27 profiles and the original non-diagnostic LWJGL library.

## [v0.8.4] - Development

- Pin Windows and Linux x64 Java 28 downloads to Temurin 28+29 EA and update the installer checksums.

## [v0.8.3] - 2026-11-11

### Changed

- Select the FR Resource Cache agent argument by version, omitting
  `memoryCacheMiB=128` for version 0.6.0 and newer while retaining it for older
  or unrecognized versions.

## [v0.8.2] - 2026-11-11

### Added

- Added project noncommercial licensing and third-party notices to the
  repository and Windows/Linux release packages.

### Changed

- Updated Fast Rendering detection and launcher generation for the Windows
  1.0.0+ and Linux single-agent releases while retaining legacy support.

## [v0.8.1] - 2026-10-24

### Added

- Added the optional `Miko_Silent.bat` launcher, which starts the configured
  game without opening a terminal window.
- Added custom `.jpg` launcher background selection from `mikohime/bg` on
  Windows and Linux.
- Added non-interactive custom background selection through
  `MIKO_BACKGROUND=custom:<jpg-filename>`.

### Changed

- Updated Fast Rendering, Linux Fast Rendering, FR Resource Cache,
  StarsectorPrepatcher, and VRAM Optimizer links to their latest-release pages.
- Updated the project version to 0.8.1.

### Removed

- No user-facing features were removed.

### Fixed

- Fixed the custom background picker by adding selection instructions, invalid
  choice feedback, and a back option.

### Compatibility

- Custom `.jpg` background selection is supported on Windows and Linux.
- The optional silent launcher is available on Windows.

## [v0.8.0] - 2026-09-10

### Added

- Added Recommended, Basic, and Advanced Windows configuration workflows.
- Added shared Java argument profiles, logging templates, and memory
  recommendation data used by both configurators.
- Added Windows component version detection and on-demand update checks for
  Fast Rendering, FR Resource Cache, Prepatcher, and VRAM Optimizer.
- Added an opt-in Recommended setup prompt that securely downloads, installs,
  and enables FR Resource Cache when Fast Rendering is present.
- Added the Toadsector launcher background.
- Added deterministic Windows non-interactive generation and regression tests.
- Added transactional launcher-background updates and versioned Windows and
  Linux package tasks.
- Added an optional, checksum-verified download for the Windows-only OpenAL
  Soft 1.25.1 add-on with reversible installation, repair, original-file
  backups, and audio utility access and recommendations.

### Changed

- Split the Windows configurator into focused UI, environment, generation, and
  PowerShell helper modules.
- Simplified menu wording, navigation, recommendations, status displays, and
  component download management.
- Removed the redundant main-menu system-details option and aligned status
  labels throughout the Windows menus.
- Unified generated JVM argument validation and shared profile rendering.
- Removed obsolete platform-specific `DefaultVM` files.
- Split platform distribution logic into focused Gradle scripts.

### Fixed

- Fixed browser launches incorrectly reporting that download pages failed to
  open.
- Fixed Java 28 logging and compiler-directive defaults in every workflow.
- Fixed component label alignment and standardized direct main-menu actions on
  the `X` key.

## [v0.7.7] - 2026-09-09

### Added

- Added Java 28 compiler directives, compressed object pointers, and the
  experimental hot-code heap to generated Windows and Linux configurations.
- Added `AllowUnverifiedAgentClasses` for the custom `jdk-27+22Miko` and
  `jdk-28+13Miko` runtimes.

### Changed

- Enabled compact object headers by default for Java 28.
- Kept asynchronous JVM logging enabled in every logging mode.
- Removed the unsupported `NMethodRelocation` JVM option.
- Promoted the Linux package from experimental to stable.

## [v0.7.6] - 2026-09-06

### Added

- Added a 64-bit Linux configurator and generated `Miko_Rouge.sh` launcher.
- Added Linux as a stable release platform.
- Added checksum-verified Linux LWJGL, OpenAL, and JInput native packaging.
- Added independent Windows and Linux Gradle distribution tasks.
- Added Linux JNI initialization checks and cross-platform GitHub Actions
  release packaging.
- Added shared declarative Java, component, classpath, and memory configuration.
- Added Linux configurator integration coverage for Java versions, optional
  components, generated arguments, the native flat layout, locking, rollback,
  paths containing spaces, and archive safety.
- Added a Windows manual Java-download option and browser fallback when
  automatic installation fails.
- Added support for the Fast Rendering Linux fork and its release page.
- Added optional FR Resource Cache activation with the Linux Fast Rendering
  fork.
- Added manual Java and FR Resource Cache download guidance that returns to the
  Linux configurator after an automatic installation failure.
- Added regression verification for empty and filename-only LWJGL
  class-loader native paths.

### Changed

- Moved configurators under platform-specific source directories.
- Moved maintained distribution inputs out of the Java source tree.
- Split JVM templates and native assets by platform.
- Changed build output to `src/build/dist/windows` and
  `src/build/dist/linux`.
- Expanded the Linux configurator to match the Windows guided setup,
  component detection, tuning, logging, background, Java installation, and
  transactional file-generation capabilities.
- Moved packaged configurator metadata under `mikohime/configurator/shared`.
- Changed Linux release packaging to a mode-preserving `.tar.gz` archive.
- Improved Windows write-access guidance for installations under Program Files.
- Changed Linux Fast Rendering detection to accept any non-empty `fr.jar` and
  `fr.agent.jar` pair beside `starsector.sh`, without version or checksum
  pinning.
- Added `-Dcom.fs.starfarer.settings.linux=true` to generated Linux launch
  configurations.
- Changed Linux FR Resource Cache installation and runtime paths to use the
  directory containing `starsector.sh`.
- Enabled compact object headers by default for Java 28 on Windows and Linux.
- Kept `-Xlog:async` enabled for every logging mode.
- Removed the `NMethodRelocation` JVM flag from generated configurations.

### Fixed

- Fixed Linux support for Starsector's native flat installation layout.
- Fixed Linux classpaths being split by Windows CRLF line endings.
- Fixed Linux Java archives rejecting safe Adoptium symlinks.
- Fixed Linux relative Java paths, source-tree invocation, and launcher working
  directory handling.
- Fixed stale Java 28 Windows download checksum metadata.
- Fixed Windows permission failures being incorrectly reported as stale
  configurator locks.
- Fixed Linux configuration retaining legacy `starsector-core` paths; native
  Linux now uses the flat game directory exclusively.
- Fixed FR Resource Cache being treated as a nested folder instead of keeping
  its agent JAR beside `starsector.sh` and its runtime data under
  `fr-resource-cache/`.
- Fixed failed interactive Java and FR Resource Cache installations terminating
  the Linux configurator instead of returning to its menu.
- Fixed LWJGL native-library path handling throwing
  `Range [0, -1) out of bounds for length 0` for empty or filename-only paths.

### Compatibility

- Linux OpenCL remains supplied by the installed Mesa or GPU-vendor ICD rather
  than by Mikohime.
- Linux packages target x86-64 and use native libraries compatible with the
  reconstructed LWJGL 2.9.5 and JInput JNI interfaces.
- Linux Fast Rendering support targets the
  [jontyab Linux fork](https://github.com/jontyab/starsector-render/releases/tag/v0.8.7-port-78c1c903);
  the original Windows release is not intended for native Linux.
- FR Resource Cache is expected to work unchanged as a platform-neutral Java
  agent, but still requires runtime gameplay testing on Linux.
- Windows continues to use the original Fast Rendering release; its
  game-launch behavior and native libraries remain unchanged.

### Removed

- Removed StarsectorPrepatcher detection, activation, download links, generated
  Java-agent arguments, and status output from the Linux configurator because
  StarsectorPrepatcher is not compatible with native Linux. Windows support is
  unchanged.

## [v0.7.1] - 2026-09-02

### Changed

- Rebuilt `lwjgl.jar` with corrected OpenCL capability initialization.
- Expanded build verification to detect invalid OpenCL initialization order.
- Expanded XStream runtime verification to cover object input and output streams.
- Improved Gradle artifact filename matching.

### Fixed

- Fixed `CLCapabilities` evaluating OpenCL support before loading the required function addresses.
- Fixed compatible OpenCL installations incorrectly reporting `OpenCL 1.0 not supported`.
- Fixed BoxUtil OpenCL initialization failing with the rebuilt Mikohime `lwjgl.jar`.

### Compatibility

- Restored OpenCL support for compatible AMD, NVIDIA and Intel graphics drivers.
- Preserved the existing Mikohime distribution layout, APIs and JVM configuration.
- No changes to `Miko_Simple.txt` are required.

## [v0.7] - 2026-09-01

### Added

- Added local installation options for Java 27 `27+22-ea` and Java 28 `28+13-ea`.
- Added checksum, archive and Java-version validation for downloaded JDKs.
- Added installation of the latest FR Resource Cache release directly from the configurator.
- Added validation of FR Resource Cache release digests, packages and Java-agent manifests.
- Added **J** and **R** menu options for installing Java and FR Resource Cache.
- Added Java 27/28 availability detection and installation recommendations.

### Changed

- Updated the bundled JOrbis, JInput, LWJGL, LWJGL Util, Log4j and XStream libraries.
- Improved controller event queues and component lookup performance.
- Reduced temporary allocations during OGG Vorbis decoding.
- Changed Java and FR Resource Cache installations to use temporary staging before moving validated files into place.
- Hid the Java installation option when Java 27 or Java 28 is already available.
- Made configurator menu options adjust dynamically to detected components.
- Made FR Resource Cache installation available from both the main menu and rendering setup.
- Changed missing-component links to display **Repository:** instead of **Download:**.

### Fixed

- Fixed LWJGL native-library and Windows-display initialization order.
- Fixed reflective linkage failures involving `PowerManagementEventException`.
- Fixed JOrbis closing active streams after successful construction.
- Fixed failed audio initialization leaving incomplete objects.
- Fixed OGG end-of-file handling corrupting synchronization state.
- Added protection against malformed Vorbis codebooks, floors and residues.
- Fixed truncated controller plugin class reads.
- Fixed resource leaks involving JARs, class files, native devices and temporary windows.
- Fixed controller plugin paths containing spaces or special characters.
- Fixed XPM image parsing state, resource leaks and malformed-image handling.
- Fixed Linux `xrandr` process and stream leaks.
- Fixed bundled Java 17 suppressing Java 27/28 installation recommendations.
- Prevented Java and FR Resource Cache installers from overwriting existing files or folders.
- Fixed cleanup after failed downloads and invalid packages.
- Prevented installation destinations created during a download from being overwritten.
- Rejected downloaded JDKs with incorrect versions.
- Rejected malformed or unverifiable FR Resource Cache packages.

### Compatibility

- Preserved Mikohime's existing APIs, resources, manifests, module metadata and native interfaces.
- Retained Java 17 support and selection.
- Added direct support for installing the pinned Java 27 and Java 28 builds.
- Installed downloaded JDKs locally beside `starsector.exe` without modifying the system-wide Java installation.
- Preserved compatibility with the existing 33-file Mikohime distribution layout.

## [v0.6] - 2026-09-01

### Added

- Added StarsectorPrepatcher version detection using each installation's `mod_info.json`.
- Added a minimum supported StarsectorPrepatcher version of `0.18.4`.
- Added version numbers beside compatible StarsectorPrepatcher installations in the selection menu.
- Added informational detection for VRAM Optimizer.
- Added a recommendation and GitHub download link when VRAM Optimizer is not installed.
- Added VRAM Optimizer to the missing-component download menu.

### Changed

- Simplified the detected-environment display so compatible StarsectorPrepatcher installations are shown as **Installed**.
- Changed StarsectorPrepatcher detection to exclude versions older than `0.18.4`.

### Fixed

- Prevented incompatible StarsectorPrepatcher versions from being offered for activation.
- Prevented installations with missing or unreadable StarsectorPrepatcher version metadata from being treated as compatible.

## [v0.5] - 2026-08-31

### Added

- Added all required Mikohime files directly to the release package with
  permission from the original mod author. The original Mikohime package no
  longer needs to be downloaded separately.
- Added a download link and direct download-page option for FR Resource Cache.

### Changed

- Updated installation instructions for the new self-contained release package.

### Fixed

- Fixed Back navigation skipping the StarsectorPrepatcher selection menu.

## [v0.4] - 2026-08-30

### Added

- Added direct support for the latest StarsectorPrepatcher release on Java 17,
  Java 27, and Java 28.
- Added automatic detection of folders matching `StarsectorPrepatcher*`.
- Added a choice to enable or disable StarsectorPrepatcher when it is detected.
- Added automatic detection and optional activation of Fast Rendering and FR
  Resource Cache.
- Added GitHub release links when Fast Rendering or StarsectorPrepatcher is not
  detected.
- Added an option to open missing component download pages directly from the
  configurator.
- Added Java 17, Java 27, and Java 28 installation detection.
- Added support for selecting a custom Java installation folder.
- Added automatic physical memory, physical CPU core, and available logical
  processor detection.
- Added memory recommendations, custom memory allocation, and advanced memory
  options.
- Added a warning when the selected Java heap exceeds 75% of detected physical
  memory.
- Added low-core CPU tuning based on the logical processors currently available
  to Java.
- Added compatibility tuning for older Intel processors that do not support
  newer AVX instructions.
- Added Large Pages privilege detection and a warning that Java commits the full
  selected heap at startup.
- Added Full, Reduced, and Minimal logging modes.
- Added a Minimal logging mode that comments out optional JVM diagnostic and
  logger arguments.
- Added colored status messages for detected components, warnings, and errors.
- Added a review screen showing the selected configuration before files are
  created.
- Added validation and transactional installation of generated configuration
  files.
- Added a single-instance lock to prevent multiple configurators from running
  simultaneously.
- Added unique pending and backup filenames to prevent temporary-file
  collisions.

### Changed

- Removed the obsolete StarsectorPrepatcher Java 27/28 compatibility JAR
  integration.
- Changed StarsectorPrepatcher integration to load only the official
  `StarsectorPrepatcherAgent.jar`.
- Improved detection of exact and version-suffixed StarsectorPrepatcher folders.
- Improved handling of multiple StarsectorPrepatcher installations. The
  configurator lists each valid `StarsectorPrepatcher*` folder and lets the user
  enable a specific installation or disable Prepatcher from the same menu.
- Standardized menu input so selections use consistent single-key controls.
- Redesigned the configurator into a guided seven-step setup process.
- Improved the header, spacing, alignment, status display, prompts, warnings,
  and navigation.
- Reduced the prominence of unnecessary 64 GB and 128 GB memory options.
- Moved extreme memory allocations behind a dedicated warning screen.
- Changed low-core recommendations to use available logical processors instead
  of physical cores.
- Improved Java version detection when environment messages or warnings appear
  before the version line.
- Improved handling of custom input and detected folders containing CMD
  metacharacters.
- Changed `-XX:MaxGCPauseMillis=100` to a commented JVM option so users may
  enable or edit it manually.
- Added `-XX:+DisableExplicitGC` to the Java 28 configuration.
- Preserved default JVM object alignment by removing the explicit 8-byte
  alignment argument.
- Improved generated-file validation and rollback behavior to protect existing
  configurations.

### Removed

- Removed all references to `Java28PrepatcherCompat`.
- Removed `prepatcher-java-base-asm.jar`.
- Removed `prepatcher-java28-frame-repair-agent.jar`.
- Removed the obsolete `-XX:CompileCommand=exclude,*.readResolve` JVM argument.
- Removed explicit object-alignment configuration.

### Fixed

- Fixed generated launcher corruption when `mikohime\DefaultPath` does not end
  with a newline.
- Fixed Java version detection failing when `JAVA_TOOL_OPTIONS` or another
  message appears first.
- Fixed unsafe delayed expansion that could corrupt user-entered or detected
  paths.
- Fixed misleading physical CPU core reporting when detection fails.
- Fixed memory warnings only appearing after the selected heap exceeded all
  physical RAM.
- Fixed potential collisions between pending and backup files.
- Fixed concurrent configurator instances being able to overwrite each other's
  temporary files.
- Fixed Prepatcher agent paths failing when the selected folder name contains
  spaces.
- Fixed detected but disabled Prepatcher installations being reported as not
  installed.

## [v0.3] - 2026-08-28

### Added

- Added an option to hide informational terminal output while continuing to
  display warnings and errors.
- Added an option for future integration with an unofficial Starsector
  Prepatcher compatibility patch. This integration does not modify any of
  cyrrp's files; the original files must still be installed according to the
  author's instructions.
- Added an option for future integration with the unofficial FR Resource Cache
  bolt-on mod. This integration does not modify any of Genir's files; the
  original files must still be installed according to the author's instructions.

## [v0.2] - 2026-08-26

### Fixed

- Fixed a crash-to-desktop issue that could occur when loading saved games.

## [v0.1] - 2026-08-24

### Added

- Initial release.

[v0.7.1]: https://github.com/GaiusCassiusL/Starsector_Mikohime-Unofficial-Java28-Configurator/releases/tag/v0.7.1
[v0.7]: https://github.com/GaiusCassiusL/Starsector_Mikohime-Unofficial-Java28-Configurator/releases/tag/v0.7
[v0.6]: https://github.com/GaiusCassiusL/Starsector_Mikohime-Unofficial-Java28-Configurator/releases/tag/v0.6
[v0.5]: https://github.com/GaiusCassiusL/Starsector_Mikohime-Unofficial-Java28-Configurator/releases/tag/v0.5
[v0.4]: https://github.com/GaiusCassiusL/Starsector_Mikohime-Unofficial-Java28-Configurator/releases/tag/v0.4
[v0.3]: https://github.com/GaiusCassiusL/Starsector_Mikohime-Unofficial-Java28-Configurator/releases/tag/v0.3
[v0.2]: https://github.com/GaiusCassiusL/Starsector_Mikohime-Unofficial-Java28-Configurator/releases/tag/v0.2
[v0.1]: https://github.com/GaiusCassiusL/Starsector_Mikohime-Unofficial-Java28-Configurator/tree/v0.1
