# 01. 시스템 아키텍처 및 인터페이스 설계도

## 0. 문서 목적과 기준선

이 문서는 Unity의 GameObject 기반 3D PhysX를 사용해 다음 기능을 서로 느슨하게 결합하는 설계도다.

- 애니메이션 포즈를 추종하는 Active Ragdoll
- 좌우 손이 독립적으로 작동하는 물리 그립
- 호스 수압, 분사, 반동, 선택적 호스 체인
- 물/소화액에 따른 표면 젖음과 마찰 변화
- Steam 로비 및 전송 계층과 분리된 서버 권위 멀티플레이

기준선:

- Unity 6.x, Built-in 3D Physics(PhysX), GameObject/MonoBehaviour
- 1 Unity unit = 1 meter
- 2~4인 협동
- 물리 시뮬레이션 60 Hz
- Listen server/host-authoritative 1차 출시
- Steam Lobby + 현대 Steam Networking API를 전송 계층 어댑터 뒤에 격리
- 클라이언트 예측형 완전 롤백은 범위에서 제외
- v1 호스트 마이그레이션은 제외하고, 호스트 이탈 시 로비로 복귀

이 문서의 숫자는 엔진의 “정답”이 아니라 **안전한 시작 프로필**이다. 프로젝트의 캐릭터 체형, 질량, 타깃 하드웨어와 실제 프로파일링 결과로 조정한다.

---

## 1. 핵심 아키텍처 결정(ADR)

### ADR-001 — 애니메이션 타깃 리그는 물리 조인트의 상대 바디가 아니다

숨겨진 `TargetRig`는 Animator가 계산한 목표 포즈를 제공하는 **읽기 전용 포즈 소스**다. 물리 리그의 각 뼈를 별도 kinematic Rigidbody 타깃에 조인트로 연결하지 않는다.

물리 조인트는 오직 물리 리그의 부모/자식 dynamic Rigidbody 사이에만 존재한다. `ActiveRagdollPoseDriver`가 `ConfigurableJoint.targetRotation`과 drive를 갱신해 타깃 포즈를 추종한다.

이 결정으로 다음을 피한다.

- 물리 바디 수와 제약식 수의 불필요한 2배 증가
- kinematic 타깃과 dynamic 리그 사이의 충돌/관통
- 프레임 순서에 따른 타깃 바디 텔레포트
- 지나치게 강한 폐쇄 제약 구조

### ADR-002 — 모든 게임플레이 물리는 서버/호스트 권위다

서버만 다음 작업을 수행한다.

- ragdoll force/torque 적용
- grip joint 생성·해제
- 수압과 반동 계산
- 분사 충돌 판정
- 젖음과 마찰 상태 변경
- 물리 기반 피해/구조 판정

클라이언트는 입력 명령을 전송하고, 서버 스냅샷을 보간해 표시한다. 로컬 입력 반응성을 위해 카메라, 조준선, Animator 타깃 포즈 등 **비권위 표현만** 즉시 갱신할 수 있다.

### ADR-003 — 양손 그립은 “주 제약 + 순응형 보조 제약”이다

같은 물체 또는 정적 월드에 두 손이 동시에 연결되면 캐릭터 골격까지 포함한 폐쇄 루프가 생긴다. 두 손 모두 완전 고정 6-DoF 조인트를 사용하지 않는다.

- 첫 번째 손: Primary grip. 위치를 강하게 유지하되 각도는 Free 또는 제한.
- 두 번째 손: Secondary grip. 작은 선형 허용 오차와 유한한 spring/damper를 사용하고 각도는 Free.
- 어느 손이 먼저 잡았는지 `DualGripCoordinator`가 결정한다.
- 첫 손이 풀리면 보조 손을 다음 물리 틱에 primary로 승격한다.

### ADR-004 — 물 분사 게임플레이와 VFX를 분리한다

Particle System 충돌은 시각 효과 전용이다. 실제 젖음, 밀기, 소화, 피해는 고정 물리 틱에서 ray/sphere/capsule cast를 사용해 판정한다.

이로써 서버와 클라이언트의 파티클 시뮬레이션 차이가 게임 결과에 영향을 주지 않는다.

### ADR-005 — 동적 마찰은 단계적으로 확장한다

1차 구현:

