## MonitorLock v1.0.0

게임 중 마우스가 보조 모니터로 넘어가는 것을 막아주는 Windows 프로그램의 첫 배포입니다.

### 다운로드

- `MonitorLock.zip`: 압축 해제 후 `MonitorLock.exe` 실행
- `MonitorLock-Guide.pdf`: 실제 UI 이미지가 포함된 9쪽 상세 사용 설명서
- `MonitorLock-Source.zip`: 소스 코드와 문서
- `MonitorLock-Blog-Images.zip`: 블로그 게시용 화면 이미지

### 주요 기능

- 선택 모니터에 마우스 잠금. Alt+Tab으로 다른 창을 사용해도 유지
- 모니터별 단독 출력, 전체 확장, 이전 화면 구성 복원
- 키 1개 또는 2~3개 동시 조합을 기능별로 직접 등록
- 추가 연결된 모니터의 단독 표시/잠금 항목 자동 추가
- 트레이 실행, 별명, 설정 자동 저장, 임시 이동 허용
- 화면 변경 15초 확인/되돌리기 및 별도 프로세스의 비정상 종료 복구

기본 잠금/해제는 `Ctrl + Alt + L`, 해제 전용은 `Ctrl + Alt + U`, 고정 긴급 해제는 `Ctrl + Alt + Pause`입니다.

Windows 10/11 및 .NET Framework 4.8 이상을 대상으로 제작했습니다. 실제 검증은 Windows 11 듀얼 모니터에서 진행했습니다. 자동 검사 16개, 실제 시스템 검사 5개가 통과했습니다. Windows 10 기기, 3대 이상 모니터 및 모든 게임/안티치트 조합의 실기 검증은 아직입니다.

설정은 실행 파일 옆 `UserData`에 저장됩니다. `.config`와 `.ico` 파일은 실행 파일 옆에 두세요.
