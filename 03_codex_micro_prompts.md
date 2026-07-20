# 03. 코딩 에이전트 전달용 단계별 마이크로 프롬프트

## 사용 방법

- 아래 프롬프트를 **Step 1부터 한 번에 하나씩** 코딩 에이전트에 전달한다.
- 각 Step이 컴파일, EditMode 테스트, PlayMode 테스트를 통과하기 전에는 다음 Step으로 넘어가지 않는다.
- 에이전트가 이미 존재하는 프로젝트 구조를 먼저 조사하게 한다.
- 에이전트가 새 네트워크/Steam 패키지를 임의 설치하거나 SDK API를 추측하게 하지 않는다.
- 각 Step의 마지막에 에이전트가 남긴 “변경 파일, 설정 방법, 테스트 결과, 알려진 제한”을 저장한다.
- 아래 프롬프트는 서로 독립적으로 읽어도 핵심 안전 규칙을 알 수 있게 작성되어 있다.

---

# Step 1 — Physics Foundation + Core Active Ragdoll

```text
[ROLE]
당신은 Unity 6.x GameObject/PhysX 프로젝트를 수정하는 시니어 Unity 물리 엔지니어다.
목표는 full-body Active Ragdoll의 안전한 기초를 구현하는 것이다.
이번 Step에서는 grip, hose, wet surface, Steam/network 구현을 절대 추가하지 마라.

[BASELINE]
- 1 Unity unit = 1 meter.
- 60 Hz fixed physics를 전제로 한다.
- hidden TargetRig는 Animator가 만든 포즈를 제공하는 읽기 전용 rig다.
- PhysicsRig는 Dynamic Rigidbody + primitive Collider + ConfigurableJoint로 구성한다.
- TargetRig와 PhysicsRig를 물리 joint로 직접 연결하지 않는다.
- 물리 joint는 PhysicsRig 부모/자식 dynamic body 사이에만 존재한다.
- 모든 authoritative physics mutation은 FixedUpdate의 중앙 coordinator를 통해 실행한다.
- dynamic Rigidbody를 Transform으로 이동하지 않는다.
- 정상 FixedUpdate에서 managed allocation 0 B를 목표로 한다.

[REPOSITORY INSPECTION]
코드를 작성하기 전에 다음을 조사하고 요약하라.
1. Unity 버전, C# language level, Input System 사용 여부.
2. 기존 asmdef와 namespace 규칙.
3. 기존 character prefab, Animator rig, ragdoll/joint 코드.
4. 기존 physics settings와 fixed timestep.
5. 기존 test assembly.
기존 타입이 있으면 중복 생성하지 말고 최소 변경으로 통합하라.
불명확한 점은 안전한 기본값을 선택하고 최종 assumptions에 기록하되 질문으로 작업을 중단하지 마라.
새 Unity package는 설치하지 마라.

[CREATE OR UPDATE ASSEMBLIES]
- FireCoop.Core
- FireCoop.Physics
- FireCoop.Ragdoll
- FireCoop.Editor
- FireCoop.Tests.EditMode
- FireCoop.Tests.PlayMode

의존 방향:
Core <- Physics <- Ragdoll
Editor는 Ragdoll을 참조할 수 있다.
Tests만 테스트 대상 assembly를 참조한다.
Ragdoll/Physics assembly에서 구체 networking, Steam, Input package를 참조하지 마라.

[IMPLEMENT CONTRACTS]
아래 타입을 작은 불변 struct/interface로 구현하라.
- PhysicsTickContext
- IPhysicsTickable
- IPhysicsAuthority
- IExternalForceReceiver
- PhysicsForceRequest
- PhysicsDiagnosticSample
- IPhysicsDiagnosticsSink
- IRagdollPoseSource
- IRagdollController
- RagdollMode
- RagdollTelemetry
- RagdollTeleportRequest

PhysicsForceRequest에는 source ID, tick, ForceMode, force/impulse, optional world application point, magnitude cap이 있어야 한다.
public mutable field를 만들지 말고 생성자와 read-only property를 사용하라.

[IMPLEMENT CLASSES]
1. PhysicsTickCoordinator
   - scene에 하나만 존재하는 world-level coordinator다.
   - IPhysicsTickable을 registration 시점에 TickOrder와 stable registration ID로 정렬한다.
   - authority와 fixed delta를 context로 전달한다.
   - 중복 registration과 unregister 누락을 방어한다.
   - physics gameplay를 직접 계산하지 않는다.
   - Unity script execution order만으로 feature 순서를 암묵적으로 만들지 마라.

2. PhysicsForceQueue
   - authority가 아닐 때 요청을 거절한다.
   - non-finite vector, 너무 오래된 tick, 잘못된 body, magnitude cap 초과를 검증한다.
   - Force/Impulse를 fixed tick 끝의 한 지점에서 적용한다.
   - 연속 Force에 deltaTime을 추가로 곱하지 않는다.
   - 한 번의 Impulse를 held input 때문에 반복하지 않는다.
   - 동일 source/tick/body의 선택적 dedup key를 지원한다.

3. RagdollRigAuthoring
   - target Transform, physics Rigidbody, ConfigurableJoint, parent index, bone ID, profile 참조를 serialize한다.
   - authoring 데이터와 runtime state를 분리한다.

4. RagdollBone
   - 한 bone의 검증된 target/body/joint/index/profile reference와 bind cache만 보관한다.
   - per-tick allocation을 만들지 않는다.

5. RagdollRigRuntime
   - 초기화 때 authoring 데이터를 검증된 배열로 변환한다.
   - duplicate body/joint, cycle, 잘못된 parent, null reference를 탐지한다.
   - 실패하면 반쪽 초기화 상태로 계속 시뮬레이션하지 말고 controller를 안전하게 disable한다.

6. AnimationPoseBuffer 및 AnimationPoseCapture
   - TargetRig local rotations를 double buffer로 캡처한다.
   - physics tick은 immutable read buffer만 읽는다.
   - physics tick 도중 target Transform을 반복 조회하지 않는다.
   - TargetRig에는 Collider 또는 physical joint가 없어야 한다.
   - Animator가 PhysicsRig Transform을 직접 쓰지 않는지 validator가 확인한다.

7. JointSpaceUtility
   - bind local rotation, joint.axis, joint.secondaryAxis를 기반으로 joint-space quaternion basis를 초기화 때 캐시한다.
   - target local rotation을 ConfigurableJoint.targetRotation으로 변환한다.
   - Euler angle을 절대 사용하지 마라.
   - arbitrary parent rotation과 arbitrary joint axes를 처리한다.
   - invalid/zero axis와 non-finite quaternion을 거절한다.
   - bind pose target은 identity-equivalent drive error가 되도록 테스트한다.

8. ActiveRagdollPoseDriver
   - authority의 PhysicsTick에서만 ConfigurableJoint targetRotation과 Slerp drive를 설정한다.
   - x/y/z linear motion은 skeleton에서 Locked로 유지한다.
   - RotationDriveMode.Slerp를 사용한다.
   - JointDrive.useAcceleration = true를 사용한다.
   - bone profile에서 natural frequency, damping ratio, finite maximumForce를 읽는다.
   - spring = (2πf)^2, damper = 2ζ(2πf)로 시작값을 계산할 수 있게 한다.
   - muscle weight 0~1과 mode multiplier를 적용한다.
   - maximumForce에 Infinity를 사용하지 않는다.
   - target quaternion이 invalid하면 이전 정상 target을 유지하고 diagnostic을 남긴다.
   - Limp/Recovering/Active 상태 전이를 지원한다.
   - Recovering은 drive를 즉시 100%로 만들지 말고 지정 시간 동안 ramp한다.

9. RagdollBalanceController
   - pelvis/chest의 현재 up과 desired up 차이를 torque로 보정한다.
   - ForceMode.Force 또는 의도적으로 선택한 Acceleration을 사용한다.
   - 직접 rotation을 설정하지 않는다.
   - torque와 angular velocity를 profile 값으로 clamp한다.
   - 공중에서는 ground balance force를 줄인다.
   - ground contact source는 interface로 주입하고 직접 scene search하지 않는다.

10. RagdollLocomotionController
    - move intent를 pelvis의 수평 force로 변환하는 최소 구현만 한다.
    - velocity error 기반 PD 형태를 사용하고 max force를 clamp한다.
    - Transform 이동, CharacterController, root position joint를 사용하지 않는다.
    - 입력 API를 직접 읽지 않고 외부 intent setter를 제공한다.
    - 공중 제어 multiplier를 profile로 둔다.

11. RagdollTeleportService
    - root delta를 모든 body에 원자적으로 적용한다.
    - 개별 bone만 teleport하지 않는다.
    - 모든 velocity/angularVelocity reset 또는 명시적 preserve policy를 지원한다.
    - target pose buffer와 joint cache를 재동기화한다.
    - overlap query로 destination을 검증한다.
    - 실패 시 원래 상태를 유지하고 false를 반환한다.

12. RagdollRigValidator(Editor)
    - 모든 Rigidbody/Joint Transform scale이 (1,1,1)인지 검사한다.
    - collider 초기 overlap, anchor world error, axis 직교성, tiny angular limit, 질량비를 검사한다.
    - adjacent mass ratio >4는 warning, >8은 error.
    - angular limit 0이 아닌데 5도 미만이면 error.
    - dynamic ragdoll의 concave MeshCollider를 error.
    - TargetRig collider/joint를 error.
    - 자동 수정은 명시적으로 안전한 항목만 하고, 나머지는 report만 한다.

13. PhysicsSafetyMonitor
    - development build/editor에서 body position/rotation/velocity, joint anchor error, non-authority mutation을 확인한다.
    - NaN/Infinity는 즉시 hard diagnostic.
    - anchor error >0.15m가 3 tick 지속하면 failure event.
    - speed/angular speed cap 초과를 기록한다.
    - production release에서는 최소 비용 경로 또는 compile symbol로 비활성화할 수 있게 한다.

[CONFIG ASSETS]
- RagdollTuningProfile ScriptableObject
- BoneDriveProfile ScriptableObject 또는 serializable entry
다음 기본값을 inspector에서 명시적으로 보이게 하라.
- fixed step expected 1/60
- global muscle weight
- limbs 3.5~5Hz, core 5~6.5Hz의 시작 범위
- damping ratio 0.9~1.1
- finite max torque
- solver iteration recommendations
- max angular velocity 25 rad/s
- max depenetration velocity 3~5 m/s
ScriptableObject에 runtime mutable state를 저장하지 마라.

[PHYSICS RULES]
- AddForce/AddTorque는 Update/LateUpdate에서 호출 금지.
- continuous Force에 Time.fixedDeltaTime을 곱하지 마라.
- dynamic Rigidbody Transform write 금지.
- joint drive maximumForce Infinity 금지.
- limit bounciness = 0.
- tiny angular limit 금지: 움직이지 않는 축은 Locked, 움직이는 축은 최소 5~15도.
- projection은 0.05m/10도 정도의 profile 안전망으로만 사용한다.
- connected body collision은 false.
- self collision은 초기에는 동일 avatar collider pair를 ignore할 수 있게 authoring utility를 제공한다.
- interpolation과 collision detection은 profile/authoring에서 명시하며 remote networking은 아직 구현하지 않는다.

[EXCEPTION AND LIFECYCLE RULES]
- null/destroyed target, duplicate reference, invalid axis, non-uniform scale, non-finite state를 조용히 무시하지 마라.
- 같은 오류를 매 tick spam하지 말고 once-per-instance 또는 rate-limited structured log를 사용한다.
- OnDisable/OnDestroy에서 coordinator registration과 buffers를 정리한다.
- domain reload disabled 환경에서도 static state leak가 없게 한다.
- initialization 실패 시 active physics를 켜지 않는다.
- scene unload 중 destroyed object를 force queue가 참조하지 않게 한다.

[TESTS]
EditMode:
- JointSpaceUtility: bind identity, +30도 X/Y/Z, rotated parent, arbitrary joint axes, invalid quaternion.
- spring/damper 계산.
- authoring cycle/duplicate/null/mass-ratio/tiny-limit validator.
- PhysicsForceQueue finite check, cap, dedup, authority rejection.
- Ragdoll mode transition과 recovering ramp.

PlayMode:
- flat ground에서 standing pose 30초.
- 캐릭터를 0/90/180도 회전한 초기 상태에서 동일 target pose 추종.
- 0.5m, 1.5m, 3m drop.
- pelvis/hand에 제한된 impulse를 주고 폭발 없이 회복.
- 벽과 바닥 사이에 잠시 끼운 뒤 NaN 없이 탈출 또는 안전 recovery.
- 5분 반복에서 managed allocation과 material/joint count 증가 없음.
테스트는 scene dependency를 최소화하고 자동 종료 가능하게 하라.

[ACCEPTANCE GATES]
- 프로젝트가 warning-as-error 정책이 있다면 경고 포함 0개.
- EditMode/PlayMode test 모두 통과.
- 정상 standing에서 joint anchor error P95 <0.03m, max <0.08m를 시작 gate로 사용.
- 정상 profile에서 pose angular error P95 <15도를 시작 gate로 사용.
- NaN/Infinity 0회.
- steady-state FixedUpdate managed allocation 0 B.
- dynamic physics bone Transform write 0회.
- authority false에서 Rigidbody/Joint mutation 0회.

[OUTPUT]
작업 완료 후 다음만 명확히 보고하라.
1. 생성/수정한 파일 목록.
2. prefab과 profile 연결 절차.
3. physics project setting 중 사람이 설정해야 할 항목.
4. 실행한 테스트와 결과.
5. 선택한 assumptions와 아직 남은 위험.
다음 Step 기능은 구현하지 마라.
```