- collider 단위의 wetness
- 미리 만든 Dry/Damp/Wet/Agent PhysicsMaterial 간 교체
- 큰 바닥은 1~2 m 타일 collider로 분할

2차 확장:

- 표면 wetness grid
- 접촉점 위치에 따라 마찰을 바꾸는 contact modification

contact modification은 멀티스레드 콜백과 데이터 동기화가 필요하므로 MVP와 분리한다.

### ADR-006 — 네트워크 프레임워크와 Steam SDK 타입은 도메인 코드에 노출하지 않는다

`FireCoop.Networking`과 `FireCoop.Steam` 어댑터만 구체 SDK 타입을 참조한다. Ragdoll, Grip, Hose, Surface 모듈은 `IPhysicsAuthority`, `INetworkPhysicsBridge`, 안정 ID 및 불변 DTO만 본다.

---

## 2. 패키지/Assembly Definition 구조

```text
FireCoop.Core
    ↑
FireCoop.Physics
    ↑                ↑                 ↑
FireCoop.Ragdoll   FireCoop.Interaction   FireCoop.Surface
                         ↑
                    FireCoop.Hose

FireCoop.Networking ──> Core + 각 기능의 공개 Facade/DTO
FireCoop.Steam      ──> Networking contracts + Steam SDK
FireCoop.Presentation ──> 읽기 전용 Facade/Event
FireCoop.Editor     ──> Authoring/Validator 전용
FireCoop.Tests      ──> 모든 테스트 대상 assembly
```

### Assembly별 책임

| Assembly | 책임 | 금지 |
|---|---|---|
| `FireCoop.Core` | ID, enum, 불변 명령/스냅샷 DTO, 공통 인터페이스 | MonoBehaviour 기능 구현, Steam/NGO 직접 참조 |
| `FireCoop.Physics` | 고정 틱 조정, authority gate, force queue, 안전 모니터 | 입력 API 직접 읽기, 게임 규칙 소유 |
| `FireCoop.Ragdoll` | 리그 authoring/runtime, pose drive, 균형, 물리 이동 | grip/hose/surface concrete class 참조 |
| `FireCoop.Interaction` | 그립 탐색, 상태기계, joint adapter, stamina | 특정 호스/소방 도구 concrete class 참조 |
| `FireCoop.Hose` | 수압, nozzle 반동, gameplay cast, 선택적 체인 | 파티클 충돌을 authoritative 판정으로 사용 |
| `FireCoop.Surface` | wetness, friction strategy, material state | 호스 concrete class 참조 |
| `FireCoop.Networking` | 명령/스냅샷, authority, proxy interpolation | feature 내부 구현 상세 수정 |
| `FireCoop.Steam` | lobby와 transport adapter | 물리 코드 및 gameplay rule |
| `FireCoop.Presentation` | Animator target, camera, VFX, audio, HUD | Rigidbody/Joint에 게임플레이 force 적용 |
| `FireCoop.Editor` | rig 생성 보조, validator, test scene utility | 빌드 포함 런타임 기능 |
| `FireCoop.Tests` | EditMode/PlayMode/네트워크 시나리오 | 테스트를 위한 production 코드 우회 |

---

## 3. 런타임 오브젝트 구조

```text
PhysicsWorldRoot
├─ PhysicsTickCoordinator
├─ PhysicsAuthorityProvider
├─ PhysicsDiagnosticsHub
└─ NetworkPhysicsWorldBridge

FirefighterCharacterRoot            // 캐릭터당 네트워크 identity 1개
├─ CharacterPhysicsFacade
├─ CharacterInputBuffer             // Update에서 입력만 버퍼링
├─ RagdollRigRuntime
├─ ActiveRagdollPoseDriver
├─ RagdollBalanceController
├─ RagdollLocomotionController
├─ DualGripCoordinator
├─ LeftHandGripController
├─ RightHandGripController
├─ TargetRig                        // Animator, no Collider, no physical joint
│  └─ Target bones
├─ PhysicsRig
│  ├─ Pelvis                        // Rigidbody + primitive Collider
│  ├─ Spine                         // Rigidbody + ConfigurableJoint
│  ├─ Chest
│  ├─ Head
│  ├─ Left/Right UpperArm
│  ├─ Left/Right Forearm
│  ├─ Left/Right Hand
│  ├─ Left/Right UpperLeg
│  ├─ Left/Right LowerLeg
│  └─ Left/Right Foot
└─ RenderRig                        // 선택: PhysicsRig 포즈를 표시용 skeleton에 복사

HoseRoot
├─ HosePressureController
├─ FluidJetGameplayCaster
├─ HoseNozzle                       // dynamic Rigidbody
│  ├─ HoseNozzleRecoil
│  └─ GrippableBody
└─ HoseChainController              // 선택: 4~8개 physics segment
```

