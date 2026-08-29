namespace PublicHwpFormatter.WinForms.Hwp;

internal sealed class HwpNotRunningException : InvalidOperationException
{
    public HwpNotRunningException()
        : base("한글 프로그램을 먼저 실행해 주세요.")
    {
    }
}

internal sealed class HwpAutomationUnavailableException : InvalidOperationException
{
    public HwpAutomationUnavailableException()
        : base("한글 프로세스는 실행 중이지만 Automation 객체에 연결할 수 없습니다.\r\n\r\n" +
               "한글과 서식변환 프로그램을 같은 권한으로 실행해 주세요. 한글을 관리자 권한으로 실행했다면 이 프로그램도 관리자 권한으로 실행해야 합니다.\r\n\r\n" +
               "같은 권한인데도 반복되면 한글을 모두 종료한 후 일반 권한으로 다시 실행해 주세요. 한글 Automation 등록 상태도 기관 표준 절차에 따라 점검해야 합니다.")
    {
    }
}

internal sealed class HwpAutomationAmbiguousException : InvalidOperationException
{
    public HwpAutomationAmbiguousException()
        : base("변환 대상이 되는 한글 Automation 창을 하나로 판단할 수 없습니다.\r\n" +
               "다른 한글 창을 닫거나, 변환할 문단만 블록 지정한 뒤 다시 시도해 주세요.")
    {
    }
}

internal sealed class NoOpenHwpDocumentException : InvalidOperationException
{
    public NoOpenHwpDocumentException()
        : base("현재 열린 한글 문서가 없습니다.")
    {
    }
}

internal sealed class NoHwpSelectionException : InvalidOperationException
{
    public NoHwpSelectionException()
        : base("한글에서 변환할 문장을 먼저 블록 지정해 주세요.")
    {
    }
}

internal sealed class HwpSelectionReadException : InvalidOperationException
{
    public HwpSelectionReadException(int scanState)
        : base($"선택영역을 읽는 중 한글의 예상하지 못한 응답({scanState})을 받았습니다.\r\n" +
               "변환할 줄 전체를 다시 블록 지정한 뒤 시도해 주세요.")
    {
    }

    public HwpSelectionReadException()
        : base("선택영역을 끝까지 읽지 못했습니다. 변환할 줄 전체를 다시 블록 지정한 뒤 시도해 주세요.")
    {
    }
}
