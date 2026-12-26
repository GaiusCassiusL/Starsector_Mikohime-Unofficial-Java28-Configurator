# Test fixtures need the same major as the Java 28 preset. Java 21 builds the runtime.
$ErrorActionPreference='Stop'
$jdk=$env:MIKO_JDK28
if(!$jdk){$jdk=$env:JAVA_HOME}
if(!$jdk -or !(Test-Path -LiteralPath "$jdk\bin\jlink.exe") -or
    !(Test-Path -LiteralPath "$jdk\bin\javac.exe") -or
    !(Select-String -LiteralPath "$jdk\release" -Pattern '^JAVA_VERSION="28([.+-]|")' -Quiet)){
    throw 'Set MIKO_JDK28 to a full Windows x64 JDK 28 for GUI tests.'
}
(Resolve-Path -LiteralPath $jdk).Path
