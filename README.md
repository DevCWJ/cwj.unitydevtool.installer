# UnityDevTool Installer

Unity 6000.0에서 Package Manager의 **Install package from git URL**에 아래 주소를 입력합니다.
<br>
```https://github.com/DevCWJ/cwj.unitydevtool.installer.git#main```

## 설치 순서

Package Manager에서 **UnityDevToolInstaller → Open UnityDevTool Installer**를 선택합니다.
<br>Unity 메뉴의 **CWJ → Package → UnityDevTool Installer**에서도 열 수 있습니다.

창 위쪽의 **Auto Install**을 누르고 확인 창에서 **설치**를 누르면 남은 항목을 아래 순서대로 끝까지 진행합니다.

| 순서 | 진행하는 내용 |
| --- | --- |
| 1. Git | PC의 git 설치와 본체 저장소 접근을 확인합니다. 접근이 안 되면 아무것도 바꾸지 않고 멈춥니다. |
| 2. API Compatibility Level | .NET Framework로 설정합니다. |
| 3. Root | `Assets/SideAssets` 또는 `Assets/SideAsset`을 자동으로 지정하고, 둘 다 없으면 `Assets/SideAssets`를 만듭니다. <br> Root 아래에 `CWJ/UnityDevTool/_EditorCache`와 설정 파일을 생성합니다. |
| 4. Required Packages | 누락된 패키지와 최소 버전보다 낮은 패키지를 한 번에 설치합니다. |
| 5. Input Define | Input System 설정이 'New'이면 기존 Define에 `USE_NEWINPUTSYSTEM`을 추가합니다. |
| 6. TMP Essential Resources | uGUI에 들어 있는 TMP Essential Resources를 `Assets/TextMesh Pro`로 가져옵니다. 이미 있으면 건너뜁니다. <br> 일부만 있거나 가져오지 못하면 로그에 원인을 남기고 다음 단계로 진행합니다. |
| 7. UnityDevTool | 설치 권한을 확인하고 UnityDevTool을 설치합니다. 활성화 코드가 필요하면 창 위쪽에 입력 칸이 표시되고, 확인되면 이어서 진행합니다. |

- 창 위쪽에 지금 해야 할 일, 현재 단계와 한 줄 상식, 진행 로그가 표시됩니다. 로그는 선택해서 복사할 수 있습니다.
- 컴파일로 Editor가 다시 로드되거나 창을 닫아도 계속 진행합니다. Play 모드에서는 멈춰 있다가 종료하면 이어집니다.
- 문제가 생기면 원인을 표시하고 멈춥니다. 해결한 뒤 **Auto Install**을 다시 누르면 남은 항목부터 진행합니다.
- **Stop**을 누르면 다음 단계로 넘어가지 않습니다. 이미 보낸 패키지 요청은 취소할 수 없어 끝까지 진행됩니다.

### 항목별로 직접 설치

각 항목의 버튼으로 하나씩 진행할 수도 있습니다. 자동 진행 중에는 버튼이 비활성화됩니다.
<br>**Set .NET Framework → 패키지별 Install → Prepare → Install UnityDevTool** 순서로 누릅니다. **Prepare**는 Root 폴더가 있어야 EditorCache를 만듭니다.
<br>창을 다시 열면 **Prepare**를 한 번 눌러야 **Install UnityDevTool**이 활성화됩니다.
<br>TMP Essential Resources는 **Window → TextMeshPro → Import TMP Essential Resources**로 가져올 수 있으며, 없어도 UnityDevTool을 설치할 수 있습니다.

### 대기 중 한 줄 상식

자동 진행 중과 UnityDevTool 설치가 끝난 뒤에 `Editor/WaitTips.csv`의 문장을 보여 줍니다. 첫 줄은 제목, 첫 열이 문장입니다.
<br>`Editor/WaitTipsSource.json`의 `url`에 스프레드시트의 CSV 내보내기 주소를 넣으면 그 목록을 받아 사용하고, 받지 못하면 기본 목록을 사용합니다.

### Editor가 멈춘 동안의 진행 표시

컴파일이나 Import로 Editor가 멈춰도 진행 게이지와 경과 시간은 계속 움직이고, 한 줄 상식의 **Prev**, **Next**를 누를 수 있습니다.
<br>Windows에서 자동 진행 중에만 작은 프로그램(`WaitOverlay.exe`)이 Installer 창의 같은 자리에 겹쳐 표시하며, 설치가 끝나거나 Unity를 종료하면 스스로 종료됩니다.
<br>프로그램은 프로젝트의 `Library/UnityDevToolSetup`에 복사해 실행합니다. 실행하지 못하면 로그에 원인을 남기고 설치는 그대로 진행합니다.
<br>소스는 `WaitOverlay~/WaitOverlay.cs`와 `Editor/WaitState.cs`이고, 고친 뒤 `WaitOverlay~/build.cmd`로 빌드합니다.

## 설치 시 유의사항
- Assets 아래에 `.meta`와 `Scenes/SampleScene.unity` 이외의 파일이 없으면 빈 프로젝트로 인식, 
  <br>최초 자동 준비에서 누락된 필수 패키지와 TMP Essential Resources를 설치합니다. 
- 빈 프로젝트여도 Input System 설정(Old / New / Both)은 변경하지 않고 기존 설정을 유지합니다.
  <br>Input System 패키지 설치 중 Unity가 backend 전환을 묻는 창을 띄우면 **No**를 눌러야 기존 설정이 유지됩니다.
- UnityDevTool 자체 설정, 캐시는 Assets 내부에서 재사용합니다. Root 아래 `CWJ/UnityDevTool/_EditorCache`에 저장됩니다.
  <br>이 폴더와 설정 파일이 없으면 **Install UnityDevTool**이 비활성화되며 **Auto Install**이나 **Prepare**로 생성합니다.
  <br>설정값은 UnityDevTool 설치 후 현재 프로젝트에 맞게 채워집니다.
- 자체 설정, 캐시의 경로를 위해 Root경로를 설정하고 우선적으로  `SideAssets` or `SideAsset` 를 선택합니다.

본체는 Installer를 받은 서버의 같은 그룹에 있는 `cwj.unitydevtool` 저장소에서 설치합니다. 
<br>본체 저장소에 접근할 수 있는 Git 인증이 필요합니다. 
<br>Installer가 PC의 git 설치와 본체 저장소 접근을 확인하며, 접근이 안 되면 창에 표시된 명령을 터미널에서 실행해 로그인합니다.
<br>Git GUI 도구에만 로그인된 PC는 Package Manager가 쓰는 git에서 따로 로그인해야 합니다. 
<br>신규 설치 시 본체 저장소의 기본 브랜치(현재 main)에서 최신 커밋을 가져옵니다. 
<br>이미 설치한 본체는 Package Manager에서 Update를 눌러 갱신합니다.
<br>Play 모드와 전환 중, 컴파일과 임포트 중에는 설정 변경과 설치가 제한됩니다.
