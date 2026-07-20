# 04. 검증 및 테스트 시나리오

## 0. 검증 원칙

이 체크리스트의 목적은 “눈으로 괜찮아 보임”을 넘어서 다음 오류를 조기에 차단하는 것이다.

- joint explosion
- 지속 관통과 터널링
- closed-loop grip jitter
- 반동 중복 적용
- material instance leak
- 비권위 client 물리 mutation
- snapshot 역행과 영구 desync
- NaN/Infinity 전파
- 성능 문제를 solver iteration으로 은폐

모든 수치는 **초기 품질 gate**다. 프로젝트의 목표 감각과 최소 사양에서 baseline을 만든 뒤 조정한다. 수치를 바꾸면 이유, 이전 결과, 새 결과를 기록한다.

---

## 1. 필수 테스트 Scene

### `PHYS_00_Preflight`

포함:

- 캐릭터 bind pose pedestal
- collider/joint gizmo
- scale/mass/anchor validator UI
- self-collision pair 시각화
- PhysicsMaterial/combine mode 표
- project physics setting snapshot

목적:

- prefab 설정 오류를 runtime 전에 검출

### `PHYS_01_RagdollSandbox`

포함:

- 평지
- 5°, 10°, 15°, 25°, 35° 경사
- 0.2/0.4/0.8 m 계단
- 좁은 문
- U자 벽 끼임 구간
- 움직이는 플랫폼
- 회전 플랫폼
- 0.5/1.5/3 m 낙하대
- 5/20/50 kg box
- impulse launcher
- 낮은 천장

목적:

- active pose, 균형, 이동, 충돌, recovery 검증

### `PHYS_02_GripLab`

포함:

- static horizontal bar
- vertical wall grip point
- 5/20/50/100 kg grippable boxes
- 긴 막대와 비대칭 COM object
- 두 개가 joint로 연결된 object
- despawn/disable switch
- 좁은 공간과 문틀
- collision ignore registry HUD

목적:

- 독립 양손, primary/secondary, stamina, cleanup 검증

### `PHYS_03_HoseWetLab`

포함:

- free nozzle
- 한손/양손 grip station
- pressure 0/25/50/75/100% buttons
- wall, dynamic target, receiver dummy
- optional hose chain obstacle course
- 1~2 m wettable floor tile grid
- dry/wet friction ramps
- material instance counter
- VFX enable/disable switch

목적:

- pressure, recoil, cast, wetness, friction, VFX 분리 검증

### `NET_04_CoopSoak`

포함:

- 4 player spawn
- 4 hoses
- 30 dynamic props
- 200 wet tiles
- fire/fluid receiver dummies
- latency/loss/jitter simulator
- join/leave/despawn controls
- bandwidth/authority/snapshot HUD
- headless host run option

목적:

- 서버 권위, 보간, late join, disconnect, 장시간 안정성 검증

---

## 2. 공통 계측

모든 개발/QA 빌드에서 다음 값을 character/hand/nozzle/surface별로 볼 수 있어야 한다.

### Ragdoll

- `serverTick`
- authority flag
- ragdoll mode
- pelvis position/rotation
- max body linear speed
- max body angular speed
- bone별 target angular error
- joint별 anchor world error
- current force/torque
- solver iteration profile
- recovery/teleport count

### Grip

- left/right state
- target stable ID
- primary/secondary role
- anchor error
- filtered force/torque
- load01
- stamina
- overload consecutive ticks
- collision ignore pair count
- last release reason

### Hose

- connection state
- target/current pressure
- flow
- recoil vector/magnitude/application point
- deterministic wobble seed/tick
- cast hit count
- receiver count
- dose
- chain max anchor error

### Surface

- surface/tile stable ID
- wetness
- state
- current shared material ID
- material assignment count
- dose accumulator
- last authority mutation tick
- replication dirty flag

### Network

- local/client/server tick
- command sequence/age
- dropped/rejected commands
- snapshot age
- interpolation buffer depth
- correction distance/angle
- bytes per second
- RTT/jitter/loss
- authority violation count

### Performance

- physics fixed-step CPU time
- scripts fixed-step CPU time
- GC alloc per fixed tick
- active body/joint/contact count
- snapshot serialize/deserialize time
- material instance count
- registered collider-receiver cache size

---

## 3. 전역 사전 점검

### Project Settings

- [ ] Fixed Timestep이 0.0166667 s인지 확인한다.
- [ ] Maximum Allowed Timestep이 약 0.0667 s인지 확인한다.
- [ ] Simulation Mode가 Fixed Update인지 확인한다.
- [ ] Solver Type이 TGS인지 확인한다.
- [ ] Friction Type이 Patch인지 확인한다.
- [ ] global solver iterations가 승인된 profile과 일치한다.
- [ ] Auto Sync Transforms가 Off다.
- [ ] Reuse Collision Callbacks가 On이다.
- [ ] Contact Offset이 승인된 값이며 0에 지나치게 가깝지 않다.
- [ ] Layer Collision Matrix가 문서와 일치한다.
- [ ] AnimationTarget/WaterVFX layer가 gameplay collision을 하지 않는다.

### Character prefab

