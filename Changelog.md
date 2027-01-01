#	UnityDevToolInstaller Changelog

## v1.0.14-alpha.10 <commit> (27.01.01_17:17:35)
### Changed
 - 메뉴 위치를 CWJ/Package/UnityDevTool Installer에서 CWJ/UnityDevTool Installer로 변경 (SetupWindow)

## v1.0.14-alpha.9 <9daec3e> (27.01.01_15:56:21)
### Changed
 - 설치하는 LitMotion을 v2.0.2에서 최신 커밋(e014975)으로 변경 (UnityDevTool v26.12.69-alpha.208부터 필요)

## v1.0.14-alpha.8 <73a5acb> (26.12.31_18:54:30)
### Added
 - Editor가 멈춘 동안에도 로그를 마우스 휠과 스크롤바로 스크롤하는 기능 추가, 스크롤 위치는 창에 이어짐 (WaitOverlay, Windows)
### Changed
 - 한 줄 상식을 진행 게이지 위로 위치 변경 (SetupWindow)
 - 로그 영역의 최대 높이를 두 줄만큼 줄여 아래 설치 항목이 더 보이게 변경 (SetupWindow)
 - 자동 설치 중 Editor가 멈춘 동안 대기 커서를 Stop 버튼 위에서만 표시하도록 변경 (WaitOverlay, Windows)
### Fixed
 - 자동 설치를 중단한 뒤 Editor가 멈추면 이전 진행 표시가 창에 겹쳐 보일 수 있던 문제 수정 (SetupWindow)
 - 컴파일 뒤 위로 올려 읽던 로그가 맨 아래로 내려가던 문제 수정 (SetupWindow)

## v1.0.14-alpha.7 <bd08ba7> (26.12.31_11:24:39)
### Added
 - Auto Install에 6. TMP Essential Resources 단계 추가, 없을 때만 가져오고 실패해도 설치를 계속 진행 (TmpEssentials)
### Changed
 - UnityDevTool 설치를 7번 단계로 변경 (AutoSetup)
### Removed
 - CWJ/Package/Prepare UnityDevTool Dependencies 메뉴 제거, Auto Install 사용

## v1.0.14-alpha.6 <0427324> (26.12.31_10:45:40)
### Added
 - Editor가 컴파일이나 Import로 멈춘 동안에도 진행 게이지와 경과 시간이 움직이고 한 줄 상식의 Prev, Next를 누를 수 있는 표시 추가 (WaitOverlay, Windows)
 - 진행 게이지 안에 원형 회전 표시 추가, LitMotion이 설치되면 LitMotion으로 회전 (WaitSpinner)
### Changed
 - 한 줄 상식을 진행 게이지 바로 아래로 옮기고 UnityDevTool 설치가 끝난 뒤에도 표시 (SetupWindow)
 - 로그 영역을 내용 높이만큼만 표시하고 로그가 없으면 숨김 (SetupWindow)
### Fixed
 - 로그를 클릭한 뒤 새 줄이 추가되면 로그가 빈칸으로 보이던 문제 수정 (SetupWindow)
 - 컴파일 뒤 한 줄 상식의 글자가 검게 보이고 위치가 어긋나던 문제 수정 (SetupWindow)

## v1.0.14-alpha.5 <1d41bfd> (26.12.30_11:07:35)
### Added
 - Auto Install 버튼 추가, 남은 세팅과 설치를 순서대로 끝까지 진행하고 컴파일로 Editor가 다시 로드되거나 창을 닫아도 이어서 진행 (AutoSetup)
 - 창 최상단에 지금 해야 할 일, 현재 단계와 경과 시간, 복사할 수 있는 진행 로그 표시 (SetupWindow, SetupLog)
 - 설치를 기다리는 동안 한 줄 상식 표시, Prev와 Next로 넘김, 스프레드시트 주소를 넣으면 그 목록을 사용 (WaitTips)
### Changed
 - 항목 순서를 Git, API Compatibility Level, Root, Required Packages, Input Define, UnityDevTool로 변경
 - 자동 설치에서 필수 패키지를 요청 한 번으로 함께 설치해 컴파일 대기 횟수 감소 (PackageQueue)
### Fixed
 - 패키지 설치 뒤 Editor가 다시 로드되면 "Global PlayerSettings unavailable" 오류가 나고 Git 상태가 "확인 중"에 머물던 문제 수정 (SetupWindow)
 - Package Manager가 패키지 목록에 응답하지 않으면 끝없이 기다리던 문제 수정, 다시 요청한 뒤에도 응답이 없으면 원인을 표시하고 멈춤 (PackageInventory)

## v1.0.14-alpha.4 <758934b> (26.12.30_10:03:40)
### Changed
 - Installer 창의 Active Input Handling 설명과 Root 폴더 선택 칸을 한 줄로 표시, 상태 설명은 " : "로 구분 (SetupWindow)

## v1.0.14-alpha.3 <3430540> (26.12.28_01:54:10)
### Changed
 - 버전을 alpha, beta 방식으로 표기 (정식 tag 뒤의 커밋은 다음 버전의 -alpha.n, -beta.n)

## v1.0.14-alpha.2 <2427987> (26.12.27_01:25:00)
### Added
 - GitHub, GitLab용 버그와 기능 요청 Issue 양식 추가
### Changed
 - Installer를 받은 서버와 같은 서버(GitHub, GitLab)에서 UnityDevTool을 설치하도록 변경, 같은 그룹에 cwj.unitydevtool 저장소가 있어야 함

## v1.0.14-alpha.1 <9240642> (26.12.25_12:09:04)
### Added
 - Changelog 추가

## v1.0.13 <4403faf> (26.12.25_11:26:27)
### Added
 - PC의 git 설치와 UnityDevTool 저장소 접근을 확인해 표시하는 기능 추가
 - 저장소 접근이 안 될 때 터미널에서 실행할 로그인 명령과 명령 복사 버튼 추가

## v1.0.12 <9f02205> (26.12.23_10:54:20)
### Fixed
 - Prepare로 만든 EditorCache가 "기존 설정 재사용"으로 표시되던 문제 수정

## v1.0.11 <3b30721> (26.12.23_09:09:00)
### Changed
 - Recheck 버튼 이름을 Prepare로 변경
 - 설치 전에 Root 아래 EditorCache를 만들도록 변경

## v1.0.10 <897086a> (26.12.23_08:50:25)
### Changed
 - 빈 프로젝트에서도 Active Input Handling 설정을 바꾸지 않도록 변경

## v1.0.9 <a3529d3> (26.12.21_10:41:26)
### Changed
 - 설정 확인 항목을 PASS, 확인 필요로 구분해 표시하도록 변경
 - Package Manager의 Installer 버튼 배치 변경

## v1.0.8 <cbfd892> (26.12.21_06:15:45)
### Changed
 - UnityDevTool을 채널 구분 없이 저장소의 기본 브랜치에서 설치하도록 변경
