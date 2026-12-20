# UnityDevTool Installer

Unity 6000.0에서 Package Manager의 **Install package from git URL**에 아래 주소를 입력합니다.

```text
https://github.com/DevCWJ/cwj.unitydevtool.installer.git#main
```

## 설치 순서

Package Manager에서 **UnityDevToolInstaller → Open UnityDevTool Installer**를 선택합니다.
Unity 메뉴의 **CWJ → Package → UnityDevTool Installer**에서도 열 수 있습니다.

| 항목 | 확인할 내용 |
| --- | --- |
| 1. API Compatibility Level | 필요한 경우 **Set .NET Framework**를 누릅니다. |
| 2. Required Packages | 누락된 패키지는 **CWJ → Package → Prepare UnityDevTool Dependencies**로 설치합니다. 기존 패키지 버전은 유지합니다. |
| 3. Input Define | New 전용이면 의존성 준비 또는 **Recheck** 시 기존 Define에 `USE_NEWINPUTSYSTEM`을 추가합니다. |
| 4. Root | `Assets/SideAssets` 또는 `Assets/SideAsset`을 선택합니다. 경로가 null이면 폴더를 먼저 만듭니다. |
| 5. UnityDevTool | **Recheck → All PASS → Install UnityDevTool** 순서로 진행한 뒤 확인 창에서 **설치**를 누릅니다. |

창을 다시 열면 **Recheck**를 한 번 눌러야 합니다. 코드 입력란이 나타나면 6자리 활성화 코드를 입력하고 **코드 확인**을 누릅니다.
연결 오류가 발생하면 **Recheck**로 다시 시도합니다.

## 프로젝트별 설정

- 기존 프로젝트의 입력 방식은 유지합니다. Old에서는 Input System을 설치하거나 제거하지 않습니다. New와 Both에서는 필수 패키지로 검사합니다.
- Assets 아래에 `.meta`와 `Scenes/SampleScene.unity` 이외의 파일이 없으면 최초 자동 준비에서 누락된 필수 패키지와 TMP Essential Resources를 설치합니다. 이때 Old는 Both로 변경하므로 Unity를 다시 시작합니다.
- Root 후보가 둘이면 파일이나 하위 폴더가 있는 쪽을 우선합니다. `.meta`는 제외하며 조건이 같으면 `SideAssets`를 선택합니다.
- 기존 설정은 원래 위치에서 재사용합니다. 새 설정은 선택한 Root 아래 `CWJ/UnityDevTool/_EditorCache`에 저장합니다.

## 온라인 확인과 설치 조건

사전 검사를 통과하면 Installer가 프로젝트 GUID를 승인 서버에 전송합니다. **코드 확인**을 누르면 입력한 코드도 함께 전송합니다.
Editor 전용 모듈 `CWJ.UnityDevToolInstaller.Editor.dll`이 응답 서명을 검증합니다. 설치 후 **CWJ → Project Approval**에서 승인 상태를 확인할 수 있습니다.

본체 저장소에 접근할 수 있는 Git 인증이 필요합니다. Installer는 지정된 본체 커밋을 설치하므로 main 최신 버전과 다를 수 있습니다.
Play 모드와 전환 중, 컴파일과 임포트 중에는 설정 변경과 설치가 제한됩니다.
