# MonitorLock



Windows 10/11용 휴대용 모니터 전환 및 커서 잠금 앱입니다.



## 빌드



Windows PowerShell에서 실행합니다. Windows에 포함된 .NET Framework C# 컴파일러를 사용하며 NuGet이나 인터넷 다운로드는 필요하지 않습니다.



```powershell

.\build.ps1

```



결과는 `dist/MonitorLock.exe` 하나이며 이 파일만 배포합니다(v6).
- 아이콘: `MonitorLock.ico`를 Win32 아이콘과 관리 리소스(`MonitorLock.ico`)로 함께 넣고, `Program.LoadIcon`이 리소스에서 트레이·창 아이콘을 읽습니다. 실행 파일 옆 `.ico`는 예비로만 씁니다.
- DPI: `app.manifest`의 `dpiAwareness`(PerMonitorV2)로 프로세스가 물리 픽셀 좌표를 씁니다. `MonitorLock.exe.config`는 배포하지 않으며, 저장소의 파일은 개발·검사 도구용입니다. 설정 파일이 없으면 Windows Forms의 화면별 자동 크기 조정은 꺼지므로, 배율이 다른 모니터로 창을 옮겨도 창 크기는 그대로입니다(좌표 계산에는 영향 없음). 이때 Windows Forms는 `DeviceDpi`를 96으로 보고하므로, 폼이 만들어진 뒤 추가하는 행의 크기는 `Theme.Scale`(설정 파일이 있으면 `DeviceDpi`, 없으면 시스템 DPI)로 맞춥니다. `DeviceDpi`를 직접 쓰지 마세요.
- 하지 말 것: 실행 중 실행 파일 옆에 숨김 파일을 만들고 자기 자신을 다시 실행하는 방식은 Norton 등 백신의 행위 탐지(IDP.HELU.PSD11)에 걸려 실행 파일이 삭제되고 재시작이 요구되었습니다. v6 개발 중 실제로 겪은 일이라 이 방식은 쓰지 않습니다. .NET Framework 4.8 이상이 필요합니다. `make_icon.py`는 아이콘을 변경할 때만 필요하며 Pillow를 사용합니다. 이미 생성한 아이콘이 포함되어 있습니다.



## 구조



`build.ps1`은 `src` 아래의 모든 `.cs`를 하위 폴더까지 컴파일합니다. 파일은 기능별로 나눠 한 파일이 커지지 않게 합니다.



- `src/Program.cs`: 단일 인스턴스, 숨김 watchdog 프로세스, 예외 복구, 진단 진입점.

- `src/Core/`: Windows UI와 무관한 핵심 로직.

  - `Native.cs`: Windows 디스플레이, 커서, 입력 API와 native ABI.

  - `Displays.cs`: 물리 모니터 식별, 실제 픽셀 좌표, 단독 출력, 확장, 즐겨찾기 배치 적용(`ApplyLayout`), 정확한 구성 캡처와 복원.

  - `Hotkeys.cs`: 전용 입력 스레드의 키보드/마우스 훅, 조합 키, 녹화, 진입 금지 경계(`SetBarriers`).

  - `Barriers.cs`: 진입 금지 규칙(`Barrier.Resolve` 경계 처리, `Nearest`, 막힌 화면 판별 `Unreachable`).

  - `Games.cs`: 잠금 우선순위(`LockPolicy`), 게임 규칙 매칭, 창/프로세스 조회, 창 활성화.

  - `Layouts.cs`: 화면 구성 즐겨찾기의 배치 규칙(`PresetLayout`).

  - `Storage.cs`: 원자적 XML 설정 저장과 로컬 진단 로그.

- `src/UI/`: 화면. `MainForm`은 partial class로 기능별 파일에 나뉩니다.

  - `MainForm.cs`(상태·시작·종료·공통), `MainForm.ControlTab.cs`, `MainForm.Games.cs`, `MainForm.Shortcuts.cs`, `MainForm.Presets.cs`, `MainForm.Barriers.cs`, `MainForm.Actions.cs`, `MainForm.Policy.cs`, `MainForm.Tray.cs`.

  - `Theme.cs`, `MonitorMap.cs`, `RecordDialog.cs`, `AppPicker.cs`, `PresetDialog.cs`, `ConfirmDisplay.cs`.

- `src/Tests/`: `SelfTests.cs`(실행기)와 영역별 검사 파일, `SystemTests.cs`(실제 Windows 검사).



## 설명서



`docs/guide/MonitorLock-Guide.html`이 PDF 설명서의 원본입니다. 캡처는 `docs/screenshots/`를 씁니다. Edge로 PDF를 다시 만듭니다.



```powershell

& "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe" --headless=new --no-pdf-header-footer --print-to-pdf="$PWD\docs\MonitorLock-Guide.pdf" "$PWD\docs\guide\MonitorLock-Guide.html"

```



## 검사



기본 검사는 모니터 정보를 읽지만 화면 구성과 커서 잠금을 변경하지 않습니다.



```powershell

$p = Start-Process .\dist\MonitorLock.exe -ArgumentList '--self-test --data-dir "C:\temp\MonitorLock-test"' -Wait -PassThru

$p.ExitCode

```



`--system-test`는 실제 커서 제한, SendInput 실제 마우스 입력으로 진입 금지 경계, 각 모니터 단독 출력, 비활성 화면 활성화, 확장/복원, 즐겨찾기 재적용과 주 모니터 변경, 강제 종료 watchdog을 검사합니다. 진입 금지 검사는 커서가 금지 화면에 들어가면 즉시 실패하고, 실행 중 누가 실제 마우스를 움직여 정확한 멈춤 위치만 어긋난 경우는 최대 3번 다시 시도합니다. 실제 화면이 잠시 변경됩니다. 새 테스트 폴더를 지정하고 평상시 작업이 없는 상태에서 실행하세요. 마지막에 원래 화면 구성으로 복구합니다. 결과는 지정한 폴더의 `system-test.txt`에 기록됩니다.



