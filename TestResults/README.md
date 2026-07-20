# Unity 하네스 테스트 결과

- 실행 일시: 2026-07-20 (Asia/Seoul)
- Unity: `6000.3.20f1` Apple Silicon
- Test Framework: `1.6.0`
- 현재 구현·실행 범위: Step 1 Active Ragdoll → Step 2 Dual-Hand Grip → Step 3 Hose/Pressure/Recoil → Step 4 Wet Surface/Friction → Step 5 Server-Authoritative Networking
- 고정 seed: `20260720`

## 순차 실행 결과

| 단계 | EditMode | PlayMode | 결과 파일 |
|---|---:|---:|---|
| Step 1 | 24 / 24 | 7 / 7 | `editmode.xml`, `playmode.xml` |
| Step 2 누적 회귀 | 35 / 35 | 25 / 25 | `editmode-step2.xml`, `playmode-step2.xml` |
| Step 3 누적 회귀 | 59 / 59 | 37 / 37 | `editmode-step3.xml`, `playmode-step3.xml` |
| Step 4 누적 회귀 | 82 / 82 | 44 / 44 | `editmode-step4.xml`, `playmode-step4.xml` |
| Step 5 누적 회귀 | 110 / 110 | 52 / 52 | `editmode-step5.xml`, `playmode-step5.xml` |
| Unity 실행 데모 누적 회귀 | 111 / 111 | 53 / 53 | `editmode-full.xml`, `playmode-full.xml` |
| 소방 훈련 게임 누적 회귀 | 112 / 112 | 55 / 55 | `editmode-training-game.xml`, `playmode-training-game.xml` |

Step 5 누적 회귀에는 Step 1~4 테스트가 모두 포함된다. Step 5에서 추가된 테스트는 EditMode 28개, PlayMode 8개다.

Unity 실행 데모에서 추가한 EditMode 1개는 scene/build 설정, prefab reference와 missing
script를 검사한다. PlayMode 1개는 Step 1~5를 순서대로 로드해 각 단계를 실제 fixed tick까지
유지하고, 활성 `PhysicsTickCoordinator` 1개, stage readiness, local loopback peer 4개와 종료 후
singleton/global time 복원을 검사한다. 별도 macOS Development Player 빌드도 5단계 자동
스모크를 종료 코드 `0`과 `[HARNESS_DEMO_SMOKE_PASS]`로 통과했다.

소방 훈련 게임에서 추가한 EditMode 1개는 별도 게임 씬, 기존 하네스의 첫 번째 build
entry 유지, game assembly reference와 missing script를 검사한다. PlayMode 2개는 잘못된 초기화의
즉시 정리와, 실제 `WetSurfaceHarness` 하나를 기반으로 한 절차형 맵 187개 파츠, 소방관
28개 파츠, 화재 수신기 4개, wet tile 8개, local loopback peer 4개 구성을 검사한다. 테스트
분사는 기존 pressure → dynamic nozzle → `FluidJetGameplayCaster` → `IFluidReceiver` 경로로
벽 차폐와 네 화재의 완전 진압, 바닥 wetness 증가 및 재시작 시 dry reset을 확인한다. 씬
종료 후 coordinator·force queue·receiver registry·surface scheduler와 전역 렌더/시간 상태
복원도 검사한다.

별도 macOS Development Player `Builds/FireCoopTrainingGame.app`의 자동 스모크도 화재
`4 / 4`, wetness `0.173`, peer `4 / 4`, active coordinator `1`을 확인하고
`[FIRECOOP_GAME_SMOKE_PASS]`로 통과했다. 동료 마네킹 이동은 온라인 character replication이
아니라 실제 local loopback 연결 수에 대응하는 시각 프록시다.

## Step 5 측정값

- latency matrix `36 / 36` 수렴: RTT `0/50/100/150 ms`, loss `0/2/5%`, jitter `0/20/50 ms`, duplicate `20 permille`, reorder `50 permille`
- matrix maximum convergence: `11 tick`; client candidate hint 대신 server physics query target 게시 확인. hose 수렴은 nested pressure byte 범위다.
- 30분 상당 production serializer/validator/simulator/state-machine soak: `108,000 tick`, 4 player·4 hose·30 prop·200 wet tile
- logical soak non-finite / authority violation / dangling ID / queue overflow / leak: 모두 `0`
- logical cleanup `238`, managed allocation `0 B`, per-player application bandwidth `12,746.33 B/s`
- actual PhysX soak: `Physics.Simulate` `108,000`회, finite checkpoint `180`, non-finite `0`
- actual PhysX fixed-step median / P95: `0.0733 / 0.1212 ms`; managed allocation / cleanup leak: `0 B / 0`
- simulated packet loss `100%`에서 reliable retry 후 late-join ragdoll/grip/hose/wet surface `200`개 full state 전달, pending `0`, disconnect client slot `0`
- non-authority gameplay/pressure mutation: `0 / 0`
- generated network profile/prefab reference, stable registration ID, recursive missing MonoScript: 통과

