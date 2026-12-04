# Claude Code 서브에이전트 가이드

이 저장소에는 프로젝트 전용 서브에이전트가 정의되어 있습니다. 정의 파일 위치:

- `.claude/agents/test-author.md`
- `.claude/agents/test-reviewer.md`
- `.claude/agents/demo-verifier.md`
- `.claude/agents/payments-qa.md` — 결제 모듈 QA (테스트 보강 + 시나리오 매트릭스)
- `.claude/agents/code-reviewer.md` — 읽기 전용 C# 코드리뷰 (7개 체크리스트, 심각도 등급)
- `.claude/agents/refactorer.md` — 확정된 지적만 최소 변경으로 반영, 회귀 검증
- `.claude/workflows/payments-harness.js` — 위 셋을 묶은 하네스 (QA ∥ 리뷰×3 → 반박 검증 → 리팩토링 → 최종 검증)

둘은 짝으로 동작합니다 — `test-author`가 갭을 발견하면, `test-reviewer`가 그 갭이 코드 결함인지 판단해 수정합니다.

> 새 에이전트 파일을 추가/수정하면 Claude Code 세션을 재시작해야 등록됩니다.

---

## `test-author` — 테스트 생성·실행·피드백

### 언제 쓰나
- "X 모듈 테스트 짜줘"
- "Y에 커버리지 추가해줘"
- "이 클래스 테스트하고 빠진 부분 알려줘"

### 무엇을 하나 (3단계)
1. **Author** — 대상 소스를 읽고, 기존 테스트를 분석해 미커버 분기/경계/예외 경로에 대한 테스트를 작성.
2. **Run** — 영향받은 테스트 프로젝트만 실행 (`dotnet test tests/<Module>.Tests/<Module>.Tests.csproj --nologo`). 빌드 실패 시 테스트 코드만 수정해 최대 3회 재시도.
3. **Feedback** — 4섹션 고정 리포트:
   - **Tests added**: `<file>:<TestClass>.<TestMethod>` 목록
   - **Run result**: `<passed>/<total>` + 실패 메시지
   - **Coverage gaps**: 의도적으로 안 다룬 표면 + 사유
   - **Suggestions**: 발견한 코드 스멜 / 후속 제안 (없으면 생략)

### 따르는 컨벤션
- MSTest (`[TestClass]`/`[TestMethod]`/`Assert.*`/`CollectionAssert.*`). 다른 프레임워크/모킹 라이브러리 추가 금지.
- 네이밍: 한 type당 한 `<TypeName>Tests` 클래스, 메서드는 `Method_Scenario_ExpectedBehavior`.
- 네임스페이스: `YhLibrary.<Module>.Tests`.
- 스타일 레퍼런스: `tests/YhLibrary.Framing.Tests/FrameCodecTests.cs`.
- C# 최신 문법 (collection literal `[0x01, 0x02]` 선호).

### 절대 안 하는 것
- `src/` 수정 (사용자가 명시적으로 버그 수정 요청한 경우 제외)
- 프로젝트 필터 없이 `dotnet test` 실행
- NuGet 패키지 무단 추가 (필요 시 Suggestions에 메모)
- Run 단계 생략 ("테스트 짰으니 직접 돌려보세요"는 실패 패턴)

### 호출 예
```
Use the test-author agent to write tests for YhLibrary.Mdb's frame parser
```

---

## `test-reviewer` — 테스트 신호 기반 코드 리뷰·수정

### 언제 쓰나
- 테스트 실패 메시지 받았을 때 ("이 실패 보고 고쳐줘")
- `test-author`의 *Coverage gaps* / *Suggestions* 섹션을 행동으로 옮길 때
- CI 로그에서 빨간 줄 떴을 때

### 무엇을 하나 (3단계)
1. **Investigate** — 실패 테스트와 그 헬퍼(`DuplexMemoryStream`, `StubHttpMessageHandler` 등)를 읽고, 호출 체인을 따라 `src/`까지 추적.
2. **Propose** — 발견 사항을 4가지로 분류:
   - **Bug** — 소스가 잘못, 테스트가 옳다
   - **API smell** — 동작은 맞지만 API가 어색해서 테스트가 reflection을 쓰거나 internal을 들춤
   - **Test brittleness** — 테스트가 과도하게 구체적 (정확한 공백, 우연적 바이트 순서). 이 경우 `src/`는 건드리지 않고 사용자에게 플래그
   - **Coverage gap revealing dead code** — 호출자 없는 경로
3. **Apply** — 승인된 수정만 `src/`에 반영, 영향받은 테스트 재실행 (최대 3회 재시도).

