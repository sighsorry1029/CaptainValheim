# Valheim 1.0.30 대응 — 2026-11-26

CaptainValheim 1.1.1의 사용자 제공 실행 로그에서 `KeyHints.UpdateHints` 패치가 `Expected 9 visibility writes for KeyHints.m_combatHints, found 0`으로 실패했다. `Plugin.Awake → PatchCaptainValheimHooks → PatchAll`이 중단되어 이후 초기화와 PoV 연동까지 도달하지 못했고, 다른 모드가 같은 메서드의 패치 체인을 다시 만들 때도 이 transpiler가 반복해서 실패했다.

## 수정

- `ShieldOnlyKeyHintSystem.cs`: 1.0.30의 `DisableAllExcept(GameObject)` 그룹 선택 방식에 맞췄다. `UpdateHints`의 그룹 선택 7곳, 전체 숨김 2곳, 기존 무기 힌트 표시 6곳을 전부 검사한 뒤 수정한다. 일반 대기 분기의 `DisableAll()`은 선택값 null을 필터한 다음 원래 `DisableAllExcept`를 호출한다. 사망·채팅·일시정지 등의 조기 숨김/반환 분기는 `SuppressCombatHints`로 준비 상태를 취소한 뒤 원래 전체 숨김을 유지한다. 그룹 선택과 무기 자식 bool 각각의 인자·스택·분기 레이블을 보존한다.
- 방패 전용 안내는 원래 그룹 선택 전에 반영한다. 부모 UI를 껐다가 다시 켜거나 매 프레임 안내 셀을 재생성하지 않는다. 인벤토리·건축 등 명시적 비전투 그룹이 선택되면 해당 선택을 우선하고 이번 사용자 정의 안내 갱신을 취소한다. 기존 입력 장치·언어·장비 상태 캐시는 유지한다.
- 불완전하거나 알 수 없는 IL 패턴은 수정 전 거부하고 입력 명령 전체를 그대로 반환한다. `ValidateGroupSelection`은 실제 그룹 필드와 receiver, 인벤토리 삼항 선택의 양쪽 분기 목적지까지 확인한다. 다음 메인 스레드 Prefix에서 사용자 정의 안내만 정리하고 한 번 경고한다. Postfix는 안내를 다시 만들지 않는다. 게임의 기본 안내와 모드 전투 기능의 초기화를 계속할 수 있으며 다른 모드의 패치를 해제하지 않는다. Harmony 체인이 재작성되면 계약을 다시 검사한다. 실행 중 DLL 교체를 지원한다는 의미는 아니다.
- `Thunderstore/manifest.json`의 BepInExPack 의존성만 사용자 기준 `5.4.2360`으로 갱신했다. 모드 버전, 설정 키, YAML, 저장·RPC 형식과 피해·스태미나·밀치기 정책은 변경하지 않았다.

## 입력과 검토 범위

전역 `C:/Users/blizz/.codex/references/valheim` 기준으로 기존 1.0.20→1.0.21 및 1.0.21→1.0.30 비교를 재사용했다. 최신 자료의 원본 보관·추출·전체 무결성 검증은 이미 완료되어 있으며 이번에는 실제 참조 게임 DLL 3개씩을 manifest SHA-256과 다시 대조했다. 원본을 publicize하거나 다시 추출하지 않았다.

| 역할 | 이전 검증 기준 | 목표 원본 |
| --- | --- | --- |
| 클라이언트 | `snapshots/client-b25909357-windows-x64-20261015T103728Z` (1.0.20) | `snapshots/client-b26870846-windows-x64-20261125T102540Z` |
| 데디케이트 서버 | `snapshots/dedicated-server-b25909431-windows-x64-20261015T103728Z-depot-restored` (1.0.20) | `snapshots/dedicated-server-b26870897-windows-x64-20261125T102540Z-depot-restored` |

각 `original`이 원본이며 `derived/ilspy-9.1.0.7988-r1`이 같은 도구·설정의 추출이다. 목표 게임은 양쪽 모두 1.0.30, 네트워크 42다. 서버 `steam_appid.txt` 한 파일의 복원 예외는 공통 비교 README에 기록돼 있으며 게임 DLL의 변경을 뜻하지 않는다. 설치 클라이언트 `assembly_valheim.dll`도 보관 원본과 동일한 `9B7EEDA2705790B33BB66DD0F092D65EB24F73333B061648A186BD687F534CA4`다.

검토한 범위는 명시적 프로젝트 C# 목록, 원본 게임 참조, Harmony 대상·주입 인자·우선순위, 캐시된 비공개 접근, Unity 초기화·파괴, 키 안내·컴펜디움, 공격·차지·투척·반사·회수·자동 장착과 관련 네트워크 경계다. 최종 병합 대상인 ServerSync/YamlDotNet과 선택적 PoV 연동도 필요한 계약 범위에서 확인했다.