- [ ] 모든 physics Transform scale이 `(1,1,1)`이다.
- [ ] non-uniform scale은 render hierarchy에만 있다.
- [ ] dynamic ragdoll에 concave MeshCollider가 없다.
- [ ] bind pose에서 adjacent collider가 눈에 띄게 겹치지 않는다.
- [ ] 각 ConfigurableJoint의 connectedBody가 올바른 parent다.
- [ ] anchor와 connectedAnchor가 bind pose에서 동일 world point다.
- [ ] joint axis와 secondary axis가 유효하고 직교한다.
- [ ] 움직이지 않는 angular axis는 Locked다.
- [ ] 움직이는 angular limit이 0이 아닌 1~4° tiny range가 아니다.
- [ ] connected body collision이 꺼져 있다.
- [ ] slerp drive maximumForce가 finite다.
- [ ] adjacent mass ratio >4 warning을 검토했다.
- [ ] adjacent mass ratio >8 error가 없다.
- [ ] target rig에 collider/joint가 없다.
- [ ] Animator가 physics rig를 직접 구동하지 않는다.
- [ ] 동일 avatar self-collision ignore 정책이 적용됐다.
- [ ] 다른 player body와의 collision은 유지된다.

### Runtime invariant

- [ ] dynamic Rigidbody Transform write detector가 활성화돼 있다.
- [ ] authority false mutation detector가 활성화돼 있다.
- [ ] NaN/Infinity hard failure가 활성화돼 있다.
- [ ] material instance count baseline을 저장했다.
- [ ] test seed와 tuning profile version이 로그에 남는다.

---

# 4. Step 1 검증 — Active Ragdoll

## 4.1 EditMode

### Joint-space quaternion

- [ ] bind local rotation을 넣으면 drive error가 identity-equivalent다.
- [ ] target +30° X가 의도한 joint 축으로 회전한다.
- [ ] target +30° Y/Z도 동일하다.
- [ ] parent Transform을 90° 회전해도 결과가 유지된다.
- [ ] joint axis가 world cardinal axis와 다를 때도 맞다.
- [ ] axis/secondaryAxis가 잘못되면 initialization이 실패한다.
- [ ] zero quaternion, NaN quaternion이 force로 전달되지 않는다.
- [ ] Euler conversion이 코드 경로에 없다.

### Validator

- [ ] null target/body/joint를 검출한다.
- [ ] duplicated Rigidbody/Joint를 검출한다.
- [ ] parent cycle을 검출한다.
- [ ] non-uniform scale을 검출한다.
- [ ] tiny limit을 검출한다.
- [ ] mass ratio warning/error를 검출한다.
- [ ] concave dynamic mesh를 검출한다.
- [ ] target rig collider를 검출한다.

### State/force

- [ ] Active → Limp → Recovering → Active 전이가 유효하다.
- [ ] Recovering drive가 지정 시간 동안 점진적으로 증가한다.
- [ ] non-authority force request가 거절된다.
- [ ] 동일 source/tick impulse dedup가 작동한다.
- [ ] continuous force에 deltaTime 이중 곱셈이 없다.
- [ ] magnitude cap이 작동한다.

---

## 4.2 공중 낙하와 자세

### 공중 자유 상태

- [ ] 캐릭터를 1.5 m 공중에 띄워 target pose를 neutral로 둔다.
- [ ] 다리가 자연스럽게 중력에 반응하며 완전 rigid statue처럼 보이지 않는다.
- [ ] 팔/다리가 과도하게 떨거나 축을 중심으로 무한 회전하지 않는다.
- [ ] pelvis와 torso가 분리되어 늘어나지 않는다.
- [ ] 손/발이 몸 collider에 지속적으로 박혀 떨지 않는다.
- [ ] 바닥 접촉 직전 손/머리/발이 터널링하지 않는다.
- [ ] 착지 후 projection snap이 눈에 띄게 반복되지 않는다.

### 낙하 높이

각 높이를 upright, side, upside-down 초기 자세로 20회 반복한다.

| 높이 | 검사 |
|---:|---|
| 0.5 m | 정상 접촉, joint stretch 없음 |
| 1.5 m | 순간 충격 후 회복, NaN 없음 |
| 3.0 m | severe impact에서도 body 분리/폭발 없음 |

- [ ] 매 반복 후 body/joint count가 동일하다.
- [ ] max anchor error가 허용 gate 안이다.
- [ ] 과대 속도 cap을 반복적으로 치지 않는다.
- [ ] recovery가 필요한 경우 횟수와 이유가 기록된다.

초기 gate:

```text
정상 상태 anchor error P95 < 0.03 m
정상 상태 max < 0.08 m
severe 순간 >0.15 m가 3 tick 넘게 지속되지 않음
normal profile pose error P95 < 15°
NaN/Infinity = 0
```

---

## 4.3 Pose 추종

- [ ] idle pose를 30초 유지한다.
- [ ] target arm을 천천히 0→90° 올린다.
- [ ] target knee를 굽혔다 편다.
- [ ] torso twist를 좌우 반복한다.
- [ ] target animation을 0.5×/1×/1.5× 속도로 재생한다.
- [ ] initial character yaw 0/90/180/270°에서 동일하게 작동한다.
- [ ] moving platform 위에서도 target rotation 변환이 깨지지 않는다.
- [ ] bind pose가 다른 skin variant에서 bone mapping hash가 다르면 명시적 검증이 난다.

눈으로 확인할 항목:

- [ ] 회전 방향이 반대인 bone이 없다.
- [ ] 180° 근처에서 quaternion flip/jitter가 없다.
- [ ] parent rotation이 자식 target에 두 번 적용되지 않는다.
- [ ] spring을 높이지 않아도 기본 포즈를 합리적으로 추종한다.
- [ ] collision 중 target을 억지로 뚫고 가지 않는다.

