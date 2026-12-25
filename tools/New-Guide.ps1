param([Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$docs=Join-Path $root 'docs\installation'
$html=[IO.File]::ReadAllText("$docs\layout.html")
# The two GitHub guides use a small deliberate Markdown subset.
function Convert-GuideText([string]$line) {
    $escaped=[Net.WebUtility]::HtmlEncode($line)
    $escaped=$escaped -replace '\*\*([^*]+)\*\*','<strong>$1</strong>'
    return ($escaped -replace '\[([^\]]+)\]\((https://[^\s)"]+)\)','<a href="$2">$1</a>')
}
function Convert-Guide([string]$file) {
    $intro=''
    $sections=@()
    foreach ($line in [IO.File]::ReadAllLines($file)) {
        if (!$line.Trim()) { continue }
        if ($line -match '^# (.+)$') { $intro+="<h1>$(Convert-GuideText $Matches[1])</h1>"; continue }
        if ($line -match '^## (.+)$') {
            $section=@{Title=(Convert-GuideText $Matches[1]);Images='';Body=''}
            $sections+=$section
            continue
        }
        if ($line -match '^!\[([^\]]+)\]\(\.\./screenshots/([a-z0-9-]+)\.(png|svg)\)$') {
            $alt=[Net.WebUtility]::HtmlEncode($Matches[1])
            $ext=$Matches[3]
            $source=Join-Path "$root\docs\screenshots" ($Matches[2]+'.'+$ext)
            $encoded=[Convert]::ToBase64String([IO.File]::ReadAllBytes($source))
            $type=if ($ext -eq 'svg') {'svg+xml'} else {'png'}
            $section.Images+='<img alt="'+$alt+'" src="data:image/'+$type+';base64,'+$encoded+'">'
            continue
        }
        if ($line.StartsWith('![')) { throw "Invalid illustration in $file" }
        $p='<p>'+(Convert-GuideText $line)+'</p>'
        if (!$sections.Count) { $intro+=$p } else { $section.Body+=$p }
    }
    foreach ($s in $sections) {
        $media=if ($s.Images) { '<aside>'+$s.Images+'</aside>' } else {''}
        $intro+='<section>'+$media+'<h2>'+$s.Title+'</h2>'+$s.Body+'</section>'
    }
    return $intro
}
$html=$html.Replace('@@ru@@',(Convert-Guide "$docs\README.ru.md")).Replace('@@en@@',(Convert-Guide "$docs\README.md"))
$bytes=[Text.Encoding]::UTF8.GetBytes($html)
[IO.File]::WriteAllBytes((Join-Path $Destination 'START-HERE.html'),$bytes)
$out=[IO.File]::Create((Join-Path $Destination 'Guide.gz'))
try {
    $zip=[IO.Compression.GZipStream]::new($out,[IO.Compression.CompressionMode]::Compress)
    try { $zip.Write($bytes,0,$bytes.Length) } finally { $zip.Dispose() }
} finally { $out.Dispose() }