`TargetRig`와 `PhysicsRig`의 Transform 계층을 직접 부모/자식으로 섞지 않는다. 두 리그는 동일한 character root 아래의 형제 계층으로 둔다.

---

## 4. 공통 계약과 데이터 타입

다음 코드는 구현이 아니라 에이전트가 따라야 할 최소 계약 형태다.

```csharp
namespace FireCoop.Core.Physics
{
    public readonly struct PhysicsTickContext
    {
        public readonly uint Tick;
        public readonly float DeltaTime;
        public readonly bool HasSimulationAuthority;

        public PhysicsTickContext(uint tick, float deltaTime, bool hasSimulationAuthority)
        {
            Tick = tick;
            DeltaTime = deltaTime;
            HasSimulationAuthority = hasSimulationAuthority;
        }
    }

    public interface IPhysicsTickable
    {
        int TickOrder { get; }
        void PhysicsTick(in PhysicsTickContext context);
    }

    public interface IPhysicsAuthority
    {
        bool HasSimulationAuthority { get; }
        uint SimulationTick { get; }
    }

    public interface IExternalForceReceiver
    {
        bool TryQueueForce(in PhysicsForceRequest request);
    }

    public interface IPhysicsDiagnosticsSink
    {
        void Report(in PhysicsDiagnosticSample sample);
    }
}
```

`PhysicsForceRequest`는 최소한 다음 정보를 가진 불변 struct로 만든다.

- 대상 stable body ID
- force 또는 impulse 벡터
- 선택적 world-space application point
- `ForceMode`
- source ID와 category
- 요청당 허용 최대 크기
- 생성 tick
- authority 검증용 owner/source 정보

### Ragdoll 계약

```csharp
public interface IRagdollPoseSource
{
    int BoneCount { get; }
    bool TryGetLocalRotation(int boneIndex, out Quaternion localRotation);
}

public interface IRagdollController : IExternalForceReceiver
{
    RagdollMode Mode { get; }
    Rigidbody RootBody { get; }
    RagdollTelemetry Telemetry { get; }

    void SetPoseSource(IRagdollPoseSource poseSource);
    void SetGlobalMuscleWeight(float weight01);
    void SetBoneMuscleWeight(int boneIndex, float weight01);
    void RequestMode(RagdollMode mode);
    bool RequestTeleport(in RagdollTeleportRequest request);
}
```

권장 `RagdollMode`:

```text
Disabled
SpawnKinematic
Active
Limp
Recovering
RemoteProxy
```

### Grip 계약

```csharp
public interface IGrippable
{
    ulong StableId { get; }
    GripPolicy Policy { get; }

    bool TryGetGripCandidate(in GripQuery query, out GripCandidate candidate);
    void NotifyGripEvent(in GripEvent gripEvent);
}

public interface IGripController
{
    HandSide Hand { get; }
    GripState State { get; }
    GripTelemetry Telemetry { get; }

    void SetIntent(in GripIntent intent);
    void ForceRelease(GripReleaseReason reason);
}
```

`GripCandidate`가 제공할 정보:

- target stable ID
- nullable `Rigidbody` 연결 대상; null이면 static world
- world hit point와 normal
- target local anchor
- 허용 grip 방향/태그
- 우선순위
- 최대 유지 force/torque 배율
- 네트워크 검증에 사용할 collider 또는 sub-target ID

권장 `GripState`:

```text
Idle
Seeking
LatchedPrimary
LatchedSecondary
Releasing
Cooldown
```

### Hose와 fluid 계약

```csharp
public interface IHosePressureSource
{
    float CurrentPressure01 { get; }
    float TargetPressure01 { get; }
    void SetTargetPressure(float pressure01);
}

public interface IHoseNozzle
{
    ulong StableId { get; }
    Rigidbody NozzleBody { get; }
    Transform Outlet { get; }
    float CurrentPressure01 { get; }
}

public interface IFluidEmitter
{
    void EmitGameplayFluid(in PhysicsTickContext context);
}

public interface IFluidReceiver
{
    void ReceiveFluid(in FluidContact contact);
}
```