---

## 4.4 균형과 이동

- [ ] 평지에서 30초 동안 서 있다.
- [ ] 좌/우/전/후 이동 intent에 pelvis가 force로 움직인다.
- [ ] 이동 중 dynamic body Transform write가 없다.
- [ ] 급정지 시 발이 바닥을 뚫지 않는다.
- [ ] 공중 제어가 ground보다 약하다.
- [ ] 5°, 10°, 15° 경사에서 profile이 의도한 수준으로 균형을 유지한다.
- [ ] 25°, 35° 경사에서는 자연스럽게 미끄러지거나 넘어진다.
- [ ] 0.2/0.4/0.8 m 계단을 오르다 실패해도 폭발하지 않는다.
- [ ] 회전 플랫폼에서 과도한 보정 torque가 없다.
- [ ] moving platform velocity를 고려하지 않아 생기는 지속 미끄럼이 telemetry로 드러난다.

---

## 4.5 충돌·끼임·회복

- [ ] 5 kg box가 torso를 충돌한다.
- [ ] 20 kg box가 측면에서 충돌한다.
- [ ] 50 kg box에 눌린다.
- [ ] 문틀에 어깨가 걸린다.
- [ ] 바닥과 낮은 천장 사이에 눌린다.
- [ ] U자 벽에 pelvis/limb가 끼인다.
- [ ] 움직이는 문과 벽 사이에 잠시 갇힌다.
- [ ] 각 시나리오에서 drive가 무한 힘으로 벽을 뚫으려 하지 않는다.
- [ ] impossible constraint에서 joint explosion 없이 limp/recovery로 전환 가능하다.
- [ ] recovery가 개별 bone teleport를 하지 않는다.
- [ ] recovery 후 target/physics pose가 재동기화된다.
- [ ] collider가 영구 disabled로 남지 않는다.

실패 시 우선 조사 순서:

```text
초기 overlap → anchor/axis → tiny limit → mass ratio
→ hard closed loop → spring/max force → timestep/CCD
→ solver iteration → projection
```

---

## 4.6 Step 1 통과 기준

- [ ] EditMode 전체 통과.
- [ ] PlayMode 전체 통과.
- [ ] 5분 반복에서 NaN/Infinity 0.
- [ ] steady-state FixedUpdate GC 0 B.
- [ ] dynamic Transform write 0.
- [ ] non-authority mutation 0.
- [ ] body/joint/component count 증가 0.
- [ ] profile과 test seed가 결과물에 기록됨.
- [ ] solver iteration을 올린 변경은 그 전 리그 문제 조사 기록이 있음.

---

# 5. Step 2 검증 — Dual-Hand Grip

## 5.1 독립 입력

- [ ] 왼손 held intent만 보내면 왼손만 Seeking/Latch한다.
- [ ] 오른손 held intent만 보내면 오른손만 Seeking/Latch한다.
- [ ] 양쪽 intent를 서로 다른 frame/tick에 눌러도 정상이다.
- [ ] pressed edge가 packet 중복처럼 반복되어도 joint가 중복 생성되지 않는다.
- [ ] held 중 scan/latch를 매 tick 다시 실행하지 않는다.
- [ ] release는 idempotent하다.
- [ ] cooldown 중 즉시 relatch가 되지 않는다.
- [ ] Input System을 grip module이 직접 읽지 않는다.

## 5.2 후보 선택

같은 반경에 우선순위와 거리만 다른 target을 배치한다.

- [ ] gameplay priority가 높은 target이 먼저다.
- [ ] 같은 priority면 더 가까운 target이다.
- [ ] 같은 거리면 aim alignment가 우선이다.
- [ ] 여전히 같으면 stable ID로 결정된다.
- [ ] physics query 반환 순서를 섞어도 결과가 같다.
- [ ] 같은 object의 복수 collider가 하나의 candidate로 축약된다.
- [ ] query buffer overflow 시 조용히 누락하지 않고 diagnostic이 난다.
- [ ] layer/trigger/LOS 정책이 작동한다.
- [ ] client candidate hint와 서버 재검증 결과가 다르면 서버 결과가 우선이다.

## 5.3 한손 grip

각 손으로 다음을 반복한다.

| 대상 | 검사 |
|---|---|
| static bar | connectedBody null world anchor |
| 5 kg box | 자연스러운 추종 |
| 20 kg box | load 증가 |
| 50 kg box | stamina drain/overload 정책 |
| 비대칭 COM 도구 | torque telemetry |
| kinematic target | policy에 따른 허용/거절 |

- [ ] latch 순간 object가 순간이동하지 않는다.
- [ ] anchor가 hit point와 일치한다.
- [ ] angular motion이 기본 Free/제한으로 자연스럽다.
- [ ] 손과 target 충돌 ignore가 필요한 동안만 유지된다.
- [ ] release 순간 폭발적인 collision pop이 없다.
- [ ] target mass가 크다고 infinite force가 사용되지 않는다.
- [ ] overload가 지정 consecutive tick 뒤 release된다.

## 5.4 같은 target 양손

- [ ] 첫 손은 Primary다.
- [ ] 두 번째 손은 Secondary다.
- [ ] hard Primary가 두 개 생기지 않는다.
- [ ] Secondary angular motion이 Free다.
- [ ] Secondary linear compliance가 telemetry로 보인다.
- [ ] 양손으로 5/20/50 kg box를 들어도 고주파 jitter가 지속되지 않는다.
- [ ] static bar를 두 손으로 잡아도 skeleton closed-loop explosion이 없다.
- [ ] Primary를 놓으면 다음 fixed tick에 Secondary가 Primary로 승격한다.
- [ ] role 승격 중 한 틱에 두 joint를 중복 재설정하지 않는다.
- [ ] 두 손을 동시에 놓아도 cleanup이 한 번씩만 일어난다.

