# Unity 하네스 테스트 결과

- 실행 일시: 2026-07-20 (Asia/Seoul)
- Unity: `6000.3.20f1` Apple Silicon
- Test Framework: `1.6.0`
- 하네스: Step 1 — Physics Foundation + Core Active Ragdoll
- 고정 seed: `20260720`
- profile version: `step1-v1`

## 결과

| 구분 | 결과 | XML |
|---|---:|---|
| EditMode | 24 / 24 통과 | `editmode.xml` |
| PlayMode | 7 / 7 통과 | `playmode.xml` |

PlayMode 측정값:

- standing anchor error P95: `0.000019 m`
- standing anchor error max: `0.000019 m`
- standing pose angular error P95: `0.0000°`
- 180회 반복 낙하 중 maximum observed anchor error: `0.013184 m`
- 2,000회 steady fixed tick managed allocation: `0 B`
- 5분 가상 soak: NaN/Infinity `0`, hard failure `0`, joint/material count 증가 `0`

포함된 시나리오:

- yaw `0/90/180/270°`
- 높이 `0.5/1.5/3.0 m` × upright/side/upside-down × 20회
- 제한 impulse 및 일시적 벽 끼임
- `5/20/50 kg` 동적 물체 충돌
- target pose `0.5×/1×/1.5×`
- non-authority 상태의 Rigidbody/Joint 불변성
- 18,000 fixed tick(가상 5분) soak

## 재실행 명령

```text
/Applications/Unity/Hub/Editor/6000.3.20f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults TestResults/editmode.xml -logFile TestResults/editmode.log
/Applications/Unity/Hub/Editor/6000.3.20f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . -runTests -testPlatform PlayMode -testResults TestResults/playmode.xml -logFile TestResults/playmode.log
```

머신별 경로와 라이선스 진단이 들어가는 `.log` 파일은 Git에서 제외하고 NUnit XML만 결과물로 보관한다.