`FluidContact`:

- server tick
- fluid type
- normalized dose
- world point와 normal
- impulse/pressure scalar
- emitter stable ID
- receiver stable ID

### Surface 계약

```csharp
public interface IInteractableSurface : IFluidReceiver
{
    ulong StableId { get; }
    float Wetness01 { get; }
    SurfaceState State { get; }
}

public interface ISurfaceFrictionStrategy
{
    void Initialize(Collider collider, SurfaceProfile profile);
    void ApplyState(SurfaceState state, float wetness01);
    void RestoreOriginal();
}
```

권장 `SurfaceState`:

```text
Dry
Damp
Wet
Saturated
```

### Network 계약

```csharp
public interface INetworkPhysicsBridge
{
    bool HasSimulationAuthority { get; }
    uint ServerTick { get; }

    void SubmitCharacterCommand(in CharacterPhysicsCommand command);
    void PublishCharacterSnapshot(in RagdollSnapshot snapshot);
    bool TryDequeueAuthoritativeCommand(ulong characterId, out CharacterPhysicsCommand command);
}

public interface ISessionService
{
    bool IsHost { get; }
    void CreateLobby(in LobbyCreateRequest request);
    void JoinLobby(ulong lobbyId);
    void LeaveLobby(SessionLeaveReason reason);
}
```

기능 모듈은 `INetworkPhysicsBridge`를 직접 호출하기보다 `IPhysicsAuthority`만 사용하고, `CharacterPhysicsFacade`가 네트워크 명령을 기능별 intent로 분배하는 편이 낫다.

---

## 5. 핵심 클래스와 단일 책임

### 5.1 공통 물리

| 클래스 | 단일 책임 |
|---|---|
| `PhysicsTickCoordinator` | 등록된 `IPhysicsTickable`을 안정적인 순서로 호출하고 authority 및 fixed-delta context를 전달 |
| `PhysicsAuthorityProvider` | 현재 인스턴스가 물리 시뮬레이션 권위를 갖는지 제공 |
| `CharacterInputBuffer` | `Update`에서 입력을 읽고 sequence/tick이 붙은 최신 명령으로 버퍼링 |
| `PhysicsForceQueue` | 외부 force/impulse 요청을 검증·클램프하고 고정 틱에서 적용 |
| `PhysicsSafetyMonitor` | NaN, 비정상 속도, joint anchor error, 과대 보정과 비권위 mutation 탐지 |
| `PhysicsDiagnosticsHub` | 수집된 telemetry를 HUD, 로그, 테스트 runner에 전달 |

`PhysicsTickCoordinator`는 게임플레이 계산을 직접 소유하지 않는다. 순서와 호출만 관리한다.

### 5.2 Active Ragdoll

| 클래스 | 단일 책임 |
|---|---|
| `RagdollRigAuthoring` | Inspector에서 target bone, physics bone, parent index, joint 설정을 매핑 |
| `RagdollRigRuntime` | 검증된 bone/body/joint 배열과 캐시를 런타임에 제공 |
| `RagdollBone` | 한 bone의 target/physics body/joint/profile 참조를 보관 |
| `AnimationPoseBuffer` | Animator 결과를 불변 local rotation 배열로 캡처 |
| `JointSpaceUtility` | bind pose와 joint axis basis를 캐시하고 target local rotation을 joint-space `targetRotation`으로 변환 |
| `ActiveRagdollPoseDriver` | 각 joint의 목표 회전, spring, damper, max force를 fixed tick에 설정 |
| `RagdollBalanceController` | pelvis/chest에 upright torque와 안정화 force를 적용 |
| `RagdollLocomotionController` | 이동 intent를 pelvis/feet 기반 force로 변환 |
| `RagdollTeleportService` | 모든 body를 원자적으로 안전한 위치로 이동하고 속도/포즈 캐시를 초기화 |
| `RagdollRigValidator` | scale, 질량비, collider overlap, anchor, joint axis, 누락 bone을 검증 |

핵심 규칙:

- Animator는 `PhysicsRig` bone을 직접 구동하지 않는다.
- 골격 joint는 angular drive만 사용한다.
- pelvis 위치를 `ConfigurableJoint.targetPosition`으로 월드에 고정하지 않는다.
- 이동은 body force/torque로 수행한다.
- 목표 회전 변환에 Euler angle을 사용하지 않는다.
- bind pose, parent space, joint space를 명시적으로 테스트한다.

### 5.3 Dual-Hand Grip

| 클래스 | 단일 책임 |
|---|---|
| `GripTargetScanner` | 손 anchor 주변의 후보를 NonAlloc physics query로 수집하고 결정론적으로 정렬 |
| `HandGripController` | 한 손의 grip 상태기계와 intent 소비 |
| `GripConstraintAdapter` | ConfigurableJoint 활성화, anchor 설정, primary/secondary 파라미터 적용 |
| `DualGripCoordinator` | 두 손이 같은 target을 잡을 때 primary/secondary 관계와 승격 처리 |
| `GripStrengthModel` | force/torque/error 기반 load, stamina drain/recovery, overload hysteresis 계산 |
| `CollisionIgnoreRegistry` | 잡는 동안 필요한 collider pair ignore를 reference-count 방식으로 적용/복구 |
| `GrippableBody` | 일반 Rigidbody를 `IGrippable`로 노출 |
| `GripAuthorityValidator` | 거리, line of sight, layer, stable ID, target 생존 여부를 서버에서 검증 |

`HandGripController`는 입력 시스템을 직접 읽지 않는다. 외부에서 `GripIntent`를 받는다.

### 5.4 Hose, pressure, recoil

| 클래스 | 단일 책임 |
|---|---|
| `HosePressureController` | target pressure를 rise/fall rate에 따라 current pressure로 변화 |
| `HoseNozzleRecoil` | outlet 반대 방향의 연속 force를 nozzle body의 outlet 위치에 적용 |
| `FluidJetGameplayCaster` | fixed tick에 gameplay cast를 수행하고 `IFluidReceiver`에 dose 전달 |
| `HoseNozzleGrippableAdapter` | nozzle을 일반 grip 시스템에 연결 |
| `HoseChainController` | 선택적 소수 segment chain 생성/검증/텔레메트리 |
| `FluidJetVfxPresenter` | authoritative 결과를 기반으로 파티클/라인/오디오를 표시 |
| `HoseProfile` | pressure response, max flow, recoil curve, cast 설정을 보관 |

중복 반동을 금지한다. dynamic nozzle에 `AddForceAtPosition`을 적용했다면 같은 크기의 반동을 캐릭터 pelvis에 다시 적용하지 않는다. 힘은 grip joint를 통해 캐릭터로 전달되어야 한다.

### 5.5 Wet surface와 friction

| 클래스 | 단일 책임 |
|---|---|
| `SurfaceWetnessModel` | dose 누적, clamp, 증발/배수, 상태 전이와 hysteresis 계산 |
| `WettableSurface` | collider와 wetness model을 묶고 `IFluidReceiver` 구현 |
| `DiscreteMaterialFrictionStrategy` | pre-authored PhysicsMaterial을 상태에 따라 `sharedMaterial`로 교체 |
| `SurfaceMaterialSet` | Dry/Damp/Wet/Saturated 자산 참조 |
| `ContactModifyFrictionStrategy` | 선택적 v2: contact 위치와 wetness grid로 마찰 수정 |
| `SurfaceWetnessReplicator` | 서버의 wetness state/delta를 네트워크로 복제 |
| `SurfaceRigValidator` | material 누락, 큰 단일 collider, 잘못된 combine mode를 검증 |

### 5.6 Networking과 Steam

| 클래스 | 단일 책임 |
|---|---|
| `CharacterPhysicsCommand` | 이동, 시점, 점프, 좌/우 grip, pressure target을 담는 compact input DTO |
| `ServerPhysicsAuthority` | 명령 sequence/tick 검증, 권위 intent 적용 |
| `RagdollSnapshotSerializer` | root 상태와 bone local rotation을 양자화/직렬화 |
| `NetworkRagdollProxy` | 비권위 body를 kinematic으로 두고 snapshot을 보간 |
| `GripSnapshotReplicator` | target ID, 손 상태, anchor, stamina 전송 |
| `HoseSnapshotReplicator` | pressure, nozzle state, jet seed 전송 |
| `SurfaceStateReplicator` | 변화가 생긴 tile의 wetness 상태만 전송 |
| `SteamSessionAdapter` | lobby create/search/join/leave 및 host endpoint 전달 |
| `SteamTransportAdapter` | Steam transport API를 `INetworkTransport` 계약으로 변환 |

