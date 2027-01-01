# Exercise a real Windows image replacement without touching a game installation.
$ErrorActionPreference='Stop'
$fixture=Join-Path $PSScriptRoot ('Update test '+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path "$fixture\candidate"
Copy-Item -LiteralPath "$PSScriptRoot\bin\GuiTests.exe" -Destination "$fixture\Mikohime.exe"
$program=@"
using System.IO;
using System.Reflection;
[assembly: AssemblyProduct("Mikohime")]
[assembly: AssemblyVersion("9.8.7.0")]
[assembly: AssemblyInformationalVersion("9.8.7")]
class Probe
{
    static void Main()
    {
        File.WriteAllText("updated.tmp", Assembly.GetExecutingAssembly().Location);
        File.Move("updated.tmp", "updated.txt");
    }
}
"@
$program | Set-Content -LiteralPath "$fixture\candidate\Probe.cs" -Encoding ascii
$next="$fixture\candidate\Mikohime.exe"
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /target:winexe "/out:$next" "$fixture\candidate\Probe.cs"
if($LASTEXITCODE){throw 'Update fixture compilation failed.'}
& "$fixture\Mikohime.exe" --app-update $next | Out-Null
if($LASTEXITCODE -or (Get-Content -LiteralPath "$PSScriptRoot\obj\test.log" -Tail 1) -ne 'DONE'){
    throw 'The Mikohime self-update test failed.'
}
