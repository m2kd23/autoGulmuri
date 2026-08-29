# 공공문서 서식변환

인터넷이 차단된 Windows PC에서 실행되는 한글(HWP/HWPX) 보조 프로그램입니다. 한글에서 문단을 블록 지정하고 **변환**을 누르면, 선택된 각 문단의 실제 선행 일반 공백(U+0020) 수에 따라 기호와 글자 모양을 적용합니다.

이 프로그램은 파일을 열거나 저장하거나, 클립보드·키보드·마우스를 제어하지 않습니다. 실행 중인 한글의 OLE Automation 객체에 연결하여 현재 활성 문서의 선택영역만 직접 수정합니다.

## 사용자 흐름

1. 한글에서 변환할 문장을 블록 지정합니다.
2. `PublicHwpFormatter.exe`에서 **변환**을 누릅니다.
3. 지정한 문단만 즉시 바뀝니다.

| 실제 선행 공백 | 결과 (원래 공백은 기호 왼쪽에 보존) | 기본 글꼴 / 크기 |
| --- | --- | --- |
| 1개 | 공백 1개 + `□ ` | 휴먼명조 / 15pt |
| 2개 | 공백 2개 + `◦ ` | 휴먼명조 / 14pt |
| 3개 | 공백 3개 + `- ` | 휴먼명조 / 13pt |
| 0개 | 기본 규칙은 변경 없음. **설정**에서 0개 규칙을 지정하면 해당 기호 삽입 | 설정값 |
| 4개 이상 | 변경 없음, 제외로 집계 | - |

탭으로 시작하거나 일반 공백 뒤에 탭이 이어지는 문단은 변환하지 않습니다. 이미 공백 뒤에 `□`, `◦`, `○`, `-`가 있는 문단도 중복 변환하지 않습니다.

## 설계 요약

```text
WinForms UI
    ├─ %LOCALAPPDATA%\PublicHwpFormatter\config.json (로컬 설정)
    ├─ 규칙 엔진 (순수 C#, 단위 테스트 가능)
    └─ HWP COM 어댑터
         ├─ ROT에서 실행 중인 HWPFrame.HwpObject 연결
         ├─ GetSelectedPosBySet + InitScan(0xFF)로 블록 좌표만 읽기
         ├─ GetTextFile(TEXT, saveblock)로 블록의 실제 공백을 확인
         ├─ InsertText로 선행 공백 뒤에 기호만 삽입
         └─ CharShape로 선택된 문단 범위의 글꼴/크기 지정
```

한글 제어 계층과 문단 규칙은 분리되어 있습니다. 새 규칙(예: 4개 공백 → `·`, 12pt)은 `config.json`의 `levels`에 추가할 수 있습니다.

## 개발 및 빌드

필수: Windows 10/11, .NET SDK 8(개발자만), 한글은 통합 테스트 시에만 필요합니다.

```powershell
dotnet restore PublicHwpFormatter.sln
dotnet build PublicHwpFormatter.sln --no-restore
dotnet run --project tests\PublicHwpFormatter.Tests\PublicHwpFormatter.Tests.csproj --no-build
.\scripts\build.ps1 -Both
```

빌드 산출물은 `dist\PublicHwpFormatter-win-x86` 및 `dist\PublicHwpFormatter-win-x64`입니다. 한글 설치 비트 수와 같은 폴더를 배포합니다. 자세한 절차는 [DEPLOYMENT.md](DEPLOYMENT.md), 사용법은 [USER_MANUAL.md](USER_MANUAL.md), 테스트는 [TEST.md](TEST.md)를 참조하세요.

## 한글 Automation 근거 및 제약

한컴은 OLE Automation으로 외부 클라이언트가 한글을 제어할 수 있도록 안내하고 있으며, 공식 가이드와 보안모듈 배포처를 제공합니다. [한컴 한글 Automation 개발 가이드](https://developer.hancom.com/hwpautomation)를 기준으로 구현했습니다.

`GetSelectedPosBySet`은 현재 블록의 시작·끝 위치를 제공하고, 한컴 개발자 포럼은 해당 메서드가 HwpObject typelib에도 제공됨을 명시합니다. 이 프로젝트는 그 위치와 `InitScan`의 선택 블록 범위를 함께 사용하므로 문서 전체를 스캔하지 않습니다.

한글 버전별 실제 동작은 제품 패치 수준, 문서 보호 상태, 32/64비트 일치 여부에 영향을 받습니다. HWP 2020/2022/2024에서 배포 전 수동 시험을 완료해야 합니다. 이 저장소는 한글이 설치되지 않은 환경에서 빌드·규칙 테스트만 검증되었습니다.

## 라이선스 주의

한컴 개발자 페이지는 한글 Automation의 비상업적 개인 사용은 자유롭게 안내하되, 상업용 솔루션/응용프로그램 개발에는 별도 라이선스 승인이 필요할 수 있다고 고지합니다. 공공기관 내부 배포라도 조달·유지보수·제3자 배포 조건에 따라 한컴에 사용권을 확인한 후 배포하세요.
