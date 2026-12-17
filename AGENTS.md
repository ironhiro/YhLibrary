# YhLibrary

여러 앱에서 함께 쓰는 C# 라이브러리. .NET 10. 모듈 설명과 설계 컨벤션은 `README.md`.

## 작업 규칙

- 답변과 진행 보고: 한국어. 코드 식별자, 명령어, 경로는 원문
- 커밋, push, PR, 배포: 사용자가 요청했을 때만. 확인한 것과 확인하지 못한 것을 나눠 보고
- 키, 토큰, 비밀번호를 커밋하거나 출력하지 않기
- 사용자가 여러 단계 계획에 동의했으면 단계마다 다시 묻지 않고 이어서 진행. 새 설계 결정, 막힌 일, 되돌리기 어려운 일은 확인

## 검사

```bash
dotnet build
dotnet test tests/<모듈>.Tests
```

- 테스트: MSTest. 클래스 `<타입>Tests`, 메서드 `Method_Scenario_ExpectedBehavior`
- 테스트를 약하게 하거나 지워서 통과시키지 않기

## 지켜야 할 것

- 새 모듈: `src/YhLibrary.<모듈>` + `tests/YhLibrary.<모듈>.Tests`. 솔루션 파일은 `YhLibrary.slnx`
- csproj 에 `TargetFramework`, `Nullable`, `ImplicitUsings`, `LangVersion` 을 다시 쓰지 않기 (`Directory.Build.props`)
- 패키지 버전은 `Directory.Packages.props` 에만
- `YhLibrary.Shared` 에는 두 모듈 이상이 쓰는 상수만
- 직렬화기는 세 가지 사용법 유지: 기본값 생성자, 옵션 생성자, 매번 새 객체를 주는 `CreateDefaultOptions()`
- 다른 앱이 서브모듈로 사용. 공개 API 를 바꾸면 쓰는 앱도 확인하고, push 해야 앱에서 받을 수 있음
- 여러 앱에서 쓸 WPF 컨트롤, 창 동작, 팔레트는 앱이 아니라 `src/YhLibrary.Wpf` 에
