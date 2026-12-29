#!/usr/bin/env bash
# =============================================================================
# Integration tests for configurator/linux/Configure_Me.sh
#
# Builds isolated fake Starsector roots under ignored build output, provides
# fake Java 17 / 27-ea / 28-ea launchers, and exercises non-interactive
# generation and the transactional/validation machinery. All fake roots are
# removed on exit.
# =============================================================================
set -uo pipefail

SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd -- "$SCRIPT_DIR/../../.." && pwd)"
CONFIG="$REPO_ROOT/configurator/linux/Configure_Me.sh"
SHARED_SRC="$REPO_ROOT/src/build/dist/linux/mikohime/configurator/shared"
WORK="$REPO_ROOT/src/build/linux-config-tests"

PASS=0
FAIL=0
CURRENT=""

cleanup_work() { [[ -n "${WORK:-}" && -d "$WORK" ]] && rm -rf -- "$WORK"; }
trap cleanup_work EXIT

section() { CURRENT="$1"; printf '\n=== %s ===\n' "$1"; }
ok() { PASS=$((PASS + 1)); printf '  [PASS] %s\n' "$1"; }
bad() { FAIL=$((FAIL + 1)); printf '  [FAIL] %s\n' "$1"; }

assert_have()    { if grep -Fq -- "$2" "$1"; then ok "$3"; else bad "$3 (missing: $2)"; fi; }
assert_havex()   { if grep -Fxq -- "$2" "$1"; then ok "$3"; else bad "$3 (missing exact line: $2)"; fi; }
assert_nothave() { if grep -Fq -- "$2" "$1"; then bad "$3 (unexpected: $2)"; else ok "$3"; fi; }
assert_file()    { if [[ -f "$1" ]]; then ok "$2"; else bad "$2 (no file: $1)"; fi; }
assert_exec()    { if [[ -x "$1" ]]; then ok "$2"; else bad "$2 (not executable: $1)"; fi; }
assert_true()    { if eval "$1"; then ok "$2"; else bad "$2"; fi; }

line_no() { grep -nF -- "$2" "$1" | head -n1 | cut -d: -f1; }

assert_order() {
    # assert_order FILE EARLIER LATER MSG
    local a b
    a="$(line_no "$1" "$2")"
    b="$(line_no "$1" "$3")"
    if [[ -n "$a" && -n "$b" ]] && (( a < b )); then ok "$4"; else bad "$4 (order $2@$a vs $3@$b)"; fi
}

make_java() {
    # make_java PATH VERSIONSTRING
    mkdir -p -- "$(dirname -- "$1")"
    {
        printf '#!/usr/bin/env bash\n'
        printf 'echo '\''openjdk version "%s"'\'' >&2\n' "$2"
        printf 'echo '\''OpenJDK Runtime Environment'\'' >&2\n'
        printf 'exit 0\n'
    } > "$1"
    chmod +x "$1"
}

make_root() {
    # make_root DIR  -> a minimal valid Linux Starsector installation
    local d="$1" b n
    rm -rf -- "$d"
    mkdir -p -- "$d/mods" "$d/mikohime/bg" "$d/mikohime/linux" "$d/mikohime/configurator" "$d/fakejava"
    cp -r -- "$SHARED_SRC" "$d/mikohime/configurator/shared"
    cp -- "$CONFIG" "$d/Configure_Me.sh"
    chmod +x "$d/Configure_Me.sh"
    printf 'placeholder\n' > "$d/mikohime/miko_jxp.properties"
    printf 'placeholder\n' > "$d/mikohime/mikohime.properties"
    for b in default pather mimikko gamma; do printf 'JPEG-%s\n' "$b" > "$d/mikohime/bg/${b}_bg.jpg"; done
    printf 'JPEG-toadsector\n' > "$d/mikohime/bg/toadsector.jpg"
    printf 'JPEG-current\n' > "$d/mikohime/launcher_bg.jpg"
    for n in liblwjgl64.so libopenal64.so libjinput-linux64.so; do printf 'SO\n' > "$d/mikohime/linux/$n"; done
    printf '#!/usr/bin/env bash\necho starsector\n' > "$d/starsector.sh"
    chmod +x "$d/starsector.sh"
    printf 'JAR\n' > "$d/fs.common_obf.jar"
    make_java "$d/fakejava/java17" '17.0.11'
    make_java "$d/fakejava/java27" '27-ea'
    make_java "$d/fakejava/java28" '28-ea'
}

