# FireCoop Physics Engineering Harness

Unity 6에서 Step 1~5 물리 하네스를 직접 실행하고 전환해 볼 수 있는 프로젝트입니다.
각 단계는 전역 `PhysicsTickCoordinator` 충돌을 막기 위해 한 번에 하나만 로드됩니다.

## Unity Editor에서 실행

1. Unity Hub에서 이 폴더를 Unity `6000.3.20f1`로 엽니다.
2. `Assets/FireCoop/Scenes/FireCoopHarnessDemo.unity` 씬을 엽니다.
3. Play 버튼을 누릅니다.

씬을 다시 만들려면 `FireCoop > Demo > Create or Refresh Playable Scene`, 바로 실행하려면
`FireCoop > Demo > Open and Play` 메뉴를 사용합니다.

## 조작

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

## macOS 실행 파일 빌드

Unity 메뉴에서 `FireCoop > Demo > Build macOS Player`를 선택합니다. 결과는
`Builds/FireCoopHarness.app`에 생성되며 `Builds/`는 Git 추적에서 제외됩니다.
빌드가 끝나면 Finder에서 앱을 열거나 다음 실행 파일을 직접 실행할 수 있습니다.

`Builds/FireCoopHarness.app/Contents/MacOS/FireCoop Physics Harness`

## 테스트

Unity Test Framework의 EditMode와 PlayMode 전체 스위트를 실행할 수 있습니다.
`PlayableHarnessPlayModeTests`는 데모 씬에서 5개 단계를 순서대로 전환하고 싱글턴 누수를
검사합니다. 현재 누적 결과는 EditMode `111 / 111`, PlayMode `53 / 53`입니다.
