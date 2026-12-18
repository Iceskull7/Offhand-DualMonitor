param([string]$SourceDirectory = (Join-Path $PSScriptRoot '../Companion/Source'), [string]$OutputPath)
$ErrorActionPreference='Stop'
$allowed=@(
 # System commit headroom at span time. Takes no process handle.
 'psapi.dll!GetPerformanceInfo',
 # Overlapped read notification on the CoA addon's own static TOC marker.
 'kernel32.dll!CreateFileW','kernel32.dll!DeviceIoControl','kernel32.dll!CancelIoEx','kernel32.dll!GetOverlappedResult',
 'uxtheme.dll!SetWindowTheme',
 'user32.dll!GetSystemMetricsForDpi','user32.dll!GetDpiForWindow',
 'kernel32.dll!GetCurrentPackageFullName','kernel32.dll!GetCurrentPackageFamilyName',
 'kernel32.dll!MoveFileEx','user32.dll!GetDisplayConfigBufferSizes','user32.dll!QueryDisplayConfig',
 'user32.dll!GetSourceName','user32.dll!GetTargetName','user32.dll!GetColorInfo','user32.dll!MonitorFromRect','user32.dll!GetMonitorInfo',
 'shcore.dll!GetScaleFactorForMonitor','user32.dll!GetWindowPlacement','user32.dll!SetWindowPlacement',
 'user32.dll!GetWindowTextW','user32.dll!EnumWindows','user32.dll!GetWindowThreadProcessId','user32.dll!GetClassName','user32.dll!IsWindowVisible','user32.dll!IsZoomed',
 'user32.dll!IsIconic','user32.dll!ShowWindow','user32.dll!SetForegroundWindow','user32.dll!GetWindowLong',
 # Foreground ownership and a user-requested hover focus snapshot.
 'user32.dll!GetForegroundWindow','user32.dll!GetCursorPos','user32.dll!WindowFromPoint','user32.dll!GetAncestor',
 'user32.dll!SetWindowLong','kernel32.dll!SetLastError','kernel32.dll!OpenProcess',
 'kernel32.dll!QueryFullProcessImageName','kernel32.dll!CloseHandle','user32.dll!SetWindowPos',
 'user32.dll!SetWindowRgn','user32.dll!GetWindowRgn','user32.dll!GetClientRect','user32.dll!ClientToScreen','user32.dll!IsHungAppWindow',
 'gdi32.dll!GetRgnBox','gdi32.dll!CreateRectRgn','gdi32.dll!CombineRgn','gdi32.dll!DeleteObject',
 'user32.dll!GetWindowRect','user32.dll!GetSystemMetrics','user32.dll!EnumDisplayDevices',
 'user32.dll!SetThreadDpiAwarenessContext',
 # Taskbar auto-hide. The window class and the two appbar operations are checked below.
 'user32.dll!FindWindowW','shell32.dll!SHAppBarMessage',
 # Windows' per-user hover activation setting; tracking, delay and stacking SPI actions are checked below.
 'user32.dll!GetTracking','user32.dll!SetTracking',
 'wtsapi32.dll!WTSQuerySessionInformationW','wtsapi32.dll!WTSFreeMemory',
 'wtsapi32.dll!WTSRegisterSessionNotification','wtsapi32.dll!WTSUnRegisterSessionNotification'
)
$pattern='\[DllImport\("(?<dll>[^"]+)"(?<args>[^\]]*)\)\]\s*(?:\[return:[^\]]+\]\s*)*(?:public|private|internal)\s+static\s+extern\s+\S+\s+(?<name>\w+)\s*\('
$denied='\b(ReadProcessMemory|WriteProcessMemory|VirtualAllocEx|CreateRemoteThread|NtReadVirtualMemory|NtWriteVirtualMemory|SetWindowsHookEx|SetCursorPos|SendInput|SendMessage|PostMessage|SendKeys|keybd_event|mouse_event|GetProcAddress|LoadLibrary|PROCESS_ALL_ACCESS|PROCESS_VM_READ|PROCESS_VM_WRITE)\b'
# Source/target names and color requests all read DisplayConfigGetDeviceInfo.
$aliases=@{GetSourceName='DisplayConfigGetDeviceInfo';GetTargetName='DisplayConfigGetDeviceInfo';GetColorInfo='DisplayConfigGetDeviceInfo';GetMonitorInfo='GetMonitorInfoW';MoveFileEx='MoveFileExW';GetTracking='SystemParametersInfoW';SetTracking='SystemParametersInfoW'}
$found=@();$files=@();$excluded=@();$allSource=''
foreach($file in Get-ChildItem -LiteralPath $SourceDirectory -Filter '*.cs' -File){
 $source=[IO.File]::ReadAllText($file.FullName);$allSource+=$source+"`n"
 if($source -match $denied){throw ('Restricted native/process/input symbol in '+$file.Name+': '+$matches[0])}
 # This existing experiment has a different build entry point and is not
 # compiled by the ordinary candidate builder. Never count it as shipped code.
 if($file.Name -eq 'SpanPresentationTest.cs'){$excluded+=$file.Name;continue}
 $imports=[regex]::Matches($source,$pattern)
 if($imports.Count -ne [regex]::Matches($source,'\[DllImport\(').Count){throw 'Unrecognized native import declaration requires review.'}
 foreach($import in $imports){
  $key=$import.Groups['dll'].Value+'!'+$import.Groups['name'].Value
  if($allowed -cnotcontains $key){throw ('Unreviewed native import: '+$key)}
  $entry=[regex]::Match($import.Groups['args'].Value,'EntryPoint\s*=\s*"([^"]+)"')
  $expected=if($aliases.ContainsKey($import.Groups['name'].Value)){$aliases[$import.Groups['name'].Value]}else{$import.Groups['name'].Value}
  if($import.Groups['name'].Value -in @('GetTracking','SetTracking') -and -not $entry.Success){throw ('Missing native entry point: '+$key)}
  if($entry.Success -and $entry.Groups[1].Value -cne $expected){throw ('Unreviewed native entry point: '+$key)}
  $found+=$key
 }
 $files+=[ordered]@{path=$file.Name;sha256=(Get-FileHash -LiteralPath $file.FullName).Hash}
}
if(-not $files.Count){throw 'No Companion source found.'}
$calls=[regex]::Matches($allSource,'NativeMethods\.OpenProcess\(').Count
$allProcessReferences=[regex]::Matches($allSource,'\bOpenProcess\s*\(').Count
$limited=[regex]::Matches($allSource,'NativeMethods\.OpenProcess\(\s*NativeMethods\.PROCESS_QUERY_LIMITED_INFORMATION\s*,\s*false\s*,\s*process\.Id\s*\)').Count
if($calls -ne 1 -or $limited -ne 1 -or $allProcessReferences -ne 2){throw 'Process-path query access changed and requires review.'}
$constant=[regex]::Matches($allSource,'const\s+uint\s+PROCESS_QUERY_LIMITED_INFORMATION\s*=\s*0x1000\s*;').Count
if($constant -ne 1){throw 'Process query access constant changed.'}
# Observe the current pointer once and resolve only the top-level window under it.
if([regex]::Matches($allSource,'\bGetCursorPos\s*\(\s*out\s+point\s*\)').Count -ne 1 -or
   [regex]::Matches($allSource,'\bWindowFromPoint\s*\(\s*point\s*\)').Count -ne 1 -or
   [regex]::Matches($allSource,'\bGetAncestor\s*\(\s*hit\s*,\s*2\s*\)').Count -ne 1 -or
   [regex]::Matches($allSource,'\b(?:GetCursorPos|WindowFromPoint|GetAncestor)\b').Count -ne 6 -or
   $allSource -match '\bCursor\s*\.\s*Position\s*=(?!=)'){throw 'Pointer observation changed and requires review.'}
