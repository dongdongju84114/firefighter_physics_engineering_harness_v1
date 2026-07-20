# 05. 하네스 실행 결과

## 실행 요약

- 실행 일시: 2026-07-20 (Asia/Seoul)
- 프로젝트: 독립 Unity 프로젝트 `/Users/og/Documents/firefighter_physics_engineering_harness_v1`
- Unity: `6000.3.20f1` Apple Silicon
- Test Framework: `1.6.0`
- 실행 순서: Step 1 Active Ragdoll → Step 2 Dual-Hand Grip
- 최종 상태: **Step 1 및 구현된 Step 2 자동 검증 통과**
- Step 1 SourceTree commit: `d684c5a` (`[Add] Step 1 Active Ragdoll 물리 기반 구현`)
- SourceTree 처리: Step 2 산출물은 이 문서를 포함한 별도 커밋으로 기록
- 다음 상태: Step 3 Hose 승격

이 저장소는 `/Users/og/opengallery`와 무관한 독립 Git/Unity 프로젝트다.

## 순차 승격 결과

| 절차 | Step 1 | Step 2 | 근거 |
|---|---|---|---|
| Compile | PASS | PASS | Unity batch import/compile 종료 코드 0, C# error/warning 0 |
| EditMode | 24 / 24 | 35 / 35 누적 | Step 2 신규 11개와 Step 1 회귀 24개 |
| PlayMode | 7 / 7 | 25 / 25 누적 | Step 2 신규 18개와 Step 1 회귀 7개 |
| Managed GC counter | PASS | PASS | held steady `RunSingleTick` 2,000회 managed allocation 0 B |
| 구현된 자동 safety 검사 | PASS | PASS | 매 tick finite telemetry, hard Primary 초과 0, dangling joint 0 |
| profile/prefab | PASS | PASS | Step 2 profile 1개와 self-contained harness prefab 1개 생성 |
| SourceTree commit | `d684c5a` | 이 커밋 | Step 2 결과물을 별도 SourceTree commit으로 기록 |

## Step 2 구현 범위

`03_codex_micro_prompts.md`의 Step 2 범위만 추가했다.

- `FireCoop.Core.Interaction`: intent/state/release/query/candidate/policy/event/telemetry와 공개 grip 계약
- `GripTargetRegistry`: stable target ID, collider runtime ID, invalidation, exclusive lease
- `GrippableBody`: dynamic/kinematic/static target과 authored grip point/policy
- `GripTargetScanner`: `OverlapSphereNonAlloc`, 재사용 buffer, 결정론적 정렬과 duplicate target 축약
- `GripAuthorityValidator`: authority, stable ID/collider 재해석, 거리/LOS/layer/self/mass/policy 검증
- `GripConstraintAdapter`: 미리 부착한 전용 `ConfigurableJoint`의 Primary/Secondary/release transaction
- `GripJointAuthoring`: 골격 joint와 구분되는 전용 grip joint 표식과 ownership 검증
- `HandGripController`: 손별 fixed-tick 상태기계, sequence dedup, stamina/overload/cooldown, 안전 release
- `DualGripCoordinator`: constraint group별 Primary 1개, static world 공용 group, 다음 tick 승격
- `GripStrengthModel`: force/torque/anchor error low-pass, stamina, overload와 severe-error hysteresis
- `CollisionIgnoreRegistry`: canonical collider pair reference count와 teardown 복구

Step 2 금지 범위인 hose pressure, fluid surface, Steam/network package, Input System 직접 참조는 추가하지 않았다.

## GripProfile 기본값

| 항목 | 값 | 선택 이유 |
|---|---:|---|
| Scan radius / max distance | `0.20 / 0.45 m` | 손 주변의 제한된 authoritative query |
| Scan buffer | `32` | 반복 할당 없이 overflow 진단 가능 |
| LOS mask | `Everything` | target 검색 mask와 분리해 환경 장애물을 독립 검증 |
| Primary force / torque | `1200 N / 120 Nm` | 20 kg 시작 하중을 유지하되 finite fallback 사용 |
| Secondary limit | `0.05 m` | 두 번째 hard linear lock 방지 |
| Secondary spring / damper / force | `3500 / 180 / 600 N` | 순응형 보조 제약의 시작값 |
| Safe / hard load | `0.65 / 0.95` | stamina drain과 연속 overload 분리 |
| Overload | `4 fixed ticks` | 1-tick spike로 즉시 해제되지 않음 |
| Stamina / drain / recovery | `100 / 25 s⁻¹ / 20 s⁻¹` | 부하 상태와 회복 상태를 명시적으로 분리 |
| Cooldown | `0.25 s` | release/relatch chatter 방지 |
| Allowed / severe anchor error | `0.05 / 0.15 m` | 시작 gate와 hard safety threshold |
| Severe duration | `3 fixed ticks` | 지속 오류를 즉시 안전 release |

