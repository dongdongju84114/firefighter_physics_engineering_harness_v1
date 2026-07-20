# 05. 하네스 실행 결과

## 실행 요약

- 실행 일시: 2026-07-20 (Asia/Seoul)
- 프로젝트: 독립 Unity 프로젝트 `/Users/og/Documents/firefighter_physics_engineering_harness_v1`
- Unity: `6000.3.20f1` Apple Silicon
- Test Framework: `1.6.0`
- 실행 대상: `03_codex_micro_prompts.md` Step 1
- 최종 상태: **Step 1 자동 acceptance gate 통과**
- 다음 상태: Step 1 산출물 커밋 준비 완료, 커밋 후 Step 2 승격

이 저장소는 `/Users/og/opengallery`와 무관한 독립 Git/Unity 프로젝트다.

## 승격 절차 결과

| 절차 | 결과 | 근거 |
|---|---|---|
| Compile | PASS | Unity batch import/compile 종료 코드 0, C# error/warning 0 |
| EditMode | PASS | 24 / 24 |
| PlayMode deterministic scenario | PASS | 7 / 7 |
| Profiler/GC gate | PASS | steady fixed tick 2,000회 managed allocation 0 B |
| PhysicsSafetyMonitor | PASS | hard failure 0, NaN/Infinity 0 |
| profile/prefab | PASS | default asset 3개와 prefab 2개 생성·validator 통과 |
| commit | READY | 이 문서와 결과물을 SourceTree Step 1 커밋으로 고정할 준비 완료 |

## 구현 범위

Step 1에서만 요구한 다음 기반을 구현했다.

- `FireCoop.Core`: physics/ragdoll 계약과 immutable tick/force/telemetry 모델
- `FireCoop.Physics`: 중앙 fixed tick coordinator, bounded/deduplicated force queue, diagnostics, safety monitor
- `FireCoop.Ragdoll`: rig authoring/runtime, pose double buffer, joint-space 변환, active pose drive, balance, locomotion, teleport, ground contact, self-collision lifecycle
- `FireCoop.Editor`: rig validator와 Step 1 profile/prefab bootstrap
- `FireCoop.Tests.EditMode`: quaternion, drive, mode, force queue, validator, generated asset 연결 검증
- `FireCoop.Tests.PlayMode`: standing/yaw/drop/impact/pinch/pose/authority/soak 검증

Step 1 금지 범위인 grip, hose, wet surface, network, Steam 코드는 추가하지 않았다.

## Physics Project Settings

현재 프로젝트에 저장된 baseline:

| 항목 | 값 |
|---|---:|
| Fixed Timestep | `1 / 60 s` |
| Maximum Allowed Timestep | `0.06666667 s` |
| Simulation Mode | Fixed Update |
| Gravity | `(0, -9.81, 0)` |
| Solver Type | TGS |
| Friction Type | Patch |
| Global solver iterations | `8 / 2` |
| Default Contact Offset | `0.01 m` |
| Auto Sync Transforms | Off |
| Reuse Collision Callbacks | On |

per-body profile은 `16 / 8`, max angular velocity `25 rad/s`, max depenetration velocity `4 m/s`로 시작한다. solver iteration을 실패 은폐용으로 사후 인상하지 않았으며, anchor/axis/scale/mass/overlap validator를 먼저 적용했다.

## 생성한 profile과 prefab

Profiles:

- `Assets/FireCoop/Settings/DefaultRagdollTuning.asset` (`step1-v1`)
- `Assets/FireCoop/Settings/DefaultCoreDrive.asset` (`5.5 Hz`, damping `1.0`, max torque `1500`)
- `Assets/FireCoop/Settings/DefaultLimbDrive.asset` (`4.25 Hz`, damping `1.0`, max torque `900`)

Prefabs:

- `Assets/FireCoop/Prefabs/FireCoopPhysicsWorld.prefab`
- `Assets/FireCoop/Prefabs/FirefighterActiveRagdoll.prefab`