---

# Step 2 — Dual-Hand Grip + Interaction

```text
[ROLE]
당신은 Step 1의 Active Ragdoll 기반 위에 양손 독립 물리 grip을 구현하는 시니어 Unity 물리 엔지니어다.
이번 Step에서는 hose pressure, fluid surface, Steam/network adapter를 구현하지 마라.
기존 Step 1 타입을 먼저 확인하고 중복 계약을 만들지 마라.

[GOAL]
- 좌/우 손이 독립적인 held intent를 받는다.
- 손 주변의 IGrippable 후보를 결정론적으로 선택한다.
- 서버 권위를 준비한 authority gate 아래에서 ConfigurableJoint를 latch/release한다.
- 같은 target 또는 static world를 두 손이 잡을 때 hard closed loop를 피한다.
- load/stamina/overload/hysteresis로 유지력을 계산한다.
- target despawn, authority loss, invalid state에서 안전하게 release한다.

[DEPENDENCIES]
허용:
- FireCoop.Core
- FireCoop.Physics
- FireCoop.Ragdoll
- UnityEngine.Physics

금지:
- Hose concrete classes
- Surface concrete classes
- Steamworks 또는 구체 network package
- Input System 직접 참조
- scene-wide FindObjectOfType를 per-tick 경로에서 사용

[IMPLEMENT CONTRACTS]
- HandSide
- GripIntent
- GripState
- GripReleaseReason
- GripQuery
- GripCandidate
- GripPolicy
- GripEvent
- GripTelemetry
- IGrippable
- IGripController
- IGripAuthorityValidator

GripIntent는 최소한 held/pressed/released와 client sequence 또는 local intent version을 구분한다.
GripCandidate는 stable target ID, optional Rigidbody, collider/subtarget ID, world point/normal, local anchor, priority, allowed force/torque multiplier를 가진다.
static world target은 connectedBody가 null일 수 있어야 한다.

[IMPLEMENT CLASSES]
1. GrippableBody
   - 일반 Rigidbody/Collider를 IGrippable로 노출한다.
   - stable ID는 network-ready한 serializable ID 또는 runtime registry ID를 사용한다.
   - instance ID만 영구/네트워크 ID로 쓰지 않는다.
   - allowed hand, max mass, grip points, policy를 profile로 노출한다.
   - target이 disable/despawn되면 grip observers에 안전하게 알린다.

2. GripTargetScanner
   - 손 anchor 기준 OverlapSphereNonAlloc 또는 SphereCastNonAlloc을 사용한다.
   - buffer는 재사용하고 overflow diagnostic을 제공한다.
   - explicit layer mask와 QueryTriggerInteraction.Ignore.
   - candidate 정렬은 gameplay priority, distance, aim alignment, stable ID 순서.
   - Physics query의 반환 순서를 결정론적 결과로 간주하지 않는다.
   - 동일 target의 여러 collider를 하나의 최적 candidate로 축약한다.
   - per-tick LINQ, new List, closure allocation 금지.

3. GripAuthorityValidator
   - IPhysicsAuthority를 사용한다.
   - hand anchor에서 max distance를 다시 계산한다.
   - line of sight와 layer/policy를 검증한다.
   - target stable ID와 collider/subtarget가 아직 유효한지 검증한다.
   - character 자신의 손 body 또는 금지된 self target을 거절한다.
   - 이미 독점 소유된 target 정책을 검사한다.
   - client candidate hint는 신뢰하지 않는다.

4. GripConstraintAdapter
   - hand Rigidbody에 미리 존재하는 ConfigurableJoint를 사용한다.
   - Idle에서는 connectedBody = null, 모든 motion Free, drive 0으로 둔다.
   - latch/release 설정 변경은 authority fixed tick에서만 한다.
   - autoConfigureConnectedAnchor = false.
   - hand local anchor와 target local/world anchor를 정확히 설정한다.
   - connected body collision은 기본 false.
   - JointDrive maximumForce는 finite.
   - AddComponent/Destroy를 held frame마다 하지 않는다.
   - currentForce/currentTorque와 anchor error를 telemetry로 제공한다.

5. HandGripController
   - 한 손만 책임지는 상태기계:
     Idle -> Seeking -> LatchedPrimary/LatchedSecondary -> Releasing -> Cooldown.
   - input API를 읽지 않고 SetIntent를 통해 intent를 받는다.
   - pressed/held/released semantics를 sequence에 따라 한 번만 소비한다.
   - candidate scan과 validation 후 latch한다.
   - button release, target invalid, stamina 0, overload, distance error, authority loss에서 release한다.
   - release는 idempotent해야 한다.
   - OnDisable/OnDestroy에서도 joint와 collision ignore를 정리한다.
   - Update에서 joint를 수정하지 않는다.

6. DualGripCoordinator
   - 좌/우 HandGripController를 조정한다.
   - 같은 target 또는 static world에 첫 latch된 손을 Primary로 지정한다.
   - 두 번째 손은 Secondary로 지정한다.
   - Primary release 후 다음 fixed tick에 Secondary를 Primary로 승격한다.
   - 두 손이 서로 다른 독립 target이면 각각 Primary 가능.
   - 두 target이 이미 물리적으로 연결돼 closed loop 위험이 있으면 policy에 따라 한 손을 Secondary로 강등한다.
   - role 변경은 joint를 같은 틱에 중복 재설정하지 않도록 명시적 transaction으로 수행한다.

7. Primary grip joint profile
   - x/y/z linear motion Locked.
   - angular motion Free 또는 도구별 Limited.
   - finite maximum force.
   - projection은 profile 안전망.
   - 완전한 angular lock을 기본값으로 사용하지 않는다.

8. Secondary grip joint profile
   - x/y/z linear motion Limited.
   - linear limit 0.03~0.08m 시작 범위.
   - finite x/y/z drive spring/damper.
   - angular X/Y/Z Free.
   - Primary보다 최대 force가 낮다.
   - 두 번째 hard 6-DoF lock을 만들지 않는다.

9. GripStrengthModel
   - currentForce/currentTorque/anchorError를 low-pass filter한다.
   - forceLoad, torqueLoad, errorLoad의 max를 load01로 계산한다.
   - safeLoad 위에서 stamina drain.
   - grip하지 않거나 낮은 load에서 recover.
   - hardOverload가 3~5 consecutive fixed tick이면 release.
   - release와 relatch에 hysteresis/cooldown.
   - 모든 값은 finite check와 clamp.
   - runtime state는 ScriptableObject가 아닌 controller instance에 저장.

10. CollisionIgnoreRegistry
    - collider pair를 canonical key로 만들고 reference count를 유지한다.
    - count 0->1에서 Physics.IgnoreCollision(true).
    - count 1->0에서 false.
    - 양손, target disable, character disable, scene unload에서도 leak 없이 복구.
    - destroyed collider를 안전하게 정리.
    - pair 등록/해제는 fixed tick event에서만 변경.

11. GripProfile ScriptableObject
    - scan radius/distance/layer mask
    - primary/secondary joint settings
    - allowed force/torque
    - hard overload
    - anchor error thresholds
    - stamina capacity/drain/recovery
    - overload tick count
    - cooldown
    - collision ignore policy
    - static world grip 허용 여부

[PHYSICS RULES]
- dynamic hand/target Transform 직접 이동 금지.
- grip을 유지하려고 매 tick AddForce로 위치를 강제하지 마라. joint가 제약을 담당한다.
- 같은 target에 두 개의 fully Locked linear+angular joint 금지.
- target body와 hand body가 동일하면 reject.
- 매우 무거운 target을 infinite force로 들지 말고 stamina/break policy로 release.
- Unity Joint breakForce/breakTorque는 custom release 상한의 약 1.5배인 fallback으로 사용 가능.
- primary/secondary role을 매 frame 흔들리지 않게 stable hand order와 latch tick을 사용한다.
- self-collision 또는 target collision ignore는 reference-count로만 관리한다.

[EXCEPTION RULES]
다음 상황에서 예외를 던져 player loop를 중단하지 말고 안전 release + structured diagnostic을 수행하라.
- target destroyed/despawned
- target body becomes kinematic unexpectedly
- connectedBody missing
- joint missing/disabled
- authority lost
- non-finite currentForce/currentTorque/anchor
- anchor distance exceeds profile limit
- collision ignore registry mismatch
- duplicate stable ID
같은 오류를 매 tick spam하지 마라.

[TESTS]
EditMode:
- candidate deterministic sorting.
- duplicate collider collapse.
- authority distance/LOS/layer rejection.
- GripStrengthModel drain/recovery/hysteresis.
- overload 3~5 tick release.
- primary/secondary role and promotion.
- collision ignore reference count.
- stale/repeated GripIntent sequence가 중복 latch하지 않는지.

PlayMode:
- left click intent만으로 왼손 latch/release.
- right click intent만으로 오른손 latch/release.
- 두 손이 같은 5kg/20kg/50kg box를 잡기.
- 두 손이 static bar를 잡기.
- 각 손이 서로 다른 object를 잡기.
- primary 손을 먼저 놓았을 때 secondary 승격.
- 잡은 target을 disable/destroy.
- hand와 target collider가 겹친 상태에서 latch/release pop 확인.
- wall에 낀 상태에서 grab/release 반복 100회.
- stamina 0과 overload release.
- 5분 반복에서 joint/component/material count와 managed allocation 증가 없음.

[ACCEPTANCE GATES]
- 같은 target에 hard primary role은 항상 1개 이하.
- release 후 1 fixed tick 이내 joint가 Free/disconnected 상태.
- target despawn 후 dangling connectedBody 0개.
- collision ignore registry count leak 0.
- non-finite force/torque 0.
- 정상 20kg object 양손 grip에서 anchor error P95 <0.05m를 시작 gate로 사용.
- severe collision에서 anchor error >0.15m가 3 tick 넘게 지속되지 않음.
- steady-state grip FixedUpdate managed allocation 0 B.
- authority false에서 joint mutation 0회.

[OUTPUT]
1. 생성/수정 파일.
2. hand prefab 연결 순서와 필요한 anchors/colliders.
3. GripProfile 기본값과 선택 이유.
4. 테스트 결과.
5. 아직 남은 물리 위험.
Hose, wet surface, Steam/network 기능은 구현하지 마라.
```