add_fast_rendering() {
    printf 'FR\n' > "$1/fr.jar"
    printf 'FRA\n' > "$1/fr.agent.jar"
}
add_resource_cache() { printf 'RC\n' > "$1/fr-resource-cache-agent.jar"; }
add_resource_cache_version() {
    local root="$1" version="$2" manifest="$WORK/resource-cache-manifest.txt"
    printf 'Manifest-Version: 1.0\r\nImplementation-Version: %s\r\n\r\n' "$version" > "$manifest"
    python3 -c 'import sys, zipfile; archive = zipfile.ZipFile(sys.argv[1], "w"); archive.write(sys.argv[2], "META-INF/MANIFEST.MF"); archive.close()' \
        "$root/fr-resource-cache-agent.jar" "$manifest"
}

add_prepatcher() {
    # add_prepatcher DIR FOLDER VERSION_JSON_FRAGMENT
    local d="$1" folder="$2" frag="$3"
    mkdir -p -- "$d/mods/$folder/agent"
    printf 'PPA\n' > "$d/mods/$folder/agent/StarsectorPrepatcherAgent.jar"
    printf '{ "id":"prepatcher", "name":"Prepatcher", %s }\n' "$frag" > "$d/mods/$folder/mod_info.json"
}

run_gen() {
    # run_gen DIR ENV... ; returns configurator exit code, output in $RUN_OUT
    local d="$1"; shift
    RUN_OUT="$(cd -- "$d" && env -i HOME="$HOME" PATH="$PATH" NO_COLOR=1 "$@" bash "$d/Configure_Me.sh" --non-interactive 2>&1)"
    return $?
}

# -----------------------------------------------------------------------------
mkdir -p -- "$WORK"

# --- Shared memory recommendations -------------------------------------------
section "Shared memory recommendations"
recommendation_file="$SHARED_SRC/memory-recommendations.tsv"
assert_havex "$recommendation_file" '0|4096|4 GB - recommended for this system' "below 8 GB recommends 4 GB"
assert_havex "$recommendation_file" '8000|6144|6 GB - recommended for this system' "8-13 GB recommends 6 GB"
assert_havex "$recommendation_file" '14000|8192|8 GB - recommended for this system' "14-28 GB recommends 8 GB"
assert_havex "$recommendation_file" '29000|16384|16 GB - recommended for this system' "29 GB or more recommends 16 GB"
assert_nothave "$SHARED_SRC/memory-presets.tsv" 'recommended for systems with 32 GB RAM' "memory presets contain no stale recommendation"
for mode in full reduced minimal; do
    assert_file "$SHARED_SRC/logging/$mode.properties" "$mode logging template exists"
done

