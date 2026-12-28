# 클로드에서 서랍 쓰기

클로드에게 "금요일까지 물리 보고서 서랍에 넣어줘", "이 파일 그 과제에 붙여줘"라고 시킬 수 있게 해 준다.
켜져 있는 서랍에 바로 시키고, 꺼져 있으면 알림 영역에서 켠다. 바꾼 것은 앱 화면에 뜨고 되돌릴 수 있다.

[Node.js](https://nodejs.org)가 있어야 한다. 딸린 꾸러미는 없다.
설치 파일로 깔았다면 이 폴더가 `%LOCALAPPDATA%\Programs\서랍\claude`에 이미 있다. 아래에서는 그 자리로 적는다.

## MCP 도구로 (권함)

클로드 코드는 PowerShell에서 한 번만 등록한다.

```powershell
claude mcp add --scope user seorap -- node "$env:LOCALAPPDATA\Programs\서랍\claude\seorap-link\scripts\seorap-mcp.js"
```

클로드 데스크톱 앱은 설정 → 개발자 → 구성 편집에서 `claude_desktop_config.json`에 넣고 앱을 다시 켠다. `내이름`은 윈도우 사용자 폴더 이름이다.

```json
{
  "mcpServers": {
    "seorap": {
      "command": "node",
      "args": ["C:\\Users\\내이름\\AppData\\Local\\Programs\\서랍\\claude\\seorap-link\\scripts\\seorap-mcp.js"]
    }
  }
}
```

도구는 `list` `show` `folders` `add` `update` `attach` `detach` `link` `delete` `subject` `undo` `open`이다.

## 스킬로

언제 어떻게 쓸지 적은 설명까지 주려면 `seorap-link` 폴더를 통째로 `%USERPROFILE%\.claude\skills\`에 복사한다.

## 명령줄로

```
node seorap-link/scripts/seorap.js list
node seorap-link/scripts/seorap.js add "물리 보고서" --date 금요일 초안.hwp
```

명령 없이 부르면 전체 사용법이 나온다.

## 서랍.exe를 못 찾을 때

`SEORAP_EXE` 환경 변수 → 이 폴더와 함께 깔린 것 → 저장소에서 만든 `native\app` → 설치 파일이 까는 자리 순서로 찾는다.
다른 곳에 두었다면 `SEORAP_EXE`에 `서랍.exe`의 전체 경로를 적는다.