초기 gate:

```text
20 kg 양손 grip anchor error P95 < 0.05 m
severe collision >0.15 m가 3 tick 넘게 지속되지 않음
hard Primary count <= 1 per target/constraint group
```

## 5.5 서로 다른 target 양손

- [ ] 왼손 5 kg box, 오른손 static bar.
- [ ] 양손이 서로 다른 20 kg box.
- [ ] 두 object가 별도 joint로 서로 연결돼 있을 때 closed-loop risk를 감지한다.
- [ ] risk policy에 따라 한 손이 Secondary로 강등되거나 latch가 거절된다.
- [ ] 한 target despawn이 다른 손 grip을 불필요하게 해제하지 않는다.
- [ ] collision ignore count가 손별 reference로 유지된다.

## 5.6 Stamina와 release

- [ ] safe load 아래에서는 stamina가 유지 또는 회복된다.
- [ ] safe load 위에서는 drain된다.
- [ ] hard overload spike 1 tick만으로는 설정에 따라 즉시 해제되지 않는다.
- [ ] hard overload가 3~5 tick 지속되면 해제된다.
- [ ] stamina 0에서 명확한 release reason이 기록된다.
- [ ] release 후 cooldown/hysteresis가 chatter를 막는다.
- [ ] target distance 초과에서 안전 release.
- [ ] authority loss에서 안전 release.
- [ ] non-finite currentForce/currentTorque에서 안전 release.
- [ ] target disable/destroy에서 안전 release.
- [ ] character disable/despawn에서 안전 release.

## 5.7 Collision ignore registry

- [ ] 첫 손 latch: pair count 0→1.
- [ ] 두 번째 손이 같은 pair를 요구하면 count 증가.
- [ ] 한 손 release 후 ignore가 유지된다.
- [ ] 마지막 손 release 후 ignore가 복구된다.
- [ ] target destroy 후 stale key가 없다.
- [ ] scene reload 후 registry가 비어 있다.
- [ ] 1000회 latch/release 후 pair count와 memory가 baseline이다.

## 5.8 Step 2 통과 기준

- [ ] dangling connectedBody 0.
- [ ] hard dual joint 0.
- [ ] release 후 1 fixed tick 이내 Free/disconnected.
- [ ] collision ignore leak 0.
- [ ] grip component/joint count 증가 0.
- [ ] steady-state GC 0 B.
- [ ] non-authority mutation 0.
- [ ] 10분 반복 grab/release에서 NaN/Infinity 0.

---

# 6. Step 3 검증 — Hose, Pressure, Recoil

## 6.1 Pressure

- [ ] input 0에서 current pressure 0.
- [ ] 0→1 입력에서 rise rate에 따라 단조 증가한다.
- [ ] 1→0 입력에서 fall rate에 따라 단조 감소한다.
- [ ] rise와 fall이 profile 값과 일치한다.
- [ ] 0.25/0.5/0.75 target에서 정상 정착한다.
- [ ] input timeout에서 target이 0으로 간다.
- [ ] supply disconnect에서 pressure가 0으로 감쇠한다.
- [ ] NaN/+Infinity/-Infinity input이 거절된다.
- [ ] pressure event가 매 tick 불필요하게 발생하지 않는다.

## 6.2 Recoil 방향과 크기

- [ ] pressure 0에서 recoil 0.
- [ ] outlet.forward와 recoil 방향의 dot product가 `<= -0.95`.
- [ ] recoil magnitude가 curve와 max recoil을 넘지 않는다.
- [ ] ForceMode.Force에 fixedDeltaTime을 이중 곱하지 않는다.
- [ ] application point가 outlet 위치다.
- [ ] outlet이 COM에서 벗어나면 자연스러운 torque가 생긴다.
- [ ] recoil source ID가 force queue에서 중복되지 않는다.
- [ ] nozzle에 force를 적용한 뒤 pelvis에 같은 force를 직접 적용하지 않는다.

### 자유 nozzle 비교

- [ ] nozzle을 바닥 또는 공중에 놓고 pressure 100%.
- [ ] jet 반대 방향으로 움직인다.
- [ ] character가 잡지 않았는데 character body가 움직이지 않는다.
- [ ] one-hand/two-hand test와 같은 recoil magnitude다.
- [ ] 안정성 차이는 grip constraint에서 발생한다.

### 한손/양손 비교

- [ ] 한손에서 더 큰 손 anchor error 또는 stamina load가 측정된다.
- [ ] 양손에서 Secondary compliance가 작동한다.
- [ ] 양손이라고 recoil을 코드에서 임의 절반으로 줄이지 않는다.
- [ ] max pressure에서 hard closed-loop jitter가 없다.
- [ ] stamina가 떨어지면 자연스럽게 release된다.

## 6.3 Deterministic wobble

- [ ] 동일 serverTick/nozzleID/seed는 동일 결과.
- [ ] seed가 다르면 결과가 달라진다.
- [ ] 전역 UnityEngine.Random 상태를 변경하지 않는다.
- [ ] wobble이 max recoil cap 안에 포함된다.
- [ ] white-noise 형태의 한 틱 방향 점프가 없다.
- [ ] remote client가 같은 seed/tick으로 표현을 재현하거나 snapshot으로 보간한다.