생산 권장 구조:

- 캐릭터당 network identity 1개
- 뼈마다 NetworkObject/NetworkTransform을 만들지 않음
- root position/rotation/velocity + 압축 bone rotation 배열을 한 snapshot으로 전송
- snapshot 15~30 Hz, 물리 60 Hz
- 렌더 proxy는 80~120 ms 정도의 보간 버퍼에서 시작해 네트워크 측정값에 맞춰 조정
- grip과 wetness는 서버의 명시적 state/event가 진실
- client collision callback을 게임 규칙에 사용하지 않음

---

## 6. 고정 틱 데이터 흐름

### Update 또는 입력 수집 단계

```text
Input System / Mouse / Gamepad
        ↓
CharacterInputBuffer
        ↓
CharacterPhysicsCommand(sequence, intendedTick)
```

이 단계는 Rigidbody, Joint, PhysicsMaterial을 변경하지 않는다.

### Authority FixedUpdate 단계

권장 `TickOrder`:

| 순서 | 기능 |
|---:|---|
| 0 | 네트워크 명령 수신, 오래된 명령 제거 |
| 10 | 입력/intent 확정 |
| 20 | 이전 Animator 평가 결과인 `AnimationPoseBuffer` 읽기 |
| 30 | ActiveRagdoll joint target/drive 갱신 |
| 40 | Balance와 locomotion force queue 생성 |
| 50 | Grip 탐색, latch/release, load/stamina |
| 60 | Hose pressure, recoil, fluid cast |
| 70 | Surface wetness 누적/감쇠, material state 변경 |
| 80 | Force queue 최종 검증 및 적용 |
| 90 | Diagnostics 샘플 |
| 100 | 다음 snapshot에 사용할 이전 완료 물리 상태 수집 |

Unity의 자동 FixedUpdate 물리를 유지할 경우 이 틱에서 설정한 force/joint 값은 뒤이어 실행되는 PhysX step에 반영된다. post-simulation 값을 정확히 같은 틱 번호로 요구한다면 나중에 manual simulation으로 이동할 수 있지만, MVP에서 먼저 도입하지 않는다.

### Animator 포즈 전달

정확한 스크립트 순서를 Animator에 의존하지 않도록 pose double buffer를 쓴다.

1. Animator가 target rig를 평가한다.
2. `AnimationPoseCapture`가 local rotations를 write buffer에 복사한다.
3. buffer swap을 원자적으로 완료한다.
4. 다음 physics tick에서 `ActiveRagdollPoseDriver`가 read buffer만 사용한다.

물리 틱 도중 target Transform을 반복 조회하지 않는다.

---

## 7. 네트워크 명령과 스냅샷

### `CharacterPhysicsCommand`

최소 필드:

```text
characterId
sequence
clientTick
moveX / moveY
lookYaw / lookPitch
jumpPressed
leftGripHeld
rightGripHeld
pressureTargetByte
optionalCandidateHintId
```

`optionalCandidateHintId`는 서버 판정을 대체하지 않는다. 서버는 손 anchor 거리, layer, line of sight, collider ID, target 생존 상태를 다시 확인한다.

### `RagdollSnapshot`

최소 필드:

```text
serverTick
characterId
ragdollMode
rootPosition
rootRotation
rootLinearVelocity
rootAngularVelocity
compressedLocalBoneRotations[]
leftGripState / targetId / anchor
rightGripState / targetId / anchor
stamina
hosePressure
flags
```

### 권위 규칙

- client가 보내는 것은 intent다.
- “이 물체를 이미 잡았다”, “표면이 젖었다”, “반동으로 이 속도가 됐다”는 client 주장을 받지 않는다.
- server가 불가능한 grip request를 거절하면 client 표현만 되돌린다.
- snapshot은 sequence/tick이 역행하면 버린다.
- 동일 stable ID가 재사용되지 않도록 session lifetime 또는 generation을 포함한다.

---

## 8. 설정 자산

### `RagdollTuningProfile`