machine-readable 결과:

- `network-step5-metrics.json`: `actualPhysXSoak=false`인 logical 30-minute network hot-path 결과
- `network-step5-physx-metrics.json`: `actualPhysXSoak=true`인 별도 PhysX 결과

두 soak 모두 벽시계 30분이 아니라 30분 상당 108,000 tick의 압축 실행이다. logical 4 player는 실제 peer/avatar가 아닌 player별 array frame이고, impairment wire matrix는 host+client 1개다. 60 Hz tick ceiling으로 50/150 ms RTT label은 실효 약 66.7/166.7 ms, 20 ms jitter는 약 33.3 ms다.

actual PhysX fixture의 player 4개는 gravity가 꺼진 `Rigidbody + CapsuleCollider` proxy이며 Active Ragdoll/avatar, grip/network, recoil/impulse/wobble 통합체가 아니다. late join의 100% loss는 reliable packet을 retry delay로 모델링한 simulator 조건으로 실제 회선 단절 복구가 아니다. full ragdoll wire decode와 grip/hose/surface 적용을 확인하고 `NetworkRagdollProxy` 적용은 별도 synthetic 2-bone PlayMode 테스트가 담당한다. CPU 수치는 이 Mac의 headless Editor 하네스 측정값이며 target minimum-spec 인증이나 Unity Profiler/native allocation 결과가 아니다. bandwidth는 application payload 합계로 실제 Steam wire overhead를 포함하지 않는다.

설치 package는 `com.unity.multiplayer.center 1.0.1`, `com.unity.test-framework 1.6.0`이다. NGO/Unity Transport/Steam SDK가 없어 새 package를 설치하지 않았고 loopback transport와 null session 경계만 구현했다. prefab은 authority scaffold이며 runtime snapshot/surface cadence와 publisher/consumer는 외부에서 조립해야 한다. 따라서 실제 Steam lobby/relay, concrete framework adapter, host migration, rollback/full client prediction은 포함되지 않는다.

## Step 4 측정값

- free nozzle `4`개 × wettable surface `200`개 × 실제 `Physics.Simulate` `36,000` tick, 600 tick 간격 finite checkpoint 60회: 통과
- surface coordinator/scheduler steady `RunSingleTick` 2,000회 managed allocation: `0 B`
- surface 생성 전/후와 soak 중 `PhysicsMaterial` instance ID set 증가: `0`
- surface/nozzle non-finite state: `0`
- 30 paired slide dry/damp/wet mean: `0.2084 / 0.5861 / 2.6511 m`
- damp-dry / wet-damp paired 95% lower bound: `0.3641 / 1.9908 m`, 모두 `> 0`
- generated profile/material set/prefab reference, recursive missing MonoScript, registration ID uniqueness: 통과

포함된 Step 4 시나리오:

- threshold/hysteresis/finite profile validation, absorption/evaporation과 작은 dose 누적
- stable-ID ordered scheduling, duplicate/reconfigure-during-tick fail-closed
- shared material asset 불변, collider별 discrete material 전환, runtime material instance 증가 차단
- replicated state의 stable ID/tick/order/state 일관성과 material preflight 후 atomic 적용
- tile collider setting 복사, renderer 비중복, `FluidReceiverBinding` 자동 연결, persistent asset 검증
- 30회 paired dry/damp/wet relative slide와 4-hose/200-tile actual PhysX soak

누적 PlayMode에서 Step 3의 36,000-tick hose soak 다음 양손 recoil fixture를 실행할 때, 정규화 벡터의 부동소수점 오차가 force cap을 수 µN 초과해 정상 force가 거절되는 순서 의존 결함을 재현했다. `PhysicsForceQueue`가 상대 `1e-6` 이내 오차만 허용하고 cap으로 clamp하도록 수정했다. soak→grip 최소 재현 조합 2 / 2와 마지막 전체 재실행 44 / 44가 통과했으며 Step 4 테스트 실패는 없었다.

