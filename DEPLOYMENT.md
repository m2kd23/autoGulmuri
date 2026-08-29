# 배포 가이드

## 배포 원칙

- 대상 PC: Windows 10/11 + 정식 한컴오피스 한글 설치 PC
- 네트워크: 필요 없음. 프로그램은 HTTP, 외부 API, 클라우드, 업데이트 기능을 포함하지 않습니다.
- 권한: 일반 사용자 권한(`asInvoker`)만 요청합니다.
- 문서: 프로그램은 현재 열린 한글 문서만 Automation으로 조작하며, 문서를 열기·저장·복사·전송하지 않습니다.

## 빌드

개발 PC에서 PowerShell을 열고 다음을 실행합니다.

```powershell
.\scripts\build.ps1 -Both
```

두 폴더가 생성됩니다.

```text
dist/
  PublicHwpFormatter-win-x86/  # 32비트 한글용
  PublicHwpFormatter-win-x64/  # 64비트 한글용
```

각 폴더는 self-contained .NET 배포본입니다. 대상 PC에 Python, .NET SDK, Visual Studio, Node.js를 설치할 필요가 없습니다. 런타임 DLL은 EXE와 함께 있어야 하므로 폴더 전체를 복사합니다.

## 대상 PC 배포

1. 한글 설치 비트 수를 확인합니다. **Windows가 64비트여도 한글이 32비트면 반드시 `win-x86` 폴더를 사용합니다.**
2. 같은 비트 수의 `PublicHwpFormatter-win-x86` 또는 `PublicHwpFormatter-win-x64` 폴더 전체를 내부망 PC의 쓰기 가능한 위치에 복사합니다.
3. 폴더에 다음이 있는지 확인합니다.

   ```text
   PublicHwpFormatter.exe
   config.json (첫 실행 시 사용자 설정의 초기값으로 사용)
   *.dll 및 .NET 런타임 파일
   USER_MANUAL.md
   DEPLOYMENT.md
   SECURITY.md
   TEST.md
   ```

4. 한글을 실행하고 문서를 연 상태에서 `PublicHwpFormatter.exe`를 실행합니다.
5. [TEST.md](TEST.md)의 현장 통합 테스트를 수행합니다.

한글 창이 보이는데도 연결되지 않으면 `HwpAutomationDiagnostic.ps1`을 PowerShell에서 실행합니다. `ROT` 항목이 없으면 한글과 EXE의 비트 수 및 권한 수준이 다를 가능성이 큽니다. 한글을 관리자 권한으로 실행했다면 EXE도 같은 권한으로 실행하거나, 두 프로그램을 모두 일반 권한으로 다시 시작합니다.

## 한글 보안모듈(FilePathCheckDLL)

이 프로그램은 `Open`, `Save`, `SaveAs`, `Insert` 등 로컬 파일 접근 Automation API를 사용하지 않으므로 **FilePathCheckDLL 보안모듈을 배포하거나 레지스트리에 등록하지 않습니다.** 따라서 프로그램 코드도 `RegisterModule`을 호출하지 않습니다.

한컴 공식 개발 가이드는 파일 접근/저장 Automation 사용 시 보안 승인 메시지를 처리하기 위한 `FilePathCheckerModuleExample.dll` 및 등록 방식을 제공하고 있습니다. 이 도구에 그 DLL을 임의로 포함하지 마세요. 향후 파일 기능을 추가해야 할 때만 다음을 모두 충족한 뒤 별도 릴리스로 검토합니다.

1. 한컴 공식 사이트에서 해당 한글 버전에 맞는 모듈을 직접 취득한다.
2. 한컴의 안내에 따라 `HKEY_CURRENT_USER\Software\HNC\HwpAutomation\Modules` 아래에 현재 사용자 범위로 등록한다.
3. 프로그램에서 공식 모듈명으로 `RegisterModule("FilePathCheckDLL", "...")`를 호출한다.
4. DLL의 출처·해시·라이선스·배포 권한을 기관 보안 및 한컴 라이선스 담당자에게 검토받는다.

관리자 권한으로 HKLM을 수정하거나, 인터넷에서 출처 불명의 DLL을 내려받거나, 다른 제품의 보안모듈을 재배포해서는 안 됩니다.

## 호환성 검증

HWP 2020, 2022, 2024 각각에서 다음을 확인합니다.

- 한글과 EXE 비트 수가 일치할 때 실행 중인 한글 연결 성공
- 새 HWP, 기존 HWP, HWPX 문서에서 블록 선택 인식
- 본문·표 셀의 1~3개 실제 공백 변환
- 글꼴/크기 적용, 재실행 시 중복 방지
- 문서 보호·읽기 전용 문서에서 안전한 오류 처리
- 변환 뒤 한글 화면이 즉시 갱신되는지

`GetSelectedPosBySet`은 HwpObject typelib에 존재하지만 일부 공식 PDF의 설명이 최신화되어 있지 않을 수 있습니다. 한컴 개발자 포럼도 이 차이를 안내합니다. 따라서 특정 패치 버전에서 실패하면 HWP 버전·비트 수·오류 유형만 수집하여(문서 원문 제외) 한컴 지원 채널에 문의하세요.

## 라이선스

한컴의 Automation 개발 가이드는 상업적 솔루션/응용프로그램 개발에 별도 라이선스 승인이 필요할 수 있다고 명시합니다. 이 소스코드를 납품, 유상 유지보수, 외부 재배포, 타 제품 내장에 사용하기 전 한컴에 사용 범위를 문의하고 서면 확인을 보관하세요.
