# 05. 하네스 실행 결과

## 실행 요약

- 실행 일시: 2026-07-20 (Asia/Seoul)
- 프로젝트: 독립 Unity 프로젝트 `/Users/og/Documents/firefighter_physics_engineering_harness_v1`
- Unity: `6000.3.20f1` Apple Silicon
- Test Framework: `1.6.0`
- 실행 순서: Step 1 Active Ragdoll → Step 2 Dual-Hand Grip → Step 3 Hose/Pressure/Recoil → Step 4 Wet Surface/Friction
- 최종 상태: **Step 1~4 누적 자동 검증 통과**
- Step 1 SourceTree commit: `d684c5a` (`[Add] Step 1 Active Ragdoll 물리 기반 구현`)
- Step 2 SourceTree commit: `0a58152` (`[Add] Step 2 Dual-Hand Grip 상호작용 구현`)
- Step 3 SourceTree commit: `ccf105a` (`[Add] Step 3 Hose Pressure 및 Recoil 구현`)
- SourceTree 처리: Step 4 산출물은 이 문서를 포함한 별도 커밋으로 기록
- 다음 상태: Step 5 승격

이 저장소는 `/Users/og/opengallery`와 무관한 독립 Git/Unity 프로젝트다.

## 순차 승격 결과

| 절차 | Step 1 | Step 2 | Step 3 | Step 4 | 근거 |
|---|---|---|---|---|---|
| Compile | PASS | PASS | PASS | PASS | Unity batch import/compile 종료 코드 0, C# error 0 |
| EditMode | 24 / 24 | 35 / 35 누적 | 59 / 59 누적 | 82 / 82 누적 | Step 4 신규 23개와 Step 1~3 회귀 59개 |
| PlayMode | 7 / 7 | 25 / 25 누적 | 37 / 37 누적 | 44 / 44 누적 | Step 4 신규 7개와 Step 1~3 회귀 37개 |
| Managed GC counter | PASS | PASS | PASS | PASS | surface coordinator/scheduler steady `RunSingleTick` 2,000회 managed allocation 0 B |
| 구현된 직접 safety gate | PASS | PASS | PASS | PASS | finite checkpoint, material asset 불변, runtime material instance 증가 0 |
| profile/prefab | PASS | PASS | PASS | PASS | Step별 profile과 self-contained harness prefab 생성·직렬화 검증 |
| SourceTree commit | `d684c5a` | `0a58152` | `ccf105a` | 이 커밋 | 단계별 결과물을 별도 SourceTree commit으로 기록 |

## Step 4 구현 범위

`03_codex_micro_prompts.md`의 Step 4 범위만 추가했다.

- `FireCoop.Core.Surface`: 젖음 상태, 복제 스냅샷, 표면 receiver와 마찰 전략 계약
- `SurfaceWetnessModel`: 흡수·증발·상태 hysteresis와 유한값 방어
- `WettableSurface`: stable ID 기반 receiver, 권한 tick 갱신, 복제 상태 적용, material 전환 전 사전 검증
- `DiscreteMaterialFrictionStrategy`: 공유 `PhysicsMaterial` 4단계 전환, runtime material 생성과 asset mutation 금지
- `ContactModifyFrictionStrategy`: worker-thread-safe immutable grid가 준비되지 않은 현재 단계에서는 명시적으로 비활성화하고 discrete 전략으로 fail-closed
- `SurfaceUpdateScheduler`: registration ID 정렬, 권한 tick 업데이트, tick 도중 재구성 거절
- `SurfaceSafetyMonitor`: non-finite·material mutation·공유 material instance 증가 진단
- `WetSurfaceTileAuthoring`: 선택한 source collider를 1~2 m tile로 분할하고 receiver binding, stable ID, scheduler/registry 연결을 함께 생성
- `SurfaceFrictionValidator`: profile/material/prefab의 persistent asset과 loaded scene 구성 검증

Step 4 금지 범위인 새 networking package, Input System 직접 참조, 런타임 `new PhysicsMaterial`, worker-thread에서의 Unity object 접근은 추가하지 않았다.

