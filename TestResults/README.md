# Unity 하네스 테스트 결과

- 실행 일시: 2026-07-20 (Asia/Seoul)
- Unity: `6000.3.20f1` Apple Silicon
- Test Framework: `1.6.0`
- 현재 구현·실행 범위: Step 1 Active Ragdoll → Step 2 Dual-Hand Grip
- 고정 seed: `20260720`

## 순차 실행 결과

| 단계 | EditMode | PlayMode | 결과 파일 |
|---|---:|---:|---|
| Step 1 | 24 / 24 | 7 / 7 | `editmode.xml`, `playmode.xml` |
| Step 2 누적 회귀 | 35 / 35 | 25 / 25 | `editmode-step2.xml`, `playmode-step2.xml` |

Step 2 누적 회귀에는 Step 1 테스트가 모두 포함된다. Step 2에서 추가된 테스트는 EditMode 11개, PlayMode 18개다.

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
```

머신별 경로와 라이선스 진단이 들어가는 `.log` 파일은 Git에서 제외하고 NUnit XML만 결과물로 보관한다.
