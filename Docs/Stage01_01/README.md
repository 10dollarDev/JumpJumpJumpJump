# Stage01_01 지형 블록아웃 인계

제작일: 2026-11-14 (Asia/Seoul). 지형 배치와 저장이 작업 범위이며, 플레이 검증 완료를 의미하지 않는다.

## 읽은 자료와 환경

- `D:\게임\Jump Jump Jump Jump\JumpJumpJumpJump_게임기획서_v0.3.docx`
- `D:\게임\Jump Jump Jump Jump\JumpJumpJumpJump_첫출시_제작목록_v0.2.md`
- `D:\게임\Jump Jump Jump Jump\JumpJumpJumpJump_Stage_1-1_Plan_v0.1.docx` (본문과 삽입 PNG 배치도 확인)

공통 규칙은 2~4인의 공유 캐릭터, 자동 이동과 벽 반전, 가변 점프, 착지 시 부족 권한의 순환 보충이다. 1-1은 초기 오른쪽 진행, J=1, A~D 4구간, P0~P7 8개 지형, 권장 점프 6곳이다. 기획 그림의 전반/후반에 등장하는 P4는 같은 지형이므로 하나만 배치했다.

`ProjectSettings/ProjectVersion.txt` 및 설치된 실행 파일은 Unity **6000.3.28f1 (8f082d2fe476)** 이다. URP 17.3.0의 2D Renderer를 사용한다. 프로젝트와 상위 경로에서 적용할 `AGENTS.md`는 발견되지 않았다.

기존 구조는 `Assets/1.Scenes`, `2.Scripts`, `3.Prefabs`, `4.Resources`, `Settings`다. 작업 시작 시 `ProjectSettings/EditorBuildSettings.asset`, `ProjectSettings/ShaderGraphSettings.asset`이 변경 상태였고, `.vscode/`, `Assets/2.Scripts/`는 추적되지 않은 작업이었다. 기존 씬과 이 작업들을 덮어쓰지 않았으며 작업 전후 해시가 같다.

## 씬과 생성 에셋

- `Assets/1.Scenes/Stage01_01.unity` 및 `.meta`
- `Assets/3.Prefabs/Stage01_01/BlockoutBlock.prefab` 및 폴더/파일 `.meta`
- `Assets/4.Resources/Stage01_01/BlockoutSquare.png`, `BlockoutUnlit.mat` 및 폴더/파일 `.meta`
- 이 폴더의 인계 문서, Unity 검증 결과, 전체/전반/후반 렌더 이미지

실제 Unity 에디터가 임시 복제 프로젝트에서 씬/프리팹/임포트 설정을 저장했다. 생성된 파일과 GUID를 함께 원본 프로젝트로 복사하고 SHA256 일치를 확인했다. 임시 생성 코드는 `Temp/Stage01_01/UnityValidation/Assets/Editor/Stage01_01Build.cs`에 있으며 Git 제외 경로다. 원본 프로젝트에는 신규 C# 스크립트를 추가하지 않는다. Build Settings의 씬 목록도 변경하지 않는다.

## Hierarchy

```text
Stage01_01_Blockout_J1_InitialDirectionRight
  01_Terrain
    Section_A_LowStep_ShortGap_P0_P2
      P0_StartGround
      P1_LowStep
      P2_AfterShortGap
    Section_B_HighStep_WalkOff_P3_P4
      P3_HighStep
      P4_WalkOffLanding_SharedWithC
    Section_C_LevelGap_RaisedGap_P5_P6
      P5_LevelGapLanding_Runway
      P6_RaisedGapLanding
    Section_D_FinalGap_Goal_P7
      P7_GoalGround
  02_IntegrationMarkers_Unconnected
    StartPoint_P0_FeetAnchor
    GoalPoint_P7_FeetAnchor
      GoalArea_Unconnected
  03_FallAreas_Unconnected_NoDeathLogic
    FallArea_Gap1_P1_P2
    FallArea_Gap2_P4_P5
    FallArea_Gap3_P5_P6
    FallArea_Gap4_P6_P7
    FallArea_GlobalCatch_Unconnected
  90_EditorGuides_EditorOnly_DisableForGameplayReview
    RecommendedJumps_6_GuidesOnly_NotTrajectories
      J01_A_P0_to_P1 ... J06_D_P6_to_P7
Main Camera_Overview_ReplaceForGameplay
```

P4는 B의 하강 착지면이자 C의 출발 지형이다. 구간 경계 때문에 복제하지 않았다. 점선과 숫자는 권장 점프 위치를 설명하는 시각적 가이드이며, 측정한 점프 궤적이 아니다. `EditorOnly` 가이드는 빌드 시 제외된다. 에디터 Play Mode에서는 자동으로 숨지 않으므로 기능 통합 시 해당 루트를 끈다.

## 임시 치수

단위는 Unity 월드 단위이며 1단위 사각형을 기준으로 한다. 모든 지형 바닥은 y=-3.5, z=0이다. 기획 배치도에는 확정 축척이 없으며 아래 수치는 블록아웃 제안이다.