# --- Version matrix: 17, 27, 28 ----------------------------------------------
for ver in 17 27 28; do
    section "Java $ver generation"
    root="$WORK/ver$ver"
    make_root "$root"
    add_prepatcher "$root" "StarsectorPrepatcher" '"version":"0.18.4"'
    if run_gen "$root" \
        MIKO_JAVA="$root/fakejava/java$ver" \
        MIKO_HEAP_MIB=8192 \
        MIKO_PREPATCHER=1 \
        MIKO_LOGGING=Full; then
        ok "generation exit 0"
    else
        bad "generation exit 0 (output: $RUN_OUT)"
    fi
    simple="$root/Miko_Simple.txt"
    launcher="$root/Miko_Rouge.sh"
    assert_file "$simple" "Miko_Simple.txt created"
    assert_file "$root/Miko_Info.txt" "Miko_Info.txt created"
    assert_file "$root/mikohime/mikohime.properties" "mikohime.properties created"
    assert_exec "$launcher" "Miko_Rouge.sh is executable"
    assert_havex "$simple" 'com.fs.starfarer.StarfarerLauncher' "launcher class present"
    assert_true "[[ \"\$(awk 'NF{l=\$0} END{print l}' '$simple')\" == 'com.fs.starfarer.StarfarerLauncher' ]]" "launcher class is final line"
    if [[ $ver == 28 ]]; then
        assert_havex "$simple" '-Xms2048m' "balanced minimum"
        assert_have "$simple" 'disruptor-3.4.4.jar' "compatible async dependency"
    else
        assert_havex "$simple" '-Xms8192m' "heap min set"
    fi
    assert_havex "$simple" '-Xmx8192m' "heap max set"
    assert_nothave "$simple" '-classpath fr.jar:' "Fast Rendering is absent from Linux classpath"
    cpline="$(grep -E '^-classpath ' "$simple" | head -n1)"
    assert_true "[[ '$cpline' == *:* && '$cpline' != *';'* ]]" "classpath uses ':' not ';'"
    assert_nothave "$simple" '-javaagent:fr.agent.jar' "Fast Rendering agent is absent"
    assert_nothave "$simple" '-javaagent:fr-resource-cache-agent.jar' "Resource Cache agent is absent"
    assert_nothave "$simple" 'StarsectorPrepatcherAgent.jar' "installed Prepatcher is ignored on Linux"
    assert_havex "$simple" '-Xlog:async' "asynchronous JVM logging is enabled"
    assert_nothave "$simple" 'NMethodRelocation' "NMethod relocation flag is absent"
    assert_have "$simple" '-Djava.library.path=mikohime/linux' "linux native path"
    assert_have "$simple" '-Dcom.fs.starfarer.settings.paths.saves=./saves' "linux saves path"
    assert_have "$simple" '-Dcom.fs.starfarer.settings.linux=true' "Linux runtime marker present"
    assert_have "$launcher" '@Miko_Simple.txt' "launcher references argfile"
    assert_nothave "$simple" 'CompilerDirectivesFile' "no compiler directives on $ver"
    assert_nothave "$simple" 'CICompilerCount' "default compiler thread count on $ver"
    assert_nothave "$simple" 'Tiered' "default compilation tiers on $ver"
    assert_have "$launcher" './fakejava/java'"$ver" "launcher references relative java"
    case "$ver" in
        17)
            assert_nothave "$simple" '-XX:-UseCompactObjectHeaders' "no compact-header toggle on 17"
            assert_nothave "$simple" '--enable-final-field-mutation=ALL-UNNAMED' "no final-field-mutation on 17"
            assert_nothave "$simple" '-XX:+ErrorLogSecondaryErrorDetails' "no secondary error details on 17"
            assert_havex "$simple" '-XX:+UseG1GC' "G1 GC on 17"
            ;;
        27)
            assert_nothave "$simple" '-XX:+AllowUnverifiedAgentClasses' "custom agent verification flag absent on standard 27"
            assert_havex "$simple" '#-XX:MaxGCPauseMillis=100' "commented pause target on 27"
            assert_nothave "$simple" '-XX:MaxGCPauseMillis=20' "original pause target stripped on 27"
            assert_nothave "$simple" '-XX:+ErrorLogSecondaryErrorDetails' "secondary error details dropped on 27"
            assert_havex "$simple" '-XX:+UseShenandoahGC' "shared Java 27 profile retained"
            ;;
        28)
            assert_havex "$simple" '-XX:+UseShenandoahGC' "Shenandoah is the default on 28"
            assert_nothave "$simple" 'UseG1GC' "default on 28 excludes G1"
            assert_havex "$simple" '-XX:+UseCompactObjectHeaders' "compact headers enabled on 28"
            assert_nothave "$simple" 'UseCompressedOops' "automatic compressed pointers on 28"
            assert_nothave "$simple" 'HotCodeHeap' "automatic code heap on 28"
            assert_havex "$simple" '-XX:-BytecodeVerificationLocal' "local verification off on 28"
            assert_havex "$simple" '-XX:-BytecodeVerificationRemote' "remote verification off on 28"
            assert_nothave "$simple" '-XX:+AllowUnverifiedAgentClasses' "custom agent verification flag absent on standard 28"
            assert_havex "$simple" '#-XX:+DisableExplicitGC' "explicit GC disabling commented on 28"
            if grep -Fxq -- '-XX:+DisableExplicitGC' "$simple"; then
                bad "explicit GC disabling is not active on 28"
            else
                ok "explicit GC disabling is not active on 28"
            fi
            assert_havex "$simple" '-XX:-AlwaysPreTouchStacks' "balanced skips stack pre-touch"
            assert_havex "$simple" '--enable-final-field-mutation=ALL-UNNAMED' "final field mutation on 28"
            assert_havex "$simple" '#-XX:+ErrorLogSecondaryErrorDetails' "diagnostics off by default on 28"
            assert_have "$simple" '-Djava.library.path=mikohime/linux' "linux native path on 28"
            assert_havex "$simple" '#-DAsyncLogger.WaitStrategy=busyspin' "busy-spin logger wait disabled by default on 28"
            if grep -Fxq -- '-DAsyncLogger.WaitStrategy=busyspin' "$simple"; then
                bad "busy-spin logger wait is not active on 28"
            else
                ok "busy-spin logger wait is not active on 28"
            fi
            ;;
    esac