## 생성한 Step 2 profile과 prefab

- `Assets/FireCoop/Settings/DefaultGripProfile.asset`
- `Assets/FireCoop/Prefabs/DualHandGripHarness.prefab`

`DualHandGripHarness.prefab`에는 다음이 미리 연결돼 있다.

- world: `PhysicsTickCoordinator`, diagnostics, target registry, collision-ignore registry, dual coordinator
- hands: left/right Rigidbody·Collider, `GripJointAuthoring`으로 표식한 전용 ConfigurableJoint, GripAnchor, scanner, validator, adapter, controller
- target: `20 kg` dynamic box, collider, `GrippableBody`, non-zero stable/constraint-group ID

### 실제 hand prefab 연결 절차

1. world root에 coordinator, diagnostics, target registry, collision-ignore registry를 한 번만 둔다.
2. character root에 `DualGripCoordinator`를 두고 world coordinator에 등록한다.
3. 각 dynamic hand Rigidbody에 골격 joint와 구분되는 **전용 grip ConfigurableJoint**를 미리 추가하고 `GripJointAuthoring`에 연결한다.
4. hand collider와 `GripAnchor`, adapter, scanner, validator, controller를 명시적으로 연결한다.
5. left/right controller registration ID는 같은 world에서 서로 다른 non-zero 값으로 지정한다.
6. target에는 non-zero stable ID, collider/subtarget ID, body와 constraint group을 지정한다.
7. Input adapter는 `SetIntent`만 호출하고 grip assembly에서 Input System을 직접 읽지 않는다.
8. authority handoff는 `PhysicsTickCoordinator.SetSimulationAuthority(false)`로 요청한다. coordinator가 필요한 grip cleanup을 마지막 authoritative tick에서 실행하고, 정리가 끝나지 않으면 authority 전환을 거부한다.

## Step 2 테스트 결과

NUnit XML:

- `TestResults/editmode-step2.xml`: 35 / 35 PASS
- `TestResults/playmode-step2.xml`: 25 / 25 PASS

Step 2 측정값:

| 지표 | 결과 | gate |
|---|---:|---:|
| 20 kg 양손 외력 부하 anchor error P95 | `0.000938 m` | `< 0.05 m` |
| constraint group별 hard Primary 최대 | `1` | `<= 1` |
| 정상 외력 부하 severe error 연속 tick 최대 | `0` | 관측값; severe 충돌 stress는 미실행 |
| release 후 Free/disconnected | `1 fixed tick 이내` | `1 fixed tick 이내` |
| Primary release 후 Secondary 승격 | `다음 fixed tick` | 다음 fixed tick |
| target disable 후 dangling connected body | `0` | `0` |
| 100회 grab/release 후 ignore leak | `0` | `0` |
| held steady fixed tick allocation | `0 B` | `0 B` |
| authority false joint mutation | `0` | `0` |
| 36,000 tick 가상 10분 soak 종료 후 registry/ignore leak | `0` | `0` |

검증한 시나리오:

- 왼손 단독 latch/release와 오른손 isolation·authority 복귀 latch, stale/duplicate sequence, held 중 scan 재실행 방지
- 같은 `5/20/50 kg` box 양손 grip
- 서로 다른 static target을 잡아도 world closed loop를 Primary 1개로 제한
- 서로 다른 독립 dynamic target은 각 손 Primary 허용
- joint로 직접 연결된 두 target은 두 번째 손을 Secondary로 강등
- 직접 연결된 두 target도 공용 effective group을 사용해 Primary release 다음 tick에 승격
- target/collider disable, 직접 authority flip, character root disable, exclusive lease teardown
- authority handoff의 listener 전용 cleanup tick에서 idle 손 신규 latch 및 무관한 physics tickable 실행 차단, authority 복귀 후 재개
- 개별 hand 즉시 destroy 시 exclusive lease/collision-ignore 동기 정리
- logical latch가 없는 잔여 owned constraint도 disable 시 동기 정리
- latch 도중 전용 joint 표식 제거 후에도 캡처한 소유 joint 물리 해제
- registry 교체 재바인딩, scan overflow fail-closed, 검색 mask 밖 장애물 LOS 차단
- grip event subscriber 예외 격리, dual coordinator 등록 실패 fail-closed
- dual coordinator disable cleanup과 재활성화 후 controller 재사용
- cooldown/hysteresis와 같은 tick constraint 중복 mutation 차단
- inactive prefab authoring collider 등록 회귀
- 100회 grab/release와 실제 `Physics.Simulate`를 포함한 36,000 fixed tick soak