| 지형 | 왼쪽 x | 오른쪽 x | 너비 | 상단 y | 의도 |
|---|---:|---:|---:|---:|---|
| P0 | 0.0 | 8.0 | 8.0 | 0.0 | 시작 및 첫 점프 준비 |
| P1 | 8.0 | 16.0 | 8.0 | 0.8 | 낮은 단차, 다음 점프 준비 |
| P2 | 17.6 | 26.0 | 8.4 | 0.8 | 짧은 틈 착지, 높은 단차 준비 |
| P3 | 26.0 | 32.0 | 6.0 | 3.0 | 이전 지형보다 2.2 높은 단차 |
| P4 | 32.0 | 40.0 | 8.0 | 1.1 | 점프 없이 1.9 내려오는 연속 지형 |
| P5 | 42.0 | 49.5 | 7.5 | 1.1 | 같은 높이의 틈 착지 및 준비 지면 |
| P6 | 51.1 | 59.1 | 8.0 | 1.7 | 0.6 높아지는 틈 착지 |
| P7 | 60.5 | 69.5 | 9.0 | 1.7 | 마지막 틈 착지 및 안쪽 골 |

틈 너비는 P1→P2 **1.6**, P4→P5 **2.0**, P5→P6 **1.6**, P6→P7 **1.4**다. C의 상승 틈은 같은 높이 틈보다 짧고, D는 C의 두 틈보다 짧다. 각 착지면의 준비 길이는 실제 속도와 탭/홀드 거리 측정 뒤 다시 조정한다.

각 P 객체는 공용 프리팹 인스턴스다. `Transform`의 Scale X/Y로 너비/높이를 바꾸면 SpriteRenderer와 단위 BoxCollider2D가 함께 바뀐다. 목표 너비 w, 상단 h, 바닥 b에 대해 Scale=(w,h-b,1), 월드 중심=(왼쪽+w/2,(h+b)/2,0)으로 맞춘다. 구간 부모에 x 오프셋이 있으므로 Inspector의 Position은 로컬 좌표임에 유의한다. 지형을 수정하면 독립된 점프 가이드, 시작/골 앵커, 낙사 트리거도 맞춰 이동한다.

## 추후 기능 연결

- 시작 앵커 `(2, 0, 0)`은 **발 기준 지면 위치**다. 실제 캐릭터의 콜라이더 크기와 피벗 오프셋을 반영해 스폰 위치를 계산해야 한다. 체크포인트 미도달 복귀 정책을 확정한 값이 아니다.
- 골 앵커 `(67, 1.7, 0)`, 골 트리거 중심 `(67, 2.9)`, 크기 `(1.5, 2.4)`. P7의 왼쪽 경계에서 6.5 안쪽이다. 공통 클리어 시스템을 연결해야 한다.
- 각 틈 아래 BoxCollider2D 트리거 4개: 중심 y=-5.25, 높이 3. 전역 보조 트리거는 중심 `(34.75, -8.5)`, 크기 `(85.5, 2)`다. 사망 이벤트/연출/복귀 로직은 없다. 공통 낙사 시스템을 연결할 때 판정 깊이와 중복 이벤트 방지를 결정한다.
- 지형은 Default 레이어의 정적 BoxCollider2D 8개다. 전역 레이어/태그/충돌 매트릭스를 변경하지 않았다. 추후 팀의 지면·벽 판정 레이어와 연결한다. 트리거 이벤트를 받으려면 공통 캐릭터 쪽 Rigidbody2D와 필터 설정 등이 필요하다.
- `J=1`과 오른쪽 진행은 이름/인계 문서로 표시한 통합 요구사항이다. 아직 존재하지 않는 스테이지 설정 또는 권한 시스템을 새로 구현하거나 연결하지 않았다.
- 체크포인트는 기획에서 수량·위치·정책이 미정이므로 배치하지 않았다.
- 카메라는 전체 배치 검토용 고정 Orthographic 카메라다. 실제 게임용 추적·프레이밍은 별도 연결해야 한다.

캐릭터·이동·점프·벽 반전·권한 교대·네트워크·사망·클리어 로직은 추가하지 않았다.

## 확인 범위

Unity 6000.3.28f1의 임시 복제 프로젝트에서 저장 후 재열기, 프리팹/스프라이트/머티리얼 참조, 지형 상단과 단차 측면의 실제 Physics2D 레이캐스트, 4개 틈에 바닥 충돌이 없는지, 낙사 트리거와 골의 위치를 확인했고 모두 통과했다. 전체·전반·후반 Unity 렌더 이미지도 직접 확인했다. 원본에 복사한 씬·에셋·메타 10개 파일은 검증한 파일과 SHA256이 일치하며, 작업 전 존재한 57개 프로젝트 파일은 해시가 유지되었다. 상세 결과는 `UnityValidation.txt`를 참조한다. 이미지들은 Unity 카메라 렌더이며 플레이 화면 검증 기록이 아니다.

**플레이 검증은 미완료다.** 캐릭터 성능이 없으므로 탭/홀드별 도달 범위, B에서 요구되는 홀드 차이, 착지 후 권한 교대 여유, 최대 점프를 이용한 구간 생략, 반복 벽 반전, 2·3·4인 진행, 점프 없는 하강의 권한 유지, 낙사·복귀·클리어·카메라 밖 위험을 확인하지 못했다. 이 항목들은 공통 기능을 연결한 뒤 검증하고 지형을 튜닝한다.

