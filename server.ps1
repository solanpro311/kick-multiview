# Kick Multiview - local server (Windows PowerShell 5.1+, nothing to install).
# Serves index.html and proxies only the stream's master playlist (.m3u8):
# Kick allows it only for its own sites, everything else the browser loads directly.
# Open: http://localhost:8765/   Stop: close this window.

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Web
$Port = 8765
$Url  = "http://localhost:$Port/"
$Here = Split-Path -Parent $MyInvocation.MyCommand.Path
$UA   = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

function Open-Browser {
    $cands = @(
        "$env:ProgramFiles\Google\Chrome\Application\chrome.exe",
        "${env:ProgramFiles(x86)}\Google\Chrome\Application\chrome.exe",
        "$env:LOCALAPPDATA\Google\Chrome\Application\chrome.exe",
        "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe",
        "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe"
    )
    $exe = $cands | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
    if ($exe) { Start-Process $exe -ArgumentList "--app=$Url", '--start-maximized' }   # window without tabs / address bar
    else { Start-Process $Url }
}

function Get-Remote([string]$u, [string]$accept) {
    $wc = New-Object Net.WebClient
    $wc.Headers['User-Agent'] = $UA
    $wc.Headers['Accept'] = $accept
    $wc.DownloadData($u)
}

function Send($ctx, [int]$code, [byte[]]$body, [string]$type) {
    $r = $ctx.Response
    $r.StatusCode = $code
    $r.ContentType = $type
    $r.Headers['Access-Control-Allow-Origin'] = '*'
    $r.Headers['Cache-Control'] = 'no-store'
    $r.ContentLength64 = $body.Length
    $r.OutputStream.Write($body, 0, $body.Length)
    $r.OutputStream.Close()
}
function Text([string]$s) { [Text.Encoding]::UTF8.GetBytes($s) }

$listener = New-Object Net.HttpListener
$listener.Prefixes.Add($Url)
try { $listener.Start() }
catch {
    # already running (second launch) -> just open the window
    Open-Browser
    exit
}

$Host.UI.RawUI.WindowTitle = 'Kick Multiview - server'
Write-Host ''
Write-Host '  Kick Multiview is running:' $Url -ForegroundColor Green
Write-Host '  Do not close this window while watching. Close it to stop.' -ForegroundColor Gray
Write-Host ''
Open-Browser

while ($listener.IsListening) {
    $ctx = $listener.GetContext()
    try {
        $path = $ctx.Request.Url.AbsolutePath
        $q = [Web.HttpUtility]::ParseQueryString($ctx.Request.Url.Query)
        switch ($path) {
            { $_ -in '/', '/index.html' } {
                Send $ctx 200 ([IO.File]::ReadAllBytes((Join-Path $Here 'index.html'))) 'text/html; charset=utf-8'; break }
            '/ping' { Send $ctx 200 (Text 'ok') 'text/plain'; break }
            '/master' {
                $target = [string]$q['u']
                $uri = $null
                if (-not ([Uri]::TryCreate($target, 'Absolute', [ref]$uri)) -or $uri.Scheme -ne 'https' -or -not $uri.Host.EndsWith('.live-video.net')) {
                    Send $ctx 400 (Text 'bad url') 'text/plain'; break
                }
                Send $ctx 200 (Get-Remote $target '*/*') 'application/vnd.apple.mpegurl'; break
            }
            '/channel' {
                $slug = ([string]$q['s']) -replace '[^A-Za-z0-9_-]', ''
                Send $ctx 200 (Get-Remote "https://kick.com/api/v2/channels/$slug" 'application/json') 'application/json'; break
            }
            default { Send $ctx 404 (Text 'not found') 'text/plain' }
        }
    } catch {
        try { Send $ctx 502 (Text $_.Exception.Message) 'text/plain' } catch {}
    }
}