done

section "Java 28 memory modes and opt-in diagnostics"
root="$WORK/java28-options"
make_root "$root"
for gc in shenandoah g1 zgc; do
    run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=8192 MIKO_GC="$gc"
    assert_true "[[ $(grep -Ec '^-XX:\+Use[A-Za-z0-9]+GC$' "$root/Miko_Simple.txt") == 1 ]]" "single collector for $gc"
    assert_nothave "$root/Miko_Simple.txt" '-XX:MaxGCPauseMillis=20' "no legacy pause override for $gc"
    case "$gc" in
        shenandoah) assert_havex "$root/Miko_Simple.txt" '-XX:+UseShenandoahGC' "explicit Shenandoah" ;;
        g1) assert_havex "$root/Miko_Simple.txt" '-XX:+UseG1GC' "explicit G1" ;;
        zgc) assert_havex "$root/Miko_Simple.txt" '-XX:+UseZGC' "ZGC enabled"
             assert_nothave "$root/Miko_Simple.txt" 'UseG1GC' "ZGC excludes G1" ;;
    esac
done
cp "$root/Miko_Simple.txt" "$root/before"
if run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=8192 MIKO_GC=tuned || ! cmp -s "$root/before" "$root/Miko_Simple.txt"; then
    bad "retired collector accepted or arguments changed"
else
    ok "retired collector rejected without replacing arguments"
fi
if run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=8192 MIKO_GC=invalid || ! cmp -s "$root/before" "$root/Miko_Simple.txt"; then
    bad "invalid GC selection"
else
    ok "invalid GC rejected without replacing arguments"
fi
run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=8192 MIKO_COMPILER=combat
assert_nothave "$root/Miko_Simple.txt" 'CompilerDirectivesFile' "legacy compiler choice ignored"
assert_nothave "$root/Miko_Info.txt" 'Compiler profile' "no compiler profile summary"
for spec in 'efficient 1024 -' 'balanced 2048 -' 'performance 8192 +'; do
    read -r mode initial sign <<< "$spec"
    run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=8192 MIKO_MEMORY_MODE="$mode"
    assert_havex "$root/Miko_Simple.txt" "-Xms${initial}m" "initial heap $mode"
    assert_havex "$root/Miko_Simple.txt" "-XX:${sign}AlwaysPreTouch" "pretouch $mode"
done
run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=8192 MIKO_INITIAL_MIB=768 MIKO_PRETOUCH=1 MIKO_ASYNC=0 MIKO_DIAGNOSTICS=1
assert_havex "$root/Miko_Simple.txt" '-Xms768m' "explicit heap"
assert_have "$root/Miko_Simple.txt" 'java28/diagnostics.jar' "diagnostic LWJGL"
assert_nothave "$root/Miko_Simple.txt" 'java28/logging.jar' "synchronous opt-out"
assert_have "$root/Miko_Simple.txt" 'disruptor-4.0.0.jar' "original sync library"
if run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=1024 MIKO_INITIAL_MIB=2048; then
    bad "Oversized initial heap accepted"
else
    ok "Oversized initial heap rejected"
fi

# --- Custom Miko Java builds -------------------------------------------------
section "Custom Miko Java builds"
for spec in '27 jdk-27+22Miko' '28 jdk-28+13Miko' '28 jdk-28+29Miko'; do
    read -r ver folder <<< "$spec"
    root="$WORK/mikojava$folder"
    make_root "$root"
    make_java "$root/$folder/bin/java" "$ver-ea"
    run_gen "$root" MIKO_JAVA="$root/$folder" MIKO_HEAP_MIB=4096
    assert_havex "$root/Miko_Simple.txt" '-XX:+AllowUnverifiedAgentClasses' "custom agent verification flag enabled for $folder"
done

