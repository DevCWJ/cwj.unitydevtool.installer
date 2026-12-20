# UnityDevTool Installer

Unity 6000.0에서 Package Manager의 **Install package from git URL**에 아래 주소를 입력합니다.

```text
https://github.com/DevCWJ/cwj.unitydevtool.installer.git#main
```

1. Package Manager에서 **UnityDevToolInstaller**를 선택하고 **Open UnityDevTool Installer**를 누릅니다. 메뉴에서도 **CWJ > Package > UnityDevTool Installer**로 열 수 있습니다. **Open GitHub**는 Installer 저장소를 엽니다.
2. Assets 아래에 .meta 파일과 Scenes/SampleScene.unity 외의 파일이 없으면 누락된 필수 패키지와 TextMesh Pro Essential Resources를 자동으로 준비합니다. 이 조건을 충족한 최초 자동 준비에서만 Active Input Handling이 Old이면 Both로 변경합니다. 변경 후 Unity를 다시 시작합니다. New와 Both는 유지합니다. API Compatibility Level은 Installer 창의 **Set .NET Framework** 버튼으로 변경합니다. 입력 방식이 New 전용이면 의존성 준비 또는 **Recheck** 시 누락된 USE_NEWINPUTSYSTEM을 기존 Define에 추가합니다.
3. 기존 프로젝트에서는 **CWJ > Package > Prepare UnityDevTool Dependencies**로 누락된 의존성을 설치합니다. 기존 패키지 버전과 Active Input Handling은 유지됩니다. Old에서는 Input System을 검사하거나 설치하지 않습니다. 기존에 설치한 패키지도 제거하지 않습니다. New와 Both에서는 Input System을 필수로 검사합니다. Installer 창에서 API 설정과 입력 관련 항목을 확인하고 **Recheck**를 누릅니다.
4. 4번 Root에서 Assets/SideAssets 또는 Assets/SideAsset을 선택합니다. 둘 다 있으면 파일이나 하위 폴더가 있는 쪽을 우선합니다. .meta 파일은 제외하고, 조건이 같으면 SideAssets를 선택합니다. 폴더가 없으면 먼저 생성합니다. 기존 설정 에셋이 있으면 해당 위치를 유지하고, 새 설정은 선택한 폴더 아래 CWJ/UnityDevTool/_EditorCache에 생성합니다. 창을 열 때마다 5번 항목의 **Recheck**를 누릅니다. 사전 검사 통과 후 프로젝트 GUID로 승인을 확인합니다. 확인이 끝나기 전에는 설치할 수 없습니다.
5. 자동 승인 모드에서는 서명 검증 후 바로 설치할 수 있습니다. 코드 입력 모드에서는 여섯 자리 코드를 입력하고 **코드 확인**을 누릅니다. 이때 입력 코드도 서버에 전송됩니다. 연결 오류가 발생하면 **Recheck**을 누릅니다.
6. **All PASS**가 표시되면 같은 줄의 **Install UnityDevTool**을 누릅니다. 본체 저장소에 접근할 수 있는 Git 인증이 필요합니다. Installer에 지정된 설치 대상은 본체 main의 최신 커밋과 다를 수 있습니다.

Play 모드와 전환 중, 컴파일과 임포트 중에는 Installer 창의 설정 변경과 설치가 제한됩니다. 설치 후 프로젝트 승인 상태는 **CWJ > Project Approval**에서 확인합니다.

Editor/CWJ.UnityDevToolInstaller.Editor.dll은 CWJ Installer의 프로젝트 승인 통신과 서명 검증을 담당하는 Editor 전용 모듈입니다.