## SurfaceProfile 기본값

| 항목 | 값 |
|---|---:|
| Dry → Damp / Wet / Saturated | `0.15 / 0.55 / 0.90` |
| Saturated → Wet / Damp / Dry | `0.82 / 0.48 / 0.10` |
| Dry static / dynamic friction | `0.65 / 0.50` |
| Damp static / dynamic friction | `0.25 / 0.18` |
| Wet static / dynamic friction | `0.06 / 0.04` |
| Saturated static / dynamic friction | `0.04 / 0.025` |
| Agent static / dynamic friction | `0.10 / 0.06` |
| Friction combine / bounce combine | `Multiply / Minimum` |
| Contact modification | 기본 `off` |

## 생성한 Step 4 profile과 prefab

- `Assets/FireCoop/Settings/DefaultSurfaceProfile.asset`
- `Assets/FireCoop/Settings/DefaultSurfaceMaterialSet.asset`
- `Assets/FireCoop/Surface/Materials/Surface*.physicMaterial`
- `Assets/FireCoop/Prefabs/WetSurfaceHarness.prefab`

`WetSurfaceHarness.prefab`에는 world singleton, hose nozzle/caster, 1 m wettable tile 8개와 receiver binding, safety monitor, dry/damp/wet 10° 수동 slide lane이 연결돼 있다. slide prop은 모두 같은 Agent contact material을 쓰는 dynamic Rigidbody이며 lane 차이는 표면 material에만 있다. 하네스 노즐의 pressure는 자동 입력 장치가 아니라 테스트 또는 실제 입력 adapter가 명령한다.

### 실제 wet surface tile 연결 절차

1. `FireCoop > Surface > Open Wet Surface Tile Authoring`을 연다.
2. source `BoxCollider`, profile, scheduler, diagnostics, 선택적 registry를 지정한다.
3. 기본 1~2 m tile 크기와 충돌하지 않는 stable ID 시작값을 지정한 뒤 생성한다.
4. 생성기는 원본 renderer를 복제하지 않고 source collider를 비활성화하며, 각 tile에 collider, `WettableSurface`, `FluidReceiverBinding`을 연결한다.
5. stable ID 중복 검사는 현재 로드된 scene/object 범위다. additive scene이나 unloaded prefab을 함께 운용할 때는 프로젝트 단위 ID manifest로 추가 검증한다.

## Step 4 테스트 결과

NUnit XML:

- `TestResults/editmode-step4.xml`: 82 / 82 PASS
- `TestResults/playmode-step4.xml`: 44 / 44 PASS

Step 4 신규 테스트는 EditMode 23개, PlayMode 7개다.

| 지표 | 결과 | gate |
|---|---:|---:|
| 4 hose × 200 tile actual PhysX soak | `36,000 tick`, finite checkpoint 60회 | 60 Hz 기준 10분 tick 수 |
| soak surface scheduler managed allocation | `0 B / 2,000 tick` | `0 B` |
| PhysicsMaterial instance ID set 증가 | `0` | `0` |
| non-finite surface/nozzle state | `0` | `0` |
| 30 paired slide dry mean | `0.2084 m` | 관측값 |
| 30 paired slide damp mean | `0.5861 m` | dry보다 증가 |
| 30 paired slide wet mean | `2.6511 m` | damp보다 증가 |
| damp-dry / wet-damp paired 95% lower bound | `0.3641 / 1.9908 m` | 모두 `> 0` |

slide seed는 `20260720`이고 생성된 기본 friction 수치를 그대로 사용했다. soak는 4개 caster가 각각 36,000회 dispatch하고 200개 surface를 실제 `Physics.Simulate`로 갱신했다. material ID set은 surface 생성 전, 생성 후, 매 600 tick, 종료 시점에 비교했다.

자동 검증한 Step 4 시나리오:

- profile threshold/hysteresis/finite validation, absorption과 evaporation, 작은 dose 누적
- stable-ID ordered scheduling, tick 도중 재구성 거절, duplicate registration fail-closed
- 공유 material asset 불변, material instance 증가 0, collider별 discrete state 전환
- 복제 snapshot의 ID/tick/order/state-wetness 일관성과 material preflight 후 atomic 적용
- scheduler 등록 실패 surface의 복제 적용 차단과 초기화 후 stable ID/collider identity 변경 거절
- source collider settings 복사, renderer 비중복, tile receiver binding 생성, persistent asset 검증
- dry/damp/wet 30회 paired slide 순서와 4-hose/200-tile 36,000 PhysX tick soak

누적 회귀에서는 Step 3의 36,000-tick hose soak 직후 grip/recoil 조합에서 정규화 벡터의 부동소수점 오차가 force cap을 수 µN 초과해 정상 recoil을 거절하는 순서 의존 결함도 재현했다. `PhysicsForceQueue`가 상대 `1e-6` 이내의 오차만 수용한 뒤 cap으로 다시 clamp하도록 보강했으며, 재현 최소 조합 2 / 2와 최종 전체 PlayMode 44 / 44가 통과했다.

수동 gate로 남긴 범위는 5/10/15/25° 전체 경사 suite, 실제 Active Ragdoll 발/몸통 collider, scene reload/additive scene stable-ID 전역 중복, 정지 시간·최대/평균 속도·회전량 계측, Unity Profiler/native allocation이다. 현재 자동 slide는 flat proxy collider의 상대 마찰 회귀이고 prefab의 10° lane은 눈검사용이다.

## Step 3 구현 범위

`03_codex_micro_prompts.md`의 Step 3 범위만 추가했다.

- `FireCoop.Core.Hose`: fluid contact/emitter/receiver, pressure/nozzle, connection/telemetry 계약
- `HosePressureController`: authority fixed-tick rise/fall, partial target, timeout, disconnect, non-finite 거절
- `HoseNozzle` / `HoseNozzleRecoil`: dynamic body와 outlet facade, authority-loss kinematic guard, 반대 방향 recoil, 현재 tick source 단위 중복 차단
- `DeterministicHoseWobble`: tick/stable ID/seed 기반 연속 위상, 전역 `UnityEngine.Random` 비사용
- `FluidReceiverRegistry` / `FluidReceiverBinding`: collider cache, stable receiver ID, lifecycle 재등록, 중복 fail-closed
- `FluidJetGameplayCaster`: fixed-tick `SphereCastNonAlloc`, receiver aggregation/정렬/상한, VFX 독립 event
- `FluidJetVfxPresenter`: gameplay 결과와 명시적인 분사 종료 sample을 소비하는 표시 전용 계층
- `HoseNozzleGrippableAdapter`: 기존 generic `GrippableBody` 연결 검증
- `HoseChainController`: 기본 비활성 4~8 segment 체인, 인접/2-hop collision ignore, attachment telemetry, snapshot-ready segment state, 실패/authority-loss kinematic 전환
- `HoseChainSplinePresenter`: physics segment state를 Catmull-Rom line으로만 표현하는 별도 visual 계층
- `HoseSafetyMonitor`: pressure/recoil/body/chain/double-source 진단
- `FluidReceiverProbe`: Step 3 하네스용 dummy receiver; wet material 상태는 저장하지 않음

Step 3 금지 범위인 wet surface material 전환, Steam/network package, Input System 직접 참조, particle collision gameplay truth는 추가하지 않았다.

## HoseProfile 기본값

| 항목 | 값 |
|---|---:|
| Pressure rise / fall | `1.5 / 2.5 s⁻¹` |
| Input timeout | `0.5 s` |
| Maximum flow / recoil | `1.0 / 220 N` |
| Recoil curve | `Linear(0,0 → 1,1)` |
| Cast range / radius / substeps | `12 m / 0.08 m / 3` |
| Cast buffer / max receivers | `64 / 16` |
| Dose / optional hit impulse | `0.5 s⁻¹ / 0` |
| Wobble amplitude / frequency / seed | `2° / 1.5 Hz / 13879` |
| Optional chain | 기본 `off`, `6` segments |
| Segment mass / angular limit | `1.5 kg / 30°` |
| Segment spring / damper / max force | `800 / 80 / 1500` |
| Segment solver iterations | `12 / 6` |
| 2-hop collision ignore | `on` |