아직 자동화하지 않은 Step 4 항목은 5/10/15/25° 전체 경사, 실제 Active Ragdoll 발/몸통 collider, scene reload/additive scene 전역 stable-ID, 정지 시간·최대/평균 속도·회전량, Unity Profiler/native allocation이다. 자동 slide는 flat proxy collider 기반 상대 회귀이고 prefab의 10° lane은 수동 관찰용이다. contact modification은 worker-thread-safe immutable grid가 준비될 때까지 기본 비활성이다.

## Step 3 측정값

- free nozzle `4`개 × 실제 `Physics.Simulate` `36,000` tick, 600 tick 간격 finite checkpoint 60회: 통과
- authoritative hose steady `RunSingleTick` 2,000회 managed allocation: `0 B`
- duplicate recoil source / checkpoint non-finite state: `0 / 0`
- kinematic fixture one-hand / two-hand angular displacement P95: `168.2927° / 1.4836°`
- 양손 release 후 30 tick recoil 이탈 거리: `9.7275 m`
- pressure 0 recoil/dose, recoil 방향 dot `<= -0.999`: 통과
- non-authority pressure mutation / recoil / gameplay cast dispatch / 실제 PhysX pose mutation: `0 / 0 / 0 / 0`
- nozzle/chain authority loss kinematic, pending force cleanup, authority 복귀 dynamic: 통과
- generated profile/prefab reference, recursive missing MonoScript, registration ID uniqueness: 통과

포함된 Step 3 시나리오:

- pressure rise/fall/partial/timeout/disconnect/non-finite/event throttle
- recoil curve/direction/cap/application point/offset torque, cross-body source 중복 및 stale/future tick 방지
- deterministic wobble repeatability/seed/continuity/global Random 불변
- receiver compound callback 1회, distance/stable-ID order/limit, disable/destroy와 dispatch 중 component-disable 복귀, cast overflow fail-closed
- optional dynamic receiver impulse의 force queue 적용
- VFX 추가·제거 dose 불변, pressure 0 line 종료, headless batch 실행
- kinematic fixture one-hand/two-hand 상대 angular displacement, 동일 recoil magnitude, release 이탈
- pending force/pressure/nozzle/chain authority cleanup, 실제 non-authority PhysX 차단과 물리 대상 교체 reconfigure 거절
- profile clamp, 4/6/8 chain validation, joint-loss fail-closed, non-authority disable/reenable, snapshot/spline 분리, default-disabled 6-segment prefab
- 4-nozzle actual PhysX soak와 managed allocation 측정

아직 자동화하지 않은 Step 3 항목은 enabled chain의 문턱·모서리·계단 주행 및 anchor-error P95 gate, Active Ragdoll 팔·stamina·absolute jitter 통합, 복수 질량/receiver impulse tuning, 장시간 receiver spawn/despawn·pressure/grip 혼합 반복, `HoseSafetyMonitor` diagnostic/rate-limit 전용 검사, Unity Profiler/native allocation과 fixed-step CPU baseline이다.

## Step 2 측정값

- `20 kg` 양손 외력 부하 grip anchor error P95: `0.000938 m`
- constraint group별 hard Primary 최대 수: `1`
- 정상 외력 부하 severe error 연속 tick 최대: `0`
- Primary release 다음 fixed tick의 Secondary 승격: 통과
- release 후 `1 fixed tick` 이내 Free/disconnected: 통과
- target disable 후 dangling connected body: `0`
- 100회 grab/release 후 collision-ignore leak: `0`
- held steady fixed tick 2,000회 managed allocation: `0 B`
- 실제 `Physics.Simulate`를 포함한 36,000 fixed tick(가상 10분) soak 후 registry/ignore leak: `0`
- non-authority joint mutation: `0`
- 36,000 tick 전체의 force/torque/anchor-error finite flag 및 hard Primary 최대 추적: 통과

포함된 Step 2 시나리오:

- 왼손 단독 latch/release와 오른손 isolation·authority 복귀 latch, stale/duplicate sequence, held 중 재탐색 방지
- 같은 `5/20/50 kg` 동적 target의 Primary/Secondary 역할
- 서로 다른 static target도 공용 world constraint group으로 제한
- 서로 다른 독립 target은 각각 Primary 허용
- 물리 joint로 연결된 두 target의 closed-loop risk 감지
- 직접 연결 target의 공용 group 및 Primary release 후 승격
- target/collider disable, direct authority handoff, character root/lease teardown
- authority-loss listener 전용 cleanup 중 idle hand quiesce·무관 tickable 미실행, 개별 hand 즉시 destroy teardown
- non-latched 잔여 owned constraint의 disable recovery
- latch 중 joint authoring 표식 제거 후 캡처한 소유 joint release
- registry 교체 재바인딩, scan overflow fail-closed, 별도 LOS obstacle mask
- grip event 예외 격리, 전용 joint ownership, dual 등록 fail-closed
- cooldown/hysteresis와 same-tick constraint mutation 차단
- collision-ignore reference count와 100회 반복 cleanup
- profile/prefab 연결 및 inactive authoring collider 등록

`0 B`는 Unity Profiler 캡처가 아니라 현재 thread의 managed allocation counter로 `RunSingleTick` 2,000회 steady-state 구간을 측정한 값이다. 오른손 단독 release, maximum-distance 전용 거절, 실제 humanoid 연결, severe 충돌, 벽 끼임, overlap release pop, 통합 stamina/overload, target destroy, `Physics.Simulate` 포함 Profiler allocation/material 검사는 후속 물리 stress·수동 gate로 남아 있다.

Active latch 중 coordinator 또는 constraint adapter 자체를 hand보다 먼저 개별 파괴하는 비정상 dependency-loss는 별도 cleanup owner가 없어 hard-failure 잔여 위험이다. 정상 prefab에서는 해당 구성요소를 hand lifecycle과 함께 유지한다.

## 재실행 명령

```text
/Applications/Unity/Hub/Editor/6000.3.20f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults TestResults/editmode-step2.xml -logFile TestResults/editmode-step2.log
/Applications/Unity/Hub/Editor/6000.3.20f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . -runTests -testPlatform PlayMode -testResults TestResults/playmode-step2.xml -logFile TestResults/playmode-step2.log
/Applications/Unity/Hub/Editor/6000.3.20f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults TestResults/editmode-step3.xml -logFile TestResults/editmode-step3.log
/Applications/Unity/Hub/Editor/6000.3.20f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . -runTests -testPlatform PlayMode -testResults TestResults/playmode-step3.xml -logFile TestResults/playmode-step3.log
/Applications/Unity/Hub/Editor/6000.3.20f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults TestResults/editmode-step4.xml -logFile TestResults/editmode-step4.log
/Applications/Unity/Hub/Editor/6000.3.20f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . -runTests -testPlatform PlayMode -testResults TestResults/playmode-step4.xml -logFile TestResults/playmode-step4.log
/Applications/Unity/Hub/Editor/6000.3.20f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults TestResults/editmode-step5.xml -logFile TestResults/editmode-step5.log
/Applications/Unity/Hub/Editor/6000.3.20f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . -runTests -testPlatform PlayMode -testResults TestResults/playmode-step5.xml -logFile TestResults/playmode-step5.log
/Applications/Unity/Hub/Editor/6000.3.20f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults TestResults/editmode-full.xml -logFile TestResults/editmode-full.log
/Applications/Unity/Hub/Editor/6000.3.20f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . -runTests -testPlatform PlayMode -testResults TestResults/playmode-full.xml -logFile TestResults/playmode-full.log
/Applications/Unity/Hub/Editor/6000.3.20f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . -executeMethod FireCoop.Editor.FireCoopPlayableBootstrap.BuildMacOSPlayer -logFile TestResults/player-build.log -quit
Builds/FireCoopHarness.app/Contents/MacOS/FireCoop\ Physics\ Harness -batchmode -nographics -fireCoopSmoke -logFile TestResults/player-smoke.log
/Applications/Unity/Hub/Editor/6000.3.20f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . -executeMethod FireCoop.Editor.FireCoopTrainingGameBootstrap.BuildMacOSPlayer -logFile TestResults/game-build.log -quit
Builds/FireCoopTrainingGame.app/Contents/MacOS/FireCoop\ Training\ Yard -batchmode -nographics -fireCoopGameSmoke -logFile TestResults/game-player-smoke.log
```

머신별 경로와 라이선스 진단이 들어가는 `.log` 파일은 Git에서 제외하고 NUnit XML만 결과물로 보관한다.