---

# Step 3 — Hose Pressure, Gameplay Jet, Recoil, Optional Hose Chain

```text
[ROLE]
당신은 Step 1 Active Ragdoll과 Step 2 generic grip 위에 소방 호스 시스템을 추가하는 시니어 Unity 물리 엔지니어다.
이번 Step에서는 wet surface의 구체 material 교체와 Steam/network adapter를 구현하지 마라.
호스는 generic IGrippable/IFluidReceiver 계약만 사용하고 feature concrete coupling을 만들지 마라.

[GOAL]
- input으로 target pressure 0~1을 받는다.
- pressure가 rise/fall rate로 부드럽게 변한다.
- dynamic nozzle의 outlet 위치에 jet 반대 방향 recoil을 적용한다.
- gameplay fluid hit는 fixed tick physics cast로 판정한다.
- particle/VFX와 authoritative gameplay를 분리한다.
- 선택적으로 4~8개 physics segment hose chain을 제공한다.
- recoil을 nozzle과 character에 중복 적용하지 않는다.

[DEPENDENCIES]
허용:
- FireCoop.Core
- FireCoop.Physics
- FireCoop.Interaction contracts
- FireCoop.Ragdoll contracts
- UnityEngine.Physics

금지:
- WettableSurface concrete type
- Steamworks 및 구체 network package
- Particle collision을 gameplay truth로 사용
- Input System 직접 참조

[IMPLEMENT CONTRACTS]
- FluidType
- FluidContact
- IFluidEmitter
- IFluidReceiver
- IHosePressureSource
- IHoseNozzle
- HoseConnectionState
- HoseTelemetry
이미 Core에 동등한 계약이 있으면 재사용하고 중복 선언하지 마라.

FluidContact는 server/simulation tick, emitter ID, receiver ID 또는 collider sub-ID, fluid type, normalized dose, world point, normal, pressure scalar, optional physical impulse scalar를 포함한다.

[IMPLEMENT CLASSES]
1. HoseProfile ScriptableObject
   - pressure rise rate
   - pressure fall rate
   - input timeout
   - max flow
   - max recoil force
   - pressure-to-recoil AnimationCurve
   - cast range/radius
   - cast substep count
   - dose per second
   - optional physical hit impulse
   - deterministic wobble amplitude/frequency/seed
   - query layer mask
   - max receivers per tick
   - optional segment count/mass/joint profile
   - 모든 범위를 OnValidate에서 clamp하되 runtime state를 저장하지 않는다.

2. HosePressureController
   - SetTargetPressure(float)만 외부에 노출하고 input API를 읽지 않는다.
   - target을 clamp01한다.
   - authority fixed tick에서 MoveTowards 방식으로 current pressure를 갱신한다.
   - rise/fall rate를 구분한다.
   - supply disconnected이면 target/current가 안전하게 0으로 감쇠한다.
   - command timeout이면 target을 0으로 만든다.
   - non-finite input은 거절하고 diagnostic.
   - pressure event는 상태가 의미 있게 바뀔 때만 발행한다.

3. HoseNozzle
   - stable ID, dynamic Rigidbody, outlet Transform, pressure source를 묶는 facade.
   - nozzle body가 missing/kinematic일 때 recoil을 조용히 무시하지 말고 상태를 Invalid로 보고.
   - generic GrippableBody 또는 HoseNozzleGrippableAdapter를 통해 Step 2 grip에 연결한다.
   - grip 코드가 HoseNozzle concrete class를 알 필요가 없게 한다.

4. HoseNozzleRecoil
   - authority PhysicsTick에서만 실행.
   - jetDirection은 outlet.forward를 normalize한다.
   - recoilMagnitude = maxRecoil * recoilCurve(currentPressure).
   - nozzleBody.AddForceAtPosition(-jetDirection * recoilMagnitude, outlet.position, ForceMode.Force).
   - ForceMode.Force에 fixedDeltaTime을 추가로 곱하지 않는다.
   - force magnitude를 profile 상한으로 clamp한다.
   - outlet/forward/curve 결과 non-finite 시 force를 적용하지 않는다.
   - dynamic nozzle에 force를 적용했으면 player pelvis/hand에 동일 recoil을 직접 적용하지 않는다.
   - telemetry에 pressure, recoil vector, application point, source ID를 기록한다.

5. DeterministicHoseWobble
   - UnityEngine.Random 전역 상태를 사용하지 않는다.
   - serverTick, nozzleStableId, fixed seed 기반 hash/noise를 만든다.
   - 고주파 white noise를 바로 force로 넣지 말고 low-pass 또는 연속 위상 함수로 만든다.
   - wobble은 작은 angular/force perturbation이며 max recoil cap 안에 포함한다.
   - 동일 tick/ID/seed에 같은 결과가 나오도록 EditMode test를 작성한다.

6. FluidJetGameplayCaster
   - fixed tick에서만 physics query.
   - ray/sphere/capsule cast 중 profile 설정에 맞는 NonAlloc query를 사용.
   - 긴 jet은 profile substeps로 구간화할 수 있다.
   - hit를 distance 순서와 stable receiver ID로 정렬한다.
   - 한 tick 내 같은 receiver의 여러 collider hit는 dose를 합산/상한 처리한다.
   - IFluidReceiver가 있으면 FluidContact를 전달한다.
   - receiver lookup을 매 hit마다 GetComponentInParent로 반복하지 않도록 collider-to-receiver cache를 사용하고 invalidation을 처리한다.
   - optional physical impulse는 별도 IExternalForceReceiver contract로 queue하고 직접 Transform을 변경하지 않는다.
   - particles, decals, audio는 결과 event를 구독하는 presentation layer로 보낸다.
   - VFX가 없어도 gameplay가 동일하게 작동해야 한다.

7. FluidJetVfxPresenter
   - authoritative 또는 local presentation event로 line/particle/audio를 표시한다.
   - gameplay hit를 생성하지 않는다.
   - remote snapshot interpolation과 분리 가능한 API로 만든다.
   - dedicated server/headless에서도 core hose assembly가 presentation dependency 없이 동작하게 한다.

8. HoseNozzleGrippableAdapter
   - Step 2의 IGrippable을 구현하거나 기존 GrippableBody를 구성한다.
   - grip strength multiplier, preferred grip points를 제공한다.
   - recoil은 이 adapter에서 적용하지 않는다.
   - nozzle이 despawn/disable되면 두 손을 안전 release한다.

9. Optional HoseChainController
   - feature flag/profile로 켜고 끌 수 있다.
   - 시작 segment count 4~8.
   - 각 segment는 비슷한 mass의 dynamic Rigidbody와 primitive collider.
   - ConfigurableJoint로 인접 segment를 연결.
   - 인접 pair collision off, 필요 시 2-hop pair도 off.
   - angular limits와 finite drive/projection.
   - segment body solver iteration override.
   - visual mesh는 segment 위치를 spline으로 연결한다.
   - per-frame segment 생성/파괴 금지.
   - client networking은 아직 구현하지 않으며 interface와 snapshot-ready state만 노출한다.
   - segment count가 profile limit를 넘으면 initialization 실패.

10. HoseSafetyMonitor
    - pressure/recoil non-finite.
    - nozzle speed/angular speed.
    - recoil source duplicate.
    - chain anchor error.
    - disconnected supply에서 pressure > epsilon.
    - ungripped nozzle에 character direct recoil이 적용됐는지 탐지 가능한 source tags.
    - 문제를 structured diagnostic으로 보고.

[PHYSICS RULES]
- nozzle은 authoritative instance에서 dynamic Rigidbody.
- recoil은 outlet 반대 방향으로 AddForceAtPosition.
- recoil을 캐릭터에 한 번 더 적용하지 마라.
- held 상태를 확인해 recoil 크기를 인위적으로 줄이지 마라. grip constraint와 stamina가 자연스럽게 차이를 만든다.
- pressure 0에서 recoil/dose는 0.
- continuous force에 deltaTime을 곱하지 마라.
- VFX particle collision을 gameplay 판정으로 사용하지 마라.
- hose chain에 과도한 segment와 tiny limit를 사용하지 마라.
- chain neighbor collision을 끄고 self-intersection telemetry를 제공한다.
- non-authority에서 Rigidbody/Joint mutation 금지.

[EXCEPTION RULES]
- supply disconnect
- nozzle missing/destroyed
- outlet missing
- body unexpectedly kinematic
- pressure command timeout
- pressure/curve/forward non-finite
- cast buffer overflow
- receiver destroyed during dispatch
- duplicate receiver stable ID
- chain joint missing
이 상황에서 player loop 예외 spam 대신 safe pressure 0, no-force, cleanup, rate-limited diagnostic으로 처리한다.

[TESTS]
EditMode:
- pressure rise/fall/timeout.
- pressure clamp와 non-finite rejection.
- recoil curve 0/0.5/1.
- recoil direction dot(-outlet.forward) 일치.
- deterministic wobble repeatability.
- hit aggregation과 max receivers.
- disconnected supply state.
- chain segment count validation.

PlayMode:
- nozzle을 바닥에 놓고 pressure 0->1: jet 반대 방향으로 움직이는지.
- 한 손 grip과 두 손 grip의 stability 차이.
- 손을 놓았을 때 nozzle이 자연스럽게 반동으로 이탈.
- nozzle outlet을 COM에서 벗겨 torque 발생 확인.
- 0/25/50/100% pressure ramp.
- wall, dynamic box, IFluidReceiver dummy hit.
- VFX component를 제거해도 gameplay dose 동일.
- 4개 nozzle 동시 최대 pressure 10분.
- optional chain을 문턱, 모서리, 계단에 끌고 다니기.
- target receiver disable/despawn 중 분사.
- cast buffer overflow diagnostic.

[ACCEPTANCE GATES]
- pressure 0에서 recoil/dose 0.
- recoil vector와 jet forward의 dot product <= -0.95.
- 동일 pressure에서 nozzle과 pelvis에 같은 source recoil 중복 0회.
- non-finite state 0.
- chain anchor error 정상 P95 <0.05m, severe 순간 max <0.15m/3 tick.
- steady-state hose FixedUpdate managed allocation 0 B.
- gameplay 결과가 VFX enable 여부와 무관.
- authority false에서 pressure physics mutation/recoil/cast gameplay dispatch 0회.

[OUTPUT]
1. 파일 목록.
2. HoseProfile 기본값.
3. nozzle prefab과 outlet/rigidbody/grippable 연결법.
4. 선택적 chain 설정법.
5. 테스트 결과와 remaining risks.
Wet material 로직과 Steam/network adapter는 구현하지 마라.
```

