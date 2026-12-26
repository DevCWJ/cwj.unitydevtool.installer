# UnityDevTool Installer

Unity 6000.0에서 Package Manager의 **Install package from git URL**에 아래 주소를 입력합니다.
<br>
```https://github.com/DevCWJ/cwj.unitydevtool.installer.git#main```

## 설치 순서

Package Manager에서 **UnityDevToolInstaller → Open UnityDevTool Installer**를 선택합니다.
<br>Unity 메뉴의 **CWJ → Package → UnityDevTool Installer**에서도 열 수 있습니다.

| 항목 | 확인할 내용 |
| --- | --- |
| 1. API Compatibility Level | .NET Framework로 설정되어 있지않다면 **Set .NET Framework**를 누릅니다. |
| 2. Required Packages | 누락된 패키지는 **CWJ → Package → Prepare UnityDevTool Dependencies**로 설치합니다. <br> 기존 패키지 버전은 유지합니다. |
| 3. Input Define | Input System 설정이 'New' 이면 의존성 준비 또는 **Prepare** 시 기존 Define에 `USE_NEWINPUTSYSTEM`을 추가됩니다. |
| 4. Root | `Assets/SideAssets` 또는 `Assets/SideAsset`이 있으면 자동으로 지정됩니다. 없으면 폴더를 만들고 선택합니다. <br> **Prepare**를 누르면 Root 아래에 `CWJ/UnityDevTool/_EditorCache`와 설정 파일을 생성합니다. |
| 5. UnityDevTool | **Prepare → All PASS → Install UnityDevTool** 순서로 진행한 뒤 확인 창에서 **설치**를 누릅니다. |

창을 다시 열면 **Prepare**를 한 번 눌러야 합니다.

## 설치 시 유의사항
- Assets 아래에 `.meta`와 `Scenes/SampleScene.unity` 이외의 파일이 없으면 빈 프로젝트로 인식, 
  <br>최초 자동 준비에서 누락된 필수 패키지와 TMP Essential Resources를 설치합니다. 
- 빈 프로젝트여도 Input System 설정(Old / New / Both)은 변경하지 않고 기존 설정을 유지합니다.
  <br>Input System 패키지 설치 중 Unity가 backend 전환을 묻는 창을 띄우면 **No**를 눌러야 기존 설정이 유지됩니다.
- UnityDevTool 자체 설정, 캐시는 Assets 내부에서 재사용합니다. Root 아래 `CWJ/UnityDevTool/_EditorCache`에 저장됩니다.
  <br>이 폴더와 설정 파일이 없으면 Install이 비활성화되며 **Prepare**를 눌러 생성합니다.
  <br>설정값은 UnityDevTool 설치 후 현재 프로젝트에 맞게 채워집니다.
- 자체 설정, 캐시의 경로를 위해 Root경로를 설정하고 우선적으로  `SideAssets` or `SideAsset` 를 선택합니다.

본체는 Installer를 받은 서버의 같은 그룹에 있는 `cwj.unitydevtool` 저장소에서 설치합니다. 
<br>본체 저장소에 접근할 수 있는 Git 인증이 필요합니다. 
<br>Installer가 PC의 git 설치와 본체 저장소 접근을 확인하며, 접근이 안 되면 창에 표시된 명령을 터미널에서 실행해 로그인합니다.
<br>Git GUI 도구에만 로그인된 PC는 Package Manager가 쓰는 git에서 따로 로그인해야 합니다. 
<br>신규 설치 시 본체 저장소의 기본 브랜치(현재 main)에서 최신 커밋을 가져옵니다. 
<br>이미 설치한 본체는 Package Manager에서 Update를 눌러 갱신합니다.
<br>Play 모드와 전환 중, 컴파일과 임포트 중에는 설정 변경과 설치가 제한됩니다.