## Step 1 기준선 보존

Step 2 누적 회귀에서 Step 1의 24개 EditMode와 7개 PlayMode 테스트도 모두 다시 통과했다.

- standing anchor error P95: `0.000019 m`
- 180회 반복 낙하 max observed anchor error: `0.013184 m`
- Active Ragdoll steady fixed tick allocation: `0 B`
- PhysicsSafetyMonitor hard failure: `0`

## 생성·수정 파일

- `Assets/FireCoop/Core/Runtime/GripContracts.cs`
- `Assets/FireCoop/Core/Runtime/PhysicsContracts.cs`
- `Assets/FireCoop/Interaction/Runtime/*`
- `Assets/FireCoop/Physics/Runtime/PhysicsTickCoordinator.cs`
- `Assets/FireCoop/Editor/FireCoopProjectBootstrap.cs`
- `Assets/FireCoop/Editor/FireCoop.Editor.asmdef`
- `Assets/FireCoop/Settings/DefaultGripProfile.asset`
- `Assets/FireCoop/Prefabs/DualHandGripHarness.prefab`
- `Assets/FireCoop/Tests/EditMode/GripEditModeTests.cs`
- `Assets/FireCoop/Tests/PlayMode/GripPlayModeTests.cs`
- `Assets/FireCoop/Tests/*/FireCoop.Tests.*.asmdef`
- `TestResults/README.md`
- `TestResults/editmode-step2.xml`, `TestResults/playmode-step2.xml`
- `05_harness_execution_results.md`

## Assumptions와 남은 위험

- 생성 prefab은 자동 acceptance용 독립 hand/target reference rig다. 실제 소방관 humanoid의 양팔·몸통 closed loop, Animator clip, 문틀/벽 끼임은 실제 character asset 연결 후 `PHYS_02_GripLab`에서 눈검사와 profiler 측정이 필요하다.
- 아직 별도 자동화하지 않은 원본 Step 2 절차는 오른손 단독 release, 실제 target destroy/despawn, collider overlap release pop 계측, 벽 끼임 100회, controller 통합 stamina 0/overload, maximum-distance 전용 거절, severe 충돌 지속, `Physics.Simulate` 포함 구간의 Profiler allocation/material count다. 따라서 이번 결과는 **구현된 자동 gate 통과**이며 이 물리 stress·통합·수동 gate 전체 통과를 의미하지 않는다.
- `0 B`는 Unity Profiler 캡처가 아니라 현재 thread의 managed allocation counter로 `RunSingleTick` steady-state 구간을 감싼 결과다.
- collider ID는 현재 process의 registry lookup에만 사용한다. Step 5 네트워크에서는 `StableTargetId`와 authored `SubtargetId`를 전송해야 한다.
- `GripProfile.LineOfSightLayerMask`는 검색용 `ScanLayerMask`와 별도다. 운영 레이어 구성에서 벽·문·환경 collider가 LOS mask에 포함되는지 확인해야 한다.
- 직접 joint로 연결된 target은 자동 감지하며, 더 복잡한 multi-hop joint graph는 동일 authored `ConstraintGroupId`로 묶어야 한다.
- authority 전환 API는 latched state를 자동 정리하고 cleanup 실패 시 전환 자체를 거부한다. 네트워크 adapter는 반환값을 확인하고 실패를 hard fault로 처리해야 한다.
- 정상 character/root·hand disable/destroy는 동기 정리하지만, active latch 중 coordinator 또는 constraint adapter 자체를 먼저 개별 파괴하는 비정상 dependency-loss는 물리 constraint의 안전한 소유자를 잃을 수 있어 hard-failure 잔여 위험이다. 운영 prefab에서는 이 구성요소들을 hand lifecycle과 함께 유지해야 한다.
- Steam/network/input concrete dependency는 의도적으로 아직 없다.