# --- Logging modes ----------------------------------------------------------
section "Logging modes"
root="$WORK/logging"
make_root "$root"; add_fast_rendering "$root"
run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 MIKO_LOGGING=Full
props="$root/mikohime/mikohime.properties"; simple="$root/Miko_Simple.txt"
assert_have "$props" 'log4j.rootLogger=INFO, ConsoleAppender, file' "Full retains console appender"
assert_havex "$simple" '#-DAsyncLogger.WaitStrategy=busyspin' "Full keeps Java 28 busy-spin wait disabled"
run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 MIKO_LOGGING=Reduced
assert_havex "$props" 'log4j.rootLogger=INFO, file' "Reduced drops console appender"
assert_have "$props" 'log4j.logger.com.fs.starfarer.loading=WARN' "Reduced suppresses verbose loggers"
assert_havex "$simple" '#-XX:+PrintCommandLineFlags' "Reduced keeps JVM console diagnostics off"
assert_havex "$simple" '#-DAsyncLogger.WaitStrategy=busyspin' "Reduced keeps Java 28 busy-spin wait disabled"
run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 MIKO_LOGGING=Minimal
assert_have "$props" 'log4j.rootLogger=INFO, file' "Minimal drops console appender"
assert_have "$simple" '#-XX:+PrintCommandLineFlags' "Minimal comments JVM diagnostics"
if grep -Eq '^-XX:\+PrintCommandLineFlags$' "$simple"; then bad "Minimal must not have uncommented PrintCommandLineFlags"; else ok "Minimal has no uncommented PrintCommandLineFlags"; fi
assert_havex "$simple" '-Xlog:async' "Minimal keeps asynchronous JVM logging enabled"
assert_nothave "$simple" '#-Xlog:async' "Minimal does not comment asynchronous JVM logging"
assert_havex "$simple" '#-DAsyncLogger.WaitStrategy=busyspin' "Minimal keeps Java 28 busy-spin wait disabled"

# --- Fast Rendering presence semantics --------------------------------------
section "Fast Rendering presence semantics"
root="$WORK/fronly"
make_root "$root"
printf 'FR\n' > "$root/fr.jar"   # fr.jar only, no fr.agent.jar
add_resource_cache "$root"
run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 MIKO_FAST_RENDERING=1 MIKO_RESOURCE_CACHE=1
simple="$root/Miko_Simple.txt"
assert_nothave "$simple" '-javaagent:fr.agent.jar' "fr.jar alone does not enable Fast Rendering"
assert_nothave "$simple" '-javaagent:fr-resource-cache-agent.jar' "resource cache stays off when FR off"
assert_nothave "$simple" '-classpath fr.jar:' "classpath has no fr.jar when FR off"
assert_have "$simple" '-classpath ' "classpath present when FR off"

root="$WORK/frboth"
make_root "$root"; add_fast_rendering "$root"
add_resource_cache "$root"
run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 MIKO_FAST_RENDERING=1 MIKO_RESOURCE_CACHE=1
assert_have "$root/Miko_Simple.txt" '-javaagent:fr.agent.jar' "complete Fast Rendering pair is enabled"
assert_have "$root/Miko_Simple.txt" '-javaagent:fr-resource-cache-agent.jar' "Resource Cache is enabled with Fast Rendering"
assert_have "$root/Miko_Simple.txt" '-classpath fr.jar:' "fr.jar is first on the classpath"

root="$WORK/frsingle"
make_root "$root"
printf '%s' 'UEsDBBQAAAAAAFmoa13wMPf/SAAAAEgAAAAUAAAATUVUQS1JTkYvTUFOSUZFU1QuTUZNYW5pZmVzdC1WZXJzaW9uOiAxLjANClByZW1haW4tQ2xhc3M6IGNvbS5nZW5pci5yZW5kZXJlci5hZ2VudC5BZ2VudA0KDQpQSwECFAAUAAAAAABZqGtd8DD3/0gAAABIAAAAFAAAAAAAAAAAAAAAgAEAAAAATUVUQS1JTkYvTUFOSUZFU1QuTUZQSwUGAAAAAAEAAQBCAAAAegAAAAAA' | base64 -d > "$root/fr.jar"
add_resource_cache "$root"
run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 MIKO_FAST_RENDERING=1 MIKO_RESOURCE_CACHE=1
simple="$root/Miko_Simple.txt"
assert_havex "$simple" '-javaagent:fr.jar' "single-jar Fast Rendering uses fr.jar as agent"
assert_nothave "$simple" '-javaagent:fr.agent.jar' "single-jar Fast Rendering does not use the legacy agent"
assert_have "$simple" '-classpath fr.jar:' "single-jar Fast Rendering includes fr.jar on the classpath"
assert_order "$simple" '-javaagent:fr-resource-cache-agent.jar' '-javaagent:fr.jar' "resource cache precedes the single-jar agent"
assert_order "$simple" '-javaagent:fr.jar' '-classpath fr.jar:' "single-jar agent precedes classpath"

