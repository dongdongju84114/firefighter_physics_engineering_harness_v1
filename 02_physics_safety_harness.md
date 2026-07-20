# 02. Unity 물리 엔진 안정화 하네스

## 0. 적용 원칙

이 문서의 설정값은 Unity/PhysX의 보편적 “정답”이 아니다. 다음 조건을 위한 **보수적인 시작 프로필**이다.

- 1.7~1.9 m humanoid
- 총 질량 약 70~90 kg
- primitive collider 기반 active ragdoll
- 60 Hz physics
- 2~4인 host-authoritative co-op
- 손으로 소품과 호스를 잡는 폐쇄 제약 가능성
- 과장된 물리 반응은 허용하되 NaN, joint explosion, 터널링, 영구 관통은 불허

튜닝 순서:

1. 리그 scale, collider 겹침, anchor, 질량비를 고친다.
2. fixed timestep과 collision detection을 확인한다.
3. joint limit와 drive를 낮은 값에서 올린다.
4. 개별 body solver iteration을 올린다.
5. projection은 최후 안전망으로 사용한다.
6. 전역 solver 값을 무작정 올리지 않는다.

---

## 1. Project Settings 시작 프로필

### Physics

| 항목 | 시작값 | 목적/주의 |
|---|---:|---|
| Simulation Mode | `Fixed Update` | 모든 gameplay force를 정규 fixed tick에 적용 |
| Solver Type | `Temporal Gauss Seidel (TGS)` | 높은 질량비, 관통, joint stretch에 더 강한 시작점 |
| Friction Type | `Patch Friction` | 적은 iteration에서도 접촉 마찰을 안정적으로 유지 |
| Default Solver Iterations | `8` | 일반 props와 world 접촉용 |
| Default Solver Velocity Iterations | `2` | 기본 반발/출구 속도 안정화 |
| Default Contact Offset | `0.01 m` | 너무 작게 내려 jitter를 만들지 않음 |
| Auto Sync Transforms | `Off` | hidden sync 비용과 잘못된 Transform mutation을 숨기지 않음 |
| Reuse Collision Callbacks | `On` | 콜백 객체 할당 감소 |
| Enhanced Determinism | 개발/QA 빌드 `On` 검토 | 같은 삽입 순서에서 재현성 향상; 성능 측정 필수 |
| Adaptive Force | 초기 `Off` | 쌓임 안정화보다 ragdoll 일관성을 먼저 검증 |
| Gravity | `(0, -9.81, 0)` | 튜닝 기준을 실제 단위에 고정 |
| Bounce Threshold | 프로젝트 기본에서 시작 | 캐릭터/표면 bounciness를 0으로 두는 것이 우선 |

### Time

| 항목 | 시작값 | 목적/주의 |
|---|---:|---|
| Fixed Timestep | `0.0166667 s` | 60 Hz |
| Maximum Allowed Timestep | `0.0667 s` | 한 렌더 프레임에서 최대 약 4회 catch-up |
| Target frame rate | 제품 목표와 별도 | 물리 tick과 렌더 FPS를 혼동하지 않음 |

`Maximum Allowed Timestep`을 지나치게 크게 두면 프레임 지연 직후 여러 physics step이 몰려 호스와 ragdoll이 불안정해질 수 있다. 지나치게 작게 두면 느린 기기에서 게임 시간이 누락되는 체감이 생길 수 있으므로 타깃 하드웨어에서 프로파일링한다.

---

## 2. Rigidbody별 안전 프로필

전역 iteration보다 문제가 있는 body에만 override를 적용한다.

| Body 종류 | solverIterations | solverVelocityIterations | Collision Detection | Interpolation |
|---|---:|---:|---|---|
| 일반 world prop | 8 | 2 | Discrete | 필요 시 Interpolate |
| torso/upper leg | 12 | 6 | Discrete 또는 Speculative | authoritative local view만 Interpolate |
| pelvis/head | 16 | 8 | Continuous Speculative | authoritative local view만 Interpolate |
| hands/feet | 16 | 8 | Continuous Speculative | authoritative local view만 Interpolate |
| nozzle/hose endpoint | 16 | 8 | Continuous Speculative | 필요 시 Interpolate |
| 문제 재현용 상한 프로필 | 20 | 12 | 상황별 | 상황별 |

