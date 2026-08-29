[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$rotInspector = @'
using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
public static class PublicHwpFormatterRotInspector
{
    [DllImport("ole32.dll")]
    private static extern int GetRunningObjectTable(uint reserved, out IRunningObjectTable runningObjectTable);

    [DllImport("ole32.dll")]
    private static extern int CreateBindCtx(uint reserved, out IBindCtx bindContext);

    public static string[] List()
    {
        IRunningObjectTable rot;
        var hr = GetRunningObjectTable(0, out rot);
        if (hr != 0) Marshal.ThrowExceptionForHR(hr);
        IEnumMoniker enumerator;
        rot.EnumRunning(out enumerator);
        var names = new System.Collections.Generic.List<string>();
        var monikers = new IMoniker[1];
        while (enumerator.Next(1, monikers, IntPtr.Zero) == 0)
        {
            try
            {
                string name;
                monikers[0].GetDisplayName(null, null, out name);
                names.Add(name);
            }
            catch (Exception exception)
            {
                names.Add("<display-name error: " + exception.GetType().Name + ">");
            }
        }
        return names.ToArray();
    }

    public static string[] ProbeHwpObjects()
    {
        IRunningObjectTable rot;
        var hr = GetRunningObjectTable(0, out rot);
        if (hr != 0) Marshal.ThrowExceptionForHR(hr);
        IBindCtx bindContext;
        CreateBindCtx(0, out bindContext);
        IEnumMoniker enumerator;
        rot.EnumRunning(out enumerator);
        var results = new System.Collections.Generic.List<string>();
        var monikers = new IMoniker[1];
        while (enumerator.Next(1, monikers, IntPtr.Zero) == 0)
        {
            string name;
            monikers[0].GetDisplayName(bindContext, monikers[0], out name);
            if (!name.StartsWith("!HwpObject.", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                object automationObject;
                rot.GetObject(monikers[0], out automationObject);
                object start = Invoke(automationObject, "CreateSet", "ListParaPos");
                object end = Invoke(automationObject, "CreateSet", "ListParaPos");
                bool hasSelection = Convert.ToBoolean(Invoke(automationObject, "GetSelectedPosBySet", start, end));
                string startValue = Invoke(start, "Item", "List") + "/" + Invoke(start, "Item", "Para") + "/" + Invoke(start, "Item", "Pos");
                string endValue = Invoke(end, "Item", "List") + "/" + Invoke(end, "Item", "Para") + "/" + Invoke(end, "Item", "Pos");
                object documents = GetProperty(automationObject, "XHwpDocuments");
                int documentCount = Convert.ToInt32(GetProperty(documents, "Count"));
                results.Add(name + " | docs=" + documentCount + " | selected=" + hasSelection + " | " + startValue + " -> " + endValue);
            }
            catch (Exception exception)
            {
                results.Add(name + " | probe error=" + exception.GetType().Name + ": " + exception.Message);
            }
        }
        return results.ToArray();
    }

    private static object Invoke(object target, string member, params object[] arguments)
    {
        return target.GetType().InvokeMember(member, System.Reflection.BindingFlags.InvokeMethod, null, target, arguments);
    }

    private static object GetProperty(object target, string member)
    {
        return target.GetType().InvokeMember(member, System.Reflection.BindingFlags.GetProperty, null, target, null);
    }
}
'@

Add-Type -TypeDefinition $rotInspector

[pscustomobject]@{
    ProcessArchitecture = if ([Environment]::Is64BitProcess) { 'x64' } else { 'x86' }
    OperatingSystem      = [Environment]::OSVersion.VersionString
    HwpProcessCount      = @(Get-Process -Name Hwp -ErrorAction SilentlyContinue).Count
    HwpProgIdCurrent     = (Get-ItemProperty -Path 'Registry::HKEY_CLASSES_ROOT\HWPFrame.HwpObject\CurVer' -ErrorAction SilentlyContinue).'(default)'
    RotEntryCount        = @([PublicHwpFormatterRotInspector]::List()).Count
}

[PublicHwpFormatterRotInspector]::List()
[PublicHwpFormatterRotInspector]::ProbeHwpObjects()