## 6.4 Gameplay cast와 VFX 분리

- [ ] wall receiver에 dose가 도착한다.
- [ ] dynamic receiver에 dose가 도착한다.
- [ ] 여러 collider를 가진 한 receiver가 중복 full dose를 받지 않는다.
- [ ] hit order가 distance/stable ID 기준으로 안정적이다.
- [ ] cast buffer overflow가 diagnostic으로 보인다.
- [ ] VFX를 disable해도 gameplay dose가 동일하다.
- [ ] Particle System collision module을 disable해도 gameplay가 동일하다.
- [ ] headless mode에서도 gameplay cast가 작동한다.
- [ ] receiver가 dispatch 중 disable/despawn돼도 예외가 없다.
- [ ] optional physical hit impulse가 force queue를 통해 적용된다.
- [ ] non-authority client는 dose를 authoritative receiver에 적용하지 않는다.

## 6.5 Optional hose chain

- [ ] 4/6/8 segment profile이 생성된다.
- [ ] profile max보다 많으면 initialization 실패.
- [ ] 인접 segment collision이 꺼져 있다.
- [ ] 필요 시 2-hop collision이 꺼져 있다.
- [ ] segment 질량비가 허용 범위다.
- [ ] door threshold를 통과한다.
- [ ] 모서리에 감겼다가 풀린다.
- [ ] 계단을 끌고 간다.
- [ ] max pressure 중 chain anchor error가 gate 안이다.
- [ ] segment가 self-collision으로 폭발하지 않는다.
- [ ] visual spline이 physics segment와 분리돼 있다.
- [ ] remote client가 full chain dynamic simulation을 중복하지 않는다.

## 6.6 장시간

- [ ] nozzle 1개 100% pressure 10분.
- [ ] nozzle 4개 100% pressure 10분.
- [ ] grip/release와 pressure on/off를 반복.
- [ ] cast receiver를 spawn/despawn 반복.
- [ ] force queue size가 계속 증가하지 않는다.
- [ ] collider-receiver cache가 stale entry를 정리한다.
- [ ] NaN/Infinity 0.
- [ ] steady-state GC 0 B.
- [ ] fixed-step CPU가 baseline budget 안이다.

## 6.7 Step 3 통과 기준

- [ ] pressure 0에서 recoil/dose 0.
- [ ] recoil direction 정확.
- [ ] double recoil 0.
- [ ] gameplay/VFX 의존 0.
- [ ] non-authority mutation 0.
- [ ] chain joint/component leak 0.
- [ ] max pressure 10분 NaN/Infinity 0.

---

# 7. Step 4 검증 — Wet Surface와 Dynamic Friction

## 7.1 Wetness model

- [ ] dose가 wetness를 증가시킨다.
- [ ] fluid type absorption multiplier가 적용된다.
- [ ] max dose per tick cap이 작동한다.
- [ ] wetness가 항상 [0,1]이다.
- [ ] dose 중단 후 evaporation/drain으로 감소한다.
- [ ] non-finite dose/time이 거절된다.
- [ ] authority false에서 local dose/decay가 authoritative 상태를 바꾸지 않는다.

## 7.2 상태 전이와 hysteresis

- [ ] Dry→Damp threshold.
- [ ] Damp→Wet threshold.
- [ ] Wet→Saturated threshold.
- [ ] Saturated→Wet reverse threshold.
- [ ] Wet→Damp reverse threshold.
- [ ] Damp→Dry reverse threshold.
- [ ] 경계 근처 입력을 100회 왕복해도 매 tick material이 바뀌지 않는다.
- [ ] transition event가 실제 상태 변경 때만 발생한다.
- [ ] 잘못된 threshold 순서를 validator가 거절한다.

## 7.3 Material lifecycle

- [ ] initialization에서 original `sharedMaterial`을 캐시한다.
- [ ] 상태 변화 때만 `sharedMaterial`을 바꾼다.
- [ ] `Collider.material` per-tick 접근이 없다.
- [ ] runtime `new PhysicsMaterial`이 없다.
- [ ] shared asset의 friction/bounciness/combine 값이 runtime에 바뀌지 않는다.
- [ ] RestoreOriginal이 idempotent하다.
- [ ] surface disable/destroy/scene reload 후 정책대로 복구된다.
- [ ] 10분 동안 PhysicsMaterial instance count가 baseline과 동일하다.
- [ ] 상태가 유지되는 동안 material assignment count가 늘지 않는다.

## 7.4 Friction combine

- [ ] Dry/Damp/Wet material의 friction 순서가 의도와 일치한다.
- [ ] bounciness가 0이다.
- [ ] gameplay surface에 Maximum combine이 없다.
- [ ] character sole/body material과의 조합을 실제 접촉으로 시험한다.
- [ ] prop material과의 조합을 시험한다.
- [ ] wet material이 상대 Maximum combine 때문에 무효화되지 않는다.
- [ ] validator가 위험 조합을 표시한다.

## 7.5 공간적 젖음

- [ ] 1~2 m tile 중 한 tile만 분사한다.
- [ ] 맞은 tile만 wetness가 증가한다.
- [ ] 인접 tile state가 바뀌지 않는다.
- [ ] render mesh seam 없이 collider만 분할돼 있다.
- [ ] stable tile ID가 중복되지 않는다.
- [ ] 너무 큰 단일 collider가 warning을 낸다.
- [ ] tile count 증가에 따른 broadphase와 네트워크 비용을 기록한다.