20/12에서도 폭발한다면 iteration을 더 올리기 전에 다음을 고친다.

- collider 초기 겹침
- 잘못된 anchor/axis
- 10배 이상 질량 차
- tiny angular limit
- 두 개 이상의 hard closed loop
- 과도한 spring 또는 무한 drive force
- 매 tick Transform teleport
- 너무 얇은 world collider

### 공통 Rigidbody 권장

- `mass`: 실제 비율을 반영하되 인접 bone 간 급격한 차이를 피한다.
- `linearDamping`: 0.05~0.5 범위에서 시작한다.
- `angularDamping`: 0.5~3 범위에서 시작한다.
- `maxAngularVelocity`: 20~30 rad/s, 시작값 25.
- `maxDepenetrationVelocity`: ragdoll body는 3~5 m/s에서 시작.
- `useGravity`: physical rig body는 true.
- `isKinematic`: authority의 active body는 false; remote proxy는 true.
- `detectCollisions`: spawn/teleport 단계 외에는 true.
- `centerOfMass`: 임의 수정하지 말고 collider 분포를 먼저 고친다.
- `inertiaTensor`: 임의 고정하지 않는다. 특수한 긴 nozzle 등에서만 검증 후 설정한다.

`maxDepenetrationVelocity`를 제한하면 spawn overlap 또는 벽 끼임에서 한 프레임에 폭발적으로 튀는 것을 줄일 수 있지만, 영구 관통을 해결하는 수단은 아니다.

### Collision Detection 선택

- `Discrete`: 크고 느린 torso/prop 기본값.
- `Continuous Speculative`: 회전이 빠른 손, 발, 머리, nozzle, 호스 끝점의 우선 선택.
- `Continuous Dynamic`: 매우 빠르고 작은 특정 dynamic body에서만 측정 후 사용.
- CCD는 보조 안전망이며 완전한 관통 방지 보증이 아니다.
- 얇은 벽, 너무 큰 fixed timestep, 한 틱의 과도한 impulse는 별도로 고친다.

### Interpolation 선택

- 로컬 authoritative physical rig를 렌더할 때 `Interpolate`를 사용할 수 있다.
- remote network proxy는 자체 snapshot interpolation을 사용하므로 Rigidbody interpolation을 다시 켜지 않는다.
- 같은 Transform에 두 가지 interpolation을 중첩하지 않는다.
- interpolation은 표현 지연을 한 physics step 정도 추가할 수 있으므로 camera follow와 조준 UI는 별도 smoothing을 사용한다.

---

## 3. Ragdoll 리그 치수와 질량

### 단위와 Transform

- 1 unit = 1 meter.
- Rigidbody와 Joint가 있는 모든 Transform의 local scale은 `(1,1,1)`.
- 비균일 scale이 필요한 mesh는 render hierarchy에만 둔다.
- 런타임에 collider의 Transform scale을 애니메이션하지 않는다.
- physics bone의 parent도 scale 1을 유지한다.

### 예시 질량 분포: 총 약 83 kg

| 부위 | 질량(kg) |
|---|---:|
| pelvis | 12 |
| abdomen | 8 |
| chest | 14 |
| head | 5 |
| upper leg ×2 | 7 each |
| lower leg ×2 | 5 each |
| foot ×2 | 2.5 each |
| upper arm ×2 | 3.5 each |
| forearm ×2 | 2.5 each |
| hand ×2 | 1.5 each |

Validator 기준:

- 인접 joint body 질량비 `> 4:1`: warning
- `> 8:1`: hard error 또는 명시적 override 필요
- 잡는 prop과 손 질량 차가 크더라도 drive/joint가 무한 force로 보상하지 않게 한다.
- 매우 무거운 물체는 grip stamina와 break 정책으로 처리한다.

### Collider

권장 우선순위:

1. Capsule
2. Box
3. Sphere
4. 꼭 필요한 경우만 Convex Mesh