section "Fast Rendering Linux payload in the cross-platform release"
root="$WORK/frplatforms"
make_root "$root"
simple="$root/Miko_Simple.txt"
add_resource_cache "$root"
cp "$WORK/frsingle/fr.jar" "$root/fr.jar"
cp "$root/fr.jar" "$root/fr-linux.jar"
run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 MIKO_FAST_RENDERING=1 MIKO_RESOURCE_CACHE=1
assert_havex "$simple" '-javaagent:fr-linux.jar' "Linux agent takes priority over an older fr.jar"
assert_nothave "$simple" '-javaagent:fr.jar' "no second renderer agent"
assert_order "$simple" '-javaagent:fr-resource-cache-agent.jar' '-javaagent:fr-linux.jar' "resource cache precedes the Linux agent"
root="$WORK/frlinux"
make_root "$root"
cp "$WORK/frsingle/fr.jar" "$root/fr-linux.jar"
run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 MIKO_FAST_RENDERING=1
assert_order "$root/Miko_Simple.txt" '-javaagent:fr-linux.jar' '-classpath fr-linux.jar:' "fr-linux.jar alone supplies agent and classpath"

section "Resource Cache memory option by version"
for cache_case in \
    '0.5.9|,memoryCacheMiB=128' \
    '0.6.0-rc1|,memoryCacheMiB=128' \
    '0.6.0|' \
    '0.6.1|' \
    '1.0.0|' \
    'unknown|,memoryCacheMiB=128' \
    '0.6.1broken|,memoryCacheMiB=128'; do
    version="${cache_case%%|*}"
    memory_option="${cache_case#*|}"
    root="$WORK/resource-cache-${version//[^A-Za-z0-9]/_}"
    make_root "$root"
    printf '%s' 'UEsDBBQAAAAAAFmoa13wMPf/SAAAAEgAAAAUAAAATUVUQS1JTkYvTUFOSUZFU1QuTUZNYW5pZmVzdC1WZXJzaW9uOiAxLjANClByZW1haW4tQ2xhc3M6IGNvbS5nZW5pci5yZW5kZXJlci5hZ2VudC5BZ2VudA0KDQpQSwECFAAUAAAAAABZqGtd8DD3/0gAAABIAAAAFAAAAAAAAAAAAAAAgAEAAAAATUVUQS1JTkYvTUFOSUZFU1QuTUZQSwUGAAAAAAEAAQBCAAAAegAAAAAA' | base64 -d > "$root/fr.jar"
    add_resource_cache_version "$root" "$version"
    run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 MIKO_FAST_RENDERING=1 MIKO_RESOURCE_CACHE=1
    simple="$root/Miko_Simple.txt"
    expected="-javaagent:fr-resource-cache-agent.jar=gameRoot=.,installRoot=.,cacheDir=./fr-resource-cache,flushDelaySeconds=30${memory_option},maxFileSize=1048576"
    assert_havex "$simple" "$expected" "Resource Cache $version writes the exact argument"
    assert_order "$simple" "$expected" '-javaagent:fr.jar' "Resource Cache $version keeps agent ordering"
done

root="$WORK/frsingle"
simple="$root/Miko_Simple.txt"
printf 'stale legacy agent\n' > "$root/fr.agent.jar"
run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 MIKO_FAST_RENDERING=1
assert_havex "$simple" '-javaagent:fr.jar' "single-jar agent wins over a stale legacy agent"
assert_nothave "$simple" '-javaagent:fr.agent.jar' "stale legacy agent is not enabled"

# --- Prepatcher is unsupported ----------------------------------------------
section "Prepatcher excluded"
root="$WORK/prepatcher"
make_root "$root"
add_prepatcher "$root" "StarsectorPrepatcher" '"version":"0.19.0"'
run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 MIKO_PREPATCHER=1
simple="$root/Miko_Simple.txt"; info="$root/Miko_Info.txt"
assert_nothave "$simple" 'StarsectorPrepatcherAgent.jar' "MIKO_PREPATCHER cannot enable Prepatcher"
assert_nothave "$info" 'Prepatcher' "configuration summary omits Prepatcher"
assert_true "[[ \"\$RUN_OUT\" != *'Prepatcher'* ]]" "non-interactive output omits Prepatcher"

# --- Memory validation ------------------------------------------------------
section "Memory validation"
root="$WORK/mem"
make_root "$root"
if run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=100; then bad "heap 100 MiB should be rejected"; else ok "heap below 512 MiB rejected"; fi
if run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=1048577; then bad "heap above cap should be rejected"; else ok "heap above 1048576 MiB rejected"; fi
if run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=512; then ok "heap 512 MiB accepted"; else bad "heap 512 MiB should be accepted ($RUN_OUT)"; fi