# The character label reads the recognized game's caption after its owner PID check.
if([regex]::Matches($allSource,'\bGetWindowTextW\b').Count -ne 2 -or
   [regex]::Matches($allSource,'GetWindowTextW\(gameWindow, caption, caption\.Capacity\)').Count -ne 1 -or
   $allSource -notmatch 'gameWindow = NativeMethods\.GameWindowHandle\(process, wrathWindow == true\);\s*uint owner;\s*if \(gameWindow == IntPtr.Zero \|\| NativeMethods\.GetWindowThreadProcessId\(gameWindow, out owner\) == 0\s*\|\| owner != process\.Id\) return null;'){throw 'Game caption access changed and requires review.'}
# Limit the lookup to the Windows taskbar and appbar access to ABM_GETSTATE (4)
# and ABM_SETSTATE (10). Count the declarations as well to reject extra calls.
if([regex]::Matches($allSource,'\bWindow\s*=\s*FindWindowW\s*\(\s*"Shell_TrayWnd"\s*,\s*null\s*\)').Count -ne 1 -or
   [regex]::Matches($allSource,'\bFindWindowW\b').Count -ne 2 -or
   [regex]::Matches($allSource,'\breturn\s+SHAppBarMessage\s*\(\s*4\s*,\s*ref\s+data\s*\)\.ToUInt32\(\)\s*;').Count -ne 1 -or
   [regex]::Matches($allSource,'\bSHAppBarMessage\s*\(\s*10\s*,\s*ref\s+data\s*\)\s*;').Count -ne 1 -or
   [regex]::Matches($allSource,'\bSHAppBarMessage\b').Count -ne 3){throw 'Windows taskbar setting access changed and requires review.'}