규칙:

- dynamic ragdoll에 concave MeshCollider 금지.
- 인접 collider가 bind pose에서 겹치지 않게 한다.
- collider가 bone보다 지나치게 작아 얇은 접촉을 만들지 않게 한다.
- 손과 발은 시각 mesh보다 단순하고 약간 두꺼운 collider가 안정적이다.
- 월드의 gameplay-critical 얇은 벽은 충분한 물리 두께를 둔다.
- compound collider의 자식 Transform도 scale 1을 유지한다.

---

## 4. ConfigurableJoint 골격 프로필

### 기본 구성

- `connectedBody`: 물리 리그의 부모 Rigidbody.
- `autoConfigureConnectedAnchor`: authoring 완료 후 false.
- `anchor`, `connectedAnchor`: bind pose에서 같은 world point.
- `configuredInWorldSpace`: false.
- `swapBodies`: false로 시작.
- `xMotion/yMotion/zMotion`: Locked.
- `angularXMotion/Y/Z`: 해부학적 범위에 따라 Limited 또는 Lock.
- `rotationDriveMode`: Slerp.
- `slerpDrive.useAcceleration`: true.
- `slerpDrive.maximumForce`: 유한값.
- `enableCollision`: false.
- `breakForce/breakTorque`: skeleton은 의도적으로 부서지지 않는다면 Infinity 허용.
- `projectionMode`: PositionAndRotation을 안전망으로 선택 가능.
- `projectionDistance`: 0.03~0.08 m, 시작 0.05 m.
- `projectionAngle`: 5~15°, 시작 10°.
- `massScale/connectedMassScale`: 1에서 시작, 필요 시 0.5~2 범위.
- limit spring: 처음에는 0.
- limit bounciness: 0.

### Anchor와 axis 검증

`RagdollRigValidator`가 자동 확인해야 한다.

- anchor와 connectedAnchor의 world-space 차이
- `axis` 길이와 `secondaryAxis` 길이
- 두 축의 내적이 0에 가까운지
- 축으로 만든 basis determinant가 유효한지
- parent/child 연결 방향이 뒤집히지 않았는지
- bind pose에서 joint limit 안에 있는지
- duplicated Rigidbody/Joint reference가 없는지

기준:

- bind pose anchor 오차 `≤ 0.005 m` 권장
- axis/secondaryAxis 내적 절댓값 `< 0.01`
- zero vector, NaN quaternion은 즉시 실패

### Tiny limit 금지

물리 엔진은 1~4°처럼 매우 작은 angular limit에서 불안정해질 수 있다.

- 실제로 움직이면 안 되는 축: `Locked`
- 움직여야 하는 축: 최소 5~15° 이상의 의미 있는 범위
- limit을 drive의 “강성” 대용으로 쓰지 않는다.
- drive는 목표 추종, limit은 해부학적 최종 경계다.

### Projection 사용법

Projection은 비물리적 보정이며 충돌 기하와 운동량을 완전히 보존하지 않는다.

- 정상 상태에서 projection이 자주 작동하지 않도록 anchor error를 먼저 줄인다.
- 큰 충돌이나 네트워크 spawn 순간의 최후 안전망으로만 둔다.
- projection distance를 매우 작게 만들어 매 틱 강제 스냅시키지 않는다.
- `PhysicsSafetyMonitor`가 anchor error와 순간 위치 보정을 추적한다.

### Preprocessing

`enablePreprocessing`은 profile 옵션으로 둔다.

- 단순 사슬: 기본 true에서 검증.
- 벽 끼임, 양손 grip, hose chain처럼 불가능한 제약이 자주 생기는 구조: false를 A/B 테스트.
- false로 바꾸는 것이 잘못된 anchor나 hard closed loop를 고치는 대체재가 아니다.

---

## 5. Active Ragdoll drive 튜닝

### spring/damper 산정

`JointDrive.useAcceleration = true`일 때 질량에 덜 민감한 시작값을 위해 2차 시스템 근사를 사용한다.

```text
ω = 2πf
spring = ω²
damper = 2ζω
```

