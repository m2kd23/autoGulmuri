[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

# Read-only diagnostic: reports positions, lengths, and Unicode code points only.
# It deliberately never prints selected document text or changes the selection.
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

public static class HwpRotReader
{
    [DllImport("ole32.dll", PreserveSig = false)]
    private static extern void GetRunningObjectTable(uint reserved, out IRunningObjectTable runningObjectTable);

    [DllImport("ole32.dll", PreserveSig = false)]
    private static extern void CreateBindCtx(uint reserved, out IBindCtx bindContext);

    public static object GetHwpObject()
    {
        IRunningObjectTable rot;
        IBindCtx bindContext;
        IEnumMoniker enumerator;
        GetRunningObjectTable(0, out rot);
        CreateBindCtx(0, out bindContext);
        rot.EnumRunning(out enumerator);
        var monikers = new IMoniker[1];
        while (enumerator.Next(1, monikers, IntPtr.Zero) == 0)
        {
            var moniker = monikers[0];
            string name;
            moniker.GetDisplayName(bindContext, moniker, out name);
            if (!name.StartsWith("!HwpObject.", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            object objectReference;
            rot.GetObject(moniker, out objectReference);
            if (objectReference != null)
            {
                return objectReference;
            }
        }

        return null;
    }
}
'@

$hwp = [HwpRotReader]::GetHwpObject()
if ($null -eq $hwp) {
    throw '실행 중인 한글 Automation 객체를 찾지 못했습니다.'
}
$start = $hwp.CreateSet('ListParaPos')
$end = $hwp.CreateSet('ListParaPos')
$selected = $hwp.GetSelectedPosBySet($start, $end)

$chunks = [System.Collections.Generic.List[string]]::new()
$hwp.InitScan(0, 255, 0, 0, -1, -1) | Out-Null
try {
    while ($true) {
        $text = ''
        $state = $hwp.GetText([ref] $text)
        if ($state -eq 1) {
            break
        }

        if ($text.Length -gt 0) {
            $codes = ($text.ToCharArray() | ForEach-Object { 'U+{0:X4}' -f [int][char] $_ }) -join ','
            $chunks.Add(('state={0};length={1};codes={2}' -f $state, $text.Length, $codes))
        }
    }
}
finally {
    $hwp.ReleaseScan() | Out-Null
}

'selected={0};start={1}/{2}/{3};end={4}/{5}/{6};chunks={7}' -f `
    $selected, $start.Item('List'), $start.Item('Para'), $start.Item('Pos'), `
    $end.Item('List'), $end.Item('Para'), $end.Item('Pos'), ($chunks -join '|')