# SystemParametersInfo exposes many unrelated desktop settings. Each wrapper is
# reviewed for tracking, timeout and stacking only, with one declaration and three call sites.
$hoverRead=[regex]::Matches($allSource,'\bGetTracking\s*\(\s*0x1000\s*,\s*0\s*,\s*out\s+enabled\s*,\s*0\s*\)').Count
$hoverWrite=[regex]::Matches($allSource,'\bSetTracking\s*\(\s*0x1001\s*,\s*0\s*,\s*new\s+UIntPtr\(enabled\s*\?\s*1u\s*:\s*0u\)\s*,\s*0x0001\s*\|\s*0x0002\s*\)').Count
$delayRead=[regex]::Matches($allSource,'\bGetTracking\s*\(\s*0x2002\s*,\s*0\s*,\s*out\s+delay\s*,\s*0\s*\)').Count
$delayWrite=[regex]::Matches($allSource,'\bSetTracking\s*\(\s*0x2003\s*,\s*0\s*,\s*new\s+UIntPtr\(delay\)\s*,\s*0x0001\s*\|\s*0x0002\s*\)').Count
$frontRead=[regex]::Matches($allSource,'\bGetTracking\s*\(\s*0x100C\s*,\s*0\s*,\s*out\s+front\s*,\s*0\s*\)').Count
$frontWrite=[regex]::Matches($allSource,'\bSetTracking\s*\(\s*0x100D\s*,\s*0\s*,\s*new\s+UIntPtr\(front\s*\?\s*1u\s*:\s*0u\)\s*,\s*0x0001\s*\|\s*0x0002\s*\)').Count
if($frontRead -ne 1 -or $frontWrite -ne 1 -or $hoverRead -ne 1 -or $hoverWrite -ne 1 -or $delayRead -ne 1 -or $delayWrite -ne 1 -or
   [regex]::Matches($allSource,'\b(?:GetTracking|SetTracking)\b').Count -ne 8){throw 'Windows hover setting access changed and requires review.'}
if($found.Count -ne $allowed.Count -or @($found|Select-Object -Unique).Count -ne $allowed.Count){throw 'Native import surface changed and requires review.'}
$receipt=[ordered]@{kind='bounded-source-interaction-audit';files=$files;excludedExperimentalSources=$excluded;nativeImports=$found.Count;
 processPathQuery='PROCESS_QUERY_LIMITED_INFORMATION, executable path only';
 limitations='Textual source tripwire, not a full security audit, runtime policy approval, Warden result or antivirus verdict.'}
if($OutputPath){$receipt|ConvertTo-Json -Depth 5|Set-Content -LiteralPath $OutputPath -Encoding UTF8}
Write-Output ('PASS: '+$files.Count+' source files; '+$found.Count+' reviewed native declarations; restricted process/input symbols absent.')
