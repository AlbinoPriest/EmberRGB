param([Parameter(Mandatory=$true)][string]$PackageDirectory)
# Invoke the compiled helper with a fake LPC port and cached metadata.
# No driver, hardware or sensor service required.
$ErrorActionPreference = 'Stop'
$base = (Resolve-Path $PackageDirectory).ProviderPath
$helper = [Reflection.Assembly]::LoadFrom((Join-Path $base 'EmberRGB.CpuSensors.exe'))
$lib = [Reflection.Assembly]::LoadFrom((Join-Path $base 'LibreHardwareMonitor\LibreHardwareMonitorLib.dll'))
Add-Type -TypeDefinition @"
using System;
public class FixturePort {
    public ushort Id, Address = 0x290;
    public byte Selected = 5, Access;
    public int Exits;
    byte register, bank;
    public void WinbondNuvotonFintekEnter() {}
    public void WinbondNuvotonFintekExit() { Exits++; }
    public void IT87Enter() {}
    public void IT87Exit() { Exits++; }
    public void FindBars(){Selected=255;}
    public void Select(byte value){Selected=value;}
    public byte ReadByte(byte r){return r==7 ? Selected : Access;}
    public ushort ReadWord(byte r) {
        if (r==0x20) return Id;
        if (r==0x23) return 0x1934;
        if (r==0x60 && Selected==(Id==0xd42b ? 11 : 4)) return Address;
        return 65535;
    }
    public void WriteIoPort(ushort port,byte v) {
        if(port==Address+5) register=v;
        else if(register==0x4e && port==Address+6 && Id==0xd42b) bank=v;
        else throw new Exception("Unexpected output write");
    }
    public byte ReadIoPort(ushort port) {
        if(port==Address+5) return register;
        if(Id==0xd42b){
            if(register==0x4e) return bank;
            if(register==0x4f) return (byte)(bank==0x80?0x5c:0xa3);
            return (byte)((register & 1)==0 ? 42 : 6);
        }
        if(Id==0x8686){
            if(register==0x58) return 0x90;
            if(register==0) return 16;
            if(register==12) return 7;
            if(register==13) return 163;
            if(register==24) return 2;
            return 0;
        }
        return (byte)((register & 1)==0 ? 5 : 220);
    }
}
"@
$type = $helper.GetType('EmberRGB.LibreBoardSource',$true)
$probe = $type.GetMethod('DiscoverMonitor',52)
$mapping = $lib.GetType('LibreHardwareMonitor.Hardware.Motherboard.Identification',$true)
function Test-Controller([string]$chip,[int]$id,[int]$count) {
    $model = if ($id -eq 0xd42b) {'ROG MAXIMUS Z690 HERO'} else {'Unlisted Mainboard'}
    $source = $type.GetConstructors(52)[0].Invoke(@($model,'Generic OEM',$null,$true))
    $modelId = $mapping.GetMethod('GetModel').Invoke($null,@($model))
    $type.GetField('model',52).SetValue($source,$modelId)
    $type.GetField('allowScopedAccess',52).SetValue($source,$false)
    $port = [FixturePort]::new()
    $port.Id = $id
    $rows = [Activator]::CreateInstance($probe.GetParameters()[2].ParameterType)
    $labels = New-Object 'System.Collections.Generic.Dictionary[int,string]'
    for ($i=0;$i -lt $count;$i++) { $labels.Add($i,"Fan $($i+1)") }
    $type.GetField('fanLabels',52).SetValue($source,$labels)
    $type.GetField('mappedPort',52).SetValue($source,[int]0x2e0290)
    $type.GetField('mappedChip',52).SetValue($source,$chip)
    $type.GetField('fanCounters',52).SetValue($source,[uint16[]]@(1200,1202,1204,1206,1208,1210,1228))
    $address=$probe.Invoke($source,@($port.PSObject.BaseObject,[uint16]46,$rows))
    if ($address -ne 656 -or !$rows.Count -or $port.Selected -ne 5 -or !$port.Exits){throw "Probe failed for $chip"}
    foreach ($row in $rows) {
        if ($row.GetType().GetField('Value',52).GetValue($row) -ne 1000){throw "Unexpected RPM for $chip"}
    }
    $rows.Clear()
    $port.Address=65535
    $null=$probe.Invoke($source,@($port.PSObject.BaseObject,[uint16]46,$rows))
    if ($rows.Count) {throw 'Device loss retained readings'}
    $port.Address=656
    $null=$probe.Invoke($source,@($port.PSObject.BaseObject,[uint16]46,$rows))
    if (!$rows.Count) {throw 'Device did not recover'}
    if ($chip -eq 'NCT6798D') {
        $rows.Clear()
        $port.Access=16
        $null=$probe.Invoke($source,@($port.PSObject.BaseObject,[uint16]46,$rows))
        if ($rows.Count) {throw 'Unexpected lock access'}
    }
    "PASS $chip ($model)"
}
Test-Controller NCT6798D 0xd42b 7
Test-Controller IT8686E 0x8686 6
Test-Controller F71882 0x0541 4