## 7.6 Slide test

동일한 Rigidbody prop을 같은 시작 위치/속도로 Dry와 Wet에서 최소 30회 실행한다.

기록:

- 정지까지 걸린 시간
- 이동 거리
- 최대/평균 속도
- 회전량
- 접촉 material pair
- seed와 profile version

- [ ] Wet 평균 slide distance가 Dry보다 크다.
- [ ] Damp가 Dry와 Wet 사이의 경향이다.
- [ ] 동일 profile 반복 분산이 허용 범위다.
- [ ] 캐릭터 발 접촉에서도 wet 상태가 더 미끄럽다.
- [ ] body가 넘어졌을 때 torso 접촉도 의도한 마찰이다.
- [ ] 물이 마른 후 Dry baseline에 근접한다.

경사 test:

- [ ] 5° dry/wet.
- [ ] 10° dry/wet.
- [ ] 15° dry/wet.
- [ ] 25° dry/wet.
- [ ] 정지 마찰과 동적 마찰의 전이가 자연스럽다.
- [ ] wet에서 완전히 무마찰이라 캐릭터가 영구 가속하지 않는지 확인한다.
- [ ] 게임 감각상 너무 미끄러우면 값을 올리되 Maximum combine으로 해결하지 않는다.

## 7.7 Contact modification 확장 경로

활성화하지 않았다면:

- [ ] feature flag가 명확히 Off.
- [ ] discrete strategy fallback이 사용된다.
- [ ] API를 추측한 dead code가 없다.

활성화했다면:

- [ ] `hasModifiableContacts`가 필요한 collider에만 설정된다.
- [ ] callback에서 GameObject/GetComponent/일반 Unity API를 호출하지 않는다.
- [ ] callback allocation 0.
- [ ] worker thread에서 안전한 read-only wetness snapshot을 사용한다.
- [ ] static/dynamic friction이 contact별로 적용된다.
- [ ] server authority만 gameplay contact modification을 수행한다.
- [ ] Thread Sanitizer 또는 동등한 race 검증이 가능한 환경에서 오류가 없다.
- [ ] discrete strategy와 결과/성능 비교가 있다.

## 7.8 Step 4 통과 기준

- [ ] wetness range 위반 0.
- [ ] state thrashing 0.
- [ ] material instance leak 0.
- [ ] shared asset mutation 0.
- [ ] adjacent tile contamination 0.
- [ ] wet slide 효과가 측정 가능.
- [ ] non-authority mutation 0.
- [ ] 4 hoses × 200 tiles 10분에서 NaN/Infinity 0.
- [ ] surface update GC 0 B.

---

# 8. Step 5 검증 — Multiplayer와 Steam 경계

## 8.1 Authority matrix

아래 표를 코드/테스트에 명시한다.

| 작업 | Host/Server | Owning Client | Remote Client |
|---|---:|---:|---:|
| input 수집 | 로컬 host input | O | 해당 없음 |
| command 검증 | O | X | X |
| dynamic ragdoll simulation | O | X | X |
| grip joint 생성/해제 | O | X | X |
| nozzle recoil | O | X | X |
| fluid gameplay cast | O | X | X |
| wetness/material authoritative 변경 | O | X | X |
| snapshot 생성 | O | X | X |
| snapshot interpolation | 필요 없음/선택 | O | O |
| local camera/aim presentation | O | O | O |
| gameplay collision callback | O | X | X |

- [ ] 코드 경로가 이 표와 일치한다.
- [ ] development build에서 위반 시 assertion/diagnostic이 난다.
- [ ] client proxy Rigidbody가 kinematic이다.
- [ ] client physics collision이 gameplay state를 바꾸지 않는다.

## 8.2 Command

- [ ] command에 session/character/sequence/tick이 있다.
- [ ] held와 edge input이 구분된다.
- [ ] duplicate command가 edge action을 반복하지 않는다.
- [ ] out-of-order command가 최신 held state를 되돌리지 않는다.
- [ ] 미래 tick을 거절한다.
- [ ] max age보다 오래된 command를 거절한다.
- [ ] owner mismatch를 거절한다.
- [ ] pressure/move/look 범위를 clamp한다.
- [ ] candidate hint를 검증 없이 사용하지 않는다.
- [ ] malformed packet이 예외로 player loop를 중단하지 않는다.
- [ ] sequence wraparound test가 통과한다.

## 8.3 Snapshot과 보간

- [ ] 캐릭터당 network identity가 1개다.
- [ ] bone마다 NetworkObject가 없다.
- [ ] root position/rotation/velocity와 bone rotation 배열이 전송된다.
- [ ] rig mapping version/hash가 다르면 snapshot을 거절한다.
- [ ] quaternion compression error가 기준 안이다.
- [ ] duplicate/out-of-order snapshot을 버린다.
- [ ] interpolation buffer가 server tick 순서다.
- [ ] network interpolation과 Rigidbody interpolation이 중복되지 않는다.
- [ ] 큰 teleport/correction에서 buffer가 reset된다.
- [ ] remote proxy에 AddForce/Joint drive가 적용되지 않는다.
- [ ] snapshot loss 뒤 다음 snapshot으로 영구 desync 없이 회복한다.

## 8.4 Grip/Hose/Surface 복제