- `Humanoid`, `Attack`, `Projectile`, `Inventory`, `HitData`의 관련 공격·방어·회수 계약에서 추가 수정 필요 근거를 찾지 못했다. `Player` 강화 RNG 변경, `TextsDialog` 생성 날짜 표시, ZInput 데드존 변경은 현재 CV가 사용하는 경계를 바꾸지 않는다.
- ZDO 공개 Get/Set·owner·prefab 접근을 유지한다. 변경된 전체 저장 컬렉션이나 작은 회전 양자화를 CV가 직접 재구현하지 않는다. 네트워크 42를 우회하지 않으며 반사 v3 패킷, sender·owner 검사, 중복 억제와 아이템 1개 차감·반환 정책을 보존한다.
- SoftReference 이름 변경, 건축 UI 수명주기, 자연 스폰 변경은 이 모드의 사용·패치 영역과 겹치지 않아 대체 구현을 추가하지 않았다.
- `Libs/ServerSync.dll`은 고정본 `valheim-1.0.7-r1`, SHA-256 `B4DD786997F4E90D770F09EF3E9D64154754FE7E8EDFB4841795751895B35846`과 같다. 프로젝트의 직접 참조와 ILRepack 입력을 유지한다.
- 로그의 BepInExPack은 5.4.2351, 런타임/빌드 참조는 5.4.23.5다. manifest 기준 변경과 설치된 로더 업데이트는 별개이며 이번 작업에서 로더를 교체하지 않았다. 위 KeyHints 오류의 직접 원인은 게임 UI 본문 변경이다.

## 현재 프로필의 Path of Valheiman

프로필 `sighsigh`의 원본은 **6.0.16**, SHA-256 `EE9454B56868FCC17FCC12B667C739AB33A35D364B40B4AAF551D76EF5FC27ED`다. 이전 문서의 5.0.4/5.0.8과 구분한다. 당시 임시 디컴파일과 옛 프로필 DLL은 현재 없어 전체 버전 diff는 다시 만들지 못했다. 현행 원본의 메서드와 실제 호출 본문을 CV 책임 경계에 대조했다.

- 투척 Prefix는 `CanThrow → Spear`의 projectile 검사 이후 입력을 소유한다. 강타 Prefix는 `BashShield → BashTemplate`의 animation 검사 이후 입력을 소유한다. CV가 해당 helper를 직접 호출하므로 새 `MedicReady` 강타 조건도 임의의 노드 목록 복제 없이 반영된다.
- 돌진은 `Wants → charging 설정 → Drive` 순서여서 CV의 진행 중 돌진 중첩 방지가 이동 시작 전에 적용된다.
- 반사는 성공한 방어 Postfix에서 동기 Launch를 실행하고 `Setup(owner = player)`를 한 번 호출한다. CV가 관찰하는 실제 투사체 Setup 완료 지점의 의미를 확인했다.
- API 전환·밸런스 변경이나 PoV 버전/전체 해시 허용 목록을 추가하지 않았다. 전체 해시는 검토 입력 식별용이다.

## 검증과 남은 범위

원래 Release DLL은 1.0.30의 게임 참조 356개·Harmony 대상 44개·명시적 리플렉션 계약 34개 및 PoV 계약 19개를 해석하지만 키 안내 본문 검사에서 실패했다. 따라서 이름·서명 검사만으로 이번 문제를 잡을 수 없음을 확인했다. 최종 수정본의 빌드와 검사 결과는 아래에 기록한다.

