$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$audit=Join-Path $root scripts/Test-CompanionInteractionBoundary.ps1
$tempRoot=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$fixture=Join-Path $tempRoot ('Offhand-interaction-boundary-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixture|Out-Null
try {
 $auditPath=Join-Path $fixture 'interaction-audit.json'
 & $audit -OutputPath $auditPath
 $receipt=Get-Content -LiteralPath $auditPath -Raw | ConvertFrom-Json
 $compiled=@((& "$root/Companion/Get-ProductionSources.ps1") | ForEach-Object { [IO.Path]::GetFileName($_) })
 $audited=@($receipt.files | ForEach-Object { $_.path })
 if (Compare-Object -ReferenceObject $compiled -DifferenceObject $audited -CaseSensitive) {
  throw 'The compiled and audited Companion source inventories differ.'
 }
 Get-ChildItem -LiteralPath (Join-Path $root Companion/Source) -Filter '*.cs' -File | Copy-Item -Destination $fixture
 $source=[IO.File]::ReadAllText((Join-Path $root Companion/Source/Program.cs))
 $path=Join-Path $fixture Program.cs
 $checks=0
 function Reject([string]$Changed,[string]$Expected){
  [IO.File]::WriteAllText($path,$Changed,[Text.UTF8Encoding]::new($false))
  $failed=$false
  try {& $audit -SourceDirectory $fixture|Out-Null} catch {
   if($_.Exception.Message -notmatch $Expected){throw}
   $failed=$true
  }
  if(-not $failed){throw ('Changed boundary accepted: '+$Expected)}
 }
 Reject ($source.Replace('PROCESS_QUERY_LIMITED_INFORMATION = 0x1000','PROCESS_QUERY_LIMITED_INFORMATION = 0x1F0FFF')) 'constant changed';$checks++
 Reject ($source.Replace('NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, process.Id','0x1F0FFF, false, process.Id')) 'access changed';$checks++
 Reject ($source+"`nvoid ExtraCall() { OpenProcess(0x1F0FFF, false, 1); }") 'access changed';$checks++
 Reject ($source.Replace('EntryPoint = "GetMonitorInfoW"','EntryPoint = "DifferentExport"')) 'entry point';$checks++
 Reject ($source+"`n[DllImport(`"user32.dll`")] private static extern void SendInput();") 'Restricted';$checks++
 Reject ($source+"`n[DllImport(`"kernel32.dll`")] private static extern void WriteProcessMemory();") 'Restricted';$checks++
 Reject ($source+"`n[DllImport(`"kernel32.dll`")] private static extern void NewUnreviewedExport();") 'Unreviewed native import';$checks++
 Reject ($source+"`n[DllImport(`"kernel32.dll`")] unrecognized-declaration") 'Unrecognized native import';$checks++
 [IO.File]::WriteAllText($path,$source,[Text.UTF8Encoding]::new($false))
 $path=Join-Path $fixture MultiboxWindows.cs
 $windows=[IO.File]::ReadAllText($path)
 Reject ($windows.Replace('WindowFromPoint(point)','WindowFromPoint(Point.Empty)')) 'Pointer observation changed';$checks++
 Reject ($windows.Replace('GetAncestor(hit, 2)','GetAncestor(hit, 3)')) 'Pointer observation changed';$checks++
 Reject ($windows+"`nvoid MovePointer() { Cursor.Position = Point.Empty; }") 'Pointer observation changed';$checks++
 Reject ($windows+"`n[DllImport(`"user32.dll`")] private static extern bool SetCursorPos(int x, int y);") 'Restricted';$checks++
 Reject ($windows.Replace('FindWindowW("Shell_TrayWnd", null)','FindWindowW("OtherClass", null)')) 'taskbar setting access changed';$checks++
 Reject ($windows.Replace('SHAppBarMessage(4, ref data)','SHAppBarMessage(10, ref data)')) 'taskbar setting access changed';$checks++
 Reject ($windows.Replace('SHAppBarMessage(10, ref data)','SHAppBarMessage(4, ref data)')) 'taskbar setting access changed';$checks++
 Reject ($windows.Replace('SHAppBarMessage(4, ref data).ToUInt32()', 'SHAppBarMessage(10, ref data).ToUInt32()').Replace('SHAppBarMessage(10, ref data);','SHAppBarMessage(4, ref data);')) 'taskbar setting access changed';$checks++
 Reject ($windows+'void ExtraLookup() { FindWindowW("Shell_TrayWnd", null); }') 'taskbar setting access changed';$checks++
 Reject ($windows+"`nvoid ExtraTaskbarWrite() { SHAppBarMessage(10, ref data); }") 'taskbar setting access changed';$checks++
 Reject ($windows.Replace('GetTracking(0x1000,','GetTracking(0x1002,')) 'hover setting access changed';$checks++
 Reject ($windows.Replace('SetTracking(0x1001,','SetTracking(0x1003,')) 'hover setting access changed';$checks++
 Reject ($windows.Replace('GetTracking(0x2002,','GetTracking(0x100C,')) 'hover setting access changed';$checks++
 Reject ($windows.Replace('SetTracking(0x2003,','SetTracking(0x100D,')) 'hover setting access changed';$checks++
 Reject ($windows.Replace('GetTracking(0x100C,','GetTracking(0x1010,')) 'hover setting access changed';$checks++
 Reject ($windows.Replace('SetTracking(0x100D,','SetTracking(0x1011,')) 'hover setting access changed';$checks++
 Reject ($windows.Replace('new UIntPtr(front ? 1u : 0u)','new UIntPtr(1u)')) 'hover setting access changed';$checks++
 Reject ($windows.Replace('new UIntPtr(delay), 0x0001 | 0x0002','new UIntPtr(delay), 0')) 'hover setting access changed';$checks++
 Reject ($windows.Replace('EntryPoint = "SystemParametersInfoW"','EntryPoint = "DifferentExport"')) 'entry point';$checks++
 Reject ($windows+"`nvoid ExtraDesktopWrite() { SetTracking(0x1003, 0, IntPtr.Zero, 0); }") 'hover setting access changed';$checks++
 [IO.File]::WriteAllText($path,$windows,[Text.UTF8Encoding]::new($false))
 $path=Join-Path $fixture CharacterNames.cs
 $names=[IO.File]::ReadAllText($path)
 Reject ($names.Replace('GetWindowTextW(gameWindow,','GetWindowTextW(NativeMethods.GetForegroundWindow(),')) 'Game caption access changed';$checks++
 Reject ($names.Replace('owner != process.Id','false')) 'Game caption access changed';$checks++
 [IO.File]::WriteAllText($path,$names,[Text.UTF8Encoding]::new($false))
 & $audit -SourceDirectory $fixture
 Write-Output ('PASS: '+$checks+' changed process/input/import boundaries rejected; baseline accepted.')
} finally {
 $resolved=[IO.Path]::GetFullPath($fixture)
 if(-not $resolved.StartsWith($tempRoot,[StringComparison]::OrdinalIgnoreCase) -or (Split-Path -Leaf $resolved) -notmatch '^Offhand-interaction-boundary-[a-f0-9]{32}$'){throw 'Unexpected fixture cleanup path'}
 Remove-Item -LiteralPath $resolved -Recurse -Force
}