- [ ] grip target stable ID와 primary/secondary role이 복제된다.
- [ ] target snapshot보다 먼저 despawn되면 안전하게 무시/timeout한다.
- [ ] stamina가 server state와 일치한다.
- [ ] pressure가 server state에서 보간된다.
- [ ] deterministic wobble seed/tick이 일치한다.
- [ ] wet tile delta가 올바른 stable ID에 적용된다.
- [ ] client가 local decay로 server wetness를 덮어쓰지 않는다.
- [ ] late join full state에 ragdoll/grip/hose/wet tiles가 포함된다.

## 8.5 Latency/loss matrix

각 조합을 최소 10분 또는 자동 scenario 지정 횟수로 실행한다.

| RTT | Loss | Jitter |
|---:|---:|---:|
| 0 ms | 0% | 0 ms |
| 50 ms | 0% | 20 ms |
| 100 ms | 2% | 20 ms |
| 150 ms | 2% | 50 ms |
| 150 ms | 5% | 50 ms |

각 조합:

- [ ] 이동.
- [ ] 좌/우 grip 반복.
- [ ] 같은 target 양손 grip.
- [ ] max pressure hose.
- [ ] wet tile 전이.
- [ ] target despawn.
- [ ] player disconnect.
- [ ] late join.
- [ ] packet duplicate/reorder.
- [ ] 영구 state mismatch 없음.
- [ ] snapshot buffer underflow/overflow가 telemetry로 보임.
- [ ] correction이 허용 threshold를 넘으면 원인 기록.

## 8.6 Join/leave/session

- [ ] lobby create.
- [ ] lobby search/join.
- [ ] host endpoint/connection info 전달.
- [ ] client leave 시 grip/hose state cleanup.
- [ ] player disconnect 중 target을 잡고 있어도 joint cleanup.
- [ ] late join이 현재 physics/world state를 받음.
- [ ] Steam callback handler가 object dispose 후 호출돼도 안전.
- [ ] app shutdown에서 handler/transport 정리.
- [ ] host disconnect 시 v1 정책대로 로비 또는 메뉴로 복귀.
- [ ] 부분 host migration 상태가 남지 않는다.
- [ ] Steam SDK가 없을 때 가짜 API가 아니라 Null/Loopback adapter가 컴파일된다.

## 8.7 보안/검증 성격의 테스트

- [ ] client가 너무 먼 target ID를 grip request.
- [ ] wall 뒤 target ID를 request.
- [ ] 다른 player 소유 target을 request.
- [ ] 잘못된 collider sub-ID.
- [ ] 존재하지 않는 stable ID.
- [ ] pressure byte 범위 초과 malformed packet.
- [ ] command rate flood.
- [ ] stale session/epoch packet.
- [ ] rig hash mismatch.
- [ ] server가 모두 거절하고 diagnostic/rate limit가 작동한다.
- [ ] 거절된 request가 server Rigidbody/Joint/Surface를 바꾸지 않는다.

---

# 9. 성능 및 Soak Test

## 9.1 최소 부하 시나리오

```text
1 host
4 players
4 active ragdolls
4 hoses at max pressure
optional 4 × 6 hose segments
30 dynamic props
200 wet tiles
10 simultaneous fluid receivers
20 Hz snapshots
```

### 초기 성능 budget

타깃 최소 사양에서 시작 gate:

| 항목 | 초기 목표 |
|---|---:|
| Host physics fixed-step median | < 4 ms |
| Host physics fixed-step P95 | < 8 ms |
| Steady physics gameplay GC | 0 B/fixed tick |
| Snapshot bandwidth | < 40~80 KB/s/player |
| Snapshot rate | 20 Hz 시작 |
| Command rate | 30~60 Hz |
| Material instance 증가 | 0 |
| NaN/Infinity | 0 |

위 budget은 제품 목표와 실제 하드웨어에서 갱신한다. 평균뿐 아니라 P95/P99와 최악 spike를 저장한다.

## 9.2 30분 Soak

- [ ] 모든 player가 이동/넘어짐/회복을 반복.
- [ ] 좌/우 grip이 자동으로 latch/release.
- [ ] 4 hoses pressure가 변동.
- [ ] 200 tiles가 젖고 마름.
- [ ] props가 spawn/despawn.
- [ ] 한 client가 반복 join/leave.
- [ ] packet loss/reorder가 주입됨.
- [ ] body/joint/component count가 baseline으로 복구됨.
- [ ] collision ignore registry가 baseline으로 복구됨.
- [ ] collider-receiver cache가 무한 증가하지 않음.
- [ ] snapshot buffer가 무한 증가하지 않음.
- [ ] material instance count 증가 0.
- [ ] managed heap이 반복 주기 후 안정화.
- [ ] native memory가 지속 증가하지 않음.
- [ ] NaN/Infinity 0.
- [ ] watchdog recovery 반복 발생 없음.

## 9.3 2시간 야간 Soak

릴리스 후보에서 실행한다.

- [ ] deterministic scenario seed 목록을 보관.
- [ ] 30분마다 telemetry snapshot 저장.
- [ ] P95/P99 fixed-step time 추세가 상승하지 않는다.
- [ ] active body가 sleep/wake를 반복해도 leak 없음.
- [ ] reconnect/lobby teardown 반복.
- [ ] test 종료 후 모든 network callback과 static registry가 비어 있다.
- [ ] 실패 시 마지막 정상 10초와 실패 전 10초의 force/joint/network trace를 저장한다.

---

# 10. 실패 판정 Gate

아래 중 하나라도 발생하면 해당 Step을 통과시키지 않는다.