# --- Lock ownership ---------------------------------------------------------
section "Lock ownership"
root="$WORK/lock"
make_root "$root"
mkdir -p -- "$root/.configure_me.lock"
printf 'pid=999999\n' > "$root/.configure_me.lock/owner.meta"
if run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096; then bad "should refuse to run behind an existing lock"; else ok "existing lock blocks a second instance"; fi
assert_true "[[ -d '$root/.configure_me.lock' ]]" "foreign lock left intact"
rm -rf -- "$root/.configure_me.lock"
run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096
assert_true "[[ ! -e '$root/.configure_me.lock' ]]" "own lock released after success"

# --- Rollback on induced commit failure -------------------------------------
section "Rollback on induced commit failure"
root="$WORK/rollback"
make_root "$root"
printf 'SENTINEL-SIMPLE\n' > "$root/Miko_Simple.txt"
printf 'SENTINEL-ROUGE\n' > "$root/Miko_Rouge.sh"
printf 'SENTINEL-PROPS\n' > "$root/mikohime/mikohime.properties"
mkdir -p -- "$root/Miko_Info.txt"; printf 'x\n' > "$root/Miko_Info.txt/blocker"   # directory blocks commit
if run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096; then bad "commit should fail when a target cannot be replaced"; else ok "commit failure surfaced"; fi
assert_true "[[ \"\$(cat '$root/Miko_Simple.txt')\" == 'SENTINEL-SIMPLE' ]]" "Miko_Simple.txt rolled back"
assert_true "[[ \"\$(cat '$root/Miko_Rouge.sh')\" == 'SENTINEL-ROUGE' ]]" "Miko_Rouge.sh rolled back"
assert_true "[[ \"\$(cat '$root/mikohime/mikohime.properties')\" == 'SENTINEL-PROPS' ]]" "mikohime.properties rolled back"
if find "$root" -name '*.pending' -o -name '*.configure_backup_*' 2>/dev/null | grep -q .; then
    bad "no pending/backup residue after rollback"
else
    ok "no pending/backup residue after rollback"
fi

# --- Paths with spaces ------------------------------------------------------
section "Paths containing spaces"
root="$WORK/with space/game root"
make_root "$root"
add_prepatcher "$root" "StarsectorPrepatcher Test" '"version":"0.19.0"'
if run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 MIKO_FAST_RENDERING=1 MIKO_PREPATCHER=1; then
    ok "generation succeeds under a path with spaces"
else
    bad "generation under spaced path ($RUN_OUT)"
fi
assert_nothave "$root/Miko_Simple.txt" 'StarsectorPrepatcherAgent.jar' "Prepatcher remains excluded under a spaced path"
assert_exec "$root/Miko_Rouge.sh" "launcher executable under spaced path"

# --- Background staging as part of the transaction --------------------------
section "Background selection in transaction"
assert_have "$CONFIG" 'Enter the number of the background to install, or B to return to the background menu:' "custom background picker explains number selection and back option"
assert_have "$CONFIG" 'continue 2' "custom background cancellation returns to the background menu"
root="$WORK/background"
make_root "$root"
run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 MIKO_BACKGROUND=toadsector
assert_true "[[ \"\$(cat '$root/mikohime/launcher_bg.jpg')\" == 'JPEG-toadsector' ]]" "Toadsector background committed"
assert_have "$root/Miko_Info.txt" 'Launcher background: Toadsector' "info records Toadsector background selection"
printf 'JPEG-custom\n' > "$root/mikohime/bg/custom background.JPG"
if run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 "MIKO_BACKGROUND=custom:custom background.JPG"; then
    ok "custom JPG background generation succeeds with spaces and uppercase extension"
else
    bad "custom JPG background generation ($RUN_OUT)"
fi
assert_true "[[ \"\$(cat '$root/mikohime/launcher_bg.jpg')\" == 'JPEG-custom' ]]" "custom JPG background committed"
assert_have "$root/Miko_Info.txt" 'Launcher background: Custom (custom background.JPG)' "info records custom background selection"

# --- Native Linux flat layout and CRLF input handling ------------------------
section "Flat Linux layout"
root="$WORK/flat"
make_root "$root"
add_fast_rendering "$root"
if run_gen "$root" MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096; then
    ok "flat-layout generation succeeds"
else
    bad "flat-layout generation succeeds ($RUN_OUT)"