`--diagnose --data-dir <폴더>`는 모니터와 OS 상태를 `diagnostics.txt`에 저장합니다.



`--watch`와 `--safety-probe`는 내부 보조 프로세스용이므로 직접 실행하지 마세요.



## 설계상 동작



커서는 `ClipCursor`로 제한하고 60ms UI timer가 제한을 재적용합니다. 매 tick마다 `LockPolicy.Decide`가 상태 하나를 정합니다.



```

화면 변경 중·Windows 잠금 > 다녀오기·임시 이동 > 수동 잠금 > 게임 자동 잠금(일시 중지 제외) > 자유 이동

```



수동 잠금은 창의 활성 상태와 연동하지 않습니다. 자동 잠금은 전경 창의 실행 파일 이름이 등록한 게임과 같을 때만 적용합니다. MonitorLock이 건 제한만 해제하므로 게임 자체의 `ClipCursor`는 건드리지 않습니다. Windows 잠금 화면, 장치 분리, 완전 종료는 예외로 해제합니다.



키보드 훅 설치는 시작할 때 3번까지 시도하고, 실패해도 예외를 던지지 않습니다(`Hotkeys.Install`은 bool, `LastError`에 Win32 오류). `MainForm.StartHotkeys`가 상태 줄로 알리고 3초마다 다시 시도합니다. 긴급 해제는 `RegisterHotKey`로 따로 등록하므로 훅 없이도 동작합니다.



입력 훅은 전용 스레드의 메시지 루프에서 실행합니다. UI 스레드가 바빠도 시스템 입력이 지연되지 않습니다. 마우스 훅(WH_MOUSE_LL)은 마우스 버튼 단축키가 있거나 녹화 중일 때만 설치합니다. 훅 스레드는 설정 목록의 복사본(`SetBindings`)만 읽습니다.



다녀오기는 출발 커서 위치와 전경 창을 기억합니다. 돌아올 때 `AttachThreadInput` + `SetForegroundWindow`로 게임 창을 다시 활성화합니다.



폼은 `SuspendLayout` 상태에서 컨트롤을 만든 뒤 `Theme.Finish`로 DPI 자동 크기 조정을 적용합니다. 나중에 만드는 행은 `Theme.Fit`으로 같은 배율을 적용합니다. 프로세스 메모리 변경, 게임 DLL 주입, 키 입력 내용 기록은 사용하지 않습니다.



기본 단축키는 Ctrl+Alt+L / U / C / E이고, 고정 긴급 해제는 Ctrl+Alt+Pause입니다. Hook에서 인식한 조합의 마지막 키는 전달하지 않으며 먼저 누른 키는 전달될 수 있습니다. 모든 게임/안티치트와의 호환성을 보장하지 않습니다.



화면 구성 즐겨찾기는 모니터를 장치 경로(`MonitorInfo.Id`)로 저장하고, 적용할 때 현재 어댑터 LUID·target id(`Key`)로 찾습니다. 좌표는 주 모니터가 (0,0)이 되도록 저장합니다. `Displays.ApplyLayout`은 두 단계입니다. 먼저 고른 모니터만 켜고(켜져 있던 경로는 소스와 모드를 유지, 새로 켜는 경로는 Windows가 모드를 정함), 다시 조회해 저장한 위치를 지정합니다. 위치가 거부되면 실제 크기로 나란히 놓는 `PresetLayout.Compact`로 다시 시도합니다. 해상도와 주사율은 바꾸지 않습니다.



진입 금지는 마우스 훅(WH_MOUSE_LL)의 이동 메시지에서 `Barrier.Resolve`로 다음 위치를 정합니다. 금지 화면으로 들어가는 이동은 막고(`SetCursorPos`로 경계까지만 이동) 비스듬한 이동은 경계를 따라 남깁니다. 잠금 중(MonitorLock이나 게임이 커서를 가둔 상태)에는 끼어들지 않습니다. 다녀오기 대상 화면은 다녀오는 동안 금지에서 빠집니다. 훅이 보지 못한 이동(다른 프로그램의 커서 이동)은 60ms 정책 타이머가 가장 가까운 허용 화면으로 돌려놓습니다.



여러 번 다시 그리는 목록(단축키·게임·즐겨찾기)은 `ClearRows`로 지웁니다. 공용 ToolTip 등록과 버튼의 ContextMenuStrip을 먼저 해제해야 메모리가 늘지 않습니다.



화면 모드 변경은 `SetDisplayConfig`를 사용하며 적용 전 네이티브 경로와 모드 배열을 XML로 보관합니다. 미확인 상태에서 부모 프로세스가 종료되면 별도 프로세스가 화면을 복구하고 확장된 바탕화면에서 커서 제한도 다시 해제합니다.



설정은 기본적으로 실행 파일 옆 `UserData/`에 저장합니다. 단축키, 모니터 선택, 게임 목록은 유지하지만 활성 잠금 상태는 재시작 시 복원하지 않습니다. `Settings.Version`은 5이며 v1~v4 파일도 없는 항목을 기본값으로 채워 읽습니다. 자동 시작 등록이나 설치 작업은 하지 않습니다.



## 참고한 Windows 공식 문서



- [ClipCursor](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-clipcursor)

- [QueryDisplayConfig](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-querydisplayconfig)

- [SetDisplayConfig](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setdisplayconfig)

- [RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey)

- [Windows Forms High DPI](https://learn.microsoft.com/en-us/dotnet/desktop/winforms/high-dpi-support-in-windows-forms)