- `f`: natural frequency(Hz)
- `ζ`: damping ratio
- 시작 damping ratio: 0.9~1.1

| 성격 | f | spring | damper(ζ 0.9~1.1) |
|---|---:|---:|---:|
| 매우 느슨한 limb | 3.0 Hz | 355 | 34~41 |
| 일반 limb | 4.5 Hz | 799 | 51~62 |
| core/pelvis | 6.0 Hz | 1421 | 68~83 |
| 높은 강성 상한 테스트 | 7.0 Hz | 1934 | 79~97 |

권장 범위:

- arms/legs: 3.5~5.0 Hz
- hands/feet: 4.0~5.5 Hz
- spine/chest/pelvis: 5.0~6.5 Hz
- limp mode: frequency 또는 muscle multiplier를 0~20%로 감소
- recovering mode: 0.3~1.0 s 동안 점진적으로 증가

### finite maximum force/torque

`JointDrive.maximumForce`는 Infinity가 아니라 bone별 상한을 둔다.

70~90 kg 캐릭터의 시작 밴드:

| 부위 | max drive torque 시작 밴드 |
|---|---:|
| pelvis/chest/spine | 1500~4000 N·m |
| upper/lower leg | 600~1800 N·m |
| upper/forearm | 300~1200 N·m |
| head | 300~800 N·m |
| hand/foot | 150~600 N·m |

튜닝 원칙:

- 포즈 오차가 크다고 즉시 spring과 max torque를 동시에 올리지 않는다.
- 먼저 anchor, mass, target rotation 변환을 확인한다.
- spring을 올리면 damper도 공식에 맞춰 조정한다.
- “병맛”을 만들기 위해 damping을 무작정 낮추지 말고 bone별 muscle weight와 max torque를 낮춘다.
- 충돌 중에는 muscle weight를 일시적으로 낮추는 fatigue/impact response를 사용할 수 있다.

### Target rotation 규칙

- local target rotation을 joint-space quaternion으로 변환한다.
- bind local rotation과 joint basis를 initialization에서 캐시한다.
- parent가 회전한 경우도 처리한다.
- Euler angle을 사용하지 않는다.
- 매 틱 `Quaternion.Normalize` 또는 유효성 검사를 수행한다.
- non-finite target이면 이전 정상 target을 유지하고 오류를 기록한다.
- `targetAngularVelocity`는 초기 구현에서 0으로 두고, 필요할 때만 pose derivative를 저역통과 후 사용한다.

---

## 6. Force/Impulse 적용 규칙

### ForceMode

| 용도 | ForceMode | deltaTime 곱셈 |
|---|---|---|
| 호스 연속 반동 | `Force` | 직접 곱하지 않음 |
| 균형/이동 연속력 | `Force` 또는 의도적 `Acceleration` | 직접 곱하지 않음 |
| 한 번의 폭발/충돌 | `Impulse` | 곱하지 않음 |
| 제한적 상태 리셋 | `VelocityChange` | 매우 제한적으로 사용 |

공통 규칙:

- `AddForce`/`AddTorque`는 authority의 fixed tick에서만 호출.
- application point가 있는 반동은 `AddForceAtPosition`.
- 모든 force/impulse/torque 요청에 magnitude cap.
- NaN/Infinity 입력은 적용하지 않고 source ID와 tick을 로그.
- 동일 source가 한 틱에 중복 enqueue하지 못하도록 optional dedup key 사용.
- 연속 force에 `fixedDeltaTime`을 미리 곱하지 않는다.
- `Impulse`를 여러 fixed tick에 반복하지 않는다.
- `VelocityChange`로 무거운 물체를 억지로 맞추지 않는다.

---

## 7. Layer Collision Matrix

권장 layer:

```text
WorldStatic
WorldDynamic
PlayerBody
HoseBody
Nozzle
Hazard
GameplayTrigger
GripQuery
AnimationTarget
WaterVFX
```

### 물리 충돌 권장

