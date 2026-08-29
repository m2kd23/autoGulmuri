using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace PublicHwpFormatter.WinForms.Hwp;

/// <summary>
/// Finds the existing 한글 Automation object in the Running Object Table (ROT).
/// 한글 registers entries such as !HwpObject.110.1 / !HwpObject.130.1; a CLSID-only
/// GetActiveObject lookup does not reliably resolve those named entries.
/// </summary>
internal static class HwpRunningObjectFactory
{
    [DllImport("ole32.dll", PreserveSig = false)]
    private static extern void GetRunningObjectTable(uint reserved, out IRunningObjectTable runningObjectTable);

    [DllImport("ole32.dll", PreserveSig = false)]
    private static extern void CreateBindCtx(uint reserved, out IBindCtx bindContext);

    [DllImport("ole32.dll", CharSet = CharSet.Unicode)]
    private static extern int CLSIDFromProgID(string programId, out Guid classId);

    [DllImport("oleaut32.dll", PreserveSig = false)]
    private static extern void GetActiveObject(
        ref Guid classId,
        IntPtr reserved,
        [MarshalAs(UnmanagedType.IUnknown)] out object activeObject);

    public static HwpAutomationSession Attach()
    {
        var candidates = GetRunningHwpObjects()
            .Select(automationObject => new HwpAutomationSession(automationObject))
            .ToList();

        if (candidates.Count == 0)
        {
            var classActiveObject = TryGetClassActiveObject();
            if (classActiveObject is not null)
            {
                return new HwpAutomationSession(classActiveObject);
            }

            if (IsHwpProcessRunning())
            {
                throw new HwpAutomationUnavailableException();
            }

            throw new HwpNotRunningException();
        }

        if (candidates.Count == 1)
        {
            return candidates[0];
        }

        // The user-selected block is a safe discriminator: do not modify an arbitrary HWP instance.
        var selectedCandidates = candidates.Where(x => x.HasNonEmptySelection()).ToList();
        return selectedCandidates.Count switch
        {
            1 => selectedCandidates[0],
            > 1 => throw new HwpAutomationAmbiguousException(),
            // Do not fall back to an arbitrary ROT entry. A stale or background HWP instance
            // can block on its document object while the user is working in another window.
            // Requiring a selected instance is both safer and gives the user an immediate,
            // recoverable message instead of leaving the convert button disabled.
            _ => throw new NoHwpSelectionException(),
        };
    }

    private static List<object> GetRunningHwpObjects()
    {
        var results = new List<object>();
        GetRunningObjectTable(0, out var runningObjectTable);
        CreateBindCtx(0, out var bindContext);
        runningObjectTable.EnumRunning(out var enumerator);

        var monikers = new IMoniker[1];
        while (enumerator.Next(1, monikers, IntPtr.Zero) == 0)
        {
            var moniker = monikers[0];
            try
            {
                moniker.GetDisplayName(bindContext, moniker, out var displayName);
                if (!displayName.StartsWith("!HwpObject.", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                runningObjectTable.GetObject(moniker, out var automationObject);
                if (automationObject is not null)
                {
                    results.Add(automationObject);
                }
            }
            catch (COMException)
            {
                // A HWP process can close while ROT is enumerated. Ignore this one entry safely.
            }
        }

        return results;
    }

    private static object? TryGetClassActiveObject()
    {
        try
        {
            if (CLSIDFromProgID("HWPFrame.HwpObject", out var classId) < 0)
            {
                return null;
            }

            GetActiveObject(ref classId, IntPtr.Zero, out var activeObject);
            return activeObject;
        }
        catch (COMException)
        {
            return null;
        }
    }

    private static bool IsHwpProcessRunning()
    {
        try
        {
            return Process.GetProcesses().Any(process =>
                string.Equals(process.ProcessName, "Hwp", StringComparison.OrdinalIgnoreCase));
        }
        catch (InvalidOperationException)
        {
            // A process can exit while enumerating; preserve the original COM failure instead.
            return false;
        }
    }
}