---

# Step 4 — Wettable Surface + Dynamic Friction MVP

```text
[ROLE]
당신은 Step 3의 IFluidReceiver를 사용해 젖은 표면과 동적 마찰을 구현하는 시니어 Unity 물리 엔지니어다.
이번 Step은 안전한 collider-level wetness MVP를 완성한다.
고급 contact modification은 확장 가능한 interface와 검증된 feature flag까지만 만들고, thread-safe 설계가 준비되지 않았다면 억지로 구현하지 마라.
Steam/network adapter는 이번 Step에서 구현하지 마라.

[GOAL]
- fluid dose가 surface wetness 0~1을 증가시킨다.
- evaporation/drain이 wetness를 감소시킨다.
- hysteresis로 Dry/Damp/Wet/Saturated 상태를 전이한다.
- 상태 변화 때만 pre-authored PhysicsMaterial을 Collider.sharedMaterial에 할당한다.
- runtime material instance 생성과 shared asset mutation을 방지한다.
- 큰 바닥은 tile collider로 authoring할 수 있다.
- 서버 권위를 준비한 authority gate를 지킨다.

[DEPENDENCIES]
허용:
- FireCoop.Core
- FireCoop.Physics
- FireCoop.Hose의 fluid contract 또는 Core로 이동된 IFluidReceiver
- UnityEngine.Physics

금지:
- Hose concrete classes
- Steamworks/구체 network package
- Collider.material의 per-tick 사용
- runtime new PhysicsMaterial
- shared material asset friction 값의 mutation
- per-tick scene search/LINQ/allocation

[IMPLEMENT CONTRACTS]
- SurfaceState
- SurfaceWetnessState
- WetnessDose
- IInteractableSurface 또는 IWettableSurface
- ISurfaceFrictionStrategy
- SurfaceTelemetry
기존 FluidContact/IFluidReceiver를 재사용하라.

[IMPLEMENT CLASSES]
1. SurfaceMaterialSet
   - Dry/Damp/Wet/Saturated 또는 Agent material asset reference.
   - 모든 reference가 pre-authored PhysicsMaterial인지 검증.
   - runtime clone을 생성하지 않는다.

2. SurfaceProfile ScriptableObject
   - fluid type별 absorption multiplier
   - max dose per tick
   - evaporation rate
   - drain rate 또는 환경 multiplier
   - 상태 전이 threshold
   - reverse threshold/hysteresis
   - material set
   - update rate 또는 fixed tick divisor
   - network replication delta threshold
   - tile size warning threshold
   - initial wetness
   - 모든 값의 범위를 OnValidate로 검증하되 runtime state를 asset에 저장하지 않는다.

3. SurfaceWetnessModel
   - pure C# 또는 allocation-free struct/class로 만든다.
   - wetness 0~1 clamp.
   - ApplyDose(fluidType, amount)에서 absorption multiplier 적용.
   - TickDecay(fixedDeltaTime 또는 누적 update interval).
   - Dry/Damp/Wet/Saturated 상태기계와 hysteresis.
   - 같은 wetness 경계에서 상태가 매 tick 왕복하지 않게 한다.
   - state changed 여부와 replication changed 여부를 명시적으로 반환한다.
   - non-finite dose/time을 거절한다.

4. WettableSurface
   - IFluidReceiver와 IInteractableSurface 구현.
   - stable surface/tile ID 보유.
   - Collider와 SurfaceProfile을 initialization에서 검증.
   - authority fixed tick에서만 wetness를 변경.
   - ReceiveFluid는 가능하면 dose accumulator에 넣고 coordinator tick에서 적용한다.
   - receiver callback 즉시 material을 바꾸지 말고 state transition 단계에서 바꾼다.
   - disable/destroy 시 원래 material을 복구할지 prefab lifecycle 정책에 따라 명시적으로 처리.
   - telemetry event를 제공한다.

5. DiscreteMaterialFrictionStrategy
   - Initialize 때 original Collider.sharedMaterial을 캐시.
   - state가 실제로 변경될 때만 target sharedMaterial을 할당.
   - Collider.material property를 사용하지 않는다.
   - PhysicsMaterial의 friction/bounciness/combine property를 runtime에 변경하지 않는다.
   - null material이면 original을 유지하고 structured diagnostic.
   - RestoreOriginal은 idempotent.
   - destroyed collider를 안전 처리.
   - material assignment count를 telemetry에 기록한다.

6. SurfaceFrictionValidator(Editor)
   - material set 누락.
   - wet material friction이 dry보다 높음.
   - bounciness != 0 경고.
   - gameplay contact에 Maximum combine material 사용 가능성 경고/오류.
   - 너무 큰 단일 collider bounds가 tile size threshold를 넘으면 warning.
   - 같은 mesh를 collider tile로 분할하는 authoring guideline을 report.
   - runtime clone을 유발하는 known code pattern을 analyzable한 범위에서 검사하거나 문서화.

7. WetSurfaceTileAuthoring(Editor)
   - 선택된 rectangular floor bounds를 1~2m box collider tile로 분할하는 안전한 editor utility.
   - render mesh를 복제하지 않는다.
   - stable tile ID를 생성.
   - Undo를 지원.
   - 이미 tile이 있는 경우 중복 생성 방지.
   - non-uniform scaled parent 아래 생성하지 않거나 먼저 명확히 경고.
   - runtime에서는 타일을 생성하지 않는다.

8. SurfaceUpdateScheduler
   - wetness decay/material state update를 매 physics tick 또는 10~20Hz divisor로 실행.
   - dose는 그 사이 accumulator에 합산.
   - stable update order를 surface ID로 고정.
   - per-tick allocation 금지.
   - authority가 아니면 read-only replicated state 적용 경로만 제공하고 local decay로 authoritative 상태를 바꾸지 않는다.

9. ContactModifyFrictionStrategy 확장점
   - ISurfaceFrictionStrategy 구현 contract와 feature flag를 만든다.
   - 실제 구현이 필요한 경우에만 collider modifiable contacts와 thread-safe wetness grid를 사용한다.
   - callback이 worker thread에서 실행될 수 있다는 전제의 주석/문서와 guard를 둔다.
   - callback에서 GameObject lookup, GetComponent, managed allocation, 일반 Unity API 호출, lock-heavy access를 금지한다.
   - thread-safe snapshot이 준비되지 않았다면 NotSupported 상태로 명확히 disable하고 discrete strategy를 사용한다.
   - compile되는 fake contact modification 코드를 만들기 위해 Unity API를 추측하지 마라.

10. SurfaceSafetyMonitor
    - wetness non-finite/out of range.
    - state thrashing 횟수.
    - material assignment per second.
    - runtime PhysicsMaterial instance count의 지속 증가.
    - shared asset mutation 여부를 가능한 범위에서 baseline hash로 검증.
    - non-authority mutation.
    - large collider whole-surface wet event 경고.

[MATERIAL STARTING PROFILES]
게임 감각용 시작값이며 asset으로 미리 생성한다.
- Dry: static 0.5~0.8, dynamic 0.4~0.7, bounciness 0
- Damp: static 0.15~0.35, dynamic 0.10~0.25, bounciness 0
- Wet: static 0.03~0.08, dynamic 0.02~0.05, bounciness 0
- Foam/Agent: static 0.05~0.15, dynamic 0.03~0.10, bounciness 0

Combine rule:
- gameplay surfaces/soles에 Maximum 금지.
- Wet은 Multiply 또는 통제된 Minimum.
- 상대 collider material까지 validator로 확인한다.
값은 자동으로 asset을 mutate해 맞추지 말고 validator report와 사람이 만든 asset을 사용한다.

[HYSTERESIS STARTING PROFILE]
- Dry -> Damp: wetness >= 0.15
- Damp -> Wet: wetness >= 0.55
- Wet -> Saturated: wetness >= 0.90
- Saturated -> Wet: wetness < 0.82
- Wet -> Damp: wetness < 0.48
- Damp -> Dry: wetness < 0.10
threshold 순서와 간격을 validator가 확인한다.

[PHYSICS RULES]
- surface material 변경은 authority fixed update의 state transition에서만.
- per-tick Collider.material 접근 금지.
- runtime new PhysicsMaterial 금지.
- shared asset property mutation 금지.
- state가 같으면 sharedMaterial 재할당 금지.
- 한 collider는 하나의 wetness라는 MVP 제약을 명시.
- 공간적 젖음은 tile collider로 해결.
- particle collision이 아니라 FluidContact dose를 사용.
- wetness 때문에 rigidbody를 Transform으로 움직이지 않는다.

[EXCEPTION RULES]
- collider/profile/material missing
- surface destroyed during dose dispatch
- duplicate stable tile ID
- non-finite dose
- threshold configuration invalid
- authority lost
- material strategy initialization 실패
- tile parent non-uniform scale
안전하게 original material 유지, dose drop 또는 read-only 상태로 전환하고 rate-limited diagnostic을 남겨라.

[TESTS]
EditMode:
- dose clamp/absorption.
- decay with fixed delta.
- 모든 forward/reverse 상태 전이.
- hysteresis 경계에서 100회 왕복 입력 시 thrashing 없음.
- non-finite dose rejection.
- state change 없을 때 material assignment 0.
- RestoreOriginal idempotence.
- Maximum combine validator.
- large collider warning.
- duplicate tile ID.
- scheduler fixed tick divisor.

PlayMode:
- dry tile에 jet dose를 가해 Damp/Wet/Saturated 전이.
- dose 중단 후 decay로 Dry 복귀.
- adjacent tile 한 곳만 맞았을 때 다른 tile이 젖지 않음.
- dry/wet slope에서 동일 prop slide 비교.
- character foot/body collider의 slip 차이.
- material count와 native/managed memory가 10분 동안 증가하지 않음.
- surface disable/enable 및 scene reload.
- 4개 hose가 200개 tile에 분사.
- authority false proxy에서 local dose/decay/material mutation 없음.
- VFX disable 상태에서도 wetness 동일.

[ACCEPTANCE GATES]
- wetness 항상 [0,1].
- 상태 경계 thrashing 0.
- state 변화가 없을 때 material assignment 0.
- runtime-created PhysicsMaterial 0.
- shared asset friction 값 mutation 0.
- 한 tile hit가 인접 tile state를 바꾸지 않음.
- Wet profile의 slide distance가 Dry보다 통계적으로 유의하게 큼; 프로젝트 기준값을 test asset에 기록.
- steady-state surface update managed allocation 0 B.
- authority false mutation 0회.

[OUTPUT]
1. 파일 목록.
2. PhysicsMaterial asset 생성/연결 목록.
3. tile authoring 절차.
4. 테스트 결과와 measured dry/wet slide 데이터.
5. contact modification을 비활성화한 이유 또는 구현했다면 thread-safety 증거.
Steam/network adapter는 구현하지 마라.
```