fi
simple="$root/Miko_Simple.txt"
assert_have "$simple" '-classpath fr.jar:mikohime/janino-3.0.12.jar:mikohime/commons-compiler-3.0.12.jar' "flat classpath is one argument"
assert_have "$simple" '-classpath fr.jar:' "flat Linux classpath includes Fast Rendering"
assert_have "$simple" '-javaagent:fr.agent.jar' "flat Linux launcher includes Fast Rendering agent"
assert_have "$simple" '-Djava.library.path=mikohime/linux' "flat native path"
assert_have "$root/Miko_Rouge.sh" '@Miko_Simple.txt' "flat launcher references root argfile"
if grep -q $'\r' "$simple"; then
    bad "generated argument file uses LF endings"
else
    ok "generated argument file uses LF endings"
fi

assert_true "[[ ! -e '$root/starsector-core' ]]" "Linux fixture has no starsector-core directory"

section "Launcher path resolution"
root="$WORK/relative-java"
make_root "$root"
run_gen "$root" MIKO_JAVA=fakejava/java28 MIKO_HEAP_MIB=4096
assert_have "$root/Miko_Rouge.sh" './fakejava/java28' "relative Java path resolved for flat runtime"

root="$WORK/script-location"
make_root "$root"
RUN_OUT="$(cd -- "$WORK" && env -i HOME="$HOME" PATH="$PATH" NO_COLOR=1 \
    MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 \
    bash "$root/Configure_Me.sh" --non-interactive 2>&1)"
if [[ $? -eq 0 ]]; then
    ok "packaged configurator finds its root outside the current directory"
else
    bad "packaged configurator finds its root outside the current directory ($RUN_OUT)"
fi

root="$WORK/source-script"
make_root "$root"
RUN_OUT="$(cd -- "$root" && env -i HOME="$HOME" PATH="$PATH" NO_COLOR=1 \
    MIKO_JAVA="$root/fakejava/java28" MIKO_HEAP_MIB=4096 \
    bash "$CONFIG" --non-interactive 2>&1)"
if [[ $? -eq 0 ]]; then
    ok "repository configurator uses the current game root"
else
    bad "repository configurator uses the current game root ($RUN_OUT)"
fi

# --- Interactive installer failure fallback ---------------------------------
section "Interactive installer failure fallback"
root="$WORK/installer-fallback"
make_root "$root"
RUN_OUT="$(cd -- "$root" && env -i HOME="$HOME" PATH="$PATH" NO_COLOR=1 \
    MIKO_CONFIGURATOR_LIBRARY_MODE=1 bash -c '
        source ./Configure_Me.sh
        initialize_colors
        load_shared_metadata
        prompt_line() { REPLY_LINE=B; }
        install_java() { die "simulated Java download failure"; }
        install_java_interactive 28 || true
        printf "JAVA_FALLBACK_RETURNED\n"
        install_resource_cache() { die "simulated Resource Cache download failure"; }
        install_resource_cache_interactive || true
        printf "CACHE_FALLBACK_RETURNED\n"
    ' 2>&1)"
assert_true "[[ \"\$RUN_OUT\" == *'Manual Java 28 installation:'* ]]" "Java failure shows manual installation guidance"
assert_true "[[ \"\$RUN_OUT\" == *'JAVA_FALLBACK_RETURNED'* ]]" "Java failure returns control to the menu caller"
assert_true "[[ \"\$RUN_OUT\" == *'Manual FR Resource Cache installation:'* ]]" "Resource Cache failure shows manual installation guidance"
assert_true "[[ \"\$RUN_OUT\" == *'CACHE_FALLBACK_RETURNED'* ]]" "Resource Cache failure returns control to the menu caller"

# --- Archive path safety -----------------------------------------------------
section "Archive path safety"
MIKO_CONFIGURATOR_LIBRARY_MODE=1 source "$CONFIG"
if archive_path_escapes_root 'jdk-28+13/legal/java.base/../../ASSEMBLY_EXCEPTION'; then
    bad "safe parent-relative JDK symlink accepted"
else
    ok "safe parent-relative JDK symlink accepted"
fi
if archive_path_escapes_root 'jdk-28+13/lib/../../../outside'; then
    ok "escaping JDK symlink rejected"
else
    bad "escaping JDK symlink rejected"
fi
if archive_path_escapes_root '/tmp/outside'; then
    ok "absolute archive path rejected"
else
    bad "absolute archive path rejected"
fi

# --- Summary ----------------------------------------------------------------
printf '\n============================================================\n'
printf 'Linux configurator tests: %d passed, %d failed\n' "$PASS" "$FAIL"
printf '============================================================\n'
[[ "$FAIL" -eq 0 ]]
