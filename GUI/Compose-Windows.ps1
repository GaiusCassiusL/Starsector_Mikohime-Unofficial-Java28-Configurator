# The standalone sources mark GUI insertion points with inert REM or # comments.
# @gui inserts a block. @gui-replace keeps the original through @endgui only
# in the standalone version. Consume every named block once and fail closed.
function Expand-GuiSource {
    param([string]$Path, [hashtable]$Blocks)

    $output = [Collections.Generic.List[string]]::new()
    $replacing = $null
    foreach($line in [IO.File]::ReadAllLines($Path)){
        if($line -match '^\s*(?:rem|#) @gui(-replace)? ([A-Za-z]+)$'){
            $key = $Matches[2]
            if($replacing -or !$Blocks.ContainsKey($key)){
                throw "Nested, duplicate or unknown GUI block '$key' in $Path."
            }
            if($Matches[1]){ $replacing = $key }
            $output.Add($Blocks[$key])
            $Blocks.Remove($key)
        }elseif($line -match '^\s*(?:rem|#) @endgui$'){
            if(!$replacing){ throw "Unmatched @endgui in $Path." }
            $replacing = $null
        }elseif(!$replacing){
            $output.Add($line)
        }
    }
    if($replacing){ throw "Missing @endgui for '$replacing' in $Path." }
    return ($output -join [Environment]::NewLine) + [Environment]::NewLine
}

function Write-GuiScripts {
    param([string]$Package, [string]$Windows, [string]$Renderer)

    # Share one block table across all scripts. Consuming an entry twice is an error even across files.
    $blocks = Get-GuiBlocks $Renderer
    $paths = @("$Package\Configure_Me.cmd", "$Windows\Configurator.Environment.cmd",
        "$Windows\Configurator.Generation.cmd", "$Windows\AFAP.ps1", "$Windows\Configurator.Helpers.ps1")
    foreach($path in $paths){
        $rendered = Expand-GuiSource $path $blocks
        Save-Source $path $rendered
    }
    if($blocks.Count){ throw "Missing GUI insertion points for $($blocks.Keys -join ', ')." }
}