- fixed-step 기대값
- global muscle weight
- bone별 natural frequency, damping ratio, max torque
- max linear/angular speed
- max depenetration velocity
- balance force/torque
- locomotion force
- mode별 drive multiplier
- solver iteration override

### `GripProfile`

- query radius와 max distance
- primary/secondary joint 설정
- safe force/torque
- hard break force/torque
- stamina capacity
- drain/recovery rate
- overload consecutive tick count
- release distance
- cooldown
- collision ignore policy

### `HoseProfile`

- pressure rise/fall rate
- max flow
- max recoil force
- pressure-to-recoil curve
- cast radius/range/substeps
- fluid dose
- deterministic wobble amplitude/frequency
- optional hose segment count와 joint settings

### `SurfaceProfile`

- fluid type별 absorption multiplier
- evaporation/drain rate
- Dry/Damp/Wet/Saturated thresholds와 hysteresis
- material set
- network replication threshold
- tile size 권고
- contact modification feature flag

### `NetworkPhysicsProfile`

- physics tick rate
- command send rate
- snapshot send rate
- interpolation delay
- max command age
- quantization ranges
- correction thresholds
- debug packet loss/jitter settings

ScriptableObject는 immutable tuning asset처럼 취급한다. 런타임 wetness, stamina, pressure 같은 mutable state를 asset에 저장하지 않는다.

---

## 9. 폴더 구조

```text
Assets/FireCoop/
├─ Core/
│  ├─ Runtime/Contracts/
│  ├─ Runtime/Ids/
│  └─ Runtime/Dto/
├─ Physics/
│  ├─ Runtime/Ticking/
│  ├─ Runtime/Forces/
│  └─ Runtime/Diagnostics/
├─ Ragdoll/
│  ├─ Runtime/
│  ├─ Authoring/
│  ├─ Profiles/
│  └─ Editor/
├─ Interaction/
│  ├─ Runtime/Grip/
│  └─ Profiles/
├─ Hose/
│  ├─ Runtime/
│  ├─ Profiles/
│  └─ Presentation/
├─ Surface/
│  ├─ Runtime/
│  ├─ Profiles/
│  └─ Materials/
├─ Networking/
│  ├─ Runtime/Commands/
│  ├─ Runtime/Snapshots/
│  └─ Runtime/Adapters/
├─ Steam/
│  └─ Runtime/
├─ Presentation/
└─ Tests/
   ├─ EditMode/
   ├─ PlayMode/
   └─ Scenarios/
```

---

## 10. 전역 불변 조건

코딩 에이전트는 다음을 위반하는 코드를 생성하면 안 된다.

1. dynamic Rigidbody를 `Transform.position`, `Transform.rotation`, `Translate`, `Rotate`로 이동하지 않는다.
2. physics mutation은 권위 인스턴스의 fixed tick에서만 한다.
3. Animator가 physics rig bone을 직접 덮어쓰지 않는다.
4. target rig에 gameplay collider를 두지 않는다.
5. 한 대상에 두 손을 완전 고정한 hard joint 두 개로 연결하지 않는다.
6. recoil을 nozzle과 character에 중복 적용하지 않는다.
7. authoritative fluid 판정에 particle collision을 사용하지 않는다.
8. feature module이 Steam SDK 또는 구체 네트워크 패키지를 직접 참조하지 않는다.
9. 런타임 mutable 상태를 ScriptableObject에 저장하지 않는다.
10. stable ID 없이 collider instance ID만 네트워크 상태로 전송하지 않는다.
11. null, destroyed object, NaN/Infinity, stale tick을 정상 입력으로 취급하지 않는다.
12. 정상 FixedUpdate 경로에서 managed allocation을 만들지 않는다.

---

## 11. 완료 정의

이 아키텍처 단계는 다음 조건에서 완료다.

- 모든 assembly dependency가 위 방향을 지킨다.
- feature 간 concrete class 참조가 없다.
- target rig와 physics rig가 분리되어 있다.
- world-level `PhysicsTickCoordinator`가 등록 순서를 고정한다.
- authority 없이 physics mutation을 시도하면 개발 빌드에서 명확한 오류가 난다.
- 모든 config는 ScriptableObject profile로 노출된다.
- stable ID와 tick/sequence가 모든 네트워크 명령 및 상태에 포함된다.
- 테스트 scene과 validator가 누락/잘못된 joint 구성을 빌드 전에 검출한다.