1. `dotnet build CaptainValheim.csproj -c Debug -p:DeployToGame=true`: 경고 0, 오류 0. ServerSync/YamlDotNet 병합과 기존 MSBuild 타깃의 Steam `BepInEx/plugins/CaptainValheim.dll` 복사 성공.
2. 협업 세션의 최종 Debug 빌드와 위 복사본 SHA-256: `80634677E002FEF8C22420F1AB95ED1F5C7CDC4F32CBBB7811799A6E099B42D4`로 일치한다. 이 최종 파일을 다시 검사했다. Gale `sighsigh` 프로필의 DLL은 변경하지 않았다.
3. 검사 도구 Debug 빌드도 경고 0, 오류 0. 양쪽 원본 1.0.30에서 게임 참조 356개, Harmony 대상 44개, 리플렉션 계약 34개 검사 오류 0. 기존 검사에 새 키 안내 helper 계약을 별도로 추가했다.
4. 키 안내 관리형 검사 95개·정적 검사 48개 통과. 실제 transpiler에 원본 메서드 명령을 전달해 15곳의 재작성(37개 명령 삽입), 레이블과 실제 분기 목적지·원래 명령 순서, 잘못된 receiver/그룹 필드/인벤토리 분기·부분 패턴·예외 경계의 원자적 거부 및 원본 반환을 확인했다. 이 관리형 검사 자체는 Harmony 설치나 Unity UI 실행이 아니다.
5. 양쪽 원본에서 반사 프로토콜 36개, 장비/입력 52개, 반환 의도 20개, 투사체 외형 97개, 밀치기 수치 24개, 줍기 정책 25개 관리형 검사 통과. 관련 정적 계약도 통과했다.
6. **기존 ZDO 메타데이터 저장·읽기 검사 6개는 미실행이다.** 1.0.30 원본 `ZDO..cctor`의 `Quaternion.get_eulerAngles`가 Unity 네이티브 실행을 요구해 .NET 테스트 호스트에서 실패함을 확인했다. 원본 초기화의 해당 호출을 사전 확인해 이 여섯 항목만 제외하고 JSON `skippedManagedChecks` 및 콘솔에 이유를 기록한다. 게임 DLL 변경이나 제품 코드 예외 무시는 없다.
7. 클라이언트 검사에 실제 PoV 6.0.16 원본을 전달해 외부 계약 19개, 관리형 검사 16개, 통합 정적 계약 19개 통과. 서버 검사는 선택적 DLL 인자 없이 관리형 10개와 통합 계약 19개를 확인했다. 이는 실제 모드 설치 조합별 실행 시험이 아니다.
8. `tools/KeyHintsMono`는 원본 게임 DLL과 설치된 게임 Mono/Harmony로 실제 CV 패치와 SecondaryAttacks Postfix를 양쪽 순서로 등록하고 제거·재등록하는 **격리 검사 14개**를 통과했다. 협업 세션은 새 SecondaryAttacks Debug DLL, 이 세션은 `sighsigh` 프로필의 설치 DLL(`5EEF00834EF596BF7D8200FE7263BD363D25E9FFBB5E41D33CA255875B623AD8`)로 확인했다. 이 호스트는 Unity를 시작하지 않으며 `Animator.StringToHash`의 네이티브 경계만 테스트용 값으로 대체한다. 게임 원본 파일·접근 제한은 변경하지 않았다. 네이티브 internal-call 경고는 이 격리 호스트의 한계이며 게임 설치 손상 판정이 아니다. HUD/입력 메서드 본문·실제 플레이를 실행한 결과로 확대하지 않는다.

전역 결과 위치는 `comparisons/1.0.20--1.0.30-captainvalheim-20261126`이다. `original-inputs.json`, `baseline-client.json`, `baseline-client-pov.json`, `final-client.json`, `final-dedicated-server.json`, `mono-profile-secondaryattacks.txt`, `final-artifacts.json`으로 입력과 전후 결과를 구분했다. 해당 폴더의 README는 저장소 `docs/Valheim-1.0.30-compatibility.md`와 같다. 병행 세션과 담당을 나눠 최종 소스·빌드는 한쪽에서, 관리형 검사·문서와 최종 재검증은 이쪽에서 마무리했다.

재현 명령:

```powershell
dotnet build CaptainValheim.csproj -c Debug -p:DeployToGame=true
dotnet build tools/CompatibilityChecks/CompatibilityChecks.csproj -c Debug
dotnet tools/CompatibilityChecks/bin/Debug/net10.0/CompatibilityChecks.dll bin/Debug/CaptainValheim.dll '<원본 Managed 폴더>' '<BepInEx/core>' '<report.json>' '<선택적 원본 PoV DLL>'
```

위 기록은 1.1.1 개발 빌드를 기준으로 한다. 이후 1.1.2 Release DLL로 양쪽 원본 검사와 Mono/Harmony 검사 14개를 다시 통과했다.

실제 게임 내 패치 설치·HUD 표시와 플레이, 호스트·원격 클라이언트·데디케이트/크로스플레이 실행은 별도 검증 대상이다. 다른 설치 모드의 독립 오류, 게임 전체·네이티브 코드·리소스/프리팹 전수 검사, Windows 이외 플랫폼은 포함하지 않았다. 격리 Mono 검사의 네이티브 해시 대체와 실제 게임 검증은 구분한다.

실행 확인 시에는 키보드/게임패드의 방패 전용 및 한손 무기 혼용, 인벤토리·건축·방사형 메뉴·사망·재접속 전환, UI 파괴/재생성, PoV 노드 습득·해제에 따른 입력 양보를 확인한다. 호스트/데디케이트에서 방패 투척 회수·재장착, 중복 반사 없음, 아이템 소실·복제 없음, 설정 동기화를 추가 확인한다.