| Layer | 충돌 대상 |
|---|---|
| `WorldStatic` | WorldDynamic, PlayerBody, HoseBody, Nozzle |
| `WorldDynamic` | WorldStatic, WorldDynamic, PlayerBody, HoseBody, Nozzle |
| `PlayerBody` | WorldStatic, WorldDynamic, 다른 PlayerBody, HoseBody, Nozzle, Hazard |
| `HoseBody` | WorldStatic, WorldDynamic, PlayerBody, Nozzle |
| `Nozzle` | WorldStatic, WorldDynamic, PlayerBody, HoseBody |
| `Hazard` | PlayerBody, WorldDynamic |
| `GameplayTrigger` | 물리 충돌 없음; trigger query만 |
| `GripQuery` | 물리 충돌 없음; query mask용 |
| `AnimationTarget` | 모두 Off |
| `WaterVFX` | 모두 Off |

### Self-collision 단계

MVP:

- 동일 캐릭터의 모든 ragdoll collider pair를 `Physics.IgnoreCollision`로 무시.
- 다른 플레이어와는 정상 충돌.

안정화 후:

- parent-child와 인접 2-hop bone은 계속 무시.
- 손-몸통, 발-다리 등 bind pose에서 겹칠 수 있는 pair는 무시.
- 서로 멀리 떨어진 비인접 limb만 선택적으로 self-collision 허용.

같은 `PlayerBody` layer 전체 충돌을 끄면 플레이어끼리 상호작용할 수 없으므로 pairwise ignore registry를 사용한다.

---

## 8. 양손 Grip 안전 규약

### 후보 탐색

- `Physics.OverlapSphereNonAlloc`, `SphereCastNonAlloc` 또는 캐시된 collider buffer 사용.
- 명시적 layer mask와 `QueryTriggerInteraction.Ignore`.
- 후보 정렬 키:
  1. gameplay priority
  2. anchor distance
  3. aim alignment
  4. stable target ID
- 쿼리 결과 순서를 그대로 신뢰하지 않는다.
- 손 anchor에서 최대 허용 거리와 line of sight를 서버가 다시 검증한다.

### Joint 생성/활성화

권장 방식:

- hand body에 미리 `ConfigurableJoint`를 두고 idle 시 모든 motion Free, drive 0, connectedBody null.
- latch/release는 fixed tick 경계에서만 설정.
- release 시 먼저 drive와 constraint를 해제한 뒤 connectedBody/anchor를 정리.
- 매 프레임 AddComponent/Destroy를 반복하지 않는다.
- static world grip은 `connectedBody = null`과 world-space connected anchor를 사용.

### Primary grip

- linear X/Y/Z: Locked
- angular X/Y/Z: Free 또는 도구별 Limited
- finite break policy
- projection은 0.03~0.08 m/5~15° 범위의 안전망
- 손과 target의 collider 충돌은 필요할 때 reference-count ignore

### Secondary grip

같은 target 또는 static world에 이미 primary가 있으면:

- linear X/Y/Z: Limited
- linear limit: 0.03~0.08 m
- x/y/z drive: finite spring/damper
- angular X/Y/Z: Free
- primary보다 최대 force를 낮춤
- hand-to-target positional error를 저역통과해 힘을 제한
- primary가 풀리면 한 틱 뒤 secondary를 primary로 승격

두 손이 서로 다른 독립 object를 잡는 경우 각각 primary가 될 수 있다. 두 object가 다른 joint로 연결되어 폐쇄 루프가 생길 수 있다면 한쪽을 secondary policy로 강등한다.

### Load와 stamina

권장 load 계산:

```text
forceLoad  = |filteredCurrentForce| / allowedForce
torqueLoad = |filteredCurrentTorque| / allowedTorque
errorLoad  = anchorError / allowedAnchorError
load01     = clamp01(max(forceLoad, torqueLoad, errorLoad))
```

- low-pass filter를 사용해 한 틱 spike로 즉시 풀리지 않게 한다.
- `load01 > safeLoad`에서 stamina drain.
- `load01 > hardOverload`가 3~5 consecutive tick이면 강제 release.
- release threshold와 re-latch threshold에 hysteresis.
- `Joint.breakForce/BreakTorque`는 custom release 상한의 약 1.5배인 최후 안전망.
- stamina는 서버 권위.
- target despawn, authority loss, non-finite load, anchor error 초과, joint 누락 시 즉시 안전 release.

