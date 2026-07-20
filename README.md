# FireCoop Training Yard + Physics Engineering Harness

Unity 6에서 플레이할 수 있는 소방 훈련장 게임 데모와 Step 1~5 물리 하네스를 함께
제공하는 프로젝트입니다. 게임 데모는 외부 3D 에셋 없이 절차형 소방관, 호스·노즐,
소방서·훈련 타워·컨테이너·소방차와 한국형 복도식/타워형 아파트, 화재 목표, 시민 구조,
물리 집기, 젖는 바닥 격자와 local loopback 동료 표시를 런타임에 생성합니다. 훈련 구역은
144 × 84 크기로 확장되어 서비스 도로, 소방차 집결 주차장, 북쪽 휴게 공원을 포함합니다.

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
- 마우스 / 방향키: 1인칭 카메라와 노즐 조준
- 마우스 왼쪽: 물 분사
- `E`: 시민 부축 / 가구·생활 소품 집기 / 들고 있는 물건 내려놓기
- 마우스 오른쪽: 소형·중형 소품 던지기 / 대형 가구 내려놓기
- `C`: 캐릭터 장비 보관함 열기
- `R`: 미션 초기화
- `P`: 일시정지
- `Esc`: 마우스 커서 잠금 해제/전환
- 커서가 풀린 상태에서 게임 화면 클릭: 카메라 조작 다시 시작

야외 화재 2개와 아파트 실내 화재 4개를 진압한 뒤, 복도식/타워형 아파트에 갇힌 시민
4명을 `E`로 부축해 시작 지점 앞의 초록색 `SAFE RESCUE ZONE`까지 데려오면 미션이
완료됩니다. 시민이 있는 세대의 불이 남아 있으면 구조를 시작할 수 없습니다. 실내 벽은
물줄기를 실제로 차폐하므로 문을 통과해 방 안에서 진압해야 합니다. 플레이 중 카메라는
소방관 눈높이의 1인칭 시점으로 고정되고 충돌 캡슐 안에 유지되어 실내 벽을 뚫지 않습니다.

활성 화염에 소방관이 닿으면 HUD의 HP가 화염 세기에 따라 감소하고 화면 가장자리가 붉게
점멸합니다. HP가 0이 되면 이동, 점프, 물 분사와 상호작용이 중단되며 `R`을 눌러 체력,
화재, 시민, 집기와 임무 상태를 함께 초기화할 수 있습니다. 완전히 진압된 화염은 더 이상
접촉 피해를 주지 않습니다.

두 아파트에는 의자, 소파, 침대, 식탁, 책장, 냉장고, TV, 주전자, 냄비, 프라이팬,
밥솥, 머그 등 30개의 물리 집기가 있습니다. 소품은 집어 던질 수 있고 authoritative
water jet으로 밀 수 있습니다. 소파·식탁·책장·침대·냉장고 같은 대형 가구는 들고
이동할 때 속도가 느려지며 던질 수는 없지만, 문이나 복도에 내려놓아 길을 막는 물리
장애물로 사용할 수 있습니다. `R`로 미션을 초기화하면 시민과 모든 가구가 원래 위치로
돌아옵니다.

중앙의 8개 타일은 같은 authoritative water jet을 받아 실제 `WettableSurface` 상태와
마찰 재질이 변합니다. 불에 물이 실제로 명중하면 청백색 증기, 조준점 피드백과 진압
퍼센트가 표시되고 완전히 꺼지면 `FIRE OUT` 배너가 나타납니다.

`C`를 누르면 게임 안에서 캐릭터를 실시간으로 커스터마이징할 수 있습니다. 6개의 직군
프리셋과 4개의 체형, 피부색·방화복·바지·헬멧·반사띠 색상, 바이저·SCBA·헬멧 램프·
무전기 장착 여부를 조합할 수 있습니다. `APPLY`는 현재 실행에만 적용하고,
`SAVE & CLOSE`는 다음 실행에서도 같은 외형을 불러옵니다. `CANCEL`, `C`, `Esc`는 패널을
열기 전 모습으로 되돌립니다. 패널의 버튼 또는 `V`로 `VIEW: FRONT/BACK`을 전환해
장비의 앞뒤를 확인할 수 있습니다. 패널을 연 동안에만 전신 3인칭 프리뷰로 전환되고,
닫으면 즉시 1인칭 시점으로 돌아옵니다. 패널이 열린 동안에는 이동과 물 분사가 차단됩니다.

로컬 플레이어의 저장 외형은 P1에만 적용됩니다. P2~P4 loopback 표시 캐릭터는 서로 다른
고정 프리셋을 사용하며, 외형 설정은 물리 권위나 네트워크 스냅샷에 영향을 주지 않습니다.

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
검사합니다. `TrainingGamePlayModeTests`는 authoritative water jet으로 야외/실내 화재가
완전히 진압되고, 벽 차폐가 적용되며, 물리 집기가 물에 밀리고 집기·투척되는지, 시민
안전 조건과 구조 구역 판정, 실내 1인칭 카메라, 젖음 타일과 미션 재시작 상태가 갱신되는지
검사합니다.
현재 누적 결과는 Unity Test Runner가 생성한 `TestResults` XML에서 확인할 수 있습니다.
