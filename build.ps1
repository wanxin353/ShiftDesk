param([switch]$Check,[string]$Sdk)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
if (!$Sdk) {
  $Sdk=Join-Path $PSScriptRoot '.build/WebView2'
  if (!(Test-Path "$Sdk/lib/net462/Microsoft.Web.WebView2.Core.dll")) {
    New-Item -ItemType Directory -Force '.build' | Out-Null
    $archive=Join-Path $PSScriptRoot '.build/WebView2.zip'
    $uri='https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.2903.40/microsoft.web.webview2.1.0.2903.40.nupkg'
    Invoke-WebRequest -Uri $uri -UseBasicParsing -OutFile $archive
    $expected='EF128016DD1E51C59178C827ED5B8AA3322C57AFA8675D930F8109505542AD74'
    if ((Get-FileHash -Algorithm SHA256 -LiteralPath $archive).Hash -ne $expected) {
      throw 'WebView2 package checksum mismatch.'
    }
    Expand-Archive -LiteralPath $archive -DestinationPath $Sdk -Force
  }
}
$Sdk=(Resolve-Path -LiteralPath $Sdk).Path
$dll="$Sdk/lib/net462/Microsoft.Web.WebView2"
$out='ShiftDesk.exe'
$flags=@('/target:winexe','/optimize+','/platform:x64','/nologo','/utf8output','/codepage:65001','/win32manifest:desk.manifest','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:Microsoft.CSharp.dll')
if(Test-Path 'shift.ico'){$flags+='/win32icon:shift.ico'}
if($Check){ $flags+='/define:CHECK';$out='ShiftCheck.exe' }
foreach($kind in @('WinForms','Core')){
  $flags+="/reference:$dll.$kind.dll"
  $flags+="/resource:$dll.$kind.dll,Microsoft.Web.WebView2.$kind.dll"
}
$flags+="/resource:$Sdk/runtimes/win-x64/native/WebView2Loader.dll,WebView2Loader.dll"
foreach($name in @('index.html','dock.html','style.css','cut.js','fx.js','app.js','taskbar.js','taskbar.css','files.js','files.css')){$flags+="/resource:$name,$name"}
& "$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe" $flags "/out:$out" Boot.cs Desk.cs Catalog.cs Icons.cs WindowTasks.cs DockWindow.cs FileIndex.cs PackedNames.cs FileQuery.cs FilePane.cs
if($LASTEXITCODE -ne 0){throw 'Build failed'}
Get-Item $out | Select-Object Name,Length