### Collision ignore 복구

`CollisionIgnoreRegistry`는 collider pair key와 reference count를 가진다.

- 첫 grip: count 0→1일 때 ignore true.
- 추가 grip: count 증가.
- 한 손 release: count 감소.
- count 0일 때 ignore false.
- target despawn과 character disable에서도 정리.
- scene unload 시 registry leak 검사.

---

## 9. Hose와 recoil 안전 규약

### Pressure 모델

```text
targetPressure = clamp01(input)
rate = targetPressure > currentPressure ? riseRate : fallRate
currentPressure = MoveTowards(currentPressure, targetPressure, rate * fixedDeltaTime)
flow = maxFlow * currentPressure
recoil = maxRecoil * recoilCurve(currentPressure)
```

- pressure와 curve 결과가 finite인지 확인.
- server tick에서만 상태 갱신.
- input packet이 끊기면 timeout 후 target pressure를 0으로 감쇠.
- 연결되지 않은 supply에서는 pressure가 증가하지 않음.

### Recoil

```text
jetDirection = normalized outlet.forward
recoilForce = -jetDirection * recoil
nozzleBody.AddForceAtPosition(recoilForce, outlet.position, ForceMode.Force)
```

- force에 `fixedDeltaTime`을 추가로 곱하지 않는다.
- nozzle body가 dynamic일 때 character pelvis에 같은 force를 추가하지 않는다.
- nozzle이 grip되지 않았으면 recoil로 날아갈 수 있어야 한다.
- 한 손보다 두 손에서 더 안정적인 이유는 grip constraint가 힘을 전달하기 때문이어야 한다.
- muzzle/outlet이 center of mass와 떨어져 있어 자연스러운 torque가 생기도록 한다.
- max recoil force를 profile로 제한.
- deterministic wobble은 `(serverTick, nozzleStableId, seed)` 기반 hash/noise를 사용하고 `UnityEngine.Random` 전역 상태를 사용하지 않는다.

### Gameplay fluid cast

- VFX particle과 분리.
- fixed tick에 ray/sphere/capsule cast.
- 긴 jet은 1~3개의 sub-cast 또는 구간화로 터널링을 줄임.
- NonAlloc query buffer.
- stable ID 기준으로 한 tick 내 동일 receiver dose를 합산.
- `IFluidReceiver.ReceiveFluid`는 불변 `FluidContact`를 받음.
- 서버만 소화, 젖음, 물리 impulse를 결정.
- client는 replicated hit result로 VFX만 보정.

### 선택적 hose chain

시작값:

- 4~8 dynamic segment
- 인접 segment collision off
- 가까운 2-hop segment도 필요 시 off
- segment 질량을 비슷하게 유지
- angular limit과 finite drive
- TGS 및 per-body iteration 12/6 이상
- visual hose는 physics segment 사이를 spline으로 표시
- 20개 이상의 작은 segment를 바로 도입하지 않음
- client는 full dynamic chain을 재시뮬레이션하지 않고 서버 snapshot 또는 단순 spline proxy 사용

---

## 10. 동적 마찰 안전 규약

### MVP: pre-authored material state

프로젝트에 다음 PhysicsMaterial을 미리 만든다.

| 상태 | Static Friction 시작 범위 | Dynamic Friction 시작 범위 | Bounciness |
|---|---:|---:|---:|
| Dry | 0.5~0.8 | 0.4~0.7 | 0 |
| Damp | 0.15~0.35 | 0.10~0.25 | 0 |
| Wet | 0.03~0.08 | 0.02~0.05 | 0 |
| Foam/Agent | 0.05~0.15 | 0.03~0.10 | 0 |

위 값은 게임 감각용 시작 범위다. 실제 slide test로 조정한다.

규칙:

