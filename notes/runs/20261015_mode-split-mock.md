# 2026-10-15 뷰어 일반/고급 모드 완전 분리 시안

- 산출물: `notes/mocks/2026-10-15_mode-split/mode-split-mocks.html` (+ `current-viewer.png` = 현재 뷰어 실제 렌더). 앱 코드는 아직 안 바꿨다. 승인 전 구현 금지.
- 현황: 지금은 두 모드가 같은 화면(2줄 리본 + 왼쪽 트리)이고 도구만 줄고 늘어난다(`ViewerWindow.Mode.cs`, `ViewerAdvancedMode` 설정, `IsAdvancedOnlyTool`).
- 안: 일반 = 두 줄(파일·보기 / 이름 붙은 도구 묶음: 마크업·영역·편집·변형·색/굵기/기록) + 접을 수 있는 왼쪽 캡처 목록 + 상태 줄. 쓰던 기능은 빼지 않고 정돈만(2026-10-15 사용자 지적 "너무 간소화"로 첫 안의 7개 알약을 철회). 고급 = 메뉴 줄 + 옵션 줄 + 세로 도구함 + 오른쪽 패널(탐색기·속성·레이어·팔레트·기록) + 상태 줄. 같은 그림·같은 되돌리기 기록을 공유.
- 조사: REA(`rea-agents` 6.5.0)를 Claude Code에 설치(스킬 `~/.claude/skills/reverse-engineer-anything`, MCP 등록 `~/.claude.json`, 백업 `.rea.backup`). `ezCapture.dll`을 `inspect-managed-artifact`/`inspect-managed-members`로 정적 점검만 했다(실행·디컴파일 없음). photocraft는 README·구성 읽기. 상용 프로그램이므로 화면 구조 관찰까지만, 코드·자산·문구 복제 없음. 점검 결과 원본은 스크래치에만 둠.
- 다음(승인 후): M1 일반 화면 틀 → M2 고급 화면 틀 → M3 고급 오른쪽 패널 → M4 전환 상태 유지·접근성. 이전 pane 분리 방법(이벤트 전달, 스타일 병합, 구성 테스트)을 그대로 쓴다.
- `NEEDS_USER_UI_CHECK`: 시안의 배치·도구 구성·모드 이름(일반/고급)이 맞는지 사용자 육안 확인.