### 연결 절차

1. scene에 `FireCoopPhysicsWorld.prefab`을 한 개만 배치한다.
2. `FirefighterActiveRagdoll.prefab`을 배치한다.
3. 실제 캐릭터를 적용할 때 `TargetRig`에는 Animator가 구동하는 render/target bone만 두고 collider/joint를 넣지 않는다.
4. `PhysicsRig`에는 scale `(1,1,1)`인 dynamic Rigidbody/Collider/ConfigurableJoint를 두고 `RagdollRigAuthoring.Bones`를 parent 순서로 연결한다.
5. core bone에는 `DefaultCoreDrive`, limb에는 `DefaultLimbDrive`를 연결한다.
6. 여러 캐릭터를 동시에 사용할 때 `ActiveRagdollPoseDriver.stableRootBodyId`를 인스턴스별 non-zero 고유값으로 지정한다.
7. Inspector의 `Validate Ragdoll Rig`를 실행하고 Error 0을 확인한다.

## 테스트 결과

NUnit XML:

- `TestResults/editmode.xml`: 24 / 24 PASS
- `TestResults/playmode.xml`: 7 / 7 PASS

측정값:

| 지표 | 결과 | gate |
|---|---:|---:|
| standing anchor error P95 | `0.000019 m` | `< 0.03 m` |
| standing anchor error max | `0.000019 m` | `< 0.08 m` |
| standing pose angular error P95 | `0.0000°` | `< 15°` |
| 180회 반복 낙하 max observed anchor error | `0.013184 m` | persistent `>0.15 m` 금지 |
| steady fixed tick managed allocation | `0 B` | `0 B` |
| NaN/Infinity | `0` | `0` |
| non-authority Rigidbody/Joint mutation | `0` | `0` |
| PhysicsSafetyMonitor hard failure | `0` | `0` |
| 5분 soak joint/material 증가 | `0` | `0` |

PlayMode에 포함한 시나리오:

- yaw `0/90/180/270°`
- 높이 `0.5/1.5/3.0 m` × upright/side/upside-down × 20회(총 180회)
- 제한 impulse와 벽 사이 일시적 끼임
- `5/20/50 kg` 동적 물체 충돌
- target pose `0.5×/1×/1.5×`
- authority false tick 불변성
- 18,000 fixed tick(가상 5분) soak

## 생성·수정 파일

- `.gitignore`
- `Packages/manifest.json`, `Packages/packages-lock.json`
- `ProjectSettings/*`
- `Assets/FireCoop/Core/Runtime/*`
- `Assets/FireCoop/Physics/Runtime/*`
- `Assets/FireCoop/Ragdoll/Runtime/*`
- `Assets/FireCoop/Editor/*`
- `Assets/FireCoop/Settings/*`
- `Assets/FireCoop/Prefabs/*`
- `Assets/FireCoop/Tests/EditMode/*`
- `Assets/FireCoop/Tests/PlayMode/*`
- `TestResults/README.md`, `TestResults/editmode.xml`, `TestResults/playmode.xml`
- `05_harness_execution_results.md`

## Assumptions와 남은 위험

- 생성 prefab은 파이프라인 검증용 2-body pelvis/chest reference rig다. 실제 소방관 humanoid의 손·발·머리·피부 variant를 연결한 뒤 bone mapping과 visual motion을 다시 검증해야 한다.
- headless deterministic test는 통과했지만 실제 Animator clip, 0.2/0.4/0.8 m 계단, moving/rotating platform, 5~35° 경사, 문틀·U자 벽의 눈검사는 실제 character asset이 들어온 뒤 수행한다.
- 두 prefab은 world service와 character service 연결 예시다. multi-character stable body ID 할당 정책은 Step 5 network identity와 함께 확정한다.
- Steam/network/input system concrete dependency는 의도적으로 아직 없다.