- initialization에서 원래 `Collider.sharedMaterial`을 캐시.
- 상태 변경 시 미리 만든 material asset을 `sharedMaterial`에 할당.
- `Collider.material`을 주기적으로 읽거나 쓰지 않는다. 인스턴스 material을 생성할 수 있다.
- shared material asset의 friction 값을 런타임에 직접 변경하지 않는다. 같은 자산을 쓰는 모든 collider가 바뀔 수 있다.
- `new PhysicsMaterial`을 runtime wet tick에서 만들지 않는다.
- 매 tick material을 재할당하지 않고 상태가 바뀔 때만 변경.

### Wetness와 hysteresis

예시:

```text
Dry → Damp: wetness >= 0.15
Damp → Wet: wetness >= 0.55
Wet → Saturated: wetness >= 0.90

Saturated → Wet: wetness < 0.82
Wet → Damp: wetness < 0.48
Damp → Dry: wetness < 0.10
```

- wetness는 0~1 clamp.
- dose 누적과 evaporation/drain은 fixed tick.
- 상태 전이에 hysteresis를 둬 material thrashing을 방지.
- surface update를 10~20 Hz로 낮추고 dose accumulator를 사용해도 됨.
- 네트워크는 임계값 이상 변화 또는 상태 전이만 전송.

### Friction combine

젖은 표면이 실제로 미끄러워지려면 상대 material의 combine 설정과 우선순위를 통제해야 한다.

프로젝트 규칙:

- gameplay surface와 character sole에서 `Maximum` combine 금지.
- Wet material은 `Multiply` 또는 통제된 환경의 `Minimum`.
- 캐릭터 발/몸 collider는 `Average` 또는 `Multiply`.
- validator가 Maximum material 접촉 가능성을 보고.
- wet slide test를 prop, foot, body collider 각각 수행.

### 공간적 젖음

MVP에서 collider 하나는 wetness 하나다.

- 넓은 바닥은 1~2 m tile collider로 분할.
- 렌더 mesh는 하나여도 collider만 타일화 가능.
- 한 방울로 대형 바닥 전체가 젖는 구조를 금지.
- tile 수가 많아질 경우 broadphase/네트워크 비용을 측정.

### v2: contact modification

필요 조건:

- collider에 modifiable contact 활성화
- per-contact callback에서 contact 위치로 wetness grid 조회
- static/dynamic friction을 contact pair에 설정
- 콜백이 임의 worker thread에서 실행될 수 있다고 가정
- callback에서 일반 Unity API, GameObject 탐색, managed allocation, lock-heavy 구조 금지
- thread-safe read-only snapshot 또는 NativeArray/grid 사용
- 서버에서만 authoritative friction 수정
- 이 경로는 feature flag와 별도 성능 테스트 뒤 활성화

---

## 11. Spawn, teleport, recovery

### Spawn

1. 모든 body를 kinematic 또는 collision-disabled 상태로 생성.
2. target pose와 physics body를 동일한 bind pose에 배치.
3. capsule/overlap query로 world 침투 확인.
4. 안전한 위치가 아니면 위/옆 후보 지점 탐색.
5. 모든 velocity/angularVelocity를 0.
6. joint target cache 초기화.
7. 1~2 physics tick 후 collision과 dynamic 상태를 활성화.
8. 첫 활성 틱에는 muscle weight를 0.2~0.4로 시작하고 0.2~0.5 s 동안 ramp.

### Teleport

- 개별 bone만 이동하지 않는다.
- root delta transform을 계산해 모든 body position/rotation에 동일하게 적용.
- `Rigidbody.position/rotation` 또는 kinematic 단계의 MovePosition/MoveRotation을 일관되게 사용.
- 모든 velocity/angularVelocity reset 또는 명시적 보존 정책.
- grip과 hose constraint는 먼저 release 또는 함께 원자 이동.
- target pose buffer와 joint-space cache를 재동기화.
- 도착 지점 overlap 검증.
- teleport 직후 한 틱 projection spike를 모니터링.

### Recovery

