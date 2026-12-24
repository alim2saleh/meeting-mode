# Builds build\MeetingModeSetup.exe. Needs Windhawk 1.7.3 installed (its compiler builds the button).
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot 'src'; $out=Join-Path $PSScriptRoot 'build'; $pay=Join-Path $out 'payload'
$wh='C:\Program Files\Windhawk'; $csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$sha='5116cc1703384aac88b8d7a3b57f172aea5da32b6df7355fb2f8247d23813c8f'
New-Item -ItemType Directory -Force $pay | Out-Null
function Run($exe,$list){ & $exe $list; if($LASTEXITCODE){ throw "$exe failed" } }

# The button
$ver=[regex]::Match((Get-Content "$src\meeting-mode-tile.wh.cpp" -Raw),'@version\s+(\S+)').Groups[1].Value
$flags="-std=c++23 -O2 -shared -DUNICODE -D_UNICODE -DWINVER=0x0A00 -D_WIN32_WINNT=0x0A00 -D_WIN32_IE=0x0A00 -DNTDDI_VERSION=0x0A000008 -D__USE_MINGW_ANSI_STDIO=0 -DWH_MOD -DWIN32_LEAN_AND_MEAN -include windhawk_api.h -target x86_64-w64-mingw32 -Wl,--export-all-symbols -Wall"
$rsp=Join-Path $out 'tile.rsp'
$p={ param($x) '"'+$x.Replace('\','/')+'"' }
[IO.File]::WriteAllText($rsp,"$flags -DWH_MOD_ID=L\`"local@meeting-mode-tile\`" -DWH_MOD_VERSION=L\`"$ver\`" $(& $p "$wh\Engine\1.7.3\64\windhawk.lib") -x c++ $(& $p "$src\meeting-mode-tile.wh.cpp") -o $(& $p "$pay\tile.dll") -lruntimeobject -lole32 -loleaut32 -lshell32 -luuid")
Run "$wh\Compiler\bin\clang++.exe" @("@$rsp")
Copy-Item "$src\meeting-mode-tile.wh.cpp" "$pay\tile.cpp"; Copy-Item "$src\licenses.txt" $pay
$bin="$wh\Compiler\x86_64-w64-mingw32\bin"
Copy-Item "$bin\libc++.dll" "$pay\libc++.whl"; Copy-Item "$bin\libunwind.dll" "$pay\libunwind.whl"; Copy-Item "$bin\windhawk-mod-shim.dll" $pay

# Windhawk's official installer
$w="$pay\windhawk_setup.exe"
if(-not (Test-Path $w)){ [Net.ServicePointManager]::SecurityProtocol='Tls12'; (New-Object Net.WebClient).DownloadFile('https://github.com/ramensoftware/windhawk/releases/download/v1.7.3/windhawk_setup.exe',$w) }
if((Get-FileHash $w).Hash -ne $sha){ Remove-Item $w; throw 'windhawk_setup.exe does not match its known hash' }

# The program, then setup with everything inside
$c='/nologo','/codepage:65001','/optimize','/target:winexe','/platform:x64',"/win32icon:$src\app.ico"
Run $csc ($c+@("/out:$pay\MeetingMode.exe",'/r:System.Management.dll',"$src\Core.cs","$src\Ui.cs","$src\Info.cs"))
Run $csc ($c+@("/win32manifest:$src\app.manifest","/out:$out\MeetingModeSetup.exe",'/r:Microsoft.CSharp.dll')+@(Get-ChildItem $pay -File | ForEach-Object { "/res:$($_.FullName),$($_.Name)" })+@("$src\Setup.cs"))
Get-Item "$out\MeetingModeSetup.exe" | Select-Object Name,Length
