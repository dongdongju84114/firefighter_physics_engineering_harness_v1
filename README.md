# FireCoop Training Yard + Physics Engineering Harness

Unity 6에서 플레이할 수 있는 소방 훈련장 게임 데모와 Step 1~5 물리 하네스를 함께
제공하는 프로젝트입니다. 게임 데모는 외부 3D 에셋 없이 절차형 소방관, 호스·노즐,
소방서·훈련 타워·컨테이너·소방차 맵, 화재 목표, 젖는 바닥 격자와 local loopback
동료 표시를 런타임에 생성합니다.

## 소방 훈련 게임 실행

### Unity Editor

1. Unity Hub에서 이 폴더를 Unity `6000.3.20f1`로 엽니다.
2. `Assets/FireCoop/Scenes/FireCoopTrainingGame.unity` 씬을 엽니다.
3. Play 버튼을 누릅니다.

씬을 다시 만들려면 `FireCoop > Game > Create or Refresh Training Game`, 바로 실행하려면
`FireCoop > Game > Open and Play` 메뉴를 사용합니다.

### 조작

- `WASD`: 이동
- `Shift`: 달리기
- `Space`: 점프
- 마우스 / 방향키: 3인칭 카메라와 노즐 조준
- 마우스 왼쪽: 물 분사
- `R`: 미션 초기화
- `P`: 일시정지
- `Esc`: 마우스 커서 잠금 해제/전환
- 커서가 풀린 상태에서 게임 화면 클릭: 카메라 조작 다시 시작

4개의 화재를 모두 진압하면 미션이 완료됩니다. 중앙의 8개 타일은 같은 authoritative
water jet을 받아 실제 `WettableSurface` 상태와 마찰 재질이 변합니다. 불에 물이 실제로
명중하면 청백색 증기, 조준점 피드백과 진압 퍼센트가 표시되고 완전히 꺼지면 `FIRE OUT`
배너가 나타납니다.

### macOS 실행 파일

Unity 메뉴에서 `FireCoop > Game > Build macOS Training Game`을 선택합니다. 결과는
`Builds/FireCoopTrainingGame.app`에 생성되며, Finder에서 바로 열거나 다음 실행 파일을
직접 실행할 수 있습니다.

`Builds/FireCoopTrainingGame.app/Contents/MacOS/FireCoop Training Yard`

게임의 네트워크 표시는 실제 local loopback host + client 3개 연결 수를 사용합니다.
동료 마네킹 이동은 연결 상태를 보여 주는 로컬 시각 프록시이며 온라인 멀티플레이나
Steam lobby/relay는 아직 포함하지 않습니다.

## 엔지니어링 하네스 실행

### Unity Editor에서 실행

1. Unity Hub에서 이 폴더를 Unity `6000.3.20f1`로 엽니다.
2. `Assets/FireCoop/Scenes/FireCoopHarnessDemo.unity` 씬을 엽니다.
3. Play 버튼을 누릅니다.

씬을 다시 만들려면 `FireCoop > Demo > Create or Refresh Playable Scene`, 바로 실행하려면
`FireCoop > Demo > Open and Play` 메뉴를 사용합니다.

### 하네스 조작

- `1`~`5`: Active Ragdoll, Dual-Hand Grip, Hose/Recoil, Wet Surface,
  Loopback Network 단계 전환
- `R`: 현재 단계 초기화
- `P`: 일시정지
- `Q` / `E`: 왼손 / 오른손 그립
- `Space`: 호스 압력 적용
- `WASD`: Active Ragdoll 이동 의도
- `L`: Active / Limp 래그돌 모드 전환

5단계 네트워크 데모는 로컬 loopback host + client 3개를 사용합니다. Steam SDK나
실제 Steam lobby/relay에는 연결하지 않습니다.

### 하네스 macOS 실행 파일 빌드

Unity 메뉴에서 `FireCoop > Demo > Build macOS Player`를 선택합니다. 결과는
`Builds/FireCoopHarness.app`에 생성되며 `Builds/`는 Git 추적에서 제외됩니다.
빌드가 끝나면 Finder에서 앱을 열거나 다음 실행 파일을 직접 실행할 수 있습니다.

`Builds/FireCoopHarness.app/Contents/MacOS/FireCoop Physics Harness`

## 테스트

Unity Test Framework의 EditMode와 PlayMode 전체 스위트를 실행할 수 있습니다.
`PlayableHarnessPlayModeTests`는 데모 씬에서 5개 단계를 순서대로 전환하고 싱글턴 누수를
검사합니다. `TrainingGamePlayModeTests`는 authoritative water jet으로 화재가 완전히
진압되고, 벽 차폐가 적용되며, 젖음 타일과 미션 재시작 상태가 갱신되는지 검사합니다.
현재 누적 결과는 EditMode `112 / 112`, PlayMode `55 / 55`입니다.