- 바닥/벽 관통이 감지되면 force를 더 세게 주지 않는다.
- 1차: muscle weight 감소, depenetration 제한.
- 2차: grip release와 pressure 0.
- 3차: 안전한 최근 root pose로 원자 teleport.
- 동일 캐릭터가 반복 recovery되면 profile/scene 버그로 hard diagnostic.

---

## 12. 네트워크 물리 규칙

- host/server만 dynamic body.
- 비권위 ragdoll body는 kinematic.
- remote proxy는 server snapshot을 보간.
- client collision callback으로 grip, wetness, damage, extinguish를 결정하지 않는다.
- client는 AddForce request를 직접 적용하지 않고 command를 보낸다.
- server는 command age, sequence, owner, distance, layer를 검증.
- snapshot correction은 render proxy에서 부드럽게, physics authority에서는 즉시 진실 유지.
- remote proxy와 world dynamic object의 충돌을 local gameplay로 사용하지 않는다.
- late join 시 full state: ragdoll pose, grips, hose pressure, relevant wet tiles를 전달.
- host disconnect 시 v1은 모든 grip/hose state를 정리하고 lobby로 복귀.

---

## 13. Runtime Safety Monitor

개발/QA 빌드에서 매 physics tick 또는 샘플링 주기로 기록한다.

### Body telemetry

- body stable ID
- linear speed
- angular speed
- position/rotation finite 여부
- sleeping/kinematic 상태
- solver iteration profile
- collision detection mode

### Joint telemetry

- anchor world error
- current force/torque
- target angular error
- projection threshold 초과 횟수
- connected body 유효성
- primary/secondary role

### System telemetry

- authority와 server tick
- grip state/stamina/load
- pressure/recoil magnitude
- wetness/material state
- snapshot age와 correction distance
- fixed step count와 physics time
- managed allocation

### 즉시 실패 조건

1. NaN 또는 Infinity position/rotation/velocity/force.
2. dynamic Rigidbody의 직접 Transform write 감지.
3. 비권위 인스턴스의 force, joint, material mutation.
4. joint anchor error `> 0.15 m`가 3 tick 초과 지속.
5. body speed `> 25 m/s` 또는 angular speed `> 30 rad/s`가 profile 예외 없이 지속.
6. runtime PhysicsMaterial instance 수가 시간에 따라 증가.
7. 동일 target에 hard primary joint가 두 개 이상.
8. nozzle recoil과 character direct recoil이 같은 source ID로 동시에 적용.
9. destroyed target을 참조하는 grip.
10. out-of-order snapshot이 현재 상태를 덮어씀.

---

## 14. 코딩 에이전트 금지 목록

다음 패턴을 코드 리뷰에서 자동 검색한다.

```text
dynamicBody.transform.position =
dynamicBody.transform.rotation =
transform.Translate / transform.Rotate on physics bones
Rigidbody.AddForce inside Update/LateUpdate
ForceMode.Force with manual * Time.fixedDeltaTime
Impulse repeated while button is held
joint drive maximumForce = Infinity
two fully Locked hand joints to same target
Collider.material inside per-tick code
new PhysicsMaterial inside runtime wetness
shared material asset friction mutation
ParticleCollision as authoritative water hit
UnityEngine.Random in server-authoritative recoil
Steamworks/NGO types inside Ragdoll, Grip, Hose, Surface assemblies
client collision callback changing gameplay state
AddComponent<Joint>/Destroy every held frame
unbounded Physics.OverlapSphere allocation
Euler-based ConfigurableJoint targetRotation
```

---

## 15. 튜닝 변경 절차

한 번에 한 축만 바꾼다.

1. 재현 scene과 seed를 고정.
2. baseline telemetry 저장.
3. 한 parameter group만 변경:
   - anchor/collider
   - mass
   - spring/damper
   - max force
   - solver iterations
   - CCD/timestep
4. 동일 자동 scenario를 최소 20회 실행.
5. pose error, anchor error, max speed, fixed step time 비교.
6. 평균뿐 아니라 P95/P99와 최악값 확인.
7. 좋아 보이지만 projection/force가 급증하면 채택하지 않는다.
8. profile asset 변경을 버전 관리하고 이유를 commit에 기록.