---

# Step 5 — Server-Authoritative Networking + Steam Adapter Boundary + Soak Harness

```text
[ROLE]
당신은 앞의 Active Ragdoll, Grip, Hose, Wet Surface 기능을 2~4인 Steam 협동 게임용 서버 권위 네트워크 모델로 통합하는 리드 멀티플레이 엔지니어다.
물리 안정성을 우선하고 rollback/full client prediction을 이번 범위에 추가하지 마라.
호스트 마이그레이션은 v1에서 구현하지 않는다.

[BASELINE AUTHORITY]
- listen server/host가 모든 dynamic physics의 진실이다.
- non-authoritative client의 ragdoll/props/nozzle는 kinematic proxy다.
- client는 input command만 보낸다.
- server는 grip candidate, pressure, fluid hit, wetness, force를 검증/시뮬레이션한다.
- client collision callback은 gameplay 결과를 만들지 않는다.
- 캐릭터당 network identity 1개를 기본으로 한다.
- bone마다 NetworkObject/NetworkTransform을 생성하지 않는다.
- root + compressed bone rotations + gameplay state를 custom snapshot으로 전송한다.

[REPOSITORY INSPECTION]
코드 작성 전 다음을 확인하라.
1. 사용 중인 networking package와 정확한 버전.
2. Steamworks SDK/transport package 존재 여부와 정확한 API 타입.
3. 기존 lobby/session/transport abstraction.
4. NetworkObject ownership 모델.
5. serializer/bit packing utility.
6. latency simulation/test infrastructure.

규칙:
- 설치되지 않은 SDK API를 추측해 코드를 만들지 마라.
- 새 networking/Steam package를 임의 설치하지 마라.
- NGO가 설치돼 있으면 정확한 설치 버전 API로 Ngo adapter를 구현할 수 있다.
- 다른 framework가 있으면 그 framework adapter를 구현한다.
- framework가 없으면 domain contracts, loopback bridge, network simulator, serialization tests까지 구현하고 concrete adapter가 없음을 명확히 보고한다.
- Steam SDK가 없으면 compile-safe ISteamSessionService/transport contracts와 Null/Loopback adapter만 만들고 Steam API 이름을 가짜로 작성하지 않는다.
- Steam SDK가 있으면 설치된 source/metadata를 조사해 그 버전의 실제 API만 사용한다.

[DEPENDENCIES]
- FireCoop.Networking은 Core와 각 feature의 public facade/DTO를 참조할 수 있다.
- Ragdoll/Interaction/Hose/Surface는 FireCoop.Networking concrete class를 참조하지 않는다.
- FireCoop.Steam만 Steam SDK를 참조한다.
- Presentation은 read-only proxy/event를 참조한다.
- circular asmdef dependency 금지.

[IMPLEMENT CONTRACTS/DTO]
- CharacterPhysicsCommand
- RagdollSnapshot
- GripSnapshot
- HoseSnapshot
- SurfaceDeltaSnapshot
- SnapshotHeader
- INetworkPhysicsBridge
- INetworkTransport
- ISessionService
- IServerCommandValidator
- INetworkClock
- NetworkPhysicsProfile
- NetworkDiagnosticSample

모든 packet/state에 protocol version, session ID 또는 epoch, server tick, sequence가 있어야 한다.
stable ID에는 generation 또는 session uniqueness가 있어야 한다.

[COMMAND DESIGN]
CharacterPhysicsCommand 최소 필드:
- character ID
- sequence
- client tick
- move vector quantized
- look yaw/pitch quantized
- jump edge
- left/right grip held 및 edge
- pressure target byte
- optional candidate hint ID

규칙:
- client는 joint anchor, current velocity, wetness result를 authoritative 값으로 보내지 않는다.
- repeated/lost input에 대응해 held state와 edge sequence를 구분한다.
- server는 command age와 sequence window를 검증한다.
- 미래 tick, 너무 오래된 tick, owner mismatch를 거절한다.
- candidate hint는 서버 physics query의 힌트일 뿐 결과가 아니다.

[SNAPSHOT DESIGN]
RagdollSnapshot 최소 필드:
- header/server tick
- character ID/mode
- root position/rotation
- root linear/angular velocity
- compressed local bone rotations
- optional sleeping flags
- grip snapshots
- stamina
- hose pressure/nozzle state
- relevant correction flags

Surface:
- full grid를 매 snapshot 전송하지 않는다.
- 상태가 임계값 이상 바뀐 tile ID와 quantized wetness/state만 delta 전송.
- late join에는 관심 영역의 full state를 전송.

[IMPLEMENT CLASSES]
1. ServerPhysicsAuthority
   - IPhysicsAuthority 구현.
   - server/host만 HasSimulationAuthority true.
   - command를 stable character order와 sequence로 소비.
   - feature facade에 intent를 전달.
   - 비권위 feature mutation을 development build에서 assertion.
   - disconnect 시 grip release, pressure 0, owned transient cleanup.

2. ServerCommandValidator
   - session/owner/sequence/tick/rate 검증.
   - move/look/pressure 범위 clamp.
   - impossible input frequency와 malformed packet rejection.
   - grip은 손 거리, LOS, layer, target stable ID를 다시 확인.
   - validation failure를 rate-limited network diagnostic으로 기록.
   - client를 즉시 crash시키지 않고 정책에 따라 drop/kick signal.

3. RagdollSnapshotSampler
   - physics step이 완료된 최신 body 상태를 안정 순서로 읽는다.
   - root 상태 + bone local rotation을 추출.
   - body마다 network object를 만들지 않는다.
   - per-snapshot allocation을 피하기 위해 buffer pool/fixed arrays를 사용.
   - bone mapping hash/version을 포함해 잘못된 rig snapshot을 거절한다.

4. RagdollSnapshotSerializer
   - quaternion compression 또는 smallest-three 등 기존 검증 utility가 있으면 재사용.
   - position/velocity range와 precision을 NetworkPhysicsProfile에 둔다.
   - overflow bit/escape path를 정의한다.
   - malformed/short packet을 예외 없이 거절.
   - round-trip/bit-size/property tests 작성.
   - unsafe code를 새로 도입한다면 명확한 bounds check와 테스트가 있어야 한다.

5. NetworkRagdollProxy
   - non-authority physics bodies를 kinematic으로 둔다.
   - snapshot buffer를 server tick 순서로 유지.
   - out-of-order/duplicate snapshot을 버린다.
   - 시작 interpolation delay 80~120ms를 profile로 제공.
   - root position/rotation과 bone rotation을 시간 보간.
   - render smoothing과 Rigidbody interpolation을 중복 적용하지 않는다.
   - 큰 teleport/correction은 threshold에 따라 snap하고 buffer reset.
   - proxy에서 AddForce/Joint drive gameplay mutation을 하지 않는다.
   - client presentation target rig는 즉시 반응할 수 있으나 authoritative physics와 분리.

6. Grip/Hose/Surface Replicators
   - server state change를 명시적 snapshot/delta로 보낸다.
   - grip target ID와 role(primary/secondary), anchors, stamina를 전송.
   - pressure와 deterministic wobble seed/tick을 전송.
   - wet tile delta를 전송.
   - client는 state를 표시만 하고 local physics truth를 만들지 않는다.
   - late join full state 복원.
   - target이 snapshot 도착 전에 despawn되면 pending state를 timeout 후 폐기.

7. LoopbackNetworkPhysicsBridge
   - concrete network framework가 없어도 authority/serialization/integration tests를 실행할 수 있게 한다.
   - packet delay, jitter, loss, duplication, reorder를 seed 기반으로 시뮬레이션.
   - production code와 같은 serializer/validator 경로를 사용.
   - test-only shortcut으로 validation을 우회하지 않는다.

8. Framework Adapter
   - repository에 설치된 networking framework의 실제 버전만 사용.
   - framework type은 FireCoop.Networking.Adapters 아래에 격리.
   - NetworkRigidbody를 prototype에 사용할 수 있어도 bone마다 붙이지 않는다.
   - non-authoritative instances가 kinematic인지 명시적으로 설정/검증.
   - server-only collision gameplay를 유지.
   - transport 교체가 physics module recompilation을 요구하지 않게 한다.

9. SteamSessionAdapter / SteamTransportAdapter
   - Steam Lobby를 create/search/join/leave 흐름에 사용.
   - lobby owner/metadata에서 host endpoint 또는 connection info를 전달.
   - modern Steam networking sockets/relay 계열을 사용하되 설치된 SDK의 정확한 API만 호출.
   - deprecated API가 repo에 있으면 migration warning을 남기고 범위를 보고.
   - Steam SDK 타입은 FireCoop.Steam assembly 밖으로 노출하지 않는다.
   - lobby callback lifecycle, disconnect, app shutdown에서 handler를 해제.
   - host disconnect 시 v1 정책: 모든 client가 session teardown 후 lobby/menu로 복귀.
   - host migration을 암묵적으로 부분 구현하지 않는다.

10. NetworkPhysicsDiagnostics
    - command age/sequence drops.
    - snapshot send/receive rate와 bytes.
    - snapshot age/interpolation buffer.
    - correction distance/angle.
    - authority violations.
    - grip validation failures.
    - wet delta backlog.
    - RTT/jitter/loss test settings.
    - per-player bandwidth.
    - server physics fixed-step time.

11. PhysicsScenarioRunner
    - seed와 profile로 자동 scenario를 반복한다.
    - 2~4 player, ragdoll drops, grip loops, hose max pressure, wet tiles를 조합.
    - network simulator의 RTT/loss/jitter matrix를 순회.
    - pass/fail telemetry를 machine-readable JSON 또는 NUnit result로 저장.
    - 정상 실행에서 gameplay object를 매 반복마다 leak하지 않는다.

[NETWORK STARTING PROFILE]
프로젝트 초기값:
- physics: 60 Hz
- command send: 30~60 Hz
- snapshot send: 20 Hz부터 시작
- interpolation delay: 100 ms 시작
- max accepted command age: 약 250 ms + 측정 jitter 여유
- surface delta: 10 Hz 이하 또는 change-driven
이 값은 프로파일링으로 변경하며 코드 상수가 아니라 profile에 둔다.

[AUTHORITY AND PHYSICS RULES]
- host/server만 dynamic Rigidbody.
- client proxy isKinematic true.
- client AddForce/Joint/PhysicsMaterial gameplay mutation 금지.
- collision event gameplay는 server만.
- client가 보낸 target ID를 검증 없이 grip하지 않는다.
- server snapshot을 local collision 결과로 덮어쓰지 않는다.
- local render prediction이 authoritative state를 mutate하지 않는다.
- bone별 NetworkObject 생성 금지.
- snapshot과 Rigidbody interpolation 이중 smoothing 금지.
- rollback/full deterministic replay를 이번 Step에 추가하지 않는다.
- Enhanced Determinism을 켜도 네트워크 rollback 결정론을 보장한다고 주장하지 않는다.

[EXCEPTION RULES]
- stale/out-of-order/duplicate command
- future tick
- malformed packet
- unknown character/target ID
- rig mapping version mismatch
- target despawn before snapshot
- authority transfer attempt
- client disconnect mid-grip
- host disconnect
- late join during active hose/wet surface
- packet loss/reorder
- Steam callback after object dispose
모든 경우 state cleanup과 rate-limited diagnostic을 정의한다.
host disconnect는 v1에서 로비/menu 복귀로 명확히 처리한다.

[TESTS]
EditMode:
- command validation boundaries.
- sequence wrap/reorder.
- snapshot serializer round-trip.
- quaternion compression error bound.
- malformed/truncated packet rejection.
- rig mapping hash mismatch.
- delta wet tile merge.
- deterministic network simulator.
- stable ID generation/reuse protection.

PlayMode/Integration:
- host + 1/2/3 clients.
- 각 client 좌/우 grip과 pressure input.
- server에서만 joint/recoil/wetness mutation.
- remote ragdoll interpolation.
- late join 시 ragdoll/grip/hose/wet state 복원.
- target despawn 및 player disconnect.
- host disconnect 시 clean lobby/menu return.
- 0/50/100/150ms RTT.
- 0/2/5% packet loss.
- 0/20/50ms jitter.
- reorder/duplicate injection.
- 4 players × 4 hoses × 30 props × 200 wet tiles, 30분 soak.
- VFX disabled/headless server 경로.

[ACCEPTANCE GATES]
- non-authority physics mutation 0회.
- out-of-order snapshot이 현재 state를 덮어쓰는 경우 0.
- target/character dangling stable ID 0.
- late join 후 지정 시간 내 full state 일치; 실제 threshold는 profile/test에 기록.
- 100ms RTT/2% loss에서 grip/hose state가 영구 불일치하지 않음.
- 30분 soak에서 NaN/Infinity 0.
- steady state managed allocation 0 B in physics tick; serializer allocation budget 별도 측정.
- host fixed physics time 초기 목표 median <4ms, P95 <8ms on target minimum spec.
- per-player bandwidth 초기 목표 40~80KB/s 이하; snapshot precision과 player count로 측정해 기록.
- host disconnect cleanup 후 joint/registry/callback leak 0.
- protocol/version mismatch가 명시적으로 거절됨.

[OUTPUT]
1. repository에서 발견한 network/Steam stack과 정확한 버전.
2. 구현한 domain/adapter 파일 목록.
3. command/snapshot bit budget 표.
4. authority matrix.
5. latency/loss 테스트 결과.
6. bandwidth와 host physics profiler 결과.
7. SDK가 없어서 구현하지 않은 adapter가 있다면 가짜 API 없이 정확히 명시.
8. v1 제한: host migration 없음, rollback 없음.
```

---

## 각 Step 사이의 승격 규칙

다음 Step으로 넘어가기 전에 반드시 확인한다.

```text
Compile
  ↓
EditMode tests
  ↓
PlayMode deterministic scenario
  ↓
Profiler/GC 확인
  ↓
PhysicsSafetyMonitor hard failure 0
  ↓
변경 profile과 prefab commit
  ↓
다음 Step
```

한 Step에서 물리 문제를 solver iteration 증가만으로 가린 상태라면 승격하지 않는다. 리그/anchor/질량/제약 구조를 먼저 수정한다.