## 생성한 Step 3 profile과 prefab

- `Assets/FireCoop/Settings/DefaultHoseProfile.asset`
- `Assets/FireCoop/Prefabs/HoseNozzleHarness.prefab`

`HoseNozzleHarness.prefab`에는 world singleton 한 세트, left/right generic grip hand, 2 kg dynamic nozzle, offset outlet, pressure/recoil/caster/safety, jet line presenter, dummy `IFluidReceiver`, 기본 비활성 6-segment chain과 별도 spline presenter가 연결돼 있다. 노즐과 receiver는 non-zero stable ID를 사용한다. 모든 자식의 missing script 합계 0, tick registration ID의 non-zero/unique 조건, 인스턴스 직렬화 참조를 EditMode에서 확인했다.

### 실제 nozzle 연결 절차

1. world에 `PhysicsTickCoordinator`, `PhysicsForceQueue`, diagnostics, grip/receiver registry를 각각 한 번만 둔다.
2. dynamic nozzle Rigidbody와 collider를 `GrippableBody`에 연결하고 world에서 고유한 stable/body/recoil source ID를 지정한다.
3. outlet Transform의 `forward`를 jet 방향으로 두고 COM에서 벗어난 위치를 사용하면 recoil torque가 자연스럽게 발생한다.
4. pressure, recoil, gameplay caster 순으로 같은 profile/coordinator/nozzle을 참조한다.
5. VFX는 `PresentationSampleProduced`만 구독하며 gameplay cast나 dose를 만들지 않는다.
6. 옵션 체인은 profile flag를 켜고 prefab을 재생성한다. segment count는 4~8이며 첫 segment attachment와 내부 joint가 모두 anchor telemetry 대상이다.
7. authority handoff는 coordinator API를 사용한다. pending force와 pressure를 정리하고 nozzle/chain Rigidbody를 kinematic으로 만든 뒤에만 authority를 내린다.

## Step 3 테스트 결과

NUnit XML:

- `TestResults/editmode-step3.xml`: 59 / 59 PASS
- `TestResults/playmode-step3.xml`: 37 / 37 PASS

Step 3 측정값:

| 지표 | 결과 | gate |
|---|---:|---:|
| 4 nozzle actual PhysX soak | `36,000 tick`, 600 tick 간격 finite checkpoint 60회 | 60 Hz 기준 10분 tick 수 |
| steady authoritative hose managed allocation | `0 B / 2,000 tick` | `0 B` |
| duplicate recoil source | `0` | `0` |
| checkpoint non-finite state | `0 / 60 checkpoint` | `0` |
| kinematic fixture one-hand angular displacement P95 | `168.2927°` | 상대 비교 관측값 |
| kinematic fixture two-hand angular displacement P95 | `1.4836°` | one-hand의 75% 미만 |
| two-hand release 후 recoil 이탈 | `9.7275 m / 30 tick` | jet 반대 방향 `> 0.05 m` |
| recoil direction | outlet forward와 dot `<= -0.999` | `<= -0.95` |
| non-authority pressure/recoil/cast dispatch 및 10회 PhysX pose mutation | `0` | `0` |
| nozzle/chain authority loss | kinematic, pending force 0, authority 복귀 시 dynamic | local physics mutation 차단 |

자동 검증한 Step 3 시나리오:

- pressure rise/fall, 25/50/75/100% 정착, timeout, disconnect, clamp, non-finite, event throttle
- recoil curve 0/0.5/1, pressure 0, 방향·상한·application point, offset outlet torque
- 같은 recoil source의 nozzle/character cross-body 중복과 stale/future recoil tick 거절
- wobble repeatability, seed 차이, 연속성, amplitude cap, 전역 Random 불변
- static/dynamic dummy receiver, compound callback 1회, distance/stable-ID 정렬, receiver 수 제한, disable/destroy 및 dispatch 중 component-disable 복귀
- optional dynamic receiver impulse의 force queue 적용
- cast buffer overflow fail-closed, VFX 추가/제거 dose 불변과 pressure 0 line 종료, headless batch gameplay
- kinematic fixture one-hand/two-hand 상대 angular displacement와 동일 recoil magnitude, 양손 release 후 자연 이탈
- authority loss pressure/pending force/nozzle/chain cleanup, recoil component 비활성 상태의 실제 non-authority PhysX 차단과 물리 대상 교체 reconfigure 거절
- chain joint 손실 fail-closed, 비권한 중 disable→권한 복귀→reenable, snapshot state와 별도 spline presenter
- profile clamp, 4/6/8 segment count, generated asset/reference/recursive missing-script/registration-ID 검증
- free nozzle 4개의 최대 pressure 36,000 actual `Physics.Simulate` tick 중 60개 checkpoint와 2,000 managed `RunSingleTick` allocation tick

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

## 이전 단계 기준선 보존

Step 3 누적 회귀에서 Step 1~2의 35개 EditMode와 25개 PlayMode 테스트도 모두 다시 통과했다.

- standing anchor error P95: `0.000019 m`
- 180회 반복 낙하 max observed anchor error: `0.013184 m`
- Active Ragdoll steady fixed tick allocation: `0 B`
- PhysicsSafetyMonitor hard failure: `0`

## 생성·수정 파일

- `Assets/FireCoop/Core/Runtime/GripContracts.cs`
- `Assets/FireCoop/Core/Runtime/FluidContracts.cs`
- `Assets/FireCoop/Core/Runtime/SurfaceContracts.cs`
- `Assets/FireCoop/Core/Runtime/PhysicsContracts.cs`
- `Assets/FireCoop/Interaction/Runtime/*`
- `Assets/FireCoop/Hose/Runtime/*`
- `Assets/FireCoop/Surface/Runtime/*`
- `Assets/FireCoop/Physics/Runtime/PhysicsTickCoordinator.cs`
- `Assets/FireCoop/Physics/Runtime/PhysicsForceQueue.cs`
- `Assets/FireCoop/Editor/FireCoopProjectBootstrap.cs`
- `Assets/FireCoop/Editor/SurfaceFrictionValidator.cs`
- `Assets/FireCoop/Editor/WetSurfaceTileAuthoring.cs`
- `Assets/FireCoop/Editor/FireCoop.Editor.asmdef`
- `Assets/FireCoop/Settings/DefaultGripProfile.asset`
- `Assets/FireCoop/Settings/DefaultHoseProfile.asset`
- `Assets/FireCoop/Settings/DefaultSurfaceProfile.asset`
- `Assets/FireCoop/Settings/DefaultSurfaceMaterialSet.asset`
- `Assets/FireCoop/Surface/Materials/Surface*.physicMaterial`
- `Assets/FireCoop/Prefabs/DualHandGripHarness.prefab`
- `Assets/FireCoop/Prefabs/HoseNozzleHarness.prefab`
- `Assets/FireCoop/Prefabs/WetSurfaceHarness.prefab`
- `Assets/FireCoop/Tests/EditMode/GripEditModeTests.cs`
- `Assets/FireCoop/Tests/EditMode/HoseEditModeTests.cs`
- `Assets/FireCoop/Tests/EditMode/SurfaceEditModeTests.cs`
- `Assets/FireCoop/Tests/PlayMode/GripPlayModeTests.cs`
- `Assets/FireCoop/Tests/PlayMode/HosePlayModeTests.cs`
- `Assets/FireCoop/Tests/PlayMode/SurfacePlayModeTests.cs`
- `Assets/FireCoop/Tests/*/FireCoop.Tests.*.asmdef`
- `TestResults/README.md`
- `TestResults/editmode-step4.xml`, `TestResults/playmode-step4.xml`
- `05_harness_execution_results.md`

## Assumptions와 남은 위험