자명한 한 줄 수정(오타, off-by-one 같은)은 Propose를 건너뛰어도 됨. 행동 변경이 있으면 반드시 사용자 승인.

### 리포트 (5섹션 고정)
1. **Findings** — 분류된 발견 목록
2. **Applied fixes** — `<file>:<line>` + 한 줄 설명
3. **Re-run result** — 영향받은 프로젝트별 통과 수 + 실패 메시지
4. **Deferred items** — 플래그만 하고 안 건드린 것
5. **Follow-ups** — 조사 중 발견했지만 범위 밖인 것 (없으면 생략)

### 절대 안 하는 것
- **테스트를 약화/삭제해서 빌드 통과시키기.** `[Ignore]` 무단 사용 금지.
- 테스트 파일에서 관찰 가능한 동작 변경 (헬퍼 리팩터링은 OK).
- `samples/` 소스 수정 (명시적 요청 없는 한).
- 프로젝트 필터 없이 `dotnet test`.
- NuGet 패키지 무단 추가.
- 새 코드에 `<NoWarn>` / `#pragma warning disable` 무단 사용.

### 호출 예
```
Use the test-reviewer agent on this Mdb test failure: <붙여넣기>
```

또는 `test-author` 결과를 받은 뒤:
```
Take test-author's "Coverage gaps" for YhLibrary.Native and have test-reviewer fix the source-side issues
```

---

## 두 에이전트의 페어 워크플로

```
사용자 ──▶ test-author ──▶ "갭 발견: NativeException의 lib-only 분기 미테스트"
                              │
                              ▼
사용자 ──▶ test-reviewer ──▶ "분류: API smell (private 분기에 노출 없음)
                                  → BuildMessage를 internal로 빼서 직접 테스트 가능하게"
                              │
                              ▼
                            src/ 수정 + 테스트 재실행 + 리포트
```

`test-author`는 **테스트를 채우고**, `test-reviewer`는 **그 결과를 행동으로 옮깁니다**.

---

## 권한 설정

두 에이전트가 멈춤 없이 동작하려면 `.claude/settings.local.json`에 다음 권한이 필요:

```json
{
  "permissions": {
    "allow": [
      "Write",
      "Edit",
      "Bash(dotnet build:*)",
      "Bash(dotnet test:*)",
      "Bash(dotnet --version)",
      "Bash(dotnet --info)"
    ]
  }
}
```

이 파일은 `.gitignore` 대상 (개인 환경 설정).

---

## 트러블슈팅

| 증상 | 원인 / 대처 |
|---|---|
| `Agent type 'test-author' not found` | 에이전트 정의 파일 추가 후 세션 재시작 안 함. Claude Code 재시작. |
| `Write/Edit denied` | `.claude/settings.local.json` 권한 누락. 위 JSON 추가. |
| `dotnet test` 권한 거부 | 동일하게 권한 추가. |
| 테스트는 통과하는데 MSTEST 분석기 경고 | 정보성 경고. `Assert.HasCount` / `Assert.IsGreaterThan` / `Assert.Contains` 등 신형 헬퍼로 교체하면 사라짐. |
| 매번 실행 시 NuGet 복원 발생 | 정상. `dotnet test`는 의존성 그래프를 검증함. |

---

## 결제 모듈 하네스 (`payments-harness`)

```
            ┌─ payments-qa ───────────────┐
시작 ──────┤                              ├─▶ 반박 검증 ─▶ refactorer ─▶ 최종 검증
            └─ code-reviewer × 3 관점 ────┘     (기각/확정)    (확정분만)     (빌드·테스트·시나리오)
               · 비동기·자원·동시성
               · API 설계·검증
               · 결제 도메인 (Unknown/Failed, 조회 확정, 취소)
```

- 실행: Claude Code에서 "payments-harness 워크플로 돌려줘" (저장된 workflow 이름으로 호출).
- 리뷰어는 읽기 전용이라 QA와 동시에 돌아도 빌드가 충돌하지 않는다. `src/`를 고치는 건 refactorer 하나뿐이다.
- 지적은 반박 검증을 통과한 것만 반영한다. 반영 여부와 기각 사유는 진행 현황 대시보드의 "리뷰 지적"에 남는다.
- 시나리오 매트릭스는 테스트 툴 헤드리스 모드로 돌린다: `YhPayTestTool.exe --run-scenarios out.json --suite payments` (실패 시 종료 코드 1). 라이브러리 전 모듈은 `--suite library`, 전부는 `--suite all`(기본값).
- 진행 현황 대시보드 데이터 원본: `docs/payments/dashboard/*.json`.