1. NaN 또는 Infinity가 position, rotation, velocity, force, torque, pressure, wetness에 발생.
2. dynamic Rigidbody를 Transform으로 이동.
3. authority 없는 client가 Rigidbody, Joint, PhysicsMaterial authoritative 상태를 변경.
4. joint anchor error가 0.15 m를 초과해 3 tick 이상 지속.
5. 같은 constraint group에 hard Primary grip이 두 개 이상.
6. recoil이 nozzle과 character에 동일 source로 중복 적용.
7. Particle collision/VFX enable 상태에 따라 gameplay fluid 결과가 달라짐.
8. runtime PhysicsMaterial instance 수가 지속 증가.
9. shared PhysicsMaterial asset 값을 runtime에 변경.
10. target despawn 후 dangling joint 또는 collision-ignore pair가 남음.
11. out-of-order snapshot이 최신 state를 덮어씀.
12. steady-state physics gameplay 경로에서 반복 managed allocation.
13. solver iteration/projection 증가만으로 버그를 숨기고 원인 분석이 없음.
14. host disconnect 후 반쪽 session/physics state가 남음.
15. 30분 soak에서 body/joint/cache/buffer 수가 복구되지 않음.

---

# 11. 증상별 1차 진단표

| 증상 | 먼저 확인할 원인 | 그다음 |
|---|---|---|
| 시작하자마자 ragdoll 폭발 | collider overlap, anchor 불일치, 잘못된 connectedBody | 질량비, target rotation 변환 |
| 팔/다리가 반대로 꺾임 | joint-space basis, bind rotation | angular limit 방향 |
| 벽에 닿으면 고주파 떨림 | drive max force, tiny limit, self-collision | preprocessing, solver override |
| joint가 길게 늘어남 | anchor, mass ratio, solver iterations | projection 안전망 |
| 손이 물체를 잡자 순간이동 | local/world anchor 혼동 | latch tick 순서 |
| 양손 잡기에서 폭발 | 두 hard joint closed loop | secondary compliance |
| release 순간 튕김 | collision ignore 조기 복구, 겹침 | release transaction, depenetration |
| 무거운 물체를 무한히 듦 | infinite max force, stamina 미적용 | mass/GripPolicy |
| 호스 반동이 2배 | nozzle+pelvis 중복 force | source dedup |
| 호스 방향과 반동이 어긋남 | outlet.forward/좌표계 | application point |
| VFX를 끄면 소화가 안 됨 | particle collision이 gameplay truth | fixed-tick cast 분리 |
| 젖어도 안 미끄러움 | 상대 material Maximum combine | sharedMaterial/state 전이 |
| material 수가 계속 증가 | Collider.material 또는 runtime new | cache/strategy lifecycle |
| 큰 바닥 전체가 젖음 | collider 하나에 wetness 하나 | tile/grid |
| remote 캐릭터가 떨림 | double interpolation, snapshot reorder | buffer delay/correction |
| client마다 grip 결과 다름 | client-side joint/collision gameplay | server validation/state |
| host frame spike | hose segment/contact 과다, global iterations 과다 | query/cache/snapshot profiling |
| reconnect 후 이상 상태 | static registry/callback leak | session epoch/stable ID |

---

# 12. 버그 리포트에 반드시 포함할 정보

```text
Build/commit:
Unity version:
Platform:
Physics profile version:
Character rig hash:
Test scene:
Scenario seed:
Host/client:
RTT/loss/jitter:
Server tick:
Ragdoll mode:
Left/right grip state and target IDs:
Pressure/recoil:
Wet tile IDs/state:
Max speed/angular speed:
Max joint anchor error:
Last 20 force requests:
Last 20 commands/snapshots:
Profiler capture:
Video:
Reproduction rate:
```

“가끔 폭발함”만으로 보고하지 않는다. 최소한 seed, scene, tick, target IDs, joint error trace를 포함한다.

---

# 13. Step별 결과 기록 템플릿

```markdown
## Step N Verification Result

- Commit:
- Unity:
- Platform:
- Profile assets:
- Test date:
- Tester/automation:
- Pass/Fail:

### Automated
- EditMode:
- PlayMode:
- Network matrix:
- Soak:

### Metrics
- Pose error P95/P99:
- Joint anchor error P95/max:
- Max body speed/angular:
- Fixed-step CPU median/P95/P99:
- GC alloc:
- Bandwidth/player:
- Material instance delta:
- Authority violations:
- NaN/Infinity:

### Failures
- Scenario seed:
- First bad tick:
- Root cause:
- Fix:
- Regression test added:

### Approved tuning changes
- Before:
- After:
- Reason:
```

---

# 14. 최종 릴리스 후보 체크

- [ ] 네 Step 기능 테스트와 Step 5 네트워크 테스트가 모두 통과.
- [ ] 모든 profile asset이 버전 관리됨.
- [ ] validator error 0.
- [ ] development hard diagnostic 0.
- [ ] 2시간 soak 통과.
- [ ] 최소 사양 host 성능 budget 통과.
- [ ] bandwidth budget 통과.
- [ ] headless/dedicated-like 경로에서 presentation dependency 없음.
- [ ] Steam lobby create/join/leave/shutdown 통과.
- [ ] host disconnect 정책이 UI와 physics cleanup 모두에서 일치.
- [ ] rollback과 host migration이 미지원임을 제품/QA 문서에 명확히 기록.
- [ ] 장애 로그에 충분한 physics/network trace가 남음.
- [ ] 물리 설정과 profile 변경이 빌드마다 자동 snapshot됨.
