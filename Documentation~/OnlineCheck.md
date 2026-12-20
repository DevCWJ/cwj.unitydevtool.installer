# 온라인 확인 및 활성화 코드

코드 입력란이 나타나면 6자리 활성화 코드를 입력하고 **코드 확인**을 누릅니다.
연결 오류가 발생하면 **Recheck**로 다시 시도합니다.

사전 검사를 통과하면 Installer가 프로젝트 GUID를 승인 서버에 전송합니다. **코드 확인**을 누르면 입력한 코드도 함께 전송합니다.
Editor 전용 모듈 `CWJ.UnityDevToolInstaller.Editor.dll`이 응답 서명을 검증합니다. 설치 후 **CWJ → Project Approval**에서 승인 상태를 확인할 수 있습니다.