- Step 4 contact modification 경로는 구현 계약만 두고 기본 비활성화했다. Unity physics worker thread에서 읽을 수 있는 unmanaged/immutable grid와 명확한 publish barrier가 마련되기 전까지 discrete material 전략이 production 경로다.
- Step 4 stable ID uniqueness 검증은 현재 로드된 object 범위다. unloaded scene/prefab까지 포함한 전역 manifest 검증은 Step 5 이후 통합 authoring 단계에 남아 있다.
- `SurfaceSafetyMonitor`의 material instance trend는 Editor/Development build에서 600 tick 간격으로 검사한다. Release Player의 native PhysX material allocation은 Unity Profiler로 별도 확인해야 한다.
- 생성 prefab은 자동 acceptance용 독립 hand/target reference rig다. 실제 소방관 humanoid의 양팔·몸통 closed loop, Animator clip, 문틀/벽 끼임은 실제 character asset 연결 후 `PHYS_02_GripLab`에서 눈검사와 profiler 측정이 필요하다.
- Step 3의 generic grip 통합은 kinematic hand anchor fixture다. 실제 Active Ragdoll 팔·몸통·stamina와 노즐을 함께 연결한 장시간 closed-loop 검증은 남아 있다.
- 옵션 체인은 기본 profile에서 꺼져 있다. 4/6/8 구성 유효성, nozzle attachment 직렬화·anchor 정렬, snapshot/spline 분리와 authority kinematic 전환은 자동화했지만 enabled attachment telemetry 계측, 문턱·모서리·계단 주행과 anchor-error P95 `< 0.05 m`, severe `< 0.15 m / 3 tick` 실측은 아직 하지 않았다.
- optional physical hit impulse의 force queue 경로와 jet 방향 양의 속도는 자동 계측했다. 복수 receiver·다양한 질량에서의 impulse tuning은 남아 있다.
- receiver disable/destroy, dispatch 중 component disable/복귀와 cache 정리는 검증했지만 장시간 spawn/despawn 반복 및 pressure on/off+grip/release 혼합 soak는 별도 stress 항목으로 남아 있다.
- fixed-step CPU baseline, native PhysX allocation, Unity Profiler GC 캡처는 측정하지 않았다. Step 3의 `0 B`는 현재 thread managed allocation counter로 2,000회 authoritative `RunSingleTick`만 감싼 값이다.
- `HoseSafetyMonitor` 컴포넌트 자체의 diagnostic code/rate-limit 전용 테스트는 아직 없다. 이번 safety PASS는 pressure/recoil/queue/body/chain 상태를 직접 assertion한 항목에 한정한다.
- 아직 별도 자동화하지 않은 원본 Step 2 절차는 오른손 단독 release, 실제 target destroy/despawn, collider overlap release pop 계측, 벽 끼임 100회, controller 통합 stamina 0/overload, maximum-distance 전용 거절, severe 충돌 지속, `Physics.Simulate` 포함 구간의 Profiler allocation/material count다. 따라서 이번 결과는 **구현된 자동 gate 통과**이며 이 물리 stress·통합·수동 gate 전체 통과를 의미하지 않는다.
- collider ID는 현재 process의 registry lookup에만 사용한다. Step 5 네트워크에서는 `StableTargetId`와 authored `SubtargetId`를 전송해야 한다.
- `GripProfile.LineOfSightLayerMask`는 검색용 `ScanLayerMask`와 별도다. 운영 레이어 구성에서 벽·문·환경 collider가 LOS mask에 포함되는지 확인해야 한다.
- 직접 joint로 연결된 target은 자동 감지하며, 더 복잡한 multi-hop joint graph는 동일 authored `ConstraintGroupId`로 묶어야 한다.
- authority 전환 API는 latched state를 자동 정리하고 cleanup 실패 시 전환 자체를 거부한다. 네트워크 adapter는 반환값을 확인하고 실패를 hard fault로 처리해야 한다.
- 정상 character/root·hand disable/destroy는 동기 정리하지만, active latch 중 coordinator 또는 constraint adapter 자체를 먼저 개별 파괴하는 비정상 dependency-loss는 물리 constraint의 안전한 소유자를 잃을 수 있어 hard-failure 잔여 위험이다. 운영 prefab에서는 이 구성요소들을 hand lifecycle과 함께 유지해야 한다.
- Steam/network/input concrete dependency는 의도적으로 아직 없다.
